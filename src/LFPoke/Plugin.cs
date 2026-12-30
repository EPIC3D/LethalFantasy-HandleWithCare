using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Networking;

namespace LFPoke
{
    /// <summary>
    /// Lobby fun: while a giantess holds the player in the lobby (level select) and follows the mouse,
    /// clicking her face makes her react, getting more annoyed with every poke (Warcraft 2 style).
    /// </summary>
    [BepInPlugin("com.epicopy.lfpoke", "Handle With Care", "0.11.1")]
    public class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        internal static ConfigFile Cfg;
        internal static string Dir;

        private void Awake()
        {
            Log = Logger;
            Cfg = Settings.Open(this);   // BepInEx/config/HandleWithCare.cfg
            Dir = Path.GetDirectoryName(Info.Location);
            // The game kills the BepInEx manager object, so run on our own persistent object.
            var go = new GameObject("LFPoke");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<PokeRunner>();
            var harmony = new Harmony("com.epicopy.lfpoke");
            LobbyBodyGrab.Bind(Cfg);
            foreach (var t in new[] { typeof(Patches), typeof(KissQuietPatch), typeof(PokeRunner.TinyPatches), typeof(PokeRunner.PalmPatches), typeof(PokeRunner.TwinDozePatches), typeof(PokeRunner.GrowTalkPatches), typeof(PokeRunner.JumpStompPatches),
                                      typeof(PokeRunner.PromptPatches), typeof(PokeRunner.BoardPatches), typeof(PokeRunner.OrbPatches), typeof(PokeRunner.SolePatches), typeof(LobbyBodyGrab) })
                try { harmony.PatchAll(t); } catch (Exception e) { Log.LogWarning($"{t.Name}: not everything fits this version of the game, part of the mod is off. {e.Message}"); }
            Log.LogInfo("Handle With Care loaded.");
        }
    }

    public partial class PokeRunner : MonoBehaviour
    {
        private static ManualLogSource Log => Plugin.Log;
        internal static PokeRunner Instance;
        internal static bool LobbyClimbing = true;

        /// <summary>
        /// Is the game's "Foot Climber" minor ability chosen (level select)? Lobby climbing, growth and destruction
        /// only work with it – so they are off (and out of the way) when it isn't chosen.
        /// </summary>
        internal static bool FootClimberPerk()
        {
            try
            {
                var data = SceneLoader.InstanceData;
                if (data == null) return false;
                return data.GetLoadedMinorBlessing is LevelBlessingFootGrab || data.minorBlessing == typeof(LevelBlessingFootGrab);
            }
            catch { return false; }
        }

        /// <summary>Lobby climbing right now: the setting is on and the Foot Climber perk is chosen.</summary>
        internal static bool ClimbActive => LobbyClimbing && (FootClimberPerk() || ShrunkNow);

        /// <summary>Shrunk as punishment: climbing her is open for a while, Foot Climber perk or not.</summary>
        internal static bool ShrunkNow;


        private static int _drops;          // survives the lobby reload (runner is DontDestroyOnLoad)
        private bool PunishMode => !string.Equals((_dropMode?.Value ?? "").Trim(), "Classic", StringComparison.OrdinalIgnoreCase);
        // Punishment waiting for the reloaded lobby: who put you down, and whether you get shrunk.
        private CharacterType _punishBy = CharacterType.None;
        private bool _punishShrink, _punishing, _shrunk;
        private float _punishAfter;
        private bool _dropping;
        private float _nextTalk;
        private readonly Dictionary<Giantess, int> _lastLevel = new Dictionary<Giantess, int>();

        private enum Zone { Face, Head, BreastLeft, BreastRight }   // Left/Right = screen side

        private class Mood
        {
            public float annoyance;
            public float lastPoke = -999f;
            public int earStrokes;   // caresses of her ear she enjoyed (in her hand: a step before her chest)
            public float pleasedAt = -999f;   // the last poke she liked (no tensing up for that one)
            public int likedPokes; public float likedAt = -999f;   // Red's fondness has a limit: a few chest pokes in a row, then it gets too much
            public float clearAt;
            public bool flustered;   // what got her there: chest/butt touches fluster her, eye/face pokes and tickles just annoy
            public int peakLvl;      // highest level since she was last soothed: on her own she only drops one below it
            public float eyePokedAt = -999f;   // she remembers: your finger near her eye again makes her shy away
            public readonly Dictionary<int, float> hurtAt = new Dictionary<int, float>();   // where you annoyed her (spot group -> time): "no, no" only there
            public readonly Dictionary<int, float> niceAt = new Dictionary<int, float>();  // where you were nice to her (spot group -> time): "yes, please" there
            public readonly HashSet<int> noShown = new HashSet<int>();   // spots where she already shook her head: from then on less is enough
            public readonly Dictionary<int, float> niceAmt = new Dictionary<int, float>();  // how much she enjoyed each spot (the warm-up ladder)
            public float goodwill;   // built up by pats once she is calm: soaks up the next annoyances first
            public float restClearAt = -1f; public int restLvl = -1;   // the resting face that shows her current mood after a reaction
            public bool showing;
            public int madPokes;
            public float affection;
        }

        private readonly Dictionary<Giantess, Mood> _moods = new Dictionary<Giantess, Mood>();

        // Reaction per annoyance level: eye + mouth shape names (the dialogue-portrait set).
        private static readonly (string eye, string mouth)[] Reactions =
        {
            ("laugh eyes",  "laugh mouth"),   // 0: giggle, "that tickles"
            ("shy eyes",    "shy mouth"),     // 1: flustered
            ("frown eyes",  "shy mouth"),     // 2: "hey..." (no grin, no wide eyes)
            ("frown eyes",  "frown mouth"),   // 3: "stop it"
            ("mad eyes",    "mad mouth"),     // 4: angry, darkened eyes (portrait "Angry")
        };


        private int[] _levelAt = { 0, 3, 6, 10, 15 };
        private readonly Dictionary<int, List<AudioClip>> _clips = new Dictionary<int, List<AudioClip>>();
        private AudioSource _audio;

        internal static Dictionary<Giantess, int> Active => Plugin_Active.Map;

        private void Awake()
        {
            Instance = this;
            useGUILayout = false;   // (OnGUI only draws: no layout pass)
            MeshPick.BeforePick = SwellForPick; MeshPick.AfterPick = UnswellAfterPick; MeshPick.Allow = NestAllowsHit; MeshPick.ClothTummy = LapClothTummy;
            BindConfig(Plugin.Cfg); BindSolid(Plugin.Cfg); BindPetYou(Plugin.Cfg); BindLapYou(Plugin.Cfg); BindAsk(Plugin.Cfg); BindShoes(Plugin.Cfg); BindRest(Plugin.Cfg); BindBigOwn(Plugin.Cfg); BindTwinDoze(Plugin.Cfg); BindNewYear(Plugin.Cfg); BindLieShape(Plugin.Cfg); BindChestHop(Plugin.Cfg); BindLapHug(Plugin.Cfg); BindLapSleep(Plugin.Cfg); BindFootMassage(Plugin.Cfg); BindAllFours(Plugin.Cfg); BindPutDown(Plugin.Cfg); BindWalk(Plugin.Cfg); BindStone(Plugin.Cfg); BindBoard(Plugin.Cfg); BindOrb(Plugin.Cfg); BindBooks(Plugin.Cfg); BindRegrow(Plugin.Cfg); BindFoursHand(Plugin.Cfg); BindPetSound(Plugin.Cfg);
            ParseThresholds();

            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0f;
            StartCoroutine(LoadSounds());

        }

        private void ParseThresholds()
        {
            try
            {
                var v = _thresholds.Value.Split(',').Select(s => int.Parse(s.Trim())).ToArray();
                if (v.Length == Reactions.Length) _levelAt = v;
            }
            catch { Log.LogWarning("Bad LevelThresholds, using defaults."); }
        }

        private int LevelOf(float annoyance)
        {
            int lvl = 0;
            for (int i = 0; i < _levelAt.Length; i++)
                if (annoyance >= _levelAt[i]) lvl = i;
            return lvl;
        }
    }
}
