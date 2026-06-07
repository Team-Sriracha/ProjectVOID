using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 서버에서 활성화된 발사체 반사자를 관리합니다.
/// </summary>
public static class ProjectileReflectionRegistry
{
    #region Private Fields

    private static readonly List<NetworkedWeapon> ActiveReflectors = new();

    #endregion

    #region Public Methods

    /// <summary>
    /// 발사체 반사 가능 무기를 등록합니다.
    /// </summary>
    public static void Register(NetworkedWeapon reflector)
    {
        if (reflector == null || ActiveReflectors.Contains(reflector))
        {
            return;
        }

        ActiveReflectors.Add(reflector);
    }

    /// <summary>
    /// 발사체 반사 가능 무기를 해제합니다.
    /// </summary>
    public static void Unregister(NetworkedWeapon reflector)
    {
        if (reflector == null)
        {
            return;
        }

        ActiveReflectors.Remove(reflector);
    }

    /// <summary>
    /// 발사체 이동 세그먼트와 가장 먼저 교차하는 반사영역을 찾습니다.
    /// </summary>
    public static bool TryReflectProjectile(
        Projectile projectile,
        Vector3 segmentStart,
        Vector3 segmentEnd,
        float maxSegmentT,
        out ProjectileReflectionResult result)
    {
        result = default;
        if (projectile == null || ActiveReflectors.Count == 0)
        {
            return false;
        }

        bool found = false;
        float bestT = Mathf.Clamp01(maxSegmentT);

        for (int i = ActiveReflectors.Count - 1; i >= 0; i--)
        {
            NetworkedWeapon reflector = ActiveReflectors[i];
            if (reflector == null)
            {
                ActiveReflectors.RemoveAt(i);
                continue;
            }

            if (!reflector.TryReflectProjectileSegment(projectile, segmentStart, segmentEnd, bestT, out ProjectileReflectionResult candidate))
            {
                continue;
            }

            if (!found || candidate.SegmentT < bestT)
            {
                found = true;
                bestT = Mathf.Clamp01(candidate.SegmentT);
                result = candidate;
            }
        }

        return found;
    }

    #endregion
}
