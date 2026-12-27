using System.Collections;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Hop a few times close behind Akipo (lobby free roam) and she goes down on all fours,
    /// in place, and stays there (the pose itself: PokeRunner.FoursPose.cs).
    /// Hop behind her again or walk away: up again.
    /// </summary>
    public partial class PokeRunner
    {
        private ConfigEntry<bool> _foursOn;
        private ConfigEntry<int> _foursJumps;

        private void BindAllFours(ConfigFile cfg)
        {
            _foursOn = cfg.Bind("AllFours", "Enabled", true, "Akipo, lobby free roam: jump a few times close behind her and she goes down on all fours. Jump there again or walk away and she gets up.");
            _foursGrowOn = cfg.Bind("AllFours", "GrowOnBack", true, "On all fours: stroke her back while you are up there and she grows a little, in up to six stages. Back to her size when left alone or when she gets up.");
            _foursJumps = cfg.Bind("AllFours", "Jumps", 6, "How many jumps (close behind her, shortly after one another) it takes.");
        }

        private const float FoursLeave = 1.7f, FoursBehind = 110f, FoursDown = 3.5f;   // hip heights; degrees off her front; seconds she needs to get down

        private int _foursHops; private float _foursHopAt = -99f;
        private Giantess _foursG; private bool _foursUp;

        private static readonly (string, DialogueExpression)[] FoursStartLines =
        {
            ("AKIPO_DIALOGUE_ATTACK_ESCAPED_START_2", DialogueExpression.Shocked),              // You're behind me?!
            ("AKIPO_DIALOGUE_HOUSE_START_3_2", DialogueExpression.Smile),                       // I should take a closer look... just in case
            ("AKIPO_DIALOGUE_LEVELSTART_LONGDAY_REPEAT10_1_2", DialogueExpression.OpenSmile),   // So much space for me to stretch out!
        };
        private static readonly (string, DialogueExpression)[] FoursLines =
        {
            ("AKIPO_DIALOGUE_CRUCIBLE_GRAB_17", DialogueExpression.Happy),                      // It's even better up close!
            ("AKIPO_DIALOGUE_GREETINGS_A_7", DialogueExpression.OpenSmile),                     // There you are!
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_16", DialogueExpression.Glowing),              // How does it feel to be so small? To be my little one?
        };
        private static readonly (string, DialogueExpression)[] FoursBehindLines =               // you stand right behind her
        {
            ("AKIPO_DIALOGUE_HOUSE_IDLE_12", DialogueExpression.Smug),                          // Hey, does being that small make my everything look big?
            ("AKIPO_DIALOGUE_IDLE_STARING_1", DialogueExpression.Smug),                         // Enjoying the view?
            ("AKIPO_DIALOGUE_IDLE_STARING_2", DialogueExpression.Embarrased),                   // Hey, my eyes are up here
            ("AKIPO_DIALOGUE_IDLE_STARING_3", DialogueExpression.Smug),                         // There's a lot of me to look at, isn't there?
            ("AKIPO_DIALOGUE_IDLE_STARING_11", DialogueExpression.Smug),                        // It's a lot to take in, isn't it?
            ("AKIPO_DIALOGUE_IDLE_STARING_13", DialogueExpression.Laugh),                       // Do I see you drooling?
        };
        private static readonly (string, DialogueExpression)[] FoursChestLines =                // you stand under / right before her breasts
        {
            ("AKIPO_DIALOGUE_IDLE_STARING_1", DialogueExpression.Smug),                         // Enjoying the view?
            ("AKIPO_DIALOGUE_IDLE_STARING_2", DialogueExpression.Embarrased),                   // Hey, my eyes are up here
            ("AKIPO_DIALOGUE_IDLE_STARING_13", DialogueExpression.Laugh),                       // Do I see you drooling?
        };
        private static readonly (string, DialogueExpression)[] FoursBackLines =                 // you climbed on her back
        {
            ("AKIPO_DIALOGUE_IDLE_WALL_7", DialogueExpression.Shocked),                         // Oh my goodness! How did you get up there?!
            ("AKIPO_DIALOGUE_FOOTGRAB_LETGO_STAM_7", DialogueExpression.Laugh),                 // I guess I'm quite the mountain to climb
        };
        private static readonly (string, DialogueExpression)[] FoursEndLines =
        {
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_RESULT_FAIL_8", DialogueExpression.Happy),          // Alright! That's enough resting for now
        };

        private static readonly (string, DialogueExpression)[] FoursMadLines =                  // you made her really cross: up she gets
        {
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_ANGER_D_1", DialogueExpression.Frustrated),   // Are you doing this on purpose?
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_ANGER_B_1", DialogueExpression.Frustrated),   // Are you even listening to me?
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_ANGER_E_1", DialogueExpression.Angry),        // Enough
        };
        private static readonly (string, DialogueExpression)[] FoursNoLines =                   // asked again while she is still cross
        {
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_ANGER_1", DialogueExpression.Frustrated),     // I said give me a moment!
            ("AKIPO_DIALOGUE_EXPLOSION_WARNING_REPEAT_3_2", DialogueExpression.Frown),          // I want to forgive you again, but you're making it hard
        };
        private static readonly (string, DialogueExpression)[] FoursForgivenLines =
        {
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_APOLOGY_3", DialogueExpression.Glowing),      // It means a lot that you listened
        };

        private static readonly (string, DialogueExpression)[] FoursLiftLines =                 // she lifts her foot, you hanging on to it
        {
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_14", DialogueExpression.OpenSmile),            // The perks of being big, am I right?
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_LOWTENSION_5", DialogueExpression.Smile),      // Steady as we go. Nothing's difficult… I just have to remember that
        };
        private const float FoursKneeMin = 50f, FoursKneeMore = 40f;   // degrees: her knee never closes further than this / bends at most this much more
        private const float FoursThighWait = 1.5f, FoursThigh = 30f;   // keep holding on that long at the top and her thigh comes up too, by this much
        private Vector3 _foursPos; private bool _foursReshod;   // where she stands; her shoes changed meanwhile (other soles)
        private bool _foursStill;   // down on all fours, not on her way there or up
        private bool FoursStill(Giantess g) => _foursStill && g != null && g == _foursG && FoursPosed;

        private const int FoursMadAt = 3;   // annoyance level ("stop it") that ends it
        private Giantess _foursSulk;        // she got up because of you: not again until you made it up to her

        private int MoodLevel(Giantess g) => _moods.TryGetValue(g, out var m) ? LevelOf(m.annoyance) : 0;

        /// <summary>Forgiven once she is fully calm. Time alone doesn't get her there (on her own she only drops one level): be nice to her.</summary>
        private void FoursForgive()
        {
            if (_foursSulk == null || _foursG != null || MoodLevel(_foursSulk) > 0) return;
            _foursSulk = null; _foursHops = 0;
            Log.LogInfo("[AllFours] she has forgiven you");
            SayIdle(CharacterType.Akipo, FoursForgivenLines);
        }

        /// <summary>LateUpdate, at each hop: close behind her?</summary>
        private void AllFoursHop(PlayerDriver pl)
        {
            if (!_foursOn.Value || !PetYouFree(pl)) return;
            Giantess g = null;
            foreach (var x in AllGiantesses())
            {
                if (!IsAkipo(x) || x.animator == null) continue;
                if (x != _foursG && (_foursG != null || !CanAnimate(x) || Fidgeting(x) || (x != _foursSulk && !PetMoodOk(x)))) continue;
                PetWhere(x, pl.transform.position, out float d, out float a);
                bool low = pl.transform.position.y - x.transform.position.y < 0.3f * HipUnit(x);   // (hopping about on her back doesn't count)
                if (d <= (x == _foursG ? FoursLeave : PetNear) && a >= FoursBehind && low) { g = x; if (_debug.Value) Log.LogInfo($"[AllFours] hop behind her: distance {d:0.00}, angle {a:0}"); break; }
            }
            if (g == null) { _foursHops = 0; return; }
            if (Time.time - _foursHopAt > PetJumpGap) _foursHops = 0;
            _foursHopAt = Time.time;
            if (++_foursHops < Mathf.Max(1, _foursJumps.Value)) return;
            _foursHops = 0;
            if (_foursG != null) { _foursUp = true; return; }
            if (_foursSulk == g)
            {
                Log.LogInfo($"[AllFours] she is still cross with you (level {MoodLevel(g)}): be nice to her first");
                SayIdle(CharacterType.Akipo, FoursNoLines);
                return;
            }
            if (!FoursPosed) StartCoroutine(AllFours(g));
        }

        private float _skullLogAt = -99f;

        /// <summary>Her whole skull (around eye height, its front just behind her lips), whichever way her head is turned.</summary>
        private void SkullSize(Giantess g, float u, ref Vector3 pa, ref Vector3 pb, ref float rad)
        {
            var le = g.animator.GetBoneTransform(HumanBodyBones.LeftEye); var re = g.animator.GetBoneTransform(HumanBodyBones.RightEye);
            if (le == null || re == null || !MeshPick.MouthPoint(g, out var lip)) { rad = Mathf.Max(rad, 0.15f * u); return; }
            Vector3 eyes = (le.position + re.position) * 0.5f, across = (re.position - le.position).normalized;
            Vector3 up = eyes - lip; up -= Vector3.Dot(up, across) * across;   // (her face's own up)
            if (up.sqrMagnitude < 1e-8f) return;
            up.Normalize();
            Vector3 c = pa + up * Vector3.Dot(eyes - pa, up);
            Vector3 front = lip - c; front -= Vector3.Dot(front, up) * up;
            float was = rad;
            rad = Mathf.Clamp(front.magnitude * 0.9f, 0.1f * u, 0.25f * u);
            pa = c; pb = c + up * 0.35f * rad;
            if (_debug.Value && Time.time - _skullLogAt > 10f) { _skullLogAt = Time.time; Log.LogInfo($"[AllFours] her head: radius {was / u:0.00} -> {rad / u:0.00}, eyes {Vector3.Dot(eyes - g.animator.GetBoneTransform(HumanBodyBones.Head).position, up) / u:0.00} above the bone, lips {front.magnitude / u:0.00} ahead"); }
        }

        /// <summary>You stand under her chest or right before it (flat distance to the middle of her chest).</summary>
        private static bool UnderHerChest(Giantess g, Vector3 p)
        {
            var c = g.animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? g.animator.GetBoneTransform(HumanBodyBones.Chest);
            if (c == null) return false;
            Vector3 d = p - c.position; d.y = 0f;
            return d.magnitude < 0.3f * HipUnit(g);
        }

        private float _chestRubAt = -99f;   // your hands last moved while on her chest (free roam)

        /// <summary>On all fours, not annoyed with you, and your hands are stroking her breasts right now (Mommy, nightgown).</summary>
        private bool FoursChestRub() => _foursG != null && _chargeG == _foursG && _handsG == _foursG && _handsHaveTarget
            && (_handsPart == BodyPart.BreastLeft || _handsPart == BodyPart.BreastRight)
            && Time.time - _chestRubAt < 0.6f && MoodLevel(_foursG) < 2 && MommyInNightgown(_foursG);

        private IEnumerator AllFours(Giantess g)
        {
            var ai = g.aiLogic; var anim = g.animator;
            if (g.giantessIK == null || ai.nextBehaviourQueue.behaviour != null) yield break;
            if (ShoesOffForPose(g)) { yield return null; if (!CanAnimate(g)) yield break; }   // her new foot rig settles for a frame
            _foursPos = g.transform.position; _foursReshod = false; Quaternion rot0 = g.transform.rotation; float yLerp0 = g.yOffsetLerp;
            var feet = SnapFeet(g);
            var ignored = new List<Collider>();
            Collider me = PlayerDriver.LocalPlayer?.controller?.m_CharacterController;
            bool Hers() => g != null && ai != null && ai.currentBehaviour is GiantessBehaviourStandIdle && InLobbyNow;
            // the game wants her for something else (a scene from the menu, growing): her behaviour waits while she is posed
            bool Wanted() => ai.nextBehaviourQueue.behaviour != null;
            void Solid()
            {
                foreach (var c in ignored) if (c != null && me != null) Physics.IgnoreCollision(me, c, false);
                ignored.Clear();
            }
            void Soft()
            {   // moving down / up: her limbs don't shove you about or pin you
                if (me == null || ignored.Count > 0) return;
                foreach (var b in new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm })
                {
                    var t = anim.GetBoneTransform(b); if (t == null) continue;
                    foreach (var c in t.GetComponentsInChildren<Collider>(true))
                        if (!c.isTrigger && !Physics.GetIgnoreCollision(me, c)) { Physics.IgnoreCollision(me, c, true); ignored.Add(c); }
                }
            }

            Crawling.Add(g); CrawlSpot[g] = _foursPos;
            _foursG = g; _foursUp = false;
            bool started = false;
            try
            {
                started = FoursPoseStart(g);
                if (!started) { Log.LogInfo("[AllFours] the pose could not start"); yield break; }
                Found("fours"); Log.LogInfo("[AllFours] she goes down on all fours");
                SayIdle(CharacterType.Akipo, FoursStartLines);
                Soft();
                float t0 = Time.time, awayT = 0f, talkAt = Time.time + Random.Range(10f, 15f), upT = 0f, viewT = 0f, saidAt = -99f; int view = 0; bool backSaid = false; var teased = new bool[3];
                while (Hers() && FoursPosed && !Wanted())
                {
                    g.SetPosition(_foursPos); g.SetRotation(rot0);
                    if (Time.time - t0 < FoursDown) _solidOffUntil = Mathf.Max(_solidOffUntil, Time.time + 0.2f);
                    else Solid();
                    _foursStill = Time.time - t0 >= FoursDown;
                    var pl = PlayerDriver.LocalPlayer;
                    if (pl == null || _foursUp) break;
                    PetWhere(g, pl.transform.position, out float d, out float a);
                    if (MoodLevel(g) >= FoursMadAt)
                    {
                        _foursSulk = g; Log.LogInfo($"[AllFours] you made her really cross (distance {d:0.00}, angle {a:0})");
                        // within reach of her hands, before her: flicked away, like the twins do (not off her back)
                        if (a < 90f && d < 1.4f && pl.transform.position.y - _foursPos.y < 0.3f * HipUnit(g) && PetYouFree(pl) && !_punishing) { Soft(); FlickAway(g, "all fours"); }
                        break;
                    }
                    awayT = d > FoursLeave && !IsClimbing() && !HangingNow ? awayT + Time.deltaTime : 0f;
                    if (awayT > 1f) break;
                    bool onHer = !HangingNow && d < 1.2f && pl.transform.position.y - _foursPos.y > 0.3f * HipUnit(g);
                    upT = onHer ? upT + Time.deltaTime : 0f;
                    if (upT > 1f && !backSaid && Time.time - t0 > FoursDown) { backSaid = true; talkAt = Time.time + Random.Range(18f, 30f); SayIdle(CharacterType.Akipo, FoursBackLines); }
                    int at = onHer ? 0 : UnderHerChest(g, pl.transform.position) ? 2 : a > 130f ? 1 : 0;   // where you have the best view: 1 behind her, 2 under her breasts
                    viewT = at == view ? viewT + Time.deltaTime : 0f; view = at;
                    if (at != 0 && viewT > 4f && !teased[at] && Time.time - t0 > FoursDown + 3f && Time.time - saidAt > 8f) { teased[at] = true; talkAt = 0f; }   // (the first tease at each place comes soon)
                    if (FoursHandUp) talkAt = Mathf.Max(talkAt, Time.time + 10f);   // (she is busy with you)
                    if (_askFor != AskFor.None) talkAt = Mathf.Max(talkAt, Time.time + 8f);
                    if (Time.time > talkAt && at != 1 && !onHer && (at == 2 || Random.value < 0.6f) && AskView(g)) { saidAt = Time.time; talkAt = Time.time + Random.Range(35f, 60f); }   // she sees you: a question, and you may answer
                    if (Time.time > talkAt) { saidAt = Time.time; talkAt = Time.time + Random.Range(25f, 45f); SayIdle(CharacterType.Akipo, at == 1 ? FoursBehindLines : at == 2 ? FoursChestLines : FoursLines); }
                    yield return null;
                }
                _foursStill = false;
                if (Hers() && FoursPosed && !Wanted())
                {
                    Log.LogInfo("[AllFours] she gets up");
                    if (_foursSulk == g) SayIdle(CharacterType.Akipo, FoursMadLines, queue: true); else PetGoodbye(g, FoursEndLines);
                    Soft();
                    FoursPoseUp();
                    t0 = Time.time;
                    while (Hers() && FoursPosed && !Wanted() && Time.time - t0 < 8f)
                    {
                        g.SetPosition(_foursPos); g.SetRotation(rot0);
                        _solidOffUntil = Mathf.Max(_solidOffUntil, Time.time + 0.2f);
                        yield return null;
                    }
                }
            }
            finally
            {
                FoursGrowEnd();   // before her feet are planted
                if (g != null && started)
                {
                    var next = ai != null ? ai.nextBehaviourQueue : default; var path = ai != null ? ai.nextMovementPath : null;
                    FoursPoseKill();
                    if (Hers()) { g.yOffsetLerp = yLerp0; g.SetPosition(_foursPos); g.SetRotation(rot0); PlaceFeet(g, feet); if (_foursReshod) { g.ForceUpdateYOffset(); FoursReground(g); } }
                    if (next.behaviour != null && ai != null && ai.nextBehaviourQueue.behaviour == null)
                    {   // (should ending the pose have emptied her queue: hand it back)
                        Log.LogInfo($"[AllFours] she is needed elsewhere: {next.behaviour.Name}");
                        ai.QueueBehaviour(next, path);
                    }
                }
                Solid();
                _foursStill = false;
                Crawling.Remove(g); CrawlSpot.Remove(g);
                _foursG = null; _foursUp = false; _foursHops = 0;
                Log.LogInfo("[AllFours] done");
            }
        }
    }
}
