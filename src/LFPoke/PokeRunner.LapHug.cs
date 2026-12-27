using BepInEx.Configuration;
using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// In Akipo's lap while she caresses you: stroke her belly and she hugs you – both hands close around you,
    /// she leans over you a little; after a few pokes / strokes on her belly L puts your ear on it (the listening mode). No camera, no lock – but her arms are a railing: keep
    /// pushing outward for a moment (hops help) and she lets go; after a while without stroking / listening she goes back to caressing.
    /// </summary>
    public partial class PokeRunner
    {
        private ConfigEntry<bool> _lapHugEnabled;
        private ConfigEntry<int> _lapHugAsks;
        private ConfigEntry<float> _lapHugIdle;
        private ConfigEntry<float> _lapHugGap, _lapHugLean, _lapHugRaise, _lapHugHold;

        private void BindLapHug(ConfigFile cfg)
        {
            _lapHugEnabled = cfg.Bind("LapHug", "Enabled", true, "In Akipo's lap, while she caresses you: stroke her belly and she hugs you. Her arms hold you like a railing: keep pushing outward and she lets go.");
            _lapHugAsks = cfg.Bind("LapHug", "Strokes", 2, "How many strokes on her belly ask for the hug (one long stroke counts as several).");
            _lapHugIdle = cfg.Bind("LapHug", "IdleSeconds", 30f, "Neither stroking her belly nor listening to it for this long: she lets go and caresses you again (0 = she keeps holding you).");
            _lapHugGap = cfg.Bind("LapHug", "HandDistance", 0.055f, "How far from you her palms stay (in units of her hip height). Raise it if her hands cut into your view.");
            _lapHugRaise = cfg.Bind("LapHug", "HandRaise", 0.02f, "How much higher than your middle her palms hold you (in units of her hip height).");
            _lapHugHold = cfg.Bind("LapHug", "HoldSeconds", 1.5f, "How long you have to push against her arms before she lets you out (0 = her arms don't hold you back).");
            _lapHugLean = cfg.Bind("LapHug", "Lean", 10f, "How far she leans over you (degrees).");
        }

        private bool _hugOn, _hugGoalOn;
        private float _hugW, _hugAt, _hugLastAt = -999f, _hugTalkAt;
        private int _lapStrokes; private float _lapStrokeAt = -99f;   // strokes on her belly in her lap
        private Vector3 _hugFrom, _hugC, _hugCV;   // where you were (in her space), the smoothed middle of you

        private static readonly (string, DialogueExpression)[] HugStartLines =
        {
            ("AKIPO_DIALOGUE_EVENT_HUG_INTRO_F_2", DialogueExpression.Glowing),      // Easy... easy... there. Ah...
            ("AKIPO_DIALOGUE_EVENT_HUG_INTRO_I_3", DialogueExpression.Happy),        // Ah... what about a big ol' hug?
        };
        private static readonly (string, DialogueExpression)[] HugAgainLines =
        {
            ("AKIPO_DIALOGUE_EVENT_HUG_RESTART_1", DialogueExpression.OpenSmile),    // Craving more hugs?
            ("AKIPO_DIALOGUE_EVENT_HUG_RESTART_2", DialogueExpression.Laugh),        // Already? I mean I'm not complaining!
            ("AKIPO_DIALOGUE_EVENT_HUG_RESTART_3", DialogueExpression.Glowing),      // I was honestly hoping you'd ask!
        };
        private static readonly (string, DialogueExpression)[] HugLines =
        {
            ("AKIPO_DIALOGUE_EVENT_HUG_INTRO_MAIDEN_1", DialogueExpression.Glowing),   // How's the hug?
            ("AKIPO_DIALOGUE_EVENT_HUG_HEARTBEAT_6", DialogueExpression.Glowing),    // I'm glad that my heartbeat puts you at ease
        };
        private static readonly (string, DialogueExpression)[] HugEndLines =
        {
            ("AKIPO_DIALOGUE_EVENT_HUG_EXIT_1", DialogueExpression.Smile),           // As much as I'd like, I can't hug you forever
            ("AKIPO_DIALOGUE_EVENT_HUG_EXIT_2", DialogueExpression.Happy),           // But you can always ask for more hugs later!
        };

        private float _hugPush; private bool _hugClosed; private Vector3 _hugAnchor; private float _hugFloor;
        private readonly BoxCollider[] _hugWalls = new BoxCollider[4];   // left hand, left forearm, right hand, right forearm

        /// <summary>Her closed arms as a railing around you.</summary>
        private void HugWalls(Animator an, bool on, float u, float h, float floor)
        {
            for (int i = 0; i < _hugWalls.Length; i++)
            {
                bool left = i < 2, palm = i % 2 == 0;
                Transform a = null, b = null;
                if (on)
                {
                    var hand = an.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                    a = palm ? hand : an.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                    b = palm ? an.GetBoneTransform(left ? HumanBodyBones.LeftMiddleDistal : HumanBodyBones.RightMiddleDistal) : hand;
                }
                if (a == null || b == null) { if (_hugWalls[i] != null) _hugWalls[i].enabled = false; continue; }
                if (_hugWalls[i] == null)
                {
                    var go = new GameObject("HWC.HugRail"); DontDestroyOnLoad(go);
                    go.AddComponent<Rigidbody>().isKinematic = true;
                    _hugWalls[i] = go.AddComponent<BoxCollider>();
                    go.layer = 19; go.AddComponent<PhysicsObject>();
                }
                // an upright wall along the bone, from her lap to well above your head
                Vector3 d = b.position - a.position; d.y = 0f;
                if (d.sqrMagnitude < 1e-8f) { _hugWalls[i].enabled = false; continue; }
                Vector3 mid = (a.position + b.position) * 0.5f; mid.y = floor + 1.25f * h;
                _hugWalls[i].transform.SetPositionAndRotation(mid, Quaternion.LookRotation(d, Vector3.up));
                _hugWalls[i].size = new Vector3(0.02f * u, 3f * h, d.magnitude + 0.02f * u);
                _hugWalls[i].enabled = true;
            }
        }

        private void HugReset()
        {
            _hugClosed = false; _hugPush = 0f; HugWalls(null, false, 1f, 1f, 0f);
            _hugOn = _hugGoalOn = false; _hugW = 0f; _lapStrokes = 0; _lapBellyTouches = 0;
        }

        /// <summary>LateUpdate, after the caressing arm: ask for / end the hug (strokes on her belly), and lay both arms around you.</summary>
        private void LapHug(Giantess g, PlayerDriver pl, bool hop)
        {
            var cc = pl != null && pl.controller != null ? pl.controller.m_CharacterController : null;
            if (cc == null) { HugReset(); return; }
            float u = HipUnit(g), h = PlayerHeight(pl);
            bool ready = _petReach && _lapOn && _petW >= 1f;
            Vector3 here = g.transform.InverseTransformPoint(pl.transform.position);

            if (!_hugOn)
            {
                if (!ready || !_lapHugEnabled.Value || Time.time - _lapStrokeAt > 6f) _lapStrokes = 0;
                else
                {
                    if (_lapStrokes >= Mathf.Max(1, _lapHugAsks.Value))
                    {
                        _hugOn = true; _lapStrokes = 0; _hugAt = Time.time; _hugPush = 0f; _hugClosed = false; _hugFrom = here; _hugTalkAt = Time.time + 9f;
                        SayIdle(CharacterType.Akipo, InRole(RoleMoment.HugStart, Time.time - _hugLastAt < 300f ? HugAgainLines : HugStartLines));
                        PetRustle(1f, 1f);   // her sleeves close around you
                        Found("hug"); Log.LogInfo("[LapHug] she hugs you");
                    }
                }
            }
            else
            {
                Vector3 moved = g.transform.TransformVector(here - _hugFrom); moved.y = 0f;
                float t = Time.time - _hugAt;
                if (t < 1f) _hugFrom = here;   // (still landing / settling)
                _hugLastAt = Time.time;
                // closed: a railing. Pushing outward against it wears it down (a hop counts extra); standing still she holds on.
                if (_listenG == g) _hugListenAt = Time.time;
                if (HugListening) { _hugPush = 0f; _hugFrom = here; moved = Vector3.zero; hop = false; }   // ear on her belly: she keeps holding you there
                else if (_hugClosed)
                {
                    Vector3 wish = pl.controller.m_WishDir; wish.y = 0f;
                    Vector3 vel = cc.velocity; vel.y = 0f;
                    bool push = wish.sqrMagnitude > 0.1f && Vector3.Dot(wish.normalized, g.transform.forward) > -0.3f && vel.magnitude < 1.5f * h;
                    _hugPush = Mathf.Max(0f, _hugPush + (push ? Time.deltaTime : -0.5f * Time.deltaTime) + (hop ? 0.5f : 0f));
                }
                bool away = _hugClosed ? _hugPush >= _lapHugHold.Value && (_lapHugHold.Value > 0f || hop || moved.magnitude > 0.6f * h) || moved.magnitude > 1.6f * h
                                       : t >= 1f && (hop || moved.magnitude > 0.6f * h);
                // no stroking, no listening for a while: back to caressing you
                if (_listenG == g || (_handsG == g && _handsW > 0f && _handsPart == BodyPart.Tummy)) _lapStrokeAt = Time.time;
                bool idle = _lapHugIdle.Value > 0f && Time.time - Mathf.Max(_lapStrokeAt, _hugAt) > _lapHugIdle.Value;
                if (!_petReach || !_lapOn || away || idle)
                {
                    _hugOn = _hugClosed = false; HugWalls(null, false, 1f, 1f, 0f); _lapStrokes = 0;
                    PetRustle(0.7f, 0.8f);
                    Log.LogInfo($"[LapHug] she lets go{(idle ? " (nothing for a while): caressing again" : "")}");
                    if (_petReach && t > 3f) SayIdle(CharacterType.Akipo, HugEndLines);
                }
                else if (Time.time > _hugTalkAt && _sleep == SleepPhase.Awake) { _hugTalkAt = Time.time + Random.Range(25f, 40f); SayIdle(CharacterType.Akipo, InRole(RoleMoment.HugTalk, HugLines)); }
            }

            _hugW = Mathf.MoveTowards(_hugW, _hugOn ? 1f : 0f, Time.deltaTime * (_hugOn ? 0.6f : 1.2f));
            if (_hugW <= 0f) { _hugGoalOn = false; return; }

            float w = Mathf.SmoothStep(0f, 1f, _hugW);
            bool listening = _listenG == g || HugListening;
            if (_hugClosed && !listening && ListenOpen(g)) HugOfferListen(g, cc);

            var an = g.animator;
            Vector3 fwd = g.transform.forward, right = g.transform.right, up = Vector3.up;
            var spine = an.GetBoneTransform(HumanBodyBones.Spine);
            if (spine != null) spine.rotation = Quaternion.AngleAxis(_lapHugLean.Value * w, right) * spine.rotation;

            Vector3 mid = cc.transform.TransformPoint(cc.center - Vector3.up * cc.height * 0.05f);
            if (_hugOn && !_hugClosed && _hugW >= 1f && _hugGoalOn)
            { _hugClosed = true; _hugAnchor = g.transform.InverseTransformPoint(_hugC); _hugFrom = here; _hugFloor = pl.transform.position.y; }
            if (_hugClosed && listening)
            {   // her arms come along and hold you against her belly
                _hugC = Vector3.SmoothDamp(_hugC, mid, ref _hugCV, 0.3f); _hugAnchor = g.transform.InverseTransformPoint(_hugC);
            }
            else if (_hugClosed) _hugC = g.transform.TransformPoint(_hugAnchor);   // her arms stay put now (they would give way to you otherwise)
            else if (_hugOn || !_hugGoalOn)
            {
                if (!_hugGoalOn) { _hugC = mid; _hugCV = Vector3.zero; _hugGoalOn = true; }
                _hugC = Vector3.SmoothDamp(_hugC, mid, ref _hugCV, 0.25f);
            }
            // a soft squeeze with her breath
            float dist = _lapHugGap.Value * u * (1f - 0.05f * Mathf.Sin(Time.time * 1.6f));
            for (int i = 0; i < 2; i++)
            {
                bool left = i == 0;
                Vector3 side = left ? -right : right;
                // her palms meet on your far side, cupped: each stands diagonally and faces you
                Vector3 outward = (side * 0.76f + fwd * 0.65f).normalized;
                Vector3 goal = _hugC + outward * dist + fwd * (left ? 0f : 0.012f * u) + up * _lapHugRaise.Value * u + up * (left ? 1.25f : -0.25f) * FingerGap(an);   // one hand higher by a finger and a half: they clasp over each other
                goal.y = Mathf.Max(goal.y, _lapBox != null && _lapBox.enabled ? pl.transform.position.y + 0.03f * u : goal.y);   // not into her own lap
                Vector3 fingers = (-side * 0.7f + fwd * 0.71f + up * 0.08f).normalized;
                HugArm(an, left, goal, -outward, fingers, side * Mathf.Sin(Mathf.PI * w) * 0.07f * u, w);
            }
            if (_hugClosed) HugWalls(an, _lapHugHold.Value > 0f && !listening, u, h, pl.transform.position.y < _hugFloor ? pl.transform.position.y : _hugFloor);
        }

        private const int LapBellyAsks = 3;
        private int _lapBellyTouches; private float _lapBellyAt = -99f;
        private bool InHerLap(Giantess g) => g != null && _petLap && _petG == g && _lapOn;

        /// <summary>A poke or a stroke on her belly while you are in her lap: after a few of them listening is on offer.</summary>
        private void NoteLapBelly(Giantess g)
        {
            if (!InHerLap(g) || Time.time - _lapBellyAt < 0.25f) return;   // (a stroke may count as a tickle too: only once)
            _lapBellyAt = Time.time;
            if (++_lapBellyTouches == LapBellyAsks) Log.LogInfo("[LapHug] belly touched enough: listening on offer");
        }

        /// <summary>Leaning over you her front stands out further at your eyes than at the spot you listen to: the ear stays outside of all of it.</summary>
        private void LapListenRoom(Giantess g)
        {
            var pl = PlayerDriver.LocalPlayer; var cam = Camera.main;
            if (pl == null || cam == null) return;
            float r = 0.35f;
            try { r = pl.controller.m_CharacterController.radius * pl.transform.lossyScale.x; } catch { }
            Vector3 eye = cam.transform.position;
            float now = Vector3.Dot(eye - _listenPoint, _listenN), most = 0f;   // how far out you are; how far out she reaches
            for (int i = -1; i <= 1; i++)
            {
                Vector3 from = _listenPoint + _listenN * Mathf.Max(now, r); from.y = eye.y + i * 0.2f * r;
                if (MeshPick.Pick(g, new Ray(from, -_listenN), out var h) && h.part != BodyPart.Arm)
                    most = Mathf.Max(most, Vector3.Dot(h.point - _listenPoint, _listenN));
            }
            float stand = Mathf.Min(most + LapCheek, Mathf.Max(now, LapCheek));   // close, but never further out than you already are
            _listenLap = true; _lapEarD = _lapEarWant = stand; _lapEarV = 0f; _lapEarAt = 0f;
            Log.LogInfo($"[Listen] lap: you were {now:F2} out, she reaches {most:F2}, ear at {stand:F2} (r {r:F2})");
        }

        /// <summary>The front of her belly while you are in her lap: a little lower than IsTummy, but not her thighs.</summary>
        private static bool LapBellyAt(Giantess g, Vector3 p)
        {
            var a = g != null ? g.animator : null; if (a == null) return false;
            var hips = a.GetBoneTransform(HumanBodyBones.Hips); var chest = a.GetBoneTransform(HumanBodyBones.Chest) ?? a.GetBoneTransform(HumanBodyBones.Spine);
            if (hips == null || chest == null) return false;
            Vector3 up = chest.position - hips.position; float m = up.magnitude;
            if (m < 1e-5f) return false;
            float h = Vector3.Dot(p - hips.position, up / m), f = Vector3.Dot(p - hips.position, g.transform.forward);
            return f > 0f && f < 0.8f * m && h > -0.35f * m && h < 1.05f * m;
        }

        /// <summary>The front of her nightgown / skirt has no body part of its own: over her belly it is her belly (in her lap only).</summary>
        private bool LapClothTummy(Giantess g, string renderer, Vector3 p)
        {
            if (!InHerLap(g)) return false;
            bool belly = renderer.ToLowerInvariant().Contains("skirt") && LapBellyAt(g, p);
            if (_debug.Value && Time.time >= _lapClothLogAt)
            {
                _lapClothLogAt = Time.time + 2f;
                var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips); var chest = g.animator.GetBoneTransform(HumanBodyBones.Chest) ?? g.animator.GetBoneTransform(HumanBodyBones.Spine);
                if (hips != null && chest != null)
                {
                    Vector3 up = chest.position - hips.position; float m = Mathf.Max(1e-5f, up.magnitude);
                    Log.LogInfo($"[LapHug] cloth {renderer}: belly={belly} height {Vector3.Dot(p - hips.position, up / m) / m:F2} front {Vector3.Dot(p - hips.position, g.transform.forward) / m:F2}");
                }
            }
            return belly;
        }
        private float _lapClothLogAt;

        private float _hugListenAt = -99f;
        /// <summary>Your ear is on her belly, or you have only just stepped back: her arms follow you, they are no wall yet (closing over you they would throw you out).</summary>
        private bool HugListening => Time.time - _hugListenAt < 1f;

        private float _hugOfferAt;
        /// <summary>Held close: L (listen) is on offer, wherever you look – your ear goes to the part of her belly right behind you.</summary>
        private void HugOfferListen(Giantess g, CharacterController cc)
        {
            if (Time.time < _hugOfferAt) return;
            _hugOfferAt = Time.time + 0.4f;
            Vector3 from = cc.transform.TransformPoint(cc.center), to = BellyPoint(g); to.y = from.y;
            Vector3 dir = to - from; dir.y = 0f;
            if (dir.sqrMagnitude < 1e-6f) dir = -g.transform.forward;
            if (!MeshPick.Pick(g, new Ray(from, dir.normalized), out var h) || h.part == BodyPart.Arm) return;
            h.normal = Vector3.Dot(h.normal, g.transform.forward) > 0.3f ? h.normal : g.transform.forward;
            _listenHoverG = g; _listenHoverHit = h; _listenHoverAt = Time.time;
        }

        private void HugArm(Animator an, bool left, Vector3 goal, Vector3 palmDir, Vector3 fingers, Vector3 arc, float w)
        {
            var upper = an.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm); var lower = an.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            var hand = an.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand); var mid = an.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            var index = an.GetBoneTransform(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
            var little = an.GetBoneTransform(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal) ?? an.GetBoneTransform(left ? HumanBodyBones.LeftRingProximal : HumanBodyBones.RightRingProximal);
            if (upper == null || lower == null || hand == null || mid == null || index == null || little == null) return;

            // which way her palm faces now, from the bones themselves
            Vector3 f0 = (mid.position - hand.position).normalized, across = index.position - little.position;
            Vector3 n0 = left ? Vector3.Cross(across, f0) : Vector3.Cross(f0, across);
            if (n0.sqrMagnitude < 1e-10f) return;
            Quaternion turn = Quaternion.LookRotation(fingers, palmDir) * Quaternion.Inverse(Quaternion.LookRotation(f0, n0));
            Quaternion rot = Quaternion.Slerp(hand.rotation, turn * hand.rotation, w);
            // the wrist belonging to that palm
            Vector3 palmLocal = Quaternion.Inverse(hand.rotation) * ((mid.position - hand.position) * 0.7f);
            Vector3 wrist = Vector3.Lerp(hand.position, goal - turn * hand.rotation * palmLocal, w) + arc;
            SolveArm(upper, lower, hand, wrist, rot);

            // clasped: her fingers close a little around you, over the other hand's
            Vector3 f = (mid.position - hand.position).normalized, ac = index.position - little.position;
            Vector3 n = left ? Vector3.Cross(ac, f) : Vector3.Cross(f, ac);
            Vector3 axis = Vector3.Cross(f, n);
            if (axis.sqrMagnitude < 1e-12f) return;
            axis.Normalize();
            foreach (var b in left ? ClaspL : ClaspR)
            { var t = an.GetBoneTransform(b); if (t != null) t.rotation = Quaternion.AngleAxis(13f * w, axis) * t.rotation; }

            // her thumbs stand up along the edge of the hand instead of crossing through each other
            var th = an.GetBoneTransform(left ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal);
            var tip = an.GetBoneTransform(left ? HumanBodyBones.LeftThumbDistal : HumanBodyBones.RightThumbDistal);
            if (th == null || tip == null) return;
            Vector3 cur = (tip.position - th.position).normalized, wantDir = (cur * 0.5f + Vector3.up * 0.75f - n.normalized * 0.25f).normalized;
            th.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(cur, wantDir), 0.8f * w) * th.rotation;
        }

        private static readonly HumanBodyBones[] ClaspL =
        {
            HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate,
            HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate,
        };
        private static readonly HumanBodyBones[] ClaspR =
        {
            HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate,
            HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate,
        };

        /// <summary>The distance between two neighbouring fingers of hers.</summary>
        private static float FingerGap(Animator an)
        {
            var a = an.GetBoneTransform(HumanBodyBones.LeftIndexProximal); var b = an.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            return a != null && b != null ? Vector3.Distance(a.position, b.position) : 0f;
        }
    }
}
