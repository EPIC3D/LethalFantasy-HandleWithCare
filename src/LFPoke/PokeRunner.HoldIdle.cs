using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Networking;

namespace LFPoke
{
    public partial class PokeRunner
    {
        // ---------------------------------------------------------------- you lie still in her hand: she notices, asks, and thinks you fell asleep

        private Giantess _idleG;
        private int _idleStage;              // 0 nothing yet, 1 noticed, 2 asks, 3 bored / thinks you sleep
        private float _idleSince = -1f;
        private Vector3 _idleMouse;

        private static readonly Dictionary<CharacterType, (string key, DialogueExpression e)[][]> IdleLines = new Dictionary<CharacterType, (string, DialogueExpression)[][]>
        {
            [CharacterType.Akipo] = new[]
            {
                new[] { ("AKIPO_DIALOGUE_FOOTGRAB_HOLD_MEDIUM_4", DialogueExpression.NeutralTilt) },                 // I know that you're still there…
                new[] { ("AKIPO_DIALOGUE_GROW_END_40_1", DialogueExpression.NeutralTilt), ("AKIPO_DIALOGUE_IDLE_EXPLOSION_1", DialogueExpression.NeutralTilt) },   // are you okay, little one?
                new[] { ("AKIPO_DIALOGUE_EVENT_LAP_FALLASLEEP_1", DialogueExpression.OpenSmile) },                  // Oh?! You're already falling asleep?
            },
            [CharacterType.RedTwin] = new[]
            {
                new[] { ("REDTWIN_DIALOGUE_IDLE_STARING_1", DialogueExpression.Smug), ("REDTWIN_DIALOGUE_IDLE_STARING_2", DialogueExpression.Smug) },
                new[] { ("REDTWIN_DIALOGUE_IDLE_STARING_4", DialogueExpression.Smug), ("REDTWIN_DIALOGUE_IDLE_STARING_9", DialogueExpression.Smug) },
                new[] { ("REDTWIN_DIALOGUE_HOUSE_ATTACK_TIMEUP_2_1", DialogueExpression.NeutralTilt) },             // I'm getting bored…
            },
            [CharacterType.BlueTwin] = new[]
            {
                new[] { ("BLUETWIN_DIALOGUE_IDLE_STARING_1", DialogueExpression.NeutralTilt), ("BLUETWIN_DIALOGUE_IDLE_STARING_7", DialogueExpression.Smug) },
                new[] { ("BLUETWIN_DIALOGUE_IDLE_STARING_2", DialogueExpression.Smug), ("BLUETWIN_DIALOGUE_IDLE_STARING_8", DialogueExpression.NeutralTilt) },
                new[] { ("BLUETWIN_DIALOGUE_IDLE_STARING_6", DialogueExpression.Smug) },                             // your gaze… or you'd be getting flattened
            },
        };

        private static readonly Dictionary<CharacterType, (string key, DialogueExpression e)> WakeLines = new Dictionary<CharacterType, (string, DialogueExpression)>
        {
            [CharacterType.Akipo] = ("AKIPO_DIALOGUE_EVENT_LAP_WAKEUP_ASLEEP_1", DialogueExpression.OpenSmile),      // Had any good dreams?
            [CharacterType.RedTwin] = ("BLUETWIN_DIALOGUE_ENDGAME_GOOD_SCORE_1_2_R", DialogueExpression.Smug),      // About time! I'm falling asleep over here
        };

