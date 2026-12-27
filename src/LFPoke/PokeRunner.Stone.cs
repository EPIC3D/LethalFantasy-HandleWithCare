using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// The glowing stone in the lobby can be rubbed like a lamp, on the side with the rune, round and round it: its light grows, it flashes and changes colour; rubbed again (either way) it changes
    /// back. Against the clock, Akipo is small until midnight (PokeRunner.Tiny.cs); with the clock, she is as she always was: her own size, and whatever a potion does to her is over (growing is the potions' business: PokeRunner.Brew.cs, PokeRunner.Dip.cs). A lobby reload resets it. (E on it still opens the challenges.)
    /// </summary>
    public partial class PokeRunner
    {
        private const float StoneRub = 7f, StoneFade = 5f;      // seconds of rubbing until it turns; until the light has faded again
        private static readonly Color StoneBlue = new Color(0.35f, 2.43f, 11.98f), StoneAmber = new Color(11.98f, 3.4f, 0.5f), StoneGreen = new Color(1.2f, 9.5f, 1.4f);   // the stone's own glow; turned: small, growing

        private ConfigEntry<bool> _stoneOn;
        private void BindStone(ConfigFile cfg) => _stoneOn = cfg.Bind("Lobby", "Stone", true, "The glowing stone in the lobby reacts when you rub it.");

        private ChallengeStone _stone; private Collider _stoneCol; private Light _stoneLight; private float _stoneLook;
        private readonly List<Material> _stoneMats = new List<Material>();
        private bool _stoneOpen, _stoneUp, _stoneSpent, _stoneTouch, _handsStone;
        private int _stoneWay; private Color _stoneShown = StoneBlue; private float _stoneCharge, _stoneFlash, _stoneTint, _stoneMovedAt = -99f;
        private Vector3 _stoneLastP; private bool _stoneHasLast; private Transform _stoneRune; private Vector3 _stoneRuneAt; private float _stoneSpin, _stoneLogAt;   // spin: degrees a second round the rune, + = against the clock

        private void StoneFind()
        {
            if (_stone != null || Time.unscaledTime < _stoneLook) return;
            _stoneLook = Time.unscaledTime + 2f;
            StoneForget();
            if (!InLobbyNow) return;
            _stone = FindObjectOfType<ChallengeStone>();
            if (_stone == null) return;
            _stoneCol = _stone.GetComponentInParent<MeshCollider>();
            if (_stoneCol == null) _stoneCol = _stone.GetComponent<Collider>();
            var root = _stone.transform.parent != null ? _stone.transform.parent : _stone.transform;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (_stone.centerTransform != null && r.transform.IsChildOf(_stone.centerTransform)) continue;   // (the things circling it)
                var ms = r.sharedMaterials; bool any = false;
                for (int i = 0; i < ms.Length; i++)
                    if (ms[i] != null && ms[i].name.StartsWith("FantasyForest_Emission", System.StringComparison.Ordinal) && ms[i].HasProperty("_EmissionColor"))
                    {   // a copy of its own: other rocks and crystals share this material
                        ms[i] = new Material(ms[i]); _stoneMats.Add(ms[i]); any = true;
                        var mf = r.GetComponent<MeshFilter>(); var mesh = mf != null ? mf.sharedMesh : null;
                        if (_stoneRune == null && mesh != null && i < mesh.subMeshCount)
                        {   // the rune: flat, on the stone's +z side; the middle of its loop lies above the middle of the whole sign (the tail hangs down)
                            var b = mesh.GetSubMesh(i).bounds; _stoneRune = r.transform; _stoneRuneAt = b.center + Vector3.up * b.extents.y * 0.4f;
                            Log.LogInfo($"[Stone] rune on {mesh.name}: {b.center}, half size {b.extents}");
                        }
                    }
                if (any) r.sharedMaterials = ms;
            }
            var go = new GameObject("HWC.StoneLight");
            _stoneLight = go.AddComponent<Light>(); _stoneLight.type = LightType.Point; _stoneLight.shadows = LightShadows.None; _stoneLight.enabled = false;
            Log.LogInfo($"[Stone] found: {_stoneMats.Count} glowing materials, collider {(_stoneCol != null ? _stoneCol.GetType().Name : "none")}");
        }

        /// <summary>Another lobby: the stone is as it was.</summary>
        private void StoneForget()
        {
            foreach (var m in _stoneMats) if (m != null) Destroy(m);
            _stoneMats.Clear();
            if (_stoneLight != null) Destroy(_stoneLight.gameObject);
            _stoneLight = null; _stoneCol = null; _stoneRune = null; _stoneSpin = 0f;
            StoneHumForget(); StoneBoltForget(); _stoneShown = StoneBlue; _stoneOpen = _stoneUp = _stoneSpent = _stoneTouch = _stoneHasLast = false; _stoneCharge = _stoneFlash = _stoneTint = 0f;
        }

        /// <summary>LateUpdate, before the hands.</summary>
        private void UpdateStone()
        {
            StoneFind();
            _stoneTouch = false;
            if (_stone == null) return;
            var cam = Camera.main; var pl = PlayerDriver.LocalPlayer;
            if (_stoneOn.Value && cam != null && _stoneCol != null && Input.GetMouseButton(0) && _strokeG == null && _chargeG == null && !InputTaken
                && _stone.gameObject.activeInHierarchy && PetYouFree(pl)
                && _stoneCol.Raycast(ViewRay(cam, StoneMouse), out var hit, StoneReach(pl)))
            {
                _stoneTouch = true;
                bool front = false; Vector3 p = Vector3.zero;
                if (_stoneRune != null)
                {   // seen from before the rune: x to your right, y up
                    Vector3 q = _stoneRune.InverseTransformPoint(hit.point) - _stoneRuneAt; front = _stoneRune.InverseTransformDirection(hit.normal).z > 0.3f && q.z > -0.25f; p = new Vector3(-q.x, q.y, 0f);
                }
                if (front && _stoneHasLast && Time.deltaTime > 0f)
                {
                    float turn = p.magnitude > 0.06f && _stoneLastP.magnitude > 0.06f ? Vector3.SignedAngle(_stoneLastP, p, Vector3.forward) / Time.deltaTime : 0f;
                    _stoneSpin = Mathf.Lerp(_stoneSpin, Mathf.Clamp(turn, -720f, 720f), 1f - Mathf.Exp(-5f * Time.deltaTime));
                    int way = _stoneSpin > 35f ? 1 : _stoneSpin < -35f ? -1 : 0;
                    if (way != 0 && _stoneCharge <= 0f) _stoneWay = way;   // (the other way: it winds down first)
                    if (way != 0 && way == _stoneWay) _stoneMovedAt = Time.time;
                    if (_debug.Value && Time.time >= _stoneLogAt) { _stoneLogAt = Time.time + 1f; Log.LogInfo($"[Stone] round the rune: {_stoneSpin:0} deg/s, charge {_stoneCharge:0.00}"); }
                }
                else if (!front) _stoneSpin = 0f;
                _stoneLastP = p; _stoneHasLast = front;
            }
            else { _stoneHasLast = false; _stoneSpent = false; _stoneSpin = 0f; }   // let go: it can be rubbed anew
            bool rub = _stoneTouch && !_stoneSpent && Time.time - _stoneMovedAt < 0.25f;
            _stoneCharge = Mathf.MoveTowards(_stoneCharge, rub ? 1f : 0f, Time.deltaTime / (rub ? StoneRub : _stoneSpin * _stoneWay < -35f ? StoneFade * 0.4f : StoneFade));
            if (rub && _stoneCharge >= 1f) StoneTurn();
            StoneGlow(); StoneHum(); StoneWords();
        }

        private static Vector3 StoneMouse => Cursor.lockState == CursorLockMode.Locked ? new Vector3(Screen.width / 2f, Screen.height / 2f) : Input.mousePosition;
        private static float YouScale { get { var pl = PlayerDriver.LocalPlayer; return pl != null ? Mathf.Max(0.05f, pl.playerScale.GetModifiedValue) : 1f; } }
        private float StoneReach(PlayerDriver pl) => _armReach > 0f ? _armReach * YouScale : 2f * Mathf.Max(0.2f, pl.playerScale.GetModifiedValue);

        private void StoneTurn()
        {
            _stoneSpent = true; _stoneCharge = 0f; _stoneFlash = 1f; PlayGameSoundPitch(SoundType.EnchantmentBuffSuccess, 2f, 0.9f); bool small = _stoneOpen, up = _stoneUp;
            _stoneOpen = !small && !up && _stoneWay > 0; _stoneUp = false;
            Log.LogInfo($"[Stone] turned: {(_stoneOpen ? "amber" : _stoneUp ? "green" : "blue")}");
            StoneBoltForget();
            if (_stoneOpen) TinyWish(true);
            else if (small) { if (TinyG != null) { var g = TinyG; StoneSend(g, StoneBlue, () => { if (TinyG == g) TinyWish(false); }); } else TinyWish(false); }
            else if (!up) { if (!(_bdG is null) && _baG is null) { var g = _bdG; StoneSend(g, StoneBlue, () => { if (!(_bdG is null) && _bdG == g && _baG is null) BdReset("the stone"); }); } else if (_bdG is null) StartCoroutine(StoneNothing()); }
            else { if (_sgG != null) { var g = _sgG; StoneSend(g, StoneBlue, () => { if (_sgG == g) StoneGrowWish(false); }); } else StoneGrowWish(false); }
        }

        private void StoneGlow()
        {
            _stoneFlash = Mathf.MoveTowards(_stoneFlash, 0f, Time.deltaTime / 1.2f);
            _stoneTint = Mathf.MoveTowards(_stoneTint, _stoneOpen || _stoneUp ? 1f : 0f, Time.deltaTime / 0.8f);
            Color own = _stoneOpen ? StoneAmber : _stoneUp ? StoneGreen : StoneBlue, next = _stoneOpen || _stoneUp || _stoneWay < 0 ? StoneBlue : StoneAmber;
            _stoneShown = Color.Lerp(_stoneShown, own, 1f - Mathf.Exp(-4f * Time.deltaTime));
            float c = _stoneCharge, flicker = 1f + 0.25f * c * Mathf.Sin(Time.time * (4f + 10f * c));
            Color col = Color.Lerp(_stoneShown, next, 0.35f * c * c);   // nearly there: the other colour shows through
            float power = (1f + 2.5f * c) * flicker + 6f * _stoneFlash * _stoneFlash;
            foreach (var m in _stoneMats) if (m != null) m.SetColor("_EmissionColor", col * power);
            if (_stoneLight == null) return;
            float lit = Mathf.Max(0.3f * _stoneTint, c * flicker) + 3f * _stoneFlash;
            _stoneLight.enabled = lit > 0.01f && _stone.gameObject.activeInHierarchy;
            if (!_stoneLight.enabled) return;
            if (_stoneCol != null) _stoneLight.transform.position = _stoneCol.bounds.center + Vector3.up * _stoneCol.bounds.extents.y * 1.2f;
            _stoneLight.color = col / col.maxColorComponent; _stoneLight.range = 5f + 10f * _stoneFlash; _stoneLight.intensity = lit * 2.5f;
        }

        /// <summary>Your palms on the stone: the same picks the hands take from her skin, from its collider.</summary>
        private void StoneHands(Camera cam)
        {
            if (!_stoneCol.Raycast(ViewRay(cam, StoneMouse), out var hit, 100f)) return;
            var t = _stoneCol.transform; Vector3 cp = cam.transform.position;
            _handsLostSince = -1f; _handsBone = t; _handsLocalP = t.InverseTransformPoint(hit.point); _handsLocalN = t.InverseTransformDirection(hit.normal);
            _handsTarget = hit.point; _handsNormal = hit.normal; _handsHaveTarget = true; _handsPickedAt = Time.time;
            _handsMesh = null; _handsPart = BodyPart.None; _handsPartPoint = hit.point; _handsBare = false;
            for (int i = 0; i < 2; i++)
            {
                _hHas[i] = _handsSmoothOn && _stoneCol.Raycast(new Ray(cp, _handsSmoothP + (i == 1 ? _handsSideVec : -_handsSideVec) - cp), out var side, 100f)
                           && StoneSide(i, t, side);
                _tipHas[i] = _tipSeen[i] && _stoneCol.Raycast(new Ray(cp, _tipPrev[i] - cp), out var tip, 100f) && StoneTip(i, tip);
            }
        }
        private bool StoneSide(int i, Transform t, RaycastHit h) { _hBone[i] = t; _hLocalP[i] = t.InverseTransformPoint(h.point); _hLocalN[i] = t.InverseTransformDirection(h.normal); return true; }
        private bool StoneTip(int i, RaycastHit h) { _tipHitP[i] = h.point; _tipHitN[i] = h.normal; return true; }
    }
}
