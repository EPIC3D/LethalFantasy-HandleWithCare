using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo gets to know the bottles: after two of a kind she knows it, and has something to say about it. What she doesn't care for she turns down while she isn't fond enough of you just now
    /// (pat her, or offer it a third time: then she gives in, or, not fond of you at all, pushes you away); after each bottle she needs a moment, and a third within three minutes is too many, unless it is one she likes (those don't count). Pouring asks nobody. Left to herself she tries what is new, or goes for what she likes,
    /// often two that go together, one right after the other (KnPairs). Kept in a small file beside the settings.
    /// </summary>
    public partial class PokeRunner
    {
        private const int KnKnown = 2, KnMost = 2; private const float KnRest = 20f, KnMinutes = 180f, KnPat = 4f, KnWorks = 60f, KnPlead = 60f;   // so many of a kind; given in KnMinutes seconds; seconds after a drink; of patting for one step; a bottle works; offers belong together
        private static readonly int[] _knCount = new int[1 + (int)Potion.Sneeze]; private static readonly float[] _knLearnt = new float[1 + (int)Potion.Sneeze]; private static bool _knRead;
        private readonly List<float> _knGiven = new List<float>(); private bool _knYours; private float _knNext, _knSoft, _knPat, _knNoAt, _knLook, _knWantTill, _knLastAt = -999f, _knAskAt = -999f; private int _knAsks; private Potion _knAsk, _knLast, _knWant; private bool _knFond; private (string, DialogueExpression)[] _knLine;
        private bool KnCool => Time.time < _knNext; private bool KnWanting => _knWant != Potion.None && Time.time < _knWantTill;
        private void KnReset() { LoveEnd(); _knGiven.Clear(); _knYours = false; _knNext = _knSoft = _knPat = 0f; _dpThen = _knWant = _knOne = _knLast = _knAsk = Potion.None; _knAsks = 0; _knLine = null; _knLastAt = -999f; }

        // ---------------------------------------------------------------- what she remembers
        private static string _knFile; private static string KnFile => _knFile ??= Settings.PathOf(".potions.txt");
        private static void KnRead()
        {
            if (_knRead) return; _knRead = true; var inv = System.Globalization.CultureInfo.InvariantCulture;
            try
            {
                if (File.Exists(KnFile)) foreach (var l in File.ReadAllLines(KnFile))
                {
                    var p = l.Split(' '); if (p.Length != 3 || !System.Enum.TryParse(p[0], out Potion k) || k <= Potion.None || (int)k >= _knCount.Length) continue;
                    if (int.TryParse(p[1], out int n)) _knCount[(int)k] = n; if (float.TryParse(p[2], System.Globalization.NumberStyles.Float, inv, out float f)) _knLearnt[(int)k] = Mathf.Clamp(f, 0f, 2f);
                }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Knows] " + e.Message); }
        }
        private static void KnSave()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            try { File.WriteAllLines(KnFile, Enumerable.Range(1, _knCount.Length - 1).Where(i => _knCount[i] > 0).Select(i => string.Format(inv, "{0} {1} {2:0.0}", (Potion)i, _knCount[i], _knLearnt[i]))); } catch (System.Exception e) { Plugin.Log.LogWarning("[Knows] " + e.Message); }
        }
        private static bool KnKnows(Potion k) { KnRead(); return k != Potion.None && k <= Potion.Sneeze && _knCount[(int)k] >= KnKnown; }

        /// <summary>What she thinks of it, below 0: rather not. Her own taste, and what you did while it worked.</summary>
        private float KnLikes(Potion k)
        {
            KnRead(); float own;
            switch (k)
            {
                case Potion.Grow: own = 2f; break;
                case Potion.Rainbow: own = 1.5f; break;
                case Potion.Glow: case Potion.Love: own = 1f; break;
                case Potion.Brisk: own = 0.5f; break;
                case Potion.Sleepy: own = TinyLate ? 2f : 0.2f; break;
                case Potion.Tickle: own = -0.4f; break;
                case Potion.Surprise: own = -0.4f; break;
                case Potion.Hiccup: own = -1f; break;
                case Potion.Sneeze: own = -1.2f; break;
                case Potion.Shrink: own = -1.5f; break;
                default: return 0f;
            }
            return own + _knLearnt[(int)k];
        }
        private bool KnLoves(Potion k) => KnKnows(k) && KnLikes(k) >= 1f;   // as many as you like
        private bool KnDislikes(Potion k) => KnKnows(k) && KnLikes(k) < 0f;

        /// <summary>One more of it, drunk or poured (from PotionTaken).</summary>
        private void KnTaken(Potion k)
        {
            _much[(int)k] = 0; if (k == Potion.None || k > Potion.Sneeze) return; KnRead(); _knLast = k; _knLastAt = Time.time; _knPat = 0f; int n = ++_knCount[(int)k]; KnSave();
            if (n == KnKnown) { Found("palate"); Log.LogInfo($"[Knows] she knows it now: {k} ({KnLikes(k):0.0})"); }
        }

        // two she takes one right after the other; the growing one always last (big, she no longer goes for bottles)
        private static readonly (Potion one, Potion two)[] KnPairs = { (Potion.Rainbow, Potion.Grow), (Potion.Glow, Potion.Grow), (Potion.Brisk, Potion.Grow), (Potion.Love, Potion.Grow), (Potion.Hiccup, Potion.Grow), (Potion.Rainbow, Potion.Glow), (Potion.Love, Potion.Sleepy) };
        private Potion _knOne;   // the first of a pair she has in mind
        private bool _knHand, _knSelf, _knLoveHers;   // she took this one by herself; being in love is her own doing (took it, or knew what she drank)
        /// <summary>The last sip is down (not when poured).</summary>
        private void KnDrunk(Potion k)
        {
            float now = Time.time; _knNext = now + KnRest; bool yours = _knYours; _knYours = false; _knSelf = !yours; _knHand = yours; if (k == Potion.Love || k == Potion.Surprise) _knLoveHers = !yours || KnKnows(k); _knWant = Potion.None; if (yours) { if (!KnLoves(k)) _knGiven.Add(now); return; }
            // she helped herself: and now a second one that goes with it?
            bool plan = _knOne == k; _knOne = Potion.None; if (Tall || !KnKnows(k) || !plan && Random.value > 0.6f) return;   // (3 m tall one is enough)
            var with = KnPairs.Where(p => p.one == k && KnKnows(p.two) && KnLikes(p.two) >= 0f).ToList(); if (with.Count == 0) return;
            _knWant = with[Random.Range(0, with.Count)].two; _knWantTill = now + 60f; _knLook = now + 2f; Log.LogInfo($"[Knows] and one more on top of {k}: {_knWant}");
        }

        /// <summary>Update, from PotionTick. Your hand on her head: she is fonder of you, and of what works in her just now.</summary>
        private void KnTick()
        {
            float now = Time.time; _knSoft = Mathf.Max(0f, _knSoft - Time.deltaTime / 120f); if (_knGiven.Count > 0) _knGiven.RemoveAll(t => now - t > KnMinutes);
            if (!_tpTouch) return; _knPat += Time.deltaTime; if (_knPat < KnPat) return; _knPat = 0f;
            _knSoft = Mathf.Min(3f, _knSoft + 1f); if (_knGiven.Count > 0) _knGiven.RemoveAt(0);
            int i = (int)_knLast; if (i > 0 && now - _knLastAt < KnWorks && _knLearnt[i] < 2f) { _knLearnt[i] = Mathf.Min(2f, _knLearnt[i] + 0.4f); KnSave(); Log.LogInfo($"[Knows] nicer with your hand on her head: {_knLast} ({KnLikes(_knLast):0.0})"); }
        }

        // ---------------------------------------------------------------- you offer her one
        private static (string, DialogueExpression) KnL(string key, DialogueExpression e) => ("AKIPO_DIALOGUE_" + key, e);

        /// <summary>What she says to a bottle she knows and takes.</summary>
        private (string, DialogueExpression)[] KnYes(Potion k)
        {
            switch (k)
            {
                case Potion.Tickle: return new[] { KnL("FOOTGRAB_GRAB_FOOT_2", DialogueExpression.Happy) };   // Don't you know how ticklish I am?
                case Potion.Grow: return new[] { KnL("CRUCIBLE_START_15", DialogueExpression.Happy), KnL("GROW_END_21_3", DialogueExpression.Smug), KnL("CRUCIBLE_GRAB_15", DialogueExpression.Glowing) };   // There it is… I hope it makes me bigger / Buuut… no reason I can't grow a little bit bigger / It's so delicious, I can taste it already
                case Potion.Glow: return new[] { KnL("RECOIL_START_4", DialogueExpression.Smile), KnL("CRUCIBLE_START_11", DialogueExpression.Glowing) };   // What a pretty glow… / Oh my… that glow feels warm and incredible
                case Potion.Love: return new[] { KnL("EVENT_FMASSAGE_IDLE_HIGHTENSION_4", DialogueExpression.Embarrased), KnL("BLESSING_CHEST_4", DialogueExpression.Smug) };   // I'm starting to think you really like teasing me… / I always had a suspicion about you, and that confirms it… hehehe
                case Potion.Sleepy: return new[] { TinyLate ? KnL("IDLE_NIGHTTIME_7", DialogueExpression.Smile) : KnL("LEVELSTART_DUSK_FIRST_1_2", DialogueExpression.Smile) };   // Such a cozy night / But I'm not tired if you're not
                case Potion.Brisk: return new[] { KnL("LEVELSTART_LONGDAY_REPEAT10_1_2", DialogueExpression.Happy) };   // So much space for me to stretch out!
                case Potion.Shrink: return new[] { KnL("IDLE_STARING_6", DialogueExpression.NeutralTilt), KnL("HOUSE_ARRIVE_11_1", DialogueExpression.Happy) };   // Hard to believe I was so much smaller, isn't it? / Hehehe… looks like we're both changing sizes
                case Potion.Hiccup: return new[] { KnL("RECOIL_START_REPEAT_8", DialogueExpression.Embarrased) };   // What's th… oh not again…
                case Potion.Rainbow: return new[] { KnL("RECOIL_START_1", DialogueExpression.Happy) };   // Oh? What a lovely color…
                case Potion.Surprise: return new[] { KnL("EVENT_FMASSAGE_MINIGAME_STEPHARDER_START_11", DialogueExpression.NeutralTilt) };   // Are you sure? I hope you know what you're doing…
                case Potion.Sneeze: return new[] { KnL("HOUSE_ARRIVE_REPEAT_8_1", DialogueExpression.Smug) };   // Look at you, so eager to make the size difference between us even bigger
                default: return null;
            }
        }
        /// <summary>…and turns down.</summary>
        private static (string, DialogueExpression)[] KnNo(Potion k)
        {
            switch (k)
            {
                case Potion.Tickle: return new[] { KnL("FOOTGRAB_GRAB_OTHERLEG_5", DialogueExpression.Embarrased) };   // Stop it! You're tickling me too much!
                case Potion.Shrink: return new[] { KnL("WALKING_WARN_SURVIVE_10_2", DialogueExpression.NeutralTilt) };   // We don't want a setback, do we?
                case Potion.Sneeze: return new[] { KnL("EVENT_FMASSAGE_SHIELDBROKE_REPEAT_1_2", DialogueExpression.Embarrased) };   // But you still need to be careful cause I don't want to harm you, all right?
                case Potion.Surprise: return new[] { KnL("ATTACK_STOMP_DODGE_4_3", DialogueExpression.NeutralTilt) };   // Either way, I'll forgive you for now. But no more surprises, please
                default: return new[] { KnL("RECOIL_START_REPEAT_10", DialogueExpression.Embarrased), KnL("WALKING_WARN_SURVIVE_5_2", DialogueExpression.NeutralTilt) };   // Not again… / I don't want this to repeat
            }
        }
        private static readonly (string, DialogueExpression)[] KnMuch = { KnL("STATUE_ATTACK_REPEAT_3_1", DialogueExpression.NeutralTilt), KnL("ANGRY_REPEAT_4", DialogueExpression.NeutralTilt), KnL("WALKING_WARN_SURVIVE_2_2", DialogueExpression.NeutralTilt) };   // You're starting to make this look like a habit… and not a good one / Feels like you might be doing this on purpose / I don't want this to be a habit

        /// <summary>From CupGive: does she take it? (No: the bottle stays in your hand.)</summary>
        private bool KnTakes(Giantess g, Potion k)
        {
            _knLine = null; _knYours = false; if (k == Potion.None) return true; float now = Time.time; if (now < _knNoAt) return false;
            if (KnCool) { _knNoAt = now + 1.5f; TinyShake(0.8f, 1f); return false; }
            if (now - _knAskAt > KnPlead || _knAsk != k) _knAsks = 0; _knAsk = k; _knAskAt = now; _knAsks++;
            if (_knGiven.Count >= KnMost && !KnLoves(k)) { KnRefuse(g, KnMuch, $"{_knGiven.Count} of them in {KnMinutes / 60f:0} minutes", _knAsks >= 3); return false; }
            bool knows = KnKnows(k);
            if (knows && KnLikes(k) < 0f && now >= _poLove)
            {
                float fond = 0.5f * AffectionOf(CharacterType.Akipo) + 0.17f * _knSoft - 0.35f * MoodLevel(g), need = 0.4f - 0.2f * KnLikes(k);
                if (fond < need)
                {
                    if (_knAsks < 3 && KnLikes(k) <= -0.8f && Random.value < (_knAsks == 1 ? 0.25f : 0.65f) && HtTossTry(g, KnNo(k))) { Log.LogInfo($"[Knows] no, thank you: {k}, offer {_knAsks}"); return false; }
                    if (_knAsks < 3) { KnRefuse(g, KnNo(k), $"{k}, offer {_knAsks}; fond {fond:0.00}, needs {need:0.00}"); return false; }
                    if (fond < need - 0.3f) { KnRefuse(g, KnNo(k), $"{k}, offer {_knAsks}; fond only {fond:0.00}, needs {need:0.00}", true); return false; }   // (fond enough of you: she gives in; else a push)
                    _knLine = One(Random.value < 0.5f ? "AKIPO_DIALOGUE_GROW_END_36_1" : "AKIPO_DIALOGUE_STATUE_WARNING_REPEAT_2_2", DialogueExpression.Smile); Log.LogInfo($"[Knows] {k}: you ask again and again, she gives in");   // Okay, this has to be the last time / But this is the last time, probably
                }
            }
            if (knows && _knLine == null) { _knLine = KnYes(k); Log.LogInfo($"[Knows] she knows this one: {k} ({KnLikes(k):0.0})"); }
            _knAsks = 0; _knYours = true; return true;
        }
        private (string, DialogueExpression)[] KnThanks() { var l = _knLine; _knLine = null; return l; }

        private void KnRefuse(Giantess g, (string, DialogueExpression)[] lines, string why, bool push = false)
        {
            push &= !_siOn && _szMul == 1f && !TinyInArms && !_youSmall; _knNoAt = Time.time + (push ? 6f : 2.5f); Log.LogInfo("[Knows] no, thank you: " + why); SayIdle(CharacterType.Akipo, lines, true);
            if (push) { _knAsks = 0; TinyLifeEnd(); _tlRun = StartCoroutine(PushRun(g)); return; }
            if (!_siOn && _szMul == 1f) { TinyLifeEnd(); TinyGesture(g, MoNo(), ExpressionEnum.Serious, ExpressionEnum.MouthI, faceYou: true); }
            TinySmile(ExpressionEnum.Serious, ExpressionEnum.MouthI, 2.5f); TinyShake(1.3f, 2f);
        }

        // ---------------------------------------------------------------- left to herself
        /// <summary>Before she looks round: something she likes this time, or something new?</summary>
        private void KnChoose() { int known = 0; for (int i = 1; i < _knCount.Length; i++) if (KnKnows((Potion)i)) known++; _knFond = known >= 2 && Random.value < 0.65f; _knOne = Potion.None; if (KnWanting || Tall || !_knFond || Random.value > 0.6f) return;
            var both = KnPairs.Where(p => KnKnows(p.one) && KnKnows(p.two) && KnLikes(p.one) >= 0f && KnLikes(p.two) >= 0f).ToList(); if (both.Count > 0) { _knOne = both[Random.Range(0, both.Count)].one; Log.LogInfo($"[Knows] she feels like two of them, {_knOne} first"); }
        }

        /// <summary>How much she is drawn to this thing (in metres); below -50: not at all.</summary>
        private float KnUrge(string name)
        {
            var k = PotionIn(name); if (KnWanting) return k == _knWant ? 0f : -99f;
            if (Tall && k == Potion.Grow) return -99f;   // (or she would stay big for ever)
            if (k == Potion.None) return 0f; if (!KnKnows(k)) return _knFond ? 0f : 4f;
            if (k == _knOne) return 20f; float likes = KnLikes(k); return likes < 0f ? -99f : _knFond ? 2f + 3f * likes : likes;
        }

        /// <summary>What she says before it, if she knows it.</summary>
        private (string, DialogueExpression)[] KnWants(string name)
        {
            var k = PotionIn(name); if (!KnKnows(k)) return null; Log.LogInfo($"[Knows] she goes for one she knows: {k} ({KnLikes(k):0.0}){(KnWanting ? ", the second one" : "")}");
            return k == Potion.Grow && Random.value < 0.6f ? One(Random.value < 0.5f ? "AKIPO_DIALOGUE_GROW_END_51_1" : "AKIPO_DIALOGUE_GROW_END_55_2", DialogueExpression.Smug) : KnYes(k);   // I told myself this was going to be the last time / I don't know what it is, I just need to be bigger
        }
    }
}
