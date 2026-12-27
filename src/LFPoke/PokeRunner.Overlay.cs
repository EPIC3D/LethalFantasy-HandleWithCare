using UnityEngine;

namespace LFPoke
{
    public partial class PokeRunner
    {
        // ---- full-screen overlays (darkness, fog, vignettes) on a canvas just under the game's dialogue box:
        // her lines and the game's menus stay readable over them. Immediate-mode like IMGUI: each repaint the
        // overlay code calls ODraw(), which takes the next pooled image; unused ones are hidden at the end.
        private Canvas _ovCanvas; private readonly System.Collections.Generic.List<UnityEngine.UI.RawImage> _ovImg = new System.Collections.Generic.List<UnityEngine.UI.RawImage>();
        private bool _ovUi, _ovRoute; private int _ovUsed; private float _ovCheckAt;

        // one throw in a per-frame step must not stop all the others (logged once per step)
        private static readonly System.Collections.Generic.HashSet<string> _errLogged = new System.Collections.Generic.HashSet<string>();
        private static void LogOnceErr(string what, System.Exception e) { if (_errLogged.Add(what)) Log.LogWarning($"[{what}] {e}"); }
        private static void Safe(string what, System.Action a) { long t0 = Perf.Now(); try { a(); } catch (System.Exception e) { LogOnceErr(what, e); } Perf.Add(what, t0); }

        // the per-frame steps as cached delegates (no new delegate every frame)
        private System.Action _dPrewarm, _dCups, _dCupsAt, _dCupHold, _dStone, _dRegrow, _dTiny, _dTinyPose, _dTinyPat, _dTinyHold, _dTinyPicked, _dFoursPose, _dFoursGaze, _dFootTalk, _dFoursBack, _dApplyHang, _dLieShape, _dGrowlTremble, _dListenHold, _dLogGround, _dStopChatter, _dTummyTuck, _dUnstickDialogueFace, _dUpdateAmulets, _dUpdateHat, _dUpdateLaunch, _dUpdateLife, _dUpdateNest, _dUpdateShoes, _dUpdateGarments, _dUpdateSolid, _dWatchCrotchTouch;

        private void OverlayBegin()
        {
            _ovUsed = 0; _ovRoute = false; MeshPick.Diag = _debug.Value;
            try
            {
                if (Time.unscaledTime >= _ovCheckAt)
                {
                    _ovCheckAt = Time.unscaledTime + 2f;
                    var dm = DialogueManager.Instance;
                    var dc = dm != null && dm.canvasGroup != null ? dm.canvasGroup.GetComponentInParent<Canvas>() : null;
                    if (dc != null) dc = dc.rootCanvas;
                    _ovUi = dc != null && dc.renderMode == RenderMode.ScreenSpaceOverlay;
                    if (_ovUi)
                    {
                        if (_ovCanvas == null)
                        {
                            var go = new GameObject("LFPokeOverlay"); DontDestroyOnLoad(go);
                            _ovCanvas = go.AddComponent<Canvas>(); _ovCanvas.renderMode = RenderMode.ScreenSpaceOverlay; _ovCanvas.overrideSorting = true;
                            Log.LogInfo($"[Overlay] under the dialogue box (its canvas order {dc.sortingOrder})");
                        }
                        _ovCanvas.sortingOrder = dc.sortingOrder - 1;
                    }
                }
                _ovRoute = _ovUi && _ovCanvas != null;
            }
            catch (System.Exception e) { _ovUi = false; Log.LogWarning("[Overlay] " + e.Message); }
        }

        private void OverlayEnd()
        {
            for (int i = _ovUsed; i < _ovImg.Count; i++) if (_ovImg[i] != null && _ovImg[i].gameObject.activeSelf) _ovImg[i].gameObject.SetActive(false);
            _ovRoute = false;
        }

        /// <summary>GUI.DrawTexture for the overlays (tinted by GUI.color, stretched): on the canvas when it's there.</summary>
        private void ODraw(Rect r, Texture t, ScaleMode mode = ScaleMode.StretchToFill)
        {
            if (!_ovRoute) { GUI.DrawTexture(r, t, mode); return; }
            if (t == null || GUI.color.a <= 0.001f) return;
            UnityEngine.UI.RawImage im;
            if (_ovUsed < _ovImg.Count) im = _ovImg[_ovUsed];
            else
            {
                var ig = new GameObject("img" + _ovImg.Count); ig.transform.SetParent(_ovCanvas.transform, false);
                im = ig.AddComponent<UnityEngine.UI.RawImage>(); im.raycastTarget = false;
                var rt = im.rectTransform; rt.anchorMin = rt.anchorMax = Vector2.zero; rt.pivot = Vector2.zero;
                _ovImg.Add(im);
            }
            _ovUsed++;
            if (!im.gameObject.activeSelf) im.gameObject.SetActive(true);
            if (im.transform.GetSiblingIndex() != _ovUsed - 1) im.transform.SetSiblingIndex(_ovUsed - 1);   // drawn in call order, like IMGUI (no reorder when it already is)
            im.texture = t; im.color = GUI.color;
            float sf = _ovCanvas.scaleFactor > 0f ? _ovCanvas.scaleFactor : 1f;
            im.rectTransform.anchoredPosition = new Vector2(r.x, Screen.height - r.y - r.height) / sf;
            im.rectTransform.sizeDelta = new Vector2(r.width, r.height) / sf;
        }
    }
}
