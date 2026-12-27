using System.Collections;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Akipo, lobby free roam: crouch a few times close in front of her and she kneels down and offers her lap (the
    /// game's own lap scene, in place). Hop up into it and she caresses you with her left hand; hop off and she waits;
    /// walk away and she stands up again. You are never locked: no camera, no held state.
    /// </summary>
    public partial class PokeRunner
    {
        private ConfigEntry<bool> _lapYouOn;
        private ConfigEntry<int> _lapYouCrouches;
        private ConfigEntry<float> _lapYouSpeed, _lapYouHand;

        private void BindLapYou(ConfigFile cfg)
        {
            _lapYouOn = cfg.Bind("LapYou", "Enabled", true, "Akipo, lobby free roam: she sits down for you (with [Ask] Enabled she offers it when you jump a few times in front of her; without it crouch a few times close to her); climb into her lap and she caresses you. Walk away and she stands up again.");
            _lapYouCrouches = cfg.Bind("LapYou", "Crouches", 3, "Only with [Ask] Enabled = false: how many crouches (close to her, shortly after one another) ask for it.");
            _lapYouSpeed = cfg.Bind("LapYou", "SitSpeed", 1.8f, "Speed of sitting down and standing up (1 = as slow as in the game's own scene).");
            _lapFingers = cfg.Bind("LapYou", "FingerBend", 1f, "How much her fingers bend around your head while she caresses you in her lap (0 = as in the game's animation).");
            _lapHandBack = cfg.Bind("LapYou", "HandBack", 0.03f, "How much closer her fingers come to your face while she caresses you in her lap (in units of her hip height).");
            _lapYouHand = cfg.Bind("LapYou", "HandHeight", 0.047f, "How high above your head her palm strokes in her lap (in units of her hip height). Raise it if the hand cuts into your view.");
        }

        private const float LapLeave = 1.6f;   // hip heights: farther than this = you left

        private int _lapDucks; private float _lapDuckAt = -99f; private bool _lapWasDucking;
        private bool _petLap;                        // the scene running is the lap one (else the headpat)
        private bool _lapSeated;                     // she sits: her lap is there to stand on
        private bool _lapOn;                         // you are in her lap
        private float _lapK;                         // 0 = standing (feet pinned), 1 = kneeling (the animation places her feet)
        private float _lapBaseY;
        private BoxCollider _lapBox; private bool _lapBoxIgnored;
        private Vector3 _lapHalf;                    // the lap surface's half size

        private static readonly (string, DialogueExpression)[] LapStartLines =
        {
            ("AKIPO_DIALOGUE_EVENT_LAP_INTRO_F_1", DialogueExpression.OpenSmile),
            ("AKIPO_DIALOGUE_EVENT_LAP_INTRO_I_7", DialogueExpression.Happy),
        };
        private static readonly (string, DialogueExpression)[] LapSettledLines =
        {
            ("AKIPO_DIALOGUE_EVENT_LAP_INTRO_F_3", DialogueExpression.Glowing),
            ("AKIPO_DIALOGUE_EVENT_LAP_INTRO_F_4", DialogueExpression.Glowing),
        };
        private static readonly (string, DialogueExpression)[] LapLines =
        {
            ("AKIPO_DIALOGUE_EVENT_LAP_INTRO_GODDESS_5", DialogueExpression.Glowing),
            ("AKIPO_DIALOGUE_EVENT_LAP_FEEL_CALM_2", DialogueExpression.Glowing),
            ("AKIPO_DIALOGUE_EVENT_LAP_FEEL_CALM_4", DialogueExpression.Glowing),
            ("AKIPO_DIALOGUE_EVENT_LAP_INTRO_MAIDEN_7", DialogueExpression.Glowing),
        };

        private static readonly (string, DialogueExpression)[] LapAgainLines =      // asked again / climbed back in
        {
            ("AKIPO_DIALOGUE_EVENT_LAP_RESTART_1", DialogueExpression.Smile),        // It seems you really like my lap
            ("AKIPO_DIALOGUE_EVENT_LAP_RESTART_2", DialogueExpression.Laugh),        // so my lap is that irresistible to you?
            ("AKIPO_DIALOGUE_EVENT_LAP_RESTART_4", DialogueExpression.OpenSmile),    // One more time? Heh... sure, I don't mind
            ("AKIPO_DIALOGUE_EVENT_LAP_RESTART_5", DialogueExpression.Glowing),      // You're starting to make this a habit
        };
        private static readonly (string, DialogueExpression)[] LapOffLines =        // hopped off, still near: she waits
        {
            ("AKIPO_DIALOGUE_EVENT_LAP_WAKEUP_END_2", DialogueExpression.Smile),     // you probably want one more minute on my lap...
        };
        private static readonly (string, DialogueExpression)[] LapEndLines =        // walked away: she gets up
        {
            ("AKIPO_DIALOGUE_EVENT_LAP_WAKEUP_FULL_F_7", DialogueExpression.Glowing),   // I'm just glad you rested well
            ("AKIPO_DIALOGUE_EVENT_LAP_WAKEUP_END_1", DialogueExpression.Smile),     // I think it's time to head out now
            ("AKIPO_DIALOGUE_EVENT_LAP_WAKEUP_END_4", DialogueExpression.Happy),     // Whenever you're ready, let's head back out there!
        };
        private float _lapLastAt = -999f;            // last time she caressed you (asked again soon after: another greeting)

        /// <summary>LateUpdate: count your crouches near her.</summary>
        private void WatchDucks(PlayerDriver pl)
        {
            bool ducking = pl != null && pl.controller != null && pl.controller.m_IsCrouching;
            bool duck = ducking && !_lapWasDucking;
            _lapWasDucking = ducking;
            if (_petG != null || _askOn.Value) { _lapDucks = 0; return; }
            if (!duck || !_lapYouOn.Value || !PetYouFree(pl)) return;
            Giantess g = NearestToAsk(pl, "crouch");
            if (g == null) { _lapDucks = 0; return; }
            if (Time.time - _lapDuckAt > AskGap) _lapDucks = 0;
            _lapDuckAt = Time.time;
            if (++_lapDucks < Mathf.Max(1, _lapYouCrouches.Value)) { Notice(g, _lapDucks, _lapYouCrouches.Value); return; }
            _lapDucks = 0; NoticeEnd();
            StartCoroutine(LapYou(g));
        }

        /// <summary>How much of her kneeling pose replaces the standing one right now (for the foot IK and shoe patches).</summary>
        internal static float LapKneel(Giantess g) => Instance != null && Instance._petLap && g != null && Instance._petG == g ? Mathf.SmoothStep(0f, 1f, Instance._lapK) : 0f;

        /// <summary>After her idle behaviour pinned her feet to the ground: let go of them as she kneels.</summary>
        internal static void LapFeet(Giantess g)
        {
            MassageFoot(g);
            float k = LapKneel(g);
            if (k <= 0f) return;
            var an = g.animator; float w = 1f - k;
            foreach (var goal in new[] { AvatarIKGoal.LeftFoot, AvatarIKGoal.RightFoot }) { an.SetIKPositionWeight(goal, w); an.SetIKRotationWeight(goal, w); }
            an.SetIKHintPositionWeight(AvatarIKHint.LeftKnee, w); an.SetIKHintPositionWeight(AvatarIKHint.RightKnee, w);
            var t = g.giantessIK.transform; var lp = t.localPosition; lp.y *= w; t.localPosition = lp;
        }

        private void SetKneel(Giantess g, float k)
        {
            _lapK = Mathf.Clamp01(k);
            float s = Mathf.SmoothStep(0f, 1f, _lapK);
            g.yOffsetLerp = 1f - s;   // shoe soles count only while she stands
            if (CrawlSpot.TryGetValue(g, out var spot))
            {
                spot.y = _lapBaseY + g.transform.TransformVector(new Vector3(0f, g.yOffset * s, 0f)).y;
                CrawlSpot[g] = spot;
            }
        }

        private IEnumerator LapYou(Giantess g)
        {
            var anim = g.animator; var ai = g.aiLogic;
            int sit = Animator.StringToHash("LapSitIntro"), sitLoop = Animator.StringToHash("LapSitLoop"), caress = Animator.StringToHash("LapCaressLoop"),
                exit = Animator.StringToHash("LapExit"), idle = Animator.StringToHash("Idle");
            foreach (int s in new[] { sit, sitLoop, caress, exit })
                if (!anim.HasState(0, s)) { Log.LogInfo("[LapYou] this animator has no lap animation"); yield break; }
            var beh = ai.currentBehaviour as GiantessBehaviourStandIdle;
            if (g.giantessIK == null || beh == null) yield break;
            if (ShoesOffForPose(g)) { yield return null; if (!CanAnimate(g)) yield break; }   // her new foot rig settles for a frame

            var ex = g.expressionManager;
            var cloth = g.giantessIK.skirt != null ? g.giantessIK.skirt.skirtCloth : null;
            bool cloth0 = cloth != null && cloth.enabled;
            float speed0 = anim.speed, yLerp0 = g.yOffsetLerp, sleeveUp0 = ex != null ? ex.sleevesUpTarget : 0f, sleeveBack0 = ex != null ? ex.sleevesBackTarget : 0f;
            Quaternion rot0 = g.transform.rotation; Vector3 pos0 = g.transform.position;
            var feet = SnapFeet(g);
            var ignored = new List<Collider>();
            Collider me = null;
            bool Hers() => g != null && ai != null && ai.currentBehaviour == beh && InLobbyNow;
            bool woken = _bsLap;   // you wake up in her lap (PokeRunner.BedSleep.cs): she already sits when you open your eyes
            bool rest = _niLap;     // she sits down by herself (PokeRunner.Rest.cs): till you hop into her lap, it is not about you
            float quick = speed0 * Mathf.Clamp(_lapYouSpeed.Value, 0.25f, 5f);

            Crawling.Add(g); CrawlSpot[g] = pos0; _lapBaseY = pos0.y;
            _petG = g; _petLap = true; _petW = 0f; _lapK = 0f;
            _petReach = _petMeanOn = _petGoalOn = _lapSeated = _lapOn = false;
            beh.interruptTime = Time.time + 9999f;
            try
            {
                Log.LogInfo("[LapYou] she sits down" + (rest ? "" : " and offers her lap"));
                ex?.mouthOverride.SetBehaviour(ExpressionEnum.MouthSmile);
                if (woken) _lapLastAt = Time.time; else if (!rest) SayStart(InRole(RoleMoment.LapStart, YesLapLines), InRole(RoleMoment.LapStart, Time.time - _lapLastAt < 300f ? LapAgainLines : LapStartLines));
                if (cloth != null) cloth.enabled = false;   // (like the game's own scene: the skirt follows the animation)
                me = PlayerDriver.LocalPlayer?.controller?.m_CharacterController;
                if (me != null)
                {
                    // her arms, legs and the game's big skirt sphere step aside: the lap surface stands in for them
                    var soft = new List<Collider>();
                    foreach (var b in new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg })
                    { var t = anim.GetBoneTransform(b); if (t != null) soft.AddRange(t.GetComponentsInChildren<Collider>(true)); }
                    foreach (var c in g.GetComponentsInChildren<Collider>(true)) if (c.name == "Skirt Collider") soft.Add(c);
                    foreach (var c in soft)
                        if (!c.isTrigger && !Physics.GetIgnoreCollision(me, c)) { Physics.IgnoreCollision(me, c, true); ignored.Add(c); }
                }

                Vector3 to = PlayerDriver.LocalPlayer.transform.position - pos0; to.y = 0f;
                Quaternion rot1 = rest ? Quaternion.Euler(0f, _niLapYaw, 0f) * rot0 : to.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(to) : rot0;
                anim.speed = quick;
                anim.CrossFadeInFixedTime(woken ? sitLoop : sit, 0.4f * quick, 0); if (!woken) StartCoroutine(DownThud(g, 0.45f));
                float t0 = Time.time, awayT = 0f, lapT = 0f, talkAt = 0f;
                bool caressing = false, settled = woken; float offLineAt = -1f, offLast = woken ? Time.time + 20f : -99f;
                while (Hers())
                {
                    float t = Time.time - t0;
                    if (t < 2f)
                    {
                        g.SetRotation(Quaternion.Slerp(rot0, rot1, Mathf.SmoothStep(0f, 1f, (t - 0.2f) / 1.6f)));
                        PlaceFeet(g, feet);
                    }
                    SetKneel(g, t / 0.6f);
                    Sleeves(ex, 100f, 100f, true);

                    var pl = PlayerDriver.LocalPlayer;
                    bool alone = rest && !settled;
                    if (pl == null || !alone && !PetYouFree(pl) || !PetMoodOk(g) || alone && !_lapOn && NiLapOver(g)) break;
                    PetWhere(g, pl.transform.position, out float d, out _);
                    awayT = !alone && !_lapOn && !_bsLap && d > LapLeave ? awayT + Time.deltaTime : 0f;
                    if (awayT > 1f) break;

                    if (!_lapSeated && anim.GetCurrentAnimatorStateInfo(0).shortNameHash == sitLoop) { _lapSeated = true; anim.speed = speed0; Log.LogInfo("[LapYou] her lap is ready"); }
                    if (_lapSeated)
                    {
                        lapT = Mathf.Clamp(lapT + (_lapOn ? Time.deltaTime : -Time.deltaTime), 0f, 0.8f);
                        if (alone && lapT <= 0f) _niAsk = 0;
                        if (!caressing && lapT >= 0.8f && (!alone || NiAskTick(g)))
                        {
                            caressing = true;
                            Found("lap"); Log.LogInfo("[LapYou] you are in her lap: she caresses you");
                            anim.CrossFadeInFixedTime(caress, 0.9f, 0);
                            _petReach = true;
                            offLineAt = -1f;
                            if (!settled) { settled = true; SayIdle(CharacterType.Akipo, alone && _niAsk == 2 ? YesPetLines : LapSettledLines, queue: alone); }
                            else if (Time.time - offLast > 5f) SayIdle(CharacterType.Akipo, LapAgainLines);
                            talkAt = Time.time + Random.Range(20f, 30f);
                        }
                        else if (caressing && lapT <= 0f)
                        {
                            caressing = false; _petReach = false; offLast = Time.time; offLineAt = Time.time + 2.5f;   // (walking on: the goodbye instead)
                            Log.LogInfo("[LapYou] you left her lap: she waits");
                            anim.CrossFadeInFixedTime(sitLoop, 0.9f, 0);
                        }
                        if (caressing) _lapLastAt = Time.time;
                        if (offLineAt > 0f && Time.time > offLineAt) { offLineAt = -1f; if (d < PetLeave) SayIdle(CharacterType.Akipo, LapOffLines); }
                        if (caressing && (_hugOn || _sleep != SleepPhase.Awake)) talkAt = Mathf.Max(talkAt, Time.time + 12f);   // (the hug has its own lines)
                        if (caressing && Time.time > talkAt) { talkAt = Time.time + Random.Range(25f, 45f); SayIdle(CharacterType.Akipo, InRole(RoleMoment.LapTalk, LapLines)); }
                    }
                    yield return null;
                }

                _petReach = _lapSeated = _lapOn = false;
                if (Hers())
                {
                    if (settled) PetGoodbye(g, LapEndLines);
                    Log.LogInfo("[LapYou] she stands up again");
                    Quaternion from = g.transform.rotation;
                    float k0 = _lapK, idleT = 0f;
                    anim.speed = quick;
                    anim.CrossFadeInFixedTime(exit, 0.5f * quick, 0);
                    t0 = Time.time;
                    while (Hers() && Time.time - t0 < 14f)
                    {
                        float t = Time.time - t0;
                        g.SetRotation(Quaternion.Slerp(from, rot0, Mathf.SmoothStep(0f, 1f, (t - 0.8f) / 2f)));
                        PlaceFeet(g, feet);
                        Sleeves(ex, sleeveUp0, sleeveBack0, true);
                        // (the exit leads back to her idle by itself: pin her feet again as it arrives)
                        bool isIdle = anim.GetCurrentAnimatorStateInfo(0).shortNameHash == idle, toIdle = anim.IsInTransition(0) && anim.GetNextAnimatorStateInfo(0).shortNameHash == idle;
                        if (t > 1f && (isIdle || toIdle)) { idleT += Time.deltaTime; anim.speed = speed0; }
                        SetKneel(g, k0 - idleT / 0.6f);
                        if (t > 3f && isIdle && !anim.IsInTransition(0) && _lapK <= 0f) break;
                        yield return null;
                    }
                    if (Hers())
                    {
                        if (anim.GetCurrentAnimatorStateInfo(0).shortNameHash != idle) anim.CrossFadeInFixedTime(idle, 0.4f, 0);
                        g.SetPosition(pos0); g.SetRotation(rot0); PlaceFeet(g, feet);
                    }
                }
            }
            finally
            {
                if (g != null)
                {
                    anim.speed = speed0; g.yOffsetLerp = yLerp0;
                    if (cloth != null) cloth.enabled = cloth0;
                    if (ex != null) { ex.mouthOverride.ClearBehaviour(); ex.sleevesUpTarget = sleeveUp0; ex.sleevesBackTarget = sleeveBack0; }
                    beh.interruptTime = Time.time + Random.Range(10f, 30f);
                }
                foreach (var c in ignored) if (c != null && me != null) Physics.IgnoreCollision(me, c, false);
                Crawling.Remove(g); CrawlSpot.Remove(g);
                _petG = null; _petLap = _petReach = _lapSeated = _lapOn = false; _petW = _lapK = 0f;
                HugReset();
                if (_lapBox != null) _lapBox.enabled = false;
                Log.LogInfo("[LapYou] done");
            }
        }

        /// <summary>LateUpdate while she sits: a solid surface along her thighs, and whether you are on it.</summary>
        private void LapSurface(Giantess g, PlayerDriver pl, bool hop)
        {
            var cc = pl != null && pl.controller != null ? pl.controller.m_CharacterController : null;
            var an = g.animator;
            Transform lh = an.GetBoneTransform(HumanBodyBones.LeftUpperLeg), rh = an.GetBoneTransform(HumanBodyBones.RightUpperLeg),
                      lk = an.GetBoneTransform(HumanBodyBones.LeftLowerLeg), rk = an.GetBoneTransform(HumanBodyBones.RightLowerLeg),
                      head = an.GetBoneTransform(HumanBodyBones.Head), hips = an.GetBoneTransform(HumanBodyBones.Hips);
            if (!_lapSeated || cc == null || lh == null || rh == null || lk == null || rk == null || head == null || hips == null)
            { if (_lapBox != null) _lapBox.enabled = false; _lapOn = false; return; }

            if (_lapBox == null)
            {
                var go = new GameObject("HWC.Lap");
                DontDestroyOnLoad(go);
                go.AddComponent<Rigidbody>().isKinematic = true;
                _lapBox = go.AddComponent<BoxCollider>();
                go.layer = 19;   // PlayerController.PHYSICS_OBJECT_LAYER (you ride along, like on our other solid parts)
                go.AddComponent<PhysicsObject>();
                _lapBox.enabled = false;
            }
            float rad = 0.08f * Vector3.Distance(head.position, hips.position);   // = the solid thigh's radius
            Vector3 a = (lh.position + rh.position) * 0.5f, b = (lk.position + rk.position) * 0.5f;
            float width = Mathf.Max(Vector3.Distance(lh.position, rh.position), Vector3.Distance(lk.position, rk.position)) + 2.2f * rad;
            Quaternion q = Quaternion.LookRotation(b - a, Vector3.up);
            _lapHalf = new Vector3(width * 0.5f, 1.25f * rad, Vector3.Distance(a, b) * 0.5f + rad);
            var tr = _lapBox.transform;
            tr.SetPositionAndRotation((a + b) * 0.5f + q * Vector3.up * (rad - _lapHalf.y), q);
            _lapBox.size = _lapHalf * 2f;
            if (!_lapBox.enabled)
            {
                _lapBox.enabled = true; _lapBoxIgnored = false;   // (switching a collider off forgets who ignores it)
                if (_debug.Value) Log.LogInfo($"[LapYou] lap surface {_lapHalf * 2f}, slope {Vector3.Angle(b - a, Vector3.ProjectOnPlane(b - a, Vector3.up)):0} deg, top {tr.position.y + _lapHalf.y - _lapBaseY:0.00} above the ground");
            }

            float h = PlayerHeight(pl);
            Vector3 foot = cc.transform.TransformPoint(cc.center - Vector3.up * cc.height * 0.5f);
            Vector3 l = Quaternion.Inverse(q) * (foot - tr.position);
            bool over = Mathf.Abs(l.x) < _lapHalf.x && Mathf.Abs(l.z) < _lapHalf.z;
            float above = l.y - _lapHalf.y;
            _lapOn = over && above > -0.3f * h && above < (_lapOn ? 1.5f : 0.3f) * h;   // (a hop in her lap doesn't count as leaving)

            if (_listenG == g) _lapOn = true;   // ear on her belly: still in her lap

            // she sat down over you: it doesn't trap you – solid again once you are out or on top
            bool ignore = over && above < -0.3f * h;
            if (ignore != _lapBoxIgnored) { Physics.IgnoreCollision(cc, _lapBox, ignore); _lapBoxIgnored = ignore; }

            if (!hop || _lapOn) return;
            float reach = 1.5f * h + 0.1f * HipUnit(g);
            if (Mathf.Abs(l.x) > _lapHalf.x + reach || Mathf.Abs(l.z) > _lapHalf.z + reach) return;
            // from the ground beside / before her: high enough for the highest point of her lap
            float top = Mathf.Max(a.y, b.y) + rad;
            if (!HopHigher(pl, top - foot.y + 0.1f * h, out float v, out _, out float up, out float usual)) return;
            pl.controller.ApplyJumpForce(v, false);
            Log.LogInfo($"[LapYou] hop help: {up:0.00} up (usually {usual:0.00}), her lap {tr.position.y + _lapHalf.y - foot.y:0.00} (middle) to {top - foot.y:0.00} (highest)");
        }
    }
}
