using System.Linq;
using UnityEngine;

namespace LFPoke
{
    public partial class PokeRunner
    {
        // ---- the reward: a held Twin, kneaded long enough with both hands, tucks you between her breasts for a while.
        // The view glides to her cleavage (just under the necklace) and turns to look out the way she faces.
        private const float NestNeedBoth = 5f, NestHold = 8f, NestIn = 1.2f, NestOut = 1.0f;
        private Giantess _nestG;
        private float _nestBoth, _nestW, _nestUntil, _nestStartAt = -1f;
        private bool _nestOn, _nestDone, _nestPosSet;
        private int _nestClicks, _nestClicksNeed;
        private float _nestSlipAt = -1f, _nestSlip, _nestDark, _nestYaw, _nestPitch;
        private const float NestYaw = 40f, NestPitch = 28f;
        private Vector3 _nestSavedPos, _nestN;
        private bool _nestWasOn;
        private float _nestSavedFov;

        /// <summary>Out of the lobby: no nest, no darkness left over.</summary>
        private void NestReset()
        {
            if (!_nestOn && _nestW <= 0f && _nestDark <= 0f && _nestStartAt < 0f && _nestG == null) return;
            _nestOn = false; _nestW = 0f; _nestDark = 0f; _nestSlip = 0f; _nestSlipAt = -1f; _nestStartAt = -1f; _nestG = null; _nestYaw = _nestPitch = 0f;
        }

        /// <summary>Kneading is only for in here: a held Twin, you tucked between her breasts.</summary>
        private bool TwinKneadOpen(Giantess g) => g != null && _nestOn && _nestG == g && _nestW > 0.5f && TwinChestOpen(g);

        /// <summary>A welcomed chest poke while she holds you: enough of them and she tucks you in.</summary>
        private void NestPoke(Giantess g)
        {
            if (_nestOn || _nestW > 0f || _nestStartAt > 0f || !NestChestOpen(g)) return;
            if (_nestPokeG != g) { _nestPokeG = g; _nestPokes = 0; }
            if (++_nestPokes < NestPokesNeeded) return;
            _nestPokes = 0; _nestG = g; _nestStartAt = Time.time + 0.6f;
            Plugin.Log.LogInfo("[Nest] queued");
        }
        // Debug: numpad moves the nest spot while you are in (4/6 sideways, 8/2 up/down, 9/3 out/in, 5 reset), in breast-gaps
        private Vector3 _nestDbg;
        private void NestDebugKeys()
        {
            if (!_nestOn || !_debug.Value) return;   // debug only (numpad tuning)
            const float step = 0.05f;
            Vector3 v = _nestDbg;
            if (Input.GetKeyDown(KeyCode.Keypad4)) v.x -= step;
            if (Input.GetKeyDown(KeyCode.Keypad6)) v.x += step;
            if (Input.GetKeyDown(KeyCode.Keypad8)) v.y += step;
            if (Input.GetKeyDown(KeyCode.Keypad2)) v.y -= step;
            if (Input.GetKeyDown(KeyCode.Keypad9)) v.z += step;
            if (Input.GetKeyDown(KeyCode.Keypad3)) v.z -= step;
            if (Input.GetKeyDown(KeyCode.Keypad5)) v = Vector3.zero;
            if (v != _nestDbg) { _nestDbg = v; Plugin.Log.LogInfo($"[Nest] spot offset side {v.x:+0.00;-0.00} up {v.y:+0.00;-0.00} out {v.z:+0.00;-0.00}  (base: out 1.05, up 0.95)"); }
        }
        /// <summary>Who tucks you in: a warmed Twin holding you, or Akipo in a hug.</summary>
        private bool NestChestOpen(Giantess g) => g != null && (TwinChestOpen(g) || (IsAkipo(g) && Plugin_Active.Poses.TryGetValue(g, out Pose p) && p == Pose.Hug));

        // Both Twins have had you in there: they joke about it, once
        private static readonly System.Collections.Generic.HashSet<CharacterType> _nestedBy = new System.Collections.Generic.HashSet<CharacterType>();
        private static bool _nestJokeDone;
        private System.Collections.IEnumerator NestJoke()
        {
            yield return new WaitForSeconds(2.5f);
            yield return WaitTalkFree();
            Log.LogInfo("[Nest] twin joke");
            SayIdle(CharacterType.BlueTwin, new[] { ("BLUETWIN_DIALOGUE_TITLE_RANDOM_20_2_B", DialogueExpression.Glowing) });
            yield return new WaitForSeconds(1f); yield return WaitTalkFree();
            SayIdle(CharacterType.RedTwin, new[] { ("REDTWIN_DIALOGUE_HOUSE_ARRIVE_ROOF_1", DialogueExpression.Smug) });
            yield return new WaitForSeconds(1f); yield return WaitTalkFree();
            SayIdle(CharacterType.BlueTwin, new[] { ("BLUETWIN_DIALOGUE_GROW_END_3_R", DialogueExpression.Smile) });
        }

