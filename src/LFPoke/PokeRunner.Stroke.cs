using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Networking;

namespace LFPoke
{
    public partial class PokeRunner
    {
        // ---------------------------------------------------------------- headpat by stroking (hold + move left/right)

        private Giantess _strokeG, _tiltG;
        private float _strokePos, _strokeTurnPos, _strokeDir, _lastStrokePat, _tilt;
        private Vector3 _strokeMouse;

        private bool _strokeFace, _strokeMoved;
        private BodyPart _tapKind = BodyPart.Face;
        private Vector3 _tapPoint;
        private float _strokeTurnTime, _faceSideNow, _chinNow, _faceSideLatch, _earW;
        private bool _onEar, _faceMouseOn;
        private float _earUntil, _faceOffer = 1f;
        private float _faceSpeed, _faceVert, _faceChinDir;
        private Vector2 _faceMousePrev;

        /// <summary>How low your hand is on her face: 0 at the eyes or above, 1 at the chin and below.</summary>
        private static float HandLowOnFace(Giantess g, Camera cam, Transform head)
        {
            Vector2 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
            var le = g.animator.GetBoneTransform(HumanBodyBones.LeftEye);
            var re = g.animator.GetBoneTransform(HumanBodyBones.RightEye);
            if (le == null || re == null) return 0f;
            Vector3 a = cam.WorldToScreenPoint(le.position), b = cam.WorldToScreenPoint(re.position);
            float eyeY = (a.y + b.y) * 0.5f;
            float eyeDist = Mathf.Max(2f, Vector2.Distance(a, b));
            // Chin ~1.6, upper neck ~2.4 eye-distances below the eyes: full lift under the chin, toward the neck.
            return Mathf.Clamp01(((eyeY - mouse.y) / eyeDist - 1.0f) / 1.4f);
        }
        private int _gentleRun;

        /// <summary>Your hand's position across her face, as you see it: -1 left edge, 0 centre, +1 right edge.</summary>
        private static float HandSideOnFace(Giantess g, Camera cam, Transform head)
        {
            Vector2 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
            Vector3 c = cam.WorldToScreenPoint(head.position);
            var le = g.animator.GetBoneTransform(HumanBodyBones.LeftEye);
            var re = g.animator.GetBoneTransform(HumanBodyBones.RightEye);
            float half;
            if (le != null && re != null) half = Mathf.Abs(cam.WorldToScreenPoint(le.position).x - cam.WorldToScreenPoint(re.position).x) * 0.7f;
            else half = Mathf.Abs(cam.WorldToScreenPoint(head.position + cam.transform.right * g.scale * 3f).x - c.x);
            if (half < 2f) return 0f;
            return Mathf.Clamp((mouse.x - c.x) / half, -1f, 1f);
        }

        /// <summary>A surprisingly sensual caress: wide eyes (while she isn't annoyed).</summary>
        private void Surprised(Giantess g)
        {
            if (g == null || !_moods.TryGetValue(g, out var m) || LevelOf(m.annoyance) >= 3) return;
            try
            {
                g.expressionManager.eyeOverride.SetEvent("shock eyes");
                g.expressionManager.mouthOverride.SetEvent("shy mouth");
                m.showing = true;
                m.clearAt = Time.time + _reactionSeconds.Value;
                StartCoroutine(SurpriseThenEnjoy(g, m));
            }
            catch { }
        }

        /// <summary>The surprise is only a moment: then her eyes close and she enjoys it.</summary>
        private System.Collections.IEnumerator SurpriseThenEnjoy(Giantess g, Mood m)
        {
            yield return new WaitForSeconds(0.6f);
            if (g == null || LevelOf(m.annoyance) >= 3) yield break;
            try { g.expressionManager.eyeOverride.SetEvent("happy eyes"); g.expressionManager.mouthOverride.SetEvent("shy mouth"); m.showing = true; m.clearAt = Time.time + _reactionSeconds.Value; } catch { }
        }

        /// <summary>A slow, gentle stroke: she blushes (while she isn't annoyed).</summary>
        private void Blush(Giantess g)
        {
            if (g == null || !_moods.TryGetValue(g, out var m) || LevelOf(m.annoyance) >= 3) return;
            try
            {
                // with some goodwill from your earlier caresses she simply enjoys it; without it she's just embarrassed
                g.expressionManager.eyeOverride.SetEvent(_faceLiked ? "happy eyes" : "embarrased eyes");
                g.expressionManager.mouthOverride.SetEvent("shy mouth");
                m.showing = true;
                m.clearAt = Time.time + _reactionSeconds.Value * 1.5f;
                if (_debug.Value) Log.LogInfo($"[Stroke] {g.dialogue?.character}: gentle stroke -> enjoying");
            }
            catch { }
        }
        private float _strokeStart;

        private bool _strokeFoot, _footLeft, _footGrounded;
        private float _curl, _squirm;
        private Giantess _footG;   // whose foot is curled (kept until it has relaxed)
        private bool _footEnjoy, _footNoAnim;
        private float _footDir = 1f;   // +1 tickled (toes curl, foot pulls away), -1 enjoying (toes stretch, foot leans in)

        /// <summary>A gentle sole caress: she calms down and smiles; a few in a row make her shy.</summary>
        /// <summary>
        /// Stroking her tummy, back or arms: calms her like a headpat (half as much). Her butt: a no-go, she gets annoyed.
        /// </summary>
        /// <summary>Behind her and below her waist: her butt (where the rig weights it to the spine, the pick calls it tummy).</summary>
        private static bool IsButtArea(Giantess g, Vector3 p)
        {
            try
            {
                var a = g?.animator; var hips = a?.GetBoneTransform(HumanBodyBones.Hips); var spine = a?.GetBoneTransform(HumanBodyBones.Spine);
                if (hips == null) return false;
                Vector3 up = g.transform.up, fwd = g.transform.forward;
                float waist = spine != null ? Vector3.Dot(spine.position - hips.position, up) : 0f;
                return Vector3.Dot(p - hips.position, fwd) < 0f && Vector3.Dot(p - hips.position, up) < waist * 0.6f;
            }
            catch { return false; }
        }

        private float _bodyHeartsAt, _strokeTickleAt;

        // After her tummy growls: a line about being hungry (the game's own voiced lines).
        private static readonly Dictionary<CharacterType, (string key, DialogueExpression e)[]> GrowlLines = new Dictionary<CharacterType, (string, DialogueExpression)[]>
        {
            { CharacterType.Akipo, new[] { ("AKIPO_DIALOGUE_EVENT_LAP_RAMBLE_59", DialogueExpression.Embarrased), ("AKIPO_DIALOGUE_TITLE_RANDOM_19_2", DialogueExpression.Embarrased) } },
            { CharacterType.BlueTwin, new[] { ("BLUETWIN_DIALOGUE_CRUCIBLE_START_7", DialogueExpression.Embarrased) } },
        };

        private System.Collections.IEnumerator GrowlLine(Giantess g)
        {
            yield return new WaitForSeconds(1.2f);
            if (g == null || g.dialogue == null) yield break;
            if (g.dialogue.character == CharacterType.RedTwin)
            {   // Red has no line of her own for it: her sister heard it
                yield return WaitTalkFree();
                Log.LogInfo($"[Growl] line: Blue (busy={DialogueManager.Instance?.IsInProgress}, talk={_talk.Value})");
                SayIdle(CharacterType.BlueTwin, new[] { ("BLUETWIN_DIALOGUE_CRUCIBLE_START_7", DialogueExpression.Smug) });
                yield break;
            }
            if (!GrowlLines.TryGetValue(g.dialogue.character, out var lines)) yield break;
            yield return WaitTalkFree();
            SayIdle(g.dialogue.character, lines);
        }

        /// <summary>Waits (up to 5 s) until nothing is being said, so the line isn't dropped.</summary>
        private System.Collections.IEnumerator WaitTalkFree()
        {
            float until = Time.time + 5f;
            while (Time.time < until && DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress) yield return null;
        }

        /// <summary>The front of her belly: in front of her, between her hips and chest (not her back or arms).</summary>
        private static bool IsTummy(Giantess g, Vector3 p)
        {
            try
            {
                var a = g.animator; var hips = a.GetBoneTransform(HumanBodyBones.Hips); var chest = a.GetBoneTransform(HumanBodyBones.Chest) ?? a.GetBoneTransform(HumanBodyBones.Spine);
                if (hips == null || chest == null) return false;
                Vector3 up = (chest.position - hips.position); float h = Vector3.Dot(p - hips.position, up.normalized);
                return BellySide(g, hips, up, p) && h > -0.1f * up.magnitude && h < up.magnitude * 1.05f;
            }
            catch { return false; }
        }

        /// <summary>On the side her belly is on, whichever way her body lies (on all fours it faces the ground, and her back is up).</summary>
        private static bool BellySide(Giantess g, Transform hips, Vector3 spine, Vector3 p) => Vector3.Dot(p - hips.position, Vector3.Cross(g.transform.right, spine)) > 0f;

