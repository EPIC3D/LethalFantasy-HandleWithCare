using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>Akipo at 3 m sits down on her knees on the ground, as in the game's own lap scene (its clips "Sit Intro / Loop / Outro", taken from her animator): before you when you stay with her, so that you see each other eye to eye, or by herself. Prefix `_kg`.</summary>
    public partial class PokeRunner
    {
        private bool _kgOn; private float _kgNext, _kgUp, _kgBack; private MagicaCloth2.MagicaCloth _kgCloth; private static AnimationClip[] _kgClips;

        private static bool KgClips(Giantess g)
        {
            if (_kgClips != null && _kgClips.All(c => c != null)) return true;
            var all = g.animator != null && g.animator.runtimeAnimatorController != null ? g.animator.runtimeAnimatorController.animationClips : null; if (all == null) return false;
            _kgClips = new[] { "Sit Intro", "Sit Loop", "Sit Outro" }.Select(n => all.FirstOrDefault(c => c != null && c.name.EndsWith("|" + n, System.StringComparison.Ordinal))).ToArray();
            bool ok = _kgClips.All(c => c != null); Log.LogInfo("[Kneel] the game's clips: " + (ok ? string.Join(", ", _kgClips.Select(c => $"{c.name} {c.length:0.0} s{(c.isHumanMotion ? "" : ", not human")}")) : "not all there")); return ok;
        }

        /// <summary>From TallLife, nothing else going on: true = she sits down.</summary>
        private bool TaKneel(Giantess g, PlayerDriver pl, float far)
        {
            float now = Time.time; if (now < _kgNext) return false; bool you = now - _siSince > 5f && far > 2.2f && far < 6f; if (!you && (_tmFollow || far < 6f)) return false;
            _kgNext = now + 5f; Vector3 at = g.GetPosition(), face = you ? Flat(pl.transform.position - at).normalized : g.transform.forward; float y = AttachToGroundBase.GetGroundPosition(at).y;
            if (!float.IsNaN(_tnFloor) || Mathf.Abs(TmFloor(at, at.y + 0.3f) - y) > 0.1f || !KgClips(g)) return false;   // (on the ground itself only)
            for (int i = 0; i < 8; i++) if (Mathf.Abs(AttachToGroundBase.GetGroundPosition(at + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * 0.9f).y - y) > 0.22f) return false;   // (level enough)
            at.y = y; Vector3 knees = at + face * 1.3f, back = at - face * 0.9f; knees.y = TmFloor(knees, y + 0.3f); back.y = TmFloor(back, y + 0.3f); if (!TmClear(g, at, knees) || !TmClear(g, at, back)) return false;
            _kgNext = now + Random.Range(75f, 110f); _tlRun = StartCoroutine(KgRun(g, you, face)); return true;
        }

        private IEnumerator KgRun(Giantess g, bool you, Vector3 face)
        {
            yield return null; float stay = Random.Range(22f, 38f); _szUntil = Mathf.Max(_szUntil, Time.time + stay + 14f);
            bool Fine() => g != null && Tall && TmFree() && !_tinyEnd && !(_twAt > 0f) && !_youSmall;
            if (g != null && Vector3.Angle(g.transform.forward, face) > 12f)
            {   // to you first
                _tmGoal = g.GetPosition(); _tmFace = face; _tmStop = 0.1f; yield return null; yield return null;
                for (float t = 0f; t < 4f && TmBusy; t += Time.deltaTime) yield return null;
                _tmGoal = null; _tmStop = -1f; for (float t = 0f; t < 1f && TmBusy; t += Time.deltaTime) yield return null; _tmArrived = false;
            }
            if (!Fine() || TmBusy || _tkGraph.IsValid() || _tmCome || _poKind != Potion.None) { _tlRun = null; yield break; }
            Log.LogInfo("[Kneel] she sits down on her knees" + (you ? " before you" : ""));
            var ex = g.expressionManager; _tkClose = true; HoldFidgets(g); FoursLimbs(g, true); NiMeasure(g); _niAll = 0f; _kgOn = true;
            _kgUp = ex != null ? ex.sleevesUpTarget : 0f; _kgBack = ex != null ? ex.sleevesBackTarget : 0f; _kgCloth = g.giantessIK.skirt != null ? g.giantessIK.skirt.skirtCloth : null; if (_kgCloth != null && _kgCloth.enabled) _kgCloth.enabled = false; else _kgCloth = null;   // (the skirt follows the animation, as in the game's scene)
            _tkGraph = PlayableGraph.Create("HWC.Kneel"); _tkGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime); var mix = AnimationMixerPlayable.Create(_tkGraph, 3); var c = new AnimationClipPlayable[3];
            for (int i = 0; i < 3; i++) { c[i] = AnimationClipPlayable.Create(_tkGraph, _kgClips[i]); c[i].SetApplyFootIK(false); c[i].SetApplyPlayableIK(false); c[i].SetSpeed(0); _tkGraph.Connect(c[i], 0, mix, i); mix.SetInputWeight(i, i == 0 ? 1f : 0f); }
            _tkOut = AnimationPlayableOutput.Create(_tkGraph, "kneel", g.animator); _tkOut.SetSourcePlayable(mix); _tkOut.SetWeight(0f); _tkGraph.Play();
            TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 5f); StartCoroutine(DownThud(g, 0.3f));
            float down = _kgClips[0].length, loop = _kgClips[1].length, rise = _kgClips[2].length, lt = 0f; string why = null; bool said = false; float walked = 0f;
            for (float t = 0f; why == null; t += Time.deltaTime)
            {
                if (g == null || !_tkGraph.IsValid()) { _tlRun = null; yield break; }
                HoldFidgets(g); Sleeves(ex, 100f, 100f, true); c[0].SetTime(Mathf.Min(t, down - 0.01f)); float k = Mathf.SmoothStep(0f, 1f, (t - down + 0.35f) / 0.35f); if (k > 0f) { lt += Time.deltaTime; c[1].SetTime(Mathf.Repeat(lt, loop)); }
                mix.SetInputWeight(0, 1f - k); mix.SetInputWeight(1, k); _tkOut.SetWeight(Mathf.SmoothStep(0f, 1f, t / 0.35f)); _niAll = Mathf.SmoothStep(0f, 1f, (t - down * 0.5f) / (down * 0.5f));
                var pl = PlayerDriver.LocalPlayer; float far = pl != null ? Flat(pl.transform.position - g.GetPosition()).magnitude : 99f; walked = (you || _tmFollow) && far > 7f ? walked + Time.deltaTime : 0f;
                if (_tpTouch) { stay = Mathf.Max(stay, t - down + 10f); _szUntil = Mathf.Max(_szUntil, Time.time + 24f); said = true; }   // (your hand on her head: she stays for it)
                if (!said && t > down + 1.5f && far < 7f) { said = true; if (Time.time > _taSay && !(DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress)) TaWord(TaLines, ref _taSaid); }
                if (t > down) why = !Fine() ? "something else" : _tmCome ? "you call her" : _poKind != Potion.None || Time.time < _poLove ? "a potion" : walked > 1f ? "you go" : t > down + stay ? "sat enough" : null;
                yield return null;
            }
            Log.LogInfo("[Kneel] up again: " + why);
            for (float t = 0f; t < rise; t += Time.deltaTime)
            {
                if (g == null || !_tkGraph.IsValid()) { _tlRun = null; yield break; }
                HoldFidgets(g); Sleeves(ex, _kgUp, _kgBack, true); lt += Time.deltaTime; c[1].SetTime(Mathf.Repeat(lt, loop)); c[2].SetTime(Mathf.Min(t, rise - 0.01f)); float k = Mathf.SmoothStep(0f, 1f, t / 0.35f); mix.SetInputWeight(0, 0f); mix.SetInputWeight(1, 1f - k); mix.SetInputWeight(2, k);
                _niAll = 1f - Mathf.SmoothStep(0f, 1f, t / (rise * 0.6f)); _tkOut.SetWeight(1f - Mathf.SmoothStep(0f, 1f, (t - rise + 0.45f) / 0.45f)); yield return null;
            }
            _tlRun = null; TinyKissStop(); _taNext = Time.time + Random.Range(2f, 4f);
        }

        /// <summary>LateUpdate: her knees on the ground, not in it.</summary>
        private void KgPose(Giantess g) { if (_kgOn) NiGround(g); }

        /// <summary>From TinyKissStop, however it ended.</summary>
        private void KgOff()
        {
            if (!_kgOn) return; _kgOn = false; _niAll = 0f; if (_kgCloth != null) _kgCloth.enabled = true; _kgCloth = null;
            var g = TinyG; var ex = g is null || g == null ? null : g.expressionManager; if (ex != null) { ex.sleevesUpTarget = _kgUp; ex.sleevesBackTarget = _kgBack; }
        }
    }
}
