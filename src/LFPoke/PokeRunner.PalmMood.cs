
using UnityEngine;

namespace LFPoke
{
    /// <summary>You stand on her palms: her eyes follow you, her face is alive, and she notices what you do up there.</summary>
    public partial class PokeRunner
    {
        private static readonly (string, DialogueExpression)[] PmTickle = {
            ("AKIPO_DIALOGUE_FOOTGRAB_GRAB_FOOT_1", DialogueExpression.Happy),          // Hey! That tickles!
            ("AKIPO_DIALOGUE_FOOTGRAB_GRAB_BAREFOOT_3", DialogueExpression.Happy),      // That really tickles!
            ("AKIPO_DIALOGUE_FOOTGRAB_GRAB_BAREFOOT_4", DialogueExpression.Smile),      // You feel so tiny against my skin
            ("AKIPO_DIALOGUE_FOOTGRAB_GRAB_FOOT_7", DialogueExpression.Smile),          // Whoa… I can't believe how tiny you feel
        }, PmEdge = {
            ("AKIPO_DIALOGUE_FOOTGRAB_LETGO_COMMAND_8", DialogueExpression.Shocked),    // Careful now!
            ("AKIPO_DIALOGUE_FOOTGRAB_LETGO_REALLYHIGH_8", DialogueExpression.Smile),   // You are so high up! Well for you…
        }, PmEyes = {
            ("AKIPO_DIALOGUE_IDLE_STARING_15", DialogueExpression.Embarrased),          // Your eyes are very sparkly when you look up at me
            ("AKIPO_DIALOGUE_IDLE_STARING_16", DialogueExpression.Embarrased),          // You staring at me like that… it's making me blush…
            ("AKIPO_DIALOGUE_IDLE_STARING_8", DialogueExpression.Embarrased),           // Tee-hee, you're going to make me blush
        }, PmLower = {
            ("AKIPO_DIALOGUE_IDLE_STARING_2", DialogueExpression.Embarrased),           // Hey, my eyes are up here
            ("AKIPO_DIALOGUE_IDLE_STARING_3", DialogueExpression.Smile),                // There's a lot of me to look at, isn't there?
            ("AKIPO_DIALOGUE_IDLE_STARING_1", DialogueExpression.Smile),                // Enjoying the view?
        }, PmView = {
            ("AKIPO_DIALOGUE_FOOTGRAB_HOLD_MEDIUM_3", DialogueExpression.Smile),        // You must be enjoying the view
            ("AKIPO_DIALOGUE_FOOTGRAB_HOLD_MEDIUM_2", DialogueExpression.NeutralTilt),  // I wonder what you're looking at…
            ("AKIPO_DIALOGUE_FOOTGRAB_HOLD_LONG_4", DialogueExpression.Smile),          // The scenery must have really captivated you
        }, PmDown = {
            ("AKIPO_DIALOGUE_REVIVE_PLACE_2", DialogueExpression.Smile),                // Down you go, little one
            ("AKIPO_DIALOGUE_REVIVE_PLACE_5", DialogueExpression.Smile),                // Here we go, slowly now
            ("AKIPO_DIALOGUE_REVIVE_PLACE_1", DialogueExpression.Smile),                // I'll set you down now
        };

        private float _pmFaceUntil, _pmIdleAt, _pmWalked, _pmEyesT, _pmLowT, _pmAwayT, _pmTilt, _pmTiltTo, _pmSayAt; private bool _pmFace;
        private readonly float[] _pmNext = new float[5];

        private void PalmMoodStart() { PalmTalkStart(); HpStart(); _pmFaceUntil = 0f; _pmIdleAt = Time.time + 6f; _pmSayAt = Time.time + 9f; _pmWalked = _pmEyesT = _pmLowT = _pmAwayT = _pmTilt = _pmTiltTo = 0f; }
        private void PalmMoodDown(bool magic = false) { SayIdle(CharacterType.Akipo, magic ? new[] { PmDown[0], PmDown[2] } : PmDown, true); PalmFace(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 3f); _pmTiltTo = 0f; }

