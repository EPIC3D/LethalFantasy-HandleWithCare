using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Big Akipo full of energy (Brisk from a barrel): she hops about by herself with the jump stomp of the missions (animator state "JumpAttack"), out of joy, wherever you are: a few jumps, a short rest, and on. By the bottles in the barrel: one: on the spot ("JumpAttack"); two: also the big jump, which takes her somewhere else ("JumpAttack Big"): anywhere, towards you,
    /// or onto a house, which doesn't stand it (setting DestroyWhenGrown; it grows back). Three: and at the end jump after jump without a rest between, higher each time, the last with a great crash ("JumpAttack_Infinite1/2"). Grown by the stone or following you at your word: on the spot. Prefix `_js`.
    /// </summary>
    public partial class PokeRunner
    {
        private static Giantess _jsG; private float _jsNext, _jsFor, _jsSay; private int _jsSaid; private DestructibleParent _jsHouse; private bool _jsToYou; private string _jsWhy;
        private const float JsUnder = 0.1f, JsHop = 2.2f, JsOnto = 2.6f, JsHome = 6f, JsTurn = 8f;   // hip heights: so near the middle of her sole you are under it; so far she gets in one hop; onto a house; so far from her place she turns back; degrees: more than that and she turns on her feet first
        private const float JsOff = 0.42f, JsDown = 0.95f, JsLen = 1.667f;   // of the clip (s; measured from its foot curves): off the ground, down again, its length
        private const float JbOff = 0.66f, JbDown = 1.08f, JbLen = 3.333f, JbBack = 2.25f, JbFoot = 0.35f;   // the big one: the same; the left foot goes back; so far in front it was (hip heights)
        private enum JsKind { Spot, Big, Bounce }
        private static string _jsAnim = "JumpAttack";

        private static readonly string[] JsSays = { "CRUCIBLE_WALK_2", "CRUCIBLE_WALK_17" };   // I'm so excited, look out little one! / Careful down there, I'm too excited to properly pay attention to you

        /// <summary>The game's own shock wave of a step would throw you from anywhere near: not while she hops, nor a moment after (the last step is still on its way). Only JsLands throws you, right under her sole.</summary>
        private static bool JsSteps(Giantess g) => g != null && _jsLight == g && (_jsG == g || Time.time < _jsLightTill);
        private static Giantess _jsLight; private static float _jsLightTill;

        /// <summary>How far (hip heights) you are from the middle line of her nearer sole, heel to toes; `off` = the way from it to you.</summary>
        private static float JsSole(Giantess g, Vector3 me, float u, out Vector3 off)
        {
            off = Flat(me - g.GetPosition()); float best = float.MaxValue;
            foreach (bool left in new[] { true, false })
            {
                var foot = g.animator.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot); var toes = g.animator.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes); if (foot == null) continue;
                Vector3 along = toes != null ? Flat(toes.position - foot.position) : Flat(g.transform.forward) * 0.15f * u, heel = foot.position - along * 0.2f; along *= 1.5f;
                float k = Mathf.Clamp01(Vector3.Dot(Flat(me - heel), along) / Mathf.Max(1e-4f, along.sqrMagnitude)); Vector3 o = Flat(me - heel - along * k); if (o.magnitude / u < best) { best = o.magnitude / u; off = o; }
            }
            return best;
        }

        private bool JsFree(Giantess g, PlayerDriver pl, float u)
        {
            if (!(_jsG is null) || GpOn || _itOn || _tinyWant || _blHeld || HangingNow || pl.footGrabbed || !InLobbyNow || g.aiLogic == null || g.aiLogic.nextBehaviourQueue.behaviour != null || !RoamNoAllowed(g) || Fidgeting(g) || OnHer(g, pl.transform.position, u)) return false;
            return BdIdle(g) || StoneGrows(g) && IsGrown(g) && !IsGrowing(g) && !_shrinking && _trG is null && _baG is null && !HhBusy && !HhOn && !_sgEnd && !Crawling.Contains(g) && g.aiLogic.currentBehaviour is GiantessBehaviourStandIdle;
        }

        /// <summary>From BdTick.</summary>
        private void JsTick(Giantess g, PlayerDriver pl, float u, float now)
        {
            if (now >= _bdBrisk) return; if (_jsFor != _bdBrisk) { _jsFor = _bdBrisk; _jsNext = now + 3.5f; _jsSay = 0f; }   // (a new potion)
            if (now < _jsNext) return; _jsNext = now + 0.5f; if (!JsFree(g, pl, u)) return;
            _jsNext = now + 999f; StartCoroutine(JsRun(g, JsPlan(Mathf.Clamp(Much(Potion.Brisk), 1, 3))));
        }

        /// <summary>Does the game have the foot curves of that animation? (It throws when asked for one it doesn't know.)</summary>
        private static bool JsKnown(GiantessIK ik, string id) { try { return ik.cache.GetAnimation(id) != null; } catch { return false; } }

        /// <summary>What she does in one go, by the bottles.</summary>
        private static List<JsKind> JsPlan(int bottles)
        {
            var p = new List<JsKind>(); if (bottles <= 1) { for (int i = Random.Range(3, 5); i > 0; i--) p.Add(JsKind.Spot); return p; }
            for (int i = 0; i < 2; i++) { p.Add(JsKind.Spot); p.Add(JsKind.Big); if (bottles == 2 && Random.value < 0.4f) p.Add(JsKind.Big); }
            if (bottles > 2) p.Add(JsKind.Bounce); return p;   // (the last one shakes everything)
        }

        /// <summary>A house she could jump onto: whole, not too far, and neither you nor a twin at it.</summary>
        private DestructibleParent JsFindHouse(Giantess g, float u)
        {
            Vector3 me = PlayerDriver.GetPlayerPosition(); var seen = new HashSet<DestructibleParent>(); DestructibleParent best = null; float score = float.MaxValue;
            foreach (var c in Physics.OverlapSphere(g.GetPosition(), 4.5f * u, ~0, QueryTriggerInteraction.Ignore))
            {
                var d = c.GetComponentInParent<DestructibleParent>(); if (d == null || !seen.Add(d) || !JsHouseOk(d, me, u, out var at)) continue;
                if (Flat(at - g.GetPosition()).magnitude < 0.3f * u) continue; float s = Flat(at - g.GetPosition()).magnitude * Random.Range(0.6f, 1.4f); if (s < score) { score = s; best = d; }
            }
            return best;
        }
        private bool JsHouseOk(DestructibleParent d, Vector3 me, float u, out Vector3 at)
        {
            at = default; if (d == null || d.undestructible || d.GetComponentInParent<HouseBuildingData>() == null || !StompBounds(d, out var b) || b.size.y > 1.6f * u) return false;
            at = b.center; float r = Mathf.Max(b.extents.x, b.extents.z); return Flat(me - at).magnitude > r + 0.4f * u;
        }

        /// <summary>Where the next hop goes: onto her house, towards it, or anywhere there is room. False: on the spot.</summary>
        private bool JsWhere(Giantess g, float u, out Vector3 to, out DestructibleParent onto)
        {
            onto = null; Vector3 at = g.GetPosition(), ahead = Flat(g.transform.forward).normalized; to = at; if (StoneGrows(g) || _followG == g) return false;
            Vector3? aim = null;
            if (_destroyWhenGrown && _jsHouse != null)
            {
                if (!JsHouseOk(_jsHouse, PlayerDriver.GetPlayerPosition(), u, out var h)) _jsHouse = null;
                else
                {
                    Vector3 way = Flat(h - at); float far = way.magnitude / u;
                    if (far <= JsOnto && far > 0.2f)
                    {
                        if (DaRoom(g, at, way.normalized, Mathf.Max(0.05f, (far - 0.19f) / 1.36f), true, out string why)) { onto = _jsHouse; to = at + way; to.y = WalkHeight(g, to); _jsHouse = null; return true; }
                        if (_debug.Value) Log.LogInfo("[Jump] not onto that house: " + why); _jsHouse = null;
                    }
                    else aim = way.normalized;
                }
            }
            if (aim == null && _jsToYou)
            {   // (up to you, never on you: DaRoom keeps you out of her way)
                Vector3 you = Flat(PlayerDriver.GetPlayerPosition() - at); if (you.magnitude > 1.3f * u) aim = you.normalized; else _jsToYou = false;
            }
            if (aim == null && _walkHome.TryGetValue(g, out var home) && Flat(home.pos - at).magnitude > JsHome * u) aim = Flat(home.pos - at).normalized;
            Vector3 first = aim ?? Quaternion.Euler(0f, Random.Range(-110f, 110f), 0f) * ahead;
            foreach (float much in new[] { 1f, 0.75f, 0.5f, 0.35f }) foreach (float a in new[] { 0f, 35f, -35f, 75f, -75f, 120f, -120f, 180f })
            {
                Vector3 d = Quaternion.Euler(0f, a, 0f) * first; float len = JsHop * much; if (!DaRoom(g, at, d, (len - 0.19f) / 1.36f, false, out _jsWhy)) continue;
                to = at + d * len * u; to.y = WalkHeight(g, to); return true;
            }
            return false;
        }

        private IEnumerator JsRun(Giantess g, List<JsKind> plan)
        {
            var anim = g.animator; var ik = g.giantessIK; var beh = g.aiLogic.currentBehaviour as GiantessBehaviourStandIdle; int jump = Animator.StringToHash("JumpAttack"), jumpBig = Animator.StringToHash("JumpAttack Big"), bounce1 = Animator.StringToHash("JumpAttack_Infinite1"), bounce2 = Animator.StringToHash("JumpAttack_Infinite2"), idle = Animator.StringToHash("Idle");
            if (anim == null || ik == null || ik.leftFootIK == null || ik.rightFootIK == null || beh == null || !anim.HasState(0, jump)) { Log.LogInfo("[Jump] this animator has no jump"); yield break; }
            if (!anim.HasState(0, jumpBig)) plan.RemoveAll(k => k == JsKind.Big); if (!anim.HasState(0, bounce1) || !anim.HasState(0, bounce2)) plan.RemoveAll(k => k == JsKind.Bounce); if (plan.Count == 0) plan.Add(JsKind.Spot); const int bounces = 3;
            _jsG = _jsLight = g; Crawling.Add(g); CrawlSpot[g] = g.GetPosition(); beh.interruptTime = Time.time + 9999f; var feet = SnapFeet(g); int done = 0, moved = 0; float u = HipUnit(g); if (!StoneGrows(g)) WalkRemember(g);
            bool roams = plan.Contains(JsKind.Big) && !StoneGrows(g); _jsHouse = _destroyWhenGrown && roams && Random.value < 0.6f ? JsFindHouse(g, u) : null;
            _jsToYou = _jsHouse == null && roams && Random.value < 0.5f && Flat(PlayerDriver.GetPlayerPosition() - g.GetPosition()).magnitude < 15f * u;
            Log.LogInfo($"[Jump] full of energy: {string.Join(", ", plan)}{(_jsHouse != null ? ", to a house" : _jsToYou ? ", towards you" : "")}, you are {Flat(PlayerDriver.GetPlayerPosition() - g.GetPosition()).magnitude / u:0.0} hip heights away"); TripSoundReady(g); BdFace(ExpressionEnum.Happy, ExpressionEnum.MouthA, 4f * plan.Count);
            if (Time.time > _jsSay && !(DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress)) { _jsSay = Time.time + 35f; SayIdle(CharacterType.Akipo, BdL((JsSays[_jsSaid++ % JsSays.Length], DialogueExpression.Happy)), true); }
            bool On() => g != null && InLobbyNow && g.aiLogic != null && g.aiLogic.currentBehaviour == beh && !GpOn && !_shrinking && !IsGrowing(g);
            bool Called() => g.aiLogic.nextBehaviourQueue.behaviour != null || _tinyWant || _bdKind != Potion.None || Time.time >= _bdBrisk || !RoamNoAllowed(g);   // (something else wants her)
            for (int n = 0; n < plan.Count && On(); n++)
            {
                if (n > 0 && Called()) break;
                JsKind kind = plan[n]; Vector3 from = g.GetPosition(), to = from, way = Vector3.zero; Quaternion rot0 = g.GetRotation(), rot = rot0; DestructibleParent onto = null; bool goes = kind == JsKind.Big && JsWhere(g, u, out to, out onto);
                if (kind == JsKind.Big && !goes && roams && _destroyWhenGrown) { _jsHouse = JsFindHouse(g, u); if (_jsHouse != null) goes = JsWhere(g, u, out to, out onto); }   // (houses all around: then onto one of them)
                if (kind == JsKind.Big && !goes) Log.LogInfo("[Jump] no room for the big one: " + _jsWhy); if (kind == JsKind.Big && !goes) kind = JsKind.Spot;   // (no room for the big one)
                if (goes) { way = Flat(to - from); rot = Quaternion.LookRotation(way.normalized); }
                if (goes && Quaternion.Angle(rot0, rot) > JsTurn)
                {   // first she turns that way on her feet, as the game turns her; only then she jumps
                    var round = TurnOnFeet(g, rot); while (round.MoveNext()) yield return round.Current;
                    if (g == null || g.aiLogic == null || !(g.aiLogic.currentBehaviour is GiantessBehaviourStandIdle now1)) break; beh = now1; if (!On()) break;
                    beh.interruptTime = Time.time + 9999f; from = g.GetPosition(); rot0 = g.GetRotation(); way = Flat(to - from);
                    // (meanwhile you may have walked into her way)
                    if (onto != null && !JsHouseOk(onto, PlayerDriver.GetPlayerPosition(), u, out _) || !DaRoom(g, from, way.normalized, Mathf.Max(0.05f, (way.magnitude / u - 0.19f) / 1.36f), onto != null, out string why)) { Log.LogInfo("[Jump] no room there any more: on the spot"); goes = false; kind = JsKind.Spot; onto = null; to = from; way = Vector3.zero; rot = rot0; }
                }
                if (goes) moved++;
                bool big = kind == JsKind.Big, bounce = kind == JsKind.Bounce; int start = big ? jumpBig : bounce ? bounce1 : jump, left = bounce ? bounces : 1; float off = big ? JbOff : JsOff, land = big ? JbDown : JsDown, len = big ? JbLen : JsLen;
                _jsAnim = bounce ? null : big && JsKnown(ik, "JumpAttack Big") ? "JumpAttack Big" : "JumpAttack";
                // her feet come down where she will stand, as she stands now; after the big one the left foot is in front until she gets up
                float sc = g.scale; Vector3 W(Vector3 l) => to + rot * (l * sc); Vector3 leftHome = default;
                foreach (var f in new GiantessLimbIK[] { ik.leftFootIK, ik.rightFootIK })
                {
                    bool l = f == ik.leftFootIK; if (feet.ok) { f.nextGroundedPosition = W(l ? feet.lp : feet.rp); f.nextGroundedRotation = rot * (l ? feet.lpr : feet.rpr); } else { f.nextGroundedPosition = f.lastGroundedPosition + (to - from); f.nextGroundedRotation = f.lastGroundedRotation; }
                    if (l) { leftHome = f.nextGroundedPosition; if (big) f.nextGroundedPosition += rot * Vector3.forward * (JbFoot * u); }
                    f.nextStepState = FollowingStepState.MatchIdle;
                }
                Log.LogInfo($"[Jump] {(big ? $"a big one, {way.magnitude / u:0.0} hip heights{(onto != null ? ", onto a house: " + onto.name : "")}" : bounce ? $"the end: {bounces} without a rest, then the great crash" : "on the spot")}");
                float high = onto != null ? 0.45f * u : big ? 0.25f * u : 0f, breakAt = 0f; if (big) g.aiLogic.hintIKTarget = 0f;
                anim.CrossFadeInFixedTime(start, big ? 0.15f : bounce ? 0.25f : 0.2f, 0); bool down = false, seen = false, back = !big; int was = 0;
                for (float t = 0f; t < 8f + 3f * left && On(); t += Time.deltaTime)
                {
                    bool Hers(int h) => h == start || h == jump || bounce && h == bounce2;
                    var st = anim.GetCurrentAnimatorStateInfo(0); if (anim.IsInTransition(0) && Hers(anim.GetNextAnimatorStateInfo(0).shortNameHash)) st = anim.GetNextAnimatorStateInfo(0);
                    bool hers = Hers(st.shortNameHash); if (hers) { if (seen && st.shortNameHash != was && left > 0) down = false; seen = true; was = st.shortNameHash; }   // (bouncing: one state after the other)
                    float at = hers ? st.normalizedTime * len : seen ? len : 0f, k = Mathf.Clamp01((at - off) / (land - off));
                    if (!down)
                    {
                        if (bounce) high = (left <= 1 ? 0.5f : left == 2 ? 0.15f : 0.05f) * u; Vector3 p = Vector3.Lerp(from, to, k) + Vector3.up * high * 4f * k * (1f - k); CrawlSpot[g] = p; g.SetPosition(p); g.SetRotation(Quaternion.Slerp(rot0, rot, Mathf.SmoothStep(0f, 1f, (at - off * 0.5f) / (land - off * 0.5f))));
                        if (onto != null && k > 0.5f && Time.time >= breakAt) { breakAt = Time.time + 0.1f; BreakAround(g); }
                        if (k >= 1f)
                        {
                            down = true; done++; left--; if (onto != null) try { onto.Apply5Force(DestructibleUtils.DestructibleAdditionalVariables.CreateSimpleExplosion()); } catch (System.Exception e) { Log.LogWarning("[Jump] house: " + e.Message); }
                            JsLands(g, big ? 1.4f : bounce && left <= 0 ? 2.2f : 1f);
                            if (bounce && (left <= 0 || Called())) { left = 0; if (st.shortNameHash != jump) { _jsAnim = "JumpAttack"; anim.CrossFade(jump, 0.05f, 0, Mathf.Clamp(st.normalizedTime, 0f, 0.7f)); } }   // (the same clip, but this one ends in her idle)
                        }
                    }
                    else if (!back && at >= JbBack) { back = true; ik.leftFootIK.nextGroundedPosition = leftHome; g.aiLogic.hintIKTarget = 1f; }
                    else if (left <= 0 && seen && st.shortNameHash == idle && !anim.IsInTransition(0)) break;
                    yield return null;
                }
                if (big && g != null && g.aiLogic != null) g.aiLogic.hintIKTarget = 1f;
                if (g != null && left > 0) { Log.LogInfo($"[Jump] cut short (state seen {seen})"); if (InLobbyNow) { Vector3 p = g.GetPosition(); p.y = WalkHeight(g, p); CrawlSpot[g] = p; g.SetPosition(p); } }   // (never left in the air)
            }
            _jsHouse = null; Crawling.Remove(g); CrawlSpot.Remove(g); _jsG = null; _jsLightTill = Time.time + 1f; _jsNext = Time.time + Random.Range(2.5f, 5f);
            if (g == null) yield break;
            bool still = g.aiLogic != null && g.aiLogic.currentBehaviour == beh;
            if (still)
            {
                PlaceFeet(g, feet); foreach (var f in new GiantessLimbIK[] { ik.leftFootIK, ik.rightFootIK }) { f.grounded = true; f.nextStepState = FollowingStepState.CompleteIdle; }
                int now = anim.GetCurrentAnimatorStateInfo(0).shortNameHash; if (now != idle && !anim.IsInTransition(0)) anim.CrossFadeInFixedTime(idle, 0.3f, 0); beh.interruptTime = Time.time + Random.Range(8f, 16f);
                if (moved > 0) { try { g.ForceUpdateYOffset(); FoursReground(g); } catch { } }   // (another place: the ground may be a little higher or lower)
            }
            Log.LogInfo($"[Jump] over: {done} landed, {moved} of them somewhere else{(still ? "" : "; something else called her away")}");
        }

        /// <summary>Down she comes: the ground shakes, and right under her sole you are thrown; anywhere else nothing happens to you. (Nothing worse: this is the lobby.)</summary>
        private void JsLands(Giantess g, float hard)
        {
            var pl = PlayerDriver.LocalPlayer; if (pl == null) return; Vector3 at = g.GetPosition(), off = Flat(pl.transform.position - at); float u = HipUnit(g), far = off.magnitude / u, k = 1f - Mathf.InverseLerp(1.5f, 9f, far);
            int step = TripStep(g.scale); TripBoom(g, at, hard > 2f ? Mathf.Min(5, step + 1) : step, hard > 2f ? 1.3f : Mathf.Min(0.99f, 0.9f * hard)); if (hard > 2f) Log.LogInfo("[Jump] the great crash"); if (k > 0.03f) { CameraShake.Shake(Mathf.Lerp(0.4f, 1.1f, k) * hard, 0.9f * k * hard); Sig("Jolt", Mathf.Min(1f, 0.9f * k * hard)); }
            if (_destroyWhenGrown) BreakAround(g);
            float sole = JsSole(g, pl.transform.position, u, out Vector3 away); bool hit = sole < JsUnder && !pl.footGrabbed && !pl.stunned && !pl.killed && pl.controller != null && Mathf.Abs(pl.transform.position.y - at.y) < 0.5f * u;
            Log.LogInfo($"[Jump] lands, you {far:0.0} hip heights away, {sole:0.00} from her sole{(hit ? ": under it, thrown" : "")}"); if (!hit) return;
            off = away.sqrMagnitude > 0.01f ? away.normalized : g.transform.forward;
            if (pl.immuneToStun <= 0 && !pl.shrunk) pl.SendFlyingStun(-off, pl.controller.m_Jumping, 1.5f, 0.8f); else pl.Knockup(off, 1.1f);
        }

        [HarmonyPatch]
        internal static class JumpStompPatches
        {
            private static bool Jumps(GiantessAI ai) => !(_jsG is null) && ai != null && ai.giantess == _jsG && !(ai.currentBehaviour is LobbyWalk);   // (not while she turns on her feet)
            // her feet leave the ground as in the missions (standing idle they are held to it)
            [HarmonyPrefix, HarmonyPatch(typeof(GiantessBehaviourStandIdle), nameof(GiantessBehaviourStandIdle.OnCustomAnimatorIK))]
            private static bool Feet(GiantessBehaviourStandIdle __instance, GiantessAI giantessAI, GiantessIK giantessIK)
            {
                if (!Jumps(giantessAI)) return true; var g = giantessAI.giantess;
                __instance.OnTransitionAnimatorIK(giantessAI, giantessIK, new GiantessLimbIK.StompingParameters { destinationPosition = g.GetPosition(), destinationRotation = g.GetRotation(), targetDirection = g.GetRotation() * Vector3.forward, distanceFromDestination = 100f * g.scale, footPriorityAnimationId = _jsAnim }); return false;
            }
            // the clip would switch on what crushes you under her feet
            [HarmonyPrefix, HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.SendBehaviourMessage))]
            private static bool NoCrush(GiantessAI __instance) => !Jumps(__instance);
        }
    }
}
