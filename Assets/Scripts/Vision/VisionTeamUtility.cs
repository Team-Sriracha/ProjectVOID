using FishNet;
using FishNet.Connection;
using UnityEngine;

/// <summary>
/// 현재 팀 시스템이 없을 때도 시야 소유권을 일관된 비트마스크로 표현합니다.
/// </summary>
public static class VisionTeamUtility
{
    #region Constants

    public const int DefaultTeamMask = 1;
    private const int MAX_SAFE_TEAM_BIT = 29;

    #endregion

    #region Public Methods

    /// <summary>
    /// 연결에 해당하는 시야 팀 마스크를 반환합니다.
    /// </summary>
    public static int GetTeamMaskForConnection(NetworkConnection connection)
    {
        return connection != null
            ? GetTeamMaskForClientId(connection.ClientId)
            : DefaultTeamMask;
    }

    /// <summary>
    /// ClientId를 기반으로 임시 팀 마스크를 반환합니다.
    /// </summary>
    public static int GetTeamMaskForClientId(int clientId)
    {
        if (clientId < 0)
        {
            return DefaultTeamMask;
        }

        int bitIndex = Mathf.Clamp(clientId, 0, MAX_SAFE_TEAM_BIT);
        return 1 << bitIndex;
    }

    /// <summary>
    /// 로컬 클라이언트의 시야 팀 마스크를 반환합니다.
    /// </summary>
    public static int GetLocalClientTeamMask()
    {
        NetworkConnection connection = InstanceFinder.ClientManager != null
            ? InstanceFinder.ClientManager.Connection
            : null;
        return GetTeamMaskForConnection(connection);
    }

    /// <summary>
    /// 유효하지 않은 마스크를 기본 마스크로 보정합니다.
    /// </summary>
    public static int NormalizeTeamMask(int teamMask)
    {
        return teamMask != 0 ? teamMask : DefaultTeamMask;
    }

    #endregion
}
