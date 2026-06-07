using System.Collections.Generic;
using FishNet;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 네트워크 동기화된 무기 시스템
/// </summary>
public class NetworkedWeapon : NetworkBehaviour
{
    #region Constants

    private const float EMPTY_AMMO_FEEDBACK_COOLDOWN = 0.25f;
    private const string FIRE_POINT_NAME = "FirePoint";
    private const float REFLECT_SEGMENT_EPSILON = 0.0001f;
    private const float SECURITY_CAMERA_HIT_COLLIDER_DOWN_EXTENSION = 0.9f;
    private const float MAGNETIC_GENERATOR_ORIGIN_HEIGHT = 0.8f;
    private const float MAGNETIC_GENERATOR_OCCLUSION_RAY_OFFSET = 0.05f;
    private const float MIN_MELEE_ANIMATION_TIMING = 0.01f;
    private const string RUNTIME_MELEE_TRAIL_NAME = "Runtime_MeleeTrail";
    private const string URP_PARTICLE_UNLIT_SHADER = "Universal Render Pipeline/Particles/Unlit";
    private const string SPRITES_DEFAULT_SHADER = "Sprites/Default";
    private const string UNLIT_COLOR_SHADER = "Unlit/Color";
    private const string LAYER_DEPLOYABLE_HITBOX = "DeployableHitbox";
    private const string LAYER_PLAYER = "Player";
    private const string LAYER_MOB = "Mob";
    private const string LAYER_ITEM = "Item";

    #endregion

    #region Serialized Fields

    [Header("무기 설정")]
    [SerializeField] private WeaponData _weaponData;

    [Header("무기 장착 위치")]
    [SerializeField] private Transform _weaponAttachPoint;

    [Header("스탯 참조")]
    [SerializeField] private PlayerStats _playerStats;

    [Header("발사체 생성 위치")]
    [Tooltip("플레이어 기준 발사체 생성 높이 (미터)")]
    [SerializeField] private float _projectileSpawnHeight = 1.23f;

    [Tooltip("플레이어 앞 발사체 생성 거리 (미터)")]
    [SerializeField] private float _projectileSpawnDistance = 1.5f;

    [Header("디버그")]
    [SerializeField] private bool _drawReflectAreaGizmo = true;
    [SerializeField] private Color _reflectAreaGizmoColor = new(0.1f, 0.85f, 1f, 0.35f);
    [SerializeField] private bool _enableEquipmentVisibilityDebug = false;

    #endregion

    #region Events

    /// <summary>
    /// 무기 변경 시 발생 (서버)
    /// </summary>
    public event System.Action<WeaponType> OnWeaponChanged;

    #endregion

    #region Private Fields

    private Transform _firePoint;
    private NetworkedItem _currentEquippedItem;
    private AimVisualizer _aimVisualizer;
    private PlayerAnimationController _animationController;
    private PlayerCardSystem _playerCardSystem;
    private PlayerItemEffectController _playerItemEffectController;
    private PlayerController _playerController;
    private PlayerCombat _ownerCombat;
    private StatusEffectController _statusEffectController;
    private WeaponRecoilOffset _weaponRecoilOffset;
    private SprayGlueZone _activeSprayGlueZone;
    private readonly List<SecurityCameraDeployable> _activeSecurityCameras = new();
    private static bool _isDeployableHitboxCollisionConfigured;
    private GameObject _activeDeployableGroundEffectInstance;
    private bool _isWeaponDisabledByUsable;
    private int _nextSecurityCameraSequence;

    // 타이머 (서버에서만 사용)
    private float _cooldownEndTime;
    private float _reloadEndTime;
    private int _pendingReloadAmmo;
    private float _nextEmptyAmmoFeedbackTime;
    private bool _wasSkillOnCooldown;
    private int _meleeComboIndex;
    private int _activeMeleeComboIndex;
    private float _lastMeleeAttackTime = -1f;
    private float _lastMeleeEffectiveAttackDelay;
    private TrailRenderer _runtimeMeleeTrailRenderer;
    private Transform _runtimeMeleeTrailTransform;
    private Coroutine _meleeTrailCoroutine;
    private int _meleeTrailPlaybackVersion;
    private static Material _sharedRuntimeMeleeTrailMaterial;

    #endregion

    #region SyncVars

    // 탄약 시스템 (GunData에만 적용)
    public readonly SyncVar<int> CurrentAmmo = new();
    public readonly SyncVar<int> TotalAmmo = new();
    public readonly SyncVar<bool> IsReloading = new();

    // 재장전 동기화 (클라이언트 UI용)
    public readonly SyncVar<uint> SyncReloadStartTick = new();
    public readonly SyncVar<float> SyncReloadDuration = new();

    // 일반 공격 쿨다운 동기화 (클라이언트 UI용)
    public readonly SyncVar<uint> SyncAttackCooldownStartTick = new();
    public readonly SyncVar<float> SyncAttackCooldownDuration = new();

    // 발사 애니메이션 동기화 (Counter 패턴)
    public readonly SyncVar<int> FireCounter = new();

    // 스킬 시스템 (MeleeWeaponData에만 적용)
    public readonly SyncVar<bool> IsUsingSkill = new();
    public readonly SyncVar<int> SkillCharges = new();
    public readonly SyncVar<uint> SyncSkillCooldownStartTick = new();
    public readonly SyncVar<float> SyncSkillCooldownDuration = new();

    // 일반 공격 중인지 여부 (피격 애니메이션 방지용)
    public readonly SyncVar<bool> IsAttacking = new();
    public readonly SyncVar<bool> InfiniteAmmo = new();

    #endregion

    #region Skill Fields

    // 현재 진행 중인 스킬 데이터
    private MeleeSkillData _activeSkillData;
    // 스킬 방향
    private Vector3 _skillDirection;
    private Vector3 _predictedSkillDirection;
    private Vector3 _skillStartPosition;
    private Vector3 _skillTargetPoint;
    private Vector3 _finalSkillStartPosition;
    private bool _isHoldSkillActive;
    private bool _isFinalSkillHitPending;
    private bool _finalSkillHitConsumed;
    private bool _hasPredictedSkillDirection;
    private bool _hasSkillTargetPoint;
    private bool _hasFinalSkillStartPosition;
    private bool _hasPredictedSkillMoveDistance;
    private bool _skillMovementStartConsumed;
    private bool _localSkillMovementStartQueued;
    private int _skillActivationCounter;
    private int _projectileReflectCounter;
    private int _reflectedProjectileHitCounter;
    private int _skillHitCounter;
    private float _skillDamageTotal;
    private float _reflectedProjectileDamageTotal;
    private float _holdSkillEndTime;
    private float _skillTargetDistance;
    private float _predictedSkillMoveDistance;
    private GameObject _activeSkillHoldVfxInstance;
    private AudioSource _activeSkillHoldAudioSource;

    #endregion

    #region Properties

    public WeaponData CurrentWeaponData => _weaponData;
    public Transform WeaponAttachPoint => _weaponAttachPoint;
    public ItemTier CurrentEquippedTier => _currentEquippedItem != null ? _currentEquippedItem.Tier.Value : ItemTier.Normal;
    private bool CooldownExpired => Time.time >= _cooldownEndTime;
    public bool IsInfiniteAmmoEnabled => InfiniteAmmo.Value;
    public bool IsWeaponDisabledByUsable => _isWeaponDisabledByUsable;
    public bool IsProjectileReflectionActive =>
        IsServerInitialized &&
        IsUsingSkill.Value &&
        ActiveReflectSkillData != null;
    public bool IsHoldSkillActive => _isHoldSkillActive;

    /// <summary>
    /// 서버에서 스킬 발동이 수락된 누적 횟수입니다.
    /// </summary>
    public int SkillActivationCounter => _skillActivationCounter;

    /// <summary>
    /// 서버에서 발사체 반사가 성공한 누적 횟수입니다.
    /// </summary>
    public int ProjectileReflectCounter => _projectileReflectCounter;

    /// <summary>
    /// 서버에서 반사한 발사체가 플레이어에게 유효 피해를 준 누적 횟수입니다.
    /// </summary>
    public int ReflectedProjectileHitCounter => _reflectedProjectileHitCounter;

    /// <summary>
    /// 서버에서 스킬 히트가 유효 대상에게 적중한 누적 횟수입니다.
    /// </summary>
    public int SkillHitCounter => _skillHitCounter;

    /// <summary>
    /// 서버에서 스킬 히트로 누적한 데미지입니다.
    /// </summary>
    public float SkillDamageTotal => _skillDamageTotal;

    /// <summary>
    /// 서버에서 반사 발사체로 누적한 유효 플레이어 피해입니다.
    /// </summary>
    public float ReflectedProjectileDamageTotal => _reflectedProjectileDamageTotal;

    /// <summary>
    /// 현재 근접무기 스킬의 남은 충전 횟수입니다.
    /// </summary>
    public int CurrentSkillCharges => SkillCharges.Value;

    /// <summary>
    /// 현재 근접무기 스킬의 최대 충전 횟수입니다.
    /// </summary>
    public int MaxSkillCharges => GetCurrentSkillMaxCharges();

    /// <summary>
    /// 현재 근접무기 스킬이 충전 횟수 제한을 사용하는지 여부입니다.
    /// </summary>
    public bool UsesSkillCharges => MaxSkillCharges > 0;

    private IProjectileReflectSkillData ActiveReflectSkillData =>
        _activeSkillData as IProjectileReflectSkillData;

    /// <summary>
    /// 로컬 Owner가 서버에 전송한 스킬 방향을 캐시합니다.
    /// </summary>
    /// <param name="direction">서버 스킬 요청에 사용한 방향입니다.</param>
    /// <param name="moveDistance">위치 지정형 스킬에서 예측 이동에 사용할 거리입니다. 음수이면 스킬 데이터 기본 거리를 사용합니다.</param>
    public void CacheLocalSkillPredictionDirection(Vector3 direction, float moveDistance = -1f)
    {
        if (!IsOwner)
        {
            return;
        }

        Vector3 flattenedDirection = FlattenDirection(direction);
        if (flattenedDirection.sqrMagnitude > REFLECT_SEGMENT_EPSILON)
        {
            _predictedSkillDirection = flattenedDirection;
            _hasPredictedSkillDirection = true;
        }

        if (moveDistance >= 0f)
        {
            _predictedSkillMoveDistance = moveDistance;
            _hasPredictedSkillMoveDistance = true;
        }

        if (!IsUsingSkill.Value)
        {
            _localSkillMovementStartQueued = false;
        }
    }

    /// <summary>
    /// 재장전 남은 시간 (UI용, 클라이언트 동기화)
    /// </summary>
    public float ReloadRemainingTime
    {
        get
        {
            if (!IsReloading.Value) return 0f;
            uint passed = TimeManager.Tick - SyncReloadStartTick.Value;
            float elapsed = passed * (float)TimeManager.TickDelta;
            return Mathf.Max(0f, SyncReloadDuration.Value - elapsed);
        }
    }

    /// <summary>
    /// 공격 쿨다운 남은 시간 (UI용)
    /// </summary>
    public float AttackCooldownRemainingTime
    {
        get
        {
            float syncedRemainingTime = GetRemainingDuration(
                SyncAttackCooldownStartTick.Value,
                SyncAttackCooldownDuration.Value);
            if (syncedRemainingTime > 0f)
            {
                return syncedRemainingTime;
            }

            return CooldownExpired ? 0f : Mathf.Max(0f, _cooldownEndTime - Time.time);
        }
    }

    /// <summary>
    /// 공격 쿨다운 전체 시간 (UI용)
    /// </summary>
    public float AttackCooldownDuration =>
        SyncAttackCooldownDuration.Value > 0f
            ? SyncAttackCooldownDuration.Value
            : EffectiveAttackDelay;

    /// <summary>
    /// 등급 배율이 적용된 최종 데미지 (반올림, UI 및 실제 데미지 계산용)
    /// </summary>
    public float CurrentTotalDamage
    {
        get
        {
            if (_weaponData == null) return 0f;

            float baseDamage = _weaponData.TotalDamage;

            // 장착된 아이템이 있으면 등급 배율 적용
            if (_currentEquippedItem != null)
            {
                var config = ItemTierConfig.Instance;
                if (config != null)
                {
                    float multiplier = config.GetSettings(_currentEquippedItem.Tier.Value).DamageMultiplier;
                    return Mathf.Round(baseDamage * multiplier);
                }
            }

            return baseDamage;
        }
    }

    private float GetEffectiveAttackSpeedMultiplier()
    {
        float cardMultiplier = _playerCardSystem?.GetAttackSpeedMultiplier() ?? 1f;

        if (_playerItemEffectController == null)
        {
            _playerItemEffectController = PlayerItemEffectController.GetOrAdd(gameObject);
        }

        float itemMultiplier = _playerItemEffectController != null
            ? _playerItemEffectController.GetAttackSpeedMultiplier(_weaponData)
            : 1f;

        float combinedBonus = Mathf.Max(cardMultiplier - 1f, 0f) + Mathf.Max(itemMultiplier - 1f, 0f);
        return Mathf.Max(1f + combinedBonus, 0.01f);
    }

    /// <summary>
    /// 최종 공격 속도 (초당 공격 횟수)
    /// </summary>
    public float GetAttackSpeed()
    {
        if (_weaponData == null || _weaponData.AttackDelay <= 0f) return 0f;

        float speedMultiplier = GetEffectiveAttackSpeedMultiplier();
        // 원래 딜레이: _weaponData.AttackDelay
        // 실제 딜레이: _weaponData.AttackDelay / speedMultiplier
        // 초당 공격 수: 1 / 실제 딜레이 = speedMultiplier / _weaponData.AttackDelay

        return speedMultiplier / _weaponData.AttackDelay;
    }

    /// <summary>
    /// 최종 데미지 (등급 + 카드 보너스 적용)
    /// UI 표시용
    /// </summary>
    public float GetFinalDamage()
    {
        float damage = CurrentTotalDamage;
        if (_playerCardSystem != null)
        {
            float atkBonus = _playerCardSystem.GetStatBonus(StatType.Attack);
            damage *= (1f + atkBonus);
        }
        return damage;
    }

    /// <summary>
    /// 실제 적용되는 재장전 시간 (기본 시간 / 카드 속도 보너스)
    /// UI 표시용
    /// </summary>
    public float EffectiveReloadTime
    {
        get
        {
            if (_weaponData is not GunData gunData) return 0f;

            float speedMultiplier = _playerCardSystem?.GetReloadSpeedMultiplier() ?? 1f;
            // 0으로 나누기 방지
            if (speedMultiplier <= 0f) return gunData.ReloadTime;

            return gunData.ReloadTime / speedMultiplier;
        }
    }

    /// <summary>
    /// 실제 적용되는 공격 딜레이 (기본 딜레이 / 카드 속도 보너스)
    /// UI 표시용
    /// </summary>
    public float EffectiveAttackDelay
    {
        get
        {
            if (_weaponData == null) return 0f;

            float speedMultiplier = GetEffectiveAttackSpeedMultiplier();
            if (speedMultiplier <= 0f) return _weaponData.AttackDelay;

            return _weaponData.AttackDelay / speedMultiplier;
        }
    }

    /// <summary>
    /// 현재 재장전 가능한 상태인지 반환합니다.
    /// </summary>
    public bool CanReload()
    {
        if (_isWeaponDisabledByUsable || AreWeaponActionsBlocked())
        {
            return false;
        }

        if (_weaponData is not GunData gunData)
        {
            return false;
        }

        if (IsReloading.Value)
        {
            return false;
        }

        if (CurrentAmmo.Value >= gunData.MagazineSize)
        {
            return false;
        }

        return TotalAmmo.Value > 0;
    }

    /// <summary>
    /// 현재 스킬 사용 가능한 상태인지 반환합니다.
    /// </summary>
    public bool CanUseSkill()
    {
        if (_isWeaponDisabledByUsable || AreWeaponActionsBlocked())
        {
            return false;
        }

        if (_weaponData is not MeleeWeaponData meleeData || !meleeData.HasSkill)
        {
            return false;
        }

        MeleeSkillData skillData = meleeData.SkillData;
        if (skillData == null || !HasUsableSkillCharge(skillData))
        {
            return false;
        }

        return SkillCooldownRemainingTime <= 0f && !IsUsingSkill.Value;
    }

    /// <summary>
    /// 서버 권위 기준으로 CSP 스킬 전진 시작 요청을 검증하고, 현재 활성 스킬의 이동 값을 반환합니다.
    /// </summary>
    /// <param name="requestedDirection">클라이언트가 Replicate 데이터로 보낸 예측 방향입니다.</param>
    /// <param name="authoritativeDirection">서버가 확정한 스킬 전진 방향입니다.</param>
    /// <param name="distance">서버 스킬 데이터 기준 전진 거리입니다.</param>
    /// <param name="duration">서버 스킬 데이터 기준 전진 지속 시간입니다.</param>
    /// <param name="rejectReason">요청이 거부된 이유입니다.</param>
    /// <returns>요청이 유효하면 true를 반환합니다.</returns>
    public bool TryConsumeAuthoritativeSkillMovementStart(
        Vector3 requestedDirection,
        out Vector3 authoritativeDirection,
        out float distance,
        out float duration,
        out string rejectReason)
    {
        authoritativeDirection = Vector3.zero;
        distance = 0f;
        duration = 0f;
        rejectReason = "None";

        if (!IsServerInitialized)
        {
            rejectReason = "NotServer";
            return false;
        }

        if (_skillMovementStartConsumed)
        {
            rejectReason = "AlreadyConsumed";
            return false;
        }

        if (_isWeaponDisabledByUsable || AreSkillAnimationEventsBlocked())
        {
            rejectReason = $"Blocked: WeaponDisabled={_isWeaponDisabledByUsable}, GamePlaying={GameStateGate.IsPlaying}";
            return false;
        }

        if (!IsUsingSkill.Value || _activeSkillData == null)
        {
            rejectReason = $"NoActiveSkill: IsUsingSkill={IsUsingSkill.Value}, ActiveSkillData={GetActiveSkillDebugName()}";
            return false;
        }

        if (_activeSkillData is not IMeleeMovementSkillData movementSkillData)
        {
            rejectReason = $"NotMovementSkill: ActiveSkillData={GetActiveSkillDebugName()}";
            return false;
        }

        if (movementSkillData.ForwardDistance < 0f || movementSkillData.MoveDuration <= 0f)
        {
            rejectReason = $"InvalidSkillMovementData: Distance={movementSkillData.ForwardDistance:F3}, Duration={movementSkillData.MoveDuration:F3}";
            return false;
        }

        authoritativeDirection = FlattenDirection(_skillDirection);
        if (authoritativeDirection.sqrMagnitude <= REFLECT_SEGMENT_EPSILON)
        {
            authoritativeDirection = FlattenDirection(requestedDirection);
        }

        if (authoritativeDirection.sqrMagnitude <= REFLECT_SEGMENT_EPSILON)
        {
            authoritativeDirection = FlattenDirection(transform.forward);
        }

        authoritativeDirection = authoritativeDirection.sqrMagnitude > REFLECT_SEGMENT_EPSILON
            ? authoritativeDirection.normalized
            : Vector3.forward;
        distance = ResolveAuthoritativeSkillMoveDistance(movementSkillData);
        duration = movementSkillData.MoveDuration;
        _skillMovementStartConsumed = true;

        return true;
    }

    private float ResolveAuthoritativeSkillMoveDistance(IMeleeMovementSkillData movementSkillData)
    {
        if (_hasSkillTargetPoint &&
            _activeSkillData is IPositionTargetedMeleeSkillData positionTargetedSkillData &&
            positionTargetedSkillData.UsePositionTargeting)
        {
            return Mathf.Max(_skillTargetDistance, 0f);
        }

        return Mathf.Max(movementSkillData.ForwardDistance, 0f);
    }

    #endregion

    #region Unity Lifecycle

    private void Update()
    {
        if (!IsClientInitialized || !IsOwner)
        {
            return;
        }

        UpdateSkillReadyFeedback();
    }

    private void OnDrawGizmos()
    {
        if (!Application.isPlaying || !IsUsingSkill.Value)
        {
            return;
        }

        DrawReflectAreaGizmo(requireActiveSkill: true);
    }

    private void OnDrawGizmosSelected()
    {
        DrawReflectAreaGizmo(requireActiveSkill: false);
    }

    #endregion

    #region Fishnet Lifecycle

    public override void OnStartNetwork()
    {
        base.OnStartNetwork();

        _aimVisualizer = GetComponent<AimVisualizer>();
        _animationController = GetComponent<PlayerAnimationController>();
        _playerCardSystem = GetComponent<PlayerCardSystem>();
        _playerItemEffectController = PlayerItemEffectController.GetOrAdd(gameObject);
        _playerController = GetComponent<PlayerController>();
        _ownerCombat = GetComponent<PlayerCombat>();
        _statusEffectController = GetComponent<StatusEffectController>();
        _weaponRecoilOffset = GetComponent<WeaponRecoilOffset>();
        if (_weaponRecoilOffset == null)
        {
            _weaponRecoilOffset = gameObject.AddComponent<WeaponRecoilOffset>();
        }

        if (_weaponData == null && _playerStats != null)
        {
            _weaponData = _playerStats.DefaultWeapon;
        }

        _firePoint = _weaponAttachPoint != null ? _weaponAttachPoint : transform;

        // OnChange 이벤트 구독
        FireCounter.OnChange += OnFireCounterChanged;
        IsReloading.OnChange += OnIsReloadingChanged;

        // PlayerCardSystem 연동 (서버)
        if (IsServerInitialized)
        {
            PlayerCardSystem cardSystem = GetComponent<PlayerCardSystem>();
            if (cardSystem != null)
            {
                OnWeaponChanged += cardSystem.HandleWeaponChange;
            }
        }

        if (IsServerInitialized && _weaponData is GunData gunData)
        {
            CurrentAmmo.Value = gunData.MagazineSize;
            TotalAmmo.Value = gunData.MaxAmmo;
            IsReloading.Value = false;
        }

        if (IsServerInitialized)
        {
            ApplySkillChargesForWeapon(_weaponData);
        }

        _wasSkillOnCooldown = SkillCooldownRemainingTime > 0f;

        ResetFirePoint();
        RefreshWeaponRecoilBinding();
        TimeManager.OnTick += OnTick;
    }

    public override void OnStopNetwork()
    {
        base.OnStopNetwork();
        ProjectileReflectionRegistry.Unregister(this);
        FireCounter.OnChange -= OnFireCounterChanged;
        IsReloading.OnChange -= OnIsReloadingChanged;
        if (TimeManager != null)
        {
            TimeManager.OnTick -= OnTick;
        }

        ClearActiveDeployableGroundEffect();
        StopActiveMeleeTrail(clearTrail: true);
        _weaponRecoilOffset?.ResetAndClear();
    }

    public override void OnStopServer()
    {
        ProjectileReflectionRegistry.Unregister(this);
        ClearActiveSprayGlueZone();
        ClearActiveSecurityCameras();
        base.OnStopServer();
    }

