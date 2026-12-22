using System;
using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// A skinned mesh cut into small patches, so that a ray (or a palm) only has to look at the few patches near it instead
    /// of skinning her whole body. A skinned vertex is a weighted mean of its bones' transforms of it, so a patch always
    /// lies within the spheres its bones carry: the test never misses a triangle, in any pose or scale.
    /// </summary>
    internal sealed class SkinChunks
    {
        private const int TrisPerChunk = 32;
        private struct Ball { public int bone; public Vector3 c; public float r; }
        private sealed class Chunk { public int[] tris; public int[] verts; public Ball[] balls; }

        private readonly Vector3[] _v; private readonly BoneWeight[] _w; private readonly Matrix4x4[] _bind;
        private readonly Chunk[] _chunks;
        internal readonly bool Ok;   // every vertex properly weighted (else: the plain way)

        // shared by all meshes (main thread only); valid for the mesh of the last Begin
        private static Matrix4x4[] _m = new Matrix4x4[0]; private static float[] _s = new float[0];
        private static Vector3[] _pos = new Vector3[0]; private static int[] _seen = new int[0]; private static int _stamp;

        internal SkinChunks(Vector3[] v, BoneWeight[] w, Matrix4x4[] bind, int[][] subs)
        {
            _v = v; _w = w; _bind = bind; _chunks = new Chunk[0];
            if (v.Length == 0 || w.Length != v.Length || bind.Length == 0) return;
            foreach (var x in w)
            {
                if (Math.Abs(x.weight0 + x.weight1 + x.weight2 + x.weight3 - 1f) > 1e-4f) return;
                if (x.boneIndex0 >= bind.Length || x.boneIndex1 >= bind.Length || x.boneIndex2 >= bind.Length || x.boneIndex3 >= bind.Length) return;
            }
            int n = 0; foreach (var t in subs) n += t.Length / 3;
            var all = new int[n * 3]; int at = 0;
            foreach (var t in subs) { Array.Copy(t, 0, all, at, t.Length / 3 * 3); at += t.Length / 3 * 3; }

            // neighbours together: by main bone, then along a space-filling order
            Vector3 lo = v[0], hi = v[0];
            foreach (var p in v) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
            float size = Mathf.Max(1e-9f, Mathf.Max(hi.x - lo.x, Mathf.Max(hi.y - lo.y, hi.z - lo.z)));
            var keys = new ulong[n]; var order = new int[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 c = ((v[all[i * 3]] + v[all[i * 3 + 1]] + v[all[i * 3 + 2]]) / 3f - lo) / size;
                keys[i] = ((ulong)w[all[i * 3]].boneIndex0 << 32) | Spread(c.x) | (Spread(c.y) << 1) | (Spread(c.z) << 2);
                order[i] = i;
            }
            Array.Sort(keys, order);

            var list = new List<Chunk>();
            for (int from = 0; from < n; from += TrisPerChunk)
            {
                int cnt = Math.Min(TrisPerChunk, n - from);
                var tris = new int[cnt * 3]; var verts = new List<int>(); var had = new HashSet<int>();
                for (int i = 0; i < cnt; i++)
                    for (int k = 0; k < 3; k++) { int x = all[order[from + i] * 3 + k]; tris[i * 3 + k] = x; if (had.Add(x)) verts.Add(x); }
                list.Add(new Chunk { tris = tris, verts = verts.ToArray(), balls = Balls(verts) });
            }
            _chunks = list.ToArray(); Ok = true;
        }

        private static ulong Spread(float f)
        {
            ulong x = (ulong)Mathf.Clamp((int)(f * 1023f), 0, 1023), r = 0;
            for (int i = 0; i < 10; i++) r |= ((x >> i) & 1UL) << (i * 3);
            return r;
        }

        private Ball[] Balls(List<int> verts)
        {
            var by = new Dictionary<int, (Vector3 lo, Vector3 hi)>();
            void Grow(int b, float w, Vector3 p) { if (w <= 0f) return; by[b] = by.TryGetValue(b, out var x) ? (Vector3.Min(x.lo, p), Vector3.Max(x.hi, p)) : (p, p); }
            foreach (int i in verts) { var w = _w[i]; var p = _v[i]; Grow(w.boneIndex0, w.weight0, p); Grow(w.boneIndex1, w.weight1, p); Grow(w.boneIndex2, w.weight2, p); Grow(w.boneIndex3, w.weight3, p); }
            var r = new Ball[by.Count]; int n = 0;
            foreach (var kv in by)
            {
                int b = kv.Key; Vector3 c = (kv.Value.lo + kv.Value.hi) * 0.5f; float far = 0f;
                foreach (int i in verts)
                {
                    var w = _w[i];
                    if (w.boneIndex0 == b && w.weight0 > 0f || w.boneIndex1 == b && w.weight1 > 0f || w.boneIndex2 == b && w.weight2 > 0f || w.boneIndex3 == b && w.weight3 > 0f) far = Math.Max(far, (_v[i] - c).magnitude);
                }
                r[n++] = new Ball { bone = b, c = c, r = far };
            }
            return r;
        }

        /// <summary>Her pose right now; call before the queries (again whenever she may have moved).</summary>
        internal void Begin(Func<int, Matrix4x4> boneToWorld)
        {
            int nb = _bind.Length;
            if (_m.Length < nb) { _m = new Matrix4x4[nb]; _s = new float[nb]; }
            for (int i = 0; i < nb; i++) Set(i, boneToWorld(i) * _bind[i]);
            Ready();
        }

        internal void Begin(Transform[] bones)
        {
            int nb = _bind.Length;
            if (_m.Length < nb) { _m = new Matrix4x4[nb]; _s = new float[nb]; }
            for (int i = 0; i < nb; i++) Set(i, bones[i] != null ? bones[i].localToWorldMatrix * _bind[i] : Matrix4x4.identity);
            Ready();
        }

        private static void Set(int i, Matrix4x4 m)
        {
            _m[i] = m;
            // how much a sphere can grow at most (Frobenius norm: safe for any skew or uneven scale)
            float a = m.m00 * m.m00 + m.m10 * m.m10 + m.m20 * m.m20, b = m.m01 * m.m01 + m.m11 * m.m11 + m.m21 * m.m21, c = m.m02 * m.m02 + m.m12 * m.m12 + m.m22 * m.m22;
            float ab = Math.Abs(m.m00 * m.m01 + m.m10 * m.m11 + m.m20 * m.m21), ac = Math.Abs(m.m00 * m.m02 + m.m10 * m.m12 + m.m20 * m.m22), bc = Math.Abs(m.m01 * m.m02 + m.m11 * m.m12 + m.m21 * m.m22);
            _s[i] = Mathf.Sqrt(Math.Max(a + ab + ac, Math.Max(b + ab + bc, c + ac + bc)));   // (Gershgorin bound of the largest stretch)
        }

        private void Ready()
        {
            if (_pos.Length < _v.Length) { _pos = new Vector3[_v.Length]; _seen = new int[_v.Length]; _stamp = 0; }
            if (++_stamp == int.MaxValue) { Array.Clear(_seen, 0, _seen.Length); _stamp = 1; }
        }

        private static void Around(Chunk ch, out Vector3 c, out float r)
        {
            var bs = ch.balls;
            if (bs.Length == 1) { c = Mul(ref _m[bs[0].bone], bs[0].c); r = bs[0].r * _s[bs[0].bone]; }
            else
            {
                c = Vector3.zero;
                for (int i = 0; i < bs.Length; i++) c += Mul(ref _m[bs[i].bone], bs[i].c);
                c /= bs.Length; r = 0f;
                for (int i = 0; i < bs.Length; i++) r = Math.Max(r, (Mul(ref _m[bs[i].bone], bs[i].c) - c).magnitude + bs[i].r * _s[bs[i].bone]);
            }
            r = r * 1.001f + 1e-3f + 1e-4f * (Math.Abs(c.x) + Math.Abs(c.y) + Math.Abs(c.z));   // rounding far from the origin
        }

        private static Vector3 Mul(ref Matrix4x4 m, Vector3 v) => new Vector3(
            m.m00 * v.x + m.m01 * v.y + m.m02 * v.z + m.m03, m.m10 * v.x + m.m11 * v.y + m.m12 * v.z + m.m13, m.m20 * v.x + m.m21 * v.y + m.m22 * v.z + m.m23);

        private Vector3 World(int i)
        {
            if (_seen[i] == _stamp) return _pos[i];
            ref var w = ref _w[i]; var v = _v[i];
            Vector3 p = Mul(ref _m[w.boneIndex0], v) * w.weight0;
            if (w.weight1 > 0f) p += Mul(ref _m[w.boneIndex1], v) * w.weight1;
            if (w.weight2 > 0f) p += Mul(ref _m[w.boneIndex2], v) * w.weight2;
            if (w.weight3 > 0f) p += Mul(ref _m[w.boneIndex3], v) * w.weight3;
            _seen[i] = _stamp; _pos[i] = p;
            return p;
        }

        /// <summary>Nearest triangle on each ray closer than best[r]; hit[r] = its corners (untouched where nothing is closer).</summary>
        internal void Cast(Ray[] rays, int count, float[] best, (int a, int b, int c)[] hit, bool[] closer)
        {
            foreach (var ch in _chunks)
            {
                Around(ch, out var c, out float rad);
                for (int r = 0; r < count; r++)
                {
                    Vector3 o = rays[r].origin, d = rays[r].direction, to = c - o;
                    float along = Vector3.Dot(to, d);
                    if (along + rad < 0f || along - rad > best[r]) continue;
                    if ((to - d * Math.Max(0f, along)).sqrMagnitude > rad * rad) continue;
                    var t = ch.tris;
                    for (int i = 0; i < t.Length; i += 3)
                        if (RayTriangle(o, d, World(t[i]), World(t[i + 1]), World(t[i + 2]), out float dist) && dist < best[r])
                        { best[r] = dist; hit[r] = (t[i], t[i + 1], t[i + 2]); closer[r] = true; }
                }
            }
        }

        internal Vector3 At(int i) => World(i);

        /// <summary>The vertices within reach of any of the first n points.</summary>
        internal void Near(Vector3[] at, int n, float reach, List<int> into)
        {
            foreach (var ch in _chunks)
            {
                Around(ch, out var c, out float rad);
                bool near = false; float far = (rad + reach) * (rad + reach);
                for (int k = 0; k < n; k++) if ((at[k] - c).sqrMagnitude <= far) near = true;
                if (!near) continue;
                foreach (int i in ch.verts)
                {
                    if (_seen[i] == _stamp) continue;   // (shared with a patch before)
                    Vector3 p = World(i);
                    for (int k = 0; k < n; k++) if ((p - at[k]).sqrMagnitude < reach * reach) { into.Add(i); break; }
                }
            }
        }

        // Möller–Trumbore, two-sided.
        internal static bool RayTriangle(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out float t)
        {
            t = 0f;
            Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, p);
            if (Math.Abs(det) < 1e-9f) return false;
            float inv = 1f / det;
            Vector3 s = o - a;
            float u = Vector3.Dot(s, p) * inv; if (u < 0f || u > 1f) return false;
            Vector3 q = Vector3.Cross(s, e1);
            float v = Vector3.Dot(d, q) * inv; if (v < 0f || u + v > 1f) return false;
            t = Vector3.Dot(e2, q) * inv;
            return t > 0f;
        }
    }
}
