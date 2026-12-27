using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    /// <summary>What part of the character a click hit.</summary>
    internal enum BodyPart { None, Face, Head, BreastLeft, BreastRight, Foot, Tummy, ButtLeft, ButtRight, Leg, Eye, Mouth, Glasses, Arm }

    /// <summary>
    /// Uses the character's own 3D model as the hitbox: on a click the skinned meshes are baked in
    /// their current pose, the mouse ray is tested against their triangles, and the bones that move
    /// the hit triangle tell which body part it is. Works in every camera view and pose.
    /// </summary>
    internal static class MeshPick
    {
        internal struct Hit
        {
            public BodyPart part;
            public float distance;
            public Vector3 point;
            public string bone, renderer;
            public Vector3 normal;   // surface direction at the hit, facing the camera
        }

        private static readonly List<Vector3> _verts = new List<Vector3>();

        // Mesh data read once per mesh (it never changes): vertices, bind poses, weights, triangles.
        private sealed class MeshData { public Vector3[] local; public Matrix4x4[] bind; public BoneWeight[] w; public int[][] tris; public bool readable; private SkinChunks _c; public SkinChunks chunks => _c ?? (readable ? _c = new SkinChunks(local, w, bind, tris) : null); }   // (chunks: only when a pick needs them)
        private static readonly Dictionary<Mesh, MeshData> _meshData = new Dictionary<Mesh, MeshData>();
        private static readonly Dictionary<SkinnedMeshRenderer, Transform[]> _bonesOf = new Dictionary<SkinnedMeshRenderer, Transform[]>();
        private static readonly Dictionary<Giantess, SkinnedMeshRenderer[]> _smrsOf = new Dictionary<Giantess, SkinnedMeshRenderer[]>();
        private static Matrix4x4[] _mats = new Matrix4x4[0];

        private static MeshData DataOf(Mesh mesh)
        {
            if (_meshData.TryGetValue(mesh, out var d)) return d;
            d = new MeshData { readable = mesh.isReadable };
            if (d.readable)
            {
                d.local = mesh.vertices; d.bind = mesh.bindposes; d.w = mesh.boneWeights;
                d.tris = new int[mesh.subMeshCount][];
                for (int sub = 0; sub < mesh.subMeshCount; sub++) d.tris[sub] = mesh.GetTriangles(sub);
            }
            _meshData[mesh] = d;
            return d;
        }

        /// <summary>Reads a mesh ahead of the first pick on it. False: known already.</summary>
        internal static bool Warm(SkinnedMeshRenderer smr)
        {
            var m = Dent3D.Source(smr.sharedMesh); if (_meshData.ContainsKey(m)) return false;
            BonesOf(smr); return DataOf(m).chunks != null;
        }

        private static Transform[] BonesOf(SkinnedMeshRenderer smr)
        {
            if (!_bonesOf.TryGetValue(smr, out var b) || b == null) _bonesOf[smr] = b = smr.bones;
            return b;
        }

        /// <summary>All her skinned meshes (inactive ones too: outfit changes switch them on and off), found once.</summary>
        internal static SkinnedMeshRenderer[] SkinnedOf(Giantess g)
        {
            if (!_smrsOf.TryGetValue(g, out var a) || System.Array.Exists(a, r => r == null))
                _smrsOf[g] = a = g.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            return a;
        }

        /// <summary>Her outfit changed: meshes, bones and eyes are looked up again.</summary>
        internal static void ForgetOutfit()
        {
            _smrsOf.Clear(); _bonesOf.Clear(); _eyesOf.Clear(); _eyesAt.Clear(); _mouthBone.Clear();
            // meshes of a scene that is gone (Unity's == null on destroyed objects): drop their cached data
            var dead = new List<Mesh>();
            foreach (var m in _meshData.Keys) if (m == null) dead.Add(m);
            foreach (var m in dead) _meshData.Remove(m);
        }

        internal static string LastDiag = "";
        internal static bool Diag;   // the debug log is on: keep the diagnostics
        internal static float BreastShare = 0.3f;   // breast bones must move the spot at least this much

        /// <summary>The triangle's normal, turned toward the camera (winding doesn't matter).</summary>
        private static Vector3 FacingNormal(Ray ray, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 n = Vector3.Cross(b - a, c - a).normalized;
            return Vector3.Dot(n, ray.direction) > 0f ? -n : n;
        }

        /// <summary>Set by the runner: puts the swell's size on the bones for the pick (it is otherwise only there while she renders).</summary>
        internal static System.Func<Giantess, string, Vector3, bool> ClothTummy;   // clothes with no body part of their own that count as her tummy (in her lap)
        internal static bool SkinOnly;   // for one pick: look through her clothes
        internal static System.Func<bool> BeforePick;
        internal static System.Action AfterPick;

        internal static System.Func<Giantess, Hit, bool> Allow;   // a veto on hits (e.g. in her cleavage only her chest is in reach)
        internal static bool Pick(Giantess g, Ray ray, out Hit hit)
        {
            long t0 = Perf.Now();
            bool shaped = BeforePick != null && BeforePick();
            try { return PickNow(g, ray, out hit) && (Allow == null || Allow(g, hit)); }
            finally { if (shaped) AfterPick?.Invoke(); Perf.Add("pick", t0); }
        }

        private static bool PickNow(Giantess g, Ray ray, out Hit hit)
        {
            int nSmr = 0, nBounds = 0, nTris = 0;
            var names = Diag ? new System.Text.StringBuilder() : null;   // (the names list only for the debug log)
            hit = default;
            hit.distance = float.MaxValue;
            if (g == null) return false;
            var anim = g.animator;
            bool glassesOn = HasGlasses(g);
            CastStart(1);
            foreach (var smr in SkinnedOf(g))
            {
                if (smr == null || !smr.enabled || !smr.gameObject.activeInHierarchy || smr.sharedMesh == null) continue;
                if (!glassesOn && smr.name.IndexOf("glasses", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;   // taken off in her outfit: not there
                if (SkinOnly && smr.name.IndexOf("naked", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                nSmr++;
                bool inBounds = smr.bounds.IntersectRay(ray);   // diagnostics only: bounds can be stale
                if (inBounds) nBounds++;
                names?.Append(smr.name).Append(inBounds ? "+ " : "- ");

                // Skinned by ourselves from the bones' current pose (exact world positions, independent of how the
                // character is scaled); only the patches near the ray (SkinChunks).
                _ray1[0] = ray;
                CastMesh(smr, _ray1, 1);
            }
            if (_castSmr.Length > 0 && _castSmr[0] != null)
            {   // what it is: only for the nearest hit
                var smr = _castSmr[0]; var tri = _castTri[0];
                hit.distance = _castBest[0];
                hit.point = ray.GetPoint(hit.distance);
                hit.normal = FacingNormal(ray, _castA[0], _castB[0], _castC[0]);
                hit.renderer = smr.name;
                var w = BoneWeightsOf(smr, tri.a, tri.b, tri.c);
                var bone = Dominant(w);
                hit.bone = Describe(w);
                hit.part = smr.name.ToLowerInvariant().Contains("glasses") ? BodyPart.Glasses : BreastFrom(g, w);
                if (hit.part == BodyPart.None) hit.part = ButtFrom(g, w);
                if (hit.part == BodyPart.None) hit.part = ButtUnderSkirt(g, anim, bone, hit.point);
                if (hit.part == BodyPart.None) hit.part = Classify(g, anim, bone, hit.point);
                if (hit.part == BodyPart.None && ClothTummy != null && ClothTummy(g, smr.name, hit.point)) hit.part = BodyPart.Tummy;
                hit.part = HairIsHead(smr.name, hit.part);
            }
            _mfs.Clear(); g.GetComponentsInChildren(_mfs);
            foreach (var mf in _mfs)
            {
                var mr = mf != null ? mf.GetComponent<MeshRenderer>() : null;
                if (mr == null || !mr.enabled || !mf.gameObject.activeInHierarchy || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                nSmr++;
                bool inBounds = mr.bounds.IntersectRay(ray);
                names?.Append(mf.name).Append(inBounds ? "+ " : "- ");
                if (!inBounds) continue;   // (a rigid mesh: its bounds are exact)
                nBounds++;
                var m2 = mf.transform.localToWorldMatrix;
                var md = DataOf(mf.sharedMesh); var _verts = md.local;
                for (int sub = 0; sub < mf.sharedMesh.subMeshCount; sub++)
                {
                    var tris = md.tris[sub];
                    for (int i = 0; i < tris.Length; i += 3)
                    {
                        nTris++;
                        Vector3 ma = m2.MultiplyPoint3x4(_verts[tris[i]]), mb = m2.MultiplyPoint3x4(_verts[tris[i + 1]]), mc = m2.MultiplyPoint3x4(_verts[tris[i + 2]]);
                        if (RayTriangle(ray, ma, mb, mc, out float t) && t < hit.distance)
                        {
                            hit.distance = t;
                            hit.point = ray.GetPoint(t);
                            hit.normal = FacingNormal(ray, ma, mb, mc);
                            hit.renderer = mf.name;
                            hit.bone = mf.transform.parent != null ? mf.transform.parent.name : mf.name;
                            hit.part = Classify(g, anim, mf.transform, hit.point);
                        }
                    }
                }
            }
            if (Diag) LastDiag = $"renderers={nSmr} boundsHit={nBounds} triangles={nTris} [{names}]";
            return hit.distance < float.MaxValue;
        }

        /// <summary>
        /// Several rays against her skinned meshes with one skinning pass (the costly part): hits[i] for rays[i].
        /// Only skinned meshes; the body part is classified as in Pick.
        /// </summary>
        internal static void PickMany(Giantess g, Ray[] rays, Hit[] hits, bool[] ok)
        {
            long t0 = Perf.Now();
            bool shaped = BeforePick != null && BeforePick();
            try { PickManyNow(g, rays, hits, ok); }
            finally { if (shaped) AfterPick?.Invoke(); Perf.Add("pickmany", t0); }
        }

        private static void PickManyNow(Giantess g, Ray[] rays, Hit[] hits, bool[] ok)
        {
            for (int r = 0; r < rays.Length; r++) { hits[r] = default; hits[r].distance = float.MaxValue; ok[r] = false; }
            if (g == null) return;
            var anim = g.animator;
            bool glassesOn = HasGlasses(g);
            CastStart(rays.Length);
            foreach (var smr in SkinnedOf(g))
            {
                if (smr == null || !smr.enabled || !smr.gameObject.activeInHierarchy || smr.sharedMesh == null) continue;
                if (!glassesOn && smr.name.IndexOf("glasses", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;   // taken off in her outfit: not there
                bool any = false;
                foreach (var ray in rays) if (smr.bounds.IntersectRay(ray)) { any = true; break; }
                if (!any) continue;
                CastMesh(smr, rays, rays.Length);
            }
            for (int r = 0; r < rays.Length; r++)
            {
                var smr = _castSmr[r]; if (smr == null) continue;
                var tri = _castTri[r];
                hits[r].distance = _castBest[r];
                hits[r].point = rays[r].GetPoint(_castBest[r]);
                hits[r].normal = FacingNormal(rays[r], _castA[r], _castB[r], _castC[r]);
                hits[r].renderer = smr.name;
                var w = BoneWeightsOf(smr, tri.a, tri.b, tri.c);
                var bone = Dominant(w);
                hits[r].bone = null;
                hits[r].part = smr.name.ToLowerInvariant().Contains("glasses") ? BodyPart.Glasses : BreastFrom(g, w);
                if (hits[r].part == BodyPart.None) hits[r].part = ButtFrom(g, w);
                if (hits[r].part == BodyPart.None) hits[r].part = Classify(g, anim, bone, hits[r].point);
                if (hits[r].part == BodyPart.None && ClothTummy != null && ClothTummy(g, smr.name, hits[r].point)) hits[r].part = BodyPart.Tummy;
                hits[r].part = HairIsHead(smr.name, hits[r].part);
                ok[r] = true;
            }
        }

        // ---- the rays against one mesh after the other; per ray the nearest hit so far
        private static readonly Ray[] _ray1 = new Ray[1];
        private static readonly List<MeshFilter> _mfs = new List<MeshFilter>();
        private static float[] _castBest = new float[0]; private static bool[] _castNew = new bool[0];
        private static SkinnedMeshRenderer[] _castSmr = new SkinnedMeshRenderer[0];
        private static (int a, int b, int c)[] _castTri = new (int, int, int)[0];
        private static Vector3[] _castA = new Vector3[0], _castB = new Vector3[0], _castC = new Vector3[0];

        private static void CastStart(int n)
        {
            if (_castBest.Length < n)
            {
                _castBest = new float[n]; _castNew = new bool[n]; _castSmr = new SkinnedMeshRenderer[n]; _castTri = new (int, int, int)[n];
                _castA = new Vector3[n]; _castB = new Vector3[n]; _castC = new Vector3[n];
            }
            for (int r = 0; r < n; r++) { _castBest[r] = float.MaxValue; _castSmr[r] = null; }
        }

        private static void CastMesh(SkinnedMeshRenderer smr, Ray[] rays, int n)
        {
            var d = DataOf(Dent3D.Source(smr.sharedMesh));   // under a dent: the undented skin
            if (!d.readable) return;
            var bones = BonesOf(smr);
            for (int r = 0; r < n; r++) _castNew[r] = false;
            bool patches = d.chunks != null && d.chunks.Ok && bones.Length == d.bind.Length;
            if (patches) { d.chunks.Begin(bones); d.chunks.Cast(rays, n, _castBest, _castTri, _castNew); }
            else if (SkinToWorld(smr, _verts))
                foreach (var tris in d.tris)
                    for (int i = 0; i < tris.Length; i += 3)
                        for (int r = 0; r < n; r++)
                            if (SkinChunks.RayTriangle(rays[r].origin, rays[r].direction, _verts[tris[i]], _verts[tris[i + 1]], _verts[tris[i + 2]], out float t) && t < _castBest[r])
                            { _castBest[r] = t; _castTri[r] = (tris[i], tris[i + 1], tris[i + 2]); _castNew[r] = true; }
            for (int r = 0; r < n; r++)
            {
                if (!_castNew[r]) continue;
                var tr = _castTri[r]; _castSmr[r] = smr;
                _castA[r] = patches ? d.chunks.At(tr.a) : _verts[tr.a]; _castB[r] = patches ? d.chunks.At(tr.b) : _verts[tr.b]; _castC[r] = patches ? d.chunks.At(tr.c) : _verts[tr.c];
            }
        }

        /// <summary>The vertices of her mesh (as posed now) within reach of any of the first n points.</summary>
        internal static void VertsNear(SkinnedMeshRenderer smr, Vector3[] at, int n, float reach, List<int> into)
        {
            var d = DataOf(Dent3D.Source(smr.sharedMesh));
            if (!d.readable) return;
            var bones = BonesOf(smr);
            if (d.chunks != null && d.chunks.Ok && bones.Length == d.bind.Length) { d.chunks.Begin(bones); d.chunks.Near(at, n, reach, into); return; }
            if (!SkinToWorld(smr, _verts)) return;
            for (int i = 0; i < _verts.Count; i++)
                for (int k = 0; k < n; k++) if ((_verts[i] - at[k]).sqrMagnitude < reach * reach) { into.Add(i); break; }
        }

        /// <summary>Linear blend skinning of the mesh's rest pose with the current bone transforms.</summary>
        internal static bool SkinToWorld(SkinnedMeshRenderer smr, List<Vector3> world)
        {
            var d = DataOf(Dent3D.Source(smr.sharedMesh));   // under a dent: the undented skin
            if (!d.readable) return false;
            var bones = BonesOf(smr);
            var local = d.local; var wts = d.w;
            world.Clear();
            if (wts.Length != local.Length || bones.Length == 0 || d.bind.Length != bones.Length)
            {
                var m = smr.transform.localToWorldMatrix;   // not skinned: plain transform
                foreach (var v in local) world.Add(m.MultiplyPoint3x4(v));
                return true;
            }
            if (_mats.Length < bones.Length) _mats = new Matrix4x4[bones.Length];
            var mats = _mats;
            for (int i = 0; i < bones.Length; i++)
                mats[i] = bones[i] != null ? bones[i].localToWorldMatrix * d.bind[i] : Matrix4x4.identity;
            for (int i = 0; i < local.Length; i++)
            {
                var w = wts[i]; var v = local[i];
                Vector3 p = mats[w.boneIndex0].MultiplyPoint3x4(v) * w.weight0;
                if (w.weight1 > 0f) p += mats[w.boneIndex1].MultiplyPoint3x4(v) * w.weight1;
                if (w.weight2 > 0f) p += mats[w.boneIndex2].MultiplyPoint3x4(v) * w.weight2;
                if (w.weight3 > 0f) p += mats[w.boneIndex3].MultiplyPoint3x4(v) * w.weight3;
                world.Add(p);
            }
            return true;
        }

        /// <summary>A chosen part of her skin (every third vertex or so), to find out how low it reaches as posed now.</summary>
        internal sealed class SkinPart { public readonly List<(SkinnedMeshRenderer smr, int[] at, int[] bones)> of = new List<(SkinnedMeshRenderer, int[], int[])>(); }   // bones: the ones these vertices hang on

        /// <summary>The vertices whose strongest bone is one of the wanted ones, on the wanted meshes.</summary>
        internal static SkinPart PartOf(Giantess g, System.Func<string, bool> mesh, System.Func<Transform, bool> bone)
        {
            var part = new SkinPart();
            foreach (var smr in SkinnedOf(g))
            {
                if (smr.sharedMesh == null || !mesh(smr.name.ToLowerInvariant())) continue;
                var d = DataOf(Dent3D.Source(smr.sharedMesh)); var bones = BonesOf(smr);
                if (!d.readable || bones.Length == 0 || d.w.Length != d.local.Length || d.bind.Length != bones.Length) continue;
                var ok = new bool[bones.Length]; bool any = false;
                for (int i = 0; i < bones.Length; i++) any |= ok[i] = bones[i] != null && bone(bones[i]);
                if (!any) continue;
                var at = new List<int>(); int n = 0;
                for (int i = 0; i < d.w.Length; i++) if (d.w[i].weight0 > 0.5f && ok[d.w[i].boneIndex0] && n++ % 3 == 0) at.Add(i);
                if (at.Count == 0) continue; var use = new HashSet<int>();
                foreach (int i in at) { var w = d.w[i]; use.Add(w.boneIndex0); if (w.weight1 > 0f) use.Add(w.boneIndex1); if (w.weight2 > 0f) use.Add(w.boneIndex2); if (w.weight3 > 0f) use.Add(w.boneIndex3); }
                var list = new int[use.Count]; use.CopyTo(list); part.of.Add((smr, at.ToArray(), list));
            }
            return part;
        }

        /// <summary>The height of its lowest visible point; false: nothing of it is to be seen.</summary>
        internal static bool LowestOf(SkinPart part, out float y)
        {
            y = float.MaxValue;
            foreach (var (smr, at, use) in part.of)
            {
                if (smr == null || !smr.enabled || !smr.gameObject.activeInHierarchy || smr.sharedMesh == null) continue;
                var d = DataOf(Dent3D.Source(smr.sharedMesh)); var bones = BonesOf(smr); if (d.bind.Length != bones.Length || d.w.Length != d.local.Length) continue;
                if (_mats.Length < bones.Length) _mats = new Matrix4x4[bones.Length];
                foreach (int i in use) if (i < bones.Length) _mats[i] = bones[i] != null ? bones[i].localToWorldMatrix * d.bind[i] : Matrix4x4.identity;
                foreach (int i in at)
                {
                    if (i >= d.local.Length) break; var w = d.w[i]; var v = d.local[i];
                    float h = _mats[w.boneIndex0].MultiplyPoint3x4(v).y * w.weight0;
                    if (w.weight1 > 0f) h += _mats[w.boneIndex1].MultiplyPoint3x4(v).y * w.weight1;
                    if (w.weight2 > 0f) h += _mats[w.boneIndex2].MultiplyPoint3x4(v).y * w.weight2;
                    if (w.weight3 > 0f) h += _mats[w.boneIndex3].MultiplyPoint3x4(v).y * w.weight3;
                    if (h < y) y = h;
                }
            }
            return y < float.MaxValue;
        }

        private static Dictionary<Transform, float> BoneWeightsOf(SkinnedMeshRenderer smr, int v0, int v1, int v2)
        {
            var result = new Dictionary<Transform, float>();
            var dd = DataOf(Dent3D.Source(smr.sharedMesh));
            var wts = dd.readable ? dd.w : new BoneWeight[0];
            var bones = BonesOf(smr);
            if (wts.Length == 0) { if (smr.rootBone != null) result[smr.rootBone] = 1f; return result; }
            var sum = new Dictionary<int, float>();
            foreach (int v in new[] { v0, v1, v2 })
            {
                var w = wts[v];
                Add(sum, w.boneIndex0, w.weight0); Add(sum, w.boneIndex1, w.weight1);
                Add(sum, w.boneIndex2, w.weight2); Add(sum, w.boneIndex3, w.weight3);
            }
            foreach (var kv in sum)
                if (kv.Key >= 0 && kv.Key < bones.Length && bones[kv.Key] != null)
                    result[bones[kv.Key]] = kv.Value / 3f;
            return result;
        }

        private static Transform Dominant(Dictionary<Transform, float> w)
        {
            Transform best = null; float bw = -1f;
            foreach (var kv in w) if (kv.Value > bw) { bw = kv.Value; best = kv.Key; }
            return best;
        }

        private static string Describe(Dictionary<Transform, float> w)
        {
            var parts = new List<string>();
            foreach (var kv in w) parts.Add($"{kv.Key.name}:{kv.Value:F2}");
            parts.Sort((x, y) => -float.Parse(x.Substring(x.LastIndexOf(':') + 1)).CompareTo(float.Parse(y.Substring(y.LastIndexOf(':') + 1))));
            return string.Join(" ", parts.GetRange(0, Mathf.Min(3, parts.Count)));
        }

        /// <summary>Breast if a breast-physics bone moves this spot noticeably (the spine usually dominates).</summary>
        private static BodyPart BreastFrom(Giantess g, Dictionary<Transform, float> w)
        {
            var outfit = g.variation?.currentOutfitVariation;
            if (outfit == null) return BodyPart.None;
            var lRoots = Roots(outfit.Breast_L); var rRoots = Roots(outfit.Breast_R);
            float l = 0f, r = 0f;
            foreach (var kv in w)
            {
                if (Under(kv.Key, lRoots)) l += kv.Value;
                else if (Under(kv.Key, rRoots)) r += kv.Value;
            }
            if (Mathf.Max(l, r) < BreastShare) return BodyPart.None;
            return l >= r ? BodyPart.BreastLeft : BodyPart.BreastRight;
        }

        private static void Add(Dictionary<int, float> d, int i, float w)
        {
            if (w <= 0f) return;
            d.TryGetValue(i, out float v); d[i] = v + w;
        }

        /// <summary>The back and sides of her hair are her head (a headpat), even where the rig weights it all to the head bone
        /// and it hangs below her eye line (seen from below, standing). Fringe in front of the face stays face.</summary>
        private static BodyPart HairIsHead(string mesh, BodyPart part)
        {
            if (part != BodyPart.Face && part != BodyPart.Eye && part != BodyPart.Mouth) return part;
            string n = (mesh ?? "").ToLowerInvariant();
            return n.Contains("hair") && (n.Contains("back") || n.Contains("side")) ? BodyPart.Head : part;
        }

        private static BodyPart Classify(Giantess g, Animator anim, Transform bone, Vector3 point)
        {
            if (bone == null || anim == null || !anim.isHuman) return BodyPart.None;

            // Breasts: the bones driven by the outfit's breast cloth physics.
            var outfit = g.variation?.currentOutfitVariation;
            if (outfit != null)
            {
                if (Under(bone, Roots(outfit.Breast_L))) return BodyPart.BreastLeft;
                if (Under(bone, Roots(outfit.Breast_R))) return BodyPart.BreastRight;
            }
            string n = bone.name.ToLowerInvariant();
            if (n.Contains("breast") || n.Contains("boob") || n.Contains("oppai") || n.Contains("bust"))
                return n.Contains("_r") || n.EndsWith("r", System.StringComparison.Ordinal) || n.Contains("right") ? BodyPart.BreastRight : BodyPart.BreastLeft;

            var head = anim.GetBoneTransform(HumanBodyBones.Head);
            if (head != null && (bone == head || bone.IsChildOf(head)))
            {
                // Face below the eyes, headpat above them (hair, top of the head).
                // "Up" from the neck to the head bone: the same for every rig (bone axes differ per model).
                var neck = anim.GetBoneTransform(HumanBodyBones.Neck);
                Vector3 up = neck != null && (head.position - neck.position).sqrMagnitude > 1e-8f ? (head.position - neck.position).normalized : head.up;
                float h = Vector3.Dot(point - head.position, up);
                // Eye level: the game's eye objects (or eye bones); the forehead goes up to about
                // the same distance again above the eyes as the mouth is below them.
                Vector3? eyePos = null;
                var eyes = Eyes(g);
                if (eyes.Length > 0) { Vector3 sum = Vector3.zero; foreach (var e in eyes) sum += e.transform.position; eyePos = sum / eyes.Length; }
                else { var eb = anim.GetBoneTransform(HumanBodyBones.LeftEye); if (eb != null) eyePos = eb.position; }
                float eyeH = eyePos.HasValue ? Vector3.Dot(eyePos.Value - head.position, up) : 0f;
                float mouthH = MouthPoint(g, out var mp) ? Vector3.Dot(mp - head.position, up) : eyeH * 0.5f;
                float faceTop = eyeH + Mathf.Max(0f, eyeH - mouthH) * 0.6f;
                bool hair = bone != head;
                // Hair above the eyes and skin above the forehead line: headpat.
                if (hair ? h > eyeH : h > faceTop) return BodyPart.Head;
                // Below the eyes: the face itself, or hair in front of it (closer to the camera than
                // the head bone). Hair hanging behind/at the back is not the face.
                if (bone == head) return FaceDetail(g, point);
                var cam = Camera.main;
                if (cam != null && (point - cam.transform.position).sqrMagnitude < (head.position - cam.transform.position).sqrMagnitude)
                    return FaceDetail(g, point);
                return BodyPart.None;
            }

            foreach (var hb in new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftToes, HumanBodyBones.RightToes })
            {
                var t = anim.GetBoneTransform(hb);
                if (t != null && (bone == t || bone.IsChildOf(t))) return BodyPart.Foot;
            }
            foreach (var hb in new[] { HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg })
            {
                var t = anim.GetBoneTransform(hb);
                if (t != null && (bone == t || bone.IsChildOf(t))) return BodyPart.Leg;
            }
            // Helper bones of the rig (e.g. "leg_stretch", "thigh_twist") also belong to the leg.
            string bn = bone.name.ToLowerInvariant();
            if (bn.Contains("leg") || bn.Contains("thigh") || bn.Contains("knee") || bn.Contains("calf") || bn.Contains("shin"))
                return BodyPart.Leg;

            // Arms: shoulder, upper arm, forearm, hand (and the rig's helper bones there).
            foreach (var hb in new[] { HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightHand })
            {
                var t = anim.GetBoneTransform(hb);
                if (t != null && (bone == t || bone.IsChildOf(t))) return BodyPart.Arm;
            }
            if (bn.Contains("shoulder") || bn.Contains("elbow") || bn.Contains("forearm") || bn.Contains("upperarm") || bn.Contains("wrist") || bn.StartsWith("arm", System.StringComparison.Ordinal) || bn.Contains("_arm") || bn.Contains(".arm"))
                return BodyPart.Arm;

            // Tummy: the front of the hips / lower spine (the part facing the camera).
            foreach (var hb in new[] { HumanBodyBones.Hips, HumanBodyBones.Spine })
            {
                var t = anim.GetBoneTransform(hb);
                if (t == null || bone != t) continue;
                var cam = Camera.main;
                if (cam == null || (point - cam.transform.position).sqrMagnitude < (t.position - cam.transform.position).sqrMagnitude)
                    return BodyPart.Tummy;
            }
            return BodyPart.None;
        }

        /// <summary>Butt if the outfit's butt-physics bones move this spot noticeably (Twins).</summary>
        private static BodyPart ButtFrom(Giantess g, Dictionary<Transform, float> w)
        {
            var outfit = g.variation?.currentOutfitVariation;
            if (outfit == null) return BodyPart.None;
            var lRoots = RootsOf(outfit.ButtPhysics_L); var rRoots = RootsOf(outfit.ButtPhysics_R);
            if (lRoots.Count == 0 && rRoots.Count == 0) return BodyPart.None;
            float l = 0f, r = 0f;
            foreach (var kv in w)
            {
                if (Under(kv.Key, lRoots)) l += kv.Value;
                else if (Under(kv.Key, rRoots)) r += kv.Value;
            }
            if (Mathf.Max(l, r) < BreastShare) return BodyPart.None;
            return l >= r ? BodyPart.ButtLeft : BodyPart.ButtRight;
        }

        /// <summary>
        /// The Twins' butt is covered by the coat/skirt (moved by "kilt" bones): a skirt hit behind
        /// the hips, around hip height, counts as the butt (only for outfits with butt physics).
        /// </summary>
        private static BodyPart ButtUnderSkirt(Giantess g, Animator anim, Transform bone, Vector3 point)
        {
            if (bone == null || anim == null || !anim.isHuman) return BodyPart.None;
            var outfit = g.variation?.currentOutfitVariation;
            if (outfit == null || (RootsOf(outfit.ButtPhysics_L).Count == 0 && RootsOf(outfit.ButtPhysics_R).Count == 0)) return BodyPart.None;
            string n = bone.name.ToLowerInvariant();
            if (!(n.Contains("kilt") || n.Contains("skirt") || n.Contains("coat"))) return BodyPart.None;
            var hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            var spine = anim.GetBoneTransform(HumanBodyBones.Spine);
            var lLeg = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            var rLeg = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            if (hips == null || lLeg == null || rLeg == null) return BodyPart.None;
            Vector3 root = anim.transform.position;
            Vector3 fwd = anim.transform.forward, up = anim.transform.up;
            // Behind the body?
            if (Vector3.Dot(point - hips.position, fwd) > 0f) return BodyPart.None;
            // Height band: from a bit below the upper-leg joints up to the lower spine.
            float hp = Vector3.Dot(point - root, up);
            float top = Vector3.Dot((spine != null ? spine.position : hips.position) - root, up);
            float hipH = Vector3.Dot(lLeg.position - root, up);
            float span = Mathf.Max(0.01f, top - hipH);
            if (hp < hipH - span * 1.2f || hp > top + span * 0.3f) return BodyPart.None;
            // Her left or right: closer to which upper-leg joint.
            return (point - lLeg.position).sqrMagnitude <= (point - rLeg.position).sqrMagnitude ? BodyPart.ButtLeft : BodyPart.ButtRight;
        }

        internal static List<Transform> RootsOf(MagicaCloth2.MagicaCloth[] cloths)
        {
            var list = new List<Transform>();
            if (cloths != null) foreach (var c in cloths) list.AddRange(Roots(c));
            return list;
        }

        /// <summary>Eye or mouth if the face hit is close to them (sized by the distance between the eyes).</summary>
        internal static bool LogFace;

        private static readonly Dictionary<Giantess, Vector3> _mouthLocal = new Dictionary<Giantess, Vector3>();
        private static readonly Dictionary<Giantess, Transform> _mouthBone = new Dictionary<Giantess, Transform>();

        // Her lips, from her face mesh itself: the vertices her mouth-open shape moves only a little are the lips' rim
        // (the corners and edges, on the lip line); their middle is the mouth. Kept on the bone that carries them.
        private static readonly Dictionary<Giantess, (Transform bone, Vector3 local)> _lips = new Dictionary<Giantess, (Transform, Vector3)>();
        private static readonly HashSet<Giantess> _lipsLogged = new HashSet<Giantess>();
        private static bool LipPoint(Giantess g, out Vector3 p)
        {
            p = default;
            if (!_lips.TryGetValue(g, out var lp))
            {
                lp = (null, Vector3.zero);
                try
                {
                    foreach (var r in g.GetComponentsInChildren<SkinnedMeshRenderer>(false))   // her own, visible face (the twins carry each other's hidden one)
                    {
                        var m = r.sharedMesh; if (m == null || !m.isReadable || !r.enabled) continue;
                        int idx = -1;
                        for (int i = 0; i < m.blendShapeCount && idx < 0; i++)
                        {
                            string n = m.GetBlendShapeName(i).ToLowerInvariant();
                            if (n == "mouth vore" || n == "mouth laugh" || n == "mouth o" || n == "mouth a") idx = i;
                        }
                        if (idx < 0) continue;
                        var dv = new Vector3[m.vertexCount];
                        m.GetBlendShapeFrameVertices(idx, m.GetBlendShapeFrameCount(idx) - 1, dv, null, null);
                        float max = 0f; foreach (var d in dv) max = Mathf.Max(max, d.sqrMagnitude);
                        if (max <= 0f) continue;
                        max = Mathf.Sqrt(max);
                        var verts = m.vertices; var bw = m.boneWeights; var bones = r.bones; var bind = m.bindposes;
                        Vector3 sum = Vector3.zero; int cnt = 0; var votes = new Dictionary<int, int>();
                        Vector3 all = Vector3.zero; float allW = 0f;
                        for (int i = 0; i < dv.Length; i++)
                        {
                            float k = dv[i].magnitude / max;
                            if (k > 0.05f) { all += verts[i] * k; allW += k; }   // everything that moves (her lower lip, jaw): pulls the point down a little
                            if (k < 0.15f || k > 0.5f) continue;   // the rim: moved a little (not the jaw/chin swinging down)
                            sum += verts[i]; cnt++;
                            if (bw != null && bw.Length > i) { int b = bw[i].boneIndex0; votes[b] = votes.TryGetValue(b, out var c) ? c + 1 : 1; }
                        }
                        if (cnt < 4 || votes.Count == 0) continue;
                        int bi = votes.OrderByDescending(x => x.Value).First().Key;
                        if (bones == null || bi >= bones.Length || bones[bi] == null || bi >= bind.Length) continue;
                        Vector3 mid = sum / cnt; if (allW > 0f) mid = Vector3.Lerp(mid, all / allW, 0.3f);
                        lp = (bones[bi], bind[bi].MultiplyPoint3x4(mid));
                        Plugin.Log.LogInfo($"[Mouth] {g.dialogue?.character}: lips from '{m.GetBlendShapeName(idx)}' on {r.name}: {cnt} rim vertices, bone {bones[bi].name}");
                        break;
                    }
                }
                catch (System.Exception e) { Plugin.Log.LogWarning("[Mouth] lips: " + e.Message); }
                _lips[g] = lp;
            }
            if (lp.bone == null) return false;
            p = lp.bone.TransformPoint(lp.local);
            if (PokeRunner.DebugOn && !_lipsLogged.Contains(g))
            {
                _lipsLogged.Add(g);
                var ey = Eyes(g);
                if (ey.Length >= 2)
                {
                    Vector3 a = ey[0].transform.position, b = ey[1].transform.position, mid = (a + b) * 0.5f; float sep = Vector3.Distance(a, b);
                    Plugin.Log.LogInfo($"[Mouth] {g.dialogue?.character}: lips {Vector3.Distance(p, mid) / sep:0.00} eye-widths from between her eyes");
                }
            }
            return true;
        }

        /// <summary>Her mouth: her lips from the face mesh, else the game's mouth point, a "mouth" bone, or a spot below her eyes.</summary>
        internal static bool MouthPoint(Giantess g, out Vector3 p)
        {
            p = default;
            if (g == null) return false;
            if (LipPoint(g, out p)) return true;
            if (g.mouthTransform != null) { p = g.mouthTransform.position; return true; }
            if (!_mouthBone.TryGetValue(g, out var t))
            {
                t = null;
                foreach (var c in g.GetComponentsInChildren<Transform>(true)) if (c.name.ToLowerInvariant() == "mouth") { t = c; break; }
                _mouthBone[g] = t;
            }
            if (t != null) { p = t.position; return true; }
            var eyes = Eyes(g);
            var anim = g.animator;
            var head = anim != null ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
            var neck = anim != null ? anim.GetBoneTransform(HumanBodyBones.Neck) : null;
            if (eyes.Length < 2 || head == null) return false;
            Vector3 a = eyes[0].transform.position, b = eyes[1].transform.position;
            Vector3 up = neck != null ? (head.position - neck.position).normalized : Vector3.up;
            // Her face's own "up": square to the line of her eyes, so a tilted head (a hug) is followed.
            Vector3 across = (b - a).normalized;
            Vector3 faceUp = up - Vector3.Dot(up, across) * across;
            if (faceUp.sqrMagnitude > 1e-6f) up = faceUp.normalized;
            // Remember it in the head's own space while her head is still (the mouth scene tilts it back).
            if (!_mouthLocal.TryGetValue(g, out var local) || !PokeRunner.HeadBusy)
            {
                local = head.InverseTransformPoint((a + b) * 0.5f - up * Vector3.Distance(a, b) * 0.6f);
                _mouthLocal[g] = local;
            }
            p = head.TransformPoint(local);
            return true;
        }

        private static BodyPart FaceDetail(Giantess g, Vector3 point)
        {
            var eyes = Eyes(g);
            float eyeSep = 0f;
            if (eyes.Length >= 2) eyeSep = Vector3.Distance(eyes[0].transform.position, eyes[1].transform.position);
            if (eyeSep <= 0f) return BodyPart.Face;
            // Distance across the view (depth ignored): the eye/mouth points sit inside the head.
            var cam = Camera.main;
            Vector3 view = cam != null ? (point - cam.transform.position).normalized : Vector3.forward;
            float Across(Vector3 a) { Vector3 d = point - a; return (d - Vector3.Dot(d, view) * view).magnitude; }
            foreach (var e in eyes)
                if (Across(e.transform.position) < eyeSep * EyeSize)
                    return HasGlasses(g) ? BodyPart.Glasses : BodyPart.Eye;
            bool hasMouth = MouthPoint(g, out var mouthP);
            if (LogFace) Plugin.Log.LogInfo($"[Mouth] {g.dialogue?.character} face hit: mouth {(!hasMouth ? "missing" : (Across(mouthP) / eyeSep).ToString("0.00") + " eye-widths away (zone " + MouthSize.ToString("0.00") + ")")}");
            if (hasMouth && eyes.Length >= 2)
            {
                // her mouth is wide and low: an ellipse around her lips
                Vector3 d = point - mouthP; d -= Vector3.Dot(d, view) * view;
                Vector3 across = eyes[1].transform.position - eyes[0].transform.position; across -= Vector3.Dot(across, view) * view;
                float ax = across.sqrMagnitude > 1e-8f ? Vector3.Dot(d, across.normalized) : 0f;
                float ay = Mathf.Sqrt(Mathf.Max(0f, d.sqrMagnitude - ax * ax));
                float sc = MouthSize / 0.45f;   // (the config's zone size scales the whole ellipse)
                if (new Vector2(ax / (0.45f * sc), ay / (0.2f * sc)).magnitude < eyeSep) return BodyPart.Mouth;   // about her lips: wide, not tall
            }
            else if (hasMouth && Across(mouthP) < eyeSep * MouthSize) return BodyPart.Mouth;
            return BodyPart.Face;
        }

        /// <summary>Glasses on her: an accessory chosen in her outfit (the game's own setting; Blue by default, Red optionally).</summary>
        internal static bool HasGlasses(Giantess g)
        {
            var ch = g != null && g.dialogue != null ? g.dialogue.character : CharacterType.None;
            if (ch == CharacterType.None) return false;
            try
            {
                var acc = g.variation != null && g.variation.currentOutfitAccessories != null
                    ? (IEnumerable<string>)g.variation.currentOutfitAccessories
                    : SettingsPref.GetGiantessAccessoriesPref(ch, SettingsPref.GetGiantessOutfitPref(ch));   // what she wears now
                foreach (var a in acc)
                    if (a != null && a.IndexOf("glasses", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
                return false;
            }
            catch { return ch == CharacterType.BlueTwin; }
        }

        private static readonly Dictionary<Giantess, GiantessEye[]> _eyesOf = new Dictionary<Giantess, GiantessEye[]>();

        private static readonly Dictionary<Giantess, float> _eyesAt = new Dictionary<Giantess, float>();

        /// <summary>The game's (active) eye objects on her: kept, looked up again only when one is gone or switched off
        /// (or none were there yet – then at most twice a second).</summary>
        internal static GiantessEye[] Eyes(Giantess g)
        {
            bool have = _eyesOf.TryGetValue(g, out var e);
            bool stale = !have || System.Array.Exists(e, x => x == null || !x.gameObject.activeInHierarchy);
            if (have && e.Length == 0) stale = Time.time >= (_eyesAt.TryGetValue(g, out float at) ? at : 0f);
            if (stale)
            {
                _eyesOf[g] = e = g.GetComponentsInChildren<GiantessEye>();
                _eyesAt[g] = Time.time + 0.5f;
            }
            return e;
        }

        internal static float EyeSize = 0.3f, MouthSize = 0.45f;

        private static List<Transform> Roots(MagicaCloth2.MagicaCloth c)
        {
            var list = new List<Transform>();
            var bones = c != null ? c.SerializeData?.rootBones : null;
            if (bones != null) foreach (var b in bones) if (b != null) list.Add(b);
            return list;
        }

        private static bool Under(Transform bone, List<Transform> roots)
        {
            foreach (var r in roots) if (bone == r || bone.IsChildOf(r)) return true;
            return false;
        }

        // Möller–Trumbore, two-sided.
        private static bool RayTriangle(Ray ray, Vector3 a, Vector3 b, Vector3 c, out float t)
        {
            t = 0f;
            Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(ray.direction, e2);
            float det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-9f) return false;
            float inv = 1f / det;
            Vector3 s = ray.origin - a;
            float u = Vector3.Dot(s, p) * inv; if (u < 0f || u > 1f) return false;
            Vector3 q = Vector3.Cross(s, e1);
            float v = Vector3.Dot(ray.direction, q) * inv; if (v < 0f || u + v > 1f) return false;
            t = Vector3.Dot(e2, q) * inv;
            return t > 0f;
        }
    }
}
