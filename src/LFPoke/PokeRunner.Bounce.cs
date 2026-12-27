using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Red's chest as a trampoline (lobby): standing on her breasts, jump – our own arc, high (not the game's jump:
    /// no crouch, no stamina, no cooldown). Landing back on them throws you up again, a little less each time, until
    /// you just stand. Each take-off and landing goes "bloop" and her breasts give under you; meanwhile she holds still
    /// (no idle animations) and proudly puts her chest out.
    /// </summary>
    public partial class PokeRunner
    {
        private System.Action _dUpdateBounce;
        private bool _bArc; private Vector3 _bVel; private float _bG, _bH, _bArcAt;
        private Giantess _bounceG; private bool _bounceLeft; private float _bounceNextAt, _bounceBusyUntil;

        private const float BounceJumpHeights = 6f;   // the highest bounce: about this many of your heights
        private const float BounceFirstHeights = 1.2f, BounceGrow = 1.35f;   // the first hop, and how much higher each bounce gets on the way up
        private bool _bPeaked; private int _bLandings; private float _bGrewAt = -99f; private const float BounceGrowGap = 15f; private const int BounceGrowBounces = 12; private int _bGrewLanding;   // a stage every 12+ bounces and 15+ s
        /// <summary>She is growing (or shrinking) right now: no getting stuck then (her chest moves under you).</summary>
        private bool BounceGrowing(Giantess g) => g != null && _amuletGrow.TryGetValue(g, out var st) && (st.growT < AmuletGrowSeconds || st.shrinkT >= 0f);
        private float _bJumpPressedAt = -99f; private float _bTalkAt = -99f;   // (growT counts up to the end of a growth, then stays there)
        // Red's own lines: at the top of the bouncing, and when you fly off her
        private static readonly (string key, DialogueExpression e)[] BouncePeakRed = { ("REDTWIN_DIALOGUE_WALKING_WARN_LAUNCH_5", DialogueExpression.Laugh) };   // "Look! I'm playing cutie pinball!"
        private static readonly (string key, DialogueExpression e)[] BounceFlyRed =
        {
            ("REDTWIN_DIALOGUE_IDLE_EXPLOSION_2", DialogueExpression.Laugh),
            ("REDTWIN_DIALOGUE_ATTACK_EARLY_MISS_3_1", DialogueExpression.Smug),
            ("REDTWIN_DIALOGUE_ATTACK_EARLY_MISS_4_1", DialogueExpression.Laugh),
        };
        private void BounceTalk((string key, DialogueExpression e)[] set)
        {
            if (_bounceG == null || Time.time - _bTalkAt < 8f) return;
            _bTalkAt = Time.time;
            SayIdle(CharacterType.RedTwin, set);
        }
        private bool _bStop;                          // you crouched in the air: the next landing is the last one

        private void UpdateBounce()
        {
            var pl = PlayerDriver.LocalPlayer;
            if (pl == null || pl.controller == null) { BounceOff(); return; }
            if (_bounceG != null && Time.time < _bounceBusyUntil) { HoldFidgets(_bounceG); MarkBusy(_bounceG); BouncePride(_bounceG); HatAwayNow(_bounceG);   // (her hat out of the way)
                if (_amuletGrow.TryGetValue(_bounceG, out var st) && st.shrinkT < 0f) st.lastAt = Mathf.Max(st.lastAt, Time.time - AmuletGrowSeconds);   // grown: no shrinking back while you bounce
            }
            bool jumpKey = false;
            try { jumpKey = KiriInputManager.Instance != null && KiriInputManager.Instance.GetKeyDown(KiriKey.Jump); } catch { jumpKey = Input.GetKeyDown(KeyCode.Space); }
            if (jumpKey) _bJumpPressedAt = Time.time;
            if (_kiss != KissPhase.None || _nestOn || _eating) { if (_bArc) BounceOff(); return; }   // her lips / the nest / her mouth have you: no bouncing
            if (_bArc) { _bHitV = 0f; try { BounceArc(pl); if (_bHitV > 0f) Sig(_bArc && !_bStuckOn ? "Bounce" : "BounceLand", _bHitV / Mathf.Sqrt(2f * _bG * BounceJumpHeights * _bH)); } catch (System.Exception e) { Log.LogWarning("[Bounce] " + e); BounceOff(); } return; }   // (never left frozen with the controller off)
            bool jump = false;
            try { jump = KiriInputManager.Instance != null && KiriInputManager.Instance.GetKeyDown(KiriKey.Jump); } catch { jump = Input.GetKeyDown(KeyCode.Space); }
            if (!jump || !InLobbyNow || _dropping) return;
            if (!OnRedBreast(pl, pl.transform.position, out var g, out bool left, out _))
            {
                if (_debug.Value && Physics.Raycast(pl.transform.position + Vector3.up * PlayerHeight(pl) * 0.2f, Vector3.down, out var dh, PlayerHeight(pl) * 0.6f, ~0, QueryTriggerInteraction.Ignore))
                    Log.LogInfo($"[Bounce] jump, not on her breast: under you {dh.collider.name} (giantess {GiantessOfCollider(dh.collider)?.dialogue?.character})");
                return;
            }
            Found("bounce"); Log.LogInfo($"[Bounce] jump off {g.dialogue.character}'s {(left ? "left" : "right")} breast");
            _bounceG = g; _bounceLeft = left;
            float h = PlayerHeight(pl);
            _bH = h; _bG = 12f * h;
            _bPeaked = false; _bLandings = 0; _bGrewLanding = 0; BounceStart(pl, Mathf.Sqrt(2f * _bG * BounceFirstHeights * h));   // a plain hop first
            BounceBloop(1f);
        }

        private static float PlayerHeight(PlayerDriver pl)
        {
            float h = 1.8f;
            try { h = pl.controller.m_CharacterController.height * pl.transform.lossyScale.y; } catch { }
            return h;
        }

        private Vector3 _bOff; private bool _bOffOn;
        private bool BounceChestMid(Giantess g, out Vector3 mid)
        {
            mid = Vector3.zero;
            var o = g?.variation?.currentOutfitVariation;
            if (o == null || o.Breast_L == null || o.Breast_R == null) return false;
            mid = (BreastPos(o.Breast_L) + BreastPos(o.Breast_R)) * 0.5f;
            return true;
        }

        private float _bPunishFrom, _bPunishDur = 20f; private const float BouncePunishMax = 60f;   // squirming makes her time-out longer
        private readonly float[] _bSpam = new float[6]; private int _bSpamI;   // 6 presses within 2 s = spamming
        private float _bHitV;   // how fast you came down on something this frame
        private bool _bPunish, _bCrush; private float _bSquirmSaidAt = -99f; private int _bSquirmN;
        /// <summary>Told twice to stop and you still squirm: she squeezes – your shield pops, then the crunch (as when she eats you), back to the lobby.</summary>
        private bool _bFinal;   // her shield squeeze happened: one more move and it's the end
        /// <summary>Her breasts press in: three stretches, tighter and tighter.</summary>
        private System.Collections.IEnumerator BouncePress(Giantess g)
        {
            BouncePush(g, true, 20f); BouncePush(g, false, 20f);
            for (int i = 0; i < 3; i++)
            {
                try { g.sfxManager?.growthStartAudioSource?.PlayAudioOneshot(); } catch { }
                BounceBloop(1.5f + i); if (_bCrush) Sig("Press", (i + 1) / 3f); StartCamJolt(0.8f + 0.5f * i);
                yield return new WaitForSeconds(0.7f);
            }
        }
        /// <summary>Spamming in her time-out: a squeeze pops your shield – a pause – her final warning, and the time-out goes on.
        /// After that, a single move: squeezed twice, squish… squish, back to the lobby.</summary>
        private System.Collections.IEnumerator BounceCrush(Giantess g)
        {
            _bCrush = true; SigBegin(_bFinal ? "CrushKill" : "CrushWarn");
            try { g.expressionManager.eyeOverride.SetEvent("mad eyes"); g.expressionManager.mouthOverride.SetEvent("mad mouth"); } catch { }
            if (!_bFinal)
            {
                Log.LogInfo("[Fond] RedTwin: you hammered away – her squeeze pops your shield (final warning)");
                yield return BouncePress(g);
                try { PlayerDriver.LocalPlayer?.BreakShield(); } catch { }
                StartCamJolt(2f); SigEnd("CrushWarn");
                yield return new WaitForSeconds(2f);   // a pause…
                try { var dm = DialogueManager.Instance; dm?.InterruptCurrentDialogue(); dm?.AddDialgoue(new DialogueExpressionAndText(CharacterType.RedTwin, DialogueExpression.Angry, "REDTWIN_DIALOGUE_STATUE_WARNING_FIRST_2_2")); } catch { }   // Don't let it happen again or I will crush you
                _bFinal = true; _bPunishFrom = Time.time; _bPunishDur = BouncePunishSeconds;
                _bCrush = false;
                yield break;
            }
            Log.LogInfo("[Fond] RedTwin: you moved after her final warning – crushed");
            for (int n = 0; n < 2; n++)
            {
                yield return BouncePress(g);
                PlayGameSoundPitch(SoundType.PlayerDeathGore, 1.4f, n == 0 ? 0.95f : 0.8f);   // squish… squish
                StartCamJolt(3.5f, true);
                yield return new WaitForSeconds(0.5f);
            }
            _blackout = 1f; SigEnd("CrushKill");   // (the old dark takes over from ours: it stays through the reload)
            yield return SqueezeToLobby(0.3f, 0.3f);
        }
        private static readonly (string key, DialogueExpression e)[] BounceSquirmRed = {
            ("REDTWIN_DIALOGUE_ATTACK_STOMP_CAUGHT_2", DialogueExpression.Angry),        // Stop struggling
            ("REDTWIN_DIALOGUE_ATTACK_STOMP_CAUGHT_1", DialogueExpression.Smug),         // Ooo~ I love it when they squirm~
            ("REDTWIN_DIALOGUE_ATTACK_STOMP_TOOSMALL_2_1", DialogueExpression.Angry) };  // Stop moving! Can't you see I'm trying to…
        /// <summary>You wriggle during her time-out: she notices – and tells you off (not too often).</summary>
        private void BounceSquirmLine(float st)
        {
            if (st < 2f || Time.time - _bSquirmSaidAt < 3.5f || !_talk.Value) return;
            _bSquirmSaidAt = Time.time;
            var l = BounceSquirmRed[_bSquirmN++ % BounceSquirmRed.Length];
            try { var dm = DialogueManager.Instance; dm?.InterruptCurrentDialogue(); dm?.AddDialgoue(new DialogueExpressionAndText(CharacterType.RedTwin, l.e, l.key)); } catch { }
            Log.LogInfo($"[Fond] RedTwin, you squirming in her time-out: {l.key}");
        }
        private const float BouncePunishSeconds = 20f;
        private static readonly (string key, DialogueExpression e)[] BouncePunishRed = { ("REDTWIN_DIALOGUE_STATUE_ATTACK_FIRST_2_2", DialogueExpression.Angry) };   // I'm happy to teach you this lesson
        /// <summary>Not fond of you and you bounce on her: she catches you in between them – a time-out in the dark.</summary>
        private void BouncePunish(Giantess g)
        {
            if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
            m.annoyance = Mathf.Max(m.annoyance, _levelAt[_levelAt.Length - 1] + 0.5f); m.lastPoke = Time.time;   // caught: mad
            try { g.expressionManager.eyeOverride.SetEvent("mad eyes"); g.expressionManager.mouthOverride.SetEvent("mad mouth"); m.showing = true; m.clearAt = Time.time + BouncePunishSeconds + 2f; } catch { }
            try { if (_talk.Value) DialogueManager.Instance?.InterruptCurrentDialogue(); } catch { }
            SayIdle(CharacterType.RedTwin, BouncePunishRed, true);
            _bPunish = true; _bCrush = false; _bFinal = false; _bPunishFrom = Time.time; _bPunishDur = BouncePunishSeconds; for (int i = 0; i < _bSpam.Length; i++) _bSpam[i] = -99f; _bSquirmN = 0; BounceStuckStart(g);
            Log.LogInfo($"[Fond] RedTwin not fond of you (bounce): time-out in between them ({BouncePunishSeconds} s, time scale {Time.timeScale:0.00})");
        }
        /// <summary>The time-out is over: she lets you off (as after the warning gulp) – a frown, and her words.</summary>
        private void BounceMercy(Giantess g)
        {
            if (g == null) return;
            try { g.expressionManager.eyeOverride.SetEvent("frown eyes"); g.expressionManager.mouthOverride.SetEvent("frown mouth"); if (_moods.TryGetValue(g, out var m)) { m.showing = true; m.clearAt = Time.time + 5f; } } catch { }
            var dm = DialogueManager.Instance; if (dm == null || !_talk.Value) return;
            try
            {
                dm.InterruptCurrentDialogue();
                dm.AddDialgoue(new DialogueExpressionAndText(CharacterType.RedTwin, DialogueExpression.Smug, "REDTWIN_DIALOGUE_ATTACK_STOMP_DEATH_6_4"));   // …enough time to think about what they did
                dm.AddDialgoue(new DialogueExpressionAndText(CharacterType.RedTwin, DialogueExpression.Neutral, "REDTWIN_DIALOGUE_ATTACK_ESCAPED_START_2_2"));   // I guess I'll let the punishment slide this time
            }
            catch { }
            Log.LogInfo("[Fond] RedTwin: time-out over – mercy");
        }
        private int _bRude, _bTrapAt = 7;
        /// <summary>Bouncing on her uninvited: each landing she minds it more – frown, then "stop it" (F8 levels 2, 3), a warning line
        /// two landings before she catches you. (Not a chest poke: when she's fond of chest pokes those only make her smug.)</summary>
        private void BounceFrown(Giantess g)
        {
            if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
            // nearly as bad as a poke in the eye: no goodwill soaks it, straight to "stop it", and up from there
            m.goodwill = 0f;
            int lvl = _bRude * 2 < _bTrapAt ? 3 : 4;
            m.annoyance = Mathf.Max(m.annoyance, _levelAt[Mathf.Min(lvl, _levelAt.Length - 1)] + (lvl == 3 ? 0.5f + 0.6f * _bRude : 0.2f));
            if (_bRude == 1) StartCamJolt(1.2f);
            m.lastPoke = Time.time; MarkBusy(g);
            var (eye, mouth) = _bRude == 1 ? ("shock eyes", "frown mouth") : Reactions[lvl];
            try { g.expressionManager.eyeOverride.SetEvent(eye); g.expressionManager.mouthOverride.SetEvent(mouth); m.showing = true; m.clearAt = Time.time + 4f; } catch { }
            if (_bRude == 2) SayIdle(CharacterType.RedTwin, new[] { ("REDTWIN_DIALOGUE_EXPLOSION_WARNING_FIRST_1_1", DialogueExpression.Shocked) }, true);   // What the heck are you doing?!
            if (_bRude == _bTrapAt - 2) { try { if (_talk.Value) DialogueManager.Instance?.InterruptCurrentDialogue(); } catch { } SayIdle(CharacterType.RedTwin, new[] { ("REDTWIN_DIALOGUE_EXPLOSION_WARNING_FIRST_2_2", DialogueExpression.Angry) }, true); }   // Do it again, and see what happens
            Log.LogInfo($"[Fond] RedTwin minds your bouncing: {_bRude}/{_bTrapAt} (level {lvl})");
        }   // landings on her while she isn't fond of you (this bounce run)
        // Like her thighs (CrotchSqueeze): the first time a sharp warning (mad face, a jolt, her warning line, straight to level 3);
        // keep on past a short grace and she acts. A warning is forgotten after 90 s of good behaviour.
        private readonly System.Collections.Generic.Dictionary<Giantess, (int n, float at)> _rude = new System.Collections.Generic.Dictionary<Giantess, (int, float)>();
        private const float RudeGrace = 2.5f, RudeForget = 90f;
        private static readonly (string key, DialogueExpression e)[] RudeWarnRed = {
            ("REDTWIN_DIALOGUE_EXPLOSION_WARNING_FIRST_1_1", DialogueExpression.Shocked), ("REDTWIN_DIALOGUE_EXPLOSION_WARNING_FIRST_2_2", DialogueExpression.Angry),
            ("REDTWIN_DIALOGUE_STATUE_WARNING_FIRST_3_2", DialogueExpression.Angry) };
        private static readonly (string key, DialogueExpression e)[] RudeWarnBlue = {
            ("BLUETWIN_DIALOGUE_STATUE_WARNING_FIRST_1_1", DialogueExpression.Angry), ("BLUETWIN_DIALOGUE_STATUE_WARNING_FIRST_2_2", DialogueExpression.Angry) };
        /// <summary>true = she acts now (warned before, and you kept on after the grace).</summary>
        private bool RudeStrike(Giantess g, string what)
        {
            if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
            float now = Time.time;
            _rude.TryGetValue(g, out var r);
            if (r.n >= 1 && now - r.at > RudeForget) r.n = 0;
            if (r.n >= 1 && now - r.at < RudeGrace) return false;   // (the same nuisance going on: it doesn't count again right away)
            r.n++; r.at = now; _rude[g] = r;
            m.lastPoke = now; MarkBusy(g);
            try { g.expressionManager.eyeOverride.SetEvent("mad eyes"); g.expressionManager.mouthOverride.SetEvent("mad mouth"); m.showing = true; m.clearAt = now + 6f; } catch { }
            var ch = g.dialogue != null ? g.dialogue.character : CharacterType.None;
            if (r.n == 1) { RudeWarn(g, what); return false; }
            m.annoyance = Mathf.Max(m.annoyance, _levelAt[_levelAt.Length - 1] + 1f);   // mad
            r.n = 0; _rude[g] = r;   // (acted: the next time starts with a warning again)
            return true;
        }

        private void RudeWarn(Giantess g, string what)
        {
            if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
            m.lastPoke = Time.time; MarkBusy(g);
            try { g.expressionManager.eyeOverride.SetEvent("mad eyes"); g.expressionManager.mouthOverride.SetEvent("mad mouth"); m.showing = true; m.clearAt = Time.time + 6f; } catch { }
            var ch = g.dialogue != null ? g.dialogue.character : CharacterType.None;
            {
                m.annoyance = Mathf.Max(m.annoyance, _levelAt[Mathf.Min(3, _levelAt.Length - 1)] + 0.5f);   // a sharp warning: straight to level 3
                StartCamJolt(1.6f); PlayGameSoundPitch(SoundType.GiantessStepInteractionLvl1, 1f, 0.8f);
                try { if (_talk.Value) DialogueManager.Instance?.InterruptCurrentDialogue(); } catch { }
                SayIdle(ch, ch == CharacterType.BlueTwin ? RudeWarnBlue : RudeWarnRed, true);
                Log.LogInfo($"[Fond] {ch} not fond of you ({what}): warning");
            }
        }
        private bool Fond(Giantess g) => g != null && _moods.TryGetValue(g, out var m) && FaceWelcome(g, m) && LevelOf(m.annoyance) < 2;

        /// <summary>She's had enough: a flick sends you flying (the game's knock-back, as when you're tiny), mad face, a comment.</summary>
        private void FlickAway(Giantess g, string why)
        {
            var pl = PlayerDriver.LocalPlayer;
            if (_bArc) BounceOff();
            if (pl == null || g == null) return;
            try { g.expressionManager.eyeOverride.SetEvent("mad eyes"); g.expressionManager.mouthOverride.SetEvent("mad mouth"); } catch { }
            try
            {
                Vector3 toHer = g.transform.position - pl.transform.position; toHer.y = 0f;
                if (toHer.sqrMagnitude < 1e-4f) toHer = pl.transform.forward;
                _solidOffUntil = Time.time + 1.5f;   // nothing of her catches you on the way out
                PlayTouch(SlapKey, _slapSound.Value);
                try { pl.shieldAnimator.Flash(1f); } catch { }
                pl.SendFlyingStun(toHer.normalized, pl.controller.m_Jumping, 1f, Mathf.Max(1f, _launchUp.Value), pierceShrunkImmunity: true);
                StartCoroutine(FlyingComment(g.dialogue != null ? g.dialogue.character : CharacterType.None));
                Log.LogInfo($"[Fond] {g.dialogue?.character} not fond of you ({why}): flicked away");
            }
            catch (System.Exception e) { Log.LogWarning("[Fond] flick: " + e.Message); }
        }

        private void BounceStart(PlayerDriver pl, float vUp)
        {
            _bStop = false;
            if (!_bArc) _bRude = 0;
            _bOffOn = BounceChestMid(_bounceG, out var m0); if (_bOffOn) { _bOff = pl.transform.position - m0; _bOff.y = 0f; }
            _bArc = true; _bArcAt = Time.time; _bVel = Vector3.up * vUp;
            try { pl.controller.m_CharacterController.enabled = false; } catch { }   // our arc: nothing in between
            _bounceBusyUntil = Time.time + 2.5f;
        }

        private void BounceArc(PlayerDriver pl)
        {
            if (!InLobbyNow || _dropping) { BounceOff(); return; }
            float dt = Mathf.Min(Time.deltaTime, 0.1f);   // (a hitch – e.g. while she grows – no longer slows your fall)
            if (BounceStuck)
            {
                _bounceBusyUntil = Time.time + 2.5f;
                if (BounceCleavage(_bounceG, pl, out var at)) pl.transform.position = Vector3.Lerp(pl.transform.position, at, 1f - Mathf.Exp(-14f * dt));
                ZeroFall(pl);
                float st = Time.time - _bStuckAt;
                StrugglePromptShown = st > 2f && !_bPunish;   // (the hint after a moment in the dark; a punishment you just sit out)
                // you wriggle (E): her breasts bloop around you; enough of it and you pop out
                if (_bPunish) { if (BounceStruggleKey() && !_bCrush) { BounceBloop(0.8f); _bPunishDur = Mathf.Min(BouncePunishMax, _bPunishDur + (BouncePunishMax - BouncePunishSeconds) / 3f);   // each squirm: longer (3 of them: the full minute)
                        int k = 0; _bSpam[_bSpamI++ % _bSpam.Length] = Time.time; foreach (var tt in _bSpam) if (Time.time - tt < 2f) k++;
                        if (_bFinal || k >= _bSpam.Length) StartCoroutine(BounceCrush(_bounceG)); else BounceSquirmLine(st); }   /* hammering away at her: she squeezes */ }   // (wriggling changes nothing: she holds you till she's done – and tells you so)
                else if (BounceStruggleKey())
                {
                    _bStruggles++; _bStruggleAt = Time.time;
                    BounceBloop(1f + 0.15f * _bStruggles);   // (only the sound: in the dark you can't see them)
                    if (!_bStuckSaid && _bStruggles >= _bNeed) { _bStuckSaid = true; _bNoticedAt = Time.time; BounceStuckRemark(); }   // now they notice you (muffled, from outside)
                    Log.LogInfo($"[Bounce] struggle {_bStruggles} (noticed at {_bNeed})");
                }
                // keep still and they don't even notice you're gone: after a while they start looking for you
                if (!_bPunish && !_bStuckSaid && Time.time - _bAskAt > _bAskGap) { _bAskAt = Time.time; _bAskGap = 20f; BounceWhereAreYou(); }
                if (st > BounceStuckHush && _listenW <= 0f && !_nestHeartOn)   // after the pause: her heartbeat all around you
                { ListenHeart(_bounceG, Mathf.Clamp01((st - BounceStuckHush) / 0.4f), 0f, 18f, NestHeartBone(_bounceG)); _bHeartOn = true; }
                if (_bPunish ? Time.time - _bPunishFrom > _bPunishDur && !_bCrush : (_bStuckSaid && Time.time - _bNoticedAt > 1.5f) || st > 180f)   // noticed: she lets you out a moment later   // (180 s: a safety net)
                {   // pop! out and up
                    Log.LogInfo($"[Bounce] popped out after {Time.time - _bStuckAt:0.0} s (heartbeat {(_bHeartOn ? "on" : $"off: listen {_listenW:0.00}, nest {_nestHeartOn}")})");
                    _bStuckOn = false; StuckInside = false; StuckLookLock(false); _bStuckEnd = Time.time; if (_bPunish) BounceMercy(_bounceG); else BounceStuckRemark(true);   // (the next one at least 40 s after this one is over)
                    if (_bHeartOn) { _bHeartOn = false; if (_listenW <= 0f && !_nestHeartOn) ListenHeartOff(); }
                    _bVel = Vector3.up * Mathf.Sqrt(2f * _bG * BounceJumpHeights * _bH) * 0.8f;
                    if (BounceChestTop(_bounceG, out var top)) pl.transform.position = top;   // out on top of them (not on through, into her lap)
                    _bOffOn = BounceChestMid(_bounceG, out var m2); if (_bOffOn) { _bOff = pl.transform.position - m2; _bOff.y = 0f; }
                    if (_bPunish) { _bPunish = false; BounceBloop(1.2f); BounceOff(); return; }   // mercy: set down on top of them – no more bouncing
                    BounceSpring(1f); BounceBloop(2f);
                }
                return;
            }
            if (BounceCrouch()) _bStop = true;   // (a tap is enough)
            Vector3 p = pl.transform.position;
            _bVel.y -= _bG * dt;
            Vector3 next = p + _bVel * dt;
            _bounceBusyUntil = Time.time + 2.5f;
            if (_bVel.y < 0f)
            {
                // coming down: is there something under you within this step?
                float probe = _bH * (BounceGrowing(_bounceG) ? 2.5f : 0.6f);   // (growing, her chest rises toward you fast: look from higher up, or you'd slip through it)
                // her chest, looked for from high above (growing it swells past you: a ray from near you would start inside it)
                bool chestHit = BounceChestUnder(_bounceG, next, out var ch) && next.y <= ch.point.y + 0.01f;
                RaycastHit hit = ch;
                if (chestHit || BounceGround(pl, p + Vector3.up * probe, probe + (p.y - next.y) + 0.01f, out hit))
                {
                    pl.transform.position = hit.point;
                    float fall = -_bVel.y; _bHitV = fall;
                    if (OnRedBreast(pl, hit.point + Vector3.up * 0.01f, out var g, out bool left, out _))
                    {
                        _bounceG = g; _bounceLeft = left;
                        if (_bStop)   // you stop: she catches you softly, and doesn't hold this landing against you
                        {
                            BounceBloop(0.8f);
                            Log.LogInfo("[Bounce] crouched: stopped");
                            BounceOff();
                            return;
                        }
                        if (!Fond(g))   // nothing nice built up between you: she lets you bounce a little, frowning… then catches you
                        {
                            _bRude++;
                            _rude.TryGetValue(g, out var rr);
                            if (rr.n >= 1 && Time.time - rr.at > RudeForget) rr.n = 0;
                            if (rr.n >= 1) { _rude[g] = (0, Time.time); FlickAway(g, "bounce"); return; }   // she had you in a time-out already: now a flick
                            if (_bRude == 1) _bTrapAt = Random.Range(6, 10);
                            BounceFrown(g);   // she eyes you badly – more and more (the shared mood, F8)
                            if (_bRude >= _bTrapAt) { _rude[g] = (1, Time.time); BouncePunish(g); return; }   // all of a sudden: bloop – caught in between them
                        }
                        _bOffOn = BounceChestMid(g, out var m1); if (_bOffOn) { _bOff = hit.point - m1; _bOff.y = 0f; }
                        float top0 = Mathf.Sqrt(2f * _bG * BounceJumpHeights * _bH);
                        BounceBloop(0.5f + 3f * Mathf.Clamp01(fall / top0));   // the harder you come down, the more they swing
                        BounceFlush(g, hit.point, Mathf.Clamp01(fall / top0));
                        // a trampoline: each bounce higher (she gives more and more), up to the top – then dying down
                        float top = Mathf.Sqrt(2f * _bG * BounceJumpHeights * _bH);
                        float up;
                        if (!_bPeaked) { up = fall * Mathf.Sqrt(BounceGrow); if (up >= top) { up = top; _bPeaked = true; if (_bRude == 0) BounceTalk(BouncePeakRed); BounceSpring(1f); } }   // the top: the jump pad's sound, once
                        else up = top;   // at the top it goes on forever – crouch (Ctrl) to stop
                        // like her pendant's magic: a stage at the 12th bounce, then again after 12+ more bounces and 15+ s (3 in all; she shrinks back later)
                        if (_bRude == 0 && _bPeaked && Time.time - _bStuckEnd > 40f && !BounceGrowing(g) && Random.value < 0.2f) { BounceStuckStart(g); return; }   // in between them!
                        if (_bRude == 0) { _bLandings++; } if (_bRude == 0 && _bLandings - _bGrewLanding >= BounceGrowBounces && Time.time - _bGrewAt > BounceGrowGap && !BounceStuck && !(_amuletGrow.TryGetValue(g, out var ag) && ag.stage >= 3 && ag.shrinkT < 0f)) { _bGrewAt = Time.time; _bGrewLanding = _bLandings; AmuletBounceFire(g); }
                        else if (_bRude == 0 && !(_amuletGrow.TryGetValue(g, out var ag2) && ag2.stage >= 3 && ag2.shrinkT < 0f)) AmuletBounceCharge(g, (float)(_bLandings - _bGrewLanding) / BounceGrowBounces);   // (at her top size: nothing more – no repeated growth lines)
                        if (up > 2.5f * _bH) { _bVel = Vector3.up * up; _bArcAt = Time.time; return; }   // (the 8 s safety counts per bounce)   // and up again
                    }
                    else if (_bRude == 0 && (_bPeaked || fall > 0.6f * Mathf.Sqrt(2f * _bG * BounceJumpHeights * _bH))) BounceTalk(BounceFlyRed);   // flew off her: she laughs
                    BounceOff();   // landed (or too slow to bounce): the game's own walking again
                    return;
                }
            }
            if (_bOffOn && BounceChestMid(_bounceG, out var m)) { next.x = m.x + _bOff.x; next.z = m.z + _bOff.z; }   // over her chest as it moves (growing)
            pl.transform.position = next;
            ZeroFall(pl);
            if (Time.time - _bArcAt > 8f) BounceOff();   // (never stuck in the air)
        }

        /// <summary>The shrink house jump pad's sound as she throws you up (once it has been heard there; else nothing).</summary>
        private AudioSource _springAudio;
        private bool _padLookedUp;
        private void BounceSpring(float k)
        {
            if (!_clips.TryGetValue(JumpPadKey, out var l) || l.Count == 0)
            {
                if (!_padLookedUp) { _padLookedUp = true; foreach (var pad in Resources.FindObjectsOfTypeAll<PlayerJumpPad>()) { CaptureJumpPad(pad); break; } }
                if (!_clips.TryGetValue(JumpPadKey, out l) || l.Count == 0) return;
            }
            if (_springAudio == null) { _springAudio = gameObject.AddComponent<AudioSource>(); _springAudio.playOnAwake = false; _springAudio.spatialBlend = 0f; }
            _springAudio.pitch = Random.Range(0.95f, 1.05f) * Mathf.Lerp(1.15f, 0.9f, k);   // the big ones a bit deeper
            _springAudio.PlayOneShot(l[Random.Range(0, l.Count)], _touchVolume.Value * Mathf.Lerp(0.35f, 0.8f, k));
        }

        // ---- her breasts grow a little with each growth spurt from bouncing (like Akipo's swell): 8% a stage
        private Transform _rsL, _rsR; private Vector3 _rsL0, _rsR0, _rsLp, _rsRp; private bool _rsApplied; private float _rsNow;
        private void ApplyRedSwell()
        {
            _rsApplied = false;
            var g = _bounceG;
            float want = 0f;
            if (g != null && _amuletGrow.TryGetValue(g, out var st))
                want = 0.08f * Mathf.Log(Mathf.Max(1f, g.scale / st.baseScale), AmuletGrowStep);   // follows her size steps (and back as she shrinks)
            float was = _rsNow;
            _rsNow = Mathf.MoveTowards(_rsNow, want, Time.deltaTime * 0.04f);
            if (Mathf.Abs(_rsNow - want) < 1e-4f && Mathf.Abs(was - want) >= 1e-4f) Log.LogInfo($"[Bounce] her breasts now +{_rsNow:P0}");
            if (_rsNow <= 0f || g == null) return;
            try
            {
                var o = g.variation?.currentOutfitVariation; if (o == null) return;
                _rsL = BreastRoot(o.Breast_L); _rsR = BreastRoot(o.Breast_R);
                if (_rsL == null || _rsR == null) return;
                float k = 1f + _rsNow;
                _rsL0 = _rsL.localScale; _rsR0 = _rsR.localScale; _rsLp = _rsL.localPosition; _rsRp = _rsR.localPosition;
                _rsL.localScale = _rsL0 * k; _rsR.localScale = _rsR0 * k;
                var push = (_rsL.position - _rsR.position) * (0.5f * (k - 1f) * SwellApart);
                _rsL.position += push; _rsR.position -= push;
                _rsApplied = true;
            }
            catch { }
        }
        private void RestoreRedSwell()
        {
            if (!_rsApplied) return;
            _rsApplied = false;
            try { if (_rsL != null) { _rsL.localScale = _rsL0; _rsL.localPosition = _rsLp; } if (_rsR != null) { _rsR.localScale = _rsR0; _rsR.localPosition = _rsRp; } } catch { }
        }

        /// <summary>The first thing under you that you can land on: her head, hair, hat… are passed through (they caught
        /// you mid-air) – on her, only her chest counts.</summary>
        private readonly RaycastHit[] _bHits = new RaycastHit[16];
        private bool BounceGround(PlayerDriver pl, Vector3 from, float dist, out RaycastHit best)
        {
            best = default;
            int n = Physics.RaycastNonAlloc(from, Vector3.down, _bHits, dist, ~0, QueryTriggerInteraction.Ignore);
            float bd = float.MaxValue; bool any = false;
            for (int i = 0; i < n; i++)
            {
                var h = _bHits[i];
                if (h.distance >= bd || h.collider == null || h.collider.GetComponentInParent<PlayerDriver>() != null) continue;
                var gg = GiantessOfCollider(h.collider);
                if (gg != null && !OnRedBreast(pl, h.point + Vector3.up * 0.01f, out _, out _, out _)) continue;   // her, but not her chest
                best = h; bd = h.distance; any = true;
            }
            return any;
        }

        // ---- now and then (at the top of the bouncing) you drop right in between them: stuck, dark – then she pops you out
        private float _bStuckAt = -99f, _bStuckLast = -99f, _bStuckEnd = -99f;
        private bool _bStuckSaid;
        /// <summary>Stuck between her breasts: her sister (if here) gasps from outside, else Red laughs at you.</summary>
        private void BounceStuckRemark(bool free = false)
        {
            if (!_talk.Value) return;
            var dm = DialogueManager.Instance; if (dm == null) return;
            bool blue = System.Linq.Enumerable.Any(AllGiantesses(), x => x != null && x.dialogue != null && x.dialogue.character == CharacterType.BlueTwin);
            if (!free && !blue) return;   // (noticed: only her sister gasps; Red speaks once you're out)
            var l = !free
                ? (CharacterType.BlueTwin, DialogueExpression.Shocked, "BLUETWIN_DIALOGUE_IDLE_EXPLOSION_3_1")   // Oh my gosh…
                : (CharacterType.RedTwin, DialogueExpression.Laugh, "REDTWIN_DIALOGUE_HOUSE_ATTACK_DOOR_1_1");   // you're free
            try { dm.AddDialgoue(new DialogueExpressionAndText(l.Item1, l.Item2, l.Item3)); } catch { }
            Log.LogInfo($"[Bounce] stuck remark: {l.Item3}");
        }
        internal static bool StuckInside, StrugglePromptShown;
        // stuck in the dark: the mouse doesn't turn you (its own slot – the kiss has its own lock)
        private float _stuckSens = -1f; private PlayerDriver _stuckSensPl;
        private void StuckLookLock(bool on)
        {
            var pl = PlayerDriver.LocalPlayer;
            if (on) { if (pl != null && _stuckSens < 0f) { _stuckSensPl = pl; _stuckSens = pl.sensitivityMultiplier; pl.sensitivityMultiplier = 0f; } }
            else { if (_stuckSensPl != null && _stuckSens >= 0f) _stuckSensPl.sensitivityMultiplier = _stuckSens; _stuckSens = -1f; _stuckSensPl = null; }
        }
        private void OnDestroy() { try { StuckInside = false; StuckLookLock(false); if (_muffled) MuffledInside = false; BounceOff(); } catch { } }
        private bool _bStuckOn; private int _bStruggles, _bAskN; private float _bStruggleAt, _bAskAt, _bAskGap = 10f;
        private int _bNeed = 10; private float _bNoticedAt;
        private static bool BounceStruggleKey()
        {
            try { if (KiriInputManager.Instance != null) return KiriInputManager.Instance.GetKeyDown(KiriKey.Jump); } catch { }
            return Input.GetKeyDown(KeyCode.Space);
        }
        /// <summary>You keep still in there: they wonder where you went (the first time after 10 s, then every 20 s).</summary>
        private void BounceWhereAreYou()
        {
            if (!_talk.Value) return;
            var dm = DialogueManager.Instance; if (dm == null) return;
            bool blue = System.Linq.Enumerable.Any(AllGiantesses(), x => x != null && x.dialogue != null && x.dialogue.character == CharacterType.BlueTwin);
            var l = (_bAskN++ % 2 == 1 && blue)
                ? (CharacterType.BlueTwin, DialogueExpression.Neutral, "BLUETWIN_DIALOGUE_HOUSE_ARRIVE_2_1")   // Little thing? Where did you run off to?
                : (CharacterType.RedTwin, DialogueExpression.Neutral, "REDTWIN_DIALOGUE_TITLE_RANDOM_17_1");   // Do you know where our pet tiny is?
            try { dm.InterruptCurrentDialogue(); dm.AddDialgoue(new DialogueExpressionAndText(l.Item1, l.Item2, l.Item3)); } catch { }   // (not queued behind something else: it'd come too late, or not at all)
            Log.LogInfo($"[Bounce] where are you: {l.Item3}");
        }
        private const float BounceStuckHush = 0.9f;   // dark and still a moment first; then her heart
        private bool _bHeartOn; private float _bDarkLogAt;
        private static bool _muffled; private static int _muffledFrame = -99;
        /// <summary>Inside her (stuck / nest / mouth). Only counts while refreshed every frame: if our update stops, it ends by itself.</summary>
        internal static bool MuffledInside { get => _muffled && Time.frameCount - _muffledFrame <= 2; set { if (value != _muffled) System.AppDomain.CurrentDomain.SetData("LF.MuffleInside", value); if (value) System.AppDomain.CurrentDomain.SetData("LF.MuffleInsideAt", Time.time); _muffled = value; _muffledFrame = Time.frameCount; } }   // (the time stamp: readers can tell a stale flag)
        private bool BounceStuck => _bStuckOn;
        private bool BounceCleavage(Giantess g, PlayerDriver pl, out Vector3 at)
        {
            at = Vector3.zero;
            var o = g?.variation?.currentOutfitVariation;
            if (o == null || o.Breast_L == null || o.Breast_R == null) return false;
            Vector3 l = BreastPos(o.Breast_L), r = BreastPos(o.Breast_R);
            float sep = Vector3.Distance(l, r);
            var cam = Camera.main;
            Vector3 eyeOff = cam != null ? cam.transform.position - pl.transform.position : Vector3.up * _bH * 0.9f;
            at = (l + r) * 0.5f + g.transform.forward * sep * 0.45f - Vector3.up * sep * 0.15f - eyeOff;   // your eye in between them
            return true;
        }
        /// <summary>The top of her chest above the cleavage: straight down onto her "Breast Collider".</summary>
        private bool BounceChestTop(Giantess g, out Vector3 at)
        {
            at = Vector3.zero;
            if (!BounceChestMid(g, out var mid)) return false;
            var o = g.variation.currentOutfitVariation;
            float sep = Vector3.Distance(BreastPos(o.Breast_L), BreastPos(o.Breast_R));
            Vector3 from = mid + g.transform.forward * sep * 0.35f + Vector3.up * sep * 3f;
            int n = Physics.RaycastNonAlloc(from, Vector3.down, _bHits, sep * 6f, ~0, QueryTriggerInteraction.Ignore);
            float bd = float.MaxValue;
            for (int i = 0; i < n; i++)
                if (_bHits[i].collider != null && _bHits[i].collider.name == "Breast Collider" && _bHits[i].distance < bd) { bd = _bHits[i].distance; at = _bHits[i].point; }
            return bd < float.MaxValue;
        }

        /// <summary>Her "Breast Collider" straight under (or around) this spot, from well above her chest.</summary>
        private bool BounceChestUnder(Giantess g, Vector3 at, out RaycastHit best)
        {
            best = default;
            if (!BounceChestMid(g, out var mid)) return false;
            var o = g.variation.currentOutfitVariation;
            float sep = Vector3.Distance(BreastPos(o.Breast_L), BreastPos(o.Breast_R));
            Vector3 from = new Vector3(at.x, Mathf.Max(at.y, mid.y) + sep * 4f, at.z);
            int n = Physics.RaycastNonAlloc(from, Vector3.down, _bHits, (from.y - at.y) + sep * 4f, ~0, QueryTriggerInteraction.Ignore);
            float bd = float.MaxValue;
            for (int i = 0; i < n; i++)
                if (_bHits[i].collider != null && _bHits[i].collider.name == "Breast Collider" && GiantessOfCollider(_bHits[i].collider) == g && _bHits[i].distance < bd) { bd = _bHits[i].distance; best = _bHits[i]; }
            return bd < float.MaxValue;
        }

        private void BounceStuckStart(Giantess g)
        {
            _bStuckAt = _bStuckLast = Time.time; _bStuckSaid = false; _bStuckOn = true; StuckInside = true; StrugglePromptShown = false; StuckLookLock(true); _bStruggles = 0; _bNeed = UnityEngine.Random.Range(5, 16); _bStruggleAt = _bAskAt = Time.time; _bAskGap = 10f; _bAskN = 0;
            PlayTouch(BoobKey, _boobSound.Value);
            try { g.sfxManager?.growthStartAudioSource?.PlayAudioOneshot(); } catch { }   // the stretching sound, as when you sink into the nest
            BouncePush(g, true, 15f); BouncePush(g, false, 15f);
            Found("stuck"); Log.LogInfo("[Bounce] stuck in between them");
        }

        /// <summary>Stuck: her breasts close in from both lower corners, the view goes dark at once.</summary>
        private void DrawBounceStuck()
        {
            float t = Time.time - _bStuckLast, after = Time.time - _bStuckEnd;
            if (t < 0f || (!_bStuckOn && (after > 0.35f || _bStuckEnd < _bStuckLast))) return;
            float a = _bStuckOn ? Mathf.Clamp01(t / 0.12f) : 1f - after / 0.35f;   // sudden in; it lifts only once you're out
            if (_debug.Value && Time.time >= _bDarkLogAt) { _bDarkLogAt = Time.time + 1f; Log.LogInfo($"[Bounce] dark {a:0.00} at {t:0.0} s"); }
            _nestBlob ??= NestBlob();
            var old = GUI.color;
            float size = Screen.height * 2.6f;
            GUI.color = new Color(0.10f, 0.05f, 0.045f, a);
            ODraw(new Rect(-size * 0.5f, Screen.height - size * 0.5f, size, size), _nestBlob);
            ODraw(new Rect(Screen.width - size * 0.5f, Screen.height - size * 0.5f, size, size), _nestBlob);
            GUI.color = new Color(0f, 0f, 0f, a);   // fully dark: from in there you'd see her model from inside
            ODraw(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = old;
        }

        private static bool BounceCrouch()
        {
            try { if (KiriInputManager.Instance != null) return KiriInputManager.Instance.GetKey(KiriKey.Crouch); } catch { }
            return Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
        }

        /// <summary>Where you landed: a flush on her skin (the same marks as your hands leave), bigger the harder you came down.
        /// Picked on her real skin straight down from you (her chest collider is only roughly her shape).</summary>
        private void BounceFlush(Giantess g, Vector3 at, float k)
        {
            try
            {
                var veto = MeshPick.Allow; MeshPick.Allow = null;   // (grown by the pendant her body is "hands off" for touches – not for this)
                bool ok; MeshPick.Hit h;
                try { ok = MeshPick.Pick(g, new Ray(at + Vector3.up * _bH * 2f, Vector3.down), out h); } finally { MeshPick.Allow = veto; }
                if (!ok) return;
                ImpactMark(g, h.point, h.normal, 0.5f + 0.5f * k, false, 1.5f + 1f * k, true);   // (on her top too: you bounce on her clothes mostly)
            }
            catch (System.Exception e) { LogOnceErr("BounceFlush", e); }
        }

        private void BounceBloop(float power)
        {
            if (Time.time < _bounceNextAt || _bounceG == null) return;
            _bounceNextAt = Time.time + 0.15f; if (_bStuckOn && !_bCrush) Sig("Wriggle", power / 2f);
            PlayTouch(BoobKey, _boobSound.Value);
            var cam = Camera.main;
            if (cam == null) return;
            BouncePush(_bounceG, _bounceLeft, 6f * power);
            BouncePush(_bounceG, !_bounceLeft, 3f * power);   // the other one sways along
        }

        /// <summary>A shove down through her breast's cloth – stronger than a poke's jiggle (no cap at 10).</summary>
        private void BouncePush(Giantess g, bool herLeft, float power)
        {
            var o = g?.variation?.currentOutfitVariation;
            if (o == null || _jiggleForce.Value <= 0f) return;
            var cloth = herLeft ? o.Breast_L : o.Breast_R;
            if (cloth == null || !cloth.isActiveAndEnabled) return;
            cloth.AddForce(Vector3.down, _jiggleForce.Value * Mathf.Clamp(power, 1f, 25f) * PlayerSizeFactor());
        }

        /// <summary>While you bounce on her: chest out, proud (her pride pose, held on for this).</summary>
        private void BouncePride(Giantess g)
        {
            if (_life.TryGetValue(g, out var L)) L.prideBounceUntil = Time.time + 0.2f;
        }

        private void BounceOff()
        {
            _bStop = false;
            if (_bHeartOn) { _bHeartOn = false; if (_listenW <= 0f && !_nestHeartOn) ListenHeartOff(); }
            _bPunish = false; _bCrush = false; _bFinal = false; if (_bStuckOn) { _bStuckOn = false; StuckInside = false; StuckLookLock(false); _bStuckEnd = Time.time; }   // (never left in the dark)
            if (!_bArc) return;
            _bArc = false;
            var pl = PlayerDriver.LocalPlayer;
            if (pl != null) { try { pl.controller.m_CharacterController.enabled = true; } catch { } ZeroFall(pl); }
        }

        /// <summary>Whose collider: hers by hierarchy, or one of our solid-body capsules (kept outside her).</summary>
        private Giantess GiantessOfCollider(Collider c)
        {
            if (c == null) return null;
            var g = c.GetComponentInParent<Giantess>();
            if (g != null) return g;
            foreach (var kv in _solid) if (kv.Value == c) return kv.Key.Item1;
            return null;
        }

        /// <summary>Right under this point: Red, near one of her breasts.</summary>
        private bool OnRedBreast(PlayerDriver pl, Vector3 at, out Giantess g, out bool herLeft, out Vector3 point)
        {
            g = null; herLeft = true; point = at;
            float h = PlayerHeight(pl);
            if (!Physics.Raycast(at + Vector3.up * h * 0.2f, Vector3.down, out var hit, h * 0.6f, ~0, QueryTriggerInteraction.Ignore)) return false;
            var gg = GiantessOfCollider(hit.collider);
            if (gg == null || gg.dialogue == null || gg.dialogue.character != CharacterType.RedTwin) return false;
            if (hit.collider.name == "Breast Collider")   // the game's own collider across her chest
            {
                g = gg; point = hit.point;
                herLeft = Vector3.Dot(hit.point - hit.collider.bounds.center, gg.transform.right) < 0f;
                return true;
            }
            var o = gg.variation?.currentOutfitVariation;
            if (o == null || o.Breast_L == null || o.Breast_R == null) return false;
            Vector3 l = BreastPos(o.Breast_L), r = BreastPos(o.Breast_R);
            float sep = Vector3.Distance(l, r);
            if (sep < 1e-4f) return false;
            float dl = Vector3.Distance(hit.point, l), dr = Vector3.Distance(hit.point, r);
            if (Mathf.Min(dl, dr) > sep * 1.3f) return false;
            g = gg; herLeft = dl < dr; point = hit.point;
            return true;
        }
    }
}
