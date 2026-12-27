using System.Collections;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Two potions at work in small Akipo at the same time do something of their own. Rainbow and glow: little fireworks out of her hair. Hiccups and
    /// growing: every hiccup leaves her a bit bigger. Sleepy and in love: she wants you in bed beside her, close. (Growing and in love: PokeRunner.LoveCarry.cs.)
    /// </summary>
    public partial class PokeRunner
    {
        private bool _mxFire; private float _mxFireNext, _mxCud; private bool _mxHic; private float _mxFrom, _mxTo = -1f;
        private float _mxNear, _mxNearTo, _mxNearV; private const float MxNear = 0.1f, MxClose = 0.18f, MxKiss = 0.22f;   // in bed: how far you move over to her, and for the kiss (m)
        private const float MxHicMost = 2.8f;   // against her small size
        private void MixReset() { _mxFire = _mxHic = false; _mxCud = 0f; _mxTo = -1f; }

        /// <summary>Update, from PotionTick (not at midnight).</summary>
        private void MixTick(Giantess g)
        {
            float now = Time.time;
            // ---- fireworks
            bool fire = now < _poRain && now < _poGlow;
            if (fire && !_mxFire)
            {
                _mxFire = true; _mxFireNext = now + 0.6f; _poRain = _poGlow = Mathf.Max(now + 40f, _poRain, _poGlow); Found("fireworks"); Log.LogInfo("[Mix] rainbow and glow: fireworks");
                TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, 3f); SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_RECOIL_START_9", DialogueExpression.Shocked), true);   // Did someone set off fireworks…
            }
            if (!fire) _mxFire = false;
            else if (now >= _mxFireNext) { _mxFireNext = now + Random.Range(0.6f, 1.5f); StartCoroutine(MixRocket(g)); }
            // ---- to bed with you
            if (_mxCud <= 0f && _szMul == 1f && now < _poLove && now < _poDrowsy) { _mxCud = now + 240f; Found("cuddle"); Log.LogInfo("[Mix] sleepy and in love: she wants you beside her"); }
            if (_mxCud > 0f && now > _mxCud) _mxCud = 0f;
            if (!Tall) _mxHic = false;
        }

        /// <summary>One little rocket: up from her hair, and it bursts.</summary>
        private IEnumerator MixRocket(Giantess g)
        {
            var head = g != null && g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null; if (head == null) yield break;
            float u = IsTiny(g) ? Mathf.Clamp(_szMul, 0.25f, 2.5f) : HipUnit(g), high = Random.Range(0.8f, 1.5f) * u; Vector3 from = head.position + Vector3.up * 0.2f * u, way = (Vector3.up + new Vector3(Random.Range(-0.35f, 0.35f), 0f, Random.Range(-0.35f, 0.35f))).normalized;
            if (Physics.Raycast(from, way, out var roof, high + 0.3f * u, ~LayerMask.GetMask("Item", "ItemColliders"), QueryTriggerInteraction.Ignore) && roof.collider.GetComponentInParent<Giantess>() != g) high = Mathf.Max(0.1f, roof.distance - 0.3f * u);
            Color c = Color.HSVToRGB(Random.value, 0.75f, 1f), c2 = Color.HSVToRGB(Random.value, 0.6f, 1f);
            var ps = MakeSparks(null, c); if (ps == null) yield break; ps.name = "HWC.Firework"; Destroy(ps.gameObject, 3.5f); var m = ps.main; m.gravityModifier = 0.07f * u;
            const float Up = 0.55f; float trail = 0f;
            for (float t = 0f; t < Up && ps != null; t += Time.deltaTime)
            {
                float k = t / Up; if (t >= trail) { trail = t + 0.025f; ps.Emit(new ParticleSystem.EmitParams { position = from + way * high * (1f - (1f - k) * (1f - k)), velocity = Random.insideUnitSphere * 0.08f * u, startSize = 0.045f * u, startLifetime = 0.35f, startColor = Color.Lerp(c, Color.white, 0.5f) }, 1); }
                yield return null;
            }
            if (ps == null || g == null) yield break;
            Vector3 at = from + way * high; float speed = Random.Range(0.6f, 0.95f) * u;
            for (int i = 0; i < 60; i++) ps.Emit(new ParticleSystem.EmitParams { position = at, velocity = Random.onUnitSphere * speed * Random.Range(0.8f, 1.05f), startSize = Random.Range(0.035f, 0.07f) * u, startLifetime = Random.Range(0.6f, 1.2f), startColor = i % 3 == 0 ? c2 : c }, 1);
            FunSound(g, ref _popClip, MakePop, Random.Range(0.55f, 0.8f));
        }

        /// <summary>At a hiccup: does it make her grow? (Big already, and there is room.)</summary>
        private bool MixHic(Giantess g)
        {
            if (!Tall || !HicStands(g) || _szMul >= MxHicMost - 0.01f || TinyRoom(g, g.GetPosition(), HipUnit(g) * 1.12f, out _, out _) != 0) return false;
            if (!_mxHic) { _mxHic = true; _poHic = Mathf.Max(_poHic, Time.time + 40f); Found("hicgrow"); Log.LogInfo("[Mix] hiccups and growing: bigger with each one"); }
            _szUntil = Mathf.Max(_szUntil, _poHic + 8f); _mxFrom = _szMul; _mxTo = Mathf.Min(MxHicMost, _szMul * 1.09f);
            try { g.fresnelAnimation?.ApplyGrowthSmallBurst(); g.sfxManager?.PlayGrowthImpactSmall(); } catch { }
            if (_debug.Value) Log.LogInfo($"[Mix] hic: {TinyMetres * _mxTo:0.00} m"); return true;
        }
        /// <summary>k: 0 to 1 through the hiccup; a jerk too far, and back a little.</summary>
        private void MixHicGrow(Giantess g, float k)
        {
            _szMul = Mathf.Lerp(_mxFrom, _mxTo, Mathf.SmoothStep(0f, 1f, k * 1.6f)); if (HicStands(g)) HicSize(g, 0.05f * Mathf.Sin(Mathf.Clamp01(k) * Mathf.PI)); else k = 1f;
            if (k >= 1f) _mxTo = -1f;
        }

        /// <summary>In bed, cuddled up to you: a kiss good night.</summary>
        private IEnumerator MixNightKiss(Giantess g)
        {
            for (float t = 0f; t < 9f && _bsOn && (_slTurn < 0.95f || t < 2.5f); t += Time.deltaTime) yield return null;
            if (!_bsOn || g == null || g.animator == null) yield break;
            _mxNearTo = MxClose; Log.LogInfo("[Mix] closer");   // ("come closer": so you do)
            for (float t = 0f; t < 3.5f && _bsOn; t += Time.deltaTime) yield return null;
            if (!_bsOn || g == null) yield break;
            _mxNearTo = MxKiss; _bcFace = Time.time + 1.4f; TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthU, 1.4f);
            for (float t = 0f; t < 1f; t += Time.deltaTime) yield return null;
            if (!_bsOn || g == null) yield break; _mxNearTo = MxClose; KissSmack(g); KissMark(); TinyHeartUp(g.animator.GetBoneTransform(HumanBodyBones.Head)); Sig("Stroke", 0.5f); Log.LogInfo("[Mix] a kiss good night");
        }
    }
}
