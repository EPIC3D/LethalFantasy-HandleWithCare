using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    /// <summary>On all fours: stroke her back and she slowly, gently hollows it (her pelvis tips up a little); stop and it
    /// comes back as slowly. Her shoulders, arms, head and legs stay where they were.</summary>
    public partial class PokeRunner
    {
        private const float FbDip = 0.035f, FbTilt = 6f, FbIn = 5f, FbOut = 6f;   // hip heights the middle sinks; degrees of her pelvis; seconds in / out
        private float _backRubAt = -99f, _fbW, _fbSink;
        private Animator _fbFor; private Transform[] _fbSpine; private Vector3[] _fbPos;

        /// <summary>Your hands are moving on her back right now.</summary>
        private bool FoursBackRub(Giantess g)
        {
            if (Time.time - _backRubAt > 1.5f || !FoursStill(g) || !PetMoodOk(g) || _chargeG != g || !_chargeBody || _handsG != g || !_handsHaveTarget || _handsNormal.y < 0.35f) return false;
            var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips); var neck = g.animator.GetBoneTransform(HumanBodyBones.Neck);
            if (hips == null || neck == null) return false;
            Vector3 along = neck.position - hips.position, d = _handsPartPoint - hips.position;
            float t = Vector3.Dot(d, along) / Mathf.Max(1e-6f, along.sqrMagnitude);
            return t > -0.15f && t < 1.05f && Vector3.ProjectOnPlane(d, along).magnitude < 0.3f * HipUnit(g);   // (not her arms)
        }

        /// <summary>LateUpdate, right after the pose, before anything else moves her.</summary>
        private void FoursBack()
        {
            var g = _foursG;
            if (g == null || g.animator == null || !FoursPosed) { _fbW = _fbSink = _fbTime = _fsW = 0f; _fbLegUntil = -99f; return; }
            bool on = FoursBackRub(g);
            FoursGrow(g, on);
            FoursBackLeg(g, on);
            float before = _fbW;
            _fbW = Mathf.MoveTowards(_fbW, on ? 1f : 0f, Time.deltaTime / (on ? FbIn : FoursStill(g) ? FbOut : 1f));   // (getting up: straight again soon)
            if (_debug.Value && before <= 0f && _fbW > 0f) Log.LogInfo("[AllFours] you stroke her back: she hollows it");
            float w = Mathf.SmoothStep(0f, 1f, _fbW), u = HipUnit(g);
            _fbSink = 0f;
            if (w > 0f) FoursHollow(g, w, u);
            FoursShrug(g);
        }

        private const float FbLegAfter = 12f;   // seconds of stroking her back before a leg comes up
        private float _fbTime, _fbLegUntil = -99f; private bool _fbLegLeft;

        /// <summary>Her back stroked for long, and not cross at all: one of her lower legs comes up by itself for a while – next time the other one.</summary>
        private void FoursBackLeg(Giantess g, bool on)
        {
            if (!_life.TryGetValue(g, out var L)) return;
            if (Time.time < _fbLegUntil)
            {
                if (!on || L.hanging || MoodLevel(g) > 0) _fbLegUntil = -99f; else L.liftSeen = Time.time;
                return;
            }
            _fbTime = Mathf.Max(0f, _fbTime + (on ? Time.deltaTime : -0.5f * Time.deltaTime));
            if (!on || _fbTime < FbLegAfter || L.liftW > 0f || L.hanging || MoodLevel(g) > 0) return;
            _fbTime = 0f; _fbLegLeft = !_fbLegLeft; _fbLegUntil = Time.time + Random.Range(9f, 14f);
            L.liftLeft = _fbLegLeft; L.liftBack = L.liftSelf = true; L.liftSeen = Time.time;
            Log.LogInfo($"[AllFours] she likes it: her {(_fbLegLeft ? "left" : "right")} foot comes up");
        }

        private float _fsW, _fsT;

        /// <summary>You sit on her back and stroke her head: her shoulders come up a little, in slow waves. Her hands stay on the ground.</summary>
        private void FoursShrug(Giantess g)
        {
            var pl = PlayerDriver.LocalPlayer; bool on = false;
            if (pl != null && _strokeG == g && !_strokeFace && !_strokeFoot && _strokeMoved && _onTarget && FoursStill(g) && PetMoodOk(g))
            {
                PetWhere(g, pl.transform.position, out float d, out _);
                on = d < 1.2f && pl.transform.position.y - g.transform.position.y > 0.3f * HipUnit(g);
            }
            if (_fsW <= 0f) _fsT = 0f;
            _fsW = Mathf.MoveTowards(_fsW, on ? 1f : 0f, Time.deltaTime * (on ? 0.9f : 0.6f));
            if (_fsW <= 0f) return;
            _fsT += Time.deltaTime;
            float a = 12f * Mathf.SmoothStep(0f, 1f, _fsW) * (0.65f + 0.35f * Mathf.Cos(_fsT * 2f * Mathf.PI / 4.5f));
            var an = g.animator; var hips = an.GetBoneTransform(HumanBodyBones.Hips); var neck = an.GetBoneTransform(HumanBodyBones.Neck);
            if (hips == null || neck == null) return;
            Vector3 toEars = (neck.position - hips.position).normalized * 0.7f + Vector3.up * 0.7f;
            for (int i = 0; i < 2; i++)
            {
                var sh = an.GetBoneTransform(i == 0 ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder); var up = an.GetBoneTransform(i == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var lo = an.GetBoneTransform(i == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm); var ha = an.GetBoneTransform(i == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (sh == null || up == null || lo == null || ha == null) continue;
                Vector3 wrist = ha.position; Quaternion hr = ha.rotation;
                Vector3 axis = Vector3.Cross(up.position - sh.position, toEars);
                if (axis.sqrMagnitude < 1e-10f) continue;
                sh.rotation = Quaternion.AngleAxis(a, axis.normalized) * sh.rotation;
                SolveArm(up, lo, ha, wrist, hr);
            }
        }

        private void FoursHollow(Giantess g, float w, float u)
        {
            var an = g.animator;
            if (_fbFor != an)
            {   // her spine, from the pelvis up to the bone her shoulders hang on
                _fbFor = an; var l = new List<Transform>();
                var hp = an.GetBoneTransform(HumanBodyBones.Hips); var nk = an.GetBoneTransform(HumanBodyBones.Neck);
                for (var t = nk != null ? nk.parent : null; t != null && t != hp; t = t.parent) l.Insert(0, t);
                _fbSpine = l.ToArray(); _fbPos = new Vector3[l.Count];
                Log.LogInfo($"[AllFours] her spine: {string.Join(" > ", l.ConvertAll(t => t.name))}");
            }
            var hips = an.GetBoneTransform(HumanBodyBones.Hips); var lt = an.GetBoneTransform(HumanBodyBones.LeftUpperLeg); var rt = an.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            int n = _fbSpine.Length;
            if (hips == null || lt == null || rt == null || n < 3 || _fbSpine[0] == null) return;
            var top = _fbSpine[n - 1];
            for (int i = 0; i < n; i++) _fbPos[i] = _fbSpine[i].position;
            Quaternion topR = top.rotation, lr = lt.rotation, rr = rt.rotation;

            hips.rotation = Quaternion.AngleAxis(FbTilt * w, g.transform.right) * hips.rotation;
            lt.rotation = lr; rt.rotation = rr;
            for (int i = 0; i < n - 1; i++)
            {   // each joint turns so that the next one comes to its place on the hollowed line; the last one back to where it was
                Vector3 want = _fbPos[i + 1] + Vector3.down * FbDip * u * w * Mathf.Sin(Mathf.PI * (i + 1) / (n - 1));
                _fbSpine[i].rotation = Quaternion.FromToRotation(_fbSpine[i + 1].position - _fbSpine[i].position, want - _fbSpine[i].position) * _fbSpine[i].rotation;
            }
            top.rotation = topR;
            _fbSink = FbDip * u * w;
        }
    }
}
