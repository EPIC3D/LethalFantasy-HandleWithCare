using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// A real dent in her soft skin under your palms (calf, thigh, butt, arms): while your hands press, her skin
    /// meshes near the hands are swapped for copies whose vertices are pushed in (normals tilted, so the light shows
    /// the hollow). Every skin mesh there takes part (her body and leg meshes meet around the butt and thighs: the
    /// seam must sink together). When you let go it eases back out and the original meshes are put back.
    /// Picking keeps using the original vertices (see <see cref="Source"/>), so the hands don't chase their own dent.
    /// </summary>
    internal static class Dent3D
    {
        private sealed class Target
        {
            public SkinnedMeshRenderer smr;
            public Mesh orig, copy;
            public Vector3[] baseV, baseN, v, n;
            public BoneWeight[] w;
            public Matrix4x4[] bind;
            public readonly List<int> cand = new List<int>();
            public List<int> touched = new List<int>(), next = new List<int>();
            public int[] mark; public int stamp;   // mark[i] == stamp: pushed in this frame
            public Transform[] bones; public Matrix4x4[] mats;
        }

        private static readonly Dictionary<Mesh, Mesh> _origOf = new Dictionary<Mesh, Mesh>();   // copy -> original
        private static readonly Dictionary<Mesh, Mesh> _copyOf = new Dictionary<Mesh, Mesh>();   // original -> copy
        private static readonly List<Target> _ts = new List<Target>();
        private static Giantess _g;
        private static float _amt, _idleSince = -1f, _candAt;
        private static readonly Vector3[] _c = new Vector3[Spots], _nrm = new Vector3[Spots]; internal const int Spots = 6;
        private static int _nc; private static readonly float[] _k = { 1f, 1f, 1f, 1f, 1f, 1f }; private static bool _quick;   // how much of the depth each spot gets; at once instead of slowly
        private static float _radius, _depth;
        internal static float Wobble;
        internal static bool Snappy;    // the dent follows at once (a flinch), not the slow sink of a palm   // -1…1: the skin under the hands ripples (her tummy growling); 0 = still
        private static bool _pressedThisFrame;

        /// <summary>How deep the dent is right now (world units): the hands sink in by this much.</summary>
        internal static float DepthNow => _ts.Count > 0 ? _applied : 0f;
        private static float _applied, _appliedNow;

        /// <summary>The mesh to read for picking: the original one while a dent copy is in place.</summary>
        internal static Mesh Source(Mesh m) => m != null && _origOf.TryGetValue(m, out var o) ? o : m;

        /// <summary>Called every frame the hands press: where (up to two palms), how wide and how deep.</summary>
        internal static void Press(Giantess g, string rendererName, Vector3 c0, Vector3 n0, Vector3 c1, Vector3 n1, float radius, float depth)
        {
            if (g == null) return;
            if (_g != g) { Release(); _g = g; }
            if (_ts.Count == 0)
            {
                // her meshes (the candidates are then only the vertices near the palms)
                foreach (var r in g.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    string n = r.name.ToLowerInvariant();
                    // everything on her near your hands sinks along – her skin, and what sits tight on it (panties,
                    // stockings…: otherwise they'd stay put and hide the dent); not her hair, face or glasses
                    if (n.Contains("hair") || n.Contains("face") || n.Contains("glass") || n.Contains("eye") || n.Contains("ear")) continue;
                    var t = Begin(r);
                    if (t != null) _ts.Add(t);
                }
                if (_ts.Count == 0) return;
                _candAt = 0f;
            }
            _c[0] = c0; _nrm[0] = n0.normalized; _c[1] = c1; _nrm[1] = n1.normalized; _nc = (c1 - c0).sqrMagnitude > 1e-10f ? 2 : 1;
            _radius = radius; _depth = depth; _k[0] = _k[1] = 1f; _quick = false;
            _pressedThisFrame = true;
        }

        /// <summary>The same for a trail of spots, each with its own share of the depth (your footprints on her).</summary>
        internal static void PressMany(Giantess g, Vector3[] at, Vector3[] n, float[] share, int count, float radius, float depth)
        {
            count = Mathf.Min(count, Spots); if (count < 1) return; Press(g, "", at[0], n[0], at[0], n[0], radius, depth); _quick = true; _nc = count;
            for (int i = 0; i < count; i++) { _c[i] = at[i]; _nrm[i] = n[i].normalized; _k[i] = share[i]; }
        }

        /// <summary>Every frame (before rendering, after the hands are placed).</summary>
        internal static void Apply()
        {
            if (_ts.Count == 0) return;
            for (int k = _ts.Count - 1; k >= 0; k--)
                if (_ts[k].smr == null || _ts[k].smr.sharedMesh != _ts[k].copy) _ts.RemoveAt(k);   // outfit changed / gone
            if (_ts.Count == 0) { _amt = 0f; _applied = 0f; return; }
            _amt = Mathf.MoveTowards(_amt, _pressedThisFrame ? 1f : 0f, Time.deltaTime * (Snappy ? 12f : _quick && _pressedThisFrame ? 8f : _pressedThisFrame ? 1.2f : 1.5f));   // sinks in gradually (~0.8 s), comes back a bit quicker
            _pressedThisFrame = false;
            if (_amt <= 0f)
            {
                _applied = 0f;
                foreach (var t in _ts)
                    if (t.touched.Count > 0) { foreach (int i in t.touched) { t.v[i] = t.baseV[i]; t.n[i] = t.baseN[i]; } t.touched.Clear(); Upload(t); }
                if (_idleSince < 0f) _idleSince = Time.time;
                if (Time.time - _idleSince > 1f) Release();   // the original meshes back
                return;
            }
            _idleSince = -1f;

            // candidate vertices near the palms (a CPU skinning pass per mesh, ~10 times a second)
            bool pick = Time.time >= _candAt;
            if (pick) _candAt = Time.time + 0.1f;
            float depth = _depth * (1f + 0.9f * Wobble) * _amt, rad = Mathf.Max(1e-5f, _radius);
            _appliedNow = 0f;   // how deep the skin really went (no visible dent: the hands don't sink either)
            foreach (var t in _ts)
            {
                var bones = t.bones;
                if (bones == null || bones.Length != t.bind.Length) continue;
                if (pick)
                {
                    t.cand.Clear();
                    MeshPick.VertsNear(t.smr, _c, _nc, rad * 1.2f, t.cand);
                }
                if (t.cand.Count == 0 && t.touched.Count == 0) continue;
                var mats = t.mats;
                for (int b = 0; b < bones.Length; b++) mats[b] = bones[b] != null ? bones[b].localToWorldMatrix * t.bind[b] : Matrix4x4.identity;
                var now = t.next; now.Clear(); t.stamp++;
                foreach (int i in t.cand)
                {
                    var bw = t.w[i];
                    Matrix4x4 m = default; m.m33 = 1f;
                    Blend(ref m, ref mats[bw.boneIndex0], bw.weight0);
                    if (bw.weight1 > 0f) Blend(ref m, ref mats[bw.boneIndex1], bw.weight1);
                    if (bw.weight2 > 0f) Blend(ref m, ref mats[bw.boneIndex2], bw.weight2);
                    if (bw.weight3 > 0f) Blend(ref m, ref mats[bw.boneIndex3], bw.weight3);
                    Vector3 wp = m.MultiplyPoint3x4(t.baseV[i]);
                    Vector3 wn = m.MultiplyVector(t.baseN[i]).normalized;
                    Vector3 push = Vector3.zero, tilt = Vector3.zero;
                    for (int k = 0; k < _nc; k++)
                    {
                        Vector3 rel = wp - _c[k];
                        if (Mathf.Abs(Vector3.Dot(rel, _nrm[k])) > rad) continue;   // the other side of her leg
                        if (Vector3.Dot(wn, _nrm[k]) < -0.2f) continue;              // facing away (the far side, an inner fold)
                        Vector3 lat = Vector3.ProjectOnPlane(rel, _nrm[k]);
                        float s = lat.magnitude / rad;
                        if (s >= 1f) continue;
                        // flat and full depth right under the palm, then easing out to the rim
                        const float core = 0.4f;
                        float u = Mathf.Clamp01((s - core) / (1f - core));
                        float q = 1f - u * u, f = q * q;
                        float slope = s > core ? 4f * u * q / (1f - core) * depth * _k[k] / rad : 0f;   // its wall's steepness
                        push += -_nrm[k] * depth * _k[k] * f;
                        if (s > 1e-4f) tilt += -lat / lat.magnitude * slope;           // the wall faces the middle
                    }
                    if (push.sqrMagnitude < 1e-14f) continue;
                    // two palms side by side: their dents overlap – not twice as deep there
                    float maxD = depth;
                    if (push.magnitude > maxD) push = push.normalized * maxD;
                    _appliedNow = Mathf.Max(_appliedNow, push.magnitude);
                    var inv = m.inverse;
                    t.v[i] = t.baseV[i] + inv.MultiplyVector(push);
                    t.n[i] = inv.MultiplyVector((wn + tilt * (_quick ? 2.5f : 1.5f)).normalized).normalized;
                    now.Add(i); t.mark[i] = t.stamp;
                }
                foreach (int i in t.touched) if (t.mark[i] != t.stamp) { t.v[i] = t.baseV[i]; t.n[i] = t.baseN[i]; }
                bool changed = now.Count > 0 || t.touched.Count > 0;
                t.next = t.touched; t.touched = now;
                if (changed) Upload(t);
            }
            _applied = _appliedNow;
        }

        private static void Blend(ref Matrix4x4 m, ref Matrix4x4 a, float w)
        {
            m.m00 += a.m00 * w; m.m01 += a.m01 * w; m.m02 += a.m02 * w; m.m03 += a.m03 * w;
            m.m10 += a.m10 * w; m.m11 += a.m11 * w; m.m12 += a.m12 * w; m.m13 += a.m13 * w;
            m.m20 += a.m20 * w; m.m21 += a.m21 * w; m.m22 += a.m22 * w; m.m23 += a.m23 * w;
        }

        /// <summary>The moved vertices to the GPU, without checks and new bounds (she is drawn with the renderer's own).</summary>
        private static void Upload(Target t)
        {
            const UnityEngine.Rendering.MeshUpdateFlags quick = UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds | UnityEngine.Rendering.MeshUpdateFlags.DontValidateIndices;
            t.copy.SetVertices(t.v, 0, t.v.Length, quick);
            t.copy.SetNormals(t.n, 0, t.n.Length, quick);
        }

        private static Target Begin(SkinnedMeshRenderer smr)
        {
            var orig = Source(smr.sharedMesh);
            if (orig == null || !orig.isReadable) return null;
            if (smr.GetComponent<MagicaCloth2.MagicaCloth>() != null) return null;   // a cloth-simulated mesh: leave it alone
            if (!_copyOf.TryGetValue(orig, out var copy) || copy == null)
            {
                copy = Object.Instantiate(orig);
                copy.name = orig.name + " (dent)";
                copy.MarkDynamic();
                _copyOf[orig] = copy; _origOf[copy] = orig;
            }
            var t = new Target { smr = smr, orig = orig, copy = copy };
            t.baseV = orig.vertices; t.baseN = orig.normals;
            if (t.baseN == null || t.baseN.Length != t.baseV.Length) return null;
            t.w = orig.boneWeights; t.bind = orig.bindposes;
            if (t.w == null || t.w.Length != t.baseV.Length) return null;
            t.bones = smr.bones; t.mats = new Matrix4x4[t.bones.Length]; t.mark = new int[t.baseV.Length];
            t.v = (Vector3[])t.baseV.Clone(); t.n = (Vector3[])t.baseN.Clone();
            copy.vertices = t.v; copy.normals = t.n;
            smr.sharedMesh = copy;
            Plugin.Log?.LogInfo($"[Dent] on {smr.name} ({t.baseV.Length} vertices)");
            return t;
        }

        /// <summary>Put the original meshes back.</summary>
        /// <summary>Copies of meshes from a scene that is gone: destroy them and forget both sides.</summary>
        internal static void ForgetDead()
        {
            var dead = new List<Mesh>();
            foreach (var kv in _copyOf) if (kv.Key == null) dead.Add(kv.Key);
            foreach (var o in dead) { var c = _copyOf[o]; _copyOf.Remove(o); if (c != null) { _origOf.Remove(c); Object.Destroy(c); } }
            var deadC = new List<Mesh>();
            foreach (var c in _origOf.Keys) if (c == null) deadC.Add(c);
            foreach (var c in deadC) _origOf.Remove(c);
        }

        internal static void Release()
        {
            foreach (var t in _ts)
                try { if (t.smr != null && t.smr.sharedMesh == t.copy) t.smr.sharedMesh = t.orig; } catch { }
            _ts.Clear(); _amt = 0f; _g = null;
        }
    }
}
