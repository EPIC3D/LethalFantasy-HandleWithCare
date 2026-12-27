using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// On her palms she asks you something now and then; you answer with your head: nod = yes, shake it = no (looking about at her face). Some answers do
    /// something: a walk, a house, a bit more of her, down again. No answer: she lets it go.
    /// </summary>
    public partial class PokeRunner
    {
        private enum PtDo { None, Walk, Stomp, Grow, Down, Near, Kiss, Poke, Whole, Glow, Rainbow }
        private sealed class PtQ { public string ask, yes, no; public PtDo then; public bool day; public PtQ(string a, string y, string n, PtDo d = PtDo.None, bool day = false) { ask = a; yes = y; no = n; then = d; this.day = day; } }
        private static readonly PtQ[] PtAll = {
            new PtQ("IDLE_DAYTIME_4", "IDLE_DAYTIME_6", "IDLE_DAYTIME_7", day: true),                            // Such a perfect day, wouldn't you agree? / Picture perfect day today / This day is so lovely… just like me, hehehe
            new PtQ("IDLE_STARING_11", "FOOTGRAB_HOLD_REALLYLONG_6", "ATTACK_STOMP_TOOSMALL_3_2"),               // It's a lot to take in, isn't it? / Take all the time you need / I guess I'll have to be bigger next time
            new PtQ("HOUSE_IDLE_12", "GROW_END_50_2", "GROW_END_55_2"),                                          // does being that small make my everything look big? / I know that you're looking / I just need to be bigger
            new PtQ("HOUSE_IDLE_13", "IDLE_STARING_8", "HOUSE_IDLE_3", PtDo.Near),                               // Do you like what you see? / you're going to make me blush / What? I'm allowed to stare
            new PtQ("HOUSE_IDLE_15", "FOOTGRAB_HOLD_SHORT_5", "WALKING_WARN_SURVIVE_9_2"),                       // Is it disorienting to be that small? / I'll let you keep holding onto me / glad you don't crumble under pressure
            new PtQ("FOOTGRAB_HOLD_MEDIUM_5", "GREETINGS_A_10", "FOOTGRAB_HOLD_SHORT_5"),                        // Are you good, little one? / Oh, wonderful!
            new PtQ("FOOTGRAB_HOLD_MEDIUM_7", null, "FOOTGRAB_HOLD_SHORT_5", PtDo.Down),                         // Did you get tired?
            new PtQ("EVENT_PET_INTRO_I_2", null, "EVENT_HUG_NOTHANKYOU_1", PtDo.Kiss),                          // Shall I offer you a small reward?
            new PtQ("HOUSE_IDLE_16", "HOUSE_IDLE_5", "HOUSE_ARRIVE_10_2", PtDo.Poke),                            // What do you think of your new size? / That size suits you very well / See if you can figure out a way to undo it
            new PtQ("FOOTGRAB_HOLD_LONG_6", null, "FOOTGRAB_HOLD_SHORT_7", PtDo.Whole),                          // Do you need some help? / Go ahead, take your time, little one
            new PtQ("LARGEMODE_FIRST_6_4", "LARGEMODE_REPEAT_6", "EVENT_HUG_NOTHANKYOU_1", PtDo.Walk),           // How about I take a little stroll for a minute? / If I go over there… / Oh, not interested? That's okay!
            new PtQ("LEVELSTART_GENERIC_21", "GREETINGS_A_10", "EVENT_HUG_NOTHANKYOU_1", PtDo.Stomp),            // Let's do just a little, tiny bit of demolition. Shall we?
            new PtQ("GROW_END_22_3", "GROW_END_21_3", "EVENT_HUG_NOTHANKYOU_1", PtDo.Grow),                      // What if I grow just a little more? / no reason I can't grow a little bit bigger
            new PtQ("LARGEMODE_FIRST_10_1", "LARGEMODE_FIRST_4_1", "GROW_END_22_1"),                             // Can you believe how huge I am? / Look at how big I am! / Look at how gigantic I am!
            new PtQ("GROW_END_49_3", "IDLE_STARING_8", "ATTACK_STOMP_TOOSMALL_3_2"),                             // Does this new size make me look big?
            new PtQ("GROW_END_60_3", "GROW_END_64_2", "HOUSE_IDLE_3"),                                           // Like having more and more of me to look at? / I kinda like it when you watch me get so much bigger
            new PtQ("IDLE_STARING_5", "GROW_END_10_3", "GROW_END_58_1"),                                         // Can you believe I grew this much? / I'm glad you enjoyed it! / look at me now!
            new PtQ("LEVELSTART_GENERIC_14_1", "LEVELSTART_GENERIC_3_1", "GROW_START1_10"),                      // Can you feel all that magic in the air? / my skin all tingly… / I can feel it flowing!
        };

        private const float PtSeconds = 14f;
        private PtQ _ptQ; private float _ptAt, _ptNext, _ptHint; private readonly Queue<PtQ> _ptLast = new Queue<PtQ>();
        private bool _ptOpen => _ptQ != null;

        private void PalmTalkStart() { _ptQ = null; _ptNext = Time.time + (IsTiny(_gpG) ? 13f : Random.Range(16f, 28f)); }

        private bool PtFits(PtQ q, Giantess g)
        {
            if (_ptLast.Contains(q)) return false;
            if (q.day) { var tod = TimeOfDay.Instance; float h = tod != null ? tod.time / 60f % 24f : 12f; return h > 7f && h < 17f; }
            bool stone = StoneGrows(g) && !_sgEnd, mini = GpMini;
            if (mini && (q.ask.StartsWith("GROW_END", System.StringComparison.Ordinal) || q.ask.StartsWith("LARGEMODE", System.StringComparison.Ordinal) || q.ask == "IDLE_STARING_5")) return false;   // (she hasn't grown)
            switch (q.then)
            {
                case PtDo.Walk: return stone && _walkOn.Value;
                case PtDo.Stomp: return stone && _walkOn.Value && _destroyWhenGrown;
                case PtDo.Grow: return stone && g.growth != null && !g.growth.disableGrowth;
                case PtDo.Near: return !HhOn;
                case PtDo.Kiss: return !HhOn && (KissMay || RoleCares);
                case PtDo.Poke: case PtDo.Whole: return mini;
                case PtDo.Down: return Time.time - _gpAt > 60f;
                default: return true;
            }
        }

        /// <summary>Update, while you are up there. True: she waits for your answer.</summary>
        private bool PalmTalk(Giantess g, float toFace)
        {
            float now = Time.time;
            if (!_askOn.Value || _lpOn || _blHeld || _lpShame || _gpWantDown || _sgEnd || IsGrowing(g)) { _ptQ = null; _ptNext = Mathf.Max(_ptNext, now + 6f); return false; }
            if (_ptQ == null)
            {
                if (now < _ptNext) return false;
                if (Walking(g) || _shOn || DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress) { _ptNext = now + 2f; return false; }
                PtQ pick = null; int fits = 0; foreach (var q in PtAll) if (PtFits(q, g) && Random.value < 1f / ++fits) pick = q;
                if (pick != null && pick.then == PtDo.None && Random.value < 0.6f) { fits = 0; foreach (var q in PtAll) if (q.then != PtDo.None && PtFits(q, g) && Random.value < 1f / ++fits) pick = q; }   // (rather one that does something)
                if (pick == null) { _ptNext = now + 20f; return false; }
                _ptQ = pick; _ptAt = now; _ptHint = now + 5f; _ptLast.Enqueue(pick); if (_ptLast.Count > 7) _ptLast.Dequeue();
                _nodMeter.Reset(); _shakeMeter.Reset(); _pmSayAt = Mathf.Max(_pmSayAt, now + PtSeconds + 6f); _pmTiltTo = Random.value < 0.5f ? 8f : -8f;
                SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_" + pick.ask, DialogueExpression.NeutralTilt), true);
                Log.LogInfo($"[Palm] she asks: {pick.ask} (nod or shake your head)"); return true;
            }
            _srAt = Mathf.Max(_srAt, now + 2f);   // (she doesn't walk off meanwhile)
            if (now - _ptAt > PtSeconds) { Log.LogInfo("[Palm] no answer"); PtEnd(); return false; }
            var cam = Camera.main; if (cam == null || Time.timeScale <= 0f) return true;
            if (now - _ptAt < 1.2f || toFace > 45f) { _nodMeter.Reset(); _shakeMeter.Reset(); return true; }
            int nods = _nodMeter.Add(cam.transform.eulerAngles.x), shakes = _shakeMeter.Add(cam.transform.eulerAngles.y);
            if (nods >= Swings || shakes >= Swings) { PtAnswer(g, nods >= Swings && nods >= shakes); return false; }
            if (now > _ptHint) { _ptHint = now + 5f; TinyNodYes(1.2f); }   // "yes?"
            return true;
        }

        private void PtEnd() { _ptQ = null; _ptNext = Time.time + (GpMini ? Random.Range(10f, 14f) : Random.Range(35f, 70f)); _hpNext = Mathf.Max(_hpNext, Time.time + 6f); _pmTiltTo = 0f; }

        private void PtAnswer(Giantess g, bool yes)
        {
            var q = _ptQ; PtEnd(); Log.LogInfo($"[Palm] you {(yes ? "nod" : "shake your head")}: {q.ask}{(yes && q.then != PtDo.None ? " -> " + q.then : "")}");
            AskHush(); string line = yes ? q.yes : q.no; float now = Time.time;
            if (line != null) SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_" + line, yes ? DialogueExpression.Happy : DialogueExpression.Smile), true);
            if (yes) { PalmFace(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 4f); TinyNodYes(1.1f); }
            else { PalmFace(q.then == PtDo.None ? ExpressionEnum.Smug : ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 3f); TinyShake(1.1f, 1.5f); }
            _pmIdleAt = now + 6f; _pmSayAt = Mathf.Max(_pmSayAt, now + 12f);
            if (!yes) return;
            switch (q.then)
            {
                case PtDo.Walk: _srTurn = false; _srTries = 0; _srAt = now + 1.5f; break;
                case PtDo.Stomp: if (!StompSome(g)) { Log.LogInfo("[Palm] no house left near her"); _srTurn = false; _srAt = now + 1.5f; } break;
                case PtDo.Grow: if (g.growth != null) g.growth.growthCharge = Mathf.Max(g.growth.growthCharge, g.growth.growthMaxCharge * 0.96f); break;
                case PtDo.Down: _gpWantDown = true; break;
                case PtDo.Near: HpNear(7f); break;
                case PtDo.Kiss: HpKiss(); break;
                case PtDo.Poke: _hpPokeWant = true; break;
                case PtDo.Whole: _hpWhole = _gpWantDown = true; break;
            }
        }
    }
}
