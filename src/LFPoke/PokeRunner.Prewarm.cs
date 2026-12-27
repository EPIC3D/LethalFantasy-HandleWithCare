using System.Collections;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// What would make the game stutter the first time you need it, done when you come into the lobby: her animation clips (once), her skin as the pointer needs it, the barrel's parts.
    /// A piece a frame. It only fills caches that would be filled later anyway: nothing depends on it.
    /// </summary>
    public partial class PokeRunner
    {
        private SetupManager _pwIn; private static Mesh _pwBarrel;

        /// <summary>Update.</summary>
        private void PrewarmTick()
        {
            if (!InLobbyNow || _pwIn == SetupManager.Instance) return;
            _pwIn = SetupManager.Instance; StartCoroutine(PrewarmRun(_pwIn));
        }

        private IEnumerator PrewarmRun(SetupManager at)
        {
            yield return null; float t0 = Time.realtimeSinceStartup;
            FoursClips(); yield return null; TinyClipOf("hwc_walking"); yield return null; TinyClip(); yield return null;
            for (float t = 0f; t < 60f && SceneLoader.Instance != null && !SceneLoader.Instance.isSetupFinished; t += Time.unscaledDeltaTime) yield return null;   // (the characters come with the set-up)
            yield return null; int n = 0;
            foreach (var g in (Giantess[])AllGiantesses().Clone())
            {
                if (g == null) continue;
                foreach (var smr in MeshPick.SkinnedOf(g))
                {
                    if (!InLobbyNow || SetupManager.Instance != at) yield break;
                    if (smr == null || !smr.enabled || !smr.gameObject.activeInHierarchy || smr.sharedMesh == null) continue;
                    bool did = false; try { did = MeshPick.Warm(smr); } catch { }
                    if (did) { n++; yield return null; }
                }
            }
            if (_debug.Value) Log.LogInfo($"[Prewarm] {n} meshes, {Time.realtimeSinceStartup - t0:0.0} s after you came in");
            for (float t = 0f; t < 30f && _pwBarrel == null; t += Time.deltaTime) yield return null;   // (found with the books)
            if (_pwBarrel != null && InLobbyNow && SetupManager.Instance == at) { yield return null; BarrelCut(_pwBarrel); }
        }
    }
}
