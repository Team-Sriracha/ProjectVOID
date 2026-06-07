using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 모바일 조작 UI의 위치/크기/투명도를 런타임에서 편집하는 오버레이입니다.
/// </summary>
public sealed class MobileControlLayoutEditor : MonoBehaviour
{
    #region Constants

    private static readonly Color BACKGROUND_COLOR = new(0f, 0f, 0f, 0.72f);
    private static readonly Color PANEL_COLOR = new(0.02f, 0.04f, 0.07f, 0.94f);
    private static readonly Color ACCENT_COLOR = new(0.12f, 0.62f, 1f, 1f);

    #endregion

    #region Private Fields

    private readonly List<MobileControlEditHandle> _handles = new();
    private RectTransform _rootRect;
    private Canvas _canvas;
    private Action _onClosed;
    private Slider _scaleSlider;
    private Slider _alphaSlider;
    private TMP_Text _selectedNameText;
    private MobileControlEditHandle _selectedHandle;

    #endregion

    #region Public Methods

    /// <summary>
    /// 모바일 조작 UI 편집 오버레이를 엽니다.
    /// </summary>
    public static void Open(Canvas canvas, Action onClosed)
    {
        if (canvas == null)
        {
            Debug.LogWarning("[MobileControlLayoutEditor] Canvas를 찾지 못해 편집 모드를 열 수 없습니다.");
            onClosed?.Invoke();
            return;
        }

        GameObject editorObject = new GameObject("MobileControlLayoutEditor", typeof(RectTransform));
        editorObject.transform.SetParent(canvas.transform, false);
        editorObject.transform.SetAsLastSibling();

        MobileControlLayoutEditor editor = editorObject.AddComponent<MobileControlLayoutEditor>();
        editor.Initialize(canvas, onClosed);
    }

    /// <summary>
    /// 선택된 편집 핸들을 설정합니다.
    /// </summary>
    public void SelectHandle(MobileControlEditHandle handle)
    {
        _selectedHandle = handle;
        _selectedNameText.text = handle != null ? handle.DisplayName : "선택 없음";

        if (handle == null)
        {
            return;
        }

        _scaleSlider.SetValueWithoutNotify(handle.Scale);
        _alphaSlider.SetValueWithoutNotify(handle.Alpha);
    }

    #endregion

    #region Initialization

    private void Initialize(Canvas canvas, Action onClosed)
    {
        _canvas = canvas;
        _onClosed = onClosed;
        _rootRect = transform as RectTransform;
        _rootRect.anchorMin = Vector2.zero;
        _rootRect.anchorMax = Vector2.one;
        _rootRect.offsetMin = Vector2.zero;
        _rootRect.offsetMax = Vector2.zero;

        BuildBackground();
        BuildTopPanel();
        BuildHandles();

        if (_handles.Count > 0)
        {
            SelectHandle(_handles[0]);
        }
    }

    private void BuildBackground()
    {
        Image background = gameObject.AddComponent<Image>();
        background.color = BACKGROUND_COLOR;
        background.raycastTarget = false;
    }

    private void BuildTopPanel()
    {
        RectTransform panel = CreateRect("편집 패널", _rootRect);
        panel.anchorMin = new Vector2(0.5f, 1f);
        panel.anchorMax = new Vector2(0.5f, 1f);
        panel.pivot = new Vector2(0.5f, 1f);
        panel.anchoredPosition = new Vector2(0f, -24f);
        panel.sizeDelta = new Vector2(920f, 190f);

        Image panelImage = panel.gameObject.AddComponent<Image>();
        panelImage.color = PANEL_COLOR;

        VerticalLayoutGroup vertical = panel.gameObject.AddComponent<VerticalLayoutGroup>();
        vertical.padding = new RectOffset(24, 24, 16, 16);
        vertical.spacing = 10f;

        TMP_Text title = CreateText("모바일 조작 UI 편집", panel, 26f, FontStyles.Bold);
        title.color = Color.white;
        title.alignment = TextAlignmentOptions.Left;

        TMP_Text guide = CreateText("파란 영역을 드래그해서 위치를 바꾸고, 아래 슬라이더로 선택한 UI의 크기와 투명도를 조정합니다.", panel, 18f, FontStyles.Normal);
        guide.color = new Color(0.82f, 0.9f, 1f, 1f);
        guide.alignment = TextAlignmentOptions.Left;

        RectTransform selectedRow = CreateHorizontalRow(panel, 36f);
        CreateText("선택:", selectedRow, 18f, FontStyles.Bold);
        _selectedNameText = CreateText("선택 없음", selectedRow, 18f, FontStyles.Normal);
        _selectedNameText.color = ACCENT_COLOR;

        RectTransform sliderRow = CreateHorizontalRow(panel, 40f);
        _scaleSlider = CreateLabeledSlider(sliderRow, "크기", 0.5f, 2f, 1f, HandleScaleChanged);
        _alphaSlider = CreateLabeledSlider(sliderRow, "투명도", 0.3f, 1f, 1f, HandleAlphaChanged);

        RectTransform buttonRow = CreateHorizontalRow(panel, 44f);
        CreateButton(buttonRow, "초기화", ResetLayout);
        CreateButton(buttonRow, "취소", CloseWithoutSave);
        CreateButton(buttonRow, "저장", SaveAndClose, true);
    }

