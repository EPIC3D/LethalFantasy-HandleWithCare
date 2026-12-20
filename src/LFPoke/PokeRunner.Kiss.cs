using System.Collections;
using UnityEngine;

namespace LFPoke
{
    public partial class PokeRunner
    {
        // ---------------------------------------------------------------- her mouth and your hand (free roam, lobby)
        // Your hand on her lips: she opens her mouth slowly while you hold it there. Venture in (fully open, a moment
        // longer) and she closes it on your hand with a smug look – stuck like a noodle, she slurps you in close for a
        // few seconds, then lets go. Her breath fogs the view, it's wet for a while, and she has a word about it.
        private enum KissPhase { None, Open, Trap, Out }
        private KissPhase _kiss;
        private Giantess _kissG;
        private float _kissK, _kissAt, _kissFullAt = -1f, _kissFogUntil;
        private Vector3 _kissFrom;
        private bool _kissShapeOn, _kissChu, _kissWasNear;
        private int _kissPasses; private float _kissPassAt, _kissAwayAt = -1f;
        private const int KissPasses = 3; private const float KissPassWindow = 4f;
        private float _kissOnLips, _kissLipsLogAt; private Vector2 _kissMouse;
        private const float KissLipsTime = 2.5f;   // caressing her lips this long (moving on them) – then she opens up
        private float _kissWide = 0.3f;   // lips just part (wide only for the "Aah~" as she lets go)
        private const float KissOpenTime = 1.6f, KissVenture = 1.2f, KissTrapTime = 5.5f, KissPullTime = 1.8f, KissPullFrom = 0.8f;

        /// <summary>She holds your hand in her mouth: the 3D hands stay on it, button or not.</summary>
        private bool KissHandsHeld => _kiss == KissPhase.Trap && _kissG != null && !KissHandGone;
        /// <summary>Sucked in: your hand is gone into her mouth (not drawn) till she lets go.</summary>
        // held until you struggle free (clicks); meanwhile two more slurps, deeper each time
        // each struggle (click) only makes it worse, three clicks a step: pulled in by thirds, then turned 60 -> 90 -> 120°, then free
        private const int KissStep = 3, KissStruggle = 12; private const float KissMaxHold = 90f;
        private bool _kissFirstGulp; private float _kissSisterUntil; private float _kissGulpAt = -1f; private float _kissChuAt = -1f, _kissDipAt = -10f; private int _kissClicks; private Vector2 _kissLook; private float _kissPullU;
        private float KissPullWant => 0.5f + 0.5f * Mathf.Clamp(_kissClicks - (Time.time - _kissDipAt < 0.5f ? 1 : 0), 0, KissStep) / KissStep;   // (each step after your wriggle back)   // half way at once, the rest by struggling
        private float KissYawWant => _kissClicks >= 10 ? 120f : _kissClicks >= 8 ? 90f : _kissClicks >= 6 ? 60f : 0f;   // once turning, two clicks a step
        private float KissPan => Mathf.Clamp01(_kissYaw / 120f) * 0.85f;   // her mouth is where your view turned from: your right ear
        private bool KissHandGone => _kiss == KissPhase.Trap && Time.time - _kissAt > KissPullFrom;
        /// <summary>Nobody talks while her lips are busy (and until her mouth has closed again).</summary>
        internal static bool KissQuiet;
        private static bool _kissSaying;

        /// <summary>How far into her mouth the hand goes (fraction of mouth → head bone), or -1: not at all.</summary>
        private float KissHandDepth(Giantess g)
        {
            if (g == null || g != _kissG) return -1f;
            if (_kiss == KissPhase.Open) return 0.05f + 0.45f * Mathf.SmoothStep(0f, 1f, _kissK);   // slides in as she opens
            if (_kiss == KissPhase.Trap) return 0.5f;
            return -1f;
        }

