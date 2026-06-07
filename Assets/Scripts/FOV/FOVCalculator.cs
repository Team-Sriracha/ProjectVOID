using UnityEngine;

/// <summary>
/// FOV 레이캐스트를 수행합니다.
/// </summary>
public class FOVCalculator
{
    #region Constants

    private const int MAX_RAY_COUNT = 240;
    private const float DEFAULT_EDGE_REFINEMENT_THRESHOLD = 1.0f;
    private const int DEFAULT_EDGE_REFINEMENT_ITERATIONS = 3;
    private const float HIT_EPSILON = 0.05f;
    private const float OPEN_EDGE_PRESERVE_RATIO = 0.65f;

    #endregion

    #region Private Fields

    private LayerMask _obstacleLayers;
    private float[] _hitDistanceBuffer = new float[MAX_RAY_COUNT + 1];
    private bool _enableEdgeRefinement = true;
    private float _edgeRefinementDistanceThreshold = DEFAULT_EDGE_REFINEMENT_THRESHOLD;
    private int _edgeRefinementIterations = DEFAULT_EDGE_REFINEMENT_ITERATIONS;

    #endregion

    #region Initialization

    public void Initialize(LayerMask obstacleLayers)
    {
        _obstacleLayers = obstacleLayers;
    }

    /// <summary>
    /// 벽/문 모서리 경계 보정 품질을 설정합니다.
    /// </summary>
    public void ConfigureEdgeRefinement(bool enabled, float distanceThreshold, int iterations)
    {
        _enableEdgeRefinement = enabled;
        _edgeRefinementDistanceThreshold = Mathf.Max(0.05f, distanceThreshold);
        _edgeRefinementIterations = Mathf.Clamp(iterations, 1, 4);
    }

    #endregion

    #region FOV Calculation

    public float[] CalculateCircularFOV(Vector3 origin, Vector3 forward, float radius, int rayCount, float height,
        float[] rayMaxDistances = null)
    {
        return CalculateFOV(origin, forward, radius, -180f, 180f, rayCount, height, rayMaxDistances);
    }

    public float[] CalculateFanFOV(Vector3 origin, Vector3 forward, float range, float angle, int rayCount, float height,
        float[] rayMaxDistances = null)
    {
        float halfAngle = angle * 0.5f;
        return CalculateFOV(origin, forward, range, -halfAngle, halfAngle, rayCount, height, rayMaxDistances);
    }

    private float[] CalculateFOV(Vector3 origin, Vector3 forward, float maxRange,
        float startAngle, float endAngle, int rayCount, float height, float[] rayMaxDistances = null)
    {
        rayCount = NormalizeRayCount(rayCount);
        EnsureBufferSize(rayCount);
        InitializeRayMaxDistances(rayMaxDistances, rayCount + 1, maxRange);

        Vector3 rayStart = origin + Vector3.up * height;
        Vector3 baseForward = GetFlatForward(forward);
        float angleStep = (endAngle - startAngle) / rayCount;

        for (int i = 0; i <= rayCount; i++)
        {
            float currentAngle = startAngle + (angleStep * i);
            Vector3 direction = RotateFlatForward(baseForward, currentAngle);
            float hitDistance = PerformRaycast(rayStart, direction, maxRange, origin);
            _hitDistanceBuffer[i] = hitDistance;
            SetRayMaxDistance(rayMaxDistances, i, maxRange);
        }

        if (_enableEdgeRefinement)
        {
            RefineDiscontinuousEdges(rayStart, baseForward, origin, maxRange, startAngle, angleStep, rayCount, rayMaxDistances);
        }

        return _hitDistanceBuffer;
    }

    #endregion

    #region Edge Refinement

    private void RefineDiscontinuousEdges(Vector3 rayStart, Vector3 baseForward, Vector3 origin,
        float maxRange, float startAngle, float angleStep, int rayCount, float[] rayMaxDistances)
    {
        for (int i = 0; i < rayCount; i++)
        {
            float leftDistance = _hitDistanceBuffer[i];
            float rightDistance = _hitDistanceBuffer[i + 1];
            if (Mathf.Abs(leftDistance - rightDistance) < _edgeRefinementDistanceThreshold)
            {
                continue;
            }

            RefineEdgePair(rayStart, baseForward, origin, maxRange, startAngle + angleStep * i, angleStep, i, rayMaxDistances);
        }
    }

