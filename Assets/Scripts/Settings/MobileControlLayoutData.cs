using UnityEngine;

/// <summary>
/// 모바일 조작 UI 하나의 배치 설정입니다.
/// </summary>
public readonly struct MobileControlLayoutData
{
    #region Properties

    public Vector2 AnchoredPosition { get; }
    public float Scale { get; }
    public float Alpha { get; }
    public bool HasSavedValue { get; }

    #endregion

    #region Constructors

    public MobileControlLayoutData(Vector2 anchoredPosition, float scale, float alpha, bool hasSavedValue)
    {
        AnchoredPosition = anchoredPosition;
        Scale = Mathf.Clamp(scale, 0.5f, 2f);
        Alpha = Mathf.Clamp(alpha, 0.3f, 1f);
        HasSavedValue = hasSavedValue;
    }

    #endregion
}
