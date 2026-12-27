using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Standing on somebody's palm is no waiting room. You on hers: she pokes you with a finger of her other hand, brings you up to her face, kisses you; click on her to
    /// poke her back. She, pocket-size, on yours: click = a finger of your left hand pokes her, held on her head it strokes her there; she is shy when stared at, holds tight when you spin round,
    /// and asks you things (nod or shake your head) that then happen.
    /// </summary>
    public partial class PokeRunner
    {
        private const float HpPokeLen = 1.9f, HpTouch = 0.75f, HpKissLen = 5.2f;   // seconds: her poke, its contact, her kiss
        private float _hpLift, _hpLiftTill, _hpClose, _hpPokeAt = -1f, _hpOneTill, _hpKissAt = -1f, _hpNext, _hpClickAt; private bool _hpPokeWant, _hpWhole; private int _hpStep, _hpRound; private Vector3 _hpTip;

        private static readonly (string, DialogueExpression)[] HpLook = {
            ("AKIPO_DIALOGUE_HOUSE_IDLE_2", DialogueExpression.Glowing),             // I can't get over how cute you are at that size
            ("AKIPO_DIALOGUE_HOUSE_IDLE_4", DialogueExpression.Smile),               // Don't mind me… just admiring how adorable you are
            ("AKIPO_DIALOGUE_HOUSE_IDLE_20", DialogueExpression.Shocked),            // It is amazing how small you shrunk… you're almost microscopic!
            ("AKIPO_DIALOGUE_HOUSE_ARRIVE_10_3", DialogueExpression.Glowing),        // But… wow… I can't get over how tiny you are
            ("AKIPO_DIALOGUE_HOUSE_ARRIVE_REPEAT_12_1", DialogueExpression.Happy),   // You got so small again! You really are kind of adorable
        }, HpPoked = {
            ("AKIPO_DIALOGUE_HOUSE_IDLE_19", DialogueExpression.Happy),              // You're just so small… a little breeze could blow you away, hehehe
            ("AKIPO_DIALOGUE_HOUSE_ARRIVE_REPEAT_9_4", DialogueExpression.Happy),    // Hehehe~
            ("AKIPO_DIALOGUE_GROW_END_44_1", DialogueExpression.Happy),              // You are so cute!
            ("AKIPO_DIALOGUE_HOUSE_IDLE_5", DialogueExpression.Smile),               // That size suits you very well, you know that?
        }, HpYouPoke = {
            ("AKIPO_DIALOGUE_GROW_END_31_1", DialogueExpression.Happy),              // Hehe, that tickles
            ("AKIPO_DIALOGUE_FOOTGRAB_GRAB_BAREFOOT_4", DialogueExpression.Smile),   // You feel so tiny against my skin
            ("AKIPO_DIALOGUE_IDLE_STARING_8", DialogueExpression.Embarrased),        // Tee-hee, you're going to make me blush
        };

        private static SettingsPref.AffectionTitle? RoleNow { get { try { return SettingsPref.GetAffectionTitlePref(CharacterType.Akipo); } catch { return null; } } }
        private static bool RoleCares => RoleNow == SettingsPref.AffectionTitle.Mommy || RoleNow == SettingsPref.AffectionTitle.Caretaker;   // a kiss from her is only care: no top affection needed
        private bool HpBusy => _hpPokeWant || _hpPokeAt >= 0f || _hpKissAt >= 0f;
        private bool HpOneHand => _hpPokeWant || _hpPokeAt >= 0f || Time.time < _hpOneTill;

        private void HpStart() { _hpLift = _hpLiftTill = _hpClose = _hpOneTill = 0f; _hpPokeAt = _hpKissAt = -1f; _hpPokeWant = _hpWhole = false; _hpNext = Time.time + 7.5f; _hpStep = _hpRound++; }
        private void HpNear(float seconds) => _hpLiftTill = Mathf.Max(_hpLiftTill, Time.time + seconds);

        /// <summary>Update, you on her palms. True: a poke or a kiss is going on.</summary>
        private bool HandPlay(Giantess g)
        {
            float now = Time.time; var pl = PlayerDriver.LocalPlayer;
            if (_gpWantDown || _sgEnd && StoneGrows(g) || HhOn) { _hpLiftTill = 0f; _hpPokeWant = false; _hpPokeAt = _hpKissAt = -1f; return false; }
            bool mini = GpMini, talk = DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress;
            HpFace(g);
            if (_hpKissAt >= 0f) { HpKissTick(g, now - _hpKissAt); return true; }
            if (_hpPokeWant && _paOne >= 1f && _ggOk) { _hpPokeWant = false; _hpPokeAt = now; _hpTouched = false; PalmFace(ExpressionEnum.Smug, ExpressionEnum.MouthSmile, 1.2f); }
            if (_hpPokeAt >= 0f)
            {
                float t = now - _hpPokeAt;
                if (!_hpTouched && t >= HpTouch)
                {
                    _hpTouched = true; Sig("Jolt", 0.5f); PlayTouch(TouchKey, _pokeSound.Value); PalmFace(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 2.5f); _pmIdleAt = now + 5f;
                    if (!talk) { SayIdle(CharacterType.Akipo, HpPoked, true); _pmSayAt = Mathf.Max(_pmSayAt, now + 10f); }
                }
                if (t >= HpTouch && t < HpTouch + 0.25f)
                {   // it pushes you back a little (never off her hand)
                    Vector3 f = PalmFwd(g), r = Vector3.Cross(Vector3.up, f), d = Flat(pl.transform.position - _hpTip); if (d.sqrMagnitude > 1e-8f) { d = d.normalized * (0.05f * Time.deltaTime / 0.25f); GpStep(new Vector2(Vector3.Dot(d, r), Vector3.Dot(d, f)), GpFeet(HipUnit(g), pl)); }
                }
                if (t >= HpPokeLen) { _hpPokeAt = -1f; _hpOneTill = now + 6f; }
                return true;
            }
            if (mini && Input.GetMouseButtonDown(0) && !InputTaken && now > _hpClickAt) HpClick(g);
            if (_lpOn && mini) return LpPlay(g, now, talk);
            if (_blHeld && !mini) return BlPlay(g, now, talk);
            if (_lpShame) return true;
            if (_hpPokeWant) return true;
            if (!mini || _ptOpen || talk || now < _hpNext) return false;
            _hpNext = now + Random.Range(10f, 14f); _ptNext = Mathf.Max(_ptNext, now + 5f);
            if (_hpStep++ % 2 == 0) { _hpPokeWant = true; Log.LogInfo("[Palm] she pokes you"); }
            else { HpNear(5.5f); PalmFace(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 4f); SayIdle(CharacterType.Akipo, InRole(RoleMoment.PalmHold, HpLook), true); Log.LogInfo("[Palm] she looks at you from close by"); }
            return false;
        }
        private bool _hpTouched;

        /// <summary>You poke her from up there. Too far away: she brings you nearer.</summary>
        private void HpClick(Giantess g)
        {
            var cam = Camera.main; if (cam == null) return; bool hit; MeshPick.Hit h;
            _tpPick = true; try { hit = MeshPick.Pick(g, ViewRay(cam, StoneMouse), out h); } finally { _tpPick = false; }
            if (!hit) return; _hpClickAt = Time.time + 0.6f; bool face = h.part == BodyPart.Face || h.part == BodyPart.Head || h.part == BodyPart.Eye || h.part == BodyPart.Mouth || h.part == BodyPart.Glasses;
            if (face && _hpLift < 0.6f) { HpNear(7f); PalmFace(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 3f); TinyNodYes(1f); Log.LogInfo("[Palm] you reach for her face: nearer"); return; }
            HpNear(face ? 4f : 0f); PlayTouch(TouchKey, _pokeSound.Value); Log.LogInfo($"[Palm] you poke her: {h.part}");
            if (h.part == BodyPart.Eye) { PalmFace(ExpressionEnum.Hurt, ExpressionEnum.MouthO, 1.6f); TinyShake(1f, 1.5f); return; }
            bool shy = h.part == BodyPart.BreastLeft || h.part == BodyPart.BreastRight;
            PalmFace(shy ? ExpressionEnum.EmbarrasedMax : ExpressionEnum.Happy, shy ? ExpressionEnum.MouthO : ExpressionEnum.MouthA, 2.2f); _pmTiltTo = Random.value < 0.5f ? 8f : -8f; _pmIdleAt = Time.time + 4f;
            if (Time.time >= _pmSayAt || _pmSayAt - Time.time > 30f) { _pmSayAt = Time.time + 9f; SayIdle(CharacterType.Akipo, shy ? PmLower : HpYouPoke, true); }
        }

        /// <summary>more: that many quick ones after it (in love).</summary>
        private void HpKiss(int more = 0) { _hpKissAt = Time.time; _hpKissed = _hpPecked = 0; _hpMore = more; HpNear(HpKissLen - 0.6f + PecksLen(more)); }
        private int _hpKissed, _hpMore, _hpPecked; private Vector3 _hpPull;   // small Akipo: how far her hands move you on for it: to her right, up, towards her (m)
        private const float HpHold = 0.075f, HpLips = 0.045f, HpAbove = 0.028f;   // from your eyes to her lips, held up to her face / kissed, and above them (hip heights): her face fills your view
        private float HpNearer => _blHeld ? 0.78f : 1f;   // (the big one in love: a bit nearer still)
        /// <summary>Small Akipo (or the big one in love) holds you up to her face: right before it, and near enough.</summary>
        private void HpFace(Giantess g)
        {
            var cam = Camera.main; if (_hpLift < 0.9f || Time.time >= _hpLiftTill || !IsTiny(g) && !_blHeld || cam == null || !MeshPick.MouthPoint(g, out var lips)) return;
            float u = HipUnit(g); Vector3 f = PalmFwd(g), d = cam.transform.position - lips; float gap = Mathf.Max(Mathf.Lerp(HpHold, HpLips, _hpClose) * HpNearer * u, cam.nearClipPlane + 0.02f);
            _hpPull += new Vector3(-Vector3.Dot(d, Vector3.Cross(Vector3.up, f)), HpAbove * u - d.y, Vector3.Dot(d, f) - gap) * (1f - Mathf.Exp(-5f * Time.deltaTime));
            _hpPull = new Vector3(Mathf.Clamp(_hpPull.x, -0.12f * u, 0.12f * u), Mathf.Clamp(_hpPull.y, -0.15f * u, 0.15f * u), Mathf.Clamp(_hpPull.z, 0f, 0.32f * u));
        }
        private void HpKissTick(Giantess g, float t)
        {
            var head = g.animator.GetBoneTransform(HumanBodyBones.Head);
            var cam = Camera.main;
            const float from = 2.6f; float all = PecksLen(_hpMore);
            if (_hpKissed >= 3 && t > from && t < from + all)
            {   // away a little and back to her lips, quicker and quicker
                float at = t - from; int i = 0; while (i < _hpMore - 1 && at > PeckLen(i)) at -= PeckLen(i++);
                float k = at / PeckLen(i); _hpClose = 1f - (IsTiny(g) ? 1f : 0.55f) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(k)); if (k > 0.85f && _hpPecked <= i) { _hpPecked = i + 1; Sig("Press", 0.3f); KissSmack(g); KissHearts(head); KissMark(0.7f); }
                return;
            }
            if (t >= from + all) t -= all;
            _hpClose = Mathf.SmoothStep(0f, 1f, (t - 1.2f) / 0.9f) * Mathf.SmoothStep(0f, 1f, (3.6f - t) / 0.8f);
            if (_hpKissed == 0) { _hpKissed = 1; PalmFace(LoveEye(ExpressionEnum.EmbarrasedMin), ExpressionEnum.MouthSmile, 3f); }
            else if (_hpKissed == 1 && t > 1.4f) { _hpKissed = 2; PalmFace(ExpressionEnum.Happy, ExpressionEnum.MouthU, 3f + PecksLen(_hpMore)); }
            else if (_hpKissed == 2 && t > 2.3f) { _hpKissed = 3; Sig("Press", 0.4f); KissSmack(g); KissHearts(head); KissMark(); if (_debug.Value && (IsTiny(g) || _blHeld) && cam != null && MeshPick.MouthPoint(g, out var lip)) Log.LogInfo($"[Palm] the kiss: her lips {(lip - cam.transform.position).magnitude:0.00} m from your eyes, {Vector3.Dot(cam.transform.position - lip, PalmFwd(g)):0.00} ahead, {cam.transform.position.y - lip.y:0.00} above, moved on {_hpPull.x:0.00} / {_hpPull.y:0.00} / {_hpPull.z:0.00}, view {cam.fieldOfView:0} deg"); }
            else if (_hpKissed == 3 && t > 3.3f) { _hpKissed = 4; PalmFace(LoveEye(ExpressionEnum.EmbarrasedMax), ExpressionEnum.MouthSmile, 4f); if (!_lpOn && !_blHeld) SayIdle(CharacterType.Akipo, InRole(RoleMoment.KissAfter, CloseAfter), true); }
            if (t > HpKissLen) { _hpKissAt = -1f; _hpClose = 0f; _pmIdleAt = Time.time + 4f; }
        }

        /// <summary>A heart; from your goddess a handful of golden ones.</summary>
        private void KissHearts(Transform head)
        {
            TinyHeartUp(head); var cam = Camera.main; if (RoleNow != SettingsPref.AffectionTitle.Goddess || !_heartsOn.Value || cam == null || head == null) return; var ps = Hearts(); if (ps == null) return;
            var c = cam.transform; float d = Mathf.Max(0.22f, (head.position - c.position).magnitude * 0.75f);
            for (int i = 0; i < 7; i++)
            {
                float a = (i / 7f - 0.5f) * 1.6f;
                ps.Emit(new ParticleSystem.EmitParams { position = c.position + c.forward * d + (c.right * a + c.up * (0.45f + 0.1f * (i % 2))) * d, velocity = (-c.up * 0.14f + c.right * a * 0.04f) * d, startSize = d * 0.1f, startLifetime = 3f, startColor = new Color(1f, 0.82f, 0.3f, 1f) }, 1);
            }
        }

        /// <summary>LateUpdate, from PalmArms: how far her hands are up before her face.</summary>
        private Vector3 HpRaise(Giantess g, Vector3 f, float reach)
        {
            bool up = _gpStep == Gp.Up && _gpG == g && Time.time < _hpLiftTill;
            _hpLift = Mathf.MoveTowards(_hpLift, up ? 1f : 0f, Time.deltaTime / 1.1f); if (_hpLift <= 0f) { _hpPull = Vector3.zero; return Vector3.zero; }
            float k = Mathf.SmoothStep(0f, 1f, _hpLift); if (!IsTiny(g) && !_blHeld) return (Vector3.up * 0.84f - f * 0.09f * _hpClose) * (reach * k);
            return (Vector3.up * (0.62f * reach + _hpPull.y) + Vector3.Cross(Vector3.up, f) * _hpPull.x - f * (_hpPull.z + (HpHold - HpLips) * HpNearer * HipUnit(g) * _hpClose)) * k;
        }

        /// <summary>LateUpdate, her palm posed: the index finger of her other hand comes to you and goes again.</summary>
        private void HpPokePose(Giantess g, float u)
        {
            if (_hpPokeAt < 0f || _gpG != g || _gpStep != Gp.Up) return;
            var pl = PlayerDriver.LocalPlayer; var cam = Camera.main; if (pl == null || cam == null) return;
            float t = Time.time - _hpPokeAt, w = Mathf.SmoothStep(0f, 1f, t / 0.55f) * Mathf.SmoothStep(0f, 1f, (HpPokeLen - t) / 0.6f), near = Mathf.SmoothStep(0f, 1f, (t - 0.4f) / (HpTouch - 0.4f)) * Mathf.SmoothStep(0f, 1f, (HpTouch + 0.7f - t) / 0.4f);
            bool left = !_gpLeft; int i = left ? 1 : 5, j = left ? 0 : 12; Transform up = _paT[i], lo = _paT[i + 1], ha = _paT[i + 2], f0 = _pfT[j], f1 = _pfT[j + 1], f2 = _pfT[j + 2], little = _pfT[j + 9] ?? _pfT[j + 6]; if (up == null || lo == null || ha == null || f0 == null || f1 == null || f2 == null || little == null) return;
            Quaternion q0 = up.localRotation, q1 = lo.localRotation, q2 = ha.localRotation;
            Vector3 feet = pl.transform.position; float tall = Mathf.Max(0.02f * u, cam.transform.position.y - feet.y);
            Vector3 fwd = PalmFwd(g), outward = Vector3.Cross(Vector3.up, fwd) * (left ? -1f : 1f), from = (outward * 0.9f - fwd * 0.45f + Vector3.up * 0.25f).normalized;
            Vector3 tip = feet + Vector3.up * tall * 0.85f + from * (0.42f * tall + (1f - near) * 0.09f * u); _hpTip = tip;
            Vector3 point = (-from + fwd * 0.15f).normalized, bone = f0.position - ha.position; float finger = (f1.position - f0.position).magnitude + 2.1f * (f2.position - f1.position).magnitude;
            Vector3 wrist = tip - point * (bone.magnitude + finger), to = wrist - up.position, dir = to.normalized;
            float a = (lo.position - up.position).magnitude, b = (ha.position - lo.position).magnitude, d = Mathf.Clamp(to.magnitude, Mathf.Abs(a - b) * 1.05f, 0.97f * (a + b)), along = (a * a - b * b + d * d) / (2f * d), off = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            Vector3 pole = Vector3.ProjectOnPlane(Vector3.down + outward * 0.9f, dir).normalized, elbow = up.position + dir * along + pole * off; wrist = up.position + dir * d;
            up.rotation = Quaternion.FromToRotation(lo.position - up.position, elbow - up.position) * up.rotation;
            lo.rotation = Quaternion.FromToRotation(ha.position - lo.position, wrist - lo.position) * lo.rotation;
            Vector3 Palm() => Vector3.Cross(f0.position - little.position, f0.position - ha.position) * (left ? 1f : -1f);
            Vector3 axis = (ha.position - lo.position).normalized, down = Vector3.down - outward * 0.5f, p0 = Vector3.ProjectOnPlane(Palm(), axis), p1 = Vector3.ProjectOnPlane(down, axis);
            if (p0.sqrMagnitude > 1e-14f && p1.sqrMagnitude > 1e-6f) lo.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(p0, p1, axis) * PaElbowRoll, axis) * lo.rotation;
            Vector3 a1 = f0.position - ha.position, p2 = Palm(); if (a1.sqrMagnitude > 1e-12f && p2.sqrMagnitude > 1e-16f) ha.rotation = Quaternion.LookRotation(point, down) * Quaternion.Inverse(Quaternion.LookRotation(a1, p2)) * ha.rotation;
            // one finger out, the others in her palm
            Vector3 inn = Vector3.ProjectOnPlane(down, point).normalized; Vector3 Bend(float deg) => point * Mathf.Cos(deg * Mathf.Deg2Rad) + inn * Mathf.Sin(deg * Mathf.Deg2Rad);
            for (int k = j; k < j + 12; k++) if (_pfT[k] != null) _pfWas[k] = _pfT[k].localRotation;
            for (int f = 0; f < 4; f++)
            {
                Transform x = _pfT[j + 3 * f], y = _pfT[j + 3 * f + 1], z = _pfT[j + 3 * f + 2]; if (x == null || y == null || z == null) continue;
                Lay(x, y.position - x.position, Bend(f == 0 ? 0f : 65f), w); Lay(y, z.position - y.position, Bend(f == 0 ? 4f : 155f), w); if (z.childCount > 0) Lay(z, z.GetChild(0).position - z.position, Bend(f == 0 ? 8f : 215f), w);
            }
            for (int k = j; k < j + 12; k++) if (_pfT[k] != null) { _pfSet[k] = _pfT[k].localRotation; _pfOurs[k] = true; }
            up.localRotation = Quaternion.Slerp(q0, up.localRotation, w); lo.localRotation = Quaternion.Slerp(q1, lo.localRotation, w); ha.localRotation = Quaternion.Slerp(q2, ha.localRotation, w);
        }

        // ---------------------------------------------------------------- pocket-size Akipo on your palm
        private const float PpLen = 0.75f, PpTouch = 0.3f, PkKissLen = 4f;
        private static readonly PtQ[] PkAll = {
            new PtQ("EVENT_PET_INTRO_I_2", null, "EVENT_HUG_NOTHANKYOU_1", PtDo.Kiss),                                  // Shall I offer you a small reward?
            new PtQ("GROW_END_22_3", "GROW_END_21_3", "EVENT_HUG_NOTHANKYOU_1", PtDo.Grow),                             // What if I grow just a little more?
            new PtQ("LEVELSTART_GENERIC_14_1", "GROW_START1_10", "EVENT_HUG_NOTHANKYOU_1", PtDo.Glow),                  // Can you feel all that magic in the air? / I can feel it flowing!
            new PtQ("IDLE_DAYTIME_4", "IDLE_DAYTIME_6", "IDLE_DAYTIME_7", PtDo.Rainbow, true),                          // Such a perfect day, wouldn't you agree?
            new PtQ("FOOTGRAB_HOLD_MEDIUM_7", null, "FOOTGRAB_HOLD_REALLYLONG_5", PtDo.Down),                           // Did you get tired? / Awe, you just don't want to let go!
            new PtQ("HOUSE_IDLE_13", "IDLE_STARING_8", "HOUSE_IDLE_3", PtDo.Near),                                      // You keep looking. Do you like what you see?
        };
        private static readonly (string, DialogueExpression)[] PkTalk = {
            ("AKIPO_DIALOGUE_FOOTGRAB_HOLD_SHORT_4", DialogueExpression.Smile),          // I suppose taking a little break is good
            ("AKIPO_DIALOGUE_FOOTGRAB_LETGO_REALLYHIGH_5", DialogueExpression.Smug),     // Checking to see if you have wings?
            ("AKIPO_DIALOGUE_EVENT_PET_RESPONSE_MOMMY_MID_2", DialogueExpression.Embarrased),   // Please, it's a little embarrassing
        }, PkStare = {
            ("AKIPO_DIALOGUE_IDLE_STARING_16", DialogueExpression.Embarrased),           // You staring at me like that… it's making me blush…
            ("AKIPO_DIALOGUE_IDLE_STARING_7", DialogueExpression.Embarrased),            // I'm not that distracting am I?
            ("AKIPO_DIALOGUE_HOUSE_IDLE_3", DialogueExpression.Smug),                    // What? I'm allowed to stare. You stare at me all the time
        }, PkSpin = { ("AKIPO_DIALOGUE_GROW_END_28_1", DialogueExpression.Shocked) },    // Woah… dizzy…
        PkPoked = {
            ("AKIPO_DIALOGUE_GROW_END_31_1", DialogueExpression.Happy),                  // Hehe, that tickles
            ("AKIPO_DIALOGUE_FOOTGRAB_GRAB_BAREFOOT_3", DialogueExpression.Happy),       // That really tickles!
            ("AKIPO_DIALOGUE_HOUSE_ARRIVE_REPEAT_9_4", DialogueExpression.Happy),        // Hehehe~
        }, PkMuch = {
            ("AKIPO_DIALOGUE_EVENT_PET_RESPONSE_MOMMY_MID_2", DialogueExpression.Embarrased),   // Please, it's a little embarrassing
            ("AKIPO_DIALOGUE_IDLE_STARING_12", DialogueExpression.Smug),                 // Don't make me step on you
        };
        private bool _pkPlays, _ppHit; private float _ppAt = -9f, _ppLean, _ppSayAt, _pkNearTill, _pkNear, _pkKissAt = -1f, _pkStare, _pkShyAt, _pkSpinAt, _pkYaw, _pkSayAt, _pkAskAt, _pkAsked; private int _ppMany, _pkKissed; private Vector3 _ppP; private PtQ _pkQ, _pkLastQ;
        private bool PpOn => _pkPalm && Time.time - _ppAt < PpLen;
        /// <summary>0 to 1 and back: your finger on its way to her.</summary>
        private float PpK { get { float t = Time.time - _ppAt; return Mathf.SmoothStep(0f, 1f, t / PpTouch) * Mathf.SmoothStep(0f, 1f, (PpLen - t) / (PpLen - PpTouch - 0.08f)); } }

        /// <summary>Update.</summary>
        private void PocketPlay(Giantess g, bool on)
        {
            float now = Time.time, dt = Time.deltaTime; var cam = Camera.main;
            _pkNear = Mathf.MoveTowards(_pkNear, on && now < _pkNearTill ? 1f : 0f, dt / 0.9f); _ppLean = Mathf.Lerp(_ppLean, 0f, 1f - Mathf.Exp(-5f * dt));
            if (!on || _pnOn || cam == null) { _pkPlays = false; _pkQ = null; _pkKissAt = -1f; _pkRub = false; return; }
            if (!_pkPlays) { _pkPlays = true; _pkAskAt = now + 8f; _pkSayAt = now + 20f; _pkStare = 0f; _pkYaw = cam.transform.eulerAngles.y; _pkNearTill = 0f; _ppMany = 0; }
            if (InputTaken || Time.timeScale <= 0f) { _pkRub = false; return; }
            var head = g.animator.GetBoneTransform(HumanBodyBones.Head); if (head == null) return; bool talk = DialogueManager.Instance != null && DialogueManager.Instance.IsInProgress;
            float yaw = cam.transform.eulerAngles.y, spin = dt > 0f ? Mathf.Abs(Mathf.DeltaAngle(_pkYaw, yaw)) / dt : 0f; _pkYaw = yaw;
            if (_pkKissAt >= 0f)
            {
                float t = now - _pkKissAt;
                if (_pkKissed == 0 && t > 1f) { _pkKissed = 1; TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthU, 2f); }
                else if (_pkKissed == 1 && t > 1.7f) { _pkKissed = 2; Sig("Press", 0.25f); KissHearts(head); KissMark(0.55f); }
                else if (_pkKissed == 2 && t > 2.4f) { _pkKissed = 3; TinySmile(LoveEye(ExpressionEnum.EmbarrasedMax), ExpressionEnum.MouthSmile, 5f); if (now < _poLove) LoveSay(); else SayIdle(CharacterType.Akipo, InRole(RoleMoment.KissAfter, CloseAfter), true); }
                if (t > PkKissLen) _pkKissAt = -1f; return;
            }
            // your finger
            if (Input.GetMouseButtonDown(0) && !CupLeft && !PpOn) PkPoke(g, cam);
            if (!_pkRub && PpOn && !_ppHit && now - _ppAt >= PpTouch && !(Input.GetMouseButton(0) && PkRubStart(g, head))) PkPokeHit(g, talk);
            PkRubTick(g, head);
            if (now - _ppAt > 5f) _ppMany = 0;
            if (Dozes) return;   // (asleep on your palm)
            if (PkAskTick(g, cam, talk)) return;
            // spun round
            if (spin > 260f && now > _pkSpinAt) { _pkSpinAt = now + 7f; TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, 1.8f); _ppLean = -9f; if (!talk && Random.value < 0.6f) SayIdle(CharacterType.Akipo, PkSpin, true); return; }
            // stared at
            _pkStare = Vector3.Angle(cam.transform.forward, head.position - cam.transform.position) < 11f && !PpOn ? _pkStare + dt : 0f;
            if (_pkStare > 3.5f && now > _pkShyAt) { _pkStare = 0f; _pkShyAt = now + 20f; TinySmile(ExpressionEnum.EmbarrasedMax, ExpressionEnum.MouthSmile, 4f); TinyShake(1.3f, 1f); if (!talk) SayIdle(CharacterType.Akipo, PkStare, true); return; }
            if (!talk && now > _pkSayAt) { _pkSayAt = now + Random.Range(22f, 32f); TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 3f); SayIdle(CharacterType.Akipo, PkTalk, true); }
        }

        // ---- a click pokes her; held, the finger goes up to her head, stays and strokes the top of it, back and forth
        private const int PkTops = 5; private const float PkRubEvery = 1.9f;   // seconds, there and back
        private bool _pkRub; private float _pkRubAt, _pkRubW, _pkBow, _pkRubHeart; private int _pkRubStage, _pkRubHalf; private readonly Vector3[] _pkTop = new Vector3[PkTops];

        private bool PkRubStart(Giantess g, Transform head)
        {
            if (!_strokePat.Value) return false;   // (wherever the click went: she turns with your hand, there is no aiming at her head)
            Vector3 fwd = Flat(g.transform.forward).normalized; if (fwd == Vector3.zero) return false; int found = 0; Vector3 last = default; _tpPick = true;
            try
            {   // the line your finger goes along: over her crown from behind to her forehead, hair and all
                for (int i = 0; i < PkTops; i++)
                {
                    Vector3 at = head.position + fwd * Mathf.Lerp(-0.055f, 0.05f, i / (PkTops - 1f)) * _szMul + Vector3.up * 0.6f * _szMul;
                    if (MeshPick.Pick(g, new Ray(at, Vector3.down), out var h) && h.point.y > head.position.y) { last = head.InverseTransformPoint(h.point); if (found == 0) for (int j = 0; j < i; j++) _pkTop[j] = last; found++; } _pkTop[i] = last;
                }
            }
            finally { _tpPick = false; }
            if (found == 0) for (int i = 0; i < PkTops; i++) _pkTop[i] = head.InverseTransformPoint(head.position + (fwd * Mathf.Lerp(-0.055f, 0.05f, i / (PkTops - 1f)) + Vector3.up * 0.2f) * _szMul);   // (nothing hit: about there it is)
            _pkRub = _ppHit = true; _pkRubAt = Time.time; _pkRubStage = _pkRubHalf = 0; _pkRubHeart = Time.time + 1.5f; Log.LogInfo($"[Pocket] you stroke her head with a finger ({found} of {PkTops} spots, her size {_szMul:0.00})"); return true;
        }

        private void PkRubTick(Giantess g, Transform head)
        {
            float now = Time.time, dt = Time.deltaTime; if (_pkRub && (!Input.GetMouseButton(0) || CupLeft)) _pkRub = false;
            _pkRubW = Mathf.MoveTowards(_pkRubW, _pkRub ? 1f : 0f, dt / 0.35f); if (!PpOn && !_pkRub) _pkRubW = 0f;
            if (!_pkRub) return;
            _ppAt = now - PpTouch - 0.05f; _ppMany = 0;   // (the finger stays there; let go, it leaves as after a poke)
            float t = now - _pkRubAt, k = 0.5f - 0.5f * Mathf.Cos(t / PkRubEvery * 2f * Mathf.PI), s = k * (PkTops - 1); int i = Mathf.Min(PkTops - 2, (int)s);
            Vector3 to = g.transform.InverseTransformPoint(head.TransformPoint(Vector3.Lerp(_pkTop[i], _pkTop[i + 1], s - i))); _ppP = Vector3.Lerp(_ppP, to, 1f - Mathf.Exp(-10f * dt));
            int half = (int)(t / (PkRubEvery * 0.5f)); if (half != _pkRubHalf) { _pkRubHalf = half; PlayTouch(PatKey, _patSound.Value); Sig("Stroke", 0.3f); }
            if (Dozes) return;   // (she sleeps on)
            if (_pkRubStage == 0 && t > 0.6f) { _pkRubStage = 1; if (_pkQ == null) TinyPatSay(PatFirst); } else if (_pkRubStage == 1 && t > 6f) { _pkRubStage = 2; if (_pkQ == null) TinyPatSay(PatLong); }
            TinySmile(_pkRubStage > 1 ? ExpressionEnum.EmbarrasedMax : ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 1.5f); _pkSayAt = Mathf.Max(_pkSayAt, now + 8f); _pkShyAt = Mathf.Max(_pkShyAt, now + 6f);
            if (now > _pkRubHeart) { _pkRubHeart = now + 1.8f; TinyHeartUp(head); }
        }

        /// <summary>Right before rendering: she bows a little under your finger.</summary>
        private void PkRubPose(Giantess g)
        {
            _pkBow = Mathf.MoveTowards(_pkBow, _pkRub ? 1f : 0f, Time.deltaTime / 0.6f); if (_pkBow <= 0f || Dozes) return; var h = g.animator.GetBoneTransform(HumanBodyBones.Head);
            if (h != null) h.rotation = Quaternion.AngleAxis(8f * Mathf.SmoothStep(0f, 1f, _pkBow), g.transform.right) * h.rotation;
        }

        private void PkPoke(Giantess g, Camera cam)
        {
            Ray ray = ViewRay(cam, StoneMouse); bool hit; MeshPick.Hit h; _tpPick = true; try { hit = MeshPick.Pick(g, ray, out h); } finally { _tpPick = false; }
            Vector3 p; BodyPart part;
            if (hit) { p = h.point; part = h.part; }
            else
            {   // (so small: near enough will do)
                var c = g.animator.GetBoneTransform(HumanBodyBones.Chest) ?? g.animator.GetBoneTransform(HumanBodyBones.Spine); if (c == null || Vector3.Angle(ray.direction, c.position - ray.origin) > 14f) return;
                p = c.position + (cam.transform.position - c.position).normalized * 0.09f * _szMul; part = BodyPart.Tummy;
            }
            if (_debug.Value) Log.LogInfo($"[Pocket] your finger goes to {part}{(hit ? "" : " (beside her)")}, size {_szMul:0.00}");
            _ppAt = Time.time; _ppHit = false; _ppPart = part; _ppP = g.transform.InverseTransformPoint(p);
        }
        private BodyPart _ppPart;

        private void PkPokeHit(Giantess g, bool talk)
        {
            if (Dozes) DozeEnd("poked"); _ppHit = true; _ppMany++; _ppLean = 13f; float now = Time.time; PlayTouch(TouchKey, _pokeSound.Value); if (_debug.Value) Log.LogInfo($"[Pocket] poked: {_ppPart} (no. {_ppMany})");
            bool say = !talk && now > _ppSayAt && _pkQ == null; (string, DialogueExpression)[] lines = PkPoked;
            if (_ppMany >= 5) { _ppMany = 0; lines = PkMuch; say = !talk && _pkQ == null; TinySmile(ExpressionEnum.EmbarrasedMax, ExpressionEnum.MouthI, 3f); TinyShake(1.4f, 2f); }
            else if (_ppPart == BodyPart.Eye) { say = false; TinySmile(ExpressionEnum.Hurt, ExpressionEnum.MouthO, 1.8f); }
            else if (_ppPart == BodyPart.BreastLeft || _ppPart == BodyPart.BreastRight) { lines = new[] { PmLower[0] }; TinySmile(ExpressionEnum.EmbarrasedMax, ExpressionEnum.MouthO, 2.5f); }   // Hey, my eyes are up here
            else if (_ppPart == BodyPart.Face || _ppPart == BodyPart.Head || _ppPart == BodyPart.Mouth) { lines = PkStare; say &= Random.value < 0.5f; TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 2f); }
            else TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthA, 2f);
            if (say) { _ppSayAt = now + 8f; SayIdle(CharacterType.Akipo, lines, true); }
        }

        /// <summary>Her questions on your palm. True: she waits for your answer.</summary>
        private bool PkAskTick(Giantess g, Camera cam, bool talk)
        {
            float now = Time.time; if (!_askOn.Value) return false;
            if (_pkQ == null)
            {
                if (now < _pkAskAt || talk || PpOn) return false;
                PtQ pick = null; int fits = 0; foreach (var q in PkAll) if (PkFits(q) && Random.value < 1f / ++fits) pick = q;
                if (pick == null) { _pkAskAt = now + 10f; return false; }
                _pkQ = _pkLastQ = pick; _pkAsked = now; _nodMeter.Reset(); _shakeMeter.Reset(); TinySmile(ExpressionEnum.NeutralAlt, ExpressionEnum.MouthSmile, 5f);
                SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_" + pick.ask, DialogueExpression.NeutralTilt), true); Log.LogInfo($"[Pocket] she asks: {pick.ask} (nod or shake your head)"); return true;
            }
            if (now - _pkAsked > PtSeconds) { _pkQ = null; _pkAskAt = now + Random.Range(10f, 16f); return false; }
            if (now - _pkAsked < 1.2f) { _nodMeter.Reset(); _shakeMeter.Reset(); return true; }
            int nods = _nodMeter.Add(cam.transform.eulerAngles.x), shakes = _shakeMeter.Add(cam.transform.eulerAngles.y); if (nods < Swings && shakes < Swings) return true;
            bool yes = nods >= Swings && nods >= shakes; var a = _pkQ; _pkQ = null; _pkAskAt = now + Random.Range(12f, 20f); _pkSayAt = Mathf.Max(_pkSayAt, now + 12f); _pkSpinAt = now + 2f; AskHush();
            Log.LogInfo($"[Pocket] you {(yes ? "nod" : "shake your head")}: {a.ask}{(yes ? " -> " + a.then : "")}"); string line = yes ? a.yes : a.no;
            if (line != null) SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_" + line, yes ? DialogueExpression.Happy : DialogueExpression.Smile), true);
            TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 3f); if (!yes) { TinyShake(1.1f, 1.5f); return true; }
            TinyNodYes(1.1f);
            switch (a.then)
            {
                case PtDo.Kiss: _pkKissAt = now; _pkKissed = 0; _pkNearTill = now + 2.6f; TinySmile(ExpressionEnum.EmbarrasedMin, ExpressionEnum.MouthSmile, 2f); break;
                case PtDo.Near: _pkNearTill = now + 6f; TinySmile(ExpressionEnum.EmbarrasedMin, ExpressionEnum.MouthSmile, 6f); break;
                case PtDo.Grow: PalmGrow(true); break;
                case PtDo.Glow: _poGlow = now + 25f; break;
                case PtDo.Rainbow: _poRain = now + 30f; break;
                case PtDo.Down: TinyDrop(); break;
            }
            return true;
        }

        private bool PkFits(PtQ q)
        {
            if (q == _pkLastQ) return false;
            if (q.day) { var tod = TimeOfDay.Instance; float h = tod != null ? tod.time / 60f % 24f : 12f; if (h < 7f || h > 17f) return false; }
            switch (q.then)
            {
                case PtDo.Kiss: return KissMay || RoleCares;
                case PtDo.Glow: return Time.time > _poGlow;
                case PtDo.Rainbow: return Time.time > _poRain;
                case PtDo.Grow: return _szUntil - Time.time < SizeSeconds - 25f;   // (not right away)
                case PtDo.Down: return _szUntil - Time.time < SizeSeconds - 35f;
                default: return true;
            }
        }

        /// <summary>From ApplyHands: your left hand, one finger out. The palm goes where the fingertip meets her.</summary>
        private void PkPokeHand(Camera cam, Transform bicep, Transform fore, Transform palm, Transform mid, Transform thumb, float handLen, float w)
        {
            var g = TinyHeld; if (g is null || g == null || _fingersL == null || _fingersL.Length < 2) return;
            var c = cam.transform; float k = PpK; Vector3 fwd = Flat(c.forward).normalized; if (fwd == Vector3.zero) fwd = Flat(c.up).normalized; Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 target = g.transform.TransformPoint(_ppP), point = (fwd * 0.7f + right * 0.7f + Vector3.up * 0.12f).normalized, up = (Vector3.up - right * 0.3f).normalized; up = Vector3.ProjectOnPlane(up, point).normalized;
            if (_pkRubW > 0f)
            {   // stroking: from above, the pad of the finger on her hair
                float r = Mathf.SmoothStep(0f, 1f, _pkRubW); point = Vector3.Slerp(point, (fwd * 0.65f + right * 0.6f - Vector3.up * 0.35f).normalized, r); up = Vector3.ProjectOnPlane(Vector3.up, point).normalized; target += up * (0.045f * handLen * r);
            }
            Vector3 away = c.position + c.forward * handLen * 0.6f - c.up * handLen * 4f - c.right * handLen, pole = -c.up - c.right * 0.6f; var f = _fingersL[0]; Vector3 goal = target - point * handLen;
            for (int i = 0; i < 2; i++)
            {
                ReachIK(bicep, fore, palm, goal, pole); LayPalm(palm, mid, thumb, up, point, 1f, false);
                if (i == 0) goal += target - (f[0].position + point * ((f[1].position - f[0].position).magnitude + 2.1f * (f[2].position - f[1].position).magnitude));
            }
            if (k < 1f) { ReachIK(bicep, fore, palm, Vector3.Lerp(away, goal, k), pole); LayPalm(palm, mid, thumb, up, point, 1f, false); }
            Lay(f[0], f[1].position - f[0].position, point, w); Lay(f[1], f[2].position - f[1].position, (point - up * 0.06f).normalized, w);
            GripFingers(new[] { _fingersL[1], _fingersL.Length > 2 ? _fingersL[2] : _fingersL[1], _fingersL.Length > 3 ? _fingersL[3] : _fingersL[1] }, _thumbsL, up, 190f, _fingersL.Length > 3 ? w : 0f);
        }
    }
}
