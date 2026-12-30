using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>
    /// The potion bottles that stand about do something to small Akipo when you give her one: every kind of bottle always the same. Two of them
    /// change her size once more for a minute and a half: as small as you get in a shrink house (you hold her on your palm), or twice as tall
    /// (you can still carry her, or she takes you in her arms and strolls about, or goes where you point). Cups are only drinks.
    /// </summary>
    public partial class PokeRunner
    {
        private enum Potion { None, Tickle, Glow, Love, Sleepy, Brisk, Grow, Shrink, Hiccup, Rainbow, Surprise, Sneeze, Itch }   // Itch: only mixed in a barrel (PokeRunner.Tag.cs); no place in the tables, which end with Sneeze
        private static readonly Potion[] PotionOf = { Potion.None, Potion.Tickle, Potion.Grow, Potion.Glow, Potion.Sleepy, Potion.Brisk, Potion.Shrink, Potion.Hiccup, Potion.Rainbow, Potion.Love, Potion.Surprise, Potion.Tickle, Potion.Sneeze };   // by the number in the model's name, Potion_01 to 12 (one colour, one effect: both green ones tickle)

        private const float SizePocket = 0.1f, SizeTall = 2f, SizeSeconds = 90f;
        private static float _szMul = 1f;   // her size now, against the small one
        private float _szUntil; private bool _pkPalm;
        private static bool Pocket => _szMul < 0.5f;
        private static bool Tall => _szMul > 1.5f;

        private Potion _poKind; private float _poAt, _poGiveUp, _poTickle, _poGlow, _poLove, _poBrisk, _poHeart, _poLaugh; private bool _poSleepy, _poListed, _poNoRoom;

        private static Potion PotionIn(string name)
        {
            if (name == null || !name.StartsWith("Potion_", System.StringComparison.Ordinal) || name.Length < 9 || !int.TryParse(name.Substring(7, 2), out int n)) return Potion.None;
            return PotionOf[n >= 1 && n < PotionOf.Length ? n : 1 + Mathf.Abs(n) % (PotionOf.Length - 1)];
        }

        private readonly List<float> _pmDrunk = new List<float>(); private bool _pmMany; private int _pmRound;
        /// <summary>One bottle after another (the third within five minutes, then every other one): she notices that you are experimenting.</summary>
        private bool PotionManySay()
        {
            if (!_pmMany) return false; _pmMany = false; CharacterType A = CharacterType.Akipo; void S(string k, DialogueExpression e) => SayIdle(A, One("AKIPO_DIALOGUE_" + k, e), true);
            switch (_pmRound++ % 6)
            {
                case 0: S("IDLE_CRAFTING_6", DialogueExpression.Smug); break;                                   // Feeling crafty?
                case 1: S("HOUSE_START_REPEAT_5_1", DialogueExpression.NeutralTilt); S("HOUSE_START_REPEAT_5_2", DialogueExpression.Smug); break;   // Well, if you keep insisting on doing that… / I'll have to keep an eye on you…
                case 2: S("IDLE_CRAFTING_8", DialogueExpression.Smug); break;                                   // Finding some new toys to play with?
                case 3: S("HOUSE_START_REPEAT_10_1", DialogueExpression.Smile); S("HOUSE_START_REPEAT_10_2", DialogueExpression.Happy); break;      // You are very brave, even when there's mischievous magic around… / And you don't shy away. I like that!
                case 4: S("CRUCIBLE_EAT_10", DialogueExpression.Happy); break;                                  // It's like every one of those is better than the last!
                default: S("HOUSE_START_REPEAT_9_1", DialogueExpression.Smile); break;                          // You are quite the explorer, aren't you?
            }
            Log.LogInfo($"[Potion] the {_pmDrunk.Count}th in five minutes: she notices"); return true;
        }

        /// <summary>One more bottle, drunk or poured: counts it, and says what is in it.</summary>
        private Potion PotionTaken(Potion kind)
        {
            _pmDrunk.RemoveAll(t => Time.time - t > 300f); bool self = _knSelf; _knSelf = false; if (!self) _pmDrunk.Add(Time.time); _pmMany = !self && _pmDrunk.Count >= 3 && _pmDrunk.Count % 2 == 1;
            bool hand = _knHand; _knHand = false; SlNote(kind, self, hand); KnTaken(kind); if (kind != Potion.Surprise) return kind;
            do kind = (Potion)Random.Range(1, 1 + (int)Potion.Sneeze); while (kind == Potion.Surprise || kind == _poLast); _poLast = kind; _much[(int)kind] = 0; Log.LogInfo("[Potion] a surprise"); return kind;   // any of the others, never the same twice running
        }

        /// <summary>The last sip of something is down.</summary>
        private void PotionDrunk(string name)
        {
            var kind = PotionIn(name); if (kind == Potion.None) return;
            KnDrunk(kind); kind = PotionTaken(kind);
            _poKind = kind; _poStrong = false;
            _poAt = Time.time + 3f; _poGiveUp = Time.time + 180f; _poNoRoom = false;
            Found("potion"); Log.LogInfo($"[Potion] {name}: {_poKind}");
            if (_poListed) return; _poListed = true;
            Log.LogInfo("[Potion] bottles here: " + string.Join(", ", FindObjectsOfType<DestructibleProp>().Select(p => CupMesh(p.gameObject)).Where(m => m != null && m.sharedMesh.name.StartsWith("Potion_", System.StringComparison.Ordinal)).GroupBy(m => m.sharedMesh.name).OrderBy(k => k.Key).Select(k => $"{k.Key.Replace("_LOD0", "")} x{k.Count()}")));
        }

        private void PotionReset()
        {
            _aq = null; IgReset(); FunReset(); YtReset(); _poDrowsy = 0f; HcEnd(false); _poKind = _blCarry = Potion.None; _poTickle = _poGlow = _poLove = _poBrisk = 0f; _poSleepy = false; _szMul = 1f; _bdTall = false; _pkPalm = false; _pgAt = -1f; _lvOn = false; _lvK = _lvHugAt = -1f; _lpOn = _lpShame = _loKissed = false; _loShame = 0f; SlReset(); _lpHugAt = -1f; MixReset(); StrongReset(); KnReset();
        }

        /// <summary>Every frame while she is small and not changing right now (Update). True: her size changes now.</summary>
        private bool PotionTick(Giantess g)
        {
            float now = Time.time;
            if (_hcOn) HcTick(g);
            if (_tinyEnd || _twAt > 0f) return false;   // midnight goes first
            if ((_szMul != 1f || _bdTall) && now > _szUntil && !_rpOn && !PourOn)
            {
                if (_pnOn) { _szUntil = now + 2f; return false; }
                if (TinyInArms && _pkPalm) { PalmGrow(true); return false; }   // first a little in your hand, then down
                if (TinyInArms) { TinyDrop(); _szUntil = now + 0.8f; return false; }
                if (_hcOn) { HcEnd(true); _szUntil = now + 0.8f; return false; }
                if (GpMini) { _gpWantDown = true; _szUntil = now + 0.8f; return false; }   // (first you off her palms)
                if (_bdTall) { Log.LogInfo("[Brew] it wears off: her own size again"); _tinyEnd = true; return false; }   // (as at midnight)
                TinyLifeEnd(); _tinyRun = StartCoroutine(TinyResize(g, 1f)); return true;
            }
            PocketPlay(g, _pkPalm && TinyInArms && _pgAt < 0f && !PourOn);
            PotionMood(g); LpTick(g); LvTick(g); DrowsyTick(g); HicTick(g); MixTick(g); SneezeAgain(); SneezeTick(g); StrongTick(g); AsTick(g); KnTick(); CarryTick(now); DipThen(); LoveTick(g); SlTick(g); AqTick(g);
            if (_poKind == Potion.None || now < _poAt) return false;
            if (now > _poGiveUp) { Log.LogInfo("[Potion] never got the chance: " + _poKind); _poKind = Potion.None; return false; }
            var k = _poKind; if ((_poStrong || (k == Potion.Sleepy || k == Potion.Sneeze) && Pocket) && StrongHeld(g, k)) return false;
            if (k == Potion.Grow || k == Potion.Shrink || k == Potion.Sleepy || k == Potion.Sneeze)
            {   // on her feet for these
                if (k == Potion.Sleepy && _slOn) { _poKind = Potion.None; return false; }
                if (_siOn && k != Potion.Sleepy) { _tmCome = true; return false; }
                if (!TmFree()) { PoWaits(now); return false; }
                if (k == Potion.Grow && !Tall && !PoRoom(g, out string what))
                {   // not in here
                    if (!_poNoRoom) { _poNoRoom = true; Log.LogInfo($"[Potion] no room to grow here ({what}): she looks for a place"); TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, 4f); TinyShake(1.6f, 2f); }
                    _poAt = now + 0.5f; if (now > _poOutAt && !TmBusy && !_tmCome && (_tlRun == null || _tgIdle)) { if (_tgIdle) _tgStop = true; else { _poOutAt = now + 10f; _tlRun = StartCoroutine(PoOutRun(g)); } }
                    return false;
                }
                if (k == Potion.Sneeze && !SneezeNear(g)) return false;
                _poHold = now + 0.3f;   // (she stands still for it, wherever she was going)
                if (_tgIdle) _tgStop = true;
                if (TmBusy || _tlRun != null) { PoWaits(now); return false; }
            }
            if (k == Potion.Grow && Tall)
            {   // as big as this one makes her already: it only lasts longer
                _poKind = Potion.None; _szUntil = now + SizeSeconds; Log.LogInfo("[Potion] big already: the time starts again"); TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthA, 3f);
                try { g.fresnelAnimation?.ApplyGrowthSmallBurst(); } catch { }
                SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_GROW_START1_10", DialogueExpression.Glowing), true); return false;   // I can feel it flowing!
            }
            bool strong = _poStrong; _poStrong = false; _poKind = Potion.None; Log.LogInfo($"[Potion] it works: {k}{(strong ? ", strongly" : "")}");
            switch (k)
            {
                case Potion.Tickle: _poTickle = now + 22f; _poLaugh = now + 6f; SayIdle(CharacterType.Akipo, new[] { ("AKIPO_DIALOGUE_GROW_END_31_1", DialogueExpression.Happy), ("AKIPO_DIALOGUE_FOOTGRAB_GRAB_FOOT_1", DialogueExpression.Happy), ("AKIPO_DIALOGUE_WALKING_ACCIDENT_STOMP_1", DialogueExpression.Happy) }, true); break;   // Hehe, that tickles / Hey! That tickles! / What an odd tickle…
                case Potion.Glow: _poGlow = now + 60f; YtDrunk(90f); TinyReply("hwc_excited", 1f, false); SayIdle(CharacterType.Akipo, new[] { ("AKIPO_DIALOGUE_LEVELSTART_GENERIC_3_1", DialogueExpression.Glowing), ("AKIPO_DIALOGUE_GROW_END_15_1", DialogueExpression.Glowing), ("AKIPO_DIALOGUE_RECOIL_START_4", DialogueExpression.Smile) }, true); break;   // The magic is making my skin all tingly… / Oh wow… that tingling sensation… / What a pretty glow…
                case Potion.Love: _poLove = now + 60f; _loSayAt = now + 18f; _loRows = 0; _poHeart = now; _tlKissNext = _tlCloseNext = now + 2f; SayIdle(CharacterType.Akipo, new[] { ("AKIPO_DIALOGUE_GROW_START1_7", DialogueExpression.Happy), ("AKIPO_DIALOGUE_GROW_END_66_1", DialogueExpression.Smug), ("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_HIGHTENSION_3", DialogueExpression.Smug) }, true); break;   // My heart is hammering! / My heart is really beating! / Oh be still my beating heart…
                case Potion.Hiccup: _poHic = now + 45f; _hicNext = now + 0.5f; break;
                case Potion.Rainbow: _poRain = now + 60f; TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthA, 3f); SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_GROW_START1_10", DialogueExpression.Glowing), true); break;   // I can feel it flowing!
                case Potion.Sneeze: _poSneeze = now + 60f; _poSnNext = now + 14f; if (strong) _tlRun = StartCoroutine(SneezeRun(g, 1 + 2 * Much(k))); else SneezeStart(g); break;
                case Potion.Sleepy: _tlRun = StartCoroutine(PotionSleepRun(g)); break;
                case Potion.Brisk: _poBrisk = now + 90f; YtDrunk(90f); TinyReply("hwc_excited", 1f, false); TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthA, 3f); SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_GROW_START1_10", DialogueExpression.Glowing), true); break;   // I can feel it flowing!
                default: TinyLifeEnd(); _tinyRun = StartCoroutine(TinyResize(g, k == Potion.Grow ? SizeTall : Tall ? 1f : strong ? SizeCrumb : SizePocket)); return true;
            }
            if (strong) StrongMood(k);
            return false;
        }

        private float _poHold, _poOutAt;   // she stands still till then; not looking for room again before
        /// <summary>Something else is still going on with her: it isn't lost for that.</summary>
        private void PoWaits(float now) { _poGiveUp = Mathf.Max(_poGiveUp, now + 60f); }
        private bool PoRoom(Giantess g, out string what) => TinyRoom(g, g.GetPosition(), HipUnit(g) * SizeTall / _szMul, out _, out what) == 0;

        /// <summary>No room to grow where she drank it (a table, a roof): she goes to the nearest place that has it. On her way it works as soon as there is room (PotionTick holds her).</summary>
        private IEnumerator PoOutRun(Giantess g)
        {
            yield return null; if (g == null) { _tlRun = null; yield break; }
            Vector3 at = g.GetPosition(); at.y = TmFloor(at, at.y + 0.3f); float u = HipUnit(g) * SizeTall / _szMul; List<Vector3> way = null; var far = new List<Vector3>(); var pl = PlayerDriver.LocalPlayer;
            foreach (float r in new[] { 1f, 1.8f, 2.8f, 4f, 6f, 9f, 13f })
            {
                for (int i = 0; i < 12 && way == null; i++)
                {
                    Vector3 p = at + Quaternion.Euler(0f, i * 30f, 0f) * g.transform.forward * r; p.y = TmFloor(p, at.y + 1.5f); if (Mathf.Abs(p.y - at.y) > 2f || pl != null && Flat(pl.transform.position - p).magnitude < 1f || TinyRoom(g, p, u, out _, out _) != 0) continue;
                    if (TmClear(g, at, p)) way = new List<Vector3> { p }; else if (r > 1.5f && far.Count < 5 && far.TrueForAll(q => (q - p).magnitude > 2f)) far.Add(p);
                }
                if (way != null) break; yield return null; if (g == null) { _tlRun = null; yield break; }
            }
            foreach (var p in far) { if (way != null) break; way = OwnWay(g, at, p, 0.5f); yield return null; if (g == null) { _tlRun = null; yield break; } }   // (round a corner, out of the door)
            if (way == null) { Log.LogInfo("[Potion] no place with room near: it waits"); _tlRun = null; yield break; }
            Vector3 end = way[way.Count - 1]; Log.LogInfo($"[Potion] room to grow {Flat(end - at).magnitude:0.0} m away, {way.Count - 1} corners: she goes there");
            var walk = OwnWalk(g, way, Flat(end - (way.Count > 1 ? way[way.Count - 2] : at)).normalized, 40f, () => g != null && _poKind == Potion.Grow && !_tmCome && !_tinyEnd && TmFree()); while (walk.MoveNext()) yield return walk.Current;
            _tlRun = null;
        }

        private void PotionMood(Giantess g)
        {
            float now = Time.time; var head = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null; if (head == null) return;
            if (AsAsleep) return;   // (asleep: no faces, no laughing)
            if (now < _poTickle)
            {
                if (_tnFace < now + 0.3f && !_tpTouch) TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthA, 1.2f);
                if (now > _poLaugh && _tlRun == null && !TmBusy && _szMul == 1f) { _poLaugh = now + (More(Potion.Tickle) ? 5f / Much(Potion.Tickle) : 9f); TinyGesture(g, "hwc_look_away", ExpressionEnum.Happy, ExpressionEnum.MouthA); }
            }
            if (now < _poLove)
            {
                if (_tnFace < now + 0.3f && !_tpTouch) TinySmile(ExpressionEnum.Smug, ExpressionEnum.MouthSmile, 1.2f);
                if (now > _poHeart)
                {
                    _poHeart = now + Random.Range(1.2f, 2.4f) * (More(Potion.Love) ? 0.2f / Much(Potion.Love) : 1f); var ps = _heartsOn.Value ? Hearts() : null; float u = _szMul; Vector3 side = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
                    if (ps != null) ps.Emit(new ParticleSystem.EmitParams { position = head.position + (side * 0.2f + Vector3.up * 0.1f) * u, velocity = (Vector3.up * 0.16f + side * 0.04f) * u, startSize = 0.11f * u, startLifetime = 2.6f, startColor = new Color(1f, 0.45f, 0.72f, 1f) }, 1);
                }
                if (KissFond) { float soon = now + 8f; _tlKissNext = Mathf.Min(_tlKissNext, soon); _tlCloseNext = Mathf.Min(_tlCloseNext, soon); }   // (fond of you already: more often)
            }
        }

        /// <summary>LateUpdate: she shakes with laughter, in bursts.</summary>
        private void PotionPose(Giantess g)
        {
            FunPose(g); StrongPose(g); if (Time.time >= _poTickle || AsAsleep) return;
            float w = Mathf.Clamp01((_poTickle - Time.time) / 2f) * Mathf.Clamp01(Mathf.Sin(Time.time * 2.1f) * 1.6f + 0.5f), a = Mathf.Sin(Time.time * 27f) * (More(Potion.Tickle) ? 1.6f + 0.6f * Much(Potion.Tickle) : 1f);
            var c = g.animator.GetBoneTransform(HumanBodyBones.Chest) ?? g.animator.GetBoneTransform(HumanBodyBones.Spine); if (c != null) c.rotation = Quaternion.AngleAxis((4f + 1.6f * a) * w, g.transform.right) * c.rotation;
            var h = g.animator.GetBoneTransform(HumanBodyBones.Head); if (h != null) h.rotation = Quaternion.AngleAxis(1.5f * a * w, g.transform.right) * h.rotation;
        }

        /// <summary>A yawn, then to bed if there is one near.</summary>
        private IEnumerator PotionSleepRun(Giantess g)
        {
            _poDrowsy = Time.time + 240f; _drNext = Time.time + 10f; _drYawn = Time.time + 25f;
            yield return null; var run = TinyGestureRun(g, "hwc_yawn", ExpressionEnum.Happy, ExpressionEnum.MouthA, false, null); while (run.MoveNext()) yield return run.Current;
            if (g == null || _szMul != 1f || !TmFree() || TmBusy || _tkGraph.IsValid()) yield break;   // (too big for a bed: later, see DrowsyTick)
            _tlRun = StartCoroutine(PotionBedRun(g));
        }
        private float _poDrowsy, _drNext, _drYawn;
        /// <summary>No bed near when she drank it: she stays sleepy till there is one.</summary>
        private void DrowsyTick(Giantess g)
        {
            float now = Time.time; if (now >= _poDrowsy) return; BwFresh(); if (now < _drNext || _poKind != Potion.None) return; _drNext = now + 1.5f;
            if (_siOn || _szMul != 1f || !TmFree() || TmBusy || _tlRun != null || _tkGraph.IsValid()) return;
            bool near = BwNear(g), may = !_tmCome && !InputTaken; if (!near && may && now < _bwSince + BwLong) { var bed = BwNext(g); if (bed != null) { _drNext = now + 5f; _tlRun = StartCoroutine(BwHunt(g, bed)); return; } _drNext = now + 6f; }   // (none here: to the next house with one)
            if (may && now > _bwSince + (near ? BwLong : BwAwake) && BwGround(g)) { _drNext = now + 20f; return; }   // (awake long enough: then without a bed)
            if (near) { _drNext = now + 7f; _tlRun = StartCoroutine(PotionBedRun(g)); }
            else if (now > _drYawn) { _drYawn = now + Random.Range(25f, 40f); TinyGesture(g, "hwc_yawn", ExpressionEnum.Happy, ExpressionEnum.MouthA); }
        }
        private IEnumerator PotionBedRun(Giantess g)
        {
            yield return null; _poSleepy = true; Log.LogInfo("[Potion] sleepy: she looks for a bed");
            var me = _tlRun; bool sat = false;
            for (int go = 0; go < 2; go++)
            {
                var sit = TinySitRun(g); bool more = true; while (more) { more = sit.MoveNext(); if (_siOn) { _poSleepy = false; sat = true; } if (more) yield return sit.Current; }
                if (sat || go > 0 || g == null || !TmFree() || TmBusy || _tkGraph.IsValid() || _tmCome || _szMul != 1f || _tinyEnd) break;
                _tlRun = me; var walk = BwGo(g); while (walk.MoveNext()) yield return walk.Current; if (_bwWay == null) { if (g != null && TmFree() && !_tmCome) BwGiveUp(g.GetPosition()); break; }   // (not straight there: round the corners, up the stairs)
            }
            if (!sat) { _tlRun = null; _drNext = Time.time + 3f; }
            _poSleepy = false;
        }

        /// <summary>To another size and back: she shrinks as at the stone, or grows, right where she stands.</summary>
        private IEnumerator TinyResize(Giantess g, float mul)
        {
            _tinyBusy = _shrinking = true; _rpWantAt = _tlKissAt = -1f; _tmArrived = false; yield return null;
            float from = g.scale, to = TinyMetres / TinyUnits * mul; bool up = to > from; Vector3 at = g.GetPosition(); Quaternion rot = g.GetRotation();
            Log.LogInfo($"[Potion] size {_szMul:0.0} -> {mul:0.0} ({TinyMetres * mul:0.00} m)");
            try { if (up) { g.sfxManager?.PlayGrowthStart(); g.fresnelAnimation?.ApplyGrowthSmallBurst(); } else { g.sfxManager?.shrinkingParticleSystem?.Play(); g.sfxManager?.growthStartAudioSource?.PlayAudioOneshot(); } } catch { }
            TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, 4f);
            const float Len = 1.8f;
            float pass = 0f;
            for (float t = 0f; t < Len && g != null; t += Time.deltaTime) { if (Time.time >= pass) { pass = Time.time + 0.3f; TinyPass(g, true); } TinySize(g, from * Mathf.Pow(to / from, Mathf.SmoothStep(0f, 1f, t / Len)), at, rot); yield return null; }
            if (g != null)
            {
                TinySize(g, to, at, rot); _szMul = mul; _pkSeen = false; _szUntil = Time.time + SizeSeconds;
                try { g.sfxManager?.shrinkingParticleSystem?.Stop(); g.sfxManager?.PlayGrowthImpactSmall(); g.UpdateFootstepAudio(); } catch { }
                TinyStance(g); _tsAt = Time.time + 1.5f; _tsFixes = 0;
                if (Pocket) SayIdle(CharacterType.Akipo, new[] { ("AKIPO_DIALOGUE_LEVELSTART_LONGDAY_2_1", DialogueExpression.Shocked), ("AKIPO_DIALOGUE_TITLE_RANDOM_13_1", DialogueExpression.Shocked) }, true);   // What a big place! / Oh my goodness!
                else if (Tall) SayIdle(CharacterType.Akipo, new[] { ("AKIPO_DIALOGUE_EVENT_NIGHTGOWN_STORY_1_16", DialogueExpression.Smile), ("AKIPO_DIALOGUE_IDLE_WALL_2", DialogueExpression.Happy) }, true);   // I was probably three and a half meters tall… perhaps a little more? … / How does it feel to be a little bit taller? Hehehe
            }
            _tinyBusy = _shrinking = false; TinyPassSoon();
        }

        // ---------------------------------------------------------------- on your palm
        /// <summary>Right before rendering: she sits on your open right hand, your arm under her.</summary>
        private void PlacePocket(Giantess g, Camera cam)
        {
            Vector3 fwd = Flat(cam.transform.forward).normalized; if (fwd == Vector3.zero) fwd = Flat(cam.transform.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, fwd), seat = fwd * 0.34f + right * 0.05f - Vector3.up * 0.13f; float you = _pnOn ? YouScale : 1f;   // (her sneeze shrinks you while she sits there: your arm is shorter then, and she takes up more of it)
            float more = Mathf.Max(0f, _szMul / you - SizePocket); seat += fwd * more * 0.45f - Vector3.up * more * 0.6f;   // (growing: further from your face)
            float close = Mathf.SmoothStep(0f, 1f, _pkNear); seat += (-fwd * 0.12f - right * 0.04f + Vector3.up * 0.035f) * close;   // (up to your face)
            seat += (fwd * 0.05f - Vector3.up * 0.09f) * PourK;   // (lower while you pour: the bottle and your arm stay out of your eyes)
            float lie = PalmLie(g), crumb = Mathf.InverseLerp(SizePocket, SizeCrumb, _szMul / you), up = _daPalmW; seat -= Vector3.up * 0.045f * up; seat = cam.transform.position + seat * you; var face = Quaternion.LookRotation(-fwd) * Quaternion.Euler(0f, Mathf.Lerp(Mathf.Lerp(50f - 32f * close * (1f - crumb), -25f, lie), 8f, up), 0f);
            Vector3 hand = seat; seat += face * Vector3.forward * (0.02f * crumb * (1f - lie) * you);   // (smaller still: nearer to the edge, or her legs go through your hand)
            g.transform.SetPositionAndRotation(seat, face);   // half towards you, her legs over the side of your hand
            TinyHead(g); PotionPose(g); PkRubPose(g);
            if (Mathf.Abs(_ppLean) > 0.05f) { var sp = g.animator.GetBoneTransform(HumanBodyBones.Spine); if (sp != null) sp.rotation = Quaternion.AngleAxis(-_ppLean, fwd) * sp.rotation; }   // (poked: she sways away from your finger)
            var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips); if (hips != null) g.transform.position += seat + Vector3.up * (Mathf.Lerp(SitHips, Mathf.Lerp(0.095f, 0.12f, _plTurn), lie) * _szMul) - hips.position;
            if (up > 0f && hips != null) { Vector3 sat = g.transform.position; g.transform.position = Vector3.Lerp(sat, PalmStand(g, seat, sat), up); }   // (dancing: on her feet)
            _pkSeat = hand + right * 0.01f * you;
        }
        private Vector3 _pkSeat;

        private bool _pkSeen; private int _pkRound; private float _pkTick;
        /// <summary>The twins notice how small she is now (once each time she is): whoever is free and near has something to say, and looks at her.</summary>
        private void PocketTwins(Giantess g, Camera cam)
        {
            if (_pkSeen || Time.time < _pkTick) return; _pkTick = Time.time + 0.5f;
            if (_tinyBusy || DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress) return;
            Vector3 at = TinyInArms ? cam.transform.position : g.GetPosition(); Giantess red = null, blue = null;
            foreach (var x in AllGiantesses())
            {
                if (!TwinFree(x) || Flat(x.GetPosition() - at).magnitude > 1.8f * HipUnit(x)) continue;
                if (x.dialogue.character == CharacterType.RedTwin) red = x; else blue = x;
            }
            if (red == null && blue == null) return;
            _pkSeen = true; _tlSeen = Time.time + 20f; int n = _pkRound++ % 2; Log.LogInfo($"[Potion] the twins see how small she is (round {n + 1}; red {red != null}, blue {blue != null})"); AskHush();
            CharacterType R = CharacterType.RedTwin, B = CharacterType.BlueTwin, A = CharacterType.Akipo;
            if (n == 0)
            {
                if (blue != null) SayIdle(B, One("BLUETWIN_DIALOGUE_HOUSE_ESCAPE_EARLY_REPEAT_4_2", DialogueExpression.Shocked), true);   // Did you shrink even smaller that time?
                if (red != null) SayIdle(R, One("BLUETWIN_DIALOGUE_HOUSE_IDLE_8_R", DialogueExpression.Smug), true);                      // (Red's line) Perfect for going into a pocket~
                if (!AsAsleep) SayIdle(A, One("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_HIGHTENSION_4", DialogueExpression.Embarrased), true);                 // I'm starting to think you really like teasing me…
            }
            else
            {
                if (red != null) SayIdle(R, One("REDTWIN_DIALOGUE_HOUSE_ARRIVE_REPEAT_1_1", DialogueExpression.Happy), true);             // You are so tiny again! I simply can't get over how adorable you are
                if (blue != null) SayIdle(B, One("BLUETWIN_DIALOGUE_HOUSE_IDLE_6_1", DialogueExpression.Neutral), true);                  // You are so small… I wonder if I could even feel you on my skin
                if (!AsAsleep) SayIdle(A, One("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_LOWTENSION_1", DialogueExpression.Embarrased), true);                 // I'm okay, but I will admit you're making me a little embarrassed…
            }
        }
        /// <summary>For the hands: the palm lies under this spot, open upwards.</summary>
        private void PocketHands()
        {
            _handsLostSince = -1f; _handsBone = null; _handsTarget = _pkSeat; _handsNormal = Vector3.down; _handsHaveTarget = true; _handsPickedAt = Time.time;
            _handsMesh = null; _handsPart = BodyPart.None; _handsPartPoint = _handsTarget; _handsBare = false; _hHas[0] = _hHas[1] = false; _tipHas[0] = _tipHas[1] = false;
        }

        // ---------------------------------------------------------------- twice as tall: she carries you
        private bool _hcOn; private float _hcAt, _hcLook; private Vector3 _hcFrom, _hcDownTo; private bool _hcWalks, _hcStands; private float _hcDownAt = -1f, _hcKissK, _hcHugK; private const float HcDownLen = 1.6f, HcUpLen = 0.8f;   // seconds: down to the ground, and she straightens up again
        private static bool HcJump() { try { if (KiriInputManager.Instance != null) return KiriInputManager.Instance.GetKeyDown(KiriKey.Jump); } catch { } return Input.GetKeyDown(KeyCode.Space); }
        private static string HcKey { get { try { return KiriInputManager.Instance.GetKeyStringQuick(KiriKey.Jump); } catch { return "Space"; } } }

        private bool HcCan(Giantess g)
        {
            var pl = PlayerDriver.LocalPlayer; var cam = Camera.main;
            if (!Tall || _hcOn || g == null || cam == null || !TmFree() || (TmBusy || _tlRun != null) && !TaIdle || !PetYouFree(pl) || pl.stunned || pl.killed || pl.playerScale.GetModifiedValue < 0.7f || InputTaken) return false;
            Vector3 d = g.GetPosition() - pl.transform.position; if (Flat(d).magnitude > 1.9f || Mathf.Abs(d.y) > 1f) return false;
            return Vector3.Angle(Flat(cam.transform.forward), Flat(d)) < 45f && Vector3.Angle(g.transform.forward, -Flat(d)) < 80f;
        }

        /// <summary>From TinyLife while she is another size: taking you up, and (3 m) what she does by herself (PokeRunner.TallLife.cs).</summary>
        private void SizedLife(Giantess g) { if (!_hcOn && HcCan(g) && HcJump()) { if (TaIdle) TinyLifeEnd(); HcStart(g); } PocketWave(g); TallTick(g); TallLife(g); }

        private float _pwNext; private bool _pwWas;
        /// <summary>So small she is easily lost: standing about, she waves to you with both arms till you pick her up.</summary>
        private void PocketWave(Giantess g)
        {
            var cam = Camera.main; bool alone = Pocket && !TinyInArms; if (alone && !_pwWas) _pwNext = Time.time + 4f; _pwWas = alone;
            if (!alone || cam == null || Time.time < _pwNext || _tlRun != null || !TmFree() || TmBusy || _tkGraph.IsValid() || Flat(cam.transform.position - g.GetPosition()).magnitude > 30f) return;
            _pwNext = Time.time + 3.2f + Random.Range(2f, 4f); _tlRun = StartCoroutine(PocketWaveRun(g));
        }
        private IEnumerator PocketWaveRun(Giantess g)
        {
            yield return null; var clip = Time.time < _poRain - 1f ? TinyClipOf(DaTiny) ?? TinyClipOf("hwc_waving") : TinyClipOf("hwc_waving"); if (clip == null || g == null || _tkGraph.IsValid()) { _tlRun = null; yield break; }
            _tkClose = true; HoldFidgets(g); FoursLimbs(g, true);
            _tkGraph = PlayableGraph.Create("HWC.Wave"); _tkGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var p = AnimationClipPlayable.Create(_tkGraph, clip); p.SetApplyFootIK(false); p.SetApplyPlayableIK(false);
            _tkOut = AnimationPlayableOutput.Create(_tkGraph, "wave", g.animator); _tkOut.SetSourcePlayable(p); _tkOut.SetWeight(0f); _tkGraph.Play();
            TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthA, clip.length * 0.9f); if (_debug.Value) Log.LogInfo("[Potion] she waves to you");
            for (float t = 0f; t < clip.length && g != null && _tkGraph.IsValid() && TmFree(); t += Time.deltaTime)
            {
                HoldFidgets(g); var cam = Camera.main; Vector3 d = cam != null ? Flat(cam.transform.position - g.GetPosition()) : Vector3.zero;
                if (d.magnitude > 0.15f) g.SetRotation(Quaternion.Slerp(g.GetRotation(), Quaternion.LookRotation(d), 1f - Mathf.Exp(-5f * Time.deltaTime)));
                _tkOut.SetWeight(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(t, clip.length - t) / 0.3f))); yield return null;
            }
            _tlRun = null; TinyKissStop();
        }

        private void HcStart(Giantess g, (string, DialogueExpression)[] lines = null)
        {
            var pl = PlayerDriver.LocalPlayer; if (_cuMine != null) CupBack(ref _cuMine, pl.transform.position);
            _hcOn = true; _hcDownAt = -1f; _hcStands = false; _hcKissK = _hcHugK = 0f; _hcAt = Time.time; _hcFrom = pl.transform.position; _hcWalks = false; _hcLook = Time.time + 3f;
            try { pl.controller.m_CharacterController.enabled = false; } catch { } ZeroFall(pl);
            if (_tnBody != null) _tnBody.enabled = false;
            Log.LogInfo("[Tiny] she takes you in her arms"); TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 4f);
            SayIdle(CharacterType.Akipo, lines ?? InRole(RoleMoment.HugStart, new[] { ("AKIPO_DIALOGUE_EVENT_HUG_RESTART_MAIDEN", DialogueExpression.Smile), ("AKIPO_DIALOGUE_FOOTGRAB_HOLD_MEDIUM_5", DialogueExpression.Smile) }), true);   // Come here little one / Are you good, little one?
        }

        /// <summary>Update: jump = down again. She strolls about as she likes; "forward" sends her to the spot you look at.</summary>
        private void HcTick(Giantess g)
        {
            var pl = PlayerDriver.LocalPlayer; var cam = Camera.main;
            if (pl == null || cam == null || pl.footGrabbed || pl.stunned || pl.killed || Time.frameCount - Plugin_Active.HeldFrame <= 3) { HcEnd(false); return; }   // (a twin has you now, or something hit you)
            if (_hcDownAt >= 0f && !(_tinyEnd || _twAt > 0f || !Tall)) { HcDownTick(pl); return; }
            ZeroFall(pl); if ((_tinyEnd && !_ytOn) || _twAt > 0f || !Tall) { HcEnd(true); return; } if (YtTick(g, pl)) return; if (InputTaken) return;
            bool holds = LvHolds; if (holds && Time.time - _hcAt > 0.6f && HcJump()) LvNo();
            if (!holds && Time.time - _hcAt > 0.6f && HcJump() || _tinyEnd || _twAt > 0f || !Tall) { HcEnd(true); return; }
            float now = Time.time; if (now - _hcAt < 1f) return;
            bool send = false; try { send = KiriInputManager.Instance.GetKeyDown(KiriKey.Up); } catch { send = Input.GetKeyDown(KeyCode.W); }
            if (send && holds) LvNo(); else if (send && _tlRun == null) HcSend(g, cam);
            if (_hcWalks) HcWay(g); else if (now > _hcLook) HcStroll(g);
        }

        private readonly List<Vector3> _hcWay = new List<Vector3>(); private int _hcLeg; private Vector3 _hcWas; private float _hcWasAt;
        private void HcGo(Giantess g, IEnumerable<Vector3> way)
        {
            _hcWay.Clear(); _hcWay.AddRange(way); _hcLeg = 0; int n = _hcWay.Count; Vector3 from = n > 1 ? _hcWay[n - 2] : g.GetPosition();
            _tmGoal = _hcWay[0]; _tmThrough = n > 1; _tmFace = Flat(_hcWay[n - 1] - from).normalized; if (_tmFace == Vector3.zero) _tmFace = g.transform.forward;
            _tmStop = 0.3f; _tmPick = 0f; _hcWalks = true; _hcWas = g.GetPosition(); _hcWasAt = Time.time;
        }
        /// <summary>On her way: from corner to corner; there, or held up: she stands for a while.</summary>
        private void HcWay(Giantess g)
        {
            Vector3 at = g.GetPosition(); float far = Flat(_hcWay[_hcLeg] - at).magnitude;
            if (_hcLeg < _hcWay.Count - 1) { if (CornerDone(g, _hcWay, _hcLeg, 1.2f)) { _tmGoal = _hcWay[++_hcLeg]; _tmThrough = _hcLeg < _hcWay.Count - 1; _tmPick = 0f; } }
            else if (far < 0.6f && !_tmGoing && !TmStopping) { HcStop(); return; }
            if (Flat(at - _hcWas).magnitude > 0.4f) { _hcWas = at; _hcWasAt = Time.time; }
            else if (Time.time - _hcWasAt > 3.5f) { Log.LogInfo("[Tiny] held up with you in her arms"); HcStop(); }
        }

        /// <summary>By herself, as she likes: some place she can walk to straight, rather before her than behind her.</summary>
        private void HcStroll(Giantess g)
        {
            Vector3 at = g.GetPosition();
            for (int i = 0; i < 2; i++)   // (two tries a frame, until one fits)
            {
                float turn = Random.Range(-1f, 1f); turn *= Mathf.Abs(turn) * 180f; Vector3 p = at + Quaternion.Euler(0f, turn, 0f) * g.transform.forward * Random.Range(4f, 11f);
                p.y = TmFloor(p, at.y + 1.5f); if (!TmClear(g, at, p + Flat(p - at).normalized * 0.6f)) continue;
                HcGo(g, new[] { p }); return;
            }
            _hcLook = Time.time + 0.1f;
        }

        private static readonly RaycastHit[] HcHits = new RaycastHit[32];
        /// <summary>The spot you look at is where she goes, round the houses if need be. A little heart shows it.</summary>
        private void HcSend(Giantess g, Camera cam)
        {
            int n = Physics.RaycastNonAlloc(new Ray(cam.transform.position, cam.transform.forward), HcHits, 60f, ~LayerMask.GetMask("Item", "ItemColliders"), QueryTriggerInteraction.Ignore); RaycastHit hit = default; float best = float.MaxValue;
            for (int i = 0; i < n; i++) { var c = HcHits[i].collider; if (HcHits[i].distance <= 0f || HcHits[i].distance >= best || c.name.StartsWith("HWC.", System.StringComparison.Ordinal) || WalkIgnores(c) || c.GetComponentInParent<Giantess>() == g) continue; best = HcHits[i].distance; hit = HcHits[i]; }
            if (best == float.MaxValue) return;   // (the sky)
            Vector3 at = g.GetPosition(), spot = hit.point; if (hit.normal.y < 0.6f) spot += Flat(hit.normal).normalized * 1.2f;   // a wall: before it
            spot.y = TmFloor(spot, Mathf.Min(spot.y, at.y + 3f) + 0.3f); float far = Flat(spot - at).magnitude; if (far < 1f) return;
            var way = new List<Vector3>(); string why = "too far"; bool ok = TmClear(g, at, spot);
            if (!ok && far < WalkMax && WalkPlan(g, spot, false, out var o, out why))
            {
                way = o.legs.SelectMany(l => l.pts).Where(q => Flat(q - at).magnitude > 0.6f && Flat(q - spot).magnitude > 0.6f).ToList();
                Vector3 last = at; ok = true; foreach (var q in way.Append(spot)) { Vector3 w = q; w.y = TmFloor(q, last.y + 1f); if (!TmClear(g, last, w)) { ok = false; why = "blocked"; break; } last = w; }
            }
            if (!ok) { Log.LogInfo($"[Tiny] can't carry you there ({far:0.0} m): {why}"); TinyShake(1.5f, 2f); return; }
            way.Add(spot); Log.LogInfo($"[Tiny] carries you where you look: {far:0.0} m, {way.Count - 1} corners"); HcGo(g, way); _hcSent = true; TinyNodYes(1.2f);
            var ps = _heartsOn.Value ? Hearts() : null; if (ps != null) ps.Emit(new ParticleSystem.EmitParams { position = spot + Vector3.up * 0.3f, velocity = Vector3.up * 0.25f, startSize = Mathf.Clamp(best * 0.06f, 0.25f, 1.2f), startLifetime = 3f, startColor = new Color(1f, 0.45f, 0.72f, 1f) }, 1);
        }
        private bool _hcSent;
        private void HcStop() { if (!_hcWalks) return; _hcWalks = false; _tmGoal = null; _tmThrough = false; _tmStop = -1f; _tmArrived = false; _hcLook = Time.time + (_lvOn ? Random.Range(1f, 3f) : _hcSent ? Random.Range(12f, 18f) : Random.Range(3f, 8f)); _hcSent = false; }

        private void HcEnd(bool down)
        {
            if (!_hcOn) return; _lvK = _lvHugAt = -1f; _ytOn = _ytPlay = false; HcStop(); var pl = PlayerDriver.LocalPlayer;
            if (down && pl != null && TinyG != null && Tall && !_tinyEnd && !(_twAt > 0f))
            {   // she bends down with you and sets you on your feet
                if (_hcDownAt >= 0f) return;
                _hcDownAt = Time.time; _hcStands = false; _hcDownTo = HcSpot(TinyG); Log.LogInfo("[Tiny] she puts you down"); return;
            }
            bool stands = _hcStands; _hcOn = false; _hcDownAt = -1f; if (pl == null || stands) return;
            try { pl.controller.m_CharacterController.enabled = true; } catch { } ZeroFall(pl);
            var g = TinyG; Log.LogInfo("[Tiny] she " + (down ? "puts you down" : "lets go of you")); if (!down || g is null || g == null) return;
            // before her, or beside her, where there is room to stand
            pl.Warp(HcSpot(g)); ZeroFall(pl); TinyPassSoon();
        }

        private static Vector3 HcSpot(Giantess g)
        {
            Vector3 at = g.GetPosition(), spot = at + g.transform.forward * 0.5f;
            foreach (float a in new[] { 0f, 40f, -40f, 90f, -90f, 180f }) { Vector3 p = at + Quaternion.Euler(0f, a, 0f) * g.transform.forward * 1.1f; p.y = TmFloor(p, at.y + 0.6f); if (!TmClear(g, at, p)) continue; spot = p; break; }
            spot.y = TmFloor(spot, at.y + 0.6f) + 0.03f; return spot;
        }

        /// <summary>Update, while she sets you down: at the bottom you are on your own feet, then she straightens up.</summary>
        private void HcDownTick(PlayerDriver pl)
        {
            float t = Time.time - _hcDownAt;
            if (!_hcStands)
            {
                ZeroFall(pl); if (t < HcDownLen) return;
                _hcStands = true; pl.Warp(_hcDownTo); try { pl.controller.m_CharacterController.enabled = true; } catch { } ZeroFall(pl); TinyPassSoon(); Sig("Press", 0.25f);
            }
            if (t >= HcDownLen + HcUpLen) { _hcOn = false; _hcDownAt = -1f; }
        }

        /// <summary>LateUpdate, on top of the animation: her arms under your back and knees, and you in them.</summary>
        private void HcPose(Giantess g)
        {
            if (!_hcOn) return;
            var an = g.animator; var pl = PlayerDriver.LocalPlayer; var cam = Camera.main; if (pl == null || cam == null) return;
            float w = Mathf.SmoothStep(0f, 1f, (Time.time - _hcAt) / 0.6f); Vector3 f = g.transform.forward, r = g.transform.right;
            Transform ul = an.GetBoneTransform(HumanBodyBones.LeftUpperArm), ur = an.GetBoneTransform(HumanBodyBones.RightUpperArm); if (ul == null || ur == null) return;
            _hcKissK = Mathf.MoveTowards(_hcKissK, LvLean, 3f * Time.deltaTime); _hcHugK = Mathf.MoveTowards(_hcHugK, LvHugK, 3f * Time.deltaTime); float kiss = _hcKissK, hug = _hcHugK, low = 0f, td = Time.time - _hcDownAt;
            if (_hcDownAt >= 0f)
            {   // bent down from the hips, her arms with her; then up again, her arms back to rest
                low = Mathf.SmoothStep(0f, 1f, td / (HcDownLen * 0.9f)) * (1f - Mathf.SmoothStep(0f, 1f, (td - HcDownLen) / HcUpLen)); w *= 1f - Mathf.SmoothStep(0f, 1f, (td - HcDownLen) / (HcUpLen * 0.8f));
                void Bend(HumanBodyBones b, float a) { var x = an.GetBoneTransform(b); if (x != null) x.rotation = Quaternion.AngleAxis(a * low, r) * x.rotation; }
                Bend(HumanBodyBones.Spine, 26f); Bend(HumanBodyBones.Chest, 16f); Bend(HumanBodyBones.Neck, -6f);
            } if (kiss > 0f) LvBend(an, r, f, kiss);
            YtPose(g, out float toss, out float high); HcArm(an, true, f, -r, w, kiss + toss - 0.7f * low); HcArm(an, false, f, r, w, kiss + toss - 0.7f * low); if (_hcStands) return;
            // you lie across both her arms, before the middle of her, your eyes as high as her shoulders: her face is right above you
            Vector3 eye = (ul.position + ur.position) * 0.5f + (f * 0.4f - r * 0.03f + Vector3.up * 0.02f) * _szMul;
            if (kiss > 0f) { var hd = an.GetBoneTransform(HumanBodyBones.Head); if (hd != null) eye = Vector3.Lerp(eye, hd.position + (f * LvGap + Vector3.up * 0.045f) * _szMul, kiss); }   // (she lifts you up, face to face)
            if (hug > 0f) eye -= (f * _lpPull + Vector3.up * (0.1f + 0.006f * Mathf.Sin(Time.time * 2.2f))) * (_szMul * hug);   // (close to her chest)
            if (hug > 0f)
            {   // both her arms round you, as in her hug in the lap: one hand on your back, the other below it (at different heights: they don't cross through each other)
                HcHold(an, false, eye + f * 0.2f - Vector3.up * 0.34f - r * 0.05f, f, r, hug * w); HcHold(an, true, eye + f * 0.2f - Vector3.up * 0.64f + r * 0.03f, f, -r, hug * w);
            }
            eye += Vector3.up * high;   // (in the air: PokeRunner.TallToss.cs)
            Vector3 body = eye - (cam.transform.position - pl.transform.position);
            if (_hcDownAt >= 0f) body = Vector3.Lerp(body, _hcDownTo, Mathf.SmoothStep(0f, 1f, (td - 0.25f) / (HcDownLen - 0.3f)));
            pl.transform.position = Vector3.Lerp(_hcFrom, body, w);
        }
        private void HcHold(Animator an, bool left, Vector3 at, Vector3 fwd, Vector3 outward, float w)
        {
            HugArm(an, left, at, -fwd, (-outward + Vector3.up * 0.2f + fwd * 0.1f).normalized, Vector3.zero, w);
            var up = an.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm); var lo = an.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm); var ha = an.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (up != null && lo != null && ha != null) SwingElbow(up, lo, ha, outward + Vector3.down * 0.7f, w);   // (elbows out to the side, clear of her body)
        }

        /// <summary>Upper arm down beside her body, elbow a little out, forearm straight forward, palm up. (Worked out from the elbow, so that nothing goes through her.)</summary>
        private static void HcArm(Animator an, bool left, Vector3 fwd, Vector3 outward, float w, float lift)
        {
            Transform B(HumanBodyBones l, HumanBodyBones r) => an.GetBoneTransform(left ? l : r);
            Transform up = B(HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm), lo = B(HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm), ha = B(HumanBodyBones.LeftHand, HumanBodyBones.RightHand), mid = B(HumanBodyBones.LeftMiddleProximal, HumanBodyBones.RightMiddleProximal), index = B(HumanBodyBones.LeftIndexProximal, HumanBodyBones.RightIndexProximal), little = B(HumanBodyBones.LeftLittleProximal, HumanBodyBones.RightLittleProximal) ?? B(HumanBodyBones.LeftRingProximal, HumanBodyBones.RightRingProximal);
            if (up == null || lo == null || ha == null || mid == null || index == null || little == null) return;
            Vector3 a0 = mid.position - ha.position, palm = Vector3.Cross(index.position - little.position, a0) * (left ? 1f : -1f); if (a0.sqrMagnitude < 1e-10f || palm.sqrMagnitude < 1e-14f) return;
            float a = (lo.position - up.position).magnitude, b = (ha.position - lo.position).magnitude; Vector3 along = (fwd - outward * 0.55f).normalized;
            Vector3 elbow = up.position + (Vector3.down + outward * 0.42f + fwd * 0.12f).normalized * a, wrist = elbow + (fwd - outward * 0.12f + Vector3.up * (0.06f + 0.6f * lift)).normalized * b;
            Quaternion want = Quaternion.LookRotation(along + Vector3.up * 0.5f * lift, Vector3.up - outward * 0.7f) * Quaternion.Inverse(Quaternion.LookRotation(a0, palm)) * ha.rotation;   // palms up, a little towards each other
            up.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(lo.position - up.position, elbow - up.position), w) * up.rotation;
            lo.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(ha.position - lo.position, wrist - elbow), w) * lo.rotation;
            // the turn of the palm runs down the whole forearm, as in a real one: all of it in the wrist looked wrung out
            Vector3 fore = (ha.position - lo.position).normalized; Quaternion by = want * Quaternion.Inverse(ha.rotation); if (by.w < 0f) by = new Quaternion(-by.x, -by.y, -by.z, -by.w);
            float twist = Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(Vector3.Dot(new Vector3(by.x, by.y, by.z), fore), by.w) * Mathf.Rad2Deg);
            lo.rotation = Quaternion.AngleAxis(twist * 0.55f * w, fore) * lo.rotation;
            ha.rotation = Quaternion.Slerp(ha.rotation, want, w);
        }
    }
}
