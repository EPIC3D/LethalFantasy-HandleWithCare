using System.Collections;
using BepInEx.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>
    /// Akipo at her usual size goes by the time of day: at noon and in the evening she may sit down for a while (the game's own lap pose, see LapYou), and late at night she lies down right there and sleeps till morning (prefix _ni).
    /// A poke wakes her, a caress doesn't; the walk key calls her. A barrel of the sleepy potion does it at any hour. While she is down she is held as by the barrel scene (_baG, _baGraph), so all the rest waits. Lobby only.
    /// </summary>
    public partial class PokeRunner
    {
        private ConfigEntry<bool> _niCfg;
        private void BindRest(ConfigFile cfg) => _niCfg = cfg.Bind("Lobby", "Rest", true, "Akipo at her usual size sits down to rest now and then, and lies down to sleep at night. Tickling or a poke in the eye wakes her.");

        private const float NiNight = 22f, NiMorning = 6f, NiDown = 3.85f, NiSideFrom = 8f, NiSideTo = 10.6f;   // hours; seconds of the clips
        private bool _niOn, _niSleeps, _niPotion; private int _niPart = -1, _niWake, _niTest; private float _niAt, _niLook, _niTestTill, _niBreath, _niZ, _niDeep; private string _niWhy; private System.Action _dNiPose;

        /// <summary>From the patch: whatever else is to happen with her waits until she has got up.</summary>
        internal static bool NiHolds(GiantessAI ai) { var me = Instance; return me != null && (me._niOn || me._daOn) && me._baFree && ai != null && !(me._baG is null) && ai.giantess == me._baG; }

        private static float NiHour() { var tod = TimeOfDay.Instance; return tod != null ? Mathf.Repeat(tod.time / 60f, 24f) : 12f; }
        private static int NiPartNow() { float h = NiHour(); return h >= NiNight || h < NiMorning - 0.5f ? 3 : h >= 12.5f && h < 14.5f ? 1 : h >= 18f && h < 21f ? 2 : 0; }

        /// <summary>Update.</summary>
        private void NiTick(PlayerDriver pl)
        {
            float now = Time.time;
            if (_debug.Value && !InputTaken && Input.GetKeyDown(KeyCode.PageDown)) { if (_niOn) _niWake = Mathf.Max(_niWake, 2); else { _niTest = _niTest == 2 ? 1 : 2; _niTestTill = now + 30f; _niWhy = null; Log.LogInfo("[Rest] test: she is to " + (_niTest == 2 ? "sleep" : "sit down")); } }
            if (_niOn || _bsOn || _nyOn || now < _niLook) return; _niLook = now + 0.7f; if (!(TinyG is null)) return; bool test = now < _niTestTill;
            int part = NiPartNow(); if (part != _niPart) { _niPart = part; _niAt = now + Random.Range(10f, 35f); }
            bool potion = !(_bdG is null) && now < _bdSleepy - 15f && now > _niNo; int want = test ? _niTest : potion ? 2 : !_niCfg.Value || part == 0 || now < _niAt ? 0 : part == 3 ? 2 : 1; if (want == 0) return;
            Giantess g = null; foreach (var x in AllGiantesses()) if (IsAkipo(x)) g = x; if (g == null || g.animator == null) return;
            string why = NiBusy(g, pl, test || potion); float yaw = 0f;
            if (why == null && !NiRoom(g, want == 2, out yaw, out why)) { why = "no room: " + why; _niLook = now + 5f; if (potion) _niNo = now + 8f; }
            if (why != null && potion && now < _niFrom + 240f) _bdSleepy = Mathf.Max(_bdSleepy, now + 45f);   // (the potion waits until she can lie down)
            if (why != null) { if (why != _niWhy) { _niWhy = why; Log.LogInfo($"[Rest] she would {(want == 2 ? "sleep" : "sit down")}, but: {why}"); } return; }
            _niWhy = null; _niTestTill = 0f; _niPotion = potion && !test; StartCoroutine(want == 2 ? NiRun(g, yaw, test) : NiSitRun(g, yaw, test));
        }
        private float _niNo, _niFrom = -999f;

        private string NiBusy(Giantess g, PlayerDriver pl, bool now)
        {
            if (!_baCarry && _baG is null && _baRun == null && CanAnimate(g) && !Fidgeting(g) && g.aiLogic.nextBehaviourQueue.behaviour == null && RoamNoAllowed(g) && !IsClimbing() && !HangingNow && !GpOn && _gpWait == null) { }
            else return "busy (" + (_baCarry ? "you carry a barrel" : !(_baG is null) || _baRun != null ? "a scene has her" : !CanAnimate(g) ? "not in her idle" : Fidgeting(g) ? "a fidget" : g.aiLogic.nextBehaviourQueue.behaviour != null ? "the game wants her" : "you are busy") + ")";
            if (_tinyWant || _sgOn || _bdKind != Potion.None || _itOn || _blOn || _blShame) return "something is about to happen with her"; if (TinyClipOf("hwc_lie_ground") == null || TinyClipOf("hwc_lie_ground_up") == null) return "no clip";
            if (pl == null || OnHer(g, pl.transform.position, HipUnit(g))) return "you are on her"; if (DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress && !(now && Time.time > _niFrom + 12f)) return "talking"; if (now) return null;
            if (_followG == g) return "she is with you"; if (_busyUntil.TryGetValue(g, out float b) && b > Time.time) return "you have just touched her"; float t = Time.time;
            return !(_bdG is null) && (t < _bdTickle || t < _bdHic || t < _bdBrisk || t < _bdLove || t < _bdRain || t < _bdGlow || _bdSnAt >= 0f || _bdGrow > 0f) ? "a potion" : null;
        }

        /// <summary>A level, free piece of ground as long as she is, whichever way she has to turn for it. (Lying: her head is behind where she stood, her feet before it.)</summary>
        private bool NiRoom(Giantess g, bool lie, out float yaw, out string why)
        {
            string first = null; why = null; yaw = 0f;
            for (int i = 0; i < 12; i++) { yaw = 30f * ((i + 1) / 2) * (i % 2 == 0 ? 1f : -1f); if (NiFree(g, Quaternion.Euler(0f, yaw, 0f) * Flat(g.transform.forward).normalized, lie, out why)) return true; first = first ?? why; }
            why = first; return false;
        }

        private bool NiFree(Giantess g, Vector3 dir, bool lie, out string why)
        {
            why = null; float u = HipUnit(g), back = lie ? -0.7f : -0.3f, front = lie ? 1f : 0.65f; Vector3 at = g.GetPosition(), side = Vector3.Cross(Vector3.up, dir); float y0 = AttachToGroundBase.GetGroundPosition(at).y;
            for (float d = back; d <= front + 0.01f; d += 0.17f) foreach (float s in new[] { 0f, 0.2f, -0.2f })
            {
                if (!Physics.Raycast(at + (dir * d + side * s) * u + Vector3.up * 2f * u, Vector3.down, out var hit, 6f * u, 1 << AttachToGroundBase.groundLayer, QueryTriggerInteraction.Ignore)) { why = "the edge"; return false; }
                if (Mathf.Abs(hit.point.y - y0) > (lie ? 0.07f : 0.1f) * u) { why = "not level"; return false; }
            }
            var pl = PlayerDriver.LocalPlayer; if (pl != null) { Vector3 p = Flat(pl.transform.position - at); float along = Mathf.Clamp(Vector3.Dot(p, dir), back * u, front * u); if ((p - dir * along).magnitude < 0.32f * u && pl.transform.position.y - at.y < 0.6f * u) { why = "you"; return false; } }
            Vector3 up = Vector3.up * 0.32f * u; foreach (var c in Physics.OverlapCapsule(at + dir * (back + 0.2f) * u + up, at + dir * (front - 0.2f) * u + up, 0.24f * u, ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer), QueryTriggerInteraction.Ignore))
            {
                if (WalkIgnores(c) || IsHers(c, g) || c.name.StartsWith("HWC.", System.StringComparison.Ordinal)) continue; if (c.GetComponentInParent<Giantess>() != null) { why = "a twin"; return false; }
                if (c.bounds.size.y < 0.1f * u && c.bounds.size.x < 0.4f * u && c.bounds.size.z < 0.4f * u) continue;   // (a barrel, a crate: she doesn't mind)
                why = c.name; return false;
            }
            return true;
        }

        private bool NiOk(Giantess g) => g != null && g.animator != null && InLobbyNow && TinyG is null && !(_baG is null) && _baG == g && !IsGrown(g) && !IsGrowing(g) && !_shrinking && Time.frameCount - Plugin_Active.HeldFrame > 3 && g.aiLogic != null && g.aiLogic.currentBehaviour is GiantessBehaviourStandIdle;

        private IEnumerator NiRun(Giantess g, float yaw, bool test)
        {
            _niOn = true; _niSleeps = _asUp = _asGo = false; _niWake = 0; _asLocal = g.giantessIK != null ? g.giantessIK.transform.localPosition : Vector3.zero; CharacterType A = CharacterType.Akipo; float u = HipUnit(g), pace = Mathf.Clamp(Mathf.Sqrt(6f / u), 0.45f, 0.85f), yLerp = g.yOffsetLerp; FeetSnapshot feet = default; bool posed = false; var pl = PlayerDriver.LocalPlayer;
            Log.LogInfo($"[Rest] {NiHour():0.0} h: she lies down to sleep{(_niPotion ? " (potion)" : "")}, turns {yaw:0} deg ({u:0.0} m up to her hips)");
            try
            {
                {
                    if (!_niPotion && !test) SayIdle(A, One("AKIPO_DIALOGUE_EVENT_NIGHTGOWN_STORY_1_43", DialogueExpression.Smile), true);   // It's getting late. Let's get some rest, shall we? …
                    if (!_niPotion) { var yawn = BdGesture(g, "hwc_yawn", ExpressionEnum.Happy, ExpressionEnum.MouthA); while (yawn.MoveNext()) yield return yawn.Current; }
                    if (g == null || !CanAnimate(g)) yield break; if (ShoesOffForPose(g)) { for (float t = 0f; t < 0.7f; t += Time.deltaTime) yield return null; if (g == null || !CanAnimate(g)) yield break; }
                }
                _baG = g; feet = SnapFeet(g);
                if (Mathf.Abs(yaw) > 4f)
                {
                    Quaternion r1 = Quaternion.Euler(0f, yaw, 0f) * g.GetRotation(); var round = TurnOnFeet(g, r1); while (round.MoveNext()) yield return round.Current;   // on her own feet
                    if (!NiOk(g)) yield break; feet = SnapFeet(g); Quaternion r0 = g.GetRotation(); float len = Mathf.Max(0.3f, Quaternion.Angle(r0, r1) / 70f);   // (the little that is left)
                    for (float t = 0f; t < len; t += Time.deltaTime) { if (!NiOk(g)) yield break; HoldFidgets(g); g.SetRotation(Quaternion.Slerp(r0, r1, Mathf.SmoothStep(0f, 1f, t / len))); PlaceFeet(g, feet); yield return null; }
                    g.SetRotation(r1); PlaceFeet(g, feet);
                }
                yLerp = g.yOffsetLerp; HoldFidgets(g); FoursLimbs(g, true); posed = true;
                _baGraph = PlayableGraph.Create("HWC.Rest"); _baGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime); var mix = AnimationMixerPlayable.Create(_baGraph, 4); var c = new AnimationClipPlayable[4]; string[] names = { "hwc_lie_ground", "hwc_sleep_ground", "hwc_sleep_ground_side", "hwc_lie_ground_up" };
                for (int i = 0; i < 4; i++) { c[i] = AnimationClipPlayable.Create(_baGraph, TinyClipOf(names[i]) ?? TinyClipOf(names[0])); c[i].SetApplyFootIK(false); c[i].SetApplyPlayableIK(false); c[i].SetSpeed(0); _baGraph.Connect(c[i], 0, mix, i); }
                var res = AnimationPlayableOutput.Create(_baGraph, "rest", g.animator); res.SetSourcePlayable(mix); res.SetWeight(0f); _baGraph.Play(); _baFree = true; _baPlant = false; var w = new float[4]; w[0] = 1f; float looks = 1f; NiMeasure(g);
                // which: the clip she goes over to, in so many seconds; look: how far her eyes may still follow you
                bool Step(int which, float secs, float weight, float look)
                {
                    if (!NiOk(g) || !_baGraph.IsValid()) return false; HoldFidgets(g); float sum = 0f; for (int i = 0; i < 4; i++) { w[i] = Mathf.MoveTowards(w[i], i == which ? 1f : 0f, Time.deltaTime / Mathf.Max(0.05f, secs)); sum += Mathf.SmoothStep(0f, 1f, w[i]); }
                    for (int i = 0; i < 4; i++) mix.SetInputWeight(i, sum > 0f ? Mathf.SmoothStep(0f, 1f, w[i]) / sum : i == which ? 1f : 0f); _niAll = weight; res.SetWeight(weight); looks = Mathf.MoveTowards(looks, look, Time.deltaTime / 1.2f);
                    var rig = g.attentionManager != null ? g.attentionManager.headRig : null; if (rig != null) rig.weight = Mathf.Min(rig.weight, Mathf.Max(looks, 1f - weight)); if (_shoes.TryGetValue(g, out var sh) && sh.away) sh.backAt = Time.time + 3f; return true;
                }
                bool Called() => _niWake > 1 || g.aiLogic.nextBehaviourQueue.behaviour != null || _tinyWant || _sgOn || _gpWait != null || _asUp;   // (you with a barrel: she sleeps on, PokeRunner.SleepPour.cs)

                // ---- down
                const float to = NiDown; int thud = 0; bool quick = false;
                for (float t = 0.3f; t < to; t += Time.deltaTime * pace)
                {
                    c[0].SetTime(t); if (!Step(0, 0.3f, Mathf.SmoothStep(0f, 1f, (t - 0.3f) / 0.5f), 0f)) yield break; _solidOffUntil = Mathf.Max(_solidOffUntil, Time.time + 0.2f);
                    if (thud == 0 && t > 2.15f) { thud = 1; NiThud(g, 0.8f); } if (thud == 1 && t > 3.6f) { thud = 2; NiThud(g, 1f); NiShut(g, true); } yield return null;
                }
                {   // ---- asleep: on her back, on her side, and back again
                    _niSleeps = true; if (_niWake < 2) _niWake = 0; Found("rest"); Log.LogInfo("[Rest] asleep"); NiTell(u); float testTill = Time.time + 60f, turnAt = Time.time + (test ? 12f : Random.Range(25f, 50f)), side = NiSideFrom, lt = 0f; bool onSide = false; _niZ = Time.time + 4f; _niBreath = Time.time + 2.5f; float backLen = (float)TinyClipOf(names[1] == null ? names[0] : names[1]).length;
                    while (_niWake == 0 && !Called() && (NbYou(g, u) || _baRun != null || _asTo != null || _bdKind != Potion.None || Time.time < _bdSleepy || (test ? Time.time < testTill : _niPotion ? Time.time < _bdSleepy : NiPartNow() == 3)))
                    {
                        lt += Time.deltaTime * 0.5f; c[1].SetTime(Mathf.PingPong(lt, backLen - 0.05f)); if (_nbGone) yield break; NbSolid(g, u); NbChest(g, u); if (Time.time > turnAt && !NbYou(g, u)) { onSide = !onSide; turnAt = Time.time + (test ? 15f : Random.Range(35f, 70f)); }
                        if (AsDrunk(g)) { _asGo = true; yield break; } if (AsNear(g, u)) { onSide = false; turnAt = Mathf.Max(turnAt, Time.time + 12f); }
                        bool there = w[2] > 0.95f; float was = side; side = Mathf.MoveTowards(side, onSide && there ? NiSideTo : NiSideFrom, Time.deltaTime * 0.45f); NiRoll(g, was, side, u); c[2].SetTime(side); if (!Step(onSide || side > NiSideFrom + 0.01f ? 2 : 1, 1.8f, 1f, 0f)) yield break;
                        _niBack = !onSide && side <= NiSideFrom + 0.01f && w[1] > 0.97f; _niDeep = 1f; NiShut(g, false); NiSleeping(g, u); yield return null;
                    }
                    NbSolidOff(); bool poked = _niWake == 1; quick = _niWake > 0; _niSleeps = _niBack = false; string why = poked ? "you wake her" : _niWake > 1 ? "you call her" : Called() ? "something calls her" : "slept enough"; Log.LogInfo($"[Rest] {NiHour():0.0} h: awake, {why}");
                    if (poked) { _niAt = Time.time + Random.Range(50f, 90f); if (_niPotion) _niNo = Time.time + 999f; BdSnFace(g, ExpressionEnum.Shock, ExpressionEnum.MouthO); SayIdle(A, One("AKIPO_DIALOGUE_LEVELSTART_DUSK_FIRST_1_2", DialogueExpression.Embarrased), true); }   // But I'm not tired if you're not
                    else { BdSnFace(g, ExpressionEnum.Happy, ExpressionEnum.MouthSmile); if (!quick && !_niPotion && !Called()) SayIdle(A, One("AKIPO_DIALOGUE_" + (Random.value < 0.5f ? "LEVELSTART_DAWN_FIRST_1_1" : "LEVELSTART_DAWN_1_1"), DialogueExpression.OpenSmile), true); }   // Would you look at that beautiful sunrise… / The lovely sun has entered the sky, which means it's time for breakfast
                    while (side > NiSideFrom + 0.01f) { side = Mathf.MoveTowards(side, NiSideFrom, Time.deltaTime * 1.1f); c[2].SetTime(side); if (!Step(2, 0.4f, 1f, 0f)) yield break; yield return null; }
                }
                // ---- up again
                _niDeep = 0f; const float up = 0f, End = 4.35f, hold = 0.7f; bool open = false;
                for (float t = 0f; t < hold; t += Time.deltaTime) { c[3].SetTime(up); if (!Step(3, hold, 1f, 0f)) yield break; yield return null; }
                for (float t = up; t < End; t += Time.deltaTime * pace * (quick ? 1.25f : 1f))
                {
                    c[3].SetTime(t); if (!Step(3, 0.2f, 1f - Mathf.SmoothStep(0f, 1f, (t - End + 0.6f) / 0.6f), t > 2.4f ? 1f : 0f)) yield break; _solidOffUntil = Mathf.Max(_solidOffUntil, Time.time + 0.2f); if (!open && t > 1.4f) { open = true; NiClear(g); } yield return null;
                }
            }
            finally
            {   // (whatever happens: never left lying there)
                int call = _niWake; bool lying = _niAll > 0.3f; _niOn = _niSleeps = _niBack = false; _niDeep = _niAmp = _niAll = _nbW = 0f; _niSeat = null; _niEyesTill = 0f; NbSolidOff(); if (_niPart != 3) _niAt = float.MaxValue; else _niAt = Mathf.Max(_niAt, Time.time + 20f); if (g != null) NiClear(g);
                if (posed)
                {
                    BarrelFree(g); if (g != null && g.animator != null) { g.yOffsetLerp = yLerp; PlaceFeet(g, feet); try
                    {   // stopped while she still lay there: her foot bones are far out before her, so her soles go back to where they stood before she lay down
                        g.ForceUpdateYOffset(); if (!lying || !feet.ok) FoursReground(g); else { g.giantessIK.leftFootIK.SaveLastGroundedToAnimation(); g.giantessIK.rightFootIK.SaveLastGroundedToAnimation(); Log.LogInfo("[Rest] straight from the ground: her soles back where she stood"); }
                    } catch { } if (InLobbyNow && g.aiLogic != null && g.aiLogic.currentBehaviour is GiantessBehaviourStandIdle) { var ai = g.aiLogic; var next = ai.nextBehaviourQueue; var path = ai.nextMovementPath; IdleAnew(g); if (next.behaviour != null) { ai.nextBehaviourQueue = next; ai.nextMovementPath = path; } } }
                }
                if (!(_baG is null) && _baG == g) _baG = null; Log.LogInfo("[Rest] on her feet" + (posed ? "" : ", it came to nothing"));
                if (_asGo) { _asGo = false; AsShrinkStart(g, feet); } else if (call == 3 && g != null && InLobbyNow) _niCall = Time.time + 0.6f;
            }
        }
        private float _niCall;

        // ---------------------------------------------------------------- sitting: the lap scene (LapYou), only that nobody asked for it. Hop into her lap, and it goes on as if you had.
        private bool _niLap; private float _niLapTill, _niLapYaw;

        /// <summary>From the lap scene, while she sits there by herself: is it time to get up?</summary>
        private bool NiLapOver(Giantess g) => _niWake > 1 || Time.time > _niLapTill || _bsOn || _tinyWant || _sgOn || _gpWait != null || _baCarry || g.aiLogic.nextBehaviourQueue.behaviour != null;

        private int _niAsk; private float _niAskAt, _niAskHint;   // 0 not asked yet, 1 she waits for your answer, 2 yes, 3 no

        /// <summary>You are in her lap, but she had only sat down to rest: she asks first, and caresses you once you have nodded. A shake of the head or no answer: you just sit there (she asks again when you come back).</summary>
        private bool NiAskTick(Giantess g)
        {
            float now = Time.time; if (!_askOn.Value) return true; if (_niAsk > 1) return _niAsk == 2;
            if (_niAsk == 0)
            {
                _niAsk = 1; _niAskAt = now + 1.2f; _niAskHint = now + AskHintAt; _nodMeter.Reset(); _shakeMeter.Reset(); AskHush();
                SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_EVENT_PET_INTRO_I_2", DialogueExpression.NeutralTilt), queue: true); Log.LogInfo("[Rest] you are in her lap: she asks (nod or shake your head)"); return false;   // Shall I offer you a small reward?
            }
            if (now > _niAskAt + 20f) { _niAsk = 3; Log.LogInfo("[Rest] no answer"); return false; }
            var cam = Camera.main; if (cam == null || Time.timeScale <= 0f) return false;
            if (now < _niAskAt || TurnedAway(g) > FaceHer) { _nodMeter.Reset(); _shakeMeter.Reset(); }   // (not looking at her: that is no answer)
            else
            {
                Vector3 a = cam.transform.eulerAngles; int nods = _nodMeter.Add(a.x), shakes = _shakeMeter.Add(a.y);
                if (nods >= Swings || shakes >= Swings)
                {
                    bool yes = nods >= Swings && nods >= shakes; _niAsk = yes ? 2 : 3; Found("nod"); AskHush(); Log.LogInfo($"[Rest] you {(yes ? "nod" : "shake your head")} (up/down {nods}, left/right {shakes})");
                    if (!yes) SayIdle(CharacterType.Akipo, AskNoLines, queue: true); return yes;
                }
            }
            if (now > _niAskHint) { _niAskHint = now + AskHintEvery; _herNodG = g; _herNodAt = now; }
            return false;
        }

        private IEnumerator NiSitRun(Giantess g, float yaw, bool test)
        {
            _niOn = _niLap = true; _niWake = _niAsk = 0; _niLapYaw = yaw; _niLapTill = Time.time + (test ? 30f : Random.Range(60f, 110f)); bool said = false; float seated = 0f;
            Log.LogInfo($"[Rest] {NiHour():0.0} h: she sits down, turns {yaw:0} deg");
            try
            {
                var run = LapYou(g);
                while (run.MoveNext())
                {
                    if (_lapSeated && seated == 0f) { seated = Time.time; Found("rest"); }
                    if (!said && seated > 0f && Time.time > seated + 3f && !_lapOn) { said = true; SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_" + (NiPartNow() >= 2 ? (Random.value < 0.5f ? "LEVELSTART_DUSK_4_1" : "IDLE_NIGHTTIME_2") : Random.value < 0.5f ? "IDLE_DAYTIME_1" : "IDLE_DAYTIME_4"), DialogueExpression.Smile), true); }   // I always love watching the sunset / It's so peaceful this evening / The sunshine feels nice / Such a perfect day
                    yield return run.Current;
                }
            }
            finally
            {
                int call = _niWake; _niOn = _niLap = false; if (_niPart != 3) _niAt = float.MaxValue; Log.LogInfo("[Rest] on her feet" + (seated > 0f ? "" : ", she never sat"));
                if (call == 3 && g != null && InLobbyNow) _niCall = Time.time + 0.6f;
            }
        }

        /// <summary>The walk key while she is down: she gets up, and comes. True: nothing more for the key to do.</summary>
        private bool NiKey()
        {
            if (_niCall > 0f && !_niOn && Time.time > _niCall) { _niCall = 0f; WalkAsk(home: false, quiet: true); }
            if (_daOn) { if (!InputTaken && Input.GetKeyDown(_walkKey.Value)) { _daStop = true; CallWhistle(); Log.LogInfo("[Dance] you call her"); } return true; }
            if (!_niOn) return false; if ((_baFree || _niLap) && !InputTaken && Input.GetKeyDown(_walkKey.Value)) { _niWake = 3; CallWhistle(); Log.LogInfo("[Rest] you call her"); } return true;
        }

        // ---------------------------------------------------------------- how it looks and sounds
        private static void BdSnFace(Giantess g, ExpressionEnum eye, ExpressionEnum mouth) { try { g.expressionManager.eyeOverride.SetEvent(eye); g.expressionManager.mouthOverride.SetEvent(mouth); } catch { } }
        private float _niFace;
        private void NiShut(Giantess g, bool now) { if (!now && (Time.time < _niFace || Time.time < _niEyesTill) || BdShows(g)) return; _niFace = Time.time + 0.5f; BdSnFace(g, ExpressionEnum.Happy, ExpressionEnum.MouthI); }
        private void NiClear(Giantess g) { if (BdShows(g)) return; try { g.expressionManager.eyeOverride.ClearEvent(); g.expressionManager.mouthOverride.ClearEvent(); } catch { } MoodFaceBack(g); }

        /// <summary>She sits, kneels or crouches down: you feel it a little each time weight arrives: one knee, the other knee, her seat (come down a good way, and slowing down).</summary>
        private IEnumerator DownThud(Giantess g, float loud)
        {
            var an = g != null ? g.animator : null; if (an == null) yield break;
            var part = new[] { an.GetBoneTransform(HumanBodyBones.Hips), an.GetBoneTransform(HumanBodyBones.LeftLowerLeg), an.GetBoneTransform(HumanBodyBones.RightLowerLeg) }; if (part[0] == null) yield break;
            float u = HipUnit(g), low = float.MaxValue, last = -9f; float[] from = new float[3], was = new float[3], v = new float[3], most = new float[3]; var done = new bool[3]; bool sat = false;
            for (int i = 0; i < 3; i++) if (part[i] != null) from[i] = was[i] = part[i].position.y - g.GetPosition().y;
            for (float t = 0f; t < 6f; t += Time.deltaTime)
            {
                yield return null; if (g == null || part[0] == null || !InLobbyNow) yield break; if (Time.deltaTime <= 0f) continue;
                for (int i = 0; i < 3; i++)
                {
                    if (part[i] == null || done[i]) continue; float y = part[i].position.y - g.GetPosition().y;
                    v[i] = Mathf.Lerp(v[i], (was[i] - y) / (Time.deltaTime * u), 1f - Mathf.Exp(-15f * Time.deltaTime)); was[i] = y; most[i] = Mathf.Max(most[i], v[i]);
                    if (i == 0) { low = Mathf.Min(low, y); if (y > low + 0.12f * u) yield break; }   // (up again)
                    else from[i] = Mathf.Max(from[i], y);
                    if (from[i] - y < (i == 0 && sat ? 0.08f : 0.2f) * u || v[i] > 0.25f * most[i] || i > 0 && y > 0.17f * u) continue;
                    if (_debug.Value) Log.LogInfo($"[Thud] {(i == 0 ? "hips" : i == 1 ? "left knee" : "right knee")}, after {t:0.0} s, {(from[i] - y) / u:0.00} lower, {y / u:0.00} up{(t - last < 0.25f ? ", with the last one" : "")}");
                    if (i == 0) { sat = true; from[0] = y; most[0] = 0f; } else done[i] = true;   // (her seat may still go on down)
                    if (t - last >= 0.25f) { last = t; NiThud(g, loud); }
                }
            }
        }

        private void NiThud(Giantess g, float loud)
        {
            var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips); if (hips == null) return; float far = Vector3.Distance(PlayerDriver.GetPlayerPosition(), hips.position), k = 1f - Mathf.InverseLerp(2f * HipUnit(g), 8f * HipUnit(g), far);
            TripBoom(g, hips.position, TripStep(g.scale), loud); if (k > 0.05f) { CameraShake.Shake(Mathf.Lerp(0.4f, 0.9f, loud), 0.8f * k * loud); Sig("Jolt", 0.7f * k * loud); }
        }

        // ---------------------------------------------------------------- touched while she sleeps
        private const int NiPokesOpen = 3, NiTicklesUp = 5; private const float NiPokesIn = 12f, NiEyes = 5f; private int _niPokes, _niTickles; private float _niPokeAt = -99f, _niTickleAt = -99f, _niEyesTill;
        private bool NiAsleep(Giantess g) => _niSleeps && g != null && g == _baG;

        /// <summary>Asleep she hardly minds: a few pokes and she only opens her eyes for a moment. A poke in the eye, or going on tickling her, is unpleasant: that gets her up. True: dealt with here.</summary>
        private bool NiPoked(Giantess g, bool eye, bool tickle)
        {
            if (!NiAsleep(g) || _niWake != 0) return false; float now = Time.time;
            if (eye) { Log.LogInfo("[Rest] a poke in the eye"); WakeUp(g); return false; }
            if (tickle) { _niTickles = now - _niTickleAt < NiPokesIn ? _niTickles + 1 : 1; _niTickleAt = now; if (_niTickles >= NiTicklesUp) { _niTickles = 0; Log.LogInfo("[Rest] tickled too long"); WakeUp(g); return false; } }
            _niPokes = now - _niPokeAt < NiPokesIn ? _niPokes + 1 : 1; _niPokeAt = now; if (now < _niEyesTill || _niPokes < NiPokesOpen) return true;
            _niPokes = 0; _niEyesTill = now + NiEyes; _niZ = _niEyesTill + 1.5f; BdSnFace(g, ExpressionEnum.NeutralAlt, ExpressionEnum.MouthSmile); Log.LogInfo("[Rest] she opens her eyes for a moment"); return true;
        }

        /// <summary>She turns over: a rustle and a low tremble as her weight starts to move, a thud as it comes down.</summary>
        private void NiRoll(Giantess g, float was, float now, float u)
        {
            bool Past(float at) => was < at && now >= at || was > at && now <= at;
            if (was < now ? Past(NiSideFrom + 0.15f) : Past(NiSideTo - 0.15f))
            {
                float k = 1f - Mathf.InverseLerp(1.5f * u, 6f * u, Vector3.Distance(PlayerDriver.GetPlayerPosition(), g.GetPosition())); if (k > 0.05f) { PetRustle(k, 0.8f); CameraShake.Shake(1.6f, 0.15f * k); }
            }
            if (was < now ? Past(NiSideTo - 0.5f) : Past(NiSideFrom + 0.6f)) NiThud(g, 0.55f);
        }

        private const float NiCycle = 4.6f;
        private void NiSleeping(Giantess g, float u)
        {
            float now = Time.time; var head = g.animator.GetBoneTransform(HumanBodyBones.Head); if (head == null) return;
            if (now > _niBreath) { _niBreath = now + NiCycle; _niPhase = now; }
            if (now > _niZ) { _niZ = now + 1.55f; StartCoroutine(NiZed(head, u, _niZs++ % 3)); }
        }
        private float _niPhase = -99f, _niAmp; private int _niZs;

        // ---------------------------------------------------------------- on the ground, not over or in it (her legs are longer than those the clips were made on)
        private MeshPick.SkinPart _niSeat; private readonly MeshPick.SkinPart[] _niEnds = new MeshPick.SkinPart[4]; private float _niAll, _niSeatGap; private readonly float[] _niGap = new float[4], _niFix = new float[4], _niFixV = new float[4]; private float _niLegLog;
        private static readonly HumanBodyBones[][] NiLimbs =
        {
            new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot }, new[] { HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot },
            new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand }, new[] { HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand }
        };

        private void NiMeasure(Giantess g)
        {
            for (int i = 0; i < 4; i++) _niFix[i] = _niFixV[i] = 0f;
            var an = g.animator; Transform hips = an.GetBoneTransform(HumanBodyBones.Hips), l = an.GetBoneTransform(HumanBodyBones.LeftUpperLeg), r = an.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            _niSeat = MeshPick.PartOf(g, m => m.Contains("body") || m.Contains("leg"), b => b == hips || b == l || b == r || b.name.ToLowerInvariant().Contains("thigh"));
            for (int i = 0; i < 4; i++) { var end = an.GetBoneTransform(NiLimbs[i][2]); bool foot = i < 2; _niEnds[i] = MeshPick.PartOf(g, m => foot || m.Contains("body"), b => end != null && b.IsChildOf(end)); }
        }

        private void NiTell(float u) => Log.LogInfo($"[Rest] clip against ground, in hip heights: seat {_niSeatGap / u:0.000}, feet {_niGap[0] / u:0.000} {_niGap[1] / u:0.000}, hands {_niGap[2] / u:0.000} {_niGap[3] / u:0.000} (after the seat was put down)");

        /// <summary>Near the ground her seat is let down onto it, and then the feet and hands that are close to it are laid on it; whatever is in the ground comes out.</summary>
        private static float NiFloor(Giantess g, Vector3 p) { float y = AttachToGroundBase.GetGroundPosition(p).y; return IsTiny(g) && !float.IsNaN(_tnFloor) ? Mathf.Max(y, _tnFloor) : y; }   // (small: the boards of a house)
        private void NiGround(Giantess g)
        {
            if (_niSeat == null || _niAll <= 0f) return; var an = g.animator; float u = HipUnit(g); var hips = an.GetBoneTransform(HumanBodyBones.Hips); if (hips == null) return;
            // her legs folded under her: they can't be bent out of the ground (they would swing right round), so all of her comes up; the more they are stretched, the more it is seat down and feet up instead
            float open = 1f, up = 0f, y;
            for (int i = 0; i < 2; i++)
            {
                Transform a = an.GetBoneTransform(NiLimbs[i][0]), b = an.GetBoneTransform(NiLimbs[i][1]), c = an.GetBoneTransform(NiLimbs[i][2]); if (a == null || b == null || c == null || _niEnds[i] == null || !MeshPick.LowestOf(_niEnds[i], out y)) continue;
                float o = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 0.75f, (c.position - a.position).magnitude / Mathf.Max(1e-4f, (b.position - a.position).magnitude + (c.position - b.position).magnitude))); open = Mathf.Min(open, o);
                up = Mathf.Max(up, (NiFloor(g, c.position) - y) * (1f - o));
            }
            if (up > 0f) hips.position += Vector3.up * up * _niAll;
            if (MeshPick.LowestOf(_niSeat, out y)) { float gap = _niSeatGap = y - NiFloor(g, hips.position); hips.position += Vector3.down * gap * (gap <= 0f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.13f * u, 0.38f * u, gap))) * (gap <= 0f ? 1f : open) * _niAll; }
            for (int i = 0; i < 4; i++)
            {
                Transform a = an.GetBoneTransform(NiLimbs[i][0]), b = an.GetBoneTransform(NiLimbs[i][1]), c = an.GetBoneTransform(NiLimbs[i][2]); if (a == null || b == null || c == null || _niEnds[i] == null || !MeshPick.LowestOf(_niEnds[i], out y)) continue;
                float gap = _niGap[i] = y - NiFloor(g, c.position), near = gap <= 0f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f * u, 0.14f * u, gap)); float want = gap * near;
                if (i < 2)
                {
                    if (_debug.Value && !_niSleeps && Time.time > _niLegLog) { if (i == 1) _niLegLog = Time.time + 0.25f; Log.LogInfo($"[Rest] {(i == 0 ? "left" : "right")} leg {open:0.00} free, she is up by {up / u:0.000}, sole {gap / u:0.000}, put right by {_niFix[i] / u:0.000}, seat {_niSeatGap / u:0.000}"); }
                }
                _niFix[i] = Mathf.SmoothDamp(_niFix[i], want, ref _niFixV[i], 0.05f); if (Mathf.Abs(_niFix[i]) < 1e-4f * u) continue;
                NiBend(a, b, c, c.position + Vector3.down * _niFix[i] * _niAll);
            }
        }

        /// <summary>Bends a limb in its own plane so that its end gets to that point; the end keeps its direction.</summary>
        private static void NiBend(Transform a, Transform b, Transform c, Vector3 to)
        {
            Vector3 d = to - a.position, old = (c.position - a.position).normalized; float p = (b.position - a.position).magnitude, q = (c.position - b.position).magnitude; if (p < 1e-4f || q < 1e-4f || d.sqrMagnitude < 1e-6f) return;
            Quaternion keep = c.rotation; Vector3 dir = d.normalized, out0 = Vector3.ProjectOnPlane(b.position - a.position, old); if (out0.magnitude < 0.01f * p) out0 = Vector3.up;   // (straight: it bends upwards)
            float len = Mathf.Clamp(d.magnitude, Mathf.Abs(p - q) + 0.01f * p, (p + q) * 0.9995f), cos = Mathf.Clamp((p * p + len * len - q * q) / (2f * p * len), -1f, 1f); Vector3 pole = Vector3.ProjectOnPlane(Quaternion.FromToRotation(old, dir) * out0, dir).normalized;
            Vector3 mid = a.position + dir * (p * cos) + pole * (p * Mathf.Sqrt(1f - cos * cos)), end = a.position + dir * len;
            a.rotation = Quaternion.FromToRotation(b.position - a.position, mid - a.position) * a.rotation; b.rotation = Quaternion.FromToRotation(c.position - b.position, end - b.position) * b.rotation; c.rotation = keep;
        }

        /// <summary>LateUpdate: she breathes, deeper asleep.</summary>
        private void NiPose()
        {
            var g = _baG; if (g is null || g == null || g.animator == null || !_baFree) return; NiGround(g); _niAmp = Mathf.MoveTowards(_niAmp, _niDeep, Time.deltaTime / 1.5f); if (_niAmp > 0f) NiBreathe(g); NbPose(g);
        }
        private void NiBreathe(Giantess g)
        {
            float a = _niSleeps ? Mathf.Sin(Mathf.Clamp01((Time.time - _niPhase) / (NiCycle * 0.95f)) * Mathf.PI) : 0.5f + 0.5f * Mathf.Sin(Time.time * 1.6f);
            var c = g.animator.GetBoneTransform(HumanBodyBones.Chest); if (c != null) c.rotation = Quaternion.AngleAxis(-2.2f * a * _niAmp, g.transform.right) * c.rotation; var n = g.animator.GetBoneTransform(HumanBodyBones.Neck); if (n != null) n.rotation = Quaternion.AngleAxis(1.8f * a * _niAmp, g.transform.right) * n.rotation;
        }

        /// <summary>A small z that rises from her head, sways, grows and fades.</summary>
        private IEnumerator NiZed(Transform head, float u, int size, float up = 0.16f)
        {
            var like = GameUI.Instance != null ? GameUI.Instance.targetItemPromptTextMesh : null; if (like == null || head == null) yield break; var o = new GameObject("HWC.Z"); var t = o.AddComponent<TextMeshPro>();
            t.font = like.font; t.text = size == 2 ? "Z" : "z"; t.alignment = TextAlignmentOptions.Center; t.fontSize = 10f; t.enableWordWrapping = false; t.color = new Color(1f, 1f, 1f, 0f); Vector3 from = head.position + Vector3.up * up * u; float sway = Random.Range(0f, 6f), high = (0.1f + 0.03f * size) * u;   // (font size 10: about a metre)
            try
            {
                for (float k = 0f; k < 1f && InLobbyNow && o != null; k += Time.deltaTime / 3.4f)
                {
                    var cam = Camera.main; if (cam != null) { Vector3 right = Vector3.Cross(Vector3.up, Flat(from - cam.transform.position)).normalized; o.transform.position = from + Vector3.up * 0.5f * u * k + right * (0.12f * k + 0.03f * Mathf.Sin(sway + 5f * k)) * u; Vector3 d = o.transform.position - cam.transform.position; if (d.sqrMagnitude > 1e-4f) o.transform.rotation = Quaternion.LookRotation(d); }
                    o.transform.localScale = Vector3.one * high * Mathf.Lerp(0.5f, 1.1f, k); t.color = new Color(1f, 1f, 1f, 0.85f * Mathf.Clamp01(k / 0.15f) * Mathf.Clamp01((1f - k) / 0.4f)); yield return null;
                }
            }
            finally { if (o != null) Destroy(o); }
        }
    }
}
