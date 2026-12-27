using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Lobby only (Manabound does the same in missions; each stays out of the other's scenes):
    /// - her hands and body are solid for you while you walk around her (free roam), so you don't walk through her;
    /// - her breasts hang toward the ground when she is on all fours (whatever pose brings it about): the chain below
    ///   the base turns down and stretches a little, the parting grows with the swell.
    /// </summary>
    public partial class PokeRunner
    {
        private ConfigEntry<bool> _solidBody, _hangOnAllFours, _showSolid;
        private ConfigEntry<float> _hangTilt, _hangStretch;

        private void BindSolid(ConfigFile cfg)
        {
            _solidBody = cfg.Bind("Lobby", "SolidBody", true, "In free roam her hands and body are solid: you walk around her, not through her.");
            _showSolid = cfg.Bind("Debug", "ShowSolidBody", false, "Show the solid body capsules (green, translucent) – to find what you bump into.");
            _hangOnAllFours = cfg.Bind("Lobby", "BreastsHangOnAllFours", true, "On all fours her breasts hang toward the ground like drops.");
            _hangTilt = cfg.Bind("Lobby", "HangTilt", 0.6f, "How far they turn toward the ground on all fours (0 = not, 1 = fully).");
            _hangStretch = cfg.Bind("Lobby", "HangStretch", 0.2f, "How much longer (and narrower) they get hanging (0 = off).");
        }

        private static bool InLobbyNow => SetupManager.Instance != null && SetupManager.Instance.isLobby && !SceneLoader.InSceneTransition;

        // ---------------------------------------------------------------- solid body
        private readonly Dictionary<(Giantess, int), CapsuleCollider> _solid = new Dictionary<(Giantess, int), CapsuleCollider>();

        // bone pairs and radius (fraction of hips-to-head)
        private static readonly (HumanBodyBones, HumanBodyBones, float)[] SolidParts =
        {
            (HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleDistal, 0.055f), (HumanBodyBones.RightHand, HumanBodyBones.RightMiddleDistal, 0.055f),
            (HumanBodyBones.Hips, HumanBodyBones.Neck, 0.17f), (HumanBodyBones.Head, HumanBodyBones.Head, 0.10f),
            (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, 0.08f), (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 0.08f),
            (HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, 0.06f), (HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, 0.06f),
            (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, 0.05f), (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 0.05f),
            (HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.04f), (HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 0.04f),
        };

        private float _solidOffUntil;
        private readonly List<(Giantess, int)> _solidDrop = new List<(Giantess, int)>();
        private readonly List<Collider> _solidOff = new List<Collider>();
        private void UpdateSolid()
        {
            var drop = _solidDrop; drop.Clear();
            foreach (var k in _solid.Keys) if (k.Item1 == null) drop.Add(k);
            foreach (var k in drop) { if (_solid[k] != null) Destroy(_solid[k].gameObject); _solid.Remove(k); }
            var pl = PlayerDriver.LocalPlayer;
            // never while she holds / hugs / carries you, while you climb her, or outside the lobby
            bool allowed = _solidBody.Value && InLobbyNow && pl != null && !pl.footGrabbed && Time.frameCount - Plugin_Active.HeldFrame > 3 && Time.time >= _solidOffUntil;   // (off for a moment: shot out from between her thighs)
            foreach (var g in AllGiantesses())
            {
                if (g == null || g.animator == null) continue;
                bool on = allowed && Plugin_Active.Poses.TryGetValue(g, out Pose p) && p == Pose.Free;
                var head = g.animator.GetBoneTransform(HumanBodyBones.Head); var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips);
                if (head == null || hips == null) on = false;
                float u = on ? Vector3.Distance(head.position, hips.position) : 0f;
                HeadSphere(g, _solidBody.Value && InLobbyNow && pl != null && Plugin_Active.Poses.TryGetValue(g, out Pose hp0) && hp0 == Pose.Free);   // (stays off through a touch / the kiss too)   // the game's big head sphere stands far out in front of her face: our own head capsule instead
                for (int i = 0; i < SolidParts.Length; i++)
                {
                    var (a, b, r) = SolidParts[i];
                    if (!_solid.TryGetValue((g, i), out var col) || col == null)
                    {
                        if (!on) continue;
                        var go = new GameObject("HWC.Solid." + a);
                        DontDestroyOnLoad(go);
                        go.AddComponent<Rigidbody>().isKinematic = true;
                        col = go.AddComponent<CapsuleCollider>(); col.direction = 2;
                        // a moving platform the game itself understands: standing on her (a lifted leg), you ride along
                        go.layer = 19;   // PlayerController.PHYSICS_OBJECT_LAYER
                        go.AddComponent<PhysicsObject>();
                        _solid[(g, i)] = col;
                    }
                    var ta = g.animator.GetBoneTransform(a); var tb = g.animator.GetBoneTransform(b) ?? ta;
                    col.enabled = on && ta != null && !PetArmSoft(g, a);
                    if (!col.enabled) { if (_solidViewed) { var hv = col.transform.Find("view"); if (hv != null) hv.gameObject.SetActive(false); } continue; }
                    Vector3 pa = ta.position, pb = tb.position;
                    // thighs: start a little down from the hip joint (the joint sits deep in her pelvis – the capsule's
                    // round end stuck out at her crotch)
                    if (a == HumanBodyBones.LeftUpperLeg || a == HumanBodyBones.RightUpperLeg) pa = Vector3.Lerp(pa, pb, 0.2f);
                    // you between her legs: the body capsule starts at her waist (no wall at her skirt / lap)
                    if (a == HumanBodyBones.Hips && SomeoneBetween(g)) { var sp = g.animator.GetBoneTransform(HumanBodyBones.Spine); if (sp != null) pa = Vector3.Lerp(sp.position, pb, 0.15f); }
                    if ((pb - pa).sqrMagnitude < 1e-6f) pb = pa + ta.up * 0.2f * u;   // single bone (head): a short upright capsule
                    if (a == HumanBodyBones.Hips && g == _foursG && _fbSink > 0f) { pa += Vector3.down * _fbSink; pb += Vector3.down * _fbSink; }   // her hollowed back sinks under you: you stay on it
                    float rad = r * u;
                    if (a == HumanBodyBones.Hips && InHerLap(g))
                    {   // in her lap you may snuggle right up to her belly (standing about, the capsule keeps you clear of her clothes)
                        if (_listenG == g) { col.enabled = false; _lapRadSeen = Time.time; continue; }   // (its size is kept: back to full it would throw you out of her arms)
                        if (_bsLap && _bsGame) { col.enabled = false; _lapRadSeen = Time.time; _lapFit = true; continue; }   // (waking up in her lap: you lie closer to her than it would let you)
                        rad = LapBodyRadius(g, pl, pa, pb, u, rad);
                    }
                    // her head: sized by her face, not her body – it ends well behind her lips (you can reach them)
                    if (a == HumanBodyBones.Head && MeshPick.MouthPoint(g, out var lipP))
                    {
                        Vector3 ax = (pb - pa).normalized; Vector3 off = lipP - pa; off -= Vector3.Dot(off, ax) * ax;
                        if (off.magnitude > 1e-4f) rad = Mathf.Min(rad, off.magnitude * 0.7f);
                    }
                    if (a == HumanBodyBones.Head && (g == _foursG || NiAsleep(g))) SkullSize(g, u, ref pa, ref pb, ref rad);   // down at your height you walk right into it: as big as it looks
                    col.transform.SetPositionAndRotation((pa + pb) * 0.5f, Quaternion.LookRotation(pb - pa, ta.up));
                    float hgt = Vector3.Distance(pa, pb) + 2f * rad;   // (each change rebuilds the shape: only real ones)
                    if (Mathf.Abs(col.radius - rad) > 0.002f * rad) col.radius = rad;
                    if (Mathf.Abs(col.height - hgt) > 0.002f * hgt) col.height = hgt;
                    ShowSolid(col);
                }
            }
        }

        private bool _lapFit; private float _lapRad = -1f, _lapRadWant, _lapRadAt, _lapRadSeen = -99f;

        /// <summary>In her lap: as thick as she really is right in front of you, so you can snuggle up to her belly but your eyes stay outside of it.</summary>
        private float LapBodyRadius(Giantess g, PlayerDriver pl, Vector3 pa, Vector3 pb, float u, float full)
        {
            if (_lapRad < 0f || Time.time - _lapRadSeen > 0.5f) { _lapRad = _lapRadWant = full; _lapRadAt = 0f; }   // (just climbed in: from the outside inward)
            _lapRadSeen = Time.time;
            var cam = Camera.main; var cc = pl.controller != null ? pl.controller.m_CharacterController : null;
            if (_lapFit && cc != null)
            {   // you have just sat up in her lap: it begins as thick as there is room for, not to push you out to her knees
                _lapFit = false; Vector3 me = cc.transform.TransformPoint(cc.center), ax = pb - pa, off = me - (pa + ax * Mathf.Clamp01(Vector3.Dot(me - pa, ax) / Mathf.Max(1e-6f, ax.sqrMagnitude)));
                _lapRad = _lapRadWant = Mathf.Clamp(off.magnitude - cc.radius * cc.transform.lossyScale.x - 0.02f, 0.05f * u, full); _lapRadAt = 0f;
            }
            if (cam != null && cc != null && Time.time >= _lapRadAt)
            {
                _lapRadAt = Time.time + 0.1f;
                Vector3 eye = cam.transform.position, ab = pb - pa;
                Vector3 c = pa + ab * Mathf.Clamp01(Vector3.Dot(eye - pa, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                Vector3 fwd = g.transform.forward; fwd.y = 0f; fwd.Normalize();
                Vector3 away = eye - c; away.y = 0f;
                away = away.magnitude < 0.03f * u || Vector3.Dot(away, fwd) < 0f ? fwd : away.normalized;
                MeshPick.Hit h; bool ok;
                MeshPick.SkinOnly = true;
                try { ok = MeshPick.Pick(g, new Ray(eye + away * 0.05f * u, -away), out h); } finally { MeshPick.SkinOnly = false; }
                if (ok && h.part != BodyPart.Arm)
                {
                    float skin = Vector3.Dot(h.point - c, away);
                    Vector3 mid = cc.transform.TransformPoint(cc.center) - eye; mid.y = 0f;   // your eyes may sit off your middle, whichever way you turn
                    float mine = cc.radius * cc.transform.lossyScale.x;
                    _lapRadWant = Mathf.Clamp(skin + 0.05f + mid.magnitude - mine, 0.05f * u, full);
                    if (_debug.Value && Time.time >= _lapRadLogAt) { _lapRadLogAt = Time.time + 3f; Log.LogInfo($"[Solid] lap: her skin {skin:F2} from her middle, eyes {Vector3.Dot(eye - h.point, away):F2} outside, capsule {_lapRad:F2} -> {_lapRadWant:F2} (full {full:F2})"); }
                }
            }
            _lapRad = Mathf.MoveTowards(_lapRad, _lapRadWant, Time.deltaTime * (_lapRadWant > _lapRad ? 1.5f : 0.4f));
            return _lapRad;
        }
        private float _lapRadLogAt;

        // The game's "Head Collider" (a sphere) reaches way out in front of her face – you can't get to her lips, it
        // pushes you down. In free roam in the lobby you don't collide with it (our head capsule keeps her head solid).
        private readonly Dictionary<Giantess, Collider> _headSphere = new Dictionary<Giantess, Collider>();
        private readonly Dictionary<Giantess, bool> _headSphereOff = new Dictionary<Giantess, bool>();
        private void HeadSphere(Giantess g, bool off)
        {
            Collider me = null;
            try { me = PlayerDriver.LocalPlayer?.controller?.m_CharacterController; } catch { }
            if (me == null) return;
            if (!_headSphere.TryGetValue(g, out var hc))
            {
                hc = null;
                foreach (var c in g.GetComponentsInChildren<Collider>(true)) if (c.name == "Head Collider") { hc = c; break; }
                _headSphere[g] = hc;
            }
            if (hc == null) return;
            _headSphereOff.TryGetValue(g, out var was);
            if (was == off) return;
            Physics.IgnoreCollision(me, hc, off); _headSphereOff[g] = off;
            if (_debug.Value) Log.LogInfo($"[Solid] {g.dialogue?.character}: game head sphere {(off ? "off" : "on")} for you");
        }

        // debug: see the solid capsules (translucent), to find what you bump into
        private static Material _solidViewMat; private bool _solidViewed;
        private void ShowSolid(CapsuleCollider col)
        {
            if (!_showSolid.Value && !_solidViewed) return;
            _solidViewed = true;
            var t = col.transform.Find("view");
            if (!_showSolid.Value) { if (t != null) t.gameObject.SetActive(false); return; }
            if (t == null)
            {
                var v = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Destroy(v.GetComponent<Collider>());
                v.name = "view"; v.transform.SetParent(col.transform, false);
                v.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // the primitive is upright (Y); our capsules run along Z
                if (_solidViewMat == null) { _solidViewMat = new Material(Shader.Find("Sprites/Default")); _solidViewMat.color = new Color(0.2f, 1f, 0.4f, 0.25f); }
                v.GetComponent<Renderer>().sharedMaterial = _solidViewMat;
                v.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                t = v.transform;
            }
            t.gameObject.SetActive(col.enabled);
            // primitive capsule: 1 wide, 2 tall
            t.localScale = new Vector3(col.radius * 2f, col.height * 0.5f, col.radius * 2f);
        }

        // ---------------------------------------------------------------- breasts hanging on all fours
        private readonly Dictionary<MagicaCloth2.MagicaCloth, float> _hang = new Dictionary<MagicaCloth2.MagicaCloth, float>();
        private readonly Dictionary<MagicaCloth2.MagicaCloth, (float still, Vector3 axis)> _hangPose = new Dictionary<MagicaCloth2.MagicaCloth, (float, Vector3)>();
        private readonly Dictionary<Transform, Vector3> _hangScale = new Dictionary<Transform, Vector3>();

        /// <summary>The second bone of the chain turns (the base, modelled for standing, stays put); the root if the chain is short.</summary>
        private static Transform HangPivot(Transform root) => root.childCount > 0 && root.GetChild(0).childCount > 0 ? root.GetChild(0) : root;

        /// <summary>Before the hands pick (LateUpdate start): they hang already when your hands look for her skin.</summary>
        private void ApplyHang()
        {
            bool lobby = InLobbyNow;
            foreach (var g in AllGiantesses())
            {
                var o = g != null ? g.variation?.currentOutfitVariation : null;
                if (o == null) continue;
                foreach (var c in new[] { o.Breast_L, o.Breast_R })
                {
                    if (c == null) continue;
                    var root = BreastRoot(c);
                    if (root == null) continue;
                    var pivot = HangPivot(root);
                    if (pivot.childCount == 0) continue;
                    // on all fours = the breast itself points at the ground (as animated), and holds still a moment –
                    // not while she kneels down or gets up
                    var axis = (pivot.GetChild(0).position - pivot.position).normalized;
                    _hangPose.TryGetValue(c, out var hp);
                    float turn = hp.axis == Vector3.zero || Time.deltaTime <= 0f ? 999f : Vector3.Angle(axis, hp.axis) / Time.deltaTime;
                    bool down = Vector3.Dot(axis, Vector3.down) > 0.55f && turn < 25f;
                    _hangPose[c] = (down ? hp.still + Time.deltaTime : 0f, axis);
                    bool on = lobby && _hangOnAllFours.Value && _hangTilt.Value > 0f && _hangPose[c].still > 0.5f;
                    _hang.TryGetValue(c, out float t);
                    t = Mathf.MoveTowards(t, on ? 1f : 0f, Time.deltaTime * (on ? 0.7f : 3f));   // in slowly, out fast
                    _hang[c] = t;
                    if (t <= 0f)
                    {
                        if (_hangScale.TryGetValue(pivot, out var bs)) { pivot.localScale = bs; _hangScale.Remove(pivot); }
                        continue;
                    }
                    float k = Mathf.SmoothStep(0f, 1f, t) * Mathf.Clamp01(_hangTilt.Value);
                    // their parting grows with the swell (none at normal size)
                    float swellPart = g == _swellG ? Mathf.Clamp01(_sizePublished / SwellCap) : 0f;
                    var right = g.transform.right;
                    float side = Vector3.Dot(axis, right);
                    var want = (Vector3.ProjectOnPlane(Vector3.down, right) + right * side * 0.7f).normalized;   // no sideways swing out of the neckline
                    pivot.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(axis, want), k) * pivot.rotation;
                    // the drop shape: longer toward the tip, narrower across only as much as they swell
                    if (!_hangScale.TryGetValue(pivot, out var b0)) _hangScale[pivot] = b0 = pivot.localScale;
                    float st = Mathf.SmoothStep(0f, 1f, t) * Mathf.Max(0f, _hangStretch.Value);
                    var lp = pivot.GetChild(0).localPosition;
                    var ax = new Vector3(Mathf.Abs(lp.x), Mathf.Abs(lp.y), Mathf.Abs(lp.z));
                    int main = ax.x >= ax.y && ax.x >= ax.z ? 0 : ax.y >= ax.z ? 1 : 2;
                    var sc = b0;
                    for (int i = 0; i < 3; i++) sc[i] *= i == main ? 1f + st : 1f - 0.6f * st * swellPart;
                    pivot.localScale = sc;
                }
            }
        }
    }
}