        private void BodyEnjoy(Giantess g, bool butt, bool chest = false)
        {
            if (g == null) return;
            if (BdTickled(g)) { BdLaugh(g); return; }
            // Her butt is off limits: stroking it annoys her like a poke would.
            if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
            var pp = Personality.For(g.dialogue != null ? g.dialogue.character : CharacterType.None, m.affection);
            // Her chest and butt: the usual poke reaction (each character's own patience: Red flirty for a while, Blue not at all).
            if (butt) { Poke(g, true, butt: true, quiet: true); return; }
            if (chest) { Poke(g, true, quiet: true); return; }
            NoteFoursHand(g);
            // a stroke on her bare tummy: now and then it tickles – she sucks it in
            if (Time.time >= _strokeTickleAt && StrokingTummy(g))
            {
                if (_strokeTickleAt > 0f && UnityEngine.Random.value < 0.25f) { TuckTummy(g); try { g.expressionManager.eyeOverride.SetEvent("happy eyes"); g.expressionManager.mouthOverride.SetEvent("laugh mouth"); m.showing = true; m.clearAt = Time.time + 1.5f; } catch { } }
                _strokeTickleAt = Time.time + 3f;
            }
            bool lapBelly = InHerLap(g) && (_handsG == g ? _handsPart == BodyPart.Tummy && LapBellyAt(g, _handsPartPoint) : LapBellyAt(g, _lifeTouchPoint));
            if (lapBelly) { NoteLapBelly(g); _lapStrokes++; _lapStrokeAt = Time.time; }
            // her tummy growls: at a random moment while you stroke it – only once (per lobby visit)
            // her tummy growls while you stroke it: the first time a big one (and she remarks on it, once), then smaller ones now and then
            if (_debug.Value && Time.time >= _growlAt)
            {
                Vector3 gp = _handsG == g ? _handsPartPoint : _lifeTouchPoint;
                Log.LogInfo($"[Growl] check {g.dialogue?.character}: tummy={IsTummy(g, gp)} mesh='{_handsMesh}' bare={BareTummy(_handsMesh)} hands={_handsG == g} done={_growlDone} next in {Mathf.Max(0f, _growlNext - Time.time):0.0}s");
            }
            if (_growlOn.Value && Time.time >= _growlAt && (lapBelly || IsTummy(g, _handsG == g ? _handsPartPoint : _lifeTouchPoint)) && (_handsG != g || lapBelly || BareTummy(_handsMesh) || (_handsMesh ?? "").ToLowerInvariant().Contains("skirt")))   // (the other skirt sits higher: its waistband counts as her tummy too)
            {
                _growlAt = Time.time + 3f;
                if (UnityEngine.Random.value < (_growlDone ? 0.35f : lapBelly ? 0.4f : 0.15f) && Time.time >= _growlNext)
                {
                    bool big = !_growlDone;
                    _growlNext = Time.time + (big ? 8f : 5f);
                    _growlG = g; PlayGrowl(big);
                    _growlShakeAt = Time.time; _growlBig = big ? 1f : UnityEngine.Random.Range(0.65f, 0.85f);
                    if (big) StartCoroutine(GrowlLine(g));
                    _growlDone = true;
                    Log.LogInfo($"[Growl] {g.dialogue?.character} {(big ? "big" : "small")}");
                }
            }
            // Arms / tummy / back: like touching her elsewhere – who can't stand tickling (Blue) can't stand this either.
            if (pp.tickleAnnoyedAt <= LevelOf(m.annoyance)) { Tickle(g, foot: false); return; }
            _sootheCh = g.dialogue != null ? g.dialogue.character : CharacterType.None; Soothe(m, pp.patCalm * (_patCalm.Value / 3f) * SoothePace * 0.5f, Spot.Tummy);
            int lvl = LevelOf(m.annoyance);
            try
            {
                var (eye, mouth) = lvl >= 3 ? ("shy eyes", "shy mouth") : butt ? ("embarrased eyes", "embarrased mouth") : ("happy eyes", "happy mouth");
                g.expressionManager.eyeOverride.SetEvent(eye);
                g.expressionManager.mouthOverride.SetEvent(mouth);
                m.showing = true; m.clearAt = Time.time + _reactionSeconds.Value * 1.5f;
            }
            catch { }
            if (Time.time >= _bodyHeartsAt) { _bodyHeartsAt = Time.time + 4f; HeartsAtHand(g, HumanBodyBones.Spine); }   // now and then, not on every stroke
            PlayTouch(PatKey, _patSound.Value);
            if (_debug.Value) Log.LogInfo($"[Stroke] body ({(butt ? "butt" : "tummy/back/arm")}) annoyance={m.annoyance:F1}");
        }

        private void FootEnjoy(Giantess g)
        {
            if (BdTickled(g)) { BdLaugh(g); return; }
            if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
            var pp = Personality.For(g.dialogue != null ? g.dialogue.character : CharacterType.None);
            _sootheCh = g.dialogue != null ? g.dialogue.character : CharacterType.None; Soothe(m, pp.patCalm * (_patCalm.Value / 3f) * SoothePace * 0.5f, _strokeLeg ? Spot.Leg : Spot.Foot);
            if (LevelOf(m.annoyance) >= 3) return;
            NoteFootStroke(g);
            FootEnjoyNote(g);   // pleasant: her foot shows it (Life)
            try
            {
                // slow and pleasant for a while: eyes closed, enjoying it; otherwise relaxed, half-closed eyes and a soft smile
                bool bliss = _gentleRun >= 2;
                g.expressionManager.eyeOverride.SetEvent(bliss ? "happy eyes" : FootRelaxEyes);
                g.expressionManager.mouthOverride.SetEvent(bliss ? "shy mouth" : "smile mouth");
                m.showing = true;
                m.clearAt = Time.time + _reactionSeconds.Value * 1.5f;
            }
            catch { }
            PlayTouch(FootKey, _footSound.Value);
            // Red enjoys a good foot rub out loud now and then (not just a smile)
            if (g.dialogue != null && g.dialogue.character == CharacterType.RedTwin && Time.time >= _footTalkAt)
            {
                _footTalkAt = Time.time + 25f;
                var ls = Lines.For(CharacterType.RedTwin);
                if (ls?.HeadpatHappy != null) Say(g, ls.HeadpatHappy, false);
            }
        }
        private float _footTalkAt;
        // Debug (F7): cycle the eye expressions on the character you hold / are closest to – to find a look by name
        private static readonly string[] EyeNames = { "happy eyes", "smug eyes", "shy eyes", "neutral tilt eyes", "embarrased eyes", "serious eyes", "sad eyes", "hurt eyes", "frown eyes", "laugh eyes", "shock eyes", "vore eyes", "cry eyes", "angry eyes", "mad eyes", "screaming eyes" };
        private int _eyeTry = -1; private float _eyeTryAt = -99f;
        private void EyeTryKey()
        {
            if (!_debug.Value || !Input.GetKeyDown(KeyCode.F7)) return;
            Giantess g = null; float best = float.MaxValue; var pl = PlayerDriver.LocalPlayer;
            foreach (var a in Active.Keys) { if (a == null) continue; float d = pl != null ? (a.transform.position - pl.transform.position).sqrMagnitude : 0f; if (HeldBy(a)) d = -1f; if (d < best) { best = d; g = a; } }
            if (g == null) return;
            _eyeTry = (_eyeTry + 1) % EyeNames.Length; _eyeTryAt = Time.time;
            try { g.expressionManager.eyeOverride.SetEvent(EyeNames[_eyeTry]); if (_moods.TryGetValue(g, out var m)) { m.showing = true; m.clearAt = Time.time + 6f; } } catch { }
            Log.LogInfo($"[Eyes] {g.dialogue?.character}: {EyeNames[_eyeTry]}");
        }
        internal string EyeTryLabel => Time.time - _eyeTryAt < 6f && _eyeTry >= 0 ? EyeNames[_eyeTry] : null;
        private const string FootRelaxEyes = "smug eyes";   // the relaxed, half-lidded look

        // ---- little hearts at your hand while you stroke (the game's affection heart icon)
        private ParticleSystem _hearts;
        private bool _heartsTried;

