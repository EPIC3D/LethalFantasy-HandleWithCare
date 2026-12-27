using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// The bits of ground that cling to her sole and fall off as she lifts a foot: the game's own effect, started here where her feet follow our own clips or poses and the
    /// game doesn't notice the lift (she falls and gets up, the foot massage, the tag game's stepping). Only the effect: no step, no crafting items, no colliders. Prefix `_sd`.
    /// </summary>
    public partial class PokeRunner
    {
        private Giantess _sdG; private float _sdBase; private readonly bool[] _sdDown = new bool[2]; private System.Action _dSoleDirt;
        private static readonly Dictionary<FootType, float> _sdAt = new Dictionary<FootType, float>();   // when a foot had it last, from the game or from here
        private const float SdUp = 0.07f, SdOn = 0.03f, SdRest = 1f;   // hip heights over where the ankle is as she stands: lifted, down again; seconds between two of the same foot

        /// <summary>LateUpdate, after the poses.</summary>
        private void SoleDirt()
        {
            var g = !(_trG is null) ? _trG : _massG;
            if (g is null || g == null || g.animator == null || g.giantessIK == null || !InLobbyNow || IsTiny(g)) { _sdG = null; return; }
            var ik = g.giantessIK; float u = HipUnit(g), l = SdHeight(g, HumanBodyBones.LeftFoot, u), r = SdHeight(g, HumanBodyBones.RightFoot, u); if (float.IsNaN(l) || float.IsNaN(r)) return;
            if (!(_sdG is object) || _sdG != g) { _sdG = g; _sdAt.Clear(); _sdBase = Mathf.Min(l, r); _sdDown[0] = l < _sdBase + SdOn * u; _sdDown[1] = r < _sdBase + SdOn * u; return; }   // (one of them is always on the ground here)
            _sdBase = Mathf.Min(_sdBase, Mathf.Min(l, r));
            for (int i = 0; i < 2; i++)
            {
                float h = (i == 0 ? l : r) - _sdBase; if (h < SdOn * u) { _sdDown[i] = true; continue; }
                if (!_sdDown[i] || h < SdUp * u) continue; _sdDown[i] = false;
                var foot = (i == 0 ? ik.leftFootIK : ik.rightFootIK)?.armature?.footType; if (foot == null || foot.stepSpawnTransform == null) continue;
                bool had = _sdAt.TryGetValue(foot, out float at) && Time.time - at < SdRest; float off = Vector3.Distance(foot.stepSpawnTransform.position, g.animator.GetBoneTransform(i == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot).position) / u;
                if (_debug.Value) Log.LogInfo($"[Sole] {(i == 0 ? "left" : "right")} foot lifted: {(had ? "the game did it" : off > 0.3f ? $"its place is {off:0.00} away" : foot.raisePrefab == null ? "nothing for this foot" : "bits of ground")}");
                if (!had && off <= 0.3f) foot.SpawnStepRaisePrefab();
            }
        }

        private static float SdHeight(Giantess g, HumanBodyBones bone, float u)
        {
            var t = g.animator.GetBoneTransform(bone); if (t == null) return float.NaN;
            return Physics.Raycast(t.position + Vector3.up * u, Vector3.down, out var hit, 4f * u, 1 << AttachToGroundBase.groundLayer, QueryTriggerInteraction.Ignore) ? t.position.y - hit.point.y : float.NaN;
        }

        internal static class SolePatches
        {
            [HarmonyPostfix, HarmonyPatch(typeof(FootType), nameof(FootType.SpawnStepRaisePrefab))]
            private static void Had(FootType __instance) { if (InLobbyNow) _sdAt[__instance] = Time.time; }
        }
    }
}
