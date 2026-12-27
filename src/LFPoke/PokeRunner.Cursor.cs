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
        // ---- the game's own cursor icons over her: pointing hand = poke, open hand = stroke/caress
        internal static InteractableType HoverIcon = InteractableType.None;
        private bool _amuletHover;
        private float _nextHover;

        private Vector2 _hoverMouse;
        private Vector3 _hoverCamPos;
        private Quaternion _hoverCamRot;
        private float _hoverForce;

        private void UpdateHoverIcon()
        {
            if (!_hoverIcons.Value || !_enabled.Value) { SetHoverIcon(InteractableType.None); return; }
            bool eyeWindUp = _strokeG != null && _strokeFace && (_tapKind == BodyPart.Eye || _tapKind == BodyPart.Mouth) && !_strokeMoved;
            if (_strokeG != null || _chargeG != null) { SetHoverIcon(_strokeG != null && !eyeWindUp ? InteractableType.Item : InteractableType.Interact); return; }
            if (Time.time < _nextHover) return;
            var cam = Camera.main;
            if (cam == null || Active.Count == 0) { SetHoverIcon(InteractableType.None); return; }
            Vector2 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
            // Only when something changed (the hand or the camera moved) – the model test is expensive.
            bool moved = (mouse - _hoverMouse).sqrMagnitude > 4f || (cam.transform.position - _hoverCamPos).sqrMagnitude > 1e-4f
                         || Quaternion.Angle(cam.transform.rotation, _hoverCamRot) > 0.5f;
            if (!moved && Time.time < _hoverForce) return;
            _nextHover = Time.time + 0.2f; _hoverForce = Time.time + 1f;
            _hoverMouse = mouse; _hoverCamPos = cam.transform.position; _hoverCamRot = cam.transform.rotation;
            var found = InteractableType.None;
            _pokeCenterG = null;
            try
            {
                Ray ray = ViewRay(cam, mouse);
                // Held / posed: only the one who holds you. Free roam: only characters whose (rough) bounds the ray meets.
                bool held = Active.Keys.Any(x => x != null && Plugin_Active.Poses.TryGetValue(x, out var ps) && ps != Pose.Free);
                Giantess best = null; MeshPick.Hit hit = default; hit.distance = float.MaxValue;
                foreach (var g in Active.Keys)
                {
                    if (g == null) continue;
                    Plugin_Active.Poses.TryGetValue(g, out Pose gp);
                    if (held && gp == Pose.Free) continue;
                    if (!held && !RoughlyHit(g, ray)) continue;
                    if (MeshPick.Pick(g, ray, out var h) && h.distance < hit.distance) { best = g; hit = h; }
                }
                if (best != null && hit.part == BodyPart.None) hit.part = LapSkirtPart(best, hit);
                NoteTouch(best, hit);
                NoteListenHover(best, hit);
                // her crystal pendant: the pointing hand (within your reach in free roam, as the click)
                bool amulet = best != null && IsAmulet(hit) && best.dialogue != null && (best.dialogue.character == CharacterType.RedTwin || best.dialogue.character == CharacterType.BlueTwin);
                _amuletHover = false;
                if (amulet)
                {
                    Plugin_Active.Poses.TryGetValue(best, out Pose apose);
                    Vector3 ad = hit.point - PlayerDriver.GetPlayerPosition();
                    if (apose != Pose.Free || new Vector2(ad.x, ad.z).magnitude <= _reach.Value + 0.5f) { found = InteractableType.Interact; _pokeCenterG = null; _amuletHover = true; }
                }
                else if (best != null && hit.part != BodyPart.None)
                {
                    Plugin_Active.Poses.TryGetValue(best, out Pose pose);
                    bool ok = Allowed(pose, hit.part);
                    if (ok && pose == Pose.Free)
                    {
                        Vector3 feet = PlayerDriver.GetPlayerPosition(), eye = PlayerDriver.GetCameraPosition();
                        Vector3 d = hit.point - feet;
                        float horiz = new Vector2(d.x, d.z).magnitude;
                        bool headPart = hit.part == BodyPart.Head || hit.part == BodyPart.Face || hit.part == BodyPart.Eye || hit.part == BodyPart.Mouth || hit.part == BodyPart.Glasses;
                        float reach = _reach.Value + (headPart ? 0.5f : 0f);   // same as the click: her head gets a longer reach
                        reach += SkirtReachBonus(best, hit.part, hit.point);
                        float low = Mathf.Min(feet.y, eye.y) - 0.3f, high = Mathf.Max(feet.y, eye.y) + reach;
                        ok = horiz <= reach && hit.point.y >= low && hit.point.y <= high;
                    }
                    if (ok)
                    {
                        bool strokable = _strokePat.Value && (hit.part == BodyPart.Head || hit.part == BodyPart.Face || hit.part == BodyPart.Foot || hit.part == BodyPart.Leg
                                                              || hit.part == BodyPart.Glasses);
                        found = strokable ? InteractableType.Item : InteractableType.Interact;
                        _pokeCenterG = best; _pokePart = hit.part; _pokeHit = hit.point;
                    }
                }
            }
            catch { }
            SetHoverIcon(found);
        }

        /// <summary>On her lap the nightgown's skirt covers her tummy: above her hips it counts as her tummy (for the icon and the click).</summary>
        private BodyPart LapSkirtPart(Giantess g, MeshPick.Hit hit)
        {
            if (!(Plugin_Active.Poses.TryGetValue(g, out Pose p) && p == Pose.Lap)) return BodyPart.None;
            string rn = (hit.renderer ?? "").ToLowerInvariant(), bn = (hit.bone ?? "").ToLowerInvariant();
            if (!(rn.Contains("skirt") || bn.Contains("kilt") || bn.Contains("skirt"))) return BodyPart.None;
            var hips = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            var spine = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Spine) : null;
            bool above = hips == null || spine == null || Vector3.Dot(hit.point - hips.position, (spine.position - hips.position).normalized) > -0.02f * g.transform.lossyScale.y;
            return above ? BodyPart.Tummy : BodyPart.None;   // below: her thighs – not touchable on her lap
        }

        /// <summary>Cheap pre-check: does the ray pass near her at all (her renderers' bounds, a bit enlarged)?</summary>
        private static bool RoughlyHit(Giantess g, Ray ray)
        {
            try
            {
                foreach (var r in MeshPick.SkinnedOf(g))
                {
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    var b = r.bounds; b.Expand(b.size.magnitude * 0.25f);
                    if (b.IntersectRay(ray)) return true;
                }
            }
            catch { return true; }
            return false;
        }

        // Held (the game hides its own cursor icons then): the mouse pointer itself shows the hand.

        // Icon "press" animation: 1 = normal; held on her = a little smaller; a poke = a quick squeeze and back.
        internal static float IconPress = 1f;
        private float _iconPulse;   // > 0 while a poke squeeze plays
        private Transform _uiPoint, _uiGrab;
        private Vector3 _uiPointScale, _uiGrabScale;

        private GameObject _uiGrabMirror;

        // Poke pointer: the finger points at the centre of the breast / butt side you aim at, turning around its tip.
        private Giantess _pokeCenterG;
        private BodyPart _pokePart;
        private Vector3 _pokeHit;

        /// <summary>The middle of a body part the finger should point at (eyes, legs, tummy), near where you aim.</summary>
        private bool PokeMiddle(out Vector3 mid)
        {
            mid = Vector3.zero;
            var g = _pokeCenterG; var anim = g != null ? g.animator : null;
            if (_strokeG != null && _strokeFace && _tapKind == BodyPart.Eye) { g = _strokeG; anim = g.animator; _pokePart = BodyPart.Eye; _pokeHit = _tapPoint; }
            if (anim == null || _chargeG != null) return false;
            Transform Bone(HumanBodyBones b) => anim.GetBoneTransform(b);
            Vector3 Mid(HumanBodyBones a, HumanBodyBones b) { var x = Bone(a); var y = Bone(b); return x != null && y != null ? (x.position + y.position) * 0.5f : (x ?? y)?.position ?? Vector3.zero; }
            switch (_pokePart)
            {
                case BodyPart.Eye:
                {
                    // The game's own eye objects (like the hitbox); the eye bones as a fallback.
                    var hp = _pokeHit;
                    var eyes = MeshPick.Eyes(g).Where(e => e != null).Select(e => e.transform.position).ToList();
                    if (eyes.Count == 0)
                        foreach (var b in new[] { HumanBodyBones.LeftEye, HumanBodyBones.RightEye }) { var tb = Bone(b); if (tb != null) eyes.Add(tb.position); }
                    if (eyes.Count == 0) return false;
                    mid = eyes.OrderBy(e => (e - hp).sqrMagnitude).First();
                    return true;
                }
                case BodyPart.Leg:
                {
                    // The nearest leg segment (shin or thigh, left or right), its middle.
                    var segs = new[] {
                        Mid(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg), Mid(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot),
                        Mid(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg), Mid(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot) };
                    var hp = _pokeHit;
                    mid = segs.Where(s => s != Vector3.zero).OrderBy(s => (s - hp).sqrMagnitude).FirstOrDefault();
                    return mid != Vector3.zero;
                }
                case BodyPart.Tummy:
                    mid = Mid(HumanBodyBones.Hips, HumanBodyBones.Spine);
                    return mid != Vector3.zero;
            }
            return false;
        }
        private float _pokeAngle;
        private bool _pokeTurn;
        private Vector2 _uiPointPivot;
        private bool _uiPivotSaved;

        /// <summary>The centre of the side you aim at and of the other side (breasts or butt), for the pointer's direction.</summary>
        private bool PokeSides(out Vector3 mine, out Vector3 other)
        {
            mine = other = Vector3.zero;
            var g = _chargeG ?? _pokeCenterG;
            if (g == null) return false;
            var part = _chargeG != null ? (_chargeButt ? (_chargeLeft ? BodyPart.ButtLeft : BodyPart.ButtRight) : (_chargeLeft ? BodyPart.BreastLeft : BodyPart.BreastRight)) : _pokePart;
            try
            {
                var outfit = g.variation?.currentOutfitVariation;
                if (outfit == null) return false;
                MagicaCloth2.MagicaCloth a, b;
                if (part == BodyPart.BreastLeft || part == BodyPart.BreastRight)
                {
                    a = part == BodyPart.BreastLeft ? outfit.Breast_L : outfit.Breast_R;
                    b = part == BodyPart.BreastLeft ? outfit.Breast_R : outfit.Breast_L;
                }
                else if (part == BodyPart.ButtLeft || part == BodyPart.ButtRight)
                {
                    a = (part == BodyPart.ButtLeft ? outfit.ButtPhysics_L : outfit.ButtPhysics_R)?.FirstOrDefault(x => x != null);
                    b = (part == BodyPart.ButtLeft ? outfit.ButtPhysics_R : outfit.ButtPhysics_L)?.FirstOrDefault(x => x != null);
                }
                else return false;
                if (a == null || b == null) return false;
                mine = BreastPos(a); other = BreastPos(b);
                return true;
            }
            catch { return false; }
        }
        private float _iconHead;   // her head's angle on screen (UI rotation: counter-clockwise; the GUI draws clockwise)

        /// <summary>Her head's "up" on screen, as an angle from the screen's up (degrees, like the icon's rotation).</summary>
        private static float HeadScreenAngle(Giantess g)
        {
            try
            {
                var cam = Camera.main; var anim = g.animator;
                var head = anim != null ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
                var neck = anim != null ? anim.GetBoneTransform(HumanBodyBones.Neck) : null;
                if (cam == null || head == null || neck == null) return 0f;
                Vector3 a = cam.WorldToScreenPoint(neck.position), b = cam.WorldToScreenPoint(head.position + (head.position - neck.position));
                Vector2 up = new Vector2(b.x - a.x, b.y - a.y);
                if (up.sqrMagnitude < 1f) return 0f;
                return Vector2.SignedAngle(Vector2.up, up);
            }
            catch { return 0f; }
        }

        private void AnimateIcon()
        {
            // Stroking: the hand rocks left/right with your strokes.
            float tiltTarget = _strokeG != null && _strokeMoved ? Mathf.Clamp(-_strokePos * 200f, -30f, 30f) : 0f;
            // ...relative to her head as you see it (head tilted or upside down = the hand follows).
            float headTarget = _strokeG != null && !_strokeFoot ? HeadScreenAngle(_strokeG) : 0f;
            _iconHead = Mathf.LerpAngle(_iconHead, headTarget, Time.deltaTime * 8f);
            _iconTilt = Mathf.Lerp(_iconTilt, tiltTarget, Time.deltaTime * 8f);
            // Poke pointer: finger toward the target centre (as seen from where your hand is).
            float pokeTarget = 0f;
            _pokeTurn = false;
            var camP = Camera.main;
            if (HoverIcon == InteractableType.Interact && camP != null && PokeSides(out var mineW, out var otherW))
            {
                // The finger shows the poke's push: from your hand toward the middle of the side you poke.
                Vector2 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
                Vector3 sm = camP.WorldToScreenPoint(mineW);
                Vector2 toMid = new Vector2(sm.x, sm.y) - mouse;
                _pokeTurn = true;
                if (sm.z > 0f && toMid.sqrMagnitude > 9f) pokeTarget = Vector2.SignedAngle(Vector2.up, toMid);
                else pokeTarget = _pokeAngle;   // right on the middle: keep the last direction
            }
            else if (HoverIcon == InteractableType.Interact && camP != null && PokeMiddle(out var midW))
            {
                // Eyes, legs, tummy: toward the middle of that part.
                Vector2 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
                Vector3 sm = camP.WorldToScreenPoint(midW);
                Vector2 toMid = new Vector2(sm.x, sm.y) - mouse;
                _pokeTurn = true;
                pokeTarget = sm.z > 0f && toMid.sqrMagnitude > 9f ? Vector2.SignedAngle(Vector2.up, toMid) : _pokeAngle;
            }
            _pokeAngle = Mathf.LerpAngle(_pokeAngle, pokeTarget, Time.deltaTime * 10f);
            float target = _strokeG != null ? 0.88f : 1f;
            // Winding up a power poke: the icon grows with the charge (up to 130 %).
            if (_chargeG != null) target = 1f + 0.3f * Mathf.Clamp01((Time.time - _chargeStart) / 5f);
            else if (_strokeG != null && _strokeFace && !_strokeMoved && (_tapKind == BodyPart.Eye || _tapKind == BodyPart.Glasses) && Time.time - _strokeStart > 0.35f)
                target = 1f + 0.3f * Mathf.Clamp01((Time.time - _strokeStart) / 5f);
            if (_iconPulse > 0f)
            {
                _iconPulse = Mathf.Max(0f, _iconPulse - Time.deltaTime / 0.15f);
                target = Mathf.Lerp(target, 0.75f, _iconPulse);   // squeezed at once, springs back over 0.15 s
                IconPress = target;
            }
            else IconPress = Mathf.MoveTowards(IconPress, target, Time.deltaTime * 2.5f);
            try
            {
                var ui = GameUI.Instance;
                if (ui == null) return;
                if (_uiPoint != ui.pointingGameObject?.transform) { _uiPoint = ui.pointingGameObject?.transform; if (_uiPoint != null) _uiPointScale = _uiPoint.localScale; }
                if (_uiGrab != ui.grabGameObject?.transform) { _uiGrab = ui.grabGameObject?.transform; if (_uiGrab != null) _uiGrabScale = _uiGrab.localScale; }
                bool ours = HoverIcon != InteractableType.None;
                if (_uiPoint != null) _uiPoint.localScale = _uiPointScale * (ours ? IconPress : 1f);
                if (_uiGrab != null) _uiGrab.localScale = _uiGrabScale * (ours ? IconPress : 1f);
                if (_uiPoint is RectTransform prt)
                {
                    if (!_uiPivotSaved) { _uiPointPivot = prt.pivot; _uiPivotSaved = true; }
                    bool turn = ours && _pokeTurn;
                    Vector2 want = turn ? new Vector2(0.98f, 0.02f) : _uiPointPivot;   // on screen the fingertip is this corner (the opposite one is the wrist)
                    if (prt.pivot != want)
                    {
                        // Keep the icon where it is while moving its pivot.
                        Vector2 d = want - prt.pivot;
                        prt.pivot = want;
                        prt.anchoredPosition += new Vector2(d.x * prt.rect.width * prt.localScale.x, d.y * prt.rect.height * prt.localScale.y);
                    }
                }
                // On screen the game's icon points down-right (135° clockwise from up): turn it from there.
                float pokeRot = _pokeTurn ? _pokeAngle + 135f : 0f;
                if (_uiPoint != null) _uiPoint.localRotation = Quaternion.Euler(0f, 0f, ours ? _iconTilt + _iconHead + pokeRot : 0f);
                if (_uiGrab != null) _uiGrab.localRotation = Quaternion.Euler(0f, 0f, ours ? _iconTilt + _iconHead : 0f);
                // Sole caress: a mirrored second hand next to the first.
                bool pair = ours && _strokeFoot && _strokeG != null && _uiGrab != null && _uiGrab.gameObject.activeInHierarchy;
                if (pair && _uiGrabMirror == null)
                {
                    _uiGrabMirror = Instantiate(_uiGrab.gameObject, _uiGrab.parent);
                    _uiGrabMirror.name = "LFPokeGrabMirror";
                }
                if (_uiGrabMirror != null)
                {
                    _uiGrabMirror.SetActive(pair);
                    if (pair)
                    {
                        var rt = _uiGrab as RectTransform; var mt = _uiGrabMirror.transform as RectTransform;
                        float w = rt != null ? rt.rect.width * _uiGrab.localScale.x : 40f;
                        if (mt != null && rt != null) mt.anchoredPosition = rt.anchoredPosition - new Vector2(w * 0.85f, 0f);
                        _uiGrabMirror.transform.localScale = new Vector3(-_uiGrab.localScale.x, _uiGrab.localScale.y, 1f);
                        _uiGrabMirror.transform.localRotation = Quaternion.Euler(0f, 0f, -_iconTilt);
                    }
                }

            }
            catch { }
        }

        /// <summary>A poke: the icon squeezes quickly and springs back.</summary>
        internal void IconPoke() => _iconPulse = 1f;

        private void SetHoverIcon(InteractableType icon) => HoverIcon = icon;

        // Free pointer (held / posed – the game hides its own icons then): we draw the game's hand icon ourselves.
        private Texture2D _guiPoint, _guiGrab;
        private bool _guiTried, _hidPointer;
        private float _iconTilt;

        private bool _moodPanel;
        private GUIStyle _moodStyle;
        /// <summary>F8: a small panel with each girl's mood state (annoyance, level, which face is up and for how long).</summary>
        private void DrawMoodPanel()
        {
            if (!_moodPanel) return;
            if (_moodStyle == null) _moodStyle = new GUIStyle(GUI.skin.box) { fontSize = 14, richText = true };
            var sb = new System.Text.StringBuilder("<b>Mood (F8)</b>");
            float now = Time.time;
            var holder = HolderNow();
            foreach (var g in Active.Keys)
            {
                if (g == null) continue;
                var ch = g.dialogue != null ? g.dialogue.character : CharacterType.None;
                HookFaceTrack(g);
                Plugin_Active.Poses.TryGetValue(g, out var pose);
                sb.Append($"\n<b>{ch}</b>  pose {pose}{(g == holder ? " <color=#8f8>[holding you]</color>" : "")}");
                if (_moods.TryGetValue(g, out var m))
                {
                    int lvl = LevelOf(m.annoyance);
                    string col = lvl >= 4 ? "#f55" : lvl == 3 ? "#fa4" : lvl == 2 ? "#ff6" : "#aaa";
                    sb.Append($"\n  annoyance <color={col}>{m.annoyance:F1}  level {lvl}</color>  goodwill {m.goodwill:F1}/{GoodwillCap(m):F1}  warm {WarmStage(m, ch)}/5  ear {m.earStrokes}/{EarStrokesNeeded}  peak {m.peakLvl}  affection {m.affection:F2}  madPokes {m.madPokes}");
                    if (_life.TryGetValue(g, out var tl) && ch == CharacterType.RedTwin)
                        sb.Append($"\n  trust {(tl.trust >= 1f ? (tl.thighsDone ? "<color=#8f8>full, thighs done: praised</color>" : $"<color=#8f8>full: her legs may open</color>  thighs left {(tl.thighDone[0] ? "done" : $"{tl.thighProg[0] * 100f:F0}%")} right {(tl.thighDone[1] ? "done" : $"{tl.thighProg[1] * 100f:F0}%")}") : $"left {tl.trustStep[0]}/2 ({tl.trustProg[0] * 100f:F0}%)  right {tl.trustStep[1]}/2 ({tl.trustProg[1] * 100f:F0}%)  (foot, then below the knee)")}");
                    sb.Append($"\n  face {(m.showing ? (m.clearAt == m.restClearAt ? $"resting lvl {m.restLvl}" : $"reaction {Mathf.Max(0f, m.clearAt - now):F1}s") : "own")} [{FaceNow(g)}]  last poke {now - m.lastPoke:F0}s ago{(now - m.lastPoke > _calmDelay.Value ? " (calming)" : "")}");
                }
                else sb.Append("\n  (no mood yet)");
            }
            sb.Append($"\n{(_dropping ? "<color=#f55>dropping</color>  " : "")}{(_eating ? "eating  " : "")}shield {(PlayerDriver.LocalPlayer != null ? PlayerDriver.LocalPlayer.GetShieldRatio.ToString("P0") : "-")}");
            var c = new GUIContent(sb.ToString());
            var size = _moodStyle.CalcSize(c);
            GUI.Box(new Rect(10, 10, size.x + 10, size.y + 6), c, _moodStyle);

            // a bar per girl: annoyance, with ticks at each level, coloured by level
            float y = 10 + size.y + 12, w = Mathf.Max(260f, size.x + 10), top = _levelAt[_levelAt.Length - 1] + 3f;
            var tex = Texture2D.whiteTexture; var old = GUI.color;
            foreach (var g in Active.Keys)
            {
                if (g == null || !_moods.TryGetValue(g, out var m)) continue;
                int lvl = LevelOf(m.annoyance);
                GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(new Rect(10, y, w, 16), tex);
                GUI.color = lvl >= 4 ? new Color(1f, 0.3f, 0.3f) : lvl == 3 ? new Color(1f, 0.65f, 0.25f) : lvl == 2 ? new Color(1f, 1f, 0.4f) : new Color(0.6f, 0.8f, 1f);
                GUI.DrawTexture(new Rect(12, y + 2, (w - 4) * Mathf.Clamp01(m.annoyance / top), 12), tex);
                if (m.goodwill > 0f) { GUI.color = new Color(0.4f, 1f, 0.5f); GUI.DrawTexture(new Rect(12, y + 11, (w - 4) * Mathf.Clamp01(m.goodwill / top), 3), tex); }   // goodwill: thin green line
                GUI.color = Color.white;
                for (int i = 1; i < _levelAt.Length; i++) GUI.DrawTexture(new Rect(12 + (w - 4) * _levelAt[i] / top, y, 2, 16), tex);
                GUI.color = old;
                GUI.Label(new Rect(w + 16, y - 2, 200, 20), $"{(g.dialogue != null ? g.dialogue.character : CharacterType.None)} {lvl}");
                y += 20;
            }
            GUI.color = old;
        }

        private void OnGUI()
        {
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            long t0 = Perf.Now();
            try { DrawAll(); } finally { Perf.Add("GUI", t0); }
        }

        private void DrawAll()
        {
            bool paused = false; try { paused = PauseMenu.IsPaused; } catch { }
            if (paused) { OverlayBegin(); OverlayEnd(); if (_hidPointer) { Cursor.visible = true; _hidPointer = false; } return; }   // (the canvas ones off too: the menu stays clear; and the real pointer back – our hand icon isn't drawn in the menu)   // the pause menu (Esc) is drawn by the game under IMGUI: none of our overlays over it
            DrawMoodPanel();
            DrawTouchDebug();
            OverlayBegin();   // the full-screen overlays: under the dialogue box when possible
            try
            {
                BigWetDries(); DrawKissMarks(); DrawBreathFog();
                DrawKissFog(); DrawKissCorner(); DrawBounceStuck();
                DrawSqueeze(); DrawShieldFill(); DrawUnderSkirt();
                DrawSlime();
                if (_blackout > 0f) DrawClosingDark(Mathf.Clamp01(_blackout));
                else DrawNestDark();
                DrawLapSleep();
            }
            catch (System.Exception e) { LogOnceErr("overlay", e); }
            finally { OverlayEnd(); }
            if (EyeTryLabel != null) { var oc = GUI.color; GUI.color = Color.yellow; GUI.Label(new Rect(20, 20, 400, 30), "F7 eyes: " + EyeTryLabel); GUI.color = oc; }
            bool free = Cursor.lockState != CursorLockMode.Locked;
            bool kL = _kneadW > 0.05f, kR = _kneadW2 > 0.05f;
            if (_nestOn && _kneadG == _nestG) { bool t = kL; kL = kR; kR = t; }   // buttons swapped in the nest
            bool kneading = (kL || kR) && _kneadG != null;
            bool show = _hoverIcons.Value && free && (HoverIcon != InteractableType.None || kneading);
            if (!show)
            {
                if (_hidPointer) { Cursor.visible = true; _hidPointer = false; }
                return;
            }
            if (!_guiTried) { _guiTried = true; _guiPoint = IconTexture(GameUI.Instance?.pointingGameObject, 64); _guiGrab = IconTexture(GameUI.Instance?.grabGameObject, 64); }
            var tex = HoverIcon == InteractableType.Item ? _guiGrab : _guiPoint;
            if (tex == null) { _guiTried = false; return; }
            if (Cursor.visible) { Cursor.visible = false; _hidPointer = true; }
            Vector2 m = Input.mousePosition; m.y = Screen.height - m.y;
            float size = 56f * IconPress * Mathf.Max(1f, Screen.height / 1080f);
            var prev = GUI.matrix;
            if (kneading && _guiGrab != null)
            {
                // open palms on her chest: one per held button, both when both are down
                if (kL && kR)
                {
                    DrawIcon(_guiGrab, m + new Vector2(-size * 0.42f, 0f), size, -_iconTilt, true);
                    DrawIcon(_guiGrab, m + new Vector2(size * 0.42f, 0f), size, _iconTilt, false);
                }
                else DrawIcon(_guiGrab, m, size, kL ? -_iconTilt : _iconTilt, kL);
            }
            else if (HandsShown) { }   // the real hands are on her leg
            else if (_strokeFoot && _strokeG != null)
            {
                // Two hands on her sole, mirrored.
                DrawIcon(tex, m + new Vector2(-size * 0.42f, 0f), size, -_iconTilt, true);
                DrawIcon(tex, m + new Vector2(size * 0.42f, 0f), size, _iconTilt, false);
            }
            else if (HoverIcon == InteractableType.Interact && (_amuletHover || !_pokeTurn))
            {
                // a plain pointer (her pendant, any poke without a turned hand): the fingertip exactly at your mouse,
                // pointing up-left like a cursor (it used to sit on the icon's middle – the finger's base)
                var prevM = GUI.matrix;
                GUIUtility.RotateAroundPivot(180f + (_amuletHover ? 0f : _iconTilt - _iconHead), m);   // as drawn the finger points down-right, its tip at the bottom-right corner
                GUI.DrawTexture(new Rect(m.x - size * 0.98f, m.y - size * 0.98f, size, size), tex);
                GUI.matrix = prevM;
            }
            else if (HoverIcon == InteractableType.Interact && _pokeTurn)
            {
                // Fingertip at your mouse, the hand turned to point at the target.
                var prevM = GUI.matrix;
                GUIUtility.RotateAroundPivot(-(_pokeAngle + 135f), m);   // as drawn, the icon's finger points down-right
                GUI.DrawTexture(new Rect(m.x - size * 0.98f, m.y - size * 0.98f, size, size), tex);   // fingertip = bottom-right corner
                GUI.matrix = prevM;
            }
            else DrawIcon(tex, m, size, _iconTilt - _iconHead, false);
            GUI.matrix = prev;
        }

        private static void DrawIcon(Texture2D tex, Vector2 at, float size, float angle, bool mirror)
        {
            var prev = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, at);
            var r = new Rect(at.x - size * 0.5f, at.y - size * 0.5f, size, size);
            if (mirror) GUI.DrawTextureWithTexCoords(r, tex, new Rect(1f, 0f, -1f, 1f));
            else GUI.DrawTexture(r, tex);
            GUI.matrix = prev;
        }

        /// <summary>A readable 48px copy of the icon sprite on one of the game's cursor objects.</summary>
        private static Texture2D IconTexture(GameObject go, int size)
        {
            try
            {
                var img = go != null ? go.GetComponentInChildren<UnityEngine.UI.Image>(true) : null;
                var sp = img != null ? img.sprite : null;
                if (sp == null) return null;
                var r = sp.textureRect;
                var rt = RenderTexture.GetTemporary(sp.texture.width, sp.texture.height, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(sp.texture, rt);
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var full = new Texture2D((int)r.width, (int)r.height, TextureFormat.RGBA32, false);
                full.ReadPixels(new Rect(r.x, r.y, r.width, r.height), 0, 0); full.Apply();
                RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
                // Scale to a cursor-friendly size.
                var outT = new Texture2D(size, size, TextureFormat.RGBA32, false);
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                        outT.SetPixel(x, y, full.GetPixelBilinear((x + 0.5f) / size, (y + 0.5f) / size));
                outT.Apply();
                Destroy(full);
                return outT;
            }
            catch (Exception e) { Log.LogWarning("[Cursor] " + e.Message); return null; }
        }

        // While you touch a Twin who holds you, her idle fidget waits (it would break a headpat).
        private readonly Dictionary<Giantess, float> _busyUntil = new Dictionary<Giantess, float>();
        private void MarkBusy(Giantess g) { if (g != null) { _busyUntil[g] = Time.time + 15f; _chatStop.Add(g); TdTouched(g); } }   // her fidget waits a good while after you stop; the Twins' chatter ends

        private void HoldTwinsStill()
        {
            if (_strokeG != null) MarkBusy(_strokeG);
            if (_chargeG != null) MarkBusy(_chargeG);
            if (_kneadG != null && (_kneadW > 0f || _kneadW2 > 0f)) MarkBusy(_kneadG);
            if (_mouthTapG != null && Time.time - _mouthTapAt < 1f) MarkBusy(_mouthTapG);
            if (_mouthG != null && (_mouthOpen || _zoom > 0f)) MarkBusy(_mouthG);
            foreach (var kv in _busyUntil)
            {
                var g = kv.Key;
                if (g == null || Time.time > kv.Value) continue;
                var bg = g.aiLogic?.currentBehaviour as GiantessBehaviourGrabPlayerBackground;
                if (bg != null && bg.interruptTime < kv.Value) bg.interruptTime = kv.Value;
            }
        }

        /// <summary>After a reaction: her face keeps showing how annoyed she still is, easing down level by level as she calms.</summary>
        /// <summary>On her own she calms only within her level; after a quiet minute she may drop one level below her peak – no further without soothing.</summary>
        private int CalmFloorLevel(Mood m, float now)
        {
            int lvl = Mathf.Clamp(LevelOf(m.annoyance), 0, _levelAt.Length - 1);
            if (now - m.lastPoke >= 60f) lvl = Mathf.Min(lvl, Mathf.Max(0, m.peakLvl - 1));
            return lvl;
        }

        private void RestFace(Giantess g, Mood m, float now)
        {
            int lvl = Mathf.Clamp(LevelOf(m.annoyance), 0, Reactions.Length - 1);
            if (lvl < 1) { if (m.showing) ClearFace(g, m); m.restLvl = -1; return; }   // calm: her own face again (level 1 = flustered)
            if (lvl == 1 && !m.flustered) lvl = 2;   // an eye poke doesn't make her blush: just "hey…"
            bool interrupted = m.clearAt != m.restClearAt;   // another reaction showed a face in between
            if (interrupted || !m.showing || lvl != m.restLvl)
            {
                try { g.expressionManager.eyeOverride.SetEvent(Reactions[lvl].eye); g.expressionManager.mouthOverride.SetEvent(Reactions[lvl].mouth); } catch { }
                if (Plugin_Debug) Log.LogInfo($"[Face] {g.dialogue?.character}: resting mood face level {lvl}");
                m.restLvl = lvl;
            }
            m.showing = true;
            m.clearAt = m.restClearAt = now + 0.5f;
        }

        private readonly List<Giantess> _activeDrop = new List<Giantess>();
        private readonly List<KeyValuePair<Giantess, Mood>> _moodsSnap = new List<KeyValuePair<Giantess, Mood>>();
        private void Update()
        {
            Perf.On = _debug.Value;
            Perf.Frame(_strokeG != null ? "stroking" : _chargeG != null ? "pressing" : FoursPosed ? "all fours" : _petG != null ? "petting" : Active.Count > 0 ? "lobby" : "elsewhere");
            long t0 = Perf.Now();
            try { UpdateSteps(); } finally { Perf.Add("UPDATE", t0); }
        }

        private void UpdateSteps()
        {
            ApplyLiftCarry();
            int frame = Time.frameCount;
            _activeDrop.Clear();
            foreach (var kv in Active) if (kv.Key == null || frame - kv.Value > 3) _activeDrop.Add(kv.Key);
            foreach (var g in _activeDrop) Active.Remove(g);


            float now = Time.time;
            _moodsSnap.Clear(); _moodsSnap.AddRange(_moods);
            foreach (var kv in _moodsSnap)
            {
                var g = kv.Key; var m = kv.Value;
                if (g == null) { _moods.Remove(g); continue; }
                if (m.showing && !Active.ContainsKey(g)) ClearFace(g, m);
                else if (now >= m.clearAt && !_dropping) RestFace(g, m, now);
                m.goodwill = Mathf.Min(m.goodwill, GoodwillCap(m));   // angrier now: less room for goodwill
                // (goodwill doesn't fade on its own: only annoyances use it up)
                m.peakLvl = Mathf.Max(m.peakLvl, LevelOf(m.annoyance));
                // On her own she only calms down within the level she's at – never below it. Pats and nice things bring her lower.
                if (now - m.lastPoke > _calmDelay.Value)
                    m.annoyance = Mathf.Max(_levelAt[CalmFloorLevel(m, now)], m.annoyance - 0.4f / ShortFuse(m) * _calmPerSecond.Value * (1f + _affPatience.Value * PatienceAffection(g.dialogue != null ? g.dialogue.character : CharacterType.None, m.affection)) * Time.deltaTime);
            }

            if (Input.GetKeyDown(KeyCode.F8)) { _moodPanel = !_moodPanel; Found("mood"); }
            Safe("orb", _dOrb ??= UpdateOrb);
            if (_debug.Value && Input.GetKeyDown(KeyCode.F9)) DumpAllClips();
            // Debug: dump the player's arms once free in the lobby, and once while held (no key: F11 belongs to another mod).
            if (_debug.Value && PlayerDriver.LocalPlayer != null && SetupManager.Instance != null && SetupManager.Instance.isLobby && !SceneLoader.InSceneTransition)
            {
                bool heldNow = Active.Keys.Any(x => x != null && Plugin_Active.Poses.TryGetValue(x, out var ps) && ps != Pose.Free);
                if (!heldNow && !_armsDumpedFree && Time.time > 10f) { _armsDumpedFree = true; Log.LogInfo("[Arms] --- free ---"); DumpPlayerArms(); }
                if (heldNow && !_armsDumpedHeld) { _armsDumpedHeld = true; Log.LogInfo("[Arms] --- held ---"); DumpPlayerArms(); }
            }
            if (_debug.Value && Input.GetKeyDown(KeyCode.F10)) LogDestructibles();
            if (_debug.Value && InLobbyNow) Safe("triptest", _dTripTest ??= TripTest);
            MarkFreeRoam();
            if (ClimbActive) HandleFootKey();
            UpdatePutDownKey(); Safe("menuprompt", _dMenuPrompt ??= MenuPrompt); UpdateWalkKey(); Safe("regrow", _dRegrow ??= UpdateRegrow); Safe("tiny", _dTiny ??= UpdateTiny); Safe("stonegrow", _dStoneGrow ??= UpdateStoneGrow); Safe("palm", _dPalm ??= UpdatePalm); Safe("house", _dHouse ??= UpdateHouse); Safe("prewarm", _dPrewarm ??= PrewarmTick); Safe("cups", _dCups ??= UpdateCups); Safe("twindoze", _dTwinDoze ??= TwinDozeTick); Safe("newyear", _dNewYear ??= UpdateNewYear);
            WatchTwinsLostYou();
            UpdateHoldIdle();
            if (_punishBy != CharacterType.None && !_punishing && Time.realtimeSinceStartup > _punishAfter) TryStartPunish();
            if (BaseScale.Count > 0) WatchRelease();
            if (LobbyClimbing && _pickupKey.Value != KeyCode.None && Input.GetKeyDown(_pickupKey.Value)) PickupNearest();
            if (Input.GetMouseButtonDown(0) && !MemoryManager.IsActive && HoverIcon == InteractableType.Interact) IconPoke();
            UpdateStroke();
            UpdateListen();
            UpdateChargePoke();
            Plugin_Debug = _debug.Value;
            HoldTwinsStill();
            long tH = Perf.Now(); UpdateHoverIcon(); Perf.Add("hover", tH);
            AnimateIcon();
            bool lDown = Input.GetMouseButtonDown(0), rDown = Input.GetMouseButtonDown(1);
            if (!_enabled.Value || _dropping || (!lDown && !rDown) || MemoryManager.IsActive) return;
            if (lDown && rDown) rDown = false;
            // The second button while the first is held: that starts a massage of what you already hold, not a new touch.
            if ((lDown && Input.GetMouseButton(1)) || (rDown && Input.GetMouseButton(0))) return;
            if (Active.Count == 0) { if (_debug.Value) LogDiagnostics(); return; }

            Camera cam = Camera.main;
            if (cam == null) return;
            Vector2 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;

            // Hitbox = the character's own 3D model (see MeshPick).
            Ray ray = ViewRay(cam, mouse);
            Giantess best = null; MeshPick.Hit bestHit = default; bestHit.distance = float.MaxValue;
            foreach (var g in Active.Keys)
                if (MeshPick.Pick(g, ray, out var h) && h.distance < bestHit.distance) { best = g; bestHit = h; }
            if (_debug.Value)
                Log.LogInfo(best == null ? $"[Hit] nothing at {mouse} ({MeshPick.LastDiag}, active={Active.Count})" : $"[Hit] {best.dialogue?.character} part={bestHit.part} mesh={bestHit.renderer} bones={bestHit.bone} | {MeshPick.LastDiag}");
            // her crystal pendant (twins): charged by clicks – within your reach in free roam
            if (best != null && IsAmulet(bestHit))
            {
                Plugin_Active.Poses.TryGetValue(best, out Pose ap);
                Vector3 fe = PlayerDriver.GetPlayerPosition(); Vector3 dd = bestHit.point - fe;
                if (ap != Pose.Free || new Vector2(dd.x, dd.z).magnitude <= _reach.Value + 0.5f) { AmuletClick(best, bestHit); return; }
            }
            // hat, earring, her crotch: like the pendant, only within your reach in free roam
            bool nearOk = best != null && (Plugin_Active.Poses.TryGetValue(best, out Pose np) && np != Pose.Free
                || new Vector2((bestHit.point - PlayerDriver.GetPlayerPosition()).x, (bestHit.point - PlayerDriver.GetPlayerPosition()).z).magnitude <= _reach.Value + 0.5f);
            if (best != null && !nearOk && !InHerSqueeze(best) && (IsEarring(bestHit) || HatBlocks(best, bestHit) || IsCrotch(best, bestHit))) return;
            if (best != null && IsEarring(bestHit)) { EarringClick(best, bestHit); return; }   // her earring: a tinkle and a glint
            if (best != null && HatBlocks(best, bestHit)) { HatClick(best); return; }   // her hat: clicks charge its magic, no pat through it
            if (best != null && nearOk && GarmentClick(best, bestHit)) return;   // the twins' coat / gloves: clicks charge their magic, they vanish
            if (best != null && best.dialogue != null && best.dialogue.character == CharacterType.RedTwin && (IsCrotch(best, bestHit) || InHerSqueeze(best))) { CrotchSqueeze(best); return; }   // (while her thighs hold you, any touch on her counts)   // between her legs, there: she squeezes you
            if (best != null && bestHit.part == BodyPart.None) bestHit.part = LapSkirtPart(best, bestHit);
            if (best == null || bestHit.part == BodyPart.None) return;
            Plugin_Active.Poses.TryGetValue(best, out Pose pose);
            if (pose == Pose.Free)
            {
                // Arm's reach: horizontal distance from the player's body, and within the player's
                // height (so the ground at her feet counts as reachable, not measured from the eyes).
                Vector3 feet = PlayerDriver.GetPlayerPosition(), eye = PlayerDriver.GetCameraPosition();
                Vector3 d = bestHit.point - feet;
                float horiz = new Vector2(d.x, d.z).magnitude;
                float low = Mathf.Min(feet.y, eye.y) - 0.3f, high = Mathf.Max(feet.y, eye.y) + _reach.Value;
                // her head leans out over her body (and some stand further back): face and head get a longer reach
                bool headPart = bestHit.part == BodyPart.Head || bestHit.part == BodyPart.Face || bestHit.part == BodyPart.Eye || bestHit.part == BodyPart.Mouth || bestHit.part == BodyPart.Glasses;
                float reach = _reach.Value + (headPart ? 0.5f : 0f) + SkirtReachBonus(best, bestHit.part, bestHit.point);
                high = Mathf.Max(feet.y, eye.y) + _reach.Value + (headPart ? 0.5f : 0f);
                bool inReach = horiz <= reach && bestHit.point.y >= low && bestHit.point.y <= high;
                if (_debug.Value) LogClimbState(best);
                if (_debug.Value) Log.LogInfo($"[Hit] free roam: {bestHit.part} horizontal {horiz:F2} height {bestHit.point.y - feet.y:F2} (reach {reach:F2}) -> {(inReach ? "ok" : "out of reach")}");
                if (!inReach) return;
            }
            bool freeRoam = pose == Pose.Free;
            if (freeRoam && bestHit.part == BodyPart.Tummy && IsButtArea(best, bestHit.point)) bestHit.part = BodyPart.ButtLeft;   // her butt from behind
            bool boxPart = bestHit.part == BodyPart.BreastLeft || bestHit.part == BodyPart.BreastRight || bestHit.part == BodyPart.ButtLeft || bestHit.part == BodyPart.ButtRight;
            _boxing = freeRoam && !IsClimbing() && boxPart;
            if (rDown && !freeRoam && (bestHit.part == BodyPart.BreastLeft || bestHit.part == BodyPart.BreastRight) && TwinKneadOpen(best)) { _kneadG = best; _kneadRHeld = true; return; }   // in her hand: the right button presses her other breast
            if (rDown && !_boxing) return;   // the right button: a poke on her chest/butt in free roam only (in a hug it kneads)
            _clickRight = IsClimbing() || rDown;   // climbing: only your right hand is free
            _strokeHitPoint = bestHit.point;
            // Pokes take turns: the same hand again right away waits for the other.
            if (_boxing && _clickRight == _lastJabRight && Time.time - _lastJabAt < 0.8f)
            {
                if (_debug.Value) Log.LogInfo("[Click] same hand again – pokes take turns");
                return;
            }
            if (!Allowed(pose, bestHit.part))
            {
                if (_debug.Value) Log.LogInfo($"[Hit] {bestHit.part} not available in pose {pose}");
                return;
            }
            if (bestHit.part == BodyPart.Foot && !_feetEnabled.Value) return;
            // Shoes/boots block the tickle (socks and stockings don't).
            // Shoes block the tickle; open footwear (heels, slippers, geta/pokkuri) leaves the top of the foot bare:
            // a hit on her skin there tickles, a hit on the footwear itself doesn't.
            // ...but never from below: the sole side stays covered by the footwear.
            if (bestHit.part == BodyPart.Foot && ((WearsShoes(best) && (!OpenTopped(best) || bestHit.normal.y < -0.2f)) || IsFootwear(best, bestHit.renderer)))
            {
                if (_debug.Value) Log.LogInfo($"[Hit] foot covered ({ShoeName(best)}, mesh {bestHit.renderer}) -> no tickle");
                if (ShoeClick(best, bestHit.point)) return;   // her shoes charge with magic and vanish (a click on a shoe is no foot poke: she doesn't feel it, so she doesn't crouch down for it)
                if (!(_checkUI.Value && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()))
                {
                    PlayGameSound(_shoeSound.Value);
                    var shoeLines = ClimbLineNow() ? FootwearLines(best, Lines.For(best.dialogue != null ? best.dialogue.character : CharacterType.None)) : null;
                    if (shoeLines != null) Say(best, shoeLines, false);
                }
                return;
            }
            if (bestHit.part == BodyPart.Tummy && !_feetEnabled.Value) return;
            if (bestHit.part == BodyPart.Head && !_headEnabled.Value) return;
            if ((bestHit.part == BodyPart.BreastLeft || bestHit.part == BodyPart.BreastRight) && !_chestEnabled.Value) return;

            if (_checkUI.Value && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                if (_debug.Value) Log.LogInfo("[Click] on target but over UI -> ignored");
                return;
            }
            ExtendShrink();
            MarkBusy(best);
            // Under her chin / upper neck: the same caress as on her face (she lifts her chin).
            string topB = (bestHit.bone ?? "").Split(' ')[0].ToLowerInvariant();
            if (_strokePat.Value && topB.Contains("neck") && bestHit.part != BodyPart.BreastLeft && bestHit.part != BodyPart.BreastRight
                && (pose == Pose.Hold || pose == Pose.Hug || pose == Pose.Free))
            {
                StartStroke(best, face: true, hitPoint: bestHit.point, cam: cam); _tapKind = BodyPart.Face;
                return;
            }
            switch (bestHit.part)
            {
                case BodyPart.Head:
                    if (_strokePat.Value)
                    {
                        StartStroke(best);
                        _strokeHug = pose == Pose.Hug;
                    }
                    else HeadPat(best);
                    break;
                case BodyPart.Foot:
                    NoteFootHit(bestHit.point, bestHit.normal, bestHit.bone);
                    if (_strokePat.Value)
                    {
                        // Tap = tickle; hold + stroke = caressing her sole (toes curl, the foot squirms when she sits).
                        string fb = (bestHit.bone ?? "").ToLowerInvariant();
                        StartStroke(best, foot: true, footLeft: fb.Contains(".l") || fb.Contains("left") || fb.Contains("_l"), footFree: pose == Pose.Free || pose == Pose.Hold);
                        _footNoAnim = pose == Pose.Massage;   // the foot massage animates her feet itself
                    }
                    else Tickle(best, foot: true);
                    if (freeRoam) CountFootPoke(best);
                    break;
                case BodyPart.Arm:
                case BodyPart.Tummy:
                    if (pose == Pose.Free && _chargePoke.Value)
                    {
                        // Free roam: her tummy / back / lower back – tap = poke, hold and move = stroke (your hands on her).
                        _chargeG = best; _chargeLeft = false; _chargeStart = Time.time; _chargeButt = false; _chargeBody = true; _chargeDrag = Vector2.zero; _chargeMouse = Input.mousePosition;
                        break;
                    }
                    if (bestHit.part == BodyPart.Tummy) { if (BareTummy(bestHit.renderer) && IsTummy(best, bestHit.point) && !IsButtArea(best, bestHit.point)) TuckTummy(best, bestHit.point); Tickle(best, foot: false); } else Poke(best, false);
                    break;
                case BodyPart.Leg:
                    {
                        // Thigh or shin/ankle: from the dominant bone of the hit.
                        string topBone = (bestHit.bone ?? "").Split(' ')[0].ToLowerInvariant();
                        _legIsThigh = topBone.Contains("thigh") || topBone.Contains("upleg") || topBone.Contains("upperleg") || topBone.Contains("thight");
                        _legInStockings = (bestHit.renderer ?? "").ToLowerInvariant().Contains("stocking");
                        StartDent(best, bestHit, cam);
                        if (_strokePat.Value)
                        {
                            // Tap = poke; hold + stroke = massaging her leg (like her soles, without the toes).
                            StartStroke(best, foot: true, footLeft: topBone.Contains(".l") || topBone.Contains("left") || topBone.Contains("_l"), footFree: true);
                            _strokeLeg = true; _footNoAnim = true;
                        }
                        else LegPoke(best);
                    }
                    break;
                case BodyPart.ButtLeft:
                case BodyPart.ButtRight:
                    if (_chargePoke.Value)
                    {
                        // Hold to wind up, release: a pinch, or a proper slap when wound up.
                        _chargeG = best; _chargeLeft = bestHit.part == BodyPart.ButtLeft; _chargeStart = Time.time; _chargeButt = true; _chargeBody = false; _chargeDrag = Vector2.zero; _chargeMouse = Input.mousePosition;
                        break;
                    }
                    Poke(best, true, butt: true);
                    JiggleButt(best, cam, bestHit.part == BodyPart.ButtLeft, 1f, PokeDir(cam, bestHit.point, bestHit.normal));
                    break;
                case BodyPart.Face:
                    if (_strokePat.Value) { StartStroke(best, face: true, hitPoint: bestHit.point, cam: cam); _tapKind = BodyPart.Face; }   // tap = poke, hold + stroke = caress
                    else Poke(best, false);
                    break;
                case BodyPart.Eye:
                    if (_strokePat.Value) { StartStroke(best, face: true, hitPoint: bestHit.point, cam: cam); _tapKind = BodyPart.Eye; _tapPoint = bestHit.point; _strokeMoved = false; }
                    else { Poke(best, false, pokeEye: true); StartFlinch(best, bestHit.point, cam); }
                    break;
                case BodyPart.Glasses:
                    if (_strokePat.Value) { StartStroke(best, face: true, hitPoint: bestHit.point, cam: cam); _tapKind = BodyPart.Glasses; _tapPoint = bestHit.point; _strokeFaceMotion = false; _strokeMoved = false; }
                    else { PlayGameSound(_glassSound.Value); GlassesTapped(best); }
                    if (_debug.Value) Log.LogInfo("[Hit] glasses protect her eyes");
                    break;
                case BodyPart.Mouth:
                    if (_strokePat.Value) { StartStroke(best, face: true, hitPoint: bestHit.point, cam: cam); _tapKind = BodyPart.Mouth; _strokeMoved = false; }
                    else Poke(best, false, pokeMouth: true);
                    break;
                default:
                    if (_chargePoke.Value)
                    {
                        // Hold to power up, release to poke: up to twice as strong.
                        _chargeG = best; _chargeLeft = bestHit.part == BodyPart.BreastLeft; _chargeStart = Time.time; _chargeButt = false; _chargeBody = false; _chargeDrag = Vector2.zero; _chargeMouse = Input.mousePosition;
                        break;
                    }
                    Poke(best, true);
                    JiggleBreast(best, cam, bestHit.part == BodyPart.BreastLeft, 1f, PokeDir(cam, bestHit.point, bestHit.normal));
                    break;
            }
            // Free roam: tease her enough and she picks you up (the "E" pickup stays instant).
            // Soles: the stomp comes first (its level), the pickup only one level later.
            int pickAt = bestHit.part == BodyPart.Foot && _stompEnabled.Value ? Math.Max(_pickupLevel.Value, _stompAtLevel.Value + 1) : _pickupLevel.Value;
            if (freeRoam && !_dropping && _pickupLevel.Value >= 0 && _moods.TryGetValue(best, out var mood) && LevelOf(mood.annoyance) >= pickAt)
                StartCoroutine(PickupLater(best, 1.2f));
        }

        private readonly HashSet<Giantess> _climbSetup = new HashSet<Giantess>();
        private LevelBlessingFootGrab _footGrabBlessing;
        private bool _footGrabSearched;
        private float _nextBlessingSearch;

        /// <summary>
        /// The game only sets up foot climbing (a level blessing) outside the lobby. In the lobby we run the
        /// same setup ourselves, with the game's own foot-climb blessing, so "E" on her foot climbs.
        /// </summary>
        private void EnableClimbing(Giantess g)
        {
            _climbSetup.RemoveWhere(x => x == null);   // characters from a previous lobby
            if (_climbSetup.Contains(g)) return;
            try
            {
                if (g.footGrabManager == null) { _climbSetup.Add(g); return; }
                if (g.footGrabManager.script != null) { _climbSetup.Add(g); return; }
                // Search again after a lobby reload: the old blessing object is gone then.
                if ((!_footGrabSearched || _footGrabBlessing == null) && Time.time >= _nextBlessingSearch)
                {
                    _footGrabSearched = true;
                    _nextBlessingSearch = Time.time + 2f;
                    _footGrabBlessing = (SceneLoader.InstanceData?.GetLoadedMinorBlessing as LevelBlessingFootGrab)
                        ?? Resources.FindObjectsOfTypeAll<LevelBlessingFootGrab>().FirstOrDefault();
                    if (_debug.Value || _footGrabBlessing != null) Log.LogInfo(_footGrabBlessing != null ? "[Climb] found the foot-climb blessing" : "[Climb] foot-climb blessing not loaded in the lobby");
                }
                if (_footGrabBlessing == null) return;
                _footGrabBlessing.Setup(g);
                _climbSetup.Add(g);
                Log.LogInfo($"[Climb] climbing enabled on {g.dialogue?.character}");
            }
            catch (Exception e) { _climbSetup.Add(g); Log.LogWarning($"[Climb] could not enable climbing on {g.dialogue?.character}: {e.Message}"); }
        }
    }
}
