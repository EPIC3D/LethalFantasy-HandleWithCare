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
        // ---------------------------------------------------------------- punishment (instead of closing the game)

        private float _punishReadySince = -1f;

        /// <summary>The lobby is back: wait until you stand in it for a moment, then she punishes you.</summary>
        private void TryStartPunish()
        {
            var setup = SetupManager.Instance; var player = PlayerDriver.LocalPlayer;
            bool ready = setup != null && setup.isLobby && !SceneLoader.InSceneTransition && player != null && !player.killed;
            if (!ready) { _punishReadySince = -1f; return; }
            if (_punishReadySince < 0f) { _punishReadySince = Time.time; return; }
            if (Time.time - _punishReadySince < 2f) return;
            _punishReadySince = -1f;
            var who = _punishBy; bool shrink = _punishShrink;
            _punishBy = CharacterType.None;
            StartCoroutine(Punish(who, shrink));
        }

        private IEnumerator Punish(CharacterType who, bool shrink)
        {
            _punishing = true;
            var player = PlayerDriver.LocalPlayer;
            bool climbing = IsClimbing();
            Giantess g = AllGiantesses().FirstOrDefault(x => x.dialogue != null && x.dialogue.character == who);
            Found("punish"); Log.LogInfo($"[Punish] {who}: stomp{(shrink ? " + shrink" : "")}");
            if (g != null)
            {
                try { g.expressionManager.eyeOverride.SetEvent("mad eyes"); g.expressionManager.mouthOverride.SetEvent("mad mouth"); } catch { }
                if (CanAnimate(g) && !climbing && !_shrunk) StartCoroutine(TeaseStomp(g));   // Akipo: her angry stomp (not at a tiny one or one on her leg: a flick does it)
            }
            StartCoroutine(DangerFlash(player, shrink ? 3f : 2f));
            // Red announces her punishment; after Blue's, Red remarks on it.
            if (g != null && who == CharacterType.RedTwin && UnityEngine.Random.value < 0.6f)
                StartCoroutine(SayAfter(g, RedPunishLines[UnityEngine.Random.Range(0, RedPunishLines.Length)]));
            if (who == CharacterType.BlueTwin)
            {
                var redG = AllGiantesses().FirstOrDefault(x => x.dialogue != null && x.dialogue.character == CharacterType.RedTwin);
                if (redG != null && UnityEngine.Random.value < 0.5f) StartCoroutine(SayAfterDelay(redG, RL("REDTWIN_DIALOGUE_ATTACK_EARLY_MISS_3_F", DialogueExpression.Smug), 3f));
            }
            if (shrink && player != null && !_shrunk && !climbing)
            {
                StartCoroutine(ShrinkPlayer(player));
                // Someone else notices how small you are now (not the one who shrank you).
                var others = AllGiantesses().Where(x => x != null && x.dialogue != null && x.dialogue.character != who && Lines.For(x.dialogue.character)?.Shrunk != null).ToList();
                if (others.Count > 0)
                {
                    var o2 = others[UnityEngine.Random.Range(0, others.Count)];
                    var lsO = Lines.For(o2.dialogue.character);
                    yield return new WaitForSeconds(2f);
                    StartCoroutine(SayAfter(o2, lsO.Shrunk[UnityEngine.Random.Range(0, lsO.Shrunk.Length)]));
                }
            }
            else if (player != null && _launchUp.Value > 0f && ((shrink && _shrunk) || climbing))
            {
                // Already tiny: she sends you flying (the game's own knock-back stun), and you stay tiny longer.
                ExtendShrink();
                yield return new WaitForSeconds(0.4f);   // with her stomp
                try
                {
                    Vector3 toHer = g != null ? (g.transform.position - player.transform.position) : player.transform.forward;
                    if (toHer.sqrMagnitude < 0.0001f) toHer = player.transform.forward;
                    PlayTouch(SlapKey, _slapSound.Value);
                    try { player.shieldAnimator.Flash(1f); } catch { }   // the game's hit flash + sound (no damage)
                    player.SendFlyingStun(toHer.normalized, player.controller.m_Jumping, 1f, _launchUp.Value, pierceShrunkImmunity: true);
                    Log.LogInfo("[Punish] already tiny: sent flying");
                    StartCoroutine(FlyingComment(who));
                    if (who == CharacterType.RedTwin && g != null) StartCoroutine(RedSentYouFlying(g));
                    // Akipo as your mother or caretaker: she worries when the Twins throw you around.
                    var title = SettingsPref.GetAffectionTitlePref(CharacterType.Akipo);
                    if (who != CharacterType.Akipo && (title == SettingsPref.AffectionTitle.Mommy || title == SettingsPref.AffectionTitle.Caretaker))
                    {
                        var ak = AllGiantesses().FirstOrDefault(x => x.dialogue != null && x.dialogue.character == CharacterType.Akipo);
                        if (ak != null) StartCoroutine(SayAfterDelay(ak, AkipoWorried[UnityEngine.Random.Range(0, AkipoWorried.Length)], 2.5f));
                    }
                }
                catch (Exception e) { Log.LogWarning("[Punish] launch: " + e.Message); }
            }
            yield return new WaitForSeconds(2f);
            try { if (g != null) { g.expressionManager.eyeOverride.ClearEvent(); g.expressionManager.mouthOverride.ClearEvent(); } } catch { }
            MoodFaceBack(g); _punishing = false;
        }

        private static readonly Lines.Line[] RedPunishLines =
        {
            RL("REDTWIN_DIALOGUE_ATTACK_STOMP_START_1", DialogueExpression.Smug),
            RL("REDTWIN_DIALOGUE_ATTACK_STOMP_START_5", DialogueExpression.Smug),
        };

        private IEnumerator SayAfterDelay(Giantess g, Lines.Line line, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (g != null) yield return SayAfter(g, line);
        }

        private static readonly Dictionary<CharacterType, Lines.Line[]> SentFlyingSeen = new Dictionary<CharacterType, Lines.Line[]>
        {
            { CharacterType.RedTwin, new[] { RL("REDTWIN_DIALOGUE_ATTACK_STOMP_START_4", DialogueExpression.Smug), RL("BLUETWIN_DIALOGUE_WALKING_WARN_LAUNCH_5_F", DialogueExpression.Laugh) } },
            { CharacterType.Akipo, new[] {
                RL("AKIPO_DIALOGUE_ATTACK_EARLY_MISS_7_1", DialogueExpression.Shocked),
                RL("AKIPO_DIALOGUE_ATTACK_EARLY_STUN_START_2", DialogueExpression.Shocked),
                RL("AKIPO_DIALOGUE_ATTACK_EARLY_STUN_START_4", DialogueExpression.NeutralTilt),
                RL("AKIPO_DIALOGUE_LEVELSTART_ETERNALNIGHT_8_1", DialogueExpression.Shocked) } },
        };

        /// <summary>Red sent you flying herself: a quip (sometimes a sheepish one with a follow-up).</summary>
        private IEnumerator RedSentYouFlying(Giantess red)
        {
            yield return new WaitForSeconds(0.6f);
            var dm = DialogueManager.Instance;
            float until = Time.time + 6f;
            while (dm != null && dm.IsInProgress && Time.time < until) yield return null;
            if (red == null || dm == null || dm.IsInProgress) yield break;
            if (UnityEngine.Random.value < 0.5f)
                dm.AddDialgoue(new DialogueExpressionAndText(CharacterType.RedTwin, DialogueExpression.Laugh, "REDTWIN_DIALOGUE_ATTACK_EARLY_MISS_3_1"));
            else
            {
                dm.AddDialgoue(new DialogueExpressionAndText(CharacterType.RedTwin, DialogueExpression.Shocked, "REDTWIN_DIALOGUE_ATTACK_EARLY_MISS_2_1"));
                if (UnityEngine.Random.value < 0.5f)
                    dm.AddDialgoue(new DialogueExpressionAndText(CharacterType.RedTwin, DialogueExpression.Embarrased, "REDTWIN_DIALOGUE_ATTACK_EARLY_MISS_2_3"));
            }
            _nextTalk = Time.time + _talkCooldown.Value;
        }

        /// <summary>You got sent flying: someone else (not the one who did it) comments.</summary>
        private IEnumerator FlyingComment(CharacterType by)
        {
            var seen = AllGiantesses().Where(x => x != null && x.dialogue != null && x.dialogue.character != by && SentFlyingSeen.ContainsKey(x.dialogue.character)).ToList();
            if (seen.Count == 0) yield break;
            var g = seen[UnityEngine.Random.Range(0, seen.Count)];
            yield return new WaitForSeconds(1.2f);
            var lines = SentFlyingSeen[g.dialogue.character];
            StartCoroutine(SayAfter(g, lines[UnityEngine.Random.Range(0, lines.Length)]));
        }

        /// <summary>The game's danger effect (red edges, heartbeat) for a moment – like Akipo's angry foot massage.</summary>
        private IEnumerator DangerFlash(PlayerDriver player, float seconds)
        {
            if (player == null) yield break;
            float v0 = player.dangerVisualRatio, a0 = player.dangerAudioRatio; int d0 = player.inDangerVisual;
            try { player.dangerVisualRatio = 0.35f; player.dangerAudioRatio = 0.35f; player.inDangerVisual = 1; } catch { }
            yield return new WaitForSeconds(seconds);
            if (player == null) yield break;
            try { player.dangerVisualRatio = v0; player.dangerAudioRatio = a0; player.inDangerVisual = d0; } catch { }
        }

        /// <summary>
        /// She shrinks you for a while – the game's own temporary shrink effect (like the dust / turret shrink):
        /// it shrinks you, slows you down and grows you back with its own sounds, stacking with any perk/enchant.
        /// </summary>
        private PlayerBuffTemplates.TemporaryShrinkBuff _shrinkBuff;

        /// <summary>Shrunk and touching someone again: the shrink lasts until you leave everyone alone for its full time.</summary>
        private void ExtendShrink()
        {
            var b = _shrinkBuff;
            if (b == null || !_shrunk) return;
            float dur = Mathf.Max(60f, _shrinkSeconds.Value);
            float left = b.duration - b.elapsed;
            if (left > 1.2f && left < dur) b.duration = b.elapsed + dur;   // not while already growing back
        }

        /// <summary>Picked up while tiny: you grow back to your size (the shrink's own grow-back).</summary>
        private void EndShrinkWhenHeld()
        {
            var b = _shrinkBuff;
            if (b == null || !_shrunk) return;
            bool held = false;
            foreach (var kv in Plugin_Active.Poses) if (kv.Key != null && kv.Value != Pose.Free) { held = true; break; }
            if (!held) return;
            float left = b.duration - b.elapsed;
            if (left > 1.2f) { b.duration = b.elapsed + 1.2f; Log.LogInfo("[Punish] picked up: growing back"); }
        }

        private IEnumerator ShrinkPlayer(PlayerDriver player)
        {
            _shrunk = true;
            ShrunkNow = true;
            float dur = Mathf.Max(60f, _shrinkSeconds.Value);
            try
            {
                _shrinkBuff = new PlayerBuffTemplates.TemporaryShrinkBuff("lfpoke_punish_shrink", dur, Mathf.Clamp(_shrinkAmount.Value, 0.1f, 0.95f), increaseSpeed: false);
                player.buffManager.AddBuff(_shrinkBuff);
                player.playerSFX.PlayShrinkParticlesSFX();
                Found("punish"); Log.LogInfo($"[Punish] you are tiny for {dur:F0} s");
            }
            catch (Exception e) { Log.LogWarning("[Punish] shrink: " + e.Message); _shrunk = false; ShrunkNow = false; yield break; }
            // Tiny: the character controller's step height must shrink too, or Unity refuses to move you at all
            // ("Step Offset must be less or equal to scaled Height + scaled Radius * 2").
            var cc = player.controller != null ? player.controller.m_CharacterController : null;
            float step0 = cc != null ? cc.stepOffset : 0f;
            // Until the shrink is over: touching anyone keeps you tiny (see ExtendShrink).
            while (player != null && _shrinkBuff != null && _shrinkBuff.elapsed < _shrinkBuff.duration)
            {
                if (cc != null)
                {
                    float sc = Mathf.Max(0.01f, player.playerScale.GetModifiedValue);
                    float max = (cc.height + cc.radius * 2f) * sc * 0.9f;
                    cc.stepOffset = Mathf.Min(step0 * sc, max);
                }
                yield return null;
            }
            yield return new WaitForSeconds(0.2f);
            if (cc != null) cc.stepOffset = step0;
            _shrinkBuff = null;
            _shrunk = false;
            ShrunkNow = false;
            Log.LogInfo("[Punish] you are back to normal size");
        }

        private void PlayGameSound(string name) => PlayGameSound(name, 1f);

        /// <summary>A game sound at a set pitch (magic chimes rising as something charges).</summary>
        private void PlayGameSoundPitch(SoundType type, float volume, float pitch, int variant = -1, float pan = 0f)
        {
            SoundLog($"game {type}");
            if (AudioManager.Instance == null) return;
            AudioClip clip;
            try
            {
                if (variant < 0) clip = AudioManager.Instance.GetRandomAudioClip(type);
                else
                {
                    var all = AudioManager.Instance.GetRandomAudioClips(type);   // a fixed variant: the same sound every time
                    if (all == null || all.Length == 0) return;
                    if (!_soundListed.Contains(type)) { _soundListed.Add(type); if (_debug.Value) Log.LogInfo($"[Sound] {type}: " + string.Join(", ", System.Array.ConvertAll(all, c => c != null ? c.name : "-"))); }
                    clip = all[Mathf.Min(variant, all.Length - 1)];
                }
            }
            catch { return; }
            if (clip == null) return;
            if (_magicAudio == null) { _magicAudio = gameObject.AddComponent<AudioSource>(); _magicAudio.playOnAwake = false; _magicAudio.spatialBlend = 0f; }
            if (_panAudio == null) { _panAudio = gameObject.AddComponent<AudioSource>(); _panAudio.playOnAwake = false; _panAudio.spatialBlend = 0f; }
            var src = pan != 0f ? _panAudio : _magicAudio;   // (panned sounds on their own source: panning is per source)
            if (pan != 0f) _panAudio.panStereo = Mathf.Clamp(pan, -1f, 1f);
            src.pitch = pitch;
            src.PlayOneShot(clip, _touchVolume.Value * 0.2f * Mathf.Clamp(volume, 0.1f, 3f));
        }
        private AudioSource _magicAudio, _panAudio;
        private readonly System.Collections.Generic.HashSet<SoundType> _soundListed = new System.Collections.Generic.HashSet<SoundType>();

        private void PlayGameSound(string name, float volume)
        {
            SoundLog($"game {name}");
            if (string.IsNullOrWhiteSpace(name) || AudioManager.Instance == null) return;
            if (!Enum.TryParse(name.Trim(), true, out SoundType type)) { Log.LogWarning($"Unknown SoundType '{name}'"); return; }
            AudioClip clip;
            try { clip = AudioManager.Instance.GetRandomAudioClip(type); } catch { return; }
            if (clip == null) return;
            if (_sfxAudio == null) { _sfxAudio = gameObject.AddComponent<AudioSource>(); _sfxAudio.playOnAwake = false; _sfxAudio.spatialBlend = 0f; }
            // Game SFX are mastered loud; the game itself plays e.g. UIReject at 0.1 volume, 0.9 pitch.
            _sfxAudio.pitch = UnityEngine.Random.Range(0.85f, 0.95f);
            _sfxAudio.PlayOneShot(clip, _touchVolume.Value * 0.2f * Mathf.Clamp(volume, 0.1f, 3f));
        }

        /// <summary>
        /// False when the level-select UI was hidden with its eye button (the dialogue box is hidden
        /// then, only the text's start sound would be heard).
        /// </summary>
        private static bool DialogueVisible(DialogueManager dm)
        {
            try
            {
                var ls = LevelSelect.Instance;
                if (ls == null || ls.canvas == null || ls.hideCanvas == null) return true;
                bool hiddenByEye = !ls.canvas.enabled && ls.hideCanvas.enabled;
                return !hiddenByEye;
            }
            catch { return true; }
        }

        private readonly Dictionary<Giantess, float> _lastTouch = new Dictionary<Giantess, float>();

        // Last line key said per character, so the same line is never repeated back to back.
        private readonly Dictionary<CharacterType, string> _lastLine = new Dictionary<CharacterType, string>();

        private Lines.Line PickLine(Giantess g, Lines.Line[] set)
        {
            var ch = g.dialogue != null ? g.dialogue.character : CharacterType.None;
            _lastLine.TryGetValue(ch, out var last);
            var pool = set.Where(l => l.key != last).ToArray();
            if (pool.Length == 0) pool = set;
            var line = pool[UnityEngine.Random.Range(0, pool.Length)];
            _lastLine[ch] = line.key;
            return line;
        }

        /// <summary>Queue one existing Akipo line (game dialogue box; LFTTS voices it).</summary>
        // ---------------------------------------------------------------- the Twins lose you (AFK, out of sight)

        private Vector3 _afkPos;
        private Quaternion _afkRot;
        private float _afkSince = -1f, _nextLostCheck, _lostCooldownUntil;
        private bool _lostSaid, _waitingReturn;

        private static readonly (CharacterType who, string key, DialogueExpression e)[] TwinsWelcome =
        {
            (CharacterType.RedTwin, "REDTWIN_DIALOGUE_GREETINGS_A_9", DialogueExpression.Smug),
            (CharacterType.BlueTwin, "BLUETWIN_DIALOGUE_IDLE_INSIDEBUILDING_2_1", DialogueExpression.NeutralTilt),
            (CharacterType.BlueTwin, "BLUETWIN_DIALOGUE_GREETINGS_A_7", DialogueExpression.OpenSmile),
        };

        /// <summary>After they lost you: once one of them sees you again, she says so.</summary>
        private void CheckReturn(Camera cam)
        {
            if (cam == null) return;
            foreach (var g in AllGiantesses())
            {
                if (g.dialogue == null || (g.dialogue.character != CharacterType.RedTwin && g.dialogue.character != CharacterType.BlueTwin)) continue;
                if (!Sees(g, cam.transform.position)) continue;
                var dm = DialogueManager.Instance;
                if (dm == null || dm.IsInProgress) return;
                var w = TwinsWelcome[UnityEngine.Random.Range(0, TwinsWelcome.Length)];
                dm.AddDialgoue(new DialogueExpressionAndText(w.who, w.e, w.key));
                _waitingReturn = false;
                Log.LogInfo($"[Lost] found you again: {w.key}");
                return;
            }
        }

        /// <summary>Lobby: you stand still for a while where the Twins can't see you – they wonder where you went.</summary>
        private void WatchTwinsLostYou()
        {
            if (!_twinsLost.Value) return;
            var setup = SetupManager.Instance; var pl = PlayerDriver.LocalPlayer;
            if (setup == null || !setup.isLobby || pl == null || SceneLoader.InSceneTransition) { _afkSince = -1f; return; }
            var cam = Camera.main;
            Vector3 pos = pl.transform.position; Quaternion rot = cam != null ? cam.transform.rotation : Quaternion.identity;
            bool active = _afkSince < 0f || (pos - _afkPos).sqrMagnitude > 0.0004f || Quaternion.Angle(rot, _afkRot) > 1f
                          || Input.anyKey || Input.GetMouseButton(0) || Input.GetMouseButton(1);
            if (active) { _afkSince = Time.time; _afkPos = pos; _afkRot = rot; _lostSaid = false; }
            if (_waitingReturn && Time.time >= _nextLostCheck) { _nextLostCheck = Time.time + 0.5f; CheckReturn(cam); }
            if (active) return;
            if (_lostSaid || Time.time < _lostCooldownUntil || Time.time - _afkSince < _afkSeconds.Value || Time.time < _nextLostCheck) return;
            _nextLostCheck = Time.time + 1f;
            Giantess red = null, blue = null;
            foreach (var g in AllGiantesses())
            {
                if (g.dialogue == null) continue;
                if (g.dialogue.character == CharacterType.RedTwin) red = g;
                else if (g.dialogue.character == CharacterType.BlueTwin) blue = g;
            }
            if (red == null || blue == null || cam == null || TdAsleep(red) || TdAsleep(blue)) return;
            if (Sees(red, cam.transform.position) || Sees(blue, cam.transform.position)) return;
            var dm = DialogueManager.Instance;
            if (dm == null || dm.IsInProgress) return;
            _lostSaid = true;
            _waitingReturn = true;
            _lostCooldownUntil = Time.time + 300f;
            if (UnityEngine.Random.value < 0.5f)
            {
                dm.AddDialgoue(new DialogueExpressionAndText(CharacterType.BlueTwin, DialogueExpression.NeutralTilt, "BLUETWIN_DIALOGUE_TITLE_RANDOM_22_1"));
                dm.AddDialgoue(new DialogueExpressionAndText(CharacterType.RedTwin, DialogueExpression.Shocked, "BLUETWIN_DIALOGUE_TITLE_RANDOM_22_2_B"));
            }
            else dm.AddDialgoue(new DialogueExpressionAndText(CharacterType.RedTwin, DialogueExpression.NeutralTilt, "REDTWIN_DIALOGUE_TITLE_RANDOM_17_1"));
            Log.LogInfo("[Lost] the Twins can't see you – where did the small one go?");
        }

        /// <summary>Can she see this point: nothing but characters (or you) between her head and it?</summary>
        private static bool Sees(Giantess g, Vector3 target)
        {
            try
            {
                var head = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null;
                Vector3 from = head != null ? head.position : g.transform.position + Vector3.up * g.scale * 25f;
                Vector3 d = target - from; float dist = d.magnitude;
                if (dist < 0.01f) return true;
                foreach (var h in Physics.RaycastAll(from, d / dist, dist, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (h.collider == null) continue;
                    if (h.collider.GetComponentInParent<Giantess>() != null) continue;      // the characters themselves
                    if (h.collider.GetComponentInParent<PlayerDriver>() != null) continue;  // you
                    return false;   // a wall, a house, a tree…
                }
                return true;
            }
            catch { return true; }
        }

        // ---------------------------------------------------------------- Red's jealousy (headpats only)

        private static Lines.Line RL(string k, DialogueExpression e) => new Lines.Line(k, e);
        private static readonly Lines.Line[] RedJealous =
        {
            RL("REDTWIN_DIALOGUE_WALKING_WARN_DEATH_6_3_B", DialogueExpression.NeutralTilt),
            RL("REDTWIN_DIALOGUE_IDLE_STARING_4", DialogueExpression.Smug),
            RL("REDTWIN_DIALOGUE_IDLE_INSIDEBUILDING_1_1", DialogueExpression.NeutralTilt),
        };
        private static readonly Lines.Line RedCutie = RL("REDTWIN_DIALOGUE_WALKING_WARN_DEATH_6_4", DialogueExpression.Smug);
        private static readonly Lines.Line[] RedWelcomeBack =
        {
            RL("REDTWIN_DIALOGUE_HOUSE_SURVIVED_NORMAL_REPEAT_3_2", DialogueExpression.Smug),
            RL("REDTWIN_DIALOGUE_WALKING_WARN_SURVIVE_5_1", DialogueExpression.Glowing),
        };

        private readonly List<float> _othersPats = new List<float>();
        private float _redJealousAt = -999f, _redNextJealous = -999f, _nextBlueHair = -999f;
        private bool _blueMostPatted;

        /// <summary>Headpats for Blue make Red jealous; patting Red after that gets a welcome back.</summary>
        private void RedJealousy(Giantess patted)
        {
            if (!_jealousy.Value || patted == null || patted.dialogue == null) return;
            var red = AllGiantesses().FirstOrDefault(x => x.dialogue != null && x.dialogue.character == CharacterType.RedTwin);
            if (red == null) return;
            if (patted == red)
            {
                _othersPats.Clear();
                if (Time.time - _redJealousAt < 120f)
                {
                    _redJealousAt = -999f;
                    StartCoroutine(SayAfter(red, RedWelcomeBack[UnityEngine.Random.Range(0, RedWelcomeBack.Length)]));
                }
                else if (Time.time >= _nextBlueHair && UnityEngine.Random.value < 0.07f)
                {
                    // Patting Red's hair: Blue rolls her eyes.
                    var blue = AllGiantesses().FirstOrDefault(x => x.dialogue != null && x.dialogue.character == CharacterType.BlueTwin);
                    if (blue != null)
                    {
                        _nextBlueHair = Time.time + 300f;
                        StartCoroutine(SayAfter(blue, RL("REDTWIN_DIALOGUE_LEVELSTART_DAWN_REPEAT100_1_B", DialogueExpression.NeutralTilt)));
                    }
                }
                return;
            }
            if (patted.dialogue.character != CharacterType.BlueTwin) return;   // only her sister counts
            _othersPats.Add(Time.time);
            _othersPats.RemoveAll(t => Time.time - t > 20f);
            _blueMostPatted = patted.dialogue.character == CharacterType.BlueTwin;
            if (_othersPats.Count < 3 || Time.time < _redNextJealous) return;
            _othersPats.Clear();
            _redNextJealous = Time.time + 60f;
            _redJealousAt = Time.time;
            var line = UnityEngine.Random.value < 0.4f ? RedCutie : RedJealous[UnityEngine.Random.Range(0, RedJealous.Length)];
            StartCoroutine(SayAfter(red, line));
        }

        private float _nextRedToes = -999f;

        /// <summary>Tickling Blue's soles: now and then Red teases her sister about it.</summary>
        private void MaybeRedToes(Giantess tickled)
        {
            if (!_jealousy.Value || tickled?.dialogue == null || tickled.dialogue.character != CharacterType.BlueTwin) return;
            if (Time.time < _nextRedToes || UnityEngine.Random.value > 0.15f) return;
            var red = AllGiantesses().FirstOrDefault(x => x.dialogue != null && x.dialogue.character == CharacterType.RedTwin);
            if (red == null) return;
            _nextRedToes = Time.time + 90f;
            StartCoroutine(SayAfter(red, RL("BLUETWIN_DIALOGUE_GROW_END_4_R", DialogueExpression.Smug)));
        }

        /// <summary>Her line once the current dialogue is over (it may be the patted one's answer).</summary>
        private IEnumerator SayAfter(Giantess g, Lines.Line line)
        {
            yield return new WaitForSeconds(0.6f);
            float until = Time.time + 8f;
            var dm = DialogueManager.Instance;
            while (dm != null && dm.IsInProgress && Time.time < until) yield return null;
            if (g == null || dm == null || dm.IsInProgress) yield break;
            if (!_talkHidden.Value && !DialogueVisible(dm)) yield break;
            if (TdAsleep(g) || NiAsleep(g)) yield break;   // asleep: she has noticed nothing
            dm.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, line.expression, line.key));
            _nextTalk = Time.time + _talkCooldown.Value;
            Found("jealous"); Log.LogInfo($"[Jealous] {line.key}");
        }

        private float _nextStrokeTalk, _nextWhyStop;

        private static readonly Dictionary<CharacterType, Lines.Line[]> WhyStop = new Dictionary<CharacterType, Lines.Line[]>
        {
            // Akipo only: a shy little "Can we continue?" (the Twins have no line that fits).
            { CharacterType.Akipo, new[] { RL("AKIPO_DIALOGUE_EVENT_FMASSAGE_TENSIONBROKE_Q_C", DialogueExpression.Sad) } },
        };

        /// <summary>
        /// She was dozing off under your headpats and you stopped: after a moment she looks a little sad and
        /// disappointed (everyone); Akipo also asks whether you can go on.
        /// </summary>
        private IEnumerator WhyDidYouStop(Giantess g)
        {
            if (g == null || g.dialogue == null) yield break;
            float asked = Time.time;
            yield return new WaitForSeconds(6.3f + UnityEngine.Random.Range(0.3f, 1.2f));   // she dozes on a while before she notices
            if (g == null || _strokeG != null || _wokenAt > asked || NiAsleep(g) || TdAsleep(g)) yield break;   // you went on (or poked her awake)
            _nextWhyStop = Time.time + 45f;
            var ex = g.expressionManager;
            try { ex.eyeOverride.SetBehaviour(ExpressionEnum.Sad); ex.mouthOverride.SetBehaviour(ExpressionEnum.Sad); _sadG = g; } catch { }
            var dm = DialogueManager.Instance;
            if (WhyStop.TryGetValue(g.dialogue.character, out var lines) && dm != null && !dm.IsInProgress && (_talkHidden.Value || DialogueVisible(dm)))
            {
                var line = lines[UnityEngine.Random.Range(0, lines.Length)];
                dm.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, line.expression, line.key));
                _nextTalk = Time.time + _talkCooldown.Value;
                Log.LogInfo($"[Stroke] why did you stop: {line.key}");
            }
            // A sad little look for a few seconds – unless you pat her again.
            float until = Time.time + 4f;
            while (g != null && _strokeG != g && Time.time < until) yield return null;
            if (_sadG == g) { try { if (g != null) { ex.eyeOverride.ClearBehaviour(); ex.mouthOverride.ClearBehaviour(); } } catch { } _sadG = null; }
        }

        private Giantess _sadG, _dozeG;

        private IEnumerator EndDozeFace(Giantess g)
        {
            yield return new WaitForSeconds(6f);
            if (g != null && _strokeG != g && _dozeG == g)
            {
                DozeFace(g, false); if (NiAsleep(g) || TdAsleep(g)) yield break;
                // she wakes to find you stopped: sad eyes
                try
                {
                    g.expressionManager.eyeOverride.SetEvent("sad eyes");
                    if (!_moods.TryGetValue(g, out var sm)) _moods[g] = sm = new Mood();
                    sm.showing = true; sm.clearAt = Time.time + _reactionSeconds.Value * 2f;
                }
                catch { }
            }
        }

        /// <summary>Poked (or tickled) while she dozes: she is wide awake at once.</summary>
        /// <summary>You stopped patting (she wasn't asleep): a moment later, sad eyes.</summary>
        private IEnumerator SadEyesAfterStop(Giantess g)
        {
            yield return new WaitForSeconds(2.2f);
            if (g == null || _strokeG == g || InGrace(g) || NiAsleep(g) || TdAsleep(g)) yield break;   // you went on (or she sleeps)
            try
            {
                g.expressionManager.eyeOverride.SetEvent("sad eyes");
                if (!_moods.TryGetValue(g, out var m)) _moods[g] = m = new Mood();
                m.showing = true; m.clearAt = Time.time + _reactionSeconds.Value * 2f;
            }
            catch { }
        }

        private float _wokenAt = -1f, _dozeSeen, _gentleSince = -1f;
        private bool _pauseFaced;
        private bool Dozing => _leanBoost >= 0.5f && _gentleSince > 0f && Time.time - _gentleSince >= 5f;

        private void WakeUp(Giantess g)
        {
            if (_niSleeps && g != null && g == _baG && _niWake == 0) _niWake = 1;   // asleep on the ground
            if (g == null || _dozeG != g) return;
            DozeFace(g, false);
            _leanBoost = 0f; _wokenAt = Time.time; _gentleSince = -1f;
            if (_graceG == g) _graceG = null;
        }

        /// <summary>Dozing under slow headpats: eyes closed and a closed, content smile (not the open happy mouth).</summary>
        private void DozeFace(Giantess g, bool dozing)
        {
            if (g == null) return;
            try
            {
                var ex = g.expressionManager;
                bool akipo = IsAkipo(g);
                if (dozing)
                {
                    // Eyes stay closed while she dozes (a behaviour: a pause in the stroking doesn't open them).
                    ex.eyeOverride.SetBehaviour("happy eyes");
                    if (akipo) { ex.mouthOverride.ClearEvent(); ex.mouthOverride.SetBehaviour(ExpressionEnum.MouthSmile); }   // her happy mouth is wide open
                    _dozeG = g;
                }
                else if (_dozeG == g) { ex.eyeOverride.ClearBehaviour(); if (akipo) ex.mouthOverride.ClearBehaviour(); _dozeG = null; }
            }
            catch { }
        }

        /// <summary>You pat her again while she looks sad: she lights up right away.</summary>
        private void CheerUp(Giantess g)
        {
            if (g == null || _sadG != g) return;
            _sadG = null;
            try
            {
                g.expressionManager.eyeOverride.ClearBehaviour();
                g.expressionManager.mouthOverride.ClearBehaviour();
                g.expressionManager.eyeOverride.SetEvent("happy eyes");
                g.expressionManager.mouthOverride.SetEvent("happy mouth");
                if (_moods.TryGetValue(g, out var m)) { m.showing = true; m.clearAt = Time.time + _reactionSeconds.Value * 1.5f; }
            }
            catch { }
        }

        private static readonly Dictionary<string, (float chance, (CharacterType who, DialogueExpression e, string key)[] lines)> FollowUps
            = new Dictionary<string, (float, (CharacterType, DialogueExpression, string)[])>
        {
            { "AKIPO_DIALOGUE_HOUSE_START_REPEAT_3_1", (0.7f, new[] {
                (CharacterType.Akipo, DialogueExpression.Smug, "AKIPO_DIALOGUE_HOUSE_START_REPEAT_3_2") }) },
            // Tiny and bugging Red: she winds up… and melts, because you are so tiny.
            { "REDTWIN_DIALOGUE_STATUE_WARNING_REPEAT_3_1", (1f, new[] {
                (CharacterType.RedTwin, DialogueExpression.Sad, "REDTWIN_DIALOGUE_STATUE_WARNING_REPEAT_3_2"),
                (CharacterType.RedTwin, DialogueExpression.Frown, "REDTWIN_DIALOGUE_STATUE_WARNING_REPEAT_3_3") }) },
            { "REDTWIN_DIALOGUE_ATTACK_STOMP_DODGE_2_2", (0.4f, new[] {
                (CharacterType.RedTwin, DialogueExpression.Glowing, "REDTWIN_DIALOGUE_ATTACK_STOMP_DODGE_2_3") }) },
            // Blue thinks it's dust on her chest; Red teases, Blue snaps back.
            { "BLUETWIN_DIALOGUE_TITLE_RANDOM_15_1", (0.5f, new[] {
                (CharacterType.RedTwin, DialogueExpression.Smug, "BLUETWIN_DIALOGUE_TITLE_RANDOM_15_2_R"),
                (CharacterType.BlueTwin, DialogueExpression.Angry, "BLUETWIN_DIALOGUE_TITLE_RANDOM_15_3") }) },
            // Blue worries about her outfit; Red reassures (and teases), Blue agrees.
            { "BLUETWIN_DIALOGUE_TITLE_RANDOM_21_1", (0.5f, new[] {
                (CharacterType.RedTwin, DialogueExpression.OpenSmile, "BLUETWIN_DIALOGUE_TITLE_RANDOM_21_2_B"),
                (CharacterType.RedTwin, DialogueExpression.Smug, "BLUETWIN_DIALOGUE_TITLE_RANDOM_21_3_B"),
                (CharacterType.BlueTwin, DialogueExpression.OpenSmile, "BLUETWIN_DIALOGUE_TITLE_RANDOM_21_4") }) },
        };

        private static readonly HashSet<string> RareLines = new HashSet<string> { "REDTWIN_DIALOGUE_QUESTION_KEEPUP_A_1_5", "REDTWIN_DIALOGUE_LEVELSTART_LONGDAY_REPEAT100_1_1" };

        private void Say(Giantess g, Lines.Line[] set, bool force)
        {
            if (!_talk.Value || set == null || set.Length == 0) return;
            if (_niSleeps && g == _baG || TdAsleep(g)) return;   // asleep
            if (_kiss != KissPhase.None) return;   // her lips are busy: her face does the talking
            if (g.dialogue == null || Lines.For(g.dialogue.character) == null) return;
            var dm = DialogueManager.Instance;
            // First touch after a quiet moment always gets an answer, otherwise it feels like nothing happened.
            bool first = !_lastTouch.TryGetValue(g, out float lastT) || Time.time - lastT > 8f;
            _lastTouch[g] = Time.time;
            if (dm == null || dm.IsInProgress) return;
            if (!_talkHidden.Value && !DialogueVisible(dm))
            {
                if (_debug.Value) Log.LogInfo("[Talk] skipped: dialogue box hidden");
                return;
            }
            if (!first && Time.time < _nextTalk) return;
            // Stroking: a line now and then, not with every stroke – and none while she dozes under slow headpats.
            if (_strokeG != null && Time.time < _nextStrokeTalk) return;
            if (_strokeG != null && !_strokeFace && !_strokeFoot && _leanBoost >= 0.5f) return;
            if (!first && !force && UnityEngine.Random.value > _talkChance.Value) return;
            var line = PickLine(g, set);
            // A few lines are kept rare: usually another one is picked instead.
            for (int r = 0; r < 4 && RareLines.Contains(line.key) && UnityEngine.Random.value > 0.2f; r++) line = PickLine(g, set);
            dm.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, line.expression, line.key));
            // Lines that open a little Twins exchange in the game: sometimes the rest of it follows.
            if (FollowUps.TryGetValue(line.key, out var fu) && UnityEngine.Random.value < fu.chance && !fu.lines.Any(f => TdAsleep(f.who)))
                foreach (var f in fu.lines) dm.AddDialgoue(new DialogueExpressionAndText(f.who, f.e, f.key));
            // Red's "perfectly acceptable addiction" sometimes gets her own follow-up.
            if (line.key == "BLUETWIN_DIALOGUE_GROW_END_27_3_R" && UnityEngine.Random.value < 0.2f)
                dm.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, DialogueExpression.Laugh, "REDTWIN_DIALOGUE_LEVELSTART_DAWN_FIRST_2_3"));
            if (line.key == "REDTWIN_DIALOGUE_QUESTION_KEEPUP_A_1_5" && UnityEngine.Random.value < 0.4f)
                dm.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, DialogueExpression.Glowing, "REDTWIN_DIALOGUE_QUESTION_KEEPUP_A_1_6"));
            if (line.key == "BLUETWIN_DIALOGUE_GROW_END_9_R" && UnityEngine.Random.value < 0.4f)
                dm.AddDialgoue(new DialogueExpressionAndText(g.dialogue.character, DialogueExpression.Smug, "REDTWIN_DIALOGUE_LEVELSTART_DAWN_REPEAT50_1_2"));
            _nextTalk = Time.time + _talkCooldown.Value;
            if (_strokeG != null) _nextStrokeTalk = Time.time + 10f;
            Log.LogInfo($"[Talk] {line.key}");
        }

        private void PlayFolder(int key)
        {
            if (_clips.TryGetValue(key, out var list) && list.Count > 0)
            {
                _audio.Stop();
                _audio.clip = list[UnityEngine.Random.Range(0, list.Count)];
                _audio.volume = _volume.Value;
                _audio.Play();
            }
        }

        private void PlaySound(int lvl)
        {
            // Use the closest lower level that has sounds.
            for (int l = lvl; l >= 0; l--)
            {
                if (_clips.TryGetValue(l, out var list) && list.Count > 0)
                {
                    _audio.Stop();
                    _audio.clip = list[UnityEngine.Random.Range(0, list.Count)];
                    _audio.volume = _volume.Value;
                    _audio.Play();
                    return;
                }
            }
        }

        private IEnumerator LoadSounds()
        {
            string root = Path.Combine(Plugin.Dir, "sounds");
            // optional sound slots: make sure the folders (and a note on what goes there) exist – empty = silent
            foreach (var (name, what) in new[] { ("breath", "when she opens her mouth for you (the mouth tease)"), ("stroke", "each time Akipo's hand strokes you (headpat and lap; replaces the built-in sound)") })
            {
                try
                {
                    string d = Path.Combine(root, name); Directory.CreateDirectory(d);
                    string readme = Path.Combine(d, "README.txt");
                    File.WriteAllText(readme, $"Put {name} sounds here (.ogg or .wav).\nVariations: number them – {name}_1.ogg, {name}_2.ogg, {name}_3.wav …\nOne is picked at random {what} (never the same one twice in a row).\nEmpty folder = no sound of its own.\n");
                }
                catch (Exception e) { Log.LogWarning($"sounds/{name}: {e.Message}"); }
            }
            if (!Directory.Exists(root)) { Log.LogInfo($"No sounds folder ({root}), poking is silent."); yield break; }
            var folders = Enumerable.Range(0, Reactions.Length).Select(i => (i, "level" + i)).Append((HeadpatKey, "headpat")).Append((TouchKey, "touch")).Append((PatKey, "pat")).Append((BoobKey, "boob")).Append((TickleKey, "tickle")).Append((FootKey, "foot")).Append((SlapKey, "slap")).Append((SqueakKey, "squeak")).Append((BreathKey, "breath")).Append((JumpPadKey, "jumppad")).Append((StrokeKey, "stroke"));
            foreach (var (lvl, name) in folders)
            {
                string dir = Path.Combine(root, name);
                if (!Directory.Exists(dir)) continue;
                var list = new List<AudioClip>();
                foreach (var file in Directory.GetFiles(dir).OrderBy(f => { var n = new string(Path.GetFileNameWithoutExtension(f).Where(char.IsDigit).ToArray()); return n.Length > 0 && n.Length < 9 ? int.Parse(n) : int.MaxValue; }).ThenBy(f => f))
                {
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    AudioType type = ext == ".ogg" ? AudioType.OGGVORBIS : ext == ".wav" ? AudioType.WAV : AudioType.UNKNOWN;
                    if (type == AudioType.UNKNOWN) continue;
                    using (var req = UnityWebRequestMultimedia.GetAudioClip(new Uri(file).AbsoluteUri, type))
                    {
                        yield return req.SendWebRequest();
                        if (req.result == UnityWebRequest.Result.Success) list.Add(DownloadHandlerAudioClip.GetContent(req));
                        else Log.LogWarning($"Sound load failed: {file}: {req.error}");
                    }
                }
                if (_clips.TryGetValue(lvl, out var existing)) existing.AddRange(list); else _clips[lvl] = list;   // keep clips captured meanwhile (cauldron)
                Log.LogInfo($"{name}: {list.Count} sound(s)");
            }
        }
    }
}
