using System;
using UnityEngine;

/// <summary>
/// 진행 중 매치 재접속 정보를 PlayerPrefs에 저장하고 조회합니다.
/// 앱 강제 종료/백그라운드 종료에서는 종료 이벤트가 보장되지 않으므로 접속 성공 시점부터 상태를 보존합니다.
/// </summary>
public static class ActiveMatchReconnectStore
{
    #region Constants

    private const string ACTIVE_MATCH_RECONNECT_KEY = "ProjectVoid.ActiveMatchReconnectState.v1";
    private static readonly TimeSpan DEFAULT_RECONNECT_TTL = TimeSpan.FromMinutes(20);

    #endregion

    #region Public Methods

    /// <summary>
    /// 현재 사용자에게 자동 재접속 가능한 진행 중 매치 정보가 있는지 반환합니다.
    /// </summary>
    public static bool HasReconnectableStartedMatchForCurrentUser(IAuthService authService)
    {
        return TryLoadForCurrentUser(authService, out ActiveMatchReconnectState state) &&
               state.IsGameStarted;
    }

    /// <summary>
    /// 현재 사용자 기준으로 저장된 재접속 정보를 조회합니다.
    /// </summary>
    public static bool TryLoadForCurrentUser(IAuthService authService, out ActiveMatchReconnectState state)
    {
        state = null;
        if (authService == null || !authService.IsSignedIn || string.IsNullOrWhiteSpace(authService.UserId))
        {
            return false;
        }

        if (!TryLoad(out ActiveMatchReconnectState loadedState))
        {
            return false;
        }

        if (!string.Equals(
                NormalizeUid(loadedState.FirebaseUid),
                NormalizeUid(authService.UserId),
                StringComparison.Ordinal))
        {
            return false;
        }

        state = loadedState;
        return true;
    }

    /// <summary>
    /// 저장된 재접속 정보를 조회합니다. 만료되었거나 필수 값이 없으면 자동 정리합니다.
    /// </summary>
    public static bool TryLoad(out ActiveMatchReconnectState state)
    {
        state = null;
        if (!PlayerPrefs.HasKey(ACTIVE_MATCH_RECONNECT_KEY))
        {
            return false;
        }

        string json = PlayerPrefs.GetString(ACTIVE_MATCH_RECONNECT_KEY, string.Empty);
        if (string.IsNullOrWhiteSpace(json))
        {
            Clear();
            return false;
        }

        try
        {
            ActiveMatchReconnectState loadedState = JsonUtility.FromJson<ActiveMatchReconnectState>(json);
            if (loadedState == null || !loadedState.HasRequiredConnectionInfo() || loadedState.IsExpired)
            {
                Clear();
                return false;
            }

            state = loadedState;
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[ActiveMatchReconnectStore] 재접속 상태 로드 실패: {ex.Message}");
            Clear();
            return false;
        }
    }

    /// <summary>
    /// 현재 연결 정보를 기반으로 재접속 상태를 저장합니다.
    /// </summary>
    public static void SaveFromConnectionInfo(GameConnectionInfo connectionInfo, string firebaseUid, bool isGameStarted)
    {
        if (string.IsNullOrWhiteSpace(firebaseUid) || GameModeCatalog.IsPracticeMode(connectionInfo.GameMode))
        {
            return;
        }

        string serverIp = connectionInfo.UseDirectConnection
            ? connectionInfo.DirectServerIP
            : connectionInfo.ServerInfo.IpAddress;
        int serverPort = connectionInfo.UseDirectConnection
            ? connectionInfo.DirectServerPort
            : connectionInfo.ServerInfo.Port;

        if (string.IsNullOrWhiteSpace(serverIp) || serverPort <= 0)
        {
            Debug.LogWarning("[ActiveMatchReconnectStore] 서버 주소가 없어 재접속 상태를 저장하지 않습니다.");
            return;
        }

        ActiveMatchReconnectState state = new ActiveMatchReconnectState
        {
            FirebaseUid = NormalizeUid(firebaseUid),
            SessionId = connectionInfo.ServerInfo.ServerId ?? string.Empty,
            SessionName = connectionInfo.SessionName ?? string.Empty,
            ServerIp = serverIp.Trim(),
            ServerPort = serverPort,
            RoomCode = connectionInfo.RoomCode ?? string.Empty,
            GameMode = connectionInfo.GameMode,
            MaxPlayers = connectionInfo.MaxPlayers,
            CustomSettings = connectionInfo.CustomSettings,
            IsGameStarted = isGameStarted
        };
        state.RefreshExpiry(DEFAULT_RECONNECT_TTL);
        Save(state);
    }

    /// <summary>
    /// 저장된 매치가 실제 게임 시작 상태임을 표시합니다.
    /// </summary>
    public static void MarkGameStartedForCurrentUser(IAuthService authService)
    {
        if (!TryLoadForCurrentUser(authService, out ActiveMatchReconnectState state))
        {
            return;
        }

        state.IsGameStarted = true;
        state.RefreshExpiry(DEFAULT_RECONNECT_TTL);
        Save(state);
    }

    /// <summary>
    /// 저장된 재접속 정보를 삭제합니다.
    /// </summary>
    public static void Clear()
    {
        PlayerPrefs.DeleteKey(ACTIVE_MATCH_RECONNECT_KEY);
        PlayerPrefs.Save();
    }

    #endregion

    #region Helper Methods

    private static void Save(ActiveMatchReconnectState state)
    {
        if (state == null || !state.HasRequiredConnectionInfo())
        {
            return;
        }

        string json = JsonUtility.ToJson(state);
        PlayerPrefs.SetString(ACTIVE_MATCH_RECONNECT_KEY, json);
        PlayerPrefs.Save();
        Debug.Log($"[ActiveMatchReconnectStore] 재접속 상태 저장 완료. Mode={state.GameMode}, Endpoint={state.ServerIp}:{state.ServerPort}, Started={state.IsGameStarted}");
    }

    private static string NormalizeUid(string uid)
    {
        return string.IsNullOrWhiteSpace(uid) ? string.Empty : uid.Trim();
    }

    #endregion
}
