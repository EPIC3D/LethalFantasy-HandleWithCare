using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using MagicaCloth2;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>
    /// The stone's event: rubbed until it turns, Akipo shrinks (the game's jump-turn-shrink) to a real 1.62 m until midnight by the game's
    /// clock; rubbing it once more ends it early. Meanwhile nothing of this mod (or the lobby) works on her, but you can take her in your
    /// arms (the walk key), as in Manabound: same cradle pose, same hold. Lobby only.
    /// </summary>
    public partial class PokeRunner
    {
        private const float TinyMetres = 1.62f, TinyUnits = 18.7f;   // her height in real metres; real metres of her model per scale unit (the game's own number, 30, is 1.6x too big next to its world)
        private const float TinyShrinkSeconds = 2f, TinyGrowSeconds = 2.5f, TinyReach = 1.5f, TinyCarrySpeed = 0.77f, TinyDay = 1440f;   // (1440: game minutes a day)

        internal static Giantess TinyG;      // small, or on her way there or back
        internal static Giantess TinyHeld;   // in your arms
        internal static bool IsTiny(Giantess g) => !(TinyG is null) && TinyG == g;
        internal static bool TinyInArms => !(TinyHeld is null);

        private bool _tinyWant, _tinyBusy, _tinyEnd; private float _tinyFull, _tinyClock; private int _tinyDay; private string _tinyWaits;
        private bool _tinyFollows; private FeetSnapshot _tinyFeet; private Coroutine _tinyRun;

        private void TinyWish(bool on) { _tinyWant = on; if (TinyG is null) _bdTall = false; _tinyFollows = false; _tinyWaits = null; if (!on) _tinyEnd = true; }

        /// <summary>Every frame (Update).</summary>
        private void UpdateTiny()
        {
            if (!(TinyG is null) && (TinyG == null || !InLobbyNow)) { TinyForget(); return; }
            if (!InLobbyNow) { _tinyWant = false; return; }
            if (TinyG is null) { _tinyEnd = false; if (_tinyWant) TinyTryStart(); return; }
            if (_tinyBusy) return;
            StuckLook();
            if (PotionTick(TinyG)) return;
            TinyFaceTick(); TinyCalm(TinyG);
            // midnight?
            var tod = TimeOfDay.Instance;
            _tinyClock = tod != null ? tod.time : _tinyClock + Time.deltaTime * 4f / 3f;
            int day = Mathf.FloorToInt(_tinyClock / TinyDay);
            if (day < _tinyDay) _tinyDay = day;
            if (!_tinyEnd && day > _tinyDay) { Log.LogInfo("[Tiny] midnight"); _tinyEnd = true; }
            if (_tinyEnd && _lpOn) { LpOff(); TmHalt(); }
            if (_tinyEnd && GpMini) { _gpWantDown = true; return; }   // (first you off her palms)
            if (_tinyEnd && !_ytOn && (_pourBig || TinyWarn())) { TinyWarnReset(); _tinyRun = StartCoroutine(TinyGrow(TinyG)); return; }
            TinyBody(TinyG, !TinyInArms && !_rpOn && !TmBusy && !_tkClose && !_hcOn && !Pocket && !GpMini, stands: !_rpOn);
            TinyLife(); TinyWalkTick(TinyG); TinyStanceCheck(TinyG);
            if (TinyInArms)
            {
                var pl = PlayerDriver.LocalPlayer;
                if (pl == null || pl.footGrabbed || Time.frameCount - Plugin_Active.HeldFrame <= 3 || !TinyHoldOk(pl) || !_tnGraph.IsValid()) { Log.LogInfo("[Tiny] you can't hold her any more"); TinyDrop(); }
            }
        }

        /// <summary>As soon as she just stands there (she may be on all fours, grown, or have you in her hand right now).</summary>
        private void TinyTryStart()
        {
            Giantess g = null; foreach (var x in AllGiantesses()) if (IsAkipo(x)) g = x;
            if (g == null || g.animator == null) return;
            bool follows = _followG == g; if (follows) { _followG = null; _tinyFollows = true; }   // (goes on when she is small)
            string why = null;
            if (g.aiLogic?.currentBehaviour is LobbyWalk w) { if (_tinyWaits != "walking") w.Halt(); why = "walking"; }
            else if (FoursPosed && FoursPosedG == g || _foursG == g) why = "on all fours";
            else if (_amuletGrow.ContainsKey(g) || FoursGrown(g) || IsGrown(g) || IsGrowing(g) || _shrinking) why = "grown";
            else if (!CanAnimate(g) || g.aiLogic.nextBehaviourQueue.behaviour != null || !RoamNoAllowed(g)) why = "busy";
            if (why != null) { if (_tinyWaits != why) { _tinyWaits = why; Log.LogInfo($"[Tiny] she will shrink, but she is {why} now"); } return; }
            if (!_bdTall && !StoneBolt(g, StoneAmber)) return;   // the stone's magic has to reach her first
            _tinyWant = false; _tinyEnd = false;
            WalkRemember(g);   // her own place, for later
            TinyG = g; _tinyFull = g.scale; _tinyFeet = SnapFeet(g);   // her good stance: the only one put back while she is small
            _tsLocal = g.giantessIK != null ? g.giantessIK.transform.localPosition : Vector3.zero; _tsHip = -1f; _tsAt = 0f;
            TmForget(); _tmFollow = _tinyFollows; _tinyFollows = false;
            TinyLetGo(g);
            _tinyRun = StartCoroutine(TinyShrink(g));
        }

        /// <summary>From here on she is out of everything: no picks, no solid body, no moods, no climbing, no pickup.</summary>
        private void TinyLetGo(Giantess g)
        {
            if (_strokeG == g) _strokeG = null;
            if (_chargeG == g) _chargeG = null;
            if (_handsG == g) { _handsW = 0f; _handsHaveTarget = false; }
            if (_askG == g || _noticeG == g) AskEnd();   // (small, her head and her gaze have rules of their own: nothing of the big one's goes on)
            if (_replyG == g) _replyG = null;
            Active.Remove(g); Plugin_Active.Poses.Remove(g); Plugin_Active.PoseFrame.Remove(g); _lobbyGiantesses.Remove(g);
            foreach (var kv in _solid) if (kv.Key.Item1 == g && kv.Value != null) kv.Value.enabled = false;
        }

        private IEnumerator TinyShrink(Giantess g)
        {
            _tinyBusy = _shrinking = true;
            float mul = _bdTall ? SizeTall : 1f, to = TinyMetres / TinyUnits * mul;   // (a barrel of the potion: only that far, and not for long)
            TqSeen(); Found("small"); Log.LogInfo($"[Tiny] she shrinks: scale {_tinyFull:0.000} -> {to:0.000} ({TinyMetres * mul:0.00} m), {(_bdTall ? "for a while" : "until midnight")}");
            try { g.sfxManager?.shrinkingParticleSystem?.Play(); g.sfxManager?.growthStartAudioSource?.PlayAudioOneshot(); } catch { }
            TinyShockStart();
            var anim = g.animator; int back = anim.GetCurrentAnimatorStateInfo(0).fullPathHash, hash = Animator.StringToHash("Jump Turn Shrink"); bool played = anim.HasState(0, hash);
            if (played) anim.CrossFadeInFixedTime(hash, 0.2f, 0);
            Vector3 at = g.GetPosition(); Quaternion rot = g.GetRotation();
            for (float t = 0f; t < TinyShrinkSeconds && g != null; t += Time.deltaTime) { TinySize(g, Mathf.Lerp(_tinyFull, to, Mathf.SmoothStep(0f, 1f, t / TinyShrinkSeconds)), at, rot); yield return null; }
            if (g != null)
            {
                TinySize(g, to, at, rot); if (_bdTall) { _szMul = mul; _szUntil = Time.time + BdSeconds; }
                try { g.sfxManager?.shrinkingParticleSystem?.Stop(); g.sfxManager?.PlayGrowthImpactSmall(); g.UpdateFootstepAudio(); } catch { }
                if (played) anim.CrossFadeInFixedTime(back, 0.3f, 0);
                _tinyClock = TimeOfDay.Instance != null ? TimeOfDay.Instance.time : 480f; _tinyDay = Mathf.FloorToInt(_tinyClock / TinyDay);
                Log.LogInfo($"[Tiny] small. It is {_tinyClock / 60f % 24f:0.0} h, midnight in {(TinyDay - Mathf.Repeat(_tinyClock, TinyDay)) / 60f:0.0} h");
            }
            _tinyBusy = _shrinking = false;
            _tsAt = Time.time + 2.5f;   // (she lands first)
            if (g != null) TinyShockEnd();
        }

        private const float GlowFrom = 60f;   // real seconds before midnight
        private float _tyGlow, _tyPhase;
        /// <summary>LateUpdate, after the game's own glow: in the last minute before midnight the magic shows on her, slowly stronger, pulsing quicker and quicker.</summary>
        private void TinyGlow(Giantess g)
        {
            float left = (TinyDay - Mathf.Repeat(_tinyClock, TinyDay)) * 0.75f, want = _tinyEnd ? 1f : _tinyBusy ? 0f : Mathf.InverseLerp(GlowFrom, 0f, left);   // (a game minute is 0.75 s)
            RainbowHair(g); bool rain = Time.time < _poRain, magic = want <= 0f && (rain || Time.time < _poGlow); if (magic) want = Mathf.Clamp01(((rain ? _poRain : _poGlow) - Time.time) / 5f) * (More(Potion.Glow) || More(Potion.Rainbow) ? 1f : 0.7f); else if (want <= 0f && !_tinyBusy && _szMul != 1f) want = Mathf.InverseLerp(12f, 0f, _szUntil - Time.time);   // (a potion: all colours, or another size about to end)
            if (want > 0f && _tyGlow <= 0f) Log.LogInfo($"[Tiny] she begins to glow{(magic ? " (potion)" : _szMul != 1f ? " (her size)" : "")}, {left:0} s to midnight");
            _tyGlow = Mathf.MoveTowards(_tyGlow, want, Time.deltaTime * 0.4f); if (_tyGlow <= 0f) return;
            _tyPhase += Time.deltaTime * Mathf.Lerp(1.6f, 6f, _tyGlow * _tyGlow);
            var fa = g.fresnelAnimation; if (fa == null || fa.materials == null) return;
            float v = _tyGlow * (0.6f + 0.4f * Mathf.Sin(_tyPhase)), power = Mathf.Lerp(10f, fa.manaOrbPower, v); Color col = Color.Lerp(Color.black, (magic && rain ? RainbowNow : new Color(1f, 0.85f, 0.4f)) * 1.6f, v);
            foreach (var m in fa.materials) if (m != null) { m.SetFloat("_GrowthFresnelPower", power); m.SetColor("_GrowthFresnelColor", col); }
        }

        private void TinySize(Giantess g, float s, Vector3 at, Quaternion rot)
        {
            g.scale = s; g.SetPosition(at); g.SetRotation(rot);
            try { g.UpdateScale(); g.ForceUpdateYOffset(); PlaceFeet(g, _tinyFeet); } catch { }
        }

        /// <summary>Her own size again, right where she stands (you are pushed out of the way), or at her own place if there is no room here.</summary>
        private IEnumerator TinyGrow(Giantess g)
        {
            bool indoors = !float.IsNaN(_tnFloor);   // (forgotten as soon as she is busy)
            _tinyBusy = _shrinking = true; TinyLifeEnd();
            yield return new WaitForSeconds(_pourBig || _bsOn ? 0.35f : 0.6f);   // (just put down: her feet first)
            if (g == null) { _tinyBusy = _shrinking = false; yield break; }
            float from = g.scale, big = HipUnit(g) * _tinyFull / from;
            Vector3 at = g.GetPosition(), to = at; Quaternion rot = g.GetRotation();
            bool breaks = false; float breakAt = 0f, pushAt = 0f;
            int room = TinyRoom(g, at, big, out bool house, out string what);
            Log.LogInfo($"[Tiny] grows back: room {room}, breakable {house}, indoors {indoors}, {what}");
            if (_destroyWhenGrown && house && (room == 1 || room == 2 && indoors))
            {   // in a house: right there, through the roof
                breaks = true;
                Log.LogInfo("[Tiny] she grows right through the house");
            }
            else if (!TinyGrowSpot(g, ref to, big))
            {
                var h = _walkHome[g]; to = at = h.pos; rot = h.rot;
                Log.LogInfo("[Tiny] no room to grow here: back to her own place");
            }
            try { g.sfxManager?.PlayGrowthStart(); g.fresnelAnimation?.ApplyGrowthSmallBurst(); } catch { }
            // first only a little: she gets a fright, holds it back for a moment
            float some = Mathf.Min(from * 1.6f, _tinyFull); TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, 20f);
            for (float t = 0f; t < 0.9f && g != null; t += Time.deltaTime) { TinySize(g, Mathf.Lerp(from, some, Mathf.SmoothStep(0f, 1f, t / 0.9f)), at, rot); if (Time.time >= pushAt && TinyPush(g)) pushAt = Time.time + 0.35f; yield return null; }
            if (g != null) { TinySize(g, some, at, rot); try { g.sfxManager?.PlayGrowthImpactSmall(); } catch { } }
            yield return new WaitForSeconds(_pourBig || _bsOn ? 0.35f : 1.5f);   // (poured over her: no holding it back)
            if (g == null) { _tinyBusy = _shrinking = false; yield break; }
            from = some; try { g.sfxManager?.PlayGrowthStart(); g.fresnelAnimation?.ApplyGrowthSmallBurst(); } catch { }
            // then all the way: the game's own growth animation; its curves say when and how much (if they don't come, evenly)
            var anim = g.animator; int grow = Animator.StringToHash(anim.HasState(0, Animator.StringToHash("Grow")) ? "Grow" : "GrowAlt"); bool played = anim.HasState(0, grow);
            if (played) { FoursLimbs(g, true); anim.CrossFadeInFixedTime(grow, 0.15f, 0); }
            TinySmile(ExpressionEnum.Hurt, ExpressionEnum.Hurt, 20f);
            float own = 0f; bool curve = false;
            for (float t = 0f; t < 12f && g != null; t += Time.deltaTime)
            {
                float k = 0f;
                if (played && own <= 0f && anim.GetCurrentAnimatorStateInfo(0).shortNameHash == grow)
                {
                    var lp = g.giantessIK.GetLayerParametersGameplay();
                    if (lp.gameplay2 > 0f) curve = true;
                    if (curve) { if (lp.gameplay2 >= 1f) break; k = Mathf.Clamp(lp.gameplay1, 0f, 1.15f); }
                }
                else if (curve) break;
                if (!curve && (!played || t > 3f)) { own += Time.deltaTime / TinyGrowSeconds; if (own >= 1f) break; k = Mathf.SmoothStep(0f, 1f, own); }
                TinySize(g, Mathf.LerpUnclamped(from, _tinyFull, k), Vector3.Lerp(at, to, k), rot);
                if (breaks && Time.time >= breakAt) { breakAt = Time.time + 0.3f; BreakAround(g); }
                if (Time.time >= pushAt && TinyPush(g)) pushAt = Time.time + 0.35f;
                yield return null;
            }
            if (g == null) { _tinyBusy = _shrinking = false; yield break; }
            TinySize(g, _tinyFull, to, rot);
            Log.LogInfo($"[Tiny] grown: animation {played}, its curves {curve}");
            if (breaks) { BreakAround(g); StartCoroutine(TinyBreakOn(g)); }
            try { g.sfxManager?.PlayGrowthImpact(); g.UpdateFootstepAudio(); } catch { }
            if (played)
            {   // the rest of the animation, then her own stance
                for (float t = 0f; t < 4f && g != null && anim.GetCurrentAnimatorStateInfo(0).shortNameHash == grow && anim.GetCurrentAnimatorStateInfo(0).normalizedTime < 0.93f; t += Time.deltaTime) yield return null;
                if (g == null) { _tinyBusy = _shrinking = false; yield break; }
                try { FoursReground(g); } catch { }
                FoursLimbs(g, false); FoursIdle(g);
            }
            _tinyBusy = _shrinking = false;
            TinyOver(g);
            if (!_bsOn && _sgRush == 0) SayIdle(CharacterType.Akipo, GrownBack, queue: true);
            Log.LogInfo("[Tiny] her own size again");
        }

        /// <summary>You stand where she is growing: she stays, you are sent flying as by her flick or a trap, only softer.</summary>
        private static bool TinyPush(Giantess g)
        {
            var pl = PlayerDriver.LocalPlayer; if (pl == null || pl.footGrabbed || pl.stunned || pl.killed || Instance != null && Instance._bsOn) return false;   // (already flying; or asleep: you wake up before her)
            Vector3 d = pl.transform.position - g.GetPosition(); float u = HipUnit(g);
            if (d.y > 2f * u || d.y < -1f) return false;
            d = Flat(d); if (d.magnitude > 0.3f * u + 0.4f) return false;
            if (d.magnitude < 0.05f) d = Flat(-pl.transform.forward);
            d.Normalize();
            if (pl.immuneToStun > 0 || pl.shrunk) pl.Knockup(d, 0.6f);   // (the game refuses the fall then)
            else pl.SendFlyingStun(-d, pl.controller.m_Jumping, 0.8f, 0.5f);   // you face her, it throws you back and up
            Log.LogInfo("[Tiny] you are thrown out of her way");
            return true;
        }

        /// <summary>What still stands in her a moment later (the pieces go one after the other).</summary>
        private IEnumerator TinyBreakOn(Giantess g)
        {
            for (int i = 0; i < 4; i++) { yield return new WaitForSeconds(0.4f); if (g == null || !InLobbyNow || IsTiny(g)) yield break; BreakAround(g); }
        }

        /// <summary>Where she grows if there is no house to break: right there, or the nearest free spot.</summary>
        private bool TinyGrowSpot(Giantess g, ref Vector3 at, float u)
        {
            Vector3 c = at;
            if (TinyRoom(g, c, u, out _, out _) == 0) return true;
            var pl = PlayerDriver.LocalPlayer; Vector3 you = pl != null ? pl.transform.position : c + Vector3.one * 999f;
            for (int ring = 1; ring <= 8; ring++)
            {
                for (int i = 0; i < 12; i++)
                {
                    Vector3 p = c + Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward * (0.4f * ring * u);
                    if (Flat(p - you).magnitude < 0.6f * u || TinyRoom(g, p, u, out _, out _) != 0) continue;
                    at = p; return true;
                }
            }
            return false;
        }

        /// <summary>Room for her at full size: 0 = free, 1 = only things in the way that break, 2 = something solid too, 3 = another giantess.</summary>
        private static int TinyRoom(Giantess g, Vector3 at, float u, out bool breakable, out string what)
        {
            int worst = 0; breakable = false; what = "";
            foreach (var c in Physics.OverlapCapsule(at + Vector3.up * 0.5f * u, at + Vector3.up * 1.8f * u, 0.3f * u, ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer), QueryTriggerInteraction.Ignore))
            {
                if (c.GetComponentInParent<PlayerDriver>() != null || c.name.StartsWith("HWC.", System.StringComparison.Ordinal)) continue;
                var o = c.GetComponentInParent<Giantess>(); if (o == g) continue;
                var d = c.GetComponentInParent<DestructibleParent>();
                if (o == null && (d != null && !d.undestructible || c.GetComponentInParent<HouseBuildingData>() != null)) { breakable = true; if (worst < 1) { worst = 1; what = c.name; } continue; }
                int w = o != null ? 3 : 2; if (w > worst) { worst = w; what = c.name; }
            }
            return worst;
        }

        private void TinyOver(Giantess g)
        {
            TinyPickEnd(false); TinyLifeEnd(); TinyWarnReset(); PotionReset(); TinyCalmEnd(); TinyBody(g, false);
            _tnFace = 0f; try { g.expressionManager.eyeOverride.ClearEvent(); g.expressionManager.mouthOverride.ClearEvent(); } catch { }
            if (_tmFollow && _walkOn.Value && g != null) { _followG = g; _followNext = Time.time + 1f; _followBlocked = false; _followSeenAt = -99f; Log.LogInfo("[Walk] she still follows you"); }
            TmForget();
            TinyG = null; _tinyEnd = _tinyWant = false; _nextScan = 0f;
            if (_stoneOpen) { _stoneOpen = false; _stoneFlash = 1f; }
            DipGrown(g, _pourBig); PourGrown();
        }

        /// <summary>The game itself wants her big right now (she takes you over from a twin): at once, at her own place.</summary>
        internal void TinyOffNow(Giantess g)
        {
            if (!IsTiny(g)) return;
            _pourBig = false; Log.LogInfo("[Tiny] the game needs her: her own size at once");
            if (TinyInArms) TinyDrop();
            if (GpMini) GpLetGo();
            TinyPickEnd(false);
            TinyLifeEnd(); StopAllTiny();   // (first out of any seat or bed: that puts her back beside it)
            if (_walkHome.TryGetValue(g, out var h)) TinySize(g, _tinyFull, h.pos, h.rot); else TinySize(g, _tinyFull, g.GetPosition(), g.GetRotation());
            TinyOver(g);
        }
        private void StopAllTiny() { if (!float.IsNaN(_dpY) && TinyG != null) FoursLimbs(TinyG, false); _dpY = float.NaN; if (_tinyBusy) { if (_tinyRun != null) StopCoroutine(_tinyRun); _tinyBusy = _shrinking = false; try { if (TinyG != null) TinyG.sfxManager?.shrinkingParticleSystem?.Stop(); } catch { } } }

        /// <summary>The lobby is gone, and she with it.</summary>
        private void TinyForget()
        {
            if (TinyInArms) { if (_tnGraph.IsValid()) _tnGraph.Destroy(); TinyHeld = null; TinyItems(false); _tnCloth.Clear(); _tnUntouched.Clear(); }
            _pourBig = false; StopAllTiny(); TinyPickEnd(false); TinyLifeEnd(); TinyWarnReset(); PotionReset(); TinyCalmEnd(); TmForget(); _tfG = null;
            if (_tnBody != null) Destroy(_tnBody.gameObject);
            _tnBody = null; _tnUntouched.Clear(); _tnFloor = float.NaN; _tnFace = 0f;
            TinyG = null; _tinyEnd = _tinyWant = false;
        }

        // ---------------------------------------------------------------- in your arms (after Manabound's PlayerLift)
        private static readonly Vector3 TnHold = new Vector3(0.34f, -0.34f, 0.05f);   // her hips: forward, up, right of the camera (m)
        private static readonly Vector3 TnTurn = new Vector3(-42f, 0f, -5f); private const float TnYaw = 104f;   // leaning back / sideways; turned across your arms
        private static AnimationClip _tnClip; private static bool _tnLoaded;
        private PlayableGraph _tnGraph; private AnimationPlayableOutput _tnOut; private float _tnW, _tnLineAt = -999f; private InventoryDriver _tnItems;
        private readonly Dictionary<Collider, LayerMask> _tnUntouched = new Dictionary<Collider, LayerMask>();
        private readonly Dictionary<MagicaCloth, (Transform anchor, float ai, float world, float local)> _tnCloth = new Dictionary<MagicaCloth, (Transform, float, float, float)>();
        private Vector3 _tnKnee, _tnKneeV; private float _tnShin, _tnShinV, _tnSide, _tnSideV, _tnCamY, _tnCamV, _tnBob, _tnBobV;

        internal static string TinyPrompt()
        {
            var me = Instance; if (me == null || TinyG is null || me._tinyBusy) return null;
            string key = string.Format(Localization.GetString("GAMEPLAY_PRESS"), me._walkKey.Value), jump = string.Format(Localization.GetString("GAMEPLAY_PRESS"), HcKey);
            if (me._hcOn && (me.LvHolds || me._hcDownAt >= 0f)) return null;
            if (me._hcOn) return jump + ": Down\nForward: go where you look";
            if (Pocket && !TinyInArms) return me.TinyCanLift() ? key + (SameSmall ? ": Pick up" : ": Onto your palm") : null;
            if (me.HcCan(TinyG)) return (me.TinyCanLift() ? key + ": Pick up\n" : "") + jump + ": Up into her arms";
            return TinyInArms ? key + (me.BedAimed() != null ? me.AsHeld ? ": Lay her on the bed" : ": Put her on the bed" : me.AsHeld ? ": Put her down (wakes her)" : ": Put her down") : me.TinyCanLift() ? key + (me.AsLying ? ": Pick up (she sleeps on)\n" : ": Pick up\n") + key + (me._tmFollow ? " x2: Stay here" : " x2: Follow me") + (me._kgOn && !me._tpTouch && me._strokePat.Value && me._headEnabled.Value ? "\nHold the mouse on her head or shoulder: Stroke" : "") : null;
        }

        private bool TinyCanLift()
        {
            var g = TinyG; var cam = Camera.main; var pl = PlayerDriver.LocalPlayer;
            if (g == null || _tinyBusy || _twAt > 0f || _rpOn || _lvOn || TinyInArms || cam == null || !PetYouFree(pl) || _pnOn) return false; float you = pl.playerScale.GetModifiedValue; if (you < 0.7f && !(SameSmall && YouLeft() > 4f)) return false;
            if (Vector3.Distance(pl.transform.position, g.GetPosition()) > TinyReach * (Tall ? 1.3f : you < 0.7f ? you : 1f)) return false;
            Vector3 to = g.GetPosition() + Vector3.up * HipUnit(g) - cam.transform.position;
            return Vector3.Angle(cam.transform.forward, to) <= Mathf.Max(15f, Mathf.Atan2(HipUnit(g), Mathf.Max(0.1f, to.magnitude)) * Mathf.Rad2Deg);
        }

        /// <summary>The walk key while she is small: true = it is ours.</summary>
        private bool TinyKey()
        {
            if (TinyG is null) return false;
            if (!Input.GetKeyDown(_walkKey.Value) || InputTaken || _tinyBusy) return true;
            var sel = UnityEngine.EventSystems.EventSystem.current != null ? UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject : null;
            if (sel != null && sel.GetComponents<Component>().Any(c => c != null && c.GetType().Name.Contains("InputField"))) return true;   // typing
            TinyTap();
            return true;
        }

        private static AnimationClip TinyClip()
        {
            if (_tnLoaded) return _tnClip;
            _tnLoaded = true;
            try
            {
                using (var s = typeof(PokeRunner).Assembly.GetManifestResourceStream("hwc_cradle.bundle"))
                    if (s != null)
                    {
                        var data = new byte[s.Length]; int n = 0, k; while (n < data.Length && (k = s.Read(data, n, data.Length - n)) > 0) n += k;
                        var b = AssetBundle.LoadFromMemory(data);
                        if (b != null) _tnClip = b.LoadAllAssets<AnimationClip>().FirstOrDefault();
                    }
            }
            catch (System.Exception e) { Log.LogWarning("[Tiny] cradle: " + e.Message); }
            Log.LogInfo($"[Tiny] cradle pose: {(_tnClip != null ? _tnClip.name : "missing")}");
            return _tnClip;
        }

        private void TinyLift()
        {
            var g = TinyG; bool palm = Pocket && !SameSmall; var clip = palm ? TinyClipOf("hwc_sitting") : TinyClip(); if (clip == null || g.giantessIK == null) return;
            bool asleep = !palm && AsLying; TinyLifeEnd(); _pkPalm = palm;
            FoursIdle(g); FoursLimbs(g, true);
            _tnGraph = PlayableGraph.Create("HWC.Cradle"); _tnGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var p = AnimationClipPlayable.Create(_tnGraph, clip); p.SetApplyFootIK(false); p.SetApplyPlayableIK(false);
            _tnOut = AnimationPlayableOutput.Create(_tnGraph, "cradle", g.animator); _tnOut.SetSourcePlayable(PalmBed(p)); _tnOut.SetWeight(0f); _tnGraph.Play();
            _tnW = 0f; _tnKnee = _tnKneeV = Vector3.zero; _tnShin = _tnShinV = _tnSide = _tnSideV = _tnCamY = _tnCamV = _tnBob = _tnBobV = 0f;
            TinyHeld = g;
            TinyNoContact(g, true); TinyItems(true); TinyCloth(g, true);
            Found("carry"); Log.LogInfo("[Tiny] she is in your arms");
            try { g.expressionManager.eyeOverride.SetBehaviour(ExpressionEnum.NeutralAlt); g.expressionManager.mouthOverride.SetBehaviour(ExpressionEnum.MouthSmile); } catch { }   // content as long as you hold her
            if (asleep) { AsLift(); return; }
            TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 4f);
            if (_tnLineAt < -900f || Time.time - _tnLineAt > 30f && Random.value < 0.1f)
            {   // the first time, then now and then: "Think you can carry me home, little one?"
                _tnLineAt = Time.time;
                SayIdle(CharacterType.Akipo, new[] { ("AKIPO_DIALOGUE_ENDGAME_CHASE_END_RESULT_11_1", DialogueExpression.Smile) });
            }
        }

        private void TinyDrop()
        {
            var g = TinyHeld; TinyHeld = null; _pkPalm = false; _tsPocket = true;
            if (_tnGraph.IsValid()) _tnGraph.Destroy();
            TinyItems(false);
            if (g == null) return;
            TinyCloth(g, false); TinyNoContact(g, false);
            _tnFace = 0f; try { var ex = g.expressionManager; ex.eyeOverride.ClearEvent(); ex.mouthOverride.ClearEvent(); ex.eyeOverride.ClearBehaviour(); ex.mouthOverride.ClearBehaviour(); } catch { }
            var pl = PlayerDriver.LocalPlayer; var cam = Camera.main;
            Vector3 fwd = cam != null ? Flat(cam.transform.forward).normalized : g.transform.forward; if (fwd == Vector3.zero) fwd = Vector3.forward;
            Vector3 me = pl != null ? pl.transform.position : g.GetPosition(); float you = Pocket && YouScale < 0.7f ? YouScale : 1f; Vector3 pos = me + fwd * you;   // (shrunk yourself: right before you, too)
            // a wall before you: not into it
            if (_tnBody != null) _tnBody.enabled = false;
            if (Physics.SphereCast(me + Vector3.up * 0.9f * you, 0.2f * you, fwd, out var wall, you, ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer), QueryTriggerInteraction.Ignore)
                && wall.collider.GetComponentInParent<Giantess>() == null && wall.collider.GetComponentInParent<PlayerDriver>() == null) pos = me + fwd * Mathf.Max(0.3f * you, wall.distance - 0.1f * you);
            Vector3 footPos = pos, footFwd = fwd; bool byFoot = _szMul == 1f && TinyFootSpot(me, pos, out footPos, out footFwd); if (byFoot) { pos = footPos; fwd = -footFwd; }
            g.SetPosition(pos); g.SetRotation(Quaternion.LookRotation(-fwd));
            _tnFloor = TinyFloorAt(pos, me.y + 0.35f, AttachToGroundBase.GetGroundPosition(pos).y);   // the floor you stand on (upstairs too), not the table
            FoursLimbs(g, false);
            TinyStance(g);
            FoursIdle(g);
            Log.LogInfo($"[Tiny] put down, {(float.IsNaN(_tnFloor) ? "on the ground" : $"on a floor at {_tnFloor:0.00}")} (you at {me.y:0.00}, she at {g.GetPosition().y:0.00})");
            _rpWantAt = byFoot || _szMul != 1f ? -1f : Time.time + PickWait;   // by her foot it is the foot's scene
            if (_szMul == 1f) EvPutDown(pos);
            TinyPassSoon(); if (byFoot) _tlRun = StartCoroutine(TinyFootRun(g, _tfG));
        }

        /// <summary>Right before rendering, after the camera has moved: otherwise she trails a frame behind your view.</summary>
        private void PlaceTiny()
        {
            var g = TinyHeld; var cam = Camera.main;
            if (g is null || g == null || cam == null || !_tnGraph.IsValid()) return;
            float dt = Time.deltaTime;
            _tnW = Mathf.MoveTowards(_tnW, 1f, dt / 0.25f); _tnOut.SetWeight(_tnW);
            if (_pkPalm) { PlacePocket(g, cam); return; }
            Vector3 fwd = Flat(cam.transform.forward).normalized; if (fwd == Vector3.zero) fwd = Flat(cam.transform.up).normalized;
            Vector3 off = TnHold; off.z += 0.08f * Mathf.Max(0f, _szMul - 1f);   // (more of her: only a little to the right, as close as ever; the same as in Manabound)
            float you = Pocket ? YouScale : 1f; off *= you;   // (both of you tiny)
            Vector3 hold = cam.transform.position + fwd * off.x + Vector3.up * off.y + Vector3.Cross(Vector3.up, fwd) * off.z;
            g.transform.SetPositionAndRotation(hold, Quaternion.LookRotation(fwd) * Quaternion.Euler(0f, TnYaw, 0f) * Quaternion.Euler(TnTurn));
            if (dt > 0f) { TinyShins(g, dt, you); TinyNod(g, cam.transform.position.y / you, dt); }
            TinyHead(g); PotionPose(g);
            var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips);   // the seat on your arms, not her feet, goes on the hold point
            if (hips != null) g.transform.position += hold - hips.position;
            if (_debug.Value) ArmsTremble(g);
        }

        /// <summary>Her lower legs hang loose from the knees: a damped pendulum pushed by your walking and turning.</summary>
        private void TinyShins(Giantess g, float dt, float you)
        {
            Transform l = g.animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg), r = g.animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            if (l == null || r == null) return;
            Vector3 k = (l.position + r.position) * 0.5f / you, v = _tnKnee == Vector3.zero ? Vector3.zero : (k - _tnKnee) / dt, acc = (v - _tnKneeV) / dt;
            _tnKnee = k; _tnKneeV = v; dt = Mathf.Min(dt, 0.05f);
            _tnShinV += (-Vector3.Dot(acc, g.transform.forward) * 8f - _tnShin * 30f - _tnShinV * 4f) * dt; _tnShin = Mathf.Clamp(_tnShin + _tnShinV * dt, -12f, 12f);
            _tnSideV += (-Vector3.Dot(acc, g.transform.right) * 4f - _tnSide * 30f - _tnSideV * 4f) * dt; _tnSide = Mathf.Clamp(_tnSide + _tnSideV * dt, -5f, 5f);
            var q = Quaternion.AngleAxis(_tnSide + Mathf.Sin(Time.time * 0.7f + 1f), g.transform.forward) * Quaternion.AngleAxis(_tnShin + Mathf.Sin(Time.time * 1.1f) * 2f, g.transform.right);
            l.rotation = q * l.rotation; r.rotation = q * r.rotation;
        }

        /// <summary>You jump or land: her head nods after it.</summary>
        private void TinyNod(Giantess g, float y, float dt)
        {
            float vy = _tnCamY == 0f ? 0f : (y - _tnCamY) / dt, acc = (vy - _tnCamV) / dt; _tnCamY = y; _tnCamV = vy; dt = Mathf.Min(dt, 0.05f);
            _tnBobV += (-acc * 0.6f - _tnBob * 60f - _tnBobV * 5f) * dt; _tnBob = Mathf.Clamp(_tnBob + _tnBobV * dt, -15f, 15f);
            if (Mathf.Abs(vy) > 2.5f && !Dozes) { if (_tnFace < Time.time + 1f) TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthA, 1.2f); }   // up and down: she laughs
            var n = g.animator.GetBoneTransform(HumanBodyBones.Neck); var h = g.animator.GetBoneTransform(HumanBodyBones.Head);
            if (n != null) n.rotation = Quaternion.AngleAxis(_tnBob * 0.4f, g.transform.right) * n.rotation;
            if (h != null) h.rotation = Quaternion.AngleAxis(_tnBob * 0.6f, g.transform.right) * h.rotation;
        }

        /// <summary>Your hands are full: the held item is put away (the game's own switch).</summary>
        private void TinyItems(bool off)
        {
            var inv = PlayerDriver.LocalPlayer != null ? PlayerDriver.LocalPlayer.inventoryDriver : null;
            if (off && _tnItems == null && inv != null) { inv.DisableActiveItemUsage(false, true); _tnItems = inv; }
            else if (!off) { if (_tnItems != null && _tnItems == inv) inv.RenableActiveItemUsage(false, true); _tnItems = null; }
        }

        /// <summary>In your arms her body touches nothing solid, you included.</summary>
        private void TinyNoContact(Giantess g, bool on)
        {
            foreach (var c in g.GetComponentsInChildren<Collider>(true))
            {
                if (c == null || c.isTrigger) continue;
                if (!_tnUntouched.TryGetValue(c, out var was)) _tnUntouched[c] = was = c.excludeLayers;
                c.excludeLayers = on ? (LayerMask)~0 : was;
            }
            _tnBodyAt = 0f;
        }

        // Small, the game's many little colliders on her are steps for you: you walked up onto her head. So you pass through those, and one
        // upright column stands for her. It reaches well above her head: nothing to step or land on.
        private CapsuleCollider _tnBody; private float _tnBodyAt;
        private void TinyBody(Giantess g, bool on, bool stands = false)   // stands: off for a moment only (walking, a kiss), the floor under her stays known
        {
            bool small = IsTiny(g) && (on || stands || TinyInArms);
            if (!small)
            {
                if (_tnBody != null) Destroy(_tnBody.gameObject);
                _tnBody = null; _tnFloor = float.NaN;
                TinyPass(g, false);
                foreach (var kv in _tnUntouched) if (kv.Key != null) kv.Key.excludeLayers = kv.Value;
                _tnUntouched.Clear(); _headSphereOff.Remove(g);   // (looked at anew now that she is big)
                return;
            }
            if (Time.time >= _tnBodyAt) { _tnBodyAt = Time.time + 0.5f; TinyPass(g, true); }   // (again and again: the game switches some of them off and on, which forgets it)
            if (_tnBody == null)
            {
                var go = new GameObject("HWC.TinyBody"); go.AddComponent<Rigidbody>().isKinematic = true;
                _tnBody = go.AddComponent<CapsuleCollider>(); _tnBody.direction = 1; _tnBody.height = 3f;
            }
            _tnBody.radius = Tall ? 0.34f : 0.2f; _tnBody.height = Tall ? 5f : 3f;
            var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips); Vector3 p = hips != null ? hips.position : g.GetPosition(); p.y = g.GetPosition().y + _tnBody.height * 0.4f;
            _tnBody.transform.position = p;
            var pl = PlayerDriver.LocalPlayer;
            if (on && _tnBody.enabled && pl != null && pl.controller != null)
            {   // you have grown into it (your own size again, right beside her): it lets go of you till you are clear
                var cc = pl.controller.m_CharacterController;
                if (cc != null && Flat(pl.transform.position - p).magnitude < cc.radius * YouScale + _tnBody.radius - 0.05f && Mathf.Abs(pl.transform.position.y - g.GetPosition().y) < 2f) { _tnBody.enabled = false; Log.LogInfo("[Tiny] you stand in her: let through"); return; }
            }
            if (_tnBody.enabled == on) return;
            if (on && pl != null && Flat(pl.transform.position - p).magnitude < (Tall ? 0.75f : 0.55f) && Mathf.Abs(pl.transform.position.y - g.GetPosition().y) < 2f) return;   // not while you stand in it
            _tnBody.enabled = on;
        }

        /// <summary>You were moved or changed size: the game's own colliders of hers forget that they are to let you through. At once anew, and an eye on it.</summary>
        private void TinyPassSoon() { _tnBodyAt = 0f; _stTill = Time.time + 6f; _stAt = 0f; }
        private float _stTill, _stAt; private Vector3 _stWas;
        private static readonly Collider[] StHits = new Collider[32];
        private void StuckLook()
        {
            var pl = PlayerDriver.LocalPlayer; if (Time.time > _stTill || Time.time < _stAt || pl == null || pl.controller == null) return;
            var k = KiriInputManager.Instance; bool go = k != null && !GpOn && (k.GetKey(KiriKey.Up) || k.GetKey(KiriKey.Down) || k.GetKey(KiriKey.Left) || k.GetKey(KiriKey.Right));
            Vector3 at = pl.transform.position; bool stuck = _stAt > 0f && go && (at - _stWas).magnitude < 0.03f; _stAt = Time.time + 0.3f; _stWas = go ? at : Vector3.one * 9999f; if (!stuck) return;
            var cc = pl.controller.m_CharacterController; float s = YouScale; int n = Physics.OverlapCapsuleNonAlloc(at + Vector3.up * 0.4f * s, at + Vector3.up * 1.4f * s, 0.6f * s, StHits, ~0, QueryTriggerInteraction.Ignore); var names = new List<string>();
            for (int i = 0; i < n; i++) if (StHits[i].GetComponentInParent<PlayerDriver>() == null) names.Add(StHits[i].name);
            Log.LogInfo($"[Stuck] you can't move: controller {(cc != null && cc.enabled)}, stunned {pl.stunned}, size {s:0.00}, speed {pl.controller.m_Velocity.magnitude:0.0}; round you: {(names.Count == 0 ? "nothing" : string.Join(", ", names))}");
        }

        private static void TinyPass(Giantess g, bool on)
        {
            var pl = PlayerDriver.LocalPlayer; if (pl == null || g == null) return;
            var mine = pl.GetComponentsInChildren<Collider>(true);
            foreach (var c in g.GetComponentsInChildren<Collider>(true)) if (c != null && !c.isTrigger) foreach (var m in mine) if (m != null) Physics.IgnoreCollision(c, m, on);
        }

        // ---------------------------------------------------------------- indoors: the game stands her on the terrain only, under the floor boards
        private static readonly AccessTools.FieldRef<Giantess, float> TnYTo = AccessTools.FieldRefAccess<Giantess, float>("yOffsetTarget"), TnYVel = AccessTools.FieldRefAccess<Giantess, float>("yOffsetVelocity");
        private static readonly System.Reflection.MethodInfo TnYOff = AccessTools.Method(typeof(Giantess), "GetYOffset");
        private static readonly AccessTools.FieldRef<FootType, Giantess> TnFootOf = AccessTools.FieldRefAccess<FootType, Giantess>("giantess");
        private static readonly AccessTools.FieldRef<ArmatureCollider, Giantess> TnLimbOf = AccessTools.FieldRefAccess<ArmatureCollider, Giantess>("giantess");
        private static readonly AccessTools.FieldRef<ArmatureCollider, Vector3> TnLimbLast = AccessTools.FieldRefAccess<ArmatureCollider, Vector3>("lastPosition");
        private static float _tnFloor = float.NaN;   // the boards she stands on; NaN = the ground

        /// <summary>The highest flat surface at p between from and the ground (no items, nobody's body); NaN = none.</summary>
        private static float TinyFloorAt(Vector3 p, float from, float ground)
        {
            float best = float.NaN; if (from <= ground) return best;
            foreach (var h in Physics.RaycastAll(new Vector3(p.x, from, p.z), Vector3.down, from - ground + 0.05f, ~LayerMask.GetMask("Item", "ItemColliders"), QueryTriggerInteraction.Ignore))
            {
                if (h.normal.y < 0.7f || h.point.y <= ground + 0.002f || h.collider.name.StartsWith("HWC.", System.StringComparison.Ordinal) || h.collider.GetComponentInParent<Giantess>() != null || h.collider.GetComponentInParent<PlayerDriver>() != null) continue;
                if (float.IsNaN(best) || h.point.y > best) best = h.point.y;
            }
            return best;
        }

        /// <summary>After the game has put her on the terrain: up onto the floor above it, if there is one.</summary>
        private static void TinyStand(Giantess g)
        {
            if (IsTiny(g) && DipHeight(g)) { _tnFloor = float.NaN; return; }
            if (!IsTiny(g) || TinyInArms || Instance == null || Instance._tinyBusy || Instance._rpIn) { if (IsTiny(g)) _tnFloor = float.NaN; return; }
            Vector3 p = g.transform.position; float off = ((Vector3)TnYOff.Invoke(g, null)).y, ground = TnYTo(g) + off;
            // (the game has just pulled her down to the terrain: only the floor she was on tells how high to look. She doesn't walk by herself.)
            _tnFloor = TinyFloorAt(p, float.IsNaN(_tnFloor) ? ground + 0.35f : _tnFloor + 0.1f, ground);
            if (!float.IsNaN(_tnFloor)) TnYTo(g) = _tnFloor - off;
            if (p.y < TnYTo(g)) { p.y = TnYTo(g); g.transform.position = p; TnYVel(g) = 0f; }
        }

        // ---------------------------------------------------------------- her face in your arms
        private float _tnFace;
        private void TinySmile(ExpressionEnum eye, ExpressionEnum mouth, float seconds)
        {
            var ex = TinyG != null ? TinyG.expressionManager : null; if (ex == null) return;
            ex.eyeOverride.SetEvent(eye); ex.mouthOverride.SetEvent(mouth); _tnFace = Time.time + seconds;
        }
        private void TinyFaceTick()
        {
            if (_tnFace <= 0f || Time.time < _tnFace) return;
            _tnFace = 0f; var ex = TinyG != null ? TinyG.expressionManager : null; if (ex == null) return;
            ex.eyeOverride.ClearEvent(); ex.mouthOverride.ClearEvent();
        }

        /// <summary>Your walking shakes all of her: her breasts and hair would overreact, so their inertia is damped meanwhile.</summary>
        private void TinyCloth(Giantess g, bool on, float breast = 0.15f, float rest = 0.3f)
        {
            if (!on)
            {
                foreach (var kv in _tnCloth)
                {
                    if (kv.Key == null) continue;
                    var d = kv.Key.SerializeData.inertiaConstraint; d.anchor = kv.Value.anchor; d.anchorInertia = kv.Value.ai; d.worldInertia = kv.Value.world; d.localInertia = kv.Value.local;
                    kv.Key.SetParameterChange();
                }
                _tnCloth.Clear(); return;
            }
            var o = g.variation?.currentOutfitVariation; var skirt = g.giantessIK.skirt != null ? g.giantessIK.skirt.skirtCloth : null;
            foreach (var c in g.GetComponentsInChildren<MagicaCloth>())
            {
                if (c == skirt) continue;
                float f = o != null && (c == o.Breast_L || c == o.Breast_R) ? breast : rest;
                var d = c.SerializeData.inertiaConstraint; _tnCloth[c] = (d.anchor, d.anchorInertia, d.worldInertia, d.localInertia);
                d.anchor = g.transform; d.anchorInertia = f; d.worldInertia *= f; d.localInertia *= f;
                c.SetParameterChange();
            }
        }

        // so small her breast physics (made for a giantess) is far too lively, whatever she does: it only shows in part, and swings out sooner
        private readonly Dictionary<MagicaCloth, (float blend, float damping)> _tnCalm = new Dictionary<MagicaCloth, (float, float)>(); private float _tnCalmAt, _tnCalmMul;
        private void TinyCalm(Giantess g)
        {
            if (Time.time < _tnCalmAt && _tnCalmMul == _szMul) return;
            _tnCalmAt = Time.time + 1f; bool changed = _tnCalmMul != _szMul; _tnCalmMul = _szMul;
            var o = g.variation?.currentOutfitVariation; if (o == null) return;
            foreach (var c in new[] { o.Breast_L, o.Breast_R })
            {
                if (c == null || !changed && _tnCalm.ContainsKey(c)) continue;
                var d = c.SerializeData; if (!_tnCalm.TryGetValue(c, out var b)) { _tnCalm[c] = b = (d.blendWeight, d.damping.value); if (_debug.Value) Log.LogInfo($"[Tiny] breast physics calmed (was: blend {b.blend:0.00}, damping {b.damping:0.00})"); }
                d.blendWeight = b.blend * (Tall ? 0.3f : 0.4f); d.damping.value = Mathf.Max(b.damping, 0.3f); c.SetParameterChange();
            }
        }
        private void TinyCalmEnd()
        {
            foreach (var kv in _tnCalm) if (kv.Key != null) { var d = kv.Key.SerializeData; d.blendWeight = kv.Value.blend; d.damping.value = kv.Value.damping; kv.Key.SetParameterChange(); }
            _tnCalm.Clear(); _tnCalmAt = 0f;
        }

        // ---------------------------------------------------------------- the game's side
        [HarmonyPatch]
        internal static class TinyPatches
        {
            [HarmonyPostfix, HarmonyPatch(typeof(PlayerDriver), "UpdateAim", new System.Type[] { typeof(Vector3) })]
            private static void KissLook(PlayerDriver __instance) { try { KissView(__instance); } catch { } }

            [HarmonyPostfix, HarmonyPatch(typeof(InteractionDriver), nameof(InteractionDriver.GetTargetItemPrompt))]
            private static void Prompt(ref string __result)
            {
                try { var p = TinyPrompt(); if (p != null) __result = TinyInArms || string.IsNullOrEmpty(__result) ? p : __result + "\n" + p; } catch { }
            }

            [HarmonyPostfix, HarmonyPatch(typeof(PlayerDriver), nameof(PlayerDriver.GetSpeedScale))]
            private static void Slower(PlayerDriver __instance, ref float __result) { if (TinyInArms && __instance == PlayerDriver.LocalPlayer) __result *= Tall ? TinyCarrySpeed * 0.8f : Pocket ? 1f : TinyCarrySpeed; }

            // small she is no giantess to the things around her: her limbs and steps push and break nothing
            [HarmonyPrefix, HarmonyPatch(typeof(ArmatureCollider), "FixedUpdate")]
            private static bool NoAura(ArmatureCollider __instance)
            {
                if (TinyG is null || !IsTiny(TnLimbOf(__instance))) return true;
                TnLimbLast(__instance) = __instance.transform.position; return false;
            }
            [HarmonyPrefix, HarmonyPatch(typeof(FootType), nameof(FootType.ApplyStepForceToObjects))]
            private static bool NoStepForce(FootType __instance) => TinyG is null || !IsTiny(TnFootOf(__instance));

            // indoors: on the floor, not on the terrain under it
            [HarmonyPostfix, HarmonyPatch(typeof(Giantess), "UpdateYPosition")]
            private static void Stand(Giantess __instance) { if (!(TinyG is null)) TinyStand(__instance); }
            [HarmonyPostfix, HarmonyPatch(typeof(Giantess), nameof(Giantess.ForceUpdateYOffset))]
            private static void StandNow(Giantess __instance) { if (!(TinyG is null)) TinyStand(__instance); }
            // in a twin's hand
            [HarmonyPrefix, HarmonyPatch(typeof(GiantessAI), nameof(GiantessAI.OnCustomAnimatorIK))]
            private static bool FeetFree(GiantessAI __instance) => !TripFeetFree(__instance.giantess) && (TinyG is null || !TinyFeetFree(__instance.giantess));
            [HarmonyPrefix, HarmonyPatch(typeof(GiantessBehaviourLobbyTwinsIdle), nameof(GiantessBehaviourLobbyTwinsIdle.OnMessageReceived))]
            private static bool TwinTakes(GiantessAI giantessAI, string message)
            {
                if (message != "grab" || giantessAI == null || !TinyPickedBy(giantessAI.giantess)) return true;
                TinyGrabbed(); return false;
            }
            [HarmonyPostfix, HarmonyPatch(typeof(GiantessBehaviourLobbyTwinsIdle), nameof(GiantessBehaviourLobbyTwinsIdle.GetAttentionArea))]
            private static void TwinWatches(GiantessBehaviourLobbyTwinsIdle __instance, GiantessAI giantessAI, ref AttentionArea __result)
            {
                if (giantessAI != null && TwinAsleep(giantessAI.giantess)) { __result = AttentionArea.CreateDisabledAttentionArea(__instance, 67); return; }
                if (giantessAI == null || !TwinLook(giantessAI.giantess, out var at)) return;
                __result = AttentionArea.CreateDetailedAttentionArea(__instance, 66, at, AttentionArea.Area.CreateFaceAreaSoftFocus(), AttentionArea.Area.CreateEyeArea(giantessAI.giantess.scale * 0.5f), canFollowPlayer: false);
            }

            [HarmonyPostfix, HarmonyPatch(typeof(FootType), nameof(FootType.GetFloorPosition))]
            private static void FootFloor(FootType __instance, Vector3 position, ref Vector3 __result)
            {
                if (TinyG is null || float.IsNaN(_tnFloor) || TinyInArms || __result.y >= _tnFloor - 0.002f || !IsTiny(TnFootOf(__instance))) return;
                float f = TinyFloorAt(position, _tnFloor + 0.05f, __result.y);
                if (!float.IsNaN(f)) __result.y = f;
            }

            // light steps: no stomp, shake or wind
            [HarmonyPrefix, HarmonyPatch(typeof(Armature), "PostLateUpdate")]
            private static void Step(Armature __instance) { if (__instance.stepFootEvent > Armature.StepEvent.None && IsTiny(__instance.giantess)) __instance.stepFootEvent = Armature.StepEvent.Light; }
            [HarmonyPrefix, HarmonyPatch(typeof(Armature), nameof(Armature.PlayFootstepScreenShake))]
            private static bool Shake(Armature __instance) => !IsTiny(__instance.giantess);
            [HarmonyPrefix, HarmonyPatch(typeof(FootType), nameof(FootType.ProcessWindImpact))]
            private static bool Wind(FootType __instance) => TinyG is null || !IsTiny(__instance.GetComponentInParent<Giantess>());
        }
    }
}
