using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Akipo sleeps on her back (PokeRunner.Rest.cs): get up on her, and her skin sinks in under your feet. Lie down there (E) and, without waking, she draws her arms
    /// in and holds you snug between her breasts; your eyes grow heavy, it goes dark, and you wake up in her lap. Moving gets you up again until you are asleep. Only your view lies down, as in the bed
    /// (PokeRunner.BedSleep.cs). Prefix _nb. Lobby only.
    /// </summary>
    public partial class PokeRunner
    {
        private const float NbSettle = 5f, NbDrowse = 13f;
        private bool _niBack, _nbOn, _nbHand, _nbGone; private float _nbW, _nbFall, _nbStepAt; private Vector3 _nbEye;   // seen from her chest bone, so it breathes with her

        /// <summary>You are on her, or lie there: she neither turns over nor gets up by herself.</summary>
        private bool NbYou(Giantess g, float u) { var pl = PlayerDriver.LocalPlayer; return _nbOn || pl != null && NbOnHer(g, pl.transform.position, u); }

        // ---------------------------------------------------------------- her chest under your feet
        /// <summary>Every frame while she sleeps on her back: her skin sinks in where you set your feet, as under your hands (Dent3D), one foot in while the other comes out. No sound, no swinging.</summary>
        private void NbChest(Giantess g, float u)
        {
            var pl = PlayerDriver.LocalPlayer; var cc = pl != null && pl.controller != null ? pl.controller.m_CharacterController : null; var chest = g.animator.GetBoneTransform(HumanBodyBones.Chest); _nbOver = -1;
            if (cc == null || !cc.enabled || _nbOn || chest == null) { _nbFeet = false; _nbFall = 0f; return; }
            float tall = Mathf.Max(0.05f, cc.height * cc.transform.lossyScale.y), dt = Time.deltaTime; Vector3 foot = Foot(cc);
            if (_nbBalls)
            {   // (on which breast: it is lowered by as much as her skin gives)
                float best = 0.92f * _nbR;
                for (int i = 0; i < 2; i++) { var b = _nbBall[i]; if (b == null || !b.enabled) continue; Vector3 c = b.transform.position; float d = Flat(foot - c).magnitude; if (d >= best) continue; float above = foot.y - (c.y + Mathf.Sqrt(_nbR * _nbR - d * d)); if (above < 0.12f * tall && above > -0.35f * tall) { best = d; _nbOver = i; } }
            }
            if (!_skinDent.Value || !NbOnHer(g, foot, u)) { _nbFeet = false; _nbFall = 0f; return; }
            float gap = _nbFeet ? foot.y - chest.TransformPoint(_nbFoot[0]).y : 0f; if (gap > 0.5f * tall) _nbFeet = false;   // up in the air
            if (!_nbFeet) _nbFall = Mathf.Max(_nbFall * Mathf.Exp(-2f * dt), -cc.velocity.y);
            if ((!_nbFeet || Flat(foot - _nbStood).magnitude > 0.35f * tall) && Time.time >= _nbStepAt)
            {   // the next step: a little to that foot's side
                _nbStepAt = Time.time + 0.1f; _nbLeft = !_nbLeft; Vector3 way = _nbFeet ? Flat(foot - _nbStood).normalized : Flat(cc.transform.forward).normalized, side = Vector3.Cross(Vector3.up, way) * (_nbLeft ? -0.08f : 0.08f) * tall;
                if (NbSkin(g, foot + side, u, out var skin) && Mathf.Abs(skin.y - foot.y) < (_nbOver >= 0 ? 0.4f : 0.25f) * tall)
                {
                    bool first = !_nbFeet; Vector3 n = _nbSkinN.y < 0f ? -_nbSkinN : _nbSkinN; if (first) _nbDeep = 1f + 0.6f * Mathf.Clamp01(_nbFall / 9f);
                    for (int i = NbPrints - 1; i > 0; i--) { _nbFoot[i] = _nbFoot[i - 1]; _nbFootN[i] = _nbFootN[i - 1]; _nbFootW[i] = _nbFootW[i - 1]; }
                    _nbFoot[0] = chest.InverseTransformPoint(skin); _nbFootN[0] = chest.InverseTransformDirection((n + Vector3.up).normalized); _nbFootW[0] = 0f; _nbStood = foot; _nbFeet = true;
                    if (_nbOver >= 0) _nbLow[_nbOver] = Mathf.Clamp(_nbLow[_nbOver] + foot.y - cc.skinWidth - skin.y - 0.7f * NbDentDeep * tall * (first ? 0f : 1f), -0.1f * _nbR, 0.5f * _nbR);   // (the ball is rounder than she lies there: down to her skin with it)
                    if (_debug.Value && (first || Time.time > _nbTellAt)) { _nbTellAt = Time.time + 2f; Log.LogInfo($"[Rest] your step on her{(first ? $", landing {_nbFall:0.0} m/s" : "")}: her skin {skin.y - foot.y:0.00} m from your soles, {(_nbOver < 0 ? "her body" : $"breast {_nbOver}, lowered {_nbSink[_nbOver]:0.00}")}, dent {Dent3D.DepthNow:0.00} m, you {tall:0.00} m tall"); }
                    _nbFall = 0f;
                }
            }
            // the prints behind you smooth out slowly, also when you are in the air
            float most = 0f; for (int i = 0; i < NbPrints; i++) { bool under = i == 0 && _nbFeet; _nbFootW[i] = Mathf.MoveTowards(_nbFootW[i], under ? 1f : 0f, dt / (under ? 0.15f : 1.6f)); most = Mathf.Max(most, _nbFootW[i]); }
            if (most <= 0f) return; _nbDeep = Mathf.MoveTowards(_nbDeep, 1f, dt / 1.2f);
            for (int i = 0; i < NbPrints; i++) { _nbPAt[i] = chest.TransformPoint(_nbFoot[i]); _nbPN[i] = chest.TransformDirection(_nbFootN[i]); _nbPW[i] = Mathf.SmoothStep(0f, 1f, _nbFootW[i]) * (i == 0 ? _nbDeep : 1f); }
            Dent3D.PressMany(g, _nbPAt, _nbPN, _nbPW, NbPrints, NbDentWide * tall, NbDentDeep * tall);
        }
        private const float NbDentWide = 0.26f, NbDentDeep = 0.085f;   // of your height (smaller ones get lost: her skin has a corner only every quarter of a metre)
        private const int NbPrints = Dent3D.Spots; private float _nbTellAt; private readonly float[] _nbLow = new float[2], _nbPW = new float[NbPrints]; private readonly Vector3[] _nbPAt = new Vector3[NbPrints], _nbPN = new Vector3[NbPrints];
        private int _nbOver = -1; private bool _nbFeet, _nbLeft; private float _nbDeep = 1f; private Vector3 _nbStood, _nbSkinN = Vector3.up; private readonly Vector3[] _nbFoot = new Vector3[NbPrints], _nbFootN = new Vector3[NbPrints]; private readonly float[] _nbFootW = new float[NbPrints];

        // ---- something to stand on: a ball in each breast, as high as her skin; it gives a little under you
        private readonly SphereCollider[] _nbBall = new SphereCollider[2]; private readonly Vector3[] _nbBallAt = new Vector3[2]; private readonly float[] _nbSink = new float[2]; private bool _nbBalls; private float _nbR; private readonly List<Collider> _nbGame = new List<Collider>();

        private void NbSolid(Giantess g, float u)
        {
            var pl = PlayerDriver.LocalPlayer; var cc = pl != null && pl.controller != null ? pl.controller.m_CharacterController : null; var o = g.variation?.currentOutfitVariation; var chest = g.animator.GetBoneTransform(HumanBodyBones.Chest);
            if (!_niBack || cc == null || o == null || chest == null || !_solidBody.Value) { NbSolidOff(); return; }
            if (!_nbBalls)
            {
                Transform l = BreastRoot(o.Breast_L), r = BreastRoot(o.Breast_R); if (l == null || r == null) return; _nbBalls = true; float sep = Vector3.Distance(l.position, r.position); _nbR = 0f; string log = "";
                for (int i = 0; i < 2; i++)
                {
                    Transform root = i == 0 ? l : r, tip = root; while (tip.childCount > 0) tip = tip.GetChild(0); Vector3 best = root.position;
                    foreach (float k in new[] { 0.3f, 0.6f, 1f }) if (NbSkin(g, Vector3.Lerp(root.position, tip.position, k), u, out var p) && p.y > best.y) best = p;
                    _nbR = Mathf.Max(_nbR, Mathf.Clamp(Mathf.Max(0.5f * sep, 0.6f * (best.y - root.position.y)), 0.03f * u, 0.13f * u)); _nbBallAt[i] = best; log += $" {best.y - g.GetPosition().y:0.00}"; _nbSink[i] = _nbLow[i] = 0f;
                    if (_nbBall[i] == null) { var go = new GameObject("HWC.Chest"); DontDestroyOnLoad(go); go.AddComponent<Rigidbody>().isKinematic = true; _nbBall[i] = go.AddComponent<SphereCollider>(); go.layer = 19; go.AddComponent<PhysicsObject>(); _nbBall[i].enabled = false; }
                }
                for (int i = 0; i < 2; i++) { _nbBall[i].radius = _nbR; _nbBallAt[i] = chest.InverseTransformPoint(_nbBallAt[i] - Vector3.up * _nbR); }
                foreach (var c in g.GetComponentsInChildren<Collider>(true)) if (c.name == "Breast Collider" && !Physics.GetIgnoreCollision(cc, c)) { Physics.IgnoreCollision(cc, c, true); _nbGame.Add(c); }   // (made for standing)
                Log.LogInfo($"[Rest] her chest is there to stand on: tops{log} m above the ground, {sep:0.00} m apart, radius {_nbR:0.00}");
            }
            Vector3 foot = Foot(cc); float dt = Mathf.Min(Time.deltaTime, 0.03f);
            for (int i = 0; i < 2; i++)
            {
                var b = _nbBall[i]; Vector3 at = chest.TransformPoint(_nbBallAt[i]); float tall = Mathf.Max(0.05f, cc.height * cc.transform.lossyScale.y);
                _nbSink[i] = Mathf.Lerp(_nbSink[i], _nbLow[i] + (_nbOver == i && _skinDent.Value ? 0.7f * NbDentDeep * tall : 0f), 1f - Mathf.Exp(-6f * dt));
                b.transform.position = at + Vector3.down * _nbSink[i];
                if (!b.enabled) b.enabled = Flat(foot - at).magnitude > _nbR + 0.6f || foot.y > at.y + 0.8f * _nbR;   // (never around you)
            }
        }
        private void NbSolidOff()
        {
            if (!_nbBalls) return; _nbBalls = _nbFeet = false; _nbOver = -1; System.Array.Clear(_nbFootW, 0, NbPrints); foreach (var b in _nbBall) if (b != null) b.enabled = false; var pl = PlayerDriver.LocalPlayer; var cc = pl != null && pl.controller != null ? pl.controller.m_CharacterController : null;
            foreach (var c in _nbGame) if (c != null && cc != null) Physics.IgnoreCollision(cc, c, false); _nbGame.Clear();
        }

        /// <summary>You are up on her as she lies there: over her body between her head and her feet, and off the ground.</summary>
        private static bool NbOnHer(Giantess g, Vector3 you, float u)
        {
            if (you.y - g.GetPosition().y < 0.07f * u) return false; var an = g.animator; Transform a = an.GetBoneTransform(HumanBodyBones.Head), b = an.GetBoneTransform(HumanBodyBones.Hips), c = an.GetBoneTransform(HumanBodyBones.LeftFoot), d = an.GetBoneTransform(HumanBodyBones.RightFoot);
            return a != null && b != null && c != null && d != null && (NbFar(you, a.position, b.position) < 0.27f * u || Mathf.Min(NbFar(you, b.position, c.position), NbFar(you, b.position, d.position)) < 0.2f * u);
        }
        /// <summary>... and on her trunk: from her hips to her neck.</summary>
        private static bool NbOnBody(Giantess g, Vector3 you, float u) => you.y - g.GetPosition().y > 0.07f * u && NbAxis(g, out var hips, out var neck) && NbFar(you, hips, neck) < 0.27f * u;
        private static float NbFar(Vector3 p, Vector3 a, Vector3 b) { Vector3 ab = Flat(b - a), ap = Flat(p - a); return (ap - ab * Mathf.Clamp01(Vector3.Dot(ap, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude))).magnitude; }

        private static bool NbAxis(Giantess g, out Vector3 hips, out Vector3 neck)
        {
            hips = neck = default; var an = g.animator; if (an == null) return false; var a = an.GetBoneTransform(HumanBodyBones.Hips); var b = an.GetBoneTransform(HumanBodyBones.Neck) ?? an.GetBoneTransform(HumanBodyBones.Head);
            if (a == null || b == null) return false; hips = a.position; neck = b.position; return true;
        }

        /// <summary>Her skin (or what she wears) straight under this place, seen from above. Hair or a ribbon high up in the air doesn't count.</summary>
        private bool NbSkin(Giantess g, Vector3 at, float u, out Vector3 p)
        {
            var veto = MeshPick.Allow; MeshPick.Allow = null; p = at;
            try
            {
                for (int i = 0; i < 2; i++)
                {
                    MeshPick.SkinOnly = i == 1; if (!MeshPick.Pick(g, new Ray(at + Vector3.up * 0.5f * u, Vector3.down), out var h)) continue;
                    string n = h.renderer.ToLowerInvariant(); if (h.point.y < at.y + 0.3f * u && !n.Contains("hair") && !n.Contains("ribbon") && !n.Contains("flower")) { p = h.point; _nbSkinN = h.normal.sqrMagnitude > 1e-6f ? h.normal.normalized : Vector3.up; return true; } if (_debug.Value) Log.LogInfo($"[Rest] above her chest: {h.renderer} ({h.bone}), {h.point.y - at.y:0.00} m up: doesn't count");
                }
            }
            finally { MeshPick.SkinOnly = false; MeshPick.Allow = veto; }
            return false;
        }

        // ---------------------------------------------------------------- lying down there
        private bool NbCan()
        {
            if (!_niSleeps || !_niBack || _nbOn || _nbW > 0f || _bsOn || _bsW > 0f || _niWake != 0 || !InLobbyNow || InputTaken || _baG is null || _baG == null) return false;
            var pl = PlayerDriver.LocalPlayer; if (!PetYouFree(pl) || pl.stunned || pl.killed) return false; var cc = pl.controller.m_CharacterController;
            return cc != null && cc.enabled && Mathf.Abs(cc.velocity.y) < 3f && NbOnBody(_baG, pl.transform.position, HipUnit(_baG));   // anywhere on her body, whichever way you look
        }

        private void NbStart() => StartCoroutine(NbRun(_baG));

        private const float NbEyeUp = 0.24f, NbUpHer = 0.3f;   // your eyes: this far above her skin, and this far towards her chin from the middle of her chest (m)
        /// <summary>The middle of the hollow between her breasts. She lies a little tilted, so it isn't halfway between the bones: halfway between the two sides at the height of your eyes.</summary>
        private Vector3 NbMiddle(Giantess g, Vector3 at, Vector3 side, float u)
        {
            const int n = 6; var o = g.variation?.currentOutfitVariation; if (o == null || o.Breast_L == null || o.Breast_R == null) return at;
            float step = Mathf.Clamp(Vector3.Distance(BreastPos(o.Breast_L), BreastPos(o.Breast_R)) * 0.1f, 0.05f, 0.3f); var y = new float[2 * n + 1]; int low = -1;
            for (int i = 0; i <= 2 * n; i++)
            {
                y[i] = NbSkin(g, at + side * ((i - n) * step), u, out var p) ? p.y : float.NaN;
                if (i >= n - 4 && i <= n + 4 && !float.IsNaN(y[i]) && (low < 0 || y[i] < y[low])) low = i;
            }
            if (low < 0) return at; float h = y[low] + NbEyeUp, l = float.NaN, r = float.NaN;
            for (int i = low - 1; i >= 0 && float.IsNaN(l); i--) if (y[i] >= h && !float.IsNaN(y[i + 1])) l = i + (y[i] - h) / Mathf.Max(1e-4f, y[i] - y[i + 1]);
            for (int i = low + 1; i <= 2 * n && float.IsNaN(r); i++) if (y[i] >= h && !float.IsNaN(y[i - 1])) r = i - (y[i] - h) / Mathf.Max(1e-4f, y[i] - y[i - 1]);
            bool both = !float.IsNaN(l) && !float.IsNaN(r); float off = both ? ((l + r) * 0.5f - n) * step : 0f;   // (no two sides to be found: as before)
            Log.LogInfo($"[Rest] the hollow: {off:0.00} m to the side of the bones' middle, {(both ? $"{(r - l) * step:0.00} m wide at your eyes" : "no two sides found")}");
            return at + side * off;
        }

        private bool NbStill(Giantess g)
        {
            var pl = PlayerDriver.LocalPlayer; return InLobbyNow && g != null && _niSleeps && _niWake == 0 && _baG == g && pl != null && !pl.footGrabbed && !pl.stunned && !pl.killed && Time.frameCount - Plugin_Active.HeldFrame > 3;
        }

        private IEnumerator NbRun(Giantess g)
        {
            var pl = PlayerDriver.LocalPlayer; var chest = g.animator.GetBoneTransform(HumanBodyBones.Chest); var cc = pl.controller.m_CharacterController; float u = HipUnit(g);
            if (chest == null || !NbAxis(g, out var hips, out var neck) || !BounceChestMid(g, out var mid)) yield break;
            // on your back in the middle of her chest, your head towards her chin: you see the sky, and the hand that covers you from the shoulders down
            Vector3 up = Vector3.up, toHead = Flat(neck - hips).normalized; NbSkin(g, NbMiddle(g, mid + toHead * NbUpHer, Vector3.Cross(up, toHead), u), u, out var a);
            Vector3 eye = a + up * NbEyeUp; _nbEye = chest.InverseTransformPoint(eye); _nbTold = false;
            Log.LogInfo($"[Rest] your place: eyes {eye.y - g.GetPosition().y:0.00} m above the ground, skin there {a.y - g.GetPosition().y:0.00}, {Vector3.Dot(neck - mid, toHead):0.00} m from her chest to her neck");
            _nbOn = true; _nbHand = _nbGone = false; _bcOn = _bcHand = _bcAsk = _bcNear = false; _bcView = Vector2.zero;
            _bsWake = _bsShut = _bsUp = _bsLap = _bsMorn = _bsSleeper = _bsGame = _bsTalk = false; _bsWild = true; _bsAt = Time.time + NbSettle - 2.5f; _bsDrowse = NbDrowse; _bsStood = pl.transform.position; NbEye(g); _bsOn = true;
            var soft = new List<Collider>(); Log.LogInfo("[Rest] you lie down on her chest");
            try
            {   // her arms would push you about: they are soft for you now
                foreach (var arm in new[] { g.animator.GetBoneTransform(HumanBodyBones.RightUpperArm), g.animator.GetBoneTransform(HumanBodyBones.LeftUpperArm) }) if (arm != null) foreach (var c in arm.GetComponentsInChildren<Collider>(true)) if (!c.isTrigger && !Physics.GetIgnoreCollision(cc, c)) { Physics.IgnoreCollision(cc, c, true); soft.Add(c); }
                for (float t = 0f; t < NbSettle + NbDrowse; t += Time.deltaTime)
                {
                    if (!_nbHand && t > 1.6f) { _nbHand = true; PetRustle(0.6f, 0.9f); Log.LogInfo("[Rest] asleep as she is, she draws her arms in around you"); }
                    if (!NbStill(g) || t > 1.5f && BedStir()) { Log.LogInfo("[Rest] you get up again"); BedUp(); yield break; }
                    yield return null;
                }
                _bsShut = true; Found("sleep"); Log.LogInfo("[Rest] asleep on her chest");
                for (float t = 0f; t < 4f && _bsK < 0.985f; t += Time.deltaTime) { if (!NbStill(g)) { BedUp(); yield break; } yield return null; }
                for (float t = 0f; t < BsDark * 0.5f; t += Time.deltaTime) { if (!NbStill(g)) { BedUp(); yield break; } yield return null; }

                // ---- in the dark: time passes, she gets up and takes you into her lap
                var tod = TimeOfDay.Instance; if (tod != null) { float h = NiHour(), by = h >= 19f ? 31f - h : h < 5f ? 7f - h : 3f; tod.AdvanceByHours(by); Log.LogInfo($"[Rest] {by:0.0} h later: {NiHour():0.0} h"); }
                _niNo = Time.time + 999f; _bdSleepy = Mathf.Min(_bdSleepy, Time.time); _nbGone = true;
                for (float t = 0f; t < 3f && _niOn; t += Time.deltaTime) yield return null;
                _nbOn = _nbHand = false; _nbW = 0f; if (!InLobbyNow || g == null || pl == null) { BedUp(); yield break; }
                if (BedSpot(g, pl.transform.position, out var at)) { pl.Warp(at); ZeroFall(pl); } _bsStood = pl.transform.position;
                var wake = BedLapWake(g, pl, false); while (wake.MoveNext()) yield return wake.Current;
            }
            finally
            {
                _nbOn = _nbHand = _nbGone = false; _nbHeart = 0f; if (_listenW <= 0f && !_nestHeartOn && !_bHeartOn) ListenHeartOff(); if (_bsOn) BedUp(); foreach (var c in soft) if (c != null && cc != null) Physics.IgnoreCollision(cc, c, false);
            }
        }

        private void NbEye(Giantess g)
        {
            var chest = g.animator.GetBoneTransform(HumanBodyBones.Chest); if (chest == null || !NbAxis(g, out var hips, out var neck)) return;
            _bsEye = chest.TransformPoint(_nbEye);   // (no higher while she squeezes: her breasts come up around you)
            _bsRot = Quaternion.LookRotation(-Flat(neck - hips).normalized * 0.85f + Vector3.up * 0.4f, Vector3.up) * Quaternion.Euler(0f, 0f, 4f);
        }

        /// <summary>Her arms: soft while they close around you.</summary>
        private bool NbArmSoft(Giantess g, HumanBodyBones b) => (_nbOn || _nbW > 0f) && g == _baG && (b == HumanBodyBones.RightHand || b == HumanBodyBones.RightUpperArm || b == HumanBodyBones.RightLowerArm || b == HumanBodyBones.LeftHand || b == HumanBodyBones.LeftUpperArm || b == HumanBodyBones.LeftLowerArm);

        private const float NbCross = 0.11f, NbUpward = 0.03f;   // how far past her middle each hand comes, and towards her chest (hip heights)
        private bool _nbTold; private float _nbHeart;

        /// <summary>LateUpdate, after her breathing: your view on her chest; and her arms draw in. Her hands stay on her tummy as the clip lays them, only each slides on towards the other elbow, which presses her
        /// breasts together around you (PokeRunner.LieShape.cs).</summary>
        private void NbPose(Giantess g)
        {
            if (_nbOn && _listenW <= 0f && !_nestHeartOn && !_bHeartOn) { _nbHeart = Mathf.MoveTowards(_nbHeart, 1f, Time.deltaTime / 2.5f); ListenHeart(g, _nbHeart, 0f, -8f, NestHeartBone(g)); }   // her heart, as in the nest; asleep: slower
            if (!_nbOn && _nbW <= 0f) return; if (_nbOn) NbEye(g); _nbW = Mathf.MoveTowards(_nbW, _nbOn && _nbHand ? 1f : 0f, Time.deltaTime / (_nbHand ? 3f : 1.8f)); if (_nbW <= 0f) return;
            var an = g.animator; if (!NbAxis(g, out var hips, out var neck)) return; float w = Mathf.SmoothStep(0f, 1f, _nbW), u = HipUnit(g); string log = "";
            Transform ls = an.GetBoneTransform(HumanBodyBones.LeftUpperArm), rs = an.GetBoneTransform(HumanBodyBones.RightUpperArm); if (ls == null || rs == null) return;
            Vector3 toHead = Flat(neck - hips).normalized, right = Vector3.ProjectOnPlane(Flat(rs.position - ls.position), toHead).normalized;
            for (int i = 0; i < 2; i++)
            {
                bool left = i == 0; Transform a = left ? ls : rs, b = an.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm), c = an.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand); if (b == null || c == null) continue;
                Vector3 own = left ? -right : right; float side = Vector3.Dot(c.position - hips, own), go = 0.7f * Mathf.Max(0f, side + NbCross * u);   // (how far it still has to go)
                Vector3 to = c.position - own * go * w + toHead * NbUpward * u * w + Vector3.up * ((left ? 0.005f : 0.05f) * w + 0.03f * Mathf.Sin(Mathf.PI * w)) * u;   // (her right one lies on the left)
                if (!_nbTold && _nbW >= 1f) log += $", {(left ? "left" : "right")} hand {side / u:0.00} beside her middle, goes {go / u:0.00}, {Vector3.Distance(to, a.position) / Mathf.Max(1e-4f, Vector3.Distance(a.position, b.position) + Vector3.Distance(b.position, c.position)):0.00} of her arm's reach";
                NiBend(a, b, c, to);
            }
            if (!_nbTold && _nbW >= 1f) { _nbTold = true; Log.LogInfo("[Rest] her arms are around you (in hip heights)" + log); }
        }
    }
}
