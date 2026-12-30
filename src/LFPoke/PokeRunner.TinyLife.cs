using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo is alive (PokeRunner.Tiny.cs has the size and the carrying): a word about the stone, shock when it happens, a warning before
    /// she grows back, the twins' comments when she is near them, a giant foot beside her, a kiss blown at you. Texts are the game's own.
    /// </summary>
    public partial class PokeRunner
    {
        private static (string, DialogueExpression)[] One(string key, DialogueExpression e) => new[] { (key, e) };
        private void TinyHushSay(CharacterType ch, (string, DialogueExpression)[] pick) { AskHush(); SayIdle(ch, pick, queue: true); }

        // ---------------------------------------------------------------- the stone
        private static readonly (string, DialogueExpression)[] StoneFirst = {
            ("AKIPO_DIALOGUE_RECOIL_START_4", DialogueExpression.Smile),            // What a pretty glow…
            ("AKIPO_DIALOGUE_RECOIL_START_7", DialogueExpression.NeutralTilt),      // What in the world is this…
            ("AKIPO_DIALOGUE_HOUSE_START_3_1", DialogueExpression.NeutralTilt),     // I'm sensing some weird magic near you
        }, StoneMore = {
            ("AKIPO_DIALOGUE_LEVELSTART_GENERIC_3_1", DialogueExpression.Glowing),  // The magic is making my skin all tingly…
            ("AKIPO_DIALOGUE_GROW_END_15_1", DialogueExpression.Glowing),           // Oh wow… that tingling sensation…
        }, StoneBack = {
            ("AKIPO_DIALOGUE_GROW_START1_10", DialogueExpression.Shocked),          // I can feel it flowing!
            ("AKIPO_DIALOGUE_GROW_START1_6", DialogueExpression.Shocked),           // Oh, I can feel it!
        };
        // not the first time: she knows it by now
        private int _tinyTimes;
        private static readonly (string, DialogueExpression)[] StoneAgain = {
            ("AKIPO_DIALOGUE_WALKING_ACCIDENT_STOMP_5", DialogueExpression.NeutralTilt),        // This feels… familiar
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_MINIGAME_STEP_MORE_MORE", DialogueExpression.Smile), // Again?
        }, ShrinkAgain = {
            ("AKIPO_DIALOGUE_RECOIL_START_REPEAT_8", DialogueExpression.NeutralTilt),            // What's th… oh not again…
            ("AKIPO_DIALOGUE_RECOIL_START_REPEAT_10", DialogueExpression.NeutralTilt),           // Not again…
        }, SmallAgain = {
            ("AKIPO_DIALOGUE_WALKING_ACCIDENT_DEATH_REPEAT_6_1", DialogueExpression.Smile),      // So it happened again, huh?
            ("AKIPO_DIALOGUE_TITLE_RANDOM_11_1", DialogueExpression.Smile),                      // Sometimes I want to be little again…
            ("AKIPO_DIALOGUE_LEVELSTART_LONGDAY_5_1", DialogueExpression.Happy),                 // I could get used to this
        }, OnPurpose = {   // in turn
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_SHIELDBROKE_REPEAT_5_1", DialogueExpression.Happy),  // Now I know you're doing this on purpose, hehehe
            ("AKIPO_DIALOGUE_HOUSE_ARRIVE_REPEAT_6_1", DialogueExpression.Smile),                // I'm pretty sure you knew that this would happen again
            ("AKIPO_DIALOGUE_CRUCIBLE_GRAB_16", DialogueExpression.Happy),                       // All this for me? You shouldn't have!
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_HIGHTENSION_4", DialogueExpression.Embarrased), // I'm starting to think you really like teasing me…
        };
        private static readonly (string, DialogueExpression)[] NothingRed = {
            ("REDTWIN_DIALOGUE_LEYLINE_FAILURE_4_1", DialogueExpression.Shocked),       // Nothing happened! What gives?!
            ("REDTWIN_DIALOGUE_LEYLINE_FAILURE_3_1", DialogueExpression.NeutralTilt),   // It didn't work?
        }, NothingBlue = {
            ("BLUETWIN_DIALOGUE_LEYLINE_FAILURE_2_1", DialogueExpression.NeutralTilt),  // Hmmm... nothing happened
        };
        // while you rub it: with houses in between the twins only feel it; else they see it glow
        private static readonly (string, DialogueExpression)[] FeelsRed = {
            ("REDTWIN_DIALOGUE_HOUSE_START_1_1", DialogueExpression.NeutralTilt),       // Huh? Did you sense something? I thought I felt something strange
            ("REDTWIN_DIALOGUE_HOUSE_START_1_1", DialogueExpression.NeutralTilt),       // (the question: twice as often)
            ("REDTWIN_DIALOGUE_IDLE_LEYLINE_1_1", DialogueExpression.Happy),            // Hey! You found a leyline!
            ("REDTWIN_DIALOGUE_LEYLINE_START_2_1", DialogueExpression.Smile),           // I can feel the magic aura all the way up here~
        }, FeelsBlue = {
            ("BLUETWIN_DIALOGUE_IDLE_LEYLINE_2_1", DialogueExpression.NeutralTilt),     // You are near a leyline
            ("BLUETWIN_DIALOGUE_LEYLINE_START_4_1", DialogueExpression.Smile),          // I can feel the pulses of magic. Each wave, a building of potential
        }, SeesRed = {
            ("REDTWIN_DIALOGUE_LEYLINE_START_3_1", DialogueExpression.Smile),           // Mmm~ such a nice glow that it gives off
            ("REDTWIN_DIALOGUE_IDLE_LEYLINE_2_1", DialogueExpression.Happy),            // Ooo~ that's a leyline
        }, SeesBlue = {
            ("BLUETWIN_DIALOGUE_LEYLINE_START_3_1", DialogueExpression.Smile),          // Fascinating... the power it gives off, like it is pulling me in
            ("BLUETWIN_DIALOGUE_IDLE_LEYLINE_1_1", DialogueExpression.Smile),           // Oh, a leyline, how marvelous
        };
        private Giantess _slTwin; private float _slTwinNext = -99f;

        private bool StoneSeenBy(Giantess g)
        {
            var head = g.animator.GetBoneTransform(HumanBodyBones.Head); if (head == null || _stoneCol == null) return false; Vector3 from = head.position, to = _stoneCol.bounds.center + Vector3.up * _stoneCol.bounds.extents.y * 0.8f, way = to - from;
            foreach (var h in Physics.RaycastAll(from, way.normalized, way.magnitude, ~LayerMask.GetMask("Item", "ItemColliders"), QueryTriggerInteraction.Ignore))
                if (h.collider != _stoneCol && !h.transform.IsChildOf(_stone.transform) && h.collider.GetComponentInParent<Giantess>() == null && h.collider.GetComponentInParent<PlayerDriver>() == null) return false;
            return true;
        }

        /// <summary>One of the twins notices what you are doing there. False: neither is free, or it was not long ago.</summary>
        private bool StoneTwin()
        {
            if (Time.time < _slTwinNext) return false; var free = new System.Collections.Generic.List<Giantess>(); foreach (var x in AllGiantesses()) if (TwinFree(x)) free.Add(x); if (free.Count == 0) return false;
            var g = free[Random.Range(0, free.Count)]; bool red = g.dialogue.character == CharacterType.RedTwin, sees = StoneSeenBy(g); _slTwin = g; _slTwinNext = Time.time + 60f; Log.LogInfo($"[Stone] {g.dialogue.character} {(sees ? "sees" : "feels")} it");
            if (CanAnimate(g)) Notice(g, 1, 3, plain: true); SayIdle(g.dialogue.character, sees ? red ? SeesRed : SeesBlue : red ? FeelsRed : FeelsBlue, queue: true); return true;
        }

        /// <summary>Rubbed with the clock, and there was nothing to put right: one of the twins has been watching.</summary>
        private System.Collections.IEnumerator StoneNothing()
        {
            yield return new WaitForSeconds(1.2f); if (!InLobbyNow) yield break;
            var free = new System.Collections.Generic.List<Giantess>(); foreach (var x in AllGiantesses()) if (TwinFree(x)) free.Add(x); if (free.Count == 0) yield break;
            var g = _slTwin != null && free.Contains(_slTwin) ? _slTwin : free[Random.Range(0, free.Count)]; _slTwin = null; bool red = g.dialogue.character == CharacterType.RedTwin; Log.LogInfo($"[Stone] nothing to put right; {g.dialogue.character} has seen it");
            if (CanAnimate(g)) Notice(g, 1, 3, plain: true); SayIdle(g.dialogue.character, red ? NothingRed : NothingBlue, queue: true);
        }
        private int _slStage; private float _slNext = -99f;

        /// <summary>You rub the stone: she notices, then she feels it.</summary>
        private void StoneWords()
        {
            if (_stoneCharge <= 0f) { _slStage = 0; return; }
            if (_tinyBusy || _twAt > 0f) return; if (AsAsleep || _niSleeps) { _slStage = 2; return; }   // (asleep: she doesn't notice)
            if (_slStage == 0 && _stoneCharge > 0.12f)
            {
                _slStage = 1; if (Time.time < _slNext) { _slStage = 2; return; }
                _slNext = Time.time + 25f;
                if (!(TinyG is null) || _sgOn) { SayIdle(CharacterType.Akipo, StoneBack); _slStage = 2; return; }
                if (_stoneWay < 0) { _slStage = 2; if (_bdG is null) StoneTwin(); return; }   // (with the clock: Akipo has nothing to feel, but the twins may)
                Giantess g = null; foreach (var x in AllGiantesses()) if (IsAkipo(x)) g = x;
                if (g != null && CanAnimate(g)) Notice(g, 1, 3, plain: true);
                SayIdle(CharacterType.Akipo, _tinyTimes > 0 ? StoneAgain : StoneFirst);
            }
            else if (_slStage == 1 && _stoneCharge > 0.62f) { _slStage = 2; if (Random.value > 0.35f || !StoneTwin()) SayIdle(CharacterType.Akipo, StoneMore, queue: true); }
        }

        // ---------------------------------------------------------------- she shrinks
        private void TinyShockStart()
        {
            if (_tinyTimes++ > 0) { TinyHushSay(CharacterType.Akipo, ShrinkAgain); TinySmile(ExpressionEnum.NeutralAlt, ExpressionEnum.MouthO, 3f); return; }
            TinyHushSay(CharacterType.Akipo, One("AKIPO_DIALOGUE_LEVELSTART_ETERNALNIGHT_8_1", DialogueExpression.Shocked));   // Wait… what was that?!
            TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, 6f);
        }
        private void TinyShockEnd()
        {
            _daNext = Time.time + (_tinyTimes > 1 ? 8f : 14f);   // (the rainbow may still be at work in her: first she takes in what happened, then she dances)
            if (_tinyTimes > 1) { TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 4f); TinyShake(1.4f, 1.5f); 
                if (_tinyTimes == 2 || Random.value < 0.35f) SayIdle(CharacterType.Akipo, SmallAgain, queue: true);
                SayIdle(CharacterType.Akipo, new[] { OnPurpose[(_tinyTimes - 2) % OnPurpose.Length] }, queue: true); if (_tinyTimes == 2 || Random.value < 0.5f) TinyReply("hwc_crazy", 1.8f, false); return;   // and she has seen through you
            }
            TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthA, 4f);
            TinyShake(1.6f, 2f); TinyReply("hwc_look_surprised", 4f, false);   // (where is she?)
            SayIdle(CharacterType.Akipo, new[] { ("AKIPO_DIALOGUE_ENDGAME_TERRIBLE_RESULT_5_1", DialogueExpression.Shocked), ("AKIPO_DIALOGUE_TITLE_RANDOM_13_1", DialogueExpression.Shocked) }, queue: true);   // Hey… what happened? / Oh my goodness!
            SayIdle(CharacterType.Akipo, new[] { ("AKIPO_DIALOGUE_LEVELSTART_LONGDAY_3_1", DialogueExpression.Shocked), ("AKIPO_DIALOGUE_LEVELSTART_LONGDAY_2_1", DialogueExpression.Shocked) }, queue: true);   // This town is so big! / What a big place!
        }

        // ---------------------------------------------------------------- she is about to grow back
        private const float AgFirst = 2.2f;   // seconds from her fright to the first burst in your arms
        private float _twAt = -1f, _twLoose = -1f, _twGo = -1f;
        private static readonly (string, DialogueExpression)[] WarnFirst = {
            ("AKIPO_DIALOGUE_TITLE_RANDOM_18_1", DialogueExpression.Shocked),          // Oh my goodness! I'm about to grow!
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_19_1", DialogueExpression.Shocked),   // What in the world? I'm feeling a growth spurt!
            ("AKIPO_DIALOGUE_GROW_START1_1", DialogueExpression.Shocked),              // I can't hold it back anymore!
            ("AKIPO_DIALOGUE_GROW_START1_11", DialogueExpression.Shocked),             // The magic's about to be released!
        }, WarnLast = new[] { "2", "7", "9", "10", "12" }.Select(n => ("AKIPO_DIALOGUE_GROW_START2_" + n, DialogueExpression.Screaming)).ToArray();   // Stand back now! Get away! Run away! Run away from me! Watch my feet!

        /// <summary>Every frame once it is time; true = now.</summary>
        private bool TinyWarn()
        {
            float now = Time.time;
            if (_twAt < 0f)
            {
                _twAt = now; TinyLifeEnd();
                Log.LogInfo($"[Tiny] she feels it coming ({(TinyInArms ? "in your arms" : "standing")})");
                TinyHushSay(CharacterType.Akipo, WarnFirst); TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthA, 20f);
                return false;
            }
            if (_rpOn) { _rpLet = true; return false; }   // the twin puts her down first
            if (TinyInArms) { if (now - _twAt < AgFirst || ArmsGrow(TinyG)) return false; Log.LogInfo("[Tiny] too big to hold: down with her"); TinyDrop(); }
            if (_twLoose < 0f) { _twLoose = now; TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthA, 20f); }
            if (_twGo < 0f)
            {
                if (now - _twAt < 3f || now - _twLoose < 0.7f) return false;
                _twGo = now + 2f; TinyHushSay(CharacterType.Akipo, WarnLast);
                return false;
            }
            return now >= _twGo;
        }
        private void TinyWarnReset() { _twAt = _twLoose = _twGo = _agAt = -1f; }

        private float _agAt = -1f; private int _agDone; private float[] _agSize;
        /// <summary>Midnight while you hold her: burst by burst she grows there (on your palm three, in your arms two), then she is too big. True: still at it.</summary>
        private bool ArmsGrow(Giantess g)
        {
            if (_agAt < 0f)
            {
                _agAt = Time.time; _agDone = 0; float s = _szMul;
                _agSize = _pkPalm ? new[] { s, Mathf.Max(s, PgSize[1]), Mathf.Max(s, PgSize[2]), Mathf.Max(s, PgSize[3]) } : Tall ? new[] { s, s * 1.1f, s * 1.2f } : new[] { s, s * 1.2f, s * 1.45f };
            }
            float t = Time.time - _agAt; int last = _agSize.Length - 1; if (t >= last * PgEach + 0.3f) return false;
            int i = Mathf.Min((int)(t / PgEach), last - 1); float k = Mathf.Clamp01((t - i * PgEach) / PgRise);
            if (i >= _agDone)
            {
                _agDone = i + 1; TinySmile(ExpressionEnum.Shock, i == last - 1 ? ExpressionEnum.MouthA : ExpressionEnum.MouthO, 2f); Sig("Jolt", 0.5f);
                Log.LogInfo($"[Tiny] she grows in your {(_pkPalm ? "hand" : "arms")}: {TinyMetres * _agSize[i + 1]:0.00} m");
                try { g.fresnelAnimation?.ApplyGrowthSmallBurst(); g.sfxManager?.PlayGrowthImpactSmall(); } catch { }
            }
            float over = 1f + (_pkPalm ? 0.1f : 0.04f) * Mathf.Sin(k * Mathf.PI) * k;   // a little too far, and back
            _szMul = Mathf.Lerp(_agSize[i], _agSize[i + 1], Mathf.SmoothStep(0f, 1f, k)) * over; g.scale = TinyMetres / TinyUnits * _szMul; try { g.UpdateScale(); } catch { }
            return true;
        }

        private static readonly (string, DialogueExpression)[] GrownBack = {
            ("AKIPO_DIALOGUE_GROW_END_52_1", DialogueExpression.Glowing),    // Okay… that was… wow…
            ("AKIPO_DIALOGUE_GROW_END_27_1", DialogueExpression.Glowing),    // Oh my… I got a little light-headed
            ("AKIPO_DIALOGUE_GROW_END_21_1", DialogueExpression.OpenSmile),  // What a rush! I can't get over that amazing feeling
        };

        // ---------------------------------------------------------------- small and at ease: who she looks at, the twins, a kiss, a giant foot
        private Coroutine _tlRun; private Transform _tlLook; private float _tlKissAt = -1f, _tlKissNext = -99f, _tlCloseNext = -99f, _tlSeen = -99f, _tlTwinNext = -99f, _tlTwinTick; private int _tlRound; private float _tlTwinLog;

        /// <summary>For the gaze patch: a point far along the line, so her eyes stay parallel.</summary>
        internal static bool TinyLook(Giantess g, out Vector3 at)
        {
            at = default; var me = Instance;
            if (me == null || !IsTiny(g) || me._tinyBusy || g.animator == null) return false;
            var head = g.animator.GetBoneTransform(HumanBodyBones.Head); var cam = Camera.main; if (head == null || cam == null) return false;
            if (TinyInArms && !me._pkPalm) return me.ArmsGaze(g, head, cam, out at);
            var who = me._rpOn && me._rpG != null ? me._rpG.animator.GetBoneTransform(HumanBodyBones.Head) : me._tlLook;
            Vector3 to = (who != null ? who.position : me.YouEye(cam)) - head.position;
            if (who == null && to.magnitude > 12f || to.sqrMagnitude < 1e-4f) return false;
            at = head.position + me.TinyGazeEase(g, to.normalized) * 6f; return true;
        }

        // In your arms your eyes are a hand's breadth from hers: aimed at the point itself, every centimetre her head moves is degrees, and it trembles.
        // So the same as elsewhere: a direction, eased, and the point far along it. Eased as seen from her body, so that it turns with you.
        // Now at you, now about her as you carry her along; while somebody speaks, at you.
        private Vector3 _agDir, _agVel, _agRaw; private int _agFrame = -99; private float _agNext, _agYaw, _agPitch; private bool _agAway;
        private Vector3 ArmsWander(Giantess g, Vector3 you)
        {
            float now = Time.time; bool talk = DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress;
            if (talk) { _agAway = false; _agNext = Mathf.Max(_agNext, now + 1f); }
            else if (now >= _agNext)
            {
                _agAway = !_agAway || Random.value < 0.5f; _agNext = now + (_agAway ? Random.Range(2f, 5f) : Random.Range(2f, 4f));
                if (_agAway) { float was = _agYaw; for (int i = 0; i < 4 && (i == 0 || Mathf.Abs(_agYaw - was) < 20f); i++) _agYaw = Random.Range(-55f, 55f); _agPitch = Random.Range(-18f, 22f); }   // (somewhere else than before)
            }
            Vector3 ahead = Flat(g.transform.forward).normalized; if (!_agAway || ahead == Vector3.zero) return you;
            return Quaternion.AngleAxis(_agYaw, Vector3.up) * Quaternion.AngleAxis(-_agPitch, Vector3.Cross(Vector3.up, ahead)) * ahead;
        }
        private bool ArmsGaze(Giantess g, Transform head, Camera cam, out Vector3 at)
        {
            at = default; Vector3 to = cam.transform.position - head.position; if (to.sqrMagnitude < 1e-4f) return false;
            if (_agFrame != Time.frameCount)
            {
                _agRaw = g.transform.InverseTransformDirection(to.normalized); if (Time.frameCount - _agFrame > 3) { _agAway = false; _agNext = Time.time + Random.Range(2f, 4f); }   // (just taken up: at you first)
                Vector3 want = g.transform.InverseTransformDirection(ArmsWander(g, to.normalized));
                if (Time.frameCount - _agFrame > 3) { var am = g.attentionManager; Vector3 now = am != null ? am.currentLookTransform.direction : Vector3.zero; _agDir = now.sqrMagnitude > 0.5f ? g.transform.InverseTransformDirection(now.normalized) : want; _agVel = Vector3.zero; }
                _agFrame = Time.frameCount; if (Vector3.Dot(_agDir, want) < -0.7f) want = Vector3.Slerp(_agDir, (want + Vector3.forward).normalized, 0.6f);
                var n = Vector3.SmoothDamp(_agDir, want, ref _agVel, 0.45f); if (n.sqrMagnitude > 1e-4f) _agDir = n.normalized;
            }
            at = head.position + g.transform.TransformDirection(_agDir) * 6f; return true;
        }

        private Quaternion _ajWas; private Vector3 _ajTurn, _ajRawWas; private float _ajFrom, _ajMost, _ajRawMost, _ajLog; private int _ajFlips, _ajFrame = -99;
        /// <summary>Debug mode, right after she is placed in your arms: does her head tremble (turning to and fro from frame to frame)? The log says what was going on.</summary>
        private void ArmsTremble(Giantess g)
        {
            var h = g.animator.GetBoneTransform(HumanBodyBones.Head); if (h == null || _ajFrame == Time.frameCount) return;
            Quaternion q = Quaternion.Inverse(g.transform.rotation) * h.rotation; bool on = Time.frameCount - _ajFrame == 1; _ajFrame = Time.frameCount;
            if (on)
            {
                (q * Quaternion.Inverse(_ajWas)).ToAngleAxis(out float a, out var axis); if (a > 180f) a -= 360f; Vector3 turn = float.IsInfinity(axis.x) ? Vector3.zero : axis * a;
                if (turn.magnitude > 0.3f && _ajTurn.magnitude > 0.3f && Vector3.Dot(turn, _ajTurn) < 0f) { _ajFlips++; _ajMost = Mathf.Max(_ajMost, turn.magnitude); }
                _ajTurn = turn; _ajRawMost = Mathf.Max(_ajRawMost, Vector3.Angle(_agRaw, _ajRawWas));
            }
            _ajWas = q; _ajRawWas = _agRaw;
            if (on && Time.time - _ajFrom < 1f) return;
            if (on && _ajFlips >= 6 && Time.time > _ajLog)
            {
                _ajLog = Time.time + 3f; var am = g.attentionManager; var st = g.animator.GetCurrentAnimatorStateInfo(0);
                Log.LogInfo($"[Tiny] her head trembles in your arms: {_ajFlips} times a second, up to {_ajMost:0.0} deg a frame; way to your eyes jumps {_ajRawMost:0.0} deg; attention {(am != null ? am.currentAttentionAura.callId : -1)}, rig {(am != null && am.headRig != null ? am.headRig.weight : -1f):0.00}, aim {(am != null && am.multiAimConstraint != null ? am.multiAimConstraint.weight : -1f):0.00}, no turn {g.animator.GetFloat("DisableTurn"):0.00}, idle {st.IsName("Idle")}, changing {g.animator.IsInTransition(0)}, nod {_tnBob:0.0}, held {_tnW:0.00}, talks {DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress}");
            }
            _ajFrom = Time.time; _ajFlips = 0; _ajMost = _ajRawMost = 0f;
        }

        private Vector3 _tgDir, _tgVel; private int _tgFrame = -99;
        /// <summary>Her head turns from one thing to the next as a head does: it gets going, and slows down. (The game eases only when a new kind
        /// of attention begins; within one it jumps.)</summary>
        private Vector3 TinyGazeEase(Giantess g, Vector3 to)
        {
            if (_tgFrame == Time.frameCount) return _tgDir;
            if (Time.frameCount - _tgFrame > 3 || _tgDir == Vector3.zero) { _tgDir = g.attentionManager != null ? g.attentionManager.currentLookTransform.direction.normalized : g.transform.forward; _tgVel = Vector3.zero; if (_tgDir == Vector3.zero) _tgDir = g.transform.forward; }
            _tgFrame = Time.frameCount;
            if (Vector3.Dot(_tgDir, to) < -0.7f) to = Vector3.Slerp(_tgDir, (to + g.transform.forward).normalized, 0.6f);   // round the front, not through her neck
            var n = Vector3.SmoothDamp(_tgDir, to, ref _tgVel, _evQuick, _evQuick < 0.9f ? 1.6f : 1f);
            if (n.sqrMagnitude > 1e-4f) _tgDir = n.normalized;
            return _tgDir;
        }

        private void TinyLookAt(Transform t) { _tlLook = t; try { if (TinyG != null) TinyG.attentionManager?.ForceRefresh(); } catch { } }

        private void TinyLifeEnd()
        {
            if (_tlRun != null) StopCoroutine(_tlRun); AsGroundOff();
            TmHalt(); _tlRun = null; _tlLook = null; _tlKissAt = -1f; _tfOn = false; _tfReach = false; _thUntil = -1f; _tgIdle = _tgStop = _poSleepy = _tqReach = _wdOn = false; _slAt = -1f;
            TinyKissStop();
        }

        /// <summary>Every frame while she is small and nothing else is going on with her.</summary>
        private void TinyLife()
        {
            var g = TinyG; var cam = Camera.main; if (g == null || cam == null || _twAt > 0f || _rpOn || GpMini) return;
            if (_szMul != 1f) { SizedLife(g); if (Pocket) PocketTwins(g, cam); return; }
            if (Time.time >= _tlTwinTick) { _tlTwinTick = Time.time + 0.5f; TinyTwins(g, cam); }
            TinyStill(cam); EvTick(g, cam);
            if (TinyInArms || _tpTouch) TqSeen();
            if (TinyInArms || _tlRun != null || _lpOn) { _tlKissAt = -1f; return; }
            if (_tpTouch) { _tlKissAt = -1f; return; }
            if (_loOn) _tmArrived = false; TinyArrived(g); if (_tlRun != null) return;
            TinyPickWatch(g); if (_rpOn) return;
            TinyActs(g, cam); if (_tlRun != null) return;
            // you stay with her and look at her: a kiss (she has to be as fond of you as can be, or to have had the love potion)
            Vector3 to = cam.transform.position - g.GetPosition(), flat = Flat(to);
            bool close = flat.magnitude < (_loOn ? 1.5f : 1.15f) && Mathf.Abs(cam.transform.position.y - g.GetPosition().y - 1.5f) < 0.45f;   // face to face
            bool with = KissMay && _poKind == Potion.None && Time.time > (close ? _tlCloseNext : _tlKissNext) && !TmBusy && flat.magnitude > 0.35f && flat.magnitude < 3.5f && Mathf.Abs(to.y) < 3f && !InputTaken
                        && Vector3.Angle(g.transform.forward, flat) < 50f && Vector3.Angle(cam.transform.forward, g.GetPosition() + Vector3.up * 1.3f - cam.transform.position) < (_loOn ? 50f : 20f)
                        && (DialogueManager.Instance == null || !DialogueManager.Instance.IsInProgress);
            if (!with) { _tlKissAt = -1f; return; }
            if (_tlKissAt < 0f) _tlKissAt = Time.time + (_loOn ? 0.8f : 3f);
            if (Time.time < _tlKissAt) return;
            _tlKissAt = -1f; if (close) { _tlCloseNext = Time.time + 40f; _tlKissNext = Mathf.Max(_tlKissNext, Time.time + 20f); } else _tlKissNext = Time.time + 40f;
            if (_loOn) { _loKissed = true; _tlCloseNext = Time.time + 13f; _tlKissNext = Time.time + 16f; }   // (counted from the beginning of this one)
            _tlRun = StartCoroutine(close ? TinyCloseKissRun(g) : TinyKissRun(g));
        }

        private bool KissFond => AffectionOf(CharacterType.Akipo) >= 0.999f;   // the top affection level (7)
        private bool KissMay => Time.time < _poLove || KissFond;

        /// <summary>A twin who just stands (or sits) about in the lobby.</summary>
        private bool TwinFree(Giantess x) => TwinThere(x) && !TdAsleep(x);
        /// <summary>The same, awake or asleep (PokeRunner.TwinDoze.cs).</summary>
        private bool TwinThere(Giantess x) => IsTwinGts(x) && x.animator != null && !IsGrowing(x) && !Crawling.Contains(x)
            && (x.aiLogic?.currentBehaviour is GiantessBehaviourLobbyTwinsIdle || x.aiLogic?.currentBehaviour is GiantessBehaviourStandIdle);

        // ---- the twins see her
        private void TinyTwins(Giantess g, Camera cam)
        {
            if (Time.time < _tlTwinNext || _tfOn || _tkClose && !_siOn && !_asGround) return;   // (not into a kiss)
            Vector3 at = TinyInArms ? cam.transform.position : g.GetPosition(); Giantess red = null, blue = null; bool near = false;
            foreach (var x in AllGiantesses())
            {
                if (!TwinFree(x)) continue;
                if (x.dialogue.character == CharacterType.RedTwin) red = x; else blue = x;
                near |= Flat(x.GetPosition() - at).magnitude < 1.2f * HipUnit(x);
            }
            string state = $"red {(red != null ? $"{Flat(red.GetPosition() - at).magnitude / HipUnit(red):0.0}" : "busy")}, blue {(blue != null ? $"{Flat(blue.GetPosition() - at).magnitude / HipUnit(blue):0.0}" : "busy")}";
            if (_debug.Value && Time.time >= _tlTwinLog) { _tlTwinLog = Time.time + 5f; Log.LogInfo($"[Tiny] twins (hip heights away): {state}"); }
            if (!near || red == null || blue == null) return;
            _tlTwinNext = Time.time + 300f; _tlSeen = Time.time + 16f;
            if (AsAsleep)   // she sleeps on: the two talk about her, she doesn't answer
            {
                Log.LogInfo("[Tiny] the twins see her asleep"); AskHush();
                SayIdle(CharacterType.BlueTwin, One("BLUETWIN_DIALOGUE_HOUSE_IDLE_2", DialogueExpression.Neutral), true);        // This magic is wild… I had no idea you could get so small
                SayIdle(CharacterType.RedTwin, One("REDTWIN_DIALOGUE_HOUSE_ARRIVE_2_3", DialogueExpression.Smug), true); return;   // Somehow, I think that makes you even cuter~
            }
            int n = _tlRound++ % 3;
            Log.LogInfo($"[Tiny] the twins see her (round {n + 1})");
            AskHush();
            CharacterType R = CharacterType.RedTwin, B = CharacterType.BlueTwin, A = CharacterType.Akipo;
            if (n == 0)
            {
                SayIdle(R, One("REDTWIN_DIALOGUE_HOUSE_ARRIVE_2_1", DialogueExpression.Shocked), true);           // Whaaat?! Look at how tiny you are!
                SayIdle(B, One("BLUETWIN_DIALOGUE_HOUSE_ARRIVE_2_2", DialogueExpression.Shocked), true);          // Gasp! No way! You shrank so unbelievably small!
                SayIdle(A, One("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_LOWTENSION_1", DialogueExpression.Embarrased), true);   // I'm okay, but I will admit you're making me a little embarrassed…
            }
            else if (n == 1)
            {
                SayIdle(B, One("BLUETWIN_DIALOGUE_HOUSE_IDLE_2", DialogueExpression.Neutral), true);              // This magic is wild… I had no idea you could get so small
                SayIdle(R, One("REDTWIN_DIALOGUE_HOUSE_IDLE_5", DialogueExpression.Smug), true);                  // I'm almost jealous, now you get to look up at a bigger, more beautiful me
                SayIdle(A, One("AKIPO_DIALOGUE_ATTACK_STOMP_TOOSMALL_3_2", DialogueExpression.Smug), true);         // I guess I'll have to be bigger next time
            }
            else
            {
                SayIdle(R, One("REDTWIN_DIALOGUE_HOUSE_ARRIVE_REPEAT_1_1", DialogueExpression.Happy), true);      // You are so tiny again! I simply can't get over how adorable you are
                SayIdle(R, One("REDTWIN_DIALOGUE_HOUSE_ARRIVE_2_3", DialogueExpression.Smug), true);              // Somehow, I think that makes you even cuter~
                SayIdle(A, One("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_LOWTENSION_3", DialogueExpression.Embarrased), true);   // I'm starting to wonder if you like teasing me, like how I tease you
            }
            StartCoroutine(TinyTwinsFace(g, n, red)); OwnMeet(n == 1 ? 15f : 8f); if (n == 1) { _moFace = red.animator.GetBoneTransform(HumanBodyBones.Head); TinyReply("hwc_arguing", 6.8f, false); }   // (she won't have that)
        }

        /// <summary>Her side of it: up at them, a shake of the head (or a shy nod), then back to you.</summary>
        private IEnumerator TinyTwinsFace(Giantess g, int round, Giantess red)
        {
            var up = red.animator.GetBoneTransform(HumanBodyBones.Head); if (_tlRun == null && !TinyInArms) TinyLookAt(up);
            TinySmile(round == 2 ? ExpressionEnum.EmbarrasedMin : ExpressionEnum.Shock, round == 2 ? ExpressionEnum.MouthSmile : ExpressionEnum.MouthO, 3f);
            yield return new WaitForSeconds(3.5f);
            if (!IsTiny(g) || _tinyBusy || _twAt > 0f) { if (_tlLook == up) _tlLook = null; yield break; }
            if (round == 2) TinyNodYes(1.6f); else TinyShake(1.8f, 3f);
            TinySmile(ExpressionEnum.EmbarrasedMin, ExpressionEnum.MouthSmile, 5f);
            yield return new WaitForSeconds(3f);
            if (IsTiny(g) && (_tlRun == null || _tlLook == up)) TinyLookAt(null);
        }

        // ---- a kiss blown at you
        private static AnimationClip _tkClip; private bool _tkClose;
        private PlayableGraph _tkGraph; private AnimationPlayableOutput _tkOut;

        private IEnumerator TinyKissRun(Giantess g)
        {
            yield return null;   // (so that _tlRun is set before it may be cleared)
            _tkClip = TinyClipOf("hwc_blow_a_kiss");
            if (_tkClip == null) { _tlRun = null; yield break; }
            Log.LogInfo("[Tiny] she blows you a kiss");
            if (TinyKissSay(BlowBefore)) yield return new WaitForSeconds(0.9f);
            if (g == null) { _tlRun = null; yield break; }
            HoldFidgets(g); FoursLimbs(g, true);
            _tkGraph = PlayableGraph.Create("HWC.Kiss"); _tkGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var p = AnimationClipPlayable.Create(_tkGraph, _tkClip); p.SetApplyFootIK(false); p.SetApplyPlayableIK(false);
            _tkOut = AnimationPlayableOutput.Create(_tkGraph, "kiss", g.animator); _tkOut.SetSourcePlayable(p); _tkOut.SetWeight(0f); _tkGraph.Play();
            float len = _tkClip.length; bool lips = false, smile = false, said = false, sent = false; float nearL = 9f, nearR = 9f;
            TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, len);
            for (float t = 0f; t < len && g != null && _tkGraph.IsValid(); t += Time.deltaTime)
            {
                HoldFidgets(g);
                _tkOut.SetWeight(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(t, len - t) / 0.35f)));
                if (!lips && t > len * 0.22f) { lips = true; TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthU, len); }
                if (!said && t > len * 0.8f) { said = true; TinyKissSay(BlowAfter); }
                if (!sent && t > 0.4f)
                {   // the hand that was at her lips goes out to you: the heart leaves it
                    var head = g.animator.GetBoneTransform(HumanBodyBones.Head); var l = g.animator.GetBoneTransform(HumanBodyBones.LeftHand); var r = g.animator.GetBoneTransform(HumanBodyBones.RightHand);
                    if (head != null && l != null && r != null)
                    {
                        float dl = (l.position - head.position).magnitude, dr = (r.position - head.position).magnitude; nearL = Mathf.Min(nearL, dl); nearR = Mathf.Min(nearR, dr);
                        bool left = nearL < nearR; float d = left ? dl : dr, near = left ? nearL : nearR; bool off = near < 0.35f && d > near + 0.12f;
                        if (off || t > len * 0.6f)
                        {
                            sent = true; KissSmack(g); StartCoroutine(KissMarkLater(1.3f, 0.8f)); TinyHeartTo(off ? (left ? l : r).position : head.position + g.transform.forward * 0.15f);
                            if (_debug.Value) Log.LogInfo($"[Tiny] the heart flies at {t:0.0} of {len:0.0} s ({(off ? "from her hand" : "hand not seen at her lips")}, nearest {near:0.00} m)");
                        }
                    }
                }
                if (!smile && t > len * 0.55f) { smile = true; TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, len * 0.45f + 1.5f); }
                yield return null;
            }
            _tlRun = null; TinyKissStop(); TinyKissSeen(g);
        }

        /// <summary>One little heart flies from her to you, grows on its way and fades before your eyes.</summary>
        private void TinyHeartTo(Vector3 from)
        {
            var cam = Camera.main; if (!_heartsOn.Value || cam == null) return;
            var ps = Hearts(); if (ps == null) return;
            Vector3 way = cam.transform.position - cam.transform.up * 0.06f - from; float far = way.magnitude; if (far < 0.4f) return;
            float life = Mathf.Clamp(far / 1.5f, 1.1f, 2.4f);
            ps.Emit(new ParticleSystem.EmitParams { position = from, velocity = way / far * (far - 0.3f) / life, startSize = 0.16f, startLifetime = life, startColor = new Color(1f, 0.45f, 0.72f, 1f) }, 1);
        }

        /// <summary>Your lips part: one little heart rises between you, beside her cheek.</summary>
        private void TinyHeartUp(Transform head)
        {
            var cam = Camera.main; if (!_heartsOn.Value || cam == null || head == null) return;
            var ps = Hearts(); if (ps == null) return;
            var c = cam.transform; Vector3 to = head.position - c.position; float d = Mathf.Max(0.22f, to.magnitude * 0.75f);   // just before her face
            ps.Emit(new ParticleSystem.EmitParams { position = c.position + to.normalized * d + c.right * d * 0.22f - c.up * d * 0.08f, velocity = (c.up * 0.16f + c.right * 0.04f) * d,
                startSize = d * (_blHeld ? 0.5f : 0.2f), startLifetime = 2.4f, startColor = new Color(1f, 0.45f, 0.72f, 1f) }, 1);
        }

        // ---- while she kisses you, you stay: no step away, and your eyes come back to her face
        private int _khFrame = -9; private Vector3 _khPos; private Vector3? _khRot;
        /// <summary>Every frame of the kiss. (It ends by itself when this is no longer called.)</summary>
        private void KissHold()
        {
            var pl = PlayerDriver.LocalPlayer; if (pl == null || pl.footGrabbed || pl.controller == null) return;
            if (Time.frameCount - _khFrame > 2) { _khPos = pl.transform.position; _khRot = null; }
            _khFrame = Time.frameCount;
            var v = pl.controller.m_Velocity; pl.controller.m_Velocity = new Vector3(0f, Mathf.Min(0f, v.y), 0f);
            Vector3 back = _khPos - pl.transform.position; back.y = Mathf.Min(0f, back.y);   // (gravity still works: never lifted)
            if (back.sqrMagnitude < 1e-6f) return;
            if (back.magnitude > 1.5f) { _khPos = pl.transform.position; return; }   // (something else moved you)
            var off = _solidOff; off.Clear();
            foreach (var c in _solid.Values) if (c != null && c.enabled) { c.enabled = false; off.Add(c); }
            try { pl.controller.m_CharacterController.Move(back); } catch { }
            foreach (var c in off) c.enabled = true;
        }

        /// <summary>After the game turned your view: the mouse only moves it a little, and it is drawn to her face.</summary>
        internal static void KissView(PlayerDriver pl)
        {
            var me = Instance; if (me == null || Time.timeScale <= 0f || pl != PlayerDriver.LocalPlayer || Time.frameCount - me._khFrame > 2 || pl.footGrabbed) return;
            var g = TinyG; var head = g != null && g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null; if (head == null) return;
            var f = HarmonyLib.Traverse.Create(pl).Field("realRotation"); Vector3 now = f.GetValue<Vector3>(), was = me._khRot ?? now;
            Vector3 rot = was + (now - was) * 0.2f, look = pl.cameraTransform.forward, to = head.position + Vector3.up * 0.06f * _szMul - pl.cameraTransform.position;
            if (Flat(to).magnitude > 0.05f && Flat(look).sqrMagnitude > 1e-4f)
            {
                float k = 1f - Mathf.Exp(-4f * Time.deltaTime);
                rot.y += (Vector3.SignedAngle(Flat(look), Flat(to), Vector3.up) + now.y - rot.y) * k;
                rot.x += (-Mathf.Asin(Mathf.Clamp(to.normalized.y, -0.6f, 0.6f)) * Mathf.Rad2Deg - rot.x) * k;
            }
            me._khRot = rot; f.SetValue(rot);
            HarmonyLib.Traverse.Create(pl).Method("UpdateAimRealRotation", new[] { typeof(Vector3) }, new object[] { rot }).GetValue();
        }

        private static readonly (string, DialogueExpression)[] CloseBefore = {
            ("AKIPO_DIALOGUE_EVENT_LAP_RESTART_MAIDEN", DialogueExpression.Smile),                    // Come closer, I want you near me
            ("AKIPO_DIALOGUE_EVENT_LAP_INTRO_F_2", DialogueExpression.Embarrased),                    // I'll be gentle… hold still…
            ("AKIPO_DIALOGUE_EVENT_PET_INTRO_I_2", DialogueExpression.Smile),                         // Shall I offer you a small reward?
        }, CloseAfter = {
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_RESULT_TENSION_2", DialogueExpression.Embarrased),        // Oh goodness, my heart is still racing a little
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_RESULT_PERFECT_3", DialogueExpression.Embarrased),        // Ah, my precious little heart is still pounding like crazy!
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_MINIGAME_STEP_FOLLOWUP_3", DialogueExpression.Embarrased),// Hehe… you know, I never expected to be this close
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_START_F_CARETAKER_1", DialogueExpression.Embarrased),     // Hehe… this is more personal than I usually allow
        }, BlowBefore = {
            ("AKIPO_DIALOGUE_HOUSE_ATTACK_TIMEUP_STOMP_3", DialogueExpression.Smile),                 // Just for you
            ("AKIPO_DIALOGUE_ENDGAME_START_QUICK_5_1", DialogueExpression.Happy),                     // Look at me! Hehe~
        }, BlowAfter = {
            ("AKIPO_DIALOGUE_GROW_END_50_3", DialogueExpression.Smile),                               // Awww… did I see you blushing?
            ("AKIPO_DIALOGUE_GROW_END_44_1", DialogueExpression.Happy),                               // You are so cute!
            ("AKIPO_DIALOGUE_HOUSE_ARRIVE_REPEAT_9_4", DialogueExpression.Happy),                     // Hehehe~
        };
        private readonly Dictionary<(string, DialogueExpression)[], int> _tkSaid = new Dictionary<(string, DialogueExpression)[], int>();
        /// <summary>Before or after a kiss: the first time always, later more often than not; never the same words twice running.</summary>
        private bool TinyKissSay((string, DialogueExpression)[] lines)
        {
            if (Time.time < _poLove) { if (lines == CloseAfter || lines == BlowAfter) LoveSay(); return false; }   // (in love she kisses too often for that)
            bool again = _tkSaid.TryGetValue(lines, out int last); if (again && Random.value > 0.65f) return false;
            int i = again ? (last + Random.Range(1, lines.Length)) % lines.Length : Random.Range(0, lines.Length);
            _tkSaid[lines] = i; SayIdle(CharacterType.Akipo, new[] { lines[i] }, true); return true;
        }

        private bool _tkTwo; private static readonly Vector2[] KissTwoAt = { new Vector2(0f, 0f), new Vector2(0.2f, 0.1f), new Vector2(0.33f, 0.14f), new Vector2(0.7f, 0.68f), new Vector2(0.74f, 0.7f), new Vector2(0.82f, 0.8f), new Vector2(1f, 1f) };   // the same moments in the shorter clip
        private static float TmMap(Vector2[] m, float x) { for (int i = 1; i < m.Length; i++) if (x <= m[i].x) return Mathf.Lerp(m[i - 1].y, m[i].y, (x - m[i - 1].x) / (m[i].x - m[i - 1].x)); return m[m.Length - 1].y; }
        private const float KissGap = 0.27f;   // her head to your eyes when the lips meet (m)
        /// <summary>You stand face to face: she comes up to you, up on her toes, and kisses you.</summary>
        private IEnumerator TinyCloseKissRun(Giantess g)
        {
            yield return null;
            var clip = TinyClipOf("hwc_kiss"); if (clip == null) { _tlRun = null; yield break; }
            bool two = TinyClipOf("hwc_kiss_two") != null && !_tkTwo; _tkTwo = two; if (two) clip = TinyClipOf("hwc_kiss_two");   // (the two of them by turns)
            Log.LogInfo("[Tiny] she kisses you" + (two ? " (the short one)" : ""));
            TinySmile(LoveEye(ExpressionEnum.EmbarrasedMin), ExpressionEnum.MouthSmile, 4f);
            if (TinyKissSay(CloseBefore)) yield return new WaitForSeconds(1.4f);
            var eye = Camera.main;
            if (g == null || eye == null || Flat(eye.transform.position - g.GetPosition()).magnitude > 1.7f) { Log.LogInfo("[Tiny] you went away: no kiss"); _tlRun = null; if (g != null) MoLeft(); yield break; }
            _tmStop = 0.62f;   // the last step
            for (float t = 0f; t < 2f && Camera.main != null; t += Time.deltaTime) { KissHold(); if (t > 0.3f && !_tmGoing && _tmV <= 0f) break; yield return null; }
            _tmStop = -1f;
            for (float t = 0f; t < 1f && TmBusy; t += Time.deltaTime) { KissHold(); yield return null; }
            if (g == null || TmBusy) { _tlRun = null; yield break; }
            _tkClose = true; HoldFidgets(g); FoursLimbs(g, true);
            _tkGraph = PlayableGraph.Create("HWC.Kiss"); _tkGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var p = AnimationClipPlayable.Create(_tkGraph, clip); p.SetApplyFootIK(false); p.SetApplyPlayableIK(false);
            _tkOut = AnimationPlayableOutput.Create(_tkGraph, "kiss", g.animator); _tkOut.SetSourcePlayable(p); _tkOut.SetWeight(0f); _tkGraph.Play();
            float len = clip.length; int step = 0, pecks = _loOn && !_snKiss ? Random.Range(2, 4) + Mathf.Min(2, _loRows) : 0, peck = 0; float pk = 0f, lo = two ? 0.62f : 0.66f, hi = two ? 0.78f : 0.765f; bool smacked = false, again = false; p.SetSpeed(0);   // lo, hi: her lips on yours, and just off them (parts of the clip)
            for (float t = 0f; t < len && g != null && _tkGraph.IsValid(); t += Time.deltaTime)
            {
                if (step == 2 && peck < pecks && (again || t / len >= hi))
                {   // in love: back again, and again, quicker and quicker
                    again = true; pk += Time.deltaTime / PeckLen(peck);   // (t stands still meanwhile; asked anew every frame, rounding let her head jump between two places)
                    HoldFidgets(g); KissHold(); _tkOut.SetWeight(1f); p.SetTime(len * Mathf.Lerp(hi, lo, 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * Mathf.Clamp01(pk))));
                    if (!smacked && pk > 0.6f) { smacked = true; KissSmack(g); KissMark(0.7f); TinyHeartUp(g.animator.GetBoneTransform(HumanBodyBones.Head)); Sig("Stroke", 0.4f); TinySmile(peck % 2 == 0 ? ExpressionEnum.Smug : ExpressionEnum.Happy, ExpressionEnum.MouthU, 1.5f); }
                    if (pk >= 1f) { pk = 0f; peck++; smacked = false; if (peck == pecks) TinySmile(ExpressionEnum.Smug, ExpressionEnum.MouthSmile, 6f); }
                    yield return null; t = hi * len - Time.deltaTime; continue;
                }
                p.SetTime(t); HoldFidgets(g); float e = two ? TmMap(KissTwoAt, t / len) : t / len; if (e < 0.8f) KissHold();   // (till she has let go)
                _tkOut.SetWeight(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(t, len - t) / 0.4f)));
                var cam = Camera.main; var head = g.animator.GetBoneTransform(HumanBodyBones.Head);
                if (cam != null && head != null)
                {
                    Vector3 d = Flat(cam.transform.position - g.GetPosition());
                    if (d.magnitude > 0.2f) g.SetRotation(Quaternion.Slerp(g.GetRotation(), Quaternion.LookRotation(d), 1f - Mathf.Exp(-4f * Time.deltaTime)));
                    if (e > 0.1f && e < 0.68f && d.magnitude < 1.1f)
                    {   // as she leans in her face comes up to yours, no nearer
                        Vector3 h = Flat(cam.transform.position - head.position), by = h.normalized * (h.magnitude - KissGap);
                        g.SetPosition(g.GetPosition() + Vector3.ClampMagnitude(by * (1f - Mathf.Exp(-5f * Time.deltaTime)), 0.7f * Time.deltaTime));
                    }
                }
                if (step == 0 && e > 0.14f) { step = 1; TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthU, len); }
                if (step == 1 && e > 0.7f) { step = 2; KissSmack(g); KissMark(two ? 1f : 1.3f); TinyHeartUp(head); TinySmile(LoveEye(ExpressionEnum.EmbarrasedMax), pecks > 0 ? ExpressionEnum.MouthU : ExpressionEnum.MouthSmile, 6f); }
                if (step == 2 && e > 0.8f) { step = 3; if (!_snKiss) TinyKissSay(CloseAfter); }
                yield return null;
            }
            if (_loOn) _tlCloseNext = Time.time + LoveGap();
            bool small = _snKiss; _snKiss = false; _tlRun = null; TinyKissStop(); if (small) YouShrink("her kiss"); else TinyKissSeen(g);
        }

        private float _tkSeenNext = -99f; private int _tkSeenRound;
        /// <summary>She kissed you right before the twins: they have something to say about it (now and then).</summary>
        private void TinyKissSeen(Giantess g)
        {
            if (g == null || !IsTiny(g) || Time.time < _tkSeenNext) return;
            Giantess red = null, blue = null;
            foreach (var x in AllGiantesses())
            {
                if (!TwinFree(x)) continue;
                Vector3 d = Flat(g.GetPosition() - x.GetPosition()); if (d.magnitude > 2.5f * HipUnit(x) || Vector3.Angle(x.transform.forward, d) > 100f) continue;   // before her eyes
                if (x.dialogue.character == CharacterType.RedTwin) red = x; else blue = x;
            }
            if (red == null && blue == null) return;
            _tkSeenNext = Time.time + 150f; _tlTwinNext = Mathf.Max(_tlTwinNext, Time.time + 90f); _tlSeen = Time.time + 12f; int n = _tkSeenRound++ % 4;
            Log.LogInfo($"[Tiny] the kiss was seen (round {n + 1}; red {red != null}, blue {blue != null})");
            if (n == 0) TinyReply("hwc_look_away", 2.6f, false); else if (n == 2) TinyReply("hwc_dismiss", 3f, true); else if (n == 3) TinyReply("hwc_happy_hand", 4f, false);   // her answer, with her hands too
            CharacterType R = CharacterType.RedTwin, B = CharacterType.BlueTwin, A = CharacterType.Akipo;
            if (n == 0 && red != null)
            {
                SayIdle(R, new[] { ("BLUETWIN_DIALOGUE_WALKING_ACCIDENT_SURVIVE_3_F", DialogueExpression.Smug), ("BLUETWIN_DIALOGUE_ATTACK_STOMP_SURVIVE_4_F", DialogueExpression.Smug) }, true);   // (Red's lines) Ooo~ somebody has a teeny, tiny crush! / Ooo~ somebody has a tiny crush~
                SayIdle(A, One("AKIPO_DIALOGUE_IDLE_STARING_10", DialogueExpression.Embarrased), true);                                            // What? Don't you have something you should be doing?
            }
            else if (n <= 1)
            {
                if (blue != null) SayIdle(B, One("BLUETWIN_DIALOGUE_IDLE_EXPLOSION_3_1", DialogueExpression.Shocked), true);                       // Oh my gosh…
                if (red != null) SayIdle(R, One("BLUETWIN_DIALOGUE_HOUSE_ARRIVE_REPEAT_1_R", DialogueExpression.Smug), true);                      // (Red's line) She thinks you're cute~
                SayIdle(A, One("AKIPO_DIALOGUE_IDLE_STARING_16", DialogueExpression.Embarrased), true);                                            // You staring at me like that… it's making me blush…
            }
            else if (n == 2)
            {
                if (red != null) SayIdle(R, One("BLUETWIN_DIALOGUE_LEVELSTART_PLAINS_2_2_R", DialogueExpression.Smug), true);                      // (Red's line) Do you actually love them?
                SayIdle(A, One("AKIPO_DIALOGUE_EVENT_FMASSAGE_MINIGAME_STEP_FOLLOWUP_9", DialogueExpression.Embarrased), true);                    // I feel a little embarrassed admitting it… but I don't dislike this…
                if (blue != null) SayIdle(B, One("BLUETWIN_DIALOGUE_TITLE_RANDOM_18_4", DialogueExpression.Embarrased), true);                     // How embarrassing…
            }
            else
            {
                if (red != null) SayIdle(R, One("BLUETWIN_DIALOGUE_LEVELSTART_MEADOW_1_R", DialogueExpression.Smug), true);                        // (Red's line) Well, when you put it like that… oh my~
                else SayIdle(B, One("BLUETWIN_DIALOGUE_IDLE_EXPLOSION_3_1", DialogueExpression.Shocked), true);                                    // Oh my gosh…
                SayIdle(A, One("AKIPO_DIALOGUE_IDLE_STARING_8", DialogueExpression.Embarrased), true);                                             // Tee-hee, you're going to make me blush
            }
        }

        private void TinyKissStop()
        {
            _tkClose = false; KgOff(); CupHersDown(TinyG);
            if (!_tkGraph.IsValid()) return;
            _tkGraph.Destroy(); bool sat = _siOn; _siOn = _slOn = false; _siUp = 0f;
            var g = TinyG; if (g == null) return;
            if (sat) { var p = _siGoal; p.y = g.GetPosition().y; g.SetPosition(p); }   // (interrupted: not left standing in her seat)
            FoursLimbs(g, false); TinyStance(g); _tsAt = Time.time + 1.5f;
        }

        // ---- she stands as she should
        private Vector3 _tsLocal; private float _tsHip = -1f, _tsAt; private int _tsFixes;

        /// <summary>Her feet, her height and her body over them as they were before she shrank.</summary>
        private void TinyStance(Giantess g)
        {
            try { if (g.giantessIK != null) g.giantessIK.transform.localPosition = _tsLocal; g.ForceUpdateYOffset(); PlaceFeet(g, _tinyFeet); } catch { }
        }

        /// <summary>Twice a second while she just stands: sunk or lifted? Then her stance is put right. (Her idle steps are held back: small,
        /// the game plants the stepping foot wrong.)</summary>
        private bool _tsPocket = true;
        private void TinyStanceCheck(Giantess g)
        {
            HoldFidgets(g);
            if (TinyInArms || GpMini || _rpOn || TmBusy || _rdGraph.IsValid() || _tkGraph.IsValid() || _tfW > 0f) { _tsAt = Mathf.Max(_tsAt, Time.time + 1.5f); return; }
            if (Time.time < _tsAt) return;
            _tsAt = Time.time + 0.5f;
            var an = g.animator; Transform h = an.GetBoneTransform(HumanBodyBones.Hips), l = an.GetBoneTransform(HumanBodyBones.LeftFoot), r = an.GetBoneTransform(HumanBodyBones.RightFoot); if (h == null || l == null || r == null) return;
            float floor = float.IsNaN(_tnFloor) ? AttachToGroundBase.GetGroundPosition(g.GetPosition()).y : _tnFloor, hip = (h.position.y - floor) / _szMul;
            if (_tsHip < 0f) { _tsHip = hip; Log.LogInfo($"[Tiny] stance: hips {hip:0.00} m up, feet {l.position.y - floor:0.00} / {r.position.y - floor:0.00}, body {_tsLocal.y:0.000}"); return; }
            if (Pocket && _tsPocket)
            {   // (so small, a centimetre is up to her shins)
                _tsPocket = false; float Up(Transform f) { bool hit = Physics.Raycast(f.position + Vector3.up * 0.3f, Vector3.down, out var h2, 1f, 1 << AttachToGroundBase.groundLayer, QueryTriggerInteraction.Ignore); return hit ? f.position.y - h2.point.y : float.NaN; }
                Log.LogInfo($"[Tiny] pocket stance: hips {hip:0.00} up (else {_tsHip:0.00}), ankles over the ground {Up(l) / _szMul:0.00} / {Up(r) / _szMul:0.00} (full size 0.08), root {(g.GetPosition().y - floor) / _szMul:0.00}, all in her own measure");
            }
            if (Mathf.Abs(hip - _tsHip) < 0.12f) { _tsFixes = 0; return; }
            if (_tsFixes++ < 5) Log.LogInfo($"[Tiny] she stands wrong: hips {hip:0.00} m up instead of {_tsHip:0.00}, feet {l.position.y - floor:0.00} / {r.position.y - floor:0.00}, root {g.GetPosition().y - floor:0.00}, body {g.giantessIK.transform.localPosition.y:0.000}, scale {g.transform.lossyScale.y:0.000}: put right");
            if (_tsFixes <= 5) { FoursLimbs(g, false); TinyStance(g); _tsAt = Time.time + 1f; }
        }

        // ---- put down beside a giant foot
        private bool _tfOn, _tfReach, _tfLeft; private Giantess _tfG; private Transform _tfBone; private Vector3 _tfLocal; private float _tfW, _tfLift, _tfLiftTo, _tfCurl, _tfCurlTo;

        /// <summary>You put her down next to a twin's foot: right in front of it, facing it.</summary>
        private bool TinyFootSpot(Vector3 from, Vector3 at, out Vector3 pos, out Vector3 fwd)
        {
            pos = at; fwd = Vector3.forward; _tfG = null; if (_twAt > 0f) return false;
            float best = float.MaxValue; Vector3 aim = default;
            foreach (var x in AllGiantesses())
            {
                if (!TwinThere(x) || FeetBusy(x)) continue;
                foreach (bool left in new[] { true, false })
                {
                    var f = x.animator.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot); var t = ToesOf(x, left); if (f == null || t == null) continue;
                    Vector3 a = f.position, d = t.position - a; float k = Flat(d).sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(Flat(at - a), Flat(d)) / Flat(d).sqrMagnitude) : 0f;
                    Vector3 q = a + d * k; float dist = Flat(q - at).magnitude;
                    if (dist > 0.24f * HipUnit(x) || dist >= best || Mathf.Abs(q.y - at.y) > 0.3f * HipUnit(x)) continue;
                    best = dist; aim = q; _tfG = x; _tfLeft = left;
                }
            }
            if (_tfG == null) return false;
            Vector3 o = from + Vector3.up;
            if (!MeshPick.Pick(_tfG, new Ray(o, (aim - o).normalized), out var hit) || Flat(hit.point - from).magnitude > 4f) { Log.LogInfo("[Tiny] a foot is near, but not in reach"); return false; }
            if (TmWall(at, hit.point)) { if (_debug.Value) Log.LogInfo("[Tiny] a foot is near, but behind a wall"); return false; }
            fwd = Flat(aim - from).normalized; if (fwd == Vector3.zero) return false;
            pos = hit.point - fwd * 0.34f; pos.y = at.y;
            TinyFootAnchor(hit.point);
            return true;
        }
        private void TinyFootAnchor(Vector3 p)
        {
            var f = _tfG.animator.GetBoneTransform(_tfLeft ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot); var t = ToesOf(_tfG, _tfLeft);
            _tfBone = t != null && (t.position - p).sqrMagnitude < (f.position - p).sqrMagnitude ? t : f; _tfLocal = _tfBone.InverseTransformPoint(p);
        }

        // ---- she strokes the foot: the clip bends her down and moves her left arm, the hand is put onto the skin (or shoe)
        private float _tfPet = -1f, _tfSway;
        private bool TinyPetStart(Giantess g)
        {
            var clip = TinyClipOf("hwc_petting"); if (clip == null || g == null || g.animator == null || _tkGraph.IsValid()) return false;
            _tkClose = true; HoldFidgets(g); FoursLimbs(g, true);
            _tkGraph = PlayableGraph.Create("HWC.Pet"); _tkGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var p = AnimationClipPlayable.Create(_tkGraph, clip); p.SetApplyFootIK(false); p.SetApplyPlayableIK(false);
            _tkOut = AnimationPlayableOutput.Create(_tkGraph, "pet", g.animator); _tkOut.SetSourcePlayable(p); _tkOut.SetWeight(0f); _tkGraph.Play();
            _tfPet = 0f; _tfSway = 0f; Log.LogInfo("[Tiny] she strokes the foot"); return true;
        }
        /// <summary>LateUpdate.</summary>
        private void TinyPet(Giantess g)
        {
            if (_tfPet < 0f) return;
            var clip = TinyClipOf("hwc_petting"); if (!_tkGraph.IsValid() || clip == null) { _tfPet = -1f; return; }   // (cut short)
            _tfPet += Time.deltaTime; float t = _tfPet, len = clip.length; if (t >= len) { _tfPet = -1f; TinyKissStop(); return; }
            _tkOut.SetWeight(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(t, len - t) / 0.4f)));
            float w = Mathf.SmoothStep(0f, 1f, (t - 0.8f) / 0.7f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 4.1f) / 0.7f)); if (w <= 0f || _tfBone == null) return;
            var hand = g.animator.GetBoneTransform(HumanBodyBones.LeftHand); if (hand == null) return;
            float side = Mathf.Clamp(Vector3.Dot(hand.position - g.GetPosition(), g.transform.right) + 0.13f, -0.09f, 0.09f); _tfSway = Mathf.Lerp(_tfSway, side, 1f - Mathf.Exp(-14f * Time.deltaTime));   // the clip's own strokes
            TinyArm(g, _tfBone.TransformPoint(_tfLocal) + g.transform.right * _tfSway, w, true);
        }

        private IEnumerator TinyFootRun(Giantess g, Giantess big)
        {
            bool red = big.dialogue.character == CharacterType.RedTwin; var ch = big.dialogue.character;
            Log.LogInfo($"[Tiny] beside {ch}'s {(_tfLeft ? "left" : "right")} foot");
            _tfOn = true; _tfReach = false; _tfLiftTo = _tfCurlTo = 0f; TinyLookAt(_tfBone);
            int seen = _vrFoot[red ? 0 : 1]++, round = seen % 3; bool first = seen == 0;
            TinySmile(first ? ExpressionEnum.Shock : ExpressionEnum.NeutralAlt, ExpressionEnum.MouthO, 4.5f);
            TinyHushSay(CharacterType.Akipo, round == 0 ? new[] { ("AKIPO_DIALOGUE_RECOIL_START_7", DialogueExpression.Shocked), ("AKIPO_DIALOGUE_TITLE_RANDOM_13_1", DialogueExpression.Shocked) }   // What in the world is this… / Oh my goodness!
                                           : One(round == 1 ? "AKIPO_DIALOGUE_EVENT_MOMMOMENT_INTRO_1" : "AKIPO_DIALOGUE_RECOIL_START_REPEAT_6", DialogueExpression.NeutralTilt));   // Hmm… I've been curious about something / Wait a second, isn't this…?
            yield return new WaitForSeconds(1.8f);
            TinyLookAt(big.animator.GetBoneTransform(HumanBodyBones.Head));   // up, and up…
            yield return new WaitForSeconds(first ? 2f : 1.2f);
            TinyLookAt(_tfBone); if (round == 0) TinyShake(1.4f, 2f); else TinyNodYes(1.2f);
            yield return new WaitForSeconds(1.2f);
            if (round == 2)
            {   // the toes are quicker than she is
                _tfCurlTo = 1f; yield return new WaitForSeconds(0.35f); _tfCurlTo = 0f; TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, 1.6f); TinyShake(0.9f, 2f);
                yield return new WaitForSeconds(1.7f); TinySmile(ExpressionEnum.Smug, ExpressionEnum.MouthSmile, 3f);
            }
            if (!TinyPetStart(g)) _tfReach = true;   // she strokes it, carefully (no clip: one hand on it)
            yield return new WaitForSeconds(1.3f);
            _tfCurlTo = 0.5f; TdTiny(big, 9f);   // (asleep: that wakes her)
            TinyHushSay(ch, red ? round == 0 ? One("REDTWIN_DIALOGUE_HOUSE_START_1_1", DialogueExpression.NeutralTilt)     // Huh? Did you sense something? I thought I felt something strange
                                : round == 1 ? One("REDTWIN_DIALOGUE_HOUSE_START_2_1", DialogueExpression.Smug)            // What mischief are you up to little thing?
                                             : One("REDTWIN_DIALOGUE_GROW_END_2_B", DialogueExpression.Smug)               // I see your little eyes on us. Don't pretend otherwise
                                : round == 0 ? One("BLUETWIN_DIALOGUE_IDLE_STARING_3", DialogueExpression.NeutralTilt)     // What? Do I have some debris stuck to my foot?
                                : round == 1 ? One("BLUETWIN_DIALOGUE_HOUSE_ARRIVE_2_1", DialogueExpression.NeutralTilt)   // Little thing? Where did you run off to?
                                             : One("BLUETWIN_DIALOGUE_IDLE_STARING_1", DialogueExpression.Neutral));       // I understand I can be distracting. But don't you have something to do?
            yield return new WaitForSeconds(0.8f); _tfCurlTo = 0f;
            yield return new WaitForSeconds(2.4f);
            _tfReach = false;
            if (round == 1)
            {   // the foot stays down this time: she strokes on, and the toes like it
                for (float t = 0f; t < 4f && _tkGraph.IsValid(); t += Time.deltaTime) yield return null;
                TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 6f); if (g == null || big == null) { _tfOn = false; _tlRun = null; yield break; }
                if (!TinyPetStart(g)) _tfReach = true; yield return new WaitForSeconds(1.8f);
            }
            else
            {
                TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, 2.5f);
                _tfLiftTo = 1f;   // the front of the foot comes up: there is her sole
                SayIdle(ch, red ? round == 0 ? One("REDTWIN_DIALOGUE_IDLE_STARING_2", DialogueExpression.Smug)                 // See something you like? As if that's even a question~
                                             : One("REDTWIN_DIALOGUE_IDLE_STARING_3", DialogueExpression.Smug)                 // Yes tiny, I really am this big
                                : round == 0 ? One("BLUETWIN_DIALOGUE_WALKING_ACCIDENT_STOMP_3", DialogueExpression.Shocked)   // That was you!
                                             : One("BLUETWIN_DIALOGUE_HOUSE_ARRIVE_REPEAT_3_3", DialogueExpression.Smug), true);   // I bet you could get lost under something as small as my pinky toe
                yield return new WaitForSeconds(2.2f);
                // the sole's edge, as she sees it from down there
                var toes = ToesOf(big, _tfLeft); Vector3 o = g.GetPosition() + Vector3.up * 0.25f;
                if (toes != null && MeshPick.Pick(big, new Ray(o, (toes.position - o).normalized), out var hit) && (hit.point - o).magnitude < 1.6f) { TinyFootAnchor(hit.point); Log.LogInfo($"[Tiny] her sole at {(hit.point - o).magnitude:0.00} m"); }
                TinySmile(ExpressionEnum.Smug, ExpressionEnum.MouthSmile, 5f);
                _tfReach = true;
                yield return new WaitForSeconds(1.2f);
            }
            SayIdle(ch, red ? round == 0 ? One("REDTWIN_DIALOGUE_GROW_END_21_1", DialogueExpression.Laugh)                 // Mmm~ this feeling has got me all bubbly
                            : round == 1 ? One("REDTWIN_DIALOGUE_GROW_END_20_3", DialogueExpression.Happy)                 // And I still feel something pleasant running up and down my body
                                         : One("REDTWIN_DIALOGUE_GROW_END_22_1", DialogueExpression.Laugh)                 // Ooo~ that made me feel a little bit shaky…
                            : round == 0 ? One("BLUETWIN_DIALOGUE_GROW_END_26_3", DialogueExpression.Embarrased)           // I was… it's just…
                            : round == 1 ? One("BLUETWIN_DIALOGUE_GROW_END_4_2", DialogueExpression.Embarrased)            // The feeling is so strong, all the way from the top of my head to my tippy toes
                                         : One("BLUETWIN_DIALOGUE_GROW_END_23_1", DialogueExpression.Shocked), true);      // Whoa… that one was so intense. I'm feeling a little unstable…
            for (int i = 0, n = Random.Range(4, 8); i < n; i++) { _tfCurlTo = i % 2 == 0 ? Random.Range(0.7f, 1f) : 0.2f; yield return new WaitForSeconds(Random.Range(0.28f, 0.42f)); }   // it tickles
            _tfReach = false; _tfCurlTo = 0f; _tfLiftTo = 0f;
            yield return new WaitForSeconds(0.6f);
            TinySmile(round == 1 ? ExpressionEnum.EmbarrasedMin : ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 4f); if (round == 2) TinyShake(1.2f, 2f); else TinyNodYes(1.4f); TinyLookAt(null);
            for (float t = 0f; t < 4f && _tkGraph.IsValid(); t += Time.deltaTime) yield return null;
            yield return new WaitForSeconds(1.5f);
            _tfOn = false; var off = TmStepOff(g); while (off.MoveNext()) yield return off.Current;   // (the foot has come down again: not left standing in it)
            _tlRun = null;
        }

        // ---------------------------------------------------------------- on top of the animation (LateUpdate; in your arms: right before rendering)
        private float _thAt, _thUntil = -1f, _thTurns; private bool _thNod;
        private void TinyShake(float seconds, float turns) { _thAt = Time.time; _thUntil = Time.time + seconds * 1.9f; _thTurns = turns; _thNod = false; }
        private void TinyNodYes(float seconds) { TinyShake(seconds, 2f); _thNod = true; }

        private void TinyHead(Giantess g)
        {
            if (_thUntil < 0f) return;
            float e = Mathf.InverseLerp(_thAt, _thUntil, Time.time); if (e >= 1f) { _thUntil = -1f; return; }
            var h = g.animator.GetBoneTransform(HumanBodyBones.Head); if (h == null) return;
            float env = Mathf.Sin(e * Mathf.PI);
            h.rotation = (_thNod ? Quaternion.AngleAxis(10f * env * (0.5f - 0.5f * Mathf.Cos(e * _thTurns * 2f * Mathf.PI)), g.transform.right)
                                 : Quaternion.AngleAxis(11f * env * Mathf.Sin(e * _thTurns * 2f * Mathf.PI), h.parent != null ? h.parent.up : Vector3.up)) * h.rotation;
        }

        private void TinyPose()
        {
            float dt = Time.deltaTime;
            _tfW = Mathf.MoveTowards(_tfW, _tfReach ? 1f : 0f, dt / 0.8f);
            _tfLift = Mathf.MoveTowards(_tfLift, _tfOn ? _tfLiftTo : 0f, dt / 1.1f); _tfCurl = Mathf.MoveTowards(_tfCurl, _tfOn ? _tfCurlTo : 0f, dt / 0.25f);
            if (_tfG != null && (_tfOn || _tfLift > 0f || _tfCurl > 0f)) TinyBigFoot(_tfG);
            var g = TinyG; if (g is null && _sgG != null) { TinyGlow(_sgG); return; }
            if (g is null || g == null) { _tyGlow = 0f; return; }
            TinyGlow(g);
            if (TinyInArms || g.animator == null) return;
            AsGroundPose(g); KgPose(g); SitTurn(g); SitFace(g); TinyHead(g); TinyPatHead(g); TinyPillow(g); PotionPose(g); HcPose(g);
            TinyPet(g); TqPose(g); WdPose(g); SlapPose(g);
            if (_tfW > 0f && _tfBone != null) TinyArm(g, _tfBone.TransformPoint(_tfLocal), Mathf.SmoothStep(0f, 1f, _tfW));
        }

        /// <summary>The front of her foot lifts off the ground, the toes curl.</summary>
        private void TinyBigFoot(Giantess big)
        {
            HoldFidgets(big);
            var foot = big.animator.GetBoneTransform(_tfLeft ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot); var toes = ToesOf(big, _tfLeft); if (foot == null || toes == null) return;
            Vector3 side = Vector3.Cross(toes.position - foot.position, foot.up); if (side.sqrMagnitude < 1e-10f) return;
            side.Normalize();   // (the axes of ApplyFootTalk: + lifts, - curls)
            foot.rotation = Quaternion.AngleAxis(17f * Mathf.SmoothStep(0f, 1f, _tfLift), side) * foot.rotation;
            toes.rotation = Quaternion.AngleAxis(-22f * _tfCurl, side) * toes.rotation;
        }

        /// <summary>She bends a little and puts her right hand on the spot.</summary>
        private static void TinyArm(Giantess g, Vector3 to, float w, bool left = false)   // left: the stroking one, her body is bent already
        {
            var an = g.animator; Vector3 right = g.transform.right;
            var sp = an.GetBoneTransform(HumanBodyBones.Spine);
            Transform u = an.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm), l = an.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm), h = an.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (u == null || l == null || h == null) return;
            if (sp != null) sp.rotation = Quaternion.AngleAxis(Mathf.Clamp((u.position.y - to.y) * 40f, left ? 0f : 5f, left ? 20f : 28f) * w, right) * sp.rotation;
            float a = (l.position - u.position).magnitude, b = (h.position - l.position).magnitude; Vector3 d = to - u.position;
            if (a < 1e-4f || b < 1e-4f || d.sqrMagnitude < 1e-6f) return;
            float dist = Mathf.Clamp(d.magnitude - b * 0.3f, Mathf.Abs(a - b) + 0.02f, (a + b) * 0.98f); Vector3 dir = d.normalized;   // (the wrist stays a palm short of it)
            float cos = Mathf.Clamp((a * a + dist * dist - b * b) / (2f * a * dist), -1f, 1f);
            Vector3 pole = Vector3.ProjectOnPlane(Vector3.down + right * (left ? -0.5f : 0.5f), dir).normalized, elbow = u.position + dir * (a * cos) + pole * (a * Mathf.Sqrt(1f - cos * cos)), wrist = u.position + dir * dist;
            u.rotation = Quaternion.Slerp(u.rotation, Quaternion.FromToRotation(l.position - u.position, elbow - u.position) * u.rotation, w);
            l.rotation = Quaternion.Slerp(l.rotation, Quaternion.FromToRotation(h.position - l.position, wrist - l.position) * l.rotation, w);
            var f = an.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            if (f != null) h.rotation = Quaternion.Slerp(h.rotation, Quaternion.FromToRotation(f.position - h.position, dir + Vector3.up * (left ? 0.45f : 0.8f)) * h.rotation, w);   // fingers up along it
        }
    }
}
