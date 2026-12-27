using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Growing by the stone, she doesn't just stand there: as in a mission she takes a walk now and then (LobbyWalk), straight through what breaks.
    /// Round solid things, the stone and you (the twins have a bubble); never far from her own place. With you on her palms too. A growth stage or midnight stops her first.
    /// </summary>
    public partial class PokeRunner
    {
        private const float SrNear = 1.2f, SrFar = 4.5f;   // hip heights
        private const float SrBig = 20f;   // hip height (m) from which she is a giantess even here: shorter walks in her measure, over the stone and through the unseen walls at the edge
        private const float SrRange = 55f;   // metres round her own place (or 2.5 hip heights)
        private static readonly Collider[] SrHits = new Collider[384];
        private float _srAt, _srBreakAt; private int _srTries;

        /// <summary>Every frame while she grows; free: nothing else is going on with her.</summary>
        private void StoneStroll(Giantess g, bool free, bool climbed)
        {
            if (Walking(g))
            {
                _srAt = Time.time + Random.Range(5f, 11f); _srTries = 0;
                StoneBreaks(g); return;
            }
            if (!free || HhBusy || climbed || _sgRush > 0 || _gpWait != null || _utG != null || !IsGrown(g) || !_walkOn.Value) { _srAt = Mathf.Max(_srAt, Time.time + 4f); return; }   // (nor between the quick stages of a poured potion)
            if (!(_trG is null) || Time.time < _srAt) return;
            _srAt = Time.time + 0.15f;   // one look at a time, until a way is found
            float u = HipUnit(g); Vector3 at = g.GetPosition(), home = _walkHome[g].pos; bool big = u > SrBig; float range = Mathf.Max(SrRange, Mathf.Min(2.5f * u, 160f));
            if (!_ptOpen && HhWish(g) && StompSome(g, pick: true)) return;
            if (_srTurn && !_ptOpen) { _srTurn = false; StoneTurnAbout(g); return; }
            float turn = Random.Range(-1f, 1f); turn *= Mathf.Abs(turn) * 180f;
            Vector3 dir = Quaternion.Euler(0f, turn, 0f) * g.transform.forward, away = Flat(at - home);
            if (away.magnitude > 0.6f * range && Vector3.Dot(dir, away) > 0f) dir = -dir;
            Vector3 to = at + Flat(dir).normalized * Random.Range(SrNear, SrFar) * u;
            if (big)
            {   // the lobby is only a few steps wide for her: some place in it, rather than some way that mostly ends outside
                float best = -1f;
                for (int i = 0, looks = 0; i < 20 && looks < 3; i++)
                {
                    Vector2 c = Random.insideUnitCircle * range; Vector3 p = home + new Vector3(c.x, 0f, c.y); p.y = at.y; float len = Flat(p - at).magnitude; if (len < 0.4f * u || len > 2.2f * u) continue;
                    float k = Random.value - Vector3.Angle(g.transform.forward, Flat(p - at)) / 360f; if (k <= best) continue; looks++; if (!SrClear(g, at, p, u, out _srWhy)) continue;
                    best = k; to = p;
                }
            }
            if (Flat(to - home).magnitude > range || !SrClear(g, at, to, u, out _srWhy))
            {
                if (++_srTries >= 14) { _srTries = 0; if (TripMaybe(g)) return; Log.LogInfo($"[Stone] she would like to walk, but finds no way ({_srWhy ?? "too far"}): she turns about"); _srTurn = true; _srAt = Time.time + Random.Range(0f, 2f); }
                return;
            }
            if (TripMaybe(g)) return;
            var w = EnsureWalk(g.aiLogic); if (w == null) return;
            var o = new LobbyWalk.Order { to = to }; o.legs.Add(new LobbyWalk.Leg { pts = { to } }); TripStance(g);
            g.aiLogic.QueueBehaviour(new GiantessAI.BehaviourPayload(w, (object)o)); _srAt = Time.time + 6f; _srTries = 0; _srTurn = Random.value < 0.3f;   // (sometimes she only looks round next)
            Log.LogInfo($"[Stone] she takes a walk: {Flat(to - at).magnitude:0} m ({Flat(to - at).magnitude / u:0.0} hip heights), {Flat(to - home).magnitude:0} m from her place");
        }

        private bool _srTurn; private string _srWhy;

        /// <summary>Beyond the unseen walls round the lobby, as seen from her own place: you could never get there. (In doubt: yes.)</summary>
        private static bool OutOfTown(Giantess g)
        {
            if (!_walkHome.TryGetValue(g, out var h)) return false;
            Vector3 at = g.GetPosition(), way = Flat(at - h.pos); if (way.magnitude > 120f) return true;
            foreach (float up in new[] { 2f, 6f, 12f })
            {
                Vector3 a = h.pos + Vector3.up * up, b = at + Vector3.up * up;
                foreach (var hit in Physics.RaycastAll(a, (b - a).normalized, (b - a).magnitude, ~0, QueryTriggerInteraction.Ignore)) if (hit.collider.name.StartsWith("OOB", System.StringComparison.Ordinal)) return true;
            }
            return false;
        }

        /// <summary>On the spot, some way round.</summary>
        private void StoneTurnAbout(Giantess g)
        {
            var w = EnsureWalk(g.aiLogic); if (w == null) return;
            float a = Random.Range(45f, 140f) * (Random.value < 0.5f ? -1f : 1f);
            var o = new LobbyWalk.Order { to = g.GetPosition(), face = Quaternion.Euler(0f, a, 0f) * Quaternion.LookRotation(Flat(g.transform.forward)) };
            g.aiLogic.QueueBehaviour(new GiantessAI.BehaviourPayload(w, (object)o)); _srAt = Time.time + 6f;
            Log.LogInfo($"[Stone] she turns about: {a:0} degrees");
        }

        /// <summary>Ground all the way, and nothing solid higher than she steps over. What breaks is no obstacle.</summary>
        private bool SrClear(Giantess g, Vector3 from, Vector3 to, float u, out string why, bool overYou = false)
        {
            why = null; Vector3 way = Flat(to - from), dir = way.normalized; float len = way.magnitude, last = float.NaN; int n = Mathf.CeilToInt(len / (0.25f * u));
            var pl = PlayerDriver.LocalPlayer;
            if (!GpOn && !overYou && pl != null) { Vector3 d = Flat(pl.transform.position - from); float along = Vector3.Dot(d, dir); if (along > 0f && along < len + 0.8f * u && (d - dir * along).magnitude < 0.6f * u) { why = "you"; return false; } }
            bool big = u > SrBig;
            if (_stone != null && big) { if (Flat(_stone.transform.position - to).magnitude < 0.3f * Mathf.Min(u, 60f)) { why = "the stone"; return false; } }   // over it, never on it
            else if (_stone != null) { Vector3 d = Flat(_stone.transform.position - from); float along = Mathf.Clamp(Vector3.Dot(d, dir), 0f, len); if ((d - dir * along).magnitude < Mathf.Min(0.35f * u, d.magnitude * 0.95f)) { why = "the stone"; return false; } }
            int mask = ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer);
            for (int i = 1; i <= n + 1; i++)
            {
                Vector3 p = from + dir * Mathf.Min(i * 0.25f * u, len + (u > SrBig ? 0.05f : 0.2f) * u);
                if (!Physics.Raycast(p + Vector3.up * 100f, Vector3.down, out var ground, 400f, 1 << AttachToGroundBase.groundLayer, QueryTriggerInteraction.Ignore)) { why = "the edge"; return false; }
                p.y = ground.point.y; if (!float.IsNaN(last) && Mathf.Abs(p.y - last) > 0.2f * u) { why = "too steep"; return false; }
                last = p.y;
                int hits = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * 0.45f * u, p + Vector3.up * 1.7f * u, 0.22f * u, SrHits, mask, QueryTriggerInteraction.Ignore);
                if (hits == SrHits.Length) { why = "too much there"; return false; }
                for (int h = 0; h < hits; h++)
                {
                    var c = SrHits[h]; if (big && c.name.StartsWith("OOB", System.StringComparison.Ordinal) || WalkIgnores(c) || IsHers(c, g) || c.name.StartsWith("HWC.", System.StringComparison.Ordinal)) continue;
                    var d = c.GetComponentInParent<DestructibleParent>();
                    if (c.GetComponentInParent<Giantess>() != null || _shHouse != null && d == _shHouse) continue;   // the twins: right through them
                    if (_destroyWhenGrown && (d != null && !d.undestructible || c.GetComponentInParent<HouseBuildingData>() != null)) continue;
                    why = c.name; return false;
                }
            }
            return true;
        }
    }
}