    private void BuildHandles()
    {
        Dictionary<MobileControlElementId, RectTransform> targets = MobileControlLayoutApplier.FindControlTargets();
        if (targets.Count == 0)
        {
            TMP_Text warning = CreateText("편집 가능한 모바일 조작 UI를 현재 씬에서 찾지 못했습니다.", _rootRect, 28f, FontStyles.Bold);
            warning.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            warning.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            warning.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            warning.rectTransform.anchoredPosition = Vector2.zero;
            warning.rectTransform.sizeDelta = new Vector2(900f, 80f);
            warning.alignment = TextAlignmentOptions.Center;
            warning.color = Color.white;
            return;
        }

        foreach (KeyValuePair<MobileControlElementId, RectTransform> pair in targets)
        {
            RectTransform handleRect = CreateRect($"{pair.Key}_EditHandle", _rootRect);
            Image handleImage = handleRect.gameObject.AddComponent<Image>();
            handleImage.color = new Color(0.1f, 0.55f, 1f, 0.28f);
            handleImage.raycastTarget = true;

            Outline outline = handleRect.gameObject.AddComponent<Outline>();
            outline.effectColor = ACCENT_COLOR;
            outline.effectDistance = new Vector2(3f, -3f);

            MobileControlEditHandle handle = handleRect.gameObject.AddComponent<MobileControlEditHandle>();
            handle.Initialize(
                this,
                pair.Value,
                _rootRect,
                _canvas,
                MobileControlLayoutApplier.GetDisplayName(pair.Key));

            _handles.Add(handle);
        }
    }

    #endregion

    #region UI Events

    private void HandleScaleChanged(float value)
    {
        _selectedHandle?.SetScale(value);
    }

    private void HandleAlphaChanged(float value)
    {
        _selectedHandle?.SetAlpha(value);
    }

    private void ResetLayout()
    {
        MobileControlLayoutApplier.ResetLayout();

        for (int i = 0; i < _handles.Count; i++)
        {
            _handles[i].RefreshFromTarget();
        }

        if (_selectedHandle != null)
        {
            SelectHandle(_selectedHandle);
        }
    }

    private void SaveAndClose()
    {
        MobileControlLayoutApplier.SaveCurrentLayout();
        Close();
    }

    private void CloseWithoutSave()
    {
        MobileControlLayoutApplier.ApplySavedLayout();
        Close();
    }

    private void Close()
    {
        _onClosed?.Invoke();
        Destroy(gameObject);
    }

    #endregion

    #region Factory Methods

    private static RectTransform CreateRect(string objectName, Transform parent)
    {
        GameObject child = new GameObject(objectName, typeof(RectTransform));
        child.transform.SetParent(parent, false);
        return child.transform as RectTransform;
    }

    private static TMP_Text CreateText(string text, Transform parent, float fontSize, FontStyles style)
    {
        RectTransform rect = CreateRect("Text", parent);
        TMP_Text label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.text = text;
        label.fontSize = fontSize;
        label.fontStyle = style;
        label.color = Color.white;
        return label;
    }

    private static RectTransform CreateHorizontalRow(Transform parent, float height)
    {
        RectTransform row = CreateRect("Row", parent);
        row.sizeDelta = new Vector2(0f, height);

        HorizontalLayoutGroup horizontal = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        horizontal.spacing = 12f;
        horizontal.childAlignment = TextAnchor.MiddleLeft;
        horizontal.childControlWidth = true;
        horizontal.childControlHeight = true;
        horizontal.childForceExpandWidth = false;
        horizontal.childForceExpandHeight = false;

        LayoutElement layoutElement = row.gameObject.AddComponent<LayoutElement>();
        layoutElement.preferredHeight = height;
        return row;
    }

