using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Akipo tries to understand you (lobby free roam): the first crouch or hop in front of her and she looks at you, the
    /// next and she tilts her head, and with the last one she gets it (LapYou / PetYou). Stop, and she looks away again.
    /// </summary>
    public partial class PokeRunner
    {
        private const float AskGap = 4f;          // seconds she keeps wondering, and you have for the next one
        private const float NoticeTilt = 14f;     // degrees

        private Giantess _noticeG; private float _noticeUntil = -99f, _noticeTiltW, _noticeLogAt; private bool _noticePuzzled, _noticeMouth;

        /// <summary>She is looking at you because you did something odd (for the attention patch).</summary>
        internal static bool Noticing(Giantess g) => Instance != null && g != null && Instance._noticeG == g && Time.time < Instance._noticeUntil;

        private const float FaceHer = 60f, BackToHer = 90f, BackSeconds = 0.4f;   // degrees off her (seen from above): you talk to her / your back is turned
        private float _backSince = -1f;

        /// <summary>How far your view is turned away from her, seen from above (she is tall: up and down does not matter).</summary>
        private static float TurnedAway(Giantess g)
        {
            var cam = Camera.main; if (cam == null || g == null) return 180f;
            Vector3 f = cam.transform.forward; f.y = 0f;
            if (f.sqrMagnitude < 0.01f) { f = cam.transform.up * -Mathf.Sign(cam.transform.forward.y); f.y = 0f; }   // looking straight up or down
            Vector3 to = g.transform.position - cam.transform.position; to.y = 0f;
            float a = Vector3.Angle(f, to);
            if (FoursPosedG == g && g.animator != null)   // on all fours she is long: her face or her chest will do
                foreach (var b in new[] { HumanBodyBones.Head, HumanBodyBones.Chest })
                {
                    var t = g.animator.GetBoneTransform(b); if (t == null) continue;
                    to = t.position - cam.transform.position; to.y = 0f; a = Mathf.Min(a, Vector3.Angle(f, to));
                }
            return a;
        }

        /// <summary>LateUpdate: you turned your back on her – that is the end of the conversation.</summary>
        private void WatchBack()
        {
            var g = _askG != null ? _askG : _noticeUntil > 0f ? _noticeG : null;
            if (g == null || TurnedAway(g) < BackToHer) { _backSince = -1f; return; }
            if (_backSince < 0f) _backSince = Time.time;
            if (Time.time - _backSince < BackSeconds) return;
            _backSince = -1f;
            Log.LogInfo("[Notice] you turned your back on her: never mind");
            _petHops = _lapDucks = 0;
            AskEnd();
        }

        /// <summary>You asked for the n-th time of all it takes (not the last one).</summary>
        private void Notice(Giantess g, int n, int all, bool quiet = false, bool plain = false)
        {
            if (_noticeG != null && _noticeG != g) NoticeEnd();
            bool fresh = !Noticing(g);
            _noticeG = g; _noticeUntil = Time.time + AskGap;
            _noticePuzzled = !plain && (quiet || n >= 2 && n >= Mathf.CeilToInt(all * 2f / 3f));
            HoldFidgets(g);   // no idle animation while she wonders
            if (fresh) try { g.attentionManager?.ForceRefresh(); } catch { }
            if (_noticePuzzled && !_noticeMouth) { _noticeMouth = true; g.expressionManager?.mouthOverride.SetEvent(ExpressionEnum.MouthSmile); }
            if (_debug.Value && !quiet) Log.LogInfo($"[Notice] {n} of {all}: she {(_noticePuzzled ? "tilts her head" : "looks at you")}");
        }

        /// <summary>Understood, or you gave up: her head straightens by itself (ApplyNotice).</summary>
        private void NoticeEnd()
        {
            var g = _noticeG;
            _noticeUntil = -99f; _noticePuzzled = false;
            if (_noticeMouth) { _noticeMouth = false; try { if (g != null) g.expressionManager?.mouthOverride.ClearEvent(); } catch { } }
        }

        /// <summary>LateUpdate, after the game's own gaze: the tilt on top of it.</summary>
        private void ApplyNotice()
        {
            if (_noticeG == null) { _noticeG = null; _noticeTiltW = 0f; _noticeMouth = _noticePuzzled = false; return; }
            var g = _noticeG;
            if (_noticeUntil > 0f && (Time.time >= _noticeUntil || !InLobbyNow || (!PetMoodOk(g) && !IsTalk(_askFor) && !Sulking(g)))) NoticeEnd();
            _noticeTiltW = Mathf.MoveTowards(_noticeTiltW, _noticePuzzled ? 1f : 0f, Time.deltaTime / 0.5f);
            if (_noticeUntil < 0f && _noticeTiltW <= 0f) { _noticeG = null; return; }
            var head = g.animator != null ? g.animator.GetBoneTransform(HumanBodyBones.Head) : null;
            var cam = Camera.main;
            if (head == null || cam == null) return;
            Vector3 toCam = (cam.transform.position - head.position).normalized;
            if (_debug.Value && Time.time > _noticeLogAt && MeshPick.MouthPoint(g, out var lip))
            {   // does her gaze reach you down there?
                _noticeLogAt = Time.time + 1f;
                Log.LogInfo($"[Notice] you are {Vector3.Angle(g.transform.forward, toCam):0} deg off straight ahead, her lips point {Vector3.Angle(g.transform.forward, lip - head.position):0} deg off");
            }
            if (_noticeTiltW > 0f) head.rotation = Quaternion.AngleAxis(NoticeTilt * Mathf.SmoothStep(0f, 1f, _noticeTiltW), toCam) * head.rotation;
        }
    }
}
