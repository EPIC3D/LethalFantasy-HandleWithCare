using System.Collections;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>
    /// Akipo grown by the stone, or by a potion poured over her when she was small (the same growing): setting off on a walk of her own she trips now and then (three ways: flat on her face, or back onto her bottom), with a great thud (what breaks under her, breaks), and
    /// gets up again. Never with you or a house in her hands, round the twins if she can (you are on your own: you are thrown out from under her), only where the ground is level. Lobby only.
    /// </summary>
    public partial class PokeRunner
    {
        private const float TripChance = 0.12f, TripWall = 0.55f, TripYou = 0.25f, TripAgain = 75f, TripAgainThere = 35f;   // setting off for no reason; a walk through a wall; so much more if she would land on you; seconds

        /// <summary>One way to fall. Clip seconds: she begins; hits the ground; lies still; getting up from, till. Hip heights: how far her hips go, how far any of her reaches. Turn: she ends up turned by that (degrees).</summary>
        private sealed class TripKind { public string fall, rise; public float start, hit, lies, rest, up, stood, far, reach, turn; public bool back; }
        private static readonly TripKind[] TripKinds = {
            new TripKind { fall = "hwc_tripping", rise = "hwc_standing_up", start = 0.1f, hit = 1.45f, lies = 2.6f, rest = 0.7f, up = 2.6f, stood = 8.9f, far = 3.2f, reach = 3.9f },       // some hasty steps, flat on her face
            new TripKind { fall = "hwc_trip_back", rise = "hwc_trip_back_up", start = 0.3f, hit = 1.4f, lies = 3.2f, rest = 0.5f, up = 2.5f, stood = 6.5f, far = 2.1f, reach = 2.7f, back = true },   // staggers back, sits down hard
            new TripKind { fall = "hwc_trip_slip", rise = "hwc_trip_slip_up", start = 0.1f, hit = 0.85f, lies = 2.2f, rest = 0.7f, up = 2.5f, stood = 6.5f, far = 0.95f, reach = 1.7f, turn = -53f, back = true } };   // slips, onto her bottom where she stands
        private const float TripShort = 1.9f;   // hip heights she needs when she goes down nearly on the spot
        private int _trLast = -1;
        private Giantess _trG; private float _trNext = -1f; private bool _trWant; private AudioSource _trAudio; private System.Action _dTripTest;

        private float _trTest;
        /// <summary>Debug mode, the End key: she trips as soon as she can (at any size but the small one).</summary>
        private void TripTest()
        {
            if (Input.GetKeyDown(KeyCode.End)) { _trTest = Time.time + 30f; _trTold = null; Log.LogInfo("[Stone] test: she is to trip"); }
            if (_trTest <= 0f || !(_trG is null)) return; if (Time.time > _trTest) { _trTest = 0f; Log.LogInfo("[Stone] test: no fall, " + (_trWhy ?? "she never had the chance")); return; }
            if (_trWhy != null && _trWhy != _trTold) { _trTold = _trWhy; Log.LogInfo("[Stone] test: not yet, " + _trWhy); }
            Giantess g = null; foreach (var x in AllGiantesses()) if (IsAkipo(x)) g = x; if (g == null || g.animator == null) return;
            if (IsTiny(g)) { _trWhy = "she is small"; return; }
            if (Walking(g)) { _trWhy = "she is walking"; if (g.aiLogic.currentBehaviour is LobbyWalk w && Time.frameCount % 60 == 0) w.Halt(); return; }
            _trWhy = IsGrowing(g) ? "she is growing" : StoneGrowBusy(g, false); if (_trWhy == null && TripMaybe(g, true)) _trTest = 0f;
        }
        private string _trWhy, _trTold, _trNo; private float _trLook;

        private FeetSnapshot _trFeet; private Vector3 _trStood; private bool _trWallSeen;
        /// <summary>She sets off: how she stands (a fall in the middle of a step ends in this stance), and a new chance to stumble over something on this walk.</summary>
        private void TripStance(Giantess g)
        {
            var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips); if (hips == null) return;
            _trFeet = SnapFeet(g); _trStood = Quaternion.Inverse(g.GetRotation()) * Flat(hips.position - g.GetPosition()) / HipUnit(g); _trWallSeen = false;
        }

        /// <summary>Walking, a few times a second: a wall (not a house) under her feet may cost her her footing (onto her bottom). One chance every walk.</summary>
        private bool TripCross(Giantess g)
        {
            if (_trWallSeen || !(_trG is null) || !_trFeet.ok || !(g.aiLogic?.currentBehaviour is LobbyWalk w) || !w.CanSteer) return false;
            float u = HipUnit(g); Vector3 at = g.GetPosition() + Flat(g.transform.forward).normalized * 0.25f * u; string what = null;
            int n = Physics.OverlapCapsuleNonAlloc(at + Vector3.up * 0.05f * u, at + Vector3.up * 0.3f * u, 0.16f * u, SrHits, ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n && what == null; i++)
            {
                var c = SrHits[i]; if (WalkIgnores(c) || c.name.StartsWith("OOB", System.StringComparison.Ordinal) || c.name.StartsWith("HWC.", System.StringComparison.Ordinal) || c.GetComponentInParent<Giantess>() != null || c.bounds.size.y < 0.03f * u) continue;
                if (TripIsWall(c.transform)) what = c.name;
            }
            if (what == null) return false;
            _trWallSeen = true;
            bool onYou = TripOverYou(g, true, 2.3f), falls = Random.value < TripWall + (onYou ? TripYou : 0f); if (_debug.Value) Log.LogInfo($"[Stone] she walks through a wall ({what}{(onYou ? ", you right behind her" : "")}){(falls ? ": her foot catches" : "")}");
            return falls && TripMaybe(g, over: true);
        }
        /// <summary>Would she land on you, falling that way as she stands now?</summary>
        private static bool TripOverYou(Giantess g, bool back, float reach)
        {
            var pl = PlayerDriver.LocalPlayer; if (pl == null) return false; float u = HipUnit(g); Vector3 dir = Flat(g.transform.forward).normalized * (back ? -1f : 1f), d = Flat(pl.transform.position - g.GetPosition()); float along = Vector3.Dot(d, dir);
            return along > 0f && along < reach * u && (d - dir * along).magnitude < 0.35f * u;
        }
        private static bool TripIsWall(Transform t)
        {
            if (t.GetComponentInParent<CastleWallRenderer>() != null) return true;
            for (int i = 0; t != null && i < 4; t = t.parent, i++) { string s = t.name.ToLowerInvariant(); if (s.Contains("house") || s.Contains("hosue") || s.Contains("building")) return false; if (s.Contains("wall") || s.Contains("palisade") || s.Contains("fence") || s.Contains("gate")) return true; }
            return false;
        }

        /// <summary>She is about to walk or to turn about: does she trip instead? Wherever there is room for all of her. (Wanted, but no room: at one of the next times.)</summary>
        private bool TripMaybe(Giantess g, bool test = false, bool over = false)   // over: a wall, in the middle of a walk: always backwards
        {
            if (!test && Time.time < _trNext - (over ? TripAgain - TripAgainThere : 0f)) return false;
            if (GpOn || HhOn || _sgEnd || _shOn && !over || _gpWait != null || _utG != null || _paFade != null) { _trWhy = "her hands are full"; return false; }
            if (!test && !over) { _trWant |= Random.value < TripChance + (TripOverYou(g, true, 2.3f) || TripOverYou(g, false, 3.5f) ? TripYou * 0.4f : 0f); if (!_trWant) return false; }
            var pl = PlayerDriver.LocalPlayer; if (pl == null || pl.footGrabbed || TinyClipOf(TripKinds[0].fall) == null) return false;
            if (!over && Time.time < _trLook) { _trWhy = _trNo; return false; } _trLook = Time.time + 0.5f;
            string first = null;
            var order = new System.Collections.Generic.List<int>(); for (int i = 0; i < TripKinds.Length; i++) if ((over ? TripKinds[i].back : i != _trLast) && TinyClipOf(TripKinds[i].fall) != null && TinyClipOf(TripKinds[i].rise) != null) order.Insert(Random.Range(0, order.Count + 1), i);
            for (int n = 0; n < order.Count * 3; n++)
            {   // each way: with all her steps, then nearly on the spot; last of all (a giantess) over the twins at her feet, if it can't be helped
                int how = n < order.Count * 2 ? n % 2 : 2, which = order[how < 2 ? n / 2 : n - order.Count * 2]; var kind = TripKinds[which];
                Vector3 dir = Flat(g.transform.forward).normalized * (kind.back ? -1f : 1f);   // (as she stands: nobody turns round first to trip)
                if (!TripRoom(g, dir, kind, how, out float go, out string why)) { first = first ?? why; continue; }
                _trWant = false; _trNext = Time.time + TripAgain; _trWhy = _trNo = null; _trLast = which; if (g.aiLogic.currentBehaviour is LobbyWalk w) w.Drop(g); StartCoroutine(TripRun(g, dir, kind, go, over)); return true;
            }
            _trWhy = _trNo = "no room: " + first; if (test || _debug.Value) Log.LogInfo($"[Stone] she would trip, but there is no room ({first} before her)"); return false;
        }

        /// <summary>go: how far on she stands up again (hip heights; -1: wherever the steps take her).</summary>
        private bool TripRoom(Giantess g, Vector3 dir, TripKind kind, int how, out float go, out string why)
        {
            float u = HipUnit(g), len = how == 0 ? kind.reach : Mathf.Min(TripShort, kind.reach); Vector3 at = g.GetPosition(), to = at + dir * len * u; go = how == 0 ? -1f : Mathf.Min(0.9f, kind.far); why = null;
            if (how > 0 && u > SrBig)
            {   // far bigger than the lobby: she may lie over its edge, only her feet need ground; what is behind her is out of the way
                bool Under(Vector3 p) { p -= at; p = Flat(p); float along = Vector3.Dot(p, dir); return along > 0f && along < len * u && (p - dir * along).magnitude < 0.3f * u; }
                if (how == 1) foreach (var x in AllGiantesses()) if (x != null && x != g && Under(x.GetPosition())) { why = "a twin"; return false; }
                float far = Mathf.Max(SrRange, Mathf.Min(2.5f * u, 160f)); bool homed = _walkHome.TryGetValue(g, out var h);
                foreach (float l in new[] { Mathf.Min(0.9f, kind.far), 0.45f, 0f })
                {
                    go = l; if (l == 0f) break; Vector3 p = at + dir * l * u;
                    if ((!homed || Flat(p - h.pos).magnitude < far) && Physics.Raycast(p + Vector3.up * 100f, Vector3.down, 400f, 1 << AttachToGroundBase.groundLayer, QueryTriggerInteraction.Ignore)) break;
                }
                return true;
            }
            if (how == 2) { why = "a twin"; return false; }
            if (_walkHome.TryGetValue(g, out var home) && Flat(to - home.pos).magnitude > Mathf.Max(SrRange, 4.5f * u)) { why = "too far from her place"; return false; }
            if (!SrClear(g, at, to, u, out why, overYou: true)) return false;
            float y = AttachToGroundBase.GetGroundPosition(at).y;
            for (int i = 1; i <= 6; i++) if (Mathf.Abs(AttachToGroundBase.GetGroundPosition(Vector3.Lerp(at, to, i / 6f)).y - y) > 0.12f * u) { why = "not level"; return false; }
            foreach (var x in AllGiantesses())
            {
                if (x == null || x == g) continue; Vector3 d = Flat(x.GetPosition() - at); float along = Mathf.Clamp(Vector3.Dot(d, dir), 0f, len * u); if ((d - dir * along).magnitude < 0.6f * u + 0.4f * HipUnit(x)) { why = "a twin"; return false; }
            }
            return true;
        }

        private bool _trFree;
        /// <summary>From the patch: tripping, her feet belong to the fall. (Else the game nails her soles to the ground, whatever her legs do.)</summary>
        internal static bool TripFeetFree(Giantess g)
        {
            var me = Instance; if (me == null || g == null || !(me._trFree && !(me._trG is null) && me._trG == g) && !(me._baFree && !me._baPlant && !(me._baG is null) && me._baG == g)) return false;
            var an = g.animator;
            foreach (var goal in new[] { AvatarIKGoal.LeftFoot, AvatarIKGoal.RightFoot, AvatarIKGoal.LeftHand, AvatarIKGoal.RightHand }) { an.SetIKPositionWeight(goal, 0f); an.SetIKRotationWeight(goal, 0f); }
            an.SetIKHintPositionWeight(AvatarIKHint.LeftKnee, 0f); an.SetIKHintPositionWeight(AvatarIKHint.RightKnee, 0f); return true;
        }

        private static void TripFace(Giantess g, ExpressionEnum eye, ExpressionEnum mouth) { try { g.expressionManager.eyeOverride.SetEvent(eye); g.expressionManager.mouthOverride.SetEvent(mouth); } catch { } }

        private IEnumerator TripRun(Giantess g, Vector3 dir, TripKind kind, float go, bool walking)
        {
            var an = g.animator; var hips = an.GetBoneTransform(HumanBodyBones.Hips); if (hips == null) yield break;
            _trG = g; WalkRemember(g); float u = HipUnit(g), yLerp = g.yOffsetLerp, slow = Mathf.Clamp(Mathf.Sqrt(6f / u), 0.38f, 0.85f); var feet = walking ? _trFeet : SnapFeet(g); Vector3 from = g.GetPosition(), stood = walking ? g.GetRotation() * _trStood * u : Flat(hips.position - from), shift = Vector3.zero;
            Log.LogInfo($"[Stone] she trips: {kind.fall.Substring(4)}, {Vector3.Angle(dir, Flat(PlayerDriver.GetPlayerPosition() - from)):0} degrees off you ({u:0} m up to her hips{(go < 0f ? "" : $", nearly on the spot, up again {go * u:0} m on")})");
            Found("trip"); TripSoundReady(g);
            HoldFidgets(g); FoursLimbs(g, true);
            var graph = PlayableGraph.Create("HWC.Trip"); graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime); var mix = AnimationMixerPlayable.Create(graph, 2);
            AnimationClipPlayable Clip(string n, int i) { var c = AnimationClipPlayable.Create(graph, TinyClipOf(n)); c.SetApplyFootIK(false); c.SetApplyPlayableIK(false); c.SetSpeed(0f); graph.Connect(c, 0, mix, i); return c; }
            var fall = Clip(kind.fall, 0); var rise = Clip(kind.rise, 1); mix.SetInputWeight(0, 1f); mix.SetInputWeight(1, 0f);
            var res = AnimationPlayableOutput.Create(graph, "trip", an); res.SetSourcePlayable(mix); res.SetWeight(0f); graph.Play(); _trFree = true;
            float t = kind.start, up0 = kind.lies + kind.rest, end = up0 + (kind.stood - kind.up), breakAt = 0f; int stage = 0; bool ok = true, hitYou = false; Vector3 root = from; Quaternion faced = g.GetRotation();
            try
            {
            while (t < end)
            {
                if (g == null || !InLobbyNow || g.aiLogic == null) { ok = false; break; }
                float dt = Time.deltaTime; t += dt * slow; HoldFidgets(g); _solidOffUntil = Mathf.Max(_solidOffUntil, Time.time + 0.2f);
                fall.SetTime(Mathf.Min(t, kind.lies)); rise.SetTime(kind.up + Mathf.Max(0f, t - up0)); float r = Mathf.SmoothStep(0f, 1f, (t - up0) / 0.7f); mix.SetInputWeight(0, 1f - r); mix.SetInputWeight(1, r);
                float e = Mathf.SmoothStep(0f, 1f, Mathf.Min((t - kind.start) / 0.25f, (end - t) / 0.7f));
                if (t > end - 0.7f)
                {   // on her feet: from here on she stands where she got up
                    if (shift == Vector3.zero) { root = g.GetPosition(); faced = g.GetRotation(); shift = Flat(hips.position - root) - stood; FoursIdle(g); }
                    var turned = Quaternion.Euler(0f, kind.turn * (1f - e), 0f); Vector3 over = root + stood + shift, p = over - turned * (stood + shift * e), last = over - Quaternion.Euler(0f, kind.turn, 0f) * stood;   // (her hips stay where they are)
                    p.y = Mathf.Lerp(root.y, WalkHeight(g, last), 1f - e); g.SetPosition(p); g.SetRotation(faced * turned); PlaceFeet(g, feet);
                }
                else if (go >= 0f)
                {   // no room for the steps: she is held back as she stumbles, and pushes herself back up to where there is ground
                    float d = Vector3.Dot(Flat(hips.position - g.GetPosition()) - stood, dir), on = Mathf.Lerp(d * Mathf.Min(1f, 1.1f / kind.far), go * u, Mathf.SmoothStep(0f, 1f, (t - up0) / (end - 0.9f - up0)));
                    Vector3 p = from + dir * (on - d); p.y = g.GetPosition().y; g.SetPosition(p);
                }
                res.SetWeight(e);
                var rig = g.attentionManager != null ? g.attentionManager.headRig : null; if (rig != null) rig.weight = Mathf.Min(rig.weight, 1f - e);   // (her head belongs to the fall)
                if (stage == 0 && t > kind.hit - 0.65f) { stage = 1; TripFace(g, ExpressionEnum.Shock, ExpressionEnum.MouthO); SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_TITLE_RANDOM_13_1", DialogueExpression.Shocked), true); }   // Oh my goodness!
                if (t > kind.hit - 0.3f && t < kind.hit + 0.75f && _destroyWhenGrown && IsGrown(g) && Time.time > breakAt) { breakAt = Time.time + 0.12f; BreakAround(g); }
                if (!hitYou && t > kind.hit - 0.1f && t < kind.hit + 0.35f && TripOnYou(g)) hitYou = true;
                if (stage == 1 && t > kind.hit) { stage = 2; TripThud(g, hips.position); TripFace(g, ExpressionEnum.Happy, ExpressionEnum.MouthI); }
                if (stage == 2 && t > up0 + 1.2f) { stage = 3; TripFace(g, ExpressionEnum.EmbarrasedMax, ExpressionEnum.MouthI); }
                yield return null;
            }
            }
            finally
            {   // (whatever happens: never left lying there)
                if (graph.IsValid()) graph.Destroy();
                _trFree = false; _trG = null; try { if (g != null) { g.expressionManager.eyeOverride.ClearEvent(); g.expressionManager.mouthOverride.ClearEvent(); } } catch { }
                if (g != null) { FoursLimbs(g, false); g.yOffsetLerp = yLerp; }
            }
            if (g == null || !ok) yield break;
            PlaceFeet(g, feet); try { g.ForceUpdateYOffset(); FoursReground(g); } catch { }
            _srAt = Mathf.Max(_srAt, Time.time + 8f); Log.LogInfo($"[Stone] on her feet again, {Flat(g.GetPosition() - from).magnitude:0} m further on");
            if (hitYou)
            {
                SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_GROW_END_40_1", DialogueExpression.Shocked), true);                    // Little one, are you okay?
                SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_HOUSE_SURVIVED_BARELY_10_1", DialogueExpression.Embarrased), true);    // There you are! I thought I actually squished you
            }
            else switch (Random.Range(0, 3))
            {
                case 0: SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_EVENT_NIGHTGOWN_STORY_1_34", DialogueExpression.Embarrased), true); break;   // I could tell people were getting worried about my size. What if I tripped and fell over?!
                case 1: SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_GROW_END_27_3", DialogueExpression.Embarrased), true); break;                 // I can't imagine what would happen if I fell on you
                default: SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_GROW_END_28_2", DialogueExpression.Embarrased), true); break;                // Careful little one… I may lose my balance
            }
            TripTwins(kind.back);
        }

        private int _trTwin = -1;
        /// <summary>The twins saw it: mostly one of them has something to say, never the same twice running.</summary>
        private void TripTwins(bool bottom)
        {
            if (Random.value > 0.7f) return; bool red = false, blue = false;
            foreach (var x in AllGiantesses()) if (x != null && x.dialogue != null && TwinFree(x)) { if (x.dialogue.character == CharacterType.RedTwin) red = true; else blue = true; }
            var can = new System.Collections.Generic.List<int>(); if (blue) can.AddRange(new[] { 0, 1, 2 }); if (red) { can.AddRange(new[] { 3, 4, 5 }); if (bottom) can.AddRange(new[] { 6, 7, 6, 7 }); } can.RemoveAll(n => n == _trTwin); if (can.Count == 0) return;
            CharacterType R = CharacterType.RedTwin, B = CharacterType.BlueTwin;
            switch (_trTwin = can[Random.Range(0, can.Count)])
            {
                case 0: SayIdle(B, One("BLUETWIN_DIALOGUE_TITLE_RANDOM_10_1", DialogueExpression.Neutral), true); break;                   // I really need to be careful. I could trip on a building and then fall on my face
                case 1:
                    SayIdle(B, One("REDTWIN_DIALOGUE_WALKING_ACCIDENT_DEATH_6_3_B", DialogueExpression.NeutralTilt), true);                // (Blue's line) Are you sure you're just not getting clumsy with your size?
                    SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_EVENT_FMASSAGE_MINIGAME_TENSION_8_R", DialogueExpression.Embarrased), true); break;   // I-I know… s-sorry about that. It's hard not to be, given my size…
                case 2: SayIdle(B, One("BLUETWIN_DIALOGUE_LARGEMODE_DEATH_6_2", DialogueExpression.Shocked), true); break;                 // The whole world shaking…
                case 3: SayIdle(R, One("REDTWIN_DIALOGUE_GROW_END_29_3", DialogueExpression.Smug), true); break;                           // Dang girl, your legs are shaking so much. You might fall over at any moment
                case 4: SayIdle(R, One("REDTWIN_DIALOGUE_STATUE_ATTACK_REPEAT_2_1", DialogueExpression.Smug), true); break;                // I really thought you would have been more careful
                case 5: SayIdle(R, One("REDTWIN_DIALOGUE_GROW_END_22_2", DialogueExpression.Smug), true); break;                           // Unbalanced in the best possible way
                case 6: SayIdle(R, One("BLUETWIN_DIALOGUE_TITLE_RANDOM_12_R", DialogueExpression.Smug), true); break;                      // (Red's line) Literally nobody can avoid your butt
                default: SayIdle(R, One("BLUETWIN_DIALOGUE_LEVELSTART_LONGDAY_1_R", DialogueExpression.Smug), true); break;                // (Red's line) A place finally big enough for your gigantic butt
            }
        }

        /// <summary>You are where she comes down: thrown out to the side, as when she grows where you stand. (Nothing worse: this is the lobby.)</summary>
        private bool TripOnYou(Giantess g)
        {
            var pl = PlayerDriver.LocalPlayer; if (pl == null || pl.controller == null || pl.footGrabbed || pl.stunned || pl.killed) return false;
            var an = g.animator; float u = HipUnit(g); Vector3 at = pl.transform.position, off = Vector3.zero; bool under = false;
            foreach (var (a, b, r) in new[] { (HumanBodyBones.Head, HumanBodyBones.Hips, 0.28f), (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftFoot, 0.14f), (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightFoot, 0.14f) })
            {
                var p = an.GetBoneTransform(a); var q = an.GetBoneTransform(b); if (p == null || q == null) continue;
                Vector3 way = q.position - p.position, flat = Flat(way); float k = flat.sqrMagnitude > 1e-4f ? Mathf.Clamp01(Vector3.Dot(Flat(at - p.position), flat) / flat.sqrMagnitude) : 0f;
                Vector3 near = p.position + way * k, d = Flat(at - near); if (d.magnitude > r * u + 0.5f || Mathf.Abs(near.y - at.y) > 0.45f * u) continue;
                under = true; off = d.magnitude > 0.05f ? d : Vector3.Cross(Vector3.up, flat); break;
            }
            if (!under) return false;
            off = off.sqrMagnitude > 1e-4f ? off.normalized : g.transform.right;
            if (pl.immuneToStun > 0 || pl.shrunk) pl.Knockup(off, 1f); else pl.SendFlyingStun(-off, pl.controller.m_Jumping, 1.6f, 0.8f);   // (the game refuses the fall in the first case)
            Log.LogInfo("[Stone] she falls on you: you are thrown clear"); return true;
        }

        /// <summary>All of her comes down at once: the ground shakes.</summary>
        private void TripThud(Giantess g, Vector3 at)
        {
            float far = Vector3.Distance(PlayerDriver.GetPlayerPosition(), at), s = g.scale, k = 1f - Mathf.InverseLerp(40f * s, 220f * s, far); int step = TripStep(s);
            TripBoom(g, at, step, 1f); if (k > 0.02f) Sig("Jolt", k);
            StartCoroutine(TripShake(g, k, Mathf.Lerp(0.7f, 1.3f, step / 5f), at, step));
        }

        /// <summary>The jolt, and the rest of her coming down right after it.</summary>
        private IEnumerator TripShake(Giantess g, float k, float power, Vector3 at, int step)
        {
            if (k > 0.02f) CameraShake.Shake(Mathf.Lerp(0.5f, 1.6f, k), power * k);
            yield return new WaitForSeconds(0.45f);
            if (g == null || !InLobbyNow) yield break;
            TripBoom(g, at, step, 0.5f); if (k > 0.02f) { CameraShake.Shake(Mathf.Lerp(0.4f, 1.2f, k), 0.5f * power * k); Sig("Jolt", 0.5f * k); }
        }

        /// <summary>Which of the game's six footstep sounds is hers at this size (Giantess foot stats: 30, 90, 180, 360, 720, 1440 m).</summary>
        private static int TripStep(float scale) => scale < 3f ? 0 : scale < 6f ? 1 : scale < 12f ? 2 : scale < 24f ? 3 : scale < 48f ? 4 : 5;

        /// <summary>The footsteps of somebody at least one size bigger, and the game's hardest stomp.</summary>
        private static AudioClip[] TripSteps(Giantess g, int step)
        {
            var f = g.footStats; if (f == null) return null; var all = new[] { f.audio30m, f.audio90m, f.audio180m, f.audio360m, f.audio720m, f.audio1440m };
            for (int i = Mathf.Min(step + 1, 5); i < 6; i++) if (all[i] != null && all[i].Length > 0) return all[i];
            for (int i = step; i >= 0; i--) if (all[i] != null && all[i].Length > 0) return all[i];
            return null;
        }
        private static AudioClip[] TripStomps() { var am = AudioManager.Instance; return am != null ? am.GetRandomAudioClips(SoundType.GiantessStepInteractionLvl3) : null; }

        /// <summary>As she starts to fall: the game only keeps the sounds of her own size in memory.</summary>
        private void TripSoundReady(Giantess g)
        {
            try { foreach (var set in new[] { TripSteps(g, TripStep(g.scale)), TripStomps() }) if (set != null) foreach (var c in set) if (c != null && c.loadState == AudioDataLoadState.Unloaded) c.LoadAudioData(); }
            catch (System.Exception e) { Log.LogWarning("[Stone] thud: " + e.Message); }
        }

        private void TripBoom(Giantess g, Vector3 at, int step, float loud)
        {
            try
            {
                var am = AudioManager.Instance; float s = Mathf.Max(0.5f, g.scale);
                if (_trAudio == null) { var o = new GameObject("HWC.Thud"); _trAudio = o.AddComponent<AudioSource>(); _trAudio.playOnAwake = false; _trAudio.spatialBlend = 1f; _trAudio.dopplerLevel = 0f; }
                var mine = PlayerDriver.LocalPlayer != null ? PlayerDriver.LocalPlayer.cameraAudioSFX : null; if (mine != null && mine.audioSource != null) _trAudio.outputAudioMixerGroup = mine.audioSource.outputAudioMixerGroup;   // follows the game's volume
                _trAudio.transform.position = at; _trAudio.minDistance = 24f * s; _trAudio.maxDistance = 150f * s;   // (her steps: 16 and 96)
                _trAudio.pitch = step == 5 ? 0.75f : 0.9f;   // (nothing bigger than the biggest: lower)
                string Play(AudioClip[] set, float v) { if (set == null || set.Length == 0) return "none"; var c = set[Random.Range(0, set.Length)]; if (c == null) return "none"; _trAudio.PlayOneShot(c, v * loud); return $"{c.name} ({c.loadState})"; }
                string a = Play(TripSteps(g, step), 1f), b = Play(TripStomps(), 0.9f);
                if (loud >= 1f) { var d = am != null ? am.GetRandomAudioClip(SoundType.BuildingDust) : null; if (d != null) _trAudio.PlayOneShot(d, 0.8f); Log.LogInfo($"[Stone] thud: step size {step} of 5, {a}, stomp {b}"); }
            }
            catch (System.Exception e) { Log.LogWarning("[Stone] thud: " + e.Message); }
        }
    }
}
