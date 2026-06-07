using System;

/// <summary>
/// 계정별 튜토리얼 진행 상태입니다.
/// </summary>
public enum TutorialProgressStatus
{
    NotDecided = 0,
    Skipped = 1,
    Completed = 2
}

/// <summary>
/// 계정별 튜토리얼 진행 기록입니다.
/// </summary>
[Serializable]
public class TutorialProgressRecord
{
    #region Properties

    /// <summary>
    /// 튜토리얼 진행 상태입니다.
    /// </summary>
    public TutorialProgressStatus Status { get; set; } = TutorialProgressStatus.NotDecided;

    /// <summary>
    /// 마지막으로 완료한 단계 ID입니다.
    /// </summary>
    public string CompletedStepId { get; set; } = string.Empty;

    /// <summary>
    /// 상태 갱신 시각(UTC)입니다.
    /// </summary>
    public DateTime UpdatedAtUtc { get; set; } = DateTime.MinValue;

    #endregion

    #region Public Methods

    /// <summary>
    /// 기본 진행 기록을 생성합니다.
    /// </summary>
    public static TutorialProgressRecord CreateDefault()
    {
        return new TutorialProgressRecord
        {
            Status = TutorialProgressStatus.NotDecided,
            CompletedStepId = string.Empty,
            UpdatedAtUtc = DateTime.MinValue
        };
    }

    #endregion
}

/// <summary>
/// 튜토리얼 진행 상태 저장 서비스 인터페이스입니다.
/// </summary>
public interface ITutorialProgressService
{
    /// <summary>
    /// 지정 UID의 튜토리얼 진행 상태를 조회합니다.
    /// </summary>
    System.Threading.Tasks.Task<TutorialProgressRecord> GetProgressAsync(string uid);

    /// <summary>
    /// 지정 UID의 튜토리얼 진행 상태를 저장합니다.
    /// </summary>
    System.Threading.Tasks.Task<bool> SetProgressAsync(string uid, TutorialProgressStatus status, string completedStepId = "");
}
