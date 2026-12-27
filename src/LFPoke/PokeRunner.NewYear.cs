using System.Collections;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// The last day of the year and the first one, by the clock of your computer: every night of the lobby, from its midnight till its dawn (four and a half minutes), there are fireworks over the village. At the turn of the year itself
    /// (or if you come in within its first minutes) the lobby's own clock runs to midnight for it. Sparks, light and sound only: nothing flies at anybody, breaks or hurts, and none goes up near one of them. Debug mode: F4 starts and ends it.
    /// </summary>
    public partial class PokeRunner
    {
        private const float NyDawn = 5.6f, NyMost = 420f, NyLate = 5f;   // the lobby's hour when it ends; never longer (s); minutes into the year that still count
        private int _nyYear; private float _nyLook; private bool _nyOn, _nyStop, _nyEnough; private ParticleSystem _nyPs; private Light _nyLight; private float _nyFlash, _nyBright; private AudioClip _nyBoom, _nyCrack, _nyRise, _nyWhoosh; private System.Action _dNewYear;

        /// <summary>Update.</summary>
        private ConfigEntry<bool> _nyCfg;
        private void BindNewYear(ConfigFile cfg) => _nyCfg = cfg.Bind("Lobby", "Fireworks", true, "Fireworks over the lobby on New Year's Eve.");

        private void UpdateNewYear()
        {
            if (_debug.Value && Input.GetKeyDown(KeyCode.F4) && InLobbyNow) { if (_nyOn) _nyStop = _nyEnough = true; else { Log.LogInfo("[NewYear] by hand"); StartCoroutine(NyRun(true)); } }
            if (_nyLight != null) { _nyFlash = Mathf.MoveTowards(_nyFlash, 0f, Time.deltaTime / 0.7f); _nyLight.intensity = _nyBright * _nyFlash * _nyFlash; _nyLight.enabled = _nyFlash > 0f; }
            if (Time.unscaledTime < _nyLook) return; _nyLook = Time.unscaledTime + 0.5f;
            var t = System.DateTime.Now; if (_nyYear == 0) _nyYear = t.DayOfYear == 1 && t.TimeOfDay.TotalMinutes < NyLate ? t.Year - 1 : t.Year;
            if (t.Year > _nyYear && (t.DayOfYear > 1 || t.TimeOfDay.TotalMinutes >= NyLate)) _nyYear = t.Year;   // (you were elsewhere at the turn)
            bool night = TimeOfDay.Instance != null && NiHour() < NyDawn - 0.3f; if (!night) _nyEnough = false;
            if (!_nyCfg.Value || !InLobbyNow || _nyOn || PlayerDriver.LocalPlayer == null || Camera.main == null) return;
            if (t.Year > _nyYear) { _nyYear = t.Year; Log.LogInfo($"[NewYear] happy {t.Year}!"); StartCoroutine(NyRun(true)); return; }
            if (night && !_nyEnough && (t.DayOfYear == 1 || t.Month == 12 && t.Day == 31)) { Log.LogInfo($"[NewYear] a night of {t:MM-dd}: fireworks till dawn"); StartCoroutine(NyRun(false)); }
        }

        private bool NyGoes => !_nyStop && InLobbyNow && PlayerDriver.LocalPlayer != null && Camera.main != null;

        private IEnumerator NyRun(bool toMidnight)
        {
            _nyOn = true; _nyStop = false; float began = Time.time; int shells = 0;
            try
            {
                _nyPs = MakeSparks(null, Color.white); if (_nyPs == null) yield break; _nyPs.name = "HWC.NewYear"; var m = _nyPs.main; m.maxParticles = 9000; m.gravityModifier = 0.3f;
                var drag = _nyPs.limitVelocityOverLifetime; drag.enabled = true; drag.limit = 2.5f; drag.dampen = 0.055f;
                _nyLight = new GameObject("HWC.NewYearLight").AddComponent<Light>(); _nyLight.type = LightType.Point; _nyLight.range = 170f; _nyLight.shadows = LightShadows.None; _nyLight.enabled = false; _nyFlash = 0f;
                if (_nyBoom == null) { _nyBoom = NyClip(0); _nyCrack = NyClip(1); _nyRise = NyClip(2); _nyWhoosh = NyClip(3); }

                // ---- midnight in the lobby too. (Somebody small or grown has till ITS midnight: for her it is only dark, the same day)
                var tod = TimeOfDay.Instance; float h = NiHour();
                if (toMidnight && tod != null && h > 3f)
                {
                    float from = tod.time, day = Mathf.Floor(from / TinyDay) * TinyDay, to = !(TinyG is null) || _sgOn ? day + 1f : day + TinyDay + 1f; Log.LogInfo($"[NewYear] the lobby's clock: from {h:0.0} h to midnight{(to < from ? " (of the same day)" : "")}");
                    for (float t = 0f; t < 5f && NyGoes && tod != null; t += Time.deltaTime) { tod.SetTime(Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / 5f)) / 60f); yield return null; }
                    if (tod != null && NyGoes) tod.SetTime(to / 60f);
                }

                // ---- till dawn: a dense beginning, waves, and once more all of it
                float start = Time.time, next = start, sayAt = start + 5f, burst = 0f; int said = 0, left = 0, plan = 0; Vector3 spot = default; float pace = tod != null ? Mathf.Max(0.1f, tod.timeScale) : 1.3333f;
                while (NyGoes && Time.time - start < NyMost)
                {
                    float now = Time.time, rest = tod != null ? (NyDawn - NiHour()) * 60f / pace : 270f - (now - start); if (rest <= 0f) break;
                    _niNo = Mathf.Max(_niNo, now + 5f);   // (she stays up for it)
                    bool dense = now - start < 25f || rest < 22f;
                    if (now >= next)
                    {
                        if (left <= 0)
                        {   // what comes next: 0 a loose group, 1 a volley, quick, small and near, side by side, 2 single ones with time to look at them, 3 (after a silence) one huge one, or two
                            float r = Random.value; plan = r < (dense ? 0.55f : 0.38f) ? 0 : r < (dense ? 0.9f : 0.62f) ? 1 : r < (dense ? 0.9f : 0.82f) ? 2 : 3;
                            left = plan == 0 ? dense ? 6 : Random.Range(2, 6) : plan == 1 ? Random.Range(6, 12) : plan == 2 ? Random.Range(1, 4) : Random.value < 0.3f ? 2 : 1; burst = plan == 0 ? dense ? 0.35f : Random.Range(0.3f, 1.1f) : plan == 1 ? Random.Range(0.1f, 0.22f) : plan == 2 ? Random.Range(1.3f, 2.6f) : 0.5f;
                            if (plan == 1 && !NyPlace(out spot, 55f, 80f)) plan = 0;
                        }
                        if (plan == 1)
                        {
                            Vector3 across = Vector3.Cross(Vector3.up, Flat(spot - Camera.main.transform.position)).normalized, one = spot + across * (left % 2 == 0 ? 1f : -1f) * Random.Range(3f, 24f);
                            if (NyFree(one)) { shells++; StartCoroutine(NyShell(one, Random.Range(0.45f, 0.7f), Random.Range(28f, 50f))); }
                        }
                        else if (NyPlace(out var ground, plan == 3 ? 100f : 75f, 150f))
                        {
                            bool high = plan == 3 || Random.value < 0.2f; shells++; StartCoroutine(NyShell(ground, plan == 3 ? Random.Range(1.9f, 2.5f) : Random.value < 0.25f ? Random.Range(1.35f, 1.7f) : Random.Range(0.8f, 1.2f), high ? Random.Range(100f, 145f) : Random.Range(50f, 90f)));
                        }
                        next = now + (--left > 0 ? burst * Random.Range(0.7f, 1.3f) : dense ? Random.Range(0.6f, 1.6f) : Random.value < 0.3f ? Random.Range(5f, 8f) : Random.Range(1.5f, 4f));
                    }
                    if (now > sayAt && said < NySays.Length && !TagTalks && !AsAsleep && !_niSleeps) { SayIdle(CharacterType.Akipo, One(NySays[said].Item1, NySays[said].Item2)); said++; sayAt = now + 60f; }
                    yield return null;
                }
                for (float t = 0f; t < 7f && InLobbyNow; t += Time.deltaTime) yield return null;   // (the last ones burn out)
            }
            finally
            {
                Log.LogInfo($"[NewYear] over after {Time.time - began:0} s, {shells} rockets, the lobby's clock {NiHour():0.0} h"); if (_nyPs != null) Destroy(_nyPs.gameObject); if (_nyLight != null) Destroy(_nyLight.gameObject); _nyPs = null; _nyLight = null; _nyOn = _nyStop = false;
            }
        }
        private static readonly (string, DialogueExpression)[] NySays = { ("AKIPO_DIALOGUE_RECOIL_START_9", DialogueExpression.Shocked), ("AKIPO_DIALOGUE_GROW_END_29_3", DialogueExpression.Happy), ("AKIPO_DIALOGUE_IDLE_NIGHTTIME_3", DialogueExpression.Glowing) };   // Did someone set off fireworks… / Feels like we should celebrate, right? / The night sky is beautiful

        /// <summary>Round you, mostly where you look, and well away from each of them.</summary>
        private static bool NyFree(Vector3 at) { foreach (var g in AllGiantesses()) if (g != null && g.animator != null && Flat(g.GetPosition() - at).magnitude < 25f + 2f * HipUnit(g)) return false; return true; }
        private static bool NyPlace(out Vector3 at, float near, float distant)
        {
            var cam = Camera.main.transform; Vector3 f = Flat(cam.forward); if (f.sqrMagnitude < 1e-4f) f = Flat(cam.up); f.Normalize();
            for (int i = 0; i < 10; i++)
            {
                at = cam.position + Quaternion.AngleAxis(Random.value < 0.75f ? Random.Range(-50f, 50f) : Random.Range(-180f, 180f), Vector3.up) * f * Random.Range(near, distant); at.y = cam.position.y - 2f;
                if (NyFree(at)) return true;
            }
            at = default; return false;
        }

        /// <summary>One rocket: up, and one of five kinds of flower. size: 1 the usual one; high: metres.</summary>
        private IEnumerator NyShell(Vector3 from, float size, float high)
        {
            float up = Mathf.Lerp(1.1f, 2.6f, Mathf.InverseLerp(28f, 145f, high)) * Random.Range(0.9f, 1.1f), trail = 0f, big = Mathf.Sqrt(size); Vector3 top = from + new Vector3(Random.Range(-9f, 9f), high, Random.Range(-9f, 9f));
            var rise = Random.value < (size > 1.8f ? 1f : size < 0.75f ? 0.4f : 0.65f) ? NySound(_nyRise, from, size < 0.75f ? 0.35f : 0.6f, NyRiseLen / up * Random.Range(0.92f, 1.08f)) : NySound(_nyWhoosh, from, 0.5f, NyRiseLen / up);   // (some of them scream, the others only hiss)
            for (float t = 0f; t < up; t += Time.deltaTime)
            {
                if (_nyPs == null) yield break; float k = 1f - t / up;
                if (t >= trail) { trail = t + 0.03f; NyStar(Vector3.Lerp(from, top, 1f - k * k), Random.insideUnitSphere * 0.7f, 0.8f * big, 0.55f, new Color(1f, 0.8f, 0.45f)); }
                if (rise != null) rise.transform.position = Vector3.Lerp(from, top, 1f - k * k);
                yield return null;
            }
            if (_nyPs == null) yield break;
            int kind = Random.Range(0, 5); float hue = Random.value; Color a = Color.HSVToRGB(hue, 0.8f, 1f), b = Color.HSVToRGB(Mathf.Repeat(hue + Random.Range(0.3f, 0.6f), 1f), 0.65f, 1f), gold = new Color(1f, 0.75f, 0.35f); float wide = Random.Range(24f, 36f) * size, dot = big, live = Mathf.Lerp(1f, big, 0.6f); int N(int n) => Mathf.RoundToInt(n * Mathf.Clamp(size, 0.5f, 1.8f));
            if (kind == 3) a = gold;
            switch (kind)
            {
                case 1: { var tilt = Random.rotation; for (int i = 0, n = N(60); i < n; i++) NyStar(top, tilt * Quaternion.Euler(0f, i * 360f / n, 0f) * Vector3.forward * wide, 1.7f * dot, 2f * live, a); for (int i = 0; i < N(45); i++) NyStar(top, Random.onUnitSphere * wide * 0.4f, 1.4f * dot, 1.6f * live, b); break; }   // a ring round a ball
                case 2: for (int i = 0; i < N(150); i++) NyStar(top, Random.onUnitSphere * wide * (i % 2 == 0 ? 1f : 0.55f), 1.6f * dot, Random.Range(1.6f, 2.3f) * live, i % 2 == 0 ? a : b); break;   // one in the other
                case 3: for (int i = 0; i < N(170); i++) NyStar(top, Random.onUnitSphere * wide * Random.Range(0.5f, 0.9f), 1.2f * dot, Random.Range(3f, 4.6f) * live, gold); break;   // a golden willow
                default: for (int i = 0; i < N(140); i++) NyStar(top, Random.onUnitSphere * wide * Random.Range(0.9f, 1.05f), 1.7f * dot, Random.Range(1.6f, 2.4f) * live, kind == 4 ? Color.HSVToRGB(Random.value, 0.75f, 1f) : a); break;   // a ball; all colours
            }
            if (_nyLight != null) { _nyLight.transform.position = top; _nyLight.color = Color.Lerp(a, Color.white, 0.3f); _nyBright = 60f * Mathf.Clamp(size, 0.5f, 2f); _nyFlash = 1f; }
            var cam = Camera.main; float far = cam != null ? Vector3.Distance(cam.transform.position, top) : 100f;
            for (float t = 0f; t < far / 340f; t += Time.deltaTime) yield return null;   // (the sound comes after the light)
            float near = Mathf.Clamp01(1.3f - far / 260f); NySound(_nyBoom, top, Mathf.Clamp(0.55f + 0.4f * size, 0.6f, 1f) * Random.Range(0.88f, 1f), Mathf.Clamp(1.12f - 0.17f * size, 0.68f, 1.05f) * Random.Range(0.93f, 1.07f));   // (the bigger, the deeper)
            if (size > 1.3f && near > 0f) { CameraShake.Shake(0.35f, 0.07f * size * near); Sig("Jolt", 0.2f * size * near); }   // you feel it in your chest
            if (kind != 0 && kind != 3) yield break;
            for (float t = 0f; t < 1.1f; t += Time.deltaTime) yield return null;
            NySound(_nyCrack, top, 0.45f); for (int i = 0; i < 70 && _nyPs != null; i++) { if (i % 7 == 6) yield return null; if (_nyPs != null) NyStar(top + Random.insideUnitSphere * wide * 0.45f - Vector3.up * 3f, Random.insideUnitSphere * 2f, 1.1f, Random.Range(0.15f, 0.5f), Color.white); }   // it crackles
        }

        private void NyStar(Vector3 at, Vector3 way, float size, float life, Color c) => _nyPs.Emit(new ParticleSystem.EmitParams { position = at, velocity = way, startSize = size * Random.Range(0.8f, 1.2f), startLifetime = life, startColor = c }, 1);

        private AudioSource NySound(AudioClip c, Vector3 at, float loud, float pitch = 0f)
        {
            if (c == null) return null; var o = new GameObject("HWC.NewYearSound"); o.transform.position = at; var s = o.AddComponent<AudioSource>(); s.clip = c; s.spatialBlend = 0.85f; s.dopplerLevel = 0f; s.minDistance = 60f; s.maxDistance = 420f; s.rolloffMode = AudioRolloffMode.Linear; s.pitch = pitch > 0f ? pitch : Random.Range(0.85f, 1.15f); s.volume = loud * _touchVolume.Value;
            var mine = PlayerDriver.LocalPlayer != null ? PlayerDriver.LocalPlayer.cameraAudioSFX : null; if (mine != null && mine.audioSource != null) s.outputAudioMixerGroup = mine.audioSource.outputAudioMixerGroup;
            s.Play(); Destroy(o, c.length / s.pitch + 0.2f); return s;
        }

        private const float NyRiseLen = 1.9f;
        /// <summary>Built-in: 0 the bang, rolling away; 1 the crackle; 2 the scream on the way up; 3 only a hiss.</summary>
        private static AudioClip NyClip(int kind)
        {
            const int rate = 44100; float len = kind == 0 ? 3.2f : kind == 1 ? 1.2f : NyRiseLen; int n = (int)(rate * len); var d = new float[n]; var rnd = new System.Random(31 + kind); float low = 0f, deep = 0f, snap = 0f, peak = 0f, air = 0f; double ph = 0, sub = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate, w = (float)(rnd.NextDouble() * 2 - 1), x; low += (w - low) * 0.12f; deep += (w - deep) * 0.02f;
                if (kind == 0)
                {   // a hard crack, the thump under it, and a deep roll that dies slowly; driven, so that it is loud without clipping
                    ph += 2 * System.Math.PI * Mathf.Lerp(95f, 42f, Mathf.Clamp01(t / 0.18f)) / rate; sub += 2 * System.Math.PI * Mathf.Lerp(52f, 30f, Mathf.Clamp01(t / 0.9f)) / rate;
                    x = (w - low) * Mathf.Exp(-t * 70f) * 0.9f + low * Mathf.Exp(-t * 16f) * 1.8f + (float)System.Math.Sin(ph) * Mathf.Exp(-t * 7f) * 1.5f + (float)System.Math.Sin(sub) * Mathf.Clamp01(t / 0.03f) * Mathf.Exp(-t * 2.4f) * 1.1f + deep * Mathf.Clamp01(t / 0.05f) * Mathf.Exp(-t * 1.5f) * 3.4f;
                    x = (float)System.Math.Tanh(x * 1.7f);
                }
                else if (kind == 1) { if (rnd.NextDouble() < 70.0 / rate) snap = 0.4f + 0.6f * (float)rnd.NextDouble(); snap *= 0.994f; x = (w - low) * snap * Mathf.Sin(Mathf.PI * t / len); }
                else
                {   // the scream: higher and higher, fluttering, with an edge to it; the hiss of the rocket behind it
                    float k = t / len; air += (w - air) * Mathf.Lerp(0.35f, 0.75f, k); ph += 2 * System.Math.PI * (Mathf.Lerp(1500f, 3700f, 1f - (1f - k) * (1f - k)) + 70f * Mathf.Sin(t * 170f)) / rate;
                    float scream = kind == 2 ? ((float)System.Math.Sin(ph) + 0.35f * (float)System.Math.Sin(2 * ph) + 0.15f * (float)System.Math.Sin(3 * ph)) * (0.8f + 0.2f * Mathf.Sin(t * 210f)) * 0.55f : 0f;
                    x = (scream + (w - air) * (kind == 2 ? 0.22f : 0.6f) + low * (1f - k) * 0.9f) * Mathf.Clamp01(t / 0.06f) * Mathf.Lerp(1f, 0.45f, k) * Mathf.Clamp01((len - t) / 0.12f);
                }
                d[i] = x * Mathf.Clamp01(t / 0.002f) * Mathf.Clamp01((len - t) / 0.1f); peak = Mathf.Max(peak, Mathf.Abs(d[i]));
            }
            if (peak > 0f) for (int i = 0; i < n; i++) d[i] *= 0.9f / peak;
            var c = AudioClip.Create("HWC.NewYear" + kind, n, 1, rate, false); c.SetData(d, 0); return c;
        }
    }
}
