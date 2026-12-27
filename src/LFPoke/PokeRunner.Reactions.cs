using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Networking;

namespace LFPoke
{
    public partial class PokeRunner
    {
        private void Poke(Giantess g, bool chest, bool butt = false, bool leg = false, bool pokeEye = false, bool pokeMouth = false, float power = 1f, bool quiet = false, bool glasses = false, float gainMul = 1f)
        {
            if (_dropping) return;   // she's already putting you away: no more reactions piling up
            if (BdTickled(g)) { BdLaugh(g); return; }
            if (NiPoked(g, pokeEye, false)) { if (!quiet) PlayTouch(chest && HasClips(BoobKey) ? BoobKey : leg ? FootKey : TouchKey, chest ? _boobSound.Value : leg ? _footSound.Value : _pokeSound.Value); return; }   // asleep on the ground
            MarkBusy(g);   // any touch: her idle fidget waits
            WakeUp(g);
            if (chest && !butt) StartPeek(g);
            bool akipoHug = chest && !butt && IsAkipo(g) && Plugin_Active.Poses.TryGetValue(g, out Pose hugP) && hugP == Pose.Hug && _akipoSwelled;   // Akipo, hugging you: her nest only once her swell has happened
            bool inHug = IsAkipo(g) && Plugin_Active.Poses.TryGetValue(g, out Pose hp2) && hp2 == Pose.Hug;
            if (inHug && chest && !butt && !_akipoSwelled) Log.LogInfo($"[Nest] hug chest poke: no nest yet – swell {_swell:P0} (needs 50%)");
            if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
            var ch = g.dialogue != null ? g.dialogue.character : CharacterType.None;
            m.affection = AffectionOf(ch);
            var pers = Personality.For(ch, m.affection);
            float sinceLast = Time.time - m.lastPoke;
            m.lastPoke = Time.time;
            if (pokeEye) m.eyePokedAt = Time.time;
            if (pokeEye && HeldBy(g)) StartCamJolt();   // her hand twitches with you in it
            if (pokeEye) { StartCoroutine(SoreEyeFace(g)); Squint(g, _strokeHitPoint != Vector3.zero ? _strokeHitPoint : _tapPoint, power); }

            // Warmed up patiently: Red (and, with far more care, Blue) welcome your touch on her chest – Red even on her butt, last.
            // Akipo out of her nightgown (no nest to come of it): her chest is welcome only for a few pokes in a row
            bool akipoShort = chest && !butt && IsAkipo(g) && !AkipoInNightgown(g);
            bool LikedStill() { if (Time.time - m.likedAt > _fondForget.Value) m.likedPokes = 0; m.likedAt = Time.time; return ++m.likedPokes <= _fondPokes.Value; }
            if (chest && !butt && ChestWelcome(m, ch, HeldBy(g)) && (!akipoShort || LikedStill())) { m.pleasedAt = Time.time; IntimateLiked(g, m, false); if ((HeldBy(g) && !inHug) || akipoHug) NestPoke(g); return; }
            if (butt && ButtWelcome(m, ch)) { m.pleasedAt = Time.time; IntimateLiked(g, m, true); return; }

            // Red, when fond of you: chest pokes please her instead of annoying her.
            if (chest && !butt && pers.likesChestWhenFond && m.affection >= _fondAt.Value)
            {
                if (Time.time - m.likedAt > _fondForget.Value) m.likedPokes = 0;   // she forgets after a quiet while
                m.likedAt = Time.time;
                if (++m.likedPokes <= _fondPokes.Value) { m.pleasedAt = Time.time; ChestLiked(g, m); return; }
                // past that: the normal chest annoyance takes over
            }

            float gain = (pokeEye ? pers.facePerPoke * 22.5f : pokeMouth ? pers.facePerPoke * 1.2f : butt ? pers.buttGain : chest ? pers.chestPerPoke * (_chestAnnoyance.Value / 2f) : pers.facePerPoke) / (1f + _affPatience.Value * PatienceAffection(g.dialogue != null ? g.dialogue.character : CharacterType.None, m.affection))
                         * (ShrunkNow ? 2f : 1f);   // tiny pokes are hard to notice: they add up faster
            bool motherChest = chest && !butt && IsAkipo(g) && SettingsPref.GetAffectionTitlePref(CharacterType.Akipo) == SettingsPref.AffectionTitle.Mommy;
            if (motherChest && LevelOf(m.annoyance) >= 2) motherChest = false;   // already annoyed with you: no motherly pass – it adds up (and gets you put down)
            if (motherChest && akipoHug) NestPoke(g);   // Mommy title, in her hug, once she's swelled: tucked in without warming up
            bool foursRub = quiet && g == _foursG && !akipoShort;   // stroked on all fours: as in a hug, no limit (pokes still count)
            if (motherChest && !foursRub && (akipoShort || !(Plugin_Active.Poses.TryGetValue(g, out Pose mp) && mp == Pose.Hug)))   // (in a hug: no limit – in her nightgown)
            {
                // Mommy title: it only makes her blush – for a few pokes; then even she has had enough (in a hug: no limit)
                if (Time.time - m.likedAt > _fondForget.Value) m.likedPokes = 0;
                m.likedAt = Time.time;
                motherChest = ++m.likedPokes <= _fondPokes.Value;
            }
            if (BdLoves(g)) { gain = 0f; motherChest = chest; }   // in love: nothing you do is too much
            if (motherChest) { gain = 0f; m.pleasedAt = Time.time; }
            gain *= Mathf.Clamp(power, 1f, 2f) * gainMul;   // a powered-up chest poke annoys her more (gainMul: softer, repeated nuisances – bouncing, lingering on her lips)
            if (gain > 0f) m.flustered = (chest || butt) && !pokeEye;
            gain *= Mathf.Clamp01(sinceLast / RapidPokeSeconds);   // rapid clicking doesn't pile up faster than steady poking
            if (ch == CharacterType.Akipo && (chest || butt) && WarmStage(m, ch) >= 3 && AkipoRole() == null) gain *= 0.75f;   // still a no-go, but warmed up she's a bit more patient
            gain = SoakGoodwill(m, gain);
            if (gain > 0f) WarmMistake(g, m);
            if (gain > 0f) m.hurtAt[(int)(pokeEye ? Spot.Eye : pokeMouth ? Spot.Mouth : butt ? Spot.Butt : chest ? Spot.Chest : leg ? Spot.Leg : Spot.Face)] = Time.time;
            gain *= ShortFuse(m);   // the angrier she is, the less it takes
            m.annoyance = Mathf.Min(m.annoyance + gain, _levelAt[_levelAt.Length - 1] + 3f);
            int lvl = LevelOf(m.annoyance);
            if (butt) lvl = pers.buttLevels[lvl];
            else if (chest) lvl = pers.chestLevels[lvl];
            else lvl = pers.faceLevels[lvl];
            if (pokeEye) lvl = Mathf.Max(lvl, 2);                       // a poke in the eye is never funny
            var (eye, mouth) = Reactions[lvl];
            if (pokeEye) (eye, mouth) = ("hurt eyes", "hurt mouth");   // always the pain first (even when already angry: the mad face follows)
            if (pokeMouth && lvl < 4) (eye, mouth) = ("smug eyes", "smug mouth");           // a mouth poke is only ever teasing
            if (butt && lvl == 1) (eye, mouth) = ("shock eyes", "shy mouth");
            if (butt && lvl == 2 && pers.buttFlirty) (eye, mouth) = ("smug eyes", "smug mouth");
            if (chest && !butt && lvl == 1 && pers.chestFace1.HasValue) (eye, mouth) = pers.chestFace1.Value;
            if (motherChest && lvl < 4) (eye, mouth) = ("embarrased eyes", "embarrased mouth");
            if (chest && !butt && lvl == 2 && pers.chestFace2.HasValue) (eye, mouth) = pers.chestFace2.Value;

            var em = g.expressionManager;
            em.eyeOverride.SetEvent(eye);
            em.mouthOverride.SetEvent(mouth);
            m.showing = true;
            m.clearAt = Time.time + _reactionSeconds.Value * (1f + lvl * 0.25f);

            PlaySound(lvl);
            if (chest && !HasClips(BoobKey) && !_cauldronLookedUp) { _cauldronLookedUp = true; FindCauldronClip(); }
            if (quiet) { }   // a massage: no bloop
            else if (chest && (HasClips(BoobKey) || !string.Equals(_boobSound.Value?.Trim(), "Cauldron", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(_boobSound.Value)))
            {
                PlayTouch(BoobKey, _boobSound.Value);
            }
            else if (leg)
                PlayTouch(FootKey, _footSound.Value);
            else
                PlayTouch(TouchKey, _pokeSound.Value);
            m.madPokes = lvl >= 4 ? m.madPokes + 1 : 0;
            // holding you and mad: first she squeezes your shield (down to 20%) – only then she puts you away
            bool squeezeFirst = _squeeze.Value && _fingerCage.Value && HolderNow() == g && !_shieldPopped && m.madPokes < _dropAfter.Value + 6;   // (never forever: a few pokes more at most)
            if (_nestOn && _nestG == g) m.madPokes = 0;   // tucked in her cleavage: she doesn't throw you out of there
            if (_dropEnabled.Value && !_dropping && m.madPokes >= _dropAfter.Value && !squeezeFirst)
            {
                m.madPokes = 0;
                StartCoroutine(DropPlayer(g));
                Log.LogInfo($"[Poke] {g.dialogue?.character} -> drop");
                return;
            }
            bool changed = !_lastLevel.TryGetValue(g, out int prev) || prev != lvl;
            _lastLevel[g] = lvl;
            var ls = Lines.For(g.dialogue != null ? g.dialogue.character : CharacterType.None);
            Lines.Line[] set = ls == null ? null
                : (leg && lvl < 3 && (_legIsThigh ? ls.Thigh : ls.Shin) != null) ? LegLines(ls)
                : (pokeEye && ls.Eye != null) ? ls.Eye
                : (pokeMouth && lvl < 4 && ls.Mouth != null) ? ls.Mouth
                : (butt && lvl < 4 && ls.Butt != null && (!pers.buttFlirty || lvl == 2)) ? ls.Butt
                : (chest && !butt) ? (ls.Chest.TryGetValue(lvl, out var cs) ? cs : null) : ls.Face[lvl];
            // In Akipo's hug, a chest poke gets the words of the role you chose for her.
            if (chest && !butt && lvl < 3 && IsAkipo(g) && Plugin_Active.Poses.TryGetValue(g, out Pose hp) && hp == Pose.Hug && UnityEngine.Random.value < 0.6f)
            {
                var hugSet = HugChestLines(SettingsPref.GetAffectionTitlePref(CharacterType.Akipo));
                if (hugSet != null) set = hugSet;
            }
            Say(g, set, changed);
            if (changed && lvl >= 3 && lvl > prev) TwinsBanter(g);
            if ((chest && !butt) || lvl >= 3) RaceHeart(g, lvl >= 3);
            Log.LogInfo($"[Poke] {g.dialogue?.character} {(pokeEye ? "eye" : pokeMouth ? "mouth" : butt ? "butt" : chest ? "chest" : "face")} affection={m.affection:F2} annoyance={m.annoyance:F1} level={lvl} ({eye}/{mouth})");
        }

        private static readonly Lines.Line[] AkipoWorried = {
            RL("AKIPO_DIALOGUE_IDLE_EXPLOSION_1", DialogueExpression.Sad), RL("AKIPO_DIALOGUE_GROW_END_40_1", DialogueExpression.Sad) };

        /// <summary>Her hug's own lines for the role you chose (maiden, mother, caretaker, goddess).</summary>
        private static Lines.Line[] HugChestLines(SettingsPref.AffectionTitle title)
        {
            switch (title)
            {
                case SettingsPref.AffectionTitle.Mommy: return new[] {
                    RL("AKIPO_DIALOGUE_EVENT_HUG_HEARTBEAT_MOTHER_2", DialogueExpression.Smile), RL("AKIPO_DIALOGUE_EVENT_HUG_HEARTBEAT_MOTHER_3", DialogueExpression.Embarrased),
                    RL("AKIPO_DIALOGUE_EVENT_HUG_INTRO_MOTHER_2", DialogueExpression.Embarrased) };
                case SettingsPref.AffectionTitle.Caretaker: return new[] {
                    RL("AKIPO_DIALOGUE_EVENT_HUG_INTRO_CARETAKER_2", DialogueExpression.Embarrased), RL("AKIPO_DIALOGUE_EVENT_HUG_INTRO_CARETAKER_3", DialogueExpression.Embarrased) };
                case SettingsPref.AffectionTitle.Goddess: return new[] {
                    RL("AKIPO_DIALOGUE_EVENT_HUG_INTRO_GODDESS_2", DialogueExpression.Embarrased), RL("AKIPO_DIALOGUE_EVENT_HUG_INTRO_GODDESS_3", DialogueExpression.Smug) };
                case SettingsPref.AffectionTitle.Maiden: return new[] {
                    RL("AKIPO_DIALOGUE_EVENT_HUG_INTRO_MAIDEN_2", DialogueExpression.Embarrased), RL("AKIPO_DIALOGUE_EVENT_HUG_INTRO_MAIDEN_3", DialogueExpression.Embarrased),
                    RL("AKIPO_DIALOGUE_EVENT_HUG_HEARTBEAT_4", DialogueExpression.Embarrased) };
                default: return null;
            }
        }

        /// <summary>Affection as it affects patience (Blue: nothing until it is maxed out).</summary>
        private static float PatienceAffection(CharacterType ch, float affection)
        {
            var p = Personality.For(ch);
            return p.affectionOnlyAtMax && affection < 0.999f ? 0f : affection;
        }

        private float AffectionOf(CharacterType ch)
        {
            float o = ch == CharacterType.Akipo ? _affAkipo.Value : ch == CharacterType.RedTwin ? _affRed.Value : ch == CharacterType.BlueTwin ? _affBlue.Value : -1f;
            return o >= 0f ? Mathf.Clamp01(o) : Personality.Affection(ch);
        }

        private void ChestLiked(Giantess g, Mood m)
        {
            m.annoyance = Mathf.Max(0f, m.annoyance - 1f);
            m.madPokes = 0;
            var em = g.expressionManager;
            bool glow = UnityEngine.Random.value < 0.5f;
            em.eyeOverride.SetEvent(glow ? "happy eyes" : "smug eyes");
            em.mouthOverride.SetEvent(glow ? "smile mouth" : "smug mouth");
            m.showing = true;
            m.clearAt = Time.time + _reactionSeconds.Value * 1.5f;
            if (HasClips(BoobKey)) PlayTouch(BoobKey, _boobSound.Value);
            _lastLevel[g] = -2;
            var ls = Lines.For(g.dialogue.character);
            if (ls?.ChestLiked != null) Say(g, ls.ChestLiked, false);
            RaceHeart(g, false);
            if (g.dialogue != null && (g.dialogue.character == CharacterType.RedTwin || g.dialogue.character == CharacterType.BlueTwin) && m.likedPokes <= 3) StartPride(g);   // welcomed: chest out, proud (Blue too, once she lets you)
            Log.LogInfo($"[Poke] {g.dialogue?.character} chest (liked) affection={m.affection:F2} annoyance={m.annoyance:F1}");
        }

        private void Tickle(Giantess g, bool foot)
        {
            if (_dropping) return;
            if (BdTickled(g)) { BdLaugh(g); return; }
            if (NiPoked(g, false, true)) return;   // asleep on the ground
            MarkBusy(g); WakeUp(g);
            if (!foot) NoteLapBelly(g); else _massCount = 0;
            if (!foot && StrokingTummy(g)) TuckTummy(g);   // ticklish tummy: she pulls it in
            if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
            var ch = g.dialogue != null ? g.dialogue.character : CharacterType.None;
            m.affection = AffectionOf(ch);
            m.lastPoke = Time.time;
            var pers = Personality.For(ch, m.affection);
            m.flustered = false;
            m.hurtAt[(int)(foot ? Spot.Foot : Spot.Tummy)] = Time.time;
            WarmMistake(g, m);
            if (foot && ch == CharacterType.RedTwin) StartFootPull(g);   // Red: a ticklish little pull of that foot
            if (!BdLoves(g)) m.annoyance = Mathf.Min(m.annoyance + SoakGoodwill(m, pers.tickleGain) * ShortFuse(m) / (1f + _affPatience.Value * PatienceAffection(g.dialogue != null ? g.dialogue.character : CharacterType.None, m.affection)), _levelAt[_levelAt.Length - 1] + 3f);
            int lvl = LevelOf(m.annoyance);
            bool annoyed = lvl >= pers.tickleAnnoyedAt;
            var em = g.expressionManager;
            int rl = annoyed ? pers.faceLevels[lvl] : lvl;   // e.g. Blue: never the giggle face
            var (eye, mouth) = annoyed ? Reactions[rl] : ("laugh eyes", "laugh mouth");
            em.eyeOverride.SetEvent(eye);
            em.mouthOverride.SetEvent(mouth);
            m.showing = true;
            m.clearAt = Time.time + _reactionSeconds.Value;
            if (foot) PlayTouch(FootKey, _footSound.Value);
            else if (HasClips(TickleKey)) PlayTouch(TickleKey, "");
            var ls = Lines.For(ch);
            // Annoyed by tickling: her face lines; Blue (never funny) has her own grumpy tickle lines.
            if (ls != null)
            {
                var set = (annoyed && !(pers.tickleAnnoyedAt == 0 && ls.Tickle != null && lvl < 4)) ? ls.Face[rl] : (ls.Tickle ?? ls.Face[0]);
                // Soles: foot jokes mixed in (until she is really mad).
                if (foot && ls.Feet != null && lvl < 4) set = set.Concat(ls.Feet).ToArray();
                var worn = foot && lvl < 4 && ClimbLineNow() ? FootwearLines(g, ls) : null;
                if (worn != null) set = set.Concat(worn).ToArray();
                Say(g, set, true);
            }
            Log.LogInfo($"[Tickle] {ch} annoyance={m.annoyance:F1} level={lvl}");
            if (foot) MaybeStomp(g, lvl);
            if (foot) MaybeRedToes(g);
            m.madPokes = lvl >= 4 ? m.madPokes + 1 : 0;
            if (foot && _dropEnabled.Value && !_dropping && m.madPokes >= _dropAfter.Value && Plugin_Active.Poses.TryGetValue(g, out var tp) && tp == Pose.Free)
            {
                m.madPokes = 0;
                StartCoroutine(DropPlayer(g));
            }
        }

        // Pats and nice touches calm her slowly: a few long strokes per level, not one.
        private float _sootheWeight = 1f;
        private bool _faceLiked, _patTooSoon;
        private CharacterType _sootheCh;   // who is being soothed (set by the callers of Soothe)
        private const float FaceLikedGoodwill = 0.5f, FaceTooSoonGain = 0.3f;   // a face stroke too soon: ~a third of a face poke
        private const float SoothePace = 0.06f;

        /// <summary>Patience shrinks as she gets angrier: each level up makes the next pokes count 30% more (level 4: x2.2).</summary>
        private float ShortFuse(Mood m) => 1f + 0.3f * Mathf.Clamp(LevelOf(m.annoyance), 0, 4);
        private const float RapidPokeSeconds = 0.6f;   // pokes closer together than this count only partly
        private const float GoodwillPerPat = 0.5f, GoodwillMax = 3f, GoodwillFadePerSecond = 0.02f;
        /// <summary>Pats while she is already calm: the rest becomes goodwill.</summary>
        private void Soothe(Mood m, float amount, Spot spot)
        {
            m.niceAt[(int)spot] = Time.time;
            bool wasDone = NiceDone(m, _sootheCh, spot);
            AddNice(m, spot, _sootheWeight * amount / (3f * SoothePace), _sootheCh);
            if (!wasDone && NiceDone(m, _sootheCh, spot)) GoalReached(_sootheCh, spot.ToString());   // the ladder counts strokes (a headpat ~1, a body/foot caress ~0.5), not how much they calmed her
            amount *= _sootheWeight; _sootheWeight = 1f;   // a stroke's weight is used once (a click pat counts as one full stroke)
            // In parallel: a pat calms her (slower the angrier she is) and also fills her goodwill for this level.
            float fuse = ShortFuse(m);
            m.annoyance = Mathf.Max(0f, m.annoyance - amount / fuse);
            m.peakLvl = LevelOf(m.annoyance);   // soothed: her grudge resets to where she is now
            m.goodwill = Mathf.Min(GoodwillCap(m), m.goodwill + amount * GoodwillPerPat);
        }
        /// <summary>Each level has its own goodwill room: plenty when calm, a little even at the top.</summary>
        // Variety pleases her: every different spot you've been nice to (head, face, feet, …) makes room for more goodwill.
        private float GoodwillCap(Mood m) => GoodwillMax * (1f + 0.5f * Mathf.Max(0, m.niceAt.Count - 1)) / ShortFuse(m);
        /// <summary>Annoyance eats her goodwill first.</summary>
        private static float SoakGoodwill(Mood m, float gain)
        {
            float soak = Mathf.Min(m.goodwill, gain);
            m.goodwill -= soak;
            return gain - soak;
        }

        /// <summary>Her face is welcome to your hand once there is goodwill (or her head came first; Blue: no shortcuts).</summary>
        private bool FaceWelcome(Giantess g, Mood m)
        {
            var chW = g.dialogue != null ? g.dialogue.character : CharacterType.None;
            return WarmStage(m, chW) >= 1 || NiceDone(m, chW, Spot.Face) || (chW != CharacterType.BlueTwin && m.goodwill >= FaceLikedGoodwill);
        }

        private void HeadPat(Giantess g, Spot spot = Spot.Head)
        {
            if (BdTickled(g)) { BdLaugh(g); return; }
            if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
            var pp = Personality.For(g.dialogue != null ? g.dialogue.character : CharacterType.None);
            var chW = g.dialogue != null ? g.dialogue.character : CharacterType.None;
            _faceLiked = FaceWelcome(g, m) || BdLoves(g);
            _patTooSoon = spot == Spot.Face && !_faceLiked;
            if (_patTooSoon)
            {
                int before = LevelOf(m.annoyance);
                // her face, without any goodwill yet: too forward – it embarrasses and slowly annoys her instead
                float gain = SoakGoodwill(m, FaceTooSoonGain * pp.facePerPoke * _sootheWeight) * ShortFuse(m);
                _sootheWeight = 1f;
                m.annoyance = Mathf.Min(m.annoyance + gain, _levelAt[_levelAt.Length - 1] + 3f);
                if (gain > 0f) { m.flustered = true; m.hurtAt[(int)Spot.Face] = Time.time; m.lastPoke = Time.time; WarmMistake(g, m); }
                // it shows: embarrassed at first, then her annoyed faces and words as it adds up (like face pokes)
                int now = LevelOf(m.annoyance);
                var (fe, fm) = now <= 1 ? ("embarrased eyes", "shy mouth") : Reactions[Mathf.Min(now, Reactions.Length - 1)];
                try { g.expressionManager.eyeOverride.SetEvent(fe); g.expressionManager.mouthOverride.SetEvent(fm); } catch { }
                m.showing = true; m.clearAt = Time.time + _reactionSeconds.Value * 1.5f;
                var lsf = Lines.For(g.dialogue != null ? g.dialogue.character : CharacterType.None);
                if (lsf?.Face != null && now < lsf.Face.Length) Say(g, lsf.Face[now], now != before);
                if (now > before) TwinsBanter(g);
                Log.LogInfo($"[Pat] {g.dialogue?.character} face stroke too soon (goodwill {m.goodwill:F1}) annoyance={m.annoyance:F1} level={now}");
                return;
            }
            else { _sootheCh = g.dialogue != null ? g.dialogue.character : CharacterType.None; Soothe(m, pp.patCalm * (_patCalm.Value / 3f) * SoothePace, spot); }
            int lvl = LevelOf(m.annoyance);
            RedJealousy(g);
            // Still quite annoyed -> grudging blush; otherwise happy.
            var (eye, mouth) = lvl >= 3 ? ("shy eyes", "shy mouth") : ("happy eyes", "happy mouth");
            if (spot == Spot.Face && !_faceLiked && lvl < 3) (eye, mouth) = ("embarrased eyes", "shy mouth");   // her face: only enjoyed once you've earned some goodwill
            var em = g.expressionManager;
            em.eyeOverride.SetEvent(eye);
            em.mouthOverride.SetEvent(mouth);
            m.showing = true;
            m.clearAt = Time.time + _reactionSeconds.Value * 1.5f;
            PlayFolder(HeadpatKey);
            PlayTouch(PatKey, _patSound.Value);
            m.madPokes = 0;
            _lastLevel[g] = -1;
            var lsp = Lines.For(g.dialogue != null ? g.dialogue.character : CharacterType.None);
            if (lsp != null) Say(g, lvl >= 3 ? lsp.HeadpatGrudging : lsp.HeadpatHappy, false);
            Log.LogInfo($"[Pat] {g.dialogue?.character} annoyance={m.annoyance:F1} ({eye}/{mouth})");
        }

        private static void ClearFace(Giantess g, Mood m)
        {
            if (Plugin_Debug) Plugin.Log?.LogInfo($"[Face] {g.dialogue?.character}: reaction face cleared");
            m.showing = false;
            g.expressionManager.eyeOverride.ClearEvent();
            g.expressionManager.mouthOverride.ClearEvent();
        }

        private const int HeadpatKey = 100;

        private AudioSource _touchAudio, _sfxAudio;
        private const int TouchKey = 101, PatKey = 102, BoobKey = 103, TickleKey = 104, FootKey = 105, SlapKey = 106, SqueakKey = 107, BreathKey = 109, JumpPadKey = 110, StrokeKey = 111;

        /// <summary>F9: save every loaded AudioClip as WAV (to pick sounds by ear).</summary>
        /// <summary>Debug (F11): the player's first-person arms – renderer, bones, animator states.</summary>
        private bool _armsDumpedFree, _armsDumpedHeld;

        private void DumpPlayerArms()
        {
            try
            {
                var pl = PlayerDriver.LocalPlayer; if (pl == null) { Log.LogInfo("[Arms] no player"); return; }
                var pa = pl.animator;
                Log.LogInfo($"[Arms] armsRenderer={pl.armsRenderer?.name} enabled={pl.armsRenderer?.enabled} visible={pl.armsRenderer?.isVisible} layer={(pl.armsRenderer != null ? LayerMask.LayerToName(pl.armsRenderer.gameObject.layer) : "-")} active={pl.armsRenderer?.gameObject.activeInHierarchy}");
                if (pa == null) { Log.LogInfo("[Arms] no PlayerAnimator"); return; }
                var cam = Camera.main;
                Log.LogInfo($"[Arms] PlayerAnimator on '{pa.name}', hand={pa.handTransform?.name}, mesh={pa.armsMeshRenderer?.name} enabled={pa.armsMeshRenderer?.enabled}, cam culls arms layer={(cam != null && pa.armsMeshRenderer != null ? ((cam.cullingMask & (1 << pa.armsMeshRenderer.gameObject.layer)) != 0).ToString() : "?")}");
                if (pa.armsMeshRenderer != null)
                {
                    var smr = pa.armsMeshRenderer;
                    Log.LogInfo($"[Arms] mesh {smr.sharedMesh?.name} verts={smr.sharedMesh?.vertexCount} root={smr.rootBone?.name} bounds={smr.bounds.size} materials={string.Join(",", smr.sharedMaterials.Select(m => m != null ? m.name + "/" + m.shader.name : "null"))}");
                    Log.LogInfo("[Arms] bones: " + string.Join(", ", smr.bones.Where(b => b != null).Select(b => b.name)));
                    if (cam != null) Log.LogInfo($"[Arms] arms at {cam.transform.InverseTransformPoint(smr.bounds.center)} (camera space)");
                }
                var an = pa.animator;
                if (an != null)
                {
                    Log.LogInfo($"[Arms] animator '{an.runtimeAnimatorController?.name}' enabled={an.enabled} state={an.GetCurrentAnimatorStateInfo(0).shortNameHash} layers={an.layerCount}");
                    if (an.runtimeAnimatorController != null) Log.LogInfo("[Arms] clips: " + string.Join(", ", an.runtimeAnimatorController.animationClips.Select(c => $"{c.name}({c.length:0.00}s)").Distinct()));
                    Log.LogInfo("[Arms] params: " + string.Join(", ", an.parameters.Select(x => $"{x.name}:{x.type}")));
                }
                for (var t = pa.transform; t != null; t = t.parent) Log.LogInfo($"[Arms] parent chain: {t.name} local={t.localPosition}");
            }
            catch (Exception e) { Log.LogWarning("[Arms] " + e); }
        }

        private void DumpAllClips()
        {
            string dir = Path.Combine(Plugin.Dir, "dump");
            Directory.CreateDirectory(dir);
            int ok = 0, fail = 0;
            foreach (var clip in Resources.FindObjectsOfTypeAll<AudioClip>())
            {
                if (clip == null || clip.length > 20f) continue;   // skip music / long ambience
                string name = string.Concat((clip.name.Length > 0 ? clip.name : "unnamed").Split(Path.GetInvalidFileNameChars()));
                string file = Path.Combine(dir, name + ".wav");
                if (File.Exists(file)) continue;
                try { if (Wav.Save(clip, file)) ok++; else fail++; } catch { fail++; }
            }
            Log.LogInfo($"[Dump] saved {ok} clip(s) to {dir} ({fail} could not be read)");
        }

        /// <summary>Find the cauldron "bloop" even when the cauldrons are inactive: by clip name, then via inactive cauldrons.</summary>
        private bool _cauldronLookedUp, _recordingClip;

        private void FindCauldronClip()
        {
            var clip = Resources.FindObjectsOfTypeAll<AudioClip>().FirstOrDefault(c => c != null && c.name == "cauldron_drop");
            if (clip == null)
                foreach (var c in Resources.FindObjectsOfTypeAll<CauldronCrafter>())
                    if (c != null && c.dropAudioRandomizer != null && c.dropAudioRandomizer.soundClip != null) { clip = c.dropAudioRandomizer.soundClip; break; }
            Log.LogInfo($"[Cauldron] lookup -> {(clip != null ? clip.name : "not found")}");
            if (clip == null) return;
            if (!_clips.TryGetValue(BoobKey, out var list)) _clips[BoobKey] = list = new List<AudioClip>();
            if (!list.Contains(clip)) list.Add(clip);
            string file = Path.Combine(Plugin.Dir, "sounds", "boob", "cauldron_drop.wav");
            SaveClip(clip, file, "Cauldron");
        }

        private readonly HashSet<string> _clipsToSave = new HashSet<string>();
        /// <summary>Record a clip into a file, once; one at a time, the next one waits its turn.</summary>
        private void SaveClip(AudioClip clip, string file, string tag) { if (!File.Exists(file) && _clipsToSave.Add(file)) StartCoroutine(SaveClipRun(clip, file, tag)); }
        private System.Collections.IEnumerator SaveClipRun(AudioClip clip, string file, string tag)
        {
            while (_recordingClip) yield return null;
            if (clip == null) { _clipsToSave.Remove(file); Log.LogInfo($"[{tag}] gone before it could be saved"); yield break; }
            _recordingClip = true;
            yield return StartCoroutine(ClipRecorder.Record(clip, file, ok => { _recordingClip = false; if (!ok) _clipsToSave.Remove(file); Log.LogInfo(ok ? $"[{tag}] saved {file}" : $"[{tag}] could not record"); }));
        }

        private bool HasClips(int key) => _clips.TryGetValue(key, out var l) && l.Count > 0;

        /// <summary>Called when a cauldron loads in a level: grab its drop "bloop" clips for breast pokes.</summary>
        internal static void CaptureCauldron(CauldronCrafter c)
        {
            var me = Instance; if (me == null || c == null || c.dropAudioRandomizer == null) return;
            var r = c.dropAudioRandomizer;
            var found = new List<AudioClip>();
            if (r.soundClip != null) found.Add(r.soundClip);
            if (r.soundType != SoundType.None && AudioManager.Instance != null)
            {
                try { var arr = AudioManager.Instance.GetRandomAudioClips(r.soundType); if (arr != null) found.AddRange(arr.Where(a => a != null)); } catch { }
            }
            found = found.Distinct().ToList();
            Log.LogInfo($"[Cauldron] soundType={r.soundType} clip={(r.soundClip != null ? r.soundClip.name : "-")} captured={found.Count}");
            if (found.Count == 0) return;
            if (!me._clips.TryGetValue(BoobKey, out var list)) me._clips[BoobKey] = list = new List<AudioClip>();
            string dir = Path.Combine(Plugin.Dir, "sounds", "boob");
            foreach (var clip in found)
            {
                if (!list.Contains(clip)) list.Add(clip);
                try
                {
                    Directory.CreateDirectory(dir);
                    string file = Path.Combine(dir, string.Concat(clip.name.Split(Path.GetInvalidFileNameChars())) + ".wav");
                    me.SaveClip(clip, file, "Cauldron");
                }
                catch (Exception e) { Log.LogWarning($"[Cauldron] could not save {clip.name}: {e.Message}"); }
            }
        }
        /// <summary>The shrink house's jump pad (it throws you up): grab its sound for bouncing on Red's chest; saved to
        /// sounds/jumppad, so it is there in the lobby afterwards too.</summary>
        internal static void CaptureJumpPad(PlayerJumpPad pad)
        {
            var me = Instance; if (me == null || pad == null || pad.audioRandomizer == null) return;
            var r = pad.audioRandomizer;
            var found = new List<AudioClip>();
            if (r.soundClip != null) found.Add(r.soundClip);
            if (r.soundType != SoundType.None && AudioManager.Instance != null)
            {
                try { var arr = AudioManager.Instance.GetRandomAudioClips(r.soundType); if (arr != null) found.AddRange(arr.Where(a => a != null)); } catch { }
            }
            if (found.Count == 0 && r.audioSource != null && r.audioSource.clip != null) found.Add(r.audioSource.clip);
            found = found.Distinct().ToList();
            Log.LogInfo($"[JumpPad] soundType={r.soundType} clip={(r.soundClip != null ? r.soundClip.name : "-")} captured={found.Count}");
            if (found.Count == 0) return;
            if (!me._clips.TryGetValue(JumpPadKey, out var list)) me._clips[JumpPadKey] = list = new List<AudioClip>();
            string dir = Path.Combine(Plugin.Dir, "sounds", "jumppad");
            foreach (var clip in found)
            {
                if (!list.Contains(clip)) list.Add(clip);
                try
                {
                    Directory.CreateDirectory(dir);
                    string file = Path.Combine(dir, string.Concat(clip.name.Split(Path.GetInvalidFileNameChars())) + ".wav");
                    me.SaveClip(clip, file, "JumpPad");
                }
                catch (Exception e) { Log.LogWarning($"[JumpPad] could not save {clip.name}: {e.Message}"); }
            }
        }

        private AudioClip _boop, _pat;

        private void PlayTouch(int folderKey, string setting)
        {
            if (folderKey == BoobKey && !HasClips(BoobKey) && string.Equals(setting?.Trim(), "Cauldron", StringComparison.OrdinalIgnoreCase)) { folderKey = TouchKey; setting = _pokeSound.Value; }   // no cauldron met yet: an ordinary touch
            SoundLog($"touch {folderKey} {setting}");
            AudioClip clip = null;
            if (_clips.TryGetValue(folderKey, out var files) && files.Count > 0) clip = files[UnityEngine.Random.Range(0, files.Count)];
            else if (string.Equals(setting?.Trim(), "Boop", StringComparison.OrdinalIgnoreCase)) clip = _boop ??= MakeTone("LFPokeBoop", 0.09f, 880f, 520f, 38f);
            else if (string.Equals(setting?.Trim(), "Pat", StringComparison.OrdinalIgnoreCase)) clip = _pat ??= MakeTone("LFPokePat", 0.12f, 300f, 180f, 30f);
            else if (string.Equals(setting?.Trim(), "Slap", StringComparison.OrdinalIgnoreCase)) clip = _slap ??= MakeSlap();
            else if (string.Equals(setting?.Trim(), "Squeak", StringComparison.OrdinalIgnoreCase)) clip = _squeak ??= MakeSqueak();
            if (clip == null) { PlayGameSound(setting); return; }
            if (_touchAudio == null) { _touchAudio = gameObject.AddComponent<AudioSource>(); _touchAudio.playOnAwake = false; _touchAudio.spatialBlend = 0f; }
            _touchAudio.pitch = UnityEngine.Random.Range(0.92f, 1.08f);
            _touchAudio.PlayOneShot(clip, _touchVolume.Value);
        }

        private AudioClip _slap, _squeak;
        private float _growlAt, _growlNext, _growlBig = 1f; private bool _growlDone;

        /// <summary>A sound only the user can supply (sounds/&lt;folder&gt;): silent when the folder is empty.</summary>
        private string _soundLogLast; private float _soundLogAt;
        /// <summary>Every sound the mod plays, in the log (the same one repeating: once a second).</summary>
        private void SoundLog(string what)
        {
            if (!_debug.Value || (what == _soundLogLast && Time.time - _soundLogAt < 1f)) return;
            _soundLogLast = what; _soundLogAt = Time.time;
            Log.LogInfo("[Sound] " + what);
        }

        private bool PlayOptional(int folderKey)
        {
            SoundLog($"optional {folderKey}");
            if (!_clips.TryGetValue(folderKey, out var files) || files.Count == 0) return false;
            if (_touchAudio == null) { _touchAudio = gameObject.AddComponent<AudioSource>(); _touchAudio.playOnAwake = false; _touchAudio.spatialBlend = 0f; }
            _touchAudio.pitch = UnityEngine.Random.Range(0.95f, 1.05f);
            int i = UnityEngine.Random.Range(0, files.Count);
            if (files.Count > 1 && _lastOptional.TryGetValue(folderKey, out int last) && i == last) i = (i + 1 + UnityEngine.Random.Range(0, files.Count - 1)) % files.Count;   // a different variation each time
            _lastOptional[folderKey] = i;
            _touchAudio.PlayOneShot(files[i], _optVolume.Value);
            return true;
        }
        private readonly Dictionary<int, int> _lastOptional = new Dictionary<int, int>();

        /// <summary>A rubbed-glass squeak: a short, wobbling high tone with a little friction noise.</summary>
        private AudioClip _growl, _stomachClip, _stomachOut; private bool _stomachLooked; private AudioSource _growlSrc;

        private IEnumerator GrowlSlice(AudioClip c, float len, float loud)
        {
            if (_growlSrc == null)
            {   // its own object: the sound comes from her tummy (3D), not from the camera
                var go = new GameObject("LFPokeGrowl"); DontDestroyOnLoad(go);
                _growlSrc = go.AddComponent<AudioSource>(); _growlSrc.playOnAwake = false;
                _growlSrc.spatialBlend = 0.85f; _growlSrc.rolloffMode = AudioRolloffMode.Linear; _growlSrc.dopplerLevel = 0f;
            }
            var gg = _growlG;
            float fade = Mathf.Min(0.5f, len * 0.2f);
            if (c.loadState == AudioDataLoadState.Unloaded) c.LoadAudioData();
            float until = Time.unscaledTime + 2f;
            while (c.loadState == AudioDataLoadState.Loading && Time.unscaledTime < until) yield return null;
            _growlSrc.clip = c;
            _growlSrc.time = c.length > len + 0.5f ? UnityEngine.Random.Range(0f, c.length - len) : 0f;
            float gs = 0.5f;   // her torso length (hips→chest): the sound's scale follows her size
            try { var an = gg.animator; gs = Mathf.Max(0.2f, Vector3.Distance(an.GetBoneTransform(HumanBodyBones.Hips).position, (an.GetBoneTransform(HumanBodyBones.Chest) ?? an.GetBoneTransform(HumanBodyBones.Spine)).position)); } catch { }
            _growlSrc.minDistance = 4f * gs; _growlSrc.maxDistance = 60f * gs;   // her size: loud near her, fades far away
            _growlSrc.pitch = UnityEngine.Random.Range(0.9f, 1.05f);
            float vol = Mathf.Min(1f, Mathf.Max(_optVolume.Value, 0.9f) * loud);
            _growlSrc.volume = 0f; _growlSrc.Play();
            float t0 = Time.unscaledTime;
            while (Time.unscaledTime - t0 < len)
            {
                float t = Time.unscaledTime - t0;
                _growlSrc.volume = vol * Mathf.Clamp01(t / fade) * Mathf.Clamp01((len - t) / fade);   // in and out softly, no click
                _growlSrc.transform.position = BellyPoint(gg);
                float lk = Mathf.SmoothStep(0f, 1f, _listenW);   // ear on her tummy: in your left ear only
                _growlSrc.spatialBlend = 0.85f * (1f - lk); _growlSrc.panStereo = -lk;
                yield return null;
            }
            _growlSrc.Stop();
        }
        /// <summary>The built-in tummy growl (no files in sounds/growl): a low, uneven rumble with a few gurgles.</summary>
        /// <summary>The middle of her tummy (between hips and chest, at the front).</summary>
        private static Vector3 BellyPoint(Giantess g)
        {
            var an = g != null ? g.animator : null;
            var h = an != null ? an.GetBoneTransform(HumanBodyBones.Hips) : null; var c = an != null ? (an.GetBoneTransform(HumanBodyBones.Chest) ?? an.GetBoneTransform(HumanBodyBones.Spine)) : null;
            if (h == null) return g != null ? g.transform.position : (Camera.main != null ? Camera.main.transform.position : Vector3.zero);
            Vector3 mid = c != null ? Vector3.Lerp(h.position, c.position, 0.45f) : h.position;
            return mid + g.transform.forward * (c != null ? Vector3.Distance(h.position, c.position) * 0.3f : 0f);
        }

        private void PlayGrowl(bool big = true)
        {
            // the game's own stomach level ambience: a short, faded slice of it
            EnsureStomachClip();
            if (_stomachClip != null) { var sc = _listenW > 0f || _stomachOut == null ? _stomachClip : _stomachOut; StartCoroutine(big ? GrowlSlice(sc, 4f, 1.4f) : GrowlSlice(sc, UnityEngine.Random.Range(1.6f, 3f), UnityEngine.Random.Range(0.5f, 0.85f))); return; }
            _growl ??= MakeGrowl();
            StartCoroutine(GrowlSlice(_growl, _growl.length, big ? 1.4f : 0.7f));
        }

        /// <summary>A louder copy of a clip (soft-limited, no harsh clipping); the original if its samples can't be read.</summary>
        private static AudioClip Louder(AudioClip c, float gain)
        {
            try
            {
                if (c.loadState != AudioDataLoadState.Loaded) c.LoadAudioData();
                var d = new float[c.samples * c.channels];
                if (!c.GetData(d, 0)) return c;
                float norm = (float)Math.Tanh(gain);
                for (int i = 0; i < d.Length; i++) d[i] = (float)Math.Tanh(d[i] * gain) / norm * 0.95f;
                var o = AudioClip.Create(c.name + "_loud", c.samples, c.channels, c.frequency, false);
                o.SetData(d, 0);
                Log.LogInfo($"[Growl] louder copy x{gain}");
                return o;
            }
            catch (Exception e) { Log.LogWarning("[Growl] louder copy failed: " + e.Message); return c; }
        }

        private static AudioClip MakeGrowl()
        {
            // A real tummy growl is a creak: a slow train of pulses (the gut wall), each ringing a hollow resonance
            // that glides up and down – "grrr-oooo-wl". No noise, no bubbles.
            const int rate = 44100;
            const float len = 1.6f;
            int n = (int)(rate * len);
            var data = new float[n];
            var rnd = new System.Random(5);
            float nextPulse = 0f;
            double rph = 0;
            float ring = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate, u = t / len;
                // pulse rate: creaky at the ends (slow), smoother in the middle
                float pr = 28f + 34f * Mathf.Sin(Mathf.PI * u) + 6f * Mathf.Sin(t * 2f * Mathf.PI * 3.1f);
                // the resonance glides: rises, holds, sags at the end
                float res = 170f + 190f * Mathf.Sin(Mathf.PI * Mathf.Min(1f, u * 1.25f)) - 40f * u;
                if (t >= nextPulse)
                {
                    ring = 0.7f + (float)rnd.NextDouble() * 0.5f;                       // each pulse a little different
                    nextPulse = t + 1f / pr * (0.85f + (float)rnd.NextDouble() * 0.3f);   // jittery spacing
                }
                rph += 2 * Math.PI * res / rate;
                ring *= Mathf.Exp(-1f / (rate * 0.012f));                                  // each knock rings ~12 ms
                float v = ring * ((float)Math.Sin(rph) + 0.35f * (float)Math.Sin(rph * 0.5));   // with a hollow undertone
                float env = Mathf.Clamp01(u / 0.12f) * Mathf.Clamp01((1f - u) / 0.25f);
                data[i] = v * env * 0.55f;
            }
            // soften the edges of the knocks a touch
            for (int i = 1; i < n; i++) data[i] = data[i - 1] + (data[i] - data[i - 1]) * 0.35f;
            var clip = AudioClip.Create("LFPokeGrowl", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip MakeSqueak()
        {
            const int rate = 44100;
            int n = (int)(rate * 0.22f);
            var data = new float[n];
            var rnd = new System.Random(3);
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate, u = (float)i / n;
                float f = 1900f + 500f * Mathf.Sin(u * Mathf.PI) + 120f * Mathf.Sin(t * 2f * Mathf.PI * 38f);   // rising-falling with a stick-slip wobble
                phase += 2 * Math.PI * f / rate;
                float env = Mathf.Sin(u * Mathf.PI) * (0.75f + 0.25f * Mathf.Sin(t * 2f * Mathf.PI * 38f));
                float noise = (float)(rnd.NextDouble() * 2.0 - 1.0) * 0.08f;
                data[i] = ((float)Math.Sin(phase) * 0.35f + (float)Math.Sin(phase * 2) * 0.08f + noise) * env;
            }
            var clip = AudioClip.Create("LFPokeSqueak", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>A cartoon slap: a sharp burst of noise with a quick, slightly muffled decay.</summary>
        private static AudioClip MakeSlap()
        {
            const int rate = 44100;
            int n = (int)(rate * 0.18f);
            var data = new float[n];
            var rnd = new System.Random(7);
            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate;
                float noise = (float)(rnd.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * 0.55f;            // takes the hiss off
                lp2 += (lp - lp2) * 0.35f;              // body of the hand
                float crack = Mathf.Exp(-t * 90f);      // the sharp "crack"
                float body = Mathf.Exp(-t * 28f) * 0.6f;
                float thump = Mathf.Sin(2f * Mathf.PI * 140f * t) * Mathf.Exp(-t * 35f) * 0.35f;
                data[i] = Mathf.Clamp(lp * crack + lp2 * body + thump, -1f, 1f) * 0.9f;
            }
            var clip = AudioClip.Create("LFPokeSlap", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Short soft tone with a falling pitch and fast decay (a cartoon "boop").</summary>
        private static AudioClip MakeTone(string name, float seconds, float f0, float f1, float decay)
        {
            const int rate = 44100;
            int n = (int)(rate * seconds);
            var data = new float[n];
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float f = Mathf.Lerp(f0, f1, t);
                phase += 2 * Math.PI * f / rate;
                float env = Mathf.Min(1f, i / (rate * 0.004f)) * Mathf.Exp(-decay * t * seconds * 10f);
                data[i] = (float)Math.Sin(phase) * env * 0.5f + (float)Math.Sin(phase * 2) * env * 0.12f;
            }
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>She has had enough: an angry line, then back to the lobby (or the game closes).</summary>
        private IEnumerator DropPlayer(Giantess g)
        {
            _dropping = true;
            _drops++;
            bool quit = !PunishMode && _quitEnabled.Value && _drops >= _quitAfter.Value;
            var em = g.expressionManager;
            em.eyeOverride.SetEvent("mad eyes");
            em.mouthOverride.SetEvent("mad mouth");
            var dm = DialogueManager.Instance;
            var lsd = Lines.For(g.dialogue != null ? g.dialogue.character : CharacterType.None);
            bool standing0 = PunishMode && Plugin_Active.Poses.TryGetValue(g, out var dp0) && dp0 == Pose.Free;
            bool warnGulp = _eatOnDrop.Value && !quit && !standing0 && !_warnedGulp.Contains(CharOf(g));   // the warning gulp: no "I'm putting you down" line
            if (dm != null && lsd != null && !warnGulp)
            {
                dm.InterruptCurrentDialogue();
                var set = quit || (PunishMode && _drops >= _quitAfter.Value) ? lsd.Quit : lsd.Drop;
                var lsS = Lines.For(g.dialogue.character);
            if (ShrunkNow && lsS?.Shrunk != null && UnityEngine.Random.value < 0.3f)
            {
                // You are tiny right now: "look how small you are" – or, when you keep bugging her, her angry version.
                bool mad = _moods.TryGetValue(g, out var mS) && LevelOf(mS.annoyance) >= 3;
                set = mad && lsS.ShrunkMad != null ? lsS.ShrunkMad : lsS.Shrunk;
            }
            var line = PickLine(g, set);
                dm.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, line.expression, line.key));
                Log.LogInfo($"[Talk] {line.key}");
            }
            bool standing = PunishMode && Plugin_Active.Poses.TryGetValue(g, out var dropPose) && dropPose == Pose.Free;
            Log.LogInfo($"[Drop] #{_drops}{(quit ? " -> quitting the game" : standing ? " -> punished right here" : " -> back to the lobby")}");
            if (standing)
            {
                yield return new WaitForSeconds(1.5f);
                _dropping = false;
                _moods.Remove(g); _lastLevel.Remove(g);
                StartCoroutine(Punish(g.dialogue != null ? g.dialogue.character : CharacterType.None, _drops >= _quitAfter.Value));
                yield break;
            }
            if (warnGulp)
            {
                // The first time: only a warning – into her mouth, a taste… and out again. Next time she means it.
                _warnedGulp.Add(CharOf(g));
                _drops = Mathf.Max(0, _drops - 1);
                yield return new WaitForSeconds(2.5f);
                yield return Gulp(g, warning: true);
                _dropping = false;
                if (_moods.TryGetValue(g, out var wm)) { wm.madPokes = 0; wm.annoyance = Mathf.Min(wm.annoyance, _levelAt[3] + 0.5f); }
                yield break;
            }
            if (_eatOnDrop.Value)
            {
                _warnedGulp.Remove(CharOf(g));
                yield return new WaitForSeconds(2.5f);
                yield return Gulp(g);
                if (quit) yield return new WaitForSeconds(_quitDelay.Value);
            }
            else if (quit)
            {
                // Her angry line first, then a short pause before the game closes.
                yield return new WaitForSeconds(3.5f + _quitDelay.Value);
            }
            else yield return new WaitForSeconds(2.5f);
            _dropping = false;
            if (quit) { Application.Quit(); yield break; }
            _moods.Clear();
            _lastLevel.Clear();
            if (PunishMode)
            {
                _punishBy = g.dialogue != null ? g.dialogue.character : CharacterType.None;
                _punishShrink = _drops >= _quitAfter.Value && !_eatOnDrop.Value;   // eaten is punishment enough: shrinking is for free roam
                _punishAfter = Time.realtimeSinceStartup + 1f;
            }
            if (SceneLoader.Instance != null) SceneLoader.Instance.LoadScene(0);
        }

        // ---------------------------------------------------------------- gulp: she has had enough of you in her hand

        private bool _eating;
        private float _blackout;
        private Texture2D _black;

        private Texture2D _vignette;

        // ---- her breath fogs the view near her mouth; after the warning gulp the view is wet for a while
        private Texture2D _fogTex;
        private float _slime, _slimeAt;

        /// <summary>0 below e0, 1 above e1, smooth in between (Unity's SmoothStep interpolates between its first two arguments instead).</summary>
        private static float Edge(float e0, float e1, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(e0, e1, x));

        /// <summary>Soft breath mist on the edges only: misty patches, a clear middle, and clear trails where drops ran down.</summary>
        private static Texture2D MakeFog()
        {
            const int n = 512;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            // drop trails: thin wobbly lines running down through the mist, a drop at the end
            var trail = new float[n * n];
            var rnd = new System.Random(5);
            for (int k = 0; k < 34; k++)
            {
                float cx = (float)rnd.NextDouble() * n;
                int y0 = n - 1 - (int)((float)rnd.NextDouble() * n * 0.6f);         // starting anywhere in the upper part
                int len = (int)(n * (0.15f + 0.45f * (float)rnd.NextDouble()));
                float wid = 1.4f + 1.4f * (float)rnd.NextDouble(), ph = (float)rnd.NextDouble() * 10f;
                for (int j = 0; j < len; j++)
                {
                    int y = y0 - j; if (y < 0) break;
                    float xc = cx + Mathf.Sin(j * 0.03f + ph) * 1.5f + Mathf.Sin(j * 0.11f + ph * 2f) * 0.6f;
                    float w = wid * (0.85f + 0.15f * Mathf.Sin(j * 0.2f + ph));
                    if (j > len - 6) w += (j - (len - 6)) * 0.45f;                     // the drop at the end, a bit wider
                    for (int x = (int)(xc - w - 2); x <= (int)(xc + w + 2); x++)
                    {
                        if (x < 0 || x >= n) continue;
                        float d = Mathf.Abs(x - xc) / w;
                        if (d < 1f) trail[y * n + x] = Mathf.Max(trail[y * n + x], 1f - Edge(0.75f, 1f, d));   // crisp edges, like a wiped line
                    }
                }
            }
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n, v = (y + 0.5f) / n;
                    float ex = Mathf.Abs(u - 0.5f) * 2f, ey = Mathf.Abs(v - 0.5f) * 2f;
                    float r = Mathf.Pow(Mathf.Pow(ex, 4f) + Mathf.Pow(ey, 4f), 0.25f);   // to the nearest edge, rounded corners
                    // a fogged bathroom mirror: an even, fine-grained film (no big blotches)
                    float low = Mathf.PerlinNoise(u * 4f + 3.1f, v * 4f + 7.7f);
                    float fine = Mathf.PerlinNoise(u * 60f + 1.7f, v * 60f + 5.3f) * 0.6f + Mathf.PerlinNoise(u * 120f, v * 120f + 2f) * 0.4f;
                    float dens = Mathf.Clamp01(0.8f + (low - 0.5f) * 0.3f + (fine - 0.5f) * 0.25f);
                    float band = Edge(0.55f, 0.95f, r + (low - 0.5f) * 0.25f);
                    float tr = trail[y * n + x];
                    float a = band * dens * (1f - 0.92f * tr);   // the trails are clear…
                    a += band * 0.1f * Mathf.Clamp01(tr * (1f - tr) * 4f);              // …with a faint wet rim
                    px[y * n + x] = new Color32(200, 204, 207, (byte)(Mathf.Clamp01(a) * 255));   // greyish, not white
                }
            t.SetPixels32(px); t.Apply();
            return t;
        }

        private Texture2D _softVignette;

        /// <summary>A gentle darkening toward the edges and corners.</summary>
        private static Texture2D MakeSoftVignette()
        {
            const int n = 256;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n - 0.5f, dy = (y + 0.5f) / n - 0.5f;
                    float a = Edge(0.45f, 1.05f, Mathf.Sqrt(dx * dx + dy * dy) * 2f);
                    px[y * n + x] = new Color32(0, 0, 0, (byte)(a * 255));
                }
            t.SetPixels32(px); t.Apply();
            return t;
        }

        /// <summary>Near her open mouth her breath mists the view – in and out with her breathing.</summary>
        private void DrawBreathFog()
        {
            if (_zoom <= 0.65f) return;   // only really close to her mouth (the zoom runs in the mouth scene and the gulp)
            _fogTex ??= MakeFog();
            float breath = 0.55f + 0.45f * Mathf.Sin(Time.time * 2f * Mathf.PI / 3.2f);   // a breath every ~3 s: mists up, clears
            float ramp = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.65f, 0.95f, _zoom));
            float a = 0.32f * ramp * breath;
            var old = GUI.color;
            _softVignette ??= MakeSoftVignette();
            GUI.color = new Color(1f, 1f, 1f, 0.3f * ramp);   // a soft dark edge under the mist (steady, not breathing)
            ODraw(new Rect(0, 0, Screen.width, Screen.height), _softVignette, ScaleMode.StretchToFill);
            GUI.color = new Color(1f, 1f, 1f, a);
            ODraw(new Rect(0, 0, Screen.width, Screen.height), _fogTex, ScaleMode.StretchToFill);
            GUI.color = old;
        }