        /// <summary>
        /// Who holds you in her hand right now. Poses are only refreshed while a grab runs, so a twin that held you
        /// earlier keeps a stale "Hold": only a pose marked in the last few frames counts.
        /// </summary>
        private static float _holderLogAt;
        private static Giantess HolderNow()
        {
            int f = Time.frameCount;
            // both Twins are marked "holding" while one of them has you: the one whose hand you're in
            Giantess best = null; float bd = float.MaxValue; Vector3 me = PlayerDriver.GetPlayerPosition();
            foreach (var g in Active.Keys)
                if (g != null && Plugin_Active.Poses.TryGetValue(g, out var p) && p == Pose.Hold
                    && Plugin_Active.PoseFrame.TryGetValue(g, out int pf) && f - pf <= 3)
                { float d = HandDist(g, me); if (best == null || d < bd) { best = g; bd = d; } }
            if (best != null) return best;
            if (Instance != null && Instance._debug.Value && Time.time > _holderLogAt)
            {
                _holderLogAt = Time.time + 2f;
                var sb = new System.Text.StringBuilder("[Hold] no holder:");
                foreach (var g in Active.Keys)
                {
                    if (g == null) continue;
                    Plugin_Active.Poses.TryGetValue(g, out var p);
                    string age = Plugin_Active.PoseFrame.TryGetValue(g, out int pf) ? (f - pf).ToString() : "-";
                    sb.Append($" {g.dialogue?.character}={p}/age {age}");
                }
                Log.LogInfo(sb.ToString());
            }
            return null;
        }

        private void UpdateHoldIdle()
        {
            Giantess holder = null;
            holder = HolderNow();
            Vector3 mouse = Input.mousePosition;
            bool input = Input.anyKey || Input.mouseScrollDelta.sqrMagnitude > 0f || (mouse - _idleMouse).sqrMagnitude > 4f;
            _idleMouse = mouse;
            if (!_holdIdle.Value || !_enabled.Value || holder == null || holder != _idleG || input)
            {
                if (_idleStage >= 2 && _idleG != null && holder == _idleG && input) WakeFromIdle(_idleG);
                _idleG = holder; _idleStage = 0; _idleSince = Time.time;
                return;
            }
            float t = Time.time - _idleSince, step = Mathf.Max(5f, _holdIdleSeconds.Value);
            int want = t >= step * 3.5f ? 3 : t >= step * 2f ? 2 : t >= step ? 1 : 0;
            if (want <= _idleStage) return;
            _idleStage = want;
            var ch = holder.dialogue != null ? holder.dialogue.character : CharacterType.None;
            if (IdleLines.TryGetValue(ch, out var stages)) SayIdle(ch, stages[want - 1]);
            if (want == 3 && IsAkipo(holder))
            {
                // she stands while holding you: she stays awake, only you are the sleepy one
                SayIdle(ch, new[] { ("AKIPO_DIALOGUE_EVENT_LAP_FALLASLEEP_3", DialogueExpression.OpenSmile) }, queue: true);   // Sweet dreams
            }
            Log.LogInfo($"[Idle] {ch}: you lay still for {t:0}s -> stage {want}");
        }

        private void WakeFromIdle(Giantess g)
        {
            var ch = g.dialogue != null ? g.dialogue.character : CharacterType.None;
            bool asleep = _idleStage >= 3;
            if (asleep && WakeLines.TryGetValue(ch, out var w)) SayIdle(ch, new[] { w });
            Log.LogInfo($"[Idle] {ch}: you moved again (stage {_idleStage})");
        }

        private void SayIdle(CharacterType ch, (string key, DialogueExpression e)[] pick, bool queue = false)
        {
            if (!_talk.Value || pick == null || pick.Length == 0 || TdAsleep(ch)) return;
            var dm = DialogueManager.Instance;
            if (dm == null || (!queue && dm.IsInProgress)) return;
            if (!_talkHidden.Value && !DialogueVisible(dm)) return;
            var l = pick[UnityEngine.Random.Range(0, pick.Length)];
            dm.AddDialgoue(new DialogueExpressionAndText(ch, l.e, l.key));
            _nextTalk = Time.time + _talkCooldown.Value; if (ch == CharacterType.Akipo) AqHeard(l.key);
        }

        // ---------------------------------------------------------------- annoyed while holding you: her fingers close around you like bars (no squeeze)