namespace LFPoke
{
    public partial class PokeRunner
    {
        // ---------------------------------------------------------------- debug: what is under your hand
        private MeshPick.Hit _touchHit;
        private Giantess _touchG;
        private float _touchAt = -99f;

        private void NoteTouch(Giantess g, MeshPick.Hit h) { if (!_debug.Value) return; _touchG = g; _touchHit = h; _touchAt = Time.time; }

        /// <summary>Debug mode: next to the cursor, the mesh / bone / part your hand is on (the last pick, for 1 s).</summary>
        private void DrawTouchDebug()
        {
            if (!_debug.Value || _touchG == null || Time.time - _touchAt > 1f) return;
            Vector2 m = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
            string part = _touchHit.part == BodyPart.Tummy && !IsTummy(_touchG, _touchHit.point) ? "Back / side" : _touchHit.part.ToString();
            string txt = $"{part}  |  {_touchHit.renderer}  |  {_touchHit.bone}" + (_strokeG != null ? (_strokeFace ? (_onEar ? "  [face stroke: ear]" : "  [face stroke]") : _strokeFoot ? "  [foot stroke]" : "  [head stroke]") : "");
            var r = new Rect(m.x + 24f, Screen.height - m.y + 8f, 700f, 24f);
            GUI.color = new Color(0f, 0f, 0f, 0.7f); GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), txt);
            GUI.color = Color.yellow; GUI.Label(r, txt);
            GUI.color = Color.white;
        }
    }
}