        // The game's own underwater distortion (the acid pools): switched on while the view is wet, fading with it.
        private UnderwaterDistortionRendererFeature _uw;
        private bool _uwSearched, _uwOurs;
        private float _uwBase;

        private void UpdateWetDistort()
        {
            float wet = Mathf.Max(_slime, _blWet > 0.05f ? _blWet : 0f);   // (or by her kisses: PokeRunner.BigLove.cs)
            if (wet <= 0f && !_uwOurs) return;
            if (!_uwSearched) { _uwSearched = true; _uw = Resources.FindObjectsOfTypeAll<UnderwaterDistortionRendererFeature>().FirstOrDefault(); if (_uw == null) Log.LogInfo("[Wet] no underwater distortion found"); }
            if (_uw == null) return;
            try
            {
                if (wet > 0f)
                {
                    if (!_uwOurs)
                    {
                        if (_uw.isActive) return;   // already on (you are in acid water): leave it to the game
                        _uwOurs = true; _uwBase = _uw.settings.distortionStrength;
                        _uw.SetActive(true);
                    }
                    _uw.settings.distortionStrength = _uwBase * Mathf.Clamp01(wet * 1.2f);
                }
                else
                {
                    _uw.settings.distortionStrength = _uwBase;
                    _uw.SetActive(false);
                    _uwOurs = false;
                }
            }
            catch (Exception e) { Log.LogWarning("[Wet] " + e.Message); _uw = null; _uwOurs = false; }
        }