    private void OnTick()
    {
        // 서버만 재장전 타이머 처리
        if (!IsServerInitialized) return;

        if (!GameStateGate.CanUseWeaponActions())
        {
            ResetWeaponActionStateForGameplayStop();
            return;
        }

        if (IsReloading.Value && Time.time >= _reloadEndTime)
        {
            CompleteReload();
        }
    }

    #endregion

    #region Weapon Management

    /// <summary>
    /// 무기 데이터 변경 (서버 전용)
    /// 모델 관리는 NetworkedItem이 담당, 여기서는 데이터만 변경
    /// </summary>
    /// <param name="newWeaponData">새 무기 데이터 (null이면 무기 제거)</param>
    public void SetWeapon(WeaponData newWeaponData, int currentAmmo = -1, int totalAmmo = -1, int skillCharges = -1)
    {
        if (!IsServerInitialized)
        {
            Debug.LogWarning("[NetworkedWeapon] SetWeapon은 서버만 호출 가능");
            return;
        }

        // 다른 무기로 전환하거나 드랍 시 진행 중인 재장전을 즉시 종료 (근접 공격이 막히는 이슈 방지)
        ResetReloadState();
        ResetAttackCooldownState();
        ResetMeleeComboState();
        EndActiveSkill();
        if (_autoEndSkillCoroutine != null)
        {
            StopCoroutine(_autoEndSkillCoroutine);
            _autoEndSkillCoroutine = null;
        }

        // 무기 데이터 설정
        ApplyWeaponData(newWeaponData, playEquipAudio: false);
        ApplySkillChargesForWeapon(newWeaponData, skillCharges);

        // 탄약 초기화 (서버에서 직접 SyncVar 설정)
        if (newWeaponData is GunData gunData)
        {
            int appliedCurrent = currentAmmo >= 0 ? Mathf.Clamp(currentAmmo, 0, gunData.MagazineSize) : gunData.MagazineSize;
            int appliedTotal = totalAmmo >= 0 ? Mathf.Clamp(totalAmmo, 0, gunData.MaxAmmo) : gunData.MaxAmmo;

            CurrentAmmo.Value = appliedCurrent;
            TotalAmmo.Value = appliedTotal;

            if (InfiniteAmmo.Value)
            {
                CurrentAmmo.Value = gunData.MagazineSize;
                TotalAmmo.Value = gunData.MaxAmmo;
            }
        }
        else if (newWeaponData == null)
        {
            CurrentAmmo.Value = 0;
            TotalAmmo.Value = 0;
            OnWeaponDetached(); // 무기 제거 시 FirePoint 초기화
        }

        IsReloading.Value = false;
        IsAttacking.Value = false;
    }

    /// <summary>
    /// 무기 변경 시 재장전 상태와 타이머 초기화
    /// </summary>
    private void ResetReloadState()
    {
        IsReloading.Value = false;
        _reloadEndTime = 0f;
    }

    private void ResetAttackCooldownState()
    {
        _cooldownEndTime = 0f;
        SyncAttackCooldownStartTick.Value = 0u;
        SyncAttackCooldownDuration.Value = 0f;
    }

    private void ResetMeleeComboState()
    {
        _meleeComboIndex = 0;
        _activeMeleeComboIndex = 0;
        _lastMeleeAttackTime = -1f;
        _lastMeleeEffectiveAttackDelay = 0f;
    }

    /// <summary>
    /// PlayerInventory의 현재 무기 슬롯 상태를 무기 시스템에 적용합니다.
    /// </summary>
    public void ApplyWeaponFromInventory(WeaponData weaponData, int currentAmmo = -1, int totalAmmo = -1, bool playEquipAudio = false, int skillCharges = -1)
    {
        LogEquipmentDebug($"ApplyWeaponFromInventory 호출: Weapon={weaponData?.ItemName ?? "null"}, CurrentAmmo={currentAmmo}, TotalAmmo={totalAmmo}, PlayAudio={playEquipAudio}");

        if (IsServerInitialized)
        {
            SetWeapon(weaponData, currentAmmo, totalAmmo, skillCharges);
            return;
        }

        ApplyWeaponData(weaponData, playEquipAudio);
    }

    private void ApplyWeaponData(WeaponData weaponData, bool playEquipAudio)
    {
        StopActiveMeleeTrail(clearTrail: true);

        if (weaponData == null)
        {
            _weaponData = null;
            _wasSkillOnCooldown = false;

            // [Anim] 무기 해제 시 기본값 복구
            if (_animationController != null)
            {
                _animationController.SetWeaponAnimator(null);
                _animationController.ApplyWeaponAnimationSpeeds(null, 0f);
            }

            RefreshWeaponRecoilBinding();

            // Why: 클라이언트에서도 무기 해제 이벤트 발생 (MobileUIManager 등에서 구독)
            OnWeaponChanged?.Invoke(GetWeaponTypeFromData(null));
            LogEquipmentDebug("ApplyWeaponData 완료: 무기 해제");
            return;
        }

        _weaponData = weaponData;
        _wasSkillOnCooldown = false;

        // [Anim] 클라이언트에서도 오버라이드 적용 + 새 무기 데이터 기반 speed 사전 적용
        if (_animationController != null)
        {
            _animationController.SetWeaponAnimator(weaponData.OverrideController);
            _animationController.ApplyWeaponAnimationSpeeds(weaponData, EffectiveAttackDelay);
        }

        RefreshWeaponRecoilBinding();

        // Why: 클라이언트에서도 무기 변경 이벤트 발생 (MobileUIManager 등에서 구독)
        WeaponType newWeaponType = GetWeaponTypeFromData(weaponData);
        OnWeaponChanged?.Invoke(newWeaponType);
        if (playEquipAudio)
        {
            AudioManager.Instance?.PlayAttachedOneShot(weaponData.EquipAudioCue, transform, Vector3.up);
        }

        LogEquipmentDebug($"ApplyWeaponData 완료: Weapon={weaponData.ItemName}, WeaponType={newWeaponType}, PlayAudio={playEquipAudio}");
    }

    private void LogEquipmentDebug(string message)
    {
    }

    private static string FormatNetworkedItemDebug(NetworkedItem item)
    {
        if (item == null)
        {
            return "null";
        }

        return $"{item.name}(ObjectId={item.NetworkObject?.ObjectId ?? 0}, ItemID={item.ItemID.Value}, " +
               $"OwnerObjectId={item.OwnerObjectId.Value}, Dropped={item.IsDropped.Value})";
    }


    /// <summary>
    /// WeaponData로부터 무기 타입 결정
    /// </summary>
    private WeaponType GetWeaponTypeFromData(WeaponData data)
    {
        if (data == null) return WeaponType.Ranged; // 기본값
        return data is MeleeWeaponData ? WeaponType.Melee : WeaponType.Ranged;
    }

    #endregion

    #region Public Methods

    /// <summary>
    /// 무기 발사. 무기 타입에 따라 원거리/근거리 공격 실행
    /// </summary>
    public void Fire(
        Vector3 direction,
        float ballisticChargeNormalized = 1f,
        float ballisticLaunchHeightOverride = -1f)
    {
        bool isMeleeWeapon = _weaponData is MeleeWeaponData;
        if (_isWeaponDisabledByUsable || AreWeaponActionsBlocked())
        {
            if (isMeleeWeapon)
            {
                TraceMelee($"Fire 차단: WeaponDisabled={_isWeaponDisabledByUsable}, ActionsBlocked={AreWeaponActionsBlocked()}, GamePlaying={GameStateGate.IsPlaying}");
            }

            return;
        }

        if (!IsServerInitialized || !CooldownExpired || IsReloading.Value)
        {
            if (isMeleeWeapon)
            {
                TraceMelee($"Fire 차단: IsServer={IsServerInitialized}, CooldownExpired={CooldownExpired}, CooldownRemain={AttackCooldownRemainingTime:F3}, IsReloading={IsReloading.Value}");
            }

            return;
        }

        PlayerCombatStateTracker.GetOrAdd(gameObject)?.RecordAttackAction();

        if (_weaponData is GunData gunData)
        {
            if (InfiniteAmmo.Value)
            {
                CurrentAmmo.Value = gunData.MagazineSize;
                TotalAmmo.Value = gunData.MaxAmmo;
            }

            if (CurrentAmmo.Value <= 0)
            {
                TryPlayEmptyAmmoFeedback();
                return;
            }

            bool projectileSpawned = FireProjectile(gunData, direction, ballisticChargeNormalized, ballisticLaunchHeightOverride);
            if (!projectileSpawned) return;

            bool shouldPreserveAmmo = _playerCardSystem != null &&
                                      _playerCardSystem.ShouldPreserveAmmo(WeaponType.Ranged);

            if (InfiniteAmmo.Value)
            {
                CurrentAmmo.Value = gunData.MagazineSize;
                TotalAmmo.Value = gunData.MaxAmmo;
            }
            else if (!shouldPreserveAmmo)
            {
                CurrentAmmo.Value--;

                if (CurrentAmmo.Value == 0)
                {
                    Reload();
                }
            }
        }
        else if (_weaponData is MeleeWeaponData meleeData)
        {
            float effectiveAttackDelay = EffectiveAttackDelay;
            int meleeComboIndex = ResolveMeleeComboIndex(meleeData, effectiveAttackDelay);
            float comboAnimationLength = meleeData.GetComboAttackAnimationLength(meleeComboIndex);
            float comboAnimationSpeedMultiplier = meleeData.GetComboAttackAnimationSpeedMultiplier(meleeComboIndex);
            MeleeAttackAnimationBodyMode comboAnimationBodyMode =
                meleeData.GetComboAttackAnimationBodyMode(meleeComboIndex);

            TraceMelee($"Fire 근접 시작: Weapon={meleeData.ItemID}, UseAnimationEvent={meleeData.UseAnimationEvent}, Direction={FormatVector(direction)}, AttackDelay={effectiveAttackDelay:F3}, AnimationLength={comboAnimationLength:F3}, ComboIndex={meleeComboIndex}, ComboCount={meleeData.ComboAnimationCount}, ComboSpeedMultiplier={comboAnimationSpeedMultiplier:F3}, BodyMode={comboAnimationBodyMode}, Range={meleeData.Range:F2}, AttackAngle={meleeData.AttackAngle:F1}");

            // 공격 상태 설정 (히트 애니메이션 방지)
            IsAttacking.Value = true;
            StopCoroutine(nameof(ResetAttackingState));
            StartCoroutine(ResetAttackingState(effectiveAttackDelay));

            // 휘두르는 궤적과 소리는 판정 프레임이 아니라 공격 연출 타이밍에 맞춰 출력합니다.
            ScheduleMeleeSwingFeedback(
                meleeData,
                direction,
                meleeComboIndex,
                comboAnimationLength,
                effectiveAttackDelay,
                comboAnimationSpeedMultiplier);
            ScheduleMeleeTrailFeedback(
                meleeData,
                direction,
                meleeComboIndex,
                comboAnimationLength,
                effectiveAttackDelay,
                comboAnimationSpeedMultiplier);

            // 애니메이션 이벤트 사용 시, 여기서는 애니메이션만 재생 (ExecuteMeleeAttack 생략)
            if (meleeData.UseAnimationEvent)
            {
                if (_animationController != null)
                {
                    TraceMelee("근접 애니메이션 이벤트 방식: PlayMeleeAttack 호출");
                    _animationController.PlayMeleeAttack(
                        comboAnimationLength,
                        effectiveAttackDelay,
                        meleeComboIndex,
                        comboAnimationSpeedMultiplier,
                        comboAnimationBodyMode);
                }
                else
                {
                    TraceMelee("근접 애니메이션 이벤트 방식: PlayerAnimationController 없음");
                }

                if (ShouldUseServerOwnedMeleeHitFallback())
                {
                    // Owner 없는 서버 봇은 클라이언트 Owner 애니메이션 이벤트를 받을 수 없어 직접 판정합니다.
                    TraceMelee("근접 애니메이션 이벤트 방식: Owner 없는 서버 봇 직접 판정");
                    ExecuteMeleeAttack(meleeData, direction, spawnSwingFeedback: false);
                }

                // 일반 플레이어의 실제 공격은 Owner 클라이언트 애니메이션 이벤트의 ServerRpc_MeleeHit에서 수행
            }
            else
            {
                // 즉시 공격 (기존 방식)
                TraceMelee("근접 즉시 판정 방식: ExecuteMeleeAttack 호출");
                ExecuteMeleeAttack(meleeData, direction, spawnSwingFeedback: false);

                if (_animationController != null)
                {
                    TraceMelee("근접 즉시 판정 방식: PlayMeleeAttack 호출");
                    _animationController.PlayMeleeAttack(
                        comboAnimationLength,
                        effectiveAttackDelay,
                        meleeComboIndex,
                        comboAnimationSpeedMultiplier,
                        comboAnimationBodyMode);
                }
                else
                {
                    TraceMelee("근접 즉시 판정 방식: PlayerAnimationController 없음");
                }
            }
        }

        SetCooldown();

        if (isMeleeWeapon)
        {
            TraceMelee($"Fire 근접 종료: CooldownEnd={_cooldownEndTime:F3}, CooldownRemain={AttackCooldownRemainingTime:F3}, IsAttacking={IsAttacking.Value}");
        }
    }

    /// <summary>
    /// 재장전 시작 (GunData에만 적용)
    /// </summary>
    public void Reload()
    {
        if (_isWeaponDisabledByUsable || AreWeaponActionsBlocked()) return;

        // 서버만 재장전 처리
        if (!IsServerInitialized) return;

        if (_weaponData is not GunData gunData) return;

        if (InfiniteAmmo.Value)
        {
            CurrentAmmo.Value = gunData.MagazineSize;
            TotalAmmo.Value = gunData.MaxAmmo;
            return;
        }

        // 이미 재장전 중이거나 탄창이 가득 찬 경우 무시
        if (IsReloading.Value || CurrentAmmo.Value >= gunData.MagazineSize) return;

        // 여분 탄약이 없으면 재장전 불가
        if (TotalAmmo.Value <= 0) return;

        // 장전속도 보너스 적용 (높을수록 장전 시간 감소)
        float speedMultiplier = _playerCardSystem?.GetReloadSpeedMultiplier() ?? 1f;
        float finalReloadTime = gunData.ReloadTime / speedMultiplier;

        // Why: 리로드 시작 시 TotalAmmo 미리 감소 (취소 시에도 복구 안 됨)
        int ammoNeeded = gunData.MagazineSize - CurrentAmmo.Value;
        _pendingReloadAmmo = Mathf.Min(ammoNeeded, TotalAmmo.Value);
        TotalAmmo.Value -= _pendingReloadAmmo;
        TotalAmmo.Value = Mathf.Max(TotalAmmo.Value, 0);

        IsReloading.Value = true;
        SyncReloadStartTick.Value = TimeManager.Tick;
        SyncReloadDuration.Value = finalReloadTime;
        _reloadEndTime = Time.time + finalReloadTime;

        // Reload 애니메이션 재생 (Counter 패턴, ReloadTime 전달하여 속도 자동 조절)
        if (_animationController != null)
        {
            _animationController.PlayReload(finalReloadTime);
        }
    }

    public void SetInfiniteAmmo(bool enabled)
    {
        if (!IsServerInitialized)
        {
            return;
        }

        InfiniteAmmo.Value = enabled;

        if (enabled && _weaponData is GunData gunData)
        {
            CurrentAmmo.Value = gunData.MagazineSize;
            TotalAmmo.Value = gunData.MaxAmmo;
        }
    }

    private bool AreWeaponActionsBlocked()
    {
        if (!GameStateGate.CanUseWeaponActions())
        {
            return true;
        }

        if (IsUsingSkill.Value)
        {
            return true;
        }

        if (_playerController != null &&
            (_playerController.IsSkillMoving ||
             _playerController.IsControlledSkillMoving ||
             _playerController.IsDashActionLocked ||
             _playerController.IsHardCrowdControlActive))
        {
            return true;
        }

        return _statusEffectController != null && _statusEffectController.BlocksWeaponActions();
    }

    private bool AreSkillAnimationEventsBlocked()
    {
        if (!GameStateGate.CanUseWeaponActions())
        {
            return true;
        }

        if (_playerController != null && _playerController.IsHardCrowdControlActive)
        {
            return true;
        }

        return _statusEffectController != null && _statusEffectController.BlocksWeaponActions();
    }

    /// <summary>
    /// 사용 아이템을 손에 들고 있을 때 현재 무기 모델과 무기 기능을 비활성화합니다.
    /// </summary>
    public void SetWeaponDisabledByUsable(bool isDisabled)
    {
        if (_isWeaponDisabledByUsable == isDisabled)
        {
            return;
        }

        _isWeaponDisabledByUsable = isDisabled;
        if (isDisabled)
        {
            StopActiveMeleeTrail(clearTrail: true);
        }

        if (IsServerInitialized && isDisabled)
        {
            ResetWeaponActionStateForUsable();
        }

        RefreshEquippedWeaponVisibility();
        RefreshWeaponRecoilBinding();
    }

    private void ResetWeaponActionStateForUsable()
    {
        ResetReloadState();
        ResetMeleeComboState();
        IsAttacking.Value = false;
        EndActiveSkill();

        if (_autoEndSkillCoroutine != null)
        {
            StopCoroutine(_autoEndSkillCoroutine);
            _autoEndSkillCoroutine = null;
        }
    }

    private void ResetWeaponActionStateForGameplayStop()
    {
        if (!IsReloading.Value &&
            !IsAttacking.Value &&
            !IsUsingSkill.Value &&
            _autoEndSkillCoroutine == null)
        {
            return;
        }

        ResetWeaponActionStateForUsable();
    }

    /// <summary>
    /// 사용 아이템 실행 가능 여부를 반환합니다.
    /// </summary>
    /// <param name="usableData">검사할 사용 아이템 데이터입니다.</param>
    /// <returns>서버 권한에서 사용 아이템 로직을 실행할 수 있으면 true를 반환합니다.</returns>
    public bool CanUseUsableItem(UsableItemData usableData)
    {
        return IsServerInitialized && usableData != null && !AreWeaponActionsBlocked();
    }

    /// <summary>
    /// 선택한 사용 아이템을 타입별 데이터에 맞는 서버 로직으로 실행합니다.
    /// </summary>
    /// <param name="usableData">사용할 아이템 데이터입니다.</param>
    /// <param name="direction">사용 시점의 기준 방향입니다.</param>
    /// <param name="ballisticChargeNormalized">탄도형 사용 아이템의 차징 비율입니다.</param>
    /// <param name="ballisticLaunchHeightOverride">탄도형 사용 아이템의 발사 높이 덮어쓰기 값입니다.</param>
    /// <returns>사용에 성공하면 true를 반환합니다.</returns>
    public bool UseUsableItem(
        UsableItemData usableData,
        Vector3 direction,
        float ballisticChargeNormalized = 1f,
        float ballisticLaunchHeightOverride = -1f)
    {
        if (!CanUseUsableItem(usableData))
        {
            return false;
        }

        bool used = usableData switch
        {
            ThrowableUsableItemData throwableData => UseThrowableItem(
                throwableData,
                direction,
                ballisticChargeNormalized,
                ballisticLaunchHeightOverride),
            SecurityCameraUsableItemData securityCameraData => UseSecurityCameraItem(securityCameraData, direction),
            SprayGlueUsableItemData sprayGlueData => UseSprayGlueItem(sprayGlueData, direction),
            MagneticGeneratorUsableItemData magneticGeneratorData => UseMagneticGeneratorItem(magneticGeneratorData, direction),
            NeuralReactionBoosterItemData neuralReactionBoosterData => UseNeuralReactionBoosterItem(neuralReactionBoosterData, direction),
            _ => false
        };

        if (used)
        {
            PlayerCombatStateTracker.GetOrAdd(gameObject)?.RecordUsableAction();
        }

        return used;
    }

    /// <summary>
    /// 선택한 투척형 사용 아이템을 사용합니다.
    /// </summary>
    /// <param name="usableData">사용할 투척형 아이템 데이터입니다.</param>
    /// <param name="direction">사용 시점의 기준 방향입니다.</param>
    /// <param name="ballisticChargeNormalized">탄도형 사용 아이템의 차징 비율입니다.</param>
    /// <param name="ballisticLaunchHeightOverride">탄도형 사용 아이템의 발사 높이 덮어쓰기 값입니다.</param>
    /// <returns>투척체 생성에 성공하면 true를 반환합니다.</returns>
    public bool UseThrowableItem(
        ThrowableUsableItemData usableData,
        Vector3 direction,
        float ballisticChargeNormalized = 1f,
        float ballisticLaunchHeightOverride = -1f)
    {
        if (!CanUseUsableItem(usableData))
        {
            return false;
        }

        ThrowableItemConfig throwable = usableData.Throwable;
        StatusEffectConfig statusEffect = usableData.StatusEffect;
        float effectiveLaunchSpeed = GetChargedLaunchSpeed(
            throwable.LaunchSpeed,
            throwable.MinLaunchSpeedMultiplier,
            ballisticChargeNormalized);
        float effectiveLaunchHeight = ballisticLaunchHeightOverride >= 0f
            ? ballisticLaunchHeightOverride
            : BallisticTrajectoryUtility.GetLaunchHeightByDistance(throwable.LaunchHeight, ballisticChargeNormalized);

        bool spawned = SpawnBallisticProjectile(
            throwable.ProjectilePrefab,
            direction,
            effectiveLaunchSpeed,
            effectiveLaunchHeight,
            throwable.Gravity,
            GetThrowableDamage(throwable.Damage),
            throwable.MaxRange,
            ResolveBallisticCollisionMask(throwable.CollisionLayers.value),
            ResolveDamageableHitMask(throwable.DamageLayers.value),
            throwable.ExplosionRadius,
            throwable.ExplosionBlockLayers.value,
            statusEffect.EffectType,
            statusEffect.Duration,
            statusEffect.Magnitude,
            throwable.ImpactFuseDelay,
            0f,
            false);

        if (spawned)
        {
            RPC_PlayThrowableUseAudio(usableData.ItemID);
            RPC_SpawnUsableUseVfx(usableData.ItemID, GetAudioAnchor().position, direction);
        }

        return spawned;
    }

    /// <summary>
    /// 선택한 설치형 사용 아이템을 사용합니다.
    /// </summary>
    /// <param name="usableData">사용할 설치형 아이템 데이터입니다.</param>
    /// <param name="direction">사용 시점의 기준 방향입니다.</param>
    /// <returns>설치에 성공하면 true를 반환합니다.</returns>
    public bool UseDeployableItem(UsableItemData usableData, Vector3 direction)
    {
        return usableData switch
        {
            SecurityCameraUsableItemData securityCameraData => UseSecurityCameraItem(securityCameraData, direction),
            SprayGlueUsableItemData sprayGlueData => UseSprayGlueItem(sprayGlueData, direction),
            _ => false
        };
    }

