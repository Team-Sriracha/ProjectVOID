using System;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// 튜토리얼 진행 상태를 계정 프로필에 우선 저장하고 실패 시 로컬 저장소로 폴백합니다.
/// </summary>
public sealed class TutorialProgressService : ITutorialProgressService
{
    #region Constants

    private const string PLAYER_PREFS_KEY_PREFIX = "ProjectVoid.TutorialProgress";

    #endregion

    #region Private Fields

    private readonly IPlayerDataService _playerDataService;

    #endregion

    #region Constructors

    /// <summary>
    /// 튜토리얼 진행 서비스 인스턴스를 생성합니다.
    /// </summary>
    public TutorialProgressService(IPlayerDataService playerDataService)
    {
        _playerDataService = playerDataService;
    }

    #endregion

    #region Public Methods

    /// <inheritdoc />
    public async Task<TutorialProgressRecord> GetProgressAsync(string uid)
    {
        string normalizedUid = NormalizeUid(uid);
        if (string.IsNullOrWhiteSpace(normalizedUid))
        {
            return TutorialProgressRecord.CreateDefault();
        }

        TutorialProgressRecord profileRecord = await TryGetProfileProgressAsync(normalizedUid);
        TutorialProgressRecord localRecord = LoadLocalProgress(normalizedUid);

        if (profileRecord != null && profileRecord.Status != TutorialProgressStatus.NotDecided)
        {
            return profileRecord;
        }

        if (localRecord != null && localRecord.Status != TutorialProgressStatus.NotDecided)
        {
            return localRecord;
        }

        return profileRecord ?? localRecord ?? TutorialProgressRecord.CreateDefault();
    }

    /// <inheritdoc />
    public async Task<bool> SetProgressAsync(string uid, TutorialProgressStatus status, string completedStepId = "")
    {
        string normalizedUid = NormalizeUid(uid);
        if (string.IsNullOrWhiteSpace(normalizedUid))
        {
            return false;
        }

        TutorialProgressRecord record = new TutorialProgressRecord
        {
            Status = status,
            CompletedStepId = string.IsNullOrWhiteSpace(completedStepId) ? string.Empty : completedStepId.Trim(),
            UpdatedAtUtc = DateTime.UtcNow
        };

        SaveLocalProgress(normalizedUid, record);

        if (_playerDataService == null)
        {
            return true;
        }

        try
        {
            bool saved = await _playerDataService.UpdateTutorialProgressAsync(
                normalizedUid,
                record.Status,
                record.CompletedStepId,
                record.UpdatedAtUtc);
            return saved || record.Status != TutorialProgressStatus.NotDecided;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[TutorialProgressService] 프로필 튜토리얼 상태 저장 실패, 로컬 저장소만 사용합니다. UID={normalizedUid}, Error={ex.Message}");
            return true;
        }
    }

    #endregion

    #region Private Methods

    private async Task<TutorialProgressRecord> TryGetProfileProgressAsync(string uid)
    {
        if (_playerDataService == null)
        {
            return null;
        }

        try
        {
            TutorialProgressRecord record = await _playerDataService.GetTutorialProgressAsync(uid);
            return record;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[TutorialProgressService] 프로필 튜토리얼 상태 조회 실패, 로컬 저장소를 확인합니다. UID={uid}, Error={ex.Message}");
            return null;
        }
    }

    private static TutorialProgressRecord LoadLocalProgress(string uid)
    {
        string key = BuildLocalKey(uid);
        string statusName = PlayerPrefs.GetString($"{key}.Status", TutorialProgressStatus.NotDecided.ToString());
        string completedStepId = PlayerPrefs.GetString($"{key}.CompletedStepId", string.Empty);
        string updatedAtText = PlayerPrefs.GetString($"{key}.UpdatedAtUtc", string.Empty);

        if (!Enum.TryParse(statusName, out TutorialProgressStatus status))
        {
            status = TutorialProgressStatus.NotDecided;
        }

        DateTime updatedAtUtc = DateTime.MinValue;
        if (!string.IsNullOrWhiteSpace(updatedAtText) &&
            DateTime.TryParse(updatedAtText, null, System.Globalization.DateTimeStyles.AdjustToUniversal, out DateTime parsed))
        {
            updatedAtUtc = parsed.Kind == DateTimeKind.Utc ? parsed : parsed.ToUniversalTime();
        }

        return new TutorialProgressRecord
        {
            Status = status,
            CompletedStepId = completedStepId ?? string.Empty,
            UpdatedAtUtc = updatedAtUtc
        };
    }

    private static void SaveLocalProgress(string uid, TutorialProgressRecord record)
    {
        string key = BuildLocalKey(uid);
        PlayerPrefs.SetString($"{key}.Status", record.Status.ToString());
        PlayerPrefs.SetString($"{key}.CompletedStepId", record.CompletedStepId ?? string.Empty);
        PlayerPrefs.SetString($"{key}.UpdatedAtUtc", record.UpdatedAtUtc.ToUniversalTime().ToString("O"));
        PlayerPrefs.Save();
    }

    private static string NormalizeUid(string uid)
    {
        return string.IsNullOrWhiteSpace(uid) ? string.Empty : uid.Trim();
    }

    private static string BuildLocalKey(string uid)
    {
        return $"{PLAYER_PREFS_KEY_PREFIX}.{uid}";
    }

    #endregion
}