namespace LFPoke
{
    public partial class PokeRunner
    {
        // ---------------------------------------------------------------- her hat makes way for a headpat
        private Giantess _hatG;
        private Transform _hatBone;
        private Renderer _hatR;
        private readonly System.Collections.Generic.List<Renderer> _hatRs = new System.Collections.Generic.List<Renderer>();
        private ParticleSystem _hatSparks;
        private float _hatBackAt, _hatFlickAt = -1f;
        private bool _hatAway, _hatShown = true;
        private const float HatBackSeconds = 30f, HatFlicker = 1.0f;
        private float _hatCharge;
        private Vector3 _hatBase = Vector3.one;

        private static bool IsHat(MeshPick.Hit h) { var n = (h.renderer ?? "").ToLowerInvariant(); return n.StartsWith("hat", System.StringComparison.Ordinal) || n.Contains(" hat") || (h.bone ?? "").StartsWith("Hat", System.StringComparison.Ordinal); }

        /// <summary>A click on her hat: it charges with magic (a glitter that grows); the second click and it vanishes.</summary>
        private void HatClick(Giantess g)
        {
            if (_hatAway && _hatG == g) return;
            if (_hatG != g) { RestoreHat(); _hatCharge = 0f; _hatG = g; _hatBone = HatBone(g); if (_hatBone != null) _hatBase = _hatBone.localScale; FindHatRenderer(); if (_hatR == null) { _hatG = null; return; } }
            _hatCharge = Mathf.Min(1.05f, _hatCharge + 0.55f);
            HatSparkle(Mathf.RoundToInt(10 + 30 * _hatCharge), 0.5f);
            PlayGameSoundPitch(SoundType.ItemBlessGrab, 0.6f + 0.5f * _hatCharge, 0.95f + 0.4f * _hatCharge);
            if (_debug.Value) Log.LogInfo($"[Hat] charge {_hatCharge:P0}");
        }

