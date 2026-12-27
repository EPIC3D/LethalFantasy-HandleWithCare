using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// The twins, lobby free roam: look at her chest and jump, close to her – you jump a little higher than usual
    /// (climb up over her legs and lap first). If that gets you above her breasts, they let you through on the way up, so you
    /// don't bump your head on them from below; they are solid again as soon as you are above.
    /// </summary>
    public partial class PokeRunner
    {
        private ConfigEntry<float> _hopHelp;
        private void BindChestHop(ConfigFile cfg) => _hopHelp = cfg.Bind("Lobby", "HopHelp", 0.5f, "Lobby free roam: jump at Akipo's lap while she sits, or look at a twin's chest and jump close to her, and you jump this much higher than usual (0.5 = 50% higher), never more than it takes. 0 = off.");

        private const float ChestHopLook = 25f, ChestHopSeconds = 4f;   // degrees off your view; at most this long until she is solid again
        private readonly List<Collider> _chIgnored = new List<Collider>();
        private Collider _chMe; private float _chAt, _chTop;

        /// <summary>LateUpdate. hop: you just took off.</summary>
        private void ChestHop(PlayerDriver pl, bool hop)
        {
            var cc = pl != null && pl.controller != null ? pl.controller.m_CharacterController : null;
            if (_chIgnored.Count > 0)
            {
                bool above = cc != null && Foot(cc).y > _chTop, down = cc != null && cc.enabled && cc.isGrounded && Time.time - _chAt > 0.4f;
                if (cc == null || cc != _chMe || above || down || Time.time - _chAt > ChestHopSeconds) ChestHopEnd();
            }
            if (!hop || cc == null || _hopHelp.Value <= 0f || !PetYouFree(pl) || _petG != null && (!_niLap || _lapOn) || _bArc) return;
            var cam = Camera.main; if (cam == null) return;
            float h = PlayerHeight(pl); Vector3 foot = Foot(cc);
            foreach (var g in AllGiantesses())
            {
                if (!IsTwinGts(g) || g.animator == null || !BounceChestMid(g, out var mid)) continue;
                Vector3 to = mid - cam.transform.position, flat = mid - foot; flat.y = 0f;
                float look = Vector3.Angle(cam.transform.forward, to), reach = 0.55f * HipUnit(g) + 1.5f * h;
                if (!BounceChestTop(g, out var top)) top = mid + Vector3.up * 0.5f * h;
                if (_debug.Value) Log.LogInfo($"[ChestHop] {g.dialogue.character}: distance {flat.magnitude:0.00} (max {reach:0.00}), view {look:0} deg off (max {ChestHopLook:0}), {top.y - foot.y:0.00} up, your height {h:0.00}");
                if (look > ChestHopLook || flat.magnitude > reach || foot.y > top.y - 0.25f * h) continue;   // (up there already)
                var c = pl.controller;
                if (!HopHigher(pl, top.y - foot.y + 0.25f * h, out float v, out float grav, out float need, out float usual)) return;
                ChestHopEnd();
                _chMe = cc; _chAt = Time.time; _chTop = top.y + 0.02f * h;
                bool gets = need > top.y - foot.y + 0.05f * h;   // high enough: nothing of her in the way
                if (gets) foreach (var col in g.GetComponentsInChildren<Collider>())
                    if (col != null && !col.isTrigger && col.name == "Breast Collider") { Physics.IgnoreCollision(cc, col, true); _chIgnored.Add(col); }
                if (gets) _solidOffUntil = Mathf.Max(_solidOffUntil, Time.time + v / Mathf.Max(0.01f, grav) * 0.9f);   // nor does the rest of her catch you on the way up
                c.ApplyJumpForce(v, false);
                Log.LogInfo($"[ChestHop] {g.dialogue.character}: {need:0.00} up (usually {usual:0.00}){(gets ? ", onto her chest" : "")}");
                return;
            }
        }

        /// <summary>The one rule for every jump help: your usual jump and HopHelp of it on top, but never more than it takes. False = your own jump will do.</summary>
        private bool HopHigher(PlayerDriver pl, float takes, out float speed, out float grav, out float height, out float usual)
        {
            var c = pl.controller; float v0 = c.GetJumpSpeed;
            grav = Mathf.Max(0.01f, Mathf.Abs(c.m_Gravity) * Mathf.Max(0.05f, c.m_GravityMultiplier.GetModifiedValue));
            usual = v0 * v0 / (2f * grav);
            height = Mathf.Min(usual * (1f + Mathf.Max(0f, _hopHelp.Value)), Mathf.Max(usual, takes));
            speed = Mathf.Sqrt(2f * grav * height);
            return speed > v0 * 1.001f;
        }

        private static Vector3 Foot(CharacterController cc) => cc.transform.TransformPoint(cc.center - Vector3.up * cc.height * 0.5f);

        private void ChestHopEnd()
        {
            foreach (var col in _chIgnored) if (col != null && _chMe != null) Physics.IgnoreCollision(_chMe, col, false);
            _chIgnored.Clear(); _chMe = null;
        }
    }
}
