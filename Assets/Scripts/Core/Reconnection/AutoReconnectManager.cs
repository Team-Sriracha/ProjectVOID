using System;
using System.Threading.Tasks;
using ProjectVoid.App;
using ProjectVoid.SceneManagement;
using UnityEngine;

/// <summary>
/// 앱 재실행/로비 진입 시 진행 중 매치 재접속을 버튼 없이 자동으로 시도합니다.
/// </summary>
public static class AutoReconnectManager
{
    #region Constants

    private const float FAILED_ATTEMPT_SUPPRESS_SECONDS = 15f;

    #endregion

    #region Properties

    /// <summary>
    /// 자동 재접속 시도가 진행 중인지 반환합니다.
    /// </summary>
    public static bool IsReconnectInProgress { get; private set; }

    #endregion

    #region Private Fields

    private static float _suppressReconnectUntilRealtime;

    #endregion

    #region Public Methods

    /// <summary>
    /// 현재 사용자에게 자동 재접속 가능한 매치가 있는지 반환합니다.
    /// </summary>
    public static bool HasPendingStartedMatchForCurrentUser()
    {
        IAuthService authService = ServiceLocator.Get<IAuthService>();
        return HasPendingStartedMatchForCurrentUser(authService);
    }

    /// <summary>
    /// 현재 사용자에게 자동 재접속 가능한 매치가 있는지 반환합니다.
    /// </summary>
    /// <param name="ignoreTemporarySuppression">일시 실패 억제 시간을 무시할지 여부입니다.</param>
    public static bool HasPendingStartedMatchForCurrentUser(bool ignoreTemporarySuppression)
    {
        IAuthService authService = ServiceLocator.Get<IAuthService>();
        return HasPendingStartedMatchForCurrentUser(authService, ignoreTemporarySuppression);
    }

    /// <summary>
    /// 지정한 인증 서비스 기준으로 자동 재접속 가능한 매치가 있는지 반환합니다.
    /// </summary>
    public static bool HasPendingStartedMatchForCurrentUser(IAuthService authService)
    {
        return HasPendingStartedMatchForCurrentUser(authService, false);
    }

    /// <summary>
    /// 지정한 인증 서비스 기준으로 자동 재접속 가능한 매치가 있는지 반환합니다.
    /// </summary>
    /// <param name="authService">현재 사용자 인증 서비스입니다.</param>
    /// <param name="ignoreTemporarySuppression">일시 실패 억제 시간을 무시할지 여부입니다.</param>
    public static bool HasPendingStartedMatchForCurrentUser(IAuthService authService, bool ignoreTemporarySuppression)
    {
        if (!ignoreTemporarySuppression && Time.realtimeSinceStartup < _suppressReconnectUntilRealtime)
        {
            return false;
        }

        return ActiveMatchReconnectStore.HasReconnectableStartedMatchForCurrentUser(authService);
    }

    /// <summary>
    /// 로비 진입 정리를 자동 재접속 이후로 미뤄야 하는지 반환합니다.
    /// </summary>
    public static bool ShouldDelayLobbyResetForReconnect()
    {
        return IsReconnectInProgress || HasPendingStartedMatchForCurrentUser();
    }

    /// <summary>
    /// 저장된 진행 중 매치로 자동 재접속을 시도합니다.
    /// </summary>
    /// <param name="source">로그 식별용 호출 위치입니다.</param>
    /// <param name="ignoreTemporarySuppression">일시 실패 억제 시간을 무시하고 시도할지 여부입니다.</param>
    /// <param name="suppressOnFailure">실패 시 후속 자동 재접속을 잠시 억제할지 여부입니다.</param>
    /// <returns>재접속 시도 또는 로비 핸드오프가 시작되었으면 true입니다.</returns>
    public static async Task<bool> TryAutoReconnectAsync(
        string source,
        bool ignoreTemporarySuppression = false,
        bool suppressOnFailure = true)
    {
        if (IsReconnectInProgress)
        {
            Debug.Log($"[AutoReconnect] 이미 재접속이 진행 중입니다. Source={source}");
            return true;
        }

        IAuthService authService = ServiceLocator.Get<IAuthService>();
        if (!HasPendingStartedMatchForCurrentUser(authService, ignoreTemporarySuppression) ||
            !ActiveMatchReconnectStore.TryLoadForCurrentUser(authService, out ActiveMatchReconnectState reconnectState))
        {
            return false;
        }

        IsReconnectInProgress = true;
        try
        {
            if (!reconnectState.IsGameStarted)
            {
                return false;
            }

            if (NetworkManager.Instance == null)
            {
                // Login 씬에는 NetworkManager 프리팹이 없으므로 Lobby 씬으로 조용히 이동한 뒤 LobbyUI에서 즉시 재접속을 이어갑니다.
                bool handedOff = await TryLoadLobbyForNetworkManagerAsync();
                if (handedOff)
                {
                    Debug.Log($"[AutoReconnect] NetworkManager 생성을 위해 Lobby로 핸드오프합니다. Source={source}");
                    return true;
                }

                Debug.LogWarning("[AutoReconnect] NetworkManager가 없어 재접속을 시작할 수 없습니다.");
                SuppressTemporaryRetryIfNeeded(suppressOnFailure);
                return false;
            }

            bool reconnected = await NetworkManager.Instance.ReconnectToActiveMatchAsync(reconnectState);
            if (!reconnected)
            {
                SuppressTemporaryRetryIfNeeded(suppressOnFailure);
                return false;
            }

            Debug.Log($"[AutoReconnect] 매치 재접속 완료. Source={source}, Endpoint={reconnectState.ServerIp}:{reconnectState.ServerPort}");
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError($"[AutoReconnect] 자동 재접속 예외. Source={source}, Error={ex}");
            SuppressTemporaryRetryIfNeeded(suppressOnFailure);
            return false;
        }
        finally
        {
            IsReconnectInProgress = false;
        }
    }

    /// <summary>
    /// 매치가 정상 종료되었음을 로컬 저장소에 반영합니다.
    /// </summary>
    public static void NotifyMatchEnded()
    {
        ActiveMatchReconnectStore.Clear();
        _suppressReconnectUntilRealtime = 0f;
    }

    #endregion

    #region Helper Methods

    private static async Task<bool> TryLoadLobbyForNetworkManagerAsync()
    {
        if (!AppRoot.TryGet(out AppRoot appRoot))
        {
            return false;
        }

        string activeSceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        if (string.Equals(activeSceneName, "Lobby", StringComparison.Ordinal))
        {
            return false;
        }

        SceneTransitionResult result = await appRoot.SceneTransitions.GoToAsync(
            SceneRouteId.Lobby,
            SceneTransitionOptions.Default);
        return result.Success;
    }

    private static void SuppressTemporaryRetry()
    {
        _suppressReconnectUntilRealtime = Time.realtimeSinceStartup + FAILED_ATTEMPT_SUPPRESS_SECONDS;
    }

    private static void SuppressTemporaryRetryIfNeeded(bool suppressOnFailure)
    {
        if (!suppressOnFailure)
        {
            return;
        }

        SuppressTemporaryRetry();
    }

    #endregion
}
