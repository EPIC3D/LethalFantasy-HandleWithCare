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
    public partial class PokeRunner
    {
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
            {
                foreach (var kv in Plugin_Active.Poses)
                    if (kv.Key != null && kv.Value == Pose.Hug) { on2 = true; _kneadG = kv.Key; break; }
                if (!on2 && _kneadRHeld && _kneadG != null && TwinKneadOpen(_kneadG)) on2 = true;   // the Twins, holding you
                if (!on2 && on && _kneadG != null && TwinKneadOpen(_kneadG)) { on2 = true; _kneadRHeld = true; }   // left first, then right
            }
            else _kneadRHeld = false;
            // right first, then left: both hands on her, like the hug
            if (!on && _kneadRHeld && _kneadG != null && Input.GetMouseButton(0) && TwinKneadOpen(_kneadG)) on = true;
            // tucked in, you face the way she does: her left breast is on your left, so the buttons swap
            if (_nestOn && _kneadG == _nestG) { bool t = on; on = on2; on2 = t; }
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
            else if (_kneadWasOn && _kneadG != null) { StartCoroutine(AfterKnead(_kneadG)); }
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
        private Vector3 _swellL0, _swellR0, _swellLp, _swellRp;
        private bool _swellApplied;

        // How much her breasts may swell, by her affection level: hugs come at 4 (none yet), then 4%, 8%, 12% at the top (7).
        // ---- Mommy swell tuning (secret: deliberately not in the config)
        // Each time it starts from zero, the max is rolled at random inside a 4% band set by Akipo's affection level:
        //   4: 0-4%, 5: 4-8%, 6: 8-12%, 7: 12-16%, 8: 16-20%, then +1% per level (9: 17-21%, 10: 18-22%, ...) up to 23-27%.
        // The roll holds until the swell resets (end of the mission).
        private const int SwellFromLevel = 4;        // the hug level: the first band (0-4%)
        private const float SwellBand = 0.04f;       // width of each band, and the step per level up to SwellSlowAt
        private const int SwellSlowAt = 8;           // from this level the band only moves SwellSlowStep per level
        private const float SwellSlowStep = 0.01f;
        private const float SwellApart = 0.3f;       // how much of their growth they move apart (keeps the cleavage)
        private const float SwellCap = 0.27f;        // the band never goes past this
        private const float SwellDelay = 8f;         // seconds of alternating kneading before it starts
        private const float SwellSeconds = 25f;      // seconds from start to the full max
        private static float _swellMax = -1f;        // this time's rolled max (-1 = not rolled yet)

        private static float SwellMax() => Mathf.Max(0f, _swellMax);

        private static float RollSwellMax()
        {
            int lvl = 0;
            try { lvl = SettingsPref.GetAffectionLevelPref(CharacterLevelType.Akipo); } catch { }
            if (lvl < SwellFromLevel) return 0f;
            float lo = lvl <= SwellSlowAt ? (lvl - SwellFromLevel) * SwellBand
                                          : (SwellSlowAt - SwellFromLevel) * SwellBand + (lvl - SwellSlowAt) * SwellSlowStep;
            lo = Mathf.Min(lo, SwellCap - SwellBand);
            return UnityEngine.Random.Range(lo, lo + SwellBand);
        }
        private static bool _swellInMission, _swellRush;
        private static float _swellRushTo;
        private SetupManager _swellSearchedIn, _swellSearchFor;
        private float _swellSearchUntil;
        private static float _swellShow = 1f;              // after a scene change: eases from 0 back to her real swell
        private const float SwellReturnSeconds = 90f;      // ...this slowly, so nobody notices

        private void UpdateSwell(bool both)
        {
            // It stays (also into a mission) until the mission is over: back in the lobby from a mission, she is herself again.
            var setup = SetupManager.Instance;
            if (setup != null && !SceneLoader.InSceneTransition)
            {
                if (!setup.isLobby) { if (!_swellInMission) Log.LogInfo($"[Swell] left the lobby (scene '{UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}'), swell {_swell:P0} kept until back from it"); _swellInMission = true; }
                else if (_swellInMission) { Log.LogInfo($"[Swell] back in the lobby from '{UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}' – swell {_swell:P0} reset"); _swellInMission = false; _swell = 0f; _swellHeld = 0f; _swellG = null; _swellMax = -1f; }
            }
            bool mommy = both && _kneadG != null && Plugin_Active.Poses.TryGetValue(_kneadG, out Pose sp) && sp == Pose.Hug && MommyInNightgown(_kneadG);
            bool fours = !mommy && FoursChestRub();   // the same on all fours, stroking them with both hands
            if (mommy || fours)
            {
                _swellG = mommy ? _kneadG : _foursG;
                _swellHeld += Time.deltaTime;
                if (_swellHeld > SwellDelay)
                {
                    if (_swellMax < 0f) _swellMax = RollSwellMax();   // a new time: roll its max
                    _swell = Mathf.MoveTowards(_swell, 1f, Time.deltaTime / SwellSeconds);
                    if (_swell >= 0.5f && !_akipoSwelled) { _akipoSwelled = true; Found("swell"); Log.LogInfo("[Nest] Akipo's hug-nest open (swelled)"); }   // from now on (this lobby visit)
                }
            }
            else _swellHeld = Mathf.Max(0f, _swellHeld - Time.deltaTime * 2f);
            // debug F2: Akipo straight to the top swell in 5 s (for testing the breast physics)
            if (_debug.Value && Input.GetKeyDown(KeyCode.F2))
            {
                var ak = AllGiantesses().FirstOrDefault(x => x != null && IsAkipo(x));
                bool up = !(_swellRush ? _swellRushTo > 0f : _swell > 0f);   // toggles: grown -> back to normal
                if (ak != null)
                {
                    _swellG = ak; _swellShow = 1f; _swellRush = true; _swellRushTo = up ? 1f : 0f;
                    if (up) _swellMax = SwellCap;
                    Log.LogInfo(up ? $"[Swell] debug: to the max ({SwellCap:0.00}) in 5 s" : "[Swell] debug: back to normal in 5 s");
                }
            }
            if (_swellRush)
            {
                _swell = Mathf.MoveTowards(_swell, _swellRushTo, Time.deltaTime / 5f);
                if (_swell == _swellRushTo) { _swellRush = false; if (_swell <= 0f) { _swellHeld = 0f; _swellMax = -1f; } }
            }
            _swellShow = Mathf.MoveTowards(_swellShow, 1f, Time.deltaTime / SwellReturnSeconds);
            UpdateSwellWeight();
            // a new scene: find her again
            // (once per scene: she is in a mission only if she came along from the start)
            if (_swell > 0f && _swellG == null && setup != null && !SceneLoader.InSceneTransition && _swellSearchedIn != setup && PlayerDriver.LocalPlayer != null)
            {
                // she may spawn a moment after the scene: keep looking for a few seconds (not just one frame)
                if (_swellSearchFor != setup) { _swellSearchFor = setup; _swellSearchUntil = Time.time + 10f; }
                _swellG = AllGiantesses().FirstOrDefault(x => x != null && IsAkipo(x));
                if (_swellG != null || Time.time > _swellSearchUntil)
                {
                    _swellSearchedIn = setup;
                    if (_swellG != null) _swellShow = 0f;   // back in a new scene: don't pop – grow back to it very slowly
                    Log.LogInfo(_swellG != null ? $"[Swell] found her again in the new scene – swell {_swell:P0} kept" : $"[Swell] not in this scene – swell {_swell:P0} waits");
                }
            }
        }

        /// <summary>Akipo as your Mommy, in her nightgown (only that lets them swell).</summary>
        private static bool MommyInNightgown(Giantess g) => g != null && IsAkipo(g) && AkipoInNightgown(g)
            && SettingsPref.GetAffectionTitlePref(CharacterType.Akipo) == SettingsPref.AffectionTitle.Mommy;

        private void ApplySwell()
        {
            _swellApplied = false;
            if (_swell <= 0f || _swellG == null) return;
            try
            {
                var o = _swellG.variation?.currentOutfitVariation; if (o == null) return;
                _swellL = BreastRoot(o.Breast_L); _swellR = BreastRoot(o.Breast_R);
                if (_swellL == null || _swellR == null) return;
                float k = 1f + SwellMax() * Mathf.SmoothStep(0f, 1f, _swell) * Mathf.SmoothStep(0f, 1f, _swellShow);
                _swellL0 = _swellL.localScale; _swellR0 = _swellR.localScale;
                _swellL.localScale = _swellL0 * k; _swellR.localScale = _swellR0 * k;
                // growing from each root would melt them into one in the middle: move them apart as much as they grow
                _swellLp = _swellL.localPosition; _swellRp = _swellR.localPosition;
                var apart = _swellL.position - _swellR.position;
                var push = apart * (0.5f * (k - 1f) * SwellApart);
                _swellL.position += push; _swellR.position -= push;
                _swellApplied = true;
            }
            catch { }
        }

        // ---- heavier as they swell: the breast physics gets more gravity and gives a little more (follows the visible size)
        private readonly Dictionary<MagicaCloth2.MagicaCloth, (float gravity, float stiffness, float falloff, float restFalloff)> _clothBase = new Dictionary<MagicaCloth2.MagicaCloth, (float, float, float, float)>();
        private float _sizePublished = -1f, _weightApplied = -1f, _weightLastV = -1f, _weightStableSince;
        private Giantess _weightG;

        private void UpdateSwellWeight()
        {
            float v = _swellG != null ? SwellMax() * Mathf.SmoothStep(0f, 1f, _swell) * Mathf.SmoothStep(0f, 1f, _swellShow) : 0f;
            if (_swellG != _weightG) { RestoreClothWeight(); _weightG = _swellG; _weightApplied = -1f; }
            // the live size (+0.27 = 27 % bigger), every frame: Manabound shapes them with it (the weight below waits to settle)
            if (Mathf.Abs(v - _sizePublished) > 0.0005f)
            {
                _sizePublished = v;
                try { AppDomain.CurrentDomain.SetData("LF.BreastSize." + (_swellG?.dialogue != null ? _swellG.dialogue.character.ToString() : "Akipo"), v); } catch { }
            }
            // SetParameterChange restarts the cloth simulation (a short pull back, seen in Manabound's tests):
            // only once the size has settled for a moment, and only for a real change
            if (Mathf.Abs(v - _weightLastV) > 0.0005f) { _weightLastV = v; _weightStableSince = Time.time; }
            if (Mathf.Abs(v - _weightApplied) < 0.02f && !(v == 0f && _weightApplied > 0f)) return;
            if (Time.time - _weightStableSince < 1.5f) return;
            _weightApplied = v;
            float f = Mathf.Pow(1f + v, 3f) - 1f;                   // volume: +27 % size is about twice the weight
            // Shared with Manabound (it also changes her breast physics, on all fours): publish the weight; if it owns
            // the cloth settings, it combines both and writes them – we don't touch them.
            try { AppDomain.CurrentDomain.SetData("LF.BreastWeight." + (_swellG?.dialogue != null ? _swellG.dialogue.character.ToString() : "Akipo"), f); } catch { }
            if (AppDomain.CurrentDomain.GetData("LF.BreastPhysicsOwner") is string owner && owner != "HandleWithCare")
            {
                RestoreClothWeight();
                if (_debug.Value) Log.LogInfo($"[Swell] weight x{1f + f:0.00} handed to {owner}");
                return;
            }
            try
            {
                var o = _swellG?.variation?.currentOutfitVariation; if (o == null) return;
                foreach (var c in new[] { o.Breast_L, o.Breast_R })
                {
                    if (c == null) continue;
                    var sd = c.SerializeData; if (sd == null) continue;
                    if (!_clothBase.TryGetValue(c, out var b)) _clothBase[c] = b = (sd.gravity, sd.angleRestorationConstraint.stiffness.value, sd.gravityFalloff, sd.angleRestorationConstraint.gravityFalloff);
                    sd.gravity = b.gravity * (1f + 0.6f * f);
                    // the falloff cancels gravity near the rest pose (Manabound: gravity alone didn't show) – ease it off with the weight
                    sd.gravityFalloff = b.falloff * (1f - 0.5f * Mathf.Min(1f, f));
                    sd.angleRestorationConstraint.gravityFalloff = b.restFalloff * (1f - 0.5f * Mathf.Min(1f, f));
                    sd.angleRestorationConstraint.stiffness.value = Mathf.Max(0.01f, b.stiffness * (1f - 0.25f * Mathf.Min(1f, f)));
                    c.SetParameterChange();
                }
                if (_debug.Value) Log.LogInfo($"[Swell] weight x{1f + f:0.00} (gravity x{1f + 0.6f * f:0.00})");
            }
            catch (Exception e) { Log.LogWarning("[Swell] weight: " + e.Message); _weightApplied = v; }
        }

        private void RestoreClothWeight()
        {
            foreach (var kv in _clothBase)
                try
                {
                    if (kv.Key == null) continue;
                    var sd = kv.Key.SerializeData;
                    sd.gravity = kv.Value.gravity; sd.angleRestorationConstraint.stiffness.value = kv.Value.stiffness;
                    sd.gravityFalloff = kv.Value.falloff; sd.angleRestorationConstraint.gravityFalloff = kv.Value.restFalloff;
                    kv.Key.SetParameterChange();
                }
                catch { }
            _clothBase.Clear();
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
                Vector3 dirL = inDir, dirR = inDir;
                if (_nestOn && _kneadG == _nestG)
                {
                    // tucked in: clearly in turn (one in while the other eases out); Akipo holding you: half as deep
                    kR = 0.1f + 0.9f * (0.5f + 0.5f * Mathf.Sin(ph)); kL = 0.1f + 0.9f * (0.5f + 0.5f * Mathf.Sin(ph + Mathf.PI));
                    if (IsAkipo(_kneadG) && !(Plugin_Active.Poses.TryGetValue(_kneadG, out Pose kp) && kp == Pose.Hug)) depth *= 0.5f;
                    // tucked in you look away from her: press each breast from where you are, into her
                    // straight into her chest (the view's place differs per frame: not from the camera)
                    if (_nestN != Vector3.zero) dirL = dirR = -_nestN;
                    if (_debug.Value && Time.time >= _kneadLogAt) { _kneadLogAt = Time.time + 1f; Log.LogInfo($"[Knead] nest w={_kneadW:F2} w2={_kneadW2:F2} kL={kL:F2} kR={kR:F2} depth={depth:F3} L={_kneadL.name} R={_kneadR.name}"); }
                }
                _kneadL.position = _kneadL0 + dirL * depth * kL * w2;          // left button: her right breast, right button: her left
                _kneadR.position = _kneadR0 + dirR * depth * kR * w;
                _kneadApplied = true;
            }
            catch { }
        }

        // picks (hover, poke, the 3D hand's contact) hit her swollen shape, not the base one
        private bool SwellForPick()
        {
            if (_swellApplied || _swell <= 0f || _swellG == null) return false;
            ApplySwell();
            return _swellApplied;
        }

        private void UnswellAfterPick()
        {
            if (!_swellApplied) return;
            _swellApplied = false;
            try { if (_swellL != null) { _swellL.localScale = _swellL0; _swellL.localPosition = _swellLp; } if (_swellR != null) { _swellR.localScale = _swellR0; _swellR.localPosition = _swellRp; } } catch { }
        }

        private void RestoreKnead()
        {
            RestoreRedSwell();
            if (_swellApplied) { _swellApplied = false; try { if (_swellL != null) { _swellL.localScale = _swellL0; _swellL.localPosition = _swellLp; } if (_swellR != null) { _swellR.localScale = _swellR0; _swellR.localPosition = _swellRp; } } catch { } }
            if (!_kneadApplied) return;
            _kneadApplied = false;
            try { if (_kneadL != null) _kneadL.position = _kneadL0; if (_kneadR != null) _kneadR.position = _kneadR0; } catch { }
        }

        private bool _chargeBody, _releaseBody;
        private float _chargeTravel, _chargeTravelFor = -1f, _chargeNextHeart;

        /// <summary>One of the Twins holds you and has been warmed up enough (headpat, face): her chest welcomes your hands.</summary>
        private bool _kneadRHeld;
        private float _kneadLogAt;
        private bool TwinChestOpen(Giantess g)
        {
            if (g == null || g.dialogue == null || (g.dialogue.character != CharacterType.RedTwin && g.dialogue.character != CharacterType.BlueTwin && g.dialogue.character != CharacterType.Akipo)) return false;   // (Akipo too)
            return _moods.TryGetValue(g, out var m) && LevelOf(m.annoyance) < 3 && ChestWelcome(m, g.dialogue.character, true);
        }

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
                if (_chargeBody && HandsShown && (d.sqrMagnitude > 0.01f || _handsCircle)) _backRubAt = Time.time;
                if (chestRub && HandsShown && (d.sqrMagnitude > 0.01f || _handsCircle)) _chestRubAt = Time.time;
                if ((_chargeBody || _chargeButt || chestRub) && _chargeTravel >= _chargeNextHeart)
                {
                    _chargeNextHeart = _chargeTravel + 320f;
                    BodyEnjoy(_chargeG, _chargeButt || (_handsHaveTarget && IsButtArea(_chargeG, _handsTarget)), chestRub);
                }
                // Test (hug only): holding on her chest presses both breasts with both hands.
                // …and the Twins in their hand once warmed up (headpat, face): holding on her chest is a gentle press, not a poke
                if (!_chargeButt && Plugin_Active.Poses.TryGetValue(_chargeG, out Pose hp) && (hp == Pose.Hug || (hp != Pose.Free && !_chargeBody && TwinKneadOpen(_chargeG))) && Time.time - _chargeStart > 0.3f)
                {
                    _pressed = true; _kneadG = _chargeG;   // kneading, see Knead()
                }
                return;
            }
            if (_pressed) { _pressed = false; _chargeG = null; return; }   // a press, not a poke
            if (_chargeBody && FreeTwoHanded(_chargeG))
            {   // tummy / back / arms: a massage – but a quick tap on her bare tummy tickles
                var tg = _chargeG; bool tap = Time.time - _chargeStart < 0.4f && !_massageSeen && !(_chargeTravelFor == _chargeStart && _chargeTravel > 40f);
                _chargeG = null; _massageSeen = false;
                var tc = Camera.main;
                if (tap && tc != null)
                {
                    Vector2 mp = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
                    if (MeshPick.Pick(tg, ViewRay(tc, mp), out var th) && th.part == BodyPart.Tummy && BareTummy(th.renderer) && IsTummy(tg, th.point) && !IsButtArea(tg, th.point))
                    { TuckTummy(tg, th.point); Tickle(tg, foot: false); }
                    else if (th.part == BodyPart.Tummy && InHerLap(tg) && LapBellyAt(tg, th.point)) { TuckTummy(tg, th.point); Tickle(tg, foot: false); }   // through her clothes
                }
                return;
            }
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
            if (_nestOn && _nestG == g) power *= 0.35f;   // tucked in between them: no room to swing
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
        private static Giantess[] _allButTiny;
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
            if (TinyG is null) { _allButTiny = null; return _allG; }
            if (stale || _allButTiny == null) _allButTiny = System.Array.FindAll(_allG, x => x != null && !IsTiny(x));   // small: she is out of everything
            return _allButTiny;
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
                    if (n.Contains("blink") || (n.StartsWith("eyes", System.StringComparison.Ordinal) && (n.Contains("happy") || n.Contains("clos") || n.Contains("sleep") || n.Contains("laugh") || n.Contains("smile") || n.Contains("relax"))))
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
    }
}
