using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 월드 아이템 드랍 위치와 탄도 속도를 안전하게 계산합니다.
/// </summary>
public static class ItemDropUtility
{
    #region Constants

    public const float DEFAULT_GRAVITY = 9.81f;
    public const float DEFAULT_ITEM_CENTER_HEIGHT = 0.5f;

    private const float DEFAULT_DROP_RADIUS = 0.35f;
    private const float MIN_DROP_DISTANCE = 0.35f;
    private const float NAVMESH_SAMPLE_DISTANCE = 1.75f;
    private const float GROUND_RAY_HEIGHT = 4f;
    private const float GROUND_RAY_DISTANCE = 10f;
    private const float OBSTACLE_SURFACE_OFFSET = 0.08f;
    private const int SAFE_POSITION_ATTEMPTS = 20;

    #endregion

    #region Public Methods

    /// <summary>
    /// 선호 방향과 거리를 기준으로 벽/오브젝트에 끼지 않는 드랍 착지 위치를 찾습니다.
    /// </summary>
    /// <param name="origin">드랍 기준 위치입니다.</param>
    /// <param name="preferredDirection">아이템이 퍼질 선호 방향입니다.</param>
    /// <param name="preferredDistance">선호 착지 거리입니다.</param>
    /// <param name="landingPosition">계산된 착지 중심 위치입니다.</param>
    /// <param name="itemRadius">아이템 충돌 여유 반경입니다.</param>
    /// <param name="obstacleLayers">끼임을 막을 장애물 레이어입니다. 0이면 기본 장애물 레이어를 사용합니다.</param>
    /// <param name="groundLayers">바닥 투영 레이어입니다. 0이면 기본 바닥 레이어를 사용합니다.</param>
    /// <returns>안전 위치를 찾았으면 true입니다.</returns>
    public static bool TryFindSafeDropPosition(
        Vector3 origin,
        Vector3 preferredDirection,
        float preferredDistance,
        out Vector3 landingPosition,
        float itemRadius = DEFAULT_DROP_RADIUS,
        int obstacleLayers = 0,
        int groundLayers = 0)
    {
        landingPosition = origin + Vector3.up * DEFAULT_ITEM_CENTER_HEIGHT;

        Vector3 baseDirection = FlattenDirection(preferredDirection);
        if (baseDirection.sqrMagnitude <= 0.0001f)
        {
            baseDirection = Vector3.forward;
        }

        baseDirection.Normalize();
        float baseDistance = Mathf.Max(preferredDistance, MIN_DROP_DISTANCE);
        int resolvedObstacleLayers = ResolveObstacleLayers(obstacleLayers);
        int resolvedGroundLayers = ResolveGroundLayers(groundLayers);
        float radius = Mathf.Max(0.05f, itemRadius);

        for (int i = 0; i < SAFE_POSITION_ATTEMPTS; i++)
        {
            float angleOffset = GetAlternatingAngleOffset(i);
            float distanceScale = GetDistanceScale(i);
            Vector3 direction = Quaternion.Euler(0f, angleOffset, 0f) * baseDirection;
            float distance = Mathf.Max(MIN_DROP_DISTANCE, baseDistance * distanceScale);
            Vector3 candidate = origin + direction * distance;

            if (!TryProjectToDropSurface(candidate, resolvedGroundLayers, out Vector3 projectedPosition))
            {
                projectedPosition = candidate + Vector3.up * DEFAULT_ITEM_CENTER_HEIGHT;
            }

            if (IsDropPositionSafe(origin, projectedPosition, radius, resolvedObstacleLayers))
            {
                landingPosition = projectedPosition;
                return true;
            }
        }

        Vector3 fallback = origin + baseDirection * Mathf.Max(MIN_DROP_DISTANCE, baseDistance * 0.5f);
        if (TryProjectToDropSurface(fallback, resolvedGroundLayers, out Vector3 fallbackPosition))
        {
            landingPosition = ResolveNearestNonBlockedPosition(fallbackPosition, origin, radius, resolvedObstacleLayers);
            return true;
        }

        landingPosition = origin + Vector3.up * DEFAULT_ITEM_CENTER_HEIGHT;
        return false;
    }

