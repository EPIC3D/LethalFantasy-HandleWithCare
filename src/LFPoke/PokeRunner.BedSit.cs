using UnityEngine;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo sits on the edge of a bed: look at the free place beside her and press E to sit there too. Only your view sits down (you look around freely);
    /// you yourself stay where you stood. E or moving: up again. When she lies down or gets up you stand up by yourself, so you are never in her way.
    /// </summary>
    public partial class PokeRunner
    {
        private const float BseBeside = 0.55f, BseEye = 0.74f;   // how far from her; your eyes above the mattress (m)
        private bool _bseOn; private float _bseW, _bseAt, _bseTurn, _bseTurned; private Vector3 _bseEye, _bseStood; private Seat _beSeat; private int _beFrame = -9; private bool _beSoon;

        /// <summary>Where you see from: your eyes, or your place beside her.</summary>
        private Vector3 YouEye(Camera cam) { BedSitPos(cam, out var p); return _bsW > 0f ? Vector3.Lerp(p, _bsEye, Mathf.SmoothStep(0f, 1f, _bsW)) : p; }

        /// <summary>Lying beside you she looks at your eyes on the pillow (the game would look for you where you stood); both of hers at the same angle, so never cross-eyed.</summary>
        private bool BedEyes(Giantess g, out float k, out float right, out float up)
        {
            k = right = up = 0f; if (_bsW <= 0f || !_slOn || _bsWild || !IsTiny(g)) return false;
            var eyes = MeshPick.Eyes(g); if (eyes == null || eyes.Length == 0) return false;
            Vector3 mid = Vector3.zero; foreach (var e in eyes) mid += e.transform.position; mid /= eyes.Length;
            var t = eyes[0].transform; Vector3 to = _bsEye - mid; if (to.sqrMagnitude < 1e-4f) return false;
            Vector3 f = t.forward; right = Mathf.Clamp(Vector3.SignedAngle(f, Vector3.ProjectOnPlane(to, t.up), t.up), -35f, 35f); up = Mathf.Clamp(-Vector3.SignedAngle(f, Vector3.ProjectOnPlane(to, t.right), t.right), -30f, 30f);
            k = Mathf.SmoothStep(0f, 1f, _bsW) * Mathf.SmoothStep(0f, 1f, _slDown);
            if (_debug.Value && Time.time > _beLog) { _beLog = Time.time + 8f; Log.LogInfo($"[Bed] her eyes to you: {right:0} to the side, {up:0} up (from where her face points)"); }
            return k > 0f;
        }
        private float _beLog;
        private bool BedSitPos(Camera cam, out Vector3 p) { p = cam.transform.position; if (_bseW <= 0f) return false; p = Vector3.Lerp(p, _bseEye, Mathf.SmoothStep(0f, 1f, _bseW)); return true; }

        /// <summary>The free place: towards the foot of the bed, or if there is no edge left the other way.</summary>
        private bool BedSitSpot(out Vector3 spot, out Vector3 toHer)
        {
            spot = toHer = default; var b = _beSeat.bed; if (b == null) return false;
            Vector3 l = b.InverseTransformPoint(_beSeat.p); float way = l.z + BseBeside < 0.95f ? 1f : -1f;
            spot = b.TransformPoint(l + new Vector3(0f, 0f, way * BseBeside)); toHer = Flat(_beSeat.p - spot).normalized; return true;
        }

        private bool BedSitCan()
        {
            var cam = Camera.main; var pl = PlayerDriver.LocalPlayer;
            if (_bseOn || _bseW > 0f || _bsOn || _bsW > 0f || Time.frameCount - _beFrame > 2 || _beYes || _beSoon || cam == null || !InLobbyNow || InputTaken || !PetYouFree(pl) || pl.stunned || pl.killed) return false;
            float size = pl.playerScale.GetModifiedValue; if (size < 0.7f || size > 1.4f || !BedSitSpot(out var spot, out var toHer)) return false;
            Vector3 d = spot + Vector3.up * 0.1f - cam.transform.position, her = _beSeat.p + Vector3.up * 0.25f - cam.transform.position; float a = Vector3.Angle(cam.transform.forward, d);
            return d.magnitude < 2.6f && a < 22f && a < Vector3.Angle(cam.transform.forward, her) && !CupGameItem(cam, 2.4f);
        }

        private void BedSitStart()
        {
            var cam = Camera.main; var pl = PlayerDriver.LocalPlayer; if (cam == null || pl == null || !BedSitSpot(out var spot, out var toHer)) return;
            _bseOn = true; _bseAt = Time.time; _bseStood = pl.transform.position; _bseEye = spot + Vector3.up * BseEye * pl.playerScale.GetModifiedValue + _beSeat.d * 0.04f;
            Vector3 look = _beSeat.d * 0.75f + toHer * 0.65f; _bseTurn = Mathf.DeltaAngle(cam.transform.eulerAngles.y, Quaternion.LookRotation(look).eulerAngles.y); _bseTurned = 0f; if (_tlLook != null && _tlLook == _evEye) TinyLookAt(null); _evAtYou = true; _evLook = Time.time + 6f; _sfLog = Time.time + 3f; Log.LogInfo("[Bed] you sit down beside her");
        }

        private void BedSitEnd(string why) { if (!_bseOn) return; _bseOn = false; Log.LogInfo("[Bed] you stand up: " + why); }

        private float _sfBy, _sfV, _sfLog = float.MaxValue;
        /// <summary>LateUpdate, after SitTurn: you sit right beside her, further round than her own aim turns her head (it stops short, towards where you stood): her neck and head go the rest of the way.</summary>
        private void SitFace(Giantess g)
        {
            var cam = Camera.main; var h = g.animator.GetBoneTransform(HumanBodyBones.Head); if (h == null || cam == null || _bseW <= 0f && Mathf.Abs(_sfBy) < 0.1f) { _sfBy = _sfV = 0f; return; }
            if (_bhG != g) { if (!MeshPick.MouthPoint(g, out var lip)) return; _bhG = g; _bhFace = h.InverseTransformPoint(lip); }
            Vector3 ahead = Flat(g.transform.forward), face = Flat(h.TransformPoint(_bhFace) - h.position), to = Flat(YouEye(cam) - h.position); if (face.sqrMagnitude < 1e-8f || to.sqrMagnitude < 1e-4f) return;
            float now = Vector3.SignedAngle(ahead, face, Vector3.up), at = Vector3.SignedAngle(ahead, to, Vector3.up), want = 0f;
            if (_bseW > 0f && _siOn && _slLie <= 0f && _tlLook == null && Mathf.Abs(at) < 130f) want = Mathf.Clamp(Mathf.Clamp(at, -88f, 88f) - now, -55f, 55f) * Mathf.SmoothStep(0f, 1f, _bseW);
            _sfBy = Mathf.SmoothDamp(_sfBy, want, ref _sfV, 0.35f, 120f);
            if (Time.time > _sfLog) { _sfLog = float.MaxValue; Log.LogInfo($"[Bed] beside her: you are at {at:0} degrees, her own aim brings her face to {now:0}, the rest {_sfBy:0}"); }
            var neck = g.animator.GetBoneTransform(HumanBodyBones.Neck); float n = neck != null ? 0.45f : 0f;
            if (neck != null) neck.rotation = Quaternion.AngleAxis(_sfBy * n, Vector3.up) * neck.rotation;
            h.rotation = Quaternion.AngleAxis(_sfBy * (1f - n), Vector3.up) * h.rotation;
        }

        private float _stTurn, _stV;
        /// <summary>LateUpdate, first of her poses: sitting she turns to you with her upper body too, not just with her head (its own aim stays).</summary>
        private void SitTurn(Giantess g)
        {
            float want = 0f; var cam = Camera.main; var spine = g.animator.GetBoneTransform(HumanBodyBones.Spine); var chest = g.animator.GetBoneTransform(HumanBodyBones.Chest);
            if (_siOn && _slLie <= 0f && cam != null && _tkGraph.IsValid() && _tkOut.GetWeight() > 0.95f)
            {
                Vector3 to = Flat(YouEye(cam) - g.GetPosition()); float a = to.magnitude < 4f ? Vector3.SignedAngle(Flat(g.transform.forward), to, Vector3.up) : 0f;
                if (_tlLook == null && Mathf.Abs(a) < 130f) want = Mathf.Clamp(a * 0.4f, -32f, 32f);
            }
            _stTurn = Mathf.SmoothDamp(_stTurn, want, ref _stV, 0.7f, 60f); if (Mathf.Abs(_stTurn) < 0.1f || spine == null) return;
            var neck = g.animator.GetBoneTransform(HumanBodyBones.Neck); Quaternion keep = neck != null ? neck.rotation : Quaternion.identity; float part = chest != null ? 0.5f : 1f;
            spine.rotation = Quaternion.AngleAxis(_stTurn * part, Vector3.up) * spine.rotation;
            if (chest != null) chest.rotation = Quaternion.AngleAxis(_stTurn * (1f - part), Vector3.up) * chest.rotation;
            if (neck != null) neck.rotation = keep;
        }

        /// <summary>LateUpdate: your view goes there and back; meanwhile you stay where you are.</summary>
        private void BedSitTick(PlayerDriver pl)
        {
            float dt = Time.deltaTime; if (dt <= 0f || !_bseOn && _bseW <= 0f) return;
            if (!InLobbyNow || pl == null || pl.controller == null) { _bseOn = false; _bseW = 0f; return; }
            if (_bseOn)
            {
                if (_bsOn || Time.frameCount - _beFrame > 2 || _beYes || _beSoon) BedSitEnd("she gets up or lies down");
                else if (pl.footGrabbed || pl.stunned || pl.killed || Time.frameCount - Plugin_Active.HeldFrame <= 3 || TinyInArms) BedSitEnd("something else");
                else if (Time.time - _bseAt > 0.6f && BedStir()) BedSitEnd("you move");
            }
            _bseW = Mathf.MoveTowards(_bseW, _bseOn ? 1f : 0f, dt / (_bseOn ? 1.1f : 0.8f)); if (!_bseOn) return;
            var v = pl.controller.m_Velocity; pl.controller.m_Velocity = new Vector3(0f, Mathf.Min(0f, v.y), 0f); Vector3 back = _bseStood - pl.transform.position; back.y = Mathf.Min(0f, back.y);
            if (back.magnitude > 1.5f) _bseStood = pl.transform.position; else if (back.sqrMagnitude > 1e-6f) try { pl.controller.m_CharacterController.Move(back); } catch { }
            float turned = _bseTurn * Mathf.SmoothStep(0f, 1f, _bseW), by = turned - _bseTurned; _bseTurned = turned;   // you turn round as you sit down
            if (Mathf.Abs(by) > 1e-4f) { var f = HarmonyLib.Traverse.Create(pl).Field("realRotation"); Vector3 now = f.GetValue<Vector3>(); f.SetValue(new Vector3(Mathf.MoveTowards(Mathf.DeltaAngle(0f, now.x), 4f, 60f * dt), now.y + by, now.z)); }
        }
    }
}
