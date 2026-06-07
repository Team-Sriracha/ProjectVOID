using DG.Tweening;
using FishNet.Object;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 플레이어 오버헤드 UI 관리 (HP/탄약 등)
/// Screen Space Overlay 방식, 게임 메인 UI 뒤에서 표시
/// </summary>
public class PlayerOverheadUI : MonoBehaviour
{
    #region Constants

    private const float FEEDBACK_SHAKE_DURATION = 0.18f;
    private const float FEEDBACK_POP_DURATION = 0.09f;
    private const float FEEDBACK_SETTLE_DURATION = 0.16f;

    #endregion

    #region Serialized Fields

    [Header("HP")]
    [SerializeField] private Slider _hpBar;
    [SerializeField] private SegmentedHealthBar _segmentedHealthBar;
    [SerializeField] private TextMeshProUGUI _hpText;

    [Header("Level")]
    [SerializeField] private TextMeshProUGUI _levelText;

    [Header("Player ID")]
    [SerializeField] private TextMeshProUGUI _playerIDText;

    [Header("Ammo")]
    [SerializeField] private TextMeshProUGUI _ammoText;
    [SerializeField] private GameObject _ammoPanel;

    [Header("Reload")]
    [SerializeField] private Slider _reloadBar;
    [SerializeField] private GameObject _reloadPanel;

    [Header("Screen Space 설정")]
    [SerializeField] private Transform _targetPlayer;
    [SerializeField] private float _headOffset = 4f;

    [Header("성능 최적화")]
    [SerializeField] private float _uiUpdateInterval = 0.033f;

    #endregion

    #region Private Fields

