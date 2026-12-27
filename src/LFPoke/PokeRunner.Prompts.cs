using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Everything we tell about keys looks like the game's own prompts and stands in the same place, one line under the other; never two lines
    /// for the same key. In her hand (the menu) the game shows no prompts: there the line is ours, in the game's lettering, at the bottom.
    /// </summary>
    public partial class PokeRunner
    {
        internal static string PressLine(string key, string text) => string.Format(Localization.GetString("GAMEPLAY_PRESS"), key) + ": " + text;

        /// <summary>What E does with cups and bottles right now (null: nothing).</summary>
        private string CupLine()
        {
            if (!_cuMay || InputTaken || PourOn) return null;
            string ba = BarrelLine(); if (ba != null) return ba;
            if (_bkAim != null) return "Read";
            if (_cuMine == null) return _bseOn ? "Stand up" : _cuAim != null ? "Take it" : NbCan() || BedSleepCan() ? "Sleep" : BedSitCan() ? "Sit down beside her" : null;
            string what = _cuMine.food ? "the food" : _cuMine.name.StartsWith("Potion_", System.StringComparison.Ordinal) ? "the potion" : "the cup";
            return _cuPour ? "Pour the potion on her" : _cuGive ? KnCool && _cuMine.name.StartsWith("Potion_", System.StringComparison.Ordinal) ? "She needs a moment first" : "Give her " + what : _cuAim != null ? "Take that one too" : _cuItem ? null : "Put " + what + " down";   // (the game's own things first)
        }

        [HarmonyPatch]
        internal static class PromptPatches
        {
            [HarmonyPostfix, HarmonyPriority(Priority.Last), HarmonyPatch(typeof(InteractionDriver), nameof(InteractionDriver.GetTargetItemPrompt))]
            private static void All(ref string __result)
            {
                try
                {
                    var me = Instance; if (me == null || !InLobbyNow) return;
                    string cup = me.CupLine(); if (cup == null) return;
                    string mine = PressLine("E", cup), key = PressLine("E", "");
                    var rest = string.IsNullOrEmpty(__result) ? new string[0] : __result.Split('\n').Where(l => !l.StartsWith(key)).ToArray();
                    me._gpAsked = -9;   // (E is for the cup now, not for her palms)
                    __result = string.Join("\n", rest.Append(mine));
                }
                catch { }
            }

            // the same key takes the game's own things: not in the frame it was for a cup
            [HarmonyPrefix, HarmonyPatch(typeof(InteractionDriver), nameof(InteractionDriver.OnParentUpdate))]
            private static bool CupFirst()
            {
                var me = Instance; if (me == null) return true;
                return !(me._cuUsed == Time.frameCount || EDown() && InLobbyNow && me.CupLine() != null);
            }
        }

        // ---------------------------------------------------------------- "E", or whatever else the game takes for it (another key, a button of a gamepad)
        private static float _eRaw = -9f;
        /// <summary>The game notices the key a frame later than Unity does: as long as it is the real E, only Unity counts (or one press would be two).</summary>
        private static bool EDown()
        {
            if (Input.GetKeyDown(KeyCode.E)) { _eRaw = Time.unscaledTime; return true; }
            if (Input.GetKey(KeyCode.E) || Input.GetKeyUp(KeyCode.E)) { _eRaw = Time.unscaledTime; return false; }
            if (Time.unscaledTime - _eRaw < 0.25f) return false;
            try { return KiriInputManager.Instance != null && KiriInputManager.Instance.GetKeyDown(KiriKey.Interact); } catch { return false; }
        }
        private static bool EHeld()
        {
            if (Input.GetKey(KeyCode.E)) return true;
            try { return KiriInputManager.Instance != null && KiriInputManager.Instance.GetKey(KiriKey.Interact); } catch { return false; }
        }

        // ---------------------------------------------------------------- in the menu
        private Canvas _mpCanvas; private TextMeshProUGUI _mpText; private System.Action _dMenuPrompt;
        private void MenuPrompt()
        {
            var ls = LevelSelect.Instance; bool on = ls != null && PutDownReady(out _, out _) && ls.canvas.enabled;
            if (!on) { if (_mpCanvas != null && _mpCanvas.enabled) _mpCanvas.enabled = false; return; }
            var like = GameUI.Instance != null ? GameUI.Instance.targetItemPromptTextMesh : null; if (like == null) return;
            if (_mpCanvas == null)
            {
                var o = new GameObject("HWC.MenuPrompt"); DontDestroyOnLoad(o); _mpCanvas = o.AddComponent<Canvas>(); _mpCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var t = new GameObject("text"); t.transform.SetParent(o.transform, false); _mpText = t.AddComponent<TextMeshProUGUI>(); _mpText.raycastTarget = false;
                var rt = _mpText.rectTransform; rt.anchorMin = new Vector2(0f, 0f); rt.anchorMax = new Vector2(1f, 0f); rt.pivot = new Vector2(0.5f, 0f); rt.anchoredPosition = new Vector2(0f, 14f); rt.sizeDelta = new Vector2(0f, 70f);
            }
            var root = like.canvas != null ? like.canvas.rootCanvas : null;
            _mpCanvas.scaleFactor = root != null && root.scaleFactor > 0f ? root.scaleFactor : Screen.height / 1080f;
            var menu = ls.hideCanvas.rootCanvas; _mpCanvas.sortingOrder = Mathf.Min(32000, Mathf.Max(menu != null ? menu.sortingOrder : 0, ls.hideCanvas.sortingOrder, ls.canvas.sortingOrder) + 1);
            if (_mpText.font != like.font) _mpText.font = like.font;
            if (_mpText.fontSharedMaterial != like.fontSharedMaterial) _mpText.fontSharedMaterial = like.fontSharedMaterial;
            _mpText.fontSize = like.fontSize; _mpText.fontStyle = like.fontStyle; _mpText.color = like.color; _mpText.alignment = TextAlignmentOptions.Bottom;
            string s = PressLine(_putDownKey.Value.ToString(), "Put me down"); if (_mpText.text != s) _mpText.text = s;
            _mpCanvas.enabled = true;
        }
    }
}