        private float _cageW, _squeezeTick;
        private Giantess _cageLogG;
        private Giantess _cageG;
        private bool _shieldPopped, _squeezing;
        private float _squeezeDark, _squeezePulse;   // the view closes in as the pressure builds (there is no shield HUD in the lobby)   // this time's squeeze already broke your shield: she stops there
        private static readonly HumanBodyBones[][] FingersL =
        {
            new[] { HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal },
            new[] { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal },
            new[] { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal },
            new[] { HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal },
            new[] { HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal },
        };
        private static readonly HumanBodyBones[][] FingersR =
        {
            new[] { HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal },
            new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal },
            new[] { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal },
            new[] { HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal },
            new[] { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal },
        };
        private static readonly float[] CageBend = { 28f, 32f, 26f };   // degrees per joint at full: proximal, middle, tip

        /// <summary>After her animation (LateUpdate): bend the holding hand's fingers toward you – the angrier, the more.</summary>
        private void UpdateFingerCage()
        {
            Giantess holder = null;
            if (_fingerCage.Value) holder = HolderNow();
            float target = 0f;
            if (holder != null && _moods.TryGetValue(holder, out var m))
            {
                int lvl = LevelOf(m.annoyance);
                if (lvl < 4) { _shieldPopped = false; _squeezing = false; }   // calmer again: a new squeeze may come later
                target = lvl >= 4 && !_shieldPopped ? 1f : lvl >= 3 ? 0.55f : 0f;
                if (lvl >= 4 && !_shieldPopped && _cageW > 0.9f && _squeeze.Value) Squeeze();
            }
            else { _shieldPopped = false; _squeezing = false; }
            if (holder != null) _cageG = holder;
            _cageW = Mathf.MoveTowards(_cageW, target, Time.deltaTime * (target > _cageW ? 0.8f : 0.5f));   // slow: closing in, not grabbing
            if (_cageW <= 0f || _cageG == null || _cageG != holder) { if (holder == null) _cageW = 0f; return; }
            var anim = _cageG.animator; var cam = Camera.main;
            if (anim == null || cam == null) return;
            try
            {
                var hl = anim.GetBoneTransform(HumanBodyBones.LeftHand); var hr = anim.GetBoneTransform(HumanBodyBones.RightHand);
                // where the game puts you while she holds you (feet), and your eyes: you are the ball between them
                Transform anchor = null;
                try { anchor = _cageG.levelSelectCameraTransform.playerTransform; } catch { }
                Vector3 eye = cam.transform.position, feet = anchor != null ? anchor.position : eye;
                Vector3 you = (feet + eye) * 0.5f;
                float ball = Mathf.Max(0.05f, (eye - feet).magnitude * 0.6f);
                // the hand you are in: the one the anchor hangs under, else the nearer one; no anchor: Red her left, Blue and Akipo their right
                bool left;
                Transform under = anchor;
                while (under != null && under != hl && under != hr) under = under.parent;
                if (under != null) left = under == hl;
                else if (anchor != null && hl != null && hr != null) left = (hl.position - feet).sqrMagnitude < (hr.position - feet).sqrMagnitude;
                else
                {
                    var ch = _cageG.dialogue != null ? _cageG.dialogue.character : CharacterType.None;
                    left = ch == CharacterType.RedTwin ? hl != null : hr == null;
                }
                if (_debug.Value && _cageLogG != _cageG)
                {
                    _cageLogG = _cageG;
                    string chain = ""; for (var t = anchor; t != null && chain.Length < 300; t = t.parent) chain += t.name + " < ";
                    Log.LogInfo($"[Cage] {_cageG.dialogue?.character}: anchor {(anchor != null ? anchor.name : "none")} ({chain}) | to L hand {(hl != null ? (hl.position - feet).magnitude : -1f):0.00}, to R hand {(hr != null ? (hr.position - feet).magnitude : -1f):0.00}, you {(eye - feet).magnitude:0.00} tall -> {(left ? "left" : "right")} hand{(under != null ? " (parent)" : "")}");
                }
                float w = Mathf.SmoothStep(0f, 1f, _cageW);
                foreach (var finger in left ? FingersL : FingersR)
                    for (int j = 0; j < finger.Length; j++)
                    {
                        var bone = anim.GetBoneTransform(finger[j]);
                        if (bone == null) continue;
                        var next = j + 1 < finger.Length ? anim.GetBoneTransform(finger[j + 1]) : null;
                        Vector3 dir = next != null ? next.position - bone.position : bone.position - anim.GetBoneTransform(finger[Mathf.Max(0, j - 1)]).position;
                        Vector3 to = you - bone.position;
                        if (dir.sqrMagnitude < 1e-10f || Vector3.Angle(dir, to) < 15f) continue;   // already pointing at you: no further
                        Vector3 axis = Vector3.Cross(dir, to);
                        if (axis.sqrMagnitude < 1e-12f) continue;
                        // stop at the ball's edge: aim no closer to your centre than its tangent
                        float edge = to.magnitude > ball ? Mathf.Asin(Mathf.Clamp01(ball / to.magnitude)) * Mathf.Rad2Deg : 90f;
                        float a = Mathf.Min(CageBend[j] * w, Vector3.Angle(dir, to) - Mathf.Max(10f, edge));
                        if (a > 0f) bone.rotation = Quaternion.AngleAxis(a, axis.normalized) * bone.rotation;
                    }
            }
            catch { }
        }

