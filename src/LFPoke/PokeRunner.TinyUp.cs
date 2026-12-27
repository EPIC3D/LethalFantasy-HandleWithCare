using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo follows you, and you stand on a crate, a table, a wall: she can't get up there. She stops below, looks up and has something to say to that, instead of looking for a way for ever.
    /// As soon as you move she comes after you again.
    /// </summary>
    public partial class PokeRunner
    {
        private const float UpMin = 0.45f, UpNear = 3.5f, UpTry = 3f;   // higher than this over her feet (m); she is about below you; s without getting any further
        private bool _tuOn, _tuCame; private float _tuGoAt, _tuHeld = -99f, _tuLook, _tuSince, _tuSayAt, _tuSaid = -99f, _tuWhere = -99f; private Vector3 _tuYou, _tuGoWas; private int _tuRound, _tuStep;
        private static readonly (string, DialogueExpression)[][] UpLines = {
            One("AKIPO_DIALOGUE_IDLE_WALL_7", DialogueExpression.Shocked),       // Oh my goodness! How did you get up there?!
            One("AKIPO_DIALOGUE_IDLE_WALL_5", DialogueExpression.Smile),         // Impressive that you got up there
            One("AKIPO_DIALOGUE_IDLE_WALL_1", DialogueExpression.Happy),         // Hey look at you! Getting up higher
        };

        /// <summary>Every frame, from TinyWalkTick.</summary>
        private void UpThere(Giantess g, PlayerDriver pl, Vector3 at, float far, bool kiss)
        {
            float now = Time.time; if (pl == null) { _tuOn = false; return; } Vector3 you = pl.transform.position;
            if (_tuOn)
            {
                if (!_tmFollow && !_tuCame || _tmCome || Flat(you - _tuYou).magnitude > 0.8f || Mathf.Abs(you.y - _tuYou.y) > 0.4f && pl.controller.m_Grounded) { _tuOn = false; _tmNo = false; _tmPlan = _tmWait = 0f; return; }
                if (now < _tuSayAt || _tlRun != null || TmBusy || DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress) return;
                if (_tuStep == 0)
                {
                    _tuStep = 1; _tuSayAt = now + 22f; if (now - _tuSaid < 40f) return;   // (hopping up and down: not each time)
                    _tuSaid = now; int n = _tuRound++ % UpLines.Length; SayIdle(CharacterType.Akipo, UpLines[n], true); TinySmile(n == 0 ? ExpressionEnum.Shock : ExpressionEnum.Happy, n == 0 ? ExpressionEnum.MouthO : ExpressionEnum.MouthSmile, 4f);
                }
                else if (_tuStep == 1)
                {
                    _tuStep = 2; _tuSayAt = float.MaxValue; TinyShake(1.4f, 2f); TinySmile(ExpressionEnum.Smug, ExpressionEnum.MouthSmile, 4f);
                    SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_FOOTGRAB_HOLD_LONG_2", DialogueExpression.Smug), true);   // Like a cat, you climbed up, now you can't figure out how to get back down
                }
                return;
            }
            if (_tmGoing && now - _tuGoAt > UpTry) { bool still = Flat(at - _tuGoWas).magnitude < 0.7f; _tuGoAt = now; _tuGoWas = at; if (still) _tuHeld = now; }
            if (kiss || !(_tmFollow || _tmCome) || _tmGoal != null || you.y - at.y < UpMin || pl.footGrabbed || !pl.controller.m_Grounded) { _tuSince = now; return; }
            if ((you - _tuYou).magnitude > 0.5f) { _tuYou = you; _tuSince = now; }
            if (now - _tuSince < 1.5f || now < _tuLook) return; _tuLook = now + 0.5f;
            if (_tmGoing && _tuHeld < _tuSince && !_tmNo || far > UpNear && !_tmNo && _tuHeld < _tuSince) return;   // she is still on her way
            Vector3 goal = you; goal.y = TmFloor(you, you.y + 0.3f); if (TmClear(g, at, goal)) return;   // (just a slope)
            _tuOn = true; _tuCame = _tmCome; _tuYou = you; _tuStep = 0; _tuSayAt = now + 0.6f; _tmGoing = _tmCome = false; Log.LogInfo($"[Tiny] you are up there ({you.y - at.y:0.0} m, {far:0.0} m away): she waits below");
        }

        /// <summary>No way to you at all, and not because you are above her: where are you?</summary>
        private void UpWhere()
        {
            if (Time.time - _tuWhere < 90f || DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress) return; _tuWhere = Time.time;
            SayIdle(CharacterType.Akipo, One(Random.value < 0.5f ? "AKIPO_DIALOGUE_IDLE_INSIDEBUILDING_1" : "AKIPO_DIALOGUE_IDLE_INSIDEBUILDING_6", DialogueExpression.NeutralTilt), true);   // Where did you go? / You're not hiding from me, are you?
        }
    }
}
