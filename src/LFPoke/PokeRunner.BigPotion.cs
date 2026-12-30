using System.Collections;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>
    /// A barrel with a bottle in it (PokeRunner.Brew.cs) and what it does to Akipo at her usual size; the same colour, the same kind of effect as on small Akipo. Growing: by the stone's way, for a minute and a half. Shrinking: twice small Akipo's size (a barrel is a lot, but so is she), as long.
    /// In love: endless patience, nothing you do annoys her, and she takes you up (PokeRunner.BigLove.cs). Ticklish: every touch makes her laugh. Sleepy, hiccups, glow, rainbow, brisk (she follows you about), and sneezes, one after another, that blow you and the houses before her away.
    /// </summary>
    public partial class PokeRunner
    {
        private Giantess _bdG; private Potion _bdKind, _bdMore; private int _bdMuch = 1, _bdMoreMuch;   // (how many bottles of each were in it)
        private float _bdAt, _bdGiveUp, _bdTickle, _bdGlow, _bdRain, _bdLove, _bdSleepy, _bdBrisk, _bdHic, _bdGrow, _bdNext, _bdHicNext, _bdHeart, _bdLaughAt = -9f, _bdLaughSay, _bdSpark, _bdFaceTill, _bdGlowK, _bdGlowT, _bdNoAt = -1f, _bdHicAt = -1f, _bdSnAt = -1f, _bdRocket, _bdNod;
        private bool _bdTall, _bdFace, _bdFollow, _bdBlown, _bdUp; private System.Action _dBigPose; private ParticleSystem _bdPs; private const float BdSeconds = 90f, BdYawn = 11f;   // (BdYawn: how long one yawn takes; the pause counts from its end, or she would yawn without a break and never lie down)

        internal bool BdLoves(Giantess g) => !(_bdG is null) && g != null && _bdG == g && Time.time < _bdLove;
        private static (string, DialogueExpression)[] BdL(params (string, DialogueExpression)[] l) { for (int i = 0; i < l.Length; i++) l[i].Item1 = "AKIPO_DIALOGUE_" + l[i].Item1; return l; }

        /// <summary>Does she take this one? What she has learnt of the bottles counts here too.</summary>
        private bool BdTakes(Giantess g, Potion k)
        {
            _knLine = null; _knYours = false; if (k == Potion.None) return true; float now = Time.time; if (now < _knNoAt) return false; _bdG = g; _knGiven.RemoveAll(t => now - t > KnMinutes);
            void No((string, DialogueExpression)[] lines, string why) { _knNoAt = now + 2.5f; _bdNoAt = now; BdFace(ExpressionEnum.Serious, ExpressionEnum.MouthI, 2.5f); if (lines != null) SayIdle(CharacterType.Akipo, lines, true); Log.LogInfo("[Brew] no, thank you: " + why); }
            if (_bdKind != Potion.None || KnCool || _itOn) { No(null, "one after the other"); return false; }
            if (now - _knAskAt > KnPlead || _knAsk != k) _knAsks = 0; _knAsk = k; _knAskAt = now; _knAsks++;
            if (_knGiven.Count >= KnMost && !KnLoves(k)) { No(KnMuch, "too many"); return false; }
            if (KnDislikes(k) && !BdLoves(g))
            {
                float fond = 0.5f * AffectionOf(CharacterType.Akipo) - 0.35f * MoodLevel(g), need = 0.4f - 0.2f * KnLikes(k);
                if (fond < need) { if (_knAsks < 3) { No(KnNo(k), $"{k}, offer {_knAsks}; fond {fond:0.00}, needs {need:0.00}"); return false; } _knLine = One("AKIPO_DIALOGUE_GROW_END_36_1", DialogueExpression.Smile); }   // Okay, this has to be the last time
            }
            if (KnKnows(k) && _knLine == null) _knLine = KnYes(k);
            _knAsks = 0; _knYours = true; return true;
        }

        /// <summary>It is down: in a moment it works.</summary>
        private void BdDrunk(Giantess g, Potion k)
        {
            if (g == null) return; if (k == Potion.Itch) { _knNext = Time.time + KnRest; _knYours = false; } else { KnDrunk(k); k = PotionTaken(k); _much[(int)k] = _bdMuch; if (_bdMore != Potion.None) { _bdMore = MixTaken(_bdMore, k); _much[(int)_bdMore] = _bdMoreMuch; if (k == Potion.Shrink && _stoneOn.Value) { _blCarry = _bdMore; _blCarryMuch = _bdMoreMuch; _blCarryTill = Time.time + 120f; _blCarrySmall = false; _bdMore = Potion.None; } else { var last = k; k = _bdMore; _bdMore = last; } } }   // (the growing one last; shrinking: the other one works once she is small)
            _pmMany = false; _bdG = g; _bdKind = k; _bdAt = Time.time + 3f; _bdGiveUp = Time.time + 60f; StartCoroutine(PotionChime(g)); Log.LogInfo($"[Brew] she has drunk it: {k}");
        }

        private void BdReset(string why)
        {
            _itStop = _itOn; BlReset(); var g = _bdG; if (g is null) return; Log.LogInfo("[Brew] over: " + why); if (_bdFollow && _followG == g) _followG = null; _bdFollow = _bdUp = false; BdFaceOff(); if (_bdGlowK > 0f && g != null) { _bdGlowK = 0f; BdGlowShow(g, 0f); }
            if (TinyG is null) { _poRain = 0f; HairBack(); } _bdKind = _bdMore = Potion.None; _bdTickle = _bdGlow = _bdRain = _bdLove = _bdSleepy = _bdBrisk = _bdHic = _bdGrow = 0f; _bdHicAt = _bdSnAt = _bdNoAt = -1f; if (_bdPs != null) Destroy(_bdPs.gameObject); _bdPs = null; _bdG = null;
        }

        /// <summary>Update.</summary>
        private void BdTick()
        {
            if (_bdG is null) return; var g = _bdG; float now = Time.time; if (g == null || g.animator == null) { BdReset("she is gone"); return; } if (!(TinyG is null)) { BdReset("she is small"); return; }
            if (_bdFace && now > _bdFaceTill) BdFaceOff();
            if (_bdKind != Potion.None && now >= _bdAt)
            {
                if (now > _bdGiveUp) { Log.LogInfo("[Brew] never got the chance: " + _bdKind); _bdKind = Potion.None; }
                else if (!Fidgeting(g) && (_baG is null) && (CanAnimate(g) || Walking(g) && _bdKind != Potion.Grow && _bdKind != Potion.Shrink && _bdKind != Potion.Sneeze && _bdKind != Potion.Sleepy && _bdKind != Potion.Itch || StoneGrows(g) && IsGrown(g) && !IsGrowing(g) && _trG is null && _bdKind != Potion.Grow && _bdKind != Potion.Shrink && _bdKind != Potion.Itch)) { var k = _bdKind; _bdKind = Potion.None; BdWorks(g, k); if (_bdMore != Potion.None) { _bdKind = _bdMore; _bdMore = Potion.None; _bdAt = now + 2f; _bdGiveUp = now + 60f; } }
            }
            bool talk = DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress, calm = !GpOn && !talk && _baG is null; float u = HipUnit(g); var pl = PlayerDriver.LocalPlayer; var head = g.animator.GetBoneTransform(HumanBodyBones.Head); if (pl == null || head == null) return;
            // ---- growing: a while, then back
            if (_bdGrow > 0f) { if (!_sgOn) { if (_bdUp || now > _bdGrow) { _bdGrow = 0f; _bdUp = false; } } else { _bdUp = true; if (now > _bdGrow) { _bdGrow = 0f; _bdUp = false; Log.LogInfo("[Brew] it wears off: her own size again"); StoneGrowWish(false); } } }
            // ---- in love
            if (now < _bdLove)
            {
                if (now > _bdHeart)
                {
                    _bdHeart = now + Random.Range(0.35f, 0.8f) / Much(Potion.Love); var ps = _heartsOn.Value ? Hearts() : null; Vector3 side = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
                    if (ps != null) ps.Emit(new ParticleSystem.EmitParams { position = head.position + (side * 0.2f + Vector3.up * 0.1f) * u, velocity = (Vector3.up * 0.16f + side * 0.04f) * u, startSize = 0.24f * u, startLifetime = 2.6f, startColor = new Color(1f, 0.45f, 0.72f, 1f) }, 1);
                }
                if (_moods.TryGetValue(g, out var lm)) { lm.annoyance = 0f; lm.peakLvl = lm.madPokes = lm.likedPokes = 0; }   // endless patience, whatever you do
                if (calm && !_bdFace && !BdShows(g)) BdFace(ExpressionEnum.EmbarrasedMax, ExpressionEnum.MouthSmile, 1.5f);
            }
            else if (_bdLove > 0f) { _bdLove = 0f; Log.LogInfo("[Brew] in love no longer"); if (!_blHeld && !NiAsleep(g)) SayIdle(CharacterType.Akipo, BdL(("EVENT_FMASSAGE_IDLE_LOWTENSION_1", DialogueExpression.Embarrased)), true); }   // I'm okay, but I will admit you're making me a little embarrassed…
            BlTick(g, pl, now);
            // ---- in love: after you. (Brisk: she hops about by herself, PokeRunner.JumpStomp.cs)
            if (BlFollows) BdAfterYou(g); else if (_bdFollow) { _bdFollow = false; if (_followG == g) { _followG = null; (g.aiLogic.currentBehaviour as LobbyWalk)?.Halt(); } }
            // ---- sleepy
            if (now < _bdSleepy) { if (calm && !_bdFace && !(_bdFaceTill > now)) BdFace(ExpressionEnum.Happy, ExpressionEnum.MouthI, 1.5f); if (now > _bdNext && calm && BdIdle(g)) { _bdNext = now + BdYawn + Random.Range(12f, 20f); StartCoroutine(BdGesture(g, "hwc_yawn", ExpressionEnum.Happy, ExpressionEnum.MouthA)); } }
            // ---- ticklish
            if (now < _bdTickle && _kneadG == g && _kneadW > 0f && now > _bdLaughAt + 1f) BdLaugh(g);
            if (now < _bdTickle && calm && !BdShows(g)) BdFace(ExpressionEnum.Happy, ExpressionEnum.MouthA, 0.6f);
            // ---- hiccups
            if (_bdHicAt >= 0f && now - _bdHicAt > HicLen) _bdHicAt = -1f;
            if (now < _bdHic && now > _bdHicNext && _bdHicAt < 0f)
            {
                _bdHicNext = now + Random.Range(2.5f, 5.5f) / Much(Potion.Hiccup); _bdHicAt = now; if (!GpOn) BdFace(ExpressionEnum.Shock, ExpressionEnum.MouthO, 0.7f); FunSound(g, ref _hicClip, GameHic, (_hicGame ? 1.15f : 0.75f) * Random.Range(0.95f, 1.08f));
                if (Flat(pl.transform.position - g.GetPosition()).magnitude < 2f * u) { CameraShake.Shake(0.3f * Mathf.Sqrt(Much(Potion.Hiccup)), 0.18f); Sig("Jolt", 0.25f); PlayGameSoundPitch(SoundType.GiantessStepInteractionLvl1, 1.5f, 0.7f); }
            }
            BdSneeze(g, pl, head, u, now); JsTick(g, pl, u, now); DanceTick(g, pl);
            // ---- light
            if (now < _bdRain || _hairK > 0f && _hairG == g) RainbowHair(g);
            if (now < _bdRain && now < _bdGlow && now > _bdRocket) { _bdRocket = now + Random.Range(0.6f, 1.5f); Found("fireworks"); StartCoroutine(MixRocket(g)); }
            float want = Mathf.Clamp01((Mathf.Max(_bdRain, _bdGlow) - now) / 5f); if (want > 0f || _bdGlowK > 0f) { _bdGlowK = Mathf.MoveTowards(_bdGlowK, want, 0.4f * Time.deltaTime); BdGlowShow(g, _bdGlowK); BdSparks(g, u, now); }
            if (_bdKind == Potion.None && !_itOn && !_blOn && !_blShame && Mathf.Max(Mathf.Max(_bdTickle, _bdGlow, _bdRain, _bdLove), Mathf.Max(_bdSleepy, _bdBrisk, _bdHic, _bdGrow)) < now - 3f && _bdSnAt < 0f && _bdGlowK <= 0f && _hairK <= 0f && !_bdFace && !_bdFollow && now - _bdNoAt > 3f && _baG is null) BdReset("all of it");
        }

        private bool BdIdle(Giantess g) => _baG is null && _baRun == null && !GpOn && InLobbyNow && CanAnimate(g) && !Fidgeting(g) && !IsGrowing(g) && !_shrinking && _trG is null && Time.frameCount - Plugin_Active.HeldFrame > 3;
        private void BdAfterYou(Giantess g) { if (_followG == g || _itOn || _tinyWant || _sgOn || !_walkOn.Value || GpOn || !PetMoodOk(g) || !(Walking(g) || WalkFree(g))) return; WalkRemember(g); _followG = g; _followNext = 0f; _followBlocked = false; _followSeenAt = -99f; _bdFollow = true; Log.LogInfo("[Brew] she comes after you"); }

        private void BdFace(ExpressionEnum eye, ExpressionEnum mouth, float seconds) { var ex = _bdG != null ? _bdG.expressionManager : null; if (ex == null) return; try { ex.eyeOverride.SetEvent(eye); ex.mouthOverride.SetEvent(mouth); } catch { } _bdFace = true; _bdFaceTill = Time.time + seconds; }
        private void BdFaceOff() { if (!_bdFace || GpOn && !_pmFace) return; _bdFace = false; if (GpOn || _bdG == null || BdShows(_bdG)) return; try { _bdG.expressionManager.eyeOverride.ClearEvent(); _bdG.expressionManager.mouthOverride.ClearEvent(); } catch { } MoodFaceBack(_bdG); }

        private bool BdShows(Giantess g) => _moods.TryGetValue(g, out var m) && m.showing && m.clearAt != m.restClearAt;   // (a touch has put a face on her: that one first. Not the one that only shows her mood)
        /// <summary>Her face events were cleared: the one that shows her mood comes back (RestFace).</summary>
        private void MoodFaceBack(Giantess g) { if (g != null && _moods.TryGetValue(g, out var m)) m.restLvl = -1; }

        internal bool BdTickled(Giantess g) => !(_bdG is null) && g != null && _bdG == g && Time.time < _bdTickle;
        /// <summary>Any touch while she is ticklish all over: she laughs and shakes, and minds nothing.</summary>
        private void BdLaugh(Giantess g)
        {
            float now = Time.time; MarkBusy(g); WakeUp(g); if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood(); m.lastPoke = now;
            try { g.expressionManager.eyeOverride.SetEvent("laugh eyes"); g.expressionManager.mouthOverride.SetEvent("laugh mouth"); } catch { } m.showing = true; m.clearAt = now + _reactionSeconds.Value;
            if (now - _bdLaughAt > 0.35f) { if (HasClips(TickleKey)) PlayTouch(TickleKey, ""); else PlayTouch(TouchKey, _pokeSound.Value); } _bdLaughAt = now;
            if (now > _bdLaughSay) { _bdLaughSay = now + 6f; Say(g, Lines.For(CharacterType.Akipo)?.Tickle, true); Log.LogInfo("[Brew] that tickles"); }
        }

        private void BdWorks(Giantess g, Potion k)
        {
            float now = Time.time; CharacterType A = CharacterType.Akipo; Log.LogInfo("[Brew] it works: " + k); try { g.fresnelAnimation?.ApplyGrowthSmallBurst(); } catch { }
            switch (k)
            {
                case Potion.Grow:
                    if (!_stoneOn.Value) { Log.LogInfo("[Brew] the stone is off in the settings: no growing"); break; }
                    SayIdle(A, BdL(("GROW_START1_10", DialogueExpression.Glowing)), true); if (_sgOn) break;   // I can feel it flowing!
                    _sgRush = 1 + Much(k); _sgStep = 1f; _stoneOpen = false; _stoneUp = true; _bdUp = false; _bdGrow = Much(k) >= BrewMost ? 0f : now + BdSeconds; StoneGrowWish(true); break;   // (a barrel full of it: till midnight, as from the palm)
                case Potion.Shrink:
                    if (!_stoneOn.Value) { Log.LogInfo("[Brew] the stone is off in the settings: no shrinking"); break; }
                    SayIdle(A, BdL(("TITLE_RANDOM_13_1", DialogueExpression.Shocked)), true); _stoneUp = false; _stoneOpen = true; TinyWish(true); _bdTall = Much(k) < 2; break;   // (two bottles: small Akipo's own size, and that stays till midnight)   // Oh my goodness!
                case Potion.Love: _bdLove = now + BdSeconds; _blSpeaks = now + 14f;
                    SayIdle(A, BdL(("GROW_END_66_1", DialogueExpression.Embarrased)), true); SayIdle(A, BdL(("GROW_END_66_2", DialogueExpression.Embarrased)), true); SayIdle(A, BdL(("GROW_END_66_3", DialogueExpression.Smug)), true); break;   // My heart is really beating! / I can't tell… if it's because of the magic… / Or because you were watching…
                case Potion.Sleepy: _bdSleepy = now + BdSeconds; _niFrom = now; _niNo = now + 5f; _niWhy = null; _bdNext = now + 0.5f; SayIdle(A, BdL(("LEVELSTART_DUSK_FIRST_1_2", DialogueExpression.Smile)), true); break;   // But I'm not tired if you're not
                case Potion.Tickle: _bdTickle = now + 60f; _bdLaughAt = now; _bdLaughSay = now + 5f; SayIdle(A, BdL(("GROW_END_31_1", DialogueExpression.Happy), ("WALKING_ACCIDENT_STOMP_1", DialogueExpression.Happy)), true); break;   // Hehe, that tickles / What an odd tickle…
                case Potion.Glow: _bdGlow = now + BdSeconds; SayIdle(A, BdL(("GROW_END_15_1", DialogueExpression.Glowing), ("RECOIL_START_4", DialogueExpression.Smile)), true); break;   // Oh wow… that tingling sensation… / What a pretty glow…
                case Potion.Rainbow: _bdRain = _poRain = now + BdSeconds; SayIdle(A, BdL(("GROW_START1_10", DialogueExpression.Glowing)), true); break;
                case Potion.Hiccup: _bdHic = now + 45f; _bdHicNext = now + 0.5f; break;
                case Potion.Brisk: _bdBrisk = now + BdSeconds; SayIdle(A, BdL(("LEVELSTART_LONGDAY_REPEAT10_1_2", DialogueExpression.Happy)), true); break;   // So much space for me to stretch out!
                case Potion.Itch: TagStart(g); break;
                case Potion.Sneeze: _bdSnAt = now + 2f; _bdSnTill = now + BdSeconds; _bdSnN = 0; _bdGasp = _bdBlown = false; SayIdle(A, BdL(("TITLE_RANDOM_23", DialogueExpression.Shocked)), true); break;   // This cool breeze might make me sneeze…
            }
        }

        // ---------------------------------------------------------------- the sneeze
        private float _bdSnTill; private bool _bdGasp, _bdHit; private int _bdSnN;
        /// <summary>Now and then as long as it lasts. Before her, and near, you fly each time; behind her you don't. Houses in the way don't stand it.</summary>
        private void BdSneeze(Giantess g, PlayerDriver pl, Transform head, float u, float now)
        {
            if (_bdSnAt < 0f) return; float t = now - _bdSnAt; if (t < 0f) return;
            if (t < SnBlow)
            {
                if (!_bdGasp) { if (_bdSnN > 0 && (_shrinking || IsGrowing(g) || _trG is object || GpOn || !(_baG is null))) { _bdSnAt = now + 2f; return; } _bdGasp = true; _bdBlown = _bdHit = false; FunSound(g, ref _gaspClip, MakeGasp, 0.8f); }
                if (!GpOn) BdFace(ExpressionEnum.Shock, ExpressionEnum.MouthA, 0.3f); return;
            }
            if (!_bdBlown)
            {
                _bdBlown = true; _bdSnN++; float hard = 0.75f + 0.25f * Much(Potion.Sneeze); if (!GpOn) BdFace(ExpressionEnum.Happy, ExpressionEnum.MouthI, 0.8f); FunSound(g, ref _snBigClip, MakeBigSneeze, 1f); Vector3 ahead = Flat(g.transform.forward).normalized, from = head.position + ahead * 0.12f * u, to = pl.transform.position - from, off = Flat(pl.transform.position - g.GetPosition());
                bool hit = off.magnitude < 3.5f * u && (off.magnitude < 0.35f * u || Vector3.Angle(ahead, off) < 60f); _bdHit = hit && !GpOn;
                Vector3 way = hit ? to.normalized : (ahead + Vector3.down * 0.6f).normalized; var ps = MakeSparks(null, new Color(0.75f, 0.92f, 1f));
                if (ps != null) { ps.name = "HWC.Sneeze"; Destroy(ps.gameObject, 4f); var m = ps.main; m.gravityModifier = 0.1f * u; m.maxParticles = 300; for (int i = 0; i < 150; i++) ps.Emit(new ParticleSystem.EmitParams { position = from + Random.insideUnitSphere * 0.02f * u, velocity = (way + Random.insideUnitSphere * 0.28f) * Random.Range(1.2f, 3.5f) * u, startSize = Random.Range(0.012f, 0.04f) * u, startLifetime = Random.Range(0.6f, 1.6f) }, 1); }
                Log.LogInfo($"[Brew] sneeze {_bdSnN}{(hit ? " at you" : ": it misses you")}"); if (_destroyWhenGrown) StartCoroutine(BdGust(g, ahead, u));
                float far = off.magnitude / u; if (far < 8f) CameraShake.Shake(hit ? 0.6f : 0.3f, hit ? 0.5f : 0.3f); if (!hit) return; Sig("Jolt", 0.8f);
                if (!GpOn && !pl.footGrabbed && !pl.stunned && !pl.killed) { off = off.sqrMagnitude > 0.01f ? off.normalized : ahead; if (pl.immuneToStun > 0) pl.Knockup(off, 1.4f * hard); else pl.SendFlyingStun(-off, pl.controller.m_Jumping, 1.8f * hard, 0.9f, pierceShrunkImmunity: true); }   // (as when she falls on you)
                return;
            }
            if (t <= SnEnd) return;
            if (_bdHit && _bdSnN % 3 == 1) SayIdle(CharacterType.Akipo, BdL(("GROW_END_40_1", DialogueExpression.Shocked)), true);   // Little one, are you okay?
            float next = now + Random.Range(8f, 14f) / Much(Potion.Sneeze); _bdGasp = _bdBlown = false; _bdSnAt = next < _bdSnTill ? next : -1f;
        }

        /// <summary>What the sneeze meets before her, near first: it breaks as by her body when she is grown.</summary>
        private IEnumerator BdGust(Giantess g, Vector3 ahead, float u)
        {
            Vector3 at = g.GetPosition();
            for (int i = 0; i < 4; i++)
            {
                var by = g != null && InLobbyNow ? g.GetComponentInChildren<ArmatureCollider>() : null; if (by == null) yield break; float per = by.transform.TransformVector(Vector3.right).magnitude; if (!(per > 1e-6f)) yield break;
                float rad = (0.28f + 0.08f * i) * u / per; Vector3 p = at + ahead * (0.7f + 0.6f * i) * u + Vector3.up * 0.25f * u, side = Vector3.Cross(Vector3.up, ahead) * (0.1f + 0.1f * i) * u;
                var cap = new ArmatureCollider.Capsule(by.transform.InverseTransformPoint(p), rad, 2f * (rad + 1f), by.transform.InverseTransformVector(side));
                try { by.ApplyForceToObjectsMovement(cap, new ArmatureCollider.CapsuleProperties(1f, 1f, 5f, 5f), g.GetDestructibleVariables(null, cap)); } catch (System.Exception e) { Log.LogWarning("[Brew] the gust: " + e.Message); yield break; }
                yield return new WaitForSeconds(0.1f);
            }
        }

        // ---------------------------------------------------------------- how it looks
        /// <summary>LateUpdate, on top of her animation.</summary>
        private void BdPose()
        {
            var g = _bdG; if (g == null || g.animator == null) return; float now = Time.time, lean = 0f, nod = 0f, turn = 0f; Vector3 right = g.transform.right;
            _bdNod = Mathf.MoveTowards(_bdNod, now < _bdSleepy && !GpOn && _baG is null ? 1f : 0f, Time.deltaTime / 2f); if (_bdNod > 0f) nod += Mathf.SmoothStep(0f, 1f, _bdNod) * (0.8f + 0.2f * Much(Potion.Sleepy)) * (13f + 9f * Mathf.Pow(Mathf.Clamp01(Mathf.Sin(now * 0.55f)), 2f));   // (sinks, and comes up again)
            if (now < _bdTickle) { float w = (0.7f + 0.3f * Much(Potion.Tickle)) * Mathf.Clamp01((_bdTickle - now) / 2f) * Mathf.Max(0.35f * Mathf.Clamp01(Mathf.Sin(now * 2.1f) * 1.6f + 0.5f), 1.3f * (1f - Mathf.SmoothStep(0f, 1f, (now - _bdLaughAt - 0.6f) / 1.4f))), a = Mathf.Sin(now * 21f); lean += (4f + 1.4f * a) * w; nod += 1.4f * a * w; }
            if (_bdHicAt >= 0f) { float k = Mathf.Sin(Mathf.Clamp01((now - _bdHicAt) / (0.7f * HicLen)) * Mathf.PI) * (0.7f + 0.3f * Much(Potion.Hiccup)); lean -= 5f * k; nod -= 6f * k; }
            if (_bdSnAt >= 0f && now > _bdSnAt)
            {
                float t = now - _bdSnAt, back = Mathf.SmoothStep(0f, 1f, t / SnBlow), gasp = 0.75f + 0.25f * Mathf.Sin(t * 9f), blow = Mathf.Clamp01((t - SnBlow + 0.06f) / 0.12f), rest = 1f - Mathf.SmoothStep(0f, 1f, (t - SnBlow - 0.3f) / (SnEnd - SnBlow - 0.3f)); lean += Mathf.Lerp(-9f * back * gasp, 20f, blow) * rest; nod += Mathf.Lerp(-16f * back * gasp, 20f, blow) * rest;
            }
            if (_bdNoAt >= 0f && now - _bdNoAt < 1.4f) { float t = now - _bdNoAt; turn = 16f * Mathf.Sin(t * 9f) * Mathf.Sin(Mathf.Clamp01(t / 1.4f) * Mathf.PI); }
            { float shy = BlShy; nod += 17f * shy; turn += 24f * shy; }
            void Bend(HumanBodyBones b, float a, Vector3 axis) { if (Mathf.Abs(a) < 0.01f) return; var x = g.animator.GetBoneTransform(b); if (x != null) x.rotation = Quaternion.AngleAxis(a, axis) * x.rotation; }
            Bend(HumanBodyBones.Spine, lean * 0.5f, right); Bend(HumanBodyBones.Chest, lean * 0.5f, right); Bend(HumanBodyBones.Neck, nod * 0.45f, right); Bend(HumanBodyBones.Head, nod * 0.55f, right); Bend(HumanBodyBones.Head, turn, Vector3.up);
        }

        /// <summary>As in the last minute before midnight on small Akipo.</summary>
        private void BdGlowShow(Giantess g, float k)
        {
            var fa = g.fresnelAnimation; if (fa == null || fa.materials == null || IsGrowing(g)) return; _bdGlowT += Time.deltaTime * 1.8f; float v = Mathf.Min(1f, 0.65f + 0.15f * Much(Time.time < _bdRain ? Potion.Rainbow : Potion.Glow)) * k * (0.6f + 0.4f * Mathf.Sin(_bdGlowT)), power = Mathf.Lerp(10f, fa.manaOrbPower, v);
            Color col = Color.Lerp(Color.black, (Time.time < _bdRain ? RainbowNow : new Color(1f, 0.85f, 0.4f)) * 1.6f, v); foreach (var m in fa.materials) if (m != null) { m.SetFloat("_GrowthFresnelPower", power); m.SetColor("_GrowthFresnelColor", col); }
        }

        private void BdSparks(Giantess g, float u, float now)
        {
            if (now < _bdSpark || now >= Mathf.Max(_bdRain, _bdGlow)) return; _bdSpark = now + 0.09f / Much(now < _bdRain ? Potion.Rainbow : Potion.Glow); if (_bdPs == null) { _bdPs = MakeSparks(null, Color.white); if (_bdPs == null) { _bdSpark = now + 60f; return; } _bdPs.name = "HWC.BigSparks"; }
            var mid = g.animator.GetBoneTransform(HumanBodyBones.Spine); if (mid == null) return; Vector3 round = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward; Color c = now < _bdRain ? Color.HSVToRGB(Random.value, 0.75f, 1f) : new Color(1f, 0.85f, 0.4f);
            _bdPs.Emit(new ParticleSystem.EmitParams { position = mid.position + (round * Random.Range(0.25f, 0.45f) + Vector3.up * Random.Range(-0.9f, 0.7f)) * u, velocity = Vector3.up * Random.Range(0.08f, 0.2f) * u, startSize = Random.Range(0.025f, 0.05f) * u, startLifetime = Random.Range(0.8f, 1.5f), startColor = c }, 1);
        }

        /// <summary>One of small Akipo's clips, standing: her feet stay the game's (its foot IK keeps the soles where they are), the clip has the rest of her.</summary>
        private IEnumerator BdGesture(Giantess g, string name, ExpressionEnum eye, ExpressionEnum mouth)
        {
            var clip = TinyClipOf(name); if (clip == null || !BdIdle(g)) yield break; _baG = g; HoldFidgets(g);
            _baGraph = PlayableGraph.Create("HWC.Big"); _baGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime); var c = AnimationClipPlayable.Create(_baGraph, clip); c.SetApplyFootIK(false); c.SetApplyPlayableIK(false); c.SetSpeed(0);
            var res = AnimationPlayableOutput.Create(_baGraph, "big", g.animator); res.SetSourcePlayable(c); res.SetWeight(0f); _baGraph.Play(); BdFace(eye, mouth, clip.length / 0.75f);
            for (float t = 0f; t < clip.length && _baGraph.IsValid() && g != null && g.animator != null && InLobbyNow && TinyG is null && !GpOn && !IsGrowing(g) && g.aiLogic != null && g.aiLogic.currentBehaviour is GiantessBehaviourStandIdle && Time.frameCount - Plugin_Active.HeldFrame > 3; t += Time.deltaTime * 0.75f)
            {
                HoldFidgets(g); c.SetTime(t); float w = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(t, clip.length - t) / 0.5f)); res.SetWeight(w); var rig = g.attentionManager != null ? g.attentionManager.headRig : null; if (rig != null) rig.weight = Mathf.Min(rig.weight, 1f - w); yield return null;
            }
            if (_baG is null) yield break; BarrelFree(g); _baG = null; BdFaceOff();
        }
    }
}
