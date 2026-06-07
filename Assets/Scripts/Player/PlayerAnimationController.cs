using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

/// <summary>
/// 플레이어 애니메이션을 관리합니다.
/// Counter + OnChange 패턴으로 네트워크 동기화합니다.
/// </summary>
public class PlayerAnimationController : NetworkBehaviour
{
    #region Constants

    private static readonly int HASH_IS_MOVING = Animator.StringToHash("isMoving");
    private static readonly int HASH_MOVE_DIRECTION_X = Animator.StringToHash("MoveDirectionX");
    private static readonly int HASH_MOVE_DIRECTION_Y = Animator.StringToHash("MoveDirectionY");
    private static readonly int HASH_MOVE_SPEED_MULTIPLIER = Animator.StringToHash("MoveSpeedMultiplier");
    private static readonly int HASH_MELEE_ATTACK = Animator.StringToHash("MeleeAttack");
    private static readonly int HASH_MELEE_ATTACK_SPEED = Animator.StringToHash("MeleeAttackSpeed");
    private static readonly int HASH_MELEE_ATTACK_COMBO_INDEX = Animator.StringToHash("MeleeAttackComboIndex");
    private static readonly int HASH_USE_FULL_BODY_MELEE_ATTACK = Animator.StringToHash("UseFullBodyMeleeAttack");
    private static readonly int HASH_USE_ITEM = Animator.StringToHash("UseItem");
    private static readonly int HASH_USE_ITEM_SPEED = Animator.StringToHash("UseItemSpeed");
    private static readonly int HASH_SKILL_SPEED = Animator.StringToHash("SkillSpeed");
    private static readonly int HASH_HIT = Animator.StringToHash("Hit");
    private static readonly int HASH_RELOAD = Animator.StringToHash("Reload");
    private static readonly int HASH_RELOAD_SPEED = Animator.StringToHash("ReloadSpeed");
    private static readonly int HASH_DIE = Animator.StringToHash("Die");
    private static readonly int HASH_VICTORY = Animator.StringToHash("Victory");
    private static readonly int HASH_SKILL = Animator.StringToHash("Skill");
    private static readonly int HASH_DASH_START = Animator.StringToHash("DashStart");
    private static readonly int HASH_DASH_END = Animator.StringToHash("DashEnd");
    private static readonly int HASH_TRIGGER_ANTI_GRAVITY = Animator.StringToHash("TriggerAntiGravity");
    private static readonly int HASH_TRIGGER_STUN = Animator.StringToHash("TriggerStun");

    private const string LAYER_UPPER_BODY = "Upper Body Layer";
    private const string LAYER_UPPER_BODY_ACTION = "UpperBodyActionLayer";
    private const string LAYER_FULL_BODY_ACTION = "FullBodyActionLayer";
    private const string STATE_PUNCH = "Punch";
    private const string STATE_MELEE_ATTACK_02 = "MeleeAttack02";
    private const string STATE_MELEE_ATTACK_03 = "MeleeAttack03";
    private const string STATE_MELEE_ATTACK_04 = "MeleeAttack04";
    private const string STATE_HIT = "Hit";
    private const string STATE_RELOAD = "Reload";
    private const string STATE_USE_ITEM = "UseItem";
    private const string STATE_DIE = "Die";
    private const string STATE_VICTORY = "Victory";
    private const string STATE_SKILL = "Skill";
    private const string STATE_DASH_START = "DashStart";
    private const string STATE_DASH_END = "DashEnd";
    private const string STATE_LOCOMOTION_BLEND_TREE = "Blend Tree";
    private const string ORIGINAL_SKILL_CLIP_NAME = "Armature_HammerSkill";
    private const string ORIGINAL_MELEE_ATTACK_CLIP_PUNCH = "Armature_Punch";
    private const string ORIGINAL_MELEE_ATTACK_CLIP_02 = "Armature_MeleeAttack02";
    private const string ORIGINAL_MELEE_ATTACK_CLIP_03 = "Armature_MeleeAttack03";
    private const string ORIGINAL_MELEE_ATTACK_CLIP_04 = "Armature_MeleeAttack04";
    private const byte ACTION_NONE = 0;
    private const byte ACTION_MELEE_ATTACK = 1;
    private const byte ACTION_HIT = 2;
    private const byte ACTION_RELOAD = 3;
    private const byte ACTION_DIE = 4;
    private const byte ACTION_VICTORY = 5;
    private const byte ACTION_SKILL = 6;
    private const byte ACTION_USE_ITEM = 7;
    private const float FALLBACK_MELEE_ATTACK_DURATION = 0.5f;
    private const float FALLBACK_MELEE_ATTACK_SPEED = 1f;
    private const float FALLBACK_DASH_START_LENGTH = 0.67f;
    private const float FALLBACK_DASH_END_LENGTH = 0.5f;
    private const float DASH_HOLD_NORMALIZED_TIME = 0.999f;
    private const float MIN_ACTION_ANIMATION_SPEED = 0.01f;
    private const float DEFAULT_ACTION_LAYER_RESTORE_PADDING = 0.05f;
    private const float MELEE_ACTION_LAYER_RESTORE_PADDING = 0f;
    private const int MELEE_COMBO_SLOT_COUNT = 4;

    #endregion

    #region Serialized Fields

    [Header("애니메이터")]
    [SerializeField] private Animator _animator;

    [Header("애니메이션 설정")]
    [SerializeField] private float _reloadAnimationLength = 1f;
    [SerializeField] private float _hitAnimationDuration = 0.35f;
    [SerializeField] private float _dieAnimationDuration = 5f;
    [SerializeField] private float _victoryAnimationDuration = 5f;

    [Header("이동 애니메이션")]
    [Tooltip("이동 방향 Blend Tree 파라미터가 목표값까지 따라가는 시간입니다.")]
    [SerializeField] [Min(0f)] private float _moveDirectionDampTime = 0.08f;

    [Tooltip("이동 애니메이션 속도 배율 파라미터가 목표값까지 따라가는 시간입니다.")]
    [SerializeField] [Min(0f)] private float _moveSpeedDampTime = 0.08f;

    [Tooltip("이동 애니메이션 재생 속도 배율의 최소값입니다.")]
    [SerializeField] [Min(0.01f)] private float _minMoveAnimationSpeed = 0.45f;

    [Tooltip("이동 애니메이션 재생 속도 배율의 최대값입니다.")]
    [SerializeField] [Min(0.01f)] private float _maxMoveAnimationSpeed = 2.25f;

    [Header("액션 애니메이션")]
    [Tooltip("공격속도/재장전속도 보너스가 애니메이션에 반영될 때 허용할 최대 재생 속도입니다.")]
    [SerializeField] [Min(0.1f)] private float _maxActionAnimationSpeed = 3f;

    [Tooltip("근접 연타 상태 사이를 고정 시간으로 블렌딩하는 시간입니다.")]
    [SerializeField] [Min(0f)] private float _meleeAttackCrossFadeDuration = 0.05f;

    [Header("액션 레이어 페이드")]
    [Tooltip("상체 액션 레이어가 켜지는 시간입니다.")]
    [SerializeField] [Min(0f)] private float _upperBodyActionFadeInDuration = 0.04f;

    [Tooltip("상체 액션 레이어가 기본 Weight로 돌아가는 시간입니다.")]
    [SerializeField] [Min(0f)] private float _upperBodyActionFadeOutDuration = 0.08f;

    [Tooltip("전신 액션 레이어가 켜지는 시간입니다.")]
    [SerializeField] [Min(0f)] private float _fullBodyActionFadeInDuration = 0.06f;

    [Tooltip("전신 액션 레이어가 기본 Weight로 돌아가는 시간입니다.")]
    [SerializeField] [Min(0f)] private float _fullBodyActionFadeOutDuration = 0.1f;

    [Header("대시 애니메이션")]
    [SerializeField] private AnimationClip _dashStartClip;
    [SerializeField] private AnimationClip _dashEndClip;

    [Header("대시 이펙트")]
    [SerializeField] private Transform _dashEffectAnchor;
    [SerializeField] private GameObject _dashEffectPrefab;
    [SerializeField] [Min(0.05f)] private float _dashEffectLifetime = 3f;

    #endregion

    #region SyncVars

    public readonly SyncVar<bool> IsMoving = new();
    public readonly SyncVar<float> MoveDirectionX = new();
    public readonly SyncVar<float> MoveDirectionY = new();
    public readonly SyncVar<float> MoveSpeedMultiplier = new(1f);
    public readonly SyncVar<byte> ActiveAction = new();
    public readonly SyncVar<uint> ActiveActionStartTick = new();
    public readonly SyncVar<float> ActiveActionDuration = new();
    public readonly SyncVar<float> MeleeAttackSpeed = new();
    public readonly SyncVar<int> MeleeAttackComboIndex = new();
    public readonly SyncVar<bool> UseFullBodyMeleeAttackAnimation = new();
    public readonly SyncVar<int> MeleeAttackCounter = new();
    public readonly SyncVar<int> HitCounter = new();
    public readonly SyncVar<float> ReloadSpeed = new();
    public readonly SyncVar<int> ReloadCounter = new();
    public readonly SyncVar<int> DieCounter = new();
    public readonly SyncVar<int> VictoryCounter = new();
    public readonly SyncVar<float> SkillSpeed = new();
    public readonly SyncVar<bool> UseFinalSkillClip = new();
    public readonly SyncVar<bool> UseFullBodySkillAnimation = new();
    public readonly SyncVar<int> SkillCounter = new();
    public readonly SyncVar<string> UsableUseItemId = new();
    public readonly SyncVar<float> UsableUseSpeed = new();
    public readonly SyncVar<int> UsableUseCounter = new();
    public readonly SyncVar<uint> DashVisualStartTick = new();
    public readonly SyncVar<float> DashVisualDirectionX = new();
    public readonly SyncVar<float> DashVisualDirectionZ = new();
    public readonly SyncVar<float> DashVisualHoldDuration = new();
    public readonly SyncVar<byte> DashVisualEventType = new();
    public readonly SyncVar<int> DashVisualCounter = new();

    #endregion

    #region Private Fields

    private int _upperBodyLayerIndex;
    private int _upperBodyActionLayerIndex;
    private int _fullBodyActionLayerIndex;
    private RuntimeAnimatorController _defaultController;
    private AnimatorOverrideController _weaponOverrideController;
    private AnimatorOverrideController _usableOverrideController;
    private AnimatorOverrideController _activeUsableOverrideController;
    private AnimatorOverrideController _composedOverrideController;
    private RuntimeAnimatorController _appliedDefaultController;
    private AnimatorOverrideController _appliedWeaponOverrideController;
    private AnimatorOverrideController _appliedUsableOverrideController;
    private AnimatorOverrideController _appliedActiveUsableOverrideController;
    private AnimationClip _appliedActiveSkillOverrideClip;
    private NetworkedWeapon _networkedWeapon;
    private PlayerController _playerController;
    private StatusEffectController _statusEffectController;
    private PlayerAimController _aimController;
    private PlayerInventory _inventory;
    private readonly List<KeyValuePair<AnimationClip, AnimationClip>> _overridePairs = new();
    private Vector3 _defaultAnimatorLocalPosition;
    private bool _hasCachedAnimatorLocalPosition;
    private bool _hasIsMovingParameter;
    private bool _hasMoveDirectionXParameter;
    private bool _hasMoveDirectionYParameter;
    private bool _hasMoveSpeedMultiplierParameter;
    private bool _hasMeleeAttackComboIndexParameter;
    private bool _hasUseFullBodyMeleeAttackParameter;
    private bool _hasDashStartTriggerParameter;
    private bool _hasDashEndTriggerParameter;
    private bool _hasAntiGravityTriggerParameter;
    private bool _hasStunTriggerParameter;
    private float _defaultUpperBodyLayerWeight = 1f;
    private float _defaultUpperBodyActionLayerWeight;
    private float _defaultFullBodyActionLayerWeight;
    private Coroutine _activeUsableOverrideClearCoroutine;
    private Coroutine _activeSkillOverrideClearCoroutine;
    private Coroutine _upperBodyActionLayerRestoreCoroutine;
    private Coroutine _fullBodyActionLayerRestoreCoroutine;
    private Coroutine _upperBodyActionLayerFadeCoroutine;
    private Coroutine _fullBodyActionLayerFadeCoroutine;
    private Coroutine _lateObserverRestoreCoroutine;
    private AnimationClip _activeSkillOverrideClip;
    private bool _hasLocalMovementState;
    private bool _localIsMoving;
    private float _localMoveDirectionX;
    private float _localMoveDirectionY;
    private float _localMoveSpeedMultiplier = 1f;
    private int _lastHandledMeleeAttackCounter;
    private int _lastHandledHitCounter;
    private int _lastHandledReloadCounter;
    private int _lastHandledDieCounter;
    private int _lastHandledVictoryCounter;
    private int _lastHandledSkillCounter;
    private int _lastHandledUsableUseCounter;
    private int _lastHandledDashCounter;
    private Coroutine _activeDashCoroutine;
    private uint _activeDashStartTick;
    private bool _isDashVisualActive;
    private bool _isDashEndVisualActive;

    #endregion

    #region Fishnet Lifecycle

