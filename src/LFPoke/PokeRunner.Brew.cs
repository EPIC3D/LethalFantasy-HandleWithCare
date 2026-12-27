using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// A bottle poured into one of the open water barrels (PokeRunner.Barrel.cs): the water takes the colour of what runs out of it, and bubbles like a cauldron. You carry it to Akipo as you would the plain one;
    /// what it does to her: PokeRunner.BigPotion.cs. It stays in the barrel until she drinks it or the lobby is left.
    /// </summary>
    public partial class PokeRunner
    {
        private sealed class Brew { public GameObject thing, root; public Potion kind, more; public int much = 1, moreMuch; public Material water, foam; public Transform[] bubbles; public ParticleSystem steam; public AudioSource sound; public float since, steamAt; public Color tint; public bool shown = true; public Color from = new Color(0.38f, 0.49f, 0.57f); }   // from: the colour before it (water)
        private readonly List<Brew> _brews = new List<Brew>(); private Transform _brAim; private float _brAimAt; private bool _brBusy; private System.Action _dBrew; private AudioClip _brBoil;
        private const float BrewPour = 1.5f;

        private Brew BrewOf(GameObject thing) { if (thing != null) foreach (var b in _brews) if (b.thing == thing) return b; return null; }
        /// <summary>The one pair that becomes something else altogether: ticklish and restless, her sole itches (PokeRunner.Tag.cs).</summary>
        private static bool BrewMixes(Potion a, Potion b) => a == Potion.Tickle && b == Potion.Brisk || a == Potion.Brisk && b == Potion.Tickle;
        /// <summary>Does this one go in as well? Any second kind does, not a third; the itching mix takes nothing more; growing and shrinking undo each other (BrewUndo).</summary>
        private static bool BrewTakes(Brew b, Potion k) => b.kind != Potion.Itch && b.much + b.moreMuch < BrewMost && (k == b.kind ? k != Potion.Shrink || b.much < 2 : k == b.more || b.more == Potion.None) || SizeOpposite(b.kind, k);
        private const int BrewMost = 3;   // bottles to a barrel
        /// <summary>One more bottle in it: the same again is stronger, another one goes beside it.</summary>
        private static void BrewAdd(Brew b, Potion k)
        {
            if (k == b.kind) b.much++; else if (k == b.more) b.moreMuch++;
            else if (BrewMixes(b.kind, k)) { b.kind = Potion.Itch; b.much = 1; }
            else if (BrewRank(b.kind) > BrewRank(k)) { b.more = k; b.moreMuch = 1; } else { b.more = b.kind; b.moreMuch = b.much; b.kind = k; b.much = 1; }
        }
        /// <summary>Growing and shrinking undo each other, bottle by bottle. Nothing left: plain water again.</summary>
        private void BrewUndo(Brew b)
        {
            if (b.much > 1) b.much--; else if (b.more != Potion.None) { b.kind = b.more; b.much = b.moreMuch; b.more = Potion.None; b.moreMuch = 0; } else { BrewGone(b.thing); Log.LogInfo("[Brew] growing and shrinking: plain water again"); return; }
            b.since = Time.time; b.from = b.tint; Log.LogInfo($"[Brew] growing and shrinking undo each other; left: {b.much} x {b.kind}{(b.more != Potion.None ? $" and {b.moreMuch} x {b.more}" : "")}");
        }
        // how many bottles of it are at work in her (what she drinks or gets poured over her is one: KnTaken)
        private readonly int[] _much = new int[1 + (int)Potion.Itch];
        private int Much(Potion k) => Mathf.Max(1, _much[(int)k]);
        private Potion BrewIn(GameObject thing) { var b = BrewOf(thing); return b != null ? b.kind : Potion.None; }

        /// <summary>From BarrelTick, a bottle in your hand. True: E pours it into the barrel you look at.</summary>
        private bool BrewTick(PlayerDriver pl, Camera cam, bool may)
        {
            if (Time.time >= _brAimAt)
            {
                _brAimAt = Time.time + 0.1f; _brAim = null;
                if (may && !_brBusy && !_baCarry && _baRun == null && _cuMine != null && !TinyInArms && !_youSmall && PotionIn(_cuMine.name) != Potion.None) { var t = BarrelAimed(cam, StoneReach(pl) + 0.4f); if (t != null && (BrewOf(t.gameObject) == null || BrewTakes(BrewOf(t.gameObject), PotionIn(_cuMine.name)))) _brAim = t; }
            }
            if (_brAim == null || _cuMine == null) { _brAim = null; return false; }
            if (!may || !EDown() || CupTyping()) return true;
            _cuUsed = Time.frameCount; var at = _brAim; _brAim = null; _brAimAt = 0f; StartCoroutine(BrewRun(at, cam)); return true;
        }

        /// <summary>The bottle over the rim, it runs out, and the water changes. (The bottle itself is back where it stood.)</summary>
        private IEnumerator BrewRun(Transform barrel, Camera cam)
        {
            string name = _cuMine.name; var kind = PotionIn(name); var tint = PourTint(_cuMine); tint.a = 1f; Vector3 size = _cuMine.size, mid = _cuMine.mid; var look = BarrelLook(barrel.gameObject); if (look == null) yield break;
            _brBusy = true; var bottle = Instantiate(_cuMine.copy); bottle.name = "HWC.BrewBottle"; bottle.transform.SetPositionAndRotation(_cuMine.copy.transform.position, _cuMine.copy.transform.rotation); bottle.transform.localScale = size; bottle.SetActive(true); CupBack(ref _cuMine, null);
            BarrelCut(look.sharedMesh); Found("brew"); Log.LogInfo($"[Brew] {name} into {barrel.name}: {kind}"); if (_popClip == null) _popClip = MakePop(); BrewSound(_popClip, 0.5f);
            var on = look.transform; Vector3 from = bottle.transform.position, level = on.TransformPoint(_baWet != null ? _baWetAt : look.sharedMesh.bounds.center), to = Flat(level - (cam != null ? cam.transform.position : from)).normalized; if (to == Vector3.zero) to = Vector3.forward;
            Vector3 mouth = level + Vector3.up * 0.42f - to * 0.08f; Quaternion was = bottle.transform.rotation, tip = Quaternion.AngleAxis(112f, Vector3.Cross(Vector3.up, to)) * Quaternion.LookRotation(to); Vector3 top = Vector3.Scale(mid * 2f, size);
            GameObject stream = null; Material mat = null; Brew brew = null; bool undone = false;
            for (float t = 0f; t < BrewPour + 0.3f && bottle != null && barrel != null && barrel.gameObject.activeInHierarchy && InLobbyNow; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 0.4f), gone = Mathf.SmoothStep(0f, 1f, (t - BrewPour) / 0.3f); bottle.transform.SetPositionAndRotation(Vector3.Lerp(from, mouth - tip * top, k), Quaternion.Slerp(was, tip, k)); bottle.transform.localScale = size * (1f - gone);
                bool runs = t > 0.4f && t < BrewPour;
                if (runs && stream == null)
                {
                    stream = GameObject.CreatePrimitive(PrimitiveType.Cylinder); stream.name = "HWC.BrewStream"; Destroy(stream.GetComponent<Collider>()); var sr = stream.GetComponent<Renderer>(); sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mat = new Material(Shader.Find("Sprites/Default")) { color = new Color(tint.r, tint.g, tint.b, 0.8f) }; sr.sharedMaterial = mat;
                    float len = mouth.y - level.y, wide = 0.012f; stream.transform.position = mouth - Vector3.up * len * 0.5f; stream.transform.rotation = Quaternion.identity; stream.transform.localScale = new Vector3(wide, len * 0.5f, wide);
                }
                if (stream != null) stream.SetActive(runs);
                if (brew == null && !undone && t > 0.6f) { brew = BrewOf(barrel.gameObject); if (brew != null && SizeOpposite(brew.kind, kind)) { undone = true; BrewUndo(brew); brew = null; } else if (brew == null) brew = BrewMake(barrel.gameObject, look, kind, tint); else { bool same = kind == brew.kind || kind == brew.more; BrewAdd(brew, kind); brew.from = brew.tint; brew.tint = same ? Color.Lerp(brew.tint, new Color(tint.r * 0.6f, tint.g * 0.6f, tint.b * 0.6f, 1f), 0.5f) : Color.Lerp(brew.tint, tint, 0.5f);   // (the same again: deeper)
                    brew.since = Time.time; brew.foam.SetColor("_BaseColor", Color.Lerp(brew.tint, Color.white, 0.4f)); Log.LogInfo($"[Brew] in one barrel: {brew.much} x {brew.kind}{(brew.more != Potion.None ? $" and {brew.moreMuch} x {brew.more}" : "")}"); } BarrelSlosh(0.6f, 0f); }
                yield return null;
            }
            if (stream != null) Destroy(stream); if (mat != null) Destroy(mat); if (bottle != null) Destroy(bottle); _brBusy = false;
        }

        private void BrewSound(AudioClip c, float loud) { if (_touchAudio == null) { _touchAudio = gameObject.AddComponent<AudioSource>(); _touchAudio.playOnAwake = false; _touchAudio.spatialBlend = 0f; } if (c != null) _touchAudio.PlayOneShot(c, loud * _touchVolume.Value); }

        private Brew BrewMake(GameObject thing, MeshFilter look, Potion kind, Color tint)
        {
            var b = new Brew { thing = thing, kind = kind, tint = tint, since = Time.time, root = new GameObject("HWC.Brew") }; var like = look.GetComponent<MeshRenderer>().sharedMaterial;
            Material Plain(Color c) { var m = new Material(like); if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", Texture2D.whiteTexture); if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c); return m; }   // (the barrel's own material without its picture: lit like everything here)
            b.water = Plain(Color.clear); b.foam = Plain(Color.Lerp(tint, Color.white, 0.4f));
            GameObject Part(Mesh mesh, Material m, string name) { var o = new GameObject(name); o.transform.SetParent(b.root.transform, false); o.AddComponent<MeshFilter>().sharedMesh = mesh; var r = o.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; return o; }
            if (_baWet != null) Part(_baWet, b.water, "water").transform.localPosition = _baWetAt + Vector3.up * 0.006f;
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere); var round = ball.GetComponent<MeshFilter>().sharedMesh; Destroy(ball);
            b.bubbles = new Transform[11]; for (int i = 0; i < b.bubbles.Length; i++) { b.bubbles[i] = Part(round, b.foam, "bubble").transform; b.bubbles[i].localScale = Vector3.zero; }
            b.steam = MakeSparks(null, tint); if (b.steam != null) { b.steam.name = "HWC.BrewSteam"; var m = b.steam.main; m.maxParticles = 60; }
            if (_brBoil == null) _brBoil = MakeBoil(); b.sound = b.root.AddComponent<AudioSource>(); b.sound.clip = _brBoil; b.sound.loop = true; b.sound.spatialBlend = 1f; b.sound.dopplerLevel = 0f; b.sound.minDistance = 1f; b.sound.maxDistance = 9f; b.sound.rolloffMode = AudioRolloffMode.Linear; b.sound.volume = 0f; b.sound.time = Random.Range(0f, 1.5f);
            var mine = PlayerDriver.LocalPlayer != null ? PlayerDriver.LocalPlayer.cameraAudioSFX : null; if (mine != null && mine.audioSource != null) b.sound.outputAudioMixerGroup = mine.audioSource.outputAudioMixerGroup;
            b.sound.Play(); _brews.Add(b); return b;
        }

        /// <summary>Right before rendering: the coloured water and its bubbles, in the barrel wherever that is just now.</summary>
        private void BrewPlace()
        {
            for (int n = _brews.Count - 1; n >= 0; n--)
            {
                var b = _brews[n]; if (b.thing == null || b.root == null) { BrewKill(b); _brews.RemoveAt(n); continue; }
                bool carried = _baThing == b.thing && _baCopy != null; var look = carried ? null : BarrelLook(b.thing); var at = carried ? _baCopy.transform : look != null ? look.transform : null; bool on = b.shown && at != null && (carried || b.thing.activeInHierarchy);
                if (b.root.activeSelf != on) { b.root.SetActive(on); if (on && b.sound != null) b.sound.Play(); } if (!on) continue;
                var r = b.root.transform; r.SetPositionAndRotation(at.position, at.rotation); r.localScale = at.lossyScale; float t = Time.time, age = t - b.since, k = Mathf.SmoothStep(0f, 1f, age / 1.2f), wild = 1f + 0.6f * (b.much + b.moreMuch - 1) + 1.5f * Mathf.Exp(-age / 2.5f);   // (livelier just after it went in)
                bool all = b.kind == Potion.Rainbow || b.more == Potion.Rainbow; Color c = all ? Color.HSVToRGB(Mathf.Repeat(t * 0.12f, 1f), 0.75f, 0.95f) : b.tint; b.water.SetColor("_BaseColor", Color.Lerp(b.from, c, k)); if (all) b.foam.SetColor("_BaseColor", Color.Lerp(c, Color.white, 0.4f));
                if (b.sound != null) b.sound.volume = 0.4f * k * _touchVolume.Value;
                for (int i = 0; i < b.bubbles.Length; i++)
                {   // each swells up out of the water, stands a moment, and is gone; then another one elsewhere
                    float beat = t * (0.55f + 0.07f * i) + i * 0.37f; int turn = Mathf.FloorToInt(beat); float p = beat - turn, h1 = Mathf.Repeat(Mathf.Sin(turn * 12.99f + i * 78.23f) * 43758.55f, 1f), h2 = Mathf.Repeat(Mathf.Sin(turn * 39.35f + i * 11.14f) * 24634.63f, 1f), h3 = Mathf.Repeat(h1 * 7.3f + h2 * 3.1f, 1f);
                    float big = Mathf.Lerp(0.02f, 0.055f, h3 * h3) * Mathf.Min(1.4f, 0.8f + 0.25f * wild), grow = p < 0.8f ? Mathf.SmoothStep(0f, 1f, p / 0.8f) : p < 0.88f ? 1f + 1.8f * (p - 0.8f) : 0f, far = 0.27f * Mathf.Sqrt(h1), a = h2 * Mathf.PI * 2f;
                    b.bubbles[i].localPosition = _baWetAt + new Vector3(Mathf.Cos(a) * far, 0.006f + big * (0.7f * grow - 0.45f), Mathf.Sin(a) * far); b.bubbles[i].localScale = Vector3.one * (2f * big * grow * k);
                }
                if (b.steam != null && t > b.steamAt)
                {
                    b.steamAt = t + Random.Range(0.12f, 0.3f) / wild; Vector2 o = Random.insideUnitCircle * 0.24f; Color g = Color.Lerp(c, Color.white, 0.25f); g.a = 0.75f;
                    b.steam.Emit(new ParticleSystem.EmitParams { position = at.TransformPoint(_baWetAt + new Vector3(o.x, 0.03f, o.y)), velocity = Vector3.up * Random.Range(0.12f, 0.3f), startSize = Random.Range(0.025f, 0.055f), startLifetime = Random.Range(0.7f, 1.3f), startColor = g }, 1);
                }
            }
        }

        private static void BrewKill(Brew b) { if (b.root != null) Destroy(b.root); if (b.water != null) Destroy(b.water); if (b.foam != null) Destroy(b.foam); if (b.steam != null) Destroy(b.steam.gameObject, 1.5f); }
        private void BrewGone(GameObject thing, bool hide = false) { var b = BrewOf(thing); if (b == null) return; if (hide) { b.shown = false; return; } BrewKill(b); _brews.Remove(b); }
        private void BrewForget() { foreach (var b in _brews) BrewKill(b); _brews.Clear(); _dpAim = null; _dpBig = _blCarry = Potion.None; _brAim = null; _brBusy = false; }

        /// <summary>Built-in, a loop: a slow boil, big soft bubbles and small quick ones.</summary>
        private static AudioClip MakeBoil()
        {
            const int rate = 44100; const float len = 3.2f; int n = (int)(rate * len); var d = new float[n]; var rnd = new System.Random(23); float peak = 0f;
            for (int b = 0; b < 46; b++)
            {
                bool deep = b % 3 == 0; float hz = deep ? 110f + 90f * (float)rnd.NextDouble() : 260f + 420f * (float)rnd.NextDouble(), loud = deep ? 0.7f : 0.15f + 0.3f * (float)rnd.NextDouble(), last = deep ? 0.16f : 0.07f; int from = rnd.Next(n); double ph = 0;
                for (int i = 0; i < last * rate; i++) { float t = (float)i / rate, k = t / last; ph += 2 * System.Math.PI * hz * (1f + 1.1f * k * k) / rate; d[(from + i) % n] += (float)System.Math.Sin(ph) * loud * Mathf.Sin(Mathf.PI * Mathf.Sqrt(k)) * (1f - 0.5f * k); }   // (over the end: it goes on at the start)
            }
            for (int i = 0; i < n; i++) peak = Mathf.Max(peak, Mathf.Abs(d[i])); for (int i = 0; i < n; i++) d[i] *= 0.7f / peak;
            var c = AudioClip.Create("HWC.Boil", n, 1, rate, false); c.SetData(d, 0); return c;
        }
    }
}
