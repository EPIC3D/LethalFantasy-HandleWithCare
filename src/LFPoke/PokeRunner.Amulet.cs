using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// The twins' crystal pendant (Red: a blue crystal, Blue: a red one; only when worn – the outfit menu can take it off).
    /// Clicking it charges it: it glows brighter with each click (fading again if you stop). Full: a flash, a line, and
    /// she shares her power – your shield fills up. Then it needs a while before it can do that again.
    /// </summary>
    public partial class PokeRunner
    {
        private const float AmuletPerClick = 0.18f, AmuletFade = 0.08f, AmuletCooldown = 12f, AmuletFillSeconds = 3f;

        private class Amulet
        {
            public Renderer r; public Material mat; public Color baseColor; public string colorProp;
            public Light light; public ParticleSystem sparks; public int blueTalks; public float talkedAt = -999f, charge, flash, readyAt, fillUntil, pulseAt = -99f;
        }
        private readonly Dictionary<Giantess, Amulet> _amulets = new Dictionary<Giantess, Amulet>();

        private static readonly (string key, DialogueExpression e)[] AmuletRed = { ("REDTWIN_DIALOGUE_QUESTION_REVIVE_A_1_3", DialogueExpression.Smug) };
        // the glow running over her body
        private static readonly (string key, DialogueExpression e)[] AmuletGlowRed = { ("REDTWIN_DIALOGUE_LEYLINE_START_3_1", DialogueExpression.Glowing) };
        private static readonly (string key, DialogueExpression e)[] AmuletGlowBlue = { ("BLUETWIN_DIALOGUE_LEYLINE_SUCCESS_2_1", DialogueExpression.Glowing) };
        // Blue, after the first time: the charging itself
        private static readonly (string key, DialogueExpression e)[] AmuletPulseBlue = { ("BLUETWIN_DIALOGUE_LEYLINE_START_4_1", DialogueExpression.Glowing) };
        private static readonly (string key, DialogueExpression e)[] AmuletBlue = { ("BLUETWIN_DIALOGUE_QUESTION_REVIVE_A_1_4", DialogueExpression.Neutral) };
        private static readonly (string key, DialogueExpression e)[] AmuletBlueLow = { ("BLUETWIN_DIALOGUE_IDLE_SHIELD_LOW_1", DialogueExpression.Frown) };

        // fiddling with her pendant (half charged, not too often)
        private static readonly (string key, DialogueExpression e)[] AmuletTouchRed = { ("REDTWIN_DIALOGUE_IDLE_CRAFTING_HINT_2_1", DialogueExpression.Smug) };
        private static readonly (string key, DialogueExpression e)[] AmuletTouchBlue = { ("BLUETWIN_DIALOGUE_IDLE_CRAFTING_HINT_3_1", DialogueExpression.Neutral) };

        // her sister watching: Red (no pendant of her own on now) eyes Blue's; Blue enjoys the glitter on Red's
        private static readonly (string key, DialogueExpression e)[] AmuletEnvyRed = { ("REDTWIN_DIALOGUE_HOUSE_IDLE_8_1", DialogueExpression.Smile) };
        private static readonly (string key, DialogueExpression e)[] AmuletWatchBlue = { ("BLUETWIN_DIALOGUE_LEVELSTART_ETERNALNIGHT_REPEAT10_1_2", DialogueExpression.Smile) };
        private float _amuletSisterAt = -999f;

        private static Renderer WornAmulet(Giantess g)
        {
            if (g == null) return null;
            foreach (var x in g.GetComponentsInChildren<Renderer>(false))
                if (x.enabled && x.gameObject.activeInHierarchy && x.name.ToLowerInvariant().Contains("amulet") && !x.name.ToLowerInvariant().Contains("string")) return x;
            return null;
        }

        /// <summary>While you charge one twin's pendant, the other may remark on it (now and then).</summary>
        private void AmuletSister(CharacterType ch, Amulet a)
        {
            if (a.charge < 0.3f || Time.time - _amuletSisterAt < 150f) return;
            var other = ch == CharacterType.RedTwin ? CharacterType.BlueTwin : CharacterType.RedTwin;
            Giantess sis = null;
            foreach (var x in AllGiantesses()) if (x != null && x.dialogue != null && x.dialogue.character == other) { sis = x; break; }
            if (sis == null) return;
            if (other == CharacterType.RedTwin && WornAmulet(sis) != null) return;   // she has her own on: nothing to envy
            _amuletSisterAt = Time.time;
            SayIdle(other, other == CharacterType.RedTwin ? AmuletEnvyRed : AmuletWatchBlue);
            Log.LogInfo($"[Amulet] {other} watches {ch}'s pendant");
        }

        private static bool IsAmulet(MeshPick.Hit h) { var n = (h.renderer ?? "").ToLowerInvariant(); return n.Contains("amulet"); }

        private static Color CrystalColor(Giantess g) =>
            g.dialogue != null && g.dialogue.character == CharacterType.RedTwin ? new Color(0.35f, 0.65f, 1f) : new Color(1f, 0.25f, 0.3f);

        // Charges (0-3) are earned by caressing her: head, face, ear – one each – then her enjoyment keeps filling it.
        // It shows: the crystal glows brighter with each charge, and full it leaks a little glitter.
        private static readonly Dictionary<CharacterType, int> _amuletStore = new Dictionary<CharacterType, int>();
        private static readonly Dictionary<CharacterType, float> _amuletEnjoy = new Dictionary<CharacterType, float>();
        private const int AmuletMaxStore = 3;
        private float _amuletLookAt;
        private const float AmuletEnjoySeconds = 40f;   // of caressing, per charge after the three goals
        private static int AmuletStore(CharacterType ch) => _amuletStore.TryGetValue(ch, out var n) ? n : 0;

        private void AmuletEarn(Giantess g, string why)
        {
            var ch = g?.dialogue != null ? g.dialogue.character : CharacterType.None;
            if (ch != CharacterType.RedTwin && ch != CharacterType.BlueTwin) return;
            int n = AmuletStore(ch);
            if (n >= AmuletMaxStore) return;
            _amuletStore[ch] = n + 1;
            var a = EnsureAmulet(g);
            if (a != null) { a.flash = Mathf.Max(a.flash, 0.6f); Sparkle(a, 15); }
            Log.LogInfo($"[Amulet] {ch}: +1 charge ({why}) -> {n + 1}/{AmuletMaxStore}");
        }

        /// <summary>Every frame per giantess: her enjoyment (once the three goals are done) slowly fills her crystal.</summary>
        private void AmuletEnjoy(Giantess g, bool caressing)
        {
            var ch = g?.dialogue != null ? g.dialogue.character : CharacterType.None;
            if (ch != CharacterType.RedTwin && ch != CharacterType.BlueTwin) return;
            if (AmuletStore(ch) > 0 && !_amulets.ContainsKey(g) && Time.time >= _amuletLookAt) { _amuletLookAt = Time.time + 2f; EnsureAmulet(g); }   // charged before (another scene): show it
            if (!caressing || AmuletStore(ch) >= AmuletMaxStore) return;
            if (!_moods.TryGetValue(g, out var m) || !NiceDone(m, ch, Spot.Head) || !NiceDone(m, ch, Spot.Face) || m.earStrokes < EarStrokesNeeded) return;
            float e = (_amuletEnjoy.TryGetValue(ch, out var v) ? v : 0f) + Time.deltaTime / AmuletEnjoySeconds;
            if (e >= 1f) { e = 0f; AmuletEarn(g, "enjoyment"); }
            _amuletEnjoy[ch] = e;
        }

        private Amulet EnsureAmulet(Giantess g)
        {
            if (!_amulets.TryGetValue(g, out var a) || a.r == null)
            {
                Renderer r = null;
                foreach (var x in g.GetComponentsInChildren<Renderer>(false))
                    if (x.enabled && x.name.ToLowerInvariant().Contains("amulet") && !x.name.ToLowerInvariant().Contains("string")) { r = x; break; }
                if (r == null) return null;
                if (a != null && a.light != null) Destroy(a.light.gameObject);
                a = new Amulet { r = r, mat = r.material };   // its own copy: the shared material also colours her choker
                a.colorProp = a.mat.HasProperty("_BaseColor") ? "_BaseColor" : a.mat.HasProperty("_Color") ? "_Color" : null;
                a.baseColor = a.colorProp != null ? a.mat.GetColor(a.colorProp) : Color.white;
                var go = new GameObject("HWC.AmuletLight");
                go.transform.SetParent(r.transform, false);
                a.light = go.AddComponent<Light>();
                a.light.type = LightType.Point; a.light.color = CrystalColor(g); a.light.intensity = 0f; a.light.shadows = LightShadows.None;
                a.sparks = MakeSparks(r.transform, CrystalColor(g));
                _amulets[g] = a;
            }
            return a;
        }

        /// <summary>A click on her pendant (Click handler, before the body parts).</summary>
        private void AmuletClick(Giantess g, MeshPick.Hit h)
        {
            var ch = g.dialogue != null ? g.dialogue.character : CharacterType.None;
            if (ch != CharacterType.RedTwin && ch != CharacterType.BlueTwin) return;
            var a = EnsureAmulet(g); if (a == null) return;
            MarkBusy(g);
            if (AmuletStore(ch) <= 0) { a.charge = Mathf.Max(a.charge, 0.25f); PlayGameSoundPitch(SoundType.ItemBlessGrab, 0.4f, 0.75f); Log.LogInfo($"[Amulet] {ch}: empty – caress her to fill it"); return; }
            if (Time.time < a.readyAt) { a.charge = Mathf.Max(a.charge, 0.25f); PlayGameSoundPitch(SoundType.ItemBlessGrab, 0.4f, 0.75f); Log.LogInfo($"[Amulet] {ch}: still resting ({a.readyAt - Time.time:0}s)"); return; }
            a.charge = Mathf.Min(1f, a.charge + AmuletPerClick);
            if (_debug.Value) Log.LogInfo($"[Amulet] {ch}: charge {a.charge:P0}");
            Sparkle(a, Mathf.RoundToInt(3 + 10 * a.charge));   // a little burst at each click, more as it fills
            PlayGameSoundPitch(SoundType.ItemBlessGrab, 1.6f + 1.2f * a.charge, 0.9f + 0.5f * a.charge);   // a chime rising as it fills
            if (a.charge < 0.5f || Time.time - a.talkedAt <= 120f) AmuletSister(ch, a);   // (not on top of her own line)
            if (a.charge >= 0.5f && a.charge < 1f && Time.time - a.talkedAt > 120f)
            {
                a.talkedAt = Time.time;
                SayIdle(ch, ch == CharacterType.RedTwin ? AmuletTouchRed : a.blueTalks++ == 0 ? AmuletTouchBlue : AmuletPulseBlue);
            }
            if (a.charge < 1f) return;
            AmuletFire(g, a, ch, true);
        }

        /// <summary>Full: a flash, her line, her power into your shield, and she grows. spend = uses a stored charge (a click; the bounce fills it itself).</summary>
        private void AmuletFire(Giantess g, Amulet a, CharacterType ch, bool spend)
        {
            // full: a flash, her line, and her power into your shield
            Sparkle(a, 60, 2.5f);
            PlayGameSoundPitch(SoundType.EnchantmentBuffSuccess, 1.2f, 1f);
            a.flash = 1f; a.charge = 0.6f; a.readyAt = Time.time + AmuletCooldown; if (spend) _amuletStore[ch] = AmuletStore(ch) - 1;
            var pl = PlayerDriver.LocalPlayer;
            float ratio = pl != null ? pl.GetShieldRatio : 1f;
            if (ratio < 0.999f) { a.fillUntil = Time.time + AmuletFillSeconds; PlayGameSoundPitch(SoundType.PlayerShieldHeal, 1f, 1f); _shieldFillAt = Time.time; _shieldFillColor = CrystalColor(g); }
            // the game's own magic glow (as when mana reaches her / she grows) runs over her whole body
            a.pulseAt = Time.time;   // in the crystal's colour (UpdateAmulets, over the game's own fresnel)
            // first the glow over her body, then (your shield not full) her power for you
            if (spend) SayIdle(ch, ch == CharacterType.RedTwin ? AmuletGlowRed : AmuletGlowBlue);
            if (spend && ratio < 0.999f) SayIdle(ch, ch == CharacterType.RedTwin ? AmuletRed : ratio < 0.5f ? AmuletBlueLow : AmuletBlue, queue: true);
            try
            {
                var em = g.expressionManager;
                em.eyeOverride.SetEvent(ch == CharacterType.RedTwin ? "smug eyes" : "happy eyes");
                em.mouthOverride.SetEvent("smile mouth");
                if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();   // (no mood yet: one that clears the face again)
                m.showing = true; m.clearAt = Time.time + 3f;
            }
            catch { }
            AmuletGrowth(g);
            Found("pendant"); Log.LogInfo($"[Amulet] {ch}: activated – shield {ratio:P0}{(ratio < 0.999f ? " -> filling" : " (already full)")}");
        }

        /// <summary>Bouncing on her chest fills her pendant: it glows brighter with each landing (0..1).</summary>
        private void AmuletBounceCharge(Giantess g, float k)
        {
            var a = EnsureAmulet(g); if (a == null) return;
            a.charge = Mathf.Max(a.charge, Mathf.Clamp01(k));
            Sparkle(a, Mathf.RoundToInt(3 + 10 * a.charge));
            PlayGameSoundPitch(SoundType.ItemBlessGrab, 1.6f + 1.2f * a.charge, 0.6f + 0.4f * a.charge);
        }

        private void AmuletBounceFire(Giantess g)
        {
            var a = EnsureAmulet(g);
            if (a == null) { AmuletGrowth(g); return; }
            AmuletFire(g, a, g.dialogue != null ? g.dialogue.character : CharacterType.RedTwin, false);
        }

        private static Texture2D _sparkTex;

        /// <summary>Tiny glittering points around the crystal, in its colour.</summary>
        private ParticleSystem MakeSparks(Transform at, Color c)
        {
            try
            {
                if (_sparkTex == null)
                {
                    const int n = 32;
                    _sparkTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                    for (int y = 0; y < n; y++)
                        for (int x = 0; x < n; x++)
                        {
                            float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                            float d = Mathf.Sqrt(dx * dx + dy * dy);
                            float cross = Mathf.Max(0f, 1f - Mathf.Abs(dx) * 8f) * Mathf.Max(0f, 1f - Mathf.Abs(dy)) + Mathf.Max(0f, 1f - Mathf.Abs(dy) * 8f) * Mathf.Max(0f, 1f - Mathf.Abs(dx));
                            float a = Mathf.Clamp01(Mathf.Pow(Mathf.Max(0f, 1f - d), 3f) + 0.6f * cross);   // a soft dot with a little star cross
                            _sparkTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                        }
                    _sparkTex.Apply();
                }
                Shader sh = Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default");
                if (sh == null) return null;
                var go = new GameObject("HWC.AmuletSparks");
                go.transform.SetParent(at, false);
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.loop = true; main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
                main.startSpeed = 0f;
                main.startColor = new ParticleSystem.MinMaxGradient(Color.Lerp(c, Color.white, 0.5f), c);
                main.maxParticles = 200;
                var em = ps.emission; em.enabled = true; em.rateOverTime = 0f;
                var shape = ps.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Sphere;
                var col = ps.colorOverLifetime; col.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                             new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
                col.color = grad;
                var size = ps.sizeOverLifetime; size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0f)));
                var r = go.GetComponent<ParticleSystemRenderer>();
                var mat = new Material(sh) { mainTexture = _sparkTex };
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", _sparkTex);
                r.material = mat;
                r.renderMode = ParticleSystemRenderMode.Billboard;
                ps.Play();
                return ps;
            }
            catch (System.Exception e) { Log.LogWarning("[Amulet] sparks: " + e.Message); return null; }
        }

        /// <summary>A burst of glitter, sized to the crystal; drift outward a little (more for the activation).</summary>
        private static void Sparkle(Amulet a, int count, float spread = 1f)
        {
            if (a.sparks == null || a.r == null) return;
            float s = a.r.bounds.extents.magnitude;
            var main = a.sparks.main;
            main.startSize = new ParticleSystem.MinMaxCurve(s * 0.25f, s * 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(s * 0.5f * spread, s * 2f * spread);
            var shape = a.sparks.shape; shape.radius = s * 0.8f;
            a.sparks.transform.position = a.r.bounds.center;
            a.sparks.Emit(count);
        }

        /// <summary>Every frame: glow, flash, the shield filling, fading when you stop.</summary>
        private void UpdateAmulets()
        {
            List<Giantess> gone = null;
            foreach (var kv in _amulets)
            {
                var g = kv.Key; var a = kv.Value;
                if (g == null || a.r == null) { (gone ?? (gone = new List<Giantess>())).Add(g); if (a.light != null) Destroy(a.light.gameObject); if (a.sparks != null) Destroy(a.sparks.gameObject); continue; }
                a.charge = Mathf.MoveTowards(a.charge, 0f, Time.deltaTime * AmuletFade);
                a.flash = Mathf.MoveTowards(a.flash, 0f, Time.deltaTime * 1.2f);
                bool on = a.r.enabled && a.r.gameObject.activeInHierarchy && InLobbyNow;   // taken off in the outfit menu: dark
                int store = g.dialogue != null ? AmuletStore(g.dialogue.character) : 0;
                float glow = on ? Mathf.Clamp01(Mathf.Max(a.charge, 0.12f * store) + a.flash) : 0f;   // charged: a steady glow, brighter per charge
                var c = CrystalColor(g);
                if (a.colorProp != null) a.mat.SetColor(a.colorProp, Color.Lerp(a.baseColor, c * (1f + 1.5f * glow), glow));
                if (a.sparks != null)
                {
                    a.sparks.transform.position = a.r.bounds.center;
                    var emn = a.sparks.emission;
                    emn.rateOverTime = on ? 40f * a.charge * a.charge + (store >= AmuletMaxStore ? 5f : 0f) : 0f;   // glitter while you click; full: a little leaks out
                }
                if (a.light != null)
                {
                    var b = a.r.bounds;
                    a.light.transform.position = b.center;
                    a.light.range = Mathf.Max(0.05f, b.extents.magnitude * (3f + 6f * a.flash));   // kept off her face
                    a.light.intensity = glow * 2f + a.flash * 6f;
                    a.light.enabled = glow > 0.001f;
                }
                // the magic glow over her body: the game's mana-orb fresnel (its timing curve and strength), our colour –
                // written after its own Update (it writes the shared materials every frame; when we stop, it takes over again)
                var fa = g.fresnelAnimation;
                if (fa != null && fa.materials != null && Time.time - a.pulseAt < 4f)
                {
                    float v = fa.manaOrbAnimationCurve != null ? fa.manaOrbAnimationCurve.Evaluate(Time.time - a.pulseAt) : Mathf.Clamp01(1f - (Time.time - a.pulseAt) / 1.5f);
                    float power = Mathf.Lerp(10f, fa.manaOrbPower, v);
                    Color col = Color.Lerp(Color.black, c * 1.6f, v);
                    foreach (var mat in fa.materials)
                        if (mat != null) { mat.SetFloat("_GrowthFresnelPower", power); mat.SetColor("_GrowthFresnelColor", col); }
                }
                if (Time.time < a.fillUntil)
                {
                    var pl = PlayerDriver.LocalPlayer;
                    if (pl != null) try { pl.HealPlayer(pl.shield.maxCharge.GetModifiedValue * Time.deltaTime / AmuletFillSeconds); } catch { }
                }
            }
            if (gone != null) foreach (var g in gone) _amulets.Remove(g);
        }

        // no shield bar in the lobby: you see it fill as a glow of her crystal's colour rising round the edges of your view
        private float _shieldFillAt = -99f, _shieldFillW;
        private Color _shieldFillColor;
        private void DrawShieldFill()
        {
            if (Event.current.type != EventType.Repaint) return;
            float e = Time.time - _shieldFillAt;
            float want = e >= 0f && e < AmuletFillSeconds ? 1f : 0f;
            _shieldFillW = Mathf.MoveTowards(_shieldFillW, want, Time.deltaTime * (want > _shieldFillW ? 2.5f : 0.9f));
            if (_shieldFillW <= 0f) return;
            float k = Mathf.SmoothStep(0f, 1f, _shieldFillW) * (0.75f + 0.25f * Mathf.Sin(Time.time * 5f));   // a soft pulse as it pours in
            _softVignette ??= MakeSoftVignette();
            var old = GUI.color;
            var c = _shieldFillColor; c.a = 0.55f * k;
            GUI.color = c;
            ODraw(new Rect(0, 0, Screen.width, Screen.height), _softVignette, ScaleMode.StretchToFill);
            GUI.color = old;
        }
    }
}
