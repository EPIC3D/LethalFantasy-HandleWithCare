using System.Collections;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Lobby: the pickup the other way round. The game only knows the way into her hand (and from there into a mission); here the
    /// same key puts you down again: her pickup animation runs backwards, you step off where her hand is on the ground, and
    /// everything the pickup changed (your controls, your bag, the menu, the three of them) goes back to how it was.
    /// </summary>
    public partial class PokeRunner
    {
        private ConfigEntry<bool> _putDownOn; private ConfigEntry<KeyCode> _putDownKey;
        private void BindPutDown(ConfigFile cfg)
        {
            _putDownOn = cfg.Bind("Lobby", "PutDown", true, "In her hand (the mission menu): press PutDownKey and she puts you back on the ground.");
            _putDownKey = cfg.Bind("Lobby", "PutDownKey", KeyCode.E, "The key for it.");
        }

        private sealed class BeforeGrab
        {
            public float down, up, forward, back, speed, yLerp, hint; public Vector3 pos, you; public Quaternion rot; public bool cloth;
            public readonly List<(ArmatureCollider c, ArmatureCollider.CapsuleProperties mv, ArmatureCollider.CapsuleProperties st, ArmatureCollider.CapsuleProperties lt)> cols
                = new List<(ArmatureCollider, ArmatureCollider.CapsuleProperties, ArmatureCollider.CapsuleProperties, ArmatureCollider.CapsuleProperties)>();
        }
        private static readonly Dictionary<Giantess, BeforeGrab> _beforeGrab = new Dictionary<Giantess, BeforeGrab>();
        private static readonly Dictionary<Giantess, float> _grabAt = new Dictionary<Giantess, float>();   // where in her pickup animation she takes hold of you
        private static PlayerDriver _bagOffFor; private static int _bagOff;                                 // how often the pickup put your bag away
        internal static bool PuttingDown;

        private static bool HoldsYou(Giantess g) => g != null && g.aiLogic != null && (g.aiLogic.currentBehaviour is GiantessBehaviourGrabPlayer a && a.state == GiantessBehaviourGrabPlayer.BehaviourState.LevelSelect
            || g.aiLogic.currentBehaviour is GiantessBehaviourGrabPlayerBackground b && (b.state == GiantessBehaviourGrabPlayerBackground.BehaviourState.LevelSelect || b.state == GiantessBehaviourGrabPlayerBackground.BehaviourState.LevelSelectInterrupt));

        /// <summary>From the patch: a pickup starts, she isn't changed yet. (Back from a hug or the like it starts anew: the first one counts.)</summary>
        internal static void NoteBeforeGrab(Giantess g)
        {
            if (g == null || _beforeGrab.ContainsKey(g)) return;
            var dead = new List<Giantess>(); foreach (var k in _beforeGrab.Keys) if (k == null) dead.Add(k);
            foreach (var k in dead) _beforeGrab.Remove(k);
            var e = g.expressionManager; var ik = g.giantessIK;
            var s = new BeforeGrab { down = e.sleevesDownTarget, up = e.sleevesUpTarget, forward = e.sleevesForwardTarget, back = e.sleevesBackTarget, speed = g.animationBaseSpeed, yLerp = g.yOffsetLerp, hint = g.aiLogic.hintIKTarget, pos = g.GetPosition(), rot = g.GetRotation(), you = PlayerDriver.LocalPlayer != null ? PlayerDriver.LocalPlayer.transform.position : g.GetPosition() };
            var skirt = ik.skirt != null ? ik.skirt.skirtCloth : null; s.cloth = skirt != null && skirt.enabled;
            foreach (var arm in new[] { ik.leftFootIK.armature, ik.rightFootIK.armature, ik.leftHandIK.armature, ik.rightHandIK.armature })
            {
                var c = arm != null && arm.footType != null ? arm.footType.armatureCollider : null;
                if (c != null) s.cols.Add((c, c.movementCapsuleProps, c.stepCapsuleProps, c.stepLightCapsuleProps));
            }
            _beforeGrab[g] = s;
        }

        /// <summary>From the patch: her hand closes around you. False = not now (the animation is running backwards).</summary>
        internal static bool NoteGrab(Giantess g, string intro)
        {
            if (PuttingDown) return false;
            var pl = PlayerDriver.LocalPlayer;
            if (_bagOffFor != pl) { _bagOffFor = pl; _bagOff = 0; }
            _bagOff++;
            var an = g != null ? g.animator : null;
            if (an != null)
            {
                var c = an.GetCurrentAnimatorStateInfo(0); var n = an.GetNextAnimatorStateInfo(0);
                if (c.IsName(intro)) _grabAt[g] = c.normalizedTime; else if (n.IsName(intro)) _grabAt[g] = n.normalizedTime;
            }
            return true;
        }

        private float _pdOddSince = -1f;
        /// <summary>magic: she (or another one) isn't just holding you now, but busy with something from the menu (a hug, her lap...): no animation back, a fade instead.</summary>
        private bool PutDownReady(out Giantess g, out bool magic)
        {
            g = null; magic = false;
            if (!_putDownOn.Value || PuttingDown || !InLobbyNow || _dropping || _eating || _mouthOpen || _nestOn || _kiss != KissPhase.None || InputTaken) return false;
            var ls = LevelSelect.Instance; var tab = LevelSelectTabGiantess.Instance;
            if (ls == null || tab == null || !ls.hideCanvas.enabled || ls.inBehaviourAnimation) { _pdOddSince = -1f; return false; }
            bool all = true, ev = false;
            foreach (var x in AllGiantesses())
            {
                if (x == null) continue;
                if (x.dialogue != null && x.dialogue.character == tab.selectedCharacterType) g = x;
                if (!HoldsYou(x)) { all = false; ev |= x.aiLogic?.currentBehaviour != null && x.aiLogic.currentBehaviour.GetType().Name.StartsWith("GiantessBehaviourEvent", System.StringComparison.Ordinal); }
            }
            if (g == null) return false;
            if (all) { _pdOddSince = -1f; return true; }
            if (_beforeGrab.Count == 0) return false;   // no pickup brought you here
            if (_pdOddSince < 0f) _pdOddSince = Time.time;
            if (!ev && Time.time - _pdOddSince < 3f) return false;   // (one of them is just coming to it)
            var black = BlackScreenUIManager.Instance; if (black == null || black.canvas.enabled && black.canvasGroup.alpha > 0.01f) return false;   // the game is changing the scene itself
            magic = true; return true;
        }

        private void UpdatePutDownKey()
        {
            if (!Input.GetKeyDown(_putDownKey.Value) || !PutDownReady(out var g, out bool magic)) return;
            var sel = UnityEngine.EventSystems.EventSystem.current != null ? UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject : null;
            if (sel != null) foreach (var c in sel.GetComponents<Component>()) if (c != null && c.GetType().Name.Contains("InputField")) return;   // typing
            StartCoroutine(magic ? PutDownFade(g) : PutDown(g));
        }

        /// <summary>Out of the menu in the middle of a hug or the like: a fade, and all of you are where you were before she picked you up.</summary>
        private IEnumerator PutDownFade(Giantess g)
        {
            PuttingDown = true; bool freed = false; var black = BlackScreenUIManager.Instance; float was = black.fadeMultiplier;
            Log.LogInfo("[PutDown] with a fade: " + string.Join(", ", System.Array.ConvertAll(AllGiantesses(), x => x == null ? "-" : x.dialogue?.character + " " + x.aiLogic?.currentBehaviour?.GetType().Name)));
            try
            {
                LevelSelect.Instance.CloseLevelSelect(); DialoguePromptManager.Instance.block = true;
                black.fadeMultiplier = 0.6f; black.FadeIn();
                for (float t = 0f; t < 4f && !black.ready; t += Time.unscaledDeltaTime) yield return null;
                if (!InLobbyNow) yield break;
                PutDownAllBack(g); freed = true;
                yield return new WaitForSeconds(0.7f);   // (she comes to rest behind the black)
                if (InLobbyNow) foreach (var x in AllGiantesses()) if (x != null && IsAkipo(x) && x.animator.GetCurrentAnimatorStateInfo(0).IsName("Idle")) try { PutDownFeet(x); } catch (System.Exception e) { Log.LogWarning("[PutDown] feet: " + e.Message); }
                yield return null;
            }
            finally
            {
                if (!freed && InLobbyNow) PutDownAllBack(g);
                if (black != null) { black.shutdown = true; black.fadeMultiplier = was; }
                PuttingDown = false; Log.LogInfo("[PutDown] done");
            }
        }

        private void PutDownAllBack(Giantess g)
        {
            try { DialogueManager.Instance.InterruptCurrentDialogue(); } catch { }
            Vector3? you = null;
            if (g != null && _beforeGrab.TryGetValue(g, out var mine)) you = mine.you; else foreach (var v in _beforeGrab.Values) you = v.you;
            foreach (var x in AllGiantesses())
            {
                if (x == null) continue;
                try
                {
                    bool back = _beforeGrab.TryGetValue(x, out var b) && IsAkipo(x);   // (only her the events move)
                    PutDownFree(x);
                    if (back) { x.SetPosition(b.pos); x.SetRotation(b.rot); x.animator.Play("Idle", 0, 0f); PutDownFeet(x); x.animator.Update(0f); }
                }
                catch (System.Exception e) { Log.LogWarning($"[PutDown] {x.dialogue?.character}: " + e); }
            }
            try { PutDownRelease(you, g); } catch (System.Exception e) { Log.LogWarning("[PutDown] you: " + e); }
        }

        /// <summary>Her feet under her where she stands now, by her idle pose. (Not FoursReground: that plants them where they are,
        /// and right after an event her IK still holds them at the place of the event: her legs stretched across the village.)</summary>
        private static void PutDownFeet(Giantess g)
        {
            var ik = g.giantessIK;
            foreach (var f in new[] { ik.leftFootIK, ik.rightFootIK })
            {
                f.GroundWithAnimationId("Idle");
                f.nextGroundedPosition = f.lastGroundedPosition; f.nextGroundedRotation = f.lastGroundedRotation;
                f.SaveLastGroundedToAnimation();
            }
            Vector3 p = g.GetPosition();
            Log.LogInfo($"[PutDown] {g.dialogue?.character} stands at {p}, feet {Flat(ik.leftFootIK.lastGroundedPosition - p).magnitude:0.00} / {Flat(ik.rightFootIK.lastGroundedPosition - p).magnitude:0.00} m from there");
        }

        private IEnumerator PutDown(Giantess g)
        {
            PuttingDown = true;
            bool released = false;
            var all = new List<Giantess>(); foreach (var x in AllGiantesses()) if (x != null) all.Add(x);
            try
            {
                Log.LogInfo($"[PutDown] {g.dialogue?.character} puts you down");
                LevelSelect.Instance.CloseLevelSelect();
                DialoguePromptManager.Instance.block = true;
                var pl = PlayerDriver.LocalPlayer;
                var twin = g.aiLogic.currentBehaviour as GiantessBehaviourGrabPlayerBackground;
                var grab = twin != null ? twin.playerGrabAnimationTransform : ((GiantessBehaviourGrabPlayer)g.aiLogic.currentBehaviour).playerGrabAnimationTransform;
                string intro = twin != null ? twin.introAnimation : "GrabPlayer";
                if (pl.altCamParentTransform != grab) pl.SetAltCamStatic(grab, new PlayerDriver.CameraTransformParameters(0.6f, 0.6f));   // (another tab of the menu had its own view)
                foreach (var x in all)
                {
                    if (x.aiLogic.currentBehaviour is GiantessBehaviourGrabPlayerBackground b) b.interruptTime = Time.time + 9999f;
                    if (x != g) x.animator.CrossFadeInFixedTime(PutDownIdle(x), 0.8f, 0);
                }
                var an = g.animator; int hash = Animator.StringToHash(intro);
                if (an.HasState(0, hash))
                {
                    float t = 0.88f, from = _grabAt.TryGetValue(g, out var ga) ? Mathf.Clamp(ga, 0.1f, 0.85f) : 0.45f;
                    an.CrossFade(hash, 0.15f, 0, t);
                    yield return new WaitForSeconds(0.4f);
                    if (g == null || !InLobbyNow) yield break;
                    var st = an.GetCurrentAnimatorStateInfo(0); float len = st.IsName(intro) ? Mathf.Clamp(st.length, 2f, 6f) : 3.5f;
                    if (st.IsName(intro)) t = Mathf.Min(0.98f, st.normalizedTime);
                    Log.LogInfo($"[PutDown] '{intro}' backwards from {t:0.00}, you get off at {from:0.00}, {len:0.0} s long");
                    while (t > 0f)
                    {
                        if (g == null || !InLobbyNow) yield break;
                        t = Mathf.Max(0f, t - Time.deltaTime / len);
                        an.Play(hash, 0, t);
                        if (!released && t <= from) { yield return new WaitForEndOfFrame(); PutDownRelease(); released = true; }   // (her hand as posed this frame)
                        yield return null;
                    }
                }
                else yield return new WaitForSeconds(0.8f);
            }
            finally
            {
                if (InLobbyNow)
                {
                    if (!released) try { PutDownRelease(); } catch (System.Exception e) { Log.LogWarning("[PutDown] you: " + e); }
                    foreach (var x in all) if (x != null) try { PutDownFree(x); } catch (System.Exception e) { Log.LogWarning($"[PutDown] {x.dialogue?.character}: " + e); }
                }
                PuttingDown = false;
                Log.LogInfo("[PutDown] done");
            }
        }

        private static string PutDownIdle(Giantess g) => IsAkipo(g) ? "Idle" : g.gtsBehLobbyTwinsIdleScript.idleAnimation;

        /// <summary>You are yourself again: on the ground below her hand, looking where you looked.</summary>
        private void PutDownRelease(Vector3? at = null, Giantess lookAt = null)
        {
            var pl = PlayerDriver.LocalPlayer; if (pl == null) return;
            Vector3 look = pl.cameraTransform.forward, ground = at ?? AttachToGroundBase.GetGroundPosition(pl.transform.position);
            if (at != null && lookAt != null) { Vector3 d = Flat(lookAt.GetPosition() - at.Value); if (d.sqrMagnitude > 0.01f) look = d.normalized + Vector3.up * 0.3f; }
            Vector3 flat = look; flat.y = 0f; if (at != null) pl.ReleaseXRotation();
            pl.transform.rotation = flat.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(flat) : Quaternion.Euler(0f, pl.transform.eulerAngles.y, 0f);
            Traverse.Create(pl).Field("realRotation").SetValue(new Vector3(-Mathf.Asin(Mathf.Clamp(look.normalized.y, -0.98f, 0.98f)) * Mathf.Rad2Deg, 0f, 0f));
            pl.DisableAltCamFree(0.1f);
            pl.Warp(ground); ZeroFall(pl);

            bool called = false;
            foreach (var x in AllGiantesses())
                foreach (var c in x.GetComponentsInChildren<CallGiantess>(true)) { called |= c.wasCalled; c.wasCalled = false; }
            if (called)
            {
                pl.controller.m_OverrideInput = Mathf.Max(0, pl.controller.m_OverrideInput - 1);
                pl.immuneToStun = Mathf.Max(0, pl.immuneToStun - 1);
                pl.controller.m_SpeedMultiplier._baseValue *= 2f; pl.controller.m_SpeedMultiplier.SetDirty();
            }
            if (_bagOffFor == pl) while (_bagOff > 0) { _bagOff--; pl.inventoryDriver.RenableActiveItemUsage(disablePassive: true, hideHeldItem: true); }
            _bagOff = 0;
            GameUI.Instance.SetCanvasGroupAlpha(1f);
            try { OccaSoftware.Altos.Runtime.AltosSkyDirector.Instance.Sun.FaceGiantessFace(null, Quaternion.identity); } catch { }   // the sun shone on her face
            Log.LogInfo($"[PutDown] you stand at {ground}, called={called}, input locks left {pl.controller.m_OverrideInput}, bag locks left {pl.inventoryDriver.disableActiveInventoryUsage}");
        }

        /// <summary>Her everyday lobby self: idle behaviour, collider strength, sleeves.</summary>
        private void PutDownFree(Giantess g)
        {
            var ai = g.aiLogic; bool akipo = IsAkipo(g);
            GiantessBehaviour idle = akipo ? (GiantessBehaviour)g.gtsBehIdleScript : g.gtsBehLobbyTwinsIdleScript;
            if (idle == null) { Log.LogWarning($"[PutDown] {g.dialogue?.character} has no lobby behaviour"); return; }
            ai.currentBehaviour?.BehaviourEnd(ai);
            g.expressionManager.eyeOverride.ClearBehaviour(); g.expressionManager.mouthOverride.ClearBehaviour();
            ai.previousBehaviour = ai.currentBehaviour; ai.nextBehaviourQueue = default; ai.nextMovementPath = null;
            if (akipo) g.animator.CrossFadeInFixedTime("Idle", 0.5f, 0);
            ai.currentBehaviour = idle; idle.BehaviourStart(ai);
            if (_beforeGrab.TryGetValue(g, out var s))
            {
                _beforeGrab.Remove(g);
                var skirt = g.giantessIK.skirt != null ? g.giantessIK.skirt.skirtCloth : null; if (s.cloth && skirt != null && !skirt.enabled) skirt.enabled = true;   // (the events switch it off for good)
                var e = g.expressionManager;
                e.sleevesDownTarget = s.down; e.sleevesUpTarget = s.up; e.sleevesForwardTarget = s.forward; e.sleevesBackTarget = s.back;
                g.animationBaseSpeed = s.speed; g.ClearAnimationModifierSpeed();
                if (!akipo) ai.hintIKTarget = s.hint;
                foreach (var (c, mv, st, lt) in s.cols) if (c != null) { c.movementCapsuleProps = mv; c.stepCapsuleProps = st; c.stepLightCapsuleProps = lt; }
            }
            if (akipo) { FoursLimbs(g, false); FoursReground(g); }
            Plugin_Active.PoseFrame.Remove(g); Plugin_Active.Poses[g] = Pose.Free;
        }
    }
}
