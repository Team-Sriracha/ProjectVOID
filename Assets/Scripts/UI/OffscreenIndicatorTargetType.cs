/// <summary>
/// 오프스크린 인디케이터가 가리킬 목표 종류입니다.
/// </summary>
public enum OffscreenIndicatorTargetType
{
    /// <summary>
    /// 유효하지 않은 목표입니다.
    /// </summary>
    None = 0,

    /// <summary>
    /// 중앙 청크 또는 중앙 구명정 목표 지점입니다.
    /// </summary>
    Central = 1,

    /// <summary>
    /// 가장 가까운 스페셜 청크 목표 지점입니다.
    /// </summary>
    Special = 2,

    /// <summary>
    /// 중앙 탈출선 활성화 터미널 상호작용 지점입니다.
    /// </summary>
    EscapeTerminal = 3
}