    /// <summary>
    /// 스프레이 접착제 사용 아이템을 설치합니다.
    /// </summary>
    /// <param name="usableData">사용할 스프레이 접착제 데이터입니다.</param>
    /// <param name="direction">사용 시점의 기준 방향입니다.</param>
    /// <returns>설치에 성공하면 true를 반환합니다.</returns>
    public bool UseSprayGlueItem(SprayGlueUsableItemData usableData, Vector3 direction)
    {
        if (!CanUseUsableItem(usableData))
        {
            return false;
        }

        DeployableItemConfig deployable = usableData.Deployable;
        if (!DeployablePlacementUtility.TryResolvePlacement(
                transform,
                _aimVisualizer,
                direction,
                deployable.ForwardDistance,
                deployable.BlockLayers,
                deployable.GroundLayers,
                out Vector3 placementPosition,
                out _))
        {
            return false;
        }

        ClearActiveSprayGlueZone();

        GameObject zoneObject = new GameObject($"{usableData.ItemID}_Zone");
        zoneObject.transform.SetPositionAndRotation(placementPosition, Quaternion.identity);
        _activeSprayGlueZone = zoneObject.AddComponent<SprayGlueZone>();
        _activeSprayGlueZone.Initialize(
            this,
            Owner,
            GetComponent<PlayerCombat>(),
            deployable.Radius,
            deployable.Lifetime,
            usableData.StatusEffect.Magnitude);

        RPC_PlayDeployableUseAudio(usableData.ItemID);
        RPC_SpawnUsableUseVfx(usableData.ItemID, GetAudioAnchor().position, direction);
        RPC_SpawnDeployableCastEffect(usableData.ItemID, GetAudioAnchor().position, direction);
        RPC_SetDeployableGroundEffect(usableData.ItemID, placementPosition);
        return true;
    }

    /// <summary>
    /// 선택한 즉시 발동형 사용 아이템을 사용합니다.
    /// </summary>
    /// <param name="usableData">사용할 아이템 데이터입니다.</param>
    /// <param name="direction">사용 시점의 기준 방향입니다.</param>
    /// <returns>사용에 성공하면 true를 반환합니다.</returns>
    public bool UseImmediateItem(UsableItemData usableData, Vector3 direction)
    {
        return usableData switch
        {
            MagneticGeneratorUsableItemData magneticGeneratorData => UseMagneticGeneratorItem(magneticGeneratorData, direction),
            NeuralReactionBoosterItemData neuralReactionBoosterData => UseNeuralReactionBoosterItem(neuralReactionBoosterData, direction),
            _ => false
        };
    }

    /// <summary>
    /// 자력 발생기 사용 아이템을 실행합니다.
    /// </summary>
    /// <param name="usableData">사용할 자력 발생기 데이터입니다.</param>
    /// <param name="direction">사용 시점의 기준 방향입니다.</param>
    /// <returns>사용에 성공하면 true를 반환합니다.</returns>
    public bool UseMagneticGeneratorItem(MagneticGeneratorUsableItemData usableData, Vector3 direction)
    {
        if (!CanUseUsableItem(usableData) || !GameStateGate.CanProcessCombat())
        {
            return false;
        }

        Transform originTransform = transform;
        Vector3 origin = originTransform.position + Vector3.up * MAGNETIC_GENERATOR_ORIGIN_HEIGHT;
        Collider[] hits = Physics.OverlapSphere(origin, usableData.Radius, usableData.TargetLayers, QueryTriggerInteraction.Ignore);
        HashSet<IDamageable> affectedTargets = new();

        for (int i = 0; i < hits.Length; i++)
        {
            Collider hitCollider = hits[i];
            if (hitCollider == null || IsSelfTarget(originTransform, Owner?.FirstObject, hitCollider))
            {
                continue;
            }

            IDamageable damageable = hitCollider.GetComponentInParent<IDamageable>();
            if (damageable == null || !damageable.IsAlive || affectedTargets.Contains(damageable))
            {
                continue;
            }

            Vector3 targetPoint = hitCollider.ClosestPoint(origin);
            if (IsMagneticGeneratorOccluded(origin, targetPoint, usableData.BlockLayers))
            {
                continue;
            }

            affectedTargets.Add(damageable);
            ApplyMagneticGeneratorToTarget(hitCollider, originTransform, targetPoint, usableData);
        }

        // 대상이 없어도 사용 자체는 성공해야 사용 아이템 소비와 애니메이션 흐름이 일관됩니다.
        RPC_PlayUsableUseAudio(usableData.ItemID);
        RPC_SpawnUsableUseVfx(usableData.ItemID, GetAudioAnchor().position, direction);
        return true;
    }

    /// <summary>
    /// 신경반응 가속 약 사용 아이템을 실행합니다.
    /// </summary>
    /// <param name="usableData">사용할 신경반응 가속 약 데이터입니다.</param>
    /// <param name="direction">사용 시점의 기준 방향입니다.</param>
    /// <returns>버프 적용에 성공하면 true를 반환합니다.</returns>
    public bool UseNeuralReactionBoosterItem(NeuralReactionBoosterItemData usableData, Vector3 direction)
    {
        if (!CanUseUsableItem(usableData) || !GameStateGate.CanProcessCombat())
        {
            return false;
        }

        if (_playerItemEffectController == null)
        {
            _playerItemEffectController = PlayerItemEffectController.GetOrAdd(gameObject);
        }

        if (_playerItemEffectController == null)
        {
            return false;
        }

        _playerItemEffectController.ApplyMeleeAttackSpeedBuff(
            usableData.MeleeAttackSpeedPercentBonus,
            usableData.Duration);
        RPC_ApplyMeleeAttackSpeedBuff(
            usableData.MeleeAttackSpeedPercentBonus,
            usableData.Duration);
        RPC_PlayUsableUseAudio(usableData.ItemID);
        RPC_SpawnUsableUseVfx(usableData.ItemID, GetAudioAnchor().position, direction);
        return true;
    }

    /// <summary>
    /// 보안 카메라 사용 아이템을 설치합니다.
    /// </summary>
    /// <param name="usableData">사용할 보안 카메라 데이터입니다.</param>
    /// <param name="direction">사용 시점의 기준 방향입니다.</param>
    /// <returns>벽 부착 설치에 성공하면 true를 반환합니다.</returns>
    public bool UseSecurityCameraItem(SecurityCameraUsableItemData usableData, Vector3 direction)
    {
        if (!CanUseUsableItem(usableData))
        {
            return false;
        }

        DeployableItemConfig deployableConfig = usableData.Deployable;
        SecurityCameraItemConfig camera = usableData.SecurityCamera;
        if (!DeployablePlacementUtility.TryResolveWallAttachment(
                transform,
                _aimVisualizer,
                direction,
                deployableConfig.ForwardDistance,
                camera.AttachLayers,
                camera.AttachOffset,
                camera.AttachHeight,
                camera.GetAttachmentPrefab(usableData.ModelPrefab),
                camera.AttachPointName,
                out Vector3 attachmentPosition,
                out Quaternion attachmentRotation,
                out Vector3 attachmentForward))
        {
            return false;
        }

        DestroyActiveSecurityCamerasForReplacement();

        int ownerClientId = Owner?.ClientId ?? -1;
        int revealedTeamMask = VisionTeamUtility.GetTeamMaskForConnection(Owner);
        int cameraId = CreateSecurityCameraId(ownerClientId);
        GameObject cameraObject = new($"SecurityCamera_{cameraId}");
        ConfigureDeployableHitboxLayerCollisions();
        int hitboxLayer = ResolveDeployableHitboxLayer();
        if (hitboxLayer >= 0)
        {
            cameraObject.layer = hitboxLayer;
        }
        cameraObject.transform.SetPositionAndRotation(attachmentPosition, attachmentRotation);

        BoxCollider cameraCollider = cameraObject.AddComponent<BoxCollider>();
        cameraCollider.isTrigger = false;
        ConfigureSecurityCameraCollider(cameraCollider, camera.GetAttachmentPrefab(usableData.ModelPrefab));

        SecurityCameraDeployable deployable = cameraObject.AddComponent<SecurityCameraDeployable>();
        deployable.Initialize(
            this,
            Owner,
            GetComponent<PlayerCombat>(),
            cameraId,
            revealedTeamMask,
            camera.VisionRange,
            camera.VisionAngle,
            camera.ObstacleLayers,
            camera.Health,
            deployableConfig.Lifetime);
        _activeSecurityCameras.Add(deployable);

        RPC_PlayDeployableUseAudio(usableData.ItemID);
        RPC_SpawnUsableUseVfx(usableData.ItemID, GetAudioAnchor().position, direction);
        RPC_SpawnDeployableCastEffect(usableData.ItemID, GetAudioAnchor().position, direction);
        RPC_SpawnSecurityCamera(
            usableData.ItemID,
            cameraId,
            attachmentPosition,
            attachmentRotation,
            attachmentForward,
            ownerClientId,
            revealedTeamMask,
            camera.VisionRange,
            camera.VisionAngle,
            camera.ObstacleLayers.value);
        return true;
    }

    private void ApplyMagneticGeneratorToTarget(
        Collider hitCollider,
        Transform originTransform,
        Vector3 targetPoint,
        MagneticGeneratorUsableItemData usableData)
    {
        Vector3 knockbackDirection = targetPoint - originTransform.position;
        knockbackDirection.y = 0f;
        if (knockbackDirection.sqrMagnitude <= 0.0001f)
        {
            knockbackDirection = originTransform.forward;
        }

        PlayerController playerController = hitCollider.GetComponentInParent<PlayerController>();
        if (playerController != null)
        {
            playerController.ApplyExternalDisplacement(knockbackDirection, usableData.KnockbackDistance, usableData.BlockLayers);
            playerController.ApplyStunEffect(usableData.StunDuration);
            return;
        }

        MobAI mobAI = hitCollider.GetComponentInParent<MobAI>();
        if (mobAI != null)
        {
            mobAI.ApplyExternalDisplacement(knockbackDirection, usableData.KnockbackDistance, usableData.BlockLayers);
            mobAI.ApplyStunEffect(usableData.StunDuration);
        }
    }

    private static bool IsMagneticGeneratorOccluded(Vector3 origin, Vector3 targetPoint, LayerMask blockLayers)
    {
        if (blockLayers.value == 0)
        {
            return false;
        }

        Vector3 toTarget = targetPoint - origin;
        float distance = toTarget.magnitude;
        if (distance <= 0.01f)
        {
            return false;
        }

        Vector3 rayDirection = toTarget / distance;
        Vector3 rayOrigin = origin + rayDirection * MAGNETIC_GENERATOR_OCCLUSION_RAY_OFFSET;
        float rayDistance = Mathf.Max(distance - MAGNETIC_GENERATOR_OCCLUSION_RAY_OFFSET, 0.01f);
        return Physics.Raycast(rayOrigin, rayDirection, rayDistance, blockLayers, QueryTriggerInteraction.Ignore);
    }

    private static bool IsSelfTarget(Transform originTransform, NetworkObject ownerObject, Collider hitCollider)
    {
        Transform hitTransform = hitCollider.transform;
        if (hitTransform == originTransform || hitTransform.IsChildOf(originTransform))
        {
            return true;
        }

        return ownerObject != null &&
               (hitTransform == ownerObject.transform || hitTransform.IsChildOf(ownerObject.transform));
    }

    private static void ConfigureSecurityCameraCollider(BoxCollider cameraCollider, GameObject visualPrefab)
    {
        if (cameraCollider == null)
        {
            return;
        }

        if (DeployablePlacementUtility.TryGetPrefabLocalRenderBounds(visualPrefab, out Bounds localBounds))
        {
            Vector3 size = localBounds.size;
            Vector3 center = localBounds.center;
            size = new Vector3(
                Mathf.Max(size.x, 0.25f),
                Mathf.Max(size.y, 0.25f),
                Mathf.Max(size.z, 0.25f));
            ExtendSecurityCameraHitColliderDown(ref center, ref size);
            cameraCollider.center = center;
            cameraCollider.size = size;
            return;
        }

        cameraCollider.center = new Vector3(0f, 0f, 0.08f);
        cameraCollider.size = new Vector3(0.7f, 0.42f, 0.42f);
        Vector3 fallbackCenter = cameraCollider.center;
        Vector3 fallbackSize = cameraCollider.size;
        ExtendSecurityCameraHitColliderDown(ref fallbackCenter, ref fallbackSize);
        cameraCollider.center = fallbackCenter;
        cameraCollider.size = fallbackSize;
    }

    private static void ExtendSecurityCameraHitColliderDown(ref Vector3 center, ref Vector3 size)
    {
        float downExtension = Mathf.Max(SECURITY_CAMERA_HIT_COLLIDER_DOWN_EXTENSION, 0f);
        if (downExtension <= 0f)
        {
            return;
        }

        // 카메라는 벽 높은 곳에 설치되지만, 일반 총알 발사 높이에서도 맞출 수 있도록
        // 서버 피격 판정만 아래 방향으로 확장합니다. 시각 모델 위치는 변경하지 않습니다.
        center.y -= downExtension * 0.5f;
        size.y += downExtension;
    }

    #endregion

    #region Reload

    /// <summary>
    /// 재장전 완료
    /// </summary>
    private void CompleteReload()
    {
        if (_weaponData is not GunData gunData) return;

        // Why: TotalAmmo는 이미 Reload() 시작 시 감소됨, 여기서는 CurrentAmmo만 증가
        CurrentAmmo.Value += _pendingReloadAmmo;
        _pendingReloadAmmo = 0;
        IsReloading.Value = false;
    }

    #endregion

    #region Weapon Actions

    private bool FireProjectile(
        GunData gunData,
        Vector3 direction,
        float ballisticChargeNormalized,
        float ballisticLaunchHeightOverride)
    {
        if (!IsServerInitialized) return false;

        // 파이프라인 데이터 생성
        var pipelineData = new FirePipelineData
        {
            BaseDamage = CurrentTotalDamage,
            BaseProjectileCount = gunData.ProjectilesPerShot,
            BaseRange = gunData.Range,
            FinalDamage = CurrentTotalDamage,
            FinalProjectileCount = gunData.ProjectilesPerShot,
            FinalRange = gunData.Range,
            Owner = Owner,
            SpreadAngle = gunData.SpreadAngle,
            FireMode = gunData.FireMode, // 발사 모드 전달
            SourceWeaponType = WeaponType.Ranged,
            BurstCount = 1,
            BurstDelay = 0f,
            RicochetDamageMultiplier = 0.7f,
            RicochetSearchRadius = 12f
        };

        // 카드 시스템 파이프라인 처리
        var cardSystem = GetComponent<PlayerCardSystem>();
        if (cardSystem != null)
        {
            pipelineData = cardSystem.ProcessFire(pipelineData);
        }

        // Why: 카드가 발사체 수를 늘려도 기본 1발당 데미지는 유지해야 "총알 수 2배" 효과가 실제 화력 증가로 체감됩니다.
        // 기본 발사체 수(BaseProjectileCount)를 기준으로 1발당 데미지를 계산하면 샷건의 개별 탄환 데미지도 그대로 유지됩니다.
        int baseProjectileCount = Mathf.Max(1, pipelineData.BaseProjectileCount);
        float damagePerProjectile = pipelineData.FinalDamage / baseProjectileCount;

        // 첫 번째 사격 (즉시 실행)
        bool result = SpawnProjectiles(
            gunData,
            direction,
            pipelineData,
            damagePerProjectile,
            ballisticChargeNormalized,
            ballisticLaunchHeightOverride);

        // 점사 (Burst) 처리
        if (pipelineData.BurstCount > 1)
        {
            StartCoroutine(FireBurstRoutine(
                gunData,
                direction,
                pipelineData,
                damagePerProjectile,
                ballisticChargeNormalized,
                ballisticLaunchHeightOverride));
        }

        if (result)
        {
            FireCounter.Value++; // Counter 증가로 실제 발사 배치마다 애니메이션/사운드 재생
            RPC_SpawnMuzzleFlash();
        }

        return result;
    }

    private System.Collections.IEnumerator FireBurstRoutine(
        GunData gunData,
        Vector3 direction,
        FirePipelineData pipelineData,
        float damagePerProjectile,
        float ballisticChargeNormalized,
        float ballisticLaunchHeightOverride)
    {
        int remainingBursts = pipelineData.BurstCount - 1;

        while (remainingBursts > 0)
        {
            // 딜레이 대기
            yield return new WaitForSeconds(pipelineData.BurstDelay);

            if (!GameStateGate.CanUseWeaponActions())
            {
                yield break;
            }

            // 추가 사격
            if (SpawnProjectiles(
                    gunData,
                    direction,
                    pipelineData,
                    damagePerProjectile,
                    ballisticChargeNormalized,
                    ballisticLaunchHeightOverride))
            {
                FireCounter.Value++; // Burst 추가 발사도 별도 발사 이벤트로 처리
                RPC_SpawnMuzzleFlash();
            }

            remainingBursts--;
        }
    }

    private bool SpawnProjectiles(
        GunData gunData,
        Vector3 direction,
        FirePipelineData pipelineData,
        float damagePerProjectile,
        float ballisticChargeNormalized,
        float ballisticLaunchHeightOverride)
    {
        if (gunData.UseBallisticTrajectory)
        {
            float effectiveLaunchSpeed = GetChargedLaunchSpeed(
                gunData.ProjectileSpeed,
                gunData.BallisticMinLaunchSpeedMultiplier,
                ballisticChargeNormalized);
            float effectiveLaunchHeight = ballisticLaunchHeightOverride >= 0f
                ? ballisticLaunchHeightOverride
                : BallisticTrajectoryUtility.GetLaunchHeightByDistance(gunData.BallisticLaunchHeight, ballisticChargeNormalized);
            int ballisticProjectileCount = Mathf.Max(1, pipelineData.FinalProjectileCount);
            bool anyBallisticSpawned = false;
            bool useBallisticParallelFire = pipelineData.UseParallelFire;
            Vector3 rightAxis = Vector3.Cross(direction, Vector3.up).normalized;

            for (int i = 0; i < ballisticProjectileCount; i++)
            {
                Vector3 projectileDirection = useBallisticParallelFire
                    ? direction + rightAxis * ((i - (ballisticProjectileCount - 1) / 2f) * 0.08f)
                    : GetSpreadDirection(direction, pipelineData.SpreadAngle);

                if (SpawnBallisticProjectile(
                        gunData.ProjectilePrefab,
                        projectileDirection,
                        effectiveLaunchSpeed,
                        effectiveLaunchHeight,
                        gunData.BallisticGravity,
                        damagePerProjectile,
                        pipelineData.FinalRange,
                        ResolveBallisticCollisionMask(gunData.BallisticCollisionLayers.value),
                        ResolveDamageableHitMask(gunData.HitLayers.value),
                        gunData.ExplosionRadius,
                        gunData.ExplosionBlockLayers.value,
                        StatusEffectType.None,
                        0f,
                        0f,
                        gunData.BallisticImpactFuseDelay,
                        0f,
                        false,
                        null,
                        pipelineData.HasPierce,
                        pipelineData.HasRicochet,
                        pipelineData.RicochetDamageMultiplier,
                        pipelineData.RicochetSearchRadius,
                        ResolveGunFireReactionData(gunData)))
                {
                    anyBallisticSpawned = true;
                }
            }

            return anyBallisticSpawned;
        }

        Vector3 spawnPos = transform.position + Vector3.up * _projectileSpawnHeight + direction * _projectileSpawnDistance;
        int projectileCount = Mathf.Max(1, pipelineData.FinalProjectileCount);
        float spreadAngle = pipelineData.SpreadAngle;
        bool anySpawned = false;

        // 병렬 발사 (Parallel Fire) 여부 확인
        // 카드가 병렬 발사를 요청했고(UseParallelFire), 정밀 사격 무기(확산각 거의 없음)인 경우에만 적용
        bool useParallelFire = pipelineData.UseParallelFire; // FireMode determines this, ignore spread angle check
        Vector3 rightParams = Vector3.Cross(direction, Vector3.up).normalized;

        for (int i = 0; i < projectileCount; i++)
        {
            Vector3 finalSpawnPos = spawnPos;
            Vector3 projectileDirection = direction;

            if (useParallelFire)
            {
                // 중심을 기준으로 좌우로 배치
                // 간격은 0.4f 정도로 설정
                float spacing = 0.4f;
                float offset = (i - (projectileCount - 1) / 2f) * spacing;
                finalSpawnPos += rightParams * offset;
            }
            else
            {
                // 기존 확산 로직
                projectileDirection = GetSpreadDirection(direction, spreadAngle);
            }

            Quaternion spawnRot = Quaternion.LookRotation(projectileDirection);
            NetworkObject spawnedObject = null;

            if (TryGetPooledProjectileInstance(
                    gunData.ProjectilePrefab,
                    finalSpawnPos,
                    spawnRot,
                    out spawnedObject,
                    out _))
            {
                if (InitializeProjectileWithPipeline(
                        spawnedObject,
                        gunData,
                        projectileDirection,
                        pipelineData,
                        damagePerProjectile))
                {
                    // Spawn 직전 초기 상태를 채워 observer/초기 SyncVar race를 줄입니다.
                    InstanceFinder.ServerManager.Spawn(spawnedObject, Owner);
                }
                else
                {
                    ReturnUnspawnedProjectile(spawnedObject);
                    spawnedObject = null;
                }
            }

            if (spawnedObject != null)
            {
                anySpawned = true;
            }
        }

        return anySpawned;
    }

    private bool SpawnBallisticProjectile(
        GameObject projectilePrefab,
        Vector3 direction,
        float launchSpeed,
        float launchHeight,
        float gravity,
        float damage,
        float maxRange,
        int collisionLayers,
        int damageLayers,
        float explosionRadius,
        int explosionBlockLayers,
        StatusEffectType statusEffectType,
        float statusEffectDuration,
        float statusEffectMagnitude,
        float impactFuseDelay,
        float maxLifetime,
        bool useLifetimeWhileFlying,
        string sourceItemId = null,
        bool canPierce = false,
        bool canRicochet = false,
        float ricochetDamageMultiplier = 0.7f,
        float ricochetSearchRadius = 12f,
        DamageReactionData reactionData = default)
    {
        if (projectilePrefab == null)
        {
            return false;
        }

        Vector3 flatDirection = new Vector3(direction.x, 0f, direction.z);
        if (flatDirection.sqrMagnitude <= 0.0001f)
        {
            flatDirection = transform.forward;
        }

        Quaternion spawnRotation = Quaternion.LookRotation(flatDirection.normalized);
        Vector3 impactCheckOrigin = GetBallisticSpawnPosition(flatDirection.normalized, collisionLayers);

        if (TryGetImmediateBallisticImpact(projectilePrefab, impactCheckOrigin, flatDirection.normalized, collisionLayers, out RaycastHit immediateImpactHit))
        {
            if (!TryGetPooledProjectileInstance(
                    projectilePrefab,
                    immediateImpactHit.point,
                    spawnRotation,
                    out NetworkObject immediateImpactNetworkObject,
                    out Projectile immediateImpactProjectile))
            {
                return false;
            }

            immediateImpactProjectile.InitializeBallistic(
                flatDirection.normalized,
                launchSpeed,
                launchHeight,
                gravity,
                damage,
                Owner,
                maxRange,
                collisionLayers,
                damageLayers,
                explosionRadius,
                explosionBlockLayers,
                statusEffectType,
                statusEffectDuration,
                statusEffectMagnitude,
                impactFuseDelay,
                maxLifetime,
                useLifetimeWhileFlying,
                ShouldAllowOwnerlessDamage(),
                canPierce,
                canRicochet,
                ricochetDamageMultiplier,
                ricochetSearchRadius,
                projectilePrefab,
                reactionData,
                ResolveOwnerCombat());
            InstanceFinder.ServerManager.Spawn(immediateImpactNetworkObject, Owner);
            immediateImpactProjectile.ResolveImmediateImpact(
                immediateImpactHit.point,
                immediateImpactHit.normal,
                immediateImpactHit.collider);
            return true;
        }

        Vector3 spawnPosition = impactCheckOrigin;

        if (!TryGetPooledProjectileInstance(
                projectilePrefab,
                spawnPosition,
                spawnRotation,
                out NetworkObject spawnedObject,
                out Projectile projectile))
        {
            return false;
        }

        projectile.InitializeBallistic(
            flatDirection.normalized,
            launchSpeed,
            launchHeight,
            gravity,
            damage,
            Owner,
            maxRange,
            collisionLayers,
            damageLayers,
            explosionRadius,
            explosionBlockLayers,
            statusEffectType,
            statusEffectDuration,
            statusEffectMagnitude,
            impactFuseDelay,
            maxLifetime,
            useLifetimeWhileFlying,
            ShouldAllowOwnerlessDamage(),
            canPierce,
            canRicochet,
            ricochetDamageMultiplier,
            ricochetSearchRadius,
            projectilePrefab,
            reactionData,
            ResolveOwnerCombat());
        InstanceFinder.ServerManager.Spawn(spawnedObject, Owner);

        return true;
    }

