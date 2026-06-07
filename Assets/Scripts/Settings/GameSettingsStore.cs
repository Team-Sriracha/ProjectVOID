using UnityEngine;

/// <summary>
/// 환경설정 값을 PlayerPrefs에 저장하고 불러옵니다.
/// </summary>
public static class GameSettingsStore
{
    #region Constants

    public const int FPS_30 = 30;
    public const int FPS_60 = 60;
    public const int FPS_120 = 120;

    private const string KEY_GRAPHICS_QUALITY = "settings.graphics.quality";
    private const string KEY_FPS_LIMIT = "settings.graphics.fps_limit";
    private const string KEY_SCREEN_MODE = "settings.screen.mode";
    private const string KEY_RESOLUTION_WIDTH = "settings.screen.resolution_width";
    private const string KEY_RESOLUTION_HEIGHT = "settings.screen.resolution_height";
    private const string KEY_VSYNC = "settings.screen.vsync";
    private const string KEY_PC_UI_SCALE = "settings.ui.pc_scale";
    private const string KEY_MOBILE_UI_SCALE = "settings.ui.mobile_scale";
    private const string KEY_SHOW_KEY_INFO = "settings.ui.show_key_info";
    private const string KEY_MOUSE_SENSITIVITY = "settings.input.mouse_sensitivity";
    private const string KEY_TOUCH_SENSITIVITY = "settings.input.touch_sensitivity";
    private const string KEY_VIBRATION = "settings.input.vibration";
    private const string KEY_SCREEN_SHAKE = "settings.accessibility.screen_shake";

    #endregion

    #region Private Fields

    private static readonly string[] _settingsKeys =
    {
        KEY_GRAPHICS_QUALITY,
        KEY_FPS_LIMIT,
        KEY_SCREEN_MODE,
        KEY_RESOLUTION_WIDTH,
        KEY_RESOLUTION_HEIGHT,
        KEY_VSYNC,
        KEY_PC_UI_SCALE,
        KEY_MOBILE_UI_SCALE,
        KEY_SHOW_KEY_INFO,
        KEY_MOUSE_SENSITIVITY,
        KEY_TOUCH_SENSITIVITY,
        KEY_VIBRATION,
        KEY_SCREEN_SHAKE
    };

    #endregion

    #region Public Methods

    /// <summary>
    /// 저장된 환경설정을 불러옵니다.
    /// </summary>
    public static GameSettingsData Load()
    {
        GameSettingsData defaults = CreateDefaultSettings();
        AudioSettingsStore.AudioVolumeSettings audioSettings = AudioSettingsStore.Load();

        GameSettingsData settings = new GameSettingsData
        {
            GraphicsQuality = (GameGraphicsQualityPreset)PlayerPrefs.GetInt(KEY_GRAPHICS_QUALITY, (int)defaults.GraphicsQuality),
            FpsLimit = PlayerPrefs.GetInt(KEY_FPS_LIMIT, defaults.FpsLimit),
            ScreenMode = (GameScreenModeOption)PlayerPrefs.GetInt(KEY_SCREEN_MODE, (int)defaults.ScreenMode),
            ResolutionWidth = PlayerPrefs.GetInt(KEY_RESOLUTION_WIDTH, defaults.ResolutionWidth),
            ResolutionHeight = PlayerPrefs.GetInt(KEY_RESOLUTION_HEIGHT, defaults.ResolutionHeight),
            VSyncEnabled = PlayerPrefs.GetInt(KEY_VSYNC, defaults.VSyncEnabled ? 1 : 0) == 1,
            PcUiScale = (GameUiScaleOption)PlayerPrefs.GetInt(KEY_PC_UI_SCALE, (int)defaults.PcUiScale),
            MobileUiScale = PlayerPrefs.GetFloat(KEY_MOBILE_UI_SCALE, defaults.MobileUiScale),
            ShowKeyInfo = PlayerPrefs.GetInt(KEY_SHOW_KEY_INFO, defaults.ShowKeyInfo ? 1 : 0) == 1,
            MouseSensitivity = PlayerPrefs.GetInt(KEY_MOUSE_SENSITIVITY, defaults.MouseSensitivity),
            TouchSensitivity = PlayerPrefs.GetInt(KEY_TOUCH_SENSITIVITY, defaults.TouchSensitivity),
            VibrationEnabled = PlayerPrefs.GetInt(KEY_VIBRATION, defaults.VibrationEnabled ? 1 : 0) == 1,
            ScreenShakeEnabled = PlayerPrefs.GetInt(KEY_SCREEN_SHAKE, defaults.ScreenShakeEnabled ? 1 : 0) == 1,
            MasterVolume = audioSettings.MasterVolume,
            BgmVolume = audioSettings.BgmVolume,
            SfxVolume = audioSettings.SfxVolume,
            UiVolume = audioSettings.UiVolume
        };

        settings.ClampValues();
        return settings;
    }

    /// <summary>
    /// 저장된 환경설정을 불러오되, 최초 실행 또는 누락된 저장값이 있으면 기본값을 저장해 적용 상태를 보장합니다.
    /// </summary>
    public static GameSettingsData LoadOrCreateDefaults()
    {
        bool hasAnySavedSettings = HasAnySavedSettings();
        bool hasAllSavedSettings = HasAllSavedSettings();
        GameSettingsData settings = Load();

        if (!hasAnySavedSettings || !hasAllSavedSettings)
        {
            Save(settings);
        }

        return settings;
    }

