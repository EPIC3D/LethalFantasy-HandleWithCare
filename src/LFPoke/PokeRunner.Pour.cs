using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Akipo in your arms or on your palm and a potion in your hand: you can pour it over her. All of it at once works stronger than drinking it (PotionWorks,
    /// PotionStrong.cs). The growing one: in your arms it does what drinking it does. On your palm there is far too much of it for so little of her: in three bursts she grows there till she gets too big to hold, you set her down, and she shoots up to her own size and on from there, four stages in a row, each twice
    /// the usual (that is nearly as big as the game lets her); after that she grows as by the stone, until midnight (rub the stone to end it).
    /// </summary>
    public partial class PokeRunner
    {
        private const float PourSeconds = 1.7f, RushStep = 2f, RushFill = 10f; private const int RushStages = 4, CrumbStages = 5; private const float CrumbStep = 3f;   // (poured over her when she was smaller still)
        private float _pourAt = -1f; private bool _pourBig, _pgCrumb; private float _sgStep = RushStep; private int _sgRush; private GameObject _pourStream; private Material _pourMat;
        private bool PourOn => _pourAt >= 0f;

        private static readonly float[] PgSize = { SizePocket, 0.16f, 0.23f, 0.31f };   // against her 1.62 m
        private const float PgFirst = 0.9f, PgEach = 1.25f, PgRise = 0.6f;   // seconds till the first burst, from one to the next, for one
        private float _pgAt = -1f, _pgFrom = SizePocket; private int _pgDone; private bool _pgEnd;
        /// <summary>end: her small size is just over (two bursts, then on the ground to her usual size); else the whole bottle was poured over her.</summary>
        private void PalmGrow(bool end) { _pgAt = Time.time; _pgDone = 0; _pgFrom = Mathf.Min(_szMul, SizePocket); _pgCrumb = !end && _szMul < 0.5f * (SizePocket + SizeCrumb); _psAt = -1f; _poDoze = 0f; _pgEnd = end; _szUntil = Time.time + 30f; if (end) Log.LogInfo("[Potion] it wears off on your palm"); }

        /// <summary>Update: she grows on your palm, burst by burst; then down with her.</summary>
        private void PourPalmTick()
        {
            if (_pgAt < 0f) return;
            var g = TinyG; if (g is null || g == null) { _pgAt = -1f; return; }
            if (_tinyEnd && _pgEnd) { _pgAt = -1f; _pgEnd = false; return; }   // (midnight came in between: ArmsGrow goes on from here)
            float t = Time.time - _pgAt - PgFirst; int last = PgSize.Length - (_pgEnd ? 2 : 1); _szUntil = Time.time + 30f;
            if (TinyInArms && !_tinyEnd && t < last * PgEach + 0.3f)
            {
                if (t < 0f) return;
                int i = Mathf.Min((int)(t / PgEach), last - 1); float k = Mathf.Clamp01((t - i * PgEach) / PgRise);
                if (i >= _pgDone)
                {
                    _pgDone = i + 1; TinySmile(ExpressionEnum.Shock, i == last - 1 ? ExpressionEnum.MouthA : ExpressionEnum.MouthO, 2f); Log.LogInfo($"[Pour] she grows on your palm: {TinyMetres * PgSize[i + 1]:0.00} m");
                    try { g.fresnelAnimation?.ApplyGrowthSmallBurst(); g.sfxManager?.PlayGrowthImpactSmall(); } catch { }
                }
                float over = 1f + 0.1f * Mathf.Sin(k * Mathf.PI) * k;   // a little too far, and back
                _szMul = Mathf.Lerp(i == 0 ? _pgFrom : PgSize[i], PgSize[i + 1], Mathf.SmoothStep(0f, 1f, k)) * over; g.scale = TinyMetres / TinyUnits * _szMul; try { g.UpdateScale(); } catch { }
                return;
            }
            _pgAt = -1f; if (TinyInArms) TinyDrop();
            if (_pgEnd) { _pgEnd = false; _szUntil = Time.time + 0.4f; return; }
            _rpWantAt = -1f; _pourBig = _tinyEnd = true; Log.LogInfo("[Pour] too big to hold: down with her");
        }
        /// <summary>0 to 1 and back: how far the bottle is over her.</summary>
        private float PourK { get { if (!PourOn) return 0f; float e = (Time.time - _pourAt) / PourSeconds; return Mathf.SmoothStep(0f, 1f, e / 0.3f) * Mathf.SmoothStep(0f, 1f, (1f - e) / 0.15f); } }

        private bool PourCan() => _cuMine != null && TinyInArms && TinyHeld != null && !_tinyBusy && !_tinyEnd && !_pourBig && !_pnOn && _pgAt < 0f && !(_twAt > 0f) && _psAt < 0f && PourKindFits(PotionIn(_cuMine.name));
        private bool PourKindFits(Potion k) => k != Potion.None && (Pocket ? k == Potion.Grow || _poKind == Potion.None : _szMul == 1f && _poKind == Potion.None);

        private void PourStart() { if (Dozes) DozeEnd("something is poured over her"); _pourAt = Time.time; _pourTint = PourTint(_cuMine); PotionPop(TinyG, _cuMine.name); _cuPour = false; Found("pour"); Log.LogInfo($"[Pour] {_cuMine.name} over her (size {_szMul:0.0})"); TinySmile(ExpressionEnum.Shock, ExpressionEnum.MouthO, 4f); }

        private void PourStop()
        {
            _pourAt = -1f; if (_pourStream != null) Destroy(_pourStream); if (_pourMat != null) Destroy(_pourMat); _pourStream = null; _pourMat = null;
        }

        /// <summary>Update. True: still pouring.</summary>
        private bool PourTick()
        {
            if (!PourOn) return false;
            if (_cuMine == null || !TinyInArms || TinyHeld == null || _tinyBusy || _tinyEnd) { PourStop(); return false; }
            if (Time.time - _pourAt < PourSeconds) return true;
            var kind = PotionIn(_cuMine.name); string name = _cuMine.name; PourStop(); CupBack(ref _cuMine, null);   // (the bottle is back where it stood)
            _knSelf = false; if (kind == Potion.Love || kind == Potion.Surprise) _knLoveHers = false;
            if (kind != Potion.Grow) kind = PotionTaken(kind); else KnTaken(kind);
            if (kind != Potion.Grow) { PourOther(TinyHeld, name, kind); return false; }
            var g = TinyHeld; bool pocket = Pocket;
            SayIdle(CharacterType.Akipo, One(pocket ? "AKIPO_DIALOGUE_BLESSING_GENERIC_1" : "AKIPO_DIALOGUE_GROW_START1_10", DialogueExpression.Shocked), true);   // Oh my goodness, I can feel the rush of magic flowing through me / I can feel it flowing!
            try { g.fresnelAnimation?.ApplyGrowthSmallBurst(); } catch { }
            if (!pocket) { TinyDrop(); _rpWantAt = -1f; }
            if (pocket) { _poKind = Potion.None; PalmGrow(false); Log.LogInfo("[Pour] far too much for one so small"); }
            else { _poKind = Potion.Grow; _poStrong = false; _poAt = Time.time + 1.2f; _poGiveUp = Time.time + 180f; _poNoRoom = false; }
            return false;
        }

        /// <summary>She has her own size again after it (from TinyOver): on it goes.</summary>
        private void PourGrown()
        {
            if (!_pourBig) { _dpStages = 0; return; } _pourBig = false; if (!_stoneOn.Value) { _dpStages = 0; Log.LogInfo("[Pour] the stone is off in the settings: no more than her own size"); return; }
            _sgRush = _pgCrumb ? CrumbStages : RushStages; _sgStep = _pgCrumb ? CrumbStep : RushStep; if (_dpStages > 0 && !_pgCrumb) _sgRush = _dpStages; _dpStages = 0; if (_pgCrumb) Log.LogInfo("[Pour] she was smaller still: even more of it"); _pgCrumb = false; _stoneOpen = false; _stoneUp = true; StoneGrowWish(true);
        }

        /// <summary>Right before rendering: the bottle tips over her head, a thin stream runs down on her.</summary>
        private void PourPlace(Transform bottle, Camera cam)
        {
            if (!PourOn || TinyHeld == null) return;
            var head = TinyHeld.animator.GetBoneTransform(HumanBodyBones.Head); if (head == null) return;
            float k = PourK, high = Mathf.Max(0.05f, 0.16f * _szMul);
            Vector3 right = Vector3.Cross(Vector3.up, Flat(cam.transform.forward)).normalized, top = Vector3.Scale(_cuMine.mid * 2f, _cuMine.size);
            Vector3 mouth = head.position + Vector3.up * (0.12f * _szMul + high);
            Quaternion tip = Quaternion.AngleAxis(108f, Vector3.Cross(Vector3.up, _pkPalm ? right : -right)) * bottle.rotation;   // leaning over her: from your left hand to the right, else to the left
            bottle.SetPositionAndRotation(Vector3.Lerp(bottle.position, mouth - tip * top, k), Quaternion.Slerp(bottle.rotation, tip, k));
            bool runs = k > 0.95f;
            if (runs && _pourStream == null)
            {
                _pourStream = GameObject.CreatePrimitive(PrimitiveType.Cylinder); _pourStream.name = "HWC.Pour"; Destroy(_pourStream.GetComponent<Collider>());
                var r = _pourStream.GetComponent<Renderer>(); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; _pourMat = new Material(Shader.Find("Sprites/Default")) { color = _pourTint }; r.sharedMaterial = _pourMat;
            }
            if (_pourStream == null) return; if (PotionIn(_cuMine.name) == Potion.Rainbow) { var c = Color.HSVToRGB(Mathf.Repeat(Time.time * 0.8f, 1f), 0.8f, 1f); c.a = 0.8f; _pourMat.color = c; }
            _pourStream.SetActive(runs); float len = Mathf.Max(0.02f, mouth.y - head.position.y - 0.08f * _szMul), wide = 0.006f * (1f + 0.25f * Mathf.Sin(Time.time * 31f));
            _pourStream.transform.position = mouth - Vector3.up * len * 0.5f; _pourStream.transform.rotation = Quaternion.identity; _pourStream.transform.localScale = new Vector3(wide, len * 0.5f, wide);
        }
    }
}
