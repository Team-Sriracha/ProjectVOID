using FishNet;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using ProjectVoid.Bots;
using UnityEngine;

/// <summary>
/// 플레이어의 조준, 회전, 발사를 처리합니다.
/// 좌클릭 발사, 우클릭 조준
/// </summary>
public class PlayerAimController : NetworkBehaviour
{
    #region Constants

    private const float INPUT_REJECT_FEEDBACK_COOLDOWN = 0.15f;
    private const float MOBILE_BALLISTIC_CANCEL_THRESHOLD = 0.05f;
    private const float MOBILE_BALLISTIC_CENTER_RADIUS_RATIO = 0.2f;
    private const float SECURITY_CAMERA_MOBILE_INSTALL_THRESHOLD = 0.95f;
    private const float SECURITY_CAMERA_MOBILE_INSTALL_RESET_THRESHOLD = 0.75f;
    private const float USABLE_COMMIT_FALLBACK_RATIO = 0.55f;
    private const float USABLE_PENDING_TIMEOUT_PADDING = 0.75f;

    #endregion

    #region Serialized Fields

    [Header("컴포넌트 참조")]
    [SerializeField] private AimVisualizer _aimVisualizer;
    [SerializeField] private NetworkedWeapon _weapon;
    [SerializeField] private PlayerInventory _inventory;
    [SerializeField] private PlayerAnimationController _animationController;

    [Header("사운드")]
    [SerializeField] private AudioCue _inputRejectedAudioCue;

    #endregion

    #region SyncVars

    public readonly SyncVar<bool> IsAiming = new();
    public readonly SyncVar<Vector3> AimDirection = new();

    // 발사 시점의 방향이 흔들리지 않도록 마지막 유효한 조준 방향을 저장하여 사용
    private readonly SyncVar<Vector3> LastValidAimDirection = new();

    #endregion

    #region Properties

    public bool IsUsableUseLocked => _serverPendingUsableUse || _localPendingUsableAnimationCommit;

    /// <summary>
    /// 로컬 Owner의 커서 표시 기준 조준 상태를 반환합니다.
    /// </summary>
    public bool IsLocalCursorAiming { get; private set; }

    #endregion

    #region Private Fields

    private Rigidbody _rb;
    private PlayerCardSystem _cardSystem;

    // 입력 캐시 (서버에서 사용)
    private Vector3 _serverAimDirection;
    private bool _serverAimPressed;
    private bool _serverAttackHeld;
    private bool _serverFirePressed;
    private bool _serverReloadPressed;
    private bool _serverDropWeaponPressed;

