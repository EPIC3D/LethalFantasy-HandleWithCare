using System.Collections;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo in your arms or on your palm, and a barrel with a bottle in it (PokeRunner.Brew.cs): you drop her in. A splash, she bathes in it, up to her hips; with the growing one she grows in it to her usual small size, and a little more bursts it. It works as poured over her does:
    /// the growing one twice her size, from the palm size all the way up. If a second bottle went in with the growing one, that one works too (first, or on big Akipo if she shoots up to that).
    /// </summary>
    public partial class PokeRunner
    {
        private const float DipIn = 0.6f, DipStay = 3f, DipGrows = 5f, DipBursts = 1.12f;   // (bursts: at this much of her small size)
        private AudioClip _dpSplash;
        private Transform _dpAim; private float _dpAimAt; private Potion _dpThen, _dpBig; private int _dpStages;   // what works after the first; what works on her once she is big

        /// <summary>From BarrelTick. True: E drops her into the barrel you look at.</summary>
        private bool DipTick(PlayerDriver pl, Camera cam, bool may)
        {
            if (Time.time >= _dpAimAt)
            {
                _dpAimAt = Time.time + 0.1f; _dpAim = null;
                if (may && TinyInArms && TinyHeld != null && !_tinyBusy && !_tinyEnd && !_pourBig && !_pnOn && !_brBusy && !_baCarry && _baRun == null && _pgAt < 0f && !(_twAt > 0f) && _psAt < 0f && _poKind == Potion.None && _dpThen == Potion.None && !_youSmall && (_szMul == 1f || Pocket))
                { var t = BarrelAimed(cam, StoneReach(pl) + 0.6f); var b = t != null ? BrewOf(t.gameObject) : null; if (b != null && b.kind != Potion.Itch) _dpAim = t; }
            }
            if (_dpAim == null || !TinyInArms) { _dpAim = null; return false; }
            if (!may || !EDown() || CupTyping()) return true;
            var at = _dpAim; _dpAim = null; var look = BarrelLook(at.gameObject); var brew = BrewOf(at.gameObject); if (look == null || brew == null) return true;
            _cuUsed = Time.frameCount; var g = TinyHeld; if (Dozes) DozeEnd("into the barrel"); Vector3 f = Flat(cam.transform.forward).normalized; if (f == Vector3.zero) f = Vector3.forward; Vector3 from = cam.transform.position + f * 0.45f - Vector3.up * (Pocket ? 0.2f : 0.9f);
            TinyDrop(); TinyLifeEnd(); _rpWantAt = _tlKissAt = -1f; _tmArrived = false; _tinyBusy = _shrinking = true; _tinyRun = StartCoroutine(DipRun(g, at, look, brew, from, f)); return true;
        }

        // ---- in the barrel the game may not put her feet on the ground: this high instead (NaN: not in one)
        private float _dpY = float.NaN; private System.Action _dDip;
        /// <summary>From TinyStand, right after the game has set her height.</summary>
        private static bool DipHeight(Giantess g)
        {
            var me = Instance; if (me == null || float.IsNaN(me._dpY)) return false;
            Vector3 p = g.transform.position; p.y = me._dpY - ((Vector3)TnYOff.Invoke(g, null)).y; g.transform.position = p; TnYTo(g) = p.y; TnYVel(g) = 0f; return true;
        }
        /// <summary>Right before rendering: her hips where they belong over her soles, whatever her foot IK made of it.</summary>
        private void DipPlace()
        {
            var g = TinyG; if (g == null || g.animator == null) return; var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips); if (hips == null) return;
            float off = _dpY + (_tsHip > 0f ? _tsHip : 0.88f) * g.scale * TinyUnits / TinyMetres - hips.position.y; if (Mathf.Abs(off) > 0.01f * g.scale * TinyUnits) g.transform.position += Vector3.up * off;
        }

        private IEnumerator DipRun(Giantess g, Transform barrel, MeshFilter look, Brew brew, Vector3 from, Vector3 dir)
        {
            Potion kind = brew.kind, more = brew.more; int much = brew.much, moreMuch = brew.moreMuch; bool small = Pocket, crumb = _szMul < 0.5f * (SizePocket + SizeCrumb), done = false; Color tint = kind == Potion.Rainbow || more == Potion.Rainbow ? Color.HSVToRGB(Random.value, 0.7f, 1f) : brew.tint; tint.a = 1f;
            Found("dip"); Log.LogInfo($"[Dip] she goes into {barrel.name}: {much} x {kind}{(more != Potion.None ? $" and {moreMuch} x {more}" : "")}, size {_szMul:0.00}");
            try
            {
                var on = look.transform; var mesh = look.sharedMesh; var mats = look.GetComponent<MeshRenderer>().sharedMaterials; Vector3 size = on.lossyScale, mid = on.TransformPoint(mesh.bounds.center); Quaternion turn = on.rotation; BarrelCut(mesh);
                Vector3 level = on.TransformPoint(_baWet != null ? _baWetAt : mesh.bounds.center); float high = mesh.bounds.size.y * Mathf.Abs(size.y), ground = mid.y - high * 0.5f, rim = mid.y + high * 0.5f + 0.1f;
                Quaternion face = Quaternion.LookRotation(-dir); float scale = g.scale, one = TinyMetres / TinyUnits;
                float Sole(float s) => Mathf.Max(ground + 0.05f, level.y - 0.45f * s * TinyUnits);   // (she floats, up to her hips in it; big enough she stands on the bottom)
                void Put(float s, float y, Vector3 at) { _dpY = y; at.y = y; TinySize(g, s, at, face); }
                FoursLimbs(g, true); _dpY = from.y; TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, 3f);
                for (float t = 0f; t < DipIn && g != null; t += Time.deltaTime)
                {   // over the rim, and down
                    float k = t / DipIn, foot = Sole(scale); Vector3 p = Vector3.Lerp(from, mid, Mathf.SmoothStep(0f, 1f, k / 0.6f)); float down = Mathf.Clamp01((k - 0.55f) / 0.45f); Put(scale, k < 0.55f ? Mathf.Lerp(from.y, rim, Mathf.SmoothStep(0f, 1f, k / 0.55f)) : Mathf.Lerp(rim, foot, down * down), p); yield return null;
                }
                if (g == null) yield break;
                BarrelSlosh(1f, 0f); BrewSound(_dpSplash ??= MakeSplash(), small ? 0.6f : 1f); Sig("Jolt", 0.35f); DipSplash(level, tint, 60, small ? 0.6f : 1f); StartCoroutine(PotionChime(g)); SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_BLESSING_GENERIC_1", DialogueExpression.Shocked), true);   // Oh my goodness, I can feel the rush of magic flowing through me
                Log.LogInfo($"[Dip] in it: water {level.y - ground:0.00} up, her soles {Sole(scale) - ground:0.00}, barrel {high:0.00} high");
                float next = 0.7f; bool glad = false;
                for (float t = 0f; t < DipStay && g != null; t += Time.deltaTime)
                {   // she bathes in it, it boils up round her
                    if (!glad && t > 1f) { glad = true; TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthA, 3f); try { g.fresnelAnimation?.ApplyGrowthSmallBurst(); } catch { } }
                    if (t > next) { next += 0.6f; DipSplash(level, tint, 10, 0.4f); if (Random.value < 0.4f) BarrelSlosh(0.5f, 0f); }
                    Put(scale, Sole(scale) + (small ? 0.012f : 0.005f) * Mathf.Sin(t * 5f), mid); yield return null;
                }
                if (kind == Potion.Grow)
                {   // ---- up to her usual small size the barrel holds; a little more, and it doesn't
                    float full = one * DipBursts, len = small ? DipGrows : 1.6f, creak = 0f, pass = 0f; Log.LogInfo("[Dip] she grows in it"); TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, len + 1f); try { g.sfxManager?.PlayGrowthStart(); g.fresnelAnimation?.ApplyGrowthSmallBurst(); } catch { }
                    for (float t = 0f; t < len && g != null; t += Time.deltaTime)
                    {
                        float k = t / len, s = scale * Mathf.Pow(full / scale, Mathf.SmoothStep(0f, 1f, k)), tight = Mathf.Clamp01(s / one); if (Time.time > pass) { pass = Time.time + 0.3f; TinyPass(g, true); }
                        if (t > creak) { creak = t + Mathf.Lerp(0.6f, 0.2f, k); BarrelKnock(Mathf.Lerp(0.15f, 0.8f, tight * k)); DipSplash(level, tint, 14, 0.4f + 0.7f * tight); if (Random.value < 0.5f) BarrelSlosh(0.7f, 0f); }
                        Put(s, Sole(s), mid + face * Vector3.right * (0.012f * tight * k * Mathf.Sin(t * 40f))); yield return null;
                    }
                    if (g != null) { scale = full; _szMul = 1f; }
                }
                if (g == null) yield break;

                // ---- too much for the barrel
                if (barrel != null && barrel.gameObject.activeInHierarchy) { BrewGone(barrel.gameObject); _baMid = mesh.bounds.center; if (_baParts.Count > 0) StartCoroutine(BarrelFall(mats, mid, turn, size, ground)); barrel.gameObject.SetActive(false); }
                BarrelDust(mid); BarrelGame(SoundType.BuildingWoodDestruction, 0.8f); Sig("Jolt", 0.5f); DipSplash(level, tint, 80, 1.3f); BarrelSlosh(0.9f, 0f); try { g.sfxManager?.PlayGrowthImpactSmall(); } catch { }
                float y0 = _dpY, fall = Mathf.Clamp(Mathf.Sqrt(Mathf.Max(0f, y0 - ground) / 4.9f), 0.02f, 0.5f);
                for (float t = 0f; t < fall && g != null; t += Time.deltaTime) { Put(scale, Mathf.Lerp(y0, ground, t * t / (fall * fall)), mid); yield return null; }   // (down with the water)
                if (g == null) yield break;
                _dpY = float.NaN; FoursLimbs(g, false); TinySize(g, scale, BarrelGround(new Vector3(mid.x, ground + 0.1f, mid.z)), face); done = true;
            }
            finally { _dpY = float.NaN; _tinyBusy = _shrinking = false; }
            if (!done || g == null) yield break;
            _tsAt = Time.time + 1.5f; TinyPassSoon(); DipWorks(g, kind, much, more, moreMuch, small, crumb);
        }

        private void DipWorks(Giantess g, Potion kind, int much, Potion more, int moreMuch, bool small, bool crumb)
        {
            float now = Time.time; _knSelf = false; if (kind == Potion.Love || kind == Potion.Surprise || more == Potion.Love) _knLoveHers = false; _dpThen = _dpBig = Potion.None;
            if (kind == Potion.Grow) { KnTaken(kind); if (more != Potion.None) more = MixTaken(more, kind); } else { kind = PotionTaken(kind); if (more != Potion.None) more = MixTaken(more, kind); }
            _much[(int)kind] = much; if (more != Potion.None) _much[(int)more] = moreMuch;
            if (kind == Potion.Grow && (small || much > 1))
            {   // far too much for one so small: up to her own size, and on (as poured over her); not on your palm: from two bottles on
                _dpStages = Mathf.Min(CrumbStages, (small ? RushStages : 2) + much - 1); _pgCrumb = crumb; _dpBig = more; _pourBig = _tinyEnd = true; Log.LogInfo("[Dip] far too much for one so small"); return;
            }
            if (kind == Potion.Grow)
            {   // straight on to twice her size, and the other one after it; no room here: her size again, and it waits
                if (TinyRoom(g, g.GetPosition(), HipUnit(g) * SizeTall / DipBursts, out _, out string what) == 0)
                {
                    if (more != Potion.None) { _poKind = more; _poStrong = true; _poAt = now + 3f; _poGiveUp = now + 180f; _poNoRoom = false; }
                    _tinyBusy = _shrinking = true; _tinyRun = StartCoroutine(TinyResize(g, SizeTall)); return;
                }
                Log.LogInfo("[Dip] no room to grow on: " + what); TinySize(g, TinyMetres / TinyUnits, g.GetPosition(), g.GetRotation());
            }
            TinyStance(g); Potion first = more != Potion.None ? more : kind; if (first != kind) _dpThen = kind;
            _poKind = first; _poStrong = first != Potion.Grow; _poAt = now + 0.3f; _poGiveUp = now + 180f; _poNoRoom = false;
        }

        /// <summary>Update, from PotionTick: the first one works, now the growing (or the sneeze).</summary>
        private void DipThen()
        {
            if (_dpThen == Potion.None || _poKind != Potion.None) return; _poKind = _dpThen; _dpThen = Potion.None; _poStrong = (_poKind == Potion.Sneeze || _poKind == Potion.Shrink) && Much(_poKind) > 1; _poAt = Time.time + 1f; _poGiveUp = Time.time + 180f; _poNoRoom = false;
        }

        /// <summary>She is out of her small size (from TinyOver); grown: by the barrel. The other bottle works on all of her then.</summary>
        private void DipGrown(Giantess g, bool grown)
        {
            var k = _dpBig; _dpBig = Potion.None; if (k == Potion.None || !grown || g == null) return; _bdG = g; _bdKind = k; _bdMore = Potion.None; _much[(int)k] = Mathf.Max(1, _much[(int)k]); _bdAt = Time.time + 2f; _bdGiveUp = Time.time + 180f; Log.LogInfo("[Dip] and on top of it: " + k);
        }

        private void DipSplash(Vector3 at, Color c, int n, float hard)
        {
            var ps = MakeSparks(null, c); if (ps == null) return; ps.name = "HWC.Splash"; Destroy(ps.gameObject, 2.5f); var m = ps.main; m.gravityModifier = 0.45f;
            for (int i = 0; i < n; i++) { Vector2 o = Random.insideUnitCircle; ps.Emit(new ParticleSystem.EmitParams { position = at + new Vector3(o.x, 0f, o.y) * 0.27f, velocity = (new Vector3(o.x, 0f, o.y) * 0.8f + Vector3.up * Random.Range(0.8f, 2f)) * hard, startSize = Random.Range(0.02f, 0.06f), startLifetime = Random.Range(0.5f, 1.1f), startColor = c }, 1); }
        }

        /// <summary>Built-in: something drops into a barrel of water. A slap, the hollow gulp after it, drops.</summary>
        private static AudioClip MakeSplash()
        {
            const int rate = 44100; var d = new float[(int)(rate * 1.1f)]; var rnd = new System.Random(7); float low = 0f, lower = 0f, turn = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)rate, n = (float)rnd.NextDouble() * 2f - 1f; low += (n - low) * Mathf.Lerp(0.5f, 0.06f, Mathf.Clamp01(t / 0.5f)); lower += (low - lower) * 0.02f;
                float gulp = t > 0.07f ? t - 0.07f : 0f; turn += 2f * Mathf.PI * (110f + 260f * Mathf.Clamp01(gulp / 0.22f)) / rate;
                d[i] = (low - lower) * 1.3f * Mathf.Clamp01(t / 0.004f) * Mathf.Exp(-t * 6f) + 0.45f * Mathf.Sin(turn) * Mathf.Clamp01(gulp / 0.02f) * Mathf.Exp(-gulp * 11f);
            }
            for (int b = 0; b < 9; b++)
            {   // drops falling back
                int at = (int)(rate * (0.3 + 0.6 * rnd.NextDouble())), len = rate / 22; float f = 700f + 900f * (float)rnd.NextDouble(), v = 0.05f + 0.08f * (float)rnd.NextDouble();
                for (int i = 0; i < len && at + i < d.Length; i++) { float t = i / (float)len; d[at + i] += v * Mathf.Sin(2f * Mathf.PI * f * (1f + 0.5f * t) * i / rate) * Mathf.Sin(t * Mathf.PI) * (1f - t); }
            }
            for (int i = 0; i < d.Length; i++) d[i] = Mathf.Clamp(d[i], -0.95f, 0.95f) * Mathf.Clamp01((d.Length - i) / 2000f);
            var c = AudioClip.Create("HWC.DipSplash", d.Length, 1, rate, false); c.SetData(d, 0); return c;
        }
    }
}
