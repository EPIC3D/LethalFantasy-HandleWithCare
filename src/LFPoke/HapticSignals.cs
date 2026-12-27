namespace LFPoke
{
    /// <summary>
    /// What you can feel right now, for optional companion plugins (haptics). They read this class by reflection, so basic types only and no reference to this mod.
    /// It only says what happens and how strongly; what to make of it is theirs. The names are a contract: never rename or remove one, only add (a changed meaning: raise ApiVersion).
    /// A new scene takes the names that feel the same, so that a companion made before it goes on working.
    /// </summary>
    public static class HapticSignals
    {
        public const int ApiVersion = 1;

        // Continuous: 0..1, written every frame, 0 while nothing of the kind happens.
        /// <summary>Her stroking hand is on you.</summary>
        public static float HandOnYou;
        /// <summary>You are in her lap.</summary>
        public static float InLap;
        /// <summary>The hug in her lap: how closed.</summary>
        public static float Hug;
        /// <summary>Something of hers encloses you: how hard it presses on your left and right side.</summary>
        public static float PressLeft, PressRight;
        /// <summary>A growl, as loud as you hear it.</summary>
        public static float Growl;
        /// <summary>She carries you on her hands in a way the game itself knows nothing of.</summary>
        public static float Carried;

        /// <summary>Moments: name, strength 0..1, side (-1 left, 0 both, 1 right). Main thread. Every "…Begin" is followed by its "…End", also when the scene is cut short.</summary>
        public static event System.Action<string, float, float> Fired;

        private static bool _warned;
        internal static void Fire(string name, float strength = 1f, float side = 0f)
        {
            var f = Fired; if (f == null) return;
            try { f(name, strength < 0f ? 0f : strength > 1f ? 1f : strength, side); }
            catch (System.Exception e) { if (!_warned) { _warned = true; Plugin.Log.LogWarning("[Haptics] a listener failed (logged once): " + e); } }
        }

        internal static void Clear() => HandOnYou = InLap = Hug = PressLeft = PressRight = Growl = Carried = 0f;
    }
}