    private void RefineEdgePair(Vector3 rayStart, Vector3 baseForward, Vector3 origin,
        float maxRange, float leftAngle, float angleStep, int leftIndex, float[] rayMaxDistances)
    {
        int rightIndex = leftIndex + 1;
        float leftDistance = _hitDistanceBuffer[leftIndex];
        float rightDistance = _hitDistanceBuffer[rightIndex];
        bool leftIsBlocked = IsBlockedDistance(leftDistance, maxRange);
        bool rightIsBlocked = IsBlockedDistance(rightDistance, maxRange);

        if (leftIsBlocked == rightIsBlocked)
        {
            return;
        }

        float blockedAngle = leftIsBlocked ? leftAngle : leftAngle + angleStep;
        float openAngle = leftIsBlocked ? leftAngle + angleStep : leftAngle;
        float blockedDistance = leftIsBlocked ? leftDistance : rightDistance;

        for (int i = 0; i < _edgeRefinementIterations; i++)
        {
            float midAngle = (blockedAngle + openAngle) * 0.5f;
            float midDistance = PerformRaycast(rayStart, RotateFlatForward(baseForward, midAngle), maxRange, origin);
            if (IsBlockedDistance(midDistance, maxRange))
            {
                blockedAngle = midAngle;
                blockedDistance = Mathf.Max(blockedDistance, midDistance);
            }
            else
            {
                openAngle = midAngle;
            }
        }

        // 같은 세그먼트 수를 유지하면서 모서리 근처 차이를 줄여 문/벽 절단부의 급격한 삼각형 변화를 완화합니다.
        float softenedOpenDistance = Mathf.Lerp(blockedDistance, maxRange, OPEN_EDGE_PRESERVE_RATIO);
        if (leftIsBlocked)
        {
            _hitDistanceBuffer[rightIndex] = Mathf.Min(_hitDistanceBuffer[rightIndex], softenedOpenDistance);
            SetRayMaxDistance(rayMaxDistances, rightIndex, _hitDistanceBuffer[rightIndex]);
        }
        else
        {
            _hitDistanceBuffer[leftIndex] = Mathf.Min(_hitDistanceBuffer[leftIndex], softenedOpenDistance);
            SetRayMaxDistance(rayMaxDistances, leftIndex, _hitDistanceBuffer[leftIndex]);
        }
    }

    private static bool IsBlockedDistance(float distance, float maxRange)
    {
        return distance < maxRange - HIT_EPSILON;
    }

    #endregion

    #region Helper Methods

    private void EnsureBufferSize(int rayCount)
    {
        int requiredLength = rayCount + 1;
        if (_hitDistanceBuffer.Length != requiredLength)
        {
            _hitDistanceBuffer = new float[requiredLength];
        }
    }

    private static int NormalizeRayCount(int rayCount)
    {
        return Mathf.Clamp(rayCount, 1, MAX_RAY_COUNT);
    }

    private static void InitializeRayMaxDistances(float[] rayMaxDistances, int count, float fallbackDistance)
    {
        if (rayMaxDistances == null)
        {
            return;
        }

        int clampedCount = Mathf.Min(count, rayMaxDistances.Length);
        for (int i = 0; i < clampedCount; i++)
        {
            rayMaxDistances[i] = fallbackDistance;
        }
    }

    private static void SetRayMaxDistance(float[] rayMaxDistances, int index, float maxDistance)
    {
        if (rayMaxDistances == null || index >= rayMaxDistances.Length)
        {
            return;
        }

        rayMaxDistances[index] = maxDistance;
    }

    private static Vector3 GetFlatForward(Vector3 forward)
    {
        forward.y = 0f;
        if (forward.sqrMagnitude <= 0.0001f)
        {
            return Vector3.forward;
        }

        return forward.normalized;
    }

    private static Vector3 RotateFlatForward(Vector3 forward, float degrees)
    {
        float radians = degrees * Mathf.Deg2Rad;
        float sin = Mathf.Sin(radians);
        float cos = Mathf.Cos(radians);
        return new Vector3(
            (forward.x * cos) + (forward.z * sin),
            0f,
            (-forward.x * sin) + (forward.z * cos));
    }

    private float PerformRaycast(Vector3 rayStart, Vector3 direction, float maxRange, Vector3 origin)
    {
        if (Physics.Raycast(rayStart, direction, out RaycastHit hit, maxRange, _obstacleLayers, QueryTriggerInteraction.Ignore))
        {
            Vector2 originXZ = new(origin.x, origin.z);
            Vector2 hitXZ = new(hit.point.x, hit.point.z);
            return Vector2.Distance(originXZ, hitXZ);
        }

        return maxRange;
    }

    #endregion
}
