using FishNet;
using FishNet.Object;
using UnityEngine;

/// <summary>
/// 정지형 터렛의 서버 권한 감지, 조준, 발사 로직을 관리합니다.
/// 체력/피해/오버헤드 UI는 기존 MobCombat과 MobOverheadUI를 재사용합니다.
/// </summary>
[DisallowMultipleComponent]
public class TurretAI : NetworkBehaviour
{
    #region Constants

    private const int MAX_PLAYERS_DETECTED = 16;
    private const float FULL_CIRCLE_ANGLE = 359f;
    private const float MIN_DIRECTION_SQR_MAGNITUDE = 0.0001f;
    private const string LAYER_PLAYER = "Player";
    private const string LAYER_WALL = "Wall";
    private const string LAYER_MAP_OBJECT = "MapObject";
    private const string LAYER_LOOT_BOX = "LootBox";
    private const string LAYER_GROUND = "Ground";

    #endregion

    #region Serialized Fields

    [Header("조준")]
    [Tooltip("터렛이 회전할 루트입니다. 비워두면 터렛 루트 Transform을 회전합니다.")]
    [SerializeField] private Transform _rotationRoot;

    [Tooltip("발사체가 생성될 총구 위치입니다. 비워두면 터렛 루트 기준 위치를 사용합니다.")]
    [SerializeField] private Transform _muzzlePoint;

    [Tooltip("초당 회전 각도입니다.")]
    [SerializeField] [Min(1f)] private float _turnSpeedDegrees = 120f;

    [Tooltip("터렛 전방 기준 감지 시야각입니다. 360이면 전방 제한 없이 감지합니다.")]
    [SerializeField] [Range(1f, 360f)] private float _visionAngle = 360f;

    [Tooltip("현재 조준 방향과 타겟 방향의 각도가 이 값 이하일 때만 발사합니다.")]
    [SerializeField] [Range(0.1f, 45f)] private float _fireAngleTolerance = 6f;

    [Header("감지")]
    [Tooltip("플레이어 감지 레이어입니다. 비워두면 Player 레이어를 사용합니다.")]
    [SerializeField] private LayerMask _playerLayer;

    [Tooltip("플레이어 감지 주기입니다.")]
    [SerializeField] [Min(0.02f)] private float _detectionInterval = 0.15f;

    [Tooltip("시야를 막는 장애물 레이어입니다. 비워두면 Wall, MapObject, LootBox를 사용합니다.")]
    [SerializeField] private LayerMask _obstacleLayers;

    [Tooltip("라인 오브 사이트 판정 시 타겟 위치에 더할 높이입니다.")]
    [SerializeField] [Min(0f)] private float _targetSampleHeight = 0.9f;

    [Header("발사체")]
    [Tooltip("터렛이 발사할 Projectile 프리팹입니다.")]
    [SerializeField] private GameObject _projectilePrefab;

    [Tooltip("발사체 속도입니다.")]
    [SerializeField] [Min(0.01f)] private float _projectileSpeed = 16f;

    [Tooltip("발사체 충돌 레이어입니다. 비워두면 Player, Wall, MapObject, LootBox, Ground를 사용합니다.")]
    [SerializeField] private LayerMask _projectileCollisionLayers;

    [Tooltip("발사체 피해 레이어입니다. 비워두면 Player를 사용합니다.")]
    [SerializeField] private LayerMask _projectileDamageLayers;

    [Tooltip("총구 Transform이 없을 때 사용할 발사 높이입니다.")]
    [SerializeField] [Min(0f)] private float _muzzleHeightFallback = 1.1f;

    [Tooltip("발사체가 터렛 자신의 Collider에 닿지 않도록 총구 전방으로 밀어낼 거리입니다.")]
    [SerializeField] [Min(0f)] private float _muzzleForwardOffset = 0.35f;

    [Header("발사 연출")]
    [Tooltip("발사 시 총구 위치에 생성할 선택 연출 프리팹입니다.")]
    [SerializeField] private GameObject _fireEffectPrefab;

    [Tooltip("발사 연출 자동 제거 시간입니다.")]
    [SerializeField] [Min(0.01f)] private float _fireEffectLifetime = 1f;

