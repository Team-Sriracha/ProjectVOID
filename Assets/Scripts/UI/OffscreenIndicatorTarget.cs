using UnityEngine;

/// <summary>
/// 오프스크린 인디케이터가 표시할 단일 목표 정보입니다.
/// </summary>
public readonly struct OffscreenIndicatorTarget
{
    #region Properties

    /// <summary>
    /// 목표 종류를 반환합니다.
    /// </summary>
    public OffscreenIndicatorTargetType TargetType { get; }

    /// <summary>
    /// 목표 식별자를 반환합니다.
    /// </summary>
    public int TargetId { get; }

    /// <summary>
    /// 목표 월드 위치를 반환합니다.
    /// </summary>
    public Vector3 WorldPosition { get; }

    #endregion

    #region Constructor

    /// <summary>
    /// 오프스크린 인디케이터 목표 정보를 생성합니다.
    /// </summary>
    /// <param name="targetType">목표 종류입니다.</param>
    /// <param name="targetId">목표 식별자입니다.</param>
    /// <param name="worldPosition">목표 월드 위치입니다.</param>
    public OffscreenIndicatorTarget(OffscreenIndicatorTargetType targetType, int targetId, Vector3 worldPosition)
    {
        TargetType = targetType;
        TargetId = targetId;
        WorldPosition = worldPosition;
    }

    #endregion
}
