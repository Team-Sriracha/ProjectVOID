using System.Collections.Generic;
using ProjectVoid.Map;
using ProjectVoid.Network;
using UnityEngine;
using UnityEngine.Pool;

/// <summary>
/// 중앙 목표와 가장 가까운 스페셜방 목표를 화면 가장자리 오프스크린 인디케이터로 표시합니다.
/// </summary>
public class OffscreenIndicatorManager : MonoBehaviour
{
    #region Constants

    private const float DIRECTION_EPSILON = 0.0001f;
    private const float SCREEN_SIZE_EPSILON = 1f;

    #endregion

    #region Serialized Fields

    [Header("프리팹")]
    [Tooltip("표시할 오프스크린 인디케이터 프리팹입니다.")]
    [SerializeField] private OffscreenIndicatorView _indicatorPrefab;

    [Tooltip("인디케이터가 생성될 UI 컨테이너입니다. 비워두면 현재 Canvas 아래에 자동 생성합니다.")]
    [SerializeField] private RectTransform _indicatorContainer;

    [Header("아이콘")]
    [Tooltip("중앙 목표에 사용할 아이콘 Sprite입니다. 비워두면 프리팹 기본 아이콘을 유지합니다.")]
    [SerializeField] private Sprite _centralIconSprite;

    [Tooltip("스페셜 목표에 사용할 아이콘 Sprite입니다. 비워두면 프리팹 기본 아이콘을 유지합니다.")]
    [SerializeField] private Sprite _specialIconSprite;

    [Header("화면 배치")]
    [Tooltip("인디케이터가 움직일 수 있는 UI 영역입니다. 비워두면 Indicator Container를 영역으로 사용합니다.")]
    [SerializeField] private RectTransform _movementArea;

    [Tooltip("모바일 노치/안전 영역 안쪽으로 표시합니다.")]
    [SerializeField] private bool _useSafeArea = true;

    [Tooltip("화면 가장자리에서 안쪽으로 띄울 픽셀 단위 여백입니다.")]
    [SerializeField] private float _edgePadding = 96f;

    [Tooltip("청크 앵커가 없을 때 청크 중심점에 더할 월드 Y 오프셋입니다.")]
    [SerializeField] private float _targetHeightOffset = 1.5f;

    [Tooltip("프레임 이미지의 기본 위쪽 방향과 실제 이미지 방향이 다를 때 보정할 각도입니다.")]
    [SerializeField] private float _frameRotationOffset = 0f;

    [Tooltip("중앙/스페셜 인디케이터가 가까울 때 벌릴 기준 거리입니다.")]
    [SerializeField] private float _overlapDistance = 86f;

    [Tooltip("중앙/스페셜 인디케이터가 가까울 때 서로 벌릴 거리입니다.")]
    [SerializeField] private float _overlapOffset = 48f;

    [Header("기존 UI 회피")]
    [Tooltip("기존 HUD/조작 UI를 덮지 않도록 인디케이터 컨테이너를 Canvas의 가장 뒤쪽 형제로 배치합니다.")]
    [SerializeField] private bool _placeBehindExistingUi = true;

    [Tooltip("인디케이터가 겹치지 않도록 피할 UI RectTransform 목록입니다. 조이스틱, 스킬 버튼, 상단 HUD 등을 필요할 때 할당합니다.")]
    [SerializeField] private RectTransform[] _avoidRects;

    [Tooltip("회피 대상 UI Rect 주변에 추가로 확보할 픽셀 단위 여백입니다.")]
    [SerializeField] private float _avoidPadding = 24f;

    [Tooltip("인디케이터를 하나의 원형 UI로 보고 회피 계산에 사용할 반지름입니다.")]
    [SerializeField] private float _indicatorAvoidRadius = 56f;

    [Tooltip("회피 위치를 찾을 때 화면 가장자리를 따라 이동할 픽셀 단위 간격입니다.")]
    [SerializeField] private float _avoidSearchStep = 36f;

