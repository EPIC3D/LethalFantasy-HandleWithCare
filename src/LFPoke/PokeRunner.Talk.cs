using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Little conversations with Akipo (lobby free roam): she asks, you answer with your head and eyes (PokeRunner.Ask.cs).
    /// Besides yes and no: head hung low (sorry / shy), eyes up and away ("wasn't me"), or silently looking into her eyes.
    /// - You annoyed her: "are you doing this on purpose?" – what counts is whether you keep to your answer.
    /// - On all fours, while she can see you: "enjoying the view?" and the like. A "no" costs nothing there.
    /// </summary>
    public partial class PokeRunner
    {
        private enum Answer { None, Yes, No, Sorry, Innocent, Stare }

        private const float TalkSeconds = 10f, HoldLook = 1.2f, TalkSees = 100f;   // she waits; a look has to be held; degrees off her front within which she sees you
        private const float PromiseSeconds = 30f, PurposeAgain = 90f;

        private static bool IsTalk(AskFor a) => a == AskFor.Purpose || a == AskFor.Funny || a == AskFor.View || a == AskFor.Peace;

        private static readonly (string, DialogueExpression)[] PurposeLines = { ("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_ANGER_D_1", DialogueExpression.Frustrated) };      // Are you doing this on purpose?
        private static readonly (string, DialogueExpression)[] FunnyLines = { ("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_ANGER_D_2", DialogueExpression.Frown) };             // Do you really think it's funny to keep pushing me like this?
        private static readonly (string, DialogueExpression)[] BelieveLines = { ("AKIPO_DIALOGUE_STATUE_ATTACK_FIRST_5_1", DialogueExpression.Smile) };                         // I understand you didn't mean for that to happen
        private static readonly (string, DialogueExpression)[] ListenedLines = { ("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_APOLOGY_3", DialogueExpression.Smile) };          // It means a lot that you listened
        private static readonly (string, DialogueExpression)[] SorryLines = { ("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_APOLOGY_1", DialogueExpression.Glowing) };           // Thank you! I appreciate you saying that
        private static readonly (string, DialogueExpression)[] SuspectLines = { ("AKIPO_DIALOGUE_STATUE_ATTACK_REPEAT_4_1", DialogueExpression.Smug) };                         // At this rate, I'm starting to think you're doing it on purpose
        private static readonly (string, DialogueExpression)[] ListenLines = { ("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_ANGER_B_1", DialogueExpression.Frustrated) };       // Are you even listening to me?
        private static readonly (string, DialogueExpression)[] EnoughLines = { ("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_ANGER_E_1", DialogueExpression.Angry) };            // Enough

        private static readonly (string, DialogueExpression)[] ViewLines =
        {
            ("AKIPO_DIALOGUE_IDLE_STARING_1", DialogueExpression.Smug),      // Enjoying the view?
            ("AKIPO_DIALOGUE_HOUSE_IDLE_12", DialogueExpression.Smug),       // Hey, does being that small make my everything look big?
            ("AKIPO_DIALOGUE_IDLE_STARING_13", DialogueExpression.Laugh),    // Do I see you drooling?
            ("AKIPO_DIALOGUE_IDLE_STARING_3", DialogueExpression.Smug),      // There's a lot of me to look at, isn't there?
            ("AKIPO_DIALOGUE_IDLE_STARING_11", DialogueExpression.Smug),     // It's a lot to take in, isn't it?
        };
        private static readonly (string, DialogueExpression)[] ViewYesLines =
        {
            ("AKIPO_DIALOGUE_IDLE_STARING_8", DialogueExpression.Embarrased),   // Tee-hee, you're going to make me blush
            ("AKIPO_DIALOGUE_GROW_END_10_3", DialogueExpression.Laugh),         // Whichever, I'm glad you enjoyed it!
        };
        private static readonly (string, DialogueExpression)[] ViewShyLines = { ("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_12", DialogueExpression.Glowing) };      // You know… I've never met somebody quite like you
        private static readonly (string, DialogueExpression)[] ViewInnocentLines = { ("AKIPO_DIALOGUE_IDLE_STARING_17", DialogueExpression.Smug) };           // You know I can tell when you're looking at me, even when you are so teeny tiny
        private static readonly (string, DialogueExpression)[] ViewStareLines = { ("AKIPO_DIALOGUE_IDLE_STARING_16", DialogueExpression.EmbarrasedMax) };     // You staring at me like that… it's making me blush…

        private int _viewLast = -1;
        private bool _purposeAsked; private float _purposeAt = -999f;                 // once each time she gets annoyed
        private Giantess _promiseG; private float _promiseUntil, _promisePoke; private int _promiseLvl;   // you said it wasn't on purpose / sorry: she remembers
        private float _talkLowT, _talkHighT, _talkEyesT, _talkSeenT, _talkLowest;

        private void TalkReset() { WhistleReady(); _talkLowT = _talkHighT = _talkEyesT = _talkSeenT = 0f; _talkLowest = 999f; }

        /// <summary>LateUpdate: is there something she wants to ask? And did you keep your word?</summary>
        private void TalkWatch(PlayerDriver pl)
        {
            KeepPromise();
            if (!_askOn.Value || !_talk.Value || _askFor != AskFor.None || !PetYouFree(pl)) return;
            foreach (var g in AllGiantesses())
            {
                if (!IsAkipo(g) || !_moods.TryGetValue(g, out var m)) continue;
                int lvl = LevelOf(m.annoyance);
                if (lvl == 0) _purposeAsked = false;
                float since = Time.time - m.lastPoke;
                if (lvl != 2 || _purposeAsked || Time.time - _purposeAt < PurposeAgain || _promiseG == g || since < 1.2f || since > 12f) return;
                if (_strokeG != null || _kneadG != null || _chargeG != null || HangingNow || !TalkSeesYou(g, pl) || TurnedAway(g) > FaceHer) return;
                if (DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress) return;   // she finishes her sentence first
                _purposeAsked = true; _purposeAt = Time.time;
                Ask(g, AskFor.Purpose);
                return;
            }
        }

        /// <summary>Standing idle or still on all fours, you near and before her.</summary>
        private bool TalkSeesYou(Giantess g, PlayerDriver pl)
        {
            if (g == null || pl == null || !(FoursStill(g) || (CanAnimate(g) && !Fidgeting(g)))) return false;
            PetWhere(g, pl.transform.position, out float d, out float a);
            return d <= FoursLeave && (a <= TalkSees || (FoursStill(g) && UnderHerChest(g, pl.transform.position)));
        }

        /// <summary>On all fours, instead of just teasing you. False = she can't see you (or no questions wanted).</summary>
        private bool AskView(Giantess g)
        {
            if (!_askOn.Value || !_talk.Value || _askFor != AskFor.None || MoodLevel(g) >= 2 || !TalkSeesYou(g, PlayerDriver.LocalPlayer) || TurnedAway(g) > FaceHer) return false;
            if (DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress) return false;
            Ask(g, AskFor.View);
            return true;
        }

        private (string, DialogueExpression)[] TalkQuestion(AskFor what)
        {
            if (what == AskFor.Purpose) return PurposeLines;
            if (what == AskFor.Funny) return FunnyLines;
            if (what == AskFor.Peace) return PeaceLines;
            int i = Random.Range(0, ViewLines.Length); if (i == _viewLast) i = (i + 1) % ViewLines.Length;
            _viewLast = i;
            return new[] { ViewLines[i] };
        }

        /// <summary>Looks that are held instead of moved. atEnd: her patience is over – did you look into her eyes all the while?</summary>
        private Answer TalkLook(Giantess g, Camera cam, bool atEnd)
        {
            if (atEnd && _talkHighT > 0.4f) return Answer.Innocent;   // out of time in the middle of your tune
            if (atEnd) return _talkSeenT > 3f && _talkEyesT > 0.75f * _talkSeenT ? Answer.Stare : Answer.None;
            var head = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head == null) return Answer.None;
            float dt = Time.deltaTime, down = Mathf.DeltaAngle(0f, cam.transform.eulerAngles.x), off = Vector3.Angle(cam.transform.forward, head.position - cam.transform.position);
            _talkLowest = Mathf.Min(_talkLowest, down);
            _talkSeenT += dt; if (off < 20f) _talkEyesT += dt;
            // head hung: clearly lower than before (you may have been looking at her feet when she asked)
            _talkLowT = down > 22f && down > _talkLowest + 20f && off > 22f ? _talkLowT + dt : 0f;
            _talkHighT = down < -20f && off > 25f ? _talkHighT + dt : 0f;
            if (_talkHighT > 0.4f && !_whistling) Whistle();
            else if (_talkHighT <= 0f && _whistling) WhistleStop();   // you look back at her: caught
            float tune = _whistling && _whistleTune != null ? 0.4f + _whistleTune.length + 0.2f : HoldLook;   // she hears you out
            return _talkLowT > HoldLook ? Answer.Sorry : _talkHighT > Mathf.Max(HoldLook, tune) ? Answer.Innocent : Answer.None;
        }

        // ---- "wasn't me": you whistle a carefree little tune, made of the steady note in the game's own whistle (the one that calls her)
        private static readonly (int semi, float len)[] WhistleNotes = { (-8, 0.17f), (-5, 0.17f), (-1, 0.32f), (0, 0.09f), (-3, 0.17f), (-5, 0.17f), (-8, 0.4f) };   // 4th: a breath
        private const int WhistleBreath = 3;
        private AudioClip _whistleTune; private AudioSource _whistleSrc; private bool _whistling;

        private void WhistleReady()
        {
            WhistleStop();
            if (_whistleTune != null) return;
            try
            {
                var c = AudioManager.Instance != null ? AudioManager.Instance.GetRandomAudioClip(SoundType.PlayerCallGiantess) : null;
                if (c == null) return;
                if (c.loadState != AudioDataLoadState.Loaded) c.LoadAudioData();
                var d = new float[c.samples * c.channels];
                if (c.length < 0.9f || !c.GetData(d, 0)) return;   // (not loaded yet: next time; until then the plain whistle)
                int rate = c.frequency, ch = c.channels; float from = 0.53f * rate, room = 0.34f * rate;
                float total = 0f; foreach (var n in WhistleNotes) total += n.len;
                var o = new float[(int)(total * rate) + 1]; int at = 0;
                for (int k = 0; k < WhistleNotes.Length; k++)
                {
                    int len = (int)(WhistleNotes[k].len * rate);
                    if (k != WhistleBreath)
                    {
                        float step = Mathf.Min(Mathf.Pow(2f, WhistleNotes[k].semi / 12f), room / len);
                        for (int i = 0; i < len && at + i < o.Length; i++)
                        {
                            float x = from + i * step; int j = (int)x; float f = x - j;
                            float env = Mathf.Clamp01(i / (0.02f * rate)) * Mathf.Clamp01((len - i) / (0.045f * rate));
                            o[at + i] = Mathf.Lerp(d[j * ch], d[(j + 1) * ch], f) * env;
                        }
                    }
                    at += len;
                }
                var t = AudioClip.Create("LFPokeWhistle", o.Length, 1, rate, false); t.SetData(o, 0);
                _whistleTune = t;
                Log.LogInfo($"[Talk] whistle ready ({t.length:F1} s)");
            }
            catch (System.Exception e) { Log.LogWarning("[Talk] whistle: " + e.Message); }
        }

        private void Whistle()
        {
            _whistling = true;
            try
            {
                var cam = PlayerDriver.LocalPlayer != null ? PlayerDriver.LocalPlayer.cameraAudioSFX : null;
                if (_whistleTune == null) { cam?.PlayAudioOneshot(SoundType.PlayerCallGiantess, 0.35f); return; }
                if (_whistleSrc == null) { _whistleSrc = gameObject.AddComponent<AudioSource>(); _whistleSrc.playOnAwake = false; _whistleSrc.spatialBlend = 0f; }
                if (cam != null && cam.audioSource != null) _whistleSrc.outputAudioMixerGroup = cam.audioSource.outputAudioMixerGroup;   // follows the game's volume
                _whistleSrc.clip = _whistleTune; _whistleSrc.volume = 0.45f; _whistleSrc.pitch = Random.Range(0.96f, 1.04f); _whistleSrc.Play();
            }
            catch (System.Exception e) { Log.LogWarning("[Talk] whistle: " + e.Message); }
        }

        private void WhistleStop() { _whistling = false; if (_whistleSrc != null && _whistleSrc.isPlaying) _whistleSrc.Stop(); }

        private void TalkAnswer(Giantess g, AskFor what, Answer a)
        {
            Log.LogInfo($"[Talk] {what}: {a}");
            if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
            if (what == AskFor.Purpose && a == Answer.Yes) { Ask(g, AskFor.Funny); return; }   // honest, but cheeky: she wants to know
            AskEnd();
            if (a == Answer.None) return;
            AskHush();
            (string, DialogueExpression)[] say = null;
            if (what == AskFor.View)
            {
                switch (a)
                {
                    case Answer.Yes: say = ViewYesLines; Fonder(m, 0.4f); break;
                    case Answer.Sorry: say = ViewShyLines; Fonder(m, 0.4f); break;
                    case Answer.Stare: say = ViewStareLines; Fonder(m, 0.5f); break;
                    case Answer.Innocent: say = ViewInnocentLines; Fonder(m, 0.2f); break;
                    case Answer.No: TalkFace(g, m, "shock eyes", "shy mouth"); return;   // oh? no hard feelings
                }
                if (a != Answer.Innocent) HeartsAtHand(g, HumanBodyBones.Head);
            }
            else if (what == AskFor.Peace)
            {
                switch (a)
                {
                    case Answer.Sorry: case Answer.Yes: say = ForgivenLines; _sulkShownG = null; Promise(g, m); Milder(m, 1f); break;
                    case Answer.Innocent: say = SuspectLines; Promise(g, m); Milder(m, 0.5f); break;
                    case Answer.Stare: say = ListenLines; break;
                    case Answer.No: SulkAway(g); return;   // no? then no
                }
            }
            else
            {
                switch (a)
                {
                    case Answer.No: say = what == AskFor.Purpose ? BelieveLines : ListenedLines; Promise(g, m); Milder(m, 1f); break;
                    case Answer.Sorry: say = SorryLines; Promise(g, m); Milder(m, 1f); Fonder(m, 0.3f); break;
                    case Answer.Innocent: say = SuspectLines; Promise(g, m); Milder(m, 0.5f); break;   // she doesn't believe a word, but it is funny
                    case Answer.Stare: say = ListenLines; break;
                    case Answer.Yes: say = EnoughLines; Crosser(m, LevelOf(m.annoyance) + 1); break;
                }
            }
            SayIdle(CharacterType.Akipo, say, queue: true);
        }

        private void Fonder(Mood m, float by) => m.goodwill = Mathf.Min(GoodwillCap(m), m.goodwill + by);

        /// <summary>Down by that share of a level.</summary>
        private void Milder(Mood m, float levels)
        {
            int l = LevelOf(m.annoyance); if (l == 0) return;
            float room = _levelAt[l] - _levelAt[l - 1];
            m.annoyance = Mathf.Max(0f, levels >= 1f ? Mathf.Min(m.annoyance - room, _levelAt[l] - 0.5f) : m.annoyance - room * levels);
            m.peakLvl = LevelOf(m.annoyance);
        }

        private void Crosser(Mood m, int level)
        {
            m.annoyance = Mathf.Max(m.annoyance, _levelAt[Mathf.Clamp(level, 0, _levelAt.Length - 1)] + 0.2f);
            m.goodwill = 0f; m.lastPoke = Time.time;
        }

        private void Promise(Giantess g, Mood m) { _promiseG = g; _promiseUntil = Time.time + PromiseSeconds; _promisePoke = m.lastPoke; _promiseLvl = LevelOf(m.annoyance); }

        /// <summary>You said it wasn't on purpose (or sorry) and annoy her again right after: worse than before.</summary>
        private void KeepPromise()
        {
            if (_promiseG is null) return;
            var g = _promiseG;
            if (g == null || Time.time > _promiseUntil || !_moods.TryGetValue(g, out var m)) { _promiseG = null; return; }
            if (m.lastPoke <= _promisePoke) return;
            if (LevelOf(m.annoyance) == 0) { _promisePoke = m.lastPoke; return; }   // (she liked it, or hardly minds)
            _promiseG = null;
            Log.LogInfo("[Talk] you broke your word");
            Crosser(m, _promiseLvl + 1);
            AskHush();
            SayIdle(CharacterType.Akipo, ListenLines, queue: true);
        }

        private void TalkFace(Giantess g, Mood m, string eyes, string mouth)
        {
            try { g.expressionManager.eyeOverride.SetEvent(eyes); g.expressionManager.mouthOverride.SetEvent(mouth); m.showing = true; m.clearAt = Time.time + 2f; } catch { }
        }
    }
}
