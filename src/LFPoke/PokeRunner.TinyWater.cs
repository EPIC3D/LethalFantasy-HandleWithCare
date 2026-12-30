using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>Small Akipo is thirsty now and then: she goes to an open barrel nearby (plain water only, PokeRunner.Barrel.cs), leans over the rim and drinks. You can call her away. Prefix `_wd`.</summary>
    public partial class PokeRunner
    {
        private const float WdFrom = 1.9f, WdTo = 8.8f, WdStand = 0.5f, WdLean = 50f;   // of the clip; metres from the barrel's middle; more than the clip bends her (its fountain is higher)
        private float _wdNext = -1f, _wdW; private bool _wdOn; private Vector3 _wdRim;   // the middle of its upper edge

        /// <summary>From TinyActs: nothing else to do.</summary>
        private bool TinyThirst(Giantess g, Camera cam, bool talk)
        {
            float now = Time.time; if (_wdNext < 0f) _wdNext = now + Random.Range(70f, 130f);
            if (talk || now < _wdNext || TmBusy || KnWanting || InputTaken || _poKind != Potion.None || _cuHers != null || _rpWantAt >= 0f || _tlKissAt >= 0f || _baCarry || _brBusy || _tmFollow && now - _siSince < 5f || Flat(cam.transform.position - g.GetPosition()).magnitude > 25f || TinyClipOf("hwc_fountain") == null) return false;
            _wdNext = now + 20f; Vector3 at = g.GetPosition(); at.y = TmFloor(at, at.y + 0.3f); Transform best = null; Vector3 mid = default; float far = 10f; var seen = new HashSet<Transform>();
            foreach (var c in Physics.OverlapSphere(at, far, ~0, QueryTriggerInteraction.Ignore))
            {
                var t = c.transform; for (int i = 0; i < 3 && t != null && !(t.name.StartsWith(BaMesh) && !t.name.Contains("LOD")); i++) t = t.parent;
                if (t == null || !t.name.StartsWith(BaMesh) || t.name.Contains("LOD") || !seen.Add(t) || BrewOf(t.gameObject) != null || Vector3.Angle(t.up, Vector3.up) > 10f) continue;
                var look = BarrelLook(t.gameObject); if (look == null) continue; Vector3 m = look.transform.TransformPoint(look.sharedMesh.bounds.center); float d = Flat(m - at).magnitude; if (d < far && Mathf.Abs(m.y - at.y) < 1.5f) { far = d; best = t; mid = m; }
            }
            if (best == null) { _wdNext = now + 60f; return false; }
            for (int i = 0; i < 12; i++)
                foreach (float r in new[] { 0.62f, 0.75f })
                {   // from her side of it first
                    float turn = (i + 1) / 2 * (i % 2 == 0 ? 30f : -30f); Vector3 o = Quaternion.Euler(0f, turn, 0f) * (Flat(at - mid).sqrMagnitude > 0.01f ? Flat(at - mid).normalized : Vector3.forward), s = mid + o * r; s.y = TmFloor(s, mid.y + 0.2f);
                    if (mid.y - s.y < 0.2f || mid.y - s.y > 0.6f || !TmClear(g, s + o * 0.5f, s)) continue; var way = TinyWay(g, at, s); if (way == null) continue;
                    _wdNext = now + Random.Range(260f, 420f); _tgIdle = false; Log.LogInfo($"[Water] thirsty: to {best.name}, {far:0.0} m away"); _tlRun = StartCoroutine(TinyWaterRun(g, best, mid, way)); return true;
                }
            if (_debug.Value) Log.LogInfo("[Water] thirsty, but no way to the barrel"); _wdNext = now + 60f; return false;
        }

        private IEnumerator TinyWaterRun(Giantess g, Transform barrel, Vector3 mid, List<Vector3> way)
        {
            yield return null; Vector3 spot = way[way.Count - 1];
            bool There() => barrel != null && barrel.gameObject.activeInHierarchy && BrewOf(barrel.gameObject) == null;
            bool On() => g != null && There() && !_tmCome && TmFree();
            // ---- there (as to a bottle: PokeRunner.TinyTaste.cs)
            TinyLookAt(barrel); int leg = 0; _tmFace = Flat(mid - spot).normalized; _tmStop = 0.1f; _tmGoal = way[0]; _tmThrough = way.Count > 1; yield return null; yield return null;
            for (float t = 0f; t < 40f && On() && (_tmGoing || TmBusy); t += Time.deltaTime)
            {
                if (leg < way.Count - 1 && CornerDone(g, way, leg, 1f)) { _tmGoal = way[++leg]; _tmThrough = leg < way.Count - 1; _tmPick = 0f; }
                yield return null;
            }
            _tmThrough = false; _tmGoal = null; _tmStop = -1f; for (float t = 0f; t < 1.5f && TmBusy; t += Time.deltaTime) yield return null;
            _tmArrived = false; if (g != null) TinyLookAt(null); var clip = TinyClipOf("hwc_fountain");
            if (!On() || clip == null || TmBusy || _tkGraph.IsValid() || Flat(mid - g.GetPosition()).magnitude > 1.1f) { Log.LogInfo("[Water] she leaves it"); _tlRun = null; yield break; }

            // ---- over the rim, and drinks
            _tkClose = true; HoldFidgets(g); FoursLimbs(g, true); _tkGraph = PlayableGraph.Create("HWC.Water"); _tkGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var c = AnimationClipPlayable.Create(_tkGraph, clip); c.SetApplyFootIK(false); c.SetApplyPlayableIK(false); c.SetSpeed(0); _tkOut = AnimationPlayableOutput.Create(_tkGraph, "water", g.animator); _tkOut.SetSourcePlayable(c); _tkOut.SetWeight(0f); _tkGraph.Play();
            Vector3 from = g.GetPosition(), near = mid + Flat(from - mid).normalized * WdStand; near.y = from.y; var to = Quaternion.LookRotation(Flat(mid - from)); float sip = 3.4f; int sips = 0; float end = WdTo; Vector3 water = mid; { var look = barrel != null ? BarrelLook(barrel.gameObject) : null; _wdRim = mid + Vector3.up * BaHigh * 0.5f; if (look != null) { { var body = look.GetComponent<Renderer>(); if (body != null) _wdRim.y = body.bounds.max.y; } BarrelCut(look.sharedMesh); if (_baWet != null) water = look.transform.TransformPoint(_baWetAt); } }
            for (float t = WdFrom; t < end && g != null && _tkGraph.IsValid(); t += Time.deltaTime)
            {
                HoldFidgets(g); if (end == WdTo && (_tmCome || !There())) { end = Mathf.Min(end, t + 0.7f); Log.LogInfo("[Water] that will do: " + (_tmCome ? "you call" : "it is gone")); }
                float k = Mathf.SmoothStep(0f, 1f, (t - WdFrom) / 0.7f); c.SetTime(t); _tkOut.SetWeight(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(t - WdFrom, end - t) / 0.6f)));
                if (t < WdFrom + 0.8f) { Vector3 p = Vector3.Lerp(from, near, k); p.y = g.GetPosition().y; g.SetPosition(p); g.SetRotation(Quaternion.Slerp(g.GetRotation(), to, k)); }   // (the last few centimetres: her way ends clear of it)
                else if (t > end - 0.7f) { Vector3 p = Vector3.Lerp(g.GetPosition(), from, Mathf.SmoothStep(0f, 1f, (t - end + 0.7f) / 0.6f)); p.y = g.GetPosition().y; g.SetPosition(p); }   // (and back again: so close she touches the barrel, and it would be in her way whichever way she goes)
                _wdOn = t > WdFrom + 0.3f && t < end - 0.9f;
                if (t > sip && t < end - 1.2f)
                {
                    sip = t + 1.15f; sips++; DrinkSound(g, null, false); DipSplash(water, new Color(0.7f, 0.85f, 1f), 7, 0.3f); var cam = Camera.main; float loud = cam != null ? Mathf.Clamp01(1f - Vector3.Distance(cam.transform.position, water) / 9f) : 0f; if (loud > 0.05f && sips % 2 == 1) BarrelSlosh(0.35f * loud, 0f); TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthO, 1f);
                }
                yield return null;
            }
            _wdOn = false; _tlRun = null; TinyKissStop(); if (g == null || sips == 0) yield break;
            TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 4f); Found("water"); Log.LogInfo($"[Water] {sips} sips"); if (Random.value < 0.6f) TinyKissSay(new[] { CupAfter[0] });   // Oh my, that was delicious… exactly what I needed
        }

        /// <summary>Her hands on the edge before her.</summary>
        private void WdHand(Giantess g, bool left, float w)
        {
            var an = g.animator; Transform u = an.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm), l = an.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm), h = an.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand), f = an.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal); if (u == null || l == null || h == null) return;
            Vector3 side = g.transform.right * (left ? -1f : 1f), fwd = Flat(g.transform.forward).normalized, edge = _wdRim + (Quaternion.AngleAxis(left ? 52f : -52f, Vector3.up) * -fwd) * (BaRadius * 0.86f), wrist = edge - fwd * 0.045f + side * 0.02f + Vector3.up * 0.035f;
            NiBend(u, l, h, Vector3.Lerp(h.position, wrist, w)); if (f != null) h.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(f.position - h.position, fwd - side * 0.25f - Vector3.up * 0.15f), w) * h.rotation;
        }

        /// <summary>LateUpdate: deeper than the clip bends her, down to the water; and she doesn't look round after you meanwhile.</summary>
        private void WdPose(Giantess g)
        {
            if (_tgLooks) { if (!_tkGraph.IsValid() || _tlRun == null) _tgLooks = false; else { var aim = g.attentionManager; if (aim != null && aim.multiAimConstraint != null) aim.multiAimConstraint.weight = Mathf.Min(aim.multiAimConstraint.weight, 1f - (_tgIdle ? 0.5f : 1f) * _tkOut.GetWeight()); } }   // (just passing the time: half of it is where she herself looks)
            EvPose(g);
            _wdW = Mathf.MoveTowards(_wdW, _wdOn ? 1f : 0f, Time.deltaTime / 0.8f); if (_wdW <= 0f) return; float w = Mathf.SmoothStep(0f, 1f, _wdW), a = WdLean * w + 2f * w * Mathf.Sin(Time.time * 2.7f);
            foreach (var b in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest }) { var x = g.animator.GetBoneTransform(b); if (x != null) x.rotation = Quaternion.AngleAxis(a * 0.5f, g.transform.right) * x.rotation; }
            foreach (var (b, up) in new[] { (HumanBodyBones.Neck, 20f), (HumanBodyBones.Head, 26f) }) { var x = g.animator.GetBoneTransform(b); if (x != null) x.rotation = Quaternion.AngleAxis(-up * w, g.transform.right) * x.rotation; }   // (her face to the water, not to her own knees)
            WdHand(g, true, w); WdHand(g, false, w);
            var am = g.attentionManager; if (am != null && am.multiAimConstraint != null) am.multiAimConstraint.weight = Mathf.Min(am.multiAimConstraint.weight, 1f - w);
        }
    }
}
