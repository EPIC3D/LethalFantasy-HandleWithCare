using System.Collections;
using System.Linq;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// The stone's magic on its way: the ball of light the game's statues shoot, in the stone's new colour. It leaves the rune, flies round to her face,
    /// and only when it hits her does the change begin. (Only the look of the game's one is used: a copy with its own logic switched off.)
    /// </summary>
    public partial class PokeRunner
    {
        private enum Bolt { None, Flying, Hit }
        private Bolt _sbState; private int _sbRun; private bool _sbMissing;

        /// <summary>Asked every frame once she is ready to change: sends it off, and is true when it has hit her.</summary>
        private bool StoneBolt(Giantess g, Color col)
        {
            if (_sbState == Bolt.None) StoneSend(g, col, null);
            if (_sbState != Bolt.Hit) return false;
            _sbState = Bolt.None; return true;
        }

        private void StoneBoltForget() { _sbRun++; _sbState = Bolt.None; }

        /// <summary>then: what happens when it hits (null: StoneBolt says so).</summary>
        private void StoneSend(Giantess g, Color col, System.Action then)
        {
            _sbState = Bolt.Flying; int run = ++_sbRun;
            var pre = _stoneRune != null ? Resources.FindObjectsOfTypeAll<TurretBullet>().FirstOrDefault(b => b != null && !b.gameObject.scene.IsValid()) : null;
            if (pre == null)
            {   // (without it everything still works, at once)
                if (!_sbMissing) { _sbMissing = true; Log.LogInfo($"[Stone] no magic to send (rune {_stoneRune != null})"); }
                StoneBoltDone(then); return;
            }
            StartCoroutine(StoneFly(g, col, then, pre, run));
        }

        private void StoneBoltDone(System.Action then) { if (then != null) { _sbState = Bolt.None; then(); } else _sbState = Bolt.Hit; }

        private static Vector3 StoneFace(Giantess g, float u, float before)
        {
            var h = g.animator.GetBoneTransform(HumanBodyBones.Head); if (h == null) return g.GetPosition() + Vector3.up * 1.7f * u;
            return h.position + h.up * 0.08f * u + h.forward * (0.12f + before) * u;
        }

        private IEnumerator StoneFly(Giantess g, Color col, System.Action then, TurretBullet pre, int run)
        {
            Vector3 from = _stoneRune.TransformPoint(_stoneRuneAt), outward = _stoneRune.TransformDirection(Vector3.forward).normalized;
            var b = Instantiate(pre, from, Quaternion.LookRotation(outward)); b.enabled = false;   // (before its Start: none of its own logic runs)
            var t = b.transform; var trail = b.trailRenderer; GameObject confetti = b.confettiGiantessPrefab;
            BoltTint(b.gameObject, col);
            float u0 = HipUnit(g), far = Vector3.Distance(from, StoneFace(g, u0, 0f)), dur = Mathf.Clamp(far / 22f, 1.3f, 2.8f), width = trail != null ? trail.widthMultiplier : 0f;
            float big = Mathf.Clamp(u0 * 0.25f, 0.5f, 4f);   // as big as suits her
            Log.LogInfo($"[Stone] its magic flies to her: {far:0.0} m, {dur:0.0} s, size {big:0.0}");
            try { if (b.burstParticleSystem != null) b.burstParticleSystem.Play(); if (b.audioRandomizer != null) b.audioRandomizer.PlayAudioMultiplier(1f); } catch { }
            for (float e = 0f; e < dur && g != null && InLobbyNow && run == _sbRun; e += Time.deltaTime)
            {
                float k = e / dur, s = k * k * (1.6f - 0.6f * k), q = 1f - s, u = HipUnit(g);
                Vector3 p1 = from + outward * (0.25f * far + 1f) + Vector3.up * 0.3f * far, p2 = StoneFace(g, u, 1.2f), p3 = StoneFace(g, u, 0f);   // out of the rune, then from before her
                Vector3 at = q * q * q * from + 3f * q * q * s * p1 + 3f * q * s * s * p2 + s * s * s * p3, way = at - t.position;
                if (way.sqrMagnitude > 1e-8f) t.rotation = Quaternion.LookRotation(way);
                t.position = at;
                float size = Mathf.Lerp(1f, big, s); t.localScale = Vector3.one * size; if (trail != null) trail.widthMultiplier = width * size * 2f;
                yield return null;
            }
            bool hit = g != null && InLobbyNow && run == _sbRun;
            if (b != null)
            {
                if (hit && confetti != null)
                {
                    var c = Instantiate(confetti, StoneFace(g, HipUnit(g), 0f), Quaternion.identity);
                    c.transform.localScale *= Mathf.Clamp(big * 0.5f, 0.3f, 2f); BoltTint(c, col); Destroy(c, 5f);
                }
                Destroy(b.gameObject);
            }
            if (hit) { Log.LogInfo("[Stone] it hits her face"); StoneBoltDone(then); }
            else if (run == _sbRun) _sbState = Bolt.None;
        }

        /// <summary>Its textures are white; the colour is all in the glow. Same strength, our colour.</summary>
        private static void BoltTint(GameObject go, Color col)
        {
            col /= Mathf.Max(0.01f, col.maxColorComponent);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.materials;   // (copies)
                foreach (var m in ms)
                {
                    if (m == null || !m.HasProperty("_EmissionColor")) continue;
                    float p = m.GetColor("_EmissionColor").maxColorComponent; if (p <= 0f) continue;
                    var c = col * p; c.a = 1f; m.SetColor("_EmissionColor", c);
                }
                if (r is ParticleSystemRenderer pr && pr.trailMaterial != null && pr.trailMaterial.HasProperty("_EmissionColor"))
                {
                    var tm = new Material(pr.trailMaterial); var c = col * Mathf.Max(1f, tm.GetColor("_EmissionColor").maxColorComponent); c.a = 1f; tm.SetColor("_EmissionColor", c); pr.trailMaterial = tm;
                }
            }
        }
    }
}
