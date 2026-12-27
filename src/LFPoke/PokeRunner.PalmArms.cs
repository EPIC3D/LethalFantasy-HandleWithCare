using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Her arms while you stand on her palms. They start from her own resting pose (never from the animation of the moment: that would wring them), elbows bent and
    /// away from her sides, hands close before her. They belong to her chest: turning, leaning and breathing carry them along, a little late and a little soft.
    /// Once she is big enough one hand will do (_paOne): the one you stand on; her other arm is her own again.
    /// </summary>
    public partial class PokeRunner
    {
        private const float PaOut = 32f, PaToe = 6f, PaToeOne = 28f, PaSide = 0.050f, PaSideOne = 0.05f, PaElbowRoll = 0.5f, PaClose = 3.5f;   // her elbows swing out (degrees), her hands point inward (both; one alone), her wrists from the middle (hip heights), the elbow's part of turning the palm up, her fingers lean together (degrees each)

        private static readonly HumanBodyBones[] PaBones = { HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand };
        private readonly Quaternion[] _paRest = new Quaternion[8], _paAnim = new Quaternion[8], _paOwn = new Quaternion[8]; private readonly Transform[] _paT = new Transform[8];
        private Vector3 _paFwd, _paAt, _paVel; private bool _paOn; private Giantess _paFade;
        private readonly Transform[] _pfT = new Transform[24]; private readonly Quaternion[] _pfWas = new Quaternion[24], _pfSet = new Quaternion[24]; private readonly bool[] _pfOurs = new bool[24];   // her fingers: index to little, three joints each, left then right

        /// <summary>She stands at rest: how her arms hang. And how each joint is turned in the pose her skin was made for (nothing wrung).</summary>
        private void PalmArmsRest(Animator an)
        {
            for (int i = 0; i < 8; i++) { _paOwn[i] = Quaternion.identity; _paT[i] = an.GetBoneTransform(PaBones[i]); if (_paT[i] != null) _paRest[i] = _paT[i].localRotation; }
            try { foreach (var b in an.avatar.humanDescription.skeleton) for (int i = 0; i < 8; i++) if (_paT[i] != null && _paT[i].name == b.name) _paOwn[i] = b.rotation; }
            catch (System.Exception e) { Log.LogWarning("[Palm] her joints: " + e.Message); }   // (her bones lie straight along her arms: none will nearly do)
            for (int i = 0; i < 24; i++) { _pfT[i] = an.GetBoneTransform((i < 12 ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal) + i % 12); _pfOurs[i] = false; }
            _paOn = false;
        }

        /// <summary>The way her chest faces (not her root: turning, her body goes ahead of it).</summary>
        private Vector3 PalmFwd(Giantess g) => _paOn ? _paFwd : Flat(g.transform.forward).normalized;

        private void PalmArms(Giantess g, float w)
        {
            _paFrame = Time.frameCount; var an = g.animator; float dt = Time.deltaTime, u = HipUnit(g), now = Time.time; var hips = an.GetBoneTransform(HumanBodyBones.Hips);
            for (int i = 0; i < 8; i++) if (_paT[i] == null && i % 4 != 0) return;
            if (hips == null) return;
            for (int i = 0; i < 8; i++) if (_paT[i] != null) { _paAnim[i] = _paT[i].localRotation; _paT[i].localRotation = _paRest[i]; }
            Vector3 sl = _paT[1].position, sr = _paT[5].position, mid = (sl + sr) * 0.5f, side = Flat(sr - sl);
            Vector3 face = side.sqrMagnitude > 1e-6f ? Vector3.Cross(side.normalized, Vector3.up) : g.transform.forward; if (Vector3.Dot(face, g.transform.forward) < 0f) face = g.transform.forward;
            float reach = (_paT[2].position - sl).magnitude + (_paT[3].position - _paT[2].position).magnitude;
            float swell = _swellG == g ? SwellMax() * Mathf.SmoothStep(0f, 1f, _swell) * Mathf.SmoothStep(0f, 1f, _swellShow) : 0f;
            // where her hands belong: before her belly, under her breasts; measured from her spine there, so that leaning doesn't push them into her
            Vector3 spine = Vector3.Lerp(mid, hips.position, 0.5f), at = new Vector3((mid.x + spine.x) * 0.5f, mid.y, (mid.z + spine.z) * 0.5f);
            if (!_paOn) { _paOn = true; _paFwd = face; _paAt = g.transform.InverseTransformPoint(at); _paVel = Vector3.zero; }
            _paFwd = Vector3.Slerp(_paFwd, face, 1f - Mathf.Exp(-6f * dt)).normalized;
            _paAt = Vector3.SmoothDamp(_paAt, g.transform.InverseTransformPoint(at), ref _paVel, 0.13f, float.MaxValue, Mathf.Max(dt, 1e-4f));   // (in her own space: her walking on isn't lagged, her bobbing is softened)
            Vector3 f = _paFwd, r = Vector3.Cross(Vector3.up, f), c = Vector3.Lerp(at, g.transform.TransformPoint(_paAt), 0.75f);
            float calm = BaseScale.TryGetValue(g, out float own) && g.scale > own ? Mathf.Sqrt(own / g.scale) : 1f;   // the bigger she is, the smaller her hands' own play: it is metres for you
            float breath = Mathf.Sin(now * 1.5f) * 0.006f * calm, drift = (Mathf.PerlinNoise(now * 0.25f, 3f) - 0.5f) * 0.02f * calm, bend = PaOut + 50f * swell;
            c += f * (0.44f * reach + (swell * 0.3f + drift * 0.5f) * u) - Vector3.up * (0.54f * reach - breath * u) + r * drift * u;
            c += HpRaise(g, f, reach);
            float one = Mathf.SmoothStep(0f, 1f, _paOne), wl = _gpLeft ? w : w * (1f - one), wr = _gpLeft ? w * (1f - one) : w, toe = Mathf.Lerp(PaToe, PaToeOne, one), apart = Mathf.Lerp(PaSide, PaSideOne, one) * u;
            c += LpHugPose(g, f, reach, u, ref toe, ref apart);
            float al = apart, ar = apart;
            if (_hhG == g && _hhArm > 0f)
            {   // a house on the other one: beside yours, near enough to walk over
                float hh = Mathf.SmoothStep(0f, 1f, _hhArm), far = w > 0f ? apart : 0.1f * u; if (_hhLeft) { wl = Mathf.Max(wl, hh); al = far; } else { wr = Mathf.Max(wr, hh); ar = far; }
            }
            _hhBend = Mathf.MoveTowards(_hhBend, HhBusy && _hhG == g && w > 0f ? 1f : 0f, dt / 0.8f);
            if (_hhBend > 0f)
            {   // she bends down for a house: you are held up and aside, clear of her knees
                float k = Mathf.SmoothStep(0f, 1f, _hhBend); c += Vector3.up * 0.2f * reach * k; if (_gpLeft) al += 0.12f * u * k; else ar += 0.12f * u * k;
            }
            if (wl > 0f) PalmArm(1, c - r * al, f, -r, true, toe, bend, an, wl); else PalmFingersOff(0, 12);
            if (wr > 0f) PalmArm(5, c + r * ar, f, r, false, toe, bend, an, wr); else PalmFingersOff(12, 24);
            for (int i = 0; i < 8; i++) if (_paT[i] != null) _paT[i].localRotation = Quaternion.Slerp(_paAnim[i], _paT[i].localRotation, i < 4 ? wl : wr);
            HpPokePose(g, u);
        }

        /// <summary>One arm from rest: hand level, palm up, wrist at this spot. The upper arm turns with the bend of the elbow; turning the palm up is shared by elbow and wrist, from where neither is wrung.</summary>
        private void PalmArm(int i, Vector3 wrist, Vector3 fwd, Vector3 outward, bool left, float toe, float bend, Animator an, float w)
        {
            Transform up = _paT[i], lo = _paT[i + 1], ha = _paT[i + 2];
            Transform mid = an.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal), index = an.GetBoneTransform(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal), little = an.GetBoneTransform(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal) ?? an.GetBoneTransform(left ? HumanBodyBones.LeftRingProximal : HumanBodyBones.RightRingProximal);
            if (mid == null || index == null || little == null) return;
            Vector3 u0 = lo.position - up.position, l0 = ha.position - lo.position; float a = u0.magnitude, b = l0.magnitude;
            Vector3 to = wrist - up.position, dir = to.normalized; float d = Mathf.Clamp(to.magnitude, Mathf.Abs(a - b) * 1.05f, 0.88f * (a + b)); wrist = up.position + dir * d;   // never stretched out
            float along = (a * a - b * b + d * d) / (2f * d), off = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            Vector3 low = Vector3.ProjectOnPlane(Vector3.down, dir).normalized, away = Vector3.Cross(dir, low); if (Vector3.Dot(away, outward) < 0f) away = -away;
            Vector3 elbow = up.position + dir * along + (low * Mathf.Cos(bend * Mathf.Deg2Rad) + away * Mathf.Sin(bend * Mathf.Deg2Rad)) * off;
            Vector3 u1 = elbow - up.position, l1 = wrist - elbow, n0 = Vector3.Cross(u0, l0), n1 = Vector3.Cross(u1, l1);
            Quaternion turn = n0.magnitude > 0.06f * a * b && n1.magnitude > 0.06f * a * b
                ? Quaternion.LookRotation(u1, n1) * Quaternion.Inverse(Quaternion.LookRotation(u0, n0)) : Quaternion.FromToRotation(u0, u1);
            up.rotation = turn * up.rotation;
            lo.localRotation = _paOwn[i + 1]; ha.localRotation = _paOwn[i + 2];
            lo.rotation = Quaternion.FromToRotation(ha.position - lo.position, wrist - lo.position) * lo.rotation;
            Vector3 Palm() => Vector3.Cross(index.position - little.position, mid.position - ha.position) * (left ? 1f : -1f);
            Vector3 bone = (ha.position - lo.position).normalized, p0 = Vector3.ProjectOnPlane(Palm(), bone), p1 = Vector3.ProjectOnPlane(Vector3.up, bone);
            if (p0.sqrMagnitude > 1e-14f && p1.sqrMagnitude > 1e-6f) lo.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(p0, p1, bone) * PaElbowRoll, bone) * lo.rotation;
            Vector3 a1 = mid.position - ha.position, p2 = Palm(); if (a1.sqrMagnitude < 1e-12f || p2.sqrMagnitude < 1e-16f) return;
            ha.rotation = Quaternion.LookRotation(fwd * Mathf.Cos(toe * Mathf.Deg2Rad) - outward * Mathf.Sin(toe * Mathf.Deg2Rad), Vector3.up) * Quaternion.Inverse(Quaternion.LookRotation(a1, p2)) * ha.rotation;
            PalmFingers(left ? 0 : 12, Flat(mid.position - ha.position).normalized, w);
        }

        /// <summary>An open hand: her fingers laid out flat and close together (no gaps to stand over), their tips a little up.</summary>
        private void PalmFingers(int from, Vector3 fwd, float w)
        {
            for (int i = from; i < from + 12; i++)
            {   // back to what the animation gave them (if it doesn't move them: to what they were), then ours on top
                var t = _pfT[i]; if (t == null) continue;
                if (_pfOurs[i] && t.localRotation == _pfSet[i]) t.localRotation = _pfWas[i]; else _pfWas[i] = t.localRotation;
            }
            for (int f = 0; f < 4; f++)
            {
                Transform a = _pfT[from + 3 * f], b = _pfT[from + 3 * f + 1], c = _pfT[from + 3 * f + 2]; if (a == null || b == null) continue;
                Vector3 way = Flat(b.position - a.position); if (way.sqrMagnitude < 1e-12f) continue; way = Quaternion.AngleAxis((1.5f - f) * PaClose * (from == 0 ? 1f : -1f), Vector3.up) * fwd;
                Vector3 Up(float deg) => way * Mathf.Cos(deg * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(deg * Mathf.Deg2Rad);
                Lay(a, b.position - a.position, Up(4f), w); if (c == null) continue;
                Vector3 along = Quaternion.Inverse(b.rotation) * (c.position - b.position); Lay(b, c.position - b.position, Up(12f), w);
                Lay(c, c.childCount > 0 && (c.GetChild(0).position - c.position).sqrMagnitude > 1e-10f ? c.GetChild(0).position - c.position : c.rotation * along, Up(22f), w);
            }
            if (_hhFist > 0f && from == (_hhLeft ? 0 : 12)) HhFingers(from, fwd);
            for (int i = from; i < from + 12; i++) if (_pfT[i] != null) { _pfSet[i] = _pfT[i].localRotation; _pfOurs[i] = true; }
        }
        private void PalmFingersOff(int from = 0, int to = 24) { for (int i = from; i < to; i++) { if (_pfOurs[i] && _pfT[i] != null && _pfT[i].localRotation == _pfSet[i]) _pfT[i].localRotation = _pfWas[i]; _pfOurs[i] = false; } }
        private static void Lay(Transform t, Vector3 now, Vector3 want, float w) { if (now.sqrMagnitude > 1e-14f) t.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(now, want), w) * t.rotation; }

    }
}
