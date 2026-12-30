using System.Collections;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>
    /// The rainbow potion makes her dance (Mixamo). Small Akipo: a rumba on the spot, a few rounds at a time, facing you. Akipo at her usual size, out of a barrel: a stomping one, a few steps
    /// forward and back again; every foot that comes down is one of the game's own steps (sound, dust, shake). She looks for free, level ground first; if there is none she dances all the same, and what she meets breaks or flies (setting DestroyWhenGrown). Tiny, on your palm: she gets up and dances there; on the ground, she dances instead of waving to you. Lobby only.
    /// </summary>
    public partial class PokeRunner
    {
        private float _daNext, _daOff, _daW, _daToe; private bool _daOn, _daStop; private Giantess _daG; private System.Action _dDance;

        private float _daSaid = -999f;
        /// <summary>One line to it, not at every round.</summary>
        private void DanceSay()
        {
            if (Time.time - _daSaid < 75f) return; _daSaid = Time.time;
            SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_LEVELSTART_GENERIC_24", DialogueExpression.Happy), true);   // All this space, a girl just might start dancing
        }

        // ---------------------------------------------------------------- small
        /// <summary>From TinyActs: nothing else to do.</summary>
        private bool TinyDance(Giantess g, float far)
        {
            float now = Time.time; if (now >= _poRain - 3f || now < _daNext || _tgReply != null || TmBusy || _poKind != Potion.None || _cuHers != null || InputTaken || _tmCome || far > (_tmFollow ? TmFar : 25f)) return false;
            const string name = "hwc_dance_rumba"; var clip = TinyClipOf(name); if (clip == null) return false; int rounds = Mathf.Clamp((int)((_poRain - now) / clip.length), 1, 5);
            TinyGesture(g, name, ExpressionEnum.Happy, ExpressionEnum.MouthA, idle: true, faceYou: true, rounds: rounds); if (_tlRun == null) return false;
            _daNext = now + clip.length * rounds + Random.Range(1.5f, 3f); Found("dance"); DanceSay(); Log.LogInfo($"[Dance] small: {name}, {rounds} rounds"); return true;
        }

        // ---------------------------------------------------------------- tiny, on your palm
        private const string DaTiny = "hwc_dance_tiny"; private AnimationClipPlayable _daPalm; private float _daPalmK, _daPalmW, _daPalmT; private bool _daPalmOn;
        /// <summary>From PalmBed: the third clip beside sitting and lying.</summary>
        private void PalmDanceClip()
        {
            _daPalmK = _daPalmW = _daPalmT = 0f; _daPalmOn = false; _daPalm = default; var clip = TinyClipOf(DaTiny); if (clip == null) return;
            _daPalm = AnimationClipPlayable.Create(_tnGraph, clip); _daPalm.SetApplyFootIK(false); _daPalm.SetApplyPlayableIK(false); _daPalm.SetSpeed(0); _tnGraph.Connect(_daPalm, 0, _plMix, 2); _plMix.SetInputWeight(2, 0f);
        }

        /// <summary>From PalmLie, every frame: up on her feet and down again. Poked, stroked, spoken to or poured over, she sits down.</summary>
        private float PalmDance(float lie)
        {
            if (!_daPalm.IsValid()) return _daPalmW = 0f; float now = Time.time, dt = Time.deltaTime;
            bool on = now < _poRain - 1f && lie <= 0f && !Dozes && !PpOn && !_pkRub && _pkQ == null && _pkKissAt < 0f && _pkNear <= 0f && _pgAt < 0f && _psAt < 0f && !_pnOn && !PourOn && !_pourBig && !_tinyEnd && _poKind == Potion.None && _cuHers == null;
            if (on && !_daPalmOn) { if (_daPalmK <= 0f) _daPalmT = 0f; Found("dance"); Log.LogInfo("[Dance] on your palm"); TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthA, 5f); } _daPalmOn = on;
            _daPalmK = Mathf.MoveTowards(_daPalmK, on ? 1f : 0f, dt / (on ? 0.7f : 0.45f)); _daPalmW = Mathf.SmoothStep(0f, 1f, _daPalmK);
            if (_daPalmK > 0f) { _daPalmT = Mathf.Repeat(_daPalmT + dt, TinyClipOf(DaTiny).length - 0.02f); _daPalm.SetTime(_daPalmT); if (on && _tnFace < now + 0.3f) TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 1.2f); }
            _plMix.SetInputWeight(2, _daPalmW); return _daPalmW;
        }

        /// <summary>Where she has to be for her soles to be on your palm (the clip sways her about, so not by her hips).</summary>
        private Vector3 PalmStand(Giantess g, Vector3 seat, Vector3 now)
        {
            float low = float.MaxValue; Vector3 feet = Vector3.zero; int n = 0;
            foreach (var b in new[] { HumanBodyBones.LeftToes, HumanBodyBones.RightToes, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot }) { var t = g.animator.GetBoneTransform(b); if (t == null) continue; low = Mathf.Min(low, t.position.y); feet += t.position; n++; }
            if (n == 0) return now; feet /= n; Vector3 at = now + Flat(seat - feet); at.y = now.y + seat.y + 0.02f * _szMul - low; return at;
        }

        // ---------------------------------------------------------------- big
        // Of the clip: when each foot leaves the ground and comes down again (s; + right, - left), and how far on she is every 0.6 s (hip heights; taken out of the clip in BuildKiss: she herself moves instead)
        private static readonly float[] DaUp = { 0.08f, -0.72f, 1.32f, 1.92f, -2.55f, -3.08f, 3.72f, -4.32f, 4.93f, -5.56f }, DaDown = { 0.53f, -1.13f, 1.77f, 2.34f, -2.97f, -3.56f, 4.18f, -4.77f, 5.36f, -5.98f };
        private static readonly Vector2[] DaWay = { new Vector2(0f, 0f), new Vector2(0.06f, 0.24f), new Vector2(0.01f, 0.39f), new Vector2(0.09f, 0.47f), new Vector2(0.23f, 0.46f), new Vector2(0.19f, 0.45f), new Vector2(0.19f, 0.47f), new Vector2(0.27f, 0.81f), new Vector2(0.18f, 1.03f), new Vector2(0.13f, 1.22f), new Vector2(0.02f, 1.31f), new Vector2(0f, 1.36f) };
        private const float DaLen = 6.1f;
        private static Vector2 DaAt(float t) { if (t >= 6f) return Vector2.Lerp(DaWay[10], DaWay[11], (t - 6f) / 0.1f); int i = Mathf.Clamp((int)(t / 0.6f), 0, 9); return Vector2.Lerp(DaWay[i], DaWay[i + 1], t / 0.6f - i); }

        /// <summary>From BdTick.</summary>
        private void DanceTick(Giantess g, PlayerDriver pl)
        {
            float now = Time.time; if (now >= _bdRain - 6f || now < _daNext || _daOn) return; _daNext = now + 1f;
            if (_bdKind != Potion.None || now < _bdSleepy || _bdSnAt >= 0f || _itOn || _niOn || _bsOn || !BdIdle(g) || g.aiLogic.nextBehaviourQueue.behaviour != null || !RoamNoAllowed(g) || IsClimbing() || HangingNow || _baCarry || _tinyWant || _sgOn || _gpWait != null || _followG == g || TinyClipOf("hwc_dance_stomp") == null) return;
            if (OnHer(g, pl.transform.position, HipUnit(g)) || DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress) return;
            StartCoroutine(DanceRun(g));
        }

        /// <summary>Which way from here: straight on (the first time), else about, or whatever is free; else through what breaks; else a shorter way; at the very least nearly on the spot. why: what was in the way at first.</summary>
        private void DaTurn(Giantess g, Vector3 at, bool about, out float turn, out string why)
        {
            why = null; turn = 0f; string first = null; Vector3 ahead = Flat(g.transform.forward).normalized;
            foreach (float much in new[] { 1f, 0.6f }) foreach (bool wreck in _destroyWhenGrown ? new[] { false, true } : new[] { false }) foreach (float a in about ? new[] { 180f, -150f, 150f, 90f, -90f, 0f } : new[] { 0f, 45f, -45f, 90f, -90f, 135f, -135f, 180f }) { turn = a; if (DaRoom(g, at, Quaternion.Euler(0f, a, 0f) * ahead, much, wreck, out why)) { _daMuch = much; why = first; return; } first = first ?? why; }
            why = first; turn = 0f; _daMuch = 0.15f;
        }

        private float _daMuch = 1f;
        /// <summary>much: how much of her way she takes; wreck: what can break is no hindrance.</summary>
        private bool DaRoom(Giantess g, Vector3 at, Vector3 dir, float much, bool wreck, out string why)
        {
            why = null; float u = HipUnit(g), y0 = AttachToGroundBase.GetGroundPosition(at).y; Vector3 side = Vector3.Cross(Vector3.up, dir); float len = 1.36f * much + 0.19f; int mask = ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer);
            for (float d = 0f; d <= len + 0.01f; d += 0.19f) foreach (float s in new[] { 0.05f, 0.05f + 0.35f * much, 0.05f - 0.35f * much })
            {
                if (!Physics.Raycast(at + (dir * d + side * s) * u + Vector3.up * 2f * u, Vector3.down, out var hit, 6f * u, 1 << AttachToGroundBase.groundLayer, QueryTriggerInteraction.Ignore)) { why = "the edge"; return false; }
                if (Mathf.Abs(hit.point.y - y0) > 0.12f * u) { why = "not level"; return false; }
            }
            var pl = PlayerDriver.LocalPlayer; if (pl != null) { Vector3 p = Flat(pl.transform.position - at); float along = Mathf.Clamp(Vector3.Dot(p, dir), 0f, len * u); if ((p - dir * along).magnitude < 0.35f * u) { why = "you"; return false; } }
            foreach (float h in new[] { 0.36f, 1.1f }) foreach (var c in Physics.OverlapCapsule(at + Vector3.up * h * u, at + dir * len * u + Vector3.up * h * u, 0.32f * u, mask, QueryTriggerInteraction.Ignore))
            {
                if (WalkIgnores(c) || IsHers(c, g) || c.name.StartsWith("HWC.", System.StringComparison.Ordinal)) continue; if (c.GetComponentInParent<Giantess>() != null) { why = "a twin"; return false; }
                if (c.bounds.size.y < 0.1f * u && c.bounds.size.x < 0.4f * u && c.bounds.size.z < 0.4f * u) continue;   // (a barrel, a crate)
                if (wreck) { var d = c.GetComponentInParent<DestructibleParent>(); if (d != null && !d.undestructible || c.GetComponentInParent<HouseBuildingData>() != null) continue; }
                why = c.name; return false;
            }
            return true;
        }

        private bool DaOk(Giantess g) => g != null && g.animator != null && InLobbyNow && TinyG is null && !(_baG is null) && _baG == g && !(_bdG is null) && !IsGrown(g) && !IsGrowing(g) && !_shrinking && Time.frameCount - Plugin_Active.HeldFrame > 3 && g.aiLogic != null && g.aiLogic.currentBehaviour is GiantessBehaviourStandIdle;
        private bool DaCalled(Giantess g) => _daStop || g.aiLogic.nextBehaviourQueue.behaviour != null || _tinyWant || _sgOn || _gpWait != null || _baCarry || _bdKind != Potion.None || !RoamNoAllowed(g) || IsClimbing() || HangingNow;

        private static float DaToes(Giantess g)
        {
            float low = float.MaxValue; foreach (var (toe, foot) in new[] { (HumanBodyBones.LeftToes, HumanBodyBones.LeftFoot), (HumanBodyBones.RightToes, HumanBodyBones.RightFoot) }) { var t = g.animator.GetBoneTransform(toe) ?? g.animator.GetBoneTransform(foot); if (t != null) low = Mathf.Min(low, t.position.y); }
            return low - AttachToGroundBase.GetGroundPosition(g.GetPosition()).y;
        }

        private IEnumerator DanceRun(Giantess g)
        {
            _daOn = true; _daStop = false; _daG = g; _baG = g; WalkRemember(g); float u = HipUnit(g), pace = Mathf.Clamp(Mathf.Sqrt(8f / u), 0.5f, 0.95f), yLerp = g.yOffsetLerp; var feet = SnapFeet(g); int runs = 0, steps = 0; bool called = false;
            _daOff = _daW = 0f; _daToe = DaToes(g); Found("dance"); DanceSay(); Log.LogInfo($"[Dance] she dances ({u:0.0} m up to her hips, pace {pace:0.00})"); float breakAt = 0f;
            try
            {
                HoldFidgets(g); FoursLimbs(g, true);
                _baGraph = PlayableGraph.Create("HWC.Dance"); _baGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime); var c = AnimationClipPlayable.Create(_baGraph, TinyClipOf("hwc_dance_stomp")); c.SetApplyFootIK(false); c.SetApplyPlayableIK(false); c.SetSpeed(0);
                var res = AnimationPlayableOutput.Create(_baGraph, "dance", g.animator); res.SetSourcePlayable(c); res.SetWeight(0f); _baGraph.Play(); _baFree = true; _baPlant = false; BdFace(ExpressionEnum.Happy, ExpressionEnum.MouthA, 999f);
                bool more = true; float fade = 0f;
                while (more)
                {
                    DaTurn(g, g.GetPosition(), runs > 0, out float turn, out string why); Log.LogInfo($"[Dance] round {runs + 1}: turn {turn:0}, {_daMuch:0.00} of her way{(why != null ? ", in the way: " + why : "")}");
                    runs++; int up = 0, down = 0; Vector3 at = g.GetPosition(); Quaternion rot0 = g.GetRotation(), rot = rot0; Vector2 was = Vector2.zero;
                    for (float t = 0f; t < DaLen;)
                    {
                        if (!DaOk(g) || !_baGraph.IsValid()) yield break; HoldFidgets(g); _daLight = g; _daLightTill = Time.time + 1f; c.SetTime(Mathf.Min(t, DaLen - 0.005f)); fade = Mathf.MoveTowards(fade, 1f, Time.deltaTime / 0.35f); _daW = Mathf.SmoothStep(0f, 1f, fade); res.SetWeight(_daW);
                        // (round she goes on one foot, while the other is in the air: half of it with each of the first two steps)
                        rot = Quaternion.Euler(0f, turn * 0.5f * (Mathf.SmoothStep(0f, 1f, (t - 0.08f) / 0.44f) + Mathf.SmoothStep(0f, 1f, (t - 0.7f) / 0.42f)), 0f) * rot0;
                        Vector2 w = DaAt(t), d = w - was; was = w; at += rot * new Vector3(d.x, 0f, d.y) * u * _daMuch; at.y = WalkHeight(g, at); g.SetPosition(at); g.SetRotation(rot);
                        if (_destroyWhenGrown && Time.time >= breakAt) { breakAt = Time.time + 0.3f; BreakAround(g); }   // (whatever she touches breaks or flies)
                        var rig = g.attentionManager != null ? g.attentionManager.headRig : null; if (rig != null) rig.weight = Mathf.Min(rig.weight, 1f - 0.75f * _daW);
                        if (up < DaUp.Length && t >= Mathf.Abs(DaUp[up])) { DaFoot(g, DaUp[up] > 0f).raiseFootEvent = Armature.RaiseEvent.Normal; up++; }
                        if (down < DaDown.Length && t >= Mathf.Abs(DaDown[down])) { DaLand(g, DaDown[down] > 0f, u); down++; steps++; if (DaCalled(g)) { called = true; break; } }   // (both feet are down now)
                        yield return null; t += Time.deltaTime * pace;
                    }
                    more = !called && runs < 4 && (runs % 2 == 1 || Time.time < _bdRain - 14f);
                }
                // ---- her own stance again
                for (float t = fade; t > 0f; t -= Time.deltaTime / 0.45f) { if (!DaOk(g) || !_baGraph.IsValid()) yield break; HoldFidgets(g); _daW = Mathf.SmoothStep(0f, 1f, t); res.SetWeight(_daW); yield return null; }
            }
            finally
            {   // (whatever happens: her body is the game's again)
                bool call = _daStop; _daOn = _daStop = false; _daW = _daOff = 0f; _daG = null; _daNext = Time.time + Random.Range(5f, 9f); BarrelFree(g); BdFaceOff();
                if (g != null && g.animator != null)
                {
                    g.yOffsetLerp = yLerp; PlaceFeet(g, feet); try { g.ForceUpdateYOffset(); FoursReground(g); foreach (bool right in new[] { false, true }) DaFoot(g, right).footType.SetMapColliderState(true); } catch { }
                    if (InLobbyNow && g.aiLogic != null && g.aiLogic.currentBehaviour is GiantessBehaviourStandIdle) { var ai = g.aiLogic; var next = ai.nextBehaviourQueue; var path = ai.nextMovementPath; IdleAnew(g); if (next.behaviour != null) { ai.nextBehaviourQueue = next; ai.nextMovementPath = path; } }
                }
                if (!(_baG is null) && _baG == g) _baG = null; Log.LogInfo($"[Dance] over: {runs} rounds, {steps} steps{(call ? ", you call her" : called ? ", something calls her" : "")}"); if (call && g != null && InLobbyNow) _niCall = Time.time + 0.6f;
            }
        }

        /// <summary>Her steps in the dance are for the ears and the ground only: no shock wave throws you, nothing hurts (only right beside her foot you are pushed away: DaPush). (And a moment after it: the last one is still on its way.)</summary>
        private static bool DaSteps(Giantess g) => !(_daLight is null) && g != null && _daLight == g && Time.time < _daLightTill;
        private static Giantess _daLight; private static float _daLightTill;

        private static Armature DaFoot(Giantess g, bool right) => right ? g.giantessIK.rightFootIK.armature : g.giantessIK.leftFootIK.armature;

        /// <summary>A foot comes down: the game's own step.</summary>
        private void DaLand(Giantess g, bool right, float u)
        {
            var arm = DaFoot(g, right); arm.stepFootEvent = Armature.StepEvent.Step;
            var t = g.animator.GetBoneTransform(right ? HumanBodyBones.RightFoot : HumanBodyBones.LeftFoot); if (t == null) return; float k = 1f - Mathf.Clamp01(Vector3.Distance(PlayerDriver.GetPlayerPosition(), t.position) / (4f * u)); if (k > 0.05f) Sig("Jolt", 0.5f * k); DaPush(g, t.position, u);
        }

        private const float DaPushFar = 0.5f, DaPushUnder = 0.2f; private float _daPushed;   // hip heights from the foot that comes down: pushed away; as good as under it: harder
        /// <summary>Right beside the foot that comes down you are pushed away from it (a step or two farther off nothing happens: you can watch her dance).</summary>
        private void DaPush(Giantess g, Vector3 foot, float u)
        {
            var pl = PlayerDriver.LocalPlayer; if (pl == null || pl.controller == null || pl.footGrabbed || pl.stunned || pl.killed || Time.time < _daPushed) return;
            Vector3 at = pl.transform.position, off = Flat(at - foot); float far = off.magnitude / u; if (far > DaPushFar || Mathf.Abs(at.y - g.GetPosition().y) > 0.4f * u) return;
            Vector3 body = Flat(at - g.GetPosition()); off = (off.sqrMagnitude > 0.01f ? off.normalized : Vector3.zero) + (body.sqrMagnitude > 0.01f ? body.normalized : Vector3.zero) * 0.7f; off = off.sqrMagnitude > 0.01f ? off.normalized : g.transform.right;   // (away from the foot, and out from between her legs)
            float hard = far < DaPushUnder ? 1.2f : Mathf.Lerp(1f, 0.6f, Mathf.InverseLerp(DaPushUnder, DaPushFar, far)); _daPushed = Time.time + 0.9f; pl.Knockup(off, hard); CameraShake.Shake(0.35f, 0.5f * hard); Log.LogInfo($"[Dance] her foot comes down {far:0.00} hip heights from you: pushed away ({hard:0.0})");
        }

        /// <summary>LateUpdate: in this dance one foot is always on the ground, so the lower one is put where her soles were as she stood.</summary>
        private void DancePose()
        {
            var g = _daG; if (g is null || g == null || g.animator == null) return; var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips); if (hips == null) return; float u = HipUnit(g);
            _daOff = Mathf.MoveTowards(_daOff, Mathf.Clamp(_daToe - DaToes(g), -0.12f * u, 0.12f * u), 0.6f * u * Time.deltaTime); hips.position += Vector3.up * _daOff * _daW;
        }
    }
}
