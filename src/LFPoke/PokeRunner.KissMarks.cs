using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Akipo's kisses leave a heart on your view here and there, as her lips would. In love she does so again and again, and they stay: when she presses you to her chest they are wiped off.
    /// </summary>
    public partial class PokeRunner
    {
        private const int KmMost = 14; private const float KmStay = 75f, KmShort = 18f, KmFade = 5f, KmWipe = 0.7f;   // seconds
        private sealed class LipMark { public Vector2 at, way; public float size, alpha, born, stay = KmStay, wipe = -1f; public Color col; public int tex; }
        private readonly List<LipMark> _kmMarks = new List<LipMark>(); private static Texture2D[] _kmTex;

        private IEnumerator KissMarkLater(float after, float big) { yield return new WaitForSeconds(after); KissMark(big); }
        /// <summary>She has kissed you. In love: more of them, and they stay till she wipes them off; else a single one, for a while.</summary>
        private void KissMark(float big = 1f)
        {
            if (!_heartsOn.Value || !InLobbyNow) return; BlWetter(big); bool love = Time.time < _poLove || _blHeld; int n = love && big > 0.75f ? Random.Range(1, 4) : 1; var pl = PlayerDriver.LocalPlayer;
            float you = _youSmall || pl != null && pl.playerScale.GetModifiedValue < 0.7f ? 2f : _blHeld ? 2.8f : 1f;   // you are small: her lips are twice as big on you; she is at her full size: more than that
            for (int i = 0; i < n; i++)
            {
                Vector2 p = Vector2.zero; bool ok = false;
                for (int k = 0; k < 12 && !ok; k++)
                {   // not in the middle (her face is there), nor on top of each other
                    p = new Vector2(Random.Range(0.06f, 0.94f), Random.Range(0.08f, 0.9f)); ok = new Vector2((p.x - 0.5f) * 1.5f, p.y - 0.5f).magnitude > 0.3f;
                    foreach (var m in _kmMarks) if ((m.at - p).magnitude < Mathf.Min(0.18f, 0.09f * you)) ok = false;
                }
                if (!ok) continue; if (_kmMarks.Count >= KmMost) _kmMarks.RemoveAt(0);
                _kmMarks.Add(new LipMark { at = p, size = Random.Range(0.07f, 0.13f) * big * you, stay = love ? KmStay : KmShort, alpha = Random.Range(0.55f, 0.8f), born = Time.time + 0.12f * i, tex = Random.Range(0, 5), col = Color.Lerp(new Color(1f, 0.3f, 0.5f), new Color(1f, 0.55f, 0.75f), Random.value) });
            }
        }

        /// <summary>Her chest is on your face: off with them, one after the other.</summary>
        private void KissMarksWipe()
        {
            _blWet *= 0.3f; if (_kmMarks.Count == 0) return; float side = Random.value < 0.5f ? 1f : -1f; if (_debug.Value) Log.LogInfo($"[Love] {_kmMarks.Count} hearts wiped off your view");
            foreach (var m in _kmMarks) if (m.wipe < 0f) { m.wipe = Time.time + Random.Range(0.1f, 0.9f); m.way = new Vector2(side * Random.Range(0.05f, 0.12f), Random.Range(0.04f, 0.1f)); }
        }

        /// <summary>The lobby is left (drawing them stops in the menu already, so it can't see to that): none may come along into the next one.</summary>
        private void KissMarksForget() { _kmMarks.Clear(); _blWet = 0f; if (_hearts != null) _hearts.Clear(); }

        /// <summary>OnGUI, with the other overlays.</summary>
        private void DrawKissMarks()
        {
            if (_kmMarks.Count == 0) return; float now = Time.time;
            if (!InLobbyNow) { _kmMarks.Clear(); return; }
            _kmMarks.RemoveAll(m => now > m.born + m.stay + KmFade || m.wipe >= 0f && now > m.wipe + KmWipe); if (_kmMarks.Count == 0 || Event.current.type != EventType.Repaint) return;
            if (_kmTex == null || _kmTex[0] == null) { _kmTex = new Texture2D[5]; for (int i = 0; i < 5; i++) _kmTex[i] = MakeKissMark((i - 2) * 13f, i); }
            var was = GUI.color; float h = Screen.height, w = Screen.width;
            foreach (var m in _kmMarks)
            {
                float t = now - m.born; if (t < 0f) continue; float a = m.alpha * Mathf.Clamp01(t / 0.12f) * (1f - Mathf.Clamp01((t - m.stay) / KmFade)), size = m.size * h * (1f + 0.25f * (1f - Mathf.SmoothStep(0f, 1f, t / 0.25f))), wide = size, high = size; Vector2 at = m.at;
                if (m.wipe >= 0f && now > m.wipe)
                {   // smeared as it goes
                    float k = Mathf.Clamp01((now - m.wipe) / KmWipe); at += m.way * k; wide *= 1f + 0.9f * k; high *= 1f + 0.3f * k; a *= (1f - k) * (1f - k);
                }
                var c = m.col; c.a = a; GUI.color = c; ODraw(new Rect(at.x * w - wide * 0.5f, at.y * h - high * 0.5f, wide, high), _kmTex[m.tex]);
            }
            GUI.color = was;
        }

        /// <summary>A soft heart, tilted, a little uneven like a print.</summary>
        private static Texture2D MakeKissMark(float tilt, int seed)
        {
            const int N = 128; var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "HWC.KissMark", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave }; var px = new Color32[N * N]; float co = Mathf.Cos(tilt * Mathf.Deg2Rad), si = Mathf.Sin(tilt * Mathf.Deg2Rad);
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    float u = (i + 0.5f) / N * 2f - 1f, v = (j + 0.5f) / N * 2f - 1f, x = (u * co + v * si) * 1.55f, y = (v * co - u * si) * 1.55f + 0.12f, q = x * x + y * y - 1f, f = q * q * q - x * x * y * y * y;   // (the heart curve: inside below 0)
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, -0.06f, f)), rough = Mathf.PerlinNoise(i * 0.07f + seed * 17f, j * 0.07f + 3f), rim = Mathf.InverseLerp(-0.5f, 0f, f);
                    a *= Mathf.Lerp(0.6f, 1f, rough) * Mathf.Lerp(0.72f, 1f, rim); px[j * N + i] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01(a)));
                }
            tex.SetPixels32(px); tex.Apply(false, true); return tex;
        }
    }
}
