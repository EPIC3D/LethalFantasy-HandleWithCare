using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Her "no, no" and "more, please" (ApplyWary) while your hand is over her leg or foot: you don't see her head from there, so the foot says it too.
    /// No: the toes curl and the foot turns from side to side, in step with her head. Yes: the toes spread and the foot taps twice, with the two nods.
    /// </summary>
    public partial class PokeRunner
    {
        private const float FootNoTurn = 2.2f, FootNoMax = 20f, FootNoCurl = 22f;   // turn: times her head's angle, at most this many degrees; toes
        private const float FootYesTap = 9f, FootYesToes = 14f, FootYesFan = 6f;     // degrees
        private Giantess _ftG; private bool _ftLeft; private float _ftW, _noShakeNow;

        private void ApplyFootTalk()
        {
            bool spot = _gestSpot == (int)Spot.Leg || _gestSpot == (int)Spot.Foot;
            bool talking = _waryG != null && _gNo + _gYes > 0f;
            if (talking && spot && _ftW <= 0f && !FeetBusy(_waryG) && FootOfHand(_waryG, _pokeHit, out bool left))
            {
                if (_ftG != _waryG || _ftLeft != left) Log.LogInfo($"[FootTalk] {_waryG.dialogue?.character}: {(left ? "left" : "right")} foot says {(_gNo > 0f ? "no" : "more")}");
                _ftG = _waryG; _ftLeft = left;
            }
            if (_ftG == null) { _ftW = 0f; return; }
            bool on = talking && _waryG == _ftG && !FeetBusy(_ftG) && (spot || _gestSpot < 0 || _argW > 0f);
            _ftW = Mathf.MoveTowards(_ftW, on ? 1f : 0f, Time.deltaTime * (on ? 2.5f : 3f));
            if (_ftW <= 0f) { if (!on) _ftG = null; return; }
            var an = _ftG.animator; if (an == null) return;
            var foot = an.GetBoneTransform(_ftLeft ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            var toes = ToesOf(_ftG, _ftLeft);
            if (foot == null || toes == null) return;
            Vector3 along = toes.position - foot.position, side = Vector3.Cross(along, foot.up);   // (the axes of the usual toe curl)
            if (side.sqrMagnitude < 1e-10f) return;
            side.Normalize();
            Vector3 sole = Vector3.Cross(along, side).normalized;
            float w = Mathf.SmoothStep(0f, 1f, _ftW), kn = Mathf.SmoothStep(0f, 1f, _gNo) * w, ky = Mathf.SmoothStep(0f, 1f, _gYes) * w;
            bool standing = Plugin_Active.Poses.TryGetValue(_ftG, out Pose fp) && fp == Pose.Free;
            float footK = _ftG == _foursG ? 0.3f : 1f;   // on all fours she stands on her toes: the foot itself only a little

            float turn = Mathf.Clamp(_noShakeNow * FootNoTurn, -FootNoMax, FootNoMax) * w * footK;
            float ye = (Time.time - _yesNodAt) / YesNodSeconds;
            float tap = ye >= 0f && ye < 1f ? (ye < 0.5f ? 1f : 0.7f) * 0.5f * (1f - Mathf.Cos(ye * Mathf.PI * 4f)) * w : 0f;   // up and back down, twice: never into the ground

            var fan = ToeFan(foot, toes);
            foot.rotation = Quaternion.AngleAxis(turn, standing ? Vector3.up : sole) * Quaternion.AngleAxis(FootYesTap * tap * footK, side) * foot.rotation;
            toes.rotation = Quaternion.AngleAxis(FootYesToes * tap - FootNoCurl * kn, side) * toes.rotation;
            for (int i = 0; i < fan.Count; i++)
                if (fan[i] != null && ky > 0f) fan[i].rotation = Quaternion.AngleAxis((i - (fan.Count - 1) / 2f) * FootYesFan * ky, sole) * fan[i].rotation;
        }

        private bool FeetBusy(Giantess g) => _strokeG == g || _massG == g || LiftingFoot(g) || (Plugin_Active.Poses.TryGetValue(g, out Pose p) && p == Pose.Massage);

        /// <summary>Which of her legs is under your hand.</summary>
        private static bool FootOfHand(Giantess g, Vector3 hit, out bool left)
        {
            left = false;
            var an = g != null ? g.animator : null; if (an == null) return false;
            float l = LegDistance(an, hit, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes);
            float r = LegDistance(an, hit, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes);
            left = l < r;
            return Mathf.Min(l, r) < float.MaxValue;
        }

        private static float LegDistance(Animator an, Vector3 p, HumanBodyBones b0, HumanBodyBones b1, HumanBodyBones b2, HumanBodyBones b3)
        {
            float best = float.MaxValue; Transform prev = null;
            for (int i = 0; i < 4; i++)
            {
                var t = an.GetBoneTransform(i == 0 ? b0 : i == 1 ? b1 : i == 2 ? b2 : b3);
                if (t == null) continue;
                if (prev != null)
                {
                    Vector3 d = t.position - prev.position;
                    float k = d.sqrMagnitude > 1e-12f ? Mathf.Clamp01(Vector3.Dot(p - prev.position, d) / d.sqrMagnitude) : 0f;
                    best = Mathf.Min(best, (prev.position + d * k - p).sqrMagnitude);
                }
                prev = t;
            }
            return best;
        }
    }
}
