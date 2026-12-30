using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo walks: she follows you (the walk key twice, as when she is big) or comes to you (once, when you can't reach her). A plain
    /// walk (Mixamo) on the spot, never a run; this moves her, at the speed her steps make. She goes straight to you where she can, else the way
    /// you went yourself (doors and stairs too). The game's own steps are far too heavy for this size.
    /// </summary>
    public partial class PokeRunner
    {
        private const float TmNear = 1.3f, TmFar = 3.4f, TmBrisk = 1.35f, TmTurn = 200f;   // she stops / sets off this far from you (m); far behind she walks this much brisker; degrees a second
        // of the clip, per metre of hip height: metres a second as it is, metres in one cycle (two steps)
        private const float TmWalkV = 1.22f, TmWalkLen = 1.43f;   // (Mixamo's "Female Walk")
        private const float TmCrumb = 0.5f, TmStep = 0.5f; private const int TmMost = 600;

        private struct TmPoint { public Vector3 p; public bool gap; }   // gap: you didn't walk there from the point before
        private readonly List<TmPoint> _tmTrail = new List<TmPoint>();
        private bool _tmFollow, _tmCome, _tmGoing, _tmNo; private float _tmV, _tmW, _tmCycle, _tmPick, _tmPlan, _tmLogAt, _tmTurnW, _tmY = float.NaN, _tmYv, _tmStop = -1f;
        private Vector3 _tmTo, _tmFace, _tmWas; private Vector3? _tmGoal; private bool _tmHasTo, _tmArrived, _tmThrough; private float _tmWait, _tmWasAt;   // goal, face: sent to a spot, to stand like that there
        private PlayableGraph _tmGraph; private AnimationClipPlayable _tmWalk; private AnimationPlayableOutput _tmOut;
        private float _tmTapAt = -1f;

        private bool TmBusy => _tmGraph.IsValid();

        // ---- setting off and coming to a stop: clips of their own ("Female Start / Stop Walking"), at the speed their feet make
        private static readonly Vector2[] TmStartWay = { new Vector2(0.3f, 0f), new Vector2(0.49f, 0.08f), new Vector2(0.69f, 0.14f), new Vector2(0.88f, 0.3f), new Vector2(1.08f, 0.57f), new Vector2(1.28f, 0.82f), new Vector2(1.47f, 1.11f), new Vector2(1.67f, 1.45f), new Vector2(1.87f, 1.76f), new Vector2(2.07f, 2.03f) },
            TmStopWay = { new Vector2(-0.2f, -0.26f), new Vector2(0f, 0f), new Vector2(0.29f, 0.38f), new Vector2(0.58f, 0.73f), new Vector2(0.86f, 1.06f), new Vector2(1.15f, 1.33f), new Vector2(1.34f, 1.43f), new Vector2(1.53f, 1.52f) };   // seconds, metres (hips at 1.04 m)
        private const float TmStartFrom = 0.4f, TmStartLen = 1.87f, TmStopLen = 1.53f, TmStopRun = 1.52f, TmClipHip = 1.04f, TmJoin = 0.46f;   // join: where in the walk's cycle both of them fit on (mirrored: half a cycle later)
        private int _tmSet; private float _tmT, _tmFit = 1f, _tmYouV; private Vector3 _tmYou; private bool _tmMirror;   // 0 walks, 1 sets off, 2 comes to a stop
        private AnimationMixerPlayable _tmMix; private readonly AnimationClipPlayable[] _tmClip = new AnimationClipPlayable[6]; private readonly float[] _tmBlend = new float[6];
        // ---- turning on the spot (Mixamo, 90 degrees a round; clips 4 left, 5 right): as many rounds as the angle needs
        private const float TmSpinRate = 1.45f, TmSpinMin = 25f; private int _tmSpin; private bool _tmSpinOn; private float _tmSpinT, _tmSpinLen;
        /// <summary>True: she is stepping round towards that direction; this frame's share is done.</summary>
        private bool TmSpin(Giantess g, Vector3 dir, float dt)
        {
            if (_tmSet != 0 || _tmV > 0.12f || dir.sqrMagnitude < 1e-4f || Time.time < _poBrisk) { _tmSpinOn = false; return false; }
            float off = Vector3.SignedAngle(Flat(g.transform.forward), dir, Vector3.up);
            if (!_tmSpinOn)
            {
                if (Mathf.Abs(off) < TmSpinMin) return false; var clip = TinyClipOf(off < 0f ? "hwc_turn_left" : "hwc_turn_right"); if (clip == null) return false;
                _tmSpinOn = true; _tmSpin = off < 0f ? 4 : 5; _tmSpinT = 0f; _tmSpinLen = clip.length * Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(off) / 90f));
            }
            if (Mathf.Abs(off) > 120f && off < 0f != (_tmSpin == 4)) off += off < 0f ? 360f : -360f;   // (you go on behind her back: the way round she has begun)
            float left = _tmSpinLen - _tmSpinT, step = dt * TmSpinRate; _tmSpinT += step;
            float by = left > step ? off * step / left : off; g.SetRotation(Quaternion.AngleAxis(Mathf.Clamp(by, -260f * dt, 260f * dt), Vector3.up) * g.GetRotation()); if (left <= step) _tmSpinOn = false; return true;
        }
        private bool TmStopping => _tmSet == 2 && _tmT < TmStopLen;
        private static float TmSpeed(Vector2[] way, float t)
        {
            float At(float s) { if (s <= way[0].x) return way[0].y; for (int i = 1; i < way.Length; i++) if (s <= way[i].x) return Mathf.Lerp(way[i - 1].y, way[i].y, (s - way[i - 1].x) / (way[i].x - way[i - 1].x)); return way[way.Length - 1].y; }
            return (At(t + 0.1f) - At(t - 0.1f)) / 0.2f;
        }

        private static Dictionary<string, AnimationClip> _tmClips;
        private static AnimationClip TinyClipOf(string name)
        {
            if (_tmClips == null)
            {
                _tmClips = new Dictionary<string, AnimationClip>();
                try
                {
                    using (var s = typeof(PokeRunner).Assembly.GetManifestResourceStream("hwc_tiny.bundle"))
                        if (s != null)
                        {
                            var data = new byte[s.Length]; int n = 0, k; while (n < data.Length && (k = s.Read(data, n, data.Length - n)) > 0) n += k;
                            var b = AssetBundle.LoadFromMemory(data);
                            if (b != null) foreach (var c in b.LoadAllAssets<AnimationClip>()) _tmClips[c.name] = c;
                        }
                }
                catch (System.Exception e) { Log.LogWarning("[Tiny] clips: " + e.Message); }
                Log.LogInfo("[Tiny] clips: " + (_tmClips.Count == 0 ? "missing" : string.Join(", ", _tmClips.Values.Select(c => $"{c.name} {c.length:0.0} s"))));
            }
            return _tmClips.TryGetValue(name, out var clip) ? clip : null;
        }

        // ---- the key
        /// <summary>One tap: up into your arms, or (out of reach) come here. Two: follow me / stay here.</summary>
        private void TinyTap()
        {
            if (_hcOn || _bsOn) return;
            if (TinyInArms)
            {
                var bed = BedAimed(); var pl = PlayerDriver.LocalPlayer; Seat seat = default; bool on = bed != null && pl != null && !_tinyEnd && !(_twAt > 0f) && BedSeat(bed, pl.transform.position, out seat); var g = TinyHeld;
                if (bed != null && !on) Log.LogInfo($"[Tiny] no place for her on {bed.name}: {_siBeds.Count} beds near, {_siSeats.Count} seats, scale {bed.lossyScale}");
                bool asleep = AsHeld; if (asleep) { _poDoze = _dozeK = 0f; _asArms = false; }
                TinyDrop(); if (on && _tlRun == null) BedPut(g, seat, asleep); else if (asleep) { Log.LogInfo("[Bed] on her feet: she wakes up"); TinyGesture(g, "hwc_yawn", ExpressionEnum.Happy, ExpressionEnum.MouthA); } return;
            }
            if (Pocket) { if (TinyCanLift()) TinyLift(); return; }   // (so small she goes nowhere)
            if (_tmTapAt >= 0f) { _tmTapAt = -1f; TinyFollowToggle(); return; }
            _tmTapAt = Time.unscaledTime;
        }
        private void TinyTapTick()
        {
            if (_tmTapAt < 0f || Time.unscaledTime - _tmTapAt <= WalkTwice) return;
            _tmTapAt = -1f; if (TinyInArms || _tinyBusy) return;
            if (TinyCanLift()) { TinyLift(); return; }
            if (!TmFree()) return;
            _tmCome = true; _tmNo = false; _tmPlan = 0f; CallWhistle(1.08f); Log.LogInfo("[Tiny] come here"); TinyNodYes(1.4f);
        }
        private void TinyFollowToggle()
        {
            if (_tinyBusy || _twAt > 0f) return;
            if (AsLying) { OwnReset(); _tmFollow = _tmCome = true; _tmNo = false; _tmPlan = 0f; CallWhistle(1.2f); Log.LogInfo("[Tiny] she wakes up and follows you"); return; }
            if (_loOn) { LvNo(); return; }
            OwnReset(); _tmFollow = !_tmFollow; if (_tmFollow) CallWhistle(1.2f); _tmCome = false; _tmNo = false; _tmPlan = 0f;
            Log.LogInfo(_tmFollow ? "[Tiny] she follows you" : "[Tiny] she stays here");
            TinyNodYes(1.4f); TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 2.5f);
        }

        private bool TmFree() => !TinyInArms && !GpOn && !_tinyBusy && !_rpOn && _twAt < 0f && PlayerDriver.LocalPlayer != null;

        // ---- where you went
        private void TmTrail()
        {
            var pl = PlayerDriver.LocalPlayer; if (pl == null) return;
            Vector3 p = pl.transform.position; int n = _tmTrail.Count;
            if (n > 0 && (p - _tmTrail[n - 1].p).sqrMagnitude < TmCrumb * TmCrumb) return;
            if (pl.footGrabbed || !pl.controller.m_Grounded) return;
            float floor = TmFloor(p, p.y + 0.3f); if (Mathf.Abs(floor - p.y) > 0.4f) return;   // on somebody, or on a thing
            p.y = floor;
            _tmTrail.Add(new TmPoint { p = p, gap = n == 0 || (p - _tmTrail[n - 1].p).magnitude > 2f });
            if (_tmTrail.Count > TmMost) { _tmTrail.RemoveAt(0); _tmTrail[0] = new TmPoint { p = _tmTrail[0].p, gap = true }; }
        }

        /// <summary>The boards or the ground at p, looking down from there.</summary>
        private static float TmFloor(Vector3 p, float from) { float ground = AttachToGroundBase.GetGroundPosition(p).y, f = TinyFloorAt(p, from, ground); return float.IsNaN(f) ? ground : f; }

        private static readonly RaycastHit[] TmHits = new RaycastHit[32]; private static Collider _tmIn; private static float _tmRise; private static string _tmWhy => _tmIn != null ? "in the way: " + _tmIn.name : $"a step of {_tmRise:0.00}";   // (for the log: what TmClear met last)
        /// <summary>Straight there on her feet: nothing in between, no step too high.</summary>
        private static bool TmClear(Giantess g, Vector3 a, Vector3 b)
        {
            Vector3 d = Flat(b - a); float len = d.magnitude; if (len < 0.05f) return Mathf.Abs(a.y - b.y) < TmStep;
            d /= len; float y = a.y; int n = Mathf.CeilToInt(len / 0.4f); Vector3 q = a; bool low = Tall && TallFits(a); if (Tall && !low && !TallFits(b)) return false;   // (too tall for a house; already in one: only out again)
            for (int i = 1; i <= n; i++)
            {
                Vector3 p = a + d * (len * i / n); p.y = y; float f = TmFloor(p, y + TmStep);
                if (Mathf.Abs(f - y) > TmStep) { _tmIn = null; _tmRise = f - y; return false; }
                if (f - y > 0.25f) { var on = TmOnThing(new Vector3(p.x, f, p.z)); if (on != null) { _tmIn = on; return false; } }   // (she doesn't walk over beds and boxes)
                y = f; if (low && !TallFits(new Vector3(p.x, y, p.z))) return false;
                if (i % 5 != 0 && i != n) continue;
                p.y = y; Vector3 o = q + Vector3.up * 0.2f, way = p - q; q = p;   // (piece by piece, along the slope)
                int hits = Physics.CapsuleCastNonAlloc(o + Vector3.up * 0.55f, o + Vector3.up * (low ? 2.6f : 1.2f), low ? 0.3f : 0.18f, way.normalized, TmHits, way.magnitude, ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer), QueryTriggerInteraction.Ignore);
                for (int h = 0; h < hits; h++) { var c = TmHits[h].collider; if (!c.name.StartsWith("HWC.", System.StringComparison.Ordinal) && !WalkIgnores(c) && c.GetComponentInParent<Giantess>() != g && !DoorPass(c) && !(i <= 5 && TmHits[h].distance <= 0f && TmOutOf(c, a, d))) { _tmIn = c; return false; } }
            }
            return Mathf.Abs(y - b.y) < TmStep;
        }

        /// <summary>What she would stand on here, if that is a bed or some small thing, and no floor or stairs.</summary>
        private static Collider TmOnThing(Vector3 p)
        {
            if (!Physics.Raycast(p + Vector3.up * 0.1f, Vector3.down, out var h, 0.2f, ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer), QueryTriggerInteraction.Ignore)) return null;
            var c = h.collider; return c.name.StartsWith("Bed_0", System.StringComparison.Ordinal) || Mathf.Max(c.bounds.size.x, c.bounds.size.z) < 1.6f && c.GetComponentInParent<DestructibleProp>() != null ? c : null;
        }

        private static readonly RaycastHit[] TmWalls = new RaycastHit[24];
        /// <summary>A wall (or anything else that is nobody's body) between this spot, at the height of her chest, and there.</summary>
        private static bool TmWall(Vector3 spot, Vector3 there)
        {
            Vector3 a = spot + Vector3.up * 1f, d = there - a; int n = Physics.RaycastNonAlloc(a, d.normalized, TmWalls, d.magnitude, ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) { var c = TmWalls[i].collider; if (!c.name.StartsWith("HWC.", System.StringComparison.Ordinal) && !WalkIgnores(c) && c.GetComponentInParent<Giantess>() == null && c.GetComponentInParent<PlayerDriver>() == null) return true; }
            return false;
        }

        /// <summary>She stands in a giant foot (it was put down on her, or she came too near): it is in the way whichever way she looks. Away from its middle she may always go. The same with a small thing (a barrel, a stool), not with a wall or a table.</summary>
        private static bool TmOutOf(Collider c, Vector3 a, Vector3 d) => (c.GetComponentInParent<Giantess>() != null || Mathf.Max(c.bounds.size.x, c.bounds.size.z) < 1.3f) && Vector3.Dot(d, Flat(a - c.bounds.center)) > 0f;

        private static readonly Collider[] TmOver = new Collider[32];
        /// <summary>A twin's body where she stands (or would stand).</summary>
        private static Collider TmInBody(Giantess g, Vector3 p)
        {
            int n = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * 0.4f, p + Vector3.up * 1.4f, 0.2f, TmOver, ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) { var x = TmOver[i].GetComponentInParent<Giantess>(); if (x != null && x != g && !TmOver[i].name.StartsWith("HWC.", System.StringComparison.Ordinal)) return TmOver[i]; }
            return null;
        }

        /// <summary>Part of a scene (`_tlRun` stays its own): if she stands in a twin's foot, a few steps out of it, and she turns to it again.</summary>
        private System.Collections.IEnumerator TmStepOff(Giantess g)
        {
            if (g == null || TmBusy || _tkGraph.IsValid() || !TmFree()) yield break;
            Vector3 at = g.GetPosition(); at.y = TmFloor(at, at.y + 0.3f); Vector3 aside = at; TmAround(g, ref aside, 2f); var c = TmInBody(g, at); if (c == null && Flat(aside - at).magnitude < 0.05f) yield break;
            Vector3 mid = c != null ? c.bounds.center : at - Flat(aside - at), away = Flat(aside - at); if (away.magnitude < 0.05f) away = Flat(at - mid); if (away.magnitude < 0.01f) away = -g.transform.forward; away = Flat(away).normalized;
            Vector3 spot = default; bool found = false;
            foreach (float r in new[] { 0.9f, 1.3f, 1.8f })
            {
                foreach (float a in new[] { 0f, 25f, -25f, 50f, -50f, 80f, -80f, 115f, -115f, 150f, -150f, 180f })
                {
                    Vector3 p = at + Quaternion.AngleAxis(a, Vector3.up) * away * r; p.y = TmFloor(p, at.y + TmStep); Vector3 q = p; TmAround(g, ref q, 1f);
                    if ((q - p).magnitude > 0.05f || TmInBody(g, p) != null || !TmClear(g, at, p)) continue; spot = p; found = true; break;
                }
                if (found) break;
            }
            Log.LogInfo($"[Tiny] she stands in {(c != null ? c.name : "a foot")}: " + (found ? $"{Flat(spot - at).magnitude:0.0} m out of it" : "no way out; " + _tmWhy)); if (!found) yield break;
            bool On() => g != null && !_tmCome && TmFree();
            var walk = OwnWalk(g, new List<Vector3> { spot }, Flat(mid - spot).normalized, 8f, On); while (walk.MoveNext()) yield return walk.Current;
        }

        /// <summary>The point to walk at now: you, or the farthest point of your way she can see.</summary>
        private bool TmAim(Giantess g, Vector3 at, Vector3 you)
        {
            Vector3 goal = you; goal.y = TmFloor(you, you.y + 0.3f);
            if (Mathf.Abs(goal.y - you.y) < 1.2f && Flat(goal - at).magnitude < 20f && TmClear(g, at, goal)) { _tmTo = goal; return true; }
            // what lies behind her already
            for (int i = _tmTrail.Count - 1; i >= 0; i--)
                if (Flat(_tmTrail[i].p - at).magnitude < 0.5f && Mathf.Abs(_tmTrail[i].p.y - at.y) < TmStep) { _tmTrail.RemoveRange(0, i + 1); break; }
            if (_tmTrail.Count > 0)
            {
                foreach (int i in new[] { 10, 5, 2, 1 }) if (i < _tmTrail.Count && TmClear(g, at, _tmTrail[i].p)) { _tmTrail.RemoveRange(0, i); _tmTo = _tmTrail[0].p; return true; }
                Vector3 p = _tmTrail[0].p; float far = Flat(p - at).magnitude;
                if (!_tmTrail[0].gap && far < 2f && p.y - at.y < 0.8f && (!Tall || TallFits(p) || !TallFits(at) && TallFits(you)) || TmClear(g, at, p)) { _tmTo = p; return true; }   // (you walked it: so can she)
            }
            if (Time.time < _tmPlan) return false;
            if (Flat(you - _tmNoAt).magnitude > 2f) _tmNoWait = 3f;   // (a search costs time: the same place again and again only rarely)
            _tmPlan = Time.time + _tmNoWait;
            for (int i = _tmTrail.Count - 1, k = 0; i >= 0 && k < 12; i -= Mathf.Max(1, _tmTrail.Count / 12), k++)
                if (TmClear(g, at, _tmTrail[i].p)) { _tmTrail.RemoveRange(0, i); _tmTo = _tmTrail[0].p; return true; }
            if (Flat(you - at).magnitude < WalkMax && WalkPlan(g, you, true, out var o, out var why))
            {   // around the houses, over the ground
                var way = new List<TmPoint>(); foreach (var l in o.legs) foreach (var q in l.pts) if (Flat(q - at).magnitude > 0.3f) way.Add(new TmPoint { p = q });
                if (way.Count > 0) { _tmTrail.Clear(); for (int i = 0; i < way.Count; i++) _tmTrail.Add(way[i]); _tmTrail.Add(new TmPoint { p = goal, gap = true }); _tmTo = way[0].p; Log.LogInfo($"[Tiny] finds a way: {way.Count} corners"); return TmClear(g, at, _tmTo); }
            }
            _tmNoAt = you; _tmNoWait = Mathf.Min(_tmNoWait * 2f, 30f);
            return false;
        }
        private Vector3 _tmNoAt; private float _tmNoWait = 3f;

        /// <summary>Every frame while she is small (Update).</summary>
        private void TinyWalkTick(Giantess g)
        {
            TinyTapTick();
            if (TinyInArms) { _tmTrail.Clear(); _bkWay.Clear(); return; }
            TmTrail();
            var pl = PlayerDriver.LocalPlayer; float dt = Time.deltaTime; if (dt <= 0f) return;
            bool kiss = _tmStop > 0f, may = (TmFree() || _lpOn && GpMini && _gpStep == Gp.Up && _tmGoal != null) && !Pocket && !InputTaken && !_tpTouch && Time.time >= _poHold && (kiss || _tlRun == null);
            Vector3 at = g.GetPosition(), you = _tmGoal ?? (pl != null ? pl.transform.position : at), d = Flat(you - at); float far = d.magnitude, up = Mathf.Abs(you.y - at.y), near = kiss ? _tmStop : Tall ? TmNear * 1.5f : _loOn ? 0.95f : TmNear, away = Tall ? TmFar * 1.5f : _loOn ? 1.6f : EvRoams ? EvLeash : TmFar, youFar = pl != null ? Flat(pl.transform.position - at).magnitude : 0f;
            if (_tmGoal == null) { _tmYouV = Mathf.Lerp(_tmYouV, Mathf.Min(10f, Flat(you - _tmYou).magnitude / dt), 1f - Mathf.Exp(-8f * dt)); _tmYou = you; } else _tmYouV = 0f;
            UpThere(g, pl, at, far, kiss);
            if (_tgIdle && (_tmCome || _tmFollow && youFar > (SwOn ? SwFar : away) && !_tuOn)) _tgStop = true;   // (she has time to finish only while you stay)
            bool there = far < near && up < 1.5f;
            if (TmStopping && (!may || !kiss && _tmYouV > 1.5f && far > near && _tmT < 0.7f))
            {   // something else, or you walk on: back into the walk
                _tmSet = 0; _tmCycle = Mathf.Repeat(TmJoin + (_tmMirror ? 0.5f : 0f) + _tmT / 1.17f, 1f); if (may && _tmFollow) _tmGoing = true;
            }
            if (!may || !(_tmFollow || _tmCome || kiss) || _tuOn && !kiss || ReachOn) _tmGoing = false;
            else if (TmStopping) { }
            else if (_tmGoing) { if (there) { _tmGoing = _tmCome = false; if (_debug.Value) Log.LogInfo("[Tiny] she is with you"); } }
            else if (Time.time < _tmWait && !kiss) { }
            else if (kiss ? !there : far > away || _tmCome && !there || up >= 1.5f && far > 0.5f) { _tmGoing = true; _tuGoAt = Time.time; _tuGoWas = at; _tmHasTo = false; _tmPick = 0f; _rpWantAt = -1f; _tmWas = at; _tmWasAt = Time.time; }
            else if (_tmCome) _tmCome = false;

            float want = 0f, hip = (_tsHip > 0.5f && _tsHip < 1.3f ? _tsHip : 0.88f) * _szMul; bool turning = false;
            if (_tmGoing)
            {
                if (Time.time >= _tmPick || _tmHasTo && Flat(_tmTo - at).magnitude < 0.25f)
                {
                    _tmPick = Time.time + 0.2f; _tmHasTo = true; if (_tmGoal != null) _tmTo = you; else _tmHasTo = TmAim(g, at, you);
                    if (_tmHasTo) _tmNo = false;
                    else if (!_tmNo) { bool comes = _tmCome; _tmNo = true; _tmCome = false; Log.LogInfo($"[Tiny] no way to you ({far:0.0} m, {you.y - at.y:0.0} m up)"); if (!kiss && BkTry(g, comes)) return; TinyShake(1.5f, 2f); if (far > 5f) UpWhere(); }
                }
                if (_tmHasTo)
                {
                    Vector3 way = Flat(_tmTo - at); float off = way.sqrMagnitude > 1e-4f ? Vector3.Angle(g.transform.forward, way) : 0f;
                    bool spin = TmSpin(g, way, dt); if (!spin && way.sqrMagnitude > 1e-4f) { g.SetRotation(Quaternion.RotateTowards(g.GetRotation(), Quaternion.LookRotation(way), TmTurn * dt)); }
                    want = Mathf.Clamp((far - near + (_tmThrough ? 0.8f : 0f)) * 1.3f, _tmGoal != null ? 0.35f : 0.6f, TmWalkV * hip * (kiss ? 0.8f : Mathf.Lerp(1f, TmBrisk, (far - 4f) / 4f) * (Time.time < _poBrisk ? More(Potion.Brisk) ? 1.8f + 0.3f * Much(Potion.Brisk) : 1.5f : 1f))) * Mathf.Clamp01(1.3f - off / 70f); turning = off > 45f;
                    if (DoorTick(g, at, _tmTo)) { want = 0f; _tmWas = at; _tmWasAt = Time.time; }   // (till it has swung open)
                    else if (spin) { want = 0f; turning = true; }
                    else if (_tmSet != 1 && Time.time >= _poBrisk && _tmV < 0.3f && far - near > (_tmYouV > 1f ? 0.9f : 1.9f) * hip)
                    {   // far enough for a proper start: she turns first
                        if (off > 35f) { want = 0f; turning = true; } else { _tmSet = 1; _tmT = TmStartFrom; }
                    }
                }
            }
            else if (TmStopping) { }
            else if (may && _tmGoal != null)
            { if (TmSpin(g, _tmFace, dt)) turning = true; else if (Vector3.Angle(g.transform.forward, _tmFace) > 4f) { turning = true; g.SetRotation(Quaternion.RotateTowards(g.GetRotation(), Quaternion.LookRotation(_tmFace), 120f * dt)); } }
            else if (may && (_tmFollow || kiss || ReachOn) && !_hcOn && _tlRun == null && far > (_tuOn ? 1f : 0.4f) && !(EvRoams && Time.time < _evTurn) && (_tmTurnW > 0f ? Vector3.Angle(g.transform.forward, d) > 8f : Vector3.Angle(g.transform.forward, d) > 60f))
            { turning = true; if (!TmSpin(g, d, dt)) g.SetRotation(Quaternion.RotateTowards(g.GetRotation(), Quaternion.LookRotation(d), 150f * dt)); }   // she waits, but keeps facing you
            if (!turning) _tmSpinOn = false; if (_tmSpin != 0 && !_tmSpinOn && (turning || _tmV > 0.05f || _tmSet != 0)) _tmSpin = 0;
            _tmTurnW = Mathf.MoveTowards(_tmTurnW, turning ? 1f : 0f, dt / 0.25f);
            if (_tmSet == 1 && !_tmGoing) { _tmSet = 0; _tmCycle = _tmT > 1f ? Mathf.Repeat(TmJoin - (TmStartLen - _tmT) / 1.17f, 1f) : 0.3f; }
            if (_tmSet == 1)
            {
                _tmT += dt; _tmV = TmSpeed(TmStartWay, _tmT) * hip / TmClipHip;
                if (_tmT >= TmStartLen) { _tmSet = 0; _tmCycle = TmJoin; }
            }
            else if (TmStopping) { _tmT += dt; _tmV = _tmT < TmStopLen ? TmSpeed(TmStopWay, _tmT) * hip / TmClipHip * _tmFit : 0f; }
            else
            {
                if (_tmSet == 2 && (want > 0f || turning)) _tmSet = 0;
                _tmV = Mathf.MoveTowards(_tmV, want, (want > _tmV ? 2f : 4f) * dt);
            }

            bool move = _tmV > 0.01f || _tmTurnW > 0f || _tmSet == 1 || TmStopping;
            if (!move && _tmW <= 0f) { if (TmBusy) { TmEnd(g); _tmArrived = !kiss; } return; }
            if (!TmBusy && !TmBegin(g)) { _tmFollow = _tmCome = _tmGoing = false; _tmV = _tmTurnW = 0f; return; }
            HoldFidgets(g);
            if (_tmV > 0f)
            {
                Vector3 dir = _tmHasTo ? Flat(_tmTo - at) : Vector3.zero, p = at + (dir.magnitude > 0.05f && Vector3.Angle(dir, g.transform.forward) < 20f ? Vector3.ClampMagnitude(dir, _tmV * dt) : g.transform.forward * (_tmV * dt));
                if (!kiss || _hcOn || _lpOn) TmAround(g, ref p, 2.5f * dt);
                if (Time.time - _tmWasAt > 1.5f)
                {   // something holds her up (a leg in the way): she waits a little instead of marching on the spot
                    if (_tmGoing && _tmHasTo && Flat(p - _tmWas).magnitude < 0.3f) { _tmGoing = _tmCome = false; _tmWait = Time.time + 4f; _tuHeld = Time.time; Log.LogInfo("[Tiny] held up, she waits"); }
                    _tmWas = p; _tmWasAt = Time.time;
                }
                float had = float.IsNaN(_tnFloor) ? AttachToGroundBase.GetGroundPosition(at).y : _tnFloor, ground = AttachToGroundBase.GetGroundPosition(p).y;
                _tnFloor = TinyFloorAt(p, Mathf.Max(had, ground) + TmStep, ground);   // (TinyStand holds her there)
                float to = (float.IsNaN(_tnFloor) ? ground : _tnFloor) - ((Vector3)TnYOff.Invoke(g, null)).y;   // downhill the game would let her float after it
                p.y = to > p.y ? to : Mathf.MoveTowards(p.y, to, 5f * dt); TnYTo(g) = to; TnYVel(g) = 0f;
                g.SetPosition(p); BkMark(p);
            }
            _tmW = Mathf.MoveTowards(_tmW, _tmV > 0.05f || _tmSet == 1 || TmStopping ? 1f : _tmTurnW * (_tmSpin != 0 ? 1f : 0.6f), dt / 0.25f);
            // her steps: as long and as quick as this speed needs
            float len = TmWalkLen * hip;
            float was = _tmCycle;
            _tmCycle = Mathf.Repeat(_tmCycle + Mathf.Max(_tmV / len, turning ? 0.8f : 0.35f) * dt, 1f);
            if (_tmSet == 0 && _tmGoing && !_tmThrough && Time.time >= _poBrisk && _tmHasTo && _tmYouV < 0.5f && _tmV > 0.7f * TmWalkV * hip && Flat(_tmTo - you).magnitude < 0.5f && Vector3.Angle(g.transform.forward, Flat(_tmTo - at)) < 15f)
            {   // the right foot at the right distance: this step is the beginning of her stop
                bool Past(float at0) => Mathf.Repeat(at0 - was, 1f) <= Mathf.Repeat(_tmCycle - was, 1f);
                float run = TmStopRun * hip / TmClipHip, left = far - near; bool one = Past(TmJoin), two = Past(TmJoin + 0.5f);
                if ((one || two) && Mathf.Abs(left - run) < 0.27f * len)
                { _tmSet = 2; _tmT = 0f; _tmMirror = !one; _tmFit = kiss ? left / run : 1f; _tmGoing = _tmCome = false; if (_debug.Value) Log.LogInfo($"[Tiny] comes to a stop, {far:0.0} m before {(kiss ? "her spot" : "you")}"); }
            }
            _tmWalk.SetTime(_tmCycle * _tmWalk.GetAnimationClip().length);
            int now = _tmSet == 0 ? _tmSpin : _tmSet == 1 ? 1 : _tmMirror ? 3 : 2; float sum = 0f;
            for (int i = 0; i < 6; i++) { _tmBlend[i] = Mathf.MoveTowards(_tmBlend[i], i == now ? 1f : 0f, dt / 0.18f); sum += _tmBlend[i]; }
            for (int i = 0; i < 6; i++) _tmMix.SetInputWeight(i, _tmBlend[i] / sum);
            if (now >= 4) { float l = _tmClip[now].GetAnimationClip().length; _tmClip[now].SetTime(_tmSpinOn ? Mathf.Repeat(_tmSpinT, l) : l - 0.001f); }
            else if (now > 0) _tmClip[now].SetTime(Mathf.Min(_tmT, _tmClip[now].GetAnimationClip().length - 0.001f));
            _tmOut.SetWeight(Mathf.SmoothStep(0f, 1f, _tmW));
            if (_debug.Value && Time.time >= _tmLogAt && pl != null) { _tmLogAt = Time.time + 2f; Log.LogInfo($"[Tiny] walks: {_tmV:0.0} m/s, {far:0.0} m from you, trail {_tmTrail.Count}, floor {(float.IsNaN(_tnFloor) ? "ground" : _tnFloor.ToString("0.00"))}; you walk {pl.controller.GetWalkSpeed:0.0}, run {pl.controller.GetRunSpeed:0.0}"); }
        }

        private bool TmBegin(Giantess g)
        {
            var w = TinyClipOf("hwc_walking"); if (w == null || g.giantessIK == null) return false;
            _tmGraph = PlayableGraph.Create("HWC.TinyWalk"); _tmGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            _tmMix = AnimationMixerPlayable.Create(_tmGraph, 6); int first = _tmSet == 1 ? 1 : _tmSpin;
            for (int i = 0; i < 6; i++)
            {
                _tmClip[i] = AnimationClipPlayable.Create(_tmGraph, i == 0 ? w : TinyClipOf(i == 1 ? "hwc_walk_start" : i == 2 ? "hwc_walk_stop" : i == 3 ? "hwc_walk_stop_m" : i == 4 ? "hwc_turn_left" : "hwc_turn_right") ?? w);
                _tmClip[i].SetApplyFootIK(false); _tmClip[i].SetApplyPlayableIK(false); _tmClip[i].SetSpeed(0);
                _tmGraph.Connect(_tmClip[i], 0, _tmMix, i); _tmBlend[i] = i == first ? 1f : 0f; _tmMix.SetInputWeight(i, _tmBlend[i]);
            }
            _tmWalk = _tmClip[0];
            _tmOut = AnimationPlayableOutput.Create(_tmGraph, "walk", g.animator); _tmOut.SetSourcePlayable(_tmMix); _tmOut.SetWeight(0f); _tmGraph.Play();
            _tmW = 0f; _tmCycle = 0f; _tmY = float.NaN;
            if (_tnCloth.Count == 0) TinyCloth(g, true, 0.04f, 0.25f);   // so small and light she would bounce far too much
            return true;
        }

        /// <summary>She stands: her feet take hold of the ground here again.</summary>
        private void TmEnd(Giantess g)
        {
            if (_tmGraph.IsValid()) _tmGraph.Destroy();
            _tmV = _tmW = _tmTurnW = 0f; _tmY = float.NaN; _tmSet = _tmSpin = 0; _tmSpinOn = false;
            if (g == null) return;
            TinyCloth(g, false); FoursLimbs(g, false); TinyStance(g); _tsAt = Time.time + 1f;
        }

        /// <summary>At once: something else happens to her. (Whether she follows you stays as it was.)</summary>
        private void TmHalt() { _tmGoing = _tmCome = _tmArrived = false; _tmThrough = false; _tmStop = -1f; _tmGoal = null; if (TmBusy) TmEnd(TinyG); }
        private void TmForget() { TmHalt(); _tmFollow = _tmNo = _tuOn = false; _tmTrail.Clear(); _tmTapAt = -1f; OwnReset(); }

        private static readonly (HumanBodyBones a, HumanBodyBones b, float r)[] TmLegs = {
            (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, 0.085f), (HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, 0.055f), (HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, 0.05f),
            (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 0.085f), (HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, 0.055f), (HumanBodyBones.RightFoot, HumanBodyBones.RightToes, 0.05f) };   // (thickness in her hip heights)
        /// <summary>Not through the twins' legs and feet: she is pushed round them.</summary>
        private void TmAround(Giantess g, ref Vector3 p, float most)
        {
            Vector3 push = Vector3.zero;
            foreach (var x in AllGiantesses())
            {
                if (x == null || x == g || x.animator == null) continue;
                float u = HipUnit(x); if (Flat(x.GetPosition() - p).magnitude > 3f * u) continue;
                foreach (var (a, b, r) in TmLegs)
                {
                    var s = x.animator.GetBoneTransform(a); var e = b == HumanBodyBones.LeftToes ? ToesOf(x, true) : b == HumanBodyBones.RightToes ? ToesOf(x, false) : x.animator.GetBoneTransform(b); if (s == null || e == null) continue;
                    Vector3 d = e.position - s.position; if (a == HumanBodyBones.LeftFoot || a == HumanBodyBones.RightFoot) d *= 1.4f;   // (to the tips)
                    float k = Flat(d).sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(Flat(p - s.position), Flat(d)) / Flat(d).sqrMagnitude) : 0f;
                    Vector3 q = s.position + d * k, off = Flat(p - q); float room = r * u + 0.25f, far = off.magnitude;
                    if (far >= room || q.y - r * u > p.y + 1.7f || q.y + r * u < p.y) continue;
                    push += (far > 0.01f ? off / far : g.transform.right) * (room - far);
                }
            }
            if (push != Vector3.zero) p += Vector3.ClampMagnitude(push, most);
        }

        private float _tmSceneNext = -99f;
        /// <summary>She came to a stop by herself: beside a giant foot, or in reach of a twin's hand? Then the same happens as when you put her there.</summary>
        private void TinyArrived(Giantess g)
        {
            if (!_tmArrived) return;
            _tmArrived = false; if (_tlRun != null || !TmFree()) return;
            Vector3 at = g.GetPosition();
            if (Time.time >= _tmSceneNext && TinyFootSpot(at, at, out var pos, out var fwd)) { _tmSceneNext = Time.time + 240f; Log.LogInfo("[Tiny] she notices the foot beside her"); _tlRun = StartCoroutine(TinyFootGo(g, _tfG, pos, fwd)); return; }
            if (Time.time < _rpNext) return;
            foreach (var x in AllGiantesses())
                if (TwinFree(x) && TinyPickOk(x) && ThighDistance(x, at) < PickReach * HipUnit(x)) { _rpWantAt = Time.time + PickWait; Log.LogInfo("[Tiny] in reach of a twin"); return; }
        }

        private System.Collections.IEnumerator TinyFootGo(Giantess g, Giantess big, Vector3 pos, Vector3 fwd)
        {
            yield return null;
            TinyLookAt(_tfBone); _tmGoal = pos; _tmFace = fwd; _tmStop = 0.08f;
            float t = 0f; yield return null; yield return null;
            while (t < 8f && g != null && (_tmGoing || TmBusy)) { t += Time.deltaTime; yield return null; }
            _tmGoal = null; _tmStop = -1f;
            while (g != null && TmBusy) yield return null;
            _tmArrived = false;
            if (g == null || big == null || _tfG != big) { TinyLookAt(null); _tlRun = null; yield break; }
            var run = TinyFootRun(g, big); while (run.MoveNext()) yield return run.Current;
        }

        /// <summary>For the IK patch: her body over her root; steps and boards without a jerk.</summary>
        private Vector3 TmBody(Giantess g)
        {
            float y = g.transform.position.y, s = Mathf.Max(1e-4f, g.transform.lossyScale.y);
            if (!TmBusy || float.IsNaN(_tmY) || Mathf.Abs(_tmY - y) > 1f) { _tmY = y; _tmYv = 0f; }
            else if (Time.deltaTime > 0f) _tmY = Mathf.SmoothDamp(_tmY, y, ref _tmYv, 0.07f);
            return _tsLocal + Vector3.up * ((_tmY - y + _siUp) / s);
        }
    }
}
