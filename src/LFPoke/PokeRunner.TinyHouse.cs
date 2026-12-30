using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo and houses. A door is no wall for her: she opens it before her (shut, or only half open) and waits till it has swung. Now and then she goes into a house by herself and looks about in there;
    /// left alone she then tries what stands on the tables, or sits down. (Never through the magic door of a shrink house; at 3 m she doesn't fit.) Prefix `_do` doors, `_vi` visits.
    /// </summary>
    public partial class PokeRunner
    {
        private static readonly Dictionary<Collider, KinematicPhysicsBody> _doOf = new Dictionary<Collider, KinematicPhysicsBody>();
        private float _doNext, _doWait;

        /// <summary>The door this belongs to; null: no door (a shutter, a cupboard, a chest, a shrink house).</summary>
        private static KinematicPhysicsBody DoorOf(Collider c)
        {
            if (c == null) return null; if (_doOf.TryGetValue(c, out var k)) return k;
            k = c.GetComponentInParent<KinematicPhysicsBody>();
            if (k != null)
            {
                var act = k.GetComponentInParent<InteractKinematicPhysicsBody>(); if (act == null) act = k.GetComponentInChildren<InteractKinematicPhysicsBody>(true);
                if (act == null || act.physicsBody != k || act.interactables != null && act.interactables.Any(i => i is HouseShrinkStart) || c.bounds.size.y < 1.4f) k = null;
            }
            if (_doOf.Count > 3000) _doOf.Clear(); _doOf[c] = k; return k;
        }
        private static bool DoorPass(Collider c) => !Tall && DoorOf(c) != null;

        /// <summary>From her walk, every frame she is on her way: a door right before her that isn't open. True: she waits for it.</summary>
        private bool DoorTick(Giantess g, Vector3 at, Vector3 to)
        {
            float now = Time.time; if (now < _doWait) return true; if (Tall || now < _doNext) return false; _doNext = now + 0.1f;
            Vector3 way = Flat(to - at); float far = way.magnitude; if (far < 0.05f) return false; way /= far;
            int n = Physics.SphereCastNonAlloc(at + Vector3.up - way * 0.3f, 0.2f, way, TmHits, 0.3f + Mathf.Min(far, 0.9f), ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var k = DoorOf(TmHits[i].collider); if (k == null || k.IsOpen) continue;
                try { k.Open(); } catch (System.Exception e) { Log.LogWarning("[Door] " + e.Message); continue; }
                _doWait = now + Mathf.Clamp(0.8f / Mathf.Max(0.5f, k.openSpeed), 0.25f, 1f); Log.LogInfo($"[Door] she opens {k.name}"); return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- a look into a house
        private float _viNext = -1f; private readonly Dictionary<KinematicPhysicsBody, float> _viSeen = new Dictionary<KinematicPhysicsBody, float>(); private readonly Dictionary<KinematicPhysicsBody, int> _viTry = new Dictionary<KinematicPhysicsBody, int>();
        private const float ViAgain = 600f, ViFar = 18f, ViNear = 9f;   // s until the same door again; m: alone / while she follows you and you stay

        /// <summary>A roof over it, and walls about it.</summary>
        private static bool Indoors(Vector3 p)
        {
            int mask = ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer); bool Hits(Vector3 d, float far) => Physics.Raycast(p + Vector3.up * 1.7f, d, out var h, far, mask, QueryTriggerInteraction.Ignore) && h.collider.GetComponentInParent<Giantess>() == null && h.collider.GetComponentInParent<PlayerDriver>() == null;
            if (!Hits(Vector3.up, 8f)) return false; int walls = 0; for (int i = 0; i < 8; i++) if (Hits(Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward, 9f)) walls++; return walls >= 6;
        }

        /// <summary>From TinyActs: nothing else to do. True: she is off.</summary>
        private bool TinyVisit(Giantess g, Camera cam, bool talk)
        {
            float now = Time.time; if (_viNext < 0f) _viNext = now + Random.Range(60f, 110f);
            if (talk || now < _viNext || TmBusy || InputTaken || _poSleepy || _poDrowsy > now || now < _poLove || _cuHers != null || _rpWantAt >= 0f || _tlKissAt >= 0f || _tmCome || _toTill > 0f || _baCarry || _brBusy || _tmFollow && now - _siSince < 15f) return false;
            Vector3 at = g.GetPosition(); if (Flat(cam.transform.position - at).magnitude > 30f) return false;
            _viNext = now + 45f; at.y = TmFloor(at, at.y + 0.3f); if (Indoors(at)) return false;
            var doors = new List<(KinematicPhysicsBody k, Vector3 mid, float low, float far)>();
            foreach (var a in FindObjectsOfType<InteractKinematicPhysicsBody>())
            {
                if (a.physicsBody == null || Flat(a.transform.position - at).magnitude > (_tmFollow ? ViNear : ViFar)) continue;
                foreach (var c in a.physicsBody.GetComponentsInChildren<Collider>()) if (!c.isTrigger && DoorOf(c) == a.physicsBody)
                    { if (!(_viSeen.TryGetValue(a.physicsBody, out float t) && now - t < ViAgain)) doors.Add((a.physicsBody, c.bounds.center, c.bounds.min.y, Flat(c.bounds.center - at).magnitude)); break; }
            }
            foreach (var d in doors.OrderBy(d => d.far))
            {
                _viTry.TryGetValue(d.k, out int tries); int skip = tries % 3;
                foreach (float r in new[] { 2.4f, 1.6f }) for (int i = 0; i < 8; i++)
                {
                    Vector3 p = d.mid + Quaternion.Euler(0f, i * 45f, 0f) * d.k.transform.forward * r; p.y = d.low; p.y = TmFloor(p, d.low + 0.5f); if (Mathf.Abs(p.y - d.low) > 0.6f || !Indoors(p) || !TmClear(g, p, p + Vector3.forward * 0.3f) || !TmClear(g, p, p + Vector3.right * 0.3f)) continue;
                    if (skip-- > 0) continue;   // (there was no way to this spot the last time)
                    var way = OwnWay(g, at, p, 0.3f);   // (one search a time: it may take long)
                    if (way == null) { _viTry[d.k] = ++tries; if (tries % 3 == 0) _viSeen[d.k] = now; else _viNext = now + 15f; if (_debug.Value) Log.LogInfo("[House] she would like to look into one, but finds no way in"); return false; }
                    _viDoor = d.k; _viSeen[d.k] = now; _viNext = now + Random.Range(200f, 320f); _tgIdle = false; Log.LogInfo($"[House] she goes and looks into a house, {d.far:0.0} m away, {way.Count - 1} corners"); _tlRun = StartCoroutine(TinyVisitRun(g, way)); return true;
                }
                if (tries % 3 != 0) { _viTry[d.k] = 0; _viSeen[d.k] = now; }   // (no spot left to try)
            }
            if (_debug.Value) Log.LogInfo($"[House] none to look into ({doors.Count} doors near)"); return false;
        }

        private static readonly (string, DialogueExpression)[][] ViSays = {
            new[] { ("GENERIC_15_1", DialogueExpression.Smile), ("GENERIC_15_2", DialogueExpression.Smug) },                  // I do really like the look of this place / But don't you think it could use… some redecorating?
            new[] { ("MEADOW_FIRST_1_2", DialogueExpression.NeutralTilt), ("MEADOW_FIRST_1_3", DialogueExpression.Happy) },   // Has a charm to this place… but it is kind of… / Well, I was going to say small, but let's go with quaint, and cozy!
            new[] { ("GENERIC_18_1", DialogueExpression.Smile) },                                                             // I like this place
            new[] { ("MEADOW_2", DialogueExpression.Happy) },                                                                 // This place is such a small gem
            new[] { ("ETERNALNIGHT_FIRST_1_1", DialogueExpression.Shocked) },                                                 // Whoa… this place is… kinda spooky…   (the last one: only late)
        };
        private int _viSaid = -1; private KinematicPhysicsBody _viDoor;
        /// <summary>In there: a word about it, now and then, if you are near enough to hear it.</summary>
        private void VisitSay(Giantess g)
        {
            var cam = Camera.main; if (cam == null || Flat(cam.transform.position - g.GetPosition()).magnitude > 14f || Random.value > 0.65f || DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress) return;
            int n = ViSays.Length - (TinyLate ? 0 : 1), i = _viSaid < 0 || _viSaid >= n ? Random.Range(0, n) : (_viSaid + Random.Range(1, n)) % n; _viSaid = i;
            foreach (var (key, face) in ViSays[i]) SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_LEVELSTART_" + key, face), true);
        }

        private IEnumerator TinyVisitRun(Giantess g, List<Vector3> way)
        {
            yield return null; Vector3 end = way[way.Count - 1]; var pl = PlayerDriver.LocalPlayer; var run = _tlRun; TinySmile(ExpressionEnum.NeutralAlt, ExpressionEnum.MouthO, 5f);
            bool On() => g != null && !_tmCome && TmFree() && _poKind == Potion.None && !_tinyEnd && (!_tmFollow || pl != null && Flat(pl.transform.position - g.GetPosition()).magnitude < ViNear + 5f);
            var walk = OwnWalk(g, way, Flat(end - (way.Count > 1 ? way[way.Count - 2] : g.GetPosition())).normalized, 60f, On); while (walk.MoveNext()) yield return walk.Current;
            if (On() && !TmBusy && Flat(end - g.GetPosition()).magnitude < 1f && Mathf.Abs(end.y - g.GetPosition().y) < 0.8f)
            {
                if (end.y - g.GetPosition().y > 0.2f) { Log.LogInfo($"[House] she stood {end.y - g.GetPosition().y:0.00} m too low: up on the floor"); _tnFloor = end.y; }
                Log.LogInfo("[House] she is in"); Found("visit"); VisitSay(g); _tgIdle = true; _tgStop = false; var look = TinyGestureRun(g, "hwc_look_explore", ExpressionEnum.Happy, ExpressionEnum.MouthO, false, null); while (look.MoveNext()) yield return look.Current;
                if (!_tmFollow) { _tqAlone = Mathf.Min(_tqAlone, Time.time - TqAlone); _tqNext = Time.time + 2f; _siNext = Mathf.Min(_siNext, Time.time + 12f); }   // (what is on the tables? else: a seat)
            }
            else
            {
                Log.LogInfo("[House] she leaves it");
                if (On() && _viDoor != null) { _viTry.TryGetValue(_viDoor, out int tries); _viTry[_viDoor] = ++tries; if (tries % 3 != 0) { _viSeen.Remove(_viDoor); _viNext = Time.time + 40f; } }   // (she couldn't get in: another spot in there, soon)
            }
            if (_tlRun == run) _tlRun = null;
        }
    }
}
