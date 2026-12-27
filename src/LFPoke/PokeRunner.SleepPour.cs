using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>
    /// Akipo at her usual size asleep on the ground (PokeRunner.Rest.cs), and you with a barrel: she turns onto her back, and at her head E pours it into her mouth. Two bottles of the shrinking one in it: she shrinks to small Akipo's size
    /// without waking, sleeps on where she lay, and can be carried to a bed (PokeRunner.CarryAsleep.cs). The sleepy one: she only sleeps deeper. Water: she opens her eyes for a moment. Anything else gets her up, and then works. Prefix `_as`.
    /// </summary>
    public partial class PokeRunner
    {
        private const float AsLift1 = 1.1f, AsTip = 0.7f, AsPour = 2.8f, AsBack = 1f, AsShrinks = 2.6f;
        private static readonly string[] AsClips = { "hwc_sleep_ground", "hwc_lie_ground_up" };
        private Giantess _asTo; private bool _asUp, _asGo, _asGround, _asRises; private Vector3 _asLocal;

        /// <summary>You come with a barrel (or are pouring): she is to lie on her back.</summary>
        private bool AsNear(Giantess g, float u) { var pl = PlayerDriver.LocalPlayer; return _baRun != null || _baCarry && pl != null && Flat(pl.transform.position - g.GetPosition()).magnitude < 3f * u; }

        /// <summary>Asleep on her back, and you with the barrel at her head.</summary>
        private Giantess AsFor(PlayerDriver pl, Camera cam)
        {
            var g = _baG; if (!_niSleeps || !_niBack || _niWake != 0 || _asUp || _baRun != null || _nbOn || _bsOn || g is null || g == null || g.animator == null || !(TinyG is null)) return null;
            var head = g.animator.GetBoneTransform(HumanBodyBones.Head); if (head == null) return null; Vector3 d = Flat(head.position - pl.transform.position);
            return d.magnitude < 0.35f * HipUnit(g) + 1.5f && Vector3.Angle(Flat(cam.transform.forward), d) < 60f ? g : null;
        }

        private IEnumerator AsPourRun(Giantess g, PlayerDriver pl)
        {
            yield return null; var thing = _baThing; var brew = BrewOf(thing); var kind = brew != null ? brew.kind : Potion.None; _bdMore = brew != null ? brew.more : Potion.None; _bdMuch = brew != null ? brew.much : 1; _bdMoreMuch = brew != null ? brew.moreMuch : 0; Color tint = brew != null ? brew.tint : new Color(0.38f, 0.49f, 0.57f); tint.a = 0.85f;
            var head = g.animator.GetBoneTransform(HumanBodyBones.Head); if (head == null || !MeshPick.MouthPoint(g, out var lip)) { BarrelDown(BarrelGround(pl.transform.position), "no mouth to be found"); _baRun = null; yield break; }
            Vector3 mouth = head.InverseTransformPoint(lip), from = _baPos, you = pl.transform.position, to = Flat(lip - you).normalized; if (to == Vector3.zero) to = Vector3.forward; Vector3 down = BarrelGround(you - to * 0.2f + Vector3.Cross(Vector3.up, to) * 1f);
            Quaternion was = _baRot, level = Quaternion.LookRotation(to), tip = Quaternion.AngleAxis(108f, Vector3.Cross(Vector3.up, to)); Vector3 rim = Vector3.up * BaHigh * 0.5f + to * BaRadius; Log.LogInfo($"[Barrel] into her mouth: {(kind == Potion.None ? "water" : $"{_bdMuch} x {kind}")}, {Vector3.Distance(lip, you):0.0} m away");
            GameObject stream = null; Material mat = null; float sip = 0f; bool wet = true; const float A = AsLift1, B = A + AsTip, C = B + AsPour, D = C + AsBack, End = D + 0.6f;
            for (float t = 0f; t < End; t += Time.deltaTime)
            {
                bool on = g != null && NiAsleep(g) && _baCopy != null && head != null; if (!on) break;
                lip = head.TransformPoint(mouth); float turned = Mathf.SmoothStep(0f, 1f, (t - A) / AsTip) * (1f - Mathf.SmoothStep(0f, 1f, (t - C) / 0.7f)); Quaternion q = Quaternion.Slerp(Quaternion.identity, tip, turned);
                Vector3 over = lip + Vector3.up * 0.38f - q * rim, stand = down + Vector3.up * BaHigh * 0.5f; float back = Mathf.SmoothStep(0f, 1f, (t - C - 0.4f) / (End - C - 0.4f));
                BarrelAt(Vector3.Lerp(Vector3.Lerp(from, over, Mathf.SmoothStep(0f, 1f, t / A)), stand, back) + Vector3.up * 0.4f * Mathf.Sin(back * Mathf.PI), q * Quaternion.Slerp(was, level, Mathf.SmoothStep(0f, 1f, t / A)));
                bool runs = t > A + 0.55f * AsTip && t < C;
                if (runs && stream == null)
                {
                    stream = GameObject.CreatePrimitive(PrimitiveType.Cylinder); stream.name = "HWC.BarrelStream"; Destroy(stream.GetComponent<Collider>()); var sr = stream.GetComponent<Renderer>(); sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mat = new Material(Shader.Find("Sprites/Default")) { color = tint }; sr.sharedMaterial = mat; BarrelSlosh(0.9f, 0f);
                }
                if (stream != null)
                {
                    stream.SetActive(runs); Vector3 top = _baPos + q * rim; float len = Mathf.Max(0.05f, top.y - lip.y + 0.05f), wide = 0.09f * Mathf.Clamp01((C - t) / 0.7f) * (0.9f + 0.1f * Mathf.Sin(t * 31f)); Vector3 mid = (top + lip) * 0.5f;
                    stream.transform.SetPositionAndRotation(mid, Quaternion.FromToRotation(Vector3.up, (top - lip).normalized)); stream.transform.localScale = new Vector3(wide, len * 0.5f, wide);
                }
                if (runs || t > A && t < C) { _niFace = Time.time + 0.3f; BdSnFace(g, ExpressionEnum.Happy, ExpressionEnum.MouthO); }   // (her eyes stay shut)
                if (runs && t > sip) { sip = t + 0.85f; DrinkSound(g, "Cup", false); BarrelSlosh(0.6f, 0f); }
                if (wet && t >= C) { wet = false; BarrelEmpty(); }
                yield return null;
            }
            if (stream != null) Destroy(stream); if (mat != null) Destroy(mat); _baRun = null;
            if (wet) { if (_baThing != null) BarrelDown(down, "she is awake"); yield break; }
            // the empty one stays there; the thing itself is gone until the lobby loads again
            BrewGone(thing); if (_baCopy != null) { var o = _baCopy; o.name = "HWC.BarrelEmpty"; o.transform.SetPositionAndRotation(down + Vector3.up * BaHigh * 0.5f - level * Vector3.Scale(_baMid, _baSize), level); }
            _baCopy = null; _baIn = false; _baThing = null; BarrelKnock(0.5f); if (g == null || !NiAsleep(g)) { if (g != null && kind != Potion.None) BdDrunk(g, kind); yield break; }
            Found("sleeppour"); if (kind == Potion.None) { _niEyesTill = Time.time + NiEyes; _niZ = _niEyesTill + 1.5f; BdSnFace(g, ExpressionEnum.NeutralAlt, ExpressionEnum.MouthSmile); Log.LogInfo("[Rest] only water: she opens her eyes for a moment"); yield break; }
            _bdG = g; _knYours = true; BdDrunk(g, kind);
        }

        /// <summary>From her sleep, every frame: has she been given something? True: it shrinks her now, asleep.</summary>
        private bool AsDrunk(Giantess g)
        {
            if (_bdG is null || _bdG != g || _bdKind == Potion.None) return false; bool alone = _bdMore == Potion.None; float now = Time.time;
            if (_bdKind == Potion.Sleepy && alone) { _bdKind = Potion.None; _bdSleepy = Mathf.Max(_bdSleepy, now + BdSeconds); Log.LogInfo("[Rest] sleepy: she sleeps on, deeper still"); return false; }
            if (_bdKind == Potion.Shrink && alone && _stoneOn.Value && Much(Potion.Shrink) >= 2) { if (now < _bdAt) return false; _bdKind = Potion.None; return true; }
            if (!_asUp) { _asUp = true; Log.LogInfo($"[Rest] {_bdKind} gets her up"); } return false;
        }

        /// <summary>In the same frame in which the rest let go of her: small Akipo from here on, asleep in the same pose.</summary>
        private void AsShrinkStart(Giantess g, FeetSnapshot feet)
        {
            if (g == null || g.animator == null || !InLobbyNow || !(TinyG is null) || TinyClipOf(AsClips[0]) == null || TinyClipOf(AsClips[1]) == null) return;
            _tinyWant = _tinyEnd = false; _bdTall = false; _stoneUp = false; _stoneOpen = true; WalkRemember(g); TinyG = g; _tinyFull = g.scale; _tinyFeet = feet; _tsLocal = _asLocal; _tsHip = -1f; _tsAt = 0f; _szMul = 1f;
            TmForget(); _tmFollow = false; TinyLetGo(g); FoursLimbs(g, true); _tkClose = true; _asGround = true; _asRises = false; NiMeasure(g); _niAll = 1f;
            _tkGraph = PlayableGraph.Create("HWC.SleepSmall"); _tkGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime); var mix = AnimationMixerPlayable.Create(_tkGraph, 2); var c = new AnimationClipPlayable[2];
            for (int i = 0; i < 2; i++) { c[i] = AnimationClipPlayable.Create(_tkGraph, TinyClipOf(AsClips[i])); c[i].SetApplyFootIK(false); c[i].SetApplyPlayableIK(false); c[i].SetSpeed(0); _tkGraph.Connect(c[i], 0, mix, i); mix.SetInputWeight(i, 1f - i); }
            _tkOut = AnimationPlayableOutput.Create(_tkGraph, "sleep", g.animator); _tkOut.SetSourcePlayable(mix); _tkOut.SetWeight(1f); _tkGraph.Play(); TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 2f);
            _tinyBusy = _shrinking = true; _tinyRun = StartCoroutine(AsShrinkRun(g, mix, c));
        }

        private void AsStill(Giantess g) { HoldFidgets(g); var rig = g.attentionManager != null ? g.attentionManager.headRig : null; if (rig != null) rig.weight = 0f; if (_tnFace < Time.time + 0.3f) TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 1.2f); }   // (her eyes are shut in it)

        private IEnumerator AsShrinkRun(Giantess g, AnimationMixerPlayable mix, AnimationClipPlayable[] c)
        {
            float to = TinyMetres / TinyUnits; Vector3 at = g.GetPosition(); Quaternion rot = g.GetRotation(); var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips); Vector3 off = hips != null ? Flat(hips.position - at) : Vector3.zero, mid = at + off;   // (she draws in towards her hips, not her feet)
            TqSeen(); Found("small"); Log.LogInfo($"[Tiny] she shrinks in her sleep: scale {_tinyFull:0.000} -> {to:0.000}, hips {off.magnitude:0.0} m from where she stood"); try { g.sfxManager?.shrinkingParticleSystem?.Play(); g.sfxManager?.growthStartAudioSource?.PlayAudioOneshot(); } catch { }
            for (float t = 0f; t < AsShrinks && g != null; t += Time.deltaTime) { float s = Mathf.Lerp(_tinyFull, to, Mathf.SmoothStep(0f, 1f, t / AsShrinks)); AsStill(g); AsSize(g, s, mid - off * (s / _tinyFull), rot); yield return null; }
            if (g != null)
            {
                AsSize(g, to, mid - off * (to / _tinyFull), rot); try { g.sfxManager?.shrinkingParticleSystem?.Stop(); g.sfxManager?.PlayGrowthImpactSmall(); g.UpdateFootstepAudio(); } catch { }
                _tinyClock = TimeOfDay.Instance != null ? TimeOfDay.Instance.time : 480f; _tinyDay = Mathf.FloorToInt(_tinyClock / TinyDay); Log.LogInfo($"[Tiny] small, and asleep. It is {_tinyClock / 60f % 24f:0.0} h");
            }
            _tinyBusy = _shrinking = false; _tsAt = Time.time + 2.5f; if (g != null) _tlRun = StartCoroutine(AsGroundRun(g, mix, c));
        }
        private static void AsSize(Giantess g, float s, Vector3 at, Quaternion rot) { at.y = AttachToGroundBase.GetGroundPosition(at).y; g.scale = s; g.SetPosition(at); g.SetRotation(rot); try { g.UpdateScale(); g.ForceUpdateYOffset(); } catch { } }

        /// <summary>Small, she sleeps on there until morning (at least a while), or till you call her. Your hand doesn't wake her. Taken up, she doesn't wake.</summary>
        private IEnumerator AsGroundRun(Giantess g, AnimationMixerPlayable mix, AnimationClipPlayable[] c)
        {
            yield return null; float till = Time.time + Random.Range(140f, 200f), lt = 0f, len = c[0].GetAnimationClip().length; string why = null; bool Ok() => g != null && IsTiny(g) && _tkGraph.IsValid();
            while (Ok() && why == null)
            {
                AsStill(g); lt += Time.deltaTime * 0.5f; c[0].SetTime(Mathf.PingPong(lt, len - 0.05f));
                why = _tmCome || _tmFollow ? "you call her" : Time.time > till && NiPartNow() != 3 ? "slept enough" : null; yield return null;
            }
            if (!Ok()) { _tlRun = null; yield break; }
            _asRises = true; Log.LogInfo("[Tiny] wakes up: " + why); TinySmile(ExpressionEnum.NeutralAlt, ExpressionEnum.MouthO, 5f); if (why != "you call her") SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_LEVELSTART_LONGDAY_2_1", DialogueExpression.Shocked), true);   // What a big place!
            const float End = 4.35f; for (float t = -0.7f; t < End; t += Time.deltaTime * 0.95f)
            {
                if (!Ok()) { _tlRun = null; yield break; } HoldFidgets(g); float k = Mathf.SmoothStep(0f, 1f, (t + 0.7f) / 0.7f); mix.SetInputWeight(0, 1f - k); mix.SetInputWeight(1, k); c[1].SetTime(Mathf.Max(0f, t));
                float w = 1f - Mathf.SmoothStep(0f, 1f, (t - End + 0.6f) / 0.6f); _tkOut.SetWeight(w); _niAll = w; yield return null;
            }
            AsGroundOff(); TinyKissStop(); _siNext = Time.time + 60f; _tlRun = null; TinyGesture(g, "hwc_yawn", ExpressionEnum.Happy, ExpressionEnum.MouthA);
        }

        private void AsGroundOff() { if (!_asGround) return; _asGround = _asRises = false; _niAll = _niAmp = 0f; }

        /// <summary>LateUpdate: her body on the ground, not over or in it; she breathes.</summary>
        private void AsGroundPose(Giantess g) { if (!_asGround) return; NiGround(g); _niAmp = Mathf.MoveTowards(_niAmp, _asRises ? 0f : 1f, Time.deltaTime / 1.5f); if (_niAmp > 0f) NiBreathe(g); }
    }
}
