using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>
    /// Cups, bottles and food that are only decoration in the game: you can take one (E), carry it, put it down again (E), or give it to small
    /// Akipo (E, looking at her): she drinks or eats it. When she sits she sometimes has a cup of her own. What you see in a hand is a copy;
    /// the thing itself is switched off meanwhile (the game hides things of a house you are not in).
    /// </summary>
    public partial class PokeRunner
    {
        private sealed class Held { public GameObject copy, thing; public Vector3 mid, size; public bool food; public float shown = 1f; public string name; public Vector3 from; public Quaternion turned; public float easeAt = -9f; }
        private Held _cuMine, _cuHers; private DestructibleProp _cuAim; private float _cuAimAt; private bool _cuGive, _cuMay, _cuItem, _cuPour; private int _cuUsed = -9;

        // ---------------------------------------------------------------- taking, putting down, giving
        /// <summary>Update.</summary>
        private void UpdateCups()
        {
            var pl = PlayerDriver.LocalPlayer; var cam = Camera.main; YouSmallTick(pl); YouRoomTick(pl);
            if (!InLobbyNow || pl == null || cam == null) { BarrelForget(); if (_cuMine != null) CupBack(ref _cuMine, null); BagBack(); BooksForget(); KissMarksForget(); _cuAim = null; _cuGive = _cuMay = false; PourStop(); return; }
            PourPalmTick();
            if (_cuMine != null && _cuMine.copy == null) CupBack(ref _cuMine, null);
            BagTick(pl);
            for (int i = _cuEaten.Count - 1; i >= 0; i--) if (Time.time >= _cuEaten[i].at) { if (_cuEaten[i].o != null) _cuEaten[i].o.SetActive(true); _cuEaten.RemoveAt(i); }
            bool may = FreeButForHer(pl) && !InputTaken && !(AimedFoot != null && Time.frameCount - AimedFootFrame <= 2);
            if (_cuMine != null && pl.footGrabbed) { CupBack(ref _cuMine, pl.transform.position); return; }
            if (PourTick()) return; BdTick(); NiTick(pl); WaTick(pl);
            bool big = pl.playerScale.GetModifiedValue >= 0.7f;   // (shrunk: a bottle is as big as you)
            _cuMay = may; if (BarrelTick(pl, cam, may)) { _cuAim = null; _bkAim = null; _cuGive = _cuPour = _cuItem = false; return; }
            if (Time.time >= _cuAimAt)
            {
                _cuAimAt = Time.time + 0.1f; _cuAim = null; _cuGive = _cuItem = _cuPour = false;
                if (may && _cuMine == null) _cuAim = big && BagRoom() ? CupAimed(cam, StoneReach(pl) + 0.4f) : null;
                else if (may) { _cuPour = PourCan(); _cuGive = !_cuPour && CupCanGive(cam); _cuItem = CupGameItem(cam, StoneReach(pl) + 0.4f); if (!_cuPour && !_cuGive && !_cuItem && big && BagRoom()) _cuAim = CupAimed(cam, StoneReach(pl) + 0.4f); }
                _bkAim = may && !_cuPour && !_cuGive && !_bseOn ? BookAimed(cam, StoneReach(pl) + 0.4f) : null; if (_bkAim != null) _cuAim = null;
            }
            if (!may || !EDown() || CupTyping()) return;
            if (CupLine() != null) _cuUsed = Time.frameCount;
            if (_bkAim != null) BookRead(pl);
            else if (_cuMine == null) { if (_bseOn) BedSitEnd("E"); else if (_cuAim != null) CupTake(_cuAim); else if (NbCan()) NbStart(); else if (BedSleepCan()) BedSleepStart(); else if (BedSitCan()) BedSitStart(); }
            else if (_cuPour) PourStart();
            else if (_cuGive) CupGive();
            else if (_cuAim != null) CupTake(_cuAim);
            else if (!_cuItem) CupPut(cam, StoneReach(pl));
            _cuAimAt = 0f;
        }

        private static bool CupTyping()
        {
            var sel = UnityEngine.EventSystems.EventSystem.current != null ? UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject : null;
            if (sel != null) foreach (var c in sel.GetComponents<Component>()) if (c != null && c.GetType().Name.Contains("InputField")) return true;
            return false;
        }

        private static readonly RaycastHit[] CuHits = new RaycastHit[24];
        /// <summary>The nearest solid thing on your line of sight; you yourself don't count.</summary>
        private static bool CupSight(Camera cam, float reach, float r, QueryTriggerInteraction q, out RaycastHit best)
        {
            best = default; best.distance = float.MaxValue; bool any = false; var ray = new Ray(cam.transform.position, cam.transform.forward);
            int n = r > 0f ? Physics.SphereCastNonAlloc(ray, r, CuHits, reach, ~0, q) : Physics.RaycastNonAlloc(ray, CuHits, reach, ~0, q);
            for (int i = 0; i < n; i++)
            {
                var c = CuHits[i].collider; if (c == null || CuHits[i].distance <= 0f || CuHits[i].distance >= best.distance || c.name.StartsWith("HWC.", System.StringComparison.Ordinal) || c.GetComponentInParent<PlayerDriver>() != null || TinyInArms && c.GetComponentInParent<Giantess>() == TinyHeld) continue;   // (nor does she, in your arms)
                best = CuHits[i]; any = true;
            }
            return any;
        }
        private DestructibleProp CupAimed(Camera cam, float reach)
        {
            foreach (float r in new[] { 0f, 0.07f })
                if (CupSight(cam, reach, r, QueryTriggerInteraction.Ignore, out var h)) { var p = h.collider.GetComponentInParent<DestructibleProp>(); if (p != null && CupMesh(p.gameObject) != null) return p; }
            return null;
        }
        private static bool CupGameItem(Camera cam, float reach) => CupSight(cam, reach, 0f, QueryTriggerInteraction.Collide, out var h) && h.collider.GetComponentInParent<Interactable>() != null;   // (the same key takes the game's own things)

        private static bool CupName(string n) => n.StartsWith("Cup_", System.StringComparison.Ordinal) || n.StartsWith("Potion_", System.StringComparison.Ordinal) || n.StartsWith("Food_", System.StringComparison.Ordinal);
        /// <summary>Its finest mesh, if it is something to drink or to eat.</summary>
        private static MeshFilter CupMesh(GameObject o)
        {
            foreach (var m in o.GetComponentsInChildren<MeshFilter>(true))
                if (m.sharedMesh != null && CupName(m.sharedMesh.name) && !m.name.Contains("LOD1") && !m.name.Contains("LOD2") && m.GetComponent<MeshRenderer>() != null) return m;
            return null;
        }

        private static Held CupCopy(MeshFilter from, GameObject thing)
        {
            var o = new GameObject("HWC.Cup"); var mesh = from.sharedMesh; bool food = mesh.name.StartsWith("Food_", System.StringComparison.Ordinal);
            o.AddComponent<MeshFilter>().sharedMesh = mesh; o.AddComponent<MeshRenderer>().sharedMaterials = from.GetComponent<MeshRenderer>().sharedMaterials;
            Vector3 s = thing != null ? from.transform.lossyScale : Vector3.one; var b = mesh.bounds; float big = food ? Mathf.Max(Mathf.Abs(b.size.x * s.x), b.size.y * s.y, Mathf.Abs(b.size.z * s.z)) : b.size.y * s.y;
            s *= Mathf.Min(1f, (food ? 0.13f : 0.14f) / Mathf.Max(0.001f, big)); o.transform.localScale = s;   // (the game's cups are as big as jugs)
            return new Held { copy = o, thing = thing, food = food, size = s, mid = food ? b.center : new Vector3(0f, b.center.y, 0f), name = mesh.name };   // a cup is held round its axis, not round the middle of cup and handle
        }

        private void CupTake(DestructibleProp p)
        {
            var m = CupMesh(p.gameObject); if (m == null) return;
            var h = CupCopy(m, p.gameObject); p.gameObject.SetActive(false); _cuAim = null;
            Log.LogInfo($"[Cup] you take {h.name}"); BagSound(h, true); BagTake(h);
        }

        private void CupPut(Camera cam, float reach)
        {
            Vector3 at = CupSight(cam, reach, 0f, QueryTriggerInteraction.Ignore, out var h) ? h.point + h.normal * 0.08f : cam.transform.position + cam.transform.forward * 0.7f;
            BagSound(_cuMine, false); CupBack(ref _cuMine, at);
        }

        /// <summary>The thing itself is there again: at this place, or (null) where it was taken from.</summary>
        private static void CupBack(ref Held c, Vector3? at)
        {
            if (c == null) return;
            if (c.copy != null) Destroy(c.copy);
            if (c.thing != null)
            {
                if (at != null) { c.thing.transform.SetPositionAndRotation(at.Value, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f)); }
                c.thing.SetActive(true); var rb = c.thing.GetComponent<Rigidbody>(); if (rb != null && !rb.isKinematic) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
                Log.LogInfo($"[Cup] {c.name} is put down");
            }
            c = null;
        }

        private bool CupCanGive(Camera cam)
        {
            var g = TinyG; if (g is null || g == null || g.animator == null || _szMul != 1f && !Tall || _poKind != Potion.None || !TmFree() || _cuHers != null && _cuHers.thing != null || TinyClipOf("hwc_drinking") == null) return false;
            if (!(_tlRun == null || _tgIdle || _siOn && !_slOn && _tkGraph.IsValid() && _tkOut.GetWeight() > 0.99f)) return false;
            var chest = g.animator.GetBoneTransform(HumanBodyBones.Chest) ?? g.animator.GetBoneTransform(HumanBodyBones.Spine); if (chest == null) return false;
            Vector3 d = chest.position - cam.transform.position; return d.magnitude < (Tall ? 3f : 2.2f) && Vector3.Angle(cam.transform.forward, d) < (Tall ? 38f : 28f);
        }

        private static readonly (string, DialogueExpression)[] CupThanks = {
            ("AKIPO_DIALOGUE_CRUCIBLE_GRAB_16", DialogueExpression.Happy),                       // All this for me? You shouldn't have!
            ("AKIPO_DIALOGUE_EVENT_HUG_BOTHERING_WAYYOUARE_5", DialogueExpression.Embarrased),   // Well, thank you… it makes me very happy
            ("AKIPO_DIALOGUE_CRUCIBLE_START_6", DialogueExpression.Happy),                       // I was getting rather hungry, so your timing is impeccable
        }, CupAfter = {
            ("AKIPO_DIALOGUE_CRUCIBLE_EAT_4", DialogueExpression.Happy),                         // Oh my, that was delicious… exactly what I needed
            ("AKIPO_DIALOGUE_CRUCIBLE_HUNGRY_7", DialogueExpression.Smile),                      // I really liked that! Is it okay if I ask for more?
            ("AKIPO_DIALOGUE_GROW_END_46_1", DialogueExpression.Glowing),                        // It's so delicious…
        };

        private void CupGive()
        {
            TqSeen(); var g = TinyG; if (!KnTakes(g, PotionIn(_cuMine.name))) return; Log.LogInfo($"[Cup] you give her {_cuMine.name}{(_siOn ? " (she sits)" : "")}");
            if (_szMul != 1f) _szUntil = Mathf.Max(_szUntil, Time.time + 18f);   // (she stays big till she has drunk it and it works)
            if (!_siOn) TinyLifeEnd();   // (whatever she was idling away with)
            CupBack(ref _cuHers, null);
            _cuHers = _cuMine; _cuMine = null; _cuGive = false; _siSips = 2; StartCoroutine(PotionPopSoon(g, _cuHers.name, 1.1f));
            SayIdle(CharacterType.Akipo, KnThanks() ?? (_cuHers.food ? new[] { CupThanks[0], CupThanks[2] } : new[] { CupThanks[0], CupThanks[1] }), true); TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 4f);
            if (_siOn) _siSipAt = Time.time + 2.5f; else _tlRun = StartCoroutine(TinyDrinkRun(g));
        }

        // ---------------------------------------------------------------- she drinks
        private const float SipFrom = 1.9f, SipTop = 3.9f, SipTo = 5.9f;   // in the clip (Mixamo "Drinking", left hand): up, at her lips, down again
        private float _siSipAt, _siSipT, _siSipW; private int _siSips; private bool _cuLook;   // sips left (-1: her own cup, no end)

        /// <summary>Standing: the whole clip, with a second sip in the middle.</summary>
        private IEnumerator TinyDrinkRun(Giantess g)
        {
            yield return null; var clip = TinyClipOf("hwc_drinking");
            for (float t = 0f; t < 1.5f && TmBusy; t += Time.deltaTime) yield return null;
            if (g == null || clip == null || TmBusy || _tkGraph.IsValid() || _cuHers == null) { CupHersDown(g); if (!_tkGraph.IsValid()) _tkClose = false; _tlRun = null; yield break; }
            _tkClose = true; HoldFidgets(g); FoursLimbs(g, true);
            _tkGraph = PlayableGraph.Create("HWC.Drink"); _tkGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var p = AnimationClipPlayable.Create(_tkGraph, clip); p.SetApplyFootIK(false); p.SetApplyPlayableIK(false); p.SetSpeed(0);
            _tkOut = AnimationPlayableOutput.Create(_tkGraph, "drink", g.animator); _tkOut.SetSourcePlayable(p); _tkOut.SetWeight(0f); _tkGraph.Play();
            float at = 0f, len = 7.6f; int sips = 0; bool top = false;
            for (float w = 0f; g != null && _tkGraph.IsValid();)
            {
                HoldFidgets(g); float dt = Time.deltaTime; at += dt;
                if (!top && at > SipTop) { top = true; CupSwallow(++sips >= 2); }
                if (at > SipTo && sips < 2) { at = SipFrom; top = false; }   // (her hand is in the same place at both)
                _cuLook = at > SipFrom - 0.8f && at < SipTo - 0.7f;
                bool end = at > len; w = Mathf.MoveTowards(w, end ? 0f : 1f, dt / 0.45f); if (end && w <= 0f) break;
                p.SetTime(Mathf.Min(at, clip.length - 0.01f)); _tkOut.SetWeight(Mathf.SmoothStep(0f, 1f, w));
                if (end && _cuHers != null) CupHersDown(g);
                yield return null;
            }
            _tlRun = null; TinyKissStop(); if (!PotionManySay() && !KnDislikes(_knLast)) TinyKissSay(CupAfter); TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 4f);
        }

        private readonly List<(GameObject o, float at)> _cuEaten = new List<(GameObject, float)>();   // there again, where it was, after five minutes
        /// <summary>A bite or a sip: food gets smaller, after the last one it is gone.</summary>
        private void CupSwallow(bool last)
        {
            if (_debug.Value && _cuHers != null && TinyG != null)
            { var h = TinyG.animator.GetBoneTransform(HumanBodyBones.Head); if (h != null && _cuHers.copy != null) Log.LogInfo($"[Cup] at her lips: {Vector3.Distance(h.position, _cuHers.copy.transform.TransformPoint(_cuHers.mid)):0.00} m from her head bone"); }
            if (_cuHers != null && !_cuHers.food) DrinkSound(TinyG, _cuHers.name, last);
            if (last && _cuHers != null) PotionDrunk(_cuHers.name);
            if (_cuHers == null || !_cuHers.food) return;
            if (!last) { _cuHers.shown = 0.7f; return; }
            if (_cuHers.thing != null) _cuEaten.Add((_cuHers.thing, Time.time + 300f)); if (_cuHers.copy != null) Destroy(_cuHers.copy); _cuHers = null;
        }

        /// <summary>Out of her hand: yours goes down beside her feet, her own cup is just gone.</summary>
        private void CupHersDown(Giantess g)
        {
            _cuLook = false; if (_cuHers == null) return;
            if (g == null) { CupBack(ref _cuHers, null); return; }
            Vector3 p = g.GetPosition() - g.transform.right * 0.4f + g.transform.forward * 0.25f; p.y = TmFloor(p, p.y + 0.5f) + 0.03f;
            CupBack(ref _cuHers, p);
        }

        private static AvatarMask _cuMask;
        /// <summary>For the seat: what her body does (sit, lie), and over it the drinking arm and head. (This one has to be the last before the output: put into another mixer it plays nothing.)</summary>
        private AnimationLayerMixerPlayable CupLayers(PlayableGraph graph, AnimationMixerPlayable body, out AnimationClipPlayable drink)
        {
            var mix = AnimationLayerMixerPlayable.Create(graph, 2); graph.Connect(body, 0, mix, 0); mix.SetInputWeight(0, 1f);
            var c = TinyClipOf("hwc_drinking"); drink = default; _siSipW = 0f; _siSipT = 0f; _siSips = -1; _siSipAt = float.MaxValue; if (c == null) return mix;
            if (_cuMask == null)
            {
                _cuMask = new AvatarMask(); for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++) _cuMask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, i == (int)AvatarMaskBodyPart.Head || i == (int)AvatarMaskBodyPart.LeftArm || i == (int)AvatarMaskBodyPart.LeftFingers);
            }
            drink = AnimationClipPlayable.Create(graph, c); drink.SetApplyFootIK(false); drink.SetApplyPlayableIK(false); drink.SetSpeed(0);
            graph.Connect(drink, 0, mix, 1); mix.SetLayerMaskFromAvatarMask(1, _cuMask); mix.SetInputWeight(1, 0f); return mix;
        }

        /// <summary>Every frame while she sits. down: she is really seated (not on her way up).</summary>
        private void CupSit(Giantess g, AnimationLayerMixerPlayable mix, AnimationClipPlayable drink, bool down)
        {
            if (!drink.IsValid()) return;
            float dt = Time.deltaTime, was = _siSipT; bool has = _cuHers != null;
            if (!down && has && _siSipT < SipFrom) { CupHersDown(g); has = false; }
            _siSipW = Mathf.MoveTowards(_siSipW, has || _siSipT > SipFrom ? 1f : 0f, dt / 0.6f);
            if (_siSipT >= SipFrom)
            {
                _siSipT += dt * (down ? 1f : 1.6f);
                if (was < SipTop && _siSipT >= SipTop) { if (_siSips > 0) _siSips--; CupSwallow(_siSips == 0); }
                if (_siSipT >= SipTo)
                {
                    _siSipT = 0f; _siSipAt = Time.time + (_siSips > 0 ? 2.5f : Random.Range(9f, 18f));
                    if (_siSips == 0) { _siSips = -1; CupHersDown(g); if (!PotionManySay() && !KnDislikes(_knLast)) TinyKissSay(CupAfter); TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 4f); }
                }
            }
            else if (has && down && !_tpTouch && Time.time >= _siSipAt && _siSipW >= 1f) _siSipT = SipFrom;
            _cuLook = has && (_siSipT >= SipFrom && _siSipT < SipTo - 0.7f || Time.time > _siSipAt - 1f && down);
            drink.SetTime(_siSipT); mix.SetInputWeight(1, Mathf.SmoothStep(0f, 1f, _siSipW));
        }

        private static List<MeshFilter> _cuKinds;
        /// <summary>A cup of her own: one of the game's, as far as they are loaded here.</summary>
        private void CupOwn()
        {
            if (_cuHers != null) return;
            if (_cuKinds == null || _cuKinds.Count == 0 || _cuKinds.Any(m => m == null))
            {
                _cuKinds = Resources.FindObjectsOfTypeAll<MeshFilter>().Where(m => m.sharedMesh != null && m.sharedMesh.name.StartsWith("Cup_", System.StringComparison.Ordinal) && m.sharedMesh.name.EndsWith("LOD0", System.StringComparison.Ordinal) && m.GetComponent<MeshRenderer>() != null).GroupBy(m => m.sharedMesh.name).Select(k => k.First()).ToList();
                Log.LogInfo("[Cup] kinds here: " + (_cuKinds.Count == 0 ? "none" : string.Join(", ", _cuKinds.Select(m => m.sharedMesh.name))));
            }
            if (_cuKinds.Count == 0) return;
            _cuHers = CupCopy(_cuKinds[Random.Range(0, _cuKinds.Count)], null); _cuHers.shown = 0f; _siSips = -1; _siSipAt = Time.time + Random.Range(3f, 6f);
        }

        private Quaternion _cuTip = Quaternion.identity;
        private bool CupLeft => _pkPalm && _cuMine != null && _cuMine.copy != null;

        // ---------------------------------------------------------------- in your hand, as the game's own potions are
        private sealed class HoldAs { public string trigger; public Vector3 at, turn, mid, size; }   // its movement of the hand, its place there; its middle and size (m)
        private static HoldAs _hoAsPotion, _hoAsFood, _hoAsBig; private Held _hoOf; private string _hoTrigger; private float _cuTuck; private Vector3 _cuAt = new Vector3(0.2f, -0.17f, 0.5f);   // what the hand holds up now; how far it is out of sight; where you saw it last (from your eyes)

        /// <summary>How the game holds a potion (or something to eat) of its own.</summary>
        private static HoldAs CupHoldAs(bool food, bool big = false)
        {
            var have = big ? _hoAsBig : food ? _hoAsFood : _hoAsPotion; if (have != null) return have;
            have = new HoldAs { trigger = "Grab", at = Vector3.zero, turn = Vector3.zero, mid = Vector3.zero, size = Vector3.one * 0.2f };
            try
            {
                foreach (var p in ItemsManager.Instance.itemSpawnList.spawnList.Select(x => x.item))
                {
                    if (p == null || p.spawnPrefab == null || !(big ? p.isBigItem && p.grabAnimation != null && p.grabAnimation.Contains("Both") : food ? p.isFoodItem && !p.isBigItem : p.isPotionItem)) continue;
                    var item = p.spawnPrefab.GetComponentInChildren<GrabbableItem>(true); if (item == null || item.renderers == null) continue; var root = item.transform; bool any = false; Bounds b = default;
                    foreach (var r in item.renderers)
                    {
                        var m = r != null ? r.GetComponent<MeshFilter>() : null; if (m == null || m.sharedMesh == null) continue; var mb = m.sharedMesh.bounds;
                        for (int i = 0; i < 8; i++)
                        {
                            Vector3 c = Vector3.Scale(root.InverseTransformPoint(m.transform.TransformPoint(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i >> 1 & 2) - 1)))), root.lossyScale);
                            if (any) b.Encapsulate(c); else { b = new Bounds(c, Vector3.zero); any = true; }
                        }
                    }
                    if (!any || b.size.magnitude < 0.01f) continue;
                    have = new HoldAs { trigger = p.grabAnimation, at = p.heldPositionOffset, turn = p.heldRotationOffset, mid = b.center, size = b.size };
                    Log.LogInfo($"[Cup] held as the game holds {p.name}: {have.trigger}, at {have.at}, turned {have.turn}, middle {have.mid}, size {have.size}"); break;
                }
            }
            catch (System.Exception e) { Log.LogWarning("[Cup] how the game holds things: " + e.Message); }
            if (big) _hoAsBig = have; else if (food) _hoAsFood = have; else _hoAsPotion = have; return have;
        }

        /// <summary>You walk about with it, your hands free for it.</summary>
        private bool CupInHand()
        {
            if (_cuMine == null || _cuMine.copy == null || _pkPalm || _handsUp) return false; var pl = PlayerDriver.LocalPlayer;
            return PetYouFree(pl) && pl.animator != null && pl.animator.handTransform != null && pl.inventoryDriver != null && pl.inventoryDriver.heldItem == null && !HangingNow && _listenW <= 0f && _bseW <= 0.02f && _bsW <= 0.02f && !KissHandGone && FindArms();
        }
        /// <summary>After UpdateHands: the game's own movement brings your hand up with it, and down again.</summary>
        private void CupHoldTick()
        {
            var of = CupInHand() ? _cuMine : null; if (of == _hoOf) { CupHoldWatch(); return; }
            var pl = PlayerDriver.LocalPlayer; var pa = pl != null ? pl.animator : null; _hoOf = of; _hoIdle = 0f; _hoTried = false; _hoLogAt = Time.time + 1.2f; if (pa == null || pa.animator == null) return;
            if (of != null) { _hoTrigger = CupHoldAs(of.food).trigger; pa.animator.ResetTrigger("Idle"); pa.PlayAnimation(_hoTrigger); return; }
            if (_hoTrigger != null) pa.animator.ResetTrigger(_hoTrigger);
            if (!_handsUp && (pl.inventoryDriver == null || pl.inventoryDriver.heldItem == null)) pa.PlayAnimation("Idle");   // (else the hand has something else to do already)
        }
        private float _hoIdle, _hoLogAt; private bool _hoTried, _hoNever;   // (once was no use: that is simply how the holding looks here, never again)
        /// <summary>The game may send your hand back to rest a moment later (another place of the item bar, something put away): then up with it again, or the bottle hangs beside your fingers.</summary>
        private void CupHoldWatch()
        {
            if (_hoOf == null || _hoOf.copy == null) return; var pa = PlayerDriver.LocalPlayer != null ? PlayerDriver.LocalPlayer.animator : null; if (pa == null || pa.animator == null) return; var a = pa.animator;
            bool idle = false; string names = ""; if (!a.IsInTransition(0)) { idle = a.GetCurrentAnimatorStateInfo(0).IsName("Idle"); foreach (var c in a.GetCurrentAnimatorClipInfo(0)) if (c.clip != null) { names += c.clip.name + " "; if (c.clip.name.ToLowerInvariant().Contains("idle") && c.weight > 0.5f && !c.clip.name.ToLowerInvariant().Contains("potion")) idle = true; } }
            if (_hoLogAt > 0f && Time.time > _hoLogAt) { _hoLogAt = 0f; if (_debug.Value) Log.LogInfo($"[Cup] in your hand: {_hoOf.name}, size {_hoOf.size.ToString("F2")}, the hand plays '{names.Trim()}'{(idle ? " (at rest!)" : "")}"); }
            _hoIdle = idle ? _hoIdle + Time.deltaTime : 0f; if (_hoIdle < 0.35f || _hoTrigger == null || _hoNever) return;
            if (_hoTried) { _hoNever = true; Log.LogInfo("[Cup] raising it again changes nothing: left alone from now on"); return; }
            _hoTried = true;
            _hoIdle = -1.5f; a.ResetTrigger("Idle"); a.ResetTrigger(_hoTrigger); pa.PlayAnimation(_hoTrigger); Log.LogInfo($"[Cup] your hand had gone to rest ('{names.Trim()}'): up with {_hoOf.name} again");
        }
        /// <summary>Right before rendering: it lies in your palm where the game's own would, as big as that one; a slimmer one closer to the palm.</summary>
        private void CupInPalm(Transform t, Transform hand)
        {
            var a = CupHoldAs(_cuMine.food); var b = _cuMine.copy.GetComponent<MeshFilter>().sharedMesh.bounds; Vector3 own = Vector3.Scale(b.size, _cuMine.size); own.x = Mathf.Abs(own.x); own.z = Mathf.Abs(own.z);   // (out of a mirrored house its x size is negative)
            float k = Mathf.Min(a.size.y / Mathf.Max(0.001f, own.y), 1.15f * Mathf.Max(a.size.x, a.size.z) / Mathf.Max(0.001f, Mathf.Max(own.x, own.z)));
            Quaternion q = hand.rotation * Quaternion.Euler(a.turn); Vector3 up = q * Vector3.up, foot = hand.TransformPoint(a.at) + q * (a.mid - Vector3.up * a.size.y * 0.5f);   // its foot stands where the foot of the game's one is
            Vector3 palm = _midR != null ? (_palmR.position + _midR.position) * 0.5f : _palmR.position, to = Vector3.ProjectOnPlane(palm - (foot + up * a.size.y * 0.3f), up);
            Vector3 low = Vector3.Scale(b.center, _cuMine.size) - Vector3.up * own.y * 0.5f; float slim = (Mathf.Min(a.size.x, a.size.z) - Mathf.Min(own.x, own.z) * k) * 0.5f;
            t.localScale = _cuMine.size * k; t.rotation = q; t.position = foot + (to.sqrMagnitude > 1e-8f ? to.normalized * slim : Vector3.zero) - q * (low * k);
        }

        /// <summary>For the left hand: open under it, palm up; it stands on the palm, however thick it is, and goes with the hand when that tips it. c: the middle of its foot, r: half as wide as it is there.</summary>
        private void CupGrip(Camera cam, out Vector3 c, out Vector3 normal, out Vector3 fingers, out float r)
        {
            var t = _cuMine.copy.transform; Vector3 f = Flat(cam.transform.forward).normalized; if (f == Vector3.zero) f = Flat(cam.transform.up).normalized;
            normal = -t.up; fingers = Vector3.ProjectOnPlane(_cuTip * (f + Vector3.Cross(Vector3.up, f) * 0.25f), normal).normalized;
            var b = _cuMine.copy.GetComponent<MeshFilter>().sharedMesh.bounds; r = Mathf.Min(Mathf.Abs(b.extents.x * _cuMine.size.x), Mathf.Abs(b.extents.z * _cuMine.size.z)); c = t.position + t.rotation * CupFoot(_cuMine);
        }
        /// <summary>The middle of its foot, from its own origin, not turned.</summary>
        private static Vector3 CupFoot(Held h) { var b = h.copy.GetComponent<MeshFilter>().sharedMesh.bounds; return Vector3.Scale(new Vector3(h.mid.x, b.min.y, h.mid.z), h.size); }

        private float _cuHead;
        /// <summary>While the cup is at her lips her head belongs to the clip: the game's own turning of it towards what she looks at lets go. (Afterwards the game eases it back in by itself.)</summary>
        private void CupHead()
        {
            _cuHead = Mathf.MoveTowards(_cuHead, _cuLook || _slOn ? 1f : 0f, Time.deltaTime / 0.6f);
            var g = TinyG; var rig = _cuHead > 0f && !(g is null) && g != null && g.attentionManager != null ? g.attentionManager.headRig : null;
            if (rig != null) rig.weight = Mathf.Min(rig.weight, 1f - Mathf.SmoothStep(0f, 1f, _cuHead));
        }

        // ---------------------------------------------------------------- where you see them
        /// <summary>Right before rendering: in your hand, in hers.</summary>
        private void PlaceCups()
        {
            CupHead();
            var cam = Camera.main;
            if (_cuMine != null && _cuMine.copy != null && cam != null)
            {
                var t = _cuMine.copy.transform; var pl = PlayerDriver.LocalPlayer; bool held = _hoOf == _cuMine && pl != null && pl.animator != null && pl.animator.handTransform != null && _palmR != null;
                t.localScale = _cuMine.size; t.rotation = Quaternion.Euler(0f, cam.transform.eulerAngles.y + 60f, 0f); _cuTuck = held ? 0f : Mathf.MoveTowards(_cuTuck, _handsUp && !_pkPalm ? 1f : 0f, Time.deltaTime / 0.25f);
                if (held) { CupInPalm(t, pl.animator.handTransform); _cuAt = cam.transform.InverseTransformPoint(t.TransformPoint(_cuMine.copy.GetComponent<MeshFilter>().sharedMesh.bounds.center)); _cuTip = Quaternion.identity; }
                else if (_pkPalm)
                {   // she sits on your right hand: it is in your left one
                    Vector3 f = Flat(cam.transform.forward).normalized; if (f == Vector3.zero) f = Flat(cam.transform.up).normalized;
Vector3 r = Vector3.Cross(Vector3.up, f); t.rotation = Quaternion.AngleAxis(-14f, f) * Quaternion.AngleAxis(-8f, r) * t.rotation;   // (leaning a little to the right and towards you)
                    t.position = cam.transform.position + f * 0.38f - r * 0.19f - Vector3.up * 0.2f - t.rotation * CupFoot(_cuMine);
                }
                else
                {   // both your hands are busy: down out of sight (she is in your arms: beside her)
                    Vector3 from = _cuTuck > 0f ? _cuAt - Vector3.up * 0.7f * Mathf.SmoothStep(0f, 1f, _cuTuck) : new Vector3(0.2f, -0.17f, 0.5f);
                    t.position = cam.transform.TransformPoint(from) - t.rotation * Vector3.Scale(_cuMine.mid, _cuMine.size);
                }
                if (!held) { Quaternion upright = t.rotation; PourPlace(t, cam); _cuTip = t.rotation * Quaternion.Inverse(upright); }
            }
            if (_cuHers == null || _cuHers.copy == null) return;
            var g = TinyG; if (g is null || g == null || g.animator == null) { CupBack(ref _cuHers, null); return; }
            Transform B(HumanBodyBones b) => g.animator.GetBoneTransform(b);
            Transform hand = B(HumanBodyBones.LeftHand), mid = B(HumanBodyBones.LeftMiddleProximal), tip = B(HumanBodyBones.LeftMiddleDistal), thumb = B(HumanBodyBones.LeftThumbDistal), index = B(HumanBodyBones.LeftIndexProximal), little = B(HumanBodyBones.LeftLittleProximal) ?? B(HumanBodyBones.LeftRingProximal);
            if (hand == null || mid == null || index == null || little == null) return;
            Vector3 up = (index.position - little.position).normalized, along = (mid.position - hand.position).normalized, palm = Vector3.Cross(up, along).normalized;   // left hand: out of its palm
            Vector3 grip = tip != null && thumb != null ? (mid.position + tip.position + thumb.position) / 3f : mid.position + palm * 0.04f;
            if (_cuHers.shown < 1f && !_cuHers.food) _cuHers.shown = Mathf.MoveTowards(_cuHers.shown, 1f, Time.deltaTime / 0.4f);
            var h = _cuHers.copy.transform; Vector3 size = _cuHers.size * Mathf.Max(0.01f, _cuHers.shown), open = Vector3.ProjectOnPlane(grip - mid.position, up); if (open.sqrMagnitude < 1e-6f) open = palm;
            h.localScale = size; h.rotation = Quaternion.LookRotation(Vector3.Cross(-open.normalized, up), up);   // (the handle, at -x, away from her knuckles)
            h.position = grip - h.rotation * Vector3.Scale(_cuHers.mid, size);
            float ease = (Time.time - _cuHers.easeAt) / 0.3f; if (ease < 1f) { ease = Mathf.SmoothStep(0f, 1f, ease); h.position = Vector3.Lerp(_cuHers.from, h.position, ease); h.rotation = Quaternion.Slerp(_cuHers.turned, h.rotation, ease); }   // (from where it lay into her hand)
        }
    }
}
