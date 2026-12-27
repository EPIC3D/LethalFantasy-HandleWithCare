using System.Collections;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// "No" to the game of tag (PokeRunner.Tag.cs): the steps of the game's foot massage (GiantessBehaviourEventFootMassageAkipo: "Can you step on me?", "Harder?"), but nobody asks her to: she decides, and each round is harder. A short breath after every step; after three or four she only rubs you with her sole for a while and teases, and the step after that is a hard one.
    /// Her animations, your place under her sole (a bone of her skeleton carries it), her bend and the sounds are the game's own; so is your shield taking damage (never so much that it breaks; it is made whole again at the end). Jump five times quickly to wriggle free. Now and then she asks whether you would rather run: nod, and you get up and the chase begins (TagRun).
    /// </summary>
    public partial class PokeRunner
    {
        private Giantess _ipG; private bool _ipFree, _ipSeen; private float _ipW, _ipBend; private int _ipLevel; private bool _ipRub, _ipHard, _ipRun;
        private const int IpHardest = 3;

        // she enjoys it and decides alone: none of the game's lines that thank for the wish, worry or blush
        private static readonly string[][] IpSay =
        {
            new[] { "EVENT_FMASSAGE_MINIGAME_STEP_FOLLOWUP_10", "EVENT_FMASSAGE_MINIGAME_STEP_MESSAGE_5", "HOUSE_ATTACK_DOOR_STOMP_5" },   // so very little under my foot / your name really suits you, so little under my foot / Squish
            new[] { "EVENT_FMASSAGE_MINIGAME_STEP_FOLLOWUP_20", "WALKING_ACCIDENT_STOMP_3", "EVENT_FMASSAGE_IDLE_SHIELDGOOD_3_1" },        // much squishier than I expected / Was that a tiny wiggle? / doing a lot better than I thought
            new[] { "EVENT_FMASSAGE_IDLE_SHIELDGOOD_2", "ATTACK_STOMP_SURVIVE_2_2", "EVENT_FMASSAGE_IDLE_SHIELDGOOD_6" },                  // Look at that shield… / I could have stepped down much harder, you know / Your shield's still holding? Good!
            new[] { "ATTACK_STOMP_SURVIVE_3_1", "EVENT_FMASSAGE_IDLE_SHIELDGOOD_5", "HOUSE_SURVIVED_BARELY_REPEAT_2_2" },                  // Most can't last even a millisecond under my foot / I'm glad you can handle me! / starting to think you enjoy the thrill a little too much
        };
        private static readonly string[][] IpMore =   // before it gets harder, by the level that comes
        {
            new[] { "ATTACK_STOMP_SURVIVE_2_1", "EVENT_FMASSAGE_MINIGAME_STEPHARDER_START_13" },    // I may be going too easy on you / I trust you can handle it
            new[] { "EVENT_FMASSAGE_MINIGAME_STEPHARDER_START_17", "HOUSE_ATTACK_DOOR_STOMP_6" },   // Looks like you're handling it, so I'll go a little harder / Take this
            new[] { "ATTACK_STOMP_START_10", "HOUSE_ATTACK_TIMEUP_STOMP_6" },                       // I'm too big for you to escape / Here I come!
        };
        private static readonly string[] IpTease =   // while her sole only rubs you, between the steps
        {
            "EVENT_FMASSAGE_START_L_1", "EVENT_FMASSAGE_START_L_2", "EVENT_FMASSAGE_IDLE_22", "EVENT_FMASSAGE_IDLE_23", "EVENT_FMASSAGE_IDLE_16", "EVENT_FMASSAGE_IDLE_21_1", "EVENT_FMASSAGE_IDLE_20_1", "EVENT_FMASSAGE_IDLE_14",
        };   // what a vulnerable position you placed yourself in / it'll only take me a bit of force to… / How's the weather down there? / I wonder if you should squirm more… / to be my little one? / I like it when you're under me like this… / I love teasing you… / The perks of being big, am I right?
        private void IpTalk(string key, DialogueExpression e) => TagSay(BdL((key, e)));

        /// <summary>Your place in the game's scene, for what she wears on her feet.</summary>
        private static Transform IpPlace(Giantess g)
        {
            var scene = GiantessBehaviourEventFootMassageAkipo.Instance; if (scene == null || g == null || g.variation == null || g.variation.currentShoeVariation == null) return null;
            var t = scene.GetFootCameraTransform(g).dialogue.playerTransform; return t != null && t.IsChildOf(g.transform) ? t : null;
        }

        private IEnumerator TagPress(Giantess g, float till)
        {
            var anim = g.animator; var ai = g.aiLogic; int S(string n) => Animator.StringToHash(n); int intro = S("StartFootMassageAnimation"), loop = S("FootMassageCaressLoop"), outro = S("FootMassageOutro"), idle = S("Idle"), play = S("FootMassageInterrupt"); var steps = new[] { S("FootMassageStomp1"), S("FootMassageStomp2"), S("FootMassageStomp3") };
            if (!anim.HasState(0, loop)) loop = S("FootMassageLoop"); foreach (int s in new[] { intro, loop, outro, steps[0], steps[1], steps[2] }) if (!anim.HasState(0, s)) { Log.LogInfo("[Press] this animator has no foot massage"); yield break; }
            var beh = ai.currentBehaviour as GiantessBehaviourStandIdle; var pl = PlayerDriver.LocalPlayer; if (beh == null || g.giantessIK == null || pl == null || IpPlace(g) == null) { Log.LogInfo("[Press] not possible: " + (beh == null ? "she is busy" : "no place under her foot")); yield break; }
            bool Hers() => TagOk(g) && ai.currentBehaviour == beh && PlayerDriver.LocalPlayer == pl && !pl.killed;
            var ex = g.expressionManager; Vector3 pos0 = g.transform.position, to = Flat(pl.transform.position - pos0); Quaternion rot0 = g.transform.rotation, rot1 = to.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(to) : rot0; var feet = SnapFeet(g); float began = Time.time;
            Crawling.Add(g); CrawlSpot[g] = pos0; _massG = _ipG = g; _massK = _massLift = 0f; _massUp = _ipFree = _ipSeen = _ipRub = _ipHard = _ipRun = false; _ipLevel = 0; _ipHitAt = -99f; beh.interruptTime = Time.time + 9999f; int done = 0;
            try
            {
                foreach (var kind in new[] { SoundType.GiantessStepInteractionLvl0, SoundType.GiantessStepInteractionLvl1, SoundType.GiantessStepInteractionLvl2, SoundType.GiantessStepInteractionLvl3 })
                    try { foreach (var c in AudioManager.Instance.GetRandomAudioClips(kind)) if (c != null && c.loadState == AudioDataLoadState.Unloaded) c.LoadAudioData(); } catch { }
                ex?.mouthOverride.SetBehaviour(ExpressionEnum.MouthSmile); TagSoft(g, true); _itSoftTill = float.MaxValue; anim.CrossFadeInFixedTime(intro, 0.3f, 0); ex?.eyeOverride.SetBehaviour(ExpressionEnum.Smug); IpTalk("ATTACK_STOMP_CAUGHT_4", DialogueExpression.Smug);   // Right where I want you!
                // you lie down in the place the game has for you; it hangs on her skeleton and goes along with her foot
                _bcView = Vector2.zero; _bcOn = _bcHand = _bcAsk = false; _bsWake = _bsShut = _bsUp = _bsLap = _bsMorn = _bsSleeper = _bsGame = _bsTalk = false; _bsWild = true; _bsAt = Time.time + 9999f; _bsStood = pl.transform.position; IpEye(g, pl); _bsOn = _ipSeen = true;
                float kick = 0f, next = 0f, stepAt = 0f, askAt = -1f; int kicks = 0, left = 0, tease = Random.Range(0, IpTease.Length), rubs = 0; var said = new int[IpHardest + 1]; bool ready = false, stepping = false, landed = false, moved = false;
                while (Hers() && !_ipFree && !_ipRun)
                {
                    float now = Time.time, t = now - began; _massK = Mathf.Clamp01(t / 0.3f); _niNo = Mathf.Max(_niNo, now + 5f);
                    if (t < 1.6f) { g.SetRotation(Quaternion.Slerp(rot0, rot1, Mathf.SmoothStep(0f, 1f, (t - 0.1f) / 1.3f))); PlaceFeet(g, feet); }
                    if (!moved && _bsW >= 1f && t > 2f) { moved = true; var place = IpPlace(g); if (place != null) { Vector3 on = BarrelGround(new Vector3(place.position.x, pos0.y + 0.5f, place.position.z)) + Vector3.up * 0.05f; Log.LogInfo($"[Press] your body {Flat(on - pl.transform.position).magnitude:0.0} m over to its place, your eyes {place.position.y - on.y:0.00} m above the ground there"); pl.Warp(on); ZeroFall(pl); _bsStood = on; } }
                    var st = anim.GetCurrentAnimatorStateInfo(0); float part = Mathf.Clamp01(t / Mathf.Max(20f, till - began));
                    if (!ready)
                    {
                        if (st.shortNameHash == intro && st.normalizedTime > 0.92f || t > 6f) { ready = true; anim.CrossFadeInFixedTime(loop, 0.25f, 0); next = now + 0.5f; IpShield(true); }
                    }
                    else if (stepping)
                    {
                        bool inStep = System.Array.IndexOf(steps, st.shortNameHash) >= 0;
                        if (!landed && (inStep && st.normalizedTime > 0.64f || now - stepAt > 2.5f)) { landed = true; done++; IpLands(done); }
                        if (inStep && st.normalizedTime > 0.92f || now - stepAt > 3.5f)
                        {
                            stepping = false; anim.CrossFadeInFixedTime(loop, 0.25f, 0); next = now + Mathf.Lerp(2.4f, 1.6f, part) * Random.Range(0.85f, 1.2f); left--;
                            if (left == 1 && !TagTalks) IpTalk(IpSay[_ipLevel][said[_ipLevel]++ % 3], Random.value < 0.5f ? DialogueExpression.Smug : DialogueExpression.Happy);
                        }
                    }
                    else if (now > till - 1.5f) { Log.LogInfo("[Press] the itch is gone"); break; }
                    else if (_ipRub && now < next)
                    {
                        if (st.shortNameHash == play && st.normalizedTime > 0.9f && !anim.IsInTransition(0)) anim.CrossFadeInFixedTime(loop, 0.25f, 0);
                        if (askAt > 0f && now > askAt)
                        {   // your answer
                            var cam = Camera.main; if (cam == null || InputTaken) { _itNod.Reset(); _itShake.Reset(); }
                            else
                            {
                                int n = _itNod.Add(cam.transform.eulerAngles.x), s = _itShake.Add(cam.transform.eulerAngles.y);
                                if (n >= Swings && n >= s) { _ipRun = true; Found("nod"); Log.LogInfo("[Press] you nod: rather a chase"); } else if (s >= Swings) { askAt = -1f; next = now + 1f; Found("nod"); AskHush(); TagFace(g, ExpressionEnum.Smug, ExpressionEnum.MouthSmile); Log.LogInfo("[Press] you shake your head: she goes on"); }
                            }
                        }
                    }
                    else if (now > next)
                    {
                        if (_ipRub) { _ipRub = false; _ipHard = done > 0; askAt = -1f; }
                        else if (left <= 0 && till - now > 12f)
                        {   // only her sole, slowly, for a while
                            left = Random.Range(3, 5); _ipRub = true; next = now + (done == 0 ? 4f : Random.Range(5f, 7f)); bool ask = rubs % 2 == 1 && _askOn.Value; if (rubs++ % 2 == 0 && done > 0 && anim.HasState(0, play)) anim.CrossFadeInFixedTime(play, 0.3f, 0);
                            if (ask) { if (TagTalks) AskHush(); TagSay(BdL(("ENDGAME_START_QUICK_5_4", DialogueExpression.Smug), ("ENDGAME_START_QUICK_1_4", DialogueExpression.Smug))); next = now + 9f; askAt = now + 1f; _itNod.Reset(); _itShake.Reset(); }   // are you going to make me chase you, or shall I just stomp? / Do I chase you down, or do we skip to the good part?
                            else if (!TagTalks) IpTalk(IpTease[tease++ % IpTease.Length], DialogueExpression.Smug); Log.LogInfo($"[Press] she rubs you, after {done} steps{(ask ? ", and asks: rather a chase? (nod)" : "")}"); yield return null; continue;
                        }
                        int want = Mathf.Min(IpHardest, (int)(part * (IpHardest + 1.4f)));
                        if (want > _ipLevel)
                        {   // she has decided: harder
                            _ipLevel++; if (TagTalks) AskHush(); IpTalk(IpMore[_ipLevel - 1][Random.Range(0, 2)], DialogueExpression.Smug); next = now + 1.6f; Log.LogInfo($"[Press] harder: {_ipLevel}, after {done} steps");
                        }
                        else { stepping = true; landed = false; stepAt = now; anim.SetFloat("AnimationSpeedCustom", 1f + 0.15f * _ipLevel); anim.CrossFadeInFixedTime(steps[Random.Range(0, steps.Length)], 0.2f, 0); }
                    }
                    if (!InputTaken && Input.GetKeyDown(KeyCode.Space)) { kicks = now - kick < 1f ? kicks + 1 : 1; kick = now; Sig("Wriggle", 0.3f); if (kicks >= 5) { _ipFree = true; Log.LogInfo("[Press] you wriggle free"); } }
                    yield return null;
                }

                // ---- her foot back
                if (Hers())
                {
                    _ipRub = false; if (_ipRun) AskHush(); else TagSay(_ipFree ? BdL(("ATTACK_STOMP_SURVIVE_1_1", DialogueExpression.Smug)) : BdL(("EVENT_FMASSAGE_RESULT_PERFECT_2", DialogueExpression.Happy), ("EVENT_FMASSAGE_RESULT_PERFECT_8", DialogueExpression.Happy)));   // You made it out? You're sturdier than you look / goodness, that felt really good / That was fun… truly fun
                    anim.SetFloat("AnimationSpeedCustom", 1f); anim.CrossFadeInFixedTime(outro, 0.3f, 0); float t0 = Time.time, back = -1f; _ipSeen = false;
                    for (float t = 0f; t < 0.5f; t += Time.deltaTime) yield return null; if (_bsOn) BedUp();
                    while (Hers() && Time.time - t0 < 6f)
                    {
                        PlaceFeet(g, feet); var st = anim.GetCurrentAnimatorStateInfo(0); if (back < 0f && (st.shortNameHash == outro && st.normalizedTime > 0.88f || Time.time - t0 > 4f)) { back = Time.time; anim.CrossFadeInFixedTime(idle, 0.35f, 0); }
                        if (back > 0f) { _massK = Mathf.Min(_massK, 1f - (Time.time - back) / 0.35f); if (_massK <= 0f && !anim.IsInTransition(0)) break; }
                        yield return null;
                    }
                    if (Hers()) { if (anim.GetCurrentAnimatorStateInfo(0).shortNameHash != idle && !anim.IsInTransition(0)) anim.CrossFadeInFixedTime(idle, 0.4f, 0); g.SetPosition(pos0); PlaceFeet(g, feet); }
                }
            }
            finally
            {
                if (_bsOn) BedUp(); _ipSeen = _ipRub = false; IpShield(false); _itSoftTill = 0f; TagSoft(g, false);
                if (g != null) { try { anim.SetFloat("AnimationSpeedCustom", 1f); ex?.mouthOverride.ClearBehaviour(); ex?.eyeOverride.ClearBehaviour(); } catch { } beh.interruptTime = Time.time + Random.Range(10f, 30f); if (ai != null && ai.currentBehaviour == beh && _massK > 0f) IdleAnew(g); }
                Crawling.Remove(g); CrawlSpot.Remove(g); _massG = null; _massK = 0f; Log.LogInfo($"[Press] over after {Time.time - began:0} s, {done} steps, level {_ipLevel}");
            }
        }

        // ---- what a step does to you
        private static readonly float[] IpHurt = { 0.03f, 0.07f, 0.12f, 0.18f };   // of your whole shield (the game: 5 % more with each "harder")
        private float _ipHitAt = -99f, _ipHitK, _ipSeed, _ipUiAlpha; private bool _ipUi; private readonly System.Collections.Generic.List<GameObject> _ipUiOff = new System.Collections.Generic.List<GameObject>();

        /// <summary>One step is down on you.</summary>
        private void IpLands(int n)
        {
            float k = Mathf.Clamp01(_ipLevel / (float)IpHardest + (_ipHard ? 0.15f : 0f)); _ipHitAt = Time.time; _ipHitK = k; _ipSeed = Random.Range(0f, 50f); Sig("Press", 0.3f + 0.7f * k); _bsK = Mathf.Max(_bsK, 0.05f + 0.4f * k);   // (you squint)
            PlayGameSoundPitch(_ipLevel == 0 ? SoundType.GiantessStepInteractionLvl0 : _ipLevel == 1 ? SoundType.GiantessStepInteractionLvl1 : _ipLevel == 2 ? SoundType.GiantessStepInteractionLvl2 : SoundType.GiantessStepInteractionLvl3, 0.6f + 0.4f * k, Random.Range(0.95f, 1.05f));
            var pl = PlayerDriver.LocalPlayer; float was = pl.GetShieldRatio, hurt = Mathf.Min(IpHurt[_ipLevel] * (_ipHard ? 1.4f : 1f), (was - 0.1f) * 0.5f); _ipHard = false;
            if (hurt > 0f) pl.DamagePlayer(hurt * pl.shield.maxCharge.GetModifiedValue, DamageTags.NonLethal | DamageTags.IgnoreDifficulty | DamageTags.QuietAudio);   // (with the game's flash of the shield)
            Log.LogInfo($"[Press] step {n}: level {_ipLevel}, force {k:0.00}, shield {was:0.00} -> {pl.GetShieldRatio:0.00}");
        }

        /// <summary>The push of a step in your view (the game's camera shake does not reach it here: your eyes are set each frame): down away from her sole, then a tremble that dies away; harder = further and longer.</summary>
        private void IpPush()
        {
            float a = Time.time - _ipHitAt, k = _ipHitK * _ipHitK * 0.6f + _ipHitK * 0.4f, gone = Mathf.Exp(-a * Mathf.Lerp(7f, 3.5f, k)); if (a < 0f || gone < 0.01f) return;
            float m = CameraShake.SHAKE_MODIFIER, push = Mathf.Clamp01(a / 0.05f) * gone, t = Time.time * 17f; float N(float o) => (Mathf.PerlinNoise(t, _ipSeed + o) - 0.5f) * 2f;
            _bsEye += (_bsRot * Vector3.back * Mathf.Lerp(0.02f, 0.12f, k) + _bsRot * new Vector3(N(0f), N(7f), 0f) * Mathf.Lerp(0.01f, 0.08f, k)) * push * m;
            _bsRot *= Quaternion.Euler((Mathf.Lerp(0.6f, 5f, k) * Mathf.Cos(a * 14f) + N(13f) * Mathf.Lerp(0.3f, 2.5f, k)) * push * m, N(19f) * Mathf.Lerp(0.2f, 2f, k) * push * m, N(29f) * Mathf.Lerp(0.3f, 4f, k) * push * m);
        }

        /// <summary>Your shield bar on the screen as in the game's scene, a full shield before and after. Safe to call again.</summary>
        private void IpShield(bool on)
        {
            if (on == _ipUi) return; _ipUi = on;
            try
            {
                var pl = PlayerDriver.LocalPlayer; if (pl != null && !pl.killed) { pl.shield.damage = 0f; pl.shield.GiveFullCharge(); }
                var ui = GameUI.Instance; if (ui == null) return;
                if (on)
                {
                    _ipUiAlpha = ui.canvasGroupAlpha; _ipUiOff.Clear(); foreach (var o in ui.healthBarGameObjects) if (o != null && !o.activeSelf) _ipUiOff.Add(o); var bar = ui.shieldDamageBarUI.gameObject; if (!bar.activeSelf && !_ipUiOff.Contains(bar)) _ipUiOff.Add(bar);
                    ui.SetCanvasGroupAlpha(1f); ui.forceDisplayHealthBar = true; bar.SetActive(true);
                }
                else { ui.forceDisplayHealthBar = false; ui.SetCanvasGroupAlpha(_ipUiAlpha); foreach (var o in _ipUiOff) if (o != null) o.SetActive(false); _ipUiOff.Clear(); }
            }
            catch (System.Exception e) { Log.LogWarning("[Press] shield bar: " + e.Message); }
        }

        // ---- her sole rubbing you: a soft, low brush each time her foot turns back (the sound of her hand, slower)
        private float _ipExt, _ipRubAt; private int _ipDir; private bool _ipWas;
        private void IpRubSound(Giantess g, Transform foot, bool on)
        {
            if (!on || foot == null) { _ipWas = false; return; }
            Vector3 v = foot.position - g.transform.position; float x = (Vector3.Dot(v, g.transform.forward) + v.y) / HipUnit(g), since = Time.time - _ipRubAt; if (!_ipWas) { _ipWas = true; _ipExt = x; _ipDir = 0; _ipRubAt = Time.time - 1.5f; return; }
            bool turned = false; if (_ipDir >= 0 && x > _ipExt || _ipDir <= 0 && x < _ipExt) { if (_ipDir != 0) _ipExt = x; else if (Mathf.Abs(x - _ipExt) > 0.002f) { _ipDir = x > _ipExt ? 1 : -1; _ipExt = x; } } else if (Mathf.Abs(x - _ipExt) > 0.002f) { _ipDir = -_ipDir; _ipExt = x; turned = true; }
            if (turned && since > 0.7f || since > 2.2f) { _ipRubAt = Time.time; _petNear = true; PetRustle(Random.Range(0.9f, 1.3f), 0.6f + 0.4f * Random.value); }
        }

        private bool IpEye(Giantess g, PlayerDriver pl)
        {
            var t = IpPlace(g); if (t == null || pl == null || pl.cameraTransform == null) return false;
            _bsEye = t.position + t.rotation * Vector3.Scale(pl.cameraTransform.localPosition, pl.transform.lossyScale); _bsRot = t.rotation; return true;
        }

        /// <summary>LateUpdate, over her animation: her left foot as high as the game's scene holds it (what its foot IK does there), and your eyes in their place.</summary>
        private void TagPressPose()
        {
            var g = _ipG; if (g is null) return; if (g == null || g.animator == null) { IpShield(false); _ipRub = false; _ipG = null; _ipW = _ipBend = 0f; return; }
            bool on = _massG == g; _ipW = Mathf.MoveTowards(_ipW, on ? 1f : 0f, Time.deltaTime / 0.4f); _ipBend = Mathf.MoveTowards(_ipBend, on && _ipSeen ? 1f : 0f, Time.deltaTime / 1.8f); if (!on && _ipW <= 0f && _ipBend <= 0f) { _ipG = null; return; }
            var an = g.animator; var ik = g.giantessIK != null ? g.giantessIK.leftFootIK : null; Transform hip = an.GetBoneTransform(HumanBodyBones.LeftUpperLeg), knee = an.GetBoneTransform(HumanBodyBones.LeftLowerLeg), foot = an.GetBoneTransform(HumanBodyBones.LeftFoot);
            if (on && ik != null && ik.armature != null && ik.armatureTransform != null && hip != null && knee != null && foot != null)
            {
                float w = an.GetFloat("LeftSpecialIK") * _massK * _ipW, y = 0f;
                if (w > 0f)
                {
                    try { var a = ik.armatureTransform; y = (ik.armature.GetFloorResultsSpecial(a, a.position, a.rotation, g.giantessIK.floorLayerMask).y - a.position.y) * an.GetFloat("LeftSpecialGround"); } catch { }
                    Vector3 s = ik.armatureTransform.lossyScale; y += an.GetFloat("LeftFootRaise") * g.giantessIK.footRaiseOffset * Mathf.Max(s.x, s.y, s.z);
                    if (Mathf.Abs(y) < 0.6f * HipUnit(g)) SolveArm(hip, knee, foot, foot.position + Vector3.up * y * w, foot.rotation);
                }
            }
            if (!on) { IpShield(false); _ipRub = false; } IpRubSound(g, foot, on && _ipRub);
            if (on && _ipSeen && _bsOn && IpEye(g, PlayerDriver.LocalPlayer)) IpPush();
        }

        /// <summary>She bends over you as in that scene (from her idle, which has no bend of its own).</summary>
        internal static void TagBend(Giantess g, ref Quaternion bend)
        {
            var me = Instance; if (me == null || g == null || me._ipBend <= 0f || me._ipG != g) return; var scene = GiantessBehaviourEventFootMassageAkipo.Instance; if (scene == null) return;
            bend = Quaternion.Slerp(bend, scene.stepSpineLookCurveOffset, Mathf.SmoothStep(0f, 1f, me._ipBend));
        }
    }
}
