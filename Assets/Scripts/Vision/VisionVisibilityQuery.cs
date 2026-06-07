using UnityEngine;

/// <summary>
/// UI와 연출 코드가 구체적인 FOV 구현에 직접 의존하지 않도록 하는 가시성 질의 Facade입니다.
/// 서버 권한 판정은 클라이언트 표현 상태에 의존하지 말고 VisionServerValidator를 사용해야 합니다.
/// </summary>
public static class VisionVisibilityQuery
{
    #region Public Methods

    /// <summary>
    /// 월드 좌표가 로컬 클라이언트 기준 시야 안인지 반환합니다.
    /// </summary>
    public static bool IsPointVisible(Vector3 worldPosition)
    {
        VisionManager manager = VisionManager.InstanceOrNull;
        if (manager != null)
        {
            return manager.IsPointVisible(worldPosition);
        }

        return FOVController.LocalInstance == null || FOVController.LocalInstance.IsInsideFOV(worldPosition);
    }

    /// <summary>
    /// 로컬 클라이언트에서 시야 판정 기준이 준비되었는지 반환합니다.
    /// </summary>
    public static bool HasVisibilityBasis()
    {
        VisionManager manager = VisionManager.InstanceOrNull;
        if (manager != null)
        {
            return manager.HasVisibilityBasisReady;
        }

        return FOVController.LocalInstance != null;
    }

    /// <summary>
    /// 콜라이더가 로컬 클라이언트 기준 시야 안인지 반환합니다.
    /// </summary>
    public static bool IsColliderVisible(Collider collider)
    {
        if (collider == null)
        {
            return false;
        }

        VisionManager manager = VisionManager.InstanceOrNull;
        if (manager != null)
        {
            return manager.IsColliderVisible(collider);
        }

        return FOVController.LocalInstance == null || FOVController.LocalInstance.IsColliderInsideFOV(collider);
    }

    /// <summary>
    /// 대상의 현재 시야 상태를 반환합니다.
    /// </summary>
    public static VisionVisibilityState GetVisibilityState(VisionTarget target)
    {
        if (target == null)
        {
            return VisionVisibilityState.FarHidden;
        }

        VisionManager manager = VisionManager.InstanceOrNull;
        return manager != null ? manager.GetVisibilityState(target) : VisionVisibilityState.Visible;
    }

    #endregion
}
