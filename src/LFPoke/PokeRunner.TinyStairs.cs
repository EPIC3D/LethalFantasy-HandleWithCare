using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo finds her way about inside a house, up and down the stairs too (the way through the lobby, PokeRunner.WalkPath.cs, knows one height for each spot only). For now: sleepy, to a bed on any floor. None in this house: she walks to the next house that has one (the game puts beds at random into the houses without a sign, "Personal").
    /// And no bed she can get to: she lies down on the ground right there. Prefix `_bw`.
    /// </summary>
    public partial class PokeRunner
    {
        private const float BwCell = 0.3f, BwFar = 13f, BwMs = 3f, BwAwake = 45f, BwLong = 200f, BwHouse = 90f; private const int BwMost = 9000;   // m; how far away a bed may be for the search over the floors; ms a frame for it; s she stays up without a bed / with beds left to try; m to a house with a bed; spots looked at
        private sealed class BwNode { public Vector3 p; public float g = float.MaxValue; public BwNode from; public bool closed; }
        private List<Vector3> _bwWay; private Vector3 _bwFace;

        /// <summary>Places to stand at a bed, on whichever floor.</summary>
        private List<(Vector3 p, Vector3 d)> BwBeds(Giantess g, Vector3 at)
        {
            var all = new List<(Vector3, Vector3)>(); var seen = new HashSet<Transform>();
            foreach (var c in Physics.OverlapSphere(at, BwFar, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!(c is BoxCollider) || !c.name.StartsWith("Bed_0", System.StringComparison.Ordinal) || _bwNo.Contains(c.transform) || !seen.Add(c.transform)) continue;
                var b = c.transform; BoxCollider m = null; foreach (var x in b.GetComponents<BoxCollider>()) if (m == null || x.size.z > m.size.z) m = x; if (m == null || m.size.z < 1.5f || b.TransformVector(Vector3.up).normalized.y < 0.95f) continue;
                foreach (float side in new[] { 1f, -1f }) foreach (float along in new[] { BedHips, -0.05f, 0.2f })
                {
                    Vector3 p = b.TransformPoint(new Vector3(m.center.x + side * (m.size.x * 0.5f - 0.14f), m.center.y + m.size.y * 0.5f, along)), d = BedRight(b) * side, to = p + d * (SitFront + 0.12f);
                    to.y = TmFloor(to, p.y + 0.1f); float high = p.y - to.y; if (high < 0.3f || high > 0.75f || !TmClear(g, to, to + d * 0.15f)) continue; all.Add((to, d));
                }
            }
            return all;
        }

        /// <summary>Spot by spot over the floors, as her feet would go (TmClear: each step from the height of the last one). _bwWay: the corners; null: no way.</summary>
        private IEnumerator BwSearch(Giantess g, Vector3 at, List<(Vector3 p, Vector3 d)> goals)
        {
            _bwWay = null; var cells = new Dictionary<(int, int, int), BwNode>(); var heap = new List<(float f, BwNode n)>(); float t0 = Time.realtimeSinceStartup, slice = t0, ms = 0f; int looked = 0; BwNode end = null; int goal = -1;
            float Left(Vector3 p) { float best = float.MaxValue; foreach (var q in goals) best = Mathf.Min(best, Flat(q.p - p).magnitude + 1.5f * Mathf.Abs(q.p.y - p.y)); return best; }
            void Push(float f, BwNode n) { heap.Add((f, n)); int i = heap.Count - 1; while (i > 0) { int q = (i - 1) / 2; if (heap[q].f <= heap[i].f) break; (heap[q], heap[i]) = (heap[i], heap[q]); i = q; } }
            BwNode Pop() { var top = heap[0].n; int last = heap.Count - 1; heap[0] = heap[last]; heap.RemoveAt(last); for (int i = 0; ;) { int l = 2 * i + 1, r = l + 1, m = i; if (l < last && heap[l].f < heap[m].f) m = l; if (r < last && heap[r].f < heap[m].f) m = r; if (m == i) return top; (heap[m], heap[i]) = (heap[i], heap[m]); i = m; } }
            (int, int, int) Key(Vector3 p) => (Mathf.RoundToInt((p.x - at.x) / BwCell), Mathf.RoundToInt((p.z - at.z) / BwCell), Mathf.RoundToInt((p.y - at.y) / 0.6f));
            var first = new BwNode { p = at, g = 0f }; cells[Key(at)] = first; Push(Left(at), first);
            while (heap.Count > 0 && looked < BwMost && end == null && g != null)
            {
                var n = Pop(); if (n.closed) continue; n.closed = true; looked++;
                for (int i = 0; i < goals.Count; i++) if (Flat(goals[i].p - n.p).magnitude < BwCell * 1.2f && Mathf.Abs(goals[i].p.y - n.p.y) < 0.35f && TmClear(g, n.p, goals[i].p)) { end = n; goal = i; break; }
                if (end != null) break;
                for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++)
                {
                    if (dx == 0 && dz == 0) continue; Vector3 p = n.p + new Vector3(dx, 0f, dz) * BwCell; p.y = TmFloor(p, n.p.y + TmStep); if (Mathf.Abs(p.y - n.p.y) > TmStep) continue;
                    var k = Key(p); if (!cells.TryGetValue(k, out var m)) cells[k] = m = new BwNode { p = p }; if (m.closed) continue;
                    float cost = n.g + BwCell * (dx != 0 && dz != 0 ? 1.414f : 1f) + Mathf.Abs(p.y - n.p.y) * 0.5f; if (cost >= m.g - 1e-4f || !TmClear(g, n.p, m.p)) continue;
                    m.g = cost; m.from = n; Push(cost + Left(m.p), m);
                }
                if ((Time.realtimeSinceStartup - slice) * 1000f > BwMs) { ms += (Time.realtimeSinceStartup - slice) * 1000f; yield return null; slice = Time.realtimeSinceStartup; }
            }
            ms += (Time.realtimeSinceStartup - slice) * 1000f; if (g == null) yield break;
            if (end == null) { Log.LogInfo($"[Bed] no way to a bed ({goals.Count} places at beds, {looked} spots, {ms:0} ms{(looked >= BwMost ? ", too far" : "")}; last {_tmWhy})"); yield break; }
            var pts = new List<Vector3>(); for (var n = end; n != null; n = n.from) pts.Add(n.p); pts.Reverse(); pts.Add(goals[goal].p);
            // the corners only; a change of height stays in small pieces (she turns in curves: on the stairs she keeps to the middle of what was looked at)
            var way = new List<Vector3>(); int a = 0; while (a < pts.Count - 1) { int b = a + 1; for (int j = a + 2; j < pts.Count && j - a < 30; j++) { if (Mathf.Abs(pts[j].y - pts[a].y) > 0.05f && Flat(pts[j] - pts[a]).magnitude > 1.6f || !TmClear(g, pts[a], pts[j])) break; b = j; } way.Add(pts[b]); a = b; }
            _bwWay = way; _bwFace = goals[goal].d; Log.LogInfo($"[Bed] a way to a bed: {end.g:0.0} m, {way.Count - 1} corners, {goals[goal].p.y - at.y:+0.0;-0.0;0} m of height ({looked} spots, {ms:0} ms)");
        }

        /// <summary>Part of PotionBedRun: before a bed she couldn't go straight to. Afterwards: _bwWay null = she is not there.</summary>
        private IEnumerator BwGo(Giantess g)
        {
            _bwWay = null; Vector3 at = g.GetPosition(); at.y = TmFloor(at, at.y + 0.3f); var goals = BwBeds(g, at); if (goals.Count == 0) { Log.LogInfo("[Bed] none near, on any floor"); yield break; }
            bool On() => g != null && !_tmCome && TmFree() && _szMul == 1f && _poKind == Potion.None && !_tinyEnd;
            var find = BwSearch(g, at, goals); while (On() && find.MoveNext()) yield return find.Current; if (_bwWay == null || !On()) { _bwWay = null; yield break; }
            Vector3 end = _bwWay[_bwWay.Count - 1]; var walk = OwnWalk(g, _bwWay, _bwFace, 90f, On); while (walk.MoveNext()) yield return walk.Current;
            if (g == null || !On() || TmBusy || Flat(g.GetPosition() - end).magnitude > 0.8f || Mathf.Abs(g.GetPosition().y - end.y) > 0.6f) { if (g != null) Log.LogInfo($"[Bed] she didn't get there: {Flat(g.GetPosition() - end).magnitude:0.0} m short, {end.y - g.GetPosition().y:0.0} m of height"); _bwWay = null; }
        }

        // ---- the next house with a bed
        private readonly HashSet<Transform> _bwNo = new HashSet<Transform>(); private float _bwSince, _bwTill;   // beds she couldn't get to; sleepy since; _poDrowsy as it was seen last (to notice a new potion)
        private static bool BwIsBed(Collider c) => c is BoxCollider && c.name.StartsWith("Bed_0", System.StringComparison.Ordinal);
        /// <summary>Every tick while she is sleepy: a new potion, or you carried her somewhere else: all beds count again.</summary>
        private void BwFresh() { if (_poDrowsy > _bwTill + 1f) { _bwSince = Time.time; _bwNo.Clear(); } _bwTill = _poDrowsy; if (TinyInArms) _bwNo.Clear(); }
        private bool BwNear(Giantess g) { foreach (var c in Physics.OverlapSphere(g.GetPosition(), BwFar, ~0, QueryTriggerInteraction.Ignore)) if (BwIsBed(c) && !_bwNo.Contains(c.transform)) return true; return false; }
        private void BwGiveUp(Vector3 at) { foreach (var c in Physics.OverlapSphere(at, BwFar, ~0, QueryTriggerInteraction.Ignore)) if (BwIsBed(c)) _bwNo.Add(c.transform); }
        private static string BwHouseOf(Transform t) { string n = "?"; for (; t != null; t = t.parent) if (t.name.StartsWith("House", System.StringComparison.Ordinal)) n = t.name; return n; }

        /// <summary>The nearest bed left to try, with nobody in it; null: none.</summary>
        private Transform BwNext(Giantess g)
        {
            Vector3 at = g.GetPosition(); var all = new HashSet<Transform>(); foreach (var c in FindObjectsOfType<BoxCollider>()) if (BwIsBed(c) && Flat(c.transform.position - at).magnitude < BwHouse) all.Add(c.transform);
            var best = all.Where(b => !_bwNo.Contains(b) && !Physics.OverlapSphere(b.position + Vector3.up * 0.8f, 0.7f, ~0, QueryTriggerInteraction.Ignore).Any(c => { var o = c.GetComponentInParent<Giantess>(); return o != null && o != g; })).OrderBy(b => Flat(b.position - at).magnitude).FirstOrDefault();
            Log.LogInfo($"[Bed] {all.Count} beds within {BwHouse:0} m, {_bwNo.Count} tried" + (best != null ? $"; next: {Flat(best.position - at).magnitude:0} m away, in {BwHouseOf(best)}" : "; none left")); return best;
        }

        private IEnumerator BwHunt(Giantess g, Transform bed)
        {
            yield return null; var me = _tlRun; _poSleepy = true; string end = "too far"; bool gone = false; bool On() => g != null && !_tmCome && TmFree() && _szMul == 1f && _poKind == Potion.None && !_tinyEnd;
            for (int leg = 0; leg < 14 && On(); leg++)
            {
                if (bed == null) { end = "the bed is gone"; gone = true; break; }
                _poDrowsy = _bwTill = Mathf.Max(_poDrowsy, Time.time + 90f); Vector3 at = g.GetPosition(); at.y = TmFloor(at, at.y + 0.3f); Vector3 to = Flat(bed.position - at); float far = to.magnitude; if (far < BwFar - 3f) { end = null; break; }
                List<Vector3> way = null; var spots = new List<(Vector3 p, Vector3 d)>(); float len = Mathf.Min(16f, far - 6f); int tries = 0;
                foreach (float l in new[] { len, len * 0.6f }) foreach (float a in new[] { 0f, 25f, -25f, 50f, -50f, 80f, -80f })
                {
                    Vector3 d = Quaternion.Euler(0f, a, 0f) * to.normalized, p = at + d * l; p.y = TmFloor(p, AttachToGroundBase.GetGroundPosition(p).y + 1f); if (TmInBody(g, p) != null || !TmClear(g, p, p + Vector3.forward * 0.4f) || Indoors(p)) continue;
                    spots.Add((p, d)); if (way != null || tries++ > 5) continue; way = SwWay(g, p, false); yield return null; if (!On()) break; if (way != null) break;
                }
                if (!On()) break;
                if (way == null && spots.Count > 0)
                {   // (from upstairs, or out of a corner the way through the lobby doesn't know)
                    var find = BwSearch(g, at, spots); while (On() && find.MoveNext()) yield return find.Current; way = _bwWay;
                }
                if (way == null || !On()) { end = "no way towards it"; break; }
                Vector3 goal = way[way.Count - 1]; var walk = OwnWalk(g, way, to.normalized, 60f, On); while (walk.MoveNext()) yield return walk.Current;
                if (g == null) yield break; if (On() && Flat(g.GetPosition() - at).magnitude < 1.5f) { end = "she gets no further"; break; }
            }
            if (g == null) yield break; _poSleepy = false; bool on = On();
            Log.LogInfo("[Bed] " + (!on ? "her walk to the bed is broken off" : end == null ? "she is at the house" : "she doesn't get to that house: " + end)); if (on && end != null && !gone) _bwNo.Add(bed);
            if (_tlRun == me) _tlRun = null; _drNext = Time.time + (end == null ? 0.2f : 3f);
        }

        /// <summary>From DrowsyTick: sleepy for a while and no bed. True: she lies down where she is.</summary>
        private bool BwGround(Giantess g)
        {
            if (TinyClipOf("hwc_lie_ground") == null || TinyClipOf(AsClips[0]) == null || TinyClipOf(AsClips[1]) == null || _mxCud > Time.time) return false;
            if (!NiRoom(g, true, out float yaw, out string why)) { if (_debug.Value) Log.LogInfo("[Bed] she would lie down here, but no room: " + why); return false; }
            Vector3 at = g.GetPosition(), dir = Quaternion.Euler(0f, yaw, 0f) * Flat(g.transform.forward).normalized; for (float d = -0.7f; d <= 0.95f; d += 0.2f) if (Mathf.Abs(TmFloor(at + dir * d * HipUnit(g), at.y + 0.3f) - at.y) > 0.12f) return false;   // (upstairs: not over the stairs)
            _tmFollow = false; _tlRun = StartCoroutine(BwLieRun(g, yaw)); return true;
        }

        private IEnumerator BwLieRun(Giantess g, float yaw)
        {
            yield return null; Log.LogInfo("[Bed] no bed for her: she lies down on the ground");
            if (Mathf.Abs(yaw) > 10f) { var turn = HtTurn(g, Quaternion.Euler(0f, yaw, 0f) * Flat(g.transform.forward).normalized); while (turn.MoveNext()) yield return turn.Current; }
            if (g == null || TmBusy || _tkGraph.IsValid() || !TmFree() || _tmCome) { _tlRun = null; yield break; }
            HoldFidgets(g); FoursLimbs(g, true); _tkClose = true; _asGround = true; _asRises = false; NiMeasure(g); _niAll = 0f;
            _tkGraph = PlayableGraph.Create("HWC.LieSmall"); _tkGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime); var mix = AnimationMixerPlayable.Create(_tkGraph, 3); var c = new AnimationClipPlayable[3]; string[] names = { AsClips[0], AsClips[1], "hwc_lie_ground" };
            for (int i = 0; i < 3; i++) { c[i] = AnimationClipPlayable.Create(_tkGraph, TinyClipOf(names[i])); c[i].SetApplyFootIK(false); c[i].SetApplyPlayableIK(false); c[i].SetSpeed(0); _tkGraph.Connect(c[i], 0, mix, i); mix.SetInputWeight(i, i == 2 ? 1f : 0f); }
            _tkOut = AnimationPlayableOutput.Create(_tkGraph, "lie", g.animator); _tkOut.SetSourcePlayable(mix); _tkOut.SetWeight(0f); _tkGraph.Play(); bool Ok() => g != null && IsTiny(g) && _tkGraph.IsValid();
            for (float t = 0.3f; t < NiDown + 0.8f; t += Time.deltaTime)
            {
                if (!Ok()) { _tlRun = null; yield break; } HoldFidgets(g); float w = Mathf.SmoothStep(0f, 1f, (t - 0.3f) / 0.5f), k = Mathf.SmoothStep(0f, 1f, (t - NiDown) / 0.8f); if (t > 2.4f) AsStill(g);
                c[2].SetTime(Mathf.Min(t, NiDown)); mix.SetInputWeight(2, 1f - k); mix.SetInputWeight(0, k); _tkOut.SetWeight(w); _niAll = w; yield return null;
            }
            mix.SetInputWeight(2, 0f); mix.SetInputWeight(0, 1f); _poDrowsy = 0f; Log.LogInfo("[Bed] asleep on the ground");
            var sleep = AsGroundRun(g, mix, c); while (sleep.MoveNext()) yield return sleep.Current;
        }
    }
}
