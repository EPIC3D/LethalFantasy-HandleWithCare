using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Akipo, lobby free roam, cross with you (level 2 and up): your hops don't get you anything, but every one of them gets an
    /// answer you can see, so it never looks as if nothing worked: the anger mark pops up on her face and she tosses her head away,
    /// and stays like that, also when she speaks. The third: a little cross = you may make up (she turns back to hear you;
    /// PokeRunner.Talk.cs); really cross = she tells you so, past you. And when it is over she looks at you and says that too.
    /// </summary>
    public partial class PokeRunner
    {
        private const float SulkSeconds = 5f, SulkTurn = 42f, SulkUp = 22f, SulkMaxYaw = 65f, PeaceAgain = 60f, SulkSayAgain = 12f;   // degrees: how far off you she looks, how far above level, at most off her own front

        private static readonly (string, DialogueExpression)[] PeaceLines = { ("AKIPO_DIALOGUE_EXPLOSION_WARNING_REPEAT_3_2", DialogueExpression.Frown) };     // I want to forgive you again, but you're making it hard
        private static readonly (string, DialogueExpression)[] ForgivenLines = { ("AKIPO_DIALOGUE_ATTACK_STOMP_DODGE_2_3", DialogueExpression.Smile) };         // Consider yourself forgiven… but please be more careful in the future
        private static readonly (string, DialogueExpression)[] SulkLines =
        {
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_ANGER_1", DialogueExpression.Angry),   // I said give me a moment!
            ("AKIPO_DIALOGUE_ANGRY_REPEAT_3", DialogueExpression.Frustrated),                   // I really did expect better from you
            ("AKIPO_DIALOGUE_ATTACK_STOMP_DODGE_8_3", DialogueExpression.Frustrated),           // You know, all of this could have been avoided if you didn't anger me
        };

        private Giantess _sulkG; private int _sulkHops, _sulkLast = -1;
        private float _sulkHopAt = -99f, _sulkUntil = -99f, _sulkW, _sulkSide = 1f, _peaceAt = -999f, _sulkSaidAt = -999f;

        private Vector3 _sulkFace; private bool _sulkFaceOn;

        private bool Sulking(Giantess g) => _sulkG == g && g != null && Time.time - _sulkHopAt < AskGap;

        /// <summary>A hop in front of her while she is cross. False = she isn't (or not there).</summary>
        private bool SulkHop(PlayerDriver pl)
        {
            Giantess g = null;
            foreach (var x in AllGiantesses())
            {   // (from a little further off than when she is in a good mood)
                if (!IsAkipo(x) || x.animator == null || _foursG != null || !CanAnimate(x) || PetMoodOk(x)) continue;
                PetWhere(x, pl.transform.position, out float d, out float a);
                if (d <= SulkNear && a <= PetFrontAngle && TurnedAway(x) <= BackToHer) { g = x; break; }
            }
            if (g == null) return false;
            var m = _moods[g]; int lvl = LevelOf(m.annoyance);
            AngerMark(g, lvl);
            _sulkShownG = g; _sulkShownAt = Time.time;
            if (Fidgeting(g)) { Log.LogInfo($"[Sulk] level {lvl}: hop during an idle animation, only the mark"); HoldFidgets(g); return true; }
            if (_sulkG != g || (Time.time - _sulkHopAt > AskGap && !SulkOn())) _sulkHops = 0;
            Notice(g, 1, 3, quiet: true, plain: true);
            SulkFace(g, m, lvl);
            SulkAway(g);   // and she stays turned away as long as you go on
            _sulkHopAt = Time.time; _sulkHops++;
            _sulkKick = true;
            Found("sulk"); Log.LogInfo($"[Sulk] level {lvl}: hop {_sulkHops}, she tosses her head away");
            if (_sulkHops < 3) return true;
            bool busy = DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress;
            if (lvl == 2 && _askOn.Value && _talk.Value && !busy && _promiseG != g && Time.time - _peaceAt > PeaceAgain)
            {
                _peaceAt = _purposeAt = Time.time; _purposeAsked = true;   // (one such talk is enough)
                Ask(g, AskFor.Peace);   // said past you; then she turns back for your answer (SulkOn)
                return true;
            }
            if (!busy && Time.time - _sulkSaidAt > SulkSayAgain)
            {
                _sulkSaidAt = Time.time;
                int i = Random.Range(0, SulkLines.Length); if (i == _sulkLast) i = (i + 1) % SulkLines.Length;
                _sulkLast = i;
                Log.LogInfo($"[Sulk] level {lvl}: no peace now");
                SayIdle(CharacterType.Akipo, new[] { SulkLines[i] }, queue: true);
            }
            return true;
        }

        private const float SulkNear = 1.6f, SulkOverWithin = 180f;
        private bool _sulkKick; private Giantess _sulkShownG, _angerG; private float _sulkShownAt, _angerAt; private string _angerName;
        private static readonly (string, DialogueExpression)[] SulkOverLines = { ("AKIPO_DIALOGUE_ATTACK_ESCAPED_END_2", DialogueExpression.Smile) };   // Fine… I'll let you off the hook

        /// <summary>The game's own comic anger mark pops up on her face.</summary>
        private void AngerMark(Giantess g, int lvl) { _angerG = g; _angerAt = Time.time; _angerName = lvl >= 3 ? "anger large" : "anger small"; }

        private void ApplyAnger()
        {
            if (_angerG == null) return;
            float e = Time.time - _angerAt;
            try { _angerG.expressionManager.GetExpression(_angerName)?.Set(e < 0.08f ? 0f : 100f * Mathf.Clamp01((e - 0.08f) / 0.1f)); }   // off and on again, so it shows when it was there already
            catch (System.Exception x) { Log.LogWarning("[Sulk] mark: " + x.Message); _angerG = null; return; }
            if (e > 1.4f) _angerG = null;   // the game fades it out
        }

        /// <summary>She isn't cross any more after having shown it: she looks at you again and says so – hops count again.</summary>
        private void SulkOver()
        {
            var g = _sulkShownG; if (g == null) return;
            if (Time.time - _sulkShownAt > SulkOverWithin || !InLobbyNow) { _sulkShownG = null; return; }
            if (!PetMoodOk(g)) return;
            var pl = PlayerDriver.LocalPlayer;
            if (!PetYouFree(pl) || _petG != null || _foursG != null || _askFor != AskFor.None || !CanAnimate(g) || Fidgeting(g)) return;
            if (DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress) return;
            PetWhere(g, pl.transform.position, out float d, out _);
            if (d > FoursLeave) return;
            _sulkShownG = null;
            Log.LogInfo("[Sulk] over");
            Notice(g, 2, 3);
            SayIdle(CharacterType.Akipo, SulkOverLines, queue: true);
        }

        private void SulkFace(Giantess g, Mood m, int lvl)
        {
            var (eye, mouth) = Reactions[Mathf.Clamp(lvl, 2, Reactions.Length - 1)];
            TalkFace(g, m, eye, mouth);
            m.clearAt = Time.time + AskGap;
        }

        private bool _sulkTalked, _sulkMoving;
        private Vector2 _sulkGoal, _sulkNow, _sulkV; private float _sulkWV;   // yaw off her own front, pitch above level

        /// <summary>She turns away from you, or stays so a while longer.</summary>
        private void SulkAway(Giantess g)
        {
            var cam = Camera.main;
            bool already = SulkOn() && _sulkG == g;
            if (_sulkG != g) { _sulkFaceOn = _sulkMoving = false; _sulkW = _sulkWV = 0f; }
            _sulkG = g; _sulkUntil = Time.time + SulkSeconds;
            if (cam == null) return;
            float at = SulkYou(g, cam);
            // a fixed spot, so she doesn't follow you about; another one only when you walk into her view
            if (already && Mathf.Abs(_sulkGoal.x - at) > SulkTurn * 0.4f) return;
            _sulkSide = Mathf.Abs(at) < 8f ? (already ? _sulkSide : Random.value < 0.5f ? -1f : 1f) : -Mathf.Sign(at);
            _sulkGoal = new Vector2(Mathf.Clamp(at + SulkTurn * _sulkSide, -SulkMaxYaw, SulkMaxYaw), SulkUp);
        }

        private static float SulkYou(Giantess g, Camera cam)
        {
            Vector3 to = cam.transform.position - g.transform.position; to.y = 0f;
            return Vector3.SignedAngle(g.transform.forward, to, Vector3.up);
        }

        /// <summary>Turned away now? Until you leave her alone for a while and she has finished speaking.</summary>
        private bool SulkOn()
        {
            if (_sulkG == null || _sulkUntil < 0f || !InLobbyNow || _petG != null || _foursG != null || !CanAnimate(_sulkG) || PetMoodOk(_sulkG)) return false;
            if (_askFor == AskFor.Peace) return Time.time - _askAt < 2.5f;   // she says it past you, then looks: well?
            if (_askFor != AskFor.None) return false;
            return Time.time < _sulkUntil;
        }

        /// <summary>Really cross and speaking (whatever about): not to your face.</summary>
        private void SulkTalk()
        {
            var dm = DialogueManager.Instance; bool talks = dm != null && dm.IsInProgress;
            bool starts = talks && !_sulkTalked; _sulkTalked = talks;
            if (!talks) return;
            if (_sulkG != null && SulkOn()) { _sulkUntil = Mathf.Max(_sulkUntil, Time.time + 1.2f); return; }   // no turning back in the middle of a sentence
            var pl = PlayerDriver.LocalPlayer;
            if (!starts || !PetYouFree(pl) || _askFor != AskFor.None || _petG != null || _foursG != null || _strokeG != null || _kneadG != null) return;
            foreach (var g in AllGiantesses())
            {
                if (!IsAkipo(g) || g.animator == null || MoodLevel(g) < 3 || !CanAnimate(g) || Fidgeting(g)) continue;
                PetWhere(g, pl.transform.position, out float d, out _);
                if (d <= FoursLeave) { SulkAway(g); return; }
            }
        }

        private const float SulkEyeSide = 26f, SulkEyeUp = 20f;   // degrees in their sockets (the game's shapes go to 60 / 40)
        private static bool _eyesFailed;

        /// <summary>For the eye patch: how far (k) her eyes are turned away, and where to.</summary>
        internal static bool EyesAway(Giantess g, out float k, out float right, out float up)
        {
            k = right = 0f; up = SulkEyeUp;
            var p = Instance;
            if (p != null && g != null && !_eyesFailed && p.BedEyes(g, out k, out right, out up)) return true;   // (she lies beside you)
            k = right = 0f; up = SulkEyeUp;
            if (p == null || g == null || _eyesFailed) return false;
            if (p._sulkG != g || p._sulkW <= 0f) { k = FoursEyesOn(g, out right, out up); return k > 0f; }
            k = Mathf.SmoothStep(0f, 1f, p._sulkW); right = SulkEyeSide * p._sulkSide;
            return true;
        }

        internal static void EyesFailed(System.Exception e) { if (!_eyesFailed) Log.LogWarning("[Sulk] eyes: " + e.Message); _eyesFailed = true; }

        /// <summary>LateUpdate, after the game's own gaze: her head turned away and up: she always looks down at you, so eyes above the horizon say it all.</summary>
        private void ApplySulk()
        {
            SulkTalk(); SulkOver(); ApplyAnger();
            if (_sulkG == null) { _sulkG = null; _sulkW = 0f; _sulkFaceOn = _sulkMoving = false; return; }
            bool on = SulkOn();
            if (!on) _sulkUntil = -99f;   // turned back: not away again by itself
            _sulkW = Mathf.SmoothDamp(_sulkW, on ? 1f : 0f, ref _sulkWV, on ? 0.35f : 0.5f);   // (her eyes)
            if (!on && _sulkW < 0.005f) _sulkW = 0f;
            var anim = _sulkG.animator; var cam = Camera.main;
            var head = anim != null ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
            var neck = anim != null ? anim.GetBoneTransform(HumanBodyBones.Neck) : null;
            if (head == null || cam == null || (!on && !_sulkMoving)) { _sulkMoving = false; return; }
            // where her face points (her lips, seen from the head bone: within a degree or two of her gaze), kept in the head's own space
            if (!_sulkFaceOn)
            {
                if (!MeshPick.MouthPoint(_sulkG, out var lip)) return;
                _sulkFace = head.InverseTransformPoint(lip); _sulkFaceOn = true;
            }
            Vector3 face = (head.TransformPoint(_sulkFace) - head.position).normalized, front = _sulkG.transform.forward, flat = face; front.y = flat.y = 0f;
            var game = new Vector2(Vector3.SignedAngle(front, flat, Vector3.up), Mathf.Asin(Mathf.Clamp(face.y, -1f, 1f)) * Mathf.Rad2Deg);   // the game's own gaze this frame
            if (!_sulkMoving) { _sulkMoving = true; _sulkNow = game; _sulkV = Vector2.zero; }
            if (_sulkKick) { _sulkKick = false; if (on) _sulkV += new Vector2(110f * _sulkSide, 90f); }   // hmph! (a short toss, some 7 degrees)
            // one smooth movement from wherever she looks to wherever she wants to: what the game does to her gaze meanwhile never shows as a jerk
            _sulkNow = Vector2.SmoothDamp(_sulkNow, on ? _sulkGoal : game, ref _sulkV, on ? 0.4f : 0.55f, 160f);
            Vector2 by = _sulkNow - game;
            if (!on && by.magnitude < 0.4f && _sulkV.magnitude < 3f) { _sulkMoving = false; return; }
            Vector3 side = Vector3.Cross(Vector3.up, flat);   // level, to her right
            if (side.sqrMagnitude < 1e-8f) side = _sulkG.transform.right;
            side.Normalize();
            Quaternion Turn(float part) => Quaternion.AngleAxis(by.x * part, Vector3.up) * Quaternion.AngleAxis(-by.y * part, side);
            Quaternion want = Turn(1f) * head.rotation;
            if (neck != null) neck.rotation = Turn(0.35f) * neck.rotation;   // the neck does its share
            head.rotation = want;
        }
    }
}
