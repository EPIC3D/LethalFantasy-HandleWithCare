using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace LFPoke
{
    public partial class PokeRunner
    {
        // ---------------------------------------------------------------- debug: which face event is up (eye / mouth override)
        private static readonly Dictionary<object, string> _faceNow = new Dictionary<object, string>();
        private static bool _faceTrackTried;

        private static void HookFaceTrack(Giantess g)
        {
            if (_faceTrackTried || g?.expressionManager == null) return;
            _faceTrackTried = true;
            try
            {
                var t = g.expressionManager.eyeOverride.GetType();
                var h = new Harmony("com.epicopy.lfpoke.facetrack");
                foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                {
                    var ps = m.GetParameters();
                    if (m.Name == "SetEvent" && ps.Length >= 1 && ps[0].ParameterType == typeof(string))
                        h.Patch(m, prefix: new HarmonyMethod(typeof(PokeRunner).GetMethod(nameof(OnFaceSet), BindingFlags.NonPublic | BindingFlags.Static)));
                    else if ((m.Name == "ClearEvent" || m.Name == "ClearBehaviour") && ps.Length == 0)
                        h.Patch(m, prefix: new HarmonyMethod(typeof(PokeRunner).GetMethod(nameof(OnFaceClear), BindingFlags.NonPublic | BindingFlags.Static)));
                }
                Plugin.Log?.LogInfo($"[Face] tracking {t.Name}.SetEvent for the F8 panel");
            }
            catch (Exception e) { Plugin.Log?.LogWarning($"[Face] tracking failed: {e.Message}"); }
        }
        private static void OnFaceSet(object __instance, string __0) { if (__instance != null) _faceNow[__instance] = __0; }
        private static void OnFaceClear(object __instance) { if (__instance != null) _faceNow.Remove(__instance); }
        private static string FaceNow(Giantess g)
        {
            try
            {
                var em = g.expressionManager;
                string e = _faceNow.TryGetValue(em.eyeOverride, out var a) ? a : "-";
                string mo = _faceNow.TryGetValue(em.mouthOverride, out var b) ? b : "-";
                return $"{e} / {mo}";
            }
            catch { return "?"; }
        }
    }
}
