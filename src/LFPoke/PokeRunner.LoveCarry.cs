using System.Collections;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Two potions at once: big (growing) and in love. She comes after you, takes you up whether you like it or not, strolls about with you as she
    /// pleases, kisses you, and does not put you down. When it wears off she is ashamed of herself, and then wants to know what you gave her.
    /// </summary>
    public partial class PokeRunner
    {
        private bool _lvOn, _lvHeld, _lvSmack; private float _lvTry, _lvK = -1f, _lvKissAt, _lvNoAt, _lvNoSay; private int _lvTimes, _lvRow; private bool _lvHugNext; private float _lvHugAt = -1f; private Transform _lvAway;
        private const float LvKissLen = 3.3f, LvGap = 0.165f;   // seconds; from her head bone to your eyes, against her small size (m)
        /// <summary>She won't let go of you now.</summary>
        private bool LvHolds => _lvOn && Time.time < _poLove && !_tinyEnd;

        private static readonly (string, DialogueExpression)[] LvLines = {
            ("AKIPO_DIALOGUE_TITLE_RANDOM_14", DialogueExpression.Smug),               // Little one is so cute… little one is so cute…
            ("AKIPO_DIALOGUE_EVENT_HUG_SILENT_4", DialogueExpression.Smile),            // I almost don't want to let go, and break apart this moment between us
            ("AKIPO_DIALOGUE_GROW_END_44_1", DialogueExpression.Happy),                      // You are so cute!
            ("AKIPO_DIALOGUE_HOUSE_IDLE_4", DialogueExpression.Smile),                       // Don't mind me… just admiring how adorable you are
            ("AKIPO_DIALOGUE_FOOTGRAB_HOLD_REALLYLONG_1", DialogueExpression.Smug),          // You're just so obsessed with me… it's kinda cute
            ("AKIPO_DIALOGUE_GROW_END_50_3", DialogueExpression.Smug),                       // Awww… did I see you blushing?
            ("AKIPO_DIALOGUE_HOUSE_ARRIVE_REPEAT_9_4", DialogueExpression.Smug),             // Hehehe~
        }, LvNoLines = {
            ("AKIPO_DIALOGUE_FOOTGRAB_HOLD_REALLYLONG_5", DialogueExpression.Happy),         // Awe, you just don't want to let go!
            ("AKIPO_DIALOGUE_FOOTGRAB_HOLD_REALLYLONG_7", DialogueExpression.Smug),          // You must really like me. Or you don't want to let go of my body
        };

        // ---- in love, whatever her size and yours: few words, more and more kisses
        private float _loSayAt, _lvPace = 1f; private int _loSaid = -1, _loRows, _lvRowOf = 1;
        /// <summary>A playful word, once in a while (not after every kiss), never the same twice running.</summary>
        private bool LoveSay()
        {
            float now = Time.time; if (now < _loSayAt || DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress) return false; _loSayAt = now + Random.Range(26f, 36f);
            _loSaid = _loSaid < 0 ? Random.Range(0, LvLines.Length) : (_loSaid + Random.Range(1, LvLines.Length)) % LvLines.Length; SayIdle(CharacterType.Akipo, One(LvLines[_loSaid].Item1, LvLines[_loSaid].Item2), true); return true;
        }
        /// <summary>Till she kisses you again: shorter and shorter.</summary>
        private float LoveGap() => Mathf.Max(1.5f, 5.5f - _loRows++) + Random.Range(0f, 1.2f);
        /// <summary>The kisses that follow the first one in a row: how long the i-th takes; quicker and quicker.</summary>
        private static float PeckLen(int i) => Mathf.Max(0.4f, 0.95f * Mathf.Pow(0.78f, i));
        private static float PecksLen(int n) { float s = 0f; for (int i = 0; i < n; i++) s += PeckLen(i); return s; }
        /// <summary>Playful while the potion works; what she did dawns on her afterwards.</summary>
        private ExpressionEnum LoveEye(ExpressionEnum else_) => Time.time < _poLove || _blHeld ? ExpressionEnum.Smug : else_;

        /// <summary>Update, from PotionTick (not at midnight).</summary>
        private void LvTick(Giantess g)
        {
            if (_youSmall) { _lvOn = false; return; }   // (you are tiny: on her palms instead, PokeRunner.LovePalm.cs)
            float now = Time.time; bool on = Tall && now < _poLove;
            if (!_lvOn)
            {
                if (!on) return;
                _lvOn = true; _lvHeld = false; _lvK = -1f; _lvTry = now + 2.5f; _loSayAt = Mathf.Max(_loSayAt, now + 16f); _lvRow = _loRows = 0; _poLove = Mathf.Max(_poLove, now + 45f); Found("lovebig");
                Log.LogInfo($"[Love] big and in love, for {_poLove - now:0} s");
            }
            _szUntil = Mathf.Max(_szUntil, now + 30f);   // (she stays big till all of it is over)
            if (!on)
            {
                _lvOn = false; _lvK = _lvHugAt = -1f; Log.LogInfo("[Love] it wears off"); if (HiOn) TinyLifeEnd();   // (she was looking for you)
                if (_tlRun == null && TmFree()) _tlRun = StartCoroutine(LvShame(g, _lvHeld)); else { if (_hcOn) HcEnd(true); _szUntil = now + 8f; }
                return;
            }
            if (_hcOn) { LvKiss(g, now); return; }
            _lvK = -1f; var pl = PlayerDriver.LocalPlayer;
            if (_tlRun != null || !TmFree() || InputTaken || !PetYouFree(pl) || pl.stunned || pl.killed || pl.playerScale.GetModifiedValue < 0.7f || now < _lvTry) return;
            Vector3 d = pl.transform.position - g.GetPosition();
            if (Flat(d).magnitude < 2.3f && Mathf.Abs(d.y) < 1.2f) { TmHalt(); HcStart(g); _lvHeld = true; _lvKissAt = now + 2.5f; return; }
            _lvTry = now + 1f; _tmCome = true; _poBrisk = Mathf.Max(_poBrisk, now + 2f);   // after you
        }

        /// <summary>You are in her arms: every few seconds a row of kisses, each quicker than the one before.</summary>
        private void LvKiss(Giantess g, float now)
        {
            var head = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null; if (head == null) return;
            if (_hcDownAt >= 0f) return;
            if (_lvHugAt >= 0f) { LvHugTick(g, now - _lvHugAt); return; }
            if (_lvK >= 0f)
            {
                float t = (now - _lvK) * _lvPace; bool more = _lvRow < _lvRowOf;
                if (t < 2.4f || more) { if (Time.frameCount - _khFrame > 2) { _khRot = null; _khPos = PlayerDriver.LocalPlayer.transform.position; } _khFrame = Time.frameCount; }   // (your view goes to her face, as in her other kiss: KissView)
                if (!_lvSmack && t > 2.1f) { _lvSmack = true; KissSmack(g); KissMark(_lvRow > 1 ? 0.7f : 1f); TinyHeartUp(head); Sig("Stroke", 0.5f); }
                if (t < LvKissLen) return;
                if (more) { LvOne(now); return; }
                _lvK = -1f; _lvRow = 0; _lvHugNext = !_lvHugNext; _lvKissAt = now + LoveGap(); TinySmile(ExpressionEnum.Smug, ExpressionEnum.MouthSmile, 3f); return;
            }
            LoveSay();
            if (now < _lvKissAt || now - _hcAt < 1.5f || InputTaken || _hicAt >= 0f) return;
            if (_lvHugNext && _lvRow == 0)
            {   // this time she presses you to her
                _lvHugNext = false; HcStop(); _hcLook = now + LpHugLen + Random.Range(0.8f, 2.5f); _lvHugAt = now; _lpPull = _lpPullTo = 0f; _lpPickAt = now + 0.6f; _lpPressed = false;
                TinySmile(ExpressionEnum.Smug, ExpressionEnum.MouthSmile, 2f); if (_debug.Value) Log.LogInfo("[Love] a hug"); return;
            }
            _lvRow = 0; _lvRowOf = Random.Range(3, 5) + Mathf.Min(2, _loRows); if (_debug.Value) Log.LogInfo($"[Love] {_lvRowOf} kisses"); LvOne(now);
        }
        /// <summary>The next one of the row.</summary>
        private void LvOne(float now)
        {
            _lvPace = Mathf.Min(3.7f, Mathf.Pow(1.36f, _lvRow)); HcStop(); _hcLook = now + LvKissLen / _lvPace + Random.Range(0.8f, 2.5f);
            _lvK = now; _lvSmack = false; _lvRow++; TinySmile(_lvRow % 2 == 1 ? ExpressionEnum.Happy : ExpressionEnum.Smug, ExpressionEnum.MouthU, LvKissLen / _lvPace);
        }

        private float LvHugK => HugK(_lvHugAt);
        /// <summary>In her arms, close to her chest for a while (the same on her palms: PokeRunner.LovePalm.cs).</summary>
        private void LvHugTick(Giantess g, float t)
        {
            var cam = Camera.main; float dt = Time.deltaTime;
            if (cam != null && t < LpHugOut && Time.time >= _lpPickAt)
            {
                _lpPickAt = Time.time + 0.1f; bool hit; MeshPick.Hit h; _tpPick = true;
                try { hit = MeshPick.Pick(g, new Ray(cam.transform.position, -g.transform.forward), out h); } finally { _tpPick = false; }
                if (hit && h.distance < 0.7f * _szMul) _lpPullTo = Mathf.Clamp(_lpPull * LvHugK + h.distance / _szMul - 0.03f, 0f, 0.32f);
            }
            _lpPull = Mathf.Lerp(_lpPull, _lpPullTo, 1f - Mathf.Exp(-4f * dt));
            if (!_lpPressed && t > 1.5f)
            {
                _lpPressed = true; KissMarksWipe(); Sig("Press", 0.5f); PlayTouch(BoobKey, _boobSound.Value); try { g.sfxManager?.growthStartAudioSource?.PlayAudioOneshot(); } catch { }
                TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, LpHugOut - 1.2f); TinyHeartUp(g.animator.GetBoneTransform(HumanBodyBones.Head));
                if (_debug.Value) Log.LogInfo($"[Love] the hug: pulled in {_lpPull * _szMul:0.00} m, wants {_lpPullTo * _szMul:0.00}");
            }
            if (t > LpHugLen) { _lvHugAt = -1f; _lvKissAt = Time.time + LoveGap(); }
        }

        /// <summary>0..1: how far she has lifted you up to her face.</summary>
        private float LvLean { get { if (_lvK < 0f) return 0f; float t = (Time.time - _lvK) * _lvPace, near = 0.6f; return t < 1.7f ? Mathf.SmoothStep(_lvRow > 1 ? near : 0f, 1f, t / 1.05f) : Mathf.SmoothStep(1f, _lvRow < _lvRowOf ? near : 0f, (t - 2.3f) / 0.95f); } }   // (between two of a row she only draws back a little)
        /// <summary>Face to face: she only leans in a little, her head to one side.</summary>
        private static void LvBend(Animator an, Vector3 right, Vector3 fwd, float k)
        {
            void Turn(HumanBodyBones b, float a) { var t = an.GetBoneTransform(b); if (t != null) t.rotation = Quaternion.AngleAxis(a * k, right) * t.rotation; }
            Turn(HumanBodyBones.Spine, 3f); Turn(HumanBodyBones.Neck, 3f); var h = an.GetBoneTransform(HumanBodyBones.Head); if (h != null) h.rotation = Quaternion.AngleAxis(8f * k, fwd) * h.rotation;
        }

        /// <summary>You want down, or to send her somewhere: not now.</summary>
        private void LvNo()
        {
            if (Time.time < _lvNoAt) return; _lvNoAt = Time.time + 4f; TinyShake(1.2f, 2f); Log.LogInfo("[Love] she doesn't let go of you");
            if (Time.time > _lvNoSay && (DialogueManager.Instance == null || !DialogueManager.Instance.IsInProgress)) { _lvNoSay = Time.time + 18f; _loSayAt = Mathf.Max(_loSayAt, Time.time + 12f); SayIdle(CharacterType.Akipo, LvNoLines, true); }
        }

        /// <summary>She comes to: what has she done! Down with you, she turns away; then: what was in that bottle?</summary>
        private IEnumerator LvShame(Giantess g, bool held, bool small = false)   // small: you are tiny, on her palms
        {
            CharacterType A = CharacterType.Akipo; yield return null; _slKind = Potion.None;   // (she scolds you here, that is enough)
            bool Talks() => DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress;
            HcStop(); _hcLook = Time.time + 99f; _szUntil = Time.time + 60f; TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, 4f); if (small) PalmFace(ExpressionEnum.Shock, ExpressionEnum.MouthO, 4f); AskHush();
            SayIdle(A, One("AKIPO_DIALOGUE_GROW_END_28_1", DialogueExpression.Shocked), true);                              // Woah… dizzy…
            if (!held)
            {
                SayIdle(A, One("AKIPO_DIALOGUE_ENDGAME_TERRIBLE_RESULT_1_1", DialogueExpression.Embarrased), true);         // I'm sorry, things feel a bit hazy…
                for (float t = 0f; t < 3f; t += Time.deltaTime) yield return null;
                _szUntil = Time.time + 4f; _tlRun = null; yield break;
            }
            for (float t = 0f; t < 2.6f; t += Time.deltaTime) yield return null;
            if (g == null) { _tlRun = null; yield break; }
            if (small) { _gpWantDown = true; for (float t = 0f; t < 12f && GpOn; t += Time.deltaTime) yield return null; if (g == null) { _tlRun = null; yield break; } }
            else { HcEnd(true); for (float t = 0f; t < 4f && _hcOn; t += Time.deltaTime) yield return null; if (g == null) { _tlRun = null; yield break; } }
            TinySmile(ExpressionEnum.EmbarrasedMax, ExpressionEnum.MouthO, 30f);
            for (float t = 0f; t < 0.7f; t += Time.deltaTime) yield return null;

            // she can't look at you
            var turn = LvTurn(g, true); while (turn.MoveNext()) yield return turn.Current;
            SayIdle(A, One("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_2_2", DialogueExpression.EmbarrasedMax), true);      // I wasn't prepared for how… intimate that was, t-that's all
            SayIdle(A, One("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_2_3", DialogueExpression.Embarrased), true);         // I just need a moment to calm myself
            for (float t = 0f; t < 14f && g != null && (t < 6f || Talks()); t += Time.deltaTime) yield return null;
            if (g == null) { _tlRun = null; yield break; }

            // and then it dawns on her
            if (small || _lpShame) YouWhole();   // (your own size again: she would rather scold you eye to eye)
            if (_knLoveHers)
            {   // she took it herself, or knew what she drank: nobody to scold but herself
                TinySmile(ExpressionEnum.EmbarrasedMax, ExpressionEnum.MouthSmile, 12f); turn = LvTurn(g, false); while (turn.MoveNext()) yield return turn.Current;
                Log.LogInfo("[Love] her own doing: she isn't cross with you"); TinyNodYes(1.4f);
                SayIdle(A, One("AKIPO_DIALOGUE_HOUSE_DEATH_SUCCESS_9_1", DialogueExpression.Embarrased), true);             // I'll admit that could have been my fault…
                SayIdle(A, One(Random.value < 0.5f ? "AKIPO_DIALOGUE_EVENT_FMASSAGE_RESULT_PERFECT_7" : "AKIPO_DIALOGUE_EVENT_FMASSAGE_MINIGAME_STEP_FOLLOWUP_9", DialogueExpression.Embarrased), true);   // I suppose we both let ourselves get carried away, just a little / I feel a little embarrassed admitting it… but I don't dislike this…
                for (float t = 0f; t < 12f && g != null && (t < 4f || Talks()); t += Time.deltaTime) yield return null;
                _szUntil = Time.time + 6f; _tlLook = null; _tlRun = null; yield break;
            }
            bool again = _lvTimes++ > 0; TinySmile(ExpressionEnum.Serious, ExpressionEnum.MouthO, 6f);
            turn = LvTurn(g, false); while (turn.MoveNext()) yield return turn.Current;
            TinySmile(ExpressionEnum.Angry, ExpressionEnum.MouthE, 12f); TinyShake(1.4f, 2f); Log.LogInfo("[Love] she is cross with you" + (again ? " (again)" : ""));
            if (!again)
            {
                SayIdle(A, One("AKIPO_DIALOGUE_RECOIL_START_8", DialogueExpression.Frown), true);                           // Little one, did you do something…
                SayIdle(A, One("AKIPO_DIALOGUE_STATUE_ATTACK_FIRST_3_1", DialogueExpression.Angry), true);                  // I need you to take responsibility for that
            }
            else
            {
                SayIdle(A, One("AKIPO_DIALOGUE_RECOIL_START_REPEAT_2", DialogueExpression.Frown), true);                    // Honestly, I expected better from you…
                SayIdle(A, One("AKIPO_DIALOGUE_ANGRY_REPEAT_4", DialogueExpression.Angry), true);                           // Feels like you might be doing this on purpose
            }
            for (float t = 0f; t < 14f && g != null && (t < 5f || Talks()); t += Time.deltaTime) yield return null;
            if (g != null && KissFond)
            {
                TinySmile(ExpressionEnum.EmbarrasedMin, ExpressionEnum.MouthSmile, 5f);
                SayIdle(A, One("AKIPO_DIALOGUE_EVENT_FMASSAGE_MINIGAME_STEP_FOLLOWUP_9", DialogueExpression.Embarrased), true);   // I feel a little embarrassed admitting it… but I don't dislike this…
                for (float t = 0f; t < 4f; t += Time.deltaTime) yield return null;
            }
            _szUntil = Time.time + 6f; _tlLook = null; _tlRun = null;
        }

        /// <summary>On the spot: her back to you (and her eyes on the ground there), or towards you again.</summary>
        private IEnumerator LvTurn(Giantess g, bool away)
        {
            var cam = Camera.main; if (cam == null || g == null) yield break;
            Vector3 d = Flat(cam.transform.position - g.GetPosition()).normalized; if (d == Vector3.zero) d = g.transform.forward; if (away) d = -d;
            if (away)
            {
                if (_lvAway == null) _lvAway = new GameObject("HWC.LookAway").transform;
                _lvAway.position = g.GetPosition() + d * 3f * _szMul + Vector3.up * 0.7f * _szMul; TinyLookAt(_lvAway);
            }
            else TinyLookAt(null);
            _tmGoal = g.GetPosition(); _tmFace = d; _tmStop = 0.1f; yield return null; yield return null;
            for (float t = 0f; t < 4f && TmBusy; t += Time.deltaTime) yield return null;
            _tmGoal = null; _tmStop = -1f;
            for (float t = 0f; t < 1f && TmBusy; t += Time.deltaTime) yield return null;
            _tmArrived = false;
        }

        // ---------------------------------------------------------------- the sound of a kiss
        private AudioClip _smackClip;
        /// <summary>The game has none: a built-in one.</summary>
        private void KissSmack(Giantess g) { if (g != null) FunSound(g, ref _smackClip, MakeSmack, Random.Range(0.94f, 1.08f)); }

        /// <summary>Built-in: air drawn in through closed lips, higher and higher, then they part with a little pop.</summary>
        private static AudioClip MakeSmack()
        {
            const int rate = 44100; const float len = 0.24f, pop = 0.12f; int n = (int)(rate * len); var d = new float[n]; var rnd = new System.Random(11); float lo = 0f, band = 0f; double ph = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate, w = (float)(rnd.NextDouble() * 2 - 1), k = Mathf.Clamp01(t / pop);
                float f = 2f * Mathf.Sin(Mathf.PI * Mathf.Lerp(1100f, 3000f, k * k) / rate); lo += f * band; float hi = w - lo - 0.35f * band; band += f * hi;   // (a narrow band of noise)
                float suck = t < pop ? k * k * 0.22f : 0.22f * Mathf.Exp(-(t - pop) * 90f), a = t - pop, s = 0f;
                if (a >= 0f) { ph += 2 * System.Math.PI * (700f + 1100f * Mathf.Exp(-a * 60f)) / rate; s = (float)System.Math.Sin(ph) * Mathf.Exp(-a * 75f) * 0.6f + w * Mathf.Exp(-a * 260f) * 0.45f; }
                d[i] = Mathf.Clamp(band * suck + s, -1f, 1f);
            }
            var c = AudioClip.Create("HWCKiss", n, 1, rate, false); c.SetData(d, 0); return c;
        }
    }
}
