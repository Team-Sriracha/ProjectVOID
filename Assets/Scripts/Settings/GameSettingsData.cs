using UnityEngine;

/// <summary>
/// 로컬 클라이언트 환경설정 값을 보관합니다.
/// </summary>
public sealed class GameSettingsData
{
    #region Constants

    public const int MIN_SENSITIVITY = 1;
    public const int MAX_SENSITIVITY = 100;
    public const float MIN_MOBILE_UI_SCALE = 0.7f;
    public const float MAX_MOBILE_UI_SCALE = 1.5f;

    #endregion

    #region Properties

    public GameGraphicsQualityPreset GraphicsQuality { get; set; }
    public int FpsLimit { get; set; }
    public GameScreenModeOption ScreenMode { get; set; }
    public int ResolutionWidth { get; set; }
    public int ResolutionHeight { get; set; }
    public bool VSyncEnabled { get; set; }
    public GameUiScaleOption PcUiScale { get; set; }
    public float MobileUiScale { get; set; }
    public bool ShowKeyInfo { get; set; }
    public int MouseSensitivity { get; set; }
    public int TouchSensitivity { get; set; }
    public bool VibrationEnabled { get; set; }
    public bool ScreenShakeEnabled { get; set; }
    public float MasterVolume { get; set; }
    public float BgmVolume { get; set; }
    public float SfxVolume { get; set; }
    public float UiVolume { get; set; }

    #endregion

    #region Public Methods

    /// <summary>
    /// 현재 설정 값을 복제합니다.
    /// </summary>
    public GameSettingsData Clone()
    {
        return new GameSettingsData
        {
            GraphicsQuality = GraphicsQuality,
            FpsLimit = FpsLimit,
            ScreenMode = ScreenMode,
            ResolutionWidth = ResolutionWidth,
            ResolutionHeight = ResolutionHeight,
            VSyncEnabled = VSyncEnabled,
            PcUiScale = PcUiScale,
            MobileUiScale = MobileUiScale,
            ShowKeyInfo = ShowKeyInfo,
            MouseSensitivity = MouseSensitivity,
            TouchSensitivity = TouchSensitivity,
            VibrationEnabled = VibrationEnabled,
            ScreenShakeEnabled = ScreenShakeEnabled,
            MasterVolume = MasterVolume,
            BgmVolume = BgmVolume,
            SfxVolume = SfxVolume,
            UiVolume = UiVolume
        };
    }

    /// <summary>
    /// 설정 값의 범위를 안전하게 보정합니다.
    /// </summary>
    public void ClampValues()
    {
        FpsLimit = GameSettingsStore.NormalizeFpsLimit(FpsLimit);
        ResolutionWidth = Mathf.Max(0, ResolutionWidth);
        ResolutionHeight = Mathf.Max(0, ResolutionHeight);
        MobileUiScale = Mathf.Clamp(MobileUiScale, MIN_MOBILE_UI_SCALE, MAX_MOBILE_UI_SCALE);
        MouseSensitivity = Mathf.Clamp(MouseSensitivity, MIN_SENSITIVITY, MAX_SENSITIVITY);
        TouchSensitivity = Mathf.Clamp(TouchSensitivity, MIN_SENSITIVITY, MAX_SENSITIVITY);
        MasterVolume = Mathf.Clamp01(MasterVolume);
        BgmVolume = Mathf.Clamp01(BgmVolume);
        SfxVolume = Mathf.Clamp01(SfxVolume);
        UiVolume = Mathf.Clamp01(UiVolume);
    }

    #endregion
}
