using FishNet.Object;
using FishNet.Connection;
using ProjectVoid.Bots.Runtime;
using ProjectVoid.Practice;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 몹 AI 행동 관리 (FSM 기반)
/// Idle, Alert, Chase, Attack, Return, Dead 상태 처리
/// NavMeshAgent 기반 길찾기
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class MobAI : NetworkBehaviour
{
    #region Constants

    private const float POSITION_THRESHOLD = 0.5f;
    private const float ROTATION_SPEED = 10f;
    private const float HIT_KNOCKBACK_MIN_DURATION = 0.05f;
    private const float HIT_KNOCKBACK_MAX_ACCUMULATED_DISTANCE = 1.1f;
    private const int MAX_PLAYERS_DETECTED = 10;
    #endregion

    #region Serialized Fields

    [Header("감지 설정")]
    [Tooltip("플레이어 감지 레이어")]
    [SerializeField] private LayerMask _playerLayer;

    [Tooltip("플레이어 감지 주기 (초)")]
    [SerializeField] private float _detectionInterval = 0.2f;

    [Header("디버그")]
    [Tooltip("디버그 로그 출력")]
    [SerializeField] private bool _enableDebugLogs = false;

    [Header("Gizmo 설정")]
    [SerializeField] private bool _alwaysShowGizmos = true;

    #endregion

    #region SyncVars

    // 서버 전용 로직 변수 (동기화 불필요)
    public MonsterState CurrentState;
    public NetworkConnection TargetConnection;
    public Vector3 SpawnPosition;

    // Timer replacements
    private float _alertEndTime;
    private float _attackCooldownEndTime;

    private float _nextDetectionTime;

    #endregion

    #region Private Fields

    private NavMeshAgent _navMeshAgent;
    private MobCombat _combat;
    private MobAnimationController _animationController;
    private MobData _data;
    private StatusEffectController _statusEffectController;
    private Collider[] _detectedColliders;
    private PlayerCombat _targetCombat;
    private Transform _targetTransform;
    private bool _isAttackActive;
    private int _attackSequenceStep;
    private MobAttackPatternData _activeAttackPattern;
    private SphereCollider _sphereCollider;
    private Vector3 _defaultSphereColliderCenter;
    private bool _isAntiGravityActive;
    private float _antiGravityEndTime;
    private float _antiGravityColliderOffset;
    private bool _antiGravityPresentationDirty;
    private bool _isStunActive;
    private float _stunEndTime;
    private float _lastSlowBroadcastTime = -1f;
    private float _lastBroadcastSlowMagnitude;
    private Vector3 _hitKnockbackDirection;
    private float _hitKnockbackTotalDistance;
    private float _hitKnockbackElapsedTime;
    private float _hitKnockbackDuration;
    private LayerMask _hitKnockbackBlockLayers;
    #endregion

    #region Properties

    public bool IsAntiGravityActive => _isAntiGravityActive;
    public bool IsStunActive => _isStunActive;
    public bool IsHardCrowdControlActive => _isAntiGravityActive || _isStunActive;

    #endregion

    #region Fishnet Lifecycle

    public override void OnStartServer()
    {
        base.OnStartServer();

        _navMeshAgent = GetComponent<NavMeshAgent>();
        _combat = GetComponent<MobCombat>();
        _animationController = GetComponent<MobAnimationController>();
        _statusEffectController = GetComponent<StatusEffectController>();
        _sphereCollider = GetComponent<SphereCollider>();

        if (_sphereCollider != null)
        {
            _defaultSphereColliderCenter = _sphereCollider.center;
        }

        if (_combat != null)
        {
            _data = _combat.GetMobData();
        }

        if (_navMeshAgent != null && _data != null)
        {
            _navMeshAgent.speed = _data.MoveSpeed;
            _navMeshAgent.stoppingDistance = _data.AttackRange * 0.9f;
            _navMeshAgent.autoBraking = true;
        }

        _detectedColliders = new Collider[MAX_PLAYERS_DETECTED];

        SpawnPosition = transform.position;
        CurrentState = MonsterState.Idle;
        ClearTarget();
        ResetAttackCycle(resetSequence: true);

        TimeManager.OnTick += OnTick;
    }

    public override void OnStartClient()
    {
        base.OnStartClient();

        _navMeshAgent = GetComponent<NavMeshAgent>();
        _combat = GetComponent<MobCombat>();
        _animationController = GetComponent<MobAnimationController>();
        _statusEffectController = GetComponent<StatusEffectController>();
        _sphereCollider = GetComponent<SphereCollider>();

        if (_sphereCollider != null)
        {
            _defaultSphereColliderCenter = _sphereCollider.center;
        }

        if (_combat != null)
        {
            _data = _combat.GetMobData();
        }

        // 클라이언트에서는 NavMeshAgent가 Transform을 제어하지 않도록 비활성화
        // (NetworkTransform이 동기화 담당)
        if (!IsServerInitialized && _navMeshAgent != null)
        {
            _navMeshAgent.enabled = false;
        }

        FOVRevealAgent.Ensure(gameObject, FOVRevealMode.WholeObjectVisibility);
    }

    public override void OnStopServer()
    {
        base.OnStopServer();

        if (TimeManager != null)
        {
            TimeManager.OnTick -= OnTick;
        }

    }

    private void OnTick()
    {
        if (!IsServerInitialized) return;

        if (CurrentState == MonsterState.Dead) return;

        if (!GameStateGate.CanProcessAI())
        {
            StopAIForGameState();
            return;
        }

        bool hardCrowdControlExpired = UpdateHardCrowdControlExpiration();
        if (IsHardCrowdControlActive)
        {
            StopNavMeshAgent();
            _animationController?.SetMovement(false);
            return;
        }

        if (hardCrowdControlExpired)
        {
            RestoreStateAfterHardCrowdControl();
        }

        if (IsHitKnockbackActive())
        {
            PauseNavMeshAgentForHitKnockback();
            _animationController?.SetMovement(false);
            return;
        }

        // 주기적 플레이어 감지
        if (Time.time >= _nextDetectionTime)
        {
            DetectNearbyPlayers();
            _nextDetectionTime = Time.time + _detectionInterval;
        }

        ProcessCurrentState();
    }

    private void Update()
    {
        if (_antiGravityPresentationDirty)
        {
            UpdateAntiGravityPresentation();
        }

        if (!IsServerInitialized) return;

        if (!GameStateGate.CanProcessAI())
        {
            StopAIForGameState();
            _animationController?.SetMovement(false);
            return;
        }

        Vector3 hitKnockbackMovement = ConsumeHitKnockbackMovement(Time.deltaTime);
        ApplyHitKnockbackMovement(hitKnockbackMovement);

        if (IsHardCrowdControlActive)
        {
            StopNavMeshAgent();
            _animationController?.SetMovement(false);
            return;
        }

        if (IsHitKnockbackActive())
        {
            PauseNavMeshAgentForHitKnockback();
            _animationController?.SetMovement(false);
            return;
        }

        RefreshMoveSpeed();

        // Render() 역할 - 이동 애니메이션 업데이트
        if (_animationController != null && _navMeshAgent != null)
        {
            bool isMoving = _navMeshAgent.velocity.magnitude > 0.1f;
            _animationController.SetMovement(isMoving);
        }
    }

    #endregion

    #region State Machine

    private void ProcessCurrentState()
    {
        switch (CurrentState)
        {
            case MonsterState.Idle:
                ProcessIdleState();
                break;
            case MonsterState.Alert:
                ProcessAlertState();
                break;
            case MonsterState.Chase:
                ProcessChaseState();
                break;
            case MonsterState.Attack:
                ProcessAttackState();
                break;
            case MonsterState.Return:
                ProcessReturnState();
                break;
            case MonsterState.Dead:
                break;
        }
    }

    private void ProcessIdleState()
    {
        StopNavMeshAgent();

        if (HasTrackedTarget())
        {
            SetState(MonsterState.Chase);
        }
    }

    private void ProcessAlertState()
    {
        StopNavMeshAgent();
        UpdateTargetTransform();

        if (_targetTransform != null)
        {
            RotateTowardsTarget(_targetTransform.position);
        }

        if (Time.time >= _alertEndTime)
        {
            if (HasTrackedTarget())
            {
                SetState(MonsterState.Chase);
            }
            else
            {
                SetState(MonsterState.Idle);
            }
        }
    }

    private void ProcessChaseState()
    {
        if (!HasTrackedTarget())
        {
            SetState(MonsterState.Return);
            return;
        }

        UpdateTargetTransform();

        if (_targetTransform == null)
        {
            SetState(MonsterState.Return);
            return;
        }

        float distanceToTarget = Vector3.Distance(transform.position, _targetTransform.position);

        // ChaseRange는 스폰 위치 기준 체크 (너무 멀어지면 복귀)
        // 높이(Y) 무시, 수평 거리만 계산
        Vector3 spawnPosFlat = new Vector3(SpawnPosition.x, transform.position.y, SpawnPosition.z);
        float distanceFromSpawn = Vector3.Distance(transform.position, spawnPosFlat);
        if (_data != null && distanceFromSpawn > _data.ChaseRange)
        {
            LogDebug($"스폰 위치에서 ChaseRange({_data.ChaseRange}) 초과. 복귀 시작.");
            ClearTarget();
            SetState(MonsterState.Return);
            return;
        }

        float attackRange = GetCurrentAttackRange();
        if (_data != null && distanceToTarget <= attackRange)
        {
            SetState(MonsterState.Attack);
            return;
        }

        ChaseTarget();
    }

    private void ProcessAttackState()
    {
        StopNavMeshAgent();

        if (_animationController != null)
        {
            _animationController.SetMovement(false);
        }

        if (!HasTrackedTarget())
        {
            SetState(MonsterState.Return);
            return;
        }

        UpdateTargetTransform();

        if (_targetTransform == null)
        {
            SetState(MonsterState.Return);
            return;
        }

        float distanceToTarget = Vector3.Distance(transform.position, _targetTransform.position);

        float attackRange = GetCurrentAttackRange();
        if (_data != null && distanceToTarget > attackRange * 1.1f)
        {
            SetState(MonsterState.Chase);
            return;
        }

        RotateTowardsTarget(_targetTransform.position);

        if (Time.time >= _attackCooldownEndTime)
        {
            TryAttack();
        }
    }

    private void ProcessReturnState()
    {
        float distanceToSpawn = Vector3.Distance(transform.position, SpawnPosition);

        if (distanceToSpawn <= POSITION_THRESHOLD)
        {
            StopNavMeshAgent();
            SetState(MonsterState.Idle);
            return;
        }

        if (HasTrackedTarget())
        {
            SetState(MonsterState.Chase);
            return;
        }

        ReturnToSpawn();
    }

    #endregion

    #region State Control

    public void SetState(MonsterState newState)
    {
        if (!IsServerInitialized) return;
        if (CurrentState == newState) return;

        LogDebug($"상태 변경: {CurrentState} → {newState}");
        CurrentState = newState;

        OnStateEnter(newState);
    }

    private void OnStateEnter(MonsterState state)
    {
        _alertEndTime = 0;
        _attackCooldownEndTime = 0;
        _nextDetectionTime = 0;

        switch (state)
        {
            case MonsterState.Idle:
                ClearTarget();
                ResetAttackCycle(resetSequence: true);
                break;
            case MonsterState.Alert:
                // Alert 상태 진입 시 종료 시간 설정 (AlertDuration 후 Chase 전환)
                _alertEndTime = Time.time + (_data?.AlertDuration ?? 1f);
                if (_animationController != null)
                {
                    _animationController.PlayAlert();
                }
                break;
            case MonsterState.Return:
                ClearTarget();
                ResetAttackCycle(resetSequence: true);
                break;
            case MonsterState.Dead:
                ClearTarget();
                ResetAttackCycle(resetSequence: true);
                StopNavMeshAgent();
                break;
        }
    }

    public void OnDamaged(NetworkConnection attacker)
    {
        OnDamaged(attacker, null);
    }

    public void OnDamaged(NetworkConnection attacker, PlayerCombat attackerCombat)
    {
        if (!IsServerInitialized) return;
        if (!GameStateGate.CanProcessAI()) return;

        if (CurrentState == MonsterState.Dead) return;

        PlayerCombat resolvedAttackerCombat = CombatDamageUtility.ResolveAttackerCombat(attacker, attackerCombat);
        NetworkObject attackerNetworkObject = resolvedAttackerCombat != null
            ? resolvedAttackerCombat.GetComponent<NetworkObject>()
            : null;
        if (!IsTargetableCombat(resolvedAttackerCombat, attackerNetworkObject))
        {
            return;
        }

        SetTarget(resolvedAttackerCombat, attacker, resolvedAttackerCombat.transform);

        if (_targetTransform != null && _data != null)
        {
            float distanceToAttacker = Vector3.Distance(transform.position, _targetTransform.position);

            if (distanceToAttacker <= _data.ChaseRange)
            {
                if (CurrentState == MonsterState.Idle || CurrentState == MonsterState.Return)
                {
                    SetState(MonsterState.Alert);
                    if (_data != null)
                    {
                        _alertEndTime = Time.time + _data.AlertDuration;
                    }
                }
            }
        }
    }

    public void ResetAI()
    {
        if (!IsServerInitialized) return;

        ClearTarget();
        StopNavMeshAgent();
    }

    #endregion

    #region Navigation

    private void ChaseTarget()
    {
        if (!GameStateGate.CanProcessAI())
        {
            StopNavMeshAgent();
            return;
        }

        if (_navMeshAgent == null || _targetTransform == null) return;

        if (!_navMeshAgent.enabled)
        {
            _navMeshAgent.enabled = true;
        }

        _navMeshAgent.isStopped = false;
        _navMeshAgent.SetDestination(_targetTransform.position);
    }

    private void ReturnToSpawn()
    {
        if (!GameStateGate.CanProcessAI())
        {
            StopNavMeshAgent();
            return;
        }

        if (_navMeshAgent == null) return;

        if (!_navMeshAgent.enabled)
        {
            _navMeshAgent.enabled = true;
        }

        _navMeshAgent.isStopped = false;
        _navMeshAgent.SetDestination(SpawnPosition);
    }

    private void StopNavMeshAgent()
    {
        if (_navMeshAgent == null) return;

        if (_navMeshAgent.enabled && _navMeshAgent.isOnNavMesh)
        {
            _navMeshAgent.isStopped = true;
            _navMeshAgent.ResetPath();
        }
    }

    public void ApplyAntiGravityEffect(float duration, float height)
    {
        if (!GameStateGate.CanProcessCombat()) return;
        if (!IsServerInitialized || CurrentState == MonsterState.Dead) return;

        float safeDuration = Mathf.Max(duration, 0.05f);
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
        StopNavMeshAgent();
        ResetAttackCycle(resetSequence: false);
        RPC_SetAntiGravityState(true, safeDuration, safeHeight);
    }

    /// <summary>
    /// 몹에게 기절 상태를 적용합니다.
    /// </summary>
    /// <param name="duration">기절 지속시간입니다.</param>
    /// <param name="reapplyCooldown">같은 대상에게 기절을 다시 적용할 수 있기까지 필요한 시간입니다.</param>
    /// <returns>기절 상태가 실제로 적용되었으면 true, 차단되었으면 false를 반환합니다.</returns>
    public bool ApplyStunEffect(float duration, float reapplyCooldown = 0f)
    {
        if (!GameStateGate.CanProcessCombat()) return false;
        if (!IsServerInitialized || CurrentState == MonsterState.Dead) return false;

        float safeDuration = Mathf.Max(duration, 0.05f);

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
        StopNavMeshAgent();
        ResetAttackCycle(resetSequence: false);
        RPC_SetStunState(true, safeDuration);
        return true;
    }

    public void ApplySlowEffect(float duration, float slowReduction)
    {
        if (!GameStateGate.CanProcessCombat()) return;
        if (!IsServerInitialized || CurrentState == MonsterState.Dead || _statusEffectController == null)
        {
            return;
        }

        float safeDuration = Mathf.Max(duration, 0.05f);
        float safeReduction = Mathf.Clamp01(slowReduction);
        _statusEffectController.ApplyStatusEffect(StatusEffectType.Slow, safeDuration, safeReduction);
        RefreshMoveSpeed();

        bool shouldBroadcast =
            Time.time >= _lastSlowBroadcastTime + 0.25f ||
            Mathf.Abs(_lastBroadcastSlowMagnitude - safeReduction) > 0.001f;
        if (!shouldBroadcast)
        {
            return;
        }

        _lastSlowBroadcastTime = Time.time;
        _lastBroadcastSlowMagnitude = safeReduction;
        RPC_ApplySlowEffect(safeDuration, safeReduction);
    }

    private void UpdateAntiGravityPresentation()
    {
        if (_sphereCollider != null)
        {
            // 상태이상 연출만 공중에 띄우고 실제 충돌 판정은 원래 위치에 유지합니다.
            _sphereCollider.center = _defaultSphereColliderCenter;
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
            _antiGravityEndTime = Time.time + duration;
            _antiGravityColliderOffset = height;
        }
        else
        {
            _antiGravityEndTime = 0f;
            _antiGravityColliderOffset = 0f;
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

        _statusEffectController.ApplyStatusEffect(StatusEffectType.Slow, duration, slowReduction);
    }

    private void RefreshMoveSpeed()
    {
        if (_navMeshAgent == null || _data == null)
        {
            return;
        }

        float speedMultiplier = _statusEffectController != null
            ? _statusEffectController.GetMovementSpeedMultiplier()
            : 1f;
        _navMeshAgent.speed = _data.MoveSpeed * speedMultiplier;
    }

    /// <summary>
    /// 서버 권한으로 몹을 외부 효과 방향으로 즉시 이동시킵니다.
    /// </summary>
    /// <param name="direction">이동 방향입니다.</param>
    /// <param name="distance">이동 거리입니다.</param>
    /// <param name="blockLayers">이동을 차단할 레이어입니다.</param>
    public void ApplyExternalDisplacement(Vector3 direction, float distance, LayerMask blockLayers)
    {
        if (!IsServerInitialized || distance <= 0f || CurrentState == MonsterState.Dead)
        {
            return;
        }

        Vector3 displacement = ResolveExternalDisplacement(direction, distance, blockLayers);
        if (displacement.sqrMagnitude <= 0.0001f)
        {
            return;
        }

        StopNavMeshAgent();

        Vector3 targetPosition = transform.position + displacement;
        if (NavMesh.SamplePosition(targetPosition, out NavMeshHit navMeshHit, 1f, NavMesh.AllAreas))
        {
            targetPosition = navMeshHit.position;
        }

        if (_navMeshAgent != null && _navMeshAgent.enabled && _navMeshAgent.isOnNavMesh)
        {
            _navMeshAgent.Warp(targetPosition);
        }
        else
        {
            transform.position = targetPosition;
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
        if (!IsServerInitialized || distance <= 0f || duration <= 0f || CurrentState == MonsterState.Dead)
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

        PauseNavMeshAgentForHitKnockback();
    }

    private bool UpdateHardCrowdControlExpiration()
    {
        bool expired = false;

        if (_isAntiGravityActive && Time.time >= _antiGravityEndTime)
        {
            SetAntiGravityStateLocal(false, 0f, 0f);
            RPC_SetAntiGravityState(false, 0f, 0f);
            expired = true;
        }

        if (_isStunActive && Time.time >= _stunEndTime)
        {
            SetStunStateLocal(false, 0f);
            RPC_SetStunState(false, 0f);
            expired = true;
        }

        return expired;
    }

    private void RestoreStateAfterHardCrowdControl()
    {
        if (!IsServerInitialized || CurrentState == MonsterState.Dead)
        {
            return;
        }

        if (HasTrackedTarget())
        {
            SetState(MonsterState.Chase);
        }
        else
        {
            SetState(MonsterState.Idle);
        }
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
            float radius = _sphereCollider != null
                ? Mathf.Max(_sphereCollider.radius * 0.8f, 0.1f)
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

    private void ApplyHitKnockbackMovement(Vector3 displacement)
    {
        if (displacement.sqrMagnitude <= 0.0000001f)
        {
            return;
        }

        Vector3 targetPosition = transform.position + displacement;
        if (NavMesh.SamplePosition(targetPosition, out NavMeshHit navMeshHit, 1f, NavMesh.AllAreas))
        {
            targetPosition = navMeshHit.position;
        }

        if (_navMeshAgent != null && _navMeshAgent.enabled && _navMeshAgent.isOnNavMesh)
        {
            _navMeshAgent.Warp(targetPosition);
            return;
        }

        transform.position = targetPosition;
    }

    private void PauseNavMeshAgentForHitKnockback()
    {
        if (_navMeshAgent == null || !_navMeshAgent.enabled || !_navMeshAgent.isOnNavMesh)
        {
            return;
        }

        _navMeshAgent.isStopped = true;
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

    private static Vector3 ResolveFlatDirection(Vector3 direction)
    {
        Vector3 flatDirection = direction;
        flatDirection.y = 0f;
        return flatDirection.sqrMagnitude > 0.0001f
            ? flatDirection.normalized
            : Vector3.zero;
    }

    private static LayerMask GetDefaultHitKnockbackBlockLayers()
    {
        return LayerMask.GetMask("Wall", "LootBox", "MapObject");
    }

    private void RotateTowardsTarget(Vector3 targetPosition)
    {
        Vector3 direction = (targetPosition - transform.position).normalized;
        direction.y = 0;

        if (direction.sqrMagnitude > 0.01f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                targetRotation,
                ROTATION_SPEED * (float)TimeManager.TickDelta
            );
        }
    }

    #endregion

    #region Detection

    private void DetectNearbyPlayers()
    {
        if (!GameStateGate.CanProcessAI())
        {
            ClearTarget();
            return;
        }

        if (_data == null)
        {
            LogDebug("DetectNearbyPlayers: _data가 null입니다!");
            return;
        }

        // Fishnet: 기본 Physics.OverlapSphereNonAlloc 사용
        int count = Physics.OverlapSphereNonAlloc(
            transform.position,
            _data.DetectionRange,
            _detectedColliders,
            _playerLayer
        );

        // [Fix] 스폰 위치에서 너무 멀어지면(복귀 중) 새로운 타겟 감지 금지
        // 복귀가 우선이므로 플레이어가 근처에 있어도 무시함
        float distFromSpawn = Vector3.Distance(transform.position, SpawnPosition);
        if (_data != null && distFromSpawn > _data.ChaseRange)
        {
            // 이미 타겟이 있다면 ChaseState에서 거리 체크하여 해제할 것이므로 여기선 신규 감지만 막음
            return;
        }

        NetworkConnection closestConnection = null;
        float closestDistance = float.MaxValue;
        PlayerCombat closestCombat = null;
        Transform closestTransform = null;

        for (int i = 0; i < count; i++)
        {
            Collider col = _detectedColliders[i];
            if (col == null) continue;

            PlayerCombat playerCombat = col.GetComponentInParent<PlayerCombat>();
            if (playerCombat == null) continue;

            NetworkObject netObj = playerCombat.GetComponent<NetworkObject>();
            if (!IsTargetableCombat(playerCombat, netObj)) continue;

            float distance = Vector3.Distance(transform.position, playerCombat.transform.position);
            LogDebug($"    → 유효한 플레이어! 거리: {distance:F2}");

            if (distance < closestDistance)
            {
                closestDistance = distance;
                closestConnection = netObj.Owner;
                closestCombat = playerCombat;
                closestTransform = playerCombat.transform;
            }
        }

        if (closestCombat != null)
        {
            SetTarget(closestCombat, closestConnection, closestTransform);

            if (CurrentState == MonsterState.Idle || CurrentState == MonsterState.Return)
            {
                // Detection Range 진입 시 Alert 상태 전환
                // Alert 종료 후 Chase 전환
                LogDebug($"DetectionRange 내 플레이어 감지! Alert 상태로 전환.");
                SetState(MonsterState.Alert);
            }
        }
        else
        {
            if (CurrentState == MonsterState.Idle || CurrentState == MonsterState.Return)
            {
                ClearTarget();
            }
        }
    }

    private void UpdateTargetTransform()
    {
        if (_targetCombat != null)
        {
            NetworkObject targetNetworkObject = _targetCombat.GetComponent<NetworkObject>();
            if (!IsTargetableCombat(_targetCombat, targetNetworkObject))
            {
                ClearTarget();
                return;
            }

            TargetConnection = targetNetworkObject.Owner;
            _targetTransform = _targetCombat.transform;
            return;
        }

        if (TargetConnection == null)
        {
            _targetTransform = null;
            return;
        }

        PlayerCombat combat = ResolveCombatFromConnection(TargetConnection);
        NetworkObject combatNetworkObject = combat != null
            ? combat.GetComponent<NetworkObject>()
            : null;
        if (IsTargetableCombat(combat, combatNetworkObject))
        {
            _targetCombat = combat;
            _targetTransform = combat.transform;
        }
        else
        {
            ClearTarget();
        }
    }

    #endregion

    #region Combat

    private void TryAttack()
    {
        if (!GameStateGate.CanProcessAI())
        {
            StopAIForGameState();
            return;
        }

        if (_data == null || _targetTransform == null) return;

        MobAttackPatternData attackPattern = GetPlannedAttackPattern();
        int attackAnimationIndex = attackPattern != null ? attackPattern.AnimationIndex : 0;
        float attackCooldown = attackPattern != null ? attackPattern.AttackCooldown : _data.AttackCooldown;

        _activeAttackPattern = attackPattern;

        if (_animationController != null)
        {
            _animationController.PlayAttack(attackAnimationIndex, attackCooldown);
        }

        _attackCooldownEndTime = Time.time + attackCooldown;
        _attackSequenceStep++;
        _isAttackActive = true;

        LogDebug($"공격 시작! 패턴: {attackPattern?.PatternName ?? "Default"}, 애니메이션 인덱스: {attackAnimationIndex}");
    }

    // Animation Controller에서 호출됨
    public void OnAnimationEvent_AttackHit()
    {
        // _attackDamageTime = 0;

        if (!GameStateGate.CanProcessCombat()) return;

        if (!_isAttackActive) return;

        if (_data == null || _targetTransform == null)
        {
            return;
        }

        UpdateTargetTransform();
        if (_targetTransform == null)
        {
            return;
        }

        MobAttackPatternData attackPattern = _activeAttackPattern;
        float attackRange = attackPattern != null ? attackPattern.AttackRange : _data.AttackRange;
        float attackDamage = attackPattern != null ? attackPattern.AttackDamage : _data.AttackDamage;

        float distanceToTarget = Vector3.Distance(transform.position, _targetTransform.position);
        if (distanceToTarget > attackRange * 1.2f)
        {
            LogDebug("데미지 적용 시점에 타겟이 공격 범위 밖으로 이탈함.");
            return;
        }

        IDamageable damageable = _targetTransform.GetComponent<IDamageable>();
        if (damageable != null && damageable.IsAlive)
        {
            // 몹 → 타겟 방향에서 타겟 표면 위치 계산
            Vector3 directionToMob = (transform.position - _targetTransform.position).normalized;
            Vector3 hitPosition = _targetTransform.position + directionToMob * 0.3f + Vector3.up * 1f;

            damageable.TakeDamage(attackDamage, null, hitPosition);
            LogDebug($"데미지 적용! {attackDamage} 데미지.");
        }
    }

    private MobAttackPatternData GetPlannedAttackPattern()
    {
        if (_data == null || _data.AttackPatternCount == 0)
        {
            return null;
        }

        return _data.GetAttackPatternForSequenceStep(_attackSequenceStep);
    }

    private float GetCurrentAttackRange()
    {
        if (_data == null)
        {
            return 0f;
        }

        if (_isAttackActive && _activeAttackPattern != null)
        {
            return _activeAttackPattern.AttackRange;
        }

        MobAttackPatternData plannedAttackPattern = GetPlannedAttackPattern();
        return plannedAttackPattern != null ? plannedAttackPattern.AttackRange : _data.AttackRange;
    }

    private void ResetAttackCycle(bool resetSequence)
    {
        _isAttackActive = false;
        _activeAttackPattern = null;

        if (resetSequence)
        {
            _attackSequenceStep = 0;
        }
    }

    private void StopAIForGameState()
    {
        StopNavMeshAgent();
        ClearTarget();
        ResetAttackCycle(resetSequence: true);

        if (CurrentState != MonsterState.Idle && CurrentState != MonsterState.Dead)
        {
            CurrentState = MonsterState.Idle;
        }
    }

    #endregion

    #region Helper Methods

    private bool HasTrackedTarget()
    {
        return _targetCombat != null || TargetConnection != null;
    }

    private void ClearTarget()
    {
        TargetConnection = null;
        _targetCombat = null;
        _targetTransform = null;
    }

    private void SetTarget(PlayerCombat targetCombat, NetworkConnection targetConnection, Transform targetTransform = null)
    {
        _targetCombat = targetCombat;
        TargetConnection = targetConnection;
        _targetTransform = targetTransform != null
            ? targetTransform
            : targetCombat != null
                ? targetCombat.transform
                : targetConnection?.FirstObject != null
                    ? targetConnection.FirstObject.transform
                    : null;
    }

    private static PlayerCombat ResolveCombatFromConnection(NetworkConnection connection)
    {
        if (connection?.FirstObject == null)
        {
            return null;
        }

        return connection.FirstObject.GetComponent<PlayerCombat>();
    }

    private static bool IsTargetableCombat(PlayerCombat playerCombat, NetworkObject networkObject)
    {
        if (playerCombat == null ||
            !playerCombat.IsAlive ||
            playerCombat.IsCardStealthActive ||
            networkObject == null ||
            !networkObject.IsSpawned)
        {
            return false;
        }

        return networkObject.Owner != null ||
               playerCombat.TryGetComponent<GamePlayTestBotPlayer>(out _) ||
               playerCombat.TryGetComponent<BotParticipant>(out _);
    }

    #endregion

    #region Public Methods

    public void SetSpawnPosition(Vector3 position)
    {
        if (!IsServerInitialized) return;
        SpawnPosition = position;
    }

    #endregion

    #region Debug

    private void LogDebug(string message)
    {
        if (_enableDebugLogs)
        {
            Debug.Log($"[MobAI] {gameObject.name}: {message}");
        }
    }

    #endregion

    #region Gizmos

    private void OnDrawGizmos()
    {
        if (!_alwaysShowGizmos) return;
        DrawGizmos(0.3f);
    }

    private void OnDrawGizmosSelected()
    {
        DrawGizmos(1f);
    }

    private void DrawGizmos(float alpha)
    {
        if (_data == null) return;

        Vector3 pos = transform.position;

        Gizmos.color = new Color(1f, 0f, 0f, alpha);
        Gizmos.DrawWireSphere(pos, _data.AttackRange);

        Gizmos.color = new Color(0f, 1f, 0f, alpha);
        Gizmos.DrawWireSphere(pos, _data.DetectionRange);

        Gizmos.color = new Color(1f, 1f, 0f, alpha);
        Gizmos.DrawWireSphere(pos, _data.ChaseRange);

        if (Application.isPlaying && SpawnPosition != Vector3.zero)
        {
            Gizmos.color = new Color(0f, 0.5f, 1f, alpha);
            Gizmos.DrawLine(pos, SpawnPosition);
            Gizmos.DrawWireSphere(SpawnPosition, 0.5f);
        }

#if UNITY_EDITOR
        if (Application.isPlaying)
        {
            string stateText = CurrentState.ToString();
            UnityEditor.Handles.Label(pos + Vector3.up * 2.5f, $"{_data.MobName}\n[{stateText}]");
        }
#endif
    }

    #endregion
}
