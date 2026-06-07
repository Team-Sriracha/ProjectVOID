using UnityEngine;

/// <summary>
/// 근접 스킬 이동 설정입니다.
/// </summary>
[System.Serializable]
public class MeleeSkillMovementConfig
{
    #region Serialized Fields

    [Tooltip("Forward movement distance when the skill is used.")]
    [SerializeField] private float _forwardDistance = 2f;

    [Tooltip("Movement duration in seconds.")]
    [SerializeField] private float _moveDuration = 0.5f;

    #endregion

    #region Properties

    /// <summary>
    /// 스킬 발동 중 전방으로 이동할 거리입니다.
    /// </summary>
    public float ForwardDistance => _forwardDistance;

    /// <summary>
    /// 스킬 이동에 걸리는 시간입니다.
    /// </summary>
    public float MoveDuration => Mathf.Max(_moveDuration, 0f);

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 이동 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(float forwardDistance, float moveDuration)
    {
        _forwardDistance = forwardDistance;
        _moveDuration = moveDuration;
    }

    #endregion
}

/// <summary>
/// 근접 스킬 히트 판정 및 데미지 설정입니다.
/// </summary>
[System.Serializable]
public class MeleeSkillHitConfig
{
    #region Serialized Fields

    [Tooltip("Skill attack radius.")]
    [SerializeField] private float _attackRadius = 2.5f;

    [Tooltip("Skill attack angle. 360 means full-circle detection.")]
    [Range(30f, 360f)]
    [SerializeField] private float _attackAngle = 360f;

    [Tooltip("Layers that can be hit by this skill.")]
    [SerializeField] private LayerMask _hitLayers;

    [Tooltip("Damage multiplier applied to the base weapon damage.")]
    [SerializeField] private float _damageMultiplier = 0.4f;

    [Tooltip("Effect played when the skill hits.")]
    [SerializeField] private GameObject _skillHitEffectPrefab;

    [Tooltip("Audio played when the skill hits.")]
    [SerializeField] private AudioCue _hitAudioCue;

    [Tooltip("스킬 일반 히트가 피격 대상에게 적용할 히트플래시/넉백 반응입니다.")]
    [SerializeField] private DamageReactionConfig _hitReaction = new();

    [Tooltip("스킬 일반 히트가 피격 대상에게 적용할 상태이상입니다. Effect Type을 None으로 두면 상태이상을 적용하지 않습니다.")]
    [SerializeField] private StatusEffectConfig _statusEffect = new();

    [Tooltip("Displays only the circular hit area at the forward impact point instead of the movement path.")]
    [SerializeField] private bool _useCircularAimIndicator;

    [Tooltip("스킬 범위 안에서 원형 타격 지점을 직접 지정할 수 있게 합니다.")]
    [SerializeField] private bool _usePositionTargeting;

    [Tooltip("위치 지정형 스킬의 최소 목표 거리입니다.")]
    [Min(0f)]
    [SerializeField] private float _positionTargetingMinDistance;

    [Tooltip("위치 지정형 스킬의 최대 목표 거리입니다. 0이면 이동 전진 거리를 사용합니다.")]
    [Min(0f)]
    [SerializeField] private float _positionTargetingMaxDistance;

    #endregion

    #region Properties

    /// <summary>
    /// 스킬 히트 판정 반경입니다.
    /// </summary>
    public float AttackRadius => Mathf.Max(_attackRadius, 0f);

    /// <summary>
    /// 스킬 히트 판정 각도입니다.
    /// </summary>
    public float AttackAngle => Mathf.Clamp(_attackAngle, 30f, 360f);

    /// <summary>
    /// 스킬 히트 대상 레이어입니다.
    /// </summary>
    public LayerMask HitLayers => _hitLayers;

    /// <summary>
    /// 기본 무기 데미지에 곱할 스킬 데미지 배율입니다.
    /// </summary>
    public float DamageMultiplier => Mathf.Max(_damageMultiplier, 0f);

    /// <summary>
    /// 스킬 히트 시 생성할 시각 효과 프리팹입니다.
    /// </summary>
    public GameObject SkillHitEffectPrefab => _skillHitEffectPrefab;

    /// <summary>
    /// 스킬 히트 시 재생할 사운드 큐입니다.
    /// </summary>
    public AudioCue HitAudioCue => _hitAudioCue;

