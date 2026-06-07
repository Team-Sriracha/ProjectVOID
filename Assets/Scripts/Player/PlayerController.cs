using FishNet.Object;
using FishNet.Object.Prediction;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using FishNet.Utility.Template;
using ProjectVoid.Bots;
using UnityEngine;

/// <summary>
/// 플레이어 이동, 대시, 회전을 처리
/// Server Authoritative + Client-Side Prediction (CSP) 방식
/// Fish-Net Prediction V2를 활용하여 서버가 모든 이동을 검증하면서도
/// 클라이언트에서 즉각적인 반응을 제공합니다.
/// </summary>
public class PlayerController : TickNetworkBehaviour
{
    #region Constants

    private const float FOOTSTEP_MIN_SPEED_SQR = 0.25f;
    private const float SLOW_EFFECT_BROADCAST_INTERVAL = 0.1f;
    private const float SLOW_EFFECT_CLIENT_MIN_REFRESH_DURATION = 0.35f;
    private const float HIT_KNOCKBACK_MIN_DURATION = 0.05f;
    private const float HIT_KNOCKBACK_MAX_ACCUMULATED_DISTANCE = 0.75f;
    private static readonly Vector3 FOOTSTEP_AUDIO_OFFSET = new(0f, 6f, 0f);

    #endregion

    #region Serialized Fields

    [Header("스탯 참조")]
    [SerializeField] private PlayerStats _playerStats;

    [Header("이동 설정")]
    [SerializeField] private float _moveRotationSpeed = 12f;
    [SerializeField] private float _aimRotationSpeed = 15f;

    [Header("Ground Ring")]
    [SerializeField] private GameObject _groundRingPrefab;

    [Header("사운드")]
    [SerializeField] private AudioCue _dashAudioCue;
    [SerializeField] private AudioCue _footstepAudioCue;
    [SerializeField] [Min(0.05f)] private float _footstepInterval = 0.4f;

    #endregion

    #region Private Fields

    private PlayerAnimationController _animationController;
    private NetworkedWeapon _networkedWeapon;
    private GroundRingRotator _groundRingInstance;
    private bool _isGroundRingRenderSuppressed;
    private bool _isGroundRingDeathSuppressed;
    private CharacterController _characterController;
    private PlayerIdentityRegistrar _identityRegistrar;
    private PlayerCombat _playerCombat;
    private StatusEffectController _statusEffectController;
    private PlayerItemEffectController _itemEffectController;
    private IBotCommandSource _serverBotCommandSource;
    private MonoBehaviour _serverBotCommandSourceBehaviour;
    private Vector3 _defaultCharacterControllerCenter;
    private bool _isAntiGravityActive;
    private float _antiGravityEndTime;
    private float _antiGravityColliderOffset;
    private Vector3 _antiGravityAnchorPosition;
    private bool _isStunActive;
    private float _stunEndTime;

    // 이동 상태 (CSP에서 동기화됨)
    private Vector3 _currentVelocity;

    // 대시 상태 (Tick 기반) - 일반 이동과 동일하게 처리
    private uint _dashCooldownEndTick;
    private float _dashRemainingDistance;  // 남은 대시 거리
    private Vector3 _dashDirection;        // 대시 방향
    private Vector3 _dashVisualDirection;  // 대시 애니메이션이 바라봐야 할 방향

    // 입력 수집용 (Update에서 수집, OnTick에서 사용)
    private Vector3 _inputMoveDirection;
    private Vector3 _inputAimDirection;
    private bool _inputDashPressed;
    private bool _inputAimHeld;
    private bool _inputFireHeld;
    private bool _pendingSkillMoveStart;
    private Vector3 _pendingSkillMoveDirection;
    private float _pendingSkillMoveDistance;
    private float _pendingSkillMoveDuration;
    private bool _isExternalMovementLocked;
    private bool _antiGravityPresentationDirty;
    private float _lastSlowBroadcastTime = -1f;
    private float _lastSlowBroadcastMagnitude;
    private Vector3 _hitKnockbackDirection;
    private float _hitKnockbackTotalDistance;
    private float _hitKnockbackElapsedTime;
    private float _hitKnockbackDuration;
    private LayerMask _hitKnockbackBlockLayers;

    // 이동 속도 배율
    private float _moveSpeedMultiplier = 1f;

    // 스킬 전진 상태
    private float _skillRemainingDistance;     // 남은 스킬 전진 거리
    private Vector3 _skillDirection;           // 스킬 전진 방향
    private float _skillMoveSpeed;             // 스킬 이동 속도
    private bool _isControlledSkillMoving;     // 이동 입력으로 조향하는 스킬 이동 여부
    private float _controlledSkillMoveSpeedMultiplier = 1f;
    private float _controlledSkillTurnSpeedMultiplier = 1f;
    private float _footstepTimer;
    private bool _isDashActionLocked;
    private uint _dashActionLockEndTick;
    private bool _isDashVisualRotationLocked;
    private uint _dashVisualRotationLockEndTick;

    #endregion

    #region SyncVars

    // 대시 상태 동기화 (애니메이션/이펙트용 - 다른 클라이언트에서 시각적 표현)
    public readonly SyncVar<bool> SyncIsDashing = new();

    #endregion

    #region Properties

    // CanDash는 메서드로 변경하여 정확한 tick 값을 전달받아 계산
    public bool CanDashAt(uint tick) =>
        tick >= _dashCooldownEndTick &&
        _dashRemainingDistance <= 0 &&
        !IsDashActionLockedAt(tick) &&
        !IsDashBlockedBySkill() &&
        !IsHardCrowdControlActive;

    public bool CanDash =>
        TimeManager.LocalTick >= _dashCooldownEndTick &&
        _dashRemainingDistance <= 0 &&
        !IsDashActionLocked &&
        !IsDashBlockedBySkill() &&
        !IsHardCrowdControlActive;

    /// <summary>
    /// 현재 로컬 표시 기준으로 대시를 즉시 사용할 수 있는지 반환합니다.
    /// </summary>
    public bool IsDashReady => GameStateGate.CanProcessPlayerInput() && CanDash;

    public bool IsDashing => _dashRemainingDistance > 0;

    /// <summary>
    /// 대시 시작/유지 구간으로 공격과 아이템 픽업을 차단해야 하는지 반환합니다.
    /// DashEnd 시각 애니메이션 구간은 공격 허용을 위해 포함하지 않습니다.
    /// </summary>
    public bool IsDashActionLocked
    {
        get
        {
            if (!_isDashActionLocked || TimeManager == null)
            {
                return false;
            }

            uint currentTick = IsServerInitialized ? TimeManager.Tick : TimeManager.LocalTick;
            return IsDashActionLockedAt(currentTick);
        }
    }

    private bool IsDashVisualRotationLocked
    {
        get
        {
            if (!_isDashVisualRotationLocked || TimeManager == null || _dashVisualDirection.sqrMagnitude <= 0.01f)
            {
                return false;
            }

            uint currentTick = IsServerInitialized ? TimeManager.Tick : TimeManager.LocalTick;
            return IsDashVisualRotationLockedAt(currentTick);
        }
    }

    /// <summary>
    /// DashStart, 실제 이동, DashEnd 시각 구간까지 대시 표현이 유지 중인지 반환합니다.
    /// </summary>
    public bool IsDashVisualLocked => IsDashVisualRotationLocked;

    public bool IsSkillMoving => _skillRemainingDistance > 0;
    public bool IsControlledSkillMoving => _isControlledSkillMoving;
    public bool IsAntiGravityActive => _isAntiGravityActive;
    public bool IsStunActive => _isStunActive;
    public bool IsHardCrowdControlActive => _isAntiGravityActive || _isStunActive;
    public string PlayerID { get; private set; }

    public Vector3 MoveDirection => _currentVelocity.sqrMagnitude > 0.01f
        ? _currentVelocity.normalized
        : transform.forward;

    private bool IsDashActionLockedAt(uint tick)
    {
        return _isDashActionLocked && tick < _dashActionLockEndTick;
    }

    private bool IsDashVisualRotationLockedAt(uint tick)
    {
        return _isDashVisualRotationLocked &&
               _dashVisualDirection.sqrMagnitude > 0.01f &&
               tick < _dashVisualRotationLockEndTick;
    }

    private bool IsDashBlockedBySkill()
    {
        if (_isControlledSkillMoving || _skillRemainingDistance > 0f)
        {
            return true;
        }

        return _networkedWeapon != null && _networkedWeapon.IsUsingSkill.Value;
    }

    public float GetCurrentMoveSpeed()
    {
        if (_playerStats == null) return 5f;

        float baseSpeed = _playerStats.MoveSpeed * _moveSpeedMultiplier;

        // 카드 시스템 속도 보너스 적용 (고정값 첨가)
        var cardSystem = GetComponent<PlayerCardSystem>();
        if (cardSystem != null)
        {
            baseSpeed *= cardSystem.GetSpeedMultiplier();
            baseSpeed += cardSystem.GetSpeedBonus();
        }

        if (_itemEffectController == null)
        {
            _itemEffectController = PlayerItemEffectController.GetOrAdd(gameObject);
        }

        if (_itemEffectController != null)
        {
            baseSpeed *= _itemEffectController.GetMoveSpeedMultiplier();
        }

        return baseSpeed * GetStatusMoveSpeedMultiplier();
    }

