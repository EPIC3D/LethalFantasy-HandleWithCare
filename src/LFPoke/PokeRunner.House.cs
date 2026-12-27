using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Akipo grown really big picks up a house: she bends down for it as she does for you, and carries it about on one open palm for a while. With you up there, you stay on the other hand
    /// as she bends, and then her palms come together: you can walk over to it, and she keeps it for as long as you stay on that palm. Without you there she closes her fist after a while, or as soon as you send her somewhere, and it crumbles to dust. What she holds is only the look of it; the house itself breaks as she takes it and grows back in its place as usual.
    /// The walk key twice on a house, or by herself now and then. Lobby only.
    /// </summary>
    public partial class PokeRunner
    {
        private const float HhFrom = 40f, HhWide = 0.12f, HhWideYou = 0.085f;   // her hip height (m) from which she does it; the most a house takes up on her palm (hip heights); beside you
        private enum Hh { Off, Grab, Hold, Crush, Away }
        private Hh _hhStep; private Giantess _hhG; private DestructibleParent _hhHouse; private GameObject _hhCopy; private bool _hhLeft, _hhTaken; private float _hhAt, _hhArm, _hhFly, _hhSize, _hhUntil, _hhNext, _hhYaw; private Vector3 _hhFrom; private Quaternion _hhRot;
        private int _paFrame = -1; private float _hhBend; private Bounds _hhBox;   // the house in its own space, before scaling
        private System.Action _dHouse, _dHousePose; private ParticleSystem _hhDust; private float _hhFist, _hhPuff; private readonly Transform[] _hhThumb = new Transform[3]; private readonly Quaternion[] _hhThumbWas = new Quaternion[3];
        private const float HhClose = 1f, HhShut = 2.6f, HhOpen = 3.4f;   // seconds: her fist closed; opening again; open

        private bool HhOn => _hhStep != Hh.Off;
        private bool HhBusy => _hhStep == Hh.Grab;
        private bool HhBig(Giantess g) => HipUnit(g) >= HhFrom && _destroyWhenGrown;

        private const float HhKeeps = 15f;   // seconds she keeps it without you beside it
        /// <summary>You stand on the palm that holds the house.</summary>
        private bool HhBeside()
        {
            if (!GpOn || _gpG != _hhG || !_gpOnHer) return false;
            bool left = _gpLeft;
            if (_ggOk && _ggBoth) { Vector3 c = _ggAt[_gpLeft ? 6 : 1]; if ((_gpWalk - new Vector2(c.x, c.z)).sqrMagnitude < _gpWalk.sqrMagnitude) left = !left; }
            return left == _hhLeft;
        }
        /// <summary>You send her somewhere: her hand is needed no more for that.</summary>
        private void HhOrdered(Giantess g) { if (_hhStep == Hh.Hold && _hhG == g && !HhBeside()) HhAway(); }

        private void HhGo(Hh s) { _hhStep = s; _hhAt = Time.time; }

        private bool HhStart(Giantess g, DestructibleParent house)
        {
            if (HhOn || g == null || house == null || !HhBig(g)) return false;
            _hhCopy = HhCopy(house, out float wide); if (_hhCopy == null) { Log.LogInfo("[House] nothing to see of " + house.name); return false; }
            _hhG = g; _hhHouse = house; _hhTaken = false; _hhArm = _hhFly = _hhFist = _hhPuff = 0f; _hhFrom = _hhCopy.transform.position; _hhRot = _hhCopy.transform.rotation; _hhYaw = Mathf.DeltaAngle(g.transform.eulerAngles.y, _hhRot.eulerAngles.y);
            bool you = GpOn && _gpG == g; _hhBox = HhBounds(_hhCopy);
            _hhSize = Mathf.Min(1f, (you ? HhWideYou : HhWide) * HipUnit(g) / Mathf.Max(0.1f, wide)); _hhCopy.SetActive(false); _hhLeft = you ? !_gpLeft : Random.value < 0.5f;
            if (!you && _paFade == null) PalmArmsRest(g.animator);
            if (g.animator.HasState(0, Animator.StringToHash("GrabPlayer"))) g.animator.CrossFadeInFixedTime("GrabPlayer", 0.3f, 0);
            HhGo(Hh.Grab); Log.LogInfo($"[House] she picks up {house.name}: {wide:0.0} m wide, on her palm {_hhSize:0.00} of that{(you ? ", with you on the other" : "")}"); return true;
        }

        /// <summary>The look of it, standing on the middle of its ground floor.</summary>
        private static GameObject HhCopy(DestructibleParent house, out float wide)
        {
            wide = 0f; var all = new HashSet<Renderer>(); var see = new List<MeshRenderer>();
            foreach (var h in house.GetComponentsInChildren<KiriHLODGroup>())
            {
                if (h.groups == null) continue;
                for (int i = 0; i < h.groups.Length; i++) if (h.groups[i].renderers != null) foreach (var r in h.groups[i].renderers) if (r != null) { all.Add(r); if (i == 0 && r is MeshRenderer m && m.gameObject.activeInHierarchy) see.Add(m); }   // (only the finest: the others are the same thing from afar)
            }
            foreach (var m in house.GetComponentsInChildren<MeshRenderer>()) if (m.enabled && !all.Contains(m)) see.Add(m);
            if (see.Count == 0)
            {   // switched off from afar, by something that isn't part of it: all but its plainer looks
                foreach (var m in house.GetComponentsInChildren<MeshRenderer>()) if (!System.Text.RegularExpressions.Regex.IsMatch(m.name, "LOD_?[1-9]", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) see.Add(m);
                Log.LogInfo($"[House] {house.name} is switched off: {see.Count} parts by name");
            }
            var parts = see.Distinct().Select(m => (m, f: m.GetComponent<MeshFilter>())).Where(p => p.f != null && p.f.sharedMesh != null && !p.m.name.StartsWith("HWC.", System.StringComparison.Ordinal) && p.m.bounds.size.magnitude > 0.7f).OrderByDescending(p => p.m.bounds.size.sqrMagnitude).Take(160).ToList();
            if (parts.Count == 0) return null;
            Bounds b = parts[0].m.bounds; foreach (var p in parts) b.Encapsulate(p.m.bounds);
            wide = Mathf.Max(b.size.x, b.size.z);
            var o = new GameObject("HWC.House"); o.transform.SetPositionAndRotation(new Vector3(b.center.x, b.min.y, b.center.z), Quaternion.Euler(0f, house.transform.eulerAngles.y, 0f));
            foreach (var (m, f) in parts)
            {
                var c = new GameObject("HWC.HousePart") { layer = m.gameObject.layer }; c.transform.SetPositionAndRotation(m.transform.position, m.transform.rotation); c.transform.localScale = m.transform.lossyScale; c.transform.SetParent(o.transform, true);
                c.AddComponent<MeshFilter>().sharedMesh = f.sharedMesh; var r = c.AddComponent<MeshRenderer>(); r.sharedMaterials = m.sharedMaterials; r.shadowCastingMode = m.shadowCastingMode;
            }
            Log.LogInfo($"[House] {house.name}: {parts.Count} parts, {b.size.x:0.0} x {b.size.y:0.0} x {b.size.z:0.0} m"); return o;
        }

        private static Bounds HhBounds(GameObject o)
        {
            Bounds b = default; bool any = false;
            foreach (var f in o.GetComponentsInChildren<MeshFilter>())
            {
                var m = f.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 p = o.transform.InverseTransformPoint(f.transform.TransformPoint(m.center + Vector3.Scale(m.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1))));
                    if (any) b.Encapsulate(p); else { b = new Bounds(p, Vector3.zero); any = true; }
                }
            }
            return b;
        }

        /// <summary>You can't walk into it. (Already in there: only out.)</summary>
        private bool HhBlocks(Vector3 from, Vector3 to, float foot)
        {
            if (!HhOn || !_hhTaken || _hhCopy == null || _hhFly < 1f) return false;
            float s = Mathf.Max(0.001f, _hhCopy.transform.localScale.x); Vector3 a = _hhCopy.transform.InverseTransformPoint(from) - _hhBox.center, b = _hhCopy.transform.InverseTransformPoint(to) - _hhBox.center;
            float Deep(Vector3 p) => Mathf.Min(_hhBox.extents.x + foot / s - Mathf.Abs(p.x), _hhBox.extents.z + foot / s - Mathf.Abs(p.z));
            return Deep(b) > 0f && Deep(b) > Deep(a);
        }

        private void HhTake()
        {
            var g = _hhG; _hhTaken = true; _hhFly = 0f;
            if (!(GpOn && _gpG == g))
            {   // whichever hand reached down for it
                Transform l = g.animator.GetBoneTransform(HumanBodyBones.LeftHand), r = g.animator.GetBoneTransform(HumanBodyBones.RightHand);
                if (l != null && r != null) _hhLeft = (l.position - _hhFrom).sqrMagnitude <= (r.position - _hhFrom).sqrMagnitude;
            }
            if (_hhHouse != null) { _hhHouse.undestructible = false; try { _hhHouse.Apply5Force(DestructibleUtils.DestructibleAdditionalVariables.CreateSimpleExplosion()); } catch (System.Exception e) { Log.LogWarning("[House] " + e.Message); } }
            if (_hhCopy != null) _hhCopy.SetActive(true);
            Sig("Jolt", 0.3f); Log.LogInfo($"[House] in her {(_hhLeft ? "left" : "right")} hand");
        }

        private void HhAway() { if (_hhStep == Hh.Off || _hhStep == Hh.Away || _hhStep == Hh.Crush) return; if (_hhStep == Hh.Hold && !HhBeside()) { HhCrush(); return; } if (_hhStep == Hh.Grab) HhRest(); HhGo(Hh.Away); Log.LogInfo("[House] she lets it go"); }

        /// <summary>Her hand closes round it, and it is dust.</summary>
        private void HhCrush()
        {
            var an = _hhG.animator; int b = (int)(_hhLeft ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal);
            for (int i = 0; i < 3; i++) { _hhThumb[i] = an.GetBoneTransform((HumanBodyBones)(b + i)); if (_hhThumb[i] != null) _hhThumbWas[i] = _hhThumb[i].localRotation; }
            _hhDust = MakeSparks(null, new Color(0.62f, 0.52f, 0.42f));
            if (_hhDust != null) { float u = HipUnit(_hhG); _hhDust.name = "HWC.HouseDust"; var m = _hhDust.main; m.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.6f); m.startSize = new ParticleSystem.MinMaxCurve(0.006f * u, 0.022f * u); m.startSpeed = new ParticleSystem.MinMaxCurve(0.01f * u, 0.05f * u); m.gravityModifier = 0.012f * u; m.maxParticles = 500; }
            _hhPuff = 0f; HhGo(Hh.Crush); Log.LogInfo("[House] she closes her fist on it");
        }

        /// <summary>LateUpdate, her palm posed flat: her fingers curl in, her thumb over them. 0 open, 1 a fist.</summary>
        private void HhFingers(int from, Vector3 fwd)
        {
            float k = _hhFist; Transform Of(int f, int j) => _pfT[from + 3 * f + j];
            for (int f = 0; f < 4; f++)
            {
                Vector3 Up(float deg) => fwd * Mathf.Cos(deg * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(deg * Mathf.Deg2Rad);
                Transform a = Of(f, 0), b = Of(f, 1), c = Of(f, 2); if (a == null || b == null || c == null) continue;
                Lay(a, b.position - a.position, Up(Mathf.Lerp(4f, 72f, k)), 1f); Lay(b, c.position - b.position, Up(Mathf.Lerp(12f, 165f, k)), 1f);
                if (c.childCount > 0) Lay(c, c.GetChild(0).position - c.position, Up(Mathf.Lerp(22f, 235f, k)), 1f);
            }
            if (Of(0, 0) == null || Of(3, 0) == null) return;
            Vector3 over = Vector3.ProjectOnPlane(Flat(Of(3, 0).position - Of(0, 0).position), fwd).normalized;   // from her index to her little finger
            for (int i = 0; i < 3; i++) if (_hhThumb[i] != null) _hhThumb[i].localRotation = _hhThumbWas[i];
            Vector3[] way = { fwd * 0.65f + Vector3.up * 0.65f + over * 0.1f, fwd * 0.5f + over * 0.75f + Vector3.up * 0.25f, over + fwd * 0.15f };
            for (int i = 0; i < 3; i++)
            {
                var t = _hhThumb[i]; var next = i < 2 ? _hhThumb[i + 1] : t != null && t.childCount > 0 ? t.GetChild(0) : null; if (t == null || next == null) continue;
                Lay(t, next.position - t.position, way[i].normalized, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k * 1.6f - 0.6f)));   // (the thumb last)
            }
        }

        private void HhThumbBack() { for (int i = 0; i < 3; i++) { if (_hhThumb[i] != null) _hhThumb[i].localRotation = _hhThumbWas[i]; _hhThumb[i] = null; } _hhFist = 0f; }

        private void HhRest()
        {
            if (GpOn && _gpG == _hhG && _gpStep != Gp.Up || _hhG == null || _hhG.animator == null) return;
            _hhG.animator.CrossFadeInFixedTime("Idle", 0.8f, 0); IdleAnew(_hhG);
        }

        private void HhForget() { if (!_hhTaken && _hhHouse != null) _hhHouse.undestructible = false; if (_hhCopy != null) Destroy(_hhCopy); _hhCopy = null; HhThumbBack(); if (_hhDust != null) Destroy(_hhDust.gameObject, 3f); _hhDust = null; _hhHouse = null; _hhG = null; _hhStep = Hh.Off; _hhArm = 0f; _hhNext = Time.time + 70f; }

        /// <summary>Update.</summary>
        private void UpdateHouse()
        {
            if (!HhOn) return;
            var g = _hhG; if (g == null || g.animator == null || !InLobbyNow || _hhCopy == null || g != _sgG) { bool arms = _hhArm > 0f && !GpOn && _paFade == null; HhForget(); if (arms) { _paOn = false; PalmFingersOff(); } return; }
            float t = Time.time - _hhAt; bool you = GpOn && _gpG == g;
            switch (_hhStep)
            {
                case Hh.Grab:
                {
                    var st = g.animator.GetCurrentAnimatorStateInfo(0); bool grab = st.IsName("GrabPlayer"); if (you && !_hhTaken) _hhLeft = !_gpLeft;
                    if (!_hhTaken && (grab && st.normalizedTime > 0.6f || t > 4f)) HhTake();
                    if (!_hhTaken || !(grab && st.normalizedTime > 0.9f || t > 7f)) break;
                    HhRest(); HhGo(Hh.Hold); _hhUntil = Time.time + HhKeeps;
                    SayIdle(CharacterType.Akipo, new[] { ("AKIPO_DIALOGUE_LEVELSTART_PLAINS_5_2", DialogueExpression.Smile), ("AKIPO_DIALOGUE_LEVELSTART_GENERIC_15_2", DialogueExpression.Smug) });   // But still feels a little bit… small, doesn't it? / But don't you think it could use… some redecorating?
                    break;
                }
                case Hh.Hold:
                    if (HhBeside()) _hhUntil = Time.time + HhKeeps;   // (hers to show you, while you are there)
                    else if (Time.time > _hhUntil && !IsGrowing(g)) HhAway();
                    break;
                case Hh.Crush:
                    if (_hhPuff == 0f && t > 0.5f * HhClose)
                    {
                        _hhPuff = Time.time; Sig("Jolt", 0.3f); try { g.sfxManager?.PlayGrowthImpactSmall(); } catch { }
                        if (_hhDust != null) _hhDust.Emit(90);
                        SayIdle(CharacterType.Akipo, new[] { ("AKIPO_DIALOGUE_HOUSE_ATTACK_DOOR_STOMP_5", DialogueExpression.Smug), ("AKIPO_DIALOGUE_HOUSE_ESCAPE_EARLY_2_2", DialogueExpression.Smile) });   // Squish / I hope you didn't break anything important
                    }
                    else if (_hhPuff > 0f && t < HhShut && _hhDust != null && Time.time - _hhPuff > 0.05f) { _hhPuff = Time.time; _hhDust.Emit(t < HhClose ? 10 : 4); }   // it runs out between her fingers
                    if (t > HhOpen) { HhThumbBack(); HhGo(Hh.Away); }
                    break;
                case Hh.Away: if (t > 1.3f && _hhArm <= 0f) { HhForget(); if (!GpOn && _paFade == null) { _paOn = false; PalmFingersOff(); } } break;
            }
        }

        /// <summary>LateUpdate, after your own palm: her arm under the house, and the house on it.</summary>
        private void HousePose()
        {
            if (!HhOn || _hhG == null || _hhCopy == null) return;
            var g = _hhG; float dt = Time.deltaTime, u = HipUnit(g); bool you = GpOn && _gpG == g;
            _hhArm = Mathf.MoveTowards(_hhArm, _hhStep == Hh.Hold || _hhStep == Hh.Crush ? 1f : 0f, dt / 1.1f);
            float ct = Time.time - _hhAt; _hhFist = _hhStep != Hh.Crush ? 0f : Mathf.SmoothStep(0f, 1f, ct / HhClose) * (1f - Mathf.SmoothStep(0f, 1f, (ct - HhShut) / (HhOpen - HhShut)));
            if (_hhArm > 0f && _paFrame != Time.frameCount) PalmArms(g, 0f);
            if (!_hhTaken) return;
            Transform ha = g.animator.GetBoneTransform(_hhLeft ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand), mid = g.animator.GetBoneTransform(_hhLeft ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal); if (ha == null || mid == null) return;
            Vector3 on = Vector3.Lerp(ha.position, mid.position, 0.8f) + Vector3.up * 0.018f * u; var turn = Quaternion.Euler(0f, g.transform.eulerAngles.y + _hhYaw, 0f);
            bool far = you && (on - _hhFrom).magnitude > 0.6f * u;   // (you are on the hand she reaches with: it comes to the other by itself)
            _hhFly = Mathf.MoveTowards(_hhFly, 1f, dt / (far ? 1.5f : 0.6f)); float k = Mathf.SmoothStep(0f, 1f, _hhFly);
            Vector3 at = Vector3.Lerp(_hhFrom, on, k); if (far) at += Flat(g.transform.forward).normalized * 0.35f * u * Mathf.Sin(k * Mathf.PI);   // (round before her, not through her)
            float gone = _hhStep == Hh.Away ? 1f - Mathf.SmoothStep(0f, 1f, (Time.time - _hhAt) / 0.7f) : 1f;
            if (_hhStep == Hh.Crush || _hhStep == Hh.Away && _hhPuff > 0f)
            {   // squeezed: it sinks in, crooked, and is gone before her fingers meet
                float c = _hhStep == Hh.Away ? 1f : Mathf.Clamp01(ct / (0.8f * HhClose)); if (_hhDust != null) { _hhDust.transform.position = on + Vector3.up * 0.015f * u; var sh = _hhDust.shape; sh.radius = 0.03f * u; }
                if (c >= 1f) { _hhCopy.SetActive(false); return; }
                turn *= Quaternion.Euler(14f * c * c, 25f * c * c, -10f * c * c); gone = 1f - 0.75f * c * c;
            }
            _hhCopy.transform.SetPositionAndRotation(at, Quaternion.Slerp(_hhRot, turn, k)); _hhCopy.transform.localScale = Vector3.one * Mathf.Max(0.001f, Mathf.Lerp(1f, _hhSize, k) * gone);
        }

        /// <summary>By herself: is it time for one?</summary>
        private bool HhWish(Giantess g) => !HhOn && HhBig(g) && Time.time > _hhNext && Random.value < 0.35f;
    }
}
