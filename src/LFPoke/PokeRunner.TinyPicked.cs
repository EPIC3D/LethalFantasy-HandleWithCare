using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>
    /// A twin picks small Akipo up, just as she does with you: her own pickup animation, Akipo standing in her palm where you would be,
    /// and the same animation backwards to put her down. The twin's lobby behaviour keeps running; only her fidgets wait.
    /// </summary>
    public partial class PokeRunner
    {
        private readonly int[] _vrPick = new int[2], _vrFoot = new int[2];   // how often with Solana, Selena: never twice the same in a row
        private const float PickHold = 11f, PickRise = 0.6f;   // seconds in her hand; from the ground into the palm
        private bool _rpOn, _rpIn, _rpGrab, _rpLet; private Giantess _rpG; private Coroutine _rpRun; private Vector3 _rpFrom; private float _rpAt, _rpRise, _rpWantAt = -1f;

        internal static bool TinyPickedBy(Giantess big) => Instance != null && Instance._rpOn && big != null && Instance._rpG == big;
        /// <summary>From the patch: her hand closes.</summary>
        internal static void TinyGrabbed() { if (Instance != null) Instance._rpGrab = true; }

        private bool TinyPickOk(Giantess big) => big != null && InLobbyNow && big.aiLogic != null && big.aiLogic.currentBehaviour is GiantessBehaviourLobbyTwinsIdle && big.aiLogic.nextBehaviourQueue.behaviour == null;

        private float _rpNext = -99f; private const float PickAgain = 300f;   // seconds until one of them wants to pick her up again
        private const float PickReach = 0.45f, PickWait = 3.5f;   // twin hip heights from her thigh, where her hand comes down; seconds after you put her down

        /// <summary>You put her down beside a twin's thigh: once nobody talks any more, the nearer one takes her. Not again for a good while.</summary>
        private void TinyPickWatch(Giantess g)
        {
            if (_rpWantAt < 0f || Time.time < _rpWantAt) return;
            if (_poKind != Potion.None) { _rpWantAt = Time.time + 3f; return; }   // (first what she drank)
            if (Time.time < _rpNext) { _rpWantAt = -1f; return; }
            bool talk = DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress;
            if (talk && Time.time < _rpWantAt + 15f) return;
            Giantess who = null; float best = PickReach; bool near = false;
            foreach (var x in AllGiantesses())
            {
                if (IsTwinGts(x) && x.animator != null) near |= ThighDistance(x, g.GetPosition()) < PickReach * HipUnit(x);
                if (!TwinFree(x) || FeetBusy(x) || !TinyPickOk(x)) continue;
                float d = ThighDistance(x, g.GetPosition()) / HipUnit(x); if (d < best && !TmWall(g.GetPosition(), new Vector3(x.GetPosition().x, g.GetPosition().y + 1f, x.GetPosition().z))) { best = d; who = x; }
            }
            if (who == null) { if (!near || Time.time > _rpWantAt + 30f) _rpWantAt = -1f; return; }
            TinyPickStart(who);
        }

        // ---- she goes there by herself
        private float _tcNext = -1f; private const float CuriousReach = 4f;   // twin hip heights
        /// <summary>From TinyActs: the twins are not far and she has nothing to do: she walks up to one of them, right where the hand can reach her.</summary>
        private bool TinyCurious(Giantess g, Camera cam, bool talk)
        {
            float now = Time.time; if (_tcNext < 0f) _tcNext = now + 20f;
            if (talk || TmBusy || OwnSeenTwins || now < _tcNext || now < _rpNext || _rpWantAt >= 0f || _tlKissAt >= 0f || InputTaken || _tmFollow && now - _siSince < 5f || Flat(cam.transform.position - g.GetPosition()).magnitude > 25f) return false;   // (following you: only while you stay)
            _tcNext = now + 15f; Vector3 at = g.GetPosition(); at.y = TmFloor(at, at.y + 0.3f); Giantess who = null; Vector3 spot = default; float best = float.MaxValue; int near = 0;
            foreach (var x in AllGiantesses())
            {
                if (TdAsleep(x) && now > _tdMeetNext && _toTill < 0f && Flat(x.GetPosition() - at).magnitude < CuriousReach * HipUnit(x)) { _tdMeetNext = now + 900f; OwnMeet(1f); Log.LogInfo("[Doze] small Akipo wants a look at the sleepers' feet"); return false; }
                if (!TwinFree(x) || FeetBusy(x) || !TinyPickOk(x)) continue;
                float u = HipUnit(x); if (Flat(x.GetPosition() - at).magnitude > CuriousReach * u) continue; near++;
                Vector3 mid = Vector3.zero; int n = 0;
                foreach (var b in new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg }) { var t = x.animator.GetBoneTransform(b); if (t != null) { mid += t.position; n++; } }
                if (n == 0) continue; mid /= n;
                for (int i = 0; i < 16; i++)
                    foreach (float r in new[] { 0.35f, 0.5f, 0.65f })
                    {
                        Vector3 p = mid + Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward * (r * u); p.y = TmFloor(p, at.y + 1f);
                        float far = Flat(p - at).magnitude, thigh = ThighDistance(x, p) / u; if (thigh > PickReach * 0.85f || thigh < 0.2f || far >= best || Mathf.Abs(p.y - at.y) > 1.5f || TmWall(p, new Vector3(mid.x, p.y + 1f, mid.z))) continue;
                        Vector3 q = p; TmAround(g, ref q, 1f); if ((q - p).magnitude > 0.05f || !TmClear(g, p + Flat(p - mid).normalized * 0.8f, p)) continue;   // room to stand there
                        best = far; who = x; spot = p;
                    }
            }
            var way = new List<Vector3>();
            if (who != null && !TmClear(g, at, spot))
            {
                string why = "too far"; bool ok = best < WalkMax && WalkPlan(g, spot, false, out var o, out why) && (way = o.legs.SelectMany(l => l.pts).Where(q => Flat(q - at).magnitude > 0.4f && Flat(q - spot).magnitude > 0.5f).ToList()).Count > 0;
                Vector3 last = at; if (ok) foreach (var q in way.Append(spot)) { Vector3 w = q; w.y = TmFloor(q, last.y + 1f); if (!TmClear(g, last, w)) { ok = false; why = $"blocked {Flat(w - at).magnitude:0.0} m on"; break; } last = w; }
                if (!ok) { if (_debug.Value) Log.LogInfo($"[Tiny] curious about {who.dialogue.character}, {best:0.0} m, but no way there: {why}"); return false; }
            }
            if (who == null) { if (_debug.Value) Log.LogInfo(near > 0 ? "[Tiny] curious, but no place to stand by the twins" : "[Tiny] curious, but no free twin near"); return false; }
            way.Add(spot);
            Log.LogInfo($"[Tiny] curious: she walks up to {who.dialogue.character}, {best:0.0} m, {way.Count - 1} corners"); _tcNext = now + 300f; _tgIdle = false;
            _tlRun = StartCoroutine(TinyCuriousRun(g, who, way)); return true;
        }

        private IEnumerator TinyCuriousRun(Giantess g, Giantess big, List<Vector3> way)
        {
            yield return null;
            var head = big.animator.GetBoneTransform(HumanBodyBones.Head); TinyLookAt(head); TinySmile(ExpressionEnum.NeutralAlt, ExpressionEnum.MouthO, 6f);
            bool On() => g != null && big != null && TwinFree(big) && !_tmCome && TmFree() && _poKind == Potion.None;   // (a bottle first)
            int leg = 0; Vector3 spot = way[way.Count - 1]; _tmFace = Flat(big.GetPosition() - spot).normalized; _tmStop = 0.15f; _tmGoal = way[0]; _tmThrough = way.Count > 1; yield return null; yield return null;
            for (float t = 0f; t < 60f && On() && (_tmGoing || TmBusy); t += Time.deltaTime)
            {
                if (leg < way.Count - 1 && CornerDone(g, way, leg, 1f)) { _tmGoal = way[++leg]; _tmThrough = leg < way.Count - 1; _tmPick = 0f; }   // on to the next corner without stopping
                yield return null;
            }
            _tmThrough = false; _tmGoal = null; _tmStop = -1f;
            for (float t = 0f; t < 1.5f && TmBusy; t += Time.deltaTime) yield return null;
            _tmArrived = false;
            // she stands there and looks up; the twin notices
            for (float t = 0f; t < 20f && On() && !TmBusy; t += Time.deltaTime)
            {
                bool talk = DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress;
                if (t > 1.5f && !talk && !FeetBusy(big) && TinyPickOk(big))
                {
                    if (ThighDistance(big, g.GetPosition()) > PickReach * HipUnit(big)) { Log.LogInfo("[Tiny] didn't get close enough to her"); break; }
                    TinyLookAt(null); _tlRun = null; TinyPickStart(big); yield break;
                }
                yield return null;
            }
            TinyLookAt(null); _tlRun = null;
        }

        private void TinyPickStart(Giantess big)
        {
            var g = TinyG;
            if (_rpOn || g == null || TinyInArms || _tinyBusy || _twAt > 0f || PuttingDown || IsClimbing() || !TinyPickOk(big)) return;
            string idle = big.gtsBehLobbyTwinsIdleScript.idleAnimation;
            if (!big.animator.HasState(0, Animator.StringToHash(idle + " Grab Intro")) || big.gtsBehGrabPlayerBackgroundScript == null || big.gtsBehGrabPlayerBackgroundScript.playerGrabAnimationTransform.playerTransform == null) { Log.LogInfo("[Tiny] she can't pick her up: no animation"); return; }
            _rpNext = Time.time + PickAgain; _rpWantAt = -1f; _rpOn = true; _rpIn = _rpGrab = _rpLet = false; _rpG = big;
            TmHalt(); NoteBeforeGrab(big);
            // standing, before she ducks: her ankles and toes above her soles, in whatever she wears
            float under = float.IsNaN(_tnFloor) ? AttachToGroundBase.GetGroundPosition(g.GetPosition()).y : _tnFloor, sole = TinyFootMid(g, out var mid) ? mid.y - under : -1f; var toe = ToesOf(g, true);
            _rpSole = sole > 0.03f && sole < 0.2f ? sole : 0.08f; _rpToe = toe != null ? Mathf.Clamp(toe.position.y - under, 0f, _rpSole) : 0.02f;
            _rpRun = StartCoroutine(TinyPickRun(g, big, idle));
        }

        private IEnumerator TinyPickRun(Giantess g, Giantess big, string idle)
        {
            yield return null;
            var an = big.animator; string intro = idle + " Grab Intro", hold = idle + " Grab Loop", cheeky = idle + " Grab Cheeky"; int hash = Animator.StringToHash(intro);
            bool red = big.dialogue.character == CharacterType.RedTwin; var ch = big.dialogue.character;
            Found("twinpick"); Log.LogInfo($"[Tiny] {ch} picks her up");
            int round = _vrPick[red ? 0 : 1]++; bool first = round == 0; round %= 3;
            TinyHushSay(ch, red ? round == 0 ? One("REDTWIN_DIALOGUE_HOUSE_ARRIVE_REPEAT_1_1", DialogueExpression.Happy)         // You are so tiny again! I simply can't get over how adorable you are
                                : round == 1 ? One("REDTWIN_DIALOGUE_HOUSE_ARRIVE_REPEAT_2_2", DialogueExpression.Smug)          // Hehe, I bet you love getting smaller~
                                             : One("REDTWIN_DIALOGUE_HOUSE_IDLE_7_1", DialogueExpression.Happy)                  // You shrank so tiny! I still can't believe it
                                : round == 0 ? One("BLUETWIN_DIALOGUE_HOUSE_ARRIVE_REPEAT_3_2", DialogueExpression.Smug)         // Your stature is so minuscule now…
                                : round == 1 ? One("BLUETWIN_DIALOGUE_HOUSE_ARRIVE_REPEAT_4_1", DialogueExpression.Smug)         // You got shrunk and are bouncing around like a small little bug
                                             : One("BLUETWIN_DIALOGUE_HOUSE_ARRIVE_REPEAT_2_2", DialogueExpression.Smile));      // It looks so silly when you're so small. I can only imagine the view is bizarre
            TinySmile(first ? ExpressionEnum.Shock : ExpressionEnum.EmbarrasedMin, ExpressionEnum.MouthO, 6f);
            an.CrossFadeInFixedTime(hash, 0.35f, 0);
            float n = 0f, grabbed = -1f; bool ducked = false;
            for (float t = 0f; t < 12f; t += Time.deltaTime)
            {
                if (!TinyPickOk(big) || !IsTiny(g)) { TinyPickEnd(false); yield break; }
                HoldFidgets(big);
                if (!ducked && t > 0.7f) { ducked = true; StartCoroutine(TinyDuckRun(g)); }
                var st = an.GetCurrentAnimatorStateInfo(0); bool now = st.shortNameHash == hash; if (now) n = st.normalizedTime;
                if (grabbed < 0f && now && (_rpGrab || n > 0.6f)) { grabbed = n; TinyPickTake(g, big); }
                if (now && n > 0.9f || t > 2f && !now) break;
                yield return null;
            }
            if (!_rpIn) { grabbed = 0.45f; TinyPickTake(g, big); }
            an.CrossFadeInFixedTime(Animator.StringToHash(hold), 0.4f, 0);
            // up there
            int step = 0; _rdUpAt = Time.time + 1.7f; bool again = false; Vector3 spot0 = _rpSpot, spot1 = _rpSpot, up0 = _rpUp, up1 = _rpUp;
            for (float t = 0f; t < PickHold && !_rpLet; t += Time.deltaTime)
            {
                if (!TinyPickOk(big) || !IsTiny(g)) { TinyPickEnd(false); yield break; }
                HoldFidgets(big);
                if (!again && t > 0.7f && _rpHand != null) { again = true; spot0 = _rpSpot; up0 = _rpUp; TinyPalmFind(big); spot1 = _rpSpot; up1 = _rpUp; }   // her hand has opened by now
                if (again && t < 1.8f) { float q = Mathf.SmoothStep(0f, 1f, (t - 0.7f) / 0.8f); _rpSpot = Vector3.Lerp(spot0, spot1, q); _rpUp = Vector3.Slerp(up0, up1, q); }
                if (step == 0 && t > 0.8f) { step = 1; TinyShake(1.6f, 2f); SayIdle(CharacterType.Akipo, One(round == 0 ? "AKIPO_DIALOGUE_TITLE_RANDOM_13_1" : round == 1 ? "AKIPO_DIALOGUE_RECOIL_START_REPEAT_8" : "AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_LOWTENSION_1", round == 0 ? DialogueExpression.Shocked : DialogueExpression.Embarrased), true); }      // Oh my goodness! / What's th… oh not again… / I'm okay, but I will admit you're making me a little embarrassed…
                if (step == 1 && t > 3f)
                {
                    step = 2; if (an.HasState(0, Animator.StringToHash(cheeky))) an.CrossFadeInFixedTime(Animator.StringToHash(cheeky), 0.3f, 0);
                    SayIdle(ch, red ? round == 0 ? One("REDTWIN_DIALOGUE_HOUSE_ARRIVE_REPEAT_1_2", DialogueExpression.Smug)      // I might just even blow you a big ol' kiss~
                                    : round == 1 ? One("REDTWIN_DIALOGUE_HOUSE_ARRIVE_2_3", DialogueExpression.Smug)             // Somehow, I think that makes you even cuter~
                                                 : One("REDTWIN_DIALOGUE_HOUSE_IDLE_1", DialogueExpression.Smug)                 // Running around so tiny. You look good enough to eat
                                    : round == 0 ? One("BLUETWIN_DIALOGUE_HOUSE_IDLE_6_1", DialogueExpression.Smile)             // You are so small… I wonder if I could even feel you on my skin
                                    : round == 1 ? One("BLUETWIN_DIALOGUE_HOUSE_ARRIVE_REPEAT_4_2", DialogueExpression.Smile)    // But you are a lot cuter than any of the fleas or mites that I've seen
                                                 : One("BLUETWIN_DIALOGUE_HOUSE_IDLE_2", DialogueExpression.Neutral), true);     // This magic is wild… I had no idea you could get so small
                    TinySmile(ExpressionEnum.EmbarrasedMax, ExpressionEnum.MouthSmile, 5f);
                }
                if (step == 2 && t > 7.5f) { step = 3; TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 5f); TinyNodYes(1.4f); SayIdle(CharacterType.Akipo, One(round == 1 ? "AKIPO_DIALOGUE_QUESTION_WHEREVILLAGES_A_2" : "AKIPO_DIALOGUE_TITLE_RANDOM_24", DialogueExpression.Happy), round != 2); }   // I never grow tired of this view / You'd be amazed how far you can see when you're so high above the world
                yield return null;
            }
            // and down again: the same way back
            an.CrossFade(hash, 0.15f, 0, 0.88f);
            yield return new WaitForSeconds(0.4f);
            if (!TinyPickOk(big) || !IsTiny(g)) { TinyPickEnd(false); yield break; }
            var s2 = an.GetCurrentAnimatorStateInfo(0); float len = s2.shortNameHash == hash ? Mathf.Clamp(s2.length, 2f, 6f) : 3.5f, k = s2.shortNameHash == hash ? Mathf.Min(0.98f, s2.normalizedTime) : 0.88f, off = Mathf.Clamp(grabbed, 0.1f, 0.85f);
            Log.LogInfo($"[Tiny] {ch} puts her down: from {k:0.00}, off her hand at {off:0.00}, {len:0.0} s long");
            while (k > 0f)
            {
                if (!TinyPickOk(big) || !IsTiny(g)) { TinyPickEnd(false); yield break; }
                HoldFidgets(big);
                k = Mathf.Max(0f, k - Time.deltaTime / len); an.Play(hash, 0, k);
                _rpDown = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(off + 0.16f, off, k));
                if (_rpIn && k <= off) { yield return new WaitForEndOfFrame(); TinyPickRelease(); }
                yield return null;
            }
            TinyPickEnd(true);
        }

        private PlayableGraph _rdGraph; private float _rdUpAt;
        /// <summary>The big hand comes: she ducks, arms before her face (Mixamo "Ducking"), and straightens up only once she is safely up there.</summary>
        private IEnumerator TinyDuckRun(Giantess g)
        {
            const float Down = 0.9f, From = 0.15f; var clip = TinyClipOf("hwc_ducking"); if (clip == null || g == null || _rdGraph.IsValid()) yield break;
            _rdUpAt = float.MaxValue; FoursLimbs(g, true);
            _rdGraph = PlayableGraph.Create("HWC.Duck"); _rdGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var play = AnimationClipPlayable.Create(_rdGraph, clip); play.SetApplyFootIK(false); play.SetApplyPlayableIK(false); play.SetSpeed(0); play.SetTime(From);
            var o = AnimationPlayableOutput.Create(_rdGraph, "duck", g.animator); o.SetSourcePlayable(play); o.SetWeight(0f); _rdGraph.Play();
            Log.LogInfo("[Tiny] she ducks"); float k = From, w = 0f; bool up = false;
            while (g != null && IsTiny(g) && !TinyInArms && !_tinyBusy)
            {
                float dt = Time.deltaTime; HoldFidgets(g);
                if (!up && (Time.time >= _rdUpAt || !_rpOn)) { up = true; Log.LogInfo("[Tiny] she straightens up"); }
                k = Mathf.MoveTowards(k, up ? From : Down, dt * (up ? _rpOn ? 0.55f : 1.2f : 0.9f));
                w = Mathf.MoveTowards(w, up && k < From + 0.2f ? 0f : 1f, dt / 0.35f); if (up && w <= 0f) break;
                play.SetTime(k + (k >= Down ? 0.03f * Mathf.Sin(Time.time * 7f) : 0f)); o.SetWeight(Mathf.SmoothStep(0f, 1f, w));   // (down there she trembles a little)
                yield return null;
            }
            if (_rdGraph.IsValid()) _rdGraph.Destroy();
            if (g != null && IsTiny(g) && !_rpOn && !TinyInArms && !_tinyBusy) { FoursLimbs(g, false); TinyStance(g); _tsAt = Time.time + 1.5f; }
        }

        private float _rpDown;   // 0: on the palm, 1: on the ground below it (in shoes with thick soles the twin's hand stays well above the ground)
        private void TinyPickTake(Giantess g, Giantess big)
        {
            if (_rpIn) return;
            TinyPalmFind(big);
            Vector3 to = TinyPalmFeet(g, out float up);
            Log.LogInfo($"[Tiny] into her palm, from {Vector3.Distance(g.GetPosition(), to):0.0} m away; {(_rpLeft ? "left" : "right")} hand, palm up {up:0.00}, thigh {ThighDistance(big, to):0.0} m off");
            _rpRise = Mathf.Clamp(Vector3.Distance(g.GetPosition(), to) / 6f, PickRise, 1.3f);
            _rpFrom = g.GetPosition(); _rpAt = Time.time; _rpIn = true; _rpDown = 0f;
            FoursLimbs(g, true); TinyCloth(g, true);
        }

        // ---- her palm: the spot on its skin and the way it faces, kept on her hand bone
        private Transform _rpHand; private bool _rpLeft; private Vector3 _rpSpot, _rpUp; private float _rpLogAt;
        private void TinyPalmFind(Giantess big)
        {
            var an = big.animator; var grab = big.gtsBehGrabPlayerBackgroundScript.playerGrabAnimationTransform.playerTransform;
            Transform l = an.GetBoneTransform(HumanBodyBones.LeftHand), r = an.GetBoneTransform(HumanBodyBones.RightHand); if (l == null || r == null) { _rpHand = null; return; }
            _rpLeft = grab.IsChildOf(l) || !grab.IsChildOf(r) && (l.position - grab.position).sqrMagnitude < (r.position - grab.position).sqrMagnitude;
            _rpHand = _rpLeft ? l : r;
            Transform mid = an.GetBoneTransform(_rpLeft ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal), index = an.GetBoneTransform(_rpLeft ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal),
                little = an.GetBoneTransform(_rpLeft ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal) ?? an.GetBoneTransform(_rpLeft ? HumanBodyBones.LeftRingProximal : HumanBodyBones.RightRingProximal);
            if (mid == null || index == null || little == null) { _rpHand = null; return; }
            Vector3 along = mid.position - _rpHand.position, face = Vector3.Cross(index.position - little.position, along.normalized).normalized * (_rpLeft ? 1f : -1f);
            float len = along.magnitude; Vector3 c = _rpHand.position + along * 0.75f, p = c + face * 0.2f * len;
            bool skin = false;
            foreach (float along2 in new[] { 0.75f, 0.6f, 0.9f })
            {   // (her fingers may bend over the middle of the palm)
                Vector3 o = _rpHand.position + along * along2;
                if (MeshPick.Pick(big, new Ray(o + face * 0.9f * len, -face), out var hit) && (hit.point - o).magnitude < 0.6f * len) { p = hit.point; skin = true; break; }
            }
            if (_debug.Value) Log.LogInfo($"[Tiny] her palm: {(skin ? "on its skin" : "skin not found, by the bones")}, {Vector3.Dot(p - _rpHand.position, face):0.00} m above the hand bones, hand {len:0.00} m");
            _rpSpot = _rpHand.InverseTransformPoint(p); _rpUp = _rpHand.InverseTransformDirection(face);
        }

        /// <summary>Where her soles are: on the palm while it faces up; gripped round the waist while it doesn't; never in the ground.</summary>
        private Vector3 TinyPalmFeet(Giantess g, out float up)
        {
            up = 0f; if (_rpHand == null) return g.GetPosition();
            Vector3 p = _rpHand.TransformPoint(_rpSpot), face = _rpHand.TransformDirection(_rpUp); up = face.y;
            p.y -= HipUnit(g) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, 0.6f, up)));
            p.y = Mathf.Max(p.y, AttachToGroundBase.GetGroundPosition(p).y);
            return p;
        }

        /// <summary>How far (seen from above) from her nearer thigh.</summary>
        private static float ThighDistance(Giantess x, Vector3 p)
        {
            float best = float.MaxValue; var an = x.animator;
            foreach (bool left in new[] { true, false })
            {
                var a = an.GetBoneTransform(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg); var b = an.GetBoneTransform(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg); if (a == null || b == null) continue;
                Vector3 d = Flat(b.position - a.position), q = Flat(p - a.position); float k = d.sqrMagnitude > 1e-8f ? Mathf.Clamp(Vector3.Dot(q, d) / d.sqrMagnitude, 0f, 0.7f) : 0f;   // (not the knee: her foot may be right below it)
                best = Mathf.Min(best, (q - d * k).magnitude);
            }
            return best;
        }

        /// <summary>Off the palm: onto the ground right below.</summary>
        private void TinyPickRelease()
        {
            if (!_rpIn) return;
            _rpIn = false; var g = TinyG; if (g == null) return;
            Vector3 p = _rpG != null && _rpHand != null ? TinyPalmFeet(g, out _) : g.GetPosition();
            float ground = AttachToGroundBase.GetGroundPosition(p).y; _tnFloor = TinyFloorAt(p, ground + 0.5f, ground); p.y = float.IsNaN(_tnFloor) ? ground : _tnFloor;
            g.SetPosition(p);
            TinyCloth(g, false); FoursLimbs(g, false); TinyStance(g); _tsAt = Time.time + 1.5f; _tnBodyAt = 0f;
            Log.LogInfo($"[Tiny] on her own feet again, ground {p.y:0.00}, she at {g.GetPosition().y:0.00}");
        }

        /// <summary>Over, or cut short (someone called the twin for something else: then the twin is left alone).</summary>
        private void TinyPickEnd(bool twinToo)
        {
            if (!_rpOn) return;
            if (_rpRun != null) StopCoroutine(_rpRun); _rpRun = null;
            try { TinyPickRelease(); } catch (System.Exception e) { Log.LogWarning("[Tiny] release: " + e.Message); }
            var big = _rpG; _rpOn = _rpLet = _rpGrab = false; _rpG = null;
            if (twinToo) { TinyReply(big != null && _vrPick[big.dialogue.character == CharacterType.RedTwin ? 0 : 1] % 3 == 2 ? "hwc_happy_hand" : "hwc_sigh", 1.2f, false); OwnMeet(7f); }   // phew
            if (!twinToo) { _rpNext = Mathf.Min(_rpNext, Time.time + 60f); Log.LogInfo("[Tiny] the pickup was cut short"); }
            if (TinyPickOk(big)) try { PutDownFree(big); } catch (System.Exception e) { Log.LogWarning("[Tiny] twin: " + e.Message); }
        }

        private float _rpSole, _rpToe;
        /// <summary>The lowest spot of her soles: under a heel or, on tiptoe, under the toes.</summary>
        private float TinySoleY(Giantess g)
        {
            float y = float.MaxValue;
            foreach (bool left in new[] { true, false })
            {
                var f = g.animator.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot); var t = ToesOf(g, left);
                if (f != null) y = Mathf.Min(y, f.position.y - _rpSole); if (t != null) y = Mathf.Min(y, t.position.y - _rpToe);
            }
            return y;
        }
        /// <summary>Between her ankles; as high as the lower one.</summary>
        private static bool TinyFootMid(Giantess g, out Vector3 mid)
        {
            Transform l = g.animator.GetBoneTransform(HumanBodyBones.LeftFoot), r = g.animator.GetBoneTransform(HumanBodyBones.RightFoot); mid = default;
            if (l == null || r == null) return false;
            mid = (l.position + r.position) * 0.5f; mid.y = Mathf.Min(l.position.y, r.position.y); return true;
        }

        /// <summary>From the patch: in the palm her feet let go of the ground. (Standing, the game nails them to their last footing in the world
        /// and pulls her hips down after them.)</summary>
        internal static bool TinyFeetFree(Giantess g)
        {
            var me = Instance; if (me == null || !me._rpIn && !me.TmBusy && !me._tkClose && !me._rdGraph.IsValid() || TinyInArms || g == null || g != TinyG) return false;
            var an = g.animator;
            foreach (var goal in new[] { AvatarIKGoal.LeftFoot, AvatarIKGoal.RightFoot, AvatarIKGoal.LeftHand, AvatarIKGoal.RightHand }) { an.SetIKPositionWeight(goal, 0f); an.SetIKRotationWeight(goal, 0f); }
            an.SetIKHintPositionWeight(AvatarIKHint.LeftKnee, 0f); an.SetIKHintPositionWeight(AvatarIKHint.RightKnee, 0f);
            if (g.giantessIK != null) g.giantessIK.transform.localPosition = me.TmBody(g);
            return true;
        }

        /// <summary>Right before rendering: her soles on the palm, facing the twin.</summary>
        private void PlacePicked()
        {
            var g = TinyG; if (!_rpIn || g is null || g == null || _rpG == null) return;
            if (_rpHand == null) return;
            float w = Mathf.SmoothStep(0f, 1f, (Time.time - _rpAt) / _rpRise);
            Vector3 feet = TinyPalmFeet(g, out float up);
            if (_rpDown > 0f) { float gy = AttachToGroundBase.GetGroundPosition(feet).y, fl = TinyFloorAt(feet, gy + 0.5f, gy); feet.y = Mathf.Lerp(feet.y, float.IsNaN(fl) ? gy : fl, _rpDown); }
            Vector3 to = Vector3.Lerp(_rpFrom, feet, w);
            var head = _rpG.animator.GetBoneTransform(HumanBodyBones.Head); Vector3 f = head != null ? Flat(head.position - feet) : Flat(_rpG.transform.position - feet);
            Quaternion rot = f.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(f) : g.transform.rotation;
            g.transform.SetPositionAndRotation(to, Quaternion.Slerp(g.transform.rotation, rot, w));
            if (TinyFootMid(g, out var mid)) { mid.y = TinySoleY(g); g.transform.position += to - mid; }   // by her real feet, not by her root
            if (_debug.Value && Time.time >= _rpLogAt)
            {
                _rpLogAt = Time.time + 1f; TinyFootMid(g, out mid); float y0 = AttachToGroundBase.GetGroundPosition(feet).y; var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips);
                Log.LogInfo($"[Tiny] in her hand: palm up {up:0.00}; above the ground: hand {_rpHand.position.y - y0:0.00}, palm {feet.y - y0:0.00}, ankles {mid.y - y0:0.00}, soles {TinySoleY(g) - y0:0.00}, hips {(hips != null ? hips.position.y - y0 : 0f):0.00}; ankles beside the palm {Flat(mid - feet).magnitude:0.00}");
            }
        }

        /// <summary>It is her they stare at, not you: while they talk about her, at her hand on the foot, and most of the time when she is near.</summary>
        private bool TwinSees(Giantess big)
        {
            if (_tinyBusy || TdAsleep(big)) return false;
            if (_tfOn && _tfG == big) return true;
            if (Flat(big.GetPosition() - TinyG.GetPosition()).magnitude > 2f * HipUnit(big)) return false;
            return Time.time < _tlSeen || !TinyInArms && Mathf.Repeat(Time.time + (big.dialogue.character == CharacterType.RedTwin ? 0f : 5f), 13f) < 9f;
        }

        /// <summary>For the gaze patch: the twin watches her.</summary>
        internal static bool TwinLook(Giantess big, out Vector3 at)
        {
            at = default; if (TinyG is null || TinyG == null || TinyG.animator == null || big == null || !(TinyPickedBy(big) || Instance != null && Instance.TwinSees(big))) return false;
            var h = big.animator.GetBoneTransform(HumanBodyBones.Head); var a = TinyG.animator.GetBoneTransform(HumanBodyBones.Head); if (h == null || a == null) return false;
            at = h.position + (a.position - h.position).normalized * 15f; return true;   // (far along the line: parallel eyes)
        }
    }
}
