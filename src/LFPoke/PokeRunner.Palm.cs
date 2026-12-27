using HarmonyLib;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Akipo grown (by the stone or by climbing): the game's own pickup is off then, so she takes you up here. Her grab animation lifts you, then you stand
    /// on her two open palms, side by side and level before her (on one, once she is big enough), where you can walk about. You are placed on her every frame with your own collision off, so no unseen
    /// wall at the edge of the lobby can push you off; she puts you down where she took you up. She may go on growing with you up there. Lobby only.
    /// </summary>
    public partial class PokeRunner
    {
        private enum Gp { Off, Turn, Grab, Up, Down, Reach, Away }   // Reach, Away: by magic (PokeRunner.StoneStomp.cs)
        private Gp _gpStep; private Giantess _gpG; private float _gpAt, _gpArm, _gpTake; private bool _gpLeft, _gpOnHer; private Vector2 _gpWalk; private Vector3 _gpFrom, _gpDownTo, _gpDownFrom, _gpSpot; private FeetSnapshot _gpFeet;
        private int _gpAsked = -9; private Giantess _gpWait; private float _gpWaitTill; private bool _gpWantDown; private Vector3 _gpStood; private System.Action _dPalm, _dPalmPose;

        private bool GpOn => _gpStep != Gp.Off;
        /// <summary>Taking you up or setting you down: her own behaviour waits (her feet stay planted).</summary>
        internal static bool GpHolds(GiantessAI ai) { var me = Instance; return me != null && ai != null && ((me._gpStep == Gp.Turn || me._gpStep == Gp.Grab || me._gpStep == Gp.Down) && me._gpG == ai.giantess || me.HhBusy && me._hhG == ai.giantess || !(me._trG is null) && me._trG == ai.giantess || !(me._baG is null) && me._baG == ai.giantess && !(ai.currentBehaviour is LobbyWalk)); }   // (or she has tripped: PokeRunner.Trip.cs; or a scene has her, but not while she turns round for it: TurnOnFeet)

        internal static bool OnPalms(Giantess g) { var me = Instance; return me != null && me._gpStep == Gp.Up && me._gpG == g; }

        /// <summary>Small Akipo has you on her palms: you are the one who shrank (PokeRunner.TinyFun.cs), and to you she is as big as ever.</summary>
        private bool GpMini => GpOn && !(TinyG is null) && _gpG == TinyG;
        private const float GpMiniTime = 12f, GpMiniDown = 5f;   // seconds of being tiny left: worth taking you up; time to put you down
        private float YouLeft() { var pl = PlayerDriver.LocalPlayer; var b = _youSmall && pl != null && pl.buffManager != null ? pl.buffManager.GetBuff<PlayerBuff>(YouBuff) : null; return b == null ? 0f : b.duration - b.elapsed; }
        private bool GpMiniCan(Giantess g, PlayerDriver pl) => TmFree() && !_tinyEnd && (_szMul == 1f || Tall) && !_siOn && !_slOn && !_hcOn && _snAt < 0f && (_tlRun == null || _tgIdle) && pl.playerScale.GetModifiedValue < 0.2f && YouLeft() > GpMiniTime;

        private void GpGo(Gp s) { _gpStep = s; _gpAt = Time.time; }

        private const float GpNear = 3f, GpNearU = 0.2f;   // how near one of her feet you have to be: metres, and hip heights on top
        private bool GpCan(Giantess g)
        {
            var pl = PlayerDriver.LocalPlayer; var cam = Camera.main;
            if (GpOn || _paFade != null || _utG != null || g == null || g.animator == null || cam == null || !IsAkipo(g) || !IsTiny(g) && !IsGrown(g) && !BlTakes(g) || !PetYouFree(pl) || pl.stunned || pl.killed || InputTaken || (IsTiny(g) ? !GpMiniCan(g, pl) : IsGrowing(g) || !Walking(g) && StoneGrowBusy(g, false) != null)) return false;
            Vector3 d = g.GetPosition() - pl.transform.position; float u = HipUnit(g);
            if (!IsTiny(g) && _gpWait != g && !BlTakes(g))
            {   // at her feet only: grown, she would else reach half the town (from further off there is the stone)
                Vector3 you = pl.transform.position, near = Vector3.one * 1e6f;
                foreach (bool left in new[] { true, false })
                {
                    var a = g.animator.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot); var b = ToesOf(g, left); if (a == null || b == null) continue;
                    Vector3 way = Flat(b.position - a.position) * 1.4f, off = Flat(you - a.position), to = way * (way.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(off, way) / way.sqrMagnitude) : 0f) - off; if (to.magnitude < near.magnitude) near = to;
                }
                return near.magnitude < GpNear + GpNearU * u && Mathf.Abs(d.y) < 0.8f * u && (near.magnitude < 0.12f * u || Vector3.Angle(Flat(cam.transform.forward), near) < 60f);
            }
            return Flat(d).magnitude < (BlTakes(g) ? BlReach : 1.6f) * u && Mathf.Abs(d.y) < 0.8f * u && (_lpOn || BlTakes(g) || Vector3.Angle(Flat(cam.transform.forward), Flat(d)) < 50f);   // (in love she doesn't ask)
        }

        private void GpStart(Giantess g)
        {
            if (!GpCan(g)) { Log.LogInfo("[Palm] she can't take you up right now"); return; }
            if (Walking(g)) { _gpWait = g; _gpWaitTill = Time.time + 8f; ((LobbyWalk)g.aiLogic.currentBehaviour).Halt(); Log.LogInfo("[Palm] she stops for you"); return; }
            if (HhOn && _hhG == g) { HhAway(); _gpWait = g; _gpWaitTill = Time.time + 8f; return; }   // the house out of her hand first
            if (IsTiny(g)) TinyLifeEnd();   // (she stops walking, or whatever she was doing)
            _gpWait = null; _gpWantDown = false; _gpStood = g.GetPosition();
            _gpG = g; _gpFrom = PlayerDriver.LocalPlayer.transform.position; _gpOnHer = false; _gpArm = _gpTake = 0f; _gpWalk = Vector2.zero; _gpMiddle = true; PalmMoodStart(); PalmArmsRest(g.animator); _gpFeet = SnapFeet(g);
            GpGo(Gp.Turn); Log.LogInfo($"[Palm] she takes you up ({(IsTiny(g) ? "small, you tiny" : $"x{(BaseScale.TryGetValue(g, out float own) ? g.scale / own : 1f):0.0}")})");
            SayIdle(CharacterType.Akipo, InRole(RoleMoment.HugStart, new[] { ("AKIPO_DIALOGUE_EVENT_HUG_RESTART_MAIDEN", DialogueExpression.Smile), ("AKIPO_DIALOGUE_FOOTGRAB_HOLD_MEDIUM_5", DialogueExpression.Smile) }), true);   // Come here little one / Are you good, little one?
        }

        /// <summary>Update.</summary>
        private void UpdatePalm()
        {
            if (!GpOn)
            {   // the prompt is up: E
                if (_hpWhole) YouWhole();
                if (!(_utG is null)) { StoneUpTick(); return; }
                if (_gpWait != null) { if (Time.time > _gpWaitTill || !InLobbyNow) _gpWait = null; else if (!Walking(_gpWait) && GpCan(_gpWait)) { GpStart(_gpWait); return; } else return; }
                if (Time.frameCount - _gpAsked <= 2 && Time.timeScale > 0f && KiriInputManager.Instance != null && KiriInputManager.Instance.GetKeyDown(KiriKey.Interact)) { if (!(TinyG is null)) { if (GpCan(TinyG)) GpStart(TinyG); } else foreach (var x in AllGiantesses()) if (GpCan(x)) { GpStart(x); break; } }
                return;
            }
            var g = _gpG; var pl = PlayerDriver.LocalPlayer;
            if (g == null || pl == null || !InLobbyNow || pl.stunned || pl.killed || pl.footGrabbed || Time.frameCount - Plugin_Active.HeldFrame <= 3) { GpLetGo(); return; }
            float t = Time.time - _gpAt; var an = g.animator;
            if (_gpOnHer) ZeroFall(pl); else KissHold();   // (you wait for her hand)
            switch (_gpStep)
            {
                case Gp.Turn:
                {
                    Vector3 to = Flat(_gpFrom - g.GetPosition()); if (to.sqrMagnitude < 1e-4f) to = g.transform.forward;
                    var want = Quaternion.LookRotation(to); float off = Quaternion.Angle(g.GetRotation(), want);
                    if (off > 8f && t < 3f) { g.SetRotation(Quaternion.RotateTowards(g.GetRotation(), want, 75f * Time.deltaTime)); PlaceFeet(g, _gpFeet); break; }
                    if (an.HasState(0, Animator.StringToHash("GrabPlayer"))) an.CrossFadeInFixedTime("GrabPlayer", 0.3f, 0);
                    GpGo(Gp.Grab); break;
                }
                case Gp.Grab:
                {
                    var st = an.GetCurrentAnimatorStateInfo(0); bool grab = st.IsName("GrabPlayer");
                    if (!_gpOnHer && (grab && st.normalizedTime > 0.6f || t > 4f)) GpTake(g, pl);
                    if (_gpOnHer && (grab && st.normalizedTime > 0.9f || t > 7f)) { an.CrossFadeInFixedTime("Idle", 0.8f, 0); IdleAnew(g); GpGo(Gp.Up); }
                    break;
                }
                case Gp.Up:
                    if (InputTaken || t < 0.8f) break;
                    if (HcJump() && (_lpOn || _blHeld)) LvNo();
                    else if (HcJump() && !IsGrowing(g) || GpMini && YouLeft() < GpMiniDown) _gpWantDown = true;
                    if (!IsGrowing(g) && !HhBusy && (_gpWantDown || !IsTiny(g) && !IsGrown(g) && !_blHeld)) { GpPutDown(); break; }   // (not in the middle of a growth stage)
                    { Vector2 was = _gpWalk; if (_gpArm >= 1f && _hpKissAt < 0f && _lpHugAt < 0f) GpWalk(HipUnit(g), pl); if (!HhBusy) PalmMood(g, (_gpWalk - was).magnitude); }
                    break;
                case Gp.Reach:
                    HoldFidgets(g);
                {
                    if (t < 1.4f || _gpArm < 1f) break;
                    if (!_ggOk) { GpLetGo(); break; }
                    Vector3 on = _gpSpot, her = Flat(g.GetPosition() - on);
                    pl.Warp(on, Quaternion.LookRotation(her.sqrMagnitude > 1e-4f ? her : -g.transform.forward));   // you look at her
                    GpTake(g, pl); _gpTake = 1f; GpGo(Gp.Up); TeleFx(true); break;
                }
                case Gp.Away:
                    HoldFidgets(g);
                    if (t < 2f) break;
                    GpLetGo(); StoneArrive(pl); TeleFx(true); break;
                case Gp.Down:
                    // (first her arm down with you on her palm, then off it; see PalmPose)
                    if (t > GpDownSeconds) { GpLetGo(); pl.Warp(_gpDownTo); ZeroFall(pl); an.CrossFadeInFixedTime("Idle", 0.6f, 0); }
                    break;
            }
        }

        private static float GpFeet(float u, PlayerDriver pl) => GpFoot * pl.playerScale.GetModifiedValue / u;

        /// <summary>The movement keys, on her palms (PokeRunner.PalmGround.cs).</summary>
        private void GpWalk(float u, PlayerDriver pl)
        {
            var k = KiriInputManager.Instance; var cam = Camera.main; if (k == null || cam == null) return;
            Vector3 f = PalmFwd(_gpG), r = Vector3.Cross(Vector3.up, f), look = Flat(cam.transform.forward); if (look.sqrMagnitude < 1e-4f) look = Flat(cam.transform.up); look.Normalize();
            Vector3 go = look * ((k.GetKey(KiriKey.Up) ? 1f : 0f) - (k.GetKey(KiriKey.Down) ? 1f : 0f)) + Vector3.Cross(Vector3.up, look) * ((k.GetKey(KiriKey.Right) ? 1f : 0f) - (k.GetKey(KiriKey.Left) ? 1f : 0f));
            if (go.sqrMagnitude <= 1e-4f) return;
            Vector2 step = new Vector2(Vector3.Dot(go.normalized, r), Vector3.Dot(go.normalized, f)) * ((GpMini ? 0.14f * u : Mathf.Clamp(0.14f * u, 1.2f, 6f)) * Time.deltaTime / u), was = _gpWalk; float foot = GpFeet(u, pl);
            foreach (var s in new[] { step, new Vector2(step.x, 0f), new Vector2(0f, step.y) })
            {   // (along the wall of a house she holds)
                GpStep(s, foot); Vector2 d = (_gpWalk - was) * u;
                if (!HhBlocks(_gpSpot, _gpSpot + r * d.x + f * d.y, foot * u)) return;
                _gpWalk = was;
            }
        }

        private const float GpDownSeconds = 2.6f, GpStepOff = 1.8f;

        private void GpTake(Giantess g, PlayerDriver pl)
        {
            var l = g.animator.GetBoneTransform(HumanBodyBones.LeftHand); var r = g.animator.GetBoneTransform(HumanBodyBones.RightHand);
            _gpLeft = r == null || l != null && (l.position - pl.transform.position).sqrMagnitude <= (r.position - pl.transform.position).sqrMagnitude;
            _gpOnHer = true; _gpTake = 0f; _gpDownFrom = pl.transform.position;
            try { pl.controller.m_CharacterController.enabled = false; } catch { }
            ZeroFall(pl); Found("palm"); Log.LogInfo($"[Palm] on her {(_gpLeft ? "left" : "right")} hand");
        }

        /// <summary>Jump, or she is about to be her own size again. False: she isn't holding you.</summary>
        private bool GpPutDown()
        {
            if (_gpStep != Gp.Up) return GpOn;
            if (_gpG.aiLogic?.currentBehaviour is LobbyWalk walk) { if (!_gpWantDown || !_gpHalted) { _gpWantDown = _gpHalted = true; walk.Halt(); } return true; }   // she stops first
            _gpHalted = false;
            var g = _gpG; float u = HipUnit(g); Vector3 at = g.GetPosition();
            if (!GpMini && BaseScale.TryGetValue(g, out float own) && (g.scale > TeleBig * own || OutOfTown(g))) { PalmMoodDown(true); TeleFx(false); GpGo(Gp.Away); Log.LogInfo("[Palm] so high up, or out of town: you go down by magic, to the stone"); return true; }
            // where she took you up; if she has grown over that, the lobby's own starting point. (Never just anywhere: the edge is near.)
            Vector3 to = _gpFrom; if (GpMini && _lpWalked) { to = LpSpot(g); _lpWalked = false; }
            if (!GpMini)
            {
            if (Flat(at - _gpStood).magnitude > 0.5f * u) to = GpSpot(g, at, u);   // she has walked since: before her, where there is room
            if (!IsGrown(g)) { if (Flat(to - at).magnitude < 0.5f * u) to = GpSpot(g, at, u); }   // her usual size: she took you up from close by, so just before her
            else if (Flat(to - at).magnitude < 0.4f * u) { var s = NodeTags.GetFirstTransform("PlayerSpawn"); if (s != null) to = s.position; }
            }
            _gpDownTo = to; PalmMoodDown();
            if (g.animator.HasState(0, Animator.StringToHash("PetCrouchIntro"))) g.animator.CrossFadeInFixedTime("PetCrouchIntro", 0.5f, 0);
            GpGo(Gp.Down); Log.LogInfo("[Palm] she puts you down"); return true;
        }

        private bool _gpHalted;
        /// <summary>Free ground near her front (never beyond the ground's edge); none: where she took you up.</summary>
        private Vector3 GpSpot(Giantess g, Vector3 at, float u)
        {
            int solid = ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer);
            foreach (float far in new[] { 0.6f, 0.8f, 1f })
                foreach (float a in new[] { 0f, 25f, -25f, 55f, -55f, 90f, -90f })
                {
                    Vector3 p = at + Quaternion.Euler(0f, a, 0f) * Flat(g.transform.forward).normalized * far * u;
                    if (!Physics.Raycast(p + Vector3.up * 100f, Vector3.down, out var ground, 400f, 1 << AttachToGroundBase.groundLayer, QueryTriggerInteraction.Ignore) || ground.normal.y < 0.75f) continue;
                    p = ground.point; if (Physics.CheckCapsule(p + Vector3.up * 0.7f, p + Vector3.up * 1.7f, 0.5f, solid, QueryTriggerInteraction.Ignore) || Physics.Raycast(p + Vector3.up, Vector3.up, 40f, solid, QueryTriggerInteraction.Ignore)) continue;
                    return p + Vector3.up * 0.05f;
                }
            return _gpFrom;
        }

        private void GpLetGo()
        {
            var g = _gpG; bool waits = _gpStep == Gp.Turn || _gpStep == Gp.Grab;
            if (_gpArm > 0.02f && g != null) _paFade = g;   // her arms go back to rest by themselves
            GpGo(Gp.Off); _gpG = null; _ptQ = null; _gpWantDown = _gpHalted = false; if (_lpHugAt >= 0f || _lpOn) { _lpHugAt = -1f; LpStand(); } PalmFaceOff(g); if (g != null) IdleAnew(g);
            var pl = PlayerDriver.LocalPlayer;
            if (_gpOnHer && pl != null) { try { pl.controller.m_CharacterController.enabled = true; } catch { } ZeroFall(pl); }
            _gpOnHer = false; TinyPassSoon();
            if (waits && g != null && g.animator != null) g.animator.CrossFadeInFixedTime("Idle", 0.5f, 0);
        }

        /// <summary>LateUpdate, on top of her animation: the open palm, and you on it.</summary>
        private void PalmPose()
        {
            if (!GpOn && !(_paFade is null))
            {   // you are gone: her arms go back to rest
                _gpArm = Mathf.MoveTowards(_gpArm, 0f, Time.deltaTime / 1.1f);
                if (_paFade == null || _paFade.animator == null || _gpArm <= 0f || !InLobbyNow) { _paFade = null; if (!HhOn) { _paOn = false; PalmFingersOff(); } return; }
                PalmArms(_paFade, Mathf.SmoothStep(0f, 1f, _gpArm)); return;
            }
            if (!GpOn || !_gpOnHer && _gpStep != Gp.Reach) return;
            var g = _gpG; var pl = PlayerDriver.LocalPlayer; var cam = Camera.main; if (g == null || g.animator == null || pl == null || cam == null) return;
            var an = g.animator; float dt = Time.deltaTime, t = Time.time - _gpAt, u = HipUnit(g);
            GpHands(g); _gpArm = Mathf.MoveTowards(_gpArm, _gpStep == Gp.Up || _gpStep == Gp.Reach || _gpStep == Gp.Away ? 1f : 0f, dt / 1.1f);
            float arm = Mathf.SmoothStep(0f, 1f, _gpArm);
            if (arm > 0f) PalmArms(g, arm); else if (_paOn && !HhOn) { _paOn = false; PalmFingersOff(); }
            var ha = an.GetBoneTransform(_gpLeft ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand); var mid = an.GetBoneTransform(_gpLeft ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            if (ha == null || mid == null) return;
            Vector3 feet = Vector3.Lerp(ha.position, mid.position, 0.75f) + Vector3.up * 0.018f * u;
            if (arm > 0f) feet = GpStand(feet, PalmFwd(g), arm, GpFeet(u, pl), u);
            _gpSpot = feet; if (!_gpOnHer) return;   // (you are still at the stone)
            _gpTake = Mathf.MoveTowards(_gpTake, 1f, dt / 0.7f);
            if (_gpTake < 1f) feet = Vector3.Lerp(_gpDownFrom, feet, Mathf.SmoothStep(0f, 1f, _gpTake));
            if (_gpStep == Gp.Down && t > GpStepOff) feet = Vector3.Lerp(feet, _gpDownTo, Mathf.SmoothStep(0f, 1f, (t - GpStepOff) / (GpDownSeconds - GpStepOff)));
            pl.transform.position = feet; PalmHead(g);
        }

        private static string GpUpText(Giantess g) => ": Up onto her " + (HipUnit(g) >= GpOneFrom ? "palm" : "palms");

        internal static string PalmPrompt()
        {
            var me = Instance; if (me == null || !InLobbyNow || BaseScale.Count == 0 && TinyG is null) return null;
            if (me._gpStep == Gp.Up && (me._lpOn || me._blHeld)) return "";
            if (me._gpStep == Gp.Up) return string.Format(Localization.GetString("GAMEPLAY_PRESS"), HcKey) + ": Down" + (StoneGrows(me._gpG) && me._walkOn.Value ? "\n" + string.Format(Localization.GetString("GAMEPLAY_PRESS"), me._walkKey.Value) + ": Go there / stomp that house" + (me.HhBig(me._gpG) ? "\n" + string.Format(Localization.GetString("GAMEPLAY_PRESS"), me._walkKey.Value) + " x2: Pick that house up" : "") : "");
            if (me.GpOn) return "";
            if (!(TinyG is null)) return me.GpCan(TinyG) ? string.Format(Localization.GetString("GAMEPLAY_PRESS"), KiriInputManager.Instance.GetKeyStringQuick(KiriKey.Interact)) + GpUpText(TinyG) : null;
            foreach (var g in BaseScale.Keys) if (me.GpCan(g)) return string.Format(Localization.GetString("GAMEPLAY_PRESS"), KiriInputManager.Instance.GetKeyStringQuick(KiriKey.Interact)) + GpUpText(g);
            return null;
        }

        [HarmonyPatch]
        internal static class PalmPatches
        {
            [HarmonyPostfix, HarmonyPatch(typeof(InteractionDriver), nameof(InteractionDriver.GetTargetItemPrompt))]
            private static void Prompt(ref string __result)
            {
                try
                {
                    var me = Instance; if (me != null && me.StoneUpCan()) { __result = (string.IsNullOrEmpty(__result) ? "" : __result + "\n") + string.Format(Localization.GetString("GAMEPLAY_PRESS"), me._walkKey.Value) + GpUpText(_sgG); return; }
                    string mine = PalmPrompt(); if (mine == null) return;
                    if (me.GpOn) { __result = mine; return; }   // (nothing else to do up there)
                    if (!string.IsNullOrEmpty(__result)) return;   // something else is on E
                    __result = mine; me._gpAsked = Time.frameCount;
                }
                catch { }
            }

            [HarmonyPrefix, HarmonyPatch(typeof(InteractionDriver), nameof(InteractionDriver.OnParentUpdate))]
            private static bool NoInteract() => Instance == null || !Instance.GpOn;   // (E is ours up there)

            [HarmonyPrefix, HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.TransitionUpdate))]
            private static bool Transition(GiantessAI __instance) => !GpHolds(__instance);
            [HarmonyPrefix, HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.StateUpdate))]
            private static bool State(GiantessAI __instance) => !GpHolds(__instance);
            [HarmonyPrefix, HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.SendBehaviourMessage))]
            private static bool Message(GiantessAI __instance) => !GpHolds(__instance);
        }
    }
}