    private Slider CreateLabeledSlider(Transform parent, string label, float min, float max, float value, UnityEngine.Events.UnityAction<float> callback)
    {
        RectTransform group = CreateHorizontalRow(parent, 36f);
        LayoutElement groupLayout = group.GetComponent<LayoutElement>();
        if (groupLayout == null)
        {
            groupLayout = group.gameObject.AddComponent<LayoutElement>();
        }

        groupLayout.preferredWidth = 360f;

        TMP_Text labelText = CreateText(label, group, 16f, FontStyles.Bold);
        LayoutElement labelLayout = labelText.gameObject.AddComponent<LayoutElement>();
        labelLayout.preferredWidth = 70f;

        Slider slider = CreateSlider(group, min, max, value);
        slider.onValueChanged.AddListener(callback);
        return slider;
    }

    private static Slider CreateSlider(Transform parent, float min, float max, float value)
    {
        RectTransform sliderRect = CreateRect("Slider", parent);
        sliderRect.sizeDelta = new Vector2(230f, 28f);

        Slider slider = sliderRect.gameObject.AddComponent<Slider>();
        slider.minValue = min;
        slider.maxValue = max;
        slider.value = value;

        RectTransform background = CreateRect("Background", sliderRect);
        background.anchorMin = new Vector2(0f, 0.35f);
        background.anchorMax = new Vector2(1f, 0.65f);
        background.offsetMin = Vector2.zero;
        background.offsetMax = Vector2.zero;
        background.gameObject.AddComponent<Image>().color = new Color(0.18f, 0.18f, 0.2f, 1f);

        RectTransform fillArea = CreateRect("Fill Area", sliderRect);
        fillArea.anchorMin = Vector2.zero;
        fillArea.anchorMax = Vector2.one;
        fillArea.offsetMin = Vector2.zero;
        fillArea.offsetMax = Vector2.zero;

        RectTransform fill = CreateRect("Fill", fillArea);
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = Vector2.one;
        fill.offsetMin = Vector2.zero;
        fill.offsetMax = Vector2.zero;
        fill.gameObject.AddComponent<Image>().color = ACCENT_COLOR;

        RectTransform handleArea = CreateRect("Handle Slide Area", sliderRect);
        handleArea.anchorMin = Vector2.zero;
        handleArea.anchorMax = Vector2.one;
        handleArea.offsetMin = Vector2.zero;
        handleArea.offsetMax = Vector2.zero;

        RectTransform handle = CreateRect("Handle", handleArea);
        handle.sizeDelta = new Vector2(24f, 24f);
        handle.gameObject.AddComponent<Image>().color = Color.white;

        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handle.GetComponent<Image>();
        return slider;
    }

    private static Button CreateButton(Transform parent, string text, UnityEngine.Events.UnityAction callback, bool accent = false)
    {
        RectTransform buttonRect = CreateRect(text + "Button", parent);
        buttonRect.sizeDelta = new Vector2(160f, 42f);

        Image image = buttonRect.gameObject.AddComponent<Image>();
        image.color = accent ? ACCENT_COLOR : new Color(0.18f, 0.2f, 0.24f, 1f);

        Button button = buttonRect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(callback);

        TMP_Text label = CreateText(text, buttonRect, 18f, FontStyles.Bold);
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = Vector2.zero;
        label.rectTransform.offsetMax = Vector2.zero;
        label.alignment = TextAlignmentOptions.Center;
        return button;
    }

    #endregion
}

/// <summary>
/// 모바일 조작 UI 편집용 드래그 핸들입니다.
/// </summary>
public sealed class MobileControlEditHandle : MonoBehaviour, IPointerDownHandler, IDragHandler
{
    #region Private Fields

    private MobileControlLayoutEditor _editor;
    private RectTransform _target;
    private RectTransform _handleRect;
    private RectTransform _overlayRect;
    private Canvas _canvas;
    private MobileControlLayoutTarget _layoutTarget;

    #endregion

    #region Properties

    /// <summary>
    /// 편집 대상 표시 이름입니다.
    /// </summary>
    public string DisplayName { get; private set; }