    /// <summary>
    /// 스킬 일반 히트의 피격 반응 설정입니다.
    /// </summary>
    public DamageReactionConfig HitReaction => _hitReaction ??= new DamageReactionConfig();

    /// <summary>
    /// 스킬 일반 히트의 상태이상 설정입니다.
    /// </summary>
    public StatusEffectConfig StatusEffect => _statusEffect ??= new StatusEffectConfig();

    /// <summary>
    /// 전방 타격 지점의 원형 범위만 조준선으로 표시할지 여부입니다.
    /// </summary>
    public bool UseCircularAimIndicator => _useCircularAimIndicator;

    /// <summary>
    /// 플레이어가 직접 지정한 위치를 원형 타격 지점으로 사용할지 여부입니다.
    /// </summary>
    public bool UsePositionTargeting => _usePositionTargeting;

    /// <summary>
    /// 위치 지정 시 허용되는 최소 수평 거리입니다.
    /// </summary>
    public float PositionTargetingMinDistance => Mathf.Max(_positionTargetingMinDistance, 0f);

    /// <summary>
    /// 위치 지정 시 허용되는 최대 수평 거리입니다. 0이면 이동 설정의 전진 거리를 사용합니다.
    /// </summary>
    public float PositionTargetingMaxDistance => Mathf.Max(_positionTargetingMaxDistance, 0f);

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 히트 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(
        float attackRadius,
        float attackAngle,
        LayerMask hitLayers,
        float damageMultiplier,
        GameObject skillHitEffectPrefab,
        AudioCue hitAudioCue,
        bool useCircularAimIndicator)
    {
        _attackRadius = attackRadius;
        _attackAngle = attackAngle;
        _hitLayers = hitLayers;
        _damageMultiplier = damageMultiplier;
        _skillHitEffectPrefab = skillHitEffectPrefab;
        _hitAudioCue = hitAudioCue;
        _hitReaction ??= new DamageReactionConfig();
        _statusEffect ??= new StatusEffectConfig();
        _useCircularAimIndicator = useCircularAimIndicator;
    }

    #endregion
}

/// <summary>
/// 홀드형 근접 스킬 유지 중 제어 설정입니다.
/// </summary>
[System.Serializable]
public class MeleeSkillHoldConfig
{
    #region Serialized Fields

    [Tooltip("Movement speed multiplier while holding the skill.")]
    [SerializeField] private float _moveSpeedMultiplier = 0.75f;

    [Tooltip("Turn speed multiplier while holding the skill.")]
    [SerializeField] private float _turnSpeedMultiplier = 0.35f;

    #endregion

    #region Properties

    /// <summary>
    /// 홀드형 스킬 중 기본 이동 속도에 곱할 배율입니다.
    /// </summary>
    public float MoveSpeedMultiplier => Mathf.Max(_moveSpeedMultiplier, 0f);

    /// <summary>
    /// 홀드형 스킬 중 기본 회전 속도에 곱할 배율입니다.
    /// </summary>
    public float TurnSpeedMultiplier => Mathf.Max(_turnSpeedMultiplier, 0f);

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 홀드 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(float moveSpeedMultiplier, float turnSpeedMultiplier)
    {
        _moveSpeedMultiplier = moveSpeedMultiplier;
        _turnSpeedMultiplier = turnSpeedMultiplier;
    }

    #endregion
}

/// <summary>
/// 홀드형 근접 스킬 종료 시 마지막 타격 설정입니다.
/// </summary>
[System.Serializable]
public class MeleeSkillFinalHitConfig
{
    #region Serialized Fields

    [Tooltip("Final hit animation. Reuses the normal skill animation when empty.")]
    [SerializeField] private AnimationClip _animationClip;

    [Tooltip("Base length of the final hit animation clip.")]
    [Min(0.01f)]
    [SerializeField] private float _animationLength = 0.5f;

    [Tooltip("Target playback duration for the final hit animation.")]
    [Min(0.01f)]
    [SerializeField] private float _animationDuration = 0.5f;

    [Tooltip("Playback speed multiplier for the final hit animation.")]
    [Min(0.01f)]
    [SerializeField] private float _animationSpeedMultiplier = 1f;

    [Tooltip("Forward movement distance during the final hit.")]
    [Min(0f)]
    [SerializeField] private float _forwardDistance;

    [Tooltip("Movement duration during the final hit.")]
    [Min(0.01f)]
    [SerializeField] private float _moveDuration = 0.2f;

