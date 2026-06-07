using FishNet.Object;
using ProjectVoid.Bots.ML;
using ProjectVoid.Bots.Runtime;
using ProjectVoid.Practice;
using UnityEngine;
using System.Collections;

/// <summary>
/// FOV 시스템의 메인 컨트롤러. 플레이어에 부착되어 시야를 관리합니다.
/// </summary>
[ExecuteAlways]
public class FOVController : NetworkBehaviour
{
    #region Constants

    private const float CIRCULAR_ANGLE = 360f;
    private const float ANGLE_THRESHOLD = 359f;
    private const int MAX_SHADER_HIT_DISTANCE_COUNT = 181;
    private const int INITIAL_VISION_EVALUATION_FRAMES = 8;
    private const int OWNERLESS_SERVER_BOT_TEAM_MASK = 1 << 30;

    #endregion

    #region Serialized Fields

    [Header("시야 범위")]
    [SerializeField] private float _baseViewRange = 10f;

    [Header("성능")]
    [Range(60, 180)]
    [SerializeField] private int _rayCount = 120;

    [Header("시야 재계산 최적화")]
    [Range(5f, 60f)]
    [SerializeField] private float _maxFovRebuildRate = 45f;
    [Tooltip("조준 부채꼴 시야는 방향 변화가 바로 보이므로 더 높은 빈도로 갱신합니다.")]
    [Range(30f, 120f)]
    [SerializeField] private float _aimFovRebuildRate = 90f;
    [Min(0f)]
    [SerializeField] private float _positionRebuildThreshold = 0.03f;
    [Range(0.1f, 10f)]
    [SerializeField] private float _forwardRebuildAngleThreshold = 0.35f;
    [Tooltip("조준 중 방향 변화 재계산 임계값입니다. 낮을수록 회전이 더 부드럽지만 레이캐스트가 늘어납니다.")]
    [Range(0.05f, 2f)]
    [SerializeField] private float _aimForwardRebuildAngleThreshold = 0.12f;

    [Header("조준 시야 회전")]
    [Tooltip("이동/일반 상태의 시야 방향 보간 속도입니다.")]
    [Range(1f, 120f)]
    [SerializeField] private float _forwardFollowSpeed = 28f;
    [Tooltip("조준 중 부채꼴 시야 방향 보간 속도입니다.")]
    [Range(1f, 180f)]
    [SerializeField] private float _aimForwardFollowSpeed = 70f;

    [Header("시각 효과")]
    [SerializeField] private bool _enableSoftEdge = true;

    [Tooltip("시야 경계에서 어둠으로 넘어가는 월드 단위 폭입니다.")]
    [Range(0.5f, 5.0f)]
    [SerializeField] private float _edgeSoftness = 2.6f;

    [Range(0.1f, 5.0f)]
    [SerializeField] private float _falloffExp = 1.8f;

    [Tooltip("중심에서 이 비율 이후부터 거리 기반 어둠 페이드를 시작합니다. 높을수록 시야 내부 원색을 더 보존합니다.")]
    [Range(0.45f, 0.95f)]
    [SerializeField] private float _distanceFadeStart = 0.72f;

    [Tooltip("부채꼴 좌우 경계의 부드러운 페이드 폭입니다.")]
    [Range(0.05f, 0.5f)]
    [SerializeField] private float _sideFadeWidth = 0.42f;

    [Tooltip("벽/문 모서리처럼 레이 거리 차이가 큰 구간을 더 부드럽게 보정합니다.")]
    [SerializeField] private bool _enableEdgeRefinement = true;
    [Range(0.2f, 4f)]
    [SerializeField] private float _edgeRefinementDistanceThreshold = 1.0f;
    [Range(1, 4)]
    [SerializeField] private int _edgeRefinementIterations = 3;

    [Range(0.1f, 0.5f)]
    [SerializeField] private float _transitionDuration = 0.25f;

    [Header("장애물 감지")]
    [SerializeField] private LayerMask _obstacleLayers;

    [Header("재질")]
    [SerializeField] private Material _fovMaterial;

    [Header("시야 표현 높이")]
    [Range(0.5f, 5.0f)]
    [SerializeField] private float _fovHeight = 2.5f;

