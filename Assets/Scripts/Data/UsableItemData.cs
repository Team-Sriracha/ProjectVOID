using UnityEngine;

/// <summary>
/// 사용 아이템 타입입니다.
/// </summary>
public enum UsableItemType
{
    None,
    Throwable,
    Deployable
}

/// <summary>
/// 설치형 사용 아이템의 세부 종류입니다.
/// </summary>
public enum DeployableItemKind
{
    SprayGlue,
    SecurityCamera
}

/// <summary>
/// 모든 사용 아이템 데이터가 공유하는 공통 설정입니다.
/// 구체적인 투척/설치/즉시 발동 설정은 타입별 하위 데이터가 담당합니다.
/// </summary>
public abstract class UsableItemData : ItemData
{
    #region Static Fields

    private static readonly StatusEffectConfig EMPTY_STATUS_EFFECT = new();

    #endregion

    #region Serialized Fields

    [Header("Basic Settings")]
    [SerializeField] private ItemTier _fixedTier = ItemTier.Normal;

    [Header("Animation")]
    [SerializeField] private UsableAnimationConfig _animation = new();

    [Header("Use VFX")]
    [Tooltip("VFX prefab played at the user position when this item is used.")]
    [SerializeField] private GameObject _useVfxPrefab;

    [Tooltip("Local offset applied to the use VFX relative to the user.")]
    [SerializeField] private Vector3 _useVfxLocalOffset;

    [Tooltip("Lifetime before the use VFX is automatically destroyed.")]
    [Min(0.1f)]
    [SerializeField] private float _useVfxLifetime = 2f;

    [Header("Audio")]
    [SerializeField] private AudioCue _useAudioCue;

    #endregion

    #region Properties

    /// <summary>
    /// 아이템 타입을 반환합니다.
    /// </summary>
    public override global::ItemType ItemType => global::ItemType.Usable;

    /// <summary>
    /// 사용 아이템 타입을 반환합니다.
    /// </summary>
    public abstract global::UsableItemType UsableItemType { get; }

    /// <summary>
    /// 투척형 아이템인지 반환합니다.
    /// </summary>
    public virtual bool IsThrowable => false;

    /// <summary>
    /// 설치형 아이템인지 반환합니다.
    /// </summary>
    public virtual bool IsDeployable => false;

    /// <summary>
    /// 보안 카메라 설치형 아이템인지 반환합니다.
    /// </summary>
    public virtual bool IsSecurityCameraDeployable => false;

    /// <summary>
    /// 조준 해제 없이 즉시 발동되는 사용 아이템인지 반환합니다.
    /// </summary>
    public virtual bool UsesImmediateActivation => false;

    /// <summary>
    /// 인벤토리에서 사용할 수 있는 아이템인지 반환합니다.
    /// </summary>
    public abstract bool SupportsUse { get; }

    /// <summary>
    /// 조준 입력을 놓는 시점에 사용되는 아이템인지 반환합니다.
    /// </summary>
    public virtual bool UsesReleaseAim => IsThrowable || (IsDeployable && !IsSecurityCameraDeployable);

    /// <summary>
    /// 고정 아이템 티어를 반환합니다.
    /// </summary>
    public ItemTier FixedTier => _fixedTier;

    /// <summary>
    /// 애니메이션 설정을 반환합니다.
    /// </summary>
    public UsableAnimationConfig Animation => _animation;

    /// <summary>
    /// 투척 설정을 반환합니다. 투척형 아이템이 아니면 null입니다.
    /// </summary>
    public virtual ThrowableItemConfig Throwable => null;

    /// <summary>
    /// 설치 설정을 반환합니다. 설치형 아이템이 아니면 null입니다.
    /// </summary>
    public virtual DeployableItemConfig Deployable => null;

    /// <summary>
    /// 보안 카메라 설정을 반환합니다. 보안 카메라 아이템이 아니면 null입니다.
    /// </summary>
    public virtual SecurityCameraItemConfig SecurityCamera => null;

    /// <summary>
    /// 상태이상 설정을 반환합니다.
    /// </summary>
    public virtual StatusEffectConfig StatusEffect => EMPTY_STATUS_EFFECT;

    /// <summary>
    /// 아이템 사용 애니메이션 오버라이드 컨트롤러를 반환합니다.
    /// </summary>
    public AnimatorOverrideController OverrideController => Animation.OverrideController;

    /// <summary>
    /// 원본 사용 애니메이션 클립의 기준 길이를 반환합니다.
    /// </summary>
    public float UseAnimationLength => Animation.UseAnimationLength;

