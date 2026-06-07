using UnityEngine;

/// <summary>
/// 플랫폼별 런타임 성능 설정을 환경설정 저장값 기준으로 초기화합니다.
/// </summary>
public static class MobilePerformanceConfigurator
{
    #region Initialization

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void ApplyPerformanceSettings()
    {
        if (Application.isBatchMode)
        {
            return;
        }

        GameSettingsApplier.InitializeRuntime();

        Debug.Log(
            $"[MobilePerformanceConfigurator] 환경설정 기반 성능 설정 적용. " +
            $"Platform={Application.platform}, TargetFrameRate={Application.targetFrameRate}, vSyncCount={QualitySettings.vSyncCount}");
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void ReapplyPerformanceSettingsAfterSceneLoad()
    {
        if (Application.isBatchMode)
        {
            return;
        }

        GameSettingsApplier.ApplyGraphics(GameSettingsRuntime.CurrentSettings);

        Debug.Log(
            $"[MobilePerformanceConfigurator] 씬 로드 후 환경설정 기반 성능 설정 재적용. " +
            $"Platform={Application.platform}, TargetFrameRate={Application.targetFrameRate}, vSyncCount={QualitySettings.vSyncCount}");
    }

    #endregion
}
