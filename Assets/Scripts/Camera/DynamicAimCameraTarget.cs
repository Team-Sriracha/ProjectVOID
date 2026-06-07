using UnityEngine;

/// <summary>
/// 로컬 플레이어의 조준 입력에 맞춰 Cinemachine 추적 지점을 전방으로 이동시키는 런타임 카메라 타겟입니다.
/// </summary>
[DefaultExecutionOrder(-50)]
public class DynamicAimCameraTarget : MonoBehaviour
{
    #region Constants

    private const float MIN_VIEWPORT_DEPTH = 0.01f;
    private const int VIEWPORT_CLAMP_ITERATIONS = 8;
    private const int GROUND_EDGE_SEARCH_ITERATIONS = 10;
    private const int GROUND_EDGE_EXPAND_ITERATIONS = 10;
    private const float MAX_GROUND_EDGE_SEARCH_DISTANCE = 512f;

    #endregion

    #region Serialized Fields

    [Header("추적 대상")]
    [Tooltip("기준이 되는 플레이어 또는 그래픽 Transform")]
    [SerializeField] private Transform _playerTarget;
    [SerializeField] private PlayerInputHandler _inputHandler;
    [SerializeField] private PlayerAimController _aimController;
    [SerializeField] private Camera _camera;

    [Header("조준 오프셋")]
    [Tooltip("조준 중 카메라 타겟이 플레이어 앞쪽으로 이동할 수 있는 최대 거리")]
    [SerializeField] [Min(0f)] private float _maxForwardOffset = 5.5f;

    [Tooltip("플레이어와 조준 지점 사이 거리 중 카메라 오프셋으로 반영할 비율")]
    [SerializeField] [Range(0f, 1f)] private float _aimDistanceToOffsetRatio = 0.42f;

    [Tooltip("이 거리 이하의 미세 조준은 카메라 오프셋에 반영하지 않습니다.")]
    [SerializeField] [Min(0f)] private float _aimDistanceDeadZone = 1.5f;

    [Tooltip("모바일 스틱 최대 입력을 월드 거리로 환산할 때 사용하는 기준 거리")]
    [SerializeField] [Min(0.1f)] private float _mobileAimReferenceDistance = 14f;

    [Tooltip("월드 조준 지점을 얻지 못했을 때 사용할 기본 조준 거리")]
    [SerializeField] [Min(0.1f)] private float _fallbackAimDistance = 8f;

    [Header("화면 안전 영역")]
    [Tooltip("플레이어가 화면 가장자리에서 최소한 이 비율만큼 안쪽에 남도록 카메라 이동을 제한합니다.")]
    [SerializeField] [Range(0.01f, 0.45f)] private float _viewportSafeMargin = 0.14f;

    [Header("스무딩")]
    [Tooltip("조준 방향으로 이동할 때의 스무딩 시간")]
    [SerializeField] [Min(0f)] private float _aimSmoothTime = 0.16f;

    [Tooltip("조준 해제 후 플레이어 중심으로 복귀할 때의 스무딩 시간")]
    [SerializeField] [Min(0f)] private float _returnSmoothTime = 0.26f;

    [Tooltip("카메라 타겟 오프셋 변화 최대 속도")]
    [SerializeField] [Min(0f)] private float _maxSmoothSpeed = 80f;

    [Header("디버그")]
    [SerializeField] private bool _showDebugInfo = false;

    #endregion

    #region Private Fields

    private Vector3 _currentOffset;
    private Vector3 _offsetVelocity;

    #endregion

    #region Unity Lifecycle