    public float GetDashSpeed()
    {
        return _playerStats != null ? _playerStats.DashSpeed * GetStatusMoveSpeedMultiplier() : 0f;
    }

    public float GetDashCooldown()
    {
        if (_playerStats == null) return 0f;

        var cardSystem = GetComponent<PlayerCardSystem>();
        float cdMultiplier = cardSystem?.GetDashCooldownMultiplier() ?? 1f;
        return _playerStats.DashCooldown * cdMultiplier;
    }

    // UI용 getter 추가
    public uint DashCooldownEndTick => _dashCooldownEndTick;
    public float DashRemainingDistance => _dashRemainingDistance;
    public float TickRate => (float)TimeManager.TickRate;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        _animationController = GetComponent<PlayerAnimationController>();
        _networkedWeapon = GetComponent<NetworkedWeapon>();
        _identityRegistrar = GetComponent<PlayerIdentityRegistrar>();
        _playerCombat = GetComponent<PlayerCombat>();
        _statusEffectController = GetComponent<StatusEffectController>();
        _itemEffectController = PlayerItemEffectController.GetOrAdd(gameObject);

        // CharacterController를 사용하여 물리 충돌 처리
        _characterController = GetComponent<CharacterController>();
        if (_characterController == null)
        {
            Debug.LogError($"[PlayerController] CharacterController가 없습니다! Player Prefab에 추가해주세요.");
        }
        else
        {
            _defaultCharacterControllerCenter = _characterController.center;
        }