        /// <summary>Her hat goes away by itself (it would be in the way, e.g. while you bounce on her chest) – and stays
        /// away as long as this keeps being called, then 30 s more.</summary>
        private void HatAwayNow(Giantess g)
        {
            if (g == null) return;
            if (_hatG != g) { RestoreHat(); _hatCharge = 0f; _hatG = g; _hatBone = HatBone(g); if (_hatBone != null) _hatBase = _hatBone.localScale; FindHatRenderer(); if (_hatR == null) { _hatG = null; return; } }
            if (_hatAway) _hatBackAt = Mathf.Max(_hatBackAt, Time.time + HatBackSeconds);
            else _hatCharge = 1f;   // (UpdateHat sends it away)
        }

        /// <summary>Her hat is on (shown): a pat on it doesn't reach her head.</summary>
        private bool HatBlocks(Giantess g, MeshPick.Hit h) => IsHat(h) && !(_hatG == g && _hatAway);

        // a decoration skinned to her head (not the hat bone) but sitting on the hat: by name, size and place
        private bool HatDecoOnHead(Renderer r)
        {
            var n = r.name.ToLowerInvariant();
            if (n.Contains("hair") || n.Contains("face") || n.Contains("eye") || n.Contains("ear") || n.Contains("brow") || n.Contains("lash") || n.Contains("teeth") || n.Contains("tongue")) return false;
            var head = _hatG.animator != null ? _hatG.animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head == null) return false;
            if (r is SkinnedMeshRenderer sm)
            {
                if (sm.bones == null || sm.bones.Length == 0) return false;
                foreach (var b in sm.bones) if (b != null && !b.IsChildOf(head)) return false;   // only the head (and what hangs off it)
            }
            else if (!r.transform.IsChildOf(head)) return false;
            if (r.bounds.size.magnitude > _hatR.bounds.size.magnitude * 1.2f) return false;
            var hb = _hatR.bounds; hb.Expand(hb.size.magnitude * 0.2f);
            return hb.Contains(r.bounds.center) && r.bounds.center.y > head.position.y;   // up on the hat, above her head
        }

