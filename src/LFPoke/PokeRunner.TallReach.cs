using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo grown to twice her size (3 m) comes after you. Up on a crate or a wall you are at arm's length for her now: in love she simply takes you down from there, else she asks whether you need a lift (nod or shake your head).
    /// And a house is too low for her: she no longer walks into it with her head in the ceiling. Hidden in there you are lost for her: she looks for you outside, calls, peeks about, till she sees you again.
    /// </summary>
    public partial class PokeRunner
    {
        // ---------------------------------------------------------------- does she fit
        private const int TallRoofs = 1 << 10 | 1 << 12;   // buildings, and the volumes by which the game itself knows that you are under a roof
        /// <summary>Room for her head over this spot of the floor?</summary>
        private static bool TallFits(Vector3 floor)
        {
            if (!TallHead(floor)) return false;   // (and never in a house at all: some ceilings are only seen from above, or a little too high)
            if (Physics.Raycast(floor + Vector3.up * 0.05f, Vector3.up, out var roof, 15f, 1 << 12, QueryTriggerInteraction.Collide) && TallHouse(roof.collider)) return false;
            return !(Physics.Raycast(floor + Vector3.up * 0.4f, Vector3.down, out var under, 0.9f, 1 << 10, QueryTriggerInteraction.Ignore) && TallHouse(under.collider));
        }
        private static bool TallHouse(Collider c)
        {
            if (c.GetComponentInParent<HouseBuildingData>() != null) return true;
            for (var t = c.transform; t != null; t = t.parent) if (t.name.StartsWith("House", System.StringComparison.Ordinal)) return true;
            return false;
        }
        private static bool TallHead(Vector3 floor) => !Physics.Raycast(floor + Vector3.up * 0.6f, Vector3.up, TinyMetres * _szMul - 0.55f, TallRoofs, QueryTriggerInteraction.Collide);
        private static bool TallSees(Giantess g, Camera cam)
        {
            var h = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null;
            return h != null && !Physics.Linecast(h.position + Vector3.up * 0.06f * _szMul, cam.transform.position, 1 << 10, QueryTriggerInteraction.Ignore);
        }

        /// <summary>From SizedLife, every frame while she is another size.</summary>
        private void TallTick(Giantess g)
        {
            var pl = PlayerDriver.LocalPlayer; var cam = Camera.main;
            if (!Tall || pl == null || cam == null || g.animator == null) { _reStep = 0; _hiHidAt = -1f; return; }
            ReachTick(g, pl, cam); HideTick(g, pl, cam);
        }

        // ---------------------------------------------------------------- at arm's length
        private const float ReLow = 0.9f, ReHigh = 2.9f, ReFar = 2.4f, ReAsk = 14f, ReHint = 4.5f;   // how far above her feet you stand, and beside her (m); s
        private int _reStep, _reFrame, _reRound; private float _reSince, _reAt, _reNext, _reHint;   // 0 nothing, 1 she has told you (in love), 2 she has asked
        private readonly SwingMeter _reNod = new SwingMeter(NodSwing), _reShake = new SwingMeter(ShakeSwing);
        /// <summary>She stands before you and waits: no walking now.</summary>
        private bool ReachOn => _reStep > 0 && Time.frameCount - _reFrame <= 1;

        private static readonly (string, DialogueExpression)[][] ReWarn = {
            One("AKIPO_DIALOGUE_ATTACK_STOMP_START_10", DialogueExpression.Smug),       // I'm too big for you to escape
            One("AKIPO_DIALOGUE_FOOTGRAB_GRAB_FOOTWEAR_2", DialogueExpression.Smug),    // If you're trying to be sneaky, well, you're not doing a good job
        };
        private static readonly (string, DialogueExpression)[] ReGot = {
            ("AKIPO_DIALOGUE_ATTACK_STOMP_CAUGHT_1", DialogueExpression.Happy),         // Caught you!
            ("AKIPO_DIALOGUE_ATTACK_STOMP_CAUGHT_2", DialogueExpression.Happy),         // Got you!
            ("AKIPO_DIALOGUE_ATTACK_STOMP_CAUGHT_5", DialogueExpression.Smug),          // Exactly where you should be!
        }, ReNo = {
            ("AKIPO_DIALOGUE_ATTACK_ESCAPED_END_1", DialogueExpression.Smile),          // Fine… I'll let you go for now
            ("AKIPO_DIALOGUE_ATTACK_ESCAPED_END_3", DialogueExpression.Smile),          // Fine… I'll stop chasing you
        }, ReGone = {
            ("AKIPO_DIALOGUE_ATTACK_ESCAPED_START_3", DialogueExpression.Shocked),      // How did you slip past me like that?!
        };

        private void ReachTick(Giantess g, PlayerDriver pl, Camera cam)
        {
            float now = Time.time; bool love = LvHolds, talk = DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress; Vector3 d = pl.transform.position - g.GetPosition(); float flat = Flat(d).magnitude;
            bool may = (love || _tmFollow) && !_youSmall && !_hcOn && _tlRun == null && TmFree() && !_tinyEnd && !InputTaken && PetYouFree(pl) && !pl.stunned && !pl.killed && pl.playerScale.GetModifiedValue >= 0.7f;
            bool near = may && d.y > (love ? 1.15f : ReLow) && d.y < ReHigh && flat < ReFar && (_reStep > 0 || pl.controller.m_Grounded) && TallHead(pl.transform.position) && TallSees(g, cam);
            if (_reStep == 0)
            {
                if (!near) { _reSince = now; return; }
                if (now - _reSince < 1.2f || now < _reNext || talk || !love && !_askOn.Value) return;
                _reAt = now; _reFrame = Time.frameCount; _szUntil = Mathf.Max(_szUntil, now + 20f);
                if (love)
                {
                    _reStep = 1; SayIdle(CharacterType.Akipo, ReWarn[_reRound++ % ReWarn.Length], true); TinySmile(ExpressionEnum.Smug, ExpressionEnum.MouthSmile, 4f); TinyShake(1.2f, 2f);
                }
                else
                {
                    _reStep = 2; _reHint = now + 3.5f; _reNod.Reset(); _reShake.Reset(); SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_FOOTGRAB_GRAB_FOOTWEAR_5", DialogueExpression.NeutralTilt), true); TinySmile(ExpressionEnum.NeutralAlt, ExpressionEnum.MouthSmile, 5f);   // Need a lift?
                }
                Log.LogInfo($"[Reach] you are up there, {d.y:0.0} m, but in her reach ({flat:0.0} m): {(love ? "she comes for you" : "need a lift? (nod or shake your head)")}"); return;
            }
            if (!near)
            {   // off you went
                bool slipped = _reStep == 1 && may && now - _reAt > 0.5f; _reStep = 0; _reSince = now; _reNext = now + 4f; Log.LogInfo("[Reach] you are out of her reach again");
                if (slipped) { TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, 2.5f); AskHush(); SayIdle(CharacterType.Akipo, ReGone, true); }
                return;
            }
            _reFrame = Time.frameCount;
            if (_reStep == 1) { if (now - _reAt > 2.4f) ReachTake(g, true); return; }
            if (now - _reAt > ReAsk) { _reStep = 0; _reNext = now + 40f; Log.LogInfo("[Reach] no answer"); return; }
            var head = g.animator.GetBoneTransform(HumanBodyBones.Head);
            if (now - _reAt < 1.2f || head == null || Vector3.Angle(cam.transform.forward, head.position - cam.transform.position) > 45f) { _reNod.Reset(); _reShake.Reset(); return; }   // (not looking at her: that is no answer)
            if (now > _reHint) { _reHint = now + ReHint; TinyNodYes(1.2f); }
            int nods = _reNod.Add(cam.transform.eulerAngles.x), shakes = _reShake.Add(cam.transform.eulerAngles.y); if (nods < Swings && shakes < Swings) return;
            bool yes = nods >= Swings && nods >= shakes; Found("nod"); AskHush(); Log.LogInfo($"[Reach] you {(yes ? "nod" : "shake your head")}");
            if (yes) { ReachTake(g, false); return; }
            _reStep = 0; _reNext = now + 60f; TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 3f); SayIdle(CharacterType.Akipo, ReNo, true);
        }

        private void ReachTake(Giantess g, bool love)
        {
            _reStep = 0; _reNext = Time.time + 6f; TmHalt(); AskHush(); HcStart(g, ReGot); Sig("Press", 0.25f); if (love) { _lvHeld = true; _lvKissAt = Time.time + 2.5f; }
        }

        // ---------------------------------------------------------------- you are gone
        private Coroutine _hiRun; private Transform _hiLook; private float _hiTick, _hiHidAt = -1f, _hiSeeAt = -1f, _hiOutAt = -1f, _hiNext; private int _hiRow;
        /// <summary>She is looking for you.</summary>
        private bool HiOn => _hiRun != null && _hiRun == _tlRun;

        private static readonly (string, DialogueExpression)[][] HiLines = {
            One("AKIPO_DIALOGUE_ATTACK_ESCAPED_START_4", DialogueExpression.Shocked),       // Wait, where did you go?!
            One("AKIPO_DIALOGUE_IDLE_INSIDEBUILDING_6", DialogueExpression.NeutralTilt),    // You're not hiding from me, are you?
            One("AKIPO_DIALOGUE_IDLE_INSIDEBUILDING_2", DialogueExpression.Embarrased),     // Oh dear, I forgot which building you're in…
            One("AKIPO_DIALOGUE_IDLE_INSIDEBUILDING_5", DialogueExpression.Smug),           // You know… if I can't see you… you can't see me
            One("AKIPO_DIALOGUE_IDLE_INSIDEBUILDING_3", DialogueExpression.NeutralTilt),    // Did you get stuck? I don't remember which house you went into…
            One("AKIPO_DIALOGUE_IDLE_INSIDEBUILDING_8", DialogueExpression.Smile),          // There must be some good stuff in there
            One("AKIPO_DIALOGUE_IDLE_INSIDEBUILDING_7", DialogueExpression.Embarrased),     // You know… I get a little worried when I can't see you
            One("AKIPO_DIALOGUE_IDLE_INSIDEBUILDING_1", DialogueExpression.NeutralTilt),    // Where did you go?
        };
        private static readonly (string, DialogueExpression)[] HiFound = {
            ("AKIPO_DIALOGUE_GREETINGS_A_7", DialogueExpression.Happy),                     // There you are!
            ("AKIPO_DIALOGUE_REVIVE_START_1", DialogueExpression.Smile),                    // Ah, there you are
        };

        private bool HiMay(Giantess g) => g != null && g.animator != null && InLobbyNow && Tall && !_youSmall && !_tinyEnd && TmFree() && (_tmFollow || LvHolds);
        /// <summary>She sees you, or you have been outside for a moment.</summary>
        private bool HiFoundYou => _hiSeeAt >= 0f && Time.time - _hiSeeAt > 0.4f || _hiOutAt >= 0f && Time.time - _hiOutAt > 2.5f;

        private void HideTick(Giantess g, PlayerDriver pl, Camera cam)
        {
            float now = Time.time; if (now < _hiTick) return; _hiTick = now + 0.2f;
            Vector3 you = pl.transform.position; bool fits = TallFits(you), sees = TallSees(g, cam) && Flat(you - g.GetPosition()).magnitude < 25f;
            _hiSeeAt = !sees ? -1f : _hiSeeAt < 0f ? now : _hiSeeAt; _hiOutAt = !fits ? -1f : _hiOutAt < 0f ? now : _hiOutAt; _hiHidAt = fits || sees ? -1f : _hiHidAt < 0f ? now : _hiHidAt;
            if (_hiHidAt < 0f || now - _hiHidAt < 1.5f || now < _hiNext || _tlRun != null || InputTaken || !HiMay(g) || !TallFits(g.GetPosition())) return;
            if (_tmGoing && !_tmNo && _tmV > 0.1f && now - _hiHidAt < 15f) return;   // (she is still on her way to the door)
            if (Flat(you - g.GetPosition()).magnitude > 30f) return;
            _hiRun = _tlRun = StartCoroutine(HideRun(g));
        }

        private IEnumerator HideRun(Giantess g)
        {
            yield return null; var run = _hiRun; TmHalt(); Log.LogInfo("[Hide] you are in a house, too low for her: she looks for you");
            if (_hiLook == null) { _hiLook = new GameObject("HWC.Hide").transform; DontDestroyOnLoad(_hiLook.gameObject); }
            Vector3 home = g.GetPosition(); float say = Time.time + 0.4f, look = 0f; int round = 0; bool first = true;
            bool On() => HiMay(g) && !HiFoundYou;
            void Peek()
            {   // her eyes go here and there, never by chance to where you are
                if (Time.time < look) return; look = Time.time + Random.Range(1.1f, 2.4f);
                _hiLook.position = g.GetPosition() + Quaternion.Euler(0f, Random.Range(-65f, 65f), 0f) * g.transform.forward * 5f + Vector3.up * Random.Range(0.3f, 1.1f) * TinyMetres * _szMul; TinyLookAt(_hiLook);
            }
            void Speak()
            {
                if (_tmCome)
                {   // you called her: she heard that, but from where?
                    _tmCome = false; say = Time.time + 9f; TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, 2.5f); SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_HOUSE_START_6_2", DialogueExpression.NeutralTilt), true); return;   // Are you trapped inside? I can't see you
                }
                if (Time.time < say || DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress) return;
                say = Time.time + (round > 6 ? Random.Range(22f, 32f) : Random.Range(9f, 14f)); int n = first ? 0 : 1 + _hiRow++ % (HiLines.Length - 1);
                SayIdle(CharacterType.Akipo, HiLines[n], true); TinySmile(first ? ExpressionEnum.Shock : ExpressionEnum.NeutralAlt, first ? ExpressionEnum.MouthO : ExpressionEnum.MouthSmile, 3.5f); first = false;
            }
            while (On())
            {
                for (float t = 0f, wait = round == 0 ? 2.5f : Random.Range(1.5f, 3.5f); t < wait && On(); t += Time.deltaTime) { Peek(); Speak(); yield return null; }
                if (!On()) break;
                if (round++ % 2 == 0)
                {   // she stops and looks round
                    var act = TinyGestureRun(g, round % 4 == 1 ? "hwc_look_explore" : "hwc_look_surprised", ExpressionEnum.NeutralAlt, ExpressionEnum.MouthSmile, false, null); TinyLookAt(null);
                    TinyLookAt(_hiLook); while (act.MoveNext()) { if (!On()) _tgStop = true; Speak(); yield return act.Current; }
                    _tgStop = false; _tlRun = run;   // (the gesture thinks it was alone)
                }
                else
                {   // a few steps on, along the houses
                    Vector3 at = g.GetPosition(), spot = at; bool found = false;
                    for (int i = 0; i < 10 && !found; i++)
                    {
                        Vector3 mid = i < 7 ? home : at, p = mid + Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * Random.Range(2f, 7f); p.y = TmFloor(p, at.y + 1f);
                        if (Flat(p - at).magnitude > 1.8f && TmClear(g, at, p)) { spot = p; found = true; }
                        if (i % 2 == 1) yield return null;
                    }
                    if (!found || !On()) continue;
                    var way = OwnWalk(g, new List<Vector3> { spot }, Flat(spot - at).normalized, 12f, () => { Peek(); Speak(); return On(); }); while (way.MoveNext()) yield return way.Current;
                }
            }
            TinyLookAt(null); _hiNext = Time.time + 6f; if (g == null) { _tlRun = null; yield break; }
            if (HiMay(g) && HiFoundYou)
            {
                Log.LogInfo("[Hide] she has found you"); _tmNo = false; _tmPlan = 0f; TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthA, 3f); AskHush(); SayIdle(CharacterType.Akipo, HiFound, true);
                var turn = LvTurn(g, false); while (turn.MoveNext()) yield return turn.Current; TinyNodYes(1.1f);
            }
            else Log.LogInfo("[Hide] something else: she stops looking");
            _tlRun = null;
        }
    }
}
