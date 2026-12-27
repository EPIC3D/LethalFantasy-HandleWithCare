using System.Linq;
using UnityEngine;

namespace LFPoke
{
    public partial class PokeRunner
    {
        // ---- the reward: a held Twin, kneaded long enough with both hands, tucks you between her breasts for a while.
        // The view glides to her cleavage (just under the necklace) and turns to look out the way she faces.
        private const float NestIn = 1.2f, NestOut = 1.0f;
        private Giantess _nestG;
        private float _nestW, _nestStartAt = -1f;
        private bool _nestOn, _nestPosSet;
        private float _nestSlipAt = -1f, _nestSlip, _nestDark, _nestYaw, _nestPitch;
        private const float NestYaw = 40f, NestPitch = 28f;
        private Vector3 _nestSavedPos, _nestN;
        private bool _nestWasOn;
        private float _nestSavedFov;

        /// <summary>Out of the lobby: no nest, no darkness left over.</summary>
        private bool _nestHeartOn;
        private float _nestShallow, _nestInAt;
        // outfits you can't slip into: Akipo in anything but her nightgown, the Twins in the underboob top
        private static bool AkipoInNightgown(Giantess g)
        {
            try { return g?.variation?.currentOutfitVariation?.outfitType == OutfitType.Nightgown; } catch { return false; }
        }
        private bool NestNoSink
        {
            get
            {
                try
                {
                    var t = _nestG?.variation?.currentOutfitVariation?.outfitType;
                    if (t == null) return false;
                    return IsAkipo(_nestG) ? t != OutfitType.Nightgown : t == OutfitType.Underboob;
                }
                catch { return false; }
            }
        }
        // Akipo: as you slip in, her breasts leave the view – both buttons held is enough then, no aim needed
        private bool AkipoBlindKnead => _nestOn && _nestHug && _nestG != null && Input.GetMouseButton(0) && Input.GetMouseButton(1);
        private static Transform NestHeartBone(Giantess g)
        {
            try { var a = g.animator; return a == null ? null : a.GetBoneTransform(HumanBodyBones.UpperChest) ?? a.GetBoneTransform(HumanBodyBones.Chest); }
            catch { return null; }
        }
        private bool _nestHug;   // tucked in from a hug: the view turns round (you face her in a hug)
        private bool _akipoSwelled;   // Akipo's hug-nest opens only after her swell reached full (this lobby visit)
        private void NestReset()
        {
            _akipoSwelled = false;
            _amuletGrow.Clear();   // (never a stale growth veto on her)
            if (!_nestOn && _nestW <= 0f && _nestDark <= 0f && _nestStartAt < 0f && _nestG == null) return;
            _nestOn = false; _nestWasOn = false; _nestW = 0f; _nestDark = 0f; _nestSlip = 0f; _nestSlipAt = -1f; _nestStartAt = -1f; _nestG = null; _nestYaw = _nestPitch = 0f;
        }

        /// <summary>Kneading is only for in here: a held Twin, you tucked between her breasts.</summary>
        // Nested between her breasts: her (far-off) legs, other characters – all out of reach; only her two breasts.
        private bool NestAllowsHit(Giantess g, MeshPick.Hit h)
        {
            if (IsTiny(g) ? !_tpPick : TinyInArms) return false;
            if (_eating) return false;   // swallowed / in the gulp: nothing out there is in reach
            if (_mouthOpen || _zoom > 0f) return false;
            // Walking about: all of her, once she has stopped growing. In her hand: hands off till she's back to her size.
            if (g != null && _amuletGrow.TryGetValue(g, out var grown) && !IsAmulet(h) && h.part != BodyPart.Mouth
                && (grown.growT < AmuletGrowSeconds || (Plugin_Active.Poses.TryGetValue(g, out Pose grownPose) && grownPose != Pose.Free))) return false;   // (her mouth stays open for the vore tease)   // grown by her pendant: hands off till she's back to her size (the pendant may still stack it)   // the vore / mouth zoom scene runs on its own: no touching till it's over
            if (_nestOn && _nestG != null)
                return h.part != BodyPart.Foot && h.part != BodyPart.Leg;   // only her far-off legs are out of reach from in there
            // held / posed by someone: the others (far off) are out of reach – as on hover
            Giantess holder = null;
            int fr = Time.frameCount;
            // only a pose marked just now (an earlier one can linger); two at once (both Twins marked while one holds
            // you): the one whose hand you are in
            float hd = float.MaxValue; Vector3 me = PlayerDriver.GetPlayerPosition();
            foreach (var kv in Plugin_Active.Poses)
                if (kv.Key != null && kv.Value != Pose.Free && Active.ContainsKey(kv.Key)
                    && Plugin_Active.PoseFrame.TryGetValue(kv.Key, out int pf) && fr - pf <= 3)
                {
                    float d = HandDist(kv.Key, me);
                    if (holder == null || d < hd) { holder = kv.Key; hd = d; }
                }
            return holder == null || g == holder;
        }

