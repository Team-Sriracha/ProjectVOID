using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// 모든 무기가 공유하는 전투 수치 설정입니다.
/// </summary>
[System.Serializable]
public class WeaponCombatConfig
{
    #region Serialized Fields

    [SerializeField] private float _damage = 10f;
    [SerializeField] private float _range = 10f;
    [SerializeField] private float _attackDelay = 0.5f;

    #endregion

    #region Properties

    /// <summary>
    /// 1회 공격의 기본 데미지를 반환합니다.
    /// </summary>
    public float Damage => Mathf.Max(_damage, 0f);

    /// <summary>
    /// 공격 사거리를 반환합니다.
    /// </summary>
    public float Range => Mathf.Max(_range, 0f);

    /// <summary>
    /// 공격 후 다음 공격까지의 대기 시간을 반환합니다.
    /// </summary>
    public float AttackDelay => Mathf.Max(_attackDelay, 0.01f);

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 전투 수치 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(float damage, float range, float attackDelay)
    {
        _damage = damage;
        _range = range;
        _attackDelay = attackDelay;
    }

    #endregion
}

/// <summary>
/// 무기의 공통 표현 설정입니다.
/// </summary>
[System.Serializable]
public class WeaponPresentationConfig
{
    #region Serialized Fields

    [SerializeField] private Sprite _killLogIcon;
    [SerializeField] private AnimatorOverrideController _overrideController;
    [SerializeField] private AudioCue _equipAudioCue;

    #endregion

    #region Properties

    /// <summary>
    /// 킬로그에 표시할 아이콘을 반환합니다.
    /// </summary>
    public Sprite KillLogIcon => _killLogIcon;

    /// <summary>
    /// 장착 시 적용할 애니메이션 오버라이드 컨트롤러를 반환합니다.
    /// </summary>
    public AnimatorOverrideController OverrideController => _overrideController;

    /// <summary>
    /// 장착 시 재생할 사운드를 반환합니다.
    /// </summary>
    public AudioCue EquipAudioCue => _equipAudioCue;

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 표현 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(
        Sprite killLogIcon,
        AnimatorOverrideController overrideController,
        AudioCue equipAudioCue)
    {
        _killLogIcon = killLogIcon;
        _overrideController = overrideController;
        _equipAudioCue = equipAudioCue;
    }

    #endregion
}

/// <summary>
/// 총기의 탄약 설정입니다.
/// </summary>
[System.Serializable]
public class GunAmmoConfig
{
    #region Serialized Fields

    [SerializeField] private int _magazineSize = 30;
    [SerializeField] private int _maxAmmo = 120;
    [SerializeField] private float _reloadTime = 2f;

    #endregion

    #region Properties

    /// <summary>
    /// 탄창 크기를 반환합니다.
    /// </summary>
    public int MagazineSize => Mathf.Max(_magazineSize, 1);

    /// <summary>
    /// 최대 탄약 수를 반환합니다.
    /// </summary>
    public int MaxAmmo => Mathf.Max(_maxAmmo, 0);

    /// <summary>
    /// 재장전 시간을 반환합니다.
    /// </summary>
    public float ReloadTime => Mathf.Max(_reloadTime, 0.01f);

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 탄약 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(int magazineSize, int maxAmmo, float reloadTime)
    {
        _magazineSize = magazineSize;
        _maxAmmo = maxAmmo;
        _reloadTime = reloadTime;
    }

    #endregion
}

/// <summary>
/// 총기의 발사체 설정입니다.
/// </summary>
[System.Serializable]
public class GunProjectileConfig
{
    #region Serialized Fields

    [SerializeField] private float _projectileSpeed = 20f;
    [SerializeField] private GameObject _projectilePrefab;
    [SerializeField] private LayerMask _hitLayers;

    #endregion

    #region Properties

    /// <summary>
    /// 발사체 속도를 반환합니다.
    /// </summary>
    public float ProjectileSpeed => Mathf.Max(_projectileSpeed, 0.01f);

    /// <summary>
    /// 발사체 프리팹을 반환합니다.
    /// </summary>
    public GameObject ProjectilePrefab => _projectilePrefab;

    /// <summary>
    /// 피격 판정 레이어를 반환합니다.
    /// </summary>
    public LayerMask HitLayers => _hitLayers;

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 발사체 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(float projectileSpeed, GameObject projectilePrefab, LayerMask hitLayers)
    {
        _projectileSpeed = projectileSpeed;
        _projectilePrefab = projectilePrefab;
        _hitLayers = hitLayers;
    }

    #endregion
}

/// <summary>
/// 총기의 포물선 탄도 설정입니다.
/// </summary>
[System.Serializable]
public class GunBallisticConfig
{
    #region Serialized Fields

    [Tooltip("Use a ballistic arc instead of a straight projectile.")]
    [SerializeField] private bool _useBallisticTrajectory;

    [Tooltip("Maximum launch height used by ballistic aiming.")]
    [SerializeField] private float _launchHeight = 5f;

    [Tooltip("Gravity applied to ballistic projectiles.")]
    [SerializeField] private float _gravity = 18f;

    [Tooltip("Delay before explosion after impact. 0 explodes immediately on impact.")]
    [FormerlySerializedAs("_maxLifetime")]
    [SerializeField] private float _impactFuseDelay = 2f;

