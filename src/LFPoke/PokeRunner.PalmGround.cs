using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// What is under your feet up there: the skin of her palms and fingers, from the joints of her hands as they are in this frame. Two hands side by side, or one alone
    /// once she is big enough: the one you stand on. You can walk to the edge of it, but not into the air between her arms.
    /// </summary>
    public partial class PokeRunner
    {
        private const float GpOneFrom = 22f;   // her hip height in metres: from here on one palm is room enough
        private const float GpFoot = 0.2f, GpRest = 1.4f;   // your feet stay this far from the edge (metres); seconds for her other hand to come or go
        private static readonly float[] GpFlesh = { 0.018f, 0.017f, 0.010f, 0.010f, 0.009f }, GpWide = { 0.018f, 0.024f, 0.028f, 0.025f, 0.013f };   // heel of the hand, palm, knuckles, two finger joints: her skin above the bones, half the width there (hip heights)

        private readonly Vector3[] _ggAt = new Vector3[10];   // these five, left hand then right: sideways, height, forward from the middle of the palm that carries you (hip heights)
        private bool _ggBoth, _ggOk, _gpMiddle; private float _paOne, _gpTip;   // _paOne: 0 both hands, 1 one alone

        /// <summary>Both hands, or only the one you stand on: she is big enough, and isn't growing just now.</summary>
        private void GpHands(Giantess g)
        {
            bool one = HhOn && _hhG == g ? _hhStep != Hh.Hold : (HipUnit(g) >= GpOneFrom || HpOneHand) && !IsGrowing(g);   // (a house in the other hand: both together, once she has it)
            if (_gpArm <= 0f) { _paOne = one ? 1f : 0f; _ggOk = false; return; }   // her arms are only coming up
            if (one && _paOne <= 0f && _ggOk && Time.deltaTime > 0f)
            {
                Vector3 c = _ggAt[_gpLeft ? 6 : 1]; var other = new Vector2(c.x, c.z); _gpMiddle = false;
                if ((_gpWalk - other).sqrMagnitude < _gpWalk.sqrMagnitude) { _gpWalk -= other; _gpLeft = !_gpLeft; }
                Log.LogInfo($"[Palm] one hand will do now: her {(_gpLeft ? "left" : "right")}");
            }
            _paOne = Mathf.MoveTowards(_paOne, one ? 1f : 0f, Time.deltaTime / GpRest);
        }

        /// <summary>LateUpdate, her arms posed: where you stand. feet: on her hand as the animation has it, for as long as her arms aren't up; foot: the room your feet need (hip heights).</summary>
        private Vector3 GpStand(Vector3 feet, Vector3 f, float arm, float foot, float u)
        {
            Vector3 r = Vector3.Cross(Vector3.up, f); _ggOk = false;
            for (int h = 0; h < 2; h++)
            {
                Transform ha = _paT[4 * h + 3]; if (ha == null) return feet;
                for (int k = 0; k < 3; k++)
                {   // the middle of her hand runs between the middle and the ring finger
                    Transform m = _pfT[12 * h + 3 + k], n = _pfT[12 * h + 6 + k]; if (m == null) return feet;
                    _ggAt[5 * h + 2 + k] = n == null ? m.position : (m.position + n.position) * 0.5f;
                }
                _ggAt[5 * h] = Vector3.Lerp(ha.position, _ggAt[5 * h + 2], 0.22f); _ggAt[5 * h + 1] = Vector3.Lerp(ha.position, _ggAt[5 * h + 2], 0.7f);
            }
            int own = _gpLeft ? 0 : 5, other = 5 - own; Vector3 o = _ggAt[own + 1];
            for (int i = 0; i < 10; i++) { Vector3 d = _ggAt[i] - o; _ggAt[i] = new Vector3(Vector3.Dot(d, r) / u, d.y / u + GpFlesh[i % 5], Vector3.Dot(d, f) / u); }
            _ggOk = true; _ggBoth = _paOne <= 0f;
            if (_gpMiddle) { Vector3 c = _ggBoth ? (_ggAt[own + 1] + _ggAt[own + 2] + _ggAt[other + 1] + _ggAt[other + 2]) * 0.25f : Vector3.zero; _gpWalk = new Vector2(c.x, c.z); }
            Vector2 inside = GpInside(_gpWalk, foot, out float high, out _gpTip); _gpWalk = Vector2.MoveTowards(_gpWalk, inside, 0.07f * Time.deltaTime);   // (her other hand has gone from under you: onto this one)
            return Vector3.Lerp(feet, o + (r * _gpWalk.x + f * _gpWalk.y + Vector3.up * high) * u, arm);
        }

        /// <summary>A step on her palms (hip heights): to the edge, not over it; out there already, only back.</summary>
        private void GpStep(Vector2 step, float foot)
        {
            if (!_ggOk || step.sqrMagnitude <= 0f) return;
            _gpMiddle = false; Vector2 to = _gpWalk + step, now = GpInside(_gpWalk, foot, out _, out _), then = GpInside(to, foot, out _, out _);
            _gpWalk = (now - _gpWalk).sqrMagnitude < 1e-9f ? then : (then - to).sqrMagnitude < (now - _gpWalk).sqrMagnitude ? to : _gpWalk;
        }

        /// <summary>The nearest spot with her hand under you. high: her skin there; tip: 0 at the heel of her hand, 1 at her fingertips.</summary>
        private Vector2 GpInside(Vector2 p, float foot, out float high, out float tip)
        {
            float best = float.MaxValue, y = 0f, along = 0f; Vector2 at = p; bool on = false; int own = _gpLeft ? 0 : 5, other = 5 - own;
            void Try(int a, int b, float t0, float t1, float wide = 1f)
            {
                Vector3 from = _ggAt[a], to = _ggAt[b]; Vector2 s = new Vector2(from.x, from.z), d = new Vector2(to.x, to.z) - s;
                float t = Mathf.Clamp01(Vector2.Dot(p - s, d) / Mathf.Max(d.sqrMagnitude, 1e-9f)); Vector2 n = s + d * t; float room = Mathf.Max(0.003f, wide * Mathf.Lerp(GpWide[a % 5], GpWide[b % 5], t) - foot), far = (p - n).magnitude; if (far - room >= best) return;
                best = far - room; on = far <= room; y = Mathf.Lerp(from.y, to.y, t); along = Mathf.Lerp(t0, t1, t); at = on ? p : n + (p - n) * (room / far);
            }
            for (int k = 0; k < 4; k++) { Try(own + k, own + k + 1, k * 0.25f, k * 0.25f + 0.25f); if (_ggBoth) Try(other + k, other + k + 1, k * 0.25f, k * 0.25f + 0.25f); }
            if (_ggBoth && !on)
            {   // side by side her hands close between the middle of the palms and her little fingers; behind and before that there is a gap
                bool Left(int a, int b) { Vector3 q = _ggAt[a], e = _ggAt[b]; return (e.x - q.x) * (p.y - q.z) - (e.z - q.z) * (p.x - q.x) > 0f; }
                bool s0 = Left(own + 1, own + 3); if (Left(own + 3, other + 3) == s0 && Left(other + 3, other + 1) == s0 && Left(other + 1, own + 1) == s0) at = p;
                else { Try(own + 1, other + 1, 0.25f, 0.25f, 0f); Try(own + 3, other + 3, 0.75f, 0.75f, 0f); }
            }
            high = y; tip = along; return at;
        }
    }
}
