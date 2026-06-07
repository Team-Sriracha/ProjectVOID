using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// 사용 아이템의 공통 애니메이션 설정입니다.
/// </summary>
[System.Serializable]
public class UsableAnimationConfig
{
    #region Serialized Fields

    [Tooltip("Animator Override Controller used to replace the player UseItem state clip for this item.")]
    [SerializeField] private AnimatorOverrideController _overrideController;

    [Tooltip("Base length of the overridden use animation clip.")]
    [Min(0.01f)]
    [SerializeField] private float _useAnimationLength = 1f;

    [Tooltip("Target playback duration for the use animation.")]
    [Min(0.01f)]
    [SerializeField] private float _useAnimationDuration = 0.5f;

    #endregion

    #region Properties

    /// <summary>
    /// 아이템 사용 애니메이션 오버라이드 컨트롤러를 반환합니다.
    /// </summary>
    public AnimatorOverrideController OverrideController => _overrideController;

    /// <summary>
    /// 원본 사용 애니메이션 클립의 기준 길이를 반환합니다.
    /// </summary>
    public float UseAnimationLength => Mathf.Max(_useAnimationLength, 0.01f);

    /// <summary>
    /// 실제 사용 애니메이션 재생 시간을 반환합니다.
    /// </summary>
    public float UseAnimationDuration => Mathf.Max(_useAnimationDuration, 0.01f);

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 애니메이션 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(
        AnimatorOverrideController overrideController,
        float useAnimationLength,
        float useAnimationDuration)
    {
        _overrideController = overrideController;
        _useAnimationLength = useAnimationLength;
        _useAnimationDuration = useAnimationDuration;
    }

    #endregion
}

/// <summary>
/// 투척형 사용 아이템 설정입니다.
/// </summary>
[System.Serializable]
public class ThrowableItemConfig
{
    #region Serialized Fields

    [SerializeField] private GameObject _projectilePrefab;
    [SerializeField] private float _damage = 20f;
    [SerializeField] private float _launchSpeed = 18f;
    [SerializeField] private float _launchHeight = 5f;
    [SerializeField] private float _gravity = 18f;

    [Tooltip("Delay before explosion after impact. 0 explodes immediately on impact.")]
    [FormerlySerializedAs("_maxLifetime")]
    [SerializeField] private float _impactFuseDelay = 2f;

    [SerializeField] private float _maxRange = 18f;

    [Range(0.05f, 1f)]
    [SerializeField] private float _minLaunchSpeedMultiplier = 0.15f;

    [SerializeField] private float _chargeDuration = 0.75f;
    [SerializeField] private float _explosionRadius = 3f;
    [SerializeField] private float _impactIndicatorRadius = 3f;

    [Range(8, 64)]
    [SerializeField] private int _trajectorySampleCount = 24;

    [SerializeField] private LayerMask _collisionLayers = ~0;
    [SerializeField] private LayerMask _damageLayers;
    [SerializeField] private LayerMask _explosionBlockLayers;

    #endregion

    #region Properties

    /// <summary>
    /// 투척 후 생성할 발사체 프리팹을 반환합니다.
    /// </summary>
    public GameObject ProjectilePrefab => _projectilePrefab;

    /// <summary>
    /// 기본 피해량을 반환합니다.
    /// </summary>
    public float Damage => Mathf.Max(_damage, 0f);

    /// <summary>
    /// 최대 발사 속도를 반환합니다.
    /// </summary>
    public float LaunchSpeed => Mathf.Max(_launchSpeed, 0.01f);

    /// <summary>
    /// 포물선 발사 높이를 반환합니다.
    /// </summary>
    public float LaunchHeight => Mathf.Max(_launchHeight, 0f);

    /// <summary>
    /// 포물선 중력값을 반환합니다.
    /// </summary>
    public float Gravity => Mathf.Max(_gravity, 0.01f);

    /// <summary>
    /// 충돌 후 폭발까지 대기 시간을 반환합니다.
    /// </summary>
    public float ImpactFuseDelay => Mathf.Max(_impactFuseDelay, 0f);

    /// <summary>
    /// 최대 사거리를 반환합니다.
    /// </summary>
    public float MaxRange => Mathf.Max(_maxRange, 0.1f);

    /// <summary>
    /// 최소 차징 발사 속도 비율을 반환합니다.
    /// </summary>
    public float MinLaunchSpeedMultiplier => Mathf.Clamp(_minLaunchSpeedMultiplier, 0.05f, 1f);