    [Tooltip("Minimum launch speed multiplier at the beginning of charge.")]
    [Range(0.05f, 1f)]
    [SerializeField] private float _minLaunchSpeedMultiplier = 0.15f;

    [Tooltip("Time required to charge to maximum range.")]
    [SerializeField] private float _chargeDuration = 0.75f;

    [Tooltip("Explosion radius. 0 means direct hit only.")]
    [SerializeField] private float _explosionRadius;

    [Tooltip("Impact indicator radius. Uses Explosion Radius when 0.")]
    [SerializeField] private float _impactIndicatorRadius;

    [Tooltip("Number of samples used by the ballistic aim trajectory.")]
    [Range(8, 64)]
    [SerializeField] private int _trajectorySampleCount = 24;

    [Tooltip("Layers used by ballistic collision detection.")]
    [SerializeField] private LayerMask _collisionLayers = ~0;

    [Tooltip("Layers that block explosion damage.")]
    [SerializeField] private LayerMask _explosionBlockLayers;

    #endregion

    #region Properties

    /// <summary>
    /// 포물선 탄도 사용 여부를 반환합니다.
    /// </summary>
    public bool UseBallisticTrajectory => _useBallisticTrajectory;

    /// <summary>
    /// 포물선 발사 높이를 반환합니다.
    /// </summary>
    public float LaunchHeight => Mathf.Max(_launchHeight, 0f);

    /// <summary>
    /// 포물선 중력값을 반환합니다.
    /// </summary>
    public float Gravity => Mathf.Max(_gravity, 0.01f);

    /// <summary>
    /// 충돌 후 폭발까지의 대기 시간을 반환합니다.
    /// </summary>
    public float ImpactFuseDelay => Mathf.Max(_impactFuseDelay, 0f);

    /// <summary>
    /// 차징 시작 시 최소 발사 속도 비율을 반환합니다.
    /// </summary>
    public float MinLaunchSpeedMultiplier => Mathf.Clamp(_minLaunchSpeedMultiplier, 0.05f, 1f);

    /// <summary>
    /// 최대 사거리까지 차징되는 시간을 반환합니다.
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
    /// 포물선 충돌 판정 레이어를 반환합니다.
    /// </summary>
    public LayerMask CollisionLayers => _collisionLayers;

    /// <summary>
    /// 폭발 차폐 레이어를 반환합니다.
    /// </summary>
    public LayerMask ExplosionBlockLayers => _explosionBlockLayers.value != 0
        ? _explosionBlockLayers
        : LayerMask.GetMask("Wall", "LootBox", "MapObject");

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 포물선 탄도 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(
        bool useBallisticTrajectory,
        float launchHeight,
        float gravity,
        float impactFuseDelay,
        float minLaunchSpeedMultiplier,
        float chargeDuration,
        float explosionRadius,
        float impactIndicatorRadius,
        int trajectorySampleCount,
        LayerMask collisionLayers,
        LayerMask explosionBlockLayers)
    {
        _useBallisticTrajectory = useBallisticTrajectory;
        _launchHeight = launchHeight;
        _gravity = gravity;
        _impactFuseDelay = impactFuseDelay;
        _minLaunchSpeedMultiplier = minLaunchSpeedMultiplier;
        _chargeDuration = chargeDuration;
        _explosionRadius = explosionRadius;
        _impactIndicatorRadius = impactIndicatorRadius;
        _trajectorySampleCount = trajectorySampleCount;
        _collisionLayers = collisionLayers;
        _explosionBlockLayers = explosionBlockLayers;
    }

    #endregion
}

/// <summary>
/// 총기의 발사 패턴 설정입니다.
/// </summary>
[System.Serializable]
public class GunFirePatternConfig
{
    #region Serialized Fields

    [Tooltip("SemiAuto fires once per click. FullAuto fires continuously while held.")]
    [SerializeField] private FireMode _fireMode = FireMode.SemiAuto;

    [Tooltip("Projectile count spawned per fire input.")]
    [Range(1, 20)]
    [SerializeField] private int _projectilesPerShot = 1;

    [Tooltip("Projectile spread angle in degrees.")]
    [Range(0f, 45f)]
    [SerializeField] private float _spreadAngle;

    [Tooltip("피격 대상에게 적용할 발사 패턴별 히트플래시/넉백 반응입니다.")]
    [SerializeField] private DamageReactionConfig _hitReaction = new();

    #endregion

    #region Properties

    /// <summary>
    /// 발사 모드를 반환합니다.
    /// </summary>
    public FireMode FireMode => _fireMode;

    /// <summary>
    /// 한 번의 발사 입력에 생성할 발사체 수를 반환합니다.
    /// </summary>
    public int ProjectilesPerShot => Mathf.Max(_projectilesPerShot, 1);

    /// <summary>
    /// 발사체 퍼짐 각도를 반환합니다.
    /// </summary>
    public float SpreadAngle => Mathf.Clamp(_spreadAngle, 0f, 45f);

    /// <summary>
    /// 발사 패턴별 피격 반응 설정을 반환합니다.
    /// </summary>
    public DamageReactionConfig HitReaction => _hitReaction ??= new DamageReactionConfig();

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 발사 패턴 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(FireMode fireMode, int projectilesPerShot, float spreadAngle)
    {
        _fireMode = fireMode;
        _projectilesPerShot = projectilesPerShot;
        _spreadAngle = spreadAngle;
        _hitReaction ??= new DamageReactionConfig();
    }

