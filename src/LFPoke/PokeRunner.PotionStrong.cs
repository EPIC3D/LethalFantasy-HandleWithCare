using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>
    /// A potion poured over small Akipo (PokeRunner.Pour.cs) instead of drunk: the same effect, stronger. Tickle, glow, love, brisk, hiccups, rainbow: longer and
    /// more of it. Sleepy: she nods off right there in your arms, or lies down on your palm and sleeps (a poke wakes her). Shrinking: smaller than drinking makes her. Sneeze: three in a row.
    /// </summary>
    public partial class PokeRunner
    {
        private const float SizeCrumb = 0.06f, StrongSeconds = 90f, DozeSeconds = 25f, PalmSleep = 60f, PalmAgain = 20f, PsLen = 1.6f;
        private bool _poStrong;   // the potion that waits to work was poured
        private readonly float[] _poMore = new float[1 + (int)Potion.Sneeze]; private static bool _rainFast;
        private float _poDoze, _psAt = -1f, _psFrom, _stSpark; private bool _hicPalm; private ParticleSystem _stPs; private Color _pourTint = Color.red;
        private bool More(Potion k) => Time.time < _poMore[(int)k];
        private bool Dozes => Time.time < _poDoze && TinyInArms && !_tinyEnd && !(_twAt > 0f);

        private void StrongReset()
        {
            _poStrong = _hicPalm = _rainFast = false; _poDoze = 0f; _asArms = false; _psAt = -1f; System.Array.Clear(_poMore, 0, _poMore.Length); if (_stPs != null) Destroy(_stPs.gameObject); _stPs = null;
        }

        /// <summary>The bottle is empty, and it wasn't the growing one.</summary>
        private void PourOther(Giantess g, string name, Potion kind)
        {
            _poKind = kind; _poStrong = true; _poAt = Time.time + 1f; _poGiveUp = Time.time + 180f; _poNoRoom = false; Log.LogInfo($"[Pour] {name}: {kind}, all of it at once");
            StartCoroutine(PotionChime(g)); PourSplash(g); if (!PotionManySay()) SayIdle(CharacterType.Akipo, KnDislikes(PotionIn(name)) ? One("AKIPO_DIALOGUE_WALKING_WARN_SURVIVE_6_2", DialogueExpression.Embarrased) : One("AKIPO_DIALOGUE_BLESSING_GENERIC_1", DialogueExpression.Shocked), true);   // Please don't make it a habit, okay?   // Oh my goodness, I can feel the rush of magic flowing through me
            if ((kind == Potion.Sneeze || kind == Potion.Shrink) && !_pkPalm) { TinyDrop(); _rpWantAt = -1f; }   // (on her feet for these)
        }

        private void PourSplash(Giantess g)
        {
            var head = g != null && g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null; var ps = head != null ? MakeSparks(null, _pourTint) : null; if (ps == null) return;
            ps.name = "HWC.Splash"; Destroy(ps.gameObject, 2.5f); var m = ps.main; float u = Mathf.Clamp(_szMul, 0.12f, 1f); m.gravityModifier = 0.25f * u; Color c = _pourTint; c.a = 1f;
            for (int i = 0; i < 45; i++) ps.Emit(new ParticleSystem.EmitParams { position = head.position + Vector3.up * 0.1f * _szMul, velocity = (Random.onUnitSphere + Vector3.up * 0.6f) * Random.Range(0.3f, 0.9f) * u, startSize = Random.Range(0.02f, 0.05f) * u, startLifetime = Random.Range(0.4f, 0.9f), startColor = c }, 1);
        }

        /// <summary>From PotionTick, a poured one is due: does it work right in your hands? (True: done.)</summary>
        private bool StrongHeld(Giantess g, Potion k)
        {
            if (!TinyInArms) return false; float now = Time.time;
            if (k == Potion.Sleepy)
            {
                _poKind = Potion.None; _poStrong = false; _poDrowsy = now + 240f; _drNext = now + 10f; Log.LogInfo("[Potion] it works: Sleepy, in your hands"); DozeStart(); return true;
            }
            if (k == Potion.Sneeze && _pkPalm) { if (_pgAt >= 0f || _psAt >= 0f || _pnOn) return false; _poKind = Potion.None; _poStrong = false; if (Dozes) DozeEnd("a sneeze"); _pnRun = StartCoroutine(PalmSneezeRun(g)); return true; }
            if (k == Potion.Shrink && _pkPalm)
            {
                _poKind = Potion.None; _poStrong = false; _psAt = now; _psFrom = _szMul; _hicAt = -1f; _hicPalm = false; Log.LogInfo("[Potion] it works: Shrink, strongly: smaller still on your palm"); TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, 4f);
                try { g.sfxManager?.growthStartAudioSource?.PlayAudioOneshot(); } catch { }
                return true;
            }
            return false;
        }

        /// <summary>One of the lasting ones has just begun (PotionTick): longer, and marked as strong.</summary>
        private void StrongMood(Potion k)
        {
            float till = Time.time + StrongSeconds;
            switch (k)
            {
                case Potion.Tickle: till = Time.time + 45f; _poTickle = till; break;
                case Potion.Glow: _poGlow = till; break;
                case Potion.Love: _poLove = till; break;
                case Potion.Hiccup: till = Time.time + 70f; _poHic = till; break;
                case Potion.Rainbow: _poRain = till; break;
                case Potion.Brisk: _poBrisk = till; break;
                default: return;
            }
            _poMore[(int)k] = till + (k == Potion.Rainbow ? 4f : 0f);   // (her hair fades out in the same colours)
        }

        /// <summary>Update, from PotionTick.</summary>
        private void StrongTick(Giantess g)
        {
            float now = Time.time; _rainFast = More(Potion.Rainbow);
            if (_poDoze <= 0f)
            {   // sleepy still, and on your palm again: once more
                if (!_pkPalm || !TinyInArms || _pnOn || now >= _poDrowsy || _pgAt >= 0f || _psAt >= 0f || PourOn || PpOn || now < _poTickle || _poKind != Potion.None) _plNext = now + 5f; else if (now > _plNext) DozeStart();
            }
            else
            {
                if (now >= _poDoze || !TinyInArms) DozeEnd(TinyInArms ? "slept enough" : "put down"); else if (_tnFace < now + 0.3f) TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 1.2f);   // (her eyes are shut in this one)
            }
            if (_psAt >= 0f)
            {
                if (!TinyInArms || _pgAt >= 0f) _psAt = -1f;
                else
                {
                    float k = Mathf.Clamp01((now - _psAt) / PsLen); _szMul = Mathf.Lerp(_psFrom, Mathf.Min(_psFrom, SizeCrumb), Mathf.SmoothStep(0f, 1f, k)); PalmScale(g, 1f);
                    if (k >= 1f) { _psAt = -1f; _szUntil = now + SizeSeconds; Log.LogInfo($"[Potion] {TinyMetres * _szMul:0.00} m on your palm"); SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_LEVELSTART_LONGDAY_2_1", DialogueExpression.Shocked), true); }   // What a big place!
                }
            }
            // sparks all round her
            Potion s = More(Potion.Rainbow) ? Potion.Rainbow : More(Potion.Glow) ? Potion.Glow : More(Potion.Brisk) ? Potion.Brisk : Potion.None; if (s == Potion.None || now < _stSpark) return;
            _stSpark = now + 0.09f / Much(s); if (_stPs == null) { _stPs = MakeSparks(null, Color.white); if (_stPs == null) { _stSpark = now + 60f; return; } _stPs.name = "HWC.Strong"; }
            var hips = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Spine) : null; if (hips == null) return; float u = _szMul;
            Color c = s == Potion.Rainbow ? Color.HSVToRGB(Random.value, 0.75f, 1f) : s == Potion.Glow ? new Color(1f, 0.85f, 0.4f) : new Color(0.55f, 1f, 0.6f);
            Vector3 round = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
            _stPs.Emit(new ParticleSystem.EmitParams { position = hips.position + (round * Random.Range(0.25f, 0.4f) + Vector3.up * Random.Range(-0.5f, 0.6f)) * u, velocity = Vector3.up * Random.Range(0.1f, 0.3f) * u, startSize = Random.Range(0.03f, 0.06f) * u, startLifetime = Random.Range(0.7f, 1.3f), startColor = c }, 1);
        }

        private void PalmScale(Giantess g, float by) { g.scale = TinyMetres / TinyUnits * _szMul * by; try { g.UpdateScale(); } catch { } }

        /// <summary>A strong hiccup on your palm: bigger or smaller for a moment.</summary>
        private void HicPalm(Giantess g, float t)
        {
            if (!TinyInArms || !_pkPalm || _pgAt >= 0f || _psAt >= 0f) { _hicPalm = false; _hicBy = 0f; if (_pgAt < 0f && _psAt < 0f) PalmScale(g, 1f); return; }
            PalmScale(g, t >= 1f ? 1f : 1f + _hicBy * Mathf.Sin(t * Mathf.PI)); if (t >= 1f) { _hicPalm = false; _hicBy = 0f; }
        }

        private void DozeStart()
        {
            _poDoze = Time.time + (_pkPalm ? PalmSleep : DozeSeconds); _drYawn = _poDoze + 15f; _pkQ = null; _pkKissAt = -1f; _pkNearTill = 0f; if (Pocket) _szUntil = Mathf.Max(_szUntil, _poDoze + 6f);
            Log.LogInfo(_pkPalm ? "[Potion] she lies down on your palm" : "[Potion] she nods off in your arms");
        }

        // ---- lying on your palm: the pose from the beds ("Sleeping Idle"), first on her back, then over onto her side, facing you
        private AnimationMixerPlayable _plMix; private AnimationClipPlayable _plClip; private float _plK, _plTurn, _plNext;
        /// <summary>For TinyLift: her sitting pose, with the lying one beside it.</summary>
        private Playable PalmBed(AnimationClipPlayable sit)
        {
            _plK = _plTurn = 0f; _plNext = Time.time + 5f; _plMix = default; _plClip = default; var clip = _pkPalm ? TinyClipOf("hwc_sleeping_idle") : null; if (clip == null) return sit;
            _plMix = AnimationMixerPlayable.Create(_tnGraph, 3); _plClip = AnimationClipPlayable.Create(_tnGraph, clip); _plClip.SetApplyFootIK(false); _plClip.SetApplyPlayableIK(false); _plClip.SetSpeed(0); _plClip.SetTime(SlBack);
            _tnGraph.Connect(sit, 0, _plMix, 0); _tnGraph.Connect(_plClip, 0, _plMix, 1); _plMix.SetInputWeight(0, 1f); _plMix.SetInputWeight(1, 0f); PalmDanceClip(); return _plMix;
        }

        /// <summary>From PlacePocket, every frame: down, over, and up again the same way. Returns how far she lies (0 to 1).</summary>
        private float PalmLie(Giantess g)
        {
            if (!_plMix.IsValid() || !_plClip.IsValid()) return 0f; float dt = Time.deltaTime; bool on = Dozes && _pgAt < 0f;
            if (on) { _plK = Mathf.MoveTowards(_plK, 1f, dt / 2f); if (_plK >= 1f) _plTurn = Mathf.MoveTowards(_plTurn, 1f, dt / 2.2f); }
            else { _plTurn = Mathf.MoveTowards(_plTurn, 0f, dt / 0.6f); if (_plTurn <= 0.3f) _plK = Mathf.MoveTowards(_plK, 0f, dt / 0.9f); }
            float k = Mathf.SmoothStep(0f, 1f, _plK); float dance = PalmDance(k); _plMix.SetInputWeight(0, (1f - k) * (1f - dance)); _plMix.SetInputWeight(1, k * (1f - dance));
            _plClip.SetTime(Mathf.Lerp(SlBack, SlSideR, Mathf.SmoothStep(0f, 1f, _plTurn)) + 0.12f * _plTurn * Mathf.Sin(Time.time * 0.9f));   // (breathing)
            var am = g.attentionManager; if (k > 0f && am != null && am.multiAimConstraint != null) am.multiAimConstraint.weight = Mathf.Min(am.multiAimConstraint.weight, 1f - k);   // (her head doesn't turn after you)
            return k;
        }

        private void DozeEnd(string why)
        {
            if (why == "slept enough" && Pocket) _poDrowsy = 0f; _plNext = Time.time + PalmAgain; _poDoze = 0f; Log.LogInfo("[Potion] awake again: " + why); if (!AsWoke(why) && TinyInArms) TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, 1.5f);
        }

        private float _dozeK;
        /// <summary>LateUpdate, or right before rendering: her head sinks while she dozes, and rises a little with each breath; brisk in your hands: she can't sit still.</summary>
        private void StrongPose(Giantess g)
        {
            _dozeK = Mathf.MoveTowards(_dozeK, Dozes && !_plMix.IsValid() ? 1f : 0f, Time.deltaTime / (Dozes ? 2.5f : 0.4f));
            var n = g.animator.GetBoneTransform(HumanBodyBones.Neck); var h = g.animator.GetBoneTransform(HumanBodyBones.Head);
            if (_pkPalm && _plK > 0f)
            {   // (as in bed: her neck to the pillow, on her side her shoulder and feet down)
                foreach (var (b, a) in new[] { (HumanBodyBones.Chest, Mathf.Lerp(1f, -5f, _plTurn)), (HumanBodyBones.Neck, 9f), (HumanBodyBones.LeftUpperLeg, 5f * _plTurn), (HumanBodyBones.RightUpperLeg, 5f * _plTurn) }) { var t = g.animator.GetBoneTransform(b); if (t != null) t.rotation = Quaternion.AngleAxis(a * _plK, g.transform.right) * t.rotation; }
            }
            if (_dozeK > 0f)
            {
                float a = Mathf.SmoothStep(0f, 1f, _dozeK) * (30f + 3f * Mathf.Sin(Time.time * 1.6f));
                if (n != null) n.rotation = Quaternion.AngleAxis(a * 0.45f, g.transform.right) * n.rotation; if (h != null) h.rotation = Quaternion.AngleAxis(a * 0.55f, g.transform.right) * h.rotation; AsLean(g, h);
            }
            else if (TinyInArms && More(Potion.Brisk) && h != null) h.rotation = Quaternion.AngleAxis(5f * Mathf.Sin(Time.time * 9f) * Mathf.Clamp01(Mathf.Sin(Time.time * 1.3f) * 2f), g.transform.forward) * h.rotation;
        }

        /// <summary>The colour of what runs out: the strongest colour in the bottle's own picture; without one, a colour for its kind.</summary>
        private Color PourTint(Held h)
        {
            Color c = Color.clear;
            try
            {
                var s = BagIcon(h);
                if (s != null)
                {
                    float sum = 0f; Vector3 v = Vector3.zero;
                    foreach (var p in s.texture.GetPixels32()) if (p.a > 200) { float hi = Mathf.Max(p.r, Mathf.Max(p.g, p.b)), lo = Mathf.Min(p.r, Mathf.Min(p.g, p.b)); if (hi < 40f) continue; float w = (hi - lo) / hi; w *= w * w * hi; sum += w; v += new Vector3(p.r, p.g, p.b) * w; }
                    if (sum > 1f) { v /= sum; Color.RGBToHSV(new Color(v.x / 255f, v.y / 255f, v.z / 255f), out float hue, out float sat, out _); if (sat > 0.25f) c = Color.HSVToRGB(hue, Mathf.Max(sat, 0.7f), 0.95f); }
                }
            }
            catch (System.Exception e) { Log.LogInfo("[Pour] no colour from the picture: " + e.Message); }
            if (c.a <= 0f)
                switch (PotionIn(h.name))
                {
                    case Potion.Tickle: c = new Color(1f, 0.6f, 0.15f); break;
                    case Potion.Glow: c = new Color(1f, 0.85f, 0.3f); break;
                    case Potion.Love: c = new Color(1f, 0.4f, 0.7f); break;
                    case Potion.Sleepy: c = new Color(0.45f, 0.4f, 0.95f); break;
                    case Potion.Brisk: c = new Color(0.3f, 0.9f, 0.4f); break;
                    case Potion.Shrink: c = new Color(0.25f, 0.55f, 1f); break;
                    case Potion.Hiccup: c = new Color(0.7f, 0.95f, 0.25f); break;
                    case Potion.Sneeze: c = new Color(0.6f, 0.9f, 1f); break;
                    case Potion.Surprise: c = new Color(0.85f, 0.7f, 1f); break;
                    default: c = new Color(0.95f, 0.12f, 0.12f); break;
                }
            c.a = 0.8f; return c;
        }
    }
}
