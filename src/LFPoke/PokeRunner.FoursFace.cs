using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// On all fours she isn't absent: while calm she smiles, her eyes follow you too (what her head leaves over, both eyes at the same angle),
    /// and when you look her in the face, or she strokes you, she now and then smiles with her eyes closed. Head down, looking at you under herself: always cheerful.
    /// A face from a touch, and her words, come first (they are events / dialogue, this is only her behaviour's face).
    /// </summary>
    public partial class PokeRunner
    {
        private const float FfUnder = 88f, FfSide = 32f, FfUpDown = 24f;   // degrees: nodding further down than this is looking under herself; how far her eyes turn
        private Giantess _ffG; private int _ffFace; private float _ffShutTill, _ffNext, _ffSeen, _ffK; private bool _ffUnder; private Vector2 _ffEye, _ffEyeV;
        private Giantess _ffEyesOf; private GiantessEye[] _ffEyes;

        /// <summary>LateUpdate: her head, then her eyes and face.</summary>
        private void FoursGazeAndFace() { FoursGaze(); FoursEyes(); FoursFace(); }

        private void FoursEyes()
        {
            var g = _foursG != null ? _foursG : _ffEyesOf; var cam = Camera.main; if (g == null || cam == null) { _ffK = 0f; _ffEyesOf = null; _ffEyes = null; return; }
            if (_ffEyesOf != g) { _ffEyesOf = g; _ffEyes = g.GetComponentsInChildren<GiantessEye>(true); _ffK = 0f; _ffEye = _ffEyeV = Vector2.zero; }
            bool see = _fgzOn && FoursStill(g) && _ffEyes.Length > 0;
            if (see)
            {   // (after her head has turned)
                Vector3 mid = Vector3.zero; foreach (var e in _ffEyes) { if (e == null) { _ffEyesOf = null; return; } mid += e.transform.position / _ffEyes.Length; }
                Vector3 d = _ffEyes[0].transform.InverseTransformDirection((cam.transform.position - mid).normalized); see = d.z > 0.2f;
                if (see) _ffEye = Vector2.SmoothDamp(_ffEye, new Vector2(Mathf.Clamp(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -FfSide, FfSide), Mathf.Clamp(Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) * Mathf.Rad2Deg, -FfUpDown, FfUpDown)), ref _ffEyeV, 0.12f);
            }
            _ffK = Mathf.MoveTowards(_ffK, see ? 1f : 0f, Time.deltaTime / 0.4f); if (_ffK <= 0f && _foursG == null) { _ffEyesOf = null; _ffEyes = null; }
        }

        /// <summary>For the eye patch: how far (k) her eyes are ours on all fours, and where to.</summary>
        internal static float FoursEyesOn(Giantess g, out float right, out float up)
        {
            right = up = 0f; var p = Instance; if (p == null || g == null || p._ffEyesOf != g || p._ffK <= 0f) return 0f;
            right = p._ffEye.x; up = p._ffEye.y; return Mathf.SmoothStep(0f, 1f, p._ffK);
        }

        private void FoursFace()
        {
            var g = _foursG;
            if (g != null && (_mouthOpen || _eating || _sadG == g || _dozeG == g)) { _ffFace = 0; return; }   // (that has its own face and clears it: ours comes back after it)
            if (g == null || !FoursStill(g) || MoodLevel(g) > 0) { FoursFaceOff(); return; }
            var head = g.animator.GetBoneTransform(HumanBodyBones.Head); var cam = Camera.main; if (head == null || cam == null) return; float now = Time.time;
            bool under = _fgzOn && _fgzGoal.y < -(_ffUnder ? FfUnder - 8f : FfUnder);
            bool seen = _fgzOn && Vector3.Angle(cam.transform.forward, head.position - cam.transform.position) < 16f; _ffSeen = seen ? _ffSeen + Time.deltaTime : 0f;
            if (under && !_ffUnder) { _ffShutTill = now + 1.6f; _ffNext = now + Random.Range(5f, 8f); if (_debug.Value) Log.LogInfo("[AllFours] she looks at you under herself: cheerful"); }
            _ffUnder = under;
            if ((under || _ffSeen > 0.7f || FoursHandUp) && now > _ffNext) { _ffShutTill = now + Random.Range(1.2f, 1.8f); _ffNext = now + Random.Range(5f, 9f); }
            int face = 1 + (under ? 2 : 0) + (now < _ffShutTill ? 1 : 0); if (face == _ffFace && _ffG == g) return;
            _ffG = g; _ffFace = face; var ex = g.expressionManager; if (ex == null) return;
            ex.mouthOverride.SetBehaviour(under ? ExpressionEnum.Happy : ExpressionEnum.MouthSmile);
            if (now < _ffShutTill) ex.eyeOverride.SetBehaviour(ExpressionEnum.Happy); else ex.eyeOverride.ClearBehaviour();
        }

        private void FoursFaceOff()
        {
            if (_ffFace == 0) return; _ffFace = 0; _ffUnder = false; _ffSeen = 0f; var ex = _ffG != null ? _ffG.expressionManager : null; _ffG = null; if (ex == null) return;
            ex.mouthOverride.ClearBehaviour(); ex.eyeOverride.ClearBehaviour();
        }
    }
}