    private void LateUpdate()
    {
        if (_playerTarget == null)
        {
            return;
        }

        if (_camera == null)
        {
            _camera = Camera.main;
        }

        Vector3 basePosition = _playerTarget.position;
        Vector3 desiredOffset = CalculateDesiredOffset(basePosition);
        float smoothTime = desiredOffset.sqrMagnitude > 0.0001f
            ? _aimSmoothTime
            : _returnSmoothTime;

        _currentOffset = smoothTime > 0f
            ? Vector3.SmoothDamp(
                _currentOffset,
                desiredOffset,
                ref _offsetVelocity,
                smoothTime,
                Mathf.Max(_maxSmoothSpeed, 0.01f),
                Time.deltaTime)
            : desiredOffset;
        _currentOffset.y = 0f;

        transform.SetPositionAndRotation(basePosition + _currentOffset, _playerTarget.rotation);

        if (_showDebugInfo)
        {
            Debug.DrawLine(basePosition, basePosition + desiredOffset, Color.cyan);
        }
    }

    #endregion

    #region Public API

    /// <summary>
    /// 동적 카메라 타겟에 필요한 런타임 참조를 설정합니다.
    /// </summary>
    /// <param name="playerTarget">기준이 되는 플레이어 또는 그래픽 Transform입니다.</param>
    /// <param name="inputHandler">로컬 조준 입력을 제공하는 컴포넌트입니다.</param>
    /// <param name="aimController">로컬 조준 상태를 제공하는 컴포넌트입니다.</param>
    /// <param name="targetCamera">화면 안전 영역 계산에 사용할 실제 카메라입니다.</param>
    public void Initialize(
        Transform playerTarget,
        PlayerInputHandler inputHandler,
        PlayerAimController aimController,
        Camera targetCamera)
    {
        _playerTarget = playerTarget;
        _inputHandler = inputHandler;
        _aimController = aimController;
        _camera = targetCamera != null ? targetCamera : Camera.main;
        _currentOffset = Vector3.zero;
        _offsetVelocity = Vector3.zero;

        if (_playerTarget != null)
        {
            transform.SetPositionAndRotation(_playerTarget.position, _playerTarget.rotation);
        }
    }

    /// <summary>
    /// 조준 카메라 이동 튜닝 값을 설정합니다.
    /// </summary>
    /// <param name="maxForwardOffset">전방 최대 오프셋입니다.</param>
    /// <param name="aimDistanceToOffsetRatio">조준 거리에서 오프셋으로 반영할 비율입니다.</param>
    /// <param name="aimDistanceDeadZone">카메라가 반응하지 않는 최소 조준 거리입니다.</param>
    /// <param name="mobileAimReferenceDistance">모바일 최대 스틱 입력 기준 거리입니다.</param>
    /// <param name="viewportSafeMargin">플레이어 화면 유지 안전 여백입니다.</param>
    /// <param name="aimSmoothTime">조준 중 이동 스무딩 시간입니다.</param>
    /// <param name="returnSmoothTime">조준 해제 복귀 스무딩 시간입니다.</param>
    public void Configure(
        float maxForwardOffset,
        float aimDistanceToOffsetRatio,
        float aimDistanceDeadZone,
        float mobileAimReferenceDistance,
        float viewportSafeMargin,
        float aimSmoothTime,
        float returnSmoothTime)
    {
        _maxForwardOffset = Mathf.Max(0f, maxForwardOffset);
        _aimDistanceToOffsetRatio = Mathf.Clamp01(aimDistanceToOffsetRatio);
        _aimDistanceDeadZone = Mathf.Max(0f, aimDistanceDeadZone);
        _mobileAimReferenceDistance = Mathf.Max(0.1f, mobileAimReferenceDistance);
        _viewportSafeMargin = Mathf.Clamp(viewportSafeMargin, 0.01f, 0.45f);
        _aimSmoothTime = Mathf.Max(0f, aimSmoothTime);
        _returnSmoothTime = Mathf.Max(0f, returnSmoothTime);
    }

    #endregion

    #region Offset Calculation