    [Header("파괴 연출")]
    [Tooltip("파괴 시 아래로 숙일 앞부분 Transform입니다. 비워두면 회전 루트를 사용합니다.")]
    [SerializeField] private Transform _deathTiltRoot;

    [Tooltip("파괴 시 앞부분에 더할 로컬 회전값입니다. X축 양수는 일반적으로 앞부분을 아래로 숙입니다.")]
    [SerializeField] private Vector3 _deathTiltLocalEuler = new(55f, 0f, 0f);

    [Tooltip("파괴 연출이 완료되는 시간입니다.")]
    [SerializeField] [Min(0.01f)] private float _deathTiltDuration = 0.45f;

    [Tooltip("파괴 연출 보간 커브입니다.")]
    [SerializeField] private AnimationCurve _deathTiltCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Header("디버그")]
    [Tooltip("터렛 AI 디버그 로그 출력 여부입니다.")]
    [SerializeField] private bool _enableDebugLogs = false;

    #endregion

    #region Private Fields

    private MobCombat _combat;
    private MobData _data;
    private Collider[] _detectedColliders;
    private PlayerCombat _targetCombat;
    private Transform _targetTransform;
    private float _nextDetectionTime;
    private float _nextFireTime;
    private Quaternion _aliveTiltLocalRotation;
    private Quaternion _deathTiltStartRotation;
    private Quaternion _deathTiltTargetRotation;
    private float _deathTiltStartTime;
    private bool _hasDeathTiltPose;
    private bool _isDeathTiltAnimating;
    private bool _lastDeathVisualState;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        EnsureVisionRevealAgent();
    }

    private void Update()
    {
        UpdateDeathTiltAnimation();
    }

    #endregion

    #region Fish-Net Lifecycle

    public override void OnStartServer()
    {
        base.OnStartServer();

        InitializeReferences();
        _combat?.SetRespawnEnabled(false);
        _detectedColliders = new Collider[MAX_PLAYERS_DETECTED];
        _nextDetectionTime = 0f;
        _nextFireTime = 0f;

        if (TimeManager != null)
        {
            TimeManager.OnTick += OnTick;
        }
    }

    public override void OnStartClient()
    {
        base.OnStartClient();

        InitializeReferences();
        InitializeDeathTiltVisual();
        EnsureVisionRevealAgent();
    }

    public override void OnStopClient()
    {
        base.OnStopClient();

        UnsubscribeDeathStateChanged();
    }

    public override void OnStopServer()
    {
        base.OnStopServer();

        if (TimeManager != null)
        {
            TimeManager.OnTick -= OnTick;
        }
    }

    #endregion

    #region Initialization

    private void InitializeReferences()
    {
        _combat = GetComponent<MobCombat>();
        _data = _combat != null ? _combat.GetMobData() : null;

        if (_rotationRoot == null)
        {
            _rotationRoot = transform;
        }

        if (_deathTiltRoot == null)
        {
            _deathTiltRoot = _rotationRoot != null ? _rotationRoot : transform;
        }
    }

    private void EnsureVisionRevealAgent()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        // 서버 전용 프로세스에서는 렌더러 제어가 필요 없으므로 로컬 클라이언트가 있는 경우에만 시야 대상을 생성합니다.
        if (InstanceFinder.NetworkManager != null && !InstanceFinder.NetworkManager.IsClientStarted)
        {
            return;
        }

        FOVRevealAgent.Ensure(gameObject, FOVRevealMode.WholeObjectVisibility);
    }

    #endregion

    #region Death Visuals

    private void InitializeDeathTiltVisual()
    {
        if (_deathTiltRoot == null || _combat == null)
        {
            return;
        }

        _aliveTiltLocalRotation = _deathTiltRoot.localRotation;
        _hasDeathTiltPose = true;

        SubscribeDeathStateChanged();
        ApplyInitialDeathVisualState();
    }

    private void SubscribeDeathStateChanged()
    {
        if (_combat == null)
        {
            return;
        }

        _combat.IsDead.OnChange -= OnDeathStateChanged;
        _combat.IsDead.OnChange += OnDeathStateChanged;
    }

    private void UnsubscribeDeathStateChanged()
    {
        if (_combat == null)
        {
            return;
        }

        _combat.IsDead.OnChange -= OnDeathStateChanged;
    }

    private void ApplyInitialDeathVisualState()
    {
        _lastDeathVisualState = _combat != null && _combat.IsDead.Value;

        if (_lastDeathVisualState)
        {
            SnapToDeathTiltPose();
            return;
        }

        ResetDeathTiltPoseImmediate();
    }

    private void OnDeathStateChanged(bool previous, bool next, bool asServer)
    {
        if (!_hasDeathTiltPose || next == _lastDeathVisualState)
        {
            return;
        }

        _lastDeathVisualState = next;

        if (next)
        {
            BeginDeathTilt();
            return;
        }

        BeginDeathTiltReset();
    }

    private void BeginDeathTilt()
    {
        if (_deathTiltRoot == null)
        {
            return;
        }

        _deathTiltStartRotation = _deathTiltRoot.localRotation;
        _deathTiltTargetRotation = CreateDeathTiltTargetRotation(_deathTiltStartRotation);
        _deathTiltStartTime = Time.time;
        _isDeathTiltAnimating = true;
    }

    private void BeginDeathTiltReset()
    {
        if (_deathTiltRoot == null)
        {
            return;
        }

        _deathTiltStartRotation = _deathTiltRoot.localRotation;
        _deathTiltTargetRotation = _aliveTiltLocalRotation;
        _deathTiltStartTime = Time.time;
        _isDeathTiltAnimating = true;
    }

    private void UpdateDeathTiltAnimation()
    {
        if (!_isDeathTiltAnimating || _deathTiltRoot == null)
        {
            return;
        }

        float duration = Mathf.Max(_deathTiltDuration, 0.01f);
        float normalizedTime = Mathf.Clamp01((Time.time - _deathTiltStartTime) / duration);
        float easedTime = _deathTiltCurve != null
            ? Mathf.Clamp01(_deathTiltCurve.Evaluate(normalizedTime))
            : Mathf.SmoothStep(0f, 1f, normalizedTime);

        _deathTiltRoot.localRotation = Quaternion.Slerp(
            _deathTiltStartRotation,
            _deathTiltTargetRotation,
            easedTime);

        if (normalizedTime < 1f)
        {
            return;
        }

        _deathTiltRoot.localRotation = _deathTiltTargetRotation;
        _isDeathTiltAnimating = false;
    }

    private void SnapToDeathTiltPose()
    {
        if (_deathTiltRoot == null)
        {
            return;
        }

        _deathTiltRoot.localRotation = CreateDeathTiltTargetRotation(_aliveTiltLocalRotation);
        _isDeathTiltAnimating = false;
    }

    private void ResetDeathTiltPoseImmediate()
    {
        if (_deathTiltRoot == null)
        {
            return;
        }

        _deathTiltRoot.localRotation = _aliveTiltLocalRotation;
        _isDeathTiltAnimating = false;
    }

    private Quaternion CreateDeathTiltTargetRotation(Quaternion baseRotation)
    {
        return baseRotation * Quaternion.Euler(_deathTiltLocalEuler);
    }

    #endregion

    #region Server Tick

    private void OnTick()
    {
        if (!IsServerInitialized)
        {
            return;
        }

        if (_combat == null || !_combat.IsAlive)
        {
            ClearTarget();
            return;
        }

        if (!GameStateGate.CanProcessAI())
        {
            ClearTarget();
            return;
        }

        if (_data == null)
        {
            _data = _combat.GetMobData();
            if (_data == null)
            {
                return;
            }
        }

        float now = Time.time;
        if (now >= _nextDetectionTime)
        {
            DetectTarget();
            _nextDetectionTime = now + _detectionInterval;
        }

        if (!RefreshTarget())
        {
            return;
        }

        RotateTowardsTarget();
        TryFireAtTarget();
    }

    #endregion

    #region Detection

    private void DetectTarget()
    {
        int playerMask = ResolvePlayerLayerMask();
        if (playerMask == 0)
        {
            ClearTarget();
            return;
        }

        int hitCount = Physics.OverlapSphereNonAlloc(
            transform.position,
            GetDetectionRange(),
            _detectedColliders,
            playerMask,
            QueryTriggerInteraction.Ignore);

        PlayerCombat bestCombat = null;
        Transform bestTransform = null;
        float bestDistanceSqr = float.MaxValue;

        for (int i = 0; i < hitCount; i++)
        {
            Collider hitCollider = _detectedColliders[i];
            _detectedColliders[i] = null;

            if (hitCollider == null)
            {
                continue;
            }

            PlayerCombat candidateCombat = hitCollider.GetComponentInParent<PlayerCombat>();
            if (!IsTargetable(candidateCombat))
            {
                continue;
            }

            Vector3 targetPoint = GetTargetPoint(candidateCombat.transform);
            if (!CanSeeTargetPoint(targetPoint, requireVisionAngle: true))
            {
                continue;
            }

            float distanceSqr = GetFlatDistanceSqr(transform.position, candidateCombat.transform.position);
            if (distanceSqr >= bestDistanceSqr)
            {
                continue;
            }

            bestDistanceSqr = distanceSqr;
            bestCombat = candidateCombat;
            bestTransform = candidateCombat.transform;
        }

        _targetCombat = bestCombat;
        _targetTransform = bestTransform;

        if (_targetCombat != null)
        {
            LogDebug($"타겟 획득: {_targetCombat.name}");
        }
    }

    private bool RefreshTarget()
    {
        if (!IsTargetable(_targetCombat))
        {
            ClearTarget();
            return false;
        }

        _targetTransform = _targetCombat.transform;
        Vector3 targetPoint = GetTargetPoint(_targetTransform);
        if (!CanSeeTargetPoint(targetPoint, requireVisionAngle: false))
        {
            ClearTarget();
            return false;
        }

        return true;
    }

    private bool IsTargetable(PlayerCombat candidateCombat)
    {
        if (candidateCombat == null || !candidateCombat.IsAlive)
        {
            return false;
        }

        NetworkObject targetNetworkObject = candidateCombat.GetComponent<NetworkObject>();
        if (targetNetworkObject == null || !targetNetworkObject.IsSpawned)
        {
            return false;
        }

        float detectionRange = GetDetectionRange();
        return GetFlatDistanceSqr(transform.position, candidateCombat.transform.position) <= detectionRange * detectionRange;
    }

    private bool CanSeeTargetPoint(Vector3 targetPoint, bool requireVisionAngle)
    {
        Vector3 origin = GetSightOrigin();
        Vector3 flatOffset = targetPoint - origin;
        flatOffset.y = 0f;

        float detectionRange = GetDetectionRange();
        if (flatOffset.sqrMagnitude > detectionRange * detectionRange)
        {
            return false;
        }

        if (requireVisionAngle && !IsWithinVisionAngle(flatOffset))
        {
            return false;
        }

        return HasLineOfSight(origin, targetPoint);
    }

    private bool IsWithinVisionAngle(Vector3 flatOffset)
    {
        if (_visionAngle >= FULL_CIRCLE_ANGLE || flatOffset.sqrMagnitude <= MIN_DIRECTION_SQR_MAGNITUDE)
        {
            return true;
        }

        Vector3 forward = GetFlatForward(_rotationRoot != null ? _rotationRoot.forward : transform.forward);
        if (forward.sqrMagnitude <= MIN_DIRECTION_SQR_MAGNITUDE)
        {
            forward = Vector3.forward;
        }

        float halfAngle = _visionAngle * 0.5f;
        return Vector3.Angle(forward, flatOffset.normalized) <= halfAngle;
    }

    private bool HasLineOfSight(Vector3 origin, Vector3 targetPoint)
    {
        int obstacleMask = ResolveObstacleLayerMask();
        if (obstacleMask == 0)
        {
            return true;
        }

        Vector3 direction = targetPoint - origin;
        float distance = direction.magnitude;
        if (distance <= 0.001f)
        {
            return true;
        }

        return !Physics.Raycast(
            origin,
            direction / distance,
            distance,
            obstacleMask,
            QueryTriggerInteraction.Ignore);
    }

    #endregion

    #region Aiming & Fire

    private void RotateTowardsTarget()
    {
        if (_rotationRoot == null || _targetTransform == null)
        {
            return;
        }

        Vector3 targetDirection = GetFlatDirectionTo(GetTargetPoint(_targetTransform), _rotationRoot.position);
        if (targetDirection.sqrMagnitude <= MIN_DIRECTION_SQR_MAGNITUDE)
        {
            return;
        }

        Quaternion targetRotation = Quaternion.LookRotation(targetDirection);
        float step = _turnSpeedDegrees * (float)TimeManager.TickDelta;
        _rotationRoot.rotation = Quaternion.RotateTowards(_rotationRoot.rotation, targetRotation, step);
    }

    private void TryFireAtTarget()
    {
        if (!GameStateGate.CanProcessCombat())
        {
            return;
        }

        if (Time.time < _nextFireTime || _targetTransform == null)
        {
            return;
        }

        Vector3 fireDirection = GetFireDirection();
        if (fireDirection.sqrMagnitude <= MIN_DIRECTION_SQR_MAGNITUDE)
        {
            return;
        }

        Vector3 desiredDirection = GetFlatDirectionTo(GetTargetPoint(_targetTransform), GetMuzzlePosition(fireDirection));
        if (desiredDirection.sqrMagnitude <= MIN_DIRECTION_SQR_MAGNITUDE)
        {
            return;
        }

        float angle = Vector3.Angle(fireDirection, desiredDirection);
        if (angle > _fireAngleTolerance)
        {
            return;
        }

        if (!HasLineOfSight(GetSightOrigin(), GetTargetPoint(_targetTransform)))
        {
            ClearTarget();
            return;
        }

        if (!SpawnProjectile(fireDirection))
        {
            return;
        }

        _nextFireTime = Time.time + GetAttackCooldown();
    }

    private bool SpawnProjectile(Vector3 fireDirection)
    {
        if (_projectilePrefab == null)
        {
            LogDebug("ProjectilePrefab이 없어 발사할 수 없습니다.");
            return false;
        }

        Vector3 spawnPosition = GetMuzzlePosition(fireDirection);
        Quaternion spawnRotation = Quaternion.LookRotation(fireDirection);

        if (!TryGetProjectileInstance(spawnPosition, spawnRotation, out NetworkObject projectileNetworkObject, out Projectile projectile))
        {
            return false;
        }

        projectile.Initialize(
            fireDirection,
            _projectileSpeed,
            GetAttackDamage(),
            null,
            GetAttackRange(),
            ResolveProjectileCollisionLayerMask(),
            ResolveProjectileDamageLayerMask(),
            allowOwnerlessDamage: true,
            canPierce: false,
            canRicochet: false,
            sourcePrefab: _projectilePrefab);

        ServerManager.Spawn(projectileNetworkObject, null);
        RPC_PlayFireFeedback(spawnPosition, spawnRotation);
        return true;
    }

    private bool TryGetProjectileInstance(
        Vector3 position,
        Quaternion rotation,
        out NetworkObject networkObject,
        out Projectile projectile)
    {
        networkObject = null;
        projectile = null;

        if (InstanceFinder.NetworkManager != null)
        {
            networkObject = InstanceFinder.NetworkManager.GetPooledInstantiated(
                _projectilePrefab,
                position,
                rotation,
                asServer: true);
        }

        GameObject fallbackObject = null;
        if (networkObject == null)
        {
            fallbackObject = Instantiate(_projectilePrefab, position, rotation);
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
            ReturnUnspawnedProjectile(networkObject);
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
            InstanceFinder.NetworkManager.StorePooledInstantiated(networkObject, asServer: true);
            return;
        }

        Destroy(networkObject.gameObject);
    }

    [ObserversRpc]
    private void RPC_PlayFireFeedback(Vector3 position, Quaternion rotation)
    {
        if (_fireEffectPrefab == null)
        {
            return;
        }

        GameObject effect = Instantiate(_fireEffectPrefab, position, rotation);
        FOVRevealAgent.Ensure(effect, FOVRevealMode.WholeObjectVisibility);
        Destroy(effect, _fireEffectLifetime);
    }

    #endregion

    #region Value Helpers

    private float GetDetectionRange()
    {
        return _data != null ? Mathf.Max(_data.DetectionRange, 0f) : 0f;
    }

    private float GetAttackRange()
    {
        return _data != null ? Mathf.Max(_data.AttackRange, 0.1f) : 0.1f;
    }

    private float GetAttackDamage()
    {
        return _data != null ? Mathf.Max(_data.AttackDamage, 0f) : 0f;
    }

    private float GetAttackCooldown()
    {
        return _data != null ? Mathf.Max(_data.AttackCooldown, 0.01f) : 1f;
    }

    private Vector3 GetSightOrigin()
    {
        if (_muzzlePoint != null)
        {
            return _muzzlePoint.position;
        }

        return transform.position + Vector3.up * _muzzleHeightFallback;
    }

    private Vector3 GetTargetPoint(Transform target)
    {
        return target != null
            ? target.position + Vector3.up * _targetSampleHeight
            : transform.position;
    }

    private Vector3 GetMuzzlePosition(Vector3 fireDirection)
    {
        Vector3 basePosition = _muzzlePoint != null
            ? _muzzlePoint.position
            : transform.position + Vector3.up * _muzzleHeightFallback;

        return basePosition + fireDirection.normalized * _muzzleForwardOffset;
    }

    private Vector3 GetFireDirection()
    {
        Transform forwardSource = _muzzlePoint != null ? _muzzlePoint : _rotationRoot;
        Vector3 forward = forwardSource != null ? forwardSource.forward : transform.forward;
        forward = GetFlatForward(forward);

        return forward.sqrMagnitude > MIN_DIRECTION_SQR_MAGNITUDE
            ? forward.normalized
            : Vector3.forward;
    }

    private static Vector3 GetFlatDirectionTo(Vector3 targetPoint, Vector3 origin)
    {
        Vector3 direction = targetPoint - origin;
        direction.y = 0f;
        return direction.sqrMagnitude > MIN_DIRECTION_SQR_MAGNITUDE
            ? direction.normalized
            : Vector3.zero;
    }

    private static Vector3 GetFlatForward(Vector3 forward)
    {
        forward.y = 0f;
        return forward.sqrMagnitude > MIN_DIRECTION_SQR_MAGNITUDE
            ? forward.normalized
            : Vector3.zero;
    }

    private static float GetFlatDistanceSqr(Vector3 a, Vector3 b)
    {
        Vector3 offset = a - b;
        offset.y = 0f;
        return offset.sqrMagnitude;
    }

    #endregion

    #region Layer Helpers

    private int ResolvePlayerLayerMask()
    {
        return _playerLayer.value != 0
            ? _playerLayer.value
            : LayerMask.GetMask(LAYER_PLAYER);
    }

    private int ResolveObstacleLayerMask()
    {
        return _obstacleLayers.value != 0
            ? _obstacleLayers.value
            : LayerMask.GetMask(LAYER_WALL, LAYER_MAP_OBJECT, LAYER_LOOT_BOX);
    }

    private int ResolveProjectileCollisionLayerMask()
    {
        int mask = _projectileCollisionLayers.value != 0
            ? _projectileCollisionLayers.value
            : LayerMask.GetMask(LAYER_PLAYER, LAYER_WALL, LAYER_MAP_OBJECT, LAYER_LOOT_BOX, LAYER_GROUND);

        int ownLayer = gameObject.layer;
        if (ownLayer >= 0)
        {
            mask &= ~(1 << ownLayer);
        }

        return mask;
    }

    private int ResolveProjectileDamageLayerMask()
    {
        return _projectileDamageLayers.value != 0
            ? _projectileDamageLayers.value
            : LayerMask.GetMask(LAYER_PLAYER);
    }

    #endregion

    #region Target Control

    private void ClearTarget()
    {
        _targetCombat = null;
        _targetTransform = null;
    }

    #endregion

    #region Debug

    private void LogDebug(string message)
    {
        if (_enableDebugLogs)
        {
            Debug.Log($"[TurretAI] {gameObject.name}: {message}");
        }
    }

    #endregion

    #region Gizmos

    private void OnDrawGizmosSelected()
    {
        MobCombat combat = _combat != null ? _combat : GetComponent<MobCombat>();
        MobData data = combat != null ? combat.GetMobData() : null;
        if (data == null)
        {
            return;
        }

        Vector3 position = transform.position;
        Gizmos.color = new Color(1f, 0.35f, 0f, 0.35f);
        Gizmos.DrawWireSphere(position, data.DetectionRange);

        Gizmos.color = new Color(1f, 0f, 0f, 0.35f);
        Gizmos.DrawWireSphere(position, data.AttackRange);
    }

    #endregion
}
