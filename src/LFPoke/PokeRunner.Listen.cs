using UnityEngine;

namespace LFPoke
{
    // Free roam: look at her bare tummy and hold L – you press your ear to it and listen. You lean in against her
    // belly, the view turns sideways (your ear on her), and you hear her tummy at work the whole time.
    public partial class PokeRunner
    {
        private const float ListenHoldTime = 0f;   // (a fidget running: you lean in once it is over)
        private Giantess _listenG, _listenCand;
        private float _listenStart, _listenW, _listenNextGrowl;
        private Vector3 _listenPoint, _listenN, _listenFrom;
        private bool _listenSet; private Quaternion _listenBodyRot, _listenCamLocal;
        private AudioSource _listenLoop;

        private Giantess _listenHoverG; private MeshPick.Hit _listenHoverHit; private float _listenHoverAt = -99f;

        /// <summary>The hover pick: are you looking at her bare tummy, within reach (free roam)? Then L lets you listen.</summary>
        private void NoteListenHover(Giantess g, MeshPick.Hit h)
        {
            if (g == null || h.part != BodyPart.Tummy || !InLobbyNow) return;
            if (!Plugin_Active.Poses.TryGetValue(g, out Pose p) || p != Pose.Free) return;
            if (InHerLap(g) ? !LapBellyAt(g, h.point) : !BareTummy(h.renderer) || !IsTummy(g, h.point) || IsButtArea(g, h.point)) return;
            Vector3 d = h.point - PlayerDriver.GetPlayerPosition();
            if (new Vector2(d.x, d.z).magnitude > _reach.Value) return;
            _listenHoverG = g; _listenHoverHit = h; _listenHoverAt = Time.time;
        }

        private bool ListenHoverNow => _listenHoverG != null && ListenOpen(_listenHoverG) && Time.time - _listenHoverAt < 1.2f;   // only once her tummy has growled
        /// <summary>In Akipo's lap: after a few pokes / strokes on her belly; elsewhere once her tummy has growled.</summary>
        private bool ListenOpen(Giantess g) => g != _foursG && (InHerLap(g) ? _lapBellyTouches >= LapBellyAsks : _growlDone);   // (not on all fours: the camera is made for an upright belly)

        private bool _listenLap;   // in Akipo's lap: the camera itself keeps this close to her skin, and follows it
        private const float LapCheek = 0.02f, LapEarTurn = 75f;   // (not quite sideways: more of her belly in view)
        private float _lapEarD, _lapEarWant, _lapEarV, _lapEarAt, _lapEarLogAt;   // the camera's distance from _listenPoint, along _listenN

        /// <summary>In her lap: where her skin / gown is right beside your ear now (she breathes and sways). Measured just before
        /// the picture is drawn: earlier in the frame the cloth physics hasn't placed her gown yet.</summary>
        private void LapEarMeasure(Camera cam)
        {
            var g = _listenG;
            if (_listenLap && g != null && _listenOn && _listenW > 0.3f && Time.time >= _lapEarAt)
            {
                _lapEarAt = Time.time + 0.07f;
                Vector3 eye = cam.transform.position;
                for (int i = 0; i < 2; i++)   // (from a little further out; her holding hand in between: from nearer)
                {
                    var ray = new Ray(eye + _listenN * (i == 0 ? 0.12f : 0.02f), -_listenN);
                    // her skin, not the hem of her gown: that hangs out in front of her belly as she leans over you
                    MeshPick.Hit h; bool ok;
                    MeshPick.SkinOnly = true;
                    try { ok = MeshPick.Pick(g, ray, out h); } finally { MeshPick.SkinOnly = false; }
                    if (!ok || h.distance > 0.8f) ok = MeshPick.Pick(g, ray, out h);
                    if (!ok || h.part == BodyPart.Arm || h.distance > 1f) continue;
                    _lapEarWant = Vector3.Dot(h.point - _listenPoint, _listenN) + LapCheek;
                    if (_debug.Value && Time.time >= _lapEarLogAt) { _lapEarLogAt = Time.time + 2f; Log.LogInfo($"[Listen] ear: camera {Vector3.Dot(eye - h.point, _listenN):F3} from her skin ({h.renderer})"); }
                    break;
                }
            }
        }

