using UnityEngine;

/// <summary>
/// 포물선 조준 예측과 실제 발사체 이동 계산을 공용으로 제공합니다.
/// </summary>
public static class BallisticTrajectoryUtility
{
    #region Public Methods

    /// <summary>
    /// 평면 조준 방향과 탄도 파라미터로 초기 속도를 계산합니다.
    /// </summary>
    public static Vector3 GetInitialVelocity(Vector3 aimDirection, float launchSpeed, float launchHeight)
    {
        Vector3 flatDirection = new Vector3(aimDirection.x, 0f, aimDirection.z);
        if (flatDirection.sqrMagnitude <= 0.0001f)
        {
            flatDirection = Vector3.forward;
        }

        return flatDirection.normalized * Mathf.Max(launchSpeed, 0.01f) + Vector3.up * Mathf.Max(launchHeight, 0f);
    }

    /// <summary>
    /// 포물선 경로를 샘플링합니다.
    /// </summary>
    public static int SampleTrajectory(
        Vector3 origin,
        Vector3 aimDirection,
        float launchSpeed,
        float launchHeight,
        float gravity,
        float maxLifetime,
        int sampleCount,
        int collisionMask,
        Vector3[] positions,
        out bool hit,
        out Vector3 hitPoint,
        out Vector3 hitNormal,
        float maxTravelDistance = -1f)
    {
        hit = false;
        hitPoint = origin;
        hitNormal = Vector3.up;

        if (positions == null || positions.Length == 0)
        {
            return 0;
        }

        int clampedSampleCount = Mathf.Clamp(sampleCount, 2, positions.Length);
        float safeLifetime = Mathf.Max(maxLifetime, 0.1f);
        float safeGravity = Mathf.Max(gravity, 0.01f);
        float deltaTime = safeLifetime / (clampedSampleCount - 1);

        Vector3 currentPosition = origin;
        Vector3 currentVelocity = GetInitialVelocity(aimDirection, launchSpeed, launchHeight);
        positions[0] = origin;

        for (int i = 1; i < clampedSampleCount; i++)
        {
            Vector3 nextPosition = GetNextPosition(currentPosition, currentVelocity, safeGravity, deltaTime);

            if (Physics.Linecast(currentPosition, nextPosition, out RaycastHit raycastHit, collisionMask, QueryTriggerInteraction.Ignore))
            {
                if (maxTravelDistance > 0f &&
                    TryClampPointToTravelDistance(origin, currentPosition, raycastHit.point, maxTravelDistance, out Vector3 clampedHitPoint))
                {
                    hit = true;
                    hitPoint = clampedHitPoint;
                    hitNormal = Vector3.up;
                    positions[i] = clampedHitPoint;
                    return i + 1;
                }

                hit = true;
                hitPoint = raycastHit.point;
                hitNormal = raycastHit.normal;
                positions[i] = raycastHit.point;
                return i + 1;
            }

            if (maxTravelDistance > 0f &&
                TryClampPointToTravelDistance(origin, currentPosition, nextPosition, maxTravelDistance, out Vector3 clampedPoint))
            {
                hit = true;
                hitPoint = clampedPoint;
                hitNormal = Vector3.up;
                positions[i] = clampedPoint;
                return i + 1;
            }

            positions[i] = nextPosition;
            currentPosition = nextPosition;
            currentVelocity = GetNextVelocity(currentVelocity, safeGravity, deltaTime);
        }

        hitPoint = positions[clampedSampleCount - 1];
        return clampedSampleCount;
    }

    /// <summary>
    /// 최대 사거리 기반의 포물선 예측 시간을 계산합니다.
    /// </summary>
    public static float EstimateFlightDuration(float launchSpeed, float launchHeight, float gravity, float maxRange)
    {
        float safeLaunchSpeed = Mathf.Max(launchSpeed, 0.01f);
        float safeGravity = Mathf.Max(gravity, 0.01f);
        float safeRange = Mathf.Max(maxRange, 0.1f);

        float horizontalTravelTime = safeRange / safeLaunchSpeed;
        float verticalTravelTime = (2f * Mathf.Max(launchHeight, 0f)) / safeGravity;

        return Mathf.Max(horizontalTravelTime, verticalTravelTime, 0.5f) + 0.25f;
    }

