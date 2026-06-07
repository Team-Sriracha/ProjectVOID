using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 저장된 환경설정을 실제 Unity 런타임 상태에 적용합니다.
/// </summary>
public static class GameSettingsApplier
{
    #region Constants

    private const string SETTINGS_POPUP_NAME = "SettingsPopup";

    #endregion

    #region Private Fields

    private static bool _isRuntimeInitialized;
    private static bool _isQualityPresetConfigWarningLogged;
    private static bool _isQualityPresetIndexWarningLogged;
    private static GameQualityPresetConfig _qualityPresetConfig;

    #endregion

    #region Public Methods

    /// <summary>
    /// 인스펙터에서 할당한 그래픽 품질 프리셋 설정 자산을 등록합니다.
    /// </summary>
    /// <param name="config">사용할 그래픽 품질 프리셋 설정 자산입니다.</param>
    public static void SetQualityPresetConfig(GameQualityPresetConfig config)
    {
        if (config == null)
        {
            return;
        }

        _qualityPresetConfig = config;
        _isQualityPresetConfigWarningLogged = false;
        _isQualityPresetIndexWarningLogged = false;
    }

    /// <summary>
    /// 저장된 환경설정을 불러와 런타임 시작 시 적용합니다.
    /// </summary>
    public static void InitializeRuntime()
    {
        if (_isRuntimeInitialized)
        {
            ApplyAll(GameSettingsStore.LoadOrCreateDefaults(), false);
            return;
        }

        _isRuntimeInitialized = true;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        ApplyAll(GameSettingsStore.LoadOrCreateDefaults(), false);
    }

    /// <summary>
    /// 전체 환경설정을 적용합니다.
    /// </summary>
    public static void ApplyAll(GameSettingsData settings, bool notify)
    {
        if (settings == null || Application.isBatchMode)
        {
            return;
        }

        settings.ClampValues();
        ApplyScreen(settings);
        ApplyGraphics(settings);
        ApplyAudio(settings);
        ApplySceneOptions(settings);
        ApplyMobileControlLayoutIfAvailable();
        GameSettingsRuntime.SetCurrentSettings(settings, notify);
    }

    /// <summary>
    /// 그래픽 품질과 FPS 제한을 적용합니다.
    /// </summary>
    public static void ApplyGraphics(GameSettingsData settings)
    {
        if (settings == null || Application.isBatchMode)
        {
            return;
        }

        bool isMobileMode = IsMobileMode();
        int qualityIndex = ResolveQualityIndex(settings.GraphicsQuality, isMobileMode);
        if (qualityIndex >= 0)
        {
            QualitySettings.SetQualityLevel(qualityIndex, true);
        }

        ApplyFrameRateLimit(settings, isMobileMode);
    }

    /// <summary>
    /// 현재 로드된 씬의 UI와 로컬 표시 옵션을 다시 적용합니다.
    /// </summary>
    public static void ApplySceneOptions(GameSettingsData settings)
    {
        if (settings == null || Application.isBatchMode)
        {
            return;
        }

        ApplyKeyInfoVisibility(settings.ShowKeyInfo);
        ApplyUiScale(settings);
    }

    /// <summary>
    /// 인스펙터에 할당된 품질 프리셋 인덱스를 반환합니다.
    /// </summary>
    public static int ResolveQualityIndex(GameGraphicsQualityPreset preset, bool isMobile)
    {
        GameQualityPresetConfig config = GetQualityPresetConfig();
        if (config != null && config.TryGetQualityLevelIndex(preset, isMobile, out int configQualityIndex))
        {
            return configQualityIndex;
        }

        if (config == null)
        {
            LogQualityPresetConfigWarning();
        }
        else
        {
            LogQualityPresetIndexWarning(preset, isMobile);
        }

        if (TryResolveQualityIndexByName(preset, isMobile, out int namedQualityIndex))
        {
            return namedQualityIndex;
        }

        if (TryResolveDefaultQualityIndex(preset, isMobile, out int fallbackQualityIndex))
        {
            return fallbackQualityIndex;
        }

        return QualitySettings.GetQualityLevel();
    }

