using UnityEngine;

/// <summary>
/// 모바일 조작 UI의 기본 배치 정보를 보존하고 설정값을 적용합니다.
/// </summary>
public sealed class MobileControlLayoutTarget : MonoBehaviour
{
    #region Private Fields

    private RectTransform _rectTransform;
    private CanvasGroup _canvasGroup;
    private Vector2 _defaultAnchoredPosition;
    private Vector3 _defaultLocalScale;
    private float _defaultAlpha = 1f;
    private bool _isInitialized;

    #endregion

    #region Properties

    public RectTransform RectTransform => _rectTransform;
    public Vector2 DefaultAnchoredPosition => _defaultAnchoredPosition;
    public Vector3 DefaultLocalScale => _defaultLocalScale;
    public float DefaultAlpha => _defaultAlpha;

    #endregion

    #region Public Methods

    /// <summary>
    /// 기본 배치값을 캡처합니다.
    /// </summary>
    public void EnsureInitialized()
    {
        if (_isInitialized)
        {
            return;
        }

        _rectTransform = transform as RectTransform;
        if (_rectTransform == null)
        {
            return;
        }

        _canvasGroup = GetComponent<CanvasGroup>();
        _defaultAnchoredPosition = _rectTransform.anchoredPosition;
        _defaultLocalScale = _rectTransform.localScale;
        _defaultAlpha = _canvasGroup != null ? _canvasGroup.alpha : 1f;
        _isInitialized = true;
    }

    /// <summary>
    /// 지정한 배치값을 적용합니다.
    /// </summary>
    public void Apply(Vector2 anchoredPosition, float scale, float alpha)
    {
        EnsureInitialized();
        if (_rectTransform == null)
        {
            return;
        }

        _rectTransform.anchoredPosition = anchoredPosition;
        _rectTransform.localScale = _defaultLocalScale * Mathf.Clamp(scale, 0.5f, 2f);

        if (_canvasGroup == null)
        {
            _canvasGroup = gameObject.AddComponent<CanvasGroup>();
        }

        _canvasGroup.alpha = Mathf.Clamp(alpha, 0.3f, 1f);
    }

    /// <summary>
    /// 기본 배치값으로 복구합니다.
    /// </summary>
    public void RestoreDefault()
    {
        EnsureInitialized();
        Apply(_defaultAnchoredPosition, 1f, _defaultAlpha);
    }

    #endregion
}
