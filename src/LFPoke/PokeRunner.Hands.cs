using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Networking;

namespace LFPoke
{
    public partial class PokeRunner
    {
        // ---------------------------------------------------------------- the player's own 3D hands on her leg
        // The game keeps first-person arms under the camera all the time (they come up to carry things). While you
        // press or stroke her leg they come up in the "FootStop" pose (both palms forward) and reach to the spot.

        private const bool DentEnabled = false;   // the 2D shaded dent (off: the real hands do it)
        private float _handsW, _handsHeldFrom = -1f;
        private bool _handsUp;
        private Transform _armsT, _palmL, _palmR;
        private Vector3 _armsBaseLocal, _armsBaseScale;
        private Vector3 _handsTarget, _handsNormal;
        private bool _handsHaveTarget; private float _handsPickedAt = -99f;
        private float _handsLogAt;
        private Transform _midL, _midR, _thumbL, _thumbR, _bicepL, _bicepR, _foreL, _foreR;
        private Vector3 _handsMouseAt; private float _handsPickAt;
        private Transform _handsBone; private Vector3 _handsLocalP, _handsLocalN;
        private Vector3 _handsSmoothP, _handsSmoothN; private bool _handsSmoothOn;
        private float _handsLostSince = -1f, _armReach = -1f, _handsSway;
        private Vector3 _handsPrevP;
        private float _handsTip, _handsScale;
        private bool _handsGrip;
        private const bool ToeGrip = false;   // closing the hands around her toes: not good yet
        private readonly Dictionary<Transform, Quaternion> _fingerRest = new Dictionary<Transform, Quaternion>();
        private bool _fingersBent;

        private void RestFingers()
        {
            foreach (var kv in _fingerRest) if (kv.Key != null) kv.Key.localRotation = kv.Value;
        }

        /// <summary>Her toes bone if the spot is on her toes (closer to the toes than to the ankle), else null.</summary>
        private static Transform ToesNear(Giantess g, Vector3 p)
        {
            var anim = g != null ? g.animator : null; if (anim == null) return null;
            foreach (var (toeB, footB) in new[] { (HumanBodyBones.LeftToes, HumanBodyBones.LeftFoot), (HumanBodyBones.RightToes, HumanBodyBones.RightFoot) })
            {
                var t = anim.GetBoneTransform(toeB); var f = anim.GetBoneTransform(footB);
                if (t == null || f == null) continue;
                float footLen = Vector3.Distance(t.position, f.position);
                // the toes reach on past their bone by about half the foot's length to the toe joint
                Vector3 toward = (t.position - f.position).normalized;
                float along = Vector3.Dot(p - t.position, toward);
                if (along > -footLen * 0.1f && (p - t.position).magnitude < footLen * 0.9f) return t;
            }
            return null;
        }
        // each hand finds its own spot on her skin (a curved leg: the two may sit apart, at different depths)
        private readonly Transform[] _hBone = new Transform[2];
        private readonly Vector3[] _hLocalP = new Vector3[2], _hLocalN = new Vector3[2], _hSmoothP = new Vector3[2], _hSmoothN = new Vector3[2];
        private readonly bool[] _hHas = new bool[2], _hSmoothOn = new bool[2];
        private Vector3 _handsSideVec;
        private readonly Ray[] _hRays = new Ray[5];
        private readonly MeshPick.Hit[] _hHits = new MeshPick.Hit[5];
        private readonly bool[] _hOk = new bool[5];
        private readonly Vector3[] _tipPrev = new Vector3[2], _tipHitP = new Vector3[2], _tipHitN = new Vector3[2];
        private readonly bool[] _tipHas = new bool[2], _tipSeen = new bool[2];
        private readonly float[] _mitA = new float[2];
        private Transform[][] _fingersL, _fingersR;
        private Transform[] _thumbsL, _thumbsR;
        private readonly GameObject[] _hShadow = new GameObject[2];

        private Giantess _handsG;
        private bool _handsChest, _handsButt, _handsAny, _handsCircle;
        private string _handsMesh; private BodyPart _handsPart; private Vector3 _handsPartPoint;
        private float _physPushAt;
        private Transform _anchorBone; private Vector3 _anchorLP, _anchorLN;
        private const bool HugHands = false;   // 3D hands on her breasts in a hug: tried, did not look right
        private bool PartOk(BodyPart p) => _handsAny ? p != BodyPart.Eye :   // (free roam: anywhere on her – her neck too, so the hands follow your cursor off her face)
            _handsButt ? (p == BodyPart.ButtLeft || p == BodyPart.ButtRight || p == BodyPart.Leg || p == BodyPart.Tummy || p == BodyPart.Arm) : _handsChest ? (p == BodyPart.BreastLeft || p == BodyPart.BreastRight) : (p == BodyPart.Leg || p == BodyPart.Foot);

        /// <summary>The bone the hands ride on: a leg bone, or (kneading in a hug) the nearer breast's physics root.</summary>
        private Transform HandsBone(Giantess g, Vector3 p)
        {
            if (_handsButt)
            {
                var an = g?.animator; Transform bb = null; float bd = float.MaxValue;
                if (an != null)
                    foreach (var hb in _handsAny
                        ? new[] { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck, HumanBodyBones.Head, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder, HumanBodyBones.LeftHand, HumanBodyBones.RightHand }
                        : new[] { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightHand })
                    { var t = an.GetBoneTransform(hb); if (t == null) continue; float d = (t.position - p).sqrMagnitude; if (d < bd) { bd = d; bb = t; } }
                return bb;
            }
            if (!_handsChest) return NearestLegBone(g, p);
            try
            {
                var o = g?.variation?.currentOutfitVariation;
                var l = BreastRoot(o?.Breast_L); var r = BreastRoot(o?.Breast_R);
                var root = l == null ? r : r == null ? l : (l.position - p).sqrMagnitude < (r.position - p).sqrMagnitude ? l : r;
                if (root == null) return null;
                // the nearest bone of its chain: the cloth physics moves those (it swings and hangs), the hands go along
                // (not the root itself: other mods turn the chain below it – Manabound's hanging on all fours)
                Transform best = root; float bd = float.MaxValue;
                foreach (var t in root.GetComponentsInChildren<Transform>())
                {
                    if (t == root && root.childCount > 0) continue;
                    float d = (t.position - p).sqrMagnitude;
                    if (d < bd) { bd = d; best = t; }
                }
                return best;
            }
            catch { return null; }
        }

