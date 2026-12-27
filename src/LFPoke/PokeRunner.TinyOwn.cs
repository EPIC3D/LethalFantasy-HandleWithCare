using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo has a mind of her own. Once the twins have seen her (or one of them has put her down again) she goes and has a look at their feet, one after the other. When she has seen enough she comes
    /// after you for a while, or goes back to her own place, where the bottles are. Left alone far from there she goes back too.
    /// </summary>
    public partial class PokeRunner
    {
        private const float OwnAgain = 240f, OwnFollow = 180f, OwnAlone = 90f, OwnHome = 10f, OwnNear = 5f;   // s until she looks at the same twin's feet again; s she follows you by herself; s without you; m from her place = there; twin hip heights
        private float _toAt, _toTill = -1f, _toGo = -1f, _toFollowTill = -1f, _toHomeNext, _toSayNext = -99f; private readonly Dictionary<Giantess, float> _toMet = new Dictionary<Giantess, float>();
        private void OwnReset() { _toTill = _toGo = _toFollowTill = -1f; _toHomeNext = Time.time + 30f; }

        /// <summary>The twins have had a word about her, or put her down.</summary>
        private void OwnMeet(float after) { _toAt = Time.time + after; _toTill = Time.time + 180f; _toGo = -1f; }

        private bool OwnToMeet(Giantess x, Vector3 at) => TwinThere(x) && !FeetBusy(x) && Flat(x.GetPosition() - at).magnitude < OwnNear * HipUnit(x) && !(_toMet.TryGetValue(x, out float t) && Time.time - t < OwnAgain);

        /// <summary>From TinyActs: true = she is off.</summary>
        private bool TinyOwn(Giantess g, Camera cam, bool talk)
        {
            float now = Time.time, far = Flat(cam.transform.position - g.GetPosition()).magnitude; Vector3 at = g.GetPosition();
            if (_toFollowTill > 0f && now > _toFollowTill && now - _siSince > 10f) { _toFollowTill = -1f; if (_tmFollow && !_tmGoing) { _tmFollow = false; _tqAlone = now; Log.LogInfo("[Own] she has followed you long enough"); } }
            if (_toTill > 0f && now < _toAt || _toGo > 0f && now < _toGo) { _siNext = Mathf.Max(_siNext, now + 4f); _tcNext = Mathf.Max(_tcNext, now + 20f); return false; }   // (first things first: no seat now)
            if (talk || TmBusy || InputTaken || _poKind != Potion.None || _poSleepy || _poDrowsy > now || now < _poLove || _cuHers != null || _rpWantAt >= 0f || _tlKissAt >= 0f || _tmCome) return false;
            if (_toTill > 0f)
            {
                if (_tmFollow && (far > 12f || now - _siSince < 3f)) { if (now > _toTill) _toTill = -1f; return false; }   // (she goes with you)
                if (now < _toTill && AllGiantesses().Any(x => x != null && x != g && OwnToMeet(x, at))) { _toAt = now + 6f; _tgIdle = false; _tlRun = StartCoroutine(OwnFeetRun(g)); return true; }
                _toTill = -1f; _toGo = now + 6f; return false;
            }
            if (_toGo > 0f)
            {   // seen enough
                _toGo = -1f; if (_tmFollow) return false;
                if (far < 25f && Random.value < 0.6f)
                {
                    _tmFollow = true; _tmNo = false; _tmPlan = 0f; _toFollowTill = now + OwnFollow; Log.LogInfo("[Own] she comes after you by herself"); TinyNodYes(1.4f); TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 3f);
                    if (far > 4f) SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_HOUSE_IDLE_1", DialogueExpression.Smile), true);   // Wow, I can barely follow you sometimes
                    return true;
                }
                return OwnGoHome(g, at, far);
            }
            if (!_tmFollow && now > _toHomeNext && now - _tqAlone > OwnAlone && far > 8f) return OwnGoHome(g, at, far);
            return false;
        }

        // ---------------------------------------------------------------- in love, her usual small size (big: PokeRunner.LoveCarry.cs; you tiny: PokeRunner.LovePalm.cs)
        private bool _loOn, _loHad, _loKissed; private float _loShame;   // had: she followed you before it already
        /// <summary>Update, from PotionTick: in love she comes after you all the time, whatever you say.</summary>
        private void LoveTick(Giantess g)
        {
            float now = Time.time; if (now >= _poLove || _szMul != 1f || _youSmall || _tinyEnd || _poSleepy || _poDrowsy > now || _mxCud > now)
            {
                if (_loOn) { _loShame = now >= _poLove && _loKissed && _szMul == 1f && !_youSmall ? now + 20f : 0f; _loKissed = false; } LoveEnd();
                if (now < _loShame && now >= _poLove && _szMul == 1f && !_youSmall) LoShameStart(g); return;
            }   // (sleepy as well: she wants you in bed instead)
            if (!_loOn) { _loOn = true; _loShame = 0f; _loHad = _tmFollow; _tmPlan = 0f; _tmNo = false; Log.LogInfo("[Love] she comes after you"); }
            _tmFollow = true; _rpWantAt = -1f; var pl = PlayerDriver.LocalPlayer;
            if (pl != null && !TinyInArms && Flat(pl.transform.position - g.GetPosition()).magnitude > 5f) _poBrisk = Mathf.Max(_poBrisk, now + 0.5f);   // she hurries
        }
        /// <summary>It has worn off, and she kissed you: as soon as she is free it dawns on her.</summary>
        private void LoShameStart(Giantess g)
        {
            if (TinyInArms) { _loShame = 0f; Log.LogInfo("[Love] it wears off (in your arms)"); TinySmile(ExpressionEnum.EmbarrasedMax, ExpressionEnum.MouthO, 9f); SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_2_2", DialogueExpression.EmbarrasedMax), true); return; }   // I wasn't prepared for how… intimate that was, t-that's all
            if (_tgIdle) _tgStop = true; if (_tlRun != null || TmBusy || !TmFree()) return;
            _loShame = 0f; Log.LogInfo("[Love] it wears off: what has she done!"); _tlRun = StartCoroutine(LoShameRun(g));
        }
        /// <summary>Her usual small size: a start, she turns away, and then comes round, bashful. (Bigger, or you tiny: LvShame.)</summary>
        private IEnumerator LoShameRun(Giantess g)
        {
            yield return null; bool Talks() => DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress;
            AskHush(); TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, 3f); for (float t = 0f; t < 2f; t += Time.deltaTime) yield return null;
            TinySmile(ExpressionEnum.EmbarrasedMax, ExpressionEnum.MouthO, 25f); var turn = LvTurn(g, true); while (turn.MoveNext()) yield return turn.Current;
            SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_2_2", DialogueExpression.EmbarrasedMax), true);   // I wasn't prepared for how… intimate that was, t-that's all
            for (float t = 0f; t < 12f && g != null && (t < 4.5f || Talks()); t += Time.deltaTime) yield return null;
            if (g == null) { _tlRun = null; yield break; }
            turn = LvTurn(g, false); while (turn.MoveNext()) yield return turn.Current;
            TinySmile(ExpressionEnum.EmbarrasedMax, ExpressionEnum.MouthSmile, 8f); _tlLook = null; _tlRun = null; if (_slKind != Potion.Love) TinyReply("hwc_bashful", 0.4f, true);   // (else: a slap)
        }
        private void LoveEnd() { if (!_loOn) return; _loOn = false; _tmFollow = _loHad; }

        private bool OwnGoHome(Giantess g, Vector3 at, float far)
        {
            _toHomeNext = Time.time + 60f; if (!_walkHome.TryGetValue(g, out var h) || Flat(h.pos - at).magnitude < OwnHome) return false;
            if (far < 15f && Time.time > _toSayNext) { _toSayNext = Time.time + 120f; SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_LARGEMODE_FIRST_2_3", DialogueExpression.Smile), true); }   // I'll be over there if you need me
            _tgIdle = false; _tlRun = StartCoroutine(OwnHomeRun(g, h.pos)); return true;
        }

        private IEnumerator OwnHomeRun(Giantess g, Vector3 home)
        {
            yield return null; Vector3 at = g.GetPosition(); at.y = TmFloor(at, at.y + 0.3f); home.y = TmFloor(home, home.y + 0.5f); float was = Flat(home - at).magnitude;
            var way = OwnWay(g, at, home, was - 5f); if (way == null) { Log.LogInfo($"[Own] no way back to her place ({was:0.0} m)"); _tlRun = null; yield break; }
            Log.LogInfo($"[Own] back to her own place, {was:0.0} m, {way.Count - 1} corners");
            bool On() => g != null && !_tmCome && !_tmFollow && TmFree();
            var walk = OwnWalk(g, way, Flat(way[way.Count - 1] - (way.Count > 1 ? way[way.Count - 2] : at)).normalized, 150f, On); while (walk.MoveNext()) yield return walk.Current;
            if (g != null && On())
            {
                float left = Flat(home - g.GetPosition()).magnitude; Log.LogInfo($"[Own] there, {left:0.0} m from her place");
                if (left < OwnHome) { _tqAlone = Mathf.Min(_tqAlone, Time.time - TqAlone); _tqNext = Time.time + Random.Range(8f, 20f); }   // (what is in those bottles?)
                else _toHomeNext = Time.time + 5f;   // on from here
            }
            _tlRun = null;
        }

        /// <summary>To the nearest foot of a twin she hasn't looked at yet; there the same happens as when you put her beside it.</summary>
        private IEnumerator OwnFeetRun(Giantess g)
        {
            yield return null; Vector3 at = g.GetPosition(); at.y = TmFloor(at, at.y + 0.3f); var spots = new List<(Giantess x, Vector3 p, Vector3 mid, float far)>();
            foreach (var x in AllGiantesses().ToArray())
            {
                if (x == null || x == g || !OwnToMeet(x, at)) continue; float u = HipUnit(x);
                foreach (bool left in new[] { true, false })
                {
                    var f = x.animator.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot); var t = ToesOf(x, left); if (f == null || t == null) continue; Vector3 mid = Vector3.Lerp(f.position, t.position, 0.7f);
                    for (int i = 0; i < 16; i++)
                        foreach (float r in new[] { 0.15f, 0.2f })
                        {
                            Vector3 p = mid + Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward * (r * u); p.y = TmFloor(p, at.y + 1f); if (Mathf.Abs(p.y - at.y) > 1.5f) continue;
                            Vector3 q = p; TmAround(g, ref q, 1f); if ((q - p).magnitude > 0.05f || !TmClear(g, p + Flat(p - mid).normalized * 0.6f, p)) continue;   // room to stand there
                            spots.Add((x, p, mid, Flat(p - at).magnitude));
                        }
                }
                yield return null; if (g == null) { _tlRun = null; yield break; }
            }
            List<Vector3> way = null; (Giantess x, Vector3 p, Vector3 mid, float far) s = default; int plans = 0; var near = spots.OrderBy(c => c.far).ToList();
            foreach (var c in near) if (TmClear(g, at, c.p)) { s = c; way = new List<Vector3> { c.p }; break; }
            if (way == null) for (int i = 0; i < near.Count && plans < 4; i += Mathf.Max(1, near.Count / 4), plans++)
            {   // (a search costs time: one a frame)
                way = OwnWay(g, at, near[i].p, 0.3f); if (way != null) { s = near[i]; break; }
                yield return null; if (g == null) { _tlRun = null; yield break; }
            }
            if (way == null || s.x == null) { Log.LogInfo($"[Own] no way to their feet ({spots.Count} places)"); _toTill = -1f; _toGo = Time.time + 6f; _tlRun = null; yield break; }
            _toMet[s.x] = Time.time; Log.LogInfo($"[Own] she goes to have a look at {s.x.dialogue.character}'s foot, {s.far:0.0} m, {way.Count - 1} corners");
            TinyLookAt(s.x.animator.GetBoneTransform(HumanBodyBones.LeftFoot)); TinySmile(ExpressionEnum.NeutralAlt, ExpressionEnum.MouthO, 5f);
            var big = s.x; bool On() => g != null && big != null && TwinThere(big) && !FeetBusy(big) && !_tmCome && TmFree() && !(_tmFollow && PlayerDriver.LocalPlayer != null && Flat(PlayerDriver.LocalPlayer.transform.position - g.GetPosition()).magnitude > 12f);
            var walk = OwnWalk(g, way, Flat(s.mid - s.p).normalized, 60f, On); while (walk.MoveNext()) yield return walk.Current;
            if (g != null) TinyLookAt(null);
            if (!On() || TmBusy || _tkGraph.IsValid()) { Log.LogInfo("[Own] she leaves it"); _tlRun = null; yield break; }
            at = g.GetPosition(); if (!TinyFootSpot(at, at, out var pos, out var fwd)) { Log.LogInfo("[Own] the foot is out of her reach"); _tlRun = null; yield break; }
            _tmSceneNext = Time.time + 240f; var go = TinyFootGo(g, _tfG, pos, fwd); while (go.MoveNext()) yield return go.Current;   // (it ends with _tlRun = null)
        }

        /// <summary>The corners to walk round on her feet; as far as she can get, if that is nearer than this to the spot. Null: no way.</summary>
        private List<Vector3> OwnWay(Giantess g, Vector3 at, Vector3 spot, float within)
        {
            if (TmClear(g, at, spot)) return new List<Vector3> { spot };
            if (!WalkPlan(g, spot, false, out var o, out _)) return null;
            var way = new List<Vector3>(); Vector3 last = at; bool all = true;
            foreach (var q in o.legs.SelectMany(l => l.pts).Where(q => Flat(q - at).magnitude > 0.4f && Flat(q - spot).magnitude > 0.5f)) { Vector3 w = q; w.y = TmFloor(q, Mathf.Min(last.y + 1f, q.y + 0.3f)); if (!TmClear(g, last, w)) { all = false; break; } way.Add(w); last = w; }
            if (all && TmClear(g, last, spot)) { way.Add(spot); return way; }
            return way.Count > 0 && Flat(last - spot).magnitude < within ? way : null;
        }

        /// <summary>On to the next corner early only if nothing is between (else she cuts through the wall beside a door, or past the stairs).</summary>
        private static bool CornerDone(Giantess g, List<Vector3> way, int leg, float early)
        {
            Vector3 at = g.GetPosition(); float left = Flat(way[leg] - at).magnitude;
            return left < 0.35f || left < early && Time.frameCount % 6 == 0 && TmClear(g, at, way[leg + 1]);
        }

        private IEnumerator OwnWalk(Giantess g, List<Vector3> way, Vector3 face, float most, System.Func<bool> on)
        {
            int leg = 0, again = 0; float look = Time.time + 0.5f; Vector3 end = way[way.Count - 1]; _tmFace = face == Vector3.zero ? g.transform.forward : face; _tmStop = 0.15f; _tmGoal = way[0]; _tmThrough = way.Count > 1; yield return null; yield return null;
            for (float t = 0f; t < most && on() && Time.time >= _poHold && (_tmGoing || TmBusy); t += Time.deltaTime)
            {
                Vector3 at = g.GetPosition(); at.y = TmFloor(at, at.y + 0.3f); float left = Flat(way[leg] - at).magnitude;
                if (leg < way.Count - 1 && CornerDone(g, way, leg, 1f)) { _tmGoal = way[++leg]; _tmThrough = leg < way.Count - 1; _tmPick = 0f; }
                else if (Time.time > look && left > 0.8f && way.Count > 1 && !Tall && Time.time >= _doWait)
                {   // off her way (pushed, or a thing moved): another way, never through the wall
                    look = Time.time + 0.4f;
                    if (!TmClear(g, at, way[leg]))
                    {
                        var other = again++ < 3 ? OwnWay(g, at, end, 0.3f) : null; Log.LogInfo($"[Tiny] something between her and her next corner ({left:0.0} m): " + (other != null ? "another way" : "she gives it up") + (_debug.Value ? $"; {_tmWhy}, height {at.y:0.00} to {way[leg].y:0.00}" : "")); if (other == null) break;
                        way = other; leg = 0; look = Time.time + 1.5f; _tmGoal = way[0]; _tmThrough = way.Count > 1; _tmPick = 0f;
                    }
                }
                yield return null;
            }
            _tmThrough = false; _tmGoal = null; _tmStop = -1f;
            for (float t = 0f; t < 1.5f && TmBusy; t += Time.deltaTime) yield return null;
            _tmArrived = false;
        }
    }
}