    #endregion

    #region Private Methods

    private static void ApplyScreen(GameSettingsData settings)
    {
        if (IsMobileMode())
        {
            return;
        }

        FullScreenMode mode = settings.ScreenMode switch
        {
            GameScreenModeOption.Windowed => FullScreenMode.Windowed,
            GameScreenModeOption.BorderlessFullScreen => FullScreenMode.FullScreenWindow,
            _ => FullScreenMode.ExclusiveFullScreen
        };

        int width = settings.ResolutionWidth > 0 ? settings.ResolutionWidth : Screen.currentResolution.width;
        int height = settings.ResolutionHeight > 0 ? settings.ResolutionHeight : Screen.currentResolution.height;

        if (Screen.width != width || Screen.height != height || Screen.fullScreenMode != mode)
        {
            Screen.SetResolution(width, height, mode);
        }
    }

    private static void ApplyAudio(GameSettingsData settings)
    {
        AudioManager.Instance?.ApplyVolumes(
            settings.MasterVolume,
            settings.BgmVolume,
            settings.UiVolume,
            settings.SfxVolume,
            false);
    }

    private static void ApplyFrameRateLimit(GameSettingsData settings, bool isMobileMode)
    {
        int targetFrameRate = GameSettingsStore.NormalizeFpsLimit(settings.FpsLimit);
        QualitySettings.vSyncCount = !isMobileMode && settings.VSyncEnabled ? 1 : 0;
        Application.targetFrameRate = targetFrameRate;
    }

    private static void ApplyKeyInfoVisibility(bool isVisible)
    {
        foreach (Transform target in FindSceneTransformsByName("KeyInfoPanel"))
        {
            target.gameObject.SetActive(isVisible);
        }
    }

    private static void ApplyUiScale(GameSettingsData settings)
    {
        float scale = IsMobileMode()
            ? settings.MobileUiScale
            : ResolvePcUiScale(settings.PcUiScale);

        Canvas[] canvases = UnityEngine.Object.FindObjectsByType<Canvas>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        for (int i = 0; i < canvases.Length; i++)
        {
            Canvas canvas = canvases[i];
            if (canvas == null || !canvas.gameObject.scene.IsValid())
            {
                continue;
            }

            RectTransform canvasRect = canvas.transform as RectTransform;
            if (canvasRect == null)
            {
                continue;
            }

            for (int childIndex = 0; childIndex < canvasRect.childCount; childIndex++)
            {
                Transform child = canvasRect.GetChild(childIndex);
                if (!ShouldScaleUiRoot(child))
                {
                    continue;
                }

                GameSettingsUiScaleTarget scaleTarget = child.GetComponent<GameSettingsUiScaleTarget>();
                if (scaleTarget == null)
                {
                    scaleTarget = child.gameObject.AddComponent<GameSettingsUiScaleTarget>();
                }

                scaleTarget.ApplyScale(scale);
            }
        }
    }

