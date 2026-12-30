using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo grown to twice her size (3 m) by the potion, and not in love: she has a life of her own too. A face that changes, looking about, a word about the view, little walks as she likes.
    /// Look at her for a while and, if she is fond of you, she picks you up for one kiss and sets you down again, or blows you one (by turns). (In love: PokeRunner.LoveCarry.cs.)
    /// </summary>
    public partial class PokeRunner
    {
        private const float TaStare = 3f, TaRound = 12f, TaYou = 5.5f;   // s you look at her; m from where she grew / from you, if she follows you
        private float _taLast = -99f, _taNext, _taFace, _taSay, _taLook, _taKissNext, _taWant = -1f, _taKissAt = -1f, _taDown = -1f; private bool _taKissing, _taKeep, _taBlow; private Vector3 _taHome; private string _taDid; private int _taSaid = -1, _taSeen = -1;
        private Coroutine _taRun; private Transform _taEye;
        /// <summary>Only passing the time: she leaves it for anything else.</summary>
        private bool TaIdle => _taRun != null && _taRun == _tlRun;

        private static readonly (string, DialogueExpression)[] TaLines = {
            ("AKIPO_DIALOGUE_GROW_END_50_1", DialogueExpression.Smug),          // How's the new view?
            ("AKIPO_DIALOGUE_GROW_END_49_3", DialogueExpression.Smile),         // Does this new size make me look big?
            ("AKIPO_DIALOGUE_GROW_END_25_3", DialogueExpression.Smile),         // I wonder how big I look to you now…
            ("AKIPO_DIALOGUE_GROW_END_55_3", DialogueExpression.Smile),         // It's not a bad thing to want to be bigger, is it?
        }, TaSeen = {
            ("AKIPO_DIALOGUE_GROW_END_50_2", DialogueExpression.Smug),          // I know that you're looking, don't be shy
            ("AKIPO_DIALOGUE_HOUSE_IDLE_13", DialogueExpression.Smug),          // You keep looking. Do you like what you see? Hehehe
            ("AKIPO_DIALOGUE_GROW_END_2_2", DialogueExpression.Smile),          // Besides, you don't seem to mind looking up at me
            ("AKIPO_DIALOGUE_GROW_END_65_1", DialogueExpression.Smile),         // I'll forgive you for staring
            ("AKIPO_DIALOGUE_HOUSE_IDLE_29", DialogueExpression.Happy),         // Careful you don't strain your neck looking at me!
        };
        private void TaWord((string, DialogueExpression)[] lines, ref int last)
        {
            last = last < 0 ? Random.Range(0, lines.Length) : (last + Random.Range(1, lines.Length)) % lines.Length; _taSay = Time.time + Random.Range(28f, 42f);
            SayIdle(CharacterType.Akipo, One(lines[last].Item1, lines[last].Item2), true);
        }

        /// <summary>From SizedLife, every frame while she is another size.</summary>
        private void TallLife(Giantess g)
        {
            float now = Time.time; var pl = PlayerDriver.LocalPlayer; var cam = Camera.main; if (!Tall || pl == null || cam == null || g.animator == null) return;
            if (now - _taLast > 5f)
            {   // just grown
                _taNext = now + 5f; _taSay = now + 16f; _taKissNext = now + 6f; _taLook = _taFace = 0f; _taDid = null; _taThing = null; _taHome = g.GetPosition(); _tqNext = now + Random.Range(35f, 60f); _kgNext = now + Random.Range(18f, 28f);
            }
            _taLast = now; TinyStill(cam);
            if (now < _poLove || _lvOn || _youSmall || _tinyEnd) { _taWant = -1f; _taKissing = false; return; }
            bool talk = DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress;
            if (!talk && _tnFace <= 0f && now > _taFace)
            {
                float r = Random.value, len = Random.Range(3f, 6f); _taFace = now + len + Random.Range(0.5f, 2f);
                TinySmile(r < 0.45f ? ExpressionEnum.Happy : r < 0.75f ? ExpressionEnum.NeutralAlt : ExpressionEnum.Smug, ExpressionEnum.MouthSmile, len);
            }
            if (_hcOn) { _taWant = -1f; TaHeld(g, now); return; }
            _taKissing = false;
            bool free = TmFree() && !ReachOn && !HiOn && (_tlRun == null || TaIdle) && !InputTaken && _poKind == Potion.None && !_poSleepy && now >= _poTickle && _hicAt < 0f && _snAt < 0f;
            if (!free) { _taWant = -1f; _taLook = 0f; return; }
            if (_taWant > 0f) { TaFetch(g, pl, now); return; }

            // you look at her
            Vector3 at = g.GetPosition(), d = pl.transform.position - at; float far = Flat(d).magnitude;
            if (_tmFollow && (d.y > 0.85f || _hiHidAt >= 0f)) { if (_tgIdle) _tgStop = true; _taLook = 0f; _taNext = now + 4f; return; }   // (you are up there, or hidden: PokeRunner.TallReach.cs)
            bool can = PetYouFree(pl) && !pl.stunned && !pl.killed && pl.playerScale.GetModifiedValue >= 0.7f;
            bool looks = can && !talk && now > _taKissNext && far < 6f && Mathf.Abs(d.y) < 1f && Vector3.Angle(cam.transform.forward, at + Vector3.up * 0.78f * TinyMetres * _szMul - cam.transform.position) < 20f;
            if (!looks) _taLook = 0f; else if (_taLook <= 0f) _taLook = now + TaStare;
            if (looks && now > _taLook)
            {
                _taLook = 0f; _taKissNext = now + (KissMay ? 32f : 25f); _taNext = now + 7f; if (TaIdle) TinyLifeEnd();
                if (!KissMay) { Log.LogInfo("[Tall] you look at her: shy"); TaWord(TaSeen, ref _taSeen); TaAct(g, "hwc_bashful", ExpressionEnum.EmbarrasedMin, true); return; }
                bool blow = _taBlow; _taBlow = !blow;
                if (blow) { TaBlow(g); return; }
                Log.LogInfo("[Tall] you look at her: up with you, for a kiss"); _ytFetch = false; _taWant = now + 6f; _szUntil = Mathf.Max(_szUntil, now + 20f); TinySmile(ExpressionEnum.Smug, ExpressionEnum.MouthSmile, 4f); return;
            }

            if (_tlRun != null || TmBusy || talk || _tmCome) { _taNext = Mathf.Max(_taNext, now + 1.5f); return; }
            if (now > _taSay && far < 10f) { TaWord(TaLines, ref _taSaid); TaAct(g, MoTalk(), ExpressionEnum.Smug, true); return; }
            if (YtCome(pl, far, Mathf.Abs(d.y), can)) return;
            if (!looks && TinyTaste(g, cam, talk)) { _taDid = "taste"; _taNext = now + 8f; return; }   // (a bottle on a table: she just takes it)
            if (now < _taNext || looks) return;
            if (TaKneel(g, pl, far)) { _taDid = "kneel"; return; }
            _taNext = now + Random.Range(6f, 12f);
            if (_taDid != "see" && Random.value < 0.7f && TaSee(g, pl, far)) { _taDid = "see"; return; }
            if (_taDid != null && _taDid != "walk" && Random.value < 0.35f) if (TaStroll(g, pl, far)) { _taDid = "walk"; return; }
            string pick; int n = 0;
            do { float r = Random.value; pick = _taDid == null || r < 0.45f ? "hwc_look_explore" : r < 0.62f ? "hwc_weight_shift" : r < 0.77f ? "hwc_thinking" : r < 0.88f ? "hwc_happy_hand" : "hwc_look_bored"; } while (pick == _taDid && n++ < 5);
            _taDid = pick; TaAct(g, pick, pick == "hwc_happy_hand" || pick == "hwc_look_explore" ? ExpressionEnum.Happy : ExpressionEnum.NeutralAlt, false);
        }

        private void TaAct(Giantess g, string clip, ExpressionEnum eye, bool faceYou)
        {
            if (_tlRun != null || !TmFree() || TmBusy) return;
            _tgIdle = true; _tgStop = false; _taRun = _tlRun = StartCoroutine(TinyGestureRun(g, clip, eye, ExpressionEnum.MouthSmile, faceYou, null));
        }
        private void TaBlow(Giantess g) { if (_tlRun == null && TmFree() && !TmBusy) _tlRun = StartCoroutine(TinyKissRun(g)); }

        /// <summary>She comes for you; near enough: up.</summary>
        private void TaFetch(Giantess g, PlayerDriver pl, float now)
        {
            Vector3 d = pl.transform.position - g.GetPosition(); bool can = PetYouFree(pl) && !pl.stunned && !pl.killed;
            if (can && Flat(d).magnitude < 2.3f && Mathf.Abs(d.y) < 1.2f)
            {
                _taWant = -1f; TmHalt(); if (_ytFetch) { YtTaken(g); return; } HcStart(g); _taKissing = true; _taKeep = false; _taDown = -1f; _taKissAt = now + 2.5f; return;
            }
            if (!can || now > _taWant || Flat(d).magnitude > 8f) { _taWant = -1f; if (_ytFetch) { _ytFetch = false; TmHalt(); Log.LogInfo("[Toss] you got away"); return; } Log.LogInfo("[Tall] you are out of her reach: she blows it"); TmHalt(); if (can) TaBlow(g); return; }
            _tmCome = true;
        }

        /// <summary>In her arms: the one kiss, then down again (unless you have sent her somewhere: then she keeps you till you jump off).</summary>
        private void TaHeld(Giantess g, float now)
        {
            if (!_taKissing || _hcDownAt >= 0f) return;
            _taKeep |= _hcSent;
            if (_lvK >= 0f) { LvKiss(g, now); if (_lvK < 0f) { _taDown = now + 1.8f; _hcLook = now + 4f; } return; }   // (the same kiss as in love, only one)
            if (_taDown < 0f)
            {
                if (now < _taKissAt || _hcSent || InputTaken || _hicAt >= 0f) return;
                Log.LogInfo("[Tall] one kiss"); _lvRow = 0; _lvRowOf = 1; LvOne(now); return;
            }
            if (now < _taDown) return;
            _taKissing = false; _taNext = now + 6f; if (!_taKeep) HcEnd(true);
        }

        private Transform _taThing;   // what she went to see last
        /// <summary>To something worth a look (a twin, a barrel, what stands on a table): she goes there, stops before it and looks at it for a while.</summary>
        private bool TaSee(Giantess g, PlayerDriver pl, float far)
        {
            if (_tmFollow && (far > TaYou || Mathf.Abs(pl.transform.position.y - g.GetPosition().y) > 0.8f || _tmYouV > 1f)) return false;
            Vector3 at = g.GetPosition(); at.y = TmFloor(at, at.y + 0.3f); Vector3 mid = _tmFollow ? pl.transform.position : _taHome; float round = _tmFollow ? TaYou + 1f : TaRound + 3f;
            var all = new List<(Transform t, Vector3 p, float off, bool twin, float key)>();
            foreach (var x in AllGiantesses()) if (x != null && x != g && TwinFree(x)) all.Add((x.animator.GetBoneTransform(HumanBodyBones.Head) ?? x.transform, x.GetPosition(), 0.9f * HipUnit(x) + 0.6f, true, Random.Range(-6f, 4f)));
            foreach (var c in Physics.OverlapSphere(at, 14f, ~0, QueryTriggerInteraction.Ignore))
            {
                var p = c.GetComponentInParent<DestructibleProp>(); if (p == null || all.Exists(a => a.t == p.transform)) continue; float up = c.bounds.center.y - at.y; if (up < -0.5f || up > 3.5f) continue;
                all.Add((p.transform, c.bounds.center, 1.3f + Mathf.Max(c.bounds.extents.x, c.bounds.extents.z), false, Random.Range(0f, 10f)));
            }
            all.Sort((a, b) => a.key.CompareTo(b.key)); int tries = 0;
            foreach (var (t, p, off, twin, _) in all)
            {
                if (t == _taThing) continue; Vector3 o = Flat(at - p); float d = o.magnitude; if (d < off + 1.5f || d > 16f) continue; if (++tries > 8) break;
                Vector3 to = p + o / d * off; if (Flat(to - mid).magnitude > round || Flat(to - pl.transform.position).magnitude < 1.6f) continue; to.y = TmFloor(to, at.y + 1.5f);
                if (!TmClear(g, at, to)) continue;
                _taThing = t; if (_debug.Value) Log.LogInfo($"[Tall] she goes to look at {(twin ? "a twin" : t.name)}, {d:0.0} m away"); _taRun = _tlRun = StartCoroutine(TaSeeRun(g, t, to, Flat(p - to).normalized, twin)); return true;
            }
            return false;
        }
        private IEnumerator TaSeeRun(Giantess g, Transform t, Vector3 to, Vector3 face, bool twin)
        {
            yield return null;
            bool On()
            {
                var pl = PlayerDriver.LocalPlayer; return g != null && pl != null && t != null && Tall && TmFree() && !_tmCome && !_youSmall && !_tinyEnd && _poKind == Potion.None && Time.time >= _poLove
                    && !(_tmFollow && (_hiHidAt >= 0f || Mathf.Abs(pl.transform.position.y - g.GetPosition().y) > 0.85f || Flat(pl.transform.position - g.GetPosition()).magnitude > TaYou + 3f));
            }
            if (On()) { TinyLookAt(t); TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 4f); var walk = OwnWalk(g, new List<Vector3> { to }, face, 14f, On); while (walk.MoveNext()) yield return walk.Current; }
            if (On() && !TmBusy && Flat(to - g.GetPosition()).magnitude < 1.5f)
            {   // there
                TinySmile(twin ? ExpressionEnum.Smug : ExpressionEnum.NeutralAlt, twin ? ExpressionEnum.MouthSmile : ExpressionEnum.MouthO, 4f); if (twin) TinyNodYes(1.2f);
                float till = Time.time + Random.Range(3.5f, 6.5f); while (Time.time < till && On() && !TmBusy) yield return null;
            }
            if (g != null) TinyLookAt(null); _tlRun = null; _taNext = Mathf.Max(_taNext, Time.time + Random.Range(2f, 5f));
        }

        /// <summary>A few steps where she likes: near you if she follows you, else about the place where she grew.</summary>
        private bool TaStroll(Giantess g, PlayerDriver pl, float far)
        {
            if (_tmFollow && (far > TaYou || Mathf.Abs(pl.transform.position.y - g.GetPosition().y) > 0.8f || _tmYouV > 1f)) return false;
            Vector3 at = g.GetPosition(), mid = _tmFollow ? pl.transform.position : _taHome; float round = _tmFollow ? TaYou : TaRound;
            for (int i = 0; i < 6; i++)
            {
                float turn = Random.Range(-1f, 1f); turn *= Mathf.Abs(turn) * 180f; Vector3 p = at + Quaternion.Euler(0f, turn, 0f) * g.transform.forward * Random.Range(2.5f, _tmFollow ? 5f : 8f);
                if (Flat(p - mid).magnitude > round && Flat(p - mid).magnitude > Flat(at - mid).magnitude || Flat(p - pl.transform.position).magnitude < 1.6f) continue;
                p.y = TmFloor(p, at.y + 1.5f); if (!TmClear(g, at, p + Flat(p - at).normalized * 0.6f)) continue;
                _taRun = _tlRun = StartCoroutine(TaStrollRun(g, p)); return true;
            }
            return false;
        }
        private IEnumerator TaStrollRun(Giantess g, Vector3 to)
        {
            yield return null; if (g == null) { _tlRun = null; yield break; }
            Vector3 way = Flat(to - g.GetPosition()).normalized; if (_debug.Value) Log.LogInfo($"[Tall] a little walk, {Flat(to - g.GetPosition()).magnitude:0.0} m");
            if (_taEye == null) { _taEye = new GameObject("HWC.TallEye").transform; DontDestroyOnLoad(_taEye.gameObject); }
            float next = 0f;
            bool On()
            {
                var pl = PlayerDriver.LocalPlayer; if (g == null || pl == null || !Tall || !TmFree() || _tmCome || _youSmall || _tinyEnd || _poKind != Potion.None || Time.time < _poLove || _tmFollow && (_hiHidAt >= 0f || pl.transform.position.y - g.GetPosition().y > 0.85f)) return false;
                if (Time.time > next) { next = Time.time + Random.Range(1.2f, 2.6f); _taEye.position = g.GetPosition() + Quaternion.Euler(0f, Random.Range(-45f, 45f), 0f) * way * 6f + Vector3.up * Random.Range(0.5f, 1.1f) * TinyMetres * _szMul; }   // (where she goes, and what there is to see)
                return !_tmFollow || Flat(pl.transform.position - g.GetPosition()).magnitude < TaYou + 2.5f;
            }
            On(); TinyLookAt(_taEye); TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 4f);
            var walk = OwnWalk(g, new List<Vector3> { to }, way, 12f, On); while (walk.MoveNext()) yield return walk.Current;
            if (g != null) TinyLookAt(null); _tlRun = null;
        }
    }
}
