using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 모바일 우측 조준 스틱의 터치 유지 상태를 추적합니다.
/// 조준 해제는 손가락을 떼는 순간에만 발생하도록 입력 상태를 분리합니다.
/// </summary>
public class MobileAimStickTouchTracker : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IEndDragHandler, IDragHandler
{
    #region Constants

    private const float RELEASE_CENTER_RADIUS_RATIO = 0.2f;

    #endregion

    #region Private Fields

    private static int _activePointerId = int.MinValue;
    private static float _lastPointerRadiusNormalized;
    private RectTransform _rectTransform;
    private RectTransform _trackingRectTransform;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        _rectTransform = transform as RectTransform;
        _trackingRectTransform = ResolveTrackingRectTransform();
    }

    private void OnEnable()
    {
        MobileAimInputState.HasTracker = true;
        ClearReleaseState();
        ResetPressedState();
    }

    private void OnDisable()
    {
        MobileAimInputState.HasTracker = false;
        ClearReleaseState();
        ResetPressedState();
    }

    #endregion

    #region Event Handlers

    public void OnPointerDown(PointerEventData eventData)
    {
        if (MobileAimInputState.IsAimStickPressed)
        {
            return;
        }

        ClearReleaseState();
        MobileAimInputState.IsAimStickPressed = true;
        _activePointerId = eventData.pointerId;
        UpdatePointerRadius(eventData);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        ReleaseIfActive(eventData);
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (MobileAimInputState.IsAimStickPressed)
        {
            return;
        }

        ClearReleaseState();
        MobileAimInputState.IsAimStickPressed = true;
        _activePointerId = eventData.pointerId;
        UpdatePointerRadius(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (eventData.pointerId != _activePointerId)
        {
            return;
        }

        UpdatePointerRadius(eventData);
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        ReleaseIfActive(eventData);
    }

    #endregion

    #region Helper Methods

    private void ReleaseIfActive(PointerEventData eventData)
    {
        if (eventData.pointerId != _activePointerId)
        {
            return;
        }

        bool releasedFromCenter =
            _lastPointerRadiusNormalized <= RELEASE_CENTER_RADIUS_RATIO;
        MobileAimInputState.WasReleasedFromCenter = releasedFromCenter;
        MobileAimInputState.WasReleasedWithFireIntent = !releasedFromCenter;
        Debug.Log(
            $"[BallisticDebug][AimStickRelease] pointerId={eventData.pointerId} " +
            $"radius={_lastPointerRadiusNormalized:F3} " +
            $"releasedFromCenter={releasedFromCenter} " +
            $"releasedWithFireIntent={!releasedFromCenter} " +
            $"rawAimMagnitude={MobileAimInputState.RawAimMagnitude:F3} " +
            $"lastPressedRawAimMagnitude={MobileAimInputState.LastPressedRawAimMagnitude:F3}",
            this);
        ResetPressedState();
    }

    private void UpdatePointerRadius(PointerEventData eventData)
    {
        RectTransform targetRect = _trackingRectTransform != null
            ? _trackingRectTransform
            : _rectTransform;
        if (targetRect == null)
        {
            _lastPointerRadiusNormalized = 0f;
            return;
        }

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                targetRect,
                eventData.position,
                eventData.pressEventCamera,
                out Vector2 localPoint))
        {
            return;
        }

        float halfMinSize = Mathf.Max(Mathf.Min(targetRect.rect.width, targetRect.rect.height) * 0.5f, 0.0001f);
        _lastPointerRadiusNormalized = Mathf.Clamp01(localPoint.magnitude / halfMinSize);
        MobileAimInputState.PointerRadiusNormalized = _lastPointerRadiusNormalized;
    }

    private RectTransform ResolveTrackingRectTransform()
    {
        if (_rectTransform == null)
        {
            return null;
        }

        RectTransform parentRect = _rectTransform.parent as RectTransform;
        if (parentRect == null)
        {
            return _rectTransform;
        }

        float currentSize = Mathf.Min(_rectTransform.rect.width, _rectTransform.rect.height);
        float parentSize = Mathf.Min(parentRect.rect.width, parentRect.rect.height);
        return parentSize > currentSize
            ? parentRect
            : _rectTransform;
    }

    private static void ClearReleaseState()
    {
        MobileAimInputState.WasReleasedFromCenter = false;
        MobileAimInputState.WasReleasedWithFireIntent = false;
    }

    private static void ResetPressedState()
    {
        MobileAimInputState.IsAimStickPressed = false;
        MobileAimInputState.RawAimMagnitude = 0f;
        MobileAimInputState.PointerRadiusNormalized = 0f;
        MobileAimInputState.LastPressedRawAimMagnitude = 0f;
        _lastPointerRadiusNormalized = 0f;
        _activePointerId = int.MinValue;
    }

    #endregion
}