        private void LapEar()
        {
            _lapEarD = Mathf.SmoothDamp(_lapEarD, _lapEarWant, ref _lapEarV, 0.15f);
        }

        private const float LookLeft = 10f, LookRight = 40f, LookUp = 75f, LookDown = 50f;   // (right = away from her)
        private float _lookYaw, _lookPitch;   // looking around with your ear on her: a little to the sides, more up and down
        private Camera _nearCam; private float _nearWas;

        /// <summary>The mouse while you listen (the game's own aiming is paused): the same speed as its own.</summary>
        private void ListenLook()
        {
            var pl = PlayerDriver.LocalPlayer;
            if (pl == null || !_listenOn || Time.timeScale <= 0f || Cursor.lockState != CursorLockMode.Locked) return;
            if (DialoguePromptManager.Instance != null && DialoguePromptManager.Instance.playing) return;
            float s = 1f; try { s = pl.sensitivityMultiplier * KiriInputManager.Instance.mouseSensitivity; } catch { }
            _lookPitch = Mathf.Clamp(_lookPitch - Input.GetAxisRaw("Mouse Y") * pl.verticalSensitivity * s, -LookUp, LookDown);
            // looking steeply up, the same turn moves the picture far less: the way out opens up with it (not the way into her)
            float right = LookRight / Mathf.Max(0.4f, Mathf.Cos(_lookPitch * Mathf.Deg2Rad));
            _lookYaw = Mathf.Clamp(_lookYaw + Input.GetAxisRaw("Mouse X") * pl.horizontalSensitivity * s, -LookLeft, right);
        }

        /// <summary>This close to her skin the camera must not cut into it: a nearer clip plane while you listen in her lap.</summary>
        private void ListenNear(bool on)
        {
            if (on && _nearCam == null)
            {
                _nearCam = Camera.main; if (_nearCam == null) return;
                _nearWas = _nearCam.nearClipPlane; _nearCam.nearClipPlane = Mathf.Min(_nearWas, 0.02f);
                Log.LogInfo($"[Listen] near clip {_nearWas:F3} -> {_nearCam.nearClipPlane:F3}");
            }
            else if (!on && !ReferenceEquals(_nearCam, null)) { if (_nearCam != null) _nearCam.nearClipPlane = _nearWas; _nearCam = null; }
        }

        private void StartListenCand()
        {
            var h = _listenHoverHit;
            _listenCand = _listenHoverG; _listenStart = Time.time; _listenPoint = h.point;
            _listenN = h.normal; _listenN.y = 0f; if (_listenN.sqrMagnitude < 1e-4f) _listenN = _listenHoverG.transform.forward; _listenN.Normalize();
            _listenLap = false; _lookYaw = _lookPitch = 0f;
            if (InHerLap(_listenHoverG)) LapListenRoom(_listenHoverG);
        }

        internal static bool ListenPromptOn, ListenPromptStop, ListenFreeze; private bool _listenOn;   // read by the prompt patch (the game's own prompt line)

