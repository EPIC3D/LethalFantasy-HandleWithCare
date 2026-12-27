using BepInEx.Configuration;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// The sound of Akipo's hand on you (headpat, lap, hug): a soft rustle with each stroke, timed by her own fingers –
    /// every time they turn (curl / stretch) a new stroke begins.
    /// </summary>
    public partial class PokeRunner
    {
        private ConfigEntry<string> _petSoundName;
        private ConfigEntry<float> _petSoundVol;

        private void BindPetSound(ConfigFile cfg)
        {
            _petSoundName = cfg.Bind("PetYou", "StrokeSound", "Hair", "Sound of Akipo's hand stroking you (headpat and lap): Hair (built-in: a silky brush past your ear; your own .wav/.ogg files in sounds/stroke replace it), a game SoundType name (played slower and softer, e.g. PlayerStepGrass), or empty = silent.");
            _petSoundVol = cfg.Bind("PetYou", "StrokeVolume", 1f, "Volume of that sound (0 = off, 1 = normal, up to 3).");
            HairPrepare();
        }

        private AudioSource _petAudio;
        private float _petExt, _petStrokeAt = -99f; private int _petDir; private bool _petExtOn;

        private bool _petNear;   // her palm really is at your head (not left behind as you run off)

        /// <summary>LateUpdate, always: a stroke still sounding fades at once when her hand is no longer on you.</summary>
        private void PetSoundFade(Giantess g, PlayerDriver pl)
        {
            _petNear = false;
            var cc = pl != null && pl.controller != null ? pl.controller.m_CharacterController : null;
            if (g != null && cc != null && (_petReach || _hugW > 0f))
            {
                float u = HipUnit(g), best = float.MaxValue;
                Vector3 mid = cc.transform.TransformPoint(cc.center);
                foreach (var b in _petLap ? new[] { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.RightMiddleProximal } : new[] { _petSide >= 0.5f ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal })
                {
                    var t = g.animator.GetBoneTransform(b); if (t == null) continue;
                    Vector3 d = t.position - mid; d.y = 0f; best = Mathf.Min(best, d.magnitude);
                }
                _petNear = best < 0.16f * u;
            }
            _petNear |= _fhNear || _bcNear && _bsOn || _ipRub;   // (on all fours: her left hand)
            if (_petAudio == null || !_petAudio.isPlaying) return;
            _petAudio.volume = Mathf.MoveTowards(_petAudio.volume, _petNear ? 1f : 0f, Time.deltaTime * 7f);   // gone in ~0.15 s
            if (_petAudio.volume <= 0f) _petAudio.Stop();
        }

        /// <summary>LateUpdate while her hand is on you.</summary>
        private void PetStrokeSound(Giantess g)
        {
            if (_petW < 0.9f || !_petReach || _hugW > 0.2f || !_petNear) { _petExtOn = false; return; }
            var an = g.animator;
            var hand = an.GetBoneTransform(_petLap || _petSide >= 0.5f ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            var tip = an.GetBoneTransform(_petLap || _petSide >= 0.5f ? HumanBodyBones.LeftMiddleDistal : HumanBodyBones.RightMiddleDistal);
            if (hand == null || tip == null) return;
            float x = Vector3.Distance(hand.position, tip.position) / HipUnit(g);   // stretched = long, curled = short
            if (!_petExtOn) { _petExtOn = true; _petExt = x; _petDir = 0; _petStrokeAt = Time.time; PetRustle(0.8f, 1f); return; }   // (her hand arrives)

            const float turn = 0.002f;
            bool stroke = false;
            if (_petDir >= 0 && x > _petExt || _petDir <= 0 && x < _petExt)
            {
                if (_petDir == 0) { if (Mathf.Abs(x - _petExt) > turn) { _petDir = x > _petExt ? 1 : -1; _petExt = x; } }
                else _petExt = x;
            }
            else if (_petDir != 0 && Mathf.Abs(x - _petExt) > turn) { _petDir = -_petDir; _petExt = x; stroke = true; }

            if (stroke && _petDir > 0) stroke = false;   // only as her fingers draw in, not on the way back (there-and-back sounded like sawing)
            float since = Time.time - _petStrokeAt;
            if ((stroke && since > 0.5f) || since > 3.5f)
            {
                _petStrokeAt = Time.time;
                PetRustle(Random.Range(0.45f, 0.85f), _petDir < 0 ? 1f : 0.7f);   // pulling the fingers in: a little fuller than the way back
            }
        }

        private void PetRustle(float volume, float body)
        {
            if (_petNear) Sig("Stroke", volume * (1f - 0.5f * _sleepK));   // (also with the sound turned off)
            float vol = Mathf.Clamp(_petSoundVol.Value, 0f, 3f) * volume * (1f - 0.5f * _sleepK);
            string name = (_petSoundName.Value ?? "").Trim();
            if (vol <= 0f || name.Length == 0 || AudioManager.Instance == null) return;
            bool hair = name.Equals("Hair", System.StringComparison.OrdinalIgnoreCase);
            AudioClip clip = null;
            bool own = hair && HasClips(StrokeKey);   // your own recordings in sounds/stroke
            if (own) { var l = _clips[StrokeKey]; int n = Random.Range(0, l.Count); if (n == _hairLast) n = (n + 1) % l.Count; _hairLast = n; clip = l[n]; }
            else if (hair) clip = HairClip(_petLap);
            else
            {
                if (!System.Enum.TryParse(name, true, out SoundType type) || type == SoundType.None) return;
                try { clip = AudioManager.Instance.GetRandomAudioClip(type); } catch { }
            }
            if (clip == null) return;
            if (_petAudio == null)
            {
                var go = new GameObject("LFPokePetSound"); DontDestroyOnLoad(go);
                _petAudio = go.AddComponent<AudioSource>(); _petAudio.playOnAwake = false; _petAudio.spatialBlend = 0f; _petAudio.dopplerLevel = 0f;
                go.AddComponent<AudioLowPassFilter>().cutoffFrequency = 5000f;   // a soft palm, not a crisp step
            }
            if (!_petNear) return;
            _petAudio.volume = 1f;
            _petAudio.pitch = (hair ? Random.Range(0.92f, 1.06f) : Random.Range(0.62f, 0.75f)) * Mathf.Lerp(1.12f, 1f, body);   // a big, slow hand
            _petAudio.PlayOneShot(clip, _touchVolume.Value * 0.5f * vol * body);
        }

        private AudioClip[] _hairShort, _hairLong; private int _hairLast = -1;
        /// <summary>One of a few built-in strokes (never the same twice in a row): quick ones for the headpat, long ones for the lap.</summary>
        private AudioClip HairClip(bool slow)
        {
            ref var set = ref slow ? ref _hairLong : ref _hairShort;
            set ??= new AudioClip[HairCount];
            int n = Random.Range(0, set.Length); if (n == _hairLast) n = (n + 1) % set.Length;
            if (set[n] == null)
            {
                HairPrepare();
                var made = _hairMade[(slow ? HairCount : 0) + n];
                if (!made.IsCompleted) return null;   // (still being made, right after the start: this stroke stays silent)
                var d = made.Result;
                set[n] = AudioClip.Create("LFPokeHair" + (slow ? 100 + n : n), d.Length / 2, 2, HairRate, false); set[n].SetData(d, 0);
            }
            _hairLast = n;
            return set[n];
        }

        private const int HairCount = 5, HairRate = 44100;
        private System.Threading.Tasks.Task<float[]>[] _hairMade;

        /// <summary>The strokes are worked out in the background as the game starts (on the first stroke it was a visible hitch).</summary>
        private void HairPrepare()
        {
            if (_hairMade != null) return;
            _hairMade = new System.Threading.Tasks.Task<float[]>[HairCount * 2];
            for (int i = 0; i < _hairMade.Length; i++)
            {
                bool slow = i >= HairCount; int k = i % HairCount;
                _hairMade[i] = System.Threading.Tasks.Task.Run(() => MakeHairStroke((slow ? 100 : 0) + k, (slow ? 1.9f : 1.4f) * (0.9f + 0.05f * k)));
            }
        }

        /// <summary>
        /// Fingertips brushing past your ear: smooth, silky, close. Soft noise with the top rolled off steeply (no crackle),
        /// a breath of air above it, swelling and fading slowly, drifting a little from one ear to the other.
        /// </summary>
        private static float[] MakeHairStroke(int seed, float seconds)
        {
            const int rate = HairRate;
            var rnd = new System.Random(7919 + seed * 131);
            float N() => (float)(rnd.NextDouble() * 2.0 - 1.0);
            float A(float hz) => 1f - Mathf.Exp(-2f * Mathf.PI * hz / rate);
            int n = (int)(rate * seconds); var d = new float[n * 2];
            float[] p1 = new float[2], p2 = new float[2], p3 = new float[2], p4 = new float[2], hp = new float[2], a1 = new float[2], a2 = new float[2], a3 = new float[2];
            float press = 0f, press2 = 0f, peak = 1e-6f;
            float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            float[] at = { R(0.24f, 0.3f), R(0.38f, 0.45f), R(0.53f, 0.6f), R(0.68f, 0.76f) }, wide = { R(0.2f, 0.28f), R(0.2f, 0.3f), R(0.2f, 0.3f), R(0.22f, 0.3f) }, loud = { R(0.45f, 0.7f), R(0.6f, 0.85f), R(0.5f, 0.8f), R(0.3f, 0.5f) };
            float bright = R(620f, 820f), dir = rnd.Next(2) == 0 ? -1f : 1f;
            float aHp = A(170f), aAir1 = A(3200f), aAir2 = A(5200f), aPress = A(3f);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float env = 0f;                                                   // her fingers pass one after another: soft swells melting together
                for (int k = 0; k < 4; k++) { float q = (t - at[k]) / wide[k]; if (q > -1f && q < 1f) { float b = 0.5f + 0.5f * Mathf.Cos(Mathf.PI * q); env += b * b * loud[k]; } }
                env = Mathf.Min(env, 1.2f) * Mathf.SmoothStep(0f, 1f, t / 0.25f) * Mathf.SmoothStep(0f, 1f, (1f - t) / 0.35f);   // no edge at either end
                float aLp = A(Mathf.Lerp(400f, bright, env));                     // opens up only a little in the middle
                press += aPress * (N() - press); press2 += aPress * (press - press2);   // slow, uneven pressure
                float both = N(), pan = dir * Mathf.Lerp(-0.35f, 0.35f, t);
                for (int c = 0; c < 2; c++)
                {
                    float w = 0.6f * both + 0.6f * N();
                    p1[c] += aLp * (w - p1[c]); p2[c] += aLp * (p1[c] - p2[c]); p3[c] += aLp * (p2[c] - p3[c]); p4[c] += aLp * (p3[c] - p4[c]);   // 24 dB/oct: silk, not paper
                    hp[c] += aHp * (p4[c] - hp[c]);
                    a1[c] += aAir1 * (w - a1[c]); a2[c] += aAir2 * ((w - a1[c]) - a2[c]); a3[c] += aAir2 * (a2[c] - a3[c]);
                    float x = (p4[c] - hp[c]) + 0.003f * a3[c] * env;
                    x *= env * Mathf.Clamp(1f + 60f * press2, 0.75f, 1.25f) * (1f + (c == 0 ? -pan : pan));
                    d[i * 2 + c] = x; peak = Mathf.Max(peak, Mathf.Abs(x));
                }
            }
            for (int i = 0; i < d.Length; i++) d[i] *= 0.055f / peak;               // barely there
            return d;
        }
    }
}
