using System;
using DG.Tweening;
using TMPro;
using UnityEngine;

/// <summary>
/// 데미지 표시 UI입니다.
/// 월드 좌표를 스크린 좌표로 변환하여 표시합니다.
/// </summary>
[RequireComponent(typeof(CanvasGroup))]
public class DamageIndicator : MonoBehaviour
{
    #region Types

    private readonly struct IndicatorStyle
    {
        public readonly string Text;
        public readonly Color Color;
        public readonly float FontSize;
        public readonly float PopScale;
        public readonly float FloatHeight;
        public readonly float RotationStrength;

        public IndicatorStyle(
            string text,
            Color color,
            float fontSize,
            float popScale,
            float floatHeight,
            float rotationStrength)
        {
            Text = text;
            Color = color;
            FontSize = fontSize;
            PopScale = popScale;
            FloatHeight = floatHeight;
            RotationStrength = rotationStrength;
        }
    }

    #endregion

    #region Constants

    private const float POP_DURATION = 0.15f;
    private const float FLOAT_DURATION = 0.55f;
    private const float FADE_DURATION = 0.3f;
    private const float DEFAULT_POP_SCALE = 1.3f;
    private const float DEFAULT_FLOAT_HEIGHT = 0.8f;
    private const float DEFAULT_FONT_SIZE = 28f;

    #endregion

    #region Serialized Fields

    [SerializeField] private TextMeshProUGUI _damageText;
    [SerializeField] private CanvasGroup _canvasGroup;

    [Header("색상 설정")]
    [SerializeField] private Color _normalColor = Color.white;
    [SerializeField] private Color _hitColor = new(1f, 0.3f, 0.3f);
    [SerializeField] private Color _healColor = new(0.2f, 1f, 0.2f);
    [SerializeField] private Color _shieldHealColor = new(0.2f, 0.65f, 1f);
    [SerializeField] private Color _shieldDamageColor = new(0.15f, 0.75f, 1f);
    [SerializeField] private Color _shieldBreakColor = new(0.7f, 0.95f, 1f);
    [SerializeField] private Color _criticalColor = new(1f, 0.78f, 0.12f);
    [SerializeField] private Color _killColor = new(1f, 0.18f, 0.08f);

    #endregion

    #region Private Fields

