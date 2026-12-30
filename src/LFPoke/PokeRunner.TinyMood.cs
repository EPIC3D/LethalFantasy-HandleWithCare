using System.Linq;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Small (and 3 m) Akipo's bigger gestures (Mixamo, 2026-12-27): she talks with her hands, points at what she has seen, wags her finger at a bottle she doesn't want, stands there with her arms crossed when she is cross with you,
    /// can't keep still after the yellow or the brown bottle, argues with the twins, plots before she comes to toss you, and hangs her head when you walk away from her kiss (twice: she cries; your hand on her head helps). Prefix `_mo`.
    /// </summary>
    public partial class PokeRunner
    {
        private Transform _moFace; private float _moPoint, _moLeftAt = -999f, _moPlot; private int _moTalk = -1, _moNo; private Transform _moSeen;
        private static readonly string[] MoTalks = { "hwc_talk", "hwc_talk_b", "hwc_talk_c" };

        /// <summary>Her face for a gesture that comes as an answer; false: one of the older ones (TinyActs has theirs).</summary>
        private static bool MoFaces(string clip, out ExpressionEnum eye, out ExpressionEnum mouth)
        {
            switch (clip)
            {
                case "hwc_angry": eye = ExpressionEnum.Angry; mouth = ExpressionEnum.MouthE; return true;
                case "hwc_arguing": eye = ExpressionEnum.Serious; mouth = ExpressionEnum.MouthA; return true;
                case "hwc_crazy": eye = ExpressionEnum.Smug; mouth = ExpressionEnum.MouthSmile; return true;
                case "hwc_excited": eye = ExpressionEnum.Happy; mouth = ExpressionEnum.MouthA; return true;
                case "hwc_rejected": case "hwc_crying": eye = ExpressionEnum.Sad; mouth = ExpressionEnum.MouthO; return true;
            }
            eye = ExpressionEnum.Happy; mouth = ExpressionEnum.MouthSmile; return false;
        }

        /// <summary>The long clips: only a part of them, not always the same (s from, s long; 0 = all).</summary>
        private static Vector2 MoPart(string clip) => clip == "hwc_angry" ? (Random.value < 0.5f ? new Vector2(0.6f, 6f) : new Vector2(8.2f, 6f)) : clip == "hwc_arguing" ? (Random.value < 0.5f ? new Vector2(0.4f, 7f) : new Vector2(7f, 7.5f)) : Vector2.zero;

        /// <summary>Her head is the clip's, not turned to you.</summary>
        private static bool MoHead(string clip) => clip == "hwc_thinking" || clip == "hwc_plotting" || clip == "hwc_rejected" || clip == "hwc_crying";   // (pointing: at what she shows you)

        private string MoNo() => _moNo++ % 3 == 2 ? "hwc_dismiss" : "hwc_no";
        private string MoTalk() { _moTalk = _moTalk < 0 ? Random.Range(0, 3) : (_moTalk + Random.Range(1, 3)) % 3; return MoTalks[_moTalk]; }

        /// <summary>You walked away from her kiss.</summary>
        private void MoLeft()
        {
            bool again = Time.time - _moLeftAt < 300f; _moLeftAt = again ? -999f : Time.time; Log.LogInfo("[Mood] you left her standing" + (again ? " again: she cries" : ": she hangs her head")); TinyReply(again ? "hwc_crying" : "hwc_rejected", 0.4f, false);
        }

        /// <summary>From EvAct, while she passes the time near you: look, over there!</summary>
        private bool MoPoint(Giantess g, float far)
        {
            float now = Time.time; if (_moPoint <= 0f) _moPoint = now + Random.Range(25f, 50f); if (now < _moPoint || far > 6f || TinyClipOf("hwc_pointing") == null) return false; _moPoint = now + 15f;
            Vector3 eye = g.GetPosition() + Vector3.up * 1.45f; Transform t = null; bool twin = false; float best = 0f;
            foreach (var x in AllGiantesses())
            {
                if (x == null || x == g || !TwinFree(x) || x.animator == null) continue; var h = x.animator.GetBoneTransform(HumanBodyBones.Head); if (h == null) continue; float d = Flat(h.position - eye).magnitude, key = Random.value;
                if (d > 7f && d < 45f && h != _moSeen && key > best) { best = key; t = h; twin = true; }
            }
            foreach (var c in Physics.OverlapSphere(eye, 13f, ~0, QueryTriggerInteraction.Ignore))
            {
                var p = c.GetComponentInParent<DestructibleProp>(); if (p == null || p.transform == _moSeen) continue; Vector3 at = c.bounds.center; float key = Random.value * 0.9f; if (key < best || Flat(at - eye).magnitude < 4f || Mathf.Abs(at.y - eye.y) > 3f) continue;
                if (Physics.Linecast(eye, at, out var hit, ~0, QueryTriggerInteraction.Ignore) && hit.collider != c && !hit.collider.transform.IsChildOf(p.transform)) continue;
                best = key; t = p.transform; twin = false;
            }
            if (t == null) return false;
            _moSeen = _moFace = t; _moPoint = now + Random.Range(90f, 170f); if (_debug.Value) Log.LogInfo($"[Mood] she points at {(twin ? "a twin" : t.name)}, {Flat(t.position - eye).magnitude:0.0} m away");
            TinyGesture(g, "hwc_pointing", ExpressionEnum.Happy, ExpressionEnum.MouthO, idle: true, faceYou: true, line: twin || Random.value < 0.5f ? null : One("AKIPO_DIALOGUE_LEVELSTART_GENERIC_20", DialogueExpression.Happy));   // There are all sorts of good stuff to be found here. I can feel it
            return _tlRun != null;
        }
    }
}