    public override void OnStartNetwork()
    {
        base.OnStartNetwork();

        _networkedWeapon = GetComponent<NetworkedWeapon>();
        _playerController = GetComponent<PlayerController>();
        _statusEffectController = GetComponent<StatusEffectController>();
        _aimController = GetComponent<PlayerAimController>();
        _inventory = GetComponent<PlayerInventory>();

        if (_animator == null)
        {
            _animator = GetComponentInChildren<Animator>(true);
        }

        if (_animator == null)
        {
            Debug.LogError("[PlayerAnimationController] Animator를 찾을 수 없습니다!");
            return;
        }

        // Animator가 자식 GameObject에 있으면 AnimationEvent가 root의 PlayerAnimationController를
        // 호출하지 못하므로, Animator GameObject에 EventRelay를 동적 부착해 forward 시킨다.
        EnsureAnimationEventRelay();

        // 기본 컨트롤러 백업
        _defaultController = _animator.runtimeAnimatorController;
        _upperBodyLayerIndex = _animator.GetLayerIndex(LAYER_UPPER_BODY);
        _upperBodyActionLayerIndex = _animator.GetLayerIndex(LAYER_UPPER_BODY_ACTION);
        _fullBodyActionLayerIndex = _animator.GetLayerIndex(LAYER_FULL_BODY_ACTION);
        _defaultUpperBodyLayerWeight = IsUpperBodyLayerValid() ? _animator.GetLayerWeight(_upperBodyLayerIndex) : 1f;
        _defaultUpperBodyActionLayerWeight = IsUpperBodyActionLayerValid() ? _animator.GetLayerWeight(_upperBodyActionLayerIndex) : 0f;
        _defaultFullBodyActionLayerWeight = IsFullBodyActionLayerValid() ? _animator.GetLayerWeight(_fullBodyActionLayerIndex) : 0f;
        _defaultAnimatorLocalPosition = _animator.transform.localPosition;
        _hasCachedAnimatorLocalPosition = true;
        CacheOptionalParameters();
        if (_hasMoveSpeedMultiplierParameter)
        {
            _animator.SetFloat(HASH_MOVE_SPEED_MULTIPLIER, 1f);
        }

        _animator.SetFloat(HASH_MELEE_ATTACK_SPEED, 1f);
        _animator.SetFloat(HASH_USE_ITEM_SPEED, 1f);
        _animator.SetFloat(HASH_SKILL_SPEED, 1f);

        TraceMeleeAnimation($"OnStartNetwork: Animator={_animator.name}, UpperBodyLayerIndex={_upperBodyLayerIndex}, UpperBodyActionLayerIndex={_upperBodyActionLayerIndex}, FullBodyActionLayerIndex={_fullBodyActionLayerIndex}, DefaultUpperBodyActionWeight={_defaultUpperBodyActionLayerWeight:F2}, DefaultFullBodyActionWeight={_defaultFullBodyActionLayerWeight:F2}");

        // OnChange 이벤트 구독
        MeleeAttackCounter.OnChange += OnMeleeAttackCounterChanged;
        HitCounter.OnChange += OnHitCounterChanged;
        ReloadCounter.OnChange += OnReloadCounterChanged;
        DieCounter.OnChange += OnDieCounterChanged;
        VictoryCounter.OnChange += OnVictoryCounterChanged;
        SkillCounter.OnChange += OnSkillCounterChanged;
        UsableUseCounter.OnChange += OnUsableUseCounterChanged;
        DashVisualCounter.OnChange += OnDashVisualCounterChanged;
    }

    public override void OnStartClient()
    {
        base.OnStartClient();

        CaptureHandledCounters();
        ScheduleLateObserverActionRestore();
    }

    public override void OnStopNetwork()
    {
        base.OnStopNetwork();

        // OnChange 이벤트 구독 해제
        MeleeAttackCounter.OnChange -= OnMeleeAttackCounterChanged;
        HitCounter.OnChange -= OnHitCounterChanged;
        ReloadCounter.OnChange -= OnReloadCounterChanged;
        DieCounter.OnChange -= OnDieCounterChanged;
        VictoryCounter.OnChange -= OnVictoryCounterChanged;
        SkillCounter.OnChange -= OnSkillCounterChanged;
        UsableUseCounter.OnChange -= OnUsableUseCounterChanged;
        DashVisualCounter.OnChange -= OnDashVisualCounterChanged;

        CancelActiveUsableOverrideClear();
        CancelActiveSkillOverrideClear();
        CancelUpperBodyActionLayerRestore();
        CancelFullBodyActionLayerRestore();
        CancelUpperBodyActionLayerFade();
        CancelFullBodyActionLayerFade();
        CancelLateObserverRestore();
        CancelActiveDashVisual();
    }

    private void Update()
    {
        if (_animator == null) return;

        UpdateAnimatorParameters();
        MaintainHoldSkillAnimation();
    }

    #endregion

    #region Animator Override

    /// <summary>
    /// 무기별 전용 애니메이션 컨트롤러를 적용합니다.
    /// </summary>
    /// <param name="overrideController">적용할 오버라이드 컨트롤러 (null이면 기본값으로 복구)</param>
    public void SetWeaponAnimator(AnimatorOverrideController overrideController)
    {
        if (_weaponOverrideController == overrideController)
        {
            return;
        }

        _weaponOverrideController = overrideController;

        if (_activeUsableOverrideController != null)
        {
            return;
        }

        ApplyResolvedAnimatorController();
    }

    /// <summary>
    /// 선택된 사용 아이템 전용 애니메이션 컨트롤러를 적용합니다.
    /// </summary>
    public void SetUsableAnimator(AnimatorOverrideController overrideController)
    {
        if (_usableOverrideController == overrideController)
        {
            return;
        }

        _usableOverrideController = overrideController;
        if (_activeUsableOverrideController != null)
        {
            return;
        }

        ApplyResolvedAnimatorController();
    }

    #endregion

    #region Movement Animation

    public Transform VisualRoot => _animator != null ? _animator.transform : transform;

    public void SetMovement(bool isMoving, float directionX, float directionY, float moveSpeedMultiplier = 1f)
    {
        float safeMoveSpeedMultiplier = NormalizeMoveAnimationSpeed(isMoving, moveSpeedMultiplier);

        if (IsOwner)
        {
            _hasLocalMovementState = true;
            _localIsMoving = isMoving;
            _localMoveDirectionX = directionX;
            _localMoveDirectionY = directionY;
            _localMoveSpeedMultiplier = safeMoveSpeedMultiplier;
        }

        if (!IsServerInitialized) return;

        IsMoving.Value = isMoving;
        MoveDirectionX.Value = directionX;
        MoveDirectionY.Value = directionY;
        MoveSpeedMultiplier.Value = safeMoveSpeedMultiplier;
    }

    public void SetExternalVerticalOffset(float offset)
    {
        if (_animator == null || !_hasCachedAnimatorLocalPosition)
        {
            return;
        }

        Vector3 nextLocalPosition = _defaultAnimatorLocalPosition;
        nextLocalPosition.y += offset;
        _animator.transform.localPosition = nextLocalPosition;
    }

    public void SetAntiGravityState(bool isActive)
    {
        if (_animator == null || !isActive || !_hasAntiGravityTriggerParameter)
        {
            return;
        }

        ResetInterruptibleActionAnimationState();
        _animator.SetTrigger(HASH_TRIGGER_ANTI_GRAVITY);
    }

    public void SetStunState(bool isActive)
    {
        if (_animator == null || !isActive || !_hasStunTriggerParameter)
        {
            return;
        }

        ResetInterruptibleActionAnimationState();
        _animator.SetTrigger(HASH_TRIGGER_STUN);
    }

    #endregion

    #region Dash Animation

    /// <summary>
    /// 대시 시작/유지 구간 동안 공격을 잠글 시간을 반환합니다.
    /// DashEnd 구간은 공격 허용을 위해 포함하지 않습니다.
    /// </summary>
    /// <param name="holdDuration">DashEnd가 시작되기 전까지의 실제 대시 시간입니다.</param>
    /// <returns>대시 액션 잠금 시간입니다.</returns>
    public float GetDashActionLockDuration(float holdDuration)
    {
        return Mathf.Max(holdDuration, 0f);
    }

    /// <summary>
    /// DashStart, 유지, DashEnd 전체 시각 구간의 시간을 반환합니다.
    /// 대시 애니메이션이 조준 방향이 아니라 대시 방향을 유지해야 하는 구간에 사용합니다.
    /// </summary>
    /// <param name="holdDuration">DashEnd가 시작되기 전까지의 실제 대시 시간입니다.</param>
    /// <returns>전체 대시 시각 지속 시간입니다.</returns>
    public float GetDashVisualDuration(float holdDuration)
    {
        return GetDashActionLockDuration(holdDuration) + GetDashEndLength();
    }

    /// <summary>
    /// DashEnd 시각 구간의 시간을 반환합니다.
    /// </summary>
    /// <returns>DashEnd 애니메이션 지속 시간입니다.</returns>
    public float GetDashEndVisualDuration()
    {
        return GetDashEndLength();
    }

    /// <summary>
    /// Owner 예측용 대시 시작 애니메이션을 즉시 재생합니다.
    /// </summary>
    public void PlayDashPredicted(uint startTick, Vector3 direction, float holdDuration)
    {
        DashVisualEventData dashEvent = new(0u, startTick, direction, holdDuration, DashVisualEventData.EVENT_START);
        PlayDashVisualEvent(dashEvent, 0f);
    }

    /// <summary>
    /// 서버 권위 대시 시작 이벤트를 기록합니다.
    /// </summary>
    public void PlayDashServer(uint startTick, Vector3 direction, float holdDuration)
    {
        RecordDashVisualEvent(startTick, direction, holdDuration, DashVisualEventData.EVENT_START);
    }

    /// <summary>
    /// Owner 예측용 DashEnd 애니메이션을 즉시 재생합니다.
    /// </summary>
    public void PlayDashEndPredicted(uint startTick, Vector3 direction)
    {
        DashVisualEventData dashEvent = new(0u, startTick, direction, 0f, DashVisualEventData.EVENT_END);
        PlayDashVisualEvent(dashEvent, 0f);
    }

    /// <summary>
    /// 서버 권위 DashEnd 이벤트를 기록합니다.
    /// </summary>
    public void PlayDashEndServer(uint startTick, Vector3 direction)
    {
        RecordDashVisualEvent(startTick, direction, 0f, DashVisualEventData.EVENT_END);
    }

    /// <summary>
    /// 현재 대시 시각 상태를 취소합니다.
    /// </summary>
    /// <param name="playEndAnimation">true이면 DashEnd 애니메이션을 재생합니다.</param>
    public void CancelDashVisual(bool playEndAnimation)
    {
        Vector3 direction = _playerController != null ? _playerController.MoveDirection : transform.forward;
        bool shouldRestoreBaseLayer = !playEndAnimation && IsDashStateActiveOnBaseLayer();
        CancelActiveDashVisual();

        if (playEndAnimation)
        {
            PlayDashEndPredicted(TimeManager != null ? TimeManager.LocalTick : 0u, direction);
            return;
        }

        if (shouldRestoreBaseLayer)
        {
            RestoreBaseLayerAfterDash();
        }
    }

    #endregion

    #region Combat Animation

    /// <summary>
    /// 근접 공격 애니메이션을 재생합니다.
    /// </summary>
    /// <param name="animationLength">기준 애니메이션 길이</param>
    /// <param name="attackDuration">실제 공격 주기</param>
    /// <param name="comboIndex">이번 공격에 사용할 콤보 애니메이션 슬롯 인덱스입니다.</param>
    /// <param name="animationSpeedMultiplier">이번 공격에 추가 적용할 애니메이션 속도 배율입니다.</param>
    /// <param name="bodyMode">이번 공격 애니메이션이 덮어쓸 신체 범위입니다.</param>
    public void PlayMeleeAttack(
        float animationLength,
        float attackDuration,
        int comboIndex = 0,
        float animationSpeedMultiplier = 1f,
        MeleeAttackAnimationBodyMode bodyMode = MeleeAttackAnimationBodyMode.UpperBodyOnly)
    {
        if (!IsServerInitialized)
        {
            TraceMeleeAnimation($"PlayMeleeAttack 무시: 서버 초기화 상태가 아님. AnimationLength={animationLength:F3}, AttackDuration={attackDuration:F3}, ComboIndex={comboIndex}, SpeedMultiplier={animationSpeedMultiplier:F3}");
            return;
        }

        if (ShouldBlockActionAnimation(ACTION_MELEE_ATTACK))
        {
            TraceMeleeAnimation($"PlayMeleeAttack 차단: StatusLock={IsStatusAnimationLockActive()}, AttackOrSkillActive={IsAttackOrSkillAnimationActive()}, AnimationLength={animationLength:F3}, AttackDuration={attackDuration:F3}, ComboIndex={comboIndex}, SpeedMultiplier={animationSpeedMultiplier:F3}");
            return;
        }

        MeleeAttackSpeed.Value = GetAnimationSpeed(animationLength, attackDuration) *
                                  Mathf.Max(animationSpeedMultiplier, MIN_ACTION_ANIMATION_SPEED);
        MeleeAttackComboIndex.Value = NormalizeMeleeComboIndex(comboIndex);
        UseFullBodyMeleeAttackAnimation.Value = bodyMode == MeleeAttackAnimationBodyMode.FullBody;
        SetActiveAction(ACTION_MELEE_ATTACK, attackDuration);
        MeleeAttackCounter.Value++;
        TraceMeleeAnimation($"PlayMeleeAttack 서버 기록: AnimationLength={animationLength:F3}, AttackDuration={attackDuration:F3}, Speed={MeleeAttackSpeed.Value:F3}, ComboIndex={MeleeAttackComboIndex.Value}, SpeedMultiplier={animationSpeedMultiplier:F3}, BodyMode={bodyMode}, Counter={MeleeAttackCounter.Value}, ActiveStartTick={ActiveActionStartTick.Value}, ActiveDuration={ActiveActionDuration.Value:F3}");
    }

    public void PlayHit()
    {
        if (!IsServerInitialized) return;
        if (ShouldBlockActionAnimation(ACTION_HIT)) return;

        SetActiveAction(ACTION_HIT, _hitAnimationDuration);
        HitCounter.Value++;
    }

    public void PlayDie()
    {
        if (!IsServerInitialized) return;
        SetActiveAction(ACTION_DIE, _dieAnimationDuration);
        DieCounter.Value++;
    }

    public void PlayVictory()
    {
        if (!IsServerInitialized) return;
        SetActiveAction(ACTION_VICTORY, _victoryAnimationDuration);
        VictoryCounter.Value++;
    }

    public void PlayReload(float reloadTime)
    {
        if (!IsServerInitialized) return;
        if (ShouldBlockActionAnimation(ACTION_RELOAD)) return;

        ReloadSpeed.Value = _reloadAnimationLength / reloadTime;
        SetActiveAction(ACTION_RELOAD, reloadTime);
        ReloadCounter.Value++;
    }

    /// <summary>
    /// 스킬 애니메이션 재생 (서버)
    /// </summary>
    public void PlaySkill(float animationLength, float animationDuration)
    {
        PlaySkill(animationLength, animationDuration, animationDuration, 1f, SkillAnimationBodyMode.UpperBodyOnly);
    }

    /// <summary>
    /// 스킬 애니메이션을 지정한 신체 적용 범위로 재생합니다.
    /// </summary>
    /// <param name="animationLength">기준 애니메이션 길이입니다.</param>
    /// <param name="animationDuration">목표 재생 시간입니다.</param>
    /// <param name="bodyMode">스킬 애니메이션이 덮어쓸 신체 범위입니다.</param>
    public void PlaySkill(float animationLength, float animationDuration, SkillAnimationBodyMode bodyMode)
    {
        PlaySkill(animationLength, animationDuration, animationDuration, 1f, bodyMode);
    }