        private static float HandDist(Giantess g, Vector3 p)
        {
            try
            {
                var an = g.animator; if (an == null) return float.MaxValue;
                float d = float.MaxValue;
                var lh = an.GetBoneTransform(HumanBodyBones.LeftHand); if (lh != null) d = Mathf.Min(d, (lh.position - p).sqrMagnitude);
                var rh = an.GetBoneTransform(HumanBodyBones.RightHand); if (rh != null) d = Mathf.Min(d, (rh.position - p).sqrMagnitude);
                if (d == float.MaxValue) d = (g.transform.position - p).sqrMagnitude;
                return d;
            }
            catch { return float.MaxValue; }
        }

        private bool TwinKneadOpen(Giantess g) => g != null && _nestOn && _nestG == g && _nestW > 0.5f && TwinChestOpen(g);

        /// <summary>A welcomed chest poke while she holds you: enough of them and she tucks you in.</summary>
        private void NestPoke(Giantess g)
        {
            if (IsAkipo(g) && !AkipoInNightgown(g)) return;   // Akipo: only in her nightgown
            if (_moods.TryGetValue(g, out var nm) && LevelOf(nm.annoyance) >= 2) { _nestPokes = 0; return; }   // annoyed with you: no tucking in (and the count starts over)
            if (_nestOn || _nestW > 0f || _nestStartAt > 0f || _mouthOpen || _zoom > 0f || _eating || _dropping || !NestChestOpen(g)) return;
            if (_nestPokeG != g) { _nestPokeG = g; _nestPokes = 0; }
            if (++_nestPokes < NestPokesNeeded) return;
            _nestPokes = 0; _nestG = g; _nestStartAt = Time.time + 0.6f;
            Plugin.Log.LogInfo("[Nest] queued");
        }
        // Debug: numpad moves the nest spot while you are in (4/6 sideways, 8/2 up/down, 9/3 out/in, 5 reset), in breast-gaps
        private Vector3 _nestDbg;
        private void NestDebugKeys()
        {
            if (!_nestOn || !_debug.Value) return;   // debug only (numpad tuning)
            const float step = 0.05f;
            Vector3 v = _nestDbg;
            if (Input.GetKeyDown(KeyCode.Keypad4)) v.x -= step;
            if (Input.GetKeyDown(KeyCode.Keypad6)) v.x += step;
            if (Input.GetKeyDown(KeyCode.Keypad8)) v.y += step;
            if (Input.GetKeyDown(KeyCode.Keypad2)) v.y -= step;
            if (Input.GetKeyDown(KeyCode.Keypad9)) v.z += step;
            if (Input.GetKeyDown(KeyCode.Keypad3)) v.z -= step;
            if (Input.GetKeyDown(KeyCode.Keypad5)) v = Vector3.zero;
            if (v != _nestDbg) { _nestDbg = v; Plugin.Log.LogInfo($"[Nest] spot offset side {v.x:+0.00;-0.00} up {v.y:+0.00;-0.00} out {v.z:+0.00;-0.00}  (base: out 1.05, up 0.95)"); }
        }
        /// <summary>Who tucks you in: a warmed Twin holding you, or Akipo in a hug.</summary>
        private bool NestChestOpen(Giantess g) => g != null && (TwinChestOpen(g) || (IsAkipo(g) && Plugin_Active.Poses.TryGetValue(g, out Pose p) && p == Pose.Hug));