    // 스킬 조준 상태
    private bool _serverSkillHeld;
    private bool _serverSkillPressed;
    private bool _serverSkillReleased;
    private Vector3 _skillAimDirection;
    private Vector3 _skillAimWorldPoint;
    private bool _serverHasSkillAimWorldPoint;
    private Vector3 _serverAimWorldPoint;
    private bool _serverHasAimWorldPoint;
    private bool _serverBallisticAimHeld;
    private bool _serverBallisticAimReleased;
    private Vector3 _serverCachedBallisticAimDirection;
    private Vector3 _serverCachedBallisticAimWorldPoint;
    private bool _serverHasCachedBallisticAimWorldPoint;
    private float _serverCachedBallisticChargeNormalized = 1f;
    private float _serverBallisticChargeNormalized = 1f;
    private bool _serverBallisticInputFromMobile;
    private bool _serverCachedBallisticInputFromMobile;
    private float _localBallisticAimHeldTime;
    private float _localBallisticChargeNormalized = 1f;
    private bool _localBallisticAimHeld;
    private bool _localBallisticAimCanceledUntilRelease;
    private bool _localBallisticFireReleased;
    private bool _mobileBallisticReleaseArmed;
    private bool _localSecurityCameraMobileInstallLatched;
    private bool _localSkillHeld;
    private bool _mobileAimActive;
    private float _nextRejectedFeedbackTime;
    private bool _serverPendingUsableUse;
    private int _serverPendingUsableSlotIndex = -1;
    private int _serverPendingUsableItemObjectId;
    private Vector3 _serverPendingUsableAimDirection;
    private float _serverPendingUsableChargeNormalized = 1f;
    private float _serverPendingUsableLaunchHeight = -1f;
    private float _serverPendingUsableCommitTime;
    private float _serverPendingUsableExpireTime;
    private bool _localPendingUsableAnimationCommit;
    private Coroutine _usableUseVisualCoroutine;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        if (_aimVisualizer == null) _aimVisualizer = GetComponent<AimVisualizer>();
        if (_weapon == null) _weapon = GetComponent<NetworkedWeapon>();
        if (_inventory == null) _inventory = GetComponent<PlayerInventory>();
        if (_animationController == null) _animationController = GetComponent<PlayerAnimationController>();
        _cardSystem = GetComponent<PlayerCardSystem>();
    }

    #endregion

    #region Server Bot Input

    /// <summary>
    /// 서버 권한 봇의 조준/전투 명령을 실제 플레이어 입력 파이프라인에 주입합니다.
    /// </summary>
    /// <param name="commandFrame">현재 Tick/Frame에 사용할 봇 명령입니다.</param>
    public void ApplyServerBotCommand(BotCommandFrame commandFrame)
    {
        if (!IsServerInitialized)
        {
            return;
        }

        if (!GameStateGate.CanProcessAim())
        {
            ClearServerInputState(clearSkillInput: true);
            return;
        }

        Vector3 aimDirection = ResolveServerBotAimDirection(commandFrame.AimDirection);
        Vector3 aimWorldPoint = commandFrame.HasAimWorldPoint ? commandFrame.AimWorldPoint : Vector3.zero;
        bool hasAimWorldPoint = commandFrame.HasAimWorldPoint && aimWorldPoint != Vector3.zero;
        UsableItemData selectedUsable = _inventory != null ? _inventory.GetSelectedUsableItemData() : null;
        bool hasBallisticContext = HasBallisticContext(selectedUsable);
        bool fireRequested = commandFrame.FirePressed || commandFrame.FireHeld;
        bool ballisticAimHeld = hasBallisticContext && (commandFrame.AimHeld || fireRequested);
        bool ballisticAimReleased = hasBallisticContext && fireRequested;

        _serverAimDirection = aimDirection;
        _serverAimWorldPoint = aimWorldPoint;
        _serverHasAimWorldPoint = hasAimWorldPoint;
        _serverAimPressed = commandFrame.AimHeld;
        _serverAttackHeld = hasBallisticContext ? false : commandFrame.FireHeld;
        _serverBallisticAimHeld = ballisticAimHeld;
        _serverBallisticInputFromMobile = false;
        _serverBallisticChargeNormalized = Mathf.Clamp01(commandFrame.BallisticChargeNormalized);

        if (commandFrame.FirePressed || (!hasBallisticContext && commandFrame.FireHeld))
        {
            _serverFirePressed = true;
        }

        if (commandFrame.ReloadPressed)
        {
            _serverReloadPressed = true;
        }

        if (commandFrame.DropWeaponPressed)
        {
            _serverDropWeaponPressed = true;
        }

        if (ballisticAimHeld)
        {
            CacheServerBallisticAim(aimDirection, aimWorldPoint, hasAimWorldPoint, _serverBallisticChargeNormalized);
        }

        if (ballisticAimReleased)
        {
            _serverBallisticAimReleased = true;
        }

        _serverSkillHeld = commandFrame.SkillHeld;
        if (commandFrame.SkillPressed)
        {
            _serverSkillPressed = true;
        }

        if (commandFrame.SkillReleased)
        {
            _serverSkillReleased = true;
        }

        if ((commandFrame.SkillHeld || commandFrame.SkillPressed || commandFrame.SkillReleased) &&
            aimDirection.sqrMagnitude > 0.01f)
        {
            _skillAimDirection = aimDirection;
        }

        if ((commandFrame.SkillHeld || commandFrame.SkillPressed || commandFrame.SkillReleased) && hasAimWorldPoint)
        {
            _skillAimWorldPoint = aimWorldPoint;
            _serverHasSkillAimWorldPoint = true;
        }
    }

    private Vector3 ResolveServerBotAimDirection(Vector3 aimDirection)
    {
        aimDirection.y = 0f;
        if (aimDirection.sqrMagnitude > 0.01f)
        {
            return aimDirection.normalized;
        }

        Vector3 fallbackForward = transform.forward;
        fallbackForward.y = 0f;
        return fallbackForward.sqrMagnitude > 0.01f
            ? fallbackForward.normalized
            : Vector3.forward;
    }

    private void CacheServerBallisticAim(
        Vector3 aimDirection,
        Vector3 aimWorldPoint,
        bool hasAimWorldPoint,
        float ballisticChargeNormalized)
    {
        if (aimDirection.sqrMagnitude > 0.01f)
        {
            _serverCachedBallisticAimDirection = aimDirection.normalized;
        }

        _serverCachedBallisticAimWorldPoint = aimWorldPoint;
        _serverHasCachedBallisticAimWorldPoint = hasAimWorldPoint;
        _serverCachedBallisticChargeNormalized = Mathf.Clamp01(ballisticChargeNormalized);
        _serverCachedBallisticInputFromMobile = false;
    }

    #endregion

    #region Fishnet Lifecycle

    private void Update()
    {
        // 클라이언트: 입력 수집 및 서버로 전송
        if (IsOwner)
        {
            // 플레이 상태에서만 입력을 전송하며, 카운트다운이나 사망 상태 등에서는 입력 차단
            var combat = GetComponent<PlayerCombat>();
            var playerController = GetComponent<PlayerController>();
            bool isDead = combat != null && !combat.IsAlive;
            bool isDraggingItem = ItemPickupEntry.IsAnyItemDragging; // 인벤토리 드래그 중 입력 차단

            if (!GameStateGate.CanProcessAim() ||
                isDead ||
                isDraggingItem ||
                (playerController != null && playerController.IsHardCrowdControlActive))
            {
                // 입력 차단 시 빈 데이터를 전송하여 서버에서도 동작 중지
                IsLocalCursorAiming = false;
                ResetLocalAimInputState();
                SendAimInputToServer(Vector3.zero, Vector3.zero, false, false, false, false, false, false, false, false, false, 1f);
                SendSkillInputToServer(false, false, false, Vector3.zero, false, Vector3.zero);
            }
            else
            {
                var inputHandler = GetComponent<PlayerInputHandler>();
                if (inputHandler != null)
                {
                    HandleUsableSlotSelection(inputHandler);

                    UsableItemData selectedUsable = _inventory != null ? _inventory.GetSelectedUsableItemData() : null;
                    bool hasSelectedSecurityCamera = selectedUsable != null && selectedUsable.IsSecurityCameraDeployable;
                    Vector3 aimDir = hasSelectedSecurityCamera
                        ? GetSecurityCameraPlacementDirection()
                        : GetResolvedLocalAimDirection(inputHandler, selectedUsable);
                    bool regularAimPressed = inputHandler.IsAimPressed();
                    bool attackHeld = inputHandler.IsAttackHeld();
                    bool rawAttackHeld = inputHandler.IsRawAttackHeld();
                    bool firePressed = inputHandler.IsFirePressed();
                    bool isMobile = MobileUIManager.IsForceMobile || Application.isMobilePlatform;

                    if (playerController != null && playerController.IsDashActionLocked)
                    {
                        // 대시 중에는 조준/공격/스킬/아이템 사용 입력을 모두 무시합니다.
                        IsLocalCursorAiming = false;
                        ResetLocalAimInputState();
                        SendAimInputToServer(
                            Vector3.zero,
                            Vector3.zero,
                            false,
                            false,
                            false,
                            false,
                            false,
                            false,
                            false,
                            false,
                            false,
                            1f);
                        SendSkillInputToServer(false, false, false, Vector3.zero, false, Vector3.zero);
                        RenderLocalAimVisualizer();
                        return;
                    }

                    if (hasSelectedSecurityCamera)
                    {
                        regularAimPressed = false;
                        attackHeld = false;
                        rawAttackHeld = false;
                        firePressed = isMobile
                            ? GetSecurityCameraMobileInstallPressed(inputHandler)
                            : firePressed;
                    }
                    else
                    {
                        _localSecurityCameraMobileInstallLatched = false;
                    }

                    bool reloadPressed = inputHandler.IsReloadPressed();
                    bool dropWeaponPressed = inputHandler.IsDropWeaponPressed();
                    bool rawBallisticAimHeld = GetRawLocalBallisticAimHeld(selectedUsable, inputHandler, regularAimPressed, rawAttackHeld);
                    bool hasReleaseUseContext = HasReleaseUseContext(selectedUsable);
                    bool hasMobileBallisticContext = isMobile && hasReleaseUseContext;
                    bool mobileStickActive = hasMobileBallisticContext &&
                                             IsMobileBallisticStickActive(inputHandler);
                    bool mobileAimInputActive = hasMobileBallisticContext &&
                                                rawBallisticAimHeld &&
                                                mobileStickActive;
                    bool mobileAimStartedThisPress = hasMobileBallisticContext &&
                                                     mobileAimInputActive &&
                                                     !_localBallisticAimHeld;
                    bool mobileReleaseFireRequested =
                        hasMobileBallisticContext &&
                        _localBallisticAimHeld &&
                        !rawBallisticAimHeld &&
                        _mobileBallisticReleaseArmed;
                    bool mobileCenterResetRequested =
                        hasMobileBallisticContext &&
                        _localBallisticAimHeld &&
                        rawBallisticAimHeld &&
                        !mobileStickActive;
                    bool ballisticAimBlockedByUiOnStart =
                        hasReleaseUseContext &&
                        !isMobile &&
                        rawBallisticAimHeld &&
                        !_localBallisticAimHeld &&
                        !_localBallisticAimCanceledUntilRelease &&
                        inputHandler.IsPointerOverBlockingUi();
                    bool ballisticAimCanceled = _localBallisticAimCanceledUntilRelease ||
                                               GetLocalBallisticCancelRequested(selectedUsable, inputHandler, regularAimPressed, rawBallisticAimHeld);

                    if (mobileAimStartedThisPress)
                    {
                        _localBallisticAimCanceledUntilRelease = false;
                        _mobileAimActive = false;
                        _mobileBallisticReleaseArmed = false;
                        MobileAimInputState.WasReleasedFromCenter = false;
                        MobileAimInputState.WasReleasedWithFireIntent = false;
                    }

                    if (ballisticAimBlockedByUiOnStart || ballisticAimCanceled)
                    {
                        _localBallisticAimCanceledUntilRelease = true;
                        _mobileAimActive = false;
                        ResetLocalBallisticCharge();
                    }

                    if (mobileCenterResetRequested)
                    {
                        _mobileAimActive = false;
                        ResetLocalBallisticCharge();
                    }

                    bool ballisticHoldInputActive = hasMobileBallisticContext
                        ? mobileAimInputActive
                        : rawBallisticAimHeld;
                    bool ballisticAimHeld = ballisticHoldInputActive && !_localBallisticAimCanceledUntilRelease;

                    // 모바일: 스틱이 중심 밖에 있을 때만 실제 조준 상태로 간주합니다.
                    if (hasMobileBallisticContext)
                    {
                        if (ballisticAimHeld)
                        {
                            _mobileAimActive = true;
                            _mobileBallisticReleaseArmed = true;
                        }
                        else if (rawBallisticAimHeld && !mobileStickActive)
                        {
                            _mobileAimActive = false;
                            _mobileBallisticReleaseArmed = false;
                        }
                    }

                    bool ballisticAimReleased = hasMobileBallisticContext
                        ? (mobileReleaseFireRequested &&
                           !_localBallisticAimCanceledUntilRelease &&
                           !_localBallisticFireReleased)
                        : (_localBallisticAimHeld && !rawBallisticAimHeld &&
                           !_localBallisticAimCanceledUntilRelease);

                    if (ballisticAimReleased)
                    {
                        _localBallisticFireReleased = true;
                    }

                    if (!rawBallisticAimHeld)
                    {
                        _localBallisticAimCanceledUntilRelease = false;
                        _mobileAimActive = false;
                        _localBallisticFireReleased = false;
                        _mobileBallisticReleaseArmed = false;
                        MobileAimInputState.WasReleasedFromCenter = false;
                        MobileAimInputState.WasReleasedWithFireIntent = false;
                    }

                    if (hasReleaseUseContext && !(MobileUIManager.IsForceMobile || Application.isMobilePlatform))
                    {
                        // Why: PC 탄도 무기는 우클릭 조준을 사용하지 않으므로 일반 조준 상태를 강제로 끕니다.
                        regularAimPressed = false;
                    }

                    Vector3 aimWorldPoint = inputHandler.TryGetAimWorldPoint(out Vector3 smoothedAimWorldPoint)
                        ? smoothedAimWorldPoint
                        : Vector3.zero;
                    float ballisticChargeNormalized = HasBallisticContext(selectedUsable)
                        ? UpdateLocalBallisticCharge(inputHandler, ballisticAimHeld, aimDir)
                        : 1f;
                    _localBallisticAimHeld = ballisticAimHeld;

                    if (HasBallisticContext(selectedUsable) &&
                        ballisticAimHeld &&
                        aimDir.sqrMagnitude > 0.01f &&
                        TryGetCurrentBallisticAimConfig(
                            selectedUsable,
                            out float minSpeedMultiplier,
                            out _,
                            out float maxRange,
                            out _,
                            out _,
                            out _) &&
                        TryBuildLocalBallisticTargetPoint(
                            inputHandler,
                            aimDir,
                            minSpeedMultiplier,
                            maxRange,
                            out Vector3 chargedTargetPoint))
                    {
                        if ((MobileUIManager.IsForceMobile || Application.isMobilePlatform) &&
                            TryProjectBallisticTargetPointToGround(chargedTargetPoint, out Vector3 projectedTargetPoint))
                        {
                            chargedTargetPoint = projectedTargetPoint;
                        }

                        aimWorldPoint = chargedTargetPoint;
                    }

                    // 스킬 입력 처리 (Reload와 별도)
                    bool skillHeld = inputHandler.IsSkillHeld();
                    bool skillPressed = inputHandler.WasSkillPressed();
                    bool skillReleased = inputHandler.WasSkillReleased();
                    if (skillHeld && !_localSkillHeld)
                    {
                        skillPressed = true;
                    }
                    else if (!skillHeld && _localSkillHeld)
                    {
                        skillReleased = true;
                    }

                    _localSkillHeld = skillHeld;

                    // 스킬 방향: 모바일 외부 입력이 있으면 우선, 없으면 마우스 조준 방향
                    Vector3 externalSkillDir = inputHandler.GetMobileSkillAimDirection();
                    Vector3 skillDir = externalSkillDir.sqrMagnitude > 0.01f ? externalSkillDir : aimDir;
                    bool hasSkillTargetPoint = TryResolveLocalSkillTargetPoint(
                        inputHandler,
                        skillDir,
                        out Vector3 skillTargetPoint,
                        out float skillMoveDistance);
                    if (skillHeld || skillPressed || skillReleased)
                    {
                        // 서버에 보낸 방향과 Owner 예측 방향이 달라지면 Reconcile 보정이 커질 수 있으므로 같은 값을 캐시합니다.
                        if (hasSkillTargetPoint)
                        {
                            Vector3 targetDirection = skillTargetPoint - transform.position;
                            targetDirection.y = 0f;
                            _weapon?.CacheLocalSkillPredictionDirection(
                                targetDirection.sqrMagnitude > 0.01f ? targetDirection : skillDir,
                                skillMoveDistance);
                        }
                        else if (skillDir.sqrMagnitude > 0.01f)
                        {
                            _weapon?.CacheLocalSkillPredictionDirection(skillDir);
                        }
                    }

                    IsLocalCursorAiming = regularAimPressed || ballisticAimHeld;

                    SendAimInputToServer(
                        aimDir,
                        aimWorldPoint,
                        regularAimPressed,
                        attackHeld,
                        firePressed,
                        reloadPressed,
                        dropWeaponPressed,
                        ballisticAimHeld,
                        ballisticAimReleased,
                        ballisticAimCanceled,
                        isMobile && hasReleaseUseContext,
                        ballisticChargeNormalized);
                    SendSkillInputToServer(
                        skillHeld,
                        skillPressed,
                        skillReleased,
                        skillDir,
                        hasSkillTargetPoint,
                        skillTargetPoint);
                }
                else
                {
                    IsLocalCursorAiming = false;
                }
            }

            // 조준선 표시 (로컬 클라이언트 전용)
            // 서버 상태(SyncVar)를 기다리지 않고 로컬 입력 기반으로 즉시 그려야 부드럽습니다.
            RenderLocalAimVisualizer();
        }
    }

    private void FixedUpdate()
    {
        // 서버: 입력 처리 및 발사
        if (IsServerInitialized)
        {
            ProcessAimAndFire();
        }
        // 회전은 PlayerController의 CSP에서 처리
    }

    #endregion

    #region Input Handling

    [ServerRpc]
    private void SendAimInputToServer(
        Vector3 aimDirection,
        Vector3 aimWorldPoint,
        bool aimPressed,
        bool attackHeld,
        bool firePressed,
        bool reloadPressed,
        bool dropWeaponPressed,
        bool ballisticAimHeld,
        bool ballisticAimReleased,
        bool ballisticAimCanceled,
        bool ballisticInputFromMobile,
        float ballisticChargeNormalized)
    {
        if (!GameStateGate.CanProcessAim())
        {
            ClearServerInputState(clearSkillInput: false);
            return;
        }

        _serverAimDirection = aimDirection;
        _serverAimWorldPoint = aimWorldPoint;
        _serverHasAimWorldPoint = aimWorldPoint != Vector3.zero;
        _serverAimPressed = aimPressed;
        _serverAttackHeld = attackHeld;
        _serverBallisticAimHeld = ballisticAimHeld;
        _serverBallisticInputFromMobile = ballisticInputFromMobile;
        _serverBallisticChargeNormalized = Mathf.Clamp01(ballisticChargeNormalized);

        if (ballisticAimHeld)
        {
            if (aimDirection.sqrMagnitude > 0.01f)
            {
                _serverCachedBallisticAimDirection = aimDirection.normalized;
            }

            _serverCachedBallisticAimWorldPoint = aimWorldPoint;
            _serverHasCachedBallisticAimWorldPoint = aimWorldPoint != Vector3.zero;
            _serverCachedBallisticChargeNormalized = _serverBallisticChargeNormalized;
            _serverCachedBallisticInputFromMobile = ballisticInputFromMobile;
        }

        // Trigger inputs should be accumulated, not overwritten by false
        if (firePressed) _serverFirePressed = true;
        if (reloadPressed) _serverReloadPressed = true;
        if (dropWeaponPressed) _serverDropWeaponPressed = true;
        if (ballisticAimReleased) _serverBallisticAimReleased = true;
        if (ballisticAimCanceled)
        {
            _serverBallisticAimHeld = false;
            _serverBallisticAimReleased = false;
            _serverBallisticInputFromMobile = false;
            ResetServerBallisticAimCache();
        }

    }

    [ServerRpc]
    private void SendSkillInputToServer(
        bool skillHeld,
        bool skillPressed,
        bool skillReleased,
        Vector3 aimDirection,
        bool hasAimWorldPoint,
        Vector3 aimWorldPoint)
    {
        if (!GameStateGate.CanUseWeaponActions())
        {
            _serverSkillHeld = false;
            _serverSkillPressed = false;
            _serverSkillReleased = false;
            _skillAimDirection = Vector3.zero;
            _skillAimWorldPoint = Vector3.zero;
            _serverHasSkillAimWorldPoint = false;
            return;
        }

        _serverSkillHeld = skillHeld;
        if (skillPressed) _serverSkillPressed = true;
        if (skillReleased) _serverSkillReleased = true;

        bool hasSkillInput = skillHeld || skillPressed || skillReleased;
        if (hasSkillInput && aimDirection.sqrMagnitude > 0.01f)
        {
            _skillAimDirection = aimDirection.normalized;
        }

        if (hasSkillInput && hasAimWorldPoint)
        {
            _skillAimWorldPoint = aimWorldPoint;
            _serverHasSkillAimWorldPoint = true;
        }
        else
        {
            _skillAimWorldPoint = Vector3.zero;
            _serverHasSkillAimWorldPoint = false;
        }
    }

    private void ProcessAimAndFire()
    {
        // 서버에서도 상태를 재확인하여 유효하지 않은 상태에서의 발사 방지
        var combat = GetComponent<PlayerCombat>();
        bool isDead = combat != null && !combat.IsAlive;

        if (!GameStateGate.CanProcessAim() || isDead)
        {
            ClearPendingUsableUse();
            ClearServerInputState(clearSkillInput: true);
            return;
        }

        // 스킬 사용 중에는 조준/공격 차단
        var playerController = GetComponent<PlayerController>();
        if (playerController != null && (playerController.IsSkillMoving || playerController.IsHardCrowdControlActive))
        {
            ClearPendingUsableUse();
            ClearServerInputState(clearSkillInput: true);
            return;
        }

        if (playerController != null && playerController.IsDashActionLocked)
        {
            IsAiming.Value = false;
            AimDirection.Value = Vector3.zero;
            ClearPendingUsableUse();
            ClearServerDashLockedInputs();
            return;
        }

        if (_weapon != null && _weapon.IsUsingSkill.Value && !_weapon.IsHoldSkillActive)
        {
            ClearServerCombatInputsForSkill();
            _serverSkillPressed = false;
            _serverSkillReleased = false;
            _skillAimDirection = Vector3.zero;
            _skillAimWorldPoint = Vector3.zero;
            _serverHasSkillAimWorldPoint = false;
            return;
        }

        bool isAttacking = false;
        UsableItemData selectedUsable = _inventory != null ? _inventory.GetSelectedUsableItemData() : null;
        bool hasSelectedDeployable = selectedUsable != null && selectedUsable.IsDeployable;
        bool hasSelectedSecurityCamera = selectedUsable != null && selectedUsable.IsSecurityCameraDeployable;
        bool hasSelectedReleaseUsable = selectedUsable != null && selectedUsable.UsesReleaseAim;
        bool hasSelectedImmediateUsable = selectedUsable != null &&
                                          selectedUsable.UsesImmediateActivation &&
                                          !selectedUsable.IsThrowable &&
                                          !selectedUsable.IsDeployable;
        bool isBallisticWeaponSelected = !hasSelectedSecurityCamera && IsBallisticWeaponSelected();
        bool useBallisticContext = hasSelectedReleaseUsable || isBallisticWeaponSelected;

        bool isBallisticWeaponAiming = isBallisticWeaponSelected && !hasSelectedReleaseUsable && _serverBallisticAimHeld;

        // 수류탄은 시야를 변경하지 않고, 유탄발사기만 탄도 조준 홀드 상태에서 조준 시야를 사용합니다.
        IsAiming.Value = hasSelectedReleaseUsable
            ? false
            : (isBallisticWeaponAiming || _serverAimPressed);

        // 조준 모드일 때만 조준선 렌더링용 방향 벡터 갱신
        if (IsAiming.Value)
        {
            AimDirection.Value = _serverAimDirection;
        }
        else
        {
            AimDirection.Value = Vector3.zero;
        }

        // 재장전 입력 처리 (원거리 무기만)
        if (_serverReloadPressed && _weapon != null)
        {
            // 원거리 무기면 재장전 (근접무기는 스킬로 처리)
            if (_weapon.CurrentWeaponData is not MeleeWeaponData)
            {
                if (_weapon.CanReload())
                {
                    _weapon.Reload();
                }
                else
                {
                    PlayRejectedInputFeedback();
                }
            }
            _serverReloadPressed = false;
        }

        // 스킬 시작 입력 처리
        bool consumedSkillAction = false;
        if (_serverSkillPressed)
        {
            if (_weapon != null &&
                _weapon.CurrentWeaponData is MeleeWeaponData meleeData &&
                meleeData.HasSkill &&
                meleeData.SkillData != null)
            {
                if (meleeData.SkillData.ActivationMode == SkillActivationMode.Hold)
                {
                    consumedSkillAction = TryBeginHoldSkillFromServerInput();
                }
                else if (meleeData.SkillData.ActivationMode == SkillActivationMode.Instant)
                {
                    consumedSkillAction = TryUseSkillFromServerInput();
                    _skillAimDirection = Vector3.zero;
                    _skillAimWorldPoint = Vector3.zero;
                    _serverHasSkillAimWorldPoint = false;
                }
                else
                {
                    // AimRelease 스킬은 버튼을 떼는 시점에 확정 사용합니다.
                    // 누르는 동안은 조준 표시와 방향 갱신만 유지합니다.
                }
            }

            _serverSkillPressed = false;

            if (consumedSkillAction)
            {
                ClearServerCombatInputsForSkill();
                return;
            }
        }

        // 스킬 릴리즈 처리
        if (_serverSkillReleased)
        {
            if (_weapon != null &&
                _weapon.CurrentWeaponData is MeleeWeaponData meleeData &&
                meleeData.HasSkill &&
                meleeData.SkillData != null)
            {
                if (meleeData.SkillData.ActivationMode == SkillActivationMode.Hold)
                {
                    if (_weapon.IsHoldSkillActive)
                    {
                        _weapon.ReleaseHoldSkill();
                        consumedSkillAction = true;
                    }
                }
                else if (meleeData.SkillData.ActivationMode == SkillActivationMode.AimRelease)
                {
                    consumedSkillAction = TryUseSkillFromServerInput();
                }
            }

            _serverSkillReleased = false;
            _skillAimDirection = Vector3.zero;
            _skillAimWorldPoint = Vector3.zero;
            _serverHasSkillAimWorldPoint = false;

            if (consumedSkillAction)
            {
                ClearServerCombatInputsForSkill();
                return;
            }
        }

        if (IsAimReleaseSkillBeingAimed())
        {
            ClearServerCombatInputsForSkill();
            return;
        }

        if (_weapon != null && _weapon.IsHoldSkillActive)
        {
            _serverFirePressed = false;
            _serverAttackHeld = false;
            _serverReloadPressed = false;
            _serverDropWeaponPressed = false;
            ClearPendingUsableUse();
            return;
        }

        ProcessPendingUsableUseFallback();

        // 무기 드랍 입력 처리 (G키)
        if (_serverDropWeaponPressed && _inventory != null)
        {
            // 인벤토리가 완전히 로드되었고 무기를 장착 중일 때만 드랍
            if (_inventory.NetworkObject != null && _inventory.NetworkObject.IsSpawned && _inventory.HasWeaponEquipped())
            {
                _inventory.DropItem(0); // SLOT_WEAPON = 0
            }
            _serverDropWeaponPressed = false; // 단발성 입력 리셋
        }

        // 발사 또는 조준 중일 때 유효한 방향 벡터를 계속 갱신하여 저장
        if ((_serverAimPressed || _serverAttackHeld || _serverFirePressed) &&
            _serverAimDirection.sqrMagnitude > 0.01f &&
            !useBallisticContext)
        {
            LastValidAimDirection.Value = _serverAimDirection;
        }

        if ((_serverFirePressed || _serverAttackHeld) &&
            _weapon != null &&
            _weapon.CurrentWeaponData is MeleeWeaponData meleeInputData)
        {
            TraceMeleeInput($"서버 입력 감지: Weapon={meleeInputData.ItemID}, FirePressed={_serverFirePressed}, AttackHeld={_serverAttackHeld}, ServerAim={FormatVector(_serverAimDirection)}, LastValid={FormatVector(LastValidAimDirection.Value)}, HasSelectedReleaseUsable={hasSelectedReleaseUsable}, HasSelectedSecurityCamera={hasSelectedSecurityCamera}, UseBallisticContext={useBallisticContext}");
        }

        if (useBallisticContext)
        {
            // 탄도 무기는 "조준 후 떼기"로 발사되므로 프레스 기반 발사는 무시합니다.
            _serverFirePressed = false;

            if (_serverBallisticAimHeld && _serverCachedBallisticAimDirection.sqrMagnitude > 0.01f)
            {
                LastValidAimDirection.Value = _serverCachedBallisticAimDirection;
            }

            if (_serverBallisticAimReleased && _weapon != null)
            {
                if (_serverCachedBallisticInputFromMobile &&
                    TryResolveServerMobileBallisticTargeting(
                        selectedUsable,
                        _serverCachedBallisticAimDirection,
                        _serverCachedBallisticAimWorldPoint,
                        _serverHasCachedBallisticAimWorldPoint,
                        _serverCachedBallisticChargeNormalized,
                        out Vector3 targetDirection,
                        out float targetLaunchSpeed,
                        out float targetChargeNormalized,
                        out float targetLaunchHeight))
                {
                    bool fired = TryExecuteBallisticReleaseAction(
                        selectedUsable,
                        targetDirection,
                        targetChargeNormalized,
                        targetLaunchHeight,
                        out Vector3 resolvedActionDirection);

                    if (fired)
                    {
                        isAttacking = true;
                        LastValidAimDirection.Value = resolvedActionDirection;
                    }
                    else
                    {
                        PlayRejectedInputFeedback();
                    }
                }
                else if (TryResolveServerBallisticTargeting(
                    selectedUsable,
                    _serverCachedBallisticAimDirection,
                    _serverCachedBallisticAimWorldPoint,
                    _serverHasCachedBallisticAimWorldPoint,
                    _serverCachedBallisticChargeNormalized,
                    out Vector3 solvedDirection,
                    out float solvedChargeNormalized,
                    out float solvedLaunchHeight,
                    out _))
                {
                    bool fired = TryExecuteBallisticReleaseAction(
                        selectedUsable,
                        solvedDirection,
                        solvedChargeNormalized,
                        solvedLaunchHeight,
                        out Vector3 resolvedActionDirection);

                    if (fired)
                    {
                        isAttacking = true;
                        LastValidAimDirection.Value = resolvedActionDirection;
                    }
                    else
                    {
                        PlayRejectedInputFeedback();
                    }
                }
                else
                {
                    if (hasSelectedDeployable)
                    {
                        if (TryStartPendingUsableUse(selectedUsable, _serverCachedBallisticAimDirection))
                        {
                            isAttacking = true;
                            LastValidAimDirection.Value = _serverCachedBallisticAimDirection;
                        }
                        else
                        {
                            PlayRejectedInputFeedback();
                        }
                    }
                    else
                    {
                        PlayRejectedInputFeedback();
                    }
                }

                _serverBallisticAimReleased = false;
                ResetServerBallisticAimCache();
            }
        }
        else if (hasSelectedSecurityCamera)
        {
            if (_serverFirePressed)
            {
                Vector3 installDirection = GetSecurityCameraPlacementDirection();

                if (TryStartPendingUsableUse(selectedUsable, installDirection))
                {
                    isAttacking = true;
                    LastValidAimDirection.Value = installDirection;
                }
                else
                {
                    PlayRejectedInputFeedback();
                }

                _serverFirePressed = false;
            }
        }
        else if (hasSelectedImmediateUsable)
        {
            if (_serverFirePressed)
            {
                Vector3 useDirection = _serverAimDirection.sqrMagnitude > 0.01f
                    ? _serverAimDirection.normalized
                    : transform.forward;

                if (TryStartPendingUsableUse(selectedUsable, useDirection))
                {
                    isAttacking = true;
                    LastValidAimDirection.Value = useDirection;
                }
                else
                {
                    PlayRejectedInputFeedback();
                }

                _serverFirePressed = false;
            }
        }
        else if (hasSelectedReleaseUsable == false && _weapon != null && LastValidAimDirection.Value.sqrMagnitude > 0.01f)
        {
            Vector3 resolvedFireDirection = LastValidAimDirection.Value;

            // 무기 데이터의 발사 모드(단발/연사)에 따라 발사 타이밍 결정
            FireMode fireMode = _weapon.CurrentWeaponData?.FireMode ?? FireMode.SemiAuto;

            bool shouldFire = fireMode switch
            {
                FireMode.SemiAuto => _serverFirePressed,   // 단발: 클릭할 때마다
                FireMode.FullAuto => _serverAttackHeld,    // 연사: 홀드 중 계속
                _ => _serverFirePressed
            };

            if (shouldFire)
            {
                if (_weapon.CurrentWeaponData is MeleeWeaponData meleeData)
                {
                    TraceMeleeInput($"근접 Fire 호출: Weapon={meleeData.ItemID}, FireMode={fireMode}, Direction={FormatVector(resolvedFireDirection)}, FirePressed={_serverFirePressed}, AttackHeld={_serverAttackHeld}");
                }

                _weapon.Fire(resolvedFireDirection);
                isAttacking = true;
                _serverFirePressed = false; // 단발성 입력 리셋
            }
            else if (_weapon.CurrentWeaponData is MeleeWeaponData meleeData)
            {
                TraceMeleeInput($"근접 Fire 미호출: Weapon={meleeData.ItemID}, FireMode={fireMode}, ShouldFire={shouldFire}, FirePressed={_serverFirePressed}, AttackHeld={_serverAttackHeld}, LastValid={FormatVector(LastValidAimDirection.Value)}");
            }
        }
        else if ((_serverFirePressed || _serverAttackHeld) &&
                 _weapon != null &&
                 _weapon.CurrentWeaponData is MeleeWeaponData blockedMeleeData)
        {
            TraceMeleeInput($"근접 Fire 경로 미진입: Weapon={blockedMeleeData.ItemID}, LastValid={FormatVector(LastValidAimDirection.Value)}, HasSelectedReleaseUsable={hasSelectedReleaseUsable}, WeaponNull={_weapon == null}");
        }

        if (!useBallisticContext)
        {
            _serverBallisticAimReleased = false;
            ResetServerBallisticAimCache();
        }

        // 공격 홀드 중인지도 체크
        if (!isAttacking)
        {
            isAttacking = _serverAttackHeld && !hasSelectedReleaseUsable && !hasSelectedSecurityCamera;
        }

        // 아무런 공격/조준 입력이 없으면 저장된 방향 초기화
        if (!IsAiming.Value && !isAttacking && !_serverBallisticAimHeld)
        {
            LastValidAimDirection.Value = Vector3.zero;
        }

        // 회전은 PlayerController의 CSP에서 처리
    }

    #endregion

    #region Helper Methods

    private bool TryUseSkillFromServerInput()
    {
        if (_weapon == null)
        {
            return false;
        }

        if (!_weapon.CanUseSkill())
        {
            PlayRejectedInputFeedback();
            return false;
        }

        var controller = GetComponent<PlayerController>();
        Vector3 skillDir = GetSkillAimDirection(
            _skillAimDirection,
            _serverAimDirection,
            controller?.MoveDirection ?? Vector3.zero,
            transform.forward
        );

        return _serverHasSkillAimWorldPoint
            ? _weapon.UseSkill(skillDir, _skillAimWorldPoint, true)
            : _weapon.UseSkill(skillDir);
    }

    private bool TryBeginHoldSkillFromServerInput()
    {
        if (_weapon == null)
        {
            return false;
        }

        if (!_weapon.CanUseSkill())
        {
            PlayRejectedInputFeedback();
            return false;
        }

        var controller = GetComponent<PlayerController>();
        Vector3 skillDir = GetSkillAimDirection(
            _skillAimDirection,
            _serverAimDirection,
            controller?.MoveDirection ?? Vector3.zero,
            transform.forward
        );

        return _weapon.BeginHoldSkill(skillDir);
    }

    private bool IsAimReleaseSkillBeingAimed()
    {
        return _serverSkillHeld &&
               _weapon != null &&
               _weapon.CurrentWeaponData is MeleeWeaponData meleeData &&
               meleeData.HasSkill &&
               meleeData.SkillData != null &&
               meleeData.SkillData.ActivationMode == SkillActivationMode.AimRelease;
    }

    /// <summary>
    /// 스킬 조준 방향을 결정합니다.
    /// 우선순위: 외부 스킬 방향 (모바일 드래그) > 마우스 조준 > 이동 방향 > 정면
    /// </summary>
    private Vector3 GetSkillAimDirection(Vector3 externalSkillDir, Vector3 mouseAimDir, Vector3 moveDir, Vector3 fallbackForward)
    {
        if (externalSkillDir.sqrMagnitude > 0.01f) return externalSkillDir.normalized;
        if (mouseAimDir.sqrMagnitude > 0.01f) return mouseAimDir.normalized;
        if (moveDir.sqrMagnitude > 0.01f) return moveDir.normalized;
        return fallbackForward.normalized;
    }

    private bool TryResolveLocalSkillTargetPoint(
        PlayerInputHandler inputHandler,
        Vector3 skillDirection,
        out Vector3 targetPoint,
        out float moveDistance)
    {
        targetPoint = Vector3.zero;
        moveDistance = 0f;

        if (!TryGetPositionTargetedSkillData(out IPositionTargetedMeleeSkillData targetSkillData))
        {
            return false;
        }

        float maxDistance = Mathf.Max(targetSkillData.PositionTargetingMaxDistance, 0f);
        if (maxDistance <= 0f)
        {
            return false;
        }

        float minDistance = Mathf.Clamp(targetSkillData.PositionTargetingMinDistance, 0f, maxDistance);
        Vector3 origin = transform.position;
        bool isMobile = MobileUIManager.IsForceMobile || Application.isMobilePlatform;

        if (isMobile)
        {
            Vector3 mobileDirection = FlattenSkillDirection(skillDirection);
            if (mobileDirection.sqrMagnitude <= 0.01f)
            {
                mobileDirection = FlattenSkillDirection(transform.forward);
            }

            if (mobileDirection.sqrMagnitude <= 0.01f)
            {
                mobileDirection = Vector3.forward;
            }

            float aimStrength = 0f;
            if (inputHandler != null && inputHandler.TryGetMobileSkillAimStrength(out float mobileAimStrength))
            {
                aimStrength = mobileAimStrength;
            }

            moveDistance = Mathf.Lerp(minDistance, maxDistance, Mathf.Clamp01(aimStrength));
            targetPoint = origin + mobileDirection.normalized * moveDistance;
            targetPoint.y = origin.y;
            return true;
        }

        if (inputHandler != null && inputHandler.TryGetAimWorldPoint(out Vector3 aimWorldPoint))
        {
            Vector3 flatOffset = new(aimWorldPoint.x - origin.x, 0f, aimWorldPoint.z - origin.z);
            if (flatOffset.sqrMagnitude > 0.0001f)
            {
                moveDistance = Mathf.Clamp(flatOffset.magnitude, minDistance, maxDistance);
                targetPoint = origin + flatOffset.normalized * moveDistance;
                targetPoint.y = origin.y;
                return true;
            }

            moveDistance = minDistance;
            targetPoint = origin;
            targetPoint.y = origin.y;
            return true;
        }

        Vector3 fallbackDirection = FlattenSkillDirection(skillDirection);
        if (fallbackDirection.sqrMagnitude <= 0.01f)
        {
            fallbackDirection = FlattenSkillDirection(transform.forward);
        }

        if (fallbackDirection.sqrMagnitude <= 0.01f)
        {
            fallbackDirection = Vector3.forward;
        }

        moveDistance = maxDistance;
        targetPoint = origin + fallbackDirection.normalized * moveDistance;
        targetPoint.y = origin.y;
        return true;
    }

    private bool TryGetPositionTargetedSkillData(out IPositionTargetedMeleeSkillData targetSkillData)
    {
        targetSkillData = null;

        if (_weapon == null ||
            _weapon.CurrentWeaponData is not MeleeWeaponData meleeData ||
            !meleeData.HasSkill ||
            meleeData.SkillData is not IPositionTargetedMeleeSkillData positionTargetedSkillData ||
            !positionTargetedSkillData.UsePositionTargeting)
        {
            return false;
        }

        targetSkillData = positionTargetedSkillData;
        return true;
    }

    private static Vector3 FlattenSkillDirection(Vector3 direction)
    {
        direction.y = 0f;
        return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.zero;
    }

    private void HandleUsableSlotSelection(PlayerInputHandler inputHandler)
    {
        if (inputHandler == null || _inventory == null) return;

        if (inputHandler.WasUseItem1Pressed())
        {
            _inventory.RequestSelectUsableQuickSlot(0);
        }
        else if (inputHandler.WasUseItem2Pressed())
        {
            _inventory.RequestSelectUsableQuickSlot(1);
        }
        else if (inputHandler.WasUseItem3Pressed())
        {
            _inventory.RequestSelectUsableQuickSlot(2);
        }
    }

    private bool TryStartPendingThrowableUse(
        UsableItemData selectedThrowable,
        Vector3 fireDirection,
        float ballisticChargeNormalized,
        float ballisticLaunchHeight)
    {
        if (selectedThrowable == null || !selectedThrowable.IsThrowable)
        {
            return false;
        }

        return TryStartPendingUsableUse(
            selectedThrowable,
            fireDirection,
            ballisticChargeNormalized,
            ballisticLaunchHeight);
    }

    private bool TryStartPendingUsableUse(
        UsableItemData selectedUsable,
        Vector3 aimDirection,
        float ballisticChargeNormalized = 1f,
        float ballisticLaunchHeight = -1f)
    {
        if (_inventory == null ||
            _weapon == null ||
            _animationController == null ||
            selectedUsable == null ||
            !selectedUsable.SupportsUse ||
            _serverPendingUsableUse)
        {
            return false;
        }

        PlayerController playerController = GetComponent<PlayerController>();
        if (playerController != null && playerController.IsDashActionLocked)
        {
            return false;
        }

        int selectedSlotIndex = _inventory.GetSelectedUsableSlotIndex();
        if (selectedSlotIndex < 0)
        {
            return false;
        }

        NetworkedItem selectedItem = _inventory.GetEquippedItem(ItemType.Usable);
        if (selectedItem == null || selectedItem.GetItemData() != selectedUsable)
        {
            return false;
        }

        Vector3 resolvedDirection = aimDirection.sqrMagnitude > 0.01f
            ? aimDirection.normalized
            : LastValidAimDirection.Value;
        if (resolvedDirection.sqrMagnitude <= 0.01f)
        {
            resolvedDirection = transform.forward;
        }

        if (selectedUsable.IsSecurityCameraDeployable)
        {
            DeployableItemConfig deployable = selectedUsable.Deployable;
            SecurityCameraItemConfig camera = selectedUsable.SecurityCamera;
            if (!DeployablePlacementUtility.TryResolveWallAttachment(
                transform,
                _aimVisualizer,
                resolvedDirection,
                deployable.ForwardDistance,
                camera.AttachLayers,
                camera.AttachOffset,
                camera.AttachHeight,
                camera.GetAttachmentPrefab(selectedUsable.ModelPrefab),
                camera.AttachPointName,
                out _,
                out _,
                out _))
            {
                return false;
            }
        }

        _serverPendingUsableUse = true;
        _serverPendingUsableSlotIndex = selectedSlotIndex;
        _serverPendingUsableItemObjectId = selectedItem.NetworkObject.ObjectId;
        _serverPendingUsableAimDirection = resolvedDirection;
        _serverPendingUsableChargeNormalized = Mathf.Clamp01(ballisticChargeNormalized);
        _serverPendingUsableLaunchHeight = ballisticLaunchHeight;
        float useDuration = Mathf.Max(selectedUsable.UseAnimationDuration, 0.1f);
        _serverPendingUsableCommitTime = Time.time + Mathf.Clamp(
            useDuration * USABLE_COMMIT_FALLBACK_RATIO,
            0.05f,
            useDuration);
        _serverPendingUsableExpireTime = Time.time + useDuration + USABLE_PENDING_TIMEOUT_PADDING;

        _inventory.SetSelectedUsableUseVisualActive(true);
        _animationController.PlayUsableUse(selectedUsable);
        return true;
    }

    private bool CommitPendingUsableUse()
    {
        if (!_serverPendingUsableUse || _inventory == null || _weapon == null)
        {
            return false;
        }

        int pendingSlotIndex = _serverPendingUsableSlotIndex;
        int pendingItemObjectId = _serverPendingUsableItemObjectId;
        Vector3 pendingAimDirection = _serverPendingUsableAimDirection;
        float pendingChargeNormalized = _serverPendingUsableChargeNormalized;
        float pendingLaunchHeight = _serverPendingUsableLaunchHeight;
        ClearPendingUsableUse();

        if (pendingSlotIndex < 0 || _inventory.GetItemSlotObjectId(pendingSlotIndex) != pendingItemObjectId)
        {
            return false;
        }

        NetworkedItem pendingItem = _inventory.GetNetworkedItemById(pendingItemObjectId);
        if (pendingItem == null || pendingItem.GetItemData() is not UsableItemData pendingUsable)
        {
            return false;
        }

        bool used = _weapon.UseUsableItem(
            pendingUsable,
            pendingAimDirection,
            pendingChargeNormalized,
            pendingLaunchHeight);
        if (!used)
        {
            return false;
        }

        _inventory.ConsumeSelectedUsableItem();
        return true;
    }

    private void ClearPendingUsableUse()
    {
        _serverPendingUsableUse = false;
        _serverPendingUsableSlotIndex = -1;
        _serverPendingUsableItemObjectId = 0;
        _serverPendingUsableAimDirection = Vector3.zero;
        _serverPendingUsableChargeNormalized = 1f;
        _serverPendingUsableLaunchHeight = -1f;
        _serverPendingUsableCommitTime = 0f;
        _serverPendingUsableExpireTime = 0f;
        _inventory?.SetSelectedUsableUseVisualActive(false);
    }

    private void ResetLocalAimInputState()
    {
        ResetLocalBallisticCharge();
        _localBallisticAimHeld = false;
        _localBallisticAimCanceledUntilRelease = false;
        _localBallisticFireReleased = false;
        _mobileBallisticReleaseArmed = false;
        _localSecurityCameraMobileInstallLatched = false;
        _localSkillHeld = false;
    }

    private void ClearServerInputState(bool clearSkillInput)
    {
        _serverAimDirection = Vector3.zero;
        _serverAimWorldPoint = Vector3.zero;
        _serverHasAimWorldPoint = false;
        _serverAimPressed = false;
        _serverAttackHeld = false;
        _serverFirePressed = false;
        _serverReloadPressed = false;
        _serverDropWeaponPressed = false;
        _serverBallisticAimHeld = false;
        _serverBallisticAimReleased = false;
        _serverBallisticInputFromMobile = false;
        _serverBallisticChargeNormalized = 1f;
        ResetServerBallisticAimCache();
        IsAiming.Value = false;
        AimDirection.Value = Vector3.zero;
        LastValidAimDirection.Value = Vector3.zero;

        if (!clearSkillInput)
        {
            return;
        }

        _serverSkillHeld = false;
        _serverSkillPressed = false;
        _serverSkillReleased = false;
        _skillAimDirection = Vector3.zero;
        _skillAimWorldPoint = Vector3.zero;
        _serverHasSkillAimWorldPoint = false;
    }

    private void ClearServerCombatInputsForSkill()
    {
        _serverAimDirection = Vector3.zero;
        _serverAimWorldPoint = Vector3.zero;
        _serverHasAimWorldPoint = false;
        _serverAimPressed = false;
        _serverAttackHeld = false;
        _serverFirePressed = false;
        _serverReloadPressed = false;
        _serverDropWeaponPressed = false;
        _serverBallisticAimHeld = false;
        _serverBallisticAimReleased = false;
        _serverBallisticInputFromMobile = false;
        _serverBallisticChargeNormalized = 1f;
        ResetServerBallisticAimCache();
        ClearPendingUsableUse();

        IsAiming.Value = false;
        AimDirection.Value = Vector3.zero;
        LastValidAimDirection.Value = Vector3.zero;
    }

    private void ClearServerDashLockedInputs()
    {
        _serverAimDirection = Vector3.zero;
        _serverAimWorldPoint = Vector3.zero;
        _serverHasAimWorldPoint = false;
        _serverAimPressed = false;
        _serverAttackHeld = false;
        _serverFirePressed = false;
        _serverReloadPressed = false;
        _serverDropWeaponPressed = false;
        _serverBallisticAimHeld = false;
        _serverBallisticAimReleased = false;
        _serverBallisticInputFromMobile = false;
        _serverBallisticChargeNormalized = 1f;
        ResetServerBallisticAimCache();

        _serverSkillHeld = false;
        _serverSkillPressed = false;
        _serverSkillReleased = false;
        _skillAimDirection = Vector3.zero;
        _skillAimWorldPoint = Vector3.zero;
        _serverHasSkillAimWorldPoint = false;

        IsAiming.Value = false;
        AimDirection.Value = Vector3.zero;
    }

    private void ProcessPendingUsableUseFallback()
    {
        if (!_serverPendingUsableUse)
        {
            return;
        }

        if (Time.time < _serverPendingUsableCommitTime)
        {
            return;
        }

        if (!CommitPendingUsableUse() && Time.time >= _serverPendingUsableExpireTime)
        {
            ClearPendingUsableUse();
        }
    }

    private bool TryFireBallisticWeapon(Vector3 fireDirection, float ballisticChargeNormalized, float ballisticLaunchHeight)
    {
        if (_weapon == null || _weapon.CurrentWeaponData is not GunData gunData || !gunData.UseBallisticTrajectory)
        {
            return false;
        }

        _weapon.Fire(fireDirection, ballisticChargeNormalized, ballisticLaunchHeight);
        return true;
    }

    private bool TryExecuteBallisticReleaseAction(
        UsableItemData selectedUsable,
        Vector3 ballisticDirection,
        float ballisticChargeNormalized,
        float ballisticLaunchHeight,
        out Vector3 resolvedActionDirection)
    {
        resolvedActionDirection = ballisticDirection;

        if (selectedUsable != null)
        {
            if (selectedUsable.IsThrowable)
            {
                return TryStartPendingThrowableUse(
                    selectedUsable,
                    ballisticDirection,
                    ballisticChargeNormalized,
                    ballisticLaunchHeight);
            }

            if (selectedUsable.IsDeployable)
            {
                Vector3 deployDirection = _serverCachedBallisticAimDirection.sqrMagnitude > 0.01f
                    ? _serverCachedBallisticAimDirection
                    : ballisticDirection;
                resolvedActionDirection = deployDirection;
                return TryStartPendingUsableUse(selectedUsable, deployDirection);
            }
        }

        return TryFireBallisticWeapon(
            ballisticDirection,
            ballisticChargeNormalized,
            ballisticLaunchHeight);
    }

    private bool TryResolveServerBallisticTargeting(
        UsableItemData selectedThrowable,
        Vector3 aimDirection,
        Vector3 aimWorldPoint,
        bool hasAimWorldPoint,
        float chargeNormalized,
        out Vector3 solvedDirection,
        out float solvedChargeNormalized,
        out float solvedLaunchHeight,
        out bool requiredClamping)
    {
        solvedDirection = aimDirection.sqrMagnitude > 0.01f ? aimDirection : LastValidAimDirection.Value;
        solvedChargeNormalized = chargeNormalized;
        solvedLaunchHeight = -1f;
        requiredClamping = false;

        if (_aimVisualizer == null)
        {
            return false;
        }

        if (!TryGetCurrentBallisticAimConfig(
                selectedThrowable,
                out float minLaunchSpeedMultiplier,
                out _,
                out float maxRange,
                out float maxLaunchSpeed,
                out float maxLaunchHeight,
                out float gravity))
        {
            return false;
        }

        float effectiveLaunchHeight = GetBallisticLaunchHeight(maxLaunchHeight, chargeNormalized);

        if (!TryBuildBallisticTargetPoint(
                hasAimWorldPoint ? aimWorldPoint : Vector3.zero,
                aimDirection,
                chargeNormalized,
                minLaunchSpeedMultiplier,
                maxRange,
                out Vector3 chargedTargetPoint))
        {
            return false;
        }

        if (!BallisticTrajectoryUtility.TrySolveLaunchToTarget(
                _aimVisualizer.GetBallisticOrigin(),
                chargedTargetPoint,
                effectiveLaunchHeight,
                gravity,
                out Vector3 targetDirection,
                out float requiredSpeed))
        {
            return false;
        }

        float minimumLaunchSpeed = Mathf.Max(maxLaunchSpeed * Mathf.Clamp(minLaunchSpeedMultiplier, 0.01f, 1f), 0.01f);
        float clampedLaunchSpeed = Mathf.Clamp(requiredSpeed, minimumLaunchSpeed, maxLaunchSpeed);
        requiredClamping = requiredSpeed > maxLaunchSpeed + 0.001f;
        solvedDirection = targetDirection;
        solvedChargeNormalized = Mathf.InverseLerp(minimumLaunchSpeed, maxLaunchSpeed, clampedLaunchSpeed);
        solvedLaunchHeight = effectiveLaunchHeight;

        return true;
    }

    private bool TryResolveMobileRawBallisticTargeting(
        UsableItemData selectedThrowable,
        Vector3 aimDirection,
        float chargeNormalized,
        out Vector3 solvedDirection,
        out float solvedChargeNormalized,
        out float solvedLaunchHeight)
    {
        solvedDirection = aimDirection.sqrMagnitude > 0.01f ? aimDirection.normalized : LastValidAimDirection.Value;
        solvedChargeNormalized = Mathf.Clamp01(chargeNormalized);
        solvedLaunchHeight = -1f;

        if (solvedDirection.sqrMagnitude <= 0.01f)
        {
            return false;
        }

        if (!TryGetCurrentBallisticAimConfig(
                selectedThrowable,
                out _,
                out _,
                out _,
                out _,
                out float maxLaunchHeight,
                out _))
        {
            return false;
        }

        solvedLaunchHeight = GetBallisticLaunchHeight(maxLaunchHeight, solvedChargeNormalized);
        return true;
    }

    private bool TryResolveLocalMobileBallisticPreview(
        UsableItemData selectedThrowable,
        PlayerInputHandler inputHandler,
        Vector3 aimDirection,
        out Vector3 solvedDirection,
        out float solvedLaunchSpeed,
        out float solvedLaunchHeight,
        out Vector3 chargedTargetPoint)
    {
        solvedDirection = aimDirection;
        solvedLaunchSpeed = 0f;
        solvedLaunchHeight = 0f;
        chargedTargetPoint = Vector3.zero;

        if (_aimVisualizer == null)
        {
            return false;
        }

        if (!TryGetCurrentBallisticAimConfig(
                selectedThrowable,
                out float minLaunchSpeedMultiplier,
                out _,
                out float maxRange,
                out float maxLaunchSpeed,
                out float maxLaunchHeight,
                out float gravity))
        {
            return false;
        }

        if (!TryBuildLocalBallisticTargetPoint(
                inputHandler,
                aimDirection,
                minLaunchSpeedMultiplier,
                maxRange,
                out chargedTargetPoint))
        {
            return false;
        }

        if (TryProjectBallisticTargetPointToGround(chargedTargetPoint, out Vector3 projectedTargetPoint))
        {
            chargedTargetPoint = projectedTargetPoint;
        }

        return TryResolveMobileSolvedBallisticParameters(
            aimDirection,
            chargedTargetPoint,
            _localBallisticChargeNormalized,
            minLaunchSpeedMultiplier,
            maxLaunchSpeed,
            maxLaunchHeight,
            gravity,
            out solvedDirection,
            out solvedLaunchSpeed,
            out solvedLaunchHeight,
            out _);
    }

    private bool TryResolveServerMobileBallisticTargeting(
        UsableItemData selectedThrowable,
        Vector3 aimDirection,
        Vector3 aimWorldPoint,
        bool hasAimWorldPoint,
        float chargeNormalized,
        out Vector3 solvedDirection,
        out float solvedLaunchSpeed,
        out float solvedChargeNormalized,
        out float solvedLaunchHeight)
    {
        solvedDirection = aimDirection;
        solvedLaunchSpeed = 0f;
        solvedChargeNormalized = chargeNormalized;
        solvedLaunchHeight = 0f;

        if (_aimVisualizer == null)
        {
            return false;
        }

        if (!TryGetCurrentBallisticAimConfig(
                selectedThrowable,
                out float minLaunchSpeedMultiplier,
                out _,
                out float maxRange,
                out float maxLaunchSpeed,
                out float maxLaunchHeight,
                out float gravity))
        {
            return false;
        }

        if (!TryBuildBallisticTargetPoint(
                hasAimWorldPoint ? aimWorldPoint : Vector3.zero,
                aimDirection,
                chargeNormalized,
                minLaunchSpeedMultiplier,
                maxRange,
                out Vector3 chargedTargetPoint))
        {
            return false;
        }

        if (TryProjectBallisticTargetPointToGround(chargedTargetPoint, out Vector3 projectedTargetPoint))
        {
            chargedTargetPoint = projectedTargetPoint;
        }

        return TryResolveMobileSolvedBallisticParameters(
            aimDirection,
            chargedTargetPoint,
            chargeNormalized,
            minLaunchSpeedMultiplier,
            maxLaunchSpeed,
            maxLaunchHeight,
            gravity,
            out solvedDirection,
            out solvedLaunchSpeed,
            out solvedLaunchHeight,
            out solvedChargeNormalized);
    }

    private bool TryResolveMobileSolvedBallisticParameters(
        Vector3 aimDirection,
        Vector3 chargedTargetPoint,
        float chargeNormalized,
        float minLaunchSpeedMultiplier,
        float maxLaunchSpeed,
        float maxLaunchHeight,
        float gravity,
        out Vector3 solvedDirection,
        out float solvedLaunchSpeed,
        out float solvedLaunchHeight,
        out float solvedChargeNormalized)
    {
        solvedDirection = aimDirection.sqrMagnitude > 0.01f ? aimDirection.normalized : LastValidAimDirection.Value;
        solvedLaunchSpeed = 0f;
        solvedLaunchHeight = GetBallisticLaunchHeight(maxLaunchHeight, chargeNormalized);
        solvedChargeNormalized = chargeNormalized;

        if (_aimVisualizer == null)
        {
            return false;
        }

        float minimumLaunchSpeed = Mathf.Max(maxLaunchSpeed * Mathf.Clamp(minLaunchSpeedMultiplier, 0.01f, 1f), 0.01f);
        Vector3 origin = _aimVisualizer.GetBallisticOrigin();
        float horizontalDistance = Vector3.Distance(
            new Vector3(origin.x, 0f, origin.z),
            new Vector3(chargedTargetPoint.x, 0f, chargedTargetPoint.z));
        float requiredLaunchHeightForMaxSpeed = horizontalDistance * Mathf.Max(gravity, 0.01f) / (2f * Mathf.Max(maxLaunchSpeed, 0.01f));
        solvedLaunchHeight = Mathf.Clamp(Mathf.Max(solvedLaunchHeight, requiredLaunchHeightForMaxSpeed), 0f, maxLaunchHeight);

        if (!BallisticTrajectoryUtility.TrySolveLaunchToTarget(
                origin,
                chargedTargetPoint,
                solvedLaunchHeight,
                gravity,
                out Vector3 targetDirection,
                out float requiredSpeed))
        {
            return false;
        }

        solvedLaunchSpeed = Mathf.Clamp(requiredSpeed, minimumLaunchSpeed, maxLaunchSpeed);
        solvedChargeNormalized = Mathf.InverseLerp(minimumLaunchSpeed, maxLaunchSpeed, solvedLaunchSpeed);
        solvedDirection = targetDirection;
        return true;
    }

    private float UpdateLocalBallisticCharge(PlayerInputHandler inputHandler, bool isAiming, Vector3 aimDirection)
    {
        if (!TryGetCurrentBallisticAimConfig(
                _inventory != null ? _inventory.GetSelectedUsableItemData() : null,
                out float minSpeedMultiplier,
                out float chargeDuration,
                out float maxRange,
                out _,
                out _,
                out _))
        {
            ResetLocalBallisticCharge();
            return 1f;
        }

        if (!isAiming || aimDirection.sqrMagnitude <= 0.01f)
        {
            ResetLocalBallisticCharge();
            return 0f;
        }

        bool isMobileBallisticInput = MobileUIManager.IsForceMobile || Application.isMobilePlatform;
        float mobileAimStrength = 0f;
        bool mobileStickActive = inputHandler != null && inputHandler.TryGetMobileBallisticAimStrength(out mobileAimStrength);

        _localBallisticAimHeldTime += Time.deltaTime;
        float timeChargeNormalized = Mathf.Clamp01(_localBallisticAimHeldTime / Mathf.Max(chargeDuration, 0.01f));
        float desiredChargeNormalized = isMobileBallisticInput ? 0f : 1f;

        if (mobileStickActive)
        {
            desiredChargeNormalized = mobileAimStrength;
        }
        else if (inputHandler != null && inputHandler.TryGetAimWorldPoint(out Vector3 aimWorldPoint))
        {
            desiredChargeNormalized = GetDesiredChargeNormalizedFromGroundPoint(aimWorldPoint, minSpeedMultiplier, maxRange);
        }

        _localBallisticChargeNormalized = Mathf.Min(desiredChargeNormalized, timeChargeNormalized);
        return _localBallisticChargeNormalized;
    }

    private void ResetLocalBallisticCharge()
    {
        _localBallisticAimHeldTime = 0f;
        _localBallisticChargeNormalized = 0f;
        _mobileAimActive = false;
        _localBallisticFireReleased = false;
        _mobileBallisticReleaseArmed = false;
    }

    private bool TryGetCurrentBallisticAimConfig(
        UsableItemData selectedThrowable,
        out float minSpeedMultiplier,
        out float chargeDuration,
        out float maxRange,
        out float maxLaunchSpeed,
        out float launchHeight,
        out float gravity)
    {
        minSpeedMultiplier = 1f;
        chargeDuration = 0.01f;
        maxRange = 0.01f;
        maxLaunchSpeed = 0.01f;
        launchHeight = 0.01f;
        gravity = 0.01f;

        if (selectedThrowable != null && selectedThrowable.IsThrowable)
        {
            ThrowableItemConfig throwable = selectedThrowable.Throwable;
            minSpeedMultiplier = throwable.MinLaunchSpeedMultiplier;
            chargeDuration = throwable.ChargeDuration;
            maxRange = throwable.MaxRange;
            maxLaunchSpeed = throwable.LaunchSpeed;
            launchHeight = throwable.LaunchHeight;
            gravity = throwable.Gravity;
            return true;
        }

        if (_weapon != null && _weapon.CurrentWeaponData is GunData gunData && gunData.UseBallisticTrajectory)
        {
            minSpeedMultiplier = gunData.BallisticMinLaunchSpeedMultiplier;
            chargeDuration = gunData.BallisticChargeDuration;
            maxRange = gunData.Range;
            maxLaunchSpeed = gunData.ProjectileSpeed;
            launchHeight = gunData.BallisticLaunchHeight;
            gravity = gunData.BallisticGravity;
            return true;
        }

        return false;
    }

    private void PlayRejectedInputFeedback()
    {
        if (Owner == null || Time.time < _nextRejectedFeedbackTime)
        {
            return;
        }

        _nextRejectedFeedbackTime = Time.time + INPUT_REJECT_FEEDBACK_COOLDOWN;
        TargetRpc_PlayRejectedInputAudio(Owner);
    }

    [TargetRpc]
    private void TargetRpc_PlayRejectedInputAudio(NetworkConnection conn)
    {
        AudioManager.Instance?.PlayUi(_inputRejectedAudioCue);
    }

    public void OnUsableUseAnimationStarted(float useDuration)
    {
        if (IsOwner)
        {
            _localPendingUsableAnimationCommit = true;
        }

        _inventory?.SetSelectedUsableUseVisualActive(true);

        if (_usableUseVisualCoroutine != null)
        {
            StopCoroutine(_usableUseVisualCoroutine);
        }

        float visualDuration = Mathf.Max(useDuration, 0.1f);
        _usableUseVisualCoroutine = StartCoroutine(ClearUsableUseVisualAfterDelay(visualDuration));
    }

    public bool TryConsumePendingUsableAnimationCommit()
    {
        if (!GameStateGate.CanUseWeaponActions())
        {
            _localPendingUsableAnimationCommit = false;
            return false;
        }

        if (!_localPendingUsableAnimationCommit)
        {
            return false;
        }

        _localPendingUsableAnimationCommit = false;
        ServerRpc_CommitPendingUsableUse();
        return true;
    }

    public void OnAnimationEvent_UsableUseEnd()
    {
        ClearLocalUsableUseState();

        if (_usableUseVisualCoroutine != null)
        {
            StopCoroutine(_usableUseVisualCoroutine);
            _usableUseVisualCoroutine = null;
        }
    }

    private System.Collections.IEnumerator ClearUsableUseVisualAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);

        ClearLocalUsableUseState();
        _usableUseVisualCoroutine = null;
    }

    private void ClearLocalUsableUseState()
    {
        _localPendingUsableAnimationCommit = false;
        _inventory?.SetSelectedUsableUseVisualActive(false);
    }

    [ServerRpc]
    private void ServerRpc_CommitPendingUsableUse()
    {
        if (!GameStateGate.CanUseWeaponActions())
        {
            ClearPendingUsableUse();
            return;
        }

        if (!_serverPendingUsableUse)
        {
            return;
        }

        if (!CommitPendingUsableUse())
        {
            PlayRejectedInputFeedback();
        }
    }

    #endregion

    #region Rendering

    /// <summary>
    /// 로컬 클라이언트에서 직접 입력을 받아 조준선을 그립니다.
    /// SyncVar를 사용하지 않아 네트워크 지연 없이 부드럽습니다.
    /// </summary>
    private void RenderLocalAimVisualizer()
    {
        if (_aimVisualizer == null) return;

        if (!GameStateGate.CanProcessAim())
        {
            _aimVisualizer.HideAimIndicator();
            _aimVisualizer.HideSkillCapsuleIndicator();
            return;
        }

        if (ItemPickupEntry.IsAnyItemDragging)
        {
            _aimVisualizer.HideAimIndicator();
            _aimVisualizer.HideSkillCapsuleIndicator();
            return;
        }

        var inputHandler = GetComponent<PlayerInputHandler>();
        if (inputHandler == null) return;

        var playerController = GetComponent<PlayerController>();
        if (playerController != null && playerController.IsDashActionLocked)
        {
            _aimVisualizer.HideAimIndicator();
            _aimVisualizer.HideSkillCapsuleIndicator();
            return;
        }

        // 1. 로컬 입력 직접 조회
        UsableItemData selectedUsable = _inventory != null ? _inventory.GetSelectedUsableItemData() : null;
        Vector3 inputAimDir = GetResolvedLocalAimDirection(inputHandler, selectedUsable);
        bool isSkillHeld = inputHandler.IsSkillHeld();
        bool isSkillMoving = playerController != null &&
                             (playerController.IsSkillMoving ||
                              playerController.IsControlledSkillMoving ||
                              playerController.IsHardCrowdControlActive);

        // 2. 스킬 홀드 시 스킬 인디케이터 표시 (쿨다운 중이 아닐 때만)
        if ((isSkillHeld || (_weapon != null && _weapon.IsHoldSkillActive)) &&
            _weapon != null &&
            _weapon.CurrentWeaponData is MeleeWeaponData meleeData &&
            meleeData.HasSkill &&
            meleeData.SkillData != null &&
            (meleeData.SkillData.ActivationMode == SkillActivationMode.AimRelease ||
             (_weapon.IsHoldSkillActive && meleeData.SkillData.ActivationMode == SkillActivationMode.Hold)))
        {
            // 쿨다운 중이면 인디케이터 표시 안함
            if (_weapon.SkillCooldownRemainingTime > 0f && !_weapon.IsHoldSkillActive)
            {
                _aimVisualizer.HideSkillCapsuleIndicator();
                _aimVisualizer.HideAimIndicator();
            }
            else
            {
                var skillData = meleeData.SkillData;
                bool isHoldSkillIndicator = _weapon.IsHoldSkillActive &&
                                            meleeData.SkillData.ActivationMode == SkillActivationMode.Hold;
                Vector3 skillDir = isHoldSkillIndicator
                    ? transform.forward
                    : GetSkillAimDirection(
                        inputHandler?.GetMobileSkillAimDirection() ?? Vector3.zero,
                        inputAimDir,
                        playerController?.MoveDirection ?? Vector3.zero,
                        transform.forward
                    );

                if (skillData is IMeleeMovementSkillData movementSkillData &&
                    skillData is IMeleeHitSkillData hitSkillData)
                {
                    float indicatorDistance = meleeData.SkillData.ActivationMode == SkillActivationMode.Hold
                        ? hitSkillData.AttackRadius
                        : movementSkillData.ForwardDistance;
                    if (skillData is MeleeAttackSkillData attackSkillData &&
                        attackSkillData.UseCircularAimIndicator)
                    {
                        if (attackSkillData.UsePositionTargeting &&
                            TryResolveLocalSkillTargetPoint(inputHandler, skillDir, out Vector3 skillTargetPoint, out _))
                        {
                            _aimVisualizer.ShowSkillCircleIndicatorAt(skillTargetPoint, hitSkillData.AttackRadius);
                        }
                        else
                        {
                            _aimVisualizer.ShowSkillCircleIndicator(indicatorDistance, hitSkillData.AttackRadius, skillDir);
                        }
                    }
                    else
                    {
                        _aimVisualizer.ShowSkillCapsuleIndicator(indicatorDistance, hitSkillData.AttackRadius, skillDir);
                        _aimVisualizer.HideAimIndicator();
                    }
                }
                else
                {
                    _aimVisualizer.HideSkillCapsuleIndicator();
                    _aimVisualizer.ShowAimIndicator(
                        meleeData,
                        skillDir,
                        rangeOverride: GetEffectiveAimIndicatorRange(meleeData));
                }
            }
            return;
        }
        else
        {
            _aimVisualizer.HideSkillCapsuleIndicator();
        }

        // 스킬 이동 중에는 일반 조준선/인디케이터를 숨깁니다.
        if (isSkillMoving)
        {
            _aimVisualizer.HideAimIndicator();
            _aimVisualizer.HideSkillCapsuleIndicator();
            return;
        }

        bool regularAimHeld = inputHandler.IsAimPressed();
        bool attackHeld = inputHandler.IsAttackHeld();
        bool rawAttackHeld = inputHandler.IsRawAttackHeld();
        bool rawBallisticAimHeld = GetRawLocalBallisticAimHeld(selectedUsable, inputHandler, regularAimHeld, rawAttackHeld);
        bool isMobileBallisticInput = MobileUIManager.IsForceMobile || Application.isMobilePlatform;
        bool mobileStickActive = isMobileBallisticInput &&
                                 HasReleaseUseContext(selectedUsable) &&
                                 IsMobileBallisticStickActive(inputHandler);
        bool ballisticAimHeld = HasReleaseUseContext(selectedUsable) && isMobileBallisticInput
            ? (rawBallisticAimHeld && mobileStickActive && !_localBallisticAimCanceledUntilRelease)
            : (rawBallisticAimHeld && !_localBallisticAimCanceledUntilRelease);
        bool canFireCurrentAim = CanFireCurrentAimAction(selectedUsable);

        _aimVisualizer.SetIndicatorAvailability(canFireCurrentAim);

        if (selectedUsable != null && selectedUsable.IsSecurityCameraDeployable)
        {
            RenderLocalSecurityCameraPlacementPreview(selectedUsable);
            return;
        }

        // 3. 탄도 무기는 전용 조준 입력(PC: 좌클릭 홀드 / 모바일: 조준 스틱 홀드) 동안만 표시합니다.
        if (ballisticAimHeld && inputAimDir.sqrMagnitude > 0.01f && selectedUsable != null && selectedUsable.IsThrowable)
        {
            ThrowableItemConfig throwable = selectedUsable.Throwable;
            if (isMobileBallisticInput)
            {
                if (TryResolveLocalMobileBallisticPreview(
                        selectedUsable,
                        inputHandler,
                        inputAimDir,
                        out Vector3 previewDirection,
                        out float previewLaunchSpeed,
                        out float previewLaunchHeight,
                        out Vector3 previewTargetPoint))
                {
                    _aimVisualizer.ShowThrowableIndicator(
                        selectedUsable,
                        previewDirection,
                        previewLaunchSpeed,
                        previewLaunchHeight);
                }
                else
                {
                    float chargedLaunchSpeed = GetPreviewLaunchSpeed(throwable.LaunchSpeed, throwable.MinLaunchSpeedMultiplier);
                    float chargedLaunchHeight = GetBallisticLaunchHeight(throwable.LaunchHeight, _localBallisticChargeNormalized);
                    _aimVisualizer.ShowThrowableIndicator(
                        selectedUsable,
                        inputAimDir,
                        chargedLaunchSpeed,
                        chargedLaunchHeight);
                }
            }
            else if (TryGetCurrentBallisticAimConfig(
                    selectedUsable,
                    out float minSpeedMultiplier,
                    out _,
                    out float maxRange,
                    out _,
                    out float maxLaunchHeight,
                    out float gravity) &&
                TryBuildLocalBallisticTargetPoint(inputHandler, inputAimDir, minSpeedMultiplier, maxRange, out Vector3 chargedTargetPoint) &&
                BallisticTrajectoryUtility.TrySolveLaunchToTarget(
                    _aimVisualizer.GetBallisticOrigin(),
                    chargedTargetPoint,
                    GetBallisticLaunchHeight(maxLaunchHeight, _localBallisticChargeNormalized),
                    gravity,
                    out Vector3 exactDirection,
                    out float exactLaunchSpeed))
            {
                _aimVisualizer.ShowThrowableIndicator(
                    selectedUsable,
                    exactDirection,
                    exactLaunchSpeed,
                    GetBallisticLaunchHeight(maxLaunchHeight, _localBallisticChargeNormalized));
            }
            else
            {
                float chargedLaunchSpeed = GetPreviewLaunchSpeed(throwable.LaunchSpeed, throwable.MinLaunchSpeedMultiplier);
                _aimVisualizer.ShowThrowableIndicator(
                    selectedUsable,
                    inputAimDir,
                    chargedLaunchSpeed,
                    GetBallisticLaunchHeight(throwable.LaunchHeight, _localBallisticChargeNormalized));
            }
        }
        else if (ballisticAimHeld && inputAimDir.sqrMagnitude > 0.01f && selectedUsable != null && selectedUsable.IsDeployable)
        {
            DeployableItemConfig deployable = selectedUsable.Deployable;
            if (selectedUsable.IsSecurityCameraDeployable)
            {
                SecurityCameraItemConfig camera = selectedUsable.SecurityCamera;
                bool canAttach = DeployablePlacementUtility.TryGetWallAttachmentPreview(
                    transform,
                    _aimVisualizer,
                    inputAimDir,
                    deployable.ForwardDistance,
                    camera.AttachLayers,
                    camera.AttachOffset,
                    camera.AttachHeight,
                    camera.GetAttachmentPrefab(selectedUsable.ModelPrefab),
                    camera.AttachPointName,
                    out Vector3 previewPosition,
                    out Quaternion previewRotation,
                    out Vector3 previewForward,
                    out _);
                _aimVisualizer.SetIndicatorAvailability(canAttach);
                _aimVisualizer.ShowSecurityCameraIndicator(
                    previewPosition,
                    previewRotation,
                    previewForward,
                    camera.VisionRange,
                    camera.VisionAngle,
                    camera.ObstacleLayers,
                    camera.BlueprintScale,
                    camera.GetVisualPrefab(selectedUsable.ModelPrefab));
            }
            else
            {
                bool canDeploy = DeployablePlacementUtility.TryGetPlacementPreview(
                    transform,
                    _aimVisualizer,
                    inputAimDir,
                    deployable.ForwardDistance,
                    deployable.BlockLayers,
                    deployable.GroundLayers,
                    out Vector3 previewPosition,
                    out _,
                    out _);
                _aimVisualizer.SetIndicatorAvailability(canDeploy);
                _aimVisualizer.ShowDeployableIndicator(previewPosition, deployable.Radius);
            }
        }
        else if (ballisticAimHeld && inputAimDir.sqrMagnitude > 0.01f && _weapon != null && _weapon.CurrentWeaponData is GunData ballisticGunData && ballisticGunData.UseBallisticTrajectory)
        {
            if (isMobileBallisticInput)
            {
                if (TryResolveLocalMobileBallisticPreview(
                        null,
                        inputHandler,
                        inputAimDir,
                        out Vector3 previewDirection,
                        out float previewLaunchSpeed,
                        out float previewLaunchHeight,
                        out Vector3 previewTargetPoint))
                {
                    _aimVisualizer.ShowAimIndicator(
                        _weapon.CurrentWeaponData,
                        previewDirection,
                        previewLaunchSpeed,
                        previewLaunchHeight,
                        GetEffectiveAimIndicatorRange(_weapon.CurrentWeaponData));
                }
                else
                {
                    float chargedLaunchSpeed = GetPreviewLaunchSpeed(ballisticGunData.ProjectileSpeed, ballisticGunData.BallisticMinLaunchSpeedMultiplier);
                    float chargedLaunchHeight = GetBallisticLaunchHeight(ballisticGunData.BallisticLaunchHeight, _localBallisticChargeNormalized);
                    _aimVisualizer.ShowAimIndicator(
                        _weapon.CurrentWeaponData,
                        inputAimDir,
                        chargedLaunchSpeed,
                        chargedLaunchHeight,
                        GetEffectiveAimIndicatorRange(_weapon.CurrentWeaponData));
                }
            }
            else if (TryGetCurrentBallisticAimConfig(
                    null,
                    out float minSpeedMultiplier,
                    out _,
                    out float maxRange,
                    out _,
                    out float maxLaunchHeight,
                    out float gravity) &&
                TryBuildLocalBallisticTargetPoint(inputHandler, inputAimDir, minSpeedMultiplier, maxRange, out Vector3 chargedTargetPoint) &&
                BallisticTrajectoryUtility.TrySolveLaunchToTarget(
                    _aimVisualizer.GetBallisticOrigin(),
                    chargedTargetPoint,
                    GetBallisticLaunchHeight(maxLaunchHeight, _localBallisticChargeNormalized),
                    gravity,
                    out Vector3 exactDirection,
                    out float exactLaunchSpeed))
            {
                _aimVisualizer.ShowAimIndicator(
                    _weapon.CurrentWeaponData,
                    exactDirection,
                    exactLaunchSpeed,
                    GetBallisticLaunchHeight(maxLaunchHeight, _localBallisticChargeNormalized),
                    GetEffectiveAimIndicatorRange(_weapon.CurrentWeaponData));
            }
            else
            {
                float chargedLaunchSpeed = GetPreviewLaunchSpeed(ballisticGunData.ProjectileSpeed, ballisticGunData.BallisticMinLaunchSpeedMultiplier);
                _aimVisualizer.ShowAimIndicator(
                    _weapon.CurrentWeaponData,
                    inputAimDir,
                    chargedLaunchSpeed,
                    GetBallisticLaunchHeight(ballisticGunData.BallisticLaunchHeight, _localBallisticChargeNormalized),
                    GetEffectiveAimIndicatorRange(_weapon.CurrentWeaponData));
            }
        }
        else if (!HasReleaseUseContext(selectedUsable) && regularAimHeld && inputAimDir.sqrMagnitude > 0.01f && _weapon != null && _weapon.CurrentWeaponData != null)
        {
            _aimVisualizer.ShowAimIndicator(
                _weapon.CurrentWeaponData,
                inputAimDir,
                rangeOverride: GetEffectiveAimIndicatorRange(_weapon.CurrentWeaponData));
        }
        else
        {
            _aimVisualizer.HideAimIndicator();
        }
    }

    private float GetEffectiveAimIndicatorRange(WeaponData weaponData)
    {
        if (weaponData == null)
        {
            return 0f;
        }

        if (weaponData is not MeleeWeaponData)
        {
            return weaponData.Range;
        }

        if (_cardSystem == null)
        {
            _cardSystem = GetComponent<PlayerCardSystem>();
        }

        if (_cardSystem == null)
        {
            return weaponData.Range;
        }

        FirePipelineData pipelineData = new()
        {
            BaseDamage = weaponData.Damage,
            FinalDamage = weaponData.Damage,
            BaseProjectileCount = 1,
            FinalProjectileCount = 1,
            BaseRange = weaponData.Range,
            FinalRange = weaponData.Range,
            FireMode = weaponData.FireMode,
            SourceWeaponType = WeaponType.Melee,
            Owner = Owner
        };

        pipelineData = _cardSystem.ProcessFire(pipelineData);
        return Mathf.Max(0.01f, pipelineData.FinalRange);
    }

    private void RenderLocalSecurityCameraPlacementPreview(UsableItemData selectedUsable)
    {
        Vector3 placementDirection = GetSecurityCameraPlacementDirection();
        if (_aimVisualizer == null || selectedUsable == null || placementDirection.sqrMagnitude <= 0.01f)
        {
            _aimVisualizer?.HideAimIndicator();
            return;
        }

        DeployableItemConfig deployable = selectedUsable.Deployable;
        SecurityCameraItemConfig camera = selectedUsable.SecurityCamera;
        bool canAttach = DeployablePlacementUtility.TryGetWallAttachmentPreview(
            transform,
            _aimVisualizer,
            placementDirection,
            deployable.ForwardDistance,
            camera.AttachLayers,
            camera.AttachOffset,
            camera.AttachHeight,
            camera.GetAttachmentPrefab(selectedUsable.ModelPrefab),
            camera.AttachPointName,
            out Vector3 previewPosition,
            out Quaternion previewRotation,
            out Vector3 previewForward,
            out bool hasWallHit);

        if (!hasWallHit)
        {
            _aimVisualizer.HideAimIndicator();
            return;
        }

        _aimVisualizer.SetIndicatorAvailability(canAttach);
        _aimVisualizer.ShowSecurityCameraIndicator(
            previewPosition,
            previewRotation,
            previewForward,
            camera.VisionRange,
            camera.VisionAngle,
            camera.ObstacleLayers,
            camera.BlueprintScale,
            camera.GetVisualPrefab(selectedUsable.ModelPrefab));
    }

    private float GetPreviewLaunchSpeed(float maxLaunchSpeed, float minSpeedMultiplier)
    {
        float normalized = Mathf.Clamp01(_localBallisticChargeNormalized);
        float safeMinMultiplier = Mathf.Clamp(minSpeedMultiplier, 0.05f, 1f);
        float speedMultiplier = Mathf.Lerp(safeMinMultiplier, 1f, normalized);
        return Mathf.Max(maxLaunchSpeed * speedMultiplier, 0.01f);
    }

    private float GetBallisticLaunchHeight(float maxLaunchHeight, float chargeNormalized)
    {
        return BallisticTrajectoryUtility.GetLaunchHeightByDistance(maxLaunchHeight, chargeNormalized);
    }

    private bool CanFireCurrentAimAction(UsableItemData selectedThrowable)
    {
        if (_weapon == null)
        {
            return false;
        }

        if (selectedThrowable != null && selectedThrowable.UsesReleaseAim)
        {
            return true;
        }

        if (selectedThrowable != null && selectedThrowable.IsSecurityCameraDeployable)
        {
            return true;
        }

        if (selectedThrowable != null && selectedThrowable.UsesImmediateActivation)
        {
            return true;
        }

        if (_weapon.CurrentWeaponData is GunData)
        {
            return !_weapon.IsReloading.Value &&
                   _weapon.CurrentAmmo.Value > 0;
        }

        if (_weapon.CurrentWeaponData is MeleeWeaponData)
        {
            return !_weapon.IsUsingSkill.Value;
        }

        return false;
    }

    private bool IsBallisticWeaponSelected()
    {
        return _weapon != null &&
               _weapon.CurrentWeaponData is GunData gunData &&
               gunData.UseBallisticTrajectory;
    }

    private bool GetRawLocalBallisticAimHeld(
        UsableItemData selectedThrowable,
        PlayerInputHandler inputHandler,
        bool aimPressed,
        bool rawAttackHeld)
    {
        if (!HasReleaseUseContext(selectedThrowable))
        {
            return false;
        }

        if (MobileUIManager.IsForceMobile || Application.isMobilePlatform)
        {
            return aimPressed;
        }

        if (!_localBallisticAimHeld && inputHandler != null && inputHandler.IsPointerOverBlockingUi())
        {
            return false;
        }

        return rawAttackHeld;
    }

    private bool GetLocalBallisticCancelRequested(
        UsableItemData selectedThrowable,
        PlayerInputHandler inputHandler,
        bool regularAimPressed,
        bool rawBallisticAimHeld)
    {
        if (!HasReleaseUseContext(selectedThrowable) || !rawBallisticAimHeld)
        {
            return false;
        }

        if (MobileUIManager.IsForceMobile || Application.isMobilePlatform)
        {
            return false;
        }

        return regularAimPressed;
    }

    private bool HasBallisticContext(UsableItemData selectedThrowable)
    {
        if (selectedThrowable != null && selectedThrowable.IsSecurityCameraDeployable)
        {
            return false;
        }

        return (selectedThrowable != null && selectedThrowable.IsThrowable) || IsBallisticWeaponSelected();
    }

    private bool HasReleaseUseContext(UsableItemData selectedUsable)
    {
        if (selectedUsable != null && selectedUsable.IsSecurityCameraDeployable)
        {
            return false;
        }

        return (selectedUsable != null && selectedUsable.UsesReleaseAim) || IsBallisticWeaponSelected();
    }

    private void ResetServerBallisticAimCache()
    {
        _serverCachedBallisticAimDirection = Vector3.zero;
        _serverCachedBallisticAimWorldPoint = Vector3.zero;
        _serverHasCachedBallisticAimWorldPoint = false;
        _serverCachedBallisticChargeNormalized = 1f;
        _serverCachedBallisticInputFromMobile = false;
    }

    private bool TryBuildLocalBallisticTargetPoint(PlayerInputHandler inputHandler, Vector3 aimDirection, float minSpeedMultiplier, float maxRange, out Vector3 targetPoint)
    {
        targetPoint = Vector3.zero;
        if (_aimVisualizer == null)
        {
            return false;
        }

        if (inputHandler != null && inputHandler.TryGetAimWorldPoint(out Vector3 aimWorldPoint))
        {
            return TryBuildBallisticTargetPoint(aimWorldPoint, aimDirection, _localBallisticChargeNormalized, minSpeedMultiplier, maxRange, out targetPoint);
        }

        return TryBuildBallisticTargetPoint(Vector3.zero, aimDirection, _localBallisticChargeNormalized, minSpeedMultiplier, maxRange, out targetPoint);
    }

    private bool TryBuildBallisticTargetPoint(
        Vector3 aimWorldPoint,
        Vector3 aimDirection,
        float chargeNormalized,
        float minSpeedMultiplier,
        float maxRange,
        out Vector3 targetPoint)
    {
        targetPoint = Vector3.zero;

        if (_aimVisualizer == null)
        {
            return false;
        }

        Vector3 origin = _aimVisualizer.GetBallisticOrigin();
        float minimumReachDistance = Mathf.Max(maxRange * Mathf.Clamp(minSpeedMultiplier, 0.01f, 1f), 0.01f);
        float chargedReachDistance = Mathf.Lerp(minimumReachDistance, maxRange, Mathf.Clamp01(chargeNormalized));

        Vector3 flatDirection;
        float finalDistance = chargedReachDistance;
        float targetY = origin.y;

        if (aimWorldPoint != Vector3.zero)
        {
            Vector3 flatOffset = new Vector3(aimWorldPoint.x - origin.x, 0f, aimWorldPoint.z - origin.z);
            if (flatOffset.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            flatDirection = flatOffset.normalized;
            finalDistance = Mathf.Min(flatOffset.magnitude, chargedReachDistance);
            targetY = aimWorldPoint.y;
        }
        else
        {
            flatDirection = new Vector3(aimDirection.x, 0f, aimDirection.z);
            if (flatDirection.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            flatDirection.Normalize();
        }

        targetPoint = origin + flatDirection * finalDistance;
        targetPoint.y = targetY;
        return true;
    }

    private bool TryProjectBallisticTargetPointToGround(Vector3 sourcePoint, out Vector3 projectedPoint)
    {
        Vector3 rayOrigin = sourcePoint + Vector3.up * 50f;
        if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 100f, LayerMask.GetMask("Ground"), QueryTriggerInteraction.Ignore))
        {
            projectedPoint = hit.point;
            return true;
        }

        projectedPoint = sourcePoint;
        return false;
    }

    private bool IsMobileBallisticStickActive(PlayerInputHandler inputHandler)
    {
        if (MobileAimInputState.HasTracker)
        {
            return MobileAimInputState.PointerRadiusNormalized > MOBILE_BALLISTIC_CENTER_RADIUS_RATIO;
        }

        return inputHandler != null &&
               inputHandler.GetRawMobileAimMagnitude() >= MOBILE_BALLISTIC_CANCEL_THRESHOLD;
    }

    private bool GetSecurityCameraMobileInstallPressed(PlayerInputHandler inputHandler)
    {
        if (inputHandler == null)
        {
            _localSecurityCameraMobileInstallLatched = false;
            return false;
        }

        float magnitude = MobileAimInputState.HasTracker
            ? MobileAimInputState.PointerRadiusNormalized
            : inputHandler.GetRawMobileAimMagnitude();
        if (magnitude <= SECURITY_CAMERA_MOBILE_INSTALL_RESET_THRESHOLD)
        {
            _localSecurityCameraMobileInstallLatched = false;
            return false;
        }

        if (magnitude < SECURITY_CAMERA_MOBILE_INSTALL_THRESHOLD || _localSecurityCameraMobileInstallLatched)
        {
            return false;
        }

        _localSecurityCameraMobileInstallLatched = true;
        return true;
    }

    private Vector3 GetSecurityCameraPlacementDirection()
    {
        Vector3 forward = transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude <= 0.0001f)
        {
            return Vector3.forward;
        }

        return forward.normalized;
    }

    private Vector3 GetResolvedLocalAimDirection(PlayerInputHandler inputHandler, UsableItemData selectedThrowable)
    {
        if (inputHandler == null)
        {
            return Vector3.zero;
        }

        if ((MobileUIManager.IsForceMobile || Application.isMobilePlatform) && HasReleaseUseContext(selectedThrowable))
        {
            return inputHandler.GetBallisticAimDirection();
        }

        return inputHandler.GetAimDirection();
    }

    [System.Diagnostics.Conditional("PROJECTVOID_MELEE_DEBUG")]
    private void TraceMeleeInput(string message)
    {
    }

    private static string FormatVector(Vector3 value)
    {
        return $"({value.x:F2}, {value.y:F2}, {value.z:F2})";
    }

    private float GetDesiredChargeNormalizedFromGroundPoint(Vector3 aimWorldPoint, float minSpeedMultiplier, float maxRange)
    {
        if (_aimVisualizer == null)
        {
            return 1f;
        }

        Vector3 origin = _aimVisualizer.GetBallisticOrigin();
        Vector3 flatOffset = new Vector3(aimWorldPoint.x - origin.x, 0f, aimWorldPoint.z - origin.z);
        float distanceToCursor = flatOffset.magnitude;
        float minReachDistance = Mathf.Max(maxRange * Mathf.Clamp(minSpeedMultiplier, 0.01f, 1f), 0.01f);
        return Mathf.Clamp01(Mathf.InverseLerp(minReachDistance, maxRange, distanceToCursor));
    }

    #endregion
}