    /// <summary>
    /// 착지 예정 위치가 장애물과 겹치면 주변 안전 위치로 보정합니다.
    /// </summary>
    public static Vector3 ResolveSafeLandingPosition(
        Vector3 desiredPosition,
        Vector3 fallbackOrigin,
        float itemRadius = DEFAULT_DROP_RADIUS,
        int obstacleLayers = 0,
        int groundLayers = 0)
    {
        int resolvedObstacleLayers = ResolveObstacleLayers(obstacleLayers);
        int resolvedGroundLayers = ResolveGroundLayers(groundLayers);
        float radius = Mathf.Max(0.05f, itemRadius);

        Vector3 projectedDesired = TryProjectToDropSurface(desiredPosition, resolvedGroundLayers, out Vector3 projected)
            ? projected
            : desiredPosition;

        if (IsDropPositionSafe(fallbackOrigin, projectedDesired, radius, resolvedObstacleLayers))
        {
            return projectedDesired;
        }

        return ResolveNearestNonBlockedPosition(projectedDesired, fallbackOrigin, radius, resolvedObstacleLayers);
    }

    /// <summary>
    /// 이동 구간에 장애물이 있으면 장애물 앞 안전 착지 위치를 반환합니다.
    /// </summary>
    public static bool TryResolveMovementCollision(
        Vector3 currentPosition,
        Vector3 nextPosition,
        float itemRadius,
        out Vector3 landingPosition,
        int obstacleLayers = 0,
        int groundLayers = 0)
    {
        landingPosition = nextPosition;

        int resolvedObstacleLayers = ResolveObstacleLayers(obstacleLayers);
        if (resolvedObstacleLayers == 0)
        {
            return false;
        }

        Vector3 movement = nextPosition - currentPosition;
        float distance = movement.magnitude;
        if (distance <= 0.001f)
        {
            return false;
        }

        float radius = Mathf.Max(0.05f, itemRadius);
        if (!Physics.SphereCast(
                currentPosition,
                radius,
                movement / distance,
                out RaycastHit hit,
                distance,
                resolvedObstacleLayers,
                QueryTriggerInteraction.Ignore))
        {
            return false;
        }

        Vector3 desiredPosition = hit.point + hit.normal * (radius + OBSTACLE_SURFACE_OFFSET);
        landingPosition = ResolveSafeLandingPosition(
            desiredPosition,
            currentPosition,
            radius,
            resolvedObstacleLayers,
            groundLayers);
        return true;
    }

    /// <summary>
    /// 지정된 착지점에 도달하기 위한 초기 속도를 계산합니다.
    /// </summary>
    public static Vector3 CalculateLaunchVelocity(
        Vector3 spawnPosition,
        Vector3 landingPosition,
        float upwardSpeed,
        float gravity)
    {
        float resolvedGravity = Mathf.Max(0.01f, gravity);
        float resolvedUpwardSpeed = Mathf.Max(0.01f, upwardSpeed);
        float verticalDelta = landingPosition.y - spawnPosition.y;
        float discriminant = resolvedUpwardSpeed * resolvedUpwardSpeed - 2f * resolvedGravity * verticalDelta;
        float flightTime = discriminant > 0f
            ? (resolvedUpwardSpeed + Mathf.Sqrt(discriminant)) / resolvedGravity
            : Mathf.Max(0.2f, resolvedUpwardSpeed / resolvedGravity);

        Vector3 horizontalDelta = landingPosition - spawnPosition;
        horizontalDelta.y = 0f;

        Vector3 horizontalVelocity = horizontalDelta / Mathf.Max(0.1f, flightTime);
        return horizontalVelocity + Vector3.up * resolvedUpwardSpeed;
    }

    /// <summary>
    /// 현재 속도/중력으로 예상되는 수평 비행 거리를 반환합니다.
    /// </summary>
    public static float EstimateHorizontalFlightDistance(
        float horizontalSpeed,
        float upwardSpeed,
        float gravity,
        float spawnHeightDelta)
    {
        float resolvedGravity = Mathf.Max(0.01f, gravity);
        float resolvedUpwardSpeed = Mathf.Max(0.01f, upwardSpeed);
        float discriminant = resolvedUpwardSpeed * resolvedUpwardSpeed + 2f * resolvedGravity * Mathf.Max(0f, spawnHeightDelta);
        float flightTime = (resolvedUpwardSpeed + Mathf.Sqrt(discriminant)) / resolvedGravity;
        return Mathf.Max(MIN_DROP_DISTANCE, horizontalSpeed * flightTime);
    }

    #endregion