    [Header("장애물 판정 높이")]
    [Tooltip("벽 뒤가 밝아지는 현상을 막기 위해 실제 시야 차폐 판정에 사용할 높이입니다.")]
    [Range(0.1f, 6.0f)]
    [SerializeField] private float _obstacleSampleHeight = 0.9f;

    [Header("컴포넌트 참조")]
    [SerializeField] private PlayerAimController _aimController;
    [SerializeField] private NetworkedWeapon _weapon;
    [SerializeField] private PlayerInputHandler _inputHandler;
    [SerializeField] private PlayerInventory _inventory;

    [Header("로컬 플레이어 시야")]
    [Range(1f, 5f)]
    [SerializeField] private float _localPlayerViewRange = 2.5f;

    #endregion

    #region Properties

    public static FOVController LocalInstance { get; private set; }
    public float CurrentRange => _currentRange;
    public float CurrentAngle => _currentAngle;
    public LayerMask ObstacleLayers => _obstacleLayers;
    public FOVStateSnapshot StateSnapshot => _stateSnapshot;

    #endregion

    #region Private Fields

    private FOVMeshGenerator _meshGenerator;
    private FOVCalculator _calculator;
    private VisionSource _localVisionSource;
    private readonly FOVStateSnapshot _stateSnapshot = new();
    private float _currentRange;
    private float _currentAngle;
    private bool _isTransitioning;
    private Vector3 _smoothedForward;
    private readonly float[] _shaderHitDistances = new float[MAX_SHADER_HIT_DISTANCE_COUNT];
    private readonly float[] _rayMaxDistances = new float[MAX_SHADER_HIT_DISTANCE_COUNT];
    private readonly float[] _localHitDistances = new float[MAX_SHADER_HIT_DISTANCE_COUNT];
    private readonly float[] _aimHitDistances = new float[MAX_SHADER_HIT_DISTANCE_COUNT];
    private readonly float[] _compositeHitDistances = new float[MAX_SHADER_HIT_DISTANCE_COUNT];
    private readonly float[] _localRayMaxDistances = new float[MAX_SHADER_HIT_DISTANCE_COUNT];
    private readonly float[] _aimRayMaxDistances = new float[MAX_SHADER_HIT_DISTANCE_COUNT];
    private Camera _cachedMainCamera;
    private Vector3 _lastFovOrigin;
    private Vector3 _lastFovForward = Vector3.forward;
    private float _lastFovRange;
    private float _lastFovAngle = CIRCULAR_ANGLE;
    private float _nextFovRebuildTime;
    private bool _hasFovSnapshot;
    private bool? _cachedOwnerlessServerBotVisionAllowed;
    private Coroutine _initialVisionEvaluationCoroutine;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        if (_aimController == null) _aimController = GetComponent<PlayerAimController>();
        if (_weapon == null) _weapon = GetComponent<NetworkedWeapon>();
        if (_inputHandler == null) _inputHandler = GetComponent<PlayerInputHandler>();
        if (_inventory == null) _inventory = GetComponent<PlayerInventory>();

