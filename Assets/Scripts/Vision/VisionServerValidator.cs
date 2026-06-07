using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 서버 권한 로직에서 사용할 수 있는 시야 검증 유틸리티입니다.
/// 클라이언트의 fog/페이드 표현과 분리되어 순수 시야 판정만 수행합니다.
/// </summary>
public static class VisionServerValidator
{
    #region Constants

    private const float FULL_CIRCLE_ANGLE = 359f;
    private const float DEFAULT_SAMPLE_HEIGHT = 0.9f;

    #endregion

    #region Public Methods

    /// <summary>
    /// 주어진 시야원 목록 중 하나라도 대상 좌표를 볼 수 있는지 서버 기준으로 판정합니다.
    /// </summary>
    public static bool IsPointVisibleFromSources(IEnumerable<VisionSource> sources, Vector3 worldPosition, int observerTeamMask)
    {
        if (sources == null)
        {
            return false;
        }

        foreach (VisionSource source in sources)
        {
            if (CanSourceSeePoint(source, worldPosition, observerTeamMask))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 단일 시야원이 대상 좌표를 볼 수 있는지 서버 기준으로 판정합니다.
    /// </summary>
    public static bool CanSourceSeePoint(VisionSource source, Vector3 worldPosition, int observerTeamMask)
    {
        if (source == null || !source.IsRelevantForTeam(observerTeamMask))
        {
            return false;
        }

        Vector3 offset = worldPosition - source.Position;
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

    /// <summary>
    /// 시야 차폐 레이어를 기준으로 두 지점 사이가 막혀 있는지 확인합니다.
    /// </summary>
    public static bool HasLineOfSight(VisionSource source, Vector3 worldPosition)
    {
        if (source == null)
        {
            return false;
        }

        LayerMask obstacleLayers = source.ObstacleLayers;
        if (obstacleLayers.value == 0)
        {
            return true;
        }

        float sampleHeight = source.SampleHeight > 0f ? source.SampleHeight : DEFAULT_SAMPLE_HEIGHT;
        Vector3 start = source.Position + Vector3.up * sampleHeight;
        Vector3 end = worldPosition + Vector3.up * sampleHeight;
        Vector3 direction = end - start;
        float distance = direction.magnitude;
        if (distance <= 0.001f)
        {
            return true;
        }

        return !Physics.Raycast(start, direction / distance, distance, obstacleLayers, QueryTriggerInteraction.Ignore);
    }

    #endregion

    #region Helper Methods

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
