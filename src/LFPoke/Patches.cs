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
    /// <summary>Which pose she is in: decides what can be touched.</summary>
    internal enum Pose { Free, Hold, Hug, Lap, Massage }

    internal static class Plugin_Active
    {
        internal static int HeldFrame = -100;   // last frame a grab behaviour ran (the player is in someone's hand)
        internal static readonly Dictionary<Giantess, Pose> Poses = new Dictionary<Giantess, Pose>();
        internal static readonly Dictionary<Giantess, int> PoseFrame = new Dictionary<Giantess, int>();
        // Giantesses currently holding the player and following the mouse -> last frame seen.
        internal static readonly Dictionary<Giantess, int> Map = new Dictionary<Giantess, int>();
    }

    internal static class Patches
    {
        /// <summary>Akipo wonders what you want (PokeRunner.Notice.cs): she looks at you, the way the twins do when you are close.</summary>
        [HarmonyPatch(typeof(GiantessBehaviourStandIdle), nameof(GiantessBehaviourStandIdle.GetAttentionArea)), HarmonyPostfix]
        private static void NoticeGaze(GiantessBehaviourStandIdle __instance, GiantessAI giantessAI, ref AttentionArea __result)
        {
            var g = giantessAI != null ? giantessAI.giantess : null;
            if (PokeRunner.TinyLook(g, out var look) || PokeRunner.PalmLook(g, out look))
            {   // small: at you, or at what amazes her
                __result = AttentionArea.CreateDetailedAttentionArea(__instance, 65, look, AttentionArea.Area.CreateFaceAreaSoftFocus(), AttentionArea.Area.CreateEyeArea(g.scale * 0.5f), canFollowPlayer: false);
                return;
            }
            if (!PokeRunner.Noticing(g) || (DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress)) return;   // (while she talks the game steers her gaze)
            __result = AttentionArea.CreateDetailedAttentionArea(__instance, 64, PlayerDriver.GetCameraPosition(), AttentionArea.Area.CreateFaceAreaSoftFocus(), AttentionArea.Area.CreateEyeArea(g.scale * 0.5f), canFollowPlayer: false);
        }

        /// <summary>
        /// Akipo looks away from you (PokeRunner.Sulk.cs): her eyes go along, sideways and up. The game aims each eye at one point
        /// on its own (cross-eyed when that is near) and drives "look up" and "look down" with the same weight, so up and down
        /// cancel out. Here both eyes get the same angles instead: always parallel, whatever the distance.
        /// </summary>
        [HarmonyPatch(typeof(GiantessEye), "LateUpdate"), HarmonyPostfix]
        private static void AvertEyes(GiantessEye __instance, float ___totalEyeWeight, Expression ___lookLeft, Expression ___lookRight, Expression ___lookUp, Expression ___lookDown)
        {
            if (!PokeRunner.EyesAway(__instance.giantess, out float k, out float right, out float up)) return;
            try
            {
                var tf = __instance.transform;
                Vector3 f = tf.forward, to = (__instance.giantess.attentionManager.attentionEyeTransform.position - tf.position).normalized;
                float h = Vector3.SignedAngle(f, Vector3.ProjectOnPlane(to, tf.up), tf.up), v = Vector3.SignedAngle(f, Vector3.ProjectOnPlane(to, tf.right), tf.right);   // the game's own angles, to blend from
                h = Mathf.Lerp(h, right, k);
                float was = Mathf.InverseLerp(0f, __instance.verticalRange.x, v);
                float all = Mathf.Max(___totalEyeWeight, PokeRunner.FoursEyesOn(__instance.giantess, out _, out _));   // (on all fours the game's own gaze rests)
                float hw = __instance.horizontalExpressionWeight * all, vw = __instance.verticalExpressionWeight * all;
                ___lookLeft.Set(Mathf.InverseLerp(0f, __instance.horizontalRange.x, h) * hw);
                ___lookRight.Set(Mathf.InverseLerp(0f, __instance.horizontalRange.y, h) * hw);
                ___lookUp.Set(Mathf.Lerp(was, Mathf.InverseLerp(0f, __instance.verticalRange.x, -up), k) * vw);
                ___lookDown.Set(Mathf.Lerp(was, Mathf.InverseLerp(0f, __instance.verticalRange.y, -up), k) * vw);
            }
            catch (System.Exception e) { PokeRunner.EyesFailed(e); }
        }

        /// <summary>
        /// Lobby: "E" is shared by the pickup (CallGiantess) and climbing (GrabFoot). While you aim at a
        /// grabbable spot on her foot/leg, the pickup steps aside so "E" climbs; aim elsewhere to be picked up.
        /// </summary>
        /// <summary>Lobby, not climbing yet: the mod handles "E" on her foot (tap = climb, hold = pickup).</summary>
        /// <summary>
        /// Lobby, aiming at her foot: one steady prompt for the shared "E" (tap = climb, hold = call/pickup)
        /// instead of the climb and call prompts taking turns.
        /// </summary>
        [HarmonyPostfix, HarmonyPatch(typeof(InteractionDriver), nameof(InteractionDriver.GetTargetItemPrompt))]
        private static void FootPrompt(ref string __result)
        {
            try
            {
                var setup = SetupManager.Instance; var player = PlayerDriver.LocalPlayer;
                if (setup == null || !setup.isLobby || player == null || player.footGrabbed || !PokeRunner.ClimbActive) return;
                if (PokeRunner.AimedFoot == null || Time.time - PokeRunner.AimedFootTime > 0.3f) return;
                string key = PokeRunner.AimedFoot.GetMainInteractKeyString(player);
                __result = Localization.CreateButtonPromptText(key, "GAMEPLAY_FOOT_GRAB") + "\n" + Localization.CreateButtonHoldPromptText(key, "GAMEPLAY_CALL");
            }
            catch { }
        }

        /// <summary>Your ear on her tummy: the mouse doesn't turn you (no aim update at all, so nothing builds up for later).</summary>
        /// <summary>Stuck inside her (bounce): count as "under a roof", so the TTS (and the game) muffle what you hear.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(PlayerDriver), "Update")]
        private static void PlayerUnderRoof(PlayerDriver __instance)
        {
            if (PokeRunner.MuffledInside && __instance == PlayerDriver.LocalPlayer) __instance.underRoof = true;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(PlayerDriver), "UpdateAim", new System.Type[] { typeof(Vector3) })]
        private static bool NoAimWhileListening(PlayerDriver __instance) => !(PokeRunner.ListenFreeze && __instance == PlayerDriver.LocalPlayer);

        /// <summary>Looking at her bare tummy (after it growled): the game's own prompt line, "Press L: Listen".</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(InteractionDriver), nameof(InteractionDriver.GetTargetItemPrompt))]
        private static void ListenPrompt(ref string __result)
        {
            try
            {
                if (!PokeRunner.ListenPromptOn) return;
                string mine = string.Format(Localization.GetString("GAMEPLAY_PRESS"), "L") + (PokeRunner.ListenPromptStop ? ": Stop listening" : ": Listen");
                __result = string.IsNullOrEmpty(__result) ? mine : __result + "\n" + mine;   // under the game's own (the "E" pickup stays)
            }
            catch { }
        }

        /// <summary>Stuck inside her (bounce): the game's own prompt line only says how to struggle (no "E: Call").</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(InteractionDriver), nameof(InteractionDriver.GetTargetItemPrompt))]
        private static void StrugglePrompt(ref string __result)
        {
            try
            {
                if (!PokeRunner.StuckInside) return;
                __result = PokeRunner.StrugglePromptShown ? string.Format(Localization.GetString("GAMEPLAY_PRESS"), KiriInputManager.Instance.GetKeyStringQuick(KiriKey.Jump)) + ": Struggle" : "";
            }
            catch { }
        }

        /// <summary>Stuck inside her: the game's Interact / Use keys do nothing (no pickup in the dark).</summary>
        [HarmonyPrefix, HarmonyPatch(typeof(KiriInputManager), nameof(KiriInputManager.GetKeyDown))]
        private static bool NoUseKeyDown(KiriKey key, ref bool __result) { if (PokeRunner.StuckInside && (key == KiriKey.Interact || key == KiriKey.Use)) { __result = false; return false; } return true; }
        [HarmonyPrefix, HarmonyPatch(typeof(KiriInputManager), nameof(KiriInputManager.GetKey))]
        private static bool NoUseKey(KiriKey key, ref bool __result) { if (PokeRunner.StuckInside && (key == KiriKey.Interact || key == KiriKey.Use)) { __result = false; return false; } return true; }

        /// <summary>Stuck inside her: no picking up / calling / anything with "E".</summary>
        [HarmonyPrefix, HarmonyPatch(typeof(InteractionDriver), nameof(InteractionDriver.OnParentUpdate))]
        private static bool NoInteractWhileStuck() => !PokeRunner.StuckInside;

        /// <summary>Show the game's pointing / open-hand cursor while you aim at a spot of her you can poke / stroke.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(InteractionDriver), nameof(InteractionDriver.GetInteractableType))]
        private static void HoverCursor(ref InteractableType __result)
        {
            if (PokeRunner.StuckInside) { __result = InteractableType.None; return; }
            if (__result == InteractableType.None && PokeRunner.HoverIcon != InteractableType.None) __result = PokeRunner.HoverIcon;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GrabFoot), nameof(GrabFoot.CanMainInteract))]
        private static void TakeOverFirstGrab(GrabFoot __instance, PlayerDriver player, ref bool __result)
        {
            if (PokeRunner.TinyInArms || PokeRunner.IsTiny(__instance.giantess)) { __result = false; return; }
            var setupL = SetupManager.Instance;
            if (setupL != null && setupL.isLobby && !PokeRunner.ClimbActive) { __result = false; return; }   // no perk: no climbing in the lobby
            if (!__result || !PokeRunner.LobbyClimbing || PokeRunner.ClimbBypass) return;
            var setup = SetupManager.Instance;
            if (setup == null || !setup.isLobby || player == null || player.footGrabbed) return;
            PokeRunner.AimedFoot = __instance;
            PokeRunner.AimedFootFrame = Time.frameCount;
            PokeRunner.AimedFootTime = Time.time;
            __result = false;
        }

        /// <summary>
        /// The lobby computes an invalid (NaN) growth scale. The game's growth uses it for the end size, which
        /// made her size NaN (crash). Keep it valid in the lobby: 10% of her size per stage step, bar size 100.
        /// </summary>
        /// <summary>
        /// When the game's growth finishes in the lobby, the AI would pick a random next behaviour (walking etc.,
        /// which need level paths the lobby doesn't have). Go straight back to her lobby behaviour instead.
        /// </summary>
        /// <summary>The game re-applies her collider strength now and then: keep full strength while she is grown.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(ArmatureCollider), nameof(ArmatureCollider.SetCapsuleProperties))]
        private static void KeepGrownStrength(ArmatureCollider __instance, Giantess giantess)
        {
            if (!PokeRunner._destroyWhenGrown || !(PokeRunner.FgrBreaks(giantess) || PokeRunner.BlHard(giantess) || (PokeRunner.IsGrown(giantess) && (PokeRunner.FootClimberPerk() || PokeRunner.StoneGrows(giantess))))) return;
            __instance.movementCapsuleProps = new ArmatureCollider.CapsuleProperties(1f, 1f, 5f, 5f);
            __instance.stepCapsuleProps = new ArmatureCollider.CapsuleProperties(4f, 20f, 5f, 1f);
            __instance.stepLightCapsuleProps = new ArmatureCollider.CapsuleProperties(2f, 10f, 5f, 1f);
        }

        /// <summary>A broken house waits until nobody is at its spot (only house regrowth and the like ask this).</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(Giantess), nameof(Giantess.IsWithinStrikingRange))]
        private static void RegrowNotInHer(Giantess __instance, Vector3 position, ref bool __result)
        {
            if (!__result && PokeRunner.RegrowBlocked(__instance, position)) __result = true;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.OnCustomAnimatorIK))]
        private static bool CrawlInPlace(GiantessAI __instance)
        {
            var g = __instance.giantess;
            if (g == null || !PokeRunner.Crawling.Contains(g)) return true;
            try { if (PokeRunner.CrawlSpot.TryGetValue(g, out var spot)) g.SetPosition(spot); } catch { }
            return true;
        }

        // ---- on all fours (PokeRunner.FoursPose): her behaviour logic waits, and its standing IK doesn't pull at her feet and hands
        private static bool Fours(GiantessAI ai) => !(PokeRunner.FoursPosedG is null) && ai != null && ai.giantess == PokeRunner.FoursPosedG
            || PokeRunner.TinyInArms && ai != null && ai.giantess == PokeRunner.TinyHeld;   // (or small, in your arms)
        [HarmonyPrefix, HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.TransitionUpdate))]
        private static bool FoursTransition(GiantessAI __instance) => !Fours(__instance) && !PokeRunner.NiHolds(__instance);
        [HarmonyPrefix, HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.StateUpdate))]
        private static bool FoursState(GiantessAI __instance) => !Fours(__instance);
        [HarmonyPrefix, HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.SendBehaviourMessage))]
        private static bool FoursMessage(GiantessAI __instance) => !Fours(__instance);
        [HarmonyPrefix, HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.OnCustomAnimatorIK))]
        private static bool FoursIK(GiantessAI __instance)
        {
            if (!Fours(__instance)) return true;
            var a = __instance.animator;   // (or the last standing goals keep pulling: tangled legs)
            if (a == null) return false;
            for (var l = AvatarIKGoal.LeftFoot; l <= AvatarIKGoal.RightHand; l++) { a.SetIKPositionWeight(l, 0f); a.SetIKRotationWeight(l, 0f); }
            for (var h = AvatarIKHint.LeftKnee; h <= AvatarIKHint.RightElbow; h++) a.SetIKHintPositionWeight(h, 0f);
            return false;
        }

        /// <summary>Kneeling to offer her lap: her idle foot IK lets go, her shoes sit like in the game's own lap scene.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.OnCustomAnimatorIK))]
        private static void LapKneelFeet(GiantessAI __instance) => PokeRunner.LapFeet(__instance.giantess);

        [HarmonyPostfix, HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.GetCurrentFootRotationOffset))]
        private static void LapKneelShoes(GiantessAI __instance, ref Quaternion __result)
        {
            float k = PokeRunner.LapKneel(__instance.giantess);
            if (k <= 0f) return;
            try { __result = Quaternion.Slerp(__result, __instance.giantess.variation.currentShoeVariation.sitRotationOffset, k); } catch { }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.TransitionUpdate))]
        private static bool BackToLobbyAfterGrow(GiantessAI __instance)
        {
            try
            {
                var g = __instance.giantess;
                var cur = __instance.currentBehaviour;
                if (g == null || !(cur is GiantessBehaviourGrow) || __instance.nextBehaviourQueue.behaviour != null) return true;
                if (SetupManager.Instance == null || !SetupManager.Instance.isLobby) return true;
                if (!PokeRunner.LobbyBehaviour.TryGetValue(g, out var lobby) || lobby == null) return true;
                if (!cur.IsDone(__instance)) return true;
                cur.BehaviourEnd(__instance);
                __instance.previousBehaviour = cur;
                __instance.currentBehaviour = lobby;
                lobby.BehaviourStart(__instance);
                return false;
            }
            catch { return true; }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Giantess), nameof(Giantess.UpdateGiantessValues))]
        private static void KeepGrowthValuesValid(Giantess __instance)
        {
            var setup = SetupManager.Instance;
            if (setup == null || !setup.isLobby || __instance == null) return;
            if (float.IsNaN(__instance.scale) || __instance.scale <= 0f) return;
            if (float.IsNaN(__instance.scaleExponentialScale) || __instance.scaleExponentialScale <= 0f)
                __instance.scaleExponentialScale = __instance.scale * 0.1f;
            var gr = __instance.growth;
            if (gr != null && PokeRunner.StoneGrowBar(__instance, out float step, out float bar)) { __instance.scaleExponentialScale = step; gr.growthMaxCharge = bar; }
            if (gr != null && !(gr.growthMaxCharge > 0f)) gr.growthMaxCharge = 100f;
        }

        /// <summary>Lobby: every climbing step on her foot/leg fills her growth bar a bit.</summary>
        // Climbing shrunk: the game keeps you half a metre off her skin whatever your size – too far for tiny arms. Scale it with you.
        [HarmonyPrefix, HarmonyPatch(typeof(GrabFoot), "GetOffsetedPosition")]
        static bool ClimbOffsetShrunk(Unity.Mathematics.float3 position, Unity.Mathematics.float3 normal, ref Vector3 __result)
        {
            if (!PokeRunner.ShrunkNow) return true;
            float k = 0.5f * ShrunkClimbK();
            __result = (Vector3)position + (Vector3)normal * k;
            return false;
        }

        // Her outfit changed (clothes, skirt, shoes, legwear, accessories, mesh repair): what we cached about her is looked up again.
        [HarmonyPostfix]
        [HarmonyPatch(typeof(GiantessVariation), nameof(GiantessVariation.SelectNewOutfitVariation))]
        [HarmonyPatch(typeof(GiantessVariation), nameof(GiantessVariation.SelectNewSkirtVariation))]
        [HarmonyPatch(typeof(GiantessVariation), nameof(GiantessVariation.SelectNewShoeVariation))]
        [HarmonyPatch(typeof(GiantessVariation), nameof(GiantessVariation.SelectNewSkinVariation))]
        [HarmonyPatch(typeof(GiantessVariation), nameof(GiantessVariation.ToggleAccessoryString))]
        [HarmonyPatch(typeof(GiantessVariation), nameof(GiantessVariation.RepairMeshes))]
        [HarmonyPatch(typeof(GiantessVariation), nameof(GiantessVariation.Setup))]
        static void OutfitChanged() { try { PokeRunner.ShoesOutfitChanged(); PokeRunner.GarmentsOutfitChanged(); PokeRunner.ForgetOutfit(); } catch { } }

        private static float ShrunkClimbK()
        {
            try { var pl = PlayerDriver.LocalPlayer; return pl == null ? 1f : Mathf.Clamp(pl.playerScale.GetModifiedValue, 0.2f, 1f); } catch { return 1f; }
        }

        // Climbing shrunk: a hop reaches as far as a tiny climber's (the game's 3 m is for full size).
        [HarmonyPrefix, HarmonyPatch(typeof(GiantessFootGrabManager), nameof(GiantessFootGrabManager.CheckRaycast))]
        static void ClimbHopShrunk(ref float distance)
        {
            var pl = PlayerDriver.LocalPlayer;
            if (PokeRunner.ShrunkNow && pl != null && pl.footGrabbed) distance *= ShrunkClimbK();
        }

        // The hop starts from your last spot – also at the shrunk distance off her skin (the game uses 0.5 there too).
        [HarmonyPostfix, HarmonyPatch(typeof(GrabFoot), nameof(GrabFoot.UpdatePosition))]
        static void ClimbHopStartShrunk(GrabFoot __instance, PlayerDriver player)
        {
            if (!PokeRunner.ShrunkNow || player == null || __instance.previousTriangleIndex < 0) return;
            try
            {
                var t = __instance.giantess.footGrabManager.BarycentricToWorldValuesQuick(__instance.previousBaryCoords, __instance.previousTriangleIndex);
                player.originalPlayerPosition = (Vector3)t.position + (Vector3)t.normal * (0.5f * ShrunkClimbK());
            }
            catch { }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GrabFoot), nameof(GrabFoot.OnMainInteract))]
        private static void ClimbStep(GrabFoot __instance)
        {
            var setup = SetupManager.Instance;
            if (setup == null || !setup.isLobby || __instance == null || __instance.giantess == null) return;
            // (climbing itself doesn't charge; poking her thigh while climbing does)
        }

        // her grab spots: asked for every frame while you look at her, looked up once a second
        private static Giantess _grabsG; private static GrabFoot[] _grabs; private static float _grabsAt;
        private static GrabFoot[] GrabsOf(Giantess g)
        {
            if (_grabsG != g || Time.time >= _grabsAt) { _grabsG = g; _grabsAt = Time.time + 1f; _grabs = g.GetComponentsInChildren<GrabFoot>(); }
            return _grabs;
        }

        // debug mode: what the game's own climbing ray costs (it skins her whole body with WholeBodyGrab)
        [HarmonyPrefix, HarmonyPatch(typeof(GiantessFootGrabManager), nameof(GiantessFootGrabManager.CheckRaycast))]
        private static void GrabRayStart(out long __state) => __state = Perf.Now();
        [HarmonyFinalizer, HarmonyPatch(typeof(GiantessFootGrabManager), nameof(GiantessFootGrabManager.CheckRaycast))]
        private static void GrabRayEnd(long __state) => Perf.Add("climb ray (game)", __state);

        [HarmonyPrefix, HarmonyPatch(typeof(CallGiantess), nameof(CallGiantess.CanMainInteract))]
        private static bool LetClimbWin(CallGiantess __instance, PlayerDriver player, ref bool __result)
        {
            var gg = __instance.giantessAI != null ? __instance.giantessAI.giantess : null;
            if (PokeRunner.TinyInArms || PokeRunner.IsTiny(gg)) { __result = false; return false; }   // small, or your arms are full of her
            if (PokeRunner.IsGrown(gg) || (gg != null && PokeRunner.Crawling.Contains(gg))) { __result = false; return false; }   // grown: pickup would break the lobby
            if (!PokeRunner.ClimbActive || PokeRunner.LetClimbWinPaused) return true;
            try
            {
                var setup = SetupManager.Instance;
                if (setup == null || !setup.isLobby || player == null || player.footGrabbed) return true;
                var g = __instance.giantessAI != null ? __instance.giantessAI.giantess : null;
                if (g == null) return true;
                PokeRunner.ClimbBypass = true;
                try
                {
                    foreach (var gf in GrabsOf(g))
                        if (gf != null && gf.isActiveAndEnabled && gf.CanMainInteract(player)) { __result = false; return false; }
                }
                finally { PokeRunner.ClimbBypass = false; }
            }
            catch { }
            return true;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(CauldronCrafter), "Awake")]
        private static void CauldronAwake(CauldronCrafter __instance)
        {
            try { PokeRunner.CaptureCauldron(__instance); } catch (Exception e) { Plugin.Log.LogWarning("[Cauldron] " + e.Message); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(PlayerJumpPad), "Awake")]
        private static void JumpPadAwake(PlayerJumpPad __instance)
        {
            try { PokeRunner.CaptureJumpPad(__instance); } catch (Exception e) { Plugin.Log.LogWarning("[JumpPad] " + e.Message); }
        }

        private static void Mark(Giantess g, Pose pose)
        {
            if (g == null) return;
            Plugin_Active.Poses[g] = pose;
            Plugin_Active.PoseFrame[g] = Time.frameCount;
            Mark(g);
        }

        private static void MarkIfLevelSelect(object behaviour, GiantessAI ai, Pose pose)
        {
            var st = Traverse.Create(behaviour).Field("state").GetValue();
            if (st != null && st.ToString() == "LevelSelect") Mark(ai?.giantess, pose);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GiantessBehaviourEventHugAkipo), nameof(GiantessBehaviourEventHugAkipo.BehaviourUpdate))]
        private static void HugPose(GiantessBehaviourEventHugAkipo __instance, GiantessAI giantessAI) => MarkIfLevelSelect(__instance, giantessAI, Pose.Hug);

        [HarmonyPostfix, HarmonyPatch(typeof(GiantessBehaviourEventLapAkipo), nameof(GiantessBehaviourEventLapAkipo.BehaviourUpdate))]
        private static void LapPose(GiantessBehaviourEventLapAkipo __instance, GiantessAI giantessAI) => MarkIfLevelSelect(__instance, giantessAI, Pose.Lap);

        [HarmonyPostfix, HarmonyPatch(typeof(GiantessBehaviourEventFootMassageAkipo), nameof(GiantessBehaviourEventFootMassageAkipo.BehaviourUpdate))]
        private static void MassagePose(GiantessBehaviourEventFootMassageAkipo __instance, GiantessAI giantessAI) => MarkIfLevelSelect(__instance, giantessAI, Pose.Massage);

        private static void Mark(Giantess g)
        {
            if (g == null) return;
            var tab = LevelSelectTabGiantess.Instance;
            if (tab != null && !tab.IsRecentCharacterSelected(g.dialogue.character)) return;
            Plugin_Active.Map[g] = Time.frameCount;
        }

        // ---- walking in the lobby (PokeRunner.Walk.cs): afterwards always back to her idle (or the next order), never a random pick; and her steps are harmless
        [HarmonyPrefix, HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.TransitionUpdate))]
        private static bool BackToIdleAfterWalk(GiantessAI __instance)
        {
            if (!(__instance.currentBehaviour is LobbyWalk w) || !w.IsDone(__instance) || __instance.nextBehaviourQueue.behaviour != null) return true;
            if (w.TakeNext(__instance)) return false;
            var idle = __instance.giantess.gtsBehIdleScript;
            if (idle == null) return true;
            w.BehaviourEnd(__instance);
            __instance.previousBehaviour = w; __instance.nextMovementPath = null;
            __instance.currentBehaviour = idle; idle.BehaviourStart(__instance);
            return false;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GiantessBehaviourStandIdle), nameof(GiantessBehaviourStandIdle.GetSpineRotationOffset))]
        private static void PressBend(Giantess giantess, ref UnityEngine.Quaternion __result) => PokeRunner.TagBend(giantess, ref __result);

        [HarmonyPrefix, HarmonyPatch(typeof(CheckPlayerInMeshCollider), nameof(CheckPlayerInMeshCollider.Activate))]
        private static bool WalkFootAbove(CheckPlayerInMeshCollider __instance) => __instance.armature == null || !PokeRunner.StepsHarmless(__instance.GetGiantess) || PokeRunner.TagChases(__instance.GetGiantess);   // (tag: the shadow of her foot, as in the missions)

        [HarmonyPrefix, HarmonyPatch(typeof(CheckPlayerInMeshCollider), nameof(CheckPlayerInMeshCollider.ProcessGiantessStomp))]
        private static bool WalkFootLands(CheckPlayerInMeshCollider __instance, ref bool __result)
        {
            if (__instance.armature == null || !PokeRunner.StepsHarmless(__instance.GetGiantess)) return true;
            if (PokeRunner.TagChases(__instance.GetGiantess)) PokeRunner.Instance?.TagStep(__instance.GetGiantess, __instance.transform.position, __instance.hasPlayer);
            __result = false; if (__instance.decalRenderer != null) __instance.decalRenderer.enabled = false;
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(FootType), nameof(FootType.AttemptToSpawnCraftingItem))]
        private static bool WalkFootRaised(FootType __instance) => !PokeRunner.StepsHarmless(__instance.GetComponentInParent<Giantess>());

        // the pickup backwards (PokeRunner.PutDown.cs): how she was before, and where in the animation she takes hold of you
        [HarmonyPrefix, HarmonyPatch(typeof(GiantessBehaviourGrabPlayer), nameof(GiantessBehaviourGrabPlayer.BehaviourStart))]
        private static void AkipoGrabStart(GiantessAI giantessAI) { try { PokeRunner.Instance?.TinyOffNow(giantessAI.giantess); PokeRunner.NoteBeforeGrab(giantessAI.giantess); } catch (Exception e) { Plugin.Log.LogWarning("[PutDown] " + e.Message); } }

        [HarmonyPrefix, HarmonyPatch(typeof(GiantessBehaviourGrabPlayerBackground), nameof(GiantessBehaviourGrabPlayerBackground.BehaviourStart))]
        private static void TwinGrabStart(GiantessAI giantessAI) { try { PokeRunner.NoteBeforeGrab(giantessAI.giantess); } catch (Exception e) { Plugin.Log.LogWarning("[PutDown] " + e.Message); } }

        [HarmonyPrefix, HarmonyPatch(typeof(GiantessBehaviourGrabPlayer), nameof(GiantessBehaviourGrabPlayer.OnMessageReceived))]
        private static bool AkipoGrabs(GiantessAI giantessAI, string message) => message != "grab" || PokeRunner.NoteGrab(giantessAI.giantess, "GrabPlayer");

        [HarmonyPrefix, HarmonyPatch(typeof(GiantessBehaviourGrabPlayerBackground), nameof(GiantessBehaviourGrabPlayerBackground.OnMessageReceived))]
        private static bool TwinGrabs(GiantessBehaviourGrabPlayerBackground __instance, GiantessAI giantessAI, string message) => message != "grab" || PokeRunner.NoteGrab(giantessAI.giantess, __instance.introAnimation);

        [HarmonyPostfix, HarmonyPatch(typeof(GiantessBehaviourGrabPlayer), nameof(GiantessBehaviourGrabPlayer.BehaviourUpdate))]
        private static void AkipoHold(GiantessBehaviourGrabPlayer __instance, GiantessAI giantessAI)
        {
            Plugin_Active.HeldFrame = Time.frameCount;   // in her hand (any stage: picking up, menus, …)
            if (__instance.state == GiantessBehaviourGrabPlayer.BehaviourState.LevelSelect && !PokeRunner.PuttingDown) Mark(giantessAI.giantess, Pose.Hold);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GiantessBehaviourGrabPlayerBackground), nameof(GiantessBehaviourGrabPlayerBackground.BehaviourUpdate))]
        private static void TwinsHold(GiantessBehaviourGrabPlayerBackground __instance, GiantessAI giantessAI)
        {
            Plugin_Active.HeldFrame = Time.frameCount;
            if (__instance.state == GiantessBehaviourGrabPlayerBackground.BehaviourState.LevelSelect && !PokeRunner.PuttingDown) Mark(giantessAI.giantess, Pose.Hold);
        }
    }

    /// <summary>Her lips are busy with your hand: no line from anyone (her mouth would start talking).</summary>
    [HarmonyPatch]
    internal static class KissQuietPatch
    {
        static IEnumerable<System.Reflection.MethodBase> TargetMethods() =>
            typeof(DialogueManager).GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public)
                .Where(m => m.Name == "AddDialgoue" || m.Name == "AddDialgoueGroup" || m.Name == "AddDialgoueSmall");
        static bool Prefix() => !PokeRunner.KissQuiet;
    }
}
