using System;
using System.Globalization;

/// <summary>
/// 클라이언트가 진행 중인 매치에 자동 재접속하기 위해 로컬에 저장하는 최소 접속 정보입니다.
/// </summary>
[Serializable]
public sealed class ActiveMatchReconnectState
{
    #region Serialized Fields

    public string FirebaseUid = string.Empty;
    public string SessionId = string.Empty;
    public string SessionName = string.Empty;
    public string ServerIp = string.Empty;
    public int ServerPort;
    public string RoomCode = string.Empty;
    public GameMode GameMode = GameMode.None;
    public int MaxPlayers;
    public CustomRoomSettings CustomSettings = CustomRoomSettings.Disabled;
    public bool IsGameStarted;
    public string SavedAtUtc = string.Empty;
    public string ExpiresAtUtc = string.Empty;

    #endregion

    #region Properties

    /// <summary>
    /// 저장된 재접속 정보가 만료되었는지 반환합니다.
    /// </summary>
    public bool IsExpired => !TryParseUtc(ExpiresAtUtc, out DateTime expiresAtUtc) || DateTime.UtcNow > expiresAtUtc;

    #endregion

    #region Public Methods

    /// <summary>
    /// 재접속에 필요한 필수 값이 들어 있는지 확인합니다.
    /// </summary>
    public bool HasRequiredConnectionInfo()
    {
        return !string.IsNullOrWhiteSpace(FirebaseUid) &&
               !string.IsNullOrWhiteSpace(ServerIp) &&
               ServerPort > 0 &&
               GameMode != GameMode.None;
    }

    /// <summary>
    /// 저장된 접속 정보를 Fish-Net 연결 정보로 변환합니다.
    /// </summary>
    public GameConnectionInfo ToConnectionInfo()
    {
        string sessionId = string.IsNullOrWhiteSpace(SessionId)
            ? SessionName
            : SessionId;
        string sessionName = string.IsNullOrWhiteSpace(SessionName)
            ? sessionId
            : SessionName;

        return new GameConnectionInfo
        {
            SessionName = sessionName,
            ServerInfo = new ServerInfo
            {
                ServerId = sessionId,
                IpAddress = ServerIp,
                Port = ServerPort,
                Region = "Reconnect"
            },
            GameMode = GameMode,
            MaxPlayers = MaxPlayers,
            RoomCode = RoomCode ?? string.Empty,
            CustomSettings = CustomSettings,
            DirectServerIP = ServerIp,
            DirectServerPort = ServerPort,
            IsLocalTest = false
        };
    }

    /// <summary>
    /// 만료 시각을 현재 시각 기준으로 갱신합니다.
    /// </summary>
    public void RefreshExpiry(TimeSpan ttl)
    {
        DateTime now = DateTime.UtcNow;
        SavedAtUtc = now.ToString("O", CultureInfo.InvariantCulture);
        ExpiresAtUtc = now.Add(ttl).ToString("O", CultureInfo.InvariantCulture);
    }

    #endregion

    #region Helper Methods

    private static bool TryParseUtc(string value, out DateTime dateTime)
    {
        return DateTime.TryParse(
            value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out dateTime);
    }

    #endregion
}