    /// <summary>
    /// 스킬 애니메이션을 지정한 액션 유지 시간 동안 재생합니다.
    /// </summary>
    public void PlaySkill(float animationLength, float animationDuration, float activeDuration)
    {
        PlaySkill(animationLength, animationDuration, activeDuration, 1f, SkillAnimationBodyMode.UpperBodyOnly);
    }

    /// <summary>
    /// 스킬 애니메이션을 지정한 속도 배율과 액션 유지 시간으로 재생합니다.
    /// </summary>
    public void PlaySkill(float animationLength, float animationDuration, float activeDuration, float speedMultiplier)
    {
        PlaySkill(animationLength, animationDuration, activeDuration, speedMultiplier, SkillAnimationBodyMode.UpperBodyOnly);
    }

    /// <summary>
    /// 스킬 애니메이션을 지정한 속도 배율, 액션 유지 시간, 신체 적용 범위로 재생합니다.
    /// </summary>
    /// <param name="animationLength">기준 애니메이션 길이입니다.</param>
    /// <param name="animationDuration">목표 재생 시간입니다.</param>
    /// <param name="activeDuration">액션 활성 유지 시간입니다.</param>
    /// <param name="speedMultiplier">추가 재생 속도 배율입니다.</param>
    /// <param name="bodyMode">스킬 애니메이션이 덮어쓸 신체 범위입니다.</param>
    public void PlaySkill(
        float animationLength,
        float animationDuration,
        float activeDuration,
        float speedMultiplier,
        SkillAnimationBodyMode bodyMode)
    {
        if (!IsServerInitialized) return;
        if (ShouldBlockActionAnimation(ACTION_SKILL)) return;

        UseFinalSkillClip.Value = false;
        UseFullBodySkillAnimation.Value = bodyMode == SkillAnimationBodyMode.FullBody;
        SkillSpeed.Value = GetAnimationSpeed(animationLength, animationDuration) * Mathf.Max(speedMultiplier, 0.01f);
        SetActiveAction(ACTION_SKILL, activeDuration);
        SkillCounter.Value++;
    }

    /// <summary>
    /// 스킬의 마지막 타격 애니메이션을 재생합니다.
    /// </summary>
    public void PlaySkillFinal(float animationLength, float animationDuration)
    {
        PlaySkillFinal(animationLength, animationDuration, 1f, SkillAnimationBodyMode.UpperBodyOnly);
    }

    /// <summary>
    /// 스킬의 마지막 타격 애니메이션을 지정한 신체 적용 범위로 재생합니다.
    /// </summary>
    /// <param name="animationLength">기준 애니메이션 길이입니다.</param>
    /// <param name="animationDuration">목표 재생 시간입니다.</param>
    /// <param name="bodyMode">스킬 애니메이션이 덮어쓸 신체 범위입니다.</param>
    public void PlaySkillFinal(float animationLength, float animationDuration, SkillAnimationBodyMode bodyMode)
    {
        PlaySkillFinal(animationLength, animationDuration, 1f, bodyMode);
    }

    /// <summary>
    /// 스킬의 마지막 타격 애니메이션을 지정한 속도 배율로 재생합니다.
    /// </summary>
    public void PlaySkillFinal(float animationLength, float animationDuration, float speedMultiplier)
    {
        PlaySkillFinal(animationLength, animationDuration, speedMultiplier, SkillAnimationBodyMode.UpperBodyOnly);
    }

    /// <summary>
    /// 스킬의 마지막 타격 애니메이션을 지정한 속도 배율과 신체 적용 범위로 재생합니다.
    /// </summary>
    /// <param name="animationLength">기준 애니메이션 길이입니다.</param>
    /// <param name="animationDuration">목표 재생 시간입니다.</param>
    /// <param name="speedMultiplier">추가 재생 속도 배율입니다.</param>
    /// <param name="bodyMode">스킬 애니메이션이 덮어쓸 신체 범위입니다.</param>
    public void PlaySkillFinal(
        float animationLength,
        float animationDuration,
        float speedMultiplier,
        SkillAnimationBodyMode bodyMode)
    {
        if (!IsServerInitialized) return;
        if (ShouldBlockActionAnimation(ACTION_SKILL)) return;

        float safeSpeedMultiplier = Mathf.Max(speedMultiplier, 0.01f);

        UseFinalSkillClip.Value = true;
        UseFullBodySkillAnimation.Value = bodyMode == SkillAnimationBodyMode.FullBody;
        SkillSpeed.Value = GetAnimationSpeed(animationLength, animationDuration) * safeSpeedMultiplier;
        SetActiveAction(ACTION_SKILL, GetScaledAnimationDuration(animationDuration, safeSpeedMultiplier));
        SkillCounter.Value++;
    }

    /// <summary>
    /// 현재 재생 중인 스킬 애니메이션 표현을 즉시 정리합니다.
    /// </summary>
    public void StopSkillAnimation()
    {
        if (_animator == null)
        {
            return;
        }

        _animator.ResetTrigger(HASH_SKILL);
        CancelUpperBodyActionLayerRestore();
        SetUpperBodyActionLayerWeight(_defaultUpperBodyActionLayerWeight);
        CancelFullBodyActionLayerRestore();
        SetFullBodyActionLayerWeight(_defaultFullBodyActionLayerWeight);
        ClearActiveSkillOverrideClip();
    }

    /// <summary>
    /// 사용 아이템 애니메이션을 재생합니다.
    /// </summary>
    public void PlayUsableUse(UsableItemData usableData)
    {
        if (!IsServerInitialized) return;
        if (usableData == null) return;
        if (ShouldBlockActionAnimation(ACTION_USE_ITEM)) return;

        UsableUseItemId.Value = usableData.ItemID;
        UsableUseSpeed.Value = GetAnimationSpeed(usableData.UseAnimationLength, usableData.UseAnimationDuration);
        SetActiveAction(ACTION_USE_ITEM, usableData.UseAnimationDuration);
        UsableUseCounter.Value++;
    }

    /// <summary>
    /// 사용 아이템 애니메이션을 재생합니다.
    /// </summary>
    public void PlayUsableUse(float animationLength, float animationDuration)
    {
        if (!IsServerInitialized) return;
        if (ShouldBlockActionAnimation(ACTION_USE_ITEM)) return;

        UsableUseItemId.Value = string.Empty;
        UsableUseSpeed.Value = GetAnimationSpeed(animationLength, animationDuration);
        SetActiveAction(ACTION_USE_ITEM, animationDuration);
        UsableUseCounter.Value++;
    }

    #endregion

    #region OnChange Callbacks

    private void OnMeleeAttackCounterChanged(int prev, int next, bool asServer)
    {
        TraceMeleeAnimation($"MeleeAttackCounter OnChange: Prev={prev}, Next={next}, AsServer={asServer}, LastHandled={_lastHandledMeleeAttackCounter}, ActiveAction={GetActionName(ActiveAction.Value)}, ActiveDuration={ActiveActionDuration.Value:F3}, StartTick={ActiveActionStartTick.Value}, LocalTick={(TimeManager != null ? TimeManager.LocalTick : 0u)}");

        if (asServer)
        {
            return; // 클라이언트에서만 애니메이션 재생
        }

        if (_animator == null)
        {
            TraceMeleeAnimation("MeleeAttackCounter 무시: Animator 없음");
            return;
        }

        if (!ShouldHandleCounter(next, ref _lastHandledMeleeAttackCounter))
        {
            TraceMeleeAnimation($"MeleeAttackCounter 무시: 이미 처리한 Counter. Next={next}, LastHandled={_lastHandledMeleeAttackCounter}");
            return;
        }

        if (ShouldSuppressActionForDashVisual(ACTION_MELEE_ATTACK))
        {
            TraceMeleeAnimation($"MeleeAttackCounter 무시: 대시 시각 우선. ActiveAction={GetActionName(ActiveAction.Value)}, DashVisualActive={_isDashVisualActive}");
            return;
        }

        if (ShouldSuppressLowerPriorityActionForSkill())
        {
            TraceMeleeAnimation($"MeleeAttackCounter 무시: 스킬 액션이 더 높은 우선순위로 활성화됨. ActiveAction={GetActionName(ActiveAction.Value)}, IsUsingSkill={(_networkedWeapon != null && _networkedWeapon.IsUsingSkill.Value)}");
            return;
        }

        // 서버가 카운터를 올렸다는 것은 게임플레이상 액션이 시작되었다는 권위 신호이므로,
        // 클라이언트 측 status 어긋남(RTT 차이)으로 시각만 누락되지 않도록 차단을 적용하지 않음.

        float playbackDuration = GetMeleeAttackPlaybackDuration();
        float playbackSpeed = GetMeleeAttackPlaybackSpeed(playbackDuration);
        bool usedDurationFallback = ActiveActionDuration.Value <= 0f;
        bool usedSpeedFallback = MeleeAttackSpeed.Value <= 0f;
        int comboIndex = NormalizeMeleeComboIndex(MeleeAttackComboIndex.Value);
        float visualDuration = GetMeleeAttackVisualDuration(comboIndex, playbackSpeed, playbackDuration);
        bool useFullBodyLayer = ShouldUseFullBodyMeleeAttackLayer();

        _animator.SetFloat(HASH_MELEE_ATTACK_SPEED, ClampActionAnimationSpeed(playbackSpeed));
        TraceMeleeAnimation($"MeleeAttackCounter 처리: Speed={playbackSpeed:F3}, RawSpeed={MeleeAttackSpeed.Value:F3}, ComboIndex={comboIndex}, PlaybackDuration={playbackDuration:F3}, VisualDuration={visualDuration:F3}, RawDuration={ActiveActionDuration.Value:F3}, DurationFallback={usedDurationFallback}, SpeedFallback={usedSpeedFallback}, BodyMode={(useFullBodyLayer ? "FullBody" : "UpperBodyOnly")}, UpperLayerValid={IsUpperBodyActionLayerValid()}, FullLayerValid={IsFullBodyActionLayerValid()}");
        if (useFullBodyLayer)
        {
            EnableFullBodyActionLayerForDuration(visualDuration);
            if (TryPlayFullBodyMeleeAttackByAnimatorParameters(comboIndex))
            {
                TraceMeleeAnimation($"MeleeAttack FullBody Parameter Set: ComboIndex={comboIndex}, State={GetMeleeAttackStateName(comboIndex)}");
                return;
            }

            CancelFullBodyActionLayerRestore();
            SetFullBodyActionLayerWeight(_defaultFullBodyActionLayerWeight);
            TraceMeleeAnimation("MeleeAttack FullBody 실패: FullBodyActionLayer 근접공격 파라미터 전이를 사용할 수 없어 UpperBody로 fallback");
        }

        EnableUpperBodyActionLayerForDuration(visualDuration, MELEE_ACTION_LAYER_RESTORE_PADDING);
        if (TryPlayMeleeAttackByAnimatorParameters(comboIndex))
        {
            TraceMeleeAnimation($"MeleeAttack Parameter Set: ComboIndex={comboIndex}, State={GetMeleeAttackStateName(comboIndex)}");
            return;
        }

        if (TryCrossFadeMeleeAttack(comboIndex))
        {
            TraceMeleeAnimation($"MeleeAttack CrossFade: State={GetMeleeAttackStateName(comboIndex)}");
            return;
        }

        SetUseFullBodyMeleeAttackParameter(false);
        _animator.SetTrigger(HASH_MELEE_ATTACK);
        TraceMeleeAnimation("MeleeAttack Trigger Set: 콤보 상태를 찾지 못해 기존 Trigger fallback 사용");
    }

    private void OnHitCounterChanged(int prev, int next, bool asServer)
    {
        if (asServer) return;
        if (_animator == null) return;
        if (!ShouldHandleCounter(next, ref _lastHandledHitCounter)) return;
        if (ShouldBlockActionAnimation(ACTION_HIT)) return;

        EnableUpperBodyActionLayerForDuration(GetRemainingActiveActionDuration(ACTION_HIT));
        _animator.SetTrigger(HASH_HIT);
    }

    private void OnReloadCounterChanged(int prev, int next, bool asServer)
    {
        if (asServer) return;
        if (_animator == null) return;
        if (!ShouldHandleCounter(next, ref _lastHandledReloadCounter)) return;
        if (ShouldSuppressActionForDashVisual(ACTION_RELOAD)) return;
        if (ShouldSuppressLowerPriorityActionForSkill()) return;

        _animator.SetFloat(HASH_RELOAD_SPEED, ClampActionAnimationSpeed(ReloadSpeed.Value));
        EnableUpperBodyActionLayerForDuration(GetRemainingActiveActionDuration(ACTION_RELOAD));
        _animator.SetTrigger(HASH_RELOAD);
    }

    private void OnDieCounterChanged(int prev, int next, bool asServer)
    {
        if (asServer) return;
        if (_animator == null) return;
        if (!ShouldHandleCounter(next, ref _lastHandledDieCounter)) return;
        CancelUpperBodyActionLayerRestore();
        CancelFullBodyActionLayerRestore();
        SetUpperBodyLayerWeight(0f);
        SetUpperBodyActionLayerWeight(0f);
        SetFullBodyActionLayerWeight(0f);
        _animator.SetTrigger(HASH_DIE);
    }

    private void OnVictoryCounterChanged(int prev, int next, bool asServer)
    {
        if (asServer) return;
        if (_animator == null) return;
        if (!ShouldHandleCounter(next, ref _lastHandledVictoryCounter)) return;
        CancelUpperBodyActionLayerRestore();
        CancelFullBodyActionLayerRestore();
        SetUpperBodyLayerWeight(0f);
        SetUpperBodyActionLayerWeight(0f);
        SetFullBodyActionLayerWeight(0f);
        _animator.SetTrigger(HASH_VICTORY);
    }

    private void OnSkillCounterChanged(int prev, int next, bool asServer)
    {
        if (asServer) return;
        if (_animator == null) return;
        if (!ShouldHandleCounter(next, ref _lastHandledSkillCounter)) return;
        if (ShouldSuppressActionForDashVisual(ACTION_SKILL)) return;

        ResetInterruptibleActionAnimationVisualState(clearSkillOverride: true);

        if (UseFinalSkillClip.Value)
        {
            AnimationClip finalClip = ResolveFinalSkillAnimationClip();
            if (finalClip != null)
            {
                SetTemporarySkillOverrideClip(finalClip, ActiveActionDuration.Value);
            }
        }

        _animator.SetFloat(HASH_SKILL_SPEED, ClampActionAnimationSpeed(SkillSpeed.Value));
        if (ShouldUseFullBodySkillLayer())
        {
            EnableFullBodyActionLayerForDuration(GetCurrentActionPlaybackDuration());
        }
        else
        {
            EnableUpperBodyActionLayerForDuration(GetCurrentActionPlaybackDuration());
        }
        PlaySkillActionFromStart();
    }

