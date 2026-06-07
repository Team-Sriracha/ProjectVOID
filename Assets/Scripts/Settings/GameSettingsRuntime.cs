using System;
using UnityEngine;

/// <summary>
/// 현재 런타임에 적용된 환경설정 상태를 제공합니다.
/// </summary>
public static class GameSettingsRuntime
{
    #region Events

    /// <summary>
    /// 환경설정이 변경될 때 발생합니다.
    /// </summary>
    public static event Action<GameSettingsData> SettingsChanged;

    #endregion

    #region Private Fields

    private static GameSettingsData _currentSettings;

    #endregion

    #region Properties

    /// <summary>
    /// 현재 적용된 환경설정을 반환합니다.
    /// </summary>
    public static GameSettingsData CurrentSettings
    {
        get
        {
            _currentSettings ??= GameSettingsStore.LoadOrCreateDefaults();
            return _currentSettings;
        }
    }

    /// <summary>
    /// 마우스 감도 배율을 반환합니다.
    /// </summary>
    public static float MouseSensitivityMultiplier => ConvertSensitivityToMultiplier(CurrentSettings.MouseSensitivity);

    /// <summary>
    /// 터치 감도 배율을 반환합니다.
    /// </summary>
    public static float TouchSensitivityMultiplier => ConvertSensitivityToMultiplier(CurrentSettings.TouchSensitivity);

    /// <summary>
    /// 화면 흔들림 사용 여부를 반환합니다.
    /// </summary>
    public static bool IsScreenShakeEnabled => CurrentSettings.ScreenShakeEnabled;

    /// <summary>
    /// 진동 사용 여부를 반환합니다.
    /// </summary>
    public static bool IsVibrationEnabled => CurrentSettings.VibrationEnabled;

    #endregion

    #region Public Methods

    /// <summary>
    /// 현재 설정 캐시를 지정합니다.
    /// </summary>
    public static void SetCurrentSettings(GameSettingsData settings, bool notify)
    {
        if (settings == null)
        {
            return;
        }

        settings.ClampValues();
        _currentSettings = settings.Clone();

        if (notify)
        {
            SettingsChanged?.Invoke(_currentSettings.Clone());
        }
    }

    /// <summary>
    /// 감도 값을 게임 입력 배율로 변환합니다.
    /// </summary>
    public static float ConvertSensitivityToMultiplier(int sensitivity)
    {
        float normalized = Mathf.InverseLerp(
            GameSettingsData.MIN_SENSITIVITY,
            GameSettingsData.MAX_SENSITIVITY,
            sensitivity);

        return Mathf.Lerp(0.25f, 2f, normalized);
    }

    #endregion
}
