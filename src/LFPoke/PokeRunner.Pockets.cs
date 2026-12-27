using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Bottles, cups and food you took are in the game's own item bar: each on a free place of it, with a picture of its own. You change over to one as always (wheel, number
    /// keys): then it is in your hand. The game itself knows nothing of them (for it these places are empty), so nothing of this gets into a mission; leaving the lobby puts everything back.
    /// </summary>
    public partial class PokeRunner
    {
        private readonly Dictionary<int, Held> _bag = new Dictionary<int, Held>();   // put away, by its place in the bar
        private int _bagSlot = -1;   // the place of the one in your hand
        private readonly List<int> _bagShown = new List<int>(); private static readonly Dictionary<string, Sprite> BagIcons = new Dictionary<string, Sprite>();

        private static InventoryDriver BagOf(PlayerDriver pl) { var inv = pl != null ? pl.inventoryDriver : null; return inv != null && inv.grabbableItems != null && inv.grabbableItems.Count > 0 ? inv : null; }
        /// <summary>A free place: the one you have in hand if it is free, else the first one; -1: none.</summary>
        private int BagFree(InventoryDriver inv)
        {
            bool Free(int i) => i >= 0 && i < inv.grabbableItems.Count && inv.grabbableItems[i] == null && !_bag.ContainsKey(i) && !(_cuMine != null && _bagSlot == i);
            if (Free(inv.currentHeldItemIndex)) return inv.currentHeldItemIndex;
            for (int i = 0; i < inv.grabbableItems.Count; i++) if (Free(i)) return i;
            return -1;
        }
        private bool BagRoom() { var inv = BagOf(PlayerDriver.LocalPlayer); return inv == null ? _cuMine == null : BagFree(inv) >= 0; }

        /// <summary>Taken just now: into your hand, or (it is full) onto a free place.</summary>
        private void BagTake(Held h)
        {
            var inv = BagOf(PlayerDriver.LocalPlayer); int at = inv != null ? BagFree(inv) : -1;
            if (inv == null || at == inv.currentHeldItemIndex && _cuMine == null) { _cuMine = h; _bagSlot = at; return; }
            if (at < 0) { CupBack(ref h, null); return; }   // (the last free place has just been filled)
            _bag[at] = h; h.copy.SetActive(false); Log.LogInfo($"[Cup] {h.name}: place {at + 1} of your items");
        }

        /// <summary>While you carry her the game's items are locked, and changing over with them: among ours (and to an empty hand) it still goes, with the same keys.</summary>
        private void BagSwitch(PlayerDriver pl, InventoryDriver inv)
        {
            if (!TinyInArms || PourOn || _pgAt >= 0f || InputTaken || inv.disableActiveInventoryUsage <= 0 || pl.controller.IsInputDisabled) return;
            int n = Mathf.Min(inv.grappableItemsLimit, inv.grabbableItems.Count), was = inv.currentHeldItemIndex, to = -1; bool Ours(int i) => inv.grabbableItems[i] == null;
            float roll = KiriInputManager.Instance != null ? KiriInputManager.Instance.GetInventoryScroll() : 0f;
            if (roll != 0f) { int d = roll > 0f ? 1 : -1; for (int i = 1; i < n && to < 0; i++) { int k = ((was + d * i) % n + n) % n; if (Ours(k)) to = k; } }
            for (int i = 0; i < 10 && i < n; i++) if (Input.GetKeyDown(i == 9 ? KeyCode.Alpha0 : KeyCode.Alpha1 + i) && Ours(i)) to = i;
            if (to < 0 || to == was) return;
            GameUI.Instance.ClearSelected(was); inv.currentHeldItemIndex = to; inv.heldItem = null; GameUI.Instance.SetSelected(to);   // (what the game had in your hand is in its place already, put away)
        }

        /// <summary>Update, before anything is taken or given.</summary>
        private void BagTick(PlayerDriver pl)
        {
            var inv = BagOf(pl); if (inv == null) { BagIconsTick(); return; }
            if (_cuMine != null || _bag.Count > 0) { BagOpen(inv); BagSwitch(pl, inv); }
            int idx = inv.currentHeldItemIndex;
            if (_cuMine == null) _bagSlot = -1; else if (_bagSlot < 0) _bagSlot = idx;
            foreach (int k in _bag.Keys.ToList())
            {
                var h = _bag[k]; if (h.copy == null || h.thing == null) { _bag.Remove(k); if (h.copy != null) Destroy(h.copy); continue; }
                if (k < inv.grabbableItems.Count && inv.grabbableItems[k] == null) continue;
                _bag.Remove(k); int to = BagFree(inv);   // the game has put something of its own there
                if (to >= 0) _bag[to] = h; else { Held x = h; CupBack(ref x, pl.transform.position); }
            }
            if (_cuMine != null && !PourOn && (_bagSlot != idx || inv.grabbableItems[idx] != null))
            {   // you changed over to something else
                int at = _bagSlot; if (at >= inv.grabbableItems.Count || inv.grabbableItems[at] != null || _bag.ContainsKey(at)) { _bagSlot = -1; at = BagFree(inv); }
                if (at < 0) CupBack(ref _cuMine, pl.transform.position); else { _cuMine.copy.SetActive(false); _bag[at] = _cuMine; _cuMine = null; }
                _bagSlot = -1; _cuAimAt = 0f;
            }
            if (_cuMine == null && !PourOn && !_hcOn && !GpOn && pl.playerScale.GetModifiedValue >= 0.7f && _bag.TryGetValue(idx, out var mine) && inv.grabbableItems[idx] == null) { _bag.Remove(idx); _cuMine = mine; _bagSlot = idx; mine.copy.SetActive(true); _cuAimAt = 0f; BagSound(mine, true, 0.25f); }
            BagIconsTick();
        }

        /// <summary>The lobby keeps the item bar hidden and locked until you have been near a Memory Orb: with something of ours in it, the same as the orb does then.</summary>
        private static void BagOpen(InventoryDriver inv)
        {
            var bar = GameUI.Instance != null && GameUI.Instance.itemSlotprefab != null ? GameUI.Instance.itemSlotprefab.transform.parent : null; if (bar == null || bar.gameObject.activeSelf) return;
            bar.gameObject.SetActive(true); if (inv.disableActiveInventoryUsage > 0) inv.RenableActiveItemUsage(disablePassive: true, hideHeldItem: true);
            foreach (var m in FindObjectsOfType<Memory>()) HarmonyLib.Traverse.Create(m).Field("enabledItemUsage").SetValue(true);   // (or the orbs would unlock it a second time, while it is locked for something else)
            Log.LogInfo($"[Cup] the item bar is on (locks left: {inv.disableActiveInventoryUsage})");
        }

        /// <summary>Out of the lobby: everything back to where it stood.</summary>
        private void BagBack() { foreach (var h in _bag.Values.ToList()) { Held x = h; CupBack(ref x, null); } _bag.Clear(); _bagSlot = -1; BagIconsTick(); }

        /// <summary>Bottles sound of glass, as the game's own potions do.</summary>
        private static void BagSound(Held h, bool up, float loud = 0.5f)
        {
            if (h == null || !h.name.StartsWith("Potion_", System.StringComparison.Ordinal)) return; var pl = PlayerDriver.LocalPlayer;
            try { if (pl != null) pl.cameraAudioSFX.PlayAudioOneshot(up ? SoundType.ItemGlassGrab : SoundType.ItemGlassDrop, loud); } catch (System.Exception e) { Log.LogWarning("[Cup] sound: " + e.Message); }
        }

        // ---------------------------------------------------------------- their pictures
        private void BagIconsTick()
        {
            var ui = GameUI.Instance; var slots = ui != null ? ui.itemSlotsUI : null; if (slots == null) { _bagShown.Clear(); return; }
            for (int i = _bagShown.Count - 1; i >= 0; i--)
            {
                int k = _bagShown[i]; if (_bag.ContainsKey(k) || _cuMine != null && _bagSlot == k) continue;
                _bagShown.RemoveAt(i); if (k < slots.Count && slots[k] != null && slots[k].item == null) { slots[k].itemImage.enabled = false; slots[k].SetFocus(); }
            }
            foreach (var kv in _bag) BagIconShow(slots, kv.Key, kv.Value);
            if (_cuMine != null && _bagSlot >= 0) BagIconShow(slots, _bagSlot, _cuMine);
        }
        private void BagIconShow(List<ItemSlotUI> slots, int k, Held h)
        {
            if (k >= slots.Count || slots[k] == null || slots[k].item != null) return;
            var s = BagIcon(h); var im = slots[k].itemImage; if (im == null || im.enabled && im.sprite == s) return;
            im.sprite = s; im.enabled = s != null; slots[k].SetFocus(); if (!_bagShown.Contains(k)) _bagShown.Add(k);
        }

        private static Sprite BagIcon(Held h)
        {
            if (BagIcons.TryGetValue(h.name, out var s) && (s != null || s is null)) return s;   // (none to be had: not tried again every frame)
            try { s = BagPhoto(h); } catch (System.Exception e) { Log.LogWarning("[Cup] picture: " + e.Message); s = null; }
            if (s == null) try { s = ItemsManager.Instance.itemSpawnList.spawnList.Select(x => x.item).FirstOrDefault(x => x != null && x.iconSprite != null && (h.food ? x.isFoodItem : x.isPotionItem))?.iconSprite; } catch { }   // the game's own, for want of better
            BagIcons[h.name] = s; return s;
        }

        /// <summary>A photo of it, high above the world. Whatever is behind it there (sky, haze) is cut away along its own outline.</summary>
        private static Sprite BagPhoto(Held h)
        {
            const int N = 192; var from = h.copy.GetComponent<MeshFilter>(); var mesh = from.sharedMesh; Vector3 far = new Vector3(0f, 2000f, 0f);
            var o = new GameObject("HWC.Photo"); var c = new GameObject("HWC.PhotoCam"); var l = new GameObject("HWC.PhotoLight"); RenderTexture rt = null; var was = RenderTexture.active; Texture2D a = null, e = null; bool fog = RenderSettings.fog;
            try
            {
                var mats = h.copy.GetComponent<MeshRenderer>().sharedMaterials; o.AddComponent<MeshFilter>().sharedMesh = mesh; o.AddComponent<MeshRenderer>().sharedMaterials = mats;
                Vector3 size = Vector3.Scale(mesh.bounds.size, h.size); float big = Mathf.Max(0.001f, size.magnitude), k = 1f / big; o.transform.localScale = h.size * k; o.transform.rotation = Quaternion.Euler(0f, 30f, 0f);
                o.transform.position = far - o.transform.rotation * Vector3.Scale(mesh.bounds.center, h.size * k);
                var cam = c.AddComponent<Camera>(); cam.enabled = false; cam.orthographic = true; cam.orthographicSize = 0.52f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 4f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; cam.allowHDR = false;
                c.transform.position = far + new Vector3(0f, 0.35f, -2f); c.transform.LookAt(far);
                var more = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam); more.renderPostProcessing = false; more.volumeLayerMask = 0;
                var li = l.AddComponent<Light>(); li.type = LightType.Point; li.range = 8f; li.intensity = 6f; l.transform.position = far + new Vector3(-1f, 1.2f, -1.6f);
                rt = RenderTexture.GetTemporary(N, N, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt; RenderSettings.fog = false;
                Texture2D Shot() { cam.Render(); RenderTexture.active = rt; var t = new Texture2D(N, N, TextureFormat.RGBA32, false); t.ReadPixels(new Rect(0, 0, N, N), 0, 0); RenderTexture.active = was; return t; }
                a = Shot(); o.SetActive(false); e = Shot(); o.SetActive(true); Color[] p = a.GetPixels(), q = e.GetPixels();   // (the second one without it: what is behind)
                float[] cut = null; string how = "outline"; try { cut = BagOutline(mesh, o.transform, cam, N); } catch (System.Exception x) { Log.LogInfo($"[Cup] no outline of {h.name}: {x.Message}"); }
                if (cut == null || cut.Count(x => x > 0.9f) < N * N / 60) { cut = BagDiffers(p, q, N); how = "difference"; }
                cam.targetTexture = null; float top = 0f, seen = 0f; int solid = 0;
                for (int i = 0; i < p.Length; i++) if (cut[i] > 0.9f) { solid++; top = Mathf.Max(top, p[i].maxColorComponent); seen += Mathf.Abs(p[i].r - q[i].r) + Mathf.Abs(p[i].g - q[i].g) + Mathf.Abs(p[i].b - q[i].b); }
                seen /= Mathf.Max(1, solid); bool ok = solid > N * N / 60 && solid < N * N * 0.95f && top > 0.03f && seen > 0.02f;
                Log.LogInfo($"[Cup] picture of {h.name} ({how}): {100f * solid / (N * N):0} % filled, brightest {top:0.00}, against the background {seen:0.00}, {string.Join("+", mats.Where(m => m != null).Select(m => m.shader.name))}{(ok ? "" : ": no good, the game's own instead")}"); if (!ok) return null;
                float up = Mathf.Clamp(0.95f / top, 1f, 8f); for (int i = 0; i < p.Length; i++) p[i] = new Color(Mathf.Min(1f, p[i].r * up), Mathf.Min(1f, p[i].g * up), Mathf.Min(1f, p[i].b * up), cut[i]);   // (taken at night: brighter)
                var n = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "HWC." + h.name, wrapMode = TextureWrapMode.Clamp }; n.SetPixels(p); n.Apply();
                return Sprite.Create(n, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
            }
            finally { RenderSettings.fog = fog; RenderTexture.active = was; if (rt != null) RenderTexture.ReleaseTemporary(rt); if (a != null) Destroy(a); if (e != null) Destroy(e); o.SetActive(false); l.SetActive(false); Destroy(o); Destroy(c); Destroy(l); }
        }

        /// <summary>The game keeps these meshes only on the graphics card: fetched back from there.</summary>
        private static Mesh BagMeshCopy(Mesh mesh)
        {
            var c = new Mesh { indexFormat = mesh.indexFormat };
            try
            {
                c.SetVertexBufferParams(mesh.vertexCount, mesh.GetVertexAttributes());
                for (int i = 0; i < mesh.vertexBufferCount; i++) using (var b = mesh.GetVertexBuffer(i)) { var d = new byte[b.count * b.stride]; b.GetData(d); c.SetVertexBufferData(d, 0, 0, d.Length, i); }
                using (var b = mesh.GetIndexBuffer()) { var d = new byte[b.count * b.stride]; b.GetData(d); c.SetIndexBufferParams(b.count, mesh.indexFormat); c.SetIndexBufferData(d, 0, 0, d.Length); }
                c.subMeshCount = mesh.subMeshCount; for (int i = 0; i < mesh.subMeshCount; i++) c.SetSubMesh(i, mesh.GetSubMesh(i));
                return c;
            }
            catch { Destroy(c); throw; }
        }

        /// <summary>Without its mesh: what looks different with it and without it; everything the background can't get to from the edge of the picture is it.</summary>
        private static float[] BagDiffers(Color[] p, Color[] q, int n)
        {
            var back = new bool[n * n]; var next = new Stack<int>();
            void Go(int x, int y) { if (x < 0 || y < 0 || x >= n || y >= n) return; int i = y * n + x; if (back[i] || Mathf.Abs(p[i].r - q[i].r) + Mathf.Abs(p[i].g - q[i].g) + Mathf.Abs(p[i].b - q[i].b) > 0.05f) return; back[i] = true; next.Push(i); }
            for (int i = 0; i < n; i++) { Go(i, 0); Go(i, n - 1); Go(0, i); Go(n - 1, i); }
            while (next.Count > 0) { int i = next.Pop(), x = i % n, y = i / n; Go(x - 1, y); Go(x + 1, y); Go(x, y - 1); Go(x, y + 1); }
            return back.Select(b => b ? 0f : 1f).ToArray();
        }

        /// <summary>How much of each pixel it covers (0..1), worked out from its triangles, two by two points a pixel.</summary>
        private static float[] BagOutline(Mesh mesh, Transform on, Camera cam, int n)
        {
            Mesh own = null; Vector3[] v; int[] t; try { var from = mesh.isReadable ? mesh : own = BagMeshCopy(mesh); v = from.vertices; t = from.triangles; } finally { if (own != null) Destroy(own); }
            int m = n * 2; var hit = new bool[m * m]; var q = new Vector2[v.Length];
            for (int i = 0; i < v.Length; i++) { Vector3 w = cam.WorldToViewportPoint(on.TransformPoint(v[i])); q[i] = new Vector2(w.x * m, w.y * m); }
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Vector2 a = q[t[i]], b = q[t[i + 1]], c = q[t[i + 2]]; float area = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x); if (Mathf.Abs(area) < 1e-6f) continue;
                int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)))), x1 = Mathf.Min(m - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)))), y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y)))), y1 = Mathf.Min(m - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = x + 0.5f, py = y + 0.5f, u = ((b.x - px) * (c.y - py) - (b.y - py) * (c.x - px)) / area, w = ((c.x - px) * (a.y - py) - (c.y - py) * (a.x - px)) / area;
                        if (u >= -1e-4f && w >= -1e-4f && u + w <= 1.0001f) hit[y * m + x] = true;
                    }
            }
            var o = new float[n * n];
            for (int y = 0; y < m; y++) for (int x = 0; x < m; x++) if (hit[y * m + x]) o[y / 2 * n + x / 2] += 0.25f;
            return o;
        }
    }
}
