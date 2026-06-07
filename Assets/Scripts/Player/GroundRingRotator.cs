using UnityEngine;

/// <summary>
/// 플레이어의 이동 방향 Ground Ring과 대시 준비 완료 Ring 표시를 제어합니다.
/// </summary>
public class GroundRingRotator : MonoBehaviour
{
    #region Constants

    private static readonly int s_baseColorPropertyId = Shader.PropertyToID("_BaseColor");
    private static readonly int s_colorPropertyId = Shader.PropertyToID("_Color");
    private static readonly int s_tintPropertyId = Shader.PropertyToID("_Tint");

    #endregion

    #region Serialized Fields

    [Header("방향 링")]
    [Tooltip("플레이어 이동 방향에 맞춰 회전할 내부 Ring Transform입니다.")]
    [SerializeField] private Transform _directionRingTransform;

    [Tooltip("방향 Ring 색상을 변경할 Renderer입니다.")]
    [SerializeField] private Renderer _directionRingRenderer;

    [Tooltip("PlayerController의 _moveRotationSpeed와 동일하게")]
    [SerializeField] private float _rotationSpeed = 8f;

    [Header("대시 준비 링")]
    [Tooltip("대시 사용 가능 상태에서만 표시할 외곽 Ring 루트입니다.")]
    [SerializeField] private GameObject _dashReadyRoot;

    [Tooltip("대시 준비 Ring 색상을 변경할 Renderer입니다.")]
    [SerializeField] private Renderer _dashReadyRenderer;

    [SerializeField] private Color _dashReadyColor = new(0.2f, 0.85f, 1f, 0.85f);
    [SerializeField] private bool _enableDashReadyPulse = true;
    [SerializeField] [Min(0f)] private float _dashReadyPulseSpeed = 3f;
    [SerializeField] [Range(0f, 1f)] private float _dashReadyMinAlpha = 0.45f;
    [SerializeField] [Range(0f, 1f)] private float _dashReadyMaxAlpha = 0.95f;

    [Header("색상")]
    [SerializeField] private Color _localPlayerColor = Color.yellow;
    [SerializeField] private Color _enemyPlayerColor = Color.red;

    #endregion

    #region Private Fields

