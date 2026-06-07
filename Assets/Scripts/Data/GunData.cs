using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// 원거리 무기(총) 공통 데이터입니다.
/// 발사체 기반 총기군은 config 조합으로 표현합니다.
/// </summary>
[CreateAssetMenu(fileName = "New Gun", menuName = "Project VOID/Weapons/Gun")]
public class GunData : WeaponData
{
    #region Constants

    private const int CURRENT_GUN_CONFIG_VERSION = 1;

    #endregion

    #region Serialized Fields

    [Header("Ammo")]
    [SerializeField] private GunAmmoConfig _ammo = new();

    [Header("Projectile")]
    [SerializeField] private GunProjectileConfig _projectile = new();

    [Header("Ballistic")]
    [SerializeField] private GunBallisticConfig _ballistic = new();

    [Header("Fire Pattern")]
    [SerializeField] private GunFirePatternConfig _firePattern = new();

    [Header("FOV")]
    [SerializeField] private GunFovConfig _fov = new();

    [Header("Visual Effects")]
    [SerializeField] private GameObject _muzzleFlashPrefab;

    [Header("Recoil")]
    [SerializeField] private GunRecoilConfig _recoil = new();

    [Header("Audio")]
    [SerializeField] private GunAudioConfig _audio = new();

    [SerializeField, HideInInspector] private int _gunConfigVersion;
    [SerializeField, HideInInspector] private int _magazineSize = 30;
    [SerializeField, HideInInspector] private int _maxAmmo = 120;
    [SerializeField, HideInInspector] private float _reloadTime = 2f;
    [SerializeField, HideInInspector] private float _projectileSpeed = 20f;
    [SerializeField, HideInInspector] private GameObject _projectilePrefab;
    [SerializeField, HideInInspector] private LayerMask _hitLayers;
    [SerializeField, HideInInspector] private bool _useBallisticTrajectory;
    [SerializeField, HideInInspector] private float _ballisticLaunchHeight = 5f;
    [SerializeField, HideInInspector] private float _ballisticGravity = 18f;
    [FormerlySerializedAs("_ballisticMaxLifetime")]
    [SerializeField, HideInInspector] private float _ballisticImpactFuseDelay = 2f;
    [SerializeField, HideInInspector] private float _ballisticMinLaunchSpeedMultiplier = 0.15f;
    [SerializeField, HideInInspector] private float _ballisticChargeDuration = 0.75f;
    [SerializeField, HideInInspector] private float _explosionRadius;
    [SerializeField, HideInInspector] private float _impactIndicatorRadius;
    [SerializeField, HideInInspector] private int _trajectorySampleCount = 24;
    [SerializeField, HideInInspector] private LayerMask _ballisticCollisionLayers = ~0;
    [SerializeField, HideInInspector] private LayerMask _explosionBlockLayers;
    [SerializeField, HideInInspector] private int _projectilesPerShot = 1;
    [SerializeField, HideInInspector] private float _spreadAngle;
    [SerializeField, HideInInspector] private float _circularFOVRange = 10f;
    [SerializeField, HideInInspector] private float _aimFOVAngle = 60f;
    [SerializeField, HideInInspector] private float _aimFOVRange;
    [SerializeField, HideInInspector] private float _recoilKickBackDistance = 0.025f;
    [SerializeField, HideInInspector] private float _recoilPitchAngle = 4f;
    [SerializeField, HideInInspector] private float _recoilYawAngle = 0.5f;
    [SerializeField, HideInInspector] private float _recoilApplySpeed = 28f;
    [SerializeField, HideInInspector] private float _recoilReturnSpeed = 18f;
    [SerializeField, HideInInspector] private float _maxRecoilKickBackDistance = 0.06f;
    [SerializeField, HideInInspector] private float _maxRecoilPitchAngle = 12f;
    [SerializeField, HideInInspector] private float _maxRecoilYawAngle = 2f;
    [SerializeField, HideInInspector] private AudioCue _fireAudioCue;
    [SerializeField, HideInInspector] private AudioCue _reloadStartAudioCue;
    [SerializeField, HideInInspector] private AudioCue _reloadCompleteAudioCue;
    [SerializeField, HideInInspector] private AudioCue _emptyAmmoAudioCue;

    #endregion

    #region Properties

    /// <summary>
    /// 탄약 설정을 반환합니다.
    /// </summary>
    public GunAmmoConfig Ammo => _ammo;

    /// <summary>
    /// 발사체 설정을 반환합니다.
    /// </summary>
    public GunProjectileConfig Projectile => _projectile;

    /// <summary>
    /// 포물선 탄도 설정을 반환합니다.
    /// </summary>
    public GunBallisticConfig Ballistic => _ballistic;

    /// <summary>
    /// 발사 패턴 설정을 반환합니다.
    /// </summary>
    public GunFirePatternConfig FirePattern => _firePattern;

    /// <summary>
    /// 시야 설정을 반환합니다.
    /// </summary>
    public GunFovConfig Fov => _fov;

    /// <summary>
    /// 반동 설정을 반환합니다.
    /// </summary>
    public GunRecoilConfig Recoil => _recoil;

    /// <summary>
    /// 총기 사운드 설정을 반환합니다.
    /// </summary>
    public GunAudioConfig Audio => _audio;