    [Tooltip("회피 위치를 찾을 때 양방향으로 검사할 최대 단계 수입니다.")]
    [SerializeField] private int _avoidSearchSteps = 8;

    [Header("갱신")]
    [Tooltip("맵 목표 목록 재계산 간격입니다. 위치 표시는 매 LateUpdate 갱신됩니다.")]
    [SerializeField] private float _targetRefreshInterval = 0.5f;

    [Header("풀링")]
    [SerializeField] private int _defaultPoolCapacity = 2;
    [SerializeField] private int _maxPoolSize = 4;

    #endregion

    #region Private Fields

    private readonly Dictionary<OffscreenIndicatorTargetType, OffscreenIndicatorTarget> _targets = new();
    private readonly Dictionary<OffscreenIndicatorTargetType, OffscreenIndicatorView> _activeViews = new();
    private readonly List<IndicatorLayout> _visibleLayouts = new();
    private readonly Vector3[] _rectWorldCorners = new Vector3[4];

    private IObjectPool<OffscreenIndicatorView> _indicatorPool;
    private Camera _mainCamera;
    private Canvas _canvas;
    private NetworkMapManager _mapManager;
    private RectTransform _orderedContainer;
    private float _nextTargetRefreshTime;

    #endregion

    #region Nested Structs

