using System.Collections;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo's own little gestures (Mixamo): she waves when you come back, answers the twins' teasing, sighs when she is safely down
    /// again, and doesn't stand like a statue while she waits. And you can pat her head: hold the mouse on it and stroke.
    /// </summary>
    public partial class PokeRunner
    {
        // ---------------------------------------------------------------- gestures
        private float _tgNext = -1f, _tgAwayFor, _tgReplyAt; private bool _tgLooks, _tgAway, _tgStop, _tgIdle, _tgReplyQuiet; private string _tgReply, _tgLast;

        private void TinyReply(string clip, float after, bool quiet) { _tgReply = clip; _tgReplyAt = Time.time + after; _tgReplyQuiet = quiet; }   // quiet: once nobody talks any more

        private void TinyGesture(Giantess g, string clip, ExpressionEnum eye, ExpressionEnum mouth, bool idle = false, bool faceYou = false, (string, DialogueExpression)[] line = null, int rounds = 1)
        {
            if (_tlRun != null || !TmFree() || TmBusy || _szMul != 1f) return;
            _tgIdle = idle; _tgStop = false; _tlRun = StartCoroutine(TinyGestureRun(g, clip, eye, mouth, faceYou, line, rounds));
        }

        private IEnumerator TinyGestureRun(Giantess g, string name, ExpressionEnum eye, ExpressionEnum mouth, bool faceYou, (string, DialogueExpression)[] line, int rounds = 1)
        {
            yield return null;
            var clip = TinyClipOf(name); var cam = Camera.main; if (clip == null || cam == null) { _tlRun = null; _tgIdle = false; yield break; }
            if (line != null) SayIdle(CharacterType.Akipo, line, true);
            Vector3 d = Flat(cam.transform.position - g.GetPosition());
            if (faceYou && d.magnitude > 0.3f && Vector3.Angle(g.transform.forward, d) > 25f)
            {
                _tmGoal = g.GetPosition(); _tmFace = d.normalized; _tmStop = 0.1f;
                yield return null; yield return null;
                for (float t = 0f; t < 4f && TmBusy; t += Time.deltaTime) yield return null;
                _tmGoal = null; _tmStop = -1f;
                for (float t = 0f; t < 1f && TmBusy; t += Time.deltaTime) yield return null;
                _tmArrived = false;
            }
            if (g == null || TmBusy || _tkGraph.IsValid()) { _tlRun = null; _tgIdle = false; yield break; }
            if (_debug.Value) Log.LogInfo("[Tiny] gesture: " + name);
            _tkClose = true; HoldFidgets(g); FoursLimbs(g, true);
            _tkGraph = PlayableGraph.Create("HWC.Gesture"); _tkGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var p = AnimationClipPlayable.Create(_tkGraph, clip); p.SetApplyFootIK(false); p.SetApplyPlayableIK(false);
            _tkOut = AnimationPlayableOutput.Create(_tkGraph, "gesture", g.animator); _tkOut.SetSourcePlayable(p); _tkOut.SetWeight(0f); _tkGraph.Play();
            float len = clip.length * rounds; if (rounds > 1) p.SetSpeed(0); TinySmile(eye, mouth, len * 0.85f); _tgLooks = name.StartsWith("hwc_look_", System.StringComparison.Ordinal) && name != "hwc_look_away";   // (looking about: her head is the clip's, not turned to you)
            for (float t = 0f; t < len && g != null && _tkGraph.IsValid(); t += Time.deltaTime)
            {
                HoldFidgets(g);
                if (_tgStop) { _tgStop = false; len = Mathf.Min(len, t + 0.4f); }
                if (rounds > 1) p.SetTime(Mathf.Repeat(t, clip.length));   // (over and over: only for clips that end as they begin)
                _tkOut.SetWeight(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(t, len - t) / 0.4f)));
                yield return null;
            }
            _tlRun = null; _tgIdle = _tgLooks = false; TinyKissStop();
        }

        /// <summary>From TinyLife, while nothing else is going on with her.</summary>
        private void TinyActs(Giantess g, Camera cam)
        {
            float now = Time.time, far = Flat(cam.transform.position - g.GetPosition()).magnitude;
            bool talk = DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress;
            if (_tgReply != null && now >= _tgReplyAt && !(_tgReplyQuiet && talk) && !TmBusy)
            {
                string c = _tgReply; _tgReply = null;
                if (now < _tgReplyAt + 25f && c == "hwc_look_surprised") { TinyGesture(g, c, ExpressionEnum.Shock, ExpressionEnum.MouthO, idle: true); return; }
                if (now < _tgReplyAt + 25f) { TinyGesture(g, c, c == "hwc_happy_hand" ? ExpressionEnum.Happy : c == "hwc_sigh" ? ExpressionEnum.Happy : ExpressionEnum.EmbarrasedMax, c == "hwc_sigh" ? ExpressionEnum.MouthO : ExpressionEnum.MouthSmile, idle: c == "hwc_bashful"); return; }
            }
            // you were away for a while
            if (far > 15f && !_tmFollow) { _tgAwayFor += Time.deltaTime; if (_tgAwayFor > 20f) _tgAway = true; }
            else if (far < 7f)
            {
                _tgAwayFor = 0f;
                if (_tgAway && !TmBusy)
                {
                    _tgAway = false; Log.LogInfo("[Tiny] you are back: she waves");
                    TinyGesture(g, "hwc_greet", ExpressionEnum.Happy, ExpressionEnum.MouthA, faceYou: true, line: talk ? null : System.Array.ConvertAll(new[] { "2", "3", "5", "7", "8", "9" }, n => ("AKIPO_DIALOGUE_GREETINGS_A_" + n, DialogueExpression.Happy)));   // Hello again! / Oh, hello again! / You're here! / There you are! / Welcome back! / Good to see you!
                    return;
                }
            }
            if (TinyDance(g, far)) return;
            if (_loOn && !KnWanting) return;   // (only eyes for you)
            if (_poKind == Potion.None && (TinyThirst(g, cam, talk) || TinyTaste(g, cam, talk) || TinyOwn(g, cam, talk) || TinyVisit(g, cam, talk) || TinyCurious(g, cam, talk) || TinySitWatch(g, cam, talk))) return;   // (a bottle works first)
            // waiting
            if (talk || TmBusy || _tlKissAt >= 0f || _tgNext < 0f) { _tgNext = Mathf.Max(_tgNext, now + Random.Range(2f, 4f)); return; }
            if (EvAct(g, cam, far)) return;   // (PokeRunner.SmallLife.cs)
            if (now < _tgNext) return;
            _tgNext = now + Random.Range(9f, 18f);
            float hour = Mathf.Repeat(_tinyClock, TinyDay) / 60f; bool late = hour >= 20f || hour < 5f; string pick;
            do { float r = Random.value; pick = late && r < 0.4f ? "hwc_yawn" : late && far > 6f && r < 0.65f ? "hwc_look_nervous" : r < 0.35f ? "hwc_weight_shift" : r < 0.65f ? "hwc_look_explore" : r < 0.85f ? "hwc_happy_hand" : r < 0.94f ? "hwc_look_bored" : "hwc_bored"; } while (pick == _tgLast);
            // you look at her, and she likes you: shy
            Vector3 eyes = g.GetPosition() + Vector3.up * 1.4f - cam.transform.position; bool shy = far < 4f && pick != "hwc_yawn" && _tgLast != "hwc_bashful" && Vector3.Angle(cam.transform.forward, eyes) < 15f && Vector3.Angle(g.transform.forward, Flat(-eyes)) < 70f && AffectionOf(CharacterType.Akipo) > 0.4f && Random.value < 0.45f;
            if (shy) { _tgLast = "hwc_bashful"; TinyGesture(g, "hwc_bashful", ExpressionEnum.EmbarrasedMax, ExpressionEnum.MouthSmile, idle: true, faceYou: true); return; }
            _tgLast = pick;
            TinyGesture(g, pick, pick == "hwc_yawn" || pick == "hwc_happy_hand" || pick == "hwc_look_explore" ? ExpressionEnum.Happy : ExpressionEnum.NeutralAlt, pick == "hwc_yawn" ? ExpressionEnum.MouthA : pick == "hwc_look_nervous" ? ExpressionEnum.MouthO : ExpressionEnum.MouthSmile, idle: true);   // (nervous: alone in the dark)
        }

        // ---------------------------------------------------------------- your hand on her head
        private static readonly (string, DialogueExpression)[] PatFirst = {
            ("AKIPO_DIALOGUE_HOUSE_ARRIVE_11_1", DialogueExpression.Happy),                            // Hehehe… looks like we're both changing sizes
            ("AKIPO_DIALOGUE_GROW_END_31_1", DialogueExpression.Happy),                                // Hehe, that tickles
            ("AKIPO_DIALOGUE_IDLE_STARING_8", DialogueExpression.Smile),                               // Tee-hee, you're going to make me blush
        }, PatLong = {
            ("AKIPO_DIALOGUE_EVENT_PET_RESPONSE_MOMMY_MID_2", DialogueExpression.Embarrased),          // Please, it's a little embarrassing
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_MINIGAME_STEP_FOLLOWUP_9", DialogueExpression.Embarrased), // I feel a little embarrassed admitting it… but I don't dislike this…
            ("AKIPO_DIALOGUE_EVENT_HUG_BOTHERING_WAYYOUARE_5", DialogueExpression.Embarrased),         // Well, thank you… it makes me very happy
        };
        private static bool _tpPick;   // for the pick veto: small, only this may touch her
        private bool _tpTouch, _handsTiny; private float _tpSeen = -99f, _tpPickAt, _tpJoy, _tpMoved = -99f, _tpRun, _tpHeart, _tpSide, _tpW, _tpSayNext = -99f, _tpLastTouch = -99f; private int _tpStage;
        private Vector3 _tpP, _tpN;   // on her head bone

        /// <summary>LateUpdate, before the hands.</summary>
        private void UpdateTinyPat()
        {
            var g = TinyG; bool was = _tpTouch; _tpTouch = false;
            if (g is null || g == null || g.animator == null) { _tpJoy = 0f; return; }
            var cam = Camera.main; var pl = PlayerDriver.LocalPlayer; var head = g.animator.GetBoneTransform(HumanBodyBones.Head); float now = Time.time, dt = Time.deltaTime;
            bool may = _strokePat.Value && _headEnabled.Value && Input.GetMouseButton(0) && _strokeG == null && _chargeG == null && !_stoneTouch && !InputTaken && cam != null && head != null
                       && TmFree() && !Pocket && (_tlRun == null || _tgIdle || _siOn) && PetYouFree(pl) && Vector3.Distance(cam.transform.position, head.position) < StoneReach(pl) + 0.3f;
            if (may && now >= _tpPickAt)
            {
                _tpPickAt = now + 0.05f; _tpPick = true;
                try
                {
                    if (MeshPick.Pick(g, ViewRay(cam, StoneMouse), out var h) && (h.part == BodyPart.Head || was && h.part == BodyPart.Face))
                    {
                        // (a whole palm: with the pointer on her forehead it would lie over her eyes. There it stays where it was, on top.)
                        Transform e1 = g.animator.GetBoneTransform(HumanBodyBones.LeftEye), e2 = g.animator.GetBoneTransform(HumanBodyBones.RightEye); Vector3 eyes = e1 != null && e2 != null ? (e1.position + e2.position) * 0.5f : head.position + head.up * 0.06f + g.transform.forward * 0.07f;
                        bool front = Vector3.Dot(h.point - head.position, g.transform.forward) > 0f, face = h.part == BodyPart.Face || h.point.y - eyes.y < (front ? 0.09f : 0f);
                        Vector3 p = head.InverseTransformPoint(h.point);
                        if (face) { if (was) _tpSeen = now; }
                        else
                        {
                        if (was) { float step = Vector3.Distance(head.TransformPoint(_tpP), h.point); if (step > 0.004f) { _tpMoved = now; _tpRun += Mathf.Min(step, 0.15f); } }
                        _tpP = p; _tpN = head.InverseTransformDirection(h.normal); _tpSeen = now;
                        }
                    }
                }
                finally { _tpPick = false; }
            }
            _tpTouch = may && now - _tpSeen < 0.3f;
            if (!_tpTouch)
            {
                if (was) { _tpLastTouch = now; if (_tpStage > 0) TinySmile(_tpStage > 1 ? ExpressionEnum.EmbarrasedMin : ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 2.5f); }
                if (now - _tpLastTouch > 4f) { _tpJoy = 0f; _tpStage = 0; }
                return;
            }
            if (!was) { _tpRun = 0f; if (_tgIdle) _tgStop = true; Log.LogInfo("[Tiny] your hand is on her head"); }
            bool sleeps = _slAsleep && _siOn; if (sleeps) _tpStage = 0;   // (in bed: she sleeps on, eyes closed, not a word)
            if (now - _tpMoved > 0.4f) return;
            _tpJoy += dt; if (sleeps) _tpJoy = Mathf.Min(_tpJoy, 1.6f);
            if (_tpRun > 0.2f) { _tpRun = 0f; PlayTouch(PatKey, _patSound.Value); }
            if (sleeps) { }
            else if (_tpStage == 0 && _tpJoy > 0.5f) { _tpStage = 1; TinyPatSay(PatFirst); }
            else if (_tpStage == 1 && _tpJoy > 6f) { _tpStage = 2; TinyPatSay(PatLong); TinyReply("hwc_bashful", 1.5f, true); }
            if (!sleeps) TinySmile(_tpStage > 1 ? ExpressionEnum.EmbarrasedMax : ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 1.5f);
            if (_tpJoy > 1.5f && now >= _tpHeart) { _tpHeart = now + 1.6f; _tpPick = true; try { HeartsAtHand(g); } finally { _tpPick = false; } }
        }

        private void TinyPatSay((string, DialogueExpression)[] lines)
        {
            if (Time.time < _tpSayNext && lines == PatFirst || DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress) return;
            if (TinyKissSay(lines)) _tpSayNext = Time.time + 30f;
        }

        /// <summary>One palm on her head (the hands' own way of holding on to a bone).</summary>
        private void TinyPatHands()
        {
            var t = TinyG.animator.GetBoneTransform(HumanBodyBones.Head); if (t == null) return;
            _handsLostSince = -1f; _handsBone = t; _handsLocalP = _tpP; _handsLocalN = _tpN;
            _handsTarget = t.TransformPoint(_tpP); _handsNormal = t.TransformDirection(_tpN); _handsHaveTarget = true; _handsPickedAt = Time.time;
            _handsMesh = null; _handsPart = BodyPart.None; _handsPartPoint = _handsTarget; _handsBare = false;
            _hHas[0] = _hHas[1] = false; _tipHas[0] = _tipHas[1] = false;
        }

        /// <summary>LateUpdate, on top of the animation: she bows into your hand and leans to the side it is on.</summary>
        private void TinyPatHead(Giantess g)
        {
            _tpW = Mathf.MoveTowards(_tpW, _tpTouch ? 1f : 0f, Time.deltaTime / 0.7f); if (_tpW <= 0f) { _tpSide = 0f; return; }
            var h = g.animator.GetBoneTransform(HumanBodyBones.Head); if (h == null) return;
            float side = _tpTouch ? Mathf.Clamp(Vector3.Dot(h.TransformPoint(_tpP) - h.position, g.transform.right) / 0.1f, -1f, 1f) : 0f;
            _tpSide = Mathf.Lerp(_tpSide, side, 1f - Mathf.Exp(-3f * Time.deltaTime));
            float w = Mathf.SmoothStep(0f, 1f, _tpW);
            h.rotation = Quaternion.AngleAxis(-7f * _tpSide * w, g.transform.forward) * Quaternion.AngleAxis(7f * w, g.transform.right) * h.rotation;
        }
    }
}
