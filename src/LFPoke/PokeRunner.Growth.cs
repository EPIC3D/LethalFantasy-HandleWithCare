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
        // ---------------------------------------------------------------- growth (Akipo, headpats)

        private bool _growWhyLogged;

        // Her normal lobby size, and whether she is bigger than that right now.
        internal static readonly Dictionary<Giantess, float> BaseScale = new Dictionary<Giantess, float>();
        internal static bool IsGrown(Giantess g) => g != null && BaseScale.TryGetValue(g, out float b) && g.scale > b * 1.02f;

        private bool _wasClimbing, _shrinking;
        private float _releasedAt = -1f;

        /// <summary>After you let go of her (jump off / "R") while she is grown, she shrinks back after a moment.</summary>
        private void WatchRelease()
        {
            var player = PlayerDriver.LocalPlayer;
            if (player == null) return;
            // Grown (however the growth started): full-strength body, so she breaks what she touches.
            if (_destroyWhenGrown && FootClimberPerk())
                foreach (var gg in BaseScale.Keys)
                    if (gg != null && !_hardened.Contains(gg) && IsGrown(gg)) { _hardened.Add(gg); HardenColliders(gg); }
            bool climbing = player.footGrabbed || GpOn;   // (on her palm: the same)
            if (_wasClimbing && !climbing) _releasedAt = Time.time;
            _wasClimbing = climbing;
            if (!climbing && _releasedAt >= 0f && BaseScale.Keys.Any(IsGrowing)) _releasedAt = Time.time;   // wait until the growth is over
            if (climbing || _shrinking || _releasedAt < 0f || Time.time - _releasedAt < _shrinkDelay.Value) return;
            _releasedAt = -1f;
            foreach (var kv in BaseScale.ToList())
                if (kv.Key != null && IsGrown(kv.Key) && !StoneGrows(kv.Key)) { StartCoroutine(ShrinkBack(kv.Key, kv.Value)); break; }
        }

        /// <summary>While she shrinks: no growth. (Every change of size works the game's growth bar out anew, in the lobby to nothing: a bar of 0 counts as full, and the game's growth would start over the jump.)</summary>
        private static void NoSpurt(Giantess g) { if (g.growth != null) { g.growth.reachedScaleCap = true; g.growth.growthCharge = -1f; } }

        /// <summary>The end-game "shrink" pieces: jump-turn-shrink animation, shrinking particles and sound; feet kept on the ground.</summary>
        private IEnumerator ShrinkBack(Giantess g, float baseScale)
        {
            _shrinking = true;
            float start = g.scale; NoSpurt(g);
            Log.LogInfo($"[Grow] {g.dialogue?.character} shrinks back {Meters(g):F0} m -> {baseScale * 30f:F0} m");
            try { g.sfxManager?.shrinkingParticleSystem?.Play(); } catch { }
            try { g.sfxManager?.growthStartAudioSource?.PlayAudioOneshot(); } catch { }
            float dur = 2f;
            // The animator state she is in now (her lobby idle). The shrink clip has no way back out on its
            // own in the lobby controller, so we return to this state afterwards.
            Animator anim = null; int backHash = 0; bool played = false;
            try
            {
                anim = g.giantessIK != null ? g.giantessIK.animator : g.animator;
                if (anim != null)
                {
                    backHash = anim.GetCurrentAnimatorStateInfo(0).fullPathHash;
                    int hash = Animator.StringToHash("Jump Turn Shrink");
                    if (anim.HasState(0, hash)) { anim.CrossFadeInFixedTime(hash, 0.2f, 0); played = true; }
                }
            }
            catch { }
            Vector3 startPos = g.transform.position; Quaternion startRot = g.transform.rotation;
            var feet = SnapFeet(g);
            bool hasPose = BasePose.TryGetValue(g, out var pose);
            float t = 0f;
            while (t < dur && g != null)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, t / dur);
                g.scale = Mathf.Lerp(start, baseScale, k);
                if (hasPose)
                {
                    try { g.SetPosition(Vector3.Lerp(startPos, pose.pos, k)); } catch { }
                    g.transform.rotation = Quaternion.Slerp(startRot, pose.rot, k);
                }
                try { g.UpdateScale(); PlaceFeet(g, feet); } catch { }
                NoSpurt(g); yield return null;
            }
            if (g != null)
            {
                g.scale = baseScale;
                if (hasPose) { try { g.SetPosition(pose.pos); } catch { } g.transform.rotation = pose.rot; }
                try { g.UpdateScale(); PlaceFeet(g, feet); } catch { }
                try { g.sfxManager?.shrinkingParticleSystem?.Stop(); } catch { }
                try { g.sfxManager?.PlayGrowthImpactSmall(); } catch { }
                try { g.UpdateFootstepAudio(); } catch { }   // her footsteps sound her size again (the game does this after growing)
                if (g.growth != null) { g.growth.growthCharge = 0f; g.growth.wantsToGrowTrigger = false; }
                try { if (played && anim != null && backHash != 0) anim.CrossFadeInFixedTime(backHash, 0.3f, 0); } catch { }
                RestoreLobbyState(g);
            }
            // The idle pivot only re-places the left foot; once it has started, re-place the right one too.
            float until = Time.time + 1.5f;
            while (g != null && Time.time < until)
            {
                var beh = g.aiLogic?.currentBehaviour as GiantessBehaviourStandIdle;
                var ik = g.giantessIK;
                if (beh == null || ik == null) break;
                if (ik.leftFootIK != null && ik.leftFootIK.nextStepState == FollowingStepState.FinishMatchIdle)
                {
                    if (ik.rightFootIK != null) ik.rightFootIK.nextStepState = FollowingStepState.FinishMatchIdle;
                    break;
                }
                yield return null;
            }
            _shrinking = false;
        }

        internal static readonly Dictionary<Giantess, GiantessBehaviour> LobbyBehaviour = new Dictionary<Giantess, GiantessBehaviour>();
        internal static readonly Dictionary<Giantess, float> LobbyMaxScale = new Dictionary<Giantess, float>();
        internal static readonly Dictionary<Giantess, (Vector3 pos, Quaternion rot)> BasePose = new Dictionary<Giantess, (Vector3, Quaternion)>();

        /// <summary>
        /// After the shrink: put her back exactly as the lobby had her – her lobby behaviour (the one that
        /// handles pickup), no grow behaviour, the lobby's size limit and scale cap.
        /// </summary>
        private static void RestoreLobbyState(Giantess g)
        {
            try
            {
                var ai = g.aiLogic;
                if (ai != null)
                {
                    ai.nextBehaviourQueue = default;
                    ai.nextMovementPath = null;
                    if (LobbyBehaviour.TryGetValue(g, out var lobby) && lobby != null && ai.currentBehaviour != lobby)
                    {
                        try { ai.currentBehaviour?.BehaviourEnd(ai); } catch { }
                        ai.previousBehaviour = ai.currentBehaviour;
                        ai.currentBehaviour = lobby;
                        lobby.BehaviourStart(ai);
                    }
                    var grow = g.gtsBehGrowScript;
                    if (grow != null && ai.behaviours != null && ai.currentBehaviour != grow)
                    {
                        ai.behaviours = ai.behaviours.Where(b => b != grow).ToArray();
                        ai.typeToBehaviour?.Remove(typeof(GiantessBehaviourGrow));
                        g.gtsBehGrowScript = null;
                        UnityEngine.Object.Destroy(grow);
                    }
                }
                // The feet keep their old (big) footing until she moves: let her idle fidget/pivot right away,
                // which re-places the feet like after any normal step.
                if (ai?.currentBehaviour is GiantessBehaviourStandIdle idle) idle.interruptTime = Time.time + 0.4f;
                var setup = SetupManager.Instance;
                if (setup != null && LobbyMaxScale.TryGetValue(g, out float max)) setup.gts_MaxScale = max;
                if (g.growth != null) g.growth.reachedScaleCap = true;
                if (!(Instance != null && Instance._amuletGrow.ContainsKey(g))) { SoftenColliders(g); _hardened.Remove(g); }   // (still amulet-grown: that one softens her at its end)
                LobbyBehaviour.Remove(g); LobbyMaxScale.Remove(g); BaseScale.Remove(g); BasePose.Remove(g);
                Log.LogInfo($"[Grow] {g.dialogue?.character} back to normal (behaviour {ai?.currentBehaviour?.GetType().Name ?? "none"})");
            }
            catch (Exception e) { Log.LogWarning("[Grow] restore failed: " + e.Message); }
        }

        // ---- Crouch (test): foot pokes make her crouch down in place, then stand up again.
        internal static readonly HashSet<Giantess> Crawling = new HashSet<Giantess>();
        internal static readonly Dictionary<Giantess, Vector3> CrawlSpot = new Dictionary<Giantess, Vector3>();
        private int _footPokes;
        private float _lastFootPoke;

        /// <summary>Akipo standing idle in the lobby, free for an animation of ours (crouch, stomp).</summary>
        private bool CanCrawl(Giantess g) => _crawlEnabled.Value && CanAnimate(g);

        private bool CanAnimate(Giantess g)
        {
            if (g == null || g.dialogue == null || g.dialogue.character != CharacterType.Akipo || !(_baG is null) && _baG == g) return false;
            if (SetupManager.Instance == null || !SetupManager.Instance.isLobby) return false;
            if (Crawling.Contains(g) || _shrinking || IsGrown(g) || IsGrowing(g)) return false;
            return g.aiLogic != null && g.aiLogic.currentBehaviour is GiantessBehaviourStandIdle;
        }

        private void CountFootPoke(Giantess g)
        {
            if (!CanCrawl(g)) return;
            // Crouching is her playful reaction: only while she is still giggling (then the stomp, then the pickup).
            if (_moods.TryGetValue(g, out var mood) && LevelOf(mood.annoyance) >= 2) { _footPokes = 0; return; }
            if (Time.time - _lastFootPoke > 10f) _footPokes = 0;
            _lastFootPoke = Time.time;
            if (++_footPokes < Mathf.Max(1, _pokesPerCrawl.Value)) return;
            _footPokes = 0;
            StartCoroutine(CrawlDown(g));
        }

        // ---- Tease stomp: tickle her soles too much (free roam, lobby) and she stomps her foot.
        private float _lastStomp = -99f;

        private void MaybeStomp(Giantess g, int lvl)
        {
            if (!_stompEnabled.Value || lvl < _stompAtLevel.Value || Time.time - _lastStomp < 8f) return;
            if (!CanAnimate(g)) return;   // standing idle in the lobby = nobody holds you
            _lastStomp = Time.time;
            StartCoroutine(TeaseStomp(g));
        }

        private IEnumerator TeaseStomp(Giantess g)
        {
            var ik = g.giantessIK; var anim = g.animator;
            if (ik == null || anim == null) yield break;
            int stomp = Animator.StringToHash("TeaseStomp"), idle = Animator.StringToHash("Idle");
            if (!anim.HasState(0, stomp)) { Log.LogInfo("[Stomp] no TeaseStomp animation on " + g.dialogue?.character); yield break; }
            var beh = g.aiLogic.currentBehaviour as GiantessBehaviourStandIdle;
            if (beh != null) beh.interruptTime = Time.time + 9999f;
            Log.LogInfo($"[Stomp] {g.dialogue?.character} stomps her foot");
            var feet = SnapFeet(g);
            Crawling.Add(g); CrawlSpot[g] = g.transform.position;
            if (ik.rightFootIK != null) ik.rightFootIK.nextStepState = FollowingStepState.MatchIdle;
            anim.CrossFadeInFixedTime(stomp, 0.15f, 0);
            yield return new WaitForSeconds(0.3f);
            float timeout = Time.time + 6f;
            while (g != null && Time.time < timeout)
            {
                var st = anim.GetCurrentAnimatorStateInfo(0);
                if (st.shortNameHash == idle && !anim.IsInTransition(0)) break;
                if (st.shortNameHash == stomp && st.normalizedTime > 0.92f) { anim.CrossFadeInFixedTime(idle, 0.3f, 0); yield return new WaitForSeconds(0.35f); break; }
                yield return null;
            }
            if (g != null)
            {
                if (CrawlSpot.TryGetValue(g, out var spot)) { try { g.SetPosition(spot); } catch { } }
                PlaceFeet(g, feet);
                foreach (var l in new GiantessLimbIK[] { ik.leftFootIK, ik.rightFootIK })
                    if (l != null) l.nextStepState = FollowingStepState.CompleteIdle;
                if (beh != null) beh.interruptTime = Time.time + UnityEngine.Random.Range(10f, 30f);
                Log.LogInfo($"[Stomp] {g.dialogue?.character} done");
            }
            Crawling.Remove(g); CrawlSpot.Remove(g);
        }

        private IEnumerator CrawlDown(Giantess g)
        {
            var ik = g.giantessIK; var anim = g.animator;
            if (ik == null || anim == null) yield break;
            int down = Animator.StringToHash("Crouch Down"), crouching = Animator.StringToHash("Crouching"),
                up = Animator.StringToHash("Crouch Up"), idle = Animator.StringToHash("Idle");
            int target = anim.HasState(0, down) ? down : anim.HasState(0, crouching) ? crouching : 0;
            if (target == 0 || !anim.HasState(0, up)) { Log.LogInfo($"[Crouch] no crouch animation on {g.dialogue?.character}"); yield break; }
            if (ShoesOffForPose(g)) { yield return null; if (!CanAnimate(g)) yield break; }   // her new foot rig settles for a frame
            var beh = g.aiLogic.currentBehaviour as GiantessBehaviourStandIdle;
            if (beh != null) beh.interruptTime = Time.time + 9999f;   // no idle fidget while she is down
            Log.LogInfo($"[Crouch] {g.dialogue?.character} crouches down"); StartCoroutine(DownThud(g, 0.25f));
            var feet = SnapFeet(g);
            Crawling.Add(g); CrawlSpot[g] = g.transform.position;
            try
            {
                var ex = g.expressionManager;
                ex?.eyeOverride.SetBehaviour(ExpressionEnum.Smug);
                ex?.mouthOverride.SetBehaviour(ExpressionEnum.MouthSmile);
            }
            catch { }
            anim.CrossFadeInFixedTime(target, 0.6f, 0);
            float until = Time.time + 1.5f + Mathf.Max(0.5f, _crawlSeconds.Value);
            while (g != null && Time.time < until) yield return null;
            if (g == null) yield break;
            Log.LogInfo($"[Crouch] {g.dialogue?.character} stands up");
            anim.CrossFadeInFixedTime(up, 0.3f, 0);
            try { g.expressionManager?.eyeOverride.ClearBehaviour(); g.expressionManager?.mouthOverride.ClearBehaviour(); } catch { }
            yield return new WaitForSeconds(0.5f);
            float timeout = Time.time + 6f;
            bool toIdle = false;
            while (g != null && Time.time < timeout)
            {
                var st = anim.GetCurrentAnimatorStateInfo(0);
                if (st.shortNameHash == idle && !anim.IsInTransition(0)) break;
                if (!toIdle && st.shortNameHash == up && st.normalizedTime > 0.9f) { anim.CrossFadeInFixedTime(idle, 0.4f, 0); toIdle = true; }
                yield return null;
            }
            if (g != null)
            {
                if (CrawlSpot.TryGetValue(g, out var spot)) { try { g.SetPosition(spot); } catch { } }
                PlaceFeet(g, feet);
                if (beh != null) beh.interruptTime = Time.time + UnityEngine.Random.Range(10f, 30f);
                Log.LogInfo($"[Crouch] {g.dialogue?.character} is standing again");
            }
            Crawling.Remove(g); CrawlSpot.Remove(g);
        }

        // ---- Destruction while grown: the lobby softens her body colliders (force 4, things break from 5).
        private static readonly Dictionary<ArmatureCollider, (ArmatureCollider.CapsuleProperties mv, ArmatureCollider.CapsuleProperties st, ArmatureCollider.CapsuleProperties lt)> _softProps
            = new Dictionary<ArmatureCollider, (ArmatureCollider.CapsuleProperties, ArmatureCollider.CapsuleProperties, ArmatureCollider.CapsuleProperties)>();

        /// <summary>Grown: give her body colliders the game's normal (level) strength, so she breaks what she touches.</summary>
        internal static void HardenColliders(Giantess g)
        {
            if (!_destroyWhenGrown) return;
            int n = 0;
            foreach (var c in g.GetComponentsInChildren<ArmatureCollider>(true))
            {
                if (!_softProps.ContainsKey(c)) _softProps[c] = (c.movementCapsuleProps, c.stepCapsuleProps, c.stepLightCapsuleProps);
                c.movementCapsuleProps = new ArmatureCollider.CapsuleProperties(1f, 1f, 5f, 5f);
                c.stepCapsuleProps = new ArmatureCollider.CapsuleProperties(4f, 20f, 5f, 1f);
                c.stepLightCapsuleProps = new ArmatureCollider.CapsuleProperties(2f, 10f, 5f, 1f);
                n++;
            }
            Log.LogInfo($"[Destruct] {g.dialogue?.character} is grown: {n} body colliders at full strength");
        }

        /// <summary>Back to her lobby size: the lobby's soft colliders again.</summary>
        internal static void SoftenColliders(Giantess g)
        {
            foreach (var c in g.GetComponentsInChildren<ArmatureCollider>(true))
                if (_softProps.TryGetValue(c, out var o)) { c.movementCapsuleProps = o.mv; c.stepCapsuleProps = o.st; c.stepLightCapsuleProps = o.lt; _softProps.Remove(c); }
        }

        internal static bool _destroyWhenGrown = true;
        private static readonly HashSet<Giantess> _hardened = new HashSet<Giantess>();

        /// <summary>Debug (F10): the lobby's destructibles near each character, and her body colliders.</summary>
        private void LogDestructibles()
        {
            try
            {
                var mgr = KiriHLODManager.Instance;
                var tree = mgr != null ? mgr.destructibleTree : null;
                var all = tree != null ? tree.destructibles : null;
                var pl = PlayerDriver.LocalPlayer;
                if (pl != null)
                {
                    float r = 1.5f * Mathf.Max(0.2f, pl.playerScale.GetModifiedValue);
                    foreach (var c in Physics.OverlapSphere(pl.transform.position, r, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (c == null) continue;
                        var gg = c.GetComponentInParent<Giantess>();
                        string path = c.name; for (var x = c.transform.parent; x != null && path.Length < 160; x = x.parent) path = x.name + "/" + path;
                        Log.LogInfo($"[Near] {(gg != null ? gg.dialogue?.character.ToString() : "-")} layer {LayerMask.LayerToName(c.gameObject.layer)} {c.GetType().Name} {path}");
                    }
                }
                // The game's hand icons as PNG (to place the pointer's pivot on the fingertip).
                try
                {
                    string dir = System.IO.Path.Combine(Plugin.Dir, "dump");
                    System.IO.Directory.CreateDirectory(dir);
                    var pt = IconTexture(GameUI.Instance?.pointingGameObject, 128);
                    var gt = IconTexture(GameUI.Instance?.grabGameObject, 128);
                    if (pt != null) System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, "icon_pointing.png"), ImageConversion.EncodeToPNG(pt));
                    if (gt != null) System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, "icon_grab.png"), ImageConversion.EncodeToPNG(gt));
                    var prt = GameUI.Instance?.pointingGameObject?.transform as RectTransform;
                    Log.LogInfo($"[Icons] saved to {dir}; pointing pivot {prt?.pivot} size {prt?.rect.size}");
                }
                catch (Exception e) { Log.LogWarning("[Icons] " + e.Message); }
                // Heart effects anywhere in memory (particles, materials, textures), for reuse.
                foreach (var ps in Resources.FindObjectsOfTypeAll<ParticleSystem>())
                    if (ps != null && ps.name.ToLowerInvariant().Contains("heart"))
                    {
                        string path = ps.name; for (var x = ps.transform.parent; x != null && path.Length < 160; x = x.parent) path = x.name + "/" + path;
                        Log.LogInfo($"[Hearts] particle '{path}' scene={(ps.gameObject.scene.IsValid() ? ps.gameObject.scene.name : "(asset)")}");
                    }
                foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                    if (m != null && m.name.ToLowerInvariant().Contains("heart")) Log.LogInfo($"[Hearts] material '{m.name}' shader {m.shader?.name}");
                foreach (var t in Resources.FindObjectsOfTypeAll<Texture2D>())
                    if (t != null && t.name.ToLowerInvariant().Contains("heart")) Log.LogInfo($"[Hearts] texture '{t.name}' {t.width}x{t.height}");
                Log.LogInfo($"[Destruct] manager={(mgr != null)} tree={(tree != null)} destructibles={(all == null ? -1 : all.Length)}");
                var scene = FindObjectsOfType<DestructibleParent>();
                Log.LogInfo($"[Destruct] DestructibleParent objects in scene: {scene.Length} (active {scene.Count(d => d.active)}, undestructible {scene.Count(d => d.undestructible)}, colliderOnly {scene.Count(d => d.onlyApplyOnColliders)}, inTree {(all == null ? 0 : scene.Count(d => System.Array.IndexOf(all, d) >= 0))})");
                foreach (var g in AllGiantesses())
                {
                    var name = g.dialogue != null ? g.dialogue.character.ToString() : g.name;
                    Vector3 pos = g.transform.position;
                    foreach (var d in scene.OrderBy(d => Vector3.Distance(d.transform.position, pos)).Take(4))
                    {
                        Vector3 dp = d.transform.position - pos; float h = new Vector2(dp.x, dp.z).magnitude;
                        Log.LogInfo($"[Destruct]   {name}: '{d.name}' {h:F1} away (her size {g.scale:F2}) active={d.active} undestructible={d.undestructible} colliderOnly={d.onlyApplyOnColliders}");
                    }
                    var cols = g.GetComponentsInChildren<ArmatureCollider>(true);
                    int on = cols.Count(c => c.enabled && c.gameObject.activeInHierarchy), owned = cols.Count(c => c.IsGiantessOwned);
                    var c0 = cols.FirstOrDefault();
                    Log.LogInfo($"[Destruct]   {name}: body colliders {cols.Length} (enabled {on}, set up {owned})" + (c0 != null ? $", movement force {c0.movementCapsuleProps.closeForce}/{c0.movementCapsuleProps.farForce}, step force {c0.stepCapsuleProps.closeForce}/{c0.stepCapsuleProps.farForce}" : ""));
                }
            }
            catch (Exception e) { Log.LogWarning("[Destruct] " + e); }
        }

        /// <summary>Is her growth running, queued, or about to be queued?</summary>
        private bool IsGrowing(Giantess g)
        {
            if (g == null) return false;
            if (_growPending.Contains(g)) return true;
            var ai = g.aiLogic;
            if (ai == null) return false;
            return ai.currentBehaviour is GiantessBehaviourGrow
                || ai.nextBehaviourQueue.behaviour == typeof(GiantessBehaviourGrow)
                || (g.growth != null && g.growth.wantsToGrowTrigger);
        }

        /// <summary>Her feet's footing, in her own space (position/rotation relative to her, in units of her size).</summary>
        private struct FeetSnapshot { public Vector3 lp, ln, rp, rn; public Quaternion lpr, lnr, rpr, rnr; public bool ok; }

        private static FeetSnapshot SnapFeet(Giantess g)
        {
            var s = new FeetSnapshot();
            var ik = g.giantessIK; if (ik == null || ik.leftFootIK == null || ik.rightFootIK == null) return s;
            Vector3 pos = g.transform.position; Quaternion inv = Quaternion.Inverse(g.transform.rotation); float sc = Mathf.Max(g.scale, 0.0001f);
            Vector3 L(Vector3 w) => inv * (w - pos) / sc;
            s.lp = L(ik.leftFootIK.lastGroundedPosition); s.ln = L(ik.leftFootIK.nextGroundedPosition);
            s.rp = L(ik.rightFootIK.lastGroundedPosition); s.rn = L(ik.rightFootIK.nextGroundedPosition);
            s.lpr = inv * ik.leftFootIK.lastGroundedRotation; s.lnr = inv * ik.leftFootIK.nextGroundedRotation;
            s.rpr = inv * ik.rightFootIK.lastGroundedRotation; s.rnr = inv * ik.rightFootIK.nextGroundedRotation;
            s.ok = true;
            return s;
        }

        /// <summary>Put the feet's footing where it belongs for her current position, rotation and size.</summary>
        private static void PlaceFeet(Giantess g, FeetSnapshot s)
        {
            if (!s.ok) { KeepFeetGrounded(g); return; }
            var ik = g.giantessIK; if (ik == null) return;
            Vector3 pos = g.transform.position; Quaternion rot = g.transform.rotation; float sc = g.scale;
            Vector3 W(Vector3 l) => pos + rot * (l * sc);
            ik.leftFootIK.lastGroundedPosition = W(s.lp); ik.leftFootIK.nextGroundedPosition = W(s.ln);
            ik.rightFootIK.lastGroundedPosition = W(s.rp); ik.rightFootIK.nextGroundedPosition = W(s.rn);
            ik.leftFootIK.lastGroundedRotation = rot * s.lpr; ik.leftFootIK.nextGroundedRotation = rot * s.lnr;
            ik.rightFootIK.lastGroundedRotation = rot * s.rpr; ik.rightFootIK.nextGroundedRotation = rot * s.rnr;
            foreach (var f in new[] { ik.leftFootIK, ik.rightFootIK })
            {
                f.lastGiantessPosition = g.GetPosition();
                f.lastGiantessRotation = g.GetRotation();
            }
        }

        /// <summary>Like the game's growth does: move the feet's grounded positions to where they should be now.</summary>
        private static void KeepFeetGrounded(Giantess g)
        {
            var ik = g.giantessIK; if (ik == null) return;
            foreach (var f in new[] { ik.leftFootIK, ik.rightFootIK })
                if (f != null) f.lastGroundedPosition = f.nextGroundedPosition;
        }

        /// <summary>
        /// The lobby characters lack the game's growth behaviour. Add it next to her other behaviours and
        /// register it with her AI, so the game's own growth (animation, grounded feet, lines, sounds) can run.
        /// </summary>
        private static void EnsureGrowBehaviour(Giantess g)
        {
            if (g.gtsBehGrowScript != null) return;
            try
            {
                var ai = g.aiLogic;
                if (ai == null || ai.behaviours == null || ai.behaviours.Length == 0) return;
                var host = ai.behaviours[0].gameObject;
                var grow = host.AddComponent<GiantessBehaviourGrow>();   // its Awake sets g.gtsBehGrowScript
                if (g.gtsBehGrowScript == null) g.gtsBehGrowScript = grow;
                ai.typeToBehaviour[typeof(GiantessBehaviourGrow)] = grow;
                var list = new List<GiantessBehaviour>(ai.behaviours) { grow };
                ai.behaviours = list.ToArray();
                Log.LogInfo($"[Grow] added the game's growth behaviour to {g.dialogue?.character}");
            }
            catch (Exception e) { Log.LogWarning("[Grow] could not add the growth behaviour: " + e.Message); }
        }

        /// <summary>
        /// The lobby pins her size (min scale == max scale, so "scale cap reached"). Raise the game's max
        /// scale to MaxMeters and clear the cap, so its own growth can actually grow her. A lobby reload resets it.
        /// </summary>
        private void UnlockLobbyGrowth(Giantess g)
        {
            try
            {
                var setup = SetupManager.Instance;
                if (setup == null || !setup.isLobby || g.growth == null) return;
                float perScale = 30f;
                try { if (LootZoneManager.Instance != null) perScale = LootZoneManager.Instance.meterPerScale; } catch { }
                float maxScale = MaxGrowScale(perScale);
                if (!LobbyMaxScale.ContainsKey(g)) LobbyMaxScale[g] = setup.gts_MaxScale;
                if (setup.gts_MaxScale < maxScale)
                {
                    setup.gts_MaxScale = maxScale;
                    Log.LogInfo($"[Grow] lobby max size raised to {maxScale * perScale:F0} m (scale {maxScale:F2}, now {g.scale:F2})");
                }
                if (g.growth.reachedScaleCap && g.scale < maxScale - 0.001f) g.growth.reachedScaleCap = false;
                if (!BaseScale.ContainsKey(g))
                {
                    BaseScale[g] = g.scale;
                    BasePose[g] = (g.transform.position, g.transform.rotation);
                }
                var curBeh = g.aiLogic?.currentBehaviour;
                if (!LobbyBehaviour.ContainsKey(g) && curBeh != null && !(curBeh is GiantessBehaviourGrow)) LobbyBehaviour[g] = curBeh;
                EnsureGrowBehaviour(g);
                // The lobby computes a zero-sized growth bar: use the game's normal base size.
                if (!(g.growth.growthMaxCharge > 0f)) g.growth.growthMaxCharge = 100f;
                if (float.IsNaN(g.growth.growthCharge)) g.growth.growthCharge = 0f;
            }
            catch (Exception e) { Log.LogWarning("[Grow] " + e.Message); }
        }

        /// <summary>
        /// Her size limit (scale units): MaxMeters if set, otherwise the game's own max giantess size setting
        /// (the level select slider, SceneLoader.InstanceData), so the lobby grows her as far as the game would.
        /// </summary>
        private float MaxGrowScale(float perScale)
        {
            if (_growMaxMeters.Value > 0f) return _growMaxMeters.Value / perScale;
            try
            {
                var data = SceneLoader.InstanceData;
                if (data != null)
                {
                    float sc = data.GetMaxSizeScale();
                    if (sc > 0f) return sc;
                }
            }
            catch { }
            return 90f / perScale;   // fallback: 90 m
        }

        /// <summary>Her height in meters (the lobby has no LootZoneManager: use the game's default 30 m per scale unit).</summary>
        private static float Meters(Giantess g)
        {
            float perScale = 30f;
            try { if (LootZoneManager.Instance != null) perScale = LootZoneManager.Instance.meterPerScale; } catch { }
            return g.scale * perScale;
        }

        private bool CanGrow(Giantess g)
        {
            if (!_growEnabled.Value || g == null || !FootClimberPerk() || FoursGrown(g)) return false;
            if (g.dialogue == null || g.dialogue.character != CharacterType.Akipo) return false;
            UnlockLobbyGrowth(g);
            string why = g.growth == null ? "no growth component" : g.growth.disableGrowth ? "growth disabled by the game (scale cap / nutrition)" : g.scale >= MaxGrowScale(Meters(g) / Mathf.Max(g.scale, 0.0001f)) - 0.001f ? $"already {Meters(g):F0} m (max)" : null;
            if (why != null)
            {
                if (!_growWhyLogged) { _growWhyLogged = true; Log.LogInfo($"[Grow] {g.dialogue.character} can't grow: {why}"); }
                return false;
            }
            return true;
        }


        /// <summary>A climbing step fills her growth bar; when it is full she grows a stage (the game's own growth).</summary>
        private void AddGrowthCharge(Giantess g)
        {
            if (!CanGrow(g)) return;
            var gr = g.growth;
            float step = gr.growthMaxCharge / Mathf.Max(1, _patsPerGrowth.Value);   // climbs per stage
            gr.UpdateScaleGrowthHelper(step);
            Log.LogInfo($"[Grow] {g.dialogue?.character} bar {gr.growthCharge / gr.growthMaxCharge:P0} ({Meters(g):F0} m)");
            if (gr.WantsToGrowSpurt && !_growPending.Contains(g)) StartCoroutine(GrowSoon(g));
        }

        private readonly HashSet<Giantess> _growPending = new HashSet<Giantess>();
        private bool _growing;

        /// <summary>One growth stage: the game's growth sounds and glow, a smooth size change, and her GROW_END line.</summary>
        private IEnumerator OwnGrowth(Giantess g)
        {
            if (_growing) yield break;
            _growing = true;
            float perScale = 30f;
            try { if (LootZoneManager.Instance != null) perScale = LootZoneManager.Instance.meterPerScale; } catch { }
            float start = g.scale, end = Mathf.Min(start * _growStep.Value, MaxGrowScale(perScale));
            g.growth.growthCharge = 0f;
            try { g.sfxManager?.PlayGrowthStart(); } catch { }
            try { g.fresnelAnimation?.ApplyGrowthSmallBurst(); } catch { }
            Log.LogInfo($"[Grow] {g.dialogue?.character} grows {start * perScale:F0} m -> {end * perScale:F0} m");
            float t = 0f, dur = 2.5f;
            while (t < dur && g != null)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, t / dur);
                g.scale = Mathf.Lerp(start, end, k);
                try { g.UpdateScale(); } catch { }
                yield return null;
            }
            if (g != null)
            {
                g.scale = end;
                try { g.UpdateScale(); } catch { }
                try { g.sfxManager?.PlayGrowthImpact(); } catch { }
                try { g.fresnelAnimation?.ApplyGrowthSmallBurst(); } catch { }
                try { DialogueManager.Instance?.AddDialgoueGroup(g, g.GetDialogueKey("GROW_END")); } catch (Exception e) { Log.LogInfo("[Grow] no GROW_END line: " + e.Message); }
            }
            _growing = false;
        }

        /// <summary>After her happy reaction, start the growth – unless the game already did.</summary>
        private IEnumerator GrowSoon(Giantess g)
        {
            _growPending.Add(g);
            yield return new WaitForSeconds(1.5f);
            _growPending.Remove(g);
            if (g == null || g.growth == null || !g.growth.WantsToGrowSpurt) yield break;
            if (g.gtsBehGrowScript == null)
            {
                // The lobby has no growth behaviour: play the growth ourselves with the game's own pieces.
                StartCoroutine(OwnGrowth(g));
                yield break;
            }
            try
            {
                var ai = g.aiLogic;
                var cur = ai?.currentBehaviour;
                if (cur == null) yield break;
                if (float.IsNaN(g.scaleExponentialScale) || g.scaleExponentialScale <= 0f) g.scaleExponentialScale = g.scale * 0.1f;
                if (float.IsNaN(g.scale)) yield break;
                if (!LobbyBehaviour.ContainsKey(g) && !(cur is GiantessBehaviourGrow)) LobbyBehaviour[g] = cur;
                var payload = g.growth.CreateGrowBehaviourPayload();
                cur.BehaviourAttemptSendInterrupt(ai, payload);
                g.growth.wantsToGrowTrigger = true;
                ai.QueueBehaviour(payload);
                Log.LogInfo($"[Grow] {g.dialogue?.character} grows with the game's growth ({Meters(g):F0} m)");
            }
            catch (Exception e) { Log.LogWarning("[Grow] game growth failed, using the simple one: " + e.Message); StartCoroutine(OwnGrowth(g)); }
        }

        /// <summary>Debug: why can't you climb her in the lobby? (GrabFoot state)</summary>
        private static void LogClimbState(Giantess g)
        {
            try
            {
                var player = PlayerDriver.LocalPlayer;
                var gfs = g.GetComponentsInChildren<GrabFoot>(true);
                string state = gfs.Length == 0 ? "no GrabFoot component" : string.Join("; ", gfs.Select(gf =>
                    $"{gf.name} active={gf.gameObject.activeInHierarchy} enabled={gf.enabled} canGrab={(player != null && gf.CanMainInteract(player))}"));
                Log.LogInfo($"[Climb] {g.dialogue?.character}: {state} | footGrabManager={(g.footGrabManager != null ? (g.footGrabManager.isActiveAndEnabled ? "on" : "off") : "missing")} | angry={g.aiLogic?.IsCurrentBehaviourAngry()}");
            }
            catch (Exception e) { Log.LogInfo("[Climb] " + e.Message); }
        }

        /// <summary>Pickup key: the nearest character in free roam that can pick you up does so.</summary>
        private void PickupNearest()
        {
            var player = PlayerDriver.LocalPlayer;
            var setup = SetupManager.Instance;
            if (player == null || setup == null || !setup.isLobby || player.footGrabbed) return;
            Vector3 me = PlayerDriver.GetPlayerPosition();
            Giantess best = null; float bestD = float.MaxValue;
            foreach (var kv in Plugin_Active.Poses)
            {
                if (kv.Key == null || kv.Value != Pose.Free) continue;
                var call = kv.Key.GetComponentInChildren<CallGiantess>();
                if (call == null) continue;
                float d = Vector3.Distance(me, kv.Key.transform.position);
                if (d < bestD) { bestD = d; best = kv.Key; }
            }
            if (best == null) return;
            RequestPickup(best);
        }

        internal static bool LetClimbWinPaused, ClimbBypass;
        internal static GrabFoot AimedFoot;
        internal static int AimedFootFrame = -99;
        internal static float AimedFootTime = -99f;
        private GrabFoot _heldFoot;
        private float _heldSince = -1f;
        private bool _heldPicked;

        /// <summary>"E" on her foot in the lobby: a tap climbs (the game's own climb), holding asks her to pick you up.</summary>
        private void HandleFootKey()
        {
            var player = PlayerDriver.LocalPlayer;
            if (player == null || player.footGrabbed) { _heldFoot = null; return; }
            bool aiming = AimedFoot != null && Time.frameCount - AimedFootFrame <= 2;
            if (EDown() && aiming) { _heldFoot = AimedFoot; _heldSince = Time.time; _heldPicked = false; }
            if (_heldFoot == null) return;
            if (EHeld())
            {
                if (!_heldPicked && Time.time - _heldSince >= _holdSeconds.Value)
                {
                    _heldPicked = true;
                    var g = _heldFoot.giantess;
                    if (g != null) RequestPickup(g);
                }
                return;
            }
            // released
            var foot = _heldFoot; _heldFoot = null;
            if (_heldPicked || foot == null) return;
            ClimbBypass = true;
            try
            {
                if (foot.CanMainInteract(player)) { foot.OnMainInteract(player); Found("climb"); Log.LogInfo("[Climb] climbing"); }
            }
            catch (Exception e) { Log.LogWarning("[Climb] " + e.Message); }
            finally { ClimbBypass = false; }
        }

        /// <summary>Same as pressing "E" at her: the game's own call/pickup interaction.</summary>
        private void RequestPickup(Giantess g)
        {
            var player = PlayerDriver.LocalPlayer;
            var call = g.GetComponentInChildren<CallGiantess>();
            if (player == null || call == null) { Log.LogInfo("[Pickup] no call interaction found"); return; }
            if (IsGrown(g)) { GpStart(g); return; }   // (the game's own would break the lobby: ours)
            if (Crawling.Contains(g)) { Log.LogInfo("[Pickup] she is busy (crouching / stomping) – no pickup now"); return; }
            LetClimbWinPaused = true;   // our own pickup must not step aside for climbing
            try
            {
                if (!call.CanMainInteract(player)) { Log.LogInfo("[Pickup] she cannot pick you up right now"); return; }
                call.OnMainInteract(player);
            }
            finally { LetClimbWinPaused = false; }
            Log.LogInfo($"[Pickup] {g.dialogue?.character} picks you up");
        }

        private bool _pickupPending;

        private IEnumerator PickupLater(Giantess g, float delay)
        {
            if (_pickupPending) yield break;
            _pickupPending = true;
            yield return new WaitForSeconds(delay);
            float wait = Time.time + 8f;   // let a crouch / stomp finish first
            while (g != null && Crawling.Contains(g) && Time.time < wait) yield return null;
            _pickupPending = false;
            if (g != null && !_dropping) RequestPickup(g);
        }

        private readonly List<Giantess> _lobbyGiantesses = new List<Giantess>();
        private float _nextScan;

        /// <summary>Lobby, nobody holds you: every character is touchable within arm's reach.</summary>
        private void MarkFreeRoam()
        {
            if (!_freeEnabled.Value || TinyInArms) return;   // (your arms are full)
            var setup = SetupManager.Instance;
            if (setup == null || !setup.isLobby) return;
            int frame = Time.frameCount;
            // Held / hugged / ... by someone right now? Then no free roam.
            foreach (var kv in Plugin_Active.PoseFrame) if (kv.Key != null && frame - kv.Value <= 3) return;
            if (Time.time >= _nextScan)
            {
                _nextScan = Time.time + 1f;
                _lobbyGiantesses.Clear();
                foreach (var lg in AllGiantesses()) if (lg != null && lg.aiLogic != null) _lobbyGiantesses.Add(lg);
            }
            foreach (var g in _lobbyGiantesses)
            {
                if (g == null) continue;
                Plugin_Active.Map[g] = frame;
                Plugin_Active.Poses[g] = Pose.Free;
                if (ClimbActive) EnableClimbing(g);
            }
        }

        private void JiggleButt(Giantess g, Camera cam, bool herLeft, float power = 1f, Vector3? push = null)
        {
            var outfit = g.variation?.currentOutfitVariation;
            if (outfit == null || _jiggleForce.Value <= 0f) return;
            var cloths = herLeft ? outfit.ButtPhysics_L : outfit.ButtPhysics_R;
            if (cloths == null) return;
            foreach (var c in cloths)
            {
                if (c == null || !c.isActiveAndEnabled) continue;
                Vector3 dir = push ?? (BreastPos(c) - cam.transform.position).normalized;
                c.AddForce(dir, _jiggleForce.Value * Mathf.Clamp(power, 1f, 10f) * PlayerSizeFactor());
            }
        }

        /// <summary>The game's own footwear state: only bare feet and socks can be tickled.</summary>
        private static bool WearsShoes(Giantess g)
        {
            try
            {
                var shoe = g.variation?.currentShoeVariation;
                if (shoe == null || ShoesAway(g)) return false;   // magicked off (twins): her feet are bare(-stockinged) for now
                return shoe.shoeType != ShoeType.Bare && shoe.shoeType != ShoeType.Socks;
            }
            catch { return false; }
        }

        /// <summary>Footwear that leaves the top of her foot bare (heels, slippers, strapped sandals).</summary>
        private static bool OpenTopped(Giantess g)
        {
            try
            {
                var shoe = g.variation?.currentShoeVariation;
                if (shoe == null) return false;
                switch (shoe.shoeType)
                {
                    case ShoeType.HeelTall:
                    case ShoeType.NightHeels:
                    case ShoeType.Slippers:
                    case ShoeType.Geta:
                    case ShoeType.HeelGeta:
                    case ShoeType.Pokkuri:
                        return true;
                    default: return false;
                }
            }
            catch { return false; }
        }

        /// <summary>Akipo's foot-grab lines for what she wears on her feet (null = none for this footwear).</summary>
        private static Lines.Line[] FootwearLines(Giantess g, Lines.Set ls)
        {
            if (ls == null) return null;
            ShoeType t;
            try { var v = g.variation?.currentShoeVariation; if (v == null) return null; t = v.shoeType; } catch { return null; }
            Lines.Line[] Join(params Lines.Line[][] parts) { var l = new List<Lines.Line>(); foreach (var a in parts) if (a != null) l.AddRange(a); return l.Count > 0 ? l.ToArray() : null; }
            switch (t)
            {
                case ShoeType.Bare: return ls.FootBare;
                case ShoeType.Socks: return ls.FootSocks;
                case ShoeType.Slippers: return ls.FootSlippers;
                case ShoeType.HeelTall:
                case ShoeType.NightHeels: return Join(ls.FootHeels, ls.FootShoes);
                case ShoeType.HeelGeta: return Join(ls.FootHeels, ls.FootStrings, ls.FootShoes);
                case ShoeType.Geta:
                case ShoeType.Pokkuri: return Join(ls.FootStrings, ls.FootShoes);
                default: return ls.FootShoes;
            }
        }

        private static string ShoeName(Giantess g)
        {
            try { return g.variation?.currentShoeVariation?.shoeType.ToString() ?? "?"; } catch { return "?"; }
        }

        /// <summary>
        /// Anything covering the foot blocks the tickle, except her skin (body/leg meshes) and
        /// socks / stockings / tights.
        /// </summary>
        private bool _handsBare;

        /// <summary>
        /// Skin marks only show on bare skin: the hit must be on her body mesh (not stockings, socks,
        /// clothes), and a foot only counts when she is fully barefoot (socks may be painted on).
        /// With stockings the bare upper thigh above them still counts (it is the body mesh there).
        /// </summary>
        /// <summary>On the upper thigh, above where stockings end (the top ~third between knee and hip).</summary>
        private static bool OnThigh(Giantess g, Vector3 p, float above)
        {
            try
            {
                var a = g?.animator; if (a == null) return false;
                bool best = false; float bd = float.MaxValue;
                foreach (var (hip, knee) in new[] { (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg), (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg) })
                {
                    var h = a.GetBoneTransform(hip); var k = a.GetBoneTransform(knee); if (h == null || k == null) continue;
                    Vector3 ax = h.position - k.position; float t = Vector3.Dot(p - k.position, ax) / Mathf.Max(1e-8f, ax.sqrMagnitude);
                    float d = (p - (k.position + ax * Mathf.Clamp01(t))).sqrMagnitude;
                    if (d < bd) { bd = d; best = t > above + 0.02f; }
                }
                return best;
            }
            catch { return false; }
        }

        private static bool BareSkin(Giantess g, MeshPick.Hit h)
        {
            string n = (h.renderer ?? "").ToLowerInvariant();
            // Her leg meshes ("leg ...") are skin with the footwear painted on: socks/tabi/shoes cover the foot only,
            // stockings cover the leg up to a band on the thigh.
            if (n.StartsWith("leg", System.StringComparison.Ordinal))
            {
                // what she wears on her legs (the game's skin variation: socks, tabi, stockings are painted on)
                SkinType sk = SkinType.Bare;
                try { var sv = g?.variation?.currentSkinVariation; if (sv != null) sk = sv.skinType; } catch { }
                if (h.part == BodyPart.Foot)
                {
                    if (sk != SkinType.Bare) return false;
                    try { var v = g?.variation?.currentShoeVariation; return v == null || v.shoeType == ShoeType.Bare; } catch { return true; }
                }
                switch (sk)
                {
                    case SkinType.LongTabi:
                    case SkinType.StripedSocks: return OnThigh(g, h.point, 0f);        // up to the knee
                    case SkinType.Stockings:
                    case SkinType.StockingsVariation: return OnThigh(g, h.point, 0.68f); // up to the band on her thigh
                    default: return true;                                               // bare legs, short socks
                }
            }
            string[] cover = { "hair", "sock", "stocking", "tight", "hose", "shoe", "boot", "heel", "geta", "slipper", "pokkuri", "skirt", "dress", "cloth", "outfit", "pant", "short", "shirt", "top", "bra", "swim", "uniform", "apron", "coat", "jacket", "glove" };
            foreach (var k in cover) if (n.Contains(k)) return false;
            if (h.part == BodyPart.Foot)
            {
                try { var v = g?.variation?.currentShoeVariation; if (v != null && v.shoeType != ShoeType.Bare) return false; } catch { }
            }
            return true;
        }

        private static bool IsFootwear(Giantess g, string mesh)
        {
            if (string.IsNullOrEmpty(mesh) || ShoesAway(g)) return false;   // (her shoes magicked off: nothing there to hit)
            string n = mesh.ToLowerInvariant();
            string[] open = { "leg", "feet", "foot", "body", "bare", "skin", "sock", "stocking", "tight", "pantyhose", "hose" };
            foreach (var k in open) if (n.Contains(k)) return false;
            if (!n.Contains("decal")) return true;
            string[] shoe = { "shoe", "heel", "geta", "pokkuri", "slipper", "boot", "sandal" };   // Akipo's footwear meshes are called "... DECAL" too ("high heels NIGHTG DECAL")
            foreach (var k in shoe) if (n.Contains(k)) return true;
            return false;
        }

        /// <summary>What can be touched in each pose.</summary>
        private static bool Allowed(Pose pose, BodyPart part)
        {
            switch (pose)
            {
                case Pose.Free: return true;
                case Pose.Massage: return part == BodyPart.Foot || part == BodyPart.Leg;
                case Pose.Lap: return part == BodyPart.BreastLeft || part == BodyPart.BreastRight || part == BodyPart.Tummy;   // on her lap: only her chest and tummy
                case Pose.Hug: return part == BodyPart.BreastLeft || part == BodyPart.BreastRight || part == BodyPart.Face || part == BodyPart.Eye || part == BodyPart.Mouth || part == BodyPart.Glasses || part == BodyPart.Head;
                default: return part != BodyPart.Tummy && part != BodyPart.Arm;   // Hold: face, headpat, breasts, soles
            }
        }

        /// <summary>Push the breast that was actually hit (her left/right) away from the player.</summary>
        /// <summary>
        /// The strongest power poke: 2x normally; with the game's Brawny class chosen it grows with the class level,
        /// up to 10x at its top level.
        /// </summary>
        /// <summary>The Brawny class's level as 0 (not chosen) .. 1 (top level); level 0 of the class counts as level 1.</summary>
        private static float BrawnyLevel()
        {
            try
            {
                if (SceneLoader.InstanceData?.GetLoadedPlayerClass is LevelPlayerClassBrawny brawny)
                    return Mathf.Max(1, Mathf.Clamp(brawny.GetLevel(), 0, LevelPlayerClass.MAX_CLASS_LEVEL)) / (float)LevelPlayerClass.MAX_CLASS_LEVEL;
            }
            catch { }
            return 0f;
        }

        private float MaxPowerJiggle()
        {
            try
            {
                if (SceneLoader.InstanceData?.GetLoadedPlayerClass is LevelPlayerClassBrawny brawny)
                {
                    int lvl = Mathf.Clamp(brawny.GetLevel(), 0, LevelPlayerClass.MAX_CLASS_LEVEL);
                    return 2f + 8f * Mathf.Max(1, lvl) / LevelPlayerClass.MAX_CLASS_LEVEL;
                }
            }
            catch { }
            return 2f;
        }

        /// <summary>Your size, moderately: tiny (a quarter) pushes about half as hard; normal size = 1.</summary>
        private static float ShrinkArmGrow()
        {
            try { var pl = PlayerDriver.LocalPlayer; return pl == null ? 1f : Mathf.Clamp(1f / Mathf.Max(0.05f, pl.playerScale.GetModifiedValue), 1f, 10f); }
            catch { return 1f; }
        }

        private static float PlayerSizeFactor()
        {
            try
            {
                var pl = PlayerDriver.LocalPlayer;
                if (pl == null) return 1f;
                return Mathf.Clamp(Mathf.Sqrt(Mathf.Max(0.01f, pl.playerScale.GetModifiedValue)), 0.2f, 1f);
            }
            catch { return 1f; }
        }

        /// <summary>Push direction of a poke: into the surface where you hit, with a bit of your own direction.</summary>
        private static Vector3 PokeDir(Camera cam, Vector3 point, Vector3 normal)
        {
            Vector3 from = cam != null ? (point - cam.transform.position).normalized : -normal;
            Vector3 into = normal.sqrMagnitude > 0.5f ? -normal.normalized : from;
            return (into * 0.65f + from * 0.35f).normalized;
        }

        private Vector2 _chargeDrag;      // recent mouse movement while winding up (screen units)
        private Vector3 _chargeMouse;

        private Giantess _chargeG;
        private bool _chargeLeft, _chargeButt;
        private Vector3 _chargePush;
        private float _chargeStart;

        /// <summary>Chest: released after holding = a poke with 1x..2x the jiggle (full power after ~1.5 s).</summary>
        private bool _pressed;
    }
}