    #endregion
}

/// <summary>
/// 총기 시야 설정입니다.
/// </summary>
[System.Serializable]
public class GunFovConfig
{
    #region Serialized Fields

    [SerializeField] private float _circularRange = 10f;

    [Range(30f, 120f)]
    [SerializeField] private float _aimAngle = 60f;

    [SerializeField] private float _aimRange;

    #endregion

    #region Properties

    /// <summary>
    /// 비조준 원형 시야 범위를 반환합니다.
    /// </summary>
    public float CircularRange => Mathf.Max(_circularRange, 0f);

    /// <summary>
    /// 조준 시야 각도를 반환합니다.
    /// </summary>
    public float AimAngle => Mathf.Clamp(_aimAngle, 30f, 120f);

    /// <summary>
    /// 조준 시야 범위를 반환합니다.
    /// </summary>
    public float AimRange => Mathf.Max(_aimRange, 0f);

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 총기 시야 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(float circularRange, float aimAngle, float aimRange)
    {
        _circularRange = circularRange;
        _aimAngle = aimAngle;
        _aimRange = aimRange;
    }

    #endregion
}

/// <summary>
/// 총기 반동 설정입니다.
/// </summary>
[System.Serializable]
public class GunRecoilConfig
{
    #region Serialized Fields

    [Tooltip("Backward weapon offset applied on fire.")]
    [Min(0f)]
    [SerializeField] private float _kickBackDistance = 0.025f;

    [Tooltip("Upward pitch angle applied on fire.")]
    [Min(0f)]
    [SerializeField] private float _pitchAngle = 4f;

    [Tooltip("Maximum random yaw angle applied on fire.")]
    [Min(0f)]
    [SerializeField] private float _yawAngle = 0.5f;

    [Tooltip("Speed used when following the recoil target pose.")]
    [Min(1f)]
    [SerializeField] private float _applySpeed = 28f;

    [Tooltip("Speed used when returning recoil to the base pose.")]
    [Min(1f)]
    [SerializeField] private float _returnSpeed = 18f;

    [Tooltip("Maximum accumulated backward weapon offset.")]
    [Min(0f)]
    [SerializeField] private float _maxKickBackDistance = 0.06f;

    [Tooltip("Maximum accumulated pitch angle.")]
    [Min(0f)]
    [SerializeField] private float _maxPitchAngle = 12f;

    [Tooltip("Maximum accumulated yaw angle.")]
    [Min(0f)]
    [SerializeField] private float _maxYawAngle = 2f;

    #endregion

    #region Properties

    public float KickBackDistance => Mathf.Max(_kickBackDistance, 0f);
    public float PitchAngle => Mathf.Max(_pitchAngle, 0f);
    public float YawAngle => Mathf.Max(_yawAngle, 0f);
    public float ApplySpeed => Mathf.Max(_applySpeed, 1f);
    public float ReturnSpeed => Mathf.Max(_returnSpeed, 1f);
    public float MaxKickBackDistance => Mathf.Max(_maxKickBackDistance, 0f);
    public float MaxPitchAngle => Mathf.Max(_maxPitchAngle, 0f);
    public float MaxYawAngle => Mathf.Max(_maxYawAngle, 0f);

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 반동 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(
        float kickBackDistance,
        float pitchAngle,
        float yawAngle,
        float applySpeed,
        float returnSpeed,
        float maxKickBackDistance,
        float maxPitchAngle,
        float maxYawAngle)
    {
        _kickBackDistance = kickBackDistance;
        _pitchAngle = pitchAngle;
        _yawAngle = yawAngle;
        _applySpeed = applySpeed;
        _returnSpeed = returnSpeed;
        _maxKickBackDistance = maxKickBackDistance;
        _maxPitchAngle = maxPitchAngle;
        _maxYawAngle = maxYawAngle;
    }

    #endregion
}

/// <summary>
/// 총기 사운드 설정입니다.
/// </summary>
[System.Serializable]
public class GunAudioConfig
{
    #region Serialized Fields

    [SerializeField] private AudioCue _fireAudioCue;
    [SerializeField] private AudioCue _reloadStartAudioCue;
    [SerializeField] private AudioCue _reloadCompleteAudioCue;
    [SerializeField] private AudioCue _emptyAmmoAudioCue;

    #endregion

    #region Properties

    public AudioCue FireAudioCue => _fireAudioCue;
    public AudioCue ReloadStartAudioCue => _reloadStartAudioCue;
    public AudioCue ReloadCompleteAudioCue => _reloadCompleteAudioCue;
    public AudioCue EmptyAmmoAudioCue => _emptyAmmoAudioCue;

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 사운드 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(
        AudioCue fireAudioCue,
        AudioCue reloadStartAudioCue,
        AudioCue reloadCompleteAudioCue,
        AudioCue emptyAmmoAudioCue)
    {
        _fireAudioCue = fireAudioCue;
        _reloadStartAudioCue = reloadStartAudioCue;
        _reloadCompleteAudioCue = reloadCompleteAudioCue;
        _emptyAmmoAudioCue = emptyAmmoAudioCue;
    }

    #endregion
}