    private PlayerCombat _combat;
    private PlayerController _controller;
    private NetworkedWeapon _weapon;
    private NetworkObject _networkObject;
    private VisionTarget[] _visionTargets;
    private bool _isInitialized;
    private float _lastUIUpdateTime;
    private Camera _mainCamera;
    private RectTransform _rectTransform;
    private Vector3 _smoothScreenPosition;
    private Vector3 _smoothVelocity;
    private CanvasGroup _canvasGroup;
    private Collider _targetCollider;
    private Vector2 _feedbackScreenOffset;
    private Vector3 _baseScale = Vector3.one;
    private float _feedbackScale = 1f;
    private Sequence _feedbackSequence;
    private Vector2 _hpTextBaseAnchoredPosition;
    private bool _hasCapturedBaseScale;
    private bool _hasInitializedSmoothPosition;
    private bool _hasCapturedHPTextBasePosition;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        EnsureRuntimeUIReferences();
    }

    private void OnEnable()
    {
        CombatFeedbackBus.HitFeedbackReceived += OnHitFeedbackReceived;
    }

    private void OnDisable()
    {
        CombatFeedbackBus.HitFeedbackReceived -= OnHitFeedbackReceived;
        ResetFeedbackAnimation();
    }

    private void Start()
    {
        EnsureRuntimeUIReferences();
    }

    private void Update()
    {
        if (!_isInitialized) return;

        float currentTime = Time.time;

        if (currentTime - _lastUIUpdateTime >= _uiUpdateInterval)
        {
            UpdateAllUI();
            _lastUIUpdateTime = currentTime;
        }
    }

    private void LateUpdate()
    {
        if (!_isInitialized || _targetPlayer == null)
            return;

        EnsureRuntimeUIReferences();
        if (_mainCamera == null)
            return;

        UpdateScreenPosition();
    }

    #endregion

    #region Initialization

    public void SetTargetPlayer(Transform playerTransform)
    {
        EnsureRuntimeUIReferences();
        _targetPlayer = playerTransform;
        InitializeReferences();
    }

    private void EnsureRuntimeUIReferences()
    {
        if (_mainCamera == null)
        {
            _mainCamera = Camera.main;
        }

        if (_rectTransform == null)
        {
            _rectTransform = GetComponent<RectTransform>();
        }

        if (_rectTransform != null)
        {
            if (!_hasCapturedBaseScale)
            {
                _baseScale = _rectTransform.localScale;
                _hasCapturedBaseScale = true;
            }

            if (!_hasInitializedSmoothPosition)
            {
                _smoothScreenPosition = _rectTransform.position;
                _hasInitializedSmoothPosition = true;
            }
        }

        if (_canvasGroup == null)
        {
            _canvasGroup = GetComponent<CanvasGroup>();
            if (_canvasGroup == null)
            {
                _canvasGroup = gameObject.AddComponent<CanvasGroup>();
            }
        }

        // 오버헤드 UI가 마우스 입력을 가로채지 않도록 유지합니다.
        _canvasGroup.blocksRaycasts = false;
        _canvasGroup.interactable = false;
    }

    private void InitializeReferences()
    {
        if (_targetPlayer == null) return;

        _combat = _targetPlayer.GetComponent<PlayerCombat>();
        _controller = _targetPlayer.GetComponent<PlayerController>();
        _weapon = _targetPlayer.GetComponent<NetworkedWeapon>();

        _networkObject = _targetPlayer.GetComponent<NetworkObject>();
        _visionTargets = _targetPlayer.GetComponentsInChildren<VisionTarget>(true);

        _targetCollider = _targetPlayer.GetComponent<Collider>();

        _isInitialized = _combat != null && _controller != null;

        if (_isInitialized)
        {
            UpdatePlayerID();
            HideReload();
        }
    }

    #endregion

    #region Screen Position Update

    private void UpdateScreenPosition()
    {
        Vector3 characterScreenPos = _mainCamera.WorldToScreenPoint(_targetPlayer.position);

        if (characterScreenPos.z < 0)
        {
            _rectTransform.position = new Vector3(-1000, -1000, 0);
            return;
        }

        const float margin = 50f;
        if (characterScreenPos.x < -margin || characterScreenPos.x > Screen.width + margin ||
            characterScreenPos.y < -margin || characterScreenPos.y > Screen.height + margin)
        {
            _rectTransform.position = new Vector3(-1000, -1000, 0);
            return;
        }

        float screenHeightRatio = characterScreenPos.y / Screen.height;
        float screenWidthRatio = characterScreenPos.x / Screen.width;

        float adjustedYOffset = _headOffset * (1f + (0.5f - screenHeightRatio) * 0.5f);
        
        float xOffsetAmount = (0.5f - screenWidthRatio) * _headOffset * 0.5f;
        Vector3 cameraRight = _mainCamera.transform.right;

        Vector3 worldPosition = _targetPlayer.position + Vector3.up * adjustedYOffset + cameraRight * xOffsetAmount;
        Vector3 targetScreenPosition = _mainCamera.WorldToScreenPoint(worldPosition);

        _smoothScreenPosition = Vector3.SmoothDamp(
            _smoothScreenPosition,
            targetScreenPosition,
            ref _smoothVelocity,
            0.03f
        );
        ApplyFeedbackTransform();
    }

    #endregion

    #region Hit Feedback

    private void OnHitFeedbackReceived(CombatHitFeedbackEvent feedbackEvent)
    {
        if (!_isInitialized || !IsFeedbackForThisTarget(feedbackEvent))
        {
            return;
        }

        if (_canvasGroup != null && _canvasGroup.alpha <= 0.01f && !feedbackEvent.IsLocalTarget)
        {
            return;
        }

        PlayHitFeedback(feedbackEvent);
    }

    private bool IsFeedbackForThisTarget(CombatHitFeedbackEvent feedbackEvent)
    {
        if (_networkObject != null &&
            _networkObject.ObjectId != NetworkObject.UNSET_OBJECTID_VALUE &&
            feedbackEvent.TargetObjectId == _networkObject.ObjectId)
        {
            return true;
        }

        Transform targetTransform = feedbackEvent.TargetTransform;
        if (targetTransform == null || _targetPlayer == null)
        {
            return false;
        }

        return targetTransform == _targetPlayer ||
               targetTransform.IsChildOf(_targetPlayer) ||
               _targetPlayer.IsChildOf(targetTransform);
    }

    private void PlayHitFeedback(CombatHitFeedbackEvent feedbackEvent)
    {
        EnsureRuntimeUIReferences();
        if (_rectTransform == null)
        {
            return;
        }

        _feedbackSequence?.Kill();

        float intensity = ResolveFeedbackIntensity(feedbackEvent);
        Vector2 direction = Random.insideUnitCircle.normalized;
        if (direction.sqrMagnitude < 0.01f)
        {
            direction = Vector2.up;
        }

        float shakeStrength = Mathf.Lerp(5f, 16f, intensity);
        Vector2 firstOffset = direction * shakeStrength;
        Vector2 counterOffset = -direction * shakeStrength * 0.42f;
        float popScale = Mathf.Lerp(1.05f, 1.18f, intensity);

        _feedbackScreenOffset = Vector2.zero;
        _feedbackScale = 1f;
        _feedbackSequence = DOTween.Sequence().SetUpdate(true);
        _feedbackSequence.Append(DOTween.To(() => _feedbackScreenOffset, SetFeedbackOffset, firstOffset, FEEDBACK_SHAKE_DURATION * 0.3f).SetEase(Ease.OutQuad));
        _feedbackSequence.Append(DOTween.To(() => _feedbackScreenOffset, SetFeedbackOffset, counterOffset, FEEDBACK_SHAKE_DURATION * 0.3f).SetEase(Ease.OutQuad));
        _feedbackSequence.Append(DOTween.To(() => _feedbackScreenOffset, SetFeedbackOffset, Vector2.zero, FEEDBACK_SHAKE_DURATION * 0.4f).SetEase(Ease.OutElastic));
        _feedbackSequence.Insert(0f, DOVirtual.Float(1f, popScale, FEEDBACK_POP_DURATION, SetFeedbackScale).SetEase(Ease.OutBack));
        _feedbackSequence.Insert(FEEDBACK_POP_DURATION, DOVirtual.Float(popScale, 1f, FEEDBACK_SETTLE_DURATION, SetFeedbackScale).SetEase(Ease.OutQuad));
        _feedbackSequence.OnComplete(() =>
        {
            _feedbackScreenOffset = Vector2.zero;
            _feedbackScale = 1f;
            ApplyFeedbackTransform();
        });
    }

    private static float ResolveFeedbackIntensity(CombatHitFeedbackEvent feedbackEvent)
    {
        float intensity = feedbackEvent.NormalizedIntensity;
        if (feedbackEvent.IsCritical)
        {
            intensity = Mathf.Max(intensity, 0.75f);
        }

        if (feedbackEvent.IsShieldBreak)
        {
            intensity = Mathf.Max(intensity, 0.85f);
        }

        if (feedbackEvent.IsKill)
        {
            intensity = 1f;
        }

        return Mathf.Clamp01(intensity);
    }

    private void SetFeedbackOffset(Vector2 offset)
    {
        _feedbackScreenOffset = offset;
        ApplyFeedbackTransform();
    }

    private void SetFeedbackScale(float scale)
    {
        _feedbackScale = scale;
        ApplyFeedbackTransform();
    }

    private void ApplyFeedbackTransform()
    {
        EnsureRuntimeUIReferences();
        if (_rectTransform == null)
        {
            return;
        }

        _rectTransform.position = _smoothScreenPosition + (Vector3)_feedbackScreenOffset;
        _rectTransform.localScale = _baseScale * _feedbackScale;
    }

    private void ResetFeedbackAnimation()
    {
        _feedbackSequence?.Kill();
        _feedbackSequence = null;
        _feedbackScreenOffset = Vector2.zero;
        _feedbackScale = 1f;

        if (_rectTransform != null)
        {
            _rectTransform.localScale = _baseScale;
        }
    }

    #endregion

    #region Update All UI

    private void UpdateAllUI()
    {
        UpdateHealthBar();
        UpdateLevel();
        UpdatePlayerID();
        UpdateAmmoAndReload();
        UpdateVisibility();
    }

    private void UpdateVisibility()
    {
        if (_canvasGroup == null || _targetPlayer == null) return;

        if (IsLocalPlayerTarget())
        {
            _canvasGroup.alpha = 1f;
            return;
        }

        if (_combat != null && !_combat.IsAlive)
        {
            _canvasGroup.alpha = 0f;
            return;
        }

        if (IsExternalRenderSuppressedForThisClient())
        {
            _canvasGroup.alpha = 0f;
            return;
        }

        bool isVisibleInFOV = _targetCollider != null
            ? VisionVisibilityQuery.IsColliderVisible(_targetCollider)
            : VisionVisibilityQuery.IsPointVisible(_targetPlayer.position);

        _canvasGroup.alpha = isVisibleInFOV ? 1f : 0f;
    }

    private bool IsExternalRenderSuppressedForThisClient()
    {
        if (_visionTargets == null || _visionTargets.Length == 0)
        {
            _visionTargets = _targetPlayer != null
                ? _targetPlayer.GetComponentsInChildren<VisionTarget>(true)
                : null;
        }

        if (_visionTargets == null)
        {
            return false;
        }

        for (int i = 0; i < _visionTargets.Length; i++)
        {
            VisionTarget visionTarget = _visionTargets[i];
            if (visionTarget != null && visionTarget.IsExternalRenderSuppressed)
            {
                return true;
            }
        }

        return false;
    }

    #endregion

    #region HP Bar

    private void UpdateHealthBar()
    {
        if (_combat == null) return;

        if (_segmentedHealthBar == null && _hpBar != null)
        {
            _segmentedHealthBar = SegmentedHealthBar.AttachToSlider(_hpBar);
        }

        if (_segmentedHealthBar != null)
        {
            _segmentedHealthBar.SetValues(
                _combat.HP.Value,
                _combat.MaxHP,
                _combat.Shield.Value,
                _combat.MaxShield);
        }
        else if (_hpBar != null)
        {
            float maxHP = _combat.MaxHP;
            _hpBar.value = maxHP > 0f ? Mathf.Clamp01(_combat.HP.Value / maxHP) : 0f;
        }

        if (_hpText != null)
        {
            _hpText.text = $"{Mathf.CeilToInt(_combat.CurrentEffectiveHP)}";
            AlignHPTextToBaseHealthBar();
        }
    }

    private void AlignHPTextToBaseHealthBar()
    {
        if (_hpText == null || _hpBar == null || _combat == null)
        {
            return;
        }

        RectTransform hpTextRect = _hpText.rectTransform;
        RectTransform hpBarRect = _hpBar.GetComponent<RectTransform>();
        if (hpTextRect == null || hpBarRect == null)
        {
            return;
        }

        if (!_hasCapturedHPTextBasePosition)
        {
            _hpTextBaseAnchoredPosition = hpTextRect.anchoredPosition;
            _hasCapturedHPTextBasePosition = true;
        }

        hpTextRect.anchoredPosition = _hpTextBaseAnchoredPosition;
    }

    #endregion

    #region Level

    private void UpdateLevel()
    {
        if (_levelText == null || _combat == null) return;

        _levelText.text = $"{_combat.Level.Value}";
    }

    #endregion

    #region Player ID

    private void UpdatePlayerID()
    {
        if (_playerIDText == null || _controller == null) return;

        _playerIDText.text = _controller.PlayerID;
    }

    #endregion

    #region Ammo & Reload

    private void UpdateAmmoAndReload()
    {
        if (!IsLocalPlayerTarget())
        {
            HideAmmo();
            HideReload();
            return;
        }

        if (_weapon == null) return;

        if (_weapon.CurrentWeaponData is GunData gunData)
        {
            if (_weapon.IsReloading.Value)
            {
                HideAmmo();
                UpdateReloadProgress(gunData);
            }
            else
            {
                UpdateAmmo(_weapon.CurrentAmmo.Value, _weapon.TotalAmmo.Value);
                HideReload();
            }
        }
        else if (_weapon.CurrentWeaponData is MeleeWeaponData)
        {
            HideAmmo();
            UpdateMeleeAttackCooldown();
        }
    }

    private void UpdateAmmo(int currentAmmo, int maxAmmo)
    {
        if (_ammoText == null) return;

        _ammoText.text = $"{currentAmmo} / {maxAmmo}";
        ShowAmmo(true);
    }

    private void UpdateReloadProgress(GunData gunData)
    {
        if (_reloadBar == null || _weapon == null) return;

        float totalTime = gunData.ReloadTime;
        float remainingTime = _weapon.ReloadRemainingTime;
        float progress = 1f - (remainingTime / totalTime);

        _reloadBar.value = Mathf.Clamp01(progress);
        ShowReload(true);
    }

    private void UpdateMeleeAttackCooldown()
    {
        if (_reloadBar == null || _weapon == null) return;

        float totalTime = Mathf.Max(_weapon.AttackCooldownDuration, 0.01f);
        float remainingTime = _weapon.AttackCooldownRemainingTime;

        if (remainingTime > 0f)
        {
            float progress = 1f - (remainingTime / totalTime);
            _reloadBar.value = Mathf.Clamp01(progress);
        }
        else
        {
            _reloadBar.value = 1f;
        }

        ShowReload(true);
    }

    private void ShowAmmo(bool show)
    {
        if (_ammoPanel != null)
            _ammoPanel.SetActive(show);
    }

    private void HideAmmo()
    {
        ShowAmmo(false);
    }

    private void ShowReload(bool show)
    {
        if (_reloadPanel != null)
            _reloadPanel.SetActive(show);
    }

    private void HideReload()
    {
        ShowReload(false);
    }

    private bool IsLocalPlayerTarget()
    {
        FOVController localFov = FOVController.LocalInstance;
        if (localFov == null || _targetPlayer == null)
        {
            return false;
        }

        Transform localTransform = localFov.transform;
        return _targetPlayer == localTransform ||
               _targetPlayer.IsChildOf(localTransform) ||
               localTransform.IsChildOf(_targetPlayer);
    }

    #endregion
}
