using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Akipo's headpat / lap / hug in free roam: she speaks in the role you chose for her after the game's own headpat
    /// (maiden, mother, caretaker, goddess). All of them the game's own lines; no role chosen yet: the common ones only.
    /// </summary>
    public partial class PokeRunner
    {
        private enum RoleMoment { PetStart, PetTalk, PetEnd, LapStart, LapTalk, HugStart, HugTalk, MassStart, MassTalk, PalmHold, KissAfter, Wake }

        private static (string, DialogueExpression)[] RoleLines(RoleMoment at)
        {
            SettingsPref.AffectionTitle title;
            try { title = SettingsPref.GetAffectionTitlePref(CharacterType.Akipo); } catch { return null; }
            const string E = "AKIPO_DIALOGUE_EVENT_";
            if (at >= RoleMoment.PalmHold)
            {   // in or on somebody's hands, after a kiss, waking up
                (string, DialogueExpression) M(int n, DialogueExpression e) => ("AKIPO_DIALOGUE_FOOTGRAB_HOLD_REALLYLONG_MOM_" + n, e);
                switch (title)
                {
                    case SettingsPref.AffectionTitle.Mommy:
                        if (at == RoleMoment.PalmHold) return new[] { M(1, DialogueExpression.Glowing), M(2, DialogueExpression.Glowing), M(3, DialogueExpression.Glowing), M(5, DialogueExpression.Smile) };   // I'm here for you / Awww, little one is so comfortable / There there, Mommy's got you / keep spending time with Mommy
                        if (at == RoleMoment.KissAfter) return new[] { M(7, DialogueExpression.Glowing), M(3, DialogueExpression.Glowing) };       // You're so cute! I love you too
                        return new[] { (E + "LAP_WAKEUP_ASLEEP_F_3M", DialogueExpression.Smile) };                                                // it's not polite to fall asleep when your mother is talking, you know?
                    case SettingsPref.AffectionTitle.Caretaker:
                        if (at == RoleMoment.PalmHold || at == RoleMoment.KissAfter) return new[] { (E + "LAP_INTRO_CARETAKER_5", DialogueExpression.Glowing), (E + "LAP_INTRO_CARETAKER_6", DialogueExpression.Glowing) };   // being able to care for someone like this…
                        return null;
                    case SettingsPref.AffectionTitle.Goddess:
                        if (at == RoleMoment.PalmHold || at == RoleMoment.KissAfter) return new[] { (E + "LAP_INTRO_GODDESS_5", DialogueExpression.Glowing), (E + "LAP_INTRO_GODDESS_6", DialogueExpression.Glowing) };       // It makes me feel warm inside… / someone would devote themselves to me like this
                        return null;
                    case SettingsPref.AffectionTitle.Maiden:
                        if (at == RoleMoment.PalmHold) return new[] { (E + "LAP_INTRO_MAIDEN_7", DialogueExpression.Glowing) };                    // To have someone fully trust me…
                        if (at == RoleMoment.Wake) return new[] { (E + "LAP_WAKEUP_ASLEEP_F_4E", DialogueExpression.Smile) };                     // it's not polite to fall asleep when a girl is talking, you know?
                        return null;
                }
                return null;
            }
            (string, DialogueExpression) L(string key, DialogueExpression e) => (E + key, e);
            switch (title)
            {
                case SettingsPref.AffectionTitle.Mommy:
                    switch (at)
                    {
                        case RoleMoment.PetStart: return new[] { L("PET_ANIM_MOMMY", DialogueExpression.Embarrased) };              // Want headpats again from your m... from me? Sure
                        case RoleMoment.PetTalk: return new[] { L("PET_RESPONSE_MOMMY_ACCEPT_5", DialogueExpression.Glowing) };     // I hope you'll find some comfort imagining me as your mother
                        case RoleMoment.PetEnd: return new[] { L("PET_RESPONSE_MOMMY_ACCEPT_8", DialogueExpression.Happy) };        // Come on, we still got work to do
                        case RoleMoment.LapStart: return new[] { L("LAP_RESTART_MOTHER", DialogueExpression.Embarrased) };          // Come here, my... child
                        case RoleMoment.LapTalk: return new[] { L("LAP_INTRO_MOTHER_5", DialogueExpression.Glowing), L("LAP_INTRO_MOTHER_6", DialogueExpression.Glowing) };   // being able to care for someone like this
                        case RoleMoment.HugStart: return new[] { L("HUG_RESTART_MOTHER", DialogueExpression.Embarrased) };          // Come here my... child
                        case RoleMoment.HugTalk: return new[] { L("HUG_INTRO_MOTHER_1", DialogueExpression.Glowing), L("HUG_HEARTBEAT_MOTHER_5", DialogueExpression.Glowing) };   // how's the hug my child?
                    }
                    break;
                case SettingsPref.AffectionTitle.Caretaker:
                    switch (at)
                    {
                        case RoleMoment.PetStart: return new[] { L("PET_ANIM_CARETAKER", DialogueExpression.Happy) };               // Want headpats again from your caretaker? Sure
                        case RoleMoment.PetTalk: return new[] { L("PET_RESPONSE_CARE_ACCEPT_3", DialogueExpression.Glowing) };      // I hope you'll find comfort imagining me as your caretaker
                        case RoleMoment.PetEnd: return new[] { L("PET_RESPONSE_CARE_ACCEPT_6", DialogueExpression.Happy) };         // Come on, we still got work to do, my little doll
                        case RoleMoment.LapStart: return new[] { L("LAP_RESTART_CARETAKER", DialogueExpression.OpenSmile) };        // You're tired again? Let me take care of you then
                        case RoleMoment.LapTalk: return new[] { L("LAP_INTRO_CARETAKER_4", DialogueExpression.Glowing), L("LAP_INTRO_CARETAKER_5", DialogueExpression.Glowing), L("LAP_INTRO_CARETAKER_6", DialogueExpression.Glowing) };   // I'm the one taking care of you now
                        case RoleMoment.HugStart: return new[] { L("HUG_RESTART_CARETAKER", DialogueExpression.OpenSmile) };        // Come here my little doll
                        case RoleMoment.HugTalk: return new[] { L("HUG_INTRO_CARETAKER_1", DialogueExpression.Glowing) };           // Mmm... how's the hug?
                        case RoleMoment.MassStart: return new[] { L("FMASSAGE_START_F_CARETAKER_1", DialogueExpression.Embarrased) };        // this is more personal than I usually allow
                        case RoleMoment.MassTalk: return new[] { L("FMASSAGE_START_F_CARETAKER_3", DialogueExpression.Glowing), L("FMASSAGE_IDLE_1", DialogueExpression.Glowing) };   // I can see how it helps us trust one another
                    }
                    break;
                case SettingsPref.AffectionTitle.Goddess:
                    switch (at)
                    {
                        case RoleMoment.PetStart: return new[] { L("PET_ANIM_GOD", DialogueExpression.Smug) };                      // Want headpats again from your Goddess? Sure!
                        case RoleMoment.PetTalk: return new[] { L("PET_RESPONSE_GOD_ACCEPT_7", DialogueExpression.Glowing) };       // If it gives you courage, then I'll give it a second chance, just for you
                        case RoleMoment.PetEnd: return new[] { L("PET_RESPONSE_GOD_ACCEPT_8", DialogueExpression.Happy) };          // show your Goddess what you got!
                        case RoleMoment.LapStart: return new[] { L("LAP_RESTART_GODDESS", DialogueExpression.Glowing) };            // Come here and let me watch over you
                        case RoleMoment.LapTalk: return new[] { L("LAP_INTRO_GODDESS_4", DialogueExpression.Glowing), L("LAP_INTRO_GODDESS_6", DialogueExpression.Glowing) };   // you trust me enough / would devote themselves to me
                        case RoleMoment.HugStart: return new[] { L("HUG_RESTART_GODDESS", DialogueExpression.Smug) };               // Come, embrace your Goddess
                        case RoleMoment.HugTalk: return new[] { L("HUG_INTRO_GODDESS_1", DialogueExpression.Glowing) };             // How's the hug my little one?
                        case RoleMoment.MassStart: return new[] { L("FMASSAGE_START_F_GODDESS_1", DialogueExpression.Smug) };                // Hehe... how amusing
                        case RoleMoment.MassTalk: return new[] { L("FMASSAGE_START_F_GODDESS_4", DialogueExpression.Smug), L("FMASSAGE_IDLE_1", DialogueExpression.Glowing) };   // I wouldn't mind if you worshipped it a little
                    }
                    break;
                case SettingsPref.AffectionTitle.Maiden:
                    switch (at)
                    {
                        case RoleMoment.PetStart: return new[] { L("PET_ANIM_NORMAL", DialogueExpression.Happy) };                  // Want headpats again? Sure!
                        case RoleMoment.LapStart: return new[] { L("LAP_RESTART_MAIDEN", DialogueExpression.Glowing) };             // Come closer, I want you near me
                        case RoleMoment.LapTalk: return new[] { L("LAP_INTRO_MAIDEN_1", DialogueExpression.Glowing), L("LAP_INTRO_MAIDEN_4", DialogueExpression.Happy), L("LAP_INTRO_MAIDEN_7", DialogueExpression.Glowing) };   // so... peaceful / a cat curled up on my lap
                        case RoleMoment.HugStart: return new[] { L("HUG_RESTART_MAIDEN", DialogueExpression.Glowing) };             // Come here little one
                        case RoleMoment.HugTalk: return new[] { L("HUG_INTRO_MAIDEN_1", DialogueExpression.Glowing) };              // How's the hug?
                        case RoleMoment.MassStart: return new[] { L("FMASSAGE_START_F_MAIDEN_1", DialogueExpression.Embarrased) };           // this is certainly a new experience for me
                        case RoleMoment.MassTalk: return new[] { L("FMASSAGE_START_F_MAIDEN_2", DialogueExpression.Glowing), L("FMASSAGE_START_F_MAIDEN_3", DialogueExpression.Glowing) };   // embarrassing, but also comforting
                    }
                    break;
            }
            return null;
        }

        /// <summary>Mostly the lines of her role, now and then a common one.</summary>
        private static (string, DialogueExpression)[] InRole(RoleMoment at, (string, DialogueExpression)[] common)
        {
            var mine = RoleLines(at);
            return mine != null && Random.value < 0.7f ? mine : common;
        }
    }
}