    /// <summary>
    /// 최대 차징 시간을 반환합니다.
    /// </summary>
    public float ChargeDuration => Mathf.Max(_chargeDuration, 0.01f);

    /// <summary>
    /// 폭발 반경을 반환합니다.
    /// </summary>
    public float ExplosionRadius => Mathf.Max(_explosionRadius, 0f);

    /// <summary>
    /// 착탄 표시 반경을 반환합니다.
    /// </summary>
    public float ImpactIndicatorRadius => _impactIndicatorRadius > 0f ? _impactIndicatorRadius : ExplosionRadius;

    /// <summary>
    /// 조준 궤적 샘플 수를 반환합니다.
    /// </summary>
    public int TrajectorySampleCount => Mathf.Clamp(_trajectorySampleCount, 8, 64);

    /// <summary>
    /// 투척체 충돌 레이어를 반환합니다.
    /// </summary>
    public LayerMask CollisionLayers => _collisionLayers;

    /// <summary>
    /// 폭발 피해 레이어를 반환합니다.
    /// </summary>
    public LayerMask DamageLayers => _damageLayers.value != 0
        ? _damageLayers
        : LayerMask.GetMask("Player", "Mob", "LootBox");

    /// <summary>
    /// 폭발 차폐 레이어를 반환합니다.
    /// </summary>
    public LayerMask ExplosionBlockLayers => _explosionBlockLayers.value != 0
        ? _explosionBlockLayers
        : LayerMask.GetMask("Wall", "LootBox", "MapObject");

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 투척 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(
        GameObject projectilePrefab,
        float damage,
        float launchSpeed,
        float launchHeight,
        float gravity,
        float impactFuseDelay,
        float maxRange,
        float minLaunchSpeedMultiplier,
        float chargeDuration,
        float explosionRadius,
        float impactIndicatorRadius,
        int trajectorySampleCount,
        LayerMask collisionLayers,
        LayerMask damageLayers,
        LayerMask explosionBlockLayers)
    {
        _projectilePrefab = projectilePrefab;
        _damage = damage;
        _launchSpeed = launchSpeed;
        _launchHeight = launchHeight;
        _gravity = gravity;
        _impactFuseDelay = impactFuseDelay;
        _maxRange = maxRange;
        _minLaunchSpeedMultiplier = minLaunchSpeedMultiplier;
        _chargeDuration = chargeDuration;
        _explosionRadius = explosionRadius;
        _impactIndicatorRadius = impactIndicatorRadius;
        _trajectorySampleCount = trajectorySampleCount;
        _collisionLayers = collisionLayers;
        _damageLayers = damageLayers;
        _explosionBlockLayers = explosionBlockLayers;
    }

    #endregion
}

/// <summary>
/// 일반 설치형 사용 아이템 설정입니다.
/// </summary>
[System.Serializable]
public class DeployableItemConfig
{
    #region Serialized Fields

    [SerializeField] private DeployableItemKind _kind = DeployableItemKind.SprayGlue;
    [SerializeField] private float _forwardDistance = 1f;
    [SerializeField] private float _radius = 3f;
    [SerializeField] private float _lifetime = 10f;
    [SerializeField] private LayerMask _blockLayers;
    [SerializeField] private LayerMask _groundLayers;
    [SerializeField] private GameObject _castEffectPrefab;
    [SerializeField] private GameObject _groundEffectPrefab;

    #endregion

    #region Properties

    /// <summary>
    /// 설치형 아이템의 세부 종류를 반환합니다.
    /// </summary>
    public DeployableItemKind Kind => _kind;

    /// <summary>
    /// 설치 판정 거리 또는 전방 설치 거리를 반환합니다.
    /// </summary>
    public float ForwardDistance => Mathf.Max(_forwardDistance, 0.1f);

    /// <summary>
    /// 설치 효과 반경을 반환합니다.
    /// </summary>
    public float Radius => Mathf.Max(_radius, 0.1f);

    /// <summary>
    /// 설치물 유지 시간을 반환합니다.
    /// </summary>
    public float Lifetime => Mathf.Max(_lifetime, 0.1f);

    /// <summary>
    /// 설치 차단 레이어를 반환합니다.
    /// </summary>
    public LayerMask BlockLayers => _blockLayers.value != 0
        ? _blockLayers
        : LayerMask.GetMask("Wall", "LootBox", "MapObject");

    /// <summary>
    /// 지면 판정 레이어를 반환합니다.
    /// </summary>
    public LayerMask GroundLayers => _groundLayers.value != 0
        ? _groundLayers
        : LayerMask.GetMask("Ground");

