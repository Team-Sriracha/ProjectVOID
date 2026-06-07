using DG.Tweening;
using FishNet.Object;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// 몹 오버헤드 UI 관리 (이름, HP 바)
/// PlayerOverheadUI와 동일하게 Screen Space Overlay 방식으로, 게임 메인 UI 뒤에서 표시합니다.
/// </summary>
public class MobOverheadUI : MonoBehaviour
{
    #region Constants

    private const float FEEDBACK_SHAKE_DURATION = 0.16f;
    private const float FEEDBACK_POP_DURATION = 0.08f;
    private const float FEEDBACK_SETTLE_DURATION = 0.14f;

    #endregion

    #region Serialized Fields

    [Header("HP")]
    [Tooltip("HP 바 Slider")]
    [SerializeField] private Slider _hpBar;
    [Tooltip("HP 텍스트 (현재 체력 표시)")]
    [SerializeField] private TextMeshProUGUI _hpText;

    [Header("이름")]
    [Tooltip("몹 이름 텍스트")]
    [SerializeField] private TextMeshProUGUI _nameText;

    [Header("Screen Space 설정")]
    [Tooltip("몹 머리 위 월드 오프셋 (Y축)")]
    [SerializeField] private float _headOffset = 2.5f;

    [Header("성능 최적화")]
    [Tooltip("UI 정보 업데이트 간격 (초)")]
    [SerializeField] private float _uiUpdateInterval = 0.033f;

    #endregion

    #region Private Fields

    private Transform _targetMob;
    private MobCombat _combat;
    private MobData _mobData;
    private NetworkObject _networkObject;
    private Camera _mainCamera;
    private RectTransform _rectTransform;
    private CanvasGroup _canvasGroup;
    private Collider _targetCollider;

    private float _lastUIUpdateTime;
    private bool _isInitialized;
    private Vector3 _smoothScreenPosition;
    private Vector3 _smoothVelocity;
    private Vector2 _feedbackScreenOffset;
    private Vector3 _baseScale = Vector3.one;
    private float _feedbackScale = 1f;
    private Sequence _feedbackSequence;
    private bool _hasCapturedBaseScale;
    private bool _hasInitializedSmoothPosition;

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

        // 타겟이 없거나 파괴되었으면 UI 제거
        if (_targetMob == null)
        {
            Destroy(gameObject);
            return;
        }

        float currentTime = Time.time;

