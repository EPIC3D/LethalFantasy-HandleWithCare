using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>
    /// The open barrels of the lobby are full of water: a cup for Akipo at her usual size. You carry one before you (E; slowly, it is heavy; upright, or it would spill), set it down before her (E, looking at her); she bends down
    /// for it, drinks it as small Akipo does a bottle (the same two Mixamo clips, left hand) and crushes it: it falls apart into its staves and hoops. It is gone then until the lobby loads again. What you see meanwhile is a copy, the thing itself is switched off.
    /// </summary>
    public partial class PokeRunner
    {
        private const string BaMesh = "Barrel_02", BaSlow = "hwc_barrel";
        private const float BaRadius = 0.37f, BaHigh = 0.77f, BaReach = 0.4f, BaClose = 0.45f;   // the barrel (m); how far before her it stands (hip heights: as small Akipo to a bottle); her fist closes (s)
        private GameObject _baThing, _baCopy; private Transform _baAim; private Giantess _baTo, _baG; private float _baAimAt, _baK; private bool _baCarry, _baIn; private Coroutine _baRun; private System.Action _dBarrel;
        private Vector3 _baSpot, _baPos, _baHome; private Quaternion _baHomeRot; private float _baFist, _baW, _baSip; private bool _baFree, _baReach, _baPlant;   // _baPlant: the clip has her body only, her soles stay where the game has them
        private PlayableGraph _baGraph; private System.Action _dBarrelPose; private Quaternion _baRot = Quaternion.identity, _baRest = Quaternion.identity; private Vector3 _baSize = Vector3.one, _baMid;

        private string BarrelLine() => _dpAim != null ? "Drop her in" : _brAim != null ? "Pour it into the barrel" : _baCarry ? _asTo != null ? "Pour it into her mouth" : _baTo != null ? "Give her the barrel" : "Put the barrel down" : _baAim != null ? "Pick up the barrel" : null;

        /// <summary>From UpdateCups. True: E is about a barrel now.</summary>
        private bool BarrelTick(PlayerDriver pl, Camera cam, bool may)
        {
            bool held = _cuMine != null || pl.inventoryDriver != null && pl.inventoryDriver.heldItem != null;
            if (_baCarry && (held || pl.footGrabbed || pl.stunned || pl.killed || TinyInArms || GpOn || _hcOn || _youSmall || !FreeButForHer(pl))) { BarrelDown(BarrelGround(pl.transform.position + Flat(cam.transform.forward).normalized * 0.8f), "your hands are needed"); return false; }
            if (Time.time >= _baAimAt)
            {
                _baAimAt = Time.time + 0.1f; _baAim = null; _baTo = _asTo = null;
                if (_baCarry) { _baTo = may ? BarrelFor(pl, cam) : null; _asTo = may ? AsFor(pl, cam) : null; }
                else if (may && _baRun == null && !held && !TinyInArms && !_youSmall && !_pkPalm) _baAim = BarrelAimed(cam, StoneReach(pl) + 0.4f);
            }
            if (DipTick(pl, cam, may) || BrewTick(pl, cam, may)) return true;
            if (!_baCarry && _baAim == null) return false;
            if (!may || !EDown() || CupTyping()) return true;
            _cuUsed = Time.frameCount; _baAimAt = 0f;
            if (!_baCarry) BarrelTake(pl, _baAim);
            else if (_asTo != null) { var s = _asTo; _asTo = null; BarrelHands(pl, false); _baRun = StartCoroutine(AsPourRun(s, pl)); }
            else if (_baTo != null) { var g = _baTo; if (!BdTakes(g, BrewIn(_baThing))) return true; BarrelHands(pl, false); _baTo = null; _baG = g; { var b = BrewOf(_baThing); _bdMore = b != null ? b.more : Potion.None; _bdMuch = b != null ? b.much : 1; _bdMoreMuch = b != null ? b.moreMuch : 0; } _baRun = StartCoroutine(BarrelRun(g, pl)); }
            else BarrelDown(CupSight(cam, StoneReach(pl) + 1f, 0f, QueryTriggerInteraction.Ignore, out var h) && h.normal.y > 0.7f ? h.point : BarrelGround(pl.transform.position + Flat(cam.transform.forward).normalized), "you put it down");
            return true;
        }

        private static Vector3 BarrelGround(Vector3 p) { p.y = TmFloor(p, p.y + 0.5f); return p; }

        private static Transform BarrelAimed(Camera cam, float reach)
        {
            if (!CupSight(cam, reach, 0f, QueryTriggerInteraction.Ignore, out var h)) return null;
            var t = h.collider.transform; for (int i = 0; i < 3 && t != null; i++, t = t.parent) if (t.name.StartsWith(BaMesh) && !t.name.Contains("LOD") && BarrelLook(t.gameObject) != null) return t;
            return null;
        }
        private static MeshFilter BarrelLook(GameObject o) { foreach (var m in o.GetComponentsInChildren<MeshFilter>(true)) if (m.sharedMesh != null && m.sharedMesh.name.StartsWith(BaMesh + "_LOD0", System.StringComparison.Ordinal) && m.GetComponent<MeshRenderer>() != null) return m; return null; }

        /// <summary>Akipo, her usual size, standing about, near enough and in the mood for it.</summary>
        private Giantess BarrelFor(PlayerDriver pl, Camera cam)
        {
            if (_baRun != null || !(_baG is null) || !PetYouFree(pl)) return null;
            foreach (var g in AllGiantesses())
            {
                if (!IsAkipo(g) || g.animator == null || !(TinyG is null) || !CanAnimate(g) || Fidgeting(g) || !PetMoodOk(g) || _petG == g || g.giantessIK == null || TinyClipOf("hwc_picking_up") == null || TinyClipOf("hwc_drinking") == null) continue;
                Vector3 d = Flat(g.GetPosition() - pl.transform.position); if (d.magnitude < BarrelReach(g) + 3f && Vector3.Angle(Flat(cam.transform.forward), d) < 50f) return g;
            }
            return null;
        }

        private static float BarrelReach(Giantess g) => BaReach * HipUnit(g);

        private void BarrelTake(PlayerDriver pl, Transform t)
        {
            var m = t != null ? BarrelLook(t.gameObject) : null; if (m == null) return;
            _baThing = t.gameObject; _baHome = t.position; _baHomeRot = t.rotation; _baFist = 0f; _baSize = m.transform.lossyScale; _baMid = m.sharedMesh.bounds.center; _baRest = Quaternion.Euler(0f, t.eulerAngles.y, 0f);
            _baCopy = new GameObject("HWC.Barrel"); _baCopy.AddComponent<MeshFilter>().sharedMesh = m.sharedMesh; _baCopy.AddComponent<MeshRenderer>().sharedMaterials = m.GetComponent<MeshRenderer>().sharedMaterials; _baCopy.transform.localScale = _baSize;
            _baMesh = m.sharedMesh; BarrelCut(_baMesh); _baThing.SetActive(false); _baAim = null; _baK = 0f; _baPos = t.position + t.rotation * Vector3.Scale(_baMid, _baSize); _baRot = t.rotation; BarrelHands(pl, true); Found("barrel"); BarrelKnock(0.6f); BarrelSlosh(0.8f, 0.15f); Log.LogInfo($"[Barrel] you pick up {t.name}");
        }

        /// <summary>You have it, and are slow; or no longer.</summary>
        private void BarrelHands(PlayerDriver pl, bool on)
        {
            _baCarry = on; if (pl == null) return;
            try
            {
                if (pl.buffManager != null) { var b = pl.buffManager.GetBuff<PlayerBuff>(BaSlow); if (b != null) pl.buffManager.RemoveBuff(b); if (on) pl.buffManager.AddBuff(new PlayerBuffTemplates.SpeedModifier(BaSlow, 36000f, 0.45f)); }
            }
            catch (System.Exception e) { Log.LogWarning("[Barrel] your hands: " + e.Message); }
        }

        /// <summary>The thing itself is there again.</summary>
        private void BarrelDown(Vector3 at, string why)
        {
            if (_baCarry) BarrelHands(PlayerDriver.LocalPlayer, false);
            if (_baCopy != null) Destroy(_baCopy); _baCopy = null; _baIn = false;
            if (_baThing != null)
            {
                foreach (var h in _baThing.GetComponentsInChildren<KiriHLODGroup>(true)) h.isMovingObject = true;
                _baThing.transform.SetPositionAndRotation(at, _baRest); _baThing.SetActive(true); BarrelKnock(0.8f); BarrelSlosh(0.7f, 0.05f); Log.LogInfo("[Barrel] on the ground: " + why);
            }
            _baThing = null;
        }

        /// <summary>Out of the lobby.</summary>
        private void BarrelForget()
        {
            if (_baRun != null) { StopCoroutine(_baRun); _baRun = null; } if (_baCarry) BarrelHands(PlayerDriver.LocalPlayer, false);
            if (_baCopy != null) Destroy(_baCopy); _baCopy = null; if (_baThing != null) _baThing.SetActive(true); _baThing = null; BrewForget(); BarrelFree(null); _baG = _baTo = _asTo = null; _baFist = 0f; _baAim = null; _baIn = false;
        }

        // ---------------------------------------------------------------- hers
        /// <summary>Her body is the game's again.</summary>
        private void BarrelFree(Giantess g) { bool was = _baFree; if (_baGraph.IsValid()) _baGraph.Destroy(); _baFree = _baReach = _baHeld = false; _baW = _baFist = _baArm = _baSip = 0f; if (was && !_baPlant && g != null) FoursLimbs(g, false); _baPlant = false; }

        private bool BarrelOk(Giantess g) => g != null && g.animator != null && InLobbyNow && _baCopy != null && !IsGrown(g) && !IsGrowing(g) && !_shrinking && Time.frameCount - Plugin_Active.HeldFrame > 3 && g.aiLogic != null && g.aiLogic.currentBehaviour is GiantessBehaviourStandIdle;

        private IEnumerator BarrelRun(Giantess g, PlayerDriver pl)
        {
            var ex = g.expressionManager; CharacterType A = CharacterType.Akipo;
            void Face(ExpressionEnum eye, ExpressionEnum mouth) { try { ex.eyeOverride.SetEvent(eye); ex.mouthOverride.SetEvent(mouth); } catch { } }
            var feet = SnapFeet(g); float yLerp = g.yOffsetLerp;
            void End(string why)
            {
                try { if (ex != null) { ex.eyeOverride.ClearEvent(); ex.mouthOverride.ClearEvent(); } } catch { }
                if (_baThing != null) BarrelDown(_baSpot, why); bool posed = _baFree && !_baPlant; BarrelFree(g); _baG = null; _baRun = null;
                if (posed && g != null) { g.yOffsetLerp = yLerp; PlaceFeet(g, feet); try { g.ForceUpdateYOffset(); FoursReground(g); } catch { } }
                if (g != null && InLobbyNow && g.animator != null && g.aiLogic != null && g.aiLogic.currentBehaviour is GiantessBehaviourStandIdle) IdleAnew(g);
            }

            // ---- you set it down before her, she turns to it
            float reach = BarrelReach(g); Vector3 you = pl.transform.position, her = g.GetPosition(), dir = Flat(you - her).normalized; if (dir == Vector3.zero) dir = Flat(g.transform.forward).normalized;
            float off = Flat(you - her).magnitude - reach; if (off < 0.8f && off > -0.8f) dir = Quaternion.AngleAxis(Mathf.Rad2Deg * 1.1f / Mathf.Max(1f, reach), Vector3.up) * dir;   // you stand right there: beside you
            _baSpot = BarrelGround(new Vector3(her.x, you.y, her.z) + dir * reach); Vector3 from = _baPos; Quaternion was = _baRot; float len = Mathf.Clamp(Flat(_baSpot - from).magnitude / 2f, 0.8f, 1.6f);
            Quaternion rot0 = g.GetRotation(), rot1 = Quaternion.LookRotation(dir); float turn = Quaternion.Angle(rot0, rot1);
            Log.LogInfo($"[Barrel] set down before her: you {off + reach:0.0} m from her, she reaches {reach:0.0} m (hip {HipUnit(g):0.0} m), turns {turn:0} deg");
            var brew = BrewIn(_baThing); SayIdle(A, KnThanks() ?? new[] { ("AKIPO_DIALOGUE_CRUCIBLE_GRAB_16", DialogueExpression.Happy), ("AKIPO_DIALOGUE_CRUCIBLE_START_1", DialogueExpression.Happy) }, true); Face(ExpressionEnum.Happy, ExpressionEnum.MouthSmile);   // All this for me? You shouldn't have! / Ah… there it is, the nourishment I was waiting for. Thank you little one!
            for (float t = 0f; t < len; t += Time.deltaTime)
            {
                if (!BarrelOk(g)) { End("something else happened"); yield break; }
                HoldFidgets(g);
                float k = Mathf.SmoothStep(0f, 1f, t / len); BarrelAt(Vector3.Lerp(from, _baSpot + Vector3.up * BaHigh * 0.5f, k) + Vector3.up * 0.25f * Mathf.Sin(k * Mathf.PI), Quaternion.Slerp(was, _baRest, k));
                yield return null;
            }
            BarrelAt(_baSpot + Vector3.up * BaHigh * 0.5f, _baRest); BarrelKnock(0.8f); BarrelSlosh(0.7f, 0.05f);
            if (turn > 6f)
            {   // on her own feet, as the game turns her; only then she bends for it
                var round = TurnOnFeet(g, rot1); while (round.MoveNext()) yield return round.Current;
                if (!BarrelOk(g)) { End("something else happened"); yield break; }
                rot0 = g.GetRotation(); feet = SnapFeet(g); turn = Quaternion.Angle(rot0, rot1); if (turn > 40f) { End("she didn't turn to it"); yield break; }   // (never sliding round)
                for (float t = 0f, l = Mathf.Max(0.3f, turn / 75f); turn > 1f && t < l; t += Time.deltaTime)
                {   // (the little that is left)
                    if (!BarrelOk(g)) { End("something else happened"); yield break; }
                    HoldFidgets(g); g.SetRotation(Quaternion.Slerp(rot0, rot1, Mathf.SmoothStep(0f, 1f, t / l))); PlaceFeet(g, feet); yield return null;
                }
                feet = SnapFeet(g); yLerp = g.yOffsetLerp;
            }

            // ---- down for it, and up with it; her lips; then the empty thing in her fist
            var pick = TinyClipOf("hwc_picking_up"); var drink = TinyClipOf("hwc_drinking"); HoldFidgets(g); _baPlant = true;   // (the clip's wide stance would drag her soles over the ground)
            _baGraph = PlayableGraph.Create("HWC.Barrel"); _baGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime); var mix = AnimationMixerPlayable.Create(_baGraph, 2); var c = new AnimationClipPlayable[2];
            for (int i = 0; i < 2; i++) { c[i] = AnimationClipPlayable.Create(_baGraph, i == 0 ? pick : drink); c[i].SetApplyFootIK(false); c[i].SetApplyPlayableIK(false); c[i].SetSpeed(0); _baGraph.Connect(c[i], 0, mix, i); mix.SetInputWeight(i, 1f - i); }
            var res = AnimationPlayableOutput.Create(_baGraph, "barrel", g.animator); res.SetSourcePlayable(mix); res.SetWeight(0f); _baGraph.Play(); _baFree = true; bool measured = false;
            void Weight(float w) { _baW = w; res.SetWeight(w); var rig = g.attentionManager != null ? g.attentionManager.headRig : null; if (rig != null) rig.weight = Mathf.Min(rig.weight, 1f - w); }   // (her head belongs to the clip)
            for (float t = 0.3f; t < TqUp - 0.6f; t += Time.deltaTime * 0.95f)
            {
                if (!BarrelOk(g) || !_baGraph.IsValid()) { End("something else happened"); yield break; }
                HoldFidgets(g); c[0].SetTime(t); Weight(Mathf.SmoothStep(0f, 1f, (t - 0.3f) / 0.8f)); _baReach = !_baIn && t > TqGrab - 0.9f;
                if (!_baIn && t >= TqGrab) { _baIn = true; _baK = 0f; Sig("Jolt", 0.15f); if (BarrelGrip(g, out var grip, out _)) Log.LogInfo($"[Barrel] her hand is {Vector3.Distance(grip, _baPos):0.0} m from it ({Flat(grip - _baPos).magnitude:0.0} beside, {grip.y - _baPos.y:0.0} above)"); }
                yield return null;
            }
            int sips = 0; bool top = false; float at = 0f; const int Sips = 3;
            for (; at < SipTo + 0.3f; at += Time.deltaTime * 0.9f)
            {
                if (!BarrelOk(g) || !_baGraph.IsValid()) { End("something else happened"); yield break; }
                HoldFidgets(g); float k = Mathf.SmoothStep(0f, 1f, at / 0.7f); mix.SetInputWeight(0, 1f - k); mix.SetInputWeight(1, k); c[0].SetTime(Mathf.Min(TqUp, TqUp - 0.6f + at)); c[1].SetTime(at); Weight(1f);
                if (at > SipFrom + 0.6f) Face(ExpressionEnum.Happy, at < SipTo - 0.7f ? ExpressionEnum.MouthO : ExpressionEnum.MouthSmile);
                _baSip = Mathf.SmoothStep(0f, 1f, (at - SipFrom - 0.3f) / 1f) * (1f - Mathf.SmoothStep(0f, 1f, (at - SipTo + 1.3f) / 1f));
                if (!top && at > SipTop) { top = true; DrinkSound(g, "Cup", ++sips >= Sips); if (sips >= Sips) BarrelEmpty(); }
                if (!measured && top) { measured = true; if (MeshPick.MouthPoint(g, out var lip)) Log.LogInfo($"[Barrel] at her lips: {Vector3.Distance(lip, _baPos):0.00} m to the middle of it"); }
                if (at > SipTo && sips < Sips) { at = SipFrom; top = false; }   // (her hand is in the same place at both)
                yield return null;
            }
            Face(ExpressionEnum.Smug, ExpressionEnum.MouthSmile); bool burst = false; const float Len = BaClose + 1.1f;
            for (float t = 0f; t < Len; t += Time.deltaTime)
            {
                if (!burst && !BarrelOk(g) || !_baGraph.IsValid() || g == null || g.animator == null || !InLobbyNow || !(g.aiLogic?.currentBehaviour is GiantessBehaviourStandIdle)) { End("something else happened"); yield break; }
                HoldFidgets(g); c[1].SetTime(at); _baFist = Mathf.SmoothStep(0f, 1f, t / BaClose) * (1f - Mathf.SmoothStep(0f, 1f, (t - BaClose - 0.5f) / 0.5f)); Weight(1f - Mathf.SmoothStep(0f, 1f, (t - BaClose - 0.35f) / 0.75f));
                if (!burst && t > BaClose * 0.6f) { burst = true; BarrelBurst(g); }
                yield return null;
            }
            Face(ExpressionEnum.Happy, ExpressionEnum.MouthSmile);
            if (brew == Potion.None || !KnDislikes(brew)) SayIdle(A, new[] { ("AKIPO_DIALOGUE_CRUCIBLE_EAT_4", DialogueExpression.Happy), ("AKIPO_DIALOGUE_CRUCIBLE_HUNGRY_7", DialogueExpression.Smile) }, true);   // Oh my, that was delicious… exactly what I needed / I really liked that! Is it okay if I ask for more?
            if (_moods.TryGetValue(g, out var m)) { m.annoyance = Mathf.Max(0f, m.annoyance - 1f); m.goodwill = Mathf.Min(GoodwillCap(m), m.goodwill + 1.5f); }
            End("over"); if (brew != Potion.None) BdDrunk(g, brew);
        }

        /// <summary>LateUpdate: her arm the last bit to it; her fist.</summary>
        private float _baArm;
        private void BarrelPose()
        {
            var g = _baG; if (g is null || g == null || g.animator == null) return; var an = g.animator;
            _baArm = Mathf.MoveTowards(_baArm, _baReach ? 1f : 0f, Time.deltaTime / 0.8f); if (_baArm > 0f) TinyArm(g, _baSpot + Vector3.up * BaHigh * 0.5f, Mathf.SmoothStep(0f, 1f, _baArm), true);
            if (_baIn && BarrelGrip(g, out var at, out var held)) { var own = an.GetBoneTransform(HumanBodyBones.LeftHand); _baHoldAt = own.InverseTransformPoint(at); _baHoldRot = Quaternion.Inverse(own.rotation) * held; _baHeld = true; BarrelFingers(an, at, BarrelTurn(held) * Vector3.up, 0.009f * HipUnit(g), Mathf.SmoothStep(0f, 1f, _baK) * (1f - _baFist)); }
            if (_baFist <= 0f) return;
            Transform hand = an.GetBoneTransform(HumanBodyBones.LeftHand), mid = an.GetBoneTransform(HumanBodyBones.LeftMiddleProximal), index = an.GetBoneTransform(HumanBodyBones.LeftIndexProximal), little = an.GetBoneTransform(HumanBodyBones.LeftLittleProximal) ?? an.GetBoneTransform(HumanBodyBones.LeftRingProximal); if (hand == null || mid == null || index == null || little == null) return;
            Vector3 along = (mid.position - hand.position).normalized, palm = Vector3.Cross((index.position - little.position).normalized, along).normalized, axis = Vector3.Cross(along, palm);
            for (int f = 0; f < 4; f++) for (int j = 0; j < 3; j++) { var b = an.GetBoneTransform(HumanBodyBones.LeftIndexProximal + 3 * f + j); if (b != null) b.rotation = Quaternion.AngleAxis((j == 1 ? 38f : 24f) * _baFist, axis) * b.rotation; }
        }

        private Vector3 _baHoldAt; private Quaternion _baHoldRot; private bool _baHeld;   // where it is in her hand, worked out before her fingers are laid on it

        /// <summary>She holds it level (it is full); only to drink it tips as her hand does.</summary>
        private Quaternion BarrelTurn(Quaternion held) { Vector3 side = Flat(held * Vector3.forward); return Quaternion.Slerp(side.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(side) : _baRest, held, _baSip); }

        /// <summary>Whatever of her fingers would be inside the barrel is laid on its side: joint by joint, from the knuckles out.</summary>
        private static void BarrelFingers(Animator an, Vector3 mid, Vector3 axis, float thick, float w)
        {
            if (w <= 0f) return; float r = BaRadius + thick;
            for (int f = 0; f < 5; f++)
                for (int j = 0; j < 3; j++)
                {
                    int id = (int)HumanBodyBones.LeftThumbProximal + 3 * f + j; var b = an.GetBoneTransform((HumanBodyBones)id); if (b == null) continue;
                    var next = j < 2 ? an.GetBoneTransform((HumanBodyBones)(id + 1)) : null; var before = j > 0 ? an.GetBoneTransform((HumanBodyBones)(id - 1)) : null; if (next == null && j < 2) continue;
                    Vector3 end = next != null ? next.position : b.childCount > 0 ? b.GetChild(0).position : before != null ? b.position + (b.position - before.position) * 0.8f : b.position; if ((end - b.position).sqrMagnitude < 1e-8f) continue;
                    for (int n = 0; n < 2; n++)
                    {   // (turning it about its joint doesn't quite reach the spot: once more)
                        Vector3 outward = Vector3.ProjectOnPlane(end - mid, axis); float d = outward.magnitude; if (d >= r || d < 1e-4f) break;
                        var q = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(end - b.position, end + outward * ((r - d) / d) - b.position), w); end = b.position + q * (end - b.position); b.rotation = q * b.rotation;
                    }
                }
        }

        // ---------------------------------------------------------------- what it is made of
        private static Mesh _baMesh, _baCutOf, _baDry, _baWet; private static Vector3 _baWetAt; private static readonly List<(Mesh mesh, Vector3 mid)> _baParts = new List<(Mesh, Vector3)>();

        /// <summary>Its staves, hoops and boards are separate in the mesh: each a mesh of its own (round its middle), and all of them together without the water.</summary>
        private static void BarrelCut(Mesh from)
        {
            if (_baCutOf == from && from != null) return; _baCutOf = from; _baDry = _baWet = null; _baParts.Clear(); Mesh own = null;
            try
            {
                var src = from.isReadable ? from : own = BagMeshCopy(from); var v = src.vertices; var n = src.normals; var uv = src.uv; var uv2 = src.uv2; var col = src.colors32; var tan = src.tangents; var t = src.triangles;
                var up = new List<int>(); var ids = new Dictionary<Vector3Int, int>(); var id = new int[v.Length]; int Top(int x) { while (up[x] != x) x = up[x] = up[up[x]]; return x; }
                for (int i = 0; i < v.Length; i++) { var k = Vector3Int.RoundToInt(v[i] * 5000f); if (!ids.TryGetValue(k, out id[i])) { ids[k] = id[i] = up.Count; up.Add(up.Count); } }
                for (int i = 0; i + 2 < t.Length; i += 3) { up[Top(id[t[i + 1]])] = Top(id[t[i]]); up[Top(id[t[i + 2]])] = Top(id[t[i]]); }
                var sets = new Dictionary<int, List<int>>(); for (int i = 0; i + 2 < t.Length; i += 3) { int k = Top(id[t[i]]); if (!sets.TryGetValue(k, out var l)) sets[k] = l = new List<int>(); l.Add(t[i]); l.Add(t[i + 1]); l.Add(t[i + 2]); }
                Mesh Part(List<int> tris, Vector3 mid)
                {
                    var map = new Dictionary<int, int>(); var use = new List<int>(); var o = new int[tris.Count]; for (int i = 0; i < o.Length; i++) { if (!map.TryGetValue(tris[i], out int k)) { map[tris[i]] = k = use.Count; use.Add(tris[i]); } o[i] = k; }
                    T[] Of<T>(T[] a) { if (a == null || a.Length != v.Length) return null; var b = new T[use.Count]; for (int i = 0; i < b.Length; i++) b[i] = a[use[i]]; return b; }
                    var p = Of(v); for (int i = 0; i < p.Length; i++) p[i] -= mid; var m = new Mesh { name = "HWC.BarrelPart", vertices = p }; var a1 = Of(n); if (a1 != null) m.normals = a1; var a2 = Of(uv); if (a2 != null) m.uv = a2; var a3 = Of(uv2); if (a3 != null) m.uv2 = a3; var a4 = Of(col); if (a4 != null) m.colors32 = a4; var a5 = Of(tan); if (a5 != null) m.tangents = a5;
                    m.triangles = o; m.RecalculateBounds(); return m;
                }
                float high = from.bounds.size.y, foot = from.bounds.min.y; var dry = new List<int>(); int wet = 0;
                foreach (var l in sets.Values)
                {
                    var b = new Bounds(v[l[0]], Vector3.zero); foreach (int i in l) b.Encapsulate(v[i]);
                    if (b.size.y < 0.05f * high && b.center.y - foot > 0.4f * high && b.size.x > 0.5f * high) { wet++; _baWet = Part(l, b.center); _baWetAt = b.center; continue; }   // the water
                    dry.AddRange(l); _baParts.Add((Part(l, b.center), b.center));
                }
                _baDry = Part(dry, Vector3.zero); Log.LogInfo($"[Barrel] made of {_baParts.Count} parts, water {wet}");
            }
            catch (System.Exception e) { _baParts.Clear(); _baDry = null; Log.LogWarning("[Barrel] its parts: " + e.Message); }
            finally { if (own != null) Destroy(own); }
        }

        private void BarrelEmpty() { BrewGone(_baThing, true); if (_baCopy != null && _baDry != null) _baCopy.GetComponent<MeshFilter>().sharedMesh = _baDry; }

        /// <summary>Falls apart in her hand: its parts drop, bounce, lie about and are gone.</summary>
        private IEnumerator BarrelFall(Material[] mats, Vector3 mid, Quaternion rot, Vector3 size, float ground)
        {
            var all = new List<GameObject>(); var speed = new List<Vector3>(); var spin = new List<Vector3>();
            foreach (var (mesh, at) in _baParts)
            {
                var o = new GameObject("HWC.BarrelPart"); o.AddComponent<MeshFilter>().sharedMesh = mesh; o.AddComponent<MeshRenderer>().sharedMaterials = mats; Vector3 off = rot * Vector3.Scale(at - _baMid, size); o.transform.SetPositionAndRotation(mid + off, rot); o.transform.localScale = size;
                all.Add(o); speed.Add(off.normalized * Random.Range(0.8f, 2.6f) + Vector3.up * Random.Range(0f, 1.5f)); spin.Add(Random.onUnitSphere * Random.Range(120f, 420f));
            }
            const float Stay = 7f; bool hit = false; int loose = 7; float looseAt = 0.08f;
            for (float t = 0f; t < Stay + 1f && InLobbyNow; t += Time.deltaTime)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f); if (loose > 0 && t > looseAt) { loose--; looseAt = t + Random.Range(0.03f, 0.12f); BarrelTick(0.3f); }   // (knocking against each other as they come apart)
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i] == null) continue; var x = all[i].transform; if (t > Stay) x.localScale = size * Mathf.Clamp01(Stay + 1f - t);
                    if (speed[i] == Vector3.zero) continue; speed[i] += Vector3.down * 9.81f * dt; Vector3 p = x.position + speed[i] * dt;
                    if (p.y < ground + 0.07f)
                    {
                        p.y = ground + 0.07f; if (!hit) { hit = true; BarrelKnock(0.5f); }
                        if (speed[i].y < -0.5f) BarrelTick(Mathf.Clamp(-speed[i].y / 12f, 0.12f, 0.7f));
                        if (speed[i].y > -1.2f) { speed[i] = Vector3.zero; Vector3 e = x.eulerAngles; x.rotation = Quaternion.Euler(90f, e.y, 0f); x.position = p; continue; }   // it lies there
                        speed[i] = new Vector3(speed[i].x * 0.55f, -speed[i].y * 0.28f, speed[i].z * 0.55f); spin[i] *= 0.5f;
                    }
                    x.position = p; x.rotation = Quaternion.AngleAxis(spin[i].magnitude * dt, spin[i].normalized) * x.rotation;
                }
                yield return null;
            }
            foreach (var o in all) if (o != null) Destroy(o);
        }

        /// <summary>The thing itself stays away, at its old place, until the lobby loads again.</summary>
        private void BarrelBurst(Giantess g)
        {
            BrewGone(_baThing); Vector3 mid = _baPos; if (_baCopy != null) { if (_baParts.Count > 0) StartCoroutine(BarrelFall(_baCopy.GetComponent<MeshRenderer>().sharedMaterials, mid, _baRot, _baSize, _baSpot.y)); Destroy(_baCopy); } _baCopy = null; _baIn = false; _baThing = null;
            BarrelDust(mid);
            BarrelGame(SoundType.BuildingWoodDestruction, 0.6f); Sig("Jolt", 0.4f); Log.LogInfo($"[Barrel] she crushes it, {_baParts.Count} parts");
        }

        private void BarrelDust(Vector3 mid)
        {
            var dust = MakeSparks(null, new Color(0.55f, 0.42f, 0.3f));
            if (dust != null) { dust.name = "HWC.BarrelDust"; dust.transform.position = mid; var m = dust.main; m.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.4f); m.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.1f); m.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.2f); m.gravityModifier = 0.4f; m.maxParticles = 200; dust.Emit(60); Destroy(dust.gameObject, 3f); }
        }

        /// <summary>Where a thing in her left hand is, and which way is up for it (as PlaceCups does it for small Akipo).</summary>
        private static bool BarrelGrip(Giantess g, out Vector3 grip, out Quaternion turn)
        {
            grip = default; turn = Quaternion.identity; Transform B(HumanBodyBones b) => g.animator.GetBoneTransform(b);
            Transform hand = B(HumanBodyBones.LeftHand), mid = B(HumanBodyBones.LeftMiddleProximal), tip = B(HumanBodyBones.LeftMiddleDistal), thumb = B(HumanBodyBones.LeftThumbDistal), index = B(HumanBodyBones.LeftIndexProximal), little = B(HumanBodyBones.LeftLittleProximal) ?? B(HumanBodyBones.LeftRingProximal);
            if (hand == null || mid == null || index == null || little == null) return false;
            Vector3 up = (index.position - little.position).normalized, palm = Vector3.Cross(up, (mid.position - hand.position).normalized).normalized; grip = tip != null && thumb != null ? (mid.position + tip.position + thumb.position) / 3f : mid.position + palm * 0.04f * HipUnit(g);
            Vector3 open = Vector3.ProjectOnPlane(grip - mid.position, up); if (open.sqrMagnitude < 1e-6f) open = palm; grip = mid.position + open.normalized * (BaRadius + 0.014f * HipUnit(g));   // its side against her palm, not in it
            turn = Quaternion.LookRotation(Vector3.Cross(-open.normalized, up), up); return true;
        }

        /// <summary>Its middle here.</summary>
        private void BarrelAt(Vector3 mid, Quaternion q) { _baPos = mid; _baRot = q; }

        /// <summary>Right before rendering.</summary>
        private void BarrelPlace()
        {
            var t = _baCopy.transform; var cam = Camera.main; float dt = Time.deltaTime; Vector3 at = _baPos; Quaternion turn = _baRot;
            if (_baCarry)
            {   // hugged before your chest: you just see over it. Up from the ground first
                var pl = PlayerDriver.LocalPlayer; if (pl == null || cam == null) return; _baK = Mathf.MoveTowards(_baK, 1f, dt / 0.7f); float k = Mathf.SmoothStep(0f, 1f, _baK);
                Vector3 f = Flat(cam.transform.forward); if (f.sqrMagnitude < 1e-4f) f = Flat(cam.transform.up); f.Normalize(); float v = pl.controller != null ? Mathf.Clamp01(Flat(pl.controller.m_CharacterController.velocity).magnitude / 1.5f) : 0f, step = Time.time * 5.5f;   // heavy: it sways as you walk
                Vector3 own = cam.transform.position + f * 0.72f + Vector3.down * (0.6f - 0.022f * v * Mathf.Abs(Mathf.Sin(step))) + Vector3.Cross(Vector3.up, f) * 0.02f * v * Mathf.Sin(step); Quaternion hold = Quaternion.AngleAxis(1.6f * v * Mathf.Sin(step), f) * Quaternion.LookRotation(f);
                if (_baK <= 0.05f || _baK < 1f && _baFrom == Vector3.zero) { _baFrom = _baPos; _baFromRot = _baRot; }
                at = Vector3.Lerp(_baFrom, own, k); turn = Quaternion.Slerp(_baFromRot, hold, k); if (_baK >= 1f) _baFrom = Vector3.zero;
                t.localScale = _baSize; t.rotation = turn; t.position = at - turn * Vector3.Scale(_baMid, _baSize); if (_baK >= 1f) BarrelAt(at, turn);
                if (v > 0.35f && Time.time > _baSloshAt) BarrelSlosh(0.35f + 0.35f * v, 0f); return;
            }
            if (_baIn && !(_baG is null) && _baG != null && _baG.animator != null && _baHeld)
            {
                var own = _baG.animator.GetBoneTransform(HumanBodyBones.LeftHand); Vector3 grip = own.TransformPoint(_baHoldAt); Quaternion held = own.rotation * _baHoldRot;
                _baK = Mathf.MoveTowards(_baK, 1f, dt / 0.35f); float k = Mathf.SmoothStep(0f, 1f, _baK); Vector3 mid = Vector3.Lerp(_baSpot + Vector3.up * BaHigh * 0.5f, grip, k); 
                BarrelAt(mid, Quaternion.Slerp(_baRest, BarrelTurn(held), k));
            }
            float q = _baFist; t.localScale = Vector3.Scale(_baSize, new Vector3(1f - 0.2f * q, 1f + 0.04f * q, 1f - 0.2f * q)); t.rotation = _baRot; t.position = _baPos - _baRot * Vector3.Scale(_baMid, _baSize);
        }
        private Vector3 _baFrom; private Quaternion _baFromRot;

        // ---------------------------------------------------------------- what you hear
        private AudioSource _baAudio; private readonly AudioClip[] _baSlosh = new AudioClip[4]; private int _baSloshLast; private float _baSloshAt;

        private static void BarrelGame(SoundType what, float loud) { var pl = PlayerDriver.LocalPlayer; try { if (pl != null) pl.cameraAudioSFX.PlayAudioOneshot(what, loud); } catch (System.Exception e) { Log.LogWarning("[Barrel] sound: " + e.Message); } }
        private static void BarrelKnock(float loud) => BarrelGame(SoundType.PropWood, loud);

        private AudioSource _baTicks; private readonly AudioClip[] _baTick = new AudioClip[5]; private float _baTickAt;
        /// <summary>One piece of wood on the ground or on another: many of them make the clatter.</summary>
        private void BarrelTick(float loud)
        {
            if (Time.time - _baTickAt < 0.018f) return; _baTickAt = Time.time;
            int i = Random.Range(0, _baTick.Length); if (_baTick[i] == null) _baTick[i] = MakeTick(i);
            if (_baTicks == null) { _baTicks = gameObject.AddComponent<AudioSource>(); _baTicks.playOnAwake = false; _baTicks.spatialBlend = 0f; }
            var mine = PlayerDriver.LocalPlayer != null ? PlayerDriver.LocalPlayer.cameraAudioSFX : null; if (mine != null && mine.audioSource != null) _baTicks.outputAudioMixerGroup = mine.audioSource.outputAudioMixerGroup;
            _baTicks.pitch = Random.Range(0.85f, 1.2f); _baTicks.PlayOneShot(_baTick[i], loud * _touchVolume.Value);
        }

        /// <summary>Built-in: a dry stave: a click and three short tones that don't fit together.</summary>
        private static AudioClip MakeTick(int seed)
        {
            const int rate = 44100; const float len = 0.16f; int n = (int)(rate * len); var d = new float[n]; var rnd = new System.Random(31 + seed); float hz = 380f + 95f * seed, peak = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate, w = 2f * Mathf.PI * hz * t;
                d[i] = (Mathf.Sin(w) * Mathf.Exp(-t * 38f) + 0.6f * Mathf.Sin(w * 2.57f) * Mathf.Exp(-t * 62f) + 0.35f * Mathf.Sin(w * 4.31f) * Mathf.Exp(-t * 95f) + 0.5f * (float)(rnd.NextDouble() * 2 - 1) * Mathf.Exp(-t * 330f)) * Mathf.Clamp01(t / 0.0008f) * Mathf.Clamp01((len - t) / 0.02f);
                peak = Mathf.Max(peak, Mathf.Abs(d[i]));
            }
            for (int i = 0; i < n; i++) d[i] *= 0.8f / peak;
            var c = AudioClip.Create("HWC.Stave", n, 1, rate, false); c.SetData(d, 0); return c;
        }

        /// <summary>The water in it moves; never the same one twice running.</summary>
        private void BarrelSlosh(float loud, float after)
        {
            _baSloshAt = Time.time + after + Random.Range(0.95f, 1.3f);
            int i = _baSloshLast = (_baSloshLast + Random.Range(1, _baSlosh.Length)) % _baSlosh.Length; if (_baSlosh[i] == null) _baSlosh[i] = MakeSlosh(i);
            if (_baAudio == null) { _baAudio = gameObject.AddComponent<AudioSource>(); _baAudio.playOnAwake = false; _baAudio.spatialBlend = 0f; }
            var mine = PlayerDriver.LocalPlayer != null ? PlayerDriver.LocalPlayer.cameraAudioSFX : null; if (mine != null && mine.audioSource != null) _baAudio.outputAudioMixerGroup = mine.audioSource.outputAudioMixerGroup;   // follows the game's volume
            _baAudio.pitch = Random.Range(0.9f, 1.1f); _baAudio.clip = _baSlosh[i]; _baAudio.volume = Mathf.Clamp01(loud * _touchVolume.Value); _baAudio.PlayDelayed(after);
        }

        /// <summary>Built-in: a soft wash of low noise from one side to the other, and a few bubbles.</summary>
        private static AudioClip MakeSlosh(int seed)
        {
            const int rate = 44100; const float len = 0.85f; int n = (int)(rate * len); var d = new float[n]; var rnd = new System.Random(11 + seed); float low = 0f, band = 0f, top = 0.18f + 0.05f * seed, peak = 0f;
            for (int i = 0; i < n; i++)
            {   // a band of noise, its pitch rising and falling with the wave
                float t = (float)i / rate, a = Mathf.Exp(-Mathf.Pow((t - top) / 0.13f, 2f)) + 0.55f * Mathf.Exp(-Mathf.Pow((t - top - 0.32f) / 0.12f, 2f)), hz = 260f + 520f * a, f = 2f * Mathf.Sin(Mathf.PI * hz / rate);
                float x = (float)(rnd.NextDouble() * 2 - 1); low += f * band; float high = x - low - 0.55f * band; band += f * high; d[i] = band * a * 0.8f;
            }
            for (int b = 0; b < 5 + seed; b++)
            {   // bubbles: short, rising
                float at = 0.08f + (float)rnd.NextDouble() * 0.55f, hz = 320f + (float)rnd.NextDouble() * 480f, loud = 0.12f + (float)rnd.NextDouble() * 0.2f; double ph = 0;
                for (int i = (int)(at * rate); i < n; i++) { float t = (float)i / rate - at; if (t > 0.09f) break; ph += 2 * System.Math.PI * hz * (1f + 5f * t) / rate; d[i] += (float)System.Math.Sin(ph) * loud * Mathf.Clamp01(t / 0.004f) * Mathf.Exp(-t * 45f); }
            }
            for (int i = 0; i < n; i++) { d[i] *= Mathf.Clamp01((n - i) / (0.05f * rate)); peak = Mathf.Max(peak, Mathf.Abs(d[i])); }
            if (peak > 0f) for (int i = 0; i < n; i++) d[i] *= 0.75f / peak;
            var c = AudioClip.Create("HWC.Slosh", n, 1, rate, false); c.SetData(d, 0); return c;
        }
    }
}