/// <summary>
/// 근접 무기의 판정 및 상태이상 설정입니다.
/// </summary>
[System.Serializable]
public class MeleeAttackConfig
{
    #region Serialized Fields

    [Range(30f, 180f)]
    [SerializeField] private float _attackAngle = 90f;

    [SerializeField] private LayerMask _hitLayers;

    #endregion

    #region Properties

    public float AttackAngle => Mathf.Clamp(_attackAngle, 30f, 180f);
    public LayerMask HitLayers => _hitLayers;

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 근접 판정 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(float attackAngle, LayerMask hitLayers)
    {
        _attackAngle = attackAngle;
        _hitLayers = hitLayers;
    }

    #endregion
}

/// <summary>
/// 근접 무기 시야 설정입니다.
/// </summary>
[System.Serializable]
public class MeleeFovConfig
{
    #region Serialized Fields

    [SerializeField] private float _circularRange = 8f;

    #endregion

    #region Properties

    public float CircularRange => Mathf.Max(_circularRange, 0f);

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 근접 시야 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(float circularRange)
    {
        _circularRange = circularRange;
    }

    #endregion
}

/// <summary>
/// 근접 무기 피드백 설정입니다.
/// </summary>
[System.Serializable]
public class MeleeFeedbackConfig
{
    #region Serialized Fields

    [SerializeField] private GameObject _swingEffectPrefab;
    [SerializeField] private GameObject _hitEffectPrefab;
    [SerializeField] private AudioCue _swingAudioCue;
    [SerializeField] private AudioCue _hitAudioCue;

    #endregion

    #region Properties

    public GameObject SwingEffectPrefab => _swingEffectPrefab;
    public GameObject HitEffectPrefab => _hitEffectPrefab;
    public AudioCue SwingAudioCue => _swingAudioCue;
    public AudioCue HitAudioCue => _hitAudioCue;

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 근접 피드백 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(
        GameObject swingEffectPrefab,
        GameObject hitEffectPrefab,
        AudioCue swingAudioCue,
        AudioCue hitAudioCue)
    {
        _swingEffectPrefab = swingEffectPrefab;
        _hitEffectPrefab = hitEffectPrefab;
        _swingAudioCue = swingAudioCue;
        _hitAudioCue = hitAudioCue;
    }

    #endregion
}

/// <summary>
/// 근접 일반공격 애니메이션이 덮어쓸 신체 범위를 정의합니다.
/// </summary>
public enum MeleeAttackAnimationBodyMode
{
    /// <summary>
    /// 팔과 상체만 공격 애니메이션으로 덮고 하체는 이동 애니메이션을 유지합니다.
    /// </summary>
    UpperBodyOnly = 0,

    /// <summary>
    /// 몸 전체를 공격 애니메이션으로 덮습니다.
    /// </summary>
    FullBody = 1
}

/// <summary>
/// 근접 연타의 개별 타격별 연출 설정입니다.
/// </summary>
[System.Serializable]
public class MeleeComboAttackConfig
{
    #region Serialized Fields

    [Tooltip("인스펙터에서 구분하기 위한 타격 이름입니다.")]
    [SerializeField] private string _attackName = "Attack 01";

    [Tooltip("이 타격 애니메이션 클립의 기준 길이(초)입니다.")]
    [Min(0.01f)]
    [SerializeField] private float _animationLength = 1f;

    [Tooltip("이 타격에만 추가로 적용할 애니메이션 재생 속도 배율입니다.")]
    [Min(0.01f)]
    [SerializeField] private float _animationSpeedMultiplier = 1f;

    [Tooltip("이 타격 애니메이션이 덮어쓸 신체 범위입니다. 전신 회전/내려찍기 모션은 FullBody로 설정합니다.")]
    [SerializeField] private MeleeAttackAnimationBodyMode _animationBodyMode = MeleeAttackAnimationBodyMode.UpperBodyOnly;

    [Tooltip("공격 애니메이션 시작 후 휘두르기 이펙트를 출력할 정규화 시간입니다. 0은 공격 시작, 1은 애니메이션 끝입니다.")]
    [Range(0f, 1f)]
    [SerializeField] private float _swingEffectStartNormalizedTime;

    [Tooltip("이 타격에서 무기 TrailRenderer 잔상을 사용할지 여부입니다.")]
    [SerializeField] private bool _trailEnabled = true;

    [Tooltip("공격 애니메이션 시작 후 TrailRenderer 방출을 시작할 정규화 시간입니다. 0은 공격 시작, 1은 애니메이션 끝입니다.")]
    [Range(0f, 1f)]
    [SerializeField] private float _trailStartNormalizedTime;

    [Tooltip("TrailRenderer 방출 지속 시간을 공격 애니메이션 재생 시간 기준 정규화 값으로 설정합니다.")]
    [Range(0.01f, 1f)]
    [SerializeField] private float _trailDurationNormalizedTime = 0.35f;

    [Tooltip("TrailRenderer 잔상이 사라지는 시간입니다.")]
    [Min(0.01f)]
    [SerializeField] private float _trailFadeTime = 0.12f;

    [Tooltip("런타임 기본 TrailRenderer 시작 폭입니다. 프리팹에 TrailRenderer가 있으면 해당 Renderer 설정을 우선 사용합니다.")]
    [Min(0.01f)]
    [SerializeField] private float _trailStartWidth = 0.25f;