        // 성능 최적화: 0.033초(~30fps) 간격으로만 업데이트
        if (currentTime - _lastUIUpdateTime >= _uiUpdateInterval)
        {
            UpdateHealthBar();
            UpdateVisibility();
            _lastUIUpdateTime = currentTime;
        }
    }

    private void LateUpdate()
    {
        if (!_isInitialized || _targetMob == null)
            return;

        EnsureRuntimeUIReferences();
        if (_mainCamera == null)
            return;

        // 죽은 몹은 위치 업데이트 안 함
        if (_combat != null && !_combat.IsAlive)
            return;

        UpdateScreenPosition();
    }

    #endregion

    #region Initialization

    /// <summary>
    /// 타겟 몹 설정 및 초기화
    /// MobSpawnManager가 스폰 시 호출.
    /// </summary>
    /// <param name="mobTransform">몹 Transform</param>
    public void SetTargetMob(Transform mobTransform)
    {
        EnsureRuntimeUIReferences();
        _targetMob = mobTransform;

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

    /// <summary>
    /// 컴포넌트 참조 초기화
    /// </summary>
    private void InitializeReferences()
    {
        if (_targetMob == null) return;

        _combat = _targetMob.GetComponent<MobCombat>();
        _networkObject = _targetMob.GetComponent<NetworkObject>();

        // FOV 가시성 체크용 콜라이더 캐싱
        _targetCollider = _targetMob.GetComponent<Collider>();

        if (_combat != null)
        {
            _mobData = _combat.GetMobData();

            // 이름 설정 (한 번만)
            if (_nameText != null && _mobData != null)
            {
                _nameText.text = _mobData.MobName;
            }
        }

        _isInitialized = _combat != null && _mobData != null;

        if (!_isInitialized)
        {
            Debug.LogWarning($"[MobOverheadUI] 초기화 실패: {_targetMob.name}, MobCombat={_combat != null}, MobData={_mobData != null}");
        }
        else
        {
            Debug.Log($"[MobOverheadUI] 초기화 성공: {_mobData.MobName}");
        }
    }

    #endregion

    #region UI Updates

    /// <summary>
    /// HP 바 업데이트
    /// MobCombat의 [Networked] HP를 직접 읽음.
    /// </summary>
    private void UpdateHealthBar()
    {
        if (_hpBar == null || _combat == null || _mobData == null)
            return;

        float hpRatio = _mobData.MaxHP > 0
            ? _combat.HP.Value / _mobData.MaxHP
            : 0f;

        _hpBar.value = hpRatio;
        if (_hpText != null)
        {
            _hpText.text = $"{Mathf.CeilToInt(_combat.HP.Value)}";
        }
    }

    /// <summary>
    /// 몹 월드 좌표를 스크린 좌표로 변환, UI 위치 업데이트
    /// PlayerOverheadUI와 동일한 방식.
    /// </summary>
    private void UpdateScreenPosition()
    {
        if (_mainCamera == null)
        {
            _mainCamera = Camera.main;
            if (_mainCamera == null) return;
        }

        // 먼저 캐릭터 위치만 스크린 좌표로 변환
        Vector3 characterScreenPos = _mainCamera.WorldToScreenPoint(_targetMob.position);

        // 카메라 뒤에 있으면 화면 밖으로 이동
        if (characterScreenPos.z < 0)
        {
            _rectTransform.position = new Vector3(-1000, -1000, 0);
            return;
        }

        // 화면 경계 밖이면 UI 숨김 (갑자기 나타나는 현상 방지)
        // 약간의 마진(-50 ~ Screen.width+50)을 두어 경계에서 부드럽게 처리
        const float margin = 50f;
        if (characterScreenPos.x < -margin || characterScreenPos.x > Screen.width + margin ||
            characterScreenPos.y < -margin || characterScreenPos.y > Screen.height + margin)
        {
            _rectTransform.position = new Vector3(-1000, -1000, 0);
            return;
        }

        // 화면 중앙(0.5) 기준 거리 계산
        float screenHeightRatio = characterScreenPos.y / Screen.height;
        float screenWidthRatio = characterScreenPos.x / Screen.width;

        // 화면 아래쪽이면 Y 오프셋 증가, 위쪽이면 감소
        float adjustedYOffset = _headOffset * (1f + (0.5f - screenHeightRatio) * 0.5f);
        
        // 화면 좌측이면 오른쪽 보정 (양의 X), 우측이면 왼쪽 보정 (음의 X)
        // 카메라의 오른쪽 방향을 기준으로 월드 오프셋 적용
        float xOffsetAmount = (0.5f - screenWidthRatio) * _headOffset * 0.5f;
        Vector3 cameraRight = _mainCamera.transform.right;

        Vector3 worldPosition = _targetMob.position + Vector3.up * adjustedYOffset + cameraRight * xOffsetAmount;
        Vector3 targetScreenPosition = _mainCamera.WorldToScreenPoint(worldPosition);

        _smoothScreenPosition = Vector3.SmoothDamp(
            _smoothScreenPosition,
            targetScreenPosition,
            ref _smoothVelocity,
            0.03f
        );

        ApplyFeedbackTransform();
    }

    /// <summary>
    /// 가시성 업데이트
    /// 죽은 몹은 UI를 숨깁니다.
    /// </summary>
    private void UpdateVisibility()
    {
        if (_canvasGroup == null || _combat == null) return;

        // 1. 생존 여부 체크
        bool isAlive = _combat.IsAlive;
        if (!isAlive)
        {
            _canvasGroup.alpha = 0f;
            return;
        }

        // 2. FOV 가시성 체크 (콜라이더의 일부라도 시야에 들어오면 표시)
        bool isVisibleInFOV = _targetCollider != null
            ? VisionVisibilityQuery.IsColliderVisible(_targetCollider)
            : VisionVisibilityQuery.IsPointVisible(_targetMob.position);

        // 3. 최종 가시성 적용
        // 시야에 들어오면 Alpha 1 (전체 표시), 아니면 0 (숨김)
        _canvasGroup.alpha = isVisibleInFOV ? 1f : 0f;
    }

    #endregion

    #region Hit Feedback

    private void OnHitFeedbackReceived(CombatHitFeedbackEvent feedbackEvent)
    {
        if (!_isInitialized || !IsFeedbackForThisTarget(feedbackEvent))
        {
            return;
        }

        if (_canvasGroup != null && _canvasGroup.alpha <= 0.01f)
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
        if (targetTransform == null || _targetMob == null)
        {
            return false;
        }

        return targetTransform == _targetMob ||
               targetTransform.IsChildOf(_targetMob) ||
               _targetMob.IsChildOf(targetTransform);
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

        float shakeStrength = Mathf.Lerp(4f, 13f, intensity);
        Vector2 firstOffset = direction * shakeStrength;
        Vector2 counterOffset = -direction * shakeStrength * 0.4f;
        float popScale = Mathf.Lerp(1.04f, 1.15f, intensity);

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

    #region Cleanup

    private void OnDestroy()
    {
        ResetFeedbackAnimation();
        _targetMob = null;
        _combat = null;
        _mobData = null;
        _networkObject = null;
    }

    #endregion
}
