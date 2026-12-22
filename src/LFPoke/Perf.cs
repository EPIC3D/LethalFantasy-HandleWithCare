using System.Collections.Generic;
using System.Diagnostics;

namespace LFPoke
{
    /// <summary>Debug mode only: milliseconds per frame of each part of the mod, logged every 10 s (nested parts count in their outer ones too).</summary>
    internal static class Perf
    {
        internal static bool On;
        private static readonly Dictionary<string, (double ms, double max, int calls)> _acc = new Dictionary<string, (double, double, int)>();
        private static float _since = -1f; private static int _frames, _gc;

        internal static long Now() => On ? Stopwatch.GetTimestamp() : 0L;

        internal static void Add(string name, long t0)
        {
            if (!On || t0 == 0L) return;
            double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            _acc.TryGetValue(name, out var v);
            _acc[name] = (v.ms + ms, System.Math.Max(v.max, ms), v.calls + 1);
        }

        /// <summary>Once a frame.</summary>
        internal static void Frame(string doing)
        {
            if (!On) { _since = -1f; return; }
            float now = UnityEngine.Time.unscaledTime;
            if (_since < 0f) { _since = now; _frames = 0; _acc.Clear(); _gc = System.GC.CollectionCount(0); return; }
            _frames++;
            if (now - _since < 10f) return;
            float s = now - _since;
            var sb = new System.Text.StringBuilder($"[Perf] {_frames / s:F0} fps ({doing}), GC {System.GC.CollectionCount(0) - _gc}, ms per frame (max):");
            var list = new List<KeyValuePair<string, (double ms, double max, int calls)>>(_acc);
            list.Sort((a, b) => b.Value.ms.CompareTo(a.Value.ms));
            foreach (var kv in list) if (kv.Value.ms / _frames >= 0.01 || kv.Value.max >= 2) sb.Append($" {kv.Key} {kv.Value.ms / _frames:F2} ({kv.Value.max:F1}; {kv.Value.calls / s:F0}/s)");
            Plugin.Log.LogInfo(sb.ToString());
            _acc.Clear(); _frames = 0; _since = now; _gc = System.GC.CollectionCount(0);
        }
    }
}