        /// <summary>Darkening edges while she squeezes: deeper as your shield drains, a beat on each pulse, released at the pop.</summary>
        private void DrawSqueeze()
        {
            if (Event.current.type != EventType.Repaint) return;   // OnGUI runs several times a frame: step once
            float want = 0f;
            if (_squeezing)
            {
                var pl = PlayerDriver.LocalPlayer;
                float drained = pl != null ? 1f - Mathf.Clamp01(pl.GetShieldRatio) : 0f;
                want = 0.35f + 0.5f * drained;
            }
            _squeezeDark = Mathf.MoveTowards(_squeezeDark, want, Time.deltaTime * (want > _squeezeDark ? 0.8f : 1.5f));
            _squeezePulse = Mathf.MoveTowards(_squeezePulse, 0f, Time.deltaTime * 2.5f);
            float a = Mathf.Clamp01(_squeezeDark + 0.15f * _squeezePulse * (_squeezing ? 1f : 0f));
            if (a <= 0f) return;
            _softVignette ??= MakeSoftVignette();
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, a);
            ODraw(new Rect(0, 0, Screen.width, Screen.height), _softVignette, ScaleMode.StretchToFill);
            ODraw(new Rect(0, 0, Screen.width, Screen.height), _softVignette, ScaleMode.StretchToFill);   // twice: a deeper edge
            GUI.color = old;
        }

        /// <summary>Mad and holding you: she squeezes the shield ball – it drains in pulses, pops, and then she stops.</summary>
        private void Squeeze()
        {
            var pl = PlayerDriver.LocalPlayer;
            if (pl == null || Time.time < _squeezeTick) return;
            _squeezeTick = Time.time + 0.8f;
            try
            {
                float max = pl.shield.maxCharge.GetModifiedValue;
                const float Floor = 0.2f;   // she stops at 20%: the pop is saved for her mouth
                float r = pl.GetShieldRatio;
                if (r <= Floor + 0.005f)
                {
                    if (_squeezing) { Log.LogInfo("[Cage] she squeezed your shield down to 20% – that's enough"); }
                    _shieldPopped = true; _squeezing = false;   // done (the name is older than the rule)
                    return;
                }
                _squeezing = true;
                // a pulse of pressure: a short tremor, and the edges of the view close in a little more
                _squeezePulse = 1f; Sig("Squeeze");
                // NonLethal: it never goes past the shield
                pl.DamageShield(Mathf.Clamp((r - Floor) * max, 0.01f, max * 0.1f), DamageTags.NonLethal | DamageTags.IgnoreDifficulty | DamageTags.IgnoreDamageCall);
            }
            catch (Exception e) { _shieldPopped = true; Log.LogWarning($"[Cage] squeeze failed: {e.Message}"); }
        }
    }
}
