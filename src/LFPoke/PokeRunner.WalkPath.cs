using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>
    /// Akipo's way through the lobby (PokeRunner.Walk.cs): a grid laid over the ground around her, each cell checked against the real
    /// colliders when it is needed. Room for her legs is enough (streets), but she prefers open ground. The gates
    /// in the town walls are far too low for her: there she crawls, straight through the middle (a squeeze: her sides brush the stone).
    /// </summary>
    public partial class PokeRunner
    {
        // lengths in her hip heights
        private const float WpCell = 0.2f, WpWide = 0.3f, WpTight = 0.13f, WpStep = 0.3f, WpTop = 1.8f;
        private const float WpOther = 0.4f, WpSlope = 0.9f, WpFree = 0.45f, WpGateFar = 5f,   // (metres from the middle of the wall, as the game's own paths mark it)
             WpBetter = 0.8f;
        private const float WpStepLove = 0.45f, WpTightLove = 0.08f, WpWideLove = 0.18f, WpBetterLove = 0.25f;
        private const int WpMost = 7000;   // cells looked at in one search
        private const byte WpBlocked = 1, WpOpen = 2, WpNarrow = 3;

        private sealed class WpNode { public Vector3 p; public byte s; public float g = float.MaxValue; public (int, int) from; public bool closed; public WpGate gate; public Collider land; public float dear; }   // gate: she came here through it
        private sealed class WpGate { public Vector3 into, outOf; }

        private sealed class WalkMap
        {
            public Giantess g; public Vector3 from; public float u, c; public bool small, eager;   // eager: in love, she takes less care (steps over more, narrower gaps); small: Akipo at your height; floors count, doors don't
            private const float SmallStep = 0.42f;
            public bool calm, roads;   // small Akipo, not in a hurry: she keeps clear of the walls; and rather takes the paths than the grass
            /// <summary>What a metre here is worth to her (at least 1).</summary>
            public float Dear(WpNode n)
            {
                if (!calm) return n.s == WpOpen ? 1f : eager ? 1.15f : 1.8f; if (n.dear > 0f) return n.dear;
                float d = n.s == WpOpen ? 1f : 1.8f; if (n.s != WpOpen || !Free(n.p, 0.3f, 1.8f, 0.72f, false)) d += 0.7f;
                if (roads && !Road(n)) d += 0.55f; return n.dear = d;
            }
            /// <summary>On a path (by what the game takes for the sound of your steps).</summary>
            private static bool Road(WpNode n)
            {
                try { var t = n.land != null ? n.land.GetComponent<TerrainTile>() : null; if (t == null || TerrainPainter.Instance == null) return false; int k = TerrainPainter.Instance.GetFloorColor(t, n.p); return k == 1 || k == 2; } catch { return false; }
            }
            public float LineDear(Vector3 a, Vector3 b)
            {
                Vector3 d = Flat(b - a); float len = d.magnitude; int m = Mathf.Max(1, Mathf.CeilToInt(len / c)); float sum = 0f;
                for (int i = 0; i < m; i++) sum += Dear(Get(At(a + d * ((i + 0.5f) / m)))); return sum * len / m;
            }
            /// <summary>Too steep, too high a step from one to the other.</summary>
            public bool Steep(float a, float b, float most) => Mathf.Abs(a - b) > (small ? Mathf.Max(most, SmallStep) : most);
            public readonly Dictionary<(int, int), List<WpGate>> gates = new Dictionary<(int, int), List<WpGate>>();   // by the cells she can start from
            public readonly Dictionary<(int, int), WpNode> cells = new Dictionary<(int, int), WpNode>();
            public readonly List<Vector3> others = new List<Vector3>();
            public readonly Dictionary<Collider, bool> skip = new Dictionary<Collider, bool>();
            public readonly Dictionary<string, int> blockers = new Dictionary<string, int>();
            private static readonly Collider[] Hits = new Collider[64];
            private static int _mask = -1;

            public (int, int) At(Vector3 p) => (Mathf.RoundToInt((p.x - from.x) / c), Mathf.RoundToInt((p.z - from.z) / c));

            public WpNode Get((int, int) k)
            {
                if (cells.TryGetValue(k, out var n)) return n;
                cells[k] = n = new WpNode { p = from + new Vector3(k.Item1 * c, 0f, k.Item2 * c) };
                n.s = Look(n);
                return n;
            }

            private byte Look(WpNode n)
            {
                if (!Physics.Raycast(n.p + Vector3.up * 100f, Vector3.down, out var ground, 400f, 1 << AttachToGroundBase.groundLayer, QueryTriggerInteraction.Ignore)) return WpBlocked;   // the edge of the world
                n.p.y = ground.point.y; n.land = ground.collider;
                if (small && Physics.Raycast(n.p + Vector3.up * 1.3f, Vector3.down, 1.35f, ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer), QueryTriggerInteraction.Ignore))
                { float f = TinyFloorAt(n.p, n.p.y + 1.3f, n.p.y); if (!float.IsNaN(f)) n.p.y = f; }   // the boards of a house (a table top too: too high a step)
                if (Flat(n.p - from).magnitude < WpFree * u) return WpNarrow;   // where she stands she can stand
                foreach (var o in others) if (Flat(o - n.p).sqrMagnitude < WpOther * WpOther * u * u) { Count("the twins"); return WpBlocked; }
                float step = eager ? WpStepLove : WpStep, tight = eager ? WpTightLove : WpTight;
                if (Free(n.p, step, WpTop, eager ? WpWideLove : WpWide, false)) return WpOpen;
                if (Free(n.p, step, WpTop, tight, false)) return WpNarrow;
                Free(n.p, step, WpTop, tight, true);
                return WpBlocked;
            }

            private bool Free(Vector3 p, float low, float top, float r, bool count)
            {
                if (_mask == -1) _mask = ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer);
                r *= u;
                int n = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * (low * u + r), p + Vector3.up * (top * u - r), r, Hits, _mask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++) if (!Skip(Hits[i])) { if (count) Count(Hits[i].name); return false; }
                return true;
            }

            public bool Skip(Collider col)
            {
                if (!skip.TryGetValue(col, out var s)) skip[col] = s = WalkIgnores(col) || IsHers(col, g) || small && DoorPass(col) || eager && _destroyWhenGrown && col.GetComponentInParent<DestructibleParent>() is DestructibleParent d && !d.undestructible;   // (in love: right through houses, they break)
                return s;
            }

            private void Count(string what) { blockers.TryGetValue(what, out var k); blockers[what] = k + 1; }

            public string Worst()
            {
                var l = new List<KeyValuePair<string, int>>(blockers); l.Sort((a, b) => b.Value.CompareTo(a.Value));
                string s = ""; for (int i = 0; i < l.Count && i < 4; i++) s += (i > 0 ? ", " : "") + l[i].Key + " x" + l[i].Value;
                return s;
            }

            /// <summary>Straight from a to b on her feet; open: without squeezing through.</summary>
            public bool Straight(Vector3 a, Vector3 b, bool open)
            {
                Vector3 d = Flat(b - a); int n = Mathf.CeilToInt(d.magnitude / (c * 0.5f)); float y = float.NaN;
                for (int i = 0; i <= n; i++)
                {
                    var k = Get(At(a + d * (n == 0 ? 0f : (float)i / n)));
                    if (k.s != WpOpen && (k.s != WpNarrow || open && Flat(k.p - from).magnitude > WpFree * u)) return false;
                    if (!float.IsNaN(y) && Steep(k.p.y, y, c * 1.5f * WpSlope)) return false;
                    y = k.p.y;
                }
                return true;
            }
        }

        private bool _wpRoads; private float _wpMoodTill;   // which way she likes to walk just now
        private static readonly HumanBodyBones[] WpBones = { HumanBodyBones.Hips, HumanBodyBones.Chest, HumanBodyBones.Head, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftHand, HumanBodyBones.RightHand };

        /// <summary>The way to a point, or to you (within reach of her hand, nothing between). Can't be reached: as near as she can get, if that helps at all.</summary>
        private bool WalkPlan(Giantess g, Vector3 goal, bool toYou, out LobbyWalk.Order order, out string why)
        {
            order = null; why = null;
            float t0 = Time.realtimeSinceStartup, u = HipUnit(g); Vector3 from = _wcG == g ? _wcTo : g.GetPosition();   // (crawling: on from the far side)
            var map = new WalkMap { g = g, from = from, u = u, c = WpCell * u, small = IsTiny(g) && _szMul == 1f, eager = BlTakes(g) };
            foreach (var x in AllGiantesses())
                if (x != null && x != g && x.animator != null)
                    foreach (var b in WpBones) { var t = x.animator.GetBoneTransform(b); if (t != null) map.others.Add(t.position); }

            if (IsTiny(g) && !Pocket && !toYou && !_tmCome && Time.time >= _poBrisk && Flat(goal - from).magnitude > 4f * u)
            {
                if (Time.time > _wpMoodTill) { _wpMoodTill = Time.time + 60f; _wpRoads = Random.value < 0.75f; }
                map.calm = true; map.roads = _wpRoads;
            }
            int gates = FoursClips() && !ManaboundPosing() ? WalkGates(map) : 0;
            float near = toYou ? (map.eager ? BlStop : WalkStop) * u : 0f, dist = Flat(goal - from).magnitude;
            var pts = new List<Vector3>(); var kinds = new List<byte>(); var through = new List<WpGate>(); bool reached = false;
            if (dist > near && !map.calm && map.Straight(from, goal - Flat(goal - from) / dist * near, open: true))
            {
                pts.Add(from); pts.Add(goal - Flat(goal - from) / dist * near); kinds.Add(WpOpen); kinds.Add(WpOpen); through.Add(null); through.Add(null); reached = true;
            }
            else
            {
                var start = map.At(from); var best = start; float bestD = dist; int looked = 0;
                for (int pass = 0; pass < 2; pass++)
                {
                bool calm = map.calm; float eye = !calm ? 1f : map.roads ? 1.6f : 1.3f; int most = calm ? 5000 : WpMost;   // (a little greedy, or she would look at half the village)
                var heap = new WpHeap(); var first = map.Get(start); first.g = 0f; first.from = start;
                heap.Push(start, dist);
                while (heap.Count > 0 && looked < most)
                {
                    var k = heap.Pop(); var n = map.Get(k);
                    if (n.closed) continue;
                    n.closed = true; looked++;
                    float left = Flat(goal - n.p).magnitude;
                    if (left < bestD) { bestD = left; best = k; }
                    if (toYou ? left <= near && map.Straight(n.p, goal - Flat(goal - n.p) * 0.35f, open: false) : left <= map.c * 0.75f) { best = k; reached = true; break; }
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            if (dx == 0 && dz == 0) continue;
                            var kk = (k.Item1 + dx, k.Item2 + dz); var m = map.Get(kk);
                            if (m.closed || m.s == WpBlocked) continue;
                            float len = map.c * (dx != 0 && dz != 0 ? 1.414f : 1f);
                            if (map.Steep(m.p.y, n.p.y, len * WpSlope)) continue;
                            if (dx != 0 && dz != 0 && (map.Get((k.Item1 + dx, k.Item2)).s == WpBlocked || map.Get((k.Item1, k.Item2 + dz)).s == WpBlocked)) continue;   // not around a corner's edge
                            float cost = n.g + len * map.Dear(m) + (map.small && Mathf.Abs(m.p.y - n.p.y) > 0.17f ? 0.8f : 0f);   // (a step only where it has to be)
                            if (cost >= m.g) continue;
                            m.g = cost; m.from = k; m.gate = null; heap.Push(kk, cost + eye * Mathf.Max(0f, Flat(goal - m.p).magnitude - near));
                        }
                    if (map.gates.TryGetValue(k, out var here0))
                        foreach (var gate in here0)
                        {
                            var kk = map.At(gate.outOf); var m = map.Get(kk);
                            float cost = n.g + Flat(gate.outOf - gate.into).magnitude * 1.5f + 1.5f * u;   // (down and up take their time: not for a small shortcut)
                            if (m.closed || cost >= m.g) continue;
                            m.g = cost; m.from = k; m.gate = gate; heap.Push(kk, cost + eye * Mathf.Max(0f, Flat(goal - m.p).magnitude - near));
                        }
                }
                if (reached || !calm || heap.Count == 0) break;
                if (_debug.Value) Log.LogInfo($"[Walk] {(map.roads ? "by the paths" : "clear of the walls")}: not found in {looked} spots, so the shortest one");   // too far that way: the plain shortest one
                map.calm = map.roads = false; foreach (var n in map.cells.Values) { n.g = float.MaxValue; n.closed = false; n.gate = null; } best = start; bestD = dist; looked = 0;
                }
                if (!reached && dist - bestD < (map.eager ? WpBetterLove : WpBetter) * u) { why = $"no way there ({looked} spots looked at, {(Time.realtimeSinceStartup - t0) * 1000f:0} ms; {gates} gates; mostly in the way: {map.Worst()})"; return false; }
                var cells = new List<(int, int)>(); for (var k = best; ; k = map.Get(k).from) { cells.Add(k); if (k == start) break; }
                cells.Reverse();
                foreach (var k in cells) { var n = map.Get(k); pts.Add(n.p); kinds.Add(n.s); through.Add(n.gate); }
                if (reached && !toYou && through[pts.Count - 1] == null) pts[pts.Count - 1] = goal;
            }

            order = new LobbyWalk.Order { toYou = toYou, to = pts[pts.Count - 1] };
            Vector3 here = from; int crawls = 0;
            for (int at = 0; at < pts.Count;)
            {
                int c0 = at + (at > 0 ? 1 : 0); while (c0 < pts.Count && through[c0] == null) c0++;   // (the cell after a gate is where she gets up)
                if (at > 0) { pts[at] = here; kinds[at] = WpNarrow; }
                var leg = pts.GetRange(at, c0 - at); var lk = kinds.GetRange(at, c0 - at);
                var gate = c0 < pts.Count ? through[c0] : null;
                if (gate != null) { leg.Add(gate.into); lk.Add(WpNarrow); }
                WalkLeg(map, order, here, leg, lk, 0, leg.Count, u);
                if (gate == null) break;
                order.legs.Add(new LobbyWalk.Leg { crawl = true, pts = { gate.into, gate.outOf } }); crawls++;
                here = gate.outOf; at = c0;
            }
            if (order.legs.Count > 0) { var l = order.legs[order.legs.Count - 1].pts; order.to = l[l.Count - 1]; }
            Log.LogInfo($"[Walk] way {(reached ? "found" : "only part of it")}: {order.legs.Count} legs, ends {Flat(goal - order.to).magnitude:0.0} m from the goal ({(map.roads ? "by the paths, " : map.calm ? "clear of the walls, " : "")}{map.cells.Count} spots, {(Time.realtimeSinceStartup - t0) * 1000f:0} ms, {crawls} of {gates} gates){(reached ? "" : "; mostly in the way: " + map.Worst())}");
            return true;
        }

        /// <summary>The corners only: as far straight on as she can go without squeezing more than the way does anyway.</summary>
        private static void WalkLeg(WalkMap map, LobbyWalk.Order o, Vector3 here, List<Vector3> pts, List<byte> kinds, int a, int b, float u)
        {
            var leg = new LobbyWalk.Leg(); Vector3 p = here;
            for (int i = a; i < b;)
            {
                int far = i; bool open = true; float walked = 0f; Vector3 was = p;
                for (int j = i; j < b; j++)
                {
                    open &= kinds[j] == WpOpen || Flat(pts[j] - map.from).magnitude < WpFree * u;
                    if (map.calm) { walked += map.LineDear(was, pts[j]); was = pts[j]; }
                    if (map.Straight(p, pts[j], open) && (!map.calm || j == i || map.LineDear(p, pts[j]) <= walked * 1.04f + 0.1f * u)) far = j;   // (not straight across the grass, or along the wall, if the way goes round)
                    else if (j - far > 25) break;
                }
                p = pts[far]; leg.pts.Add(p); i = far + 1;
            }
            while (leg.pts.Count > 1 && Flat(leg.pts[0] - here).magnitude < 0.15f * u) leg.pts.RemoveAt(0);
            if (leg.pts.Count > 0 && Flat(leg.pts[leg.pts.Count - 1] - here).magnitude > 0.1f * u) o.legs.Add(leg);
        }

        // ---- the gates: the wall piece with the arch (Wall_04, its passage runs along its own z)
        private static SetupManager _gatesIn; private static readonly List<Transform> _gateWalls = new List<Transform>();

        private static int WalkGates(WalkMap map)
        {
            if (_gatesIn != SetupManager.Instance)
            {
                _gatesIn = SetupManager.Instance; _gateWalls.Clear();
                foreach (var b in FindObjectsOfType<BoxCollider>())
                {   // (each has several boxes: one entry per piece)
                    var wall = b.transform; while (wall != null && !wall.name.StartsWith("Wall_04", System.StringComparison.Ordinal)) wall = wall.parent;
                    if (wall == null) continue;
                    while (wall.parent != null && wall.parent.name.StartsWith("Wall_04", System.StringComparison.Ordinal)) wall = wall.parent;
                    if (!_gateWalls.Contains(wall)) _gateWalls.Add(wall);
                }
                int marked = 0; if (Perf.On) foreach (var p in FindObjectsOfType<GraphPathMonoBehaviour>()) if (p.HasAnimation) marked++;
                Log.LogInfo($"[Walk] gates in the walls: {_gateWalls.Count} (the game marks {marked})");
            }
            int n = 0; float u = map.u;
            foreach (var w in _gateWalls)
            {
                if (w == null || Flat(w.position - map.from).magnitude > WalkMax * u) continue;
                Vector3 dir = Flat(w.forward).normalized; if (dir == Vector3.zero) continue;
                float size = w.lossyScale.y;
                if (GateShut(map, w.position, size)) continue;
                bool any = false;
                foreach (var d in new[] { dir, -dir })
                {
                    if (!GateSide(map, w.position, -d, size, out var into) || !GateSide(map, w.position, d, size, out var outOf)) continue;
                    var gate = new WpGate { into = into, outOf = outOf }; var k = map.At(into); any = true;
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            var kk = (k.Item1 + dx, k.Item2 + dz);
                            if (!map.gates.TryGetValue(kk, out var l)) map.gates[kk] = l = new List<WpGate>();
                            l.Add(gate);
                        }
                }
                if (any) n++;
            }
            return n;
        }

        /// <summary>A place on the gate's axis where she can stand, where the alpha has her kneel and get up, or close to it.</summary>
        private static bool GateSide(WalkMap map, Vector3 at, Vector3 dir, float size, out Vector3 p)
        {
            foreach (float d in new[] { WpGateFar, WpGateFar + 1f, WpGateFar + 2f, WpGateFar - 0.8f })
            {
                var n = map.Get(map.At(p = at + dir * d * size));
                p.y = n.p.y;
                if (n.s != WpBlocked) return true;
            }
            p = default; return false;
        }

        /// <summary>Something closes the passage.</summary>
        private static bool GateShut(WalkMap map, Vector3 at, float size)
        {
            foreach (var c in Physics.OverlapCapsule(at + Vector3.up * 1.6f * size, at + Vector3.up * 3f * size, 0.7f * size, ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer), QueryTriggerInteraction.Ignore))
                if (!map.Skip(c)) { Log.LogInfo($"[Walk] a gate is shut by '{c.name}'"); return true; }
            return false;
        }

        private sealed class WpHeap
        {
            private readonly List<(float f, (int, int) k)> _h = new List<(float, (int, int))>();
            public int Count => _h.Count;
            public void Push((int, int) k, float f)
            {
                _h.Add((f, k)); int i = _h.Count - 1;
                while (i > 0) { int p = (i - 1) / 2; if (_h[p].f <= _h[i].f) break; (_h[p], _h[i]) = (_h[i], _h[p]); i = p; }
            }
            public (int, int) Pop()
            {
                var top = _h[0].k; int last = _h.Count - 1; _h[0] = _h[last]; _h.RemoveAt(last);
                for (int i = 0; ;)
                {
                    int l = 2 * i + 1, r = l + 1, m = i;
                    if (l < last && _h[l].f < _h[m].f) m = l;
                    if (r < last && _h[r].f < _h[m].f) m = r;
                    if (m == i) return top;
                    (_h[m], _h[i]) = (_h[i], _h[m]); i = m;
                }
            }
        }

        // ---- the crawl itself: our all fours clips, this time moving. Her behaviour (LobbyWalk) waits meanwhile, as in every pose of ours.
        // How fast she moves along is part of the clips (their AnimationMovement curve, 24 steps; from the alpha): she surges with every reach.
        private static readonly float[] WcLoop = { 0.9f, 1.012f, 1.135f, 1.226f, 1.237f, 1.036f, 0.734f, 0.519f, 0.5f, 0.522f, 0.605f, 0.729f, 0.875f, 1.021f, 1.145f, 1.228f, 1.24f, 1.03f, 0.711f, 0.507f, 0.5f, 0.522f, 0.625f, 0.768f, 0.9f };
        private static readonly float[] WcDown = { 0f, -0.175f, -0.634f, -1.283f, -2.025f, -2.763f, -3.403f, -3.847f, -3.998f, -3.496f, -2.416f, -1.19f, -0.252f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f };
        private static float WcAt(float[] c, float t) { t = Mathf.Clamp01(t) * (c.Length - 1); int i = Mathf.Min((int)t, c.Length - 2); return Mathf.Lerp(c[i], c[i + 1], t - i); }
        private const float WcAlphaHip = 9.05f;   // her hip height in the alpha's lobby (size 0.8, the same as now): the curve is in metres per second for that
        private const float WcRate = 0.45f;   // how fast the alpha plays these clips there (state speed 0.3, her own 1.5): at another speed she has to cover the same ground per reach, or her hands slide
        private static float WcScale(float u) => u / WcAlphaHip / WcRate;   // metres per second of clip
        private Giantess _wcG; private Vector3 _wcTo; private Quaternion _wcRot; private float _wcAt, _wcYLerp;

        internal bool WalkCrawlStart(Giantess g, Vector3 to, Quaternion rot)
        {
            float y = g.yOffsetLerp;
            if (_wcG != null || !FoursPoseStart(g)) return false;
            _wcG = g; _wcTo = to; _wcRot = rot; _wcAt = Time.time; _wcYLerp = y;
            Log.LogInfo("[Walk] down on all fours");
            return true;
        }

        private void WalkCrawlTick()
        {
            if (_wcG is null) return;
            var g = _wcG; var walk = g != null && g.aiLogic != null ? g.aiLogic.currentBehaviour as LobbyWalk : null;
            if (walk == null || !FoursPosed || FoursPosedG != g)
            {
                _wcG = null;
                if (g != null && FoursPosedG == g) FoursPoseKill();
                if (g != null) g.yOffsetLerp = _wcYLerp;
                if (walk != null) { Log.LogInfo($"[Walk] through, on her feet again ({Time.time - _wcAt:0.0} s)"); walk.CrawlDone(); }
                return;
            }
            Vector3 pos = g.GetPosition(), dir = _wcRot * Vector3.forward; float u = HipUnit(g), dt = Time.deltaTime;
            if (_fpStep != FpStep.Held)
            {
                _solidOffUntil = Mathf.Max(_solidOffUntil, Time.time + 0.2f);   // going down / up: she doesn't shove you about
                if (_fpStep == FpStep.Down) pos += dir * WcAt(WcDown, _fpT / _fpDown.length) * WcScale(u) * dt;   // kneeling down she sits back
            }
            else if (!_fpWantUp)
            {
                var pl = PlayerDriver.LocalPlayer; bool wait = false;
                if (pl != null)
                {
                    Vector3 d = Flat(pl.transform.position - pos); float ahead = Vector3.Dot(d, dir);
                    wait = ahead > 0.2f * u && ahead < 1.4f * u && (d - dir * ahead).magnitude < 0.4f * u && pl.transform.position.y - pos.y < 0.3f * u;   // you are before her hands (on her back is fine)
                    if (wait) _wcAt += dt;
                }
                var loop = _fpMix.GetInput(1); loop.SetSpeed(wait ? 0f : WcRate);
                float phase = Mathf.Repeat((float)loop.GetTime() / _fpHeld.length, 1f); 
                if (!wait) pos += dir * WcAt(WcLoop, phase) * WcRate * WcScale(u) * dt;
                // up again where the clip begins anew (both hands down): the stop clip fits on there
                float left = Vector3.Dot(Flat(_wcTo - pos), dir), stride = 0.88f * _fpHeld.length * WcScale(u);
                if (left < 0f && (phase < 0.05f || phase > 0.95f) && Time.time - _wcAt > _fpDown.length + 1f || left < -1.5f * stride || Time.time - _wcAt > 60f)
                {
                    Log.LogInfo($"[Walk] end of the crawl: {left:0.0} m before the mark, her stride {stride:0.0} m");
                    loop.SetSpeed(0f); FoursPoseUp();
                }
            }
            pos.y = Mathf.MoveTowards(pos.y, WalkHeight(g, pos), u * dt);
            g.SetPosition(pos); g.SetRotation(Quaternion.RotateTowards(g.GetRotation(), _wcRot, 30f * Time.deltaTime));
        }
    }
}
