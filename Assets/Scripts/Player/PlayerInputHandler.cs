using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

/// <summary>
/// 플레이어 입력을 수집합니다.
/// CSP(Client-Side Prediction) 환경에서 PlayerController가 개별 getter 메서드를 통해 입력을 조회합니다.
/// </summary>
public class PlayerInputHandler : MonoBehaviour
{
    #region Serialized Fields

    [SerializeField] private InputActionAsset _inputActions;

    [Header("마우스 조준 보정")]
    [SerializeField] private float _mouseAimFollowSpeed = 10f;
    [SerializeField] private float _mouseAimStartDistance = 1.5f;
    [SerializeField] private float _groundProjectionProbeHeight = 20f;

    #endregion

    #region Private Fields

    private InputActionMap _playerActionMap;
    private InputActionAsset _runtimeInputActions;
    private InputAction _moveAction;
    private InputAction _dashAction;
    private InputAction _lookAction;
    private InputAction _aimAction;
    private InputAction _attackAction;
    private InputAction _reloadAction;
    private InputAction _dropWeaponAction;
    private InputAction _useItem1Action;
    private InputAction _useItem2Action;
    private InputAction _useItem3Action;

    private bool _wasStickFirePressed;
    private Vector2 _currentStickInput;
    private Vector3 _lastMobileAimDirection;
    private const float STICK_AIM_THRESHOLD = 0.1f;
    private const float STICK_FIRE_THRESHOLD = 0.9f;

    private bool _externalReloadTriggered;
    private bool _externalUseItem1Triggered;
    private bool _externalUseItem2Triggered;
    private bool _externalUseItem3Triggered;
    private bool _pcAimLatched;
    private Vector3 _lastAimWorldPoint;
    private bool _hasAimWorldPoint;
    private Vector3 _rawMouseAimWorldPoint;
    private bool _hasRawMouseAimPoint;
    private Vector3 _cachedMouseAimDirection;
    private Vector3 _cachedMouseAimWorldPoint;
    private bool _hasCachedMouseAimPoint;
    private bool _wasRawMouseAimHeld;

    private Camera _mainCamera;
    private LayerMask _groundLayer;

    private readonly List<UnityEngine.EventSystems.RaycastResult> _raycastResults 
        = new List<UnityEngine.EventSystems.RaycastResult>(16);

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        if (_inputActions == null) return;

        // InputActionAsset은 ScriptableObject 에셋 공유 인스턴스이므로,
        // 플레이어별 런타임 복제본을 사용하여 OnDisable 시 전체 입력이 꺼지는 문제를 방지합니다.
        _runtimeInputActions = Instantiate(_inputActions);
        _playerActionMap = _runtimeInputActions.FindActionMap("Player");
        if (_playerActionMap != null)
        {
            _moveAction = _playerActionMap.FindAction("Move");
            _dashAction = _playerActionMap.FindAction("Dash");
            _lookAction = _playerActionMap.FindAction("Look");
            _aimAction = _playerActionMap.FindAction("Aim");
            _attackAction = _playerActionMap.FindAction("Attack");
            _reloadAction = _playerActionMap.FindAction("Reload");
            _dropWeaponAction = _playerActionMap.FindAction("Drop");
            _useItem1Action = _playerActionMap.FindAction("UseItem1");
            _useItem2Action = _playerActionMap.FindAction("UseItem2");
            _useItem3Action = _playerActionMap.FindAction("UseItem3");
        }