        private void UpdateListen()
        {
            // L toggles: press to lean in, press again to let go
            bool lDown = Input.GetKeyDown(KeyCode.L) && _sleep != SleepPhase.Asleep;   // (asleep: it only wakes you, your ear stays on her)
            if (lDown && (_listenOn || _listenCand != null)) { _listenOn = false; _listenCand = null; lDown = false; Log.LogInfo("[Listen] off"); }
            if (_dropping || !InLobbyNow || (_listenG != null && !Active.ContainsKey(_listenG))) { _listenOn = false; _listenCand = null; }
            bool held = _listenOn || _listenCand != null;
            if (!held && lDown && _listenG == null && (_growlDone || _lapBellyTouches >= LapBellyAsks))
            {   // pressing L: aim right now (not just the slower hover pick)
                var cam = Camera.main;
                if (cam != null)
                {
                    Vector2 mp = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
                    Ray ray = ViewRay(cam, mp); Giantess bg = null; MeshPick.Hit bh = default; bh.distance = float.MaxValue;
                    foreach (var a in Active.Keys) if (a != null && MeshPick.Pick(a, ray, out var hh) && hh.distance < bh.distance) { bg = a; bh = hh; }
                    if (bg != null) NoteListenHover(bg, bh);
                    Log.LogInfo($"[Listen] L pressed: aim={bg?.dialogue?.character} part={bh.part} mesh={bh.renderer} ok={ListenHoverNow}");
                }
                if (ListenHoverNow) StartListenCand();
            }
            held = _listenOn || _listenCand != null;
            if (_listenCand != null && _listenG == null && Time.time - _listenStart >= ListenHoldTime && !Fidgeting(_listenCand))   // a fidget running: it finishes first
            {
                _listenG = _listenCand; _listenCand = null; _listenOn = true; _listenSet = false; _listenNextGrowl = Time.time + 0.8f;
                Found("listen"); Log.LogInfo($"[Listen] ear on {_listenG.dialogue?.character}'s tummy");
            }
            ListenPromptOn = (ListenHoverNow && _listenW <= 0f && _listenCand == null) || _listenOn;
            ListenPromptStop = _listenOn; ListenFreeze = _listenOn || _listenW > 0f || _nestW > 0f;
            bool on = _listenG != null && _listenOn;
            _listenW = Mathf.MoveTowards(_listenW, on ? 1f : 0f, Time.deltaTime * (on ? 1f / 0.7f : 1f / 0.6f));
            ListenArms(_listenW > 0f || _nestW > 0f || _bsW > 0f);
            ListenLook(); ListenNear(_listenG != null && _listenW > 0f && _listenLap || _hcOn && (_hcHugK > 0f || _hcKissK > 0f) || GpMini && _lpHugAt >= 0f);
            if (_listenLap && _listenG != null) LapEar();
            if (!on && _listenW <= 0f) { if (!_nestHeartOn && !_bHeartOn && !_nbOn) ListenHeartOff(); /* (the nest / the stuck-in-her-chest / the lying-on-her beat keeps its pace) */ _listenG = null; if (_listenLoop != null && _listenLoop.isPlaying) _listenLoop.Stop(); return; }
            var g = _listenG;
            if (g == null) return;

            // her tummy at work: the ambience underneath, all the time…
            EnsureStomachClip();
            if (_stomachClip != null)
            {
                if (_listenLoop == null)
                {
                    var go = new GameObject("LFPokeListen"); DontDestroyOnLoad(go);
                    _listenLoop = go.AddComponent<AudioSource>(); _listenLoop.playOnAwake = false; _listenLoop.loop = true; _listenLoop.spatialBlend = 0f; _listenLoop.panStereo = -1f; _listenLoop.dopplerLevel = 0f;   // your left ear only
                }
                if (!_listenLoop.isPlaying) { _listenLoop.clip = _stomachClip; _listenLoop.time = Random.Range(0f, Mathf.Max(0f, _stomachClip.length - 1f)); _listenLoop.Play(); }
                _listenLoop.transform.position = BellyPoint(g);
                _listenLoop.volume = Mathf.SmoothStep(0f, 1f, _listenW) * (1f - 0.5f * _sleepK);   // ear on her: full
            }
            // …and every few seconds a growl you feel too
            if (on && _listenW >= 1f && Time.time >= _listenNextGrowl && !Dreaming)
            {
                _listenNextGrowl = Time.time + Random.Range(2.5f, 5f);
                _growlG = g; _growlShakeAt = Time.time; _growlBig = Random.Range(0.6f, 0.9f);
                PlayGrowl(false);
            }
            if (on || _listenCand != null) { MarkBusy(g); HoldFidgets(g); }   // no idle animation while you listen
            ListenHeart(g, _listenW, -1f);
        }