    #region Helper Methods

    private static bool TryProjectToDropSurface(Vector3 position, int groundLayers, out Vector3 projectedPosition)
    {
        projectedPosition = position;

        if (NavMesh.SamplePosition(position, out NavMeshHit navMeshHit, NAVMESH_SAMPLE_DISTANCE, NavMesh.AllAreas))
        {
            projectedPosition = navMeshHit.position + Vector3.up * DEFAULT_ITEM_CENTER_HEIGHT;
            return true;
        }

        Vector3 rayOrigin = position + Vector3.up * GROUND_RAY_HEIGHT;
        if (Physics.Raycast(
                rayOrigin,
                Vector3.down,
                out RaycastHit hit,
                GROUND_RAY_DISTANCE,
                groundLayers,
                QueryTriggerInteraction.Ignore))
        {
            projectedPosition = hit.point + Vector3.up * DEFAULT_ITEM_CENTER_HEIGHT;
            return true;
        }

        return false;
    }

    private static bool IsDropPositionSafe(
        Vector3 origin,
        Vector3 position,
        float radius,
        int obstacleLayers)
    {
        if (obstacleLayers != 0 &&
            Physics.CheckSphere(position, radius, obstacleLayers, QueryTriggerInteraction.Ignore))
        {
            return false;
        }

        return !HasObstacleBetween(origin, position, radius, obstacleLayers);
    }

    private static bool HasObstacleBetween(Vector3 origin, Vector3 position, float radius, int obstacleLayers)
    {
        if (obstacleLayers == 0)
        {
            return false;
        }

        Vector3 sampleOrigin = origin + Vector3.up * DEFAULT_ITEM_CENTER_HEIGHT;
        Vector3 direction = position - sampleOrigin;
        float distance = direction.magnitude;
        if (distance <= 0.001f)
        {
            return false;
        }

        return Physics.SphereCast(
            sampleOrigin,
            radius,
            direction / distance,
            out _,
            distance,
            obstacleLayers,
            QueryTriggerInteraction.Ignore);
    }

    private static Vector3 ResolveNearestNonBlockedPosition(
        Vector3 desiredPosition,
        Vector3 origin,
        float radius,
        int obstacleLayers)
    {
        if (obstacleLayers == 0 ||
            !Physics.CheckSphere(desiredPosition, radius, obstacleLayers, QueryTriggerInteraction.Ignore))
        {
            return desiredPosition;
        }

        Vector3 baseDirection = FlattenDirection(desiredPosition - origin);
        if (baseDirection.sqrMagnitude <= 0.0001f)
        {
            baseDirection = Vector3.forward;
        }

        baseDirection.Normalize();
        for (int i = 0; i < SAFE_POSITION_ATTEMPTS; i++)
        {
            Vector3 direction = Quaternion.Euler(0f, GetAlternatingAngleOffset(i), 0f) * baseDirection;
            Vector3 candidate = desiredPosition + direction * (radius * (1.5f + i * 0.25f));
            if (!Physics.CheckSphere(candidate, radius, obstacleLayers, QueryTriggerInteraction.Ignore))
            {
                return candidate;
            }
        }

        return origin + Vector3.up * DEFAULT_ITEM_CENTER_HEIGHT;
    }

    private static Vector3 FlattenDirection(Vector3 direction)
    {
        direction.y = 0f;
        return direction;
    }

    private static float GetAlternatingAngleOffset(int index)
    {
        if (index == 0)
        {
            return 0f;
        }

        int step = (index + 1) / 2;
        float sign = index % 2 == 0 ? -1f : 1f;
        return sign * step * 24f;
    }

    private static float GetDistanceScale(int index)
    {
        int group = index / 6;
        return group switch
        {
            0 => 1f,
            1 => 0.75f,
            2 => 1.25f,
            _ => 0.5f
        };
    }

    private static int ResolveObstacleLayers(int obstacleLayers)
    {
        if (obstacleLayers != 0)
        {
            return obstacleLayers;
        }

        return LayerMask.GetMask("Wall", "MapObject", "LootBox", "DeployableHitbox");
    }

    private static int ResolveGroundLayers(int groundLayers)
    {
        if (groundLayers != 0)
        {
            return groundLayers;
        }

        int mask = LayerMask.GetMask("Ground", "Default");
        return mask != 0 ? mask : Physics.DefaultRaycastLayers;
    }

    #endregion
}
