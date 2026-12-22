using System.Collections.Generic;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Small signs of life on top of the reactions (lobby): her eyes follow your hand now and then, her breathing slows
    /// and deepens under a long caress and catches at a poke, a blush that builds with tenderness and fades slowly, a
    /// blink when your finger comes at her eye, a ticklish shrug at her ear. Every motion here is a smooth overlay: it
    /// starts and ends at zero with zero speed, and anything cut short fades out.
    /// </summary>
    public partial class PokeRunner
    {
        private sealed class Life
        {
            public float breathPhase, breathAmp, breathFreq = 0.25f;
            public float warmth; public float warmSeen = -99f;
            public Expression.BlushType blushSet = Expression.BlushType.None;
            public BodyPart hoverPrev; public float blinkCd;
            public bool earPrev; public float shrugAt = -99f, shrugSide, shrugCd, shrugLen = 0.7f, shrugAmp = 8f;
            public float liftFull, liftW2;   // seconds at the top; the second stage: from the hip (her right leg only)
            public bool liftSelf;   // she lifts it by herself (her back is being stroked): down softly, no thump
            public bool liftBack;   // the raised leg: knee on the ground, only her shin comes up (all fours)
            public float prideBounceUntil = -99f; public float earW, earSideNow = 1f, heldW, pokeTenseUntil = -99f, prideW, prideSeen, footPullAt = -99f, footPullK, footPullAmp, footPullLast = -99f; public int footPullCount, enjoyZone; public float enjoyAt = -99f, enjoyInW, enjoyTopW; public bool enjoyLeft, liftLeft; public float liftW, liftSeen = -99f, spreadW; public bool hanging, hangSet; public float liftPeak, hangAt; public Vector3 hangFrom, hangGrip; public Vector3 hangLocal; public Vector3 spreadLF, spreadRF; public Collider skirt; public float goalBlushUntil = -99f, blushLogAt; public bool skirtLooked, skirtOff, clampHit, clampHeld; public Vector3 clampPos; public float skirtOpenSeen = -99f; public float clampAt = -99f, clampUntil = -99f, clampW, depth; public bool prideOn, footPullLeft; public int crotchStrikes, clampMode; public float crotchLast = -99f, warnAt = -99f; public bool handOff, trustSaid; public float skirtFree, trust, trustSeen = -99f, trustCueAt; public int[] trustStep = new int[2]; public float[] trustProg = new float[2], thighProg = new float[2]; public bool[] thighDone = new bool[2]; public bool thighsDone; public float drainNext, skirtIn; public Renderer[] skirtRends;
            public float tension, pokeSeen = -99f, hunchAt = -99f, hunchLen = 1.2f, hunchCd;
        }
        private readonly Dictionary<Giantess, Life> _life = new Dictionary<Giantess, Life>();
        private Vector3 _lifeTouchPoint; private float _lifeTouchAt = -99f;

        /// <summary>Where your hand last touched her during a caress (from the stroke's own pick).</summary>
        private void NoteLifeTouch(Vector3 p) { _lifeTouchPoint = p; _lifeTouchAt = Time.time; }

        // A finished (or interrupted) line can leave its face behind ("dialogue base/movement"), and that outranks every
        // reaction we show: her face looks frozen. Once nobody's talking for a moment, clear what's left of it.
        private float _dlgQuietSince = -1f;
        private static System.Reflection.FieldInfo _dlgBaseF, _dlgMoveF;
        private void UnstickDialogueFace()
        {
            var dm = DialogueManager.Instance;
            if (dm == null || dm.IsInProgress) { _dlgQuietSince = -1f; return; }
            if (_dlgQuietSince < 0f) _dlgQuietSince = Time.time;
            if (Time.time - _dlgQuietSince < 1.5f) return;
            var t = typeof(GiantessExpressionManager.ExpressionOverride);
            _dlgBaseF ??= t.GetField("dialogueBase", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            _dlgMoveF ??= t.GetField("dialogueMovement", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            foreach (var g in Active.Keys)
            {
                var em = g != null ? g.expressionManager : null; if (em == null) continue;
                for (int oi = 0; oi < 2; oi++)
                {
                    GiantessExpressionManager.ExpressionOverride o = oi == 0 ? (GiantessExpressionManager.ExpressionOverride)em.eyeOverride : em.mouthOverride;
                    if (o == null) continue;
                    bool b = !string.IsNullOrEmpty(_dlgBaseF?.GetValue(o) as string), mv = !string.IsNullOrEmpty(_dlgMoveF?.GetValue(o) as string);
                    if (!b && !mv) continue;
                    if (b) o.ClearDialogueBase();
                    if (mv) o.ClearDialogueMovement();
                    if (_debug.Value) Log.LogInfo($"[Face] {g.dialogue?.character}: a finished line's face was left on – cleared");
                }
            }
        }

        private void UpdateLife()
        {
            MuffledInside = InLobbyNow && ((_bounceG != null && BounceStuck) || (_nestOn && _nestW > 0.5f) || (_eating && _blackout > 0.8f));   // inside her: muffled (TTS + game)
            TextFade(); EyeTryKey();
            if (!InLobbyNow) { ClearLife(); NestReset(); BounceOff(); _rude.Clear(); return; }
            Safe("growl", _dGrowlTremble ??= GrowlTremble); Safe("tuck", _dTummyTuck ??= TummyTuck); Safe("listen", _dListenHold ??= ListenHold); Safe("nest", _dUpdateNest ??= UpdateNest); Safe("launch", _dUpdateLaunch ??= UpdateLaunch); Safe("bounce", _dUpdateBounce ??= UpdateBounce); Safe("crotch", _dWatchCrotchTouch ??= WatchCrotchTouch); Safe("chatter", _dStopChatter ??= StopChatter);
            Safe("ground", _dLogGround ??= LogGround); Safe("dlgface", _dUnstickDialogueFace ??= UnstickDialogueFace);
            // gone from the lobby list (or destroyed): give back the blush we set, forget her
            if (_life.Count > Active.Count || _lifeSweep++ % 60 == 0)
            {
                List<Giantess> gone = null;
                foreach (var kv in _life) if (kv.Key == null || !Active.ContainsKey(kv.Key)) (gone ?? (gone = new List<Giantess>())).Add(kv.Key);
                if (gone != null) foreach (var g in gone) { ReleaseBlush(g, _life[g]); if (_life[g].skirtOff && _life[g].skirt != null) _life[g].skirt.enabled = true; _life.Remove(g); }
            }
            foreach (var g in Active.Keys)
            {
                if (g == null || g.animator == null) continue;
                if (!_life.TryGetValue(g, out var L)) _life[g] = L = new Life { pokeSeen = Time.time };
                _moods.TryGetValue(g, out var m);
                bool mine = _strokeG == g && _onTarget;
                bool caress = mine && _strokeMoved && !_strokeFoot;
                try { Breathe(g, L, m, caress); } catch { }
                try { TrustTick(g, L); } catch { }
                try { AmuletEnjoy(g, mine && _strokeMoved); } catch { }
                try { Blush(g, L, m, caress); } catch { }
                try { ApproachBlink(g, L); } catch { }
                try { EarShrug(g, L, caress); } catch { }
                try { Shoulders(g, L, m, caress); } catch { }
                try { Pride(g, L, m); } catch { }
                try { FootPull(g, L); } catch { }
                try { FootEnjoyPose(g, L); } catch { }
                try { LegSpread(g, L); } catch { }
                try { SkirtCollider(g, L); } catch { }
                try { LegLift(g, L, m); } catch { }
                try { FoursToes(g, L); } catch { }
            }
        }

        // ---- breathing: a slow deep breath under a long caress; a catch (held breath, then a quicker one) at a poke
        private void Breathe(Giantess g, Life L, Mood m, bool caress)
        {
            float sincePoke = m != null ? Time.time - m.lastPoke : 99f;
            float calm = caress ? Mathf.Clamp01((Time.time - _strokeStart) / 6f) : 0f;
            float wantAmp = 1.4f * calm, wantFreq = Mathf.Lerp(0.25f, 0.17f, calm);
            if (sincePoke < 1.0f) wantAmp = 0f;                                          // holds her breath
            else if (sincePoke < 4f) { wantAmp = Mathf.Max(wantAmp, 1.2f); wantFreq = 0.45f; }   // then a few quicker ones
            L.breathAmp = Mathf.MoveTowards(L.breathAmp, wantAmp, Time.deltaTime * (wantAmp < L.breathAmp && sincePoke < 1f ? 2.5f : 0.6f));
            L.breathFreq = Mathf.Lerp(L.breathFreq, wantFreq, Time.deltaTime * 0.8f);
            L.breathPhase = Mathf.Repeat(L.breathPhase + Time.deltaTime * L.breathFreq, 1f);   // phase runs on: a tempo change never jumps
            if (L.breathAmp < 0.01f) return;
            var chest = g.animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? g.animator.GetBoneTransform(HumanBodyBones.Chest);
            if (chest == null) return;
            float a = L.breathAmp * 0.5f * (1f - Mathf.Cos(Mathf.PI * 2f * L.breathPhase));   // 0 → in → 0: rest at the bottom
            chest.rotation = Quaternion.AngleAxis(-a, g.transform.right) * chest.rotation;
        }

        // ---- blush: builds with a tender face/ear caress (less from a headpat), fades slowly afterwards
        private void Blush(Giantess g, Life L, Mood m, bool caress)
        {
            var em = g.expressionManager;
            if (em == null) return;
            bool cross = m != null && LevelOf(m.annoyance) >= 3;
            if (caress && !cross)
            {
                float rate = (_strokeFace ? (_onEar ? 0.07f : 0.05f) : StrokingTummy(g) ? 0.05f : 0.025f) * 0.5f;   // her tummy: as tender as her face (slow: the full blush is earned)
                L.warmth = Mathf.Min(1.2f, L.warmth + Time.deltaTime * rate);
                L.warmSeen = Time.time;
            }
            else if (Time.time - L.warmSeen > 3f) L.warmth = Mathf.Max(0f, L.warmth - Time.deltaTime * (cross ? 0.08f : 0.04f));
            var want = Expression.BlushType.None;
            float h = L.blushSet == Expression.BlushType.None ? 0f : 0.05f;   // hysteresis: no flicker at a threshold
            if (L.warmth > 0.9f - h) want = Expression.BlushType.Max;
            else if (L.warmth > 0.55f - h) want = Expression.BlushType.Mid;
            else if (L.warmth > 0.25f - h) want = Expression.BlushType.Low;
            if (Time.time < L.goalBlushUntil) want = Expression.BlushType.Max;
            if (_debug.Value && Time.time >= L.blushLogAt && (em.overrideBlushType != Expression.BlushType.None || L.warmth > 0.2f))
            {
                L.blushLogAt = Time.time + 2f;
                string eyeEv = "?", mouthEv = "?";
                try { eyeEv = HarmonyLib.Traverse.Create(em.eyeOverride).Field("event").GetValue()?.ToString() ?? "-"; mouthEv = HarmonyLib.Traverse.Create(em.mouthOverride).Field("event").GetValue()?.ToString() ?? "-"; } catch { }
                Log.LogInfo($"[Blush] {g.dialogue?.character}: override={em.overrideBlushType} ours={L.blushSet} want={want} warmth={L.warmth:0.00} goalFlash={(Time.time < L.goalBlushUntil)} eye={eyeEv} mouth={mouthEv}");
            }
            if (want == L.blushSet && (want == Expression.BlushType.None || em.overrideBlushType == want)) return;
            // only ever write over our own value (a game event – the foot massage – sets its own)
            if (em.overrideBlushType != L.blushSet && em.overrideBlushType != Expression.BlushType.None) { if (_debug.Value && want > em.overrideBlushType) Log.LogInfo($"[Blush] {g.dialogue?.character}: game holds {em.overrideBlushType}, wanted {want}"); L.blushSet = Expression.BlushType.None; return; }
            em.overrideBlushType = want;   // the game cross-fades the blush textures itself
            L.blushSet = want;
        }

        private static bool EyesShut(Giantess g)
        {
            try
            {
                var e = (g.expressionManager.eyeOverride.GetOverride() ?? "").ToLowerInvariant();
                return e.Contains("happy") || e.Contains("laugh") || e.Contains("sleep") || e.Contains("closed") || e.Contains("doze");
            }
            catch { return false; }
        }

        // ---- your finger coming at her eye: she blinks (once, then not again for a moment)
        private void ApproachBlink(Giantess g, Life L)
        {
            var part = _strokeG == null && _pokeCenterG == g ? _pokePart : BodyPart.None;
            bool atEye = part == BodyPart.Eye || part == BodyPart.Glasses;
            if (atEye && EyesShut(g)) atEye = false;   // eyes already closed in a smile / laugh: nothing to blink
            if (atEye && L.hoverPrev != BodyPart.Eye && L.hoverPrev != BodyPart.Glasses && Time.time >= L.blinkCd && !_blinkAt.ContainsKey(g))
            {
                _blinkAt[g] = Time.time;
                L.blinkCd = Time.time + 1.5f;
            }
            L.hoverPrev = part;
        }

        // ---- her ear: sometimes a ticklish little shrug of that shoulder
        private void EarShrug(Giantess g, Life L, bool caress)
        {
            bool ear = caress && _strokeFace && _onEar;
            if (ear && !L.earPrev)   // which ear: fixed for this touch (her head turning doesn't switch it)
            {
                var head = g.animator.GetBoneTransform(HumanBodyBones.Head);
                L.earSideNow = head != null && Vector3.Dot(_lifeTouchPoint - head.position, g.transform.right) < 0f ? -1f : 1f;
            }
            L.earPrev = ear;
        }

        // ---- her shoulders show how she feels: up and a little in when tense, dropped when relaxed;
        //      a quick hunch now and then (a flustered poke, your finger at her eye), and the ticklish ear shrug on one side
        private void Shoulders(Giantess g, Life L, Mood m, bool caress)
        {
            int lvl = m != null ? LevelOf(m.annoyance) : 0;
            float sincePoke = m != null ? Time.time - m.lastPoke : 99f;
            bool wary = _strokeG == null && _pokeCenterG == g && (_pokePart == BodyPart.Eye || _pokePart == BodyPart.Glasses || (m != null && Time.time - m.eyePokedAt < 60f && _pokePart == BodyPart.Face));
            bool proud = L.prideW > 0f || L.prideOn;   // chest out: her shoulders stay back, no hunching over it
            // pokes: the shoulders come up once and stay up while the pokes keep coming (each one extends it), then ease down
            float want = (proud ? 0f : 0.18f * lvl) + (!proud && Time.time < L.pokeTenseUntil ? 0.6f : 0f);
            if (caress)
            {
                // a nice caress: at first her shoulders come up a little (a pleasant shiver), then slowly they let go and drop
                float d = Time.time - _strokeStart;
                float rise = lvl >= 3 ? 0f : 0.6f * Mathf.SmoothStep(0f, 1f, d / 1.1f);
                float relax = Mathf.SmoothStep(0f, 1f, (d - 3f) / 6f);
                want += Mathf.Lerp(rise, lvl >= 3 ? -0.2f : -0.7f, relax);
            }
            if (Dozing && _dozeG == g) want = -1f;
            want = Mathf.Clamp(want, -1f, 1f);
            // tensing is quicker than letting go
            bool startled = !proud && Time.time < L.pokeTenseUntil;
            L.tension = Mathf.MoveTowards(L.tension, want, Time.deltaTime * (want > L.tension ? (startled ? 1.8f : caress ? 0.5f : 0.3f) : 0.2f));
            // her ear: that shoulder comes up gently for as long as you stroke it, and goes down slowly after
            bool ear = caress && _strokeFace && _onEar;
            if (ear) L.shrugSide = L.earSideNow;
            L.earW = Mathf.MoveTowards(L.earW, ear ? 1f : 0f, Time.deltaTime * (ear ? 0.5f : 0.3f));
            float earLift = 5f * Mathf.SmoothStep(0f, 1f, L.earW);
            // the hand she holds you in: much less (it would move you)
            float heldSide = 0f;
            if (Time.frameCount - Plugin_Active.HeldFrame <= 3 && Plugin_Active.Poses.TryGetValue(g, out Pose hp) && hp != Pose.Free)
            {
                var lh = g.animator.GetBoneTransform(HumanBodyBones.LeftHand); var rh = g.animator.GetBoneTransform(HumanBodyBones.RightHand);
                Vector3 pp = PlayerDriver.GetPlayerPosition();
                if (lh != null && rh != null) heldSide = (lh.position - pp).sqrMagnitude < (rh.position - pp).sqrMagnitude ? -1f : 1f;
            }
            L.heldW = Mathf.MoveTowards(L.heldW, heldSide, Time.deltaTime * 1.5f);
            // a hunch: a flustered poke (chest / butt) or your finger at her eye
            if (m != null && m.lastPoke > L.pokeSeen)
            {
                L.pokeSeen = m.lastPoke;
                if (m.pleasedAt < m.lastPoke - 0.001f) L.pokeTenseUntil = Time.time + 2.5f;   // a poke she liked: no tensing
            }
            float he = Time.time - L.hunchAt, hunch = 0f;
            if (he >= 0f && he < L.hunchLen) { hunch = Mathf.Sin(Mathf.PI * he / L.hunchLen); hunch *= hunch; }
            float t = Mathf.SmoothStep(-1f, 1f, (L.tension + 1f) * 0.5f);   // eased, so it never moves at a constant rate
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                float lift = (t >= 0f ? 6f * t : 3.5f * t) + 9f * hunch + (L.shrugSide == side ? earLift : 0f);
                float inward = (t > 0f ? 4f * t : 0f) + 6f * hunch;
                float hold = 1f - 0.75f * Mathf.Clamp01(L.heldW * side);   // the holding side: a quarter
                lift *= hold; inward *= hold;
                if (Mathf.Abs(lift) < 0.01f && inward < 0.01f) continue;
                ShoulderMove(g, side, lift, inward);
            }
        }

        private static void Hunch(Life L) { L.hunchAt = Time.time; L.hunchLen = Random.Range(0.8f, 1.5f); L.hunchCd = Time.time + 6f; }

        /// <summary>Lift a shoulder (degrees, up +) and draw it forward/in.</summary>
        private static void ShoulderMove(Giantess g, float side, float lift, float inward)
        {
            var sh = g.animator.GetBoneTransform(side < 0f ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder);
            var arm = g.animator.GetBoneTransform(side < 0f ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            if (sh == null || arm == null) return;
            Vector3 outDir = (arm.position - sh.position).normalized;
            Vector3 upAx = Vector3.Cross(outDir, g.transform.up), inAx = Vector3.Cross(outDir, g.transform.forward);
            var q = Quaternion.identity;
            if (upAx.sqrMagnitude > 1e-6f) q = Quaternion.AngleAxis(lift, upAx.normalized) * q;
            if (inAx.sqrMagnitude > 1e-6f) q = Quaternion.AngleAxis(inward, inAx.normalized) * q;
            sh.rotation = q * sh.rotation;
        }

        // ---- a poke in her eye: her hand twitches – you feel it (a small, quickly fading shake of the view)
        private float _camJoltAt = -99f, _camJoltSeed;
        private float _camJoltAmp = 1.2f; private bool _camJoltStomp;
        private void StartCamJolt(float amp = 1.2f, bool stomp = false) { _camJoltAt = Time.time; _camJoltSeed = Random.value * 10f; _camJoltAmp = amp; _camJoltStomp = stomp; }
        private bool CamJolt(out Quaternion q)
        {
            q = Quaternion.identity;
            float len = _camJoltStomp ? 0.6f : 0.45f;
            float e = Time.time - _camJoltAt;
            if (e < 0f || e > len) return false;
            float env = Mathf.SmoothStep(0f, 1f, e / 0.04f) * (1f - e / len) * (1f - e / len);   // in at once, dies out softly
            float a = _camJoltAmp * env;
            q = _camJoltStomp ? Quaternion.Euler(a * 1.4f * Mathf.Sin(e * 30f), a * 0.3f * Mathf.Sin(e * 23f + _camJoltSeed), a * 0.4f * Mathf.Sin(e * 26f))   // a thump: mostly up-down
                : Quaternion.Euler(a * Mathf.Sin((e * 38f) + _camJoltSeed), a * 0.7f * Mathf.Sin((e * 31f) + _camJoltSeed * 2f), a * 0.5f * Mathf.Sin(e * 27f));
            return true;
        }

        // ---- Red, the first liked chest pokes: she proudly puts her chest out – and keeps it so until you annoy her
        private void StartPride(Giantess g) { if (IsAkipo(g) && !AkipoInNightgown(g)) return; /* Akipo: her nest (and the chest out with it) only in her nightgown */ if (_life.TryGetValue(g, out var L)) { L.prideOn = true; L.prideSeen = Time.time; } }
        private void Pride(Giantess g, Life L, Mood m)
        {
            if (L.prideOn && m != null && LevelOf(m.annoyance) >= 2) L.prideOn = false;   // only real annoyance ends it
            if (L.prideOn && IsAkipo(g) && !AkipoInNightgown(g)) L.prideOn = false;   // changed out of her nightgown
            bool mouthScene = (_mouthG == g && (_mouthOpen || _zoom > 0f)) || (_dropping && HeldBy(g)) || (_eating && _mouthG == g);   // (also the gulp / eating scenes)   // her mouth scene: chest down for now (her head sits higher with it, the aim at her lips is off)
            bool want = (L.prideOn || Time.time < L.prideBounceUntil) && !mouthScene;   // (also while you bounce on her chest)
            L.prideW = Mathf.MoveTowards(L.prideW, want ? 1f : 0f, Time.deltaTime * (want ? 1.4f : 0.8f));
            if (L.prideW <= 0f) return;
            float k = Mathf.SmoothStep(0f, 1f, L.prideW);
            var chest = g.animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? g.animator.GetBoneTransform(HumanBodyBones.Chest);
            if (chest != null) chest.rotation = Quaternion.AngleAxis(-13f * k, g.transform.right) * chest.rotation;   // breastbone up and out
            ShoulderMove(g, -1f, 3f * k, -18f * k);   // shoulders drawn well back: the chest comes forward
            ShoulderMove(g, 1f, 3f * k, -18f * k);
        }

        // ---- a ticklish foot (Red): she pulls it back a little – quick out, slow home. Only the knee bends (the foot
        //      comes up and back, never down into the floor), a few degrees.
        private Vector3 _footHitN, _footHitP; private float _footHitAt = -99f;
        /// <summary>Where (and which way the skin faced) your finger last touched her foot – to tell the sole from the top.</summary>
        private void NoteFootHit(Vector3 p, Vector3 n, string bone = null) { _footHitP = p; _footHitN = n; _footHitAt = Time.time; _footHitToes = TopBone(bone).Contains("toe"); }
        private bool _footHitToes;
        /// <summary>The bone with the most weight in a pick's bone list ("toes_01.l:0,95 foot.l:0,05" → "toes_01.l").</summary>
        private static string TopBone(string bones) { if (string.IsNullOrEmpty(bones)) return ""; int c = bones.IndexOf(':'); return (c > 0 ? bones.Substring(0, c) : bones).ToLowerInvariant(); }

        /// <summary>Her toe bone (the humanoid map often leaves it out: then by name under the foot).</summary>
        private static Transform ToesOf(Giantess g, bool left)
        {
            var t = g.animator.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
            if (t != null) return t;
            var f = g.animator.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            if (f == null) return null;
            foreach (Transform c in f) if (c.name.ToLowerInvariant().Contains("toe")) return c;
            return null;
        }

        private void StartFootPull(Giantess g)
        {
            if (!_life.TryGetValue(g, out var L)) return;
            var lf = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.LeftFoot) : null;
            var rf = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.RightFoot) : null;
            if (lf == null || rf == null || Time.time - _footHitAt > 1f) return;
            bool left = _strokeG == g && _strokeFoot ? _footLeft : (lf.position - _footHitP).sqrMagnitude < (rf.position - _footHitP).sqrMagnitude;
            // the sole only: the skin there faces away from her knee (down when she stands, out front when she sits)
            var foot = left ? lf : rf;
            var shin = g.animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
            if (shin == null || Vector3.Dot(_footHitN, (foot.position - shin.position).normalized) < 0.3f) return;
            // she gets used to it: each tickle soon after the last one pulls less, then not at all – after a pause, again
            if (Time.time - L.footPullLast > 6f) L.footPullCount = 0;
            L.footPullLast = Time.time;
            float amp = 1f - 0.3f * L.footPullCount++;
            if (amp <= 0.05f) return;
            L.footPullAmp = Mathf.Max(amp, L.footPullK > 0.01f ? L.footPullAmp * L.footPullK : 0f);
            L.footPullAt = Time.time; L.footPullLeft = left;
        }

        /// <summary>Up fast, and held while your finger stays on her sole; then home slowly.</summary>
        private float FootPullNow(Giantess g, Life L)
        {
            bool holding = _strokeG == g && _strokeFoot && !_strokeLeg && _footLeft == L.footPullLeft && (Input.GetMouseButton(0) || Input.GetMouseButton(1));
            bool up = Time.time - L.footPullAt < 0.15f || (holding && Time.time - L.footPullAt < 10f);
            L.footPullK = Mathf.MoveTowards(L.footPullK, up ? 1f : 0f, Time.deltaTime * (up ? 1f / 0.15f : 1f / 1.1f));
            return Mathf.SmoothStep(0f, 1f, L.footPullK) * L.footPullAmp;
        }

        private void FootPull(Giantess g, Life L)
        {
            float k = FootPullNow(g, L);
            if (k > 0f) KneeLift(g, L.footPullLeft, 9f * k);
        }

        /// <summary>Her knee comes up a few degrees; the shin tips down as much as the knee rose, so the heel stays where it
        /// was (sitting with her legs out on the floor; standing straight-legged it does nothing – the foot never goes lower).</summary>
        private static void KneeLift(Giantess g, bool left, float a)
        {
            var thigh = g.animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
            var shin = g.animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
            var foot = g.animator.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            if (thigh == null || shin == null || foot == null || a <= 0f) return;
            Vector3 up = g.transform.up;
            Vector3 thighDir = shin.position - thigh.position;
            float l1 = thighDir.magnitude, l2 = (foot.position - shin.position).magnitude;
            Vector3 ax1 = Vector3.Cross(thighDir, up);
            if (ax1.sqrMagnitude < 1e-6f || l2 < 1e-4f) return;
            thigh.rotation = Quaternion.AngleAxis(a, ax1.normalized) * thigh.rotation;   // knee up
            Vector3 shinDir = foot.position - shin.position;                              // (positions follow at once)
            Vector3 ax2 = Vector3.Cross(shinDir, -up);
            if (ax2.sqrMagnitude < 1e-6f) return;
            float rise = l1 * Mathf.Sin(a * Mathf.Deg2Rad);
            float tip = Mathf.Asin(Mathf.Clamp(rise / l2, -1f, 1f)) * Mathf.Rad2Deg;
            shin.rotation = Quaternion.AngleAxis(a + tip, ax2.normalized) * shin.rotation;   // heel back down
        }

        // ---- a pleasant foot massage: rubbing the inside of her sole she turns the foot out a little (offering it);
        //      rubbing the top of her foot her knee slowly comes up and the foot stretches from flexed to pointed
        private void FootEnjoyNote(Giantess g)
        {
            if (g.dialogue == null || g.dialogue.character != CharacterType.RedTwin || !_life.TryGetValue(g, out var L)) return;   // Red only: her sitting pose suits it
            L.enjoyAt = Time.time;
        }
        // ---- trust, step by step, on each leg: her foot first, then below her knee (calf/shin) – both legs, then she opens
        // her legs. Any calm stroke there counts (time your hand is on it and moving); skip ahead and it doesn't count.
        // While you build it up, her idle fidgets wait (they would pull her leg away from your hand).
        private void TrustTick(Giantess g, Life L)
        {
            if (g.dialogue == null || g.dialogue.character != CharacterType.RedTwin || L.thighsDone) return;
            if (_strokeG != g || !_strokeFoot || !_onTarget || !Input.GetMouseButton(0)) return;
            _moods.TryGetValue(g, out var m);
            if (m != null && LevelOf(m.annoyance) >= 2) return;
            HoldFidgets(g); MarkBusy(g);
            int zone = !_strokeLeg ? 0 : _legIsThigh ? 2 : 1;
            if (L.trust >= 1f) { ThighTick(g, L, m, zone); return; }
            HumanBodyBones bone = zone == 0 ? (_footLeft ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot)
                                : zone == 1 ? (_footLeft ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg)
                                : (_footLeft ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
            int side = _footLeft ? 0 : 1;
            if (zone == 2) return;              // her thigh: not part of it (too covered)
            if (zone > L.trustStep[side])
            {   // too far, too soon: she's not having it yet – a wary look, a little shake of the head
                if (_strokeMoved && Time.time >= L.trustCueAt)
                {
                    L.trustCueAt = Time.time + 2.5f;
                    try { g.expressionManager.eyeOverride.SetEvent("embarrased eyes"); g.expressionManager.mouthOverride.SetEvent("embarrased mouth"); if (m == null) _moods[g] = m = new Mood(); m.showing = true; m.clearAt = Time.time + 1.8f; } catch { }
                    if (zone == 2) StartFootPull(g);   // and her knee comes up, away from your hand
                }
                return;
            }
            if (zone < L.trustStep[side]) return;     // done already
            L.trustSeen = Time.time;
            if (!_strokeMoved) return;          // your hand resting there: not yet
            float need = zone == 0 ? 10f : 8f;
            L.trustProg[side] += Time.deltaTime / need;
            if (Time.time >= L.trustCueAt)
            {   // on the right track: a few hearts and a smile now and then
                L.trustCueAt = Time.time + 1.3f;
                HeartsAtHand(g, bone);
                try { g.expressionManager.eyeOverride.SetEvent("happy eyes"); g.expressionManager.mouthOverride.SetEvent("smile mouth"); if (m == null) _moods[g] = m = new Mood(); m.showing = true; m.clearAt = Time.time + 1.5f; } catch { }
            }
            if (L.trustProg[side] < 1f) return;
            L.trustProg[side] = 0f; L.trustStep[side]++;
            int done = L.trustStep[0] + L.trustStep[1];
            Log.LogInfo($"[Trust] Red: {(side == 0 ? "left" : "right")} {(zone == 0 ? "foot" : "lower leg")} done (left {L.trustStep[0]}/2, right {L.trustStep[1]}/2)");
            // a step won: a chime, a burst of hearts
            HeartsAtHand(g, bone); HeartsAtHand(g, HumanBodyBones.Head);
            GoalReached(g, "trust step");
            if (done >= 4)
            {
                L.trust = 1f; Log.LogInfo("[Trust] Red trusts you now (her legs may open)");
                RedSay(new[] { ("REDTWIN_DIALOGUE_CRUCIBLE_HUNGRY_5_1", DialogueExpression.Smug) });   // "Everything I wanted and more~"
            }
        }

        // ---- once she has opened her legs: each thigh in turn (2/2), and she praises you
        private static readonly (string key, DialogueExpression e)[] RedPraiseLines = {
            ("REDTWIN_DIALOGUE_ENDGAME_CHASE_GREAT_RESULT_3_2", DialogueExpression.Smug),        // "Good job. You're getting better at serving me~"
            ("REDTWIN_DIALOGUE_ENDGAME_CHASE_PERFECT_RESULT_1_2", DialogueExpression.Happy) };    // "That was everything I dreamed it would be. Well done"
        private void ThighTick(Giantess g, Life L, Mood m, int zone)
        {
            if (zone != 2 || L.spreadW < 0.3f || !_strokeMoved) return;   // her thighs, once she's opened up
            int side = _footLeft ? 0 : 1;
            if (L.thighDone[side]) return;
            HumanBodyBones bone = _footLeft ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg;
            L.thighProg[side] += Time.deltaTime / 7f;
            if (Time.time >= L.trustCueAt)
            {
                L.trustCueAt = Time.time + 1.3f;
                HeartsAtHand(g, bone);
                try { g.expressionManager.eyeOverride.SetEvent("happy eyes"); g.expressionManager.mouthOverride.SetEvent("smile mouth"); if (m == null) _moods[g] = m = new Mood(); m.showing = true; m.clearAt = Time.time + 1.5f; } catch { }
            }
            if (L.thighProg[side] < 1f) return;
            L.thighDone[side] = true;
            HeartsAtHand(g, bone); HeartsAtHand(g, HumanBodyBones.Head);
            int n = (L.thighDone[0] ? 1 : 0) + (L.thighDone[1] ? 1 : 0);
            GoalReached(g, "thigh");
            Log.LogInfo($"[Trust] Red: {(side == 0 ? "left" : "right")} thigh done ({n}/2)");
            if (n >= 2) { L.thighsDone = true; RedSay(RedPraiseLines, true); Log.LogInfo("[Trust] Red praises you"); }
        }

        private void FootEnjoyPose(Giantess g, Life L)
        {
            bool on = _strokeG == g && _strokeFoot && !_strokeLeg && _onTarget && Time.time - L.enjoyAt < 2.5f && Time.time - _footHitAt < 0.6f;
            bool left = _footLeft;
            int zone = 0;   // 1 inner sole, 2 top of the foot
            if (on)
            {
                var foot = g.animator.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                var shin = g.animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                var other = g.animator.GetBoneTransform(left ? HumanBodyBones.RightFoot : HumanBodyBones.LeftFoot);
                if (foot != null && shin != null && other != null)
                {
                    Vector3 leg = (foot.position - shin.position).normalized;
                    float face = Vector3.Dot(_footHitN, leg);
                    Vector3 inward = other.position - foot.position; inward -= Vector3.Project(inward, leg);
                    float side = inward.sqrMagnitude > 1e-6f ? Vector3.Dot(_footHitP - foot.position, inward.normalized) : 0f;
                    float size = (foot.position - shin.position).magnitude;
                    if (face < -0.2f) zone = 2;
                    else if (face > 0.3f && side > size * 0.04f) zone = 1;
                }
            }
            if (zone != 0) { L.enjoyLeft = left; L.enjoyZone = zone; }
            // slow in, slower out
            L.enjoyInW = Mathf.MoveTowards(L.enjoyInW, zone == 1 ? 1f : 0f, Time.deltaTime * (zone == 1 ? 0.5f : 0.35f));
            L.enjoyTopW = Mathf.MoveTowards(L.enjoyTopW, zone == 2 ? 1f : 0f, Time.deltaTime * (zone == 2 ? 0.35f : 0.3f));
            float wi = Mathf.SmoothStep(0f, 1f, L.enjoyInW), wt = Mathf.SmoothStep(0f, 1f, L.enjoyTopW);
            if (wi <= 0f && wt <= 0f) return;
            bool lf = L.enjoyLeft;
            if (wt > 0f) KneeLift(g, lf, 6f * wt);
            var ft = g.animator.GetBoneTransform(lf ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            var sh = g.animator.GetBoneTransform(lf ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
            var toes = ToesOf(g, lf);
            var ot = g.animator.GetBoneTransform(lf ? HumanBodyBones.RightFoot : HumanBodyBones.LeftFoot);
            if (ft == null || sh == null) return;
            if (toes == null) toes = ft;   // no toe bone: her toes point up (sitting)
            Vector3 legD = (ft.position - sh.position).normalized;
            Vector3 toeD = toes.position - ft.position; toeD -= Vector3.Project(toeD, legD);
            if (toeD.sqrMagnitude < 1e-8f) toeD = g.transform.up - Vector3.Project(g.transform.up, legD);
            if (toeD.sqrMagnitude < 1e-8f) return;
            toeD.Normalize();
            if (wt > 0f)
            {
                // flexed → pointed: the toes turn toward the line of her leg
                Vector3 ax = Vector3.Cross(toeD, legD);
                if (ax.sqrMagnitude > 1e-6f) ft.rotation = Quaternion.AngleAxis(18f * wt, ax.normalized) * ft.rotation;
            }
            if (wi > 0f && ot != null)
            {
                // the foot turns out a little: the toes swing away from her other foot
                Vector3 outD = ft.position - ot.position; outD -= Vector3.Project(outD, legD);
                Vector3 ax = Vector3.Cross(toeD, outD);
                if (ax.sqrMagnitude > 1e-8f) ft.rotation = Quaternion.AngleAxis(9f * wi, ax.normalized) * ft.rotation;
            }
        }

        // ---- Red, sitting with her legs out: you stand on her shin (free roam) and caress it nicely – she slowly lifts
        //      that leg off the floor, knee straight, and you go up with it (carried along on her shin)
        private Matrix4x4 _liftShinM; private bool _liftShinHad;
        private Vector3 _liftCarry; private float _liftLogAt, _liftBehAt;
        /// <summary>From Update: move you by what her leg moved last frame (like the game's own moving platforms).</summary>
        private void ApplyLiftCarry()
        {
            if (_liftCarry == Vector3.zero) return;
            var pl = PlayerDriver.LocalPlayer;
            // her leg (its solid capsule) has already come up under you: let you through it for this one move, or the
            // controller would push you out of it in jerks
            var off = _solidOff; off.Clear();
            foreach (var c in _solid.Values) if (c != null && c.enabled) { c.enabled = false; off.Add(c); }
            try { if (pl != null && !pl.footGrabbed) pl.controller.m_CharacterController.Move(_liftCarry); } catch { }
            foreach (var c in off) c.enabled = true;
            _liftCarry = Vector3.zero;
        }
        private void LegLift(Giantess g, Life L, Mood m)
        {
            bool red = g.dialogue != null && g.dialogue.character == CharacterType.RedTwin;
            var pl = PlayerDriver.LocalPlayer;
            bool free = Plugin_Active.Poses.TryGetValue(g, out Pose p) && p == Pose.Free;
            // you hold on to her foot (toes, from the side) for a while: she lifts it – and you, hanging on
            bool mouse = Input.GetMouseButton(0);   // left click: you hold on; let go and you drop
            bool grip = red && free && pl != null && !pl.footGrabbed && _strokeG == g && _strokeFoot && !_strokeLeg && _onTarget && mouse
                        && _footHitToes && !FootHitSole(g) && Time.time - _footHitAt < 0.6f && Time.time - _strokeStart > 2.5f && (m == null || LevelOf(m.annoyance) < 3)   // her toes (the big toe will do), not the sole
                        && !Fidgeting(g);   // one of her idle animations running: it finishes first
            // Akipo on all fours: the same with either foot (anywhere on it; the left button only – both are a massage), one at a time: the other one has to be back on the ground
            bool fours = FoursStill(g);
            if (fours) grip = free && pl != null && !pl.footGrabbed && _strokeG == g && _strokeFoot && !_strokeLeg && (L.liftW <= 0f || L.liftLeft == _footLeft) && _onTarget && mouse && !Input.GetMouseButton(1)
                        && Time.time - _footHitAt < 0.6f && Time.time - _strokeStart > 1.5f && PetMoodOk(g);
            if (grip && !L.hanging) { L.liftLeft = _footLeft; L.liftBack = fours; L.liftSelf = false; L.hanging = true; L.hangSet = false; if (fours) { Log.LogInfo("[AllFours] she lifts her foot with you"); SayIdle(CharacterType.Akipo, FoursLiftLines); } else RedSay(RedLiftLines); }
            if (L.liftBack && !fours && (L.hanging || L.liftW > 0f)) { L.hanging = L.liftSelf = false; L.liftSeen = -99f; L.liftPeak = 0f; }   // (she gets up: that leg down right away)
            if (L.hanging && (!mouse || pl == null || pl.footGrabbed || !free || _dropping)) L.hanging = false;   // let go: you drop
            if (L.hanging) L.liftSeen = Time.time;
            if (L.liftW > 0f || L.hanging) MarkBusy(g);   // no idle animation while her leg is up
            if (L.liftW > 0f || L.hanging || grip) HoldFidgets(g);   // (her idle fidgets, whichever idle she is in)
            bool on = Time.time - L.liftSeen < 1.5f;
            float before = L.liftW;
            L.liftW = Mathf.MoveTowards(L.liftW, on ? 1f : 0f, Time.deltaTime * (on ? (L.liftBack ? 0.25f : 0.15f) : L.liftSelf ? 0.35f : 0.8f));   // slow up (~7 s), down quickly (~1.3 s)
            L.liftFull = L.liftBack && !L.liftLeft && L.hanging && L.liftW >= 1f ? L.liftFull + Time.deltaTime : 0f;
            bool higher = L.liftBack && on && (L.liftFull > FoursThighWait || (!L.hanging && L.liftW2 > 0f));
            L.liftW2 = Mathf.MoveTowards(L.liftW2, higher ? 1f : 0f, Time.deltaTime * (higher ? (L.hanging ? 0.22f : 0f) : 0.8f));
            if (L.liftSelf && L.liftW <= 0f && !on) { L.liftSelf = false; L.liftPeak = 0f; }
            if (!on && before > 0f && L.liftW <= 0f && L.liftPeak > 0.3f) { StartCamJolt((0.9f + 1.2f * L.liftPeak) * (L.liftBack ? 0.5f : 1f), true); L.liftPeak = 0f; }   // her heel thumps down: a little stomp
            if (on) L.liftPeak = Mathf.Max(L.liftPeak, L.liftW);
            if (L.liftW <= 0f) return;
            if (_debug.Value && Time.time > _liftBehAt)
            {
                _liftBehAt = Time.time + 1f;
                var b = g.aiLogic?.currentBehaviour; string st = "";
                try { st = b?.GetType().GetField("state")?.GetValue(b)?.ToString() ?? ""; } catch { }
                var asi = g.animator.GetCurrentAnimatorStateInfo(0);
                if (_debug.Value) Log.LogInfo($"[Lift] behaviour {b?.GetType().Name} {st} | anim state {asi.shortNameHash} t={asi.normalizedTime:0.00} loop={asi.loop} | transition={g.animator.IsInTransition(0)}");
            }
            float w = Mathf.SmoothStep(0f, 1f, L.liftW);
            var thigh = g.animator.GetBoneTransform(L.liftLeft ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
            var shin = g.animator.GetBoneTransform(L.liftLeft ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
            var foot = g.animator.GetBoneTransform(L.liftLeft ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            if (thigh == null || shin == null || foot == null) return;
            // knee straight: the shin turns into the line of the thigh
            Vector3 thighDir = shin.position - thigh.position, shinDir = foot.position - shin.position;
            if (L.liftBack)
            {   // on all fours it is the other way round: her knee stays on the ground and only bends further, as far as a knee likes to
                float open = Vector3.Angle(shinDir, -thighDir), more = Mathf.Clamp(open - FoursKneeMin, 0f, FoursKneeMore);
                Vector3 fold = Vector3.Cross(shinDir, -thighDir);
                if (fold.sqrMagnitude > 1e-8f) shin.rotation = Quaternion.AngleAxis(more * w, fold.normalized) * shin.rotation;
                if (_debug.Value && Time.time > _liftLogAt) { _liftLogAt = Time.time + 2f; Log.LogInfo($"[Lift] all fours: knee open {open:0} deg, bends {more * w:0} of {more:0}"); }
            }
            else shin.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(shinDir, thighDir), w) * shin.rotation;
            if (L.liftBack && L.liftW2 > 0f)
            {   // then from the hip as well: the thigh swings back and up, her other knee and her right hand carry her
                Vector3 back = Vector3.Cross(thighDir, -g.transform.forward);
                if (back.sqrMagnitude > 1e-8f) thigh.rotation = Quaternion.AngleAxis(FoursThigh * Mathf.SmoothStep(0f, 1f, L.liftW2), back.normalized) * thigh.rotation;
            }
            // the whole leg up from the hip
            Vector3 ax = Vector3.Cross(thighDir, g.transform.up);
            if (!L.liftBack && ax.sqrMagnitude > 1e-6f) thigh.rotation = Quaternion.AngleAxis(12f * w, ax.normalized) * thigh.rotation;
            // her foot stretches to a point as it leaves the floor
            var toes = ToesOf(g, L.liftLeft) ?? foot;   // no toe bone: her toes point up (sitting)
            {
                Vector3 legD = (foot.position - shin.position).normalized;
                Vector3 toeD = toes.position - foot.position; toeD -= Vector3.Project(toeD, legD);
                if (toeD.sqrMagnitude < 1e-8f) toeD = g.transform.up - Vector3.Project(g.transform.up, legD);
                Vector3 pax = Vector3.Cross(toeD, legD);
                if (pax.sqrMagnitude > 1e-8f) foot.rotation = Quaternion.AngleAxis(30f * w, pax.normalized) * foot.rotation;
                if (_debug.Value && w > 0.5f && Time.time > _liftLogAt) { _liftLogAt = Time.time + 2f; Log.LogInfo($"[Lift] point: toes bone {(g.animator.GetBoneTransform(L.liftLeft ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes) != null)}, toe dir {toeD.normalized}, leg {legD}, axis {pax.normalized}, foot {foot.name}"); }
            }
            // hanging on: you stay where you hold her foot (in its final, lifted and pointed pose)
            if (L.hanging && pl != null)
            {
                if (!L.hangSet)
                {
                    // you pull yourself in close to her foot: the body right against it (not at arm's length)
                    Vector3 at = pl.transform.position, gripP = _footHitP;
                    Vector3 off = at - gripP; float dy = off.y; off.y = 0f;
                    float r = 0.4f;
                    try { r = pl.controller.m_CharacterController.radius * pl.transform.lossyScale.x * 1.15f; } catch { }
                    Vector3 close = gripP + Vector3.ClampMagnitude(off, r) + Vector3.up * dy;
                    // the grip point rides on her foot; you hang straight below it (your offset from it stays level in the
                    // world – it doesn't swing out with her foot as it turns)
                    L.hangGrip = foot.InverseTransformPoint(gripP); L.hangFrom = at - gripP; L.hangLocal = close - gripP; L.hangSet = true; L.hangAt = Time.time;
                }
                float hk = Mathf.SmoothStep(0f, 1f, (Time.time - L.hangAt) / 0.6f);   // drawn in over ~0.6 s
                pl.transform.position = foot.TransformPoint(L.hangGrip) + Vector3.Lerp(L.hangFrom, L.hangLocal, hk);
                ZeroFall(pl);
            }
        }

        // ---- Red, sitting with her legs out: you walk in between her legs – she opens them a little while you are there
        private void LegSpread(Giantess g, Life L)
        {
            bool red = g.dialogue != null && g.dialogue.character == CharacterType.RedTwin;
            bool between = false; float depth = 0f;
            var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips);
            var lf = g.animator.GetBoneTransform(HumanBodyBones.LeftFoot); var rf = g.animator.GetBoneTransform(HumanBodyBones.RightFoot);
            var lt = g.animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg); var rt = g.animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            if (hips == null || lf == null || rf == null || lt == null || rt == null) return;
            if (red && Plugin_Active.Poses.TryGetValue(g, out Pose p) && p == Pose.Free && PlayerDriver.LocalPlayer != null && !PlayerDriver.LocalPlayer.footGrabbed)
            {
                // inside the triangle hips – left foot – right foot (seen from above), and near the floor she sits on
                Vector3 pp = PlayerDriver.GetPlayerPosition();
                // opened already: measure between where her feet are now (spread), not where the animation has them
                Vector3 lp = L.spreadW > 0f ? L.spreadLF : lf.position, rp = L.spreadW > 0f ? L.spreadRF : rf.position;
                Vector2 P = new Vector2(pp.x, pp.z), A = new Vector2(hips.position.x, hips.position.z), B = new Vector2(lp.x, lp.z), C = new Vector2(rp.x, rp.z);
                float d = (B.y - C.y) * (A.x - C.x) + (C.x - B.x) * (A.y - C.y);
                if (Mathf.Abs(d) > 1e-6f)
                {
                    float u = ((B.y - C.y) * (P.x - C.x) + (C.x - B.x) * (P.y - C.y)) / d, v = ((C.y - A.y) * (P.x - C.x) + (A.x - C.x) * (P.y - C.y)) / d;
                    float m = L.spreadW > 0f ? -0.04f : 0.05f;   // a little slack once open (no flicker at the edge)
                    between = u > 0.02f && v > m && 1f - u - v > m && pp.y < hips.position.y;
                    if (between) depth = Mathf.Clamp01(u);   // 0 at her feet … 1 at her hips
                }
            }
            L.depth = between ? depth : 0f;
            // the further in you come (toward her thighs), the wider she opens
            // trust: earned with a foot massage, lost when she's annoyed (and it fades if you leave her alone a long while)
            _moods.TryGetValue(g, out var tm);
            if (tm != null && LevelOf(tm.annoyance) >= 2 && Time.time - L.warnAt > 30f && L.clampMode == 0 && L.clampW <= 0f /* her crotch warning: she stays open a while – touch again and she squeezes */) { if (L.trustStep[0] + L.trustStep[1] > 0 || L.trustProg[0] + L.trustProg[1] > 0f) Log.LogInfo("[Trust] Red is annoyed: trust gone"); L.trust = 0f; L.trustStep[0] = L.trustStep[1] = 0; L.trustProg[0] = L.trustProg[1] = 0f; L.thighProg[0] = L.thighProg[1] = 0f; L.thighDone[0] = L.thighDone[1] = false; L.thighsDone = false; }
            // (it never fades on its own: only annoying her takes it away)
            if (between && L.trust >= 1f) HoldFidgets(g);   // you're in: no new fidget gets in the way of her opening
            float wantS = between && L.trust >= 1f && Time.time >= L.clampUntil + 20f && (L.spreadW > 0f || (!Fidgeting(g) && !LiftingFoot(g))) ? Mathf.Lerp(0.6f, 1.8f, depth) : 0f;   // after a squeeze: no more opening for a while
            if (wantS > 0f && L.spreadW <= 0f && Time.time >= _spreadSaidAt) {
                _spreadSaidAt = Time.time + 45f;
                if (!L.trustSaid) { L.trustSaid = true; StartCoroutine(RedTrustLines()); }   // the first time she lets you in: an invitation, and a warning
                else RedSay(RedSpreadLines);
            }
            L.spreadW = Mathf.MoveTowards(L.spreadW, wantS, Time.deltaTime * (wantS > L.spreadW ? 0.5f : 0.4f));
            // the squeeze (a touch at her crotch): her thighs snap shut on you – fast in, a hold, slowly open again
            // the squeeze: 1 slow and oppressive, 2 a snap, 3 slow until you black out
            bool clamp = Time.time >= L.clampAt && Time.time < L.clampUntil;
            float inT = L.clampMode == 2 ? 0.12f : L.clampMode == 3 ? 2.5f : 1.5f;
            L.clampW = Mathf.MoveTowards(L.clampW, clamp ? 1f : 0f, Time.deltaTime * (clamp ? 1f / inT : 0.5f));
            if (clamp) ClampTick(g, L);
            else { L.clampHeld = false; if (L.clampW <= 0f) L.clampMode = 0; }
            UnderSkirt(g, L, between);
            if (L.spreadW <= 0f && L.clampW <= 0f && Time.time - L.warnAt > 0.9f) return;
            float w = L.spreadW <= 1f ? Mathf.SmoothStep(0f, 1f, L.spreadW) : L.spreadW;   // (eased from rest; beyond 1 it follows directly)
            float cw = Mathf.SmoothStep(0f, 1f, L.clampW);
            // the warning (you can't see her face from under there): her thighs twitch in toward you, and open again
            float wt = Time.time - L.warnAt;
            if (wt >= 0f && wt < 0.9f) { float pulse = Mathf.Sin(Mathf.PI * Mathf.Clamp01(wt / 0.9f)); cw = Mathf.Max(cw, 0.45f * pulse * pulse); }
            float ang = Mathf.Lerp(9f * w, 0f, cw);   // shut: back to her resting pose (no further – the thighs would meet)
            Vector3 up = g.transform.up, mid = (lf.position + rf.position) * 0.5f;
            foreach (var (thigh, foot) in new[] { (lt, lf), (rt, rf) })
            {
                Vector3 leg = foot.position - thigh.position, outD = foot.position - mid; outD -= Vector3.Project(outD, up);
                Vector3 ax = Vector3.Cross(leg, outD);   // swings the leg outward, along the floor
                if (ax.sqrMagnitude < 1e-8f) continue;
                thigh.rotation = Quaternion.AngleAxis(ang, ax.normalized) * thigh.rotation;
            }
            L.spreadLF = lf.position; L.spreadRF = rf.position;
        }

        // ---- under her skirt: the further in, the darker it gets (soft, from the edges); her thighs shut: darker still
        private float _skirtDark;
        private void DrawUnderSkirt()
        {
            if (Event.current.type != EventType.Repaint) return;
            float want = 0f;
            foreach (var L in _life.Values) want = Mathf.Max(want, L.skirtIn);
            _skirtDark = Mathf.MoveTowards(_skirtDark, want, Time.deltaTime * (want > _skirtDark ? 1.2f : 1.5f));
            if (_skirtDark <= 0f) return;
            _softVignette ??= MakeSoftVignette();
            var old = GUI.color;
            GUI.color = new Color(0.03f, 0.01f, 0.02f, _skirtDark * 0.65f);   // an overall dimming…
            ODraw(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = new Color(0f, 0f, 0f, _skirtDark);                     // …deeper at the edges
            ODraw(new Rect(0, 0, Screen.width, Screen.height), _softVignette, ScaleMode.StretchToFill);
            GUI.color = old;
        }

        /// <summary>Your hand at her crotch (from between her legs).</summary>
        private bool IsCrotch(Giantess g, MeshPick.Hit h)
        {
            if (!SomeoneBetween(g)) return false;
            var lt = g.animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg); var rt = g.animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            var lk = g.animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg); var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips);
            if (lt == null || rt == null || lk == null || hips == null) return false;
            float len = (lk.position - lt.position).magnitude;
            // the spot itself: between the tops of her thighs, a bit below the hip joints (not her panties' waistband on her tummy)
            Vector3 mid = (lt.position + rt.position) * 0.5f;
            Vector3 down = -(hips.position - mid).normalized; if (Vector3.Dot(down, g.transform.up) > 0f) down = -g.transform.up;
            Vector3 spot = mid + down * 0.12f * len;
            return (h.point - spot).magnitude < len * 0.27f && Vector3.Dot(h.point - mid, g.transform.up) < 0.1f * len;
        }

        // Red's lines (the game's own voiced ones) for her leg lift, opening her legs, and shutting them on you
        private static readonly (string key, DialogueExpression e)[] RedLiftLines = {
            ("REDTWIN_DIALOGUE_ATTACK_STOMP_CAUGHT_5", DialogueExpression.Smug), ("REDTWIN_DIALOGUE_ATTACK_STOMP_START_1", DialogueExpression.Smug),
            ("REDTWIN_DIALOGUE_HOUSE_ATTACK_TIMEUP_1_2", DialogueExpression.Smug),      // Ooo~ what's this? My foot is casually drifting above you
            ("REDTWIN_DIALOGUE_ATTACK_STOMP_START_3", DialogueExpression.Smug),         // Order up, big sexy foot…
            ("REDTWIN_DIALOGUE_QUESTION_KEEPUP_A_1_4", DialogueExpression.Smile) };      // Either in my hand, or with you desperately clinging to my foot
        private static readonly (string key, DialogueExpression e)[] RedSpreadLines = {
            ("REDTWIN_DIALOGUE_ATTACK_STOMP_START_2", DialogueExpression.Smug), ("REDTWIN_DIALOGUE_LEVELSTART_DAWN_REPEAT100_1_2", DialogueExpression.Smile),
            ("REDTWIN_DIALOGUE_IDLE_STARING_1", DialogueExpression.Smug), ("REDTWIN_DIALOGUE_IDLE_STARING_2", DialogueExpression.Smug),
            ("REDTWIN_DIALOGUE_IDLE_STARING_4", DialogueExpression.Smile), ("REDTWIN_DIALOGUE_IDLE_STARING_8", DialogueExpression.Smug),
            ("REDTWIN_DIALOGUE_HOUSE_SURVIVED_NORMAL_REPEAT_3_2", DialogueExpression.Smug) };
        private static readonly (string key, DialogueExpression e)[] RedClampLines = {
            ("REDTWIN_DIALOGUE_ANGRY_FIRST_1", DialogueExpression.Angry), ("REDTWIN_DIALOGUE_ANGRY_FIRST_2", DialogueExpression.Angry), ("REDTWIN_DIALOGUE_ANGRY_FIRST_3", DialogueExpression.Angry) };
        private static readonly (string key, DialogueExpression e)[] RedClampAgainLines = {
            ("REDTWIN_DIALOGUE_ANGRY_REPEAT_1", DialogueExpression.Angry), ("REDTWIN_DIALOGUE_ANGRY_REPEAT_2", DialogueExpression.Screaming), ("REDTWIN_DIALOGUE_ANGRY_REPEAT_3", DialogueExpression.Angry) };
        private static readonly (string key, DialogueExpression e)[] RedCrotchWarnLines = {
            ("REDTWIN_DIALOGUE_EXPLOSION_WARNING_FIRST_1_1", DialogueExpression.Shocked), ("REDTWIN_DIALOGUE_STATUE_WARNING_FIRST_2_2", DialogueExpression.Angry),
            ("REDTWIN_DIALOGUE_STATUE_WARNING_FIRST_3_2", DialogueExpression.Angry), ("REDTWIN_DIALOGUE_EXPLOSION_WARNING_FIRST_2_2", DialogueExpression.Angry) };
        private float _spreadSaidAt;
        private System.Collections.IEnumerator RedTrustLines()
        {
            RedSay(new[] { ("REDTWIN_DIALOGUE_ATTACK_STOMP_START_2", DialogueExpression.Smug) });   // "Don't lie, you wanted this"
            yield return new WaitForSeconds(0.5f);
            yield return WaitTalkFree();
            SayIdle(CharacterType.RedTwin, new[] { ("REDTWIN_DIALOGUE_IDLE_SHIELD_LOW_2", DialogueExpression.Smug) }, true);   // "Better be a little more careful. Only I am allowed to defeat you"
        }

        // ---- her tummy growls: a small tremble in her belly (fades in and out, ~1.3 s)
        private Giantess _growlG; private float _growlShakeAt = -99f;
        private void GrowlTremble()
        {
            float t = Time.time - _growlShakeAt;
            float glen = 1.3f + 1.7f * _growlBig;
            if (_growlG == null || t < 0f || t > glen) { Dent3D.Wobble = 0f; return; }
            var sp = _growlG.animator != null ? _growlG.animator.GetBoneTransform(HumanBodyBones.Spine) : null;
            if (sp == null) return;
            float env = Mathf.Sin(Mathf.PI * t / glen); env *= env * _growlBig;            // 0 → 1 → 0, no jolt
            if (InHerLap(_growlG)) env *= _listenLap && _listenG == _growlG ? Mathf.Lerp(0.5f, 0.15f, _listenW) : 0.5f;   // so close to her: half as strong; your ear on her skin: only a faint quiver
            float a = env * (0.9f * Mathf.Sin(t * 2f * Mathf.PI * 13f) + 0.5f * Mathf.Sin(t * 2f * Mathf.PI * 7.3f));   // a rumble, uneven
            Dent3D.Wobble = env * Mathf.Sin(t * 2f * Mathf.PI * 6f);   // the skin under your hand rises and falls
            if (_skinDent.Value && !StrokingTummy(_growlG) && (_tuckG != _growlG || _tuckW <= 0f))
            {   // no hands on her tummy: it ripples on its own
                var hh = _growlG.animator.GetBoneTransform(HumanBodyBones.Hips); var cc = _growlG.animator.GetBoneTransform(HumanBodyBones.Chest) ?? sp;
                float size = hh != null ? Vector3.Distance(hh.position, cc.position) : 0.3f;
                Vector3 bp = BellyPoint(_growlG), n = _growlG.transform.forward;
                Dent3D.Press(_growlG, "", bp, n, bp, n, size * 0.7f, size * 0.05f * env);
            }
            a *= 0.5f;   // the body itself only a little
            sp.rotation = Quaternion.AngleAxis(a, _growlG.transform.right) * Quaternion.AngleAxis(a * 0.5f, _growlG.transform.forward) * sp.rotation;
        }

        /// <summary>Your hands are on the front of her tummy right now.</summary>
        private bool StrokingTummy(Giantess g) => _handsG == g && _handsPart == BodyPart.Tummy && BareTummy(_handsMesh) && IsTummy(g, _handsPartPoint) && !IsButtArea(g, _handsPartPoint);

        /// <summary>Her bare tummy: the body skin (on the twins' usual outfits the strip between top and skirt/panties) – not her clothes.</summary>
        private static bool BareTummy(string renderer)
        {
            string n = (renderer ?? "").ToLowerInvariant();
            foreach (var c in new[] { "skirt", "panties", "top", "shirt", "dress", "bra", "cloth", "sock", "stocking" }) if (n.Contains(c)) return false;
            return true;
        }

        // ---- a tickle on her tummy: she pulls it in a little (up fast, a short hold, eases back out)
        private Giantess _tuckG; private float _tuckAt = -99f, _tuckW;
        private Vector3 _tuckP;
        private void TuckTummy(Giantess g, Vector3? at = null) { if (_tuckG != g) _tuckW = 0f; _tuckG = g; _tuckAt = Time.time; _tuckP = at ?? (_handsG == g ? _handsPartPoint : _lifeTouchPoint); if (_debug.Value) Log.LogInfo($"[Tuck] {g.dialogue?.character} at {_tuckP} dent={_skinDent.Value} hands={StrokingTummy(g)}"); }

        /// <summary>The ticklish flinch as a dent in her tummy mesh: wide, quick in, slowly out. Hands on her tummy: added to their dent.</summary>
        internal float TuckDent(out float widen) { widen = 0f; if (_tuckG == null || _tuckW <= 0f) return 0f; float k = _tuckW * _tuckW * (3f - 2f * _tuckW); widen = 1.2f * k; return k; }
        private void TummyTuck()
        {
            if (_tuckG == null) return;
            bool on = Time.time - _tuckAt < 0.3f;   // each tickle keeps it pulled in a moment longer
            _tuckW = Mathf.MoveTowards(_tuckW, on ? 1f : 0f, Time.deltaTime * (on ? 1f / 0.1f : 1f / 1.6f));   // sucked in all at once, let out slowly
            Dent3D.Snappy = on && _tuckW < 1f;
            if (_tuckW <= 0f) { _tuckG = null; Dent3D.Snappy = false; return; }
            if (_skinDent.Value && !StrokingTummy(_tuckG))
            {   // no hands there (a tap): press her tummy ourselves, at the spot you poked
                var hp = _tuckG.animator != null ? _tuckG.animator.GetBoneTransform(HumanBodyBones.Hips) : null; var cp = _tuckG.animator != null ? _tuckG.animator.GetBoneTransform(HumanBodyBones.Chest) : null;
                float size = hp != null && cp != null ? Vector3.Distance(hp.position, cp.position) : 0.3f;
                Vector3 n = _tuckG.transform.forward;
                float kk = _tuckW * _tuckW * (3f - 2f * _tuckW);
                Dent3D.Press(_tuckG, "", _tuckP, n, _tuckP, n, size * 0.75f, size * 0.12f * kk);
            }
            var an = _tuckG.animator; if (an == null) return;
            var sp = an.GetBoneTransform(HumanBodyBones.Spine); var ch = an.GetBoneTransform(HumanBodyBones.Chest);
            float k = on ? Mathf.SmoothStep(0f, 1f, _tuckW) : _tuckW * _tuckW * (3f - 2f * _tuckW);
            Vector3 r = _tuckG.transform.right;
            // the belly goes in: the lower spine bends forward a touch, the chest straightens back up (head stays put)
            if (sp != null) sp.rotation = Quaternion.AngleAxis(5f * k, r) * sp.rotation;
            if (ch != null) ch.rotation = Quaternion.AngleAxis(-3f * k, r) * ch.rotation;
        }

        /// <summary>Red says one of these (urgent: cuts in over whatever is being said).</summary>
        private void RedSay((string key, DialogueExpression e)[] lines, bool urgent = false)
        {
            if (urgent) { try { if (_talk.Value) DialogueManager.Instance?.InterruptCurrentDialogue(); } catch { } }
            SayIdle(CharacterType.RedTwin, lines, urgent);
        }

        /// <summary>Where your hand is now (not where the stroke began): it slid down to her crotch, or touches her while she squeezes.</summary>
        private void WatchCrotchTouch()
        {
            bool mouse = Input.GetMouseButton(0) || Input.GetMouseButton(1);
            if (!mouse) foreach (var kv in _life) kv.Value.handOff = true;   // your hand off her: the next touch is a new one
            // squeezed: any new press counts (from between her thighs the click may not even find her)
            if (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1))
                foreach (var kv in _life)
                {
                    if (_debug.Value && (kv.Value.clampMode != 0 || kv.Value.clampW > 0f)) Log.LogInfo($"[Squeeze] press: mode={kv.Value.clampMode} w={kv.Value.clampW:F2} handOff={kv.Value.handOff} squeezing={InHerSqueeze(kv.Key)}");
                    if (kv.Key != null && kv.Value.handOff && InHerSqueeze(kv.Key)) { kv.Value.handOff = false; CrotchSqueeze(kv.Key); return; }
                }
            var g = _handsG;
            if (g == null || g.dialogue == null || g.dialogue.character != CharacterType.RedTwin || !_life.TryGetValue(g, out var L)) return;
            if (!mouse || !_handsHaveTarget || Time.time - _handsPickedAt > 0.4f) return;
            var h = new MeshPick.Hit { part = _handsPart, point = _handsPartPoint, renderer = _handsMesh, normal = _handsNormal };
            if (InHerSqueeze(g) ? L.handOff : IsCrotch(g, h)) CrotchSqueeze(g);   // squeezing: only a new touch (not the hand that set it off)
        }

        /// <summary>Her thighs are squeezing you (the slow squeeze, or still letting go).</summary>
        private bool InHerSqueeze(Giantess g) => _life.TryGetValue(g, out var L) && (L.clampMode == 1 || (L.clampW > 0.05f && L.clampMode != 2 && L.clampMode != 3));

        /// <summary>Red: you touched her there. 1st: a sharp warning. 2nd: a slow squeeze that drains your shield
        /// (stop and she lets go). Touch again while she still holds you: her thighs snap – you fly (shield) or crunch (none).
        /// After that: a slow squeeze until you black out.</summary>
        private void CrotchSqueeze(Giantess g)
        {
            if (!_life.TryGetValue(g, out var L) || L.clampMode == 2 || L.clampMode == 3) return;
            if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
            m.lastPoke = Time.time;
            try { g.expressionManager.eyeOverride.SetEvent("mad eyes"); g.expressionManager.mouthOverride.SetEvent("mad mouth"); m.showing = true; m.clearAt = Time.time + 6f; } catch { }
            MarkBusy(g);
            if (L.clampMode == 1 || L.clampW > 0.05f)
            {   // still in her grip: snap
                RedSay(RedClampAgainLines, true);
                L.clampMode = 2; L.clampAt = Time.time; L.clampUntil = Time.time + 1f; L.clampHit = false;
                Log.LogInfo($"[Squeeze] {g.dialogue?.character}: again – snap");
                return;
            }
            // the same touch going on (a stroke, a few clicks in a row): it doesn't count again right away
            if (Time.time - L.crotchLast < 2.5f) { L.crotchLast = Time.time; return; }
            // well behaved for a while: the warning is forgotten (not once she has squeezed you)
            if (L.crotchStrikes == 1 && Time.time - L.crotchLast > 90f) L.crotchStrikes = 0;
            L.crotchLast = Time.time;
            L.crotchStrikes++;
            m.annoyance = Mathf.Max(m.annoyance, _levelAt[Mathf.Min(3, _levelAt.Length - 1)] + 0.5f);   // a sharp warning: straight to level 3
            if (L.crotchStrikes == 1) { L.warnAt = Time.time; StartCamJolt(1.6f); PlayGameSoundPitch(SoundType.GiantessStepInteractionLvl1, 1f, 0.8f); RedSay(RedCrotchWarnLines, true); Log.LogInfo($"[Squeeze] {g.dialogue?.character}: warning"); return; }
            m.annoyance = Mathf.Max(m.annoyance, _levelAt[_levelAt.Length - 1] + 1f);   // mad
            RedSay(L.crotchStrikes == 2 ? RedClampLines : RedClampAgainLines, true);
            L.handOff = false;
            L.clampMode = L.crotchStrikes == 2 ? 1 : 3; L.clampAt = Time.time; L.clampHit = false; L.drainNext = Time.time + 0.8f;
            L.clampUntil = Time.time + (L.clampMode == 1 ? 6f : 99f);
            Log.LogInfo($"[Squeeze] {g.dialogue?.character}: {(L.clampMode == 1 ? "slow squeeze" : "squeeze to black")}");
        }

        private void ClampTick(Giantess g, Life L)
        {
            var pl = PlayerDriver.LocalPlayer; if (pl == null) return;
            // caught between her thighs: you can't walk out – only a new touch (she snaps, and throws you) or the end of it frees you
            if (!(L.clampMode == 2 && L.clampHit) && !pl.footGrabbed)
            {
                Vector3 now = pl.transform.position;
                if (!L.clampHeld) { L.clampHeld = true; L.clampPos = now; }
                Vector3 back = L.clampPos - now; back.y = Mathf.Min(0f, back.y);   // (gravity still works: never lifted)
                if (back.sqrMagnitude > 1e-6f)
                {
                    var off = _solidOff; off.Clear();
                    foreach (var c in _solid.Values) if (c != null && c.enabled) { c.enabled = false; off.Add(c); }
                    try { pl.controller.m_CharacterController.Move(back); } catch { }
                    foreach (var c in off) c.enabled = true;
                }
            }
            if (L.clampMode == 2)
            {
                if (L.clampHit || L.clampW < 1f) return;
                L.clampHit = true;
                StartCamJolt(3.5f, true); _squeezePulse = 1f;
                bool shield = false; try { shield = pl.GetShieldRatio > 0f; } catch { }
                if (shield)
                {
                    PlayGameSoundPitch(SoundType.PlayerShieldBreak, 1.3f, 0.9f);
                    var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips);
                    Vector3 away = hips != null ? PlayerDriver.GetPlayerPosition() - hips.position : -g.transform.forward; away.y = 0f;
                    if (away.sqrMagnitude < 1e-4f) away = g.transform.forward;
                    try { pl.BreakShield(); } catch { }
                    // like her flick when you're tiny: the game's own knock-back (you face her, it throws you back and up)
                    try
                    {
                        Vector3 toHer = -away.normalized;
                        _solidOffUntil = Time.time + 2.5f; L.skirtFree = Time.time + 2.5f;   // nothing of her catches you on the way out
                        if (L.skirt != null) L.skirt.enabled = false;
                        try { pl.shieldAnimator.Flash(1f); } catch { }
                        pl.SendFlyingStun(toHer, pl.controller.m_Jumping, 1f, Mathf.Max(1.5f, _launchUp.Value) * 1.5f, pierceShrunkImmunity: true);
                        Log.LogInfo("[Squeeze] sent flying");
                        StartCoroutine(RedSentYouFlying(g)); StartCoroutine(FlyingComment(CharacterType.RedTwin));   // the same lines as her flick
                    }
                    catch (System.Exception e) { Log.LogWarning("[Squeeze] launch: " + e.Message); }
                    L.clampUntil = Time.time + 0.35f;
                }
                else { Crunch(); L.clampUntil = Time.time + 3f; StartCoroutine(SqueezeToLobby(0.4f, 2.5f)); }
                return;
            }
            if (Time.time >= L.drainNext && L.clampW > 0.3f)
            {   // pulses of pressure, like her hand
                L.drainNext = Time.time + 0.6f; _squeezePulse = 1f; StartCamJolt(0.5f);
                try { float max = pl.shield.maxCharge.GetModifiedValue; pl.DamageShield(max * (L.clampMode == 3 ? 0.12f : 0.07f), DamageTags.NonLethal | DamageTags.IgnoreDifficulty | DamageTags.IgnoreDamageCall); } catch { }
            }
            if (L.clampMode == 3)
            {
                _blackout = Mathf.Max(_blackout, Mathf.InverseLerp(L.clampAt + 1.5f, L.clampAt + 6f, Time.time));
                if (!L.clampHit && Time.time > L.clampAt + 6.2f) { L.clampHit = true; Crunch(); StartCoroutine(SqueezeToLobby(0f, 1f)); }
            }
        }

        private void Crunch()
        {
            StartCamJolt(3.5f, true);
            PlayGameSoundPitch(SoundType.PlayerShieldBreak, 1.5f, 0.6f);
            PlayGameSoundPitch(SoundType.PlayerShieldBreak, 1.2f, 0.45f);
        }

        /// <summary>Crushed: the view goes dark, back to the lobby.</summary>
        private System.Collections.IEnumerator SqueezeToLobby(float delay, float fade)
        {
            yield return new WaitForSeconds(delay);
            while (_blackout < 1f) { _blackout = Mathf.MoveTowards(_blackout, 1f, Time.unscaledDeltaTime / fade); yield return null; }
            yield return new WaitForSecondsRealtime(0.6f);
            _moods.Clear(); _lastLevel.Clear(); _life.Clear();
            if (SceneLoader.Instance != null) SceneLoader.Instance.LoadScene(0);
            yield return new WaitForSecondsRealtime(2f);
            while (_blackout > 0f) { _blackout = Mathf.MoveTowards(_blackout, 0f, Time.unscaledDeltaTime * 0.8f); yield return null; }
        }

        /// <summary>Is the player under her skirt? (inside a skirt's bounds, between her legs) – either skirt length.</summary>
        private void UnderSkirt(Giantess g, Life L, bool between)
        {
            float want = 0f;
            if (between)
            {
                if (L.skirtRends == null)
                {
                    var list = new List<Renderer>();
                    foreach (var r in g.GetComponentsInChildren<Renderer>(true)) if (r.name.ToLowerInvariant().Contains("skirt")) list.Add(r);
                    L.skirtRends = list.ToArray();
                }
                Vector3 pp = PlayerDriver.GetPlayerPosition() + Vector3.up * 0.1f;
                foreach (var r in L.skirtRends)
                {
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    var b = r.bounds;
                    if (pp.x < b.min.x || pp.x > b.max.x || pp.z < b.min.z || pp.z > b.max.z || pp.y > b.max.y) continue;
                    // deeper inside (away from the hem) → darker
                    float edge = Mathf.Min(Mathf.Min(pp.x - b.min.x, b.max.x - pp.x), Mathf.Min(pp.z - b.min.z, b.max.z - pp.z));
                    want = Mathf.Max(want, 0.55f + 0.35f * Mathf.InverseLerp(0f, 0.3f * Mathf.Max(b.size.x, b.size.z), edge));
                }
                if (want <= 0f) want = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 1f, L.depth)) * 0.55f;   // fallback
            }
            L.skirtIn = Mathf.Min(1f, want + 0.2f * L.clampW);
        }

        /// <summary>Her leg is up (or going up/down): the foot-stroke toe play stays out of it.</summary>
        private bool LiftingFoot(Giantess g) => g != null && _life.TryGetValue(g, out var L) && (L.liftW > 0f || L.hanging);

        /// <summary>The last touch on her foot was on the sole (the skin faces away from her knee).</summary>
        private bool FootHitSole(Giantess g)
        {
            var f = g.animator.GetBoneTransform(_footLeft ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            var sh = g.animator.GetBoneTransform(_footLeft ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
            return f != null && sh != null && Vector3.Dot(_footHitN, (f.position - sh.position).normalized) > 0.3f;
        }

        /// <summary>One of her idle fidgets (the lobby background behaviour's interrupt) is playing.</summary>
        // ---- you touch one of the Twins while they chatter: they finish the gesture they're in, then stop talking (both)
        private readonly HashSet<Giantess> _chatStop = new HashSet<Giantess>();
        private void StopChatter()
        {
            if (_chatStop.Count == 0) return;
            List<Giantess> done = null;
            foreach (var g in _chatStop)
            {
                var ti = g != null ? g.aiLogic?.currentBehaviour as GiantessBehaviourLobbyTwinsIdle : null;
                if (ti == null || !ti.doTalking) { (done ??= new List<Giantess>()).Add(g); continue; }
                if (ti.state == GiantessBehaviourLobbyTwinsIdle.BehaviourState.TalkingInterrupt) continue;   // one more loop: let it finish
                if (ti.state != GiantessBehaviourLobbyTwinsIdle.BehaviourState.Talking) { (done ??= new List<Giantess>()).Add(g); continue; }
                Giantess other = null;
                foreach (var a in Active.Keys) if (a != null && a != g && a.dialogue != null && (a.dialogue.character == CharacterType.RedTwin || a.dialogue.character == CharacterType.BlueTwin)) other = a;
                foreach (var who in new[] { g, other })
                {
                    var b = who != null ? who.aiLogic?.currentBehaviour as GiantessBehaviourLobbyTwinsIdle : null;
                    if (b == null || b.state == GiantessBehaviourLobbyTwinsIdle.BehaviourState.TalkingInterrupt && who != g) continue;
                    try
                    {
                        b.doTalking = false;
                        b.State(GiantessBehaviourLobbyTwinsIdle.BehaviourState.Idle);
                        who.expressionManager.eyeOverride.ClearBehaviour(); who.expressionManager.mouthOverride.SetBehaviour(ExpressionEnum.MouthSmile);
                    }
                    catch { }
                }
                Log.LogInfo($"[Chat] {g.dialogue?.character}: touched – the Twins stop chattering");
                (done ??= new List<Giantess>()).Add(g);
            }
            if (done != null) foreach (var g in done) _chatStop.Remove(g);
        }

        /// <summary>Keeps her idle fidgets from starting (pushes their next time out), whichever idle behaviour she is in.</summary>
        private static void HoldFidgets(Giantess g)
        {
            try
            {
                float t = Time.time + 5f;
                var b = g.aiLogic?.currentBehaviour;
                if (b is GiantessBehaviourStandIdle si && si.interruptTime < t) si.interruptTime = t;
                else if (b is GiantessBehaviourLobbyTwinsIdle ti && ti.interruptTime < t) ti.interruptTime = t;
                else if (b is GiantessBehaviourGrabPlayerBackground bg && bg.interruptTime < t) bg.interruptTime = t;
            }
            catch { }
        }

        private static bool Fidgeting(Giantess g)
        {
            try
            {
                var b = g.aiLogic?.currentBehaviour;
                if (b is GiantessBehaviourLobbyTwinsIdle ti) return ti.state == GiantessBehaviourLobbyTwinsIdle.BehaviourState.IdleInterrupt;   // (their chatter gestures don't count: they talk all the time)
                if (b is GiantessBehaviourGrabPlayerBackground bg) return bg.state == GiantessBehaviourGrabPlayerBackground.BehaviourState.LevelSelectInterrupt;
                if (b is GiantessBehaviourStandIdle si) return si.state != GiantessBehaviourStandIdle.BehaviourState.Idle && si.state != GiantessBehaviourStandIdle.BehaviourState.Pause;
                return false;
            }
            catch { return false; }
        }

        /// <summary>You stand between her (spread) legs right now.</summary>
        private bool SomeoneBetween(Giantess g) => g != null && _life.TryGetValue(g, out var L) && L.spreadW > 0.05f;

        // debug: what are you standing on (finds invisible ramps)
        private float _groundLogAt; private string _groundLast;
        private void LogGround()
        {
            if (!_debug.Value || Time.time < _groundLogAt) return;
            _groundLogAt = Time.time + 0.5f;
            var pl = PlayerDriver.LocalPlayer;
            if (pl == null) return;
            Vector3 p = pl.transform.position + Vector3.up * 0.5f;
            if (!Physics.Raycast(p, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore)) return;
            var t = hit.collider.transform; string path = t.name;
            for (var q = t.parent; q != null && path.Length < 160; q = q.parent) path = q.name + "/" + path;
            string s = $"{hit.collider.GetType().Name} layer {hit.collider.gameObject.layer} '{path}'";
            if (s == _groundLast) return;
            _groundLast = s;
            if (_debug.Value) Log.LogInfo("[Ground] standing on " + s);
        }

        // ---- the game's own "Skirt Collider" (a big sphere at her hips): an invisible ramp up into her lap. Coming to
        //      it (between her legs, or right in front of it) it steps aside; it is back as soon as you leave.
        private void SkirtCollider(Giantess g, Life L)
        {
            if (!L.skirtLooked)
            {
                L.skirtLooked = true;
                foreach (var c in g.GetComponentsInChildren<Collider>(true)) if (c.name == "Skirt Collider") { L.skirt = c; break; }
            }
            if (L.skirt == null) return;
            // the game's skirt collider stays on – except Red with her legs open (you get in between); after she closes
            // them it stays off until you're out from under her skirt (never trapped inside it)
            bool red = g.dialogue != null && g.dialogue.character == CharacterType.RedTwin;
            bool open = red && (L.spreadW > 0f || L.clampW > 0f || Time.time < L.skirtFree);
            if (open) L.skirtOpenSeen = Time.time;
            bool near = open;
            var pl = PlayerDriver.LocalPlayer;
            if (!near && red && L.skirtOff && pl != null)
            {
                var b = L.skirt.bounds; Vector3 pp = pl.transform.position, c = b.center;
                Vector2 d = new Vector2(pp.x - c.x, pp.z - c.z);
                bool under = d.magnitude < b.extents.x * 1.3f && pp.y < b.max.y;
                near = under || Time.time - L.skirtOpenSeen < 1.5f;   // still under it (or just closed): stays off
            }
            if (L.skirt.enabled == near) { L.skirt.enabled = !near; L.skirtOff = near; }
        }

        /// <summary>Her legs under a long skirt: its collider keeps you out, so your reach to her leg counts from the
        /// skirt's edge (how far the hit point lies inside it, horizontally).</summary>
        private float SkirtReachBonus(Giantess g, BodyPart part, Vector3 at)
        {
            if (part != BodyPart.Leg || g == null || !_life.TryGetValue(g, out var L) || L.skirt == null || !L.skirt.enabled) return 0f;
            var b = L.skirt.bounds;
            if (at.y > b.max.y || at.y < b.min.y - 0.3f) return 0f;
            Vector2 d = new Vector2(at.x - b.center.x, at.z - b.center.z);
            float r = Mathf.Max(b.extents.x, b.extents.z);
            return Mathf.Clamp(r - d.magnitude, 0f, r);
        }

        /// <summary>You are hanging on to someone's toes right now.</summary>
        private bool HangingNow { get { foreach (var L in _life.Values) if (L.hanging) return true; return false; } }

        private static System.Reflection.FieldInfo _velF;
        /// <summary>Hanging on: no fall speed builds up meanwhile (or letting go would slam you down).</summary>
        // ---- shot out like a ball: our own arc (her thighs and the solid capsules can't catch you), then the game's fall
        private float _launchAt = -99f; private Vector3 _launchFrom, _launchV; private float _launchG;
        private const float LaunchTime = 1.1f;
        private void StartLaunch(PlayerDriver pl, Vector3 outDir)
        {
            float h = 1.8f;
            try { h = pl.controller.m_CharacterController.height * pl.transform.lossyScale.y; } catch { }
            _launchFrom = pl.transform.position; _launchAt = Time.time;
            try { pl.controller.m_CharacterController.enabled = false; } catch { }   // nothing can catch you on the way up
            _launchV = Vector3.up * (13f * h);   // straight up (out from between her thighs), high: ~7 of your heights
            _launchG = 12f * h;
            Log.LogInfo($"[Squeeze] launch: v={_launchV} (height {h:F2})");
        }

        private void UpdateLaunch()
        {
            float t = Time.time - _launchAt;
            if (t < 0f || t > LaunchTime) return;
            var pl = PlayerDriver.LocalPlayer; if (pl == null) { _launchAt = -99f; return; }
            if (_dropping || !InLobbyNow) { try { pl.controller.m_CharacterController.enabled = true; } catch { } _launchAt = -99f; return; }
            pl.transform.position = _launchFrom + _launchV * t + 0.5f * Vector3.down * _launchG * t * t;
            if (t + Time.deltaTime > LaunchTime)
            {   // let go: the game carries on with the speed you have now (you fall the rest of the way)
                try
                {
                    var c = pl.controller;
                    if (_velF == null) _velF = c.GetType().GetField("m_Velocity", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                    _velF?.SetValue(c, _launchV + Vector3.down * _launchG * t);
                }
                catch { }
                try { pl.controller.m_CharacterController.enabled = true; } catch { }
                _launchAt = -99f;
            }
            else ZeroFall(pl);
        }

        private static void ZeroFall(PlayerDriver pl)
        {
            try
            {
                var c = pl.controller;
                if (_velF == null) _velF = c.GetType().GetField("m_Velocity", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                if (_velF != null) _velF.SetValue(c, Vector3.zero);
            }
            catch { }
        }

        /// <summary>Standing on top of a limb segment: close above it (not beside it on the floor).</summary>
        private static bool StandsOn(Vector3 p, Vector3 a, Vector3 b, float len)
        {
            Vector3 ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            Vector3 c = a + ab * t, d = p - c;
            float h = d.y; d.y = 0f;
            return h > 0f && h < len * 0.3f && d.magnitude < len * 0.12f;
        }

        private static bool OnSegment(Vector3 p, Vector3 a, Vector3 b, float r)
        {
            Vector3 ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            return (a + ab * t - p).magnitude <= r;
        }

        private int _lifeSweep;
        /// <summary>A caress goal reached (head, face, foot, a trust step…): the chime of her hat vanishing, and she blushes hard for a moment.</summary>
        private void GoalReached(CharacterType ch, string what)
        {
            foreach (var g in Active.Keys) if (g != null && g.dialogue != null && g.dialogue.character == ch) { GoalReached(g, what); return; }
        }
        private void GoalReached(Giantess g, string what)
        {
            if (what == "Head" || what == "Face" || what == "ear") AmuletEarn(g, what);   // the Twins' crystal fills with her pleasure
            PlayGameSoundPitch(SoundType.EnchantmentFinalCall, 1f, 1.2f);
            if (g != null && _life.TryGetValue(g, out var L)) { L.goalBlushUntil = Time.time + 3f; }   // a flash of full blush for a moment – then back to how warm she really is (her warmth itself builds slowly)
            Log.LogInfo($"[Goal] {g?.dialogue?.character}: {what} done");
        }

        private static void ReleaseBlush(Giantess g, Life L)
        {
            try { if (g != null && L.blushSet != Expression.BlushType.None && g.expressionManager != null && g.expressionManager.overrideBlushType == L.blushSet) g.expressionManager.overrideBlushType = Expression.BlushType.None; } catch { }
        }

        private void ClearLife()
        {
            _growlDone = false;
            if (_life.Count == 0) return;
            foreach (var kv in _life) { ReleaseBlush(kv.Key, kv.Value); if (kv.Value.skirtOff && kv.Value.skirt != null) kv.Value.skirt.enabled = true; }
            _life.Clear();
        }
    }

}
