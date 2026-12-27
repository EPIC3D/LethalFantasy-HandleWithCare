using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// The books and scrolls in the lobby can be read (E): notes of somebody who tried the bottles, as riddles. The bottles are told by how they look, never by name. One kind of book always says the same,
    /// and its cover has, where there is one, the colour of the bottle it is about. Shown on the Memory Orb's panel, the same way as the hint orb (PokeRunner.Orb.cs).
    /// </summary>
    public partial class PokeRunner
    {
        private ConfigEntry<bool> _bookOn;
        private void BindBooks(ConfigFile cfg) => _bookOn = cfg.Bind("Lobby", "Books", true, "The books and scrolls in the lobby can be read: somebody's notes on the bottles.");

        /// <summary>of: the model; text: one page. (The looks are those of the game's models Potion_01 to 12.)</summary>
        private static readonly (string of, string title, string text)[] BookPages =
        {
            ("Book_06", "The green ones, long neck or short", "She read the label aloud, quite serious. There is no label on either of them.\n\nThen her shoulders began to shake. I had not said anything funny. I never do.\n\n<i>Note: do not attempt a conversation for the next half minute.</i>"),
            ("Book_09", "The red one, like a funnel upside down", "First attempt. One bottle, and the chair was too low for her. I wrote down: <i>success</i>.\n\nThen I looked up, and wrote down: <i>ceiling</i>.\n\nShe asked whether I would like to be carried. I have not decided yet."),
            ("Book_11", "The square one, colour of plums", "We ran out of candles on the third day.\n\nWe have not needed any since. She only complains that she can't sleep with herself in the room."),
            ("Book_07", "The round purple one", "Results are missing. She said she would only sit down for a moment.\n\n<i>Second trial.</i> The same. I should have made sure there was a bed nearby. My coat is under her head now, and I am cold."),
            ("Book_07", "The same, on a sentimental evening", "She had emptied the black square bottle just before. She did find the bed.\n\nShe also found that it was too wide for one, and looked at me until I put the pen aw"),
            ("Book_05", "The little brown one", "I asked her to walk to the well and back, to have something to measure.\n\nShe was back before I had found the ink.\n\nI asked her to do it slowly. She tried. It looked worse."),
            ("Book_15", "The small blue one", "I thought she had left without a word. It took me an hour to hear her.\n\nShe now lives in the pocket with the good pencil. She says that the pencil is the better company.\n\n<i>Mind where you step. Mind it more than usual.</i>"),
            ("Book_04", "The pale violet one, with the long neck", "A small sound, every few seconds. She apologised for each.\n\nThe sound is not the strange part. I measured her between two of them, and again right after one. I have thrown the ruler away."),
            ("Book_08", "Violet, then red", "Never both at once, I wrote on the door. So she did both at once.\n\nThis time she did not go back to where she was after each little sound. Each one kept what it took.\n\nWe counted. Then we went outside. Then I went further outside."),
            ("Book_10", "The slate grey one", "The dullest bottle on the table. I nearly threw it out.\n\nMy notes say that her hair is red. My notes say that her hair is green. My notes are all correct.\n\n<i>Never judge a bottle by its glass.</i>"),
            ("Book_13", "The black square one", "It looks like poison. I took every precaution.\n\nShe looked at me for a long while. Then she said I had nice handwriting. Nobody has ever said that. Nobody could.\n\n<i>Her pulse: quick. Mine: not relevant to the experiment.</i>"),
            ("Book_14", "Black, then red", "One of them makes her fond of you. The other makes her able to do something about it.\n\nI am writing this from up here. She is not going to put me down. I have asked."),
            ("Book_12", "The thin orange one", "Stand to the side of her. Not in front of her. TO THE SIDE.\n\nI am writing this with a pencil twice my length.\n\n<i>Later: it passes. It is not her who changes. I should have put that first.</i>"),
            ("Book_12", "Afterwards, and the black square one", "She was sorry about it, naturally. She was a good deal more than sorry, as she had tasted the black square one as well.\n\nHer palms are warm. I may be some time."),
            ("Scroll_03", "Grey and plum", "The dull grey one and the plum-coloured one. Alone: pretty. Together: we don't do this indoors any more.\n\nThe neighbours thought it was a holiday. We have no neighbours. I don't know who was clapping."),
            ("Scroll_01", "On spilling", "She doesn't have to drink it. I found out by stumbling.\n\nWhat takes ten sips takes one bath, and does it harder. I have repeated it with every bottle on the table. She has asked me to stop stumbling."),
            ("Scroll_01", "On spilling the red one", "Do not spill the red one while she fits into your hand.\n\nThe smaller she is, the worse it gets. Yes, I know how that sounds.\n\nWe have moved the laboratory. There was not much choice, really. There was not much laboratory, either."),
            ("Scroll_01", "The round red-brown one", "Monday: she laughed. Tuesday: she shone. Wednesday I needed a ladder.\n\nIt is the same bottle. I am sure it is the same bottle. I believe it is doing this on purpose."),
            ("Book_12", "About the crates", "One crate, to look her in the eye. That was Monday.\n\nTwo crates by Wednesday. She said I needn't shout, she could hear me perfectly well. I was not shouting. I was asking her to hold the crates.\n\nWe are out of crates. She offered her hand instead. <i>I should have asked for that on Monday.</i>"),
        };

        private sealed class Book { public string kind; public Transform at; public MeshFilter mesh; public Renderer r; public bool whole; }
        private readonly List<Book> _books = new List<Book>(); private Book _bkAim; private float _bkLook; private int _bkLooks; private Dictionary<string, List<int>> _bkSays;
        private void BooksForget() { _bkAim = null; if (_books.Count > 0) _books.Clear(); _bkLook = 0f; _bkLooks = 0; _bkSays = null; }

        private static readonly Dictionary<Mesh, string> _bkKinds = new Dictionary<Mesh, string>();   // (thousands of things share a few hundred meshes)
        private static string BookKind(string n)
        {
            if (n == null || !n.StartsWith("Book_", System.StringComparison.Ordinal) && !n.StartsWith("Scroll_", System.StringComparison.Ordinal) || n.Contains("LOD1") || n.Contains("LOD2") || n.Contains("Collider")) return null;
            int i = n.IndexOf('_') + 1; return n.Length >= i + 2 && char.IsDigit(n[i]) && char.IsDigit(n[i + 1]) ? n.Substring(0, i + 2) : null;
        }

        /// <summary>All of them, also those in houses that are broken right now: a moment after you come in, and once more later.</summary>
        private void BooksFind()
        {
            if (_bkLooks >= 2 || Time.time < _bkLook) return;
            if (_bkLooks == 0 && _bkLook <= 0f) { _bkLook = Time.time + 2f; return; }
            _bkLooks++; _bkLook = Time.time + 20f; _books.Clear(); _bkAim = null;
            foreach (var m in FindObjectsOfType<MeshFilter>(true))
            {
                if (m == null || m.sharedMesh == null) continue; if (!_bkKinds.TryGetValue(m.sharedMesh, out string own)) { string mn = m.sharedMesh.name; _bkKinds[m.sharedMesh] = own = BookKind(mn); if (_pwBarrel == null && mn.StartsWith(BaMesh + "_LOD0", System.StringComparison.Ordinal)) _pwBarrel = m.sharedMesh; }
                string kind = own ?? BookKind(m.name); if (kind == null) continue;
                var r = m.GetComponent<MeshRenderer>(); if (r != null) _books.Add(new Book { kind = kind, at = m.transform, mesh = m, r = r, whole = own != null });
            }
            _bkKinds.Clear(); var here = _books.Select(b => b.kind).Distinct().OrderBy(k => k, System.StringComparer.Ordinal).ToList(); _bkSays = new Dictionary<string, List<int>>(); if (here.Count == 0) { Log.LogInfo("[Books] none here"); return; }
            // a page whose book isn't here goes to one that is; a book without a page of its own gets one, too
            int next = 0; var lost = new List<int>();
            for (int i = 0; i < BookPages.Length; i++) if (here.Contains(BookPages[i].of)) Says(BookPages[i].of).Add(i); else lost.Add(i);
            var bare = here.Where(k => !_bkSays.ContainsKey(k)).ToList();
            foreach (int i in lost) { string k = next < bare.Count ? bare[next] : here[(next - bare.Count) % here.Count]; next++; Says(k).Add(i); }
            for (; next < bare.Count; next++) Says(bare[next]).Add((next * 7 + 3) % BookPages.Length);
            Log.LogInfo("[Books] here: " + string.Join(", ", _books.GroupBy(b => b.kind).OrderBy(k => k.Key).Select(k => $"{k.Key} x{k.Count()} ({string.Join("+", _bkSays[k.Key])})")));
            List<int> Says(string k) { if (!_bkSays.TryGetValue(k, out var l)) _bkSays[k] = l = new List<int>(); return l; }
        }

        /// <summary>The book you look at. Not all of them have a collider of their own, so by their shape; what stands before it hides it.</summary>
        private Book BookAimed(Camera cam, float reach)
        {
            if (!_bookOn.Value || TinyInArms || MemoryManager.Instance == null) return null; BooksFind(); if (_books.Count == 0 || _bkSays == null) return null;
            Vector3 o = cam.transform.position, d = cam.transform.forward; Book best = null; float near = reach;
            foreach (var b in _books)
            {
                if (b.at == null || b.r == null || (b.r.bounds.center - o).sqrMagnitude > (reach + 0.6f) * (reach + 0.6f) || !b.at.gameObject.activeInHierarchy) continue;
                float far;
                if (b.whole)
                {   // in its own space: it may lie at any angle
                    var box = b.mesh.sharedMesh.bounds; box.Expand(0.01f); var ray = new Ray(b.at.InverseTransformPoint(o), b.at.InverseTransformVector(d)); if (!box.IntersectRay(ray, out float t)) continue; far = Vector3.Distance(o, b.at.TransformPoint(ray.GetPoint(t)));
                }
                else if (!b.r.bounds.IntersectRay(new Ray(o, d), out far)) continue;
                if (far < near) { near = far; best = b; }
            }
            if (best == null) return null;
            if (CupSight(cam, reach, 0f, QueryTriggerInteraction.Ignore, out var h) && h.distance < near + 0.05f)
            {   // something is there: the book itself, or in front of it?
                if (h.distance < near - 0.03f && !h.collider.transform.IsChildOf(best.at) && !best.at.IsChildOf(h.collider.transform)) return null;
                var p = h.collider.GetComponentInParent<DestructibleProp>(); if (p != null && CupMesh(p.gameObject) != null) return null;
            }
            return best;
        }

        /// <summary>As the game's orb does it; its panel does the rest (next, back, and out with Escape).</summary>
        private void BookRead(PlayerDriver pl)
        {
            var b = _bkAim; _bkAim = null; if (b == null || _bkSays == null || !_bkSays.TryGetValue(b.kind, out var pages) || pages.Count == 0 || MemoryManager.IsActive) return;
            _orbTexts.Clear(); foreach (int i in pages) _orbTexts.Add($"<color=#e0b878><b>{BookPages[i].title}</b></color>\n\n{BookPages[i].text}");
            _orbKeys = new string[_orbTexts.Count]; Found("books"); Log.LogInfo($"[Books] you read {b.kind}: {string.Join("+", pages)}");
            pl.controller.m_DisableInput++; pl.inMemory = true;
            try { var inv = pl.inventoryDriver; if (inv != null && inv.heldItem != null) inv.heldItem.Pocket(inv); pl.animator.PlayAnimation("Idle"); } catch (System.Exception e) { Log.LogWarning("[Books] your hands: " + e.Message); }
            GameUI.Instance.SetCanvasGroupAlpha(0f); MemoryManager.Instance.Setup(_orbKeys);
        }
    }
}
