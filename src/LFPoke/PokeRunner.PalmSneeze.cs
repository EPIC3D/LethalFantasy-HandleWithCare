using System.Collections;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// The sneezing potion while pocket-sized Akipo sits on your palm: she stays there and sneezes at you three times. Each one shrinks you a step, so she gets bigger and bigger in your hand; at the last one she is too big for it,
    /// you set her down, and you are as small as she is. As long as both of you are, you can take her in your arms as usual. (Growing back you put her down first.)
    /// </summary>
    public partial class PokeRunner
    {
        private static readonly float[] PnSize = { 0.55f, 0.33f, YouSmall }; private const float PnStep = 0.9f, PnMost = 0.42f, PnSeconds = 90f;   // you after each sneeze; s for one; how big she may be on your palm (against you)
        private Coroutine _pnRun;
        /// <summary>She is at it: you may shrink with her on your palm.</summary>
        private bool _pnOn => _pnRun != null;
        /// <summary>Both of you tiny, about the same size.</summary>
        private static bool SameSmall { get { var pl = PlayerDriver.LocalPlayer; if (pl == null || !Pocket) return false; float you = pl.playerScale.GetModifiedValue; return you < 0.7f && _szMul > 0.5f * you && _szMul < 2f * you; } }
        /// <summary>Can you go on holding her, at your size and hers?</summary>
        private bool TinyHoldOk(PlayerDriver pl)
        {
            if (_pnOn) return true; bool full = pl.playerScale.GetModifiedValue >= 0.7f;
            return Pocket && !_pkPalm && !(_twAt > 0f) ? SameSmall : full;
        }

        private IEnumerator PalmSneezeRun(Giantess g)
        {
            yield return null; Log.LogInfo("[Potion] it works: Sneeze, on your palm"); SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_TITLE_RANDOM_23", DialogueExpression.Shocked), true);   // This cool breeze might make me sneeze…
            bool Held() => TinyInArms && _pkPalm; bool Go() => g != null && g.animator != null && InLobbyNow && !_tinyEnd && !(_twAt > 0f);
            for (float t = 0f; t < 1.8f && Go() && Held(); t += Time.deltaTime) yield return null;
            for (int n = 0; n < PnSize.Length && Go() && (Held() || _youSmall); n++)
            {
                var pl = PlayerDriver.LocalPlayer; if (pl == null || pl.buffManager == null) break; bool held = Held(); if (!held) n = PnSize.Length - 1;   // (put down in between: the last one at once)
                _snMore = n < PnSize.Length - 1; _snAt = Time.time; TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthA, SnBlow);
                while (Go() && Time.time - _snAt < SnBlow) yield return null; if (!Go()) break;
                TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthI, 0.8f); FunSound(g, ref _snClip, MakeSneeze, 1f); Sig("Jolt", 0.3f); var head = g.animator.GetBoneTransform(HumanBodyBones.Head); var cam = Camera.main;
                if (head != null && cam != null) { Vector3 from = head.position + g.transform.forward * 0.12f * _szMul, to = cam.transform.position - from; SneezeSparks(from, to.normalized, Mathf.Clamp(to.magnitude / 1.2f, 0.08f, 1f)); }
                float was = pl.playerScale.GetModifiedValue; if (!_youSmall) { YouShrink("her sneeze, step 1", PnSeconds, PnSize[n]); if (!_youSmall) break; }
                else if (pl.buffManager.GetBuff<PlayerBuff>(YouBuff) is PlayerBuffTemplates.GenericShrinkBuff b)
                {
                    try { pl.playerSFX.shrinkAudioRandomizer.PlayAudioOneshot(0.5f); } catch { }
                    Log.LogInfo($"[Potion] her sneeze, step {n + 1}: you {was:0.00} -> {PnSize[n]:0.00}, she {_szMul:0.00}"); float had = 1f - b.playerScale;
                    for (float t = 0f; t < PnStep && Go() && _youSmall; t += Time.deltaTime) { b.playerScale = 1f - Mathf.Lerp(had, PnSize[n], Mathf.SmoothStep(0f, 1f, t / PnStep)); PalmTooBig(); yield return null; }
                    b.playerScale = 1f - PnSize[n]; if (_youSmall) TinyPassSoon();
                }
                while (Go() && Time.time - _snAt < (_snMore ? SnBlow + SnShort + 0.6f : SnEnd)) { PalmTooBig(); yield return null; }
            }
            _snAt = -1f; _snMore = false; if (_pkPalm && TinyInArms && YouScale < 0.7f) TinyDrop(); _pnRun = null;
            if (!Go() || !_youSmall) yield break;
            _szUntil = Mathf.Max(_szUntil, Time.time + YouLeft() + 5f); _poSneeze = Time.time + 45f; _poSnNext = Time.time + 15f;   // (you grow back first)
            Log.LogInfo($"[Potion] now you are {YouScale:0.00} and she {_szMul:0.00}, for {YouLeft():0} s"); StartCoroutine(YouShrinkSay());
        }

        /// <summary>Too big for your palm by now: down with her.</summary>
        private void PalmTooBig()
        {
            if (!TinyInArms || !_pkPalm || _szMul / YouScale < PnMost) return; Log.LogInfo($"[Potion] too big for your palm ({_szMul / YouScale:0.00} of you): down with her"); TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, 2f); TinyDrop();
        }
    }
}