    private void OnUsableUseCounterChanged(int prev, int next, bool asServer)
    {
        if (asServer) return;
        if (_animator == null) return;
        if (!ShouldHandleCounter(next, ref _lastHandledUsableUseCounter)) return;
        if (ShouldSuppressActionForDashVisual(ACTION_USE_ITEM)) return;
        if (ShouldSuppressLowerPriorityActionForSkill()) return;

        UsableItemData usableData = ResolveUsableUseItemData();
        SetActiveUsableAnimator(usableData != null ? usableData.OverrideController : null);
        float useDuration = usableData != null ? usableData.UseAnimationDuration : 0f;
        ScheduleActiveUsableAnimatorClear(useDuration);

        _aimController?.OnUsableUseAnimationStarted(useDuration);
        _animator.ResetTrigger(HASH_HIT);
        _animator.SetFloat(HASH_USE_ITEM_SPEED, ClampActionAnimationSpeed(UsableUseSpeed.Value));
        EnableUpperBodyActionLayerForDuration(useDuration > 0f ? useDuration : GetRemainingActiveActionDuration(ACTION_USE_ITEM));
        _animator.SetTrigger(HASH_USE_ITEM);
    }

    private void OnDashVisualCounterChanged(int prev, int next, bool asServer)
    {
        if (asServer) return;
        if (_animator == null) return;
        if (!ShouldHandleCounter(next, ref _lastHandledDashCounter)) return;

        DashVisualEventData dashEvent = CreateDashVisualEventFromSyncState(next);
        if (!dashEvent.IsValid) return;

        if (IsOwner && ShouldSuppressServerDashEcho(dashEvent))
        {
            return;
        }

        float elapsed = GetElapsedFromStartTick(dashEvent.StartTick);
        PlayDashVisualEvent(dashEvent, elapsed);
    }

    #endregion

    #region Animation Events

    /// <summary>
    /// 애니메이션 이벤트에서 호출 (근접 공격 타격 시점)
    /// </summary>
    public void OnMeleeHit()
    {
        // 로컬 플레이어(Owner)만 처리하여 서버로 요청
        if (!IsOwner)
        {
            TraceMeleeAnimation("OnMeleeHit 이벤트 무시: Owner 클라이언트가 아님");
            return;
        }

        if (_networkedWeapon != null)
        {
            TraceMeleeAnimation("OnMeleeHit 이벤트 전달: NetworkedWeapon.OnAnimationEvent_MeleeHit 호출");
            _networkedWeapon.OnAnimationEvent_MeleeHit();
        }
        else
        {
            TraceMeleeAnimation("OnMeleeHit 이벤트 실패: NetworkedWeapon 없음");
        }
    }

    /// <summary>
    /// 사용 아이템 애니메이션 커밋 이벤트입니다.
    /// </summary>
    public void OnUsableUseCommit()
    {
        if (!IsOwner) return;

        _aimController?.TryConsumePendingUsableAnimationCommit();
    }

    /// <summary>
    /// 애니메이션 이벤트에서 호출 (스킬 전진 시작 시점)
    /// </summary>
    public void OnMeleeSkillMoveStart()
    {
        if (!IsOwner) return;

        if (_networkedWeapon != null)
        {
            _networkedWeapon.OnAnimationEvent_SkillMoveStart();
        }
    }

    /// <summary>
    /// 애니메이션 이벤트에서 호출 (스킬 히트 시점)
    /// </summary>
    public void OnMeleeSkillHit()
    {
        if (!IsOwner) return;

        if (_networkedWeapon != null)
        {
            _networkedWeapon.OnAnimationEvent_SkillHit();
        }
    }

    /// <summary>
    /// 애니메이션 이벤트에서 호출 (스킬 종료 시점)
    /// </summary>
    public void OnMeleeSkillEnd()
    {
        if (!IsOwner) return;

        if (_networkedWeapon != null)
        {
            _networkedWeapon.OnAnimationEvent_SkillEnd();
        }
    }

    /// <summary>
    /// 사용 아이템 애니메이션 종료 이벤트입니다.
    /// </summary>
    public void OnUsableUseEnd()
    {
        ClearActiveUsableAnimator();
        _aimController?.OnAnimationEvent_UsableUseEnd();
    }

    #endregion

    #region Dash Helpers

    private void PlayDashVisualEvent(DashVisualEventData dashEvent, float elapsed)
    {
        if (_animator == null || dashEvent.EventType == DashVisualEventData.EVENT_NONE)
        {
            return;
        }

        Vector3 direction = NormalizeDashDirection(dashEvent.Direction);

        CancelActiveDashVisual();
        InterruptActionVisualsForDash();
        _activeDashStartTick = dashEvent.StartTick;

        if (dashEvent.EventType == DashVisualEventData.EVENT_END)
        {
            _activeDashCoroutine = StartCoroutine(PlayDashEndRoutine(elapsed));
            return;
        }

        _activeDashCoroutine = StartCoroutine(PlayDashStartRoutine(dashEvent, direction, Mathf.Max(elapsed, 0f)));
    }

    private void RecordDashVisualEvent(uint startTick, Vector3 direction, float holdDuration, byte eventType)
    {
        if (!IsServerInitialized)
        {
            return;
        }

        Vector3 normalizedDirection = NormalizeDashDirection(direction);

        DashVisualStartTick.Value = startTick;
        DashVisualDirectionX.Value = normalizedDirection.x;
        DashVisualDirectionZ.Value = normalizedDirection.z;
        DashVisualHoldDuration.Value = Mathf.Max(holdDuration, 0f);
        DashVisualEventType.Value = eventType;

        // 스킬/공격 애니메이션과 동일하게 모든 상태를 먼저 기록하고 마지막 Counter 변경으로 이벤트를 확정한다.
        DashVisualCounter.Value++;
    }

    private DashVisualEventData CreateDashVisualEventFromSyncState(int counter)
    {
        if (counter <= 0)
        {
            return default;
        }

        Vector3 direction = new(DashVisualDirectionX.Value, 0f, DashVisualDirectionZ.Value);
        return new DashVisualEventData(
            (uint)counter,
            DashVisualStartTick.Value,
            direction,
            DashVisualHoldDuration.Value,
            DashVisualEventType.Value);
    }

    private void InterruptActionVisualsForDash()
    {
        // 대시는 Base Layer 전신 애니메이션이므로, 진행 중인 상체 액션 레이어를 끄지 않으면
        // 공격/사용/스킬 상체 포즈가 DashStart/DashEnd를 덮어 대시가 재생되지 않는 것처럼 보인다.
        _animator.ResetTrigger(HASH_MELEE_ATTACK);
        _animator.ResetTrigger(HASH_HIT);
        _animator.ResetTrigger(HASH_RELOAD);
        _animator.ResetTrigger(HASH_SKILL);
        _animator.ResetTrigger(HASH_USE_ITEM);

        CancelUpperBodyActionLayerRestore();
        SetUpperBodyActionLayerWeight(_defaultUpperBodyActionLayerWeight);
        CancelFullBodyActionLayerRestore();
        SetFullBodyActionLayerWeight(_defaultFullBodyActionLayerWeight);
    }

    private System.Collections.IEnumerator PlayDashStartRoutine(
        DashVisualEventData dashEvent,
        Vector3 direction,
        float elapsed)
    {
        _isDashVisualActive = true;
        _isDashEndVisualActive = false;
        SpawnDashEffect(direction);

        float dashStartLength = GetDashStartLength();
        float preEndDuration = Mathf.Max(dashEvent.HoldDuration, 0.01f);
        float dashEndLength = GetDashEndLength();
        float dashStartPlayDuration = Mathf.Min(dashStartLength, preEndDuration);

        if (elapsed >= preEndDuration + dashEndLength)
        {
            _activeDashCoroutine = null;
            _isDashVisualActive = false;
            _isDashEndVisualActive = false;
            yield break;
        }

        bool enteredDashStartByTransition = false;
        if (elapsed <= 0.01f)
        {
            PlayDashStartTransition();
            enteredDashStartByTransition = true;
            yield return new WaitForSeconds(dashStartPlayDuration);
            elapsed = dashStartPlayDuration;
        }
        else if (elapsed < dashStartPlayDuration)
        {
            float normalizedTime = Mathf.Clamp01(elapsed / Mathf.Max(dashStartLength, 0.01f));
            TryPlayStateOnLayerWithoutImmediateUpdate(0, normalizedTime, STATE_DASH_START);
            yield return new WaitForSeconds(dashStartPlayDuration - elapsed);
            elapsed = dashStartPlayDuration;
        }

        if (elapsed < preEndDuration)
        {
            if (!enteredDashStartByTransition)
            {
                TryPlayStateOnLayerWithoutImmediateUpdate(0, DASH_HOLD_NORMALIZED_TIME, STATE_DASH_START);
            }

            yield return new WaitForSeconds(preEndDuration - elapsed);
            elapsed = preEndDuration;
        }

        float endElapsed = Mathf.Max(0f, elapsed - preEndDuration);
        yield return PlayDashEndRoutine(endElapsed);
    }

    private System.Collections.IEnumerator PlayDashEndRoutine(float elapsed)
    {
        _isDashVisualActive = false;
        _isDashEndVisualActive = true;

        float dashEndLength = GetDashEndLength();
        if (elapsed >= dashEndLength)
        {
            FinishDashEndVisual();
            yield break;
        }

        if (elapsed <= 0.01f)
        {
            PlayDashEndTransition();
        }
        else
        {
            float normalizedTime = Mathf.Clamp01(elapsed / Mathf.Max(dashEndLength, 0.01f));
            TryPlayStateOnLayerWithoutImmediateUpdate(0, normalizedTime, STATE_DASH_END);
        }

        yield return new WaitForSeconds(dashEndLength - elapsed);
        FinishDashEndVisual();
    }

    private void FinishDashEndVisual()
    {
        _activeDashCoroutine = null;
        _isDashVisualActive = false;
        _isDashEndVisualActive = false;
    }

    private void RestoreBaseLayerAfterDash()
    {
        if (ActiveAction.Value == ACTION_DIE || ActiveAction.Value == ACTION_VICTORY)
        {
            return;
        }

        if (!TryPlayStateOnLayerWithoutImmediateUpdate(0, 0f, STATE_LOCOMOTION_BLEND_TREE))
        {
            TryPlayStateOnLayerWithoutImmediateUpdate(0, 0f, "Idle");
        }
    }

    private void CancelActiveDashVisual()
    {
        if (_activeDashCoroutine != null)
        {
            StopCoroutine(_activeDashCoroutine);
            _activeDashCoroutine = null;
        }

        _isDashVisualActive = false;
        _isDashEndVisualActive = false;
    }

    private void SpawnDashEffect(Vector3 direction)
    {
        if (_dashEffectPrefab == null)
        {
            return;
        }

        Transform anchor = GetDashEffectAnchor();
        Quaternion rotation = GetDashEffectRotation(direction, anchor);
        GameObject dashEffect = Instantiate(_dashEffectPrefab, anchor.position, rotation, anchor);
        FOVRevealAgent.Ensure(dashEffect, FOVRevealMode.WholeObjectVisibility);
        float lifetime = Mathf.Max(_dashEffectLifetime, 0.05f);
        Destroy(dashEffect, lifetime);
        StartCoroutine(FollowDashEffectPosition(dashEffect, anchor, rotation, lifetime));
    }

    private static System.Collections.IEnumerator FollowDashEffectPosition(
        GameObject dashEffect,
        Transform anchor,
        Quaternion fixedRotation,
        float lifetime)
    {
        float endTime = Time.time + lifetime;

        while (dashEffect != null && Time.time < endTime)
        {
            if (anchor != null)
            {
                dashEffect.transform.SetPositionAndRotation(anchor.position, fixedRotation);
            }
            else
            {
                dashEffect.transform.rotation = fixedRotation;
            }

            yield return null;
        }

        if (dashEffect != null)
        {
            Destroy(dashEffect);
        }
    }

    private Transform GetDashEffectAnchor()
    {
        return PlayerVisualAnchorUtility.Resolve(transform, _dashEffectAnchor);
    }

    private static Quaternion GetDashEffectRotation(Vector3 direction, Transform fallbackAnchor)
    {
        Vector3 flatDirection = direction;
        flatDirection.y = 0f;
        if (flatDirection.sqrMagnitude > 0.01f)
        {
            return Quaternion.LookRotation(flatDirection.normalized);
        }

        return fallbackAnchor != null ? fallbackAnchor.rotation : Quaternion.identity;
    }

    private void PlayDashStartTransition()
    {
        if (_animator == null)
        {
            return;
        }

        if (!_hasDashStartTriggerParameter)
        {
            TryPlayStateOnLayerWithoutImmediateUpdate(0, 0f, STATE_DASH_START);
            return;
        }

        if (_hasDashEndTriggerParameter)
        {
            _animator.ResetTrigger(HASH_DASH_END);
        }

        _animator.SetTrigger(HASH_DASH_START);
    }

    private void PlayDashEndTransition()
    {
        if (_animator == null)
        {
            return;
        }

        if (!_hasDashEndTriggerParameter)
        {
            TryPlayStateOnLayerWithoutImmediateUpdate(0, 0f, STATE_DASH_END);
            return;
        }

        if (_hasDashStartTriggerParameter)
        {
            _animator.ResetTrigger(HASH_DASH_START);
        }

        _animator.SetTrigger(HASH_DASH_END);
    }

    private bool IsDashStateActiveOnBaseLayer()
    {
        return _isDashVisualActive ||
               _isDashEndVisualActive ||
               IsStateActiveOrTransitioning(0, STATE_DASH_START, STATE_DASH_END);
    }

    private bool ShouldSuppressServerDashEcho(DashVisualEventData dashEvent)
    {
        if (!IsOwner)
        {
            return false;
        }

        if (dashEvent.EventType == DashVisualEventData.EVENT_START)
        {
            return _isDashVisualActive || _isDashEndVisualActive;
        }

        return dashEvent.EventType == DashVisualEventData.EVENT_END && _isDashEndVisualActive;
    }

    private void RestoreDashVisualForLateObserver()
    {
        DashVisualEventData dashEvent = CreateDashVisualEventFromSyncState(DashVisualCounter.Value);
        if (_animator == null || !dashEvent.IsValid)
        {
            return;
        }

        float elapsed = GetElapsedFromStartTick(dashEvent.StartTick);
        float totalDuration = dashEvent.EventType == DashVisualEventData.EVENT_START
            ? Mathf.Max(dashEvent.HoldDuration, 0.01f) + GetDashEndLength()
            : GetDashEndLength();

        if (elapsed >= totalDuration)
        {
            return;
        }

        PlayDashVisualEvent(dashEvent, elapsed);
    }