    private Vector3 GetBallisticSpawnPosition(Vector3 direction, int collisionLayers)
    {
        Vector3 safeDirection = direction.sqrMagnitude > 0.0001f ? direction.normalized : transform.forward;
        Vector3 desiredSpawnPosition;

        if (_aimVisualizer != null)
        {
            desiredSpawnPosition = _aimVisualizer.GetBallisticOrigin();
        }
        else
        {
            desiredSpawnPosition = transform.position + Vector3.up * _projectileSpawnHeight;
        }

        Vector3 rayOrigin = transform.position + Vector3.up * _projectileSpawnHeight;
        Vector3 toDesired = desiredSpawnPosition - rayOrigin;
        float desiredDistance = toDesired.magnitude;

        if (desiredDistance <= 0.0001f)
        {
            return desiredSpawnPosition;
        }

        Vector3 rayDirection = toDesired / desiredDistance;
        if (Vector3.Dot(rayDirection, safeDirection) <= 0f)
        {
            rayDirection = safeDirection;
            desiredDistance = Mathf.Max(_projectileSpawnDistance, 0.1f);
        }

        if (Physics.Raycast(rayOrigin, rayDirection, out RaycastHit hit, desiredDistance, collisionLayers, QueryTriggerInteraction.Ignore))
        {
            float backOffDistance = Mathf.Max(hit.distance - 0.05f, 0f);
            return rayOrigin + rayDirection * backOffDistance;
        }

        return desiredSpawnPosition;
    }

    private bool TryGetImmediateBallisticImpact(GameObject projectilePrefab, Vector3 origin, Vector3 direction, int collisionLayers, out RaycastHit hit)
    {
        float collisionPadding = GetProjectileForwardPadding(projectilePrefab);
        float checkDistance = Mathf.Max(collisionPadding + 0.05f, 0.1f);
        return Physics.Raycast(origin, direction, out hit, checkDistance, collisionLayers, QueryTriggerInteraction.Ignore);
    }

    private float GetProjectileForwardPadding(GameObject projectilePrefab)
    {
        if (projectilePrefab == null)
        {
            return 0.1f;
        }

        Transform prefabTransform = projectilePrefab.transform;
        Vector3 localScale = prefabTransform.localScale;
        float maxScale = Mathf.Max(Mathf.Abs(localScale.x), Mathf.Abs(localScale.y), Mathf.Abs(localScale.z), 0.0001f);

        if (projectilePrefab.TryGetComponent(out SphereCollider sphereCollider))
        {
            return sphereCollider.radius * maxScale;
        }

        if (projectilePrefab.TryGetComponent(out CapsuleCollider capsuleCollider))
        {
            float radiusPadding = capsuleCollider.radius * maxScale;
            float halfHeightPadding = (capsuleCollider.height * 0.5f) * maxScale;
            return Mathf.Max(radiusPadding, halfHeightPadding);
        }

        if (projectilePrefab.TryGetComponent(out BoxCollider boxCollider))
        {
            return boxCollider.size.z * 0.5f * Mathf.Abs(localScale.z);
        }

        return 0.1f;
    }

    private Vector3 GetSpreadDirection(Vector3 baseDirection, float spreadAngle)
    {
        if (spreadAngle <= 0f) return baseDirection;

        float halfSpread = spreadAngle * 0.5f;
        float randomYaw = Random.Range(-halfSpread, halfSpread);
        // Pitch를 0으로 고정하여 수평으로만 퍼지도록 (Y 높이 유지)
        float randomPitch = 0f;

        Quaternion spreadRotation = Quaternion.Euler(randomPitch, randomYaw, 0f);
        Quaternion baseRotation = Quaternion.LookRotation(baseDirection);

        return (baseRotation * spreadRotation) * Vector3.forward;
    }

    private void ExecuteMeleeAttack(MeleeWeaponData meleeData, Vector3 direction, bool spawnSwingFeedback = true)
    {
        int comboIndex = GetActiveMeleeComboIndex(meleeData);
        TraceMelee($"ExecuteMeleeAttack 시작: Weapon={meleeData.ItemID}, Direction={FormatVector(direction)}, ComboIndex={comboIndex}");

        // 파이프라인 데이터 생성
        var pipelineData = new FirePipelineData
        {
            BaseDamage = CurrentTotalDamage,
            BaseProjectileCount = 1,
            BaseRange = meleeData.Range,
            FinalDamage = CurrentTotalDamage,
            FinalProjectileCount = 1,
            FinalRange = meleeData.Range,
            Owner = Owner,
            SourceWeaponType = WeaponType.Melee,
            RicochetDamageMultiplier = 0.7f,
            RicochetSearchRadius = 12f
        };

        // 카드 시스템 파이프라인 처리
        var cardSystem = GetComponent<PlayerCardSystem>();
        if (cardSystem != null)
        {
            pipelineData = cardSystem.ProcessFire(pipelineData);
        }

        // 근접 공격은 AimPoint에서 시작 (실제 공격 시작 위치)
        Vector3 attackPos = _aimVisualizer != null && _aimVisualizer.AimPoint != null
            ? _aimVisualizer.AimPoint.position
            : transform.position + Vector3.up * 1.5f;

        // 파이프라인 적용된 사거리 사용
        int hitMask = ResolveDamageableHitMask(meleeData.HitLayers.value);
        Collider[] hits = Physics.OverlapSphere(attackPos, pipelineData.FinalRange, hitMask);

        float halfAngle = meleeData.AttackAngle / 2f;
        int validCandidateCount = 0;
        int damagedCount = 0;
        DamageReactionData reactionData = ResolveMeleeComboReactionData(meleeData, comboIndex);
        StatusEffectConfig statusEffect = meleeData.GetComboAttackStatusEffect(comboIndex);

        TraceMelee($"근접 판정 범위: AttackPos={FormatVector(attackPos)}, Range={pipelineData.FinalRange:F2}, HitLayers={hitMask}, OverlapHits={hits.Length}, HalfAngle={halfAngle:F1}, Damage={pipelineData.FinalDamage:F1}");

        foreach (Collider hit in hits)
        {
            if (hit.transform == transform || hit.transform.IsChildOf(transform))
            {
                TraceMelee($"근접 판정 제외: SelfOrChild Target={hit.name}");
                continue;
            }

            Vector3 hitPoint = hit.ClosestPoint(attackPos);
            Vector3 toTarget = (hitPoint - attackPos).normalized;
            float angle = Vector3.Angle(direction, toTarget);

            if (angle <= halfAngle)
            {
                validCandidateCount++;
                IDamageable damageable = hit.GetComponent<IDamageable>();
                TraceMelee($"근접 후보: Target={hit.name}, Angle={angle:F1}, HitPoint={FormatVector(hitPoint)}, HasDamageable={damageable != null}, Alive={(damageable != null && damageable.IsAlive)}");

                if (damageable != null && damageable.IsAlive)
                {
                    // 파이프라인 적용된 데미지 사용
                    CombatDamageUtility.ApplyDamage(damageable, pipelineData.FinalDamage, Owner, ResolveOwnerCombat(), hitPoint, reactionData);
                    ApplyMeleeStatusEffect(hit, statusEffect);
                    RPC_SpawnMeleeHitEffect(hitPoint, -toTarget, comboIndex);
                    damagedCount++;
                }
            }
            else
            {
                TraceMelee($"근접 각도 제외: Target={hit.name}, Angle={angle:F1}, HalfAngle={halfAngle:F1}");
            }
        }

        TraceMelee($"ExecuteMeleeAttack 종료: Candidates={validCandidateCount}, Damaged={damagedCount}, SwingRpc={(spawnSwingFeedback ? "호출" : "생략")}");
        if (spawnSwingFeedback)
        {
            RPC_SpawnMeleeSwing(direction, comboIndex);
        }
    }

    private static DamageReactionData ResolveMeleeComboReactionData(MeleeWeaponData meleeData, int comboIndex)
    {
        return meleeData?.GetComboAttack(comboIndex)?.HitReaction?.ToReactionData() ?? DamageReactionData.Default;
    }

    private void ScheduleMeleeSwingFeedback(
        MeleeWeaponData meleeData,
        Vector3 direction,
        int comboIndex,
        float animationLength,
        float attackDuration,
        float animationSpeedMultiplier)
    {
        if (meleeData == null)
        {
            return;
        }

        float normalizedTime = meleeData.GetComboSwingEffectStartNormalizedTime(comboIndex);
        float delay = CalculateMeleeSwingFeedbackDelay(
            normalizedTime,
            animationLength,
            attackDuration,
            animationSpeedMultiplier);

        TraceMelee(
            $"근접 Swing 피드백 예약: ComboIndex={comboIndex}, NormalizedTime={normalizedTime:F2}, Delay={delay:F3}, " +
            $"AnimationLength={animationLength:F3}, AttackDuration={attackDuration:F3}, SpeedMultiplier={animationSpeedMultiplier:F3}");

        if (delay <= 0f)
        {
            RPC_SpawnMeleeSwing(direction, comboIndex);
            return;
        }

        StartCoroutine(SpawnMeleeSwingFeedbackAfterDelay(meleeData, direction, comboIndex, delay));
    }

    private static float CalculateMeleeSwingFeedbackDelay(
        float normalizedTime,
        float animationLength,
        float attackDuration,
        float animationSpeedMultiplier)
    {
        float clampedNormalizedTime = Mathf.Clamp01(normalizedTime);
        if (clampedNormalizedTime <= 0f)
        {
            return 0f;
        }

        float playbackDuration = CalculateMeleeAnimationPlaybackDuration(
            animationLength,
            attackDuration,
            animationSpeedMultiplier);

        return Mathf.Max(playbackDuration * clampedNormalizedTime, 0f);
    }

    private static float CalculateMeleeAnimationPlaybackDuration(
        float animationLength,
        float attackDuration,
        float animationSpeedMultiplier)
    {
        float safeAnimationLength = Mathf.Max(animationLength, MIN_MELEE_ANIMATION_TIMING);
        float safeAttackDuration = Mathf.Max(attackDuration, MIN_MELEE_ANIMATION_TIMING);
        float safeSpeedMultiplier = Mathf.Max(animationSpeedMultiplier, MIN_MELEE_ANIMATION_TIMING);
        float playbackSpeed = Mathf.Max(
            (safeAnimationLength / safeAttackDuration) * safeSpeedMultiplier,
            MIN_MELEE_ANIMATION_TIMING);

        return Mathf.Max(safeAnimationLength / playbackSpeed, MIN_MELEE_ANIMATION_TIMING);
    }

    private System.Collections.IEnumerator SpawnMeleeSwingFeedbackAfterDelay(
        MeleeWeaponData meleeData,
        Vector3 direction,
        int comboIndex,
        float delay)
    {
        yield return new WaitForSeconds(delay);

        if (!IsServerInitialized || _weaponData != meleeData)
        {
            TraceMelee(
                $"근접 Swing 피드백 지연 출력 취소: IsServer={IsServerInitialized}, WeaponChanged={_weaponData != meleeData}, ComboIndex={comboIndex}");
            yield break;
        }

        RPC_SpawnMeleeSwing(direction, comboIndex);
    }

    private void ScheduleMeleeTrailFeedback(
        MeleeWeaponData meleeData,
        Vector3 direction,
        int comboIndex,
        float animationLength,
        float attackDuration,
        float animationSpeedMultiplier)
    {
        if (meleeData == null || !meleeData.IsComboTrailEnabled(comboIndex))
        {
            return;
        }

        float playbackDuration = CalculateMeleeAnimationPlaybackDuration(
            animationLength,
            attackDuration,
            animationSpeedMultiplier);
        float normalizedStartTime = meleeData.GetComboTrailStartNormalizedTime(comboIndex);
        float delay = Mathf.Max(playbackDuration * normalizedStartTime, 0f);
        float trailDuration = Mathf.Max(
            playbackDuration * meleeData.GetComboTrailDurationNormalizedTime(comboIndex),
            MIN_MELEE_ANIMATION_TIMING);

        TraceMelee(
            $"근접 Trail 피드백 예약: ComboIndex={comboIndex}, StartNormalized={normalizedStartTime:F2}, " +
            $"Delay={delay:F3}, Duration={trailDuration:F3}, PlaybackDuration={playbackDuration:F3}");

        if (delay <= 0f)
        {
            RPC_PlayMeleeTrail(direction, comboIndex, trailDuration);
            return;
        }

        StartCoroutine(PlayMeleeTrailAfterDelay(meleeData, direction, comboIndex, delay, trailDuration));
    }

    private System.Collections.IEnumerator PlayMeleeTrailAfterDelay(
        MeleeWeaponData meleeData,
        Vector3 direction,
        int comboIndex,
        float delay,
        float trailDuration)
    {
        yield return new WaitForSeconds(delay);

        if (!IsServerInitialized || _weaponData != meleeData)
        {
            TraceMelee(
                $"근접 Trail 피드백 지연 출력 취소: IsServer={IsServerInitialized}, WeaponChanged={_weaponData != meleeData}, ComboIndex={comboIndex}");
            yield break;
        }

        RPC_PlayMeleeTrail(direction, comboIndex, trailDuration);
    }

    private bool TryGetPooledProjectileInstance(
        GameObject projectilePrefab,
        Vector3 position,
        Quaternion rotation,
        out NetworkObject networkObject,
        out Projectile projectile)
    {
        networkObject = null;
        projectile = null;

        if (projectilePrefab == null)
        {
            return false;
        }

        if (InstanceFinder.NetworkManager != null)
        {
            networkObject = InstanceFinder.NetworkManager.GetPooledInstantiated(
                projectilePrefab,
                position,
                rotation,
                asServer: true);
        }

        GameObject fallbackObject = null;
        if (networkObject == null)
        {
            fallbackObject = Instantiate(projectilePrefab, position, rotation);
            networkObject = fallbackObject != null
                ? fallbackObject.GetComponent<NetworkObject>()
                : null;
        }

        projectile = networkObject != null
            ? networkObject.GetComponent<Projectile>()
            : null;

        if (networkObject != null && projectile != null)
        {
            return true;
        }

        if (networkObject != null)
        {
            Destroy(networkObject.gameObject);
        }
        else if (fallbackObject != null)
        {
            Destroy(fallbackObject);
        }

        return false;
    }

    private void ReturnUnspawnedProjectile(NetworkObject networkObject)
    {
        if (networkObject == null)
        {
            return;
        }

        if (InstanceFinder.NetworkManager != null)
        {
            // Spawn 전에 실패한 Projectile도 FishNet 풀로 되돌려 다음 생성 비용을 줄입니다.
            InstanceFinder.NetworkManager.StorePooledInstantiated(networkObject, asServer: true);
            return;
        }

        Destroy(networkObject.gameObject);
    }

    private bool InitializeProjectileWithPipeline(NetworkObject obj, GunData gunData, Vector3 direction, FirePipelineData pipelineData, float damageOverride)
    {
        var projectile = obj != null ? obj.GetComponent<Projectile>() : null;
        if (projectile == null)
        {
            return false;
        }

        DamageReactionData reactionData = ResolveGunFireReactionData(gunData);
        if (gunData.UseBallisticTrajectory)
        {
            projectile.InitializeBallistic(
                direction,
                gunData.ProjectileSpeed,
                gunData.BallisticLaunchHeight,
                gunData.BallisticGravity,
                damageOverride,
                Owner,
                pipelineData.FinalRange,
                ResolveBallisticCollisionMask(gunData.BallisticCollisionLayers.value),
                ResolveDamageableHitMask(gunData.HitLayers.value),
                gunData.ExplosionRadius,
                gunData.ExplosionBlockLayers.value,
                StatusEffectType.None,
                0f,
                0f,
                gunData.BallisticImpactFuseDelay,
                0f,
                false,
                ShouldAllowOwnerlessDamage(),
                pipelineData.HasPierce,
                pipelineData.HasRicochet,
                pipelineData.RicochetDamageMultiplier,
                pipelineData.RicochetSearchRadius,
                gunData.ProjectilePrefab,
                reactionData,
                ResolveOwnerCombat());
        }
        else
        {
            // 파이프라인에서 처리된 데이터 사용
            projectile.Initialize(
                direction,
                gunData.ProjectileSpeed,
                damageOverride,  // 파이프라인 최종 데미지 (1발당)
                Owner,
                pipelineData.FinalRange,   // 파이프라인 최종 사거리
                ResolveDamageableHitMask(gunData.HitLayers.value),
                ResolveDamageableHitMask(gunData.HitLayers.value),
                ShouldAllowOwnerlessDamage(),
                pipelineData.HasPierce,
                pipelineData.HasRicochet,
                pipelineData.RicochetDamageMultiplier,
                pipelineData.RicochetSearchRadius,
                gunData.ProjectilePrefab,
                reactionData,
                ResolveOwnerCombat());
        }

        return true;
    }

    private static DamageReactionData ResolveGunFireReactionData(GunData gunData)
    {
        return gunData?.FirePattern?.HitReaction?.ToReactionData() ?? DamageReactionData.Default;
    }

    private float GetThrowableDamage(float baseDamage)
    {
        float finalDamage = baseDamage;
        if (_playerCardSystem != null)
        {
            float attackBonus = _playerCardSystem.GetStatBonus(StatType.Attack);
            finalDamage *= (1f + attackBonus);
        }

        return finalDamage;
    }

    private float GetChargedLaunchSpeed(float maxLaunchSpeed, float minMultiplier, float chargeNormalized)
    {
        float clampedNormalized = Mathf.Clamp01(chargeNormalized);
        float safeMinMultiplier = Mathf.Clamp(minMultiplier, 0.05f, 1f);
        float speedMultiplier = Mathf.Lerp(safeMinMultiplier, 1f, clampedNormalized);
        return Mathf.Max(maxLaunchSpeed * speedMultiplier, 0.01f);
    }

    private int ResolveBallisticCollisionMask(int sourceMask)
    {
        return ResolveDamageableHitMask(sourceMask) | LayerMask.GetMask("Ground");
    }

    private static int ResolveDamageableHitMask(int sourceMask)
    {
        return sourceMask | GetDeployableHitboxMask();
    }

    private static int GetDeployableHitboxMask()
    {
        int hitboxLayer = LayerMask.NameToLayer(LAYER_DEPLOYABLE_HITBOX);
        if (hitboxLayer < 0)
        {
            return 0;
        }

        return 1 << hitboxLayer;
    }

    private static int ResolveDeployableHitboxLayer()
    {
        int hitboxLayer = LayerMask.NameToLayer(LAYER_DEPLOYABLE_HITBOX);
        if (hitboxLayer >= 0)
        {
            return hitboxLayer;
        }

        Debug.LogWarning($"[{nameof(NetworkedWeapon)}] {LAYER_DEPLOYABLE_HITBOX} 레이어가 없어 설치물 피격 콜라이더 레이어를 설정하지 못했습니다.");
        return -1;
    }

    private static void ConfigureDeployableHitboxLayerCollisions()
    {
        if (_isDeployableHitboxCollisionConfigured)
        {
            return;
        }

        int hitboxLayer = LayerMask.NameToLayer(LAYER_DEPLOYABLE_HITBOX);
        if (hitboxLayer < 0)
        {
            return;
        }

        IgnoreLayerCollisionIfExists(hitboxLayer, LAYER_PLAYER, true);
        IgnoreLayerCollisionIfExists(hitboxLayer, LAYER_MOB, true);
        IgnoreLayerCollisionIfExists(hitboxLayer, LAYER_ITEM, true);
        _isDeployableHitboxCollisionConfigured = true;
    }

    private static void IgnoreLayerCollisionIfExists(int sourceLayer, string targetLayerName, bool ignore)
    {
        int targetLayer = LayerMask.NameToLayer(targetLayerName);
        if (targetLayer < 0)
        {
            return;
        }

        Physics.IgnoreLayerCollision(sourceLayer, targetLayer, ignore);
    }

    #endregion

    #region Cooldown

    private int ResolveMeleeComboIndex(MeleeWeaponData meleeData, float effectiveAttackDelay)
    {
        if (meleeData == null)
        {
            ResetMeleeComboState();
            return 0;
        }

        int comboAnimationCount = Mathf.Max(meleeData.ComboAnimationCount, 1);
        float now = Time.time;
        float elapsedSinceLastAttack = _lastMeleeAttackTime >= 0f ? now - _lastMeleeAttackTime : float.PositiveInfinity;
        float previousAttackDelay = Mathf.Max(_lastMeleeEffectiveAttackDelay, 0.01f);
        float comboResetLimit = previousAttackDelay + meleeData.ComboResetGraceTime;
        bool canContinueCombo = _lastMeleeAttackTime >= 0f &&
                                elapsedSinceLastAttack <= comboResetLimit;

        _meleeComboIndex = canContinueCombo
            ? (_meleeComboIndex + 1) % comboAnimationCount
            : 0;
        _activeMeleeComboIndex = _meleeComboIndex;

        _lastMeleeAttackTime = now;
        _lastMeleeEffectiveAttackDelay = Mathf.Max(effectiveAttackDelay, 0.01f);

        TraceMelee($"근접 콤보 계산: Continue={canContinueCombo}, ComboIndex={_meleeComboIndex}, ComboCount={comboAnimationCount}, Elapsed={elapsedSinceLastAttack:F3}, ResetLimit={comboResetLimit:F3}");
        return _meleeComboIndex;
    }

    private int GetActiveMeleeComboIndex(MeleeWeaponData meleeData)
    {
        if (meleeData == null)
        {
            return 0;
        }

        int comboAnimationCount = Mathf.Max(meleeData.ComboAnimationCount, 1);
        return Mathf.Clamp(_activeMeleeComboIndex, 0, comboAnimationCount - 1);
    }