    private readonly struct IndicatorLayout
    {
        public readonly OffscreenIndicatorTarget Target;
        public readonly Vector2 AnchoredPosition;
        public readonly float FrameRotationDegrees;

        public IndicatorLayout(OffscreenIndicatorTarget target, Vector2 anchoredPosition, float frameRotationDegrees)
        {
            Target = target;
            AnchoredPosition = anchoredPosition;
            FrameRotationDegrees = frameRotationDegrees;
        }

        public IndicatorLayout WithPosition(Vector2 anchoredPosition)
        {
            return new IndicatorLayout(Target, anchoredPosition, FrameRotationDegrees);
        }
    }

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        InitializePool();
    }

    private void LateUpdate()
    {
        if (!ResolveDependencies())
        {
            ReleaseAllViews();
            return;
        }

        if (Time.unscaledTime >= _nextTargetRefreshTime)
        {
            RefreshTargets();
            _nextTargetRefreshTime = Time.unscaledTime + Mathf.Max(0.05f, _targetRefreshInterval);
        }

        UpdateIndicators();
    }

    private void OnDestroy()
    {
        ReleaseAllViews();
        _indicatorPool?.Clear();
    }

    #endregion

    #region Initialization

    private void InitializePool()
    {
        if (_indicatorPool != null)
        {
            return;
        }

        int defaultPoolCapacity = Mathf.Max(1, _defaultPoolCapacity);
        int maxPoolSize = Mathf.Max(defaultPoolCapacity, _maxPoolSize);

        _indicatorPool = new ObjectPool<OffscreenIndicatorView>(
            CreateIndicator,
            OnGetIndicator,
            OnReleaseIndicator,
            OnDestroyIndicator,
            true,
            defaultPoolCapacity,
            maxPoolSize);
    }

    private OffscreenIndicatorView CreateIndicator()
    {
        if (_indicatorPrefab == null)
        {
            return null;
        }

        Transform parent = _indicatorContainer != null ? _indicatorContainer : transform;
        OffscreenIndicatorView indicator = Instantiate(_indicatorPrefab, parent);
        indicator.ResetView();
        return indicator;
    }

    private void OnGetIndicator(OffscreenIndicatorView indicator)
    {
        if (indicator == null)
        {
            return;
        }

        if (_indicatorContainer != null)
        {
            indicator.transform.SetParent(_indicatorContainer, false);
        }

        indicator.SetVisible(true);
    }

    private static void OnReleaseIndicator(OffscreenIndicatorView indicator)
    {
        if (indicator == null)
        {
            return;
        }

        indicator.ResetView();
    }

    private static void OnDestroyIndicator(OffscreenIndicatorView indicator)
    {
        if (indicator != null)
        {
            UnityEngine.Object.Destroy(indicator.gameObject);
        }
    }

    #endregion

    #region Target Refresh

    private void RefreshTargets()
    {
        _targets.Clear();

        if (_mapManager == null || !_mapManager.IsReady() || _mapManager.MapGenerator == null)
        {
            return;
        }

        MapGenerator mapGenerator = _mapManager.MapGenerator;
        Transform localPlayerTransform = ResolveLocalPlayerTransform();
        OffscreenIndicatorTarget? centralTarget = null;
        OffscreenIndicatorTarget? closestSpecialTarget = null;
        float closestSpecialSqrDistance = float.MaxValue;

        var processedChunks = new HashSet<ChunkInstance>();
        foreach (var kvp in mapGenerator.PlacedChunks)
        {
            ChunkInstance chunk = kvp.Value;
            if (chunk == null || chunk.ChunkData == null || processedChunks.Contains(chunk))
            {
                continue;
            }

            processedChunks.Add(chunk);

            if (!IsChunkInstanceActive(mapGenerator, chunk))
            {
                continue;
            }

            ChunkType chunkType = chunk.ChunkData.ChunkType;
            if (chunkType == ChunkType.Central && centralTarget == null)
            {
                centralTarget = CreateTarget(mapGenerator, chunk, OffscreenIndicatorTargetType.Central);
                continue;
            }

            if (chunkType != ChunkType.Special || localPlayerTransform == null)
            {
                continue;
            }

            OffscreenIndicatorTarget specialTarget = CreateTarget(mapGenerator, chunk, OffscreenIndicatorTargetType.Special);
            float sqrDistance = CalculateSqrDistanceXZ(localPlayerTransform.position, specialTarget.WorldPosition);
            if (sqrDistance < closestSpecialSqrDistance)
            {
                closestSpecialSqrDistance = sqrDistance;
                closestSpecialTarget = specialTarget;
            }
        }

        if (centralTarget.HasValue)
        {
            _targets[OffscreenIndicatorTargetType.Central] = centralTarget.Value;
        }

        if (closestSpecialTarget.HasValue)
        {
            _targets[OffscreenIndicatorTargetType.Special] = closestSpecialTarget.Value;
        }
    }

    private OffscreenIndicatorTarget CreateTarget(
        MapGenerator mapGenerator,
        ChunkInstance chunk,
        OffscreenIndicatorTargetType targetType)
    {
        Vector3 targetPosition = ResolveTargetPosition(mapGenerator, chunk, targetType);
        int targetId = CreateTargetId(chunk, targetType);
        return new OffscreenIndicatorTarget(targetType, targetId, targetPosition);
    }

    private Vector3 ResolveTargetPosition(
        MapGenerator mapGenerator,
        ChunkInstance chunk,
        OffscreenIndicatorTargetType targetType)
    {
        OffscreenIndicatorAnchor anchor = FindAnchor(chunk, targetType);
        if (anchor != null)
        {
            return anchor.Position;
        }

        return CalculateChunkCenter(mapGenerator, chunk);
    }

    private static OffscreenIndicatorAnchor FindAnchor(ChunkInstance chunk, OffscreenIndicatorTargetType targetType)
    {
        OffscreenIndicatorAnchor[] anchors = chunk.GetComponentsInChildren<OffscreenIndicatorAnchor>(true);
        for (int i = 0; i < anchors.Length; i++)
        {
            if (anchors[i] != null && anchors[i].TargetType == targetType)
            {
                return anchors[i];
            }
        }

        return null;
    }

    private Vector3 CalculateChunkCenter(MapGenerator mapGenerator, ChunkInstance chunk)
    {
        int chunkSize = mapGenerator.Settings != null ? mapGenerator.Settings.ChunkSize : _mapManager.ChunkSize;
        int chunkWidth = Mathf.Max(1, chunk.ChunkData.ChunkWidth);
        int chunkHeight = Mathf.Max(1, chunk.ChunkData.ChunkHeight);

        return chunk.transform.position + new Vector3(
            chunkWidth * chunkSize * 0.5f,
            _targetHeightOffset,
            chunkHeight * chunkSize * 0.5f);
    }

    private static bool IsChunkInstanceActive(MapGenerator mapGenerator, ChunkInstance chunk)
    {
        foreach (var kvp in mapGenerator.PlacedChunks)
        {
            if (kvp.Value == chunk && mapGenerator.IsChunkActive(kvp.Key))
            {
                return true;
            }
        }

        return false;
    }

    private static int CreateTargetId(ChunkInstance chunk, OffscreenIndicatorTargetType targetType)
    {
        unchecked
        {
            return ((int)targetType * 397) ^ chunk.GetInstanceID();
        }
    }

    #endregion

    #region Indicator Update

    private void UpdateIndicators()
    {
        _visibleLayouts.Clear();

        foreach (var kvp in _targets)
        {
            if (TryCreateLayout(kvp.Value, out IndicatorLayout layout))
            {
                _visibleLayouts.Add(layout);
            }
        }

        ApplyOverlapOffset();
        ReleaseViewsWithoutLayout();

        for (int i = 0; i < _visibleLayouts.Count; i++)
        {
            IndicatorLayout layout = _visibleLayouts[i];
            OffscreenIndicatorView view = GetOrCreateView(layout.Target.TargetType);
            if (view == null)
            {
                continue;
            }

            view.UpdatePresentation(layout.AnchoredPosition, layout.FrameRotationDegrees);
        }
    }

    private bool TryCreateLayout(OffscreenIndicatorTarget target, out IndicatorLayout layout)
    {
        layout = default;

        if (_mainCamera == null || _indicatorContainer == null)
        {
            return false;
        }

        Vector3 viewportPosition = _mainCamera.WorldToViewportPoint(target.WorldPosition);
        bool isInFront = viewportPosition.z > 0f;
        bool isOnScreen = isInFront &&
                          viewportPosition.x >= 0f && viewportPosition.x <= 1f &&
                          viewportPosition.y >= 0f && viewportPosition.y <= 1f;

        if (isOnScreen)
        {
            return false;
        }

        Rect safeRect = GetPaddedSafeRect();
        if (safeRect.width <= SCREEN_SIZE_EPSILON || safeRect.height <= SCREEN_SIZE_EPSILON)
        {
            return false;
        }

        Vector2 safeCenter = safeRect.center;
        Vector2 projectedScreenPosition = new Vector2(
            viewportPosition.x * Screen.width,
            viewportPosition.y * Screen.height);

        Vector2 direction = projectedScreenPosition - safeCenter;
        if (!isInFront)
        {
            direction = -direction;
        }

        if (direction.sqrMagnitude <= DIRECTION_EPSILON)
        {
            direction = Vector2.up;
        }
        else
        {
            direction.Normalize();
        }

        Vector2 edgeScreenPosition = CalculateEdgeScreenPosition(safeRect, direction);
        edgeScreenPosition = ResolveAvoidedScreenPosition(safeRect, edgeScreenPosition);

        Camera uiCamera = _canvas != null && _canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? (_canvas.worldCamera != null ? _canvas.worldCamera : _mainCamera)
            : null;

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _indicatorContainer,
                edgeScreenPosition,
                uiCamera,
                out Vector2 anchoredPosition))
        {
            return false;
        }

        float frameRotationDegrees = Vector2.SignedAngle(Vector2.up, direction) + _frameRotationOffset;
        layout = new IndicatorLayout(target, anchoredPosition, frameRotationDegrees);
        return true;
    }

    private Vector2 CalculateEdgeScreenPosition(Rect safeRect, Vector2 direction)
    {
        Vector2 center = safeRect.center;
        Vector2 extents = new Vector2(safeRect.width * 0.5f, safeRect.height * 0.5f);

        float xScale = Mathf.Abs(direction.x) > DIRECTION_EPSILON
            ? extents.x / Mathf.Abs(direction.x)
            : float.PositiveInfinity;
        float yScale = Mathf.Abs(direction.y) > DIRECTION_EPSILON
            ? extents.y / Mathf.Abs(direction.y)
            : float.PositiveInfinity;

        float scale = Mathf.Min(xScale, yScale);
        return center + direction * scale;
    }

    private Rect GetPaddedSafeRect()
    {
        Rect rect = GetMovementScreenRect();
        if (_useSafeArea)
        {
            Rect intersectionRect = CalculateIntersectionRect(rect, Screen.safeArea);
            if (intersectionRect.width > SCREEN_SIZE_EPSILON && intersectionRect.height > SCREEN_SIZE_EPSILON)
            {
                rect = intersectionRect;
            }
        }

        float maxPadding = Mathf.Max(0f, Mathf.Min(rect.width, rect.height) * 0.45f);
        float padding = Mathf.Clamp(_edgePadding, 0f, maxPadding);
        rect.xMin += padding;
        rect.xMax -= padding;
        rect.yMin += padding;
        rect.yMax -= padding;
        return rect;
    }

    private Rect GetMovementScreenRect()
    {
        RectTransform movementArea = _movementArea != null ? _movementArea : _indicatorContainer;
        if (movementArea != null && movementArea.gameObject.activeInHierarchy)
        {
            return CalculateScreenRect(movementArea);
        }

        return new Rect(0f, 0f, Screen.width, Screen.height);
    }

    private static Rect CalculateIntersectionRect(Rect first, Rect second)
    {
        float xMin = Mathf.Max(first.xMin, second.xMin);
        float yMin = Mathf.Max(first.yMin, second.yMin);
        float xMax = Mathf.Min(first.xMax, second.xMax);
        float yMax = Mathf.Min(first.yMax, second.yMax);

        if (xMax <= xMin || yMax <= yMin)
        {
            return new Rect(first.center, Vector2.zero);
        }

        return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
    }

    private Vector2 ResolveAvoidedScreenPosition(Rect safeRect, Vector2 preferredScreenPosition)
    {
        if (_avoidRects == null || _avoidRects.Length == 0)
        {
            return preferredScreenPosition;
        }

        if (!IsInsideAvoidRects(preferredScreenPosition))
        {
            return preferredScreenPosition;
        }

        Vector2 edgeTangent = CalculateEdgeTangent(safeRect, preferredScreenPosition);
        float searchStep = Mathf.Max(1f, _avoidSearchStep);
        int searchSteps = Mathf.Max(1, _avoidSearchSteps);

        for (int step = 1; step <= searchSteps; step++)
        {
            float offset = searchStep * step;
            if (TryGetAvoidCandidate(safeRect, preferredScreenPosition, edgeTangent * offset, out Vector2 positiveCandidate))
            {
                return positiveCandidate;
            }

            if (TryGetAvoidCandidate(safeRect, preferredScreenPosition, -edgeTangent * offset, out Vector2 negativeCandidate))
            {
                return negativeCandidate;
            }
        }

        return preferredScreenPosition;
    }

    private bool TryGetAvoidCandidate(Rect safeRect, Vector2 preferredScreenPosition, Vector2 offset, out Vector2 candidate)
    {
        candidate = ClampToSafeRect(preferredScreenPosition + offset, safeRect);
        return !IsInsideAvoidRects(candidate);
    }

    private Vector2 CalculateEdgeTangent(Rect safeRect, Vector2 screenPosition)
    {
        float leftDistance = Mathf.Abs(screenPosition.x - safeRect.xMin);
        float rightDistance = Mathf.Abs(screenPosition.x - safeRect.xMax);
        float bottomDistance = Mathf.Abs(screenPosition.y - safeRect.yMin);
        float topDistance = Mathf.Abs(screenPosition.y - safeRect.yMax);
        float horizontalDistance = Mathf.Min(leftDistance, rightDistance);
        float verticalDistance = Mathf.Min(bottomDistance, topDistance);

        return horizontalDistance < verticalDistance ? Vector2.up : Vector2.right;
    }

    private Vector2 ClampToSafeRect(Vector2 screenPosition, Rect safeRect)
    {
        return new Vector2(
            Mathf.Clamp(screenPosition.x, safeRect.xMin, safeRect.xMax),
            Mathf.Clamp(screenPosition.y, safeRect.yMin, safeRect.yMax));
    }

    private bool IsInsideAvoidRects(Vector2 screenPosition)
    {
        for (int i = 0; i < _avoidRects.Length; i++)
        {
            RectTransform avoidRectTransform = _avoidRects[i];
            if (avoidRectTransform == null || !avoidRectTransform.gameObject.activeInHierarchy)
            {
                continue;
            }

            Rect avoidRect = CalculateScreenRect(avoidRectTransform);
            float expansion = Mathf.Max(0f, _avoidPadding) + Mathf.Max(0f, _indicatorAvoidRadius);
            avoidRect.xMin -= expansion;
            avoidRect.xMax += expansion;
            avoidRect.yMin -= expansion;
            avoidRect.yMax += expansion;

            if (avoidRect.Contains(screenPosition))
            {
                return true;
            }
        }

        return false;
    }

    private Rect CalculateScreenRect(RectTransform rectTransform)
    {
        rectTransform.GetWorldCorners(_rectWorldCorners);

        Camera uiCamera = _canvas != null && _canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? (_canvas.worldCamera != null ? _canvas.worldCamera : _mainCamera)
            : null;

        Vector2 min = RectTransformUtility.WorldToScreenPoint(uiCamera, _rectWorldCorners[0]);
        Vector2 max = min;
        for (int i = 1; i < _rectWorldCorners.Length; i++)
        {
            Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(uiCamera, _rectWorldCorners[i]);
            min = Vector2.Min(min, screenPoint);
            max = Vector2.Max(max, screenPoint);
        }

        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    private void ApplyOverlapOffset()
    {
        if (_visibleLayouts.Count < 2 || _overlapOffset <= 0f)
        {
            return;
        }

        for (int i = 0; i < _visibleLayouts.Count - 1; i++)
        {
            for (int j = i + 1; j < _visibleLayouts.Count; j++)
            {
                Vector2 firstPosition = _visibleLayouts[i].AnchoredPosition;
                Vector2 secondPosition = _visibleLayouts[j].AnchoredPosition;
                if (Vector2.Distance(firstPosition, secondPosition) > _overlapDistance)
                {
                    continue;
                }

                Vector2 separationDirection = (secondPosition - firstPosition).normalized;
                if (separationDirection.sqrMagnitude <= DIRECTION_EPSILON)
                {
                    separationDirection = Vector2.right;
                }

                Vector2 offset = separationDirection * (_overlapOffset * 0.5f);
                _visibleLayouts[i] = _visibleLayouts[i].WithPosition(firstPosition - offset);
                _visibleLayouts[j] = _visibleLayouts[j].WithPosition(secondPosition + offset);
            }
        }
    }

    private OffscreenIndicatorView GetOrCreateView(OffscreenIndicatorTargetType targetType)
    {
        if (_activeViews.TryGetValue(targetType, out OffscreenIndicatorView existingView) && existingView != null)
        {
            return existingView;
        }

        if (_indicatorPrefab == null || _indicatorPool == null)
        {
            return null;
        }

        OffscreenIndicatorView view = _indicatorPool.Get();
        if (view == null)
        {
            return null;
        }

        view.Initialize(GetIconSprite(targetType));
        _activeViews[targetType] = view;
        return view;
    }

    private Sprite GetIconSprite(OffscreenIndicatorTargetType targetType)
    {
        return targetType switch
        {
            OffscreenIndicatorTargetType.Central => _centralIconSprite,
            OffscreenIndicatorTargetType.Special => _specialIconSprite,
            _ => null
        };
    }

    private void ReleaseViewsWithoutLayout()
    {
        var visibleTypes = new HashSet<OffscreenIndicatorTargetType>();
        for (int i = 0; i < _visibleLayouts.Count; i++)
        {
            visibleTypes.Add(_visibleLayouts[i].Target.TargetType);
        }

        var typesToRelease = new List<OffscreenIndicatorTargetType>();
        foreach (var kvp in _activeViews)
        {
            if (!visibleTypes.Contains(kvp.Key))
            {
                typesToRelease.Add(kvp.Key);
            }
        }

        for (int i = 0; i < typesToRelease.Count; i++)
        {
            ReleaseView(typesToRelease[i]);
        }
    }

    private void ReleaseAllViews()
    {
        var typesToRelease = new List<OffscreenIndicatorTargetType>(_activeViews.Keys);
        for (int i = 0; i < typesToRelease.Count; i++)
        {
            ReleaseView(typesToRelease[i]);
        }
    }

    private void ReleaseView(OffscreenIndicatorTargetType targetType)
    {
        if (!_activeViews.TryGetValue(targetType, out OffscreenIndicatorView view))
        {
            return;
        }

        _activeViews.Remove(targetType);
        if (view != null && _indicatorPool != null)
        {
            _indicatorPool.Release(view);
        }
    }

    #endregion

    #region Dependency Resolution

    private bool ResolveDependencies()
    {
        if (_indicatorPrefab == null)
        {
            return false;
        }

        if (_mainCamera == null || !_mainCamera.isActiveAndEnabled)
        {
            _mainCamera = Camera.main;
        }

        if (_mainCamera == null)
        {
            return false;
        }

        ResolveCanvas();
        if (_canvas == null)
        {
            return false;
        }

        if (_indicatorContainer == null)
        {
            _indicatorContainer = CreateRuntimeContainer(_canvas);
        }

        ApplyContainerRenderOrder();

        if (_mapManager == null)
        {
            _mapManager = FindFirstObjectByType<NetworkMapManager>();
        }

        return _indicatorContainer != null && _mapManager != null;
    }

    private void ResolveCanvas()
    {
        if (_canvas != null && _canvas.isActiveAndEnabled)
        {
            return;
        }

        if (UIManager.Instance != null && UIManager.Instance.MainCanvas != null)
        {
            _canvas = UIManager.Instance.MainCanvas;
            return;
        }

        _canvas = GetComponentInParent<Canvas>();
        if (_canvas == null)
        {
            _canvas = FindFirstObjectByType<Canvas>();
        }
    }

    private RectTransform CreateRuntimeContainer(Canvas canvas)
    {
        if (canvas == null)
        {
            return null;
        }

        var containerObject = new GameObject("OffscreenIndicatorContainer", typeof(RectTransform));
        containerObject.layer = canvas.gameObject.layer;
        RectTransform rectTransform = containerObject.GetComponent<RectTransform>();
        rectTransform.SetParent(canvas.transform, false);
        rectTransform.anchorMin = Vector2.zero;
        rectTransform.anchorMax = Vector2.one;
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;
        rectTransform.pivot = new Vector2(0.5f, 0.5f);
        if (!_placeBehindExistingUi)
        {
            rectTransform.SetAsLastSibling();
        }

        return rectTransform;
    }

    private void ApplyContainerRenderOrder()
    {
        if (!_placeBehindExistingUi || _indicatorContainer == null || _orderedContainer == _indicatorContainer)
        {
            return;
        }

        _indicatorContainer.SetAsFirstSibling();
        _orderedContainer = _indicatorContainer;
    }

    private static Transform ResolveLocalPlayerTransform()
    {
        PlayerCombat localCombat = PlayerUtils.GetLocalPlayerCombat();
        return localCombat != null ? localCombat.transform : null;
    }

    private static float CalculateSqrDistanceXZ(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return (dx * dx) + (dz * dz);
    }

    #endregion
}
