using BepInEx.Configuration;
using HarmonyLib;

namespace LFPoke
{
    /// <summary>(Lobby only – Manabound does the same in missions; each stays out of the other's scenes.) The game's foot grab (look at a spot on her and jump to it) only uses her shoes and her skin below a
    /// cut height (FootGrabReference.yFilter, plus foot-only replacement meshes). Without the cut her whole skin mesh can
    /// be grabbed: jump from spot to spot all the way up to her head.</summary>
    [HarmonyPatch(typeof(GiantessFootGrabManager), nameof(GiantessFootGrabManager.Setup))]
    internal static class LobbyBodyGrab
    {
        internal static ConfigEntry<bool> wholeBody;

        internal static void Bind(ConfigFile cfg) =>
            wholeBody = cfg.Bind("Climb", "WholeBodyGrab", true, "Lobby: the foot grab (E) works on her whole body – jump from spot to spot up to her head, not only her feet.");

        private static bool retrying;
        private static GiantessFootGrabManager.FootGrabReferenceData[] original;
        private static readonly System.Collections.Generic.List<(FootGrabReference f, float y, UnityEngine.Mesh rep, UnityEngine.Mesh cut, FootGrabReference.DialogueFilter[] filters)> saved = new System.Collections.Generic.List<(FootGrabReference, float, UnityEngine.Mesh, UnityEngine.Mesh, FootGrabReference.DialogueFilter[])>();
        private static readonly System.Collections.Generic.List<FootGrabReference> added = new System.Collections.Generic.List<FootGrabReference>();

        /// <summary>The game takes one dialogue filter per separate piece of mesh: a whole body has many more pieces than a
        /// foot. Repeat the last filter so every piece gets one.</summary>
        private static FootGrabReference.DialogueFilter[] Padded(FootGrabReference.DialogueFilter[] f, int n = 1024)
        {
            var src = f != null && f.Length > 0 ? f : new[] { default(FootGrabReference.DialogueFilter) };
            var r = new FootGrabReference.DialogueFilter[System.Math.Max(n, src.Length)];
            for (int i = 0; i < r.Length; i++) r[i] = src[System.Math.Min(i, src.Length - 1)];
            return r;
        }

        [HarmonyPrefix]
        private static void Prefix(ref GiantessFootGrabManager.FootGrabReferenceData[] references)
        {
            saved.Clear(); added.Clear(); original = references;
            if (retrying || !(SetupManager.Instance != null && SetupManager.Instance.isLobby) || wholeBody == null || !wholeBody.Value || references == null || references.Length == 0) return;
            foreach (var r in references)
            {
                var f = r.reference;
                if (f == null) continue;
                saved.Add((f, f.yFilter, f.replacementMesh, f.cachedCutMesh, f.filters));
                Plugin.Log.LogInfo($"[Climb] body grab: {f.name} (cut at {f.yFilter}, replacement {(f.replacementMesh != null ? f.replacementMesh.name : "-")}) -> whole mesh");
                f.yFilter = 10000f;   // the game's own cutter, keeping everything
                f.replacementMesh = null;
                f.cachedCutMesh = null;
                f.filters = Padded(f.filters);
            }
            // the rest of her body (upper body, arms, clothes) as extra grab meshes, on the legs' skeleton
            var baseRef = references[0].reference;
            var baseR = baseRef != null ? baseRef.renderer : null;
            var g = baseR != null ? baseR.GetComponentInParent<Giantess>() : null;
            if (g == null || baseR.sharedMesh == null) return;
            var index = new System.Collections.Generic.Dictionary<UnityEngine.Transform, int>();
            for (int i = 0; i < baseR.bones.Length; i++) if (baseR.bones[i] != null && !index.ContainsKey(baseR.bones[i])) index[baseR.bones[i]] = i;
            var basePoses = baseR.sharedMesh.bindposes;
            var list = new System.Collections.Generic.List<GiantessFootGrabManager.FootGrabReferenceData>(references);
            foreach (var smr in g.GetComponentsInChildren<UnityEngine.SkinnedMeshRenderer>(false))
            {
                if (smr == baseR || smr.sharedMesh == null || smr.GetComponent<FootGrabReference>() != null || !smr.enabled) continue;
                var m = smr.sharedMesh;
                if (!m.isReadable) { Plugin.Log.LogInfo($"[Climb] body grab: {smr.name} not readable, skipped"); continue; }
                var bones = smr.bones; var poses = m.bindposes;
                var map = new int[bones.Length]; bool ok = true;
                for (int i = 0; i < bones.Length && ok; i++)
                {
                    if (bones[i] == null || !index.TryGetValue(bones[i], out map[i])) { ok = false; break; }
                    // same rest pose for the bone in both meshes, else the skinned positions would be off
                    var a = poses[i]; var b = basePoses[map[i]];
                    for (int k = 0; k < 16 && ok; k++) if (System.Math.Abs(a[k] - b[k]) > 0.01f) ok = false;
                }
                if (!ok) { Plugin.Log.LogInfo($"[Climb] body grab: {smr.name} on another skeleton, skipped"); continue; }
                var copy = UnityEngine.Object.Instantiate(m);
                copy.name = m.name + " (grab)";
                var bw = copy.boneWeights;
                for (int v = 0; v < bw.Length; v++)
                { bw[v].boneIndex0 = map[bw[v].boneIndex0]; bw[v].boneIndex1 = map[bw[v].boneIndex1]; bw[v].boneIndex2 = map[bw[v].boneIndex2]; bw[v].boneIndex3 = map[bw[v].boneIndex3]; }
                copy.boneWeights = bw;
                copy.bindposes = basePoses;
                var fr = smr.gameObject.AddComponent<FootGrabReference>();
                fr.ResetMesh();
                fr.replacementMesh = copy; fr.yFilter = 0f; fr.cachedCutMesh = null;
                fr.filters = Padded(baseRef.filters != null && baseRef.filters.Length > 0 ? new[] { baseRef.filters[baseRef.filters.Length - 1] } : null);
                added.Add(fr);
                list.Add(new GiantessFootGrabManager.FootGrabReferenceData(fr, new string[0]));
                Plugin.Log.LogInfo($"[Climb] body grab: + {smr.name} ({m.vertexCount} vertices)");
            }
            references = list.ToArray();
        }

        /// <summary>If the whole body cannot be set up on this outfit: put the game's own foot grab back and set up again,
        /// instead of leaving her frozen.</summary>
        [HarmonyFinalizer]
        private static System.Exception Finalizer(System.Exception __exception, GiantessFootGrabManager __instance)
        {
            if (__exception == null || retrying || saved.Count == 0) return __exception;
            Plugin.Log.LogWarning("[Climb] body grab: whole body failed (" + __exception.GetType().Name + ": " + __exception.Message + "), using the game's foot grab");
            foreach (var (f, y, rep, cut, filters) in saved) if (f != null) { f.yFilter = y; f.replacementMesh = rep; f.cachedCutMesh = cut; f.filters = filters; }
            foreach (var a in added) if (a != null) UnityEngine.Object.Destroy(a);
            saved.Clear(); added.Clear();
            retrying = true;
            try { __instance.Setup(original); }
            catch (System.Exception e) { return e; }
            finally { retrying = false; }
            return null;
        }
    }
}
