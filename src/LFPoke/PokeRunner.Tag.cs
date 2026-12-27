using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Ticklish and restless in one barrel (green and brown, PokeRunner.Brew.cs): Akipo at her usual size has an itching sole, and simply has to step on somebody or something. She asks you (nod or shake your head):
    /// a nod: she chases you as in the missions, stamping after you (LobbyWalk, Order.chase), as long as it lasts; hit, you fly, and get a head start again. A shake: she comes and steps on you as in the game's own foot massage, only that she decides, and harder and harder
    /// (PokeRunner.TagPress.cs). No answer, or no way to you: a barrel has to do. Nothing of it hurts.
    /// </summary>
    public partial class PokeRunner
    {
        private const float ItSeconds = 90f, ItAsk = 16f, ItHead = 3f, ItFast = 1.4f, ItLost = 7f;   // it lasts; she waits for your answer; your head start; her pace; no way to you for so long
        private Giantess _itG; private bool _itOn, _itStop, _itTap; private Transform _itThing; private float _itNext, _itWayAt, _itSoftTill, _itHitAt = -9f; private int _itSteps, _itHits, _itNear;
        private readonly List<Collider> _itSoft = new List<Collider>(); private readonly SwingMeter _itNod = new SwingMeter(NodSwing), _itShake = new SwingMeter(ShakeSwing);
        /// <summary>She is after you: her steps are aimed at you.</summary>
        internal static bool TagChases(Giantess g) => Instance != null && Instance._itOn && g != null && Instance._itG == g && g.aiLogic != null && g.aiLogic.currentBehaviour is LobbyWalk w && w.IsChase;
        /// <summary>Faster the longer she is after you, at the rate of the missions' chase (twice as fast while she stamps close to you); a catch takes some of it back.</summary>
        internal static float TagPace => ItFast * (1f + (Instance != null ? Instance._itRush : 0f));
        private const float ItRush = 0.01f, ItRushMost = 0.7f; private float _itRush;

        private static (string, DialogueExpression)[] ItMiss => BdL(("ATTACK_STOMP_DODGE_9_3", DialogueExpression.Shocked), ("ATTACK_STOMP_DODGE_1_1", DialogueExpression.Shocked), ("ATTACK_STOMP_DODGE_5_1", DialogueExpression.Happy), ("ATTACK_STOMP_DODGE_8_1", DialogueExpression.Smile), ("ATTACK_STOMP_DODGE_11_1", DialogueExpression.Smile));
        private static (string, DialogueExpression)[] ItGot => BdL(("ATTACK_STOMP_CAUGHT_1", DialogueExpression.Happy), ("ATTACK_STOMP_CAUGHT_2", DialogueExpression.Happy), ("ATTACK_STOMP_CAUGHT_3", DialogueExpression.Smug), ("ATTACK_STOMP_CAUGHT_5", DialogueExpression.Smug));   // Caught you! / Got you! / Got you now! / Exactly where you should be!

        private void TagStart(Giantess g) { if (_itOn || g == null) return; _itOn = true; _itStop = false; _itG = g; StartCoroutine(TagRun(g)); }

        private bool TagOk(Giantess g) => !_itStop && g != null && g.animator != null && g.aiLogic != null && InLobbyNow && TinyG is null && _baG is null && !IsGrown(g) && !IsGrowing(g) && !_shrinking && Time.frameCount - Plugin_Active.HeldFrame > 3 && PlayerDriver.LocalPlayer != null;
        /// <summary>She could step on you just now.</summary>
        private bool TagCanGet(Giantess g, PlayerDriver pl) { float u = HipUnit(g); Vector3 p = pl.transform.position; return PetYouFree(pl) && !pl.stunned && !pl.killed && !OnHer(g, p, u) && p.y - BarrelGround(p).y < 2.5f && p.y - g.GetPosition().y < 0.35f * u; }
        private static bool TagTalks => DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress;
        private void TagSay((string, DialogueExpression)[] l) => SayIdle(CharacterType.Akipo, l, true);
        private void TagFace(Giantess g, ExpressionEnum eye, ExpressionEnum mouth) { try { g.expressionManager.eyeOverride.SetEvent(eye); g.expressionManager.mouthOverride.SetEvent(mouth); } catch { } }
        private void TagKeep(Giantess g) { HoldFidgets(g); _niNo = Mathf.Max(_niNo, Time.time + 5f); if (_followG == g) _followG = null; if (_itSoft.Count > 0 && Time.time > _itSoftTill) TagSoft(g, false); }

        private IEnumerator TagRun(Giantess g)
        {
            var pl = PlayerDriver.LocalPlayer; string why = "it wears off"; _itRush = 0f; Log.LogInfo("[Tag] her sole itches");
            try
            {
                // ---- the urge, and the question
                _itTap = true; (g.aiLogic.currentBehaviour as LobbyWalk)?.Halt();
                var talk = new[] { BdL(("WALKING_ACCIDENT_STOMP_6", DialogueExpression.NeutralTilt)), BdL(("ENDGAME_START_QUICK_4_1", DialogueExpression.Smug)), BdL(("ENDGAME_START_FIRST_3_4", DialogueExpression.Happy)), BdL(("ENDGAME_START_QUICK_4_3", DialogueExpression.Smug)), BdL(("ENDGAME_START_QUICK_4_4", DialogueExpression.Smug)) };
                // What's this feeling? / Oh, I need to step on you. You know the feeling, I know you do / I don't know why but I can't resist that feeling! / But let's make it a game… / Do you run, or do I just get it over with?
                foreach (var line in talk)
                {
                    TagSay(line); TagFace(g, line == talk[0] ? ExpressionEnum.Shock : ExpressionEnum.Smug, ExpressionEnum.MouthSmile);
                    for (float t = 0f; t < 0.8f || t < 8f && TagTalks; t += Time.deltaTime) { if (!TagOk(g)) { why = "something else happened"; yield break; } TagKeep(g); yield return null; }
                }
                int say = _askOn.Value ? 0 : 1; float hint = 2.5f; _itNod.Reset(); _itShake.Reset(); Log.LogInfo("[Tag] nod: she chases you; shake your head: a foot massage");
                for (float t = 0f; say == 0 && t < ItAsk; t += Time.deltaTime)
                {
                    if (!TagOk(g)) { why = "something else happened"; yield break; } TagKeep(g);
                    var cam = Camera.main; var head = g.animator.GetBoneTransform(HumanBodyBones.Head);
                    if (cam == null || head == null || InputTaken || Vector3.Angle(cam.transform.forward, head.position - cam.transform.position) > 55f) { _itNod.Reset(); _itShake.Reset(); }
                    else { int n = _itNod.Add(cam.transform.eulerAngles.x), s = _itShake.Add(cam.transform.eulerAngles.y); if (n >= Swings || s >= Swings) say = n >= Swings && n >= s ? 1 : -1; }
                    if (t > hint) { hint = t + 4f; WalkNo(g, null); }
                    yield return null;
                }
                bool chase = say > 0, stay = say < 0; _itTap = false; AskHush(); WalkRemember(g); if (say != 0) Found("nod"); Found("itch"); Log.LogInfo($"[Tag] {(chase ? "you run" : stay ? "a foot massage" : "no answer: something else has to do")}");
                TagFace(g, ExpressionEnum.Smug, ExpressionEnum.MouthSmile);
                if (chase) TagSay(BdL(("ENDGAME_CHASE_START_9_3", DialogueExpression.Smug), ("ENDGAME_CHASE_START_2_2", DialogueExpression.Happy), ("ENDGAME_CHASE_START_5_1", DialogueExpression.Smug)));   // Now get moving, little one~ / Try to run from me as best you can! / Yes, dodge my foot, little one~
                else if (!stay) TagSay(BdL(("ENDGAME_START_FIRST_3_4", DialogueExpression.Happy)));

                float till = Time.time + ItSeconds, start = Time.time + (chase ? ItHead + 1.5f : 0.6f), sayAt = start + 12f, again = 0f; int things = 0, steps = _itSteps, hits = _itHits; _itWayAt = start; _itNext = start;
                if (stay) { try { g.expressionManager.eyeOverride.ClearEvent(); g.expressionManager.mouthOverride.ClearEvent(); } catch { } var rub = TagMassage(g, till); while (rub.MoveNext()) yield return rub.Current; if (!TagOk(g)) why = "something else happened"; if (!_ipRun || !TagOk(g)) yield break;
                    // ---- you would rather run: up you get, and the chase begins
                    chase = true; say = 1; till = Mathf.Max(till, Time.time + 45f); start = _itNext = _itWayAt = Time.time + ItHead + 1f; sayAt = start + 12f; steps = _itSteps; hits = _itHits; Log.LogInfo($"[Tag] now you run, {till - Time.time:0} s"); TagFace(g, ExpressionEnum.Smug, ExpressionEnum.MouthSmile);
                    TagSay(BdL(("ENDGAME_CHASE_START_9_3", DialogueExpression.Smug), ("ENDGAME_CHASE_START_2_2", DialogueExpression.Happy), ("ENDGAME_CHASE_START_5_1", DialogueExpression.Smug)));
                }
                while (Time.time < till)
                {
                    if (!TagOk(g)) { why = "something else happened"; yield break; } pl = PlayerDriver.LocalPlayer; TagKeep(g); float now = Time.time; if (TagChases(g)) _itRush = Mathf.Min(ItRushMost, _itRush + Time.deltaTime * ItRush * (LobbyWalk.ChaseNear(g) ? 2f : 1f));
                    if (_itHits != hits)
                    {   // ---- got you
                        hits = _itHits; Log.LogInfo($"[Tag] got you, at pace {TagPace:0.00}"); _itRush *= 0.6f; (g.aiLogic.currentBehaviour as LobbyWalk)?.Halt(); AskHush(); TagSay(ItGot); TagFace(g, ExpressionEnum.Happy, ExpressionEnum.MouthSmile); _itNext = _itWayAt = now + ItHead; again = now + ItHead - 0.4f; sayAt = now + 12f;
                    }
                    if (again > 0f && now > again) { again = 0f; TagFace(g, ExpressionEnum.Smug, ExpressionEnum.MouthSmile); if (till - now > 8f) TagSay(BdL(("ENDGAME_CHASE_START_9_3", DialogueExpression.Smug), ("ENDGAME_CHASE_START_4_2", DialogueExpression.Happy), ("ENDGAME_CHASE_START_5_2", DialogueExpression.Happy))); }   // now get moving / so much more thrilling when you try to run! / Really try to avoid it!
                    if (_itNear >= 4 && now > sayAt && !TagTalks) { _itNear = 0; sayAt = now + 12f; TagSay(ItMiss); }
                    if (steps != _itSteps)
                    {   // ---- a barrel is flat
                        steps = _itSteps; _itThing = null; things++; _itNext = now + 6f; _itWayAt = now; if (say == 0 && things >= 3) { why = "three things are enough"; break; }
                    }
                    bool get = say != 0 && TagCanGet(g, pl); if (get && _itThing != null && !Walking(g)) _itThing = null;
                    if (get && Walking(g)) _itWayAt = now;   // (on her way to you)
                    if (now >= start && _itThing == null && !Walking(g) && now > _itNext && (say == 0 || now - _itWayAt > ItLost))
                    {   // ---- something, then
                        _itThing = TagThing(g); _itWayAt = now; if (_itThing != null) { Log.LogInfo("[Tag] she steps on " + _itThing.name); if (say != 0) TagSay(BdL(("ATTACK_ESCAPED_START_4", DialogueExpression.Shocked))); }   // Wait, where did you go?!
                        else { _itNext = now + 5f; if (say == 0 && ++things >= 3) { why = "nothing to step on"; break; } }
                    }
                    if (_itThing != null) TagGo(g, _itThing.position, false); else if (get) TagGo(g, pl.transform.position, true); else (g.aiLogic.currentBehaviour as LobbyWalk)?.TagWait();
                    yield return null;
                }
                AskHush(); if (chase) TagSay(_itHits == 0 ? BdL(("ATTACK_ESCAPED_END_3", DialogueExpression.Smile), ("ENDGAME_CHASE_PERFECT_RESULT_1_2", DialogueExpression.Happy)) : _itHits < 4 ? BdL(("ENDGAME_CHASE_GREAT_RESULT_2_2", DialogueExpression.Happy)) : BdL(("ENDGAME_CHASE_GOOD_RESULT_3_1", DialogueExpression.Smile)));   // Fine… I'll stop chasing you / such a great job zipping around / I tried pretty hard to step on you, and you were quite feisty! / it did seem like I got you pretty quick
            }
            finally
            {
                Log.LogInfo($"[Tag] over: {why}; hit {_itHits} times, {_itSteps} barrels, pace {TagPace:0.00}"); _itOn = _itTap = false; _itThing = null; _itSteps = _itHits = _itNear = 0;
                TagSoft(g, false);
                if (g != null && g.aiLogic != null) { try { g.expressionManager.eyeOverride.ClearEvent(); g.expressionManager.mouthOverride.ClearEvent(); } catch { } MoodFaceBack(g); if (g.aiLogic.currentBehaviour is LobbyWalk w) w.Halt(); }
                _itG = null;
            }
        }

        /// <summary>She comes to you, and it begins as soon as she is near enough.</summary>
        private IEnumerator TagMassage(Giantess g, float till)
        {
            _ipFree = _ipRun = false; int tries = 0; float talkAt = Time.time;
            while (Time.time < till - 6f && TagOk(g))
            {
                var pl = PlayerDriver.LocalPlayer; _niNo = Mathf.Max(_niNo, Time.time + 5f); if (_followG == g) _followG = null; PetWhere(g, pl.transform.position, out float d, out _); var walk = g.aiLogic.currentBehaviour as LobbyWalk;
                if (_massG == null && walk == null) HoldFidgets(g);
                if (Time.time > _itNext && _massG == null && walk == null && TagCanGet(g, pl) && PetMoodOk(g))
                {
                    if (d < 0.62f && CanAnimate(g) && !Fidgeting(g))
                    {   // ---- near enough
                        float at = Time.time; Log.LogInfo($"[Tag] her foot for you: {d:0.00} hip heights away, {till - at:0} s left"); StartCoroutine(TagPress(g, till)); yield return null;
                        while (_massG != null && _massG == g) { _niNo = Mathf.Max(_niNo, Time.time + 5f); yield return null; }
                        _itNext = Time.time + 1.5f; if (Time.time - at < 4f && ++tries >= 4) { Log.LogInfo("[Tag] it doesn't come to a massage"); break; } if (_ipFree || _ipRun) break;
                    }
                    else if (WalkFree(g))
                    {
                        _itNext = Time.time + 0.6f; float u = HipUnit(g); Vector3 at = pl.transform.position, dir = Flat(at - g.GetPosition()).normalized; WalkRemember(g);
                        if (WalkPlan(g, at - dir * 0.5f * u, false, out var o, out string why) && o != null && o.legs.Count > 0 && !o.legs.Any(l => l.crawl))
                        {
                            o.toYou = o.tag = true; var w = EnsureWalk(g.aiLogic); if (w != null) g.aiLogic.QueueBehaviour(new GiantessAI.BehaviourPayload(w, (object)o));
                        }
                        else { _itNext = Time.time + 2f; if (Time.time > talkAt) { talkAt = Time.time + 15f; Log.LogInfo("[Tag] no way to you: " + why); } }
                    }
                }
                yield return null;
            }
            for (float t = 0f; t < 7f && _massG != null && _massG == g; t += Time.deltaTime) yield return null;
        }

        /// <summary>To you (or to that thing), and a step on it; while she walks she bends after you.</summary>
        private void TagGo(Giantess g, Vector3 at, bool you)
        {
            float now = Time.time; if (now < _itNext) return; var walk = g.aiLogic.currentBehaviour as LobbyWalk; if (walk != null ? !walk.CanSteer : !WalkFree(g)) return;
            float u = HipUnit(g), reach = you ? LobbyWalk.ChaseRange(g) : 5f * g.scale; Vector3 from = g.GetPosition(), d = Flat(at - from); if (d.sqrMagnitude < 0.01f) d = Flat(g.transform.forward); Vector3 dir = d.normalized; LobbyWalk.Order o; _itNext = now + 0.35f;
            if (d.magnitude > reach + 0.12f * u)
            {
                if (!WalkPlan(g, you ? at : at - dir * reach, false, out o, out string why) || o == null || o.legs.Count == 0 || o.legs.Any(l => l.crawl)) { if (!you) { _itThing = null; _itNext = now + 1f; } else if (now - _itWayAt > ItLost - 0.5f && walk == null) Log.LogInfo("[Tag] no way to you: " + why); return; }
            }
            else { o = new LobbyWalk.Order { to = you ? at : from }; if (you) o.legs.Add(new LobbyWalk.Leg { pts = { at } }); }
            o.tag = true; if (you) { _itWayAt = now; o.chase = o.toYou = true; if (walk == null) Log.LogInfo($"[Tag] after you: {d.magnitude:0.0} m, her steps reach {reach:0.0} m"); } else { o.stomp = true; o.stompAt = at; o.face = Quaternion.LookRotation(dir); }
            if (walk != null) { if (o.legs.Count > 0) walk.Steer(o); else walk.Redirect(o); return; }
            var w = EnsureWalk(g.aiLogic); if (w == null) return; _itNext = now + 0.5f; g.aiLogic.QueueBehaviour(new GiantessAI.BehaviourPayload(w, (object)o));
        }

        /// <summary>From the step on a barrel: it is down.</summary>
        internal void TagLands() { _itSteps++; if (_itOn && _itThing != null) TagBurst(_itThing); }

        /// <summary>One of her steps in the chase (at: that foot; under: the game's own check has you below it). You fly, unhurt.</summary>
        internal void TagStep(Giantess g, Vector3 at, bool under)
        {
            var pl = PlayerDriver.LocalPlayer; if (pl == null || pl.stunned || pl.killed || Time.time - _itHitAt < 2f) return; float u = HipUnit(g); var an = g.animator; bool left = false; float best = float.MaxValue;
            foreach (bool l in new[] { true, false }) { var b = an.GetBoneTransform(l ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot); if (b == null) continue; float far = (b.position - at).sqrMagnitude; if (far < best) { best = far; left = l; } }
            var foot = an.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot); var toes = an.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes); if (foot == null) return;
            Vector3 fwd = Flat(toes != null ? toes.position - foot.position : g.transform.forward).normalized, d = Flat(pl.transform.position - (foot.position + fwd * 0.09f * u)); float along = Vector3.Dot(d, fwd), side = Vector3.Dot(d, Vector3.Cross(Vector3.up, fwd));
            bool hit = (under || Mathf.Abs(along) < 0.16f * u && Mathf.Abs(side) < 0.075f * u) && TagCanGet(g, pl); if (d.magnitude < 0.5f * u || hit) Log.LogInfo($"[Tag] {(left ? "left" : "right")} step: you {along / u:0.00} along, {side / u:0.00} aside, below it: {under}{(hit ? ", hit" : "")}");
            if (!hit) { if (d.magnitude < 0.3f * u) _itNear++; return; }
            _itHitAt = Time.time; _itHits++; _itNear = 0; TagSoft(g, true); _itSoftTill = Time.time + 2f; Vector3 off = Flat(pl.transform.position - g.GetPosition()); off = off.sqrMagnitude > 0.01f ? off.normalized : fwd;
            CameraShake.Shake(0.4f, 0.4f); Sig("Jolt", 0.7f); if (pl.immuneToStun > 0 || pl.shrunk) pl.Knockup(off, 0.9f); else pl.SendFlyingStun(-off, pl.controller.m_Jumping, 0.9f, 0.55f);
        }

        /// <summary>LateUpdate, over the game's pose: her toes tap while it itches.</summary>
        private void TagPose()
        {
            if (!_itOn || !_itTap) return; var g = _itG; if (g == null || g.animator == null || Walking(g)) return;
            var f = g.animator.GetBoneTransform(HumanBodyBones.RightFoot); float beat = Mathf.Repeat(Time.time, 2.4f); if (f != null && beat < 1.4f) f.rotation = Quaternion.AngleAxis(-13f * Mathf.Abs(Mathf.Sin(beat / 1.4f * Mathf.PI * 4f)), g.transform.right) * f.rotation;
        }

        /// <summary>Her legs don't push you about while her foot is on you, or nearly.</summary>
        private void TagSoft(Giantess g, bool on)
        {
            var pl = PlayerDriver.LocalPlayer; Collider me = pl != null && pl.controller != null ? pl.controller.m_CharacterController : null;
            if (!on) { foreach (var c in _itSoft) if (c != null && me != null) Physics.IgnoreCollision(me, c, false); _itSoft.Clear(); return; }
            if (me == null || g == null) return; void Soft(Collider c) { if (c != null && !c.isTrigger && !Physics.GetIgnoreCollision(me, c)) { Physics.IgnoreCollision(me, c, true); _itSoft.Add(c); } }
            foreach (var b in new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg }) { var leg = g.animator.GetBoneTransform(b); if (leg != null) foreach (var c in leg.GetComponentsInChildren<Collider>(true)) Soft(c); }
            foreach (var kv in _solid) if (kv.Key.Item1 == g) Soft(kv.Value);
        }

        // ---------------------------------------------------------------- something to step on
        private Transform TagThing(Giantess g)
        {
            Transform best = null; float near = float.MaxValue, u = HipUnit(g); Vector3 at = g.GetPosition();
            foreach (var c in Physics.OverlapSphere(at, 6f * u, ~0, QueryTriggerInteraction.Ignore))
            {
                var t = c.transform; for (int i = 0; i < 3 && t != null && !(t.name.StartsWith(BaMesh) && !t.name.Contains("LOD")); i++) t = t.parent; if (t == null || !t.name.StartsWith(BaMesh) || t.name.Contains("LOD")) continue;
                float d = Flat(t.position - at).magnitude; if (d >= near || d < 0.15f * u || Mathf.Abs(t.position.y - at.y) > 0.3f * u || t.gameObject == _baThing || BrewOf(t.gameObject) != null || BarrelLook(t.gameObject) == null) continue; best = t; near = d;
            }
            return best;
        }

        /// <summary>Flat. As after a drink it is gone until the lobby loads again.</summary>
        private void TagBurst(Transform t)
        {
            var look = BarrelLook(t.gameObject); if (look == null) return; BarrelCut(look.sharedMesh);
            if (_baParts.Count > 0) StartCoroutine(BarrelFall(look.GetComponent<MeshRenderer>().sharedMaterials, look.transform.TransformPoint(look.sharedMesh.bounds.center), look.transform.rotation, look.transform.lossyScale, t.position.y));
            t.gameObject.SetActive(false); BarrelGame(SoundType.BuildingWoodDestruction, 0.6f); Sig("Jolt", 0.3f); TagSay(BdL(("WALKING_ACCIDENT_STOMP_1", DialogueExpression.Happy), ("WALKING_ACCIDENT_STOMP_2", DialogueExpression.Smile), ("WALKING_ACCIDENT_STOMP_5", DialogueExpression.Smile))); Log.LogInfo("[Tag] flat: " + t.name);   // What an odd tickle… / Such a peculiar texture / This feels… familiar
        }
    }
}
