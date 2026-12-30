using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>Small Akipo, left to herself for a while: she finds a bottle (or something to eat) nearby, goes there, picks it up and tries it. A bottle does to her what it does when you give it to her. Which one she goes for: PokeRunner.TinyKnows.cs.</summary>
    public partial class PokeRunner
    {
        private const float TqAlone = 60f, TqReach = 10f, TqLow = 0.55f, TqGrab = 2.35f, TqUp = 5.9f, TqSpeed = 1.35f;   // seconds without you; metres; lower than this she bends down for it; in the clip: her hand on it, upright again
        private float _tqAlone, _tqNext, _tqW; private bool _tqReach; private Vector3 _tqAt; private int _tqRound;
        private readonly Dictionary<GameObject, float> _tqHad = new Dictionary<GameObject, float>(); private const float TqAgain = 300f;   // what she has had by herself, and when: not the same one again so soon
        private readonly Dictionary<GameObject, (float till, Vector3 at)> _tqNoWay = new Dictionary<GameObject, (float, Vector3)>();   // no way to it from about here: not looked for again for a while (such a search takes long: a hitch)
        private void TqSeen() => _tqAlone = Time.time;   // you did something with her

        private static readonly (string, DialogueExpression)[] TqLines = {
            ("AKIPO_DIALOGUE_EVENT_MOMMOMENT_INTRO_1", DialogueExpression.NeutralTilt),   // Hmm… I've been curious about something
            ("AKIPO_DIALOGUE_RECOIL_START_1", DialogueExpression.NeutralTilt),            // Oh? What a lovely color…
            ("AKIPO_DIALOGUE_RECOIL_START_7", DialogueExpression.NeutralTilt),            // What in the world is this…
        };

        /// <summary>From TinyActs: nothing else to do.</summary>
        private bool TinyTaste(Giantess g, Camera cam, bool talk)
        {
            float now = Time.time, u = Mathf.Max(1f, _szMul);   // (3 m tall: everything twice as far and as high for her, and she doesn't wait till you are gone)
            if (talk || TmBusy || !KnWanting && (!Tall && now - _tqAlone < TqAlone || now < _tqNext) || KnWanting && now < _knLook || InputTaken || _poKind != Potion.None || _cuHers != null || _rpWantAt >= 0f || _tlKissAt >= 0f || _tmFollow && now - _siSince < 5f || TinyClipOf("hwc_drinking") == null
                || Flat(cam.transform.position - g.GetPosition()).magnitude > 25f) return false;
            _tqNext = now + 15f; _knLook = now + 4f; KnChoose(); Vector3 at = g.GetPosition(); at.y = TmFloor(at, at.y + 0.3f);
            var near = new List<(DestructibleProp p, MeshFilter m, float far)>();
            foreach (var p in FindObjectsOfType<DestructibleProp>())
            {
                if (_tqHad.TryGetValue(p.gameObject, out float had) && now - had < TqAgain) continue;
                if (_tqNoWay.TryGetValue(p.gameObject, out var no) && now < no.till && Flat(no.at - at).magnitude < 5f && Mathf.Abs(no.at.y - at.y) < 1f) continue;
                Vector3 d = p.transform.position - at; if (Flat(d).magnitude > TqReach || d.y < -1f || d.y > 2.5f * u) continue;
                var m = CupMesh(p.gameObject); if (m == null || m.sharedMesh.name.StartsWith("Cup_", System.StringComparison.Ordinal)) continue;
                float urge = KnUrge(m.sharedMesh.name); if (urge < -50f) continue; near.Add((p, m, Flat(d).magnitude + (m.sharedMesh.name.StartsWith("Food_", System.StringComparison.Ordinal) ? 6f : 0f) + Random.Range(0f, 4f) - urge));   // (rather a bottle; not always the nearest)
            }
            foreach (var (p, m, _) in near.OrderBy(x => x.far).Take(4))
            {
                Vector3 mid = m.GetComponent<MeshRenderer>().bounds.center;
                for (int i = 0; i < 12; i++)
                    foreach (float r in new[] { 0.42f, 0.6f })   // (her own size; `u` makes it metres)
                    {   // from her side of it first
                        float turn = (i + 1) / 2 * (i % 2 == 0 ? 30f : -30f); Vector3 o = Quaternion.Euler(0f, turn, 0f) * (Flat(at - mid).sqrMagnitude > 0.01f ? Flat(at - mid).normalized : Vector3.forward), s = mid + o * r * u; s.y = TmFloor(s, mid.y + 0.3f);
                        float up = (mid.y - s.y) / u; if (up < -0.1f || up > 1.6f || r > 0.5f && up < TqLow || !TmClear(g, s + o * 0.5f, s)) continue;
                        var way = TinyWay(g, at, s); if (way == null) { if (r > 0.5f) break; continue; }
                        _tqNext = now + (Tall ? Random.Range(120f, 200f) : Random.Range(130f, 220f)); _tgIdle = false; if (Tall) _szUntil = Mathf.Max(_szUntil, now + 45f);   // (time enough to drink it)
                        Log.LogInfo($"[Taste] curious about {m.sharedMesh.name}, {Flat(mid - at).magnitude:0.0} m away, {up * u:0.00} m up");
                        _tlRun = StartCoroutine(TinyTasteRun(g, p, m, way)); return true;
                    }
                if (_tqNoWay.Count > 300) _tqNoWay.Clear(); _tqNoWay[p.gameObject] = (now + 240f, at);
            }
            if (_debug.Value) Log.LogInfo($"[Taste] nothing she can get at ({near.Count} near)"); _tqNext = now + (Tall ? 20f : 40f); return false;
        }

        /// <summary>The corners from here to there on her feet, the last one the spot itself; null: no way.</summary>
        private List<Vector3> TinyWay(Giantess g, Vector3 at, Vector3 spot)
        {
            var way = new List<Vector3>();
            if (!TmClear(g, at, spot))
            {
                if (Time.time < _tqPlan) return null; _tqPlan = Time.time + 0.01f;   // (a search costs time: one a frame)
                if (!WalkPlan(g, spot, false, out var o, out _)) return null;
                way = o.legs.SelectMany(l => l.pts).Where(q => Flat(q - at).magnitude > 0.4f && Flat(q - spot).magnitude > 0.5f).ToList();
                Vector3 last = at; foreach (var q in way.Append(spot)) { Vector3 w = q; w.y = TmFloor(q, Mathf.Min(last.y + 1f, q.y + 0.3f)); if (!TmClear(g, last, w)) return null; last = w; }
            }
            way.Add(spot); return way;
        }
        private float _tqPlan;

        private IEnumerator TinyTasteRun(Giantess g, DestructibleProp p, MeshFilter m, List<Vector3> way)
        {
            yield return null; Vector3 mid = m.GetComponent<MeshRenderer>().bounds.center, spot = way[way.Count - 1];
            bool On() => g != null && p != null && p.gameObject.activeInHierarchy && !_tmCome && TmFree() && !(_tmFollow && PlayerDriver.LocalPlayer != null && Flat(PlayerDriver.LocalPlayer.transform.position - g.GetPosition()).magnitude > 12f);
            TinyLookAt(p.transform); TinySmile(ExpressionEnum.NeutralAlt, ExpressionEnum.MouthO, 5f);
            int leg = 0; _tmFace = Flat(mid - spot).normalized; _tmStop = 0.1f; _tmGoal = way[0]; _tmThrough = way.Count > 1; yield return null; yield return null;
            for (float t = 0f; t < 40f && On() && (_tmGoing || TmBusy); t += Time.deltaTime)
            {
                if (leg < way.Count - 1 && CornerDone(g, way, leg, 1f)) { _tmGoal = way[++leg]; _tmThrough = leg < way.Count - 1; _tmPick = 0f; }
                yield return null;
            }
            _tmThrough = false; _tmGoal = null; _tmStop = -1f;
            for (float t = 0f; t < 1.5f && TmBusy; t += Time.deltaTime) yield return null;
            _tmArrived = false;
            if (!On() || TmBusy || _tkGraph.IsValid() || Flat(mid - g.GetPosition()).magnitude > Mathf.Max(1f, _szMul)) { Log.LogInfo("[Taste] she leaves it"); if (g != null) TinyLookAt(null); _tlRun = null; yield break; }
            SayIdle(CharacterType.Akipo, KnWants(m.sharedMesh.name) ?? new[] { TqLines[_tqRound++ % TqLines.Length] }, true);
            for (float t = 0f; t < 1.4f && On(); t += Time.deltaTime) yield return null;
            if (!On()) { if (g != null) TinyLookAt(null); _tlRun = null; yield break; }

            // she takes it: bending down for it, or just reaching out
            var clip = mid.y - g.GetPosition().y < TqLow * Mathf.Max(1f, _szMul) ? TinyClipOf("hwc_picking_up") : null; bool has = false; _tqAt = mid; _tkClose = true; HoldFidgets(g);
            if (clip != null)
            {
                FoursLimbs(g, true); _tkGraph = PlayableGraph.Create("HWC.Pick"); _tkGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
                var c = AnimationClipPlayable.Create(_tkGraph, clip); c.SetApplyFootIK(false); c.SetApplyPlayableIK(false); c.SetSpeed(0);
                _tkOut = AnimationPlayableOutput.Create(_tkGraph, "pick", g.animator); _tkOut.SetSourcePlayable(c); _tkOut.SetWeight(0f); _tkGraph.Play();
                for (float t = 0.3f; t < TqUp && g != null && _tkGraph.IsValid(); t += Time.deltaTime * TqSpeed)
                {
                    HoldFidgets(g); c.SetTime(t); _tkOut.SetWeight(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(t - 0.3f, TqUp - t) / 0.6f)));
                    _tqReach = !has && t > TqGrab - 0.9f; if (!has && t >= TqGrab) { if (!TqTake(p, m)) break; has = true; }
                    yield return null;
                }
                if (_tkGraph.IsValid()) _tkGraph.Destroy();
            }
            else
            {
                _tqReach = true; for (float t = 0f; t < 0.8f && g != null; t += Time.deltaTime) { HoldFidgets(g); yield return null; }
                has = g != null && TqTake(p, m); _tqReach = false; for (float t = 0f; t < 0.6f && g != null; t += Time.deltaTime) { HoldFidgets(g); yield return null; }
            }
            _tqReach = false; if (g != null) TinyLookAt(null);
            if (g == null || !has || _cuHers == null) { _tlRun = null; if (g != null) { TinyKissStop(); FoursLimbs(g, false); TinyStance(g); } yield break; }
            StartCoroutine(PotionPopSoon(g, _cuHers.name, 0.9f)); var drink = TinyDrinkRun(g); while (drink.MoveNext()) yield return drink.Current;   // (it ends with _tlRun = null)
        }

        private bool TqTake(DestructibleProp p, MeshFilter m)
        {
            if (p == null || m == null || !p.gameObject.activeInHierarchy || _cuHers != null) { Log.LogInfo("[Taste] it is gone"); return false; }
            _cuHers = CupCopy(m, p.gameObject); _tqHad[p.gameObject] = Time.time; p.gameObject.SetActive(false); _siSips = 2; Log.LogInfo($"[Taste] she takes {_cuHers.name}"); return true;
        }

        /// <summary>LateUpdate: her left hand on it (that is the one she drinks with).</summary>
        private void TqPose(Giantess g)
        {
            _tqW = Mathf.MoveTowards(_tqW, _tqReach ? 1f : 0f, Time.deltaTime / 0.6f); if (_tqW > 0f) TinyArm(g, _tqAt, Mathf.SmoothStep(0f, 1f, _tqW), true);
        }
    }
}