        // Both Twins have had you in there: they joke about it, once
        private static readonly System.Collections.Generic.HashSet<CharacterType> _nestedBy = new System.Collections.Generic.HashSet<CharacterType>();
        private static bool _nestJokeDone;
        private System.Collections.IEnumerator NestJoke()
        {
            yield return new WaitForSeconds(2.5f);
            yield return WaitTalkFree(); if (!InLobbyNow) yield break;
            Log.LogInfo("[Nest] twin joke");
            SayIdle(CharacterType.BlueTwin, new[] { ("BLUETWIN_DIALOGUE_TITLE_RANDOM_20_2_B", DialogueExpression.Glowing) });
            yield return new WaitForSeconds(1f); yield return WaitTalkFree(); if (!InLobbyNow) yield break;
            SayIdle(CharacterType.RedTwin, new[] { ("REDTWIN_DIALOGUE_HOUSE_ARRIVE_ROOF_1", DialogueExpression.Smug) });
            yield return new WaitForSeconds(1f); yield return WaitTalkFree(); if (!InLobbyNow) yield break;
            SayIdle(CharacterType.BlueTwin, new[] { ("BLUETWIN_DIALOGUE_GROW_END_3_R", DialogueExpression.Smile) });
        }

        /// <summary>You slipped in between them: she notices you're stuck and helps you out.</summary>
        private System.Collections.IEnumerator NestStuckLine(Giantess g)
        {
            if (g == null || g.dialogue == null) yield break;
            try { if (_talk.Value) DialogueManager.Instance?.InterruptCurrentDialogue(); } catch { }
            yield return new WaitForSeconds(0.1f);
            var ch = g.dialogue.character;
            if (ch == CharacterType.Akipo)
            {
                SayIdle(ch, new[] { ("AKIPO_DIALOGUE_HOUSE_ATTACK_TIMEUP_2_1", DialogueExpression.Embarrased) });
                yield return new WaitForSeconds(1f); yield return WaitTalkFree(); if (!InLobbyNow) yield break;
                SayIdle(ch, new[] {   // she fishes you out – the shrink house's "let me help you" lines
                    ("AKIPO_DIALOGUE_HOUSE_ATTACK_TIMEUP_8_1", DialogueExpression.Smile),    // Looks like I need to help you out…
                    ("AKIPO_DIALOGUE_HOUSE_ATTACK_TIMEUP_10_2", DialogueExpression.Smile) }); // Since you can't seem to escape
            }
            else if (ch == CharacterType.RedTwin)
                SayIdle(ch, new[] {
                    ("REDTWIN_DIALOGUE_HOUSE_ATTACK_TIMEUP_1_1", DialogueExpression.Smug),    // You are going too slow…
                    ("REDTWIN_DIALOGUE_HOUSE_ATTACK_TIMEUP_3_1", DialogueExpression.Smug),    // Sigh, this is taking too long
                    ("REDTWIN_DIALOGUE_HOUSE_ARRIVE_ROOF_1", DialogueExpression.Laugh) });    // Hehehe, let's take the top off
            else
                SayIdle(CharacterType.BlueTwin, new[] {
                    ("BLUETWIN_DIALOGUE_HOUSE_IDLE_3", DialogueExpression.Smug),
                    ("BLUETWIN_DIALOGUE_HOUSE_ARRIVE_ROOF_2", DialogueExpression.Smug) });    // What's going on in there? Let me make an adjustment
        }

        // Her pendant fires: the magic makes her grow a stage (up to 3, one per charge); a while after the last she slowly shrinks back
        private class AmGrow { public float baseScale, lastAt, growFrom, growT = 99f, shrinkFrom, shrinkT = -1f; public int stage; public bool lined = true; }
        private readonly System.Collections.Generic.Dictionary<Giantess, AmGrow> _amuletGrow = new System.Collections.Generic.Dictionary<Giantess, AmGrow>();
        private const float AmuletGrowStep = 1.3f, AmuletHoldSeconds = 25f, AmuletGrowSeconds = 3f, AmuletShrinkSeconds = 15f;

        /// <summary>A charge fired: one stage more (up to 3). One controller per giantess does all the sizing (no tweens fighting).</summary>
        private void AmuletGrowth(Giantess g)
        {
            if (g == null || FoursGrown(g) || StoneGrows(g)) return;
            bool running = _amuletGrow.TryGetValue(g, out var st);
            if (!running) _amuletGrow[g] = st = new AmGrow { baseScale = g.scale };
            if (st.shrinkT >= 0f) st.stage = Mathf.Clamp(Mathf.FloorToInt(Mathf.Log(Mathf.Max(1f, g.scale / st.baseScale), AmuletGrowStep) + 0.001f), 0, 3);   // partly shrunk: count from her size now
            st.stage = Mathf.Min(3, st.stage + 1);
            st.lastAt = Time.time; st.growFrom = g.scale; st.growT = 0f; st.shrinkT = -1f; st.lined = false;
            Log.LogInfo($"[Amulet] {g.dialogue?.character} grows to stage {st.stage} (x{Mathf.Pow(AmuletGrowStep, st.stage):0.00})");
            try { g.sfxManager?.PlayGrowthStart(); g.fresnelAnimation?.ApplyGrowthSmallBurst(); } catch { }
            if (_destroyWhenGrown && !_hardened.Contains(g)) { _hardened.Add(g); HardenColliders(g); }   // grown: she breaks what she touches (as with Akipo)
            if (!running) StartCoroutine(AmuletGrowDriver(g, st));
        }