        /// <summary>Called late (after the player moved): you stay pressed against her belly.</summary>
        private void ListenHold()
        {
            if (_listenG == null || _listenW <= 0f) return;
            var pl = PlayerDriver.LocalPlayer; if (pl == null) return;
            var cam = Camera.main;
            if (!_listenSet)
            {
                _listenFrom = pl.transform.position; _listenSet = true;
                _listenBodyRot = pl.transform.rotation; _listenCamLocal = cam != null ? cam.transform.localRotation : Quaternion.identity;
            }

            float r = 0.35f;
            try { r = pl.controller.m_CharacterController.radius * pl.transform.lossyScale.x * 0.6f; } catch { }   // cheek right against her (not into her)
            Vector3 at = _listenPoint + _listenN * r; at.y = _listenFrom.y + (InHerLap(_listenG) ? 0f : r * 0.6f);   // against her, a little up on your toes (in her lap her chest is right above you)
            if (_listenLap && cam != null) { float y = _listenFrom.y; at = _listenPoint + _listenN * (_lapEarD - Vector3.Dot(cam.transform.position - pl.transform.position, _listenN)); at.y = y; }   // the camera, not your middle
            float k = Mathf.SmoothStep(0f, 1f, _listenW);
            if (_listenOn || InHerLap(_listenG)) { pl.transform.position = Vector3.Lerp(_listenFrom, at, k); ZeroFall(pl); }
            else _listenFrom = pl.transform.position;   // letting go: you just step back from where you are (in her lap: back to where you stood, so you can go on stroking her)
        }

        /// <summary>The view while listening: turned 90° (your left ear to her).</summary>
        private bool ListenView(ref Quaternion rot)
        {
            if (_listenW <= 0f || _listenG == null) return false;
            float k = Mathf.SmoothStep(0f, 1f, _listenW);
            Vector3 toBelly = -_listenN;   // face her first, then turn your head so the left ear is on her
            Quaternion facing = Quaternion.LookRotation(toBelly, Vector3.up);
            Quaternion ear = facing * Quaternion.AngleAxis((_listenLap ? LapEarTurn : 90f) + _lookYaw, Vector3.up) * Quaternion.AngleAxis(_lookPitch, Vector3.right);
            rot = Quaternion.Slerp(rot, ear, k);
            return true;
        }

        // ---- her heartbeat through her tummy: the game's own heartbeat sound (lub, dub), muffled, in your left ear;
        // its pace by her mood
        private AudioClip _hbLub, _hbDub; private bool _hbLooked;
        private AudioSource _hbSrc; private AudioLowPassFilter _hbLp;
        private float _hbBpm, _hbT; private bool _hbDubNext;

        private void FindHeartClips()
        {
            if (_hbLooked) return;
            _hbLooked = true;
            AudioClip Of(AudioRandomizer ar)
            {
                if (ar == null) return null;
                if (ar.soundClip != null) return ar.soundClip;
                try { if (ar.soundType != SoundType.None && AudioManager.Instance != null) return AudioManager.Instance.GetRandomAudioClip(ar.soundType); } catch { }
                return ar.audioSource != null ? ar.audioSource.clip : null;
            }
            foreach (var em in Resources.FindObjectsOfTypeAll<GiantessExpressionManager>())
            {
                if (em == null) continue;
                _hbLub = Of(em.heartbeatAudioSource1); _hbDub = Of(em.heartbeatAudioSource2) ?? _hbLub;
                if (_hbLub != null) break;
            }
            if (_hbLub == null)
                foreach (var c in Resources.FindObjectsOfTypeAll<AudioClip>())
                    if (c != null && c.name.ToLowerInvariant().Contains("heart")) { _hbLub = _hbDub = c; break; }
            if (_hbLub != null) { _hbLub = Louder(_hbLub, 3f); _hbDub = _hbDub == null ? _hbLub : Louder(_hbDub, 3f); }
            Log.LogInfo(_hbLub != null ? $"[Listen] heartbeat clips: {_hbLub.name} / {_hbDub?.name}" : "[Listen] no heartbeat clip found: built-in thump");
            if (_hbLub == null) _hbLub = _hbDub = MakeThump();
        }

