using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Akipo at her usual size, once you have called her away from her own place: left to herself she looks about, takes a few steps here and there, comes over to you, and in the end goes home by herself. At her own place she stays as the game has her.
    /// Anything you ask of her, or do with her, comes first. Prefix `_wa`.
    /// </summary>
    public partial class PokeRunner
    {
        private const float WaAway = 1.2f, WaRound = 9f; private const int WaTimes = 6;   // hip heights: this far from her place it begins; never farther from where you left her; so many things, then home
        private ConfigEntry<bool> _waCfg; private float _waLook, _waNext = -1f; private int _waDid, _waLast = -1; private bool _waMine; private Vector3 _waMid;
        private void BindBigOwn(ConfigFile cfg) => _waCfg = cfg.Bind("Lobby", "OwnWay", true, "Akipo at her usual size, called away from her own place and left to herself: she looks about, takes a few steps, comes over to you, and goes home by herself after a while.");
        private static readonly (string, ExpressionEnum, ExpressionEnum)[] WaGestures = { ("hwc_look_explore", ExpressionEnum.Happy, ExpressionEnum.MouthSmile), ("hwc_happy_hand", ExpressionEnum.Happy, ExpressionEnum.MouthSmile), ("hwc_weight_shift", ExpressionEnum.NeutralAlt, ExpressionEnum.MouthSmile), ("hwc_thinking", ExpressionEnum.NeutralAlt, ExpressionEnum.MouthI) };

        /// <summary>Update, beside NiTick.</summary>
        private void WaTick(PlayerDriver pl)
        {
            float now = Time.time; if (now < _waLook) return; _waLook = now + 0.5f; if (!_waCfg.Value || !_walkOn.Value || !(TinyG is null) || pl == null) { _waNext = -1f; return; }
            Giantess g = null; foreach (var x in AllGiantesses()) if (IsAkipo(x)) g = x; if (g == null || g.animator == null || !_walkHome.TryGetValue(g, out var home)) { _waNext = -1f; return; }
            float u = HipUnit(g); Vector3 at = g.GetPosition(), you = pl.transform.position;
            if (Walking(g)) { if (!_waMine) _waNext = -1f; return; }   // (your order: it begins anew where she ends up)
            if (_followG == g || Flat(at - home.pos).magnitude < WaAway * u) { _waNext = -1f; _waMine = false; return; }
            if (_waNext < 0f) { _waNext = now + Random.Range(30f, 50f); _waDid = 0; _waMine = false; _waMid = at; return; }
            if (_waNext - now < 18f) _waMine = false;   // (that walk is over: the next one is an order of yours)
            if (now < _waNext) return; string busy = NiBusy(g, pl, false); if (busy != null || !WalkFree(g) || !PetMoodOk(g)) { _waNext = now + 6f; return; }
            float far = Flat(you - at).magnitude / u; _waNext = now + Random.Range(22f, 45f);
            if (_waDid >= WaTimes && far > 1.5f)
            {
                if (!WaGo(g, home.pos, false, home.rot, $"home by herself, {Flat(home.pos - at).magnitude:0.0} m")) { _waDid = WaTimes - 2; return; }
                SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_LEVELSTART_GENERIC_1_1", DialogueExpression.Happy), true); return;   // That was such a lovely walk out here
            }
            _waDid++; float r = Random.value;
            if (far > 2.5f && far < 12f && r < 0.25f && WaGo(g, you, true, null, "over to you")) return;
            if (far > 1.5f && r < 0.7f)
                for (int i = 0; i < 5; i++)
                {   // ahead rather than back
                    float turn = Random.Range(-1f, 1f); turn *= Mathf.Abs(turn) * 180f; Vector3 to = at + Quaternion.Euler(0f, turn, 0f) * Flat(g.transform.forward).normalized * Random.Range(1.4f, 4f) * u; if (Flat(to - _waMid).magnitude > WaRound * u || Flat(to - you).magnitude < 1.5f * u) continue;
                    bool twin = false; foreach (var x in AllGiantesses()) if (x != null && x != g && Flat(x.GetPosition() - to).magnitude < 1.6f * u) twin = true; if (twin) continue;
                    if (WaGo(g, to, false, null, $"a few steps, {Flat(to - at).magnitude / u:0.0} hip heights")) { if (Random.value < 0.4f) SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_" + (Random.value < 0.5f ? "LEVELSTART_GENERIC_22" : "LEVELSTART_GENERIC_11_1"), DialogueExpression.Happy)); return; }   // Such a nice place for a little walk / What a nice village
                }
            _waLast = _waLast < 0 ? Random.Range(0, WaGestures.Length) : (_waLast + Random.Range(1, WaGestures.Length)) % WaGestures.Length; var p = WaGestures[_waLast]; Log.LogInfo("[OwnWay] " + p.Item1); StartCoroutine(BdGesture(g, p.Item1, p.Item2, p.Item3));
        }

        private bool WaGo(Giantess g, Vector3 to, bool toYou, Quaternion? face, string what)
        {
            if (!WalkPlan(g, to, toYou, out var o, out _)) return false; var ai = g.aiLogic; var w = EnsureWalk(ai); if (w == null) return false; if (face != null) o.face = face;
            Log.LogInfo("[OwnWay] " + what); _waMine = true; ai.QueueBehaviour(new GiantessAI.BehaviourPayload(w, (object)o)); return true;
        }
    }
}
