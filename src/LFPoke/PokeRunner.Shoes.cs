using System.Linq;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace LFPoke
{
    public partial class PokeRunner
    {
        // ---------------------------------------------------------------- their shoes make way, like Red's hat
        // Click a shoe: it charges with magic; the second click and both shoes vanish in a puff – she is put into the
        // game's own bare-foot set for the time (her outfit choice is not saved; Akipo keeps her stockings on). Bare feet: tickles and foot rubs reach
        // her. Back 30 s after your hands leave her feet, and always out of the lobby. Each on her own.
        // Akipo: only while she just stands there, or holds still on all fours – then they come back once she stands again.
        private sealed class ShoeState
        {
            public bool away, swapped;
            public float charge, backAt;
            public float waitUntil = -1f, glintAt;   // Akipo: fully charged, but in the middle of an idle animation – they go as soon as she stands still
            public readonly List<Renderer> rs = new List<Renderer>();
            public ShoeVariation origShoe, offShoe; public SkinVariation origSkin; public SkinVariationItem origItem;
            public float origY; public GiantessFootStats origStats;
        }
        private static readonly Dictionary<Giantess, ShoeState> _shoes = new Dictionary<Giantess, ShoeState>();
        private static bool _feetApplying, _shoesOutfitDirty;
        private ParticleSystem _shoeSparks;
        private const float ShoeBackSeconds = 30f;

        /// <summary>Her shoes are off right now (tickles and rubs reach her feet).</summary>
        private static bool ShoesAway(Giantess g) => g != null && _shoes.TryGetValue(g, out var s) && s.away;

        private static bool IsTwinGts(Giantess g) => g != null && g.dialogue != null && (g.dialogue.character == CharacterType.RedTwin || g.dialogue.character == CharacterType.BlueTwin);

        /// <summary>Akipo stands idle in the lobby: no pose or animation of ours, not grown, and you are not holding on to anyone. The twins: always.</summary>
        private bool ShoesFree(Giantess g) => !IsAkipo(g) || ShoesOnFours(g) || (CanAnimate(g) && _petG != g && _massG != g && _foursG != g && !FoursPosed && !IsClimbing() && !HangingNow);

        /// <summary>Down on all fours and still, both feet on the ground: her shoes may go (they come back once she stands).</summary>
        private bool ShoesOnFours(Giantess g) => FoursStill(g) && _fpStep == FpStep.Held && !LiftingFoot(g) && !IsClimbing();

        private ConfigEntry<bool> _shoesOffPose;
        private void BindShoes(ConfigFile cfg) => _shoesOffPose = cfg.Bind("Lobby", "ShoesOffForPoses", true, "Akipo, lobby free roam: her shoes vanish by themselves when she crouches, sits or goes down on all fours for you (those poses are made for bare feet), and come back when she stands again.");

        /// <summary>Akipo is about to crouch, sit or go down on all fours: shoes off first, while she still stands. True = they just went.</summary>
        private bool ShoesOffForPose(Giantess g)
        {
            if (!_shoesOffPose.Value || !IsAkipo(g) || !WearsShoes(g) || !ShoesFree(g)) return false;
            if (!_shoes.TryGetValue(g, out var s)) { s = new ShoeState(); FindShoeRenderers(g, s.rs); }
            foreach (var r in s.rs) if (r != null) ShoeSparkle(r.bounds.center, 50, 1.2f, s);
            if (!BareFeet(g, s, true)) return false;
            s.away = true; s.charge = 0f; s.waitUntil = -1f; s.backAt = Time.time + 2f;   // (UpdateShoes: back once she stands and nothing goes on with her)
            _shoes[g] = s;
            PlayGameSoundPitch(SoundType.EnchantmentFinalCall, 0.7f, 1.2f);
            Log.LogInfo("[Shoes] Akipo: off for the pose");
            return true;
        }

        /// <summary>A click on her shoe: true = handled (charging / gone).</summary>
        private bool ShoeClick(Giantess g, Vector3 at)
        {
            if (!(IsTwinGts(g) || IsAkipo(g)) || !ShoesFree(g)) return false;
            if (!_shoes.TryGetValue(g, out var s))
            {
                s = new ShoeState();
                FindShoeRenderers(g, s.rs);
                if (s.rs.Count == 0) return false;
                _shoes[g] = s;
            }
            if (s.away) return false;
            if (s.waitUntil > 0f) return true;   // charged already, waiting for her
            if (IsAkipo(g)) HoldFidgets(g);   // no new idle animation in between
            s.charge = Mathf.Min(1.05f, s.charge + 0.55f);
            ShoeSparkle(at, Mathf.RoundToInt(10 + 30 * s.charge), 0.5f, s);
            PlayGameSoundPitch(SoundType.ItemBlessGrab, 0.6f + 0.5f * s.charge, 0.95f + 0.4f * s.charge);
            if (_debug.Value) Log.LogInfo($"[Shoes] {g.dialogue?.character}: charge {s.charge:P0}");
            return true;
        }

        private static void FindShoeRenderers(Giantess g, List<Renderer> into)
        {
            into.Clear();
            try
            {
                var v = g?.variation?.currentShoeVariation;
                if (v?.renderers != null)
                    foreach (var go in v.renderers)
                        if (go != null) foreach (var r in go.GetComponentsInChildren<Renderer>(true)) if (!(r is ParticleSystemRenderer)) into.Add(r);
            }
            catch { }
            Log.LogInfo($"[Shoes] {g?.dialogue?.character}: " + string.Join(", ", into.ConvertAll(x => x.name)));
        }

        /// <summary>The player changed an outfit: the game just applied a whole set – keep it, drop our swaps.</summary>
        internal static void ShoesOutfitChanged() { if (_feetApplying) return; _shoesOutfitDirty = true; }

        // The real thing: hiding the shoe mesh leaves no foot (the leg mesh is cut where the shoe goes). So for the time
        // they are off we put her into the game's own bare-foot set (shoes + legwear), the way its outfit code does.
        private bool BareFeet(Giantess g, ShoeState s, bool bare)
        {
            try
            {
                var v = g.variation; if (v == null) return false;
                if (bare)
                {
                    if (s.swapped) return true;
                    var shoe = v.shoeVariations.FirstOrDefault(x => x.shoeType == ShoeType.Bare);
                    var skin = v.skinVariations.FirstOrDefault(x => x.skinType == SkinType.Bare && x.VerifyItem(ShoeType.Bare))
                            ?? v.skinVariations.FirstOrDefault(x => x.VerifyItem(ShoeType.Bare));
                    // Akipo: only the shoes – her stockings (or tabi socks) stay on; the game has a foot without shoes for each of them
                    var legs = v.currentSkinVariation;
                    if (IsAkipo(g) && legs != null && legs.skinType != SkinType.Bare)
                        foreach (var t in new[] { ShoeType.Bare, ShoeType.Socks })
                        {
                            var foot = legs.VerifyItem(t) ? v.shoeVariations.FirstOrDefault(x => x.shoeType == t) : null;
                            if (foot != null) { shoe = foot; skin = legs; break; }
                        }
                    if (shoe == null || skin == null) { Log.LogInfo($"[Shoes] {g.dialogue?.character}: no bare-foot set"); return false; }
                    s.origShoe = v.currentShoeVariation; s.origSkin = v.currentSkinVariation; s.origItem = v.currentSkinVariationItem;
                    s.origY = g.yOffset; s.origStats = g.footStats;
                    ApplyFeet(g, s.origShoe, s.origSkin, shoe, skin);
                    s.swapped = true; s.offShoe = shoe;
                    PlantFeet(g);
                    Log.LogInfo($"[Shoes] {g.dialogue?.character} bare feet: {s.origShoe.shoeType}/{s.origSkin.skinType} -> {shoe.shoeType}/{skin.skinType}");
                }
                else
                {
                    if (!s.swapped) return true;
                    try
                    {
                        ApplyFeet(g, v.currentShoeVariation, v.currentSkinVariation, s.origShoe, s.origSkin);
                        g.yOffset = s.origY; g.footStats = s.origStats;
                        PlantFeet(g);
                    }
                    finally { s.swapped = false; }   // (never retried on a broken state)
                    Log.LogInfo($"[Shoes] {g.dialogue?.character}: her own shoes back");
                }
                return true;
            }
            catch (System.Exception e) { Log.LogWarning("[Shoes] swap: " + e.Message); return false; }
        }

        /// <summary>Akipo: her soles are at another height now – stand her on them (the game's outfit menu does the same).</summary>
        private void PlantFeet(Giantess g)
        {
            if (FoursPosed && FoursPosedG == g) { try { FoursNewFeet(g); } catch (System.Exception e) { Log.LogWarning("[Shoes] all fours: " + e.Message); } return; }
            if (!IsAkipo(g) || !ShoesFree(g)) return;
            try { g.ForceUpdateYOffset(); FoursReground(g); } catch (System.Exception e) { Log.LogWarning("[Shoes] footing: " + e.Message); }
        }

        private static void ApplyFeet(Giantess g, ShoeVariation fromShoe, SkinVariation fromSkin, ShoeVariation shoe, SkinVariation skin)
        {
            var v = g.variation;
            _feetApplying = true;
            try {
            fromSkin.SetState(false, fromShoe.shoeType);
            fromShoe.SetState(false);
            v.currentShoeVariation = shoe; v.currentSkinVariation = skin; v.currentSkinVariationItem = skin.GetItem(shoe.shoeType);
            shoe.SetState(true);
            if (shoe.avatar != null && g.animator.avatar != shoe.avatar) AnimatorAvatarSwapper.SwapAvatar(g.animator, shoe.avatar);   // heels vs flat: the game's own foot pose
            g.giantessIK.leftFootIK.armature.Setup(g, shoe.leftFoot);
            g.giantessIK.rightFootIK.armature.Setup(g, shoe.rightFoot);
            if (shoe.footStats != null) g.footStats = shoe.footStats;
            skin.SetState(true, shoe.shoeType);
            g.yOffset = shoe.yOffset;
            // Armature.Setup cleaned up the old feet's mesh colliders; the game's SetupOutfit then sets up the new
            // ones – without this her feet aren't solid to you any more
            foreach (var ik in new[] { g.giantessIK.leftFootIK, g.giantessIK.rightFootIK })
            {
                var cols = ik?.armature?.footType?.allDynamicStaticColliders;
                if (cols != null) foreach (var c in cols) if (c != null) try { c.Setup(); } catch (System.Exception e) { Log.LogWarning("[Shoes] foot collider: " + e.Message); }
            }
            } finally { _feetApplying = false; }
            try { ForgetOutfit(); } catch { }   // new leg meshes: pick cache + dents
        }

        /// <summary>Anything going on with her right now (a stroke, kneading, a wind-up, she holds/hugs you, a touch
        /// within the last moment): what was magicked off stays off – the 30 s count only from when it's over.</summary>
        private void HoldOffWhileBusy(Giantess g, ref float backAt)
        {
            float now = Time.time;
            bool busy = _strokeG == g || _kneadG == g || _chargeG == g
                     || (Plugin_Active.Poses.TryGetValue(g, out Pose p) && p != Pose.Free);
            if (busy) backAt = Mathf.Max(backAt, now + ShoeBackSeconds);
            if (_busyUntil.TryGetValue(g, out var bu)) backAt = Mathf.Max(backAt, bu - 15f + ShoeBackSeconds);   // (MarkBusy: last touch + 15 s)
        }

        private readonly List<Giantess> _shoeDrop = new List<Giantess>();
        private void UpdateShoes()
        {
            if (_shoes.Count == 0) { _shoesOutfitDirty = false; return; }
            bool dirty = _shoesOutfitDirty; _shoesOutfitDirty = false;
            bool lobby = InLobbyNow;
            var drop = _shoeDrop; drop.Clear();
            foreach (var kv in _shoes)
            {
                var g = kv.Key; var s = kv.Value;
                if (g == null) { drop.Add(g); continue; }   // destroyed (scene change): never put a dead outfit back
                // dressed anew by the player while barefoot: keep her new set, start over with her new shoes
                if (dirty) { if (s.swapped && g.variation?.currentShoeVariation != s.offShoe) s.swapped = false; drop.Add(g); }
                if (!lobby) { drop.Add(g); continue; }
                s.charge = Mathf.MoveTowards(s.charge, 0f, Time.deltaTime * 0.12f);
                if (!s.away && s.waitUntil > 0f)
                {
                    if (Time.time > s.waitUntil) { Log.LogInfo($"[Shoes] {g.dialogue?.character}: she never stood still, the magic is gone"); drop.Add(g); continue; }
                    s.charge = 1f;
                }
                if (!s.away && s.charge <= 0f) { drop.Add(g); continue; }
                bool feet = _strokeG == g && _strokeFoot;
                if (s.away && feet) s.backAt = Time.time + ShoeBackSeconds;   // gone: stays gone while you rub her feet
                if (s.away) HoldOffWhileBusy(g, ref s.backAt);
                if (s.away && _life.TryGetValue(g, out var sl) && (sl.spreadW > 0f || sl.clampW > 0f)) s.backAt = Time.time + ShoeBackSeconds;   // her legs open (or shut on you): they stay off till that's over
                if (!s.away && s.charge >= 0.99f) { s.backAt = Time.time + ShoeBackSeconds; s.charge = 0f; }
                bool away = Time.time < s.backAt;
                if (away == s.away) continue;
                if (IsAkipo(g) && (!ShoesFree(g) || Fidgeting(g) || (!away && FoursPosed))) 
                {   // wait until she just stands there
                    if (!away) { s.backAt = Time.time + 1f; continue; }
                    if (s.waitUntil <= 0f) { s.waitUntil = Time.time + 30f; Log.LogInfo($"[Shoes] {g.dialogue?.character}: charged, waiting for her to stand still (free {ShoesFree(g)}, idle animation {Fidgeting(g)})"); }
                    HoldFidgets(g);
                    if (Time.time > s.glintAt) { s.glintAt = Time.time + 0.4f; foreach (var r in s.rs) if (r != null) ShoeSparkle(r.bounds.center, 8, 0.5f, s); }
                    continue;
                }
                s.waitUntil = -1f;
                foreach (var r in s.rs) if (r != null) ShoeSparkle(r.bounds.center, 50, 1.2f, s);
                if (!BareFeet(g, s, away)) { drop.Add(g); continue; }   // no bare-foot set: leave her shoes alone
                s.away = away;
                if (!away) { if (feet) _strokeG = null; drop.Add(g); }   // back on: a rub can't go on through them
                PlayGameSoundPitch(away ? SoundType.EnchantmentFinalCall : SoundType.GameplayEnchantmentCollect, 1f, away ? 1.2f : 0.95f);
                if (away) Found("clothes"); Log.LogInfo($"[Shoes] {g.dialogue?.character}: shoes {(away ? "vanish" : "are back")}");
            }
            foreach (var g in drop)
            {
                if (!_shoes.TryGetValue(g, out var s)) continue;
                if (s.swapped && g != null) BareFeet(g, s, false);
                _shoes.Remove(g);
            }
        }

        private void ShoeSparkle(Vector3 at, int n, float spread, ShoeState s)
        {
            try
            {
                var c = new Color(1f, 0.25f, 0.3f);
                if (_shoeSparks == null) { _shoeSparks = MakeSparks(null, c); if (_shoeSparks != null) DontDestroyOnLoad(_shoeSparks.gameObject); }
                if (_shoeSparks == null) return;
                float sz = 0.15f;
                try { if (s.rs.Count > 0 && s.rs[0] != null) sz = Mathf.Max(0.05f, s.rs[0].bounds.extents.magnitude * 0.5f); } catch { }
                var main = _shoeSparks.main;
                main.startColor = new ParticleSystem.MinMaxGradient(Color.Lerp(c, Color.white, 0.5f), c);
                main.startSize = new ParticleSystem.MinMaxCurve(sz * 0.06f, sz * 0.15f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(sz * 0.1f * spread, sz * 0.6f * spread);
                var shape = _shoeSparks.shape; shape.radius = sz * 0.8f;
                _shoeSparks.transform.position = at;
                var em = _shoeSparks.emission; em.rateOverTime = 0f;
                _shoeSparks.Emit(n);
            }
            catch (System.Exception e) { Log.LogWarning("[Shoes] sparkle: " + e.Message); }
        }
    }
}