        private static bool OnHatBoneOnly(Renderer r, Transform hat)
        {
            if (r is SkinnedMeshRenderer sm)
            {
                var bones = sm.bones; if (bones == null || bones.Length == 0) return sm.rootBone != null && sm.rootBone.IsChildOf(hat);
                int used = 0;
                foreach (var b in bones) { if (b == null) continue; if (!b.IsChildOf(hat)) return false; used++; }
                return used > 0;
            }
            return r.transform.IsChildOf(hat);
        }

        private void FindHatRenderer()
        {
            _hatR = null; _hatRs.Clear();
            if (_hatG == null) return;
            foreach (var r in _hatG.GetComponentsInChildren<Renderer>(false))
            {
                var n = r.name.ToLowerInvariant();
                if (r is ParticleSystemRenderer) continue;
                if (!(n.StartsWith("hat", System.StringComparison.Ordinal) || n.Contains(" hat"))) continue;   // by name only (the body is skinned to the hat bone too)
                _hatRs.Add(r); if (_hatR == null) _hatR = r;
            }
            // her hat's own decorations (bow, flower…) go with it: only pieces that move with the hat bone alone –
            // the bows and trims elsewhere on her body ride other bones and stay
            if (_hatR != null && _hatBone != null)
                foreach (var r in _hatG.GetComponentsInChildren<Renderer>(false))
                {
                    if (r is ParticleSystemRenderer || _hatRs.Contains(r)) continue;
                    if (OnHatBoneOnly(r, _hatBone) || HatDecoOnHead(r)) _hatRs.Add(r);
                }
            Log.LogInfo("[Hat] renderers: " + string.Join(", ", _hatRs.ConvertAll(x => x.name)));
            if (_debug.Value) foreach (var r in _hatG.GetComponentsInChildren<Renderer>(false)) Log.LogInfo($"[Hat]   all: {r.name} size {r.bounds.size.magnitude:0.00}");
            var hd = _hatG.animator != null ? _hatG.animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (_hatR != null) { _hatSize = _hatR.bounds.extents.magnitude; _hatAt = hd != null ? hd.InverseTransformPoint(_hatR.bounds.center) : Vector3.zero; }
        }

