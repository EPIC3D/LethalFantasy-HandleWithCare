using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    public partial class PokeRunner
    {
        // ---------------------------------------------------------------- the twins' coat and gloves make way, like their shoes
        // Click the coat or a glove: it charges with magic; the second click and it vanishes in a puff. It is one of the
        // game's own outfit toggles (OutfitVariationItem), switched off for the time – her saved accessories are not
        // touched. Back 30 s after your hands leave her, and always out of the lobby.
        private sealed class GarmentState
        {
            public OutfitVariationItem item;
            public bool away;
            public float charge, backAt;
            public readonly List<Renderer> rs = new List<Renderer>();
        }
        private readonly Dictionary<(Giantess, OutfitVariationItem), GarmentState> _garments = new Dictionary<(Giantess, OutfitVariationItem), GarmentState>();
        private static bool _garmentsOutfitDirty;
        private static readonly string[] GarmentKeys = { "coat", "glove" };

        internal static void GarmentsOutfitChanged() => _garmentsOutfitDirty = true;

        /// <summary>The outfit toggle the hit mesh belongs to, if it is a coat or glove.</summary>
        private static OutfitVariationItem GarmentOf(Giantess g, string mesh, List<Renderer> into)
        {
            if (string.IsNullOrEmpty(mesh) || !IsTwinGts(g)) return null;
            string n = mesh.ToLowerInvariant();
            bool named = false; foreach (var k in GarmentKeys) if (n.Contains(k)) named = true;
            if (!named) return null;
            try
            {
                var items = g.variation?.currentOutfitVariation?.variationItems;
                if (items == null) return null;
                foreach (var it in items)
                {
                    if (it?.renderers == null || it.renderers.Length == 0 || it.renderers[0] == null || !it.renderers[0].activeSelf) continue;
                    into?.Clear();
                    bool mine = false;
                    foreach (var go in it.renderers)
                        if (go != null) foreach (var r in go.GetComponentsInChildren<Renderer>(true)) { into?.Add(r); if (r.name == mesh) mine = true; }
                    if (mine) return it;
                }
            }
            catch { }
            return null;
        }

        /// <summary>A click on a twin's coat or glove: true = handled (charging).</summary>
        private bool GarmentClick(Giantess g, MeshPick.Hit h)
        {
            var rs = new List<Renderer>();
            var it = GarmentOf(g, h.renderer, rs);
            if (it == null)
            {
                string rn = (h.renderer ?? "").ToLowerInvariant();
                if (_debug.Value && IsTwinGts(g) && (rn.Contains("coat") || rn.Contains("glove")))
                    Log.LogInfo($"[Garment] {h.renderer}: not an outfit toggle – stays on");
                return false;
            }
            if (!_garments.TryGetValue((g, it), out var s)) { s = new GarmentState { item = it }; s.rs.AddRange(rs); _garments[(g, it)] = s; }
            if (s.away) return false;
            s.charge = Mathf.Min(1.05f, s.charge + 0.55f);
            GarmentSparkle(s, h.point, Mathf.RoundToInt(10 + 30 * s.charge), 0.5f);
            PlayGameSoundPitch(SoundType.ItemBlessGrab, 0.6f + 0.5f * s.charge, 0.95f + 0.4f * s.charge);
            if (_debug.Value) Log.LogInfo($"[Garment] {g.dialogue?.character} {it.prefId}: charge {s.charge:P0}");
            return true;
        }

        private static bool GarmentWanted(Giantess g, OutfitVariationItem it)
        {
            try { var acc = g.variation?.currentOutfitAccessories; return acc != null && acc.Contains(it.prefId); } catch { return true; }
        }

        private void SetGarment(Giantess g, GarmentState s, bool on)
        {
            _feetApplying = true;   // (our own change: not the player's outfit choice)
            try { s.item.SetState(on); }
            finally { _feetApplying = false; }
            try { ForgetOutfit(); } catch { }   // pick cache + dents: the meshes under it count now
        }

        private readonly List<(Giantess, OutfitVariationItem)> _garmentDrop = new List<(Giantess, OutfitVariationItem)>();
        private void UpdateGarments()
        {
            if (_garments.Count == 0) { _garmentsOutfitDirty = false; return; }
            bool dirty = _garmentsOutfitDirty; _garmentsOutfitDirty = false;
            bool lobby = InLobbyNow;
            var drop = _garmentDrop; drop.Clear();
            foreach (var kv in _garments)
            {
                var g = kv.Key.Item1; var s = kv.Value;
                if (g == null) { drop.Add(kv.Key); continue; }
                if (dirty) { s.away = false; drop.Add(kv.Key); continue; }   // dressed anew: the game set every toggle itself
                s.charge = Mathf.MoveTowards(s.charge, 0f, Time.deltaTime * 0.12f);
                if (!lobby) { drop.Add(kv.Key); continue; }
                if (!s.away && s.charge <= 0f) { drop.Add(kv.Key); continue; }
                if (s.away) HoldOffWhileBusy(g, ref s.backAt);   // gone: stays gone while anything goes on with her
                if (!s.away && s.charge >= 0.99f) { s.backAt = Time.time + ShoeBackSeconds; s.charge = 0f; }
                bool away = Time.time < s.backAt;
                if (away == s.away) continue;
                foreach (var r in s.rs) if (r != null && r.gameObject.activeInHierarchy) GarmentSparkle(s, r.bounds.center, 50, 1.2f);
                s.away = away;
                SetGarment(g, s, !away && GarmentWanted(g, s.item));
                PlayGameSoundPitch(away ? SoundType.EnchantmentFinalCall : SoundType.GameplayEnchantmentCollect, 1f, away ? 1.2f : 0.95f);
                if (away) Found("clothes"); Log.LogInfo($"[Garment] {g.dialogue?.character} {s.item.prefId}: {(away ? "vanishes" : "is back")}");
                if (!away) drop.Add(kv.Key);
            }
            foreach (var k in drop)
            {
                if (!_garments.TryGetValue(k, out var s)) continue;
                if (s.away && k.Item1 != null) SetGarment(k.Item1, s, GarmentWanted(k.Item1, s.item));
                _garments.Remove(k);
            }
        }

        private void GarmentSparkle(GarmentState s, Vector3 at, int n, float spread)
        {
            // the shoes' sparkle, sized from this garment
            var tmp = new ShoeState(); tmp.rs.AddRange(s.rs.FindAll(r => r != null && r.gameObject.activeInHierarchy));
            ShoeSparkle(at, n, spread, tmp);
        }
    }
}