    /// <summary>
    /// 환경설정을 저장합니다.
    /// </summary>
    public static void Save(GameSettingsData settings)
    {
        if (settings == null)
        {
            return;
        }

        settings.ClampValues();

        PlayerPrefs.SetInt(KEY_GRAPHICS_QUALITY, (int)settings.GraphicsQuality);
        PlayerPrefs.SetInt(KEY_FPS_LIMIT, settings.FpsLimit);
        PlayerPrefs.SetInt(KEY_SCREEN_MODE, (int)settings.ScreenMode);
        PlayerPrefs.SetInt(KEY_RESOLUTION_WIDTH, settings.ResolutionWidth);
        PlayerPrefs.SetInt(KEY_RESOLUTION_HEIGHT, settings.ResolutionHeight);
        PlayerPrefs.SetInt(KEY_VSYNC, settings.VSyncEnabled ? 1 : 0);
        PlayerPrefs.SetInt(KEY_PC_UI_SCALE, (int)settings.PcUiScale);
        PlayerPrefs.SetFloat(KEY_MOBILE_UI_SCALE, settings.MobileUiScale);
        PlayerPrefs.SetInt(KEY_SHOW_KEY_INFO, settings.ShowKeyInfo ? 1 : 0);
        PlayerPrefs.SetInt(KEY_MOUSE_SENSITIVITY, settings.MouseSensitivity);
        PlayerPrefs.SetInt(KEY_TOUCH_SENSITIVITY, settings.TouchSensitivity);
        PlayerPrefs.SetInt(KEY_VIBRATION, settings.VibrationEnabled ? 1 : 0);
        PlayerPrefs.SetInt(KEY_SCREEN_SHAKE, settings.ScreenShakeEnabled ? 1 : 0);

        AudioSettingsStore.Save(
            settings.MasterVolume,
            settings.BgmVolume,
            settings.UiVolume,
            settings.SfxVolume);

        PlayerPrefs.Save();
    }

    /// <summary>
    /// 저장된 환경설정을 기본값으로 초기화합니다.
    /// </summary>
    public static GameSettingsData ResetToDefault()
    {
        PlayerPrefs.DeleteKey(KEY_GRAPHICS_QUALITY);
        PlayerPrefs.DeleteKey(KEY_FPS_LIMIT);
        PlayerPrefs.DeleteKey(KEY_SCREEN_MODE);
        PlayerPrefs.DeleteKey(KEY_RESOLUTION_WIDTH);
        PlayerPrefs.DeleteKey(KEY_RESOLUTION_HEIGHT);
        PlayerPrefs.DeleteKey(KEY_VSYNC);
        PlayerPrefs.DeleteKey(KEY_PC_UI_SCALE);
        PlayerPrefs.DeleteKey(KEY_MOBILE_UI_SCALE);
        PlayerPrefs.DeleteKey(KEY_SHOW_KEY_INFO);
        PlayerPrefs.DeleteKey(KEY_MOUSE_SENSITIVITY);
        PlayerPrefs.DeleteKey(KEY_TOUCH_SENSITIVITY);
        PlayerPrefs.DeleteKey(KEY_VIBRATION);
        PlayerPrefs.DeleteKey(KEY_SCREEN_SHAKE);

        GameSettingsData defaults = CreateDefaultSettings();
        Save(defaults);
        return defaults;
    }

    /// <summary>
    /// 플랫폼에 맞는 기본 환경설정을 생성합니다.
    /// </summary>
    public static GameSettingsData CreateDefaultSettings()
    {
        bool isMobile = Application.isMobilePlatform || MobileUIManager.IsForceMobile;

        return new GameSettingsData
        {
            GraphicsQuality = isMobile ? GameGraphicsQualityPreset.Medium : GameGraphicsQualityPreset.High,
            FpsLimit = isMobile ? FPS_60 : FPS_120,
            ScreenMode = GameScreenModeOption.FullScreen,
            ResolutionWidth = Screen.currentResolution.width,
            ResolutionHeight = Screen.currentResolution.height,
            VSyncEnabled = false,
            PcUiScale = GameUiScaleOption.Medium,
            MobileUiScale = 1f,
            ShowKeyInfo = true,
            MouseSensitivity = 50,
            TouchSensitivity = 50,
            VibrationEnabled = true,
            ScreenShakeEnabled = true,
            MasterVolume = 1f,
            BgmVolume = 1f,
            SfxVolume = 1f,
            UiVolume = 1f
        };
    }

    /// <summary>
    /// 지원하는 FPS 제한값으로 보정합니다.
    /// </summary>
    public static int NormalizeFpsLimit(int fpsLimit)
    {
        if (fpsLimit <= FPS_30)
        {
            return FPS_30;
        }

        if (fpsLimit <= FPS_60)
        {
            return FPS_60;
        }

        return FPS_120;
    }

    #endregion

    #region Helper Methods

    private static bool HasAnySavedSettings()
    {
        for (int i = 0; i < _settingsKeys.Length; i++)
        {
            if (PlayerPrefs.HasKey(_settingsKeys[i]))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasAllSavedSettings()
    {
        for (int i = 0; i < _settingsKeys.Length; i++)
        {
            if (!PlayerPrefs.HasKey(_settingsKeys[i]))
            {
                return false;
            }
        }

        return true;
    }

    #endregion
}