    private void SetCooldown()
    {
        if (_weaponData != null)
        {
            // 공격속도 보너스 적용 (높을수록 쿨다운 감소)
            float speedMultiplier = GetEffectiveAttackSpeedMultiplier();
            float cooldownDuration = _weaponData.AttackDelay / Mathf.Max(speedMultiplier, 0.01f);
            _cooldownEndTime = Time.time + cooldownDuration;

            SyncAttackCooldownStartTick.Value = TimeManager != null ? TimeManager.Tick : 0u;
            SyncAttackCooldownDuration.Value = Mathf.Max(cooldownDuration, 0f);
        }
    }

    #endregion

    #region Weapon Animation

    /// <summary>
    /// FireCounter 변경 시 호출되어 발사 연출을 재생합니다.
    /// </summary>
    private void OnFireCounterChanged(int prev, int next, bool asServer)
    {
        if (asServer) return; // 클라이언트에서만 애니메이션 재생

        if (_weaponData is GunData gunData)
        {
            _weaponRecoilOffset?.PlayFireRecoil();
            AudioManager.Instance?.PlayWorldOneShot(gunData.FireAudioCue, GetAudioAnchor().position);
        }
    }

    private void OnIsReloadingChanged(bool prev, bool next, bool asServer)
    {
        if (asServer || _weaponData is not GunData gunData)
        {
            return;
        }

        Transform anchor = GetAudioAnchor();
        if (next)
        {
            AudioManager.Instance?.PlayAttachedOneShot(gunData.ReloadStartAudioCue, anchor);
            return;
        }

        if (prev && !next)
        {
            AudioManager.Instance?.PlayAttachedOneShot(gunData.ReloadCompleteAudioCue, anchor);
        }
    }

    #endregion

    #region FirePoint Management

    /// <summary>
    /// NetworkedItem 부착 시 호출
    /// Event-Driven 방식으로 FirePoint 갱신
    /// </summary>
    public void OnWeaponAttached(NetworkedItem item)
    {
        _currentEquippedItem = item;

        if (item != null)
        {
            Transform firePointChild = item.transform.Find("FirePoint");
            _firePoint = firePointChild != null ? firePointChild : item.transform;
        }
        else
        {
            ResetFirePoint();
        }

        RefreshEquippedWeaponVisibility();
        RefreshWeaponRecoilBinding();
    }

    /// <summary>
    /// 무기가 제거되었을 때 호출
    /// </summary>
    public void OnWeaponDetached()
    {
        OnWeaponDetached(_currentEquippedItem);
    }

    /// <summary>
    /// 지정한 NetworkedItem 무기가 제거되었을 때 호출합니다.
    /// </summary>
    public void OnWeaponDetached(NetworkedItem item)
    {
        SetItemRenderersEnabled(item, true);
        if (item != null && _currentEquippedItem != item)
        {
            return;
        }

        StopActiveMeleeTrail(clearTrail: true);
        _weaponRecoilOffset?.ResetAndClear();
        _currentEquippedItem = null;
        ResetFirePoint();
    }

    private void ResetFirePoint()
    {
        if (_aimVisualizer != null && _aimVisualizer.AimPoint != null)
        {
            _firePoint = _aimVisualizer.AimPoint;
        }
        else
        {
            _firePoint = _weaponAttachPoint != null ? _weaponAttachPoint : transform;
        }
    }

    private Transform GetAudioAnchor()
    {
        if (_firePoint != null)
        {
            return _firePoint;
        }

        if (_weaponAttachPoint != null)
        {
            return _weaponAttachPoint;
        }

        return transform;
    }

    private void RefreshEquippedWeaponVisibility()
    {
        SetEquippedWeaponRenderersEnabled(!_isWeaponDisabledByUsable);
    }

    private void SetEquippedWeaponRenderersEnabled(bool isEnabled)
    {
        SetItemRenderersEnabled(_currentEquippedItem, isEnabled);
    }

    private void SetItemRenderersEnabled(NetworkedItem item, bool isEnabled)
    {
        if (item == null)
        {
            return;
        }

        Renderer[] renderers = item.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null)
            {
                continue;
            }