    private float GetDashStartLength()
    {
        return _dashStartClip != null ? Mathf.Max(_dashStartClip.length, 0.01f) : FALLBACK_DASH_START_LENGTH;
    }

    private float GetDashEndLength()
    {
        return _dashEndClip != null ? Mathf.Max(_dashEndClip.length, 0.01f) : FALLBACK_DASH_END_LENGTH;
    }

    private static Vector3 NormalizeDashDirection(Vector3 direction)
    {
        direction.y = 0f;
        return direction.sqrMagnitude > 0.01f ? direction.normalized : Vector3.forward;
    }

    #endregion

    #region Helper Methods

    private float GetAnimationSpeed(float animationLength, float targetDuration)
    {
        float safeAnimationLength = Mathf.Max(animationLength, 0.01f);
        float safeTargetDuration = Mathf.Max(targetDuration, 0.01f);

        return safeAnimationLength / safeTargetDuration;
    }

    private float NormalizeMoveAnimationSpeed(bool isMoving, float moveSpeedMultiplier)
    {
        if (!isMoving)
        {
            return 1f;
        }

        float minSpeed = Mathf.Max(_minMoveAnimationSpeed, 0.01f);
        float maxSpeed = Mathf.Max(_maxMoveAnimationSpeed, minSpeed);
        return Mathf.Clamp(moveSpeedMultiplier, minSpeed, maxSpeed);
    }

    private float ClampActionAnimationSpeed(float speed)
    {
        float maxSpeed = Mathf.Max(_maxActionAnimationSpeed, MIN_ACTION_ANIMATION_SPEED);
        return Mathf.Clamp(speed, MIN_ACTION_ANIMATION_SPEED, maxSpeed);
    }

    private int NormalizeMeleeComboIndex(int comboIndex)
    {
        return Mathf.Clamp(comboIndex, 0, MELEE_COMBO_SLOT_COUNT - 1);
    }

    private string GetMeleeAttackStateName(int comboIndex)
    {
        return NormalizeMeleeComboIndex(comboIndex) switch
        {
            1 => STATE_MELEE_ATTACK_02,
            2 => STATE_MELEE_ATTACK_03,
            3 => STATE_MELEE_ATTACK_04,
            _ => STATE_PUNCH
        };
    }

    private float GetScaledAnimationDuration(float targetDuration, float speedMultiplier)
    {
        return Mathf.Max(targetDuration / Mathf.Max(speedMultiplier, 0.01f), 0.01f);
    }

    private void SetActiveAction(byte action, float duration)
    {
        if (!IsServerInitialized)
        {
            return;
        }

        ActiveAction.Value = action;
        ActiveActionStartTick.Value = TimeManager != null ? TimeManager.Tick : 0u;
        ActiveActionDuration.Value = Mathf.Max(duration, 0.01f);
    }

    /// <summary>
    /// 무기 변경 시 새 무기 데이터를 기반으로 모든 애니메이션 speed를 미리 계산하여 적용합니다.
    /// 이전 무기 speed 값이 새 무기 첫 공격에 적용되는 버그를 방지합니다.
    /// NetworkedWeapon이 SetWeaponAnimator와 함께 호출.
    /// </summary>
    /// <param name="weaponData">새 장착 무기 데이터 (null이면 해제 - 1.0으로 reset)</param>
    /// <param name="effectiveAttackDelay">카드 시스템 등이 반영된 실제 공격 주기 (Melee 전용)</param>
    public void ApplyWeaponAnimationSpeeds(WeaponData weaponData, float effectiveAttackDelay)
    {
        if (!IsServerInitialized)
        {
            return;
        }

        // 기본값 1.0
        float meleeSpeed = 1f;
        float skillSpeed = 1f;
        float reloadSpeed = 1f;

        switch (weaponData)
        {
            case MeleeWeaponData meleeData:
                float attackDuration = effectiveAttackDelay > 0f ? effectiveAttackDelay : meleeData.AttackDelay;
                meleeSpeed = GetAnimationSpeed(meleeData.GetComboAttackAnimationLength(0), attackDuration) *
                             meleeData.GetComboAttackAnimationSpeedMultiplier(0);
                if (meleeData.SkillData != null)
                {
                    skillSpeed = GetAnimationSpeed(meleeData.SkillData.AnimationLength, meleeData.SkillData.AnimationDuration);
                }
                break;
            case GunData:
                // 총기는 PlayReload 시점에 ReloadTime이 정해지므로 일단 1.0 유지.
                break;
        }

        MeleeAttackSpeed.Value = meleeSpeed;
        MeleeAttackComboIndex.Value = 0;
        SkillSpeed.Value = skillSpeed;
        ReloadSpeed.Value = reloadSpeed;
        // UsableUseSpeed는 무기와 무관 (UsableItemData 기반)이므로 reset 안 함.
    }

    /// <summary>
    /// Animator의 GameObject가 자기 자신과 다르면(자식이면) PlayerAnimationEventRelay를 동적 부착해
    /// AnimationEvent를 root의 메서드로 forward 시킵니다.
    /// </summary>
    private void EnsureAnimationEventRelay()
    {
        if (_animator == null || _animator.gameObject == gameObject)
        {
            return;
        }

        var relay = _animator.gameObject.GetComponent<PlayerAnimationEventRelay>();
        if (relay == null)
        {
            relay = _animator.gameObject.AddComponent<PlayerAnimationEventRelay>();
        }
        relay.Initialize(this);
    }

    private void CaptureHandledCounters()
    {
        _lastHandledMeleeAttackCounter = MeleeAttackCounter.Value;
        _lastHandledHitCounter = HitCounter.Value;
        _lastHandledReloadCounter = ReloadCounter.Value;
        _lastHandledDieCounter = DieCounter.Value;
        _lastHandledVictoryCounter = VictoryCounter.Value;
        _lastHandledSkillCounter = SkillCounter.Value;
        _lastHandledUsableUseCounter = UsableUseCounter.Value;
        _lastHandledDashCounter = DashVisualCounter.Value;
    }

    private bool ShouldHandleCounter(int next, ref int lastHandledCounter)
    {
        if (next <= lastHandledCounter)
        {
            return false;
        }

        lastHandledCounter = next;
        return true;
    }

    private bool ShouldBlockActionAnimation(byte action)
    {
        if (action == ACTION_DIE || action == ACTION_VICTORY)
        {
            return false;
        }

        if (IsStatusAnimationLockActive())
        {
            return true;
        }

        if (action != ACTION_SKILL && IsSkillAnimationActive())
        {
            return true;
        }

        if (action == ACTION_HIT && IsDashHitAnimationSuppressed())
        {
            return true;
        }

        if (action == ACTION_HIT && IsAttackOrSkillAnimationActive())
        {
            return true;
        }

        return false;
    }

    private bool IsStatusAnimationLockActive()
    {
        if (_playerController != null &&
            _playerController.IsHardCrowdControlActive)
        {
            return true;
        }

        return _statusEffectController != null && _statusEffectController.BlocksWeaponActions();
    }

    private bool IsSkillAnimationActive()
    {
        if (_networkedWeapon != null && _networkedWeapon.IsUsingSkill.Value)
        {
            return true;
        }

        return _playerController != null &&
               (_playerController.IsSkillMoving || _playerController.IsControlledSkillMoving);
    }

    private bool IsAttackOrSkillAnimationActive()
    {
        if (_networkedWeapon != null &&
            (_networkedWeapon.IsAttacking.Value || _networkedWeapon.IsUsingSkill.Value))
        {
            return true;
        }

        return _playerController != null && _playerController.IsSkillMoving;
    }

    private bool IsDashHitAnimationSuppressed()
    {
        if (_isDashVisualActive || _isDashEndVisualActive)
        {
            return true;
        }

        if (IsStateActiveOrTransitioning(0, STATE_DASH_START, STATE_DASH_END))
        {
            return true;
        }

        return _playerController != null && _playerController.IsDashVisualLocked;
    }

    private bool ShouldSuppressLowerPriorityActionForSkill()
    {
        return ActiveAction.Value == ACTION_SKILL || IsSkillAnimationActive();
    }

    private bool ShouldSuppressActionForDashVisual(byte action)
    {
        if (action == ACTION_DIE || action == ACTION_VICTORY)
        {
            return false;
        }

        return _isDashVisualActive ||
               (_playerController != null && _playerController.IsDashActionLocked);
    }

    private bool ShouldUseFullBodySkillLayer()
    {
        return UseFullBodySkillAnimation.Value && IsFullBodyActionLayerValid();
    }

    private bool ShouldUseFullBodyMeleeAttackLayer()
    {
        return UseFullBodyMeleeAttackAnimation.Value && IsFullBodyActionLayerValid();
    }

    private void ResetInterruptibleActionAnimationVisualState(bool clearSkillOverride)
    {
        _animator.ResetTrigger(HASH_MELEE_ATTACK);
        _animator.ResetTrigger(HASH_HIT);
        _animator.ResetTrigger(HASH_RELOAD);
        _animator.ResetTrigger(HASH_SKILL);
        _animator.ResetTrigger(HASH_USE_ITEM);
        SetUseFullBodyMeleeAttackParameter(false);
        if (_hasMeleeAttackComboIndexParameter)
        {
            _animator.SetInteger(HASH_MELEE_ATTACK_COMBO_INDEX, 0);
        }

        if (_hasDashStartTriggerParameter)
        {
            _animator.ResetTrigger(HASH_DASH_START);
        }

        if (_hasDashEndTriggerParameter)
        {
            _animator.ResetTrigger(HASH_DASH_END);
        }

        CancelUpperBodyActionLayerRestore();
        SetUpperBodyActionLayerWeight(_defaultUpperBodyActionLayerWeight);
        CancelFullBodyActionLayerRestore();
        SetFullBodyActionLayerWeight(_defaultFullBodyActionLayerWeight);
        CancelActiveDashVisual();
        ClearActiveUsableAnimator();
        if (clearSkillOverride)
        {
            ClearActiveSkillOverrideClip();
        }

        _aimController?.OnAnimationEvent_UsableUseEnd();
    }

    private void ResetInterruptibleActionAnimationState()
    {
        ResetInterruptibleActionAnimationVisualState(clearSkillOverride: true);

        if (IsServerInitialized && ActiveAction.Value != ACTION_DIE && ActiveAction.Value != ACTION_VICTORY)
        {
            ActiveAction.Value = ACTION_NONE;
            ActiveActionStartTick.Value = 0u;
            ActiveActionDuration.Value = 0f;
        }
    }

    private void RestoreActiveActionForLateObserver()
    {
        if (_animator == null || !IsClientInitialized)
        {
            return;
        }

        byte action = ActiveAction.Value;
        if (action == ACTION_NONE)
        {
            return;
        }

        if (ShouldBlockActionAnimation(action))
        {
            return;
        }

        float duration = Mathf.Max(ActiveActionDuration.Value, 0.01f);
        float elapsed = GetElapsedFromStartTick(ActiveActionStartTick.Value);
        bool isTerminalAction = action == ACTION_DIE || action == ACTION_VICTORY;
        if (!isTerminalAction && elapsed >= duration)
        {
            return;
        }

        float normalizedTime = Mathf.Clamp01(elapsed / duration);

        switch (action)
        {
            case ACTION_MELEE_ATTACK:
                RestoreMeleeAttack(elapsed);
                break;
            case ACTION_HIT:
                RestoreBaseLayerState(normalizedTime, STATE_HIT);
                break;
            case ACTION_RELOAD:
                RestoreReload(normalizedTime);
                break;
            case ACTION_DIE:
                RestoreTerminalState(normalizedTime, STATE_DIE);
                break;
            case ACTION_VICTORY:
                RestoreTerminalState(normalizedTime, STATE_VICTORY);
                break;
            case ACTION_SKILL:
                RestoreSkill(normalizedTime);
                break;
            case ACTION_USE_ITEM:
                RestoreUsableUse(normalizedTime, duration, elapsed);
                break;
        }
    }

    private void ScheduleLateObserverActionRestore()
    {
        CancelLateObserverRestore();
        _lateObserverRestoreCoroutine = StartCoroutine(RestoreActiveActionAfterSyncTypes());
    }

    private void CancelLateObserverRestore()
    {
        if (_lateObserverRestoreCoroutine == null)
        {
            return;
        }

        StopCoroutine(_lateObserverRestoreCoroutine);
        _lateObserverRestoreCoroutine = null;
    }

    private System.Collections.IEnumerator RestoreActiveActionAfterSyncTypes()
    {
        yield return null;

        _lateObserverRestoreCoroutine = null;
        RestoreActiveActionForLateObserver();
        RestoreDashVisualForLateObserver();
    }

    private float GetElapsedFromStartTick(uint startTick)
    {
        if (TimeManager == null || startTick == 0u)
        {
            return 0f;
        }

        uint localStartTick = TimeManager.TickToLocalTick(startTick);
        uint currentLocalTick = TimeManager.LocalTick;
        if (currentLocalTick <= localStartTick)
        {
            return 0f;
        }

        return (currentLocalTick - localStartTick) * (float)TimeManager.TickDelta;
    }

    private void RestoreMeleeAttack(float elapsed)
    {
        float playbackDuration = GetMeleeAttackPlaybackDuration();
        float playbackSpeed = GetMeleeAttackPlaybackSpeed(playbackDuration);
        int comboIndex = NormalizeMeleeComboIndex(MeleeAttackComboIndex.Value);
        string stateName = GetMeleeAttackStateName(comboIndex);
        float visualDuration = GetMeleeAttackVisualDuration(comboIndex, playbackSpeed, playbackDuration);
        if (elapsed >= visualDuration)
        {
            return;
        }

        float normalizedTime = Mathf.Clamp01(elapsed / Mathf.Max(visualDuration, 0.01f));
        float remainingVisualDuration = Mathf.Max(0.05f, visualDuration - elapsed);

        _animator.SetFloat(HASH_MELEE_ATTACK_SPEED, ClampActionAnimationSpeed(playbackSpeed));
        if (ShouldUseFullBodyMeleeAttackLayer())
        {
            EnableFullBodyActionLayerForDuration(remainingVisualDuration);
            if (TryPlayFullBodyMeleeAttackState(comboIndex, normalizedTime))
            {
                return;
            }

            CancelFullBodyActionLayerRestore();
            SetFullBodyActionLayerWeight(_defaultFullBodyActionLayerWeight);
        }

        EnableUpperBodyActionLayerForDuration(remainingVisualDuration, MELEE_ACTION_LAYER_RESTORE_PADDING);

        if (!TryPlayStateOnLayer(_upperBodyActionLayerIndex, normalizedTime, stateName) &&
            (comboIndex == 0 || !TryPlayStateOnLayer(_upperBodyActionLayerIndex, normalizedTime, STATE_PUNCH)))
        {
            if (!TryPlayStateOnLayer(_upperBodyLayerIndex, normalizedTime, stateName) && comboIndex != 0)
            {
                TryPlayStateOnLayer(_upperBodyLayerIndex, normalizedTime, STATE_PUNCH);
            }
        }
    }

