using UnityEngine;

namespace LFPoke
{
    /// <summary>Akipo at 3 m, full of energy (the yellow glowing or the brown brisk potion): she comes for you, takes you up, tosses you into the air and catches you again, a few times, higher each time. Jump: enough of it. Prefix `_yt`.</summary>
    public partial class PokeRunner
    {
        private const float YtG = 9.8f, YtDip = 0.42f, YtPush = 0.2f, YtCatch = 0.34f, YtRest = 0.3f, YtArm = 0.24f, YtUp = 1.2f;   // m/s2; seconds: down with you, up, caught, level again; her hands rise so far (m) with lift 1; her lift at the throw
        private bool _ytOn, _ytPlay, _ytFetch, _ytStop, _ytFlew, _ytCaught; private float _ytTill, _ytNext, _ytAt, _ytHigh, _ytSet; private int _ytN, _ytOf, _ytSets; private static AudioClip _ytWhoosh; private static readonly RaycastHit[] YtHits = new RaycastHit[16];
        private bool YtMood => Tall && Time.time < _ytTill && Time.time >= _poLove && !_youSmall && !_tinyEnd;

        /// <summary>From the potion: she has more in her than she knows what to do with.</summary>
        private void YtDrunk(float seconds) { _ytTill = Mathf.Max(_ytTill, Time.time + seconds); _ytNext = Time.time + 5f; _ytSets = 0; }
        private void YtReset() { _ytOn = _ytPlay = _ytFetch = false; _ytTill = 0f; }

        /// <summary>From TallLife, nothing else going on: true = she comes for you.</summary>
        private bool YtCome(PlayerDriver pl, float far, float up, bool can)
        {
            float now = Time.time; if (!YtMood || !can || now < _ytNext || far > 7.5f || up > 1f) return false;
            _ytNext = now + 20f; if (YtRoom(pl) < 1f) return false;
            if (now > _moPlot && _tlRun == null && TinyG != null) { _moPlot = now + 80f; _ytNext = now + 3.6f; TaAct(TinyG, "hwc_plotting", ExpressionEnum.Smug, true); if (_tlRun != null) return true; }   // (she is up to something)
            _ytFetch = true; _taWant = now + 7f; _szUntil = Mathf.Max(_szUntil, now + 25f); Log.LogInfo("[Toss] full of energy: she comes for you"); TinySmile(ExpressionEnum.Smug, ExpressionEnum.MouthSmile, 4f); return true;
        }

        /// <summary>She has you.</summary>
        private void YtTaken(Giantess g)
        {
            _ytFetch = false; HcStart(g, One("AKIPO_DIALOGUE_FOOTGRAB_HOLD_MEDIUM_5", DialogueExpression.Smile)); _ytPlay = true; _ytSets = 0; _ytSet = Time.time + 2.6f; _hcLook = Time.time + 12f;   // Are you good, little one?
        }

        /// <summary>How high above your eyes it is free (m).</summary>
        private static float YtRoom(PlayerDriver pl)
        {
            var cam = Camera.main; if (cam == null) return 0f; float best = 8f; int n = Physics.SphereCastNonAlloc(cam.transform.position, 0.25f, Vector3.up, YtHits, 8f, ~LayerMask.GetMask("Item", "ItemColliders"), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) { var c = YtHits[i].collider; if (c.name.StartsWith("HWC.", System.StringComparison.Ordinal) || WalkIgnores(c) || IsTiny(c.GetComponentInParent<Giantess>())) continue; best = Mathf.Min(best, YtHits[i].distance); }
            return best;
        }

        /// <summary>Update, from HcTick, while she carries you. True: you are in the air (or about to be): nothing else now.</summary>
        private bool YtTick(Giantess g, PlayerDriver pl)
        {
            float now = Time.time;
            if (_ytOn) { _szUntil = Mathf.Max(_szUntil, now + 12f); _hcLook = Mathf.Max(_hcLook, now + 3f); if (HcJump()) { _ytStop = true; Log.LogInfo("[Toss] enough, you say"); } return true; }
            if (_ytStop) { _ytStop = false; _ytTill = 0f; _ytPlay = false; HcEnd(true); return true; }
            if (_ytPlay && (!YtMood || _ytSets >= 2) && now > _ytSet) { _ytPlay = false; _ytNext = now + Random.Range(22f, 35f); if (!_hcSent) HcEnd(true); return false; }
            if (!YtMood || _taKissing || LvHolds || now < _ytSet || now - _hcAt < 2.5f || _hcWalks || TmBusy || _tlRun != null || _hicAt >= 0f || _snAt >= 0f) return false;
            float room = YtRoom(pl) - 0.5f; if (room < 0.8f) { _ytSet = now + 4f; if (_ytPlay) _ytSets++; return false; }
            _ytSets++; _ytOf = Random.Range(3, 6); _ytN = 0; _ytOn = true; Log.LogInfo($"[Toss] up with you, {_ytOf} times, {room:0.0} m free above"); YtNext(now, room); return true;
        }
        private void YtNext(float now, float room) { _ytAt = now; _ytFlew = _ytCaught = false; _ytHigh = Mathf.Min(room, 0.9f + 0.75f * _ytN + Random.Range(0f, 0.3f)); _ytN++; }

