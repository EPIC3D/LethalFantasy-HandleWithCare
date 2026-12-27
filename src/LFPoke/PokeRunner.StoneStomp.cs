using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Akipo grown by the stone: the walk key sends her where you look. At a house, she goes there and stomps it, as she does with a shrink house in a mission;
    /// at the ground, she just goes there; at the sky, she stays. Meanwhile no walks of her own. The twins near her get a shield bubble (only for show). Lobby only.
    /// </summary>
    public partial class PokeRunner
    {
        private bool _shOn; private DestructibleParent _shHouse; private Vector3 _shAt; private float _shR, _shNext; private int _shFails; private LobbyWalk.Order _shOrder; private GameObject _shMark; private Material _shMat;

        /// <summary>The walk key while she is grown by the stone: true = it is ours.</summary>
        private bool StoneKey()
        {
            var g = _sgG; if (g is null || g == null || !IsGrown(g)) return false;
            if (!Input.GetKeyDown(_walkKey.Value) || InputTaken || GpOn && _gpStep != Gp.Up) return true;
            var sel = UnityEngine.EventSystems.EventSystem.current != null ? UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject : null;
            if (sel != null) foreach (var c in sel.GetComponents<Component>()) if (c != null && c.GetType().Name.Contains("InputField")) return true;   // typing
            if (!(_utG is null)) return true;   // on your way up already
            if (StoneUpCan()) { CallWhistle(); StoneUpAsk(); return true; }
            if (!_walkOn.Value || _sgEnd || !GpOn && !PetYouFree(PlayerDriver.LocalPlayer)) return true;
            if (!StompAim(g, out var house, out var at, out float r))
            {
                if (_shOn) { Log.LogInfo("[Stone] never mind: she stays"); StompForget(); if (Walking(g)) ((LobbyWalk)g.aiLogic.currentBehaviour).Halt(); }
                return true;
            }
            bool twice = house != null && _shOn && _shHouse == house && Time.unscaledTime - _shTap < 0.6f; _shTap = Time.unscaledTime;   // twice: pick it up
            if (twice && !HhBig(g)) { Log.LogInfo("[House] she isn't big enough for that yet"); return true; }
            if (!GpOn) CallWhistle(); WalkNo(g, null);   // (a nod)
            StompOrder(g, house, at, r, pick: twice); return true;
        }

        private bool _shPick; private float _shTap = -9f;
        private void StompOrder(Giantess g, DestructibleParent house, Vector3 at, float r, bool pick = false, bool mark = true)
        {
            StompForget(); HhOrdered(g);
            _shPick = pick; _shOn = true; _shHouse = house; _shAt = at; _shR = r; _shFails = 0; _shNext = 0f; _shOrder = null;
            if (house != null && !house.undestructible) { house.undestructible = true; _shHolds = true; }   // it waits for her foot
            if (mark) StompMark();
            if (Walking(g)) ((LobbyWalk)g.aiLogic.currentBehaviour).Halt();
            Log.LogInfo($"[Stone] {(mark ? "you send her" : "she goes")} {(house != null ? (pick ? "to pick up " : "to stomp ") + house.name : "there")}, {Flat(at - g.GetPosition()).magnitude:0} m away");
        }

        /// <summary>Some house near her that her foot can reach.</summary>
        private bool StompSome(Giantess g, bool pick = false)
        {
            float u = HipUnit(g); var seen = new HashSet<DestructibleParent>(); int n = Physics.OverlapSphereNonAlloc(g.GetPosition(), Mathf.Clamp(3f * u, 40f, 150f), SrHits, ~0, QueryTriggerInteraction.Ignore);
            DestructibleParent best = null; Bounds bb = default; float score = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var d = SrHits[i].GetComponentInParent<DestructibleParent>(); if (d == null || d.undestructible || !seen.Add(d) || !StompBounds(d, out var b)) continue;
                float s = Flat(b.center - g.GetPosition()).magnitude * Random.Range(0.6f, 1.4f); if (s < score) { score = s; best = d; bb = b; }
            }
            if (best == null) return false;
            StompOrder(g, best, new Vector3(bb.center.x, AttachToGroundBase.GetGroundPosition(bb.center).y, bb.center.z), Mathf.Max(bb.extents.x, bb.extents.z), pick, mark: !pick); return true;
        }

        private bool _shHolds;
        private void StompFree() { if (_shHolds && _shHouse != null) _shHouse.undestructible = false; _shHolds = false; }
        private void StompForget()
        {
            StompFree(); _shOn = _shPick = false; _shHouse = null; _shOrder = null;
            if (_shMark != null) Destroy(_shMark); if (_shMat != null) Destroy(_shMat); _shMark = null; _shMat = null;
        }

        private static bool StompBounds(DestructibleParent d, out Bounds b)
        {
            b = default; bool any = false;
            foreach (var c in d.GetComponentsInChildren<Collider>()) if (c.enabled && !c.isTrigger) { if (any) b.Encapsulate(c.bounds); else { b = c.bounds; any = true; } }
            return any && Mathf.Max(b.size.x, b.size.y, b.size.z) > 3f;   // (no crates and fences)
        }

        /// <summary>The house or the ground you look at. (Not the unseen walls at the lobby's edge, nor any giantess.)</summary>
        private bool StompAim(Giantess g, out DestructibleParent house, out Vector3 at, out float r)
        {
            house = null; at = default; r = 0f; var cam = Camera.main; if (cam == null) return false;
            float ground = float.MaxValue, near = float.MaxValue; Bounds b = default;
            foreach (var h in Physics.RaycastAll(cam.transform.position, cam.transform.forward, 2500f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (WalkIgnores(h.collider) || h.collider.name.StartsWith("HWC.", System.StringComparison.Ordinal) || IsHers(h.collider, g)) continue;
                if (h.collider.gameObject.layer == AttachToGroundBase.groundLayer) { if (h.distance < ground) { ground = h.distance; at = h.point; } continue; }
                var d = h.collider.GetComponentInParent<DestructibleParent>();
                if (d != null && h.distance < near && StompBounds(d, out var x)) { near = h.distance; house = d; b = x; }
            }
            if (near > ground) house = null;
            if (house == null && ground < float.MaxValue)
            {   // just beside a house will do too
                float best = float.MaxValue; int n = Physics.OverlapSphereNonAlloc(at, Mathf.Clamp(ground * 0.03f, 2f, 7f), SrHits, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    var d = SrHits[i].GetComponentInParent<DestructibleParent>(); if (d == null || d == house) continue;
                    float far = Flat(SrHits[i].bounds.center - at).magnitude; if (far < best && StompBounds(d, out var x)) { best = far; house = d; b = x; }
                }
            }
            if (house == null) return ground < float.MaxValue;
            at = new Vector3(b.center.x, AttachToGroundBase.GetGroundPosition(b.center).y, b.center.z); r = Mathf.Max(b.extents.x, b.extents.z); return true;
        }

        /// <summary>A beam of light on what you marked.</summary>
        private void StompMark()
        {
            float w = _shHouse != null ? Mathf.Clamp(_shR * 0.25f, 0.6f, 2f) : 0.6f, h = Mathf.Max(20f, HipUnit(_sgG) * 0.6f);
            _shMark = GameObject.CreatePrimitive(PrimitiveType.Cylinder); _shMark.name = "HWC.StompMark"; Destroy(_shMark.GetComponent<Collider>());
            var rend = _shMark.GetComponent<Renderer>(); rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _shMat = new Material(Shader.Find("Sprites/Default")); rend.sharedMaterial = _shMat;
            _shMark.transform.localScale = new Vector3(w, h * 0.5f, w); _shMark.transform.position = _shAt + Vector3.up * h * 0.5f;
        }

        /// <summary>Every frame while she grows; free: nothing else is going on with her. True: her own walks wait.</summary>
        private bool StompTick(Giantess g, bool free)
        {
            if (!_shOn) return false;
            if (_shMat != null) { var c = _shHouse != null ? new Color(1f, 0.35f, 0.2f) : new Color(0.4f, 1f, 0.5f); c.a = 0.3f + 0.15f * Mathf.Sin(Time.time * 4f); _shMat.color = c; }
            if (_shPick && _shOrder != null && _shOrder.done)
            {
                if (HhOn) { HhAway(); return true; }   // (the one she has goes first)
                if (Walking(g) || !free || _gpWait != null || _utG != null || GpOn && _gpStep != Gp.Up) return true;
                var h = _shHouse; if (h == null || !HhStart(g, h)) _hhNext = Time.time + 70f;
                StompForget(); if (HhOn && h != null) h.undestructible = true;   // (till she has it)
                _srAt = Time.time + Random.Range(6f, 10f); return true;
            }
            if (_shOrder != null && _shOrder.done) { StompForget(); _srAt = Time.time + Random.Range(3f, 7f); return true; }
            if (Walking(g)) { StoneBreaks(g); _shNext = Time.time + 1f; return true; }
            if (!free || HhBusy || _gpWait != null || _utG != null || Time.time < _shNext) return true;
            _shNext = Time.time + 2.5f;
            if (_shHolds && _shHouse == null) { StompForget(); return true; }   // it is gone
            if (!StompPlan(g, out var o, out string why)) { WalkNo(g, why); StompForget(); return true; }
            if (++_shFails > 6) { Log.LogInfo("[Stone] she never gets there: never mind"); StompForget(); return true; }
            var w = EnsureWalk(g.aiLogic); if (w == null) { StompForget(); return true; }
            TripStance(g); _shOrder = o; g.aiLogic.QueueBehaviour(new GiantessAI.BehaviourPayload(w, (object)o)); _shNext = Time.time + 6f;
            Log.LogInfo($"[Stone] on her way: {Flat(o.to - g.GetPosition()).magnitude:0} m{(o.stomp ? ", to stomp it" : "")}");
            return true;
        }

        /// <summary>Straight to it; a house: to where her foot reaches it, from this side or another.</summary>
        private bool StompPlan(Giantess g, out LobbyWalk.Order o, out string why)
        {
            o = null; why = null; float u = HipUnit(g); Vector3 at = g.GetPosition(), from = Flat(at - _shAt);
            if (_shHouse == null)
            {
                if (from.magnitude > 0.35f * u) { if (!SrClear(g, at, _shAt, u, out why)) return false; }
                o = new LobbyWalk.Order { to = _shAt }; if (from.magnitude > 0.35f * u) o.legs.Add(new LobbyWalk.Leg { pts = { _shAt } });
                return true;
            }
            float dist = 5f * g.scale + Mathf.Min(_shR, 3f * g.scale);   // (the game's own landing distance)
            if (from.sqrMagnitude < 0.01f) from = -g.transform.forward; from = Flat(from).normalized;
            foreach (float a in new[] { 0f, 25f, -25f, 50f, -50f, 80f, -80f, 120f, -120f, 180f })
            {
                Vector3 side = Quaternion.Euler(0f, a, 0f) * from, stand = _shAt + side * dist; float way = Flat(stand - at).magnitude; bool there = way < 0.12f * u;
                if (!there && !SrClear(g, at, stand, u, out string no)) { why ??= no; continue; }
                o = new LobbyWalk.Order { to = there ? at : stand, face = Quaternion.LookRotation(-side), stomp = !_shPick, stompAt = _shAt };
                if (!there) o.legs.Add(new LobbyWalk.Leg { pts = { stand } });
                return true;
            }
            return false;
        }

        /// <summary>Her foot is coming down on it: it may break now.</summary>
        internal void StompFalls() { StompFree(); SayIdle(CharacterType.Akipo, new[] { ("AKIPO_DIALOGUE_WALKING_ACCIDENT_STOMP_1", DialogueExpression.Smile), ("AKIPO_DIALOGUE_WALKING_ACCIDENT_STOMP_2", DialogueExpression.Smile), ("AKIPO_DIALOGUE_WALKING_ACCIDENT_STOMP_4", DialogueExpression.Smile) }); }   // an odd tickle / a peculiar texture / a pebble?

        internal void StompLands()
        {
            var d = _shHouse; StompFree(); if (d == null) return;
            try { d.Apply5Force(DestructibleUtils.DestructibleAdditionalVariables.CreateSimpleExplosion()); } catch (System.Exception e) { Log.LogWarning("[Stone] stomp: " + e.Message); }
            if (_shMark != null) _shMark.SetActive(false);
            Found("stomp"); Log.LogInfo($"[Stone] stomped: {d.name}");
        }

        private void StoneBreaks(Giantess g) { if (_destroyWhenGrown && IsGrown(g) && Time.time >= _srBreakAt) { _srBreakAt = Time.time + 0.3f; if (TripCross(g)) return; BreakAround(g); } }

        // ---------------------------------------------------------------- the twins' bubbles
        private sealed class Guard { public GameObject go; public Material mat; public float level, r; public Vector3 mid; }
        private readonly Dictionary<Giantess, Guard> _guards = new Dictionary<Giantess, Guard>();

        private void TwinGuard()
        {
            var a = _sgG; bool on = InLobbyNow && a != null && IsGrown(a);
            if (!on && _guards.Count == 0) return;
            if (!InLobbyNow) { foreach (var x in _guards.Values) GuardDrop(x); _guards.Clear(); return; }
            foreach (var k in _guards.Keys) if (k == null) { GuardDrop(_guards[k]); _guards.Remove(k); break; }
            foreach (var g in AllGiantesses())
            {
                if (g == null || IsAkipo(g) || g.animator == null) continue;
                _guards.TryGetValue(g, out var x);
                float far = on ? Flat(g.GetPosition() - a.GetPosition()).magnitude / HipUnit(a) : float.MaxValue; bool near = far < (x != null ? 1.7f : 1.4f);
                if (x == null)
                {
                    if (!near) continue;
                    x = GuardMake(g.dialogue != null && g.dialogue.character == CharacterType.RedTwin); if (x == null) continue;
                    _guards[g] = x; Log.LogInfo($"[Stone] a shield bubble round {g.dialogue?.character}");
                }
                x.level = Mathf.MoveTowards(x.level, near ? 1f : 0f, Time.deltaTime / 0.6f);
                if (x.go == null || !near && x.level <= 0f) { GuardDrop(x); _guards.Remove(g); continue; }
                var head = g.animator.GetBoneTransform(HumanBodyBones.Head); float h = head != null ? (head.position.y - g.GetPosition().y) * 1.15f : g.scale * 30f, k = Mathf.SmoothStep(0f, 1f, x.level);
                float size = Mathf.Max(h * 0.6f, g.scale * 10f) * Mathf.Lerp(1.4f, 1f, k) / x.r;
                x.go.transform.position = g.GetPosition() + Vector3.up * h * 0.5f - x.mid * size; x.go.transform.localScale = Vector3.one * size;
                var c = x.mat.color; c.a = 0.25f * k; x.mat.color = c;
            }
        }

        /// <summary>The look of your own shield, red for Red. (Its mesh may be anything the shield was last doing: set to rest here.)</summary>
        private static Guard GuardMake(bool red)
        {
            var sh = PlayerDriver.LocalPlayer != null ? PlayerDriver.LocalPlayer.shieldAnimator : null; var from = sh != null ? sh.meshRenderer : null; var mesh = from != null ? from.GetComponent<MeshFilter>() : null; if (mesh == null || mesh.sharedMesh == null) return null;
            var go = new GameObject("HWC.Bubble") { layer = from.gameObject.layer }; go.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
            var r = go.AddComponent<MeshRenderer>(); var mat = new Material(from.sharedMaterial); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; go.transform.localScale = Vector3.zero;
            var look = red ? sh.redShield : sh.blueShield; mat.SetFloat(KiriHLODManager.normalOffsetID, 0f); mat.color = look.baseColor; mat.SetColor("_TertiaryColor", look.tertiaryColor);
            var b = mesh.sharedMesh.bounds; try { if (sh.setOnAudio != null) sh.setOnAudio.PlayAudioOneshot(); } catch { }
            return new Guard { go = go, mat = mat, mid = b.center, r = Mathf.Max(0.001f, b.extents.x, b.extents.y, b.extents.z) };
        }
        private static void GuardDrop(Guard x) { if (x.go != null) Destroy(x.go); if (x.mat != null) Destroy(x.mat); }

        // ---------------------------------------------------------------- by magic: from the stone up to her palms, and down again to the stone
        private Giantess _utG; private float _utTill;
        private const float TeleBig = 3f;   // this many times her own size: no more bending down to the ground

        private bool StoneUpCan()
        {
            var pl = PlayerDriver.LocalPlayer; var cam = Camera.main; var g = _sgG;
            if (GpOn || _paFade != null || _utG != null || g == null || _sgEnd || !IsGrown(g) || IsGrowing(g) || _stone == null || _stoneCol == null || cam == null || !PetYouFree(pl) || pl.stunned || pl.killed) return false;
            Vector3 d = _stoneCol.bounds.center - cam.transform.position;
            return Flat(_stoneCol.ClosestPointOnBounds(pl.transform.position) - pl.transform.position).magnitude < 3f && Vector3.Angle(Flat(cam.transform.forward), Flat(d)) < 45f;
        }

        private void StoneUpAsk()
        {
            _utG = _sgG; _utTill = Time.time + 12f; _gpWantDown = false; _stoneFlash = 1f;
            if (Walking(_utG)) ((LobbyWalk)_utG.aiLogic.currentBehaviour).Halt();
            Log.LogInfo("[Palm] the stone sends you up to her");
        }

        /// <summary>She has to stand still first; then she holds out her hands.</summary>
        private void StoneUpTick()
        {
            var g = _utG; if (g is null) return;
            if (g != null && IsGrowing(g)) _utTill = Mathf.Max(_utTill, Time.time + 8f);   // (she finishes that first)
            if (g == null || g != _sgG || Time.time > _utTill || !InLobbyNow || !PetYouFree(PlayerDriver.LocalPlayer) || g.animator == null) { _utG = null; Log.LogInfo("[Palm] the stone: not now"); return; }
            if (HhOn) { HhAway(); return; }   // the house out of her hand first
            if (Walking(g) || IsGrowing(g) || StoneGrowBusy(g, false) != null) return;
            _utG = null; _gpG = g; _gpWait = null; _gpWantDown = _gpHalted = false; _gpFrom = PlayerDriver.LocalPlayer.transform.position; _gpStood = g.GetPosition(); _gpOnHer = false; _gpArm = 0f; _gpWalk = Vector2.zero; _gpMiddle = true; _gpLeft = Random.value < 0.5f;
            PalmMoodStart(); PalmArmsRest(g.animator); TeleFx(false); GpGo(Gp.Reach);
        }

        private static void TeleFx(bool there)
        {
            if (there) Instance?.Sig("Jolt", 0.35f);
            var s = PlayerDriver.LocalPlayer != null ? PlayerDriver.LocalPlayer.playerSFX : null; if (s == null) return;
            try
            {
                var p = there ? s.teleportImpactParticleSystemSFX : s.teleportParticleSystemSFX; if (p != null) p.Play();
                var a = there ? s.teleportImpactAudioRandomizer : s.teleportAudioRandomizer; if (a != null) a.PlayAudioMultiplier(1f);
            }
            catch { }
        }

        /// <summary>Before the stone's rune, looking at it.</summary>
        private void StoneArrive(PlayerDriver pl)
        {
            Vector3 to = _gpFrom; Quaternion? look = null; bool found = false;
            if (_stoneRune != null)
            {
                Vector3 o = Flat(_stoneRune.TransformDirection(Vector3.forward)).normalized, at = _stoneRune.TransformPoint(_stoneRuneAt); int solid = ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer);
                foreach (float far in new[] { 2.2f, 3f, 1.6f, 4f })
                {
                    if (!Physics.Raycast(at + o * far + Vector3.up * 3f, Vector3.down, out var ground, 20f, 1 << AttachToGroundBase.groundLayer, QueryTriggerInteraction.Ignore)) continue;
                    if (Physics.CheckCapsule(ground.point + Vector3.up * 0.7f, ground.point + Vector3.up * 1.6f, 0.4f, solid, QueryTriggerInteraction.Ignore)) continue;
                    to = ground.point + Vector3.up * 0.05f; look = Quaternion.LookRotation(-o); found = true; break;
                }
            }
            if (!found) { var s = NodeTags.GetFirstTransform("PlayerSpawn"); if (s != null) to = s.position; }
            if (look != null) pl.Warp(to, look.Value); else pl.Warp(to);
            ZeroFall(pl);
        }
    }
}
