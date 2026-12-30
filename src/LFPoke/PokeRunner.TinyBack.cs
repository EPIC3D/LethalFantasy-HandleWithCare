using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LFPoke
{
    /// <summary>Small Akipo among things standing close together (a barrel between crates, a table): she got in, but touches one of them now, and every way out looks blocked. She goes back the way she came. Prefix `_bk`.</summary>
    public partial class PokeRunner
    {
        private const int BkDirs = 12, BkTight = 4, BkOpen = 6;   // ways looked at; fewer clear ones than this: she is stuck; so many: room enough to go on from there
        private readonly List<Vector3> _bkWay = new List<Vector3>(); private float _bkNext;   // where she walked last, the newest at the end

        /// <summary>Every step of hers.</summary>
        private void BkMark(Vector3 p)
        {
            int n = _bkWay.Count; float far = n == 0 ? 9f : Flat(p - _bkWay[n - 1]).magnitude; if (far < 0.2f) return;
            if (far > 1f) _bkWay.Clear();   // (put somewhere else)
            _bkWay.Add(p); if (_bkWay.Count > 40) _bkWay.RemoveAt(0);
        }

        /// <summary>How many ways are clear from here, of 12.</summary>
        private static int BkClear(Giantess g, Vector3 p)
        {
            int n = 0; for (int i = 0; i < BkDirs; i++) { Vector3 q = p + Quaternion.Euler(0f, i * 360f / BkDirs, 0f) * Vector3.forward * 0.9f; q.y = TmFloor(q, p.y + TmStep); if (TmClear(g, p, q)) n++; }
            return n;
        }

        /// <summary>Nothing else goes on: is she stuck here? True: she is on her way out.</summary>
        private bool BkTry(Giantess g, bool comes)
        {
            if (Time.time < _bkNext || _tlRun != null && !_tgIdle || !TmFree() || TmBusy || _tkGraph.IsValid() || _szMul != 1f || _tinyEnd || InputTaken) return false;
            _bkNext = Time.time + 4f; Vector3 at = g.GetPosition(); at.y = TmFloor(at, at.y + 0.3f); int here = BkClear(g, at); if (here >= BkTight) return false; string why = _tmWhy;
            // back along her own steps, to the first place with room round it
            var way = new List<Vector3>(); bool found = false; int k = _bkWay.Count - 1; string how = "back the way she came";
            if (k >= 0 && Flat(_bkWay[k] - at).magnitude < 1f && Mathf.Abs(_bkWay[k].y - at.y) < 0.6f)
                for (; k >= 0 && !found; k--)
                {
                    Vector3 p = _bkWay[k]; p.y = TmFloor(p, p.y + 0.3f); if (Flat(p - at).magnitude < 0.15f) { way.Clear(); continue; }
                    way.Add(p); found = Flat(p - at).magnitude > 0.4f && BkClear(g, p) >= BkOpen;
                }
            if (!found)
            {   // (put down here, or she was here before the things were): the nearest place with room, no wall between
                way.Clear(); how = "to the nearest free place";
                foreach (float r in new[] { 0.5f, 0.8f, 1.2f, 1.7f, 2.3f })
                {
                    for (int i = 0; i < 16 && !found; i++)
                    {
                        Vector3 p = at + Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward * r; p.y = TmFloor(p, at.y + TmStep); if (Mathf.Abs(p.y - at.y) > TmStep || BkWall(g, at, p) || BkClear(g, p) < BkOpen) continue;
                        way.Add(p); found = true;
                    }
                    if (found) break;
                }
            }
            Log.LogInfo($"[Tiny] stuck between things ({here} of {BkDirs} ways clear; {why}): " + (found ? $"{how}, {Flat(way[way.Count - 1] - at).magnitude:0.0} m" : "no way out")); if (!found) { _bkNext = Time.time + 20f; return false; }
            if (_tlRun != null) { _tgStop = true; _bkNext = Time.time + 1f; return false; }   // (first she ends what she passes the time with)
            _tlRun = StartCoroutine(BkRun(g, way, comes)); return true;
        }

        /// <summary>Something as high as her chest between the two (tables and barrels are lower).</summary>
        private static bool BkWall(Giantess g, Vector3 a, Vector3 b)
        {
            Vector3 o = a + Vector3.up * 1.25f, d = b + Vector3.up * 1.25f - o; int n = Physics.RaycastNonAlloc(o, d.normalized, TmHits, d.magnitude + 0.15f, ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) { var c = TmHits[i].collider; if (!c.name.StartsWith("HWC.", System.StringComparison.Ordinal) && !WalkIgnores(c) && c.GetComponentInParent<Giantess>() != g) return true; }
            return false;
        }

        private IEnumerator BkRun(Giantess g, List<Vector3> way, bool comes)
        {
            yield return null; int leg = 0; Vector3 end = way[way.Count - 1]; bool On() => g != null && TmFree() && !_tinyEnd;
            _tmGoing = false; _tmFace = Flat(end - g.GetPosition()).normalized; _tmStop = 0.15f; _tmGoal = way[0]; _tmThrough = way.Count > 1; yield return null; yield return null;
            for (float t = 0f; t < 12f && On() && (_tmGoing || TmBusy); t += Time.deltaTime)
            {   // (no look at what is between: she came this way)
                if (leg < way.Count - 1 && Flat(way[leg] - g.GetPosition()).magnitude < 0.3f) { _tmGoal = way[++leg]; _tmThrough = leg < way.Count - 1; _tmPick = 0f; }
                yield return null;
            }
            _tmThrough = false; _tmGoal = null; _tmStop = -1f; for (float t = 0f; t < 1.5f && TmBusy; t += Time.deltaTime) yield return null;
            _tmArrived = false; _tlRun = null; if (g == null) yield break;
            Vector3 at = g.GetPosition(); at.y = TmFloor(at, at.y + 0.3f); Log.LogInfo($"[Tiny] out: {BkClear(g, at)} of {BkDirs} ways clear, {Flat(end - at).magnitude:0.0} m from the free place");
            _tmPlan = 0f; _tmNoWait = 3f; _tmNo = false; if (comes) _tmCome = true;   // (and now to you)
            // what she gave up for want of a way
            _toHomeNext = Mathf.Min(_toHomeNext, Time.time + 5f);
        }
    }
}