    [Tooltip("런타임 기본 TrailRenderer 색상입니다.")]
    [SerializeField] private Color _trailColor = new(0.4f, 0.9f, 1f, 0.75f);

    [Tooltip("이 타격의 휘두르기 이펙트입니다. 비어 있으면 무기 공통 Swing Effect를 사용합니다.")]
    [SerializeField] private GameObject _swingEffectPrefab;

    [Tooltip("이 타격의 명중 이펙트입니다. 비어 있으면 무기 공통 Hit Effect를 사용합니다.")]
    [SerializeField] private GameObject _hitEffectPrefab;

    [Tooltip("이 타격의 휘두르기 사운드입니다. 비어 있으면 무기 공통 Swing Audio를 사용합니다.")]
    [SerializeField] private AudioCue _swingAudioCue;

    [Tooltip("이 타격의 명중 사운드입니다. 비어 있으면 무기 공통 Hit Audio를 사용합니다.")]
    [SerializeField] private AudioCue _hitAudioCue;

    [Tooltip("이 콤보 타격이 피격 대상에게 적용할 히트플래시/넉백 반응입니다.")]
    [SerializeField] private DamageReactionConfig _hitReaction = new();

    [Tooltip("이 콤보 타격에 적용할 상태이상입니다. Effect Type을 None으로 두면 상태이상을 적용하지 않습니다.")]
    [SerializeField] private StatusEffectConfig _statusEffect = new();

    [Tooltip("휘두르기 이펙트 자동 제거 시간입니다.")]
    [Min(0.05f)]
    [SerializeField] private float _swingEffectLifetime = 1f;

    [Tooltip("명중 이펙트 자동 제거 시간입니다.")]
    [Min(0.05f)]
    [SerializeField] private float _hitEffectLifetime = 1f;

    #endregion

    #region Constructors

    public MeleeComboAttackConfig()
    {
    }

    public MeleeComboAttackConfig(string attackName, float animationLength)
    {
        _attackName = attackName;
        _animationLength = Mathf.Max(animationLength, 0.01f);
    }

    #endregion

    #region Properties

    /// <summary>
    /// 인스펙터 구분용 타격 이름을 반환합니다.
    /// </summary>
    public string AttackName => _attackName;

    /// <summary>
    /// 이 타격 애니메이션 클립의 기준 길이를 반환합니다.
    /// </summary>
    public float AnimationLength => Mathf.Max(_animationLength, 0.01f);

    /// <summary>
    /// 이 타격에만 적용되는 애니메이션 재생 속도 배율을 반환합니다.
    /// </summary>
    public float AnimationSpeedMultiplier => Mathf.Max(_animationSpeedMultiplier, 0.01f);

    /// <summary>
    /// 이 타격 애니메이션의 신체 적용 범위를 반환합니다.
    /// </summary>
    public MeleeAttackAnimationBodyMode AnimationBodyMode => _animationBodyMode;

    /// <summary>
    /// 공격 애니메이션 시작 후 휘두르기 이펙트를 출력할 정규화 시간을 반환합니다.
    /// </summary>
    public float SwingEffectStartNormalizedTime => Mathf.Clamp01(_swingEffectStartNormalizedTime);

    /// <summary>
    /// 이 타격에서 TrailRenderer 잔상을 사용할지 반환합니다.
    /// </summary>
    public bool TrailEnabled => _trailEnabled;

    /// <summary>
    /// 공격 애니메이션 시작 후 TrailRenderer 방출을 시작할 정규화 시간을 반환합니다.
    /// </summary>
    public float TrailStartNormalizedTime => Mathf.Clamp01(_trailStartNormalizedTime);

    /// <summary>
    /// TrailRenderer 방출 지속 시간을 공격 애니메이션 재생 시간 기준 정규화 값으로 반환합니다.
    /// </summary>
    public float TrailDurationNormalizedTime => Mathf.Clamp(_trailDurationNormalizedTime, 0.01f, 1f);

    /// <summary>
    /// TrailRenderer 잔상이 사라지는 시간을 반환합니다.
    /// </summary>
    public float TrailFadeTime => Mathf.Max(_trailFadeTime, 0.01f);

    /// <summary>
    /// 런타임 기본 TrailRenderer 시작 폭을 반환합니다.
    /// </summary>
    public float TrailStartWidth => Mathf.Max(_trailStartWidth, 0.01f);

    /// <summary>
    /// 런타임 기본 TrailRenderer 색상을 반환합니다.
    /// </summary>
    public Color TrailColor => _trailColor;

    /// <summary>
    /// 이 타격 전용 휘두르기 이펙트를 반환합니다.
    /// </summary>
    public GameObject SwingEffectPrefab => _swingEffectPrefab;

    /// <summary>
    /// 이 타격 전용 명중 이펙트를 반환합니다.
    /// </summary>
    public GameObject HitEffectPrefab => _hitEffectPrefab;

    /// <summary>
    /// 이 타격 전용 휘두르기 사운드를 반환합니다.
    /// </summary>
    public AudioCue SwingAudioCue => _swingAudioCue;

    /// <summary>
    /// 이 타격 전용 명중 사운드를 반환합니다.
    /// </summary>
    public AudioCue HitAudioCue => _hitAudioCue;

