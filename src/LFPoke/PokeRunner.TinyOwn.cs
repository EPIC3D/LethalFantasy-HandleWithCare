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
        private void OwnReset() { _toTill = _toGo = _toFollowTill = -1f; _toHomeNext = Time.time + 30f; _toTries = 0; _toBest = float.MaxValue; }
        private int _toTries; private float _toBest = float.MaxValue; private Vector3 _toLast; private const int OwnTries = 3;   // on her way home: tries in a row that brought her no nearer; how near she has been

        private float _toTwins = -1f;
        /// <summary>She has been with the twins a short while ago: other things now. (What you do, or they, still works; she just doesn't go there by herself.)</summary>
        private bool OwnSeenTwins => Time.time < _toTwins;
        private void OwnTwinsDone() { _toTwins = Time.time + Random.Range(360f, 540f); _swNext = Mathf.Min(_swNext < 0f ? float.MaxValue : _swNext, Time.time + Random.Range(60f, 100f)); if (_debug.Value) Log.LogInfo($"[Own] enough of the twins for {_toTwins - Time.time:0} s"); }

        /// <summary>The twins have had a word about her, or put her down.</summary>
        private void OwnMeet(float after) { if (OwnSeenTwins) return; _toAt = Time.time + after; _toTill = Time.time + 180f; _toGo = -1f; }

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
                _toGo = -1f; OwnTwinsDone(); if (_tmFollow) return false;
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
            if (Flat(at - _toLast).magnitude > 10f) { _toTries = 0; _toBest = float.MaxValue; } _toLast = at;   // (carried or led somewhere else since: a new way home)
            _tgIdle = false; _tlRun = StartCoroutine(OwnHomeRun(g, h.pos)); return true;
        }

        private IEnumerator OwnHomeRun(Giantess g, Vector3 home)
        {
            yield return null; Vector3 at = g.GetPosition(); at.y = TmFloor(at, at.y + 0.3f); home.y = TmFloor(home, home.y + 0.5f); float was = Flat(home - at).magnitude;
            if (was < _toBest - 3f) { _toBest = was; _toTries = 0; }
            else if (++_toTries >= OwnTries)
            {   // on foot it doesn't work
                _tlRun = null; if (g == null || _tinyBusy || _tinyEnd || _twAt > 0f || _szMul != 1f || !TmFree() || TmBusy || _tkGraph.IsValid()) yield break;
                _toTries = 0; _toBest = float.MaxValue; _tinyBusy = _shrinking = true; _tinyRun = StartCoroutine(OwnMagicRun(g, was)); yield break;
            }
            var way = OwnWay(g, at, home, was - 2f, part: true); if (way == null) { _toHomeNext = Time.time + 15f; Log.LogInfo($"[Own] no way back to her place ({was:0.0} m); {_tmWhy}"); if (TmInBody(g, at) != null) { var off = TmStepOff(g); while (off.MoveNext()) yield return off.Current; _toHomeNext = Time.time + 5f; } _tlRun = null; yield break; }
            Log.LogInfo($"[Own] back to her own place, {was:0.0} m, {way.Count - 1} corners");
            bool On() => g != null && !_tmCome && !_tmFollow && TmFree();
            var walk = OwnWalk(g, way, Flat(way[way.Count - 1] - (way.Count > 1 ? way[way.Count - 2] : at)).normalized, 150f, On); while (walk.MoveNext()) yield return walk.Current;
            if (g != null) _toLast = g.GetPosition();
            if (g != null && On())
            {
                float left = Flat(home - g.GetPosition()).magnitude; Log.LogInfo($"[Own] there, {left:0.0} m from her place");
                if (left < OwnHome) { _toTries = 0; _toBest = float.MaxValue; _tqAlone = Mathf.Min(_tqAlone, Time.time - TqAlone); _tqNext = Time.time + Random.Range(8f, 20f); }   // (what is in those bottles?)
                else _toHomeNext = Time.time + 5f;   // on from here
            }
            _tlRun = null;
        }

        /// <summary>No way home on her feet, whatever she tries: she tries it with magic. She goes up in sparks where she is, smaller and smaller, and comes out of them at her own place.</summary>
        private IEnumerator OwnMagicRun(Giantess g, float far)
        {   // (`_tinyBusy` is hers till the end; StopAllTiny may cut it short: whoever does that sets her size and place)
            Log.LogInfo($"[Own] no way home on foot ({far:0.0} m): by magic"); TmHalt(); TinyLookAt(null); _rpWantAt = _tlKissAt = -1f; _tmArrived = false;
            float full = g.scale; Vector3 at = g.GetPosition(); Quaternion rot = g.GetRotation(); var h = _walkHome[g];
            TinySmile(ExpressionEnum.Serious, ExpressionEnum.MouthI, 3f); OwnSparks(g, 1.4f);
            try { g.sfxManager?.shrinkingParticleSystem?.Play(); g.sfxManager?.growthStartAudioSource?.PlayAudioOneshot(); g.fresnelAnimation?.ApplyGrowthSmallBurst(); } catch { }
            yield return new WaitForSeconds(0.7f);   // (she gathers it)
            const float Len = 0.7f, Least = 0.06f;
            for (float t = 0f; t < Len && g != null; t += Time.deltaTime) { TinySize(g, full * Mathf.Lerp(1f, Least, Mathf.SmoothStep(0f, 1f, t / Len)), at, rot); yield return null; }
            if (g != null)
            {
                Vector3 to = OwnHomeSpot(g, h.pos); _tmTrail.Clear(); TinySize(g, full * Least, to, h.rot); yield return new WaitForSeconds(0.4f);
                if (g != null)
                {
                    OwnSparks(g, 1.2f); try { g.fresnelAnimation?.ApplyGrowthSmallBurst(); } catch { }
                    for (float t = 0f; t < Len && g != null; t += Time.deltaTime) { TinySize(g, full * Mathf.Lerp(Least, 1f, Mathf.SmoothStep(0f, 1f, t / Len)), to, h.rot); yield return null; }
                }
                if (g != null)
                {
                    TinySize(g, full, to, h.rot); try { g.sfxManager?.shrinkingParticleSystem?.Stop(); g.sfxManager?.PlayGrowthImpactSmall(); g.UpdateFootstepAudio(); } catch { }
                    TinyStance(g); _tsAt = Time.time + 1.5f; _tsFixes = 0; TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, 3f); TinyReply("hwc_look_surprised", 0.8f, false);   // (it worked!)
                    var pl = PlayerDriver.LocalPlayer; if (pl != null && Flat(pl.transform.position - to).magnitude < 15f) SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_GROW_END_15_1", DialogueExpression.Smile), true);   // Oh wow… that tingling sensation…
                    Log.LogInfo($"[Own] there, {Flat(h.pos - g.GetPosition()).magnitude:0.0} m from her place");
                }
            }
            _toHomeNext = Time.time + 60f; _tqAlone = Mathf.Min(_tqAlone, Time.time - TqAlone); _tqNext = Time.time + Random.Range(12f, 24f); _tinyBusy = _shrinking = false; TinyPassSoon();
        }
        private void OwnSparks(Giantess g, float seconds) { var hips = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Hips) : null; if (hips != null) StartCoroutine(OwnSparkRun(hips.position, seconds)); }
        /// <summary>Golden sparks that rise in a spiral round this place, as high as she is.</summary>
        private IEnumerator OwnSparkRun(Vector3 mid, float seconds)
        {
            var ps = MakeSparks(null, new Color(1f, 0.85f, 0.4f)); if (ps == null) yield break; ps.name = "HWC.HomeSparks"; Destroy(ps.gameObject, seconds + 2.5f); float owed = 0f;
            for (float t = 0f; t < seconds && ps != null; t += Time.deltaTime)
            {
                for (owed += Time.deltaTime * 90f; owed >= 1f; owed -= 1f)
                {
                    float a = t * 9f + Random.Range(0, 3) * 2.094f, r = Random.Range(0.25f, 0.5f); Vector3 o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); Color c = Color.Lerp(new Color(1f, 0.85f, 0.4f), Color.white, Random.value * 0.7f);
                    ps.Emit(new ParticleSystem.EmitParams { position = mid + o * r + Vector3.up * Random.Range(-0.85f, 0.5f), velocity = Vector3.Cross(Vector3.up, o) * -0.5f + Vector3.up * Random.Range(0.4f, 1.1f), startSize = Random.Range(0.03f, 0.09f), startLifetime = Random.Range(0.6f, 1.3f), startColor = c }, 1);
                }
                yield return null;
            }
        }
        /// <summary>Her own place, or close to it if something (or you) stands there now.</summary>
        private Vector3 OwnHomeSpot(Giantess g, Vector3 home)
        {
            var pl = PlayerDriver.LocalPlayer; Vector3 you = pl != null ? pl.transform.position : Vector3.one * 9999f;
            foreach (float r in new[] { 0f, 1f, 2f, 3f, 4.5f })
                for (int i = 0; i < (r == 0f ? 1 : 10); i++)
                {
                    Vector3 p = home + Quaternion.Euler(0f, i * 36f, 0f) * Vector3.forward * r; p.y = TmFloor(p, home.y + 0.4f); if (Mathf.Abs(p.y - home.y) > 1f || Flat(p - you).magnitude < 0.9f || TmInBody(g, p) != null) continue;
                    if (TmClear(g, p, p + Vector3.forward * 0.4f) && TmClear(g, p, p - Vector3.forward * 0.4f)) { p.y = AttachToGroundBase.GetGroundPosition(p).y; return p; }
                }
            return home;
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
                            Vector3 p = mid + Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward * (r * u); p.y = TmFloor(p, at.y + 1f); if (Mathf.Abs(p.y - at.y) > 1.5f || TmWall(p, mid)) continue;   // (never through the wall of a house)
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
        private List<Vector3> OwnWay(Giantess g, Vector3 at, Vector3 spot, float within, bool part = false)   // part: a long straight piece she can't go all of, as far as she can
        {
            bool plain = TmClear(g, at, spot); if (plain && Flat(spot - at).magnitude < 6f) return new List<Vector3> { spot };   // (farther: rather by the paths)
            if (!WalkPlan(g, spot, false, out var o, out _)) return plain ? new List<Vector3> { spot } : null;
            var way = new List<Vector3>(); Vector3 last = at; bool all = true;
            foreach (var q in o.legs.SelectMany(l => l.pts).Where(q => Flat(q - at).magnitude > 0.4f && Flat(q - spot).magnitude > 0.5f)) { Vector3 w = q; w.y = TmFloor(q, Mathf.Min(last.y + 1f, q.y + 0.3f)); if (!TmClear(g, last, w))
                {
                    all = false; if (!part) break; float len = Flat(w - last).magnitude; Vector3 from = last;
                    for (float k = len - 1.5f; k > 1.5f; k -= Mathf.Max(1.5f, len / 16f)) { Vector3 p = Vector3.Lerp(from, w, k / len); p.y = TmFloor(p, Mathf.Max(p.y, from.y) + 1f); if (TmClear(g, from, p)) { way.Add(p); last = p; break; } }
                    break;
                }
                way.Add(w); last = w;
            }
            if (all && TmClear(g, last, spot)) { way.Add(spot); return way; }
            if (plain) return new List<Vector3> { spot };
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
            int leg = 0, again = 0, back = 0; Vector3 from = g.GetPosition(); from.y = TmFloor(from, from.y + 0.3f); float look = Time.time + 0.5f; Vector3 end = way[way.Count - 1]; _tmFace = face == Vector3.zero ? g.transform.forward : face; _tmStop = 0.15f; _tmGoal = way[0]; _tmThrough = way.Count > 1; yield return null; yield return null;
            for (float t = 0f; t < most && on() && Time.time >= _poHold && (_tmGoing || TmBusy); t += Time.deltaTime)
            {
                Vector3 at = g.GetPosition(); at.y = TmFloor(at, at.y + 0.3f); float left = Flat(way[leg] - at).magnitude;
                if (leg < way.Count - 1 && CornerDone(g, way, leg, 1f)) { from = left < 0.35f ? way[leg] : at; _tmGoal = way[++leg]; _tmThrough = leg < way.Count - 1; _tmPick = 0f; }
                else if (Time.time > look && left > 0.8f && way.Count > 1 && !Tall && Time.time >= _doWait)
                {   // off her way (pushed, or a thing moved): another way, never through the wall
                    look = Time.time + 0.4f;
                    if (!TmClear(g, at, way[leg]))
                    {
                        // only beside her line (she turns in a curve; at a door or the foot of the stairs a few centimetres are enough): back onto it. The line itself was looked at before.
                        Vector3 line = Flat(way[leg] - from); float len = line.magnitude, along = len > 0.1f ? Mathf.Clamp(Vector3.Dot(Flat(at - from), line) / len + 0.15f, 0f, len) : 0f; Vector3 q = len > 0.1f ? Vector3.Lerp(from, way[leg], along / len) : from; q.y = TmFloor(q, q.y + 0.3f);
                        if (back < 5 && Flat(q - at).magnitude < 0.8f && Mathf.Abs(q.y - at.y) < 0.6f && TmClear(g, q, way[leg]))
                        {
                            back++; if (_debug.Value) Log.LogInfo($"[Tiny] {Flat(q - at).magnitude:0.00} m beside her line: back onto it"); way = new List<Vector3>(way); way.Insert(leg, q); look = Time.time + 1.2f; _tmGoal = q; _tmThrough = true; _tmPick = 0f; yield return null; continue;
                        }
                        var other = again++ < 3 ? OwnWay(g, at, end, 0.3f) : null; Log.LogInfo($"[Tiny] something between her and her next corner ({left:0.0} m): " + (other != null ? "another way" : "she gives it up") + (_debug.Value ? $"; {_tmWhy}, height {at.y:0.00} to {way[leg].y:0.00}" : "")); if (other == null) break;
                        way = other; leg = 0; from = at; look = Time.time + 1.5f; _tmGoal = way[0]; _tmThrough = way.Count > 1; _tmPick = 0f;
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