        private void ListenHeart(Giantess g, float weight, float pan, float bpmAdd = 0f, Transform from = null)
        {
            FindHeartClips();
            if (_hbSrc == null)
            {
                var go = new GameObject("LFPokeHeart"); DontDestroyOnLoad(go);
                _hbSrc = go.AddComponent<AudioSource>(); _hbSrc.playOnAwake = false; _hbSrc.spatialBlend = 0f; _hbSrc.dopplerLevel = 0f;
                _hbLp = go.AddComponent<AudioLowPassFilter>(); _hbLp.cutoffFrequency = 420f;   // through her: deep and dull
            }
            _hbSrc.panStereo = pan;   // tummy listen: your left ear on her
            if (from != null)
            {
                // between her breasts: it comes from inside her chest (3D, no fall-off over the short way)
                _hbSrc.transform.position = from.position;
                _hbSrc.spatialBlend = 1f; _hbSrc.rolloffMode = AudioRolloffMode.Linear; _hbSrc.minDistance = 500f; _hbSrc.maxDistance = 1000f; _hbSrc.spread = 60f;
            }
            else _hbSrc.spatialBlend = 0f;
            // her pace: calm ~62, warmer (blushing) faster, annoyed faster still – easing, no jump
            _moods.TryGetValue(g, out var m); _life.TryGetValue(g, out var L);
            int lvl = m != null ? LevelOf(m.annoyance) : 0;
            float want = 62f + 18f * Mathf.Clamp01(L != null ? L.warmth : 0f) + 9f * lvl + (lvl >= 4 ? 12f : 0f) + bpmAdd;
            _hbBpm = _hbBpm <= 0f ? want : Mathf.MoveTowards(_hbBpm, want, Time.deltaTime * 4f);
            float beat = 60f / _hbBpm;
            _hbT += Time.deltaTime;
            float vol = Mathf.SmoothStep(0f, 1f, weight) * (0.7f + 0.1f * lvl);
            if (!_hbDubNext && _hbT >= beat * 0.62f) { _hbT -= beat * 0.62f; _hbDubNext = true; _hbSrc.pitch = 0.9f; _hbSrc.PlayOneShot(_hbLub, vol); Sig("HeartLub", weight); }
            else if (_hbDubNext && _hbT >= beat * 0.38f) { _hbT -= beat * 0.38f; _hbDubNext = false; _hbSrc.pitch = 0.95f; if (_hbDub != _hbLub) _hbSrc.PlayOneShot(_hbDub, vol * 0.8f); Sig("HeartDub", weight); }
        }

        // your own arms: hidden while you listen (the turned view would see them floating)
        private SkinnedMeshRenderer _lArms; private bool _lArmsHid;
        private void ListenArms(bool hide)
        {
            if (hide == _lArmsHid) return;
            var pa = PlayerDriver.LocalPlayer != null ? PlayerDriver.LocalPlayer.animator : null;
            if (hide) { _lArms = pa != null ? pa.armsMeshRenderer : null; if (_lArms != null) _lArms.enabled = false; }
            else if (_lArms != null) _lArms.enabled = true;
            _lArmsHid = hide;
        }

        private void ListenHeartOff() { _hbBpm = 0f; _hbT = 0f; _hbDubNext = false; }

        /// <summary>A built-in heartbeat thump (no clip found): a short, low, dull knock.</summary>
        private static AudioClip MakeThump()
        {
            const int rate = 44100; int n = (int)(rate * 0.18f); var d = new float[n]; double ph = 0;
            for (int i = 0; i < n; i++) { float t = (float)i / rate; float f = 55f - 20f * (t / 0.18f); ph += 2 * System.Math.PI * f / rate; d[i] = (float)System.Math.Sin(ph) * Mathf.Exp(-t * 22f) * Mathf.Clamp01(t / 0.004f) * 0.9f; }
            var c = AudioClip.Create("LFPokeThump", n, 1, rate, false); c.SetData(d, 0); return c;
        }

        private void EnsureStomachClip()
        {
            if (_stomachLooked) return;
            _stomachLooked = true;
            foreach (var c in Resources.FindObjectsOfTypeAll<AudioClip>())
                if (c != null && c.name.Equals("stomach_ambience", System.StringComparison.OrdinalIgnoreCase)) { _stomachClip = c; break; }
            Log.LogInfo(_stomachClip != null ? $"[Growl] using the game's stomach_ambience ({_stomachClip.length:F1} s)" : "[Growl] stomach_ambience not loaded: built-in rumble");
            if (_stomachClip != null) { _stomachOut = Louder(_stomachClip, 8f); _stomachClip = Louder(_stomachClip, 4f); }   // out there: twice as loud as at your ear
        }
    }
}