    [Tooltip("Damage multiplier for the final hit.")]
    [SerializeField] private float _damageMultiplier = 1.5f;

    [Tooltip("Effect played by the final hit. Reuses the normal skill hit effect when empty.")]
    [SerializeField] private GameObject _hitEffectPrefab;

    [Tooltip("Audio played by the final hit. Reuses the normal skill hit audio when empty.")]
    [SerializeField] private AudioCue _hitAudioCue;

    [Tooltip("스킬 마무리 히트가 피격 대상에게 적용할 히트플래시/넉백 반응입니다.")]
    [SerializeField] private DamageReactionConfig _hitReaction = new();

    [Tooltip("스킬 마무리 히트가 피격 대상에게 적용할 상태이상입니다. Effect Type을 None으로 두면 상태이상을 적용하지 않습니다.")]
    [SerializeField] private StatusEffectConfig _statusEffect = new();

    #endregion

    #region Properties

    /// <summary>
    /// 마지막 타격 애니메이션 클립입니다.
    /// </summary>
    public AnimationClip AnimationClip => _animationClip;

    /// <summary>
    /// 마지막 타격 애니메이션 클립의 기준 길이입니다.
    /// </summary>
    public float AnimationLength => Mathf.Max(_animationLength, 0.01f);

    /// <summary>
    /// 마지막 타격 애니메이션의 목표 재생 시간입니다.
    /// </summary>
    public float AnimationDuration => Mathf.Max(_animationDuration, 0.01f);

    /// <summary>
    /// 마지막 타격 애니메이션 재생 속도 배율입니다.
    /// </summary>
    public float AnimationSpeedMultiplier => Mathf.Max(_animationSpeedMultiplier, 0.01f);

    /// <summary>
    /// 마지막 타격 중 앞으로 이동할 거리입니다.
    /// </summary>
    public float ForwardDistance => Mathf.Max(_forwardDistance, 0f);

    /// <summary>
    /// 마지막 타격 이동에 걸리는 시간입니다.
    /// </summary>
    public float MoveDuration => Mathf.Max(_moveDuration, 0.01f);

    /// <summary>
    /// 마지막 타격 데미지 배율입니다.
    /// </summary>
    public float DamageMultiplier => Mathf.Max(_damageMultiplier, 0f);

    /// <summary>
    /// 마지막 타격 시 생성할 시각 효과 프리팹입니다.
    /// </summary>
    public GameObject HitEffectPrefab => _hitEffectPrefab;

    /// <summary>
    /// 마지막 타격 시 재생할 사운드 큐입니다.
    /// </summary>
    public AudioCue HitAudioCue => _hitAudioCue;

    /// <summary>
    /// 스킬 마무리 히트의 피격 반응 설정입니다.
    /// </summary>
    public DamageReactionConfig HitReaction => _hitReaction ??= new DamageReactionConfig();

    /// <summary>
    /// 스킬 마무리 히트의 상태이상 설정입니다.
    /// </summary>
    public StatusEffectConfig StatusEffect => _statusEffect ??= new StatusEffectConfig();

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 마지막 타격 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(
        AnimationClip animationClip,
        float animationLength,
        float animationDuration,
        float animationSpeedMultiplier,
        float forwardDistance,
        float moveDuration,
        float damageMultiplier,
        GameObject hitEffectPrefab,
        AudioCue hitAudioCue)
    {
        _animationClip = animationClip;
        _animationLength = animationLength;
        _animationDuration = animationDuration;
        _animationSpeedMultiplier = animationSpeedMultiplier;
        _forwardDistance = forwardDistance;
        _moveDuration = moveDuration;
        _damageMultiplier = damageMultiplier;
        _hitEffectPrefab = hitEffectPrefab;
        _hitAudioCue = hitAudioCue;
        _hitReaction ??= new DamageReactionConfig();
        _statusEffect ??= new StatusEffectConfig();
    }

    #endregion
}

/// <summary>
/// 발사체 반사형 근접 스킬 설정입니다.
/// </summary>
[System.Serializable]
public class ProjectileReflectConfig
{
    #region Serialized Fields

    [Tooltip("Forward length of the reflect area maintained in front of the player.")]
    [SerializeField] private float _distance = 0.5f;

    [Tooltip("Width of the reflect area.")]
    [SerializeField] private float _width = 2f;

    [Tooltip("Height of the reflect area.")]
    [SerializeField] private float _height = 2f;

