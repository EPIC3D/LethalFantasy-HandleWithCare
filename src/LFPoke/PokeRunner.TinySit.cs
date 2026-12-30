using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo sits down (Mixamo "Sitting") when you stay in one place near her for a while: on the edge of a twin's foot or shoe, or on
    /// anything of the right height with room for her legs before it. Nothing suitable near: she goes on standing. She gets up when you go,
    /// call her, or the foot under her moves.
    /// </summary>
    public partial class PokeRunner
    {
        private const float SitLow = 0.33f, SitHigh = 0.72f, SitThings = 6f, SitAfter = 12f, SitReach = 4f, SitFront = 0.5f, SitHips = 0.11f;   // seat heights (m); seconds you stay; how far she goes for it; she stands this far before it; her hip joints above the seat
        private struct Seat { public Vector3 p, d; public float floor, score; public Transform on, bed; public Giantess who; }

        private bool _siOn, _siAlone; private float _siUp, _siNext = -1f, _siSince; private Vector3 _siYou, _siGoal;
        private readonly List<Seat> _siSeats = new List<Seat>();

        /// <summary>Every frame, whatever she does: how long you have been standing still.</summary>
        private void TinyStill(Camera cam) { Vector3 you = cam.transform.position; if (Flat(you - _siYou).magnitude > 0.6f) { _siYou = you; _siSince = Time.time; } }

        /// <summary>From TinyActs: true = she is off to look for a seat.</summary>
        private bool TinySitWatch(Giantess g, Camera cam, bool talk)
        {
            Vector3 you = cam.transform.position; float now = Time.time;
            _siAlone = !_tmFollow && now - _tqAlone > 40f && Flat(you - g.GetPosition()).magnitude > 6f;   // (left to herself she sits down too)
            if (talk || TmBusy || !_siAlone && (now - _siSince < SitAfter || Flat(you - g.GetPosition()).magnitude > 6f) || now < _siNext || _rpWantAt >= 0f || _tlKissAt >= 0f || TinyClipOf("hwc_sitting") == null) return false;
            _siNext = now + 25f; _tgIdle = false; _tlRun = StartCoroutine(TinySitRun(g));
            return true;
        }

        private IEnumerator TinySitRun(Giantess g, Seat? put = null, bool asleep = false)   // put: you set her down on this one; asleep: she lies there at once and sleeps on
        {
            if (put == null) yield return null; else _siAlone = false;
            // ---- where
            _siSeats.Clear(); Vector3 at = g.GetPosition(); float floor = TmFloor(at, at.y + 0.3f); at.y = floor;
            foreach (var x in put != null ? new Giantess[0] : AllGiantesses().ToArray())
            {
                if (x == null || x == g || !TwinThere(x) || FeetBusy(x)) continue;
                foreach (bool left in new[] { true, false })
                {
                    var f = x.animator.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot); var t = ToesOf(x, left); if (f == null || t == null) continue;
                    if (Flat((f.position + t.position) * 0.5f - at).magnitude > SitReach + 1f) continue;
                    foreach (float k in new[] { 0.45f, 0.65f, 0.85f, 1.05f }) { if (x == null || f == null || t == null) break; SitOnFoot(x, f, t, k, at); yield return null; }
                }
            }
            int feet = _siSeats.Count, beds;
            bool late = TinyLate || _poSleepy; if (put == null) SitOnBeds(at, late); beds = _siSeats.Count - feet;
            for (int i = 0; i < (put != null ? 0 : 24); i++) { SitAround(at, i * 15f); yield return null; }
            if (put == null) foreach (var c in Physics.OverlapSphere(at, SitThings, ~LayerMask.GetMask("Item", "ItemColliders"), QueryTriggerInteraction.Ignore)) if (c != null && SitOnThing(c, at)) yield return null;
            if (_poSleepy) _siSeats.RemoveAll(c => c.bed == null);   // (the potion: a bed or nothing)
            var cam = Camera.main; if (g == null || cam == null) { _tlRun = null; yield break; }
            Vector3 you = cam.transform.position; bool found = false; Seat s = default;
            if (put != null) { s = put.Value; found = true; }
            else foreach (var c in _siSeats.OrderBy(c => c.score + Vector3.Angle(c.d, Flat(you - c.p)) / 45f).Take(24))
            {
                Vector3 to = c.p + c.d * SitFront; to.y = c.floor;
                if (Flat(you - to).magnitude < 0.7f || Vector3.Dot(Flat(at - to), c.d) < -0.2f) continue;   // you are in the way; from behind she would walk through it
                if (!TmClear(g, at, to + c.d * (c.on != null ? 0.6f : 0.15f))) continue;
                s = c; found = true; break;
            }
            if (_debug.Value) Log.LogInfo($"[Tiny] a seat? {feet} on feet, {beds} on beds, {_siSeats.Count - feet - beds} on things; {(found ? $"takes one {s.p.y - s.floor:0.00} m high{(s.who != null ? " on " + s.who.dialogue.character : s.bed != null ? " on a bed" : "")}, {Flat(s.p - at).magnitude:0.0} m away" : "none she can get to")}");
            if (!found) { _siNext = Time.time + 40f; _tlRun = null; yield break; }

            // ---- there, with her back to it
            Vector3 you0 = you, off = s.on != null ? s.p - s.on.position : Vector3.zero, on0 = s.on != null ? s.on.position : Vector3.zero;
            _siGoal = s.p + s.d * SitFront; _siGoal.y = g.GetPosition().y;
            if (put == null)
            {
                _tmGoal = _siGoal; _tmFace = s.d; _tmStop = 0.08f;
                yield return null; yield return null;
                for (float t = 0f; t < 16f && g != null && (_tmGoing || TmBusy); t += Time.deltaTime) yield return null;
                _tmGoal = null; _tmStop = -1f;
                for (float t = 0f; t < 1f && TmBusy; t += Time.deltaTime) yield return null;
            }
            _tmArrived = false;
            if (g == null || TmBusy || _tkGraph.IsValid() || Flat(g.GetPosition() - _siGoal).magnitude > 0.35f || Vector3.Angle(g.transform.forward, s.d) > 25f || s.on != null && (s.on.position - on0).magnitude > 0.15f)
            { Log.LogInfo("[Tiny] didn't get to the seat"); _tlRun = null; yield break; }

            // ---- down
            var clip = TinyClipOf("hwc_sitting"); _siGoal = g.GetPosition();
            bool sleepy = _poDrowsy > Time.time;   // (over only once she lies: got up before that, she is sleepy still)
            _tkClose = _siOn = true; HoldFidgets(g); FoursLimbs(g, true);
            _tkGraph = PlayableGraph.Create("HWC.Sit"); _tkGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var play = AnimationClipPlayable.Create(_tkGraph, clip); play.SetApplyFootIK(false); play.SetApplyPlayableIK(false);
            _tkOut = AnimationPlayableOutput.Create(_tkGraph, "sit", g.animator);
            var all = AnimationMixerPlayable.Create(_tkGraph, 8);   // 0 sits, 1 lies down, 2 sleeps, 3 turns over in her sleep, 4 lies awake, 5-7 a small gesture meanwhile
             _tkGraph.Connect(play, 0, all, 0); all.SetInputWeight(0, 1f); var mix = CupLayers(_tkGraph, all, out var drink);
            var lies = new AnimationClipPlayable[5]; float awakeW = 0f, awakeTill = 0f, gestAt = 0f, gestT = -1f, turnT = SlBack, turnAt = 0f, turnHold = 0f; int gest = 2, turn1 = 0; bool slept = false, mate = false; _bsSleeper = _slAsleep = _bsWake = _bsReady = false; _slTurn = 0f;
            AnimationClip lieClip = TinyClipOf("hwc_lying_down"), sleepClip = TinyClipOf("hwc_sleeping"); bool canLie = s.bed != null && lieClip != null && sleepClip != null; AnimationClipPlayable lie = default;
            if (canLie)
            {
                lie = AnimationClipPlayable.Create(_tkGraph, lieClip); lie.SetApplyFootIK(false); lie.SetApplyPlayableIK(false); lie.SetSpeed(0); _tkGraph.Connect(lie, 0, all, 1);
                var z = AnimationClipPlayable.Create(_tkGraph, sleepClip); z.SetApplyFootIK(false); z.SetApplyPlayableIK(false); z.SetSpeed(0.45); _tkGraph.Connect(z, 0, all, 2);   // (Mixamo breathes much too fast for a sleeper)
                var more = new[] { "hwc_sleeping_idle", "hwc_laying_idle", "hwc_laying_hand_gesture", "hwc_stroke_hand_gesture", "hwc_picking_at_shirt" };
                for (int i = 0; i < more.Length; i++)
                {
                    var c = TinyClipOf(more[i]); if (c == null) continue; var m = AnimationClipPlayable.Create(_tkGraph, c); m.SetApplyFootIK(false); m.SetApplyPlayableIK(false); m.SetSpeed(i == 1 ? 0.6 : 0); _tkGraph.Connect(m, 0, all, 3 + i); lies[i] = m;
                }
            }
            _tkOut.SetSourcePlayable(mix);
            // on a bed: 0 sits, 1 lies down, 2 sleeps, 3 gets up again
            int bed = 0; float lieT = 0f, lieW = 0f, sleepW = 0f, wakeAt = 0f, faceAt = 0f, lieAt = !canLie ? float.MaxValue : sleepy || _poSleepy ? 9f : late ? Random.Range(40f, 55f) : Random.Range(70f, 95f); _slLie = _slDown = 0f; _bjStage = 0; bool drowsy = sleepy || _poSleepy; _beJoin = -1f; _beNext = -1f; _beAsk = _beYes = false;
            if (_mxCud > Time.time && canLie && Mathf.Abs(s.bed.InverseTransformPoint(s.p).x) > 0.55f) { _beJoin = Time.time + 90f; BeSay(new[] { "EVENT_LAP_INTRO_F_1" }, DialogueExpression.Embarrased); }   // Good! Come here then (sleepy and in love: PokeRunner.PotionMix.cs)
            bool bedSaid = false, own = canLie && late;   // (no cup right before she sleeps)
            asleep &= canLie && put != null;
            if (asleep)
            {
                bed = 2; lieT = lieClip.length - 0.02f; lieW = sleepW = _slLie = _slDown = _slW = 1f; _slOn = slept = bedSaid = own = true; lieAt = float.MaxValue; _poDrowsy = 0f;
                wakeAt = Time.time + (TinyLate ? 99999f : Random.Range(100f, 180f)); turnAt = Time.time + Random.Range(20f, 35f); Log.LogInfo("[Tiny] laid down asleep: she sleeps on");
            }
            _tkOut.SetWeight(put != null ? 1f : 0f); _tkGraph.Play();
            if (put == null) TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 5f);
            float hip = _tsHip > 0.5f && _tsHip < 1.3f ? _tsHip : 0.88f, up = s.p.y + SitHips - s.floor - 0.587f * hip, w = put != null ? 1f : 0f, joke = put != null && s.bed != null && !asleep ? 0.9f : -1f; bool bedLine = false; float stay = Random.Range(70f, 120f), logAt = 3f; Vector3 fix = Vector3.zero; string why = null;   // (0.587: the clip's hips over the ground, in standing hip heights)
            var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips);
            for (float t = 0f; g != null && hips != null && _tkGraph.IsValid(); t += Time.deltaTime)
            {
                HoldFidgets(g); cam = Camera.main; float dt = Time.deltaTime; if (s.who != null && t > 3f && why == null) TdTiny(s.who, 5f);   // (a twin asleep: she feels her sit down)
                if (joke >= 0f && t > joke) { joke = -1f; if (why == null) { bedLine = true; BedPutSay(late, sleepy); } }
                if (why == null)
                {
                    float gone = cam != null ? Flat(cam.transform.position - you0).magnitude : 0f;
                    why = _tmCome ? "you call her" : bed != 0 ? _tmFollow && gone > 7f ? "you go" : s.bed == null || !s.bed.gameObject.activeInHierarchy ? "her seat moves" : null : (_siAlone ? _tmFollow : gone > (drowsy && s.bed != null ? 8f : EvLeash)) ? "you go" : t > stay ? "sat long enough" : s.who != null && !TwinThere(s.who) || s.on != null && (s.on.position - on0).magnitude > 0.2f ? "her seat moves" : null;
                    if (why != null) Log.LogInfo("[Tiny] gets up: " + why);
                }
                Vector3 p = s.on != null ? s.on.position + off : s.p;
                if (canLie && s.bed == null && bed != 0) { bed = 0; lieW = sleepW = 0f; _slOn = false; all.SetInputWeight(0, 1f); for (int i = 1; i < 8; i++) all.SetInputWeight(i, 0f); }   // (the bed itself is gone)
                if (canLie && s.bed != null)
                {
                    BedEdge(g, cam, s, bed == 0 && why == null && w >= 1f && joke < 0f, drowsy, late, t, ref lieAt, ref stay, ref bedLine);
                    if (bed == 2) BedJoin();
                    if (bed == 0 && why == null && w >= 1f && t > lieAt && !_tpTouch && _siSipT < SipFrom && (_cuHers == null || _cuHers.thing == null))
                    {
                        bed = 1; lieT = 0f; lieAt = float.MaxValue; _poDrowsy = 0f; CupHersDown(g); Log.LogInfo("[Tiny] lies down");
                        if (TinyLate && !bedLine) SayIdle(CharacterType.Akipo, new[] { ("AKIPO_DIALOGUE_EVENT_NIGHTGOWN_QUICK_1_6", DialogueExpression.Smile), ("AKIPO_DIALOGUE_IDLE_NIGHTTIME_7", DialogueExpression.Smile) }, true);   // It's getting late. Let's get some rest, shall we? … / Such a cozy night
                    }
                    if (bed == 1)
                    {
                        lieW = Mathf.MoveTowards(lieW, 1f, dt / 0.6f); lieT = Mathf.Min(lieT + dt * 0.9f, lieClip.length - 0.02f);
                        if (!bedSaid && lieT > 4.6f && why == null)
                        {   // a bed that fits her: the first time always, then now and then
                            bedSaid = true; if (!_slSaid || Random.value < 0.35f) { _slSaid = true; SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_EVENT_LAP_RAMBLE_19", DialogueExpression.Smile), true); }   // For the first time in what felt like forever, I felt… normal again…
                        }
                        if (why != null) bed = 3; else if (lieT >= lieClip.length - 0.03f)
                        {   // awake for a while first, unless she is tired
                            bed = 2; awakeW = lies[1].IsValid() ? 1f : 0f; awakeTill = Time.time + (late || !lies[1].IsValid() ? 0f : Random.Range(12f, 18f)); gestAt = Time.time + Random.Range(2f, 4f); gestT = -1f;
                            wakeAt = awakeTill + (TinyLate ? 99999f : Random.Range(100f, 180f)); turnAt = awakeTill + Random.Range(20f, 35f); turn1 = 0; Log.LogInfo("[Tiny] lies there" + (awakeTill > Time.time ? ", awake" : " and sleeps"));
                        }
                    }
                    else if (bed == 2)
                    {
                        if (!TinyLate && !_bsOn && wakeAt > Time.time + 1000f) wakeAt = Time.time + Random.Range(20f, 60f);   // (morning)
                        sleepW = Mathf.MoveTowards(sleepW, 1f, dt / 1.5f); if (_bsMorn) awakeTill = Time.time + 1f; else if (_bsOn) awakeTill = Mathf.Min(awakeTill, _bsAt + 4f); bool awake = Time.time < awakeTill;
                        awakeW = Mathf.MoveTowards(awakeW, awake ? 1f : 0f, dt / 1.8f); if (!awake && !slept) { slept = true; Log.LogInfo("[Tiny] sleeps"); }   // (your hand on her head does not wake her)
                        if (awake && gestT < 0f && Time.time > gestAt && Time.time < awakeTill - 3f) { gest = gest == 2 ? Random.Range(3, 5) : Random.value < 0.5f ? 2 : 7 - gest; if (lies[gest].IsValid()) gestT = 0f; gestAt = Time.time + Random.Range(4f, 7f); }
                        // in her sleep, now and then: over onto her side (in a double bed towards the middle) for a while, and back
                        bool still = !_bcOn && (_bsOn || _tpTouch) || why != null;
                        if (_bcOn && turn1 == 0 && !still && lies[0].IsValid()) { turn1 = BedSide(s) > 0f ? 1 : -1; turnT = SlBack; }   // (to you: PokeRunner.BedCaress.cs)
                        if (!awake && !still && turn1 == 0 && lies[0].IsValid() && Time.time > turnAt)
                        { float at0 = s.bed.InverseTransformPoint(s.p).x; turn1 = Mathf.Abs(at0) > 0.55f ? BedSide(s) > 0f ? 1 : -1 : Random.value < 0.5f ? 1 : -1; turnT = SlBack; turnHold = Time.time + Random.Range(22f, 45f); Log.LogInfo("[Tiny] turns over in her sleep"); }
                        if (turn1 != 0)
                        {
                            bool stay1 = !still && (_bcOn || Time.time < turnHold); float side = turn1 > 0 ? SlSideL : SlSideR;
                            _slTurn = Mathf.MoveTowards(_slTurn, stay1 || Mathf.Abs(turnT - SlBack) > 0.15f ? 1f : 0f, dt / 1.3f);
                            if (_slTurn >= 1f || !stay1) turnT = Mathf.MoveTowards(turnT, stay1 ? side : SlBack, dt * (_bsOn ? 1.6f : 0.8f));
                            if (!stay1 && _slTurn <= 0f) { turn1 = 0; turnAt = Time.time + Random.Range(25f, 50f); }
                        }
                        if (!awake && !_bsTalk && Time.time >= faceAt) { faceAt = Time.time + 0.5f; TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 1f); }   // (her eyes are closed in it)
                        if ((_bsOn || _bsMorn) && !_bsWake) wakeAt = Mathf.Max(wakeAt, Time.time + 3f);   // (you sleep beside her)
                        if (_bsSleeper) { _bsSleeper = false; mate = true; wakeAt = Time.time + Random.Range(70f, 120f); }   // (you got up before her)
                        if (why != null || Time.time > wakeAt || _bsWake)
                        {
                            _bsWake = false;
                            bed = 3; Log.LogInfo("[Tiny] wakes up: " + (why ?? "slept enough")); TinySmile(ExpressionEnum.NeutralAlt, ExpressionEnum.MouthSmile, 3f);
                            if (mate) SayIdle(CharacterType.Akipo, GreetLines(), true); mate = false;
                        }
                    }
                    else if (bed == 3)
                    {
                        sleepW = Mathf.MoveTowards(sleepW, 0f, dt / 0.9f); _slTurn = Mathf.MoveTowards(_slTurn, 0f, dt / 0.9f); gestT = -1f; if (sleepW <= 0f) lieT = Mathf.Max(0.3f, lieT - dt * 1.2f);
                        if (lieT <= 0.3f) lieW = Mathf.MoveTowards(lieW, 0f, dt / 0.6f);
                        if (lieW <= 0f) { bed = 0; stay = t + (slept ? 3f : 40f); }   // (slept: she gets up, and yawns)
                    }
                    _slLie = lieW; _slDown = sleepW; _bsReady = bed == 2; _slAsleep = bed == 2 && slept && Time.time >= awakeTill; _bsSeat = s; _slOn = bed == 2 || bed != 0 && lieT > 2.6f;
                    if (bed != 0 || lieW > 0f)
                    {   // first her legs come up, then she turns with them, then she leans back
                        lie.SetTime(lieT); float turn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.55f, 2.8f, lieT));
                        p = Vector3.Lerp(p, s.bed.TransformPoint(SitBedLie(s) - new Vector3(Mathf.Sign(SitBedLie(s).x) * _bcSlide * Mathf.SmoothStep(0f, 1f, _bcW), 0f, 0f)), turn);
                        g.SetRotation(Quaternion.Slerp(Quaternion.LookRotation(s.d), Quaternion.LookRotation(BedAlong(s.bed)), turn));
                    }
                    all.SetInputWeight(0, 1f - lieW); all.SetInputWeight(1, lieW * (1f - Mathf.SmoothStep(0f, 1f, sleepW))); 
                    float down = lieW * Mathf.SmoothStep(0f, 1f, sleepW), over = down * Mathf.SmoothStep(0f, 1f, _slTurn), calm = down - over, up1 = calm * Mathf.SmoothStep(0f, 1f, awakeW), g1 = 0f;
                    if (gestT >= 0f) { float len = (float)lies[gest].GetAnimationClip().length; gestT += dt * 0.8f; if (gestT >= len) gestT = -1f; else { lies[gest].SetTime(gestT); g1 = up1 * Mathf.SmoothStep(0f, 1f, Mathf.Min(gestT, len - gestT) / 0.4f); } }
                    if (lies[0].IsValid()) lies[0].SetTime(turnT + (_slTurn >= 1f ? 0.12f * Mathf.Sin(Time.time * 0.9f) : 0f));
                    all.SetInputWeight(2, calm - up1); all.SetInputWeight(3, over); all.SetInputWeight(4, up1 - g1); for (int i = 2; i < 5; i++) all.SetInputWeight(3 + i, i == gest ? g1 : 0f);
                }
                if ((why == null || bed != 0) && w > 0.8f)
                {   // by her real hips, not by her root
                    float q = 1f - Mathf.Exp((bed != 0 ? -14f : -4f) * dt);
                    fix = Vector3.ClampMagnitude(fix + Flat(p - hips.position) * q, bed != 0 ? 0.9f : 0.3f); up = Mathf.Clamp(up + (p.y + SitHips - BedSink * (1f - _slTurn) * lieW * Mathf.InverseLerp(1.55f, 2.8f, lieT) - hips.position.y) * q, -0.4f, 0.5f);
                }
                w = Mathf.MoveTowards(w, why == null || bed != 0 ? 1f : 0f, dt / 1.2f); if (why != null && bed == 0 && w <= 0f) break;
                float e = Mathf.SmoothStep(0f, 1f, w), back = 1f - Mathf.Pow(1f - e, 1.5f);   // back over the seat a little before down
                if (!own && t > 5f) { own = true; if (Random.value < 0.75f) CupOwn(); }
                CupSit(g, mix, drink, why == null && w >= 1f && bed == 0);
                _tkOut.SetWeight(e); _siUp = up * e;
                Vector3 root = Vector3.Lerp(_siGoal, p + fix, back); root.y = g.GetPosition().y; g.SetPosition(root);
                if (_debug.Value && t > logAt) { logAt = t + 10f; Log.LogInfo($"[Tiny] sits: pose {(play.GetTime() > 0.5 ? "plays" : "DOES NOT PLAY")}, seat {p.y - s.floor:0.00}, hips {hips.position.y - s.floor:0.00}, beside it {Flat(p - hips.position).magnitude:0.00}, raised {_siUp:0.00}"); }
                yield return null;
            }
            bool yawn = slept && g != null && why == "sat long enough";
            _siNext = Time.time + (why == "you go" || why == "you call her" ? 20f : 90f); _tlRun = null; TinyKissStop(); if (yawn && !_tinyEnd) TinyGesture(g, "hwc_yawn", ExpressionEnum.Happy, ExpressionEnum.MouthA);
        }

        // ---- beds (the game's Bed_01 to 04: along z, the pillows at -z, the mattress is the box in the middle)
        private const float SlBack = 8.1f, SlSideL = 10.9f, SlSideR = 6.4f;   // "Sleeping Idle": on her back, on her side facing -x, facing +x (s)
        private float _slTurn, _slLie, _slDown;   // on her side; lying at all; flat (not on the way down or up)
        private const float BedSink = 0.045f;   // lying she sinks into the mattress a little (m)
        private const float BedHips = -0.2f;   // her hips along the bed, so that her head lies on the pillow
        private bool _slOn, _slSaid; private float _slW;
        private bool TinyLate { get { float h = Mathf.Repeat(_tinyClock, TinyDay) / 60f; return h >= 20f || h < 5f; } }
        // Houses called "Flipped" are mirrored (x scale -1), and the beds in them: there Transform.right points the other way than the bed's own x axis.
        private static Vector3 BedRight(Transform b) => Flat(b.TransformVector(Vector3.right)).normalized;
        private static Vector3 BedAlong(Transform b) => Flat(b.TransformVector(Vector3.forward)).normalized;
        /// <summary>Her side of the bed as seen in the world: 1 = to the right of its middle, looking along it (as she lies), -1 = to the left.</summary>
        private static float BedSide(Seat s) => Mathf.Sign(s.bed.InverseTransformPoint(s.p).x) * (Vector3.Dot(Vector3.Cross(Vector3.up, BedAlong(s.bed)), BedRight(s.bed)) < 0f ? -1f : 1f);

        /// <summary>Where her hips lie, in the bed's own space: in the middle, in a double bed on her side of it.</summary>
        private static Vector3 SitBedLie(Seat s)
        {
            Vector3 l = s.bed.InverseTransformPoint(s.p); float side = Mathf.Abs(l.x); return new Vector3(Mathf.Sign(l.x) * (side > 0.55f ? 0.36f : 0.05f), l.y, BedHips);
        }
        private void SitOnBeds(Vector3 at, bool late)
        {
            var seen = new HashSet<Transform>(); _siBeds.Clear();
            foreach (var c in Physics.OverlapSphere(at, SitReach + 1.5f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!(c is BoxCollider) || !c.name.StartsWith("Bed_0", System.StringComparison.Ordinal) || !seen.Add(c.transform)) continue;
                var b = c.transform; BoxCollider m = null; foreach (var x in b.GetComponents<BoxCollider>()) if (m == null || x.size.z > m.size.z) m = x;
                if (m == null || m.size.z < 1.5f || b.TransformVector(Vector3.up).normalized.y < 0.95f) continue;
                _siBeds.Add(m);
                foreach (float side in new[] { 1f, -1f })
                foreach (float along in new[] { BedHips, -0.05f, 0.2f })   // (a bedside table may be in the way)
                {
                    Vector3 p = b.TransformPoint(new Vector3(m.center.x + side * (m.size.x * 0.5f - 0.14f), m.center.y + m.size.y * 0.5f, along)), d = BedRight(b) * side, to = p + d * SitFront;
                    float floor = TmFloor(to, at.y + 0.5f), high = p.y - floor; if (high < 0.3f || high > 0.75f || Mathf.Abs(floor - at.y) > 0.3f) continue;
                    SitAdd(new Seat { p = p, d = d, floor = floor, bed = b }, at, (late ? -5f : -1.5f) + (along - BedHips));
                }
            }
        }

        /// <summary>LateUpdate, on top of the clip: the clip lies on a flat floor; her head comes up onto the pillow, her shoulders stay down on the mattress.</summary>
        private void TinyPillow(Giantess g)
        {
            // lying down, lying and sitting up the game must not turn her head after you: from there it would be a twist
            var am = g.attentionManager; if (_siOn && _slLie > 0f && am != null && am.multiAimConstraint != null) am.multiAimConstraint.weight = Mathf.Min(am.multiAimConstraint.weight, 1f - Mathf.SmoothStep(0f, 1f, _slLie));
            _slW = Mathf.MoveTowards(_slW, _slOn ? 1f : 0f, Time.deltaTime / 1.6f); if (_slW <= 0f) return;
            float w = Mathf.SmoothStep(0f, 1f, _slW);
            float over = Mathf.SmoothStep(0f, 1f, _slTurn);   // (on her side her shoulder and her feet would hang in the air: down with them)
            foreach (var (b, a) in new[] { (HumanBodyBones.Chest, Mathf.Lerp(1f, -5f, over)), (HumanBodyBones.Neck, 9f), (HumanBodyBones.LeftUpperLeg, 5f * over), (HumanBodyBones.RightUpperLeg, 5f * over) }) { var t = g.animator.GetBoneTransform(b); if (t != null) t.rotation = Quaternion.AngleAxis(a * w, g.transform.right) * t.rotation; }
            BedHead(g); BedCaress(g);
        }

        /// <summary>Across a giant foot at k of the way from the ankle to the toes: an edge to sit on, facing out?</summary>
        private void SitOnFoot(Giantess x, Transform foot, Transform toes, float k, Vector3 at)
        {
            const int N = 21; const float Step = 0.1f;
            Vector3 mid = foot.position + (toes.position - foot.position) * k, fwd = Flat(toes.position - foot.position).normalized, side = Vector3.Cross(Vector3.up, fwd); if (side.sqrMagnitude < 0.5f) return;
            float floor = TmFloor(mid, at.y + 0.3f); if (Mathf.Abs(floor - at.y) > 0.3f) return;
            var rays = new Ray[N]; var hits = new MeshPick.Hit[N]; var ok = new bool[N]; var h = new float[N];
            for (int i = 0; i < N; i++) { Vector3 o = mid + side * ((i - N / 2) * Step); o.y = floor + 1.5f; rays[i] = new Ray(o, Vector3.down); }
            MeshPick.PickMany(x, rays, hits, ok);
            for (int i = 0; i < N; i++) h[i] = ok[i] ? hits[i].point.y - floor : 0f;
            foreach (int s in new[] { 1, -1 })
                for (int i = 0; i < N; i++)
                {
                    float H(int j) { int n = i + s * j; return n < 0 || n >= N ? 0f : h[n]; }
                    if (h[i] < SitLow || h[i] > SitHigh || H(-1) < h[i] - 0.12f || H(-1) > h[i] + 0.2f || H(1) < h[i] - 0.15f) continue;
                    if (H(1) > h[i] + 0.04f || H(2) > h[i] + 0.04f || H(3) > h[i] + 0.04f || H(4) > 0.12f || H(5) > 0.12f) continue;
                    SitAdd(new Seat { p = hits[i].point, d = side * s, floor = floor, on = foot, who = x }, at, -2f);
                }
        }

        /// <summary>Things in this direction from her: a top of the right height, solid behind, free before it.</summary>
        private void SitAround(Vector3 at, float angle)
        {
            Vector3 way = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            for (float r = 0.6f; r <= SitReach; r += 0.3f)
            {
                Vector3 p = at + way * r; p.y = TmFloor(p, at.y + 1.2f); float up = p.y - at.y; if (up < SitLow - 0.1f || up > SitHigh + 0.1f) continue;
                for (int i = 0; i < 12; i++) SitEdge(p, Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward, at, 0.5f);
            }
        }

        /// <summary>One thing by itself (a crate, a barrel, a bench, a chair): from its middle out to its own sides. True: it was worth a look.</summary>
        private bool SitOnThing(Collider c, Vector3 at)
        {
            if (c.gameObject.layer == AttachToGroundBase.groundLayer || c.name.StartsWith("HWC.", System.StringComparison.Ordinal) || c.name.StartsWith("Bed_0", System.StringComparison.Ordinal)) return false;
            var b = c.bounds; float top = b.max.y - at.y; if (top < SitLow || top > SitHigh + 0.7f || b.min.y - at.y > SitHigh || Mathf.Max(b.size.x, b.size.z) > 8f || Mathf.Min(b.size.x, b.size.z) < 0.22f) return false;   // (a chair has a back)
            if (c.GetComponentInParent<Giantess>() != null || c.GetComponentInParent<PlayerDriver>() != null) return false;
            Vector3 x = Flat(c.transform.right); if (x.magnitude < 0.5f) x = Flat(c.transform.forward); x = x.normalized; Vector3 z = Vector3.Cross(x, Vector3.up); float most = b.extents.magnitude + 0.1f; int had = _siSeats.Count;
            foreach (var (d, side) in new[] { (x, z), (-x, z), (z, x), (-z, x) })
                foreach (float off in new[] { 0f, 0.45f, -0.45f, 0.9f, -0.9f })
                {
                    Vector3 p = b.center + side * off; p.y = TmFloor(p, at.y + 1.2f); float up = p.y - at.y; if (up < SitLow || up > SitHigh) continue;
                    SitEdge(p, d, at, most);
                }
            if (_debug.Value && _siSeats.Count > had) Log.LogInfo($"[Tiny] could sit on {c.name}, {top:0.00} m high");
            return true;
        }

        /// <summary>From p on top of something towards d until it ends: a seat there, if the edge is square to d, wide enough, and her legs have room before it.</summary>
        private void SitEdge(Vector3 p, Vector3 d, Vector3 at, float most)
        {
            float top = p.y, edge = -1f; Vector3 side = Vector3.Cross(Vector3.up, d); float T(Vector3 q) => TmFloor(q, at.y + 1.2f);
            for (float e = 0.05f; e <= most; e += 0.05f) { float h = T(p + d * e); if (h > top + 0.06f) return; if (h < top - 0.25f) { edge = e - 0.025f; break; } if (h < top - 0.06f) return; }
            if (edge < 0f) return;
            Vector3 s = p + d * (edge - 0.14f); s.y = top;
            if (Mathf.Abs(T(s - d * 0.1f) - top) > 0.06f || Mathf.Abs(T(s) - top) > 0.06f) return;
            foreach (float k in new[] { 0.15f, -0.15f }) if (Mathf.Abs(T(s + side * k) - top) > 0.06f || T(s + side * k + d * 0.26f) > top - 0.2f) return;
            float floor = T(s + d * 0.45f), high = top - floor; if (high < SitLow || high > SitHigh || Mathf.Abs(floor - at.y) > 0.3f || Mathf.Abs(T(s + d * 0.6f) - floor) > 0.12f) return;
            if (Physics.CheckCapsule(s + Vector3.up * 0.4f, s + Vector3.up, 0.15f, ~LayerMask.GetMask("Item", "ItemColliders"), QueryTriggerInteraction.Ignore)) return;   // no room for her there
            foreach (var o in _siSeats) if (o.who == null && (o.p - s).sqrMagnitude < 0.04f && Vector3.Dot(o.d, d) > 0.9f) return;
            SitAdd(new Seat { p = s, d = d, floor = floor }, at, 0f);
        }

        // ---- you put her down on a bed yourself
        /// <summary>The bed you look at, near enough.</summary>
        private Transform BedAimed()
        {
            var cam = Camera.main; if (cam == null || !TinyInArms || _szMul != 1f) return null; Transform b = null; float best = float.MaxValue;
            foreach (var h in Physics.RaycastAll(cam.transform.position, cam.transform.forward, 3f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.distance >= best || h.collider.name.StartsWith("HWC.", System.StringComparison.Ordinal) || h.collider.GetComponentInParent<Giantess>() != null || h.collider.GetComponentInParent<PlayerDriver>() != null) continue;
                best = h.distance; b = h.collider.name.StartsWith("Bed_0", System.StringComparison.Ordinal) ? h.collider.transform : null;
            }
            return b;
        }

        private bool BedSeat(Transform bed, Vector3 me, out Seat s)
        {
            s = default; _siSeats.Clear(); SitOnBeds(me, false); bool any = false; float best = float.MaxValue;
            foreach (var c in _siSeats) { if (c.bed != bed) continue; float d = Flat(c.p + c.d * SitFront - me).magnitude; if (d < best) { best = d; s = c; any = true; } }
            return any && TinyClipOf("hwc_sitting") != null;
        }

        /// <summary>Right after she left your arms: she sits on the edge of it. You are moved a step back if you stand where her legs go.</summary>
        private void BedPut(Giantess g, Seat s, bool asleep = false)
        {
            Vector3 to = s.p + s.d * SitFront; to.y = s.floor; g.SetPosition(to); g.SetRotation(Quaternion.LookRotation(s.d)); _tnFloor = s.floor; TinyStance(g);
            StepAside(s);
            TmHalt(); _tmFollow = false; _rpWantAt = -1f; Found("bed"); Log.LogInfo("[Tiny] you put her on a bed"); _tlRun = StartCoroutine(TinySitRun(g, s, asleep));
        }

        private static void StepAside(Seat s)
        {
            var pl = PlayerDriver.LocalPlayer; if (pl == null) return;
            float near = Vector3.Dot(Flat(pl.transform.position - s.p), s.d), side = Flat(pl.transform.position - s.p - s.d * near).magnitude; if (near > -0.2f && near < 1.05f && side < 0.7f) try { pl.controller.m_CharacterController.Move(s.d * (1.05f - near)); } catch { }
        }

        private float _bpLast = -999f; private int _bpRound;
        /// <summary>You have just put her on a bed: she always has something to say to that.</summary>
        private void BedPutSay(bool late, bool sleepy)
        {
            bool again = Time.time - _bpLast < 40f && Random.value < 0.5f; _bpLast = Time.time; CharacterType A = CharacterType.Akipo; Log.LogInfo($"[Bed] put on a bed: {(again ? "again" : sleepy ? "sleepy" : late ? "late" : "by day")}"); AskHush();
            if (again) { TinySmile(ExpressionEnum.Smug, ExpressionEnum.MouthSmile, 4f); SayIdle(A, One(_bpRound++ % 2 == 0 ? "AKIPO_DIALOGUE_EVENT_FMASSAGE_MINIGAME_STEP_MORE_MORE" : "AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_HIGHTENSION_4", DialogueExpression.Smug), true); return; }   // Again? / I'm starting to think you really like teasing me…
            if (!sleepy && (!late || _bpRound++ % 3 != 2)) { BedJoke(); return; }   // (in the evening too, only now and then a plain good night)
            TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 4f);
            SayIdle(A, sleepy ? One("AKIPO_DIALOGUE_CRUCIBLE_EAT_15", DialogueExpression.Smile) : One(Random.value < 0.5f ? "AKIPO_DIALOGUE_EVENT_NIGHTGOWN_QUICK_1_6" : "AKIPO_DIALOGUE_IDLE_NIGHTTIME_7", DialogueExpression.Smile), true);   // Ahh… my body feels much more at ease now / It's getting late. Let's get some rest, shall we? … / Such a cozy night
        }

        private int _bjRound;
        /// <summary>She gets the wrong idea.</summary>
        private void BedJoke()
        {
            if (_askOn.Value && _talk.Value) { BedJokeAsk(); return; }
            int n = _bjRound++ % 3; CharacterType A = CharacterType.Akipo; TinySmile(ExpressionEnum.EmbarrasedMax, ExpressionEnum.MouthO, 7f); TinyShake(1.6f, 2f);
            if (n != 2) SayIdle(A, One(n == 0 ? "AKIPO_DIALOGUE_EVENT_LAP_CUTE_1" : "AKIPO_DIALOGUE_EVENT_LAP_CUTE_2", DialogueExpression.Embarrased), true);   // You're… you're serious? / My goodness… you're braver than I thought
            SayIdle(A, One("AKIPO_DIALOGUE_EVENT_LAP_CUTE_6", DialogueExpression.Embarrased), true);                                                         // But… I don't think I'm ready for a relationship yet
            if (n == 2) SayIdle(A, One("AKIPO_DIALOGUE_EVENT_LAP_CUTE_7", DialogueExpression.Embarrased), true);                                             // Besides, I'm a bit of a challenge compared to other girls…
        }

        private readonly List<BoxCollider> _siBeds = new List<BoxCollider>();
        /// <summary>This "thing" is the top of a bed: its long side is a seat on the bed (she can lie down from there), its ends are none.</summary>
        private bool SitIsBed(ref Seat s)
        {
            foreach (var m in _siBeds)
            {
                if (m == null) continue; var b = m.transform; Vector3 l = b.InverseTransformPoint(s.p) - m.center; if (Mathf.Abs(l.x) > m.size.x * 0.5f + 0.1f || Mathf.Abs(l.z) > m.size.z * 0.5f + 0.1f) continue;
                if (Vector3.Dot(s.d, BedRight(b) * Mathf.Sign(l.x)) < 0.95f) return false;
                s.bed = b; return true;
            }
            return true;
        }
        private void SitAdd(Seat s, Vector3 at, float bonus) { if (s.bed == null && s.who == null && !SitIsBed(ref s)) return; s.score = Flat(s.p + s.d * SitFront - at).magnitude + bonus; _siSeats.Add(s); }
    }
}