        var rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.isKinematic = true;
        }

        // CSP용 Tick 콜백 설정 (비물리 기반이므로 OnTick만 사용)
        SetTickCallbacks(TickCallback.Tick);
    }

    public override void OnStartNetwork()
    {
        base.OnStartNetwork();

        InitializeDefaultPlayerId();

        // SyncVar 이벤트 등록 (다른 클라이언트에서 대시 애니메이션 표시용)
        SyncIsDashing.OnChange += OnSyncIsDashingChanged;
        BindIdentityDisplayNameSync();

        if (UIManager.Instance != null)
        {
            UIManager.Instance.RegisterPlayerOverheadUI(transform);
        }
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        FOVRevealAgent revealAgent = FOVRevealAgent.Ensure(gameObject, FOVRevealMode.WholeObjectVisibility);

        if (_groundRingPrefab != null)
        {
            SpawnGroundRing();

            // 적 플레이어가 시야 밖일 때 링만 남아 보이지 않도록 런타임 생성 렌더러를 즉시 시야 대상에 포함합니다.
            revealAgent?.RefreshRevealState();
        }
    }

    public override void OnStopNetwork()
    {
        try
        {
            base.OnStopNetwork();

            // SyncVar 이벤트 해제
            SyncIsDashing.OnChange -= OnSyncIsDashingChanged;
            UnbindIdentityDisplayNameSync();

            if (_groundRingInstance != null)
            {
                Destroy(_groundRingInstance.gameObject);
                _groundRingInstance = null;
            }

            if (UIManager.Instance != null)
            {
                UIManager.Instance.UnregisterPlayerOverheadUI(transform);
            }
        }
        catch (System.Exception ex)
        {
            Debug.LogError($"[PlayerController] Error in OnStopNetwork: {ex}");
        }
    }

    private void Update()
    {
        if (_isAntiGravityActive && Time.time >= _antiGravityEndTime)
        {
            SetAntiGravityStateLocal(false, 0f, 0f);

            if (IsServerInitialized)
            {
                RPC_SetAntiGravityState(false, 0f, 0f);
            }
        }

        if (_isStunActive && Time.time >= _stunEndTime)
        {
            SetStunStateLocal(false, 0f);

            if (IsServerInitialized)
            {
                RPC_SetStunState(false, 0f);
            }
        }

        if (_antiGravityPresentationDirty)
        {
            UpdateAntiGravityPresentation();
        }

        if (_isExternalMovementLocked)
        {
            StopGameplayMovement();
            return;
        }

        UpdateFootstepAudio();

        // Owner만 입력 수집 (실제 이동은 OnTick에서 처리)
        if (!IsOwner) return;

        CollectInput();
    }

    private void LateUpdate()
    {
        // Replicate 외부에서 처리하여 Replay 중 중복 실행 방지 및 부드러운 재생 보장.
        // 시각 보간은 NetworkObject의 PredictionSmoother가 자동 처리.
        // 모든 시각 자식이 GraphicalRoot 아래에 있으면 자동으로 부드럽게 따라감.
        UpdateAnimation();
    }

    #endregion

    #region Input Collection

    /// <summary>
    /// 입력을 수집합니다 (Update에서 호출).
    /// 실제 이동은 OnTick에서 처리
    /// </summary>
    private void CollectInput()
    {
        bool isDead = _playerCombat != null && !_playerCombat.IsAlive;

        // Why: 인벤토리 드래그 중에는 조준/발사 입력만 차단 (이동은 허용)
        bool isDraggingItem = ItemPickupEntry.IsAnyItemDragging;

        if (!GameStateGate.CanProcessPlayerInput() || isDead || IsHardCrowdControlActive || IsInputLockedByNonControlledSkill())
        {
            ResetInputState();
            return;
        }

        var inputHandler = GetComponent<PlayerInputHandler>();
        if (inputHandler != null)
        {
            bool isMobileBallisticInput = MobileUIManager.IsForceMobile || Application.isMobilePlatform;
            var inventory = GetComponent<PlayerInventory>();
            UsableItemData selectedUsable = inventory != null ? inventory.GetSelectedUsableItemData() : null;
            bool isSecurityCameraSelected = selectedUsable != null && selectedUsable.IsSecurityCameraDeployable;
            var weapon = GetComponent<NetworkedWeapon>();
            bool hasBallisticContext =
                !isSecurityCameraSelected &&
                ((selectedUsable != null && selectedUsable.UsesReleaseAim) ||
                 (weapon != null && weapon.CurrentWeaponData is GunData gunData && gunData.UseBallisticTrajectory));
            bool isMobileBallisticCanceled = hasBallisticContext &&
                                             isMobileBallisticInput &&
                                             inputHandler.IsAimPressed() &&
                                             !inputHandler.TryGetMobileBallisticAimStrength(out _);
            bool ballisticAimHeld = hasBallisticContext &&
                                    isMobileBallisticInput &&
                                    inputHandler.IsAimPressed() &&
                                    !isMobileBallisticCanceled;

            _inputMoveDirection = inputHandler.GetMoveDirection();
            _inputAimHeld = !isSecurityCameraSelected && (hasBallisticContext ? ballisticAimHeld : inputHandler.IsAimPressed());
            // Why: 공격 버튼을 누르고 있는 동안에도 회전이 가능해야 하므로 Held 상태를 체크합니다.
            _inputFireHeld = !isSecurityCameraSelected && inputHandler.IsAttackHeld();

            // Why: 인벤토리 드래그 중에는 조준 방향을 무시 (회전 방지)
            // 단, 조준 버튼을 누르면 드래그가 취소되므로 그때는 조준 방향 사용
            if (isSecurityCameraSelected)
            {
                // 보안 카메라 설치는 마우스/조이스틱 조준 방향이 아니라 현재 플레이어 정면만 사용합니다.
                _inputAimDirection = Vector3.zero;
            }
            else if (isDraggingItem && !_inputAimHeld)
            {
                _inputAimDirection = Vector3.zero;
            }
            else
            {
                _inputAimDirection = hasBallisticContext && isMobileBallisticInput
                    ? inputHandler.GetBallisticAimDirection()
                    : inputHandler.GetAimDirection();
            }

            if (inputHandler.IsSkillHeld() || _isControlledSkillMoving)
            {
                Vector3 skillAimDirection = inputHandler.GetMobileSkillAimDirection();
                if (skillAimDirection.sqrMagnitude > 0.01f)
                {
                    _inputAimDirection = skillAimDirection.normalized;
                    _inputAimHeld = true;
                }
                else if (_isControlledSkillMoving && _inputAimDirection.sqrMagnitude > 0.01f)
                {
                    // 조작형 홀드 스킬은 공격/일반 조준 버튼을 누르지 않아도 커서 방향으로 계속 조향해야 합니다.
                    _inputAimHeld = true;
                }
            }

            // 대시 입력은 단발성이므로 처리될 때까지 상태 유지(누적)
            if (inputHandler.IsDashPressed())
            {
                _inputDashPressed = true;
            }

        }
    }

    #endregion

    #region CSP - Tick Callbacks

    /// <summary>
    /// 매 Tick마다 호출됨 (Mobile: 30 Tick/sec)
    /// </summary>
    protected override void TimeManager_OnTick()
    {
        if (_isExternalMovementLocked)
        {
            StopGameplayMovement();
            CreateReconcile();
            return;
        }

        PerformReplicate(BuildMoveData());
        CreateReconcile();
    }

    /// <summary>
    /// 입력 데이터를 ReplicateData로 변환합니다.
    /// Owner만 실제 입력을 반환하고, 그 외에는 default를 반환합니다.
    /// </summary>
    private MoveReplicateData BuildMoveData()
    {
        if (!IsOwner)
        {
            return TryBuildServerBotMoveData(out MoveReplicateData botMoveData)
                ? botMoveData
                : default;
        }

        MoveReplicateData data = new(
            _inputMoveDirection,
            _inputAimDirection,
            _inputDashPressed,
            _inputAimHeld,
            _inputFireHeld,
            _pendingSkillMoveStart,
            _pendingSkillMoveDirection,
            _pendingSkillMoveDistance,
            _pendingSkillMoveDuration
        );

        // 단발성 입력 소비 후 리셋
        _inputDashPressed = false;
        ClearPendingSkillMovement();

        return data;
    }

    private bool TryBuildServerBotMoveData(out MoveReplicateData moveData)
    {
        moveData = default;

        if (!IsServerInitialized || _serverBotCommandSource == null)
        {
            return false;
        }

        if (_serverBotCommandSourceBehaviour == null || !_serverBotCommandSourceBehaviour.isActiveAndEnabled)
        {
            ClearServerBotCommandSource();
            return false;
        }

        if (!_serverBotCommandSource.TryGetCommandFrame(out BotCommandFrame commandFrame))
        {
            return false;
        }

        moveData = new MoveReplicateData(
            commandFrame.MoveDirection,
            commandFrame.AimDirection,
            commandFrame.DashPressed,
            commandFrame.AimHeld,
            commandFrame.FireHeld,
            false,
            Vector3.zero,
            0f,
            0f);
        return true;
    }

    /// <summary>
    /// 서버가 검증한 상태를 Reconcile 데이터로 생성합니다.
    /// </summary>
    public override void CreateReconcile()
    {
        MoveReconcileData rd = new(
            transform.position,
            transform.rotation,
            _currentVelocity,
            _dashCooldownEndTick,
            _dashRemainingDistance,
            _dashDirection,
            _isDashActionLocked,
            _dashActionLockEndTick,
            _isDashVisualRotationLocked,
            _dashVisualRotationLockEndTick,
            _dashVisualDirection,
            _isControlledSkillMoving,
            _controlledSkillMoveSpeedMultiplier,
            _controlledSkillTurnSpeedMultiplier,
            _skillRemainingDistance,
            _skillDirection,
            _skillMoveSpeed,
            _hitKnockbackDirection,
            _hitKnockbackTotalDistance,
            _hitKnockbackElapsedTime,
            _hitKnockbackDuration,
            _hitKnockbackBlockLayers.value,
            GetStatusEffectRemainingDuration(StatusEffectType.Slow),
            GetStatusEffectMagnitude(StatusEffectType.Slow)
        );
        PerformReconcile(rd);
    }

    /// <summary>
    /// 이동 로직을 실행합니다.
    /// Owner와 서버는 루트 이동을 예측/검증하고, 비-Owner 관찰자는 서버 상태 보간에 위임합니다.
    /// </summary>
    [Replicate]
    private void PerformReplicate(MoveReplicateData rd, ReplicateState state = ReplicateState.Invalid, Channel channel = Channel.Unreliable)
    {
        if (_isExternalMovementLocked)
        {
            StopGameplayMovement();
            return;
        }

        if (!IsOwner && !IsServerInitialized)
        {

            UpdateSpectatorAnimationVelocity(rd, state);
            return;
        }

        if (!GameStateGate.CanProcessPlayerInput())
        {
            StopGameplayMovement();
            return;
        }

        // Why: Tick 기반 델타 사용 (Time.deltaTime 대신)
        float delta = (float)TimeManager.TickDelta;

        // Why: Replicate의 Tick을 사용해야 Replay 시에도 올바른 tick 값 사용
        uint replicateTick = rd.GetTick();

        bool canStartLocalAction = IsOwner || IsServerInitialized;
        bool canCreateVisualEvent = state.IsValid() && state.ContainsCreated() && !state.ContainsReplayed();

        if (canStartLocalAction && rd.SkillMoveStart)
        {
            TryStartReplicatedSkillMovement(rd, state);
        }

        // Why: Replay 중에도 대시 시작을 허용해야 함!
        // CanDashAt이 _dashRemainingDistance > 0이면 false 반환하므로 중복 시작 방지됨
        // 비-Owner는 서버 권위로 대시가 결정됨(_dashRemainingDistance가 Reconcile로 동기화).
        // 자체 시작하면 서버가 쿨타임으로 거부한 무효 대시도 시각 처리되는 버그 발생.
        if (canStartLocalAction && rd.DashPressed && CanDashAt(replicateTick) && _playerStats != null)
        {
            StartDashMovement(rd.MoveDirection, replicateTick, canCreateVisualEvent);
        }

        if (IsHardCrowdControlActive)
        {
            _currentVelocity = Vector3.zero;
            ApplyCharacterMovement(ConsumeHitKnockbackMovement(delta));
            return;
        }

        // 이동 처리 - 스킬 > 대시 > 일반 이동 우선순위
        if (_playerStats != null && _characterController != null && _characterController.enabled)
        {
            Vector3 positionBeforeMovement = transform.position;
            float skillRemainingBefore = _skillRemainingDistance;
            float dashRemainingBefore = _dashRemainingDistance;
            Vector3 moveVector;
            string movementPhase;

            if (_isControlledSkillMoving)
            {
                movementPhase = "ControlledSkill";

                // 조작형 스킬 이동: 입력은 조향에만 사용하고 실제 이동은 현재 바라보는 방향으로 진행
                float controlledSpeed = GetCurrentMoveSpeed() * _controlledSkillMoveSpeedMultiplier;
                Vector3 forward = transform.forward;
                forward.y = 0f;
                if (forward.sqrMagnitude <= 0.01f)
                {
                    forward = rd.MoveDirection.sqrMagnitude > 0.01f
                        ? rd.MoveDirection.normalized
                        : Vector3.forward;
                }
                else
                {
                    forward.Normalize();
                }

                _currentVelocity = forward * controlledSpeed;
                moveVector = _currentVelocity * delta;
            }
            else if (_skillRemainingDistance > 0)
            {
                movementPhase = "Skill";

                // 스킬 전진: 입력 무시, 스킬 방향으로 자동 이동
                float effectiveSkillSpeed = _skillMoveSpeed * GetStatusMoveSpeedMultiplier();
                float moveThisTick = effectiveSkillSpeed * delta;

                if (moveThisTick > _skillRemainingDistance)
                {
                    moveThisTick = _skillRemainingDistance;
                }

                moveVector = _skillDirection * moveThisTick;
                _skillRemainingDistance -= moveThisTick;
                _currentVelocity = _skillDirection * effectiveSkillSpeed;
            }
            else if (_dashRemainingDistance > 0)
            {
                movementPhase = "Dash";

                // 대시 이동: 대시 방향으로 대시 속도로 이동
                float dashSpeed = GetDashSpeed();
                float moveThisTick = dashSpeed * delta;

                // 남은 거리보다 많이 이동하면 안 됨
                if (moveThisTick > _dashRemainingDistance)
                {
                    moveThisTick = _dashRemainingDistance;
                }

                moveVector = _dashDirection * moveThisTick;
                _dashRemainingDistance -= moveThisTick;
                _currentVelocity = _dashDirection * dashSpeed;
            }
            else if (IsDashActionLockedAt(replicateTick))
            {
                movementPhase = "DashLocked";

                // DashStart와 끝 프레임 유지 구간에는 추가 이동 입력을 받지 않습니다.
                // 대시 방향 이동 자체는 위 Dash 분기에서만 처리합니다.
                _currentVelocity = Vector3.zero;
                moveVector = Vector3.zero;
            }
            else
            {
                movementPhase = "Normal";

                // 일반 이동
                Vector3 targetVelocity = rd.MoveDirection.normalized * GetCurrentMoveSpeed();
                _currentVelocity = targetVelocity;
                moveVector = _currentVelocity * delta;
            }

            // Owner와 서버만 권위/예측 루트 이동을 수행합니다.
            // 비-Owner 관찰자는 Reconcile 위치와 GraphicalObject 보간을 사용해
            // 로컬 replay가 서버 위치보다 앞서가며 고무줄처럼 되돌아오는 현상을 방지합니다.
            moveVector += ConsumeHitKnockbackMovement(delta);
            ApplyCharacterMovement(moveVector);
        }
        else
        {
            ApplyCharacterMovement(ConsumeHitKnockbackMovement(delta));
        }

        // Owner와 서버 회전만 입력으로 처리합니다. 비-Owner 관찰자는 Reconcile과 GraphicalObject 보간을 따릅니다.
        ProcessRotation(rd, delta, replicateTick);

        // Why: 애니메이션은 LateUpdate에서 처리 (Replicate 내부에서 하면 Replay 중 중복 호출됨)
    }

    private void UpdateSpectatorAnimationVelocity(MoveReplicateData rd, ReplicateState state)
    {
        if (!state.IsValid() || !state.ContainsCreated())
        {
            return;
        }

        if (IsHardCrowdControlActive || !GameStateGate.CanProcessPlayerInput())
        {
            _currentVelocity = Vector3.zero;
            return;
        }

        if (_isControlledSkillMoving)
        {
            Vector3 forward = transform.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.01f ? forward.normalized : Vector3.forward;
            _currentVelocity = forward * (GetCurrentMoveSpeed() * _controlledSkillMoveSpeedMultiplier);
            return;
        }

        if (_skillRemainingDistance > 0f && _skillDirection.sqrMagnitude > 0.01f)
        {
            float effectiveSkillSpeed = _skillMoveSpeed * GetStatusMoveSpeedMultiplier();
            _currentVelocity = _skillDirection * effectiveSkillSpeed;
            return;
        }

        if (_dashRemainingDistance > 0f && _dashDirection.sqrMagnitude > 0.01f)
        {
            _currentVelocity = _dashDirection * GetDashSpeed();
            return;
        }

        _currentVelocity = rd.MoveDirection.normalized * GetCurrentMoveSpeed();
    }

    /// <summary>
    /// 서버로부터 받은 상태로 클라이언트 상태를 복원합니다.
    /// transform 점프는 NetworkObject의 PredictionSmoother가 graphical에서 흡수하므로 즉시 적용.
    /// </summary>
    [Reconcile]
    private void PerformReconcile(MoveReconcileData rd, Channel channel = Channel.Unreliable)
    {
        transform.position = rd.Position;
        transform.rotation = rd.Rotation;

        _currentVelocity = rd.CurrentVelocity;
        _dashCooldownEndTick = rd.DashCooldownEndTick;
        _dashRemainingDistance = rd.DashRemainingDistance;
        _dashDirection = rd.DashDirection;
        _isDashActionLocked = rd.DashActionLocked;
        _dashActionLockEndTick = rd.DashActionLockEndTick;
        _isDashVisualRotationLocked = rd.DashVisualRotationLocked;
        _dashVisualRotationLockEndTick = rd.DashVisualRotationLockEndTick;
        _dashVisualDirection = rd.DashVisualDirection;
        _isControlledSkillMoving = rd.ControlledSkillMovementActive;
        _controlledSkillMoveSpeedMultiplier = rd.ControlledSkillMoveSpeedMultiplier;
        _controlledSkillTurnSpeedMultiplier = rd.ControlledSkillTurnSpeedMultiplier;
        _skillRemainingDistance = rd.SkillRemainingDistance;
        _skillDirection = rd.SkillDirection;
        _skillMoveSpeed = rd.SkillMoveSpeed;
        _hitKnockbackDirection = rd.HitKnockbackDirection;
        _hitKnockbackTotalDistance = rd.HitKnockbackTotalDistance;
        _hitKnockbackElapsedTime = rd.HitKnockbackElapsedTime;
        _hitKnockbackDuration = rd.HitKnockbackDuration;
        _hitKnockbackBlockLayers = CreateLayerMask(rd.HitKnockbackBlockLayers);
        ApplyReconciledSlowEffect(rd);
    }

    #endregion

    #region Movement Logic

    private void ProcessRotation(MoveReplicateData rd, float delta, uint currentTick)
    {
        if (IsInputLockedByNonControlledSkill() || _skillRemainingDistance > 0f)
        {
            return;
        }

        if (ApplyDashVisualRotation(currentTick))
        {
            return;
        }

        if (rd.AimDirection.sqrMagnitude < 0.01f && rd.MoveDirection.sqrMagnitude < 0.01f)
            return;

        if (_isControlledSkillMoving)
        {
            Vector3 controlledTargetDirection = rd.AimDirection.sqrMagnitude > 0.01f
                ? rd.AimDirection
                : rd.MoveDirection;
            if (controlledTargetDirection.sqrMagnitude <= 0.01f)
            {
                return;
            }

            Quaternion targetRotation = Quaternion.LookRotation(controlledTargetDirection.normalized);
            float controlledRotationSpeed = _moveRotationSpeed * _controlledSkillTurnSpeedMultiplier;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, controlledRotationSpeed * 60f * delta);
            return;
        }

        // Case 1: 조준 중 - 부드럽게 조준 방향 따라감
        if (rd.AimHeld && rd.AimDirection.sqrMagnitude > 0.01f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(rd.AimDirection.normalized);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, _aimRotationSpeed * 60f * delta);
        }
        // Case 2: 비조준 + 발사 - 조준 시와 동일한 속도로 회전
        else if (rd.FireHeld && rd.AimDirection.sqrMagnitude > 0.01f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(rd.AimDirection.normalized);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, _aimRotationSpeed * 60f * delta);
        }
        // Case 3: 일반 이동 - 이동 방향으로 회전
        else if (rd.MoveDirection.sqrMagnitude > 0.01f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(rd.MoveDirection.normalized);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, _moveRotationSpeed * 60f * delta);
        }
    }

    private bool ApplyDashVisualRotation(uint currentTick)
    {
        if (!IsDashVisualRotationLockedAt(currentTick))
        {
            return false;
        }

        Vector3 flatDirection = _dashVisualDirection;
        flatDirection.y = 0f;
        if (flatDirection.sqrMagnitude <= 0.01f)
        {
            return false;
        }

        transform.rotation = Quaternion.LookRotation(flatDirection.normalized);
        return true;
    }

    private bool ApplyDashVisualRotation()
    {
        if (TimeManager == null)
        {
            return false;
        }

        uint currentTick = IsServerInitialized ? TimeManager.Tick : TimeManager.LocalTick;
        return ApplyDashVisualRotation(currentTick);
    }

    private void UpdateAnimation()
    {
        if (_animationController != null)
        {
            Vector3 horizontalVelocity = new(_currentVelocity.x, 0f, _currentVelocity.z);
            bool isMoving = horizontalVelocity.sqrMagnitude > 0.1f;
            Vector3 localDirection = isMoving
                ? transform.InverseTransformDirection(horizontalVelocity.normalized)
                : Vector3.zero;
            float moveAnimationSpeed = CalculateMoveAnimationSpeedMultiplier(horizontalVelocity.magnitude, isMoving);

            _animationController.SetMovement(isMoving, localDirection.x, localDirection.z, moveAnimationSpeed);
        }
    }

    private float CalculateMoveAnimationSpeedMultiplier(float horizontalSpeed, bool isMoving)
    {
        if (!isMoving)
        {
            return 1f;
        }

        float baseMoveSpeed = _playerStats != null
            ? Mathf.Max(_playerStats.MoveSpeed, 0.01f)
            : 5f;

        return horizontalSpeed / baseMoveSpeed;
    }

    private void UpdateFootstepAudio()
    {
        if (!IsClientInitialized || _footstepAudioCue == null)
        {
            return;
        }

        if (!ShouldPlayFootstep())
        {
            _footstepTimer = 0f;
            return;
        }

        _footstepTimer -= Time.deltaTime;
        if (_footstepTimer > 0f)
        {
            return;
        }

        AudioManager.Instance?.PlayAttachedOneShot(_footstepAudioCue, transform, FOOTSTEP_AUDIO_OFFSET);
        _footstepTimer = Mathf.Max(0.05f, _footstepInterval);
    }

    private bool ShouldPlayFootstep()
    {
        if (_playerCombat != null && !_playerCombat.IsAlive)
        {
            return false;
        }

        if (_dashRemainingDistance > 0f || _skillRemainingDistance > 0f || _isControlledSkillMoving)
        {
            return false;
        }

        return _currentVelocity.sqrMagnitude >= FOOTSTEP_MIN_SPEED_SQR;
    }

    public void ApplyAntiGravityEffect(float duration, float height)
    {
        if (!GameStateGate.CanProcessCombat()) return;
        if (!IsServerInitialized) return;
        if (IsStatusEffectBlockedByCards(StatusEffectType.AntiGravity)) return;

        float safeDuration = Mathf.Max(ApplyCardStatusDurationMultiplier(duration), 0.05f);
        float safeHeight = Mathf.Max(height, 0f);

        if (_isAntiGravityActive)
        {
            float remainingDuration = Mathf.Max(_antiGravityEndTime - Time.time, 0f);
            float refreshedDuration = Mathf.Max(remainingDuration, safeDuration);
            float refreshedHeight = Mathf.Max(_antiGravityColliderOffset, safeHeight);
            _antiGravityEndTime = Time.time + refreshedDuration;
            _antiGravityColliderOffset = refreshedHeight;
            _antiGravityPresentationDirty = true;
            RPC_SetAntiGravityState(true, refreshedDuration, refreshedHeight);
            return;
        }

        SetAntiGravityStateLocal(true, safeDuration, safeHeight);
        RPC_SetAntiGravityState(true, safeDuration, safeHeight);
    }

    /// <summary>
    /// 플레이어에게 기절 상태를 적용합니다.
    /// </summary>
    /// <param name="duration">기절 지속시간입니다.</param>
    /// <param name="reapplyCooldown">같은 대상에게 기절을 다시 적용할 수 있기까지 필요한 시간입니다.</param>
    /// <returns>기절 상태가 실제로 적용되었으면 true, 차단되었으면 false를 반환합니다.</returns>
    public bool ApplyStunEffect(float duration, float reapplyCooldown = 0f)
    {
        if (!GameStateGate.CanProcessCombat()) return false;
        if (!IsServerInitialized) return false;
        if (IsStatusEffectBlockedByCards(StatusEffectType.Stun)) return false;

        float safeDuration = Mathf.Max(ApplyCardStatusDurationMultiplier(duration), 0.05f);

        if (_statusEffectController != null &&
            !_statusEffectController.TryBeginStatusEffectReapplyCooldown(StatusEffectType.Stun, reapplyCooldown))
        {
            return false;
        }

        if (_isStunActive)
        {
            float remainingDuration = Mathf.Max(_stunEndTime - Time.time, 0f);
            float refreshedDuration = Mathf.Max(remainingDuration, safeDuration);
            _stunEndTime = Time.time + refreshedDuration;
            _statusEffectController?.ApplyStatusEffect(StatusEffectType.Stun, refreshedDuration, 0f);
            RPC_SetStunState(true, refreshedDuration);
            return true;
        }

        SetStunStateLocal(true, safeDuration);
        RPC_SetStunState(true, safeDuration);
        return true;
    }

    public void ApplySlowEffect(float duration, float slowReduction)
    {
        if (!GameStateGate.CanProcessCombat()) return;
        if (!IsServerInitialized || _statusEffectController == null)
        {
            return;
        }

        if (IsStatusEffectBlockedByCards(StatusEffectType.Slow)) return;

        float safeDuration = Mathf.Max(ApplyCardStatusDurationMultiplier(duration), 0.05f);
        float safeReduction = Mathf.Clamp01(slowReduction);
        _statusEffectController.ApplyStatusEffect(StatusEffectType.Slow, safeDuration, safeReduction);

        bool shouldBroadcast =
            Time.time >= _lastSlowBroadcastTime + SLOW_EFFECT_BROADCAST_INTERVAL ||
            Mathf.Abs(_lastSlowBroadcastMagnitude - safeReduction) > 0.001f;
        if (!shouldBroadcast)
        {
            return;
        }

        _lastSlowBroadcastTime = Time.time;
        _lastSlowBroadcastMagnitude = safeReduction;
        RPC_ApplySlowEffect(GetClientSlowRefreshDuration(safeDuration), safeReduction);
    }

    private float ApplyCardStatusDurationMultiplier(float duration)
    {
        PlayerCardSystem cardSystem = GetComponent<PlayerCardSystem>();
        float multiplier = cardSystem?.GetIncomingStatusDurationMultiplier() ?? 1f;
        return duration * multiplier;
    }

    private bool IsStatusEffectBlockedByCards(StatusEffectType statusEffectType)
    {
        PlayerCardSystem cardSystem = GetComponent<PlayerCardSystem>();
        return cardSystem != null && cardSystem.BlocksStatusEffect(statusEffectType);
    }

    /// <summary>
    /// 서버 권한으로 플레이어를 외부 효과 방향으로 즉시 이동시킵니다.
    /// </summary>
    /// <param name="direction">이동 방향입니다.</param>
    /// <param name="distance">이동 거리입니다.</param>
    /// <param name="blockLayers">이동을 차단할 레이어입니다.</param>
    public void ApplyExternalDisplacement(Vector3 direction, float distance, LayerMask blockLayers)
    {
        if (!IsServerInitialized || distance <= 0f)
        {
            return;
        }

        Vector3 displacement = ResolveExternalDisplacement(direction, distance, blockLayers);
        if (displacement.sqrMagnitude <= 0.0001f)
        {
            return;
        }

        StopGameplayMovement();

        if (_characterController != null && _characterController.enabled)
        {
            _characterController.Move(displacement);
        }
        else
        {
            transform.position += displacement;
        }
    }

    /// <summary>
    /// 서버 권한으로 짧고 부드러운 피격 넉백을 예약합니다.
    /// </summary>
    /// <param name="direction">넉백 방향입니다.</param>
    /// <param name="distance">총 넉백 거리입니다.</param>
    /// <param name="duration">넉백이 감쇠되며 진행될 시간입니다.</param>
    /// <param name="blockLayers">넉백 이동을 차단할 레이어입니다.</param>
    public void ApplyHitKnockback(Vector3 direction, float distance, float duration, LayerMask blockLayers)
    {
        if (!IsServerInitialized || distance <= 0f || duration <= 0f)
        {
            return;
        }

        Vector3 flatDirection = ResolveFlatDirection(direction);
        if (flatDirection.sqrMagnitude <= 0.0001f)
        {
            return;
        }

        float safeDistance = Mathf.Max(distance, 0f);
        float remainingDistance = CalculateHitKnockbackRemainingDistance();
        bool hasActiveKnockback = IsHitKnockbackActive() && remainingDistance > 0f;
        if (hasActiveKnockback && safeDistance <= remainingDistance)
        {
            // 연사 공격이 같은 세기의 넉백 시간을 계속 리셋해 접근을 영구 차단하지 않도록 합니다.
            return;
        }

        Vector3 blendedDirection = flatDirection;
        if (hasActiveKnockback)
        {
            blendedDirection = (_hitKnockbackDirection * remainingDistance + flatDirection * safeDistance).normalized;
            if (blendedDirection.sqrMagnitude <= 0.0001f)
            {
                blendedDirection = flatDirection;
            }
        }

        _hitKnockbackDirection = blendedDirection;
        _hitKnockbackTotalDistance = Mathf.Min(
            hasActiveKnockback ? Mathf.Max(remainingDistance, safeDistance) : safeDistance,
            HIT_KNOCKBACK_MAX_ACCUMULATED_DISTANCE);
        _hitKnockbackElapsedTime = 0f;
        _hitKnockbackDuration = Mathf.Max(duration, HIT_KNOCKBACK_MIN_DURATION);
        _hitKnockbackBlockLayers = blockLayers.value != 0
            ? blockLayers
            : GetDefaultHitKnockbackBlockLayers();
    }

    private void UpdateAntiGravityPresentation()
    {
        if (_characterController != null)
        {
            // 상태이상 연출만 공중에 띄우고 실제 충돌 판정은 원래 위치에 유지합니다.
            _characterController.center = _defaultCharacterControllerCenter;
        }

        _antiGravityPresentationDirty = false;
    }

    private void SetAntiGravityStateLocal(bool isActive, float duration, float height)
    {
        bool wasActive = _isAntiGravityActive;
        _isAntiGravityActive = isActive;
        _antiGravityPresentationDirty = true;

        if (isActive)
        {
            _antiGravityAnchorPosition = transform.position;
            _antiGravityEndTime = Time.time + duration;
            _antiGravityColliderOffset = height;
            _dashRemainingDistance = 0f;
            _dashDirection = Vector3.zero;
            ClearDashActionLock();
            ClearDashVisualRotationLock();
            _animationController?.CancelDashVisual(false);
            _skillRemainingDistance = 0f;
            _currentVelocity = Vector3.zero;
        }
        else
        {
            _antiGravityEndTime = 0f;
            _antiGravityColliderOffset = 0f;
            transform.position = _antiGravityAnchorPosition;
        }

        if (isActive && !wasActive && _animationController != null)
        {
            _animationController.SetAntiGravityState(true);
        }

        _statusEffectController?.SetStatusActive(StatusEffectType.AntiGravity, isActive);
    }

    private void SetStunStateLocal(bool isActive, float duration)
    {
        bool wasActive = _isStunActive;
        _isStunActive = isActive;

        if (isActive)
        {
            _stunEndTime = Time.time + duration;
            StopGameplayMovement();
            _statusEffectController?.ApplyStatusEffect(StatusEffectType.Stun, duration, 0f);
        }
        else
        {
            _stunEndTime = 0f;
            _statusEffectController?.ClearStatusEffect(StatusEffectType.Stun);
        }

        if (isActive && !wasActive && _animationController != null)
        {
            _animationController.SetStunState(true);
        }
    }

    [ObserversRpc]
    private void RPC_SetAntiGravityState(bool isActive, float duration, float height)
    {
        if (IsServerInitialized)
        {
            return;
        }

        SetAntiGravityStateLocal(isActive, duration, height);
    }

    [ObserversRpc]
    private void RPC_SetStunState(bool isActive, float duration)
    {
        if (IsServerInitialized)
        {
            return;
        }

        SetStunStateLocal(isActive, duration);
    }

    [ObserversRpc]
    private void RPC_ApplySlowEffect(float duration, float slowReduction)
    {
        if (IsServerInitialized || _statusEffectController == null)
        {
            return;
        }

        _statusEffectController.ApplyStatusEffect(
            StatusEffectType.Slow,
            GetClientSlowRefreshDuration(duration),
            slowReduction);
    }

    #endregion

    #region Dash Logic

    /// <summary>
    /// 대시 이동을 시작합니다. 대시 거리만큼 자동으로 이동합니다.
    /// 일반 이동과 동일한 tick 기반 이동 시스템을 사용합니다.
    /// </summary>
    private void StartDashMovement(Vector3 moveDirection, uint currentTick, bool canCreateVisualEvent)
    {
        if (!GameStateGate.CanProcessPlayerInput()) return;
        if (_playerStats == null) return;
        if (IsDashBlockedBySkill()) return;
        if (IsHardCrowdControlActive) return;

        _dashDirection = moveDirection.sqrMagnitude > 0.01f
            ? moveDirection.normalized
            : transform.forward;
        _dashVisualDirection = _dashDirection;

        // DashSpeed * DashDuration = 총 대시 거리
        _dashRemainingDistance = _playerStats.DashSpeed * _playerStats.DashDuration;
        float dashHoldDuration = GetDashVisualHoldDuration();
        StartDashActionLock(currentTick, dashHoldDuration);
        StartDashVisualRotationLock(currentTick, dashHoldDuration);
        ApplyDashVisualRotation();

        // 대시 쿨다운 보너스 적용 (감소할수록 쿨다운 빠름)
        var cardSystem = GetComponent<PlayerCardSystem>();
        float cdMultiplier = cardSystem?.GetDashCooldownMultiplier() ?? 1f;
        float finalCooldown = _playerStats.DashCooldown * cdMultiplier;
        uint dashCooldownTicks = (uint)Mathf.CeilToInt(finalCooldown * TimeManager.TickRate);
        _dashCooldownEndTick = currentTick + dashCooldownTicks;

        if (IsServerInitialized)
        {
            cardSystem?.NotifyDash(this);
        }

        if (canCreateVisualEvent && IsOwner)
        {
            _animationController?.PlayDashPredicted(currentTick, _dashDirection, dashHoldDuration);
        }

        // 서버에서 다른 클라이언트에 대시 상태 알림 (이펙트/애니메이션 트리거용)
        if (IsServerInitialized)
        {
            SyncIsDashing.Value = true;
            SyncIsDashing.Value = false;
            _animationController?.PlayDashServer(currentTick, _dashDirection, dashHoldDuration);
            RPC_PlayDashAudio();
        }
        else if (canCreateVisualEvent && !IsOwner)
        {
            _animationController?.PlayDashPredicted(currentTick, _dashDirection, dashHoldDuration);
        }
    }

    /// <summary>
    /// 진행 중인 대시 이동을 즉시 취소합니다.
    /// </summary>
    public void CancelDashMovement()
    {
        if (_dashRemainingDistance <= 0f && _dashDirection.sqrMagnitude <= 0.0001f && !IsDashActionLocked)
        {
            return;
        }

        _dashRemainingDistance = 0f;
        _dashDirection = Vector3.zero;
        ClearDashVisualRotationLock();
        ClearDashActionLock();
        _animationController?.CancelDashVisual(false);

        if (!_isControlledSkillMoving && _skillRemainingDistance <= 0f)
        {
            _currentVelocity = Vector3.zero;
        }

        if (IsServerInitialized)
        {
            SyncIsDashing.Value = false;
        }
    }

    /// <summary>
    /// 카드 은신 등 외부 상태에 맞춰 Ground Ring 렌더링을 숨기거나 복구합니다.
    /// </summary>
    /// <param name="isSuppressed">렌더링 숨김 여부입니다.</param>
    public void SetGroundRingRenderSuppressed(bool isSuppressed)
    {
        _isGroundRingRenderSuppressed = isSuppressed;
        ApplyGroundRingRenderSuppression();
    }

    /// <summary>
    /// 생존 상태에 맞춰 Ground Ring 표시 여부를 갱신합니다.
    /// </summary>
    /// <param name="isAlive">플레이어 생존 여부입니다.</param>
    public void SetGroundRingAliveState(bool isAlive)
    {
        _isGroundRingDeathSuppressed = !isAlive;
        ApplyGroundRingRenderSuppression();
    }

    /// <summary>
    /// 카드 효과로 대시 쿨타임을 즉시 초기화합니다.
    /// </summary>
    /// <returns>실제로 남아 있던 대시 쿨타임을 초기화했으면 true입니다.</returns>
    public bool ResetDashCooldown()
    {
        if (!IsServerInitialized || TimeManager == null)
        {
            return false;
        }

        if (_dashCooldownEndTick <= TimeManager.Tick)
        {
            return false;
        }

        _dashCooldownEndTick = TimeManager.Tick;
        return true;
    }

    /// <summary>
    /// 카드 페널티로 현재 대시 쿨타임에 추가 시간을 더합니다.
    /// </summary>
    /// <param name="seconds">추가할 대시 쿨타임 초입니다.</param>
    public void AddDashCooldownPenalty(float seconds)
    {
        if (!IsServerInitialized || TimeManager == null || seconds <= 0f)
        {
            return;
        }

        uint currentTick = TimeManager.Tick;
        uint baseEndTick = _dashCooldownEndTick > currentTick
            ? _dashCooldownEndTick
            : currentTick;
        uint penaltyTicks = (uint)Mathf.CeilToInt(seconds * (float)TimeManager.TickRate);
        _dashCooldownEndTick = baseEndTick + penaltyTicks;
    }

    /// <summary>
    /// 타 클라이언트 대시 상태 변경 시 호출
    /// </summary>
    private void OnSyncIsDashingChanged(bool prev, bool next, bool asServer)
    {
        // 서버에서는 상태를 직접 관리하므로 무시
        if (asServer) return;

        // Owner가 아닌 클라이언트에서 대시 애니메이션이나 이펙트 재생
        if (!IsOwner && _animationController != null)
        {
            // TODO: 대시 애니메이션이나 이펙트가 있다면 여기서 재생
            // _animationController.SetDashing(next);
        }
    }

    [ObserversRpc]
    private void RPC_PlayDashAudio()
    {
        AudioManager.Instance?.PlayAttachedOneShot(_dashAudioCue, transform, Vector3.up);
    }

    private float GetDashVisualHoldDuration()
    {
        if (_playerStats == null)
        {
            return 0f;
        }

        return Mathf.Max(_playerStats.DashDuration, 0f);
    }

    private void StartDashActionLock(uint currentTick, float dashHoldDuration)
    {
        float lockDuration = dashHoldDuration;
        if (_animationController != null)
        {
            lockDuration = _animationController.GetDashActionLockDuration(dashHoldDuration);
        }

        uint lockTicks = (uint)Mathf.CeilToInt(Mathf.Max(lockDuration, 0.01f) * TimeManager.TickRate);
        _isDashActionLocked = true;
        _dashActionLockEndTick = currentTick + lockTicks;
    }

    private void ClearDashActionLock()
    {
        _isDashActionLocked = false;
        _dashActionLockEndTick = 0u;
    }

    private void StartDashVisualRotationLock(uint currentTick, float dashHoldDuration)
    {
        float lockDuration = dashHoldDuration;
        if (_animationController != null)
        {
            lockDuration = _animationController.GetDashVisualDuration(dashHoldDuration);
        }

        uint lockTicks = (uint)Mathf.CeilToInt(Mathf.Max(lockDuration, 0.01f) * TimeManager.TickRate);
        _isDashVisualRotationLocked = true;
        _dashVisualRotationLockEndTick = currentTick + lockTicks;
    }

    private void StartDashEndVisualRotationLock(uint currentTick)
    {
        float lockDuration = 0.5f;
        if (_animationController != null)
        {
            lockDuration = _animationController.GetDashEndVisualDuration();
        }

        uint lockTicks = (uint)Mathf.CeilToInt(Mathf.Max(lockDuration, 0.01f) * TimeManager.TickRate);
        _isDashVisualRotationLocked = true;
        _dashVisualRotationLockEndTick = currentTick + lockTicks;
    }

    private void ClearDashVisualRotationLock()
    {
        _isDashVisualRotationLocked = false;
        _dashVisualRotationLockEndTick = 0u;
        _dashVisualDirection = Vector3.zero;
    }

    #endregion

    #region Skill Movement

    /// <summary>
    /// 다음 CSP Replicate Tick에서 스킬 전진 이동을 시작하도록 예약합니다.
    /// </summary>
    /// <param name="direction">스킬 전진 방향입니다.</param>
    /// <param name="distance">스킬 전진 이동 총 거리입니다.</param>
    /// <param name="duration">스킬 전진 이동 지속 시간입니다.</param>
    /// <returns>예약에 성공하면 true를 반환합니다.</returns>
    public bool QueueSkillMovement(Vector3 direction, float distance, float duration)
    {
        if (!IsOwner)
        {
            return false;
        }

        if (!GameStateGate.CanUseWeaponActions() || IsHardCrowdControlActive)
        {
            return false;
        }

        if (distance < 0f || duration <= 0f)
        {
            return false;
        }

        Vector3 flatDirection = direction;
        flatDirection.y = 0f;
        if (flatDirection.sqrMagnitude <= 0.01f)
        {
            flatDirection = transform.forward;
            flatDirection.y = 0f;
        }

        flatDirection = flatDirection.sqrMagnitude > 0.01f ? flatDirection.normalized : Vector3.forward;

        _pendingSkillMoveStart = true;
        _pendingSkillMoveDirection = flatDirection;
        _pendingSkillMoveDistance = distance;
        _pendingSkillMoveDuration = duration;

        return true;
    }

    /// <summary>
    /// Replicate 데이터에 포함된 스킬 전진 이동 시작 요청을 처리합니다.
    /// </summary>
    private void TryStartReplicatedSkillMovement(MoveReplicateData rd, ReplicateState state)
    {
        Vector3 direction = rd.SkillMoveDirection;
        float distance = rd.SkillMoveDistance;
        float duration = rd.SkillMoveDuration;
        if (IsServerInitialized)
        {
            if (_networkedWeapon == null)
            {
                return;
            }

            if (!_networkedWeapon.TryConsumeAuthoritativeSkillMovementStart(
                    rd.SkillMoveDirection,
                    out direction,
                    out distance,
                    out duration,
                    out _))
            {
                return;
            }
        }
        else
        {
            if (distance < 0f || duration <= 0f)
            {
                return;
            }
        }

        StartSkillMovement(direction, distance, duration);
    }

    /// <summary>
    /// 스킬 전진을 시작합니다. CSP Replicate 또는 서버 권위 스킬 처리에서 호출됩니다.
    /// </summary>
    /// <param name="direction">스킬 전진 방향입니다.</param>
    /// <param name="distance">스킬 전진 이동 총 거리입니다.</param>
    /// <param name="duration">스킬 전진 이동 지속 시간입니다.</param>
    /// <returns>스킬 전진 시작에 성공하면 true를 반환합니다.</returns>
    public bool StartSkillMovement(Vector3 direction, float distance, float duration)
    {
        if (!GameStateGate.CanUseWeaponActions())
        {
            return false;
        }

        if (IsHardCrowdControlActive)
        {
            return false;
        }

        if (IsSkillMoving)
        {
            return false; // 이미 스킬 이동 중이면 무시
        }

        CancelDashMovement();

        _skillDirection = direction.sqrMagnitude > 0.01f ? direction.normalized : transform.forward;
        _skillDirection.y = 0f;
        if (_skillDirection.sqrMagnitude <= 0.01f)
        {
            _skillDirection = transform.forward;
            _skillDirection.y = 0f;
        }
        _skillDirection = _skillDirection.sqrMagnitude > 0.01f ? _skillDirection.normalized : Vector3.forward;
        transform.rotation = Quaternion.LookRotation(_skillDirection);
        float resolvedDistance = Mathf.Max(distance, 0f);
        _skillRemainingDistance = resolvedDistance;
        _skillMoveSpeed = resolvedDistance / Mathf.Max(duration, 0.1f);

        return true;
    }

    /// <summary>
    /// 스킬 전진을 강제 종료합니다.
    /// </summary>
    public void StopSkillMovement()
    {
        _skillRemainingDistance = 0f;
    }

    /// <summary>
    /// 이동 입력으로 조향하고 현재 정면으로 전진하는 스킬 이동을 시작합니다.
    /// </summary>
    public void StartControlledSkillMovement(float moveSpeedMultiplier, float turnSpeedMultiplier)
    {
        if (!GameStateGate.CanUseWeaponActions()) return;
        if (IsHardCrowdControlActive) return;

        CancelDashMovement();

        _isControlledSkillMoving = true;
        _controlledSkillMoveSpeedMultiplier = Mathf.Max(moveSpeedMultiplier, 0f);
        _controlledSkillTurnSpeedMultiplier = Mathf.Max(turnSpeedMultiplier, 0f);
        _skillRemainingDistance = 0f;
    }

    /// <summary>
    /// 조작형 스킬 이동을 종료합니다.
    /// </summary>
    public void StopControlledSkillMovement()
    {
        _isControlledSkillMoving = false;
        _controlledSkillMoveSpeedMultiplier = 1f;
        _controlledSkillTurnSpeedMultiplier = 1f;
    }

    #endregion

    #region Helpers

    private void InitializeDefaultPlayerId()
    {
        if (GameStateManager.Instance != null && GameStateManager.Instance.CurrentGameMode == GameMode.PracticeRange)
        {
            PlayerID = "Player";
            return;
        }

        PlayerID = $"Player_{OwnerId}";
    }

    private void BindIdentityDisplayNameSync()
    {
        if (_identityRegistrar == null)
        {
            _identityRegistrar = GetComponent<PlayerIdentityRegistrar>();
        }

        if (_identityRegistrar == null)
        {
            return;
        }

        _identityRegistrar.PlayerDisplayName.OnChange -= OnPlayerDisplayNameChanged;
        _identityRegistrar.PlayerDisplayName.OnChange += OnPlayerDisplayNameChanged;
        _identityRegistrar.PlayerGuestId.OnChange -= OnPlayerGuestIdChanged;
        _identityRegistrar.PlayerGuestId.OnChange += OnPlayerGuestIdChanged;
        ApplyIdentityDisplayName(_identityRegistrar.PlayerDisplayName.Value);
    }

    private void UnbindIdentityDisplayNameSync()
    {
        if (_identityRegistrar == null)
        {
            return;
        }

        _identityRegistrar.PlayerDisplayName.OnChange -= OnPlayerDisplayNameChanged;
        _identityRegistrar.PlayerGuestId.OnChange -= OnPlayerGuestIdChanged;
    }

    private void OnPlayerDisplayNameChanged(string prev, string next, bool asServer)
    {
        _ = prev;
        _ = asServer;
        ApplyIdentityDisplayName(next);
    }

    private void OnPlayerGuestIdChanged(string prev, string next, bool asServer)
    {
        _ = prev;
        _ = next;
        _ = asServer;
        ApplyIdentityDisplayName(_identityRegistrar != null ? _identityRegistrar.PlayerDisplayName.Value : string.Empty);
    }

    private void ApplyIdentityDisplayName(string displayName)
    {
        if (ShouldUsePracticeGuestFallbackName())
        {
            PlayerID = "Player";
            return;
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            return;
        }

        PlayerID = displayName.Trim();
    }

    private bool ShouldUsePracticeGuestFallbackName()
    {
        if (_identityRegistrar == null || string.IsNullOrWhiteSpace(_identityRegistrar.PlayerGuestId.Value))
        {
            return false;
        }

        if (GameStateManager.Instance == null)
        {
            return false;
        }

        return GameModeCatalog.IsPracticeMode(GameStateManager.Instance.CurrentGameMode);
    }


    /// <summary>
    /// 서버 권한 봇 입력 소스를 설정합니다.
    /// </summary>
    /// <param name="commandSourceBehaviour">`IBotCommandSource`를 구현한 봇 컴포넌트입니다.</param>
    public void SetServerBotCommandSource(MonoBehaviour commandSourceBehaviour)
    {
        if (commandSourceBehaviour == null)
        {
            ClearServerBotCommandSource();
            return;
        }

        if (commandSourceBehaviour is not IBotCommandSource commandSource)
        {
            Debug.LogWarning($"[PlayerController] 서버 봇 입력 소스가 IBotCommandSource를 구현하지 않았습니다. Source={commandSourceBehaviour.name}");
            ClearServerBotCommandSource();
            return;
        }

        _serverBotCommandSourceBehaviour = commandSourceBehaviour;
        _serverBotCommandSource = commandSource;
    }

    /// <summary>
    /// 서버 권한 봇 입력 소스를 해제합니다.
    /// </summary>
    public void ClearServerBotCommandSource()
    {
        _serverBotCommandSourceBehaviour = null;
        _serverBotCommandSource = null;
    }

    /// <summary>
    /// 지정한 소스가 현재 봇 입력 소스와 같으면 해제합니다.
    /// </summary>
    /// <param name="commandSourceBehaviour">비교할 입력 소스 컴포넌트입니다.</param>
    public void ClearServerBotCommandSourceIfMatches(MonoBehaviour commandSourceBehaviour)
    {
        if (commandSourceBehaviour == null || _serverBotCommandSourceBehaviour != commandSourceBehaviour)
        {
            return;
        }

        ClearServerBotCommandSource();
    }

    /// <summary>
    /// 서버 권한 봇 입력 소스가 활성 상태인지 반환합니다.
    /// </summary>
    public bool HasActiveServerBotCommandSource =>
        IsServerInitialized
        && _serverBotCommandSource != null
        && _serverBotCommandSourceBehaviour != null
        && _serverBotCommandSourceBehaviour.isActiveAndEnabled;

    private void SpawnGroundRing()
    {
        if (_groundRingInstance != null) return;

        GameObject ringObj = Instantiate(_groundRingPrefab);

        // PredictionSmoother로 보간되는 GraphicalRoot에 부착해 다른 시각과 함께 부드럽게 움직이도록 함.
        Transform parent = ResolveGraphicalParent();
        ringObj.transform.SetParent(parent, false);

        ringObj.transform.localPosition = Vector3.zero;

        DisableGroundRingColliders(ringObj);

        _groundRingInstance = ringObj.GetComponent<GroundRingRotator>();

        if (_groundRingInstance != null)
        {
            _groundRingInstance.Initialize(this, IsOwner);
            _isGroundRingDeathSuppressed = _playerCombat != null && !_playerCombat.IsAlive;
            ApplyGroundRingRenderSuppression();
        }
    }

    private void ApplyGroundRingRenderSuppression()
    {
        bool shouldSuppress = _isGroundRingRenderSuppressed || _isGroundRingDeathSuppressed;
        _groundRingInstance?.SetExternalRenderSuppressed(shouldSuppress);
    }

    private void DisableGroundRingColliders(GameObject ringObj)
    {
        if (ringObj == null)
        {
            return;
        }

        Collider[] colliders = ringObj.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider targetCollider = colliders[i];
            if (targetCollider == null)
            {
                continue;
            }

            // Ground Ring은 시각 표시 전용이므로 조준/FOV/투사체 판정을 가로막지 않아야 합니다.
            targetCollider.enabled = false;
        }
    }

    /// <summary>
    /// 시각 자식들이 부착될 부모(GraphicalRoot)를 찾습니다.
    /// NetworkObject.GraphicalObject 우선, 없으면 이름으로 검색, 그래도 없으면 root fallback.
    /// </summary>
    private Transform ResolveGraphicalParent()
    {
        return PlayerVisualAnchorUtility.Resolve(transform);
    }

    public void SetMoveSpeedMultiplier(float multiplier)
    {
        _moveSpeedMultiplier = multiplier;
    }

    /// <summary>
    /// 외부 시스템에서 플레이어의 입력 수집과 CSP 이동 처리를 잠그거나 해제합니다.
    /// </summary>
    /// <param name="isLocked">true이면 현재 이동 상태를 정지하고 이후 이동 Tick을 무시합니다.</param>
    public void SetExternalMovementLocked(bool isLocked)
    {
        if (_isExternalMovementLocked == isLocked)
        {
            return;
        }

        _isExternalMovementLocked = isLocked;

        if (_isExternalMovementLocked)
        {
            StopGameplayMovement();
        }
        else
        {
            ResetInputState();
        }
    }

    private float GetStatusMoveSpeedMultiplier()
    {
        return _statusEffectController != null
            ? _statusEffectController.GetMovementSpeedMultiplier()
            : 1f;
    }

    private float GetStatusEffectRemainingDuration(StatusEffectType type)
    {
        return _statusEffectController != null
            ? _statusEffectController.GetStatusRemainingDuration(type)
            : 0f;
    }

    private float GetStatusEffectMagnitude(StatusEffectType type)
    {
        return _statusEffectController != null
            ? _statusEffectController.GetStatusMagnitude(type)
            : 0f;
    }

    private float GetClientSlowRefreshDuration(float sourceDuration)
    {
        return Mathf.Max(sourceDuration, SLOW_EFFECT_CLIENT_MIN_REFRESH_DURATION);
    }

    private Vector3 ConsumeHitKnockbackMovement(float delta)
    {
        if (!IsHitKnockbackActive())
        {
            ClearHitKnockback();
            return Vector3.zero;
        }

        float previousProgress = EvaluateHitKnockbackProgress(_hitKnockbackElapsedTime, _hitKnockbackDuration);
        _hitKnockbackElapsedTime = Mathf.Min(
            _hitKnockbackElapsedTime + Mathf.Max(delta, 0f),
            _hitKnockbackDuration);
        float nextProgress = EvaluateHitKnockbackProgress(_hitKnockbackElapsedTime, _hitKnockbackDuration);
        float moveDistance = Mathf.Max(0f, _hitKnockbackTotalDistance * (nextProgress - previousProgress));

        if (moveDistance <= 0.0001f)
        {
            if (_hitKnockbackElapsedTime >= _hitKnockbackDuration)
            {
                ClearHitKnockback();
            }

            return Vector3.zero;
        }

        Vector3 displacement = ResolveExternalDisplacement(
            _hitKnockbackDirection,
            moveDistance,
            _hitKnockbackBlockLayers);

        if (displacement.sqrMagnitude <= 0.000001f)
        {
            ClearHitKnockback();
            return Vector3.zero;
        }

        if (_hitKnockbackElapsedTime >= _hitKnockbackDuration)
        {
            ClearHitKnockback();
        }

        return displacement;
    }

    private bool IsHitKnockbackActive()
    {
        return _hitKnockbackTotalDistance > 0f &&
               _hitKnockbackDuration > 0f &&
               _hitKnockbackElapsedTime < _hitKnockbackDuration &&
               _hitKnockbackDirection.sqrMagnitude > 0.0001f;
    }

    private float CalculateHitKnockbackRemainingDistance()
    {
        if (!IsHitKnockbackActive())
        {
            return 0f;
        }

        float progress = EvaluateHitKnockbackProgress(_hitKnockbackElapsedTime, _hitKnockbackDuration);
        return _hitKnockbackTotalDistance * Mathf.Clamp01(1f - progress);
    }

    private static float EvaluateHitKnockbackProgress(float elapsedTime, float duration)
    {
        if (duration <= 0f)
        {
            return 1f;
        }

        float normalizedTime = Mathf.Clamp01(elapsedTime / duration);
        float inverse = 1f - normalizedTime;
        return 1f - inverse * inverse * inverse;
    }

    private void ClearHitKnockback()
    {
        _hitKnockbackDirection = Vector3.zero;
        _hitKnockbackTotalDistance = 0f;
        _hitKnockbackElapsedTime = 0f;
        _hitKnockbackDuration = 0f;
        _hitKnockbackBlockLayers = default;
    }

    private void ApplyCharacterMovement(Vector3 moveVector)
    {
        if (moveVector.sqrMagnitude <= 0.0000001f)
        {
            return;
        }

        if (_characterController != null && _characterController.enabled)
        {
            _characterController.Move(moveVector);
            return;
        }

        transform.position += moveVector;
    }

    private static Vector3 ResolveFlatDirection(Vector3 direction)
    {
        Vector3 flatDirection = direction;
        flatDirection.y = 0f;
        return flatDirection.sqrMagnitude > 0.0001f
            ? flatDirection.normalized
            : Vector3.zero;
    }

    private static LayerMask CreateLayerMask(int value)
    {
        LayerMask layerMask = default;
        layerMask.value = value;
        return layerMask;
    }

    private static LayerMask GetDefaultHitKnockbackBlockLayers()
    {
        return LayerMask.GetMask("Wall", "LootBox", "MapObject");
    }

    private Vector3 ResolveExternalDisplacement(Vector3 direction, float distance, LayerMask blockLayers)
    {
        Vector3 flatDirection = direction;
        flatDirection.y = 0f;
        if (flatDirection.sqrMagnitude <= 0.0001f)
        {
            flatDirection = transform.forward;
            flatDirection.y = 0f;
        }

        if (flatDirection.sqrMagnitude <= 0.0001f)
        {
            return Vector3.zero;
        }

        flatDirection.Normalize();
        float resolvedDistance = Mathf.Max(distance, 0f);
        if (blockLayers.value != 0)
        {
            float radius = _characterController != null
                ? Mathf.Max(_characterController.radius * 0.8f, 0.1f)
                : 0.3f;
            Vector3 origin = transform.position + Vector3.up * radius;
            if (Physics.SphereCast(
                    origin,
                    radius,
                    flatDirection,
                    out RaycastHit hit,
                    resolvedDistance,
                    blockLayers,
                    QueryTriggerInteraction.Ignore))
            {
                resolvedDistance = Mathf.Max(hit.distance - 0.05f, 0f);
            }
        }

        return flatDirection * resolvedDistance;
    }

    private void ApplyReconciledSlowEffect(MoveReconcileData rd)
    {
        if (_statusEffectController == null)
        {
            return;
        }

        if (rd.SlowRemainingDuration > 0f && rd.SlowMagnitude > 0f)
        {
            _statusEffectController.ApplyStatusEffect(
                StatusEffectType.Slow,
                GetClientSlowRefreshDuration(rd.SlowRemainingDuration),
                rd.SlowMagnitude);
            return;
        }

        _statusEffectController.ClearStatusEffect(StatusEffectType.Slow);
    }

    private bool IsInputLockedByNonControlledSkill()
    {
        if (_networkedWeapon == null ||
            !_networkedWeapon.IsUsingSkill.Value ||
            _networkedWeapon.CurrentWeaponData is not MeleeWeaponData meleeData ||
            meleeData.SkillData == null)
        {
            return false;
        }

        return meleeData.SkillData.ActivationMode == SkillActivationMode.AimRelease;
    }

    private void ResetInputState()
    {
        _inputMoveDirection = Vector3.zero;
        _inputAimDirection = Vector3.zero;
        _inputDashPressed = false;
        _inputAimHeld = false;
        _inputFireHeld = false;
    }

    private void StopGameplayMovement()
    {
        ResetInputState();
        ClearPendingSkillMovement();
        _currentVelocity = Vector3.zero;
        _dashRemainingDistance = 0f;
        _dashDirection = Vector3.zero;
        ClearDashActionLock();
        ClearDashVisualRotationLock();
        ClearHitKnockback();
        _animationController?.CancelDashVisual(false);
        _skillRemainingDistance = 0f;
        StopControlledSkillMovement();
        if (IsServerInitialized)
        {
            SyncIsDashing.Value = false;
        }
    }

    private void ClearPendingSkillMovement()
    {
        _pendingSkillMoveStart = false;
        _pendingSkillMoveDirection = Vector3.zero;
        _pendingSkillMoveDistance = 0f;
        _pendingSkillMoveDuration = 0f;
    }







    #endregion
}