    /// <summary>
    /// 실제 사용 애니메이션 재생 시간을 반환합니다.
    /// </summary>
    public float UseAnimationDuration => Animation.UseAnimationDuration;

    /// <summary>
    /// 사용 시 생성할 시각 효과 프리팹입니다.
    /// </summary>
    public GameObject UseVfxPrefab => _useVfxPrefab;

    /// <summary>
    /// 사용 시각 효과의 로컬 오프셋입니다.
    /// </summary>
    public Vector3 UseVfxLocalOffset => _useVfxLocalOffset;

    /// <summary>
    /// 사용 시각 효과 유지 시간입니다.
    /// </summary>
    public float UseVfxLifetime => Mathf.Max(_useVfxLifetime, 0.1f);

    /// <summary>
    /// 사용 시 재생할 사운드 큐입니다.
    /// </summary>
    public AudioCue UseAudioCue => _useAudioCue;

    /// <summary>
    /// 투척체 프리팹을 반환합니다.
    /// </summary>
    public GameObject ProjectilePrefab => Throwable != null ? Throwable.ProjectilePrefab : null;

    /// <summary>
    /// 기본 피해량을 반환합니다.
    /// </summary>
    public float Damage => Throwable != null ? Throwable.Damage : 0f;

    /// <summary>
    /// 최대 발사 속도를 반환합니다.
    /// </summary>
    public float LaunchSpeed => Throwable != null ? Throwable.LaunchSpeed : 0f;

    /// <summary>
    /// 포물선 발사 높이를 반환합니다.
    /// </summary>
    public float LaunchHeight => Throwable != null ? Throwable.LaunchHeight : 0f;

    /// <summary>
    /// 포물선 중력값을 반환합니다.
    /// </summary>
    public float Gravity => Throwable != null ? Throwable.Gravity : 0f;

    /// <summary>
    /// 충돌 후 폭발까지 대기 시간을 반환합니다.
    /// </summary>
    public float ImpactFuseDelay => Throwable != null ? Throwable.ImpactFuseDelay : 0f;

    /// <summary>
    /// 최대 사거리를 반환합니다.
    /// </summary>
    public float MaxRange => Throwable != null ? Throwable.MaxRange : 0f;

    /// <summary>
    /// 최소 차징 발사 속도 비율을 반환합니다.
    /// </summary>
    public float MinLaunchSpeedMultiplier => Throwable != null ? Throwable.MinLaunchSpeedMultiplier : 1f;

    /// <summary>
    /// 최대 차징 시간을 반환합니다.
    /// </summary>
    public float ChargeDuration => Throwable != null ? Throwable.ChargeDuration : 0.01f;

    /// <summary>
    /// 폭발 반경을 반환합니다.
    /// </summary>
    public float ExplosionRadius => Throwable != null ? Throwable.ExplosionRadius : 0f;

    /// <summary>
    /// 착탄 표시 반경을 반환합니다.
    /// </summary>
    public float ImpactIndicatorRadius => Throwable != null ? Throwable.ImpactIndicatorRadius : 0f;

    /// <summary>
    /// 조준 궤적 샘플 수를 반환합니다.
    /// </summary>
    public int TrajectorySampleCount => Throwable != null ? Throwable.TrajectorySampleCount : 8;

    /// <summary>
    /// 투척체 충돌 레이어를 반환합니다.
    /// </summary>
    public LayerMask CollisionLayers => Throwable != null ? Throwable.CollisionLayers : default;

    /// <summary>
    /// 피해 대상 레이어를 반환합니다.
    /// </summary>
    public LayerMask DamageLayers => Throwable != null ? Throwable.DamageLayers : default;

    /// <summary>
    /// 폭발 차폐 레이어를 반환합니다.
    /// </summary>
    public LayerMask ExplosionBlockLayers => Throwable != null ? Throwable.ExplosionBlockLayers : default;

    /// <summary>
    /// 설치형 아이템 세부 종류를 반환합니다.
    /// </summary>
    public virtual global::DeployableItemKind DeployableItemKind => global::DeployableItemKind.SprayGlue;

    /// <summary>
    /// 설치 판정 거리 또는 전방 설치 거리를 반환합니다.
    /// </summary>
    public float DeployableForwardDistance => Deployable != null ? Deployable.ForwardDistance : 0f;

    /// <summary>
    /// 설치 효과 반경을 반환합니다.
    /// </summary>
    public float DeployableRadius => Deployable != null ? Deployable.Radius : 0f;

    /// <summary>
    /// 설치물 유지 시간을 반환합니다.
    /// </summary>
    public float DeployableLifetime => Deployable != null ? Deployable.Lifetime : 0f;