    /// <summary>
    /// 이 콤보 타격의 피격 반응 설정을 반환합니다.
    /// </summary>
    public DamageReactionConfig HitReaction => _hitReaction ??= new DamageReactionConfig();

    /// <summary>
    /// 이 콤보 타격의 전용 상태이상 설정을 반환합니다.
    /// </summary>
    public StatusEffectConfig StatusEffect => _statusEffect ??= new StatusEffectConfig();

    /// <summary>
    /// 휘두르기 이펙트 자동 제거 시간을 반환합니다.
    /// </summary>
    public float SwingEffectLifetime => Mathf.Max(_swingEffectLifetime, 0.05f);

    /// <summary>
    /// 명중 이펙트 자동 제거 시간을 반환합니다.
    /// </summary>
    public float HitEffectLifetime => Mathf.Max(_hitEffectLifetime, 0.05f);

    #endregion

    #region Validation

    /// <summary>
    /// 타격별 설정의 안전한 기본값을 보정합니다.
    /// </summary>
    /// <param name="slotIndex">콤보 슬롯 인덱스입니다.</param>
    /// <param name="fallbackAnimationLength">애니메이션 길이가 비어 있을 때 사용할 기본 길이입니다.</param>
    public void Validate(int slotIndex, float fallbackAnimationLength)
    {
        if (string.IsNullOrWhiteSpace(_attackName))
        {
            _attackName = $"Attack {slotIndex + 1:00}";
        }

        if (_animationLength <= 0f)
        {
            _animationLength = Mathf.Max(fallbackAnimationLength, 0.01f);
        }

        if (_animationSpeedMultiplier <= 0f)
        {
            _animationSpeedMultiplier = 1f;
        }

        _animationBodyMode = _animationBodyMode == MeleeAttackAnimationBodyMode.FullBody
            ? MeleeAttackAnimationBodyMode.FullBody
            : MeleeAttackAnimationBodyMode.UpperBodyOnly;
        _statusEffect ??= new StatusEffectConfig();

        _swingEffectStartNormalizedTime = Mathf.Clamp01(_swingEffectStartNormalizedTime);
        _trailStartNormalizedTime = Mathf.Clamp01(_trailStartNormalizedTime);
        _trailDurationNormalizedTime = Mathf.Clamp(_trailDurationNormalizedTime, 0.01f, 1f);

        if (_trailFadeTime <= 0f)
        {
            _trailFadeTime = 0.12f;
        }

        if (_trailStartWidth <= 0f)
        {
            _trailStartWidth = 0.25f;
        }

        if (_swingEffectLifetime <= 0f)
        {
            _swingEffectLifetime = 1f;
        }

        if (_hitEffectLifetime <= 0f)
        {
            _hitEffectLifetime = 1f;
        }

        _hitReaction ??= new DamageReactionConfig();
    }

    /// <summary>
    /// 이전 무기 공통 상태이상을 이 콤보 타격 전용 상태이상으로 복사합니다.
    /// </summary>
    public void CopyStatusEffectFromLegacy(StatusEffectConfig statusEffect)
    {
        _statusEffect ??= new StatusEffectConfig();
        _statusEffect.CopyFrom(statusEffect);
    }

    #endregion
}

/// <summary>
/// 근접 무기 애니메이션 타이밍 설정입니다.
/// </summary>
[System.Serializable]
public class MeleeWeaponAnimationConfig
{
    #region Constants

    private const int DEFAULT_COMBO_ANIMATION_COUNT = 4;
    private const int MAX_COMBO_ANIMATION_COUNT = 4;
    private const float DEFAULT_COMBO_RESET_GRACE_TIME = 0.35f;

    #endregion

    #region Serialized Fields

    [Tooltip("입력 즉시가 아니라 애니메이션 이벤트 시점에 근접 피해를 적용할지 여부입니다.")]
    [SerializeField] private bool _useAnimationEvent;

    [Tooltip("근접 공격 애니메이션 클립의 기준 길이(초)입니다.")]
    [Min(0.01f)]
    [SerializeField] private float _attackAnimationLength = 1f;

    [Tooltip("연타 공격에 사용할 근접 공격 애니메이션 슬롯 수입니다. Combo Attacks 배열 길이보다 크게 설정해도 실제 배열 길이까지만 사용합니다.")]
    [Range(1, MAX_COMBO_ANIMATION_COUNT)]
    [SerializeField] private int _comboAnimationCount = DEFAULT_COMBO_ANIMATION_COUNT;

    [Tooltip("공격 쿨다운 종료 후 다음 공격이 콤보로 이어지는 추가 유예 시간입니다.")]
    [Min(0f)]
    [SerializeField] private float _comboResetGraceTime = DEFAULT_COMBO_RESET_GRACE_TIME;

    [Tooltip("1~4타 콤보별 애니메이션 속도와 이펙트 설정입니다.")]
    [SerializeField] private MeleeComboAttackConfig[] _comboAttacks = CreateDefaultComboAttacks();

    #endregion

    #region Properties

    /// <summary>
    /// 애니메이션 이벤트로 근접 피해를 적용할지 반환합니다.
    /// </summary>
    public bool UseAnimationEvent => _useAnimationEvent;

    /// <summary>
    /// 기본 근접 공격 애니메이션 길이를 반환합니다.
    /// </summary>
    public float AttackAnimationLength => Mathf.Max(_attackAnimationLength, 0.01f);

