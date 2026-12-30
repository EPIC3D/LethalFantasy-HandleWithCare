using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo throws something, with her left hand (what she holds is in that one). A bottle she doesn't care for: she takes it from you and away it goes, broken; the thing itself is back in its old place after five minutes.
    /// And whatever loose thing lies about near her at you, when you take no notice of her (PokeRunner.TinyIgnore.cs): the thing itself, from its first bounce on in the game's own physics, and it stays where it comes to rest (nothing near: something small to eat). It only bumps against you, and a step aside is enough to dodge it. Prefix `_ht`.
    /// </summary>
    public partial class PokeRunner
    {
        private const float HtPick = 1f, HtUp = 1.45f, HtGo = 2.42f;   // s in the clip: her hand is at the ground; she is up again; she lets go
        private float _htSaid = -99f; private bool _htHit; private Vector3 _htVel;   // _htVel: how you move
        private static List<MeshFilter> _htKinds;

        /// <summary>Something small to eat, one of the game's, as far as they are loaded here. Null: none.</summary>
        private static Held HtSmall()
        {
            if (_htKinds == null || _htKinds.Count == 0 || _htKinds.Any(m => m == null))
            {
                _htKinds = Resources.FindObjectsOfTypeAll<MeshFilter>().Where(m => m.sharedMesh != null && m.sharedMesh.name.StartsWith("Food_", System.StringComparison.Ordinal) && !m.sharedMesh.name.Contains("LOD1") && !m.sharedMesh.name.Contains("LOD2") && m.GetComponent<MeshRenderer>() != null).GroupBy(m => m.sharedMesh.name).Select(k => k.First()).ToList();
                Log.LogInfo("[Throw] small things here: " + (_htKinds.Count == 0 ? "none" : string.Join(", ", _htKinds.Select(m => m.sharedMesh.name))));
            }
            return _htKinds.Count == 0 ? null : CupCopy(_htKinds[Random.Range(0, _htKinds.Count)], null);
        }

        /// <summary>Its one mesh, if it is a loose thing she can lift and throw. (No bottles: those are to drink.)</summary>
        private static MeshFilter HtMesh(DestructibleProp p)
        {
            if (p == null || p.rigidbody == null || p.rigidbody.isKinematic) return null; MeshFilter one = null;
            foreach (var m in p.GetComponentsInChildren<MeshFilter>())
            {
                var r = m.GetComponent<MeshRenderer>(); if (m.sharedMesh == null || r == null || m.name.Contains("LOD1") || m.name.Contains("LOD2") || m.name.Contains("LOD3") || m.sharedMesh.name.Contains("LOD1") || m.sharedMesh.name.Contains("LOD2") || m.sharedMesh.name.Contains("LOD3")) continue;
                if (one != null) return null; one = m;
            }
            if (one == null || one.sharedMesh.name.StartsWith("Potion_", System.StringComparison.Ordinal)) return null;
            Vector3 s = Vector3.Scale(one.sharedMesh.bounds.size, one.transform.lossyScale); float big = Mathf.Max(Mathf.Abs(s.x), Mathf.Max(Mathf.Abs(s.y), Mathf.Abs(s.z))); return big > 0.07f && big < 0.65f ? one : null;
        }

        private DestructibleProp _htProp; private MeshFilter _htMesh; private DestructibleProp _htLast;
        /// <summary>A loose thing near her, and the way to where she has it before her when she faces you. False: none.</summary>
        private bool HtFind(Giantess g, Vector3 you, float reach, out List<Vector3> way)
        {
            way = null; _htProp = null; Vector3 at = g.GetPosition(); at.y = TmFloor(at, at.y + 0.3f); var all = new List<(DestructibleProp p, MeshFilter m, float key)>(); var seen = new HashSet<DestructibleProp>();
            foreach (var c in Physics.OverlapSphere(at + Vector3.up * 0.6f, reach, ~0, QueryTriggerInteraction.Ignore))
            {
                var p = c.GetComponentInParent<DestructibleProp>(); if (p == null || !seen.Add(p)) continue; var m = HtMesh(p); if (m == null) continue;
                float up = m.GetComponent<MeshRenderer>().bounds.center.y - at.y; if (up < -0.5f || up > 1.4f) continue; all.Add((p, m, Flat(p.transform.position - at).magnitude + Random.Range(0f, 2f) + (up > 0.5f ? 1f : 0f) + (p == _htLast ? 4f : 0f)));
            }
            int tries = 0;
            foreach (var (p, m, _) in all.OrderBy(x => x.key).Take(5))
            {
                Vector3 mid = m.GetComponent<MeshRenderer>().bounds.center, d = Flat(you - mid).normalized; if (d == Vector3.zero) continue;
                foreach (float turn in new[] { 0f, 40f, -40f, 80f, -80f })
                {
                    Vector3 s = mid - Quaternion.Euler(0f, turn, 0f) * d * 0.45f; s.y = TmFloor(s, mid.y + 0.3f); if (mid.y - s.y > 1.4f || !TmClear(g, s, s - d * 0.2f) || HtWay(s + Vector3.up * 1.5f, you, g, out _)) continue;
                    if (++tries > 6) return false; var w = TmClear(g, at, s) ? new List<Vector3> { s } : null; if (w == null) continue;   // (only straight to it: no long way round for this)
                    way = w; _htProp = p; _htMesh = m; return true;
                }
            }
            return false;
        }

        /// <summary>Out of the world, into her hand.</summary>
        private Held HtTake()
        {
            var p = _htProp; var m = _htMesh; _htProp = null; if (p == null || m == null || !p.gameObject.activeInHierarchy) return HtSmall(); _htLast = p;
            var o = new GameObject("HWC.Thrown"); o.AddComponent<MeshFilter>().sharedMesh = m.sharedMesh; o.AddComponent<MeshRenderer>().sharedMaterials = m.GetComponent<MeshRenderer>().sharedMaterials; Vector3 s = m.transform.lossyScale; o.transform.localScale = s; o.transform.SetPositionAndRotation(m.transform.position, m.transform.rotation);
            var h = new Held { copy = o, thing = p.gameObject, food = true, size = s, mid = m.sharedMesh.bounds.center, name = m.sharedMesh.name, from = m.transform.position, turned = m.transform.rotation, easeAt = Time.time }; p.gameObject.SetActive(false); Log.LogInfo($"[Throw] she takes {h.name}"); return h;
        }

        /// <summary>The thing itself where its copy is now, moving on by the game's own physics.</summary>
        private static void HtLoose(Held h, Vector3 v, Vector3 spin)
        {
            var t = h.thing; if (t == null) return; var x = h.copy != null ? h.copy.transform : null; var p = t.GetComponent<DestructibleProp>(); MeshFilter m = null; foreach (var f in t.GetComponentsInChildren<MeshFilter>(true)) if (x != null && f.sharedMesh == x.GetComponent<MeshFilter>().sharedMesh) { m = f; break; }
            if (x != null && m != null) { Quaternion back = Quaternion.Inverse(m.transform.rotation); Vector3 off = back * (t.transform.position - m.transform.position); Quaternion turn = back * t.transform.rotation; t.transform.SetPositionAndRotation(x.position + x.rotation * off, x.rotation * turn); }
            t.SetActive(true); var rb = t.GetComponent<Rigidbody>(); if (rb != null && !rb.isKinematic) { rb.velocity = v; rb.angularVelocity = spin; rb.WakeUp(); }
            try { if (p != null && p.audioRandomizer != null) p.audioRandomizer.PlayAudioMultiplier(0.7f); else BarrelKnock(0.3f); } catch { }
        }

        private static readonly RaycastHit[] HtHits = new RaycastHit[24];
        /// <summary>Is there something between? (You, she herself and what is ours don't count.)</summary>
        private static bool HtWay(Vector3 a, Vector3 b, Giantess g, out RaycastHit best)
        {
            best = default; best.distance = float.MaxValue; bool any = false; Vector3 d = b - a; if (d.sqrMagnitude < 1e-8f) return false; int n = Physics.RaycastNonAlloc(a, d.normalized, HtHits, d.magnitude, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = HtHits[i].collider; if (c == null || HtHits[i].distance >= best.distance || c.name.StartsWith("HWC.", System.StringComparison.Ordinal) || c.GetComponentInParent<PlayerDriver>() != null || c.GetComponentInParent<Giantess>() == g) continue;
                best = HtHits[i]; any = true;
            }
            return any;
        }

        /// <summary>Somewhere beside you with room for it to fly. False: nowhere.</summary>
        private static bool HtAside(Giantess g, Camera cam, out Vector3 dir)
        {
            dir = default; Vector3 d = Flat(cam.transform.position - g.GetPosition()).normalized; if (d == Vector3.zero) return false; Vector3 from = g.GetPosition() + Vector3.up * 1.3f; float s = Random.value < 0.5f ? 1f : -1f;
            foreach (float a in new[] { 70f * s, -70f * s, 105f * s, -105f * s, 50f * s, -50f * s, 150f }) { Vector3 to = Quaternion.Euler(0f, a, 0f) * d; if (HtWay(from, from + to * 3.5f, g, out _)) continue; dir = to; return true; }
            return false;
        }

        /// <summary>From KnRefuse: she takes the bottle out of your hand, and away with it. False: not now, then she only says no.</summary>
        private bool HtTossTry(Giantess g, (string, DialogueExpression)[] lines)
        {
            var cam = Camera.main; if (cam == null || _cuMine == null || _cuMine.copy == null || _cuMine.food || _siOn || _szMul != 1f || TinyInArms || _youSmall || !HtAside(g, cam, out var dir)) return false;
            TinyLifeEnd(); CupBack(ref _cuHers, null); _cuHers = _cuMine; _cuMine = null; _cuGive = false; _knNoAt = Time.time + 5f; BagSound(_cuHers, true); SayIdle(CharacterType.Akipo, lines, true);
            Log.LogInfo($"[Throw] she takes {_cuHers.name} from you and throws it away"); _tlRun = StartCoroutine(HtTossRun(g, dir)); return true;
        }

        private IEnumerator HtTossRun(Giantess g, Vector3 dir)
        {
            yield return null; TinySmile(ExpressionEnum.Serious, ExpressionEnum.MouthI, 6f); TinyShake(1f, 2f); for (float t = 0f; t < 1.1f; t += Time.deltaTime) yield return null;
            if (g != null) { var turn = HtTurn(g, dir); while (turn.MoveNext()) yield return turn.Current; }
            if (g != null && !TmBusy) { Vector3 to = g.GetPosition() + dir * 5f; to.y = TmFloor(to, g.GetPosition().y + 1f); var go = HtThrow(g, () => to, false); while (go.MoveNext()) yield return go.Current; }
            if (g != null) { CupHersDown(g); var turn = LvTurn(g, false); while (turn.MoveNext()) yield return turn.Current; TinySmile(ExpressionEnum.Smug, ExpressionEnum.MouthI, 4f); TinyReply("hwc_dismiss", 0.2f, false); }
            _tgStop = false; _tlRun = null;
        }

        /// <summary>She turns on the spot to that side.</summary>
        private IEnumerator HtTurn(Giantess g, Vector3 dir)
        {
            _tmGoal = g.GetPosition(); _tmFace = dir; _tmStop = 0.1f; yield return null; yield return null;
            for (float t = 0f; t < 4f && TmBusy; t += Time.deltaTime) yield return null;
            _tmGoal = null; _tmStop = -1f; for (float t = 0f; t < 1f && TmBusy; t += Time.deltaTime) yield return null;
            _tmArrived = false;
        }

        /// <summary>The clip (Mixamo "Throw Object", left hand): thrown to that place. pick: what she picks up first; null: it is in her hand already, so that part is left out. off: she thinks better of it. atYou: does it get you? (_htHit, a moment later)</summary>
        private IEnumerator HtThrow(Giantess g, System.Func<Vector3> to, bool atYou, System.Func<Held> pick = null, System.Func<bool> off = null, bool low = true)
        {
            _htHit = false; var clip = TinyClipOf("hwc_throw_object"); if (clip == null || g == null || TmBusy || _tkGraph.IsValid() || pick == null && _cuHers == null) yield break;
            _tkClose = true; HoldFidgets(g); FoursLimbs(g, true); _tkGraph = PlayableGraph.Create("HWC.Throw"); _tkGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var p = AnimationClipPlayable.Create(_tkGraph, clip); p.SetApplyFootIK(false); p.SetApplyPlayableIK(false); p.SetSpeed(0); _tkOut = AnimationPlayableOutput.Create(_tkGraph, "throw", g.animator); _tkOut.SetSourcePlayable(p); _tkOut.SetWeight(0f); _tkGraph.Play();
            float from = pick == null ? HtUp : low ? 0f : HtUp - 0.2f, end = clip.length - 0.05f; bool gone = false, has = pick == null;
            for (float t = from; t < end && g != null && _tkGraph.IsValid(); t += Time.deltaTime)
            {
                HoldFidgets(g); p.SetTime(t); _tkOut.SetWeight(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(t - from, end - t) / 0.35f)));
                if (!gone && end > t + 0.5f && off != null && off()) { end = t + 0.35f; gone = true; Log.LogInfo("[Throw] you look at her: she lets it be"); }
                if (!has && !gone && t >= Mathf.Max(HtPick, from + 0.15f)) { has = true; if (_cuHers == null) _cuHers = pick(); }
                if (!gone) { Vector3 d = Flat(to() - g.GetPosition()); if (d.magnitude > 0.2f) g.SetRotation(Quaternion.Slerp(g.GetRotation(), Quaternion.LookRotation(d), 1f - Mathf.Exp(-5f * Time.deltaTime))); }
                if (!gone && t >= HtGo)
                {
                    gone = true; var h = _cuHers; _cuHers = null;
                    if (h != null && h.copy != null)
                    {
                        Vector3 at = h.copy.transform.TransformPoint(h.copy.GetComponent<MeshFilter>().sharedMesh.bounds.center), aim = to(); float fly = Mathf.Clamp((aim - at).magnitude / 11f, 0.2f, 1.3f); if (atYou) aim += _htVel * fly;
                        StartCoroutine(HtFly(g, h, at, (aim - at) / fly + Vector3.up * 4.9f * fly, atYou));
                    }
                }
                yield return null;
            }
            TinyKissStop();
        }

        private IEnumerator HtFly(Giantess g, Held h, Vector3 p, Vector3 v, bool atYou)
        {
            var o = h.copy; var x = o.transform; Color tint = PourTint(h); Vector3 mid = Vector3.Scale(o.GetComponent<MeshFilter>().sharedMesh.bounds.center, x.localScale), axis = Vector3.Cross(Vector3.up, v).normalized; float spin = 540f, lies = 0f; bool broken = false;
            bool real = h.thing != null && o.name == "HWC.Thrown"; if (h.thing != null && !real) _cuEaten.Add((h.thing, Time.time + 300f));   // (there again later, where it was)
            for (float t = 0f; t < 7f && o != null && InLobbyNow && !broken; t += Time.deltaTime)
            {
                if (lies > 0f) { if (Time.time > lies) break; yield return null; continue; }
                float dt = Mathf.Min(Time.deltaTime, 0.04f); v += Vector3.down * 9.81f * dt; Vector3 next = p + v * dt; var cam = Camera.main;
                if (atYou && cam != null)
                {
                    Vector3 you = cam.transform.position - Vector3.up * 0.25f, s = next - p; float k = Mathf.Clamp01(Vector3.Dot(you - p, s) / Mathf.Max(1e-6f, s.sqrMagnitude));
                    if ((p + s * k - you).magnitude < 0.34f) { atYou = false; _htHit = true; PlayTouch(TouchKey, _pokeSound.Value); StartCamJolt(1.3f); Log.LogInfo("[Throw] it got you"); next = p; v = new Vector3(-v.x * 0.15f, 0.6f, -v.z * 0.15f); spin *= 0.4f; if (real) { HtLoose(h, v, axis * 2f); real = false; break; } }
                }
                if (HtWay(p, next, g, out var hit))
                {
                    if (real) { float r = Mathf.Min(0.12f, o.GetComponent<MeshRenderer>().bounds.extents.magnitude * 0.5f); p = hit.point + hit.normal * r; x.position = p - x.rotation * mid; HtLoose(h, Vector3.Reflect(v, hit.normal) * 0.45f, axis * 4f); real = false; Log.LogInfo($"[Throw] {h.name} hits {hit.collider.name}"); break; }
                    if (!h.food) { broken = true; BarrelGame(SoundType.PropCeramic, 0.6f); BarrelGame(SoundType.ItemGlassDrop, 0.9f); DipSplash(hit.point + hit.normal * 0.05f, tint, 16, 0.7f); Log.LogInfo($"[Throw] {h.name} is broken"); break; }
                    next = hit.point + hit.normal * 0.04f; bool rests = hit.normal.y > 0.6f && Mathf.Abs(v.y) < 1.6f; if (!rests) BarrelTick(0.3f); v = Vector3.Reflect(v, hit.normal) * 0.4f; spin *= 0.5f; if (rests) { lies = Time.time + 4f; v = Vector3.zero; }
                }
                p = next; x.rotation = Quaternion.AngleAxis(spin * dt, axis) * x.rotation; x.position = p - x.rotation * mid; yield return null;
            }
            if (real) { if (o != null && InLobbyNow) HtLoose(h, Vector3.zero, Vector3.zero); else if (h.thing != null) h.thing.SetActive(true); }   // (flew off somewhere: never lost)
            if (o != null) Destroy(o);
        }

        // ---------------------------------------------------------------- you take no notice of her
        /// <summary>A push, if she is right beside you; else something small flies your way. quick: you are walking on, no time to look for something first.</summary>
        private IEnumerator HtNudgeRun(Giantess g, bool quick)
        {
            yield return null; var me = _tlRun; var A = CharacterType.Akipo; var pl = PlayerDriver.LocalPlayer; var cam = Camera.main; if (g == null || pl == null || cam == null) { _tlRun = null; yield break; }
            bool Still() => g != null && IgOn && TmFree() && !TmBusy && !_tmCome && !InputTaken && !pl.stunned && !pl.killed && PetYouFree(pl); var hey = One("AKIPO_DIALOGUE_RECOIL_EXPLOSION_4", DialogueExpression.Frustrated);   // Hey!
            bool got = false, can = pl.playerScale.GetModifiedValue >= 0.7f; TinySmile(ExpressionEnum.Angry, ExpressionEnum.MouthI, 7f);
            var turn = LvTurn(g, false); while (turn.MoveNext()) yield return turn.Current;
            if (!quick && can && Still() && Flat(pl.transform.position - g.GetPosition()).magnitude < 2.2f && Random.value < 0.5f)
            {
                Log.LogInfo("[Ignored] she gives you a push"); SayIdle(A, hey, true); var strike = SlStrike(g, true); while (strike.MoveNext()) yield return strike.Current;
                got = _slHand; _slHand = false; _slAt = -1f;
            }
            else if (Still())
            {
                Vector3 You() { var c = Camera.main; return c != null ? c.transform.position - Vector3.up * 0.25f : pl.transform.position + Vector3.up * 1.2f; }
                bool On() => g != null && IgOn && TmFree() && !_tmCome && !InputTaken; bool low = true;
                if (HtFind(g, You(), quick ? 2.5f : 5f, out var way))
                {
                    var thing = _htProp; Vector3 mid = _htMesh.GetComponent<MeshRenderer>().bounds.center; Log.LogInfo($"[Ignored] she has seen {_htMesh.sharedMesh.name}, {Flat(mid - g.GetPosition()).magnitude:0.0} m away"); if (Flat(way[0] - g.GetPosition()).magnitude > 0.25f) { var walk = OwnWalk(g, way, Flat(You() - way[0]).normalized, 8f, On); while (walk.MoveNext()) yield return walk.Current; }
                    if (g != null && thing != null && _htMesh != null && Flat(_htMesh.GetComponent<MeshRenderer>().bounds.center - g.GetPosition()).magnitude < 0.9f) { _htProp = thing; low = mid.y - TmFloor(g.GetPosition(), g.GetPosition().y + 0.3f) < 0.5f; } else _htProp = null;
                }
                if (On() && !TmBusy && _cuHers == null && (You() - g.GetPosition()).magnitude < 14f && !HtWay(g.GetPosition() + Vector3.up * 1.5f, You(), g, out _))
                {
                    Log.LogInfo("[Ignored] she picks something up to throw at you"); SayIdle(A, hey, true); var go = HtThrow(g, You, true, HtTake, () => !IgOn, low); while (go.MoveNext()) yield return go.Current; got = _htHit;
                }
                else Log.LogInfo("[Ignored] nothing to throw, or no clear way to you");
            }
            if (g != null)
            {
                if (got) { _htSaid = Time.time; TinySmile(ExpressionEnum.Smug, ExpressionEnum.MouthSmile, 5f); SayIdle(A, One("AKIPO_DIALOGUE_EVENT_FMASSAGE_IDLE_18_2", DialogueExpression.Smug), true); }   // Hehe, I got you! You should have seen your face
                for (float t = 0f; t < 1.5f; t += Time.deltaTime) yield return null;
            }
            _tgIdle = _tgStop = false; _igRun = null; _tlRun = null;
        }
    }
}
