using BepInEx.Configuration;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Broken houses grow back in the lobby as they do in a mission. The game has all of it in the lobby too, only with a waiting time
    /// of 999999 seconds there; it gets 180 here (missions: 60-90). (Not while you or one of them is at the spot.)
    /// </summary>
    public partial class PokeRunner
    {
        private const float RegrowSeconds = 180f;
        private ConfigEntry<bool> _regrowOn; private BuildingZoneManager _regrowFor; private Vector2 _regrowWas;
        private void BindRegrow(ConfigFile cfg) => _regrowOn = cfg.Bind("Lobby", "HousesGrowBack", true, "Broken houses in the lobby grow back after 180 seconds.");

        private void UpdateRegrow()
        {
            var m = BuildingZoneManager.Instance;
            if (m == null || !InLobbyNow) return;
            if (_regrowFor != m) { _regrowFor = m; _regrowWas = m.randomRestorationTime; Log.LogInfo($"[Regrow] houses here take {_regrowWas.x:0}-{_regrowWas.y:0} s to grow back" + (_regrowOn.Value ? $", now {RegrowSeconds:0} s" : "")); }
            m.randomRestorationTime = _regrowOn.Value ? Vector2.one * (RegrowSeconds / Mathf.Max(0.01f, m.restorationSpeedScaleGiantess * m.restorationSpeedScaleGame)) : _regrowWas;   // (the game shortens it by her size: evened out)
        }

        /// <summary>No house may grow into her: the game only looks at her feet, but she may be on all fours or grown.</summary>
        internal static bool RegrowBlocked(Giantess g, Vector3 at)
        {
            if (!InLobbyNow || g == null || g.animator == null) return false;
            return Flat(at - g.GetPosition()).magnitude < (g == FoursPosedG ? 1.8f : 0.9f) * HipUnit(g);
        }
    }
}
