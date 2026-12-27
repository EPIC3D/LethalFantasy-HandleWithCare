using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// The twins nod off at night, sitting as they always sit: head down, eyes shut, z's. Asleep they fidget, chatter, look and talk no more, whoever is about, you or small Akipo.
    /// A touch (yours, or small Akipo's hand or seat on a foot) wakes the one touched; she stretches, and all is as usual. Not while anything goes on with her. Prefix `_td`; Page Up in debug mode.
    /// </summary>
    public partial class PokeRunner
    {
        private ConfigEntry<bool> _tdCfg; private System.Action _dTwinDoze, _dTwinDozePose;
        private void BindTwinDoze(ConfigFile cfg) => _tdCfg = cfg.Bind("Lobby", "TwinsDoze", true, "The twins nod off at night, sitting. A touch wakes them.");

        private sealed class Doze { public bool on, chat; public float w, at = -1f, z, face, stretch = -1f, stretchTill, phase, from; public string said; }
        private readonly Dictionary<Giantess, Doze> _td = new Dictionary<Giantess, Doze>();
        private const float TdAgain = 120f, TdNeck = 13f, TdHead = 19f, TdSink = 7f, TdCycle = 5.2f, TdSinks = 23f;   // s without a touch until she nods off again; degrees forward, and how much further her head sinks; s of a breath; s until it jerks up a little
        private float _tdLook, _tdTestTill, _tdMeetNext; private Giantess _tdNext; private float _tdNextAt;

        /// <summary>This twin sleeps: she notices nothing.</summary>
        private bool TdAsleep(Giantess g) => _td.Count > 0 && !(g is null) && _td.TryGetValue(g, out var d) && d.on;
        internal static bool TwinAsleep(Giantess g) => Instance != null && Instance.TdAsleep(g);
        private bool TdAsleep(CharacterType ch) { if (_td.Count > 0) foreach (var kv in _td) if (kv.Value.on && kv.Key != null && kv.Key.dialogue != null && kv.Key.dialogue.character == ch) return true; return false; }

        private string TdBusy(Giantess g, bool test)
        {
            if (!TwinThere(g) || !(g.aiLogic.currentBehaviour is GiantessBehaviourLobbyTwinsIdle ti) || g.aiLogic.nextBehaviourQueue.behaviour != null) return "busy";
            if (ti.state != GiantessBehaviourLobbyTwinsIdle.BehaviourState.Idle && ti.state != GiantessBehaviourLobbyTwinsIdle.BehaviourState.Talking) return "a gesture";
            if (Plugin_Active.Poses.TryGetValue(g, out Pose p) && p != Pose.Free) return "you are with her";
            if (FeetBusy(g) || SomeoneBetween(g) || _nestG == g || _listenG == g || _dropping || IsClimbing() || HangingNow || !FreeButForHer(PlayerDriver.LocalPlayer)) return "you are with her";
            var pl = PlayerDriver.LocalPlayer; if (pl == null || OnHer(g, pl.transform.position, HipUnit(g))) return "you are on her";
            if (TinyPickedBy(g) || _tfOn && _tfG == g || _tlRun != null && !(TinyG is null) && TinyG != null && Flat(TinyG.GetPosition() - g.GetPosition()).magnitude < 1.5f * HipUnit(g) && !TdTinyIdle) return "small Akipo is with her";
            if (_nyOn) return "fireworks"; if (DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress) return "talking";
            return !test && _busyUntil.TryGetValue(g, out float b) && Time.time < b - 15f + TdAgain ? "just touched" : null;   // (MarkBusy: last touch + 15 s)
        }
        private bool TdTinyIdle => _tgIdle || _slOn;   // (nothing to do with the twins)

        /// <summary>Update.</summary>
        private void TwinDozeTick()
        {
            float now = Time.time;
            if (!InLobbyNow) { if (_td.Count > 0) _td.Clear(); _tdNext = null; return; }
            if (_debug.Value && !InputTaken && Input.GetKeyDown(KeyCode.PageUp))
            {
                bool any = false; foreach (var kv in _td) any |= kv.Value.on;
                if (any) { _tdTestTill = 0f; foreach (var x in AllGiantesses()) if (TdAsleep(x)) TdWake(x, "test", 0.8f); }
                else { _tdTestTill = now + 300f; foreach (var kv in _td) kv.Value.at = now + 1f; Log.LogInfo("[Doze] test: they are to nod off"); }
            }
            bool test = now < _tdTestTill, night = test || _tdCfg.Value && NiPartNow() == 3;
            if (_tdNext != null && now > _tdNextAt) { var x = _tdNext; _tdNext = null; TdWake(x, "the noise", 1.5f); }
            if (now >= _tdLook)
            {
                _tdLook = now + 0.5f;
                foreach (var g in AllGiantesses())
                {
                    if (!IsTwinGts(g) || g.animator == null) continue; if (!_td.TryGetValue(g, out var d)) _td[g] = d = new Doze();
                    if (!night) { d.at = -1f; if (d.on) TdWake(g, "morning", 0.6f + Random.Range(0f, 4f)); else if (d.chat) TdChat(g, d); continue; }
                    if (d.on) continue;
                    if (d.at < 0f) d.at = now + (test ? Random.Range(1f, 4f) : Random.Range(12f, 45f));
                    if (now < d.at || TdBusy(g, test) != null) continue;
                    var ti = (GiantessBehaviourLobbyTwinsIdle)g.aiLogic.currentBehaviour;
                    if (ti.doTalking) foreach (var x in AllGiantesses()) if (IsTwinGts(x)) { if (!_td.TryGetValue(x, out var e)) _td[x] = e = new Doze(); e.chat = true; }
                    if (ti.state == GiantessBehaviourLobbyTwinsIdle.BehaviourState.Talking) { _chatStop.Add(g); continue; }   // (their chatter ends first)
                    TdSleep(g, d);
                }
            }
            foreach (var kv in _td)
            {
                var g = kv.Key; var d = kv.Value; if (g == null || g.animator == null) continue;
                if (d.on) { string why = TdUp(g, d); if (why != null) TdWake(g, why, why == "you are on her" ? 2f : -1f); else TdSleeping(g, d); }
                else if (d.stretch > 0f && now > d.stretch) TdStretch(g, d);
            }
        }

        private void TdSleep(Giantess g, Doze d)
        {
            d.on = true; d.from = d.phase = Time.time; d.stretch = -1f; d.z = Time.time + 3f; d.face = 0f; _waitingReturn = false; var dm = DialogueManager.Instance; d.said = dm != null ? dm.lastExpression.text : null;
            try { g.UpdateAnimationModifierSpeed(0.55f); g.attentionManager.ForceRefresh(); } catch { }
            Log.LogInfo($"[Doze] {g.dialogue.character} nods off");
        }

        /// <summary>What else ends it: the game wants something of her, or you are up on her.</summary>
        private string TdUp(Giantess g, Doze d)
        {
            if (!TwinThere(g) || g.aiLogic.nextBehaviourQueue.behaviour != null) return "something begins with her"; if (Plugin_Active.Poses.TryGetValue(g, out Pose p) && p != Pose.Free) return "you are with her";
            if (_nyOn) return "fireworks"; if (TinyPickedBy(g)) return "small Akipo";
            var pl = PlayerDriver.LocalPlayer; if (pl != null && OnHer(g, pl.transform.position, HipUnit(g))) return "you are on her";
            var dm = DialogueManager.Instance; return dm != null && dm.IsInProgress && dm.lastExpression.character == g.dialogue.character && dm.lastExpression.text != d.said ? "she has something to say" : null;
        }

        private void TdSleeping(Giantess g, Doze d)
        {
            float now = Time.time; HoldFidgets(g);
            if (now > d.face && now > d.from + 1f) { d.face = now + 0.5f; BdSnFace(g, ExpressionEnum.Happy, ExpressionEnum.MouthI); }
            if (now > d.z) { d.z = now + 1.75f; var head = g.animator.GetBoneTransform(HumanBodyBones.Head); if (head != null) StartCoroutine(NiZed(head, HipUnit(g), _niZs++ % 3, 0.36f)); }   // (from above her hat, not out of it)
        }

        /// <summary>She is awake at once. stretch: seconds until she stretches, less than 0 = not at all.</summary>
        private void TdWake(Giantess g, string why, float stretch)
        {
            if (!TdAsleep(g)) return; var d = _td[g]; d.on = false; d.at = Time.time + TdAgain; Log.LogInfo($"[Doze] {g.dialogue?.character} wakes: {why}");
            try
            {
                g.expressionManager.eyeOverride.ClearEvent(); g.expressionManager.mouthOverride.ClearEvent(); MoodFaceBack(g);
                if (g.aiLogic.currentBehaviour is GiantessBehaviourLobbyTwinsIdle) { g.ClearAnimationModifierSpeed(); g.attentionManager.ForceRefresh(); }
            }
            catch { }
            if (stretch >= 0f) { d.stretch = Time.time + stretch; d.stretchTill = d.stretch + 25f; }
        }

        /// <summary>From MarkBusy: you touch her.</summary>
        private void TdTouched(Giantess g) { if (TdAsleep(g)) TdWake(g, "you touch her", 2f); }

        /// <summary>Small Akipo touches her foot, or sits on it: awake, and soon the other one too; then they have a lot to wonder about.</summary>
        private void TdTiny(Giantess g, float words)
        {
            if (!TdAsleep(g)) return; TdWake(g, "small Akipo touches her", 3f); _tlTwinNext = Mathf.Min(_tlTwinNext, Time.time + words);
            foreach (var x in AllGiantesses()) if (x != g && TdAsleep(x)) { _tdNext = x; _tdNextAt = Time.time + Mathf.Max(1.5f, words - 2.5f); }
        }

        /// <summary>Once your hand is off her and nothing else goes on: arms up (Red's third idle animation, Blue's first).</summary>
        private void TdStretch(Giantess g, Doze d)
        {
            float now = Time.time; if (now > d.stretchTill) { d.stretch = -1f; return; }
            if (_busyUntil.TryGetValue(g, out float b) && now < b - 15f + 2f || TdBusy(g, true) != null) return;
            var ti = (GiantessBehaviourLobbyTwinsIdle)g.aiLogic.currentBehaviour; if (ti.state != GiantessBehaviourLobbyTwinsIdle.BehaviourState.Idle) return;
            d.stretch = -1f; ti.CrossFadeTargetNormalizedTime(g.giantessIK, ti.idleAnimation + (g.dialogue.character == CharacterType.RedTwin ? " Fidget 3" : " Fidget 1"), 0.1f);
            ti.State(GiantessBehaviourLobbyTwinsIdle.BehaviourState.IdleInterrupt); Log.LogInfo($"[Doze] {g.dialogue.character} stretches");
        }

        /// <summary>By day they chatter again, if they did before; both at the same time.</summary>
        private void TdChat(Giantess g, Doze d)
        {
            if (d.w > 0f || d.stretch > 0f || TdBusy(g, false) != null) return; Giantess other = null;
            foreach (var x in AllGiantesses()) if (IsTwinGts(x) && x != g) other = x;
            if (other == null || !_td.TryGetValue(other, out var e) || e.on || e.stretch > 0f || TdBusy(other, false) != null) return;
            foreach (var x in new[] { g, other }) { var ti = (GiantessBehaviourLobbyTwinsIdle)x.aiLogic.currentBehaviour; ti.doTalking = true; ti.interruptTime = Time.time + Random.Range(2f, 5f); ti.State(GiantessBehaviourLobbyTwinsIdle.BehaviourState.Talking); }
            d.chat = e.chat = false; Log.LogInfo("[Doze] the twins chatter again");
        }

        /// <summary>LateUpdate: her head hangs, sinks a little further and comes up again; slow breathing.</summary>
        private void TwinDozePose()
        {
            foreach (var kv in _td)
            {
                var g = kv.Key; var d = kv.Value; if (g == null || g.animator == null || !d.on && d.w <= 0f) continue;
                d.w = Mathf.MoveTowards(d.w, d.on ? 1f : 0f, Time.deltaTime / (d.on ? 3.5f : 0.7f)); float w = Mathf.SmoothStep(0f, 1f, d.w), t = Time.time - d.phase; bool red = g.dialogue != null && g.dialogue.character == CharacterType.RedTwin;
                float s = Mathf.Repeat(t + (red ? 0f : 9f), TdSinks) / TdSinks, sink = s < 0.95f ? Mathf.SmoothStep(0f, 1f, s / 0.95f) : 1f - Mathf.SmoothStep(0f, 1f, (s - 0.95f) / 0.05f), a = 0.5f - 0.5f * Mathf.Cos(t * 2f * Mathf.PI / TdCycle);
                Vector3 r = g.transform.right, f = g.transform.forward;
                Turn(HumanBodyBones.Chest, r, -1.8f * a); Turn(HumanBodyBones.Neck, r, TdNeck + 1.4f * a); Turn(HumanBodyBones.Head, r, TdHead + TdSink * sink); Turn(HumanBodyBones.Head, f, red ? 6f : -6f);
                void Turn(HumanBodyBones b, Vector3 axis, float deg) { var x = g.animator.GetBoneTransform(b); if (x != null) x.rotation = Quaternion.AngleAxis(deg * w, axis) * x.rotation; }
            }
        }

        [HarmonyPatch]
        internal static class TwinDozePatches
        {
            [HarmonyPostfix, HarmonyPatch(typeof(GiantessBehaviourLobbyTwinsIdle), nameof(GiantessBehaviourLobbyTwinsIdle.GetSpineRotationOffset))]
            private static void NoLean(Giantess giantess, ref Quaternion __result) { var me = Instance; if (me != null && me._td.Count > 0 && giantess != null && me._td.TryGetValue(giantess, out var d) && d.w > 0f) __result = Quaternion.Slerp(__result, Quaternion.identity, d.w); }   // (she leans towards you when you are near)
        }
    }
}
