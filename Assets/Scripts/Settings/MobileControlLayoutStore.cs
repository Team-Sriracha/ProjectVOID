using UnityEngine;

/// <summary>
/// 모바일 조작 UI 배치 설정을 PlayerPrefs에 저장합니다.
/// </summary>
public static class MobileControlLayoutStore
{
    #region Constants

    private const string KEY_PREFIX = "settings.mobile_layout.";

    #endregion

    #region Public Methods

    /// <summary>
    /// 지정한 조작 UI 배치값을 불러옵니다.
    /// </summary>
    public static MobileControlLayoutData Load(MobileControlElementId elementId)
    {
        string prefix = BuildKeyPrefix(elementId);
        bool hasSavedValue = PlayerPrefs.HasKey(prefix + "x");

        return new MobileControlLayoutData(
            new Vector2(
                PlayerPrefs.GetFloat(prefix + "x", 0f),
                PlayerPrefs.GetFloat(prefix + "y", 0f)),
            PlayerPrefs.GetFloat(prefix + "scale", 1f),
            PlayerPrefs.GetFloat(prefix + "alpha", 1f),
            hasSavedValue);
    }

    /// <summary>
    /// 지정한 조작 UI 배치값을 저장합니다.
    /// </summary>
    public static void Save(MobileControlElementId elementId, Vector2 anchoredPosition, float scale, float alpha)
    {
        string prefix = BuildKeyPrefix(elementId);
        PlayerPrefs.SetFloat(prefix + "x", anchoredPosition.x);
        PlayerPrefs.SetFloat(prefix + "y", anchoredPosition.y);
        PlayerPrefs.SetFloat(prefix + "scale", Mathf.Clamp(scale, 0.5f, 2f));
        PlayerPrefs.SetFloat(prefix + "alpha", Mathf.Clamp(alpha, 0.3f, 1f));
        PlayerPrefs.Save();
    }

    /// <summary>
    /// 모든 모바일 조작 UI 배치값을 삭제합니다.
    /// </summary>
    public static void ResetAll()
    {
        foreach (MobileControlElementId elementId in System.Enum.GetValues(typeof(MobileControlElementId)))
        {
            string prefix = BuildKeyPrefix(elementId);
            PlayerPrefs.DeleteKey(prefix + "x");
            PlayerPrefs.DeleteKey(prefix + "y");
            PlayerPrefs.DeleteKey(prefix + "scale");
            PlayerPrefs.DeleteKey(prefix + "alpha");
        }

        PlayerPrefs.Save();
    }

    #endregion

    #region Private Methods

    private static string BuildKeyPrefix(MobileControlElementId elementId)
    {
        return KEY_PREFIX + elementId + ".";
    }

    #endregion
}
