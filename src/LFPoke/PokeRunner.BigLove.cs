using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Akipo at her usual size, in love (a barrel with that bottle in it, PokeRunner.BigPotion.cs): she comes after you, takes you up on her palms without being asked (what she touches on her way breaks, the house you hide in as well), and kisses you, row after row; now and then a hug. Her lips are big:
    /// the hearts they leave on your view are, too, and it gets wetter with every kiss, the game's own water before your eyes (the hug wipes most of it off). She does not put you down until it wears off; then it dawns on her. Sleepy as well: she lies down instead. Prefix _bl.
    /// </summary>
    public partial class PokeRunner
    {
        private bool _blOn, _blHeld, _blShame; private float _blTry, _blNext, _blShyTill = -9f, _blWet, _blWetAt, _blDrawn; private int _blScene;
        private float _blStood, _blSpeaks;
        internal const float BlStop = 0.48f; private const float BlSet = 0.63f, BlFar = 0.95f, BlWetKiss = 0.055f, BlDry = 30f;   // hip heights: how near she comes, from where on she takes you up (else she comes on), and from where if there is no way nearer; how much wetter a kiss makes it; seconds till dry
        internal bool BlTakes(Giantess g) => _blOn && !(_bdG is null) && _bdG == g;
        private float BlReach => Time.time - _blStood > 3f ? BlFar : BlSet;
        private bool BlFollows => _blOn && !_blHeld && !GpOn && _gpWait == null;
        private void BlReset() { _blOn = _blHeld = _blShame = false; _blShyTill = -9f; _blThrough = false; BlSoft(); }

        /// <summary>From BdTick.</summary>
        private void BlTick(Giantess g, PlayerDriver pl, float now)
        {
            bool on = now < _bdLove && now >= _bdSleepy && !_itOn && !_blShame;
            if (!_blOn)
            {
                if (!on || _bdKind != Potion.None) return; if (now < _blSpeaks && (now > _blSpeaks - 13f ? DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress : true)) return;   // (she finishes what she has to say first)
                _blOn = true; _blHeld = false; _blTry = _blStood = now + 0.5f; _blScene = 0; _loRows = 0; _loSayAt = Mathf.Max(_loSayAt, now + 14f); Found("lovehuge"); Log.LogInfo($"[Love] big and in love, for {_bdLove - now:0} s");
            }
            if (!on)
            {
                _blOn = false; BlSoft(); Log.LogInfo("[Love] it wears off (big)"); if (_blHeld && GpOn && _gpG == g) { _blShame = true; StartCoroutine(BlShameRun(g)); } else _blHeld = false;
                return;
            }
            _niNo = Mathf.Max(_niNo, now + 5f);
            BlBreaks(g, pl, now);
            if (GpOn)
            {
                if (_gpG == g && !_blHeld) { _blHeld = true; _bdLove = Mathf.Max(_bdLove, now + 45f); _blNext = now + 7f; _loSayAt = Mathf.Max(_loSayAt, now + 12f); Log.LogInfo("[Love] she has you"); }
                return;
            }
            if (_blHeld) { _blHeld = false; _blTry = now + 2f; }
            if (Walking(g)) _blStood = now; bool far = Flat(pl.transform.position - g.GetPosition()).magnitude > BlReach * HipUnit(g); if (far && _gpWait == g && !Walking(g)) _gpWait = null;   // (you have moved on while she stopped: after you)
            if (!(_baG is null)) return;   // (she drinks, or lies there)
            if (now < _blTry || far || _gpWait != null || InputTaken) return; _blTry = now + 0.5f; if (!GpCan(g)) return;
            if (_destroyWhenGrown || !BlHidden(g, pl)) { GpStart(g); return; }
            if (now > _blHideSay) { _blHideSay = now + 15f; Log.LogInfo("[Love] you hide, and houses don't break here: she waits"); SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_IDLE_INSIDEBUILDING_6", DialogueExpression.Smug), true); }   // You're not hiding from me, are you?
        }

        /// <summary>On her way to you, and as she bends down for you: what she touches breaks. Her hand comes through the roof over you, too.</summary>
        private void BlBreaks(Giantess g, PlayerDriver pl, float now)
        {
            if (!_destroyWhenGrown) return; if (_blHardG is null || !_hardened.Contains(g)) { _blHardG = g; if (_hardened.Add(g)) HardenColliders(g); }   // (the game's normal strength, as in a mission)
            if (_gpStep != Gp.Grab) _blThrough = false; if (_blThrough || _gpStep != Gp.Grab || _gpOnHer || now - _gpAt < 0.8f) return; _blThrough = true; if (!BlHidden(g, pl)) return;
            foreach (var h in _blHouses) try { h.Apply5Force(DestructibleUtils.DestructibleAdditionalVariables.CreateSimpleExplosion()); } catch (System.Exception e) { Log.LogWarning("[Love] the house: " + e.Message); }
            CameraShake.Shake(0.5f, 0.5f); Sig("Jolt", 0.6f); Log.LogInfo($"[Love] her hand comes through: {string.Join(", ", _blHouses.ConvertAll(h => h.name))}");
        }

        private readonly List<DestructibleParent> _blHouses = new List<DestructibleParent>(); private float _blHideSay; private bool _blThrough; private Giantess _blHardG;
        internal static bool BlHard(Giantess g) => Instance != null && !(Instance._blHardG is null) && Instance._blHardG == g;
        /// <summary>The lobby's soft body again (unless she has grown meanwhile: then that sees to it).</summary>
        private void BlSoft() { var g = _blHardG; _blHardG = null; if (g != null && !IsGrown(g) && _hardened.Remove(g)) SoftenColliders(g); } private static readonly RaycastHit[] BlHits = new RaycastHit[64];
        /// <summary>Is a house over you, or between you and her? (Only what can break; crates and fences don't count.)</summary>
        private bool BlHidden(Giantess g, PlayerDriver pl)
        {
            _blHouses.Clear(); float u = HipUnit(g); Vector3 you = pl.transform.position + Vector3.up, at = g.GetPosition();
            void Look(Vector3 to)
            {
                Vector3 d = to - you; int n = Physics.RaycastNonAlloc(you, d.normalized, BlHits, d.magnitude, ~LayerMask.GetMask("Item", "ItemColliders"), QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++) { var h = BlHits[i].collider.GetComponentInParent<DestructibleParent>(); if (h != null && !h.undestructible && !_blHouses.Contains(h) && StompBounds(h, out _)) _blHouses.Add(h); }
            }
            Look(you + Vector3.up * 15f); Look(at + Vector3.up * 0.35f * u); Look(at + Vector3.up * 0.9f * u); return _blHouses.Count > 0;
        }

        /// <summary>From HandPlay, you on her palms. True: a kiss or a hug is going on.</summary>
        private bool BlPlay(Giantess g, float now, bool talk)
        {
            if (_lpHugAt >= 0f) { LpHugTick(g, now - _lpHugAt, talk); return true; }
            if (!_blOn) return true;   // (it is dawning on her)
            if (_gpArm < 1f || IsGrowing(g)) return false;
            LoveSay(); if (now < _blNext || _hpLift > 0f) return false;
            if (++_blScene % 5 != 0 || HipUnit(g) >= GpOneFrom) { int more = Random.Range(2, 5) + Mathf.Min(3, _loRows); HpKiss(more); _blNext = now + HpKissLen + PecksLen(more) + LoveGap(); if (_debug.Value) Log.LogInfo($"[Love] {more + 1} kisses (big), the view {_blWet:0.00} wet"); }
            else { _blNext = now + LpHugLen + LoveGap(); _lpHugAt = now; _lpPull = _lpPullTo = 0f; _lpPickAt = now + 0.6f; _lpPressed = false; PalmFace(ExpressionEnum.Smug, ExpressionEnum.MouthSmile, 2f); if (_debug.Value) Log.LogInfo("[Love] a hug (big)"); }
            return true;
        }

        /// <summary>What has she done! Down with you, and she can't look at you.</summary>
        private IEnumerator BlShameRun(Giantess g)
        {
            CharacterType A = CharacterType.Akipo; PalmFace(ExpressionEnum.Shock, ExpressionEnum.MouthO, 4f); AskHush(); SayIdle(A, One("AKIPO_DIALOGUE_GROW_END_28_1", DialogueExpression.Shocked), true);   // Woah… dizzy…
            for (float t = 0f; t < 2.6f && _blShame; t += Time.deltaTime) yield return null;
            if (GpOn) _gpWantDown = true; for (float t = 0f; t < 15f && GpOn && _blShame; t += Time.deltaTime) yield return null;
            _blHeld = false; if (!_blShame || g == null || _bdG != g) { _blShame = false; yield break; }
            for (float t = 0f; t < 0.7f; t += Time.deltaTime) yield return null;
            _blShyTill = Time.time + 9f; BdFace(ExpressionEnum.EmbarrasedMax, ExpressionEnum.MouthO, 9f);
            SayIdle(A, One("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_2_2", DialogueExpression.EmbarrasedMax), true);   // I wasn't prepared for how… intimate that was, t-that's all
            SayIdle(A, One("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_2_3", DialogueExpression.Embarrased), true);      // I just need a moment to calm myself
            for (float t = 0f; t < 9f && _blShame; t += Time.deltaTime) yield return null;
            _blShame = false;
        }
        /// <summary>0..1: her head down and turned away.</summary>
        private float BlShy { get { float left = _blShyTill - Time.time; return left <= 0f ? 0f : Mathf.SmoothStep(0f, 1f, left / 1.2f) * Mathf.SmoothStep(0f, 1f, (9f - left) / 0.8f); } }

        // ---------------------------------------------------------------- two kinds in one barrel
        private Potion _blCarry; private int _blCarryMuch; private float _blCarryTill; private bool _blCarrySmall;   // she shrinks: the other bottle works on her small self
        private static bool SizeOpposite(Potion a, Potion b) => a == Potion.Grow && b == Potion.Shrink || a == Potion.Shrink && b == Potion.Grow;
        /// <summary>Which of two works last: her size, then the sneeze (it changes yours), then sleep.</summary>
        private static int BrewRank(Potion k) => k == Potion.Grow || k == Potion.Shrink ? 4 : k == Potion.Sneeze ? 3 : k == Potion.Sleepy ? 2 : k == Potion.Surprise ? 0 : 1;
        /// <summary>The other bottle in it is taken, too; the surprise is settled here (never one that changes her size, nor the same as the first).</summary>
        private Potion MixTaken(Potion k, Potion with)
        {
            KnTaken(k); if (k != Potion.Surprise) return k; var of = new[] { Potion.Tickle, Potion.Glow, Potion.Love, Potion.Brisk, Potion.Hiccup, Potion.Rainbow }; do k = of[Random.Range(0, of.Length)]; while (k == with);
            Log.LogInfo("[Brew] a surprise: " + k); return k;
        }
        /// <summary>From PotionTick: she is small now, awake and free.</summary>
        private void CarryTick(float now)
        {
            if (_blCarry == Potion.None) return; if (!_blCarrySmall) { if (now > _blCarryTill) { _blCarry = Potion.None; return; } _blCarrySmall = true; }   // (small some other way, much later: not that one)
            if (_poKind != Potion.None || _dpThen != Potion.None || !TmFree()) return; var k = _blCarry; _blCarry = Potion.None; _much[(int)k] = _blCarryMuch;
            _poKind = k; _poStrong = true; _poAt = now + 2f; _poGiveUp = now + 180f; _poNoRoom = false; Log.LogInfo("[Brew] and the other bottle, now that she is small: " + k);
        }

        // ---------------------------------------------------------------- wet
        private void BlWetter(float big) { if (!_blHeld) return; _blWet = Mathf.Min(1f, _blWet + BlWetKiss * big); _blWetAt = Time.time; }

        /// <summary>OnGUI, only the drying; how it looks: UpdateWetDistort (PokeRunner.Reactions.cs).</summary>
        private void BigWetDries()
        {
            if (_blWet <= 0f || Event.current.type != EventType.Repaint) return; if (!InLobbyNow) { _blWet = 0f; return; }
            float now = Time.time, dt = Mathf.Clamp(now - _blDrawn, 0f, 0.1f); _blDrawn = now; if (!_blHeld || now - _blWetAt > 25f) _blWet = Mathf.Max(0f, _blWet - dt / BlDry);
        }
    }
}
