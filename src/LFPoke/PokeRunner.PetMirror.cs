using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// The headpat with her other hand: the game only has it right-handed. Walk over to her left and she lets go,
    /// her arms swap roles (the right one rests, the left one pats, exactly mirrored) and she reaches for you again.
    /// </summary>
    public partial class PokeRunner
    {
        private const float PetSwapAngle = 8f;   // this far past her middle, so she doesn't dither in front of it
        private bool _petLeft;                   // the hand she uses / is changing to
        private float _petSide, _petSwapT;       // 0 = arms as animated, 1 = mirrored; how long you have been on the other side
        private HumanPoseHandler _mirPose; private Animator _mirFor; private HumanPose _mirP;
        private static int[] _mirPairs;          // arm and finger muscles, left and right alternating
        private Transform[] _mirAll, _mirArms; private Vector3[] _mirPos; private Quaternion[] _mirRot, _mirNew;

        private bool PetSwapping => !_petLap && !Mathf.Approximately(_petSide, _petLeft ? 1f : 0f);

        private void PetMirrorReset() { _petLeft = false; _petSide = _petSwapT = 0f; _mirPose?.Dispose(); _mirPose = null; _mirFor = null; }

        /// <summary>LateUpdate, before her hand is laid on your head: pick the hand, and mirror her arms for the left one.</summary>
        private void PetMirror(Giantess g, PlayerDriver pl)
        {
            if (_petLap) return;
            if (_petReach && pl != null)
            {
                Vector3 d = pl.transform.position - g.transform.position; d.y = 0f;
                Vector3 f = g.transform.forward; f.y = 0f;
                float a = Vector3.SignedAngle(f, d, Vector3.up);   // to her right: positive
                bool other = _petLeft ? a > PetSwapAngle : a < -PetSwapAngle;
                _petSwapT = other ? _petSwapT + Time.deltaTime : 0f;
                if (_petSwapT > 0.4f && !PetSwapping)
                {
                    _petLeft = !_petLeft; _petSwapT = 0f;
                    Log.LogInfo($"[PetYou] you are on her other side: her {(_petLeft ? "left" : "right")} hand");
                }
            }
            else if (!_petReach) _petLeft = false;   // she gets up: back to her own pose
            if (_petW <= 0f || !PetSwapping) { float s0 = _petSide; _petSide = Mathf.MoveTowards(_petSide, _petLeft ? 1f : 0f, Time.deltaTime * 1.6f); if (s0 != _petSide) _petMeanOn = _petGoalOn = false; }
            if (_petSide <= 0f) return;

            var an = g.animator;
            if (_mirFor != an && !MirrorSetup(an)) { _petLeft = false; _petSide = 0f; return; }
            for (int i = 0; i < _mirAll.Length; i++) { _mirPos[i] = _mirAll[i].localPosition; _mirRot[i] = _mirAll[i].localRotation; }
            try
            {
                _mirPose.GetHumanPose(ref _mirP);
                for (int i = 0; i < _mirPairs.Length; i += 2) { float m = _mirP.muscles[_mirPairs[i]]; _mirP.muscles[_mirPairs[i]] = _mirP.muscles[_mirPairs[i + 1]]; _mirP.muscles[_mirPairs[i + 1]] = m; }
                _mirPose.SetHumanPose(ref _mirP);
                for (int i = 0; i < _mirArms.Length; i++) _mirNew[i] = _mirArms[i].localRotation;
            }
            finally
            {   // only her arms are taken over: everything else stays exactly as animated
                for (int i = 0; i < _mirAll.Length; i++) { _mirAll[i].localPosition = _mirPos[i]; _mirAll[i].localRotation = _mirRot[i]; }
            }
            float k = Mathf.SmoothStep(0f, 1f, _petSide);
            for (int i = 0; i < _mirArms.Length; i++) _mirArms[i].localRotation = Quaternion.Slerp(_mirArms[i].localRotation, _mirNew[i], k);
        }

        private bool MirrorSetup(Animator an)
        {
            _mirPose?.Dispose(); _mirPose = null; _mirFor = null;
            if (an == null || an.avatar == null || !an.avatar.isHuman) return false;
            if (_mirPairs == null)
            {
                var names = HumanTrait.MuscleName; var l = new List<int>();
                for (int i = 0; i < names.Length; i++)
                {
                    if (!names[i].StartsWith("Left ", System.StringComparison.Ordinal)) continue;
                    string n = names[i].Substring(5);
                    bool arm = false;
                    foreach (var p in new[] { "Shoulder", "Arm", "Forearm", "Hand", "Thumb", "Index", "Middle", "Ring", "Little" }) arm |= n.StartsWith(p);
                    int r = arm ? System.Array.IndexOf(names, "Right " + n) : -1;
                    if (r >= 0) { l.Add(i); l.Add(r); }
                }
                _mirPairs = l.ToArray();
                Log.LogInfo($"[PetYou] mirrored arms: {l.Count / 2} muscle pairs");
            }
            var all = new List<Transform>(); var arms = new List<Transform>();
            for (var b = HumanBodyBones.Hips; b < HumanBodyBones.LastBone; b++)
            {
                var t = an.GetBoneTransform(b); if (t == null) continue;
                string n = b.ToString();
                if (n.EndsWith("Shoulder", System.StringComparison.Ordinal) || n.EndsWith("Arm", System.StringComparison.Ordinal) || n.EndsWith("Hand", System.StringComparison.Ordinal) || (b >= HumanBodyBones.LeftThumbProximal && b <= HumanBodyBones.RightLittleDistal)) arms.Add(t);
                // the bones and whatever sits between them and her root
                for (var p = t; p != null && p != an.transform.parent; p = p.parent) if (!all.Contains(p)) all.Add(p); else break;
            }
            _mirAll = all.ToArray(); _mirArms = arms.ToArray();
            _mirPos = new Vector3[_mirAll.Length]; _mirRot = new Quaternion[_mirAll.Length]; _mirNew = new Quaternion[_mirArms.Length];
            _mirPose = new HumanPoseHandler(an.avatar, an.transform); _mirP = new HumanPose(); _mirFor = an;
            return _mirPairs.Length > 0;
        }
    }
}