    /// <summary>
    /// 현재 대상 UI 크기 배율입니다.
    /// </summary>
    public float Scale { get; private set; } = 1f;

    /// <summary>
    /// 현재 대상 UI 투명도입니다.
    /// </summary>
    public float Alpha { get; private set; } = 1f;

    #endregion

    #region Public Methods

    /// <summary>
    /// 편집 핸들을 초기화합니다.
    /// </summary>
    public void Initialize(
        MobileControlLayoutEditor editor,
        RectTransform target,
        RectTransform overlayRect,
        Canvas canvas,
        string displayName)
    {
        _editor = editor;
        _target = target;
        _overlayRect = overlayRect;
        _canvas = canvas;
        DisplayName = displayName;
        _handleRect = transform as RectTransform;

        _layoutTarget = target.GetComponent<MobileControlLayoutTarget>();
        if (_layoutTarget == null)
        {
            _layoutTarget = target.gameObject.AddComponent<MobileControlLayoutTarget>();
        }

        _layoutTarget.EnsureInitialized();
        RefreshFromTarget();
    }

    /// <summary>
    /// 대상 UI의 현재 상태를 기준으로 핸들을 갱신합니다.
    /// </summary>
    public void RefreshFromTarget()
    {
        if (_target == null || _handleRect == null)
        {
            return;
        }

        CanvasGroup canvasGroup = _target.GetComponent<CanvasGroup>();
        Alpha = canvasGroup != null ? canvasGroup.alpha : 1f;
        Scale = _layoutTarget != null && _layoutTarget.DefaultLocalScale.x != 0f
            ? _target.localScale.x / _layoutTarget.DefaultLocalScale.x
            : 1f;

        Vector3[] corners = new Vector3[4];
        _target.GetWorldCorners(corners);
        Vector3 center = (corners[0] + corners[2]) * 0.5f;
        Camera camera = ResolveCanvasCamera();
        Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(camera, center);

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_overlayRect, screenPoint, camera, out Vector2 localPoint))
        {
            _handleRect.anchorMin = new Vector2(0.5f, 0.5f);
            _handleRect.anchorMax = new Vector2(0.5f, 0.5f);
            _handleRect.pivot = new Vector2(0.5f, 0.5f);
            _handleRect.anchoredPosition = localPoint;
            _handleRect.sizeDelta = new Vector2(
                Mathf.Max(_target.rect.width * Mathf.Abs(_target.lossyScale.x), 80f),
                Mathf.Max(_target.rect.height * Mathf.Abs(_target.lossyScale.y), 80f));
        }
    }

    /// <summary>
    /// 대상 UI의 크기 배율을 설정합니다.
    /// </summary>
    public void SetScale(float scale)
    {
        Scale = Mathf.Clamp(scale, 0.5f, 2f);
        ApplyTarget();
        RefreshFromTarget();
    }

    /// <summary>
    /// 대상 UI의 투명도를 설정합니다.
    /// </summary>
    public void SetAlpha(float alpha)
    {
        Alpha = Mathf.Clamp(alpha, 0.3f, 1f);
        ApplyTarget();
    }

    /// <summary>
    /// 포인터가 눌렸을 때 현재 핸들을 선택합니다.
    /// </summary>
    public void OnPointerDown(PointerEventData eventData)
    {
        _editor?.SelectHandle(this);
    }

    /// <summary>
    /// 드래그 입력으로 대상 UI 위치를 이동합니다.
    /// </summary>
    public void OnDrag(PointerEventData eventData)
    {
        if (_target == null)
        {
            return;
        }

        _editor?.SelectHandle(this);

        float scaleFactor = _canvas != null ? Mathf.Max(_canvas.scaleFactor, 0.01f) : 1f;
        Vector2 delta = eventData.delta / scaleFactor;
        _target.anchoredPosition += delta;
        _handleRect.anchoredPosition += delta;
    }

    #endregion

    #region Private Methods

    private void ApplyTarget()
    {
        if (_layoutTarget == null || _target == null)
        {
            return;
        }

        _layoutTarget.Apply(_target.anchoredPosition, Scale, Alpha);
    }

    private Camera ResolveCanvasCamera()
    {
        if (_canvas == null || _canvas.renderMode == RenderMode.ScreenSpaceOverlay)
        {
            return null;
        }

        return _canvas.worldCamera != null ? _canvas.worldCamera : Camera.main;
    }

    #endregion
}
