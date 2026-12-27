using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    /// <summary>Fills HapticSignals: the values every frame, the moments where they happen (Sig), and the scenes with a begin and an end.</summary>
    public partial class PokeRunner
    {
        private System.Action _dSignals; private string _sigScene; private readonly Dictionary<string, int> _sigSeen = new Dictionary<string, int>();

        private void Sig(string name, float strength = 1f, float side = 0f)
        {
            HapticSignals.Fire(name, strength, side);
            if (!_debug.Value) return;
            _sigSeen.TryGetValue(name, out int n); _sigSeen[name] = ++n;
            if (n <= 3 || n % 50 == 0) Log.LogInfo($"[Signal] {name} {strength:0.00}{(side != 0f ? side < 0f ? " left" : " right" : "")} (no. {n})");
        }

        private void SigBegin(string scene) { SigEnd(); _sigScene = scene; Sig(scene + "Begin"); }
        /// <summary>It is over (whoever says so first: the scene itself, or UpdateSignals because it was cut short).</summary>
        private void SigEnd(string scene = null) { if (_sigScene == null || scene != null && scene != _sigScene) return; string s = _sigScene; _sigScene = null; Sig(s + "End"); }

        /// <summary>LateUpdate, always.</summary>
        private void UpdateSignals()
        {
            if (!InLobbyNow || PlayerDriver.LocalPlayer == null) { HapticSignals.Clear(); SigEnd(); return; }
            if (_sigScene != null && !(_sigScene.StartsWith("Crush", System.StringComparison.Ordinal) ? _bCrush : _eating)) SigEnd();
            HapticSignals.HandOnYou = _petNear ? 1f : 0f;
            float hug = HapticSignals.Hug = Mathf.Clamp01(_hugW);
            HapticSignals.InLap = hug > 0f || _petLap && _lapOn ? 1f : 0f;
            HapticSignals.Carried = GpOn && _gpOnHer ? 1f : 0f;
            // enclosed: her closing hand, stuck between them, her lips, her mouth, her thighs; in the nest each side for itself, in the rhythm of the kneading
            float both = Mathf.Max(0.7f * _cageW, _bStuckOn ? 0.7f : 0f);
            if (_kiss == KissPhase.Trap) both = Mathf.Max(both, 0.3f + 0.6f * Mathf.Clamp01(_kissPullU));
            if (_eating) both = Mathf.Max(both, Mathf.Max(0.6f * _zoom, _blackout));
            foreach (var L in _life.Values) if (L.clampHeld && L.clampW > 0f) both = Mathf.Max(both, 0.7f * L.clampW);
            float left = both, right = both;
            if (_nestOn && _nestW > 0f)
            {
                float turn = 0.5f + 0.5f * Mathf.Sin(_kneadT * Mathf.PI * 2f * 0.8f);
                left = Mathf.Max(left, _nestW * Mathf.Max(0.5f, _kneadW2 * (1f - turn))); right = Mathf.Max(right, _nestW * Mathf.Max(0.5f, _kneadW * turn));
            }
            HapticSignals.PressLeft = Mathf.Clamp01(left); HapticSignals.PressRight = Mathf.Clamp01(right);
            float growl = 0f; var s = _growlSrc;
            if (s != null && s.isPlaying) growl = Mathf.Clamp01(s.volume) * (1f - Mathf.InverseLerp(s.minDistance, s.maxDistance * 0.5f, Vector3.Distance(PlayerDriver.GetCameraPosition(), s.transform.position)));
            HapticSignals.Growl = growl;
        }
    }
}