        _mainCamera = Camera.main;
        _groundLayer = LayerMask.GetMask("Ground");
    }

    private void OnEnable() => _playerActionMap?.Enable();
    private void OnDisable() => _playerActionMap?.Disable();

    private void OnDestroy()
    {
        if (_runtimeInputActions != null)
        {
            Destroy(_runtimeInputActions);
            _runtimeInputActions = null;
        }
    }

    private void Update()
    {
        _currentStickInput = ReadCurrentStickInput();
        MobileAimInputState.RawAimMagnitude = _currentStickInput.magnitude;
        if (MobileAimInputState.IsAimStickPressed)
        {
            MobileAimInputState.LastPressedRawAimMagnitude = _currentStickInput.magnitude;
        }
        UpdateMobileAimState();
        UpdateMouseAimState();
    }

    private void LateUpdate()
    {
        // Update previous state for next frame
        _wasStickFirePressed = _currentStickInput.magnitude > STICK_FIRE_THRESHOLD;
        _externalReloadTriggered = false;
        _externalUseItem1Triggered = false;
        _externalUseItem2Triggered = false;
        _externalUseItem3Triggered = false;
    }

    #endregion

    #region Public Getter Methods

    // 외부 접근용 getter
    public Vector3 GetMoveDirection() => GetMoveInput();
    public bool IsDashPressed() => GetDashInput();
    public Vector3 GetAimDirection() => GetAimDirectionInternal();

    /// <summary>
    /// ballistic 조준에 사용할 방향을 반환합니다.
    /// 모바일에서는 일반 조준 threshold에 막히지 않도록 현재 스틱 입력 또는 마지막 유효 방향을 사용합니다.
    /// </summary>
    public Vector3 GetBallisticAimDirection()
    {
        Vector3 aimDirection = GetAimDirectionInternal();
        if (!IsMobileInputMode())
        {
            return aimDirection;
        }

        if (aimDirection.sqrMagnitude > 0.01f)
        {
            return aimDirection;
        }

        if (TryGetMobileBallisticAimDirection(out Vector3 mobileAimDirection))
        {
            return mobileAimDirection;
        }

        Vector3 fallbackForward = transform.forward;
        fallbackForward.y = 0f;
        return fallbackForward.sqrMagnitude > 0.0001f
            ? fallbackForward.normalized
            : Vector3.forward;
    }

    public bool IsAimPressed() 
    {
        if (IsMobileInputMode())
        {
            return IsMobileAimHeld();
        }

        bool aiming = IsAiming();
        bool isStick = _currentStickInput.magnitude > STICK_AIM_THRESHOLD;
        
        // 스틱 입력 중이면 UI 블로킹 무시 (모바일 조이스틱 터치 등 허용)
        if (isStick) return true;
        if (!aiming)
        {
            _pcAimLatched = false;
            return false;
        }

        if (_pcAimLatched)
        {
            return true;
        }

        if (IsPointerOverBlockingUI())
        {
            return false;
        }

        _pcAimLatched = true;
        return true;
    }
    public bool IsAttackHeld() 
    {
        bool isStickHolding = _currentStickInput.magnitude > STICK_FIRE_THRESHOLD;
        
        if (MobileUIManager.IsForceMobile) return isStickHolding; // 스틱 사용 시 UI 체크 무시

        return ((_attackAction != null && _attackAction.IsPressed()) || isStickHolding) && !IsPointerOverBlockingUI();
    }

    /// <summary>
    /// UI 차단과 무관한 원시 공격 홀드 상태를 반환합니다.
    /// 탄도 무기 조준처럼 입력 취소/보류 판정이 필요한 경우 사용합니다.
    /// </summary>
    public bool IsRawAttackHeld()
    {
        bool isStickHolding = _currentStickInput.magnitude > STICK_FIRE_THRESHOLD;

        if (MobileUIManager.IsForceMobile) return isStickHolding;

        return (_attackAction != null && _attackAction.IsPressed()) || isStickHolding;
    }
    public bool IsFirePressed() 
    {
        bool isStickPressed = _currentStickInput.magnitude > STICK_FIRE_THRESHOLD && !_wasStickFirePressed;

        if (MobileUIManager.IsForceMobile) return isStickPressed; // 스틱 사용 시 UI 체크 무시

        return ((_attackAction != null && _attackAction.WasPressedThisFrame()) || isStickPressed) && !IsPointerOverBlockingUI();
    }
    public bool IsReloadPressed() => (_reloadAction != null && _reloadAction.WasPressedThisFrame()) || _externalReloadTriggered;
    public void TriggerReload() => _externalReloadTriggered = true;
    public bool WasUseItem1Pressed() => (_useItem1Action != null && _useItem1Action.WasPressedThisFrame()) || _externalUseItem1Triggered;
    public bool WasUseItem2Pressed() => (_useItem2Action != null && _useItem2Action.WasPressedThisFrame()) || _externalUseItem2Triggered;
    public bool WasUseItem3Pressed() => (_useItem3Action != null && _useItem3Action.WasPressedThisFrame()) || _externalUseItem3Triggered;

    /// <summary>
    /// 모바일 UI에서 사용 아이템 퀵슬롯 선택을 트리거합니다. (quickSlotIndex: 0~2)
    /// </summary>
    public void TriggerUseItem(int quickSlotIndex)
    {
        switch (quickSlotIndex)
        {
            case 0: _externalUseItem1Triggered = true; break;
            case 1: _externalUseItem2Triggered = true; break;
            case 2: _externalUseItem3Triggered = true; break;
        }
    }
    
    // 스킬 입력 (홀드 방식)
    private bool _externalSkillHeld;
    private bool _externalSkillPressed;
    private bool _externalSkillReleased;
    
    /// <summary>
    /// 스킬 키가 눌려있는 동안 true (PC: R키 홀드, 모바일: 스킬 버튼 홀드)
    /// </summary>
    public bool IsSkillHeld() => (_reloadAction != null && _reloadAction.IsPressed()) || _externalSkillHeld;

    /// <summary>
    /// 스킬 키를 눌렀을 때 true (한 프레임만)
    /// </summary>
    public bool WasSkillPressed()
    {
        bool wasPressed = _reloadAction != null && _reloadAction.WasPressedThisFrame();
        if (!_externalSkillPressed)
        {
            return wasPressed;
        }

        _externalSkillPressed = false;
        return true;
    }
    
    /// <summary>
    /// 스킬 키를 뗐을 때 true (한 프레임만)
    /// </summary>
    public bool WasSkillReleased()
    {
        bool wasReleased = _reloadAction != null && _reloadAction.WasReleasedThisFrame();
        if (!_externalSkillReleased)
        {
            return wasReleased;
        }

        _externalSkillReleased = false;
        return true;
    }
    
    /// <summary>
    /// 모바일 UI에서 스킬 홀드 상태 설정
    /// </summary>
    public void SetSkillHeld(bool held) => _externalSkillHeld = held;

    /// <summary>
    /// 모바일 UI에서 스킬 누름 입력을 트리거합니다.
    /// </summary>
    public void TriggerSkillPress() => _externalSkillPressed = true;
    
    /// <summary>
    /// 모바일 UI에서 스킬 릴리즈 트리거
    /// </summary>
    public void TriggerSkillRelease() => _externalSkillReleased = true;
    
    private Vector3 _mobileSkillAimDirection;
    private float _mobileSkillAimStrength;
    
    /// <summary>
    /// 모바일 UI에서 스킬 조준 방향 설정
    /// </summary>
    public void SetSkillAimDirection(Vector3 dir)
    {
        _mobileSkillAimDirection = dir;
        _mobileSkillAimStrength = dir.sqrMagnitude > 0.01f ? 1f : 0f;
    }

    /// <summary>
    /// 모바일 UI에서 스킬 조준 방향과 거리 세기를 함께 설정합니다.
    /// </summary>
    /// <param name="dir">스킬 조준 방향입니다.</param>
    /// <param name="strength">스킬 조준 거리 세기입니다. 0은 제자리, 1은 최대 거리입니다.</param>
    public void SetSkillAimInput(Vector3 dir, float strength)
    {
        _mobileSkillAimDirection = dir.sqrMagnitude > 0.01f ? dir.normalized : Vector3.zero;
        _mobileSkillAimStrength = Mathf.Clamp01(strength);
    }
    
    /// <summary>
    /// 모바일에서 설정된 스킬 조준 방향 반환 (드래그용)
    /// </summary>
    public Vector3 GetMobileSkillAimDirection() => _mobileSkillAimDirection;

    /// <summary>
    /// 모바일 스킬 조준 거리 세기를 반환합니다.
    /// </summary>
    /// <param name="normalizedStrength">0은 제자리, 1은 최대 거리입니다.</param>
    /// <returns>모바일 스킬 입력이 유효하면 true입니다.</returns>
    public bool TryGetMobileSkillAimStrength(out float normalizedStrength)
    {
        normalizedStrength = Mathf.Clamp01(_mobileSkillAimStrength);
        return _externalSkillHeld || _externalSkillPressed || _externalSkillReleased || normalizedStrength > 0.0001f;
    }
    
    public bool IsDropWeaponPressed() => _dropWeaponAction != null && _dropWeaponAction.WasPressedThisFrame();

    /// <summary>
    /// 모바일 조준 스틱의 원시 세기를 반환합니다. (threshold 무관)
    /// </summary>
    public float GetRawMobileAimMagnitude()
    {
        if (!IsMobileInputMode()) return 0f;
        return _currentStickInput.magnitude;
    }

    /// <summary>
    /// 모바일 ballistic 조준에 사용할 현재 방향을 반환합니다.
    /// </summary>
    public bool TryGetMobileBallisticAimDirection(out Vector3 aimDirection)
    {
        aimDirection = Vector3.zero;

        if (!IsMobileInputMode() || !IsMobileAimHeld())
        {
            return false;
        }

        if (_currentStickInput.sqrMagnitude > 0.0001f)
        {
            aimDirection = new Vector3(_currentStickInput.x, 0f, _currentStickInput.y).normalized;
            return true;
        }

        if (_lastMobileAimDirection.sqrMagnitude > 0.01f)
        {
            aimDirection = _lastMobileAimDirection;
            return true;
        }

        return false;
    }

    /// <summary>
    /// 모바일 ballistic 조준의 현재 세기를 0~1로 반환합니다.
    /// PC와 동일한 선형 거리 정책을 맞추기 위해 threshold/제곱 보정을 적용하지 않습니다.
    /// </summary>
    public bool TryGetMobileBallisticAimStrength(out float normalizedStrength)
    {
        normalizedStrength = 0f;

        if (!IsMobileInputMode() || !IsMobileAimHeld())
        {
            return false;
        }

        float rawMagnitude = Mathf.Clamp01(_currentStickInput.magnitude);
        normalizedStrength = rawMagnitude;
        return rawMagnitude > 0.0001f;
    }

    /// <summary>
    /// 모바일 조준 입력의 현재 세기를 0~1로 반환합니다.
    /// </summary>
    public bool TryGetMobileAimStrength(out float normalizedStrength)
    {
        normalizedStrength = 0f;

        if (!IsMobileInputMode())
        {
            return false;
        }

        float rawMagnitude = _currentStickInput.magnitude;
        if (rawMagnitude <= STICK_AIM_THRESHOLD)
        {
            return false;
        }

        float linear = Mathf.Clamp01(Mathf.InverseLerp(STICK_AIM_THRESHOLD, 1f, rawMagnitude));
        // 제곱 곡선: 가까운 거리에 더 많은 스틱 범위 할당 → 정밀 조준 가능
        normalizedStrength = linear * linear;
        return true;
    }

    /// <summary>
    /// 마지막으로 계산한 마우스 조준 월드 지점을 반환합니다.
    /// </summary>
    public bool TryGetAimWorldPoint(out Vector3 point)
    {
        point = _cachedMouseAimWorldPoint;
        return _hasCachedMouseAimPoint;
    }

    /// <summary>
    /// 현재 마우스 커서의 원본 월드 지점을 반환합니다.
    /// </summary>
    public bool TryGetRawAimWorldPoint(out Vector3 point)
    {
        point = _rawMouseAimWorldPoint;
        return _hasRawMouseAimPoint;
    }

    /// <summary>
    /// 조준/발사를 막는 UI 위에 포인터가 올라가 있는지 반환합니다.
    /// </summary>
    public bool IsPointerOverBlockingUi() => IsPointerOverBlockingUI();

    #endregion

    #region Input Reading

    private Vector3 GetMoveInput()
    {
        if (_moveAction == null) return Vector3.zero;

        // 모바일 강제 모드일 때 키보드 입력 차단 (New Input System Gamepad 경로만 허용)
        if (MobileUIManager.IsForceMobile && !(_moveAction.activeControl?.device is Gamepad))
        {
            return Vector3.zero;
        }

        Vector2 moveInput = _moveAction.ReadValue<Vector2>();
        return new Vector3(moveInput.x, 0, moveInput.y);
    }

    private bool GetDashInput()
    {
        // 모바일 강제 모드일 때 키보드 입력 차단 (Gamepad만 허용)
        if (MobileUIManager.IsForceMobile && !(_dashAction.activeControl?.device is Gamepad))
        {
            return false;
        }

        return _dashAction != null && _dashAction.WasPressedThisFrame();
    }

    private Vector3 GetAimDirectionInternal()
    {
        _hasAimWorldPoint = false;

        if (IsMobileInputMode())
        {
            return GetMobileAimDirection();
        }

        // 1. Stick Input Priority
        if (_currentStickInput.magnitude > STICK_AIM_THRESHOLD)
        {
            return new Vector3(_currentStickInput.x, 0, _currentStickInput.y).normalized;
        }

        // 2. Mouse Input Fallback
        if (_hasCachedMouseAimPoint)
        {
            _lastAimWorldPoint = _cachedMouseAimWorldPoint;
            _hasAimWorldPoint = true;
            return _cachedMouseAimDirection;
        }

        return Vector3.zero;
    }

    private bool IsAiming()
    {
        // 우클릭 홀드 OR 스틱을 살짝이라도 기울이면 조준 모드 진입
        bool isStickAiming = _currentStickInput.magnitude > STICK_AIM_THRESHOLD;

        // 모바일 모드면 마우스 우클릭(Action) 무시
        if (IsMobileInputMode())
        {
            return isStickAiming;
        }

        return (_aimAction != null && _aimAction.IsPressed()) || isStickAiming;
    }

    private Vector3 GetMobileAimDirection()
    {
        if (MobileAimInputState.HasTracker)
        {
            return IsMobileAimHeld() ? _lastMobileAimDirection : Vector3.zero;
        }

        if (_currentStickInput.magnitude > STICK_AIM_THRESHOLD)
        {
            return new Vector3(_currentStickInput.x, 0f, _currentStickInput.y).normalized;
        }

        return Vector3.zero;
    }

    private Vector2 ReadCurrentStickInput()
    {
        Vector2 stickInput = Vector2.zero;

        if (_lookAction != null && _lookAction.activeControl?.device is Gamepad)
        {
            stickInput = _lookAction.ReadValue<Vector2>();
        }
        else if (Gamepad.current != null)
        {
            stickInput = Gamepad.current.rightStick.ReadValue();
        }

        if (IsMobileInputMode() && stickInput.sqrMagnitude > 0.0001f)
        {
            stickInput = Vector2.ClampMagnitude(stickInput * GameSettingsRuntime.TouchSensitivityMultiplier, 1f);
        }

        return stickInput;
    }

    private void UpdateMobileAimState()
    {
        if (!IsMobileInputMode())
        {
            _lastMobileAimDirection = Vector3.zero;
            return;
        }

        if (!IsMobileAimHeld())
        {
            _lastMobileAimDirection = Vector3.zero;
            return;
        }

        if (_currentStickInput.magnitude > STICK_AIM_THRESHOLD)
        {
            _lastMobileAimDirection = new Vector3(_currentStickInput.x, 0f, _currentStickInput.y).normalized;
        }
    }

    private void UpdateMouseAimState()
    {
        _hasCachedMouseAimPoint = false;
        _hasRawMouseAimPoint = false;

        if (IsMobileInputMode())
        {
            _wasRawMouseAimHeld = false;
            return;
        }

        if (Mouse.current == null)
        {
            _wasRawMouseAimHeld = false;
            return;
        }

        if (_mainCamera == null)
        {
            _mainCamera = Camera.main;
            if (_mainCamera == null)
            {
                _wasRawMouseAimHeld = false;
                return;
            }
        }

        if (!TryGetRawMouseAimWorldPoint(out Vector3 rawAimWorldPoint))
        {
            _wasRawMouseAimHeld = false;
            return;
        }

        _rawMouseAimWorldPoint = rawAimWorldPoint;
        _hasRawMouseAimPoint = true;

        bool rawMouseAimHeld = _aimAction != null && _aimAction.IsPressed();
        Vector3 targetWorldPoint = rawAimWorldPoint;

        if (rawMouseAimHeld)
        {
            if (!_wasRawMouseAimHeld)
            {
                Vector3 forward = transform.forward;
                forward.y = 0f;
                if (forward.sqrMagnitude <= 0.0001f)
                {
                    forward = Vector3.forward;
                }

                _cachedMouseAimWorldPoint = transform.position + forward.normalized * Mathf.Max(_mouseAimStartDistance, 0.1f);
                _cachedMouseAimWorldPoint.y = rawAimWorldPoint.y;
            }

            float adjustedFollowSpeed = _mouseAimFollowSpeed * GameSettingsRuntime.MouseSensitivityMultiplier;
            float lerpFactor = 1f - Mathf.Exp(-Mathf.Max(adjustedFollowSpeed, 0.01f) * Time.deltaTime);
            targetWorldPoint = Vector3.Lerp(_cachedMouseAimWorldPoint, rawAimWorldPoint, lerpFactor);
        }

        targetWorldPoint.y = rawAimWorldPoint.y;
        _cachedMouseAimWorldPoint = targetWorldPoint;
        _hasCachedMouseAimPoint = true;

        Vector3 flatTarget = targetWorldPoint;
        flatTarget.y = transform.position.y;
        Vector3 direction = (flatTarget - transform.position).normalized;
        _cachedMouseAimDirection = direction.sqrMagnitude > 0.01f ? direction : Vector3.zero;
        _wasRawMouseAimHeld = rawMouseAimHeld;
    }

    private bool TryGetRawMouseAimWorldPoint(out Vector3 point)
    {
        point = Vector3.zero;

        if (Mouse.current == null || _mainCamera == null)
        {
            return false;
        }

        Ray ray = _mainCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
        RaycastHit[] hits = Physics.RaycastAll(ray, 1000f, ~0, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0)
        {
            return false;
        }

        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit hit = hits[i];
            if (IsInLayerMask(hit.collider.gameObject.layer, _groundLayer))
            {
                point = hit.point;
                return true;
            }
        }

        RaycastHit firstHit = hits[0];
        Vector3 probeOrigin = firstHit.point + Vector3.up * Mathf.Max(_groundProjectionProbeHeight, 0.1f);
        if (Physics.Raycast(probeOrigin, Vector3.down, out RaycastHit groundHit, _groundProjectionProbeHeight * 2f, _groundLayer, QueryTriggerInteraction.Ignore))
        {
            point = groundHit.point;
            return true;
        }

        return false;
    }

    private bool IsInLayerMask(int layer, LayerMask mask)
    {
        return (mask.value & (1 << layer)) != 0;
    }

    private bool IsMobileAimHeld()
    {
        if (MobileAimInputState.HasTracker)
        {
            return MobileAimInputState.IsAimStickPressed;
        }

        return _currentStickInput.magnitude > STICK_AIM_THRESHOLD;
    }

    private bool IsMobileInputMode()
    {
        return MobileUIManager.IsForceMobile || Application.isMobilePlatform;
    }

    /// <summary>
    /// 조준/발사를 차단하는 UI 위에 마우스가 있는지 확인합니다.
    /// 아이템이 있는 슬롯이나 픽업 엔트리만 차단하며, 빈 슬롯은 허용
    /// </summary>
    private bool IsPointerOverBlockingUI()
    {
        // EventSystem이 없으면 UI 상호작용 체크 불가
        if (EventSystem.current == null) return false;

        // UI 위에 마우스가 없으면 차단하지 않음
        if (!EventSystem.current.IsPointerOverGameObject()) return false;

        // 마우스 포인터 아래에 있는 모든 UI 요소 검사
        var pointerData = new UnityEngine.EventSystems.PointerEventData(EventSystem.current)
        {
            position = Mouse.current.position.ReadValue()
        };

        _raycastResults.Clear();
        EventSystem.current.RaycastAll(pointerData, _raycastResults);

        // 아이템 관련 컴포넌트가 있는 UI만 조준 차단
        // IInputBlocker 인터페이스를 구현한 컴포넌트가 있는지 확인
        foreach (var result in _raycastResults)
        {
            // 인터페이스 확인 (자기 자신 또는 부모에서 찾기)
            var blocker = result.gameObject.GetComponentInParent<IInputBlocker>();
            if (blocker != null && blocker.ShouldBlockInput())
            {
                return true;
            }

            // Selectable 상속(Button, Toggle, Slider, InputField 등)은 기본적으로 차단
            if (result.gameObject.GetComponent<UnityEngine.UI.Selectable>() != null || 
                result.gameObject.GetComponentInParent<UnityEngine.UI.Selectable>() != null)
            {
                return true;
            }
        }

        return false;
    }

    #endregion
}

/// <summary>
/// 모바일 우측 조준 스틱의 런타임 상태를 공유합니다.
/// </summary>
public static class MobileAimInputState
{
    #region Properties

    public static bool HasTracker { get; set; }
    public static bool IsAimStickPressed { get; set; }
    public static float RawAimMagnitude { get; set; }
    public static float PointerRadiusNormalized { get; set; }
    public static float LastPressedRawAimMagnitude { get; set; }
    public static bool WasReleasedFromCenter { get; set; }
    public static bool WasReleasedWithFireIntent { get; set; }

    #endregion
}
