using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HP 바와 보호막 바를 같은 영역에 겹쳐 표시하는 게이지입니다.
/// </summary>
[DisallowMultipleComponent]
public class SegmentedHealthBar : MonoBehaviour
{
    #region Serialized Fields

    [Header("참조")]
    [SerializeField] private RectTransform _barRoot;
    [SerializeField] private RectTransform _fillContainer;
    [SerializeField] private RectTransform _backgroundRect;
    [SerializeField] private RectTransform _damageTrailFill;
    [SerializeField] private RectTransform _hpFill;
    [SerializeField] private RectTransform _shieldFill;
    [SerializeField] private RectTransform _overlapFill;
    [SerializeField] private Image _damageTrailFillImage;
    [SerializeField] private Image _hpFillImage;
    [SerializeField] private Image _shieldFillImage;
    [SerializeField] private Image _overlapFillImage;

    [Header("색상")]
    [SerializeField] private Color _damageTrailColor = new(1f, 0.28f, 0.08f, 0.85f);
    [SerializeField] private Color _shieldColor = new(0.1f, 0.55f, 1f, 1f);
    [SerializeField] private Color _overlapColor = new(0.55f, 0.25f, 1f, 1f);

    [Header("피격 잔상")]
    [SerializeField] [Min(0f)] private float _damageTrailDelay = 0.08f;
    [SerializeField] [Min(0.01f)] private float _damageTrailDuration = 0.28f;

    #endregion

    #region Private Fields