        private static Transform NearestLegBone(Giantess g, Vector3 p)
        {
            var anim = g != null ? g.animator : null; if (anim == null) return null;
            Transform best = null; float bd = float.MaxValue;
            foreach (var b in new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
            {
                var t = anim.GetBoneTransform(b); if (t == null) continue;
                float d = (t.position - p).sqrMagnitude; if (d < bd) { bd = d; best = t; }
            }
            return best;
        }

        private const float ShoulderDrop = 0.4f;   // how far below the eyes the shoulders sit, in arm lengths
        internal bool HandsShown => _handsW > 0.4f;
        private float _hDbgAt;
        private bool onLegDbgSame(bool a, bool b, float d) { if (Time.time < _hDbgAt) return true; _hDbgAt = Time.time + 1f; return false; }   // debug log at most once a second

        private bool FindArms()
        {
            var pa = PlayerDriver.LocalPlayer != null ? PlayerDriver.LocalPlayer.animator : null;
            if (pa == null || pa.armsMeshRenderer == null) return false;
            if (_armsT != pa.transform)
            {
                _armsT = pa.transform; _armsBaseLocal = _armsT.localPosition; _armsBaseScale = _armsT.localScale;
                _palmL = pa.armsMeshRenderer.bones.FirstOrDefault(b => b != null && b.name == "Palm.L");
                _palmR = pa.armsMeshRenderer.bones.FirstOrDefault(b => b != null && b.name == "Palm.R");
                Transform B(string n) => pa.armsMeshRenderer.bones.FirstOrDefault(b => b != null && b.name == n);
                _midL = B("Middle1.L"); _midR = B("Middle1.R"); _thumbL = B("Thumb1.L"); _thumbR = B("Thumb1.R");
                _bicepL = B("Bicep.L"); _bicepR = B("Bicep.R"); _foreL = B("Forearm.L"); _foreR = B("Forearm.R");
                Transform[][] F(string sd) => new[] { "Index", "Middle", "Ring", "Pinky" }.Select(f => new[] { B(f + "1." + sd), B(f + "2." + sd), B(f + "3." + sd) }).Where(a => a.All(x => x != null)).ToArray();
                _fingersL = F("L"); _fingersR = F("R");
                _thumbsL = new[] { B("Thumb1.L"), B("Thumb2.L"), B("Thumb3.L") }; _thumbsR = new[] { B("Thumb1.R"), B("Thumb2.R"), B("Thumb3.R") };
                if (_thumbsL.Any(x => x == null)) _thumbsL = null; if (_thumbsR.Any(x => x == null)) _thumbsR = null;
                // Fingers and thumbs are not keyed by the arms' animation: remember their rest pose, our bends
                // are applied on top of it each frame (otherwise they pile up frame after frame).
                _fingerRest.Clear();
                foreach (var t in (_fingersL ?? new Transform[0][]).Concat(_fingersR ?? new Transform[0][]).SelectMany(x => x)
                         .Concat(_thumbsL ?? new Transform[0]).Concat(_thumbsR ?? new Transform[0]))
                    if (t != null && !_fingerRest.ContainsKey(t)) _fingerRest[t] = t.localRotation;
            }
            return _palmL != null && _palmR != null;
        }

        /// <summary>Every frame: are you pressing her leg? Then the arms come up; let go and they drop away.</summary>
        private void UpdateHands()
        {
            // Legs, feet, soles and toes; in a hug also her breasts while kneading (not her head: too far for the arms).
            bool legPress = _strokeG != null && _strokeFoot && Input.GetMouseButton(0);
            Giantess hugG = null;
            foreach (var kv in Plugin_Active.Poses) if (kv.Key != null && kv.Value == Pose.Hug) { hugG = kv.Key; break; }
            bool chestPress = HugHands && !legPress && hugG != null && ((_pressed && _chargeG == hugG && !_chargeButt && Input.GetMouseButton(0)) || Input.GetMouseButton(1));
            // Holding on her butt (Akipo, winding up): your hands rest on it.
            bool buttPress = !legPress && !chestPress && _chargeG != null && (_boxing ? BothHeld : Input.GetMouseButton(0)) && Time.time - _chargeStart > 0.15f
                              && (_chargeBody || (_chargeButt && IsAkipo(_chargeG)))
                              && !(Plugin_Active.Poses.TryGetValue(_chargeG, out Pose bp) && bp == Pose.Hug);   // butt (Akipo), tummy, back
            // Free roam: your hands come along for everything else too (headpats, her face, her chest).
            Giantess anyG = _strokeG != null && !_strokeFoot ? _strokeG : _chargeG;
            bool anyPress = !legPress && !chestPress && !buttPress && anyG != null && (_strokeG == anyG || !_boxing ? Input.GetMouseButton(0) : BothHeld)
                            && Time.time - (_strokeG != null ? _strokeStart : _chargeStart) > 0.15f
                            && Plugin_Active.Poses.TryGetValue(anyG, out Pose ap) && ap == Pose.Free;
            if (KissHandsHeld) { anyG = _kissG; anyPress = true; legPress = chestPress = false; }   // her lips hold your hand: it stays there
            if (anyPress) buttPress = true;   // same handling: any part, nearest body bone
            bool pressing = legPress || chestPress || buttPress;
            KissHideArms(KissHandGone || _bseW > 0.02f || _bsW > 0.02f);   // (your view sits or lies elsewhere: your arms would hang in the air)
            if (KissHandGone && _handsG == _kissG) pressing = legPress = chestPress = buttPress = anyPress = false;   // your arm is in her mouth
            if (!_hands3D.Value) pressing = legPress = chestPress = buttPress = anyPress = false;   // the user turned the 3D hands off: classic 2D icon only
            {
                var hg = legPress ? _strokeG : chestPress ? hugG : anyPress ? anyG : _chargeG;
                if (Time.frameCount - Plugin_Active.HeldFrame <= 3 || hg == null || (!IsClimbing() && (!Plugin_Active.Poses.TryGetValue(hg, out Pose hpz) || hpz != Pose.Free))) pressing = legPress = chestPress = buttPress = anyPress = false;   // only while you can move about (free roam, climbing): never when held, hugged, in her lap or a scene
                if (_debug.Value && hg != null && Input.GetMouseButton(0) && Time.time >= _hDbgAt) { _hDbgAt = Time.time + 1f; Log.LogInfo($"[Hands] gate pressing={pressing} leg={_strokeFoot} stroke={_strokeG != null} charge={_chargeG != null} climb={IsClimbing()} shrunk={ShrunkNow} pose={(Plugin_Active.Poses.TryGetValue(hg, out Pose dp) ? dp.ToString() : "none")} held={Time.frameCount - Plugin_Active.HeldFrame}"); }
            }
            _handsCircle = pressing && !chestPress && Input.GetMouseButton(1);
            if (pressing)
            {
                var ng = legPress ? _strokeG : chestPress ? hugG : anyPress ? anyG : _chargeG;
                if (ng != _handsG || chestPress != _handsChest || buttPress != _handsButt || anyPress != _handsAny) { _handsHaveTarget = false; _handsSmoothOn = false; }
                _handsG = ng; _handsChest = chestPress; _handsButt = buttPress; _handsAny = anyPress;
            }
            // the stone in the lobby (PokeRunner.Stone.cs): the same hands, no giantess
            bool stone = (_stoneTouch || _tpTouch || _pkPalm) && _hands3D.Value && !pressing;   // (or small Akipo's head: PokeRunner.TinyAct.cs)
            if (stone)
            {
                if (!_handsStone) { _handsHaveTarget = false; _handsSmoothOn = false; _hHas[0] = _hHas[1] = false; _tipHas[0] = _tipHas[1] = false; }
                _handsG = null; _handsChest = _handsButt = _handsGrip = _handsCircle = false; _handsAny = true; pressing = true;
            }
            else if (pressing && _handsStone) { _handsHaveTarget = false; _handsSmoothOn = false; _hHas[0] = _hHas[1] = false; }
            _handsTiny = stone ? _tpTouch || _pkPalm : _handsTiny && _handsStone && _handsW > 0f && !pressing;
            _handsStone = stone || (_handsStone && !pressing && _handsW > 0f);
            if (pressing && _handsHeldFrom < 0f) _handsHeldFrom = Time.time;
            if (!pressing) _handsHeldFrom = -1f;
            bool want = pressing && Time.time - _handsHeldFrom > 0.15f && !HangingNow && _listenW <= 0f && FindArms();   // a quick poke stays a poke; hanging on her toes: no arms (you hug her foot)
            var pa = PlayerDriver.LocalPlayer != null ? PlayerDriver.LocalPlayer.animator : null;
            if (want)
            {
                var cam = Camera.main;
                if (cam != null)
                {
                    Vector3 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector3(Screen.width / 2f, Screen.height / 2f) : Input.mousePosition;
                    // Picking bakes her meshes: only ~12 times a second, and only when the mouse moved.
                    bool ok = false; MeshPick.Hit hp = default;
                    if (_pkPalm) PocketHands(); else if (stone && _tpTouch) TinyPatHands(); else if (stone) StoneHands(cam);
                    else if ((!_handsHaveTarget || Time.time >= _handsPickAt) && !(HangingNow && _handsHaveTarget))   // you or the camera may move too, not only the mouse; hanging on her toes: the grip stays (her foot rises away from the cursor)
                    {
                        _handsPickAt = Time.time + 0.05f; _handsMouseAt = mouse;
                        _hRays[0] = ViewRay(cam, mouse);
                        Vector3 cp = cam.transform.position;
                        _hRays[1] = _handsSmoothOn ? new Ray(cp, (_handsSmoothP - _handsSideVec) - cp) : _hRays[0];
                        _hRays[2] = _handsSmoothOn ? new Ray(cp, (_handsSmoothP + _handsSideVec) - cp) : _hRays[0];
                        for (int t = 0; t < 2; t++) _hRays[3 + t] = _tipSeen[t] ? new Ray(cp, _tipPrev[t] - cp) : _hRays[0];   // where her skin is under each hand's fingertips
                        MeshPick.PickMany(_handsG, _hRays, _hHits, _hOk);
                        for (int t = 0; t < 2; t++)
                        {
                            _tipHas[t] = _tipSeen[t] && _hOk[3 + t] && PartOk(_hHits[3 + t].part);
                            if (_tipHas[t]) { _tipHitP[t] = _hHits[3 + t].point; _tipHitN[t] = _hHits[3 + t].normal; }
                        }
                        ok = _hOk[0]; hp = _hHits[0];
                        // her mouth (free roam): the hand snaps onto it; once it's open it slides in along your view
                        if (_handsAny && _handsG != null && _handsG == _kissG && _kiss != KissPhase.None && MeshPick.MouthPoint(_handsG, out var mth))
                        {
                            Vector3 vd = (mth - cp).normalized;
                            float open = _kiss == KissPhase.Trap ? 1f : Mathf.InverseLerp(0.5f, 1f, _kissK);   // closed lips: the hand stays on them
                            float into = 0f; var hd = _handsG.animator != null ? _handsG.animator.GetBoneTransform(HumanBodyBones.Head) : null;
                            if (hd != null) into = Vector3.Distance(hd.position, mth) * 0.25f * open;
                            hp.point = mth + vd * into; hp.normal = -vd; hp.part = BodyPart.Mouth;
                            hp.distance = (hp.point - cp).magnitude; ok = true;
                            _hOk[1] = _hOk[2] = false;   // the side picks would sit on her lips / chin
                        }
                        for (int i = 0; i < 2; i++)
                        {
                            var hh = _hHits[i + 1];
                            bool good = _hOk[i + 1] && PartOk(hh.part)
                                        && (!ok || (hh.point - hp.point).magnitude < Mathf.Max(0.01f, _handsSideVec.magnitude) * 3f);
                            _hHas[i] = good && _handsSmoothOn;
                            if (_hHas[i])
                            {
                                _hBone[i] = HandsBone(_handsG, hh.point);
                                if (_hBone[i] != null) { bool sw = SwellForPick(); _hLocalP[i] = _hBone[i].InverseTransformPoint(hh.point); _hLocalN[i] = _hBone[i].InverseTransformDirection(hh.normal); if (sw) UnswellAfterPick(); }
                                else _hHas[i] = false;
                            }
                        }
                        bool onLeg = ok && PartOk(hp.part)
                                     && (_armReach <= 0f || IsClimbing() || hp.distance <= _armReach * YouScale);   // out of your arms' reach: let go (climbing: you are on her anyway; shrunk, the arms' size is off)
                        if (_debug.Value && !onLegDbgSame(ok, PartOk(hp.part), hp.distance)) Log.LogInfo($"[Hands] hit ok={ok} part={hp.part} partOk={PartOk(hp.part)} dist={hp.distance:F3} reach={_armReach * YouScale:F3} climb={IsClimbing()} shrunk={ShrunkNow}");
                        if (!onLeg) { if (_handsLostSince < 0f) _handsLostSince = Time.time; }
                        else _handsLostSince = -1f;
                        if (onLeg)
                        {
                            // Kept on her leg bone: her idle sway carries the hands along (no sinking in between picks).
                            _handsBone = HandsBone(_handsG, hp.point);
                            // On her toes: the hands close around them and squeeze (no stroking, the grip stays put).
                            var toes = ToesNear(_handsG, hp.point);
                            if (ToeGrip && !_handsChest && !_handsGrip && toes != null && !_handsHaveTarget) { _handsGrip = true; _handsBone = toes; }
                            if (_handsGrip) { if (_handsHaveTarget) goto skipRetarget; _handsBone = toes ?? _handsBone; }
                            if (_handsBone != null) { bool sw = SwellForPick(); _handsLocalP = _handsBone.InverseTransformPoint(hp.point); _handsLocalN = _handsBone.InverseTransformDirection(hp.normal); if (sw) UnswellAfterPick(); }   // in the swollen bone's frame: the render puts the swell back on it
                            _handsTarget = hp.point; _handsNormal = hp.normal; _handsHaveTarget = true;
                            _handsMesh = hp.renderer; _handsPart = hp.part; _handsPartPoint = hp.point; _handsPickedAt = Time.time;
                            _handsBare = _handsAny ? (hp.part == BodyPart.Head ? false : hp.part == BodyPart.ButtLeft || hp.part == BodyPart.ButtRight ? IsAkipo(_handsG) : BareSkin(_handsG, hp)) : _handsButt ? (hp.part == BodyPart.Tummy ? BareSkin(_handsG, hp) : hp.part == BodyPart.Arm ? IsAkipo(_handsG) || BareSkin(_handsG, hp) : IsAkipo(_handsG)) : BareSkin(_handsG, hp);
                        skipRetarget:;
                        }
                    }
                    if (_debug.Value && Time.time >= _handsLogAt) { _handsLogAt = Time.time + 1f; Log.LogInfo($"[Hands] pick ok={ok} part={hp.part} dist={hp.distance:0.00} target={_handsHaveTarget} mesh={hp.renderer} bare={_handsBare} w={_handsW:0.00}"); }
                    // high or low hold, from where on the screen your hands are
                    try { pa?.animator?.SetFloat("FootStopBlend", Mathf.Clamp01(mouse.y / Screen.height)); } catch { }
                }
                if (!_handsUp && pa?.animator != null) { try { pa.animator.ResetTrigger("Idle"); pa.animator.SetTrigger("FootStop"); } catch { } _handsUp = true; Log.LogInfo("[Hands] up"); }
            }
            else if (_handsUp)
            {
                try { pa?.animator?.ResetTrigger("FootStop"); pa?.animator?.SetTrigger("Idle"); } catch { }
                _handsUp = false; Log.LogInfo("[Hands] down");
            }
            if (!pressing) _handsLostSince = -1f;
            bool lost = _handsLostSince > 0f && Time.time - _handsLostSince > 0.2f;   // walked away / off her leg: the hands draw back
            bool show = want && _handsHaveTarget && !lost;
            _handsW = Mathf.MoveTowards(_handsW, show ? 1f : 0f, Time.deltaTime * (show ? 9f : 3f));   // a massage: both hands are on her right away
            if (_handsW <= 0f) { _markPrevPos[0] = _markPrevPos[1] = Vector3.zero; _handsGrip = false; }
            if (_handsW <= 0f) { _handsHaveTarget = false; _handsSmoothOn = false; _handsScale = 0f; _hHas[0] = _hHas[1] = false; _hSmoothOn[0] = _hSmoothOn[1] = false; }
            if (_handsW <= 0f) foreach (var sh in _hShadow) if (sh != null && sh.activeSelf) sh.SetActive(false);
        }

        // ---------------------------------------------------------------- a poke / slap with your own right hand
        private float _jabStart = -1f, _jabScale;
        private Vector3 _jabP, _jabN;
        private bool _jabSlap;

        private bool _jabRight = true, _jabPalm;

        private void StartJab(Vector3 p, Vector3 n, bool slap, bool right = true, Giantess target = null, bool palm = false)
        {
            if (!_hands3D.Value) return;
            _jabPalm = palm;
            if (target != null && !IsClimbing() && !(Plugin_Active.Poses.TryGetValue(target, out Pose tp) && tp == Pose.Free)) return;   // only at the one you can walk up to
            if (Time.frameCount - Plugin_Active.HeldFrame <= 3 || (!IsClimbing() && !Plugin_Active.Poses.Any(kv => kv.Key != null && kv.Value == Pose.Free))) return;   // only while you can move about
            if (!FindArms()) return;
            if (_handsW > 0f) { _handsW = 0f; _handsHaveTarget = false; _handsSmoothOn = false; _hHas[0] = _hHas[1] = false; _hSmoothOn[0] = _hSmoothOn[1] = false; }   // the resting hands give way to the poke
            _jabStart = Time.time; _jabP = p; _jabN = n.sqrMagnitude > 1e-6f ? n.normalized : Vector3.up; _jabSlap = slap; _jabScale = 0f; _jabRight = right; _lastJabRight = right; _lastJabAt = Time.time;
        }

        /// <summary>Right hand only: in, a short touch, back out (~0.3 s). Index finger out for a poke, open palm for a slap.</summary>
        private bool ApplyJab()
        {
            var cam = Camera.main;
            float dur = (_jabSlap ? 0.36f : 0.34f) * (_debug.Value && Input.GetKey(KeyCode.LeftAlt) ? 5f : 1f), t = (Time.time - _jabStart) / dur;   // debug: hold Left Alt for slow motion
            bool r = _jabRight;
            Transform palmJ = r ? _palmR : _palmL, bicepJ = r ? _bicepR : _bicepL, foreJ = r ? _foreR : _foreL, midJ = r ? _midR : _midL, thumbJ = r ? _thumbR : _thumbL;
            var fingJ = r ? _fingersR : _fingersL; var thumbsJ = r ? _thumbsR : _thumbsL;
            if (cam == null || t >= 1f || palmJ == null || bicepJ == null || foreJ == null || midJ == null || thumbJ == null)
            {
                _jabStart = -1f;
                _armsT.localPosition = _armsBaseLocal; _armsT.localScale = _armsBaseScale;
                if (_fingersBent) { RestFingers(); _fingersBent = false; }
                return false;
            }
            RestFingers(); _fingersBent = true;
            _armsT.localPosition = _armsBaseLocal; _armsT.localScale = _armsBaseScale;
            float armLen = Vector3.Distance(bicepJ.position, foreJ.position) + Vector3.Distance(foreJ.position, palmJ.position);
            float dcam = Vector3.Distance(cam.transform.position, _jabP);
            if (_jabScale <= 0f) _jabScale = armLen > 1e-4f ? Mathf.Clamp(dcam * 1.15f / armLen, 0.05f, 1f) : 1f;
            _armsT.localScale = _armsBaseScale * _jabScale;
            { var cj = Camera.main; if (cj != null) _armsT.position -= cj.transform.up * armLen * _jabScale * ShoulderDrop; }   // shoulders below your eyes, not at your ears
            // in fast, a moment on her skin, back a little slower
            float reach = t < 0.35f ? Mathf.SmoothStep(0f, 1f, t / 0.35f) : t < 0.5f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (t - 0.5f) / 0.5f);
            float w = Mathf.Clamp01(Mathf.Min(t / 0.12f, (1f - t) / 0.2f));
            float handLen = Vector3.Distance(palmJ.position, midJ.position) * 2.2f;
            Vector3 toward = (_jabP - cam.transform.position).normalized;
            Vector3 goal; Vector3 n, fingersWant;
            // A poke: flat hand, fingers together and straight, the fingertips to the spot.
            // Wound up (power): a fist, the knuckles to the spot. Palm facing down either way.
            Vector3 dir = Vector3.Slerp(toward, -_jabN, 0.4f).normalized;
            if (_jabPalm)
            {
                // a slap: the open palm flat onto her skin, swung in from your side
                n = _jabN;
                fingersWant = Vector3.ProjectOnPlane(cam.transform.up, n); if (fingersWant.sqrMagnitude < 1e-4f) fingersWant = Vector3.ProjectOnPlane(cam.transform.forward, n);
                fingersWant.Normalize();
                Vector3 c = _jabP + n * handLen * 0.12f - fingersWant * handLen * 0.35f;
                goal = c + (cam.transform.right * (r ? 0.9f : -0.9f) + n * 0.6f) * handLen * (1f - reach);
                ReachIK(bicepJ, foreJ, palmJ, Vector3.Lerp(palmJ.position, goal, w), -cam.transform.up + cam.transform.right * (r ? 0.6f : -0.6f));
                LayPalm(palmJ, midJ, thumbJ, n, fingersWant, w, r);
                return true;
            }
            fingersWant = dir;
            n = Vector3.ProjectOnPlane(cam.transform.up, dir).normalized; if (n.sqrMagnitude < 1e-4f) n = cam.transform.up;
            float tip = handLen * (_jabSlap ? 0.5f : 0.95f);   // palm to the knuckles / to the fingertips
            Vector3 contact = _jabP - dir * tip;
            goal = contact - dir * handLen * 1.1f * (1f - reach);
            ReachIK(bicepJ, foreJ, palmJ, Vector3.Lerp(palmJ.position, goal, w), -cam.transform.up + cam.transform.right * (r ? 0.6f : -0.6f));
            if (_jabSlap)
            {
                // the fist: wrist up a bit (the hand tilted up from the punch line, not hanging)
                fingersWant = (fingersWant + cam.transform.up * 0.45f).normalized;
                n = Vector3.ProjectOnPlane(cam.transform.up, fingersWant).normalized; if (n.sqrMagnitude < 1e-4f) n = cam.transform.up;
            }
            LayPalm(palmJ, midJ, thumbJ, n, fingersWant, w, r);
            if (_jabSlap && fingJ != null)
            {
                FistFingers(fingJ, n, w);   // a fist: each finger rolled up joint by joint
                TuckThumb(thumbsJ, fingJ, w);
                // and the thumb further in, under the palm, its joints curled
                if (thumbsJ != null && thumbsJ.Length >= 3)
                {
                    for (int j = 0; j < 3; j++)
                    {
                        Vector3 seg = (j < 2 ? thumbsJ[j + 1].position - thumbsJ[j].position : thumbsJ[2].position - thumbsJ[1].position);
                        Vector3 ax = Vector3.Cross(seg, -n);
                        if (ax.sqrMagnitude < 1e-12f) continue;
                        thumbsJ[j].rotation = Quaternion.AngleAxis((j == 0 ? 25f : 35f) * w, ax.normalized) * thumbsJ[j].rotation;
                    }
                }
            }
            return true;
        }