        private static readonly System.Collections.Generic.Dictionary<CharacterType, Lines.Line[]> KissTrapLines = new System.Collections.Generic.Dictionary<CharacterType, Lines.Line[]>
        {
            { CharacterType.Akipo, new[] { RL("AKIPO_DIALOGUE_CRUCIBLE_GRAB_15", DialogueExpression.Smug) } },
            { CharacterType.RedTwin, new[] { RL("REDTWIN_DIALOGUE_HOUSE_ARRIVE_REPEAT_4_3", DialogueExpression.Smug) } },
            { CharacterType.BlueTwin, new[] { RL("BLUETWIN_DIALOGUE_IDLE_CRUCIBLE_HINT_3_1", DialogueExpression.Smug) } },
        };
        private static readonly System.Collections.Generic.Dictionary<CharacterType, Lines.Line[]> KissAfterLines = new System.Collections.Generic.Dictionary<CharacterType, Lines.Line[]>
        {
            { CharacterType.Akipo, new[] { RL("AKIPO_DIALOGUE_GROW_END_46_1", DialogueExpression.Glowing), RL("AKIPO_DIALOGUE_CRUCIBLE_EAT_4", DialogueExpression.Laugh) } },
            { CharacterType.RedTwin, new[] { RL("REDTWIN_DIALOGUE_ENDGAME_CHASE_GREAT_RESULT_2_1", DialogueExpression.Smug), RL("REDTWIN_DIALOGUE_HOUSE_ARRIVE_REPEAT_1_2", DialogueExpression.Laugh) } },
            { CharacterType.BlueTwin, new[] { RL("BLUETWIN_DIALOGUE_CRUCIBLE_NEARLYFULL_5_1", DialogueExpression.Smug), RL("BLUETWIN_DIALOGUE_CRUCIBLE_EAT_4", DialogueExpression.Glowing) } },
        };

        // the other twin, watching (the one with you doesn't talk: her mouth is busy)
        private static readonly System.Collections.Generic.Dictionary<CharacterType, Lines.Line[]> KissSisterLines = new System.Collections.Generic.Dictionary<CharacterType, Lines.Line[]>
        {
            { CharacterType.RedTwin, new[] { RL("REDTWIN_DIALOGUE_HOUSE_IDLE_5", DialogueExpression.Happy), RL("BLUETWIN_DIALOGUE_GROW_END_7_R", DialogueExpression.Smug) } },
            { CharacterType.BlueTwin, new[] { RL("BLUETWIN_DIALOGUE_HOUSE_DEATH_SUCCESS_1_1", DialogueExpression.Frustrated), RL("BLUETWIN_DIALOGUE_ENDGAME_CHASE_GREAT_RESULT_2_1", DialogueExpression.Shocked), RL("BLUETWIN_DIALOGUE_HOUSE_START_2_2", DialogueExpression.Smug) } },
        };
        private void KissSisterSays(Giantess g)
        {
            var ch = g?.dialogue != null ? g.dialogue.character : CharacterType.Akipo;
            if (ch != CharacterType.RedTwin && ch != CharacterType.BlueTwin) return;
            var other = ch == CharacterType.RedTwin ? CharacterType.BlueTwin : CharacterType.RedTwin;
            foreach (var x in AllGiantesses()) if (x != null && x != g && x.dialogue != null && x.dialogue.character == other) { KissSay(x, KissSisterLines); _kissSisterUntil = Time.time + 6f; return; }
        }

        // your own words, as comic bubbles (you have no voice in the game)
        private int _kissBubbleN; private string _kissBubbleText; private float _kissBubbleAt = -10f;
        private void KissBubble(Giantess g, int i)
        {
            if (i < _kissBubbleN) return;
            _kissBubbleN = i + 1;
            var ch = g?.dialogue != null ? g.dialogue.character : CharacterType.Akipo;
            string n = ch == CharacterType.RedTwin ? "Solana" : ch == CharacterType.BlueTwin ? "Selena" : "Akipo";
            string s0 = n.Substring(0, 2);
            switch (i)
            {
                case 0: _kissBubbleText = $"Umm {n}? Why are you not letting me go?"; break;
                case 1: _kissBubbleText = "Is.. is she sucking me in?"; break;
                case 2: _kissBubbleText = $"{s0}-{n}, you're pulling me too.. close!"; break;
                default: _kissBubbleText = "I~I'm sorry!"; break;
            }
            _kissBubbleAt = Time.time;
            ShowKissBubble(g, _kissBubbleText);
        }
        // the game's own answer bubble (as in Manabound): only the text is ours; any click just closes it
        private float _kissRudeAt = -99f;
        private bool _pbOn; private float _pbClosedAt = -10f;
        private bool KissWaitsForYou => _pbOn || Time.time - _pbClosedAt < 0.2f;   // your bubble is up: the scene waits for your click
        private void ShowKissBubble(Giantess g, string text)
        {
            var p = DialoguePromptManager.Instance;
            if (p == null || g == null) return;
            try
            {
                p.RestartDialogue();
                p.AddDialogue(text, () => { p.DisableDialogue(); _pbOn = false; _pbClosedAt = Time.time; Log.LogInfo("[Kiss] you: " + text); });
                p.ShowDialogue(g);
                _pbOn = true;
            }
            catch (System.Exception e) { LogOnceErr("KissBubble", e); }
        }

        private void UpdateKissBubble()
        {
            if (_pbOn && _kiss != KissPhase.Trap)   // (the scene ended some other way)
            {
                _pbOn = false;
                try { DialoguePromptManager.Instance?.DisableDialogue(); } catch { }
            }
        }

