using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// The notice board beside the lobby's stone: look at one of its nine papers and it says something useful about this mod: the basics, and where the hint orb is (PokeRunner.Orb.cs; the secrets are left to that). Only where the game itself has nothing to say there
    /// (its own text, and the drawings it sometimes pins up, always come first).
    /// </summary>
    public partial class PokeRunner
    {
        private ConfigEntry<bool> _boardOn;
        private void BindBoard(ConfigFile cfg) => _boardOn = cfg.Bind("Lobby", "NoticeBoard", true, "The papers on the notice board in the lobby have something to say (only while the game shows nothing there itself).");

        private const float BoardFace = 0.029f;   // the papers lie on the board's +z side
        /// <summary>The papers of the board's model, in its own space: x from, y from, x to, y to (seen from the front, +x is on the left).</summary>
        private static readonly Vector4[] BoardPapers =
        {
            new Vector4(0.470f, 1.406f, 0.642f, 1.581f), new Vector4(0.189f, 1.406f, 0.400f, 1.682f), new Vector4(-0.060f, 1.346f, 0.151f, 1.623f), new Vector4(-0.362f, 1.296f, -0.096f, 1.638f), new Vector4(-0.560f, 1.437f, -0.399f, 1.603f),
            new Vector4(0.203f, 1.024f, 0.494f, 1.323f), new Vector4(-0.058f, 1.112f, 0.114f, 1.288f), new Vector4(-0.313f, 0.984f, -0.151f, 1.149f), new Vector4(-0.643f, 1.034f, -0.375f, 1.378f)
        };
        private int _boardAt = -1; private Transform _boardOf;

        /// <summary>The paper you look at; between two papers the one you read last stays.</summary>
        private int BoardPaper(Transform board)
        {
            if (_boardOf != board) { _boardOf = board; _boardAt = -1; }
            var cam = Camera.main; if (cam == null) return -1;
            Vector3 o = board.InverseTransformPoint(cam.transform.position), d = board.InverseTransformDirection(cam.transform.forward);
            if (o.z < BoardFace || d.z > -0.05f) return _boardAt = -1;   // from behind, or looking past it
            Vector3 p = o + d * ((BoardFace - o.z) / d.z);
            if (Mathf.Abs(p.x) > 0.95f || p.y < 0.7f || p.y > 2f) return _boardAt = -1;
            int best = -1; float near = float.MaxValue;
            for (int i = 0; i < BoardPapers.Length; i++)
            {
                var r = BoardPapers[i]; float dx = Mathf.Max(r.x - p.x, 0f, p.x - r.z), dy = Mathf.Max(r.y - p.y, 0f, p.y - r.w), far = dx * dx + dy * dy;
                if (i == _boardAt) far -= 0.0009f;
                if (far < near) { near = far; best = i; }
            }
            return _boardAt = best;
        }

        /// <summary>
        /// What the mod can do, in plain words, as messages of people passing through (the game's own notices look like this: a heading, short lines). The villagers never met Akipo or the Twins: the village was empty when they came.
        /// What to press stands under the note.
        /// </summary>
        private string BoardText(int paper)
        {
            string N(string head, string note, string keys = null) => $"{head}\n<size=85%>{note}</size>" + (keys != null ? $"\n<size=70%><color=#c8b48c>{keys}</color></size>" : "");
            switch (paper)
            {
                case 0: return N("Message to Travelers", "The giantesses here have their moods. Do not provoke them!\nIf you already did, leave them alone for a while, or bribe them with kindness: a slow pat on the head works wonders.", "F8: their mood");
                case 1: return N("Advice to Fellow Worshippers", "They feel every touch. A poke annoys, a caress pleases.\nBe gentle: they remember.", "Click: poke   |   Hold and stroke: caress");
                case 2: return _walkOn.Value ? N("Looking for Company?", "Not all of them take orders, but one is glad to walk with you.\nPoint the way, or have her follow. Mind your toes. Mind hers even more.", $"{_walkKey.Value}: she goes where you look   |   {_walkKey.Value} twice: she follows you") : N("Looking for Company?", "They are friendlier than they are small.");
                case 3: return N("Best View in the Village", "Let them take you up in their hand. Do not look down.\nHad enough? Ask nicely and they put you back on the ground.", _putDownOn.Value ? $"{_putDownKey.Value} in her hand: she puts you down" : null);
                case 4: return _askOn.Value ? N("Prayers Answered", "Kneeling did nothing. Hopping did!\nHop in front of the kindest of them and she asks what you wish for. Nod or shake your head.") : N("Prayers Answered", "Kneel, wait, and be patient. They do notice.");
                case 5: return _orb != null ? N("For Whoever Comes Next", "I left my rose-coloured orb here. It explains what you have found out about them, and has a hint for the rest.\nTake it along: it always returns to its place.", $"Found out: {FoundSet().Count(x => OrbPages.Any(p => p.id == x))} of {OrbPages.Length}")
                    : _stoneOn.Value ? N("About the Stone", "The strange stone beside this board answers when you rub its sign.\nIt matters which way round. Midnight undoes it.") : N("Roads and Paths", "The magical villages are not far from here.");
                case 6: return N("To the Curious", "Magic works on what they wear, too. Practise on a shoe: charge it, then make it vanish.\nIt returns by itself. Your dignity may not.");
                case 7: return N("Offerings", "Cups, food and bottles still stand about in the village. Help yourself.\nThe bottles do strange things to a giantess, if only one were small enough to drink from them. Ask the stone.", "E: take, put down, give");
                case 8: return _stoneOn.Value ? N("Danger! Falling Giantess", "The bigger they grow, the less they see of the town wall.\nShould one of them trip, do not stand where she lands.") : N("Danger!", "Mind their feet. They do not always see you.");
                default: return null;
            }
        }

        [HarmonyPatch]
        internal static class BoardPatches
        {
            [HarmonyPostfix, HarmonyPatch(typeof(InteractBoard), nameof(InteractBoard.GetInteractPrompt))]
            private static void Read(InteractBoard __instance, ref string __result)
            {
                try
                {
                    var me = Instance; if (me == null || !string.IsNullOrWhiteSpace(__result) || !InLobbyNow || !me._boardOn.Value || __instance == null) return;
                    if (!string.IsNullOrWhiteSpace(__instance.localizationString) || !string.IsNullOrWhiteSpace(__instance.directString)) return;   // the game's, even if it has no words for it here
                    var board = __instance.transform.parent; if (board == null || !board.name.StartsWith("NoticeBoard_01", System.StringComparison.Ordinal)) return;
                    __result = me.BoardText(me.BoardPaper(board)) ?? __result;
                }
                catch { }
            }
        }
    }
}