    private static bool ShouldScaleUiRoot(Transform target)
    {
        if (target == null)
        {
            return false;
        }

        string objectName = target.name;
        if (objectName.Contains(SETTINGS_POPUP_NAME, StringComparison.OrdinalIgnoreCase) ||
            objectName.Contains("Loading", StringComparison.OrdinalIgnoreCase) ||
            objectName.Contains("EventSystem", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        RectTransform rectTransform = target as RectTransform;
        if (rectTransform == null)
        {
            return true;
        }

        bool isFullScreenStretch =
            rectTransform.anchorMin == Vector2.zero &&
            rectTransform.anchorMax == Vector2.one &&
            rectTransform.sizeDelta.sqrMagnitude <= 0.01f;

        return !isFullScreenStretch;
    }

    private static float ResolvePcUiScale(GameUiScaleOption option)
    {
        return option switch
        {
            GameUiScaleOption.Small => 0.9f,
            GameUiScaleOption.Large => 1.15f,
            _ => 1f
        };
    }

    private static bool IsMobileMode()
    {
        return Application.isMobilePlatform || MobileUIManager.IsForceMobile;
    }

    private static GameQualityPresetConfig GetQualityPresetConfig()
    {
        if (_qualityPresetConfig != null)
        {
            return _qualityPresetConfig;
        }

        GameQualityPresetConfig[] loadedConfigs = Resources.FindObjectsOfTypeAll<GameQualityPresetConfig>();
        if (loadedConfigs.Length > 0)
        {
            SetQualityPresetConfig(loadedConfigs[0]);
        }

        return _qualityPresetConfig;
    }

    private static bool TryResolveQualityIndexByName(
        GameGraphicsQualityPreset preset,
        bool isMobile,
        out int qualityIndex)
    {
        qualityIndex = -1;
        string presetName = GetQualityPresetName(preset);
        string[] platformPrefixes = isMobile
            ? new[] { "Mobile", "Android", "iOS" }
            : new[] { "Windows", "Standalone", "PC", "Desktop" };

        for (int i = 0; i < platformPrefixes.Length; i++)
        {
            if (TryFindQualityLevelName($"{platformPrefixes[i]}_{presetName}", out qualityIndex))
            {
                return true;
            }
        }

        string normalizedPresetName = NormalizeQualityName(presetName);
        string[] qualityNames = QualitySettings.names;

        for (int i = 0; i < qualityNames.Length; i++)
        {
            string normalizedQualityName = NormalizeQualityName(qualityNames[i]);
            if (normalizedQualityName.EndsWith(normalizedPresetName, StringComparison.Ordinal) &&
                IsPreferredQualityNameForMode(normalizedQualityName, isMobile))
            {
                qualityIndex = i;
                return true;
            }
        }

        for (int i = 0; i < qualityNames.Length; i++)
        {
            string normalizedQualityName = NormalizeQualityName(qualityNames[i]);
            if (normalizedQualityName.EndsWith(normalizedPresetName, StringComparison.Ordinal))
            {
                qualityIndex = i;
                return true;
            }
        }

        return false;
    }

    private static bool TryResolveDefaultQualityIndex(
        GameGraphicsQualityPreset preset,
        bool isMobile,
        out int qualityIndex)
    {
        qualityIndex = -1;
        int qualityLevelCount = QualitySettings.names.Length;
        if (qualityLevelCount <= 0)
        {
            return false;
        }

        int presetOffset = Mathf.Clamp((int)preset, 0, (int)GameGraphicsQualityPreset.VeryHigh);
        int platformOffset = isMobile && qualityLevelCount >= 10 ? 5 : 0;
        qualityIndex = Mathf.Clamp(platformOffset + presetOffset, 0, qualityLevelCount - 1);
        return true;
    }

    private static bool TryFindQualityLevelName(string qualityName, out int qualityIndex)
    {
        qualityIndex = -1;
        string normalizedTargetName = NormalizeQualityName(qualityName);
        string[] qualityNames = QualitySettings.names;

        for (int i = 0; i < qualityNames.Length; i++)
        {
            if (NormalizeQualityName(qualityNames[i]) == normalizedTargetName)
            {
                qualityIndex = i;
                return true;
            }
        }

        return false;
    }

    private static bool IsPreferredQualityNameForMode(string normalizedQualityName, bool isMobile)
    {
        bool hasMobileToken =
            normalizedQualityName.Contains("mobile", StringComparison.Ordinal) ||
            normalizedQualityName.Contains("android", StringComparison.Ordinal) ||
            normalizedQualityName.Contains("ios", StringComparison.Ordinal);

        bool hasPcToken =
            normalizedQualityName.Contains("windows", StringComparison.Ordinal) ||
            normalizedQualityName.Contains("standalone", StringComparison.Ordinal) ||
            normalizedQualityName.Contains("desktop", StringComparison.Ordinal) ||
            normalizedQualityName.Contains("pc", StringComparison.Ordinal);

        return isMobile ? hasMobileToken : hasPcToken || !hasMobileToken;
    }

    private static string NormalizeQualityName(string qualityName)
    {
        if (string.IsNullOrWhiteSpace(qualityName))
        {
            return string.Empty;
        }

        return qualityName
            .Replace("_", string.Empty)
            .Replace("-", string.Empty)
            .Replace(" ", string.Empty)
            .ToLowerInvariant();
    }

    private static string GetQualityPresetName(GameGraphicsQualityPreset preset)
    {
        return preset switch
        {
            GameGraphicsQualityPreset.VeryLow => "VeryLow",
            GameGraphicsQualityPreset.Low => "Low",
            GameGraphicsQualityPreset.Medium => "Medium",
            GameGraphicsQualityPreset.High => "High",
            GameGraphicsQualityPreset.VeryHigh => "VeryHigh",
            _ => "Medium"
        };
    }

    private static void LogQualityPresetConfigWarning()
    {
        if (_isQualityPresetConfigWarningLogged)
        {
            return;
        }

        _isQualityPresetConfigWarningLogged = true;
        Debug.LogWarning(
            "[GameSettingsApplier] GameQualityPresetConfig가 등록되지 않아 QualitySettings 이름/기본 인덱스 매핑으로 품질 기본값을 적용합니다. " +
            "Assets/Settings/GameQualityPresetConfig.asset을 Project Settings > Player > Preloaded Assets에 할당하면 인스펙터 매핑을 우선 사용합니다.");
    }

    private static void LogQualityPresetIndexWarning(GameGraphicsQualityPreset preset, bool isMobile)
    {
        if (_isQualityPresetIndexWarningLogged)
        {
            return;
        }

        _isQualityPresetIndexWarningLogged = true;
        Debug.LogWarning(
            $"[GameSettingsApplier] 유효하지 않은 Quality Level 인덱스입니다. " +
            $"Preset={preset}, IsMobile={isMobile}, QualityLevelCount={QualitySettings.names.Length}. " +
            "QualitySettings 이름/기본 인덱스 매핑으로 대체 적용합니다.");
    }

    private static void ApplyMobileControlLayoutIfAvailable()
    {
        Type applierType = FindTypeInLoadedAssemblies("MobileControlLayoutApplier");
        if (applierType == null)
        {
            return;
        }

        System.Reflection.MethodInfo method = applierType.GetMethod(
            "ApplySavedLayout",
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);

        if (method == null)
        {
            return;
        }

        try
        {
            method.Invoke(null, null);
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[GameSettingsApplier] 모바일 조작 UI 배치 적용 중 오류가 발생했습니다. {exception.Message}");
        }
    }

    private static Type FindTypeInLoadedAssemblies(string typeName)
    {
        System.Reflection.Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
        for (int i = 0; i < assemblies.Length; i++)
        {
            Type type = assemblies[i].GetType(typeName);
            if (type != null)
            {
                return type;
            }
        }

        return null;
    }

    private static IEnumerable<Transform> FindSceneTransformsByName(string objectName)
    {
        Transform[] transforms = UnityEngine.Object.FindObjectsByType<Transform>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        for (int i = 0; i < transforms.Length; i++)
        {
            Transform target = transforms[i];
            if (target != null &&
                target.gameObject.scene.IsValid() &&
                string.Equals(target.name, objectName, StringComparison.OrdinalIgnoreCase))
            {
                yield return target;
            }
        }
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        GameSettingsData settings = GameSettingsRuntime.CurrentSettings;
        ApplyGraphics(settings);
        ApplySceneOptions(settings);
        ApplyMobileControlLayoutIfAvailable();
    }

    #endregion
}
