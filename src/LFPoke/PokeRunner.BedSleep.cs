using System.Collections;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo sleeps in a double bed: you can lie down on the other half and sleep too (E). Your eyes grow heavy as in her lap, it goes dark, and time passes: a nap
    /// of three hours, or in the evening till midnight, when her magic ends:
    /// she grows right through the house, and you wake up in her lap (if she can't sit down there: on the ground before her). (Houses can't break: then you sleep till morning, and she is back at her own place.)
    /// Only your view lies down; you yourself stay where you stood (the house has to know that you are in). Moving gets you up again until you are asleep. Lobby only.
    /// </summary>
    public partial class PokeRunner
    {
        private const float BsDrowsy = 10f, BsDark = 3.5f;
        private bool _bsOn, _bsReady, _bsWake, _bsTalk, _bsShut, _bsEyes, _bsUp; private bool _bsWild, _bsLap, _bsMorn, _bsSleeper, _slAsleep; private float _bsW, _bsK, _bsKV, _bsAt; private Seat _bsSeat; private Vector3 _bsStood, _bsEye, _bsFace; private Quaternion _bsRot = Quaternion.identity; private bool _bsMoved; private Vector3 _bsSavedPos;

        /// <summary>She is asleep, there is room beside her, and you look at the bed.</summary>
        private bool BedSleepCan(bool asked = false)   // asked: you nodded, no need to look at the bed
        {
            if (!_bsReady || !_slOn || _bsMorn || _bsOn || _bsW > 0f || _tinyBusy || _tinyEnd || _twAt > 0f || _szMul != 1f || _cuMine != null || TinyG is null || TinyG == null || _bsSeat.bed == null || !InLobbyNow || InputTaken) return false;
            var pl = PlayerDriver.LocalPlayer; var cam = Camera.main; if (cam == null || !PetYouFree(pl) || pl.stunned || pl.killed || pl.playerScale.GetModifiedValue < 0.7f) return false;
            Vector3 l = _bsSeat.bed.InverseTransformPoint(_bsSeat.p); if (Mathf.Abs(l.x) <= 0.55f) return false;   // (a single bed: no room)
            Vector3 d = _bsSeat.bed.TransformPoint(new Vector3(0f, l.y, -0.3f)) - cam.transform.position;
            return asked ? d.magnitude < 4.5f : d.magnitude < 2.8f && Vector3.Angle(cam.transform.forward, d) < 40f && !CupGameItem(cam, 2.4f);
        }

        private void BedSleepStart()
        {
            _bcOn = _bcHand = _bcAsk = _bcNear = false; _bcW = _bcArm = _bcT = 0f; _bcSlide = BcCloser; _bcView = Vector2.zero; _mxNear = _mxNearTo = _mxNearV = 0f;
            _bsOn = true; _bsWake = _bsShut = _bsUp = _bsWild = _bsLap = _bsMorn = _bsSleeper = _bsGame = false; _bsTalk = true; _bsAt = Time.time; _bsStood = PlayerDriver.LocalPlayer.transform.position; BedEye(); StartCoroutine(BedSleepRun(TinyG));
        }

        /// <summary>Where your head lies: on the other pillow, level with hers.</summary>
        private void BedEye()
        {
            var g = TinyG; var b = _bsSeat.bed; if (b == null || g is null || g == null || g.animator == null) return; var head = g.animator.GetBoneTransform(HumanBodyBones.Head); if (head == null) return;
            Vector3 l = b.InverseTransformPoint(_bsSeat.p), h = b.InverseTransformPoint(head.position);
            if (!_slOn) h = new Vector3(Mathf.Sign(l.x) * 0.36f, l.y + 0.2f, -0.95f);   // (she sits up: still to where she lay)
            _bsEye = b.TransformPoint(new Vector3(-Mathf.Sign(l.x) * (0.36f - BcYou * Mathf.SmoothStep(0f, 1f, _bcW) - _mxNear), l.y, Mathf.Clamp(h.z, -1.05f, -0.7f))) + Vector3.up * 0.2f; _bsFace = b.TransformPoint(h) + Vector3.up * 0.04f;
            Vector3 to = _bsFace - _bsEye; if (to.sqrMagnitude > 1e-4f) _bsRot = Quaternion.LookRotation(to.normalized, (Vector3.up * 0.8f - Flat(b.forward).normalized * 0.6f).normalized);   // on your side, not quite
        }

        private IEnumerator BedSleepRun(Giantess g)
        {
            bool cuddle = _mxCud > Time.time, quiet = _slAsleep && !_beJoined && !cuddle; _mxCud = 0f;   // (she is asleep already: you don't wake her, not a word)
            Log.LogInfo("[Bed] you lie down beside her" + (quiet ? ", she sleeps on" : "")); if (quiet) _bsTalk = false; else TinySmile(ExpressionEnum.NeutralAlt, ExpressionEnum.MouthSmile, 5f);
            _bsDrowse = quiet ? 4f : BsDrowsy; float late = 0f;   // late: seconds before you grow sleepy at all
            if (quiet) { }
            else if (cuddle)
            {   // she doesn't ask: close to you, her hand in your hair, and a kiss
                _bcOn = _bcHand = true; _bcT = 0f; _bcSlide = 0.17f; _bsDrowse = 16f; _poLove = Mathf.Max(_poLove, Time.time + 25f); late = 12f; _bsAt = Time.time + late; Log.LogInfo("[Mix] she cuddles up to you"); StartCoroutine(MixNightKiss(g));
                AskHush(); SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_EVENT_LAP_RESTART_MAIDEN", DialogueExpression.Embarrased), true);   // Come closer, I want you near me
            }
            else if (_askOn.Value && _talk.Value && (_bcRound++ == 0 || Random.value < 0.65f))
            {
                var ask = BedCaressAsk(g); while (ask.MoveNext()) yield return ask.Current; if (!_bsOn) yield break; _bsAt = Time.time - 2.5f;
                if (_bcOn)
                {   // she caresses you, and may tell you something meanwhile: you fall asleep over it
                    bool tale = Personality.Affection(CharacterType.Akipo) >= BeStoryFrom && Random.value < 0.65f; _bsDrowse = tale ? 24f : 14f;
                    if (tale) { BeSay(BeStories[_beStory++ % BeStories.Length], DialogueExpression.Smile); Log.LogInfo("[Bed] she tells you a story"); }
                }
            }
            else if (_askOn.Value && _talk.Value) { _bcOn = Random.value < 0.6f; Log.LogInfo("[Bed] she just sleeps beside you" + (_bcOn ? ", turned to you" : "")); }
            else if (!_beJoined) SayIdle(CharacterType.Akipo, SleepyLines, true);
            _beJoined = false; bool night = !quiet; if (night && late <= 0f) { night = false; SayIdle(CharacterType.Akipo, SleepLines, true); }   // Oh?! You're already falling asleep? / Sweet dreams
            for (float t = 0f; t < late + 2.5f + _bsDrowse || _bcHand && t < late + 2.5f + _bsDrowse + 10f && DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress; t += Time.deltaTime)
            {
                if (night && t > late) { night = false; SayIdle(CharacterType.Akipo, SleepLines, true); }
                if (t > 5f && !_bcHand) _bsTalk = false;   // (she closes her eyes; caressing you she stays awake)
                if (!BedStill(g) || t > 1.5f && BedStir()) { Log.LogInfo("[Bed] you get up again"); BedUp(); yield break; }
                yield return null;
            }
            _bsShut = true; Found("sleep"); Log.LogInfo("[Bed] asleep");
            for (float t = 0f; t < 4f && _bsK < 0.985f; t += Time.deltaTime) { if (!BedStill(g)) { BedUp(); yield break; } yield return null; }
            for (float t = 0f; t < BsDark * 0.5f; t += Time.deltaTime) { if (!BedStill(g)) { BedUp(); yield break; } yield return null; }

            // ---- in the dark: time passes
            _bcHand = _bsTalk = false; bool first = Random.value < 0.5f; if (first) { _bcOn = false; _mxNearTo = 0f; }   // (you will be the first one awake: she lies on her back again)
            var tod = TimeOfDay.Instance; bool alone = false;
            if (tod != null && Mathf.Repeat(tod.time / 60f, 24f) >= 19f && _destroyWhenGrown)
            {
                int room = TinyRoom(g, g.GetPosition(), HipUnit(g) * _tinyFull / g.scale, out bool house, out _);
                if (house && room < 3) { var crash = BedCrash(g, tod); while (crash.MoveNext()) yield return crash.Current; yield break; }
            }
            if (tod != null)
            {
                float h = Mathf.Repeat(tod.time / 60f, 24f), on = h >= 19f ? 31f - h : h < 5f ? 7f - h : 3f; int day = Mathf.FloorToInt(tod.time / TinyDay);
                tod.AdvanceByHours(on); alone = Mathf.FloorToInt(tod.time / TinyDay) > day; Log.LogInfo($"[Bed] {on:0.0} h later: {Mathf.Repeat(tod.time / 60f, 24f):0.0} h{(alone ? ", midnight is over" : "")}");
                if (alone && IsTiny(g)) { _tmFollow = false; TinyOffNow(g); }   // all as it was
            }
            for (float t = 0f; t < BsDark * 0.5f && InLobbyNow; t += Time.deltaTime) yield return null;

            // ---- awake
            if (first && !alone)
            {   // she sleeps on; get up when you like, a caress wakes her
                _bsShut = false; _bsUp = true; Log.LogInfo("[Bed] awake, she still sleeps");
                for (float t = 0f; t < 25f && BedStill(g) && !(t > 0.8f && BedStir()); t += Time.deltaTime) yield return null;
                _bsSleeper = true; BedUp(); yield break;
            }
            _bsShut = false; _bsUp = true; if (!alone) { _bsMorn = true; TinySmile(ExpressionEnum.NeutralAlt, ExpressionEnum.MouthSmile, 9f); } Log.LogInfo(alone ? "[Bed] awake, alone" : "[Bed] awake");
            yield return new WaitForSeconds(0.8f);
            SayIdle(CharacterType.Akipo, GreetLines(), true);   // …Oh! You're awake! Good …!
            if (alone) SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_LEVELSTART_DAWN_REPEAT100_1_1", DialogueExpression.Happy), true);   // It's always nice to enjoy a bright beautiful morning
            if (!alone && _askOn.Value && _talk.Value) { var ask = BedMorning(g); while (ask.MoveNext()) yield return ask.Current; }
            else for (float t = 0f; t < (alone ? 3.5f : 8f) && !(t > 0.8f && BedStir()); t += Time.deltaTime) yield return null;
            BedUp(); if (alone) yield break;
            // she stays in bed for a moment, and gets up when you are out of it and she lies on her back again
            for (float t = 0f; t < 7f && InLobbyNow && _bsReady && !(t > 3f && _bsW <= 0f && _slTurn <= 0f); t += Time.deltaTime) yield return null;
            _bsMorn = false; if (_bsReady && _siOn) _bsWake = true;
        }

        /// <summary>Midnight: a great crash in the dark, and there she stands.</summary>
        private IEnumerator BedCrash(Giantess g, TimeOfDay tod)
        {
            tod.AdvanceByHours(24.02f - Mathf.Repeat(tod.time / 60f, 24f)); Log.LogInfo("[Bed] midnight: she grows, and the house comes down");
            _bsWild = true; _bcOn = false; _tmFollow = false; _tinyEnd = true; float full = _tinyFull; TinyWarnReset(); _tinyRun = StartCoroutine(TinyGrow(g)); float jolt = 0f;
            for (float t = 0f; t < 14f && InLobbyNow && g != null && (_tinyBusy && g.scale < 0.97f * full); t += Time.deltaTime) { if (t > 1.5f && t > jolt) { jolt = t + 0.6f; Sig("Jolt", 0.6f); } yield return null; }
            if (!InLobbyNow || g == null) { BedUp(); yield break; }
            for (float t = 0f; t < 0.6f; t += Time.deltaTime) yield return null;   // (the last of the house)
            var pl = PlayerDriver.LocalPlayer; if (pl == null || g == null) { BedUp(); yield break; }
            if (BedSpot(g, pl.transform.position, out var at)) { pl.Warp(at); ZeroFall(pl); }
            _bsStood = pl.transform.position;
            var lapWake = BedLapWake(g, pl, true); while (lapWake.MoveNext()) yield return lapWake.Current;
        }

        /// <summary>Still dark: she takes you into her lap, and there you wake up. start: with a start, the house has just come down; else gently, after a night on her chest (PokeRunner.RestOnHer.cs).</summary>
        private IEnumerator BedLapWake(Giantess g, PlayerDriver pl, bool start)
        {
            Vector3 at;
            for (float t = 0f; t < 9f && InLobbyNow && g != null && (_tinyBusy || !CanAnimate(g)); t += Time.deltaTime) yield return null;
            for (float t = 0f; t < 0.8f && InLobbyNow; t += Time.deltaTime) yield return null;
            bool lap = false;
            if (InLobbyNow && g != null && !_tinyBusy && CanAnimate(g) && _petG == null && PetMoodOk(g))
            {
                _bsLap = true; _bsSideTold = false; StartCoroutine(LapYou(g));
                for (float t = 0f; t < 6f && InLobbyNow && g != null && !(t > 0.5f && _petG != g) && !(t > 2.2f && _lapSeated && _lapBox != null && _lapBox.enabled); t += Time.deltaTime) yield return null;
                if (InLobbyNow && g != null && pl != null && _petG == g && _lapSeated && _lapBox != null && _lapBox.enabled)
                {
                    var on = _lapBox.transform; Vector3 her = -Flat(g.transform.forward);
                    pl.Warp(on.position + on.up * (_lapHalf.y + 0.08f) + on.forward * _lapHalf.z * 0.2f, Quaternion.LookRotation(her)); ZeroFall(pl); _bsStood = pl.transform.position;
                    for (float t = 0f; t < 1.5f && InLobbyNow && !(t > 0.4f && _lapOn); t += Time.deltaTime) yield return null;
                    lap = _lapOn;
                }
                if (!lap) { _bsLap = false; for (float t = 0f; t < 10f && InLobbyNow && g != null && _petG == g; t += Time.deltaTime) yield return null; if (InLobbyNow && g != null && pl != null && BedSpot(g, pl.transform.position, out at)) { pl.Warp(at); ZeroFall(pl); _bsStood = pl.transform.position; } }
            }
            Log.LogInfo(lap ? "[Bed] in her lap" : "[Bed] no lap here: on the ground before her");
            if (!InLobbyNow || g == null || pl == null) { BedUp(); yield break; }
            if (lap)
            {   // your body lies where your eyes are: sitting up you only rise, you don't slide along her lap
                for (float t = 0f; t < 3f && InLobbyNow && g != null && !_petReach; t += Time.deltaTime) yield return null;   // (her caress begins, and with it the place the game keeps for you)
                for (float t = 0f; t < 1.1f && InLobbyNow; t += Time.deltaTime) yield return null;
                if (!InLobbyNow || g == null || pl == null || _lapBox == null) { BedUp(); yield break; }
                var keep = pl.transform.position; _bsGame = LapGame(g, pl, out var foot, out _, out _);
                if (_bsGame)
                {
                    for (int i = 0; i < 3; i++) yield return null;   // (her belly's solid shape has to be out of the way first: PokeRunner.Solid.cs)
                    if (!InLobbyNow || g == null || pl == null || _lapBox == null) { BedUp(); yield break; }
                    if (LapGame(g, pl, out var foot2, out _, out _)) foot = foot2;
                    _bsStood = foot + Vector3.up * 0.05f; pl.Warp(_bsStood, Quaternion.LookRotation(-Flat(g.transform.forward))); ZeroFall(pl);
                    for (float t = 0f; t < 0.4f && InLobbyNow; t += Time.deltaTime) yield return null;
                    if (!InLobbyNow || g == null || pl == null || _lapBox == null) { BedUp(); yield break; }
                    Log.LogInfo($"[Bed] the game's own place in her lap: {Flat(foot - keep).magnitude:0.00} m from where you were, your body {(pl.transform.position - foot).magnitude:0.00} m from it, {(_lapOn ? "on her lap" : "NOT on her lap")}");
                    if (!_lapOn) { pl.Warp(keep); ZeroFall(pl); }   // (no hold there: your body stays where it was)
                    else LapCentre(pl);
                }
                else LapEye(g);
                _bsStood = pl.transform.position;
            }
            WildEye(g, pl);
            _bsShut = false; _bsUp = true; if (start) Sig("Jolt", 1f); Log.LogInfo("[Bed] awake" + (start ? ", with a start" : ""));
            yield return new WaitForSeconds(1.2f);
            if (!start) SayIdle(CharacterType.Akipo, GreetLines(), true);   // …Oh! You're awake! Good …!
            else SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_REVIVE_START_9", DialogueExpression.Shocked), true);              // Ah, you're awake… thank goodness!
            if (lap) SayIdle(CharacterType.Akipo, DreamLines, true);   // Had any good dreams? You looked peaceful on my lap, you know
            else if (start) SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_HOUSE_ESCAPE_EARLY_2_2", DialogueExpression.Embarrased), true);   // I hope you didn't break anything important
            for (float t = 0f; t < (lap ? 7f : 4.5f) && !(t > (lap ? 2.5f : 1f) && BedStir()); t += Time.deltaTime) { if (g != null) WildEye(g, pl); yield return null; }
            if (lap && g != null) { LapCentre(pl); LapLook(g, pl); if (pl != null && pl.cameraTransform != null) { Vector3 way = pl.cameraTransform.position - _bsEye; Log.LogInfo($"[Bed] you sit up in her lap: your view moves {Flat(way).magnitude:0.00} m aside, {way.y:0.00} up"); } }
            BedUp();
        }

        /// <summary>Flat on your back, looking up at her (in her lap: into her face).</summary>
        private void WildEye(Giantess g, PlayerDriver pl)
        {
            var head = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null; if (head == null || pl == null) return;
            if (_bsLap && _bsGame && LapGame(g, pl, out _, out var eye, out var tilt))
            {
                _bsEye = eye; Vector3 see = head.position + Vector3.up * 0.04f * HipUnit(g) - eye; if (see.sqrMagnitude > 0.01f) _bsRot = Quaternion.LookRotation(see.normalized, Vector3.Slerp(Vector3.up, tilt, 0.5f));
                return;
            }
            if (_bsLap && _lapBox != null && _lapBox.enabled)
            {
                _bsEye = LapPoint(_bsAlong); Vector3 up = head.position + Vector3.up * 0.04f * HipUnit(g) - _bsEye; if (up.sqrMagnitude > 0.01f) _bsRot = Quaternion.LookRotation(up.normalized, Vector3.up) * Quaternion.Euler(0f, 0f, 4f);
                return;
            }
            _bsEye = pl.transform.position + Vector3.up * 0.35f; Vector3 to = Vector3.Lerp(g.GetPosition() + Vector3.up * HipUnit(g), head.position, _bsLap ? 0.95f : 0.6f) - _bsEye; if (to.sqrMagnitude > 0.01f) _bsRot = Quaternion.LookRotation(to.normalized, Vector3.up) * Quaternion.Euler(0f, 0f, 8f);
        }

        private bool _bsGame, _bsSideTold;
        /// <summary>Where the game's own lap scene has you: her animation carries a bone for the little one, and your place hangs on it. foot: where you stand, eye: where you see from.</summary>
        private bool LapGame(Giantess g, PlayerDriver pl, out Vector3 foot, out Vector3 eye, out Vector3 up)
        {
            foot = eye = up = default; var scene = GiantessBehaviourEventLapAkipo.Instance; var t = scene != null ? scene.handTransformDialogue.playerTransform : null;
            if (t == null || t.parent == null || pl == null || pl.cameraTransform == null || !t.IsChildOf(g.transform)) return false;
            foot = t.parent.TransformPoint(t.localPosition + (_petReach ? scene.handTransformDialogueCaressOffset : Vector3.zero)); up = t.rotation * Vector3.up;
            eye = foot + t.rotation * Vector3.Scale(pl.cameraTransform.localPosition, pl.transform.lossyScale);
            if (_lapBox == null) return true; bool near = (foot - _lapBox.transform.position).magnitude < 0.8f * HipUnit(g);
            if (!_bsSideTold && _petReach) { _bsSideTold = true; Log.LogInfo($"[Bed] the game's place is {LapSide(foot):0.00} m beside the middle of her thighs, your eyes there {LapSide(eye):0.00} m: both moved to the middle"); }
            foot = LapMiddle(foot); eye = LapMiddle(eye); return near;   // (the bone really is at her lap)
        }

        /// <summary>How far to the side of the middle between her thighs.</summary>
        private float LapSide(Vector3 p) { var on = _lapBox.transform; return Vector3.Dot(p - on.position, on.right); }
        private Vector3 LapMiddle(Vector3 p) => p - _lapBox.transform.right * LapSide(p);
        /// <summary>Your body too: back to the middle if something has pushed you aside.</summary>
        private void LapCentre(PlayerDriver pl)
        {
            if (pl == null || _lapBox == null || !_lapBox.enabled || !_lapOn) return; float side = LapSide(pl.transform.position); Log.LogInfo($"[Bed] your body is {side:0.00} m beside the middle of her thighs (half her lap: {_lapHalf.x:0.00})");
            if (Mathf.Abs(side) > 0.12f) { pl.Warp(LapMiddle(pl.transform.position) + Vector3.up * 0.03f); ZeroFall(pl); }
        }

        private float _bsAlong;
        /// <summary>Your eyes when you lie on her thighs, k from the middle (-1 her hips, 1 her knees).</summary>
        private Vector3 LapPoint(float k) { var on = _lapBox.transform; return on.position + on.up * _lapHalf.y + Vector3.up * 0.35f + on.forward * _lapHalf.z * k; }

        /// <summary>The place on her thighs nearest to her from which you see her face (her chest may be in the way).</summary>
        private void LapEye(Giantess g)
        {
            _bsAlong = 0.2f; var head = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null; if (head == null || _lapBox == null) return;
            const int N = 7; var rays = new Ray[N]; var hits = new MeshPick.Hit[N]; var ok = new bool[N]; float u = HipUnit(g); Vector3 face = head.position + Vector3.up * 0.04f * u;
            for (int i = 0; i < N; i++) { Vector3 o = LapPoint(-0.1f + 0.1f * i); rays[i] = new Ray(o, (face - o).normalized); }
            MeshPick.PickMany(g, rays, hits, ok); int at = -1;
            for (int i = 0; i < N && at < 0; i++) if (!ok[i] || hits[i].distance > Vector3.Distance(rays[i].origin, face) - 0.09f * u) at = i;
            _bsAlong = at < 0 ? 0.25f : -0.1f + 0.1f * at;   // (hidden from everywhere: well in her lap, not out on her knees)
            Log.LogInfo($"[Bed] your eyes on her thighs at {_bsAlong:0.00}{(at < 0 ? " (her face is hidden from everywhere)" : "")}, looking up {Mathf.Asin(rays[at < 0 ? N - 1 : at].direction.y) * Mathf.Rad2Deg:0} deg");
        }

        /// <summary>You sit up: your own view still looks at her face.</summary>
        private static void LapLook(Giantess g, PlayerDriver pl)
        {
            var head = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null; if (head == null || pl == null || pl.cameraTransform == null) return;
            Vector3 to = head.position - pl.cameraTransform.position; if (Flat(to).sqrMagnitude < 1e-3f) return;
            var f = HarmonyLib.Traverse.Create(pl).Field("realRotation"); Vector3 now = f.GetValue<Vector3>(); float turn = Mathf.DeltaAngle(pl.cameraTransform.eulerAngles.y, Quaternion.LookRotation(Flat(to)).eulerAngles.y);
            f.SetValue(new Vector3(-Mathf.Clamp(Mathf.Asin(to.normalized.y) * Mathf.Rad2Deg, -20f, 75f), now.y + turn, now.z));
        }

        /// <summary>Free ground before her, or else round her, not under her feet: the nearest to where you slept.</summary>
        private bool BedSpot(Giantess g, Vector3 you, out Vector3 at)
        {
            at = you; float u = HipUnit(g), best = float.MaxValue; int solid = ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer); Vector3 her = g.GetPosition();
            foreach (float far in new[] { 0.75f, 1f, 1.3f })
                for (int a = 0; a < 360; a += 20)
                {
                    Vector3 p = her + Quaternion.Euler(0f, a, 0f) * Flat(g.transform.forward).normalized * far * u;
                    if (!Physics.Raycast(p + Vector3.up * 100f, Vector3.down, out var ground, 400f, 1 << AttachToGroundBase.groundLayer, QueryTriggerInteraction.Ignore) || ground.normal.y < 0.75f || Mathf.Abs(ground.point.y - her.y) > 0.4f * u) continue;
                    p = ground.point; if (Physics.CheckCapsule(p + Vector3.up * 0.7f, p + Vector3.up * 1.7f, 0.5f, solid, QueryTriggerInteraction.Ignore) || Physics.Raycast(p + Vector3.up, Vector3.up, 40f, solid, QueryTriggerInteraction.Ignore)) continue;
                    float score = Flat(p - you).magnitude + Mathf.Abs(Mathf.DeltaAngle(0f, a)) / 180f * 1.2f * u; if (score < best) { best = score; at = p + Vector3.up * 0.05f; }
                }
            return best < float.MaxValue;
        }

        private bool BedStill(Giantess g)
        {
            var pl = PlayerDriver.LocalPlayer;
            return InLobbyNow && g != null && IsTiny(g) && _slOn && !_tinyEnd && _bsSeat.bed != null && _bsSeat.bed.gameObject.activeInHierarchy && pl != null && !pl.footGrabbed && !pl.stunned && !pl.killed && Time.frameCount - Plugin_Active.HeldFrame > 3;
        }
        private static bool BedStir() { var pl = PlayerDriver.LocalPlayer; return Time.timeScale > 0f && pl != null && pl.controller != null && (pl.controller.m_WishDir.sqrMagnitude > 0.01f || HcJump()); }

        private void BedUp()
        {
            _bsOn = _bsShut = _bsTalk = _bsUp = _bsLap = _bcOn = _bcHand = _bcAsk = false;
            if (IsTiny(TinyG) && _siOn && _bsSeat.bed != null) StepAside(_bsSeat);
        }

        /// <summary>LateUpdate: you stay where you are, your view goes down to the pillow and back; your eyes.</summary>
        private void BedSleepTick(PlayerDriver pl)
        {
            float dt = Time.deltaTime; if (dt <= 0f || !_bsOn && _bsW <= 0f && _bsK <= 0f && !_bsEyes) return;
            if (!InLobbyNow || pl == null) { _bsOn = _bsShut = _bsLap = false; _bsW = _bsK = 0f; if (pl != null) pl.eyesSleeping = 0f; _bsEyes = false; return; }
            _bsW = Mathf.MoveTowards(_bsW, _bsOn ? 1f : 0f, dt / (_bsOn ? 2f : 1.3f)); _mxNear = Mathf.SmoothDamp(_mxNear, _mxNearTo, ref _mxNearV, 0.8f); if (_bsOn && !_bsWild) BedEye();
            if (_bsOn && pl.controller != null && !pl.footGrabbed)
            {
                var v = pl.controller.m_Velocity; pl.controller.m_Velocity = new Vector3(0f, Mathf.Min(0f, v.y), 0f); Vector3 back = _bsStood - pl.transform.position; back.y = Mathf.Min(0f, back.y);
                if (back.magnitude > 1.5f) _bsStood = pl.transform.position; else if (back.sqrMagnitude > 1e-6f) try { pl.controller.m_CharacterController.Move(back); } catch { }
            }
            BedLookTick();
            float want = 0f, soft = 0.35f, t = Time.time - _bsAt - 2.5f;
            if (_bsShut) want = 1f;
            else if (_bsUp) soft = _bsWild ? _bsLap ? 0.5f : 0.2f : 0.7f;
            else if (_bsOn && t > 0f) { float p = Mathf.Clamp01(t / _bsDrowse), nod = Mathf.Sin(p * (_bsDrowse > 20f ? 5.5f : 3.5f) * Mathf.PI); nod *= nod; want = Mathf.Lerp(0.1f, 0.55f, p) + Mathf.Lerp(0.3f, 0.45f, p) * nod; }
            _bsK = Mathf.SmoothDamp(_bsK, want, ref _bsKV, soft); if (_bsK < 0.01f && want <= 0f) _bsK = _bsKV = 0f;
            if (_bsK > 0f || _bsEyes) { pl.eyesSleeping = _bsK; _bsEyes = _bsK > 0f; }
        }

        // ---- the view (only while it is drawn)
        private void BedMove(Camera c) { bool sits = BedSitPos(c, out var from); if (_bsW <= 0f && !sits) return; _bsSavedPos = c.transform.position; _bsMoved = true; c.transform.position = Vector3.Lerp(from, _bsEye, Mathf.SmoothStep(0f, 1f, _bsW)); }
        private void BedRestore(Camera c) { if (!_bsMoved) return; c.transform.position = _bsSavedPos; _bsMoved = false; }
        private bool BedView(ref Quaternion rot) { if (_bsW <= 0f) return false; rot = Quaternion.Slerp(rot, _bsRot * BedNodView(), Mathf.SmoothStep(0f, 1f, _bsW)); return true; }

        /// <summary>LateUpdate, after the pillow: she turns her face towards you.</summary>
        private Giantess _bhG; private Vector3 _bhFace; private bool _bhLog;
        private void BedHead(Giantess g)
        {
            if (_bsW <= 0f || !_slOn || _bsSeat.bed == null) return; var h = g.animator.GetBoneTransform(HumanBodyBones.Head); if (h == null) return;
            Vector3 axis = -Flat(_bsSeat.bed.forward).normalized, to = Vector3.ProjectOnPlane(_bsEye - h.position, axis); if (to.sqrMagnitude < 1e-4f) return;
            // how far it is turned already (the clip, her own gaze while she talks): her lips tell where her face points
            if (_bhG != g) { if (!MeshPick.MouthPoint(g, out var lip)) return; _bhG = g; _bhFace = h.InverseTransformPoint(lip); }
            Vector3 face = Vector3.ProjectOnPlane(h.TransformPoint(_bhFace) - h.position, axis); if (face.sqrMagnitude < 1e-8f) return;
            float now = Vector3.SignedAngle(Vector3.up, face, axis), at = Vector3.SignedAngle(Vector3.up, to, axis), want = Mathf.Clamp(at * 0.92f, -75f - 13f * _slTurn, 75f + 13f * _slTurn), by = Mathf.Clamp(want - now, -120f, 120f) * Mathf.SmoothStep(0f, 1f, _bsW) * (1f - _slTurn * (1f - _bcW)) * Mathf.SmoothStep(0f, 1f, _slDown);   // (not while she sits up)
            // the chest, the neck and the head share it
            var chest = g.animator.GetBoneTransform(HumanBodyBones.Chest); var neck = g.animator.GetBoneTransform(HumanBodyBones.Neck); float c = chest != null ? 0.15f : 0f, n = neck != null ? 0.35f : 0f;
            if (chest != null) chest.rotation = Quaternion.AngleAxis(by * c, axis) * chest.rotation;
            if (neck != null) neck.rotation = Quaternion.AngleAxis(by * n, axis) * neck.rotation;
            h.rotation = Quaternion.AngleAxis(by * (1f - c - n), axis) * h.rotation;
            // on her side the clip tucks her chin in: up with it, she looks at you
            float lift = _bcW * _slTurn * _slDown;
            if (lift > 0f)
            {
                Vector3 looks = h.TransformPoint(_bhFace) - h.position, you = _bsEye - h.position, ax = Vector3.Cross(looks, you);
                if (ax.sqrMagnitude > 1e-10f)
                {
                    float up = Mathf.Min(50f, Vector3.Angle(looks, you) * 0.9f) * Mathf.SmoothStep(0f, 1f, lift); ax.Normalize();
                    if (neck != null) neck.rotation = Quaternion.AngleAxis(up * 0.4f, ax) * neck.rotation;
                    h.rotation = Quaternion.AngleAxis(neck != null ? up * 0.6f : up, ax) * h.rotation;
                }
            }
            if (_bsW < 1f) _bhLog = true; else if (_bhLog) { _bhLog = false; Vector3 end = Vector3.ProjectOnPlane(h.TransformPoint(_bhFace) - h.position, axis); Log.LogInfo($"[Bed] her face: you are at {at:0}, it was at {now:0}, wants {want:0}, is at {Vector3.SignedAngle(Vector3.up, end, axis):0} (on her side {_slTurn:0.0})"); }
        }
    }
}