    /// <summary>
    /// 근접 연타에 사용할 공격 애니메이션 슬롯 수를 반환합니다.
    /// </summary>
    public int ComboAnimationCount => GetEffectiveComboAnimationCount();

    /// <summary>
    /// 공격 쿨다운 종료 후 콤보를 이어갈 수 있는 추가 유예 시간을 반환합니다.
    /// </summary>
    public float ComboResetGraceTime => Mathf.Max(_comboResetGraceTime, 0f);

    /// <summary>
    /// 타격별 콤보 설정 배열을 반환합니다.
    /// </summary>
    public MeleeComboAttackConfig[] ComboAttacks => _comboAttacks;

    #endregion

    #region Combo Attack Access

    /// <summary>
    /// 지정된 콤보 인덱스의 타격별 설정을 반환합니다.
    /// </summary>
    /// <param name="comboIndex">콤보 인덱스입니다.</param>
    public MeleeComboAttackConfig GetComboAttack(int comboIndex)
    {
        if (_comboAttacks == null || _comboAttacks.Length == 0)
        {
            return null;
        }

        if (comboIndex < 0 || comboIndex >= ComboAnimationCount)
        {
            return null;
        }

        return _comboAttacks[comboIndex];
    }

    /// <summary>
    /// 지정된 콤보 인덱스의 애니메이션 길이를 반환합니다.
    /// </summary>
    public float GetComboAnimationLength(int comboIndex)
    {
        return GetComboAttack(comboIndex)?.AnimationLength ?? AttackAnimationLength;
    }

    /// <summary>
    /// 지정된 콤보 인덱스의 애니메이션 속도 배율을 반환합니다.
    /// </summary>
    public float GetComboAnimationSpeedMultiplier(int comboIndex)
    {
        return GetComboAttack(comboIndex)?.AnimationSpeedMultiplier ?? 1f;
    }

    /// <summary>
    /// 지정된 콤보 인덱스의 애니메이션 신체 적용 범위를 반환합니다.
    /// </summary>
    public MeleeAttackAnimationBodyMode GetComboAnimationBodyMode(int comboIndex)
    {
        return GetComboAttack(comboIndex)?.AnimationBodyMode ?? MeleeAttackAnimationBodyMode.UpperBodyOnly;
    }

    /// <summary>
    /// 지정된 콤보 인덱스의 상태이상 설정을 반환합니다.
    /// </summary>
    public StatusEffectConfig GetComboStatusEffect(int comboIndex)
    {
        return GetComboAttack(comboIndex)?.StatusEffect;
    }

    /// <summary>
    /// 지정된 콤보 인덱스의 휘두르기 이펙트 출력 정규화 시간을 반환합니다.
    /// </summary>
    public float GetComboSwingEffectStartNormalizedTime(int comboIndex)
    {
        return GetComboAttack(comboIndex)?.SwingEffectStartNormalizedTime ?? 0f;
    }

    /// <summary>
    /// 지정된 콤보 인덱스의 TrailRenderer 사용 여부를 반환합니다.
    /// </summary>
    public bool IsComboTrailEnabled(int comboIndex)
    {
        return GetComboAttack(comboIndex)?.TrailEnabled ?? true;
    }

    /// <summary>
    /// 지정된 콤보 인덱스의 TrailRenderer 방출 시작 정규화 시간을 반환합니다.
    /// </summary>
    public float GetComboTrailStartNormalizedTime(int comboIndex)
    {
        return GetComboAttack(comboIndex)?.TrailStartNormalizedTime ?? 0f;
    }

    /// <summary>
    /// 지정된 콤보 인덱스의 TrailRenderer 방출 지속 정규화 시간을 반환합니다.
    /// </summary>
    public float GetComboTrailDurationNormalizedTime(int comboIndex)
    {
        return GetComboAttack(comboIndex)?.TrailDurationNormalizedTime ?? 0.35f;
    }

    /// <summary>
    /// 지정된 콤보 인덱스의 TrailRenderer fade 시간을 반환합니다.
    /// </summary>
    public float GetComboTrailFadeTime(int comboIndex)
    {
        return GetComboAttack(comboIndex)?.TrailFadeTime ?? 0.12f;
    }

    /// <summary>
    /// 지정된 콤보 인덱스의 런타임 TrailRenderer 시작 폭을 반환합니다.
    /// </summary>
    public float GetComboTrailStartWidth(int comboIndex)
    {
        return GetComboAttack(comboIndex)?.TrailStartWidth ?? 0.25f;
    }

    /// <summary>
    /// 지정된 콤보 인덱스의 런타임 TrailRenderer 색상을 반환합니다.
    /// </summary>
    public Color GetComboTrailColor(int comboIndex)
    {
        return GetComboAttack(comboIndex)?.TrailColor ?? new Color(0.4f, 0.9f, 1f, 0.75f);
    }

    /// <summary>
    /// 지정된 콤보 인덱스의 휘두르기 이펙트를 반환합니다.
    /// </summary>
    public GameObject GetComboSwingEffectPrefab(int comboIndex, GameObject fallback)
    {
        return GetComboAttack(comboIndex)?.SwingEffectPrefab != null
            ? GetComboAttack(comboIndex).SwingEffectPrefab
            : fallback;
    }

