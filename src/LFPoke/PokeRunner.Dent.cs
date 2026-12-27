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
        // ---------------------------------------------------------------- the "dent": a soft shadow under your finger

        // Two hands on her leg (the stroke cursor) = two dents; a single poke = one.
        private sealed class Dent { public GameObject go; public Transform bone; public Vector3 pos, normal; public float size; public bool on, hand; public Material mat; public Texture2D tex; public float bakedAngle = 999f; }
        private readonly Dent[] _dents = { new Dent(), new Dent() };
        private Material _dentMat;
        private Giantess _dentG;
        private float _dentW, _dentStart;

        /// <summary>A pressed leg: a soft dark hollow around your hand, so the skin looks pushed in.</summary>
        private void StartDent(Giantess g, MeshPick.Hit hit, Camera cam)
        {
            if (!DentEnabled || g == null || cam == null || !DentReady()) return;
            _dentG = g; _dentStart = Time.time;
            BuildHandHeight();
            PlaceDents(cam, single: !_strokePat.Value);
        }

        /// <summary>Screen spots of the hands (as the cursor draws them), picked onto her leg.</summary>
        private void PlaceDents(Camera cam, bool single)
        {
            Vector2 m = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
            float icon = 56f * Mathf.Max(1f, Screen.height / 1080f);
            bool two = !single && _strokeFoot && _strokeG != null;
            for (int i = 0; i < 2; i++)
            {
                var d = _dents[i];
                if (!two && i == 1) { d.on = false; continue; }
                // the palm: a little below the icon's middle (screen y grows upward here)
                Vector2 at = two ? m + new Vector2((i == 0 ? -1f : 1f) * icon * 0.42f, -icon * 0.1f) : m;
                if (!MeshPick.Pick(_dentG, ViewRay(cam, at), out var hit) || (hit.part != BodyPart.Leg && hit.part != BodyPart.Foot)) { if (!d.on) d.bone = null; continue; }
                SetDentSpot(d, hit, cam, two ? icon * DentHandSpan : icon * 1.1f);
                d.hand = two && _dentHeight != null;
                d.on = true;
            }
        }

        private void SetDentSpot(Dent dent, MeshPick.Hit hit, Camera cam, float pixels)
        {
            var anim = _dentG != null ? _dentG.animator : null;
            if (anim == null) return;
            // Follow the nearest leg bone (her leg moves; the dent goes with it).
            Transform best = null; float bd = float.MaxValue;
            foreach (var b in new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
            {
                var t = anim.GetBoneTransform(b); if (t == null) continue;
                float d = (t.position - hit.point).sqrMagnitude; if (d < bd) { bd = d; best = t; }
            }
            if (best == null) return;
            dent.bone = best;
            dent.pos = best.InverseTransformPoint(hit.point);
            Vector3 n = hit.normal.sqrMagnitude > 1e-6f ? hit.normal : (cam.transform.position - hit.point).normalized;
            dent.normal = best.InverseTransformDirection(n);
            // a bit wider than the hand on screen, so the hollow shows around it
            float dist = Vector3.Distance(cam.transform.position, hit.point);
            dent.size = pixels * 2f * dist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
        }

        private bool DentReady()
        {
            if (_dentMat != null && _dents[0].go != null) return true;
            try
            {
                Shader sh = Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default");
                if (sh == null) return false;
                _dentMat = new Material(sh) { mainTexture = MakeDentTexture(), renderQueue = 3000 };
                if (_dentMat.HasProperty("_BaseMap")) _dentMat.SetTexture("_BaseMap", _dentMat.mainTexture);
                foreach (var d in _dents)
                {
                    if (d.go != null) continue;
                    d.go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    d.go.name = "LFPokeDent";
                    var col = d.go.GetComponent<Collider>(); if (col != null) Destroy(col);
                    DontDestroyOnLoad(d.go);
                    var r = d.go.GetComponent<MeshRenderer>();
                    d.mat = new Material(_dentMat);
                    d.tex = new Texture2D(DentN, DentN, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                    r.sharedMaterial = d.mat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                    d.go.SetActive(false);
                }
                return true;
            }
            catch (Exception e) { Log.LogWarning("[Dent] " + e.Message); return false; }
        }

        /// <summary>
        /// A shaded hollow: a smooth pit with a slight raised rim, lit from the texture's "up" at 45°. Darker where
        /// its walls turn away from the light, lighter where they face it – it reads as pushed-in skin, not a shadow.
        /// The quad is turned so "up" points toward the scene's main light.
        /// </summary>
        private static Texture2D MakeDentTexture()
        {
            const int n = 128;
            float H(float x, float y)
            {
                float r = Mathf.Sqrt(x * x + y * y);
                return -0.55f * Mathf.Exp(-(r / 0.42f) * (r / 0.42f)) + 0.08f * Mathf.Exp(-Mathf.Pow((r - 0.72f) / 0.14f, 2f));
            }
            Vector3 L = new Vector3(0f, 0.7071f, 0.7071f);
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            const float e = 2f / n;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float fx = (x + 0.5f) / n * 2f - 1f, fy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(fx * fx + fy * fy);
                    float gx = (H(fx + e, fy) - H(fx - e, fy)) / (2f * e), gy = (H(fx, fy + e) - H(fx, fy - e)) / (2f * e);
                    Vector3 nrm = new Vector3(-gx, -gy, 1f).normalized;
                    float shade = Vector3.Dot(nrm, L) - L.z;                     // vs. the flat skin around it
                    float ao = Mathf.Clamp01(-H(fx, fy)) * 0.25f;                // the bottom of the pit is a bit darker anyway
                    float dark = Mathf.Max(0f, -shade) * 0.9f + ao, light = Mathf.Max(0f, shade) * 0.55f;
                    float fade = Mathf.Clamp01((1f - r) * 6f);
                    if (dark >= light) px[y * n + x] = new Color(0.08f, 0.04f, 0.03f, Mathf.Clamp01(dark) * fade);
                    else px[y * n + x] = new Color(1f, 0.95f, 0.9f, Mathf.Clamp01(light) * fade);
                }
            tex.SetPixels32(px); tex.Apply();
            return tex;
        }

        private const int DentN = 96;
        private const float DentHandSpan = 3f;   // the dent texture covers this many hand-icon sizes (the hand in the middle)
        private float[] _dentHeight;

        /// <summary>The hand's outline, softened: a hand-shaped hollow with a gentle raised frame around it.</summary>
        private void BuildHandHeight()
        {
            if (_dentHeight != null || _guiGrab == null) return;
            try
            {
                int n = DentN; var a = new float[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float u = ((x + 0.5f) / n - 0.5f) * DentHandSpan + 0.5f, v = ((y + 0.5f) / n - 0.5f) * DentHandSpan + 0.5f;
                        a[y * n + x] = u < 0f || u > 1f || v < 0f || v > 1f ? 0f : _guiGrab.GetPixelBilinear(u, v).a;
                    }
                // Skin gives way gradually: the slope starts about a hand's width out and deepens toward the hand.
                float[] b = Blur(Blur(Blur(a, n, 7), n, 7), n, 7);
                float max = 0.001f; foreach (var v in b) max = Mathf.Max(max, v);
                var h = new float[n * n];
                for (int i = 0; i < h.Length; i++) { float t = b[i] / max; h[i] = -Mathf.SmoothStep(0f, 1f, t); }   // no raised rim
                _dentHeight = h;
            }
            catch (Exception e) { Log.LogWarning("[Dent] hand shape: " + e.Message); }
        }

        private static float[] Blur(float[] src, int n, int r)
        {
            var tmp = new float[src.Length]; var dst = new float[src.Length];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++) { float s = 0; int c = 0; for (int k = -r; k <= r; k++) { int xx = x + k; if (xx < 0 || xx >= n) continue; s += src[y * n + xx]; c++; } tmp[y * n + x] = s / c; }
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++) { float s = 0; int c = 0; for (int k = -r; k <= r; k++) { int yy = y + k; if (yy < 0 || yy >= n) continue; s += tmp[yy * n + x]; c++; } dst[y * n + x] = s / c; }
            return dst;
        }

        /// <summary>Shade the hand-shaped hollow for a light coming from this in-texture angle (45° above the skin).</summary>
        private void BakeHandDent(Dent d, float angleDeg)
        {
            d.bakedAngle = angleDeg;
            var h = _dentHeight; if (h == null) return;
            int n = DentN; float rad = angleDeg * Mathf.Deg2Rad;
            Vector3 L = new Vector3(Mathf.Cos(rad) * 0.7071f, Mathf.Sin(rad) * 0.7071f, 0.7071f);
            var px = new Color32[n * n];
            const float k = 12f;   // slope strength: a shallow press (the slope is long, so per-pixel steps are small)
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float hx = h[y * n + Mathf.Min(n - 1, x + 1)] - h[y * n + Mathf.Max(0, x - 1)];
                    float hy = h[Mathf.Min(n - 1, y + 1) * n + x] - h[Mathf.Max(0, y - 1) * n + x];
                    Vector3 nrm = new Vector3(-hx * k, -hy * k, 1f).normalized;
                    float shade = Vector3.Dot(nrm, L) - L.z;
                    float ao = Mathf.Clamp01(-h[y * n + x]) * 0.08f;
                    float dark = Mathf.Max(0f, -shade) * 0.55f + ao, light = Mathf.Max(0f, shade) * 0.3f;
                    float fx = (x + 0.5f) / n * 2f - 1f, fy = (y + 0.5f) / n * 2f - 1f;
                    float fade = Mathf.Clamp01((1f - Mathf.Max(Mathf.Abs(fx), Mathf.Abs(fy))) * 4f);
                    px[y * n + x] = dark >= light ? new Color(0.08f, 0.04f, 0.03f, Mathf.Clamp01(dark) * fade) : new Color(1f, 0.95f, 0.9f, Mathf.Clamp01(light) * fade);
                }
            d.tex.SetPixels32(px); d.tex.Apply();
        }

        private Light _sun;
        private float _nextSunLook;

        /// <summary>Direction toward the scene's main light (the strongest directional one), or from above.</summary>
        private Vector3 TowardLight()
        {
            if (_sun == null && Time.time >= _nextSunLook)
            {
                _nextSunLook = Time.time + 3f;
                _sun = RenderSettings.sun;
                if (_sun == null)
                    foreach (var l in FindObjectsOfType<Light>())
                        if (l != null && l.type == LightType.Directional && l.isActiveAndEnabled && (_sun == null || l.intensity > _sun.intensity)) _sun = l;
            }
            return _sun != null ? -_sun.transform.forward : Vector3.up;
        }

        private float _dentPickAt;
        private void UpdateDent()
        {
            if (_dentMat == null) return;
            bool pressing = _dentG != null && _strokeG == _dentG && _strokeLeg && Input.GetMouseButton(0);
            if (pressing && Time.time >= _dentPickAt) { _dentPickAt = Time.time + 0.05f; var cam = Camera.main; if (cam != null) PlaceDents(cam, single: false); }   // the hands slide along (20 Hz: each pick skins her whole body)
            // A quick poke: a short press in and out. Held: stays pressed in.
            bool tap = _dentG != null && !pressing && Time.time - _dentStart < 0.18f;
            float target = pressing || tap ? 1f : 0f;
            _dentW = Mathf.MoveTowards(_dentW, target, Time.deltaTime * (target > _dentW ? 12f : 3.5f));
            if (_dentW <= 0f && !pressing) _dentG = null;
            _dentMat.color = new Color(1f, 1f, 1f, _dentW);
            foreach (var d in _dents)
            {
                if (d.go == null) continue;
                if (_dentW <= 0f || !d.on || d.bone == null) { d.go.SetActive(false); if (_dentW <= 0f) d.on = false; continue; }
                Vector3 nrm = d.bone.TransformDirection(d.normal).normalized;
                float size = d.size * (0.85f + 0.15f * _dentW);
                d.go.transform.position = d.bone.TransformPoint(d.pos) + nrm * size * 0.02f;
                Vector3 toL = TowardLight();
                if (d.hand)
                {
                    // Shaped like the hand on screen: upright to the camera, the left one mirrored; lit from the light's side.
                    Vector3 up = Vector3.ProjectOnPlane(Camera.main != null ? Camera.main.transform.up : Vector3.up, nrm);
                    if (up.sqrMagnitude < 1e-4f) up = Vector3.ProjectOnPlane(Vector3.up, nrm);
                    d.go.transform.rotation = Quaternion.LookRotation(-nrm, up.normalized);
                    bool mirror = d == _dents[0];
                    Vector3 lp = Vector3.ProjectOnPlane(toL, nrm);
                    float ang = lp.sqrMagnitude < 1e-4f ? 90f : Mathf.Atan2(Vector3.Dot(lp, d.go.transform.up), Vector3.Dot(lp, d.go.transform.right) * (mirror ? -1f : 1f)) * Mathf.Rad2Deg;
                    if (Mathf.Abs(Mathf.DeltaAngle(ang, d.bakedAngle)) > 12f) { BakeHandDent(d, ang); }
                    d.mat.mainTexture = d.tex; if (d.mat.HasProperty("_BaseMap")) d.mat.SetTexture("_BaseMap", d.tex);
                    d.go.transform.localScale = new Vector3(mirror ? -1f : 1f, 1f, 1f) * d.size * (0.92f + 0.08f * _dentW);
                }
                else
                {
                    // the lit side of the pit toward the light
                    Vector3 up = Vector3.ProjectOnPlane(toL, nrm);
                    if (up.sqrMagnitude < 1e-4f) up = Vector3.ProjectOnPlane(Camera.main != null ? Camera.main.transform.up : Vector3.up, nrm);
                    d.go.transform.rotation = Quaternion.LookRotation(-nrm, up.normalized);
                    d.mat.mainTexture = _dentMat.mainTexture; if (d.mat.HasProperty("_BaseMap")) d.mat.SetTexture("_BaseMap", _dentMat.mainTexture);
                    d.go.transform.localScale = Vector3.one * size;
                }
                d.mat.color = new Color(1f, 1f, 1f, _dentW);
                d.go.SetActive(true);
            }
        }

        /// <summary>She holds you (any pose but free roam): the camera tricks are only for then.</summary>
        private static bool HeldBy(Giantess g) => g != null && Plugin_Active.Poses.TryGetValue(g, out Pose p) && p != Pose.Free;

        private void StartPeek(Giantess g)
        {
            if (!HeldBy(g)) return;
            // In Akipo's outfit menu: no stare, just a little sway toward the poked breast.
            bool hug = Plugin_Active.Poses.TryGetValue(g, out Pose gp) && gp == Pose.Hug;
            _peekSway = hug || (IsAkipo(g) && OutfitMenuOpen());
            _peekSwayAngle = hug ? 0.25f : 0.12f;
            _peekLeft = _chargeG != null ? _chargeLeft : _pokePart == BodyPart.BreastLeft;
            float t = Time.time - _peekAt;
            if (_peekG == g && t >= 1.5f && t <= 4.5f) _peekAt = Time.time - 1.5f;          // already looking: just stay longer
            else if (_peekG == g && t > 4.5f && t < 6.5f) _peekAt = Time.time - 1.5f * PeekWeight();   // on the way back: turn back from here
            else if (!(_peekG == g && t >= 0f && t < 1.5f)) _peekAt = Time.time;
            _peekG = g;
        }

        /// <summary>0..1: slowly in (1.5 s), a few seconds there (3 s), slowly back (2 s).</summary>
        private float PeekWeight()
        {
            // Winding up another poke on her chest: the view stays down there.
            if (_chargeG != null && _chargeG == _peekG && !_chargeButt) { float h = Time.time - _peekAt; if (h >= 1.5f && h <= 4.5f) _peekAt = Time.time - 1.5f; }
            float t = Time.time - _peekAt;
            if (t < 0f || t > 6.5f) return 0f;
            if (!HeldBy(_peekG)) { _peekAt = -100f; return 0f; }   // she put you down: no more glance
            float k = t < 1.5f ? t / 1.5f : t < 4.5f ? 1f : 1f - (t - 4.5f) / 2f;
            return Mathf.SmoothStep(0f, 1f, k);
        }

        private bool Cleavage(Giantess g, out Vector3 p)
        {
            p = default;
            try
            {
                var o = g?.variation?.currentOutfitVariation;
                if (o == null || o.Breast_L == null || o.Breast_R == null) return false;
                p = (BreastPos(o.Breast_L) + BreastPos(o.Breast_R)) * 0.5f;
                return true;
            }
            catch { return false; }
        }

        /// <summary>Where the view actually looks this frame (turned toward her mouth or cleavage), if it is turned.</summary>
        private const float HugMouthAimDown = 14f, HugMouthAimLeft = 5f;

        private bool ViewTurn(Camera c, out Quaternion rot)
        {
            // The glances stack (so one can take over from another without a jump); the mouth zoom goes last.
            rot = c.transform.rotation;
            bool turned = false;
            Vector3 eye = c.transform.position, up = c.transform.up;
            void Toward(ref Quaternion r, Vector3 target, float w)
            {
                Vector3 to = target - eye;
                if (w <= 0f || to.sqrMagnitude < 1e-6f) return;
                r = Quaternion.Slerp(r, Quaternion.LookRotation(to.normalized, up), w);
                turned = true;
            }
            float peek = PeekWeight();
            if (peek > 0f && _peekSway) { if (PokedBreast(_peekG, true, out var bl) && PokedBreast(_peekG, false, out var br)) Toward(ref rot, Vector3.Lerp(br, bl, _swaySide), _peekSwayAngle * peek); }
            else if (peek > 0f && Cleavage(_peekG, out var cp))
            {
                bool red = _peekG.dialogue != null && _peekG.dialogue.character == CharacterType.RedTwin;
                Toward(ref rot, cp, (IsAkipo(_peekG) ? PeekAngle : red ? PeekAngleRed : PeekAngleBlue) * peek);   // the Twins: their face stays in view
                // The Twins: and a little sway toward the breast you poked.
                if (!IsAkipo(_peekG) && PokedBreast(_peekG, true, out var tl) && PokedBreast(_peekG, false, out var tr))
                    Toward(ref rot, Vector3.Lerp(tr, tl, _swaySide), TwinSwayAngle * peek);
            }
            if (_footLook > 0f && _footLookG != null && ToesPos(_footLookG, true, out var toesL) && ToesPos(_footLookG, false, out var toesR))
            {
                Toward(ref rot, Vector3.Lerp(toesR, toesL, _footSide), FootLookAngle * Mathf.SmoothStep(0f, 1f, _footLook));
                // …and a little sway after your hand, toward the toes you are rubbing.
                if (_footSwayDir.sqrMagnitude > 0.5f) Toward(ref rot, eye + _footSwayDir, FootSwayAngle * Mathf.SmoothStep(0f, 1f, _footLook));
            }
            if (_patLook > 0f && _patAngle > 0f && _patLookG != null && HeadTop(_patLookG, out var top)) Toward(ref rot, top, _patAngle * Mathf.SmoothStep(0f, 1f, _patLook));
            if (_zoom > 0f && _mouthG != null && MeshPick.MouthPoint(_mouthG, out var mouthP))
            {
                Toward(ref rot, mouthP, ZoomEase(_zoom));
                // In a hug her face is tipped right over you: the aim lands too high, nudge it down.
                if (IsAkipo(_mouthG) && Plugin_Active.Poses.TryGetValue(_mouthG, out Pose mp) && mp == Pose.Hug)
                    rot = rot * Quaternion.AngleAxis(-HugMouthAimLeft * ZoomEase(_zoom), Vector3.up) * Quaternion.AngleAxis(HugMouthAimDown * ZoomEase(_zoom), Vector3.right);
            }
            if (KissView(ref rot)) turned = true;
            if (ListenView(ref rot)) turned = true;
            if (NestView(ref rot)) turned = true;
            if (BedView(ref rot)) turned = true;
            if (CamJolt(out var jq)) { rot = rot * jq; turned = true; }
            return turned;
        }

        /// <summary>The mouse ray through the view as it is shown (so you can keep poking while it is turned).</summary>
        private Ray ViewRay(Camera cam, Vector3 mouse)
        {
            if (cam != Camera.main || !(ViewTurn(cam, out var rot) | BedSitPos(cam, out var sit))) return cam.ScreenPointToRay(mouse);
            var saved = cam.transform.rotation; var savedP = cam.transform.position;
            bool moved = NestPos(cam, out var np); if (!moved && _bseW > 0f) { moved = true; np = sit; }
            cam.transform.rotation = rot; if (moved) cam.transform.position = np;
            var ray = cam.ScreenPointToRay(mouse);
            cam.transform.rotation = saved; cam.transform.position = savedP;
            return ray;
        }


        private void OnCamPreCull(Camera c)
        {
            if (c != Camera.main) return;
            try { LapEarMeasure(c); } catch (System.Exception e) { _lapEarAt = Time.time + 5f; Log.LogWarning("[Listen] " + e.Message); }
            bool turn = ViewTurn(c, out var rot);
            if (_slime > 0f)
            {
                // wet: the view sways a little, as if under water
                if (!turn) rot = c.transform.rotation;
                float t = Time.time;
                rot = rot * Quaternion.Euler(0.6f * _slime * Mathf.Sin(t * 1.9f), 0.5f * _slime * Mathf.Sin(t * 1.3f + 1f), 1.4f * _slime * Mathf.Sin(t * 1.1f));
                turn = true;
            }
            NestMove(c); BedMove(c);
            if (!turn) return;
            _camSavedRot = c.transform.rotation;
            _camTurned = true;
            c.transform.rotation = rot;
        }

        private void OnCamPostRender(Camera c)
        {
            if (c == Camera.main) { RestoreKnead(); BedRestore(c); NestRestore(c); }
            if (!_camTurned || c != Camera.main) return;
            c.transform.rotation = _camSavedRot;
            _camTurned = false;
        }

        private void ApplyMouthZoom()
        {
            HeadBusy = _mouthOpen || _zoom > 0f;
            if (!_camHooked)
            {
                _camHooked = true;
                // URP: the scriptable pipeline's camera events (the legacy onPreCull/onPostRender don't fire there).
                UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += OnBeginCam;
                UnityEngine.Rendering.RenderPipelineManager.endCameraRendering += OnEndCam;
                Application.onBeforeRender += OnBeforeRenderMouth;
            }
            var cam = Camera.main;
            if (cam == null) return;
            if (_fovCam != cam) { _fovCam = cam; _fovBase = cam.fieldOfView; _zoom = 0f; }
            float target = (_mouthOpen && _mouthZoom.Value) || _eating ? 1f : 0f;
            float before = _zoom;
            _zoom = Mathf.MoveTowards(_zoom, target, Time.deltaTime * (target < _zoom ? 0.6f : _eating ? 0.45f : 0.12f));   // ~8 s in (her line goes first), ~1.7 s out
            // A little zoom too while you look at her chest, or pat Akipo's head as she holds you.
            // (in a hug she is so close that the chest glance zooms out instead)
            bool hugPeek = _peekG != null && Plugin_Active.Poses.TryGetValue(_peekG, out Pose pp) && pp == Pose.Hug;
            float peekZoom = (hugPeek ? -0.20f : _peekSway ? 0f : 0.10f) * PeekWeight();
            float extra = Mathf.Max(peekZoom, 0.10f * _patZoomW * Mathf.SmoothStep(0f, 1f, _patLook));
            if (hugPeek && PeekWeight() > 0f) extra = peekZoom;   // a hug: wider view
            bool active = _zoom > 0f || before > 0f || extra != 0f || _slime > 0f;
            if (!active && !_fovActive) { _fovBase = cam.fieldOfView; return; }   // not zooming: follow the game's own FOV
            float wet = 1f + 0.035f * _slime * Mathf.Sin(Time.time * 2.4f);   // wet: the view breathes in and out a little
            cam.fieldOfView = Mathf.Max(2f, _fovBase * (1f - 0.90f * ZoomEase(_zoom)) * (1f - extra) * wet);   // all the way in (a few degrees: a zero FOV breaks the camera)
            _fovActive = active;
        }

        /// <summary>Starts gently, then glides in and settles softly at the end.</summary>
        private static float ZoomEase(float z)
        {
            z = Mathf.Clamp01(z);
            float a = Mathf.SmoothStep(0f, 1f, z), b = 1f - (1f - z) * (1f - z) * (1f - z);
            return Mathf.Lerp(a, b, z);
        }

        // Mouth held open: she turns her face to you and opens wide (the face mesh's mouth-open shape, if it has one).
        private readonly Dictionary<Giantess, (SkinnedMeshRenderer r, int idx)[]> _mouthShapes = new Dictionary<Giantess, (SkinnedMeshRenderer, int)[]>();

        // Akipo: her laugh, opened further and baring her teeth. The Twins: their "vore" mouth.
        private static bool IsAkipo(Giantess g) => g != null && g.dialogue != null && g.dialogue.character == CharacterType.Akipo;
        private static string OpenMouthExpr(Giantess g) => IsAkipo(g) ? "laugh mouth" : "vore mouth";

        private (SkinnedMeshRenderer r, int idx)[] MouthShapes(Giantess g)
        {
            bool akipo = IsAkipo(g);
            if (_mouthShapes.TryGetValue(g, out var s)) return s;
            var list = new List<(SkinnedMeshRenderer, int)>(); var names = new List<string>();
            foreach (var r in g.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var m = r.sharedMesh; if (m == null) continue;
                for (int i = 0; i < m.blendShapeCount; i++)
                {
                    string n = m.GetBlendShapeName(i), l = n.ToLowerInvariant();
                    if (akipo ? (l == "mouth laugh" || l == "mouth o" || l == "mouth e") : l == "mouth vore") { list.Add((r, i)); names.Add(r.name + ":" + n); }   // her "I could eat you" mouth
                }
            }
            if (_debug.Value)
            {
                // What else can her face do? (a tongue shape or bone, for instance)
                foreach (var r in g.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var m = r.sharedMesh; if (m == null || m.blendShapeCount == 0) continue;
                    var all = new List<string>(); for (int i = 0; i < m.blendShapeCount; i++) all.Add(m.GetBlendShapeName(i));
                    Log.LogInfo($"[Mouth] shapes on {r.name}: {string.Join(", ", all)}");
                }
                var bones = g.GetComponentsInChildren<Transform>(true).Where(t => { var l = t.name.ToLowerInvariant(); return l.Contains("tong") || l.Contains("jaw") || l.Contains("teeth") || l.Contains("mouth"); }).Select(t => t.name);
                Log.LogInfo($"[Mouth] mouth bones: {string.Join(", ", bones)}");
            }
            Log.LogInfo($"[Mouth] {g.dialogue?.character}: open shapes: {(names.Count > 0 ? string.Join(", ", names.Take(6)) : "none")}");
            return _mouthShapes[g] = list.ToArray();
        }

        private bool _mouthShapeOn;
        private float _mouthOpenedAt;
        private int _lastJoke = -1;

        // Before the "ah": a hint of what she is thinking about.
        private static readonly Dictionary<CharacterType, Lines.Line[]> MouthTeaseLines = new Dictionary<CharacterType, Lines.Line[]>
        {
            { CharacterType.Akipo, new[] {
                RL("AKIPO_DIALOGUE_LEVELSTART_MEADOW_5_2", DialogueExpression.Smug), RL("AKIPO_DIALOGUE_CRUCIBLE_NEARLYFULL_8", DialogueExpression.Smug),
                RL("AKIPO_DIALOGUE_CRUCIBLE_START_6", DialogueExpression.Smug), RL("AKIPO_DIALOGUE_CRUCIBLE_HUNGRY_1", DialogueExpression.Smug) } },
            { CharacterType.RedTwin, new[] {
                RL("REDTWIN_DIALOGUE_HOUSE_ARRIVE_REPEAT_4_3", DialogueExpression.Smug), RL("REDTWIN_DIALOGUE_HOUSE_ARRIVE_REPEAT_4_2", DialogueExpression.Smug),
                RL("REDTWIN_DIALOGUE_CRUCIBLE_START_2", DialogueExpression.Smug), RL("REDTWIN_DIALOGUE_CRUCIBLE_WALK_8_1", DialogueExpression.Smug) } },
            { CharacterType.BlueTwin, new[] {
                RL("BLUETWIN_DIALOGUE_IDLE_CRUCIBLE_HINT_3_1", DialogueExpression.Smug), RL("BLUETWIN_DIALOGUE_CRUCIBLE_START_5", DialogueExpression.Smug), RL("BLUETWIN_DIALOGUE_CRUCIBLE_HUNGRY_2_2", DialogueExpression.Smug),
                RL("BLUETWIN_DIALOGUE_ATTACK_STOMP_START_2", DialogueExpression.Smug), RL("BLUETWIN_DIALOGUE_CRUCIBLE_STARVING_4_1", DialogueExpression.Smug) } },
        };
        private int _lastTease = -1;

        private static readonly Dictionary<CharacterType, Lines.Line[]> MouthJokeLines = new Dictionary<CharacterType, Lines.Line[]>
        {
            { CharacterType.Akipo, new[] {
                RL("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_17_2", DialogueExpression.Laugh), RL("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_19_2", DialogueExpression.Laugh),
                RL("AKIPO_DIALOGUE_EVENT_PET_WHY_NICE_WARM_3", DialogueExpression.Laugh), RL("AKIPO_DIALOGUE_EVENT_MOMMOMENT_REWARD_2", DialogueExpression.Glowing) } },
            { CharacterType.RedTwin, new[] {
                RL("REDTWIN_DIALOGUE_GROW_END_28_4", DialogueExpression.Laugh), RL("REDTWIN_DIALOGUE_GREETINGS_A_2", DialogueExpression.Smug), RL("REDTWIN_DIALOGUE_GREETINGS_A_8", DialogueExpression.Smug) } },
            { CharacterType.BlueTwin, new[] { RL("BLUETWIN_DIALOGUE_TITLE_RANDOM_19_3", DialogueExpression.Embarrased), RL("BLUETWIN_DIALOGUE_QUESTION_REVIVE_A_1_7", DialogueExpression.Smug) } },
        };

        /// <summary>She held her mouth open over you a little too long… then snaps it shut and laughs it off.</summary>
        private void MouthJoke()
        {
            var g = _mouthG;
            _mouthOpen = false;
            if (g == null) return;
            try
            {
                var ex = g.expressionManager;
                ex.mouthOverride.ClearBehaviour(); ex.eyeOverride.ClearBehaviour();
                bool blue = g.dialogue != null && g.dialogue.character == CharacterType.BlueTwin;
                ex.eyeOverride.SetEvent(blue ? "embarrased eyes" : "laugh eyes");
                ex.mouthOverride.SetEvent(blue ? "embarrased mouth" : "laugh mouth");
                // The laugh face must be cleared again later: make sure she has a mood entry that does it.
                if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
                m.showing = true; m.clearAt = Time.time + _reactionSeconds.Value * 1.5f;
            }
            catch { }
            if (g.dialogue != null && MouthJokeLines.TryGetValue(g.dialogue.character, out var lines))
            {
                var dm = DialogueManager.Instance;
                if (dm != null && (_talkHidden.Value || DialogueVisible(dm)))
                {
                    int pick = UnityEngine.Random.Range(0, lines.Length);
                    if (lines.Length > 1 && pick == _lastJoke) pick = (pick + 1 + UnityEngine.Random.Range(0, lines.Length - 1)) % lines.Length;
                    _lastJoke = pick;
                    var line = lines[pick];
                    dm.InterruptCurrentDialogue();
                    dm.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, line.expression, line.key));
                    _nextTalk = Time.time + _talkCooldown.Value;
                    Log.LogInfo($"[Mouth] just kidding: {line.key}");
                    StartCoroutine(FaceAfterJoke(g));
                }
            }
        }

        private float _mouthK, _mouthReassert;
        private bool _mouthLogged;

        // Her open mouth: the laugh shape, opened further with the talking "O" (like mid-sentence).
        // "E" bares the teeth a little.
        private static float MouthWeight(string shape) => shape.EndsWith(" O", System.StringComparison.Ordinal) ? 40f : shape.EndsWith(" E", System.StringComparison.Ordinal) ? 35f : 80f;

        private void SetMouthShapes()
        {
            if (_mouthG == null || _zoom <= 0f) return;
            foreach (var (r, idx) in MouthShapes(_mouthG))
            {
                if (r == null) continue;
                float before = r.GetBlendShapeWeight(idx);
                r.SetBlendShapeWeight(idx, MouthWeight(r.sharedMesh.GetBlendShapeName(idx)) * _mouthK); _mouthShapeOn = true;
                if (!_mouthLogged && _mouthK > 0.95f && _debug.Value) { _mouthLogged = true; Log.LogInfo($"[Mouth] weight was {before:0}, set {80f * _mouthK:0}, now {r.GetBlendShapeWeight(idx):0}"); }
            }
        }

        // After every LateUpdate (the face's own animation included), just before the meshes are skinned.
        private void OnBeforeRenderMouth() { if (_baCopy != null) Safe("barrel", _dBarrel ??= BarrelPlace); if (_brews.Count > 0) Safe("brew", _dBrew ??= BrewPlace); if (TinyInArms) Safe("tinyhold", _dTinyHold ??= PlaceTiny); if (!float.IsNaN(_dpY)) Safe("dip", _dDip ??= DipPlace); if (_rpIn) Safe("tinypicked", _dTinyPicked ??= PlacePicked); if (_cuMine != null || _cuHers != null || _cuHead > 0f || _slOn) Safe("cupsat", _dCupsAt ??= PlaceCups); SetMouthShapes(); ApplyKissMouth(); ApplyKnead(); ApplySwell(); ApplyRedSwell(); ApplyHands(); long tD = Perf.Now(); if (_skinDent.Value) Dent3D.Apply(); else Dent3D.Release(); Perf.Add("dent3d", tD); UpdateMarks(); ApplySquint(); }   // marks last: after the cloth physics moved her breasts
    }
}
