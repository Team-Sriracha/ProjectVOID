using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// UI와 게임 화면에서 사용하는 커서 변경 공통 기능을 제공합니다.
/// </summary>
public static class UICursorUtility
{
    #region Private Fields

    private static readonly List<RaycastResult> _raycastResults = new(16);
    private static PointerEventData _pointerEventData;
    private static EventSystem _currentEventSystem;
    private static Texture2D _currentTexture;
    private static Vector2 _currentHotspot;
    private static CursorMode _currentCursorMode = CursorMode.Auto;
    private static bool _hasAppliedCursor;

    #endregion

    #region Public Methods

    /// <summary>
    /// 현재 마우스 아래에 상호작용 가능한 버튼이 있으면 버튼 커서를 적용합니다.
    /// </summary>
    /// <param name="buttonCursor">버튼 hover 상태에서 사용할 커서 텍스처입니다.</param>
    /// <param name="hotspot">커서 기준점입니다.</param>
    /// <param name="cursorMode">커서 렌더링 모드입니다.</param>
    /// <returns>버튼 커서를 적용했으면 true를 반환합니다.</returns>
    public static bool TryApplyButtonCursor(
        Texture2D buttonCursor,
        Vector2 hotspot,
        CursorMode cursorMode = CursorMode.Auto)
    {
        if (ShouldSkipCustomCursor())
        {
            return false;
        }

        if (!TryRaycastPointerUi())
        {
            return false;
        }

        foreach (RaycastResult result in _raycastResults)
        {
            if (result.gameObject == null)
            {
                continue;
            }

            Button button = result.gameObject.GetComponentInParent<Button>();
            if (button == null || !button.IsActive() || !button.IsInteractable())
            {
                continue;
            }

            ApplyCursor(buttonCursor, hotspot, cursorMode);
            return true;
        }

        return false;
    }

    /// <summary>
    /// 현재 마우스 아래에 UI Raycast 대상이 있는지 반환합니다.
    /// </summary>
    public static bool IsPointerOverAnyUi()
    {
        if (ShouldSkipCustomCursor())
        {
            return false;
        }

        return TryRaycastPointerUi() && _raycastResults.Count > 0;
    }

    /// <summary>
    /// 지정한 커서를 적용합니다.
    /// </summary>
    /// <param name="texture">커서 텍스처입니다. null이면 프로젝트 기본 커서로 복귀합니다.</param>
    /// <param name="hotspot">커서 기준점입니다.</param>
    /// <param name="cursorMode">커서 렌더링 모드입니다.</param>
    public static void ApplyCursor(
        Texture2D texture,
        Vector2 hotspot,
        CursorMode cursorMode = CursorMode.Auto)
    {
        if (ShouldSkipCustomCursor())
        {
            if (_hasAppliedCursor && _currentTexture != null)
            {
                Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
                _currentTexture = null;
                _currentHotspot = Vector2.zero;
                _currentCursorMode = CursorMode.Auto;
            }

            return;
        }

        if (_hasAppliedCursor &&
            _currentTexture == texture &&
            _currentHotspot == hotspot &&
            _currentCursorMode == cursorMode)
        {
            return;
        }

        Cursor.SetCursor(texture, hotspot, cursorMode);
        _currentTexture = texture;
        _currentHotspot = hotspot;
        _currentCursorMode = cursorMode;
        _hasAppliedCursor = true;
    }

    /// <summary>
    /// Unity Player Settings에 지정된 기본 커서로 복귀합니다.
    /// </summary>
    public static void ApplyDefaultCursor()
    {
        ApplyCursor(null, Vector2.zero, CursorMode.Auto);
    }

    #endregion

    #region Helper Methods

    private static bool TryRaycastPointerUi()
    {
        _raycastResults.Clear();

        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null || Mouse.current == null)
        {
            return false;
        }

        if (_pointerEventData == null || _currentEventSystem != eventSystem)
        {
            _currentEventSystem = eventSystem;
            _pointerEventData = new PointerEventData(eventSystem);
        }
        else
        {
            _pointerEventData.Reset();
        }

        _pointerEventData.position = Mouse.current.position.ReadValue();
        eventSystem.RaycastAll(_pointerEventData, _raycastResults);

        return _raycastResults.Count > 0;
    }

    private static bool ShouldSkipCustomCursor()
    {
        return Application.isMobilePlatform || MobileUIManager.IsForceMobile;
    }

    #endregion
}
