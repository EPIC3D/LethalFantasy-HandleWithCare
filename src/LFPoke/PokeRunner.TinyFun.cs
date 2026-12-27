using System.Collections;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// More of what the bottles do to small Akipo. Hiccups: with each one she is bigger or smaller for a moment. Rainbow: her hair and her glow go slowly through all
    /// colours. Sneeze: she sneezes at you, or kisses you, and it is you who shrinks, for a minute (the game's own shrinking buff). Lobby only.
    /// </summary>
    public partial class PokeRunner
    {
        private Potion _poLast; private float _poHic, _poRain, _hicNext, _hicAt = -1f, _hicBy; private const float HicLen = 0.45f;

        private void FunReset() { _poHic = _poRain = 0f; _poSneeze = 0f; _hicAt = _snAt = -1f; _snKiss = _snNoKiss = false; if (_pnRun != null) StopCoroutine(_pnRun); _pnRun = null; HairBack(); }

        // ---------------------------------------------------------------- hiccups
        private bool HicStands(Giantess g) => TmFree() && !TmBusy && !_hcOn && !_siOn && !_tkGraph.IsValid();
        private void HicSize(Giantess g, float by) { TinySize(g, TinyMetres / TinyUnits * _szMul * (1f + by), g.GetPosition(), g.GetRotation()); _tsAt = Mathf.Max(_tsAt, Time.time + 1.5f); }

        private void HicTick(Giantess g)
        {
            float now = Time.time; if (_snAt >= 0f && now - _snAt > SnEnd + 0.2f) _snAt = -1f;   // (cut short)
            if (_hicAt >= 0f)
            {
                float t = (now - _hicAt) / HicLen;
                if (_hicPalm) HicPalm(g, t);
                else if (_mxTo > 0f) MixHicGrow(g, t);
                else if (_hicBy != 0f) { if (t >= 1f || !HicStands(g)) { HicSize(g, 0f); _hicBy = 0f; } else HicSize(g, _hicBy * Mathf.Sin(t * Mathf.PI)); }
                if (t >= 1f) _hicAt = -1f;
                return;
            }
            if (now > _poHic || now < _hicNext || _tkClose || _snAt >= 0f) return;
            _hicAt = now; bool more = More(Potion.Hiccup); _hicNext = now + (more ? Random.Range(1.2f, 2.6f) / (0.5f + 0.5f * Much(Potion.Hiccup)) : Random.Range(2.5f, 5.5f)); _hicBy = !HicStands(g) || _szMul != 1f ? 0f : Random.value < 0.5f ? (more ? 0.55f : 0.28f) : (more ? -0.4f : -0.22f);
            if (more && _pkPalm && _pgAt < 0f && _psAt < 0f) { _hicPalm = true; _hicBy = Random.value < 0.5f ? 0.55f : -0.4f; }
            _mxTo = -1f; MixHic(g); if (!AsAsleep) TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, 0.7f); FunSound(g, ref _hicClip, GameHic, (_hicGame ? 1.5f : 1f) * Random.Range(0.95f, 1.1f));
        }

        // ---------------------------------------------------------------- rainbow
        private Material _hairM; private Color _hairWas; private float _hairK; private Giantess _hairG;
        private static readonly Color HairOwn = new Color(0.42f, 0.17f, 0.24f);   // about what her hair looks like: the tint is measured against it
        private static Color RainbowNow => Color.HSVToRGB(Mathf.Repeat(Time.time * (_rainFast ? 0.45f : 0.1f), 1f), 0.75f, 1f);

        private void RainbowHair(Giantess g)
        {
            bool on = Time.time < _poRain; if (!on && _hairK <= 0f) return;
            if (_hairM == null || _hairG != g)
            {
                HairBack(); if (!on) return; _hairG = g; var ms = g.fresnelAnimation != null ? g.fresnelAnimation.materials : null;
                if (ms != null) foreach (var m in ms) if (m != null && m.name.StartsWith("akipo_hair", System.StringComparison.Ordinal) && m.HasProperty("_BaseColor")) { _hairM = m; _hairWas = m.GetColor("_BaseColor"); break; }
                if (_hairM == null) { if (!_hairLog) { _hairLog = true; Log.LogInfo("[Potion] her hair isn't to be found: only the glow"); } return; }
            }
            _hairK = Mathf.MoveTowards(_hairK, on ? 1f : 0f, Time.deltaTime / 2.5f); if (_hairK <= 0f) { HairBack(); return; }
            var c = RainbowNow * 0.8f; var tint = new Color(c.r / HairOwn.r, c.g / HairOwn.g, c.b / HairOwn.b, _hairWas.a);
            var set = Color.Lerp(_hairWas, tint, Mathf.SmoothStep(0f, 1f, _hairK)); set.a = _hairWas.a; _hairM.SetColor("_BaseColor", set);
        }
        private bool _hairLog;
        private void HairBack() { if (_hairM != null) _hairM.SetColor("_BaseColor", _hairWas); _hairM = null; _hairG = null; _hairK = 0f; }

        // ---------------------------------------------------------------- the sneeze, or the kiss: you shrink
        private const float SnBlow = 1.15f, SnEnd = 2.3f, YouSmall = 0.1f, YouSeconds = 60f; private const string YouBuff = "hwc_potion_shrink";
        private float _snAt = -1f, _snCall; private bool _snKiss, _snNoKiss, _snMore; private const float SnShort = 0.65f;   // _snMore: another sneeze comes right after this one

        /// <summary>Near enough? If not, she comes to you.</summary>
        private bool SneezeNear(Giantess g)
        {
            var pl = PlayerDriver.LocalPlayer; if (pl == null || InputTaken || !PetYouFree(pl) || pl.stunned || pl.killed || pl.playerScale.GetModifiedValue < 0.7f) return false;
            Vector3 d = pl.transform.position - g.GetPosition(); if (Flat(d).magnitude < 2f && Mathf.Abs(d.y) < 1.2f) return true;
            if (Time.time > _snCall) { _snCall = Time.time + 6f; _tmCome = true; }
            return false;
        }

        private void SneezeStart(Giantess g)
        {
            var cam = Camera.main; Vector3 d = cam != null ? cam.transform.position - g.GetPosition() : Vector3.one * 9f;
            bool kiss = !_snNoKiss && _szMul == 1f && Random.value < 0.5f && Flat(d).magnitude < 1.6f && Mathf.Abs(d.y - 1.5f) < 0.45f && TinyClipOf("hwc_kiss") != null; _snNoKiss = false;
            if (kiss) { _snKiss = true; _tlRun = StartCoroutine(TinyCloseKissRun(g)); } else _tlRun = StartCoroutine(SneezeRun(g));
        }

        /// <summary>The kiss came to nothing (you walked off): then a sneeze.</summary>
        private void SneezeAgain()
        {
            if (!_snKiss || _tlRun != null) return;
            _snKiss = false; if (_poKind != Potion.None) return;
            _snNoKiss = true; _poKind = Potion.Sneeze; _poAt = Time.time + 1f; _poGiveUp = Time.time + 90f;
        }

        private float _poSneeze, _poSnNext;
        /// <summary>As long as it lasts, now and then another one.</summary>
        private void SneezeTick(Giantess g)
        {
            float now = Time.time; if (now >= _poSneeze || now < _poSnNext) return;
            if (_poKind != Potion.None || _tlRun != null && !_tgIdle || !TmFree() || TmBusy || _siOn || _slOn || _hcOn || _snAt >= 0f || _tkClose || _tkGraph.IsValid() || InputTaken) { _poSnNext = now + 1f; return; }
            if (_tgIdle) { _tgStop = true; return; }
            _poSnNext = now + Random.Range(9f, 14f); _tlRun = StartCoroutine(SneezeRun(g, 1, true));
        }

        private IEnumerator SneezeRun(Giantess g, int times = 1, bool again = false)
        {
            yield return null; if (!again) SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_TITLE_RANDOM_23", DialogueExpression.Shocked), true);   // This cool breeze might make me sneeze…
            for (float t = 0f; t < (again ? 0.8f : 2f) && g != null; t += Time.deltaTime) { SneezeFace(g); yield return null; }
            if (g == null) { _tlRun = null; yield break; }
            for (int n = 1; n <= times && g != null && (n == 1 || TmFree()); n++)
            {   // (poured over her: three in a row, the last one is it)
                bool last = n == times; float len = last ? SnEnd : SnBlow + SnShort; _snMore = !last; _snAt = Time.time; bool blown = false; TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthA, SnBlow);
                while (g != null && Time.time - _snAt < len)
                {
                    HoldFidgets(g); if (!blown) SneezeFace(g);
                    if (!blown && Time.time - _snAt >= SnBlow) { blown = true; Sneeze(g, last, times > 1); }
                    yield return null;
                }
            }
            _snAt = -1f; _tlRun = null;
        }

        private void SneezeFace(Giantess g)
        {
            var pl = PlayerDriver.LocalPlayer; if (pl == null || TmBusy) return; Vector3 d = Flat(pl.transform.position - g.GetPosition()); if (d.magnitude < 0.2f || Vector3.Angle(g.transform.forward, d) < 6f) return;
            g.SetRotation(Quaternion.Slerp(g.GetRotation(), Quaternion.LookRotation(d), 1f - Mathf.Exp(-4f * Time.deltaTime)));
        }

        private void Sneeze(Giantess g, bool works, bool strong)
        {
            TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthI, 0.8f); FunSound(g, ref _snClip, MakeSneeze, 1f);
            var pl = PlayerDriver.LocalPlayer; var cam = Camera.main; var head = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null; if (pl == null || cam == null || head == null) return;
            float you = pl.playerScale.GetModifiedValue, far = 3.5f * Mathf.Clamp(Mathf.Max(you, _szMul), 0.1f, 1f);
            Vector3 from = head.position + g.transform.forward * 0.12f * _szMul, to = cam.transform.position - from; bool hit = to.magnitude < far && Vector3.Angle(g.transform.forward, Flat(to)) < 45f; Vector3 way = hit ? to.normalized : g.transform.forward;
            SneezeSparks(from, way, _szMul >= 1f ? 1f : Mathf.Clamp((hit ? to.magnitude : far) / 1.2f, 0.1f, 1f));
            Log.LogInfo($"[Potion] she sneezes{(hit ? " at you" : ": it misses you")}"); if (!hit) return;
            Sig("Jolt", 0.4f); if (you < 0.7f) { if (you < 0.5f * _szMul) SneezeFling(g, pl); else Log.LogInfo($"[Potion] you are as big as she is ({you:0.00} to {_szMul:0.00}): it only tickles"); return; } if (works) YouShrink("her sneeze", strong ? YouSeconds * 1.5f : YouSeconds);
        }

        private void SneezeSparks(Vector3 from, Vector3 way, float u)
        {
            var ps = MakeSparks(null, new Color(0.75f, 0.92f, 1f)); if (ps == null) return;
            ps.name = "HWC.Sneeze"; Destroy(ps.gameObject, 3f); var m = ps.main; m.gravityModifier = 0.12f * u;
            for (int i = 0; i < 70; i++) ps.Emit(new ParticleSystem.EmitParams { position = from + Random.insideUnitSphere * 0.02f * u, velocity = (way + Random.insideUnitSphere * 0.28f) * Random.Range(1.2f, 4f) * u, startSize = Random.Range(0.012f, 0.045f) * u, startLifetime = Random.Range(0.4f, 1.1f) }, 1);
        }

        /// <summary>Tiny as you are, the next one blows you away.</summary>
        private void SneezeFling(Giantess g, PlayerDriver pl)
        {
            if (!PetYouFree(pl) || pl.stunned || pl.killed) return; Vector3 off = Flat(pl.transform.position - g.GetPosition()); off = off.sqrMagnitude > 0.01f ? off.normalized : g.transform.forward;
            if (pl.immuneToStun > 0) pl.Knockup(off, 0.8f); else pl.SendFlyingStun(-off, pl.controller.m_Jumping, 0.9f, 0.55f, pierceShrunkImmunity: true); CameraShake.Shake(0.4f, 0.3f); Log.LogInfo("[Potion] it blows you away");
        }

        private void YouShrink(string why, float seconds = YouSeconds, float size = YouSmall)
        {
            var pl = PlayerDriver.LocalPlayer; if (pl == null || pl.buffManager == null || !InLobbyNow || pl.playerScale.GetModifiedValue < 0.7f) return;
            if (_cuMine != null) CupBack(ref _cuMine, pl.transform.position);
            try { pl.buffManager.AddBuff(new PlayerBuffTemplates.TemporaryShrinkBuff(YouBuff, seconds, 1f - size, increaseSpeed: false)); _youSmall = true; } catch (System.Exception e) { Log.LogWarning("[Potion] you don't shrink: " + e.Message); return; }
            Log.LogInfo($"[Potion] you shrink ({why}), for {seconds:0} s"); if (size == YouSmall) StartCoroutine(YouShrinkSay());
        }
        private bool _youSmall;
        private IEnumerator YouShrinkSay()
        {
            yield return new WaitForSeconds(1.6f); if (TinyG == null || !InLobbyNow) yield break; TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, 2f);
            SayIdle(CharacterType.Akipo, new[] { ("AKIPO_DIALOGUE_HOUSE_ARRIVE_REPEAT_2_1", DialogueExpression.Shocked), ("AKIPO_DIALOGUE_GROW_END_43_1", DialogueExpression.Shocked), ("AKIPO_DIALOGUE_HOUSE_ARRIVE_REPEAT_11_1", DialogueExpression.Happy) }, true);   // So tiny… / You are so tiny! / Hehe… you look really cute when you're so incredibly tiny!
        }

        /// <summary>She helped: set down, you are your own size again.</summary>
        private void YouWhole()
        {
            _hpWhole = false; var pl = PlayerDriver.LocalPlayer; if (!_youSmall || pl == null || pl.buffManager == null) return;
            var b = pl.buffManager.GetBuff<PlayerBuff>(YouBuff); if (b != null) pl.buffManager.RemoveBuff(b); _youSmall = false; ZeroFall(pl); TinyPassSoon(); TeleFx(true); Log.LogInfo("[Palm] she makes you your own size again");
        }

        /// <summary>Update: never out of the lobby with it.</summary>
        private void YouSmallTick(PlayerDriver pl)
        {
            if (!_youSmall || pl == null || pl.buffManager == null) return;
            var b = pl.buffManager.GetBuff<PlayerBuff>(YouBuff); if (b == null) { _youSmall = false; TinyPassSoon(); return; }
            if (!InLobbyNow) { pl.buffManager.RemoveBuff(b); _youSmall = false; }
            else if (_pnRun == null && Pocket && TinyInArms && !_pkPalm && b.duration - b.elapsed < 1.4f) { Log.LogInfo("[Tiny] you grow back: down with her first"); TinyDrop(); }
        }

        // ---------------------------------------------------------------- how it looks and sounds
        /// <summary>LateUpdate, on top of her animation.</summary>
        private void FunPose(Giantess g)
        {
            float lean = 0f, nod = 0f;
            if (_snAt >= 0f)
            {   // back, back… and forward with a jerk
                float t = Time.time - _snAt, back = Mathf.SmoothStep(0f, 1f, t / SnBlow), gasp = 0.75f + 0.25f * Mathf.Sin(t * 9f), blow = Mathf.Clamp01((t - SnBlow + 0.06f) / 0.1f), rest = 1f - Mathf.SmoothStep(0f, 1f, _snMore ? (t - SnBlow - 0.12f) / (SnShort - 0.15f) : (t - SnBlow - 0.3f) / (SnEnd - SnBlow - 0.3f));
                lean = Mathf.Lerp(-9f * back * gasp, 20f, blow) * rest; nod = Mathf.Lerp(-16f * back * gasp, 20f, blow) * rest;
            }
            else if (_hicAt >= 0f) { float k = Mathf.Sin(Mathf.Clamp01((Time.time - _hicAt) / (0.7f * HicLen)) * Mathf.PI); lean = -5f * k; nod = -6f * k; }
            else return;
            var c = g.animator.GetBoneTransform(HumanBodyBones.Chest) ?? g.animator.GetBoneTransform(HumanBodyBones.Spine); if (c != null) c.rotation = Quaternion.AngleAxis(lean, g.transform.right) * c.rotation;
            var h = g.animator.GetBoneTransform(HumanBodyBones.Head); if (h != null) h.rotation = Quaternion.AngleAxis(nod, g.transform.right) * h.rotation;
        }

        private AudioClip _hicClip, _snClip; private AudioSource _funAudio;
        private void FunSound(Giantess g, ref AudioClip clip, System.Func<AudioClip> make, float pitch)
        {
            if (clip == null) clip = make(); var head = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null; if (head == null) return;
            if (_funAudio == null) { var o = new GameObject("HWC.FunSound"); _funAudio = o.AddComponent<AudioSource>(); _funAudio.spatialBlend = 1f; _funAudio.minDistance = 1.5f; _funAudio.maxDistance = 25f; }
            float far = IsTiny(g) ? 1f : Mathf.Max(1f, HipUnit(g)); _funAudio.minDistance = 1.5f * far; _funAudio.maxDistance = 25f * far;   // (heard from as far as she is big)
            _funAudio.transform.position = head.position; _funAudio.pitch = pitch * (Pocket ? 1.35f : Tall ? 0.85f : 1f); _funAudio.PlayOneShot(clip, _touchVolume.Value * (IsTiny(g) ? 0.7f : 1.3f));
        }

        private static bool _hicGame;
        /// <summary>The game's own gulp (played higher); not there: the built-in one.</summary>
        private static AudioClip GameHic()
        {
            AudioClip best = null; try { var am = AudioManager.Instance; for (int i = 0; am != null && i < 30; i++) { var c = am.GetRandomAudioClip(SoundType.ItemDrink); if (c != null && (best == null || c.length < best.length)) best = c; } } catch { }
            _hicGame = best != null && best.length < 1.2f; if (_hicGame) best.LoadAudioData();
            Log.LogInfo($"[Potion] hiccup sound: {(_hicGame ? $"{best.name} ({best.length:0.00} s)" : "built-in")}"); return _hicGame ? best : MakeHic();
        }

        /// <summary>Built-in: a short, high, cut-off "hic".</summary>
        private static AudioClip MakeHic()
        {
            const int rate = 44100; const float len = 0.17f; int n = (int)(rate * len); var d = new float[n]; double ph = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate, k = t / len; ph += 2 * System.Math.PI * Mathf.Lerp(430f, 820f, k * k) / rate;
                float env = Mathf.Clamp01(t / 0.012f) * Mathf.Clamp01((len - t) / 0.018f) * (0.5f + 0.5f * k);
                d[i] = (float)(System.Math.Sin(ph) + 0.45 * System.Math.Sin(2 * ph) + 0.2 * System.Math.Sin(3 * ph)) * env * 0.4f;
            }
            var c = AudioClip.Create("HWCHic", n, 1, rate, false); c.SetData(d, 0); return c;
        }

        /// <summary>Built-in: a small "a-tchoo": a voiced start, then a burst of air.</summary>
        private AudioClip _snBigClip, _gaspClip;
        /// <summary>From someone as big as a church tower: the sneeze, deeper and fuller, a thump under it, and the wind of it rolling away.</summary>
        private static AudioClip MakeBigSneeze()
        {
            const int rate = 44100; const float len = 2.4f; int n = (int)(rate * len); var d = new float[n]; double ph = 0, th = 0; var rnd = new System.Random(11); float low = 0f, deep = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate, w = (float)(rnd.NextDouble() * 2 - 1); low += (w - low) * 0.22f; deep += (w - deep) * 0.035f;
                float air = Mathf.Clamp01(t / 0.01f) * Mathf.Exp(-t * 7f), wind = Mathf.Clamp01(t / 0.12f) * Mathf.Exp(-t * 2.1f), voice = Mathf.Clamp01((t - 0.04f) / 0.03f) * Mathf.Exp(-Mathf.Max(0f, t - 0.12f) * 6f);
                ph += 2 * System.Math.PI * Mathf.Lerp(430f, 210f, Mathf.Clamp01((t - 0.05f) / 0.4f)) / rate; th += 2 * System.Math.PI * Mathf.Lerp(85f, 38f, Mathf.Clamp01(t / 0.4f)) / rate;
                float x = (w - low) * air * 0.8f + low * air * 0.7f + deep * wind * 3.2f + (float)(System.Math.Sin(ph) + 0.5 * System.Math.Sin(2 * ph) + 0.25 * System.Math.Sin(3 * ph)) * voice * 0.45f + (float)System.Math.Sin(th) * Mathf.Exp(-t * 4.5f) * 0.9f;
                d[i] = (float)System.Math.Tanh(1.6 * x) * Mathf.Clamp01((len - t) / 0.3f);
            }
            var c = AudioClip.Create("HWCBigSneeze", n, 1, rate, false); c.SetData(d, 0); return c;
        }

        /// <summary>The breath before it: in, and in again.</summary>
        private static AudioClip MakeGasp()
        {
            const int rate = 44100; const float len = 1.15f; int n = (int)(rate * len); var d = new float[n]; var rnd = new System.Random(5); float low = 0f, last = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate, w = (float)(rnd.NextDouble() * 2 - 1), k = t < 0.45f ? t / 0.45f : (t - 0.45f) / 0.7f, on = k * k * Mathf.Clamp01((1f - k) / 0.12f) * (t < 0.45f ? 0.55f : 1f);
                low += (w - low) * Mathf.Lerp(0.06f, 0.22f, k); last += (low - last) * 0.02f; d[i] = Mathf.Clamp((low - last) * on * 1.6f, -1f, 1f);
            }
            var c = AudioClip.Create("HWCGasp", n, 1, rate, false); c.SetData(d, 0); return c;
        }

        private static AudioClip MakeSneeze()
        {
            const int rate = 44100; const float len = 0.6f; int n = (int)(rate * len); var d = new float[n]; double ph = 0; var rnd = new System.Random(7); float low = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate, w = (float)(rnd.NextDouble() * 2 - 1); low += (w - low) * 0.25f; float hiss = w - low;
                float air = Mathf.Clamp01(t / 0.008f) * Mathf.Exp(-t * 11f); ph += 2 * System.Math.PI * Mathf.Lerp(620f, 330f, Mathf.Clamp01((t - 0.05f) / 0.3f)) / rate;
                float voice = Mathf.Clamp01((t - 0.05f) / 0.03f) * Mathf.Exp(-Mathf.Max(0f, t - 0.08f) * 9f);
                d[i] = Mathf.Clamp(hiss * air * 0.75f + (float)(System.Math.Sin(ph) + 0.4 * System.Math.Sin(2 * ph)) * voice * 0.28f, -1f, 1f);
            }
            var c = AudioClip.Create("HWCSneeze", n, 1, rate, false); c.SetData(d, 0); return c;
        }
    }
}
