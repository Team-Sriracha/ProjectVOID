using UnityEngine;

/// <summary>
/// 플레이어를 따라다니는 드론 시각 표현을 제공하는 아이템 데이터 인터페이스입니다.
/// </summary>
public interface ICompanionDroneItemData
{
    #region Properties

    /// <summary>
    /// 드론 시각 프리팹을 반환합니다.
    /// </summary>
    GameObject CompanionVisualPrefab { get; }

    /// <summary>
    /// 플레이어 기준 드론 목표 오프셋을 반환합니다.
    /// </summary>
    Vector3 CompanionLocalOffset { get; }

    /// <summary>
    /// 드론 시각 스케일을 반환합니다.
    /// </summary>
    Vector3 CompanionLocalScale { get; }

    /// <summary>
    /// 드론 추적 보간 시간을 반환합니다.
    /// </summary>
    float CompanionFollowSmoothTime { get; }

    /// <summary>
    /// 드론 부유 진폭을 반환합니다.
    /// </summary>
    float CompanionBobAmplitude { get; }

    /// <summary>
    /// 드론 부유 주파수를 반환합니다.
    /// </summary>
    float CompanionBobFrequency { get; }

    /// <summary>
    /// 드론 회전 속도를 반환합니다.
    /// </summary>
    float CompanionRotationSpeed { get; }

    #endregion
}