        /// <summary>After the game's own LateUpdate: slide the arms so the palms rest on her skin.</summary>
        private void ApplyHands()
        {
            if (_armsT == null) return;
            if (_handsW <= 0f && _jabStart > 0f && ApplyJab()) return;
            if (_handsW <= 0f || !_handsHaveTarget || _palmL == null || _palmR == null)
            {
                if (_handsW <= 0f && (_armsT.localPosition != _armsBaseLocal || _armsT.localScale != _armsBaseScale)) { _armsT.localPosition = _armsBaseLocal; _armsT.localScale = _armsBaseScale; }
                if (_handsW <= 0f && _fingersBent) { RestFingers(); _fingersBent = false; }
                return;
            }
            RestFingers(); _fingersBent = true;
            _armsT.localPosition = _armsBaseLocal; _armsT.localScale = _armsBaseScale;
            if (_handsBone != null) { _handsTarget = _handsBone.TransformPoint(_handsLocalP); _handsNormal = _handsBone.TransformDirection(_handsLocalN); }
            // Picks come ~12 times a second: glide between them instead of jumping.
            if (!_handsSmoothOn) { _handsSmoothP = _handsTarget; _handsSmoothN = _handsNormal; _handsPrevP = _handsTarget; _handsSway = 0f; _handsSmoothOn = true; }
            float k = 1f - Mathf.Exp(-9f * Time.deltaTime);
            _handsSmoothP = Vector3.Lerp(_handsSmoothP, _handsTarget, k);
            _handsSmoothN = Vector3.Slerp(_handsSmoothN, _handsNormal, k);
            if (_pkPalm) { _handsBone = null; _handsTarget = _handsSmoothP = _pkSeat; _handsSmoothN = Vector3.down; }   // she sits on it: no lagging behind
            Vector3 tgtP = _handsSmoothP, tgtN = _handsSmoothN;
            // The arms stay where they are (under your view, like carrying something); they are scaled to her distance
            // and bent at shoulder and elbow so the palms reach her skin, side by side.
            var camS = Camera.main;
            if (camS == null || _bicepL == null || _bicepR == null || _foreL == null || _foreR == null) return;
            float w = Mathf.SmoothStep(0f, 1f, _handsW);
            float armLen = Vector3.Distance(_bicepL.position, _foreL.position) + Vector3.Distance(_foreL.position, _palmL.position);
            _armReach = armLen * 1.1f / YouScale;   // measured at full size (the scale is reset above); you may be shrunk just now, but not for ever
            float dcam = Vector3.Distance(camS.transform.position, tgtP);
            // Distance is taken up at the elbows: the arms only shrink a little (very close), the rest is bending.
            // The size glides (no bouncing while she sways or you step).
            float scaleTo = armLen > 1e-4f ? Mathf.Clamp(dcam * 1.15f / armLen, 0.05f, ShrunkNow ? ShrinkArmGrow() : 1f) : 1f;   // shrunk: the arms may grow back toward their normal reach
            _handsScale = _handsScale <= 0f ? scaleTo : Mathf.Lerp(_handsScale, scaleTo, 1f - Mathf.Exp(-4f * Time.deltaTime));
            _armsT.localScale = _armsBaseScale * Mathf.Lerp(1f, _handsScale, w);
            _armsT.position -= camS.transform.up * armLen * Mathf.Lerp(1f, _handsScale, w) * ShoulderDrop * w;   // shoulders below your eyes, not at your ears
            Vector3 n0 = tgtN.sqrMagnitude > 1e-6f ? tgtN.normalized : -camS.transform.forward;
            float handLen = _midL != null ? Vector3.Distance(_palmL.position, _midL.position) * 2.2f : dcam * 0.2f;   // at the arms' current size
            float thick = handLen * 0.12f;   // the palm's thickness: rest on the skin, not in it (or above it)
            // At the edge of your reach only the fingertips touch (massaging with them); close enough: the whole palm.
            float reachRatio = armLen > 1e-4f ? dcam * 1.15f / (armLen * (ShrunkNow ? ShrinkArmGrow() : 1f)) : 0f;
            _handsTip = Mathf.Lerp(_handsTip, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.8f, 1.05f, reachRatio)), 1f - Mathf.Exp(-6f * Time.deltaTime));
            _handsSideVec = Vector3.ProjectOnPlane(camS.transform.right, n0).normalized * dcam * Mathf.Tan(camS.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.245f;   // a little gap between the hands
            Vector3 before = (_palmL.position + _palmR.position) * 0.5f;

            // Sway: stroking sideways, the wrists lead and the fingers trail behind.
            float distS = Mathf.Max(0.01f, dcam);
            float lateral = Time.deltaTime > 0f ? Vector3.Dot(tgtP - _handsPrevP, camS.transform.right) / distS / Time.deltaTime : 0f;
            _handsPrevP = tgtP;
            _handsSway = Mathf.Lerp(_handsSway, Mathf.Clamp(-lateral * 40f, -22f, 22f), 1f - Mathf.Exp(-6f * Time.deltaTime));

            // Climbing her leg: your left hand holds on (a fixed grip a little higher up), only the right one strokes.
            bool climb = !_handsGrip && !_handsChest && !_handsButt && _handsBone != null && IsClimbing();
            if (climb && _anchorBone == null)   // one grip per climb: it stays put
            {
                Vector3 up = _handsG != null ? _handsG.transform.up : Vector3.up;
                Vector3 side = _handsSideVec.sqrMagnitude > 1e-8f ? _handsSideVec.normalized : camS.transform.right;
                // a different height each time: sometimes above, sometimes below the stroking hand (as when climbing)
                float lvl = -1.3f;   // below the stroking hand
                Vector3 ap = tgtP + Vector3.ProjectOnPlane(up, n0).normalized * handLen * lvl - side * handLen * 0.45f;
                _anchorBone = _handsBone; _anchorLP = _handsBone.InverseTransformPoint(ap); _anchorLN = _handsBone.InverseTransformDirection(n0);
            }
            if (!climb || _handsW <= 0f) _anchorBone = null;

            for (int i = 0; i < 2; i++)
            {
                bool right = i == 1;
                bool holding = climb && !right;
                Transform bicep = right ? _bicepR : _bicepL, fore = right ? _foreR : _foreL, palm = right ? _palmR : _palmL;
                Transform mid = right ? _midR : _midL, thumb = right ? _thumbR : _thumbL;
                // this hand's spot: its own pick if it found her skin, else beside the middle one
                Vector3 hp = tgtP + (right ? _handsSideVec : -_handsSideVec), hn = n0;
                if (_hHas[i] && _hBone[i] != null && !_handsGrip) { hp = _hBone[i].TransformPoint(_hLocalP[i]); hn = _hBone[i].TransformDirection(_hLocalN[i]).normalized; }
                if (_handsCircle && !climb && !_handsGrip)
                {
                    // both buttons: the hands a little further apart, each drawing slow circles on her skin
                    Vector3 sd = _handsSideVec.sqrMagnitude > 1e-8f ? _handsSideVec.normalized : camS.transform.right;
                    Vector3 up2 = Vector3.Cross(hn, sd).normalized;
                    float ang = Time.time * Mathf.PI * 2f * 0.6f * (right ? 1f : -1f);
                    hp += sd * (right ? 1f : -1f) * handLen * 0.3f + (sd * Mathf.Cos(ang) + up2 * Mathf.Sin(ang)) * handLen * 0.22f;
                }
                // her mouth: one hand, in the middle; the other hangs down out of view
                if (_handsAny && _handsG != null && _handsG == _kissG && _kiss != KissPhase.None)
                {
                    if (right) { hp = tgtP; float op = _kiss == KissPhase.Trap ? 1f : Mathf.InverseLerp(0.5f, 1f, _kissK); hn = Vector3.Slerp(n0, camS.transform.up, op).normalized; }   // open: palm down on her tongue, fingers forward
                    else { hp = camS.transform.position + camS.transform.forward * handLen * 0.6f - camS.transform.up * handLen * 4f - camS.transform.right * handLen; hn = camS.transform.up; }
                }
                if (_handsTiny)
                {   // so small a head: one hand; the other stays down
                    if (right) { hp = tgtP; hn = n0; }
                    else { hp = camS.transform.position + camS.transform.forward * handLen * 0.6f - camS.transform.up * handLen * 4f - camS.transform.right * handLen; hn = camS.transform.up; }
                }
                if (!right && _pkPalm && PpOn && !CupLeft) { PkPokeHand(camS, bicep, fore, palm, mid, thumb, handLen, w); _hSmoothOn[0] = false; _pairSkin[0] = hp; _pairN[0] = hn; continue; }   // poking her: PokeRunner.HandPlay.cs
                bool cup = !right && CupLeft; Vector3 cupFingers = default, cupC = default; float cupR = 0f;
                if (cup) { CupGrip(camS, out cupC, out hn, out cupFingers, out cupR); hp = cupC; }   // (it stands on your open palm)
                if (climb) { if (holding) { hp = _anchorBone.TransformPoint(_anchorLP); hn = _anchorBone.TransformDirection(_anchorLN).normalized; } else { hp = tgtP; hn = n0; } }
                if (_handsGrip)
                {
                    // around her toes from both sides, palms facing each other
                    Vector3 sideDir = _handsSideVec.sqrMagnitude > 1e-8f ? _handsSideVec.normalized : camS.transform.right;
                    float gap = handLen * 0.32f;
                    hp = tgtP + sideDir * (right ? gap : -gap);
                    hn = (right ? sideDir : -sideDir);   // "skin" faces the hand: the palm presses toward the toes
                }
                if (!_hSmoothOn[i]) { _hSmoothP[i] = hp; _hSmoothN[i] = hn; _hSmoothOn[i] = true; }
                if (holding || cup || _pkPalm && right) { _hSmoothP[i] = hp; _hSmoothN[i] = hn; }   // a grip doesn't glide: it is where it is
                _hSmoothP[i] = Vector3.Lerp(_hSmoothP[i], hp, k);
                _hSmoothN[i] = Vector3.Slerp(_hSmoothN[i], hn, k).normalized;
                hp = _hSmoothP[i]; hn = _hSmoothN[i];

                // palm orientation for this spot
                Vector3 n = hn;
                float graze = 1f - Mathf.Clamp01(Vector3.Dot(n, -camS.transform.forward));
                bool kissHand = right && (_pkPalm || _handsAny && _handsG != null && _handsG == _kissG && _kiss != KissPhase.None);   // (or the open palm she sits on: flat, fingers forward)
                if (!_handsGrip && !kissHand && !cup) n = Vector3.Slerp(n, -camS.transform.forward, graze * 0.55f).normalized;   // at her leg's edge: lean toward you
                Vector3 fingersWant = kissHand ? Vector3.ProjectOnPlane(camS.transform.forward, n) : Vector3.ProjectOnPlane(camS.transform.up, n);
                if (fingersWant.sqrMagnitude < 1e-4f) fingersWant = Vector3.ProjectOnPlane(camS.transform.forward, n);
                fingersWant = Quaternion.AngleAxis(_handsGrip || holding ? 0f : _handsSway, n) * fingersWant.normalized;
                if (cup) fingersWant = cupFingers;
                Vector3 goal = hp + hn * (thick - Dent3D.DepthNow);   // into the dent her skin makes
                if (_handsAny) goal -= fingersWant * handLen * 0.35f;   // the palm's middle on your cursor (not the heel of the hand: the fingers reached far above it)
                if (_handsTip > 0.01f && !_handsGrip && !holding && !cup)
                {
                    // fingertips: the wrist stays back from her skin, the fingers reach down to it
                    goal += (hn * 0.75f - fingersWant * 0.35f) * handLen * _handsTip;
                    var tilt = Quaternion.AngleAxis(55f * _handsTip, Vector3.Cross(fingersWant, -n));
                    fingersWant = tilt * fingersWant; n = tilt * n;
                }
                ReachIK(bicep, fore, palm, Vector3.Lerp(palm.position, goal, w), -camS.transform.up + camS.transform.right * (right ? 0.6f : -0.6f));
                Quaternion wrist0 = Quaternion.Inverse(fore.rotation) * palm.rotation;
                LayPalm(palm, mid, thumb, n, fingersWant.normalized, w, right);
                if (_pkPalm && right || cup)
                {   // palm up: that turn comes from the whole forearm, not from the wrist alone
                    Vector3 axis = (palm.position - fore.position).normalized; Quaternion hand = palm.rotation, d = hand * Quaternion.Inverse(fore.rotation * wrist0);
                    float turn = Mathf.DeltaAngle(0f, 2f * Mathf.Rad2Deg * Mathf.Atan2(Vector3.Dot(new Vector3(d.x, d.y, d.z), axis), d.w));
                    // a third each at the shoulder, the elbow and the wrist: all of it in one joint wrings the arm like a cloth. (Always the way a right arm really turns, thumb outwards: never the other way round at half a turn.)
                    if (right && turn > 100f) turn -= 360f; else if (!right && turn < -100f) turn += 360f; Quaternion f0 = fore.rotation; Vector3 upper = (fore.position - bicep.position).normalized;
                    bicep.rotation = Quaternion.AngleAxis(turn / 3f, upper) * bicep.rotation;
                    fore.rotation = Quaternion.AngleAxis(turn * 2f / 3f, axis) * f0; palm.rotation = hand;
                }
                if (_handsGrip)
                {
                    // squeezing: the fingers wrap around, tightening and easing in a slow rhythm
                    float squeeze = 0.5f + 0.5f * Mathf.Sin(Time.time * 2f * Mathf.PI * 0.9f);
                    GripFingers(right ? _fingersR : _fingersL, right ? _thumbsR : _thumbsL, hn, 45f + 30f * squeeze, w);
                }
                else if (cup) GripFingers(_fingersL, _thumbsL, hn, Mathf.Lerp(60f, 15f, Mathf.InverseLerp(0.1f, 0.35f, cupR / handLen)), w);   // the fingers come up round it a little, the less the wider it is
                else if (holding) { SpreadFingers(_fingersL, _thumbsL, 1f, w); GripFingers(_fingersL, _thumbsL, hn, 32f, w); }   // holding on: fingers spread wide, gripping a little
                else CurlMitten(right ? _fingersR : _fingersL, right ? 1 : 0, hn, thick, w);
                if (!holding && !cup) TuckThumb(right ? _thumbsR : _thumbsL, right ? _fingersR : _fingersL, w);
                Vector3 ctr = mid != null ? (palm.position + mid.position) * 0.5f : palm.position;
                _pairSkin[i] = ctr - hn * Vector3.Dot(ctr - hp, hn); _pairN[i] = hn;
                // (a contact shadow under the hands looked poor on her curved skin: left out)
            }
            // One mark for both hands (two overlapping marks would double the color between them).
            {
                if (climb) _pairSkin[0] = _pairSkin[1];   // only the stroking hand leaves a mark
                Vector3 across = _pairSkin[1] - _pairSkin[0];
                Vector3 nAvg = (_pairN[0] + _pairN[1]).normalized;
                if (_handsBare) LeaveMark(0, (_pairSkin[0] + _pairSkin[1]) * 0.5f, nAvg, handLen, w, across.magnitude, across);
            }
            // Her soft parts give way under your palms: calf, thigh, butt (a real dent in her skin mesh).
            if (_skinDent.Value)
            {
                bool butt = _handsPart == BodyPart.ButtLeft || _handsPart == BodyPart.ButtRight || (_handsPart == BodyPart.Tummy && IsButtArea(_handsG, _handsPartPoint));
                bool leg = _handsPart == BodyPart.Leg, arm = _handsPart == BodyPart.Arm;
                bool tummy = !butt && _handsPart == BodyPart.Tummy && BareTummy(_handsMesh) && IsTummy(_handsG, _handsPartPoint);   // the front of her belly: soft too
                bool breast = _handsPart == BodyPart.BreastLeft || _handsPart == BodyPart.BreastRight;
                if (breast && w > 0.05f)
                {
                    // her breasts: a dent under your palms, and the physics gives way a little too
                    Dent3D.Press(_handsG, _handsMesh, _pairSkin[0], _pairN[0], _pairSkin[1], _pairN[1], handLen * 0.8f, handLen * 0.16f * 1.2f * w);
                    var bo = _handsG?.variation?.currentOutfitVariation;
                    var bc = bo == null ? null : _handsPart == BodyPart.BreastLeft ? bo.Breast_L : bo.Breast_R;
                    if (bc != null && bc.isActiveAndEnabled && Time.time >= _physPushAt)
                    {
                        _physPushAt = Time.time + 0.3f;
                        bc.AddForce(-(_pairN[0] + _pairN[1]).normalized, _jiggleForce.Value * 0.2f * PlayerSizeFactor());
                    }
                }
                // Where her outfit has physics there (the twins' thighs and butt), your hands push that instead.
                MagicaCloth2.MagicaCloth[] phys = null;
                if (butt || leg)
                {
                    var an = _handsG != null ? _handsG.animator : null;
                    bool thigh = an != null && (_handsBone == an.GetBoneTransform(HumanBodyBones.LeftUpperLeg) || _handsBone == an.GetBoneTransform(HumanBodyBones.RightUpperLeg));
                    var hipsT = an != null ? an.GetBoneTransform(HumanBodyBones.Hips) : null;
                    bool herLeft = hipsT != null && Vector3.Dot(_handsPartPoint - hipsT.position, _handsG.transform.right) < 0f;
                    var o = _handsG?.variation?.currentOutfitVariation;
                    if (o != null) phys = butt ? (herLeft ? o.ButtPhysics_L : o.ButtPhysics_R) : thigh ? (herLeft ? o.ThighPhysics_L : o.ThighPhysics_R) : null;
                    if (phys != null && !phys.Any(c => c != null && c.isActiveAndEnabled)) phys = null;
                }
                if (phys != null && w > 0.05f)
                {
                    if (Time.time >= _physPushAt)
                    {
                        // a push every so often while you press – more when you rub
                        _physPushAt = Time.time + 0.25f;
                        Vector3 dir = -(_pairN[0] + _pairN[1]).normalized;
                        float rub = Mathf.Clamp01((_markSpeed[0] + _markSpeed[1]) * 0.5f);
                        foreach (var c in phys) if (c != null && c.isActiveAndEnabled) c.AddForce(dir, _jiggleForce.Value * (0.25f + 0.5f * rub) * PlayerSizeFactor());
                    }
                }
                else if ((butt || leg || arm || tummy) && !_handsGrip && w > 0.05f)
                {
                    float widen = 0f, tk = tummy ? TuckDent(out widen) : 0f;   // ticklish: she pulls it in, wide
                    float soft = butt ? 1.4f : tummy ? 1.0f + 1.5f * tk : arm ? 0.6f : Softness(_handsG, _handsBone, n0);   // her butt: the softest; arms: firmer
                    int last = climb ? 1 : 0;   // climbing: only the stroking hand presses
                    Dent3D.Press(_handsG, _handsMesh, _pairSkin[last], _pairN[last], _pairSkin[1], _pairN[1], handLen * 0.8f * (1f + widen), handLen * 0.16f * soft * w);
                }
            }
            if (_debug.Value && Time.time >= _handsLogAt - 0.5f && Time.time < _handsLogAt - 0.48f)
                Log.LogInfo($"[Hands] palms {before} -> {(_palmL.position + _palmR.position) * 0.5f}, arms local {_armsT.localPosition}");
        }