    public int MagazineSize => Ammo.MagazineSize;
    public int MaxAmmo => Ammo.MaxAmmo;
    public float ReloadTime => Ammo.ReloadTime;
    public float ProjectileSpeed => Projectile.ProjectileSpeed;
    public GameObject ProjectilePrefab => Projectile.ProjectilePrefab;
    public LayerMask HitLayers => Projectile.HitLayers;
    public bool UseBallisticTrajectory => Ballistic.UseBallisticTrajectory;
    public float BallisticLaunchHeight => Ballistic.LaunchHeight;
    public float BallisticGravity => Ballistic.Gravity;
    public float BallisticImpactFuseDelay => Ballistic.ImpactFuseDelay;
    public float BallisticMinLaunchSpeedMultiplier => Ballistic.MinLaunchSpeedMultiplier;
    public float BallisticChargeDuration => Ballistic.ChargeDuration;
    public float ExplosionRadius => Ballistic.ExplosionRadius;
    public float ImpactIndicatorRadius => Ballistic.ImpactIndicatorRadius;
    public int TrajectorySampleCount => Ballistic.TrajectorySampleCount;
    public LayerMask BallisticCollisionLayers => Ballistic.CollisionLayers.value != 0 ? Ballistic.CollisionLayers : HitLayers;
    public LayerMask ExplosionBlockLayers => Ballistic.ExplosionBlockLayers;
    public GameObject MuzzleFlashPrefab => _muzzleFlashPrefab;
    public AudioCue FireAudioCue => Audio.FireAudioCue;
    public AudioCue ReloadStartAudioCue => Audio.ReloadStartAudioCue;
    public AudioCue ReloadCompleteAudioCue => Audio.ReloadCompleteAudioCue;
    public AudioCue EmptyAmmoAudioCue => Audio.EmptyAmmoAudioCue;
    public float CircularFOVRange => Fov.CircularRange;
    public float AimFOVAngle => Fov.AimAngle;
    public float AimFOVRange => Fov.AimRange > 0f ? Fov.AimRange : Range;
    public int ProjectilesPerShot => FirePattern.ProjectilesPerShot;
    public override float TotalDamage => Damage * ProjectilesPerShot;
    public override FireMode FireMode => FirePattern.FireMode;
    public float RecoilKickBackDistance => Recoil.KickBackDistance;
    public float RecoilPitchAngle => Recoil.PitchAngle;
    public float RecoilYawAngle => Recoil.YawAngle;
    public float RecoilApplySpeed => Recoil.ApplySpeed;
    public float RecoilReturnSpeed => Recoil.ReturnSpeed;
    public float MaxRecoilKickBackDistance => Recoil.MaxKickBackDistance;
    public float MaxRecoilPitchAngle => Recoil.MaxPitchAngle;
    public float MaxRecoilYawAngle => Recoil.MaxYawAngle;
    public float SpreadAngle => FirePattern.SpreadAngle;

    #endregion

    #region Unity Lifecycle

    protected override void OnEnable()
    {
        base.OnEnable();
        EnsureGunConfigMigrated();
    }

#if UNITY_EDITOR
    protected override void OnValidate()
    {
        base.OnValidate();
        if (EnsureGunConfigMigrated())
        {
            UnityEditor.EditorUtility.SetDirty(this);
        }
    }
#endif

    #endregion

    #region Migration

    private bool EnsureGunConfigMigrated()
    {
        if (_gunConfigVersion >= CURRENT_GUN_CONFIG_VERSION)
        {
            return false;
        }

        _ammo ??= new GunAmmoConfig();
        _projectile ??= new GunProjectileConfig();
        _ballistic ??= new GunBallisticConfig();
        _firePattern ??= new GunFirePatternConfig();
        _fov ??= new GunFovConfig();
        _recoil ??= new GunRecoilConfig();
        _audio ??= new GunAudioConfig();

        _ammo.CopyFromLegacy(_magazineSize, _maxAmmo, _reloadTime);
        _projectile.CopyFromLegacy(_projectileSpeed, _projectilePrefab, _hitLayers);
        _ballistic.CopyFromLegacy(
            _useBallisticTrajectory,
            _ballisticLaunchHeight,
            _ballisticGravity,
            _ballisticImpactFuseDelay,
            _ballisticMinLaunchSpeedMultiplier,
            _ballisticChargeDuration,
            _explosionRadius,
            _impactIndicatorRadius,
            _trajectorySampleCount,
            _ballisticCollisionLayers,
            _explosionBlockLayers);
        _firePattern.CopyFromLegacy(LegacyFireMode, _projectilesPerShot, _spreadAngle);
        _fov.CopyFromLegacy(_circularFOVRange, _aimFOVAngle, _aimFOVRange);
        _recoil.CopyFromLegacy(
            _recoilKickBackDistance,
            _recoilPitchAngle,
            _recoilYawAngle,
            _recoilApplySpeed,
            _recoilReturnSpeed,
            _maxRecoilKickBackDistance,
            _maxRecoilPitchAngle,
            _maxRecoilYawAngle);
        _audio.CopyFromLegacy(
            _fireAudioCue,
            _reloadStartAudioCue,
            _reloadCompleteAudioCue,
            _emptyAmmoAudioCue);
        _gunConfigVersion = CURRENT_GUN_CONFIG_VERSION;
        return true;
    }

    #endregion
}
