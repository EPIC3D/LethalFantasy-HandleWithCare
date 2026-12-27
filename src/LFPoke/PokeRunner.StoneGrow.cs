using HarmonyLib;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// The lobby stone rubbed with the clock: Akipo keeps growing until midnight, stage by stage, with the game's own growth (PokeRunner.Growth.cs).
    /// Steps and waiting times are those of a mission: the game's growth bar, read as if her lobby size were the size she starts a mission with.
    /// At midnight, or when the stone is rubbed again, she is her lobby size again. Lobby only.
    /// </summary>
    public partial class PokeRunner
    {
        private const float SgStart = 3f, SgFill = 2f;   // scale she starts a mission with; charge a second (a mission: 0.4 by itself, the rest from houses and what she eats; a first bar is 50)

        private static Giantess _sgG;   // growing by the stone
        internal static bool StoneGrows(Giantess g) => !(_sgG is null) && _sgG == g;
        private bool _sgOn, _sgEnd; private int _sgDay; private float _sgStuckAt; private bool _srHalted; private float _sgBreakAt; private string _sgWaits; private System.Action _dStoneGrow;

        private void StoneGrowWish(bool on)
        {
            if (on) { _sgOn = true; _sgEnd = false; _sgWaits = null; }
            else if (_sgG is null) { _sgOn = false; _sgRush = 0; }
            else _sgEnd = true;
        }

        private void StoneGrowForget() { StompForget(); _sgG = null; _sgOn = _sgEnd = false; _sgWaits = null; _sgRush = 0; }

        /// <summary>The game's growth bar at her size, in lobby measure (from the postfix on UpdateGiantessValues).</summary>
        internal static bool StoneGrowBar(Giantess g, out float step, out float charge)
        {
            step = charge = 0f;
            if (!StoneGrows(g) || !BaseScale.TryGetValue(g, out float b) || !(b > 0f)) return false;
            float v = Giantess.growthBarCalculation.GetValue(Mathf.Max(SgStart, g.scale / b * SgStart));
            step = v * b / SgStart * (Instance != null && Instance._sgRush > 0 ? Instance._sgStep : 1f); charge = 100f * v;
            return true;
        }

        /// <summary>Every frame (Update).</summary>
        private void UpdateStoneGrow()
        {
            TwinGuard();
            if (!_sgOn) return;
            if (!InLobbyNow || (!(_sgG is null) && _sgG == null)) { StoneGrowForget(); return; }
            var tod = TimeOfDay.Instance;
            if (_sgG is null) { StoneGrowStart(tod); return; }
            var g = _sgG; var gr = g.growth;
            _tinyClock = tod != null ? tod.time : _tinyClock + Time.deltaTime * 4f / 3f;
            int day = Mathf.FloorToInt(_tinyClock / TinyDay);
            if (day < _sgDay) _sgDay = day;
            if (!_sgEnd && day > _sgDay) { Log.LogInfo("[Stone] midnight"); _sgEnd = true; }
            if (_destroyWhenGrown && g.aiLogic?.currentBehaviour is GiantessBehaviourGrow && Time.time >= _sgBreakAt) { _sgBreakAt = Time.time + 0.3f; BreakAround(g); }
            if (_destroyWhenGrown && IsGrown(g) && _hardened.Add(g)) HardenColliders(g);
            bool climbed = PlayerDriver.LocalPlayer != null && PlayerDriver.LocalPlayer.footGrabbed;
            bool palm = _gpStep == Gp.Up && _gpG == g;
            string why = GpOn && !palm ? "taking you up or down" : HhBusy ? "picking up a house" : StoneGrowBusy(g, climbed || palm);
            // a stage or the way back is due, but her idle doesn't let go: begin it anew
            bool queued = !palm && !GpOn && g.aiLogic?.currentBehaviour is GiantessBehaviourStandIdle && g.aiLogic.nextBehaviourQueue.behaviour != null || palm && g.aiLogic?.nextBehaviourQueue.behaviour != null;
            if (!queued || !(_trG is null)) _sgStuckAt = Time.time; else if (Time.time - _sgStuckAt > (_sgRush > 0 ? 1.5f : 5f)) { _sgStuckAt = Time.time; Log.LogInfo("[Stone] her idle held her up: begun anew"); IdleAnew(g); }
            float fill = SgFill * (_sgRush > 0 ? RushFill : 1f);
            bool grows = IsGrowing(g), due = gr != null && !gr.disableGrowth && gr.growthCharge + fill * Time.deltaTime >= gr.growthMaxCharge;
            if (_sgEnd || due) { if (Walking(g) && !_srHalted) { _srHalted = true; ((LobbyWalk)g.aiLogic.currentBehaviour).Halt(); } }   // she stands still for it
            else { _srHalted = false; bool free = why == null && !grows; if (!StompTick(g, free && !climbed)) StoneStroll(g, free, climbed); }
            if (_sgEnd)
            {
                if (palm) { if (!IsGrowing(g)) GpPutDown(); return; }   // you first
                if (HhOn) { HhAway(); return; }
                if (climbed && why == null) why = "climbed on";   // (let go first)
                if (why != null) { StoneGrowWaits("shrink back", why); return; }
                StoneGrowForget();
                if (_stoneUp) { _stoneUp = false; _stoneFlash = 1f; }
                try { g.fresnelAnimation?.ApplyGrowthSmallBurst(); } catch { }   // (takes the glow off her too)
                if (OutOfTown(g)) { BasePose[g] = _walkHome[g]; Log.LogInfo("[Stone] she is out of town: back to her own place"); }   // (you couldn't get to her)
                else BasePose[g] = (new Vector3(g.GetPosition().x, WalkHeight(g, g.GetPosition()), g.GetPosition().z), g.GetRotation());   // right where she stands now
                if (IsGrown(g)) StartCoroutine(ShrinkBack(g, BaseScale[g])); else RestoreLobbyState(g);
                return;
            }
            if (gr != null && gr.disableGrowth) _sgRush = 0;
            if (gr == null || gr.disableGrowth || IsGrowing(g)) return;   // as big as the game lets her, or on it
            float full = gr.growthMaxCharge, c = gr.growthCharge + fill * Time.deltaTime;
            if (c < full) { gr.growthCharge = c; return; }
            if (why != null) { gr.growthCharge = full * 0.99f; StoneGrowWaits("grow", why); return; }
            _sgWaits = null; gr.growthCharge = full;
            Log.LogInfo($"[Stone] a growth stage: scale {g.scale:0.00} (x{g.scale / BaseScale[g]:0.0}), midnight in {(TinyDay - Mathf.Repeat(_tinyClock, TinyDay)) * 0.75f:0} s");
            StartCoroutine(GrowSoon(g)); if (_sgRush > 0) _sgRush--;
        }

        private void StoneGrowStart(TimeOfDay tod)
        {
            Giantess g = null; foreach (var x in AllGiantesses()) if (IsAkipo(x)) g = x;
            if (g == null || g.animator == null || g.growth == null || !(TinyG is null)) return;
            if (_followG == g) { _followG = null; Log.LogInfo("[Walk] following ends: she is going to grow"); }
            if (g.aiLogic?.currentBehaviour is LobbyWalk w) { if (_sgWaits != "walking") w.Halt(); StoneGrowWaits("grow", "walking"); return; }
            string why = StoneGrowBusy(g, false); if (why == null && IsGrowing(g)) why = "growing already";
            if (why != null) { StoneGrowWaits("grow", why); return; }
            if (_sgRush == 0 && !StoneBolt(g, StoneGreen)) return;   // the stone's magic has to reach her first
            _sgWaits = null; _sgEnd = false;
            WalkRemember(g); _srHalted = false; _srAt = Time.time + 7f;
            UnlockLobbyGrowth(g);
            if (!BaseScale.ContainsKey(g)) { StoneGrowForget(); _stoneUp = false; return; }
            _sgG = g;
            _tinyClock = tod != null ? tod.time : 480f; _sgDay = Mathf.FloorToInt(_tinyClock / TinyDay);
            try { g.UpdateGiantessValues(); } catch { }
            g.growth.growthCharge = g.growth.growthMaxCharge;   // the first stage at once
            Found("big"); Log.LogInfo($"[Stone] she grows until midnight, in {(TinyDay - Mathf.Repeat(_tinyClock, TinyDay)) * 0.75f:0} s; the game's biggest size: scale {SetupManager.Instance.gts_MaxScale:0.0}, now {g.scale:0.00}");
        }

        /// <summary>What keeps her from growing or shrinking right now (null: nothing).</summary>
        private string StoneGrowBusy(Giantess g, bool climbed)
        {
            if (FoursPosed && FoursPosedG == g || _foursG == g || FoursGrown(g)) return "on all fours";
            if (_amuletGrow.ContainsKey(g)) return "grown by her pendant";
            if (!(_trG is null) && _trG == g) return "on the ground";
            if (_shrinking || Crawling.Contains(g)) return "busy";
            if (g.aiLogic == null || !(g.aiLogic.currentBehaviour is GiantessBehaviourStandIdle) || g.aiLogic.nextBehaviourQueue.behaviour != null || _growPending.Contains(g)) return "busy";
            return climbed || RoamNoAllowed(g) ? null : "with you";
        }

        // ---- the lines round a growth: the game says one before and one after every stage, and doesn't let her go on while anybody talks
        private const float GrowTalkRest = 45f; private float _gtStart = -999f, _gtEnd = -999f;
        /// <summary>May this line come? Seldom, in the lobby; between the quick stages of a potion only the first one.</summary>
        private bool GrowTalk(string key)
        {
            if (key == null || !InLobbyNow) return true; bool end = key.EndsWith("GROW_END", System.StringComparison.Ordinal); if (!end && !key.EndsWith("GROW_START1", System.StringComparison.Ordinal) && !key.EndsWith("GROW_START2", System.StringComparison.Ordinal)) return true;   // (the game's own groups; single lines of ours are named to the end)
            float now = Time.time; if (end ? _sgRush > 0 || now < _gtEnd : now < _gtStart) return false;
            if (end) _gtEnd = now + GrowTalkRest; else if (key.EndsWith("GROW_START2", System.StringComparison.Ordinal)) _gtStart = now + GrowTalkRest; return true;   // (the two halves of the first one belong together)
        }

        [HarmonyPatch]
        internal static class GrowTalkPatches
        {
            [HarmonyPrefix, HarmonyPatch(typeof(DialogueManager), nameof(DialogueManager.AddDialgoueGroup), typeof(Giantess), typeof(string), typeof(TagFilters))]
            private static bool Line(string key) => Instance == null || Instance.GrowTalk(key);
            [HarmonyPrefix, HarmonyPatch(typeof(DialogueManager), nameof(DialogueManager.AddDialgoueGroup), typeof(Giantess), typeof(string), typeof(int), typeof(TagFilters))]
            private static bool LineWith(string key) => Instance == null || Instance.GrowTalk(key);
            // more stages to come: she doesn't wait till everybody has finished talking
            [HarmonyPostfix, HarmonyPatch(typeof(GiantessBehaviourGrow), nameof(GiantessBehaviourGrow.IsDone))]
            private static void Done(GiantessBehaviourGrow __instance, ref bool __result)
            { if (!__result && Instance != null && Instance._sgRush > 0 && InLobbyNow && __instance.state == GiantessBehaviourGrow.BehaviourState.Pause && __instance.stateTime >= 0.3f) __result = true; }
        }

        private void StoneGrowWaits(string what, string why) { if (_sgWaits == why) return; _sgWaits = why; Log.LogInfo($"[Stone] she will {what}, but she is {why} now"); }
    }
}