        private static Transform HatBone(Giantess g)
        {
            foreach (var t in g.GetComponentsInChildren<Transform>(false))
                if (t.name.StartsWith("Hat Root", System.StringComparison.OrdinalIgnoreCase)) return t;
            return null;
        }

        private void ShowHat(bool on)
        {
            _hatShown = on;
            foreach (var r in _hatRs) if (r != null) { r.enabled = on; r.forceRenderingOff = !on; }   // every frame: the outfit code may switch it back   // off: not drawn and not picked (the outfit itself is untouched)
        }

        /// <summary>
        /// A charged hat blinks out in a flicker of magic (out of your hand's way – the outfit itself is not changed, so she
        /// still wears it in a mission). It stays away while you pat her or she holds you, and flickers back 30 s later.
        /// </summary>
        private void UpdateHat()
        {
            _hatCharge = Mathf.MoveTowards(_hatCharge, 0f, Time.deltaTime * 0.12f);
            if (_hatG == null) return;
            if (_hatRs.Count == 0 || !InLobbyNow) { RestoreHat(); return; }   // out of the lobby: her hat is back on, as she wears it
            if (!_hatAway && _hatFlickAt < 0f && _hatCharge <= 0f) { RestoreHat(); return; }   // the charge faded: let go of her hat
            bool pat = _strokeG == _hatG && !_strokeFace && !_strokeFoot;
            bool held = Time.frameCount - Plugin_Active.HeldFrame <= 3 && Plugin_Active.Poses.TryGetValue(_hatG, out Pose hp) && hp != Pose.Free;
            if (_hatAway && (pat || held)) _hatBackAt = Time.time + HatBackSeconds;   // gone: stays gone while you pat / she holds you
            if (!_hatAway && _hatCharge >= 0.99f) { _hatBackAt = Time.time + HatBackSeconds; _hatCharge = 0f; }
            bool away = Time.time < _hatBackAt;
            if (away != _hatAway)
            {
                _hatAway = away; _hatFlickAt = Time.time;
                HatMagic();   // a puff of magic as it goes and as it comes back
                PlayGameSoundPitch(away ? SoundType.EnchantmentFinalCall : SoundType.GameplayEnchantmentCollect, 1f, away ? 1.2f : 0.95f);
                Log.LogInfo($"[Hat] {_hatG.dialogue?.character}: hat {(away ? "vanishes for the headpat" : "is back")}");
            }
            // the body's magic glow, on the hat only: it builds with the charge, flares as it goes, fades as it comes back
            float glow;
            if (_hatFlickAt < 0f) { ShowHat(!away); glow = away ? 0f : 0.5f * _hatCharge; }
            else
            {
                float t = (Time.time - _hatFlickAt) / HatFlicker;
                if (t >= 1f) { _hatFlickAt = -1f; HatGlow(0f); if (_hatBone != null) _hatBone.localScale = _hatBase; ShowHat(!away); if (!away) RestoreHat(); return; }
                ShowHat(true);
                glow = away ? Mathf.Lerp(0.6f, 1f, t) : 1f - t;
                if (_hatBone != null) _hatBone.localScale = _hatBase * Mathf.Max(0.0001f, Mathf.SmoothStep(0f, 1f, away ? 1f - t : t));   // shrinks away / grows back
                if (Random.value < 0.3f) HatSparkle(4, 0.8f);
            }
            HatGlow(glow);
        }