    private RectTransform _rectTransform;
    private Vector3 _baseWorldPosition;
    private float _currentYOffset;
    private Action<DamageIndicator> _onComplete;
    private Camera _mainCamera;
    private Sequence _activeSequence;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        _rectTransform = GetComponent<RectTransform>();
        if (_canvasGroup == null)
        {
            _canvasGroup = GetComponent<CanvasGroup>();
        }
    }

    private void LateUpdate()
    {
        UpdateScreenPosition();
    }

    #endregion

    #region Public Methods

    /// <summary>
    /// 인디케이터 초기화 및 애니메이션을 시작합니다.
    /// </summary>
    /// <param name="worldPosition">피격 월드 좌표입니다.</param>
    /// <param name="damage">표시할 데미지 값입니다.</param>
    /// <param name="isHeal">회복 여부입니다.</param>
    /// <param name="isLocalHit">본인 피격 여부입니다.</param>
    /// <param name="onComplete">완료 시 콜백입니다.</param>
    public void Initialize(Vector3 worldPosition, float damage, bool isHeal, bool isLocalHit, Action<DamageIndicator> onComplete)
    {
        DamageIndicatorType indicatorType = isHeal ? DamageIndicatorType.Heal : DamageIndicatorType.Damage;
        Initialize(worldPosition, damage, indicatorType, isLocalHit, onComplete);
    }

    /// <summary>
    /// 인디케이터 초기화 및 애니메이션을 시작합니다.
    /// </summary>
    /// <param name="worldPosition">피격 월드 좌표입니다.</param>
    /// <param name="damage">표시할 값입니다.</param>
    /// <param name="indicatorType">표시 타입입니다.</param>
    /// <param name="isLocalHit">본인 피격 여부입니다.</param>
    /// <param name="onComplete">완료 시 콜백입니다.</param>
    public void Initialize(
        Vector3 worldPosition,
        float damage,
        DamageIndicatorType indicatorType,
        bool isLocalHit,
        Action<DamageIndicator> onComplete)
    {
        _onComplete = onComplete;
        _baseWorldPosition = worldPosition;
        _mainCamera = Camera.main;
        _currentYOffset = 0f;

        IndicatorStyle style = ResolveStyle(damage, indicatorType, isLocalHit);
        ApplyStyle(style);

        _rectTransform.localScale = Vector3.zero;
        _rectTransform.localRotation = Quaternion.identity;
        _canvasGroup.alpha = 1f;

        gameObject.SetActive(true);
        PlayAnimation(style);
    }

    /// <summary>
    /// 인디케이터를 풀 반환 상태로 초기화합니다.
    /// </summary>
    public void Reset()
    {
        _activeSequence?.Kill();
        _activeSequence = null;
        transform.DOKill();
        _rectTransform.DOKill();
        _canvasGroup.DOKill();

        gameObject.SetActive(false);
        _rectTransform.localScale = Vector3.zero;
        _rectTransform.localRotation = Quaternion.identity;
        _canvasGroup.alpha = 1f;
        _onComplete = null;
    }

    #endregion

    #region Screen Position

    private void UpdateScreenPosition()
    {
        if (_mainCamera == null)
        {
            _mainCamera = Camera.main;
            if (_mainCamera == null)
            {
                return;
            }
        }

        Vector3 worldPosition = _baseWorldPosition + Vector3.up * _currentYOffset;
        Vector3 screenPosition = _mainCamera.WorldToScreenPoint(worldPosition);

        if (screenPosition.z < 0)
        {
            _rectTransform.position = new Vector3(-1000, -1000, 0);
            return;
        }

        _rectTransform.position = new Vector3(screenPosition.x, screenPosition.y, 0);
    }

    #endregion

    #region Animation

    private void PlayAnimation(IndicatorStyle style)
    {
        _activeSequence?.Kill();

        _rectTransform.localScale = Vector3.zero;
        _rectTransform.localRotation = Quaternion.identity;
        _canvasGroup.alpha = 1f;

        float rotation = UnityEngine.Random.Range(-style.RotationStrength, style.RotationStrength);
        _activeSequence = DOTween.Sequence();
        _activeSequence.Append(_rectTransform.DOScale(style.PopScale, POP_DURATION).SetEase(Ease.OutBack));
        _activeSequence.Join(_rectTransform.DORotate(new Vector3(0f, 0f, rotation), POP_DURATION).SetEase(Ease.OutQuad));
        _activeSequence.Join(DOVirtual.Float(0f, 0.1f, POP_DURATION, value => _currentYOffset = value));

        _activeSequence.Append(_rectTransform.DOScale(1f, FLOAT_DURATION).SetEase(Ease.OutQuad));
        _activeSequence.Join(_rectTransform.DORotate(Vector3.zero, FLOAT_DURATION).SetEase(Ease.OutQuad));
        _activeSequence.Join(DOVirtual.Float(0.1f, 0.1f + style.FloatHeight, FLOAT_DURATION, value => _currentYOffset = value).SetEase(Ease.OutQuad));

        _activeSequence.Append(_canvasGroup.DOFade(0f, FADE_DURATION));
        _activeSequence.Join(DOVirtual.Float(0.1f + style.FloatHeight, 0.1f + style.FloatHeight + 0.3f, FADE_DURATION, value => _currentYOffset = value));
        _activeSequence.OnComplete(() =>
        {
            gameObject.SetActive(false);
            _onComplete?.Invoke(this);
        });
    }

    #endregion

    #region Style

    private IndicatorStyle ResolveStyle(float amount, DamageIndicatorType indicatorType, bool isLocalHit)
    {
        int roundedAmount = Mathf.RoundToInt(amount);
        string text = Mathf.Max(roundedAmount, 0).ToString();

        return indicatorType switch
        {
            DamageIndicatorType.Heal => new IndicatorStyle($"+{roundedAmount}", _healColor, DEFAULT_FONT_SIZE, DEFAULT_POP_SCALE, DEFAULT_FLOAT_HEIGHT, 0f),
            DamageIndicatorType.ShieldHeal => new IndicatorStyle($"+{roundedAmount}", _shieldHealColor, DEFAULT_FONT_SIZE, DEFAULT_POP_SCALE, DEFAULT_FLOAT_HEIGHT, 0f),
            DamageIndicatorType.ShieldDamage => new IndicatorStyle(text, _shieldDamageColor, DEFAULT_FONT_SIZE + 1f, 1.38f, 0.85f, 5f),
            DamageIndicatorType.ShieldBreak => new IndicatorStyle(text, _shieldBreakColor, DEFAULT_FONT_SIZE + 4f, 1.55f, 0.95f, 8f),
            DamageIndicatorType.Critical => new IndicatorStyle(text, _criticalColor, DEFAULT_FONT_SIZE + 7f, 1.7f, 1.05f, 10f),
            DamageIndicatorType.Kill => new IndicatorStyle(text, _killColor, DEFAULT_FONT_SIZE + 9f, 1.85f, 1.15f, 12f),
            _ => new IndicatorStyle(text, isLocalHit ? _hitColor : _normalColor, DEFAULT_FONT_SIZE, DEFAULT_POP_SCALE, DEFAULT_FLOAT_HEIGHT, 3f)
        };
    }

    private void ApplyStyle(IndicatorStyle style)
    {
        if (_damageText == null)
        {
            return;
        }

        _damageText.text = style.Text;
        _damageText.color = style.Color;
        _damageText.fontSize = style.FontSize;
    }

    #endregion
}
