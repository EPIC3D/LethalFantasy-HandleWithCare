using System.Collections;
using System.Linq;
using UnityEngine;

namespace LFPoke
{
    /// <summary>The stone hums while you rub it, higher and louder the nearer it is to turning. A bottle's cork pops, she swallows, the magic in it chimes. The game's own sounds, except the cork.</summary>
    public partial class PokeRunner
    {
        private AudioSource _stoneHum; private float _stoneHumLook;
        private static readonly string[] HumNames = { "energy_loop", "buff_loop", "craft_ambience" };   // the first of them that is loaded here

        /// <summary>LateUpdate, after the stone's light.</summary>
        private void StoneHum()
        {
            float c = _stoneCharge;
            if (_stoneHum == null)
            {
                if (c <= 0.01f || Time.unscaledTime < _stoneHumLook || _stone == null) return; _stoneHumLook = Time.unscaledTime + 5f;
                var all = Resources.FindObjectsOfTypeAll<AudioClip>(); AudioClip clip = null; foreach (var n in HumNames) if (clip == null) clip = all.FirstOrDefault(x => x != null && x.name == n);
                if (clip == null) { try { clip = AudioManager.Instance?.GetRandomAudioClip(SoundType.BuildingSpawnBuildup); } catch { } }
                Log.LogInfo("[Stone] its hum: " + (clip != null ? clip.name : "none here")); if (clip == null) return;
                var o = new GameObject("HWC.StoneHum"); o.transform.position = _stoneCol != null ? _stoneCol.bounds.center : _stone.transform.position;
                _stoneHum = o.AddComponent<AudioSource>(); _stoneHum.clip = clip; _stoneHum.loop = true; _stoneHum.playOnAwake = false; _stoneHum.spatialBlend = 1f; _stoneHum.dopplerLevel = 0f; _stoneHum.minDistance = 2f; _stoneHum.maxDistance = 25f; _stoneHum.volume = 0f;
            }
            float want = PauseMenu.IsPaused ? 0f : Mathf.Clamp01(c * 1.6f) * (0.35f + 0.65f * c) * Mathf.Clamp01(_touchVolume.Value * 0.7f);
            _stoneHum.volume = Mathf.MoveTowards(_stoneHum.volume, want, Time.unscaledDeltaTime * 1.5f); _stoneHum.pitch = Mathf.Lerp(0.6f, 1.5f, c * c * 0.5f + c * 0.5f);
            if (_stoneHum.volume > 0.001f) { if (!_stoneHum.isPlaying) _stoneHum.Play(); } else if (want <= 0f && _stoneHum.isPlaying) _stoneHum.Stop();
        }
        private void StoneHumForget() { if (_stoneHum != null) Destroy(_stoneHum.gameObject); _stoneHum = null; _stoneHumLook = 0f; }

        // ---------------------------------------------------------------- bottles
        private AudioClip _popClip, _chimeClip;
        private void PotionPop(Giantess g, string name) { if (g == null || name == null || !name.StartsWith("Potion_", System.StringComparison.Ordinal)) return; FunSound(g, ref _popClip, MakePop, Random.Range(0.92f, 1.1f)); var h = _cuHers != null && _cuHers.name == name ? _cuHers : _cuMine; if (h != null && h.copy != null) StartCoroutine(PotionFizz(h)); }

        private static Texture2D _fizzTex;
        /// <summary>The cork is out: for a moment it fizzes, a gush of little bubbles out of the neck and a few late ones.</summary>
        private IEnumerator PotionFizz(Held h)
        {
            Color tint = PourTint(h); var ps = MakeSparks(null, tint); if (ps == null) yield break;
            if (_fizzTex == null)
            {   // a bubble: a thin bright rim, a glint, hardly anything inside
                const int n = 48; _fizzTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "HWC.Bubble", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f, d = Mathf.Sqrt(dx * dx + dy * dy), rim = Mathf.Clamp01(1f - Mathf.Abs(d - 0.8f) / 0.16f), glint = Mathf.Clamp01(1f - new Vector2(dx + 0.32f, dy - 0.36f).magnitude / 0.22f);
                    _fizzTex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(0.95f * rim + glint + (d < 0.8f ? 0.2f : 0f))));
                }
                _fizzTex.Apply();
            }
            ps.name = "HWC.Fizz"; var mat = ps.GetComponent<ParticleSystemRenderer>().material; mat.mainTexture = _fizzTex; Destroy(ps.gameObject, 3f); Destroy(mat, 3f);
            const float len = 0.7f; float owed = 7f;   // (so many at once with the pop)
            for (float t = 0f; t < len && ps != null && h.copy != null; t += Time.deltaTime)
            {
                var b = h.copy.transform; Vector3 neck = b.TransformPoint(h.mid * 2f), foot = b.position; float high = Mathf.Max(0.02f, (neck - foot).magnitude); Vector3 up = (neck - foot) / high;
                owed += Time.deltaTime * 70f * (1f - t / len) * (1f - t / len);
                for (; owed >= 1f; owed -= 1f)
                {
                    Vector3 side = Vector3.ProjectOnPlane(Random.insideUnitSphere, up); Color c = Color.Lerp(tint, Color.white, Random.Range(0.35f, 0.8f)); c.a = Random.Range(0.65f, 0.95f);
                    ps.Emit(new ParticleSystem.EmitParams { position = neck + side * high * 0.06f, velocity = (up * Random.Range(0.5f, 1.5f) * (1f - 0.5f * t / len) + side * 0.45f + Vector3.up * 0.25f) * high, startSize = high * Random.Range(0.035f, 0.1f), startLifetime = Random.Range(0.35f, 0.9f), startColor = c }, 1);
                }
                yield return null;
            }
        }
        private IEnumerator PotionPopSoon(Giantess g, string name, float after) { yield return new WaitForSeconds(after); PotionPop(g, name); }

        /// <summary>She swallows; the last of a potion: it chimes in her.</summary>
        private void DrinkSound(Giantess g, string name, bool last)
        {
            if (g == null) return; if (_hicClip == null) _hicClip = GameHic();
            if (_hicGame) FunSound(g, ref _hicClip, GameHic, Random.Range(0.95f, 1.08f));
            if (last && name != null && name.StartsWith("Potion_", System.StringComparison.Ordinal)) StartCoroutine(PotionChime(g));
        }
        private IEnumerator PotionChime(Giantess g)
        {
            yield return new WaitForSeconds(0.8f);
            if (_chimeClip == null) { try { _chimeClip = AudioManager.Instance?.GetRandomAudioClip(SoundType.GameplayEnchantmentCreate); } catch { } }
            if (g != null && _chimeClip != null) FunSound(g, ref _chimeClip, null, 1.15f);
        }

        /// <summary>Built-in: a cork leaves the neck of a bottle.</summary>
        private static AudioClip MakePop()
        {
            const int rate = 44100; const float len = 0.14f; int n = (int)(rate * len); var d = new float[n]; double ph = 0; var rnd = new System.Random(3);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate; ph += 2 * System.Math.PI * Mathf.Lerp(320f, 780f, Mathf.Clamp01(t / 0.03f)) / rate;
                float body = (float)System.Math.Sin(ph) * Mathf.Clamp01(t / 0.0015f) * Mathf.Exp(-t * 42f), click = (float)(rnd.NextDouble() * 2 - 1) * Mathf.Exp(-t * 420f) * 0.5f;
                d[i] = (body + click) * 0.7f * Mathf.Clamp01((len - t) / 0.01f);
            }
            var c = AudioClip.Create("HWCPop", n, 1, rate, false); c.SetData(d, 0); return c;
        }
    }
}