        /// <summary>Your hands are on her (or you are between her legs), or were a moment ago. at: your last touch.</summary>
        private bool GrownTouched(Giantess g, out float at)
        {
            at = _busyUntil.TryGetValue(g, out var bu) ? bu - 15f : -999f;   // (MarkBusy: last touch + 15 s)
            if (_strokeG == g || _kneadG == g || _chargeG == g || (_life.TryGetValue(g, out var L) && (L.spreadW > 0f || L.clampW > 0f))) at = Time.time;
            return Time.time - at < 3f;
        }

        private System.Collections.IEnumerator AmuletGrowDriver(Giantess g, AmGrow st)
        {
            try
            {
                while (g != null)
                {
                    if (!InLobbyNow) { g.scale = st.baseScale; try { g.UpdateScale(); } catch { } break; }   // left the lobby: her own size again
                    float to = st.baseScale * Mathf.Pow(AmuletGrowStep, st.stage);
                    bool touched = GrownTouched(g, out float touchedAt);   // no shrinking while you are at her: the time counts from your last touch
                    st.lastAt = Mathf.Max(st.lastAt, touchedAt - AmuletGrowSeconds);
                    if (st.growT < AmuletGrowSeconds)
                    {
                        st.growT += Time.deltaTime;
                        g.scale = Mathf.Lerp(st.growFrom, to, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(st.growT / AmuletGrowSeconds)));
                        try { g.UpdateScale(); } catch { }
                    }
                    else if (!st.lined)
                    {
                        st.lined = true;
                        try { g.sfxManager?.PlayGrowthImpact(); } catch { }
                        if (_talk.Value) try { DialogueManager.Instance?.AddDialgoueGroup(g, g.GetDialogueKey("GROW_END")); } catch { }   // her usual "I love growing" lines
                    }
                    else if (st.shrinkT >= 0f || Time.time - st.lastAt >= AmuletHoldSeconds + AmuletGrowSeconds)
                    {
                        if (st.shrinkT < 0f) { st.shrinkT = 0f; st.shrinkFrom = g.scale; Log.LogInfo($"[Amulet] {g.dialogue?.character} shrinks back from stage {st.stage}"); try { g.sfxManager?.growthStartAudioSource?.PlayAudioOneshot(); } catch { } }
                        if (!touched) st.shrinkT += Time.deltaTime;   // (already shrinking: she stops where she is)
                        g.scale = Mathf.Lerp(st.shrinkFrom, st.baseScale, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(st.shrinkT / AmuletShrinkSeconds)));
                        try { g.UpdateScale(); } catch { }
                        if (st.shrinkT >= AmuletShrinkSeconds) break;
                    }
                    yield return null;
                }
            }
            finally { _amuletGrow.Remove(g); if (g != null && !IsGrown(g) && _hardened.Remove(g)) SoftenColliders(g); }
        }

        private System.Collections.IEnumerator NestFreeLine()
        {
            yield return new WaitForSeconds(0.8f);   // once the view is back out of her
            yield return WaitTalkFree(); if (!InLobbyNow) yield break;
            SayIdle(CharacterType.RedTwin, new[] { ("REDTWIN_DIALOGUE_HOUSE_ATTACK_DOOR_1_1", DialogueExpression.Laugh) });
        }

        // no room to slip in (her outfit): after a while she's had enough of you up there
        private System.Collections.IEnumerator NestBoredLine(CharacterType ch)
        {
            yield return new WaitForSeconds(0.8f);
            yield return WaitTalkFree(); if (!InLobbyNow) yield break;
            // bored lines from the shrink house, and the lobby's "shall we go?" greetings
            if (ch == CharacterType.RedTwin) SayIdle(ch, new[] {
                ("REDTWIN_DIALOGUE_HOUSE_ATTACK_TIMEUP_2_1", DialogueExpression.Smile),       // I'm getting bored…
                ("REDTWIN_DIALOGUE_HOUSE_ATTACK_TIMEUP_STOMP_2", DialogueExpression.Smile),   // It's rude to keep a woman waiting
                ("REDTWIN_DIALOGUE_WALKING_WARN_DEATH_5_2", DialogueExpression.Smile) });     // Ready to get back at it?
            else if (ch == CharacterType.Akipo) SayIdle(ch, new[] {
                ("AKIPO_DIALOGUE_EVENT_PET_RETURN_1", DialogueExpression.Smile),              // I think that's enough for now…
                ("AKIPO_DIALOGUE_EVENT_FMASSAGE_RESULT_FAIL_8", DialogueExpression.Smile),    // Alright! That's enough resting for now
                ("AKIPO_DIALOGUE_GREETINGS_B_1", DialogueExpression.Smile),                   // Ready to head out?
                ("AKIPO_DIALOGUE_GREETINGS_B_7", DialogueExpression.Smile) });                // Shall we head out?
            else if (ch == CharacterType.BlueTwin) SayIdle(ch, new[] {
                ("BLUETWIN_DIALOGUE_HOUSE_ATTACK_TIMEUP_STOMP_3", DialogueExpression.Smile),  // I'm not waiting anymore
                ("BLUETWIN_DIALOGUE_LEVELSTART_GENERIC_5_1", DialogueExpression.Smile),       // Are you ready to get started, tiny?
                ("BLUETWIN_DIALOGUE_TITLE_RANDOM_16_1", DialogueExpression.Smile) });         // I really can't wait to grow again…
        }

        private Giantess _nestPokeG;
        private int _nestPokes;
        private const int NestPokesNeeded = 6;
        // ~8 s / 10 s / 11 s of two-hand kneading (Red); Blue sits a bit lower and further back, so later: ~10 / 12 / 13 s
        // (it is her proud chest-out pose that differs, not the twin: Red does it after liked pokes, Blue doesn't)
        private float NestProud => _nestG != null && _life.TryGetValue(_nestG, out var L) ? Mathf.SmoothStep(0f, 1f, L.prideW) : 0f;
        // swollen (her breasts grew around you): you sink out of sight sooner
        private float NestSwellK => _nestG != null && _swellG == _nestG ? 1f - 0.45f * Mathf.Clamp01(_swell) : 1f;
        private float NestHugLate => _nestHug ? 2f * NestSinkPerSec : 0f;   // from a hug: the dark comes ~4 s later (of two-hand kneading)
        private float NestBlackAt => _nestHug ? 6f * NestSinkPerSec :   // from a hug: fully dark after ~6 s
            Mathf.Lerp(0.455f, 0.385f, NestProud) * NestSwellK + NestHugLate;
        private float NestDimFrom => _nestHug ? 3f * NestSinkPerSec : // from a hug: the dark starts after ~3 s of kneading
            Mathf.Lerp(0.35f, 0.28f, NestProud) * (_nestG != null && IsAkipo(_nestG) ? 0.5f : 1f) * NestSwellK + NestHugLate;   // Akipo: starts dimming in half the time
        private float NestDimStrong => _nestHug ? 4.5f * NestSinkPerSec :
            Mathf.Lerp(0.42f, 0.35f, NestProud) * NestSwellK + NestHugLate;
        private const float NestSinkPerSec = 0.035f;   // both hands kneading: about 17 s to sink in (to the black)

        private void UpdateNest()
        {
            if (_nestStartAt > 0f && Time.time >= _nestStartAt)
            {
                _nestStartAt = -1f;
                if (_nestG != null && HeldBy(_nestG) && !_mouthOpen && _zoom <= 0f && !_eating && !_dropping)
                {
                    _nestShallow = 0f; _nestInAt = Time.time; _nestOn = true; _nestHug = Plugin_Active.Poses.TryGetValue(_nestG, out Pose hp) && hp == Pose.Hug; _nestN = Vector3.zero; _nestSlipAt = -1f; _nestSlip = 0f;
                    try { _nestG.expressionManager.eyeOverride.SetEvent("happy eyes"); _nestG.expressionManager.mouthOverride.SetEvent("happy mouth"); } catch { }
                    if (!_moods.TryGetValue(_nestG, out var m)) _moods[_nestG] = m = new Mood();
                    m.showing = true; m.clearAt = Time.time + 30f;
                    HoldFidgets(_nestG); MarkBusy(_nestG);
                    Found("nest"); Plugin.Log.LogInfo("[Nest] in");
                    if (_nestG.dialogue != null) _nestedBy.Add(_nestG.dialogue.character);
                    StartPride(_nestG);   // always chest out in here (the view is tuned to it), even after she was cross before
                }
            }
            // trust won (her chest welcomes you, in her hand): chest out – again after she was cross and forgave you
            foreach (var kv in Plugin_Active.Poses)
                if (kv.Key != null && kv.Value != Pose.Free && _life.TryGetValue(kv.Key, out var pl) && !pl.prideOn && TwinChestOpen(kv.Key)) StartPride(kv.Key);
            NestDebugKeys();
            // her heartbeat all around you (the hug has the game's own; the tummy listen plays its own then)
            if (_nestG != null && _nestW > 0f && !_nestHug && _listenW <= 0f && InLobbyNow)
            { ListenHeart(_nestG, _nestW * (1f - 0.5f * _nestDark), 0f, 10f + 14f * _nestSlip, NestHeartBone(_nestG)); _nestHeartOn = true; }   // racing a little as you sink in
            else if (_nestHeartOn) { _nestHeartOn = false; if (_listenW <= 0f) ListenHeartOff(); }
            if (_nestWasOn && !_nestOn && !_nestJokeDone && _nestedBy.Contains(CharacterType.RedTwin) && _nestedBy.Contains(CharacterType.BlueTwin))
            { _nestJokeDone = true; StartCoroutine(NestJoke()); }
            _nestWasOn = _nestOn;
            if (_nestOn)
            {
                if (_nestG == null || !HeldBy(_nestG)) _nestOn = false;   // she let go: ease out
                else
                {
                    HoldFidgets(_nestG);
                    // kneading slowly sinks you down between them; sunk in, the view dims, then she fishes you out
                    if (_nestW >= 1f && _nestSlipAt < 0f && NestNoSink)
                    {
                        // her outfit doesn't let you slip in (Akipo out of her nightgown, the Twins' underboob top): you stay
                        // up on top – after a good knead (or a while) she lifts you back out, no dark
                        float kk = AkipoBlindKnead ? 1f : Mathf.Min(_kneadW, _kneadW2);
                        _nestShallow += Time.deltaTime * (kk > 0f ? kk : 0f);
                        if (_nestShallow >= 8f || Time.time - _nestInAt > 40f)
                        {
                            _nestOn = false; Plugin.Log.LogInfo("[Nest] out (outfit: no sinking)");
                            if (_nestG != null && _nestG.dialogue != null) StartCoroutine(NestBoredLine(_nestG.dialogue.character));   // she's had enough
                        }
                    }
                    else if (_nestW >= 1f && _nestSlipAt < 0f)
                    {
                        float was = _nestSlip;
                        _nestSlip = Mathf.Min(1f, _nestSlip + Time.deltaTime * NestSinkPerSec * (AkipoBlindKnead ? 1f : Mathf.Min(_kneadW, _kneadW2)));   // only with both hands
                        if (was < NestDimFrom && _nestSlip >= NestDimFrom) { if (HasClips(BoobKey)) PlayTouch(BoobKey, _boobSound.Value); }   // the squish as you start to slip
                        if (was < NestDimStrong && _nestSlip >= NestDimStrong) StartCoroutine(NestStuckLine(_nestG));   // in the dark: she notices you're stuck in there
                        if (_nestSlip >= NestBlackAt) { _nestSlipAt = Time.time; Plugin.Log.LogInfo("[Nest] sunk"); try { _nestG.sfxManager?.growthStartAudioSource?.PlayAudioOneshot(); } catch { } }
                    }
                    { float dk = Mathf.Clamp01((_nestSlip - NestDimFrom) / (NestBlackAt - NestDimFrom)); _nestDark = dk * dk; }   // speeds up as you sink   // dims as you sink, black once the view is inside her
                    if (_nestSlipAt > 0f && Time.time - _nestSlipAt >= (_nestHug ? 4f : 1.8f))   // from a hug: she keeps you in the dark longer
                    {
                        _nestOn = false; _nestSlipAt = -1f;   // eases back out (no cut)
                        Plugin.Log.LogInfo("[Nest] out");
                        if (_nestG != null && _nestG.dialogue != null && _nestG.dialogue.character == CharacterType.RedTwin)
                            StartCoroutine(NestFreeLine());   // Red fishes you out: "You are free!"
                    }
                }
            }
            if (!_nestOn && _nestSlipAt > 0f) _nestSlipAt = -1f;   // ended some other way while sunk (she let go): the dark fades too
            if (!_nestOn && _nestSlipAt < 0f && _nestW < 0.4f) _nestDark = Mathf.MoveTowards(_nestDark, 0f, Time.deltaTime / 1.2f);   // light only once you are out of her
            // free look around from the spot: follows the pointer, eased
            float tx = 0f, ty = 0f;
            if (_nestOn && _nestSlipAt < 0f)
            {
                float hugWide = NestNoSink ? 1f : 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_nestSlip / Mathf.Max(0.01f, NestDimFrom)));   // the wide hug view narrows back as you sink
                tx = Mathf.Clamp((Input.mousePosition.x / Mathf.Max(1f, Screen.width) - 0.5f) * 2f, -1f, 1f) * (NestNoSink ? 180f : _nestHug ? Mathf.Lerp(NestYaw, 90f, hugWide) : NestYaw);   // no-sink outfits: all the way round   // from a hug: 180° across…
                ty = Mathf.Clamp((Input.mousePosition.y / Mathf.Max(1f, Screen.height) - 0.5f) * 2f, -1f, 1f);
                ty *= ty > 0f && (_nestHug || NestNoSink) ? Mathf.Lerp(NestPitch, 75f, 0.5f + 0.5f * hugWide) : NestPitch;   // …and up to 75° (narrows less as you sink)
                // sinking (~8-10 s): the look-around fades, only straight ahead
                float free = 1f - Mathf.Clamp01((_nestSlip - NestDimFrom) / (NestDimStrong - NestDimFrom));
                tx *= free; if (ty < 0f) ty *= free;   // looking up stays possible
            }
            _nestYaw = Mathf.Lerp(_nestYaw, tx, 1f - Mathf.Exp(-4f * Time.deltaTime));
            _nestPitch = Mathf.Lerp(_nestPitch, ty, 1f - Mathf.Exp(-4f * Time.deltaTime));
            _nestW = Mathf.MoveTowards(_nestW, _nestOn ? 1f : 0f, Time.deltaTime / (_nestOn ? NestIn : NestOut));
            if (!_nestOn && _nestW <= 0f && _nestStartAt < 0f) { _nestG = null; _nestSlip = 0f; _nestSlipAt = -1f; }   // (let go while sunk in: the dark still fades)
        }

        private static Texture2D _nestBlob;
        /// <summary>A soft round shadow: dense in the middle, fading to nothing at the rim.</summary>
        private static Texture2D NestBlob()
        {
            const int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = Vector2.Distance(new Vector2(x, y), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                    float a = Mathf.Clamp01(1f - r); a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(a * 1.6f));
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            t.Apply();
            return t;
        }

        private void DrawNestDark()
        {
            if (Event.current.type != EventType.Repaint) return;
            // sinking: her breasts close in from the lower corners (hides the view slipping under the model)
            float sink = _nestW > 0f ? Mathf.Clamp01((_nestSlip - NestDimFrom) / (NestDimStrong - NestDimFrom)) : 0f;
            if (sink > 0f)
            {
                _nestBlob ??= NestBlob();
                var oldC = GUI.color;
                float k = Mathf.SmoothStep(0f, 1f, sink);
                float size = Screen.height * (0.5f + 2.2f * k);
                GUI.color = new Color(0.10f, 0.05f, 0.045f, Mathf.Clamp01(sink * 3f) * Mathf.SmoothStep(0f, 1f, _nestW));
                ODraw(new Rect(-size * 0.5f, Screen.height - size * 0.5f, size, size), _nestBlob);
                ODraw(new Rect(Screen.width - size * 0.5f, Screen.height - size * 0.5f, size, size), _nestBlob);
                GUI.color = oldC;
            }
            if (_nestDark <= 0f) return;
            _softVignette ??= MakeSoftVignette();
            var old = GUI.color;
            GUI.color = new Color(0.03f, 0.01f, 0.02f, _nestDark * 0.65f);
            ODraw(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = new Color(0f, 0f, 0f, _nestDark);
            ODraw(new Rect(0, 0, Screen.width, Screen.height), _softVignette, ScaleMode.StretchToFill);
            float black = Mathf.Clamp01((_nestDark - 0.6f) / 0.4f);   // the last part: fully black (the view is in her by then)
            if (black > 0f) { GUI.color = new Color(0f, 0f, 0f, black); ODraw(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture); }
            GUI.color = old;
        }

        /// <summary>Her cleavage spot (under the necklace) and the way out from her chest.</summary>
        private bool NestSpot(Camera c, out Vector3 at, out Vector3 n)
        {
            at = n = default;
            if (_nestG == null) return false;
            try
            {
                var o = _nestG.variation?.currentOutfitVariation;
                if (o == null || o.Breast_L == null || o.Breast_R == null) return false;
                Vector3 l = BreastPos(o.Breast_L), r = BreastPos(o.Breast_R), mid = (l + r) * 0.5f;
                float d = Vector3.Distance(l, r);
                if (_nestN == Vector3.zero)
                {
                    // out of her chest, toward where you were held (in front of her)
                    Vector3 nn = Vector3.Cross(r - l, Vector3.up).normalized;
                    if (Vector3.Dot(nn, c.transform.position - mid) < 0f) nn = -nn;
                    _nestN = nn;
                }
                n = _nestN;
                float pr = NestProud;
                bool ak = IsAkipo(_nestG);
                at = mid + n * d * (Mathf.Lerp(0.9f, 1.05f, pr) + (ak ? 0.15f : 0f)) + Vector3.up * d * (Mathf.Lerp(0.85f, 0.95f, pr) - (ak ? 0.37f : 0f));   // chest out: further out and up; Akipo: lower
                if (NestNoSink && !ak) at += (Vector3.up * 0.3f + n * 0.1f) * d;   // underboob: the cleavage sits higher – start further up
                at += ((r - l).normalized * _nestDbg.x + Vector3.up * _nestDbg.y + n * _nestDbg.z) * d;   // numpad tuning
                at += (-Vector3.up * d * 0.8f - n * d * 0.1f) * Mathf.SmoothStep(0f, 1f, _nestSlip);   // slipping down between them
                return true;
            }
            catch { return false; }
        }

        /// <summary>The nest offset for the click ray (the view is moved, so the mouse must be too).</summary>
        private bool NestPos(Camera c, out Vector3 p)
        {
            p = default;
            if (_nestW <= 0f || !NestSpot(c, out var at, out _)) return false;
            p = Vector3.Lerp(c.transform.position, at, Mathf.SmoothStep(0f, 1f, _nestW));
            return true;
        }

        private void NestMove(Camera c)
        {
            if (_nestW <= 0f || !NestSpot(c, out var at, out _)) return;
            _nestSavedPos = c.transform.position; _nestPosSet = true;
            _nestSavedFov = c.fieldOfView;
            float nf = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_nestSlip - NestDimFrom) / (NestDimStrong - NestDimFrom)));
            c.fieldOfView = _nestSavedFov * (1f - 0.25f * nf * Mathf.SmoothStep(0f, 1f, _nestW));   // the view narrows as you sink
            c.transform.position = Vector3.Lerp(_nestSavedPos, at, Mathf.SmoothStep(0f, 1f, _nestW));
        }

        private void NestRestore(Camera c)
        {
            if (!_nestPosSet) return;
            c.transform.position = _nestSavedPos; c.fieldOfView = _nestSavedFov; _nestPosSet = false;
        }

        /// <summary>Tucked in: looking out the way she faces, a little down.</summary>
        private bool NestView(ref Quaternion rot)
        {
            var c = Camera.main;
            if (_nestW <= 0f || c == null || !NestSpot(c, out _, out var n)) return false;
            Quaternion look = Quaternion.LookRotation(n, Vector3.up) * Quaternion.AngleAxis(_nestYaw + (_nestHug ? 180f : 0f), Vector3.up)
                             * Quaternion.AngleAxis(10f - _nestPitch + 35f * Mathf.SmoothStep(0f, 1f, _nestSlip), Vector3.right);
            rot = Quaternion.Slerp(rot, look, Mathf.SmoothStep(0f, 1f, _nestW));
            return true;
        }

        // ---- the dialogue box: half see-through while your hands are busy on her (it sits right over her face)
        private float _textAlpha = 1f;
        private void TextFade()
        {
            bool busy = InLobbyNow && (_strokeG != null || _kneadW > 0f || _kneadW2 > 0f || _nestW > 0f || _listenW > 0f);
            float want = busy ? 0.5f : 1f;
            if (Mathf.Approximately(_textAlpha, want) && want >= 1f) return;
            _textAlpha = Mathf.MoveTowards(_textAlpha, want, Time.deltaTime * 2f);
            try { var dm = DialogueManager.Instance; if (dm != null && dm.canvasGroup != null) dm.canvasGroup.alpha = _textAlpha; } catch { }
        }
    }
}