    private PlayerController _playerController;
    private Quaternion _targetRotation;
    private Material _directionMaterialInstance;
    private Material _dashReadyMaterialInstance;
    private Renderer[] _ringRenderers;
    private bool _isLocalPlayer;
    private bool _isDashReadyVisible;
    private bool _isExternallySuppressed;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        ResolveReferences();
        CreateMaterialInstances();
        SetDashReadyVisible(false, true);
    }

    private void LateUpdate()
    {
        if (_playerController == null) return;

        UpdateDirectionRingRotation();
        UpdateDashReadyRing();
    }

    private void OnDestroy()
    {
        _playerController = null;

        if (_directionMaterialInstance != null)
        {
            Destroy(_directionMaterialInstance);
        }

        if (_dashReadyMaterialInstance != null)
        {
            Destroy(_dashReadyMaterialInstance);
        }
    }

    #endregion

    #region Public Methods

    /// <summary>
    /// 플레이어 스폰 시 호출하여 Ground Ring 표시 상태를 초기화합니다.
    /// </summary>
    /// <param name="playerController">Ring이 따라갈 플레이어 컨트롤러입니다.</param>
    /// <param name="isLocalPlayer">로컬 Owner 플레이어 여부입니다.</param>
    public void Initialize(PlayerController playerController, bool isLocalPlayer)
    {
        _playerController = playerController;
        _isLocalPlayer = isLocalPlayer;
        _targetRotation = Quaternion.Euler(90f, 0f, 0f);

        if (_directionRingTransform != null)
        {
            _directionRingTransform.rotation = _targetRotation;
        }

        SetMaterialColor(_directionMaterialInstance, isLocalPlayer ? _localPlayerColor : _enemyPlayerColor);
        SetMaterialColor(_dashReadyMaterialInstance, _dashReadyColor);
        UpdateDashReadyRing(true);
    }

    /// <summary>
    /// 카드 은신처럼 외부 시스템이 Ground Ring 렌더링을 숨겨야 할 때 호출합니다.
    /// </summary>
    /// <param name="isSuppressed">렌더러 숨김 여부입니다.</param>
    public void SetExternalRenderSuppressed(bool isSuppressed)
    {
        if (_isExternallySuppressed == isSuppressed)
        {
            return;
        }

        _isExternallySuppressed = isSuppressed;
        ApplyExternalRenderSuppression();
    }

    #endregion

    #region Core Functionality

    private void UpdateDirectionRingRotation()
    {
        if (_directionRingTransform == null) return;

        // 플레이어 자식이므로 위치는 자동 추적하고, 방향 Ring만 월드 스페이스에서 회전해 부모 회전 영향을 제거합니다.
        Vector3 moveDir = _playerController.MoveDirection;

        if (moveDir.sqrMagnitude > 0.01f)
        {
            float yAngle = Mathf.Atan2(moveDir.x, moveDir.z) * Mathf.Rad2Deg;
            _targetRotation = Quaternion.Euler(90f, yAngle, 0f);
        }

        float maxDegrees = _rotationSpeed * 60f * Time.deltaTime;
        _directionRingTransform.rotation = Quaternion.RotateTowards(_directionRingTransform.rotation, _targetRotation, maxDegrees);
    }

    private void UpdateDashReadyRing(bool force = false)
    {
        if (_isExternallySuppressed)
        {
            SetDashReadyVisible(false, true);
            return;
        }

        bool shouldShow = _isLocalPlayer && _playerController != null && _playerController.IsDashReady;
        SetDashReadyVisible(shouldShow, force);

        if (!shouldShow || _dashReadyMaterialInstance == null)
        {
            return;
        }

        Color color = _dashReadyColor;
        if (_enableDashReadyPulse)
        {
            float pulse = (Mathf.Sin(Time.time * _dashReadyPulseSpeed) + 1f) * 0.5f;
            color.a = Mathf.Lerp(_dashReadyMinAlpha, _dashReadyMaxAlpha, pulse);
        }

        SetMaterialColor(_dashReadyMaterialInstance, color);
    }

    #endregion

    #region Initialization

    private void ResolveReferences()
    {
        if (_directionRingTransform == null)
        {
            Transform directionChild = transform.Find("DirectionRing");
            _directionRingTransform = directionChild != null ? directionChild : transform;
        }

        if (_directionRingRenderer == null && _directionRingTransform != null)
        {
            _directionRingRenderer = _directionRingTransform.GetComponent<Renderer>();
        }

        if (_dashReadyRoot == null)
        {
            Transform dashReadyChild = transform.Find("DashReadyRing");
            if (dashReadyChild != null)
            {
                _dashReadyRoot = dashReadyChild.gameObject;
            }
        }

        if (_dashReadyRenderer == null && _dashReadyRoot != null)
        {
            _dashReadyRenderer = _dashReadyRoot.GetComponentInChildren<Renderer>(true);
        }

        _ringRenderers = GetComponentsInChildren<Renderer>(true);
    }

    private void CreateMaterialInstances()
    {
        _directionMaterialInstance = CreateMaterialInstance(_directionRingRenderer);
        _dashReadyMaterialInstance = CreateMaterialInstance(_dashReadyRenderer);
    }

    private static Material CreateMaterialInstance(Renderer targetRenderer)
    {
        if (targetRenderer == null || targetRenderer.sharedMaterial == null)
        {
            return null;
        }

        Material materialInstance = Instantiate(targetRenderer.sharedMaterial);
        targetRenderer.material = materialInstance;
        return materialInstance;
    }

    #endregion

    #region Helper Methods

    private void SetDashReadyVisible(bool isVisible, bool force = false)
    {
        if (_isExternallySuppressed)
        {
            isVisible = false;
        }

        if (!force && _isDashReadyVisible == isVisible)
        {
            return;
        }

        _isDashReadyVisible = isVisible;

        if (_dashReadyRoot != null && _dashReadyRoot.activeSelf != isVisible)
        {
            _dashReadyRoot.SetActive(isVisible);
        }

        if (_dashReadyRenderer != null)
        {
            _dashReadyRenderer.enabled = isVisible;
        }
    }

    private void ApplyExternalRenderSuppression()
    {
        if (_ringRenderers == null || _ringRenderers.Length == 0)
        {
            _ringRenderers = GetComponentsInChildren<Renderer>(true);
        }

        for (int i = 0; i < _ringRenderers.Length; i++)
        {
            Renderer targetRenderer = _ringRenderers[i];
            if (targetRenderer == null)
            {
                continue;
            }

            targetRenderer.enabled = !_isExternallySuppressed;
        }

        UpdateDashReadyRing(true);
    }

    private static void SetMaterialColor(Material material, Color color)
    {
        if (material == null) return;

        if (material.HasProperty(s_baseColorPropertyId))
        {
            material.SetColor(s_baseColorPropertyId, color);
        }

        if (material.HasProperty(s_colorPropertyId))
        {
            material.SetColor(s_colorPropertyId, color);
        }

        if (material.HasProperty(s_tintPropertyId))
        {
            material.SetColor(s_tintPropertyId, color);
        }
    }

    #endregion
}
