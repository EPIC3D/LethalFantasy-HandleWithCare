using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// The hint orb: looks like the game's Memory Orb in another colour and opens the same panel. What you have come across in the lobby it explains, for the rest it has a hint.
    /// What you have found is kept in a small file beside the settings.
    /// It is one of the game's own orbs (taken, pocketed, thrown and read as those are); left behind somewhere, it goes back to its place.
    /// </summary>
    public partial class PokeRunner
    {
        private const float OrbHue = 0.93f;   // rose (the game's: turquoise)
        private ConfigEntry<bool> _orbOn; private ConfigEntry<string> _orbAt;
        private void BindOrb(ConfigFile cfg)
        {
            _orbOn = cfg.Bind("Lobby", "HintOrb", true, "A rose-coloured orb in the lobby: hints for what you have not found yet, and how it works for what you have.");
            _orbAt = cfg.Bind("Lobby", "HintOrbPlace", "", "Its place, where it goes back to when you leave it behind: x, y, z in the lobby. Empty: beside the notice board.");
        }

        /// <summary>The game's menu is open, or you are reading an orb: clicks and keys are not for us.</summary>
        internal static bool InputTaken => PauseMenu.IsPaused || MemoryManager.IsActive;

        // ---------------------------------------------------------------- what you have found
        private static HashSet<string> _found; private static readonly HashSet<string> _foundNew = new HashSet<string>();
        private static string _foundFile; private static string FoundFile => _foundFile ??= Settings.PathOf(".found.txt");
        private static HashSet<string> FoundSet()
        {
            if (_found != null) return _found;
            _found = new HashSet<string>();
            try { if (File.Exists(FoundFile)) foreach (var l in File.ReadAllLines(FoundFile)) { string id = l.Trim().TrimStart('*'); if (id.Length == 0) continue; _found.Add(id); if (l.Trim()[0] == '*') _foundNew.Add(id); } }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Orb] found list: " + e.Message); }
            return _found;
        }

        /// <summary>You came across this (an id of OrbPages).</summary>
        internal static void Found(string id)
        {
            if (!FoundSet().Add(id)) return;
            _foundNew.Add(id); Plugin.Log.LogInfo($"[Orb] found: {id} ({_found.Count})"); FoundSave();
        }
        /// <summary>One id a line, a star before those you have not read about yet.</summary>
        private static void FoundSave()
        {
            try { File.WriteAllLines(FoundFile, FoundSet().OrderBy(x => x).Select(x => (_foundNew.Contains(x) ? "*" : "") + x)); } catch (System.Exception e) { Plugin.Log.LogWarning("[Orb] found list: " + e.Message); }
        }

        // ---------------------------------------------------------------- the orb
        private const float OrbLeft = 8f, OrbLies = 60f;   // you are this far from it, or it lies about for so many seconds: back to its place
        private Memory _orb; private ItemProperties _orbProps; private static Sprite _orbIcon; private Light _orbLight; private float _orbLook, _orbGlow, _orbLay; private bool _orbHome, _orbNone; private Vector3 _orbBase; private readonly List<Material> _orbMats = new List<Material>(); private System.Action _dOrb;

        /// <summary>Update, always.</summary>
        private void UpdateOrb()
        {
            if (!InLobbyNow)
            {   // (on the way out it may still be in your hand: the scene takes it along)
                if (OrbReading) { MemoryManager.Instance.active = false; try { GameUI.Instance.SetCanvasGroupAlpha(1f); } catch { } }
                if (_orb == null && _orbProps != null) OrbForget(); _orbNone = false; return;
            }
            if (!_orbOn.Value) { if (_orb != null && !OrbReading) { if (_orb.owner != null) _orb.Drop(_orb.owner); Destroy(_orb.gameObject); _orb = null; OrbForget(); } return; }
            if (_debug.Value && Input.GetKeyDown(KeyCode.Home) && !InputTaken) OrbHere();
            if (Time.unscaledTime > _orbLook)
            {
                _orbLook = Time.unscaledTime + 2f; bool place = OrbPlace(out var at); if (place) _orbBase = at;
                if (_orb == null && place && !_orbNone) { OrbForget(); OrbMake(); }   // (also when something has trodden on it)
                if (_orbProps != null) _orbProps.displayName = _foundNew.Count > 0 ? $"Hint Orb ({_foundNew.Count} new)" : "Hint Orb";
            }
            if (_orb == null) return;
            if (_orbLight != null) _orbLight.intensity = _orbGlow * (_foundNew.Count > 0 ? 1.6f + 0.6f * Mathf.Sin(Time.time * 4f) : 1f);   // something new in it: it pulses
            if (_orb.owner != null || _orb.parentTransform != null) { _orbHome = false; _orbLay = 0f; return; }
            if (_orbHome) { _orb.transform.SetPositionAndRotation(_orbBase + Vector3.up * 0.05f * Mathf.Sin(Time.time * 1.3f), Quaternion.Euler(0f, Time.time * 20f % 360f, 0f)); return; }
            _orbLay += Time.deltaTime; Vector3 p = _orb.transform.position;
            if (_orbLay > OrbLies || p.y < _orbBase.y - 30f || _orbLay > 2f && (p - PlayerDriver.GetPlayerPosition()).sqrMagnitude > OrbLeft * OrbLeft) { Log.LogInfo($"[Orb] left behind for {_orbLay:0} s: back to its place"); OrbGoHome(); }
        }

        private void OrbGoHome()
        {
            _orbHome = true; _orbLay = 0f; var b = _orb.rigidbody;
            if (!b.isKinematic) { b.velocity = Vector3.zero; b.angularVelocity = Vector3.zero; b.isKinematic = true; }
            _orb.transform.position = _orbBase;
        }

        private bool OrbPlace(out Vector3 at)
        {
            at = default;
            var p = _orbAt.Value.Split(','); var inv = System.Globalization.CultureInfo.InvariantCulture; const System.Globalization.NumberStyles F = System.Globalization.NumberStyles.Float;
            if (p.Length == 3 && float.TryParse(p[0], F, inv, out at.x) && float.TryParse(p[1], F, inv, out at.y) && float.TryParse(p[2], F, inv, out at.z)) return true;
            if (_orbBoard == null) _orbBoard = FindObjectsOfType<InteractBoard>().Select(b => b.transform.parent).FirstOrDefault(b => b != null && b.name.StartsWith("NoticeBoard_01", System.StringComparison.Ordinal));
            if (_orbBoard == null) return false;
            at = _orbBoard.TransformPoint(new Vector3(1.35f, 1.15f, 0.2f)); return true;   // the side away from the stone
        }
        private Transform _orbBoard;

        /// <summary>Debug, Home: it comes to where you look, an arm's length away, and stays there.</summary>
        private void OrbHere()
        {
            var cam = Camera.main; if (cam == null) return; Vector3 p = cam.transform.position + cam.transform.forward * 1.2f; var inv = System.Globalization.CultureInfo.InvariantCulture;
            _orbAt.Value = string.Format(inv, "{0:0.00}, {1:0.00}, {2:0.00}", p.x, p.y, p.z); _orbLook = 0f; if (_orb != null && _orb.owner == null) _orbHome = true; Log.LogInfo("[Orb] its place now: " + _orbAt.Value);
        }

        private static Color OrbTint(Color c)
        {
            Color.RGBToHSV(c, out _, out float s, out float v); if (s < 0.15f) return c;
            var n = Color.HSVToRGB(OrbHue, Mathf.Min(s, 0.75f), v, true); n.a = c.a; return n;
        }

        private void OrbMake()
        {
            var like = Resources.FindObjectsOfTypeAll<Memory>().FirstOrDefault(m => m != null && !m.gameObject.scene.IsValid());   // the prefab, not the one in the lobby
            if (like == null) { _orbNone = true; Log.LogWarning("[Orb] the game's Memory Orb isn't here: no hint orb"); return; }
            _orb = Instantiate(like.gameObject, _orbBase, Quaternion.identity).GetComponent<Memory>(); _orb.gameObject.name = "HWC.HintOrb"; _orb.memoryKeys = new string[0];
            _orbProps = Instantiate(like.properties); _orbProps.displayName = "Hint Orb"; _orbProps.descriptionText = "Hints for what you have not found yet, and how it works for what you have"; if (_orbIcon == null) _orbIcon = OrbIcon(like.properties.iconSprite); if (_orbIcon != null) _orbProps.iconSprite = _orbIcon; _orb.properties = _orbProps;
            foreach (var r in _orb.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++)
                {
                    if (ms[i] == null) continue; ms[i] = new Material(ms[i]); _orbMats.Add(ms[i]);
                    foreach (var n in new[] { "_BaseColor", "_Color", "_EmissionColor", "_FresnelColor" }) if (ms[i].HasProperty(n)) ms[i].SetColor(n, OrbTint(ms[i].GetColor(n)));
                }
                r.sharedMaterials = ms;
            }
            foreach (var ps in _orb.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main; var c = main.startColor;
                if (c.mode == ParticleSystemGradientMode.Color) main.startColor = OrbTint(c.color); else if (c.mode == ParticleSystemGradientMode.TwoColors) main.startColor = new ParticleSystem.MinMaxGradient(OrbTint(c.colorMin), OrbTint(c.colorMax));
            }
            _orbLight = _orb.passiveLight; if (_orbLight != null) { _orbLight.color = Color.HSVToRGB(OrbHue, 0.55f, 1f); _orbGlow = _orbLight.intensity; }
            OrbGoHome(); Log.LogInfo($"[Orb] here: {_orbBase}, found {FoundSet().Count(x => OrbPages.Any(p => p.id == x))} of {OrbPages.Length}, {_foundNew.Count} not read yet");
        }

        /// <summary>The game's icon in the orb's colour.</summary>
        private static Sprite OrbIcon(Sprite from)
        {
            if (from == null) return null; RenderTexture rt = null; var was = RenderTexture.active;
            try
            {
                var t = from.texture; var q = from.textureRect; rt = RenderTexture.GetTemporary(t.width, t.height, 0, RenderTextureFormat.ARGB32); Graphics.Blit(t, rt); RenderTexture.active = rt;
                var n = new Texture2D((int)q.width, (int)q.height, TextureFormat.RGBA32, false); n.ReadPixels(q, 0, 0); RenderTexture.active = was;
                var px = n.GetPixels(); for (int i = 0; i < px.Length; i++) { Color.RGBToHSV(px[i], out _, out float s, out float v); var c = Color.HSVToRGB(OrbHue, s * 0.8f, v); c.a = px[i].a; px[i] = c; }
                n.SetPixels(px); n.Apply(); return Sprite.Create(n, new Rect(0, 0, n.width, n.height), new Vector2(0.5f, 0.5f), from.pixelsPerUnit);
            }
            catch (System.Exception e) { Log.LogWarning("[Orb] icon: " + e.Message); return null; }
            finally { RenderTexture.active = was; if (rt != null) RenderTexture.ReleaseTemporary(rt); }
        }

        /// <summary>The orb itself is gone: what we made for it goes too.</summary>
        private void OrbForget()
        {
            _orbBoard = null; _orbLight = null; _orbHome = false;
            foreach (var m in _orbMats) if (m != null) Destroy(m); _orbMats.Clear();
            if (_orbProps != null) Destroy(_orbProps); _orbProps = null;
        }

        /// <summary>The button that reads it is also the one that touches: with her or the stone under it, it is for them.</summary>
        private bool OrbClickIsTouch()
        {
            if (HoverIcon != InteractableType.None) return true; var cam = Camera.main; var pl = PlayerDriver.LocalPlayer;
            return cam != null && pl != null && _stoneOn.Value && _stoneCol != null && _stoneCol.Raycast(ViewRay(cam, StoneMouse), out _, StoneReach(pl));
        }

        // ---------------------------------------------------------------- reading
        private static string[] _orbKeys; private static readonly List<string> _orbTexts = new List<string>();
        private static bool OrbReading => MemoryManager.IsActive && _orbKeys != null && ReferenceEquals(_mmKeys(MemoryManager.Instance), _orbKeys);
        private static readonly AccessTools.FieldRef<MemoryManager, string[]> _mmKeys = AccessTools.FieldRefAccess<MemoryManager, string[]>("keys");

        /// <summary>First what is new, then the hints, then what you know.</summary>
        private void OrbRead()
        {
            var found = FoundSet(); _orbTexts.Clear(); int known = OrbPages.Count(p => found.Contains(p.id));
            string Fill(string s) => s.Replace("{W}", _walkKey.Value.ToString()).Replace("{D}", _putDownKey.Value.ToString());
            string Known(OrbPage p, bool fresh) => $"<color=#ff8fc8><b>{p.title}</b></color>{(fresh ? "  <size=70%><color=#ffe08a>new</color></size>" : "")}\n\n{Fill(p.text)}";
            _orbTexts.Add($"<color=#ff8fc8><b>Notes on handling giantesses with care</b></color>\n\nThis orb was left here for whoever comes next. What you have found out, it explains. For the rest, it has a hint.\n\nFound: <b>{known}</b> of <b>{OrbPages.Length}</b>" + (known == OrbPages.Length ? "\n\nNothing is hidden from you any more. Look after them." : ""));
            foreach (var p in OrbPages) if (found.Contains(p.id) && _foundNew.Contains(p.id)) _orbTexts.Add(Known(p, true));
            foreach (var p in OrbPages) if (!found.Contains(p.id)) _orbTexts.Add($"<color=#9a8fa8><b>? ? ?</b></color>\n\n<i>{p.hint}</i>");
            foreach (var p in OrbPages) if (found.Contains(p.id) && !_foundNew.Contains(p.id)) _orbTexts.Add(Known(p, false));
            if (_foundNew.Count > 0) { _foundNew.Clear(); FoundSave(); } _orbKeys = new string[_orbTexts.Count]; _orb.memoryKeys = _orbKeys; Log.LogInfo($"[Orb] you look into it: {known} of {OrbPages.Length}");
        }

        [HarmonyPatch]
        internal static class OrbPatches
        {
            [HarmonyPrefix, HarmonyPatch(typeof(Memory), nameof(Memory.OnUseInteract))]
            private static void Read(Memory __instance) { var me = Instance; if (me != null && !(me._orb is null) && me._orb == __instance) me.OrbRead(); }

            [HarmonyPostfix, HarmonyPatch(typeof(Memory), nameof(Memory.CanUseInteract))]
            private static void Can(Memory __instance, ref bool __result)
            {
                var me = Instance; if (!__result || me == null || me._orb is null || me._orb != __instance) return;
                try { if (me.OrbClickIsTouch()) __result = false; } catch { }
            }

            [HarmonyPrefix, HarmonyPatch(typeof(MemoryManager), "UpdateDialogue")]
            private static bool OurText(MemoryManager __instance)
            {
                var k = _mmKeys(__instance); if (_orbKeys == null || !ReferenceEquals(k, _orbKeys) || __instance.index < 0 || __instance.index >= _orbTexts.Count) return true;
                __instance.textMesh.text = $"{_orbTexts[__instance.index]}\n\n{__instance.index + 1}/{k.Length}"; return false;
            }
        }
    }
}