        /// <summary>LateUpdate, from HcPose: her arms (as HcArm's lift), and how far you are above the place where she holds you.</summary>
        private void YtPose(Giantess g, out float lift, out float high)
        {
            lift = high = 0f; if (!_ytOn) return; float t = Time.time - _ytAt, v = Mathf.Sqrt(2f * YtG * _ytHigh), fly = 2f * v / YtG;
            if (t < YtDip) { lift = -0.6f * Mathf.SmoothStep(0f, 1f, t / YtDip); high = YtArm * lift; return; }
            t -= YtDip; if (t < YtPush) { float k = t / YtPush; lift = Mathf.Lerp(-0.6f, YtUp, k * k); high = YtArm * lift; return; }
            t -= YtPush;
            if (!_ytFlew)
            {
                _ytFlew = true; FunSound(g, ref _ytWhoosh, YtMakeWhoosh, 1.1f - 0.08f * _ytN); Sig("Jolt", 0.2f); TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthA, fly + 0.3f);
                if (_ytN == 2) SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_ATTACK_EARLY_MISS_7_1", DialogueExpression.Happy), true);   // Whoa! You went flying!
            }
            if (t < fly) { lift = Mathf.Lerp(YtUp, 0.8f, Mathf.SmoothStep(0f, 1f, t / 0.4f)) + (YtUp - 0.8f) * Mathf.SmoothStep(0f, 1f, (t - fly + 0.3f) / 0.3f); high = YtArm * YtUp + v * t - 0.5f * YtG * t * t; return; }
            t -= fly;
            if (!_ytCaught) { _ytCaught = true; Sig("Press", 0.35f); Sig("Jolt", 0.15f + 0.05f * _ytHigh); TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 2f); }
            if (t < YtCatch) { float k = 1f - t / YtCatch; lift = Mathf.Lerp(-0.8f, YtUp, k * k * k); high = YtArm * lift; return; }   // (she gives way with you)
            t -= YtCatch; bool last = _ytStop || _tinyEnd || _ytN >= _ytOf;
            lift = -0.8f * (1f - Mathf.SmoothStep(0f, 1f, t / YtRest)); high = YtArm * lift; if (t < YtRest) return;
            if (!last) { var pl = PlayerDriver.LocalPlayer; YtNext(Time.time, pl != null ? YtRoom(pl) - 0.5f : 1f); if (_ytHigh > 0.4f) return; }
            _ytOn = false; _ytSet = Time.time + (_ytSets >= 2 ? 5f : Random.Range(5f, 8f)); _hcLook = _ytSet + 1f; if (_ytStop || _tinyEnd) return;
            bool more = _ytSets < 2; SayIdle(CharacterType.Akipo, more ? new[] { ("AKIPO_DIALOGUE_ATTACK_STOMP_CAUGHT_2", DialogueExpression.Happy), ("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_18_2", DialogueExpression.Happy), ("AKIPO_DIALOGUE_CRUCIBLE_STARVING_9", DialogueExpression.Happy) }   // Got you! / Hehe, I got you! You should have seen your face / Excellent start! Let's do that again, shall we?
                : One("AKIPO_DIALOGUE_ENDGAME_CHASE_GOOD_RESULT_2_1", DialogueExpression.Happy), true);   // That was so much fun! Though it did feel like it was over too soon…
        }

        /// <summary>Built-in: a short rush of air.</summary>
        private static AudioClip YtMakeWhoosh()
        {
            const int rate = 44100; int n = (int)(rate * 0.55f); var data = new float[n]; var r = new System.Random(7); float a = 0f, b = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n, k = Mathf.Lerp(0.04f, 0.16f, Mathf.Sin(t * Mathf.PI)); a += ((float)r.NextDouble() * 2f - 1f - a) * k; b += (a - b) * 0.02f; float env = Mathf.Sin(Mathf.Pow(t, 0.6f) * Mathf.PI); data[i] = (a - b) * env * env * 1.3f;
            }
            var clip = AudioClip.Create("HWC.Whoosh", n, 1, rate, false); clip.SetData(data, 0); return clip;
        }
    }
}
