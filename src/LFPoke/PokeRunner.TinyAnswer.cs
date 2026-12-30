using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Whatever small Akipo asks you (yes or no), wherever she says it: nod or shake your head while you look at her, and she answers. Hooked in where her lines are said (SayIdle), so a line in AqAll is all a question needs.
    /// Scenes with questions of their own (bed, palms, lap, need a lift?) keep theirs. Now and then she asks something for its own sake. Prefix `_aq`.
    /// </summary>
    public partial class PokeRunner
    {
        private enum AqDo { None, Walk, Listen, Comfort, Grow, More, Stop }
        private sealed class AqQ { public string yes, no, yesClip, noClip; public AqDo then; public AqQ(string y, string n, AqDo d = AqDo.None, string yc = "hwc_happy_hand", string nc = "hwc_look_away") { yes = y; no = n; then = d; yesClip = yc; noClip = nc; } }
        private static readonly Dictionary<string, AqQ> AqAll = new Dictionary<string, AqQ> {
            ["LARGEMODE_FIRST_6_4"] = new AqQ("GREETINGS_A_10", "EVENT_HUG_NOTHANKYOU_1", AqDo.Walk, null, null),                        // How about I take a little stroll for a minute? / Oh, wonderful! / Oh, not interested? That's okay!
            ["GREETINGS_B_6"] = new AqQ("GREETINGS_A_10", "EVENT_HUG_NOTHANKYOU_1", AqDo.Walk, null, null),                              // Ready to keep up with me?
            ["RECOIL_START_REPEAT_1"] = new AqQ("EVENT_PET_RESPONSE_MOMMY_REJECT_ALT_1", "ANGRY_REPEAT_3", AqDo.Listen, "hwc_happy_hand", null),                  // Were you listening to me earlier? / It's okay! Thank you for understanding / I really did expect better from you
            ["EVENT_FMASSAGE_TENSIONBROKE_ANGER_B_1"] = new AqQ("EVENT_PET_RESPONSE_MOMMY_REJECT_ALT_1", "ANGRY_REPEAT_3", AqDo.Listen, "hwc_happy_hand", null),  // Are you even listening to me?
            ["IDLE_SHIELD_LOW_2"] = new AqQ("GREETINGS_A_10", "EVENT_LAP_RESTART_6", AqDo.Comfort, "hwc_happy_hand", null),              // Are you doing okay? / Come here… relax a bit. Let all your worries flow away
            ["FOOTGRAB_HOLD_MEDIUM_5"] = new AqQ("GREETINGS_A_10", "EVENT_LAP_RESTART_6", AqDo.Comfort, "hwc_happy_hand", null),         // Are you good, little one?
            ["IDLE_DAYTIME_4"] = new AqQ("IDLE_DAYTIME_6", "IDLE_DAYTIME_7"),                                                            // Such a perfect day, wouldn't you agree? / Picture perfect day today / This day is so lovely… just like me, hehehe
            ["LEVELSTART_GENERIC_14_1"] = new AqQ("LEVELSTART_GENERIC_3_1", "LEVELSTART_GENERIC_4_1", AqDo.None, "hwc_excited", "hwc_thinking"),   // Can you feel all that magic in the air? / The magic is making my skin all tingly… / I can't quite explain it…
            ["IDLE_STARING_7"] = new AqQ("IDLE_STARING_8", "TITLE_RANDOM_29_1", AqDo.None, "hwc_bashful", "hwc_happy_hand"),             // I'm not that distracting am I? / you're going to make me blush / I'm really glad I don't scare you away
            ["GROW_END_22_3"] = new AqQ("GROW_END_21_3", "EVENT_HUG_NOTHANKYOU_1", AqDo.Grow, "hwc_excited", "hwc_sigh"),                // What if I grow just a little more? / no reason I can't grow a little bit bigger
            ["IDLE_STARING_10"] = new AqQ("FOOTGRAB_HOLD_SHORT_7", "IDLE_STARING_8", AqDo.None, "hwc_happy_hand", "hwc_bashful"),        // What? Don't you have something you should be doing? / Go ahead, take your time, little one / Tee-hee, you're going to make me blush
            ["GROW_END_50_3"] = new AqQ("GROW_END_44_1", "HOUSE_ARRIVE_REPEAT_9_4", AqDo.None, "hwc_happy_hand", "hwc_bashful"),         // Awww… did I see you blushing? / You are so cute! / Hehehe~
            ["CRUCIBLE_HUNGRY_7"] = new AqQ("GREETINGS_A_10", "EVENT_PET_RESPONSE_MOMMY_REJECT_ALT_1", AqDo.More, "hwc_excited", "hwc_sigh"),   // I really liked that! Is it okay if I ask for more?
            ["EVENT_PET_INTRO_I_2"] = new AqQ(null, "EVENT_HUG_NOTHANKYOU_1", AqDo.Stop, null, "hwc_sigh"),                              // Shall I offer you a small reward?   (before a kiss)
            ["GROW_END_50_1"] = new AqQ("GREETINGS_A_10", "ATTACK_STOMP_TOOSMALL_3_2", AqDo.None, null, null),                           // (3 m) How's the new view? / I guess I'll have to be bigger next time
            ["GROW_END_49_3"] = new AqQ("IDLE_STARING_8", "ATTACK_STOMP_TOOSMALL_3_2", AqDo.None, null, null),                           // Does this new size make me look big?
            ["GROW_END_55_3"] = new AqQ("GROW_END_55_2", "GROW_END_21_3", AqDo.None, null, null),                                        // It's not a bad thing to want to be bigger, is it? / I just need to be bigger
            ["HOUSE_IDLE_13"] = new AqQ("IDLE_STARING_8", "HOUSE_IDLE_3", AqDo.None, null, null),                                        // You keep looking. Do you like what you see? / What? I'm allowed to stare. You stare at me all the time
        };
        private const float AqSeconds = 13f;
        private AqQ _aq; private string _aqKey; private float _aqAt, _aqHint, _aqNext = -1f; private int _aqGot, _aqLast = -1; private readonly SwingMeter _aqNod = new SwingMeter(NodSwing), _aqShake = new SwingMeter(ShakeSwing);
        /// <summary>She waits for your answer.</summary>
        private bool AqOpen => _aq != null;
        private bool AqListens => _aq != null && _aq.then == AqDo.Listen;

        /// <summary>From SayIdle: Akipo has just said this.</summary>
        private void AqHeard(string key)
        {
            var g = TinyG; if (g is null || g == null || !_askOn.Value || !key.StartsWith("AKIPO_DIALOGUE_", System.StringComparison.Ordinal)) return; key = key.Substring(15);
            if (_aq != null && _aqKey != key) _aq = null;   // (she has gone on to something else)
            if (!AqAll.TryGetValue(key, out var q) || !AqMay(g)) return;
            _aq = q; _aqKey = key; _aqAt = Time.time; _aqHint = Time.time + 5f; _aqGot = 0; _aqNod.Reset(); _aqShake.Reset(); Log.LogInfo($"[Answer] she asks: {key} (nod or shake your head)");
        }
        private bool AqMay(Giantess g) => !_slOn && !_bsOn && !_beAsk && !_bcAsk && !_lpOn && !GpOn && !GpMini && !Pocket && !_hcOn && !_poSleepy && !_tinyEnd && _askFor == AskFor.None && _reStep == 0;

        /// <summary>Update, from PotionTick.</summary>
        private void AqTick(Giantess g)
        {
            if (_aq == null) return; float now = Time.time; var cam = Camera.main; if (cam == null || !AqMay(g)) { _aq = null; return; }
            if (now - _aqAt > AqSeconds) { Log.LogInfo("[Answer] no answer"); _aq = null; return; }
            Vector3 to = g.GetPosition() + Vector3.up * 1.35f * _szMul - cam.transform.position;
            if (now - _aqAt < 0.8f || InputTaken || Time.timeScale <= 0f || to.magnitude > 9f * Mathf.Max(1f, _szMul) || Vector3.Angle(cam.transform.forward, to) > 38f) { _aqNod.Reset(); _aqShake.Reset(); return; }   // (not looking at her: that is no answer)
            int nods = _aqNod.Add(cam.transform.eulerAngles.x), shakes = _aqShake.Add(cam.transform.eulerAngles.y);
            if (nods >= Swings || shakes >= Swings) { AqAnswer(g, nods >= Swings && nods >= shakes); return; }
            if (now > _aqHint) { _aqHint = now + 5f; TinyNodYes(1.2f); }   // "yes?"
        }

        private void AqAnswer(Giantess g, bool yes)
        {
            var q = _aq; float now = Time.time; _aq = null; _aqGot = yes ? 1 : -1; Found("nod"); Log.LogInfo($"[Answer] you {(yes ? "nod" : "shake your head")}: {_aqKey}"); AskHush();
            bool cross = q.then == AqDo.Listen && !yes; string line = yes ? q.yes : q.no, clip = yes ? q.yesClip : q.noClip;
            if (q.then == AqDo.Stop && !yes) TinyLifeEnd();
            if (line != null) SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_" + line, cross ? DialogueExpression.Angry : yes ? DialogueExpression.Happy : DialogueExpression.Smile), true);
            if (cross) TinySmile(ExpressionEnum.Angry, ExpressionEnum.MouthI, 5f); else if (yes || q.then == AqDo.None) TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 4f); else TinySmile(q.then == AqDo.Comfort ? ExpressionEnum.Sad : ExpressionEnum.NeutralAlt, ExpressionEnum.MouthI, 3f);
            if (yes) TinyNodYes(1.1f); else if (q.then != AqDo.Comfort) TinyShake(1.1f, 1.5f);
            if (clip != null && _szMul == 1f) { if (_tgIdle && q.then != AqDo.Walk) _tgStop = true; TinyReply(clip, 0.5f, false); }
            switch (q.then)
            {
                case AqDo.Listen: if (yes) { IgReset(); _evSeen = now; _evShow = now + Random.Range(80f, 140f); } else { _igLevel = 2; _igAt = now + 3.5f; _igLook = -6f; } break;   // (no: arms crossed)
                case AqDo.Comfort: if (!yes && _szMul == 1f) { if (_tgIdle) _tgStop = true; _tmCome = true; } break;
                case AqDo.Grow: if (yes) { _knWant = Potion.Grow; _knWantTill = now + 90f; _knLook = now + 3f; } break;
                case AqDo.More: if (yes) { _knNext = now; _knGiven.Clear(); } break;
            }
        }

        private static readonly string[] AqOwn = { "IDLE_DAYTIME_4", "LEVELSTART_GENERIC_14_1", "IDLE_STARING_7", "GROW_END_22_3", "IDLE_SHIELD_LOW_2" };
        /// <summary>From EvAct: you are near and look at her, and she feels like asking you something.</summary>
        private bool AqAsk(Giantess g, float far)
        {
            float now = Time.time; if (_aqNext < 0f) _aqNext = now + Random.Range(25f, 45f); if (now < _aqNext || far > 5f || now - _evSeen > 1.5f || !_askOn.Value || !_talk.Value || !AqMay(g)) return false; _aqNext = now + Random.Range(75f, 130f);
            int n = _aqLast < 0 ? Random.Range(0, AqOwn.Length) : (_aqLast + Random.Range(1, AqOwn.Length)) % AqOwn.Length; float h = Mathf.Repeat(_tinyClock, TinyDay) / 60f; if (n == 0 && (h < 7f || h > 17f)) n = 1; _aqLast = n;
            TinyGesture(g, MoTalk(), ExpressionEnum.NeutralAlt, ExpressionEnum.MouthSmile, idle: true, faceYou: true, line: One("AKIPO_DIALOGUE_" + AqOwn[n], DialogueExpression.NeutralTilt)); return _tlRun != null;
        }
    }
}