        /// <summary>eye null: her own open eyes, only the mouth smiles.</summary>
        private void PalmFace(ExpressionEnum? eye, ExpressionEnum mouth, float seconds)
        {
            var ex = _gpG != null ? _gpG.expressionManager : null; if (ex == null) return;
            try { if (eye.HasValue) ex.eyeOverride.SetEvent(eye.Value); else ex.eyeOverride.ClearEvent(); ex.mouthOverride.SetEvent(mouth); } catch { }
            _pmFace = true; _pmFaceUntil = Time.time + seconds;
        }
        private void PalmFaceOff(Giantess g)
        {
            if (!_pmFace) return; _pmFace = false; MoodFaceBack(g);
            try { if (g != null) { g.expressionManager.eyeOverride.ClearEvent(); g.expressionManager.mouthOverride.ClearEvent(); } } catch { }
        }

        /// <summary>One reaction: its face always, its line only now and then.</summary>
        private bool PalmReact(int kind, float again, (string, DialogueExpression)[] lines, ExpressionEnum eye, ExpressionEnum mouth, float seconds)
        {
            if (Time.time < _pmNext[kind]) return false;
            _pmNext[kind] = Time.time + again; PalmFace(eye, mouth, seconds); _pmIdleAt = Time.time + seconds + 2f;
            bool say = Time.time >= _pmSayAt; if (say) { _pmSayAt = Time.time + 18f; SayIdle(CharacterType.Akipo, lines); }
            Log.LogInfo($"[Palm] she reacts: {(new[] { "tickled", "you are at the edge", "eye to eye", "you look lower", "you look round" })[kind]}{(say ? "" : " (face only)")}"); return true;
        }

        /// <summary>Update, while you stand there. step: how far you walked in this frame (hip heights).</summary>
        private void PalmMood(Giantess g, float step)
        {
            var cam = Camera.main; var an = g.animator; float now = Time.time, dt = Time.deltaTime; if (cam == null) return;
            HoldFidgets(g);
            if (IsGrowing(g)) { _ptQ = null; PalmFaceOff(g); _pmIdleAt = now + 3f; return; }   // the game's own faces
            var head = an.GetBoneTransform(HumanBodyBones.Head); var chest = an.GetBoneTransform(HumanBodyBones.UpperChest) ?? an.GetBoneTransform(HumanBodyBones.Chest); if (head == null || chest == null) return;
            float u = HipUnit(g); Vector3 c = cam.transform.position, look = cam.transform.forward;
            float eyes = Vector3.Angle(look, StoneFace(g, u, 0f) - c), low = Vector3.Angle(look, chest.position + g.transform.forward * 0.12f * u - c);
            if (HandPlay(g)) { _pmWalked = _pmEyesT = _pmLowT = _pmAwayT = 0f; return; }
            if (PalmTalk(g, eyes)) { _pmWalked = _pmEyesT = _pmLowT = _pmAwayT = 0f; if (DialogueManager.Instance == null || !DialogueManager.Instance.IsInProgress) PalmFace(null, ExpressionEnum.MouthSmile, 1f); else PalmFaceOff(g); return; }
            bool still = step <= 0f;
            _pmWalked = still ? Mathf.MoveTowards(_pmWalked, 0f, 0.02f * dt) : _pmWalked + step;
            _pmEyesT = still && eyes < 13f ? _pmEyesT + dt : 0f; _pmLowT = still && low < 14f && low < eyes ? _pmLowT + dt : 0f; _pmAwayT = eyes > 75f && low > 75f ? _pmAwayT + dt : 0f;
            if (_pmWalked > 0.22f) { _pmWalked = 0f; if (PalmReact(0, 14f, PmTickle, ExpressionEnum.Happy, ExpressionEnum.MouthA, 2.4f)) TinyShake(0.9f, 1.5f); }
            else if (!still && _gpTip > 0.85f && PalmReact(1, 45f, PmEdge, ExpressionEnum.Shock, ExpressionEnum.MouthO, 1.8f)) { }
            else if (_pmLowT > 3f) { _pmLowT = 0f; PalmReact(3, 30f, PmLower, ExpressionEnum.EmbarrasedMax, ExpressionEnum.MouthI, 3f); }
            else if (_pmEyesT > 3.5f) { _pmEyesT = 0f; if (PalmReact(2, 22f, PmEyes, ExpressionEnum.EmbarrasedMin, ExpressionEnum.MouthSmile, 4f)) _pmTiltTo = Random.value < 0.5f ? 8f : -8f; }
            else if (_pmAwayT > 6f) { _pmAwayT = 0f; PalmReact(4, 40f, PmView, ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 3f); }
            if (_pmFace && now < _pmFaceUntil) return;
            if (DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress) { PalmFaceOff(g); return; }   // (while she talks: the line's own face)
            if (now >= _pmIdleAt)
            {   // by herself: now and then another face, another tilt of her head
                _pmIdleAt = now + Random.Range(6f, 11f); float r = Random.value; _pmTiltTo = Random.value < 0.5f ? 0f : Random.Range(-8f, 8f);
                if (r < 0.4f) PalmFace(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 2.2f);
                else if (r < 0.6f) PalmFace(ExpressionEnum.Smug, ExpressionEnum.MouthSmile, 2.5f);
                else if (r < 0.8f) { PalmFace(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 2.5f); TinyNodYes(1.1f); }
                else PalmFace(ExpressionEnum.EmbarrasedMin, ExpressionEnum.MouthSmile, 3f);
            }
            else PalmFace(null, ExpressionEnum.MouthSmile, 1f);   // in between: she looks at you and smiles
        }