    /// <summary>
    /// 지정된 콤보 인덱스의 명중 이펙트를 반환합니다.
    /// </summary>
    public GameObject GetComboHitEffectPrefab(int comboIndex, GameObject fallback)
    {
        return GetComboAttack(comboIndex)?.HitEffectPrefab != null
            ? GetComboAttack(comboIndex).HitEffectPrefab
            : fallback;
    }

    /// <summary>
    /// 지정된 콤보 인덱스의 휘두르기 사운드를 반환합니다.
    /// </summary>
    public AudioCue GetComboSwingAudioCue(int comboIndex, AudioCue fallback)
    {
        return GetComboAttack(comboIndex)?.SwingAudioCue != null
            ? GetComboAttack(comboIndex).SwingAudioCue
            : fallback;
    }

    /// <summary>
    /// 지정된 콤보 인덱스의 명중 사운드를 반환합니다.
    /// </summary>
    public AudioCue GetComboHitAudioCue(int comboIndex, AudioCue fallback)
    {
        return GetComboAttack(comboIndex)?.HitAudioCue != null
            ? GetComboAttack(comboIndex).HitAudioCue
            : fallback;
    }

    /// <summary>
    /// 지정된 콤보 인덱스의 휘두르기 이펙트 제거 시간을 반환합니다.
    /// </summary>
    public float GetComboSwingEffectLifetime(int comboIndex)
    {
        return GetComboAttack(comboIndex)?.SwingEffectLifetime ?? 1f;
    }

    /// <summary>
    /// 지정된 콤보 인덱스의 명중 이펙트 제거 시간을 반환합니다.
    /// </summary>
    public float GetComboHitEffectLifetime(int comboIndex)
    {
        return GetComboAttack(comboIndex)?.HitEffectLifetime ?? 1f;
    }

    /// <summary>
    /// 콤보 타격 설정의 안전한 기본값을 보정합니다.
    /// </summary>
    public void ValidateComboAttacks()
    {
        if (_comboAttacks == null || _comboAttacks.Length == 0)
        {
            _comboAttacks = CreateDefaultComboAttacks(AttackAnimationLength);
        }

        _comboAnimationCount = GetEffectiveComboAnimationCount();

        for (int i = 0; i < _comboAttacks.Length; i++)
        {
            _comboAttacks[i] ??= new MeleeComboAttackConfig($"Attack {i + 1:00}", AttackAnimationLength);
            _comboAttacks[i].Validate(i, AttackAnimationLength);
        }
    }

    /// <summary>
    /// 이전 무기 공통 상태이상을 모든 콤보 타격으로 복사합니다.
    /// </summary>
    public void CopyStatusEffectFromLegacy(StatusEffectConfig statusEffect)
    {
        if (statusEffect == null)
        {
            return;
        }

        ValidateComboAttacks();
        for (int i = 0; i < _comboAttacks.Length; i++)
        {
            _comboAttacks[i].CopyStatusEffectFromLegacy(statusEffect);
        }
    }

    private int GetEffectiveComboAnimationCount()
    {
        int configuredCount = Mathf.Clamp(_comboAnimationCount, 1, MAX_COMBO_ANIMATION_COUNT);
        if (_comboAttacks == null || _comboAttacks.Length == 0)
        {
            return configuredCount;
        }

        int availableAttackCount = Mathf.Clamp(_comboAttacks.Length, 1, MAX_COMBO_ANIMATION_COUNT);
        return Mathf.Clamp(Mathf.Min(configuredCount, availableAttackCount), 1, MAX_COMBO_ANIMATION_COUNT);
    }

    private static MeleeComboAttackConfig[] CreateDefaultComboAttacks()
    {
        return CreateDefaultComboAttacks(1f);
    }

    private static MeleeComboAttackConfig[] CreateDefaultComboAttacks(float animationLength)
    {
        return new[]
        {
            new MeleeComboAttackConfig("Attack 01", animationLength),
            new MeleeComboAttackConfig("Attack 02", animationLength),
            new MeleeComboAttackConfig("Attack 03", animationLength),
            new MeleeComboAttackConfig("Attack 04", animationLength)
        };
    }

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 근접 애니메이션 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(bool useAnimationEvent, float attackAnimationLength)
    {
        _useAnimationEvent = useAnimationEvent;
        _attackAnimationLength = attackAnimationLength;
        _comboAttacks = CreateDefaultComboAttacks(AttackAnimationLength);
        ValidateComboAttacks();
    }

    #endregion
}

/// <summary>
/// 근접 무기의 스킬 슬롯 설정입니다.
/// </summary>
[System.Serializable]
public class MeleeSkillSlotConfig
{
    #region Serialized Fields

    [Tooltip("Unique skill used by this melee weapon. Leave empty for no skill.")]
    [SerializeField] private MeleeSkillData _skillData;

    #endregion

    #region Properties

    public MeleeSkillData SkillData => _skillData;
    public bool HasSkill => _skillData != null;

    #endregion

    #region Migration

    /// <summary>
    /// 이전 단일 클래스 필드에서 스킬 슬롯 설정을 복사합니다.
    /// </summary>
    public void CopyFromLegacy(MeleeSkillData skillData)
    {
        _skillData = skillData;
    }

    #endregion
}
