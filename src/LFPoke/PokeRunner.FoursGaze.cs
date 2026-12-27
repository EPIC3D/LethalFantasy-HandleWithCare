using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// On all fours her head follows you: the game only aims it while she speaks, otherwise it stays as the clip has it, looking ahead over you.
    /// Down to right under her chin and a little further back under herself, and to both sides; behind her or on her back you are out of sight. Her eyes and her face: PokeRunner.FoursFace.cs.
    /// </summary>
    public partial class PokeRunner
    {
        private const float FgzNear = 2.2f, FgzSide = 50f, FgzDown = 110f, FgzUp = 30f, FgzLevel = 0.5f;   // hip heights; degrees to the side, below and above level; how much less she nods for someone off to her side
        private const float FgzBehind = 0.35f, FgzNeck = 0.5f;   // hip heights behind her head she still sees you; how much of the turn her neck does
        private Giantess _fgzG; private Vector3 _fgzFace; private Vector2 _fgzNow, _fgzV, _fgzGoal; private bool _fgzOn;

        /// <summary>LateUpdate, right after her pose: hands, picks and the solid head see the turned head.</summary>
        private void FoursGaze()
        {
            var g = _foursG != null ? _foursG : _fgzG;
            if (g == null || g.animator == null) { _fgzG = null; _fgzOn = false; return; }
            var head = g.animator.GetBoneTransform(HumanBodyBones.Head); var neck = g.animator.GetBoneTransform(HumanBodyBones.Neck); var cam = Camera.main;
            if (head == null || cam == null) { _fgzG = null; _fgzOn = false; return; }
            bool was = _fgzOn;
            _fgzOn = FoursSees(g, head, cam.transform.position, was, out var goal);
            if (_fgzOn && !(was && _strokeG == g)) _fgzGoal = goal;   // your hand on her head or face: it keeps still for you
            if (_fgzG != g)
            {
                if (!_fgzOn || !MeshPick.MouthPoint(g, out var lip)) { _fgzOn = false; return; }
                _fgzFace = head.InverseTransformPoint(lip);   // where her face points, in the head's own space
            }
            Quaternion root = g.transform.rotation, back = Quaternion.Inverse(root);
            Vector3 face = back * (head.TransformPoint(_fgzFace) - head.position).normalized;
            var game = new Vector2(Mathf.Asin(Mathf.Clamp(face.x, -1f, 1f)), Mathf.Atan2(face.y, face.z)) * Mathf.Rad2Deg;   // as animated (or as the game aims it while she speaks)
            if (_fgzG != g) { _fgzG = g; _fgzNow = game; _fgzV = Vector2.zero; if (_debug.Value) Log.LogInfo($"[AllFours] she looks at you: from {game} to {_fgzGoal} (to the side, up)"); }
            _fgzNow = Vector2.SmoothDamp(_fgzNow, _fgzOn ? _fgzGoal : game, ref _fgzV, _fgzOn ? 0.4f : 0.6f, 140f);
            Vector2 by = _fgzNow - game;
            if (!_fgzOn && by.magnitude < 0.4f && _fgzV.magnitude < 3f) { _fgzG = null; return; }
            Quaternion turn = root * FgzTurn(_fgzNow) * Quaternion.Inverse(FgzTurn(game)) * back;
            Quaternion want = turn * head.rotation;
            if (neck != null) neck.rotation = Quaternion.Slerp(Quaternion.identity, turn, FgzNeck) * neck.rotation;
            head.rotation = want;
        }

        /// <summary>First the nod, then the turn around her own (nodded) neck: looking straight down, someone a little to the side is a small turn, not a twist of the whole head.</summary>
        private static Quaternion FgzTurn(Vector2 a) => Quaternion.AngleAxis(-a.y, Vector3.right) * Quaternion.AngleAxis(a.x, Vector3.up);

        private bool FoursSees(Giantess g, Transform head, Vector3 eye, bool was, out Vector2 goal)
        {
            goal = default;
            if (!FoursStill(g) || _mouthOpen || _eating || !PetYouFree(PlayerDriver.LocalPlayer) || FoursOnBack(g, out _)) return false;
            Vector3 d = Quaternion.Inverse(g.transform.rotation) * (eye - head.position); float u = HipUnit(g), more = was ? 1.25f : 1f;
            if (d.magnitude > FgzNear * more * u || d.z < -FgzBehind * more * u) return false;
            d.Normalize();
            float side = Mathf.Asin(Mathf.Clamp(d.x, -1f, 1f)) * Mathf.Rad2Deg, nod = Mathf.Atan2(d.y, d.z + FgzLevel * Mathf.Abs(d.x)) * Mathf.Rad2Deg;   // (behind her head: past straight down)
            goal = new Vector2(Mathf.Clamp(side, -FgzSide, FgzSide), Mathf.Clamp(nod, -FgzDown, FgzUp));
            return true;
        }
    }
}