        private ParticleSystem Hearts()
        {
            if (_hearts != null) return _hearts;
            if (_heartsTried) return null;
            _heartsTried = true;
            try
            {
                Texture tex = Resources.FindObjectsOfTypeAll<Texture2D>().FirstOrDefault(t => t != null && t.name == "Affection_Heart")
                              ?? (Texture)Resources.FindObjectsOfTypeAll<Sprite>().FirstOrDefault(sp => sp != null && sp.name == "Affection_Heart")?.texture;
                if (tex == null) { Log.LogInfo("[Hearts] no Affection_Heart texture loaded"); _heartsTried = false; return null; }
                // A shader that is surely in the build: the one of one of the game's own particle systems.
                // A shader that draws the icon with its transparency (UI/Default is always in the build).
                Shader sh = Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default")
                            ?? Resources.FindObjectsOfTypeAll<Shader>().FirstOrDefault(x => x != null && (x.name == "UI/Default" || x.name == "Sprites/Default"));
                if (sh == null) { Log.LogInfo("[Hearts] no particle shader"); return null; }
                var go = new GameObject("LFPokeHearts");
                DontDestroyOnLoad(go);
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.loop = false; main.playOnAwake = false;
                main.startLifetime = 3f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 64;
                main.gravityModifier = 0f;
                var em = ps.emission; em.enabled = false;
                var shape = ps.shape; shape.enabled = false;
                var col = ps.colorOverLifetime; col.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                             new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(1f, 0.45f), new GradientAlphaKey(0f, 1f) });
                col.color = grad;
                var size = ps.sizeOverLifetime; size.enabled = true;
                // Start small and swell to four times the size as they float up.
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.25f), new Keyframe(1f, 1f)));
                var r = go.GetComponent<ParticleSystemRenderer>();
                var mat = new Material(sh) { mainTexture = tex };
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
                r.material = mat;
                r.renderMode = ParticleSystemRenderMode.Billboard;
                _hearts = ps;
                Log.LogInfo($"[Hearts] ready (texture {tex.name}, shader {sh.name})");
            }
            catch (Exception e) { Log.LogWarning("[Hearts] " + e.Message); }
            return _hearts;
        }

        /// <summary>One or two hearts pop up where your hand is (in front of her, at her distance) and float up.</summary>
        private void HeartsAtHand(Giantess g, HumanBodyBones near = HumanBodyBones.Head)
        {
            if (!_heartsOn.Value || g == null) return;
            var ps = Hearts(); var cam = Camera.main;
            if (ps == null || cam == null) return;
            try
            {
                var head = (g.animator != null ? g.animator.GetBoneTransform(near) : null) ?? g.transform;
                Vector2 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
                // On her surface under your hand (or at her distance if you miss), then a little toward you.
                Ray ray = ViewRay(cam, mouse);
                float dist = MeshPick.Pick(g, ray, out var hp) ? hp.distance : Vector3.Distance(cam.transform.position, head.position) * 0.7f;
                dist *= 0.85f;
                Vector3 at = ray.GetPoint(dist);
                float sz = dist * 0.1f;   // final size; they start at a quarter of it
                int n = 3;
                for (int i = 0; i < n; i++)
                {
                    var ep = new ParticleSystem.EmitParams
                    {
                        position = at + (cam.transform.right * UnityEngine.Random.Range(-1f, 1f) + cam.transform.up * UnityEngine.Random.Range(-0.5f, 0.5f)) * sz * 0.4f,
                        velocity = (cam.transform.up * UnityEngine.Random.Range(0.8f, 1.3f) + cam.transform.right * UnityEngine.Random.Range(-0.4f, 0.4f)) * sz * 1.1f,
                        startSize = sz * UnityEngine.Random.Range(0.8f, 1.2f),
                        startLifetime = UnityEngine.Random.Range(2.2f, 3f),   // at most 3 s
                        startColor = new Color(1f, 0.45f, 0.72f, 1f),   // pink
                    };
                    ps.Emit(ep, 1);
                }
            }
            catch { }
        }

        private bool _onTarget = true;
        private float _nextOnCheck, _offSince = -1f;

        /// <summary>Is your hand (mouse / screen centre) still on the part you are stroking?</summary>
        private MeshPick.Hit _faceRubHit; private bool _faceRubOk;

        private bool HandOnStrokedPart()
        {
            try
            {
                var g = _strokeG; var cam = Camera.main;
                if (g == null || cam == null) return true;
                Vector2 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
                if (!MeshPick.Pick(g, ViewRay(cam, mouse), out var h)) return false;
                NoteTouch(g, h);
                NoteLifeTouch(h.point);
                string rn = (h.renderer ?? "").ToLowerInvariant();
                bool ear = _strokeFace && ((rn.Contains("ear") && !rn.Contains("earing") && !rn.Contains("earring")) || ((rn.Contains("hair") || IsAkipo(g)) && NearEar(g, h.point)));   // Akipo: any of her head near the ear   // hair over her ear counts too
                if (ear) _earUntil = Time.time + 0.9f;
                _onEar = _strokeFace && (ear || Time.time < _earUntil);   // slipping off onto her hair for a moment: no jerk back
                if (_strokeFoot && !_strokeLeg && h.part == BodyPart.Foot) NoteFootHit(h.point, h.normal, h.bone);
                if (_strokeFoot && !_strokeLeg && h.part == BodyPart.Foot && ((WearsShoes(g) && !OpenTopped(g)) || IsFootwear(g, h.renderer))) return false;   // her shoes (back on): not through them
                if (_strokeFoot) return _strokeLeg ? h.part == BodyPart.Leg : h.part == BodyPart.Foot;
                if (_strokeFace)
                {
                    if (h.part == BodyPart.Face && BareSkin(g, h)) { _faceRubHit = h; _faceRubOk = true; }
                    // (Head too: as she turns her cheek to you, your hand reaches the side of her head – ear, hair – and goes on)
                    if (h.part == BodyPart.Face || h.part == BodyPart.Mouth || h.part == BodyPart.Eye || h.part == BodyPart.Glasses || h.part == BodyPart.Head) return true;
                    string b = (h.bone ?? "").ToLowerInvariant();
                    return b.Contains("neck") || b.Contains("head");   // under the chin
                }
                return h.part == BodyPart.Head && !HatBlocks(g, h);   // a hat in the way: no pat through it
            }
            catch { return true; }
        }

        private readonly Dictionary<Giantess, Renderer[]> _ears = new Dictionary<Giantess, Renderer[]>();

        /// <summary>Is this point (on her hair) right over one of her ears?</summary>
        private bool NearEar(Giantess g, Vector3 p)
        {
            if (!_ears.TryGetValue(g, out var ears) || ears.Any(e => e == null))
                _ears[g] = ears = g.GetComponentsInChildren<Renderer>(true).Where(r => r.name.ToLowerInvariant().Contains("ear") && !r.name.ToLowerInvariant().Contains("earring")).ToArray();
            foreach (var e in ears)
            {
                if (e == null || !e.enabled) continue;
                var b = e.bounds;
                // one mesh may hold both ears (a wide box: look around each end) or just one (around its centre)
                float half = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(g.transform.right.x), Mathf.Abs(g.transform.right.y), Mathf.Abs(g.transform.right.z))));
                bool both = half > b.extents.magnitude * 0.6f;
                foreach (float sx in both ? new[] { -0.8f, 0.8f } : new[] { 0f })
                {
                    var c = b.center + g.transform.right * (half * sx);
                    float r = both ? half * 0.45f : b.extents.magnitude * 1.6f;
                    if ((p - c).sqrMagnitude < r * r) return true;
                }
            }
            // Akipo: her ears hide under her hair – a generous spot at each side of her head, beside and behind her eyes
            if (IsAkipo(g))
            {
                var eyes = MeshPick.Eyes(g);
                if (eyes != null && eyes.Length >= 2 && eyes[0] != null && eyes[1] != null)
                {
                    Vector3 mid = (eyes[0].transform.position + eyes[1].transform.position) * 0.5f;
                    float ed = Vector3.Distance(eyes[0].transform.position, eyes[1].transform.position);
                    Vector3 right = g.transform.right, fwd = g.transform.forward;
                    var head = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null;
                    if (head != null) { right = (eyes[1].transform.position - eyes[0].transform.position).normalized; if (Vector3.Dot(right, g.transform.right) < 0f) right = -right; fwd = Vector3.Cross(right, head.up).normalized; if (Vector3.Dot(fwd, g.transform.forward) < 0f) fwd = -fwd; }
                    foreach (float sx in new[] { -1f, 1f })
                    {
                        Vector3 c = mid + right * (sx * ed * 1.5f) - fwd * ed * 0.9f - Vector3.up * ed * 0.2f;
                        float r = ed * 1.1f;
                        if ((p - c).sqrMagnitude < r * r) return true;
                    }
                }
            }
            return false;
        }

        private Giantess _graceG;
        private float _graceUntil;
        private bool _graceFace, _graceFoot;
        private bool InGrace(Giantess g) => g != null && _graceG == g && Time.time < _graceUntil;

        private bool _strokeLeg;
        private bool _mouthOpen;
        private Giantess _mouthG;   // the "foot" stroke is on her shin/thigh

        /// <summary>A poke on her leg; on her thigh while you climb her it fills her growth bar.</summary>
        private void LegPoke(Giantess g)
        {
            MarkBusy(g); if (!NiAsleep(g)) WakeUp(g);
            Poke(g, false, leg: true);   // (only gentle strokes on her thigh make her grow)
        }

        private Vector3 _strokeHitPoint;

        private void StartStroke(Giantess g, bool face = false, Vector3 hitPoint = default, Camera cam = null, bool foot = false, bool footLeft = false, bool footFree = true)
        {
            if (foot) { if (_footG != g || _footLeft != footLeft) { _curl = 0f; _footDir = 1f; } _footG = g; _footLeft = footLeft; _footGrounded = footFree; _footEnjoy = false; }
            _strokeFoot = foot; _strokeLeg = false;
            if (hitPoint != Vector3.zero) _strokeHitPoint = hitPoint;
            _strokeFace = face; _strokeMoved = false; _strokeStart = Time.time; _gentleRun = 0; _onTarget = true; _offSince = -1f; _nextOnCheck = Time.time + 0.15f;
            if (face && cam != null)
            {
                var hd = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null;
                if (hd != null) { _faceSideNow = HandSideOnFace(g, cam, hd); _faceSideLatch = Mathf.Abs(_faceSideNow) > 0.3f ? Mathf.Sign(_faceSideNow) : 0f; }
            }
            if (_tiltG != g || _lean <= 0.01f) _sideSign = UnityEngine.Random.value < 0.5f ? -1f : 1f;   // a side per cuddle
            CheerUp(g);
            _strokeHug = false;
            bool resume = InGrace(g) && _graceFace == face && _graceFoot == foot;
            _graceG = null;
            _strokeG = g; _tiltG = g; _strokeFaceMotion = face; _strokeTurnTime = Time.time;
            if (!resume) { _leanBoost = 0f; _gentleSince = -1f; } else _strokeMoved = true;   // resumed: she is still leaning in / dozing
            _strokePos = 0f; _strokeTurnPos = 0f; _strokeDir = 0f;
            _strokeMouse = Input.mousePosition;
        }

        /// <summary>While you hold the mouse on her head: every left/right stroke is a headpat, and her head follows a little.</summary>
        /// <summary>Letting go of her mouth (however it happens): close it and give her face back.</summary>
        private void EndMouth() { }   // the mouth scene now runs on its own (started by quick pokes), letting go doesn't end it

        // A poke on her mouth: she gets an idea… says it, opens wide while you slowly drift in, then "just kidding".
        private float _mouthFullAt = -1f;
        internal static bool HeadBusy;   // her head is turned by the mouth scene: keep the remembered mouth spot
        private int _mouthTaps;
        private float _mouthTapAt;
        private Giantess _mouthTapG;
        private const int MouthTapsForJoke = 5;

        private void MouthTapped(Giantess g)
        {
            if (_mouthOpen || _zoom > 0f || g == null || _nestOn || _nestW > 0f || _nestStartAt > 0f) return;
            // The first pokes get her usual reaction (a warning); keep at it and she gets an idea.
            if (!HeldBy(g)) { Poke(g, false, pokeMouth: true); return; }   // free roam: no mouth scene (it's for when she holds you)
            _mouthTaps = Time.time - _mouthTapAt < 3f && _mouthTapG == g ? _mouthTaps + 1 : 1;
            _mouthTapAt = Time.time; _mouthTapG = g;
            if (_mouthTaps < MouthTapsForJoke) { Poke(g, false, pokeMouth: true); return; }
            _mouthTaps = 0;
            var dm = DialogueManager.Instance;
            if (g.dialogue != null && dm != null && (_talkHidden.Value || DialogueVisible(dm))
                && MouthTeaseLines.TryGetValue(g.dialogue.character, out var tease))
            {
                int pick = UnityEngine.Random.Range(0, tease.Length);
                if (tease.Length > 1 && pick == _lastTease) pick = (pick + 1 + UnityEngine.Random.Range(0, tease.Length - 1)) % tease.Length;
                _lastTease = pick;
                dm.InterruptCurrentDialogue();
                dm.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, tease[pick].expression, tease[pick].key));
                _nextTalk = Time.time + _talkCooldown.Value;
                Log.LogInfo($"[Mouth] tease: {tease[pick].key}");
            }
            OpenMouthScene(g);
        }

        /// <summary>Fully zoomed in, her line said, a moment of suspense: time for the joke.</summary>
        private void MouthJokeWhenReady()
        {
            if (!_mouthOpen || _eating) return;   // no joke this time
            var dm = DialogueManager.Instance;
            bool talking = dm != null && dm.IsInProgress;
            if ((_zoom >= 1f || !_mouthZoom.Value) && !talking) { if (_mouthFullAt < 0f) _mouthFullAt = Time.time; }
            else _mouthFullAt = -1f;
            if ((_mouthFullAt > 0f && Time.time - _mouthFullAt > 1.2f) || Time.time - _mouthOpenedAt > 20f) MouthJoke();
        }

        /// <summary>After the joke line: back to her normal face.</summary>
        private IEnumerator FaceAfterJoke(Giantess g)
        {
            yield return new WaitForSeconds(0.6f);
            var dm = DialogueManager.Instance;
            float until = Time.time + 10f;
            while (dm != null && dm.IsInProgress && Time.time < until) yield return null;
            if (g == null || _mouthOpen) yield break;
            try { g.expressionManager.eyeOverride.ClearEvent(); g.expressionManager.mouthOverride.ClearEvent(); } catch { }
            if (_moods.TryGetValue(g, out var m)) m.showing = false;
        }

        private void OpenMouthScene(Giantess g)
        {
            _mouthG = g; _mouthOpen = true; _mouthOpenedAt = Time.time; _mouthFullAt = -1f;
            try { g.expressionManager.mouthOverride.ClearEvent(); g.expressionManager.mouthOverride.SetBehaviour(OpenMouthExpr(g)); } catch { }
            try { g.expressionManager.eyeOverride.SetBehaviour(ExpressionEnum.Smug); } catch { }
            if (_breathOn.Value) PlayOptional(BreathKey);   // sounds/breath: her warm breath as she opens up (only if the folder has files)
        }

        // ---- free roam input: left / right click = a poke with that hand (taking turns), both held = massage.
        // Climbing: one hand only (the other holds on), as before. Headpats: as before (no poke on her head).
        private static bool Plugin_Debug;
        private static bool BothHeld => Input.GetMouseButton(0) && Input.GetMouseButton(1);
        private static bool AnyHeld => Input.GetMouseButton(0) || Input.GetMouseButton(1);
        private bool _clickRight, _massageSeen, _boxing;   // _boxing: free roam, her chest/butt: left/right fist pokes, both held = massage
        private bool _lastJabRight; private float _lastJabAt = -10f;
        private static bool FreeTwoHanded(Giantess g) => g != null && !IsClimbing() && Plugin_Active.Poses.TryGetValue(g, out Pose p) && p == Pose.Free;

        private void UpdateStroke()
        {
            UpdateKiss();
            if (_strokeG == null) return;
            if (_strokeFace) HoldFidgets(_strokeG);   // her face in your hands: no idle animation starts meanwhile
            bool twoHanded = false;   // face, legs, head: one button, as before
            if (twoHanded && BothHeld) { _massageSeen = true; _strokeMoved = true; }      // a massage: no poke when you let go
            if (twoHanded ? !AnyHeld : !Input.GetMouseButton(0))
            {
                _massageSeen = false;
                // Face: a short tap without stroking is still a poke.
                float held = Time.time - _strokeStart;
                EndMouth();
                if ((_strokeFace || _strokeFoot) && !_strokeMoved) IconPoke();   // a tap / a released poke
                if (_strokeFace && (_tapKind == BodyPart.Eye || _tapKind == BodyPart.Mouth) && !_strokeMoved && _strokeHitPoint != Vector3.zero) { var jc = Camera.main; if (jc != null) StartJab(_strokeHitPoint, -jc.transform.forward, true, _clickRight, _strokeG); }
                if (_strokeFace && !_strokeMoved && held < 0.35f)
                {
                    if (_tapKind == BodyPart.Eye) { Poke(_strokeG, false, pokeEye: true); StartFlinch(_strokeG, _tapPoint, Camera.main); }
                    else if (_tapKind == BodyPart.Mouth) MouthTapped(_strokeG);   // no annoyance: a mouth poke is always the joke
                    else if (_tapKind == BodyPart.Glasses) { PlayGameSound(_glassSound.Value); GlassesTapped(_strokeG); }   // a knock on her glasses
                    else if (!FreeTwoHanded(_strokeG)) Poke(_strokeG, false);   // free roam: pokes only on her chest, butt, eyes, mouth
                }
                else if (_strokeFace && !_strokeMoved && _tapKind == BodyPart.Mouth) MouthTapped(_strokeG);
                else if (_strokeFace && !_strokeMoved && _chargePoke.Value && (_tapKind == BodyPart.Eye || _tapKind == BodyPart.Glasses))
                {
                    // Held still, then released: a powered poke (charge over 5 s).
                    float charge = Mathf.Clamp01(held / 5f);
                    float power = 1f + charge;
                    if (_tapKind == BodyPart.Eye)
                    {
                        Poke(_strokeG, false, pokeEye: true, power: power);
                        StartFlinch(_strokeG, _tapPoint, Camera.main, 1f + 1.5f * charge);
                    }
                    else if (BrawnyLevel() > 0f && charge >= 1f - 0.7f * BrawnyLevel())
                    {
                        // Brawny: the glasses crack – the stronger you are, the less wind-up it needs and the more it hurts.
                        float b = BrawnyLevel();
                        PlayGameSound(_crackSound.Value, 1f + b);
                        Poke(_strokeG, false, pokeEye: true, power: 1f + b);
                        StartFlinch(_strokeG, _tapPoint, Camera.main, 1.5f + b);
                        Log.LogInfo($"[Hit] {_strokeG.dialogue?.character}'s glasses crack");
                    }
                    else PlayGameSound(_glassSound.Value, 1f + charge);
                }
                if (_strokeFoot && !_strokeMoved && Time.time - _strokeStart < 0.35f)
                {
                    // The first tap is just a touch; only tapping on (again within ~1.5 s) counts as poking.
                    bool repeated = _lastFootTapG == _strokeG && Time.time - _lastFootTap < 1.5f;
                    _lastFootTap = Time.time; _lastFootTapG = _strokeG;
                    if (repeated && !(_strokeLeg && FreeTwoHanded(_strokeG))) { if (_strokeLeg) LegPoke(_strokeG); else Tickle(_strokeG, foot: true); }
                    else { MarkBusy(_strokeG); PlayTouch(FootKey, _footSound.Value); }
                }
                if (!_strokeFace && !_strokeFoot && Dozing && Time.time >= _nextWhyStop) StartCoroutine(WhyDidYouStop(_strokeG));
                else if (!_strokeFace && !_strokeFoot && _strokeMoved && !Dozing) StartCoroutine(SadEyesAfterStop(_strokeG));
                if (_dozeG != null && _dozeG == _strokeG) StartCoroutine(EndDozeFace(_strokeG));
                // A caress doesn't end the moment you let go: pick it up again within 2 s and it simply goes on.
                if (_strokeMoved) { _graceG = _strokeG; _graceUntil = Time.time + (Dozing ? 6f : 2f); _graceFace = _strokeFace; _graceFoot = _strokeFoot; }
                _strokeG = null; return;
            }
            // Still on the stroked part? Off it, strokes don't count; off for a second, it counts as letting go.
            if (Time.time >= _nextOnCheck)
            {
                _nextOnCheck = Time.time + 0.15f;
                _onTarget = _mouthOpen || HangingNow || HandOnStrokedPart();
                if (_onTarget) _offSince = -1f; else if (_offSince < 0f) _offSince = Time.time;
            }
            if (!_onTarget && _offSince > 0f && Time.time - _offSince > 1f)
            {
                EndMouth();
                if (!_strokeFace && !_strokeFoot && Dozing && Time.time >= _nextWhyStop) StartCoroutine(WhyDidYouStop(_strokeG));
                else if (!_strokeFace && !_strokeFoot && _strokeMoved && !Dozing) StartCoroutine(SadEyesAfterStop(_strokeG));
                if (_dozeG != null && _dozeG == _strokeG) StartCoroutine(EndDozeFace(_strokeG));
                if (_strokeMoved) { _graceG = _strokeG; _graceUntil = Time.time + (Dozing ? 6f : 2f); _graceFace = _strokeFace; _graceFoot = _strokeFoot; }
                _strokeG = null; _onTarget = true; _offSince = -1f;
                return;
            }
            float dx;
            // Holding still on her head while she dozes: after a while she notices and opens her eyes.
            // A pause in a headpat (mouse held still): after a while, a knowing look (dozing or not).
            if (!_strokeFace && !_strokeFoot && _strokeMoved && Time.time - _strokeTurnTime > 4f && !_pauseFaced)
            {
                _pauseFaced = true;
                DozeFace(_strokeG, false);
                try
                {
                    bool blue = _strokeG.dialogue != null && _strokeG.dialogue.character == CharacterType.BlueTwin;
                    _strokeG.expressionManager.eyeOverride.SetEvent("smug eyes");   // all: smug
                    if (!_moods.TryGetValue(_strokeG, out var rm)) _moods[_strokeG] = rm = new Mood();
                    rm.showing = true; rm.clearAt = Time.time + 10f;
                }
                catch { }
            }
            if (twoHanded && !BothHeld) { _strokeMouse = Input.mousePosition; return; }   // one button: a poke on letting go, no stroking
            float dy;
            if (Cursor.lockState == CursorLockMode.Locked) { dx = Input.GetAxis("Mouse X") * 0.02f; dy = Input.GetAxis("Mouse Y") * 0.02f; }
            else
            {
                dx = (Input.mousePosition.x - _strokeMouse.x) / Mathf.Max(1f, Screen.width);
                dy = (Input.mousePosition.y - _strokeMouse.y) / Mathf.Max(1f, Screen.width);
                _strokeMouse = Input.mousePosition;
            }
            // Legs and soles are stroked along their length too: up and down counts like left and right.
            // ...and so is her face (up and down her cheek, under her chin)
            if ((_strokeFoot || (_strokeFace && _tapKind != BodyPart.Mouth)) && Mathf.Abs(dy) > Mathf.Abs(dx)) dx = dy;
            _strokePos = Mathf.Clamp(_strokePos + dx, -0.2f, 0.2f);
            // A little hand tremble doesn't count as a stroke (the mouth needs a steady hold to open).
            if (Mathf.Abs(_strokePos) > (_strokeFace && _tapKind == BodyPart.Mouth ? 0.035f : 0.01f)) _strokeMoved = true;
            if (Mathf.Abs(dx) > 0.00003f && _moods.TryGetValue(_strokeG, out var held0) && held0.showing)
                held0.clearAt = Mathf.Max(held0.clearAt, Time.time + 1.5f);   // still stroking, however slowly: keep her face
            if (Mathf.Abs(dx) > 0.00003f)
            {
                float dir = Mathf.Sign(dx);
                if (_strokeDir == 0f) _strokeDir = dir;
                else if (dir != _strokeDir)
                {
                    // Turned around: a full stroke if the hand travelled far enough.
                    float travel = Mathf.Abs(_strokePos - _strokeTurnPos);
                    if (travel > 0.03f && Time.time - _lastStrokePat > 0.3f && _onTarget)
                    {
                        // Speed of this stroke (screen widths per second): slow and gentle makes her shy.
                        float took = Mathf.Max(0.05f, Time.time - _strokeTurnTime);
                        // feet and legs are big on screen (a massage covers a lot of ground): a calm rub is allowed to travel further
                        float gentleLimit = _gentleSpeed.Value * (_strokeFoot ? 1.6f : 1f);
                        // Red sitting in the lobby, her feet and legs: forgiving like a headpat (only a real scrub tickles) – she's letting you earn her trust
                        if (_strokeFoot && _strokeG.dialogue != null && _strokeG.dialogue.character == CharacterType.RedTwin && Plugin_Active.Poses.TryGetValue(_strokeG, out Pose rp) && rp == Pose.Free && !(_life.TryGetValue(_strokeG, out var rl) && rl.trust >= 1f)) gentleLimit *= 3f;   // (only while you earn it: after that a quick rub tickles her again)
                        bool gentle = travel / took < gentleLimit;
                        if (_debug.Value && _strokeFoot) Log.LogInfo($"[Stroke] {_strokeG.dialogue?.character} {(_strokeLeg ? "leg" : "sole")}: speed {travel / took:F2} (gentle below {gentleLimit:F2}) -> {(gentle ? "gentle" : "hasty")}");
                        _lastStrokePat = Time.time;
                        // what soothes her is the time your hand spends caressing, not how often it turns around:
                        // quick little wiggles count for little, long slow strokes for more
                        _sootheWeight = Mathf.Clamp(took / 0.8f, 0.2f, 1.5f);
                        if (_tapKind == BodyPart.Glasses && _strokeFace)
                        {
                            PlayTouch(SqueakKey, _squeakSound.Value);   // polishing her glasses
                        }
                        else if (_strokeFoot)
                        {
                            // Slow and gentle: she enjoys it (toes stretch, the foot leans into your hand). Fast: it tickles.
                            _gentleRun = gentle ? _gentleRun + 1 : 0;
                            _footEnjoy = gentle;
                            if (gentle && _strokeLeg && _legIsThigh && IsClimbing() && SetupManager.Instance != null && SetupManager.Instance.isLobby)
                                AddGrowthCharge(_strokeG);   // she enjoys it while you climb her thigh…
                            if (gentle) { FootEnjoy(_strokeG); HeartsAtHand(_strokeG, _strokeLeg ? (_footLeft ? (_legIsThigh ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.LeftLowerLeg) : (_legIsThigh ? HumanBodyBones.RightUpperLeg : HumanBodyBones.RightLowerLeg)) : (_footLeft ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot)); } else Tickle(_strokeG, foot: true);
                            _squirm = 1f;
                        }
                        else
                        {
                            HeadPat(_strokeG, _strokeFace ? Spot.Face : Spot.Head);
                            if (!_patTooSoon) HeartsAtHand(_strokeG);
                            if (_strokeFace && _onEar && !_patTooSoon && _moods.TryGetValue(_strokeG, out var em) && em.earStrokes < EarStrokesNeeded && ++em.earStrokes == EarStrokesNeeded)
                                { Log.LogInfo($"[Warm] {_strokeG.dialogue?.character}: her ear – enough (in your hand her chest is next)"); GoalReached(_strokeG, "ear"); }
                            _gentleRun = gentle ? _gentleRun + 1 : 0;
                            // Face: an ordinary caress she enjoys (eyes closed, like a headpat). A very slow, sensual one
                            // surprises her first; keep going like that and she slowly blushes.
                            if (_strokeFace && gentle && !_patTooSoon) { if (_gentleRun >= 3) Blush(_strokeG); else if (_gentleRun == 1) Surprised(_strokeG); }   // a little surprise only at the first touch
                            // Her cheek flushes where you rub it (more when you rub briskly).
                            if (_strokeFace && _faceRubOk) { _faceRubOk = false; ImpactMark(_strokeG, _faceRubHit.point, _faceRubHit.normal, gentle ? 0f : 0.15f, false, gentle ? 1.2f : 1.5f, false); }
                            _leanBoost = gentle ? Mathf.Min(1f, _leanBoost + 0.5f) : Mathf.Max(0f, _leanBoost - 0.5f);
                            // She only drifts off after ~10 s of slow, gentle stroking.
                            if (!_strokeFace)
                            {
                                if (gentle) { if (_gentleSince < 0f) _gentleSince = Time.time; }
                                else if (_gentleSince > 0f) _gentleSince = Mathf.Min(Time.time, _gentleSince + 2f);   // a quicker stroke only sets it back a little
                            }
                            _pauseFaced = false;
                            if (!_strokeFace) DozeFace(_strokeG, Dozing);
                        }
                    }
                    _strokeDir = dir; _strokeTurnPos = _strokePos; _strokeTurnTime = Time.time;
                }
            }
        }

        private float _lean, _sideSign = 1f, _leanBoost, _leanBoostNow;
        private float _wFace, _wHug, _wHead;   // blend weights of the cuddle kinds
        private float _topBow, _topIn, _topHoldUntil;   // extra bow while you slowly pat the very top of her head

        /// <summary>How high on her head your hand is: 0 at eye level or lower, 1 well above the eyes (the crown).</summary>
        private static float HandHighOnHead(Giantess g, Camera cam, Transform head)
        {
            try
            {
                Vector2 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
                var le = g.animator.GetBoneTransform(HumanBodyBones.LeftEye); var re = g.animator.GetBoneTransform(HumanBodyBones.RightEye);
                Vector3 a, b;
                if (le != null && re != null) { a = cam.WorldToScreenPoint(le.position); b = cam.WorldToScreenPoint(re.position); }
                else
                {
                    var eyes = MeshPick.Eyes(g).Where(e => e != null).Select(e => cam.WorldToScreenPoint(e.transform.position)).ToList();
                    if (eyes.Count < 2) return 0f;
                    a = eyes[0]; b = eyes[1];
                }
                float eyeY = (a.y + b.y) * 0.5f, eyeDist = Mathf.Max(2f, Vector2.Distance(a, b));
                return Mathf.Clamp01(((mouse.y - eyeY) / eyeDist - 0.8f) / 1.0f);
            }
            catch { return 0f; }
        }
        private bool _strokeHug;
        private bool _strokeFaceMotion;   // the current/last cuddle was on her face

        // Eye poke: she jerks her head away from the poked eye's side, then slowly comes back.
        private Giantess _flinchG;
        private float _flinch, _flinchSide;   // _flinch: 1 right after the poke, back to 0
        private bool _flinchRising;

        private float _flinchScale = 1f;

        private void StartFlinch(Giantess g, Vector3 hitPoint, Camera cam, float scale = 1f)
        {
            _flinchScale = Mathf.Clamp(scale, 1f, 2.5f);
            if (!_eyeFlinch.Value || g == null || cam == null) return;
            var head = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head == null) return;
            // Which side was hit, as you see it: right of her head centre = the eye on your right.
            _flinchSide = Vector3.Dot(hitPoint - head.position, cam.transform.right) >= 0f ? 1f : -1f;
            _flinchG = g;
            _flinchRising = true;
        }

        /// <summary>Sole caress: her toes curl while you stroke; when she sits (not standing on it) the foot squirms too.</summary>
        private readonly Dictionary<Transform, List<Transform>> _toeFans = new Dictionary<Transform, List<Transform>>();

        /// <summary>The single toes of a foot (bones below it named like "toe…"), ordered; empty if the model has only one toe bone.</summary>
        private List<Transform> ToeFan(Transform foot, Transform toesBone)
        {
            if (_toeFans.TryGetValue(foot, out var list)) return list;
            list = new List<Transform>();
            foreach (var t in foot.GetComponentsInChildren<Transform>(true))
                if (t != foot && t != toesBone && t.name.ToLowerInvariant().Contains("toe") && t.parent != null && !t.parent.name.ToLowerInvariant().Contains("toe_") ) list.Add(t);
            // Keep only the first bone of each toe chain (siblings under the same parent).
            var byParent = list.GroupBy(t => t.parent).OrderByDescending(gp => gp.Count()).FirstOrDefault();
            list = byParent != null && byParent.Count() >= 3 ? byParent.OrderBy(t => t.name).ToList() : new List<Transform>();
            _toeFans[foot] = list;
            Log.LogInfo($"[Foot] {foot.name}: {list.Count} toe bone(s) to spread{(list.Count > 0 ? " (" + string.Join(", ", list.Select(t => t.name)) + ")" : "")}");
            try
            {
                var g = foot.GetComponentInParent<Giantess>();
                if (g != null)
                    foreach (var smr in g.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        var m = smr.sharedMesh; if (m == null) continue;
                        var names = Enumerable.Range(0, m.blendShapeCount).Select(i => m.GetBlendShapeName(i))
                            .Where(nm => { var l = nm.ToLowerInvariant(); return l.Contains("toe") || l.Contains("foot") || l.Contains("feet") || l.Contains("sole"); }).ToList();
                        if (names.Count > 0) Log.LogInfo($"[Foot] blend shapes on '{smr.name}': {string.Join(", ", names)}");
                    }
            }
            catch { }
            return list;
        }

        private void ApplyFootStroke()
        {
            bool on = _strokeG != null && _strokeFoot && _strokeMoved && !LiftingFoot(_strokeG);   // lifting her leg: the toes keep still
            if (LiftingFoot(_footG)) _squirm = 0f;
            _curl = Mathf.MoveTowards(_curl, on ? 1f : 0f, Time.deltaTime * (on ? 2.5f : 0.7f));
            _squirm = Mathf.MoveTowards(_squirm, 0f, Time.deltaTime * 2f);
            var g = _footG;
            if (g == null || g.animator == null || _footNoAnim) return;
            if (_curl <= 0f && _squirm <= 0f) { if (!on) _footG = null; return; }
            try
            {
                var anim = g.animator;
                var toes = anim.GetBoneTransform(_footLeft ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
                var foot = anim.GetBoneTransform(_footLeft ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                _footDir = Mathf.MoveTowards(_footDir, _footEnjoy ? -1f : 1f, Time.deltaTime * 3f);
                float c = Mathf.SmoothStep(0f, 1f, _curl) * _footDir;
                if (toes != null && foot != null)
                {
                    // Curl: bend the toes down toward the sole (around the foot's side axis).
                    Vector3 side = Vector3.Cross(toes.position - foot.position, foot.up).normalized;
                    if (side.sqrMagnitude > 1e-6f) toes.rotation = Quaternion.AngleAxis(-(c > 0f ? 30f : 20f) * c, side) * toes.rotation;
                    // Enjoying: spread the toes like a fan (if the model has a bone per toe).
                    if (c < 0f)
                    {
                        var fan = ToeFan(foot, toes);
                        Vector3 sole = Vector3.Cross(toes.position - foot.position, side).normalized;
                        int n = fan.Count;
                        for (int i = 0; i < n; i++)
                            if (fan[i] != null)
                            {
                                // Spread like a fan, and each toe wiggles a little on its own.
                                float wiggle = Mathf.Sin(Time.time * (3.1f + i * 0.7f) + i * 1.9f) * 7f * -c;
                                fan[i].rotation = Quaternion.AngleAxis(wiggle, side) * Quaternion.AngleAxis((i - (n - 1) / 2f) * 6f * -c, sole) * fan[i].rotation;
                            }
                    }
                }
                if (!_footGrounded && foot != null)
                {
                    // Sitting: the whole foot flexes away from your hand and twitches with each stroke.
                    var cam = Camera.main;
                    Vector3 axis = cam != null ? cam.transform.right : foot.right;
                    float tw = Mathf.Sin(_squirm * Mathf.PI) * (_footEnjoy ? 2f : 6f) * Mathf.Sign(_footDir);
                    foot.rotation = Quaternion.AngleAxis(-(8f * c + tw), axis) * foot.rotation;
                }
            }
            catch { }
        }

        // After an eye poke: your finger hovering near her eyes again makes her lean her head back, warily.
        private Giantess _waryG;
        private float _warySide;

        // Small head gestures while your hand hovers over her:
        //  - after an eye poke, near her eyes: a gentle lean back and a slow "no, no"
        //  - annoyed (level 2+) anywhere but her head: a slow "no, no"
        //  - over her head after recent headpats (and not cross): two short "yes" nods – she'd like more
        private float _gLean, _gNo, _gYes;

        private enum Spot { Face, Eye, Mouth, Chest, Butt, Leg, Foot, Tummy, Head }
        private static Spot SpotOf(BodyPart p)
        {
            switch (p)
            {
                case BodyPart.Eye: return Spot.Eye;
                case BodyPart.Mouth: return Spot.Mouth;
                case BodyPart.BreastLeft: case BodyPart.BreastRight: return Spot.Chest;
                case BodyPart.ButtLeft: case BodyPart.ButtRight: return Spot.Butt;
                case BodyPart.Leg: return Spot.Leg;
                case BodyPart.Foot: return Spot.Foot;
                case BodyPart.Tummy: case BodyPart.Arm: return Spot.Tummy;
                case BodyPart.Head: return Spot.Head;
                default: return Spot.Face;
            }
        }

        private const float YesWaitSeconds = 3.5f;   // she waits a while for your hand before she nods "yes, please"
        private float _yesHover, _yesNodAt = -99f; private bool _yesWas;
        private const float YesNod = 6f, YesNodSeconds = 1.4f;   // degrees
        private const float GestureSeconds = 4f;   // about two or three shakes / nods
        private Giantess _gestOnG; private int _gestSpot = -1; private float _gestTime, _spotHold; private bool _gestSpoke;
        private static readonly Dictionary<CharacterType, (string key, DialogueExpression e)[]> GestureNoLines = new Dictionary<CharacterType, (string, DialogueExpression)[]>
        {
            [CharacterType.Akipo] = new[] { ("AKIPO_DIALOGUE_ATTACK_STOMP_DEATH_REPEAT_8_2", DialogueExpression.Frown) },   // I said if you did that again, I would correct you again
            [CharacterType.BlueTwin] = new[] { ("BLUETWIN_DIALOGUE_EXPLOSION_WARNING_REPEAT_3_1", DialogueExpression.Frustrated) },   // Really trying my patience
            [CharacterType.RedTwin] = new[] { ("REDTWIN_DIALOGUE_STATUE_WARNING_REPEAT_1_3", DialogueExpression.Angry) },       // Don't try me again
        };
        private static readonly Dictionary<CharacterType, (string key, DialogueExpression e)[]> GestureYesLines = new Dictionary<CharacterType, (string, DialogueExpression)[]>
        {
            [CharacterType.Akipo] = new[] { ("AKIPO_DIALOGUE_EVENT_FMASSAGE_INTRO_I_3", DialogueExpression.Smile) },           // Go on, go on, don't be shy
            [CharacterType.BlueTwin] = new[] { ("BLUETWIN_DIALOGUE_GROW_END_6_3", DialogueExpression.Smug) },                 // So what are you waiting for, get to it!
            [CharacterType.RedTwin] = new[] { ("REDTWIN_DIALOGUE_CRUCIBLE_HUNGRY_4_2", DialogueExpression.Smug) },       // Don't keep me waiting~
        };

        // The head with her line after a long hover: "yes" – a tilt to the side, no nod;
        // "no" – fed up: the head goes up, a moment looking at the sky, then down again with a little shake.
        private Giantess _replyG;
        private bool _replyNo;
        private float _replyAt, _replyTalkUntil;
        private const float ReplyYesSeconds = 2.6f, ReplyNoSeconds = 3.0f;

        private float _replyW = 1f;
        private void ApplyReply()
        {
            if (_replyG == null) return;
            if (Plugin_Active.Poses.TryGetValue(_replyG, out Pose rp0) && rp0 == Pose.Free) return;   // free roam: no head gestures (only when she holds you)
            float e = Time.time - _replyAt, len = _replyNo ? ReplyNoSeconds : ReplyYesSeconds;
            if (!_replyNo)
            {
                // "yes": the tilt lasts as long as her line is on screen (at least ReplyYesSeconds, at most 12 s)
                bool talking = false;
                try { talking = DialogueManager.Instance != null && DialogueManager.Instance.state != DialogueManager.DialogueState.Inactive; } catch { }
                if (talking && e < 12f) _replyTalkUntil = Time.time + 0.2f;
                len = Mathf.Max(ReplyYesSeconds, _replyTalkUntil - _replyAt + 0.7f);
            }
            _replyW = Mathf.MoveTowards(_replyW, _dropping ? 0f : 1f, Time.deltaTime * 3f);   // cut short: eases out, no snap
            if (e > len || _replyW <= 0f) { _replyG = null; _replyW = 1f; return; }
            try
            {
                var anim = _replyG.animator; var cam = Camera.main;
                var head = anim != null ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
                var neck = anim != null ? anim.GetBoneTransform(HumanBodyBones.Neck) : null;
                if (head == null || cam == null) return;
                Vector3 up = neck != null ? (head.position - neck.position).normalized : Vector3.up;
                Vector3 toCam = (cam.transform.position - head.position).normalized;
                Vector3 backAxis = Vector3.Cross(toCam, up);
                if (backAxis.sqrMagnitude < 1e-6f) return;
                backAxis.Normalize();
                if (!_replyNo)
                {
                    // in, hold, out: a soft sideways tilt (around the axis toward you)
                    float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(e / 0.5f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((len - e) / 0.7f));
                    head.rotation = Quaternion.AngleAxis(12f * k * _replyW, toCam) * head.rotation;
                    return;
                }
                // up (0.5 s), the sky for a moment (1.1 s), back down with a small shake (the rest)
                float lift, shake = 0f;
                if (e < 0.5f) lift = Mathf.SmoothStep(0f, 1f, e / 0.5f);
                else if (e < 1.6f) lift = 1f;
                else
                {
                    float d = (e - 1.6f) / (len - 1.6f);
                    lift = 1f - Mathf.SmoothStep(0f, 1f, d);
                    shake = 5f * Mathf.Sin(d * Mathf.PI * 4f) * (1f - d);
                }
                lift *= _replyW; shake *= _replyW;
                head.rotation = Quaternion.AngleAxis(18f * lift, backAxis) * Quaternion.AngleAxis(shake, up) * head.rotation;
                if (neck != null) neck.rotation = Quaternion.AngleAxis(6f * lift, backAxis) * neck.rotation;
            }
            catch { }
        }

        private void ApplyWary()
        {
            // only hovering (not while you stroke): the gestures are about what she expects from your hand
            Giantess hover = _strokeG == null ? _pokeCenterG : null; bool roam = false;
            if (hover != null && Plugin_Active.Poses.TryGetValue(hover, out Pose wp0) && wp0 == Pose.Free) { roam = true; if (!RoamNoAllowed(hover)) hover = null; }   // free roam: shakes and nods, no wary lean
            BodyPart part = hover != null ? _pokePart : BodyPart.None;
            bool lean = false, no = false, yes = false;
            Mood m = null;
            if (hover != null && !_dropping && _moods.TryGetValue(hover, out m))
            {
                int lvl = LevelOf(m.annoyance);
                // she remembers the whole session: "no, no" where you last annoyed her, "yes, please" where you were last nice
                var sp = (int)SpotOf(part);
                bool hurtHere = m.hurtAt.TryGetValue(sp, out float hurt), likedHere = m.niceAt.TryGetValue(sp, out float liked);
                // the first "no, no" at a spot only once she's really cross (level 3); after that level 1 is enough; calm (0): she trusts you
                no = lvl >= (m.noShown.Contains(sp) ? 1 : 3) && hurtHere && (!likedHere || hurt > liked);
                if (no) m.noShown.Add(sp);
                lean = no && part == BodyPart.Eye;
                bool craved = CravedSpot(hover.dialogue != null ? hover.dialogue.character : CharacterType.None) == (Spot)sp;
                if (roam) lean = false;
                bool wait = !no && (likedHere || craved) && lvl <= 1;   // a spot she craves: she asks for it even before you've touched it
                _yesHover = wait && (hover == _waryG || _waryG == null) ? _yesHover + Time.deltaTime : 0f;
                yes = _yesHover > (craved ? YesWaitSeconds * 0.5f : YesWaitSeconds);
            }
            else _yesHover = 0f;
            // never forever: a few shakes / nods, then she stops (until your hand moves to another spot)
            int spotKey = hover == null ? -1 : (int)SpotOf(part) + (part == BodyPart.Head ? 100 : 0);
            if (hover != _gestOnG || spotKey != _gestSpot) { _gestOnG = hover; _gestSpot = spotKey; _gestTime = 0f; _spotHold = 0f; _gestSpoke = false; }
            if (roam && (no || yes) && _gestTime <= 0f && Time.time < (no ? _roamNoQuiet : _roamYesQuiet)) { _gestTime = GestureSeconds + 0.01f; _gestSpoke = true; }   // (walking about, your view wanders over her all the time: not each time anew)
            if (no || yes) _gestTime += Time.deltaTime;
            // ...and if you just keep your hand there: she says something
            if (_gestTime > GestureSeconds && !_gestSpoke && hover != null && (no || yes))
            {
                _spotHold += Time.deltaTime;
                if (_spotHold > (no ? 5f : 8f))
                {
                    _gestSpoke = true;
                    var ch = hover.dialogue != null ? hover.dialogue.character : CharacterType.None;
                    if ((no ? GestureNoLines : GestureYesLines).TryGetValue(ch, out var lines)) { SayIdle(ch, lines); Log.LogInfo($"[Gesture] {ch}: {(no ? "warning" : "impatient")}"); }
                    if (!roam) _replyG = hover;
                    _replyNo = no; _replyAt = Time.time; _replyTalkUntil = 0f;   // with the line: a head tilt (yes) / eyes to the sky (no)
                }
            }
            if (roam && (no || yes) && _gestTime > GestureSeconds && !_gestSpoke) { if (no) _roamNoQuiet = Time.time + RoamNoQuiet; else _roamYesQuiet = Time.time + RoamNoQuiet; }
            if (_gestTime > GestureSeconds) { no = false; yes = false; }
            bool any = lean || no || yes;
            if (any && hover != _waryG && _gLean + _gNo + _gYes <= 0f) _waryG = hover;
            if (hover != _waryG) lean = no = yes = false;   // ease off the other one first
            if (no) ArgueNo(_waryG);
            bool insists = Arguing();   // you nod against her "no" (PokeRunner.Argue.cs): she goes on, wherever your hand is now
            if (insists && (_waryG == null || _waryG == _argG)) { _waryG = hover = _argG; no = true; lean = yes = false; _moods.TryGetValue(hover, out m); }
            _gLean = Mathf.MoveTowards(_gLean, lean ? 1f : 0f, Time.deltaTime * (lean ? 0.8f : 0.5f));
            _gNo = Mathf.MoveTowards(_gNo, no ? 1f : 0f, Time.deltaTime * 0.6f);
            if (yes && !_yesWas) _yesNodAt = Time.time;
            _yesWas = yes;
            _gYes = Mathf.MoveTowards(_gYes, yes ? 1f : 0f, Time.deltaTime * 0.6f);
            if (_gLean + _gNo + _gYes <= 0f) { _waryG = null; _argW = 0f; return; }
            if (_waryG == null) return;
            // "no, no" is never said with a smile
            if (no && m != null && hover == _waryG)
            {
                int lvl = LevelOf(m.annoyance);
                var (eye, mouth) = lvl >= 4 ? Reactions[4] : lvl == 3 ? Reactions[3] : ("frown eyes", "frown mouth");
                try { _waryG.expressionManager.eyeOverride.SetEvent(eye); _waryG.expressionManager.mouthOverride.SetEvent(mouth); } catch { }
                m.showing = true; m.clearAt = Mathf.Max(m.clearAt, Time.time + 0.6f);
            }
            try
            {
                var anim = _waryG.animator; var cam = Camera.main;
                var head = anim != null ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
                var neck = anim != null ? anim.GetBoneTransform(HumanBodyBones.Neck) : null;
                if (head == null || cam == null) return;
                if (lean) _warySide = Mathf.MoveTowards(_warySide, Vector3.Dot(_pokeHit - head.position, cam.transform.right) >= 0f ? 1f : -1f, Time.deltaTime * 2f);
                Vector3 up = neck != null ? (head.position - neck.position).normalized : Vector3.up;
                Vector3 toCam = (cam.transform.position - head.position).normalized;
                Vector3 backAxis = Vector3.Cross(toCam, up);
                bool hasBack = backAxis.sqrMagnitude > 1e-6f; if (hasBack) backAxis.Normalize();
                float kl = Mathf.SmoothStep(0f, 1f, _gLean), kn = Mathf.SmoothStep(0f, 1f, _gNo);
                // lean: a gentle little lean back, away from your finger
                float backDeg = 6f * kl;
                // yes: two short nods toward you, the second one smaller (down and up, never past upright)
                float ye = (Time.time - _yesNodAt) / YesNodSeconds;
                if (ye < 1f) backDeg -= YesNod * (ye < 0.5f ? 1f : 0.7f) * 0.5f * (1f - Mathf.Cos(ye * Mathf.PI * 4f));
                // no: a slow shake from side to side
                float yaw = -_warySide * 3f * kl;
                float shake = _noShakeNow = NoShake(kn, insists);
                yaw += shake;
                Quaternion back = hasBack ? Quaternion.AngleAxis(backDeg, backAxis) : Quaternion.identity;
                Quaternion turned = back * Quaternion.AngleAxis(yaw, up) * head.rotation;
                if (neck != null && _argW > 0f) neck.rotation = Quaternion.AngleAxis(shake * 0.3f * _argW, up) * neck.rotation;   // a big shake takes the neck along
                head.rotation = turned;
                if (neck != null && hasBack && kl > 0f) neck.rotation = Quaternion.AngleAxis(2f * kl, backAxis) * neck.rotation;
            }
            catch { }
        }

        private void ApplyFlinch()
        {
            if (_flinchG == null) return;
            if (_flinchRising) { _flinch = Mathf.MoveTowards(_flinch, 1f, Time.deltaTime * 12f); if (_flinch >= 1f) _flinchRising = false; }
            else _flinch = Mathf.MoveTowards(_flinch, 0f, Time.deltaTime * 0.9f);
            if (_flinch <= 0f && !_flinchRising) { _flinchG = null; return; }
            try
            {
                var anim = _flinchG.animator; var cam = Camera.main;
                var head = anim != null ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
                var neck = anim != null ? anim.GetBoneTransform(HumanBodyBones.Neck) : null;
                if (head == null || cam == null) return;
                float k = Mathf.SmoothStep(0f, 1f, _flinch);
                Vector3 up = neck != null ? (head.position - neck.position).normalized : Vector3.up;
                Vector3 toCam = (cam.transform.position - head.position).normalized;
                Vector3 backAxis = Vector3.Cross(toCam, up);   // tips the top of her head away from you
                // Turn the face away from the poked side (toward your other side), pull back and tilt a little.
                float sc = _flinchScale;
                Quaternion turn = Quaternion.AngleAxis(-_flinchSide * 22f * sc * k, up);
                Quaternion back = backAxis.sqrMagnitude > 1e-6f ? Quaternion.AngleAxis(7f * sc * sc * k, backAxis.normalized) : Quaternion.identity;   // a hard poke throws her head back
                Quaternion tilt = Quaternion.AngleAxis(_flinchSide * 6f * sc * k, cam.transform.forward);
                head.rotation = tilt * back * turn * head.rotation;
            }
            catch { }
        }

        /// <summary>
        /// After the animation: while you stroke, she slowly leans her head up into your hand (offering it),
        /// with a gentle sway following your strokes; she eases back after you let go.
        /// </summary>
        // Mouth held open: a gentle zoom (the camera's field of view narrows a little), eased in and out.
        private float _zoom, _fovBase;
        private Camera _fovCam;

        // ...and the view turns a little toward her mouth, just for rendering (the game's camera itself is untouched).
        private Quaternion _camSavedRot;
        private bool _camTurned, _camHooked;

        private void OnBeginCam(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera c) => OnCamPreCull(c);
        private void OnEndCam(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera c) => OnCamPostRender(c);

        // A chest poke while she holds you: your eyes wander down to her cleavage for a moment.
        private Giantess _peekG;
        private float _peekAt = -10f;
        private const float PeekAngle = 0.55f, PeekAngleRed = 0.45f, PeekAngleBlue = 0.4f, PeekSwayAngle = 0.12f, TwinSwayAngle = 0.15f;
        private bool _peekSway, _peekLeft, _swayMid;
        private float _peekSwayAngle = 0.12f;
        private float _swaySide = 0.5f;   // 0 right .. 1 left breast, eases over

        private bool PokedBreast(Giantess g, bool left, out Vector3 p)
        {
            p = default;
            try
            {
                var o = g?.variation?.currentOutfitVariation;
                var c = o == null ? null : left ? o.Breast_L : o.Breast_R;
                if (c == null) return false;
                p = BreastPos(c); return true;
            }
            catch { return false; }
        }   // share of the way the view turns toward it

        // Patting Akipo's head while she holds you: look up a little, so you can see the top of her head.
        private Giantess _patLookG;
        private float _patLook;
        private bool _fovActive;
        private float _patAngle, _patAngleTarget, _patZoomW, _patZoomTarget;
        private LevelSelectTabOutfit _outfitTab;
        private float _outfitTabFind;

        private bool OutfitMenuOpen()
        {
            if (_outfitTab == null && Time.time > _outfitTabFind)
            {
                _outfitTabFind = Time.time + 3f;
                _outfitTab = Resources.FindObjectsOfTypeAll<LevelSelectTabOutfit>().FirstOrDefault(t => t != null && t.gameObject.scene.IsValid());
            }
            return _outfitTab != null && _outfitTab.gameObject.activeInHierarchy;
        }

        private void UpdatePatLook()
        {
            Pose p = Pose.Free;
            bool patting = _strokeG != null && !_strokeFoot && !(_strokeFace && _tapKind == BodyPart.Mouth) && !_mouthOpen
                           && Plugin_Active.Poses.TryGetValue(_strokeG, out p) && (p == Pose.Hold || p == Pose.Hug);
            if (patting)
            {
                _patLookG = _strokeG;
                _patZoomTarget = p != Pose.Hold ? 0f : !_strokeFace ? 1f : _onEar ? 0.6f : 0.4f;   // held: headpats, and gently for her face / ear; a hug: no zoom (free roam never comes here)
                // Look up: in a hug, and at Akipo in the outfit menu (her crown is cut off there).
                _patAngleTarget = p == Pose.Hug ? 1f : IsAkipo(_strokeG) && OutfitMenuOpen() ? 0.75f : 0f;
            }
            else if (InGrace(_patLookG)) patting = true;   // a short pause in the stroking doesn't turn the view away
            _patLook = Mathf.MoveTowards(_patLook, patting ? 1f : 0f, Time.deltaTime * (patting ? 0.6f : 0.5f));
            // Changing what you touch (face/head, a menu closing…) eases over too, never jumps.
            _patAngle = Mathf.MoveTowards(_patAngle, _patAngleTarget, Time.deltaTime * 0.5f);
            _patZoomW = Mathf.MoveTowards(_patZoomW, _patZoomTarget, Time.deltaTime * 0.5f);
            if (_patLook <= 0f) _patLookG = null;

            // Foot massage: while you rub her sole, a glance down toward her toes.
            bool rubbing = _strokeG != null && _strokeFoot && Plugin_Active.Poses.TryGetValue(_strokeG, out Pose fp) && fp == Pose.Massage;
            if (rubbing) { _footLookG = _strokeG; _footLookLeft = _footLeft; }
            _footLook = Mathf.MoveTowards(_footLook, rubbing ? 1f : 0f, Time.deltaTime * 0.5f);
            if (_footLook <= 0f) _footLookG = null;
            _footSide = Mathf.MoveTowards(_footSide, _footLookLeft ? 1f : 0f, Time.deltaTime * 0.7f);
            if (_footLook > 0f)
            {
                var cam = Camera.main;
                if (cam != null)
                {
                    Vector3 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector3(Screen.width / 2f, Screen.height / 2f) : Input.mousePosition;
                    Vector3 d = cam.ScreenPointToRay(mouse).direction;   // the plain view: the sway follows your hand, not itself
                    _footSwayDir = _footSwayDir.sqrMagnitude < 0.5f ? d : Vector3.Slerp(_footSwayDir, d, Time.deltaTime * 1.5f).normalized;
                }
            }
            else _footSwayDir = Vector3.zero;
            if (!Input.GetMouseButton(0) || !Input.GetMouseButton(1)) _swayMid = false;
            float swayTo = _swayMid ? 0.5f : _peekLeft ? 1f : 0f;
            _swaySide = PeekWeight() <= 0f ? swayTo : Mathf.MoveTowards(_swaySide, swayTo, Time.deltaTime * 0.8f);
        }

        private Giantess _footLookG;
        private bool _footLookLeft;
        private float _footLook, _footSide;
        private Vector3 _footSwayDir;
        private const float FootSwayAngle = 0.15f;
        private const float FootLookAngle = 0.21f;

        private static bool ToesPos(Giantess g, bool left, out Vector3 p)
        {
            p = default;
            var anim = g?.animator; if (anim == null) return false;
            var t = anim.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes) ?? anim.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            if (t == null) return false;
            p = t.position; return true;
        }

        private static bool HeadTop(Giantess g, out Vector3 p)
        {
            p = default;
            var anim = g?.animator;
            var head = anim != null ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
            var neck = anim != null ? anim.GetBoneTransform(HumanBodyBones.Neck) : null;
            var eyes = MeshPick.Eyes(g);
            if (head == null || eyes.Length < 2) return false;
            Vector3 up = neck != null ? (head.position - neck.position).normalized : Vector3.up;
            p = head.position + up * Vector3.Distance(eyes[0].transform.position, eyes[1].transform.position) * 3f;
            return true;
        }
    }
}
