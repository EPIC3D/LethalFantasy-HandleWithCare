using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo, and you take no notice of her though she is right there. First she comes round and waves (PokeRunner.SmallLife.cs); still nothing: she asks whether you are listening at all; then she stands before you with her arms crossed; then a push, or something small flies your way (PokeRunner.TinyThrow.cs);
    /// and then her head drops, she turns her back on you and sulks. Look at her for a moment (really: turn to her, a view that only happens to have her in it doesn't count) and all is well; once she sulks, go up to her and look at her, or stroke her head.
    /// Nobody comes: after a while she goes for a walk by herself. And if she has been walking after you for a good while without one look from you, something flies at your back at once. Prefix `_ig`.
    /// </summary>
    public partial class PokeRunner
    {
        private const float IgLooks = 1.4f, IgSulkLooks = 2.5f, IgNear = 3.2f, IgSulkFor = 90f, IgGone = 9f, IgTail = 50f;   // s you look at her; the same while she sulks, from this near (m); s she sulks; m: you have left; s of walking after you without a look
        private int _igLevel, _igSaid; private float _igTail, _igSeen, _igTailNext, _igAt, _igLook, _igMoveT; private bool _igBack, _igMade; private Coroutine _igRun; private Quaternion _igRot; private Vector3 _igPos;
        private bool IgOn => _igLevel > 0;
        private bool IgSulks => _igBack && _igRun != null && _igRun == _tlRun;

        private static readonly (string, DialogueExpression)[] IgAsk = {
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_ANGER_B_1", DialogueExpression.Frown),    // Are you even listening to me?
            ("AKIPO_DIALOGUE_RECOIL_START_REPEAT_1", DialogueExpression.NeutralTilt),              // Were you listening to me earlier?
        }, IgCross = {
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_ANGER_9", DialogueExpression.Sad),        // But it felt like you weren't really paying attention to me
            ("AKIPO_DIALOGUE_EVENT_NIGHTGOWN_QUICK_1_2", DialogueExpression.Frustrated),           // Why aren't you hopeless… you aren't even listening
        };

        private void IgReset() { _igLevel = 0; _igTail = 0f; _igBack = _igMade = false; _igLook = 0f; }
        /// <summary>From EvShowRun: she has come round and waved.</summary>
        private void IgStart() { _igLevel = 1; _igAt = Time.time + 16f; _igLook = 0f; }

        /// <summary>From EvTick, every frame: do you take notice of her?</summary>
        private void IgTick(Giantess g, Camera cam)
        {
            float now = Time.time, dt = Time.deltaTime; var c = cam.transform; if (Quaternion.Angle(c.rotation, _igRot) > 0.12f || (c.position - _igPos).magnitude > 0.004f) _igMoveT = now; if (dt > 0f) _htVel = Vector3.Lerp(_htVel, Vector3.ClampMagnitude(Flat(c.position - _igPos) / dt, 7f), 1f - Mathf.Exp(-8f * dt)); _igRot = c.rotation; _igPos = c.position;
            if (!IgOn) { IgBehind(g, cam); return; }
            if (TinyInArms || _loOn || _szMul != 1f || _poKind != Potion.None || _poSleepy || _tinyEnd) { IgReset(); return; }
            Vector3 to = g.GetPosition() + Vector3.up * 1.2f - c.position; float far = Flat(to).magnitude; bool looks = far < (_igLevel > 4 ? IgNear : 7f) && now - _igMoveT < 1.2f && Vector3.Angle(c.forward, to) < 15f;
            if (AqListens) { _igAt = Mathf.Max(_igAt, now + 5f); return; }   // (she waits for your answer)
            _igLook = looks ? _igLook + dt : Mathf.Max(0f, _igLook - dt * 0.5f);
            if (InputTaken) _igAt = Mathf.Max(_igAt, now + 8f);   // (you are reading something)
            bool well = _igLook > (_igLevel > 4 ? IgSulkLooks : IgLooks) || _tpTouch && _tpJoy > 0.8f || _tmCome; if (!well) { if (_igLevel > 4 && !IgSulks) IgReset(); return; }
            if (IgSulks) { _igMade = true; return; }   // (IgSulkRun does the rest)
            int was = _igLevel; IgReset(); _evShow = now + Random.Range(80f, 140f); Log.LogInfo($"[Ignored] you take notice of her (step {was})"); if (_igRun != null && _igRun == _tlRun) _tgStop = true;
            TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 4f); if (was > 1) TinyNodYes(1.4f);
            if (was > 2 && now - _htSaid > 8f) SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_GROW_END_65_1", DialogueExpression.Smile), true);   // I'll forgive you for staring
        }

        /// <summary>You walk and walk, she behind you, and not one look back.</summary>
        private void IgBehind(Giantess g, Camera cam)
        {
            float now = Time.time; var pl = PlayerDriver.LocalPlayer; if (pl == null || TinyInArms || !_tmFollow || _loOn || _szMul != 1f || _poKind != Potion.None || _tinyEnd || _tpTouch || _tmCome) { _igTail = 0f; return; }
            Vector3 to = g.GetPosition() + Vector3.up * 1.2f - cam.transform.position; float far = Flat(to).magnitude; _igSeen = far < 9f && Vector3.Angle(cam.transform.forward, to) < 24f ? _igSeen + Time.deltaTime : 0f; if (_igSeen > 0.5f) { _igTail = 0f; return; }
            if (_tmGoing && _tlRun == null && far < 16f) _igTail += Time.deltaTime;
            if (_igTail < IgTail || now < _igTailNext || far < 2f || far > 7f || _tlRun != null || !TmFree() || _tkGraph.IsValid() || _cuHers != null || InputTaken || !PetYouFree(pl) || pl.stunned || pl.killed || pl.playerScale.GetModifiedValue < 0.7f || DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress) return;
            if (HtWay(g.GetPosition() + Vector3.up * 1.5f, cam.transform.position - Vector3.up * 0.25f, g, out _)) return;
            Log.LogInfo($"[Ignored] {_igTail:0} s behind you, and not one look"); _igTail = 0f; _igTailNext = now + Random.Range(200f, 300f); TmHalt(); _igLevel = 4; _igLook = 0f; _igBack = _igMade = false; _igAt = now + 26f; _tgIdle = _tgStop = false; _igRun = _tlRun = StartCoroutine(HtNudgeRun(g, true));
        }

        /// <summary>From TinyActs, before anything of her own. True: she does something about it.</summary>
        private bool IgAct(Giantess g, Camera cam, float far, bool talk)
        {
            float now = Time.time; if (!IgOn || now < _igAt || talk || TmBusy || _tkGraph.IsValid() || InputTaken || _cuHers != null || _rpWantAt >= 0f || _tlKissAt >= 0f) return false;
            if (far > IgGone) { Log.LogInfo("[Ignored] you have gone"); IgReset(); return false; }
            _igLevel++; _igLook = 0f; _igMade = false; _igBack = _igLevel > 4; _igAt = now + (_igLevel == 2 ? 24f : 22f); _tgIdle = _igLevel != 4; _tgStop = false; _igRun = _tlRun = StartCoroutine(_igLevel == 4 ? HtNudgeRun(g, false) : _igBack ? IgSulkRun(g) : IgRun(g, _igLevel)); return true;
        }

        private IEnumerator IgRun(Giantess g, int step)
        {
            yield return null; var cam = Camera.main; if (g == null || cam == null) { _tgIdle = false; _tlRun = null; yield break; }
            Log.LogInfo(step == 2 ? "[Ignored] still nothing: are you listening?" : "[Ignored] she crosses her arms"); Vector3 d = g.GetPosition() - cam.transform.position;
            if (Vector3.Angle(Flat(cam.transform.forward), Flat(d)) > 25f || Flat(d).magnitude > 3.5f)
            {   // into your view
                var way = EvFront(g, cam); if (way != null) { Vector3 you = cam.transform.position; var walk = OwnWalk(g, way, Flat(you - way[way.Count - 1]).normalized, 10f, () => EvOn(g) && _igLevel == step); while (walk.MoveNext()) yield return walk.Current; }
            }
            if (!EvOn(g) || _igLevel != step || TmBusy) { _tgIdle = _tgStop = false; _tlRun = null; yield break; }
            var lines = step == 2 ? IgAsk : IgCross; var line = new[] { lines[_igSaid / 2 % lines.Length] }; _igSaid++;
            var act = TinyGestureRun(g, step == 2 ? "hwc_talk_c" : "hwc_angry", step == 2 ? ExpressionEnum.Serious : ExpressionEnum.Angry, step == 2 ? ExpressionEnum.MouthO : ExpressionEnum.MouthI, true, line); while (act.MoveNext()) yield return act.Current;   // (it frees _tlRun itself)
        }

        private IEnumerator IgSulkRun(Giantess g)
        {
            yield return null; var me = _tlRun; Log.LogInfo("[Ignored] she turns her back on you"); var pl = PlayerDriver.LocalPlayer;
            bool On() => g != null && pl != null && !_igMade && !_tmCome && TmFree() && _szMul == 1f && _poKind == Potion.None && !_tinyEnd && Flat(pl.transform.position - g.GetPosition()).magnitude < IgGone;
            var act = TinyGestureRun(g, "hwc_rejected", ExpressionEnum.Sad, ExpressionEnum.MouthO, true, null); while (act.MoveNext()) yield return act.Current; _tlRun = me; _tgIdle = true;
            if (On()) { var turn = LvTurn(g, true); while (turn.MoveNext()) yield return turn.Current; }
            float till = Time.time + IgSulkFor;
            while (On() && Time.time < till)
            {
                if (_tpTouch || TmBusy) { yield return null; continue; }   // (your hand on her: she waits what comes of it)
                TinySmile(Random.value < 0.5f ? ExpressionEnum.Sad : ExpressionEnum.Angry, ExpressionEnum.MouthI, 9f);
                act = TinyGestureRun(g, "hwc_angry", ExpressionEnum.Angry, ExpressionEnum.MouthI, false, null); while (act.MoveNext()) yield return act.Current; _tlRun = me; _tgIdle = true;
                for (float t = 0f, pause = Random.Range(3f, 6f); t < pause && On() && !_tpTouch; t += Time.deltaTime) yield return null;
            }
            bool made = _igMade, gone = !made && Time.time < till; IgReset(); _evShow = Time.time + Random.Range(120f, 200f);
            if (g == null) { _tgIdle = false; _tlRun = null; yield break; }
            if (made && TmFree())
            {
                Log.LogInfo("[Ignored] she has forgiven you"); for (float t = 0f; t < 6f && _tpTouch; t += Time.deltaTime) yield return null;
                if (TmFree() && !TmBusy) { var turn = LvTurn(g, false); while (turn.MoveNext()) yield return turn.Current; }
                TinySmile(ExpressionEnum.EmbarrasedMin, ExpressionEnum.MouthSmile, 6f); TinyNodYes(1.6f); SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_GROW_END_65_1", DialogueExpression.Smile), true);   // I'll forgive you for staring
            }
            else { Log.LogInfo(gone ? "[Ignored] you have gone, or something else came" : "[Ignored] nobody came: she goes for a walk by herself"); if (!gone) _swNext = Time.time + 1f; }
            TinyLookAt(null); _tgIdle = _tgStop = false; _igRun = null; _tlRun = null;
        }
    }
}
