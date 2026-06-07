using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 로컬 클라이언트 기준 시야 소스와 대상을 평가하는 관리자입니다.
/// 모든 셰이더에서 동작하도록 대상 단위 표시/숨김을 제어합니다.
/// </summary>
[DefaultExecutionOrder(1000)]
public class VisionManager : MonoBehaviour
{
    #region Constants

    private const float FULL_CIRCLE_ANGLE = 359f;
    private const float MIN_UPDATE_INTERVAL = 0.02f;
    private const int PROBE_COUNT = 9;

    #endregion

    #region Static Fields

    private static VisionManager s_instance;

    #endregion

    #region Serialized Fields

    [Header("로컬 팀")]
    [Tooltip("이 클라이언트가 볼 수 있는 팀 마스크입니다. 팀 시스템이 붙으면 런타임에 SetLocalTeamMask로 갱신합니다.")]
    [SerializeField] private int _localTeamMask = 1;

    [Header("성능")]
    [Range(1f, 60f)]
    [SerializeField] private float _visibilityUpdateRate = 15f;
    [SerializeField] private int _maxTargetsPerFrame = 256;

    [Header("기본 장애물")]
    [SerializeField] private LayerMask _defaultObstacleLayers;
    [Min(0f)]
    [SerializeField] private float _defaultSampleHeight = 0.9f;
    [Min(0f)]
    [SerializeField] private float _defaultInterestPadding = 3f;

    [Header("디버그")]
    [SerializeField] private bool _showDebugOverlay;
    [SerializeField] private bool _drawDebugGizmos;

    #endregion

    #region Properties

    public static VisionManager InstanceOrNull => s_instance;
    public int LocalTeamMask => _localTeamMask;
    public int RegisteredSourceCount => _sources.Count;
    public int RelevantSourceCount
    {
        get
        {
            EnsureRelevantSourceCache();
            return _relevantSources.Count;
        }
    }
    public int RegisteredTargetCount => _targets.Count;
    public int LastEvaluatedTargetCount => _lastEvaluatedTargetCount;
    public int LastVisibleTargetCount => _lastVisibleTargetCount;
    public int LastWarmHiddenTargetCount => _lastWarmHiddenTargetCount;
    public int LastFarHiddenTargetCount => _lastFarHiddenTargetCount;
    public bool HasVisibilityBasisReady => HasVisibilityBasis();

    #endregion

    #region Private Fields

    private readonly List<VisionSource> _sources = new();
    private readonly List<VisionSource> _relevantSources = new();
    private readonly List<VisionTarget> _targets = new();
    private readonly Vector3[] _probeBuffer = new Vector3[PROBE_COUNT];
    private float _updateTimer;
    private int _nextTargetIndex;
    private int _lastEvaluatedTargetCount;
    private int _lastVisibleTargetCount;
    private int _lastWarmHiddenTargetCount;
    private int _lastFarHiddenTargetCount;
    private bool _sourceCacheDirty = true;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        if (s_instance != null && s_instance != this)
        {
            Destroy(gameObject);
            return;
        }