    private Slider _sourceSlider;
    private Tween _damageTrailTween;
    private float _lastHpEnd = -1f;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        if (_barRoot == null)
        {
            _barRoot = GetComponent<RectTransform>();
        }
    }

    private void OnValidate()
    {
        ApplyColorSettings();
    }

    private void OnDestroy()
    {
        _damageTrailTween?.Kill();
        _damageTrailTween = null;
    }

    #endregion

    #region Public Methods

    /// <summary>
    /// 미리 배치된 Slider와 Shield_Fill 참조를 오버레이 게이지로 사용할 수 있도록 구성합니다.
    /// </summary>
    /// <param name="slider">기존 HP Slider입니다.</param>
    /// <returns>분할 게이지 컴포넌트입니다.</returns>
    public static SegmentedHealthBar AttachToSlider(Slider slider)
    {
        if (slider == null)
        {
            return null;
        }

        SegmentedHealthBar segmentedBar = slider.GetComponent<SegmentedHealthBar>();
        if (segmentedBar == null)
        {
            Debug.LogWarning($"[SegmentedHealthBar] {slider.name}에 SegmentedHealthBar 컴포넌트가 없습니다. 프리팹/씬에서 미리 바인딩해 주세요.");
            return null;
        }

        segmentedBar.ConfigureFromSlider(slider);
        return segmentedBar;
    }

    /// <summary>
    /// 현재 HP와 보호막 값을 바에 반영합니다.
    /// </summary>
    /// <param name="currentHP">현재 HP입니다.</param>
    /// <param name="maxHP">최대 HP입니다.</param>
    /// <param name="currentShield">현재 보호막입니다.</param>
    /// <param name="maxShield">최대 보호막입니다.</param>
    public void SetValues(float currentHP, float maxHP, float currentShield, float maxShield)
    {
        EnsureReady();

        if (_barRoot == null || _hpFill == null)
        {
            return;
        }

        float safeMaxHP = Mathf.Max(maxHP, 0f);
        float safeMaxShield = Mathf.Max(maxShield, 0f);
        float clampedHP = Mathf.Clamp(currentHP, 0f, safeMaxHP);
        float clampedShield = Mathf.Max(currentShield, 0f);

        if (safeMaxHP <= 0f)
        {
            SetFillRange(_hpFill, 0f, 0f);
            SetDamageTrailValue(0f, immediate: true);
            SetShieldVisible(false);
            SetOverlapVisible(false);
            return;
        }

        float hpEnd = clampedHP / safeMaxHP;
        float shieldEnd = clampedShield / safeMaxHP;
        float overlapEnd = Mathf.Min(hpEnd, shieldEnd);

        bool hasShield = (safeMaxShield > 0f || clampedShield > 0f) && clampedShield > 0f;
        SetShieldVisible(hasShield);
        if (hasShield && _shieldFill != null)
        {
            SetFillRange(_shieldFill, 0f, shieldEnd);
        }

        UpdateDamageTrail(hpEnd);
        SetFillRange(_hpFill, 0f, hpEnd);

        bool hasOverlap = hasShield && overlapEnd > 0f;
        SetOverlapVisible(hasOverlap);
        if (hasOverlap && _overlapFill != null)
        {
            SetFillRange(_overlapFill, 0f, overlapEnd);
        }
    }

    #endregion

    #region Setup

    private void ConfigureFromSlider(Slider slider)
    {
        _sourceSlider = slider;
        if (_barRoot == null)
        {
            _barRoot = slider.GetComponent<RectTransform>();
        }

        if (_hpFill == null && slider.fillRect != null)
        {
            _hpFill = slider.fillRect;
        }

        if (_hpFill != null)
        {
            if (_hpFillImage == null)
            {
                _hpFillImage = _hpFill.GetComponent<Image>();
            }

            _fillContainer = _hpFill.parent as RectTransform;
        }

        if (_fillContainer == null)
        {
            Debug.LogWarning($"[SegmentedHealthBar] {name}의 Fill Area 참조가 없습니다. 프리팹/씬에서 미리 바인딩해 주세요.");
            return;
        }

        if (_backgroundRect == null && _barRoot != null)
        {
            Transform existingBackground = _barRoot.Find("Background");
            _backgroundRect = existingBackground as RectTransform;
        }

        if (_shieldFill == null)
        {
            Transform existingShield = _fillContainer.Find("Shield_Fill");
            _shieldFill = existingShield as RectTransform;
        }

        if (_shieldFill == null)
        {
            Debug.LogWarning($"[SegmentedHealthBar] {name}의 Shield_Fill 참조가 없습니다. 프리팹/씬에서 미리 생성해 주세요.");
            return;
        }

        EnsureDamageTrailFill();

        if (_overlapFill == null)
        {
            Transform existingOverlap = _fillContainer.Find("Shield_Overlap_Fill");
            _overlapFill = existingOverlap as RectTransform;
        }

        if (_overlapFill == null)
        {
            Debug.LogWarning($"[SegmentedHealthBar] {name}의 Shield_Overlap_Fill 참조가 없습니다. 프리팹/씬에서 미리 생성해 주세요.");
        }

        if (_shieldFillImage == null)
        {
            _shieldFillImage = _shieldFill.GetComponent<Image>();
        }

        if (_overlapFillImage == null && _overlapFill != null)
        {
            _overlapFillImage = _overlapFill.GetComponent<Image>();
        }

        ApplyColorSettings();

        if (slider.handleRect != null)
        {
            slider.handleRect.gameObject.SetActive(false);
        }

        slider.enabled = false;
        SetShieldVisible(false);
        SetOverlapVisible(false);
    }

    private void EnsureReady()
    {
        if (_barRoot == null)
        {
            _barRoot = GetComponent<RectTransform>();
        }

        if (_sourceSlider == null)
        {
            _sourceSlider = GetComponent<Slider>();
            if (_sourceSlider != null && (_hpFill == null || _fillContainer == null || _shieldFill == null || _overlapFill == null))
            {
                ConfigureFromSlider(_sourceSlider);
            }
        }

        EnsureDamageTrailFill();
    }

    #endregion

    #region Layout

    private static void SetFillRange(RectTransform rectTransform, float start, float end)
    {
        if (rectTransform == null)
        {
            return;
        }

        float clampedStart = Mathf.Clamp01(Mathf.Min(start, end));
        float clampedEnd = Mathf.Clamp01(Mathf.Max(start, end));

        rectTransform.anchorMin = new Vector2(clampedStart, 0f);
        rectTransform.anchorMax = new Vector2(clampedEnd, 1f);
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;
        rectTransform.pivot = new Vector2(0f, 0.5f);
    }

    private void SetShieldVisible(bool visible)
    {
        if (_shieldFill != null && _shieldFill.gameObject.activeSelf != visible)
        {
            _shieldFill.gameObject.SetActive(visible);
        }
    }

    private void SetOverlapVisible(bool visible)
    {
        if (_overlapFill != null && _overlapFill.gameObject.activeSelf != visible)
        {
            _overlapFill.gameObject.SetActive(visible);
        }
    }

    private void SetDamageTrailVisible(bool visible)
    {
        if (_damageTrailFill != null && _damageTrailFill.gameObject.activeSelf != visible)
        {
            _damageTrailFill.gameObject.SetActive(visible);
        }
    }

    private void ApplyColorSettings()
    {
        if (_damageTrailFillImage != null)
        {
            _damageTrailFillImage.enabled = true;
            _damageTrailFillImage.color = _damageTrailColor;
            _damageTrailFillImage.raycastTarget = false;
        }

        if (_shieldFillImage != null)
        {
            _shieldFillImage.enabled = true;
            _shieldFillImage.color = _shieldColor;
            _shieldFillImage.raycastTarget = false;
        }

        if (_overlapFillImage != null)
        {
            _overlapFillImage.enabled = true;
            _overlapFillImage.color = _overlapColor;
            _overlapFillImage.raycastTarget = false;
        }
    }

    #endregion

    #region Damage Trail

    private void EnsureDamageTrailFill()
    {
        if (_fillContainer == null || _hpFill == null)
        {
            return;
        }

        bool createdTrail = false;
        if (_damageTrailFill == null)
        {
            Transform existingTrail = _fillContainer.Find("Damage_Trail_Fill");
            _damageTrailFill = existingTrail as RectTransform;
        }

        if (_damageTrailFill == null)
        {
            GameObject trailObject = new("Damage_Trail_Fill", typeof(RectTransform), typeof(Image));
            _damageTrailFill = trailObject.GetComponent<RectTransform>();
            _damageTrailFill.SetParent(_fillContainer, false);
            createdTrail = true;
        }

        if (_damageTrailFillImage == null)
        {
            _damageTrailFillImage = _damageTrailFill.GetComponent<Image>();
        }

        if (_damageTrailFillImage == null)
        {
            _damageTrailFillImage = _damageTrailFill.gameObject.AddComponent<Image>();
        }

        int hpSiblingIndex = _hpFill.GetSiblingIndex();
        _damageTrailFill.SetSiblingIndex(Mathf.Max(0, hpSiblingIndex));
        _hpFill.SetSiblingIndex(Mathf.Min(_fillContainer.childCount - 1, _damageTrailFill.GetSiblingIndex() + 1));

        ApplyColorSettings();
        if (createdTrail)
        {
            SetDamageTrailVisible(false);
        }
    }

    private void UpdateDamageTrail(float hpEnd)
    {
        EnsureDamageTrailFill();

        if (_damageTrailFill == null)
        {
            _lastHpEnd = hpEnd;
            return;
        }

        if (_lastHpEnd < 0f)
        {
            _lastHpEnd = hpEnd;
            SetDamageTrailValue(hpEnd, immediate: true);
            return;
        }

        if (hpEnd < _lastHpEnd - 0.001f)
        {
            float startValue = Mathf.Max(_lastHpEnd, GetDamageTrailEnd());
            SetDamageTrailVisible(true);
            SetFillRange(_damageTrailFill, 0f, startValue);

            _damageTrailTween?.Kill();
            _damageTrailTween = DOVirtual.Float(
                    startValue,
                    hpEnd,
                    _damageTrailDuration,
                    value => SetDamageTrailValue(value, immediate: false))
                .SetDelay(_damageTrailDelay)
                .SetEase(Ease.OutQuad)
                .SetUpdate(true)
                .OnComplete(() => SetDamageTrailVisible(false));
        }
        else
        {
            SetDamageTrailValue(hpEnd, immediate: true);
        }

        _lastHpEnd = hpEnd;
    }

    private void SetDamageTrailValue(float value, bool immediate)
    {
        if (_damageTrailFill == null)
        {
            return;
        }

        if (immediate)
        {
            _damageTrailTween?.Kill();
            _damageTrailTween = null;
        }

        float clampedValue = Mathf.Clamp01(value);
        SetFillRange(_damageTrailFill, 0f, clampedValue);
        SetDamageTrailVisible(clampedValue > 0.001f && !immediate);
    }

    private float GetDamageTrailEnd()
    {
        return _damageTrailFill != null ? Mathf.Clamp01(_damageTrailFill.anchorMax.x) : 0f;
    }

    #endregion

}