        /// <summary>You slipped in between them: she notices you're stuck and helps you out.</summary>
        private System.Collections.IEnumerator NestStuckLine(Giantess g)
        {
            if (g == null || g.dialogue == null) yield break;
            try { if (_talk.Value) DialogueManager.Instance?.InterruptCurrentDialogue(); } catch { }
            yield return new WaitForSeconds(0.3f);
            var ch = g.dialogue.character;
            if (ch == CharacterType.Akipo)
            {
                SayIdle(ch, new[] { ("AKIPO_DIALOGUE_HOUSE_ATTACK_TIMEUP_2_1", DialogueExpression.Embarrased) });
                yield return new WaitForSeconds(1f); yield return WaitTalkFree();
                SayIdle(ch, new[] { ("AKIPO_DIALOGUE_HOUSE_ATTACK_TIMEUP_8_1", DialogueExpression.Smile) });
            }
            else   // the Twins: Blue's warning fits either of them (Red has no line of her own for it)
                SayIdle(CharacterType.BlueTwin, new[] { ("BLUETWIN_DIALOGUE_HOUSE_IDLE_3", DialogueExpression.Smug) });
        }

        // Her pendant fires: the magic makes her grow a stage (up to 3, one per charge); a while after the last she slowly shrinks back
        private class AmGrow { public float baseScale, lastAt, growFrom, growT = 99f, shrinkFrom, shrinkT = -1f; public int stage; public bool lined = true; }
        private readonly System.Collections.Generic.Dictionary<Giantess, AmGrow> _amuletGrow = new System.Collections.Generic.Dictionary<Giantess, AmGrow>();
        private const float AmuletGrowStep = 1.3f, AmuletHoldSeconds = 25f, AmuletGrowSeconds = 3f, AmuletShrinkSeconds = 15f;

        /// <summary>A charge fired: one stage more (up to 3). One controller per giantess does all the sizing (no tweens fighting).</summary>
        private void AmuletGrowth(Giantess g)
        {
            if (g == null) return;
            bool running = _amuletGrow.TryGetValue(g, out var st);
            if (!running) _amuletGrow[g] = st = new AmGrow { baseScale = g.scale };
            if (st.shrinkT >= 0f) st.stage = Mathf.Clamp(Mathf.FloorToInt(Mathf.Log(Mathf.Max(1f, g.scale / st.baseScale), AmuletGrowStep) + 0.001f), 0, 3);   // partly shrunk: count from her size now
            st.stage = Mathf.Min(3, st.stage + 1);
            st.lastAt = Time.time; st.growFrom = g.scale; st.growT = 0f; st.shrinkT = -1f; st.lined = false;
            Log.LogInfo($"[Amulet] {g.dialogue?.character} grows to stage {st.stage} (x{Mathf.Pow(AmuletGrowStep, st.stage):0.00})");
            try { g.sfxManager?.PlayGrowthStart(); g.fresnelAnimation?.ApplyGrowthSmallBurst(); } catch { }
            if (!running) StartCoroutine(AmuletGrowDriver(g, st));
        }

