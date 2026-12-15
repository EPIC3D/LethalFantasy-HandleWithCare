using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    public partial class PokeRunner
    {
        // ---------------------------------------------------------------- Red's shoes make way, like her hat
        // Click a shoe: it charges with magic; the second click and both shoes vanish in a puff (the outfit itself is
        // untouched – only not drawn). Bare(-stockinged) feet: tickles and foot rubs reach her. Back 30 s after your
        // hands leave her feet, and always out of the lobby.
        private static Giantess _shoeG;
        private static bool _shoesAway;
        private readonly List<Renderer> _shoeRs = new List<Renderer>();
        private float _shoeCharge, _shoeFlickAt = -1f; private static float _shoeBackAt; private static bool _shoesOutfitDirty;
        private ParticleSystem _shoeSparks;
        private const float ShoeBackSeconds = 30f, ShoeFlicker = 1.0f;

        /// <summary>Her shoes are off right now (tickles and rubs reach her feet).</summary>
        private static bool ShoesAway(Giantess g) => _shoesAway && _shoeG == g && g != null;

        private static bool ShoesCanGo(Giantess g) => g != null && g.dialogue != null && g.dialogue.character == CharacterType.RedTwin;

        /// <summary>A click on Red's shoe: true = handled (charging / gone).</summary>
        private bool ShoeClick(Giantess g, Vector3 at)
        {
            if (!ShoesCanGo(g)) return false;
            if (_shoesAway && _shoeG == g) return false;
            if (_shoeG != g) { RestoreShoes(); _shoeG = g; FindShoeRenderers(); if (_shoeRs.Count == 0) { _shoeG = null; return false; } }
            _shoeCharge = Mathf.Min(1.05f, _shoeCharge + 0.55f);
            ShoeSparkle(at, Mathf.RoundToInt(10 + 30 * _shoeCharge), 0.5f);
            PlayGameSoundPitch(SoundType.ItemBlessGrab, 0.6f + 0.5f * _shoeCharge, 0.95f + 0.4f * _shoeCharge);
            if (_debug.Value) Log.LogInfo($"[Shoes] charge {_shoeCharge:P0}");
            return true;
        }

        private void FindShoeRenderers()
        {
            _shoeRs.Clear();
            try
            {
                var v = _shoeG?.variation?.currentShoeVariation;
                if (v?.renderers != null)
                    foreach (var go in v.renderers)
                        if (go != null) foreach (var r in go.GetComponentsInChildren<Renderer>(true)) if (!(r is ParticleSystemRenderer)) _shoeRs.Add(r);
            }
            catch { }
            Log.LogInfo($"[Shoes] {_shoeG?.dialogue?.character}: " + string.Join(", ", _shoeRs.ConvertAll(x => x.name)));
        }

        // The real thing: hiding the shoe mesh leaves no foot (the leg mesh is cut where the shoe goes). So for the time
        // they are off we put her into the game's own bare-foot set (shoes + legwear), the way its outfit code does –
        // without saving it (her outfit choice stays), and back afterwards.
        private static ShoeVariation _feetOrigShoe; private static SkinVariation _feetOrigSkin; private static SkinVariationItem _feetOrigItem;
        private static float _feetOrigY; private static GiantessFootStats _feetOrigStats; private static bool _feetSwapped, _feetApplying;

        private static void ForgetFeetSwap() { _feetSwapped = false; _feetOrigShoe = null; _feetOrigSkin = null; _feetOrigItem = null; _feetOrigStats = null; }

        /// <summary>The player changed her outfit while barefoot: the game just applied a whole set – keep it, drop our swap.</summary>
        internal static void ShoesOutfitChanged() { if (_feetApplying || !_feetSwapped) return; ForgetFeetSwap(); _shoesAway = false; _shoeBackAt = 0f; _shoesOutfitDirty = true; }

        private bool BareFeet(Giantess g, bool bare)
        {
            try
            {
                var v = g.variation; if (v == null) return false;
                if (bare)
                {
                    if (_feetSwapped) return true;
                    var shoe = v.shoeVariations.FirstOrDefault(x => x.shoeType == ShoeType.Bare);
                    var skin = v.skinVariations.FirstOrDefault(x => x.skinType == SkinType.Bare && x.VerifyItem(ShoeType.Bare))
                            ?? v.skinVariations.FirstOrDefault(x => x.VerifyItem(ShoeType.Bare));
                    if (shoe == null || skin == null) { Log.LogInfo("[Shoes] no bare-foot set for her"); return false; }
                    _feetOrigShoe = v.currentShoeVariation; _feetOrigSkin = v.currentSkinVariation; _feetOrigItem = v.currentSkinVariationItem;
                    _feetOrigY = g.yOffset; _feetOrigStats = g.footStats;
                    ApplyFeet(g, _feetOrigShoe, _feetOrigSkin, shoe, skin);
                    _feetSwapped = true;
                    Log.LogInfo($"[Shoes] bare feet: {_feetOrigShoe.shoeType}/{_feetOrigSkin.skinType} -> {shoe.shoeType}/{skin.skinType}");
                }
                else
                {
                    if (!_feetSwapped) return true;
                    try
                    {
                        ApplyFeet(g, v.currentShoeVariation, v.currentSkinVariation, _feetOrigShoe, _feetOrigSkin);
                        g.yOffset = _feetOrigY; g.footStats = _feetOrigStats;
                    }
                    finally { ForgetFeetSwap(); }   // (never retried on a broken state)
                    Log.LogInfo("[Shoes] her own shoes back");
                }
                return true;
            }
            catch (System.Exception e) { Log.LogWarning("[Shoes] swap: " + e.Message); return false; }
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
            } finally { _feetApplying = false; }
            try { ForgetOutfit(); } catch { }   // new leg meshes: pick cache + dents
        }

        private void ShowShoes(bool on)
        {
            foreach (var r in _shoeRs) if (r != null) { r.enabled = on; r.forceRenderingOff = !on; }   // every frame: off = not drawn and not picked
        }

        private void RestoreShoes()
        {
            if (_feetSwapped && _shoeG != null) BareFeet(_shoeG, false);
            ForgetFeetSwap();   // (also when she's gone: never put a dead outfit back on a new her)
            _shoesAway = false; _shoeCharge = 0f; _shoeFlickAt = -1f; _shoeBackAt = 0f;
            _shoeRs.Clear(); _shoeG = null;
        }

        private void UpdateShoes()
        {
            _shoeCharge = Mathf.MoveTowards(_shoeCharge, 0f, Time.deltaTime * 0.12f);
            if (_shoesOutfitDirty) { _shoesOutfitDirty = false; RestoreShoes(); return; }   // she was dressed anew: start over with her new shoes
            if (!ReferenceEquals(_shoeG, null) && _shoeG == null) { RestoreShoes(); return; }   // she was destroyed (scene change)
            if (_shoeG == null) return;
            if (_shoeRs.Count == 0 || !InLobbyNow) { RestoreShoes(); return; }
            if (!_shoesAway && _shoeFlickAt < 0f && _shoeCharge <= 0f) { RestoreShoes(); return; }
            bool feet = _strokeG == _shoeG && _strokeFoot;
            if (_shoesAway && feet) _shoeBackAt = Time.time + ShoeBackSeconds;   // gone: stays gone while you rub her feet
            if (_shoesAway && _life.TryGetValue(_shoeG, out var sl) && (sl.spreadW > 0f || sl.clampW > 0f)) _shoeBackAt = Time.time + ShoeBackSeconds;   // her legs open (or shut on you): they stay off till that's over
            if (!_shoesAway && _shoeCharge >= 0.99f) { _shoeBackAt = Time.time + ShoeBackSeconds; _shoeCharge = 0f; }
            bool away = Time.time < _shoeBackAt;
            if (away != _shoesAway)
            {
                foreach (var r in _shoeRs) if (r != null) ShoeSparkle(r.bounds.center, 50, 1.2f);
                if (!BareFeet(_shoeG, away)) { RestoreShoes(); return; }   // no bare-foot set: leave her shoes alone
                _shoesAway = away; _shoeFlickAt = -1f;   // swapped in a puff of magic (no flicker: the meshes are different now)
                PlayGameSoundPitch(away ? SoundType.EnchantmentFinalCall : SoundType.GameplayEnchantmentCollect, 1f, away ? 1.2f : 0.95f);
                Log.LogInfo($"[Shoes] {_shoeG.dialogue?.character}: shoes {(away ? "vanish" : "are back")}");
            }
            if (_shoeFlickAt >= 0f)
            {
                // a short flicker as they go / come back
                float t = (Time.time - _shoeFlickAt) / ShoeFlicker;
                if (t >= 1f) { _shoeFlickAt = -1f; ShowShoes(!away); if (!away) RestoreShoes(); return; }
                ShowShoes(Mathf.Repeat(t * 8f, 1f) < (away ? 1f - t : t));
                if (Random.value < 0.3f) foreach (var r in _shoeRs) if (r != null) { ShoeSparkle(r.bounds.center, 3, 0.8f); break; }
                return;
            }
        }

        private void ShoeSparkle(Vector3 at, int n, float spread)
        {
            try
            {
                var c = new Color(1f, 0.25f, 0.3f);
                if (_shoeSparks == null) { _shoeSparks = MakeSparks(null, c); if (_shoeSparks != null) DontDestroyOnLoad(_shoeSparks.gameObject); }
                if (_shoeSparks == null) return;
                float sz = 0.15f;
                try { if (_shoeRs.Count > 0 && _shoeRs[0] != null) sz = Mathf.Max(0.05f, _shoeRs[0].bounds.extents.magnitude * 0.5f); } catch { }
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
