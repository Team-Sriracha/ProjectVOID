using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 인스펙터에 할당된 UI 참조를 사용해 환경설정 팝업을 제어합니다.
/// </summary>
public sealed class SettingsPopupUI : MonoBehaviour
{
    #region Types

    private enum SettingsCategory
    {
        Graphics,
        Screen,
        UserInterface,
        Controls,
        Audio,
        Accessibility
    }

    private readonly struct ResolutionSize
    {
        public int Width { get; }
        public int Height { get; }

        public ResolutionSize(int width, int height)
        {
            Width = width;
            Height = height;
        }
    }

    #endregion

    #region Constants

    private static readonly Color ACTIVE_BUTTON_COLOR = new(1f, 1f, 1f, 1f);
    private static readonly Color INACTIVE_BUTTON_COLOR = new(0f, 0f, 0f, 0f);
    private static readonly Color ACTIVE_TEXT_COLOR = Color.black;
    private static readonly Color INACTIVE_TEXT_COLOR = Color.white;

    #endregion

    #region Serialized Fields

    [Header("카테고리 버튼")]
    [SerializeField] private Button _graphicsCategoryButton;
    [SerializeField] private Button _screenCategoryButton;
    [SerializeField] private Button _uiCategoryButton;
    [SerializeField] private Button _controlsCategoryButton;
    [SerializeField] private Button _audioCategoryButton;
    [SerializeField] private Button _accessibilityCategoryButton;

    [Header("섹션")]
    [SerializeField] private GameObject _graphicsSection;
    [SerializeField] private GameObject _screenSection;
    [SerializeField] private GameObject _uiSection;
    [SerializeField] private GameObject _controlsSection;
    [SerializeField] private GameObject _audioSection;
    [SerializeField] private GameObject _accessibilitySection;

    [Header("그래픽")]
    [SerializeField] private TMP_Dropdown _graphicsQualityDropdown;
    [SerializeField] private TMP_Dropdown _fpsLimitDropdown;

    [Header("화면")]
    [SerializeField] private TMP_Dropdown _screenModeDropdown;
    [SerializeField] private TMP_Dropdown _resolutionDropdown;
    [SerializeField] private Button[] _vSyncButtons = Array.Empty<Button>();

    [Header("UI")]
    [SerializeField] private GameObject _pcUiScaleRow;
    [SerializeField] private TMP_Dropdown _pcUiScaleDropdown;
    [SerializeField] private GameObject _mobileUiScaleRow;
    [SerializeField] private Slider _mobileUiScaleSlider;
    [SerializeField] private TMP_Text _mobileUiScaleValueText;
    [SerializeField] private GameObject _keyInfoRow;
    [SerializeField] private Button[] _keyInfoButtons = Array.Empty<Button>();

    [Header("조작")]
    [SerializeField] private GameObject _mouseSensitivityRow;
    [SerializeField] private Slider _mouseSensitivitySlider;
    [SerializeField] private TMP_Text _mouseSensitivityValueText;
    [SerializeField] private GameObject _touchSensitivityRow;
    [SerializeField] private Slider _touchSensitivitySlider;
    [SerializeField] private TMP_Text _touchSensitivityValueText;
    [SerializeField] private GameObject _mobileLayoutEditRow;
    [SerializeField] private Button _mobileLayoutEditButton;
    [SerializeField] private GameObject _mobileLayoutResetRow;
    [SerializeField] private Button _mobileLayoutResetButton;
    [SerializeField] private GameObject _vibrationRow;
    [SerializeField] private Button[] _vibrationButtons = Array.Empty<Button>();

    [Header("오디오")]
    [SerializeField] private Slider _masterVolumeSlider;
    [SerializeField] private TMP_Text _masterVolumeValueText;
    [SerializeField] private Slider _bgmVolumeSlider;
    [SerializeField] private TMP_Text _bgmVolumeValueText;
    [SerializeField] private Slider _sfxVolumeSlider;
    [SerializeField] private TMP_Text _sfxVolumeValueText;
    [SerializeField] private Slider _uiVolumeSlider;
    [SerializeField] private TMP_Text _uiVolumeValueText;

    [Header("접근성")]
    [SerializeField] private Button[] _screenShakeButtons = Array.Empty<Button>();

    [Header("하단 버튼")]
    [SerializeField] private Button _saveButton;
    [SerializeField] private Button _resetButton;
    [SerializeField] private Button _closeButton;
    [SerializeField] private Button _topCloseButton;