    /// <summary>
    /// 설치 시전 이펙트 프리팹을 반환합니다.
    /// </summary>
    public GameObject CastEffectPrefab => _castEffectPrefab;

    /// <summary>
    /// 지면 설치 이펙트 프리팹을 반환합니다.
    /// </summary>
    public GameObject GroundEffectPrefab => _groundEffectPrefab;

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 설치형 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(
        DeployableItemKind kind,
        float forwardDistance,
        float radius,
        float lifetime,
        LayerMask blockLayers,
        LayerMask groundLayers,
        GameObject castEffectPrefab,
        GameObject groundEffectPrefab)
    {
        _kind = kind;
        _forwardDistance = forwardDistance;
        _radius = radius;
        _lifetime = lifetime;
        _blockLayers = blockLayers;
        _groundLayers = groundLayers;
        _castEffectPrefab = castEffectPrefab;
        _groundEffectPrefab = groundEffectPrefab;
    }

    #endregion
}

/// <summary>
/// 벽 부착형 보안 카메라 설정입니다.
/// </summary>
[System.Serializable]
public class SecurityCameraItemConfig
{
    #region Serialized Fields

    [SerializeField] private LayerMask _attachLayers;
    [SerializeField] private LayerMask _obstacleLayers;

    [Tooltip("Prefab displayed after the security camera is attached to a wall. Uses ItemData ModelPrefab when empty.")]
    [SerializeField] private GameObject _deployedPrefab;

    [Tooltip("Transform name used as the wall contact point. Its +Z should face outward from the wall/camera forward.")]
    [SerializeField] private string _attachPointName = "AttachPoint";

    [Tooltip("Transform name used as the vision origin. Uses the prefab root when missing.")]
    [SerializeField] private string _visionOriginName = "VisionPoint";

    [Tooltip("Wall attachment height measured from the player foot position.")]
    [Min(0.1f)]
    [SerializeField] private float _attachHeight = 2.05f;

    [Min(1f)]
    [SerializeField] private float _health = 40f;

    [Min(1f)]
    [SerializeField] private float _visionRange = 21f;

    [Range(15f, 120f)]
    [SerializeField] private float _visionAngle = 45f;

    [Min(0f)]
    [SerializeField] private float _attachOffset = 0.04f;

    [Min(0.1f)]
    [SerializeField] private float _blueprintScale = 1f;

    #endregion

    #region Properties

    /// <summary>
    /// 보안 카메라 부착 가능 레이어를 반환합니다.
    /// </summary>
    public LayerMask AttachLayers => _attachLayers.value != 0
        ? _attachLayers
        : LayerMask.GetMask("Wall", "MapObject");

    /// <summary>
    /// 보안 카메라 시야 차폐 레이어를 반환합니다.
    /// </summary>
    public LayerMask ObstacleLayers => _obstacleLayers.value != 0
        ? _obstacleLayers
        : LayerMask.GetMask("Wall", "LootBox", "MapObject");

    /// <summary>
    /// 설치 후 표시할 보안 카메라 프리팹을 반환합니다.
    /// </summary>
    public GameObject DeployedPrefab => _deployedPrefab;

    /// <summary>
    /// 벽 부착 기준 Transform 이름을 반환합니다.
    /// </summary>
    public string AttachPointName => string.IsNullOrWhiteSpace(_attachPointName)
        ? "AttachPoint"
        : _attachPointName;

    /// <summary>
    /// 시야 시작 Transform 이름을 반환합니다.
    /// </summary>
    public string VisionOriginName => string.IsNullOrWhiteSpace(_visionOriginName)
        ? "VisionPoint"
        : _visionOriginName;

    /// <summary>
    /// 플레이어 기준 카메라 부착 높이를 반환합니다.
    /// </summary>
    public float AttachHeight => Mathf.Max(_attachHeight, 0.1f);

    /// <summary>
    /// 보안 카메라 내구도를 반환합니다.
    /// </summary>
    public float Health => Mathf.Max(_health, 1f);

    /// <summary>
    /// 보안 카메라 시야 거리를 반환합니다.
    /// </summary>
    public float VisionRange => Mathf.Max(_visionRange, 1f);

    /// <summary>
    /// 보안 카메라 시야 각도를 반환합니다.
    /// </summary>
    public float VisionAngle => Mathf.Clamp(_visionAngle, 15f, 120f);

