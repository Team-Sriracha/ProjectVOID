using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 오프스크린 인디케이터 프리팹의 표시 상태, 위치, 프레임 회전, 내부 아이콘을 제어합니다.
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class OffscreenIndicatorView : MonoBehaviour
{
    #region Serialized Fields

    [Header("UI 참조")]
    [Tooltip("인디케이터 루트 RectTransform입니다. 비워두면 자기 자신의 RectTransform을 사용합니다.")]
    [SerializeField] private RectTransform _rectTransform;

    [Tooltip("목표 방향으로 회전할 외곽 프레임 Image입니다.")]
    [SerializeField] private Image _frameImage;

    [Tooltip("회전하지 않고 Sprite만 교체할 내부 아이콘 Image입니다.")]
    [SerializeField] private Image _iconImage;

    [Tooltip("표시/숨김 제어용 CanvasGroup입니다. 비워두면 선택적으로 자동 탐색합니다.")]
    [SerializeField] private CanvasGroup _canvasGroup;

    #endregion

    #region Properties

    /// <summary>
    /// 인디케이터 루트 RectTransform을 반환합니다.
    /// </summary>
    public RectTransform RectTransform => _rectTransform;

    #endregion

    #region Private Fields

    private Sprite _defaultIconSprite;
    private bool _hasCachedDefaultIcon;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        InitializeReferences();
        ResetView();
    }

    #endregion

    #region Public API

    /// <summary>
    /// 인디케이터를 지정한 아이콘으로 초기화합니다.
    /// </summary>
    /// <param name="iconSprite">표시할 내부 아이콘 Sprite입니다. null이면 프리팹 기본 Sprite를 유지합니다.</param>
    public void Initialize(Sprite iconSprite)
    {
        InitializeReferences();

        if (_iconImage != null)
        {
            CacheDefaultIconIfNeeded();
            _iconImage.sprite = iconSprite != null ? iconSprite : _defaultIconSprite;
        }

        SetVisible(true);
    }

    /// <summary>
    /// 인디케이터 위치와 프레임 회전을 갱신합니다.
    /// </summary>
    /// <param name="anchoredPosition">부모 RectTransform 기준 앵커 위치입니다.</param>
    /// <param name="frameRotationDegrees">외곽 프레임 Z축 회전 각도입니다.</param>
    public void UpdatePresentation(Vector2 anchoredPosition, float frameRotationDegrees)
    {
        InitializeReferences();

        if (_rectTransform != null)
        {
            _rectTransform.anchoredPosition = anchoredPosition;
            _rectTransform.localRotation = Quaternion.identity;
        }

        if (_frameImage != null)
        {
            _frameImage.rectTransform.localRotation = Quaternion.Euler(0f, 0f, frameRotationDegrees);
        }

        if (_iconImage != null)
        {
            _iconImage.rectTransform.localRotation = Quaternion.identity;
        }
    }

    /// <summary>
    /// 인디케이터를 풀 반환 직전 상태로 초기화합니다.
    /// </summary>
    public void ResetView()
    {
        InitializeReferences();

        if (_rectTransform != null)
        {
            _rectTransform.anchoredPosition = Vector2.zero;
            _rectTransform.localRotation = Quaternion.identity;
        }

        if (_frameImage != null)
        {
            _frameImage.rectTransform.localRotation = Quaternion.identity;
        }

        if (_iconImage != null)
        {
            _iconImage.rectTransform.localRotation = Quaternion.identity;
        }

        SetVisible(false);
    }

    /// <summary>
    /// 인디케이터 표시 여부를 설정합니다.
    /// </summary>
    /// <param name="isVisible">표시 여부입니다.</param>
    public void SetVisible(bool isVisible)
    {
        InitializeReferences();

        if (_canvasGroup != null)
        {
            _canvasGroup.alpha = isVisible ? 1f : 0f;
            _canvasGroup.blocksRaycasts = false;
            _canvasGroup.interactable = false;
        }

        gameObject.SetActive(isVisible);
    }

    #endregion

    #region Helper Methods

    private void InitializeReferences()
    {
        if (_rectTransform == null)
        {
            _rectTransform = GetComponent<RectTransform>();
        }

        if (_canvasGroup == null)
        {
            _canvasGroup = GetComponent<CanvasGroup>();
        }

        CacheDefaultIconIfNeeded();
    }

    private void CacheDefaultIconIfNeeded()
    {
        if (_hasCachedDefaultIcon || _iconImage == null)
        {
            return;
        }

        _defaultIconSprite = _iconImage.sprite;
        _hasCachedDefaultIcon = true;
    }

    #endregion
}
