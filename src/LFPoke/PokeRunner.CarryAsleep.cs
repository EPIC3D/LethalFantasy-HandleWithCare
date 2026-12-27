using UnityEngine;

namespace LFPoke
{
    /// <summary>
    /// Small Akipo asleep on a bed: taken up into your arms she doesn't wake (the dozing of PokeRunner.PotionStrong.cs: head down, eyes shut), and laid on another
    /// bed she sleeps on there at once. Set down on her feet she wakes up, and yawns. Small z's rise from her in your arms and in bed. Prefix `_as`.
    /// </summary>
    public partial class PokeRunner
    {
        private const float AsSleeps = 240f;   // s in your arms until she has slept enough (late: until midnight)
        private bool _asArms; private float _asZ;

        private bool AsLying => _szMul == 1f && !_bsOn && !_bsMorn && !_tinyBusy && (_asGround ? !_asRises : _slAsleep && _siOn && _bsSeat.bed != null);   // (asleep in bed, or on the ground)
        private bool AsHeld => _szMul == 1f && !_pkPalm && Dozes;                                                      // (asleep in your arms, from a potion too)

        private bool AsAsleep => Dozes || AsLying || _slAsleep && _siOn;   // (asleep, wherever: she has nothing to say)

        /// <summary>From TinyLift: she was asleep, and stays so.</summary>
        private void AsLift()
        {
            _asArms = true; _poDoze = Time.time + (TinyLate ? 99999f : AsSleeps); _poDrowsy = 0f; _dozeK = 1f; _asZ = Time.time + 1f;
            TinySmile(ExpressionEnum.Happy, ExpressionEnum.MouthSmile, 1.5f); Log.LogInfo("[Bed] you take her up asleep: she sleeps on");   // (her eyes are shut in it)
        }

        /// <summary>From DozeEnd: she wakes by herself in your arms.</summary>
        private bool AsWoke(string why)
        {
            bool was = _asArms; _asArms = false; if (!was || !TinyInArms || why != "slept enough") return false;
            TinySmile(ExpressionEnum.NeutralAlt, ExpressionEnum.MouthSmile, 4f); SayIdle(CharacterType.Akipo, One("AKIPO_DIALOGUE_LEVELSTART_DUSK_FIRST_1_2", DialogueExpression.Smile), true); return true;   // But I'm not tired if you're not
        }

        /// <summary>Update, while she is small.</summary>
        private void AsTick(Giantess g)
        {
            if (_asArms && !TinyLate) _poDoze = Mathf.Min(_poDoze, Time.time + AsSleeps);   // (morning)
            bool held = AsHeld; if (!held && !AsLying || g == null || g.animator == null || Time.time < _asZ) return;
            _asZ = Time.time + 1.7f; var head = g.animator.GetBoneTransform(HumanBodyBones.Head); if (head != null) StartCoroutine(NiZed(head, held ? 0.4f : 0.6f, _niZs++ % 3));
        }

        /// <summary>LateUpdate, after her head has sunk: in your arms it leans against you.</summary>
        private void AsLean(Giantess g, Transform head)
        {
            var cam = Camera.main; if (!TinyInArms || _pkPalm || head == null || cam == null) return;
            Vector3 to = Flat(cam.transform.position - head.position); if (to.sqrMagnitude < 1e-4f) return;
            head.rotation = Quaternion.AngleAxis(12f * Mathf.SmoothStep(0f, 1f, _dozeK), Vector3.Cross(Vector3.up, to.normalized)) * head.rotation;
        }
    }
}