    /// <summary>
    /// 설치 차단 레이어를 반환합니다.
    /// </summary>
    public LayerMask DeployableBlockLayers => Deployable != null ? Deployable.BlockLayers : default;

    /// <summary>
    /// 지면 판정 레이어를 반환합니다.
    /// </summary>
    public LayerMask DeployableGroundLayers => Deployable != null ? Deployable.GroundLayers : default;

    /// <summary>
    /// 설치 시전 이펙트 프리팹을 반환합니다.
    /// </summary>
    public GameObject CastEffectPrefab => Deployable != null ? Deployable.CastEffectPrefab : null;

    /// <summary>
    /// 지면 설치 이펙트 프리팹을 반환합니다.
    /// </summary>
    public GameObject GroundEffectPrefab => Deployable != null ? Deployable.GroundEffectPrefab : null;

    /// <summary>
    /// 보안 카메라 부착 가능 레이어를 반환합니다.
    /// </summary>
    public LayerMask SecurityCameraAttachLayers => SecurityCamera != null ? SecurityCamera.AttachLayers : default;

    /// <summary>
    /// 보안 카메라 시야 차폐 레이어를 반환합니다.
    /// </summary>
    public LayerMask SecurityCameraObstacleLayers => SecurityCamera != null ? SecurityCamera.ObstacleLayers : default;

    /// <summary>
    /// 설치 후 표시할 보안 카메라 프리팹을 반환합니다.
    /// </summary>
    public GameObject SecurityCameraDeployedPrefab => SecurityCamera != null ? SecurityCamera.DeployedPrefab : null;

    /// <summary>
    /// 보안 카메라 부착 판정에 사용할 프리팹을 반환합니다.
    /// </summary>
    public GameObject SecurityCameraAttachmentPrefab => SecurityCamera != null
        ? SecurityCamera.GetAttachmentPrefab(ModelPrefab)
        : ModelPrefab;

    /// <summary>
    /// 보안 카메라 클라이언트 표시용 프리팹을 반환합니다.
    /// </summary>
    public GameObject SecurityCameraVisualPrefab => SecurityCamera != null
        ? SecurityCamera.GetVisualPrefab(ModelPrefab)
        : ModelPrefab;

    /// <summary>
    /// 벽 부착 기준 Transform 이름을 반환합니다.
    /// </summary>
    public string SecurityCameraAttachPointName => SecurityCamera != null ? SecurityCamera.AttachPointName : "AttachPoint";

    /// <summary>
    /// 시야 시작 Transform 이름을 반환합니다.
    /// </summary>
    public string SecurityCameraVisionOriginName => SecurityCamera != null ? SecurityCamera.VisionOriginName : "VisionPoint";

    /// <summary>
    /// 플레이어 기준 카메라 부착 높이를 반환합니다.
    /// </summary>
    public float SecurityCameraAttachHeight => SecurityCamera != null ? SecurityCamera.AttachHeight : 0.1f;

    /// <summary>
    /// 보안 카메라 내구도를 반환합니다.
    /// </summary>
    public float SecurityCameraHealth => SecurityCamera != null ? SecurityCamera.Health : 1f;

    /// <summary>
    /// 보안 카메라 시야 거리를 반환합니다.
    /// </summary>
    public float SecurityCameraVisionRange => SecurityCamera != null ? SecurityCamera.VisionRange : 1f;

    /// <summary>
    /// 보안 카메라 시야 각도를 반환합니다.
    /// </summary>
    public float SecurityCameraVisionAngle => SecurityCamera != null ? SecurityCamera.VisionAngle : 15f;

    /// <summary>
    /// 벽 표면에서 띄울 보정 거리를 반환합니다.
    /// </summary>
    public float SecurityCameraAttachOffset => SecurityCamera != null ? SecurityCamera.AttachOffset : 0f;

    /// <summary>
    /// 청사진 프리뷰 스케일을 반환합니다.
    /// </summary>
    public float SecurityCameraBlueprintScale => SecurityCamera != null ? SecurityCamera.BlueprintScale : 1f;

    /// <summary>
    /// 적용할 상태이상 타입을 반환합니다.
    /// </summary>
    public StatusEffectType AppliedStatusEffect => StatusEffect.EffectType;

    /// <summary>
    /// 상태이상 지속 시간을 반환합니다.
    /// </summary>
    public float StatusEffectDuration => StatusEffect.Duration;

    /// <summary>
    /// 상태이상 강도를 반환합니다.
    /// </summary>
    public float StatusEffectMagnitude => StatusEffect.Magnitude;

    #endregion
}
