using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    public partial class PokeRunner
    {
        // ---------------------------------------------------------------- warming her up: patient caresses open up more of her
        //  head -> face -> feet/legs + arms/tummy -> (Red, Blue) chest -> (Red only, last) butt
        //  Red:  a little patience at each step.
        //  Blue: much slower, and a single mistake (anything that annoys her) and it all starts over.
        //  Akipo: chest and butt stay a no-go, but once fully warmed up she is a bit more patient about them.

        // strokes needed at each step (a headpat ~1, a body/foot caress ~0.5)
        private static float NiceNeed(CharacterType ch) => ch == CharacterType.BlueTwin ? 20f : 6f;

        // Akipo from affection level 7: the role you chose for her decides what she allows (and what she craves).
        private const int AkipoCloseLevel = 7;
        private static SettingsPref.AffectionTitle? AkipoRole()
        {
            try
            {
                if (SettingsPref.GetAffectionLevelPref(CharacterLevelType.Akipo) < AkipoCloseLevel) return null;
                return SettingsPref.GetAffectionTitlePref(CharacterType.Akipo);
            }
            catch { return null; }
        }

        /// <summary>The spot she craves (asks for sooner, enjoys twice as much), if any.</summary>
        private static Spot? CravedSpot(CharacterType ch)
        {
            if (ch != CharacterType.Akipo) return null;
            switch (AkipoRole())
            {
                case SettingsPref.AffectionTitle.Goddess: return Spot.Foot;     // her feet, worshipped
                case SettingsPref.AffectionTitle.Maiden: return Spot.Face;      // a caress on her cheek
                case SettingsPref.AffectionTitle.Caretaker: return Spot.Tummy;  // her arms stroked
                default: return null;
            }
        }

        /// <summary>No mistakes allowed: Blue always, Akipo as your Goddess.</summary>
        private static bool Unforgiving(CharacterType ch) => ch == CharacterType.BlueTwin || (ch == CharacterType.Akipo && AkipoRole() == SettingsPref.AffectionTitle.Goddess);

        private static float NiceOf(Mood m, Spot s) => m.niceAmt.TryGetValue((int)s, out var v) ? v : 0f;
        private static bool NiceDone(Mood m, CharacterType ch, Spot s) => NiceOf(m, s) >= NiceNeed(ch)
            || (s == Spot.Face && ch == CharacterType.Akipo && AkipoRole() == SettingsPref.AffectionTitle.Maiden);   // as your Maiden her face is always yours

        /// <summary>0 nothing yet, 1 head, 2 face, 3 feet/legs and arms/tummy, 4 chest, 5 butt.</summary>
        private static int WarmStage(Mood m, CharacterType ch)
        {
            if (!NiceDone(m, ch, Spot.Head)) return 0;
            if (!NiceDone(m, ch, Spot.Face)) return 1;
            if (!(NiceDone(m, ch, Spot.Foot) || NiceDone(m, ch, Spot.Leg)) || !NiceDone(m, ch, Spot.Tummy)) return 2;
            if (!NiceDone(m, ch, Spot.Chest)) return 3;
            if (!NiceDone(m, ch, Spot.Butt)) return 4;
            return 5;
        }

        private const int EarStrokesNeeded = 4;   // caresses of her ear
        private static bool ChestWelcome(Mood m, CharacterType ch, bool held = false)
        {
            // in her hand (the Twins): a headpat and a caress of her face are enough – her chest is right there
            if (held && (ch == CharacterType.RedTwin || ch == CharacterType.BlueTwin)) return WarmStage(m, ch) >= 2 && m.earStrokes >= EarStrokesNeeded;   // …and her ear
            if (held && ch == CharacterType.Akipo) return WarmStage(m, ch) >= 2 && m.earStrokes >= EarStrokesNeeded && AkipoRole() != null;   // Akipo too, in her hand
            if (WarmStage(m, ch) < 3) return false;
            if (ch == CharacterType.RedTwin || ch == CharacterType.BlueTwin) return true;
            return ch == CharacterType.Akipo && AkipoRole() != null;   // every close role allows her chest
        }
        private static bool ButtWelcome(Mood m, CharacterType ch)
        {
            if (WarmStage(m, ch) < 4) return false;
            if (ch == CharacterType.RedTwin) return true;
            var role = AkipoRole();
            return ch == CharacterType.Akipo && (role == SettingsPref.AffectionTitle.Goddess || role == SettingsPref.AffectionTitle.Maiden);   // Mommy, Caretaker: no
        }

        private static void AddNice(Mood m, Spot s, float amount, CharacterType ch = CharacterType.None)
        {
            if (CravedSpot(ch) == s) amount *= 2f;
            m.niceAmt[(int)s] = NiceOf(m, s) + amount;
        }

        /// <summary>Something annoyed her. Blue: the warm-up is gone, start over.</summary>
        private static void WarmMistake(Giantess g, Mood m)
        {
            if (g?.dialogue == null || !Unforgiving(g.dialogue.character) || m.niceAmt.Count == 0) return;
            m.niceAmt.Clear(); m.niceAt.Clear(); m.goodwill = 0f;
            Plugin.Log?.LogInfo($"[Warm] {g.dialogue.character}: one mistake – the warm-up starts over");
        }

        /// <summary>A welcome touch on her chest or butt: she enjoys it.</summary>
        private void IntimateLiked(Giantess g, Mood m, bool butt)
        {
            AddNice(m, butt ? Spot.Butt : Spot.Chest, 1f, g.dialogue != null ? g.dialogue.character : CharacterType.None);
            m.niceAt[(int)(butt ? Spot.Butt : Spot.Chest)] = Time.time;
            if (!butt) { ChestLiked(g, m); return; }
            m.annoyance = Mathf.Max(0f, m.annoyance - 0.5f);
            m.madPokes = 0;
            try
            {
                g.expressionManager.eyeOverride.SetEvent("happy eyes");
                g.expressionManager.mouthOverride.SetEvent("shy mouth");
            }
            catch { }
            m.showing = true; m.clearAt = Time.time + _reactionSeconds.Value * 1.5f;
            _lastLevel[g] = -2;
            RaceHeart(g, false);
            Log.LogInfo($"[Warm] {g.dialogue?.character}: butt welcome (fully warmed up)");
        }
    }
}
