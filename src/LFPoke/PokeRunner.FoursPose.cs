using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>
    /// Plays the all fours clips (hwc_fours.bundle, inside this dll) over her own animator: down, held, up. Meanwhile her
    /// behaviour logic and standing foot IK pause (Patches). Lobby only. Runs on its own; Manabound has a pose player of its
    /// own: should that one take her (its test keys), ours lets go at once.
    /// </summary>
    public partial class PokeRunner
    {
        private enum FpStep { Off, Down, Held, Up }

        private static AnimationClip _fpDown, _fpHeld, _fpUp; private static bool _fpLoaded;
        internal static Giantess FoursPosedG;   // in our pose right now (the patches ask)
        private PlayableGraph _fpGraph; private AnimationMixerPlayable _fpMix; private AnimationPlayableOutput _fpOut;
        private FpStep _fpStep; private float _fpW, _fpT, _fpBlend; private bool _fpWantUp;

        private bool FoursPosed => !(FoursPosedG is null);

        private static bool FoursClips()
        {
            if (_fpLoaded) return _fpDown != null && _fpHeld != null && _fpUp != null;
            _fpLoaded = true;
            try
            {
                byte[] data = null;
                using (var s = typeof(PokeRunner).Assembly.GetManifestResourceStream("hwc_fours.bundle"))
                    if (s != null) { data = new byte[s.Length]; int n = 0, k; while (n < data.Length && (k = s.Read(data, n, data.Length - n)) > 0) n += k; }
                var b = data != null ? AssetBundle.LoadFromMemory(data) : null;
                if (b != null)
                    foreach (var c in b.LoadAllAssets<AnimationClip>())
                        if (c.name.Contains("Crawl Start")) _fpDown = c; else if (c.name.Contains("Crawl Loop")) _fpHeld = c; else if (c.name.Contains("Crawl Stop")) _fpUp = c;
                Log.LogInfo($"[AllFours] clips: bundle={b != null} down={_fpDown != null} held={_fpHeld != null} up={_fpUp != null}");
            }
            catch (System.Exception e) { Log.LogWarning("[AllFours] clips: " + e.Message); }
            return _fpDown != null && _fpHeld != null && _fpUp != null;
        }

        private bool FoursPoseStart(Giantess g)
        {
            if (FoursPosed || g == null || g.animator == null || g.giantessIK == null || ManaboundPosing() || !FoursClips()) return false;
            FoursIdle(g);
            FoursLimbs(g, true);
            FoursGraph(g);
            _fpW = 0f; _fpWantUp = false; _fpBlend = 1f; FoursPosedG = g;
            FoursTouchReset(); FoursGroundStart(g);
            FoursStep(FpStep.Down);
            _fpGraph.Play();
            return true;
        }

        private void FoursGraph(Giantess g)
        {
            _fpGraph = PlayableGraph.Create("HWC.AllFours");
            _fpGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            _fpMix = AnimationMixerPlayable.Create(_fpGraph, 3);
            int i = 0;
            foreach (var c in new[] { _fpDown, _fpHeld, _fpUp })
            {   // no clip foot IK: it pins the feet to where they were on the clip's source body
                var p = AnimationClipPlayable.Create(_fpGraph, c); p.SetApplyFootIK(false); p.SetApplyPlayableIK(false);
                _fpGraph.Connect(p, 0, _fpMix, i++);
            }
            _fpMix.GetInput(1).SetSpeed(0);   // held: the first frame of the crawl
            _fpOut = AnimationPlayableOutput.Create(_fpGraph, "fours", g.animator);
            _fpOut.SetSourcePlayable(_fpMix); _fpOut.SetWeight(0f);
        }

        /// <summary>Her shoes went while she holds the pose: another foot rig (avatar) breaks the running graph, so it is made anew,
        /// right where it was; and without soles under her she stands lower from now on.</summary>
        private void FoursNewFeet(Giantess g)
        {
            if (!FoursPosed || FoursPosedG != g || g == null) return;
            var step = _fpStep; float t = _fpT;
            if (step == FpStep.Off) return;   // already back in her own animation
            if (_fpGraph.IsValid()) _fpGraph.Destroy();
            FoursGraph(g);
            FoursStep(step); _fpT = t; _fpBlend = 1f;
            if (step != FpStep.Held) _fpMix.GetInput((int)step - 1).SetTime(t);
            _fpOut.SetWeight(_fpW);
            _fpGraph.Play();
            FoursLimbs(g, true);   // the new feet follow the animation too
            FoursTouchReset();
            float y0 = g.transform.position.y;
            g.ForceUpdateYOffset();
            float dy = g.transform.position.y - y0;
            _foursPos.y += dy; _foursReshod = true;
            if (CrawlSpot.ContainsKey(g)) CrawlSpot[g] = _foursPos;
            if (_fgG == g) _fgOff -= dy;   // what you see stays where it was
            FoursGround();
            g.animator.Update(0f);         // no frame in the rig's rest pose
            Log.LogInfo($"[AllFours] new feet in the pose (step {step}), she stands {dy:0.000} higher");
        }

        private void FoursPoseUp() => _fpWantUp = true;

        /// <summary>At once, no getting up.</summary>
        private void FoursPoseKill()
        {
            if (!FoursPosed) return;
            var g = FoursPosedG;
            FoursPoseEnd();
            if (g == null || g.animator == null) return;
            FoursLimbs(g, false); FoursIdle(g);
        }

        private void FoursPoseEnd()
        {
            if (_fpGraph.IsValid()) _fpGraph.Destroy();
            FoursPosedG = null; _fpStep = FpStep.Off; _fpW = 0f;
        }

        private void FoursStep(FpStep s)
        {
            _fpStep = s; _fpT = 0f;
            for (int i = 0; i < 3; i++) _fpMix.SetInputWeight(i, i == (int)s - 1 ? 1f : 0f);
            var p = _fpMix.GetInput((int)s - 1); p.SetTime(0); p.SetDone(false);
        }

        /// <summary>LateUpdate, before everything that works on her pose.</summary>
        private void FoursPoseUpdate()
        {
            FoursGround();
            if (!FoursPosed) return;
            var g = FoursPosedG;
            if (g == null || g.animator == null || !_fpGraph.IsValid()) { FoursPoseEnd(); return; }   // (the scene is gone)
            if (ManaboundPosing()) { Log.LogInfo("[AllFours] Manabound poses her: ours ends"); FoursPoseEnd(); return; }
            if (_fpW > 0.5f) FoursTouch(g);
            float dt = Time.deltaTime;
            _fpT += dt;
            if (_fpStep == FpStep.Down && _fpT >= _fpDown.length) FoursStep(FpStep.Held);
            else if (_fpStep == FpStep.Held && _fpWantUp) { FoursStep(FpStep.Up); _fpBlend = 0f; }
            else if (_fpStep == FpStep.Up && _fpT >= _fpUp.length - 0.3f) { FoursReground(g); _fpStep = FpStep.Off; }   // plant her feet before her own IK takes over
            if (_fpBlend < 1f)
            {
                _fpBlend = Mathf.MoveTowards(_fpBlend, 1f, dt / 0.35f);
                _fpMix.SetInputWeight(1, 1f - _fpBlend); _fpMix.SetInputWeight(2, _fpBlend);
            }
            _fpW = Mathf.MoveTowards(_fpW, _fpStep == FpStep.Off ? 0f : 1f, dt / 0.4f);
            _fpOut.SetWeight(_fpW);
            if (_fpStep != FpStep.Off || _fpW > 0f) return;
            FoursPoseEnd();
            FoursLimbs(g, false); FoursIdle(g);
        }

        /// <summary>Her standing idle from its beginning (whatever the game has queued for her stays queued).</summary>
        private static void FoursIdle(Giantess g)
        {
            var ai = g.aiLogic; var b = ai != null ? ai.currentBehaviour as GiantessBehaviourStandIdle : null;
            if (b == null) return;   // the game already moved her on: not ours to touch
            g.animator.CrossFadeInFixedTime("Idle", 0.4f);
            var next = ai.nextBehaviourQueue; var path = ai.nextMovementPath;
            try { b.BehaviourEnd(ai); b.BehaviourStart(ai); } catch (System.Exception e) { Log.LogWarning("[AllFours] idle: " + e.Message); }
            if (next.behaviour != null) { ai.nextBehaviourQueue = next; ai.nextMovementPath = path; }
        }

        /// <summary>Hands and feet follow the animation instead of being planted by her IK.</summary>
        private static void FoursLimbs(Giantess g, bool on)
        {
            var ik = g.giantessIK; if (ik == null) return;
            var st = on ? FollowingStepState.FollowingAnimation : FollowingStepState.CompleteIdle;
            ik.leftFootIK.nextStepState = st; ik.rightFootIK.nextStepState = st; ik.leftHandIK.nextStepState = st; ik.rightHandIK.nextStepState = st;
            if (g.aiLogic != null) g.aiLogic.hintIKTarget = on ? 0f : 1f;
            ik.ResetArmatureVolumes();
            if (!on) g.yOffsetLerp = 1f;
        }

        private static void FoursReground(Giantess g)
        {
            var ik = g.giantessIK; if (ik == null) return;
            foreach (var f in new[] { ik.leftFootIK, ik.rightFootIK })
            {
                var t = f.armatureTransform;
                var r = f.armature.GetFloorResults(t, t.position, t.rotation, ik.floorLayerMask);
                f.Ground(r.Item1, r.Item2);
                f.nextGroundedPosition = r.Item1; f.nextGroundedRotation = r.Item2;
                f.SaveLastGroundedToAnimation();
            }
        }

        // ---- side by side with Manabound: is its own pose player holding someone? (read only; not installed = no)
        private static bool _mbLooked; private static FieldInfo _mbActive;
        private static bool ManaboundPosing()
        {
            try
            {
                if (!_mbLooked)
                {
                    _mbLooked = true;
                    foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
                    {
                        var t = asm.GetType("Manabound.CrawlTest", false);
                        if (t == null) continue;
                        _mbActive = t.GetField("Active", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic); break;
                    }
                }
                return _mbActive != null && _mbActive.GetValue(null) is bool b && b;
            }
            catch { _mbActive = null; return false; }
        }

        // ---- the clips were made on flat ground: her model moves up / down so that her lowest point rests on the terrain
        private static readonly (HumanBodyBones bone, float pad)[] FgPoints =   // (how far the bone sits above the ground when that part touches it; of hips-to-head)
        {
            (HumanBodyBones.LeftToes, 0.03f), (HumanBodyBones.RightToes, 0.03f), (HumanBodyBones.LeftFoot, 0.10f), (HumanBodyBones.RightFoot, 0.10f),
            (HumanBodyBones.LeftLowerLeg, 0.07f), (HumanBodyBones.RightLowerLeg, 0.07f), (HumanBodyBones.LeftHand, 0.04f), (HumanBodyBones.RightHand, 0.04f),
        };
        private Giantess _fgG; private Transform _fgT; private Vector3 _fgBase; private float _fgOff;

        private void FoursGroundStart(Giantess g)
        {
            if (_fgT != null) _fgT.localPosition = _fgBase;
            _fgG = g; _fgT = g.animator.transform; _fgBase = _fgT.localPosition; _fgOff = 0f;
        }

        private void FoursGround()
        {
            if (_fgG is null) return;
            if (_fgG == null || _fgT == null) { _fgG = null; _fgT = null; return; }
            var an = _fgG.animator; float w = FoursPosedG == _fgG ? _fpW : 0f;
            var head = an.GetBoneTransform(HumanBodyBones.Head); var hips = an.GetBoneTransform(HumanBodyBones.Hips);
            if (head == null || hips == null) return;
            float u = Vector3.Distance(head.position, hips.position), lowest = float.MaxValue;
            if (w > 0f)
            {
                int mask = _fgG.giantessIK != null ? (int)_fgG.giantessIK.floorLayerMask : ~0;
                foreach (var (bone, pad) in FgPoints)
                {
                    var t = an.GetBoneTransform(bone);
                    if (t != null && Physics.Raycast(t.position + Vector3.up * u * 2f, Vector3.down, out var hit, u * 6f, mask)) lowest = Mathf.Min(lowest, t.position.y - hit.point.y - pad * u);
                }
            }
            float target = lowest < float.MaxValue ? Mathf.Clamp(_fgOff - lowest, -0.6f * u, 0.6f * u) * w : 0f;
            _fgOff = Mathf.MoveTowards(_fgOff, target, u * 1.5f * Time.deltaTime);
            var parent = _fgT.parent;
            _fgT.localPosition = _fgBase + (parent != null ? parent.InverseTransformDirection(Vector3.up) : Vector3.up) * (_fgOff / (parent != null ? parent.lossyScale.y : 1f));
            if (w <= 0f && !FoursPosed && Mathf.Abs(_fgOff) < 1e-3f) { _fgT.localPosition = _fgBase; _fgG = null; _fgT = null; }
        }

        // ---- her weight: a foot, hand or knee coming down makes the game's own step (dust, sound, shake)
        private static readonly HumanBodyBones[] FtParts = { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftHand, HumanBodyBones.RightHand, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg };
        private readonly bool[] _ftDown = new bool[6]; private readonly float[] _ftY = new float[6]; private bool _ftPrimed;
        private void FoursTouchReset() { _ftPrimed = false; for (int i = 0; i < 6; i++) _ftDown[i] = false; }

        private void FoursTouch(Giantess g)
        {
            var an = g.animator; var ik = g.giantessIK;
            var head = an.GetBoneTransform(HumanBodyBones.Head); var hips = an.GetBoneTransform(HumanBodyBones.Hips);
            if (ik == null || head == null || hips == null) return;
            float u = Vector3.Distance(head.position, hips.position);
            for (int i = 0; i < FtParts.Length; i++)
            {
                if (_fpStep == FpStep.Held && (i <= 1 && LiftingFoot(g) || i == 2 && FoursHandUp)) { _ftDown[i] = false; continue; }   // (you hold it up: not a step)
                var t = an.GetBoneTransform(FtParts[i]); if (t == null) continue;
                float h = Physics.Raycast(t.position + Vector3.up * u, Vector3.down, out var hit, u * 3f, (int)ik.floorLayerMask) ? t.position.y - hit.point.y : 99f;
                float touch = (i >= 4 ? 0.12f : 0.06f) * u, vy = (t.position.y - _ftY[i]) / Mathf.Max(Time.deltaTime, 1e-4f);
                _ftY[i] = t.position.y;
                var arm = i == 0 ? ik.leftFootIK.armature : i == 1 ? ik.rightFootIK.armature : i == 2 ? ik.leftHandIK.armature : i == 3 ? ik.rightHandIK.armature : null;
                if (h < touch)
                {
                    if (_ftPrimed && !_ftDown[i] && vy < -0.05f * u)
                    {
                        float speed = Mathf.Clamp01(-vy / (1.5f * u));
                        if (arm != null) arm.stepFootEvent = speed > 0.35f ? Armature.StepEvent.Step : Armature.StepEvent.Light;
                        else FoursKnee(g, i == 4, t.position, speed);
                    }
                    _ftDown[i] = true;
                }
                else if (h > touch * 1.6f)
                {
                    if (_ftDown[i] && _ftPrimed && arm != null) arm.raiseFootEvent = Armature.RaiseEvent.Normal;
                    _ftDown[i] = false;
                }
            }
            _ftPrimed = true;
        }

        private static void FoursKnee(Giantess g, bool left, Vector3 pos, float speed)
        {
            try { g.sfxManager.GetSFX(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot).PlaySFX(SoundType.GiantessHand, Mathf.Clamp(0.3f + speed, 0.3f, 1f)); } catch { }
            if (PlayerDriver.LocalPlayer == null) return;
            float s = g.scale, far = Mathf.InverseLerp(24f * s, 108f * s, Vector3.Distance(PlayerDriver.GetPlayerPosition(), pos));   // (falloff as with her footsteps)
            float amount = 0.325f * (1f - far) * (0.5f + speed);
            if (amount > 0.01f) CameraShake.Shake(Mathf.Lerp(Mathf.Clamp(0.475f + s * 0.025f, 0.5f, 1.25f), 0.25f, far), amount);
        }
    }
}
