using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// On all fours her left hand is off the ground: stroke either hand (or forearm) a few times and she lays the left one on your head and
    /// strokes you back. Stop, and after a while she puts it down again; step out of its reach and she lets go at once.
    /// </summary>
    public partial class PokeRunner
    {
        private ConfigEntry<bool> _fhOn;
        private ConfigEntry<int> _fhStrokes;
        private ConfigEntry<float> _fhSeconds;

        private void BindFoursHand(ConfigFile cfg)
        {
            _fhOn = cfg.Bind("AllFours", "HandBack", true, "On all fours: stroke one of her hands or forearms and she strokes your head with her left hand.");
            _fhStrokes = cfg.Bind("AllFours", "HandStrokes", 3, "How many strokes of her hand it takes.");
            _fhSeconds = cfg.Bind("AllFours", "HandSeconds", 15f, "How long she goes on after your last stroke of her hand (seconds).");
        }

        private const float FhPeriod = 2.2f;   // one stroke there and back (= the rhythm of LapFingers)
        private int _fhCount, _fhBeat; private float _fhCountAt = -99f, _fhUntil = -99f, _fhW, _fhOutT;
        private bool _fhReach, _fhGoalOn, _fhNear; private Vector3 _fhGoal, _fhGoalV, _fhDir;
        private readonly List<Collider> _fhIgnored = new List<Collider>(); private Collider _fhMe;

        private bool FoursHandUp => _fhReach || _fhW > 0f;

        /// <summary>At each stroke of her body (BodyEnjoy): was it one of her hands / forearms?</summary>
        private void NoteFoursHand(Giantess g)
        {
            if (!_fhOn.Value || g == null || g != _foursG || g.animator == null || !PetMoodOk(g)) return;
            Vector3 p = _handsG == g ? _handsPartPoint : _lifeTouchPoint;
            float l = ArmDistance(g.animator, p, true), r = ArmDistance(g.animator, p, false), u = HipUnit(g);
            if (_debug.Value) Log.LogInfo($"[FoursHand] stroke: {l / u:0.00} from her left hand / forearm, {r / u:0.00} from the right");
            if (Mathf.Min(l, r) > 0.12f * u) return;   // (either hand asks for it; she leans on the right one, so it is always the left that strokes you)
            if (_fhReach) { _fhUntil = Time.time + Mathf.Max(3f, _fhSeconds.Value); return; }
            if (Time.time - _fhCountAt > 8f) _fhCount = 0;
            _fhCountAt = Time.time;
            if (++_fhCount < Mathf.Max(1, _fhStrokes.Value)) return;
            _fhCount = 0;
            if (!FoursHandReaches(g, PlayerDriver.LocalPlayer, 1f)) { if (_debug.Value) Log.LogInfo("[FoursHand] you are out of her reach"); return; }
            _fhReach = true; _fhOutT = 0f; _fhUntil = Time.time + Mathf.Max(3f, _fhSeconds.Value);
            Found("hand"); Log.LogInfo("[FoursHand] she strokes you back");
            SayIdle(CharacterType.Akipo, InRole(RoleMoment.PetTalk, PetLines));
        }

        private static float ArmDistance(Animator an, Vector3 p, bool left)
        {
            var a = an.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm); var h = an.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            var m = an.GetBoneTransform(left ? HumanBodyBones.LeftMiddleDistal : HumanBodyBones.RightMiddleDistal) ?? h;
            if (a == null || h == null) return float.MaxValue;
            float Seg(Vector3 s, Vector3 e) { Vector3 d = e - s; float k = d.sqrMagnitude > 1e-10f ? Mathf.Clamp01(Vector3.Dot(p - s, d) / d.sqrMagnitude) : 0f; return Vector3.Distance(p, s + d * k); }
            return Mathf.Min(Seg(a.position, h.position), Seg(h.position, m.position));
        }

        private static Vector3 HeadTop(CharacterController cc)
        {
            Vector3 top = cc.transform.TransformPoint(cc.center + Vector3.up * cc.height * 0.5f);
            var cam = Camera.main; float h = cc.height * cc.transform.lossyScale.y;
            if (cam != null && (cam.transform.position - top).sqrMagnitude < h * h) top.y = Mathf.Max(top.y, cam.transform.position.y);   // clear of your view
            return top;
        }

        private const float FhClear = 0.11f, FhLetGo = 0.12f;   // hip heights: her two arms stay this far apart (middle to middle); this far off your head she gives up
        private float _fhGap;

        /// <summary>Her hand goes to p, but only as far around to her right as her left arm stays clear of the right one she leans on.</summary>
        private Vector3 FoursHandLimit(Giantess g, Vector3 p)
        {
            var an = g.animator; float u = HipUnit(g);
            var s = an.GetBoneTransform(HumanBodyBones.LeftUpperArm); var ru = an.GetBoneTransform(HumanBodyBones.RightUpperArm);
            var rl = an.GetBoneTransform(HumanBodyBones.RightLowerArm); var rh = an.GetBoneTransform(HumanBodyBones.RightHand);
            _fhGap = 99f;
            if (s == null || ru == null || rl == null || rh == null) return p;
            Vector3 d = p - s.position;
            for (float yaw = 0f; yaw <= 90f; yaw += 3f)
            {
                Vector3 e = Quaternion.AngleAxis(-yaw, Vector3.up) * d, f = e; f.y = 0f;
                Vector3 tip = s.position + e + Vector3.up * _lapYouHand.Value * u + f.normalized * 0.06f * u;
                float gap = Mathf.Min(SegmentGap(s.position, tip, ru.position, rl.position), SegmentGap(s.position, tip, rl.position, rh.position)) / u;
                if (yaw == 0f) _fhGap = gap;
                if (gap >= FhClear) return s.position + e;
            }
            return p;
        }

        private static float SegmentGap(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            float best = float.MaxValue; Vector3 cd = d - c; float l = Mathf.Max(1e-10f, cd.sqrMagnitude);
            for (int i = 0; i <= 12; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / 12f);
                best = Mathf.Min(best, Vector3.Distance(p, c + cd * Mathf.Clamp01(Vector3.Dot(p - c, cd) / l)));
            }
            return best;
        }

        private bool FoursHandReaches(Giantess g, PlayerDriver pl, float slack)
        {
            var cc = pl != null && pl.controller != null ? pl.controller.m_CharacterController : null;
            var an = g.animator;
            var upper = an.GetBoneTransform(HumanBodyBones.LeftUpperArm); var lower = an.GetBoneTransform(HumanBodyBones.LeftLowerArm); var hand = an.GetBoneTransform(HumanBodyBones.LeftHand);
            if (cc == null || upper == null || lower == null || hand == null || !PetYouFree(pl)) return false;
            float arm = Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position), u = HipUnit(g);
            Vector3 at = HeadTop(cc), d = at - upper.position;
            if ((FoursHandLimit(g, at) - at).magnitude > FhLetGo * u * slack) return false;   // (too far around: her right arm is in the way)
            return d.magnitude < 1.1f * arm * slack && Vector3.Dot(d, g.transform.forward) > -0.1f * u && d.y < 0.3f * u;   // (not behind her shoulder, not on her back)
        }

        /// <summary>LateUpdate, over the pose: her left hand on your head.</summary>
        private void FoursHand(PlayerDriver pl)
        {
            var g = _foursG;
            _fhNear = false;
            if (g == null || g.animator == null || !FoursPosed) { if (FoursHandUp || _fhIgnored.Count > 0) FoursHandReset(); _fhCount = 0; return; }
            if (_fhReach)
            {
                _fhOutT = FoursHandReaches(g, pl, 1.1f) ? 0f : _fhOutT + Time.deltaTime;
                if (_fhOutT > 0.8f || Time.time > _fhUntil || _foursUp || !PetMoodOk(g)) { _fhReach = false; Log.LogInfo("[FoursHand] she puts her hand down"); }
            }
            _fhW = Mathf.MoveTowards(_fhW, _fhReach ? 1f : 0f, Time.deltaTime * (_fhReach ? 0.7f : 1f));
            if (_fhW <= 0f) { if (!_fhReach) FoursHandReset(); return; }

            var cc = pl != null && pl.controller != null ? pl.controller.m_CharacterController : null;
            var an = g.animator;
            var upper = an.GetBoneTransform(HumanBodyBones.LeftUpperArm); var lower = an.GetBoneTransform(HumanBodyBones.LeftLowerArm); var hand = an.GetBoneTransform(HumanBodyBones.LeftHand);
            var mid = an.GetBoneTransform(HumanBodyBones.LeftMiddleProximal); var index = an.GetBoneTransform(HumanBodyBones.LeftIndexProximal);
            var little = an.GetBoneTransform(HumanBodyBones.LeftLittleProximal) ?? an.GetBoneTransform(HumanBodyBones.LeftRingProximal);
            if (cc == null || upper == null || lower == null || hand == null || mid == null || index == null || little == null) { FoursHandReset(); return; }
            if (_fhIgnored.Count == 0)
            {   // her arm doesn't shove you about meanwhile
                _fhMe = cc;
                foreach (var c in upper.GetComponentsInChildren<Collider>(true))
                    if (!c.isTrigger && !Physics.GetIgnoreCollision(cc, c)) { Physics.IgnoreCollision(cc, c, true); _fhIgnored.Add(c); }
            }

            float u = HipUnit(g), w = Mathf.SmoothStep(0f, 1f, _fhW);
            Vector3 top = FoursHandLimit(g, HeadTop(cc)), flat = top - upper.position; flat.y = 0f;
            if (flat.magnitude < 0.08f * u) flat = g.transform.forward;
            flat.Normalize();
            if (!_fhGoalOn) { _fhGoalOn = true; _fhGoal = top; _fhGoalV = Vector3.zero; _fhDir = flat; }
            if (_fhReach)
            {   // (letting go: the hand leaves from where it was)
                _fhGoal = Vector3.SmoothDamp(_fhGoal, top, ref _fhGoalV, 0.25f);
                _fhDir = Vector3.Slerp(_fhDir, flat, 1f - Mathf.Exp(-Time.deltaTime * 4f)); _fhDir.y = 0f;
                if (_fhDir.sqrMagnitude < 1e-4f) _fhDir = flat;
                _fhDir.Normalize();
            }

            // the hand flat over your head: fingers away from her, palm down
            Vector3 f = (mid.position - hand.position).normalized, palmDir = Vector3.Cross(index.position - little.position, f);
            if (palmDir.sqrMagnitude < 1e-12f) return;
            Quaternion rot0 = hand.rotation, rot = Quaternion.LookRotation(_fhDir, Vector3.down) * Quaternion.Inverse(Quaternion.LookRotation(f, palmDir)) * rot0;
            Vector3 palmLocal = Quaternion.Inverse(rot0) * ((mid.position - hand.position) * 0.7f);
            float s = Mathf.Sin(Time.time * 2f * Mathf.PI / FhPeriod);   // in step with her fingers: they draw in as the hand comes back
            Vector3 palm = _fhGoal + Vector3.up * _lapYouHand.Value * u - _fhDir * 0.02f * u * s;
            Vector3 wrist = Vector3.Lerp(hand.position, palm - rot * palmLocal, w) + Vector3.up * 0.1f * u * Mathf.Sin(Mathf.PI * w);   // (over you, not through you)
            SolveArm(upper, lower, hand, wrist, Quaternion.Slerp(rot0, rot, w));
            SwingElbow(upper, lower, hand, -g.transform.right - g.transform.forward * 0.3f, 0.5f * w);
            LapFingers(an, w);

            Vector3 off = mid.position - _fhGoal; off.y = 0f;
            Vector3 me = cc.transform.TransformPoint(cc.center) - mid.position; me.y = 0f;
            _fhNear = _fhReach && _fhW > 0.9f && me.magnitude < 0.16f * u;
            int beat = Mathf.FloorToInt(Time.time / FhPeriod + 0.25f);   // each time the fingers begin to draw in
            if (beat != _fhBeat) { _fhBeat = beat; if (_fhNear) PetRustle(Random.Range(0.45f, 0.85f), 1f); }
            if (_debug.Value && _fhW >= 1f && Time.time >= _petLogAt)
            {
                _petLogAt = Time.time + 3f;
                Log.LogInfo($"[FoursHand] knuckles {off.magnitude / u:0.000} aside, {(mid.position.y - top.y) / u:0.000} above your head; shoulder {(upper.position.y - top.y) / u:0.00} above, {Vector3.Distance(upper.position, top) / u:0.00} away; arms {_fhGap:0.000} apart (at least {FhClear:0.00}), held back {(HeadTop(cc) - top).magnitude / u:0.000}");
            }
        }

        private void FoursHandReset()
        {
            foreach (var c in _fhIgnored) if (c != null && _fhMe != null) Physics.IgnoreCollision(_fhMe, c, false);
            _fhIgnored.Clear();
            _fhReach = _fhGoalOn = false; _fhW = 0f;   // (not the count: this runs every frame while her hand is down)
        }
    }
}
