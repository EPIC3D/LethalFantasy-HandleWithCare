using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Akipo lying on her back (big or small, lobby): her breasts part a little to the two sides, nothing else; their shape and size stay the game's own (no flattening).
    /// Same way as the hanging on all fours (PokeRunner.Solid.cs): the second bone of the chain is turned before the cloth physics runs, which then swings around that. Prefix _ls.
    /// </summary>
    public partial class PokeRunner
    {
        private ConfigEntry<float> _lsCfg;
        private void BindLieShape(ConfigFile cfg) => _lsCfg = cfg.Bind("Lobby", "BreastsLying", 1f, "Akipo lying down: how far her breasts part to the two sides on her back (0 = not, 1 = a little, up to 2).");

        private const float LsOut = 0.2f;   // how far they tilt outward
        private readonly Dictionary<MagicaCloth2.MagicaCloth, float> _ls = new Dictionary<MagicaCloth2.MagicaCloth, float>(); private bool _lsSaid; private float _lsTell;

        /// <summary>LateUpdate, right after the hanging.</summary>
        private void ApplyLieShape()
        {
            float amount = Mathf.Clamp(_lsCfg.Value, 0f, 2f), hug = _nbW > 0f ? Mathf.SmoothStep(0f, 1f, _nbW) : 0f;   // hug: her arms draw in around you (PokeRunner.RestOnHer.cs) and they come together again
            foreach (var g in AllGiantesses())
            {
                var o = g != null && IsAkipo(g) && g.animator != null ? g.variation?.currentOutfitVariation : null; if (o == null || !NbAxis(g, out var hips, out var neck)) continue;
                Transform rl = BreastRoot(o.Breast_L), rr = BreastRoot(o.Breast_R); if (rl == null || rr == null) continue; Vector3 trunk = (neck - hips).normalized, apart = (rl.position - rr.position).normalized; bool small = !(TinyG is null) && g == TinyG, lies = InLobbyNow && amount > 0f && Mathf.Abs(trunk.y) < 0.6f && !(small && TinyInArms && !_pkPalm);   // (0.6: her pillow props her up; in your arms she leans back, but doesn't lie)
                if (small && _slLie > 0f && _debug.Value && Time.time > _lsTell) { _lsTell = Time.time + 6f; _ls.TryGetValue(o.Breast_L, out float tl); _ls.TryGetValue(o.Breast_R, out float tr); _hang.TryGetValue(o.Breast_L, out float hl); _hang.TryGetValue(o.Breast_R, out float hr); Log.LogInfo($"[Lie] small, lying: trunk {trunk.y:0.00} up, left {(HangPivot(rl).childCount > 0 ? (HangPivot(rl).GetChild(0).position - HangPivot(rl).position).normalized.y : 9f):0.00} up, shape {tl:0.00}, hangs {hl:0.00}; right {(HangPivot(rr).childCount > 0 ? (HangPivot(rr).GetChild(0).position - HangPivot(rr).position).normalized.y : 9f):0.00} up, shape {tr:0.00}, hangs {hr:0.00}"); }
                float outward = LsOut * (1f - (g == _baG ? hug : 0f));
                for (int i = 0; i < 2; i++)
                {
                    var c = i == 0 ? o.Breast_L : o.Breast_R; var pivot = HangPivot(i == 0 ? rl : rr); if (pivot.childCount == 0) continue; _hang.TryGetValue(c, out float hang); Vector3 axis = (pivot.GetChild(0).position - pivot.position).normalized;
                    _ls.TryGetValue(c, out float t); t = Mathf.MoveTowards(t, lies && hang <= 0f && axis.y > -0.8f ? 1f : 0f, Time.deltaTime / (lies ? 1.2f : 0.35f)); _ls[c] = t;
                    if (t <= 0f || hang > 0f) continue;
                    float back = Mathf.Clamp01(axis.y), k = Mathf.SmoothStep(0f, 1f, t) * amount * back; Vector3 want = (axis + (i == 0 ? apart : -apart) * outward * k).normalized;   // (on her side: nothing)
                    pivot.rotation = Quaternion.FromToRotation(axis, want) * pivot.rotation;
                    if (t >= 1f && !_lsSaid && i == 1) { _lsSaid = true; Log.LogInfo($"[Lie] her breasts part a little: pointing up {back:0.00}, tilted {Vector3.Angle(axis, want):0} deg"); } else if (t < 0.5f) _lsSaid = false;
                }
            }
        }
    }
}
