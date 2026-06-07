using UnityEngine;

/// <summary>
/// 전진 이동과 히트박스 판정을 가진 근접 공격 스킬 데이터입니다.
/// </summary>
[CreateAssetMenu(fileName = "New Melee Attack Skill", menuName = "Project VOID/Skills/Melee Attack Skill Data")]
public class MeleeAttackSkillData : MeleeSkillData, IMeleeMovementSkillData, IMeleeHitSkillData, IPositionTargetedMeleeSkillData
{
    #region Constants

    private const int CURRENT_CONFIG_VERSION = 1;

    #endregion

    #region Serialized Fields

    [Header("Movement")]
    [SerializeField] private MeleeSkillMovementConfig _movement = new();

    [Header("Hit")]
    [SerializeField] private MeleeSkillHitConfig _hit = new();

    [Header("Hold")]
    [SerializeField] private MeleeSkillHoldConfig _hold = new();

    [Header("Final Hit")]
    [SerializeField] private MeleeSkillFinalHitConfig _finalHit = new();

    [SerializeField, HideInInspector] private int _configVersion;

    [SerializeField, HideInInspector] private float _forwardDistance = 2f;
    [SerializeField, HideInInspector] private float _moveDuration = 0.5f;
    [SerializeField, HideInInspector] private float _attackRadius = 2.5f;
    [SerializeField, HideInInspector] private float _attackAngle = 360f;
    [SerializeField, HideInInspector] private LayerMask _hitLayers;
    [SerializeField, HideInInspector] private float _damageMultiplier = 0.4f;
    [SerializeField, HideInInspector] private GameObject _skillHitEffectPrefab;
    [SerializeField, HideInInspector] private AudioCue _hitAudioCue;
    [SerializeField, HideInInspector] private float _holdMoveSpeedMultiplier = 0.75f;
    [SerializeField, HideInInspector] private float _holdTurnSpeedMultiplier = 0.35f;
    [SerializeField, HideInInspector] private bool _useCircularAimIndicator;
    [SerializeField, HideInInspector] private AnimationClip _finalAnimationClip;
    [SerializeField, HideInInspector] private float _finalAnimationLength = 0.5f;
    [SerializeField, HideInInspector] private float _finalAnimationDuration = 0.5f;
    [SerializeField, HideInInspector] private float _finalAnimationSpeedMultiplier = 1f;
    [SerializeField, HideInInspector] private float _finalForwardDistance;
    [SerializeField, HideInInspector] private float _finalMoveDuration = 0.2f;
    [SerializeField, HideInInspector] private float _finalDamageMultiplier = 1.5f;
    [SerializeField, HideInInspector] private GameObject _finalHitEffectPrefab;
    [SerializeField, HideInInspector] private AudioCue _finalHitAudioCue;

    #endregion

    #region Properties

    /// <summary>
    /// 스킬 이동 설정을 반환합니다.
    /// </summary>
    public MeleeSkillMovementConfig Movement => GetMovementConfig();

    /// <summary>
    /// 스킬 히트 설정을 반환합니다.
    /// </summary>
    public MeleeSkillHitConfig Hit => GetHitConfig();

    /// <summary>
    /// 홀드형 스킬 유지 설정을 반환합니다.
    /// </summary>
    public MeleeSkillHoldConfig Hold => GetHoldConfig();

    /// <summary>
    /// 마지막 타격 설정을 반환합니다.
    /// </summary>
    public MeleeSkillFinalHitConfig FinalHit => GetFinalHitConfig();

    /// <inheritdoc />
    public float ForwardDistance => Movement.ForwardDistance;

    /// <inheritdoc />
    public float MoveDuration => Movement.MoveDuration;

    /// <inheritdoc />
    public float AttackRadius => Hit.AttackRadius;

    /// <inheritdoc />
    public float AttackAngle => Hit.AttackAngle;

    /// <inheritdoc />
    public LayerMask HitLayers => Hit.HitLayers;

    /// <inheritdoc />
    public float DamageMultiplier => Hit.DamageMultiplier;

    /// <inheritdoc />
    public GameObject SkillHitEffectPrefab => Hit.SkillHitEffectPrefab;

    /// <inheritdoc />
    public AudioCue HitAudioCue => Hit.HitAudioCue;

    /// <inheritdoc />
    public DamageReactionConfig HitReaction => Hit.HitReaction;

    /// <inheritdoc />
    public StatusEffectConfig StatusEffect => Hit.StatusEffect;

    /// <summary>
    /// 홀드형 스킬 중 기본 이동 속도에 곱할 배율입니다.
    /// </summary>
    public float HoldMoveSpeedMultiplier => Hold.MoveSpeedMultiplier;

    /// <summary>
    /// 홀드형 스킬 중 기본 회전 속도에 곱할 배율입니다.
    /// </summary>
    public float HoldTurnSpeedMultiplier => Hold.TurnSpeedMultiplier;

    /// <summary>
    /// 전방 타격 지점의 원형 범위만 조준선으로 표시할지 여부입니다.
    /// </summary>
    public bool UseCircularAimIndicator => Hit.UseCircularAimIndicator;

    /// <inheritdoc />
    public bool UsePositionTargeting => Hit.UsePositionTargeting;