    #endregion

    #region Private Fields

    private readonly List<ResolutionSize> _resolutions = new();
    private GameSettingsData _draftSettings;
    private SettingsCategory _currentCategory;
    private int _selectedResolutionIndex;
    private bool _isBound;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        BindIfNeeded();
    }

    private void OnEnable()
    {
        Open();
    }

    private void OnDestroy()
    {
        UnbindButtons();
    }

    #endregion

    #region Public Methods

    /// <summary>
    /// 환경설정 팝업을 열고 저장된 값을 UI에 반영합니다.
    /// </summary>
    public void Open()
    {
        BindIfNeeded();
        _draftSettings = GameSettingsStore.Load();
        _currentCategory = SettingsCategory.Graphics;
        BuildResolutionList();
        RefreshAll();
    }

    #endregion

    #region Binding

    private void BindIfNeeded()
    {
        if (_isBound)
        {
            return;
        }

        BindCategoryButtons();
        BindOptionButtons();
        BindFooterButtons();
        _isBound = true;
    }

    private void BindCategoryButtons()
    {
        BindButton(_graphicsCategoryButton, () => SelectCategory(SettingsCategory.Graphics));
        BindButton(_screenCategoryButton, () => SelectCategory(SettingsCategory.Screen));
        BindButton(_uiCategoryButton, () => SelectCategory(SettingsCategory.UserInterface));
        BindButton(_controlsCategoryButton, () => SelectCategory(SettingsCategory.Controls));
        BindButton(_audioCategoryButton, () => SelectCategory(SettingsCategory.Audio));
        BindButton(_accessibilityCategoryButton, () => SelectCategory(SettingsCategory.Accessibility));
    }

    private void BindOptionButtons()
    {
        if (_graphicsQualityDropdown != null)
        {
            _graphicsQualityDropdown.onValueChanged.AddListener(index =>
            {
                _draftSettings.GraphicsQuality = (GameGraphicsQualityPreset)index;
                RefreshAll();
            });
        }
        if (_fpsLimitDropdown != null)
        {
            _fpsLimitDropdown.onValueChanged.AddListener(index =>
            {
                _draftSettings.FpsLimit = IndexToFps(index);
                RefreshAll();
            });
        }
        if (_screenModeDropdown != null)
        {
            _screenModeDropdown.onValueChanged.AddListener(index =>
            {
                _draftSettings.ScreenMode = (GameScreenModeOption)index;
                RefreshAll();
            });
        }
        BindSegment(_vSyncButtons, index => _draftSettings.VSyncEnabled = index == 1);
        if (_pcUiScaleDropdown != null)
        {
            _pcUiScaleDropdown.onValueChanged.AddListener(index =>
            {
                _draftSettings.PcUiScale = (GameUiScaleOption)index;
                RefreshAll();
            });
        }
        BindSegment(_keyInfoButtons, index => _draftSettings.ShowKeyInfo = index == 1);
        BindSegment(_vibrationButtons, index => _draftSettings.VibrationEnabled = index == 1);
        BindSegment(_screenShakeButtons, index => _draftSettings.ScreenShakeEnabled = index == 1);

        if (_resolutionDropdown != null)
        {
            _resolutionDropdown.onValueChanged.AddListener(index =>
            {
                if (index >= 0 && index < _resolutions.Count)
                {
                    _selectedResolutionIndex = index;
                    ResolutionSize resolution = _resolutions[index];
                    _draftSettings.ResolutionWidth = resolution.Width;
                    _draftSettings.ResolutionHeight = resolution.Height;
                    RefreshAll();
                }
            });
        }

        if (_mobileUiScaleSlider != null)
        {
            _mobileUiScaleSlider.minValue = GameSettingsData.MIN_MOBILE_UI_SCALE;
            _mobileUiScaleSlider.maxValue = GameSettingsData.MAX_MOBILE_UI_SCALE;
            _mobileUiScaleSlider.onValueChanged.AddListener(value =>
            {
                _draftSettings.MobileUiScale = value;
                RefreshAll();
            });
        }
        if (_mouseSensitivitySlider != null)
        {
            _mouseSensitivitySlider.minValue = GameSettingsData.MIN_SENSITIVITY;
            _mouseSensitivitySlider.maxValue = GameSettingsData.MAX_SENSITIVITY;
            _mouseSensitivitySlider.wholeNumbers = true;
            _mouseSensitivitySlider.onValueChanged.AddListener(value =>
            {
                _draftSettings.MouseSensitivity = Mathf.RoundToInt(value);
                RefreshAll();
            });
        }
        if (_touchSensitivitySlider != null)
        {
            _touchSensitivitySlider.minValue = GameSettingsData.MIN_SENSITIVITY;
            _touchSensitivitySlider.maxValue = GameSettingsData.MAX_SENSITIVITY;
            _touchSensitivitySlider.wholeNumbers = true;
            _touchSensitivitySlider.onValueChanged.AddListener(value =>
            {
                _draftSettings.TouchSensitivity = Mathf.RoundToInt(value);
                RefreshAll();
            });
        }
        if (_masterVolumeSlider != null)
        {
            _masterVolumeSlider.minValue = 0f;
            _masterVolumeSlider.maxValue = 1f;
            _masterVolumeSlider.onValueChanged.AddListener(value =>
            {
                _draftSettings.MasterVolume = value;
                RefreshAll();
            });
        }
        if (_bgmVolumeSlider != null)
        {
            _bgmVolumeSlider.minValue = 0f;
            _bgmVolumeSlider.maxValue = 1f;
            _bgmVolumeSlider.onValueChanged.AddListener(value =>
            {
                _draftSettings.BgmVolume = value;
                RefreshAll();
            });
        }
        if (_sfxVolumeSlider != null)
        {
            _sfxVolumeSlider.minValue = 0f;
            _sfxVolumeSlider.maxValue = 1f;
            _sfxVolumeSlider.onValueChanged.AddListener(value =>
            {
                _draftSettings.SfxVolume = value;
                RefreshAll();
            });
        }
        if (_uiVolumeSlider != null)
        {
            _uiVolumeSlider.minValue = 0f;
            _uiVolumeSlider.maxValue = 1f;
            _uiVolumeSlider.onValueChanged.AddListener(value =>
            {
                _draftSettings.UiVolume = value;
                RefreshAll();
            });
        }

        BindButton(_mobileLayoutEditButton, OpenMobileControlEditor);
        BindButton(_mobileLayoutResetButton, ResetMobileControls);
    }

    private void BindFooterButtons()
    {
        BindButton(_saveButton, SaveAndClose);
        BindButton(_resetButton, ResetToDefault);
        BindButton(_closeButton, CancelAndClose);
        BindButton(_topCloseButton, CancelAndClose);
    }

    private void BindSegment(IReadOnlyList<Button> buttons, Action<int> onSelected)
    {
        if (buttons == null)
        {
            return;
        }

        for (int i = 0; i < buttons.Count; i++)
        {
            int capturedIndex = i;
            BindButton(buttons[i], () =>
            {
                onSelected?.Invoke(capturedIndex);
                RefreshAll();
            });
        }
    }

    private void BindStepper(Button button, float delta, Func<float> getter, Action<float> setter)
    {
        BindButton(button, () =>
        {
            setter(getter() + delta);
            RefreshAll();
        });
    }

    private static void BindButton(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button == null || action == null)
        {
            return;
        }

        button.onClick.AddListener(action);
    }

    private void UnbindButtons()
    {
        // UnityAction 람다를 개별 보관하지 않으므로 팝업 생명주기 종료 시에만 전체 리스너를 정리합니다.
        // 프리팹 내부 버튼은 환경설정 팝업 전용이라 다른 런타임 리스너와 공유되지 않습니다.
        RemoveAllListeners(_graphicsCategoryButton, _screenCategoryButton, _uiCategoryButton, _controlsCategoryButton, _audioCategoryButton, _accessibilityCategoryButton);
        RemoveAllListeners(_mobileLayoutEditButton, _mobileLayoutResetButton, _saveButton, _resetButton, _closeButton, _topCloseButton);
        RemoveAllListeners(_vSyncButtons, _keyInfoButtons, _vibrationButtons, _screenShakeButtons);

        if (_graphicsQualityDropdown != null)
        {
            _graphicsQualityDropdown.onValueChanged.RemoveAllListeners();
        }
        if (_fpsLimitDropdown != null)
        {
            _fpsLimitDropdown.onValueChanged.RemoveAllListeners();
        }
        if (_screenModeDropdown != null)
        {
            _screenModeDropdown.onValueChanged.RemoveAllListeners();
        }
        if (_pcUiScaleDropdown != null)
        {
            _pcUiScaleDropdown.onValueChanged.RemoveAllListeners();
        }
        if (_resolutionDropdown != null)
        {
            _resolutionDropdown.onValueChanged.RemoveAllListeners();
        }
        if (_mobileUiScaleSlider != null)
        {
            _mobileUiScaleSlider.onValueChanged.RemoveAllListeners();
        }
        if (_mouseSensitivitySlider != null)
        {
            _mouseSensitivitySlider.onValueChanged.RemoveAllListeners();
        }
        if (_touchSensitivitySlider != null)
        {
            _touchSensitivitySlider.onValueChanged.RemoveAllListeners();
        }
        if (_masterVolumeSlider != null)
        {
            _masterVolumeSlider.onValueChanged.RemoveAllListeners();
        }
        if (_bgmVolumeSlider != null)
        {
            _bgmVolumeSlider.onValueChanged.RemoveAllListeners();
        }
        if (_sfxVolumeSlider != null)
        {
            _sfxVolumeSlider.onValueChanged.RemoveAllListeners();
        }
        if (_uiVolumeSlider != null)
        {
            _uiVolumeSlider.onValueChanged.RemoveAllListeners();
        }
    }

    private static void RemoveAllListeners(params Button[] buttons)
    {
        if (buttons == null)
        {
            return;
        }

        for (int i = 0; i < buttons.Length; i++)
        {
            buttons[i]?.onClick.RemoveAllListeners();
        }
    }

    private static void RemoveAllListeners(params Button[][] buttonGroups)
    {
        if (buttonGroups == null)
        {
            return;
        }

        for (int i = 0; i < buttonGroups.Length; i++)
        {
            RemoveAllListeners(buttonGroups[i]);
        }
    }

    #endregion

    #region Refresh

    private void RefreshAll()
    {
        if (_draftSettings == null)
        {
            return;
        }

        _draftSettings.ClampValues();
        RefreshSections();
        RefreshSegments();
        RefreshValueTexts();
        RefreshPlatformRows();
    }

    private void RefreshSections()
    {
        SetSectionActive(_graphicsSection, SettingsCategory.Graphics);
        SetSectionActive(_screenSection, SettingsCategory.Screen);
        SetSectionActive(_uiSection, SettingsCategory.UserInterface);
        SetSectionActive(_controlsSection, SettingsCategory.Controls);
        SetSectionActive(_audioSection, SettingsCategory.Audio);
        SetSectionActive(_accessibilitySection, SettingsCategory.Accessibility);

        RefreshCategoryButton(_graphicsCategoryButton, SettingsCategory.Graphics);
        RefreshCategoryButton(_screenCategoryButton, SettingsCategory.Screen);
        RefreshCategoryButton(_uiCategoryButton, SettingsCategory.UserInterface);
        RefreshCategoryButton(_controlsCategoryButton, SettingsCategory.Controls);
        RefreshCategoryButton(_audioCategoryButton, SettingsCategory.Audio);
        RefreshCategoryButton(_accessibilityCategoryButton, SettingsCategory.Accessibility);
    }

    private void RefreshSegments()
    {
        if (_graphicsQualityDropdown != null)
        {
            _graphicsQualityDropdown.SetValueWithoutNotify((int)_draftSettings.GraphicsQuality);
            _graphicsQualityDropdown.RefreshShownValue();
        }
        if (_fpsLimitDropdown != null)
        {
            _fpsLimitDropdown.SetValueWithoutNotify(FpsToIndex(_draftSettings.FpsLimit));
            _fpsLimitDropdown.RefreshShownValue();
        }
        if (_screenModeDropdown != null)
        {
            _screenModeDropdown.SetValueWithoutNotify((int)_draftSettings.ScreenMode);
            _screenModeDropdown.RefreshShownValue();
        }
        if (_resolutionDropdown != null)
        {
            _resolutionDropdown.SetValueWithoutNotify(_selectedResolutionIndex);
            _resolutionDropdown.RefreshShownValue();
        }
        if (_mobileUiScaleSlider != null)
        {
            _mobileUiScaleSlider.SetValueWithoutNotify(_draftSettings.MobileUiScale);
        }
        if (_mouseSensitivitySlider != null)
        {
            _mouseSensitivitySlider.SetValueWithoutNotify(_draftSettings.MouseSensitivity);
        }
        if (_touchSensitivitySlider != null)
        {
            _touchSensitivitySlider.SetValueWithoutNotify(_draftSettings.TouchSensitivity);
        }
        if (_masterVolumeSlider != null)
        {
            _masterVolumeSlider.SetValueWithoutNotify(_draftSettings.MasterVolume);
        }
        if (_bgmVolumeSlider != null)
        {
            _bgmVolumeSlider.SetValueWithoutNotify(_draftSettings.BgmVolume);
        }
        if (_sfxVolumeSlider != null)
        {
            _sfxVolumeSlider.SetValueWithoutNotify(_draftSettings.SfxVolume);
        }
        if (_uiVolumeSlider != null)
        {
            _uiVolumeSlider.SetValueWithoutNotify(_draftSettings.UiVolume);
        }
        RefreshSegment(_vSyncButtons, _draftSettings.VSyncEnabled ? 1 : 0);
        if (_pcUiScaleDropdown != null)
        {
            _pcUiScaleDropdown.SetValueWithoutNotify((int)_draftSettings.PcUiScale);
            _pcUiScaleDropdown.RefreshShownValue();
        }
        RefreshSegment(_keyInfoButtons, _draftSettings.ShowKeyInfo ? 1 : 0);
        RefreshSegment(_vibrationButtons, _draftSettings.VibrationEnabled ? 1 : 0);
        RefreshSegment(_screenShakeButtons, _draftSettings.ScreenShakeEnabled ? 1 : 0);
    }

    private void RefreshValueTexts()
    {
        SetText(_mobileUiScaleValueText, $"{Mathf.RoundToInt(_draftSettings.MobileUiScale * 100f)}%");
        SetText(_mouseSensitivityValueText, _draftSettings.MouseSensitivity.ToString());
        SetText(_touchSensitivityValueText, _draftSettings.TouchSensitivity.ToString());
        SetText(_masterVolumeValueText, $"{Mathf.RoundToInt(_draftSettings.MasterVolume * 100f)}%");
        SetText(_bgmVolumeValueText, $"{Mathf.RoundToInt(_draftSettings.BgmVolume * 100f)}%");
        SetText(_sfxVolumeValueText, $"{Mathf.RoundToInt(_draftSettings.SfxVolume * 100f)}%");
        SetText(_uiVolumeValueText, $"{Mathf.RoundToInt(_draftSettings.UiVolume * 100f)}%");
    }

    private void RefreshPlatformRows()
    {
        bool isMobileMode = IsMobileOptionsMode();
        SetButtonObjectActive(_screenCategoryButton, !isMobileMode);
        SetObjectActive(_pcUiScaleRow, !isMobileMode);
        SetObjectActive(_keyInfoRow, !isMobileMode);
        SetObjectActive(_mouseSensitivityRow, !isMobileMode);
        SetObjectActive(_mobileUiScaleRow, isMobileMode);
        SetObjectActive(_touchSensitivityRow, isMobileMode);
        SetObjectActive(_mobileLayoutEditRow, isMobileMode);
        SetObjectActive(_mobileLayoutResetRow, isMobileMode);
        SetObjectActive(_vibrationRow, isMobileMode);

        if (isMobileMode && _currentCategory == SettingsCategory.Screen)
        {
            SelectCategory(SettingsCategory.Graphics);
        }
    }

    private void SetSectionActive(GameObject section, SettingsCategory category)
    {
        SetObjectActive(section, _currentCategory == category);
    }

    private void RefreshCategoryButton(Button button, SettingsCategory category)
    {
        SetButtonVisual(button, _currentCategory == category);
    }

    private void RefreshSegment(IReadOnlyList<Button> buttons, int selectedIndex)
    {
        if (buttons == null)
        {
            return;
        }

        for (int i = 0; i < buttons.Count; i++)
        {
            SetButtonVisual(buttons[i], i == selectedIndex);
        }
    }

    private static void SetButtonVisual(Button button, bool isActive)
    {
        if (button == null)
        {
            return;
        }

        Image image = button.GetComponent<Image>();
        if (image != null)
        {
            image.color = isActive ? ACTIVE_BUTTON_COLOR : INACTIVE_BUTTON_COLOR;
        }

        TMP_Text text = button.GetComponentInChildren<TMP_Text>(true);
        if (text != null)
        {
            text.color = isActive ? ACTIVE_TEXT_COLOR : INACTIVE_TEXT_COLOR;
        }
    }

    private static void SetText(TMP_Text text, string value)
    {
        if (text != null)
        {
            text.text = value;
        }
    }

    private static void SetButtonObjectActive(Button button, bool isActive)
    {
        if (button != null)
        {
            SetObjectActive(button.gameObject, isActive);
        }
    }

    private static void SetObjectActive(GameObject target, bool isActive)
    {
        if (target != null && target.activeSelf != isActive)
        {
            target.SetActive(isActive);
        }
    }

    #endregion

    #region Actions

    private void SelectCategory(SettingsCategory category)
    {
        _currentCategory = category;
        RefreshAll();
    }

    private void SaveAndClose()
    {
        _draftSettings.ClampValues();
        GameSettingsStore.Save(_draftSettings);
        GameSettingsApplier.ApplyAll(_draftSettings, true);
        gameObject.SetActive(false);
    }

    private void CancelAndClose()
    {
        gameObject.SetActive(false);
    }

    private void ResetToDefault()
    {
        _draftSettings = GameSettingsStore.ResetToDefault();
        GameSettingsApplier.ApplyAll(_draftSettings, true);
        BuildResolutionList();
        RefreshAll();
    }



    private void ResetMobileControls()
    {
        InvokeStaticMethodIfAvailable("MobileControlLayoutApplier", "ResetLayout");
    }

    private void OpenMobileControlEditor()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        Type editorType = FindTypeInLoadedAssemblies("MobileControlLayoutEditor");
        System.Reflection.MethodInfo method = editorType?.GetMethod(
            "Open",
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);

        if (method == null)
        {
            Debug.LogWarning("[SettingsPopupUI] MobileControlLayoutEditor.Open을 찾지 못했습니다.");
            return;
        }

        gameObject.SetActive(false);
        method.Invoke(null, new object[]
        {
            canvas,
            new Action(() =>
            {
                gameObject.SetActive(true);
                _draftSettings = GameSettingsStore.Load();
                RefreshAll();
            })
        });
    }

    #endregion

    #region Helpers

    private void BuildResolutionList()
    {
        _resolutions.Clear();
        Resolution[] resolutions = Screen.resolutions;

        for (int i = 0; i < resolutions.Length; i++)
        {
            ResolutionSize resolution = new(resolutions[i].width, resolutions[i].height);
            bool exists = _resolutions.Exists(existing => existing.Width == resolution.Width && existing.Height == resolution.Height);
            if (!exists)
            {
                _resolutions.Add(resolution);
            }
        }

        if (_resolutions.Count == 0)
        {
            _resolutions.Add(new ResolutionSize(Screen.currentResolution.width, Screen.currentResolution.height));
        }

        _selectedResolutionIndex = Mathf.Max(0, _resolutions.FindIndex(
            resolution => resolution.Width == _draftSettings.ResolutionWidth &&
                          resolution.Height == _draftSettings.ResolutionHeight));

        if (_resolutionDropdown != null)
        {
            _resolutionDropdown.ClearOptions();
            List<string> options = new List<string>();
            for (int i = 0; i < _resolutions.Count; i++)
            {
                options.Add($"{_resolutions[i].Width} x {_resolutions[i].Height}");
            }
            _resolutionDropdown.AddOptions(options);
        }
    }

    private static int FpsToIndex(int fps)
    {
        return fps switch
        {
            GameSettingsStore.FPS_30 => 0,
            GameSettingsStore.FPS_60 => 1,
            _ => 2
        };
    }

    private static int IndexToFps(int index)
    {
        return index switch
        {
            0 => GameSettingsStore.FPS_30,
            1 => GameSettingsStore.FPS_60,
            _ => GameSettingsStore.FPS_120
        };
    }

    private static bool IsMobileOptionsMode()
    {
#if UNITY_ANDROID || UNITY_IOS
        return true;
#else
        return Application.isMobilePlatform || MobileUIManager.IsForceMobile;
#endif
    }

    private static void InvokeStaticMethodIfAvailable(string typeName, string methodName)
    {
        Type type = FindTypeInLoadedAssemblies(typeName);
        System.Reflection.MethodInfo method = type?.GetMethod(
            methodName,
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        method?.Invoke(null, null);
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

    #endregion
}