        // slurped in: your whole arm out of sight (it would hang in front of your turned view)
        private Renderer[] _kissArmR; private bool _kissArmHidden;
        private void KissHideArms(bool hide)
        {
            if (hide == _kissArmHidden || _armsT == null && !(hide && FindArms())) return;
            if (hide) _kissArmR = _armsT.GetComponentsInChildren<Renderer>(false);
            if (_kissArmR != null) foreach (var r in _kissArmR) if (r != null) r.forceRenderingOff = hide;
            _kissArmHidden = hide;
        }

        /// <summary>Like a mitten: the four fingers bend together, only the natural way (about the knuckle line, toward
        /// the palm), as far as her skin under the fingertips asks – none on flat or straight skin.</summary>
        private void CurlMitten(Transform[][] fingers, int h, Vector3 n, float thick, float w)
        {
            if (fingers == null || fingers.Length < 2 || w <= 0f) return;
            var mid = fingers[Mathf.Min(1, fingers.Length - 1)];
            Transform j1 = mid[0], j2 = mid[1], j3 = mid[2];
            Vector3 tip = j3.position + (j3.position - j2.position);
            _tipPrev[h] = tip; _tipSeen[h] = true;   // (the pose before the bend: next pick looks there)
            Vector3 axis = fingers[fingers.Length - 1][0].position - fingers[0][0].position;   // knuckle line
            Vector3 v = tip - j1.position;
            if (axis.sqrMagnitude < 1e-12f || v.sqrMagnitude < 1e-12f) return;
            axis.Normalize();
            if (Vector3.Dot(Vector3.Cross(axis, v), -n) < 0f) axis = -axis;   // positive = the tip goes toward her (palm side)
            float target;
            if (_tipHas[h])
            {
                Vector3 want = _tipHitP[h] + _tipHitN[h] * thick * 0.4f - j1.position;
                target = Vector3.SignedAngle(Vector3.ProjectOnPlane(v, axis), Vector3.ProjectOnPlane(want, axis), axis);
                target = Mathf.Clamp(target, -10f, 50f);
            }
            else target = 25f;   // the fingertips are past the edge of her limb: wrap around it
            _mitA[h] = Mathf.Lerp(_mitA[h], target, 1f - Mathf.Exp(-12f * Time.deltaTime));
            float a = _mitA[h] * w;
            if (Mathf.Abs(a) < 0.5f) return;
            foreach (var f in fingers)
            {
                Vector3 ax = axis;   // same bend for all four, each about its own knuckle
                f[0].rotation = Quaternion.AngleAxis(a * 0.55f, ax) * f[0].rotation;
                f[1].rotation = Quaternion.AngleAxis(a * 0.45f, ax) * f[1].rotation;
            }
        }

