using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// You are tiny (her sneeze) and small Akipo is in love: she comes after you, takes you up on her palms without being asked, strolls about with you, kisses you, now and
    /// then hugs you to her chest, and does not put you down. When it wears off: the same awakening as in PokeRunner.LoveCarry.cs, and you get your own size back.
    /// Below that: growing back never leaves you stuck in the ground or in a wall.
    /// </summary>
    public partial class PokeRunner
    {
        private const float LpHugLen = 8.2f, LpHugOut = 6.8f, LpGap = 0.035f;   // seconds: the whole hug, when it loosens; from your eyes to her (hip heights)
        private bool _lpOn, _lpHeld, _lpShame, _lpWalked, _lpPressed; private float _lpTry, _lpNext, _lpWalkAt, _lpWalkEnd, _lpHugAt = -1f, _lpPull, _lpPullTo, _lpPickAt; private int _lpScene;

        /// <summary>0..1: how far your hands' place has gone from before her belly to her chest.</summary>
        private float LpHugK => HugK(_lpHugAt);
        private static float HugK(float from) { if (from < 0f) return 0f; float t = Time.time - from; return Mathf.SmoothStep(0f, 1f, t / 1.1f) * (1f - Mathf.SmoothStep(0f, 1f, (t - LpHugOut) / (LpHugLen - LpHugOut))); }

        private PlayerBuff YouBuffNow() { var pl = PlayerDriver.LocalPlayer; return _youSmall && pl != null && pl.buffManager != null ? pl.buffManager.GetBuff<PlayerBuff>(YouBuff) : null; }
        /// <summary>You stay tiny for at least this long from now.</summary>
        private void YouStay(float seconds) { var b = YouBuffNow(); if (b != null && b.elapsed > 1f && b.duration - b.elapsed > 1.1f) b.duration = Mathf.Max(b.duration, b.elapsed + seconds); }

        /// <summary>Update, from PotionTick (not at midnight).</summary>
        private void LpTick(Giantess g)
        {
            float now = Time.time; var pl = PlayerDriver.LocalPlayer; bool on = _youSmall && now < _poLove && (_szMul == 1f || Tall) && pl != null;
            if (_lpShame) { if (_tlRun == null) _lpShame = false; else YouStay(12f); }
            if (!_lpOn)
            {
                if (!on || _lpShame || pl.playerScale.GetModifiedValue >= 0.2f || YouLeft() < 3f) return;
                _lpOn = true; _lpHeld = _lpWalked = false; _lpHugAt = -1f; _lpTry = now + 1.5f; _lpScene = Random.Range(0, 2); _poLove = Mathf.Max(_poLove, now + 45f); _loRows = 0; Found("lovesmall");
                Log.LogInfo($"[Love] you tiny, she in love, for {_poLove - now:0} s");
            }
            if (!on)
            {
                bool held = _lpHeld && GpMini && _gpStep == Gp.Up; LpOff(); Log.LogInfo("[Love] it wears off (you tiny)");
                if (_youSmall && _tlRun == null && (held || TmFree())) { _lpShame = true; _tlRun = StartCoroutine(LvShame(g, held, held)); }
                else if (GpMini) _gpWantDown = true;
                return;
            }
            if (Tall) _szUntil = Mathf.Max(_szUntil, now + 30f);   // (she stays big till all of it is over)
            YouStay(30f); _tlKissNext = Mathf.Max(_tlKissNext, now + 6f); _tlCloseNext = Mathf.Max(_tlCloseNext, now + 6f);
            if (GpMini) { if (_gpStep == Gp.Up && _gpArm >= 1f) LpStroll(g, now); return; }
            if (now < _lpTry || _tlRun != null && !_tgIdle || !TmFree() || InputTaken || !PetYouFree(pl) || pl.stunned || pl.killed) return;
            if (GpCan(g)) { TmHalt(); GpStart(g); if (GpOn) { _lpHeld = true; _lpWalked = false; _lpNext = now + 8f; _loSayAt = Mathf.Max(_loSayAt, now + 16f); _lpWalkAt = now + 11f; } _lpTry = now + 1f; return; }
            _lpTry = now + 1f; _tmCome = true; _poBrisk = Mathf.Max(_poBrisk, now + 2f);   // after you
        }

        /// <summary>At once: she is herself again (or midnight comes).</summary>
        private void LpOff() { if (!_lpOn) return; _lpOn = false; _lpHugAt = -1f; LpStand(); }
        private void LpStand() { _tmGoal = null; _tmStop = -1f; _tmThrough = _tmArrived = false; }

        /// <summary>She walks about with you as she likes.</summary>
        private void LpStroll(Giantess g, float now)
        {
            Vector3 at = g.GetPosition();
            if (_tmGoal != null)
            {
                if (now > _lpWalkEnd || Flat(_tmGoal.Value - at).magnitude < 0.4f || HpBusy || _lpHugAt >= 0f) { LpStand(); _lpWalkAt = now + Random.Range(2f, 5f); }
                return;
            }
            if (now < _lpWalkAt || TmBusy || HpBusy || _lpHugAt >= 0f || _hpLift > 0f) return;
            float turn = Random.Range(-1f, 1f); turn *= Mathf.Abs(turn) * 180f; Vector3 p = at + Quaternion.Euler(0f, turn, 0f) * g.transform.forward * Random.Range(3f, 8f);
            p.y = TmFloor(p, at.y + 1.5f); if (!TmClear(g, at, p + Flat(p - at).normalized * 0.6f)) { _lpWalkAt = now + 0.1f; return; }
            _tmGoal = p; _tmFace = Flat(p - at).normalized; _tmStop = 0.15f; _tmThrough = false; _lpWalkEnd = now + 16f; _lpWalked = true;
        }

        /// <summary>From HandPlay, instead of her pokes: a kiss, or a hug. True: one is going on.</summary>
        private bool LpPlay(Giantess g, float now, bool talk)
        {
            if (_lpHugAt >= 0f) { LpHugTick(g, now - _lpHugAt, talk); return true; }
            if (_gpArm < 1f) return false;
            LoveSay();
            if (now < _lpNext) return false;
            if (_tmGoal != null) LpStand();
            if (TmBusy || _hpLift > 0f) return false;   // (she stops for it)
            _lpWalkAt = Mathf.Max(_lpWalkAt, now + LpHugLen + 2f);
            if (_lpScene++ % 2 == 0) { HpKiss(Random.Range(2, 4) + Mathf.Min(2, _loRows)); _lpNext = now + HpKissLen + PecksLen(_hpMore) + LoveGap(); if (_debug.Value) Log.LogInfo("[Love] a kiss (you tiny)"); }
            else { _lpNext = now + LpHugLen + LoveGap(); _lpHugAt = now; _lpPull = _lpPullTo = 0f; _lpPickAt = now + 0.6f; _lpPressed = false; PalmFace(ExpressionEnum.Smug, ExpressionEnum.MouthSmile, 2f); if (_debug.Value) Log.LogInfo("[Love] a hug (you tiny)"); }
            return true;
        }

        private void LpHugTick(Giantess g, float t, bool talk)
        {
            float u = HipUnit(g), dt = Time.deltaTime; var cam = Camera.main;
            if (_ggOk && _ggBoth)
            {   // to the middle of her hands
                int own = _gpLeft ? 0 : 5, other = 5 - own; Vector3 c = (_ggAt[own + 1] + _ggAt[own + 2] + _ggAt[other + 1] + _ggAt[other + 2]) * 0.25f;
                _gpWalk = Vector2.MoveTowards(_gpWalk, new Vector2(c.x, c.z), 0.2f * dt);
            }
            if (cam != null && t < LpHugOut && Time.time >= _lpPickAt)
            {   // how far is it still?
                _lpPickAt = Time.time + 0.1f; bool hit; MeshPick.Hit h; _tpPick = true;
                try { hit = MeshPick.Pick(g, new Ray(cam.transform.position, -PalmFwd(g)), out h); } finally { _tpPick = false; }
                if (hit && h.distance < 0.6f * u) _lpPullTo = Mathf.Clamp(_lpPull * LpHugK + h.distance / u - LpGap, 0f, 0.26f);
            }
            _lpPull = Mathf.Lerp(_lpPull, _lpPullTo, 1f - Mathf.Exp(-4f * dt));
            if (!_lpPressed && t > 1.5f)
            {
                _lpPressed = true; KissMarksWipe(); Sig("Press", 0.5f); PlayTouch(BoobKey, _boobSound.Value); try { g.sfxManager?.growthStartAudioSource?.PlayAudioOneshot(); } catch { }
                PalmFace(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, LpHugOut - 1.2f); _pmTiltTo = Random.value < 0.5f ? 8f : -8f; TinyHeartUp(g.animator.GetBoneTransform(HumanBodyBones.Head));
            }
            if (t > LpHugLen) { _lpHugAt = -1f; _pmTiltTo = 0f; _pmIdleAt = Time.time + 4f; }
        }

        /// <summary>LateUpdate, from PalmArms: her hands bring you to her chest, turned in towards each other.</summary>
        private Vector3 LpHugPose(Giantess g, Vector3 f, float reach, float u, ref float toe, ref float apart)
        {
            float k = _gpG == g && _gpStep == Gp.Up ? LpHugK : 0f; if (k <= 0f) return Vector3.zero;
            toe = Mathf.Lerp(toe, 62f, k); apart = Mathf.Lerp(apart, 0.165f * u, k);
            return (Vector3.up * 0.15f * reach - f * (_lpPull * u + 0.006f * u * Mathf.Sin(Time.time * 2.2f))) * k;
        }

        /// <summary>She has walked with you: down before her, where there is room.</summary>
        private Vector3 LpSpot(Giantess g)
        {
            Vector3 at = g.GetPosition();
            foreach (float a in new[] { 0f, 35f, -35f, 80f, -80f, 130f, -130f, 180f }) { Vector3 p = at + Quaternion.Euler(0f, a, 0f) * g.transform.forward * 0.75f * _szMul; p.y = TmFloor(p, at.y + 0.5f); if (TmClear(g, at, p)) return p + Vector3.up * 0.02f; }
            return at + g.transform.forward * 0.4f * _szMul + Vector3.up * 0.05f;
        }

        // ---------------------------------------------------------------- your own size again
        private float _yrLast; private int _yrMany; private float _yrTill, _yrSize = 1f, _yrFallAt; private Vector3 _yrWas; private bool _yrLooked;
        private static readonly Collider[] YrHits = new Collider[32]; private static readonly RaycastHit[] YrRays = new RaycastHit[32];

        /// <summary>Update. While you grow back and a little after: your bigger body is lifted out of the ground, and first moved to where there is room for it.</summary>
        private void YouRoomTick(PlayerDriver pl)
        {
            if (pl == null || pl.controller == null || !InLobbyNow) { _yrTill = 0f; return; }
            float s = pl.playerScale.GetModifiedValue, now = Time.time; bool grew = s > _yrSize + 1e-4f; if (s < _yrSize - 1e-4f) _yrLooked = false; _yrSize = s;
            if (grew) _yrTill = now + 4f;
            if (now > _yrTill || GpOn || TinyInArms || _hcOn || _bsOn || pl.footGrabbed || IsClimbing() || pl.controller.m_CharacterController == null || !pl.controller.m_CharacterController.enabled) { _yrFallAt = 0f; return; }
            Vector3 at = pl.transform.position;
            if (grew && !_yrLooked) { _yrLooked = true; YouRoom(pl, 1f, "growing back"); at = pl.transform.position; }
            if (grew) { float y = YouFloor(pl, at, s); if (y > at.y + 0.005f && y < at.y + 1.2f) { pl.Warp(new Vector3(at.x, y, at.z)); ZeroFall(pl); } _yrWas = pl.transform.position; _yrFallAt = 0f; return; }
            // you "fall" and yet stay where you are: caught in the ground
            if (pl.controller.m_Velocity.y > -6f || (at - _yrWas).magnitude > 0.02f) { _yrWas = at; _yrFallAt = now; return; }
            if (_yrFallAt <= 0f) _yrFallAt = now;
            if (now - _yrFallAt < 0.3f) return;
            _yrFallAt = now; _yrMany = now - _yrLast < 1.2f ? _yrMany + 1 : 1; _yrLast = now; Log.LogInfo($"[Stuck] caught while growing back: freed (no. {_yrMany}, speed {pl.controller.m_Velocity.y:0.0}, grounded {pl.controller.m_Grounded})");
            if (!YouRoom(pl, s, "caught") || _yrMany > 1) pl.Warp(pl.transform.position + Vector3.up * 0.15f * Mathf.Min(_yrMany, 5)); ZeroFall(pl);   // (room enough, and still caught: a little higher each time)
        }

        /// <summary>The lowest your feet can be here, at this size, without your round lower end in the slope.</summary>
        private static float YouFloor(PlayerDriver pl, Vector3 at, float s)
        {
            var cc = pl.controller.m_CharacterController; float r = cc.radius * s, low = (cc.center.y - Mathf.Max(cc.height * 0.5f, cc.radius)) * s, from = at.y + r + 1.5f, best = float.MinValue;
            int n = Physics.SphereCastNonAlloc(new Vector3(at.x, from, at.z), r, Vector3.down, YrRays, 4f, 1 << AttachToGroundBase.groundLayer, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (YrRays[i].distance > 0f) best = Mathf.Max(best, from - YrRays[i].distance - r);
            float floor = TmFloor(at, at.y + 0.3f); return Mathf.Max(best, floor) - low + cc.skinWidth * s + 0.01f;
        }

        private bool YouFits(PlayerDriver pl, Vector3 at, float s)
        {
            var cc = pl.controller.m_CharacterController; float r = cc.radius * s * 0.92f, h = Mathf.Max(cc.height * 0.5f * s - r, 0f); Vector3 mid = at + cc.center * s + Vector3.up * 0.04f * s;
            int n = Physics.OverlapCapsuleNonAlloc(mid - Vector3.up * h, mid + Vector3.up * h, r, YrHits, ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) { var c = YrHits[i]; if (c.name.StartsWith("HWC.", System.StringComparison.Ordinal) || c.GetComponentInParent<PlayerDriver>() != null || c.GetComponentInParent<Giantess>() != null) continue; return false; }
            return true;
        }

        /// <summary>Room for you at this size, here or as near as can be. False: none found.</summary>
        private bool YouRoom(PlayerDriver pl, float s, string why)
        {
            Vector3 at = pl.transform.position, p = at; p.y = Mathf.Max(at.y, YouFloor(pl, at, s));
            if (p.y < at.y + 1.2f && YouFits(pl, p, s)) { if (p.y > at.y + 0.005f) { pl.Warp(p); ZeroFall(pl); } return true; }
            foreach (bool any in new[] { false, true })   // (first only where no wall is between, then anywhere near)
            foreach (float far in any ? new[] { 0.4f, 0.8f, 1.3f } : new[] { 0.4f, 0.8f, 1.3f, 2f, 3f, 4.5f })
                for (int i = 0; i < 12; i++)
                {
                    p = at + Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward * far; p.y = YouFloor(pl, p, s); if (Mathf.Abs(p.y - at.y) > 1.5f || !YouFits(pl, p, s)) continue;
                    if (!any && Physics.Linecast(at + Vector3.up * 0.1f, p + Vector3.up * 0.5f, out var wall, ~(LayerMask.GetMask("Item", "ItemColliders") | 1 << AttachToGroundBase.groundLayer), QueryTriggerInteraction.Ignore) && wall.collider.GetComponentInParent<PlayerDriver>() == null && wall.collider.GetComponentInParent<Giantess>() == null) continue;   // (not through a house wall)
                    pl.Warp(p); ZeroFall(pl); TinyPassSoon(); Log.LogInfo($"[Potion] no room for you there ({why}): {far:0.0} m aside"); return true;
                }
            Log.LogInfo($"[Potion] no room for you found ({why})"); return false;
        }
    }
}