            renderer.enabled = isEnabled;
        }
    }

    private void RefreshWeaponRecoilBinding()
    {
        if (_weaponRecoilOffset == null)
        {
            return;
        }

        if (_weaponData is GunData gunData && _currentEquippedItem != null)
        {
            Transform recoilTarget = ResolveRecoilTarget();
            if (recoilTarget != null)
            {
                _weaponRecoilOffset.Bind(recoilTarget, gunData);
                return;
            }
        }

        _weaponRecoilOffset.ResetAndClear();
    }

    private Transform ResolveRecoilTarget()
    {
        if (_currentEquippedItem == null)
        {
            return null;
        }

        Transform itemRoot = _currentEquippedItem.transform;
        Renderer[] renderers = itemRoot.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null)
            {
                continue;
            }

            Transform candidate = renderer.transform;
            if (candidate == null || candidate == itemRoot)
            {
                continue;
            }

            return candidate;
        }

        for (int i = 0; i < itemRoot.childCount; i++)
        {
            Transform child = itemRoot.GetChild(i);
            if (child == null)
            {
                continue;
            }

            if (string.Equals(child.name, FIRE_POINT_NAME, System.StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return child;
        }

        return itemRoot;
    }

    private void ClearActiveSprayGlueZone()
    {
        if (_activeSprayGlueZone == null)
        {
            RPC_ClearDeployableGroundEffect();
            return;
        }

        SprayGlueZone zone = _activeSprayGlueZone;
        _activeSprayGlueZone = null;
        if (zone != null)
        {
            Destroy(zone.gameObject);
        }

        RPC_ClearDeployableGroundEffect();
    }

    private void ClearActiveDeployableGroundEffect()
    {
        if (_activeDeployableGroundEffectInstance == null)
        {
            return;
        }

        Destroy(_activeDeployableGroundEffectInstance);
        _activeDeployableGroundEffectInstance = null;
    }

    public void NotifySprayGlueZoneDestroyed(SprayGlueZone zone)
    {
        if (!IsServerInitialized || zone == null)
        {
            return;
        }

        if (_activeSprayGlueZone == zone)
        {
            _activeSprayGlueZone = null;
            RPC_ClearDeployableGroundEffect();
        }
    }

    /// <summary>
    /// 서버 보안 카메라 판정체가 파괴되었을 때 클라이언트 뷰 제거를 전파합니다.
    /// </summary>
    public void NotifySecurityCameraDestroyed(int cameraId, Vector3 position)
    {
        if (!IsServerInitialized || cameraId == 0)
        {
            return;
        }

        for (int i = _activeSecurityCameras.Count - 1; i >= 0; i--)
        {
            SecurityCameraDeployable camera = _activeSecurityCameras[i];
            if (camera == null || camera.CameraId == cameraId)
            {
                _activeSecurityCameras.RemoveAt(i);
            }
        }

        RPC_DestroySecurityCamera(cameraId, position);
    }

    private void ClearActiveSecurityCameras()
    {
        for (int i = _activeSecurityCameras.Count - 1; i >= 0; i--)
        {
            SecurityCameraDeployable camera = _activeSecurityCameras[i];
            if (camera != null)
            {
                Destroy(camera.gameObject);
            }
        }

        _activeSecurityCameras.Clear();
    }

    private void DestroyActiveSecurityCamerasForReplacement()
    {
        if (_activeSecurityCameras.Count == 0)
        {
            return;
        }

        SecurityCameraDeployable[] cameras = _activeSecurityCameras.ToArray();
        _activeSecurityCameras.Clear();

        for (int i = 0; i < cameras.Length; i++)
        {
            SecurityCameraDeployable camera = cameras[i];
            if (camera != null)
            {
                camera.DestroyByOwnerReplacement();
            }
        }
    }

    private int CreateSecurityCameraId(int ownerClientId)
    {
        _nextSecurityCameraSequence++;
        int ownerBucket = Mathf.Max(ownerClientId + 2, 1) * 100000;
        return ownerBucket + _nextSecurityCameraSequence;
    }

    #endregion

    #region RPC Methods

    [ObserversRpc]
    private void RPC_PlayThrowableUseAudio(string itemId)
    {
        if (string.IsNullOrEmpty(itemId))
        {
            return;
        }

        if (ItemDatabase.GetItem(itemId) is not UsableItemData usableItemData)
        {
            return;
        }

        AudioManager.Instance?.PlayAttachedOneShot(usableItemData.UseAudioCue, transform, Vector3.up);
    }

    [ObserversRpc]
    private void RPC_PlayDeployableUseAudio(string itemId)
    {
        if (string.IsNullOrEmpty(itemId))
        {
            return;
        }

        if (ItemDatabase.GetItem(itemId) is not UsableItemData usableItemData)
        {
            return;
        }

        AudioManager.Instance?.PlayAttachedOneShot(usableItemData.UseAudioCue, transform, Vector3.up);
    }

    [ObserversRpc]
    private void RPC_PlayUsableUseAudio(string itemId)
    {
        if (string.IsNullOrEmpty(itemId))
        {
            return;
        }

        if (ItemDatabase.GetItem(itemId) is not UsableItemData usableItemData)
        {
            return;
        }

        AudioManager.Instance?.PlayAttachedOneShot(usableItemData.UseAudioCue, transform, Vector3.up);
    }

    [ObserversRpc]
    private void RPC_ApplyMeleeAttackSpeedBuff(float bonus, float duration)
    {
        if (_playerItemEffectController == null)
        {
            _playerItemEffectController = PlayerItemEffectController.GetOrAdd(gameObject);
        }

        _playerItemEffectController?.ApplyMeleeAttackSpeedBuff(bonus, duration);
    }

    [ObserversRpc]
    private void RPC_SpawnUsableUseVfx(string itemId, Vector3 position, Vector3 direction)
    {
        if (string.IsNullOrEmpty(itemId))
        {
            return;
        }

        if (ItemDatabase.GetItem(itemId) is not UsableItemData usableItemData ||
            usableItemData.UseVfxPrefab == null)
        {
            return;
        }

        Vector3 flatDirection = direction;
        flatDirection.y = 0f;
        Quaternion rotation = flatDirection.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(flatDirection.normalized)
            : transform.rotation;
        Vector3 worldOffset = rotation * usableItemData.UseVfxLocalOffset;
        GameObject useVfx = InstantiateAttachedPlayerVfx(
            usableItemData.UseVfxPrefab,
            position + worldOffset,
            rotation);
        FOVRevealAgent.Ensure(useVfx, FOVRevealMode.WholeObjectVisibility);
        Destroy(useVfx, usableItemData.UseVfxLifetime);
    }

    [ObserversRpc]
    private void RPC_SpawnDeployableCastEffect(string itemId, Vector3 position, Vector3 direction)
    {
        if (string.IsNullOrEmpty(itemId))
        {
            return;
        }

        if (ItemDatabase.GetItem(itemId) is not UsableItemData usableItemData || usableItemData.CastEffectPrefab == null)
        {
            return;
        }

        Vector3 flatDirection = new Vector3(direction.x, 0f, direction.z);
        if (flatDirection.sqrMagnitude <= 0.0001f)
        {
            flatDirection = transform.forward;
        }

        GameObject castEffect = Instantiate(
            usableItemData.CastEffectPrefab,
            position,
            Quaternion.LookRotation(flatDirection.normalized));
        FOVRevealAgent.Ensure(castEffect, FOVRevealMode.WholeObjectVisibility);
        Destroy(castEffect, 2f);
    }

    [ObserversRpc]
    private void RPC_SetDeployableGroundEffect(string itemId, Vector3 position)
    {
        ClearActiveDeployableGroundEffect();

        if (string.IsNullOrEmpty(itemId))
        {
            return;
        }

        if (ItemDatabase.GetItem(itemId) is not UsableItemData usableItemData || usableItemData.GroundEffectPrefab == null)
        {
            return;
        }

        _activeDeployableGroundEffectInstance = Instantiate(
            usableItemData.GroundEffectPrefab,
            position,
            Quaternion.identity);
        FOVRevealAgent.Ensure(_activeDeployableGroundEffectInstance, FOVRevealMode.WholeObjectVisibility);
    }

    [ObserversRpc]
    private void RPC_ClearDeployableGroundEffect()
    {
        ClearActiveDeployableGroundEffect();
    }

    [ObserversRpc]
    private void RPC_SpawnSecurityCamera(
        string itemId,
        int cameraId,
        Vector3 position,
        Quaternion rotation,
        Vector3 forward,
        int ownerClientId,
        int revealedTeamMask,
        float visionRange,
        float visionAngle,
        int obstacleLayerMask)
    {
        SecurityCameraClientView.SpawnOrUpdate(
            itemId,
            cameraId,
            position,
            rotation,
            forward,
            ownerClientId,
            revealedTeamMask,
            visionRange,
            visionAngle,
            obstacleLayerMask);
    }

    [ObserversRpc]
    private void RPC_DestroySecurityCamera(int cameraId, Vector3 position)
    {
        _ = position;
        SecurityCameraClientView.Despawn(cameraId);
    }

    [ObserversRpc]
    private void RPC_SpawnMuzzleFlash()
    {
        if (_weaponData is not GunData gunData || gunData.MuzzleFlashPrefab == null) return;

        // 기본 무기인 경우 (_currentEquippedItem이 null) AttachPoint를 parent로 사용
        bool isDefaultWeapon = _currentEquippedItem == null;
        Transform parent = isDefaultWeapon ? _weaponAttachPoint : (_firePoint != null ? _firePoint : transform);
        Vector3 pos = parent.position;
        Quaternion rot = parent.rotation;

        GameObject flash = Instantiate(gunData.MuzzleFlashPrefab, pos, rot, parent);
        FOVRevealAgent.Ensure(flash, FOVRevealMode.WholeObjectVisibility);
        Destroy(flash, 0.5f);
    }

    [ObserversRpc]
    private void RPC_SpawnMeleeSwing(Vector3 direction, int comboIndex)
    {
        if (_weaponData is not MeleeWeaponData meleeData)
        {
            TraceMelee($"RPC_SpawnMeleeSwing 무시: 현재 무기가 근접 무기가 아님. Direction={FormatVector(direction)}");
            return;
        }

        // 근접 궤적 이펙트는 무기/손 본의 후속 애니메이션 회전에 휘말리지 않도록 월드에 고정 생성
        Vector3 pos = _aimVisualizer != null && _aimVisualizer.AimPoint != null
            ? _aimVisualizer.AimPoint.position
            : transform.position;
        Vector3 flatDirection = FlattenDirection(direction);
        if (flatDirection.sqrMagnitude <= REFLECT_SEGMENT_EPSILON)
        {
            flatDirection = FlattenDirection(transform.forward);
        }

        Vector3 rotationDirection = flatDirection.sqrMagnitude > REFLECT_SEGMENT_EPSILON
            ? flatDirection
            : Vector3.forward;
        Quaternion rot = Quaternion.LookRotation(rotationDirection);

        TraceMelee(
            $"RPC_SpawnMeleeSwing 수신: Weapon={meleeData.ItemID}, Direction={FormatVector(direction)}, Pos={FormatVector(pos)}, ComboIndex={comboIndex}, " +
            $"Parent=World, HasSwingEffect={meleeData.GetComboSwingEffectPrefab(comboIndex) != null}");

        AudioManager.Instance?.PlayWorldOneShot(meleeData.GetComboSwingAudioCue(comboIndex), pos);

        GameObject swingEffectPrefab = meleeData.GetComboSwingEffectPrefab(comboIndex);
        if (swingEffectPrefab == null) return;

        GameObject swing = Instantiate(swingEffectPrefab, pos, rot);
        Destroy(swing, meleeData.GetComboSwingEffectLifetime(comboIndex));
    }

    [ObserversRpc]
    private void RPC_PlayMeleeTrail(Vector3 direction, int comboIndex, float trailDuration)
    {
        if (_weaponData is not MeleeWeaponData meleeData)
        {
            TraceMelee($"RPC_PlayMeleeTrail 무시: 현재 무기가 근접 무기가 아님. Direction={FormatVector(direction)}");
            return;
        }

        if (!meleeData.IsComboTrailEnabled(comboIndex))
        {
            return;
        }

        // 이전 잔상을 끈 뒤 Trail Point 위치를 갱신해야 이전 포즈와 새 포즈 사이에 긴 직선이 남지 않습니다.
        StopActiveMeleeTrail(clearTrail: true);

        TrailRenderer[] trailRenderers = ResolveMeleeTrailRenderers(meleeData, comboIndex);
        if (trailRenderers == null || trailRenderers.Length == 0)
        {
            TraceMelee($"RPC_PlayMeleeTrail 무시: TrailRenderer를 만들거나 찾지 못했습니다. ComboIndex={comboIndex}");
            return;
        }

        TraceMelee(
            $"RPC_PlayMeleeTrail 수신: Weapon={meleeData.ItemID}, ComboIndex={comboIndex}, Duration={trailDuration:F3}, " +
            $"TrailCount={trailRenderers.Length}");

        PlayMeleeTrailRenderers(trailRenderers, meleeData, comboIndex, trailDuration);
    }

    private TrailRenderer[] ResolveMeleeTrailRenderers(
        MeleeWeaponData meleeData,
        int comboIndex)
    {
        Transform trailRoot = ResolveMeleeTrailRoot();
        if (trailRoot == null)
        {
            return new TrailRenderer[0];
        }

        TrailRenderer[] existingTrailRenderers = trailRoot.GetComponentsInChildren<TrailRenderer>(true);
        if (existingTrailRenderers.Length > 0)
        {
            bool hasAuthoredTrailRenderer = false;
            for (int i = 0; i < existingTrailRenderers.Length; i++)
            {
                TrailRenderer trailRenderer = existingTrailRenderers[i];
                if (trailRenderer != null && trailRenderer != _runtimeMeleeTrailRenderer)
                {
                    hasAuthoredTrailRenderer = true;
                    break;
                }
            }

            if (hasAuthoredTrailRenderer)
            {
                return existingTrailRenderers;
            }
        }

        TrailRenderer runtimeTrailRenderer = GetOrCreateRuntimeMeleeTrailRenderer(
            trailRoot,
            meleeData,
            comboIndex);
        return runtimeTrailRenderer != null
            ? new[] { runtimeTrailRenderer }
            : new TrailRenderer[0];
    }

    private Transform ResolveMeleeTrailRoot()
    {
        if (_currentEquippedItem != null)
        {
            return _currentEquippedItem.transform;
        }

        if (_weaponAttachPoint != null)
        {
            return _weaponAttachPoint;
        }

        return _firePoint != null ? _firePoint : transform;
    }

    private TrailRenderer GetOrCreateRuntimeMeleeTrailRenderer(
        Transform trailRoot,
        MeleeWeaponData meleeData,
        int comboIndex)
    {
        if (trailRoot == null)
        {
            return null;
        }

        Transform configuredTrailPoint = FindConfiguredMeleeTrailPoint(trailRoot);
        Transform parent = configuredTrailPoint != null ? configuredTrailPoint : trailRoot;
        Vector3 worldPosition = configuredTrailPoint != null
            ? configuredTrailPoint.position
            : CalculateMeleeTrailWorldPosition(trailRoot);

        bool shouldCreate = _runtimeMeleeTrailRenderer == null ||
                            _runtimeMeleeTrailTransform == null ||
                            _runtimeMeleeTrailTransform.parent != parent;

        if (shouldCreate)
        {
            if (_runtimeMeleeTrailTransform != null)
            {
                Destroy(_runtimeMeleeTrailTransform.gameObject);
            }

            GameObject trailObject = new(RUNTIME_MELEE_TRAIL_NAME);
            _runtimeMeleeTrailTransform = trailObject.transform;
            _runtimeMeleeTrailTransform.SetParent(parent, worldPositionStays: false);
            _runtimeMeleeTrailRenderer = trailObject.AddComponent<TrailRenderer>();
        }

        _runtimeMeleeTrailTransform.position = worldPosition;
        _runtimeMeleeTrailTransform.rotation = parent.rotation;
        ConfigureRuntimeMeleeTrailRenderer(_runtimeMeleeTrailRenderer, meleeData, comboIndex);
        return _runtimeMeleeTrailRenderer;
    }

    private Transform FindConfiguredMeleeTrailPoint(Transform root)
    {
        if (root == null)
        {
            return null;
        }

        MeleeWeaponTrailPoint[] candidates = root.GetComponentsInChildren<MeleeWeaponTrailPoint>(true);
        for (int i = 0; i < candidates.Length; i++)
        {
            MeleeWeaponTrailPoint candidate = candidates[i];
            if (candidate == null || candidate.TrailPoint == null)
            {
                continue;
            }

            return candidate.TrailPoint;
        }

        return null;
    }

    private Vector3 CalculateMeleeTrailWorldPosition(Transform root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        Vector3 anchorPosition = ResolveMeleeTrailAnchorPosition(root);
        Vector3 bestPosition = root.position;
        float bestSqrDistance = -1f;

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || renderer is TrailRenderer)
            {
                continue;
            }

            Bounds bounds = renderer.bounds;
            EvaluateMeleeTrailBoundsCorner(bounds, anchorPosition, new Vector3(-1f, -1f, -1f), ref bestPosition, ref bestSqrDistance);
            EvaluateMeleeTrailBoundsCorner(bounds, anchorPosition, new Vector3(-1f, -1f, 1f), ref bestPosition, ref bestSqrDistance);
            EvaluateMeleeTrailBoundsCorner(bounds, anchorPosition, new Vector3(-1f, 1f, -1f), ref bestPosition, ref bestSqrDistance);
            EvaluateMeleeTrailBoundsCorner(bounds, anchorPosition, new Vector3(-1f, 1f, 1f), ref bestPosition, ref bestSqrDistance);
            EvaluateMeleeTrailBoundsCorner(bounds, anchorPosition, new Vector3(1f, -1f, -1f), ref bestPosition, ref bestSqrDistance);
            EvaluateMeleeTrailBoundsCorner(bounds, anchorPosition, new Vector3(1f, -1f, 1f), ref bestPosition, ref bestSqrDistance);
            EvaluateMeleeTrailBoundsCorner(bounds, anchorPosition, new Vector3(1f, 1f, -1f), ref bestPosition, ref bestSqrDistance);
            EvaluateMeleeTrailBoundsCorner(bounds, anchorPosition, new Vector3(1f, 1f, 1f), ref bestPosition, ref bestSqrDistance);
        }

        if (bestSqrDistance < 0f)
        {
            return _firePoint != null ? _firePoint.position : root.position;
        }

        return bestPosition;
    }

    private Vector3 ResolveMeleeTrailAnchorPosition(Transform root)
    {
        if (_weaponAttachPoint != null)
        {
            return _weaponAttachPoint.position;
        }

        if (_firePoint != null)
        {
            return _firePoint.position;
        }

        return root != null ? root.position : transform.position;
    }

    private static void EvaluateMeleeTrailBoundsCorner(
        Bounds bounds,
        Vector3 anchorPosition,
        Vector3 cornerSign,
        ref Vector3 bestPosition,
        ref float bestSqrDistance)
    {
        Vector3 corner = bounds.center + Vector3.Scale(bounds.extents, cornerSign);
        float sqrDistance = (corner - anchorPosition).sqrMagnitude;
        if (sqrDistance <= bestSqrDistance)
        {
            return;
        }

        bestPosition = corner;
        bestSqrDistance = sqrDistance;
    }

    private void ConfigureRuntimeMeleeTrailRenderer(
        TrailRenderer trailRenderer,
        MeleeWeaponData meleeData,
        int comboIndex)
    {
        if (trailRenderer == null)
        {
            return;
        }

        trailRenderer.enabled = false;
        trailRenderer.emitting = false;
        trailRenderer.time = meleeData.GetComboTrailFadeTime(comboIndex);
        trailRenderer.startWidth = meleeData.GetComboTrailStartWidth(comboIndex);
        trailRenderer.endWidth = 0f;
        trailRenderer.minVertexDistance = 0.02f;
        trailRenderer.numCornerVertices = 4;
        trailRenderer.numCapVertices = 4;
        trailRenderer.alignment = LineAlignment.View;
        trailRenderer.shadowCastingMode = ShadowCastingMode.Off;
        trailRenderer.receiveShadows = false;
        trailRenderer.autodestruct = false;
        trailRenderer.colorGradient = CreateMeleeTrailGradient(meleeData.GetComboTrailColor(comboIndex));
        FOVRevealAgent.Ensure(trailRenderer.gameObject, FOVRevealMode.WholeObjectVisibility);

        Material trailMaterial = GetRuntimeMeleeTrailMaterial();
        if (trailMaterial != null)
        {
            trailRenderer.sharedMaterial = trailMaterial;
        }
    }

    private static Gradient CreateMeleeTrailGradient(Color color)
    {
        Color startColor = color;
        Color endColor = new(color.r, color.g, color.b, 0f);
        Gradient gradient = new();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(startColor, 0f),
                new GradientColorKey(endColor, 1f)
            },
            new[]
            {
                new GradientAlphaKey(startColor.a, 0f),
                new GradientAlphaKey(0f, 1f)
            });

        return gradient;
    }

    private static Material GetRuntimeMeleeTrailMaterial()
    {
        if (_sharedRuntimeMeleeTrailMaterial != null)
        {
            return _sharedRuntimeMeleeTrailMaterial;
        }

        Shader shader = Shader.Find(URP_PARTICLE_UNLIT_SHADER);
        if (shader == null)
        {
            shader = Shader.Find(SPRITES_DEFAULT_SHADER);
        }

        if (shader == null)
        {
            shader = Shader.Find(UNLIT_COLOR_SHADER);
        }

        if (shader == null)
        {
            return null;
        }

        _sharedRuntimeMeleeTrailMaterial = new Material(shader)
        {
            name = "Runtime_MeleeTrail_Material",
            hideFlags = HideFlags.DontSave
        };

        if (_sharedRuntimeMeleeTrailMaterial.HasProperty("_BaseColor"))
        {
            _sharedRuntimeMeleeTrailMaterial.SetColor("_BaseColor", Color.white);
        }

        if (_sharedRuntimeMeleeTrailMaterial.HasProperty("_Color"))
        {
            _sharedRuntimeMeleeTrailMaterial.SetColor("_Color", Color.white);
        }

        return _sharedRuntimeMeleeTrailMaterial;
    }

    private void PlayMeleeTrailRenderers(
        TrailRenderer[] trailRenderers,
        MeleeWeaponData meleeData,
        int comboIndex,
        float trailDuration)
    {
        StopActiveMeleeTrail(clearTrail: true);
        int playbackVersion = ++_meleeTrailPlaybackVersion;

        for (int i = 0; i < trailRenderers.Length; i++)
        {
            TrailRenderer trailRenderer = trailRenderers[i];
            if (trailRenderer == null)
            {
                continue;
            }

            if (trailRenderer == _runtimeMeleeTrailRenderer)
            {
                ConfigureRuntimeMeleeTrailRenderer(trailRenderer, meleeData, comboIndex);
            }
            else
            {
                trailRenderer.time = Mathf.Max(trailRenderer.time, meleeData.GetComboTrailFadeTime(comboIndex));
            }

            FOVRevealAgent.Ensure(trailRenderer.gameObject, FOVRevealMode.WholeObjectVisibility);
            trailRenderer.gameObject.SetActive(true);
            trailRenderer.enabled = true;
            trailRenderer.emitting = false;
            trailRenderer.Clear();
        }

        _meleeTrailCoroutine = StartCoroutine(PlayMeleeTrailAfterPoseSettled(
            trailRenderers,
            Mathf.Max(trailDuration, MIN_MELEE_ANIMATION_TIMING),
            playbackVersion));
    }

    private System.Collections.IEnumerator PlayMeleeTrailAfterPoseSettled(
        TrailRenderer[] trailRenderers,
        float trailDuration,
        int playbackVersion)
    {
        // 공격 애니메이션 포즈가 적용되기 전 위치를 Trail 첫 점으로 기록하면 긴 직선 잔상이 생깁니다.
        yield return new WaitForEndOfFrame();

        if (playbackVersion != _meleeTrailPlaybackVersion)
        {
            yield break;
        }

        for (int i = 0; i < trailRenderers.Length; i++)
        {
            TrailRenderer trailRenderer = trailRenderers[i];
            if (trailRenderer == null)
            {
                continue;
            }

            trailRenderer.Clear();
            trailRenderer.emitting = true;
        }

        yield return new WaitForSeconds(trailDuration);

        float maxFadeTime = 0f;
        for (int i = 0; i < trailRenderers.Length; i++)
        {
            TrailRenderer trailRenderer = trailRenderers[i];
            if (trailRenderer == null)
            {
                continue;
            }

            trailRenderer.emitting = false;
            maxFadeTime = Mathf.Max(maxFadeTime, trailRenderer.time);
        }

        yield return new WaitForSeconds(maxFadeTime);

        if (playbackVersion != _meleeTrailPlaybackVersion)
        {
            yield break;
        }

        StopActiveMeleeTrail(clearTrail: true);
        _meleeTrailCoroutine = null;
    }

    private void StopActiveMeleeTrail(bool clearTrail)
    {
        if (_meleeTrailCoroutine != null)
        {
            StopCoroutine(_meleeTrailCoroutine);
            _meleeTrailCoroutine = null;
        }

        _meleeTrailPlaybackVersion++;

        StopMeleeTrailRenderer(_runtimeMeleeTrailRenderer, clearTrail);

        Transform trailRoot = ResolveMeleeTrailRoot();
        if (trailRoot == null)
        {
            return;
        }

        TrailRenderer[] trailRenderers = trailRoot.GetComponentsInChildren<TrailRenderer>(true);
        for (int i = 0; i < trailRenderers.Length; i++)
        {
            TrailRenderer trailRenderer = trailRenderers[i];
            if (trailRenderer == null)
            {
                continue;
            }

            StopMeleeTrailRenderer(trailRenderer, clearTrail);
        }
    }

    private static void StopMeleeTrailRenderer(TrailRenderer trailRenderer, bool clearTrail)
    {
        if (trailRenderer == null)
        {
            return;
        }

        trailRenderer.emitting = false;
        trailRenderer.enabled = false;
        if (clearTrail)
        {
            trailRenderer.Clear();
        }
    }

    [ObserversRpc]
    private void RPC_SpawnMeleeHitEffect(Vector3 position, Vector3 normal, int comboIndex)
    {
        if (_weaponData is not MeleeWeaponData meleeData)
        {
            TraceMelee($"RPC_SpawnMeleeHitEffect 무시: 현재 무기가 근접 무기가 아님. Position={FormatVector(position)}");
            return;
        }

        TraceMelee($"RPC_SpawnMeleeHitEffect 수신: Weapon={meleeData.ItemID}, Position={FormatVector(position)}, Normal={FormatVector(normal)}, ComboIndex={comboIndex}, HasHitEffect={meleeData.GetComboHitEffectPrefab(comboIndex) != null}");

        AudioManager.Instance?.PlayWorldOneShot(meleeData.GetComboHitAudioCue(comboIndex), position);

        GameObject hitEffectPrefab = meleeData.GetComboHitEffectPrefab(comboIndex);
        if (hitEffectPrefab == null) return;

        GameObject hitEffect = Instantiate(hitEffectPrefab, position, Quaternion.LookRotation(normal));
        Destroy(hitEffect, meleeData.GetComboHitEffectLifetime(comboIndex));
    }

    #endregion

    #region Animation Event Handling

    /// <summary>
    /// PlayerAnimationController의 OnMeleeHit 이벤트에서 호출 (Client Owner)
    /// </summary>
    public void OnAnimationEvent_MeleeHit()
    {
        if (!IsOwner)
        {
            TraceMelee("OnAnimationEvent_MeleeHit 무시: Owner 클라이언트가 아님");
            return;
        }

        if (_isWeaponDisabledByUsable || AreWeaponActionsBlocked())
        {
            TraceMelee($"OnAnimationEvent_MeleeHit 차단: WeaponDisabled={_isWeaponDisabledByUsable}, ActionsBlocked={AreWeaponActionsBlocked()}, GamePlaying={GameStateGate.IsPlaying}");
            return;
        }

        // 조준 방향으로 공격 요청
        Vector3 direction = transform.forward;
        if (_aimVisualizer != null)
        {
            direction = _aimVisualizer.GetAimDirection();
        }

        TraceMelee($"OnAnimationEvent_MeleeHit 전송: Direction={FormatVector(direction)}");
        ServerRpc_MeleeHit(direction);
    }

    [ServerRpc]
    private void ServerRpc_MeleeHit(Vector3 direction)
    {
        TraceMelee($"ServerRpc_MeleeHit 수신: Direction={FormatVector(direction)}");

        if (_isWeaponDisabledByUsable || AreWeaponActionsBlocked())
        {
            TraceMelee($"ServerRpc_MeleeHit 차단: WeaponDisabled={_isWeaponDisabledByUsable}, ActionsBlocked={AreWeaponActionsBlocked()}, GamePlaying={GameStateGate.IsPlaying}");
            return;
        }

        // 검증: 현재 근접 무기인지, 애니메이션 이벤트 사용 설정인지
        if (_weaponData is not MeleeWeaponData meleeData || !meleeData.UseAnimationEvent)
        {
            MeleeWeaponData currentMeleeData = _weaponData as MeleeWeaponData;
            bool isMeleeData = currentMeleeData != null;
            bool usesAnimationEvent = currentMeleeData != null && currentMeleeData.UseAnimationEvent;
            TraceMelee($"ServerRpc_MeleeHit 무시: WeaponData={(_weaponData != null ? _weaponData.ItemID : "null")}, IsMelee={isMeleeData}, UseAnimationEvent={usesAnimationEvent}");
            return;
        }

        // 실제 데미지 처리
        TraceMelee($"ServerRpc_MeleeHit 실행: Weapon={meleeData.ItemID}");
        ExecuteMeleeAttack(meleeData, direction, spawnSwingFeedback: false);
    }

    #endregion

    #region Skill System

    /// <summary>
    /// 스킬 쿨다운 남은 시간
    /// </summary>
    public float SkillCooldownRemainingTime =>
        GetRemainingDuration(SyncSkillCooldownStartTick.Value, SyncSkillCooldownDuration.Value);

    /// <summary>
    /// 현재 스킬의 충전 횟수를 증가시킵니다. Ammo 아이템 소비 시 서버에서 호출합니다.
    /// </summary>
    /// <param name="amount">증가시킬 충전 횟수입니다.</param>
    /// <returns>실제로 충전 횟수가 증가했으면 true입니다.</returns>
    public bool TryRechargeSkillCharge(int amount)
    {
        if (!IsServerInitialized || amount <= 0)
        {
            return false;
        }

        if (_weaponData is not MeleeWeaponData meleeData || !meleeData.HasSkill)
        {
            return false;
        }

        MeleeSkillData skillData = meleeData.SkillData;
        if (skillData == null || !skillData.UsesCharges)
        {
            return false;
        }

        int previousCharges = SkillCharges.Value;
        int maxCharges = skillData.MaxCharges;
        if (previousCharges >= maxCharges)
        {
            return false;
        }

        SkillCharges.Value = Mathf.Clamp(previousCharges + amount, 0, maxCharges);
        return SkillCharges.Value > previousCharges;
    }

    private int GetCurrentSkillMaxCharges()
    {
        if (_weaponData is not MeleeWeaponData meleeData || !meleeData.HasSkill)
        {
            return 0;
        }

        MeleeSkillData skillData = meleeData.SkillData;
        return skillData != null ? skillData.MaxCharges : 0;
    }

    private bool HasUsableSkillCharge(MeleeSkillData skillData)
    {
        return skillData != null && (!skillData.UsesCharges || SkillCharges.Value > 0);
    }

    private bool TryConsumeSkillCharge(MeleeSkillData skillData)
    {
        if (skillData == null)
        {
            return false;
        }

        if (!skillData.UsesCharges)
        {
            return true;
        }

        if (SkillCharges.Value <= 0)
        {
            return false;
        }

        SkillCharges.Value = Mathf.Clamp(SkillCharges.Value - 1, 0, skillData.MaxCharges);
        return true;
    }

    private void ApplySkillChargesForWeapon(WeaponData weaponData, int storedSkillCharges = -1)
    {
        if (!IsServerInitialized)
        {
            return;
        }

        if (weaponData is MeleeWeaponData meleeData &&
            meleeData.HasSkill &&
            meleeData.SkillData != null &&
            meleeData.SkillData.UsesCharges)
        {
            int maxCharges = meleeData.SkillData.MaxCharges;
            int appliedCharges = storedSkillCharges >= 0
                ? Mathf.Clamp(storedSkillCharges, 0, maxCharges)
                : maxCharges;
            SkillCharges.Value = appliedCharges;
            return;
        }

        SkillCharges.Value = 0;
    }

    /// <summary>
    /// 스킬 사용 시작 (서버)
    /// </summary>
    /// <param name="direction">스킬을 발동할 방향입니다.</param>
    /// <returns>스킬 시작에 성공하면 true를 반환합니다.</returns>
    public bool UseSkill(Vector3 direction)
    {
        return UseSkill(direction, Vector3.zero, false);
    }

    /// <summary>
    /// 스킬 사용 시작 (서버)
    /// </summary>
    /// <param name="direction">스킬을 발동할 방향입니다.</param>
    /// <param name="targetPoint">위치 지정형 스킬에서 사용할 목표 지점입니다.</param>
    /// <param name="hasTargetPoint">목표 지점이 유효한지 여부입니다.</param>
    /// <returns>스킬 시작에 성공하면 true를 반환합니다.</returns>
    public bool UseSkill(Vector3 direction, Vector3 targetPoint, bool hasTargetPoint)
    {
        if (!IsServerInitialized) return false;
        if (_isWeaponDisabledByUsable || AreWeaponActionsBlocked()) return false;
        if (_weaponData is not MeleeWeaponData meleeData || !meleeData.HasSkill) return false;
        if (SkillCooldownRemainingTime > 0f || IsUsingSkill.Value) return false;

        var skillData = meleeData.SkillData;
        if (skillData == null)
        {
            return false;
        }

        if (!HasUsableSkillCharge(skillData))
        {
            return false;
        }

        if (skillData.ActivationMode == SkillActivationMode.Hold)
        {
            return BeginHoldSkill(direction);
        }

        if (!TryConsumeSkillCharge(skillData))
        {
            return false;
        }

        PrepareAcceptedSkillActivation();

        // 쿨다운 시작
        StartSkillCooldown(skillData);

        // 스킬 상태 저장
        _activeSkillData = skillData;
        _skillStartPosition = transform.position;
        ResolveSkillTargeting(
            skillData,
            direction,
            targetPoint,
            hasTargetPoint,
            out _skillDirection,
            out _skillTargetPoint,
            out _skillTargetDistance,
            out _hasSkillTargetPoint);
        _skillMovementStartConsumed = false;
        IsUsingSkill.Value = true;
        if (skillData is IProjectileReflectSkillData)
        {
            ProjectileReflectionRegistry.Register(this);
        }

        // 스킬 애니메이션 재생
        _animationController?.PlaySkill(
            skillData.AnimationLength,
            skillData.AnimationDuration,
            skillData.AnimationBodyMode);

        // VFX 스폰
        RPC_SpawnSkillVFX(_skillDirection);
        SpawnSkillAimEffectIfConfigured(skillData, _skillDirection);

        // 애니메이션 이벤트 실패 대비 자동 종료 타이머
        if (_autoEndSkillCoroutine != null)
        {
            StopCoroutine(_autoEndSkillCoroutine);
        }
        float timedDuration = skillData.ActiveDuration;
        float moveDuration = skillData is IMeleeMovementSkillData movementSkillData
            ? movementSkillData.MoveDuration
            : 0f;
        float autoEndDelay = timedDuration > 0f
            ? timedDuration
            : Mathf.Max(skillData.AnimationDuration, moveDuration) + 0.25f;
        _autoEndSkillCoroutine = StartCoroutine(AutoEndSkillAfterDelay(autoEndDelay));
        return true;
    }

    /// <summary>
    /// 홀드형 스킬을 시작합니다. 스킬 버튼을 누르는 순간 서버에서 호출합니다.
    /// </summary>
    /// <param name="direction">스킬을 발동할 방향입니다.</param>
    /// <returns>홀드형 스킬 시작에 성공하면 true를 반환합니다.</returns>
    public bool BeginHoldSkill(Vector3 direction)
    {
        if (!IsServerInitialized) return false;
        if (_isWeaponDisabledByUsable || AreWeaponActionsBlocked()) return false;
        if (_weaponData is not MeleeWeaponData meleeData || !meleeData.HasSkill) return false;
        if (SkillCooldownRemainingTime > 0f || IsUsingSkill.Value) return false;

        MeleeSkillData skillData = meleeData.SkillData;
        if (skillData == null || skillData.ActivationMode != SkillActivationMode.Hold)
        {
            return false;
        }

        if (!TryConsumeSkillCharge(skillData))
        {
            return false;
        }

        PrepareAcceptedSkillActivation();

        _activeSkillData = skillData;
        _skillDirection = direction.sqrMagnitude > 0.01f ? direction.normalized : transform.forward;
        _skillStartPosition = transform.position;
        _skillTargetPoint = Vector3.zero;
        _skillTargetDistance = 0f;
        _hasSkillTargetPoint = false;
        _isHoldSkillActive = true;
        _skillMovementStartConsumed = false;
        IsUsingSkill.Value = true;

        if (skillData is IProjectileReflectSkillData)
        {
            ProjectileReflectionRegistry.Register(this);
        }

        float holdDuration = ResolveHoldDuration(skillData);
        _holdSkillEndTime = Time.time + holdDuration;

        if (skillData is MeleeAttackSkillData attackSkillData)
        {
            _playerController?.StartControlledSkillMovement(
                attackSkillData.HoldMoveSpeedMultiplier,
                attackSkillData.HoldTurnSpeedMultiplier);
        }

        _animationController?.PlaySkill(
            skillData.AnimationLength,
            skillData.AnimationDuration,
            holdDuration,
            skillData.HoldAnimationSpeedMultiplier,
            skillData.AnimationBodyMode);
        RPC_StartSkillHoldFeedback(_skillDirection);
        SpawnSkillAimEffectIfConfigured(skillData, _skillDirection);

        if (_autoEndSkillCoroutine != null)
        {
            StopCoroutine(_autoEndSkillCoroutine);
        }

        _autoEndSkillCoroutine = StartCoroutine(AutoEndSkillAfterDelay(holdDuration));
        return true;
    }

    /// <summary>
    /// 홀드형 스킬을 종료합니다. 스킬 버튼을 떼는 순간 서버에서 호출합니다.
    /// </summary>
    public void ReleaseHoldSkill()
    {
        if (!IsServerInitialized) return;
        if (!_isHoldSkillActive) return;

        if (_autoEndSkillCoroutine != null)
        {
            StopCoroutine(_autoEndSkillCoroutine);
            _autoEndSkillCoroutine = null;
        }

        CompleteHoldSkill(playFinalHit: true);
    }

    private Coroutine _autoEndSkillCoroutine;

    private System.Collections.IEnumerator AutoEndSkillAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);

        if (!IsServerInitialized) yield break;

        _autoEndSkillCoroutine = null;

        if (_isHoldSkillActive)
        {
            CompleteHoldSkill(playFinalHit: true);
        }
        else
        {
            EndActiveSkill(startCooldown: false, playHoldEndFeedback: false);
        }

    }

    private void CompleteHoldSkill(bool playFinalHit)
    {
        if (!_isHoldSkillActive)
        {
            return;
        }

        MeleeSkillData skillData = _activeSkillData;
        _isHoldSkillActive = false;
        _playerController?.StopControlledSkillMovement();
        RPC_StopSkillHoldFeedback();

        if (playFinalHit && skillData is MeleeAttackSkillData attackSkillData)
        {
            _skillDirection = GetCurrentSkillForward();
            _finalSkillStartPosition = transform.position;
            _hasFinalSkillStartPosition = true;
            _isFinalSkillHitPending = true;
            _finalSkillHitConsumed = false;
            StartSkillCooldown(skillData);
            if (attackSkillData.FinalForwardDistance > 0f)
            {
                _playerController?.StartSkillMovement(
                    _skillDirection,
                    attackSkillData.FinalForwardDistance,
                    attackSkillData.FinalMoveDuration);
            }

            _animationController?.PlaySkillFinal(
                attackSkillData.FinalAnimationLength,
                attackSkillData.FinalAnimationDuration,
                attackSkillData.FinalAnimationSpeedMultiplier,
                attackSkillData.AnimationBodyMode);

            float finalDuration = attackSkillData.FinalAnimationDuration /
                                  Mathf.Max(attackSkillData.FinalAnimationSpeedMultiplier, 0.01f);
            _autoEndSkillCoroutine = StartCoroutine(AutoEndSkillAfterDelay(finalDuration + 0.1f));
            return;
        }
        else
        {
            RPC_StopSkillAnimation();
            RPC_SpawnSkillHoldEndFeedback(GetSkillFeedbackPosition(), GetCurrentSkillForward());
        }

        EndActiveSkill(startCooldown: true, playHoldEndFeedback: false);
    }

    private void StartSkillCooldown(MeleeSkillData skillData)
    {
        if (skillData == null)
        {
            return;
        }

        float cooldownMultiplier = _playerCardSystem?.GetSkillCooldownDurationMultiplier() ?? 1f;
        SyncSkillCooldownStartTick.Value = TimeManager != null ? TimeManager.Tick : 0u;
        SyncSkillCooldownDuration.Value = Mathf.Max(0f, skillData.Cooldown * cooldownMultiplier);
    }

    /// <summary>
    /// 카드 페널티로 현재 스킬 쿨타임에 추가 시간을 더합니다.
    /// </summary>
    /// <param name="seconds">추가할 시간입니다.</param>
    public void AddSkillCooldownPenalty(float seconds)
    {
        if (!IsServerInitialized || seconds <= 0f)
        {
            return;
        }

        float nextDuration = SkillCooldownRemainingTime + seconds;
        SyncSkillCooldownStartTick.Value = TimeManager != null ? TimeManager.Tick : 0u;
        SyncSkillCooldownDuration.Value = Mathf.Max(0f, nextDuration);
    }

    /// <summary>
    /// 카드 효과로 현재 탄창을 예비 탄약에서 즉시 채웁니다.
    /// </summary>
    /// <returns>실제로 탄약을 이동해 현재 탄창을 채웠으면 true입니다.</returns>
    public bool TryRefillCurrentMagazineFromReserve()
    {
        if (!IsServerInitialized || _weaponData is not GunData gunData)
        {
            return false;
        }

        int ammoNeeded = Mathf.Max(0, gunData.MagazineSize - CurrentAmmo.Value);
        if (ammoNeeded <= 0)
        {
            return false;
        }

        int ammoToLoad = Mathf.Min(ammoNeeded, Mathf.Max(TotalAmmo.Value, 0));
        if (ammoToLoad <= 0)
        {
            return false;
        }

        CurrentAmmo.Value += ammoToLoad;
        TotalAmmo.Value -= ammoToLoad;
        return true;
    }

    private float ResolveHoldDuration(MeleeSkillData skillData)
    {
        if (skillData == null)
        {
            return 0.1f;
        }

        if (skillData.ActiveDuration > 0f)
        {
            return skillData.ActiveDuration;
        }

        return Mathf.Max(skillData.AnimationDuration, 0.1f);
    }

    private void PrepareAcceptedSkillActivation()
    {
        _skillActivationCounter++;
        _playerController?.CancelDashMovement();
        StopCoroutine(nameof(ResetAttackingState));
        IsAttacking.Value = false;
    }

    private void ResolveSkillTargeting(
        MeleeSkillData skillData,
        Vector3 requestedDirection,
        Vector3 requestedTargetPoint,
        bool hasRequestedTargetPoint,
        out Vector3 resolvedDirection,
        out Vector3 resolvedTargetPoint,
        out float resolvedTargetDistance,
        out bool hasResolvedTargetPoint)
    {
        resolvedDirection = FlattenDirection(requestedDirection);
        if (resolvedDirection.sqrMagnitude <= REFLECT_SEGMENT_EPSILON)
        {
            resolvedDirection = FlattenDirection(transform.forward);
        }

        if (resolvedDirection.sqrMagnitude <= REFLECT_SEGMENT_EPSILON)
        {
            resolvedDirection = Vector3.forward;
        }

        resolvedTargetPoint = Vector3.zero;
        resolvedTargetDistance = 0f;
        hasResolvedTargetPoint = false;

        if (skillData is not IPositionTargetedMeleeSkillData positionTargetedSkillData ||
            !positionTargetedSkillData.UsePositionTargeting)
        {
            return;
        }

        float maxDistance = Mathf.Max(positionTargetedSkillData.PositionTargetingMaxDistance, 0f);
        if (maxDistance <= 0f)
        {
            return;
        }

        float minDistance = Mathf.Clamp(positionTargetedSkillData.PositionTargetingMinDistance, 0f, maxDistance);
        Vector3 origin = _skillStartPosition.sqrMagnitude > 0.0001f
            ? _skillStartPosition
            : transform.position;
        Vector3 targetDirection = resolvedDirection;
        float requestedDistance = minDistance;

        if (hasRequestedTargetPoint)
        {
            Vector3 flatOffset = new(requestedTargetPoint.x - origin.x, 0f, requestedTargetPoint.z - origin.z);
            requestedDistance = flatOffset.magnitude;
            if (flatOffset.sqrMagnitude > REFLECT_SEGMENT_EPSILON)
            {
                targetDirection = flatOffset.normalized;
            }
        }
        else
        {
            requestedDistance = maxDistance;
        }

        resolvedTargetDistance = Mathf.Clamp(requestedDistance, minDistance, maxDistance);
        resolvedDirection = targetDirection.sqrMagnitude > REFLECT_SEGMENT_EPSILON
            ? targetDirection.normalized
            : resolvedDirection.normalized;
        resolvedTargetPoint = origin + resolvedDirection * resolvedTargetDistance;
        resolvedTargetPoint.y = origin.y;
        hasResolvedTargetPoint = true;
    }

    private Vector3 GetCurrentSkillForward()
    {
        Vector3 forward = transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude > 0.01f)
        {
            return forward.normalized;
        }

        return _skillDirection.sqrMagnitude > 0.01f ? _skillDirection.normalized : Vector3.forward;
    }

    private Vector3 GetSkillFeedbackPosition()
    {
        return _aimVisualizer?.AimPoint?.position
            ?? transform.position + Vector3.up * 1.5f + GetCurrentSkillForward();
    }

    private void SpawnSkillAimEffectIfConfigured(MeleeSkillData skillData, Vector3 direction)
    {
        if (skillData == null || skillData.AimEffectPrefab == null)
        {
            return;
        }

        Vector3 effectDirection = FlattenDirection(direction);
        if (effectDirection.sqrMagnitude <= REFLECT_SEGMENT_EPSILON)
        {
            effectDirection = GetCurrentSkillForward();
        }

        RPC_SpawnSkillAimEffect(GetSkillAimEffectPosition(skillData, effectDirection), effectDirection);
    }

    private Vector3 GetSkillAimEffectPosition(MeleeSkillData skillData, Vector3 direction)
    {
        Vector3 flatDirection = FlattenDirection(direction);
        if (flatDirection.sqrMagnitude <= REFLECT_SEGMENT_EPSILON)
        {
            flatDirection = GetCurrentSkillForward();
        }

        Vector3 origin = _skillStartPosition.sqrMagnitude > 0.0001f
            ? _skillStartPosition
            : transform.position;
        Vector3 basePosition = origin + Vector3.up * 1.5f;

        if (_hasSkillTargetPoint &&
            skillData is IPositionTargetedMeleeSkillData positionTargetedSkillData &&
            positionTargetedSkillData.UsePositionTargeting)
        {
            return _skillTargetPoint + Vector3.up * 1.5f;
        }

        if (skillData is MeleeAttackSkillData attackSkillData &&
            attackSkillData.UseCircularAimIndicator)
        {
            return basePosition + flatDirection * attackSkillData.ForwardDistance;
        }

        if (skillData is IMeleeMovementSkillData movementSkillData)
        {
            return basePosition + flatDirection * movementSkillData.ForwardDistance;
        }

        return GetSkillFeedbackPosition();
    }

    /// <summary>
    /// 애니메이션 이벤트에서 호출 (스킬 전진 시작 시점)
    /// 선딤 후 전진을 시작할 프레임에 이 이벤트를 추가하세요.
    /// </summary>
    public void OnAnimationEvent_SkillMoveStart()
    {

        if (!IsOwner)
        {
            return;
        }

        if (AreSkillAnimationEventsBlocked())
        {
            return;
        }

        var playerController = GetComponentInParent<PlayerController>();

        if (_localSkillMovementStartQueued)
        {
            return;
        }

        // Owner 측 CSP 예측: 애니메이션 이벤트를 직접 이동 상태로 쓰지 않고 다음 Replicate 입력에 포함합니다.
        // Reconcile 이후 Replay가 같은 Tick의 SkillMoveStart를 재현해야 빠른 스킬 이동이 취소되지 않습니다.
        if (TryResolveMovementSkillDataForClientPrediction(out IMeleeMovementSkillData movementSkillData, out _))
        {
            Vector3 predictedDirection = ResolvePredictedSkillDirection(playerController, out _);
            float predictedDistance = ResolvePredictedSkillMoveDistance(movementSkillData);
            if (playerController != null &&
                playerController.QueueSkillMovement(predictedDirection, predictedDistance, movementSkillData.MoveDuration))
            {
                _localSkillMovementStartQueued = true;
            }

            ClearLocalSkillPredictionDirection();
        }
        else
        {
            ClearLocalSkillPredictionDirection();
        }
    }

    private string GetActiveSkillDebugName()
    {
        return _activeSkillData != null ? _activeSkillData.name : "null";
    }

    private bool TryResolveMovementSkillDataForClientPrediction(
        out IMeleeMovementSkillData movementSkillData,
        out string skillSource)
    {
        if (_activeSkillData is IMeleeMovementSkillData activeMovementSkillData)
        {
            movementSkillData = activeMovementSkillData;
            skillSource = "ActiveSkillData";
            return true;
        }

        if (_weaponData is MeleeWeaponData meleeData &&
            meleeData.HasSkill &&
            meleeData.SkillData is IMeleeMovementSkillData currentWeaponMovementSkillData)
        {
            movementSkillData = currentWeaponMovementSkillData;
            skillSource = "CurrentWeaponSkill";
            return true;
        }

        movementSkillData = null;
        skillSource = "None";
        return false;
    }

    private float ResolvePredictedSkillMoveDistance(IMeleeMovementSkillData movementSkillData)
    {
        if (_hasPredictedSkillMoveDistance)
        {
            return Mathf.Max(_predictedSkillMoveDistance, 0f);
        }

        return Mathf.Max(movementSkillData.ForwardDistance, 0f);
    }

    private Vector3 ResolvePredictedSkillDirection(PlayerController playerController, out string directionSource)
    {
        Vector3 direction = FlattenDirection(_skillDirection);
        if (direction.sqrMagnitude > REFLECT_SEGMENT_EPSILON)
        {
            directionSource = "ActiveSkillDirection";
            return direction;
        }

        if (_hasPredictedSkillDirection)
        {
            direction = FlattenDirection(_predictedSkillDirection);
            if (direction.sqrMagnitude > REFLECT_SEGMENT_EPSILON)
            {
                directionSource = "CachedLocalSkillInput";
                return direction;
            }
        }

        PlayerInputHandler inputHandler = GetComponent<PlayerInputHandler>();
        if (inputHandler != null)
        {
            direction = FlattenDirection(inputHandler.GetMobileSkillAimDirection());
            if (direction.sqrMagnitude > REFLECT_SEGMENT_EPSILON)
            {
                directionSource = "MobileSkillInput";
                return direction;
            }
        }

        if (_aimVisualizer != null)
        {
            direction = FlattenDirection(_aimVisualizer.GetAimDirection());
            if (direction.sqrMagnitude > REFLECT_SEGMENT_EPSILON)
            {
                directionSource = "AimVisualizer";
                return direction;
            }
        }

        if (playerController != null)
        {
            direction = FlattenDirection(playerController.MoveDirection);
            if (direction.sqrMagnitude > REFLECT_SEGMENT_EPSILON)
            {
                directionSource = "PlayerMoveDirection";
                return direction;
            }
        }

        direction = FlattenDirection(transform.forward);
        if (direction.sqrMagnitude > REFLECT_SEGMENT_EPSILON)
        {
            directionSource = "TransformForward";
            return direction;
        }

        directionSource = "Vector3ForwardFallback";
        return Vector3.forward;
    }

    private void ClearLocalSkillPredictionDirection()
    {
        _predictedSkillDirection = Vector3.zero;
        _hasPredictedSkillDirection = false;
        _predictedSkillMoveDistance = 0f;
        _hasPredictedSkillMoveDistance = false;
    }

    /// <summary>
    /// 애니메이션 이벤트에서 호출 (스킬 히트 시점)
    /// </summary>
    public void OnAnimationEvent_SkillHit()
    {
        if (!IsOwner) return;
        if (AreSkillAnimationEventsBlocked()) return;
        ServerRpc_SkillHit();
    }

    [ServerRpc]
    private void ServerRpc_SkillHit()
    {
        if (_isWeaponDisabledByUsable || AreSkillAnimationEventsBlocked()) return;

        // 스킬이 활성화 상태일 때만 히트 처리
        if (!IsUsingSkill.Value || _activeSkillData == null) return;
        if (_isFinalSkillHitPending)
        {
            if (_finalSkillHitConsumed || _activeSkillData is not MeleeAttackSkillData finalSkillData)
            {
                return;
            }

            _finalSkillHitConsumed = true;
            Vector3 finalDirection = _skillDirection.sqrMagnitude > 0.01f
                ? _skillDirection
                : GetCurrentSkillForward();
            ExecuteFinalSkillSweepHit(finalSkillData, finalDirection);
            return;
        }

        if (_activeSkillData is not IMeleeHitSkillData hitSkillData) return;
        Vector3 hitDirection = _isHoldSkillActive ? GetCurrentSkillForward() : _skillDirection;
        ExecuteSkillHit(hitSkillData, hitDirection, hitSkillData.DamageMultiplier, useFinalFeedback: false);
    }

    /// <summary>
    /// 애니메이션 이벤트에서 호출 (스킬 종료 시점)
    /// </summary>
    public void OnAnimationEvent_SkillEnd()
    {
        if (!IsOwner) return;
        _localSkillMovementStartQueued = false;
        ClearLocalSkillPredictionDirection();
        ServerRpc_SkillEnd();
    }

    [ServerRpc]
    private void ServerRpc_SkillEnd()
    {
        if (_isHoldSkillActive)
        {
            return;
        }

        if (ActiveReflectSkillData != null &&
            _activeSkillData != null &&
            _activeSkillData.ActiveDuration > 0f)
        {
            // 반사 스킬은 애니메이션 이벤트가 아니라 확정 지속시간으로 종료합니다.
            return;
        }

        if (ShouldIgnoreSkillEndAnimationEvent())
        {
            return;
        }

        if (_autoEndSkillCoroutine != null)
        {
            StopCoroutine(_autoEndSkillCoroutine);
            _autoEndSkillCoroutine = null;
        }

        EndActiveSkill(startCooldown: false, playHoldEndFeedback: false);
    }

    private bool ShouldIgnoreSkillEndAnimationEvent()
    {
        if (_activeSkillData is not IMeleeMovementSkillData)
        {
            return false;
        }

        if (_playerController != null && _playerController.IsSkillMoving)
        {
            return true;
        }

        return !_skillMovementStartConsumed;
    }

    /// <summary>
    /// 홀드형 스킬의 마지막 타격을 전방 돌진 경로 전체에 적용합니다.
    /// </summary>
    /// <param name="skillData">마지막 타격을 수행할 스킬 데이터입니다.</param>
    /// <param name="direction">마지막 타격 진행 방향입니다.</param>
    private void ExecuteFinalSkillSweepHit(MeleeAttackSkillData skillData, Vector3 direction)
    {
        Vector3 normalizedDirection = FlattenDirection(direction);
        if (normalizedDirection.sqrMagnitude <= REFLECT_SEGMENT_EPSILON)
        {
            normalizedDirection = GetCurrentSkillForward();
        }

        normalizedDirection = normalizedDirection.sqrMagnitude > REFLECT_SEGMENT_EPSILON
            ? normalizedDirection.normalized
            : Vector3.forward;

        Vector3 startPosition = _hasFinalSkillStartPosition
            ? _finalSkillStartPosition
            : transform.position;
        float sweepDistance = Mathf.Max(skillData.FinalForwardDistance, 0f);
        float attackRadius = Mathf.Max(skillData.AttackRadius, 0f);
        Vector3 capsuleStart = startPosition + Vector3.up * 1.5f;
        Vector3 capsuleEnd = capsuleStart + normalizedDirection * sweepDistance;
        int hitMask = ResolveDamageableHitMask(skillData.HitLayers.value);
        Collider[] hits = sweepDistance > REFLECT_SEGMENT_EPSILON
            ? Physics.OverlapCapsule(capsuleStart, capsuleEnd, attackRadius, hitMask)
            : Physics.OverlapSphere(capsuleStart, attackRadius, hitMask);
        HashSet<IDamageable> damagedTargets = new();
        DamageReactionData reactionData = ResolveSkillHitReactionData(skillData, useFinalFeedback: true);
        StatusEffectConfig statusEffect = skillData.FinalStatusEffect;

        foreach (Collider hit in hits)
        {
            if (hit == null || hit.transform == transform || hit.transform.IsChildOf(transform))
            {
                continue;
            }

            if (!TryResolveFinalSweepHitPoint(
                    hit,
                    startPosition,
                    normalizedDirection,
                    sweepDistance,
                    attackRadius,
                    out Vector3 hitPoint,
                    out Vector3 hitNormal))
            {
                continue;
            }

            IDamageable damageable = hit.GetComponent<IDamageable>();
            if (damageable == null || !damageable.IsAlive || damagedTargets.Contains(damageable))
            {
                continue;
            }

            damagedTargets.Add(damageable);

            float damage = GetFinalDamage() * Mathf.Max(skillData.FinalDamageMultiplier, 0f);
            CombatDamageUtility.ApplyDamage(damageable, damage, Owner, ResolveOwnerCombat(), hitPoint, reactionData);
            _skillHitCounter++;
            _skillDamageTotal += damage;
            ApplyMeleeStatusEffect(hit, statusEffect);

            Vector3 effectNormal = hitNormal.sqrMagnitude > REFLECT_SEGMENT_EPSILON
                ? hitNormal
                : -normalizedDirection;
            RPC_SpawnSkillFinalHitEffect(hitPoint, effectNormal);
        }

        RPC_SpawnSkillHoldEndFeedback(GetSkillFeedbackPosition(), normalizedDirection);
    }

    private bool TryResolveFinalSweepHitPoint(
        Collider hitCollider,
        Vector3 startPosition,
        Vector3 direction,
        float sweepDistance,
        float attackRadius,
        out Vector3 hitPoint,
        out Vector3 hitNormal)
    {
        hitPoint = Vector3.zero;
        hitNormal = -direction;

        if (hitCollider == null)
        {
            return false;
        }

        Vector3 flatCenterOffset = hitCollider.bounds.center - startPosition;
        flatCenterOffset.y = 0f;
        float centerProjection = Vector3.Dot(flatCenterOffset, direction);
        float centerLineProjection = Mathf.Clamp(centerProjection, 0f, sweepDistance);
        Vector3 centerLinePoint = startPosition + direction * centerLineProjection + Vector3.up * 1.5f;
        hitPoint = hitCollider.ClosestPoint(centerLinePoint);

        Vector3 flatHitOffset = hitPoint - startPosition;
        flatHitOffset.y = 0f;
        float hitProjection = Vector3.Dot(flatHitOffset, direction);
        if (hitProjection < -0.05f || hitProjection > sweepDistance + attackRadius)
        {
            return false;
        }

        float lineProjection = Mathf.Clamp(hitProjection, 0f, sweepDistance);
        Vector3 lateralOffset = flatHitOffset - direction * lineProjection;
        float allowedRadius = attackRadius + 0.05f;
        if (lateralOffset.sqrMagnitude > allowedRadius * allowedRadius)
        {
            return false;
        }

        Vector3 closestLinePoint = startPosition + direction * lineProjection + Vector3.up * 1.5f;
        Vector3 normal = hitPoint - closestLinePoint;
        hitNormal = normal.sqrMagnitude > REFLECT_SEGMENT_EPSILON
            ? normal.normalized
            : -direction;
        return true;
    }

    /// <summary>
    /// 스킬 히트 판정 (스킬 전용 히트박스 사용)
    /// </summary>
    private void ExecuteSkillHit(IMeleeHitSkillData skillData, Vector3 direction, float damageMultiplier, bool useFinalFeedback)
    {
        Vector3 normalizedDirection = direction.sqrMagnitude > 0.01f
            ? direction.normalized
            : GetCurrentSkillForward();
        bool useForwardAnchor = _activeSkillData != null && _activeSkillData.ActivationMode == SkillActivationMode.Hold;
        MeleeAttackSkillData circularAttackSkillData = _activeSkillData as MeleeAttackSkillData;
        bool useCircularEndpoint = circularAttackSkillData != null &&
                                   circularAttackSkillData.UseCircularAimIndicator;
        Vector3 attackPos;
        if (useCircularEndpoint &&
            _hasSkillTargetPoint &&
            _activeSkillData is IPositionTargetedMeleeSkillData positionTargetedSkillData &&
            positionTargetedSkillData.UsePositionTargeting)
        {
            attackPos = _skillTargetPoint + Vector3.up * 1.5f;
        }
        else if (useCircularEndpoint)
        {
            Vector3 origin = _skillStartPosition.sqrMagnitude > 0.0001f
                ? _skillStartPosition
                : transform.position;
            attackPos = origin + Vector3.up * 1.5f + normalizedDirection * circularAttackSkillData.ForwardDistance;
        }
        else if (useForwardAnchor)
        {
            attackPos = transform.position + Vector3.up * 1.5f + normalizedDirection * (skillData.AttackRadius * 0.5f);
        }
        else
        {
            attackPos = _aimVisualizer?.AimPoint?.position ?? transform.position + Vector3.up * 1.5f;
        }

        // 스킬 전용 반경/레이어에 설치물 피격 레이어를 더해 서버 판정체도 공격 대상으로 포함합니다.
        Collider[] hits = Physics.OverlapSphere(attackPos, skillData.AttackRadius, ResolveDamageableHitMask(skillData.HitLayers.value));
        float halfAngle = skillData.AttackAngle / 2f;
        DamageReactionData reactionData = ResolveSkillHitReactionData(skillData, useFinalFeedback);
        StatusEffectConfig statusEffect = ResolveSkillStatusEffect(skillData, useFinalFeedback);

        foreach (var hit in hits)
        {
            if (hit.transform == transform || hit.transform.IsChildOf(transform)) continue;

            Vector3 hitPoint = hit.ClosestPoint(attackPos);
            Vector3 toTarget = (hitPoint - attackPos).normalized;
            float angle = Vector3.Angle(normalizedDirection, toTarget);

            // 360도면 각도 체크 스킵
            if (!useCircularEndpoint && skillData.AttackAngle < 360f && angle > halfAngle) continue;

            var damageable = hit.GetComponent<IDamageable>();
            if (damageable != null && damageable.IsAlive)
            {
                // 카드 강화 등이 포함된 최종 데미지 기준
                float damage = GetFinalDamage() * Mathf.Max(damageMultiplier, 0f);
                CombatDamageUtility.ApplyDamage(damageable, damage, Owner, ResolveOwnerCombat(), hitPoint, reactionData);
                _skillHitCounter++;
                _skillDamageTotal += damage;
                ApplyMeleeStatusEffect(hit, statusEffect);

                if (useFinalFeedback)
                {
                    RPC_SpawnSkillFinalHitEffect(hitPoint, -toTarget);
                }
                else
                {
                    // 스킬 전용 히트 이펙트 사용
                    RPC_SpawnSkillHitEffect(hitPoint, -toTarget);
                }
            }
        }

        if (useFinalFeedback)
        {
            RPC_SpawnSkillHoldEndFeedback(GetSkillFeedbackPosition(), direction);
        }
    }

    private DamageReactionData ResolveSkillHitReactionData(IMeleeHitSkillData skillData, bool useFinalFeedback)
    {
        if (useFinalFeedback && _activeSkillData is MeleeAttackSkillData attackSkillData)
        {
            return attackSkillData.FinalHitReaction?.ToReactionData() ?? DamageReactionData.Default;
        }

        return skillData?.HitReaction?.ToReactionData() ?? DamageReactionData.Default;
    }

    private StatusEffectConfig ResolveSkillStatusEffect(IMeleeHitSkillData skillData, bool useFinalFeedback)
    {
        if (useFinalFeedback && _activeSkillData is MeleeAttackSkillData attackSkillData)
        {
            return attackSkillData.FinalStatusEffect;
        }

        return skillData?.StatusEffect;
    }

    private void ApplyMeleeStatusEffect(Collider hitCollider, StatusEffectConfig statusEffect)
    {
        if (!GameStateGate.CanProcessCombat() ||
            hitCollider == null ||
            statusEffect == null ||
            statusEffect.EffectType == StatusEffectType.None ||
            statusEffect.Duration <= 0f)
        {
            return;
        }

        PlayerController playerController = hitCollider.GetComponentInParent<PlayerController>();
        if (playerController != null)
        {
            ApplyStatusEffectToPlayer(playerController, statusEffect);
            return;
        }

        MobAI mobAI = hitCollider.GetComponentInParent<MobAI>();
        if (mobAI != null)
        {
            ApplyStatusEffectToMob(mobAI, statusEffect);
        }
    }

    private static void ApplyStatusEffectToPlayer(PlayerController playerController, StatusEffectConfig statusEffect)
    {
        switch (statusEffect.EffectType)
        {
            case StatusEffectType.AntiGravity:
                playerController.ApplyAntiGravityEffect(statusEffect.Duration, statusEffect.Magnitude);
                break;
            case StatusEffectType.Stun:
                playerController.ApplyStunEffect(statusEffect.Duration, statusEffect.ReapplyCooldown);
                break;
            case StatusEffectType.Slow:
                playerController.ApplySlowEffect(statusEffect.Duration, statusEffect.Magnitude);
                break;
        }
    }

    private static void ApplyStatusEffectToMob(MobAI mobAI, StatusEffectConfig statusEffect)
    {
        switch (statusEffect.EffectType)
        {
            case StatusEffectType.AntiGravity:
                mobAI.ApplyAntiGravityEffect(statusEffect.Duration, statusEffect.Magnitude);
                break;
            case StatusEffectType.Stun:
                mobAI.ApplyStunEffect(statusEffect.Duration, statusEffect.ReapplyCooldown);
                break;
            case StatusEffectType.Slow:
                mobAI.ApplySlowEffect(statusEffect.Duration, statusEffect.Magnitude);
                break;
        }
    }

    [ObserversRpc]
    private void RPC_SpawnSkillHitEffect(Vector3 position, Vector3 normal)
    {
        if (_weaponData is not MeleeWeaponData meleeData ||
            !meleeData.HasSkill ||
            meleeData.SkillData is not IMeleeHitSkillData hitSkillData)
        {
            return;
        }

        var hitEffectPrefab = hitSkillData.SkillHitEffectPrefab;
        AudioManager.Instance?.PlayWorldOneShot(hitSkillData.HitAudioCue, position);

        if (hitEffectPrefab == null) return;

        GameObject hitEffect = Instantiate(hitEffectPrefab, position, Quaternion.LookRotation(normal));
        Destroy(hitEffect, 1f);
    }

    [ObserversRpc]
    private void RPC_SpawnSkillFinalHitEffect(Vector3 position, Vector3 normal)
    {
        if (_weaponData is not MeleeWeaponData meleeData ||
            !meleeData.HasSkill ||
            meleeData.SkillData is not MeleeAttackSkillData attackSkillData)
        {
            return;
        }

        GameObject hitEffectPrefab = attackSkillData.FinalHitEffectPrefab;
        AudioManager.Instance?.PlayWorldOneShot(attackSkillData.FinalHitAudioCue, position);

        if (hitEffectPrefab == null)
        {
            return;
        }

        GameObject hitEffect = Instantiate(hitEffectPrefab, position, Quaternion.LookRotation(normal));
        Destroy(hitEffect, 1f);
    }

    [ObserversRpc]
    private void RPC_SpawnSkillVFX(Vector3 direction)
    {
        if (_weaponData is not MeleeWeaponData meleeData || !meleeData.HasSkill) return;
        var vfxPrefab = meleeData.SkillData.SkillVFXPrefab;

        Vector3 pos = transform.position + Vector3.up * 1f;
        Quaternion rot = Quaternion.LookRotation(direction);
        AudioManager.Instance?.PlayAttachedOneShot(meleeData.SkillData.CastAudioCue, transform, Vector3.up);

        if (vfxPrefab == null) return;

        GameObject vfx = InstantiateAttachedPlayerVfx(vfxPrefab, pos, rot);
        Destroy(vfx, meleeData.SkillData.VFXDuration);
    }

    [ObserversRpc]
    private void RPC_SpawnSkillAimEffect(Vector3 position, Vector3 direction)
    {
        if (_weaponData is not MeleeWeaponData meleeData || !meleeData.HasSkill)
        {
            return;
        }

        MeleeSkillData skillData = meleeData.SkillData;
        if (skillData == null || skillData.AimEffectPrefab == null)
        {
            return;
        }

        Vector3 safeDirection = direction.sqrMagnitude > 0.0001f
            ? direction.normalized
            : GetCurrentSkillForward();
        Quaternion rotation = safeDirection.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(safeDirection)
            : Quaternion.identity;
        GameObject effect = Instantiate(skillData.AimEffectPrefab, position, rotation);
        Destroy(effect, Mathf.Max(skillData.AimEffectDuration, 0.1f));
    }

    [ObserversRpc]
    private void RPC_StartSkillHoldFeedback(Vector3 direction)
    {
        if (_weaponData is not MeleeWeaponData meleeData || !meleeData.HasSkill) return;

        StopLocalSkillHoldFeedback();

        MeleeSkillData skillData = meleeData.SkillData;
        Vector3 pos = transform.position + Vector3.up;
        Quaternion rot = direction.sqrMagnitude > 0.01f
            ? Quaternion.LookRotation(direction.normalized)
            : transform.rotation;

        AudioManager.Instance?.PlayAttachedOneShot(skillData.CastAudioCue, transform, Vector3.up);

        if (skillData.SkillVFXPrefab != null)
        {
            _activeSkillHoldVfxInstance = InstantiateAttachedPlayerVfx(skillData.SkillVFXPrefab, pos, rot);
        }

        _activeSkillHoldAudioSource = AudioManager.Instance?.PlayAttached(skillData.HoldLoopAudioCue, transform, Vector3.up);
    }

    [ObserversRpc]
    private void RPC_StopSkillHoldFeedback()
    {
        StopLocalSkillHoldFeedback();
    }

    [ObserversRpc]
    private void RPC_StopSkillAnimation()
    {
        _animationController?.StopSkillAnimation();
    }

    private PlayerCombat ResolveOwnerCombat()
    {
        if (_ownerCombat == null)
        {
            _ownerCombat = GetComponent<PlayerCombat>();
        }

        return _ownerCombat;
    }

    private bool ShouldUseServerOwnedMeleeHitFallback()
    {
        return IsServerInitialized && ShouldAllowOwnerlessDamage();
    }

    private bool ShouldAllowOwnerlessDamage()
    {
        return Owner == null || !Owner.IsValid;
    }

    private Transform ResolvePlayerVisualAnchor()
    {
        return PlayerVisualAnchorUtility.Resolve(transform);
    }

    private GameObject InstantiateAttachedPlayerVfx(GameObject prefab, Vector3 worldPosition, Quaternion worldRotation)
    {
        GameObject instance = Instantiate(prefab, worldPosition, worldRotation);
        Transform anchor = ResolvePlayerVisualAnchor();
        if (anchor != null)
        {
            instance.transform.SetParent(anchor, true);
        }

        return instance;
    }

    [ObserversRpc]
    private void RPC_SpawnSkillHoldEndFeedback(Vector3 position, Vector3 direction)
    {
        if (_weaponData is not MeleeWeaponData meleeData || !meleeData.HasSkill) return;

        MeleeSkillData skillData = meleeData.SkillData;
        AudioManager.Instance?.PlayWorldOneShot(skillData.HoldEndAudioCue, position);

        if (skillData.HoldEndVFXPrefab == null)
        {
            return;
        }

        Quaternion rotation = direction.sqrMagnitude > 0.01f
            ? Quaternion.LookRotation(direction.normalized)
            : Quaternion.identity;
        GameObject vfx = Instantiate(skillData.HoldEndVFXPrefab, position, rotation);
        Destroy(vfx, Mathf.Max(skillData.VFXDuration, 1f));
    }

    private void StopLocalSkillHoldFeedback()
    {
        if (_activeSkillHoldVfxInstance != null)
        {
            Destroy(_activeSkillHoldVfxInstance);
            _activeSkillHoldVfxInstance = null;
        }

        if (_activeSkillHoldAudioSource != null)
        {
            AudioManager.Instance?.StopPlayback(_activeSkillHoldAudioSource);
            _activeSkillHoldAudioSource = null;
        }
    }

    /// <summary>
    /// 스킬 강제 중단 (피격 등)
    /// </summary>
    public void InterruptSkill()
    {
        if (!IsServerInitialized) return;

        EndActiveSkill(startCooldown: true, playHoldEndFeedback: true);
    }

    /// <summary>
    /// 발사체 이동 세그먼트가 현재 전방 반사영역을 통과하는지 검사합니다.
    /// </summary>
    public bool TryReflectProjectileSegment(
        Projectile projectile,
        Vector3 segmentStart,
        Vector3 segmentEnd,
        float maxSegmentT,
        out ProjectileReflectionResult result)
    {
        result = default;
        IProjectileReflectSkillData reflectSkillData = ActiveReflectSkillData;
        if (reflectSkillData == null || projectile == null || !projectile.CanBeReflected())
        {
            return false;
        }

        if (!ContainsLayer(reflectSkillData.ReflectableLayers, projectile.gameObject.layer))
        {
            return false;
        }

        NetworkConnection projectileOwner = projectile.OwnerConnection.Value;
        if (projectileOwner != null && projectileOwner == Owner)
        {
            return false;
        }

        // TODO: 팀전 도입 시 projectileOwner와 Owner의 팀이 같으면 반사하지 않도록 확장합니다.
        Vector3 reflectForward = GetCurrentReflectForward();
        Vector3 travelDirection = FlattenDirection(projectile.GetTravelDirection());
        if (reflectForward.sqrMagnitude <= REFLECT_SEGMENT_EPSILON ||
            travelDirection.sqrMagnitude <= REFLECT_SEGMENT_EPSILON)
        {
            return false;
        }

        float incomingAngle = Vector3.Angle(reflectForward, -travelDirection);
        if (incomingAngle > reflectSkillData.ReflectIncomingAngle * 0.5f)
        {
            return false;
        }

        if (!TryIntersectReflectBox(
                segmentStart,
                segmentEnd,
                reflectForward,
                reflectSkillData,
                Mathf.Clamp01(maxSegmentT),
                out float segmentT,
                out Vector3 reflectPoint))
        {
            return false;
        }

        result = new ProjectileReflectionResult
        {
            Reflector = this,
            Owner = Owner,
            OwnerCombat = ResolveOwnerCombat(),
            Direction = reflectForward,
            ReflectPoint = reflectPoint,
            ReflectNormal = -travelDirection,
            SegmentT = segmentT,
            DamageMultiplier = reflectSkillData.ReflectDamageMultiplier,
            SpeedMultiplier = reflectSkillData.ReflectSpeedMultiplier,
            BallisticSpeedMultiplier = reflectSkillData.ReflectBallisticSpeedMultiplier,
            MaxRangeOverride = reflectSkillData.ReflectedMaxRange
        };

        return true;
    }

    /// <summary>
    /// 반사 성공 피드백을 모든 관찰자에게 재생합니다.
    /// </summary>
    public void NotifyProjectileReflected(Vector3 position, Vector3 direction)
    {
        if (!IsServerInitialized)
        {
            return;
        }

        _projectileReflectCounter++;
        RPC_SpawnProjectileReflectEffect(position, direction);
    }

    /// <summary>
    /// 반사한 발사체가 상대 플레이어에게 유효 피해를 줬음을 서버 보상 카운터에 기록합니다.
    /// </summary>
    /// <param name="targetCombat">피해를 받은 플레이어 전투 컴포넌트입니다.</param>
    /// <param name="appliedDamage">실제로 감소한 유효 HP입니다.</param>
    public void NotifyReflectedProjectileHit(PlayerCombat targetCombat, float appliedDamage)
    {
        if (!IsServerInitialized || targetCombat == null || appliedDamage <= 0f)
        {
            return;
        }

        if (targetCombat.gameObject == gameObject || targetCombat.transform.IsChildOf(transform))
        {
            return;
        }

        _reflectedProjectileHitCounter++;
        _reflectedProjectileDamageTotal += Mathf.Max(appliedDamage, 0f);
    }

    private void EndActiveSkill(bool startCooldown = false, bool playHoldEndFeedback = true)
    {
        MeleeSkillData endingSkillData = _activeSkillData;

        if (ActiveReflectSkillData != null)
        {
            ProjectileReflectionRegistry.Unregister(this);
        }

        if (_isHoldSkillActive)
        {
            _isHoldSkillActive = false;
            _playerController?.StopControlledSkillMovement();
            RPC_StopSkillHoldFeedback();
            RPC_StopSkillAnimation();

            if (playHoldEndFeedback)
            {
                RPC_SpawnSkillHoldEndFeedback(GetSkillFeedbackPosition(), GetCurrentSkillForward());
            }
        }

        if (startCooldown && endingSkillData != null)
        {
            StartSkillCooldown(endingSkillData);
        }

        IsUsingSkill.Value = false;
        _activeSkillData = null;
        _skillDirection = Vector3.zero;
        ClearLocalSkillPredictionDirection();
        _skillMovementStartConsumed = false;
        _localSkillMovementStartQueued = false;
        _skillStartPosition = Vector3.zero;
        _skillTargetPoint = Vector3.zero;
        _skillTargetDistance = 0f;
        _hasSkillTargetPoint = false;
        _finalSkillStartPosition = Vector3.zero;
        _hasFinalSkillStartPosition = false;
        _isFinalSkillHitPending = false;
        _finalSkillHitConsumed = false;
        _holdSkillEndTime = 0f;
    }

    private void DrawReflectAreaGizmo(bool requireActiveSkill)
    {
        if (!_drawReflectAreaGizmo)
        {
            return;
        }

        IProjectileReflectSkillData reflectSkillData = GetReflectSkillDataForGizmo();
        if (reflectSkillData == null)
        {
            return;
        }

        if (requireActiveSkill && !IsProjectileReflectionActive)
        {
            return;
        }

        Vector3 reflectForward = GetCurrentReflectForward();
        if (reflectForward.sqrMagnitude <= REFLECT_SEGMENT_EPSILON)
        {
            return;
        }

        float distance = reflectSkillData.ReflectDistance;
        float width = reflectSkillData.ReflectWidth;
        float height = reflectSkillData.ReflectHeight;
        float offset = reflectSkillData.ReflectForwardOffset;
        Vector3 center = transform.position
            + Vector3.up * (height * 0.5f)
            + reflectForward * (offset + distance * 0.5f);

        Color previousColor = Gizmos.color;
        Matrix4x4 previousMatrix = Gizmos.matrix;
        Color wireColor = _reflectAreaGizmoColor;
        wireColor.a = requireActiveSkill ? 0.85f : 0.35f;

        Gizmos.color = wireColor;
        Gizmos.matrix = Matrix4x4.TRS(center, Quaternion.LookRotation(reflectForward, Vector3.up), Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(width, height, distance));

        Color fillColor = wireColor;
        fillColor.a *= 0.25f;
        Gizmos.color = fillColor;
        Gizmos.DrawCube(Vector3.zero, new Vector3(width, height, distance));

        Gizmos.matrix = previousMatrix;
        Gizmos.color = previousColor;
    }

    private IProjectileReflectSkillData GetReflectSkillDataForGizmo()
    {
        if (ActiveReflectSkillData != null)
        {
            return ActiveReflectSkillData;
        }

        if (_weaponData is MeleeWeaponData meleeData &&
            meleeData.HasSkill &&
            meleeData.SkillData is IProjectileReflectSkillData reflectSkillData)
        {
            return reflectSkillData;
        }

        return null;
    }

    private Vector3 GetCurrentReflectForward()
    {
        Vector3 forward = FlattenDirection(transform.forward);
        if (forward.sqrMagnitude > REFLECT_SEGMENT_EPSILON)
        {
            return forward;
        }

        PlayerController playerController = GetComponent<PlayerController>();
        if (playerController != null)
        {
            forward = FlattenDirection(playerController.MoveDirection);
            if (forward.sqrMagnitude > REFLECT_SEGMENT_EPSILON)
            {
                return forward;
            }
        }

        return Vector3.forward;
    }

    private bool TryIntersectReflectBox(
        Vector3 segmentStart,
        Vector3 segmentEnd,
        Vector3 reflectForward,
        IProjectileReflectSkillData reflectSkillData,
        float maxSegmentT,
        out float segmentT,
        out Vector3 reflectPoint)
    {
        segmentT = 0f;
        reflectPoint = segmentStart;

        Vector3 segmentDelta = segmentEnd - segmentStart;
        if (segmentDelta.sqrMagnitude <= REFLECT_SEGMENT_EPSILON)
        {
            return false;
        }

        Vector3 forward = FlattenDirection(reflectForward);
        if (forward.sqrMagnitude <= REFLECT_SEGMENT_EPSILON)
        {
            return false;
        }

        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        Vector3 up = Vector3.up;
        float distance = reflectSkillData.ReflectDistance;
        float width = reflectSkillData.ReflectWidth;
        float height = reflectSkillData.ReflectHeight;
        float offset = reflectSkillData.ReflectForwardOffset;
        Vector3 center = transform.position
            + up * (height * 0.5f)
            + forward * (offset + distance * 0.5f);
        Vector3 halfExtents = new(width * 0.5f, height * 0.5f, distance * 0.5f);

        Vector3 localStart = ToReflectLocal(segmentStart, center, right, up, forward);
        Vector3 localEnd = ToReflectLocal(segmentEnd, center, right, up, forward);
        Vector3 localDelta = localEnd - localStart;

        if (!TryClipSegmentToBoxAxis(localStart.x, localDelta.x, -halfExtents.x, halfExtents.x, ref segmentT, ref maxSegmentT) ||
            !TryClipSegmentToBoxAxis(localStart.y, localDelta.y, -halfExtents.y, halfExtents.y, ref segmentT, ref maxSegmentT) ||
            !TryClipSegmentToBoxAxis(localStart.z, localDelta.z, -halfExtents.z, halfExtents.z, ref segmentT, ref maxSegmentT))
        {
            return false;
        }

        if (segmentT < 0f || segmentT > maxSegmentT)
        {
            return false;
        }

        reflectPoint = Vector3.Lerp(segmentStart, segmentEnd, segmentT);
        return true;
    }

    private static bool TryClipSegmentToBoxAxis(
        float start,
        float delta,
        float min,
        float max,
        ref float enterT,
        ref float exitT)
    {
        if (Mathf.Abs(delta) <= REFLECT_SEGMENT_EPSILON)
        {
            return start >= min && start <= max;
        }

        float invDelta = 1f / delta;
        float t1 = (min - start) * invDelta;
        float t2 = (max - start) * invDelta;
        if (t1 > t2)
        {
            float temp = t1;
            t1 = t2;
            t2 = temp;
        }

        enterT = Mathf.Max(enterT, t1);
        exitT = Mathf.Min(exitT, t2);
        return enterT <= exitT;
    }

    private static Vector3 ToReflectLocal(Vector3 worldPoint, Vector3 center, Vector3 right, Vector3 up, Vector3 forward)
    {
        Vector3 offset = worldPoint - center;
        return new Vector3(
            Vector3.Dot(offset, right),
            Vector3.Dot(offset, up),
            Vector3.Dot(offset, forward));
    }

    private static Vector3 FlattenDirection(Vector3 direction)
    {
        direction.y = 0f;
        return direction.sqrMagnitude > REFLECT_SEGMENT_EPSILON
            ? direction.normalized
            : Vector3.zero;
    }

    private static bool ContainsLayer(LayerMask mask, int layer)
    {
        return (mask.value & (1 << layer)) != 0;
    }

    [ObserversRpc]
    private void RPC_SpawnProjectileReflectEffect(Vector3 position, Vector3 direction)
    {
        if (_weaponData is not MeleeWeaponData meleeData ||
            !meleeData.HasSkill ||
            meleeData.SkillData is not IProjectileReflectSkillData reflectSkillData)
        {
            return;
        }

        AudioManager.Instance?.PlayWorldOneShot(reflectSkillData.ReflectAudioCue, position);

        GameObject effectPrefab = reflectSkillData.ReflectEffectPrefab;
        if (effectPrefab == null)
        {
            return;
        }

        Vector3 safeDirection = direction.sqrMagnitude > 0.0001f ? direction.normalized : transform.forward;
        GameObject effect = Instantiate(effectPrefab, position, Quaternion.LookRotation(safeDirection));
        FOVRevealAgent.Ensure(effect, FOVRevealMode.WholeObjectVisibility);
        Destroy(effect, meleeData.SkillData.VFXDuration);
    }

    private void TryPlayEmptyAmmoFeedback()
    {
        if (Owner == null || Time.time < _nextEmptyAmmoFeedbackTime)
        {
            return;
        }

        _nextEmptyAmmoFeedbackTime = Time.time + EMPTY_AMMO_FEEDBACK_COOLDOWN;
        TargetRpc_PlayEmptyAmmoAudio(Owner);
    }

    private void UpdateSkillReadyFeedback()
    {
        if (_weaponData is not MeleeWeaponData meleeData || !meleeData.HasSkill)
        {
            _wasSkillOnCooldown = false;
            return;
        }

        MeleeSkillData skillData = meleeData.SkillData;
        if (skillData == null)
        {
            _wasSkillOnCooldown = false;
            return;
        }

        bool isSkillUnavailable =
            SkillCooldownRemainingTime > 0f ||
            IsUsingSkill.Value ||
            !HasUsableSkillCharge(skillData);

        if (_wasSkillOnCooldown && !isSkillUnavailable)
        {
            AudioManager.Instance?.PlayUi(skillData.ReadyAudioCue);
        }

        _wasSkillOnCooldown = isSkillUnavailable;
    }

    [TargetRpc]
    private void TargetRpc_PlayEmptyAmmoAudio(NetworkConnection conn)
    {
        if (_weaponData is GunData gunData)
        {
            AudioManager.Instance?.PlayUi(gunData.EmptyAmmoAudioCue);
        }
    }

    private float GetRemainingDuration(uint startTick, float duration)
    {
        if (duration <= 0f || TimeManager == null)
        {
            return 0f;
        }

        uint passed = TimeManager.Tick - startTick;
        float elapsed = passed * (float)TimeManager.TickDelta;
        return Mathf.Max(0f, duration - elapsed);
    }

    [System.Diagnostics.Conditional("PROJECTVOID_MELEE_DEBUG")]
    private void TraceMelee(string message)
    {
    }

    private static string FormatVector(Vector3 value)
    {
        return $"({value.x:F2}, {value.y:F2}, {value.z:F2})";
    }

    private System.Collections.IEnumerator ResetAttackingState(float delay)
    {
        yield return new WaitForSeconds(delay);
        TraceMelee($"ResetAttackingState 실행: Delay={delay:F3}, IsAttacking=false");
        IsAttacking.Value = false;
    }

    #endregion
}
