using System.Collections;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Akipo, lobby free roam: hop a few times close in front of her and she crouches down and pats YOUR head (the
    /// animation of the game's own headpat scene). You stay completely free: no camera, no lock, her hand follows you
    /// and doesn't push you. Walk away and she stands up again, back to her usual spot and facing.
    /// </summary>
    public partial class PokeRunner
    {
        private ConfigEntry<bool> _petYouOn;
        private ConfigEntry<int> _petYouJumps;
        private ConfigEntry<float> _petYouSpeed;

        private void BindPetYou(ConfigFile cfg)
        {
            _petYouOn = cfg.Bind("PetYou", "Enabled", true, "Akipo, lobby free roam: jump a few times close in front of her and she crouches down to pat your head (with [Ask] Enabled she asks first). You can move freely; walk away and she stands up again.");
            _petYouJumps = cfg.Bind("PetYou", "Jumps", 3, "How many jumps (close to her, shortly after one another) ask for it.");
            _petYouSpeed = cfg.Bind("PetYou", "AnimationSpeed", 1.8f, "Speed of the patting animation (1 = as slow as in the game's own scene).");
        }

        // distances in units of her hip height; the hand's spot in front of her is measured from the game's animation
        private const float PetNear = 1.0f, PetLeave = 1.25f, PetFrontAngle = 90f, PetSideAngle = 65f, PetHandYaw = 8f;
        private const float PetJumpGap = 2.5f;   // seconds between two jumps, at most

        private int _petHops; private float _petHopAt = -99f; private bool _petWasJumping;
        private Giantess _petG;                  // she is patting you (or on her way down / up)
        private bool _petReach;                  // her hand should be at your head now
        private float _petW;                     // 0 = the animation's own arm, 1 = her palm on your head
        private bool _petMeanOn, _petGoalOn;
        private Vector3 _petMean, _petGoal, _petGoalV;
        private System.Action _dUpdatePetYou;

        private static readonly (string, DialogueExpression)[] PetStartLines =
        {
            ("AKIPO_DIALOGUE_EVENT_PET_INTRO_F_1", DialogueExpression.OpenSmile),
            ("AKIPO_DIALOGUE_EVENT_PET_ANIM_NORMAL", DialogueExpression.Happy),
        };
        private static readonly (string, DialogueExpression)[] PetLines =
        {
            ("AKIPO_DIALOGUE_EVENT_PET_INTRO_F_3", DialogueExpression.OpenSmile),
            ("AKIPO_DIALOGUE_EVENT_PET_INTRO_F_5", DialogueExpression.OpenSmile),
            ("AKIPO_DIALOGUE_EVENT_PET_WHY_CUTE_SIZE_6", DialogueExpression.Glowing),
        };

        private static readonly (string, DialogueExpression)[] PetEndLines =
        {
            ("AKIPO_DIALOGUE_EVENT_PET_RETURN_1", DialogueExpression.Smile),            // I think that's enough for now, but you can ask again later
            ("AKIPO_DIALOGUE_EVENT_PET_RESPONSE_NORMAL_1", DialogueExpression.Happy),   // You're very welcome. Now let's head back out there
        };

        /// <summary>You ended it yourself (walked off): a closing line. Not when she got annoyed or something else took you.</summary>
        private void PetGoodbye(Giantess g, (string, DialogueExpression)[] lines)
        {
            if (PetYouFree(PlayerDriver.LocalPlayer) && PetMoodOk(g)) SayIdle(CharacterType.Akipo, lines, queue: true);
        }

        internal static float HipUnit(Giantess g) => Mathf.Max(0.01f, g.animator.humanScale * g.animator.transform.lossyScale.y);

        /// <summary>You walk about on your own: not held, climbing, kissed, eaten or in a nest.</summary>
        private bool PetYouFree(PlayerDriver pl) => !TinyInArms && FreeButForHer(pl);
        /// <summary>The same, small Akipo in your arms or not.</summary>
        private bool FreeButForHer(PlayerDriver pl) => InLobbyNow && (!_bsOn || _bsLap) && !_hcOn && !GpOn && pl != null && pl.controller != null && !pl.footGrabbed && !IsClimbing()
            && Time.frameCount - Plugin_Active.HeldFrame > 3 && _kiss == KissPhase.None && !_nestOn && !_eating && !_dropping;

        private bool PetMoodOk(Giantess g) => !_moods.TryGetValue(g, out var m) || LevelOf(m.annoyance) < 2;

        /// <summary>Flat distance (hip heights) and angle off her front.</summary>
        private static void PetWhere(Giantess g, Vector3 p, out float dist, out float angle)
        {
            Vector3 d = p - g.transform.position; d.y = 0f;
            dist = d.magnitude / HipUnit(g);
            Vector3 f = g.transform.forward; f.y = 0f;
            angle = Vector3.Angle(f, d);
        }

        /// <summary>LateUpdate: count your hops near her; while she pats you, lay her hand on your head.</summary>
        private void UpdatePetYou()
        {
            var pl = PlayerDriver.LocalPlayer;
            bool jumping = pl != null && pl.controller != null && pl.controller.m_Jumping;
            bool hop = jumping && !_petWasJumping;
            _petWasJumping = jumping;
            if (_petG != null) { if (_petLap) LapSurface(_petG, pl, hop); PetMirror(_petG, pl); PetArm(_petG, pl); if (_petLap) LapHug(_petG, pl, hop); PetSoundFade(_petG, pl); PetStrokeSound(_petG); _petHops = 0; }
            else { _petG = null; _petW = 0f; PetSoundFade(null, pl); }
            LapSleep(_petG != null && _petLap ? _petG : null, pl); BedSleepTick(pl); BedSitTick(pl);
            ChestHop(pl, hop);
            WatchBack();
            TalkWatch(pl);
            bool asking = AskTick(pl);
            if (asking) _petHops = 0;
            WatchDucks(pl);
            MassageLift(); TagPose(); TagPressPose();
            FoursHand(pl);
            FoursForgive();
            if (hop && _petG == null && !asking) AllFoursHop(pl);
            if (!hop || asking || _askFor != AskFor.None || _petG != null || !(_petYouOn.Value || (_askOn.Value && _lapYouOn.Value)) || !PetYouFree(pl)) return;

            if (SulkHop(pl)) { _petHops = 0; return; }
            Giantess g = NearestToAsk(pl, "hop");
            if (g == null) { _petHops = 0; return; }
            if (Time.time - _petHopAt > AskGap) _petHops = 0;
            _petHopAt = Time.time;
            if (++_petHops < Mathf.Max(1, _petYouJumps.Value)) { Notice(g, _petHops, _petYouJumps.Value); return; }
            _petHops = 0;
            AskOrStart(g, _petYouOn.Value ? AskFor.Pet : AskFor.Lap);
        }

        /// <summary>Akipo, standing idle with you close in front of her.</summary>
        private Giantess NearestToAsk(PlayerDriver pl, string what)
        {
            foreach (var x in AllGiantesses())
            {
                if (!IsAkipo(x) || x.animator == null || !CanAnimate(x) || Fidgeting(x) || !PetMoodOk(x)) continue;
                PetWhere(x, pl.transform.position, out float d, out float a);
                if (_debug.Value) Log.LogInfo($"[PetYou] {what}: distance {d:0.00} (max {PetNear:0.00}), angle {a:0} (max {PetFrontAngle:0})");
                if (d <= PetNear && a <= PetFrontAngle && TurnedAway(x) <= FaceHer) return x;   // (you face her as well)
            }
            return null;
        }

        private IEnumerator PetYou(Giantess g)
        {
            var anim = g.animator; var ai = g.aiLogic;
            int down = Animator.StringToHash("Crouch Down"), up = Animator.StringToHash("Crouch Up"), idle = Animator.StringToHash("Idle"),
                pat = Animator.StringToHash("PetScratchIntro"), loop = Animator.StringToHash("PetScratchLoop");
            foreach (int s in new[] { down, up, pat, loop })
                if (!anim.HasState(0, s)) { Log.LogInfo("[PetYou] this animator has no headpat animation"); yield break; }
            var beh = ai.currentBehaviour as GiantessBehaviourStandIdle;
            if (g.giantessIK == null || beh == null) yield break;
            if (ShoesOffForPose(g)) { yield return null; if (!CanAnimate(g)) yield break; }   // her new foot rig settles for a frame

            var ex = g.expressionManager;
            float speed0 = anim.speed, sleeveDown0 = ex != null ? ex.sleevesDownTarget : 0f, sleeveBack0 = ex != null ? ex.sleevesBackTarget : 0f;
            Quaternion rot0 = g.transform.rotation; Vector3 pos0 = g.transform.position;
            var feet = SnapFeet(g);
            var ignored = new List<Collider>();
            Collider me = null;
            bool Hers() => g != null && ai != null && ai.currentBehaviour == beh && InLobbyNow;   // still our scene (no level start, growth, …)

            Crawling.Add(g); CrawlSpot[g] = pos0;
            _petG = g; _petLap = false; _petW = 0f; _petReach = _petMeanOn = _petGoalOn = _petFar = false; _petHomeD = -1f; _petFarT = 0f;
            beh.interruptTime = Time.time + 9999f;   // no idle fidget meanwhile
            try
            {
                Found("pat"); Log.LogInfo("[PetYou] she crouches down to pat you");
                ex?.mouthOverride.SetBehaviour(ExpressionEnum.MouthSmile);
                SayStart(YesPetLines, InRole(RoleMoment.PetStart, PetStartLines));
                me = PlayerDriver.LocalPlayer?.controller?.m_CharacterController;
                foreach (var armRoot in new[] { anim.GetBoneTransform(HumanBodyBones.RightUpperArm), anim.GetBoneTransform(HumanBodyBones.LeftUpperArm) })
                    if (me != null && armRoot != null) foreach (var c in armRoot.GetComponentsInChildren<Collider>(true))
                        if (!c.isTrigger && !Physics.GetIgnoreCollision(me, c)) { Physics.IgnoreCollision(me, c, true); ignored.Add(c); }

                // down, turning toward you on the way
                Vector3 to = PlayerDriver.LocalPlayer.transform.position - pos0; to.y = 0f;
                Quaternion rot1 = to.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(to) * Quaternion.Euler(0f, -PetHandYaw, 0f) : rot0;
                anim.CrossFadeInFixedTime(down, 0.6f, 0); StartCoroutine(DownThud(g, 0.25f));
                float t0 = Time.time, awayT = 0f, talkAt = Time.time + 12f;
                bool patting = false;
                while (Hers())
                {
                    float t = Time.time - t0;
                    if (t < 1.9f)
                    {
                        g.SetRotation(Quaternion.Slerp(rot0, rot1, Mathf.SmoothStep(0f, 1f, (t - 0.2f) / 1.5f)));
                        PlaceFeet(g, feet);
                    }
                    // gone (or carried off, or she got annoyed): up again. A short step out doesn't count.
                    var pl = PlayerDriver.LocalPlayer;
                    if (!PetYouFree(pl) || !PetMoodOk(g)) break;
                    PetWhere(g, pl.transform.position, out float d, out float a);
                    bool away = d > PetLeave || _petFarT > 2.5f || (t > 1.9f && a > PetSideAngle && d > 0.25f);
                    awayT = away ? awayT + Time.deltaTime : 0f;
                    if (awayT > 0.6f) break;

                    if (!patting && t > 2.3f)
                    {
                        patting = true;
                        anim.speed = speed0 * Mathf.Clamp(_petYouSpeed.Value, 0.25f, 5f);
                        anim.CrossFadeInFixedTime(pat, 0.4f * anim.speed, 0);
                    }
                    if (patting)
                    {
                        var st = anim.GetCurrentAnimatorStateInfo(0);
                        if (st.shortNameHash == loop || (st.shortNameHash == pat && st.normalizedTime > 0.35f)) _petReach = true;
                        Sleeves(ex, 100f, 100f);
                        if (_petReach && Time.time > talkAt) { talkAt = Time.time + Random.Range(18f, 30f); SayIdle(CharacterType.Akipo, InRole(RoleMoment.PetTalk, PetLines)); }
                    }
                    yield return null;
                }

                // up, turning back to where she stood
                bool patted = _petReach;
                _petReach = false;
                if (patted && Hers()) PetGoodbye(g, InRole(RoleMoment.PetEnd, PetEndLines));
                if (g != null) anim.speed = speed0;
                if (Hers())
                {
                    Log.LogInfo("[PetYou] she stands up again");
                    Quaternion from = g.transform.rotation;
                    anim.CrossFadeInFixedTime(up, 0.6f, 0);
                    t0 = Time.time;
                    bool toIdle = false;
                    while (Hers() && Time.time - t0 < 8f)
                    {
                        float t = Time.time - t0;
                        g.SetRotation(Quaternion.Slerp(from, rot0, Mathf.SmoothStep(0f, 1f, (t - 0.4f) / 1.6f)));
                        PlaceFeet(g, feet);
                        Sleeves(ex, sleeveDown0, sleeveBack0);
                        var st = anim.GetCurrentAnimatorStateInfo(0);
                        if (!toIdle && t > 0.8f && st.shortNameHash == up && st.normalizedTime > 0.9f) { anim.CrossFadeInFixedTime(idle, 0.4f, 0); toIdle = true; }
                        if (t > 2.1f && st.shortNameHash == idle && !anim.IsInTransition(0)) break;
                        yield return null;
                    }
                    if (Hers())
                    {
                        if (anim.GetCurrentAnimatorStateInfo(0).shortNameHash != idle && !toIdle) anim.CrossFadeInFixedTime(idle, 0.4f, 0);
                        g.SetPosition(pos0); g.SetRotation(rot0); PlaceFeet(g, feet);
                    }
                }
            }
            finally
            {
                if (g != null)
                {
                    anim.speed = speed0;
                    if (ex != null) { ex.mouthOverride.ClearBehaviour(); ex.sleevesDownTarget = sleeveDown0; ex.sleevesBackTarget = sleeveBack0; }
                    beh.interruptTime = Time.time + Random.Range(10f, 30f);
                }
                foreach (var c in ignored) if (c != null && me != null) Physics.IgnoreCollision(me, c, false);
                Crawling.Remove(g); CrawlSpot.Remove(g);
                _petG = null; _petReach = false; _petW = 0f; PetMirrorReset();
                Log.LogInfo("[PetYou] done");
            }
        }

        private static void Sleeves(GiantessExpressionManager ex, float first, float back, bool up = false)
        {
            if (ex == null) return;
            if (up) ex.sleevesUpTarget = Mathf.MoveTowards(ex.sleevesUpTarget, first, Time.deltaTime * 100f);
            else ex.sleevesDownTarget = Mathf.MoveTowards(ex.sleevesDownTarget, first, Time.deltaTime * 100f);
            ex.sleevesBackTarget = Mathf.MoveTowards(ex.sleevesBackTarget, back, Time.deltaTime * 100f);
        }

        /// <summary>Her patting arm: solid for nobody while it reaches for you (it would shove you around).</summary>
        private bool PetArmSoft(Giantess g, HumanBodyBones b) => (FoursHandUp && g == _foursG && (b == HumanBodyBones.LeftHand || b == HumanBodyBones.LeftUpperArm || b == HumanBodyBones.LeftLowerArm))
            || NbArmSoft(g, b)
            || _petG != null && g == _petG
            && ((_petLap && b != HumanBodyBones.Hips && b != HumanBodyBones.Head)   // on her lap: arms and legs (the lap surface stands in)
                || b == HumanBodyBones.LeftHand || b == HumanBodyBones.LeftUpperArm || b == HumanBodyBones.LeftLowerArm || b == HumanBodyBones.RightHand || b == HumanBodyBones.RightUpperArm || b == HumanBodyBones.RightLowerArm);

        private const float PetFollowOut = 0.18f, PetFollowSide = 0.45f;   // hip heights: this far she follows you with her hand
        private float _petHomeD = -1f, _petFarT; private bool _petFar;

        /// <summary>Headpat: her hand follows you only around the spot where it first found you. Further off she draws it back;
        /// come back and she goes on, stay away and she gets up.</summary>
        private void PetFollow(Giantess g, PlayerDriver pl)
        {
            if (_petLap || !_petReach || pl == null) { _petFar = false; _petFarT = 0f; return; }
            Vector3 d = pl.transform.position - g.transform.position;
            float u = HipUnit(g), ahead = Vector3.Dot(d, g.transform.forward) / u, side = Mathf.Abs(Vector3.Dot(d, g.transform.right)) / u;
            if (_petHomeD < 0f) _petHomeD = ahead;
            float slack = _petFar ? -0.05f : 0f;   // (no dithering at the edge)
            _petFar = ahead > _petHomeD + PetFollowOut + slack || side > PetFollowSide + slack;
            _petFarT = _petFar ? _petFarT + Time.deltaTime : 0f;
        }

        /// <summary>Over the animated pose: carry her palm (headpat: right, lap: left) onto your head, keeping the animation's own patting motion.</summary>
        private void PetArm(Giantess g, PlayerDriver pl)
        {
            PetFollow(g, pl);
            bool reach = _petReach && !PetSwapping && !_petFar, lh = _petLap || _petSide >= 0.5f;   // (changing hands: lets go first)
            _petW = Mathf.MoveTowards(_petW, reach ? 1f : 0f, Time.deltaTime * (reach ? 0.8f : 1.6f));
            var cc = pl != null && pl.controller != null ? pl.controller.m_CharacterController : null;
            var an = g.animator;
            var upper = an.GetBoneTransform(lh ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm); var lower = an.GetBoneTransform(lh ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            var hand = an.GetBoneTransform(lh ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand); var mid = an.GetBoneTransform(lh ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            var spine = an.GetBoneTransform(HumanBodyBones.Spine);
            if (_petW <= 0f || cc == null || upper == null || lower == null || hand == null) { if (!reach) _petMeanOn = _petGoalOn = false; return; }

            float u = HipUnit(g), w = Mathf.SmoothStep(0f, 1f, _petW);
            Vector3 palm = mid != null ? Vector3.Lerp(hand.position, mid.position, 0.7f) : hand.position;

            // the animation's small movements around its own average, kept on top of your head
            Vector3 jitter = Vector3.zero;
            Vector3 local = g.transform.InverseTransformPoint(palm);
            if (an.GetCurrentAnimatorStateInfo(0).IsName(_petLap ? "LapCaressLoop" : "PetScratchLoop"))
            {
                if (!_petMeanOn) { _petMean = local; _petMeanOn = true; }
                _petMean = Vector3.Lerp(_petMean, local, 1f - Mathf.Exp(-Time.deltaTime / 3f));
                jitter = Vector3.ClampMagnitude(g.transform.TransformPoint(local) - g.transform.TransformPoint(_petMean), 0.04f * u);
            }

            Vector3 top = cc.transform.TransformPoint(cc.center + Vector3.up * cc.height * 0.5f);
            float lift = 0.045f;
            if (_petLap)
            {   // in her lap the hand comes in flatter: keep it clear of your view, also at the bottom of a stroke
                lift = _lapYouHand.Value;
                var cam = Camera.main;
                if (cam != null && (cam.transform.position - top).sqrMagnitude < cc.height * cc.height * cc.transform.lossyScale.y * cc.transform.lossyScale.y) top.y = Mathf.Max(top.y, cam.transform.position.y);
                jitter.y = Mathf.Max(jitter.y, -0.01f * u);
            }
            if (reach || !_petGoalOn)   // (letting go: the hand leaves from where it was, it doesn't chase you)
            {
                if (!_petGoalOn) { _petGoal = top; _petGoalV = Vector3.zero; _petGoalOn = true; }
                _petGoal = Vector3.SmoothDamp(_petGoal, top, ref _petGoalV, 0.25f);
            }
            Vector3 wrist = hand.position + (_petGoal + Vector3.up * lift * u + jitter - palm) * w;

            Vector3 Clear(Vector3 p)
            {   // in her lap: the wrist stays in front of her belly, not in it
                if (!_petLap) return p;
                Vector3 gf = g.transform.forward;
                float inside = Vector3.Dot(BellyPoint(g) - p, gf) + 0.04f * u;
                return inside > 0f ? p + gf * Mathf.Min(inside, _hugW > 0f ? 0.12f * u : 0.05f * u) * w : p;
            }
            Vector3 loose = wrist;
            wrist = Clear(wrist);

            float a = Vector3.Distance(upper.position, lower.position), b = Vector3.Distance(lower.position, hand.position);
            Quaternion handRot = hand.rotation, handLocal = hand.localRotation;
            Vector3 palmLocal = Quaternion.Inverse(handRot) * (palm - hand.position);
            // out of arm's reach: she leans over a little
            float miss = Vector3.Distance(upper.position, wrist) - 0.97f * (a + b);
            if (miss > 0f && spine != null)
            {
                Vector3 s = upper.position - spine.position;
                Vector3 ax = Vector3.Cross(s, wrist - upper.position);
                if (ax.sqrMagnitude > 1e-8f && s.magnitude > 1e-4f)
                    spine.rotation = Quaternion.AngleAxis(Mathf.Min(25f, miss / s.magnitude * Mathf.Rad2Deg) * w, ax.normalized) * spine.rotation;
            }
            SolveArm(upper, lower, hand, wrist, handRot);
            // in her lap the forearm crosses in front of her: elbow well out to the side, so it clears her belly
            if (_petLap) SwingElbow(upper, lower, hand, -g.transform.right + g.transform.forward * 0.4f + Vector3.up * 0.2f, 0.375f * w * (1f - _hugW));
            if (_petLap)
            {   // her wrist only bends so far from how the animation holds it: past that the hand turns along with the forearm,
                // and the arm follows so her palm still lands on your head
                Vector3 palmAt = loose + handRot * palmLocal * w + hand.rotation * palmLocal * (1f - w);   // where her palm belongs
                Vector3 fingersLocal = palmLocal.normalized;
                float back = Mathf.Clamp(_lapHandBack.Value, -0.1f, 0.1f) * u * w;   // her knuckles right over you, the fingers close in front of your eyes
                Vector3 Wrist(Quaternion r) { Vector3 f = r * fingersLocal; f.y = 0f; return palmAt - f.normalized * back - r * palmLocal; }
                // no room for her wrist between you and her belly: the hand comes in from her side instead of being pushed away from you
                float yaw = 0f;
                while (yaw < 60f && Vector3.Dot(BellyPoint(g) - Wrist(Quaternion.AngleAxis(yaw, Vector3.up) * handRot), g.transform.forward) + 0.04f * u > 0f) yaw += 5f;
                _lapYaw = Mathf.SmoothDamp(_lapYaw, yaw, ref _lapYawV, 0.4f);
                Quaternion aim = Quaternion.AngleAxis(_lapYaw * w, Vector3.up) * handRot;
                for (int i = 0; i < 2; i++)
                {
                    Quaternion eased = Quaternion.RotateTowards(lower.rotation * handLocal, aim, WristBend);
                    SolveArm(upper, lower, hand, Clear(Wrist(eased)), eased);
                }
                hand.rotation = Quaternion.RotateTowards(lower.rotation * handLocal, aim, WristBend);
                LapFingers(an, w * (1f - _hugW));
            }
            if (_debug.Value && _petW >= 1f && _hugW <= 0f && mid != null && Time.time >= _petLogAt)
            {   // both scenes in the same terms, to compare them
                _petLogAt = Time.time + 3f;
                Vector3 f = mid.position - hand.position, o = (Camera.main != null ? Camera.main.transform.position : top); Vector3 ff = f; ff.y = 0f; ff.Normalize();
                var tip = an.GetBoneTransform(lh ? HumanBodyBones.LeftMiddleDistal : HumanBodyBones.RightMiddleDistal);
                string At(Vector3 p) => $"{Vector3.Dot(p - o, ff) / u:F3} ahead {(p.y - o.y) / u:F3} up {Vector3.ProjectOnPlane(p - o, ff).x / u:F3}/{Vector3.ProjectOnPlane(p - o, ff).z / u:F3} aside";
                Log.LogInfo($"[PetHand] {(_petLap ? "lap" : lh ? "headpat left" : "headpat")} from your eyes: knuckle {At(mid.position)}; tip {(tip != null ? At(tip.position) : "-")}; hand pitch {Mathf.Asin(Mathf.Clamp(f.normalized.y, -1f, 1f)) * Mathf.Rad2Deg:F0} yaw {_lapYaw:F0}");
            }
        }
        private const float WristBend = 20f;
        private ConfigEntry<float> _lapFingers, _lapHandBack;
        private float _lapYaw, _lapYawV, _petLogAt;
        // how much further the headpat bends each finger than the lap animation does (degrees; index, middle, ring, little x three joints;
        // read from the game's own two clips), and how far its fingers draw in and out (there once every 1.25 s)
        private static readonly float[] HeadpatBend = { 9f, 27f, 10f,   10f, 32f, 7f,   16f, 32f, 0f,   13f, 29f, 6f };
        private static readonly float[] HeadpatDraw = { 8.5f, 15f, 15f };

        /// <summary>Her caressing hand in her lap: the fingers bent around your head, as in the headpat (the animation holds them flat).</summary>
        private void LapFingers(Animator an, float w)
        {
            w *= Mathf.Clamp(_lapFingers.Value, 0f, 2f);
            var hand = an.GetBoneTransform(HumanBodyBones.LeftHand); var mid = an.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            var index = an.GetBoneTransform(HumanBodyBones.LeftIndexProximal); var little = an.GetBoneTransform(HumanBodyBones.LeftLittleProximal) ?? an.GetBoneTransform(HumanBodyBones.LeftRingProximal);
            if (w <= 0f || hand == null || mid == null || index == null || little == null) return;
            Vector3 f = (mid.position - hand.position).normalized, palmDir = Vector3.Cross(index.position - little.position, f), axis = Vector3.Cross(f, palmDir);
            if (axis.sqrMagnitude < 1e-12f) return;
            axis.Normalize();
            float draw = Mathf.Sin(Time.time * 2f * Mathf.PI / 2.2f);   // (calmer than the headpat)
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 3; j++)
                {
                    var t = an.GetBoneTransform((HumanBodyBones)((int)HumanBodyBones.LeftIndexProximal + i * 3 + j));
                    if (t != null) t.rotation = Quaternion.AngleAxis(0.8f * (HeadpatBend[i * 3 + j] + HeadpatDraw[j] * draw) * w, axis) * t.rotation;
                }
        }

        /// <summary>Turn the bent arm around the shoulder-wrist line so the elbow points that way (the hand stays put).</summary>
        private static void SwingElbow(Transform upper, Transform lower, Transform hand, Vector3 toward, float k)
        {
            Vector3 axis = hand.position - upper.position;
            if (k <= 0f || axis.sqrMagnitude < 1e-8f) return;
            axis.Normalize();
            Vector3 now = Vector3.ProjectOnPlane(lower.position - upper.position, axis), want = Vector3.ProjectOnPlane(toward, axis);
            if (now.sqrMagnitude < 1e-8f || want.sqrMagnitude < 1e-6f) return;
            Quaternion keep = hand.rotation;
            upper.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(now, want, axis) * k, axis) * upper.rotation;
            hand.rotation = keep;
        }

        /// <summary>Put her wrist there (as far as the arm reaches), the hand turned as given.</summary>
        private static void SolveArm(Transform upper, Transform lower, Transform hand, Vector3 wrist, Quaternion handRot)
        {
            float a = Vector3.Distance(upper.position, lower.position), b = Vector3.Distance(lower.position, hand.position);
            // two bones: open / close the elbow to the right length, then swing the whole arm there
            Vector3 toW = wrist - upper.position;
            float len = Mathf.Clamp(toW.magnitude, Mathf.Abs(a - b) * 1.05f + 1e-4f, 0.98f * (a + b));
            Vector3 eu = upper.position - lower.position, eh = hand.position - lower.position;
            Vector3 hinge = Vector3.Cross(eu, eh);
            if (hinge.sqrMagnitude > 1e-10f)
            {
                float want = Mathf.Acos(Mathf.Clamp((a * a + b * b - len * len) / (2f * a * b), -1f, 1f)) * Mathf.Rad2Deg;
                lower.rotation = Quaternion.AngleAxis(want - Vector3.Angle(eu, eh), hinge.normalized) * lower.rotation;
            }
            upper.rotation = Quaternion.FromToRotation(hand.position - upper.position, toW) * upper.rotation;
            hand.rotation = handRot;
        }
    }
}