    /// <summary>
    /// 거리 비율에 따라 포물선 시작 높이를 계산합니다.
    /// 가까울수록 낮고, 멀수록 높아집니다.
    /// </summary>
    public static float GetLaunchHeightByDistance(float maxLaunchHeight, float distanceNormalized)
    {
        float safeMaxLaunchHeight = Mathf.Max(maxLaunchHeight, 0f);
        float clampedNormalized = Mathf.Clamp01(distanceNormalized);
        return Mathf.SmoothStep(0f, safeMaxLaunchHeight, clampedNormalized);
    }

    /// <summary>
    /// 목표 지점에 도달하기 위한 포물선 발사 해를 구합니다.
    /// </summary>
    public static bool TrySolveLaunchToTarget(
        Vector3 origin,
        Vector3 target,
        float launchHeight,
        float gravity,
        out Vector3 aimDirection,
        out float horizontalSpeed)
    {
        aimDirection = Vector3.forward;
        horizontalSpeed = 0f;

        Vector3 horizontalOffset = new Vector3(target.x - origin.x, 0f, target.z - origin.z);
        float horizontalDistance = horizontalOffset.magnitude;
        float safeGravity = Mathf.Max(gravity, 0.01f);
        float verticalVelocity = Mathf.Max(launchHeight, 0f);
        float deltaY = target.y - origin.y;

        float discriminant = (verticalVelocity * verticalVelocity) - (2f * safeGravity * deltaY);
        if (discriminant < 0f)
        {
            return false;
        }

        float sqrtDiscriminant = Mathf.Sqrt(discriminant);
        float timeA = (verticalVelocity + sqrtDiscriminant) / safeGravity;
        float timeB = (verticalVelocity - sqrtDiscriminant) / safeGravity;
        float flightTime = Mathf.Max(timeA, timeB);

        if (flightTime <= 0.0001f)
        {
            return false;
        }

        aimDirection = horizontalDistance > 0.0001f
            ? horizontalOffset / horizontalDistance
            : Vector3.forward;
        horizontalSpeed = horizontalDistance / flightTime;
        return true;
    }

    /// <summary>
    /// 다음 위치를 계산합니다.
    /// </summary>
    public static Vector3 GetNextPosition(Vector3 currentPosition, Vector3 currentVelocity, float gravity, float deltaTime)
    {
        Vector3 gravityVector = Vector3.down * Mathf.Max(gravity, 0.01f);
        return currentPosition + currentVelocity * deltaTime + gravityVector * (0.5f * deltaTime * deltaTime);
    }

    /// <summary>
    /// 다음 속도를 계산합니다.
    /// </summary>
    public static Vector3 GetNextVelocity(Vector3 currentVelocity, float gravity, float deltaTime)
    {
        return currentVelocity + Vector3.down * Mathf.Max(gravity, 0.01f) * deltaTime;
    }

    private static bool TryClampPointToTravelDistance(
        Vector3 origin,
        Vector3 segmentStart,
        Vector3 segmentEnd,
        float maxTravelDistance,
        out Vector3 clampedPoint)
    {
        clampedPoint = segmentEnd;

        float startDistance = Vector3.Distance(origin, segmentStart);
        float endDistance = Vector3.Distance(origin, segmentEnd);
        if (startDistance > maxTravelDistance || endDistance < maxTravelDistance)
        {
            return false;
        }

        float distanceDelta = endDistance - startDistance;
        float t = distanceDelta <= 0.0001f
            ? 0f
            : Mathf.Clamp01((maxTravelDistance - startDistance) / distanceDelta);
        clampedPoint = Vector3.Lerp(segmentStart, segmentEnd, t);
        return true;
    }

    #endregion
}
