using BepInEx.Configuration;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Keep still with your ear on Akipo's belly (listening, in her lap) and you doze off: your eyes grow heavy (the game's own effect), it goes dark while she
    /// keeps holding you, and she greets you when you wake. Moving or pressing anything wakes you at any time.
    /// </summary>
    public partial class PokeRunner
    {
        private ConfigEntry<bool> _sleepOn; private ConfigEntry<float> _sleepStill, _sleepLong;

        private void BindLapSleep(ConfigFile cfg)
        {
            _sleepOn = cfg.Bind("LapSleep", "Enabled", true, "Keep still while you listen to Akipo's belly in her lap and you doze off. Any key or movement wakes you.");
            _sleepStill = cfg.Bind("LapSleep", "StillSeconds", 25f, "How long you have to keep still before your eyes grow heavy.");
            _sleepLong = cfg.Bind("LapSleep", "SleepSeconds", 10f, "How long you sleep if nothing wakes you.");
        }

        private enum SleepPhase { Awake, Drowsy, Asleep, Waking }
        private const float DrowsyTime = 14f;
        private SleepPhase _sleep; private float _sleepAt, _stillSince, _sleepK, _sleepCloseV; private bool _sleepEyes;

        private bool Dreaming => _sleep == SleepPhase.Drowsy || _sleep == SleepPhase.Asleep;

        private static readonly (string, DialogueExpression)[] SleepyLines = { ("AKIPO_DIALOGUE_EVENT_LAP_FALLASLEEP_1", DialogueExpression.Smile) };      // Oh?! You're already falling asleep?
        private static readonly (string, DialogueExpression)[] SleepLines = { ("AKIPO_DIALOGUE_EVENT_LAP_FALLASLEEP_3", DialogueExpression.Glowing) };     // Sweet dreams
        private static readonly (string, DialogueExpression)[] DreamLines = { ("AKIPO_DIALOGUE_EVENT_LAP_WAKEUP_EARLY_1", DialogueExpression.Glowing) };   // Had any good dreams? You looked peaceful on my lap

        private static (string, DialogueExpression)[] GreetLines()
        {
            string part = "MORNING";
            try
            {
                var p = TimeOfDay.Instance.GetPartOfDay();
                part = p == TimeOfDay.PartOfDay.Morning ? "MORNING" : p == TimeOfDay.PartOfDay.Afternoon ? "AFTERNOON" : "EVENING";
            }
            catch { }
            return new[] { ("AKIPO_DIALOGUE_EVENT_LAP_WAKEUP_GOOD" + part, DialogueExpression.OpenSmile) };   // ...Oh! You're awake! Good ...!
        }

        /// <summary>LateUpdate while the lap scene runs (g = null: it is over).</summary>
        private void LapSleep(Giantess g, PlayerDriver pl)
        {
            bool here = g != null && pl != null && pl.controller != null && _sleepOn.Value && InHerLap(g) && _petReach && PetMoodOk(g);
            bool stir = here && (pl.controller.m_WishDir.sqrMagnitude > 0.01f || pl.controller.m_Jumping || Input.anyKey || !_listenOn);
            bool look = here && Mathf.Abs(Input.GetAxisRaw("Mouse X")) + Mathf.Abs(Input.GetAxisRaw("Mouse Y")) > 0.15f;
            if (Time.timeScale <= 0f) return;
            float t = Time.time - _sleepAt;

            if (!here) { if (_sleep != SleepPhase.Awake) { _sleep = SleepPhase.Awake; Log.LogInfo("[LapSleep] over"); } _stillSince = Time.time; }
            else switch (_sleep)
            {
                case SleepPhase.Awake:
                    if (stir || look || _listenG != g || _listenW < 1f) _stillSince = Time.time;
                    else if (Time.time - _stillSince > Mathf.Max(5f, _sleepStill.Value))
                    {
                        _sleep = SleepPhase.Drowsy; _sleepAt = Time.time;
                        SayIdle(CharacterType.Akipo, SleepyLines);
                        Log.LogInfo("[LapSleep] your eyes grow heavy");
                    }
                    break;
                case SleepPhase.Drowsy:
                    if (stir || (look && t > 1f)) { _sleep = SleepPhase.Awake; _stillSince = Time.time; Log.LogInfo("[LapSleep] you stay awake"); }
                    else if (t > DrowsyTime)
                    {
                        _sleep = SleepPhase.Asleep; _sleepAt = Time.time;
                        SayIdle(CharacterType.Akipo, SleepLines);
                        Found("doze"); Log.LogInfo("[LapSleep] asleep");
                    }
                    break;
                case SleepPhase.Asleep:
                    if ((stir && t > 0.5f) || t > Mathf.Max(3f, _sleepLong.Value))
                    {
                        bool rested = !stir;
                        _sleep = SleepPhase.Waking; _sleepAt = Time.time;
                        SayIdle(CharacterType.Akipo, GreetLines(), queue: true);
                        if (rested) SayIdle(CharacterType.Akipo, InRole(RoleMoment.Wake, DreamLines), queue: true);
                        Log.LogInfo($"[LapSleep] awake ({(rested ? "rested" : "you stirred")})");
                    }
                    break;
                case SleepPhase.Waking:
                    _stillSince = Time.time;
                    if (_sleepK <= 0.01f) { _sleep = SleepPhase.Awake; _stillSince = Time.time + 60f; }   // (not off again right away)
                    break;
            }

            // the eyes: three slow blinks, each heavier, then shut
            float want = 0f, soft = 0.35f;
            if (_sleep == SleepPhase.Drowsy)
            {
                float p = Mathf.Clamp01((Time.time - _sleepAt) / DrowsyTime), nod = Mathf.Sin(p * 3.5f * Mathf.PI); nod *= nod;   // ends closed
                want = Mathf.Lerp(0.15f, 0.55f, p) + Mathf.Lerp(0.35f, 0.45f, p) * nod;
            }
            else if (_sleep == SleepPhase.Asleep) want = 1f;
            else if (_sleep == SleepPhase.Waking) soft = 0.7f;
            _sleepK = Mathf.SmoothDamp(_sleepK, want, ref _sleepCloseV, soft);
            if (_sleepK < 0.01f && want <= 0f) { _sleepK = 0f; _sleepCloseV = 0f; }
            if (pl != null && (_sleepK > 0f || _sleepEyes)) { pl.eyesSleeping = _sleepK; _sleepEyes = _sleepK > 0f; }
        }

        /// <summary>Overlay: from half shut on it goes black (as in the game's own lap scene).</summary>
        private void DrawLapSleep()
        {
            float a = Mathf.Clamp01((Mathf.Max(_sleepK, _bsK) - 0.5f) * 2f);
            if (a <= 0f) return;
            _black ??= MakeBlack();
            var c = GUI.color; GUI.color = new Color(1f, 1f, 1f, a);
            ODraw(new Rect(0, 0, Screen.width, Screen.height), _black);
            GUI.color = c;
        }
    }
}
