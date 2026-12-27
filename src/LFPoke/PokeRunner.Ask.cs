using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Akipo, lobby free roam: once she has understood that you hop for something (PokeRunner.Notice.cs) she asks, and you
    /// answer with your head: nod (look up and down) = yes, shake it (left and right) = no – then she offers the
    /// other thing (headpats and her lap, in random order). No answer: she nods
    /// questioningly herself, to show you how, and lets it go after a while.
    /// </summary>
    public partial class PokeRunner
    {
        private ConfigEntry<bool> _askOn;
        private void BindAsk(ConfigFile cfg) => _askOn = cfg.Bind("Ask", "Enabled", true, "Akipo, lobby free roam: jump a few times in front of her and she asks what you would like (headpats or her lap, in random order); answer with your head: nod (look up and down) = yes, shake it (look left and right) = no. false = no questions: jumping gets you headpats, crouching her lap.");

        private const float AskSeconds = 14f, AskHintAt = 4f, AskHintEvery = 4.5f, AskNodSeconds = 1.3f;
        private const float NodSwing = 4f, ShakeSwing = 6f, SwingWindow = 2.2f;   // degrees one way before it counts; all swings within this many seconds
        private const int Swings = 3;                                            // down-up-down (or the other way round)

        private enum AskFor { None, Pet, Lap, Purpose, Funny, View, Peace }
        private AskFor _askFor; private Giantess _askG; private float _askAt, _askHintAt; private bool _askYes;
        private Giantess _herNodG; private float _herNodAt = -99f;

        private static readonly (string, DialogueExpression)[] AskPetLines =
        {
            ("AKIPO_DIALOGUE_EVENT_PET_INTRO_F_1", DialogueExpression.OpenSmile),       // Oh? Like headpats? That's… a surprise
            ("AKIPO_DIALOGUE_EVENT_PET_INTRO_I_2", DialogueExpression.NeutralTilt),     // Shall I offer you a small reward?
        };
        private static readonly (string, DialogueExpression)[] AskLapLines =
        {
            ("AKIPO_DIALOGUE_EVENT_LAP_INTRO_I_7", DialogueExpression.NeutralTilt),     // Would you like to rest on my lap for a bit?
        };
        private static readonly (string, DialogueExpression)[] YesPetLines =
        {
            ("AKIPO_DIALOGUE_EVENT_PET_INTRO_F_2", DialogueExpression.Happy),           // Sure! Stand still for me. I'll be careful
        };
        private static readonly (string, DialogueExpression)[] YesLapLines =
        {
            ("AKIPO_DIALOGUE_EVENT_LAP_INTRO_F_1", DialogueExpression.OpenSmile),       // Good! Come here then
        };
        private static readonly (string, DialogueExpression)[] AskNoLines =
        {
            ("AKIPO_DIALOGUE_EVENT_HUG_NOTHANKYOU_1", DialogueExpression.Smile),        // Oh, not interested? That's okay!
        };

        /// <summary>One axis of your view: counts the swings back and forth.</summary>
        private sealed class SwingMeter
        {
            private readonly float _min; private readonly List<float> _at = new List<float>();
            private float _pos, _last, _hi, _lo; private int _dir; private bool _on;
            public SwingMeter(float min) => _min = min;
            public void Reset() { _on = false; _at.Clear(); _dir = 0; _pos = 0f; }
            public int Add(float angle)
            {
                if (!_on) { _on = true; _last = angle; _pos = _hi = _lo = 0f; }
                _pos += Mathf.DeltaAngle(_last, angle); _last = angle;
                if (_pos > _hi) _hi = _pos;
                if (_pos < _lo) _lo = _pos;
                if (_dir <= 0 && _pos - _lo >= _min) { _dir = 1; _hi = _pos; _at.Add(Time.time); }
                else if (_dir >= 0 && _hi - _pos >= _min) { _dir = -1; _lo = _pos; _at.Add(Time.time); }
                _at.RemoveAll(t => Time.time - t > SwingWindow);
                return _at.Count;
            }
        }
        private readonly SwingMeter _nodMeter = new SwingMeter(NodSwing), _shakeMeter = new SwingMeter(ShakeSwing);

        /// <summary>She got it: ask first (or start right away, as set).</summary>
        private void AskOrStart(Giantess g, AskFor what)
        {
            if (!_askOn.Value) { NoticeEnd(); AskStart(g, what); return; }
            if (_petYouOn.Value && _lapYouOn.Value) what = Random.value < 0.5f ? AskFor.Pet : AskFor.Lap;
            _askOther = !_petYouOn.Value || !_lapYouOn.Value ? AskFor.None : what == AskFor.Pet ? AskFor.Lap : AskFor.Pet;
            Ask(g, what);
        }
        private AskFor _askOther;   // what she offers if you shake your head

        private void Ask(Giantess g, AskFor what)
        {
            _askYes = false; _askG = g; _askFor = what; _askAt = Time.time; _askHintAt = Time.time + AskHintAt;
            _nodMeter.Reset(); _shakeMeter.Reset();
            Log.LogInfo($"[Ask] {what}? (nod or shake your head)");
            _askListenAt = Time.time + 1.2f;   // the end of your last answer (or hop) is not an answer to this one
            AskHush();
            TalkReset();
            SayIdle(CharacterType.Akipo, IsTalk(what) ? TalkQuestion(what) : what == AskFor.Pet ? AskPetLines : AskLapLines, queue: true);
        }

        private float _askListenAt;

        /// <summary>Her last question is answered: she doesn't have to finish it.</summary>
        private static void AskHush() { try { var dm = DialogueManager.Instance; if (dm != null && dm.IsInProgress) dm.InterruptCurrentDialogue(); } catch (System.Exception e) { Log.LogWarning("[Ask] " + e.Message); } }

        private void AskStart(Giantess g, AskFor what) => StartCoroutine(what == AskFor.Pet ? PetYou(g) : LapYou(g));

        private void AskEnd() { WhistleStop(); _askG = null; _askFor = AskFor.None; NoticeEnd(); }

        /// <summary>LateUpdate while she waits for your answer. True = she is asking (hops and crouches don't count now).</summary>
        private bool AskTick(PlayerDriver pl)
        {
            if (_askFor == AskFor.None) return false;
            var g = _askG; bool talk = IsTalk(_askFor);
            float d = 99f;
            if (g != null && pl != null) PetWhere(g, pl.transform.position, out d, out _);
            if (talk)
            {
                bool late = Time.time - _askAt > TalkSeconds;
                if (late || g == null || _petG != null || !PetYouFree(pl) || !TalkSeesYou(g, pl))
                {
                    if (late && g != null && Camera.main != null) TalkAnswer(g, _askFor, TalkLook(g, Camera.main, atEnd: true)); else AskEnd();
                    return _askFor != AskFor.None;
                }
            }
            else if (g == null || _petG != null || _foursG != null || !PetYouFree(pl) || !CanAnimate(g) || !PetMoodOk(g) || d > PetLeave || Time.time - _askAt > AskSeconds)
            {
                Log.LogInfo("[Ask] no answer"); AskEnd(); return false;
            }
            Notice(g, 1, 1, quiet: true, plain: talk && _askFor != AskFor.View);   // she keeps looking at you, head tilted (not when she is cross)
            var cam = Camera.main;
            if (cam == null || Time.timeScale <= 0f) return true;
            if (talk && Time.time >= _askListenAt)
            {
                var look = TalkLook(g, cam, atEnd: false);
                if (look != Answer.None) { TalkAnswer(g, _askFor, look); return true; }
            }
            if (Time.time < _askListenAt || TurnedAway(g) > FaceHer) { _nodMeter.Reset(); _shakeMeter.Reset(); return true; }   // not looking at her: that is no answer
            var a = cam.transform.eulerAngles;
            int nods = _nodMeter.Add(a.x), shakes = _shakeMeter.Add(a.y);
            if (nods >= Swings || shakes >= Swings)
            {
                bool yes = nods >= Swings && nods >= shakes;
                Found("nod"); Log.LogInfo($"[Ask] you {(yes ? "nod" : "shake your head")} (up/down {nods}, left/right {shakes})");
                var what = _askFor;
                if (talk) { TalkAnswer(g, what, yes ? Answer.Yes : Answer.No); return true; }
                if (yes && Fidgeting(g)) return true;   // (never while an idle animation runs; it is held back, so only for a moment)
                if (!yes && _askOther != AskFor.None) { var next = _askOther; _askOther = AskFor.None; Ask(g, next); return true; }   // not that? then maybe...
                AskEnd();
                AskHush();
                if (yes) { _askYes = true; AskStart(g, what); }
                else SayIdle(CharacterType.Akipo, AskNoLines, queue: true);
                return true;
            }
            if (Time.time > _askHintAt && (!talk || _askFor == AskFor.View)) { _askHintAt = Time.time + AskHintEvery; _herNodG = g; _herNodAt = Time.time; }
            return true;
        }

        /// <summary>Her first words after your nod (else the usual ones).</summary>
        private void SayStart((string, DialogueExpression)[] yes, (string, DialogueExpression)[] usual)
        {
            bool asked = _askYes; _askYes = false;
            SayIdle(CharacterType.Akipo, asked ? yes : usual, queue: asked);
        }

        /// <summary>LateUpdate, on top of her gaze: "yes?" – she nods twice herself, so you know how to answer.</summary>
        private void ApplyHerNod()
        {
            if (_herNodG == null) return;
            float e = (Time.time - _herNodAt) / AskNodSeconds;
            var anim = _herNodG.animator; var cam = Camera.main;
            var head = anim != null ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
            if (e >= 1f || head == null || cam == null) { _herNodG = null; return; }
            Vector3 axis = Vector3.Cross(head.position - cam.transform.position, Vector3.up);   // level, across her face
            if (axis.sqrMagnitude < 1e-6f) return;
            float dip = 9f * Mathf.Sin(e * Mathf.PI) * (0.5f - 0.5f * Mathf.Cos(e * Mathf.PI * 4f));
            head.rotation = Quaternion.AngleAxis(dip, axis.normalized) * head.rotation;
        }
    }
}
