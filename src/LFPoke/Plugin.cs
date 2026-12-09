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
    [BepInPlugin("com.epicopy.lfpoke", "Handle With Care", "0.7.0")]
    public class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        internal static ConfigFile Cfg;
        internal static string Dir;

        private void Awake()
        {
            Log = Logger;
            Cfg = Config;
            Dir = Path.GetDirectoryName(Info.Location);
            // The game kills the BepInEx manager object, so run on our own persistent object.
            var go = new GameObject("LFPoke");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<PokeRunner>();
            new Harmony("com.epicopy.lfpoke").PatchAll(typeof(Patches));
            Log.LogInfo("Handle With Care loaded.");
        }
    }

    public class PokeRunner : MonoBehaviour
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


        private ConfigEntry<bool> _enabled, _checkUI, _debug;
        private ConfigEntry<float> _reactionSeconds, _calmDelay, _calmPerSecond, _volume;
        private ConfigEntry<string> _thresholds;
        private ConfigEntry<bool> _chestEnabled, _headEnabled;
        private ConfigEntry<float> _chestAnnoyance, _jiggleForce;
        private ConfigEntry<bool> _hands3D, _skinDent;
        private ConfigEntry<string> _spitSound;
        private ConfigEntry<float> _patCalm;
        private ConfigEntry<float> _affPatience, _fondAt, _affAkipo, _affRed, _affBlue;
        private ConfigEntry<bool> _feetEnabled, _freeEnabled, _lobbyClimb;
        private ConfigEntry<KeyCode> _pickupKey;
        private ConfigEntry<float> _holdSeconds, _growMaxMeters, _growStep, _shrinkDelay;
        private ConfigEntry<int> _patsPerGrowth, _pokesPerCrawl;
        private ConfigEntry<bool> _crawlEnabled;
        private ConfigEntry<float> _crawlSeconds;
        private ConfigEntry<bool> _stompEnabled;
        private ConfigEntry<int> _stompAtLevel;
        private ConfigEntry<bool> _growEnabled;
        private ConfigEntry<float> _reach;
        private ConfigEntry<int> _pickupLevel;
        private ConfigEntry<float> _breastShare, _eyeSize, _mouthSize;
        private ConfigEntry<bool> _talkHidden;
        private ConfigEntry<bool> _talk, _dropEnabled, _quitEnabled;
        private ConfigEntry<int> _dropAfter, _quitAfter;
        private static int _drops;          // survives the lobby reload (runner is DontDestroyOnLoad)
        private ConfigEntry<string> _dropMode;
        private ConfigEntry<float> _shrinkSeconds, _shrinkAmount, _launchUp;
        private ConfigEntry<string> _slapSound, _squeakSound, _crackSound;
        private ConfigEntry<bool> _jealousy, _twinsLost, _strokePat, _eyeFlinch, _chargePoke, _heartsOn, _hoverIcons, _mouthZoom;
        private ConfigEntry<float> _gentleSpeed;
        private ConfigEntry<float> _afkSeconds;
        private bool PunishMode => !string.Equals((_dropMode?.Value ?? "").Trim(), "Classic", StringComparison.OrdinalIgnoreCase);
        // Punishment waiting for the reloaded lobby: who put you down, and whether you get shrunk.
        private CharacterType _punishBy = CharacterType.None;
        private bool _punishShrink, _punishing, _shrunk;
        private float _punishAfter;
        private bool _dropping;
        private ConfigEntry<float> _talkChance, _talkCooldown, _touchVolume;
        private ConfigEntry<string> _pokeSound, _patSound, _boobSound, _footSound, _shoeSound, _glassSound;
        private ConfigEntry<float> _quitDelay;
        private ConfigEntry<bool> _eatOnDrop;
        private ConfigEntry<string> _gulpSound;
        private float _nextTalk;
        private readonly Dictionary<Giantess, int> _lastLevel = new Dictionary<Giantess, int>();

        private enum Zone { Face, Head, BreastLeft, BreastRight }   // Left/Right = screen side

        private class Mood
        {
            public float annoyance;
            public float lastPoke = -999f;
            public int likedPokes; public float likedAt = -999f;   // Red's fondness has a limit: a few chest pokes in a row, then it gets too much
            public float clearAt;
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
            ("smug eyes",   "smug mouth"),    // 2: "hey..."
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
            var Config = Plugin.Cfg;
            _enabled = Config.Bind("General", "Enabled", true, "Click the giantess' face in the lobby to tease her.");
            _checkUI = Config.Bind("General", "IgnoreClicksOnUI", true, "Ignore clicks that land on a UI element (buttons, level list).");
            _reactionSeconds = Config.Bind("Mood", "ReactionSeconds", 1.4f, "How long a reaction face is held after a poke.");
            _thresholds = Config.Bind("Mood", "LevelThresholds", "0,3,6,10,15", "Poke count where each of the 5 levels starts (giggle, flustered, smug, serious, angry).");
            _calmDelay = Config.Bind("Mood", "CalmDownDelay", 6f, "Seconds without pokes before she starts calming down.");
            _calmPerSecond = Config.Bind("Mood", "CalmDownPerSecond", 0.3f, "Pokes forgiven per second while calming down.");
            _volume = Config.Bind("Sound", "Volume", 0.8f, "Volume of the reaction sounds (sounds/level0..level4/*.ogg|wav).");
            _debug = Config.Bind("Debug", "LogClicks", false, "Log every click with distance to the face (for tuning).");
            MeshPick.LogFace = _debug.Value;
            _hands3D = Config.Bind("Hands", "Hands3D", true, "Your own 3D hands reach out and touch her (strokes, massage, fist pokes). Off = only the classic 2D hand icon.");
            _skinDent = Config.Bind("Hands", "SkinDent", true, "Her soft skin gives way under your 3D hands (mesh deformation). Off = no dent.");
            _chestEnabled = Config.Bind("Chest", "Enabled", true, "Breast targets (reactions: flustered -> serious -> angry, plus jiggle).");
            _chestAnnoyance = Config.Bind("Chest", "AnnoyancePerPoke", 2f, "How much one breast poke annoys her (face poke = 1).");
            _jiggleForce = Config.Bind("Chest", "JiggleForce", 120f, "Physics push on a breast poke (game footsteps use 150-225). 0 = off.");
            _talk = Config.Bind("Talk", "Enabled", true, "Akipo answers with existing game lines (shown as dialogue; voiced if LFTTS is installed).");
            _talkHidden = Config.Bind("Talk", "WhenUIHidden", true, "Also talk when the game UI (dialogue box) is hidden. Off by default: the text can't be seen then, only its start sound is heard.");
            _talkChance = Config.Bind("Talk", "Chance", 0.25f, "Chance to say a line on a poke when her mood level did not change (a level change always talks).");
            _talkCooldown = Config.Bind("Talk", "CooldownSeconds", 5f, "Minimum time between two lines.");
            _pokeSound = Config.Bind("Sound", "FaceSound", "ItemNatureGrab", "Sound on a face poke: ItemNatureGrab (picking up regular food), empty = none, Boop (built-in), UIReject (anvil), a game SoundType name (e.g. ItemPaperGrab, UIAccept), or empty = none. Files in sounds/touch override it.");
            _patSound = Config.Bind("Sound", "HeadpatSound3", "PlayerStepGrass", "Sound on a headpat: PlayerStepGrass (soft grass rustle), Pat (built-in), a game SoundType name, or empty. Files in sounds/pat override it.");
            _boobSound = Config.Bind("Sound", "BreastSound", "Cauldron", "Sound on a breast poke: Cauldron (the cauldron 'bloop', captured the first time you see a cauldron in a level and saved to sounds/boob), Boop, a game SoundType name, or empty = use TouchSound3.");
            _footSound = Config.Bind("Sound", "FootSound", "ItemMeatGrap", "Sound on touching her legs/soles: ItemMeatGrap (picking up heavy food), a game SoundType name, Boop, or empty. Files in sounds/foot override it.");
            _shoeSound = Config.Bind("Sound", "ShoeSound", "PlayerStepWalkway", "Sound when you touch her shoe (the shoe blocks the tickle): PlayerStepWalkway (gravel path step), a game SoundType name, or empty.");
            _glassSound = Config.Bind("Sound", "GlassesSound", "ItemGlassGrab", "Sound when you poke her glasses (they protect her eyes): a game SoundType name or empty.");
            _quitDelay = Config.Bind("Drop", "QuitDelaySeconds", 2.5f, "Extra seconds after her last line before the game closes.");
            _eatOnDrop = Config.Bind("Drop", "Gulp", true, "When she has had enough of you in her hand, she doesn't just put you down…");
            _spitSound = Config.Bind("Sound", "SpitSounds", "ItemDrink, ItemMeatDrop", "Sounds of the warning gulp (she only tastes you, then lets you out again), comma separated game SoundType names; A|B picks one at random. Empty = silence.");
            _gulpSound = Config.Bind("Sound", "GulpSounds", "PlayerDeathGore, ItemMeatGrap, ItemMeatDrop, ItemDrink, PlayerDeath", "Sounds played one after another in the dark at the end of the Gulp, comma separated game SoundType names; A|B picks one of them at random. Empty = silence.");
            _touchVolume = Config.Bind("Sound", "TouchVolume", 0.6f, "Volume of the touch sound.");
            _dropEnabled = Config.Bind("Drop", "Enabled", true, "When she is mad and you keep poking, she puts you down (reloads the lobby, like the pause menu's Lobby button).");
            _dropAfter = Config.Bind("Drop", "MadPokesBeforeDrop", 3, "Pokes while she is mad before she puts you down.");
            _dropMode = Config.Bind("Drop", "Mode", "Punish", "What happens when she has had enough: Punish = she puts you down (lobby), stomps angrily and the danger effect flashes; from the second time on she also shrinks you for a while. Classic = put down, and the game closes the second time.");
            _shrinkSeconds = Config.Bind("Drop", "ShrinkSeconds", 60f, "Punish mode: how long you stay shrunk.");
            _gentleSpeed = Config.Bind("Headpat", "GentleStrokeSpeed", 0.2f, "Strokes slower than this (screen widths per second) are gentle: she gets shy and blushes.");
            _mouthZoom = Config.Bind("Face", "MouthZoom", true, "While you hold her mouth open, the view zooms in a little.");
            _hoverIcons = Config.Bind("Free", "CursorIcons", true, "Aiming at her: the game's pointing hand where you can poke, the open hand where you can stroke.");
            _heartsOn = Config.Bind("Headpat", "Hearts", true, "Little hearts (the game's affection heart) pop up at your hand while you stroke her and she enjoys it.");
            _chargePoke = Config.Bind("Chest", "PowerPoke", true, "Hold the mouse on her chest or butt and release: the longer you hold (up to 5 s), the stronger the poke (up to 2x the jiggle – up to 10x with the Brawny class, by its level – and 2x the annoyance; on the butt a slap). A quick click is a normal poke.");
            _eyeFlinch = Config.Bind("Face", "EyeFlinch", true, "An eye poke makes her jerk her head away from the poked side.");
            _strokePat = Config.Bind("Headpat", "Stroke", true, "Headpat by holding the mouse on her head and moving it left/right (each stroke is a pat, her head follows a little). Off = one click is one pat.");
            _twinsLost = Config.Bind("Talk", "TwinsLoseYou", true, "Lobby: stand still for a while where the Twins can't see you, and they wonder where you went.");
            _afkSeconds = Config.Bind("Talk", "TwinsLoseYouAfterSeconds", 45f, "How long you must stand still (out of their sight) for that.");
            _jealousy = Config.Bind("Talk", "RedJealousy", true, "Pat Blue a few times and Red gets jealous; pat Red afterwards and she notices.");
            _squeakSound = Config.Bind("Sound", "GlassesCleanSound", "Squeak", "Sound when you polish her glasses (hold + stroke): Squeak (built-in), a game SoundType name, or empty. Files in sounds/squeak override it.");
            _crackSound = Config.Bind("Sound", "GlassesCrackSound", "BuildingGlass", "Sound when a Brawny power poke cracks her glasses: a game SoundType name or empty.");
            _slapSound = Config.Bind("Sound", "SlapSound", "Slap", "Sound when she sends you flying: Slap (a built-in cartoon slap), a game SoundType name, or empty. Files in sounds/slap override it.");
            _launchUp = Config.Bind("Drop", "LaunchUp", 1.5f, "Punish mode: punished again while still tiny = she sends you flying (the game's knock-back), this much upward (1 = the game's normal). 0 = off.");
            _shrinkAmount = Config.Bind("Drop", "ShrinkAmount", 0.75f, "Punish mode: how much she shrinks you (0.75 = to a quarter of your size). Uses the game's temporary shrink effect, so it stacks with shrink perks/enchants.");
            _quitEnabled = Config.Bind("Drop", "QuitGame", true, "Classic mode: after enough drops she closes the game.");
            _quitAfter = Config.Bind("Drop", "DropsBeforeQuit", 2, "Drop number that closes the game instead (counted per game session).");
            _affPatience = Config.Bind("Personality", "AffectionPatience", 1f, "How much the game's affection makes her more patient: annoyance per poke is divided by (1 + this x affection), calming is multiplied by it. 0 = ignore affection.");
            _fondAt = Config.Bind("Personality", "FondAffection", 0.8f, "Affection (0..1) from which Red enjoys chest pokes instead of getting annoyed.");
            _affAkipo = Config.Bind("Personality", "AffectionOverrideAkipo", -1f, "Test override for Akipo's affection (0..1). -1 = use the game's real value.");
            _affRed = Config.Bind("Personality", "AffectionOverrideRed", -1f, "Test override for Red's affection (0..1). -1 = use the game's real value.");
            _affBlue = Config.Bind("Personality", "AffectionOverrideBlue", -1f, "Test override for Blue's affection (0..1). -1 = use the game's real value.");
            _breastShare = Config.Bind("Chest", "BreastBoneShare", 0.3f, "How much the breast physics bones must move a spot for it to count as the breast (0..1). Higher = smaller breast area.");
            MeshPick.BreastShare = _breastShare.Value;
            _eyeSize = Config.Bind("Face", "EyeSize", 0.3f, "Size of each eye zone, relative to the distance between her eyes.");
            _mouthSize = Config.Bind("Face", "MouthSize", 0.45f, "Size of the mouth zone, relative to the distance between her eyes.");
            MeshPick.EyeSize = _eyeSize.Value; MeshPick.MouthSize = _mouthSize.Value;
            _freeEnabled = Config.Bind("Free", "Enabled", true, "In the lobby, when nobody holds you: poke any character within arm's reach.");
            _reach = Config.Bind("Free", "Reach", 0.75f, "Arm's reach in world units (from your camera to the touched spot). LogClicks shows the measured distance.");
            _lobbyClimb = Config.Bind("Free", "LobbyClimbing", true, "Lobby, with the game's Foot Climber perk chosen: tap \"E\" on her foot to climb her (hold it to be picked up). Off = no climbing in the lobby.");
            LobbyClimbing = _lobbyClimb.Value;
            _holdSeconds = Config.Bind("Free", "HoldToPickupSeconds", 1f, "Lobby, aiming at her foot: tap \"E\" to climb, hold it this long to be picked up.");
            _growEnabled = Config.Bind("Growth", "Enabled", true, "Akipo, Foot Climber perk only: climb her leg in the lobby and poke her thigh to fill her growth bar; when it is full she grows a stage with the game's own growth animation.");
            _patsPerGrowth = Config.Bind("Growth", "ThighPokesPerGrowth", 10, "Gentle strokes on her thigh while climbing her (lobby) needed for one growth stage.");
            _growStep = Config.Bind("Growth", "StageMultiplier", 1.3f, "Lobby: size multiplier of one growth stage (1.3 = +30%).");
            _destroyWhenGrown = Config.Bind("Growth", "DestroyWhenGrown", true, "While she is grown (Foot Climber perk only), her body has the game's normal strength: houses and other destructibles she touches break (the lobby resets them on reload). Off = the lobby's soft body, nothing breaks.").Value;
            _shrinkDelay = Config.Bind("Growth", "ShrinkDelaySeconds", 3f, "After you let go of her (jump off / release) while she is grown, she shrinks back to her lobby size after this many seconds.");
            _growMaxMeters = Config.Bind("Growth", "MaxMeters", 0f, "She doesn't grow beyond this height (meters). 0 = follow the game's own max giantess size setting (level select).");
            _crawlEnabled = Config.Bind("Crouch", "Enabled", true, "Akipo, lobby free roam: poke her feet and she crouches down (the game's crouch animation), stays a while, then stands up again.");
            _pokesPerCrawl = Config.Bind("Crouch", "FootPokesPerCrouch", 5, "Foot pokes (free roam, lobby) that make her crouch down.");
            _crawlSeconds = Config.Bind("Crouch", "StaySeconds", 10f, "How long she stays crouched before standing up.");
            _stompEnabled = Config.Bind("Stomp", "Enabled", true, "Akipo, lobby free roam: tickle her soles too much and she stomps her foot (the game's tease stomp).");
            _stompAtLevel = Config.Bind("Stomp", "AtLevel", 3, "Mood level (0 giggle .. 4 mad) from which a sole tickle makes her stomp.");
            _pickupKey = Config.Bind("Free", "PickupKey", KeyCode.None, "Lobby: key that asks the nearest character to pick you up (\"E\" climbs her foot when climbing is on).");
            _pickupLevel = Config.Bind("Free", "PickupAtLevel", -1, "Free roam: when your teasing gets her to this mood level (0 giggle .. 4 mad), she picks you up. -1 = never (default: she punishes you on the spot instead).");
            _feetEnabled = Config.Bind("Feet", "Enabled", true, "Akipo: click her soles to tickle her (e.g. in the footwear view).");
            _headEnabled = Config.Bind("Headpat", "Enabled", true, "Click the top of her head for a headpat: she gets happy and calms down.");
            _patCalm = Config.Bind("Headpat", "CalmPerPat", 3f, "How much annoyance one headpat removes.");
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

        // ---------------------------------------------------------------- headpat by stroking (hold + move left/right)

        private Giantess _strokeG, _tiltG;
        private float _strokePos, _strokeTurnPos, _strokeDir, _lastStrokePat, _tilt;
        private Vector3 _strokeMouse;

        private bool _strokeFace, _strokeMoved;
        private BodyPart _tapKind = BodyPart.Face;
        private Vector3 _tapPoint;
        private float _strokeTurnTime, _faceSideNow, _chinNow;

        /// <summary>How low your hand is on her face: 0 at the eyes or above, 1 at the chin and below.</summary>
        private static float HandLowOnFace(Giantess g, Camera cam, Transform head)
        {
            Vector2 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
            var le = g.animator.GetBoneTransform(HumanBodyBones.LeftEye);
            var re = g.animator.GetBoneTransform(HumanBodyBones.RightEye);
            if (le == null || re == null) return 0f;
            Vector3 a = cam.WorldToScreenPoint(le.position), b = cam.WorldToScreenPoint(re.position);
            float eyeY = (a.y + b.y) * 0.5f;
            float eyeDist = Mathf.Max(2f, Vector2.Distance(a, b));
            // Chin ~1.6, upper neck ~2.4 eye-distances below the eyes: full lift under the chin, toward the neck.
            return Mathf.Clamp01(((eyeY - mouse.y) / eyeDist - 1.0f) / 1.4f);
        }
        private int _gentleRun;

        /// <summary>Your hand's position across her face, as you see it: -1 left edge, 0 centre, +1 right edge.</summary>
        private static float HandSideOnFace(Giantess g, Camera cam, Transform head)
        {
            Vector2 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
            Vector3 c = cam.WorldToScreenPoint(head.position);
            var le = g.animator.GetBoneTransform(HumanBodyBones.LeftEye);
            var re = g.animator.GetBoneTransform(HumanBodyBones.RightEye);
            float half;
            if (le != null && re != null) half = Mathf.Abs(cam.WorldToScreenPoint(le.position).x - cam.WorldToScreenPoint(re.position).x) * 0.7f;
            else half = Mathf.Abs(cam.WorldToScreenPoint(head.position + cam.transform.right * g.scale * 3f).x - c.x);
            if (half < 2f) return 0f;
            return Mathf.Clamp((mouse.x - c.x) / half, -1f, 1f);
        }

        /// <summary>A surprisingly sensual caress: wide eyes (while she isn't annoyed).</summary>
        private void Surprised(Giantess g)
        {
            if (g == null || !_moods.TryGetValue(g, out var m) || LevelOf(m.annoyance) >= 3) return;
            try
            {
                g.expressionManager.eyeOverride.SetEvent("shock eyes");
                g.expressionManager.mouthOverride.SetEvent("shy mouth");
                m.showing = true;
                m.clearAt = Time.time + _reactionSeconds.Value;
            }
            catch { }
        }

        /// <summary>A slow, gentle stroke: she blushes (while she isn't annoyed).</summary>
        private void Blush(Giantess g)
        {
            if (g == null || !_moods.TryGetValue(g, out var m) || LevelOf(m.annoyance) >= 3) return;
            try
            {
                g.expressionManager.eyeOverride.SetEvent("embarrased eyes");
                g.expressionManager.mouthOverride.SetEvent("shy mouth");
                m.showing = true;
                m.clearAt = Time.time + _reactionSeconds.Value * 1.5f;
                if (_debug.Value) Log.LogInfo($"[Stroke] {g.dialogue?.character}: gentle stroke -> shy");
            }
            catch { }
        }
        private float _strokeStart;

        private bool _strokeFoot, _footLeft, _footGrounded;
        private float _curl, _squirm;
        private Giantess _footG;   // whose foot is curled (kept until it has relaxed)
        private bool _footEnjoy, _footNoAnim;
        private float _footDir = 1f;   // +1 tickled (toes curl, foot pulls away), -1 enjoying (toes stretch, foot leans in)

        /// <summary>A gentle sole caress: she calms down and smiles; a few in a row make her shy.</summary>
        /// <summary>
        /// Stroking her tummy, back or arms: calms her like a headpat (half as much). Her butt: a no-go, she gets annoyed.
        /// </summary>
        /// <summary>Behind her and below her waist: her butt (where the rig weights it to the spine, the pick calls it tummy).</summary>
        private static bool IsButtArea(Giantess g, Vector3 p)
        {
            try
            {
                var a = g?.animator; var hips = a?.GetBoneTransform(HumanBodyBones.Hips); var spine = a?.GetBoneTransform(HumanBodyBones.Spine);
                if (hips == null) return false;
                Vector3 up = g.transform.up, fwd = g.transform.forward;
                float waist = spine != null ? Vector3.Dot(spine.position - hips.position, up) : 0f;
                return Vector3.Dot(p - hips.position, fwd) < 0f && Vector3.Dot(p - hips.position, up) < waist * 0.6f;
            }
            catch { return false; }
        }

        private float _bodyHeartsAt;

        private void BodyEnjoy(Giantess g, bool butt, bool chest = false)
        {
            if (g == null) return;
            // Her butt is off limits: stroking it annoys her like a poke would.
            if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
            var pp = Personality.For(g.dialogue != null ? g.dialogue.character : CharacterType.None, m.affection);
            // Her chest and butt: the usual poke reaction (each character's own patience: Red flirty for a while, Blue not at all).
            if (butt) { Poke(g, true, butt: true, quiet: true); return; }
            if (chest) { Poke(g, true, quiet: true); return; }
            // Arms / tummy / back: like touching her elsewhere – who can't stand tickling (Blue) can't stand this either.
            if (pp.tickleAnnoyedAt <= LevelOf(m.annoyance)) { Tickle(g, foot: false); return; }
            m.annoyance = Mathf.Max(0f, m.annoyance - pp.patCalm * (_patCalm.Value / 3f) * 0.5f);
            int lvl = LevelOf(m.annoyance);
            try
            {
                var (eye, mouth) = lvl >= 3 ? ("shy eyes", "shy mouth") : butt ? ("embarrased eyes", "embarrased mouth") : ("happy eyes", "happy mouth");
                g.expressionManager.eyeOverride.SetEvent(eye);
                g.expressionManager.mouthOverride.SetEvent(mouth);
                m.showing = true; m.clearAt = Time.time + _reactionSeconds.Value * 1.5f;
            }
            catch { }
            if (Time.time >= _bodyHeartsAt) { _bodyHeartsAt = Time.time + 4f; HeartsAtHand(g, HumanBodyBones.Spine); }   // now and then, not on every stroke
            PlayTouch(PatKey, _patSound.Value);
            if (_debug.Value) Log.LogInfo($"[Stroke] body ({(butt ? "butt" : "tummy/back/arm")}) annoyance={m.annoyance:F1}");
        }

        private void FootEnjoy(Giantess g)
        {
            if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
            var pp = Personality.For(g.dialogue != null ? g.dialogue.character : CharacterType.None);
            m.annoyance = Mathf.Max(0f, m.annoyance - pp.patCalm * (_patCalm.Value / 3f) * 0.5f);
            if (LevelOf(m.annoyance) >= 3) return;
            try
            {
                g.expressionManager.eyeOverride.SetEvent(_gentleRun >= 2 ? "embarrased eyes" : "happy eyes");
                g.expressionManager.mouthOverride.SetEvent(_gentleRun >= 2 ? "shy mouth" : "happy mouth");
                m.showing = true;
                m.clearAt = Time.time + _reactionSeconds.Value * 1.5f;
            }
            catch { }
            PlayTouch(FootKey, _footSound.Value);
        }

        // ---- little hearts at your hand while you stroke (the game's affection heart icon)
        private ParticleSystem _hearts;
        private bool _heartsTried;

        private ParticleSystem Hearts()
        {
            if (_hearts != null) return _hearts;
            if (_heartsTried) return null;
            _heartsTried = true;
            try
            {
                Texture tex = Resources.FindObjectsOfTypeAll<Texture2D>().FirstOrDefault(t => t != null && t.name == "Affection_Heart")
                              ?? (Texture)Resources.FindObjectsOfTypeAll<Sprite>().FirstOrDefault(sp => sp != null && sp.name == "Affection_Heart")?.texture;
                if (tex == null) { Log.LogInfo("[Hearts] no Affection_Heart texture loaded"); _heartsTried = false; return null; }
                // A shader that is surely in the build: the one of one of the game's own particle systems.
                // A shader that draws the icon with its transparency (UI/Default is always in the build).
                Shader sh = Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default")
                            ?? Resources.FindObjectsOfTypeAll<Shader>().FirstOrDefault(x => x != null && (x.name == "UI/Default" || x.name == "Sprites/Default"));
                if (sh == null) { Log.LogInfo("[Hearts] no particle shader"); return null; }
                var go = new GameObject("LFPokeHearts");
                DontDestroyOnLoad(go);
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.loop = false; main.playOnAwake = false;
                main.startLifetime = 3f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 64;
                main.gravityModifier = 0f;
                var em = ps.emission; em.enabled = false;
                var shape = ps.shape; shape.enabled = false;
                var col = ps.colorOverLifetime; col.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                             new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(1f, 0.45f), new GradientAlphaKey(0f, 1f) });
                col.color = grad;
                var size = ps.sizeOverLifetime; size.enabled = true;
                // Start small and swell to four times the size as they float up.
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.25f), new Keyframe(1f, 1f)));
                var r = go.GetComponent<ParticleSystemRenderer>();
                var mat = new Material(sh) { mainTexture = tex };
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
                r.material = mat;
                r.renderMode = ParticleSystemRenderMode.Billboard;
                _hearts = ps;
                Log.LogInfo($"[Hearts] ready (texture {tex.name}, shader {sh.name})");
            }
            catch (Exception e) { Log.LogWarning("[Hearts] " + e.Message); }
            return _hearts;
        }

        /// <summary>One or two hearts pop up where your hand is (in front of her, at her distance) and float up.</summary>
        private void HeartsAtHand(Giantess g, HumanBodyBones near = HumanBodyBones.Head)
        {
            if (!_heartsOn.Value || g == null) return;
            var ps = Hearts(); var cam = Camera.main;
            if (ps == null || cam == null) return;
            try
            {
                var head = (g.animator != null ? g.animator.GetBoneTransform(near) : null) ?? g.transform;
                Vector2 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
                // On her surface under your hand (or at her distance if you miss), then a little toward you.
                Ray ray = ViewRay(cam, mouse);
                float dist = MeshPick.Pick(g, ray, out var hp) ? hp.distance : Vector3.Distance(cam.transform.position, head.position) * 0.7f;
                dist *= 0.85f;
                Vector3 at = ray.GetPoint(dist);
                float sz = dist * 0.1f;   // final size; they start at a quarter of it
                int n = 3;
                for (int i = 0; i < n; i++)
                {
                    var ep = new ParticleSystem.EmitParams
                    {
                        position = at + (cam.transform.right * UnityEngine.Random.Range(-1f, 1f) + cam.transform.up * UnityEngine.Random.Range(-0.5f, 0.5f)) * sz * 0.4f,
                        velocity = (cam.transform.up * UnityEngine.Random.Range(0.8f, 1.3f) + cam.transform.right * UnityEngine.Random.Range(-0.4f, 0.4f)) * sz * 1.1f,
                        startSize = sz * UnityEngine.Random.Range(0.8f, 1.2f),
                        startLifetime = UnityEngine.Random.Range(2.2f, 3f),   // at most 3 s
                        startColor = new Color(1f, 0.45f, 0.72f, 1f),   // pink
                    };
                    ps.Emit(ep, 1);
                }
            }
            catch { }
        }

        private bool _onTarget = true;
        private float _nextOnCheck, _offSince = -1f;

        /// <summary>Is your hand (mouse / screen centre) still on the part you are stroking?</summary>
        private MeshPick.Hit _faceRubHit; private bool _faceRubOk;

        private bool HandOnStrokedPart()
        {
            try
            {
                var g = _strokeG; var cam = Camera.main;
                if (g == null || cam == null) return true;
                Vector2 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
                if (!MeshPick.Pick(g, ViewRay(cam, mouse), out var h)) return false;
                if (_strokeFoot) return _strokeLeg ? h.part == BodyPart.Leg : h.part == BodyPart.Foot;
                if (_strokeFace)
                {
                    if (h.part == BodyPart.Face && BareSkin(g, h)) { _faceRubHit = h; _faceRubOk = true; }
                    if (h.part == BodyPart.Face || h.part == BodyPart.Mouth || h.part == BodyPart.Eye || h.part == BodyPart.Glasses) return true;
                    string b = (h.bone ?? "").ToLowerInvariant();
                    return b.Contains("neck") || b.Contains("head");   // under the chin
                }
                return h.part == BodyPart.Head;
            }
            catch { return true; }
        }

        private Giantess _graceG;
        private float _graceUntil;
        private bool _graceFace, _graceFoot;
        private bool InGrace(Giantess g) => g != null && _graceG == g && Time.time < _graceUntil;

        private bool _strokeLeg;
        private bool _mouthOpen;
        private Giantess _mouthG;   // the "foot" stroke is on her shin/thigh

        /// <summary>A poke on her leg; on her thigh while you climb her it fills her growth bar.</summary>
        private void LegPoke(Giantess g)
        {
            MarkBusy(g); WakeUp(g);
            Poke(g, false, leg: true);   // (only gentle strokes on her thigh make her grow)
        }

        private Vector3 _strokeHitPoint;

        private void StartStroke(Giantess g, bool face = false, Vector3 hitPoint = default, Camera cam = null, bool foot = false, bool footLeft = false, bool footFree = true)
        {
            if (foot) { if (_footG != g || _footLeft != footLeft) { _curl = 0f; _footDir = 1f; } _footG = g; _footLeft = footLeft; _footGrounded = footFree; _footEnjoy = false; }
            _strokeFoot = foot; _strokeLeg = false;
            if (hitPoint != Vector3.zero) _strokeHitPoint = hitPoint;
            _strokeFace = face; _strokeMoved = false; _strokeStart = Time.time; _gentleRun = 0; _onTarget = true; _offSince = -1f; _nextOnCheck = Time.time + 0.15f;
            if (face && cam != null)
            {
                var hd = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null;
                if (hd != null) _faceSideNow = HandSideOnFace(g, cam, hd);
            }
            if (_tiltG != g || _lean <= 0.01f) _sideSign = UnityEngine.Random.value < 0.5f ? -1f : 1f;   // a side per cuddle
            CheerUp(g);
            _strokeHug = false;
            bool resume = InGrace(g) && _graceFace == face && _graceFoot == foot;
            _graceG = null;
            _strokeG = g; _tiltG = g; _strokeFaceMotion = face; _strokeTurnTime = Time.time;
            if (!resume) { _leanBoost = 0f; _gentleSince = -1f; } else _strokeMoved = true;   // resumed: she is still leaning in / dozing
            _strokePos = 0f; _strokeTurnPos = 0f; _strokeDir = 0f;
            _strokeMouse = Input.mousePosition;
        }

        /// <summary>While you hold the mouse on her head: every left/right stroke is a headpat, and her head follows a little.</summary>
        /// <summary>Letting go of her mouth (however it happens): close it and give her face back.</summary>
        private void EndMouth() { }   // the mouth scene now runs on its own (started by quick pokes), letting go doesn't end it

        // A poke on her mouth: she gets an idea… says it, opens wide while you slowly drift in, then "just kidding".
        private float _mouthFullAt = -1f;
        internal static bool HeadBusy;   // her head is turned by the mouth scene: keep the remembered mouth spot
        private int _mouthTaps;
        private float _mouthTapAt;
        private Giantess _mouthTapG;
        private const int MouthTapsForJoke = 5;

        private void MouthTapped(Giantess g)
        {
            if (_mouthOpen || _zoom > 0f || g == null) return;
            // The first pokes get her usual reaction (a warning); keep at it and she gets an idea.
            if (!HeldBy(g)) { Poke(g, false, pokeMouth: true); return; }   // free roam: no mouth scene (it's for when she holds you)
            _mouthTaps = Time.time - _mouthTapAt < 3f && _mouthTapG == g ? _mouthTaps + 1 : 1;
            _mouthTapAt = Time.time; _mouthTapG = g;
            if (_mouthTaps < MouthTapsForJoke) { Poke(g, false, pokeMouth: true); return; }
            _mouthTaps = 0;
            var dm = DialogueManager.Instance;
            if (g.dialogue != null && dm != null && (_talkHidden.Value || DialogueVisible(dm))
                && MouthTeaseLines.TryGetValue(g.dialogue.character, out var tease))
            {
                int pick = UnityEngine.Random.Range(0, tease.Length);
                if (tease.Length > 1 && pick == _lastTease) pick = (pick + 1 + UnityEngine.Random.Range(0, tease.Length - 1)) % tease.Length;
                _lastTease = pick;
                dm.InterruptCurrentDialogue();
                dm.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, tease[pick].expression, tease[pick].key));
                _nextTalk = Time.time + _talkCooldown.Value;
                Log.LogInfo($"[Mouth] tease: {tease[pick].key}");
            }
            OpenMouthScene(g);
        }

        /// <summary>Fully zoomed in, her line said, a moment of suspense: time for the joke.</summary>
        private void MouthJokeWhenReady()
        {
            if (!_mouthOpen || _eating) return;   // no joke this time
            var dm = DialogueManager.Instance;
            bool talking = dm != null && dm.IsInProgress;
            if ((_zoom >= 1f || !_mouthZoom.Value) && !talking) { if (_mouthFullAt < 0f) _mouthFullAt = Time.time; }
            else _mouthFullAt = -1f;
            if ((_mouthFullAt > 0f && Time.time - _mouthFullAt > 1.2f) || Time.time - _mouthOpenedAt > 20f) MouthJoke();
        }

        /// <summary>After the joke line: back to her normal face.</summary>
        private IEnumerator FaceAfterJoke(Giantess g)
        {
            yield return new WaitForSeconds(0.6f);
            var dm = DialogueManager.Instance;
            float until = Time.time + 10f;
            while (dm != null && dm.IsInProgress && Time.time < until) yield return null;
            if (g == null || _mouthOpen) yield break;
            try { g.expressionManager.eyeOverride.ClearEvent(); g.expressionManager.mouthOverride.ClearEvent(); } catch { }
            if (_moods.TryGetValue(g, out var m)) m.showing = false;
        }

        private void OpenMouthScene(Giantess g)
        {
            _mouthG = g; _mouthOpen = true; _mouthJoked = false; _mouthOpenedAt = Time.time; _mouthFullAt = -1f;
            try { g.expressionManager.mouthOverride.ClearEvent(); g.expressionManager.mouthOverride.SetBehaviour(OpenMouthExpr(g)); } catch { }
            try { g.expressionManager.eyeOverride.SetBehaviour(ExpressionEnum.Smug); } catch { }
        }

        // ---- free roam input: left / right click = a poke with that hand (taking turns), both held = massage.
        // Climbing: one hand only (the other holds on), as before. Headpats: as before (no poke on her head).
        private static bool Plugin_Debug;
        private static bool BothHeld => Input.GetMouseButton(0) && Input.GetMouseButton(1);
        private static bool AnyHeld => Input.GetMouseButton(0) || Input.GetMouseButton(1);
        private bool _clickRight, _massageSeen, _boxing;   // _boxing: free roam, her chest/butt: left/right fist pokes, both held = massage
        private bool _lastJabRight; private float _lastJabAt = -10f;
        private static bool FreeTwoHanded(Giantess g) => g != null && !IsClimbing() && Plugin_Active.Poses.TryGetValue(g, out Pose p) && p == Pose.Free;

        private void UpdateStroke()
        {
            if (_strokeG == null) return;
            bool twoHanded = false;   // face, legs, head: one button, as before
            if (twoHanded && BothHeld) { _massageSeen = true; _strokeMoved = true; }      // a massage: no poke when you let go
            if (twoHanded ? !AnyHeld : !Input.GetMouseButton(0))
            {
                _massageSeen = false;
                // Face: a short tap without stroking is still a poke.
                float held = Time.time - _strokeStart;
                EndMouth();
                if ((_strokeFace || _strokeFoot) && !_strokeMoved) IconPoke();   // a tap / a released poke
                if (_strokeFace && (_tapKind == BodyPart.Eye || _tapKind == BodyPart.Mouth) && !_strokeMoved && _strokeHitPoint != Vector3.zero) { var jc = Camera.main; if (jc != null) StartJab(_strokeHitPoint, -jc.transform.forward, true, _clickRight, _strokeG); }
                if (_strokeFace && !_strokeMoved && held < 0.35f)
                {
                    if (_tapKind == BodyPart.Eye) { Poke(_strokeG, false, pokeEye: true); StartFlinch(_strokeG, _tapPoint, Camera.main); }
                    else if (_tapKind == BodyPart.Mouth) MouthTapped(_strokeG);   // no annoyance: a mouth poke is always the joke
                    else if (_tapKind == BodyPart.Glasses) { PlayGameSound(_glassSound.Value); GlassesTapped(_strokeG); }   // a knock on her glasses
                    else if (!FreeTwoHanded(_strokeG)) Poke(_strokeG, false);   // free roam: pokes only on her chest, butt, eyes, mouth
                }
                else if (_strokeFace && !_strokeMoved && _tapKind == BodyPart.Mouth) MouthTapped(_strokeG);
                else if (_strokeFace && !_strokeMoved && _chargePoke.Value && (_tapKind == BodyPart.Eye || _tapKind == BodyPart.Glasses))
                {
                    // Held still, then released: a powered poke (charge over 5 s).
                    float charge = Mathf.Clamp01(held / 5f);
                    float power = 1f + charge;
                    if (_tapKind == BodyPart.Eye)
                    {
                        Poke(_strokeG, false, pokeEye: true, power: power);
                        StartFlinch(_strokeG, _tapPoint, Camera.main, 1f + 1.5f * charge);
                    }
                    else if (BrawnyLevel() > 0f && charge >= 1f - 0.7f * BrawnyLevel())
                    {
                        // Brawny: the glasses crack – the stronger you are, the less wind-up it needs and the more it hurts.
                        float b = BrawnyLevel();
                        PlayGameSound(_crackSound.Value, 1f + b);
                        Poke(_strokeG, false, pokeEye: true, power: 1f + b);
                        StartFlinch(_strokeG, _tapPoint, Camera.main, 1.5f + b);
                        Log.LogInfo($"[Hit] {_strokeG.dialogue?.character}'s glasses crack");
                    }
                    else PlayGameSound(_glassSound.Value, 1f + charge);
                }
                if (_strokeFoot && !_strokeMoved && Time.time - _strokeStart < 0.35f)
                {
                    // The first tap is just a touch; only tapping on (again within ~1.5 s) counts as poking.
                    bool repeated = _lastFootTapG == _strokeG && Time.time - _lastFootTap < 1.5f;
                    _lastFootTap = Time.time; _lastFootTapG = _strokeG;
                    if (repeated && !(_strokeLeg && FreeTwoHanded(_strokeG))) { if (_strokeLeg) LegPoke(_strokeG); else Tickle(_strokeG, foot: true); }
                    else { MarkBusy(_strokeG); PlayTouch(FootKey, _footSound.Value); }
                }
                if (!_strokeFace && !_strokeFoot && Dozing && Time.time >= _nextWhyStop) StartCoroutine(WhyDidYouStop(_strokeG));
                else if (!_strokeFace && !_strokeFoot && _strokeMoved && !Dozing) StartCoroutine(SadEyesAfterStop(_strokeG));
                if (_dozeG != null && _dozeG == _strokeG) StartCoroutine(EndDozeFace(_strokeG));
                // A caress doesn't end the moment you let go: pick it up again within 2 s and it simply goes on.
                if (_strokeMoved) { _graceG = _strokeG; _graceUntil = Time.time + (Dozing ? 6f : 2f); _graceFace = _strokeFace; _graceFoot = _strokeFoot; }
                _strokeG = null; return;
            }
            // Still on the stroked part? Off it, strokes don't count; off for a second, it counts as letting go.
            if (Time.time >= _nextOnCheck)
            {
                _nextOnCheck = Time.time + 0.15f;
                _onTarget = _mouthOpen || HandOnStrokedPart();
                if (_onTarget) _offSince = -1f; else if (_offSince < 0f) _offSince = Time.time;
            }
            if (!_onTarget && _offSince > 0f && Time.time - _offSince > 1f)
            {
                EndMouth();
                if (!_strokeFace && !_strokeFoot && Dozing && Time.time >= _nextWhyStop) StartCoroutine(WhyDidYouStop(_strokeG));
                else if (!_strokeFace && !_strokeFoot && _strokeMoved && !Dozing) StartCoroutine(SadEyesAfterStop(_strokeG));
                if (_dozeG != null && _dozeG == _strokeG) StartCoroutine(EndDozeFace(_strokeG));
                if (_strokeMoved) { _graceG = _strokeG; _graceUntil = Time.time + (Dozing ? 6f : 2f); _graceFace = _strokeFace; _graceFoot = _strokeFoot; }
                _strokeG = null; _onTarget = true; _offSince = -1f;
                return;
            }
            float dx;
            // Holding still on her head while she dozes: after a while she notices and opens her eyes.
            // A pause in a headpat (mouse held still): after a while, a knowing look (dozing or not).
            if (!_strokeFace && !_strokeFoot && _strokeMoved && Time.time - _strokeTurnTime > 4f && !_pauseFaced)
            {
                _pauseFaced = true;
                DozeFace(_strokeG, false);
                try
                {
                    bool blue = _strokeG.dialogue != null && _strokeG.dialogue.character == CharacterType.BlueTwin;
                    _strokeG.expressionManager.eyeOverride.SetEvent("smug eyes");   // all: smug
                    if (!_moods.TryGetValue(_strokeG, out var rm)) _moods[_strokeG] = rm = new Mood();
                    rm.showing = true; rm.clearAt = Time.time + 10f;
                }
                catch { }
            }
            if (twoHanded && !BothHeld) { _strokeMouse = Input.mousePosition; return; }   // one button: a poke on letting go, no stroking
            float dy;
            if (Cursor.lockState == CursorLockMode.Locked) { dx = Input.GetAxis("Mouse X") * 0.02f; dy = Input.GetAxis("Mouse Y") * 0.02f; }
            else
            {
                dx = (Input.mousePosition.x - _strokeMouse.x) / Mathf.Max(1f, Screen.width);
                dy = (Input.mousePosition.y - _strokeMouse.y) / Mathf.Max(1f, Screen.width);
                _strokeMouse = Input.mousePosition;
            }
            // Legs and soles are stroked along their length too: up and down counts like left and right.
            if (_strokeFoot && Mathf.Abs(dy) > Mathf.Abs(dx)) dx = dy;
            _strokePos = Mathf.Clamp(_strokePos + dx, -0.2f, 0.2f);
            // A little hand tremble doesn't count as a stroke (the mouth needs a steady hold to open).
            if (Mathf.Abs(_strokePos) > (_strokeFace && _tapKind == BodyPart.Mouth ? 0.035f : 0.01f)) _strokeMoved = true;
            if (Mathf.Abs(dx) > 0.00003f && _moods.TryGetValue(_strokeG, out var held0) && held0.showing)
                held0.clearAt = Mathf.Max(held0.clearAt, Time.time + 1.5f);   // still stroking, however slowly: keep her face
            if (Mathf.Abs(dx) > 0.00003f)
            {
                float dir = Mathf.Sign(dx);
                if (_strokeDir == 0f) _strokeDir = dir;
                else if (dir != _strokeDir)
                {
                    // Turned around: a full stroke if the hand travelled far enough.
                    float travel = Mathf.Abs(_strokePos - _strokeTurnPos);
                    if (travel > 0.03f && Time.time - _lastStrokePat > 0.3f && _onTarget)
                    {
                        // Speed of this stroke (screen widths per second): slow and gentle makes her shy.
                        float took = Mathf.Max(0.05f, Time.time - _strokeTurnTime);
                        bool gentle = travel / took < _gentleSpeed.Value;
                        _lastStrokePat = Time.time;
                        if (_tapKind == BodyPart.Glasses && _strokeFace)
                        {
                            PlayTouch(SqueakKey, _squeakSound.Value);   // polishing her glasses
                        }
                        else if (_strokeFoot)
                        {
                            // Slow and gentle: she enjoys it (toes stretch, the foot leans into your hand). Fast: it tickles.
                            _gentleRun = gentle ? _gentleRun + 1 : 0;
                            _footEnjoy = gentle;
                            if (gentle && _strokeLeg && _legIsThigh && IsClimbing() && SetupManager.Instance != null && SetupManager.Instance.isLobby)
                                AddGrowthCharge(_strokeG);   // she enjoys it while you climb her thigh…
                            if (gentle) { FootEnjoy(_strokeG); HeartsAtHand(_strokeG, _strokeLeg ? (_footLeft ? (_legIsThigh ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.LeftLowerLeg) : (_legIsThigh ? HumanBodyBones.RightUpperLeg : HumanBodyBones.RightLowerLeg)) : (_footLeft ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot)); } else Tickle(_strokeG, foot: true);
                            _squirm = 1f;
                        }
                        else
                        {
                            HeadPat(_strokeG);
                            HeartsAtHand(_strokeG);
                            _gentleRun = gentle ? _gentleRun + 1 : 0;
                            // Face: an ordinary caress she enjoys (eyes closed, like a headpat). A very slow, sensual one
                            // surprises her first; keep going like that and she slowly blushes.
                            if (_strokeFace && gentle) { if (_gentleRun >= 3) Blush(_strokeG); else Surprised(_strokeG); }
                            // Her cheek flushes where you rub it (more when you rub briskly).
                            if (_strokeFace && _faceRubOk) { _faceRubOk = false; ImpactMark(_strokeG, _faceRubHit.point, _faceRubHit.normal, gentle ? 0f : 0.15f, false, gentle ? 1.2f : 1.5f, false); }
                            _leanBoost = gentle ? Mathf.Min(1f, _leanBoost + 0.5f) : Mathf.Max(0f, _leanBoost - 0.5f);
                            // She only drifts off after ~10 s of slow, gentle stroking.
                            if (!_strokeFace)
                            {
                                if (gentle) { if (_gentleSince < 0f) _gentleSince = Time.time; }
                                else if (_gentleSince > 0f) _gentleSince = Mathf.Min(Time.time, _gentleSince + 2f);   // a quicker stroke only sets it back a little
                            }
                            _pauseFaced = false;
                            if (!_strokeFace) DozeFace(_strokeG, Dozing);
                        }
                    }
                    _strokeDir = dir; _strokeTurnPos = _strokePos; _strokeTurnTime = Time.time;
                }
            }
        }

        private float _lean, _sideSign = 1f, _leanBoost, _leanBoostNow;
        private float _wFace, _wHug, _wHead;   // blend weights of the cuddle kinds
        private float _topBow, _topIn, _topHoldUntil;   // extra bow while you slowly pat the very top of her head

        /// <summary>How high on her head your hand is: 0 at eye level or lower, 1 well above the eyes (the crown).</summary>
        private static float HandHighOnHead(Giantess g, Camera cam, Transform head)
        {
            try
            {
                Vector2 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
                var le = g.animator.GetBoneTransform(HumanBodyBones.LeftEye); var re = g.animator.GetBoneTransform(HumanBodyBones.RightEye);
                Vector3 a, b;
                if (le != null && re != null) { a = cam.WorldToScreenPoint(le.position); b = cam.WorldToScreenPoint(re.position); }
                else
                {
                    var eyes = MeshPick.Eyes(g).Where(e => e != null).Select(e => cam.WorldToScreenPoint(e.transform.position)).ToList();
                    if (eyes.Count < 2) return 0f;
                    a = eyes[0]; b = eyes[1];
                }
                float eyeY = (a.y + b.y) * 0.5f, eyeDist = Mathf.Max(2f, Vector2.Distance(a, b));
                return Mathf.Clamp01(((mouse.y - eyeY) / eyeDist - 0.8f) / 1.0f);
            }
            catch { return 0f; }
        }
        private bool _strokeHug;
        private bool _strokeFaceMotion;   // the current/last cuddle was on her face

        // Eye poke: she jerks her head away from the poked eye's side, then slowly comes back.
        private Giantess _flinchG;
        private float _flinch, _flinchSide;   // _flinch: 1 right after the poke, back to 0
        private bool _flinchRising;

        private float _flinchScale = 1f;

        private void StartFlinch(Giantess g, Vector3 hitPoint, Camera cam, float scale = 1f)
        {
            _flinchScale = Mathf.Clamp(scale, 1f, 2.5f);
            if (!_eyeFlinch.Value || g == null || cam == null) return;
            var head = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head == null) return;
            // Which side was hit, as you see it: right of her head centre = the eye on your right.
            _flinchSide = Vector3.Dot(hitPoint - head.position, cam.transform.right) >= 0f ? 1f : -1f;
            _flinchG = g;
            _flinchRising = true;
        }

        /// <summary>Sole caress: her toes curl while you stroke; when she sits (not standing on it) the foot squirms too.</summary>
        private readonly Dictionary<Transform, List<Transform>> _toeFans = new Dictionary<Transform, List<Transform>>();

        /// <summary>The single toes of a foot (bones below it named like "toe…"), ordered; empty if the model has only one toe bone.</summary>
        private List<Transform> ToeFan(Transform foot, Transform toesBone)
        {
            if (_toeFans.TryGetValue(foot, out var list)) return list;
            list = new List<Transform>();
            foreach (var t in foot.GetComponentsInChildren<Transform>(true))
                if (t != foot && t != toesBone && t.name.ToLowerInvariant().Contains("toe") && t.parent != null && !t.parent.name.ToLowerInvariant().Contains("toe_") ) list.Add(t);
            // Keep only the first bone of each toe chain (siblings under the same parent).
            var byParent = list.GroupBy(t => t.parent).OrderByDescending(gp => gp.Count()).FirstOrDefault();
            list = byParent != null && byParent.Count() >= 3 ? byParent.OrderBy(t => t.name).ToList() : new List<Transform>();
            _toeFans[foot] = list;
            Log.LogInfo($"[Foot] {foot.name}: {list.Count} toe bone(s) to spread{(list.Count > 0 ? " (" + string.Join(", ", list.Select(t => t.name)) + ")" : "")}");
            try
            {
                var g = foot.GetComponentInParent<Giantess>();
                if (g != null)
                    foreach (var smr in g.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        var m = smr.sharedMesh; if (m == null) continue;
                        var names = Enumerable.Range(0, m.blendShapeCount).Select(i => m.GetBlendShapeName(i))
                            .Where(nm => { var l = nm.ToLowerInvariant(); return l.Contains("toe") || l.Contains("foot") || l.Contains("feet") || l.Contains("sole"); }).ToList();
                        if (names.Count > 0) Log.LogInfo($"[Foot] blend shapes on '{smr.name}': {string.Join(", ", names)}");
                    }
            }
            catch { }
            return list;
        }

        private void ApplyFootStroke()
        {
            bool on = _strokeG != null && _strokeFoot && _strokeMoved;
            _curl = Mathf.MoveTowards(_curl, on ? 1f : 0f, Time.deltaTime * (on ? 2.5f : 0.7f));
            _squirm = Mathf.MoveTowards(_squirm, 0f, Time.deltaTime * 2f);
            var g = _footG;
            if (g == null || g.animator == null || _footNoAnim) return;
            if (_curl <= 0f && _squirm <= 0f) { if (!on) _footG = null; return; }
            try
            {
                var anim = g.animator;
                var toes = anim.GetBoneTransform(_footLeft ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
                var foot = anim.GetBoneTransform(_footLeft ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                _footDir = Mathf.MoveTowards(_footDir, _footEnjoy ? -1f : 1f, Time.deltaTime * 3f);
                float c = Mathf.SmoothStep(0f, 1f, _curl) * _footDir;
                if (toes != null && foot != null)
                {
                    // Curl: bend the toes down toward the sole (around the foot's side axis).
                    Vector3 side = Vector3.Cross(toes.position - foot.position, foot.up).normalized;
                    if (side.sqrMagnitude > 1e-6f) toes.rotation = Quaternion.AngleAxis(-(c > 0f ? 30f : 20f) * c, side) * toes.rotation;
                    // Enjoying: spread the toes like a fan (if the model has a bone per toe).
                    if (c < 0f)
                    {
                        var fan = ToeFan(foot, toes);
                        Vector3 sole = Vector3.Cross(toes.position - foot.position, side).normalized;
                        int n = fan.Count;
                        for (int i = 0; i < n; i++)
                            if (fan[i] != null)
                            {
                                // Spread like a fan, and each toe wiggles a little on its own.
                                float wiggle = Mathf.Sin(Time.time * (3.1f + i * 0.7f) + i * 1.9f) * 7f * -c;
                                fan[i].rotation = Quaternion.AngleAxis(wiggle, side) * Quaternion.AngleAxis((i - (n - 1) / 2f) * 6f * -c, sole) * fan[i].rotation;
                            }
                    }
                }
                if (!_footGrounded && foot != null)
                {
                    // Sitting: the whole foot flexes away from your hand and twitches with each stroke.
                    var cam = Camera.main;
                    Vector3 axis = cam != null ? cam.transform.right : foot.right;
                    float tw = Mathf.Sin(_squirm * Mathf.PI) * (_footEnjoy ? 2f : 6f) * Mathf.Sign(_footDir);
                    foot.rotation = Quaternion.AngleAxis(-(8f * c + tw), axis) * foot.rotation;
                }
            }
            catch { }
        }

        private void ApplyFlinch()
        {
            if (_flinchG == null) return;
            if (_flinchRising) { _flinch = Mathf.MoveTowards(_flinch, 1f, Time.deltaTime * 12f); if (_flinch >= 1f) _flinchRising = false; }
            else _flinch = Mathf.MoveTowards(_flinch, 0f, Time.deltaTime * 0.9f);
            if (_flinch <= 0f && !_flinchRising) { _flinchG = null; return; }
            try
            {
                var anim = _flinchG.animator; var cam = Camera.main;
                var head = anim != null ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
                var neck = anim != null ? anim.GetBoneTransform(HumanBodyBones.Neck) : null;
                if (head == null || cam == null) return;
                float k = Mathf.SmoothStep(0f, 1f, _flinch);
                Vector3 up = neck != null ? (head.position - neck.position).normalized : Vector3.up;
                Vector3 toCam = (cam.transform.position - head.position).normalized;
                Vector3 backAxis = Vector3.Cross(toCam, up);   // tips the top of her head away from you
                // Turn the face away from the poked side (toward your other side), pull back and tilt a little.
                float sc = _flinchScale;
                Quaternion turn = Quaternion.AngleAxis(-_flinchSide * 22f * sc * k, up);
                Quaternion back = backAxis.sqrMagnitude > 1e-6f ? Quaternion.AngleAxis(7f * sc * sc * k, backAxis.normalized) : Quaternion.identity;   // a hard poke throws her head back
                Quaternion tilt = Quaternion.AngleAxis(_flinchSide * 6f * sc * k, cam.transform.forward);
                head.rotation = tilt * back * turn * head.rotation;
            }
            catch { }
        }

        /// <summary>
        /// After the animation: while you stroke, she slowly leans her head up into your hand (offering it),
        /// with a gentle sway following your strokes; she eases back after you let go.
        /// </summary>
        // Mouth held open: a gentle zoom (the camera's field of view narrows a little), eased in and out.
        private float _zoom, _fovBase;
        private Camera _fovCam;

        // ...and the view turns a little toward her mouth, just for rendering (the game's camera itself is untouched).
        private Quaternion _camSavedRot;
        private bool _camTurned, _camHooked;

        private void OnBeginCam(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera c) => OnCamPreCull(c);
        private void OnEndCam(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera c) => OnCamPostRender(c);

        // A chest poke while she holds you: your eyes wander down to her cleavage for a moment.
        private Giantess _peekG;
        private float _peekAt = -10f;
        private const float PeekAngle = 0.55f, PeekAngleRed = 0.45f, PeekAngleBlue = 0.4f, PeekSwayAngle = 0.12f, TwinSwayAngle = 0.15f;
        private bool _peekSway, _peekLeft, _swayMid;
        private float _peekSwayAngle = 0.12f;
        private float _swaySide = 0.5f;   // 0 right .. 1 left breast, eases over

        private bool PokedBreast(Giantess g, bool left, out Vector3 p)
        {
            p = default;
            try
            {
                var o = g?.variation?.currentOutfitVariation;
                var c = o == null ? null : left ? o.Breast_L : o.Breast_R;
                if (c == null) return false;
                p = BreastPos(c); return true;
            }
            catch { return false; }
        }   // share of the way the view turns toward it

        // Patting Akipo's head while she holds you: look up a little, so you can see the top of her head.
        private Giantess _patLookG;
        private float _patLook;
        private bool _fovActive;
        private float _patAngle, _patAngleTarget, _patZoomW, _patZoomTarget;
        private LevelSelectTabOutfit _outfitTab;
        private float _outfitTabFind;

        private bool OutfitMenuOpen()
        {
            if (_outfitTab == null && Time.time > _outfitTabFind)
            {
                _outfitTabFind = Time.time + 3f;
                _outfitTab = Resources.FindObjectsOfTypeAll<LevelSelectTabOutfit>().FirstOrDefault(t => t != null && t.gameObject.scene.IsValid());
            }
            return _outfitTab != null && _outfitTab.gameObject.activeInHierarchy;
        }

        private void UpdatePatLook()
        {
            Pose p = Pose.Free;
            bool patting = _strokeG != null && !_strokeFoot && !(_strokeFace && _tapKind == BodyPart.Mouth) && !_mouthOpen
                           && Plugin_Active.Poses.TryGetValue(_strokeG, out p) && (p == Pose.Hold || p == Pose.Hug);
            if (patting)
            {
                _patLookG = _strokeG;
                _patZoomTarget = p == Pose.Hold && !_strokeFace ? 1f : 0f;        // headpats only; a hug: no zoom
                // Look up: in a hug, and at Akipo in the outfit menu (her crown is cut off there).
                _patAngleTarget = p == Pose.Hug ? 1f : IsAkipo(_strokeG) && OutfitMenuOpen() ? 0.75f : 0f;
            }
            else if (InGrace(_patLookG)) patting = true;   // a short pause in the stroking doesn't turn the view away
            _patLook = Mathf.MoveTowards(_patLook, patting ? 1f : 0f, Time.deltaTime * (patting ? 0.6f : 0.5f));
            // Changing what you touch (face/head, a menu closing…) eases over too, never jumps.
            _patAngle = Mathf.MoveTowards(_patAngle, _patAngleTarget, Time.deltaTime * 0.5f);
            _patZoomW = Mathf.MoveTowards(_patZoomW, _patZoomTarget, Time.deltaTime * 0.5f);
            if (_patLook <= 0f) _patLookG = null;

            // Foot massage: while you rub her sole, a glance down toward her toes.
            bool rubbing = _strokeG != null && _strokeFoot && Plugin_Active.Poses.TryGetValue(_strokeG, out Pose fp) && fp == Pose.Massage;
            if (rubbing) { _footLookG = _strokeG; _footLookLeft = _footLeft; }
            _footLook = Mathf.MoveTowards(_footLook, rubbing ? 1f : 0f, Time.deltaTime * 0.5f);
            if (_footLook <= 0f) _footLookG = null;
            _footSide = Mathf.MoveTowards(_footSide, _footLookLeft ? 1f : 0f, Time.deltaTime * 0.7f);
            if (_footLook > 0f)
            {
                var cam = Camera.main;
                if (cam != null)
                {
                    Vector3 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector3(Screen.width / 2f, Screen.height / 2f) : Input.mousePosition;
                    Vector3 d = cam.ScreenPointToRay(mouse).direction;   // the plain view: the sway follows your hand, not itself
                    _footSwayDir = _footSwayDir.sqrMagnitude < 0.5f ? d : Vector3.Slerp(_footSwayDir, d, Time.deltaTime * 1.5f).normalized;
                }
            }
            else _footSwayDir = Vector3.zero;
            if (!Input.GetMouseButton(0) || !Input.GetMouseButton(1)) _swayMid = false;
            float swayTo = _swayMid ? 0.5f : _peekLeft ? 1f : 0f;
            _swaySide = PeekWeight() <= 0f ? swayTo : Mathf.MoveTowards(_swaySide, swayTo, Time.deltaTime * 0.8f);
        }

        private Giantess _footLookG;
        private bool _footLookLeft;
        private float _footLook, _footSide;
        private Vector3 _footSwayDir;
        private const float FootSwayAngle = 0.15f;
        private const float FootLookAngle = 0.21f;

        private static bool ToesPos(Giantess g, bool left, out Vector3 p)
        {
            p = default;
            var anim = g?.animator; if (anim == null) return false;
            var t = anim.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes) ?? anim.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            if (t == null) return false;
            p = t.position; return true;
        }

        private static bool HeadTop(Giantess g, out Vector3 p)
        {
            p = default;
            var anim = g?.animator;
            var head = anim != null ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
            var neck = anim != null ? anim.GetBoneTransform(HumanBodyBones.Neck) : null;
            var eyes = MeshPick.Eyes(g);
            if (head == null || eyes.Length < 2) return false;
            Vector3 up = neck != null ? (head.position - neck.position).normalized : Vector3.up;
            p = head.position + up * Vector3.Distance(eyes[0].transform.position, eyes[1].transform.position) * 3f;
            return true;
        }

        // ---------------------------------------------------------------- the "dent": a soft shadow under your finger

        // Two hands on her leg (the stroke cursor) = two dents; a single poke = one.
        private sealed class Dent { public GameObject go; public Transform bone; public Vector3 pos, normal; public float size; public bool on, hand; public Material mat; public Texture2D tex; public float bakedAngle = 999f; }
        private readonly Dent[] _dents = { new Dent(), new Dent() };
        private Material _dentMat;
        private Giantess _dentG;
        private float _dentW, _dentStart;

        /// <summary>A pressed leg: a soft dark hollow around your hand, so the skin looks pushed in.</summary>
        private void StartDent(Giantess g, MeshPick.Hit hit, Camera cam)
        {
            if (!DentEnabled || g == null || cam == null || !DentReady()) return;
            _dentG = g; _dentStart = Time.time;
            BuildHandHeight();
            PlaceDents(cam, single: !_strokePat.Value);
        }

        /// <summary>Screen spots of the hands (as the cursor draws them), picked onto her leg.</summary>
        private void PlaceDents(Camera cam, bool single)
        {
            Vector2 m = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
            float icon = 56f * Mathf.Max(1f, Screen.height / 1080f);
            bool two = !single && _strokeFoot && _strokeG != null;
            for (int i = 0; i < 2; i++)
            {
                var d = _dents[i];
                if (!two && i == 1) { d.on = false; continue; }
                // the palm: a little below the icon's middle (screen y grows upward here)
                Vector2 at = two ? m + new Vector2((i == 0 ? -1f : 1f) * icon * 0.42f, -icon * 0.1f) : m;
                if (!MeshPick.Pick(_dentG, ViewRay(cam, at), out var hit) || (hit.part != BodyPart.Leg && hit.part != BodyPart.Foot)) { if (!d.on) d.bone = null; continue; }
                SetDentSpot(d, hit, cam, two ? icon * DentHandSpan : icon * 1.1f);
                d.hand = two && _dentHeight != null;
                d.on = true;
            }
        }

        private void SetDentSpot(Dent dent, MeshPick.Hit hit, Camera cam, float pixels)
        {
            var anim = _dentG != null ? _dentG.animator : null;
            if (anim == null) return;
            // Follow the nearest leg bone (her leg moves; the dent goes with it).
            Transform best = null; float bd = float.MaxValue;
            foreach (var b in new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
            {
                var t = anim.GetBoneTransform(b); if (t == null) continue;
                float d = (t.position - hit.point).sqrMagnitude; if (d < bd) { bd = d; best = t; }
            }
            if (best == null) return;
            dent.bone = best;
            dent.pos = best.InverseTransformPoint(hit.point);
            Vector3 n = hit.normal.sqrMagnitude > 1e-6f ? hit.normal : (cam.transform.position - hit.point).normalized;
            dent.normal = best.InverseTransformDirection(n);
            // a bit wider than the hand on screen, so the hollow shows around it
            float dist = Vector3.Distance(cam.transform.position, hit.point);
            dent.size = pixels * 2f * dist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
        }

        private bool DentReady()
        {
            if (_dentMat != null && _dents[0].go != null) return true;
            try
            {
                Shader sh = Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default");
                if (sh == null) return false;
                _dentMat = new Material(sh) { mainTexture = MakeDentTexture(), renderQueue = 3000 };
                if (_dentMat.HasProperty("_BaseMap")) _dentMat.SetTexture("_BaseMap", _dentMat.mainTexture);
                foreach (var d in _dents)
                {
                    if (d.go != null) continue;
                    d.go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    d.go.name = "LFPokeDent";
                    var col = d.go.GetComponent<Collider>(); if (col != null) Destroy(col);
                    DontDestroyOnLoad(d.go);
                    var r = d.go.GetComponent<MeshRenderer>();
                    d.mat = new Material(_dentMat);
                    d.tex = new Texture2D(DentN, DentN, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                    r.sharedMaterial = d.mat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                    d.go.SetActive(false);
                }
                return true;
            }
            catch (Exception e) { Log.LogWarning("[Dent] " + e.Message); return false; }
        }

        /// <summary>
        /// A shaded hollow: a smooth pit with a slight raised rim, lit from the texture's "up" at 45°. Darker where
        /// its walls turn away from the light, lighter where they face it – it reads as pushed-in skin, not a shadow.
        /// The quad is turned so "up" points toward the scene's main light.
        /// </summary>
        private static Texture2D MakeDentTexture()
        {
            const int n = 128;
            float H(float x, float y)
            {
                float r = Mathf.Sqrt(x * x + y * y);
                return -0.55f * Mathf.Exp(-(r / 0.42f) * (r / 0.42f)) + 0.08f * Mathf.Exp(-Mathf.Pow((r - 0.72f) / 0.14f, 2f));
            }
            Vector3 L = new Vector3(0f, 0.7071f, 0.7071f);
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            const float e = 2f / n;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float fx = (x + 0.5f) / n * 2f - 1f, fy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(fx * fx + fy * fy);
                    float gx = (H(fx + e, fy) - H(fx - e, fy)) / (2f * e), gy = (H(fx, fy + e) - H(fx, fy - e)) / (2f * e);
                    Vector3 nrm = new Vector3(-gx, -gy, 1f).normalized;
                    float shade = Vector3.Dot(nrm, L) - L.z;                     // vs. the flat skin around it
                    float ao = Mathf.Clamp01(-H(fx, fy)) * 0.25f;                // the bottom of the pit is a bit darker anyway
                    float dark = Mathf.Max(0f, -shade) * 0.9f + ao, light = Mathf.Max(0f, shade) * 0.55f;
                    float fade = Mathf.Clamp01((1f - r) * 6f);
                    if (dark >= light) px[y * n + x] = new Color(0.08f, 0.04f, 0.03f, Mathf.Clamp01(dark) * fade);
                    else px[y * n + x] = new Color(1f, 0.95f, 0.9f, Mathf.Clamp01(light) * fade);
                }
            tex.SetPixels32(px); tex.Apply();
            return tex;
        }

        private const int DentN = 96;
        private const float DentHandSpan = 3f;   // the dent texture covers this many hand-icon sizes (the hand in the middle)
        private float[] _dentHeight;

        /// <summary>The hand's outline, softened: a hand-shaped hollow with a gentle raised frame around it.</summary>
        private void BuildHandHeight()
        {
            if (_dentHeight != null || _guiGrab == null) return;
            try
            {
                int n = DentN; var a = new float[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float u = ((x + 0.5f) / n - 0.5f) * DentHandSpan + 0.5f, v = ((y + 0.5f) / n - 0.5f) * DentHandSpan + 0.5f;
                        a[y * n + x] = u < 0f || u > 1f || v < 0f || v > 1f ? 0f : _guiGrab.GetPixelBilinear(u, v).a;
                    }
                // Skin gives way gradually: the slope starts about a hand's width out and deepens toward the hand.
                float[] b = Blur(Blur(Blur(a, n, 7), n, 7), n, 7);
                float max = 0.001f; foreach (var v in b) max = Mathf.Max(max, v);
                var h = new float[n * n];
                for (int i = 0; i < h.Length; i++) { float t = b[i] / max; h[i] = -Mathf.SmoothStep(0f, 1f, t); }   // no raised rim
                _dentHeight = h;
            }
            catch (Exception e) { Log.LogWarning("[Dent] hand shape: " + e.Message); }
        }

        private static float[] Blur(float[] src, int n, int r)
        {
            var tmp = new float[src.Length]; var dst = new float[src.Length];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++) { float s = 0; int c = 0; for (int k = -r; k <= r; k++) { int xx = x + k; if (xx < 0 || xx >= n) continue; s += src[y * n + xx]; c++; } tmp[y * n + x] = s / c; }
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++) { float s = 0; int c = 0; for (int k = -r; k <= r; k++) { int yy = y + k; if (yy < 0 || yy >= n) continue; s += tmp[yy * n + x]; c++; } dst[y * n + x] = s / c; }
            return dst;
        }

        /// <summary>Shade the hand-shaped hollow for a light coming from this in-texture angle (45° above the skin).</summary>
        private void BakeHandDent(Dent d, float angleDeg)
        {
            d.bakedAngle = angleDeg;
            var h = _dentHeight; if (h == null) return;
            int n = DentN; float rad = angleDeg * Mathf.Deg2Rad;
            Vector3 L = new Vector3(Mathf.Cos(rad) * 0.7071f, Mathf.Sin(rad) * 0.7071f, 0.7071f);
            var px = new Color32[n * n];
            const float k = 12f;   // slope strength: a shallow press (the slope is long, so per-pixel steps are small)
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float hx = h[y * n + Mathf.Min(n - 1, x + 1)] - h[y * n + Mathf.Max(0, x - 1)];
                    float hy = h[Mathf.Min(n - 1, y + 1) * n + x] - h[Mathf.Max(0, y - 1) * n + x];
                    Vector3 nrm = new Vector3(-hx * k, -hy * k, 1f).normalized;
                    float shade = Vector3.Dot(nrm, L) - L.z;
                    float ao = Mathf.Clamp01(-h[y * n + x]) * 0.08f;
                    float dark = Mathf.Max(0f, -shade) * 0.55f + ao, light = Mathf.Max(0f, shade) * 0.3f;
                    float fx = (x + 0.5f) / n * 2f - 1f, fy = (y + 0.5f) / n * 2f - 1f;
                    float fade = Mathf.Clamp01((1f - Mathf.Max(Mathf.Abs(fx), Mathf.Abs(fy))) * 4f);
                    px[y * n + x] = dark >= light ? new Color(0.08f, 0.04f, 0.03f, Mathf.Clamp01(dark) * fade) : new Color(1f, 0.95f, 0.9f, Mathf.Clamp01(light) * fade);
                }
            d.tex.SetPixels32(px); d.tex.Apply();
        }

        private Light _sun;
        private float _nextSunLook;

        /// <summary>Direction toward the scene's main light (the strongest directional one), or from above.</summary>
        private Vector3 TowardLight()
        {
            if (_sun == null && Time.time >= _nextSunLook)
            {
                _nextSunLook = Time.time + 3f;
                _sun = RenderSettings.sun;
                if (_sun == null)
                    foreach (var l in FindObjectsOfType<Light>())
                        if (l != null && l.type == LightType.Directional && l.isActiveAndEnabled && (_sun == null || l.intensity > _sun.intensity)) _sun = l;
            }
            return _sun != null ? -_sun.transform.forward : Vector3.up;
        }

        private void UpdateDent()
        {
            if (_dentMat == null) return;
            bool pressing = _dentG != null && _strokeG == _dentG && _strokeLeg && Input.GetMouseButton(0);
            if (pressing) { var cam = Camera.main; if (cam != null) PlaceDents(cam, single: false); }   // the hands slide along
            // A quick poke: a short press in and out. Held: stays pressed in.
            bool tap = _dentG != null && !pressing && Time.time - _dentStart < 0.18f;
            float target = pressing || tap ? 1f : 0f;
            _dentW = Mathf.MoveTowards(_dentW, target, Time.deltaTime * (target > _dentW ? 12f : 3.5f));
            if (_dentW <= 0f && !pressing) _dentG = null;
            _dentMat.color = new Color(1f, 1f, 1f, _dentW);
            foreach (var d in _dents)
            {
                if (d.go == null) continue;
                if (_dentW <= 0f || !d.on || d.bone == null) { d.go.SetActive(false); if (_dentW <= 0f) d.on = false; continue; }
                Vector3 nrm = d.bone.TransformDirection(d.normal).normalized;
                float size = d.size * (0.85f + 0.15f * _dentW);
                d.go.transform.position = d.bone.TransformPoint(d.pos) + nrm * size * 0.02f;
                Vector3 toL = TowardLight();
                if (d.hand)
                {
                    // Shaped like the hand on screen: upright to the camera, the left one mirrored; lit from the light's side.
                    Vector3 up = Vector3.ProjectOnPlane(Camera.main != null ? Camera.main.transform.up : Vector3.up, nrm);
                    if (up.sqrMagnitude < 1e-4f) up = Vector3.ProjectOnPlane(Vector3.up, nrm);
                    d.go.transform.rotation = Quaternion.LookRotation(-nrm, up.normalized);
                    bool mirror = d == _dents[0];
                    Vector3 lp = Vector3.ProjectOnPlane(toL, nrm);
                    float ang = lp.sqrMagnitude < 1e-4f ? 90f : Mathf.Atan2(Vector3.Dot(lp, d.go.transform.up), Vector3.Dot(lp, d.go.transform.right) * (mirror ? -1f : 1f)) * Mathf.Rad2Deg;
                    if (Mathf.Abs(Mathf.DeltaAngle(ang, d.bakedAngle)) > 12f) { BakeHandDent(d, ang); }
                    d.mat.mainTexture = d.tex; if (d.mat.HasProperty("_BaseMap")) d.mat.SetTexture("_BaseMap", d.tex);
                    d.go.transform.localScale = new Vector3(mirror ? -1f : 1f, 1f, 1f) * d.size * (0.92f + 0.08f * _dentW);
                }
                else
                {
                    // the lit side of the pit toward the light
                    Vector3 up = Vector3.ProjectOnPlane(toL, nrm);
                    if (up.sqrMagnitude < 1e-4f) up = Vector3.ProjectOnPlane(Camera.main != null ? Camera.main.transform.up : Vector3.up, nrm);
                    d.go.transform.rotation = Quaternion.LookRotation(-nrm, up.normalized);
                    d.mat.mainTexture = _dentMat.mainTexture; if (d.mat.HasProperty("_BaseMap")) d.mat.SetTexture("_BaseMap", _dentMat.mainTexture);
                    d.go.transform.localScale = Vector3.one * size;
                }
                d.mat.color = new Color(1f, 1f, 1f, _dentW);
                d.go.SetActive(true);
            }
        }

        /// <summary>She holds you (any pose but free roam): the camera tricks are only for then.</summary>
        private static bool HeldBy(Giantess g) => g != null && Plugin_Active.Poses.TryGetValue(g, out Pose p) && p != Pose.Free;

        private void StartPeek(Giantess g)
        {
            if (!HeldBy(g)) return;
            // In Akipo's outfit menu: no stare, just a little sway toward the poked breast.
            bool hug = Plugin_Active.Poses.TryGetValue(g, out Pose gp) && gp == Pose.Hug;
            _peekSway = hug || (IsAkipo(g) && OutfitMenuOpen());
            _peekSwayAngle = hug ? 0.25f : 0.12f;
            _peekLeft = _chargeG != null ? _chargeLeft : _pokePart == BodyPart.BreastLeft;
            float t = Time.time - _peekAt;
            if (_peekG == g && t >= 1.5f && t <= 4.5f) _peekAt = Time.time - 1.5f;          // already looking: just stay longer
            else if (_peekG == g && t > 4.5f && t < 6.5f) _peekAt = Time.time - 1.5f * PeekWeight();   // on the way back: turn back from here
            else if (!(_peekG == g && t >= 0f && t < 1.5f)) _peekAt = Time.time;
            _peekG = g;
        }

        /// <summary>0..1: slowly in (1.5 s), a few seconds there (3 s), slowly back (2 s).</summary>
        private float PeekWeight()
        {
            // Winding up another poke on her chest: the view stays down there.
            if (_chargeG != null && _chargeG == _peekG && !_chargeButt) { float h = Time.time - _peekAt; if (h >= 1.5f && h <= 4.5f) _peekAt = Time.time - 1.5f; }
            float t = Time.time - _peekAt;
            if (t < 0f || t > 6.5f) return 0f;
            if (!HeldBy(_peekG)) { _peekAt = -100f; return 0f; }   // she put you down: no more glance
            float k = t < 1.5f ? t / 1.5f : t < 4.5f ? 1f : 1f - (t - 4.5f) / 2f;
            return Mathf.SmoothStep(0f, 1f, k);
        }

        private bool Cleavage(Giantess g, out Vector3 p)
        {
            p = default;
            try
            {
                var o = g?.variation?.currentOutfitVariation;
                if (o == null || o.Breast_L == null || o.Breast_R == null) return false;
                p = (BreastPos(o.Breast_L) + BreastPos(o.Breast_R)) * 0.5f;
                return true;
            }
            catch { return false; }
        }

        /// <summary>Where the view actually looks this frame (turned toward her mouth or cleavage), if it is turned.</summary>
        private const float HugMouthAimDown = 14f, HugMouthAimLeft = 5f;

        private bool ViewTurn(Camera c, out Quaternion rot)
        {
            // The glances stack (so one can take over from another without a jump); the mouth zoom goes last.
            rot = c.transform.rotation;
            bool turned = false;
            Vector3 eye = c.transform.position, up = c.transform.up;
            void Toward(ref Quaternion r, Vector3 target, float w)
            {
                Vector3 to = target - eye;
                if (w <= 0f || to.sqrMagnitude < 1e-6f) return;
                r = Quaternion.Slerp(r, Quaternion.LookRotation(to.normalized, up), w);
                turned = true;
            }
            float peek = PeekWeight();
            if (peek > 0f && _peekSway) { if (PokedBreast(_peekG, true, out var bl) && PokedBreast(_peekG, false, out var br)) Toward(ref rot, Vector3.Lerp(br, bl, _swaySide), _peekSwayAngle * peek); }
            else if (peek > 0f && Cleavage(_peekG, out var cp))
            {
                bool red = _peekG.dialogue != null && _peekG.dialogue.character == CharacterType.RedTwin;
                Toward(ref rot, cp, (IsAkipo(_peekG) ? PeekAngle : red ? PeekAngleRed : PeekAngleBlue) * peek);   // the Twins: their face stays in view
                // The Twins: and a little sway toward the breast you poked.
                if (!IsAkipo(_peekG) && PokedBreast(_peekG, true, out var tl) && PokedBreast(_peekG, false, out var tr))
                    Toward(ref rot, Vector3.Lerp(tr, tl, _swaySide), TwinSwayAngle * peek);
            }
            if (_footLook > 0f && _footLookG != null && ToesPos(_footLookG, true, out var toesL) && ToesPos(_footLookG, false, out var toesR))
            {
                Toward(ref rot, Vector3.Lerp(toesR, toesL, _footSide), FootLookAngle * Mathf.SmoothStep(0f, 1f, _footLook));
                // …and a little sway after your hand, toward the toes you are rubbing.
                if (_footSwayDir.sqrMagnitude > 0.5f) Toward(ref rot, eye + _footSwayDir, FootSwayAngle * Mathf.SmoothStep(0f, 1f, _footLook));
            }
            if (_patLook > 0f && _patAngle > 0f && _patLookG != null && HeadTop(_patLookG, out var top)) Toward(ref rot, top, _patAngle * Mathf.SmoothStep(0f, 1f, _patLook));
            if (_zoom > 0f && _mouthG != null && MeshPick.MouthPoint(_mouthG, out var mouthP))
            {
                Toward(ref rot, mouthP, ZoomEase(_zoom));
                // In a hug her face is tipped right over you: the aim lands too high, nudge it down.
                if (IsAkipo(_mouthG) && Plugin_Active.Poses.TryGetValue(_mouthG, out Pose mp) && mp == Pose.Hug)
                    rot = rot * Quaternion.AngleAxis(-HugMouthAimLeft * ZoomEase(_zoom), Vector3.up) * Quaternion.AngleAxis(HugMouthAimDown * ZoomEase(_zoom), Vector3.right);
            }
            return turned;
        }

        /// <summary>The mouse ray through the view as it is shown (so you can keep poking while it is turned).</summary>
        private Ray ViewRay(Camera cam, Vector3 mouse)
        {
            if (cam != Camera.main || !ViewTurn(cam, out var rot)) return cam.ScreenPointToRay(mouse);
            var saved = cam.transform.rotation;
            cam.transform.rotation = rot;
            var ray = cam.ScreenPointToRay(mouse);
            cam.transform.rotation = saved;
            return ray;
        }

        private void OnCamPreCull(Camera c)
        {
            if (c != Camera.main) return;
            bool turn = ViewTurn(c, out var rot);
            if (_slime > 0f)
            {
                // wet: the view sways a little, as if under water
                if (!turn) rot = c.transform.rotation;
                float t = Time.time;
                rot = rot * Quaternion.Euler(0.6f * _slime * Mathf.Sin(t * 1.9f), 0.5f * _slime * Mathf.Sin(t * 1.3f + 1f), 1.4f * _slime * Mathf.Sin(t * 1.1f));
                turn = true;
            }
            if (!turn) return;
            _camSavedRot = c.transform.rotation;
            _camTurned = true;
            c.transform.rotation = rot;
        }

        private void OnCamPostRender(Camera c)
        {
            if (c == Camera.main) RestoreKnead();
            if (!_camTurned || c != Camera.main) return;
            c.transform.rotation = _camSavedRot;
            _camTurned = false;
        }

        private void ApplyMouthZoom()
        {
            HeadBusy = _mouthOpen || _zoom > 0f;
            if (!_camHooked)
            {
                _camHooked = true;
                // URP: the scriptable pipeline's camera events (the legacy onPreCull/onPostRender don't fire there).
                UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += OnBeginCam;
                UnityEngine.Rendering.RenderPipelineManager.endCameraRendering += OnEndCam;
                Application.onBeforeRender += OnBeforeRenderMouth;
            }
            var cam = Camera.main;
            if (cam == null) return;
            if (_fovCam != cam) { _fovCam = cam; _fovBase = cam.fieldOfView; _zoom = 0f; }
            float target = (_mouthOpen && _mouthZoom.Value) || _eating ? 1f : 0f;
            float before = _zoom;
            _zoom = Mathf.MoveTowards(_zoom, target, Time.deltaTime * (target < _zoom ? 0.6f : _eating ? 0.45f : 0.12f));   // ~8 s in (her line goes first), ~1.7 s out
            // A little zoom too while you look at her chest, or pat Akipo's head as she holds you.
            // (in a hug she is so close that the chest glance zooms out instead)
            bool hugPeek = _peekG != null && Plugin_Active.Poses.TryGetValue(_peekG, out Pose pp) && pp == Pose.Hug;
            float peekZoom = (hugPeek ? -0.20f : _peekSway ? 0f : 0.10f) * PeekWeight();
            float extra = Mathf.Max(peekZoom, 0.10f * _patZoomW * Mathf.SmoothStep(0f, 1f, _patLook));
            if (hugPeek && PeekWeight() > 0f) extra = peekZoom;   // a hug: wider view
            bool active = _zoom > 0f || before > 0f || extra != 0f || _slime > 0f;
            if (!active && !_fovActive) { _fovBase = cam.fieldOfView; return; }   // not zooming: follow the game's own FOV
            float wet = 1f + 0.035f * _slime * Mathf.Sin(Time.time * 2.4f);   // wet: the view breathes in and out a little
            cam.fieldOfView = Mathf.Max(2f, _fovBase * (1f - 0.90f * ZoomEase(_zoom)) * (1f - extra) * wet);   // all the way in (a few degrees: a zero FOV breaks the camera)
            _fovActive = active;
        }

        /// <summary>Starts gently, then glides in and settles softly at the end.</summary>
        private static float ZoomEase(float z)
        {
            z = Mathf.Clamp01(z);
            float a = Mathf.SmoothStep(0f, 1f, z), b = 1f - (1f - z) * (1f - z) * (1f - z);
            return Mathf.Lerp(a, b, z);
        }

        // Mouth held open: she turns her face to you and opens wide (the face mesh's mouth-open shape, if it has one).
        private readonly Dictionary<Giantess, (SkinnedMeshRenderer r, int idx)[]> _mouthShapes = new Dictionary<Giantess, (SkinnedMeshRenderer, int)[]>();

        // Akipo: her laugh, opened further and baring her teeth. The Twins: their "vore" mouth.
        private static bool IsAkipo(Giantess g) => g != null && g.dialogue != null && g.dialogue.character == CharacterType.Akipo;
        private static string OpenMouthExpr(Giantess g) => IsAkipo(g) ? "laugh mouth" : "vore mouth";

        private (SkinnedMeshRenderer r, int idx)[] MouthShapes(Giantess g)
        {
            bool akipo = IsAkipo(g);
            if (_mouthShapes.TryGetValue(g, out var s)) return s;
            var list = new List<(SkinnedMeshRenderer, int)>(); var names = new List<string>();
            foreach (var r in g.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var m = r.sharedMesh; if (m == null) continue;
                for (int i = 0; i < m.blendShapeCount; i++)
                {
                    string n = m.GetBlendShapeName(i), l = n.ToLowerInvariant();
                    if (akipo ? (l == "mouth laugh" || l == "mouth o" || l == "mouth e") : l == "mouth vore") { list.Add((r, i)); names.Add(r.name + ":" + n); }   // her "I could eat you" mouth
                }
            }
            if (_debug.Value)
            {
                // What else can her face do? (a tongue shape or bone, for instance)
                foreach (var r in g.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var m = r.sharedMesh; if (m == null || m.blendShapeCount == 0) continue;
                    var all = new List<string>(); for (int i = 0; i < m.blendShapeCount; i++) all.Add(m.GetBlendShapeName(i));
                    Log.LogInfo($"[Mouth] shapes on {r.name}: {string.Join(", ", all)}");
                }
                var bones = g.GetComponentsInChildren<Transform>(true).Where(t => { var l = t.name.ToLowerInvariant(); return l.Contains("tong") || l.Contains("jaw") || l.Contains("teeth") || l.Contains("mouth"); }).Select(t => t.name);
                Log.LogInfo($"[Mouth] mouth bones: {string.Join(", ", bones)}");
            }
            Log.LogInfo($"[Mouth] {g.dialogue?.character}: open shapes: {(names.Count > 0 ? string.Join(", ", names.Take(6)) : "none")}");
            return _mouthShapes[g] = list.ToArray();
        }

        private bool _mouthShapeOn, _mouthJoked;
        private float _mouthOpenedAt;
        private int _lastJoke = -1;

        // Before the "ah": a hint of what she is thinking about.
        private static readonly Dictionary<CharacterType, Lines.Line[]> MouthTeaseLines = new Dictionary<CharacterType, Lines.Line[]>
        {
            { CharacterType.Akipo, new[] {
                RL("AKIPO_DIALOGUE_LEVELSTART_MEADOW_5_2", DialogueExpression.Smug), RL("AKIPO_DIALOGUE_CRUCIBLE_NEARLYFULL_8", DialogueExpression.Smug),
                RL("AKIPO_DIALOGUE_CRUCIBLE_START_6", DialogueExpression.Smug), RL("AKIPO_DIALOGUE_CRUCIBLE_HUNGRY_1", DialogueExpression.Smug) } },
            { CharacterType.RedTwin, new[] {
                RL("REDTWIN_DIALOGUE_HOUSE_ARRIVE_REPEAT_4_3", DialogueExpression.Smug), RL("REDTWIN_DIALOGUE_HOUSE_ARRIVE_REPEAT_4_2", DialogueExpression.Smug),
                RL("REDTWIN_DIALOGUE_CRUCIBLE_START_2", DialogueExpression.Smug), RL("REDTWIN_DIALOGUE_CRUCIBLE_WALK_8_1", DialogueExpression.Smug) } },
            { CharacterType.BlueTwin, new[] {
                RL("BLUETWIN_DIALOGUE_IDLE_CRUCIBLE_HINT_3_1", DialogueExpression.Smug), RL("BLUETWIN_DIALOGUE_CRUCIBLE_START_5", DialogueExpression.Smug), RL("BLUETWIN_DIALOGUE_CRUCIBLE_HUNGRY_2_2", DialogueExpression.Smug),
                RL("BLUETWIN_DIALOGUE_ATTACK_STOMP_START_2", DialogueExpression.Smug), RL("BLUETWIN_DIALOGUE_CRUCIBLE_STARVING_4_1", DialogueExpression.Smug) } },
        };
        private int _lastTease = -1;

        private static readonly Dictionary<CharacterType, Lines.Line[]> MouthJokeLines = new Dictionary<CharacterType, Lines.Line[]>
        {
            { CharacterType.Akipo, new[] {
                RL("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_17_2", DialogueExpression.Laugh), RL("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_19_2", DialogueExpression.Laugh),
                RL("AKIPO_DIALOGUE_EVENT_PET_WHY_NICE_WARM_3", DialogueExpression.Laugh), RL("AKIPO_DIALOGUE_EVENT_MOMMOMENT_REWARD_2", DialogueExpression.Glowing) } },
            { CharacterType.RedTwin, new[] {
                RL("REDTWIN_DIALOGUE_GROW_END_28_4", DialogueExpression.Laugh), RL("REDTWIN_DIALOGUE_GREETINGS_A_2", DialogueExpression.Smug), RL("REDTWIN_DIALOGUE_GREETINGS_A_8", DialogueExpression.Smug) } },
            { CharacterType.BlueTwin, new[] { RL("BLUETWIN_DIALOGUE_TITLE_RANDOM_19_3", DialogueExpression.Embarrased), RL("BLUETWIN_DIALOGUE_QUESTION_REVIVE_A_1_7", DialogueExpression.Smug) } },
        };

        /// <summary>She held her mouth open over you a little too long… then snaps it shut and laughs it off.</summary>
        private void MouthJoke()
        {
            var g = _mouthG;
            _mouthOpen = false; _mouthJoked = true;
            if (g == null) return;
            try
            {
                var ex = g.expressionManager;
                ex.mouthOverride.ClearBehaviour(); ex.eyeOverride.ClearBehaviour();
                bool blue = g.dialogue != null && g.dialogue.character == CharacterType.BlueTwin;
                ex.eyeOverride.SetEvent(blue ? "embarrased eyes" : "laugh eyes");
                ex.mouthOverride.SetEvent(blue ? "embarrased mouth" : "laugh mouth");
                // The laugh face must be cleared again later: make sure she has a mood entry that does it.
                if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
                m.showing = true; m.clearAt = Time.time + _reactionSeconds.Value * 1.5f;
            }
            catch { }
            if (g.dialogue != null && MouthJokeLines.TryGetValue(g.dialogue.character, out var lines))
            {
                var dm = DialogueManager.Instance;
                if (dm != null && (_talkHidden.Value || DialogueVisible(dm)))
                {
                    int pick = UnityEngine.Random.Range(0, lines.Length);
                    if (lines.Length > 1 && pick == _lastJoke) pick = (pick + 1 + UnityEngine.Random.Range(0, lines.Length - 1)) % lines.Length;
                    _lastJoke = pick;
                    var line = lines[pick];
                    dm.InterruptCurrentDialogue();
                    dm.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, line.expression, line.key));
                    _nextTalk = Time.time + _talkCooldown.Value;
                    Log.LogInfo($"[Mouth] just kidding: {line.key}");
                    StartCoroutine(FaceAfterJoke(g));
                }
            }
        }

        private float _mouthK, _mouthReassert;
        private bool _mouthLogged;

        // Her open mouth: the laugh shape, opened further with the talking "O" (like mid-sentence).
        // "E" bares the teeth a little.
        private static float MouthWeight(string shape) => shape.EndsWith(" O") ? 40f : shape.EndsWith(" E") ? 35f : 80f;

        private void SetMouthShapes()
        {
            if (_mouthG == null || _zoom <= 0f) return;
            foreach (var (r, idx) in MouthShapes(_mouthG))
            {
                if (r == null) continue;
                float before = r.GetBlendShapeWeight(idx);
                r.SetBlendShapeWeight(idx, MouthWeight(r.sharedMesh.GetBlendShapeName(idx)) * _mouthK); _mouthShapeOn = true;
                if (!_mouthLogged && _mouthK > 0.95f && _debug.Value) { _mouthLogged = true; Log.LogInfo($"[Mouth] weight was {before:0}, set {80f * _mouthK:0}, now {r.GetBlendShapeWeight(idx):0}"); }
            }
        }

        // After every LateUpdate (the face's own animation included), just before the meshes are skinned.
        private void OnBeforeRenderMouth() { SetMouthShapes(); ApplyKnead(); ApplySwell(); ApplyHands(); if (_skinDent.Value) Dent3D.Apply(); else Dent3D.Release(); UpdateMarks(); ApplySquint(); }   // marks last: after the cloth physics moved her breasts

        // ---------------------------------------------------------------- the player's own 3D hands on her leg
        // The game keeps first-person arms under the camera all the time (they come up to carry things). While you
        // press or stroke her leg they come up in the "FootStop" pose (both palms forward) and reach to the spot.

        private const bool DentEnabled = false;   // the 2D shaded dent (off: the real hands do it)
        private float _handsW, _handsHeldFrom = -1f;
        private bool _handsUp;
        private Transform _armsT, _palmL, _palmR;
        private Vector3 _armsBaseLocal, _armsBaseScale;
        private Vector3 _handsTarget, _handsNormal;
        private bool _handsHaveTarget;
        private float _handsLogAt;
        private Transform _midL, _midR, _thumbL, _thumbR, _bicepL, _bicepR, _foreL, _foreR;
        private Vector3 _handsMouseAt; private float _handsPickAt;
        private Transform _handsBone; private Vector3 _handsLocalP, _handsLocalN;
        private Vector3 _handsSmoothP, _handsSmoothN; private bool _handsSmoothOn;
        private float _handsLostSince = -1f, _armReach = -1f, _handsSway;
        private Vector3 _handsPrevP;
        private float _handsTip, _handsScale;
        private bool _handsGrip;
        private const bool ToeGrip = false;   // closing the hands around her toes: not good yet
        private readonly Dictionary<Transform, Quaternion> _fingerRest = new Dictionary<Transform, Quaternion>();
        private bool _fingersBent;

        private void RestFingers()
        {
            foreach (var kv in _fingerRest) if (kv.Key != null) kv.Key.localRotation = kv.Value;
        }

        /// <summary>Her toes bone if the spot is on her toes (closer to the toes than to the ankle), else null.</summary>
        private static Transform ToesNear(Giantess g, Vector3 p)
        {
            var anim = g != null ? g.animator : null; if (anim == null) return null;
            foreach (var (toeB, footB) in new[] { (HumanBodyBones.LeftToes, HumanBodyBones.LeftFoot), (HumanBodyBones.RightToes, HumanBodyBones.RightFoot) })
            {
                var t = anim.GetBoneTransform(toeB); var f = anim.GetBoneTransform(footB);
                if (t == null || f == null) continue;
                float footLen = Vector3.Distance(t.position, f.position);
                // the toes reach on past their bone by about half the foot's length to the toe joint
                Vector3 toward = (t.position - f.position).normalized;
                float along = Vector3.Dot(p - t.position, toward);
                if (along > -footLen * 0.1f && (p - t.position).magnitude < footLen * 0.9f) return t;
            }
            return null;
        }
        // each hand finds its own spot on her skin (a curved leg: the two may sit apart, at different depths)
        private readonly Transform[] _hBone = new Transform[2];
        private readonly Vector3[] _hLocalP = new Vector3[2], _hLocalN = new Vector3[2], _hSmoothP = new Vector3[2], _hSmoothN = new Vector3[2];
        private readonly bool[] _hHas = new bool[2], _hSmoothOn = new bool[2];
        private Vector3 _handsSideVec;
        private readonly Ray[] _hRays = new Ray[3];
        private readonly MeshPick.Hit[] _hHits = new MeshPick.Hit[3];
        private readonly bool[] _hOk = new bool[3];
        private Transform[][] _fingersL, _fingersR;
        private Transform[] _thumbsL, _thumbsR;
        private readonly GameObject[] _hShadow = new GameObject[2];
        private readonly Material[] _hShadowMat = new Material[2];

        private Giantess _handsG;
        private bool _handsChest, _handsButt, _handsAny, _handsCircle;
        private string _handsMesh; private BodyPart _handsPart; private Vector3 _handsPartPoint;
        private float _physPushAt;
        private Transform _anchorBone; private Vector3 _anchorLP, _anchorLN;
        private const bool HugHands = false;   // 3D hands on her breasts in a hug: tried, did not look right
        private bool PartOk(BodyPart p) => _handsAny ? p != BodyPart.None && p != BodyPart.Eye : _handsButt ? (p == BodyPart.ButtLeft || p == BodyPart.ButtRight || p == BodyPart.Leg || p == BodyPart.Tummy || p == BodyPart.Arm) : _handsChest ? (p == BodyPart.BreastLeft || p == BodyPart.BreastRight) : (p == BodyPart.Leg || p == BodyPart.Foot);

        /// <summary>The bone the hands ride on: a leg bone, or (kneading in a hug) the nearer breast's physics root.</summary>
        private Transform HandsBone(Giantess g, Vector3 p)
        {
            if (_handsButt)
            {
                var an = g?.animator; Transform bb = null; float bd = float.MaxValue;
                if (an != null)
                    foreach (var hb in _handsAny
                        ? new[] { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck, HumanBodyBones.Head, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder, HumanBodyBones.LeftHand, HumanBodyBones.RightHand }
                        : new[] { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightHand })
                    { var t = an.GetBoneTransform(hb); if (t == null) continue; float d = (t.position - p).sqrMagnitude; if (d < bd) { bd = d; bb = t; } }
                return bb;
            }
            if (!_handsChest) return NearestLegBone(g, p);
            try
            {
                var o = g?.variation?.currentOutfitVariation;
                var l = BreastRoot(o?.Breast_L); var r = BreastRoot(o?.Breast_R);
                if (l == null) return r; if (r == null) return l;
                return (l.position - p).sqrMagnitude < (r.position - p).sqrMagnitude ? l : r;
            }
            catch { return null; }
        }

        private static Transform NearestLegBone(Giantess g, Vector3 p)
        {
            var anim = g != null ? g.animator : null; if (anim == null) return null;
            Transform best = null; float bd = float.MaxValue;
            foreach (var b in new[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
            {
                var t = anim.GetBoneTransform(b); if (t == null) continue;
                float d = (t.position - p).sqrMagnitude; if (d < bd) { bd = d; best = t; }
            }
            return best;
        }

        internal bool HandsShown => _handsW > 0.4f;
        private float _hDbgAt;
        private bool onLegDbgSame(bool a, bool b, float d) { if (Time.time < _hDbgAt) return true; _hDbgAt = Time.time + 1f; return false; }   // debug log at most once a second

        private bool FindArms()
        {
            var pa = PlayerDriver.LocalPlayer != null ? PlayerDriver.LocalPlayer.animator : null;
            if (pa == null || pa.armsMeshRenderer == null) return false;
            if (_armsT != pa.transform)
            {
                _armsT = pa.transform; _armsBaseLocal = _armsT.localPosition; _armsBaseScale = _armsT.localScale;
                _palmL = pa.armsMeshRenderer.bones.FirstOrDefault(b => b != null && b.name == "Palm.L");
                _palmR = pa.armsMeshRenderer.bones.FirstOrDefault(b => b != null && b.name == "Palm.R");
                Transform B(string n) => pa.armsMeshRenderer.bones.FirstOrDefault(b => b != null && b.name == n);
                _midL = B("Middle1.L"); _midR = B("Middle1.R"); _thumbL = B("Thumb1.L"); _thumbR = B("Thumb1.R");
                _bicepL = B("Bicep.L"); _bicepR = B("Bicep.R"); _foreL = B("Forearm.L"); _foreR = B("Forearm.R");
                Transform[][] F(string sd) => new[] { "Index", "Middle", "Ring", "Pinky" }.Select(f => new[] { B(f + "1." + sd), B(f + "2." + sd), B(f + "3." + sd) }).Where(a => a.All(x => x != null)).ToArray();
                _fingersL = F("L"); _fingersR = F("R");
                _thumbsL = new[] { B("Thumb1.L"), B("Thumb2.L"), B("Thumb3.L") }; _thumbsR = new[] { B("Thumb1.R"), B("Thumb2.R"), B("Thumb3.R") };
                if (_thumbsL.Any(x => x == null)) _thumbsL = null; if (_thumbsR.Any(x => x == null)) _thumbsR = null;
                // Fingers and thumbs are not keyed by the arms' animation: remember their rest pose, our bends
                // are applied on top of it each frame (otherwise they pile up frame after frame).
                _fingerRest.Clear();
                foreach (var t in (_fingersL ?? new Transform[0][]).Concat(_fingersR ?? new Transform[0][]).SelectMany(x => x)
                         .Concat(_thumbsL ?? new Transform[0]).Concat(_thumbsR ?? new Transform[0]))
                    if (t != null && !_fingerRest.ContainsKey(t)) _fingerRest[t] = t.localRotation;
            }
            return _palmL != null && _palmR != null;
        }

        /// <summary>Every frame: are you pressing her leg? Then the arms come up; let go and they drop away.</summary>
        private void UpdateHands()
        {
            // Legs, feet, soles and toes; in a hug also her breasts while kneading (not her head: too far for the arms).
            bool legPress = _strokeG != null && _strokeFoot && Input.GetMouseButton(0);
            Giantess hugG = null;
            foreach (var kv in Plugin_Active.Poses) if (kv.Key != null && kv.Value == Pose.Hug) { hugG = kv.Key; break; }
            bool chestPress = HugHands && !legPress && hugG != null && ((_pressed && _chargeG == hugG && !_chargeButt && Input.GetMouseButton(0)) || Input.GetMouseButton(1));
            // Holding on her butt (Akipo, winding up): your hands rest on it.
            bool buttPress = !legPress && !chestPress && _chargeG != null && (_boxing ? BothHeld : Input.GetMouseButton(0)) && Time.time - _chargeStart > 0.15f
                              && (_chargeBody || (_chargeButt && IsAkipo(_chargeG)))
                              && !(Plugin_Active.Poses.TryGetValue(_chargeG, out Pose bp) && bp == Pose.Hug);   // butt (Akipo), tummy, back
            // Free roam: your hands come along for everything else too (headpats, her face, her chest).
            Giantess anyG = _strokeG != null && !_strokeFoot ? _strokeG : _chargeG;
            bool anyPress = !legPress && !chestPress && !buttPress && anyG != null && (_strokeG == anyG || !_boxing ? Input.GetMouseButton(0) : BothHeld)
                            && Time.time - (_strokeG != null ? _strokeStart : _chargeStart) > 0.15f
                            && Plugin_Active.Poses.TryGetValue(anyG, out Pose ap) && ap == Pose.Free;
            if (anyPress) buttPress = true;   // same handling: any part, nearest body bone
            bool pressing = legPress || chestPress || buttPress;
            if (!_hands3D.Value) pressing = legPress = chestPress = buttPress = anyPress = false;   // the user turned the 3D hands off: classic 2D icon only
            {
                var hg = legPress ? _strokeG : chestPress ? hugG : anyPress ? anyG : _chargeG;
                if (Time.frameCount - Plugin_Active.HeldFrame <= 3 || hg == null || (!IsClimbing() && (!Plugin_Active.Poses.TryGetValue(hg, out Pose hpz) || hpz != Pose.Free))) pressing = legPress = chestPress = buttPress = anyPress = false;   // only while you can move about (free roam, climbing): never when held, hugged, in her lap or a scene
                if (_debug.Value && hg != null && Input.GetMouseButton(0) && Time.time >= _hDbgAt) { _hDbgAt = Time.time + 1f; Log.LogInfo($"[Hands] gate pressing={pressing} leg={_strokeFoot} stroke={_strokeG != null} charge={_chargeG != null} climb={IsClimbing()} shrunk={ShrunkNow} pose={(Plugin_Active.Poses.TryGetValue(hg, out Pose dp) ? dp.ToString() : "none")} held={Time.frameCount - Plugin_Active.HeldFrame}"); }
            }
            _handsCircle = pressing && !chestPress && Input.GetMouseButton(1);
            if (pressing)
            {
                var ng = legPress ? _strokeG : chestPress ? hugG : anyPress ? anyG : _chargeG;
                if (ng != _handsG || chestPress != _handsChest || buttPress != _handsButt || anyPress != _handsAny) { _handsHaveTarget = false; _handsSmoothOn = false; }
                _handsG = ng; _handsChest = chestPress; _handsButt = buttPress; _handsAny = anyPress;
            }
            if (pressing && _handsHeldFrom < 0f) _handsHeldFrom = Time.time;
            if (!pressing) _handsHeldFrom = -1f;
            bool want = pressing && Time.time - _handsHeldFrom > 0.15f && FindArms();   // a quick poke stays a poke
            var pa = PlayerDriver.LocalPlayer != null ? PlayerDriver.LocalPlayer.animator : null;
            if (want)
            {
                var cam = Camera.main;
                if (cam != null)
                {
                    Vector3 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector3(Screen.width / 2f, Screen.height / 2f) : Input.mousePosition;
                    // Picking bakes her meshes: only ~12 times a second, and only when the mouse moved.
                    bool ok = false; MeshPick.Hit hp = default;
                    if (!_handsHaveTarget || Time.time >= _handsPickAt)   // you or the camera may move too, not only the mouse
                    {
                        _handsPickAt = Time.time + 0.05f; _handsMouseAt = mouse;
                        _hRays[0] = ViewRay(cam, mouse);
                        Vector3 cp = cam.transform.position;
                        _hRays[1] = _handsSmoothOn ? new Ray(cp, (_handsSmoothP - _handsSideVec) - cp) : _hRays[0];
                        _hRays[2] = _handsSmoothOn ? new Ray(cp, (_handsSmoothP + _handsSideVec) - cp) : _hRays[0];
                        MeshPick.PickMany(_handsG, _hRays, _hHits, _hOk);
                        ok = _hOk[0]; hp = _hHits[0];
                        for (int i = 0; i < 2; i++)
                        {
                            var hh = _hHits[i + 1];
                            bool good = _hOk[i + 1] && PartOk(hh.part)
                                        && (!ok || (hh.point - hp.point).magnitude < Mathf.Max(0.01f, _handsSideVec.magnitude) * 3f);
                            _hHas[i] = good && _handsSmoothOn;
                            if (_hHas[i])
                            {
                                _hBone[i] = HandsBone(_handsG, hh.point);
                                if (_hBone[i] != null) { _hLocalP[i] = _hBone[i].InverseTransformPoint(hh.point); _hLocalN[i] = _hBone[i].InverseTransformDirection(hh.normal); }
                                else _hHas[i] = false;
                            }
                        }
                        bool onLeg = ok && PartOk(hp.part)
                                     && (_armReach <= 0f || IsClimbing() || hp.distance <= _armReach);   // out of your arms' reach: let go (climbing: you are on her anyway; shrunk, the arms' size is off)
                        if (_debug.Value && !onLegDbgSame(ok, PartOk(hp.part), hp.distance)) Log.LogInfo($"[Hands] hit ok={ok} part={hp.part} partOk={PartOk(hp.part)} dist={hp.distance:F3} reach={_armReach:F3} climb={IsClimbing()} shrunk={ShrunkNow}");
                        if (!onLeg) { if (_handsLostSince < 0f) _handsLostSince = Time.time; }
                        else _handsLostSince = -1f;
                        if (onLeg)
                        {
                            // Kept on her leg bone: her idle sway carries the hands along (no sinking in between picks).
                            _handsBone = HandsBone(_handsG, hp.point);
                            // On her toes: the hands close around them and squeeze (no stroking, the grip stays put).
                            var toes = ToesNear(_handsG, hp.point);
                            if (ToeGrip && !_handsChest && !_handsGrip && toes != null && !_handsHaveTarget) { _handsGrip = true; _handsBone = toes; }
                            if (_handsGrip) { if (_handsHaveTarget) goto skipRetarget; _handsBone = toes ?? _handsBone; }
                            if (_handsBone != null) { _handsLocalP = _handsBone.InverseTransformPoint(hp.point); _handsLocalN = _handsBone.InverseTransformDirection(hp.normal); }
                            _handsTarget = hp.point; _handsNormal = hp.normal; _handsHaveTarget = true;
                            _handsMesh = hp.renderer; _handsPart = hp.part; _handsPartPoint = hp.point;
                            _handsBare = _handsAny ? (hp.part == BodyPart.Head ? false : hp.part == BodyPart.ButtLeft || hp.part == BodyPart.ButtRight ? IsAkipo(_handsG) : BareSkin(_handsG, hp)) : _handsButt ? (hp.part == BodyPart.Tummy ? BareSkin(_handsG, hp) : IsAkipo(_handsG)) : BareSkin(_handsG, hp);
                        skipRetarget:;
                        }
                    }
                    if (_debug.Value && Time.time >= _handsLogAt) { _handsLogAt = Time.time + 1f; Log.LogInfo($"[Hands] pick ok={ok} part={hp.part} dist={hp.distance:0.00} target={_handsHaveTarget} mesh={hp.renderer} bare={_handsBare} w={_handsW:0.00}"); }
                    // high or low hold, from where on the screen your hands are
                    try { pa?.animator?.SetFloat("FootStopBlend", Mathf.Clamp01(mouse.y / Screen.height)); } catch { }
                }
                if (!_handsUp && pa?.animator != null) { try { pa.animator.ResetTrigger("Idle"); pa.animator.SetTrigger("FootStop"); } catch { } _handsUp = true; Log.LogInfo("[Hands] up"); }
            }
            else if (_handsUp)
            {
                try { pa?.animator?.ResetTrigger("FootStop"); pa?.animator?.SetTrigger("Idle"); } catch { }
                _handsUp = false; Log.LogInfo("[Hands] down");
            }
            if (!pressing) _handsLostSince = -1f;
            bool lost = _handsLostSince > 0f && Time.time - _handsLostSince > 0.2f;   // walked away / off her leg: the hands draw back
            bool show = want && _handsHaveTarget && !lost;
            _handsW = Mathf.MoveTowards(_handsW, show ? 1f : 0f, Time.deltaTime * (show ? 9f : 3f));   // a massage: both hands are on her right away
            if (_handsW <= 0f) { _markPrevPos[0] = _markPrevPos[1] = Vector3.zero; _handsGrip = false; }
            if (_handsW <= 0f) { _handsHaveTarget = false; _handsSmoothOn = false; _handsScale = 0f; _hHas[0] = _hHas[1] = false; _hSmoothOn[0] = _hSmoothOn[1] = false; }
            if (_handsW <= 0f) foreach (var sh in _hShadow) if (sh != null && sh.activeSelf) sh.SetActive(false);
        }

        // ---------------------------------------------------------------- a poke / slap with your own right hand
        private float _jabStart = -1f, _jabScale;
        private Vector3 _jabP, _jabN;
        private bool _jabSlap;

        private bool _jabRight = true, _jabPalm;

        private void StartJab(Vector3 p, Vector3 n, bool slap, bool right = true, Giantess target = null, bool palm = false)
        {
            if (!_hands3D.Value) return;
            _jabPalm = palm;
            if (target != null && !IsClimbing() && !(Plugin_Active.Poses.TryGetValue(target, out Pose tp) && tp == Pose.Free)) return;   // only at the one you can walk up to
            if (Time.frameCount - Plugin_Active.HeldFrame <= 3 || (!IsClimbing() && !Plugin_Active.Poses.Any(kv => kv.Key != null && kv.Value == Pose.Free))) return;   // only while you can move about
            if (!FindArms()) return;
            if (_handsW > 0f) { _handsW = 0f; _handsHaveTarget = false; _handsSmoothOn = false; _hHas[0] = _hHas[1] = false; _hSmoothOn[0] = _hSmoothOn[1] = false; }   // the resting hands give way to the poke
            _jabStart = Time.time; _jabP = p; _jabN = n.sqrMagnitude > 1e-6f ? n.normalized : Vector3.up; _jabSlap = slap; _jabScale = 0f; _jabRight = right; _lastJabRight = right; _lastJabAt = Time.time;
        }

        /// <summary>Right hand only: in, a short touch, back out (~0.3 s). Index finger out for a poke, open palm for a slap.</summary>
        private bool ApplyJab()
        {
            var cam = Camera.main;
            float dur = (_jabSlap ? 0.36f : 0.34f) * (_debug.Value && Input.GetKey(KeyCode.LeftAlt) ? 5f : 1f), t = (Time.time - _jabStart) / dur;   // debug: hold Left Alt for slow motion
            bool r = _jabRight;
            Transform palmJ = r ? _palmR : _palmL, bicepJ = r ? _bicepR : _bicepL, foreJ = r ? _foreR : _foreL, midJ = r ? _midR : _midL, thumbJ = r ? _thumbR : _thumbL;
            var fingJ = r ? _fingersR : _fingersL; var thumbsJ = r ? _thumbsR : _thumbsL;
            if (cam == null || t >= 1f || palmJ == null || bicepJ == null || foreJ == null || midJ == null || thumbJ == null)
            {
                _jabStart = -1f;
                _armsT.localPosition = _armsBaseLocal; _armsT.localScale = _armsBaseScale;
                if (_fingersBent) { RestFingers(); _fingersBent = false; }
                return false;
            }
            RestFingers(); _fingersBent = true;
            _armsT.localPosition = _armsBaseLocal; _armsT.localScale = _armsBaseScale;
            float armLen = Vector3.Distance(bicepJ.position, foreJ.position) + Vector3.Distance(foreJ.position, palmJ.position);
            float dcam = Vector3.Distance(cam.transform.position, _jabP);
            if (_jabScale <= 0f) _jabScale = armLen > 1e-4f ? Mathf.Clamp(dcam * 1.15f / armLen, 0.05f, 1f) : 1f;
            _armsT.localScale = _armsBaseScale * _jabScale;
            // in fast, a moment on her skin, back a little slower
            float reach = t < 0.35f ? Mathf.SmoothStep(0f, 1f, t / 0.35f) : t < 0.5f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (t - 0.5f) / 0.5f);
            float w = Mathf.Clamp01(Mathf.Min(t / 0.12f, (1f - t) / 0.2f));
            float handLen = Vector3.Distance(palmJ.position, midJ.position) * 2.2f;
            Vector3 toward = (_jabP - cam.transform.position).normalized;
            Vector3 goal; Vector3 n, fingersWant;
            // A poke: flat hand, fingers together and straight, the fingertips to the spot.
            // Wound up (power): a fist, the knuckles to the spot. Palm facing down either way.
            Vector3 dir = Vector3.Slerp(toward, -_jabN, 0.4f).normalized;
            if (_jabPalm)
            {
                // a slap: the open palm flat onto her skin, swung in from your side
                n = _jabN;
                fingersWant = Vector3.ProjectOnPlane(cam.transform.up, n); if (fingersWant.sqrMagnitude < 1e-4f) fingersWant = Vector3.ProjectOnPlane(cam.transform.forward, n);
                fingersWant.Normalize();
                Vector3 c = _jabP + n * handLen * 0.12f - fingersWant * handLen * 0.35f;
                goal = c + (cam.transform.right * (r ? 0.9f : -0.9f) + n * 0.6f) * handLen * (1f - reach);
                ReachIK(bicepJ, foreJ, palmJ, Vector3.Lerp(palmJ.position, goal, w), -cam.transform.up + cam.transform.right * (r ? 0.6f : -0.6f));
                LayPalm(palmJ, midJ, thumbJ, n, fingersWant, w, r);
                return true;
            }
            fingersWant = dir;
            n = Vector3.ProjectOnPlane(cam.transform.up, dir).normalized; if (n.sqrMagnitude < 1e-4f) n = cam.transform.up;
            float tip = handLen * (_jabSlap ? 0.5f : 0.95f);   // palm to the knuckles / to the fingertips
            Vector3 contact = _jabP - dir * tip;
            goal = contact - dir * handLen * 1.1f * (1f - reach);
            ReachIK(bicepJ, foreJ, palmJ, Vector3.Lerp(palmJ.position, goal, w), -cam.transform.up + cam.transform.right * (r ? 0.6f : -0.6f));
            if (_jabSlap)
            {
                // the fist: wrist up a bit (the hand tilted up from the punch line, not hanging)
                fingersWant = (fingersWant + cam.transform.up * 0.45f).normalized;
                n = Vector3.ProjectOnPlane(cam.transform.up, fingersWant).normalized; if (n.sqrMagnitude < 1e-4f) n = cam.transform.up;
            }
            LayPalm(palmJ, midJ, thumbJ, n, fingersWant, w, r);
            if (_jabSlap && fingJ != null)
            {
                FistFingers(fingJ, n, w);   // a fist: each finger rolled up joint by joint
                TuckThumb(thumbsJ, fingJ, w);
                // and the thumb further in, under the palm, its joints curled
                if (thumbsJ != null && thumbsJ.Length >= 3)
                {
                    for (int j = 0; j < 3; j++)
                    {
                        Vector3 seg = (j < 2 ? thumbsJ[j + 1].position - thumbsJ[j].position : thumbsJ[2].position - thumbsJ[1].position);
                        Vector3 ax = Vector3.Cross(seg, -n);
                        if (ax.sqrMagnitude < 1e-12f) continue;
                        thumbsJ[j].rotation = Quaternion.AngleAxis((j == 0 ? 25f : 35f) * w, ax.normalized) * thumbsJ[j].rotation;
                    }
                }
            }
            return true;
        }

        /// <summary>After the game's own LateUpdate: slide the arms so the palms rest on her skin.</summary>
        private void ApplyHands()
        {
            if (_armsT == null) return;
            if (_handsW <= 0f && _jabStart > 0f && ApplyJab()) return;
            if (_handsW <= 0f || !_handsHaveTarget || _palmL == null || _palmR == null)
            {
                if (_handsW <= 0f && (_armsT.localPosition != _armsBaseLocal || _armsT.localScale != _armsBaseScale)) { _armsT.localPosition = _armsBaseLocal; _armsT.localScale = _armsBaseScale; }
                if (_handsW <= 0f && _fingersBent) { RestFingers(); _fingersBent = false; }
                return;
            }
            RestFingers(); _fingersBent = true;
            _armsT.localPosition = _armsBaseLocal; _armsT.localScale = _armsBaseScale;
            if (_handsBone != null) { _handsTarget = _handsBone.TransformPoint(_handsLocalP); _handsNormal = _handsBone.TransformDirection(_handsLocalN); }
            // Picks come ~12 times a second: glide between them instead of jumping.
            if (!_handsSmoothOn) { _handsSmoothP = _handsTarget; _handsSmoothN = _handsNormal; _handsPrevP = _handsTarget; _handsSway = 0f; _handsSmoothOn = true; }
            float k = 1f - Mathf.Exp(-9f * Time.deltaTime);
            _handsSmoothP = Vector3.Lerp(_handsSmoothP, _handsTarget, k);
            _handsSmoothN = Vector3.Slerp(_handsSmoothN, _handsNormal, k);
            Vector3 tgtP = _handsSmoothP, tgtN = _handsSmoothN;
            // The arms stay where they are (under your view, like carrying something); they are scaled to her distance
            // and bent at shoulder and elbow so the palms reach her skin, side by side.
            var camS = Camera.main;
            if (camS == null || _bicepL == null || _bicepR == null || _foreL == null || _foreR == null) return;
            float w = Mathf.SmoothStep(0f, 1f, _handsW);
            float armLen = Vector3.Distance(_bicepL.position, _foreL.position) + Vector3.Distance(_foreL.position, _palmL.position);
            _armReach = armLen * 1.1f;   // measured at full size (the scale is reset above)
            float dcam = Vector3.Distance(camS.transform.position, tgtP);
            // Distance is taken up at the elbows: the arms only shrink a little (very close), the rest is bending.
            // The size glides (no bouncing while she sways or you step).
            float scaleTo = armLen > 1e-4f ? Mathf.Clamp(dcam * 1.15f / armLen, 0.05f, ShrunkNow ? ShrinkArmGrow() : 1f) : 1f;   // shrunk: the arms may grow back toward their normal reach
            _handsScale = _handsScale <= 0f ? scaleTo : Mathf.Lerp(_handsScale, scaleTo, 1f - Mathf.Exp(-4f * Time.deltaTime));
            _armsT.localScale = _armsBaseScale * Mathf.Lerp(1f, _handsScale, w);
            Vector3 n0 = tgtN.sqrMagnitude > 1e-6f ? tgtN.normalized : -camS.transform.forward;
            float handLen = _midL != null ? Vector3.Distance(_palmL.position, _midL.position) * 2.2f : dcam * 0.2f;   // at the arms' current size
            float thick = handLen * 0.12f;   // the palm's thickness: rest on the skin, not in it (or above it)
            // At the edge of your reach only the fingertips touch (massaging with them); close enough: the whole palm.
            float reachRatio = armLen > 1e-4f ? dcam * 1.15f / (armLen * (ShrunkNow ? ShrinkArmGrow() : 1f)) : 0f;
            _handsTip = Mathf.Lerp(_handsTip, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.8f, 1.05f, reachRatio)), 1f - Mathf.Exp(-6f * Time.deltaTime));
            _handsSideVec = Vector3.ProjectOnPlane(camS.transform.right, n0).normalized * dcam * Mathf.Tan(camS.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.245f;   // a little gap between the hands
            Vector3 before = (_palmL.position + _palmR.position) * 0.5f;

            // Sway: stroking sideways, the wrists lead and the fingers trail behind.
            float distS = Mathf.Max(0.01f, dcam);
            float lateral = Time.deltaTime > 0f ? Vector3.Dot(tgtP - _handsPrevP, camS.transform.right) / distS / Time.deltaTime : 0f;
            _handsPrevP = tgtP;
            _handsSway = Mathf.Lerp(_handsSway, Mathf.Clamp(-lateral * 40f, -22f, 22f), 1f - Mathf.Exp(-6f * Time.deltaTime));

            // Climbing her leg: your left hand holds on (a fixed grip a little higher up), only the right one strokes.
            bool climb = !_handsGrip && !_handsChest && !_handsButt && _handsBone != null && IsClimbing();
            if (climb && _anchorBone == null)   // one grip per climb: it stays put
            {
                Vector3 up = _handsG != null ? _handsG.transform.up : Vector3.up;
                Vector3 side = _handsSideVec.sqrMagnitude > 1e-8f ? _handsSideVec.normalized : camS.transform.right;
                // a different height each time: sometimes above, sometimes below the stroking hand (as when climbing)
                float lvl = -1.3f;   // below the stroking hand
                Vector3 ap = tgtP + Vector3.ProjectOnPlane(up, n0).normalized * handLen * lvl - side * handLen * 0.45f;
                _anchorBone = _handsBone; _anchorLP = _handsBone.InverseTransformPoint(ap); _anchorLN = _handsBone.InverseTransformDirection(n0);
            }
            if (!climb || _handsW <= 0f) _anchorBone = null;

            for (int i = 0; i < 2; i++)
            {
                bool right = i == 1;
                bool holding = climb && !right;
                Transform bicep = right ? _bicepR : _bicepL, fore = right ? _foreR : _foreL, palm = right ? _palmR : _palmL;
                Transform mid = right ? _midR : _midL, thumb = right ? _thumbR : _thumbL;
                // this hand's spot: its own pick if it found her skin, else beside the middle one
                Vector3 hp = tgtP + (right ? _handsSideVec : -_handsSideVec), hn = n0;
                if (_hHas[i] && _hBone[i] != null && !_handsGrip) { hp = _hBone[i].TransformPoint(_hLocalP[i]); hn = _hBone[i].TransformDirection(_hLocalN[i]).normalized; }
                if (_handsCircle && !climb && !_handsGrip)
                {
                    // both buttons: the hands a little further apart, each drawing slow circles on her skin
                    Vector3 sd = _handsSideVec.sqrMagnitude > 1e-8f ? _handsSideVec.normalized : camS.transform.right;
                    Vector3 up2 = Vector3.Cross(hn, sd).normalized;
                    float ang = Time.time * Mathf.PI * 2f * 0.6f * (right ? 1f : -1f);
                    hp += sd * (right ? 1f : -1f) * handLen * 0.3f + (sd * Mathf.Cos(ang) + up2 * Mathf.Sin(ang)) * handLen * 0.22f;
                }
                if (climb) { if (holding) { hp = _anchorBone.TransformPoint(_anchorLP); hn = _anchorBone.TransformDirection(_anchorLN).normalized; } else { hp = tgtP; hn = n0; } }
                if (_handsGrip)
                {
                    // around her toes from both sides, palms facing each other
                    Vector3 sideDir = _handsSideVec.sqrMagnitude > 1e-8f ? _handsSideVec.normalized : camS.transform.right;
                    float gap = handLen * 0.32f;
                    hp = tgtP + sideDir * (right ? gap : -gap);
                    hn = (right ? sideDir : -sideDir);   // "skin" faces the hand: the palm presses toward the toes
                }
                if (!_hSmoothOn[i]) { _hSmoothP[i] = hp; _hSmoothN[i] = hn; _hSmoothOn[i] = true; }
                if (holding) { _hSmoothP[i] = hp; _hSmoothN[i] = hn; }   // a grip doesn't glide: it is where it is
                _hSmoothP[i] = Vector3.Lerp(_hSmoothP[i], hp, k);
                _hSmoothN[i] = Vector3.Slerp(_hSmoothN[i], hn, k).normalized;
                hp = _hSmoothP[i]; hn = _hSmoothN[i];

                // palm orientation for this spot
                Vector3 n = hn;
                float graze = 1f - Mathf.Clamp01(Vector3.Dot(n, -camS.transform.forward));
                if (!_handsGrip) n = Vector3.Slerp(n, -camS.transform.forward, graze * 0.55f).normalized;   // at her leg's edge: lean toward you
                Vector3 fingersWant = Vector3.ProjectOnPlane(camS.transform.up, n);
                if (fingersWant.sqrMagnitude < 1e-4f) fingersWant = Vector3.ProjectOnPlane(camS.transform.forward, n);
                fingersWant = Quaternion.AngleAxis(_handsGrip || holding ? 0f : _handsSway, n) * fingersWant.normalized;
                Vector3 goal = hp + hn * (thick - Dent3D.DepthNow);   // into the dent her skin makes
                if (_handsTip > 0.01f && !_handsGrip && !holding)
                {
                    // fingertips: the wrist stays back from her skin, the fingers reach down to it
                    goal += (hn * 0.75f - fingersWant * 0.35f) * handLen * _handsTip;
                    var tilt = Quaternion.AngleAxis(55f * _handsTip, Vector3.Cross(fingersWant, -n));
                    fingersWant = tilt * fingersWant; n = tilt * n;
                }
                ReachIK(bicep, fore, palm, Vector3.Lerp(palm.position, goal, w), -camS.transform.up + camS.transform.right * (right ? 0.6f : -0.6f));
                LayPalm(palm, mid, thumb, n, fingersWant.normalized, w, right);
                if (_handsGrip)
                {
                    // squeezing: the fingers wrap around, tightening and easing in a slow rhythm
                    float squeeze = 0.5f + 0.5f * Mathf.Sin(Time.time * 2f * Mathf.PI * 0.9f);
                    GripFingers(right ? _fingersR : _fingersL, right ? _thumbsR : _thumbsL, hn, 45f + 30f * squeeze, w);
                }
                else if (holding) { SpreadFingers(_fingersL, _thumbsL, 1f, w); GripFingers(_fingersL, _thumbsL, hn, 32f, w); }   // holding on: fingers spread wide, gripping a little
                else CurlFingers(right ? _fingersR : _fingersL, hp, hn, thick, w);
                if (!holding) TuckThumb(right ? _thumbsR : _thumbsL, right ? _fingersR : _fingersL, w);
                Vector3 ctr = mid != null ? (palm.position + mid.position) * 0.5f : palm.position;
                _pairSkin[i] = ctr - hn * Vector3.Dot(ctr - hp, hn); _pairN[i] = hn;
                // (a contact shadow under the hands looked poor on her curved skin: left out)
            }
            // One mark for both hands (two overlapping marks would double the color between them).
            {
                if (climb) _pairSkin[0] = _pairSkin[1];   // only the stroking hand leaves a mark
                Vector3 across = _pairSkin[1] - _pairSkin[0];
                Vector3 nAvg = (_pairN[0] + _pairN[1]).normalized;
                if (_handsBare) LeaveMark(0, (_pairSkin[0] + _pairSkin[1]) * 0.5f, nAvg, handLen, w, across.magnitude, across);
            }
            // Her soft parts give way under your palms: calf, thigh, butt (a real dent in her skin mesh).
            if (_skinDent.Value)
            {
                bool butt = _handsPart == BodyPart.ButtLeft || _handsPart == BodyPart.ButtRight || (_handsPart == BodyPart.Tummy && IsButtArea(_handsG, _handsPartPoint));
                bool leg = _handsPart == BodyPart.Leg, arm = _handsPart == BodyPart.Arm;
                bool breast = _handsPart == BodyPart.BreastLeft || _handsPart == BodyPart.BreastRight;
                if (breast && w > 0.05f)
                {
                    // her breasts: a dent under your palms, and the physics gives way a little too
                    Dent3D.Press(_handsG, _handsMesh, _pairSkin[0], _pairN[0], _pairSkin[1], _pairN[1], handLen * 0.8f, handLen * 0.16f * 1.2f * w);
                    var bo = _handsG?.variation?.currentOutfitVariation;
                    var bc = bo == null ? null : _handsPart == BodyPart.BreastLeft ? bo.Breast_L : bo.Breast_R;
                    if (bc != null && bc.isActiveAndEnabled && Time.time >= _physPushAt)
                    {
                        _physPushAt = Time.time + 0.3f;
                        bc.AddForce(-(_pairN[0] + _pairN[1]).normalized, _jiggleForce.Value * 0.2f * PlayerSizeFactor());
                    }
                }
                // Where her outfit has physics there (the twins' thighs and butt), your hands push that instead.
                MagicaCloth2.MagicaCloth[] phys = null;
                if (butt || leg)
                {
                    var an = _handsG != null ? _handsG.animator : null;
                    bool thigh = an != null && (_handsBone == an.GetBoneTransform(HumanBodyBones.LeftUpperLeg) || _handsBone == an.GetBoneTransform(HumanBodyBones.RightUpperLeg));
                    var hipsT = an != null ? an.GetBoneTransform(HumanBodyBones.Hips) : null;
                    bool herLeft = hipsT != null && Vector3.Dot(_handsPartPoint - hipsT.position, _handsG.transform.right) < 0f;
                    var o = _handsG?.variation?.currentOutfitVariation;
                    if (o != null) phys = butt ? (herLeft ? o.ButtPhysics_L : o.ButtPhysics_R) : thigh ? (herLeft ? o.ThighPhysics_L : o.ThighPhysics_R) : null;
                    if (phys != null && !phys.Any(c => c != null && c.isActiveAndEnabled)) phys = null;
                }
                if (phys != null && w > 0.05f)
                {
                    if (Time.time >= _physPushAt)
                    {
                        // a push every so often while you press – more when you rub
                        _physPushAt = Time.time + 0.25f;
                        Vector3 dir = -(_pairN[0] + _pairN[1]).normalized;
                        float rub = Mathf.Clamp01((_markSpeed[0] + _markSpeed[1]) * 0.5f);
                        foreach (var c in phys) if (c != null && c.isActiveAndEnabled) c.AddForce(dir, _jiggleForce.Value * (0.25f + 0.5f * rub) * PlayerSizeFactor());
                    }
                }
                else if ((butt || leg || arm) && !_handsGrip && w > 0.05f)
                {
                    float soft = butt ? 1.4f : arm ? 0.6f : Softness(_handsG, _handsBone, n0);   // her butt: the softest; arms: firmer
                    int last = climb ? 1 : 0;   // climbing: only the stroking hand presses
                    Dent3D.Press(_handsG, _handsMesh, _pairSkin[last], _pairN[last], _pairSkin[1], _pairN[1], handLen * 0.8f, handLen * 0.16f * soft * w);
                }
            }
            if (_debug.Value && Time.time >= _handsLogAt - 0.5f && Time.time < _handsLogAt - 0.48f)
                Log.LogInfo($"[Hands] palms {before} -> {(_palmL.position + _palmR.position) * 0.5f}, arms local {_armsT.localPosition}");
        }

        /// <summary>Bend each finger at its first two joints so the fingertip comes to her skin (down or up, within limits).</summary>
        private static void CurlFingers(Transform[][] fingers, Vector3 surfP, Vector3 n, float thick, float w)
        {
            if (fingers == null || w <= 0f) return;
            foreach (var f in fingers)
            {
                Transform j1 = f[0], j2 = f[1], j3 = f[2];
                Vector3 tip = j3.position + (j3.position - j2.position);
                float h = Vector3.Dot(tip - surfP, n) - thick * 0.4f;   // fingertip height over her skin
                Vector3 v = tip - j1.position;
                Vector3 vt = v - n * h;
                float ang = Vector3.SignedAngle(v, vt, Vector3.Cross(v, vt).sqrMagnitude > 1e-10f ? Vector3.Cross(v, vt) : Vector3.up);
                if (Mathf.Abs(ang) < 0.5f) continue;
                Vector3 axis = Vector3.Cross(v, vt).normalized;
                // curl down up to 60°, lift (bend back) only a little
                float a = Mathf.Clamp(Vector3.Angle(v, vt), 0f, h > 0f ? 60f : 20f) * w;
                j1.rotation = Quaternion.AngleAxis(a * 0.55f, axis) * j1.rotation;
                j2.rotation = Quaternion.AngleAxis(a * 0.45f, axis) * j2.rotation;
            }
        }

        /// <summary>The thumb folds in along the index finger (a flat, stroking hand – not a "stop" hand).</summary>
        private static void TuckThumb(Transform[] thumb, Transform[][] fingers, float w)
        {
            if (thumb == null || fingers == null || fingers.Length == 0 || w <= 0f) return;
            var index = fingers[0];
            Vector3 tip = thumb[2].position + (thumb[2].position - thumb[1].position);
            Vector3 v = tip - thumb[0].position;
            // aim the thumb tip at the side of the index finger's middle joint
            Vector3 want = index[1].position - thumb[0].position;
            if (v.sqrMagnitude < 1e-10f || want.sqrMagnitude < 1e-10f) return;
            var full = Quaternion.FromToRotation(v, want);
            thumb[0].rotation = Quaternion.Slerp(Quaternion.identity, full, 0.4f * w) * thumb[0].rotation;
        }

        // Stroked skin: a faint warm flush where your hands went, fading slowly.
        private sealed class Mark { public GameObject go; public MeshRenderer mr; public Transform bone; public Vector3 lp, ln; public float born, size, sizeX, red, soft = 1f, life = MarkLife, power; public Vector3 lr; public bool press; public float lastHeld; public int kind; public float dim = 1f; }   // kind: 0 trail, 1 impact, 2 impact flare

        /// <summary>
        /// How much her skin gives at this spot (0..1): the thigh and calf are soft, the shin's front, the knee and
        /// the top of the foot are hard (bone right under the skin) – pressing there barely changes the color.
        /// </summary>
        private static float Softness(Giantess g, Transform bone, Vector3 n)
        {
            var anim = g != null ? g.animator : null;
            if (anim == null || bone == null) return 1f;
            Vector3 fwd = g.transform.forward;
            bool lower = bone == anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg) || bone == anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            bool foot = bone == anim.GetBoneTransform(HumanBodyBones.LeftFoot) || bone == anim.GetBoneTransform(HumanBodyBones.RightFoot);
            float front = Vector3.Dot(n.normalized, fwd);
            if (lower) return Mathf.Lerp(0.9f, 0.3f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.2f, 0.6f, front)));   // calf soft, shin hard
            if (foot) return Vector3.Dot(n.normalized, g.transform.up) > 0.3f ? 0.35f : 0.6f;   // top of the foot hard, sole firmer
            return 1f;   // thigh
        }
        private readonly List<Mark> _marks = new List<Mark>();
        private readonly Vector3[] _lastMarkAt = new Vector3[2];
        private MaterialPropertyBlock _markMpb;
        private Material _markMat;
        private const float MarkLife = 15f;
        private readonly Mark[] _pressMark = new Mark[2];
        private readonly List<(Vector3 c, float r, float f)> _pressNow = new List<(Vector3, float, float)>();
        private readonly Vector3[] _markPrevPos = new Vector3[2];
        private readonly float[] _markSpeed = new float[2];

        /// <summary>Touching her glasses leaves a fingerprint smudge on the lens for a while.</summary>
        private Mark NewMark()
        {
            if (_markMat == null)
            {
                Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
                if (sh == null) return null;
                _markMat = new Material(sh) { mainTexture = _blobTex ??= MakeBlobTexture(), renderQueue = 3000 };
                if (_markMat.HasProperty("_BaseMap")) _markMat.SetTexture("_BaseMap", _markMat.mainTexture);
                _markMpb = new MaterialPropertyBlock();
            }
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "LFPokeMark";
            var col = go.GetComponent<Collider>(); if (col != null) Destroy(col);
            DontDestroyOnLoad(go);
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = _markMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            return new Mark { go = go, mr = go.GetComponent<MeshRenderer>() };
        }

        private float _lastFootTap = -10f; private Giantess _lastFootTapG;
        private bool _impactHitOk; private Vector3 _impactPoint, _impactNormal;

        /// <summary>
        /// A hard (wound-up) poke or slap leaves a mark, following the skin's "triple response": a moment of pallor,
        /// a red mark rising within seconds where you hit, a wider, fainter flush spreading around it over the next
        /// ~15–30 s, then a slow fade (minutes in life – here up to about a minute and a half, by power).
        /// </summary>
        /// <summary>Her hip width (a measure of her size); 0 if unknown.</summary>
        private static float BodyScale(Giantess g)
        {
            try
            {
                var a = g?.animator; if (a == null) return 0f;
                var l = a.GetBoneTransform(HumanBodyBones.LeftUpperLeg); var r = a.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                return l != null && r != null ? Vector3.Distance(l.position, r.position) : 0f;
            }
            catch { return 0f; }
        }

        /// <summary>
        /// Akipo's skin under her skirt (upper thigh, butt) is baked darker in her texture: a mark there would glow.
        /// Much fainter there.
        /// </summary>
        private static float MarkDim(Giantess g, Vector3 p)
        {
            if (!IsAkipo(g)) return 1f;
            if (IsButtArea(g, p) || OnThigh(g, p, 0.45f)) return 0.3f;
            return 1f;
        }

        private void ImpactMark(Giantess g, Vector3 p, Vector3 n, float charge, bool butt, float sizeMul = 1f, bool flare = true)
        {
            if (g == null) return;
            if (Plugin_Active.Poses.TryGetValue(g, out Pose mp) && mp == Pose.Hug) return;   // too close up in a hug: no marks
            // the nearest of her bones – the breast/butt physics bones included, so the mark jiggles along
            Transform best = null; float bd = float.MaxValue;
            foreach (var t in g.GetComponentsInChildren<Transform>())
            {
                if (t.GetComponent<Renderer>() != null) continue;
                float d = (t.position - p).sqrMagnitude; if (d < bd) { bd = d; best = t; }
            }
            // On her chest: ride the moving cloth-physics bones (their root stays at rest), so the mark bounces along.
            try
            {
                var o = g.variation?.currentOutfitVariation;
                Transform cb = null; float cd = float.MaxValue;
                foreach (var root in new[] { BreastRoot(o?.Breast_L), BreastRoot(o?.Breast_R) })
                    if (root != null)
                        foreach (var t in root.GetComponentsInChildren<Transform>())
                        {
                            if (t == root) continue;
                            float d = (t.position - p).sqrMagnitude; if (d < cd) { cd = d; cb = t; }
                        }
                if (cb != null && cd <= bd * 4f + 1e-6f) best = cb;
            }
            catch { }
            if (best == null) return;
            var cam = Camera.main;
            float dcam = cam != null ? Vector3.Distance(cam.transform.position, p) : 1f;
            // her own size, not how far you are: the same poke leaves the same spot near or far
            float body = BodyScale(g);
            float size = (body > 0f ? body * 2.5f : dcam) * (butt ? 0.22f : 0.09f) * (0.8f + 0.4f * charge) * sizeMul;
            // Again on the same spot (rubbing her cheek, pokes in a row): the existing mark lasts longer and deepens a little.
            foreach (var old in _marks)
                if (old.kind == 1 && old.go.activeSelf && old.bone == best && (old.bone.TransformPoint(old.lp) - p).magnitude < old.size * 0.5f)
                {
                    float age = Time.time - old.born;
                    old.power = Mathf.Min(Mathf.Max(old.power, charge) + 0.04f, Mathf.Max(old.power, 0.5f));
                    if (age > 2f) old.born = Time.time - 2f;   // already red: stays red, the fade starts over
                    old.life = Mathf.Max(old.life, 30f + 60f * charge);
                    return;
                }   // a palm on her butt, fingertips on her chest
            var impacts = _marks.Where(x => x.kind != 0 || x.press).ToList();
            for (int k = 1; k <= (flare ? 2 : 1); k++)
            {
                Mark m = impacts.Count(x => x.kind == k) < 12 ? NewMark() : impacts.Where(x => x.kind == k).OrderBy(x => x.born).First();
                if (m == null) return;
                if (!_marks.Contains(m)) _marks.Add(m);
                m.kind = k; m.press = false; m.bone = best; m.sizeX = 0f;
                m.lp = best.InverseTransformPoint(p); m.ln = best.InverseTransformDirection(n);
                m.born = Time.time; m.power = charge; m.soft = 1f; m.red = 1f; m.dim = MarkDim(g, p);
                m.size = k == 1 ? size : size * 2.4f;
                m.life = k == 1 ? 30f + 60f * charge : 25f + 30f * charge;
                m.go.SetActive(true);
            }
            if (_debug.Value) Log.LogInfo($"[Mark] impact {(butt ? "butt" : "chest")} power {charge:0.00} size {size:0.000} (hips {body:0.000}, cam {dcam:0.00}), lasts {30f + 60f * charge:0}s");
        }

        /// <summary>
        /// Pressed skin turns pale under the palm (the blood is pushed away) and comes back within ~1.5 s after you
        /// lift. Rubbing – the faster, the more – leaves a trail that pales first, then flushes red as the blood
        /// returns, and fades slowly.
        /// </summary>
        private readonly Vector3[] _pairSkin = new Vector3[2], _pairN = new Vector3[2];

        private void LeaveMark(int i, Vector3 onSkin, Vector3 n, float handLen, float w, float span, Vector3 across)
        {
            if (_handsG == null) return;
            // how fast this hand moves over her skin, in hand lengths per second
            bool fresh = _markPrevPos[i] == Vector3.zero || (onSkin - _markPrevPos[i]).sqrMagnitude > handLen * handLen;   // just arrived: no speed yet
            float sp = !fresh && Time.deltaTime > 0f ? (onSkin - _markPrevPos[i]).magnitude / Mathf.Max(1e-4f, handLen) / Time.deltaTime : 0f;
            if (fresh) { _markSpeed[i] = 0f; _lastMarkAt[i] = onSkin; }
            _markPrevPos[i] = onSkin;
            _markSpeed[i] = Mathf.Lerp(_markSpeed[i], Mathf.Min(sp, 6f), 1f - Mathf.Exp(-5f * Time.deltaTime));
            var bone = HandsBone(_handsG, onSkin);
            if (bone == null) return;
            // the pale press under the palm
            var pm = _pressMark[i] ??= NewMark();
            if (pm == null) return;
            if (!_marks.Contains(pm)) { pm.press = true; _marks.Add(pm); }
            pm.bone = bone; pm.lp = bone.InverseTransformPoint(onSkin); pm.ln = bone.InverseTransformDirection(n);
            pm.size = handLen * 2.1f;   // the whole hand (palm and fingers as one), the soft edge reaching past it
            pm.sizeX = span + handLen * 1.9f; pm.lr = bone.InverseTransformDirection(across);
            pm.soft = Softness(_handsG, bone, n); pm.dim = MarkDim(_handsG, onSkin);
            if (Input.GetMouseButton(0) && w > 0.8f)
            {
                if (!pm.go.activeSelf || Time.time - pm.lastHeld > 0.3f) { pm.born = Time.time; pm.power = 0f; pm.go.SetActive(true); }   // a new press
                // holding still pushes the blood out (deeper the longer); moving on lets it back in
                pm.power = _markSpeed[i] < 0.35f ? pm.power + Time.deltaTime : Mathf.Max(0f, pm.power - Time.deltaTime * 2f);
                pm.lastHeld = Time.time;
            }
            // a trail where the hand travelled
            if (w < 0.8f || _handsGrip || _markSpeed[i] < 0.35f || (onSkin - _lastMarkAt[i]).sqrMagnitude < (handLen * 0.3f) * (handLen * 0.3f)) return;   // holding still: only the pale press
            _lastMarkAt[i] = onSkin;
            Mark m;
            var trail = _marks.Where(x => !x.press && x.kind == 0).ToList();
            float newRed = Mathf.Clamp01((_markSpeed[i] - 0.6f) / 2.4f);
            // Already flushed here: going over it again keeps it going (a little stronger), it doesn't pile up.
            var near = trail.FirstOrDefault(x => x.go.activeSelf && x.bone != null && Time.time - x.born < MarkLife
                                                 && (x.bone.TransformPoint(x.lp) - onSkin).magnitude < handLen * 0.6f);
            if (near != null)
            {
                near.red = Mathf.Min(1f, Mathf.Max(near.red, newRed) + 0.1f * newRed);
                float a = Time.time - near.born;
                if (a > 2.3f) near.born = Time.time - 2.3f;   // back to its peak, not to a fresh start
                return;
            }
            if (trail.Count < 80) { m = NewMark(); if (m == null) return; _marks.Add(m); }
            else m = trail.OrderBy(x => x.born).First();   // reuse the oldest
            m.bone = bone; m.lp = bone.InverseTransformPoint(onSkin); m.ln = bone.InverseTransformDirection(n);
            m.born = Time.time; m.size = handLen * 2.2f; m.kind = 0; m.life = MarkLife;
            m.sizeX = span + handLen * 2f; m.lr = bone.InverseTransformDirection(across);
            m.red = Mathf.Clamp01((_markSpeed[i] - 0.6f) / 2.4f);   // a slow stroke barely flushes; rubbing does
            m.soft = Softness(_handsG, bone, n); m.dim = MarkDim(_handsG, onSkin);
            m.go.SetActive(true);
        }

        /// <summary>Every frame: the flushes stay on her skin (they follow her leg) and fade away.</summary>
        private void UpdateMarks()
        {
            if (_marks.Count == 0) return;
            var cam = Camera.main;
            // Pressing into a flush pushes the blood out of it too: it fades under the hand, then comes back.
            _pressNow.Clear();
            foreach (var pm in _pressMark)
                if (pm != null && pm.go != null && pm.go.activeSelf && pm.bone != null)
                {
                    float since = Time.time - pm.lastHeld;
                    float refill = 1.2f + 1.8f * Mathf.Clamp01(pm.power / 4f);
                    // only a real press (held still a moment), only right under the hands
                    float f = Mathf.Clamp01((pm.power - 0.3f) / 0.7f) * (since <= 0.05f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, since / refill));
                    if (f > 0.01f) _pressNow.Add((pm.bone.TransformPoint(pm.lp), Mathf.Max(pm.size, pm.sizeX) * 0.35f, f * 0.85f));
                }
            foreach (var m in _marks)
            {
                if (m.go == null || !m.go.activeSelf) continue;
                float age = Time.time - m.born;
                Color pale = new Color(1f, 0.98f, 0.96f), flush = new Color(1f, 0.42f, 0.38f);
                Color c;
                if (m.press)
                {
                    // Pale while pressed (deeper the longer you hold still, up to ~1 s). After you lift, the color comes
                    // back – slower after a long press (refill ~1.2 s, up to ~3 s) – and a long press is followed by a
                    // short flush as the blood rushes back in (reactive hyperaemia).
                    float since = Time.time - m.lastHeld;
                    float hold = m.power;
                    float refill = 1.2f + 1.8f * Mathf.Clamp01(hold / 4f);
                    float flushLen = 2f + 4f * Mathf.Clamp01(hold / 4f);
                    if (m.bone == null || since > refill + flushLen) { m.go.SetActive(false); continue; }
                    float blanch = Mathf.Clamp01(hold / 1f) * 0.26f * m.soft;
                    float paleA = since <= 0.05f ? blanch : blanch * (1f - Mathf.SmoothStep(0f, 1f, since / refill));
                    float redA = since <= 0.05f ? 0f : 0.12f * m.soft * Mathf.Clamp01(hold / 3f)
                                 * Mathf.SmoothStep(0f, 1f, (since - refill * 0.5f) / (refill * 0.6f))
                                 * (1f - Mathf.SmoothStep(0f, 1f, (since - refill) / flushLen));
                    c = Color.Lerp(pale, flush, redA / Mathf.Max(1e-4f, redA + paleA)); c.a = Mathf.Max(paleA, redA);
                }
                else if (m.kind != 0)
                {
                    if (age > m.life || m.bone == null) { m.go.SetActive(false); continue; }
                    float fade = 1f - Mathf.SmoothStep(0f, 1f, (age - m.life * 0.3f) / (m.life * 0.7f));
                    if (m.kind == 1)
                    {
                        // pallor (~0.4 s), then the red mark: fast at first, deepening over ~8 s
                        float paleA = (1f - Mathf.SmoothStep(0f, 1f, age / 0.6f)) * 0.14f;
                        float rise = 0.55f * Mathf.SmoothStep(0f, 1f, (age - 0.3f) / 1.5f) + 0.45f * Mathf.SmoothStep(0f, 1f, (age - 1f) / 8f);
                        float redA = (0.16f + 0.14f * m.power) * rise * fade;
                        c = Color.Lerp(pale, new Color(0.95f, 0.3f, 0.28f), redA / Mathf.Max(1e-4f, redA + paleA)); c.a = Mathf.Max(paleA, redA);
                    }
                    else
                    {
                        // the flare: a wider, fainter pink spreading over ~15–30 s
                        float spread = Mathf.SmoothStep(0f, 1f, (age - 3f) / 18f);
                        c = new Color(1f, 0.5f, 0.48f, 0.08f * (0.4f + 0.6f * m.power) * spread * fade);
                    }
                }
                else
                {
                    if (age > MarkLife || m.bone == null) { m.go.SetActive(false); continue; }
                    // first pale (pressed), then the blood comes back: a flush (only after rubbing), fading slowly
                    float paleA = (1f - Mathf.SmoothStep(0f, 1f, age / 1.5f)) * 0.11f * m.soft;
                    float redA = m.red * Mathf.SmoothStep(0f, 1f, (age - 0.8f) / 1.5f) * (1f - Mathf.SmoothStep(0f, 1f, (age - MarkLife * 0.35f) / (MarkLife * 0.65f))) * 0.16f * Mathf.Lerp(0.5f, 1f, m.soft);   // hard spots flush less
                    float t = redA / Mathf.Max(1e-4f, redA + paleA);
                    c = Color.Lerp(pale, flush, t); c.a = Mathf.Max(paleA, redA);
                }
                Vector3 n = m.bone.TransformDirection(m.ln).normalized;
                {
                    // Lifted toward the camera (not just off the skin): on her curves a flat quad would cut into the
                    // skin and lose half of itself; moving it along the view ray keeps it where it is on screen.
                    Vector3 sp = m.bone.TransformPoint(m.lp);
                    var mc = Camera.main;
                    Vector3 toCam = mc != null ? (mc.transform.position - sp).normalized : n;
                    m.go.transform.position = sp + n * m.size * 0.012f + toCam * m.size * 0.3f;
                }
                if (m.sizeX > 0f && m.lr.sqrMagnitude > 1e-10f)
                {
                    // both hands' width across, a hand's length along
                    Vector3 rgt = Vector3.ProjectOnPlane(m.bone.TransformDirection(m.lr), n).normalized;
                    m.go.transform.rotation = Quaternion.LookRotation(-n, Vector3.Cross(-n, rgt));
                    m.go.transform.localScale = new Vector3(m.sizeX, m.size, 1f);
                }
                else
                {
                    m.go.transform.rotation = Quaternion.LookRotation(-n, cam != null ? cam.transform.up : Vector3.up);
                    m.go.transform.localScale = Vector3.one * m.size;
                }
                if (!m.press && _pressNow.Count > 0 && m.bone != null)
                {
                    Vector3 at = m.bone.TransformPoint(m.lp);
                    foreach (var (pc, r, f) in _pressNow)
                    {
                        float d = (at - pc).magnitude;
                        if (d < r) c.a *= 1f - f * (1f - Mathf.SmoothStep(0f, 1f, d / r));
                    }
                }
                c.a *= m.dim;
                _markMpb.SetColor("_Color", c);
                m.mr.SetPropertyBlock(_markMpb);
            }
        }

        /// <summary>Wrap the fingers (and thumb) inward by an angle, toward the palm side.</summary>
        /// <summary>Fan the fingers out from the middle one (and the thumb away from the index), as a hand clutching a wide surface.</summary>
        private static void SpreadFingers(Transform[][] fingers, Transform[] thumb, float amount, float w)
        {
            if (fingers == null || fingers.Length < 2 || w <= 0f) return;
            Vector3 midBase = fingers[1][0].position;
            float[] deg = { 12f, 0f, 9f, 18f };   // index, middle, ring, pinky
            for (int i = 0; i < fingers.Length && i < deg.Length; i++)
            {
                if (deg[i] <= 0f) continue;
                var f = fingers[i];
                Vector3 dir = f[1].position - f[0].position, lat = Vector3.ProjectOnPlane(f[0].position - midBase, dir);
                Vector3 axis = Vector3.Cross(dir, lat);
                if (axis.sqrMagnitude < 1e-12f) continue;
                f[0].rotation = Quaternion.AngleAxis(deg[i] * amount * w, axis.normalized) * f[0].rotation;
            }
            if (thumb != null && thumb.Length >= 2 && thumb[0] != null && thumb[1] != null)
            {
                Vector3 dir = thumb[1].position - thumb[0].position, lat = Vector3.ProjectOnPlane(thumb[0].position - fingers[0][0].position, dir);
                Vector3 axis = Vector3.Cross(dir, lat);
                if (axis.sqrMagnitude > 1e-12f) thumb[0].rotation = Quaternion.AngleAxis(20f * amount * w, axis.normalized) * thumb[0].rotation;
            }
        }

        /// <summary>
        /// Roll each finger up like a snail shell: every joint bends on its own (knuckle, middle, end), each turned
        /// toward the palm side from where the previous joint left it. n: the side the palm faces away from.
        /// </summary>
        private static void FistFingers(Transform[][] fingers, Vector3 n, float w)
        {
            if (fingers == null || w <= 0f) return;
            float[] deg = { 75f, 100f, 75f };
            Vector3 n0 = n;
            foreach (var f in fingers)
            {
                n = n0;
                for (int j = 0; j < 3; j++)
                {
                    // this joint's segment: to the next joint (the end joint: same direction as the one before)
                    Vector3 seg = j < 2 ? f[j + 1].position - f[j].position : f[2].position - f[1].position;
                    Vector3 axis = Vector3.Cross(seg, -n);   // turn the segment toward the palm side
                    if (axis.sqrMagnitude < 1e-12f)
                    {
                        // already pointing into the palm: keep bending the same way around
                        Vector3 prev = j > 0 ? f[j].position - f[j - 1].position : seg;
                        axis = Vector3.Cross(prev, -n);
                        if (axis.sqrMagnitude < 1e-12f) continue;
                    }
                    f[j].rotation = Quaternion.AngleAxis(deg[j] * w, axis.normalized) * f[j].rotation;
                    n = Quaternion.AngleAxis(deg[j] * w, axis.normalized) * n;   // the palm side rolls along with the finger
                }
            }
        }

        private static void GripFingers(Transform[][] fingers, Transform[] thumb, Vector3 palmToward, float angle, float w)
        {
            if (fingers == null || w <= 0f) return;
            foreach (var f in fingers)
            {
                Vector3 dir = (f[1].position - f[0].position);
                Vector3 axis = Vector3.Cross(dir, -palmToward);   // rotate the finger toward the palm side
                if (axis.sqrMagnitude < 1e-10f) continue;
                axis.Normalize();
                f[0].rotation = Quaternion.AngleAxis(angle * 0.45f * w, axis) * f[0].rotation;
                f[1].rotation = Quaternion.AngleAxis(angle * 0.35f * w, axis) * f[1].rotation;
                f[2].rotation = Quaternion.AngleAxis(angle * 0.2f * w, axis) * f[2].rotation;
            }
        }

        /// <summary>A soft contact shadow under each palm: darker the closer the hand is to her skin.</summary>
        private void PlaceHandShadow(int i, Transform palm, Transform mid, Vector3 surfP, Vector3 n, float handLen, float w, Camera cam)
        {
            if (_hShadow[i] == null)
            {
                try
                {
                    Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
                    if (sh == null) return;
                    var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    go.name = "LFPokeHandShadow";
                    var col = go.GetComponent<Collider>(); if (col != null) Destroy(col);
                    DontDestroyOnLoad(go);
                    var mat = new Material(sh) { mainTexture = _blobTex ??= MakeBlobTexture(), renderQueue = 3000 };
                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mat.mainTexture);
                    var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = mat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                    _hShadow[i] = go; _hShadowMat[i] = mat;
                }
                catch (Exception e) { Log.LogWarning("[Hands] shadow: " + e.Message); return; }
            }
            var s = _hShadow[i];
            Vector3 center = mid != null ? (palm.position + mid.position) * 0.5f : palm.position;
            float height = Mathf.Max(0f, Vector3.Dot(center - surfP, n));
            float near = Mathf.Clamp01(1f - height / (handLen * 0.7f));
            Vector3 onSkin = center - n * Vector3.Dot(center - surfP, n);   // straight under the hand
            // cast away from the scene's light a little, and wider than the hand so it shows around it
            Vector3 away = -Vector3.ProjectOnPlane(TowardLight(), n);
            if (away.sqrMagnitude > 1e-4f) away = away.normalized * handLen * 0.12f;
            s.transform.position = onSkin + away + n * handLen * 0.01f;
            s.transform.rotation = Quaternion.LookRotation(-n, cam.transform.up);
            s.transform.localScale = Vector3.one * handLen * (1.7f + 0.5f * (1f - near));   // farther: bigger, fainter
            _hShadowMat[i].color = new Color(0.16f, 0.08f, 0.05f, w * 0.42f * near);
            if (!s.activeSelf) s.SetActive(true);
        }

        private Texture2D _blobTex;
        private static Texture2D MakeBlobTexture()
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float r2 = dx * dx * 1.3f + dy * dy;   // a little wider than tall, like a hand
                    float a = Mathf.Exp(-r2 * 4.5f) * Mathf.Clamp01((1f - Mathf.Sqrt(r2)) * 4f);
                    px[y * n + x] = new Color(1f, 1f, 1f, a);
                }
            tex.SetPixels32(px); tex.Apply();
            return tex;
        }

        /// <summary>Two-bone reach: shoulder and elbow bend so the palm lands on the target, the elbow toward the pole.</summary>
        private static void ReachIK(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole)
        {
            Vector3 a = upper.position, b = lower.position, c = end.position;
            float lab = Vector3.Distance(a, b), lbc = Vector3.Distance(b, c);
            if (lab < 1e-5f || lbc < 1e-5f) return;
            Vector3 at = target - a; float d = Mathf.Clamp(at.magnitude, Mathf.Abs(lab - lbc) + 1e-4f, lab + lbc - 1e-4f);
            Vector3 atDir = at.normalized;
            float cosA = Mathf.Clamp((lab * lab + d * d - lbc * lbc) / (2f * lab * d), -1f, 1f);
            Vector3 axis = Vector3.Cross(atDir, pole);
            if (axis.sqrMagnitude < 1e-6f) axis = Vector3.Cross(atDir, Vector3.up);
            Vector3 abWant = Quaternion.AngleAxis(Mathf.Acos(cosA) * Mathf.Rad2Deg, axis.normalized) * atDir;
            upper.rotation = Quaternion.FromToRotation(b - a, abWant) * upper.rotation;
            b = lower.position; c = end.position;
            lower.rotation = Quaternion.FromToRotation(c - b, target - b) * lower.rotation;
        }

        /// <summary>Turn one hand so its fingers run along her skin (away from you) and the palm faces her.</summary>
        private static void LayPalm(Transform palm, Transform mid, Transform thumb, Vector3 skinNormal, Vector3 fingersWant, float w, bool right)
        {
            if (palm == null || mid == null || thumb == null) return;
            Vector3 fingers = (mid.position - palm.position).normalized;
            Vector3 side = thumb.position - palm.position;
            // palm normal (out of the palm): from the fingers and the thumb side; left and right hands are mirrored
            Vector3 palmOut = Vector3.Cross(fingers, side).normalized * (right ? 1f : -1f);
            if (fingers.sqrMagnitude < 1e-6f || palmOut.sqrMagnitude < 1e-6f) return;
            var now = Quaternion.LookRotation(fingers, -palmOut);
            var want = Quaternion.LookRotation(fingersWant, skinNormal);   // palm out = into her skin = -normal → up of the basis = +normal
            palm.rotation = Quaternion.Slerp(Quaternion.identity, want * Quaternion.Inverse(now), w) * palm.rotation;
        }

        private void ApplyMouthOpen()
        {
            var g = _mouthG;
            if (g == null)
            {
                // She is gone mid-scene (scene change): don't stay zoomed in or block the next mouth scene.
                if (_mouthOpen && !_eating) { _mouthOpen = false; _mouthFullAt = -1f; }
                return;
            }
            if (_mouthOpen && !_eating && !HeldBy(g))
            {
                // She put you down mid-scene: close her mouth quietly, the camera eases back.
                _mouthOpen = false; _mouthFullAt = -1f;
                try { g.expressionManager.mouthOverride.ClearBehaviour(); g.expressionManager.eyeOverride.ClearBehaviour(); } catch { }
            }
            MouthJokeWhenReady();
            if (_zoom <= 0f)
            {
                if (_mouthShapeOn) { foreach (var (r, idx) in MouthShapes(g)) if (r != null) r.SetBlendShapeWeight(idx, 0f); _mouthShapeOn = false; }
                return;
            }
            float k = Mathf.SmoothStep(0f, 1f, _zoom);
            try
            {
                _mouthK = k; SetMouthShapes();
                // Something else (a mood clearing her face) may have taken the open mouth away: put it back.
                if (_mouthOpen && Time.time > _mouthReassert)
                {
                    _mouthReassert = Time.time + 0.5f;
                    try { g.expressionManager.mouthOverride.SetBehaviour(OpenMouthExpr(g)); g.expressionManager.eyeOverride.SetBehaviour(ExpressionEnum.Smug); } catch { }
                }
                // Face to you: turn her head so her face points at the camera.
                var cam = Camera.main; var anim = g.animator;
                var head = anim != null ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
                if (cam == null || head == null || !MeshPick.MouthPoint(g, out var mouthP)) return;
                Vector3 neckUp = (head.position - (anim.GetBoneTransform(HumanBodyBones.Neck)?.position ?? head.position - Vector3.up)).normalized;
                Vector3 face = Vector3.ProjectOnPlane(mouthP - head.position, neckUp);
                Vector3 toCam = Vector3.ProjectOnPlane(cam.transform.position - head.position, neckUp);
                if (face.sqrMagnitude < 1e-8f || toCam.sqrMagnitude < 1e-8f) return;
                Quaternion turn = Quaternion.FromToRotation(face.normalized, toCam.normalized);
                // Chin up, like someone about to drink (or to swallow something small…).
                Vector3 back = Vector3.Cross((cam.transform.position - head.position).normalized, neckUp);
                Quaternion chinUp = back.sqrMagnitude > 1e-6f ? Quaternion.AngleAxis((16f + 5f * k * k * k * k) * k, back.normalized) : Quaternion.identity;
                head.rotation = chinUp * Quaternion.Slerp(Quaternion.identity, turn, 0.7f * k) * head.rotation;
            }
            catch { }
        }

        // Her heartbeat (you hear it in a hug): a chest poke makes it race for a while, anger even faster.
        private Giantess _heartG;
        private float _heartUntil, _heartBpm0 = -1f;
        private bool _heartRaced;

        private void RaceHeart(Giantess g, bool angry)
        {
            var em = g?.expressionManager;
            if (em == null || em.heartbeatState == GiantessExpressionManager.Heartbeat.None) return;   // only where the game lets you hear it
            if (_heartG != null && _heartG != g) CalmHeart();
            if (_heartBpm0 < 0f) _heartBpm0 = em.flusteredHeartbeatBPM;
            _heartG = g; _heartUntil = Time.time + 8f;
            float bpm = angry ? _heartBpm0 * 1.35f : _heartBpm0;
            if (em.heartbeatState != GiantessExpressionManager.Heartbeat.Flustered || !Mathf.Approximately(em.flusteredHeartbeatBPM, bpm))
            {
                em.flusteredHeartbeatBPM = bpm;
                em.heartbeatState = GiantessExpressionManager.Heartbeat.Flustered;
                _heartRaced = true;
            }
        }

        private void CalmHeart()
        {
            var em = _heartG != null ? _heartG.expressionManager : null;
            if (em != null)
            {
                if (_heartBpm0 > 0f) em.flusteredHeartbeatBPM = _heartBpm0;
                if (_heartRaced && em.heartbeatState == GiantessExpressionManager.Heartbeat.Flustered) em.heartbeatState = GiantessExpressionManager.Heartbeat.Normal;
            }
            _heartG = null; _heartRaced = false;
        }

        private void LateUpdate()
        {
            UpdateDent();
            UpdateHands();
            if (_dozeG != null)
            {
                if (_strokeG == _dozeG || InGrace(_dozeG)) _dozeSeen = Time.time;
                else if (Time.time - _dozeSeen > 7f) DozeFace(_dozeG, false);   // never stuck with closed eyes (e.g. after a dialogue)
            }
            UpdateKnead();
            UpdateWetDistort();
            if (_heartG != null && Time.time > _heartUntil) CalmHeart();
            EndShrinkWhenHeld();
            UpdatePatLook();
            ApplyMouthZoom();
            ApplyMouthOpen();
            ApplyFlinch();
            ApplyFootStroke();
            bool stroking = (_strokeG != null && _onTarget && !_strokeFoot && !(_strokeFace && _tapKind == BodyPart.Glasses) && (!_strokeFace || _strokeMoved))
                            || (InGrace(_tiltG) && !_graceFoot);   // face: only once you actually caress
            _lean = Mathf.MoveTowards(_lean, stroking ? 1f : 0f, Time.deltaTime * (stroking ? 0.6f : 0.4f));
            float target = stroking ? -_strokePos * 20f : 0f;   // sway: at most ~4 degrees
            _tilt = Mathf.Lerp(_tilt, target, Time.deltaTime * 2.5f);
            if (_tiltG == null || (_lean <= 0f && Mathf.Abs(_tilt) < 0.05f)) { if (!stroking) _tiltG = null; return; }
            try
            {
                var head = _tiltG.animator != null ? _tiltG.animator.GetBoneTransform(HumanBodyBones.Head) : null;
                var cam = Camera.main;
                if (head == null || cam == null) return;
                // Blend between the three kinds of cuddle (face/chin, head, hug) so a switch glides instead of jumping.
                float tf = _strokeFaceMotion ? 1f : 0f, th = !_strokeFaceMotion && _strokeHug ? 1f : 0f, tp = !_strokeFaceMotion && !_strokeHug ? 1f : 0f;
                float rate = Time.deltaTime * 0.6f;   // ~1.7 s to switch from one cuddle to the other
                _wFace = Mathf.MoveTowards(_wFace, tf, rate); _wHug = Mathf.MoveTowards(_wHug, th, rate); _wHead = Mathf.MoveTowards(_wHead, tp, rate);
                float k = Mathf.SmoothStep(0f, 1f, _lean);
                Vector3 up = (head.position - (_tiltG.animator.GetBoneTransform(HumanBodyBones.Neck)?.position ?? head.position - Vector3.up)).normalized;
                Vector3 toCam = (cam.transform.position - head.position).normalized;
                Quaternion rot = Quaternion.identity;
                if (_wFace > 0f)
                {
                    // Face caress: chin up (more under the chin) and the face turned to offer the stroked cheek.
                    Vector3 backAxis = Vector3.Cross(toCam, up);
                    if (stroking && _strokeFaceMotion) _chinNow = Mathf.Lerp(_chinNow, HandLowOnFace(_tiltG, cam, head), Time.deltaTime * 3f);
                    if (stroking && _strokeFaceMotion) _faceSideNow = Mathf.Lerp(_faceSideNow, HandSideOnFace(_tiltG, cam, head), Time.deltaTime * 7f);
                    float w = Mathf.SmoothStep(0f, 1f, _wFace) * k;
                    Quaternion chin = backAxis.sqrMagnitude > 1e-6f ? Quaternion.AngleAxis((12f + 48f * _chinNow) * w, backAxis.normalized) : Quaternion.identity;
                    Quaternion turn = Quaternion.AngleAxis(-_faceSideNow * 20f * w, up);
                    rot = Quaternion.AngleAxis(_tilt * 0.5f * _wFace, cam.transform.forward) * chin * turn * rot;
                }
                _leanBoostNow = Mathf.Lerp(_leanBoostNow, _leanBoost, Time.deltaTime * 1.5f);
                if (_wHug > 0f)
                {
                    // Hug: no leaning, she tilts her head onto her right shoulder.
                    float tiltR = Mathf.SmoothStep(0f, 1f, _wHug) * k * (26f + 10f * _leanBoostNow);
                    rot = Quaternion.AngleAxis(-tiltR, _tiltG.transform.forward) * rot;
                }
                if (_wHead > 0f)
                {
                    // Headpat: she leans the top of her head toward your hand, with a slight sideways tilt.
                    float w = Mathf.SmoothStep(0f, 1f, _wHead) * k;
                    Vector3 axis = Vector3.Cross(up, toCam);
                    // Slow pats on the very top of her head: she bows her head a little more into your hand (slow in, slow out).
                    // Smoothed input (her bowing moves the crown on screen – no feedback wobble), scaled by how sleepy she is.
                    float raw = stroking && !_strokeFaceMotion ? HandHighOnHead(_tiltG, cam, head) * _leanBoostNow : 0f;
                    _topIn = Mathf.Lerp(_topIn, raw, Time.deltaTime * 1.2f);
                    if (_topIn >= _topBow - 0.02f) _topHoldUntil = Time.time + 1f;   // leaving the crown: hold a second first
                    float bowRate = _topIn > _topBow ? 0.35f : (Time.time < _topHoldUntil ? 0f : 0.25f);
                    _topBow = Mathf.Lerp(_topBow, _topIn, Time.deltaTime * bowRate * 3f);
                    float bow = 9f * Mathf.SmoothStep(0f, 1f, _topBow);
                    Quaternion q = axis.sqrMagnitude > 1e-6f ? Quaternion.AngleAxis((14f + 7f * _leanBoostNow + bow) * w, axis.normalized) : Quaternion.identity;
                    float side = w * (7f + 7f * _leanBoostNow) * _sideSign;
                    rot = Quaternion.AngleAxis(_tilt * _wHead + side, cam.transform.forward) * q * rot;
                }
                head.rotation = rot * head.rotation;
            }
            catch { }
        }

        // ---- the game's own cursor icons over her: pointing hand = poke, open hand = stroke/caress
        internal static InteractableType HoverIcon = InteractableType.None;
        private float _nextHover;

        private Vector2 _hoverMouse;
        private Vector3 _hoverCamPos;
        private Quaternion _hoverCamRot;
        private float _hoverForce;

        private void UpdateHoverIcon()
        {
            if (!_hoverIcons.Value || !_enabled.Value) { SetHoverIcon(InteractableType.None); return; }
            bool eyeWindUp = _strokeG != null && _strokeFace && (_tapKind == BodyPart.Eye || _tapKind == BodyPart.Mouth) && !_strokeMoved;
            if (_strokeG != null || _chargeG != null) { SetHoverIcon(_strokeG != null && !eyeWindUp ? InteractableType.Item : InteractableType.Interact); return; }
            if (Time.time < _nextHover) return;
            var cam = Camera.main;
            if (cam == null || Active.Count == 0) { SetHoverIcon(InteractableType.None); return; }
            Vector2 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
            // Only when something changed (the hand or the camera moved) – the model test is expensive.
            bool moved = (mouse - _hoverMouse).sqrMagnitude > 4f || (cam.transform.position - _hoverCamPos).sqrMagnitude > 1e-4f
                         || Quaternion.Angle(cam.transform.rotation, _hoverCamRot) > 0.5f;
            if (!moved && Time.time < _hoverForce) return;
            _nextHover = Time.time + 0.2f; _hoverForce = Time.time + 1f;
            _hoverMouse = mouse; _hoverCamPos = cam.transform.position; _hoverCamRot = cam.transform.rotation;
            var found = InteractableType.None;
            _pokeCenterG = null;
            try
            {
                Ray ray = ViewRay(cam, mouse);
                // Held / posed: only the one who holds you. Free roam: only characters whose (rough) bounds the ray meets.
                bool held = Active.Keys.Any(x => x != null && Plugin_Active.Poses.TryGetValue(x, out var ps) && ps != Pose.Free);
                Giantess best = null; MeshPick.Hit hit = default; hit.distance = float.MaxValue;
                foreach (var g in Active.Keys)
                {
                    if (g == null) continue;
                    Plugin_Active.Poses.TryGetValue(g, out Pose gp);
                    if (held && gp == Pose.Free) continue;
                    if (!held && !RoughlyHit(g, ray)) continue;
                    if (MeshPick.Pick(g, ray, out var h) && h.distance < hit.distance) { best = g; hit = h; }
                }
                if (best != null && hit.part != BodyPart.None)
                {
                    Plugin_Active.Poses.TryGetValue(best, out Pose pose);
                    bool ok = Allowed(pose, hit.part);
                    if (ok && pose == Pose.Free)
                    {
                        Vector3 feet = PlayerDriver.GetPlayerPosition(), eye = PlayerDriver.GetCameraPosition();
                        Vector3 d = hit.point - feet;
                        float horiz = new Vector2(d.x, d.z).magnitude;
                        float low = Mathf.Min(feet.y, eye.y) - 0.3f, high = Mathf.Max(feet.y, eye.y) + _reach.Value;
                        ok = horiz <= _reach.Value && hit.point.y >= low && hit.point.y <= high;
                    }
                    if (ok)
                    {
                        bool strokable = _strokePat.Value && (hit.part == BodyPart.Head || hit.part == BodyPart.Face || hit.part == BodyPart.Foot || hit.part == BodyPart.Leg
                                                              || hit.part == BodyPart.Glasses);
                        found = strokable ? InteractableType.Item : InteractableType.Interact;
                        _pokeCenterG = best; _pokePart = hit.part; _pokeHit = hit.point;
                    }
                }
            }
            catch { }
            SetHoverIcon(found);
        }

        /// <summary>Cheap pre-check: does the ray pass near her at all (her renderers' bounds, a bit enlarged)?</summary>
        private static bool RoughlyHit(Giantess g, Ray ray)
        {
            try
            {
                foreach (var r in MeshPick.SkinnedOf(g))
                {
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    var b = r.bounds; b.Expand(b.size.magnitude * 0.25f);
                    if (b.IntersectRay(ray)) return true;
                }
            }
            catch { return true; }
            return false;
        }

        // Held (the game hides its own cursor icons then): the mouse pointer itself shows the hand.

        // Icon "press" animation: 1 = normal; held on her = a little smaller; a poke = a quick squeeze and back.
        internal static float IconPress = 1f;
        private float _iconPulse;   // > 0 while a poke squeeze plays
        private Transform _uiPoint, _uiGrab;
        private Vector3 _uiPointScale, _uiGrabScale;

        private GameObject _uiGrabMirror;

        // Poke pointer: the finger points at the centre of the breast / butt side you aim at, turning around its tip.
        private Giantess _pokeCenterG;
        private BodyPart _pokePart;
        private Vector3 _pokeHit;

        /// <summary>The middle of a body part the finger should point at (eyes, legs, tummy), near where you aim.</summary>
        private bool PokeMiddle(out Vector3 mid)
        {
            mid = Vector3.zero;
            var g = _pokeCenterG; var anim = g != null ? g.animator : null;
            if (_strokeG != null && _strokeFace && _tapKind == BodyPart.Eye) { g = _strokeG; anim = g.animator; _pokePart = BodyPart.Eye; _pokeHit = _tapPoint; }
            if (anim == null || _chargeG != null) return false;
            Transform Bone(HumanBodyBones b) => anim.GetBoneTransform(b);
            Vector3 Mid(HumanBodyBones a, HumanBodyBones b) { var x = Bone(a); var y = Bone(b); return x != null && y != null ? (x.position + y.position) * 0.5f : (x ?? y)?.position ?? Vector3.zero; }
            switch (_pokePart)
            {
                case BodyPart.Eye:
                {
                    // The game's own eye objects (like the hitbox); the eye bones as a fallback.
                    var hp = _pokeHit;
                    var eyes = MeshPick.Eyes(g).Where(e => e != null).Select(e => e.transform.position).ToList();
                    if (eyes.Count == 0)
                        foreach (var b in new[] { HumanBodyBones.LeftEye, HumanBodyBones.RightEye }) { var tb = Bone(b); if (tb != null) eyes.Add(tb.position); }
                    if (eyes.Count == 0) return false;
                    mid = eyes.OrderBy(e => (e - hp).sqrMagnitude).First();
                    return true;
                }
                case BodyPart.Leg:
                {
                    // The nearest leg segment (shin or thigh, left or right), its middle.
                    var segs = new[] {
                        Mid(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg), Mid(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot),
                        Mid(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg), Mid(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot) };
                    var hp = _pokeHit;
                    mid = segs.Where(s => s != Vector3.zero).OrderBy(s => (s - hp).sqrMagnitude).FirstOrDefault();
                    return mid != Vector3.zero;
                }
                case BodyPart.Tummy:
                    mid = Mid(HumanBodyBones.Hips, HumanBodyBones.Spine);
                    return mid != Vector3.zero;
            }
            return false;
        }
        private float _pokeAngle;
        private bool _pokeTurn;
        private Vector2 _uiPointPivot;
        private bool _uiPivotSaved;

        /// <summary>The centre of the side you aim at and of the other side (breasts or butt), for the pointer's direction.</summary>
        private bool PokeSides(out Vector3 mine, out Vector3 other)
        {
            mine = other = Vector3.zero;
            var g = _chargeG ?? _pokeCenterG;
            if (g == null) return false;
            var part = _chargeG != null ? (_chargeButt ? (_chargeLeft ? BodyPart.ButtLeft : BodyPart.ButtRight) : (_chargeLeft ? BodyPart.BreastLeft : BodyPart.BreastRight)) : _pokePart;
            try
            {
                var outfit = g.variation?.currentOutfitVariation;
                if (outfit == null) return false;
                MagicaCloth2.MagicaCloth a, b;
                if (part == BodyPart.BreastLeft || part == BodyPart.BreastRight)
                {
                    a = part == BodyPart.BreastLeft ? outfit.Breast_L : outfit.Breast_R;
                    b = part == BodyPart.BreastLeft ? outfit.Breast_R : outfit.Breast_L;
                }
                else if (part == BodyPart.ButtLeft || part == BodyPart.ButtRight)
                {
                    a = (part == BodyPart.ButtLeft ? outfit.ButtPhysics_L : outfit.ButtPhysics_R)?.FirstOrDefault(x => x != null);
                    b = (part == BodyPart.ButtLeft ? outfit.ButtPhysics_R : outfit.ButtPhysics_L)?.FirstOrDefault(x => x != null);
                }
                else return false;
                if (a == null || b == null) return false;
                mine = BreastPos(a); other = BreastPos(b);
                return true;
            }
            catch { return false; }
        }
        private float _iconHead;   // her head's angle on screen (UI rotation: counter-clockwise; the GUI draws clockwise)

        /// <summary>Her head's "up" on screen, as an angle from the screen's up (degrees, like the icon's rotation).</summary>
        private static float HeadScreenAngle(Giantess g)
        {
            try
            {
                var cam = Camera.main; var anim = g.animator;
                var head = anim != null ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
                var neck = anim != null ? anim.GetBoneTransform(HumanBodyBones.Neck) : null;
                if (cam == null || head == null || neck == null) return 0f;
                Vector3 a = cam.WorldToScreenPoint(neck.position), b = cam.WorldToScreenPoint(head.position + (head.position - neck.position));
                Vector2 up = new Vector2(b.x - a.x, b.y - a.y);
                if (up.sqrMagnitude < 1f) return 0f;
                return Vector2.SignedAngle(Vector2.up, up);
            }
            catch { return 0f; }
        }

        private void AnimateIcon()
        {
            // Stroking: the hand rocks left/right with your strokes.
            float tiltTarget = _strokeG != null && _strokeMoved ? Mathf.Clamp(-_strokePos * 200f, -30f, 30f) : 0f;
            // ...relative to her head as you see it (head tilted or upside down = the hand follows).
            float headTarget = _strokeG != null && !_strokeFoot ? HeadScreenAngle(_strokeG) : 0f;
            _iconHead = Mathf.LerpAngle(_iconHead, headTarget, Time.deltaTime * 8f);
            _iconTilt = Mathf.Lerp(_iconTilt, tiltTarget, Time.deltaTime * 8f);
            // Poke pointer: finger toward the target centre (as seen from where your hand is).
            float pokeTarget = 0f;
            _pokeTurn = false;
            var camP = Camera.main;
            if (HoverIcon == InteractableType.Interact && camP != null && PokeSides(out var mineW, out var otherW))
            {
                // The finger shows the poke's push: from your hand toward the middle of the side you poke.
                Vector2 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
                Vector3 sm = camP.WorldToScreenPoint(mineW);
                Vector2 toMid = new Vector2(sm.x, sm.y) - mouse;
                _pokeTurn = true;
                if (sm.z > 0f && toMid.sqrMagnitude > 9f) pokeTarget = Vector2.SignedAngle(Vector2.up, toMid);
                else pokeTarget = _pokeAngle;   // right on the middle: keep the last direction
            }
            else if (HoverIcon == InteractableType.Interact && camP != null && PokeMiddle(out var midW))
            {
                // Eyes, legs, tummy: toward the middle of that part.
                Vector2 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
                Vector3 sm = camP.WorldToScreenPoint(midW);
                Vector2 toMid = new Vector2(sm.x, sm.y) - mouse;
                _pokeTurn = true;
                pokeTarget = sm.z > 0f && toMid.sqrMagnitude > 9f ? Vector2.SignedAngle(Vector2.up, toMid) : _pokeAngle;
            }
            _pokeAngle = Mathf.LerpAngle(_pokeAngle, pokeTarget, Time.deltaTime * 10f);
            float target = _strokeG != null ? 0.88f : 1f;
            // Winding up a power poke: the icon grows with the charge (up to 130 %).
            if (_chargeG != null) target = 1f + 0.3f * Mathf.Clamp01((Time.time - _chargeStart) / 5f);
            else if (_strokeG != null && _strokeFace && !_strokeMoved && (_tapKind == BodyPart.Eye || _tapKind == BodyPart.Glasses) && Time.time - _strokeStart > 0.35f)
                target = 1f + 0.3f * Mathf.Clamp01((Time.time - _strokeStart) / 5f);
            if (_iconPulse > 0f)
            {
                _iconPulse = Mathf.Max(0f, _iconPulse - Time.deltaTime / 0.15f);
                target = Mathf.Lerp(target, 0.75f, _iconPulse);   // squeezed at once, springs back over 0.15 s
                IconPress = target;
            }
            else IconPress = Mathf.MoveTowards(IconPress, target, Time.deltaTime * 2.5f);
            try
            {
                var ui = GameUI.Instance;
                if (ui == null) return;
                if (_uiPoint != ui.pointingGameObject?.transform) { _uiPoint = ui.pointingGameObject?.transform; if (_uiPoint != null) _uiPointScale = _uiPoint.localScale; }
                if (_uiGrab != ui.grabGameObject?.transform) { _uiGrab = ui.grabGameObject?.transform; if (_uiGrab != null) _uiGrabScale = _uiGrab.localScale; }
                bool ours = HoverIcon != InteractableType.None;
                if (_uiPoint != null) _uiPoint.localScale = _uiPointScale * (ours ? IconPress : 1f);
                if (_uiGrab != null) _uiGrab.localScale = _uiGrabScale * (ours ? IconPress : 1f);
                if (_uiPoint is RectTransform prt)
                {
                    if (!_uiPivotSaved) { _uiPointPivot = prt.pivot; _uiPivotSaved = true; }
                    bool turn = ours && _pokeTurn;
                    Vector2 want = turn ? new Vector2(0.98f, 0.02f) : _uiPointPivot;   // on screen the fingertip is this corner (the opposite one is the wrist)
                    if (prt.pivot != want)
                    {
                        // Keep the icon where it is while moving its pivot.
                        Vector2 d = want - prt.pivot;
                        prt.pivot = want;
                        prt.anchoredPosition += new Vector2(d.x * prt.rect.width * prt.localScale.x, d.y * prt.rect.height * prt.localScale.y);
                    }
                }
                // On screen the game's icon points down-right (135° clockwise from up): turn it from there.
                float pokeRot = _pokeTurn ? _pokeAngle + 135f : 0f;
                if (_uiPoint != null) _uiPoint.localRotation = Quaternion.Euler(0f, 0f, ours ? _iconTilt + _iconHead + pokeRot : 0f);
                if (_uiGrab != null) _uiGrab.localRotation = Quaternion.Euler(0f, 0f, ours ? _iconTilt + _iconHead : 0f);
                // Sole caress: a mirrored second hand next to the first.
                bool pair = ours && _strokeFoot && _strokeG != null && _uiGrab != null && _uiGrab.gameObject.activeInHierarchy;
                if (pair && _uiGrabMirror == null)
                {
                    _uiGrabMirror = Instantiate(_uiGrab.gameObject, _uiGrab.parent);
                    _uiGrabMirror.name = "LFPokeGrabMirror";
                }
                if (_uiGrabMirror != null)
                {
                    _uiGrabMirror.SetActive(pair);
                    if (pair)
                    {
                        var rt = _uiGrab as RectTransform; var mt = _uiGrabMirror.transform as RectTransform;
                        float w = rt != null ? rt.rect.width * _uiGrab.localScale.x : 40f;
                        if (mt != null && rt != null) mt.anchoredPosition = rt.anchoredPosition - new Vector2(w * 0.85f, 0f);
                        _uiGrabMirror.transform.localScale = new Vector3(-_uiGrab.localScale.x, _uiGrab.localScale.y, 1f);
                        _uiGrabMirror.transform.localRotation = Quaternion.Euler(0f, 0f, -_iconTilt);
                    }
                }

            }
            catch { }
        }

        /// <summary>A poke: the icon squeezes quickly and springs back.</summary>
        internal void IconPoke() => _iconPulse = 1f;

        private void SetHoverIcon(InteractableType icon) => HoverIcon = icon;

        // Free pointer (held / posed – the game hides its own icons then): we draw the game's hand icon ourselves.
        private Texture2D _guiPoint, _guiGrab;
        private bool _guiTried, _hidPointer;
        private float _iconTilt;

        private void OnGUI()
        {
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            DrawBreathFog();
            DrawSlime();
            if (_blackout > 0f) DrawClosingDark(Mathf.Clamp01(_blackout));
            bool free = Cursor.lockState != CursorLockMode.Locked;
            bool show = _hoverIcons.Value && free && HoverIcon != InteractableType.None;
            if (!show)
            {
                if (_hidPointer) { Cursor.visible = true; _hidPointer = false; }
                return;
            }
            if (!_guiTried) { _guiTried = true; _guiPoint = IconTexture(GameUI.Instance?.pointingGameObject, 64); _guiGrab = IconTexture(GameUI.Instance?.grabGameObject, 64); }
            var tex = HoverIcon == InteractableType.Item ? _guiGrab : _guiPoint;
            if (tex == null) { _guiTried = false; return; }
            if (Cursor.visible) { Cursor.visible = false; _hidPointer = true; }
            Vector2 m = Input.mousePosition; m.y = Screen.height - m.y;
            float size = 56f * IconPress * Mathf.Max(1f, Screen.height / 1080f);
            var prev = GUI.matrix;
            if (HandsShown) { }   // the real hands are on her leg
            else if (_strokeFoot && _strokeG != null)
            {
                // Two hands on her sole, mirrored.
                DrawIcon(tex, m + new Vector2(-size * 0.42f, 0f), size, -_iconTilt, true);
                DrawIcon(tex, m + new Vector2(size * 0.42f, 0f), size, _iconTilt, false);
            }
            else if (HoverIcon == InteractableType.Interact && _pokeTurn)
            {
                // Fingertip at your mouse, the hand turned to point at the target.
                var prevM = GUI.matrix;
                GUIUtility.RotateAroundPivot(-(_pokeAngle + 135f), m);   // as drawn, the icon's finger points down-right
                GUI.DrawTexture(new Rect(m.x - size * 0.98f, m.y - size * 0.98f, size, size), tex);   // fingertip = bottom-right corner
                GUI.matrix = prevM;
            }
            else DrawIcon(tex, m, size, _iconTilt - _iconHead, false);
            GUI.matrix = prev;
        }

        private static void DrawIcon(Texture2D tex, Vector2 at, float size, float angle, bool mirror)
        {
            var prev = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, at);
            var r = new Rect(at.x - size * 0.5f, at.y - size * 0.5f, size, size);
            if (mirror) GUI.DrawTextureWithTexCoords(r, tex, new Rect(1f, 0f, -1f, 1f));
            else GUI.DrawTexture(r, tex);
            GUI.matrix = prev;
        }

        /// <summary>A readable 48px copy of the icon sprite on one of the game's cursor objects.</summary>
        private static Texture2D IconTexture(GameObject go, int size)
        {
            try
            {
                var img = go != null ? go.GetComponentInChildren<UnityEngine.UI.Image>(true) : null;
                var sp = img != null ? img.sprite : null;
                if (sp == null) return null;
                var r = sp.textureRect;
                var rt = RenderTexture.GetTemporary(sp.texture.width, sp.texture.height, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(sp.texture, rt);
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var full = new Texture2D((int)r.width, (int)r.height, TextureFormat.RGBA32, false);
                full.ReadPixels(new Rect(r.x, r.y, r.width, r.height), 0, 0); full.Apply();
                RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
                // Scale to a cursor-friendly size.
                var outT = new Texture2D(size, size, TextureFormat.RGBA32, false);
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                        outT.SetPixel(x, y, full.GetPixelBilinear((x + 0.5f) / size, (y + 0.5f) / size));
                outT.Apply();
                Destroy(full);
                return outT;
            }
            catch (Exception e) { Log.LogWarning("[Cursor] " + e.Message); return null; }
        }

        // While you touch a Twin who holds you, her idle fidget waits (it would break a headpat).
        private readonly Dictionary<Giantess, float> _busyUntil = new Dictionary<Giantess, float>();
        private void MarkBusy(Giantess g) { if (g != null) _busyUntil[g] = Time.time + 15f; }   // her fidget waits a good while after you stop

        private void HoldTwinsStill()
        {
            if (_strokeG != null) MarkBusy(_strokeG);
            if (_chargeG != null) MarkBusy(_chargeG);
            if (_kneadG != null && (_kneadW > 0f || _kneadW2 > 0f)) MarkBusy(_kneadG);
            if (_mouthTapG != null && Time.time - _mouthTapAt < 1f) MarkBusy(_mouthTapG);
            if (_mouthG != null && (_mouthOpen || _zoom > 0f)) MarkBusy(_mouthG);
            foreach (var kv in _busyUntil)
            {
                var g = kv.Key;
                if (g == null || Time.time > kv.Value) continue;
                var bg = g.aiLogic?.currentBehaviour as GiantessBehaviourGrabPlayerBackground;
                if (bg != null && bg.interruptTime < kv.Value) bg.interruptTime = kv.Value;
            }
        }

        private void Update()
        {
            int frame = Time.frameCount;
            foreach (var g in Active.Where(kv => kv.Key == null || frame - kv.Value > 3).Select(kv => kv.Key).ToList())
                Active.Remove(g);


            float now = Time.time;
            foreach (var kv in _moods.ToList())
            {
                var g = kv.Key; var m = kv.Value;
                if (g == null) { _moods.Remove(g); continue; }
                if (m.showing && (now >= m.clearAt || !Active.ContainsKey(g))) ClearFace(g, m);
                if (now - m.lastPoke > _calmDelay.Value)
                    m.annoyance = Mathf.Max(0f, m.annoyance - _calmPerSecond.Value * (1f + _affPatience.Value * PatienceAffection(g.dialogue != null ? g.dialogue.character : CharacterType.None, m.affection)) * Time.deltaTime);
            }

            if (_debug.Value && Input.GetKeyDown(KeyCode.F9)) DumpAllClips();
            // Debug: dump the player's arms once free in the lobby, and once while held (no key: F11 belongs to another mod).
            if (_debug.Value && PlayerDriver.LocalPlayer != null && SetupManager.Instance != null && SetupManager.Instance.isLobby && !SceneLoader.InSceneTransition)
            {
                bool heldNow = Active.Keys.Any(x => x != null && Plugin_Active.Poses.TryGetValue(x, out var ps) && ps != Pose.Free);
                if (!heldNow && !_armsDumpedFree && Time.time > 10f) { _armsDumpedFree = true; Log.LogInfo("[Arms] --- free ---"); DumpPlayerArms(); }
                if (heldNow && !_armsDumpedHeld) { _armsDumpedHeld = true; Log.LogInfo("[Arms] --- held ---"); DumpPlayerArms(); }
            }
            if (_debug.Value && Input.GetKeyDown(KeyCode.F10)) LogDestructibles();
            MarkFreeRoam();
            if (ClimbActive) HandleFootKey();
            WatchTwinsLostYou();
            if (_punishBy != CharacterType.None && !_punishing && Time.realtimeSinceStartup > _punishAfter) TryStartPunish();
            if (BaseScale.Count > 0) WatchRelease();
            if (LobbyClimbing && _pickupKey.Value != KeyCode.None && Input.GetKeyDown(_pickupKey.Value)) PickupNearest();
            if (Input.GetMouseButtonDown(0) && HoverIcon == InteractableType.Interact) IconPoke();
            UpdateStroke();
            UpdateChargePoke();
            Plugin_Debug = _debug.Value;
            HoldTwinsStill();
            UpdateHoverIcon();
            AnimateIcon();
            bool lDown = Input.GetMouseButtonDown(0), rDown = Input.GetMouseButtonDown(1);
            if (!_enabled.Value || _dropping || (!lDown && !rDown)) return;
            if (lDown && rDown) rDown = false;
            // The second button while the first is held: that starts a massage of what you already hold, not a new touch.
            if ((lDown && Input.GetMouseButton(1)) || (rDown && Input.GetMouseButton(0))) return;
            if (Active.Count == 0) { if (_debug.Value) LogDiagnostics(); return; }

            Camera cam = Camera.main;
            if (cam == null) return;
            Vector2 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;

            // Hitbox = the character's own 3D model (see MeshPick).
            Ray ray = ViewRay(cam, mouse);
            Giantess best = null; MeshPick.Hit bestHit = default; bestHit.distance = float.MaxValue;
            foreach (var g in Active.Keys)
                if (MeshPick.Pick(g, ray, out var h) && h.distance < bestHit.distance) { best = g; bestHit = h; }
            if (_debug.Value)
                Log.LogInfo(best == null ? $"[Hit] nothing at {mouse} ({MeshPick.LastDiag}, active={Active.Count})" : $"[Hit] {best.dialogue?.character} part={bestHit.part} mesh={bestHit.renderer} bones={bestHit.bone} | {MeshPick.LastDiag}");
            if (best == null || bestHit.part == BodyPart.None) return;
            Plugin_Active.Poses.TryGetValue(best, out Pose pose);
            if (pose == Pose.Free)
            {
                // Arm's reach: horizontal distance from the player's body, and within the player's
                // height (so the ground at her feet counts as reachable, not measured from the eyes).
                Vector3 feet = PlayerDriver.GetPlayerPosition(), eye = PlayerDriver.GetCameraPosition();
                Vector3 d = bestHit.point - feet;
                float horiz = new Vector2(d.x, d.z).magnitude;
                float low = Mathf.Min(feet.y, eye.y) - 0.3f, high = Mathf.Max(feet.y, eye.y) + _reach.Value;
                bool inReach = horiz <= _reach.Value && bestHit.point.y >= low && bestHit.point.y <= high;
                if (_debug.Value) LogClimbState(best);
                if (_debug.Value) Log.LogInfo($"[Hit] free roam: {bestHit.part} horizontal {horiz:F2} height {bestHit.point.y - feet.y:F2} (reach {_reach.Value:F2}) -> {(inReach ? "ok" : "out of reach")}");
                if (!inReach) return;
            }
            bool freeRoam = pose == Pose.Free;
            if (freeRoam && bestHit.part == BodyPart.Tummy && IsButtArea(best, bestHit.point)) bestHit.part = BodyPart.ButtLeft;   // her butt from behind
            bool boxPart = bestHit.part == BodyPart.BreastLeft || bestHit.part == BodyPart.BreastRight || bestHit.part == BodyPart.ButtLeft || bestHit.part == BodyPart.ButtRight;
            _boxing = freeRoam && !IsClimbing() && boxPart;
            if (rDown && !_boxing) return;   // the right button: a poke on her chest/butt in free roam only (in a hug it kneads)
            _clickRight = IsClimbing() || rDown;   // climbing: only your right hand is free
            _strokeHitPoint = bestHit.point;
            // Pokes take turns: the same hand again right away waits for the other.
            if (_boxing && _clickRight == _lastJabRight && Time.time - _lastJabAt < 0.8f)
            {
                if (_debug.Value) Log.LogInfo("[Click] same hand again – pokes take turns");
                return;
            }
            if (!Allowed(pose, bestHit.part))
            {
                if (_debug.Value) Log.LogInfo($"[Hit] {bestHit.part} not available in pose {pose}");
                return;
            }
            if (bestHit.part == BodyPart.Foot && !_feetEnabled.Value) return;
            // Shoes/boots block the tickle (socks and stockings don't).
            // Shoes block the tickle; open footwear (heels, slippers, geta/pokkuri) leaves the top of the foot bare:
            // a hit on her skin there tickles, a hit on the footwear itself doesn't.
            // ...but never from below: the sole side stays covered by the footwear.
            if (bestHit.part == BodyPart.Foot && ((WearsShoes(best) && (!OpenTopped(best) || bestHit.normal.y < -0.2f)) || IsFootwear(bestHit.renderer)))
            {
                if (_debug.Value) Log.LogInfo($"[Hit] foot covered ({ShoeName(best)}, mesh {bestHit.renderer}) -> no tickle");
                if (freeRoam) CountFootPoke(best);
                if (!(_checkUI.Value && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()))
                {
                    PlayGameSound(_shoeSound.Value);
                    var shoeLines = ClimbLineNow() ? FootwearLines(best, Lines.For(best.dialogue != null ? best.dialogue.character : CharacterType.None)) : null;
                    if (shoeLines != null) Say(best, shoeLines, false);
                }
                return;
            }
            if (bestHit.part == BodyPart.Tummy && !_feetEnabled.Value) return;
            if (bestHit.part == BodyPart.Head && !_headEnabled.Value) return;
            if ((bestHit.part == BodyPart.BreastLeft || bestHit.part == BodyPart.BreastRight) && !_chestEnabled.Value) return;

            if (_checkUI.Value && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                if (_debug.Value) Log.LogInfo("[Click] on target but over UI -> ignored");
                return;
            }
            ExtendShrink();
            MarkBusy(best);
            // Under her chin / upper neck: the same caress as on her face (she lifts her chin).
            string topB = (bestHit.bone ?? "").Split(' ')[0].ToLowerInvariant();
            if (_strokePat.Value && topB.Contains("neck") && bestHit.part != BodyPart.BreastLeft && bestHit.part != BodyPart.BreastRight
                && (pose == Pose.Hold || pose == Pose.Hug || pose == Pose.Free))
            {
                StartStroke(best, face: true, hitPoint: bestHit.point, cam: cam); _tapKind = BodyPart.Face;
                return;
            }
            switch (bestHit.part)
            {
                case BodyPart.Head:
                    if (_strokePat.Value)
                    {
                        StartStroke(best);
                        _strokeHug = pose == Pose.Hug;
                    }
                    else HeadPat(best);
                    break;
                case BodyPart.Foot:
                    if (_strokePat.Value)
                    {
                        // Tap = tickle; hold + stroke = caressing her sole (toes curl, the foot squirms when she sits).
                        string fb = (bestHit.bone ?? "").ToLowerInvariant();
                        StartStroke(best, foot: true, footLeft: fb.Contains(".l") || fb.Contains("left") || fb.Contains("_l"), footFree: pose == Pose.Free || pose == Pose.Hold);
                        _footNoAnim = pose == Pose.Massage;   // the foot massage animates her feet itself
                    }
                    else Tickle(best, foot: true);
                    if (freeRoam) CountFootPoke(best);
                    break;
                case BodyPart.Arm:
                case BodyPart.Tummy:
                    if (pose == Pose.Free && _chargePoke.Value)
                    {
                        // Free roam: her tummy / back / lower back – tap = poke, hold and move = stroke (your hands on her).
                        _chargeG = best; _chargeLeft = false; _chargeStart = Time.time; _chargeButt = false; _chargeBody = true; _chargeDrag = Vector2.zero; _chargeMouse = Input.mousePosition;
                        break;
                    }
                    if (bestHit.part == BodyPart.Tummy) Tickle(best, foot: false); else Poke(best, false);
                    break;
                case BodyPart.Leg:
                    {
                        // Thigh or shin/ankle: from the dominant bone of the hit.
                        string topBone = (bestHit.bone ?? "").Split(' ')[0].ToLowerInvariant();
                        _legIsThigh = topBone.Contains("thigh") || topBone.Contains("upleg") || topBone.Contains("upperleg") || topBone.Contains("thight");
                        _legInStockings = (bestHit.renderer ?? "").ToLowerInvariant().Contains("stocking");
                        StartDent(best, bestHit, cam);
                        if (_strokePat.Value)
                        {
                            // Tap = poke; hold + stroke = massaging her leg (like her soles, without the toes).
                            StartStroke(best, foot: true, footLeft: topBone.Contains(".l") || topBone.Contains("left") || topBone.Contains("_l"), footFree: true);
                            _strokeLeg = true; _footNoAnim = true;
                        }
                        else LegPoke(best);
                    }
                    break;
                case BodyPart.ButtLeft:
                case BodyPart.ButtRight:
                    if (_chargePoke.Value)
                    {
                        // Hold to wind up, release: a pinch, or a proper slap when wound up.
                        _chargeG = best; _chargeLeft = bestHit.part == BodyPart.ButtLeft; _chargeStart = Time.time; _chargeButt = true; _chargeBody = false; _chargeDrag = Vector2.zero; _chargeMouse = Input.mousePosition;
                        break;
                    }
                    Poke(best, true, butt: true);
                    JiggleButt(best, cam, bestHit.part == BodyPart.ButtLeft, 1f, PokeDir(cam, bestHit.point, bestHit.normal));
                    break;
                case BodyPart.Face:
                    if (_strokePat.Value) { StartStroke(best, face: true, hitPoint: bestHit.point, cam: cam); _tapKind = BodyPart.Face; }   // tap = poke, hold + stroke = caress
                    else Poke(best, false);
                    break;
                case BodyPart.Eye:
                    if (_strokePat.Value) { StartStroke(best, face: true, hitPoint: bestHit.point, cam: cam); _tapKind = BodyPart.Eye; _tapPoint = bestHit.point; _strokeMoved = false; }
                    else { Poke(best, false, pokeEye: true); StartFlinch(best, bestHit.point, cam); }
                    break;
                case BodyPart.Glasses:
                    if (_strokePat.Value) { StartStroke(best, face: true, hitPoint: bestHit.point, cam: cam); _tapKind = BodyPart.Glasses; _tapPoint = bestHit.point; _strokeFaceMotion = false; _strokeMoved = false; }
                    else { PlayGameSound(_glassSound.Value); GlassesTapped(best); }
                    if (_debug.Value) Log.LogInfo("[Hit] glasses protect her eyes");
                    break;
                case BodyPart.Mouth:
                    if (_strokePat.Value) { StartStroke(best, face: true, hitPoint: bestHit.point, cam: cam); _tapKind = BodyPart.Mouth; _strokeMoved = false; }
                    else Poke(best, false, pokeMouth: true);
                    break;
                default:
                    if (_chargePoke.Value)
                    {
                        // Hold to power up, release to poke: up to twice as strong.
                        _chargeG = best; _chargeLeft = bestHit.part == BodyPart.BreastLeft; _chargeStart = Time.time; _chargeButt = false; _chargeBody = false; _chargeDrag = Vector2.zero; _chargeMouse = Input.mousePosition;
                        break;
                    }
                    Poke(best, true);
                    JiggleBreast(best, cam, bestHit.part == BodyPart.BreastLeft, 1f, PokeDir(cam, bestHit.point, bestHit.normal));
                    break;
            }
            // Free roam: tease her enough and she picks you up (the "E" pickup stays instant).
            // Soles: the stomp comes first (its level), the pickup only one level later.
            int pickAt = bestHit.part == BodyPart.Foot && _stompEnabled.Value ? Math.Max(_pickupLevel.Value, _stompAtLevel.Value + 1) : _pickupLevel.Value;
            if (freeRoam && !_dropping && _pickupLevel.Value >= 0 && _moods.TryGetValue(best, out var mood) && LevelOf(mood.annoyance) >= pickAt)
                StartCoroutine(PickupLater(best, 1.2f));
        }

        private readonly HashSet<Giantess> _climbSetup = new HashSet<Giantess>();
        private LevelBlessingFootGrab _footGrabBlessing;
        private bool _footGrabSearched;
        private float _nextBlessingSearch;

        /// <summary>
        /// The game only sets up foot climbing (a level blessing) outside the lobby. In the lobby we run the
        /// same setup ourselves, with the game's own foot-climb blessing, so "E" on her foot climbs.
        /// </summary>
        private void EnableClimbing(Giantess g)
        {
            _climbSetup.RemoveWhere(x => x == null);   // characters from a previous lobby
            if (_climbSetup.Contains(g)) return;
            try
            {
                if (g.footGrabManager == null) { _climbSetup.Add(g); return; }
                if (g.footGrabManager.script != null) { _climbSetup.Add(g); return; }
                // Search again after a lobby reload: the old blessing object is gone then.
                if ((!_footGrabSearched || _footGrabBlessing == null) && Time.time >= _nextBlessingSearch)
                {
                    _footGrabSearched = true;
                    _nextBlessingSearch = Time.time + 2f;
                    _footGrabBlessing = (SceneLoader.InstanceData?.GetLoadedMinorBlessing as LevelBlessingFootGrab)
                        ?? Resources.FindObjectsOfTypeAll<LevelBlessingFootGrab>().FirstOrDefault();
                    if (_debug.Value || _footGrabBlessing != null) Log.LogInfo(_footGrabBlessing != null ? "[Climb] found the foot-climb blessing" : "[Climb] foot-climb blessing not loaded in the lobby");
                }
                if (_footGrabBlessing == null) return;
                _footGrabBlessing.Setup(g);
                _climbSetup.Add(g);
                Log.LogInfo($"[Climb] climbing enabled on {g.dialogue?.character}");
            }
            catch (Exception e) { _climbSetup.Add(g); Log.LogWarning($"[Climb] could not enable climbing on {g.dialogue?.character}: {e.Message}"); }
        }

        // ---------------------------------------------------------------- growth (Akipo, headpats)

        private bool _growWhyLogged;

        // Her normal lobby size, and whether she is bigger than that right now.
        internal static readonly Dictionary<Giantess, float> BaseScale = new Dictionary<Giantess, float>();
        internal static bool IsGrown(Giantess g) => g != null && BaseScale.TryGetValue(g, out float b) && g.scale > b * 1.02f;

        private bool _wasClimbing, _shrinking;
        private float _releasedAt = -1f;

        /// <summary>After you let go of her (jump off / "R") while she is grown, she shrinks back after a moment.</summary>
        private void WatchRelease()
        {
            var player = PlayerDriver.LocalPlayer;
            if (player == null) return;
            // Grown (however the growth started): full-strength body, so she breaks what she touches.
            if (_destroyWhenGrown && FootClimberPerk())
                foreach (var gg in BaseScale.Keys)
                    if (gg != null && !_hardened.Contains(gg) && IsGrown(gg)) { _hardened.Add(gg); HardenColliders(gg); }
            bool climbing = player.footGrabbed;
            if (_wasClimbing && !climbing) _releasedAt = Time.time;
            _wasClimbing = climbing;
            if (!climbing && _releasedAt >= 0f && BaseScale.Keys.Any(IsGrowing)) _releasedAt = Time.time;   // wait until the growth is over
            if (climbing || _shrinking || _releasedAt < 0f || Time.time - _releasedAt < _shrinkDelay.Value) return;
            _releasedAt = -1f;
            foreach (var kv in BaseScale.ToList())
                if (kv.Key != null && IsGrown(kv.Key)) { StartCoroutine(ShrinkBack(kv.Key, kv.Value)); break; }
        }

        /// <summary>The end-game "shrink" pieces: jump-turn-shrink animation, shrinking particles and sound; feet kept on the ground.</summary>
        private IEnumerator ShrinkBack(Giantess g, float baseScale)
        {
            _shrinking = true;
            float start = g.scale;
            Log.LogInfo($"[Grow] {g.dialogue?.character} shrinks back {Meters(g):F0} m -> {baseScale * 30f:F0} m");
            try { g.sfxManager?.shrinkingParticleSystem?.Play(); } catch { }
            try { g.sfxManager?.growthStartAudioSource?.PlayAudioOneshot(); } catch { }
            float dur = 2f;
            // The animator state she is in now (her lobby idle). The shrink clip has no way back out on its
            // own in the lobby controller, so we return to this state afterwards.
            Animator anim = null; int backHash = 0; bool played = false;
            try
            {
                anim = g.giantessIK != null ? g.giantessIK.animator : g.animator;
                if (anim != null)
                {
                    backHash = anim.GetCurrentAnimatorStateInfo(0).fullPathHash;
                    int hash = Animator.StringToHash("Jump Turn Shrink");
                    if (anim.HasState(0, hash)) { anim.CrossFadeInFixedTime(hash, 0.2f, 0); played = true; }
                }
            }
            catch { }
            Vector3 startPos = g.transform.position; Quaternion startRot = g.transform.rotation;
            var feet = SnapFeet(g);
            bool hasPose = BasePose.TryGetValue(g, out var pose);
            float t = 0f;
            while (t < dur && g != null)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, t / dur);
                g.scale = Mathf.Lerp(start, baseScale, k);
                if (hasPose)
                {
                    try { g.SetPosition(Vector3.Lerp(startPos, pose.pos, k)); } catch { }
                    g.transform.rotation = Quaternion.Slerp(startRot, pose.rot, k);
                }
                try { g.UpdateScale(); PlaceFeet(g, feet); } catch { }
                yield return null;
            }
            if (g != null)
            {
                g.scale = baseScale;
                if (hasPose) { try { g.SetPosition(pose.pos); } catch { } g.transform.rotation = pose.rot; }
                try { g.UpdateScale(); PlaceFeet(g, feet); } catch { }
                try { g.sfxManager?.shrinkingParticleSystem?.Stop(); } catch { }
                try { g.sfxManager?.PlayGrowthImpactSmall(); } catch { }
                try { g.UpdateFootstepAudio(); } catch { }   // her footsteps sound her size again (the game does this after growing)
                if (g.growth != null) { g.growth.growthCharge = 0f; g.growth.wantsToGrowTrigger = false; }
                try { if (played && anim != null && backHash != 0) anim.CrossFadeInFixedTime(backHash, 0.3f, 0); } catch { }
                RestoreLobbyState(g);
            }
            // The idle pivot only re-places the left foot; once it has started, re-place the right one too.
            float until = Time.time + 1.5f;
            while (g != null && Time.time < until)
            {
                var beh = g.aiLogic?.currentBehaviour as GiantessBehaviourStandIdle;
                var ik = g.giantessIK;
                if (beh == null || ik == null) break;
                if (ik.leftFootIK != null && ik.leftFootIK.nextStepState == FollowingStepState.FinishMatchIdle)
                {
                    if (ik.rightFootIK != null) ik.rightFootIK.nextStepState = FollowingStepState.FinishMatchIdle;
                    break;
                }
                yield return null;
            }
            _shrinking = false;
        }

        internal static readonly Dictionary<Giantess, GiantessBehaviour> LobbyBehaviour = new Dictionary<Giantess, GiantessBehaviour>();
        internal static readonly Dictionary<Giantess, float> LobbyMaxScale = new Dictionary<Giantess, float>();
        internal static readonly Dictionary<Giantess, (Vector3 pos, Quaternion rot)> BasePose = new Dictionary<Giantess, (Vector3, Quaternion)>();

        /// <summary>
        /// After the shrink: put her back exactly as the lobby had her – her lobby behaviour (the one that
        /// handles pickup), no grow behaviour, the lobby's size limit and scale cap.
        /// </summary>
        private static void RestoreLobbyState(Giantess g)
        {
            try
            {
                var ai = g.aiLogic;
                if (ai != null)
                {
                    ai.nextBehaviourQueue = default;
                    ai.nextMovementPath = null;
                    if (LobbyBehaviour.TryGetValue(g, out var lobby) && lobby != null && ai.currentBehaviour != lobby)
                    {
                        try { ai.currentBehaviour?.BehaviourEnd(ai); } catch { }
                        ai.previousBehaviour = ai.currentBehaviour;
                        ai.currentBehaviour = lobby;
                        lobby.BehaviourStart(ai);
                    }
                    var grow = g.gtsBehGrowScript;
                    if (grow != null && ai.behaviours != null && ai.currentBehaviour != grow)
                    {
                        ai.behaviours = ai.behaviours.Where(b => b != grow).ToArray();
                        ai.typeToBehaviour?.Remove(typeof(GiantessBehaviourGrow));
                        g.gtsBehGrowScript = null;
                        UnityEngine.Object.Destroy(grow);
                    }
                }
                // The feet keep their old (big) footing until she moves: let her idle fidget/pivot right away,
                // which re-places the feet like after any normal step.
                if (ai?.currentBehaviour is GiantessBehaviourStandIdle idle) idle.interruptTime = Time.time + 0.4f;
                var setup = SetupManager.Instance;
                if (setup != null && LobbyMaxScale.TryGetValue(g, out float max)) setup.gts_MaxScale = max;
                if (g.growth != null) g.growth.reachedScaleCap = true;
                SoftenColliders(g); _hardened.Remove(g);
                LobbyBehaviour.Remove(g); LobbyMaxScale.Remove(g); BaseScale.Remove(g); BasePose.Remove(g);
                Log.LogInfo($"[Grow] {g.dialogue?.character} back to normal (behaviour {ai?.currentBehaviour?.GetType().Name ?? "none"})");
            }
            catch (Exception e) { Log.LogWarning("[Grow] restore failed: " + e.Message); }
        }

        // ---- Crouch (test): foot pokes make her crouch down in place, then stand up again.
        internal static readonly HashSet<Giantess> Crawling = new HashSet<Giantess>();
        internal static readonly Dictionary<Giantess, Vector3> CrawlSpot = new Dictionary<Giantess, Vector3>();
        private int _footPokes;
        private float _lastFootPoke;

        /// <summary>Akipo standing idle in the lobby, free for an animation of ours (crouch, stomp).</summary>
        private bool CanCrawl(Giantess g) => _crawlEnabled.Value && CanAnimate(g);

        private bool CanAnimate(Giantess g)
        {
            if (g == null || g.dialogue == null || g.dialogue.character != CharacterType.Akipo) return false;
            if (SetupManager.Instance == null || !SetupManager.Instance.isLobby) return false;
            if (Crawling.Contains(g) || _shrinking || IsGrown(g) || IsGrowing(g)) return false;
            return g.aiLogic != null && g.aiLogic.currentBehaviour is GiantessBehaviourStandIdle;
        }

        private void CountFootPoke(Giantess g)
        {
            if (!CanCrawl(g)) return;
            // Crouching is her playful reaction: only while she is still giggling (then the stomp, then the pickup).
            if (_moods.TryGetValue(g, out var mood) && LevelOf(mood.annoyance) >= 2) { _footPokes = 0; return; }
            if (Time.time - _lastFootPoke > 10f) _footPokes = 0;
            _lastFootPoke = Time.time;
            if (++_footPokes < Mathf.Max(1, _pokesPerCrawl.Value)) return;
            _footPokes = 0;
            StartCoroutine(CrawlDown(g));
        }

        // ---- Tease stomp: tickle her soles too much (free roam, lobby) and she stomps her foot.
        private float _lastStomp = -99f;

        private void MaybeStomp(Giantess g, int lvl)
        {
            if (!_stompEnabled.Value || lvl < _stompAtLevel.Value || Time.time - _lastStomp < 8f) return;
            if (!CanAnimate(g)) return;   // standing idle in the lobby = nobody holds you
            _lastStomp = Time.time;
            StartCoroutine(TeaseStomp(g));
        }

        private IEnumerator TeaseStomp(Giantess g)
        {
            var ik = g.giantessIK; var anim = g.animator;
            if (ik == null || anim == null) yield break;
            int stomp = Animator.StringToHash("TeaseStomp"), idle = Animator.StringToHash("Idle");
            if (!anim.HasState(0, stomp)) { Log.LogInfo("[Stomp] no TeaseStomp animation on " + g.dialogue?.character); yield break; }
            var beh = g.aiLogic.currentBehaviour as GiantessBehaviourStandIdle;
            if (beh != null) beh.interruptTime = Time.time + 9999f;
            Log.LogInfo($"[Stomp] {g.dialogue?.character} stomps her foot");
            var feet = SnapFeet(g);
            Crawling.Add(g); CrawlSpot[g] = g.transform.position;
            if (ik.rightFootIK != null) ik.rightFootIK.nextStepState = FollowingStepState.MatchIdle;
            anim.CrossFadeInFixedTime(stomp, 0.15f, 0);
            yield return new WaitForSeconds(0.3f);
            float timeout = Time.time + 6f;
            while (g != null && Time.time < timeout)
            {
                var st = anim.GetCurrentAnimatorStateInfo(0);
                if (st.shortNameHash == idle && !anim.IsInTransition(0)) break;
                if (st.shortNameHash == stomp && st.normalizedTime > 0.92f) { anim.CrossFadeInFixedTime(idle, 0.3f, 0); yield return new WaitForSeconds(0.35f); break; }
                yield return null;
            }
            if (g != null)
            {
                if (CrawlSpot.TryGetValue(g, out var spot)) { try { g.SetPosition(spot); } catch { } }
                PlaceFeet(g, feet);
                foreach (var l in new GiantessLimbIK[] { ik.leftFootIK, ik.rightFootIK })
                    if (l != null) l.nextStepState = FollowingStepState.CompleteIdle;
                if (beh != null) beh.interruptTime = Time.time + UnityEngine.Random.Range(10f, 30f);
                Log.LogInfo($"[Stomp] {g.dialogue?.character} done");
            }
            Crawling.Remove(g); CrawlSpot.Remove(g);
        }

        private IEnumerator CrawlDown(Giantess g)
        {
            var ik = g.giantessIK; var anim = g.animator;
            if (ik == null || anim == null) yield break;
            int down = Animator.StringToHash("Crouch Down"), crouching = Animator.StringToHash("Crouching"),
                up = Animator.StringToHash("Crouch Up"), idle = Animator.StringToHash("Idle");
            int target = anim.HasState(0, down) ? down : anim.HasState(0, crouching) ? crouching : 0;
            if (target == 0 || !anim.HasState(0, up)) { Log.LogInfo($"[Crouch] no crouch animation on {g.dialogue?.character}"); yield break; }
            var beh = g.aiLogic.currentBehaviour as GiantessBehaviourStandIdle;
            if (beh != null) beh.interruptTime = Time.time + 9999f;   // no idle fidget while she is down
            Log.LogInfo($"[Crouch] {g.dialogue?.character} crouches down");
            var feet = SnapFeet(g);
            Crawling.Add(g); CrawlSpot[g] = g.transform.position;
            try
            {
                var ex = g.expressionManager;
                ex?.eyeOverride.SetBehaviour(ExpressionEnum.Smug);
                ex?.mouthOverride.SetBehaviour(ExpressionEnum.MouthSmile);
            }
            catch { }
            anim.CrossFadeInFixedTime(target, 0.6f, 0);
            float until = Time.time + 1.5f + Mathf.Max(0.5f, _crawlSeconds.Value);
            while (g != null && Time.time < until) yield return null;
            if (g == null) yield break;
            Log.LogInfo($"[Crouch] {g.dialogue?.character} stands up");
            anim.CrossFadeInFixedTime(up, 0.3f, 0);
            try { g.expressionManager?.eyeOverride.ClearBehaviour(); g.expressionManager?.mouthOverride.ClearBehaviour(); } catch { }
            yield return new WaitForSeconds(0.5f);
            float timeout = Time.time + 6f;
            bool toIdle = false;
            while (g != null && Time.time < timeout)
            {
                var st = anim.GetCurrentAnimatorStateInfo(0);
                if (st.shortNameHash == idle && !anim.IsInTransition(0)) break;
                if (!toIdle && st.shortNameHash == up && st.normalizedTime > 0.9f) { anim.CrossFadeInFixedTime(idle, 0.4f, 0); toIdle = true; }
                yield return null;
            }
            if (g != null)
            {
                if (CrawlSpot.TryGetValue(g, out var spot)) { try { g.SetPosition(spot); } catch { } }
                PlaceFeet(g, feet);
                if (beh != null) beh.interruptTime = Time.time + UnityEngine.Random.Range(10f, 30f);
                Log.LogInfo($"[Crouch] {g.dialogue?.character} is standing again");
            }
            Crawling.Remove(g); CrawlSpot.Remove(g);
        }

        // ---- Destruction while grown: the lobby softens her body colliders (force 4, things break from 5).
        private static readonly Dictionary<ArmatureCollider, (ArmatureCollider.CapsuleProperties mv, ArmatureCollider.CapsuleProperties st, ArmatureCollider.CapsuleProperties lt)> _softProps
            = new Dictionary<ArmatureCollider, (ArmatureCollider.CapsuleProperties, ArmatureCollider.CapsuleProperties, ArmatureCollider.CapsuleProperties)>();

        /// <summary>Grown: give her body colliders the game's normal (level) strength, so she breaks what she touches.</summary>
        internal static void HardenColliders(Giantess g)
        {
            if (!_destroyWhenGrown) return;
            int n = 0;
            foreach (var c in g.GetComponentsInChildren<ArmatureCollider>(true))
            {
                if (!_softProps.ContainsKey(c)) _softProps[c] = (c.movementCapsuleProps, c.stepCapsuleProps, c.stepLightCapsuleProps);
                c.movementCapsuleProps = new ArmatureCollider.CapsuleProperties(1f, 1f, 5f, 5f);
                c.stepCapsuleProps = new ArmatureCollider.CapsuleProperties(4f, 20f, 5f, 1f);
                c.stepLightCapsuleProps = new ArmatureCollider.CapsuleProperties(2f, 10f, 5f, 1f);
                n++;
            }
            Log.LogInfo($"[Destruct] {g.dialogue?.character} is grown: {n} body colliders at full strength");
        }

        /// <summary>Back to her lobby size: the lobby's soft colliders again.</summary>
        internal static void SoftenColliders(Giantess g)
        {
            foreach (var c in g.GetComponentsInChildren<ArmatureCollider>(true))
                if (_softProps.TryGetValue(c, out var o)) { c.movementCapsuleProps = o.mv; c.stepCapsuleProps = o.st; c.stepLightCapsuleProps = o.lt; _softProps.Remove(c); }
        }

        internal static bool _destroyWhenGrown = true;
        private static readonly HashSet<Giantess> _hardened = new HashSet<Giantess>();

        /// <summary>Debug (F10): the lobby's destructibles near each character, and her body colliders.</summary>
        private void LogDestructibles()
        {
            try
            {
                var mgr = KiriHLODManager.Instance;
                var tree = mgr != null ? mgr.destructibleTree : null;
                var all = tree != null ? tree.destructibles : null;
                var pl = PlayerDriver.LocalPlayer;
                if (pl != null)
                {
                    float r = 1.5f * Mathf.Max(0.2f, pl.playerScale.GetModifiedValue);
                    foreach (var c in Physics.OverlapSphere(pl.transform.position, r, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (c == null) continue;
                        var gg = c.GetComponentInParent<Giantess>();
                        string path = c.name; for (var x = c.transform.parent; x != null && path.Length < 160; x = x.parent) path = x.name + "/" + path;
                        Log.LogInfo($"[Near] {(gg != null ? gg.dialogue?.character.ToString() : "-")} layer {LayerMask.LayerToName(c.gameObject.layer)} {c.GetType().Name} {path}");
                    }
                }
                // The game's hand icons as PNG (to place the pointer's pivot on the fingertip).
                try
                {
                    string dir = System.IO.Path.Combine(Plugin.Dir, "dump");
                    System.IO.Directory.CreateDirectory(dir);
                    var pt = IconTexture(GameUI.Instance?.pointingGameObject, 128);
                    var gt = IconTexture(GameUI.Instance?.grabGameObject, 128);
                    if (pt != null) System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, "icon_pointing.png"), ImageConversion.EncodeToPNG(pt));
                    if (gt != null) System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, "icon_grab.png"), ImageConversion.EncodeToPNG(gt));
                    var prt = GameUI.Instance?.pointingGameObject?.transform as RectTransform;
                    Log.LogInfo($"[Icons] saved to {dir}; pointing pivot {prt?.pivot} size {prt?.rect.size}");
                }
                catch (Exception e) { Log.LogWarning("[Icons] " + e.Message); }
                // Heart effects anywhere in memory (particles, materials, textures), for reuse.
                foreach (var ps in Resources.FindObjectsOfTypeAll<ParticleSystem>())
                    if (ps != null && ps.name.ToLowerInvariant().Contains("heart"))
                    {
                        string path = ps.name; for (var x = ps.transform.parent; x != null && path.Length < 160; x = x.parent) path = x.name + "/" + path;
                        Log.LogInfo($"[Hearts] particle '{path}' scene={(ps.gameObject.scene.IsValid() ? ps.gameObject.scene.name : "(asset)")}");
                    }
                foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                    if (m != null && m.name.ToLowerInvariant().Contains("heart")) Log.LogInfo($"[Hearts] material '{m.name}' shader {m.shader?.name}");
                foreach (var t in Resources.FindObjectsOfTypeAll<Texture2D>())
                    if (t != null && t.name.ToLowerInvariant().Contains("heart")) Log.LogInfo($"[Hearts] texture '{t.name}' {t.width}x{t.height}");
                Log.LogInfo($"[Destruct] manager={(mgr != null)} tree={(tree != null)} destructibles={(all == null ? -1 : all.Length)}");
                var scene = FindObjectsOfType<DestructibleParent>();
                Log.LogInfo($"[Destruct] DestructibleParent objects in scene: {scene.Length} (active {scene.Count(d => d.active)}, undestructible {scene.Count(d => d.undestructible)}, colliderOnly {scene.Count(d => d.onlyApplyOnColliders)}, inTree {(all == null ? 0 : scene.Count(d => System.Array.IndexOf(all, d) >= 0))})");
                foreach (var g in AllGiantesses())
                {
                    var name = g.dialogue != null ? g.dialogue.character.ToString() : g.name;
                    Vector3 pos = g.transform.position;
                    foreach (var d in scene.OrderBy(d => Vector3.Distance(d.transform.position, pos)).Take(4))
                    {
                        Vector3 dp = d.transform.position - pos; float h = new Vector2(dp.x, dp.z).magnitude;
                        Log.LogInfo($"[Destruct]   {name}: '{d.name}' {h:F1} away (her size {g.scale:F2}) active={d.active} undestructible={d.undestructible} colliderOnly={d.onlyApplyOnColliders}");
                    }
                    var cols = g.GetComponentsInChildren<ArmatureCollider>(true);
                    int on = cols.Count(c => c.enabled && c.gameObject.activeInHierarchy), owned = cols.Count(c => c.IsGiantessOwned);
                    var c0 = cols.FirstOrDefault();
                    Log.LogInfo($"[Destruct]   {name}: body colliders {cols.Length} (enabled {on}, set up {owned})" + (c0 != null ? $", movement force {c0.movementCapsuleProps.closeForce}/{c0.movementCapsuleProps.farForce}, step force {c0.stepCapsuleProps.closeForce}/{c0.stepCapsuleProps.farForce}" : ""));
                }
            }
            catch (Exception e) { Log.LogWarning("[Destruct] " + e); }
        }

        /// <summary>Is her growth running, queued, or about to be queued?</summary>
        private bool IsGrowing(Giantess g)
        {
            if (g == null) return false;
            if (_growPending.Contains(g)) return true;
            var ai = g.aiLogic;
            if (ai == null) return false;
            return ai.currentBehaviour is GiantessBehaviourGrow
                || ai.nextBehaviourQueue.behaviour == typeof(GiantessBehaviourGrow)
                || (g.growth != null && g.growth.wantsToGrowTrigger);
        }

        /// <summary>Her feet's footing, in her own space (position/rotation relative to her, in units of her size).</summary>
        private struct FeetSnapshot { public Vector3 lp, ln, rp, rn; public Quaternion lpr, lnr, rpr, rnr; public bool ok; }

        private static FeetSnapshot SnapFeet(Giantess g)
        {
            var s = new FeetSnapshot();
            var ik = g.giantessIK; if (ik == null || ik.leftFootIK == null || ik.rightFootIK == null) return s;
            Vector3 pos = g.transform.position; Quaternion inv = Quaternion.Inverse(g.transform.rotation); float sc = Mathf.Max(g.scale, 0.0001f);
            Vector3 L(Vector3 w) => inv * (w - pos) / sc;
            s.lp = L(ik.leftFootIK.lastGroundedPosition); s.ln = L(ik.leftFootIK.nextGroundedPosition);
            s.rp = L(ik.rightFootIK.lastGroundedPosition); s.rn = L(ik.rightFootIK.nextGroundedPosition);
            s.lpr = inv * ik.leftFootIK.lastGroundedRotation; s.lnr = inv * ik.leftFootIK.nextGroundedRotation;
            s.rpr = inv * ik.rightFootIK.lastGroundedRotation; s.rnr = inv * ik.rightFootIK.nextGroundedRotation;
            s.ok = true;
            return s;
        }

        /// <summary>Put the feet's footing where it belongs for her current position, rotation and size.</summary>
        private static void PlaceFeet(Giantess g, FeetSnapshot s)
        {
            if (!s.ok) { KeepFeetGrounded(g); return; }
            var ik = g.giantessIK; if (ik == null) return;
            Vector3 pos = g.transform.position; Quaternion rot = g.transform.rotation; float sc = g.scale;
            Vector3 W(Vector3 l) => pos + rot * (l * sc);
            ik.leftFootIK.lastGroundedPosition = W(s.lp); ik.leftFootIK.nextGroundedPosition = W(s.ln);
            ik.rightFootIK.lastGroundedPosition = W(s.rp); ik.rightFootIK.nextGroundedPosition = W(s.rn);
            ik.leftFootIK.lastGroundedRotation = rot * s.lpr; ik.leftFootIK.nextGroundedRotation = rot * s.lnr;
            ik.rightFootIK.lastGroundedRotation = rot * s.rpr; ik.rightFootIK.nextGroundedRotation = rot * s.rnr;
            foreach (var f in new[] { ik.leftFootIK, ik.rightFootIK })
            {
                f.lastGiantessPosition = g.GetPosition();
                f.lastGiantessRotation = g.GetRotation();
            }
        }

        /// <summary>Like the game's growth does: move the feet's grounded positions to where they should be now.</summary>
        private static void KeepFeetGrounded(Giantess g)
        {
            var ik = g.giantessIK; if (ik == null) return;
            foreach (var f in new[] { ik.leftFootIK, ik.rightFootIK })
                if (f != null) f.lastGroundedPosition = f.nextGroundedPosition;
        }

        /// <summary>
        /// The lobby characters lack the game's growth behaviour. Add it next to her other behaviours and
        /// register it with her AI, so the game's own growth (animation, grounded feet, lines, sounds) can run.
        /// </summary>
        private static void EnsureGrowBehaviour(Giantess g)
        {
            if (g.gtsBehGrowScript != null) return;
            try
            {
                var ai = g.aiLogic;
                if (ai == null || ai.behaviours == null || ai.behaviours.Length == 0) return;
                var host = ai.behaviours[0].gameObject;
                var grow = host.AddComponent<GiantessBehaviourGrow>();   // its Awake sets g.gtsBehGrowScript
                if (g.gtsBehGrowScript == null) g.gtsBehGrowScript = grow;
                ai.typeToBehaviour[typeof(GiantessBehaviourGrow)] = grow;
                var list = new List<GiantessBehaviour>(ai.behaviours) { grow };
                ai.behaviours = list.ToArray();
                Log.LogInfo($"[Grow] added the game's growth behaviour to {g.dialogue?.character}");
            }
            catch (Exception e) { Log.LogWarning("[Grow] could not add the growth behaviour: " + e.Message); }
        }

        /// <summary>
        /// The lobby pins her size (min scale == max scale, so "scale cap reached"). Raise the game's max
        /// scale to MaxMeters and clear the cap, so its own growth can actually grow her. A lobby reload resets it.
        /// </summary>
        private void UnlockLobbyGrowth(Giantess g)
        {
            try
            {
                var setup = SetupManager.Instance;
                if (setup == null || !setup.isLobby || g.growth == null) return;
                float perScale = 30f;
                try { if (LootZoneManager.Instance != null) perScale = LootZoneManager.Instance.meterPerScale; } catch { }
                float maxScale = MaxGrowScale(perScale);
                if (!LobbyMaxScale.ContainsKey(g)) LobbyMaxScale[g] = setup.gts_MaxScale;
                if (setup.gts_MaxScale < maxScale)
                {
                    setup.gts_MaxScale = maxScale;
                    Log.LogInfo($"[Grow] lobby max size raised to {maxScale * perScale:F0} m (scale {maxScale:F2}, now {g.scale:F2})");
                }
                if (g.growth.reachedScaleCap && g.scale < maxScale - 0.001f) g.growth.reachedScaleCap = false;
                if (!BaseScale.ContainsKey(g))
                {
                    BaseScale[g] = g.scale;
                    BasePose[g] = (g.transform.position, g.transform.rotation);
                }
                var curBeh = g.aiLogic?.currentBehaviour;
                if (!LobbyBehaviour.ContainsKey(g) && curBeh != null && !(curBeh is GiantessBehaviourGrow)) LobbyBehaviour[g] = curBeh;
                EnsureGrowBehaviour(g);
                // The lobby computes a zero-sized growth bar: use the game's normal base size.
                if (!(g.growth.growthMaxCharge > 0f)) g.growth.growthMaxCharge = 100f;
                if (float.IsNaN(g.growth.growthCharge)) g.growth.growthCharge = 0f;
            }
            catch (Exception e) { Log.LogWarning("[Grow] " + e.Message); }
        }

        /// <summary>
        /// Her size limit (scale units): MaxMeters if set, otherwise the game's own max giantess size setting
        /// (the level select slider, SceneLoader.InstanceData), so the lobby grows her as far as the game would.
        /// </summary>
        private float MaxGrowScale(float perScale)
        {
            if (_growMaxMeters.Value > 0f) return _growMaxMeters.Value / perScale;
            try
            {
                var data = SceneLoader.InstanceData;
                if (data != null)
                {
                    float sc = data.GetMaxSizeScale();
                    if (sc > 0f) return sc;
                }
            }
            catch { }
            return 90f / perScale;   // fallback: 90 m
        }

        /// <summary>Her height in meters (the lobby has no LootZoneManager: use the game's default 30 m per scale unit).</summary>
        private static float Meters(Giantess g)
        {
            float perScale = 30f;
            try { if (LootZoneManager.Instance != null) perScale = LootZoneManager.Instance.meterPerScale; } catch { }
            return g.scale * perScale;
        }

        private bool CanGrow(Giantess g)
        {
            if (!_growEnabled.Value || g == null || !FootClimberPerk()) return false;
            if (g.dialogue == null || g.dialogue.character != CharacterType.Akipo) return false;
            UnlockLobbyGrowth(g);
            string why = g.growth == null ? "no growth component" : g.growth.disableGrowth ? "growth disabled by the game (scale cap / nutrition)" : g.scale >= MaxGrowScale(Meters(g) / Mathf.Max(g.scale, 0.0001f)) - 0.001f ? $"already {Meters(g):F0} m (max)" : null;
            if (why != null)
            {
                if (!_growWhyLogged) { _growWhyLogged = true; Log.LogInfo($"[Grow] {g.dialogue.character} can't grow: {why}"); }
                return false;
            }
            return true;
        }


        /// <summary>A climbing step fills her growth bar; when it is full she grows a stage (the game's own growth).</summary>
        private void AddGrowthCharge(Giantess g)
        {
            if (!CanGrow(g)) return;
            var gr = g.growth;
            float step = gr.growthMaxCharge / Mathf.Max(1, _patsPerGrowth.Value);   // climbs per stage
            gr.UpdateScaleGrowthHelper(step);
            Log.LogInfo($"[Grow] {g.dialogue?.character} bar {gr.growthCharge / gr.growthMaxCharge:P0} ({Meters(g):F0} m)");
            if (gr.WantsToGrowSpurt && !_growPending.Contains(g)) StartCoroutine(GrowSoon(g));
        }

        private readonly HashSet<Giantess> _growPending = new HashSet<Giantess>();
        private bool _growing;

        /// <summary>One growth stage: the game's growth sounds and glow, a smooth size change, and her GROW_END line.</summary>
        private IEnumerator OwnGrowth(Giantess g)
        {
            if (_growing) yield break;
            _growing = true;
            float perScale = 30f;
            try { if (LootZoneManager.Instance != null) perScale = LootZoneManager.Instance.meterPerScale; } catch { }
            float start = g.scale, end = Mathf.Min(start * _growStep.Value, MaxGrowScale(perScale));
            g.growth.growthCharge = 0f;
            try { g.sfxManager?.PlayGrowthStart(); } catch { }
            try { g.fresnelAnimation?.ApplyGrowthSmallBurst(); } catch { }
            Log.LogInfo($"[Grow] {g.dialogue?.character} grows {start * perScale:F0} m -> {end * perScale:F0} m");
            float t = 0f, dur = 2.5f;
            while (t < dur && g != null)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, t / dur);
                g.scale = Mathf.Lerp(start, end, k);
                try { g.UpdateScale(); } catch { }
                yield return null;
            }
            if (g != null)
            {
                g.scale = end;
                try { g.UpdateScale(); } catch { }
                try { g.sfxManager?.PlayGrowthImpact(); } catch { }
                try { g.fresnelAnimation?.ApplyGrowthSmallBurst(); } catch { }
                try { DialogueManager.Instance?.AddDialgoueGroup(g, g.GetDialogueKey("GROW_END")); } catch (Exception e) { Log.LogInfo("[Grow] no GROW_END line: " + e.Message); }
            }
            _growing = false;
        }

        /// <summary>After her happy reaction, start the growth – unless the game already did.</summary>
        private IEnumerator GrowSoon(Giantess g)
        {
            _growPending.Add(g);
            yield return new WaitForSeconds(1.5f);
            _growPending.Remove(g);
            if (g == null || g.growth == null || !g.growth.WantsToGrowSpurt) yield break;
            if (g.gtsBehGrowScript == null)
            {
                // The lobby has no growth behaviour: play the growth ourselves with the game's own pieces.
                StartCoroutine(OwnGrowth(g));
                yield break;
            }
            try
            {
                var ai = g.aiLogic;
                var cur = ai?.currentBehaviour;
                if (cur == null) yield break;
                if (float.IsNaN(g.scaleExponentialScale) || g.scaleExponentialScale <= 0f) g.scaleExponentialScale = g.scale * 0.1f;
                if (float.IsNaN(g.scale)) yield break;
                if (!LobbyBehaviour.ContainsKey(g) && !(cur is GiantessBehaviourGrow)) LobbyBehaviour[g] = cur;
                var payload = g.growth.CreateGrowBehaviourPayload();
                cur.BehaviourAttemptSendInterrupt(ai, payload);
                g.growth.wantsToGrowTrigger = true;
                ai.QueueBehaviour(payload);
                Log.LogInfo($"[Grow] {g.dialogue?.character} grows with the game's growth ({Meters(g):F0} m)");
            }
            catch (Exception e) { Log.LogWarning("[Grow] game growth failed, using the simple one: " + e.Message); StartCoroutine(OwnGrowth(g)); }
        }

        /// <summary>Debug: why can't you climb her in the lobby? (GrabFoot state)</summary>
        private static void LogClimbState(Giantess g)
        {
            try
            {
                var player = PlayerDriver.LocalPlayer;
                var gfs = g.GetComponentsInChildren<GrabFoot>(true);
                string state = gfs.Length == 0 ? "no GrabFoot component" : string.Join("; ", gfs.Select(gf =>
                    $"{gf.name} active={gf.gameObject.activeInHierarchy} enabled={gf.enabled} canGrab={(player != null && gf.CanMainInteract(player))}"));
                Log.LogInfo($"[Climb] {g.dialogue?.character}: {state} | footGrabManager={(g.footGrabManager != null ? (g.footGrabManager.isActiveAndEnabled ? "on" : "off") : "missing")} | angry={g.aiLogic?.IsCurrentBehaviourAngry()}");
            }
            catch (Exception e) { Log.LogInfo("[Climb] " + e.Message); }
        }

        /// <summary>Pickup key: the nearest character in free roam that can pick you up does so.</summary>
        private void PickupNearest()
        {
            var player = PlayerDriver.LocalPlayer;
            var setup = SetupManager.Instance;
            if (player == null || setup == null || !setup.isLobby || player.footGrabbed) return;
            Vector3 me = PlayerDriver.GetPlayerPosition();
            Giantess best = null; float bestD = float.MaxValue;
            foreach (var kv in Plugin_Active.Poses)
            {
                if (kv.Key == null || kv.Value != Pose.Free) continue;
                var call = kv.Key.GetComponentInChildren<CallGiantess>();
                if (call == null) continue;
                float d = Vector3.Distance(me, kv.Key.transform.position);
                if (d < bestD) { bestD = d; best = kv.Key; }
            }
            if (best == null) return;
            RequestPickup(best);
        }

        internal static bool LetClimbWinPaused, ClimbBypass;
        internal static GrabFoot AimedFoot;
        internal static int AimedFootFrame = -99;
        internal static float AimedFootTime = -99f;
        private GrabFoot _heldFoot;
        private float _heldSince = -1f;
        private bool _heldPicked;

        /// <summary>"E" on her foot in the lobby: a tap climbs (the game's own climb), holding asks her to pick you up.</summary>
        private void HandleFootKey()
        {
            var player = PlayerDriver.LocalPlayer;
            if (player == null || player.footGrabbed) { _heldFoot = null; return; }
            bool aiming = AimedFoot != null && Time.frameCount - AimedFootFrame <= 2;
            if (Input.GetKeyDown(KeyCode.E) && aiming) { _heldFoot = AimedFoot; _heldSince = Time.time; _heldPicked = false; }
            if (_heldFoot == null) return;
            if (Input.GetKey(KeyCode.E))
            {
                if (!_heldPicked && Time.time - _heldSince >= _holdSeconds.Value)
                {
                    _heldPicked = true;
                    var g = _heldFoot.giantess;
                    if (g != null) RequestPickup(g);
                }
                return;
            }
            // released
            var foot = _heldFoot; _heldFoot = null;
            if (_heldPicked || foot == null) return;
            ClimbBypass = true;
            try
            {
                if (foot.CanMainInteract(player)) { foot.OnMainInteract(player); Log.LogInfo("[Climb] climbing"); }
            }
            catch (Exception e) { Log.LogWarning("[Climb] " + e.Message); }
            finally { ClimbBypass = false; }
        }

        /// <summary>Same as pressing "E" at her: the game's own call/pickup interaction.</summary>
        private void RequestPickup(Giantess g)
        {
            var player = PlayerDriver.LocalPlayer;
            var call = g.GetComponentInChildren<CallGiantess>();
            if (player == null || call == null) { Log.LogInfo("[Pickup] no call interaction found"); return; }
            if (IsGrown(g)) { Log.LogInfo("[Pickup] she is grown – no pickup until she is back to normal"); return; }
            if (Crawling.Contains(g)) { Log.LogInfo("[Pickup] she is busy (crouching / stomping) – no pickup now"); return; }
            LetClimbWinPaused = true;   // our own pickup must not step aside for climbing
            try
            {
                if (!call.CanMainInteract(player)) { Log.LogInfo("[Pickup] she cannot pick you up right now"); return; }
                call.OnMainInteract(player);
            }
            finally { LetClimbWinPaused = false; }
            Log.LogInfo($"[Pickup] {g.dialogue?.character} picks you up");
        }

        private bool _pickupPending;

        private IEnumerator PickupLater(Giantess g, float delay)
        {
            if (_pickupPending) yield break;
            _pickupPending = true;
            yield return new WaitForSeconds(delay);
            float wait = Time.time + 8f;   // let a crouch / stomp finish first
            while (g != null && Crawling.Contains(g) && Time.time < wait) yield return null;
            _pickupPending = false;
            if (g != null && !_dropping) RequestPickup(g);
        }

        private readonly List<Giantess> _lobbyGiantesses = new List<Giantess>();
        private float _nextScan;

        /// <summary>Lobby, nobody holds you: every character is touchable within arm's reach.</summary>
        private void MarkFreeRoam()
        {
            if (!_freeEnabled.Value) return;
            var setup = SetupManager.Instance;
            if (setup == null || !setup.isLobby) return;
            int frame = Time.frameCount;
            // Held / hugged / ... by someone right now? Then no free roam.
            foreach (var kv in Plugin_Active.PoseFrame) if (kv.Key != null && frame - kv.Value <= 3) return;
            if (Time.time >= _nextScan)
            {
                _nextScan = Time.time + 1f;
                _lobbyGiantesses.Clear();
                foreach (var lg in AllGiantesses()) if (lg != null && lg.aiLogic != null) _lobbyGiantesses.Add(lg);
            }
            foreach (var g in _lobbyGiantesses)
            {
                if (g == null) continue;
                Plugin_Active.Map[g] = frame;
                Plugin_Active.Poses[g] = Pose.Free;
                if (ClimbActive) EnableClimbing(g);
            }
        }

        private void JiggleButt(Giantess g, Camera cam, bool herLeft, float power = 1f, Vector3? push = null)
        {
            var outfit = g.variation?.currentOutfitVariation;
            if (outfit == null || _jiggleForce.Value <= 0f) return;
            var cloths = herLeft ? outfit.ButtPhysics_L : outfit.ButtPhysics_R;
            if (cloths == null) return;
            foreach (var c in cloths)
            {
                if (c == null || !c.isActiveAndEnabled) continue;
                Vector3 dir = push ?? (BreastPos(c) - cam.transform.position).normalized;
                c.AddForce(dir, _jiggleForce.Value * Mathf.Clamp(power, 1f, 10f) * PlayerSizeFactor());
            }
        }

        /// <summary>The game's own footwear state: only bare feet and socks can be tickled.</summary>
        private static bool WearsShoes(Giantess g)
        {
            try
            {
                var shoe = g.variation?.currentShoeVariation;
                if (shoe == null) return false;
                return shoe.shoeType != ShoeType.Bare && shoe.shoeType != ShoeType.Socks;
            }
            catch { return false; }
        }

        /// <summary>Footwear that leaves the top of her foot bare (heels, slippers, strapped sandals).</summary>
        private static bool OpenTopped(Giantess g)
        {
            try
            {
                var shoe = g.variation?.currentShoeVariation;
                if (shoe == null) return false;
                switch (shoe.shoeType)
                {
                    case ShoeType.HeelTall:
                    case ShoeType.NightHeels:
                    case ShoeType.Slippers:
                    case ShoeType.Geta:
                    case ShoeType.HeelGeta:
                    case ShoeType.Pokkuri:
                        return true;
                    default: return false;
                }
            }
            catch { return false; }
        }

        /// <summary>Akipo's foot-grab lines for what she wears on her feet (null = none for this footwear).</summary>
        private static Lines.Line[] FootwearLines(Giantess g, Lines.Set ls)
        {
            if (ls == null) return null;
            ShoeType t;
            try { var v = g.variation?.currentShoeVariation; if (v == null) return null; t = v.shoeType; } catch { return null; }
            Lines.Line[] Join(params Lines.Line[][] parts) { var l = new List<Lines.Line>(); foreach (var a in parts) if (a != null) l.AddRange(a); return l.Count > 0 ? l.ToArray() : null; }
            switch (t)
            {
                case ShoeType.Bare: return ls.FootBare;
                case ShoeType.Socks: return ls.FootSocks;
                case ShoeType.Slippers: return ls.FootSlippers;
                case ShoeType.HeelTall:
                case ShoeType.NightHeels: return Join(ls.FootHeels, ls.FootShoes);
                case ShoeType.HeelGeta: return Join(ls.FootHeels, ls.FootStrings, ls.FootShoes);
                case ShoeType.Geta:
                case ShoeType.Pokkuri: return Join(ls.FootStrings, ls.FootShoes);
                default: return ls.FootShoes;
            }
        }

        private static string ShoeName(Giantess g)
        {
            try { return g.variation?.currentShoeVariation?.shoeType.ToString() ?? "?"; } catch { return "?"; }
        }

        /// <summary>
        /// Anything covering the foot blocks the tickle, except her skin (body/leg meshes) and
        /// socks / stockings / tights.
        /// </summary>
        private bool _handsBare;

        /// <summary>
        /// Skin marks only show on bare skin: the hit must be on her body mesh (not stockings, socks,
        /// clothes), and a foot only counts when she is fully barefoot (socks may be painted on).
        /// With stockings the bare upper thigh above them still counts (it is the body mesh there).
        /// </summary>
        /// <summary>On the upper thigh, above where stockings end (the top ~third between knee and hip).</summary>
        private static bool OnThigh(Giantess g, Vector3 p, float above)
        {
            try
            {
                var a = g?.animator; if (a == null) return false;
                bool best = false; float bd = float.MaxValue;
                foreach (var (hip, knee) in new[] { (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg), (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg) })
                {
                    var h = a.GetBoneTransform(hip); var k = a.GetBoneTransform(knee); if (h == null || k == null) continue;
                    Vector3 ax = h.position - k.position; float t = Vector3.Dot(p - k.position, ax) / Mathf.Max(1e-8f, ax.sqrMagnitude);
                    float d = (p - (k.position + ax * Mathf.Clamp01(t))).sqrMagnitude;
                    if (d < bd) { bd = d; best = t > above + 0.02f; }
                }
                return best;
            }
            catch { return false; }
        }

        private static bool BareSkin(Giantess g, MeshPick.Hit h)
        {
            string n = (h.renderer ?? "").ToLowerInvariant();
            // Her leg meshes ("leg ...") are skin with the footwear painted on: socks/tabi/shoes cover the foot only,
            // stockings cover the leg up to a band on the thigh.
            if (n.StartsWith("leg"))
            {
                // what she wears on her legs (the game's skin variation: socks, tabi, stockings are painted on)
                SkinType sk = SkinType.Bare;
                try { var sv = g?.variation?.currentSkinVariation; if (sv != null) sk = sv.skinType; } catch { }
                if (h.part == BodyPart.Foot)
                {
                    if (sk != SkinType.Bare) return false;
                    try { var v = g?.variation?.currentShoeVariation; return v == null || v.shoeType == ShoeType.Bare; } catch { return true; }
                }
                switch (sk)
                {
                    case SkinType.LongTabi:
                    case SkinType.StripedSocks: return OnThigh(g, h.point, 0f);        // up to the knee
                    case SkinType.Stockings:
                    case SkinType.StockingsVariation: return OnThigh(g, h.point, 0.68f); // up to the band on her thigh
                    default: return true;                                               // bare legs, short socks
                }
            }
            string[] cover = { "hair", "sock", "stocking", "tight", "hose", "shoe", "boot", "heel", "geta", "slipper", "pokkuri", "skirt", "dress", "cloth", "outfit", "pant", "short", "shirt", "top", "bra", "swim", "uniform", "apron", "coat", "jacket" };
            foreach (var k in cover) if (n.Contains(k)) return false;
            if (h.part == BodyPart.Foot)
            {
                try { var v = g?.variation?.currentShoeVariation; if (v != null && v.shoeType != ShoeType.Bare) return false; } catch { }
            }
            return true;
        }

        private static bool IsFootwear(string mesh)
        {
            if (string.IsNullOrEmpty(mesh)) return false;
            string n = mesh.ToLowerInvariant();
            string[] open = { "leg", "feet", "foot", "body", "bare", "skin", "decal", "sock", "stocking", "tight", "pantyhose", "hose" };
            foreach (var k in open) if (n.Contains(k)) return false;
            return true;
        }

        /// <summary>What can be touched in each pose.</summary>
        private static bool Allowed(Pose pose, BodyPart part)
        {
            switch (pose)
            {
                case Pose.Free: return true;
                case Pose.Massage: return part == BodyPart.Foot || part == BodyPart.Leg;
                case Pose.Lap: return part == BodyPart.BreastLeft || part == BodyPart.BreastRight || part == BodyPart.Tummy || part == BodyPart.Leg;
                case Pose.Hug: return part == BodyPart.BreastLeft || part == BodyPart.BreastRight || part == BodyPart.Face || part == BodyPart.Eye || part == BodyPart.Mouth || part == BodyPart.Glasses || part == BodyPart.Head;
                default: return part != BodyPart.Tummy && part != BodyPart.Arm;   // Hold: face, headpat, breasts, soles
            }
        }

        /// <summary>Push the breast that was actually hit (her left/right) away from the player.</summary>
        /// <summary>
        /// The strongest power poke: 2x normally; with the game's Brawny class chosen it grows with the class level,
        /// up to 10x at its top level.
        /// </summary>
        /// <summary>The Brawny class's level as 0 (not chosen) .. 1 (top level); level 0 of the class counts as level 1.</summary>
        private static float BrawnyLevel()
        {
            try
            {
                if (SceneLoader.InstanceData?.GetLoadedPlayerClass is LevelPlayerClassBrawny brawny)
                    return Mathf.Max(1, Mathf.Clamp(brawny.GetLevel(), 0, LevelPlayerClass.MAX_CLASS_LEVEL)) / (float)LevelPlayerClass.MAX_CLASS_LEVEL;
            }
            catch { }
            return 0f;
        }

        private float MaxPowerJiggle()
        {
            try
            {
                if (SceneLoader.InstanceData?.GetLoadedPlayerClass is LevelPlayerClassBrawny brawny)
                {
                    int lvl = Mathf.Clamp(brawny.GetLevel(), 0, LevelPlayerClass.MAX_CLASS_LEVEL);
                    return 2f + 8f * Mathf.Max(1, lvl) / LevelPlayerClass.MAX_CLASS_LEVEL;
                }
            }
            catch { }
            return 2f;
        }

        /// <summary>Your size, moderately: tiny (a quarter) pushes about half as hard; normal size = 1.</summary>
        private static float ShrinkArmGrow()
        {
            try { var pl = PlayerDriver.LocalPlayer; return pl == null ? 1f : Mathf.Clamp(1f / Mathf.Max(0.05f, pl.playerScale.GetModifiedValue), 1f, 10f); }
            catch { return 1f; }
        }

        private static float PlayerSizeFactor()
        {
            try
            {
                var pl = PlayerDriver.LocalPlayer;
                if (pl == null) return 1f;
                return Mathf.Clamp(Mathf.Sqrt(Mathf.Max(0.01f, pl.playerScale.GetModifiedValue)), 0.2f, 1f);
            }
            catch { return 1f; }
        }

        /// <summary>Push direction of a poke: into the surface where you hit, with a bit of your own direction.</summary>
        private static Vector3 PokeDir(Camera cam, Vector3 point, Vector3 normal)
        {
            Vector3 from = cam != null ? (point - cam.transform.position).normalized : -normal;
            Vector3 into = normal.sqrMagnitude > 0.5f ? -normal.normalized : from;
            return (into * 0.65f + from * 0.35f).normalized;
        }

        private Vector2 _chargeDrag;      // recent mouse movement while winding up (screen units)
        private Vector3 _chargeMouse;

        private Giantess _chargeG;
        private bool _chargeLeft, _chargeButt;
        private Vector3 _chargePush;
        private float _chargeStart;

        /// <summary>Chest: released after holding = a poke with 1x..2x the jiggle (full power after ~1.5 s).</summary>
        private bool _pressed;

        // ---- kneading (hug test): both hands slowly press in and let go, left and right in turn, like a cat
        private Giantess _kneadG;
        private float _kneadW, _kneadT;
        private Transform _kneadL, _kneadR;
        private Vector3 _kneadL0, _kneadR0;
        private bool _kneadApplied;

        private float _kneadW2, _kneadHeld, _kneadFaceAt;
        private bool _kneadUsed, _kneadWasOn;

        /// <summary>Let go: her face lingers, then eases into her happy headpat face before she settles.</summary>
        private IEnumerator AfterKnead(Giantess g)
        {
            if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
            m.showing = true; m.clearAt = Time.time + 10f;
            yield return new WaitForSeconds(4f);
            if (g == null || _kneadW > 0f || _kneadW2 > 0f) yield break;   // kneading again
            try { g.expressionManager.eyeOverride.SetEvent("happy eyes"); g.expressionManager.mouthOverride.SetEvent("happy mouth"); } catch { }
            m.showing = true; m.clearAt = Time.time + _reactionSeconds.Value * 2f;
        }   // her left breast: the right mouse button

        private void UpdateKnead()
        {
            bool on = _pressed && _chargeG != null && Input.GetMouseButton(0);
            // Right button held in a hug: her other breast.
            bool on2 = false;
            if (Input.GetMouseButton(1))
                foreach (var kv in Plugin_Active.Poses)
                    if (kv.Key != null && kv.Value == Pose.Hug) { on2 = true; _kneadG = kv.Key; break; }
            _kneadW = Mathf.MoveTowards(_kneadW, on ? 1f : 0f, Time.deltaTime * (on ? 1.5f : 2f));
            _kneadW2 = Mathf.MoveTowards(_kneadW2, on2 ? 1f : 0f, Time.deltaTime * (on2 ? 1.5f : 2f));
            // Like a poke: the view goes to her chest and stays there while you knead.
            if ((on || on2) && _kneadG != null) { StartPeek(_kneadG); _peekLeft = on2; _swayMid = on && on2; }   // both hands: the view settles in the middle
            // Her face: embarrassed at first… she gets used to it and enjoys it.
            if ((on || on2) && _kneadG != null)
            {
                _kneadHeld += Time.deltaTime;
                bool used = _kneadHeld > 6f;
                if (used != _kneadUsed || Time.time > _kneadFaceAt)
                {
                    _kneadUsed = used; _kneadFaceAt = Time.time + 1f;
                    try
                    {
                        var em = _kneadG.expressionManager;
                        em.eyeOverride.SetEvent(used ? "happy eyes" : "embarrased eyes");      // used to it: eyes closed in a smile (as when patted)…
                        em.mouthOverride.SetEvent(used ? "smile mouth" : "embarrased mouth");  // …and a closed smile
                        if (!_moods.TryGetValue(_kneadG, out var km)) _moods[_kneadG] = km = new Mood();
                        km.showing = true; km.clearAt = Time.time + _reactionSeconds.Value * 1.5f;
                    }
                    catch { }
                }
            }
            // (once she got used to it, she stays used to it)
            else if (_kneadWasOn && _kneadG != null) StartCoroutine(AfterKnead(_kneadG));
            _kneadWasOn = (on || on2) && _kneadG != null;
            if (_kneadW > 0f || _kneadW2 > 0f) _kneadT += Time.deltaTime;
            else { _kneadG = null; _kneadT = 0f; }
            UpdateSwell(on && on2);
        }

        // Mommy, in her hug: kneaded long enough with both hands, her breasts swell a little – and slowly settle back.
        private Giantess _swellG;
        private static float _swell;   // kept across scenes
        private float _swellHeld;
        private Transform _swellL, _swellR;
        private Vector3 _swellL0, _swellR0;
        private bool _swellApplied;

        // How much her breasts may swell, by her affection level: hugs come at 4 (none yet), then 4%, 8%, 12% at the top (7).
        private static float SwellMax()
        {
            int lvl = 0;
            try { lvl = SettingsPref.GetAffectionLevelPref(CharacterLevelType.Akipo); } catch { }
            return Mathf.Clamp(lvl - 4, 0, 3) * 0.04f;
        }
        private static bool _swellInMission;
        private SetupManager _swellSearchedIn;

        private void UpdateSwell(bool both)
        {
            // It stays (also into a mission) until the mission is over: back in the lobby from a mission, she is herself again.
            var setup = SetupManager.Instance;
            if (setup != null && !SceneLoader.InSceneTransition)
            {
                if (!setup.isLobby) _swellInMission = true;
                else if (_swellInMission) { _swellInMission = false; _swell = 0f; _swellHeld = 0f; _swellG = null; }
            }
            bool mommy = both && _kneadG != null && IsAkipo(_kneadG) && SettingsPref.GetAffectionTitlePref(CharacterType.Akipo) == SettingsPref.AffectionTitle.Mommy
                         && Plugin_Active.Poses.TryGetValue(_kneadG, out Pose sp) && sp == Pose.Hug;
            if (mommy)
            {
                _swellG = _kneadG;
                _swellHeld += Time.deltaTime;
                if (_swellHeld > 8f) _swell = Mathf.MoveTowards(_swell, 1f, Time.deltaTime / 25f);   // after a while of it, over ~25 s
            }
            else _swellHeld = Mathf.Max(0f, _swellHeld - Time.deltaTime * 2f);
            // a new scene: find her again
            // (once per scene: she is in a mission only if she came along from the start)
            if (_swell > 0f && _swellG == null && setup != null && !SceneLoader.InSceneTransition && _swellSearchedIn != setup && PlayerDriver.LocalPlayer != null)
            {
                _swellSearchedIn = setup;
                _swellG = AllGiantesses().FirstOrDefault(x => x != null && IsAkipo(x));
            }
        }

        private void ApplySwell()
        {
            _swellApplied = false;
            if (_swell <= 0f || _swellG == null) return;
            try
            {
                var o = _swellG.variation?.currentOutfitVariation; if (o == null) return;
                _swellL = BreastRoot(o.Breast_L); _swellR = BreastRoot(o.Breast_R);
                if (_swellL == null || _swellR == null) return;
                float k = 1f + SwellMax() * Mathf.SmoothStep(0f, 1f, _swell);
                _swellL0 = _swellL.localScale; _swellR0 = _swellR.localScale;
                _swellL.localScale = _swellL0 * k; _swellR.localScale = _swellR0 * k;
                _swellApplied = true;
            }
            catch { }
        }

        private static Transform BreastRoot(MagicaCloth2.MagicaCloth c)
        {
            var bones = c?.SerializeData?.rootBones;
            if (bones != null) foreach (var b in bones) if (b != null) return b;
            return null;
        }

        /// <summary>Just before the frame is drawn: push the breasts in (put back right after drawing, the physics never sees it).</summary>
        private void ApplyKnead()
        {
            RestoreKnead();   // last frame's push/swell not put back (main camera didn't render): undo it first, never pile up
            if ((_kneadW <= 0f && _kneadW2 <= 0f) || _kneadG == null) return;
            var cam = Camera.main; if (cam == null) return;
            try
            {
                var o = _kneadG.variation?.currentOutfitVariation; if (o == null) return;
                _kneadL = BreastRoot(o.Breast_L); _kneadR = BreastRoot(o.Breast_R);
                if (_kneadL == null || _kneadR == null) return;
                float depth = Vector3.Distance(_kneadL.position, _kneadR.position) * 0.18f;
                float w = Mathf.SmoothStep(0f, 1f, _kneadW), w2 = Mathf.SmoothStep(0f, 1f, _kneadW2);
                // ~0.8 kneads a second, the hands in turn; each press eases in and out
                float ph = _kneadT * Mathf.PI * 2f * 0.8f;
                float kL, kR = 0.35f + 0.65f * (0.5f + 0.5f * Mathf.Sin(ph));
                Vector3 inDir = cam.transform.forward;
                _kneadL0 = _kneadL.position; _kneadR0 = _kneadR.position;
                kL = 0.35f + 0.65f * (0.5f + 0.5f * Mathf.Sin(ph + Mathf.PI));   // the other hand, in turn
                _kneadL.position = _kneadL0 + inDir * depth * kL * w2;          // left button: her right breast, right button: her left
                _kneadR.position = _kneadR0 + inDir * depth * kR * w;
                _kneadApplied = true;
            }
            catch { }
        }

        private void RestoreKnead()
        {
            if (_swellApplied) { _swellApplied = false; try { if (_swellL != null) _swellL.localScale = _swellL0; if (_swellR != null) _swellR.localScale = _swellR0; } catch { } }
            if (!_kneadApplied) return;
            _kneadApplied = false;
            try { if (_kneadL != null) _kneadL.position = _kneadL0; if (_kneadR != null) _kneadR.position = _kneadR0; } catch { }
        }

        private bool _chargeBody, _releaseBody;
        private float _chargeTravel, _chargeTravelFor = -1f, _chargeNextHeart;

        private void UpdateChargePoke()
        {
            if (_chargeG == null) return;
            bool twoH = _boxing;
            if (twoH && BothHeld) _massageSeen = true;
            if (twoH ? AnyHeld : Input.GetMouseButton(0))
            {
                // The swing: recent mouse movement (decays, so only the last moment before release counts).
                Vector2 d = Cursor.lockState == CursorLockMode.Locked
                    ? new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 10f
                    : (Vector2)(Input.mousePosition - _chargeMouse);
                _chargeMouse = Input.mousePosition;
                _chargeDrag = _chargeDrag * Mathf.Exp(-Time.deltaTime * 6f) + d;
                if (_chargeTravelFor != _chargeStart) { _chargeTravelFor = _chargeStart; _chargeTravel = 0f; _chargeNextHeart = 90f; }
                if (HandsShown) _chargeTravel += d.magnitude + (_handsCircle ? 250f * Time.deltaTime : 0f);   // circling counts as stroking too
                // Stroking her (your hands on her butt / tummy / back): she enjoys it now and then.
                bool chestRub = !_chargeBody && !_chargeButt && Plugin_Active.Poses.TryGetValue(_chargeG, out Pose crp) && crp == Pose.Free;
                if ((_chargeBody || _chargeButt || chestRub) && _chargeTravel >= _chargeNextHeart)
                {
                    _chargeNextHeart = _chargeTravel + 320f;
                    BodyEnjoy(_chargeG, _chargeButt || (_handsHaveTarget && IsButtArea(_chargeG, _handsTarget)), chestRub);
                }
                // Test (hug only): holding on her chest presses both breasts with both hands.
                if (!_chargeButt && Plugin_Active.Poses.TryGetValue(_chargeG, out Pose hp) && hp == Pose.Hug && Time.time - _chargeStart > 0.3f)
                {
                    _pressed = true; _kneadG = _chargeG;   // kneading, see Knead()
                }
                return;
            }
            if (_pressed) { _pressed = false; _chargeG = null; return; }   // a press, not a poke
            if (_chargeBody && FreeTwoHanded(_chargeG)) { _chargeG = null; _massageSeen = false; return; }   // tummy / back / arms: a massage only, no poke
            if ((_chargeTravelFor == _chargeStart && _chargeTravel > 40f) || _massageSeen) { _chargeG = null; _chargeTravel = 0f; _massageSeen = false; return; }   // stroked her: no poke on letting go
            var g = _chargeG; _chargeG = null;
            _impactHitOk = false; _impactPoint = Vector3.zero; _releaseBody = false;
            // Aim at release: what is under your hand now (any character's chest or butt) is what you hit.
            var cam = Camera.main;
            if (cam != null)
            {
                Vector2 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
                Ray ray = ViewRay(cam, mouse);
                Giantess hitG = null; MeshPick.Hit hit = default; hit.distance = float.MaxValue;
                foreach (var a in Active.Keys)
                    if (a != null && MeshPick.Pick(a, ray, out var h) && h.distance < hit.distance) { hitG = a; hit = h; }
                bool chestHit = hit.part == BodyPart.BreastLeft || hit.part == BodyPart.BreastRight;
                bool buttHit = hit.part == BodyPart.ButtLeft || hit.part == BodyPart.ButtRight;
                if (hit.part == BodyPart.Tummy && hitG != null && Plugin_Active.Poses.TryGetValue(hitG, out Pose rp) && rp == Pose.Free && IsButtArea(hitG, hit.point)) { buttHit = true; hit.part = BodyPart.ButtLeft; }   // her lower back seen from behind: that's her butt
                bool bodyHit = _chargeBody && (hit.part == BodyPart.Tummy || hit.part == BodyPart.Arm); _releaseBody = bodyHit && !chestHit && !buttHit;
                if (hitG == null || (!chestHit && !buttHit && !bodyHit)) { if (_debug.Value) Log.LogInfo("[Poke] power poke missed"); return; }
                g = hitG; _chargeButt = buttHit;
                _impactHitOk = buttHit ? IsAkipo(g) : BareSkin(g, hit);   // butt: Akipo only
                if (_debug.Value) Log.LogInfo($"[Mark] impact on {hit.renderer} bare={_impactHitOk}");
                _impactPoint = hit.point; _impactNormal = hit.normal;
                _chargeLeft = hit.part == BodyPart.BreastLeft || hit.part == BodyPart.ButtLeft;
                _chargePush = PokeDir(cam, hit.point, hit.normal);
                // A swing of the mouse before release: the slap follows it.
                if (_chargeDrag.magnitude > 25f)
                {
                    Vector3 swing = (cam.transform.right * _chargeDrag.x + cam.transform.up * _chargeDrag.y).normalized;
                    _chargePush = (swing * 0.7f + _chargePush * 0.3f).normalized;
                }
            }
            float charge = Mathf.Clamp01((Time.time - _chargeStart) / 5f);   // full power after 5 s, a smooth ramp
            if (_impactPoint != Vector3.zero) StartJab(_impactPoint, _impactNormal, true, _clickRight, g, palm: charge >= 0.15f);   // a fist (left / right, like boxing); wound up: an open-handed slap
            float power = 1f + charge;            // annoyance: up to 2x
            float jiggle = 1f + (MaxPowerJiggle() - 1f) * charge;   // jiggle: up to 2x, with the Brawny class up to 10x
            IconPoke();
            if (_releaseBody)
            {
                // her tummy / back: a poke (a slap when wound up), no jiggle
                if (_impactHitOk) ImpactMark(g, _impactPoint, _impactNormal, charge >= 0.15f ? charge : 0f, false, charge >= 0.15f ? 1f : 0.7f, charge >= 0.15f);
                Poke(g, false, power: power);
                if (charge >= 0.15f) PlayTouch(SlapKey, _slapSound.Value);
                return;
            }
            if (_impactHitOk) { if (charge >= 0.15f) ImpactMark(g, _impactPoint, _impactNormal, charge, _chargeButt); else ImpactMark(g, _impactPoint, _impactNormal, 0f, _chargeButt, 0.7f, false); }   // a light poke: a faint, small mark
            if (_chargeButt)
            {
                Poke(g, true, butt: true, power: power);
                JiggleButt(g, Camera.main, _chargeLeft, jiggle, _chargePush);
                if (charge >= 0.15f) PlayTouch(SlapKey, _slapSound.Value);   // wound up: a slap
            }
            else
            {
                Poke(g, true, power: power);
                JiggleBreast(g, Camera.main, _chargeLeft, jiggle, _chargePush);
            }
            if (_debug.Value) Log.LogInfo($"[Poke] power: jiggle {jiggle:F1}x (max {MaxPowerJiggle():F1}x), annoyance {power:F2}x");
        }

        private void JiggleBreast(Giantess g, Camera cam, bool herLeft, float power = 1f, Vector3? push = null)
        {
            var outfit = g.variation?.currentOutfitVariation;
            if (outfit == null || _jiggleForce.Value <= 0f) return;
            var cloth = herLeft ? outfit.Breast_L : outfit.Breast_R;
            if (cloth == null || !cloth.isActiveAndEnabled) return;
            Vector3 dir = push ?? (BreastPos(cloth) - cam.transform.position).normalized;
            cloth.AddForce(dir, _jiggleForce.Value * Mathf.Clamp(power, 1f, 10f) * PlayerSizeFactor());
        }

        private void LogDiagnostics()
        {
            var tab = LevelSelectTabGiantess.Instance;
            foreach (var ai in FindObjectsOfType<GiantessAI>())
            {
                var beh = ai.currentBehaviour;
                object st = beh?.GetType().GetField("state")?.GetValue(beh);
                var ch = ai.giantess?.dialogue?.character ?? CharacterType.None;
                bool sel = tab != null && tab.IsRecentCharacterSelected(ch);
                Log.LogInfo($"[Diag] {ch}: behaviour={beh?.GetType().Name ?? "none"} state={st} tabSelected={sel} active={(ai.giantess != null && Active.ContainsKey(ai.giantess))}");
            }
            if (tab == null) Log.LogInfo("[Diag] LevelSelectTabGiantess.Instance == null");
        }

        /// <summary>World position of the breast: the cloth's first root bone (the component itself sits at the outfit root).</summary>
        private static Vector3 BreastPos(MagicaCloth2.MagicaCloth c)
        {
            if (c == null) return Vector3.zero;
            var bones = c.SerializeData?.rootBones;
            if (bones != null)
                foreach (var b in bones)
                    if (b != null) return b.position;
            return c.transform.position;
        }



        private bool _legIsThigh, _legInStockings;

        /// <summary>The foot-grab lines come from the game's climbing scene: only while you climb her.</summary>
        // The giantesses in this scene: looked up once when it is loaded (lobby or mission), not again and again.
        private static Giantess[] _allG = new Giantess[0];
        private static SetupManager _allGIn;
        private static float _allGRetryAt;

        internal static Giantess[] AllGiantesses()
        {
            var setup = SetupManager.Instance;
            bool stale = setup != _allGIn || System.Array.Exists(_allG, x => x == null);
            if (!stale && _allG.Length == 0 && Time.time >= _allGRetryAt) stale = true;   // not spawned yet when we looked: look again now and then
            if (stale && !SceneLoader.InSceneTransition)
            {
                _allGIn = setup;
                _allG = FindObjectsOfType<Giantess>();
                _allGRetryAt = Time.time + 2f;
            }
            return _allG;
        }

        private static bool IsClimbing() { var pl = PlayerDriver.LocalPlayer; return pl != null && pl.footGrabbed; }

        /// <summary>Climbing lines now and then only (they get repetitive): while climbing, with this chance.</summary>
        private static bool ClimbLineNow() => IsClimbing() && UnityEngine.Random.value < 0.3f;

        private Lines.Line[] LegLines(Lines.Set ls)
        {
            var l = new List<Lines.Line>(_legIsThigh ? ls.Thigh : ls.Shin);
            var extra = !ClimbLineNow() ? null : _legInStockings ? ls.LegStockings : ls.LegBare;
            if (extra != null) l.AddRange(extra);
            return l.ToArray();
        }

        // ---- after a poke in the eye: once her pained face is over and her eyes are open again, the poked eye
        // squints a little for a moment and blinks more often, settling back to normal over ~20 s
        private sealed class Sore { public float pokedAt, since = -1f, nextBlink, lastSet = -1f; public bool right; public float strength; }
        private readonly Dictionary<Giantess, Sore> _sore = new Dictionary<Giantess, Sore>();
        private const float SoreFor = 12f;
        private bool _shapesDumped;

        private void Squint(Giantess g, Vector3 p, float power)
        {
            var head = g?.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head == null) return;
            bool right = Vector3.Dot(p - head.position, g.transform.right) > 0f;   // her right eye
            if (_debug.Value && !_shapesDumped)
            {
                // the full list of her face shapes (the log line cuts it short): is there a one-eyed pain shape?
                _shapesDumped = true;
                try
                {
                    var sb = new System.Text.StringBuilder();
                    foreach (var r in g.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        var mm = r.sharedMesh; if (mm == null || mm.blendShapeCount == 0) continue;
                        sb.AppendLine("== " + r.name);
                        for (int i = 0; i < mm.blendShapeCount; i++) sb.AppendLine(mm.GetBlendShapeName(i));
                    }
                    System.IO.File.WriteAllText(System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "LFPoke_shapes.txt"), sb.ToString());
                    Log.LogInfo("[Eye] face shapes written to LFPoke_shapes.txt");
                }
                catch (Exception e) { Log.LogWarning("[Eye] shapes dump: " + e.Message); }
            }
            if (_sore.TryGetValue(g, out var old)) w0Reset(g, old);   // a new poke: the old one's lid weight off first
            _sore[g] = new Sore { pokedAt = Time.time, right = right, strength = Mathf.Clamp01(0.6f + 0.4f * (power - 1f)) };
        }

        /// <summary>A poked eye hurts for a while: after the pained face she stays cross (no smiling) for ~10 s, patience or not.</summary>
        private IEnumerator SoreEyeFace(Giantess g)
        {
            // After the pained face: really cross (darkened), softening step by step – cross, then sulky while the
            // poked eye still blinks – and only then her usual face. A new poke takes over.
            float pokedAt = Time.time;
            yield return null;
            if (_moods.TryGetValue(g, out var m0)) m0.clearAt = Mathf.Max(m0.clearAt, Time.time + 3f);
            yield return new WaitForSeconds(3f);   // her pained face
            var steps = new (string eye, string mouth, float hold)[]
            {
                ("mad eyes", "mad mouth", 12f),       // darkened, angry
                ("frown eyes", "frown mouth", 10f),   // still cross
                ("frown eyes", "frown mouth", SoreFor),   // still cross while the sore eye blinks
            };
            for (int k = 0; k < steps.Length; k++)
            {
                if (k == steps.Length - 1 && _sore.TryGetValue(g, out var q) && q.since < 0f) { q.since = Time.time; q.nextBlink = Time.time + 1f; }
                float until = Time.time + steps[k].hold;
                // held for the whole step: whatever else sets her face meanwhile, this one comes back (until a new poke)
                while (Time.time < until)
                {
                    if (g == null || !_moods.TryGetValue(g, out var m) || m.lastPoke > pokedAt + 0.01f) yield break;
                    if (_strokeG == g && _strokeMoved) { if (_sore.TryGetValue(g, out var sq)) { w0Reset(g, sq); _sore.Remove(g); } yield break; }   // you pet her: that soothes it, her own face takes over
                    try
                    {
                        g.expressionManager.eyeOverride.SetEvent(steps[k].eye);
                        g.expressionManager.mouthOverride.SetEvent(steps[k].mouth);
                        m.showing = true; m.clearAt = Mathf.Max(m.clearAt, until + 0.5f);
                    }
                    catch { }
                    yield return new WaitForSeconds(0.5f);
                }
            }
        }

        private readonly Dictionary<Giantess, float> _blinkAt = new Dictionary<Giantess, float>();

        /// <summary>A knock on her glasses: she just blinks (whoever wears them).</summary>
        private void GlassesTapped(Giantess g)
        {
            if (g == null) return;
            MarkBusy(g); _blinkAt[g] = Time.time;
        }

        /// <summary>Done: take our last weight off the eye (if nothing else has set it since).</summary>
        // Her eye blendshapes, looked up once per character: only the meshes that have them (her face), by index.
        private sealed class EyeShapes { public SkinnedMeshRenderer r; public int both = -1, left = -1, right = -1; public int[] busy; public float[] busyAt; }
        internal static void ForgetOutfit() { _eyeShapes.Clear(); MeshPick.ForgetOutfit(); Dent3D.Release(); Dent3D.ForgetDead(); }
        private static readonly Dictionary<Giantess, List<EyeShapes>> _eyeShapes = new Dictionary<Giantess, List<EyeShapes>>();

        private static List<EyeShapes> EyesOf(Giantess g)
        {
            if (_eyeShapes.TryGetValue(g, out var list) && list.All(e => e.r != null)) return list;
            list = new List<EyeShapes>();
            foreach (var r in g.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = r.sharedMesh; if (mesh == null || mesh.blendShapeCount == 0) continue;
                var e = new EyeShapes { r = r }; var busy = new List<int>(); var busyAt = new List<float>();
                for (int i = 0; i < mesh.blendShapeCount; i++)
                {
                    string n = mesh.GetBlendShapeName(i).ToLowerInvariant();
                    if (n == "blinking both eyes") e.both = i;
                    if (n == "blinking left eyes") e.left = i;
                    else if (n == "blinking right eyes") e.right = i;
                    // her own blink, or her eyes closed (a petting smile…): no extra blinks then
                    if (n.Contains("blink") || (n.StartsWith("eyes") && (n.Contains("happy") || n.Contains("clos") || n.Contains("sleep") || n.Contains("laugh") || n.Contains("smile") || n.Contains("relax"))))
                    {
                        busy.Add(i);
                        busyAt.Add(n.Contains("sleep") ? 60f : 8f);   // sleepy: Blue's resting look is a bit of it – only dozing off (far shut) counts
                    }
                }
                if (e.both < 0 && e.left < 0 && e.right < 0) continue;   // not her face
                e.busy = busy.ToArray(); e.busyAt = busyAt.ToArray();
                list.Add(e);
            }
            _eyeShapes[g] = list;
            return list;
        }

        private static void w0Reset(Giantess g, Sore q)
        {
            if (q.lastSet < 0f || g == null) return;
            foreach (var e in EyesOf(g))
            {
                int i = q.right ? e.right : e.left;
                if (i >= 0 && Mathf.Abs(e.r.GetBlendShapeWeight(i) - q.lastSet) < 0.01f) e.r.SetBlendShapeWeight(i, 0f);
            }
        }

        private void ApplySquint()
        {
            // a single blink of both eyes (~0.25 s)
            if (_blinkAt.Count > 0)
                foreach (var g in _blinkAt.Keys.ToList())
                {
                    if (g == null) { _blinkAt.Remove(g); continue; }
                    float a = Time.time - _blinkAt[g];
                    bool end = a > 0.25f;
                    float bw = end ? 0f : a < 0.08f ? a / 0.08f : 1f - (a - 0.08f) / 0.17f;
                    foreach (var e in EyesOf(g))
                        if (e.both >= 0) e.r.SetBlendShapeWeight(e.both, Mathf.Clamp01(bw) * 100f);   // (written outright: open again at the end)
                    if (end) _blinkAt.Remove(g);
                }
            if (_sore.Count == 0) return;
            foreach (var g in _sore.Keys.ToList())
            {
                var q = _sore[g];
                if (g == null || Time.time - q.pokedAt > 90f) { w0Reset(g, q); _sore.Remove(g); continue; }
                // after her pained face (~3 s, both eyes): the poked eye stays pained/half shut for ~4 s,
                // then a little narrowed with extra blinks, back to normal ~10 s later
                // only once her pained / cross face is over (those are their own eye layer: the lids would clip through)
                if (q.since < 0f) continue;   // SoreEyeFace starts it, in the last, softest step of her face
                float age = Time.time - q.since;
                if (age > SoreFor) { w0Reset(g, q); _sore.Remove(g); continue; }
                float settle = 1f - Mathf.Clamp01(age / SoreFor);
                float w = 0.4f * q.strength * (1f - Mathf.SmoothStep(0f, 1f, age / 4f));   // narrowed, opening over ~4 s
                // …and blinks of that eye: often at first, then less and less
                if (Time.time >= q.nextBlink) q.nextBlink = Time.time + Mathf.Lerp(3f, 1f, settle) * UnityEngine.Random.Range(0.8f, 1.2f);
                float blinkLeft = q.nextBlink - Time.time;
                if (blinkLeft < 0.14f) w = Mathf.Max(w, (1f - blinkLeft / 0.14f) * q.strength);   // closing into the blink
                bool twin = g.dialogue != null && g.dialogue.character != CharacterType.Akipo;
                w *= twin ? 0.75f : 1f;   // the twins' lids close further: gentler
                foreach (var e in EyesOf(g))
                {
                    var r = e.r;
                    int target = q.right ? e.right : e.left;
                    if (target < 0) continue;
                    bool ours = q.lastSet >= 0f && Mathf.Abs(r.GetBlendShapeWeight(target) - q.lastSet) < 0.01f;   // our own value from last frame
                    bool busy = false;
                    for (int bi = 0; bi < e.busy.Length; bi++) { int i = e.busy[bi]; if ((i != target || !ours) && r.GetBlendShapeWeight(i) > e.busyAt[bi]) { busy = true; break; } }
                    // while her own blinks and eye expressions play, leave her eyes alone (both at once would clip)
                    if (busy) { if (ours) r.SetBlendShapeWeight(target, 0f); q.lastSet = -1f; continue; }
                    float set = Mathf.Max(ours ? 0f : r.GetBlendShapeWeight(target), w * 100f);
                    r.SetBlendShapeWeight(target, set);
                    q.lastSet = set;
                }
            }
        }

        private void Poke(Giantess g, bool chest, bool butt = false, bool leg = false, bool pokeEye = false, bool pokeMouth = false, float power = 1f, bool quiet = false, bool glasses = false)
        {
            MarkBusy(g);   // any touch: her idle fidget waits
            WakeUp(g);
            if (chest && !butt) StartPeek(g);
            if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
            var ch = g.dialogue != null ? g.dialogue.character : CharacterType.None;
            m.affection = AffectionOf(ch);
            var pers = Personality.For(ch, m.affection);
            m.lastPoke = Time.time;
            if (pokeEye) { StartCoroutine(SoreEyeFace(g)); Squint(g, _strokeHitPoint != Vector3.zero ? _strokeHitPoint : _tapPoint, power); }

            // Red, when fond of you: chest pokes please her instead of annoying her.
            if (chest && !butt && pers.likesChestWhenFond && m.affection >= _fondAt.Value)
            {
                if (Time.time - m.likedAt > 12f) m.likedPokes = 0;   // she forgets after a quiet while
                m.likedAt = Time.time;
                if (++m.likedPokes <= 3) { ChestLiked(g, m); return; }
                // past that: the normal chest annoyance takes over
            }

            float gain = (pokeEye ? pers.facePerPoke * 7.5f : pokeMouth ? pers.facePerPoke * 1.2f : butt ? pers.buttGain : chest ? pers.chestPerPoke * (_chestAnnoyance.Value / 2f) : pers.facePerPoke) / (1f + _affPatience.Value * PatienceAffection(g.dialogue != null ? g.dialogue.character : CharacterType.None, m.affection))
                         * (ShrunkNow ? 2f : 1f);   // tiny pokes are hard to notice: they add up faster
            bool motherChest = chest && !butt && IsAkipo(g) && SettingsPref.GetAffectionTitlePref(CharacterType.Akipo) == SettingsPref.AffectionTitle.Mommy;
            if (motherChest && !(Plugin_Active.Poses.TryGetValue(g, out Pose mp) && mp == Pose.Hug))
            {
                // her child: it only makes her blush – for a few pokes; then even a mother has had enough (in a hug: no limit)
                if (Time.time - m.likedAt > 12f) m.likedPokes = 0;
                m.likedAt = Time.time;
                motherChest = ++m.likedPokes <= 3;
            }
            if (motherChest) gain = 0f;
            gain *= Mathf.Clamp(power, 1f, 2f);   // a powered-up chest poke annoys her more
            m.annoyance = Mathf.Min(m.annoyance + gain, _levelAt[_levelAt.Length - 1] + 3f);
            int lvl = LevelOf(m.annoyance);
            if (butt) lvl = pers.buttLevels[lvl];
            else if (chest) lvl = pers.chestLevels[lvl];
            else lvl = pers.faceLevels[lvl];
            if (pokeEye) lvl = Mathf.Max(lvl, 2);                       // a poke in the eye is never funny
            var (eye, mouth) = Reactions[lvl];
            if (pokeEye) (eye, mouth) = ("hurt eyes", "hurt mouth");   // always the pain first (even when already angry: the mad face follows)
            if (pokeMouth && lvl < 4) (eye, mouth) = ("smug eyes", "smug mouth");           // a mouth poke is only ever teasing
            if (butt && lvl == 1) (eye, mouth) = ("shock eyes", "shy mouth");
            if (butt && lvl == 2 && pers.buttFlirty) (eye, mouth) = ("smug eyes", "smug mouth");
            if (chest && !butt && lvl == 1 && pers.chestFace1.HasValue) (eye, mouth) = pers.chestFace1.Value;
            if (motherChest && lvl < 4) (eye, mouth) = ("embarrased eyes", "embarrased mouth");
            if (chest && !butt && lvl == 2 && pers.chestFace2.HasValue) (eye, mouth) = pers.chestFace2.Value;

            var em = g.expressionManager;
            em.eyeOverride.SetEvent(eye);
            em.mouthOverride.SetEvent(mouth);
            m.showing = true;
            m.clearAt = Time.time + _reactionSeconds.Value * (1f + lvl * 0.25f);

            PlaySound(lvl);
            if (chest && !HasClips(BoobKey) && !_cauldronLookedUp) { _cauldronLookedUp = true; FindCauldronClip(); }
            if (quiet) { }   // a massage: no bloop
            else if (chest && (HasClips(BoobKey) || !string.Equals(_boobSound.Value?.Trim(), "Cauldron", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(_boobSound.Value)))
            {
                PlayTouch(BoobKey, _boobSound.Value);
            }
            else if (leg)
                PlayTouch(FootKey, _footSound.Value);
            else
                PlayTouch(TouchKey, _pokeSound.Value);
            m.madPokes = lvl >= 4 ? m.madPokes + 1 : 0;
            if (_dropEnabled.Value && !_dropping && m.madPokes >= _dropAfter.Value)
            {
                m.madPokes = 0;
                StartCoroutine(DropPlayer(g));
                Log.LogInfo($"[Poke] {g.dialogue?.character} -> drop");
                return;
            }
            bool changed = !_lastLevel.TryGetValue(g, out int prev) || prev != lvl;
            _lastLevel[g] = lvl;
            var ls = Lines.For(g.dialogue != null ? g.dialogue.character : CharacterType.None);
            Lines.Line[] set = ls == null ? null
                : (leg && lvl < 3 && (_legIsThigh ? ls.Thigh : ls.Shin) != null) ? LegLines(ls)
                : (pokeEye && ls.Eye != null) ? ls.Eye
                : (pokeMouth && lvl < 4 && ls.Mouth != null) ? ls.Mouth
                : (butt && lvl < 4 && ls.Butt != null && (!pers.buttFlirty || lvl == 2)) ? ls.Butt
                : (chest && !butt) ? (ls.Chest.TryGetValue(lvl, out var cs) ? cs : null) : ls.Face[lvl];
            // In Akipo's hug, a chest poke gets the words of the role you chose for her.
            if (chest && !butt && lvl < 3 && IsAkipo(g) && Plugin_Active.Poses.TryGetValue(g, out Pose hp) && hp == Pose.Hug && UnityEngine.Random.value < 0.6f)
            {
                var hugSet = HugChestLines(SettingsPref.GetAffectionTitlePref(CharacterType.Akipo));
                if (hugSet != null) set = hugSet;
            }
            Say(g, set, changed);
            if ((chest && !butt) || lvl >= 3) RaceHeart(g, lvl >= 3);
            Log.LogInfo($"[Poke] {g.dialogue?.character} {(pokeEye ? "eye" : pokeMouth ? "mouth" : butt ? "butt" : chest ? "chest" : "face")} affection={m.affection:F2} annoyance={m.annoyance:F1} level={lvl} ({eye}/{mouth})");
        }

        private static readonly Lines.Line[] AkipoWorried = {
            RL("AKIPO_DIALOGUE_IDLE_EXPLOSION_1", DialogueExpression.Sad), RL("AKIPO_DIALOGUE_GROW_END_40_1", DialogueExpression.Sad) };

        /// <summary>Her hug's own lines for the role you chose (maiden, mother, caretaker, goddess).</summary>
        private static Lines.Line[] HugChestLines(SettingsPref.AffectionTitle title)
        {
            switch (title)
            {
                case SettingsPref.AffectionTitle.Mommy: return new[] {
                    RL("AKIPO_DIALOGUE_EVENT_HUG_HEARTBEAT_MOTHER_2", DialogueExpression.Smile), RL("AKIPO_DIALOGUE_EVENT_HUG_HEARTBEAT_MOTHER_3", DialogueExpression.Embarrased),
                    RL("AKIPO_DIALOGUE_EVENT_HUG_INTRO_MOTHER_2", DialogueExpression.Embarrased) };
                case SettingsPref.AffectionTitle.Caretaker: return new[] {
                    RL("AKIPO_DIALOGUE_EVENT_HUG_INTRO_CARETAKER_2", DialogueExpression.Embarrased), RL("AKIPO_DIALOGUE_EVENT_HUG_INTRO_CARETAKER_3", DialogueExpression.Embarrased) };
                case SettingsPref.AffectionTitle.Goddess: return new[] {
                    RL("AKIPO_DIALOGUE_EVENT_HUG_INTRO_GODDESS_2", DialogueExpression.Embarrased), RL("AKIPO_DIALOGUE_EVENT_HUG_INTRO_GODDESS_3", DialogueExpression.Smug) };
                case SettingsPref.AffectionTitle.Maiden: return new[] {
                    RL("AKIPO_DIALOGUE_EVENT_HUG_INTRO_MAIDEN_2", DialogueExpression.Embarrased), RL("AKIPO_DIALOGUE_EVENT_HUG_INTRO_MAIDEN_3", DialogueExpression.Embarrased),
                    RL("AKIPO_DIALOGUE_EVENT_HUG_HEARTBEAT_4", DialogueExpression.Embarrased) };
                default: return null;
            }
        }

        /// <summary>Affection as it affects patience (Blue: nothing until it is maxed out).</summary>
        private static float PatienceAffection(CharacterType ch, float affection)
        {
            var p = Personality.For(ch);
            return p.affectionOnlyAtMax && affection < 0.999f ? 0f : affection;
        }

        private float AffectionOf(CharacterType ch)
        {
            float o = ch == CharacterType.Akipo ? _affAkipo.Value : ch == CharacterType.RedTwin ? _affRed.Value : ch == CharacterType.BlueTwin ? _affBlue.Value : -1f;
            return o >= 0f ? Mathf.Clamp01(o) : Personality.Affection(ch);
        }

        private void ChestLiked(Giantess g, Mood m)
        {
            m.annoyance = Mathf.Max(0f, m.annoyance - 1f);
            m.madPokes = 0;
            var em = g.expressionManager;
            bool glow = UnityEngine.Random.value < 0.5f;
            em.eyeOverride.SetEvent(glow ? "happy eyes" : "smug eyes");
            em.mouthOverride.SetEvent(glow ? "smile mouth" : "smug mouth");
            m.showing = true;
            m.clearAt = Time.time + _reactionSeconds.Value * 1.5f;
            if (HasClips(BoobKey)) PlayTouch(BoobKey, _boobSound.Value);
            _lastLevel[g] = -2;
            var ls = Lines.For(g.dialogue.character);
            if (ls?.ChestLiked != null) Say(g, ls.ChestLiked, false);
            RaceHeart(g, false);
            Log.LogInfo($"[Poke] {g.dialogue?.character} chest (liked) affection={m.affection:F2} annoyance={m.annoyance:F1}");
        }

        private void Tickle(Giantess g, bool foot)
        {
            MarkBusy(g); WakeUp(g);
            if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
            var ch = g.dialogue != null ? g.dialogue.character : CharacterType.None;
            m.affection = AffectionOf(ch);
            m.lastPoke = Time.time;
            var pers = Personality.For(ch, m.affection);
            m.annoyance = Mathf.Min(m.annoyance + pers.tickleGain / (1f + _affPatience.Value * PatienceAffection(g.dialogue != null ? g.dialogue.character : CharacterType.None, m.affection)), _levelAt[_levelAt.Length - 1] + 3f);
            int lvl = LevelOf(m.annoyance);
            bool annoyed = lvl >= pers.tickleAnnoyedAt;
            var em = g.expressionManager;
            int rl = annoyed ? pers.faceLevels[lvl] : lvl;   // e.g. Blue: never the giggle face
            var (eye, mouth) = annoyed ? Reactions[rl] : ("laugh eyes", "laugh mouth");
            em.eyeOverride.SetEvent(eye);
            em.mouthOverride.SetEvent(mouth);
            m.showing = true;
            m.clearAt = Time.time + _reactionSeconds.Value;
            if (foot) PlayTouch(FootKey, _footSound.Value);
            else if (HasClips(TickleKey)) PlayTouch(TickleKey, "");
            var ls = Lines.For(ch);
            // Annoyed by tickling: her face lines; Blue (never funny) has her own grumpy tickle lines.
            if (ls != null)
            {
                var set = (annoyed && !(pers.tickleAnnoyedAt == 0 && ls.Tickle != null && lvl < 4)) ? ls.Face[rl] : (ls.Tickle ?? ls.Face[0]);
                // Soles: foot jokes mixed in (until she is really mad).
                if (foot && ls.Feet != null && lvl < 4) set = set.Concat(ls.Feet).ToArray();
                var worn = foot && lvl < 4 && ClimbLineNow() ? FootwearLines(g, ls) : null;
                if (worn != null) set = set.Concat(worn).ToArray();
                Say(g, set, true);
            }
            Log.LogInfo($"[Tickle] {ch} annoyance={m.annoyance:F1} level={lvl}");
            if (foot) MaybeStomp(g, lvl);
            if (foot) MaybeRedToes(g);
            m.madPokes = lvl >= 4 ? m.madPokes + 1 : 0;
            if (foot && _dropEnabled.Value && !_dropping && m.madPokes >= _dropAfter.Value && Plugin_Active.Poses.TryGetValue(g, out var tp) && tp == Pose.Free)
            {
                m.madPokes = 0;
                StartCoroutine(DropPlayer(g));
            }
        }

        private void HeadPat(Giantess g)
        {
            if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
            var pp = Personality.For(g.dialogue != null ? g.dialogue.character : CharacterType.None);
            m.annoyance = Mathf.Max(0f, m.annoyance - pp.patCalm * (_patCalm.Value / 3f));
            int lvl = LevelOf(m.annoyance);
            RedJealousy(g);
            // Still quite annoyed -> grudging blush; otherwise happy.
            var (eye, mouth) = lvl >= 3 ? ("shy eyes", "shy mouth") : ("happy eyes", "happy mouth");
            var em = g.expressionManager;
            em.eyeOverride.SetEvent(eye);
            em.mouthOverride.SetEvent(mouth);
            m.showing = true;
            m.clearAt = Time.time + _reactionSeconds.Value * 1.5f;
            PlayFolder(HeadpatKey);
            PlayTouch(PatKey, _patSound.Value);
            m.madPokes = 0;
            _lastLevel[g] = -1;
            var lsp = Lines.For(g.dialogue != null ? g.dialogue.character : CharacterType.None);
            if (lsp != null) Say(g, lvl >= 3 ? lsp.HeadpatGrudging : lsp.HeadpatHappy, false);
            Log.LogInfo($"[Pat] {g.dialogue?.character} annoyance={m.annoyance:F1} ({eye}/{mouth})");
        }

        private static void ClearFace(Giantess g, Mood m)
        {
            if (Plugin_Debug) Plugin.Log?.LogInfo($"[Face] {g.dialogue?.character}: reaction face cleared");
            m.showing = false;
            g.expressionManager.eyeOverride.ClearEvent();
            g.expressionManager.mouthOverride.ClearEvent();
        }

        private const int HeadpatKey = 100;

        private AudioSource _touchAudio, _sfxAudio;
        private const int TouchKey = 101, PatKey = 102, BoobKey = 103, TickleKey = 104, FootKey = 105, SlapKey = 106, SqueakKey = 107;

        /// <summary>F9: save every loaded AudioClip as WAV (to pick sounds by ear).</summary>
        /// <summary>Debug (F11): the player's first-person arms – renderer, bones, animator states.</summary>
        private bool _armsDumpedFree, _armsDumpedHeld;

        private void DumpPlayerArms()
        {
            try
            {
                var pl = PlayerDriver.LocalPlayer; if (pl == null) { Log.LogInfo("[Arms] no player"); return; }
                var pa = pl.animator;
                Log.LogInfo($"[Arms] armsRenderer={pl.armsRenderer?.name} enabled={pl.armsRenderer?.enabled} visible={pl.armsRenderer?.isVisible} layer={(pl.armsRenderer != null ? LayerMask.LayerToName(pl.armsRenderer.gameObject.layer) : "-")} active={pl.armsRenderer?.gameObject.activeInHierarchy}");
                if (pa == null) { Log.LogInfo("[Arms] no PlayerAnimator"); return; }
                var cam = Camera.main;
                Log.LogInfo($"[Arms] PlayerAnimator on '{pa.name}', hand={pa.handTransform?.name}, mesh={pa.armsMeshRenderer?.name} enabled={pa.armsMeshRenderer?.enabled}, cam culls arms layer={(cam != null && pa.armsMeshRenderer != null ? ((cam.cullingMask & (1 << pa.armsMeshRenderer.gameObject.layer)) != 0).ToString() : "?")}");
                if (pa.armsMeshRenderer != null)
                {
                    var smr = pa.armsMeshRenderer;
                    Log.LogInfo($"[Arms] mesh {smr.sharedMesh?.name} verts={smr.sharedMesh?.vertexCount} root={smr.rootBone?.name} bounds={smr.bounds.size} materials={string.Join(",", smr.sharedMaterials.Select(m => m != null ? m.name + "/" + m.shader.name : "null"))}");
                    Log.LogInfo("[Arms] bones: " + string.Join(", ", smr.bones.Where(b => b != null).Select(b => b.name)));
                    if (cam != null) Log.LogInfo($"[Arms] arms at {cam.transform.InverseTransformPoint(smr.bounds.center)} (camera space)");
                }
                var an = pa.animator;
                if (an != null)
                {
                    Log.LogInfo($"[Arms] animator '{an.runtimeAnimatorController?.name}' enabled={an.enabled} state={an.GetCurrentAnimatorStateInfo(0).shortNameHash} layers={an.layerCount}");
                    if (an.runtimeAnimatorController != null) Log.LogInfo("[Arms] clips: " + string.Join(", ", an.runtimeAnimatorController.animationClips.Select(c => $"{c.name}({c.length:0.00}s)").Distinct()));
                    Log.LogInfo("[Arms] params: " + string.Join(", ", an.parameters.Select(x => $"{x.name}:{x.type}")));
                }
                for (var t = pa.transform; t != null; t = t.parent) Log.LogInfo($"[Arms] parent chain: {t.name} local={t.localPosition}");
            }
            catch (Exception e) { Log.LogWarning("[Arms] " + e); }
        }

        private void DumpAllClips()
        {
            string dir = Path.Combine(Plugin.Dir, "dump");
            Directory.CreateDirectory(dir);
            int ok = 0, fail = 0;
            foreach (var clip in Resources.FindObjectsOfTypeAll<AudioClip>())
            {
                if (clip == null || clip.length > 20f) continue;   // skip music / long ambience
                string name = string.Concat((clip.name.Length > 0 ? clip.name : "unnamed").Split(Path.GetInvalidFileNameChars()));
                string file = Path.Combine(dir, name + ".wav");
                if (File.Exists(file)) continue;
                try { if (Wav.Save(clip, file)) ok++; else fail++; } catch { fail++; }
            }
            Log.LogInfo($"[Dump] saved {ok} clip(s) to {dir} ({fail} could not be read)");
        }

        /// <summary>Find the cauldron "bloop" even when the cauldrons are inactive: by clip name, then via inactive cauldrons.</summary>
        private bool _cauldronLookedUp, _recordingClip;

        private void FindCauldronClip()
        {
            var clip = Resources.FindObjectsOfTypeAll<AudioClip>().FirstOrDefault(c => c != null && c.name == "cauldron_drop");
            if (clip == null)
                foreach (var c in Resources.FindObjectsOfTypeAll<CauldronCrafter>())
                    if (c != null && c.dropAudioRandomizer != null && c.dropAudioRandomizer.soundClip != null) { clip = c.dropAudioRandomizer.soundClip; break; }
            Log.LogInfo($"[Cauldron] lookup -> {(clip != null ? clip.name : "not found")}");
            if (clip == null) return;
            if (!_clips.TryGetValue(BoobKey, out var list)) _clips[BoobKey] = list = new List<AudioClip>();
            if (!list.Contains(clip)) list.Add(clip);
            string file = Path.Combine(Plugin.Dir, "sounds", "boob", "cauldron_drop.wav");
            if (!File.Exists(file) && !_recordingClip)
            {
                _recordingClip = true;
                StartCoroutine(ClipRecorder.Record(clip, file, ok => { _recordingClip = false; Log.LogInfo(ok ? $"[Cauldron] saved {file}" : "[Cauldron] could not record"); }));
            }
        }

        private bool HasClips(int key) => _clips.TryGetValue(key, out var l) && l.Count > 0;

        /// <summary>Called when a cauldron loads in a level: grab its drop "bloop" clips for breast pokes.</summary>
        internal static void CaptureCauldron(CauldronCrafter c)
        {
            var me = Instance; if (me == null || c == null || c.dropAudioRandomizer == null) return;
            var r = c.dropAudioRandomizer;
            var found = new List<AudioClip>();
            if (r.soundClip != null) found.Add(r.soundClip);
            if (r.soundType != SoundType.None && AudioManager.Instance != null)
            {
                try { var arr = AudioManager.Instance.GetRandomAudioClips(r.soundType); if (arr != null) found.AddRange(arr.Where(a => a != null)); } catch { }
            }
            found = found.Distinct().ToList();
            Log.LogInfo($"[Cauldron] soundType={r.soundType} clip={(r.soundClip != null ? r.soundClip.name : "-")} captured={found.Count}");
            if (found.Count == 0) return;
            if (!me._clips.TryGetValue(BoobKey, out var list)) me._clips[BoobKey] = list = new List<AudioClip>();
            string dir = Path.Combine(Plugin.Dir, "sounds", "boob");
            foreach (var clip in found)
            {
                if (!list.Contains(clip)) list.Add(clip);
                try
                {
                    Directory.CreateDirectory(dir);
                    string file = Path.Combine(dir, string.Concat(clip.name.Split(Path.GetInvalidFileNameChars())) + ".wav");
                    if (!File.Exists(file) && !me._recordingClip)
                    {
                        me._recordingClip = true;
                        me.StartCoroutine(ClipRecorder.Record(clip, file, ok => { me._recordingClip = false; Log.LogInfo(ok ? $"[Cauldron] saved {file}" : $"[Cauldron] could not record {clip.name}"); }));
                    }
                }
                catch (Exception e) { Log.LogWarning($"[Cauldron] could not save {clip.name}: {e.Message}"); }
            }
        }
        private AudioClip _boop, _pat;

        private void PlayTouch(int folderKey, string setting)
        {
            AudioClip clip = null;
            if (_clips.TryGetValue(folderKey, out var files) && files.Count > 0) clip = files[UnityEngine.Random.Range(0, files.Count)];
            else if (string.Equals(setting?.Trim(), "Boop", StringComparison.OrdinalIgnoreCase)) clip = _boop ??= MakeTone("LFPokeBoop", 0.09f, 880f, 520f, 38f);
            else if (string.Equals(setting?.Trim(), "Pat", StringComparison.OrdinalIgnoreCase)) clip = _pat ??= MakeTone("LFPokePat", 0.12f, 300f, 180f, 30f);
            else if (string.Equals(setting?.Trim(), "Slap", StringComparison.OrdinalIgnoreCase)) clip = _slap ??= MakeSlap();
            else if (string.Equals(setting?.Trim(), "Squeak", StringComparison.OrdinalIgnoreCase)) clip = _squeak ??= MakeSqueak();
            if (clip == null) { PlayGameSound(setting); return; }
            if (_touchAudio == null) { _touchAudio = gameObject.AddComponent<AudioSource>(); _touchAudio.playOnAwake = false; _touchAudio.spatialBlend = 0f; }
            _touchAudio.pitch = UnityEngine.Random.Range(0.92f, 1.08f);
            _touchAudio.PlayOneShot(clip, _touchVolume.Value);
        }

        private AudioClip _slap, _squeak;

        /// <summary>A rubbed-glass squeak: a short, wobbling high tone with a little friction noise.</summary>
        private static AudioClip MakeSqueak()
        {
            const int rate = 44100;
            int n = (int)(rate * 0.22f);
            var data = new float[n];
            var rnd = new System.Random(3);
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate, u = (float)i / n;
                float f = 1900f + 500f * Mathf.Sin(u * Mathf.PI) + 120f * Mathf.Sin(t * 2f * Mathf.PI * 38f);   // rising-falling with a stick-slip wobble
                phase += 2 * Math.PI * f / rate;
                float env = Mathf.Sin(u * Mathf.PI) * (0.75f + 0.25f * Mathf.Sin(t * 2f * Mathf.PI * 38f));
                float noise = (float)(rnd.NextDouble() * 2.0 - 1.0) * 0.08f;
                data[i] = ((float)Math.Sin(phase) * 0.35f + (float)Math.Sin(phase * 2) * 0.08f + noise) * env;
            }
            var clip = AudioClip.Create("LFPokeSqueak", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>A cartoon slap: a sharp burst of noise with a quick, slightly muffled decay.</summary>
        private static AudioClip MakeSlap()
        {
            const int rate = 44100;
            int n = (int)(rate * 0.18f);
            var data = new float[n];
            var rnd = new System.Random(7);
            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate;
                float noise = (float)(rnd.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * 0.55f;            // takes the hiss off
                lp2 += (lp - lp2) * 0.35f;              // body of the hand
                float crack = Mathf.Exp(-t * 90f);      // the sharp "crack"
                float body = Mathf.Exp(-t * 28f) * 0.6f;
                float thump = Mathf.Sin(2f * Mathf.PI * 140f * t) * Mathf.Exp(-t * 35f) * 0.35f;
                data[i] = Mathf.Clamp(lp * crack + lp2 * body + thump, -1f, 1f) * 0.9f;
            }
            var clip = AudioClip.Create("LFPokeSlap", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Short soft tone with a falling pitch and fast decay (a cartoon "boop").</summary>
        private static AudioClip MakeTone(string name, float seconds, float f0, float f1, float decay)
        {
            const int rate = 44100;
            int n = (int)(rate * seconds);
            var data = new float[n];
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float f = Mathf.Lerp(f0, f1, t);
                phase += 2 * Math.PI * f / rate;
                float env = Mathf.Min(1f, i / (rate * 0.004f)) * Mathf.Exp(-decay * t * seconds * 10f);
                data[i] = (float)Math.Sin(phase) * env * 0.5f + (float)Math.Sin(phase * 2) * env * 0.12f;
            }
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>She has had enough: an angry line, then back to the lobby (or the game closes).</summary>
        private IEnumerator DropPlayer(Giantess g)
        {
            _dropping = true;
            _drops++;
            bool quit = !PunishMode && _quitEnabled.Value && _drops >= _quitAfter.Value;
            var em = g.expressionManager;
            em.eyeOverride.SetEvent("mad eyes");
            em.mouthOverride.SetEvent("mad mouth");
            var dm = DialogueManager.Instance;
            var lsd = Lines.For(g.dialogue != null ? g.dialogue.character : CharacterType.None);
            bool standing0 = PunishMode && Plugin_Active.Poses.TryGetValue(g, out var dp0) && dp0 == Pose.Free;
            bool warnGulp = _eatOnDrop.Value && !quit && !standing0 && !_warnedGulp.Contains(CharOf(g));   // the warning gulp: no "I'm putting you down" line
            if (dm != null && lsd != null && !warnGulp)
            {
                dm.InterruptCurrentDialogue();
                var set = quit || (PunishMode && _drops >= _quitAfter.Value) ? lsd.Quit : lsd.Drop;
                var lsS = Lines.For(g.dialogue.character);
            if (ShrunkNow && lsS?.Shrunk != null && UnityEngine.Random.value < 0.3f)
            {
                // You are tiny right now: "look how small you are" – or, when you keep bugging her, her angry version.
                bool mad = _moods.TryGetValue(g, out var mS) && LevelOf(mS.annoyance) >= 3;
                set = mad && lsS.ShrunkMad != null ? lsS.ShrunkMad : lsS.Shrunk;
            }
            var line = PickLine(g, set);
                dm.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, line.expression, line.key));
                Log.LogInfo($"[Talk] {line.key}");
            }
            bool standing = PunishMode && Plugin_Active.Poses.TryGetValue(g, out var dropPose) && dropPose == Pose.Free;
            Log.LogInfo($"[Drop] #{_drops}{(quit ? " -> quitting the game" : standing ? " -> punished right here" : " -> back to the lobby")}");
            if (standing)
            {
                yield return new WaitForSeconds(1.5f);
                _dropping = false;
                _moods.Remove(g); _lastLevel.Remove(g);
                StartCoroutine(Punish(g.dialogue != null ? g.dialogue.character : CharacterType.None, _drops >= _quitAfter.Value));
                yield break;
            }
            if (warnGulp)
            {
                // The first time: only a warning – into her mouth, a taste… and out again. Next time she means it.
                _warnedGulp.Add(CharOf(g));
                _drops = Mathf.Max(0, _drops - 1);
                yield return new WaitForSeconds(2.5f);
                yield return Gulp(g, warning: true);
                _dropping = false;
                if (_moods.TryGetValue(g, out var wm)) { wm.madPokes = 0; wm.annoyance = Mathf.Min(wm.annoyance, _levelAt[3] + 0.5f); }
                yield break;
            }
            if (_eatOnDrop.Value)
            {
                _warnedGulp.Remove(CharOf(g));
                yield return new WaitForSeconds(2.5f);
                yield return Gulp(g);
                if (quit) yield return new WaitForSeconds(_quitDelay.Value);
            }
            else if (quit)
            {
                // Her angry line first, then a short pause before the game closes.
                yield return new WaitForSeconds(3.5f + _quitDelay.Value);
            }
            else yield return new WaitForSeconds(2.5f);
            _dropping = false;
            if (quit) { Application.Quit(); yield break; }
            _moods.Clear();
            _lastLevel.Clear();
            if (PunishMode)
            {
                _punishBy = g.dialogue != null ? g.dialogue.character : CharacterType.None;
                _punishShrink = _drops >= _quitAfter.Value && !_eatOnDrop.Value;   // eaten is punishment enough: shrinking is for free roam
                _punishAfter = Time.realtimeSinceStartup + 1f;
            }
            if (SceneLoader.Instance != null) SceneLoader.Instance.LoadScene(0);
        }

        // ---------------------------------------------------------------- gulp: she has had enough of you in her hand

        private bool _eating;
        private float _blackout;
        private bool _blackHold;
        private Texture2D _black;

        private Texture2D _vignette;

        // ---- her breath fogs the view near her mouth; after the warning gulp the view is wet for a while
        private Texture2D _fogTex;
        private float _slime, _slimeAt;

        /// <summary>0 below e0, 1 above e1, smooth in between (Unity's SmoothStep interpolates between its first two arguments instead).</summary>
        private static float Edge(float e0, float e1, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(e0, e1, x));

        /// <summary>Soft breath mist on the edges only: misty patches, a clear middle, and clear trails where drops ran down.</summary>
        private static Texture2D MakeFog()
        {
            const int n = 512;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            // drop trails: thin wobbly lines running down through the mist, a drop at the end
            var trail = new float[n * n];
            var rnd = new System.Random(5);
            for (int k = 0; k < 34; k++)
            {
                float cx = (float)rnd.NextDouble() * n;
                int y0 = n - 1 - (int)((float)rnd.NextDouble() * n * 0.6f);         // starting anywhere in the upper part
                int len = (int)(n * (0.15f + 0.45f * (float)rnd.NextDouble()));
                float wid = 1.4f + 1.4f * (float)rnd.NextDouble(), ph = (float)rnd.NextDouble() * 10f;
                for (int j = 0; j < len; j++)
                {
                    int y = y0 - j; if (y < 0) break;
                    float xc = cx + Mathf.Sin(j * 0.03f + ph) * 1.5f + Mathf.Sin(j * 0.11f + ph * 2f) * 0.6f;
                    float w = wid * (0.85f + 0.15f * Mathf.Sin(j * 0.2f + ph));
                    if (j > len - 6) w += (j - (len - 6)) * 0.45f;                     // the drop at the end, a bit wider
                    for (int x = (int)(xc - w - 2); x <= (int)(xc + w + 2); x++)
                    {
                        if (x < 0 || x >= n) continue;
                        float d = Mathf.Abs(x - xc) / w;
                        if (d < 1f) trail[y * n + x] = Mathf.Max(trail[y * n + x], 1f - Edge(0.75f, 1f, d));   // crisp edges, like a wiped line
                    }
                }
            }
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n, v = (y + 0.5f) / n;
                    float ex = Mathf.Abs(u - 0.5f) * 2f, ey = Mathf.Abs(v - 0.5f) * 2f;
                    float r = Mathf.Pow(Mathf.Pow(ex, 4f) + Mathf.Pow(ey, 4f), 0.25f);   // to the nearest edge, rounded corners
                    // a fogged bathroom mirror: an even, fine-grained film (no big blotches)
                    float low = Mathf.PerlinNoise(u * 4f + 3.1f, v * 4f + 7.7f);
                    float fine = Mathf.PerlinNoise(u * 60f + 1.7f, v * 60f + 5.3f) * 0.6f + Mathf.PerlinNoise(u * 120f, v * 120f + 2f) * 0.4f;
                    float dens = Mathf.Clamp01(0.8f + (low - 0.5f) * 0.3f + (fine - 0.5f) * 0.25f);
                    float band = Edge(0.55f, 0.95f, r + (low - 0.5f) * 0.25f);
                    float tr = trail[y * n + x];
                    float a = band * dens * (1f - 0.92f * tr);   // the trails are clear…
                    a += band * 0.1f * Mathf.Clamp01(tr * (1f - tr) * 4f);              // …with a faint wet rim
                    px[y * n + x] = new Color32(200, 204, 207, (byte)(Mathf.Clamp01(a) * 255));   // greyish, not white
                }
            t.SetPixels32(px); t.Apply();
            return t;
        }

        private Texture2D _softVignette;

        /// <summary>A gentle darkening toward the edges and corners.</summary>
        private static Texture2D MakeSoftVignette()
        {
            const int n = 256;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n - 0.5f, dy = (y + 0.5f) / n - 0.5f;
                    float a = Edge(0.45f, 1.05f, Mathf.Sqrt(dx * dx + dy * dy) * 2f);
                    px[y * n + x] = new Color32(0, 0, 0, (byte)(a * 255));
                }
            t.SetPixels32(px); t.Apply();
            return t;
        }

        /// <summary>Near her open mouth her breath mists the view – in and out with her breathing.</summary>
        private void DrawBreathFog()
        {
            if (_zoom <= 0.65f) return;   // only really close to her mouth (the zoom runs in the mouth scene and the gulp)
            _fogTex ??= MakeFog();
            float breath = 0.55f + 0.45f * Mathf.Sin(Time.time * 2f * Mathf.PI / 3.2f);   // a breath every ~3 s: mists up, clears
            float ramp = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.65f, 0.95f, _zoom));
            float a = 0.32f * ramp * breath;
            var old = GUI.color;
            _softVignette ??= MakeSoftVignette();
            GUI.color = new Color(1f, 1f, 1f, 0.3f * ramp);   // a soft dark edge under the mist (steady, not breathing)
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), _softVignette, ScaleMode.StretchToFill);
            GUI.color = new Color(1f, 1f, 1f, a);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), _fogTex, ScaleMode.StretchToFill);
            GUI.color = old;
        }

        // The game's own underwater distortion (the acid pools): switched on while the view is wet, fading with it.
        private UnderwaterDistortionRendererFeature _uw;
        private bool _uwSearched, _uwOurs;
        private float _uwBase;

        private void UpdateWetDistort()
        {
            if (_slime <= 0f && !_uwOurs) return;
            if (!_uwSearched) { _uwSearched = true; _uw = Resources.FindObjectsOfTypeAll<UnderwaterDistortionRendererFeature>().FirstOrDefault(); if (_uw == null) Log.LogInfo("[Wet] no underwater distortion found"); }
            if (_uw == null) return;
            try
            {
                if (_slime > 0f)
                {
                    if (!_uwOurs)
                    {
                        if (_uw.isActive) return;   // already on (you are in acid water): leave it to the game
                        _uwOurs = true; _uwBase = _uw.settings.distortionStrength;
                        _uw.SetActive(true);
                    }
                    _uw.settings.distortionStrength = _uwBase * Mathf.Clamp01(_slime * 1.2f);
                }
                else
                {
                    _uw.settings.distortionStrength = _uwBase;
                    _uw.SetActive(false);
                    _uwOurs = false;
                }
            }
            catch (Exception e) { Log.LogWarning("[Wet] " + e.Message); _uw = null; _uwOurs = false; }
        }

        /// <summary>After the warning gulp: wet, running down, then gone (~4 s).</summary>
        private void DrawSlime()
        {
            if (_slime <= 0f) return;
            float age = Time.time - _slimeAt;
            _slime = 1f - Mathf.Clamp01((age - 3f) / 5f);   // wet for ~8 s: fully for 3 s, then drying off
            if (_slime <= 0f) return;
            // (the game's underwater distortion does the wet look – see UpdateWetDistort)
        }

        private static Texture2D MakeBlack()
        {
            var t = new Texture2D(1, 1); t.SetPixel(0, 0, Color.black); t.Apply(); return t;
        }

        /// <summary>A black ring with a soft clear hole in the middle.</summary>
        private static Texture2D MakeVignette()
        {
            const int n = 256;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n - 0.5f, dy = (y + 0.5f) / n - 0.5f;
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.22f, 0.5f, Mathf.Sqrt(dx * dx + dy * dy)));
                    px[y * n + x] = new Color32(0, 0, 0, (byte)(a * 255));
                }
            t.SetPixels32(px); t.Apply();
            return t;
        }

        /// <summary>0: nothing; the corners darken first, the dark closes in, 1: all black.</summary>
        private void DrawClosingDark(float p)
        {
            _black ??= MakeBlack(); _vignette ??= MakeVignette();
            float w = Screen.width, h = Screen.height;
            float size = Mathf.Sqrt(w * w + h * h) * Mathf.Lerp(2.4f, 0f, p);
            // Whole pixels, and the black outside overlaps the ring a little: no seams.
            float x0 = Mathf.Round((w - size) / 2f), y0 = Mathf.Round((h - size) / 2f), sz = Mathf.Round(size);
            var rc = new Rect(x0, y0, sz, sz);
            if (sz > 1f) GUI.DrawTexture(rc, _vignette);
            const float o = 3f;
            if (rc.yMin > 0f) GUI.DrawTexture(new Rect(0, 0, w, rc.yMin + o), _black);
            if (rc.yMax < h) GUI.DrawTexture(new Rect(0, rc.yMax - o, w, h - rc.yMax + o), _black);
            if (rc.xMin > 0f) GUI.DrawTexture(new Rect(0, 0, rc.xMin + o, h), _black);
            if (rc.xMax < w) GUI.DrawTexture(new Rect(rc.xMax - o, 0, w - rc.xMax + o, h), _black);
            if (p >= 0.999f) GUI.DrawTexture(new Rect(0, 0, w, h), _black);
        }

        /// <summary>Her mouth opens, you are pulled in… and everything goes dark. The lobby comes after.</summary>
        private readonly HashSet<CharacterType> _warnedGulp = new HashSet<CharacterType>();
        private static CharacterType CharOf(Giantess g) => g != null && g.dialogue != null ? g.dialogue.character : CharacterType.None;

        private IEnumerator Gulp(Giantess g, bool warning = false)
        {
            if (g == null) yield break;
            Log.LogInfo($"[Drop] {g.dialogue?.character}: {(warning ? "warning gulp" : "gulp")}");
            _eating = true;
            OpenMouthScene(g);
            try { g.expressionManager.eyeOverride.SetEvent("vore eyes"); } catch { }
            float until = Time.time + 6f;
            // Near the end of the pull the corners start to darken…
            while (_zoom < 0.97f && Time.time < until) { _blackout = Mathf.Max(_blackout, 0.45f * Mathf.InverseLerp(0.55f, 0.97f, _zoom)); yield return null; }
            _blackHold = true;
            // …and the dark closes in.
            while (_blackout < 1f) { _blackout = Mathf.MoveTowards(_blackout, 1f, Time.deltaTime * 0.4f); yield return null; }
            if (warning)
            {
                // In the dark: a taste, a slurp… and she lets you out again, all wet.
                yield return new WaitForSeconds(0.4f);
                foreach (var step in (_spitSound.Value ?? "").Split(','))
                {
                    var pk = step.Split('|').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
                    if (pk.Length == 0) continue;
                    PlayGameSound(pk[UnityEngine.Random.Range(0, pk.Length)], 1.3f);
                    yield return new WaitForSeconds(0.9f);
                }
                yield return new WaitForSeconds(0.5f);
                _blackHold = false;
                _eating = false; _mouthOpen = false; _mouthFullAt = -1f;   // the view eases back out, like after the mouth joke
                _slime = 1f; _slimeAt = Time.time;
                try
                {
                    g.expressionManager.mouthOverride.ClearBehaviour(); g.expressionManager.eyeOverride.ClearBehaviour();
                    g.expressionManager.eyeOverride.SetEvent("frown eyes"); g.expressionManager.mouthOverride.SetEvent("frown mouth");   // merciful – but still serious
                    if (!_moods.TryGetValue(g, out var sm)) _moods[g] = sm = new Mood();
                    sm.showing = true; sm.clearAt = Time.time + 5f;
                }
                catch { }
                // she lets you off (the game's own lines from when her stomp misses you)
                var lsp = Lines.For(CharOf(g));
                var dmS = DialogueManager.Instance;
                if (lsp?.Spared != null && dmS != null)
                {
                    var line = PickLine(g, lsp.Spared);
                    dmS.InterruptCurrentDialogue();
                    dmS.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, line.expression, line.key));
                    _nextTalk = Time.time + _talkCooldown.Value;
                    Log.LogInfo($"[Talk] {line.key}");
                }
                while (_blackout > 0f) { _blackout = Mathf.MoveTowards(_blackout, 0f, Time.deltaTime * 0.8f); yield return null; }
                yield break;
            }
            // In the dark: crunch, chew, swallow… and the end.
            foreach (var step in (_gulpSound.Value ?? "").Split(','))
            {
                var pick = step.Split('|').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
                if (pick.Length == 0) continue;
                PlayGameSound(pick[UnityEngine.Random.Range(0, pick.Length)], 1.5f);
                yield return new WaitForSeconds(0.8f);
            }
            yield return new WaitForSeconds(1f);     // a moment in the dark…
            // Behind the dark: put everything back.
            _eating = false; _mouthOpen = false; _zoom = 0f; _mouthFullAt = -1f;
            try { g.expressionManager.mouthOverride.ClearBehaviour(); g.expressionManager.eyeOverride.ClearBehaviour(); g.expressionManager.eyeOverride.ClearEvent(); g.expressionManager.mouthOverride.ClearEvent(); } catch { }
            var cam = Camera.main; if (cam != null && _fovActive) cam.fieldOfView = _fovBase;
            StartCoroutine(LiftBlackout());
        }

        /// <summary>The dark lifts once you are back in the lobby (or after a while, whatever happens).</summary>
        private IEnumerator LiftBlackout()
        {
            float give = Time.realtimeSinceStartup + 20f;
            yield return new WaitForSecondsRealtime(1f);
            while (Time.realtimeSinceStartup < give && (SceneLoader.InSceneTransition || SetupManager.Instance == null || !SetupManager.Instance.isLobby || PlayerDriver.LocalPlayer == null))
                yield return null;
            yield return new WaitForSecondsRealtime(0.5f);
            _blackHold = false;
            while (_blackout > 0f) { _blackout = Mathf.MoveTowards(_blackout, 0f, Time.unscaledDeltaTime * 0.8f); yield return null; }
        }

        // ---------------------------------------------------------------- punishment (instead of closing the game)

        private float _punishReadySince = -1f;

        /// <summary>The lobby is back: wait until you stand in it for a moment, then she punishes you.</summary>
        private void TryStartPunish()
        {
            var setup = SetupManager.Instance; var player = PlayerDriver.LocalPlayer;
            bool ready = setup != null && setup.isLobby && !SceneLoader.InSceneTransition && player != null && !player.killed;
            if (!ready) { _punishReadySince = -1f; return; }
            if (_punishReadySince < 0f) { _punishReadySince = Time.time; return; }
            if (Time.time - _punishReadySince < 2f) return;
            _punishReadySince = -1f;
            var who = _punishBy; bool shrink = _punishShrink;
            _punishBy = CharacterType.None;
            StartCoroutine(Punish(who, shrink));
        }

        private IEnumerator Punish(CharacterType who, bool shrink)
        {
            _punishing = true;
            var player = PlayerDriver.LocalPlayer;
            bool climbing = IsClimbing();
            Giantess g = AllGiantesses().FirstOrDefault(x => x.dialogue != null && x.dialogue.character == who);
            Log.LogInfo($"[Punish] {who}: stomp{(shrink ? " + shrink" : "")}");
            if (g != null)
            {
                try { g.expressionManager.eyeOverride.SetEvent("mad eyes"); g.expressionManager.mouthOverride.SetEvent("mad mouth"); } catch { }
                if (CanAnimate(g) && !climbing && !_shrunk) StartCoroutine(TeaseStomp(g));   // Akipo: her angry stomp (not at a tiny one or one on her leg: a flick does it)
            }
            StartCoroutine(DangerFlash(player, shrink ? 3f : 2f));
            // Red announces her punishment; after Blue's, Red remarks on it.
            if (g != null && who == CharacterType.RedTwin && UnityEngine.Random.value < 0.6f)
                StartCoroutine(SayAfter(g, RedPunishLines[UnityEngine.Random.Range(0, RedPunishLines.Length)]));
            if (who == CharacterType.BlueTwin)
            {
                var redG = AllGiantesses().FirstOrDefault(x => x.dialogue != null && x.dialogue.character == CharacterType.RedTwin);
                if (redG != null && UnityEngine.Random.value < 0.5f) StartCoroutine(SayAfterDelay(redG, RL("REDTWIN_DIALOGUE_ATTACK_EARLY_MISS_3_F", DialogueExpression.Smug), 3f));
            }
            if (shrink && player != null && !_shrunk && !climbing)
            {
                StartCoroutine(ShrinkPlayer(player));
                // Someone else notices how small you are now (not the one who shrank you).
                var others = AllGiantesses().Where(x => x != null && x.dialogue != null && x.dialogue.character != who && Lines.For(x.dialogue.character)?.Shrunk != null).ToList();
                if (others.Count > 0)
                {
                    var o2 = others[UnityEngine.Random.Range(0, others.Count)];
                    var lsO = Lines.For(o2.dialogue.character);
                    yield return new WaitForSeconds(2f);
                    StartCoroutine(SayAfter(o2, lsO.Shrunk[UnityEngine.Random.Range(0, lsO.Shrunk.Length)]));
                }
            }
            else if (player != null && _launchUp.Value > 0f && ((shrink && _shrunk) || climbing))
            {
                // Already tiny: she sends you flying (the game's own knock-back stun), and you stay tiny longer.
                ExtendShrink();
                yield return new WaitForSeconds(0.4f);   // with her stomp
                try
                {
                    Vector3 toHer = g != null ? (g.transform.position - player.transform.position) : player.transform.forward;
                    if (toHer.sqrMagnitude < 0.0001f) toHer = player.transform.forward;
                    PlayTouch(SlapKey, _slapSound.Value);
                    try { player.shieldAnimator.Flash(1f); } catch { }   // the game's hit flash + sound (no damage)
                    player.SendFlyingStun(toHer.normalized, player.controller.m_Jumping, 1f, _launchUp.Value, pierceShrunkImmunity: true);
                    Log.LogInfo("[Punish] already tiny: sent flying");
                    StartCoroutine(FlyingComment(who));
                    if (who == CharacterType.RedTwin && g != null) StartCoroutine(RedSentYouFlying(g));
                    // Akipo as your mother or caretaker: she worries when the Twins throw you around.
                    var title = SettingsPref.GetAffectionTitlePref(CharacterType.Akipo);
                    if (who != CharacterType.Akipo && (title == SettingsPref.AffectionTitle.Mommy || title == SettingsPref.AffectionTitle.Caretaker))
                    {
                        var ak = AllGiantesses().FirstOrDefault(x => x.dialogue != null && x.dialogue.character == CharacterType.Akipo);
                        if (ak != null) StartCoroutine(SayAfterDelay(ak, AkipoWorried[UnityEngine.Random.Range(0, AkipoWorried.Length)], 2.5f));
                    }
                }
                catch (Exception e) { Log.LogWarning("[Punish] launch: " + e.Message); }
            }
            yield return new WaitForSeconds(2f);
            try { if (g != null) { g.expressionManager.eyeOverride.ClearEvent(); g.expressionManager.mouthOverride.ClearEvent(); } } catch { }
            _punishing = false;
        }

        private static readonly Lines.Line[] RedPunishLines =
        {
            RL("REDTWIN_DIALOGUE_ATTACK_STOMP_START_1", DialogueExpression.Smug),
            RL("REDTWIN_DIALOGUE_ATTACK_STOMP_START_5", DialogueExpression.Smug),
        };

        private IEnumerator SayAfterDelay(Giantess g, Lines.Line line, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (g != null) yield return SayAfter(g, line);
        }

        private static readonly Dictionary<CharacterType, Lines.Line[]> SentFlyingSeen = new Dictionary<CharacterType, Lines.Line[]>
        {
            { CharacterType.RedTwin, new[] { RL("REDTWIN_DIALOGUE_ATTACK_STOMP_START_4", DialogueExpression.Smug), RL("BLUETWIN_DIALOGUE_WALKING_WARN_LAUNCH_5_F", DialogueExpression.Laugh) } },
            { CharacterType.Akipo, new[] {
                RL("AKIPO_DIALOGUE_ATTACK_EARLY_MISS_7_1", DialogueExpression.Shocked),
                RL("AKIPO_DIALOGUE_ATTACK_EARLY_STUN_START_2", DialogueExpression.Shocked),
                RL("AKIPO_DIALOGUE_ATTACK_EARLY_STUN_START_4", DialogueExpression.NeutralTilt),
                RL("AKIPO_DIALOGUE_LEVELSTART_ETERNALNIGHT_8_1", DialogueExpression.Shocked) } },
        };

        /// <summary>Red sent you flying herself: a quip (sometimes a sheepish one with a follow-up).</summary>
        private IEnumerator RedSentYouFlying(Giantess red)
        {
            yield return new WaitForSeconds(0.6f);
            var dm = DialogueManager.Instance;
            float until = Time.time + 6f;
            while (dm != null && dm.IsInProgress && Time.time < until) yield return null;
            if (red == null || dm == null || dm.IsInProgress) yield break;
            if (UnityEngine.Random.value < 0.5f)
                dm.AddDialgoue(new DialogueExpressionAndText(CharacterType.RedTwin, DialogueExpression.Laugh, "REDTWIN_DIALOGUE_ATTACK_EARLY_MISS_3_1"));
            else
            {
                dm.AddDialgoue(new DialogueExpressionAndText(CharacterType.RedTwin, DialogueExpression.Shocked, "REDTWIN_DIALOGUE_ATTACK_EARLY_MISS_2_1"));
                if (UnityEngine.Random.value < 0.5f)
                    dm.AddDialgoue(new DialogueExpressionAndText(CharacterType.RedTwin, DialogueExpression.Embarrased, "REDTWIN_DIALOGUE_ATTACK_EARLY_MISS_2_3"));
            }
            _nextTalk = Time.time + _talkCooldown.Value;
        }

        /// <summary>You got sent flying: someone else (not the one who did it) comments.</summary>
        private IEnumerator FlyingComment(CharacterType by)
        {
            var seen = AllGiantesses().Where(x => x != null && x.dialogue != null && x.dialogue.character != by && SentFlyingSeen.ContainsKey(x.dialogue.character)).ToList();
            if (seen.Count == 0) yield break;
            var g = seen[UnityEngine.Random.Range(0, seen.Count)];
            yield return new WaitForSeconds(1.2f);
            var lines = SentFlyingSeen[g.dialogue.character];
            StartCoroutine(SayAfter(g, lines[UnityEngine.Random.Range(0, lines.Length)]));
        }

        /// <summary>The game's danger effect (red edges, heartbeat) for a moment – like Akipo's angry foot massage.</summary>
        private IEnumerator DangerFlash(PlayerDriver player, float seconds)
        {
            if (player == null) yield break;
            float v0 = player.dangerVisualRatio, a0 = player.dangerAudioRatio; int d0 = player.inDangerVisual;
            try { player.dangerVisualRatio = 0.35f; player.dangerAudioRatio = 0.35f; player.inDangerVisual = 1; } catch { }
            yield return new WaitForSeconds(seconds);
            if (player == null) yield break;
            try { player.dangerVisualRatio = v0; player.dangerAudioRatio = a0; player.inDangerVisual = d0; } catch { }
        }

        /// <summary>
        /// She shrinks you for a while – the game's own temporary shrink effect (like the dust / turret shrink):
        /// it shrinks you, slows you down and grows you back with its own sounds, stacking with any perk/enchant.
        /// </summary>
        private PlayerBuffTemplates.TemporaryShrinkBuff _shrinkBuff;

        /// <summary>Shrunk and touching someone again: the shrink lasts until you leave everyone alone for its full time.</summary>
        private void ExtendShrink()
        {
            var b = _shrinkBuff;
            if (b == null || !_shrunk) return;
            float dur = Mathf.Max(60f, _shrinkSeconds.Value);
            float left = b.duration - b.elapsed;
            if (left > 1.2f && left < dur) b.duration = b.elapsed + dur;   // not while already growing back
        }

        /// <summary>Picked up while tiny: you grow back to your size (the shrink's own grow-back).</summary>
        private void EndShrinkWhenHeld()
        {
            var b = _shrinkBuff;
            if (b == null || !_shrunk) return;
            bool held = false;
            foreach (var kv in Plugin_Active.Poses) if (kv.Key != null && kv.Value != Pose.Free) { held = true; break; }
            if (!held) return;
            float left = b.duration - b.elapsed;
            if (left > 1.2f) { b.duration = b.elapsed + 1.2f; Log.LogInfo("[Punish] picked up: growing back"); }
        }

        private IEnumerator ShrinkPlayer(PlayerDriver player)
        {
            _shrunk = true;
            ShrunkNow = true;
            float dur = Mathf.Max(60f, _shrinkSeconds.Value);
            try
            {
                _shrinkBuff = new PlayerBuffTemplates.TemporaryShrinkBuff("lfpoke_punish_shrink", dur, Mathf.Clamp(_shrinkAmount.Value, 0.1f, 0.95f), increaseSpeed: false);
                player.buffManager.AddBuff(_shrinkBuff);
                player.playerSFX.PlayShrinkParticlesSFX();
                Log.LogInfo($"[Punish] you are tiny for {dur:F0} s");
            }
            catch (Exception e) { Log.LogWarning("[Punish] shrink: " + e.Message); _shrunk = false; ShrunkNow = false; yield break; }
            // Tiny: the character controller's step height must shrink too, or Unity refuses to move you at all
            // ("Step Offset must be less or equal to scaled Height + scaled Radius * 2").
            var cc = player.controller != null ? player.controller.m_CharacterController : null;
            float step0 = cc != null ? cc.stepOffset : 0f;
            // Until the shrink is over: touching anyone keeps you tiny (see ExtendShrink).
            while (player != null && _shrinkBuff != null && _shrinkBuff.elapsed < _shrinkBuff.duration)
            {
                if (cc != null)
                {
                    float sc = Mathf.Max(0.01f, player.playerScale.GetModifiedValue);
                    float max = (cc.height + cc.radius * 2f) * sc * 0.9f;
                    cc.stepOffset = Mathf.Min(step0 * sc, max);
                }
                yield return null;
            }
            yield return new WaitForSeconds(0.2f);
            if (cc != null) cc.stepOffset = step0;
            _shrinkBuff = null;
            _shrunk = false;
            ShrunkNow = false;
            Log.LogInfo("[Punish] you are back to normal size");
        }

        private void PlayGameSound(string name) => PlayGameSound(name, 1f);

        private void PlayGameSound(string name, float volume)
        {
            if (string.IsNullOrWhiteSpace(name) || AudioManager.Instance == null) return;
            if (!Enum.TryParse(name.Trim(), true, out SoundType type)) { Log.LogWarning($"Unknown SoundType '{name}'"); return; }
            AudioClip clip;
            try { clip = AudioManager.Instance.GetRandomAudioClip(type); } catch { return; }
            if (clip == null) return;
            if (_sfxAudio == null) { _sfxAudio = gameObject.AddComponent<AudioSource>(); _sfxAudio.playOnAwake = false; _sfxAudio.spatialBlend = 0f; }
            // Game SFX are mastered loud; the game itself plays e.g. UIReject at 0.1 volume, 0.9 pitch.
            _sfxAudio.pitch = UnityEngine.Random.Range(0.85f, 0.95f);
            _sfxAudio.PlayOneShot(clip, _touchVolume.Value * 0.2f * Mathf.Clamp(volume, 0.1f, 3f));
        }

        /// <summary>
        /// False when the level-select UI was hidden with its eye button (the dialogue box is hidden
        /// then, only the text's start sound would be heard).
        /// </summary>
        private static bool DialogueVisible(DialogueManager dm)
        {
            try
            {
                var ls = LevelSelect.Instance;
                if (ls == null || ls.canvas == null || ls.hideCanvas == null) return true;
                bool hiddenByEye = !ls.canvas.enabled && ls.hideCanvas.enabled;
                return !hiddenByEye;
            }
            catch { return true; }
        }

        private readonly Dictionary<Giantess, float> _lastTouch = new Dictionary<Giantess, float>();

        // Last line key said per character, so the same line is never repeated back to back.
        private readonly Dictionary<CharacterType, string> _lastLine = new Dictionary<CharacterType, string>();

        private Lines.Line PickLine(Giantess g, Lines.Line[] set)
        {
            var ch = g.dialogue != null ? g.dialogue.character : CharacterType.None;
            _lastLine.TryGetValue(ch, out var last);
            var pool = set.Where(l => l.key != last).ToArray();
            if (pool.Length == 0) pool = set;
            var line = pool[UnityEngine.Random.Range(0, pool.Length)];
            _lastLine[ch] = line.key;
            return line;
        }

        /// <summary>Queue one existing Akipo line (game dialogue box; LFTTS voices it).</summary>
        // ---------------------------------------------------------------- the Twins lose you (AFK, out of sight)

        private Vector3 _afkPos;
        private Quaternion _afkRot;
        private float _afkSince = -1f, _nextLostCheck, _lostCooldownUntil;
        private bool _lostSaid, _waitingReturn;

        private static readonly (CharacterType who, string key, DialogueExpression e)[] TwinsWelcome =
        {
            (CharacterType.RedTwin, "REDTWIN_DIALOGUE_GREETINGS_A_9", DialogueExpression.Smug),
            (CharacterType.BlueTwin, "BLUETWIN_DIALOGUE_IDLE_INSIDEBUILDING_2_1", DialogueExpression.NeutralTilt),
            (CharacterType.BlueTwin, "BLUETWIN_DIALOGUE_GREETINGS_A_7", DialogueExpression.OpenSmile),
        };

        /// <summary>After they lost you: once one of them sees you again, she says so.</summary>
        private void CheckReturn(Camera cam)
        {
            if (cam == null) return;
            foreach (var g in AllGiantesses())
            {
                if (g.dialogue == null || (g.dialogue.character != CharacterType.RedTwin && g.dialogue.character != CharacterType.BlueTwin)) continue;
                if (!Sees(g, cam.transform.position)) continue;
                var dm = DialogueManager.Instance;
                if (dm == null || dm.IsInProgress) return;
                var w = TwinsWelcome[UnityEngine.Random.Range(0, TwinsWelcome.Length)];
                dm.AddDialgoue(new DialogueExpressionAndText(w.who, w.e, w.key));
                _waitingReturn = false;
                Log.LogInfo($"[Lost] found you again: {w.key}");
                return;
            }
        }

        /// <summary>Lobby: you stand still for a while where the Twins can't see you – they wonder where you went.</summary>
        private void WatchTwinsLostYou()
        {
            if (!_twinsLost.Value) return;
            var setup = SetupManager.Instance; var pl = PlayerDriver.LocalPlayer;
            if (setup == null || !setup.isLobby || pl == null || SceneLoader.InSceneTransition) { _afkSince = -1f; return; }
            var cam = Camera.main;
            Vector3 pos = pl.transform.position; Quaternion rot = cam != null ? cam.transform.rotation : Quaternion.identity;
            bool active = _afkSince < 0f || (pos - _afkPos).sqrMagnitude > 0.0004f || Quaternion.Angle(rot, _afkRot) > 1f
                          || Input.anyKey || Input.GetMouseButton(0) || Input.GetMouseButton(1);
            if (active) { _afkSince = Time.time; _afkPos = pos; _afkRot = rot; _lostSaid = false; }
            if (_waitingReturn && Time.time >= _nextLostCheck) { _nextLostCheck = Time.time + 0.5f; CheckReturn(cam); }
            if (active) return;
            if (_lostSaid || Time.time < _lostCooldownUntil || Time.time - _afkSince < _afkSeconds.Value || Time.time < _nextLostCheck) return;
            _nextLostCheck = Time.time + 1f;
            Giantess red = null, blue = null;
            foreach (var g in AllGiantesses())
            {
                if (g.dialogue == null) continue;
                if (g.dialogue.character == CharacterType.RedTwin) red = g;
                else if (g.dialogue.character == CharacterType.BlueTwin) blue = g;
            }
            if (red == null || blue == null || cam == null) return;
            if (Sees(red, cam.transform.position) || Sees(blue, cam.transform.position)) return;
            var dm = DialogueManager.Instance;
            if (dm == null || dm.IsInProgress) return;
            _lostSaid = true;
            _waitingReturn = true;
            _lostCooldownUntil = Time.time + 300f;
            if (UnityEngine.Random.value < 0.5f)
            {
                dm.AddDialgoue(new DialogueExpressionAndText(CharacterType.BlueTwin, DialogueExpression.NeutralTilt, "BLUETWIN_DIALOGUE_TITLE_RANDOM_22_1"));
                dm.AddDialgoue(new DialogueExpressionAndText(CharacterType.RedTwin, DialogueExpression.Shocked, "BLUETWIN_DIALOGUE_TITLE_RANDOM_22_2_B"));
            }
            else dm.AddDialgoue(new DialogueExpressionAndText(CharacterType.RedTwin, DialogueExpression.NeutralTilt, "REDTWIN_DIALOGUE_TITLE_RANDOM_17_1"));
            Log.LogInfo("[Lost] the Twins can't see you – where did the small one go?");
        }

        /// <summary>Can she see this point: nothing but characters (or you) between her head and it?</summary>
        private static bool Sees(Giantess g, Vector3 target)
        {
            try
            {
                var head = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null;
                Vector3 from = head != null ? head.position : g.transform.position + Vector3.up * g.scale * 25f;
                Vector3 d = target - from; float dist = d.magnitude;
                if (dist < 0.01f) return true;
                foreach (var h in Physics.RaycastAll(from, d / dist, dist, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (h.collider == null) continue;
                    if (h.collider.GetComponentInParent<Giantess>() != null) continue;      // the characters themselves
                    if (h.collider.GetComponentInParent<PlayerDriver>() != null) continue;  // you
                    return false;   // a wall, a house, a tree…
                }
                return true;
            }
            catch { return true; }
        }

        // ---------------------------------------------------------------- Red's jealousy (headpats only)

        private static Lines.Line RL(string k, DialogueExpression e) => new Lines.Line(k, e);
        private static readonly Lines.Line[] RedJealous =
        {
            RL("REDTWIN_DIALOGUE_WALKING_WARN_DEATH_6_3_B", DialogueExpression.NeutralTilt),
            RL("REDTWIN_DIALOGUE_IDLE_STARING_4", DialogueExpression.Smug),
            RL("REDTWIN_DIALOGUE_IDLE_INSIDEBUILDING_1_1", DialogueExpression.NeutralTilt),
        };
        private static readonly Lines.Line RedCutie = RL("REDTWIN_DIALOGUE_WALKING_WARN_DEATH_6_4", DialogueExpression.Smug);
        private static readonly Lines.Line[] RedWelcomeBack =
        {
            RL("REDTWIN_DIALOGUE_HOUSE_SURVIVED_NORMAL_REPEAT_3_2", DialogueExpression.Smug),
            RL("REDTWIN_DIALOGUE_WALKING_WARN_SURVIVE_5_1", DialogueExpression.Glowing),
        };

        private readonly List<float> _othersPats = new List<float>();
        private float _redJealousAt = -999f, _redNextJealous = -999f, _nextBlueHair = -999f;
        private bool _blueMostPatted;

        /// <summary>Headpats for Blue make Red jealous; patting Red after that gets a welcome back.</summary>
        private void RedJealousy(Giantess patted)
        {
            if (!_jealousy.Value || patted == null || patted.dialogue == null) return;
            var red = AllGiantesses().FirstOrDefault(x => x.dialogue != null && x.dialogue.character == CharacterType.RedTwin);
            if (red == null) return;
            if (patted == red)
            {
                _othersPats.Clear();
                if (Time.time - _redJealousAt < 120f)
                {
                    _redJealousAt = -999f;
                    StartCoroutine(SayAfter(red, RedWelcomeBack[UnityEngine.Random.Range(0, RedWelcomeBack.Length)]));
                }
                else if (Time.time >= _nextBlueHair && UnityEngine.Random.value < 0.07f)
                {
                    // Patting Red's hair: Blue rolls her eyes.
                    var blue = AllGiantesses().FirstOrDefault(x => x.dialogue != null && x.dialogue.character == CharacterType.BlueTwin);
                    if (blue != null)
                    {
                        _nextBlueHair = Time.time + 300f;
                        StartCoroutine(SayAfter(blue, RL("REDTWIN_DIALOGUE_LEVELSTART_DAWN_REPEAT100_1_B", DialogueExpression.NeutralTilt)));
                    }
                }
                return;
            }
            if (patted.dialogue.character != CharacterType.BlueTwin) return;   // only her sister counts
            _othersPats.Add(Time.time);
            _othersPats.RemoveAll(t => Time.time - t > 20f);
            _blueMostPatted = patted.dialogue.character == CharacterType.BlueTwin;
            if (_othersPats.Count < 3 || Time.time < _redNextJealous) return;
            _othersPats.Clear();
            _redNextJealous = Time.time + 60f;
            _redJealousAt = Time.time;
            var line = UnityEngine.Random.value < 0.4f ? RedCutie : RedJealous[UnityEngine.Random.Range(0, RedJealous.Length)];
            StartCoroutine(SayAfter(red, line));
        }

        private float _nextRedToes = -999f;

        /// <summary>Tickling Blue's soles: now and then Red teases her sister about it.</summary>
        private void MaybeRedToes(Giantess tickled)
        {
            if (!_jealousy.Value || tickled?.dialogue == null || tickled.dialogue.character != CharacterType.BlueTwin) return;
            if (Time.time < _nextRedToes || UnityEngine.Random.value > 0.15f) return;
            var red = AllGiantesses().FirstOrDefault(x => x.dialogue != null && x.dialogue.character == CharacterType.RedTwin);
            if (red == null) return;
            _nextRedToes = Time.time + 90f;
            StartCoroutine(SayAfter(red, RL("BLUETWIN_DIALOGUE_GROW_END_4_R", DialogueExpression.Smug)));
        }

        /// <summary>Her line once the current dialogue is over (it may be the patted one's answer).</summary>
        private IEnumerator SayAfter(Giantess g, Lines.Line line)
        {
            yield return new WaitForSeconds(0.6f);
            float until = Time.time + 8f;
            var dm = DialogueManager.Instance;
            while (dm != null && dm.IsInProgress && Time.time < until) yield return null;
            if (g == null || dm == null || dm.IsInProgress) yield break;
            if (!_talkHidden.Value && !DialogueVisible(dm)) yield break;
            dm.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, line.expression, line.key));
            _nextTalk = Time.time + _talkCooldown.Value;
            Log.LogInfo($"[Jealous] {line.key}");
        }

        private float _nextStrokeTalk, _nextWhyStop;

        private static readonly Dictionary<CharacterType, Lines.Line[]> WhyStop = new Dictionary<CharacterType, Lines.Line[]>
        {
            // Akipo only: a shy little "Can we continue?" (the Twins have no line that fits).
            { CharacterType.Akipo, new[] { RL("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_Q_C", DialogueExpression.Sad) } },
        };

        /// <summary>
        /// She was dozing off under your headpats and you stopped: after a moment she looks a little sad and
        /// disappointed (everyone); Akipo also asks whether you can go on.
        /// </summary>
        private IEnumerator WhyDidYouStop(Giantess g)
        {
            if (g == null || g.dialogue == null) yield break;
            float asked = Time.time;
            yield return new WaitForSeconds(6.3f + UnityEngine.Random.Range(0.3f, 1.2f));   // she dozes on a while before she notices
            if (g == null || _strokeG != null || _wokenAt > asked) yield break;   // you went on (or poked her awake)
            _nextWhyStop = Time.time + 45f;
            var ex = g.expressionManager;
            try { ex.eyeOverride.SetBehaviour(ExpressionEnum.Sad); ex.mouthOverride.SetBehaviour(ExpressionEnum.Sad); _sadG = g; } catch { }
            var dm = DialogueManager.Instance;
            if (WhyStop.TryGetValue(g.dialogue.character, out var lines) && dm != null && !dm.IsInProgress && (_talkHidden.Value || DialogueVisible(dm)))
            {
                var line = lines[UnityEngine.Random.Range(0, lines.Length)];
                dm.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, line.expression, line.key));
                _nextTalk = Time.time + _talkCooldown.Value;
                Log.LogInfo($"[Stroke] why did you stop: {line.key}");
            }
            // A sad little look for a few seconds – unless you pat her again.
            float until = Time.time + 4f;
            while (g != null && _strokeG != g && Time.time < until) yield return null;
            if (_sadG == g) { try { if (g != null) { ex.eyeOverride.ClearBehaviour(); ex.mouthOverride.ClearBehaviour(); } } catch { } _sadG = null; }
        }

        private Giantess _sadG, _dozeG;

        private IEnumerator EndDozeFace(Giantess g)
        {
            yield return new WaitForSeconds(6f);
            if (g != null && _strokeG != g && _dozeG == g)
            {
                DozeFace(g, false);
                // she wakes to find you stopped: sad eyes
                try
                {
                    g.expressionManager.eyeOverride.SetEvent("sad eyes");
                    if (!_moods.TryGetValue(g, out var sm)) _moods[g] = sm = new Mood();
                    sm.showing = true; sm.clearAt = Time.time + _reactionSeconds.Value * 2f;
                }
                catch { }
            }
        }

        /// <summary>Poked (or tickled) while she dozes: she is wide awake at once.</summary>
        /// <summary>You stopped patting (she wasn't asleep): a moment later, sad eyes.</summary>
        private IEnumerator SadEyesAfterStop(Giantess g)
        {
            yield return new WaitForSeconds(2.2f);
            if (g == null || _strokeG == g || InGrace(g)) yield break;   // you went on
            try
            {
                g.expressionManager.eyeOverride.SetEvent("sad eyes");
                if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
                m.showing = true; m.clearAt = Time.time + _reactionSeconds.Value * 2f;
            }
            catch { }
        }

        private float _wokenAt = -1f, _dozeSeen, _gentleSince = -1f;
        private bool _pauseFaced;
        private bool Dozing => _leanBoost >= 0.5f && _gentleSince > 0f && Time.time - _gentleSince >= 5f;

        private void WakeUp(Giantess g)
        {
            if (g == null || _dozeG != g) return;
            DozeFace(g, false);
            _leanBoost = 0f; _wokenAt = Time.time; _gentleSince = -1f;
            if (_graceG == g) _graceG = null;
        }

        /// <summary>Dozing under slow headpats: eyes closed and a closed, content smile (not the open happy mouth).</summary>
        private void DozeFace(Giantess g, bool dozing)
        {
            if (g == null) return;
            try
            {
                var ex = g.expressionManager;
                bool akipo = IsAkipo(g);
                if (dozing)
                {
                    // Eyes stay closed while she dozes (a behaviour: a pause in the stroking doesn't open them).
                    ex.eyeOverride.SetBehaviour("happy eyes");
                    if (akipo) { ex.mouthOverride.ClearEvent(); ex.mouthOverride.SetBehaviour(ExpressionEnum.MouthSmile); }   // her happy mouth is wide open
                    _dozeG = g;
                }
                else if (_dozeG == g) { ex.eyeOverride.ClearBehaviour(); if (akipo) ex.mouthOverride.ClearBehaviour(); _dozeG = null; }
            }
            catch { }
        }

        /// <summary>You pat her again while she looks sad: she lights up right away.</summary>
        private void CheerUp(Giantess g)
        {
            if (g == null || _sadG != g) return;
            _sadG = null;
            try
            {
                g.expressionManager.eyeOverride.ClearBehaviour();
                g.expressionManager.mouthOverride.ClearBehaviour();
                g.expressionManager.eyeOverride.SetEvent("happy eyes");
                g.expressionManager.mouthOverride.SetEvent("happy mouth");
                if (_moods.TryGetValue(g, out var m)) { m.showing = true; m.clearAt = Time.time + _reactionSeconds.Value * 1.5f; }
            }
            catch { }
        }

        private static readonly Dictionary<string, (float chance, (CharacterType who, DialogueExpression e, string key)[] lines)> FollowUps
            = new Dictionary<string, (float, (CharacterType, DialogueExpression, string)[])>
        {
            { "AKIPO_DIALOGUE_HOUSE_START_REPEAT_3_1", (0.7f, new[] {
                (CharacterType.Akipo, DialogueExpression.Smug, "AKIPO_DIALOGUE_HOUSE_START_REPEAT_3_2") }) },
            // Tiny and bugging Red: she winds up… and melts, because you are so tiny.
            { "REDTWIN_DIALOGUE_STATUE_WARNING_REPEAT_3_1", (1f, new[] {
                (CharacterType.RedTwin, DialogueExpression.Sad, "REDTWIN_DIALOGUE_STATUE_WARNING_REPEAT_3_2"),
                (CharacterType.RedTwin, DialogueExpression.Frown, "REDTWIN_DIALOGUE_STATUE_WARNING_REPEAT_3_3") }) },
            { "REDTWIN_DIALOGUE_ATTACK_STOMP_DODGE_2_2", (0.4f, new[] {
                (CharacterType.RedTwin, DialogueExpression.Glowing, "REDTWIN_DIALOGUE_ATTACK_STOMP_DODGE_2_3") }) },
            // Blue thinks it's dust on her chest; Red teases, Blue snaps back.
            { "BLUETWIN_DIALOGUE_TITLE_RANDOM_15_1", (0.5f, new[] {
                (CharacterType.RedTwin, DialogueExpression.Smug, "BLUETWIN_DIALOGUE_TITLE_RANDOM_15_2_R"),
                (CharacterType.BlueTwin, DialogueExpression.Angry, "BLUETWIN_DIALOGUE_TITLE_RANDOM_15_3") }) },
            // Blue worries about her outfit; Red reassures (and teases), Blue agrees.
            { "BLUETWIN_DIALOGUE_TITLE_RANDOM_21_1", (0.5f, new[] {
                (CharacterType.RedTwin, DialogueExpression.OpenSmile, "BLUETWIN_DIALOGUE_TITLE_RANDOM_21_2_B"),
                (CharacterType.RedTwin, DialogueExpression.Smug, "BLUETWIN_DIALOGUE_TITLE_RANDOM_21_3_B"),
                (CharacterType.BlueTwin, DialogueExpression.OpenSmile, "BLUETWIN_DIALOGUE_TITLE_RANDOM_21_4") }) },
        };

        private static readonly HashSet<string> RareLines = new HashSet<string> { "REDTWIN_DIALOGUE_QUESTION_KEEPUP_A_1_5", "REDTWIN_DIALOGUE_LEVELSTART_LONGDAY_REPEAT100_1_1" };

        private void Say(Giantess g, Lines.Line[] set, bool force)
        {
            if (!_talk.Value || set == null || set.Length == 0) return;
            if (g.dialogue == null || Lines.For(g.dialogue.character) == null) return;
            var dm = DialogueManager.Instance;
            // First touch after a quiet moment always gets an answer, otherwise it feels like nothing happened.
            bool first = !_lastTouch.TryGetValue(g, out float lastT) || Time.time - lastT > 8f;
            _lastTouch[g] = Time.time;
            if (dm == null || dm.IsInProgress) return;
            if (!_talkHidden.Value && !DialogueVisible(dm))
            {
                if (_debug.Value) Log.LogInfo("[Talk] skipped: dialogue box hidden");
                return;
            }
            if (!first && Time.time < _nextTalk) return;
            // Stroking: a line now and then, not with every stroke – and none while she dozes under slow headpats.
            if (_strokeG != null && Time.time < _nextStrokeTalk) return;
            if (_strokeG != null && !_strokeFace && !_strokeFoot && _leanBoost >= 0.5f) return;
            if (!first && !force && UnityEngine.Random.value > _talkChance.Value) return;
            var line = PickLine(g, set);
            // A few lines are kept rare: usually another one is picked instead.
            for (int r = 0; r < 4 && RareLines.Contains(line.key) && UnityEngine.Random.value > 0.2f; r++) line = PickLine(g, set);
            dm.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, line.expression, line.key));
            // Lines that open a little Twins exchange in the game: sometimes the rest of it follows.
            if (FollowUps.TryGetValue(line.key, out var fu) && UnityEngine.Random.value < fu.chance)
                foreach (var f in fu.lines) dm.AddDialgoue(new DialogueExpressionAndText(f.who, f.e, f.key));
            // Red's "perfectly acceptable addiction" sometimes gets her own follow-up.
            if (line.key == "BLUETWIN_DIALOGUE_GROW_END_27_3_R" && UnityEngine.Random.value < 0.2f)
                dm.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, DialogueExpression.Laugh, "REDTWIN_DIALOGUE_LEVELSTART_DAWN_FIRST_2_3"));
            if (line.key == "REDTWIN_DIALOGUE_QUESTION_KEEPUP_A_1_5" && UnityEngine.Random.value < 0.4f)
                dm.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, DialogueExpression.Glowing, "REDTWIN_DIALOGUE_QUESTION_KEEPUP_A_1_6"));
            if (line.key == "BLUETWIN_DIALOGUE_GROW_END_9_R" && UnityEngine.Random.value < 0.4f)
                dm.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, DialogueExpression.Smug, "REDTWIN_DIALOGUE_LEVELSTART_DAWN_REPEAT50_1_2"));
            _nextTalk = Time.time + _talkCooldown.Value;
            if (_strokeG != null) _nextStrokeTalk = Time.time + 10f;
            Log.LogInfo($"[Talk] {line.key}");
        }

        private void PlayFolder(int key)
        {
            if (_clips.TryGetValue(key, out var list) && list.Count > 0)
            {
                _audio.Stop();
                _audio.clip = list[UnityEngine.Random.Range(0, list.Count)];
                _audio.volume = _volume.Value;
                _audio.Play();
            }
        }

        private void PlaySound(int lvl)
        {
            // Use the closest lower level that has sounds.
            for (int l = lvl; l >= 0; l--)
            {
                if (_clips.TryGetValue(l, out var list) && list.Count > 0)
                {
                    _audio.Stop();
                    _audio.clip = list[UnityEngine.Random.Range(0, list.Count)];
                    _audio.volume = _volume.Value;
                    _audio.Play();
                    return;
                }
            }
        }

        private IEnumerator LoadSounds()
        {
            string root = Path.Combine(Plugin.Dir, "sounds");
            if (!Directory.Exists(root)) { Log.LogInfo($"No sounds folder ({root}), poking is silent."); yield break; }
            var folders = Enumerable.Range(0, Reactions.Length).Select(i => (i, "level" + i)).Append((HeadpatKey, "headpat")).Append((TouchKey, "touch")).Append((PatKey, "pat")).Append((BoobKey, "boob")).Append((TickleKey, "tickle")).Append((FootKey, "foot")).Append((SlapKey, "slap")).Append((SqueakKey, "squeak"));
            foreach (var (lvl, name) in folders)
            {
                string dir = Path.Combine(root, name);
                if (!Directory.Exists(dir)) continue;
                var list = new List<AudioClip>();
                foreach (var file in Directory.GetFiles(dir))
                {
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    AudioType type = ext == ".ogg" ? AudioType.OGGVORBIS : ext == ".wav" ? AudioType.WAV : AudioType.UNKNOWN;
                    if (type == AudioType.UNKNOWN) continue;
                    using (var req = UnityWebRequestMultimedia.GetAudioClip(new Uri(file).AbsoluteUri, type))
                    {
                        yield return req.SendWebRequest();
                        if (req.result == UnityWebRequest.Result.Success) list.Add(DownloadHandlerAudioClip.GetContent(req));
                        else Log.LogWarning($"Sound load failed: {file}: {req.error}");
                    }
                }
                if (_clips.TryGetValue(lvl, out var existing)) existing.AddRange(list); else _clips[lvl] = list;   // keep clips captured meanwhile (cauldron)
                Log.LogInfo($"{name}: {list.Count} sound(s)");
            }
        }
    }

    /// <summary>Which pose she is in: decides what can be touched.</summary>
    internal enum Pose { Free, Hold, Hug, Lap, Massage }

    internal static class Plugin_Active
    {
        internal static int HeldFrame = -100;   // last frame a grab behaviour ran (the player is in someone's hand)
        internal static readonly Dictionary<Giantess, Pose> Poses = new Dictionary<Giantess, Pose>();
        internal static readonly Dictionary<Giantess, int> PoseFrame = new Dictionary<Giantess, int>();
        // Giantesses currently holding the player and following the mouse -> last frame seen.
        internal static readonly Dictionary<Giantess, int> Map = new Dictionary<Giantess, int>();
    }

    internal static class Patches
    {
        /// <summary>
        /// Lobby: "E" is shared by the pickup (CallGiantess) and climbing (GrabFoot). While you aim at a
        /// grabbable spot on her foot/leg, the pickup steps aside so "E" climbs; aim elsewhere to be picked up.
        /// </summary>
        /// <summary>Lobby, not climbing yet: the mod handles "E" on her foot (tap = climb, hold = pickup).</summary>
        /// <summary>
        /// Lobby, aiming at her foot: one steady prompt for the shared "E" (tap = climb, hold = call/pickup)
        /// instead of the climb and call prompts taking turns.
        /// </summary>
        [HarmonyPostfix, HarmonyPatch(typeof(InteractionDriver), nameof(InteractionDriver.GetTargetItemPrompt))]
        private static void FootPrompt(ref string __result)
        {
            try
            {
                var setup = SetupManager.Instance; var player = PlayerDriver.LocalPlayer;
                if (setup == null || !setup.isLobby || player == null || player.footGrabbed || !PokeRunner.ClimbActive) return;
                if (PokeRunner.AimedFoot == null || Time.time - PokeRunner.AimedFootTime > 0.3f) return;
                string key = PokeRunner.AimedFoot.GetMainInteractKeyString(player);
                __result = Localization.CreateButtonPromptText(key, "GAMEPLAY_FOOT_GRAB") + "\n" + Localization.CreateButtonHoldPromptText(key, "GAMEPLAY_CALL");
            }
            catch { }
        }

        /// <summary>Show the game's pointing / open-hand cursor while you aim at a spot of her you can poke / stroke.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(InteractionDriver), nameof(InteractionDriver.GetInteractableType))]
        private static void HoverCursor(ref InteractableType __result)
        {
            if (__result == InteractableType.None && PokeRunner.HoverIcon != InteractableType.None) __result = PokeRunner.HoverIcon;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GrabFoot), nameof(GrabFoot.CanMainInteract))]
        private static void TakeOverFirstGrab(GrabFoot __instance, PlayerDriver player, ref bool __result)
        {
            var setupL = SetupManager.Instance;
            if (setupL != null && setupL.isLobby && !PokeRunner.ClimbActive) { __result = false; return; }   // no perk: no climbing in the lobby
            if (!__result || !PokeRunner.LobbyClimbing || PokeRunner.ClimbBypass) return;
            var setup = SetupManager.Instance;
            if (setup == null || !setup.isLobby || player == null || player.footGrabbed) return;
            PokeRunner.AimedFoot = __instance;
            PokeRunner.AimedFootFrame = Time.frameCount;
            PokeRunner.AimedFootTime = Time.time;
            __result = false;
        }

        /// <summary>
        /// The lobby computes an invalid (NaN) growth scale. The game's growth uses it for the end size, which
        /// made her size NaN (crash). Keep it valid in the lobby: 10% of her size per stage step, bar size 100.
        /// </summary>
        /// <summary>
        /// When the game's growth finishes in the lobby, the AI would pick a random next behaviour (walking etc.,
        /// which need level paths the lobby doesn't have). Go straight back to her lobby behaviour instead.
        /// </summary>
        /// <summary>The game re-applies her collider strength now and then: keep full strength while she is grown.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(ArmatureCollider), nameof(ArmatureCollider.SetCapsuleProperties))]
        private static void KeepGrownStrength(ArmatureCollider __instance, Giantess giantess)
        {
            if (!PokeRunner._destroyWhenGrown || !PokeRunner.IsGrown(giantess) || !PokeRunner.FootClimberPerk()) return;
            __instance.movementCapsuleProps = new ArmatureCollider.CapsuleProperties(1f, 1f, 5f, 5f);
            __instance.stepCapsuleProps = new ArmatureCollider.CapsuleProperties(4f, 20f, 5f, 1f);
            __instance.stepLightCapsuleProps = new ArmatureCollider.CapsuleProperties(2f, 10f, 5f, 1f);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.OnCustomAnimatorIK))]
        private static bool CrawlInPlace(GiantessAI __instance)
        {
            var g = __instance.giantess;
            if (g == null || !PokeRunner.Crawling.Contains(g)) return true;
            try { if (PokeRunner.CrawlSpot.TryGetValue(g, out var spot)) g.SetPosition(spot); } catch { }
            return true;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.TransitionUpdate))]
        private static bool BackToLobbyAfterGrow(GiantessAI __instance)
        {
            try
            {
                var g = __instance.giantess;
                var cur = __instance.currentBehaviour;
                if (g == null || !(cur is GiantessBehaviourGrow) || __instance.nextBehaviourQueue.behaviour != null) return true;
                if (SetupManager.Instance == null || !SetupManager.Instance.isLobby) return true;
                if (!PokeRunner.LobbyBehaviour.TryGetValue(g, out var lobby) || lobby == null) return true;
                if (!cur.IsDone(__instance)) return true;
                cur.BehaviourEnd(__instance);
                __instance.previousBehaviour = cur;
                __instance.currentBehaviour = lobby;
                lobby.BehaviourStart(__instance);
                return false;
            }
            catch { return true; }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Giantess), nameof(Giantess.UpdateGiantessValues))]
        private static void KeepGrowthValuesValid(Giantess __instance)
        {
            var setup = SetupManager.Instance;
            if (setup == null || !setup.isLobby || __instance == null) return;
            if (float.IsNaN(__instance.scale) || __instance.scale <= 0f) return;
            if (float.IsNaN(__instance.scaleExponentialScale) || __instance.scaleExponentialScale <= 0f)
                __instance.scaleExponentialScale = __instance.scale * 0.1f;
            var gr = __instance.growth;
            if (gr != null && !(gr.growthMaxCharge > 0f)) gr.growthMaxCharge = 100f;
        }

        /// <summary>Lobby: every climbing step on her foot/leg fills her growth bar a bit.</summary>
        // Climbing shrunk: the game keeps you half a metre off her skin whatever your size – too far for tiny arms. Scale it with you.
        [HarmonyPrefix, HarmonyPatch(typeof(GrabFoot), "GetOffsetedPosition")]
        static bool ClimbOffsetShrunk(Unity.Mathematics.float3 position, Unity.Mathematics.float3 normal, ref Vector3 __result)
        {
            if (!PokeRunner.ShrunkNow) return true;
            float k = 0.5f * ShrunkClimbK();
            __result = (Vector3)position + (Vector3)normal * k;
            return false;
        }

        // Her outfit changed (clothes, skirt, shoes, legwear, accessories, mesh repair): what we cached about her is looked up again.
        [HarmonyPostfix]
        [HarmonyPatch(typeof(GiantessVariation), nameof(GiantessVariation.SelectNewOutfitVariation))]
        [HarmonyPatch(typeof(GiantessVariation), nameof(GiantessVariation.SelectNewSkirtVariation))]
        [HarmonyPatch(typeof(GiantessVariation), nameof(GiantessVariation.SelectNewShoeVariation))]
        [HarmonyPatch(typeof(GiantessVariation), nameof(GiantessVariation.SelectNewSkinVariation))]
        [HarmonyPatch(typeof(GiantessVariation), nameof(GiantessVariation.ToggleAccessoryString))]
        [HarmonyPatch(typeof(GiantessVariation), nameof(GiantessVariation.RepairMeshes))]
        [HarmonyPatch(typeof(GiantessVariation), nameof(GiantessVariation.Setup))]
        static void OutfitChanged() { try { PokeRunner.ForgetOutfit(); } catch { } }

        private static float ShrunkClimbK()
        {
            try { var pl = PlayerDriver.LocalPlayer; return pl == null ? 1f : Mathf.Clamp(pl.playerScale.GetModifiedValue, 0.2f, 1f); } catch { return 1f; }
        }

        // Climbing shrunk: a hop reaches as far as a tiny climber's (the game's 3 m is for full size).
        [HarmonyPrefix, HarmonyPatch(typeof(GiantessFootGrabManager), nameof(GiantessFootGrabManager.CheckRaycast))]
        static void ClimbHopShrunk(ref float distance)
        {
            var pl = PlayerDriver.LocalPlayer;
            if (PokeRunner.ShrunkNow && pl != null && pl.footGrabbed) distance *= ShrunkClimbK();
        }

        // The hop starts from your last spot – also at the shrunk distance off her skin (the game uses 0.5 there too).
        [HarmonyPostfix, HarmonyPatch(typeof(GrabFoot), nameof(GrabFoot.UpdatePosition))]
        static void ClimbHopStartShrunk(GrabFoot __instance, PlayerDriver player)
        {
            if (!PokeRunner.ShrunkNow || player == null || __instance.previousTriangleIndex < 0) return;
            try
            {
                var t = __instance.giantess.footGrabManager.BarycentricToWorldValuesQuick(__instance.previousBaryCoords, __instance.previousTriangleIndex);
                player.originalPlayerPosition = (Vector3)t.position + (Vector3)t.normal * (0.5f * ShrunkClimbK());
            }
            catch { }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GrabFoot), nameof(GrabFoot.OnMainInteract))]
        private static void ClimbStep(GrabFoot __instance)
        {
            var setup = SetupManager.Instance;
            if (setup == null || !setup.isLobby || __instance == null || __instance.giantess == null) return;
            // (climbing itself doesn't charge; poking her thigh while climbing does)
        }

        [HarmonyPrefix, HarmonyPatch(typeof(CallGiantess), nameof(CallGiantess.CanMainInteract))]
        private static bool LetClimbWin(CallGiantess __instance, PlayerDriver player, ref bool __result)
        {
            var gg = __instance.giantessAI != null ? __instance.giantessAI.giantess : null;
            if (PokeRunner.IsGrown(gg) || (gg != null && PokeRunner.Crawling.Contains(gg))) { __result = false; return false; }   // grown: pickup would break the lobby
            if (!PokeRunner.ClimbActive || PokeRunner.LetClimbWinPaused) return true;
            try
            {
                var setup = SetupManager.Instance;
                if (setup == null || !setup.isLobby || player == null || player.footGrabbed) return true;
                var g = __instance.giantessAI != null ? __instance.giantessAI.giantess : null;
                if (g == null) return true;
                PokeRunner.ClimbBypass = true;
                try
                {
                    foreach (var gf in g.GetComponentsInChildren<GrabFoot>())
                        if (gf != null && gf.isActiveAndEnabled && gf.CanMainInteract(player)) { __result = false; return false; }
                }
                finally { PokeRunner.ClimbBypass = false; }
            }
            catch { }
            return true;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(CauldronCrafter), "Awake")]
        private static void CauldronAwake(CauldronCrafter __instance)
        {
            try { PokeRunner.CaptureCauldron(__instance); } catch (Exception e) { Plugin.Log.LogWarning("[Cauldron] " + e.Message); }
        }

        private static void Mark(Giantess g, Pose pose)
        {
            if (g == null) return;
            Plugin_Active.Poses[g] = pose;
            Plugin_Active.PoseFrame[g] = Time.frameCount;
            Mark(g);
        }

        private static void MarkIfLevelSelect(object behaviour, GiantessAI ai, Pose pose)
        {
            var st = Traverse.Create(behaviour).Field("state").GetValue();
            if (st != null && st.ToString() == "LevelSelect") Mark(ai?.giantess, pose);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GiantessBehaviourEventHugAkipo), nameof(GiantessBehaviourEventHugAkipo.BehaviourUpdate))]
        private static void HugPose(GiantessBehaviourEventHugAkipo __instance, GiantessAI giantessAI) => MarkIfLevelSelect(__instance, giantessAI, Pose.Hug);

        [HarmonyPostfix, HarmonyPatch(typeof(GiantessBehaviourEventLapAkipo), nameof(GiantessBehaviourEventLapAkipo.BehaviourUpdate))]
        private static void LapPose(GiantessBehaviourEventLapAkipo __instance, GiantessAI giantessAI) => MarkIfLevelSelect(__instance, giantessAI, Pose.Lap);

        [HarmonyPostfix, HarmonyPatch(typeof(GiantessBehaviourEventFootMassageAkipo), nameof(GiantessBehaviourEventFootMassageAkipo.BehaviourUpdate))]
        private static void MassagePose(GiantessBehaviourEventFootMassageAkipo __instance, GiantessAI giantessAI) => MarkIfLevelSelect(__instance, giantessAI, Pose.Massage);

        private static void Mark(Giantess g)
        {
            if (g == null) return;
            var tab = LevelSelectTabGiantess.Instance;
            if (tab != null && !tab.IsRecentCharacterSelected(g.dialogue.character)) return;
            Plugin_Active.Map[g] = Time.frameCount;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GiantessBehaviourGrabPlayer), nameof(GiantessBehaviourGrabPlayer.BehaviourUpdate))]
        private static void AkipoHold(GiantessBehaviourGrabPlayer __instance, GiantessAI giantessAI)
        {
            Plugin_Active.HeldFrame = Time.frameCount;   // in her hand (any stage: picking up, menus, …)
            if (__instance.state == GiantessBehaviourGrabPlayer.BehaviourState.LevelSelect) Mark(giantessAI.giantess, Pose.Hold);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(GiantessBehaviourGrabPlayerBackground), nameof(GiantessBehaviourGrabPlayerBackground.BehaviourUpdate))]
        private static void TwinsHold(GiantessBehaviourGrabPlayerBackground __instance, GiantessAI giantessAI)
        {
            Plugin_Active.HeldFrame = Time.frameCount;
            if (__instance.state == GiantessBehaviourGrabPlayerBackground.BehaviourState.LevelSelect) Mark(giantessAI.giantess, Pose.Hold);
        }
    }
}