    private Vector3 CalculateDesiredOffset(Vector3 playerPosition)
    {
        if (!TryResolveAimOffset(playerPosition, out Vector3 aimDirection, out float desiredMagnitude))
        {
            return Vector3.zero;
        }

        desiredMagnitude = Mathf.Min(_maxForwardOffset, desiredMagnitude);
        if (desiredMagnitude <= 0.001f)
        {
            return Vector3.zero;
        }

        Vector3 desiredOffset = aimDirection * desiredMagnitude;
        desiredOffset.y = 0f;
        return ClampOffsetToSafeViewport(playerPosition, desiredOffset);
    }

    private bool TryResolveAimOffset(Vector3 playerPosition, out Vector3 aimDirection, out float desiredMagnitude)
    {
        aimDirection = Vector3.zero;
        desiredMagnitude = 0f;

        if (_inputHandler == null || _aimController == null || !_aimController.IsLocalCursorAiming)
        {
            return false;
        }

        aimDirection = _inputHandler.GetBallisticAimDirection();
        aimDirection.y = 0f;
        if (aimDirection.sqrMagnitude <= 0.0001f)
        {
            return false;
        }

        aimDirection.Normalize();
        desiredMagnitude = ResolveDesiredOffsetMagnitude(playerPosition, aimDirection);
        return desiredMagnitude > 0.001f;
    }

    private float ResolveDesiredOffsetMagnitude(Vector3 playerPosition, Vector3 aimDirection)
    {
        if (_inputHandler != null && _inputHandler.TryGetMobileBallisticAimStrength(out float ballisticStrength))
        {
            return _maxForwardOffset * Mathf.Clamp01(ballisticStrength);
        }

        if (_inputHandler != null && _inputHandler.TryGetMobileAimStrength(out float mobileStrength))
        {
            return _maxForwardOffset * Mathf.Clamp01(mobileStrength);
        }

        if (_inputHandler != null && _inputHandler.TryGetAimWorldPoint(out Vector3 aimWorldPoint))
        {
            Vector3 flatTarget = aimWorldPoint;
            flatTarget.y = playerPosition.y;
            float aimDistance = Vector3.Distance(playerPosition, flatTarget);
            if (TryGetGroundDistanceToSafeViewportEdge(playerPosition, aimDirection, out float edgeDistance))
            {
                float normalizedDistance = Mathf.InverseLerp(
                    _aimDistanceDeadZone,
                    Mathf.Max(edgeDistance, _aimDistanceDeadZone + 0.01f),
                    aimDistance);
                return _maxForwardOffset * Mathf.Clamp01(normalizedDistance);
            }

            return Mathf.Max(0f, aimDistance - _aimDistanceDeadZone) * _aimDistanceToOffsetRatio;
        }

        return Mathf.Max(0f, _fallbackAimDistance - _aimDistanceDeadZone) * _aimDistanceToOffsetRatio;
    }

    #endregion

    #region Camera Tilt Helpers

    private bool TryGetGroundDistanceToSafeViewportEdge(Vector3 playerPosition, Vector3 aimDirection, out float edgeDistance)
    {
        edgeDistance = 0f;
        if (_camera == null || aimDirection.sqrMagnitude <= 0.0001f)
        {
            return false;
        }

        Vector3 flatDirection = new(aimDirection.x, 0f, aimDirection.z);
        if (flatDirection.sqrMagnitude <= 0.0001f)
        {
            return false;
        }

        flatDirection.Normalize();
        float low = 0f;
        float high = Mathf.Max(_fallbackAimDistance, _mobileAimReferenceDistance, _aimDistanceDeadZone + 0.1f);

        for (int i = 0; i < GROUND_EDGE_EXPAND_ITERATIONS; i++)
        {
            Vector3 probePoint = playerPosition + flatDirection * high;
            if (!IsWorldPointInsideSafeViewport(probePoint))
            {
                break;
            }

            low = high;
            high *= 2f;
            if (high >= MAX_GROUND_EDGE_SEARCH_DISTANCE)
            {
                return false;
            }
        }

        if (high <= low || IsWorldPointInsideSafeViewport(playerPosition + flatDirection * high))
        {
            return false;
        }

        for (int i = 0; i < GROUND_EDGE_SEARCH_ITERATIONS; i++)
        {
            float mid = (low + high) * 0.5f;
            Vector3 probePoint = playerPosition + flatDirection * mid;
            if (IsWorldPointInsideSafeViewport(probePoint))
            {
                low = mid;
            }
            else
            {
                high = mid;
            }
        }

        edgeDistance = Mathf.Max(low, _aimDistanceDeadZone + 0.01f);
        return edgeDistance > 0.001f;
    }

