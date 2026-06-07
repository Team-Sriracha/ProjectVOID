using System;
using FishNet;
using FishNet.Connection;

/// <summary>
/// 네트워크 피격 결과를 로컬 전용 타격감 연출 시스템으로 전달하는 이벤트 허브입니다.
/// </summary>
public static class CombatFeedbackBus
{
    #region Events

    public static event Action<CombatHitFeedbackEvent> HitFeedbackReceived;

    #endregion

    #region Public Methods

    /// <summary>
    /// 로컬 피격 피드백 이벤트를 발행합니다.
    /// </summary>
    /// <param name="feedbackEvent">발행할 피격 피드백 데이터입니다.</param>
    public static void RaiseHitFeedback(CombatHitFeedbackEvent feedbackEvent)
    {
        CombatHitStop.PlayTargetHitStop(feedbackEvent);
        HitFeedbackReceived?.Invoke(feedbackEvent);
    }

    /// <summary>
    /// 지정한 클라이언트 ID가 현재 로컬 클라이언트인지 반환합니다.
    /// </summary>
    /// <param name="clientId">확인할 클라이언트 ID입니다.</param>
    /// <returns>현재 로컬 클라이언트이면 true를 반환합니다.</returns>
    public static bool IsLocalClient(int clientId)
    {
        if (clientId < 0 || InstanceFinder.ClientManager == null)
        {
            return false;
        }

        NetworkConnection localConnection = InstanceFinder.ClientManager.Connection;
        return localConnection != null && localConnection.ClientId == clientId;
    }

    #endregion
}
