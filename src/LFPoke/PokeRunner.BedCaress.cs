using System.Collections;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// You lie beside small Akipo (PokeRunner.BedSleep.cs): she asks whether she may caress you a bit. Nod: she turns onto her side
    /// towards you and strokes your hair until you are asleep. Shake your head or say nothing: you just sleep.
    /// </summary>
    public partial class PokeRunner
    {
        private const float BcWait = 12f, BcCloser = 0.1f, BcYou = 0f, BcRound = 2.6f;   // seconds she waits; how far she and you move to the middle (m); one round of her hand on your hair (s)
        private bool _bcOn, _bcHand, _bcNear, _bcAsk; private float _bcW, _bcArm, _bcT, _bcSlide, _bcFace, _brLog; private int _bcRound; private float _bsDrowse = BsDrowsy; private Vector2 _bcLook, _bcView;

        /// <summary>Before you grow sleepy. Ends with _bcOn set or not; if you get up meanwhile _bsOn is off.</summary>
        private IEnumerator BedCaressAsk(Giantess g)
        {
            bool said = false; float q = 0f, hint = 5f;
            for (float t = 0f; q < BcWait; t += Time.deltaTime)
            {
                _bsAt = Time.time;   // (not sleepy yet)
                if (!BedStill(g) || t > 1.5f && BedStir()) { Log.LogInfo("[Bed] you get up again"); BedUp(); yield break; }
                var cam = Camera.main; bool busy = DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress;
                if (!said && (t > 2.3f && !busy || t > 9f))
                {
                    said = true; _beNod.Reset(); _beShake.Reset(); if (cam != null) _bcLook = cam.transform.eulerAngles; _bcAsk = true; TinySmile(ExpressionEnum.NeutralAlt, ExpressionEnum.MouthSmile, 14f);
                    SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_EVENT_HUG_CURSE_3", DialogueExpression.Embarrased), true); Log.LogInfo("[Bed] she asks: may she caress you? (nod or shake your head)");   // Can I… caress you a bit?
                }
                else if (said && cam != null && Time.timeScale > 0f)
                {
                    q += Time.deltaTime; _bcLook = cam.transform.eulerAngles;
                    if (q < 1f) { _beNod.Reset(); _beShake.Reset(); }
                    else
                    {
                        int nods = _beNod.Add(_bcLook.x), shakes = _beShake.Add(_bcLook.y);
                        if (nods >= Swings || shakes >= Swings)
                        {
                            bool yes = nods >= Swings && nods >= shakes; Found("nod"); AskHush(); Log.LogInfo($"[Bed] you {(yes ? "nod: she turns to you" : "shake your head")}");
                            if (yes) { _bcOn = _bcHand = true; _bcT = 0f; SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_EVENT_HUG_CARESS_1", DialogueExpression.Glowing), true); }   // Thank you! It's always right to ask for permission, you know?
                            else SayIdle(CharacterType.Akipo, AskNoLines, true);
                            break;
                        }
                        if (q > hint) { hint += 5f; TinyNodYes(1.2f); }   // "yes?"
                    }
                }
                yield return null;
            }
            _bcAsk = false;
            for (float t = 0f; t < (_bcOn ? 5f : 1.5f); t += Time.deltaTime)
            {
                if (_bcOn && _slTurn > 0.95f) _mxNearTo = MxNear;   // (you said yes: you move over to her a little)
                _bsAt = Time.time; if (!BedStill(g) || BedStir()) { Log.LogInfo("[Bed] you get up again"); BedUp(); yield break; }
                yield return null;
            }
        }

        private static readonly string[] BmAsk = { "INTRO_D_4", "GREETINGS_B_7", "GREETINGS_B_1" };                  // Anyway, shall we get going? / Shall we head out? / Ready to head out?
        private static readonly string[] BmStay = { "FOOTGRAB_HOLD_SHORT_7", "EVENT_LAP_INTRO_F_4" };               // Go ahead, take your time, little one / Rest here for a little bit, okay?

        /// <summary>Awake, both still in bed: she asks whether you should get going. Nod (or no answer): up. Shake your head: a while longer (if she caressed you, she goes on), then she asks again.</summary>
        private IEnumerator BedMorning(Giantess g)
        {
            float wait = 5f;
            for (int round = 0; ; round++)
            {
                for (float t = 0f; t < wait || DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress && t < wait + 8f; t += Time.deltaTime)
                { if (!BedStill(g) || t + round > 0.8f && BedStir()) { _bcHand = false; yield break; } yield return null; }
                _bcHand = false; TinySmile(ExpressionEnum.NeutralAlt, ExpressionEnum.MouthSmile, 14f); _beNod.Reset(); _beShake.Reset();
                var cam = Camera.main; if (cam != null) _bcLook = cam.transform.eulerAngles; _bcAsk = true;
                BeSay(new[] { BmAsk[round % BmAsk.Length] }, DialogueExpression.NeutralTilt); Log.LogInfo("[Bed] she asks: shall we get going? (nod or shake your head)");
                int answer = 0; float hint = 5f;
                for (float t = 0f; t < BcWait && answer == 0; t += Time.deltaTime)
                {
                    if (!BedStill(g) || BedStir()) { _bcAsk = false; yield break; }
                    cam = Camera.main;
                    if (cam != null && Time.timeScale > 0f)
                    {
                        _bcLook = cam.transform.eulerAngles;
                        if (t < 1f) { _beNod.Reset(); _beShake.Reset(); }
                        else { int nods = _beNod.Add(_bcLook.x), shakes = _beShake.Add(_bcLook.y); if (nods >= Swings || shakes >= Swings) answer = nods >= Swings && nods >= shakes ? 1 : -1; }
                        if (t > hint) { hint += 5f; TinyNodYes(1.2f); }
                    }
                    yield return null;
                }
                _bcAsk = false; Log.LogInfo("[Bed] " + (answer > 0 ? "you nod: up" : answer < 0 ? "you shake your head: a while longer" : "no answer: up")); if (answer != 0) { Found("nod"); AskHush(); }
                if (answer >= 0)
                {
                    if (answer > 0) { TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 4f); BeSay(new[] { "EVENT_FMASSAGE_TENSIONBROKE_FAULT_8" }, DialogueExpression.OpenSmile); }   // Come on, let's get moving again!
                    for (float t = 0f; t < (answer > 0 ? 1.5f : 0f); t += Time.deltaTime) yield return null;
                    yield break;
                }
                BeSay(new[] { BmStay[round % BmStay.Length] }, DialogueExpression.Smile); TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 6f);
                _bcHand = _bcOn; wait = Random.Range(18f, 26f);
            }
        }

        private const float BvSide = 60f, BvUp = 38f; private Vector2 _bvWas; private bool _bvHas;   // how far you can look round from the pillow (degrees)
        /// <summary>LateUpdate: lying there you can look about, as far as a head on a pillow turns. (Your nods show in it too.)</summary>
        private void BedLookTick()
        {
            var cam = Camera.main; if (cam == null || !_bsOn) { _bvHas = false; if (_bsW <= 0f) _bcView = Vector2.zero; return; }
            Vector2 now = cam.transform.eulerAngles, d = _bvHas ? new Vector2(Mathf.DeltaAngle(_bvWas.x, now.x), Mathf.DeltaAngle(_bvWas.y, now.y)) : Vector2.zero; _bvWas = now; _bvHas = true;
            if (_bsShut) { _bcView = Vector2.MoveTowards(_bcView, Vector2.zero, 40f * Time.deltaTime); return; }   // (asleep: back to the middle)
            if (Mathf.Abs(d.x) > 40f || Mathf.Abs(d.y) > 60f) return;   // (that wasn't your mouse)
            _bcView = new Vector2(Mathf.Clamp(_bcView.x + d.x, -BvUp, BvUp), Mathf.Clamp(_bcView.y + d.y, -BvSide, BvSide));
            if (_mxNearTo >= MxKiss) _bcView *= Mathf.Exp(-3f * Time.deltaTime);   // (for the kiss: to her)
        }
        private Quaternion BedNodView() => _bcView == Vector2.zero ? Quaternion.identity : Quaternion.Euler(_bcView.x, _bcView.y, 0f);

        /// <summary>Her arms while she lies on her side; the clip leaves one hand in the air before her face and the other arm inside her body. Here the arm she lies on
        /// rests on the bed between you, palm down, and the upper one along her side, the hand on her hip (from there it goes to your hair).</summary>
        private void BedRestArm(Giantess g, float w, bool top1)
        {
            if (w <= 0f || _bsSeat.bed == null) return;
            var bed = _bsSeat.bed; float sx = Mathf.Sign(bed.InverseTransformPoint(_bsSeat.p).x); bool rh = sx > 0f == top1; var an = g.animator;
            var upper = an.GetBoneTransform(rh ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm); var lower = an.GetBoneTransform(rh ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm); var hand = an.GetBoneTransform(rh ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            var mid = an.GetBoneTransform(rh ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal); var index = an.GetBoneTransform(rh ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
            var little = an.GetBoneTransform(rh ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal) ?? an.GetBoneTransform(rh ? HumanBodyBones.RightRingProximal : HumanBodyBones.LeftRingProximal); var head = an.GetBoneTransform(HumanBodyBones.Head);
            if (upper == null || lower == null || hand == null || mid == null || index == null || little == null || head == null) return;
            Vector3 top = -Flat(bed.forward).normalized, her = Flat(bed.right).normalized * sx, up = Vector3.up, f = mid.position - hand.position, palm = Vector3.Cross(index.position - little.position, f) * (rh ? -1f : 1f);
            if (f.sqrMagnitude < 1e-8f || palm.sqrMagnitude < 1e-14f) return;
            Vector3 at = head.position - her * 0.17f - top * 0.1f; at.y = _bsSeat.p.y + 0.06f;   // before her chin, on the bed
            Vector3 fingers = (top * 0.8f - her * 0.35f).normalized, elbow = -top - her * 0.5f - up * 0.3f;
            if (top1)
            {
                var leg = an.GetBoneTransform(rh ? HumanBodyBones.RightUpperLeg : HumanBodyBones.LeftUpperLeg); if (leg == null) return;
                at = leg.position + up * 0.11f + top * 0.03f - her * 0.02f; fingers = (-top - her * 0.35f - up * 0.15f).normalized; elbow = up + her * 0.6f;
            }
            Quaternion rot = Quaternion.LookRotation(fingers, -up) * Quaternion.Inverse(Quaternion.LookRotation(f, palm)) * hand.rotation;
            SolveArm(upper, lower, hand, Vector3.Lerp(hand.position, at, w), Quaternion.Slerp(hand.rotation, rot, w));
            SwingElbow(upper, lower, hand, elbow, w);
            if (_debug.Value && top1 && w > 0.99f && Time.time > _brLog) { _brLog = Time.time + 6f; Log.LogInfo($"[Bed] her upper arm rests: {Vector3.Distance(upper.position, at):0.00} m to her hip, hand {hand.position.y - _bsSeat.p.y:0.00} above the bed"); }
        }

        /// <summary>LateUpdate, after her head: her upper arm reaches over and strokes your hair.</summary>
        private void BedCaress(Giantess g)
        {
            float dt = Time.deltaTime; if (!_bsOn) _bcOn = _bcHand = _bcAsk = false; _bcNear = false;
            _bcW = Mathf.MoveTowards(_bcW, _bcOn ? 1f : 0f, dt / 2f);
            if (_bcOn && _bcHand && Time.time >= _bcFace && !(DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress)) { _bcFace = Time.time + 0.4f; TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 1.5f); }   // (she keeps smiling)
            { float rest = Mathf.SmoothStep(0f, 1f, _bcW) * Mathf.SmoothStep(0f, 1f, _slTurn) * _slDown; BedRestArm(g, rest, false); BedRestArm(g, rest, true); }
            bool reach = _bcOn && _bcHand && _slTurn > 0.95f && _bcW >= 1f;
            _bcArm = Mathf.MoveTowards(_bcArm, reach ? 1f : 0f, dt / (reach ? 1.4f : 1f)); if (_bcArm <= 0f || _bsSeat.bed == null) { _bcT = 0f; return; }
            var bed = _bsSeat.bed; float sx = Mathf.Sign(bed.InverseTransformPoint(_bsSeat.p).x); bool rh = sx > 0f; var an = g.animator;   // (she faces -x: her right arm is the upper one)
            var upper = an.GetBoneTransform(rh ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm); var lower = an.GetBoneTransform(rh ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm); var hand = an.GetBoneTransform(rh ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            var mid = an.GetBoneTransform(rh ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal); var index = an.GetBoneTransform(rh ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
            var little = an.GetBoneTransform(rh ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal) ?? an.GetBoneTransform(rh ? HumanBodyBones.RightRingProximal : HumanBodyBones.LeftRingProximal);
            if (upper == null || lower == null || hand == null || mid == null || index == null || little == null) return;

            float w = Mathf.SmoothStep(0f, 1f, _bcArm), was = _bcT; if (_bcArm >= 1f) _bcT = Mathf.Repeat(_bcT + dt, BcRound);
            if (_bcArm >= 1f && reach) { _bcNear = true; if (was == 0f || _bcT < was) { _petNear = true; PetRustle(Random.Range(0.45f, 0.7f) * (1f - 0.5f * _bsK), 1f); } }
            float turn = _bcT / BcRound * 2f * Mathf.PI, cos = Mathf.Cos(turn), sin = Mathf.Sin(turn);
            Vector3 top = -Flat(bed.forward).normalized, her = Flat(bed.right).normalized * sx, up = Vector3.up;
            // small slow rounds on your hair, wide along it, narrow across
            Vector3 p = _bsEye + top * (0.1f + 0.035f * cos) + up * (0.1f + 0.006f * sin) + her * (0.01f + 0.015f * sin), skull = _bsEye - her * 0.09f + top * 0.02f;
            Vector3 fingers = (-her + top * 0.3f - up * 0.2f).normalized, f = mid.position - hand.position, palm = Vector3.Cross(index.position - little.position, f) * (rh ? -1f : 1f);
            if (f.sqrMagnitude < 1e-8f || palm.sqrMagnitude < 1e-14f) return;
            Quaternion rot = Quaternion.LookRotation(fingers, skull - p) * Quaternion.Inverse(Quaternion.LookRotation(f, palm)) * hand.rotation;
            Vector3 wrist = p - fingers * f.magnitude * 0.7f;
            float reachable = Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position), far = Vector3.Distance(upper.position, wrist);
            if (_debug.Value && _bcArm >= 1f && was > 0f && _bcT < was) Log.LogInfo($"[Bed] her {(rh ? "right" : "left")} hand on your hair: {far:0.00} m from her shoulder, her arm is {reachable:0.00} long; her head {Vector3.Distance(an.GetBoneTransform(HumanBodyBones.Head).position, _bsEye):0.00} m from your eyes; she slid {_bcSlide:0.00} m");
            SolveArm(upper, lower, hand, Vector3.Lerp(hand.position, wrist, w), Quaternion.Slerp(hand.rotation, rot, w));
            SwingElbow(upper, lower, hand, -top + up * 0.4f, 0.6f * w);
        }
    }
}