    private bool IsWorldPointInsideSafeViewport(Vector3 worldPoint)
    {
        if (_camera == null)
        {
            return false;
        }

        Vector3 viewportPoint = _camera.WorldToViewportPoint(worldPoint);
        return IsViewportPointInsideSafeArea(viewportPoint);
    }

    #endregion

    #region Viewport Clamp

    private Vector3 ClampOffsetToSafeViewport(Vector3 playerPosition, Vector3 desiredOffset)
    {
        if (_camera == null || desiredOffset.sqrMagnitude <= 0.0001f)
        {
            return desiredOffset;
        }

        if (IsPlayerSafeAtOffset(playerPosition, desiredOffset))
        {
            return desiredOffset;
        }

        Vector3 direction = desiredOffset.normalized;
        float minDistance = 0f;
        float maxDistance = desiredOffset.magnitude;
        Vector3 safeOffset = Vector3.zero;

        for (int i = 0; i < VIEWPORT_CLAMP_ITERATIONS; i++)
        {
            float midDistance = (minDistance + maxDistance) * 0.5f;
            Vector3 candidateOffset = direction * midDistance;

            if (IsPlayerSafeAtOffset(playerPosition, candidateOffset))
            {
                safeOffset = candidateOffset;
                minDistance = midDistance;
            }
            else
            {
                maxDistance = midDistance;
            }
        }

        return safeOffset;
    }

    private bool IsPlayerSafeAtOffset(Vector3 playerPosition, Vector3 candidateOffset)
    {
        Vector3 cameraDelta = candidateOffset - _currentOffset;
        Vector3 predictedCameraPosition = _camera.transform.position + cameraDelta;
        Vector3 viewportPoint = ProjectWorldPoint(
            playerPosition,
            predictedCameraPosition,
            _camera.transform.rotation,
            _camera.projectionMatrix);
        return IsViewportPointInsideSafeArea(viewportPoint);
    }

    private bool IsViewportPointInsideSafeArea(Vector3 viewportPoint)
    {
        float margin = Mathf.Clamp(_viewportSafeMargin, 0.01f, 0.45f);

        return viewportPoint.z > MIN_VIEWPORT_DEPTH &&
               viewportPoint.x >= margin &&
               viewportPoint.x <= 1f - margin &&
               viewportPoint.y >= margin &&
               viewportPoint.y <= 1f - margin;
    }

    private static Vector3 ProjectWorldPoint(
        Vector3 worldPoint,
        Vector3 cameraPosition,
        Quaternion cameraRotation,
        Matrix4x4 projectionMatrix)
    {
        Quaternion inverseRotation = Quaternion.Inverse(cameraRotation);
        Vector3 cameraSpace = inverseRotation * (worldPoint - cameraPosition);
        Vector4 clipSpace = projectionMatrix * new Vector4(cameraSpace.x, cameraSpace.y, cameraSpace.z, 1f);

        if (Mathf.Abs(clipSpace.w) <= Mathf.Epsilon)
        {
            return new Vector3(float.NaN, float.NaN, cameraSpace.z);
        }

        float inverseW = 1f / clipSpace.w;
        return new Vector3(
            (clipSpace.x * inverseW * 0.5f) + 0.5f,
            (clipSpace.y * inverseW * 0.5f) + 0.5f,
            cameraSpace.z);
    }

    #endregion
}
