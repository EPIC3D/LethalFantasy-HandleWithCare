using System.Linq;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo sits on the edge of a bed: she talks (a few words about the day, and once you know each other better bits of her story), and when it is
    /// time she asks whether you two should rest. Nod: she lies down, and in a double bed so do you. Shake your head: she stays up and talks on. No answer: she lies down by herself.
    /// </summary>
    public partial class PokeRunner
    {
        private const float BeAnswer = 14f, BeStoryFrom = 0.5f;   // seconds she waits; how fond of you she has to be to tell her story (0 to 1)
        private readonly SwingMeter _beNod = new SwingMeter(NodSwing), _beShake = new SwingMeter(ShakeSwing);
        private bool _beAsk, _beYes, _beJoined; private float _beAt, _beHint, _beNext = -1f, _beJoin = -1f; private int _beStory, _beSmall;

        private static readonly string[][] BeDay = {
            new[] { "IDLE_DAYTIME_3" },                                  // My goodness the sun is beautiful
            new[] { "IDLE_DAYTIME_5" },                                  // Today's forecast, sunny with a chance of shrine maiden
            new[] { "IDLE_DAYTIME_7" },                                  // This day is so lovely… just like me, hehehe
        };
        private static readonly string[][] BeNight = {
            new[] { "IDLE_NIGHTTIME_2" },                                // It's so peaceful this evening
            new[] { "IDLE_NIGHTTIME_4" },                                // What a calm and lovely night
            new[] { "IDLE_NIGHTTIME_6" },                                // The night air is so soothing
        };
        private static readonly string[][] BeStories = {
            new[] { "EVENT_LAP_RAMBLE_16", "EVENT_LAP_RAMBLE_17", "EVENT_LAP_RAMBLE_18" },                          // A small little village… / I decided to pass by to rest a bit… / The urges inside me… finally quieted down…
            new[] { "EVENT_LAP_RAMBLE_60", "EVENT_LAP_RAMBLE_61", "EVENT_LAP_RAMBLE_62" },                          // But then… you showed up / You looked so small… / You even agreed to help me out!
            new[] { "EVENT_LAP_RAMBLE_26", "EVENT_LAP_RAMBLE_27", "EVENT_LAP_RAMBLE_28", "EVENT_LAP_RAMBLE_30" },   // …the village was already abandoned / I didn't scare them off… / Maybe they saw me coming…?
            new[] { "EVENT_LAP_RAMBLE_68", "EVENT_LAP_RAMBLE_69", "EVENT_LAP_RAMBLE_70" },                          // …you were… amazing / Quick, clever, and foolish… / You moved like you lived under a giant…
            new[] { "EVENT_LAP_RAMBLE_32", "EVENT_LAP_RAMBLE_33", "EVENT_LAP_RAMBLE_34", "EVENT_LAP_RAMBLE_39" },   // I saw footprints… / Not mine / And they were huge… / But whose footprints were those…
            new[] { "EVENT_LAP_RAMBLE_43", "EVENT_LAP_RAMBLE_44", "EVENT_LAP_RAMBLE_45", "EVENT_LAP_RAMBLE_46" },   // "I'm just hungry." / So I searched the houses… / I found some food… / Not enough for… me
            new[] { "EVENT_LAP_RAMBLE_71", "EVENT_LAP_RAMBLE_72", "EVENT_LAP_RAMBLE_73" },                          // …I felt a little more… happy / Not because… / But because I wasn't alone anymore
        };

        // questions meanwhile: nod or shake your head. when: 0 any time, 1 by day, 2 in the evening, 3 right after a bit of her story; story: only once she is fond of you
        private sealed class BeQ { public string[] ask, yes, no; public int when; public bool story; public DialogueExpression e = DialogueExpression.NeutralTilt; }
        private static readonly BeQ[] BeQs = {
            new BeQ { ask = new[] { "FOOTGRAB_HOLD_MEDIUM_5" }, yes = new[] { "GREETINGS_A_10" }, no = new[] { "EVENT_LAP_INTRO_I_4" } },                      // Are you good, little one? / Oh, wonderful! / But I worry what'll happen if you keep pushing yourself like that…
            new BeQ { ask = new[] { "IDLE_DAYTIME_4" }, yes = new[] { "IDLE_DAYTIME_6" }, no = new[] { "IDLE_DAYTIME_7" }, when = 1 },                       // Such a perfect day, wouldn't you agree? / Picture perfect day today / This day is so lovely… just like me, hehehe
            new BeQ { ask = new[] { "HOUSE_IDLE_13" }, yes = new[] { "IDLE_STARING_8" }, no = new[] { "HOUSE_IDLE_3" }, e = DialogueExpression.Smug },        // Do you like what you see? / Tee-hee, you're going to make me blush / What? I'm allowed to stare
            new BeQ { ask = new[] { "EVENT_LAP_RAMBLE_78" }, yes = new[] { "EVENT_LAP_RAMBLE_79" }, no = new[] { "EVENT_LAP_RAMBLE_80" }, when = 3, e = DialogueExpression.Embarrased },   // I was rambling again, wasn't I? / I'm sorry!… / And I'm impressed. You stayed awake through the entire thing
            new BeQ { ask = new[] { "EVENT_LAP_RAMBLE_1" }, yes = new[] { "EVENT_LAP_RAMBLE_80" }, no = new[] { "EVENT_LAP_FALLASLEEP_1" }, when = 3 },        // …Little one, are you still awake? / And I'm impressed… / Oh?! You're already falling asleep?
            new BeQ { ask = new[] { "EVENT_NIGHTGOWN_START_1_11" }, yes = new[] { "EVENT_NIGHTGOWN_STORY_1_2", "EVENT_NIGHTGOWN_STORY_1_6", "EVENT_NIGHTGOWN_STORY_1_7" }, no = new[] { "EVENT_HUG_NOTHANKYOU_1" }, story = true },   // …Would you like to hear more about when I started growing? / Sometime early in my adulthood… / I grew several centimeters overnight… / I got quite tall in as little as ten days… hehe
        };
        private BeQ _beQ; private int _beTurn; private bool _beTold; private readonly System.Collections.Generic.Queue<BeQ> _beLast = new System.Collections.Generic.Queue<BeQ>();

        private BeQ BePick(bool fond)
        {
            BeQ pick = null; int fits = 0;
            foreach (var q in BeQs) if (!_beLast.Contains(q) && (!q.story || fond) && (q.when == 0 || q.when == 1 && !TinyLate || q.when == 2 && TinyLate || q.when == 3 && _beTold) && Random.value < 1f / ++fits) pick = q;
            if (pick != null) { _beLast.Enqueue(pick); if (_beLast.Count > 3) _beLast.Dequeue(); }
            return pick;
        }

        private void BeSay(string[] keys, DialogueExpression e) { foreach (var k in keys) SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_" + k, e), true); }

        /// <summary>Every frame she sits on a bed (on: really sits, nothing else going on). t: her own clock, lieAt and stay are on it.</summary>
        private void BedEdge(Giantess g, Camera cam, Seat s, bool on, bool sleepy, bool late, float t, ref float lieAt, ref float stay, ref bool said)
        {
            if (!on || cam == null) { _beAsk = _beYes = _beTold = false; _beQ = null; _bjStage = 0; _beNext = -1f; return; }
            _beSeat = s; _beFrame = Time.frameCount; _beSoon = t > lieAt - 1f && !_beAsk && _beQ == null && _bjStage == 0 && !(DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress) && !_askOn.Value;
            if (lieAt < float.MaxValue) stay = Mathf.Max(stay, lieAt + 30f);
            if (sleepy || Time.timeScale <= 0f) return;
            if (_beNext < 0f) _beNext = t + 4f;
            var head = g.animator.GetBoneTransform(HumanBodyBones.Head); if (head == null) return;
            Vector3 to = head.position - YouEye(cam); bool here = to.magnitude < 4f, busy = DialogueManager.Instance == null || DialogueManager.Instance.IsInProgress;

            if (_bjStage > 0)
            {
                if (lieAt < float.MaxValue) lieAt = Mathf.Max(lieAt, t + 12f); _beNext = t + 6f;
                if (here) BedJokeTick(cam, to, busy); else _bjStage = 0; return;
            }
            if (_beAsk)
            {
                if (_beQ != null)
                {
                    if (lieAt < float.MaxValue) lieAt = Mathf.Max(lieAt, t + 6f);   // (first this, then to bed)
                    if (Time.time - _beAt > BeAnswer || !here) { Log.LogInfo("[Bed] no answer"); _beAsk = false; _beQ = null; _beNext = t + 4f; return; }
                }
                if (Time.time - _beAt < 1.2f || Vector3.Angle(cam.transform.forward, to) > 45f) { _beNod.Reset(); _beShake.Reset(); return; }
                int nods = _beNod.Add(cam.transform.eulerAngles.x), shakes = _beShake.Add(cam.transform.eulerAngles.y);
                if (nods >= Swings || shakes >= Swings)
                {
                    bool yes = nods >= Swings && nods >= shakes; _beAsk = false; Found("nod"); AskHush();
                    if (_beQ != null)
                    {
                        var q = _beQ; _beQ = null; _beNext = t + 7f; Log.LogInfo($"[Bed] you {(yes ? "nod" : "shake your head")}: {q.ask[0]}");
                        TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 4f); if (yes) TinyNodYes(1.1f); else TinyShake(1.1f, 1.5f);
                        BeSay(yes ? q.yes : q.no, yes ? DialogueExpression.Happy : DialogueExpression.Smile); return;
                    }
                    bool room = Mathf.Abs(s.bed.InverseTransformPoint(s.p).x) > 0.55f; Log.LogInfo($"[Bed] you {(yes ? "nod" : "shake your head")}{(yes && !room ? " (no room for you in this one)" : "")}");
                    if (yes)
                    {
                        _beYes = true; lieAt = t + 1.2f; said = true; TinyNodYes(1.1f); TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 4f);
                        if (room) { _beJoin = Time.time + 25f; BeSay(new[] { "EVENT_LAP_INTRO_F_1" }, DialogueExpression.OpenSmile); }   // Good! Come here then
                    }
                    else { lieAt = t + Random.Range(35f, 50f); _beNext = t + 7f; BeSay(new[] { "EVENT_HUG_NOTHANKYOU_1" }, DialogueExpression.Smile); }   // Oh, not interested? That's okay!
                    return;
                }
                if (Time.time > _beHint) { _beHint = Time.time + 5f; TinyNodYes(1.2f); }   // "yes?"
                return;
            }
            if (busy) { _beNext = Mathf.Max(_beNext, t + 5f); if (lieAt < float.MaxValue) lieAt = Mathf.Max(lieAt, t + 1.5f); return; }   // (she finishes what she is saying)
            if (_beYes) return;   // (you said yes: she lies down now, no more questions)
            if (_askOn.Value && _talk.Value && here && _askFor == AskFor.None && t > lieAt - 0.5f)
            {
                _beQ = null; _beAsk = true; _beAt = Time.time; _beHint = Time.time + 5f; lieAt = t + BeAnswer; said = true; _beNod.Reset(); _beShake.Reset(); Log.LogInfo("[Bed] she asks: shall we rest? (nod or shake your head)");
                BeSay(late ? new[] { "EVENT_NIGHTGOWN_QUICK_1_6" } : new[] { "EVENT_LAP_INTRO_I_2", "EVENT_LAP_RAMBLE_82" }, DialogueExpression.NeutralTilt);   // It's getting late. Let's get some rest, shall we?… | You seem tired… / Please… sleep for me
                return;
            }
            if (t < _beNext || !here || t > lieAt - 4f) return;
            _beNext = t + Random.Range(6f, 10f);
            bool fond = Personality.Affection(CharacterType.Akipo) >= BeStoryFrom;
            if (_askOn.Value && _talk.Value && _askFor == AskFor.None && _beTurn++ % 2 == 1 && (_beQ = BePick(fond)) != null)   // every other time she asks you something
            {
                _beAsk = true; _beAt = Time.time; _beHint = Time.time + 5f; _beTold = false; _beNod.Reset(); _beShake.Reset(); Log.LogInfo($"[Bed] she asks: {_beQ.ask[0]} (nod or shake your head)");
                BeSay(_beQ.ask, _beQ.e); return;
            }
            bool story = fond && _beSmall % 3 != 0; if (!story) { var a = TinyLate ? BeNight : BeDay; BeSay(a[_beSmall / 3 % a.Length], DialogueExpression.Smile); } else BeSay(BeStories[_beStory++ % BeStories.Length], DialogueExpression.Neutral);
            _beTold = story; if (fond) _beSmall++; else _beSmall += 3;
            Log.LogInfo("[Bed] she talks: " + (story ? "her story" : "the day"));
        }

        // ---- you put her on a bed: she gets the wrong idea, and waits for your answer
        private int _bjStage; private float _bjAt, _bjHint, _bjDown;   // 1 "you're serious?", 2 she has turned you down
        private void BedJokeAsk()
        {
            _bjStage = 1; _bjAt = Time.time; _bjHint = Time.time + 4f; _beNod.Reset(); _beShake.Reset(); _bjRound++; TinySmile(ExpressionEnum.EmbarrasedMax, ExpressionEnum.MouthO, 7f); TinyShake(1.6f, 2f);
            BeSay(new[] { "EVENT_LAP_CUTE_1" }, DialogueExpression.Embarrased);   // You're… you're serious?
        }

        private void BedJokeTick(Camera cam, Vector3 to, bool busy)
        {
            float now = Time.time, off = Vector3.Angle(cam.transform.forward, to), down = Mathf.DeltaAngle(0f, cam.transform.eulerAngles.x);
            if (_bjStage == 1)
            {
                bool none = now - _bjAt > 9f; int nods = 0, shakes = 0;
                if (now - _bjAt < 1.2f || off > 45f) { _beNod.Reset(); _beShake.Reset(); } else { nods = _beNod.Add(cam.transform.eulerAngles.x); shakes = _beShake.Add(cam.transform.eulerAngles.y); }
                if (!none && nods < Swings && shakes < Swings) { if (now > _bjHint) { _bjHint = now + 5f; TinyNodYes(1.2f); } return; }
                bool yes = !none && nods >= Swings && nods >= shakes; Log.LogInfo($"[Bed] serious? {(none ? "no answer" : yes ? "you nod" : "you shake your head")}"); if (!none) { Found("nod"); AskHush(); }
                if (!none && !yes) { _bjStage = 0; TinySmile(ExpressionEnum.EmbarrasedMin, ExpressionEnum.MouthSmile, 5f); BeSay(new[] { "EVENT_HUG_CURSE_1" }, DialogueExpression.Embarrased); return; }   // Oh, never mind that!
                _bjStage = 2; _bjAt = now; _bjDown = 0f; TinySmile(ExpressionEnum.EmbarrasedMax, ExpressionEnum.MouthSmile, 8f);
                BeSay(yes ? new[] { "EVENT_LAP_CUTE_5", "EVENT_LAP_CUTE_6" } : new[] { "EVENT_LAP_CUTE_6" }, DialogueExpression.Embarrased);   // I… greatly appreciate your kind words you charming little thing / But… I don't think I'm ready for a relationship yet
                return;
            }
            // turned down: do you hang your head, away from her?
            if (busy) _bjAt = now;
            _bjDown = down > 28f && off > 30f ? _bjDown + Time.deltaTime : 0f;
            if (_bjDown > 1f && !busy)
            {
                _bjStage = 0; Log.LogInfo("[Bed] you look down, sad: she feels sorry"); TinySmile(ExpressionEnum.Sad, ExpressionEnum.MouthO, 5f);
                BeSay(new[] { "EVENT_LAP_CUTE_10" }, DialogueExpression.Sad);                                                       // Anyway, I'm glad you're helping me. I'm sorry to turn you down
                BeSay(new[] { _bjRound % 2 == 1 ? "EVENT_LAP_CUTE_9" : "EVENT_LAP_CUTE_11" }, DialogueExpression.Smile);            // Well… the best things in life aren't easy. You'd probably want the challenge / Even if your reason is a little… embarrassing for me, I'm happy to hear it
            }
            else if (now - _bjAt > 8f) _bjStage = 0;
        }

        /// <summary>She lies there: you nodded, so you lie down too.</summary>
        private void BedJoin()
        {
            if (_beJoin < 0f) return;
            if (Time.time > _beJoin || _bsOn) { _beJoin = -1f; return; }
            if (!BedSleepCan(true)) return;
            _beJoin = -1f; _beJoined = true; BedSleepStart();
        }
    }
}