    /// <inheritdoc />
    public float PositionTargetingMinDistance => Mathf.Min(Hit.PositionTargetingMinDistance, PositionTargetingMaxDistance);

    /// <inheritdoc />
    public float PositionTargetingMaxDistance => Hit.PositionTargetingMaxDistance > 0f
        ? Hit.PositionTargetingMaxDistance
        : Mathf.Max(ForwardDistance, 0f);

    /// <summary>
    /// 마지막 타격 애니메이션 클립입니다.
    /// </summary>
    public AnimationClip FinalAnimationClip => FinalHit.AnimationClip;

    /// <summary>
    /// 마지막 타격 애니메이션 클립의 기준 길이입니다.
    /// </summary>
    public float FinalAnimationLength => FinalHit.AnimationLength;

    /// <summary>
    /// 마지막 타격 애니메이션의 목표 재생 시간입니다.
    /// </summary>
    public float FinalAnimationDuration => FinalHit.AnimationDuration;

    /// <summary>
    /// 마지막 타격 애니메이션 재생 속도 배율입니다.
    /// </summary>
    public float FinalAnimationSpeedMultiplier => FinalHit.AnimationSpeedMultiplier;

    /// <summary>
    /// 마지막 타격 중 앞으로 이동할 거리입니다.
    /// </summary>
    public float FinalForwardDistance => FinalHit.ForwardDistance;

    /// <summary>
    /// 마지막 타격 이동에 걸리는 시간입니다.
    /// </summary>
    public float FinalMoveDuration => FinalHit.MoveDuration;

    /// <summary>
    /// 마지막 타격 데미지 배율입니다.
    /// </summary>
    public float FinalDamageMultiplier => FinalHit.DamageMultiplier;

    /// <summary>
    /// 마지막 타격 시 생성할 시각 효과 프리팹입니다.
    /// </summary>
    public GameObject FinalHitEffectPrefab => FinalHit.HitEffectPrefab != null
        ? FinalHit.HitEffectPrefab
        : SkillHitEffectPrefab;

    /// <summary>
    /// 마지막 타격 시 재생할 사운드 큐입니다.
    /// </summary>
    public AudioCue FinalHitAudioCue => FinalHit.HitAudioCue != null
        ? FinalHit.HitAudioCue
        : HitAudioCue;

    /// <summary>
    /// 마지막 타격의 피격 반응 설정입니다.
    /// </summary>
    public DamageReactionConfig FinalHitReaction => FinalHit.HitReaction;

    /// <summary>
    /// 마지막 타격의 상태이상 설정입니다.
    /// </summary>
    public StatusEffectConfig FinalStatusEffect => FinalHit.StatusEffect;

    #endregion

    #region Unity Lifecycle

    private void OnEnable()
    {
        EnsureConfigMigrated();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (EnsureConfigMigrated())
        {
            UnityEditor.EditorUtility.SetDirty(this);
        }
    }
#endif

    #endregion

    #region Config Accessors

    private MeleeSkillMovementConfig GetMovementConfig()
    {
        EnsureConfigMigrated();
        return _movement;
    }

    private MeleeSkillHitConfig GetHitConfig()
    {
        EnsureConfigMigrated();
        return _hit;
    }

    private MeleeSkillHoldConfig GetHoldConfig()
    {
        EnsureConfigMigrated();
        return _hold;
    }

    private MeleeSkillFinalHitConfig GetFinalHitConfig()
    {
        EnsureConfigMigrated();
        return _finalHit;
    }

    #endregion

    #region Migration

    private bool EnsureConfigMigrated()
    {
        bool changed = EnsureConfigInstances();
        if (_configVersion >= CURRENT_CONFIG_VERSION)
        {
            return changed;
        }

        _movement.CopyFromLegacy(_forwardDistance, _moveDuration);
        _hit.CopyFromLegacy(
            _attackRadius,
            _attackAngle,
            _hitLayers,
            _damageMultiplier,
            _skillHitEffectPrefab,
            _hitAudioCue,
            _useCircularAimIndicator);
        _hold.CopyFromLegacy(_holdMoveSpeedMultiplier, _holdTurnSpeedMultiplier);
        _finalHit.CopyFromLegacy(
            _finalAnimationClip,
            _finalAnimationLength,
            _finalAnimationDuration,
            _finalAnimationSpeedMultiplier,
            _finalForwardDistance,
            _finalMoveDuration,
            _finalDamageMultiplier,
            _finalHitEffectPrefab,
            _finalHitAudioCue);

        _configVersion = CURRENT_CONFIG_VERSION;
        return true;
    }

    private bool EnsureConfigInstances()
    {
        bool changed = false;

        if (_movement == null)
        {
            _movement = new MeleeSkillMovementConfig();
            changed = true;
        }

        if (_hit == null)
        {
            _hit = new MeleeSkillHitConfig();
            changed = true;
        }

        if (_hold == null)
        {
            _hold = new MeleeSkillHoldConfig();
            changed = true;
        }

        if (_finalHit == null)
        {
            _finalHit = new MeleeSkillFinalHitConfig();
            changed = true;
        }

        return changed;
    }

    #endregion
}