        /// <summary>LateUpdate, on top of the game's gaze.</summary>
        private void PalmHead(Giantess g)
        {
            _pmTilt = Mathf.Lerp(_pmTilt, _gpStep == Gp.Up ? _pmTiltTo : 0f, 1f - Mathf.Exp(-2.5f * Time.deltaTime));
            var h = g.animator.GetBoneTransform(HumanBodyBones.Head); if (h != null && Mathf.Abs(_pmTilt) > 0.05f) h.rotation = Quaternion.AngleAxis(_pmTilt, g.transform.forward) * h.rotation;
            if (!IsTiny(g)) TinyHead(g);   // (small: PokeRunner.TinyLife.cs has done it)
        }

        /// <summary>For the gaze patch: at you, as a point far along the line, so her eyes stay parallel.</summary>
        internal static bool PalmLook(Giantess g, out Vector3 at)
        {
            at = default; var me = Instance; if (me == null || !me.GpOn || me._gpG != g || g.animator == null) return false;
            var head = g.animator.GetBoneTransform(HumanBodyBones.Head); var cam = Camera.main; if (head == null || cam == null) return false;
            Vector3 to = cam.transform.position - head.position; if (to.sqrMagnitude < 1e-4f) return false;
            at = head.position + me.TinyGazeEase(g, to.normalized) * 7f * HipUnit(g); return true;
        }

        /// <summary>Her idle from its beginning. (Something of ours cut into its fidget: it would wait for that animation's end for ever, and never let anything else begin.)</summary>
        private static void IdleAnew(Giantess g)
        {
            var ai = g != null ? g.aiLogic : null; if (ai == null || !(ai.currentBehaviour is GiantessBehaviourStandIdle idle)) return;
            try { idle.BehaviourEnd(ai); idle.BehaviourStart(ai); idle.State(idle.InitialState); } catch (System.Exception e) { Log.LogWarning("[Palm] idle: " + e.Message); }
            if (g.animator != null && !g.animator.GetCurrentAnimatorStateInfo(0).IsName("Idle") && !g.animator.IsInTransition(0)) g.animator.CrossFadeInFixedTime("Idle", 0.5f, 0);
        }
    }
}