        // a property block, not r.materials: no material copies (the hat keeps sharing the game's own growth glow), no
        // per-frame allocations; cleared at 0 so the game's material values show again
        private MaterialPropertyBlock _hatMpb;
        private float _hatGlowNow = -1f;
        private void HatGlow(float v)
        {
            if (Mathf.Abs(v - _hatGlowNow) < 0.002f) return;
            _hatGlowNow = v;
            try
            {
                if (_hatMpb == null) _hatMpb = new MaterialPropertyBlock();
                if (v <= 0.001f) { foreach (var r in _hatRs) if (r != null) r.SetPropertyBlock(null); return; }
                var c = _hatG.dialogue != null && _hatG.dialogue.character == CharacterType.RedTwin ? new Color(1f, 0.25f, 0.3f)
                      : _hatG.dialogue != null && _hatG.dialogue.character == CharacterType.BlueTwin ? new Color(0.35f, 0.65f, 1f) : new Color(1f, 0.85f, 0.4f);
                var fa = _hatG.fresnelAnimation;
                float power = Mathf.Lerp(10f, fa != null ? fa.manaOrbPower : 1.5f, v);
                Color col = Color.Lerp(Color.black, c * 1.8f, v);
                foreach (var r in _hatRs)
                {
                    if (r == null) continue;
                    r.GetPropertyBlock(_hatMpb);
                    var m = r.sharedMaterial;
                    if (m != null && m.HasProperty("_GrowthFresnelPower")) { _hatMpb.SetFloat("_GrowthFresnelPower", power); _hatMpb.SetColor("_GrowthFresnelColor", col); }
                    else _hatMpb.SetColor("_EmissionColor", col);
                    r.SetPropertyBlock(_hatMpb);
                }
            }
            catch { }
        }