    private void RestoreReload(float normalizedTime)
    {
        _animator.SetFloat(HASH_RELOAD_SPEED, ClampActionAnimationSpeed(ReloadSpeed.Value));
        EnableUpperBodyActionLayerForDuration(GetRemainingActiveActionDuration(ACTION_RELOAD));

        if (!TryPlayStateOnLayer(_upperBodyActionLayerIndex, normalizedTime, STATE_RELOAD))
        {
            TryPlayStateOnLayer(_upperBodyLayerIndex, normalizedTime, STATE_RELOAD);
        }
    }

    private void RestoreSkill(float normalizedTime)
    {
        _animator.ResetTrigger(HASH_HIT);
        if (ShouldMaintainHoldSkillAnimation())
        {
            normalizedTime = GetHoldSkillNormalizedTime();
        }

        if (UseFinalSkillClip.Value)
        {
            AnimationClip finalClip = ResolveFinalSkillAnimationClip();
            if (finalClip != null)
            {
                SetTemporarySkillOverrideClip(finalClip, GetRemainingActiveActionDuration(ACTION_SKILL));
            }
        }

        _animator.SetFloat(HASH_SKILL_SPEED, ClampActionAnimationSpeed(SkillSpeed.Value));
        float remainingDuration = GetRemainingActiveActionDuration(ACTION_SKILL);
        if (ShouldUseFullBodySkillLayer())
        {
            EnableFullBodyActionLayerForDuration(remainingDuration);

            if (TryPlayStateOnLayer(_fullBodyActionLayerIndex, normalizedTime, STATE_SKILL))
            {
                return;
            }

            SetFullBodyActionLayerWeight(_defaultFullBodyActionLayerWeight);
        }

        EnableUpperBodyActionLayerForDuration(remainingDuration);

        if (!TryPlayStateOnLayer(_upperBodyActionLayerIndex, normalizedTime, STATE_SKILL))
        {
            RestoreBaseLayerState(normalizedTime, STATE_SKILL);
        }
    }

    private void MaintainHoldSkillAnimation()
    {
        if (!ShouldMaintainHoldSkillAnimation())
        {
            return;
        }

        _animator.SetFloat(HASH_SKILL_SPEED, ClampActionAnimationSpeed(SkillSpeed.Value));
        if (ShouldUseFullBodySkillLayer())
        {
            SetFullBodyActionLayerWeight(1f);

            if (IsStateActiveOrTransitioning(_fullBodyActionLayerIndex, STATE_SKILL))
            {
                return;
            }

            float fullBodyLoopTime = GetHoldSkillNormalizedTime();
            if (TryPlayStateOnLayerWithoutImmediateUpdate(_fullBodyActionLayerIndex, fullBodyLoopTime, STATE_SKILL))
            {
                return;
            }

            SetFullBodyActionLayerWeight(_defaultFullBodyActionLayerWeight);
        }

        SetUpperBodyActionLayerWeight(1f);

        if (IsStateActiveOrTransitioning(_upperBodyActionLayerIndex, STATE_SKILL) ||
            IsStateActiveOrTransitioning(_upperBodyLayerIndex, STATE_SKILL))
        {
            return;
        }

        float normalizedLoopTime = GetHoldSkillNormalizedTime();

        if (!TryPlayStateOnLayerWithoutImmediateUpdate(_upperBodyActionLayerIndex, normalizedLoopTime, STATE_SKILL))
        {
            TryPlayStateOnLayerWithoutImmediateUpdate(_upperBodyLayerIndex, normalizedLoopTime, STATE_SKILL);
        }
    }

    private bool ShouldMaintainHoldSkillAnimation()
    {
        if (_networkedWeapon == null ||
            !_networkedWeapon.IsUsingSkill.Value ||
            UseFinalSkillClip.Value ||
            ActiveAction.Value != ACTION_SKILL)
        {
            return false;
        }

        if (_networkedWeapon.CurrentWeaponData is not MeleeWeaponData meleeData ||
            meleeData.SkillData == null ||
            meleeData.SkillData.ActivationMode != SkillActivationMode.Hold)
        {
            return false;
        }

        float duration = ActiveActionDuration.Value;
        if (duration <= 0f || TimeManager == null)
        {
            return true;
        }

        return GetElapsedFromStartTick(ActiveActionStartTick.Value) <= duration;
    }

    private float ResolveHoldSkillLoopDuration()
    {
        if (_networkedWeapon != null &&
            _networkedWeapon.CurrentWeaponData is MeleeWeaponData meleeData &&
            meleeData.SkillData != null)
        {
            if (SkillSpeed.Value > 0f)
            {
                return Mathf.Max(meleeData.SkillData.AnimationLength / SkillSpeed.Value, 0.05f);
            }

            return Mathf.Max(
                GetScaledAnimationDuration(
                    meleeData.SkillData.AnimationDuration,
                    meleeData.SkillData.HoldAnimationSpeedMultiplier),
                0.05f);
        }

        return Mathf.Max(ActiveActionDuration.Value, 0.05f);
    }

    private float GetHoldSkillNormalizedTime()
    {
        float loopDuration = ResolveHoldSkillLoopDuration();
        float elapsed = GetElapsedFromStartTick(ActiveActionStartTick.Value);
        return Mathf.Repeat(elapsed / loopDuration, 1f);
    }

    private void RestoreUsableUse(float normalizedTime, float duration, float elapsed)
    {
        UsableItemData usableData = ResolveUsableUseItemData();
        SetActiveUsableAnimator(usableData != null ? usableData.OverrideController : null);

        float remainingDuration = Mathf.Max(0f, duration - elapsed);
        if (remainingDuration > 0f)
        {
            ScheduleActiveUsableAnimatorClear(remainingDuration);
        }

        _animator.ResetTrigger(HASH_HIT);
        _animator.SetFloat(HASH_USE_ITEM_SPEED, ClampActionAnimationSpeed(UsableUseSpeed.Value));
        EnableUpperBodyActionLayerForDuration(remainingDuration > 0f ? remainingDuration : GetRemainingActiveActionDuration(ACTION_USE_ITEM));

        if (!TryPlayStateOnLayer(_upperBodyActionLayerIndex, normalizedTime, STATE_USE_ITEM))
        {
            TryPlayStateOnLayer(_upperBodyLayerIndex, normalizedTime, STATE_USE_ITEM);
        }
    }

    private void RestoreTerminalState(float normalizedTime, string stateName)
    {
        CancelUpperBodyActionLayerRestore();
        CancelFullBodyActionLayerRestore();
        SetUpperBodyLayerWeight(0f);
        SetUpperBodyActionLayerWeight(0f);
        SetFullBodyActionLayerWeight(0f);
        RestoreBaseLayerState(normalizedTime, stateName);
    }

    private void RestoreBaseLayerState(float normalizedTime, params string[] stateNames)
    {
        TryPlayStateOnLayer(0, normalizedTime, stateNames);
    }

    private bool TryPlayStateOnLayer(int layerIndex, float normalizedTime, params string[] stateNames)
    {
        if (_animator == null || layerIndex < 0 || layerIndex >= _animator.layerCount)
        {
            return false;
        }

        for (int i = 0; i < stateNames.Length; i++)
        {
            if (TryGetStateHash(layerIndex, stateNames[i], out int stateHash))
            {
                _animator.Play(stateHash, layerIndex, Mathf.Clamp01(normalizedTime));
                _animator.Update(0f);
                return true;
            }
        }

        return false;
    }

    private bool TryCrossFadeMeleeAttack(int comboIndex)
    {
        string stateName = GetMeleeAttackStateName(comboIndex);
        if (TryCrossFadeStateOnLayer(_upperBodyActionLayerIndex, stateName, _meleeAttackCrossFadeDuration))
        {
            return true;
        }

        if (comboIndex != 0 &&
            TryCrossFadeStateOnLayer(_upperBodyActionLayerIndex, STATE_PUNCH, _meleeAttackCrossFadeDuration))
        {
            return true;
        }

        if (TryCrossFadeStateOnLayer(_upperBodyLayerIndex, stateName, _meleeAttackCrossFadeDuration))
        {
            return true;
        }

        return comboIndex != 0 &&
               TryCrossFadeStateOnLayer(_upperBodyLayerIndex, STATE_PUNCH, _meleeAttackCrossFadeDuration);
    }

    private bool TryCrossFadeFullBodyMeleeAttack(int comboIndex)
    {
        return TryCrossFadeMeleeAttackStateOnLayer(
            _fullBodyActionLayerIndex,
            comboIndex,
            _meleeAttackCrossFadeDuration);
    }

    private bool TryPlayFullBodyMeleeAttackState(int comboIndex, float normalizedTime)
    {
        return TryPlayMeleeAttackStateOnLayer(_fullBodyActionLayerIndex, comboIndex, normalizedTime);
    }

    private bool TryPlayFullBodyMeleeAttackByAnimatorParameters(int comboIndex)
    {
        if (!IsFullBodyActionLayerValid() ||
            !HasMeleeAttackStateOnLayer(_fullBodyActionLayerIndex, comboIndex))
        {
            return false;
        }

        return TryPlayMeleeAttackByAnimatorParameters(comboIndex, useFullBodyLayer: true);
    }

    private bool TryPlayMeleeAttackByAnimatorParameters(int comboIndex, bool useFullBodyLayer = false)
    {
        if (_animator == null || !_hasMeleeAttackComboIndexParameter)
        {
            return false;
        }

        SetUseFullBodyMeleeAttackParameter(useFullBodyLayer);
        _animator.SetInteger(HASH_MELEE_ATTACK_COMBO_INDEX, NormalizeMeleeComboIndex(comboIndex));
        _animator.ResetTrigger(HASH_MELEE_ATTACK);
        _animator.SetTrigger(HASH_MELEE_ATTACK);
        return true;
    }

    private void SetUseFullBodyMeleeAttackParameter(bool useFullBodyLayer)
    {
        if (_animator == null || !_hasUseFullBodyMeleeAttackParameter)
        {
            return;
        }

        _animator.SetBool(HASH_USE_FULL_BODY_MELEE_ATTACK, useFullBodyLayer);
    }

    private bool TryPlayMeleeAttackStateOnLayer(int layerIndex, int comboIndex, float normalizedTime)
    {
        string stateName = GetMeleeAttackStateName(comboIndex);
        string originalClipName = GetMeleeAttackOriginalClipName(comboIndex);
        if (TryPlayStateOnLayer(layerIndex, normalizedTime, stateName, originalClipName))
        {
            return true;
        }

        return comboIndex != 0 &&
               TryPlayStateOnLayer(
                   layerIndex,
                   normalizedTime,
                   STATE_PUNCH,
                   ORIGINAL_MELEE_ATTACK_CLIP_PUNCH);
    }

    private bool TryCrossFadeMeleeAttackStateOnLayer(int layerIndex, int comboIndex, float duration)
    {
        string stateName = GetMeleeAttackStateName(comboIndex);
        string originalClipName = GetMeleeAttackOriginalClipName(comboIndex);
        if (TryCrossFadeStateOnLayer(layerIndex, stateName, duration) ||
            TryCrossFadeStateOnLayer(layerIndex, originalClipName, duration))
        {
            return true;
        }

        return comboIndex != 0 &&
               (TryCrossFadeStateOnLayer(layerIndex, STATE_PUNCH, duration) ||
                TryCrossFadeStateOnLayer(layerIndex, ORIGINAL_MELEE_ATTACK_CLIP_PUNCH, duration));
    }

    private bool HasMeleeAttackStateOnLayer(int layerIndex, int comboIndex)
    {
        string stateName = GetMeleeAttackStateName(comboIndex);
        string originalClipName = GetMeleeAttackOriginalClipName(comboIndex);
        if (TryGetStateHash(layerIndex, stateName, out _) ||
            TryGetStateHash(layerIndex, originalClipName, out _))
        {
            return true;
        }

        return comboIndex != 0 &&
               (TryGetStateHash(layerIndex, STATE_PUNCH, out _) ||
                TryGetStateHash(layerIndex, ORIGINAL_MELEE_ATTACK_CLIP_PUNCH, out _));
    }

    private bool TryCrossFadeStateOnLayer(int layerIndex, string stateName, float duration)
    {
        if (_animator == null || layerIndex < 0 || layerIndex >= _animator.layerCount)
        {
            return false;
        }

        if (!TryGetStateHash(layerIndex, stateName, out int stateHash))
        {
            return false;
        }

        float safeDuration = Mathf.Max(duration, 0f);
        if (safeDuration <= 0f)
        {
            _animator.Play(stateHash, layerIndex, 0f);
            return true;
        }

        _animator.CrossFadeInFixedTime(stateHash, safeDuration, layerIndex, 0f);
        return true;
    }

    private bool IsStateActiveOrTransitioning(int layerIndex, params string[] stateNames)
    {
        if (_animator == null || layerIndex < 0 || layerIndex >= _animator.layerCount)
        {
            return false;
        }

        AnimatorStateInfo currentState = _animator.GetCurrentAnimatorStateInfo(layerIndex);
        for (int i = 0; i < stateNames.Length; i++)
        {
            if (TryGetStateHash(layerIndex, stateNames[i], out int stateHash) &&
                currentState.fullPathHash == stateHash)
            {
                return true;
            }
        }

        if (!_animator.IsInTransition(layerIndex))
        {
            return false;
        }

        AnimatorStateInfo nextState = _animator.GetNextAnimatorStateInfo(layerIndex);
        for (int i = 0; i < stateNames.Length; i++)
        {
            if (TryGetStateHash(layerIndex, stateNames[i], out int stateHash) &&
                nextState.fullPathHash == stateHash)
            {
                return true;
            }
        }

        return false;
    }

    private void PlaySkillActionFromStart()
    {
        _animator.ResetTrigger(HASH_SKILL);

        if (ShouldUseFullBodySkillLayer())
        {
            if (PlayFullBodySkillActionFromStart())
            {
                return;
            }

            SetFullBodyActionLayerWeight(_defaultFullBodyActionLayerWeight);
        }

        PlayUpperBodySkillActionFromStart();
    }

