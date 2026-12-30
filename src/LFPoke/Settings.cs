using System;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;

namespace LFPoke
{
    /// <summary>
    /// The files in BepInEx/config: HandleWithCare.cfg, .found.txt, .potions.txt. BepInEx itself would name the settings after the GUID, as it was up to 0.11.0; files under the old names are renamed once, so nobody loses anything.
    /// </summary>
    internal static class Settings
    {
        internal const string Name = "HandleWithCare", OldName = "com.epicopy.lfpoke";

        /// <summary>The path of one of our files. There is only one under the old name: it is renamed; if that can't be done, the old one is used on.</summary>
        internal static string PathOf(string end)
        {
            string file = Path.Combine(Paths.ConfigPath, Name + end), old = Path.Combine(Paths.ConfigPath, OldName + end);
            if (File.Exists(file) || !File.Exists(old)) return file;
            try { File.Move(old, file); Plugin.Log.LogInfo($"[Settings] {OldName}{end} is now {Name}{end}"); return file; }
            catch (Exception e) { Plugin.Log.LogWarning($"[Settings] {OldName}{end} could not be renamed, it is used as it is: {e.Message}"); return old; }
        }

        /// <summary>Opens the settings and puts them in the place of the plugin's own Config: other mods look there (the Mod Menu lists them, the Gamepad mod reads our keys).</summary>
        internal static ConfigFile Open(BaseUnityPlugin plugin)
        {
            try
            {
                var own = typeof(BaseUnityPlugin).GetField("<Config>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
                if (own == null) { Plugin.Log.LogWarning("[Settings] another BepInEx: the settings stay in " + OldName + ".cfg"); return plugin.Config; }
                var cfg = new ConfigFile(PathOf(".cfg"), false, plugin.Info.Metadata); own.SetValue(plugin, cfg); return cfg;
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Settings] the settings stay in " + OldName + ".cfg: " + e.Message); return plugin.Config; }
        }
    }
}
