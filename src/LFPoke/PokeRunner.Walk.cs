using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Lobby: Akipo walks where you point (tap the key), to you when you point at yourself, at her or at nothing, and back to
    /// her own place (hold the key). Tap twice and she follows you until the next tap. Only when asked. She finds her way around houses and through gates (PokeRunner.WalkPath.cs); no way: she shakes her head.
    /// She stops before you if you get in her way, and her steps don't hurt or throw you.
    /// </summary>
    public partial class PokeRunner
    {
        private ConfigEntry<bool> _walkOn; private ConfigEntry<KeyCode> _walkKey;
        private void BindWalk(ConfigFile cfg)
        {
            _walkOn = cfg.Bind("Walk", "Enabled", true, "Lobby free roam: Akipo walks where you point when you tap WalkKey (at yourself or at her: she comes to you). Tap twice: she follows you, until you tap twice again (or send her somewhere). Hold the key and she goes back to her place.");
            _walkKey = cfg.Bind("Walk", "WalkKey", KeyCode.G, "The key for it.");
        }

        // lengths in her hip heights
        internal const float WalkStop = 0.9f, WalkBlock = 0.95f, WalkLane = 0.45f;   // how far from you she stops (near enough to pat you); you are in her way: this near ahead, this far to the side
        private const float WalkNearYou = 1.5f, WalkMax = 30f, WalkMin = 0.35f, FollowMoved = 0.4f;
        private const float FollowFar = 2.2f, FollowEvery = 0.4f, WalkTwice = 0.3f;   // she sets off when you are this far (hip heights); seconds between looks; the second tap comes within
        private const float WalkHold = 0.5f, WalkNoSeconds = 1.6f;

        private static readonly Dictionary<Giantess, (Vector3 pos, Quaternion rot)> _walkHome = new Dictionary<Giantess, (Vector3, Quaternion)>();
        private float _walkDownAt = -1f; private bool _walkHeld;
        private Giantess _walkNoG; private float _walkNoAt = -99f, _walkTapAt = -1f, _followNext; private bool _walkYes, _followBlocked; private Vector3 _followSeen; private float _followSeenAt;
        private Giantess _followG;

        internal static bool Walking(Giantess g) => g != null && g.aiLogic != null && g.aiLogic.currentBehaviour is LobbyWalk;

        internal static bool StepsHarmless(Giantess g) => Walking(g) || IsTiny(g) || DaSteps(g) || JsSteps(g);

        private void UpdateWalkKey()
        {
            if (TinyKey()) { _walkDownAt = _walkTapAt = -1f; return; }   // she is small: the key picks her up / puts her down
            if (StoneKey()) { _walkDownAt = _walkTapAt = -1f; return; }   // she grows: it sends her (PokeRunner.StoneStomp.cs)
            if (NiKey()) { _walkDownAt = _walkTapAt = -1f; return; }   // she sits or sleeps: it calls her
            WalkCrawlTick();
            if (!(_followG is null) && (_followG == null || !_walkOn.Value || !InLobbyNow || Time.frameCount - Plugin_Active.HeldFrame <= 3)) { _followG = null; Log.LogInfo("[Walk] following ends"); }
            if (!_walkOn.Value || !PetYouFree(PlayerDriver.LocalPlayer) || InputTaken || PuttingDown) { _walkDownAt = _walkTapAt = -1f; return; }
            FollowTick();
            if (_walkTapAt >= 0f && _walkDownAt < 0f && Time.unscaledTime - _walkTapAt > WalkTwice) { _walkTapAt = -1f; WalkAsk(home: false); }   // it stayed at one tap
            if (Input.GetKeyDown(_walkKey.Value))
            {
                var sel = UnityEngine.EventSystems.EventSystem.current != null ? UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject : null;
                if (sel != null) foreach (var c in sel.GetComponents<Component>()) if (c != null && c.GetType().Name.Contains("InputField")) return;   // typing
                _walkDownAt = Time.unscaledTime; _walkHeld = false;
            }
            if (_walkDownAt < 0f) return;
            if (!_walkHeld && Input.GetKey(_walkKey.Value) && Time.unscaledTime - _walkDownAt >= WalkHold) { _walkHeld = true; _walkTapAt = -1f; WalkAsk(home: true); }
            if (!Input.GetKey(_walkKey.Value)) 
            {
                _walkDownAt = -1f;
                if (_walkHeld) return;
                if (_walkTapAt >= 0f) { _walkTapAt = -1f; FollowToggle(); } else _walkTapAt = Time.unscaledTime;
            }
        }

        /// <summary>Tapped twice: she follows you, or no longer. She nods either way.</summary>
        private void FollowToggle()
        {
            Giantess g = null; foreach (var x in AllGiantesses()) if (IsAkipo(x)) g = x;
            if (g == null || g.aiLogic == null || g.animator == null || _itOn) return;   // (_itOn: a game of tag)
            if (_followG == g)
            {
                _followG = null; Log.LogInfo("[Walk] she stays here");
                (g.aiLogic.currentBehaviour as LobbyWalk)?.Halt();
            }
            else
            {
                CallWhistle(1.12f); if (!Walking(g) && !WalkFree(g)) { Log.LogInfo("[Walk] can't follow now: she is busy"); return; }
                if (!PetMoodOk(g)) { WalkNo(g, "she is cross with you"); return; }
                WalkRemember(g);
                _followG = g; _followNext = 0f; _followBlocked = false; _followSeenAt = -99f; Found("walk"); Log.LogInfo("[Walk] she follows you");
            }
            WalkNo(g, null);
        }

        /// <summary>Following: sets off when you are far enough, and bends her way after you while she walks.</summary>
        private void FollowTick()
        {
            var g = _followG; if (!(_baG is null) && _baG == g) return;   // (a scene of hers has her)
            if (g == null || Time.time < _followNext) return;
            _followNext = Time.time + FollowEvery;
            if (!PetMoodOk(g)) { _followG = null; WalkNo(g, "she is cross with you: no more following"); return; }
            var walk = g.aiLogic.currentBehaviour as LobbyWalk;
            if (walk == null ? !WalkFree(g) : !walk.CanSteer) return;
            float u = HipUnit(g); Vector3 from = g.GetPosition(), you = PlayerDriver.LocalPlayer.transform.position, d = Flat(you - from); float far = d.magnitude;
            if (OnHer(g, you, u)) return;
            if (walk != null ? far < (BlTakes(g) ? BlStop : WalkStop) * u : far < (BlTakes(g) ? BlSet : FollowFar) * u) { _followBlocked = false; walk?.Halt(); return; }
            if (Flat(you - _followSeen).magnitude < FollowMoved * u && Time.time - _followSeenAt < (walk != null ? 999f : BlTakes(g) && !_followBlocked ? 1f : 3f)) return;   // you haven't moved: the way she knows will do
            _followSeen = you; _followSeenAt = Time.time;
            LobbyWalk.Order o = null; string why = null;
            if (far > WalkMax * u) why = "you are too far"; else WalkPlan(g, you, true, out o, out why);
            if (o == null || o.legs.Count == 0)
            {   // she waits until there is a way; one head shake is enough
                if (!_followBlocked && why != null) { _followBlocked = true; WalkNo(g, "following: " + why); }
                return;
            }
            _followBlocked = false;
            if (walk != null) { walk.Steer(o); return; }
            var w = EnsureWalk(g.aiLogic);
            if (w != null) g.aiLogic.QueueBehaviour(new GiantessAI.BehaviourPayload(w, (object)o));
        }

        private bool WalkFree(Giantess g) => CanAnimate(g) && g.aiLogic.nextBehaviourQueue.behaviour == null && RoamNoAllowed(g) && !HangingNow;

        /// <summary>On the spot, on her own feet: the game's turn (LobbyWalk without a way). For a scene that begins with her facing something; ends when she stands in her idle again, or gives up after a while.</summary>
        private System.Collections.IEnumerator TurnOnFeet(Giantess g, Quaternion want)
        {
            bool Ok() => g != null && g.animator != null && g.aiLogic != null && InLobbyNow && !IsGrown(g) && !IsGrowing(g) && !_shrinking && Time.frameCount - Plugin_Active.HeldFrame > 3;
            if (!Ok() || !(g.aiLogic.currentBehaviour is GiantessBehaviourStandIdle)) yield break; var w = EnsureWalk(g.aiLogic); if (w == null) yield break;
            // (not through the game's queue: her behaviour waits while a scene has her, see GpHolds; only this walk itself may run)
            var ai = g.aiLogic; var idle = ai.currentBehaviour; WalkRemember(g); float began = Time.time, off = Quaternion.Angle(g.GetRotation(), want); int st = g.animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
            bool plain = st == Animator.StringToHash("Idle"); idle.BehaviourEnd(ai); ai.previousBehaviour = idle; ai.nextMovementPath = null; ai.currentBehaviour = w; w.ReceivePayload(new LobbyWalk.Order { to = g.GetPosition(), face = want }); w.BehaviourStart(ai);
            string how = "done"; float doneAt = -1f;
            while (Ok() && Walking(g))
            {
                float t = Time.time - began; if (w.IsDone(ai) && doneAt < 0f) doneAt = Time.time;
                if (t > 2.5f && Quaternion.Angle(g.GetRotation(), want) > off - 2f) how = "she doesn't move"; else if (t > 12f) how = "too long"; else if (doneAt > 0f && Time.time - doneAt > 0.5f) how = "back to idle by hand";
                if (how != "done")
                {   // (never stuck in it)
                    w.Drop(g); w.BehaviourEnd(ai); ai.previousBehaviour = w; ai.currentBehaviour = idle; idle.BehaviourStart(ai); IdleAnew(g); break;
                }
                yield return null;
            }
            if (!Ok()) yield break;
            for (float t = 0f; t < 0.2f; t += Time.deltaTime) yield return null;   // (her feet are down)
            if (Ok()) Log.LogInfo($"[Walk] turned on her feet: {off:0} deg in {Time.time - began:0.0} s, {Quaternion.Angle(g.GetRotation(), want):0} deg left, {how} (her idle {(plain ? "plain" : "in another state: " + st)}, waiting order: {ai.nextBehaviourQueue.behaviour?.Name ?? "none"})");
        }

        private static void WalkRemember(Giantess g)
        {
            if (_walkHome.ContainsKey(g)) return;
            var gone = new List<Giantess>(); foreach (var k in _walkHome.Keys) if (k == null) gone.Add(k);
            foreach (var k in gone) _walkHome.Remove(k);
            _walkHome[g] = (g.GetPosition(), g.GetRotation());
        }

        /// <summary>The height she stands at there (call WalkRemember first).</summary>
        internal static float WalkHeight(Giantess g, Vector3 at)
        {   // (how far she stands above the ground grows with her; the game sees to it too, and two different heights would make her bob)
            var h = _walkHome[g].pos; float size = StoneGrows(g) && BaseScale.TryGetValue(g, out float b) && b > 0f ? g.scale / b : 1f;
            return AttachToGroundBase.GetGroundPosition(at).y + (h.y - AttachToGroundBase.GetGroundPosition(h).y) * size;
        }

        private float _callAt = -9f; private AudioSource _callSrc;
        /// <summary>The walk key calls her: the game's own whistle, the one that asks to be picked up; higher or lower by what you want of her, and never quite the same twice.</summary>
        private void CallWhistle(float pitch = 1f)
        {
            if (Time.unscaledTime - _callAt < 1f) return; _callAt = Time.unscaledTime;
            try
            {   // (a source of its own: the pitch belongs to the source; as loud as the game's)
                var cam = PlayerDriver.LocalPlayer != null ? PlayerDriver.LocalPlayer.cameraAudioSFX : null; var clip = AudioManager.Instance != null ? AudioManager.Instance.GetRandomAudioClip(SoundType.PlayerCallGiantess) : null; if (clip == null) return;
                if (_callSrc == null) { _callSrc = gameObject.AddComponent<AudioSource>(); _callSrc.playOnAwake = false; _callSrc.spatialBlend = 0f; }
                if (cam != null && cam.audioSource != null) _callSrc.outputAudioMixerGroup = cam.audioSource.outputAudioMixerGroup;
                _callSrc.Stop(); _callSrc.pitch = pitch * Random.Range(0.97f, 1.03f); _callSrc.PlayOneShot(clip, 0.5f);
            }
            catch (System.Exception e) { Log.LogWarning("[Walk] whistle: " + e.Message); }
        }

        private void WalkAsk(bool home, bool quiet = false)
        {
            Giantess g = null; foreach (var x in AllGiantesses()) if (IsAkipo(x)) g = x;
            if (_followG != null) { _followG = null; Log.LogInfo("[Walk] following ends: another order"); }
            var pl = PlayerDriver.LocalPlayer; var cam = Camera.main;
            if (g == null || g.aiLogic == null || g.animator == null || cam == null || _itOn) return;
            if (!quiet) CallWhistle(home ? 0.87f : 1f); var walk = g.aiLogic.currentBehaviour as LobbyWalk;
            if (walk == null && !WalkFree(g))
            { Log.LogInfo($"[Walk] not now: she is busy ({g.aiLogic.currentBehaviour?.GetType().Name})"); return; }
            float u = HipUnit(g); Vector3 from = g.GetPosition(), you = pl.transform.position;
            if (!PetMoodOk(g)) { WalkNo(g, "she is cross with you"); return; }
            if (OnHer(g, you, u)) { WalkNo(g, "you are standing on her"); return; }
            WalkRemember(g);
            var h = _walkHome[g];
            Vector3 goal = home ? h.pos : you; bool toYou = !home; string what = home ? "back to her place" : "to you";
            if (!home && WalkAim(cam, g, out var hit) && Flat(hit - you).magnitude >= WalkNearYou * u) { goal = hit; toYou = false; what = "where you point"; }
            float dist = Flat(goal - from).magnitude; LobbyWalk.Order o;
            if (dist < (toYou ? WalkStop + WalkMin : WalkMin) * u)
            {
                if (!home && !toYou) { Log.LogInfo("[Walk] she is there already"); return; }
                o = new LobbyWalk.Order { to = from, toYou = toYou };
            }
            else
            {
                if (dist > WalkMax * u) { WalkNo(g, $"too far ({dist / u:0.0} hip heights)"); return; }
                if (!WalkPlan(g, goal, toYou, out o, out var why)) { WalkNo(g, why); return; }
            }
            if (home) o.face = h.rot;
            Found("walk"); Log.LogInfo($"[Walk] {what}: {dist:0.0} m ({dist / u:0.0} hip heights)");
            _walkNoG = null;
            if (walk != null) { walk.Redirect(o); return; }
            var ai = g.aiLogic; var w = EnsureWalk(ai);
            if (w != null) ai.QueueBehaviour(new GiantessAI.BehaviourPayload(w, (object)o));
        }

        internal static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        private static bool OnHer(Giantess g, Vector3 you, float u) => you.y - g.GetPosition().y > 0.12f * u && Flat(you - g.GetPosition()).magnitude < 0.6f * u;

        /// <summary>What the crosshair is on. False: the sky, or herself.</summary>
        private static bool WalkAim(Camera cam, Giantess g, out Vector3 at)
        {
            at = default; float best = float.MaxValue; bool hers = false;
            foreach (var h in Physics.RaycastAll(cam.transform.position, cam.transform.forward, 600f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.distance >= best || WalkIgnores(h.collider)) continue;
                best = h.distance; at = h.point; hers = IsHers(h.collider, g);
            }
            return best < float.MaxValue && !hers;
        }

        private static bool WalkIgnores(Collider c) => c.GetComponentInParent<PlayerDriver>() != null || c.GetComponentInParent<CharacterController>() != null;

        /// <summary>Part of her: her own colliders, or the solid body we gave her (which doesn't hang under her).</summary>
        private static bool IsHers(Collider c, Giantess g)
        {
            if (c.GetComponentInParent<Giantess>() == g) return true;
            foreach (var kv in Instance._solid) if (kv.Value == c) return kv.Key.Item1 == g;
            return false;
        }

        /// <summary>Our walk among her behaviours; the AI never picks it by itself.</summary>
        private static LobbyWalk EnsureWalk(GiantessAI ai)
        {
            if (ai.GetBehaviour(typeof(LobbyWalk)) is LobbyWalk have && have != null) return have;
            if (ai.behaviours == null || ai.behaviours.Length == 0) return null;
            var w = ai.behaviours[0].gameObject.AddComponent<LobbyWalk>();
            ai.typeToBehaviour[typeof(LobbyWalk)] = w;
            ai.behaviours = new List<GiantessBehaviour>(ai.behaviours) { w }.ToArray();
            Log.LogInfo("[Walk] she learned to walk in the lobby");
            return w;
        }

        private void WalkNo(Giantess g, string why)
        {
            bool yes = why == null;   // (no reason: a nod)
            if (!yes) Log.LogInfo("[Walk] no: " + why);
            if (_walkNoG == g && _walkYes == yes && Time.time - _walkNoAt < WalkNoSeconds) return;
            _walkNoG = g; _walkNoAt = Time.time; _walkYes = yes;
        }

        /// <summary>LateUpdate, on top of the game's own gaze: "no", or a nod.</summary>
        private void ApplyWalkNo()
        {
            if (_walkNoG == null) return;
            float t = (Time.time - _walkNoAt) / WalkNoSeconds;
            var head = _walkNoG.animator != null ? _walkNoG.animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (t >= 1f || head == null) { _walkNoG = null; return; }
            float k = Mathf.Sin(t * Mathf.PI);
            head.rotation = (_walkYes ? Quaternion.AngleAxis(12f * k * (0.5f - 0.5f * Mathf.Cos(t * Mathf.PI * 4f)), _walkNoG.transform.right)
                                      : Quaternion.AngleAxis(15f * k * Mathf.Sin(t * Mathf.PI * 4f), Vector3.up)) * head.rotation;
        }
    }

    /// <summary>The game's walk to a point (StompWalking) without what belongs to missions: crucibles, looking for you with her feet, warnings.</summary>
    public class LobbyWalk : GiantessBehaviourState<LobbyWalk.Step>
    {
        public enum Step { Turning, Walking, FaceTurn, Crawl, Look, Stomp, Pause, Finished }
        internal sealed class Leg { public bool crawl; public List<Vector3> pts = new List<Vector3>(); }   // walk: corner by corner; crawl: from, to
        internal sealed class Order { public Vector3 to; public Quaternion? face; public bool toYou, stomp, done, tag, chase; public Vector3 stompAt; public readonly List<Leg> legs = new List<Leg>(); }   // face: how she stands at the end (to you: she faces you)

        private Order _order, _next;
        private Vector3 _to, _dir; private Quaternion _rot; private bool _stopping, _faced, _crawled, _legDone; private float _at; private int _leg, _pt;
        private bool _stomped, _stompLeft, _stompIn, _stompFound, _stompBroke, _stompBack; private float _stompFoundAt; private Quaternion _spine = Quaternion.identity;
        private const float StompLook = 1.3f;   // seconds she looks down at it first
        private static readonly Quaternion StompBend = new Quaternion(0.6088f, 0f, 0f, 0.7934f), StompBendHeld = Quaternion.Euler(25f, 0f, 0f);   // how she bends over it: the game's own value for Akipo; with you on her palms only a little

        public override Step InitialState => Step.Turning;
        public override BehaviourType GetBehaviourType => BehaviourType.Movement;
        public override BehaviourGroup GetBehaviourGroup => BehaviourGroup.Regular;
        public override bool CanBeSelected(GiantessAI giantessAI) => false;
        public override float GetSelectWeight(GiantessAI giantessAI) => 0f;
        public override bool IsDone(GiantessAI giantessAI) => state == Step.Finished;
        public override void ReceivePayload(object payload) { _next = payload as Order; }
        public override void BehaviourDestroyEnd(GiantessAI giantessAI) { }

        /// <summary>Asked for something else on the way: she stops, then does that.</summary>
        internal void Redirect(Order o) { _next = o; Stop("another order"); }

        internal void Halt() { _next = null; Stop("told to stay"); }

        /// <summary>She falls, in the middle of a step: the walk is over at once.</summary>
        internal void Drop(Giantess g) { _next = null; _stopping = true; Plugin.Log.LogInfo($"[Walk] cut short ({state})"); Rest(g); State(Step.Finished); }

        /// <summary>On her way with whole steps ahead of her: her goal may still move.</summary>
        internal bool CanSteer => state == Step.Walking && !_stopping && !isInAdvancedOutro && AllStepping();
        private bool AllStepping() { foreach (var f in footIKOrder) if (f.nextStepState != FollowingStepState.WalkCycle) return false; return true; }

        /// <summary>You moved on: she bends her way while walking; sharper than that she stops and turns.</summary>
        internal void Steer(Order o)
        {
            if (o.legs.Count == 0) return;
            Vector3 way = PokeRunner.Flat(o.legs[0].pts[0] - GetComponentInParent<Giantess>().GetPosition());
            if (o.legs[0].crawl || Vector3.Angle(way, _dir) > 100f) { Redirect(o); return; }
            _order = o; _leg = _pt = 0; _faced = false;
            stateTime = Mathf.Min(stateTime, 60f);   // (a long walk isn't a stuck one)
        }

        internal void CrawlDone() { _crawled = true; }

        /// <summary>From the AI patch, when done: is there another order?</summary>
        internal bool TakeNext(GiantessAI ai) { if (_next == null) return false; BehaviourStart(ai); return true; }

        private void Stop(string why)
        {
            if (_stopping) return;
            _stopping = true;
            Plugin.Log.LogInfo($"[Walk] she stops ({why}, {state})");
            if (state == Step.Walking) _to = GetComponentInParent<Giantess>().GetPosition();   // the step she is taking is the last one
            turnParameters.skipFinalStep = false;
        }

        public override void BehaviourStart(GiantessAI giantessAI)
        {
            base.BehaviourStart(giantessAI);
            var g = giantessAI.giantess;
            _order = _next ?? new Order { to = g.GetPosition() }; _next = null; _stopping = _faced = _stomped = false; _at = Time.time; _spine = Quaternion.identity;
            _to = g.GetPosition(); _rot = g.GetRotation(); _dir = _rot * Vector3.forward; giantessAI.hintIKTarget = 1f;
            g.UpdateAnimationModifierSpeed(_order.tag ? PokeRunner.TagPace : 1f);
            g.expressionManager.mouthOverride.SetBehaviour(ExpressionEnum.MouthSmile);
            _leg = 0; _legDone = false; Begin(giantessAI);
        }

        /// <summary>The next leg of her way, or the last turn at its end.</summary>
        private void Begin(GiantessAI ai)
        {
            var g = ai.giantess; Vector3 pos = g.GetPosition();
            if (_leg >= _order.legs.Count)
            {
                _to = pos;
                if (_order.toYou && PlayerDriver.LocalPlayer != null) { Vector3 d = PokeRunner.Flat(PlayerDriver.LocalPlayer.transform.position - pos); if (d.sqrMagnitude > 0.01f) _order.face = Quaternion.LookRotation(d); }
                if (_faced || _order.face == null || Quaternion.Angle(g.GetRotation(), _order.face.Value) < (_order.tag ? 32f : _order.toYou ? 20f : 5f))
                {
                    if (_order.stomp && !_stomped)
                    {
                        _stomped = true; _stompIn = _stompFound = _stompBroke = _stompBack = false;
                        g.expressionManager.eyeOverride.SetBehaviour(ExpressionEnum.Smug, ow: false);
                        State(Step.Look); stateTime = 0f; return;
                    }
                    _order.done = true; State(Step.Finished);
                    Plugin.Log.LogInfo($"[Walk] done after {Time.time - _at:0.0} s, {PokeRunner.Flat(_order.to - pos).magnitude:0.0} m from the end of the way");
                    return;
                }
                _faced = true; Face(g, _order.face.Value); return;
            }
            var leg = _order.legs[_leg];
            if (leg.crawl)
            {
                var along = Quaternion.LookRotation(PokeRunner.Flat(leg.pts[1] - leg.pts[0])); _to = pos;
                if (Quaternion.Angle(g.GetRotation(), along) > 8f) { Face(g, along); return; }   // (comes back here afterwards)
                _dir = along * Vector3.forward; _rot = along; _crawled = false;
                if (PokeRunner.Instance == null || !PokeRunner.Instance.WalkCrawlStart(g, leg.pts[1], along)) { Plugin.Log.LogWarning("[Walk] she can't crawl now"); _stopping = true; State(Step.Finished); return; }
                State(Step.Crawl); return;
            }
            _pt = 0; _to = leg.pts[leg.pts.Count - 1];
            Vector3 way = PokeRunner.Flat(leg.pts[0] - pos);
            if (way.magnitude < 0.05f) { if (leg.pts.Count > 1) way = PokeRunner.Flat(leg.pts[1] - pos); else { _leg++; Begin(ai); return; } }
            _dir = way.normalized; _rot = Quaternion.LookRotation(_dir);
            turnParameters = CreateTurnParameters(g.giantessIK, "IdleAlt", g.GetRotation(), _rot);
            StartTurnAnimation(g.giantessIK, ref turnParameters, skipSmallTurn: true, skipFinalStep: true);
            if (_order.chase) SetRandomMarchIndex(ai, 3); else GetRandomMarchIndex(ai);
            State(Step.Turning); stateTime = 0f;
        }

        private void Face(Giantess g, Quaternion rot)
        {
            _rot = rot; _dir = _rot * Vector3.forward;
            turnParameters = CreateTurnParameters(g.giantessIK, "Idle", g.GetRotation(), _rot);
            StartTurnAnimation(g.giantessIK, ref turnParameters, skipSmallTurn: false, skipFinalStep: false);
            State(Step.FaceTurn); stateTime = 0f;
        }

        private void Rest(Giantess g)
        {
            CrossFadeTargetToIdle(g.giantessIK, 0.1f);
            foreach (var f in footIKOrder) f.nextStepState = FollowingStepState.CompleteIdle;
        }

        public override void BehaviourUpdate(GiantessAI giantessAI)
        {
            var g = giantessAI.giantess; var ik = giantessAI.giantessIK;
            _spine = Quaternion.RotateTowards(_spine, (state == Step.Look || state == Step.Stomp && !_stompBack) && !_stopping ? PokeRunner.OnPalms(g) ? StompBendHeld : StompBend : Quaternion.identity, Time.deltaTime * 45f);
            if (state == Step.Turning || state == Step.FaceTurn)
            {
                UpdateTurnAnimation(g, ref turnParameters);
                if (turnParameters.IsDoneAdvanced() && IsFeetGrounded)
                {
                    if (state == Step.FaceTurn || _stopping || wantsToBeInterrupted) { State(Step.Pause); Rest(g); }
                    else { State(Step.Walking); CrossFadeToRandomMarchIntroAnimatorStateSetup(ik); }
                }
            }
            else if (state == Step.Walking)
            {
                if (Chasing && IsFeetGrounded && !ChaseNear(g) && Vector3.Dot(g.GetRotation() * Vector3.forward, ToYou(g)) <= 0f) Stop("you are behind her");
                if (!_stopping && !_order.tag && InHerWay(g)) Stop("you are in the way");
                CrossFadeToRandomMarchLoopOutroAnimatorStateSetup(ik);
                if (IsFeetGroundedAndCompleteIdle) { _legDone = true; State(Step.Pause); }
            }
            else if (state == Step.Look) { if (_stopping || wantsToBeInterrupted || stateTime > (_order.tag ? 0.15f : StompLook) && !StompStart(giantessAI)) { g.expressionManager.eyeOverride.ClearBehaviour(); State(Step.Pause); } }
            else if (state == Step.Stomp) StompUpdate(giantessAI);
            else if (state == Step.Crawl) { if (_crawled) { _crawled = false; _legDone = true; State(Step.Pause); } }
            else if (state == Step.Pause && InAnimatorCurrentState(giantessAI.animator, "Idle"))
            {
                if (_stopping || wantsToBeInterrupted) { State(Step.Finished); Plugin.Log.LogInfo($"[Walk] stopped after {Time.time - _at:0.0} s"); }
                else
                {
                    if (_legDone) { _legDone = false; _leg++; }   // (not after the turn before a crawl)
                    Begin(giantessAI);
                }
            }
            // Never stuck: an animation that doesn't come to its end.
            if (state != Step.Finished && stateTime > (state == Step.Walking ? 120f : state == Step.Stomp ? 30f : 12f))
            {
                Plugin.Log.LogWarning($"[Walk] stuck in {state}: back to idle");
                Rest(g); State(Step.Finished); _next = null;
            }
            if (g.allowMovement && state == Step.Walking) Move(g);
            if (g.allowRotation) g.SetRotation(Quaternion.RotateTowards(g.GetRotation(), _rot, Time.deltaTime * g.GetRotationSpeed));
            base.BehaviourUpdate(giantessAI);
        }

        // ---- the game's stomp on a shrink house, on whatever house you marked
        private GiantessFootIK StompFoot(Giantess g) => _stompLeft ? (GiantessFootIK)g.giantessIK.leftFootIK : g.giantessIK.rightFootIK;

        private bool StompStart(GiantessAI ai)
        {
            var g = ai.giantess; var ik = ai.giantessIK; _stompLeft = Random.value < 0.5f;
            string anim = _stompLeft ? "AttackLeft" : "AttackRight";
            if (!ai.animator.HasState(0, Animator.StringToHash(anim))) { Plugin.Log.LogInfo("[Walk] no stomp animation here"); StompBreak(); return false; }
            StompFoot(g).nextStepState = FollowingStepState.MatchIdle;
            advancedOverrideAnimationId = anim; advancedOverrideBlendValueAtStart = false;
            CrossFadeTargetNormalizedTime(ik, anim, 0.1f); ai.hintIKTarget = 1f;
            State(Step.Stomp); stateTime = 0f; Plugin.Log.LogInfo($"[Walk] she stomps ({anim})");
            return true;
        }

        private void StompUpdate(GiantessAI ai)
        {
            var g = ai.giantess; var foot = StompFoot(g); bool idle = InAnimatorCurrentState(ai.animator, "Idle");
            if (!idle) _stompIn = true;
            if (_stompFound && !_stompBroke && Time.time - _stompFoundAt > 0.25f && (foot.armatureTransformLateUpdatePosition - foot.nextGroundedPosition).magnitude < 0.05f * PokeRunner.HipUnit(g)) StompBreak();
            if (!_stompIn || !idle || stateTime < (_order.tag ? 0.8f : 1.5f)) return;
            StompBreak(); g.expressionManager.eyeOverride.ClearBehaviour();
            foreach (var f in footIKOrder) f.nextStepState = FollowingStepState.CompleteIdle;
            State(Step.Pause);
        }

        // ---- a game of tag (PokeRunner.Tag.cs): the march of the missions' chase (GiantessBehaviourEndGameChase), every step aimed at you; near you she stamps on the spot
        /// <summary>You are out of her reach: she stops where she is.</summary>
        internal void TagWait() { if (_order != null && _order.tag && state == Step.Walking) Halt(); }
        internal static float ChaseRange(Giantess g) => Mathf.Max(g.GetPlayerSearchRange * 0.5f, 4f) * g.scale;
        internal bool IsChase => _order != null && _order.chase && state == Step.Walking;
        private bool Chasing => _order != null && _order.chase && !_stopping && state == Step.Walking;
        private static Vector3 ToYou(Giantess g) => PlayerDriver.LocalPlayer != null ? PokeRunner.Flat(PlayerDriver.LocalPlayer.transform.position - g.GetPosition()) : Vector3.zero;
        internal static bool ChaseNear(Giantess g) => ToYou(g).magnitude <= ChaseRange(g) * 0.75f;
        private void ChaseIK(GiantessAI ai, GiantessIK ik, GiantessLimbIK.StompingParameters p)
        {
            var g = ai.giantess; bool near = ChaseNear(g); float range = ChaseRange(g);
            p.targetDirection = g.GetRotation() * Vector3.forward; p.destinationRotation = g.GetRotation(); p.distanceFromDestination = 100f * g.scale; p.rotationOffset = 7f; p.checkPlayerInIdleAsWell = true;
            p.playerSearchDistance = near ? range * Mathf.Lerp(1f, 1.5f, stateTime * 0.5f) : range * 0.75f; p.forwardLandingDistanceMultiplierOffset = near ? -1f : -0.5f;
            OverrideMovementSpeedUpdate(g, near ? 0.25f : 1f, stateTime >= 1f, near); if (IsFeetGrounded) g.UpdateAnimationModifierSpeed(PokeRunner.TagPace);
            OnWalkingAnimatorIK(ai, ik, p);
        }

        private void StompBreak() { if (_stompBroke) return; _stompBroke = _order.done = true; if (_order.tag) PokeRunner.Instance?.TagLands(); else PokeRunner.Instance?.StompLands(); }   // (done, even if she is called away before her foot is back)

        /// <summary>From the animation: where her foot goes down, and when it comes back.</summary>
        public override void OnMessageReceived(GiantessAI giantessAI, string message)
        {
            base.OnMessageReceived(giantessAI, message);
            if (state != Step.Stomp) return;
            var g = giantessAI.giantess; var foot = StompFoot(g);
            if (message.Contains("findtarget"))
            {
                foot.SetNextGroundedValuesWithFootPositionAtPivotCenter(_stompLeft ? "AttackLeft" : "AttackRight", true, g.GetPosition(), g.GetRotation(), _order.stompAt);
                _stompFound = true; _stompFoundAt = Time.time; if (_order.tag) { } else PokeRunner.Instance?.StompFalls();
            }
            else if (message.Contains("return")) { StompBreak(); _stompBack = true; foot.SetNextGroundedValues("IdleAlt", true); }
        }

        public override Quaternion GetSpineRotationOffset(Giantess giantess) => _spine;

        /// <summary>Along the corners of this leg, in bends.</summary>
        private void Move(Giantess g)
        {
            float u = PokeRunner.HipUnit(g), step = Time.deltaTime * g.GetMovementSpeed; Vector3 pos = g.GetPosition();
            var pts = _leg < _order.legs.Count ? _order.legs[_leg].pts : null;
            if (_stopping || pts == null) { g.SetPosition(Vector3.MoveTowards(pos, _to, step)); return; }
            if (Chasing && ChaseNear(g))
            {   // (on the spot, turning after you)
                Vector3 you = ToYou(g); if (you.sqrMagnitude > 0.01f) _dir = Vector3.RotateTowards(_dir, you.normalized, 45f * Mathf.Deg2Rad * Time.deltaTime, 0f); _rot = Quaternion.LookRotation(_dir); return;
            }
            while (_pt < pts.Count - 1 && PokeRunner.Flat(pts[_pt] - pos).magnitude < 0.3f * u) _pt++;
            bool last = _pt >= pts.Count - 1; _to = pts[pts.Count - 1];
            Vector3 way = PokeRunner.Flat(pts[_pt] - pos);
            if (way.magnitude > 0.05f * u) { _dir = Vector3.RotateTowards(_dir, way.normalized, 60f * Mathf.Deg2Rad * Time.deltaTime, 0f); _rot = Quaternion.LookRotation(_dir); }
            if (last && way.magnitude < 0.5f * u || Vector3.Angle(_dir, way) < 3f) pos = Vector3.MoveTowards(pos, new Vector3(pts[_pt].x, pos.y, pts[_pt].z), step);
            else pos += _dir * step * Mathf.Clamp01(1.2f - Vector3.Angle(_dir, way) / 120f);   // slower in a sharp bend
            pos.y = Mathf.MoveTowards(pos.y, PokeRunner.WalkHeight(g, pos), u * Time.deltaTime);
            _to.y = PokeRunner.WalkHeight(g, _to);
            g.SetPosition(pos);
        }

        /// <summary>What is left of this leg, around its corners.</summary>
        private float Left(Giantess g)
        {
            Vector3 p = g.GetPosition();
            if (_stopping || state != Step.Walking || _leg >= _order.legs.Count) return PokeRunner.Flat(_to - p).magnitude;
            var pts = _order.legs[_leg].pts; float sum = 0f;
            for (int i = _pt; i < pts.Count; i++) { sum += PokeRunner.Flat(pts[i] - p).magnitude; p = pts[i]; }
            return sum;
        }

        private bool InHerWay(Giantess g)
        {
            var pl = PlayerDriver.LocalPlayer; if (pl == null || PokeRunner.OnPalms(g)) return false;
            float u = PokeRunner.HipUnit(g); Vector3 d = PokeRunner.Flat(pl.transform.position - g.GetPosition());
            float ahead = Vector3.Dot(d, _dir), side = (d - _dir * ahead).magnitude, left = Left(g);
            return left > 0.1f * u && ahead > -0.2f * u && ahead < Mathf.Min((PokeRunner.Instance != null && PokeRunner.Instance.BlTakes(g) ? PokeRunner.BlStop : PokeRunner.WalkBlock) * u, left + 0.6f * u) && side < PokeRunner.WalkLane * u;
        }

        public override void BehaviourEnd(GiantessAI giantessAI)
        {
            var g = giantessAI.giantess;
            g.allowMovement = g.allowRotation = false;
            g.expressionManager.eyeOverride.ClearBehaviour(); g.expressionManager.mouthOverride.ClearBehaviour();
            g.ClearAnimationModifierSpeed();
            foreach (var f in footIKOrder) f.nextStepState = FollowingStepState.CompleteIdle;
        }

        public override void BehaviourAttemptSendInterrupt(GiantessAI giantessAI, GiantessAI.BehaviourPayload payload)
        {
            base.BehaviourAttemptSendInterrupt(giantessAI, payload);
            _next = null; Stop("the game needs her");
        }

        public override AttentionArea GetAttentionArea(GiantessAI giantessAI)
        {
            var g = giantessAI.giantess; float s = g.scale;
            if (_order != null && _order.stomp && (state == Step.Look || state == Step.Stomp || state == Step.FaceTurn)) return AttentionArea.CreateBasicAttentionArea(this, 66, _order.stompAt, 0f, s, canFollowPlayer: false);
            if (Mathf.Repeat(Time.time, 9f) < 4f && PokeRunner.PalmLook(g, out var you))   // you on her palms: now ahead, now at you
                return AttentionArea.CreateDetailedAttentionArea(this, 65, you, AttentionArea.Area.CreateFaceAreaSoftFocus(), AttentionArea.Area.CreateEyeArea(s * 0.5f), canFollowPlayer: false);
            if (_order != null && _order.toYou)
                return AttentionArea.CreateDetailedAttentionArea(this, 64, PlayerDriver.GetCameraPosition(), AttentionArea.Area.CreateFaceAreaSoftFocus(), AttentionArea.Area.CreateEyeArea(s * 0.5f), canFollowPlayer: false);
            return AttentionArea.CreateBasicAttentionArea(this, 0, g.GetPosition() + _dir * s * 30f, s * 10f, s);
        }

        public override void OnCustomAnimatorIK(GiantessAI giantessAI, GiantessIK giantessIK, int layerIndex)
        {
            var g = giantessAI.giantess;
            g.allowMovement = g.allowRotation = state == Step.Walking;
            var p = new GiantessLimbIK.StompingParameters
            {
                destinationPosition = _to, destinationRotation = _rot, targetDirection = _dir,
                distanceFromDestination = Left(g),
                marcheIdCycle = GetRandomMarchAnimatorState(),
                footPriorityAnimationId = advancedOverrideAnimationId, footPriorityBlendValueAtStart = advancedOverrideBlendValueAtStart,
            };   // (no playerSearchDistance: her feet don't aim at you)
            if (Chasing) { ChaseIK(giantessAI, giantessIK, p); return; }
            OverrideMovementSpeedUpdate(g, 1f, state == Step.Walking && stateTime < 1f);
            if (state == Step.Stomp)
            {
                p.idleIdCycle = "IdleAlt"; p.ignoreNonSlantedCheck = true; p.minYGroundOffset = _stompFound ? 0f : Mathf.Min(8f, 2.7f * g.scale); p.destinationPosition = g.GetPosition(); p.distanceFromDestination = 0f;
                OnTransitionAnimatorIK(giantessAI, giantessIK, p); return;
            }
            if (state == Step.Turning || state == Step.FaceTurn) OnTurningAnimatorIK(giantessAI, giantessIK, p);
            else OnWalkingAnimatorIK(giantessAI, giantessIK, p);
        }
    }
}
