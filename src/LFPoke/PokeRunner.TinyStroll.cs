using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo goes for a little walk: she says so, takes the paths to one place and then another, looks about there, and comes back. Follows you or not, you may come along; walk beside her for a while and she has something to say about that.
    /// (If she follows you and you stay behind she only goes a little way, and comes back to you by herself.) Prefix `_sw`.
    /// </summary>
    public partial class PokeRunner
    {
        private const float SwFar = 24f, SwBeside = 4.5f, SwLeast = 35f, SwMost = 80f;   // m: from you, if she follows you: then she turns back; near enough to be walking with her; so long a walk by herself, and with you beside her
        private Coroutine _swRun; private float _swNext = -1f, _swWith, _swThanks = -9999f; private int _swSaid = -1; private Transform _swEye; private float _swLook;
        private bool SwOn => _swRun != null && _swRun == _tlRun;

        private static readonly (string, DialogueExpression)[] SwStart = {
            ("AKIPO_DIALOGUE_LARGEMODE_FIRST_6_4", DialogueExpression.Smile),        // How about I take a little stroll for a minute?
            ("AKIPO_DIALOGUE_LEVELSTART_GENERIC_22", DialogueExpression.Happy),      // Such a nice place for a little walk
            ("AKIPO_DIALOGUE_LARGEMODE_FIRST_4_3", DialogueExpression.Smile),        // So… I'm going to walk over that way for a little while
            ("AKIPO_DIALOGUE_GREETINGS_B_6", DialogueExpression.Smug),               // Ready to keep up with me?   (the last one: only if she follows you)
        };

        /// <summary>From TinyActs: nothing else to do. True: she is off.</summary>
        private bool TinyStroll(Giantess g, Camera cam, bool talk)
        {
            float now = Time.time; if (_swNext < 0f) _swNext = now + Random.Range(45f, 80f);
            if (talk || now < _swNext || TmBusy || InputTaken || _poSleepy || _poDrowsy > now || now < _poLove || _cuHers != null || _rpWantAt >= 0f || _tlKissAt >= 0f || _tmCome || _toTill > 0f || _toGo > 0f || _baCarry || _brBusy || _tmFollow && now - _siSince < 10f) return false;
            Vector3 at = g.GetPosition(); if (Flat(cam.transform.position - at).magnitude > 30f) return false;
            _swNext = now + 40f; if (Indoors(at) || TinyLate && Random.value < 0.6f) return false;
            _tgIdle = true; _tgStop = false; _swRun = _tlRun = StartCoroutine(SwWalk(g)); return true;
        }

        /// <summary>A path under this spot (by what the game takes for the sound of your steps).</summary>
        private static bool SwRoad(Vector3 p)
        {
            try
            {
                if (TerrainPainter.Instance == null || !Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var h, 8f, 1 << AttachToGroundBase.groundLayer, QueryTriggerInteraction.Ignore)) return false;
                var t = h.collider.GetComponent<TerrainTile>(); if (t == null) return false; int k = TerrainPainter.Instance.GetFloorColor(t, h.point); return k == 1 || k == 2;
            }
            catch { return false; }
        }

        /// <summary>Places to walk to, this far from here: on a path first; ahead rather than back.</summary>
        private List<Vector3> SwPlaces(Giantess g, Vector3 at, Vector3 ahead, float least, float most)
        {
            var all = new List<(Vector3 p, float key)>();
            for (int i = 0; i < 28; i++)
            {
                Vector3 o = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward, p = at + o * Random.Range(least, most); p.y = TmFloor(p, at.y + 1.5f); if (Mathf.Abs(p.y - at.y) > 3f) continue;
                all.Add((p, (SwRoad(p) ? 0f : 1f) + Random.value * 0.6f - 0.5f * Vector3.Dot(o, ahead)));
            }
            return all.OrderBy(a => a.key).Where(a => TmInBody(g, a.p) == null && TmClear(g, a.p, a.p + Vector3.forward * 0.4f) && !Indoors(a.p)).Take(3).Select(a => a.p).ToList();
        }

        private List<Vector3> SwWay(Giantess g, Vector3 to, bool part) { _wpRoads = true; _wpMoodTill = Time.time + 60f; Vector3 at = g.GetPosition(); at.y = TmFloor(at, at.y + 0.3f); return OwnWay(g, at, to, 2f, part); }

        private bool SwGo(Giantess g)
        {
            var pl = PlayerDriver.LocalPlayer; if (!EvOn(g) || pl == null) return false; float far = Flat(pl.transform.position - g.GetPosition()).magnitude, now = Time.time; if (_tmFollow && far > SwFar) return false;
            if (far < SwBeside && _tmV > 0.3f) _swWith += Time.deltaTime;
            if (now > _swLook)
            {   // her eyes: to you beside her, or to what there is to see
                _swLook = now + Random.Range(1.8f, 3.6f); if (far < SwBeside && Random.value < 0.4f) TinyLookAt(null);
                else { if (_swEye == null) { _swEye = new GameObject("HWC.StrollEye").transform; DontDestroyOnLoad(_swEye.gameObject); } _swEye.position = g.GetPosition() + Quaternion.Euler(0f, Random.Range(-50f, 50f), 0f) * Flat(g.transform.forward).normalized * 7f + Vector3.up * Random.Range(0.6f, 2.6f); TinyLookAt(_swEye); }
                if (_tnFace < now + 0.5f) TinySmile(Random.value < 0.7f ? ExpressionEnum.Happy : ExpressionEnum.NeutralAlt, ExpressionEnum.MouthSmile, 3f);
            }
            if (_swWith > 9f && now - _swThanks > 900f && !(DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress))
            {
                _swThanks = now; Log.LogInfo("[Stroll] you walk with her"); TinyLookAt(null); _swLook = now + 4f; TinySmile(ExpressionEnum.EmbarrasedMin, ExpressionEnum.MouthSmile, 6f);
                SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_EVENT_HUG_BOTHERING_SHIELD_8", DialogueExpression.Embarrased), true);   // I thought I'd never be able to walk beside another person again
            }
            return true;
        }

        private IEnumerator SwWalk(Giantess g)
        {
            yield return null; var me = _tlRun; Vector3 start = g.GetPosition(), ahead = Flat(g.transform.forward).normalized; start.y = TmFloor(start, start.y + 0.3f); List<Vector3> way = null; _swWith = 0f; _swLook = 0f; float gone = 0f, long_ = 0f; string end_ = "";
            foreach (var p in SwPlaces(g, start, ahead, 13f, 21f))
            {   // (a search costs time: one a frame)
                way = SwWay(g, p, false); if (way != null) break; yield return null; if (!EvOn(g)) break;
            }
            if (way == null || !EvOn(g)) { if (_debug.Value) Log.LogInfo("[Stroll] she would like a little walk, but finds no way"); _tgIdle = _tgStop = false; _tlRun = null; yield break; }
            _swNext = Time.time + Random.Range(170f, 280f); int n = SwStart.Length - (_tmFollow ? 0 : 1); _swSaid = _swSaid < 0 || _swSaid >= n ? Random.Range(0, n) : (_swSaid + Random.Range(1, n)) % n;
            Vector3 first = way[way.Count - 1]; Log.LogInfo($"[Stroll] off for a little walk, {Flat(first - start).magnitude:0.0} m, {way.Count - 1} corners, {(SwRoad(first) ? "to a path" : "over the grass")}{(_tmFollow ? ", with you" : "")}");
            SayIdle(CharacterType.Akipo, new[] { SwStart[_swSaid] }, true); TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 4f); for (float t = 0f; (t < 1.8f || AqOpen && t < 6f && Flat(Camera.main.transform.position - g.GetPosition()).magnitude < 7f) && EvOn(g); t += Time.deltaTime) yield return null;
            int say = _aqGot; _aqGot = 0; if (_aqKey == null || SwStart[_swSaid].Item1 != "AKIPO_DIALOGUE_" + _aqKey) say = 0;
            if (say < 0) { Log.LogInfo("[Stroll] you shake your head: then not"); _swNext = Time.time + Random.Range(200f, 300f); _tgIdle = _tgStop = false; _swRun = null; _tlRun = null; yield break; }
            if (say > 0) for (float t = 0f; t < 1.2f && EvOn(g); t += Time.deltaTime) yield return null;

            for (int stop = 0; stop < 9 && SwGo(g); stop++)
            {
                Vector3 end = way[way.Count - 1], was = g.GetPosition(); foreach (var q in way) { gone += Flat(q - was).magnitude; was = q; } var walk = OwnWalk(g, way, Flat(end - (way.Count > 1 ? way[way.Count - 2] : g.GetPosition())).normalized, 70f, () => SwGo(g)); while (walk.MoveNext()) yield return walk.Current;
                if (!SwGo(g) || TmBusy || Flat(end - g.GetPosition()).magnitude > 2f) { end_ = "broken off on the way"; break; }
                long_ = say > 0 || _swWith > 6f ? SwMost : SwLeast; bool last = gone >= long_, rest = last || stop % 2 == 0;
                // ---- there: what a place
                TinyLookAt(null); bool near = PlayerDriver.LocalPlayer != null && Flat(PlayerDriver.LocalPlayer.transform.position - g.GetPosition()).magnitude < 10f, quiet = !(DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress);
                if (near && quiet && rest) { if (stop == 0 && Random.value < 0.5f) SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_TITLE_RANDOM_7", DialogueExpression.NeutralTilt), true); else EvWord(g, 0f); _evSay = Time.time + Random.Range(50f, 80f); }   // I wonder how long it would take me to walk to that mountain over there / the day
                if (rest) { var look = TinyGestureRun(g, stop == 0 ? "hwc_look_explore" : near ? MoTalk() : "hwc_happy_hand", ExpressionEnum.Happy, ExpressionEnum.MouthSmile, stop > 0 && near, null); while (look.MoveNext()) yield return look.Current; }
                _tlRun = me; _tgIdle = true;   // (the gesture has let go of both)
                if (last || !SwGo(g)) break;
                Vector3 at = g.GetPosition(), on = Flat(at - start).normalized; way = null;
                for (int go = 0; go < 4 && way == null && EvOn(g); go++)   // (no way there: some other place, any side)
                    foreach (var p in SwPlaces(g, at, go < 2 ? on : -on * (go - 2), go % 2 == 0 ? 11f : 6f, go % 2 == 0 ? 19f : 12f)) { if (_tmFollow && Flat(p - PlayerDriver.LocalPlayer.transform.position).magnitude > SwFar - 2f) continue; way = SwWay(g, p, false); if (way != null) break; yield return null; if (!EvOn(g)) break; }
                if (way == null) { end_ = "no way on from there"; break; }
            }

            // ---- and back (if she follows you: she simply comes to you)
            if (!_tmFollow && SwGo(g) && Flat(start - g.GetPosition()).magnitude > 3f)
            {
                way = SwWay(g, start, true); if (way == null) Log.LogInfo("[Stroll] no way back from here: she stays");
                else { var walk = OwnWalk(g, way, Vector3.zero, 90f, () => SwGo(g)); while (walk.MoveNext()) yield return walk.Current; }
            }
            if (g != null) TinyLookAt(null);
            var pl = PlayerDriver.LocalPlayer; bool done = EvOn(g); if (done && gone > 20f && !TmBusy && pl != null && Flat(pl.transform.position - g.GetPosition()).magnitude < 8f && !(DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress))
            { SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_LEVELSTART_GENERIC_1_1", DialogueExpression.Happy), true); if (_swWith > 6f) { TinyNodYes(1.4f); TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 5f); } }   // That was such a lovely walk out here
            Log.LogInfo($"[Stroll] {(done ? "over" : "she breaks it off")}; {gone:0} m, you were beside her for {_swWith:0} s{(end_ == "" ? "" : "; " + end_)}"); if (g != null) _evHome = g.GetPosition(); _evTurn = Time.time + 6f; _tgNext = Time.time + Random.Range(6f, 11f); _tgIdle = _tgStop = false; _swRun = null; _tlRun = null;
        }
    }
}