    private bool PlayFullBodySkillActionFromStart()
    {
        SetFullBodyActionLayerWeight(1f);

        if (!TryGetStateHash(_fullBodyActionLayerIndex, STATE_SKILL, out _))
        {
            return false;
        }

        if (IsStateActiveOrTransitioning(_fullBodyActionLayerIndex, STATE_SKILL))
        {
            return TryPlayStateOnLayerWithoutImmediateUpdate(_fullBodyActionLayerIndex, 0f, STATE_SKILL);
        }

        _animator.SetTrigger(HASH_SKILL);
        return true;
    }

    private void PlayUpperBodySkillActionFromStart()
    {
        bool shouldRestartCurrentSkill =
            IsStateActiveOrTransitioning(_upperBodyActionLayerIndex, STATE_SKILL) ||
            IsStateActiveOrTransitioning(_upperBodyLayerIndex, STATE_SKILL) ||
            IsStateActiveOrTransitioning(0, STATE_SKILL);

        if (!shouldRestartCurrentSkill)
        {
            _animator.SetTrigger(HASH_SKILL);
            return;
        }

        if (TryPlayStateOnLayerWithoutImmediateUpdate(_upperBodyActionLayerIndex, 0f, STATE_SKILL) ||
            TryPlayStateOnLayerWithoutImmediateUpdate(_upperBodyLayerIndex, 0f, STATE_SKILL) ||
            TryPlayStateOnLayerWithoutImmediateUpdate(0, 0f, STATE_SKILL))
        {
            return;
        }

        _animator.SetTrigger(HASH_SKILL);
    }

    private bool TryPlayStateOnLayerWithoutImmediateUpdate(int layerIndex, float normalizedTime, params string[] stateNames)
    {
        if (_animator == null || layerIndex < 0 || layerIndex >= _animator.layerCount)
        {
            return false;
        }

        for (int i = 0; i < stateNames.Length; i++)
        {
            if (TryGetStateHash(layerIndex, stateNames[i], out int stateHash))
            {
                _animator.Play(stateHash, layerIndex, Mathf.Clamp01(normalizedTime));
                return true;
            }
        }

        return false;
    }

    private bool TryGetStateHash(int layerIndex, string stateName, out int stateHash)
    {
        string layerName = _animator.GetLayerName(layerIndex);
        stateHash = Animator.StringToHash($"{layerName}.{stateName}");
        if (_animator.HasState(layerIndex, stateHash))
        {
            return true;
        }

        stateHash = Animator.StringToHash(stateName);
        return _animator.HasState(layerIndex, stateHash);
    }

    private void SetUpperBodyLayerWeight(float weight)
    {
        if (!IsUpperBodyLayerValid())
        {
            return;
        }

        _animator.SetLayerWeight(_upperBodyLayerIndex, weight);
    }

    private bool IsUpperBodyLayerValid()
    {
        return _animator != null && _upperBodyLayerIndex >= 0 && _upperBodyLayerIndex < _animator.layerCount;
    }

    private void SetUpperBodyActionLayerWeight(float weight)
    {
        if (!IsUpperBodyActionLayerValid())
        {
            return;
        }

        CancelUpperBodyActionLayerFade();
        SetUpperBodyActionLayerWeightImmediate(weight);
    }

    private bool IsUpperBodyActionLayerValid()
    {
        return _animator != null && _upperBodyActionLayerIndex >= 0 && _upperBodyActionLayerIndex < _animator.layerCount;
    }

    private void SetFullBodyActionLayerWeight(float weight)
    {
        if (!IsFullBodyActionLayerValid())
        {
            return;
        }

        CancelFullBodyActionLayerFade();
        SetFullBodyActionLayerWeightImmediate(weight);
    }

    private bool IsFullBodyActionLayerValid()
    {
        return _animator != null && _fullBodyActionLayerIndex >= 0 && _fullBodyActionLayerIndex < _animator.layerCount;
    }

    private void SetUpperBodyActionLayerWeightImmediate(float weight)
    {
        if (!IsUpperBodyActionLayerValid())
        {
            return;
        }

        _animator.SetLayerWeight(_upperBodyActionLayerIndex, Mathf.Clamp01(weight));
    }

    private void SetFullBodyActionLayerWeightImmediate(float weight)
    {
        if (!IsFullBodyActionLayerValid())
        {
            return;
        }

        _animator.SetLayerWeight(_fullBodyActionLayerIndex, Mathf.Clamp01(weight));
    }

    private void FadeUpperBodyActionLayerWeight(float targetWeight, float duration)
    {
        if (!IsUpperBodyActionLayerValid())
        {
            return;
        }

        CancelUpperBodyActionLayerFade();
        float safeDuration = Mathf.Max(duration, 0f);
        if (safeDuration <= 0f)
        {
            SetUpperBodyActionLayerWeightImmediate(targetWeight);
            return;
        }

        _upperBodyActionLayerFadeCoroutine = StartCoroutine(
            FadeLayerWeightRoutine(_upperBodyActionLayerIndex, targetWeight, safeDuration, true));
    }

    private void FadeFullBodyActionLayerWeight(float targetWeight, float duration)
    {
        if (!IsFullBodyActionLayerValid())
        {
            return;
        }

        CancelFullBodyActionLayerFade();
        float safeDuration = Mathf.Max(duration, 0f);
        if (safeDuration <= 0f)
        {
            SetFullBodyActionLayerWeightImmediate(targetWeight);
            return;
        }

        _fullBodyActionLayerFadeCoroutine = StartCoroutine(
            FadeLayerWeightRoutine(_fullBodyActionLayerIndex, targetWeight, safeDuration, false));
    }

    private System.Collections.IEnumerator FadeLayerWeightRoutine(
        int layerIndex,
        float targetWeight,
        float duration,
        bool isUpperBodyActionLayer)
    {
        if (_animator == null || layerIndex < 0 || layerIndex >= _animator.layerCount)
        {
            yield break;
        }

        float startWeight = _animator.GetLayerWeight(layerIndex);
        float clampedTargetWeight = Mathf.Clamp01(targetWeight);
        float elapsed = 0f;

        while (_animator != null && elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(duration, 0.0001f));
            _animator.SetLayerWeight(layerIndex, Mathf.Lerp(startWeight, clampedTargetWeight, t));
            yield return null;
        }

        if (_animator != null && layerIndex >= 0 && layerIndex < _animator.layerCount)
        {
            _animator.SetLayerWeight(layerIndex, clampedTargetWeight);
        }

