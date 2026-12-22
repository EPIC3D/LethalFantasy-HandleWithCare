using UnityEngine;

namespace LFPoke
{
    /// <summary>On all fours her feet answer too: held up, the toes stir, now and then they curl, and the foot sways a little;
    /// stroked on the ground, the foot gives a small twitch with each stroke (the toes themselves: ApplyFootStroke).</summary>
    public partial class PokeRunner
    {
        private float _ftoeCurl, _ftoeNext, _ftoeUntil, _ftoeW;

        private void FoursToes(Giantess g, Life L)
        {
            if (g != _foursG || g.animator == null) return;
            float up = L.liftBack ? Mathf.SmoothStep(0f, 1f, L.liftW) : 0f;
            bool stroked = _footG == g && _strokeG == g && _strokeFoot && !_strokeLeg && _strokeMoved && up <= 0f && FoursStill(g);
            _ftoeW = Mathf.MoveTowards(_ftoeW, stroked ? 1f : 0f, Time.deltaTime * 2.5f);
            if (up <= 0f && (_ftoeW <= 0f || _footG != g)) { _ftoeCurl = 0f; _ftoeNext = 0f; return; }

            bool left = up > 0f ? L.liftLeft : _footLeft;
            var an = g.animator;
            var foot = an.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot); var shin = an.GetBoneTransform(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
            var toes = ToesOf(g, left);
            if (foot == null || shin == null || toes == null) return;
            Vector3 side = Vector3.Cross(toes.position - foot.position, foot.position - shin.position);   // across her foot
            if (side.sqrMagnitude < 1e-10f) return;
            side.Normalize();
            float t = Time.time;

            if (up <= 0f)
            {   // on the ground: only a little, her toes stand on it
                float tw = Mathf.Sin(_squirm * Mathf.PI) * (_footEnjoy ? 1.5f : 4f);
                foot.rotation = Quaternion.AngleAxis((tw + 1.5f * Mathf.Sin(t * 1.7f)) * _ftoeW, side) * foot.rotation;
                return;
            }

            // held up, free in the air
            foot.rotation = Quaternion.AngleAxis(4f * Mathf.Sin(t * 1.1f) * up, side) * Quaternion.AngleAxis(2.5f * Mathf.Sin(t * 0.7f + 1f) * up, (foot.position - shin.position).normalized) * foot.rotation;
            if (_ftoeNext <= 0f) _ftoeNext = t + 1f;   // the first curl soon after she lifts it
            if (t >= _ftoeNext) { _ftoeUntil = t + Random.Range(0.5f, 1.1f); _ftoeNext = _ftoeUntil + Random.Range(2.5f, 5.5f); }
            _ftoeCurl = Mathf.MoveTowards(_ftoeCurl, t < _ftoeUntil ? 1f : 0f, Time.deltaTime * 2.5f);
            float c = Mathf.SmoothStep(0f, 1f, _ftoeCurl), rest = 1f - c;
            Vector3 bend = Vector3.Cross(toes.position - foot.position, foot.up).normalized;   // (the axis and direction of the usual toe curl)
            if (bend.sqrMagnitude < 0.5f) return;
            toes.rotation = Quaternion.AngleAxis(-(22f * c + 5f * rest * Mathf.Sin(t * 1.6f)) * up, bend) * toes.rotation;
            var fan = ToeFan(foot, toes);
            Vector3 sole = Vector3.Cross(toes.position - foot.position, bend).normalized;
            for (int i = 0; i < fan.Count; i++)
                if (fan[i] != null)
                    fan[i].rotation = Quaternion.AngleAxis(6f * Mathf.Sin(t * (2.3f + i * 0.6f) + i * 1.9f) * rest * up, bend) * Quaternion.AngleAxis((i - (fan.Count - 1) / 2f) * 3f * rest * up, sole) * fan[i].rotation;
        }
    }
}