        private void HatMagic()
        {
            try
            {
                if (_hatR == null || _hatG == null) return;
                var c = _hatG.dialogue != null && _hatG.dialogue.character == CharacterType.RedTwin ? new Color(1f, 0.25f, 0.3f)
                      : _hatG.dialogue != null && _hatG.dialogue.character == CharacterType.BlueTwin ? new Color(0.35f, 0.65f, 1f) : new Color(1f, 0.85f, 0.4f);
                if (_hatSparks == null) { _hatSparks = MakeSparks(null, c); if (_hatSparks != null) DontDestroyOnLoad(_hatSparks.gameObject); }
                if (_hatSparks == null) return;
                var main = _hatSparks.main;
                main.startColor = new ParticleSystem.MinMaxGradient(Color.Lerp(c, Color.white, 0.5f), c);
                float sz = _hatSize > 0f ? _hatSize : 0.1f;
                main.startSize = new ParticleSystem.MinMaxCurve(sz * 0.08f, sz * 0.2f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(sz * 0.3f, sz * 1.2f);
                var shape = _hatSparks.shape; shape.radius = sz * 0.7f;
                var head = _hatG.animator != null ? _hatG.animator.GetBoneTransform(HumanBodyBones.Head) : null;
                _hatSparks.transform.position = head != null ? head.TransformPoint(_hatAt) : _hatR.bounds.center;   // where the hat (was / will be)
                var em = _hatSparks.emission; em.rateOverTime = 0f;
                _hatSparks.Emit(70);
            }
            catch (System.Exception e) { Log.LogWarning("[Hat] magic: " + e.Message); }
        }

        /// <summary>A smaller glitter at the hat (charging).</summary>
        private void HatSparkle(int n, float spread)
        {
            try
            {
                if (_hatSparks == null) { var c0 = new Color(1f, 0.85f, 0.4f); _hatSparks = MakeSparks(null, c0); if (_hatSparks != null) DontDestroyOnLoad(_hatSparks.gameObject); }
                if (_hatSparks == null || _hatG == null) return;
                var c = _hatG.dialogue != null && _hatG.dialogue.character == CharacterType.RedTwin ? new Color(1f, 0.25f, 0.3f)
                      : _hatG.dialogue != null && _hatG.dialogue.character == CharacterType.BlueTwin ? new Color(0.35f, 0.65f, 1f) : new Color(1f, 0.85f, 0.4f);
                var main = _hatSparks.main;
                main.startColor = new ParticleSystem.MinMaxGradient(Color.Lerp(c, Color.white, 0.5f), c);
                float sz = _hatSize > 0f ? _hatSize : 0.1f;
                main.startSize = new ParticleSystem.MinMaxCurve(sz * 0.06f, sz * 0.15f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(sz * 0.1f * spread, sz * 0.6f * spread);
                var shape = _hatSparks.shape; shape.radius = sz * 0.8f;
                var head = _hatG.animator != null ? _hatG.animator.GetBoneTransform(HumanBodyBones.Head) : null;
                _hatSparks.transform.position = head != null ? head.TransformPoint(_hatAt) : _hatR.bounds.center;
                var em = _hatSparks.emission; em.rateOverTime = 0f;
                _hatSparks.Emit(n);
            }
            catch (System.Exception e) { Log.LogWarning("[Hat] magic: " + e.Message); }
        }
        private float _hatSize;
        private Vector3 _hatAt;

        private void RestoreHat()
        {
            if (_hatRs.Count > 0) HatGlow(0f);
            _hatGlowNow = -1f; _hatCharge = 0f;
            ShowHat(true);
            if (_hatBone != null) _hatBone.localScale = _hatBase;
            _hatG = null; _hatBone = null; _hatR = null; _hatRs.Clear(); _hatAway = false; _hatFlickAt = -1f; _hatBackAt = 0f;
        }

        // ---------------------------------------------------------------- a tap on her earring: a tiny tinkle and a glint
        private ParticleSystem _earSparks;
        private float _earringAt;
        private static bool IsEarring(MeshPick.Hit h) { var n = (h.renderer ?? "").ToLowerInvariant(); return n.Contains("earing") || n.Contains("earring"); }

        private void EarringClick(Giantess g, MeshPick.Hit h)
        {
            if (Time.time - _earringAt < 0.15f) return;
            _earringAt = Time.time;
            PlayKeyJingle(Random.Range(1.05f, 1.25f));
            try
            {
                if (_earSparks == null) { _earSparks = MakeSparks(null, Color.white); if (_earSparks != null) DontDestroyOnLoad(_earSparks.gameObject); }
                if (_earSparks == null) return;
                var main = _earSparks.main;
                main.startColor = new ParticleSystem.MinMaxGradient(Color.white, new Color(1f, 0.9f, 0.6f));
                float sz = 0.05f;
                try { var hd = g.animator.GetBoneTransform(HumanBodyBones.Head); sz = hd.lossyScale.x * 0.12f; } catch { }
                main.startSize = new ParticleSystem.MinMaxCurve(sz * 0.5f, sz * 1.3f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(sz * 0.5f, sz * 2f);
                var shape = _earSparks.shape; shape.radius = sz * 0.3f;
                _earSparks.transform.position = h.point + h.normal * sz * 0.3f;
                var em = _earSparks.emission; em.rateOverTime = 0f;
                _earSparks.Emit(16);
            }
            catch (System.Exception e) { Log.LogWarning("[Earring] " + e.Message); }
        }

        // the shrink house key's pick-up jingle (from the key prefab, when the game has it loaded); else the item collect sound
        private AudioClip _keyClip; private SoundType _keyType; private float _keyLookAt;
        private void PlayKeyJingle(float pitch)
        {
            if (_keyClip == null && Time.time >= _keyLookAt)   // not found yet: look again (it loads with a mission's shrink house)
            {
                _keyLookAt = Time.time + 5f;
                try
                {
                    foreach (var k in Resources.FindObjectsOfTypeAll<ShrinkKey>())
                    {
                        var ar = k != null ? k.collectAudioRandomizer : null;
                        if (ar == null) continue;
                        _keyClip = ar.soundClip != null ? ar.soundClip : ar.audioSource != null ? ar.audioSource.clip : null;
                        _keyType = ar.soundType;
                        if (_keyClip != null || _keyType != SoundType.None) break;
                    }
                }
                catch { }
                Log.LogInfo($"[Earring] key sound: {(_keyClip != null ? _keyClip.name : _keyType.ToString())}");
            }
            if (_keyClip != null)
            {
                if (_magicAudio == null) { _magicAudio = gameObject.AddComponent<AudioSource>(); _magicAudio.playOnAwake = false; _magicAudio.spatialBlend = 0f; }
                _magicAudio.pitch = pitch;
                _magicAudio.PlayOneShot(_keyClip, _touchVolume.Value * 0.2f * 0.8f);
            }
            else PlayGameSoundPitch(_keyType != SoundType.None ? _keyType : SoundType.GameplayItemCollect, 0.8f, pitch);
        }
    }
}