        _smoothedForward = transform.forward;
        if (_smoothedForward == Vector3.zero) _smoothedForward = Vector3.forward;
        _currentRange = _baseViewRange > 0 ? _baseViewRange : 15f;
        _currentAngle = CIRCULAR_ANGLE;
    }

    private void OnDestroy()
    {
        DeactivateLocalVisionSource();
        DestroyLocalRenderingResources();

        if (LocalInstance == this || IsOwner)
        {
            ClearShaderProperties();
        }
    }

    private void LateUpdate()
    {
        if (!Application.isPlaying) return; // Don't run logic in Editor

        if (IsServerInitialized)
        {
            UpdateAuthoritativeVisionSource();
        }

        if (!IsOwner) return;

        UpdateSmoothedForward();
        DetermineFOVShape();
        if (ShouldRebuildFOVMesh(transform.position))
        {
            UpdateFOVMesh();
        }
    }

    private void UpdateSmoothedForward()
    {
        Vector3 desiredForward = ResolveDesiredFovForward();
        float followSpeed = IsAimingFovShape()
            ? _aimForwardFollowSpeed
            : _forwardFollowSpeed;
        float t = 1f - Mathf.Exp(-Mathf.Max(0.01f, followSpeed) * Time.deltaTime);

        if (_smoothedForward.sqrMagnitude <= 0.0001f)
        {
            _smoothedForward = desiredForward;
            return;
        }

        _smoothedForward = Vector3.Slerp(_smoothedForward, desiredForward, t).normalized;
    }

    private Vector3 ResolveDesiredFovForward()
    {
        if (!GameStateGate.CanProcessAim())
        {
            return ResolveFlatForward(transform.forward, Vector3.forward);
        }

        if (IsAimingFovShape())
        {
            if (IsOwner && _inputHandler != null)
            {
                Vector3 inputDirection = ResolveFlatForward(GetLocalFovAimDirection());
                if (inputDirection.sqrMagnitude > 0.0001f)
                {
                    return inputDirection;
                }
            }

            if (_aimController != null)
            {
                Vector3 syncedAimDirection = ResolveFlatForward(_aimController.AimDirection.Value);
                if (syncedAimDirection.sqrMagnitude > 0.0001f)
                {
                    return syncedAimDirection;
                }
            }
        }

        return ResolveFlatForward(transform.forward);
    }

    private Vector3 GetLocalFovAimDirection()
    {
        if (_inputHandler == null)
        {
            return Vector3.zero;
        }

        return IsLocalBallisticWeaponAiming()
            ? _inputHandler.GetBallisticAimDirection()
            : _inputHandler.GetAimDirection();
    }

    private bool IsAimingFovShape()
    {
        return _currentAngle < ANGLE_THRESHOLD ||
               (_aimController != null && _aimController.IsAiming.Value);
    }

    private void ConfigureCalculatorQuality()
    {
        _calculator?.ConfigureEdgeRefinement(
            _enableEdgeRefinement,
            _edgeRefinementDistanceThreshold,
            _edgeRefinementIterations);
    }

    private static Vector3 ResolveFlatForward(Vector3 forward)
    {
        return ResolveFlatForward(forward, Vector3.zero);
    }

    private static Vector3 ResolveFlatForward(Vector3 forward, Vector3 fallback)
    {
        forward.y = 0f;
        if (forward.sqrMagnitude <= 0.0001f)
        {
            fallback.y = 0f;
            return fallback.sqrMagnitude > 0.0001f ? fallback.normalized : Vector3.zero;
        }

        return forward.normalized;
    }



    #endregion

    #region Local Rendering Resources

    private bool InitializeLocalRenderingResources()
    {
        if (!CanUseLocalRendering())
        {
            return false;
        }

        if (_meshGenerator == null)
        {
            _meshGenerator = new FOVMeshGenerator(this);
            _meshGenerator.Initialize();
        }

        if (_calculator == null)
        {
            _calculator = new FOVCalculator();
            _calculator.Initialize(_obstacleLayers);
        }

        ConfigureCalculatorQuality();
        return true;
    }

    private void DestroyLocalRenderingResources()
    {
        _meshGenerator?.Destroy();
        _meshGenerator = null;
        _calculator = null;
    }

    private bool CanUseLocalRendering()
    {
        return Application.isPlaying &&
               IsOwner &&
               !Application.isBatchMode &&
               UnityEngine.SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
    }

    private void ClearShaderProperties()
    {
        if (Application.isBatchMode ||
            UnityEngine.SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            return;
        }

        Shader.SetGlobalFloat("_FOVEnabled", 0.0f);
        Shader.SetGlobalFloat("_FOVOcclusionRevealEnabled", 0.0f);
        Shader.SetGlobalFloat("_FOVHitDistanceCount", 0.0f);
    }

    #endregion

    #region Fishnet Lifecycle

    public override void OnStartClient()
    {
        base.OnStartClient();

        if (!IsOwner)
        {
            // Host 서버에서는 비소유 플레이어라도 서버 권한 VisionSource 갱신이 필요합니다.
            if (!IsServerInitialized)
            {
                enabled = false;
            }
            return;
        }
        
        // 로컬 인스턴스 설정
        if (LocalInstance != null && LocalInstance != this)
        {
            Debug.LogWarning("[FOVController] Multiple LocalInstances detected! Overwriting.");
        }
        LocalInstance = this;
        VisionManager.SetLocalTeamMaskForClient(VisionTeamUtility.GetTeamMaskForConnection(Owner));

        bool hasLocalRendering = InitializeLocalRenderingResources();

        // Re-affirm initial state
        _currentRange = _baseViewRange;
        _currentAngle = CIRCULAR_ANGLE;
        // _smoothedForward is already safe from Awake or LateUpdate, but sync with transform just in case
        _smoothedForward = transform.forward;
        if (_smoothedForward == Vector3.zero) _smoothedForward = Vector3.forward;

        if (hasLocalRendering)
        {
            UpdateFOVMesh();
            StartInitialVisionEvaluation();
        }
    }

    public override void OnStopClient()
    {
        base.OnStopClient();
        if (LocalInstance == this)
        {
            LocalInstance = null;
            DestroyLocalRenderingResources();
            ClearShaderProperties();
        }

        DeactivateLocalVisionSource();
    }

    #endregion

    #region FOV Shape

    private void DetermineFOVShape()
    {
        ResolveTargetFOVShape(out float targetRange, out float targetAngle);

        if (!_isTransitioning && NeedsTransition(targetRange, targetAngle))
        {
            StartCoroutine(TransitionFOV(targetRange, targetAngle));
        }
    }

    private void ResolveTargetFOVShape(out float targetRange, out float targetAngle)
    {
        bool isAiming = ResolveIsAimingForFOV();
        var weaponData = _weapon?.CurrentWeaponData;

        if (weaponData is GunData gunData)
        {
            if (isAiming)
            {
                targetRange = gunData.AimFOVRange;
                targetAngle = gunData.AimFOVAngle;
            }
            else
            {
                targetRange = gunData.CircularFOVRange;
                targetAngle = CIRCULAR_ANGLE;
            }
        }
        else if (weaponData is MeleeWeaponData meleeData)
        {
            targetRange = meleeData.CircularFOVRange;
            targetAngle = CIRCULAR_ANGLE;
        }
        else
        {
            targetRange = _baseViewRange;
            targetAngle = CIRCULAR_ANGLE;
        }

        PlayerCardSystem cardSystem = GetComponent<PlayerCardSystem>();
        if (cardSystem != null)
        {
            targetRange *= cardSystem.GetVisionRangeMultiplier();
        }

        PlayerItemEffectController itemEffectController = PlayerItemEffectController.GetOrAdd(gameObject);
        if (itemEffectController != null)
        {
            targetRange *= itemEffectController.GetVisionRangeMultiplier();
        }
    }

    private bool ResolveIsAimingForFOV()
    {
        if (!GameStateGate.CanProcessAim())
        {
            return false;
        }

        if (IsOwner && _inputHandler != null)
        {
            if (IsLocalBallisticWeaponAiming())
            {
                return true;
            }

            if (IsLocalBallisticWeaponEquipped())
            {
                return false;
            }

            UsableItemData selectedUsable = _inventory != null ? _inventory.GetSelectedUsableItemData() : null;
            if (selectedUsable != null && (selectedUsable.UsesReleaseAim || selectedUsable.IsSecurityCameraDeployable))
            {
                return false;
            }

            return _inputHandler.IsAimPressed();
        }

        return _aimController != null && _aimController.IsAiming.Value;
    }

    private bool IsLocalBallisticWeaponEquipped()
    {
        return _weapon != null &&
               _weapon.CurrentWeaponData is GunData gunData &&
               gunData.UseBallisticTrajectory;
    }

    private bool IsLocalBallisticWeaponAiming()
    {
        if (_inputHandler == null || !IsLocalBallisticWeaponEquipped())
        {
            return false;
        }

        UsableItemData selectedUsable = _inventory != null ? _inventory.GetSelectedUsableItemData() : null;
        if (selectedUsable != null && (selectedUsable.UsesReleaseAim || selectedUsable.IsSecurityCameraDeployable))
        {
            return false;
        }

        if (MobileUIManager.IsForceMobile || Application.isMobilePlatform)
        {
            return _inputHandler.IsAimPressed() &&
                   _inputHandler.TryGetMobileBallisticAimStrength(out _);
        }

        return _inputHandler.IsRawAttackHeld();
    }

    private bool NeedsTransition(float targetRange, float targetAngle)
    {
        return Mathf.Abs(_currentRange - targetRange) > 0.1f || Mathf.Abs(_currentAngle - targetAngle) > 1f;
    }

    private IEnumerator TransitionFOV(float targetRange, float targetAngle)
    {
        _isTransitioning = true;

        float startRange = _currentRange;
        float startAngle = _currentAngle;
        bool isFromCircular = startAngle >= ANGLE_THRESHOLD;
        bool isToCircular = targetAngle >= ANGLE_THRESHOLD;
        float halfDuration = _transitionDuration * 0.5f;

        if (isFromCircular && !isToCircular)
        {
            yield return AnimateRange(startRange, _localPlayerViewRange, halfDuration, CIRCULAR_ANGLE);
            _currentAngle = targetAngle;
            yield return AnimateRange(_localPlayerViewRange, targetRange, halfDuration, targetAngle);
        }
        else if (!isFromCircular && isToCircular)
        {
            // 부채꼴 형태를 유지하며 줄어들기 → 원형으로 전환 후 확대
            yield return AnimateRange(startRange, _localPlayerViewRange, halfDuration, startAngle);
            _currentAngle = CIRCULAR_ANGLE;
            yield return AnimateRange(_localPlayerViewRange, targetRange, halfDuration, CIRCULAR_ANGLE);
        }
        else
        {
            yield return AnimateTransition(startRange, targetRange, startAngle, targetAngle, _transitionDuration);
        }

        _currentRange = targetRange;
        _currentAngle = targetAngle;
        _isTransitioning = false;
    }

    private IEnumerator AnimateRange(float fromRange, float toRange, float duration, float fixedAngle)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / duration);
            _currentRange = Mathf.Lerp(fromRange, toRange, t);
            _currentAngle = fixedAngle;
            yield return null;
        }
    }

    private IEnumerator AnimateTransition(float fromRange, float toRange, float fromAngle, float toAngle, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / duration);
            _currentRange = Mathf.Lerp(fromRange, toRange, t);
            _currentAngle = Mathf.Lerp(fromAngle, toAngle, t);
            yield return null;
        }
    }

    #endregion

    #region Mesh Update

    private void UpdateFOVMesh()
    {
        if (_meshGenerator == null || _calculator == null) return;

        Vector3 origin = transform.position;
        Vector3 visualOrigin = origin + Vector3.up * _fovHeight;

        if (_currentAngle >= ANGLE_THRESHOLD)
        {
            float[] hitDistances = _calculator.CalculateCircularFOV(
                origin,
                _smoothedForward,
                _currentRange,
                _rayCount,
                _obstacleSampleHeight,
                _rayMaxDistances);

            _meshGenerator.UpdateMesh(
                hitDistances,
                -180f,
                180f,
                visualOrigin,
                _smoothedForward,
                _enableSoftEdge,
                _edgeSoftness,
                _currentRange,
                _rayMaxDistances);
            _meshGenerator.ClearAdditionalMesh();

            UpdateVisibilitySnapshot(origin, -180f, 180f, hitDistances);
        }
        else
        {
            float[] localHitDistances = _calculator.CalculateCircularFOV(
                origin,
                _smoothedForward,
                _localPlayerViewRange,
                _rayCount,
                _obstacleSampleHeight,
                _localRayMaxDistances);
            int localHitDistanceCount = CopyHitDistances(localHitDistances, _localHitDistances);

            _meshGenerator.UpdateMesh(
                localHitDistances,
                -180f,
                180f,
                visualOrigin,
                _smoothedForward,
                _enableSoftEdge,
                _edgeSoftness,
                _localPlayerViewRange,
                _localRayMaxDistances);

            float halfAngle = _currentAngle * 0.5f;
            float[] aimHitDistances = _calculator.CalculateFanFOV(
                origin,
                _smoothedForward,
                _currentRange,
                _currentAngle,
                _rayCount,
                _obstacleSampleHeight,
                _aimRayMaxDistances);
            int aimHitDistanceCount = CopyHitDistances(aimHitDistances, _aimHitDistances);

            _meshGenerator.UpdateAdditionalMesh(
                aimHitDistances,
                -halfAngle,
                halfAngle,
                visualOrigin,
                _smoothedForward,
                _enableSoftEdge,
                _edgeSoftness,
                _currentRange,
                _aimRayMaxDistances);

            int compositeHitDistanceCount = BuildCompositeHitDistances(localHitDistanceCount, aimHitDistanceCount);
            UpdateVisibilitySnapshot(origin, -180f, 180f, _compositeHitDistances, compositeHitDistanceCount);
        }

        UpdateShaderProperties();
        MarkFOVMeshSnapshot(origin);
    }

    private bool ShouldRebuildFOVMesh(Vector3 origin)
    {
        if (!_hasFovSnapshot || _isTransitioning)
        {
            return true;
        }

        if (Time.unscaledTime < _nextFovRebuildTime)
        {
            return false;
        }

        float positionThresholdSq = _positionRebuildThreshold * _positionRebuildThreshold;
        if ((origin - _lastFovOrigin).sqrMagnitude > positionThresholdSq)
        {
            return true;
        }

        float angleThreshold = IsAimingFovShape()
            ? _aimForwardRebuildAngleThreshold
            : _forwardRebuildAngleThreshold;
        if (Vector3.Angle(_lastFovForward, _smoothedForward) > angleThreshold)
        {
            return true;
        }

        return Mathf.Abs(_lastFovRange - _currentRange) > 0.05f ||
               Mathf.Abs(_lastFovAngle - _currentAngle) > 0.5f;
    }

    private void MarkFOVMeshSnapshot(Vector3 origin)
    {
        _lastFovOrigin = origin;
        _lastFovForward = _smoothedForward.sqrMagnitude > 0.0001f ? _smoothedForward : Vector3.forward;
        _lastFovRange = _currentRange;
        _lastFovAngle = _currentAngle;
        _hasFovSnapshot = true;

        float rebuildRate = IsAimingFovShape()
            ? _aimFovRebuildRate
            : _maxFovRebuildRate;
        float interval = 1f / Mathf.Max(1f, rebuildRate);
        _nextFovRebuildTime = Time.unscaledTime + interval;
    }

    private void UpdateVisibilitySnapshot(Vector3 origin, float startAngle, float endAngle, float[] hitDistances)
    {
        int hitDistanceCount = hitDistances != null ? hitDistances.Length : 0;
        UpdateVisibilitySnapshot(origin, startAngle, endAngle, hitDistances, hitDistanceCount);
    }

    private void UpdateVisibilitySnapshot(Vector3 origin, float startAngle, float endAngle,
        float[] hitDistances, int hitDistanceCount)
    {
        _stateSnapshot.Update(
            origin,
            _smoothedForward,
            _currentRange,
            _currentAngle,
            startAngle,
            endAngle,
            hitDistances,
            hitDistanceCount);
    }

    private int CopyHitDistances(float[] source, float[] destination)
    {
        if (source == null || destination == null)
        {
            return 0;
        }

        int count = Mathf.Min(source.Length, destination.Length);
        for (int i = 0; i < count; i++)
        {
            destination[i] = source[i];
        }

        return count;
    }

    private int BuildCompositeHitDistances(int localHitDistanceCount, int aimHitDistanceCount)
    {
        int compositeCount = Mathf.Min(localHitDistanceCount, _compositeHitDistances.Length);
        if (compositeCount <= 0)
        {
            return 0;
        }

        float angleStep = compositeCount > 1 ? CIRCULAR_ANGLE / (compositeCount - 1) : 0f;
        float halfAngle = _currentAngle * 0.5f;

        for (int i = 0; i < compositeCount; i++)
        {
            float currentAngle = -180f + (angleStep * i);
            float boundaryDistance = _localHitDistances[i];

            if (Mathf.Abs(currentAngle) <= halfAngle && aimHitDistanceCount > 1)
            {
                boundaryDistance = Mathf.Max(
                    boundaryDistance,
                    SampleAimHitDistance(currentAngle, halfAngle, aimHitDistanceCount));
            }

            _compositeHitDistances[i] = boundaryDistance;
        }

        return compositeCount;
    }

    private float SampleAimHitDistance(float signedAngle, float halfAngle, int aimHitDistanceCount)
    {
        if (aimHitDistanceCount <= 1 || halfAngle <= 0.001f)
        {
            return aimHitDistanceCount > 0 ? _aimHitDistances[0] : 0f;
        }

        float t = Mathf.InverseLerp(-halfAngle, halfAngle, signedAngle);
        float scaledIndex = t * (aimHitDistanceCount - 1);
        int index0 = Mathf.Clamp(Mathf.FloorToInt(scaledIndex), 0, aimHitDistanceCount - 1);
        int index1 = Mathf.Clamp(index0 + 1, 0, aimHitDistanceCount - 1);
        return Mathf.Lerp(_aimHitDistances[index0], _aimHitDistances[index1], scaledIndex - index0);
    }

    private void UpdateShaderProperties()
    {
        if (!CanUseLocalRendering())
        {
            return;
        }

        if (_fovMaterial != null)
        {
            _fovMaterial.SetFloat("_ViewRadius", _stateSnapshot.CurrentRange);
            _fovMaterial.SetFloat("_FalloffExp", _falloffExp);
            _fovMaterial.SetFloat("_DistanceFadeStart", _distanceFadeStart);
            _fovMaterial.SetFloat("_SideFadeWidth", _sideFadeWidth);
        }

        Vector2 forwardXZ = new Vector2(_stateSnapshot.Forward.x, _stateSnapshot.Forward.z);
        if (forwardXZ.sqrMagnitude < 0.0001f)
        {
            forwardXZ = Vector2.up;
        }
        else
        {
            forwardXZ.Normalize();
        }

        Vector4 projectionOffset = Vector4.zero;
        Camera mainCamera = GetMainCamera();
        if (mainCamera != null)
        {
            Vector3 cameraForward = mainCamera.transform.forward;
            float verticalFactor = Mathf.Max(Mathf.Abs(cameraForward.y), 0.001f);
            Vector2 cameraForwardXZ = new Vector2(cameraForward.x, cameraForward.z);
            projectionOffset = new Vector4(
                -cameraForwardXZ.x / verticalFactor,
                -cameraForwardXZ.y / verticalFactor,
                0f,
                0f);
        }

        int hitDistanceCount = PopulateShaderHitDistanceBuffer();

        Shader.SetGlobalVector("_FOVCenter", _stateSnapshot.Origin);
        Shader.SetGlobalFloat("_FOVRange", _stateSnapshot.CurrentRange);
        Shader.SetGlobalFloat("_FOVEdgeSoftness", _edgeSoftness);
        Shader.SetGlobalFloat("_FOVEnabled", 0.0f);
        Shader.SetGlobalFloat("_FOVOcclusionRevealEnabled", 0.0f);
        Shader.SetGlobalVector("_FOVProjectionOffset", projectionOffset);
        Shader.SetGlobalFloat("_FOVBaseY", _stateSnapshot.Origin.y);
        Shader.SetGlobalVector("_FOVForwardXZ", new Vector4(forwardXZ.x, forwardXZ.y, 0f, 0f));
        Shader.SetGlobalFloat("_FOVStartAngle", _stateSnapshot.StartAngle);
        Shader.SetGlobalFloat("_FOVEndAngle", _stateSnapshot.EndAngle);
        Shader.SetGlobalFloat("_FOVHitDistanceCount", hitDistanceCount);
        Shader.SetGlobalFloatArray("_FOVHitDistances", _shaderHitDistances);
    }

    private int PopulateShaderHitDistanceBuffer()
    {
        float fallbackDistance = _currentRange > 0.01f ? _currentRange : _baseViewRange;
        return _stateSnapshot.CopyHitDistancesTo(_shaderHitDistances, MAX_SHADER_HIT_DISTANCE_COUNT, fallbackDistance);
    }

    private Camera GetMainCamera()
    {
        if (_cachedMainCamera == null || !_cachedMainCamera.isActiveAndEnabled)
        {
            _cachedMainCamera = Camera.main;
        }

        return _cachedMainCamera;
    }

    private void UpdateAuthoritativeVisionSource()
    {
        ResolveTargetFOVShape(out float targetRange, out float targetAngle);
        Vector3 sourceForward = ResolveAuthoritativeVisionForward(targetAngle);
        UpdatePlayerVisionSource(targetRange, targetAngle, sourceForward);
    }

    private Vector3 ResolveAuthoritativeVisionForward(float angle)
    {
        if (angle < ANGLE_THRESHOLD && _aimController != null)
        {
            Vector3 aimForward = ResolveFlatForward(_aimController.AimDirection.Value);
            if (aimForward.sqrMagnitude > 0.0001f)
            {
                return aimForward;
            }
        }

        return ResolveFlatForward(transform.forward, Vector3.forward);
    }

    private void UpdatePlayerVisionSource(float range, float angle, Vector3 forward)
    {
        if (!Application.isPlaying || (!IsOwner && !IsServerInitialized))
        {
            return;
        }

        bool hasValidOwner = Owner != null && Owner.IsValid;
        if (!hasValidOwner && !ShouldUseOwnerlessServerBotVisionSource())
        {
            DeactivateLocalVisionSource();
            return;
        }

        if (_localVisionSource == null)
        {
            _localVisionSource = GetComponent<VisionSource>();
            if (_localVisionSource == null)
            {
                _localVisionSource = gameObject.AddComponent<VisionSource>();
            }
        }
        _localVisionSource.SetRegistrationScope(VisionSourceRegistrationScope.ServerOnly);

        VisionSourceShape shape = angle >= ANGLE_THRESHOLD
            ? VisionSourceShape.Circle
            : VisionSourceShape.Cone;
        _localVisionSource.Configure(
            VisionSourceType.Player,
            shape,
            angle >= ANGLE_THRESHOLD ? range : Mathf.Max(range, _localPlayerViewRange),
            angle,
            hasValidOwner ? VisionTeamUtility.GetTeamMaskForConnection(Owner) : OWNERLESS_SERVER_BOT_TEAM_MASK,
            _obstacleLayers,
            _obstacleSampleHeight,
            3f,
            forward);
        _localVisionSource.SetActive(true);
    }

    private void DeactivateLocalVisionSource()
    {
        if (_localVisionSource != null)
        {
            _localVisionSource.SetActive(false);
        }
    }

    private bool ShouldUseOwnerlessServerBotVisionSource()
    {
        if (!IsServerInitialized)
        {
            return false;
        }

        if (_cachedOwnerlessServerBotVisionAllowed.HasValue)
        {
            return _cachedOwnerlessServerBotVisionAllowed.Value;
        }

        _cachedOwnerlessServerBotVisionAllowed = GetComponent<BotGameplayMlAgent>() != null
                                                || GetComponent<BotGameplayRulesCommandSource>() != null
                                                || GetComponent<BotParticipant>() != null
                                                || GetComponent<GamePlayTestBotPlayer>() != null;
        return _cachedOwnerlessServerBotVisionAllowed.Value;
    }

    private void StartInitialVisionEvaluation()
    {
        if (_initialVisionEvaluationCoroutine != null)
        {
            StopCoroutine(_initialVisionEvaluationCoroutine);
        }

        _initialVisionEvaluationCoroutine = StartCoroutine(RunInitialVisionEvaluation());
    }

    private IEnumerator RunInitialVisionEvaluation()
    {
        for (int i = 0; i < INITIAL_VISION_EVALUATION_FRAMES; i++)
        {
            RefreshInitialVisionTargets();
            yield return null;
        }

        yield return new WaitForSecondsRealtime(0.15f);
        RefreshInitialVisionTargets();
        _initialVisionEvaluationCoroutine = null;
    }

    private static void RefreshInitialVisionTargets()
    {
        FOVRevealAgent.EnsureSceneVisionTargets();
        VisionManager.EvaluateAllTargetsForClient(true);
    }

    #endregion

    #region Public Methods

    public void ShowFOV() => _meshGenerator?.Show();
    public void HideFOV() => _meshGenerator?.Hide();

    /// <summary>
    /// 주어진 월드 좌표가 현재 FOV 내부에 있는지 확인합니다.
    /// </summary>
    public bool IsInsideFOV(Vector3 worldPos) => FOVVisibilityQuery.IsInside(_stateSnapshot, worldPos);

    /// <summary>
    /// 콜라이더의 일부라도 FOV 안에 있는지 확인합니다.
    /// </summary>
    public bool IsColliderInsideFOV(Collider collider) => FOVVisibilityQuery.IsColliderInside(_stateSnapshot, collider);

    /// <summary>
    /// 동적 시야 차폐물이 변경되었을 때 로컬 FOV를 즉시 재계산하도록 요청합니다.
    /// </summary>
    public static void RequestLocalFOVRebuild()
    {
        FOVController localInstance = LocalInstance;
        if (localInstance == null || !localInstance.isActiveAndEnabled)
        {
            return;
        }

        localInstance._hasFovSnapshot = false;
        if (localInstance.InitializeLocalRenderingResources())
        {
            localInstance.UpdateFOVMesh();
        }
    }

    #endregion
}
