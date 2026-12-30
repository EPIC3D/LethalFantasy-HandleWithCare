using BepInEx.Configuration;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// On all fours, you on her back: stroke it for a while and she grows a stage, up to six. Her size changes around the spot she stands on
    /// and FoursGround keeps her lowest point on the ground, so she grows upward. You are taken along. Left alone, or getting up: her own size again.
    /// </summary>
    public partial class PokeRunner
    {
        private const float FgrStep = 1.2f, FgrRub = 8f, FgrSeconds = 4f, FgrHold = 25f, FgrShrink = 10f, FgrShrinkUp = 2f;   // times per stage; seconds: stroking per stage, growing, staying big, shrinking back, the same while she gets up
        private const int FgrStages = 6;
        private ConfigEntry<bool> _foursGrowOn;
        private static Giantess _fgrBreaksG;   // grown away from her own place: she breaks what she touches
        private float _fgrBreakAt;
        private Giantess _fgrG; private float _fgrBase, _fgrFrom, _fgrT, _fgrRubbed, _fgrLastAt; private int _fgrStage; private bool _fgrGrowing, _fgrShrinks;

        private bool FoursGrown(Giantess g) => g != null && _fgrG == g;

        /// <summary>LateUpdate, before her back is worked on. rub: your hands are stroking her back.</summary>
        private void FoursGrow(Giantess g, bool rub)
        {
            bool onHer = FoursOnBack(g, out var pl);
            if (_foursGrowOn.Value && rub && onHer && !_fgrGrowing && _fgrStage < FgrStages && !_amuletGrow.ContainsKey(g) && !IsGrown(g) && !IsGrowing(g))
            {
                _fgrRubbed += Time.deltaTime;
                if (_fgrRubbed >= FgrRub)
                {
                    if (_fgrG != g) { _fgrG = g; _fgrBase = g.scale; _fgrStage = 0; FgrBreakStart(g); }
                    _fgrRubbed = 0f; _fgrStage++; _fgrFrom = g.scale; _fgrT = 0f; _fgrGrowing = true; FgrShrinkSound(g, false, false);
                    Found("back"); Log.LogInfo($"[AllFours] her back stroked: she grows, stage {_fgrStage} (x{Mathf.Pow(FgrStep, _fgrStage):0.00})");
                    try { g.sfxManager?.PlayGrowthStart(); g.fresnelAnimation?.ApplyGrowthSmallBurst(); } catch { }
                }
            }
            if (_fgrG != g) return;
            if (onHer || GrownTouched(g, out _)) _fgrLastAt = Time.time;
            FgrBreak(g);
            float s = g.scale;
            bool up = _fpStep == FpStep.Up || _fpStep == FpStep.Off;
            if (_fgrGrowing && !up)
            {
                _fgrT += Time.deltaTime; _fgrLastAt = Time.time;
                s = Mathf.Lerp(_fgrFrom, _fgrBase * Mathf.Pow(FgrStep, _fgrStage), Mathf.SmoothStep(0f, 1f, _fgrT / FgrSeconds));
                if (_fgrT >= FgrSeconds)
                {
                    _fgrGrowing = false;
                    try { g.sfxManager?.PlayGrowthImpact(); } catch { }
                    if (_talk.Value) try { DialogueManager.Instance?.AddDialgoueGroup(g, g.GetDialogueKey("GROW_END")); } catch { }
                }
            }
            else if (up || Time.time - _fgrLastAt > FgrHold)
            {
                _fgrGrowing = false;
                float full = _fgrBase * (Mathf.Pow(FgrStep, FgrStages) - 1f);
                if (s > _fgrBase) FgrShrinkSound(g, true, false);
                s = Mathf.MoveTowards(s, _fgrBase, full * Time.deltaTime / (up ? FgrShrinkUp : FgrShrink));
                _fgrStage = Mathf.Clamp(Mathf.CeilToInt(Mathf.Log(Mathf.Max(1f, s / _fgrBase), FgrStep) - 0.01f), 0, FgrStages);   // stroked again halfway: on from here
            }
            if (s == g.scale) { if (s == _fgrBase && !_fgrGrowing) { FgrShrinkSound(g, false, true); _fgrG = null; _fgrStage = 0; FgrBreakEnd(); } return; }
            float k = s / g.scale - 1f;
            // The game itself takes you along with the middle of the capsule you stand on; the rest of the way (she gets bigger under you) is ours.
            if (onHer && _solid.TryGetValue((g, FgrBody), out var body) && body != null && body.enabled) _liftCarry += (pl.transform.position - body.transform.position) * k;
            FoursScale(g, s);
        }

        /// <summary>Shrinking back sounds and sparkles as everywhere else: once as it begins, once as she has her own size. (Stroked again halfway: it just ends.)</summary>
        private void FgrShrinkSound(Giantess g, bool on, bool done)
        {
            if (on == _fgrShrinks) return; _fgrShrinks = on; var fx = g != null ? g.sfxManager : null; if (fx == null) return;
            try
            {
                if (on) { Log.LogInfo("[AllFours] she shrinks back"); fx.shrinkingParticleSystem?.Play(); fx.growthStartAudioSource?.PlayAudioOneshot(); return; }
                fx.shrinkingParticleSystem?.Stop(); if (done) { fx.PlayGrowthImpactSmall(); g.UpdateFootstepAudio(); }
            }
            catch { }
        }

        private static int FgrBody => System.Array.FindIndex(SolidParts, p => p.Item1 == HumanBodyBones.Hips);   // (not a static field: SolidParts may not be there yet when it is set)

        private bool FoursOnBack(Giantess g, out PlayerDriver pl)
        {
            pl = PlayerDriver.LocalPlayer;
            if (pl == null || HangingNow || !PetYouFree(pl)) return false;
            PetWhere(g, pl.transform.position, out float d, out _);
            return d < 1.2f && pl.transform.position.y - g.transform.position.y > 0.3f * HipUnit(g);
        }

        private static void FoursScale(Giantess g, float s) { g.scale = s; try { g.UpdateScale(); } catch { } }

        /// <summary>The pose is over, however it ended: her own size at once if she isn't there yet.</summary>
        private void FoursGrowEnd()
        {
            var g = _fgrG;
            _fgrG = null; _fgrStage = 0; _fgrRubbed = 0f; _fgrGrowing = false;
            if (g != null && g.scale != _fgrBase) { Log.LogInfo("[AllFours] her own size again"); FoursScale(g, _fgrBase); }
            FgrShrinkSound(g, false, true); FgrBreakEnd();
        }

        // ---- away from her own place there are houses about: grown, she breaks them (at home nothing changes)
        internal static bool FgrBreaks(Giantess g) => !(_fgrBreaksG is null) && _fgrBreaksG == g;

        private void FgrBreakStart(Giantess g)
        {
            FgrBreakEnd();
            if (!_destroyWhenGrown || !_walkHome.TryGetValue(g, out var h) || Flat(g.GetPosition() - h.pos).magnitude < 0.5f * HipUnit(g)) return;
            _fgrBreaksG = g; HardenColliders(g);
        }

        private void FgrBreakEnd()
        {
            var g = _fgrBreaksG; _fgrBreaksG = null;
            if (g != null && !_hardened.Contains(g)) SoftenColliders(g);
        }

        /// <summary>The game only breaks what a moving limb meets, and growing is too slow for that (and her trunk has no part in it):
        /// while she gets bigger, her whole body asks for it.</summary>
        private void FgrBreak(Giantess g)
        {
            if (!FgrBreaks(g) || !_fgrGrowing || Time.time < _fgrBreakAt) return;
            _fgrBreakAt = Time.time + 0.3f;
            BreakAround(g);
        }

        /// <summary>Whatever breakable her body reaches into now, breaks.</summary>
        private static void BreakAround(Giantess g)
        {
            var by = g.GetComponentInChildren<ArmatureCollider>(); if (by == null) return;
            var head = g.animator.GetBoneTransform(HumanBodyBones.Head); var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips);
            if (head == null || hips == null) return;
            float u = Vector3.Distance(head.position, hips.position), perUnit = by.transform.TransformVector(Vector3.right).magnitude;
            if (!(perUnit > 1e-6f)) return;
            foreach (var (a, b, r) in SolidParts)
            {
                var ta = g.animator.GetBoneTransform(a); if (ta == null) continue;
                var tb = g.animator.GetBoneTransform(b); if (tb == null) tb = ta;
                float rad = r * u / perUnit;   // the capsule is given in the collider's own space
                Vector3 half = by.transform.InverseTransformVector((tb.position - ta.position) * 0.5f);
                var cap = new ArmatureCollider.Capsule(by.transform.InverseTransformPoint((ta.position + tb.position) * 0.5f), rad, 2f * (rad + 1f), half);
                by.ApplyForceToObjectsMovement(cap, new ArmatureCollider.CapsuleProperties(1f, 1f, 5f, 5f), g.GetDestructibleVariables(null, cap));
            }
        }
    }
}
