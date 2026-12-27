using System.Collections;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Akipo, lobby free roam: stroke her foot gently a few times and, if she likes it, she turns to you and holds her left
    /// foot out (the game's own foot massage pose, standing). Keep massaging and she enjoys it; stop and she gets impatient
    /// and stamps; walk away or leave it alone for a while and she takes her foot back. You are never locked.
    /// </summary>
    public partial class PokeRunner
    {
        private ConfigEntry<bool> _massOn;
        private ConfigEntry<int> _massStrokes;
        private ConfigEntry<float> _massIdle, _massHeight;

        private void BindFootMassage(ConfigFile cfg)
        {
            _massOn = cfg.Bind("FootMassage", "Enabled", true, "Akipo, lobby free roam: stroke her bare foot gently a few times and she holds it out for you to massage. Walk away and she takes it back.");
            _massStrokes = cfg.Bind("FootMassage", "Strokes", 3, "How many gentle strokes on her foot (shortly after one another) it takes. Hasty ones tickle her and start the count again.");
            _massIdle = cfg.Bind("FootMassage", "IdleSeconds", 30f, "After this many seconds without a touch she takes her foot back.");
            _massHeight = cfg.Bind("FootMassage", "FootHeight", 0.1f, "How high she holds her foot out (in units of her hip height).");
        }

        private const float MassSide = 0.13f, MassToes = 0.62f, MassImpatient = 7f;   // hip heights: her foot lands this far beside you / reaches this far forward; seconds until she stamps

        private int _massCount; private float _massCountAt = -99f, _massTouch;
        private Giantess _massG;
        private float _massK;                // 0 = left foot pinned by her idle, 1 = the animation places it
        private float _massLift; private bool _massUp;

        private static readonly (string, DialogueExpression)[] MassStartLines =
        {
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_START_F_MAIDEN_2", DialogueExpression.Embarrased),   // It's a little embarrassing, but it's also comforting
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_START_F_CARETAKER_4", DialogueExpression.Glowing),   // And that's worth a little embarrassment, right?
        };
        private static readonly (string, DialogueExpression)[] MassLines =
        {
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_1", DialogueExpression.Glowing),                // This is so nice
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_2", DialogueExpression.Glowing),                // I can't believe how peaceful this is
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_5", DialogueExpression.Happy),                  // This is really nice, just me and you, and my foot
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_6", DialogueExpression.Glowing),                // Knowing how much you care about me... this is rather soothing
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_8", DialogueExpression.Smile),                  // Quality time together is important
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_LOWTENSION_1", DialogueExpression.Embarrased),  // you're making me a little embarrassed
        };
        private static readonly (string, DialogueExpression)[] MassImpatientLines =
        {
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_LOWTENSION_3", DialogueExpression.Smug),        // I'm starting to wonder if you like teasing me
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_HIGHTENSION_4", DialogueExpression.Smug),       // I'm starting to think you really like teasing me
        };
        private static readonly (string, DialogueExpression)[] MassEndLines =
        {
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_RESULT_FAIL_1", DialogueExpression.Smile),           // Oh, you're done already? Okay! Let's stop right here then
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_RESULT_TENSION_3", DialogueExpression.Embarrased),   // I really didn't expect to enjoy that as much as I did
            ("AKIPO_DIALOGUE_EVENT_FMASSAGE_RESULT_PERFECT_2", DialogueExpression.Glowing),      // Hehe... goodness, that felt really good
        };

        /// <summary>A gentle stroke on her foot that she enjoyed.</summary>
        private void NoteFootStroke(Giantess g)
        {
            if (_strokeLeg) return;
            if (_massG != null) { if (_massG == g) _massTouch = Time.time; return; }
            var pl = PlayerDriver.LocalPlayer;
            if (!_massOn.Value || !IsAkipo(g) || g.animator == null || _petG != null || !PetYouFree(pl) || !CanAnimate(g) || Fidgeting(g) || !PetMoodOk(g)) { _massCount = 0; return; }
            if (Time.time - _massCountAt > 6f) _massCount = 0;
            _massCountAt = Time.time;
            PetWhere(g, pl.transform.position, out float d, out float a);
            if (_debug.Value) Log.LogInfo($"[Massage] gentle stroke {_massCount + 1}: distance {d:0.00} (max {PetLeave:0.00}), angle {a:0} (max 110)");
            if (d > PetLeave || a > 110f) return;   // (from behind she can't hold it out to you)
            if (++_massCount < Mathf.Max(1, _massStrokes.Value)) return;
            _massCount = 0;
            StartCoroutine(FootMassage(g));
        }

        /// <summary>After her idle behaviour pinned her feet: let go of the left one while she holds it out.</summary>
        private static void MassageFoot(Giantess g)
        {
            if (Instance == null || g == null || Instance._massG != g || Instance._massK <= 0f) return;
            float w = 1f - Mathf.SmoothStep(0f, 1f, Instance._massK);
            var an = g.animator;
            an.SetIKPositionWeight(AvatarIKGoal.LeftFoot, w); an.SetIKRotationWeight(AvatarIKGoal.LeftFoot, w);
            an.SetIKHintPositionWeight(AvatarIKHint.LeftKnee, w);
        }

        /// <summary>LateUpdate: over the animated pose, hold her left foot up a little, toes raised.</summary>
        private void MassageLift()
        {
            var g = _massG;
            if (g == null || g.animator == null) { _massLift = 0f; return; }
            _massLift = Mathf.MoveTowards(_massLift, _massUp ? 1f : 0f, Time.deltaTime * (_massUp ? 1.2f : 2.5f));
            if (_massLift > 0f && _footG == g && _footLeft) _footGrounded = false;   // held up: it flexes in your hands
            if (_massLift <= 0f) return;
            var an = g.animator;
            Transform hip = an.GetBoneTransform(HumanBodyBones.LeftUpperLeg), knee = an.GetBoneTransform(HumanBodyBones.LeftLowerLeg), foot = an.GetBoneTransform(HumanBodyBones.LeftFoot), toes = an.GetBoneTransform(HumanBodyBones.LeftToes);
            if (hip == null || knee == null || foot == null) return;
            float w = Mathf.SmoothStep(0f, 1f, _massLift), u = HipUnit(g);
            float up = Mathf.Clamp(_massHeight.Value, 0f, 0.3f) + 0.006f * Mathf.Sin(Time.time * 1.3f);   // (nobody holds a foot perfectly still)
            Vector3 fwd = toes != null ? toes.position - foot.position : g.transform.forward; fwd.y = 0f;
            Vector3 axis = Vector3.Cross(fwd, Vector3.up);
            Quaternion rot = axis.sqrMagnitude > 1e-10f ? Quaternion.AngleAxis(12f * w, axis.normalized) * foot.rotation : foot.rotation;
            SolveArm(hip, knee, foot, foot.position + Vector3.up * up * u * w, rot);
        }

        /// <summary>You stand where her foot would come down.</summary>
        private static bool UnderHerFoot(Giantess g, Vector3 p)
        {
            Vector3 d = p - g.transform.position; float u = HipUnit(g);
            float side = Mathf.Abs(Vector3.Dot(d, g.transform.right)) / u, ahead = Vector3.Dot(d, g.transform.forward) / u;
            return side < 0.1f && ahead > 0.2f && ahead < MassToes;
        }

        private IEnumerator FootMassage(Giantess g)
        {
            var anim = g.animator; var ai = g.aiLogic;
            int intro = Animator.StringToHash("StartFootMassageAnimation"), loop = Animator.StringToHash("FootMassageLoop"),
                outro = Animator.StringToHash("FootMassageOutro"), idle = Animator.StringToHash("Idle");
            var stamps = new[] { Animator.StringToHash("FootMassageStomp1"), Animator.StringToHash("FootMassageStomp2"), Animator.StringToHash("FootMassageStomp3") };
            foreach (int s in new[] { intro, loop, outro, stamps[0], stamps[1], stamps[2] })
                if (!anim.HasState(0, s)) { Log.LogInfo("[Massage] this animator has no foot massage animation"); yield break; }
            var beh = ai.currentBehaviour as GiantessBehaviourStandIdle;
            if (g.giantessIK == null || beh == null) yield break;

            var ex = g.expressionManager;
            Quaternion rot0 = g.transform.rotation; Vector3 pos0 = g.transform.position;
            var feet = SnapFeet(g);
            var ignored = new List<Collider>();
            Collider me = null;
            bool Hers() => g != null && ai != null && ai.currentBehaviour == beh && InLobbyNow;

            Crawling.Add(g); CrawlSpot[g] = pos0;
            _massG = g; _massK = _massLift = 0f; _massUp = false; _massTouch = Time.time;
            beh.interruptTime = Time.time + 9999f;
            try
            {
                Found("massage"); Log.LogInfo("[Massage] she likes it: she holds her foot out");
                ex?.mouthOverride.SetBehaviour(ExpressionEnum.MouthSmile);
                SayIdle(CharacterType.Akipo, InRole(RoleMoment.MassStart, MassStartLines));
                me = PlayerDriver.LocalPlayer.controller.m_CharacterController;
                var shin = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);   // the moving foot doesn't shove you about
                if (me != null && shin != null)
                    foreach (var c in shin.GetComponentsInChildren<Collider>(true))
                        if (!c.isTrigger && !Physics.GetIgnoreCollision(me, c)) { Physics.IgnoreCollision(me, c, true); ignored.Add(c); }

                // toward you; if you stand close, a little past you, so her foot comes down beside you and not on you
                Vector3 to = PlayerDriver.LocalPlayer.transform.position - pos0; to.y = 0f;
                float dist = to.magnitude / HipUnit(g);
                float past = dist < MassToes + 0.05f ? Mathf.Asin(Mathf.Min(0.9f, MassSide / Mathf.Max(dist, 0.01f))) * Mathf.Rad2Deg : 0f;
                if (Vector3.Dot(to, g.transform.right) < 0f) past = -past;   // (you stay on the side you are on)
                Quaternion rot1 = to.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(to) * Quaternion.Euler(0f, -past, 0f) : rot0;
                if (_debug.Value) Log.LogInfo($"[Massage] you are {dist:0.00} away: she aims {past:0} deg beside you");

                anim.CrossFadeInFixedTime(intro, 0.3f, 0);
                float t0 = Time.time, awayT = 0f, talkAt = Time.time + 12f, stampAt = 0f;
                bool ready = false, stamping = false, landed = false, sulked = false;
                while (Hers())
                {
                    float t = Time.time - t0;
                    if (t < 1.6f)
                    {
                        g.SetRotation(Quaternion.Slerp(rot0, rot1, Mathf.SmoothStep(0f, 1f, (t - 0.1f) / 1.3f)));
                        PlaceFeet(g, feet);
                    }
                    _massK = Mathf.Clamp01(t / 0.3f);

                    var pl = PlayerDriver.LocalPlayer;
                    if (!PetYouFree(pl) || !PetMoodOk(g)) break;
                    PetWhere(g, pl.transform.position, out float d, out float a);
                    awayT = d > PetLeave || (t > 1.6f && a > 110f && d > 0.25f) ? awayT + Time.deltaTime : 0f;
                    if (awayT > 1f) break;
                    if (Time.time - _massTouch > Mathf.Max(5f, _massIdle.Value)) { Log.LogInfo("[Massage] no touch for a while"); break; }

                    var st = anim.GetCurrentAnimatorStateInfo(0);
                    if (!ready)
                    {
                        if (st.shortNameHash == intro && st.normalizedTime > 0.5f) _massUp = true;   // on its way down: stays up in the air
                        if ((st.shortNameHash == intro && st.normalizedTime > 0.92f) || t > 4f)
                        {
                            ready = true; _massUp = true;
                            anim.CrossFadeInFixedTime(loop, 0.25f, 0);
                            _massTouch = stampAt = Time.time;
                        }
                    }
                    else if (stamping)
                    {
                        bool inStamp = System.Array.IndexOf(stamps, st.shortNameHash) >= 0;
                        if (inStamp && !landed && st.normalizedTime > 0.68f)
                        {
                            landed = true;
                            try { g.giantessIK.leftFootIK.armature.PlaceFoot(Armature.StepEvent.Light); } catch { }
                        }
                        if ((inStamp && st.normalizedTime > 0.88f) || Time.time - stampAt > 3f)
                        {
                            stamping = false; _massUp = true;
                            anim.CrossFadeInFixedTime(loop, 0.25f, 0);
                        }
                    }
                    else
                    {
                        bool touched = Time.time - _massTouch < 3f;
                        if (touched)
                        {
                            sulked = false;
                            if (Time.time > talkAt) { talkAt = Time.time + Random.Range(18f, 30f); SayIdle(CharacterType.Akipo, InRole(RoleMoment.MassTalk, MassLines)); }
                        }
                        // you stopped: she stamps – not with your hand on her foot, and never onto you
                        bool hand = _strokeG == g && _strokeFoot && Input.GetMouseButton(0);
                        if (!hand && Time.time - Mathf.Max(_massTouch, stampAt) > MassImpatient && !UnderHerFoot(g, pl.transform.position))
                        {
                            stamping = true; landed = false; stampAt = Time.time; _massUp = false;
                            anim.CrossFadeInFixedTime(stamps[Random.Range(0, stamps.Length)], 0.2f, 0);
                            if (!sulked) { sulked = true; SayIdle(CharacterType.Akipo, MassImpatientLines); }
                        }
                    }
                    yield return null;
                }

                // her foot back, turning to where she stood
                _massUp = false;
                if (Hers())
                {
                    if (ready) PetGoodbye(g, MassEndLines);
                    Log.LogInfo("[Massage] she takes her foot back");
                    Quaternion from = g.transform.rotation;
                    float k0 = _massK, back = -1f;
                    anim.CrossFadeInFixedTime(outro, 0.3f, 0);
                    t0 = Time.time;
                    while (Hers() && Time.time - t0 < 5f)
                    {
                        float t = Time.time - t0;
                        g.SetRotation(Quaternion.Slerp(from, rot0, Mathf.SmoothStep(0f, 1f, (t - 0.2f) / 1.2f)));
                        PlaceFeet(g, feet);
                        var st = anim.GetCurrentAnimatorStateInfo(0);
                        if (back < 0f && ((st.shortNameHash == outro && st.normalizedTime > 0.88f) || t > 3f)) { back = Time.time; anim.CrossFadeInFixedTime(idle, 0.35f, 0); }
                        if (back > 0f)
                        {
                            _massK = Mathf.Min(k0, 1f - (Time.time - back) / 0.35f);
                            if (_massK <= 0f && !anim.IsInTransition(0)) break;
                        }
                        yield return null;
                    }
                    if (Hers())
                    {
                        if (anim.GetCurrentAnimatorStateInfo(0).shortNameHash != idle && !anim.IsInTransition(0)) anim.CrossFadeInFixedTime(idle, 0.4f, 0);
                        g.SetPosition(pos0); g.SetRotation(rot0); PlaceFeet(g, feet);
                    }
                }
            }
            finally
            {
                if (g != null)
                {
                    ex?.mouthOverride.ClearBehaviour();
                    beh.interruptTime = Time.time + Random.Range(10f, 30f);
                }
                foreach (var c in ignored) if (c != null && me != null) Physics.IgnoreCollision(me, c, false);
                Crawling.Remove(g); CrawlSpot.Remove(g);
                if (_footG == g) _footGrounded = true;   // back on the ground: it doesn't flex any more
                _massG = null; _massK = _massLift = 0f; _massUp = false; _massCount = 0;
                Log.LogInfo("[Massage] done");
            }
        }
    }
}
