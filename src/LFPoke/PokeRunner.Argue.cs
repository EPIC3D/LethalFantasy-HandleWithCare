using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// She shakes her head ("no, no", ApplyWary; while she holds you, or when you walk about in the lobby) – and you nod: "yes, yes!" She shakes it harder and wider.
    /// Nodding: your view up and down, while you look around freely (not the cursor).
    /// </summary>
    public partial class PokeRunner
    {
        private const float ArgueWindow = 3f, ArgueSeconds = 2.6f;   // you may answer this long after her last "no"; how long she insists after each of your nods
        private const float ArgueYaw = 16f, ArgueHz = 1.05f, NoYaw = 4f, NoHz = 0.6f;
        private readonly SwingMeter _argNod = new SwingMeter(5f), _argShake = new SwingMeter(5f);
        private Giantess _argG; private float _argNoAt = -99f, _argUntil = -99f, _argW, _noPhase;

        private const float RoamNoQuiet = 10f; private float _roamNoQuiet = -99f, _roamYesQuiet = -99f;

        /// <summary>You walk about in the lobby: may she shake her head at your hand, or nod? Not while something else goes on between you.</summary>
        private bool RoamNoAllowed(Giantess g) => !TdAsleep(g) && PetYouFree(PlayerDriver.LocalPlayer) && _petG != g && _foursG != g && _massG != g && _askFor == AskFor.None && !_bArc && !BounceStuck && !(_sulkG == g && SulkOn());

        /// <summary>From ApplyWary: she is saying "no" now.</summary>
        private void ArgueNo(Giantess g) { if (_argG != g) { _argG = g; _argUntil = -99f; _argNod.Reset(); _argShake.Reset(); } _argNoAt = Time.time; }

        /// <summary>Every frame: do you nod against it? True = she insists.</summary>
        private bool Arguing()
        {
            var cam = Camera.main;
            bool on = _argG != null && cam != null && !_dropping && _strokeG == null && _chargeG == null && !Input.GetMouseButton(0) && !Input.GetMouseButton(1) && Time.timeScale > 0f
                      && Plugin_Active.Poses.TryGetValue(_argG, out Pose p) && (p != Pose.Free || RoamNoAllowed(_argG)) && Time.time - Mathf.Max(_argNoAt, _argUntil) < ArgueWindow;
            if (!on) { if (_argG != null) { _argG = null; _argUntil = -99f; _argNod.Reset(); _argShake.Reset(); } return false; }
            float x = cam.transform.eulerAngles.x, y = cam.transform.eulerAngles.y;
            if (Cursor.lockState != CursorLockMode.Locked) { _argNod.Reset(); _argShake.Reset(); return Time.time < _argUntil; }   // only while you look around freely: moving the cursor is no nod
            int nods = _argNod.Add(x), shakes = _argShake.Add(y);
            if (nods >= Swings && nods > shakes)
            {
                Log.LogInfo($"[Argue] {_argG.dialogue?.character}: you nod (up/down {nods}, left/right {shakes}) – no!");
                _argUntil = Time.time + ArgueSeconds;
                _argNod.Reset(); _argShake.Reset();
            }
            return Time.time < _argUntil;
        }

        /// <summary>Her "no" this frame, in degrees to the side (kn: how much of it is on).</summary>
        private float NoShake(float kn, bool insists)
        {
            _argW = Mathf.MoveTowards(_argW, insists ? 1f : 0f, Time.deltaTime * (insists ? 3f : 1.2f));
            float k = Mathf.SmoothStep(0f, 1f, _argW);
            _noPhase = Mathf.Repeat(_noPhase + Time.deltaTime * Mathf.Lerp(NoHz, ArgueHz, k), 1f);   // (a running phase: no jump when she speeds up)
            return Mathf.Lerp(NoYaw, ArgueYaw, k) * kn * Mathf.Sin(_noPhase * Mathf.PI * 2f);
        }
    }
}