        if (isUpperBodyActionLayer)
        {
            _upperBodyActionLayerFadeCoroutine = null;
        }
        else
        {
            _fullBodyActionLayerFadeCoroutine = null;
        }
    }

    private void CancelUpperBodyActionLayerFade()
    {
        if (_upperBodyActionLayerFadeCoroutine == null)
        {
            return;
        }

        StopCoroutine(_upperBodyActionLayerFadeCoroutine);
        _upperBodyActionLayerFadeCoroutine = null;
    }

    private void CancelFullBodyActionLayerFade()
    {
        if (_fullBodyActionLayerFadeCoroutine == null)
        {
            return;
        }

        StopCoroutine(_fullBodyActionLayerFadeCoroutine);
        _fullBodyActionLayerFadeCoroutine = null;
    }

    private float GetRemainingActiveActionDuration(byte expectedAction)
    {
        float duration = Mathf.Max(ActiveActionDuration.Value, 0.01f);
        if (ActiveAction.Value != expectedAction)
        {
            if (expectedAction == ACTION_MELEE_ATTACK)
            {
                TraceMeleeAnimation($"GetRemainingActiveActionDuration: ActiveAction 불일치. Expected={GetActionName(expectedAction)}, Actual={GetActionName(ActiveAction.Value)}, Duration={duration:F3}");
            }

            return duration;
        }

        float elapsed = GetElapsedFromStartTick(ActiveActionStartTick.Value);
        float remaining = Mathf.Max(0.05f, duration - elapsed);
        if (expectedAction == ACTION_MELEE_ATTACK)
        {
            TraceMeleeAnimation($"GetRemainingActiveActionDuration: Duration={duration:F3}, Elapsed={elapsed:F3}, Remaining={remaining:F3}, StartTick={ActiveActionStartTick.Value}");
        }

        return remaining;
    }

    private float GetCurrentActionPlaybackDuration()
    {
        return Mathf.Max(ActiveActionDuration.Value, 0.05f);
    }

    private float GetMeleeAttackPlaybackDuration()
    {
        if (ActiveActionDuration.Value > 0f)
        {
            return ActiveActionDuration.Value;
        }

        if (_networkedWeapon != null && _networkedWeapon.CurrentWeaponData is MeleeWeaponData meleeData)
        {
            float effectiveAttackDelay = _networkedWeapon.EffectiveAttackDelay;
            if (effectiveAttackDelay > 0f)
            {
                return effectiveAttackDelay;
            }

            if (meleeData.AttackDelay > 0f)
            {
                return meleeData.AttackDelay;
            }
        }

        return FALLBACK_MELEE_ATTACK_DURATION;
    }

    private float GetMeleeAttackPlaybackSpeed(float playbackDuration)
    {
        if (MeleeAttackSpeed.Value > 0f)
        {
            return MeleeAttackSpeed.Value;
        }

        if (_networkedWeapon != null && _networkedWeapon.CurrentWeaponData is MeleeWeaponData meleeData)
        {
            return GetAnimationSpeed(meleeData.AttackAnimationLength, playbackDuration);
        }

        return FALLBACK_MELEE_ATTACK_SPEED;
    }

    private float GetMeleeAttackVisualDuration(int comboIndex, float playbackSpeed, float fallbackDuration)
    {
        float clipLength = ResolveMeleeAttackClipLength(comboIndex);
        if (clipLength <= 0f)
        {
            clipLength = ResolveConfiguredMeleeAttackAnimationLength(comboIndex);
        }

        if (clipLength <= 0f)
        {
            return Mathf.Max(fallbackDuration, 0.05f);
        }

        float safePlaybackSpeed = ClampActionAnimationSpeed(playbackSpeed);
        return Mathf.Max(clipLength / safePlaybackSpeed, 0.05f);
    }

    private float ResolveMeleeAttackClipLength(int comboIndex)
    {
        AnimationClip clip = ResolveMeleeAttackClip(comboIndex);
        return clip != null ? clip.length : 0f;
    }

    private AnimationClip ResolveMeleeAttackClip(int comboIndex)
    {
        if (_animator == null)
        {
            return null;
        }

        RuntimeAnimatorController controller = _animator.runtimeAnimatorController;
        if (controller == null)
        {
            return null;
        }

        string originalClipName = GetMeleeAttackOriginalClipName(comboIndex);
        if (controller is AnimatorOverrideController overrideController)
        {
            AnimationClip overrideClip = ResolveOverrideClipByOriginalName(overrideController, originalClipName);
            if (overrideClip != null)
            {
                return overrideClip;
            }
        }

        AnimationClip[] clips = controller.animationClips;
        for (int i = 0; i < clips.Length; i++)
        {
            AnimationClip clip = clips[i];
            if (clip != null && clip.name == originalClipName)
            {
                return clip;
            }
        }

        return null;
    }

    private AnimationClip ResolveOverrideClipByOriginalName(
        AnimatorOverrideController overrideController,
        string originalClipName)
    {
        _overridePairs.Clear();
        overrideController.GetOverrides(_overridePairs);

        for (int i = 0; i < _overridePairs.Count; i++)
        {
            AnimationClip originalClip = _overridePairs[i].Key;
            if (originalClip == null || originalClip.name != originalClipName)
            {
                continue;
            }

            AnimationClip overrideClip = _overridePairs[i].Value;
            return overrideClip != null ? overrideClip : originalClip;
        }

        return null;
    }

    private float ResolveConfiguredMeleeAttackAnimationLength(int comboIndex)
    {
        if (_networkedWeapon != null &&
            _networkedWeapon.CurrentWeaponData is MeleeWeaponData meleeData)
        {
            return meleeData.GetComboAttackAnimationLength(comboIndex);
        }

        return 0f;
    }

    private string GetMeleeAttackOriginalClipName(int comboIndex)
    {
        return NormalizeMeleeComboIndex(comboIndex) switch
        {
            1 => ORIGINAL_MELEE_ATTACK_CLIP_02,
            2 => ORIGINAL_MELEE_ATTACK_CLIP_03,
            3 => ORIGINAL_MELEE_ATTACK_CLIP_04,
            _ => ORIGINAL_MELEE_ATTACK_CLIP_PUNCH
        };
    }

    private void EnableUpperBodyActionLayerForDuration(
        float duration,
        float restorePadding = DEFAULT_ACTION_LAYER_RESTORE_PADDING)
    {
        if (!IsUpperBodyActionLayerValid())
        {
            TraceMeleeAnimation($"UpperBodyActionLayer 활성화 실패: LayerIndex={_upperBodyActionLayerIndex}, LayerCount={(_animator != null ? _animator.layerCount : -1)}");
            return;
        }

        CancelFullBodyActionLayerRestore();
        SetFullBodyActionLayerWeight(_defaultFullBodyActionLayerWeight);
        CancelUpperBodyActionLayerRestore();
        FadeUpperBodyActionLayerWeight(1f, _upperBodyActionFadeInDuration);

        float safeDuration = Mathf.Max(duration, 0.05f);
        float safeRestorePadding = Mathf.Max(restorePadding, 0f);
        float restoreDelay = safeDuration + safeRestorePadding;
        _upperBodyActionLayerRestoreCoroutine = StartCoroutine(RestoreUpperBodyActionLayerAfterDelay(restoreDelay));
        TraceMeleeAnimation($"UpperBodyActionLayer 활성화: Duration={duration:F3}, SafeDuration={safeDuration:F3}, RestorePadding={safeRestorePadding:F3}, RestoreDelay={restoreDelay:F3}, Weight=1");
    }

    private void EnableFullBodyActionLayerForDuration(float duration)
    {
        if (!IsFullBodyActionLayerValid())
        {
            TraceMeleeAnimation($"FullBodyActionLayer 활성화 실패: LayerIndex={_fullBodyActionLayerIndex}, LayerCount={(_animator != null ? _animator.layerCount : -1)}");
            return;
        }

        CancelUpperBodyActionLayerRestore();
        SetUpperBodyActionLayerWeight(_defaultUpperBodyActionLayerWeight);
        CancelFullBodyActionLayerRestore();
        FadeFullBodyActionLayerWeight(1f, _fullBodyActionFadeInDuration);

        float safeDuration = Mathf.Max(duration, 0.05f);
        _fullBodyActionLayerRestoreCoroutine = StartCoroutine(RestoreFullBodyActionLayerAfterDelay(safeDuration + 0.05f));
        TraceMeleeAnimation($"FullBodyActionLayer 활성화: Duration={duration:F3}, SafeDuration={safeDuration:F3}, RestoreDelay={safeDuration + 0.05f:F3}, Weight=1");
    }

    private void CancelUpperBodyActionLayerRestore()
    {
        if (_upperBodyActionLayerRestoreCoroutine == null)
        {
            return;
        }

        StopCoroutine(_upperBodyActionLayerRestoreCoroutine);
        _upperBodyActionLayerRestoreCoroutine = null;
    }

    private System.Collections.IEnumerator RestoreUpperBodyActionLayerAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);

        _upperBodyActionLayerRestoreCoroutine = null;

        if (ActiveAction.Value == ACTION_DIE || ActiveAction.Value == ACTION_VICTORY)
        {
            yield break;
        }

        FadeUpperBodyActionLayerWeight(_defaultUpperBodyActionLayerWeight, _upperBodyActionFadeOutDuration);
        TraceMeleeAnimation($"UpperBodyActionLayer 복구: Delay={delay:F3}, ActiveAction={GetActionName(ActiveAction.Value)}, DefaultWeight={_defaultUpperBodyActionLayerWeight:F2}");
    }

    private void CancelFullBodyActionLayerRestore()
    {
        if (_fullBodyActionLayerRestoreCoroutine == null)
        {
            return;
        }

        StopCoroutine(_fullBodyActionLayerRestoreCoroutine);
        _fullBodyActionLayerRestoreCoroutine = null;
    }

    private System.Collections.IEnumerator RestoreFullBodyActionLayerAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);

        _fullBodyActionLayerRestoreCoroutine = null;

        if (ActiveAction.Value == ACTION_DIE || ActiveAction.Value == ACTION_VICTORY)
        {
            yield break;
        }

        FadeFullBodyActionLayerWeight(_defaultFullBodyActionLayerWeight, _fullBodyActionFadeOutDuration);
        TraceMeleeAnimation($"FullBodyActionLayer 복구: Delay={delay:F3}, ActiveAction={GetActionName(ActiveAction.Value)}, DefaultWeight={_defaultFullBodyActionLayerWeight:F2}");
    }

    private void ApplyResolvedAnimatorController()
    {
        if (_animator == null || _defaultController == null)
        {
            return;
        }

        if (IsResolvedAnimatorControllerAlreadyApplied())
        {
            return;
        }

        if (!HasAnyAnimatorOverride())
        {
            ApplyRuntimeAnimatorController(_defaultController);
            _composedOverrideController = null;
            RememberAppliedAnimatorController();
            RestoreActiveActionAfterControllerSwap();
            return;
        }

        _composedOverrideController = new AnimatorOverrideController(_defaultController);
        ApplyOverridesFrom(_weaponOverrideController, _composedOverrideController);
        ApplyOverridesFrom(_usableOverrideController, _composedOverrideController);
        ApplyOverridesFrom(_activeUsableOverrideController, _composedOverrideController);
        ApplySkillOverrideClip(_composedOverrideController, _activeSkillOverrideClip);
        ApplyRuntimeAnimatorController(_composedOverrideController);
        RememberAppliedAnimatorController();
        RestoreActiveActionAfterControllerSwap();
    }

    /// <summary>
    /// runtimeAnimatorController 교체는 모든 trigger/state를 리셋하므로,
    /// 진행 중이던 액션 애니메이션이 누락되지 않도록 즉시 재트리거합니다.
    /// </summary>
    private void RestoreActiveActionAfterControllerSwap()
    {
        if (!IsClientInitialized)
        {
            return;
        }

        if (ActiveAction.Value == ACTION_NONE)
        {
            RestoreDashVisualForLateObserver();
            return;
        }

        RestoreActiveActionForLateObserver();
        RestoreDashVisualForLateObserver();
    }

    private bool HasAnyAnimatorOverride()
    {
        return _weaponOverrideController != null ||
               _usableOverrideController != null ||
               _activeUsableOverrideController != null ||
               _activeSkillOverrideClip != null;
    }

    private bool IsResolvedAnimatorControllerAlreadyApplied()
    {
        if (_appliedDefaultController != _defaultController ||
            _appliedWeaponOverrideController != _weaponOverrideController ||
            _appliedUsableOverrideController != _usableOverrideController ||
            _appliedActiveUsableOverrideController != _activeUsableOverrideController ||
            _appliedActiveSkillOverrideClip != _activeSkillOverrideClip)
        {
            return false;
        }

        RuntimeAnimatorController expectedController = HasAnyAnimatorOverride()
            ? _composedOverrideController
            : _defaultController;

        return expectedController != null && _animator.runtimeAnimatorController == expectedController;
    }

    private void ApplyRuntimeAnimatorController(RuntimeAnimatorController controller)
    {
        if (controller == null || _animator.runtimeAnimatorController == controller)
        {
            return;
        }

        _animator.runtimeAnimatorController = controller;
    }

    private void RememberAppliedAnimatorController()
    {
        _appliedDefaultController = _defaultController;
        _appliedWeaponOverrideController = _weaponOverrideController;
        _appliedUsableOverrideController = _usableOverrideController;
        _appliedActiveUsableOverrideController = _activeUsableOverrideController;
        _appliedActiveSkillOverrideClip = _activeSkillOverrideClip;
    }

    private void SetActiveUsableAnimator(AnimatorOverrideController overrideController)
    {
        if (_activeUsableOverrideController == overrideController)
        {
            return;
        }

        _activeUsableOverrideController = overrideController;
        ApplyResolvedAnimatorController();
    }

    private void ClearActiveUsableAnimator()
    {
        CancelActiveUsableOverrideClear();
        ClearActiveUsableAnimatorWithoutCancel();
    }

    private void ClearActiveUsableAnimatorWithoutCancel()
    {
        if (_activeUsableOverrideController == null)
        {
            return;
        }

        _activeUsableOverrideController = null;
        ApplyResolvedAnimatorController();
    }

    private void ScheduleActiveUsableAnimatorClear(float useDuration)
    {
        CancelActiveUsableOverrideClear();

        float safeDuration = Mathf.Max(useDuration, 0.1f);
        _activeUsableOverrideClearCoroutine = StartCoroutine(ClearActiveUsableAnimatorAfterDelay(safeDuration + 0.1f));
    }

    private void CancelActiveUsableOverrideClear()
    {
        if (_activeUsableOverrideClearCoroutine == null)
        {
            return;
        }

        StopCoroutine(_activeUsableOverrideClearCoroutine);
        _activeUsableOverrideClearCoroutine = null;
    }

    private System.Collections.IEnumerator ClearActiveUsableAnimatorAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);

        _activeUsableOverrideClearCoroutine = null;
        ClearActiveUsableAnimatorWithoutCancel();
    }

    private void SetTemporarySkillOverrideClip(AnimationClip skillClip, float duration)
    {
        if (skillClip == null)
        {
            return;
        }

        CancelActiveSkillOverrideClear();
        if (_activeSkillOverrideClip == skillClip)
        {
            ScheduleActiveSkillOverrideClear(duration);
            return;
        }

        _activeSkillOverrideClip = skillClip;
        ApplyResolvedAnimatorController();
        ScheduleActiveSkillOverrideClear(duration);
    }

    private void CancelActiveSkillOverrideClear()
    {
        if (_activeSkillOverrideClearCoroutine == null)
        {
            return;
        }

        StopCoroutine(_activeSkillOverrideClearCoroutine);
        _activeSkillOverrideClearCoroutine = null;
    }

    private void ScheduleActiveSkillOverrideClear(float duration)
    {
        float clearDelay = Mathf.Max(duration, 0.05f) + 0.1f;
        _activeSkillOverrideClearCoroutine = StartCoroutine(ClearActiveSkillOverrideClipAfterDelay(clearDelay));
    }

    private System.Collections.IEnumerator ClearActiveSkillOverrideClipAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);

        _activeSkillOverrideClearCoroutine = null;
        ClearActiveSkillOverrideClip();
    }

    private void ClearActiveSkillOverrideClip()
    {
        if (_activeSkillOverrideClip == null)
        {
            return;
        }

        _activeSkillOverrideClip = null;
        ApplyResolvedAnimatorController();
    }

    private UsableItemData ResolveUsableUseItemData()
    {
        string itemId = UsableUseItemId.Value;
        if (!string.IsNullOrEmpty(itemId) && ItemDatabase.GetItem(itemId) is UsableItemData usableData)
        {
            return usableData;
        }

        return _inventory != null ? _inventory.GetSelectedUsableItemData() : null;
    }

    private AnimationClip ResolveFinalSkillAnimationClip()
    {
        if (_networkedWeapon != null &&
            _networkedWeapon.CurrentWeaponData is MeleeWeaponData meleeData &&
            meleeData.SkillData is MeleeAttackSkillData attackSkillData)
        {
            return attackSkillData.FinalAnimationClip;
        }

        return null;
    }

    private void ApplyOverridesFrom(AnimatorOverrideController source, AnimatorOverrideController target)
    {
        if (source == null || target == null)
        {
            return;
        }

        _overridePairs.Clear();
        source.GetOverrides(_overridePairs);

        for (int i = 0; i < _overridePairs.Count; i++)
        {
            AnimationClip originalClip = _overridePairs[i].Key;
            AnimationClip overrideClip = _overridePairs[i].Value;

            if (originalClip == null || overrideClip == null)
            {
                continue;
            }

            target[originalClip] = overrideClip;
        }
    }

    private void ApplySkillOverrideClip(AnimatorOverrideController target, AnimationClip overrideClip)
    {
        if (target == null || overrideClip == null)
        {
            return;
        }

        _overridePairs.Clear();
        target.GetOverrides(_overridePairs);

        for (int i = 0; i < _overridePairs.Count; i++)
        {
            AnimationClip originalClip = _overridePairs[i].Key;
            if (originalClip == null)
            {
                continue;
            }

            if (originalClip.name == ORIGINAL_SKILL_CLIP_NAME || originalClip.name == STATE_SKILL)
            {
                target[originalClip] = overrideClip;
                return;
            }
        }

        TraceMeleeAnimation($"스킬 임시 클립 적용 실패: OriginalSkillClip={ORIGINAL_SKILL_CLIP_NAME}, Override={overrideClip.name}");
    }

    private void UpdateAnimatorParameters()
    {
        if (!_hasIsMovingParameter || !_hasMoveDirectionXParameter || !_hasMoveDirectionYParameter)
        {
            return;
        }

        bool isMoving = IsMoving.Value;
        float directionX = MoveDirectionX.Value;
        float directionY = MoveDirectionY.Value;
        float moveSpeedMultiplier = MoveSpeedMultiplier.Value;

        if (IsOwner && _hasLocalMovementState)
        {
            isMoving = _localIsMoving;
            directionX = _localMoveDirectionX;
            directionY = _localMoveDirectionY;
            moveSpeedMultiplier = _localMoveSpeedMultiplier;
        }

        if (!isMoving)
        {
            directionX = 0f;
            directionY = 0f;
        }

        moveSpeedMultiplier = NormalizeMoveAnimationSpeed(isMoving, moveSpeedMultiplier);

        _animator.SetBool(HASH_IS_MOVING, isMoving);
        _animator.SetFloat(HASH_MOVE_DIRECTION_X, directionX, _moveDirectionDampTime, Time.deltaTime);
        _animator.SetFloat(HASH_MOVE_DIRECTION_Y, directionY, _moveDirectionDampTime, Time.deltaTime);
        if (_hasMoveSpeedMultiplierParameter)
        {
            _animator.SetFloat(HASH_MOVE_SPEED_MULTIPLIER, moveSpeedMultiplier, _moveSpeedDampTime, Time.deltaTime);
        }
    }

    private void CacheOptionalParameters()
    {
        _hasIsMovingParameter = false;
        _hasMoveDirectionXParameter = false;
        _hasMoveDirectionYParameter = false;
        _hasMoveSpeedMultiplierParameter = false;
        _hasMeleeAttackComboIndexParameter = false;
        _hasUseFullBodyMeleeAttackParameter = false;
        _hasDashStartTriggerParameter = false;
        _hasDashEndTriggerParameter = false;
        _hasAntiGravityTriggerParameter = false;
        _hasStunTriggerParameter = false;

        if (_animator == null)
        {
            return;
        }

        AnimatorControllerParameter[] parameters = _animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].nameHash == HASH_IS_MOVING)
            {
                _hasIsMovingParameter = true;
            }
            else if (parameters[i].nameHash == HASH_MOVE_DIRECTION_X)
            {
                _hasMoveDirectionXParameter = true;
            }
            else if (parameters[i].nameHash == HASH_MOVE_DIRECTION_Y)
            {
                _hasMoveDirectionYParameter = true;
            }
            else if (parameters[i].nameHash == HASH_MOVE_SPEED_MULTIPLIER)
            {
                _hasMoveSpeedMultiplierParameter = true;
            }
            else if (parameters[i].nameHash == HASH_MELEE_ATTACK_COMBO_INDEX)
            {
                _hasMeleeAttackComboIndexParameter = true;
            }
            else if (parameters[i].nameHash == HASH_USE_FULL_BODY_MELEE_ATTACK)
            {
                _hasUseFullBodyMeleeAttackParameter = true;
            }
            else if (parameters[i].nameHash == HASH_DASH_START)
            {
                _hasDashStartTriggerParameter = true;
            }
            else if (parameters[i].nameHash == HASH_DASH_END)
            {
                _hasDashEndTriggerParameter = true;
            }
            else if (parameters[i].nameHash == HASH_TRIGGER_ANTI_GRAVITY)
            {
                _hasAntiGravityTriggerParameter = true;
            }
            else if (parameters[i].nameHash == HASH_TRIGGER_STUN)
            {
                _hasStunTriggerParameter = true;
            }
        }
    }

    [System.Diagnostics.Conditional("PROJECTVOID_MELEE_DEBUG")]
    private void TraceMeleeAnimation(string message)
    {
    }

    private static string GetActionName(byte action)
    {
        return action switch
        {
            ACTION_NONE => "None",
            ACTION_MELEE_ATTACK => "MeleeAttack",
            ACTION_HIT => "Hit",
            ACTION_RELOAD => "Reload",
            ACTION_DIE => "Die",
            ACTION_VICTORY => "Victory",
            ACTION_SKILL => "Skill",
            ACTION_USE_ITEM => "UseItem",
            _ => $"Unknown({action})"
        };
    }

    #endregion
}
