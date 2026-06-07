using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 모바일 조작 UI 배치 설정을 씬의 RectTransform에 적용합니다.
/// </summary>
public static class MobileControlLayoutApplier
{
    #region Public Methods

    /// <summary>
    /// 저장된 모바일 조작 UI 배치를 현재 씬에 적용합니다.
    /// </summary>
    public static void ApplySavedLayout()
    {
        Dictionary<MobileControlElementId, RectTransform> targets = FindControlTargets();

        foreach (KeyValuePair<MobileControlElementId, RectTransform> pair in targets)
        {
            MobileControlLayoutTarget layoutTarget = GetOrAddLayoutTarget(pair.Value);
            if (layoutTarget == null)
            {
                continue;
            }

            MobileControlLayoutData data = MobileControlLayoutStore.Load(pair.Key);
            if (data.HasSavedValue)
            {
                layoutTarget.Apply(data.AnchoredPosition, data.Scale, data.Alpha);
            }
        }
    }

    /// <summary>
    /// 현재 씬의 모바일 조작 UI 배치를 저장합니다.
    /// </summary>
    public static void SaveCurrentLayout()
    {
        Dictionary<MobileControlElementId, RectTransform> targets = FindControlTargets();

        foreach (KeyValuePair<MobileControlElementId, RectTransform> pair in targets)
        {
            MobileControlLayoutTarget layoutTarget = GetOrAddLayoutTarget(pair.Value);
            if (layoutTarget == null)
            {
                continue;
            }

            float scale = layoutTarget.DefaultLocalScale.x == 0f
                ? 1f
                : pair.Value.localScale.x / layoutTarget.DefaultLocalScale.x;

            CanvasGroup canvasGroup = pair.Value.GetComponent<CanvasGroup>();
            float alpha = canvasGroup != null ? canvasGroup.alpha : layoutTarget.DefaultAlpha;

            MobileControlLayoutStore.Save(pair.Key, pair.Value.anchoredPosition, scale, alpha);
        }
    }

    /// <summary>
    /// 모바일 조작 UI 배치를 기본값으로 초기화합니다.
    /// </summary>
    public static void ResetLayout()
    {
        MobileControlLayoutStore.ResetAll();
        Dictionary<MobileControlElementId, RectTransform> targets = FindControlTargets();

        foreach (KeyValuePair<MobileControlElementId, RectTransform> pair in targets)
        {
            MobileControlLayoutTarget layoutTarget = GetOrAddLayoutTarget(pair.Value);
            layoutTarget?.RestoreDefault();
        }
    }

    /// <summary>
    /// 현재 씬에서 모바일 조작 UI 대상을 찾습니다.
    /// </summary>
    public static Dictionary<MobileControlElementId, RectTransform> FindControlTargets()
    {
        Dictionary<MobileControlElementId, RectTransform> result = new();
        RectTransform[] rectTransforms = UnityEngine.Object.FindObjectsByType<RectTransform>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        for (int i = 0; i < rectTransforms.Length; i++)
        {
            RectTransform rectTransform = rectTransforms[i];
            if (rectTransform == null || !rectTransform.gameObject.scene.IsValid())
            {
                continue;
            }

            if (!TryResolveElementId(rectTransform.name, out MobileControlElementId elementId))
            {
                continue;
            }

            if (!result.ContainsKey(elementId))
            {
                result.Add(elementId, rectTransform);
            }
        }

        return result;
    }

    /// <summary>
    /// 대상 이름을 사용자 표시명으로 변환합니다.
    /// </summary>
    public static string GetDisplayName(MobileControlElementId elementId)
    {
        return elementId switch
        {
            MobileControlElementId.LeftStick => "이동 조이스틱",
            MobileControlElementId.RightStick => "조준 조이스틱",
            MobileControlElementId.DashButton => "대시 버튼",
            MobileControlElementId.ActionButton => "액션 버튼",
            _ => elementId.ToString()
        };
    }

    #endregion

    #region Private Methods

    private static MobileControlLayoutTarget GetOrAddLayoutTarget(RectTransform rectTransform)
    {
        if (rectTransform == null)
        {
            return null;
        }

        MobileControlLayoutTarget target = rectTransform.GetComponent<MobileControlLayoutTarget>();
        if (target == null)
        {
            target = rectTransform.gameObject.AddComponent<MobileControlLayoutTarget>();
        }

        target.EnsureInitialized();
        return target;
    }

    private static bool TryResolveElementId(string objectName, out MobileControlElementId elementId)
    {
        foreach (MobileControlElementId candidate in Enum.GetValues(typeof(MobileControlElementId)))
        {
            if (string.Equals(objectName, candidate.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                elementId = candidate;
                return true;
            }
        }

        elementId = default;
        return false;
    }

    #endregion
}