    /// <summary>
    /// 벽 표면에서 띄울 보정 거리를 반환합니다.
    /// </summary>
    public float AttachOffset => Mathf.Max(_attachOffset, 0f);

    /// <summary>
    /// 청사진 프리뷰 스케일을 반환합니다.
    /// </summary>
    public float BlueprintScale => Mathf.Max(_blueprintScale, 0.1f);

    #endregion

    #region Methods

    /// <summary>
    /// 부착 판정에 사용할 프리팹을 반환합니다.
    /// </summary>
    public GameObject GetAttachmentPrefab(GameObject fallbackPrefab)
    {
        return _deployedPrefab != null ? _deployedPrefab : fallbackPrefab;
    }

    /// <summary>
    /// 클라이언트 표시와 청사진에 사용할 프리팹을 반환합니다.
    /// </summary>
    public GameObject GetVisualPrefab(GameObject fallbackPrefab)
    {
        return _deployedPrefab != null ? _deployedPrefab : fallbackPrefab;
    }

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 보안 카메라 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(
        LayerMask attachLayers,
        LayerMask obstacleLayers,
        GameObject deployedPrefab,
        string attachPointName,
        string visionOriginName,
        float attachHeight,
        float health,
        float visionRange,
        float visionAngle,
        float attachOffset,
        float blueprintScale)
    {
        _attachLayers = attachLayers;
        _obstacleLayers = obstacleLayers;
        _deployedPrefab = deployedPrefab;
        _attachPointName = attachPointName;
        _visionOriginName = visionOriginName;
        _attachHeight = attachHeight;
        _health = health;
        _visionRange = visionRange;
        _visionAngle = visionAngle;
        _attachOffset = attachOffset;
        _blueprintScale = blueprintScale;
    }

    #endregion
}

/// <summary>
/// 사용 아이템이 적용할 상태이상 설정입니다.
/// </summary>
[System.Serializable]
public class StatusEffectConfig
{
    #region Serialized Fields

    [SerializeField] private StatusEffectType _effectType = StatusEffectType.None;

    [Tooltip("Duration in seconds.")]
    [FormerlySerializedAs("_antiGravityDuration")]
    [SerializeField] private float _duration = 2f;

    [Tooltip("Effect magnitude. For Slow, 0.3 means 30% movement speed reduction.")]
    [FormerlySerializedAs("_antiGravityHeight")]
    [SerializeField] private float _magnitude = 2f;

    [Tooltip("같은 대상에게 같은 상태이상을 다시 적용할 수 있기까지 필요한 시간입니다. Stun에서 0이면 Magnitude 값을 하위 호환값으로 사용합니다.")]
    [Min(0f)]
    [SerializeField] private float _reapplyCooldown;

    #endregion

    #region Properties

    /// <summary>
    /// 적용할 상태이상 타입을 반환합니다.
    /// </summary>
    public StatusEffectType EffectType => _effectType;

    /// <summary>
    /// 상태이상 지속 시간을 반환합니다.
    /// </summary>
    public float Duration => Mathf.Max(_duration, 0f);

    /// <summary>
    /// 상태이상 강도를 반환합니다.
    /// </summary>
    public float Magnitude => Mathf.Max(_magnitude, 0f);

    /// <summary>
    /// 같은 대상에게 같은 상태이상을 다시 적용할 수 있기까지 필요한 시간을 반환합니다.
    /// </summary>
    public float ReapplyCooldown
    {
        get
        {
            if (_effectType == StatusEffectType.Stun && _reapplyCooldown <= 0f)
            {
                return Mathf.Max(_magnitude, 0f);
            }

            return Mathf.Max(_reapplyCooldown, 0f);
        }
    }

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 상태이상 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(StatusEffectType effectType, float duration, float magnitude)
    {
        _effectType = effectType;
        _duration = duration;
        _magnitude = magnitude;
        _reapplyCooldown = 0f;
    }

    /// <summary>
    /// 다른 상태이상 설정의 직렬화 값을 복사합니다.
    /// </summary>
    /// <param name="source">복사할 원본 상태이상 설정입니다.</param>
    public void CopyFrom(StatusEffectConfig source)
    {
        if (source == null)
        {
            _effectType = StatusEffectType.None;
            _duration = 0f;
            _magnitude = 0f;
            _reapplyCooldown = 0f;
            return;
        }

        _effectType = source._effectType;
        _duration = source._duration;
        _magnitude = source._magnitude;
        _reapplyCooldown = source._reapplyCooldown;
    }

    #endregion
}
