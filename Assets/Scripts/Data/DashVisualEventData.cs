using UnityEngine;

/// <summary>
/// 대시 시각 이벤트를 원자적으로 동기화하기 위한 데이터입니다.
/// </summary>
[System.Serializable]
public struct DashVisualEventData
{
    #region Constants

    public const byte EVENT_NONE = 0;
    public const byte EVENT_START = 1;
    public const byte EVENT_END = 2;

    #endregion

    #region Public Fields

    /// <summary>
    /// 대시 시각 이벤트의 단조 증가 시퀀스입니다.
    /// </summary>
    public uint Sequence;

    /// <summary>
    /// 서버 기준 이벤트 시작 Tick입니다.
    /// </summary>
    public uint StartTick;

    /// <summary>
    /// 서버가 승인한 대시 방향입니다.
    /// </summary>
    public Vector3 Direction;

    /// <summary>
    /// DashEnd가 시작되기 전까지의 실제 대시 시간입니다.
    /// </summary>
    public float HoldDuration;

    /// <summary>
    /// 이벤트 종류입니다. EVENT_START 또는 EVENT_END를 사용합니다.
    /// </summary>
    public byte EventType;

    #endregion

    #region Properties

    /// <summary>
    /// 유효한 대시 시각 이벤트인지 반환합니다.
    /// </summary>
    public bool IsValid => Sequence > 0u && EventType != EVENT_NONE;

    #endregion

    #region Constructors

    public DashVisualEventData(uint sequence, uint startTick, Vector3 direction, float holdDuration, byte eventType)
    {
        Sequence = sequence;
        StartTick = startTick;
        Direction = direction;
        HoldDuration = Mathf.Max(holdDuration, 0f);
        EventType = eventType;
    }

    #endregion
}