        /// <summary>The thumb folds in along the index finger (a flat, stroking hand – not a "stop" hand).</summary>
        private static void TuckThumb(Transform[] thumb, Transform[][] fingers, float w)
        {
            if (thumb == null || fingers == null || fingers.Length == 0 || w <= 0f) return;
            var index = fingers[0];
            Vector3 tip = thumb[2].position + (thumb[2].position - thumb[1].position);
            Vector3 v = tip - thumb[0].position;
            // aim the thumb tip at the side of the index finger's middle joint
            Vector3 want = index[1].position - thumb[0].position;
            if (v.sqrMagnitude < 1e-10f || want.sqrMagnitude < 1e-10f) return;
            var full = Quaternion.FromToRotation(v, want);
            thumb[0].rotation = Quaternion.Slerp(Quaternion.identity, full, 0.4f * w) * thumb[0].rotation;
        }

        // Stroked skin: a faint warm flush where your hands went, fading slowly.
        private sealed class Mark { public GameObject go; public MeshRenderer mr; public Transform bone; public Vector3 lp, ln; public float born, size, sizeX, red, soft = 1f, life = MarkLife, power; public Vector3 lr; public bool press; public float lastHeld; public int kind; public float dim = 1f; public Mark link; public int hits; public float bruiseAt = -1f; }   // kind: 0 trail, 1 impact, 2 impact flare, 3 rim around a press