        s_instance = this;
    }

    private void LateUpdate()
    {
        float interval = Mathf.Max(MIN_UPDATE_INTERVAL, 1f / Mathf.Max(1f, _visibilityUpdateRate));
        _updateTimer += Time.deltaTime;
        if (_updateTimer < interval)
        {
            return;
        }

        _updateTimer = 0f;
        EvaluateTargets();
    }

    private void OnDestroy()
    {
        if (s_instance == this)
        {
            s_instance = null;
        }
    }

    private void OnGUI()
    {
        if (!_showDebugOverlay || !Application.isPlaying)
        {
            return;
        }

        DrawDebugOverlay();
    }

    private void OnDrawGizmos()
    {
        if (!_drawDebugGizmos || !Application.isPlaying)
        {
            return;
        }

        DrawDebugGizmos();
    }

    #endregion

    #region Registration

    /// <summary>
    /// 시야원을 등록합니다.
    /// </summary>
    public static void RegisterSource(VisionSource source)
    {
        if (source == null) return;

        GetOrCreate().RegisterSourceInternal(source);
    }

    /// <summary>
    /// 시야원을 해제합니다.
    /// </summary>
    public static void UnregisterSource(VisionSource source)
    {
        if (source == null || s_instance == null) return;

        s_instance._sources.Remove(source);
        s_instance._relevantSources.Remove(source);
        s_instance._sourceCacheDirty = true;
    }

    /// <summary>
    /// 시야 대상을 등록합니다.
    /// </summary>
    public static void RegisterTarget(VisionTarget target)
    {
        if (target == null) return;

        GetOrCreate().RegisterTargetInternal(target);
    }

    /// <summary>
    /// 시야 대상을 해제합니다.
    /// </summary>
    public static void UnregisterTarget(VisionTarget target)
    {
        if (target == null || s_instance == null) return;

        s_instance._targets.Remove(target);
    }

    /// <summary>
    /// 시야원 활성/팀 정보가 바뀌었을 때 관련 캐시를 무효화합니다.
    /// </summary>
    public static void InvalidateSourceCache()
    {
        if (s_instance == null)
        {
            return;
        }

        s_instance._sourceCacheDirty = true;
    }

    /// <summary>
    /// 등록된 모든 시야 대상을 즉시 재평가합니다.
    /// </summary>
    public static void EvaluateAllTargetsForClient(bool refreshRenderers = false)
    {
        if (s_instance == null)
        {
            return;
        }

        s_instance.EvaluateAllTargetsImmediately(refreshRenderers);
    }

    /// <summary>
    /// 로컬 클라이언트의 팀 시야 마스크를 설정합니다.
    /// </summary>
    public static void SetLocalTeamMaskForClient(int teamMask)
    {
        GetOrCreate().SetLocalTeamMask(teamMask);
    }

    private static VisionManager GetOrCreate()
    {
        if (s_instance != null)
        {
            return s_instance;
        }

        s_instance = FindFirstObjectByType<VisionManager>();
        if (s_instance != null)
        {
            return s_instance;
        }

        GameObject managerObject = new("VisionManager");
        s_instance = managerObject.AddComponent<VisionManager>();
        return s_instance;
    }

    private void RegisterSourceInternal(VisionSource source)
    {
        if (!_sources.Contains(source))
        {
            _sources.Add(source);
            _sourceCacheDirty = true;
        }
    }

    private void RegisterTargetInternal(VisionTarget target)
    {
        if (!_targets.Contains(target))
        {
            _targets.Add(target);
        }

        target.EvaluateVisibilityImmediately();
    }

    #endregion

    #region Public Methods

    /// <summary>
    /// 로컬 팀 마스크를 갱신합니다.
    /// </summary>
    public void SetLocalTeamMask(int teamMask)
    {
        _localTeamMask = VisionTeamUtility.NormalizeTeamMask(teamMask);
        _sourceCacheDirty = true;
    }

    /// <summary>
    /// 런타임 시야 디버그 표시를 설정합니다.
    /// </summary>
    public void SetDebugVisible(bool showOverlay, bool drawGizmos)
    {
        _showDebugOverlay = showOverlay;
        _drawDebugGizmos = drawGizmos;
    }

    /// <summary>
    /// 좌표가 정확 시야 안인지 반환합니다.
    /// </summary>
    public bool IsPointVisible(Vector3 worldPosition)
    {
        if (!HasVisibilityBasis())
        {
            return false;
        }

        if (IsVisibleByLocalFOV(worldPosition))
        {
            return true;
        }

        return IsVisibleByRegisteredSources(worldPosition);
    }

    /// <summary>
    /// 콜라이더가 정확 시야 안인지 반환합니다.
    /// </summary>
    public bool IsColliderVisible(Collider collider)
    {
        if (collider == null)
        {
            return false;
        }

        return IsBoundsVisible(collider.bounds, collider);
    }

    /// <summary>
    /// 대상의 현재 시야 상태를 계산합니다.
    /// </summary>
    public VisionVisibilityState GetVisibilityState(VisionTarget target)
    {
        if (target == null)
        {
            return VisionVisibilityState.FarHidden;
        }

        if (!HasVisibilityBasis())
        {
            return VisionVisibilityState.FarHidden;
        }

        Collider targetCollider = target.TargetCollider;
        Bounds bounds = targetCollider != null
            ? targetCollider.bounds
            : new Bounds(target.transform.position, Vector3.one);

        if (!IsBoundsInsideInterest(bounds))
        {
            return VisionVisibilityState.FarHidden;
        }

        return IsBoundsVisible(bounds, targetCollider)
            ? VisionVisibilityState.Visible
            : VisionVisibilityState.WarmHidden;
    }

    #endregion

    #region Evaluation

    private void EvaluateTargets()
    {
        if (_targets.Count == 0)
        {
            return;
        }

        RefreshRelevantSources();

        int evaluatedCount = 0;
        int targetLimit = Mathf.Min(_targets.Count, Mathf.Max(1, _maxTargetsPerFrame));
        _lastEvaluatedTargetCount = 0;
        _lastVisibleTargetCount = 0;
        _lastWarmHiddenTargetCount = 0;
        _lastFarHiddenTargetCount = 0;

        while (evaluatedCount < targetLimit && _targets.Count > 0)
        {
            if (_nextTargetIndex >= _targets.Count)
            {
                _nextTargetIndex = 0;
            }

            VisionTarget target = _targets[_nextTargetIndex];
            if (target == null)
            {
                _targets.RemoveAt(_nextTargetIndex);
                continue;
            }

            VisionVisibilityState state = GetVisibilityState(target);
            target.ApplyVisibilityState(state);
            CountEvaluatedState(state);
            _nextTargetIndex++;
            evaluatedCount++;
        }
    }

    private void EvaluateAllTargetsImmediately(bool refreshRenderers)
    {
        if (_targets.Count == 0)
        {
            return;
        }

        RefreshRelevantSources();
        _lastEvaluatedTargetCount = 0;
        _lastVisibleTargetCount = 0;
        _lastWarmHiddenTargetCount = 0;
        _lastFarHiddenTargetCount = 0;

        for (int i = _targets.Count - 1; i >= 0; i--)
        {
            VisionTarget target = _targets[i];
            if (target == null)
            {
                _targets.RemoveAt(i);
                continue;
            }

            if (refreshRenderers)
            {
                target.RefreshRenderers();
            }

            VisionVisibilityState state = GetVisibilityState(target);
            target.ApplyVisibilityState(state);
            CountEvaluatedState(state);
        }

        _nextTargetIndex = 0;
    }

    #endregion

    #region Visibility Checks

    private bool IsBoundsVisible(Bounds bounds, Collider targetCollider)
    {
        int probeCount = FillProbeBuffer(bounds);
        for (int i = 0; i < probeCount; i++)
        {
            if (IsPointVisible(_probeBuffer[i]))
            {
                return true;
            }
        }

        if (targetCollider != null && IsPointVisible(targetCollider.ClosestPoint(bounds.center)))
        {
            return true;
        }

        return false;
    }

    private bool IsBoundsInsideInterest(Bounds bounds)
    {
        int probeCount = FillProbeBuffer(bounds);
        for (int i = 0; i < probeCount; i++)
        {
            if (IsPointInsideLocalFOVInterest(_probeBuffer[i]) || IsPointInsideRegisteredSourceInterest(_probeBuffer[i]))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsVisibleByLocalFOV(Vector3 worldPosition)
    {
        FOVController localFOV = FOVController.LocalInstance;
        return localFOV != null && localFOV.IsInsideFOV(worldPosition);
    }

    private bool IsVisibleByRegisteredSources(Vector3 worldPosition)
    {
        EnsureRelevantSourceCache();

        for (int i = 0; i < _relevantSources.Count; i++)
        {
            VisionSource source = _relevantSources[i];
            if (CanSourceSeePoint(source, worldPosition))
            {
                return true;
            }
        }

        return false;
    }

    private bool HasVisibilityBasis()
    {
        if (FOVController.LocalInstance != null)
        {
            return true;
        }

        EnsureRelevantSourceCache();
        return _relevantSources.Count > 0;
    }

    private bool CanSourceSeePoint(VisionSource source, Vector3 worldPosition)
    {
        if (source == null || !source.IsRelevantForTeam(_localTeamMask))
        {
            return false;
        }

        Vector3 sourcePosition = source.Position;
        Vector3 offset = worldPosition - sourcePosition;
        offset.y = 0f;

        float range = Mathf.Max(0f, source.Range);
        if (offset.sqrMagnitude > range * range)
        {
            return false;
        }

        if (source.Angle < FULL_CIRCLE_ANGLE && offset.sqrMagnitude > 0.0001f)
        {
            if (!IsWithinHorizontalAngle(source.Forward, offset, source.Angle * 0.5f))
            {
                return false;
            }
        }

        return source.IgnoreObstacles || HasLineOfSight(source, worldPosition);
    }

    private bool IsPointInsideLocalFOVInterest(Vector3 worldPosition)
    {
        FOVController localFOV = FOVController.LocalInstance;
        if (localFOV == null || localFOV.StateSnapshot == null || !localFOV.StateSnapshot.HasData)
        {
            return false;
        }

        Vector3 origin = localFOV.StateSnapshot.Origin;
        Vector3 offset = worldPosition - origin;
        offset.y = 0f;

        float interestRange = localFOV.StateSnapshot.CurrentRange + _defaultInterestPadding;
        if (offset.sqrMagnitude > interestRange * interestRange)
        {
            return false;
        }

        return FOVVisibilityQuery.IsInside(localFOV.StateSnapshot, worldPosition, _defaultInterestPadding);
    }

    private bool IsPointInsideRegisteredSourceInterest(Vector3 worldPosition)
    {
        EnsureRelevantSourceCache();

        for (int i = 0; i < _relevantSources.Count; i++)
        {
            VisionSource source = _relevantSources[i];
            if (IsPointInsideSourceInterest(source, worldPosition))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsPointInsideSourceInterest(VisionSource source, Vector3 worldPosition)
    {
        Vector3 offset = worldPosition - source.Position;
        offset.y = 0f;

        float padding = Mathf.Max(_defaultInterestPadding, source.InterestPadding);
        float interestRange = source.Range + padding;
        if (offset.sqrMagnitude > interestRange * interestRange)
        {
            return false;
        }

        if (source.Angle >= FULL_CIRCLE_ANGLE || offset.sqrMagnitude <= 0.0001f)
        {
            return true;
        }

        return IsWithinHorizontalAngle(source.Forward, offset, source.Angle * 0.5f + 8f);
    }

    private bool HasLineOfSight(VisionSource source, Vector3 worldPosition)
    {
        float sampleHeight = source.SampleHeight > 0f ? source.SampleHeight : _defaultSampleHeight;
        Vector3 start = source.Position + Vector3.up * sampleHeight;
        Vector3 end = worldPosition + Vector3.up * sampleHeight;
        Vector3 direction = end - start;
        float distance = direction.magnitude;
        if (distance <= 0.001f)
        {
            return true;
        }

        LayerMask obstacleLayers = source.ObstacleLayers.value != 0 ? source.ObstacleLayers : _defaultObstacleLayers;
        if (obstacleLayers.value == 0)
        {
            return true;
        }

        return !Physics.Raycast(start, direction / distance, distance, obstacleLayers, QueryTriggerInteraction.Ignore);
    }

    private int FillProbeBuffer(Bounds bounds)
    {
        Vector3 center = bounds.center;
        Vector3 min = bounds.min;
        Vector3 max = bounds.max;

        _probeBuffer[0] = center;
        _probeBuffer[1] = new Vector3(min.x, center.y, min.z);
        _probeBuffer[2] = new Vector3(max.x, center.y, min.z);
        _probeBuffer[3] = new Vector3(min.x, center.y, max.z);
        _probeBuffer[4] = new Vector3(max.x, center.y, max.z);
        _probeBuffer[5] = new Vector3(center.x, min.y, center.z);
        _probeBuffer[6] = new Vector3(center.x, max.y, center.z);
        _probeBuffer[7] = new Vector3(min.x, max.y, min.z);
        _probeBuffer[8] = new Vector3(max.x, max.y, max.z);
        return PROBE_COUNT;
    }

    private void EnsureRelevantSourceCache()
    {
        if (!_sourceCacheDirty)
        {
            return;
        }

        RefreshRelevantSources();
    }

    private void RefreshRelevantSources()
    {
        _relevantSources.Clear();
        for (int i = _sources.Count - 1; i >= 0; i--)
        {
            VisionSource source = _sources[i];
            if (source == null)
            {
                _sources.RemoveAt(i);
                continue;
            }

            if (IsRelevantClientSource(source))
            {
                _relevantSources.Add(source);
            }
        }

        _sourceCacheDirty = false;
    }

    private bool IsRelevantClientSource(VisionSource source)
    {
        if (source == null || !source.IsRelevantForTeam(_localTeamMask))
        {
            return false;
        }

        // 플레이어 VisionSource는 서버 검증용 데이터입니다.
        // 클라이언트 표현은 LocalInstance의 FOV 스냅샷으로만 처리해야 원격/봇 플레이어가 자기 자신을 밝히지 않습니다.
        return source.SourceType != VisionSourceType.Player;
    }

    private void CountEvaluatedState(VisionVisibilityState state)
    {
        _lastEvaluatedTargetCount++;
        switch (state)
        {
            case VisionVisibilityState.Visible:
                _lastVisibleTargetCount++;
                break;
            case VisionVisibilityState.WarmHidden:
                _lastWarmHiddenTargetCount++;
                break;
            default:
                _lastFarHiddenTargetCount++;
                break;
        }
    }

    private void DrawDebugOverlay()
    {
        EnsureRelevantSourceCache();

        const float width = 280f;
        GUILayout.BeginArea(new Rect(12f, 90f, width, 180f), GUI.skin.box);
        GUILayout.Label("Vision Debug");
        GUILayout.Label($"Team Mask: {_localTeamMask}");
        GUILayout.Label($"Sources: {_sources.Count} / Relevant: {_relevantSources.Count}");
        GUILayout.Label($"Targets: {_targets.Count} / Eval: {_lastEvaluatedTargetCount}");
        GUILayout.Label($"Visible: {_lastVisibleTargetCount}");
        GUILayout.Label($"Warm Hidden: {_lastWarmHiddenTargetCount}");
        GUILayout.Label($"Far Hidden: {_lastFarHiddenTargetCount}");

        FOVController localFov = FOVController.LocalInstance;
        if (localFov != null && localFov.StateSnapshot != null)
        {
            GUILayout.Label($"Local FOV: {localFov.StateSnapshot.CurrentRange:0.0}m / {localFov.StateSnapshot.CurrentAngle:0}deg");
        }

        GUILayout.EndArea();
    }

    private void DrawDebugGizmos()
    {
        EnsureRelevantSourceCache();

        for (int i = 0; i < _relevantSources.Count; i++)
        {
            VisionSource source = _relevantSources[i];
            if (source == null)
            {
                continue;
            }

            Gizmos.color = source.SourceType == VisionSourceType.SecurityCamera
                ? new Color(0.1f, 0.8f, 1f, 0.7f)
                : new Color(0.3f, 1f, 0.25f, 0.7f);
            DrawSourceGizmo(source);
        }
    }

    private static void DrawSourceGizmo(VisionSource source)
    {
        Vector3 origin = source.Position;
        float range = Mathf.Max(0f, source.Range);
        if (source.Angle >= FULL_CIRCLE_ANGLE)
        {
            DrawCircle(origin, range, 48);
            return;
        }

        Vector3 forward = source.Forward;
        float halfAngle = source.Angle * 0.5f;
        Vector3 left = RotateFlatForward(forward, -halfAngle) * range;
        Vector3 right = RotateFlatForward(forward, halfAngle) * range;
        Gizmos.DrawLine(origin, origin + left);
        Gizmos.DrawLine(origin, origin + right);

        const int segmentCount = 24;
        Vector3 previous = origin + left;
        for (int i = 1; i <= segmentCount; i++)
        {
            float t = (float)i / segmentCount;
            float angle = Mathf.Lerp(-halfAngle, halfAngle, t);
            Vector3 next = origin + RotateFlatForward(forward, angle) * range;
            Gizmos.DrawLine(previous, next);
            previous = next;
        }
    }

    private static void DrawCircle(Vector3 origin, float radius, int segmentCount)
    {
        if (radius <= 0f || segmentCount < 3)
        {
            return;
        }

        Vector3 previous = origin + Vector3.forward * radius;
        for (int i = 1; i <= segmentCount; i++)
        {
            float angle = (360f * i) / segmentCount;
            Vector3 next = origin + RotateFlatForward(Vector3.forward, angle) * radius;
            Gizmos.DrawLine(previous, next);
            previous = next;
        }
    }

    private static Vector3 RotateFlatForward(Vector3 forward, float degrees)
    {
        forward.y = 0f;
        if (forward.sqrMagnitude <= 0.0001f)
        {
            forward = Vector3.forward;
        }

        forward.Normalize();
        float radians = degrees * Mathf.Deg2Rad;
        float sin = Mathf.Sin(radians);
        float cos = Mathf.Cos(radians);
        return new Vector3(
            (forward.x * cos) + (forward.z * sin),
            0f,
            (-forward.x * sin) + (forward.z * cos));
    }

    private static bool IsWithinHorizontalAngle(Vector3 forward, Vector3 offset, float halfAngleDegrees)
    {
        Vector3 flatForward = forward;
        flatForward.y = 0f;
        if (flatForward.sqrMagnitude <= 0.0001f)
        {
            flatForward = Vector3.forward;
        }

        Vector3 flatOffset = offset;
        flatOffset.y = 0f;
        if (flatOffset.sqrMagnitude <= 0.0001f)
        {
            return true;
        }

        float dot = Vector3.Dot(flatForward.normalized, flatOffset.normalized);
        float threshold = Mathf.Cos(Mathf.Clamp(halfAngleDegrees, 0f, 180f) * Mathf.Deg2Rad);
        return dot >= threshold;
    }

    #endregion
}
