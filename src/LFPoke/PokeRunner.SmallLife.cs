using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo at her usual small size, with you or put down somewhere: she doesn't just stand there and look at you. A face that changes, eyes that wander (to what you look at, the twins, the way before her, and to you
    /// when you look at her), a few steps this way and that while you stay, a word about the day; and if you haven't looked at her for a while she comes round into your view and waves. Prefix `_ev`.
    /// (The big things, bottles, water, seats, houses, twins, have files of their own; she looks for those first.)
    /// </summary>
    public partial class PokeRunner
    {
        private const float EvStay = 3f, EvFar = 5.5f, EvYou = 4.2f, EvRound = 5f;   // s you stay before she strolls about; m: then she only comes after you from this far / strolls this far from you / from where you put her down
        private Transform _evEye; private float _evFace, _evLook, _evTurn, _evSay = -1f, _evSeen, _evShow; private bool _evAtYou, _evNoticed; private Vector3 _evHome; private int _evSaid = -1;

        /// <summary>She follows you, but you stay where you are: some room for her.</summary>
        private bool EvRoams => _tmFollow && !_loOn && _szMul == 1f && (!_tmGoing || _tlRun != null) && !_tmCome && Time.time - _siSince > EvStay;

        private bool _evIn; private float _evInAt;
        /// <summary>How far you may go before she leaves what she is at (a seat, a stroll) and comes after you: in a house all through the room.</summary>
        private float EvLeash
        {
            get
            {
                if (Time.time >= _evInAt) { _evInAt = Time.time + 1f; _evIn = TinyG != null && Indoors(TinyG.GetPosition()); }
                return _evIn ? 8f : EvFar;
            }
        }

        /// <summary>You have just put her down: at once awake to where she is, and before long about her own things.</summary>
        private void EvPutDown(Vector3 at)
        {
            float now = Time.time; _evHome = at; _tgNext = now + 1.5f; _evFace = 0f; _evLook = now + 0.8f; _evTurn = now + 20f; _evSeen = now;
            _tqAlone = now - TqAlone + 25f; _tqNext = Mathf.Min(_tqNext, now + 25f); _siNext = Mathf.Max(_siNext, now + 14f);
            if (_tcNext > 0f) _tcNext = Mathf.Min(_tcNext, now + 35f); if (_viNext > 0f) _viNext = Mathf.Min(_viNext, now + 45f); if (_wdNext > 0f) _wdNext = Mathf.Min(_wdNext, now + 60f);
        }

        /// <summary>From TinyLife, every frame at this size: her face and her eyes.</summary>
        private void EvTick(Giantess g, Camera cam)
        {
            IgTick(g, cam);
            float now = Time.time; bool ours = _tlLook != null && _tlLook == _evEye;
            _evHeadOn = !(TinyInArms || _lpOn || _slOn || _tpTouch || _cuHers != null || _tlKissAt >= 0f || _tlRun != null && !_tgIdle && !_siOn); if (!_evHeadOn || _loOn) { _evQuick = 0.9f; if (ours) TinyLookAt(null); return; }
            bool talk = DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress; Vector3 me = YouEye(cam), to = me - g.GetPosition(); float far = Flat(to).magnitude; bool beside = _bseW > 0f;   // (your place beside her on the bed, not where you stood)
            bool seen = far < 8f && Vector3.Angle(cam.transform.forward, g.GetPosition() + Vector3.up * 1.3f - me) < 16f; if (seen || far > 8f) _evSeen = now;
            // ---- her face
            if (!talk && _tnFace <= 0f && now > _evFace)
            {
                float r = Random.value, len = Random.Range(2.5f, 6f); _evFace = now + len + Random.Range(0.3f, 2f);
                TinySmile(r < 0.45f ? ExpressionEnum.Happy : r < 0.75f ? ExpressionEnum.NeutralAlt : r < 0.9f ? ExpressionEnum.Smug : ExpressionEnum.EmbarrasedMin, r > 0.65f && r < 0.75f ? ExpressionEnum.MouthO : ExpressionEnum.MouthSmile, len);
            }
            // ---- her eyes
            if (_tlLook != null && !ours) return;   // (something has caught them already)
            if (seen && !_evNoticed && far < 5f) { _evNoticed = true; _evLook = Mathf.Min(_evLook, now + 0.6f); } else if (!seen) _evNoticed = false;
            if (now < _evLook) return;
            _evLook = now + Random.Range(2.2f, 5f); _evQuick = Random.Range(0.45f, 0.9f); if (Random.value < 0.35f) { _evTiltTo = Random.Range(6f, 12f) * (Random.value < 0.5f ? 1f : -1f); _evTiltTill = now + Random.Range(1.5f, 3.5f); } bool you = talk || (beside ? Random.value < 0.85f || !_evAtYou : _evAtYou ? Random.value < 0.2f : Random.value < (seen ? 0.75f : 0.35f)) || far < 0.9f && !beside; if (_tgLooks && !talk) you = false; _evAtYou = you;   // (looking about: not at you)
            if (you) { if (ours) TinyLookAt(null); if (seen && !talk && _tnFace < now + 1f) { TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 3f); _evFace = now + 4f; } return; }
            if (_evEye == null) { _evEye = new GameObject("HWC.SmallEye").transform; DontDestroyOnLoad(_evEye.gameObject); }
            Vector3 eye = g.GetPosition() + Vector3.up * 1.45f, ahead = Flat(g.transform.forward).normalized, at = eye; bool found = false; float pick = Random.value;
            if (pick < 0.3f && far < 6f && !seen)
            {   // what is it you are looking at?
                at = Physics.Raycast(me + cam.transform.forward * 0.6f, cam.transform.forward, out var hit, 30f, ~0, QueryTriggerInteraction.Ignore) ? hit.point : me + cam.transform.forward * 20f; found = Vector3.Angle(ahead, Flat(at - eye)) < 85f && Flat(at - eye).magnitude > 0.7f;
            }
            else if (pick < 0.5f)
                foreach (var x in AllGiantesses()) if (x != null && x != g && x.animator != null && Random.value < 0.6f) { var h = x.animator.GetBoneTransform(HumanBodyBones.Head); if (h != null && Flat(h.position - eye).magnitude < 60f && Vector3.Angle(ahead, Flat(h.position - eye)) < 80f) { at = h.position; found = true; break; } }
            if (!found) at = eye + Quaternion.Euler(0f, Random.Range(20f, 62f) * (Random.value < 0.5f ? 1f : -1f), 0f) * ahead * 6f + Vector3.up * Random.Range(-1.4f, 1.6f);
            _evEye.position = at; TinyLookAt(_evEye);
        }

        private float _evQuick = 0.9f, _evHeadW, _evTilt, _evTiltTo, _evTiltTill; private bool _evHeadOn;
        /// <summary>LateUpdate: her head has a little life of its own on top of whatever clip plays: it sways, nods and tilts, never quite in time with her body.</summary>
        private void EvPose(Giantess g)
        {
            bool on = _evHeadOn && _szMul == 1f && !TinyInArms && !_tinyBusy && !_rpOn && !GpMini && _twAt < 0f; float dt = Time.deltaTime, t = Time.time; _evHeadW = Mathf.MoveTowards(_evHeadW, on ? 1f : 0f, dt / (on ? 1.2f : 0.4f)); if (_evHeadW <= 0f) { _evTilt = 0f; return; }
            _evTilt = Mathf.Lerp(_evTilt, t < _evTiltTill ? _evTiltTo : 0f, 1f - Mathf.Exp(-3.5f * dt)); float w = Mathf.SmoothStep(0f, 1f, _evHeadW); float N(float speed, float seed) => (Mathf.PerlinNoise(t * speed, seed) - 0.5f) * 2f;
            float yaw = 8f * N(0.33f, 11f) * w, pitch = 5f * N(0.41f, 23f) * w, roll = (5f * N(0.27f, 37f) + _evTilt) * w; Vector3 up = Vector3.up, right = g.transform.right, fwd = g.transform.forward;
            foreach (var (b, k) in new[] { (HumanBodyBones.Neck, 0.4f), (HumanBodyBones.Head, 0.6f) }) { var x = g.animator.GetBoneTransform(b); if (x != null) x.rotation = Quaternion.AngleAxis(yaw * k, up) * Quaternion.AngleAxis(pitch * k, right) * Quaternion.AngleAxis(roll * k, fwd) * x.rotation; }
        }

        /// <summary>From TinyActs, before her little gestures: true = she does something.</summary>
        private bool EvAct(Giantess g, Camera cam, float far)
        {
            float now = Time.time; if (_evSay < 0f) _evSay = now + Random.Range(20f, 40f); if (_loOn || _poSleepy || _poDrowsy > now || _cuHers != null || InputTaken || _tmCome) return false;
            if (AqAsk(g, far)) { _evSay = Mathf.Max(_evSay, now + 25f); return true; }
            if (now > _evSay && far < 8f) { _evSay = now + Random.Range(55f, 95f); if (EvWord(g, far)) { TinyGesture(g, MoTalk(), ExpressionEnum.Happy, ExpressionEnum.MouthSmile, idle: true, faceYou: far < 5f); return _tlRun != null; } }
            if (_rpWantAt >= 0f) return false;   // (a twin is about to pick her up: she stays there)
            var pl = PlayerDriver.LocalPlayer; if (pl == null || _tmFollow && !EvRoams) return false; Vector3 at = g.GetPosition(), you = pl.transform.position;
            if ((EvRoams || !_tmFollow && now - _evSeen > 45f) && now - _evSeen > 28f && now > _evShow && now - _siSince > 7f && far < 6f)
            {   // look at me
                _evShow = now + 20f; var show = EvFront(g, cam); if (show != null) { _evShow = now + Random.Range(80f, 140f); Log.LogInfo("[Small] you don't look at her: she comes round and waves"); _tgIdle = true; _tgStop = false; _tlRun = StartCoroutine(EvShowRun(g, show, you)); return true; }
            }
            if (now < _tgNext) return false; if (MoPoint(g, far)) { _tgNext = now + Random.Range(6f, 11f); return true; } if (Random.value > 0.55f) return false;
            Vector3 mid = _tmFollow ? you : _evHome; float round = _tmFollow ? EvYou : EvRound; if (!_tmFollow && Flat(at - mid).magnitude > round + 3f) mid = _evHome = at;
            for (int i = 0; i < 6; i++)
            {
                float turn = Random.Range(-1f, 1f); turn *= Mathf.Abs(turn) * 180f; Vector3 p = at + Quaternion.Euler(0f, turn, 0f) * g.transform.forward * Random.Range(1.3f, 3.2f); if (Flat(p - mid).magnitude > round || Flat(p - you).magnitude < 1f || Through(at, p, you)) continue;
                p.y = TmFloor(p, at.y + 0.4f); if (!TmClear(g, at, p + Flat(p - at).normalized * 0.5f)) continue;
                _tgNext = now + Random.Range(5f, 10f); _tgIdle = true; _tgStop = false; if (_debug.Value) Log.LogInfo($"[Small] a few steps, {Flat(p - at).magnitude:0.0} m"); _tlRun = StartCoroutine(EvStrollRun(g, p)); return true;
            }
            return false;
        }
        /// <summary>The way to a place before your eyes. Null: none.</summary>
        private static List<Vector3> EvFront(Giantess g, Camera cam)
        {
            var pl = PlayerDriver.LocalPlayer; if (pl == null) return null; Vector3 at = g.GetPosition(), you = pl.transform.position, f = Flat(cam.transform.forward).normalized;
            foreach (float a in new[] { 0f, 18f, -18f })
            {
                Vector3 p = you + Quaternion.Euler(0f, a, 0f) * f * 1.7f; p.y = TmFloor(p, you.y + 0.4f); if (Mathf.Abs(p.y - you.y) > 0.5f || !TmClear(g, p, p + f * 0.4f)) continue;
                var way = new List<Vector3>(); if (!TmClear(g, at, p) || Through(at, p, you)) { Vector3 side = Vector3.Cross(Vector3.up, f) * (Vector3.Dot(at - you, Vector3.Cross(Vector3.up, f)) < 0f ? -1.5f : 1.5f), q = you + side; q.y = TmFloor(q, you.y + 0.4f); if (!TmClear(g, at, q) || !TmClear(g, q, p)) continue; way.Add(q); }
                way.Add(p); return way;
            }
            return null;
        }
        /// <summary>Her way would lead through you.</summary>
        private static bool Through(Vector3 a, Vector3 b, Vector3 you) { Vector3 d = Flat(b - a), y = Flat(you - a); float k = Mathf.Clamp01(Vector3.Dot(y, d) / Mathf.Max(0.01f, d.sqrMagnitude)); return (y - d * k).magnitude < 0.6f; }

        private bool EvOn(Giantess g) => g != null && !_tgStop && !_tmCome && TmFree() && _szMul == 1f && !_loOn && !_tpTouch && _poKind == Potion.None && !_tinyEnd;

        private IEnumerator EvStrollRun(Giantess g, Vector3 to)
        {
            yield return null; if (g == null) { _tlRun = null; yield break; }
            var walk = OwnWalk(g, new List<Vector3> { to }, Flat(to - g.GetPosition()).normalized, 8f, () => EvOn(g)); while (walk.MoveNext()) yield return walk.Current;
            _evTurn = Time.time + Random.Range(5f, 11f); _tgIdle = _tgStop = false; _tlRun = null;
        }

        private IEnumerator EvShowRun(Giantess g, List<Vector3> way, Vector3 you)
        {
            yield return null; if (g == null) { _tlRun = null; yield break; } bool Stays() => PlayerDriver.LocalPlayer != null && Flat(PlayerDriver.LocalPlayer.transform.position - you).magnitude < 1f;
            TinySmile(ExpressionEnum.Smug, ExpressionEnum.MouthSmile, 5f); var walk = OwnWalk(g, way, Flat(you - way[way.Count - 1]).normalized, 10f, () => EvOn(g) && Stays()); while (walk.MoveNext()) yield return walk.Current;
            _evTurn = 0f; if (!EvOn(g) || !Stays() || TmBusy) { _tgIdle = _tgStop = false; _tlRun = null; yield break; }
            _evSeen = Time.time; bool talk = DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress;
            var line = talk || Random.value < 0.4f ? null : Random.value < 0.5f ? One("AKIPO_DIALOGUE_HOUSE_IDLE_14", DialogueExpression.Smug) : One("AKIPO_DIALOGUE_IDLE_SHIELD_LOW_2", DialogueExpression.Smile);   // If you don't start moving, I might have to encourage you / Are you doing okay?
            IgStart(); var wave = TinyGestureRun(g, "hwc_waving", ExpressionEnum.Happy, ExpressionEnum.MouthA, true, line); while (wave.MoveNext()) yield return wave.Current;   // (it frees _tlRun itself)
        }

        private static readonly string[] EvDay = { "IDLE_DAYTIME_1", "IDLE_DAYTIME_2", "IDLE_DAYTIME_3", "IDLE_DAYTIME_6" },   // The sunshine feels nice / This weather is gorgeous / My goodness the sun is beautiful / Picture perfect day today
            EvNight = { "IDLE_NIGHTTIME_1", "IDLE_NIGHTTIME_2", "IDLE_NIGHTTIME_3", "IDLE_NIGHTTIME_6" },   // The stars are so beautiful / It's so peaceful this evening / The night sky is beautiful / The night air is so soothing
            EvAny = { "LEVELSTART_GENERIC_22", "LEVELSTART_GENERIC_16_1", "LEVELSTART_GENERIC_20", "LEVELSTART_GENERIC_14_1", "LEVELSTART_GENERIC_11_1", "LEVELSTART_GENERIC_9_2" };   // Such a nice place for a little walk / Such a lovely little town! / There are all sorts of good stuff to be found here. I can feel it / Can you feel all that magic in the air? / What a nice village / Getting to see the world, exploring, finding all sorts of fun things…
        private bool EvWord(Giantess g, float far)
        {
            Vector3 at = g.GetPosition(); if (Indoors(at)) return false; float hour = Mathf.Repeat(_tinyClock, TinyDay) / 60f; var sky = hour >= 7f && hour < 17f ? EvDay : TinyLate ? EvNight : null; bool any = sky == null || Random.value < 0.5f; var from = any ? EvAny : sky;
            int i = Random.Range(0, from.Length), id = (any ? 0 : sky == EvDay ? 10 : 20) + i; if (id == _evSaid) { i = (i + 1) % from.Length; id = id - id % 10 + i; } _evSaid = id;
            SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_" + from[i], DialogueExpression.Smile), true); return true;
        }
    }
}