        private System.Collections.IEnumerator AmuletGrowDriver(Giantess g, AmGrow st)
        {
            try
            {
                while (g != null)
                {
                    if (!InLobbyNow) { g.scale = st.baseScale; try { g.UpdateScale(); } catch { } break; }   // left the lobby: her own size again
                    float to = st.baseScale * Mathf.Pow(AmuletGrowStep, st.stage);
                    if (st.growT < AmuletGrowSeconds)
                    {
                        st.growT += Time.deltaTime;
                        g.scale = Mathf.Lerp(st.growFrom, to, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(st.growT / AmuletGrowSeconds)));
                        try { g.UpdateScale(); } catch { }
                    }
                    else if (!st.lined)
                    {
                        st.lined = true;
                        try { g.sfxManager?.PlayGrowthImpact(); } catch { }
                        try { DialogueManager.Instance?.AddDialgoueGroup(g, g.GetDialogueKey("GROW_END")); } catch { }   // her usual "I love growing" lines
                    }
                    else if (Time.time - st.lastAt >= AmuletHoldSeconds + AmuletGrowSeconds)
                    {
                        if (st.shrinkT < 0f) { st.shrinkT = 0f; st.shrinkFrom = g.scale; Log.LogInfo($"[Amulet] {g.dialogue?.character} shrinks back from stage {st.stage}"); try { g.sfxManager?.growthStartAudioSource?.PlayAudioOneshot(); } catch { } }
                        st.shrinkT += Time.deltaTime;
                        g.scale = Mathf.Lerp(st.shrinkFrom, st.baseScale, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(st.shrinkT / AmuletShrinkSeconds)));
                        try { g.UpdateScale(); } catch { }
                        if (st.shrinkT >= AmuletShrinkSeconds) break;
                    }
                    yield return null;
                }
            }
            finally { _amuletGrow.Remove(g); }
        }

        private static System.Collections.IEnumerator ScaleOver(Giantess g, float from, float to, float dur)
        {
            float t = 0f;
            while (t < dur && g != null)
            {
                t += Time.deltaTime;
                g.scale = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / dur)));
                try { g.UpdateScale(); } catch { }
                yield return null;
            }
        }

        private Giantess _nestPokeG;
        private int _nestPokes;
        private const int NestPokesNeeded = 6;
        // ~8 s / 10 s / 11 s of two-hand kneading (Red); Blue sits a bit lower and further back, so later: ~10 / 12 / 13 s
        // (it is her proud chest-out pose that differs, not the twin: Red does it after liked pokes, Blue doesn't)
        private float NestProud => _nestG != null && _life.TryGetValue(_nestG, out var L) ? Mathf.SmoothStep(0f, 1f, L.prideW) : 0f;
        // swollen (her breasts grew around you): you sink out of sight sooner
        private float NestSwellK => _nestG != null && _swellG == _nestG ? 1f - 0.45f * Mathf.Clamp01(_swell) : 1f;
        private float NestBlackAt => Mathf.Lerp(0.455f, 0.385f, NestProud) * NestSwellK;
        private float NestDimFrom => Mathf.Lerp(0.35f, 0.28f, NestProud) * (_nestG != null && IsAkipo(_nestG) ? 0.5f : 1f) * NestSwellK;   // Akipo: starts dimming in half the time
        private float NestDimStrong => Mathf.Lerp(0.42f, 0.35f, NestProud) * NestSwellK;
        private const float NestSinkPerSec = 0.035f;   // both hands kneading: about 17 s to sink in (to the black)

        private void UpdateNest()
        {
            if (_nestStartAt > 0f && Time.time >= _nestStartAt)
            {
                _nestStartAt = -1f;
                if (_nestG != null && HeldBy(_nestG))
                {
                    _nestOn = true; _nestN = Vector3.zero; _nestSlipAt = -1f; _nestSlip = 0f;
                    try { _nestG.expressionManager.eyeOverride.SetEvent("happy eyes"); _nestG.expressionManager.mouthOverride.SetEvent("happy mouth"); } catch { }
                    if (!_moods.TryGetValue(_nestG, out var m)) _moods[_nestG] = m = new Mood();
                    m.showing = true; m.clearAt = Time.time + 30f;
                    HoldFidgets(_nestG); MarkBusy(_nestG);
                    Plugin.Log.LogInfo("[Nest] in");
                    if (_nestG.dialogue != null) _nestedBy.Add(_nestG.dialogue.character);
                    StartPride(_nestG);   // always chest out in here (the view is tuned to it), even after she was cross before
                }
            }
            // trust won (her chest welcomes you, in her hand): chest out – again after she was cross and forgave you
            foreach (var kv in Plugin_Active.Poses)
                if (kv.Key != null && kv.Value != Pose.Free && _life.TryGetValue(kv.Key, out var pl) && !pl.prideOn && TwinChestOpen(kv.Key)) StartPride(kv.Key);
            NestDebugKeys();
            if (_nestWasOn && !_nestOn && !_nestJokeDone && _nestedBy.Contains(CharacterType.RedTwin) && _nestedBy.Contains(CharacterType.BlueTwin))
            { _nestJokeDone = true; StartCoroutine(NestJoke()); }
            _nestWasOn = _nestOn;
            if (_nestOn)
            {
                if (_nestG == null || !HeldBy(_nestG)) _nestOn = false;   // she let go: ease out
                else
                {
                    HoldFidgets(_nestG);
                    // kneading slowly sinks you down between them; sunk in, the view dims, then she fishes you out
                    if (_nestW >= 1f && _nestSlipAt < 0f)
                    {
                        float was = _nestSlip;
                        _nestSlip = Mathf.Min(1f, _nestSlip + Time.deltaTime * NestSinkPerSec * Mathf.Min(_kneadW, _kneadW2));   // only with both hands
                        if (was < NestDimFrom && _nestSlip >= NestDimFrom) { if (HasClips(BoobKey)) PlayTouch(BoobKey, _boobSound.Value); }   // the squish as you start to slip
                        if (_nestSlip >= NestBlackAt) { _nestSlipAt = Time.time; Plugin.Log.LogInfo("[Nest] sunk"); StartCoroutine(NestStuckLine(_nestG)); try { _nestG.sfxManager?.growthStartAudioSource?.PlayAudioOneshot(); } catch { } }
                    }
                    { float dk = Mathf.Clamp01((_nestSlip - NestDimFrom) / (NestBlackAt - NestDimFrom)); _nestDark = dk * dk; }   // speeds up as you sink   // dims as you sink, black once the view is inside her
                    if (_nestSlipAt > 0f && Time.time - _nestSlipAt >= 1.8f)
                    {
                        _nestOn = false; _nestSlipAt = -1f;   // eases back out (no cut)
                        Plugin.Log.LogInfo("[Nest] out");
                    }
                }
            }
            if (!_nestOn && _nestSlipAt < 0f && _nestW < 0.4f) _nestDark = Mathf.MoveTowards(_nestDark, 0f, Time.deltaTime / 1.2f);   // light only once you are out of her
            // free look around from the spot: follows the pointer, eased
            float tx = 0f, ty = 0f;
            if (_nestOn && _nestSlipAt < 0f)
            {
                tx = Mathf.Clamp((Input.mousePosition.x / Mathf.Max(1f, Screen.width) - 0.5f) * 2f, -1f, 1f) * NestYaw;
                ty = Mathf.Clamp((Input.mousePosition.y / Mathf.Max(1f, Screen.height) - 0.5f) * 2f, -1f, 1f) * NestPitch;
                // sinking (~8-10 s): the look-around fades, only straight ahead
                float free = 1f - Mathf.Clamp01((_nestSlip - NestDimFrom) / (NestDimStrong - NestDimFrom));
                tx *= free; if (ty < 0f) ty *= free;   // looking up stays possible
            }
            _nestYaw = Mathf.Lerp(_nestYaw, tx, 1f - Mathf.Exp(-4f * Time.deltaTime));
            _nestPitch = Mathf.Lerp(_nestPitch, ty, 1f - Mathf.Exp(-4f * Time.deltaTime));
            _nestW = Mathf.MoveTowards(_nestW, _nestOn ? 1f : 0f, Time.deltaTime / (_nestOn ? NestIn : NestOut));
            if (!_nestOn && _nestW <= 0f && _nestStartAt < 0f) { _nestG = null; _nestSlip = 0f; }
        }

        private static Texture2D _nestBlob;
        /// <summary>A soft round shadow: dense in the middle, fading to nothing at the rim.</summary>
        private static Texture2D NestBlob()
        {
            const int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = Vector2.Distance(new Vector2(x, y), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                    float a = Mathf.Clamp01(1f - r); a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(a * 1.6f));
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            t.Apply();
            return t;
        }

        private void DrawNestDark()
        {
            if (Event.current.type != EventType.Repaint) return;
            // sinking: her breasts close in from the lower corners (hides the view slipping under the model)
            float sink = _nestW > 0f ? Mathf.Clamp01((_nestSlip - NestDimFrom) / (NestDimStrong - NestDimFrom)) : 0f;
            if (sink > 0f)
            {
                _nestBlob ??= NestBlob();
                var oldC = GUI.color;
                float k = Mathf.SmoothStep(0f, 1f, sink);
                float size = Screen.height * (0.5f + 2.2f * k);
                GUI.color = new Color(0.10f, 0.05f, 0.045f, Mathf.Clamp01(sink * 3f) * Mathf.SmoothStep(0f, 1f, _nestW));
                GUI.DrawTexture(new Rect(-size * 0.5f, Screen.height - size * 0.5f, size, size), _nestBlob);
                GUI.DrawTexture(new Rect(Screen.width - size * 0.5f, Screen.height - size * 0.5f, size, size), _nestBlob);
                GUI.color = oldC;
            }
            if (_nestDark <= 0f) return;
            _softVignette ??= MakeSoftVignette();
            var old = GUI.color;
            GUI.color = new Color(0.03f, 0.01f, 0.02f, _nestDark * 0.65f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = new Color(0f, 0f, 0f, _nestDark);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), _softVignette, ScaleMode.StretchToFill);
            float black = Mathf.Clamp01((_nestDark - 0.6f) / 0.4f);   // the last part: fully black (the view is in her by then)
            if (black > 0f) { GUI.color = new Color(0f, 0f, 0f, black); GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture); }
            GUI.color = old;
        }

        /// <summary>Her cleavage spot (under the necklace) and the way out from her chest.</summary>
        private bool NestSpot(Camera c, out Vector3 at, out Vector3 n)
        {
            at = n = default;
            if (_nestG == null) return false;
            try
            {
                var o = _nestG.variation?.currentOutfitVariation;
                if (o == null || o.Breast_L == null || o.Breast_R == null) return false;
                Vector3 l = BreastPos(o.Breast_L), r = BreastPos(o.Breast_R), mid = (l + r) * 0.5f;
                float d = Vector3.Distance(l, r);
                if (_nestN == Vector3.zero)
                {
                    // out of her chest, toward where you were held (in front of her)
                    Vector3 nn = Vector3.Cross(r - l, Vector3.up).normalized;
                    if (Vector3.Dot(nn, c.transform.position - mid) < 0f) nn = -nn;
                    _nestN = nn;
                }
                n = _nestN;
                float pr = NestProud;
                bool ak = IsAkipo(_nestG);
                at = mid + n * d * (Mathf.Lerp(0.9f, 1.05f, pr) + (ak ? 0.15f : 0f)) + Vector3.up * d * (Mathf.Lerp(0.85f, 0.95f, pr) - (ak ? 0.37f : 0f));   // chest out: further out and up; Akipo: lower
                at += ((r - l).normalized * _nestDbg.x + Vector3.up * _nestDbg.y + n * _nestDbg.z) * d;   // numpad tuning
                at += (-Vector3.up * d * 0.8f - n * d * 0.1f) * Mathf.SmoothStep(0f, 1f, _nestSlip);   // slipping down between them
                return true;
            }
            catch { return false; }
        }

        /// <summary>The nest offset for the click ray (the view is moved, so the mouse must be too).</summary>
        private bool NestPos(Camera c, out Vector3 p)
        {
            p = default;
            if (_nestW <= 0f || !NestSpot(c, out var at, out _)) return false;
            p = Vector3.Lerp(c.transform.position, at, Mathf.SmoothStep(0f, 1f, _nestW));
            return true;
        }

        private void NestMove(Camera c)
        {
            if (_nestW <= 0f || !NestSpot(c, out var at, out _)) return;
            _nestSavedPos = c.transform.position; _nestPosSet = true;
            _nestSavedFov = c.fieldOfView;
            float nf = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_nestSlip - NestDimFrom) / (NestDimStrong - NestDimFrom)));
            c.fieldOfView = _nestSavedFov * (1f - 0.25f * nf * Mathf.SmoothStep(0f, 1f, _nestW));   // the view narrows as you sink
            c.transform.position = Vector3.Lerp(_nestSavedPos, at, Mathf.SmoothStep(0f, 1f, _nestW));
        }

        private void NestRestore(Camera c)
        {
            if (!_nestPosSet) return;
            c.transform.position = _nestSavedPos; c.fieldOfView = _nestSavedFov; _nestPosSet = false;
        }

        /// <summary>Tucked in: looking out the way she faces, a little down.</summary>
        private bool NestView(ref Quaternion rot)
        {
            var c = Camera.main;
            if (_nestW <= 0f || c == null || !NestSpot(c, out _, out var n)) return false;
            Quaternion look = Quaternion.LookRotation(n, Vector3.up) * Quaternion.AngleAxis(_nestYaw, Vector3.up)
                             * Quaternion.AngleAxis(10f - _nestPitch + 35f * Mathf.SmoothStep(0f, 1f, _nestSlip), Vector3.right);
            rot = Quaternion.Slerp(rot, look, Mathf.SmoothStep(0f, 1f, _nestW));
            return true;
        }

        // ---- the dialogue box: half see-through while your hands are busy on her (it sits right over her face)
        private float _textAlpha = 1f;
        private void TextFade()
        {
            bool busy = InLobbyNow && (_strokeG != null || _kneadW > 0f || _kneadW2 > 0f || _nestW > 0f || _listenW > 0f);
            float want = busy ? 0.5f : 1f;
            if (Mathf.Approximately(_textAlpha, want) && want >= 1f) return;
            _textAlpha = Mathf.MoveTowards(_textAlpha, want, Time.deltaTime * 2f);
            try { var dm = DialogueManager.Instance; if (dm != null && dm.canvasGroup != null) dm.canvasGroup.alpha = _textAlpha; } catch { }
        }
    }
}