    [Tooltip("Forward offset from the player center to the start of the reflect area.")]
    [SerializeField] private float _forwardOffset = 0.85f;

    [Tooltip("Incoming angle accepted as a frontal projectile.")]
    [Range(1f, 180f)]
    [SerializeField] private float _incomingAngle = 140f;

    [Tooltip("Layers containing reflectable projectiles.")]
    [SerializeField] private LayerMask _reflectableLayers;

    [Tooltip("Damage multiplier for reflected projectiles.")]
    [SerializeField] private float _damageMultiplier = 1f;

    [Tooltip("Speed multiplier for reflected linear projectiles.")]
    [SerializeField] private float _speedMultiplier = 1f;

    [Tooltip("Horizontal speed multiplier for reflected ballistic projectiles.")]
    [SerializeField] private float _ballisticSpeedMultiplier = 1f;

    [Tooltip("When greater than 0, resets max range to this value after reflection.")]
    [SerializeField] private float _maxRange;

    [Tooltip("VFX prefab spawned when reflection succeeds.")]
    [SerializeField] private GameObject _effectPrefab;

    [Tooltip("Audio cue played when reflection succeeds.")]
    [SerializeField] private AudioCue _audioCue;

    #endregion

    #region Properties

    /// <summary>
    /// 플레이어 정면으로 유지되는 반사 영역의 전방 길이입니다.
    /// </summary>
    public float Distance => Mathf.Max(_distance, 0.01f);

    /// <summary>
    /// 반사 영역의 좌우 폭입니다.
    /// </summary>
    public float Width => Mathf.Max(_width, 0.01f);

    /// <summary>
    /// 반사 영역의 높이입니다.
    /// </summary>
    public float Height => Mathf.Max(_height, 0.01f);

    /// <summary>
    /// 플레이어 중심에서 반사 영역 시작점까지의 전방 오프셋입니다.
    /// </summary>
    public float ForwardOffset => Mathf.Max(_forwardOffset, 0f);

    /// <summary>
    /// 정면에서 날아오는 발사체로 인정할 입사각입니다.
    /// </summary>
    public float IncomingAngle => Mathf.Clamp(_incomingAngle, 1f, 180f);

    /// <summary>
    /// 반사 가능한 발사체 레이어입니다.
    /// </summary>
    public LayerMask ReflectableLayers => _reflectableLayers;

    /// <summary>
    /// 반사된 발사체의 데미지 배율입니다.
    /// </summary>
    public float DamageMultiplier => Mathf.Max(_damageMultiplier, 0f);

    /// <summary>
    /// 반사된 직선 발사체의 속도 배율입니다.
    /// </summary>
    public float SpeedMultiplier => Mathf.Max(_speedMultiplier, 0.01f);

    /// <summary>
    /// 반사된 포물선 발사체의 수평 속도 배율입니다.
    /// </summary>
    public float BallisticSpeedMultiplier => Mathf.Max(_ballisticSpeedMultiplier, 0.01f);

    /// <summary>
    /// 0보다 크면 반사 후 최대 사거리를 이 값으로 덮어씁니다.
    /// </summary>
    public float MaxRange => Mathf.Max(_maxRange, 0f);

    /// <summary>
    /// 반사 성공 시 생성할 시각 효과 프리팹입니다.
    /// </summary>
    public GameObject EffectPrefab => _effectPrefab;

    /// <summary>
    /// 반사 성공 시 재생할 사운드 큐입니다.
    /// </summary>
    public AudioCue AudioCue => _audioCue;

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 반사 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(
        float distance,
        float width,
        float height,
        float forwardOffset,
        float incomingAngle,
        LayerMask reflectableLayers,
        float damageMultiplier,
        float speedMultiplier,
        float ballisticSpeedMultiplier,
        float maxRange,
        GameObject effectPrefab,
        AudioCue audioCue)
    {
        _distance = distance;
        _width = width;
        _height = height;
        _forwardOffset = forwardOffset;
        _incomingAngle = incomingAngle;
        _reflectableLayers = reflectableLayers;
        _damageMultiplier = damageMultiplier;
        _speedMultiplier = speedMultiplier;
        _ballisticSpeedMultiplier = ballisticSpeedMultiplier;
        _maxRange = maxRange;
        _effectPrefab = effectPrefab;
        _audioCue = audioCue;
    }

    #endregion
}