        /// <summary>After the warning gulp: wet, running down, then gone (~4 s).</summary>
        private void DrawSlime()
        {
            if (_slime <= 0f) return;
            float age = Time.time - _slimeAt;
            _slime = 1f - Mathf.Clamp01((age - 3f) / 5f);   // wet for ~8 s: fully for 3 s, then drying off
            if (_slime <= 0f) return;
            // (the game's underwater distortion does the wet look – see UpdateWetDistort)
        }

        private static Texture2D MakeBlack()
        {
            var t = new Texture2D(1, 1); t.SetPixel(0, 0, Color.black); t.Apply(); return t;
        }

        /// <summary>A black ring with a soft clear hole in the middle.</summary>
        private static Texture2D MakeVignette()
        {
            const int n = 256;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n - 0.5f, dy = (y + 0.5f) / n - 0.5f;
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.22f, 0.5f, Mathf.Sqrt(dx * dx + dy * dy)));
                    px[y * n + x] = new Color32(0, 0, 0, (byte)(a * 255));
                }
            t.SetPixels32(px); t.Apply();
            return t;
        }

        /// <summary>0: nothing; the corners darken first, the dark closes in, 1: all black.</summary>
        private void DrawClosingDark(float p)
        {
            _black ??= MakeBlack(); _vignette ??= MakeVignette();
            float w = Screen.width, h = Screen.height;
            float size = Mathf.Sqrt(w * w + h * h) * Mathf.Lerp(2.4f, 0f, p);
            // Whole pixels, and the black outside overlaps the ring a little: no seams.
            float x0 = Mathf.Round((w - size) / 2f), y0 = Mathf.Round((h - size) / 2f), sz = Mathf.Round(size);
            var rc = new Rect(x0, y0, sz, sz);
            if (sz > 1f) ODraw(rc, _vignette);
            const float o = 3f;
            if (rc.yMin > 0f) ODraw(new Rect(0, 0, w, rc.yMin + o), _black);
            if (rc.yMax < h) ODraw(new Rect(0, rc.yMax - o, w, h - rc.yMax + o), _black);
            if (rc.xMin > 0f) ODraw(new Rect(0, 0, rc.xMin + o, h), _black);
            if (rc.xMax < w) ODraw(new Rect(rc.xMax - o, 0, w - rc.xMax + o, h), _black);
            if (p >= 0.999f) ODraw(new Rect(0, 0, w, h), _black);
        }

        /// <summary>Her mouth opens, you are pulled in… and everything goes dark. The lobby comes after.</summary>
        private readonly HashSet<CharacterType> _warnedGulp = new HashSet<CharacterType>();
        private static CharacterType CharOf(Giantess g) => g != null && g.dialogue != null ? g.dialogue.character : CharacterType.None;

        private IEnumerator Gulp(Giantess g, bool warning = false)
        {
            if (g == null) yield break;
            Log.LogInfo($"[Drop] {g.dialogue?.character}: {(warning ? "warning gulp" : "gulp")}");
            _eating = true;
            OpenMouthScene(g);
            try { g.expressionManager.eyeOverride.SetEvent("vore eyes"); } catch { }
            float until = Time.time + 6f;
            // Near the end of the pull the corners start to darken…
            while (_zoom < 0.97f && Time.time < until) { _blackout = Mathf.Max(_blackout, 0.45f * Mathf.InverseLerp(0.55f, 0.97f, _zoom)); yield return null; }
            // …and the dark closes in.
            while (_blackout < 1f) { _blackout = Mathf.MoveTowards(_blackout, 1f, Time.deltaTime * 0.4f); yield return null; }
            if (warning)
            {
                SigBegin("GulpWarn");
                // In the dark: a taste, a slurp… and she lets you out again, all wet.
                SisterInTheDark(g, true);
                yield return new WaitForSeconds(1.6f);
                foreach (var step in (_spitSound.Value ?? "").Split(','))
                {
                    var pk = step.Split('|').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
                    if (pk.Length == 0) continue;
                    PlayGameSound(pk[UnityEngine.Random.Range(0, pk.Length)], 1.3f); Sig("Bite", 0.6f);
                    yield return new WaitForSeconds(0.9f);
                }
                yield return new WaitForSeconds(0.5f);
                _eating = false; SigEnd("GulpWarn"); _mouthOpen = false; _mouthFullAt = -1f;   // the view eases back out, like after the mouth joke
                _slime = 1f; _slimeAt = Time.time;
                try
                {
                    g.expressionManager.mouthOverride.ClearBehaviour(); g.expressionManager.eyeOverride.ClearBehaviour();
                    g.expressionManager.eyeOverride.SetEvent("frown eyes"); g.expressionManager.mouthOverride.SetEvent("frown mouth");   // merciful – but still serious
                    if (!_moods.TryGetValue(g, out var sm)) _moods[g] = sm = new Mood();
                    sm.showing = true; sm.clearAt = Time.time + 5f;
                }
                catch { }
                // she lets you off (the game's own lines from when her stomp misses you)
                var lsp = Lines.For(CharOf(g));
                var dmS = DialogueManager.Instance;
                if (lsp?.Spared != null && dmS != null)
                {
                    var line = PickLine(g, lsp.Spared);
                    dmS.InterruptCurrentDialogue();
                    dmS.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, line.expression, line.key));
                    _nextTalk = Time.time + _talkCooldown.Value;
                    Log.LogInfo($"[Talk] {line.key}");
                }
                while (_blackout > 0f) { _blackout = Mathf.MoveTowards(_blackout, 0f, Time.deltaTime * 0.8f); yield return null; }
                yield break;
            }
            SisterInTheDark(g, false);
            // In the dark: she presses down – the shield holds for a moment, then pops…
            yield return new WaitForSeconds(1.5f);
            SigBegin("GulpKill"); try { PlayerDriver.LocalPlayer?.BreakShield(); } catch { }
            Log.LogInfo("[Drop] shield popped before the crunch");
            yield return new WaitForSeconds(0.9f);
            // …then crunch, chew, swallow… and the end.
            foreach (var step in (_gulpSound.Value ?? "").Split(','))
            {
                var pick = step.Split('|').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
                if (pick.Length == 0) continue;
                PlayGameSound(pick[UnityEngine.Random.Range(0, pick.Length)], 1.5f); Sig("Bite");
                yield return new WaitForSeconds(0.8f);
            }
            yield return new WaitForSeconds(1f);     // a moment in the dark…
            // Behind the dark: put everything back.
            _eating = false; SigEnd("GulpKill"); _mouthOpen = false; _zoom = 0f; _mouthFullAt = -1f;
            try { g.expressionManager.mouthOverride.ClearBehaviour(); g.expressionManager.eyeOverride.ClearBehaviour(); g.expressionManager.eyeOverride.ClearEvent(); g.expressionManager.mouthOverride.ClearEvent(); } catch { }
            var cam = Camera.main; if (cam != null && _fovActive) cam.fieldOfView = _fovBase;
            StartCoroutine(LiftBlackout());
        }

        /// <summary>The dark lifts once you are back in the lobby (or after a while, whatever happens).</summary>
        private IEnumerator LiftBlackout()
        {
            float give = Time.realtimeSinceStartup + 20f;
            yield return new WaitForSecondsRealtime(1f);
            while (Time.realtimeSinceStartup < give && (SceneLoader.InSceneTransition || SetupManager.Instance == null || !SetupManager.Instance.isLobby || PlayerDriver.LocalPlayer == null))
                yield return null;
            yield return new WaitForSecondsRealtime(0.5f);
            while (_blackout > 0f) { _blackout = Mathf.MoveTowards(_blackout, 0f, Time.unscaledDeltaTime * 0.8f); yield return null; }
        }
    }
}