        /// <summary>
        /// How much her skin gives at this spot (0..1): the thigh and calf are soft, the shin's front, the knee and
        /// the top of the foot are hard (bone right under the skin) – pressing there barely changes the color.
        /// </summary>
        private static float Softness(Giantess g, Transform bone, Vector3 n)
        {
            var anim = g != null ? g.animator : null;
            if (anim == null || bone == null) return 1f;
            Vector3 fwd = g.transform.forward;
            bool lower = bone == anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg) || bone == anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            bool foot = bone == anim.GetBoneTransform(HumanBodyBones.LeftFoot) || bone == anim.GetBoneTransform(HumanBodyBones.RightFoot);
            float front = Vector3.Dot(n.normalized, fwd);
            if (lower) return Mathf.Lerp(0.9f, 0.3f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.2f, 0.6f, front)));   // calf soft, shin hard
            if (foot) return Vector3.Dot(n.normalized, g.transform.up) > 0.3f ? 0.35f : 0.6f;   // top of the foot hard, sole firmer
            return 1f;   // thigh
        }
        private readonly List<Mark> _marks = new List<Mark>();
        private readonly Vector3[] _lastMarkAt = new Vector3[2];
        private MaterialPropertyBlock _markMpb;
        private Material _markMat;
        private const float MarkLife = 15f;
        private readonly Mark[] _pressMark = new Mark[2], _rimMark = new Mark[2];
        private Material _rimMat;
        private readonly List<(Vector3 c, float r, float f)> _pressNow = new List<(Vector3, float, float)>();
        private readonly Vector3[] _markPrevPos = new Vector3[2];
        private readonly float[] _markSpeed = new float[2];

        /// <summary>Touching her glasses leaves a fingerprint smudge on the lens for a while.</summary>
        private Mark NewRimMark()
        {
            var m = NewMark(); if (m == null) return null;
            if (_rimMat == null)
            {
                _rimMat = new Material(_markMat) { mainTexture = MakeRingTexture() };
                if (_rimMat.HasProperty("_BaseMap")) _rimMat.SetTexture("_BaseMap", _rimMat.mainTexture);
            }
            m.mr.sharedMaterial = _rimMat;
            return m;
        }

        private static Texture2D MakeRingTexture()
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx * 1.3f + dy * dy);
                    float a = Mathf.Exp(-Mathf.Pow((r - 0.68f) / 0.16f, 2f));   // a soft band just outside the pale spot
                    px[y * n + x] = new Color(1f, 1f, 1f, a);
                }
            tex.SetPixels32(px); tex.Apply();
            return tex;
        }

        private Mark NewMark()
        {
            if (_markMat == null)
            {
                Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
                if (sh == null) return null;
                _markMat = new Material(sh) { mainTexture = _blobTex ??= MakeBlobTexture(), renderQueue = 3000 };
                if (_markMat.HasProperty("_BaseMap")) _markMat.SetTexture("_BaseMap", _markMat.mainTexture);
                _markMpb = new MaterialPropertyBlock();
            }
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "LFPokeMark";
            var col = go.GetComponent<Collider>(); if (col != null) Destroy(col);
            DontDestroyOnLoad(go);
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = _markMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            return new Mark { go = go, mr = go.GetComponent<MeshRenderer>() };
        }

        private float _lastFootTap = -10f; private Giantess _lastFootTapG;
        private bool _impactHitOk; private Vector3 _impactPoint, _impactNormal;

        /// <summary>
        /// A hard (wound-up) poke or slap leaves a mark, following the skin's "triple response": a moment of pallor,
        /// a red mark rising within seconds where you hit, a wider, fainter flush spreading around it over the next
        /// ~15–30 s, then a slow fade (minutes in life – here up to about a minute and a half, by power).
        /// </summary>
        /// <summary>Her hip width (a measure of her size); 0 if unknown.</summary>
        private static float BodyScale(Giantess g)
        {
            try
            {
                var a = g?.animator; if (a == null) return 0f;
                var l = a.GetBoneTransform(HumanBodyBones.LeftUpperLeg); var r = a.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                return l != null && r != null ? Vector3.Distance(l.position, r.position) : 0f;
            }
            catch { return 0f; }
        }

        /// <summary>
        /// Akipo's skin under her skirt (upper thigh, butt) is baked darker in her texture: a mark there would glow.
        /// Much fainter there.
        /// </summary>
        private static float MarkDim(Giantess g, Vector3 p)
        {
            if (!IsAkipo(g)) return 1f;
            if (IsButtArea(g, p) || OnThigh(g, p, 0.45f)) return 0.3f;
            return 1f;
        }

        private void ImpactMark(Giantess g, Vector3 p, Vector3 n, float charge, bool butt, float sizeMul = 1f, bool flare = true)
        {
            if (g == null) return;
            if (Plugin_Active.Poses.TryGetValue(g, out Pose mp) && mp == Pose.Hug) return;   // too close up in a hug: no marks
            // the nearest of her bones – the breast/butt physics bones included, so the mark jiggles along
            Transform best = null; float bd = float.MaxValue;
            foreach (var t in g.GetComponentsInChildren<Transform>())
            {
                if (t.GetComponent<Renderer>() != null) continue;
                float d = (t.position - p).sqrMagnitude; if (d < bd) { bd = d; best = t; }
            }
            // On her chest: ride the moving cloth-physics bones (their root stays at rest), so the mark bounces along.
            try
            {
                var o = g.variation?.currentOutfitVariation;
                Transform cb = null; float cd = float.MaxValue;
                foreach (var root in new[] { BreastRoot(o?.Breast_L), BreastRoot(o?.Breast_R) })
                    if (root != null)
                        foreach (var t in root.GetComponentsInChildren<Transform>())
                        {
                            if (t == root) continue;
                            float d = (t.position - p).sqrMagnitude; if (d < cd) { cd = d; cb = t; }
                        }
                if (cb != null && cd <= bd * 4f + 1e-6f) best = cb;
            }
            catch { }
            if (best == null) return;
            var cam = Camera.main;
            float dcam = cam != null ? Vector3.Distance(cam.transform.position, p) : 1f;
            // her own size, not how far you are: the same poke leaves the same spot near or far
            float body = BodyScale(g);
            float size = (body > 0f ? body * 2.5f : dcam) * (butt ? 0.22f : 0.09f) * (0.8f + 0.4f * charge) * sizeMul;
            // Again on the same spot (rubbing her cheek, pokes in a row): the existing mark lasts longer and deepens a little.
            foreach (var old in _marks)
                if (old.kind == 1 && old.go.activeSelf && old.bone == best && (old.bone.TransformPoint(old.lp) - p).magnitude < old.size * 0.5f)
                {
                    float age = Time.time - old.born;
                    // hit the same spot again and again: it bruises – purple first, later green-yellow, and it stays
                    if (++old.hits >= BruiseHits && old.bruiseAt < 0f) { old.bruiseAt = Time.time; old.life = 1e6f; if (_debug.Value) Log.LogInfo("[Mark] bruise"); }
                    old.power = Mathf.Min(Mathf.Max(old.power, charge) + 0.04f, Mathf.Max(old.power, 0.5f));
                    if (age > 2f) old.born = Time.time - 2f;   // already red: stays red, the fade starts over
                    old.life = Mathf.Max(old.life, 30f + 60f * charge);
                    return;
                }   // a palm on her butt, fingertips on her chest
            var impacts = _marks.Where(x => x.kind != 0 || x.press).ToList();
            for (int k = 1; k <= (flare ? 2 : 1); k++)
            {
                Mark m = impacts.Count(x => x.kind == k) < 12 ? NewMark() : impacts.Where(x => x.kind == k).OrderBy(x => x.bruiseAt >= 0f ? 1 : 0).ThenBy(x => x.born).First();   // bruises are reused last
                if (m == null) return;
                if (!_marks.Contains(m)) _marks.Add(m);
                m.kind = k; m.press = false; m.bone = best; m.sizeX = 0f;
                m.lp = best.InverseTransformPoint(p); m.ln = best.InverseTransformDirection(n);
                m.born = Time.time; m.power = charge; m.soft = 1f; m.red = 1f; m.dim = MarkDim(g, p); m.hits = 1; m.bruiseAt = -1f;
                m.size = k == 1 ? size : size * 2.4f;
                m.life = k == 1 ? 30f + 60f * charge : 25f + 30f * charge;
                m.go.SetActive(true);
            }
            if (_debug.Value) Log.LogInfo($"[Mark] impact {(butt ? "butt" : "chest")} power {charge:0.00} size {size:0.000} (hips {body:0.000}, cam {dcam:0.00}), lasts {30f + 60f * charge:0}s");
        }

        /// <summary>
        /// Pressed skin turns pale under the palm (the blood is pushed away) and comes back within ~1.5 s after you
        /// lift. Rubbing – the faster, the more – leaves a trail that pales first, then flushes red as the blood
        /// returns, and fades slowly.
        /// </summary>
        private readonly Vector3[] _pairSkin = new Vector3[2], _pairN = new Vector3[2];

        private void LeaveMark(int i, Vector3 onSkin, Vector3 n, float handLen, float w, float span, Vector3 across)
        {
            if (_handsG == null) return;
            // how fast this hand moves over her skin, in hand lengths per second
            bool fresh = _markPrevPos[i] == Vector3.zero || (onSkin - _markPrevPos[i]).sqrMagnitude > handLen * handLen;   // just arrived: no speed yet
            float sp = !fresh && Time.deltaTime > 0f ? (onSkin - _markPrevPos[i]).magnitude / Mathf.Max(1e-4f, handLen) / Time.deltaTime : 0f;
            if (fresh) { _markSpeed[i] = 0f; _lastMarkAt[i] = onSkin; }
            _markPrevPos[i] = onSkin;
            _markSpeed[i] = Mathf.Lerp(_markSpeed[i], Mathf.Min(sp, 6f), 1f - Mathf.Exp(-5f * Time.deltaTime));
            var bone = HandsBone(_handsG, onSkin);
            if (bone == null) return;
            // the pale press under the palm
            var pm = _pressMark[i] ??= NewMark();
            if (pm == null) return;
            if (!_marks.Contains(pm)) { pm.press = true; _marks.Add(pm); }
            pm.bone = bone; pm.lp = bone.InverseTransformPoint(onSkin); pm.ln = bone.InverseTransformDirection(n);
            pm.size = handLen * 2.1f;   // the whole hand (palm and fingers as one), the soft edge reaching past it
            pm.sizeX = span + handLen * 1.9f; pm.lr = bone.InverseTransformDirection(across);
            pm.soft = Softness(_handsG, bone, n); pm.dim = MarkDim(_handsG, onSkin);
            // around the pressed spot the pushed-out blood gathers: a faint pink rim, until you let go (then it settles back)
            var rm = _rimMark[i] ??= NewRimMark();
            if (rm != null)
            {
                if (!_marks.Contains(rm)) _marks.Add(rm);
                rm.kind = 3; rm.link = pm; rm.press = false;
                rm.bone = pm.bone; rm.lp = pm.lp; rm.ln = pm.ln; rm.lr = pm.lr; rm.soft = pm.soft; rm.dim = pm.dim;
                rm.size = pm.size * 1.45f; rm.sizeX = pm.sizeX * 1.35f;
                if (pm.go.activeSelf) rm.go.SetActive(true);
            }
            if (Input.GetMouseButton(0) && w > 0.8f)
            {
                if (!pm.go.activeSelf || Time.time - pm.lastHeld > 0.3f) { pm.born = Time.time; pm.power = 0f; pm.go.SetActive(true); }   // a new press
                // holding still pushes the blood out (deeper the longer); moving on lets it back in
                pm.power = _markSpeed[i] < 0.35f ? pm.power + Time.deltaTime : Mathf.Max(0f, pm.power - Time.deltaTime * 2f);
                pm.lastHeld = Time.time;
            }
            // a trail where the hand travelled
            if (w < 0.8f || _handsGrip || _markSpeed[i] < 0.35f || (onSkin - _lastMarkAt[i]).sqrMagnitude < (handLen * 0.3f) * (handLen * 0.3f)) return;   // holding still: only the pale press
            _lastMarkAt[i] = onSkin;
            Mark m;
            var trail = _marks.Where(x => !x.press && x.kind == 0).ToList();
            float newRed = Mathf.Clamp01((_markSpeed[i] - 0.6f) / 2.4f);
            // Already flushed here: going over it again keeps it going (a little stronger), it doesn't pile up.
            var near = trail.FirstOrDefault(x => x.go.activeSelf && x.bone != null && Time.time - x.born < MarkLife
                                                 && (x.bone.TransformPoint(x.lp) - onSkin).magnitude < handLen * 0.6f);
            if (near != null)
            {
                near.red = Mathf.Min(1f, Mathf.Max(near.red, newRed) + 0.1f * newRed);
                float a = Time.time - near.born;
                if (a > 2.3f) near.born = Time.time - 2.3f;   // back to its peak, not to a fresh start
                return;
            }
            if (trail.Count < 80) { m = NewMark(); if (m == null) return; _marks.Add(m); }
            else m = trail.OrderBy(x => x.born).First();   // reuse the oldest
            m.bone = bone; m.lp = bone.InverseTransformPoint(onSkin); m.ln = bone.InverseTransformDirection(n);
            m.born = Time.time; m.size = handLen * 2.2f; m.kind = 0; m.life = MarkLife;
            m.sizeX = span + handLen * 2f; m.lr = bone.InverseTransformDirection(across);
            m.red = Mathf.Clamp01((_markSpeed[i] - 0.6f) / 2.4f);   // a slow stroke barely flushes; rubbing does
            m.soft = Softness(_handsG, bone, n); m.dim = MarkDim(_handsG, onSkin);
            m.go.SetActive(true);
        }

        /// <summary>Every frame: the flushes stay on her skin (they follow her leg) and fade away.</summary>
        private const float MarkStackCap = 0.32f;
        private const int BruiseHits = 6;   // hard pokes on the same spot before it bruises   // the most a pile of overlapping flushes may cover
        private float _markLit = 1f, _markLitLogAt;
        /// <summary>How lit the scene is now, 0..1 (sun + ambient): day ~1, dusk lower, night low.</summary>
        private float SceneLight()
        {
            float sun = 0f;
            try { var l = RenderSettings.sun; if (l != null && l.isActiveAndEnabled) sun = l.intensity * l.color.grayscale; } catch { }
            float amb = 0f;
            try { amb = RenderSettings.ambientMode == UnityEngine.Rendering.AmbientMode.Trilight ? (RenderSettings.ambientSkyColor.grayscale + RenderSettings.ambientEquatorColor.grayscale) * 0.5f : RenderSettings.ambientLight.grayscale; amb *= Mathf.Max(0.01f, RenderSettings.ambientIntensity); } catch { }
            float lit = Mathf.Clamp(sun * 0.7f + amb * 1.2f, 0.2f, 1f);
            if (_debug.Value && Time.time > _markLitLogAt) { _markLitLogAt = Time.time + 20f; Log.LogInfo($"[Mark] scene light {lit:0.00} (sun {sun:0.00}, ambient {amb:0.00})"); }
            return lit;
        }
        private readonly Dictionary<Mark, int> _markCrowd = new Dictionary<Mark, int>();
        private void UpdateMarks()
        {
            if (_marks.Count == 0) return;
            var cam = Camera.main;
            // Pressing into a flush pushes the blood out of it too: it fades under the hand, then comes back.
            _pressNow.Clear();
            foreach (var pm in _pressMark)
                if (pm != null && pm.go != null && pm.go.activeSelf && pm.bone != null)
                {
                    float since = Time.time - pm.lastHeld;
                    float refill = 1.2f + 1.8f * Mathf.Clamp01(pm.power / 4f);
                    // only a real press (held still a moment), only right under the hands
                    float f = Mathf.Clamp01((pm.power - 0.3f) / 0.7f) * (since <= 0.05f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, since / refill));
                    if (f > 0.01f) _pressNow.Add((pm.bone.TransformPoint(pm.lp), Mathf.Max(pm.size, pm.sizeX) * 0.35f, f * 0.85f));
                }
            // Overlapping flushes must not pile up into a glow: each one gets its share, so a spot covered by n of
            // them looks like one (alpha a -> 1-(1-a)^(1/n)); only the flush of a single mark, at most.
            _markLit = SceneLight();
            _markCrowd.Clear();
            var live = _marks.Where(x => x.go != null && x.go.activeSelf && !x.press && x.kind != 3 && x.bone != null).ToList();
            foreach (var x in live)
            {
                Vector3 px = x.bone.TransformPoint(x.lp); int n0 = 0;
                foreach (var y in live)
                    if ((y.bone.TransformPoint(y.lp) - px).sqrMagnitude < (0.5f * (x.size + y.size) * 0.5f) * (0.5f * (x.size + y.size) * 0.5f)) n0++;
                _markCrowd[x] = Mathf.Max(1, n0);
            }
            foreach (var m in _marks)
            {
                if (m.go == null || !m.go.activeSelf) continue;
                float age = Time.time - m.born;
                Color pale = new Color(1f, 0.98f, 0.96f), flush = new Color(1f, 0.42f, 0.38f);
                Color c;
                if (m.press)
                {
                    // Pale while pressed (deeper the longer you hold still, up to ~1 s). After you lift, the color comes
                    // back – slower after a long press (refill ~1.2 s, up to ~3 s) – and a long press is followed by a
                    // short flush as the blood rushes back in (reactive hyperaemia).
                    float since = Time.time - m.lastHeld;
                    float hold = m.power;
                    float refill = 1.2f + 1.8f * Mathf.Clamp01(hold / 4f);
                    float flushLen = 2f + 4f * Mathf.Clamp01(hold / 4f);
                    if (m.bone == null || since > refill + flushLen) { m.go.SetActive(false); continue; }
                    float blanch = Mathf.Clamp01(hold / 1f) * 0.26f * m.soft;
                    float paleA = since <= 0.05f ? blanch : blanch * (1f - Mathf.SmoothStep(0f, 1f, since / refill));
                    float redA = since <= 0.05f ? 0f : 0.12f * m.soft * Mathf.Clamp01(hold / 3f)
                                 * Mathf.SmoothStep(0f, 1f, (since - refill * 0.5f) / (refill * 0.6f))
                                 * (1f - Mathf.SmoothStep(0f, 1f, (since - refill) / flushLen));
                    c = Color.Lerp(pale, flush, redA / Mathf.Max(1e-4f, redA + paleA)); c.a = Mathf.Max(paleA, redA);
                }
                else if (m.kind == 3)
                {
                    // the rim: builds up while the press holds, then slowly settles back after you lift
                    var pm = m.link;
                    if (pm == null || m.bone == null) { m.go.SetActive(false); continue; }
                    float since = Time.time - pm.lastHeld, hold = pm.power;
                    float back = 2.5f + 3.5f * Mathf.Clamp01(hold / 4f);
                    if (since > back) { m.go.SetActive(false); continue; }
                    float build = Mathf.SmoothStep(0f, 1f, hold / 1.5f) * 0.1f * m.soft;
                    float a = since <= 0.05f ? build : build * (1f - Mathf.SmoothStep(0f, 1f, since / back));
                    c = new Color(1f, 0.5f, 0.46f, a);
                }
                else if (m.kind != 0)
                {
                    if (age > m.life || m.bone == null) { m.go.SetActive(false); continue; }
                    float fade = 1f - Mathf.SmoothStep(0f, 1f, (age - m.life * 0.3f) / (m.life * 0.7f));
                    if (m.kind == 1 && m.bruiseAt >= 0f)
                    {
                        // a faint bruise: red -> purple (~20 s) -> blue-violet -> green-yellow (~3 min), then it stays
                        float b = Time.time - m.bruiseAt;
                        Color red = new Color(0.85f, 0.25f, 0.3f), purple = new Color(0.42f, 0.18f, 0.42f), violet = new Color(0.3f, 0.22f, 0.45f), green = new Color(0.55f, 0.58f, 0.3f);
                        Color col = b < 20f ? Color.Lerp(red, purple, b / 20f) : b < 80f ? Color.Lerp(purple, violet, (b - 20f) / 60f) : Color.Lerp(violet, green, Mathf.Clamp01((b - 80f) / 100f));
                        float a = Mathf.Lerp(0.14f, 0.09f, Mathf.Clamp01((b - 80f) / 100f)) * Mathf.SmoothStep(0f, 1f, b / 2f + 0.3f);
                        c = col; c.a = a;
                    }
                    else if (m.kind == 1)
                    {
                        // pallor (~0.4 s), then the red mark: fast at first, deepening over ~8 s
                        float paleA = (1f - Mathf.SmoothStep(0f, 1f, age / 0.6f)) * 0.14f;
                        float rise = 0.55f * Mathf.SmoothStep(0f, 1f, (age - 0.3f) / 1.5f) + 0.45f * Mathf.SmoothStep(0f, 1f, (age - 1f) / 8f);
                        float redA = (0.16f + 0.14f * m.power) * rise * fade;
                        c = Color.Lerp(pale, new Color(0.95f, 0.3f, 0.28f), redA / Mathf.Max(1e-4f, redA + paleA)); c.a = Mathf.Max(paleA, redA);
                    }
                    else
                    {
                        // the flare: a wider, fainter pink spreading over ~15–30 s
                        float spread = Mathf.SmoothStep(0f, 1f, (age - 3f) / 18f);
                        c = new Color(1f, 0.5f, 0.48f, 0.08f * (0.4f + 0.6f * m.power) * spread * fade);
                    }
                }
                else
                {
                    if (age > MarkLife || m.bone == null) { m.go.SetActive(false); continue; }
                    // first pale (pressed), then the blood comes back: a flush (only after rubbing), fading slowly
                    float paleA = (1f - Mathf.SmoothStep(0f, 1f, age / 1.5f)) * 0.11f * m.soft;
                    float redA = m.red * Mathf.SmoothStep(0f, 1f, (age - 0.8f) / 1.5f) * (1f - Mathf.SmoothStep(0f, 1f, (age - MarkLife * 0.35f) / (MarkLife * 0.65f))) * 0.16f * Mathf.Lerp(0.5f, 1f, m.soft);   // hard spots flush less
                    float t = redA / Mathf.Max(1e-4f, redA + paleA);
                    c = Color.Lerp(pale, flush, t); c.a = Mathf.Max(paleA, redA);
                }
                Vector3 n = m.bone.TransformDirection(m.ln).normalized;
                {
                    // Lifted toward the camera (not just off the skin): on her curves a flat quad would cut into the
                    // skin and lose half of itself; moving it along the view ray keeps it where it is on screen.
                    Vector3 sp = m.bone.TransformPoint(m.lp);
                    var mc = Camera.main;
                    Vector3 toCam = mc != null ? (mc.transform.position - sp).normalized : n;
                    m.go.transform.position = sp + n * m.size * 0.012f + toCam * m.size * 0.3f;
                }
                if (m.sizeX > 0f && m.lr.sqrMagnitude > 1e-10f)
                {
                    // both hands' width across, a hand's length along
                    Vector3 rgt = Vector3.ProjectOnPlane(m.bone.TransformDirection(m.lr), n).normalized;
                    m.go.transform.rotation = Quaternion.LookRotation(-n, Vector3.Cross(-n, rgt));
                    m.go.transform.localScale = new Vector3(m.sizeX, m.size, 1f);
                }
                else
                {
                    m.go.transform.rotation = Quaternion.LookRotation(-n, cam != null ? cam.transform.up : Vector3.up);
                    m.go.transform.localScale = Vector3.one * m.size;
                }
                if (!m.press && _markCrowd.TryGetValue(m, out int crowd) && crowd > 1)
                {
                    // overlapping marks add up as they should – but only up to a cap, so a rubbed spot stays skin, not a glow
                    float one = Mathf.Clamp01(c.a), together = Mathf.Min(MarkStackCap, 1f - Mathf.Pow(1f - one, crowd));
                    c.a = 1f - Mathf.Pow(1f - together, 1f / crowd);
                }
                if (!m.press && _pressNow.Count > 0 && m.bone != null)
                {
                    Vector3 at = m.bone.TransformPoint(m.lp);
                    foreach (var (pc, r, f) in _pressNow)
                    {
                        float d = (at - pc).magnitude;
                        if (d < r) c.a *= 1f - f * (1f - Mathf.SmoothStep(0f, 1f, d / r));
                    }
                }
                c.a *= m.dim;
                // the marks are unlit: in a dark scene they'd glow – dim them with the scene's light
                c.r *= _markLit; c.g *= _markLit; c.b *= _markLit; c.a *= Mathf.Lerp(0.35f, 1f, _markLit);
                _markMpb.SetColor("_Color", c);
                m.mr.SetPropertyBlock(_markMpb);
            }
        }

        /// <summary>Wrap the fingers (and thumb) inward by an angle, toward the palm side.</summary>
        /// <summary>Fan the fingers out from the middle one (and the thumb away from the index), as a hand clutching a wide surface.</summary>
        private static void SpreadFingers(Transform[][] fingers, Transform[] thumb, float amount, float w)
        {
            if (fingers == null || fingers.Length < 2 || w <= 0f) return;
            Vector3 midBase = fingers[1][0].position;
            float[] deg = { 12f, 0f, 9f, 18f };   // index, middle, ring, pinky
            for (int i = 0; i < fingers.Length && i < deg.Length; i++)
            {
                if (deg[i] <= 0f) continue;
                var f = fingers[i];
                Vector3 dir = f[1].position - f[0].position, lat = Vector3.ProjectOnPlane(f[0].position - midBase, dir);
                Vector3 axis = Vector3.Cross(dir, lat);
                if (axis.sqrMagnitude < 1e-12f) continue;
                f[0].rotation = Quaternion.AngleAxis(deg[i] * amount * w, axis.normalized) * f[0].rotation;
            }
            if (thumb != null && thumb.Length >= 2 && thumb[0] != null && thumb[1] != null)
            {
                Vector3 dir = thumb[1].position - thumb[0].position, lat = Vector3.ProjectOnPlane(thumb[0].position - fingers[0][0].position, dir);
                Vector3 axis = Vector3.Cross(dir, lat);
                if (axis.sqrMagnitude > 1e-12f) thumb[0].rotation = Quaternion.AngleAxis(20f * amount * w, axis.normalized) * thumb[0].rotation;
            }
        }

        /// <summary>
        /// Roll each finger up like a snail shell: every joint bends on its own (knuckle, middle, end), each turned
        /// toward the palm side from where the previous joint left it. n: the side the palm faces away from.
        /// </summary>
        private static void FistFingers(Transform[][] fingers, Vector3 n, float w)
        {
            if (fingers == null || w <= 0f) return;
            float[] deg = { 75f, 100f, 75f };
            Vector3 n0 = n;
            foreach (var f in fingers)
            {
                n = n0;
                for (int j = 0; j < 3; j++)
                {
                    // this joint's segment: to the next joint (the end joint: same direction as the one before)
                    Vector3 seg = j < 2 ? f[j + 1].position - f[j].position : f[2].position - f[1].position;
                    Vector3 axis = Vector3.Cross(seg, -n);   // turn the segment toward the palm side
                    if (axis.sqrMagnitude < 1e-12f)
                    {
                        // already pointing into the palm: keep bending the same way around
                        Vector3 prev = j > 0 ? f[j].position - f[j - 1].position : seg;
                        axis = Vector3.Cross(prev, -n);
                        if (axis.sqrMagnitude < 1e-12f) continue;
                    }
                    f[j].rotation = Quaternion.AngleAxis(deg[j] * w, axis.normalized) * f[j].rotation;
                    n = Quaternion.AngleAxis(deg[j] * w, axis.normalized) * n;   // the palm side rolls along with the finger
                }
            }
        }

        private static void GripFingers(Transform[][] fingers, Transform[] thumb, Vector3 palmToward, float angle, float w)
        {
            if (fingers == null || w <= 0f) return;
            foreach (var f in fingers)
            {
                Vector3 dir = (f[1].position - f[0].position);
                Vector3 axis = Vector3.Cross(dir, -palmToward);   // rotate the finger toward the palm side
                if (axis.sqrMagnitude < 1e-10f) continue;
                axis.Normalize();
                f[0].rotation = Quaternion.AngleAxis(angle * 0.45f * w, axis) * f[0].rotation;
                f[1].rotation = Quaternion.AngleAxis(angle * 0.35f * w, axis) * f[1].rotation;
                f[2].rotation = Quaternion.AngleAxis(angle * 0.2f * w, axis) * f[2].rotation;
            }
        }

        private Texture2D _blobTex;
        private static Texture2D MakeBlobTexture()
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float r2 = dx * dx * 1.3f + dy * dy;   // a little wider than tall, like a hand
                    float a = Mathf.Exp(-r2 * 4.5f) * Mathf.Clamp01((1f - Mathf.Sqrt(r2)) * 4f);
                    px[y * n + x] = new Color(1f, 1f, 1f, a);
                }
            tex.SetPixels32(px); tex.Apply();
            return tex;
        }

        /// <summary>Two-bone reach: shoulder and elbow bend so the palm lands on the target, the elbow toward the pole.</summary>
        private static void ReachIK(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole)
        {
            Vector3 a = upper.position, b = lower.position, c = end.position;
            float lab = Vector3.Distance(a, b), lbc = Vector3.Distance(b, c);
            if (lab < 1e-5f || lbc < 1e-5f) return;
            Vector3 at = target - a; float d = Mathf.Clamp(at.magnitude, Mathf.Abs(lab - lbc) + 1e-4f, lab + lbc - 1e-4f);
            Vector3 atDir = at.normalized;
            float cosA = Mathf.Clamp((lab * lab + d * d - lbc * lbc) / (2f * lab * d), -1f, 1f);
            Vector3 axis = Vector3.Cross(atDir, pole);
            if (axis.sqrMagnitude < 1e-6f) axis = Vector3.Cross(atDir, Vector3.up);
            Vector3 abWant = Quaternion.AngleAxis(Mathf.Acos(cosA) * Mathf.Rad2Deg, axis.normalized) * atDir;
            upper.rotation = Quaternion.FromToRotation(b - a, abWant) * upper.rotation;
            b = lower.position; c = end.position;
            lower.rotation = Quaternion.FromToRotation(c - b, target - b) * lower.rotation;
        }

        /// <summary>Turn one hand so its fingers run along her skin (away from you) and the palm faces her.</summary>
        private static void LayPalm(Transform palm, Transform mid, Transform thumb, Vector3 skinNormal, Vector3 fingersWant, float w, bool right)
        {
            if (palm == null || mid == null || thumb == null) return;
            Vector3 fingers = (mid.position - palm.position).normalized;
            Vector3 side = thumb.position - palm.position;
            // palm normal (out of the palm): from the fingers and the thumb side; left and right hands are mirrored
            Vector3 palmOut = Vector3.Cross(fingers, side).normalized * (right ? 1f : -1f);
            if (fingers.sqrMagnitude < 1e-6f || palmOut.sqrMagnitude < 1e-6f) return;
            var now = Quaternion.LookRotation(fingers, -palmOut);
            var want = Quaternion.LookRotation(fingersWant, skinNormal);   // palm out = into her skin = -normal → up of the basis = +normal
            palm.rotation = Quaternion.Slerp(Quaternion.identity, want * Quaternion.Inverse(now), w) * palm.rotation;
        }

        private void ApplyMouthOpen()
        {
            var g = _mouthG;
            if (g == null)
            {
                // She is gone mid-scene (scene change): don't stay zoomed in or block the next mouth scene.
                if (_mouthOpen && !_eating) { _mouthOpen = false; _mouthFullAt = -1f; }
                return;
            }
            if (_mouthOpen && !_eating && !HeldBy(g))
            {
                // She put you down mid-scene: close her mouth quietly, the camera eases back.
                _mouthOpen = false; _mouthFullAt = -1f;
                try { g.expressionManager.mouthOverride.ClearBehaviour(); g.expressionManager.eyeOverride.ClearBehaviour(); } catch { }
            }
            MouthJokeWhenReady();
            if (_zoom <= 0f)
            {
                if (_mouthShapeOn) { foreach (var (r, idx) in MouthShapes(g)) if (r != null) r.SetBlendShapeWeight(idx, 0f); _mouthShapeOn = false; }
                return;
            }
            float k = Mathf.SmoothStep(0f, 1f, _zoom);
            try
            {
                _mouthK = k; SetMouthShapes();
                // Something else (a mood clearing her face) may have taken the open mouth away: put it back.
                if (_mouthOpen && Time.time > _mouthReassert)
                {
                    _mouthReassert = Time.time + 0.5f;
                    try { g.expressionManager.mouthOverride.SetBehaviour(OpenMouthExpr(g)); g.expressionManager.eyeOverride.SetBehaviour(ExpressionEnum.Smug); } catch { }
                }
                // Face to you: turn her head so her face points at the camera.
                var cam = Camera.main; var anim = g.animator;
                var head = anim != null ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
                if (cam == null || head == null || !MeshPick.MouthPoint(g, out var mouthP)) return;
                Vector3 neckUp = (head.position - (anim.GetBoneTransform(HumanBodyBones.Neck)?.position ?? head.position - Vector3.up)).normalized;
                Vector3 face = Vector3.ProjectOnPlane(mouthP - head.position, neckUp);
                Vector3 toCam = Vector3.ProjectOnPlane(cam.transform.position - head.position, neckUp);
                if (face.sqrMagnitude < 1e-8f || toCam.sqrMagnitude < 1e-8f) return;
                Quaternion turn = Quaternion.FromToRotation(face.normalized, toCam.normalized);
                // Chin up, like someone about to drink (or to swallow something small…).
                Vector3 back = Vector3.Cross((cam.transform.position - head.position).normalized, neckUp);
                Quaternion chinUp = back.sqrMagnitude > 1e-6f ? Quaternion.AngleAxis((16f + 5f * k * k * k * k) * k, back.normalized) : Quaternion.identity;
                head.rotation = chinUp * Quaternion.Slerp(Quaternion.identity, turn, 0.7f * k) * head.rotation;
            }
            catch { }
        }

        // Her heartbeat (you hear it in a hug): a chest poke makes it race for a while, anger even faster.
        private Giantess _heartG;
        private float _heartUntil, _heartBpm0 = -1f;
        private bool _heartRaced;

        private void RaceHeart(Giantess g, bool angry)
        {
            var em = g?.expressionManager;
            if (em == null || em.heartbeatState == GiantessExpressionManager.Heartbeat.None) return;   // only where the game lets you hear it
            if (_heartG != null && _heartG != g) CalmHeart();
            if (_heartBpm0 < 0f) _heartBpm0 = em.flusteredHeartbeatBPM;
            _heartG = g; _heartUntil = Time.time + 8f;
            float bpm = angry ? _heartBpm0 * 1.35f : _heartBpm0;
            if (em.heartbeatState != GiantessExpressionManager.Heartbeat.Flustered || !Mathf.Approximately(em.flusteredHeartbeatBPM, bpm))
            {
                em.flusteredHeartbeatBPM = bpm;
                em.heartbeatState = GiantessExpressionManager.Heartbeat.Flustered;
                _heartRaced = true;
            }
        }

        private void CalmHeart()
        {
            var em = _heartG != null ? _heartG.expressionManager : null;
            if (em != null)
            {
                if (_heartBpm0 > 0f) em.flusteredHeartbeatBPM = _heartBpm0;
                if (_heartRaced && em.heartbeatState == GiantessExpressionManager.Heartbeat.Flustered) em.heartbeatState = GiantessExpressionManager.Heartbeat.Normal;
            }
            _heartG = null; _heartRaced = false;
        }

        private void LateUpdate()
        {
            long t0 = Perf.Now();
            try { LateSteps(); } finally { Safe("signals", _dSignals ??= UpdateSignals); Perf.Add("LATE", t0); }
        }

        private void LateSteps()
        {
            Safe("fourspose", _dFoursPose ??= FoursPoseUpdate); Safe("foursback", _dFoursBack ??= FoursBack); Safe("foursgaze", _dFoursGaze ??= FoursGazeAndFace); if (_td.Count > 0) Safe("twindozepose", _dTwinDozePose ??= TwinDozePose); Safe("hang", _dApplyHang ??= ApplyHang); Safe("lieshape", _dLieShape ??= ApplyLieShape); Safe("life", _dUpdateLife ??= UpdateLife); Safe("petyou", _dUpdatePetYou ??= UpdatePetYou); Safe("solid", _dUpdateSolid ??= UpdateSolid); Safe("amulets", _dUpdateAmulets ??= UpdateAmulets); Safe("hat", _dUpdateHat ??= UpdateHat); Safe("shoes", _dUpdateShoes ??= UpdateShoes); Safe("garments", _dUpdateGarments ??= UpdateGarments);   // her pose first (legs spread/lifted…): the picks below and the solid capsules see it   // hang first: the dent and the hands pick on the hanging shape
            if (!(_trG is null) || !(_massG is null) || !(_sdG is null)) Safe("soledirt", _dSoleDirt ??= SoleDirt);
            long t0 = Perf.Now(); UpdateDent(); Perf.Add("dentspot", t0);
            Safe("stone", _dStone ??= UpdateStone); if (!(TinyG is null) || _tpTouch) Safe("tinypat", _dTinyPat ??= UpdateTinyPat); t0 = Perf.Now(); UpdateHands(); Safe("cuphold", _dCupHold ??= CupHoldTick); Perf.Add("hands", t0);
            UpdateFingerCage();
            if (_dozeG != null)
            {
                if (_strokeG == _dozeG || InGrace(_dozeG)) _dozeSeen = Time.time;
                else if (Time.time - _dozeSeen > 7f) DozeFace(_dozeG, false);   // never stuck with closed eyes (e.g. after a dialogue)
            }
            UpdateKnead();
            UpdateWetDistort();
            if (_heartG != null && Time.time > _heartUntil) CalmHeart();
            EndShrinkWhenHeld();
            UpdatePatLook();
            ApplyMouthZoom();
            ApplyMouthOpen();
            ApplyKissHead();
            ApplyFlinch();
            ApplyWary(); ApplyReply(); ApplyNotice(); ApplySulk(); ApplyHerNod(); ApplyWalkNo();
            ApplyFootStroke(); Safe("foottalk", _dFootTalk ??= ApplyFootTalk); Safe("tinypose", _dTinyPose ??= TinyPose); Safe("palmpose", _dPalmPose ??= PalmPose); Safe("housepose", _dHousePose ??= HousePose); if (_baFree) Safe("barrelpose", _dBarrelPose ??= BarrelPose); if (_daOn) Safe("dancepose", _dDance ??= DancePose); if (_niOn) Safe("restpose", _dNiPose ??= NiPose); if (!(_bdG is null)) Safe("bigpose", _dBigPose ??= BdPose);
            bool stroking = (_strokeG != null && _onTarget && !_strokeFoot && !(_strokeFace && _tapKind == BodyPart.Glasses) && (!_strokeFace || _strokeMoved))
                            || (InGrace(_tiltG) && !_graceFoot);   // face: only once you actually caress
            _lean = Mathf.MoveTowards(_lean, stroking ? 1f : 0f, Time.deltaTime * (stroking ? 0.6f : 0.4f));
            float target = stroking ? -_strokePos * 20f : 0f;   // sway: at most ~4 degrees
            _tilt = Mathf.Lerp(_tilt, target, Time.deltaTime * 2.5f);
            if (_tiltG == null || (_lean <= 0f && Mathf.Abs(_tilt) < 0.05f)) { if (!stroking) _tiltG = null; return; }
            if (Plugin_Active.Poses.TryGetValue(_tiltG, out Pose tp0) && tp0 == Pose.Free) return;   // free roam: she doesn't lean / turn into your hand (only when she holds you)
            try
            {
                var head = _tiltG.animator != null ? _tiltG.animator.GetBoneTransform(HumanBodyBones.Head) : null;
                var cam = Camera.main;
                if (head == null || cam == null) return;
                // Blend between the three kinds of cuddle (face/chin, head, hug) so a switch glides instead of jumping.
                float tf = _strokeFaceMotion ? 1f : 0f, th = !_strokeFaceMotion && _strokeHug ? 1f : 0f, tp = !_strokeFaceMotion && !_strokeHug ? 1f : 0f;
                float rate = Time.deltaTime * 0.6f;   // ~1.7 s to switch from one cuddle to the other
                _wFace = Mathf.MoveTowards(_wFace, tf, rate); _wHug = Mathf.MoveTowards(_wHug, th, rate); _wHead = Mathf.MoveTowards(_wHead, tp, rate);
                float k = Mathf.SmoothStep(0f, 1f, _lean);
                Vector3 up = (head.position - (_tiltG.animator.GetBoneTransform(HumanBodyBones.Neck)?.position ?? head.position - Vector3.up)).normalized;
                Vector3 toCam = (cam.transform.position - head.position).normalized;
                Quaternion rot = Quaternion.identity;
                if (_wFace > 0f)
                {
                    // Face caress: chin up (more under the chin) and the face turned to offer the stroked cheek.
                    Vector3 backAxis = Vector3.Cross(toCam, up);
                    if (stroking && _strokeFaceMotion) _chinNow = Mathf.Lerp(_chinNow, HandLowOnFace(_tiltG, cam, head), Time.deltaTime * 3f);
                    if (stroking && _strokeFaceMotion)
                    {
                        // the stroked side turns toward you; her turning moves the cheek under your hand toward the middle –
                        // so the side is kept once chosen (no wobble back), it only switches when you go clearly to the other side
                        float raw = HandSideOnFace(_tiltG, cam, head);
                        if (Mathf.Abs(raw) > 0.45f) _faceSideLatch = Mathf.Sign(raw);
                        float want = _faceSideLatch == 0f ? raw : _faceSideLatch * Mathf.Max(0.75f, Mathf.Abs(raw) * Mathf.Sign(raw) * _faceSideLatch);
                        _faceSideNow = Mathf.Lerp(_faceSideNow, want, Time.deltaTime * 2f);
                    }
                    float w = Mathf.SmoothStep(0f, 1f, _wFace) * k;
                    // not welcome yet (no goodwill): she doesn't offer her face – no turning toward you, no lifting into it;
                    // she draws back a little instead (neck back, chin slightly in)
                    bool welcome = !_moods.TryGetValue(_tiltG, out var fm) || FaceWelcome(_tiltG, fm);
                    _faceOffer = Mathf.MoveTowards(_faceOffer, welcome ? 1f : 0f, Time.deltaTime * 0.8f);
                    float wo = w * Mathf.SmoothStep(0f, 1f, _faceOffer), wAway = w - wo;
                    // slow strokes down her face: she lifts her chin a little into them; slowly up: it goes down a little.
                    // Heavily smoothed (a switch of direction never jerks her head); quick little rubs are a scratch: no direction at all.
                    Vector2 mp = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
                    float vy = 0f;
                    if (Time.deltaTime > 0f && _faceMouseOn)
                        vy = Cursor.lockState == CursorLockMode.Locked ? Input.GetAxis("Mouse Y") * 0.02f / Time.deltaTime : (mp.y - _faceMousePrev.y) / Mathf.Max(1f, Screen.height) / Time.deltaTime;
                    _faceMousePrev = mp; _faceMouseOn = stroking && _strokeFaceMotion;
                    if (!_faceMouseOn) vy = 0f;
                    _faceSpeed = Mathf.Lerp(_faceSpeed, Mathf.Abs(vy), 1f - Mathf.Exp(-Time.deltaTime / 0.4f));
                    _faceVert = Mathf.Lerp(_faceVert, vy, 1f - Mathf.Exp(-Time.deltaTime / 1.2f));
                    float slow = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 0.9f, _faceSpeed));
                    float strokeChin = Mathf.Clamp(-_faceVert / 0.12f, -1f, 1f) * slow;
                    _faceChinDir = Mathf.Lerp(_faceChinDir, strokeChin, Time.deltaTime * 1.2f);
                    Quaternion chin = backAxis.sqrMagnitude > 1e-6f ? Quaternion.AngleAxis((12f + 48f * _chinNow + 9f * _faceChinDir) * wo - 4f * wAway, backAxis.normalized) : Quaternion.identity;
                    // her ear: she turns further and tilts her head toward the other shoulder – showing you that ear
                    _earW = Mathf.MoveTowards(_earW, stroking && _strokeFaceMotion && _onEar ? 1f : 0f, Time.deltaTime * 0.8f);
                    float ew = Mathf.SmoothStep(0f, 1f, _earW);
                    Quaternion turn = Quaternion.AngleAxis(_faceSideNow * (38f + 22f * ew) * wo, up)
                                      * Quaternion.AngleAxis(-_faceSideNow * 16f * ew * wo, toCam);   // far enough that her ear comes into reach
                    rot = Quaternion.AngleAxis(_tilt * 0.5f * _wFace, cam.transform.forward) * chin * turn * rot;
                    var neckT = _tiltG.animator.GetBoneTransform(HumanBodyBones.Neck);
                    if (neckT != null && wAway > 0f && backAxis.sqrMagnitude > 1e-6f) neckT.rotation = Quaternion.AngleAxis(10f * wAway, backAxis.normalized) * neckT.rotation;   // away from your hand
                }
                _leanBoostNow = Mathf.Lerp(_leanBoostNow, _leanBoost, Time.deltaTime * 1.5f);
                if (_wHug > 0f)
                {
                    // Hug: no leaning, she tilts her head onto her right shoulder.
                    float tiltR = Mathf.SmoothStep(0f, 1f, _wHug) * k * (26f + 10f * _leanBoostNow);
                    rot = Quaternion.AngleAxis(-tiltR, _tiltG.transform.forward) * rot;
                }
                if (_wHead > 0f)
                {
                    // Headpat: she leans the top of her head toward your hand, with a slight sideways tilt.
                    float w = Mathf.SmoothStep(0f, 1f, _wHead) * k;
                    Vector3 axis = Vector3.Cross(up, toCam);
                    // Slow pats on the very top of her head: she bows her head a little more into your hand (slow in, slow out).
                    // Smoothed input (her bowing moves the crown on screen – no feedback wobble), scaled by how sleepy she is.
                    float raw = stroking && !_strokeFaceMotion ? HandHighOnHead(_tiltG, cam, head) * _leanBoostNow : 0f;
                    _topIn = Mathf.Lerp(_topIn, raw, Time.deltaTime * 1.2f);
                    if (_topIn >= _topBow - 0.02f) _topHoldUntil = Time.time + 1f;   // leaving the crown: hold a second first
                    float bowRate = _topIn > _topBow ? 0.35f : (Time.time < _topHoldUntil ? 0f : 0.25f);
                    _topBow = Mathf.Lerp(_topBow, _topIn, Time.deltaTime * bowRate * 3f);
                    float bow = 9f * Mathf.SmoothStep(0f, 1f, _topBow);
                    Quaternion q = axis.sqrMagnitude > 1e-6f ? Quaternion.AngleAxis((14f + 7f * _leanBoostNow + bow) * w, axis.normalized) : Quaternion.identity;
                    float side = w * (7f + 7f * _leanBoostNow) * _sideSign;
                    rot = Quaternion.AngleAxis(_tilt * _wHead + side, cam.transform.forward) * q * rot;
                }
                head.rotation = rot * head.rotation;
            }
            catch { }
        }
    }
}
