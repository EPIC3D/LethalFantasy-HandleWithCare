using System.Collections;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo at her usual small size slaps you: you gave her a bottle she doesn't like (or poured the love potion over her) though you knew what it does. The first one of a kind never counts, nor what she took herself,
    /// knew and took from your hand, or a surprise. She waits till it has worn off and comes to you. Pat her meanwhile and she forgives you; step away in time and she misses. And she pushes you away if you keep holding out a bottle she has turned down. No clip: her arm and her back are turned here. Lobby only.
    /// </summary>
    public partial class PokeRunner
    {
        private const float SlHit = 0.66f, SlLen = 1.5f, SlNear = 1.35f;   // seconds: the hand is at your cheek, all of it; metres she reaches
        private Potion _slKind; private bool _slHand, _slPush; private float _slFrom, _slTill, _slTry, _slAt = -1f; private Vector3 _slCheek;

        private void SlReset() { _slKind = Potion.None; _slAt = -1f; _slHand = false; }

        /// <summary>From PotionTaken, before this one is counted. byHand: she drank it from your hand.</summary>
        private void SlNote(Potion k, bool self, bool byHand)
        {
            if (self || TinyG == null || k == Potion.None || k > Potion.Sneeze || k == Potion.Surprise) return; KnRead(); int before = _knCount[(int)k];
            bool bad = k == Potion.Love || (k == Potion.Tickle || k == Potion.Hiccup || k == Potion.Sneeze || k == Potion.Shrink) && KnLikes(k) < 0f;
            if (!bad || before < 1 || byHand && before >= KnKnown) return;   // (you didn't know yet; or she knew it and took it all the same)
            _slKind = k; _slFrom = Time.time + 6f; _slTill = Time.time + 60f; Log.LogInfo($"[Slap] {k}: you knew what it does ({before} before), she won't forget it");
        }

        private bool SlWorks(float now) => _poKind != Potion.None || _youSmall || _szMul != 1f || now < _loShame || now < (_slKind == Potion.Tickle ? _poTickle : _slKind == Potion.Hiccup ? _poHic : _slKind == Potion.Sneeze ? _poSneeze : _slKind == Potion.Love ? _poLove : 0f);

        /// <summary>Update, from PotionTick.</summary>
        private void SlTick(Giantess g)
        {
            if (_slKind == Potion.None) return; float now = Time.time;
            if (_knSoft >= 0.9f) { Log.LogInfo("[Slap] you patted her: forgiven"); _slKind = Potion.None; return; }
            if (SlWorks(now)) { _slFrom = now + 3f; _slTill = now + 60f; return; }
            if (now < _slFrom) return; if (now > _slTill) { Log.LogInfo("[Slap] never got near you: forgotten"); _slKind = Potion.None; TinyReply("hwc_angry", 0.5f, false); return; }
            var pl = PlayerDriver.LocalPlayer; if (_tgIdle) _tgStop = true;
            if (now < _slTry || TinyInArms || _tlRun != null || !TmFree() || InputTaken || !PetYouFree(pl) || pl.stunned || pl.killed || pl.playerScale.GetModifiedValue < 0.7f) return;
            Vector3 d = pl.transform.position - g.GetPosition();
            if (Flat(d).magnitude < 2.3f && Mathf.Abs(d.y) < 0.9f) { TmHalt(); _tmCome = false; var k = _slKind; _slKind = Potion.None; _tlRun = StartCoroutine(SlapRun(g, k)); return; }
            if (_tnFace < now + 0.5f) TinySmile(ExpressionEnum.Angry, ExpressionEnum.MouthI, 2f); _slTry = now + 1f; _tmCome = true; _poBrisk = Mathf.Max(_poBrisk, now + 2f);   // after you
        }

        private IEnumerator SlapRun(Giantess g, Potion k)
        {
            yield return null; var A = CharacterType.Akipo; AskHush(); TinySmile(ExpressionEnum.Angry, ExpressionEnum.MouthE, 12f); Log.LogInfo($"[Slap] she is cross with you ({k})");
            var turn = LvTurn(g, false); while (turn.MoveNext()) yield return turn.Current;
            SayIdle(A, new[] { ("AKIPO_DIALOGUE_ANGRY_REPEAT_4", DialogueExpression.Angry), ("AKIPO_DIALOGUE_ANGRY_REPEAT_3", DialogueExpression.Angry), ("AKIPO_DIALOGUE_ANGRY_REPEAT_1", DialogueExpression.Angry) }, true);   // Feels like you might be doing this on purpose / I really did expect better from you / Again with the unwise decisions
            for (float t = 0f; t < 1.8f; t += Time.deltaTime) yield return null;
            var strike = SlStrike(g, false); while (strike.MoveNext()) yield return strike.Current;
            if (g == null) { _tlRun = null; yield break; }
            _slAt = -1f; TinySmile(_slHand ? ExpressionEnum.Smug : ExpressionEnum.Angry, _slHand ? ExpressionEnum.MouthSmile : ExpressionEnum.MouthE, 5f);
            if (_slHand) SayIdle(A, One("AKIPO_DIALOGUE_EVENT_MOMMOMENT_PUNISH_1", DialogueExpression.Smug), true); else TinyShake(1.3f, 2f);   // Hehe… that's called discipline!
            for (float t = 0f; t < 2f; t += Time.deltaTime) yield return null;
            if (!_slHand) TinyReply("hwc_angry", 0.2f, false); _slHand = false; _tlRun = null;
        }

        /// <summary>One step up to you, and there it is. _slHand afterwards: did she get you?</summary>
        private IEnumerator SlStrike(Giantess g, bool push)
        {
            _slHand = false;
            _tmStop = 0.75f;   // the last step
            for (float t = 0f; t < 2f; t += Time.deltaTime) { if (t > 0.3f && !_tmGoing && _tmV <= 0f) break; yield return null; }
            _tmStop = -1f; for (float t = 0f; t < 1f && TmBusy; t += Time.deltaTime) yield return null;
            if (g == null || TmBusy || !SlReach(g, 0.4f)) { Log.LogInfo("[Slap] you went away"); yield break; }
            _slPush = push; _slAt = Time.time; _slCheek = Camera.main.transform.position; bool done = false;
            while (Time.time - _slAt < SlLen)
            {
                if (g == null) { _slAt = -1f; yield break; }
                var cam = Camera.main; float t = Time.time - _slAt; if (t < SlHit && cam != null)
                {
                    _slCheek = cam.transform.position; Vector3 d = Flat(_slCheek - g.GetPosition()); if (d.magnitude > 0.2f && t < SlHit - 0.2f) g.SetRotation(Quaternion.Slerp(g.GetRotation(), Quaternion.LookRotation(d), 1f - Mathf.Exp(-6f * Time.deltaTime)));
                }
                if (!done && t >= SlHit)
                {
                    done = true; var pl = PlayerDriver.LocalPlayer;
                    if (pl != null && SlReach(g, 0f))
                    {   // from her right to her left, and back
                        if (push) PlayTouch(TouchKey, _pokeSound.Value); else PlayTouch(SlapKey, _slapSound.Value); StartCamJolt(push ? 1.6f : 2.5f); Vector3 f = Flat(g.transform.forward).normalized;
                        try { pl.Knockup(push ? f : (f * 0.8f - g.transform.right * 0.6f).normalized, push ? 0.5f : 0.4f); } catch (System.Exception e) { Log.LogWarning("[Slap] " + e.Message); }
                        Log.LogInfo(push ? "[Slap] pushed" : "[Slap] slapped"); _slHand = true;
                    }
                    else { _slHand = false; Log.LogInfo("[Slap] missed: you stepped away"); }
                }
                yield return null;
            }
            _slAt = -1f;
        }

        /// <summary>From KnRefuse: you hold the same bottle out to her again and again. Away with you!</summary>
        private IEnumerator PushRun(Giantess g)
        {
            yield return null; TinySmile(ExpressionEnum.Angry, ExpressionEnum.MouthE, 6f); Log.LogInfo("[Slap] enough of that bottle: she pushes you away");
            var turn = LvTurn(g, false); while (turn.MoveNext()) yield return turn.Current;
            var strike = SlStrike(g, true); while (strike.MoveNext()) yield return strike.Current;
            if (g != null) { TinyShake(1.3f, 2f); TinySmile(ExpressionEnum.Angry, ExpressionEnum.MouthI, 4f); for (float t = 0f; t < 1.2f; t += Time.deltaTime) yield return null; TinyReply("hwc_angry", 0.2f, false); }
            _slHand = false; _tlRun = null;
        }

        private static bool SlReach(Giantess g, float more)
        {
            var cam = Camera.main; if (cam == null || g == null) return false; Vector3 d = cam.transform.position - g.GetPosition();
            return Flat(d).magnitude < SlNear + more && d.y > 0.6f && d.y < 2.4f && Vector3.Angle(Flat(g.transform.forward), Flat(d)) < 60f;
        }

        /// <summary>LateUpdate, on top of her animation: her arm out to the side, then across your cheek, her shoulders with it.</summary>
        private void SlapPose(Giantess g)
        {
            if (_slAt < 0f) return; float t = Time.time - _slAt; if (t > SlLen + 0.2f) { _slAt = -1f; return; }
            if (_slPush) { PushPose(g, t); return; }
            const float wound = 0.4f, go = 0.52f, through = 0.82f; var an = g.animator;
            float back = Mathf.SmoothStep(0f, 1f, t / wound), hit = Mathf.Clamp01((t - go) / (SlHit - go)), past = Mathf.Clamp01((t - SlHit) / (through - SlHit)), w = back * (1f - Mathf.SmoothStep(0f, 1f, (t - through) / (SlLen - through)));
            hit *= hit; past = 1f - (1f - past) * (1f - past);   // (quicker and quicker up to your cheek, then running out)
            float yaw = Mathf.Lerp(Mathf.Lerp(26f, -12f, hit), -28f, past) * w;
            foreach (var b in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest }) { var x = an.GetBoneTransform(b); if (x != null) x.rotation = Quaternion.AngleAxis(yaw * 0.5f, Vector3.up) * x.rotation; }
            Transform u = an.GetBoneTransform(HumanBodyBones.RightUpperArm), l = an.GetBoneTransform(HumanBodyBones.RightLowerArm), h = an.GetBoneTransform(HumanBodyBones.RightHand); if (u == null || l == null || h == null) return;
            Vector3 f = Flat(g.transform.forward).normalized, r = Vector3.Cross(Vector3.up, f), up = Vector3.up; float arm = (l.position - u.position).magnitude + (h.position - l.position).magnitude;
            Vector3 from = (r * 0.8f - f * 0.25f + up * 0.35f) * arm * 0.9f, cheek = Vector3.ClampMagnitude(_slCheek - up * 0.06f + r * 0.05f - f * 0.08f - u.position, arm * 0.96f), end = (-r * 0.55f + f * 0.6f + up * 0.1f) * arm * 0.95f;
            Vector3 at = past > 0f ? Vector3.Slerp(cheek, end, past) : Vector3.Slerp(from, cheek, hit); NiBend(u, l, h, Vector3.Lerp(h.position, u.position + at, w));
            // her hand flat, in line with her arm, the palm first
            Transform mid = an.GetBoneTransform(HumanBodyBones.RightMiddleProximal), one = an.GetBoneTransform(HumanBodyBones.RightIndexProximal), small = an.GetBoneTransform(HumanBodyBones.RightLittleProximal); if (mid == null || one == null || small == null) return;
            Quaternion was = h.rotation; h.rotation = Quaternion.FromToRotation(mid.position - h.position, h.position - l.position) * h.rotation; Vector3 axis = (mid.position - h.position).normalized, side = Vector3.Cross(one.position - h.position, small.position - h.position), want = Vector3.ProjectOnPlane(Vector3.Cross(up, at), axis);
            h.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(Vector3.ProjectOnPlane(side, axis), want, axis), axis) * h.rotation; h.rotation = Quaternion.Slerp(was, h.rotation, w);
        }

        /// <summary>Both hands: drawn back to her chest, then flat against yours.</summary>
        private void PushPose(Giantess g, float t)
        {
            const float wound = 0.35f, go = 0.45f, stay = 0.85f; var an = g.animator; float w = Mathf.SmoothStep(0f, 1f, t / wound) * (1f - Mathf.SmoothStep(0f, 1f, (t - stay) / (SlLen - stay))), hit = Mathf.Clamp01((t - go) / (SlHit - go)); hit *= hit;
            Vector3 f = Flat(g.transform.forward).normalized, r = Vector3.Cross(Vector3.up, f), up = Vector3.up;
            foreach (var b in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest }) { var x = an.GetBoneTransform(b); if (x != null) x.rotation = Quaternion.AngleAxis(Mathf.Lerp(-5f, 14f, hit) * 0.5f * w, r) * x.rotation; }
            foreach (bool left in new[] { true, false })
            {
                Transform u = an.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm), l = an.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm), h = an.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand); if (u == null || l == null || h == null) continue;
                float arm = (l.position - u.position).magnitude + (h.position - l.position).magnitude, side = left ? -1f : 1f; Vector3 from = (f * 0.35f - up * 0.3f + r * side * 0.12f) * arm, to = Vector3.ClampMagnitude(_slCheek - up * 0.36f - f * 0.1f + r * side * 0.12f - u.position, arm * 0.97f);
                NiBend(u, l, h, Vector3.Lerp(h.position, u.position + Vector3.Lerp(from, to, hit), w));
                Transform mid = an.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal), one = an.GetBoneTransform(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal), small = an.GetBoneTransform(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal); if (mid == null || one == null || small == null) continue;
                Quaternion was = h.rotation; h.rotation = Quaternion.FromToRotation(mid.position - h.position, up + f * 0.25f) * h.rotation; Vector3 axis = (mid.position - h.position).normalized, palm = -side * Vector3.Cross(one.position - h.position, small.position - h.position);
                h.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(Vector3.ProjectOnPlane(palm, axis), Vector3.ProjectOnPlane(f, axis), axis), axis) * h.rotation; h.rotation = Quaternion.Slerp(was, h.rotation, w);
            }
        }
    }
}