        private void KissFleshSound()
        {
            if (_clips.TryGetValue(FootKey, out var files) && files.Count > 0)
            {
                if (_panAudio == null) { _panAudio = gameObject.AddComponent<AudioSource>(); _panAudio.playOnAwake = false; _panAudio.spatialBlend = 0f; }
                { _panAudio.panStereo = KissPan; _panAudio.pitch = Random.Range(0.92f, 1.08f); _panAudio.PlayOneShot(files[Random.Range(0, files.Count)], _touchVolume.Value); }
                return;
            }
            if (System.Enum.TryParse((_footSound.Value ?? "").Trim(), true, out SoundType st) && st != SoundType.None)
                PlayGameSoundPitch(st, 1f, Random.Range(0.85f, 0.95f), -1, KissPan);
        }

        private void KissSay(Giantess g, System.Collections.Generic.Dictionary<CharacterType, Lines.Line[]> table)
        {
            var dm = DialogueManager.Instance;
            if (!_talk.Value || dm == null || g == null || g.dialogue == null || !table.TryGetValue(g.dialogue.character, out var set) || set.Length == 0) return;
            if (!_talkHidden.Value && !DialogueVisible(dm)) return;
            var l = set[Random.Range(0, set.Length)];
            dm.InterruptCurrentDialogue();
            bool q = KissQuiet; KissQuiet = false;
            try { dm.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, l.expression, l.key)); } finally { KissQuiet = q; }
            _nextTalk = Time.time + _talkCooldown.Value;
            Log.LogInfo($"[Kiss] {g.dialogue.character}: {l.key}");
        }

        /// <summary>Help aiming: your cursor near her mouth on the screen (within about her eyes' distance) counts as on it.</summary>
        private float _kissNearLogAt;
        private float _kissNearK = 99f;
        private bool KissNearMouth(Giantess g)
        {
            _kissNearK = 99f;
            var cam = Camera.main; var an = g != null ? g.animator : null;
            if (cam == null || an == null || !MeshPick.MouthPoint(g, out var mp)) return false;
            var ey = MeshPick.Eyes(g);   // (the twins have no humanoid eye bones: the game's own eye objects)
            if (ey.Length < 2 || ey[0] == null || ey[1] == null) return false;
            Vector3 m = cam.WorldToScreenPoint(mp), a = cam.WorldToScreenPoint(ey[0].transform.position), b = cam.WorldToScreenPoint(ey[1].transform.position);
            if (m.z <= 0f) return false;
            Vector2 mouse = Cursor.lockState == CursorLockMode.Locked ? new Vector2(Screen.width / 2f, Screen.height / 2f) : (Vector2)Input.mousePosition;
            float sep = Vector2.Distance(a, b);
            Vector2 d = mouse - (Vector2)m;
            float k = sep > 1f ? new Vector2(d.x / 1.1f, d.y / 0.55f).magnitude / sep : 99f;   // (0.4 → about 0.45 wide, 0.22 tall: her lips)
            if (_debug.Value && Time.time >= _kissNearLogAt) { _kissNearLogAt = Time.time + 1f; Log.LogInfo($"[Kiss] cursor {k:0.00} eye-widths from her lips (zone 0.40), passes {_kissPasses}"); }
            _kissNearK = k;
            return k < 0.4f;   // wider than tall, like her mouth
        }

        /// <summary>Every frame (before the stroke): the mouth scene's steps.</summary>
        private void UpdateKiss()
        {
            var g = _kissG; float now = Time.time; DebugOn = _debug.Value;
            Safe("KissBubble", UpdateKissBubble);
            KissQuiet = _kiss != KissPhase.None && !_kissSaying;
            if (KissQuiet && now >= _kissSisterUntil)   // (her sister's word is let through)
            {
                // nothing left over either: what was queued or is being said stops (her mouth would move)
                try { var dm = DialogueManager.Instance; if (dm != null) { dm.textSequence?.Clear(); if (dm.IsInProgress) dm.InterruptCurrentDialogue(); } } catch { }
            }
            if (_kiss != KissPhase.None && (g == null || !InLobbyNow)) { KissReset(); return; }
            bool free = g != null ? Plugin_Active.Poses.TryGetValue(g, out Pose p) && p == Pose.Free : false;
            // stroking her face (free roam, button held)
            bool onFace = _strokeG != null && _strokeFace && _tapKind != BodyPart.Eye && Input.GetMouseButton(0) && !_mouthOpen && !_eating && InLobbyNow
                          && Plugin_Active.Poses.TryGetValue(_strokeG, out Pose sp) && sp == Pose.Free;
            // ...and your hand has gone over her lips a few times: then she opens up (and your hand slips in)
            // ...and your hand has caressed her lips a while (moving on them): then she opens up (and your hand slips in)
            if (_kiss == KissPhase.None)
            {
                // only the twins (Akipo can't be tested in this scene)
                var sc = _strokeG?.dialogue != null ? _strokeG.dialogue.character : CharacterType.None;
                if (sc != CharacterType.RedTwin && sc != CharacterType.BlueTwin) onFace = false;
                bool near = onFace && KissNearMouth(_strokeG);
                Vector2 mouse = Input.mousePosition; bool moving = (mouse - _kissMouse).sqrMagnitude > 4f || Cursor.lockState == CursorLockMode.Locked; _kissMouse = mouse;
                if (near && moving) _kissOnLips += Time.deltaTime;
                else _kissOnLips = Mathf.Max(0f, _kissOnLips - Time.deltaTime * (onFace ? 0.25f : 1f));   // off her lips: it fades (slowly while you're still on her face)
                if (_debug.Value && near && Time.time >= _kissLipsLogAt) { _kissLipsLogAt = Time.time + 0.5f; Log.LogInfo($"[Kiss] on her lips {_kissOnLips:0.0}/{KissLipsTime:0.0} s"); }
            }
            bool onMouth = onFace && (_kiss != KissPhase.None || _kissOnLips >= KissLipsTime);
            switch (_kiss)
            {
                case KissPhase.None:
                    if (onMouth && !Fond(_strokeG))   // not fond of you: your hand on her lips only annoys her – and she pushes you off
                    {
                        _kissOnLips = 0f; if (Time.time - _kissRudeAt > 1.5f) { _kissRudeAt = Time.time; var rg = _strokeG; if (RudeStrike(rg, "lips")) FlickAway(rg, "lips"); }   // as with her thighs: a warning first, again and she pushes you off   // each moment on her lips: a mouth poke (shared mood, warnings on her face); mad: off you go
                        break;
                    }
                    if (onMouth) { _kissOnLips = 0f; try { DialogueManager.Instance?.InterruptCurrentDialogue(); } catch { } _kissWide = 0.3f; _kissG = _strokeG; _kiss = KissPhase.Open; _kissFullAt = -1f; KissLogBetween(_kissG); }
                    break;
                case KissPhase.Open:
                    if (!onMouth || _strokeG != g) { _kiss = KissPhase.Out; break; }
                    // your hand wandered off her mouth (down her chin, her neck): she lets it go on
                    KissNearMouth(g);
                    if (_kissNearK > 1.0f) { if (_kissAwayAt < 0f) _kissAwayAt = now; else if (now - _kissAwayAt > 0.4f) { _kiss = KissPhase.Out; _kissWide = 0.8f; break; } } else _kissAwayAt = -1f;
                    _kissK = Mathf.MoveTowards(_kissK, 1f, Time.deltaTime / KissOpenTime);   // slowly, while your hand stays there
                    HoldFidgets(g); MarkBusy(g);
                    if (_kissK > 0.2f) _strokeMoved = true;   // a held touch, not a poke: letting go is no mouth poke
                    if (_kissK >= 1f) { if (_kissFullAt < 0f) _kissFullAt = now; if (now - _kissFullAt > KissVenture) StartKissTrap(g); }
                    break;
                case KissPhase.Trap:
                {
                    if (!free) { EndKissTrap(g, false); break; }
                    float t = now - _kissAt;
                    _kissK = Mathf.Lerp(1f, 0.22f, Mathf.SmoothStep(0f, 1f, t / 0.9f));   // lips close on your hand
                    HoldFidgets(g); MarkBusy(g);
                    _solidOffUntil = now + 0.5f;   // pulled in: her body doesn't push back
                    try { g.expressionManager.eyeOverride.SetBehaviour(ExpressionEnum.Smug); } catch { }
                    if (t > KissPullFrom && !_pbOn) { _kissPullU = Mathf.Lerp(_kissPullU, KissPullWant, 1f - Mathf.Exp(-2.2f * Time.deltaTime)); if (KissPullWant - _kissPullU < 0.003f) _kissPullU = KissPullWant; }   // eased, no jerks
                    if (_kissBubbleN < 2 && _kissPullU > 0.45f) KissBubble(g, 1);   // half way in
                    if (_kissGulpAt > 0f && now >= _kissGulpAt) { _kissGulpAt = -1f; PlayGameSoundPitch(SoundType.ItemDrink, 0.5f, Random.Range(1.5f, 1.75f), -1, KissPan); }   // she sucks you back in: a gulp
                    if (!_kissFirstGulp && t > KissPullFrom) { _kissFirstGulp = true; PlayGameSoundPitch(SoundType.ItemDrink, 0.55f, 1.55f, -1, KissPan); }
                    if (_kissPullU >= 0.98f && _kissChuAt < 0f) _kissChuAt = now;
                    if (!_kissChu && _kissChuAt >= 0f && now - _kissChuAt > 0.4f) { _kissChu = true; KissLogBetween(g); KissBubble(g, 2); PlayGameSoundPitch(SoundType.ItemDrink, 0.9f, 1.7f, -1, KissPan); Log.LogInfo("[Kiss] chu~"); }   // pressed against her lips: a kiss
                    if (t > KissPullFrom && !KissWaitsForYou && (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1)))
                    {
                        _kissClicks++; _kissDipAt = now; _kissGulpAt = now + 0.5f;
                        if (_kissClicks == 8) KissBubble(g, 3);   // in the middle of it: an apology   // you wriggle back a little – she sucks you in again, further than you got
                        KissFleshSound();   // wriggling against her lips: the same flesh sound as touching her legs / feet
                        if (_kissClicks == KissStruggle / 2) KissSisterSays(g);   // half way: her sister has a word
                        Log.LogInfo($"[Kiss] struggle {_kissClicks}/{KissStruggle}");
                    }
                    // a little look around (max 15°), your own mouse – the game's look stays locked
                    _kissLook += new Vector2(Input.GetAxis("Mouse X"), -Input.GetAxis("Mouse Y")) * 1.5f;
                    _kissLook = Vector2.ClampMagnitude(_kissLook, 15f);
                    if (_kissClicks >= KissStruggle || t > KissMaxHold) EndKissTrap(g, true);
                    break;
                }
                case KissPhase.Out:
                    _kissK = Mathf.MoveTowards(_kissK, 0f, Time.deltaTime / 1.2f);
                    if (onMouth && _strokeG == g && _kissWide < 0.5f) { _kiss = KissPhase.Open; _kissFullAt = -1f; break; }   // back on her lips
                    if (_kissK <= 0f) { _kiss = KissPhase.None; _kissG = null; }
                    break;
            }
        }

        private void StartKissTrap(Giantess g)
        {
            _kiss = KissPhase.Trap; _kissAt = Time.time; _strokeMoved = true; _kissChu = false; _kissBubbleN = 0; _kissFirstGulp = false; _kissGulpAt = -1f; _kissChuAt = -1f; _kissPullU = 0f; _kissClicks = 0; _kissYaw = 0f; _kissLook = Vector2.zero;
            KissIgnoreHer(g, true); KissLookLock(true);
            var pl = PlayerDriver.LocalPlayer;
            _kissFrom = pl != null ? (_kissSitW > 0f ? _kissPin : pl.transform.position) : Vector3.zero;
            try { g.expressionManager.eyeOverride.SetBehaviour(ExpressionEnum.Smug); } catch { }
            if (_breathOn.Value) PlayOptional(BreathKey);
            // (no line now: her face does the talking)
            KissBubble(g, 0);
            Log.LogInfo($"[Kiss] {g.dialogue?.character}: got your hand");
        }

        private void EndKissTrap(Giantess g, bool said)
        {
            _kiss = KissPhase.Out; _kissK = 1f; _kissWide = 0.8f;   // "Aah~": her mouth opens wide as she lets go
            KissIgnoreHer(g, false); KissLookLock(false);
            _slime = 1f; _slimeAt = Time.time; _kissFogUntil = Time.time + 7f;
            try { g.expressionManager.eyeOverride.ClearBehaviour(); } catch { }
            PlayGameSoundPitch(SoundType.ItemDrink, 0.8f, 1.25f, -1, KissPan);
            if (said) StartCoroutine(KissAfter(g));
            Log.LogInfo($"[Kiss] {g.dialogue?.character}: let go");
        }

        private IEnumerator KissAfter(Giantess g)
        {
            float until = Time.time + 6f;
            while (_kiss != KissPhase.None && Time.time < until) yield return null;   // her mouth closed first: then she talks
            yield return new WaitForSeconds(1.0f);   // you're free again, her mouth is closed: only now a word about it
            if (g != null && _kiss == KissPhase.None) KissSay(g, KissAfterLines);
        }

        private void KissReset()
        {
            KissIgnoreHer(null, false); KissLookLock(false);
            if (_kissG != null) try { _kissG.expressionManager.eyeOverride.ClearBehaviour(); } catch { }
            _kiss = KissPhase.None; _kissK = 0f; _kissG = null;
        }

        /// <summary>Where the palms rest inside her mouth: past her lips (along your view), a little down onto her tongue;
        /// the normal is her head's up (palms down on it).</summary>
        private static bool KissLip(Giantess g, out Vector3 p) => MeshPick.MouthPoint(g, out p);   // (her lips, from her face mesh)

        // Pulled in: the player's own collider must not bump into hers (the game's movement would push you back out).
        private readonly System.Collections.Generic.List<Collider> _kissIgnored = new System.Collections.Generic.List<Collider>();
        private void KissIgnoreHer(Giantess g, bool on)
        {
            Collider me = null;
            try { me = PlayerDriver.LocalPlayer?.controller?.m_CharacterController; } catch { }
            if (on)
            {
                if (me == null || g == null) return;
                // only her head (above the neck): you may be standing on her chest – that stays solid
                var an = g.animator;
                var neck = an != null ? an.GetBoneTransform(HumanBodyBones.Neck) : null; var head = an != null ? an.GetBoneTransform(HumanBodyBones.Head) : null;
                if (neck == null || head == null) return;
                Vector3 up = (head.position - neck.position).normalized;
                foreach (var c in g.GetComponentsInChildren<Collider>(true))
                {
                    if (c == null || c == me || c.isTrigger || c.name == "Head Collider") continue;   // (that one is handled by the solid body: off in free roam)
                    if (Vector3.Dot(c.bounds.min - neck.position, up) < 0f) continue;   // reaches below her neck: body / chest
                    Physics.IgnoreCollision(me, c, true); _kissIgnored.Add(c);
                }
                if (_debug.Value) Log.LogInfo($"[Kiss] ignoring {_kissIgnored.Count} of her colliders");
            }
            else
            {
                if (me != null) foreach (var c in _kissIgnored) if (c != null) Physics.IgnoreCollision(me, c, false);
                _kissIgnored.Clear();
            }
        }

        // Held by her lips: your view stays where she has you (the mouse doesn't turn it).
        private float _kissSens = -1f; private PlayerDriver _kissSensPl;
        private void KissLookLock(bool on)
        {
            var pl = PlayerDriver.LocalPlayer;
            if (on) { if (pl != null && _kissSens < 0f) { _kissSensPl = pl; _kissSens = pl.sensitivityMultiplier; pl.sensitivityMultiplier = 0f; } }
            else { if (_kissSensPl != null && _kissSens >= 0f) _kissSensPl.sensitivityMultiplier = _kissSens; _kissSens = -1f; _kissSensPl = null; }
        }

        /// <summary>Debug: what stands between your view and her lips (what keeps you away from her face).</summary>
        private void KissLogBetween(Giantess g)
        {
            var cam = Camera.main;
            if (!_debug.Value || cam == null || !KissLip(g, out var lip)) return;
            Vector3 o = cam.transform.position, d = lip - o;
            var hits = Physics.RaycastAll(o, d.normalized, d.magnitude, ~0, QueryTriggerInteraction.Collide);
            var sb = new System.Text.StringBuilder();
            foreach (var h in hits) sb.Append($"{h.collider.name} ({h.collider.GetType().Name}, layer {h.collider.gameObject.layer}, trigger {h.collider.isTrigger}, at {h.distance:0.00}) ");
            Log.LogInfo($"[Kiss] view {d.magnitude:0.00} from her lips; in between: {(hits.Length == 0 ? "nothing" : sb.ToString())}");
        }

        private bool KissTongue(Giantess g, Camera cam, out Vector3 p, out Vector3 n)
        {
            p = n = Vector3.zero;
            float depth = KissHandDepth(g);
            var hd = g?.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (depth < 0f || hd == null || cam == null || !KissLip(g, out var mth)) return false;
            Vector3 up = hd.up;   // her head's up
            float size = Vector3.Distance(hd.position, mth);
            Vector3 into = Vector3.ProjectOnPlane(mth - cam.transform.position, up);
            if (into.sqrMagnitude < 1e-8f) into = -Vector3.ProjectOnPlane(cam.transform.forward, up);
            into.Normalize();
            p = mth + into * size * 0.6f * depth - up * size * 0.05f * depth;   // deeper and a touch lower: on her tongue
            n = up;
            return true;
        }

        /// <summary>Slurped in like a noodle: the pull starts slow, then speeds up, until your view is right at her
        /// lips; held there a moment, till she lets go.</summary>
        private const float KissPullShare = 0.5f;   // you're pulled only half the way to her lips (all of it went into her face)
        private Vector3 _kissPullTo, _kissPullSm; private bool _kissPullSmOn;
        private void KissPull(Giantess g, float t)
        {
            var pl = PlayerDriver.LocalPlayer; var cam = Camera.main;
            if (pl == null) return;
            if (t < KissPullFrom) { _kissPullTo = Vector3.zero; _kissPullSmOn = false; pl.Warp(_kissFrom); ZeroFall(pl); return; }   // lips closing first: you're held where you were caught   // lips closing first
            // every frame, at her lips as they are now (her head turns and sways): your eye ends just at them
            if (cam == null || !KissLip(g, out var mp)) return;
            Vector3 eyeOff = cam.transform.position - pl.transform.position;
            Vector3 eyeFrom = _kissFrom + eyeOff, d = mp - eyeFrom;
            float keep = d.magnitude * 0.15f; 
            try { var cc = pl.controller.m_CharacterController; keep = cc.radius * pl.transform.lossyScale.x * 0.6f; } catch { }
            mp += Vector3.up * keep * 1.5f;   // your eye a little above her lips, not under them
            d = mp - eyeFrom;
            _kissPullTo = _kissFrom + d * Mathf.Clamp01(1f - keep / Mathf.Max(1e-3f, d.magnitude));
            // her head sways (and turns to you): the spot you're held at follows it smoothly, not every twitch
            if (_kissPullSmOn) _kissPullTo = Vector3.Lerp(_kissPullSm, _kissPullTo, 1f - Mathf.Exp(-5f * Time.deltaTime));
            _kissPullSm = _kissPullTo; _kissPullSmOn = true;
            float u = _kissPullU; Vector3 wriggle = Vector3.zero;
            // a struggle: you get a little away, then she sucks you back in (a bit past, then settles)
            float dt = Time.time - _kissDipAt;
            if (dt < 3.2f && d.sqrMagnitude > 1e-8f)
            {
                var hd = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null;
                float size = hd != null ? Vector3.Distance(hd.position, mp) : d.magnitude * 0.2f;
                float sh = -(1f - Mathf.Exp(-6f * dt)) * Mathf.Exp(-1.9f * dt) * Mathf.Cos(2.5f * dt) * Mathf.Clamp01((3.2f - dt) / 0.7f);   // out, then in past the rest point
                wriggle = d.normalized * size * 0.08f * sh * (sh > 0f ? 0.5f : 1f);   // (in past it only a little: no sinking into her)
            }
            pl.Warp(Vector3.LerpUnclamped(_kissFrom, _kissPullTo, Mathf.Clamp(u, 0f, 1f) * KissPullShare) + wriggle);   // (the game's own move: its character motor keeps it)
            ZeroFall(pl);
        }

        /// <summary>Her head through the scene: her lips turned to you – a head tipped back (Red) comes upright.</summary>
        private float _kissHeadW;
        private void ApplyKissHead()
        {
            var g = _kissG ?? _kissHeadG;
            _kissHeadW = Mathf.MoveTowards(_kissHeadW, _kiss != KissPhase.None ? 1f : 0f, Time.deltaTime * 1.5f);
            if (_kiss != KissPhase.None) _kissHeadG = g;
            if (_kissHeadW <= 0f || g == null) { if (_kissHeadW <= 0f) _kissHeadG = null; return; }
            try
            {
                var cam = Camera.main; var an = g.animator;
                var head = an != null ? an.GetBoneTransform(HumanBodyBones.Head) : null;
                if (cam == null || head == null) return;
                // Blue sits leaning forward (Red leans back a little): for this she sits up like her sister
                if (!MeshPick.MouthPoint(g, out var lip)) return;
                Vector3 toLip = lip - head.position, toCam = cam.transform.position - head.position;
                if (toLip.sqrMagnitude < 1e-8f || toCam.sqrMagnitude < 1e-8f) return;
                Quaternion turn = Quaternion.FromToRotation(toLip.normalized, toCam.normalized);
                turn.ToAngleAxis(out float ang, out var ax);
                if (ang > 180f) ang -= 360f;
                ang = Mathf.Clamp(ang, -45f, 45f) * 0.8f * Mathf.SmoothStep(0f, 1f, _kissHeadW);
                head.rotation = Quaternion.AngleAxis(ang, ax) * head.rotation;
            }
            catch { }
            if (_kiss == KissPhase.Trap && g == _kissG) KissPull(g, Time.time - _kissAt);   // after her head has turned: aim at her lips as they are
        }
        private Giantess _kissHeadG;

        private float _kissSitW; private Vector3 _kissPin;
        private void KissSitUp(Giantess g, Animator an, Transform head)
        {
            // already while her lips open – and you're held where you stand meanwhile (her breasts move out from under you)
            bool on = _kiss == KissPhase.Open || _kiss == KissPhase.Trap;
            var pl = PlayerDriver.LocalPlayer;
            if (on && _kissSitW <= 0f && pl != null) _kissPin = pl.transform.position;
            _kissSitW = Mathf.MoveTowards(_kissSitW, on ? 1f : 0f, Time.deltaTime / 1.2f);
            if (_kissSitW <= 0f) return;
            if (_kiss == KissPhase.Open && pl != null) { pl.Warp(_kissPin); ZeroFall(pl); }
            var spine = an.GetBoneTransform(HumanBodyBones.Spine);
            if (spine == null) return;
            Vector3 cur = head.position - spine.position;
            Vector3 want = Vector3.up - g.transform.forward * 0.15f;   // upright, a touch back (like Red)
            Quaternion q = Quaternion.FromToRotation(cur, want);
            q.ToAngleAxis(out float ang, out var ax);
            if (ang > 180f) ang -= 360f;
            ang = Mathf.Clamp(ang, -35f, 35f) * Mathf.SmoothStep(0f, 1f, _kissSitW);
            spine.rotation = Quaternion.AngleAxis(ang, ax) * spine.rotation;
        }

        /// <summary>Sucked in to the shoulder: your view tips to the side as your arm goes in (the comic's last panels).</summary>
        private float _kissViewW, _kissYaw;
        private bool KissView(ref Quaternion rot)
        {
            float want = 0f;
            if (_kiss == KissPhase.Trap) want = _kissPullU > 0f ? 1f : 0f;
            _kissViewW = want > _kissViewW ? want : Mathf.MoveTowards(_kissViewW, want, Time.deltaTime / 0.7f);
            if (_kissViewW <= 0f) return false;
            float w = _kissViewW;
            float t = Time.time - _kissAt;
            if (_kiss == KissPhase.Trap) _kissYaw = Mathf.MoveTowards(_kissYaw, KissYawWant, Time.deltaTime * 40f);   // pulled in straight, then 60 -> 90 -> 120° (kept while it eases back)
            else _kissLook = Vector2.MoveTowards(_kissLook, Vector2.zero, Time.deltaTime * 20f);
            float yaw = _kissYaw;
            float tip = Mathf.Clamp01(yaw / 60f) * w;
            rot = rot * Quaternion.Euler(4f * tip + _kissLook.y, -(yaw * w) + _kissLook.x, -10f * tip);   // turned to the left (she pulls your right arm), head tipped a little: sucked in to the shoulder
            return true;
        }

        /// <summary>Before render: her mouth-open shape, softer than the mouth scene's.</summary>
        private void ApplyKissMouth()
        {
            var g = _kissG;
            if (g == null || _kissK <= 0f)
            {
                if (_kissShapeOn && g != null) foreach (var (r, idx) in MouthShapes(g)) if (r != null) r.SetBlendShapeWeight(idx, 0f);
                if (g == null || _kissK <= 0f) _kissShapeOn = false;
                return;
            }
            float k = Mathf.SmoothStep(0f, 1f, _kissK);
            foreach (var (r, idx) in MouthShapes(g))
                if (r != null) { r.SetBlendShapeWeight(idx, MouthWeight(r.sharedMesh.GetBlendShapeName(idx)) * _kissWide * k); _kissShapeOn = true; }
        }

        /// <summary>Her breath on the view: while she holds you close, and fading after she lets go.</summary>
        private void DrawKissFog()
        {
            float now = Time.time, a = 0f;
            if (_kiss == KissPhase.Trap) a = 0.3f * Mathf.SmoothStep(0f, 1f, (now - _kissAt) / 1.2f);
            else if (now < _kissFogUntil) a = 0.3f * Mathf.Clamp01((_kissFogUntil - now) / 4f);
            if (a <= 0f) return;
            _fogTex ??= MakeFog();
            float breath = 0.55f + 0.45f * Mathf.Sin(now * 2f * Mathf.PI / 3.2f);
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, a * breath);
            ODraw(new Rect(0, 0, Screen.width, Screen.height), _fogTex, ScaleMode.StretchToFill);
            GUI.color = old;
        }

        /// <summary>Turned far into her (90°, 120°): her cheek closes in from the bottom right corner, like the nest.</summary>
        private void DrawKissCorner()
        {
            float k = Mathf.Clamp01((_kissYaw - 60f) / 60f) * _kissViewW;   // 90°: half, 120°: full
            if (k <= 0.002f) return;
            _nestBlob ??= NestBlob();
            var old = GUI.color;
            float size = Screen.height * (1.3f + 2.2f * Mathf.SmoothStep(0f, 1f, k));
            GUI.color = new Color(0.10f, 0.05f, 0.045f, Mathf.Clamp01(k * 2f));
            ODraw(new Rect(Screen.width - size * 0.5f, Screen.height - size * 0.5f, size, size), _nestBlob);
            GUI.color = old;
        }
    }
}
