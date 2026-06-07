using FishNet;
using UnityEngine;

/// <summary>
/// 플레이어, 보안 카메라, 아이템처럼 팀 시야를 제공하는 소스입니다.
/// 렌더러나 셰이더를 직접 제어하지 않고, 계산에 필요한 순수 시야 파라미터만 제공합니다.
/// </summary>
[DisallowMultipleComponent]
public class VisionSource : MonoBehaviour
{
    #region Serialized Fields

    [Header("기본 설정")]
    [SerializeField] private VisionSourceType _sourceType = VisionSourceType.Player;
    [SerializeField] private VisionSourceShape _shape = VisionSourceShape.Circle;
    [SerializeField] private VisionSourceRegistrationScope _registrationScope = VisionSourceRegistrationScope.ServerAndClient;
    [SerializeField] private bool _isActive = true;

    [Header("팀 시야")]
    [Tooltip("이 소스가 시야를 제공할 팀 마스크입니다. 로컬 팀 마스크와 겹칠 때만 계산에 포함됩니다.")]
    [SerializeField] private int _revealedTeamMask = 1;

    [Header("시야 범위")]
    [Min(0f)]
    [SerializeField] private float _range = 10f;
    [Range(1f, 360f)]
    [SerializeField] private float _angle = 360f;
    [Min(0f)]
    [SerializeField] private float _sampleHeight = 0.9f;
    [Min(0f)]
    [SerializeField] private float _interestPadding = 3f;

    [Header("장애물")]
    [SerializeField] private bool _ignoreObstacles;
    [SerializeField] private LayerMask _obstacleLayers;

    #endregion

    #region Private Fields

    private bool _registeredServer;
    private bool _registeredClient;
    private bool _hasRuntimeForward;
    private Vector3 _runtimeForward = Vector3.forward;

    #endregion

    #region Properties

    public VisionSourceType SourceType => _sourceType;
    public VisionSourceShape Shape => _shape;
    public VisionSourceRegistrationScope RegistrationScope => _registrationScope;
    public bool IsActive => _isActive && isActiveAndEnabled;
    public int RevealedTeamMask => _revealedTeamMask;
    public float Range => _range;
    public float Angle => _shape == VisionSourceShape.Circle ? 360f : _angle;
    public float SampleHeight => _sampleHeight;
    public float InterestPadding => _interestPadding;
    public bool IgnoreObstacles => _ignoreObstacles;
    public LayerMask ObstacleLayers => _obstacleLayers;
    public Vector3 Position => transform.position;
    public Vector3 Forward => ResolveForward();

    #endregion

    #region Unity Lifecycle

    private void OnEnable()
    {
        if (!Application.isPlaying) return;

        RefreshRegistration();
    }

    private void OnDisable()
    {
        if (!Application.isPlaying) return;

        UnregisterFromAllRegistries();
    }

    private void OnDestroy()
    {
        if (!Application.isPlaying) return;

        UnregisterFromAllRegistries();
    }

    #endregion

    #region Public Methods

    /// <summary>
    /// 시야원 등록 범위를 설정합니다.
    /// </summary>
    public void SetRegistrationScope(VisionSourceRegistrationScope registrationScope)
    {
        if (_registrationScope == registrationScope)
        {
            RefreshRegistration();
            return;
        }

        _registrationScope = registrationScope;
        RefreshRegistration();
    }

    /// <summary>
    /// 시야원 활성 상태를 변경합니다.
    /// </summary>
    public void SetActive(bool isActive)
    {
        if (_isActive == isActive)
        {
            RefreshRegistration();
            return;
        }

        _isActive = isActive;
        NotifySourceChanged();
    }

    /// <summary>
    /// 이 소스가 시야를 제공할 팀 마스크를 설정합니다.
    /// </summary>
    public void SetRevealedTeamMask(int teamMask)
    {
        if (_revealedTeamMask == teamMask)
        {
            RefreshRegistration();
            return;
        }

        _revealedTeamMask = teamMask;
        NotifySourceChanged();
    }

    /// <summary>
    /// 시야 반경을 설정합니다.
    /// </summary>
    public void SetRange(float range)
    {
        float nextRange = Mathf.Max(0f, range);
        if (Mathf.Approximately(_range, nextRange))
        {
            RefreshRegistration();
            return;
        }

        _range = nextRange;
        NotifySourceChanged();
    }

    /// <summary>
    /// 원뿔 시야 각도를 설정합니다.
    /// </summary>
    public void SetAngle(float angle)
    {
        float nextAngle = Mathf.Clamp(angle, 1f, 360f);
        VisionSourceShape nextShape = nextAngle >= 359f ? VisionSourceShape.Circle : VisionSourceShape.Cone;
        if (Mathf.Approximately(_angle, nextAngle) && _shape == nextShape)
        {
            RefreshRegistration();
            return;
        }

        _angle = nextAngle;
        _shape = nextShape;
        NotifySourceChanged();
    }

    /// <summary>
    /// 서버/클라이언트 시야 판정에 사용할 명시적인 수평 방향을 설정합니다.
    /// </summary>
    public void SetForward(Vector3 forward)
    {
        Vector3 flatForward = ResolveFlatForward(forward);
        if (flatForward.sqrMagnitude <= 0.0001f)
        {
            return;
        }

        if (_hasRuntimeForward && Vector3.Angle(_runtimeForward, flatForward) <= 0.01f)
        {
            RefreshRegistration();
            return;
        }

        _runtimeForward = flatForward;
        _hasRuntimeForward = true;
        NotifySourceChanged();
    }

    /// <summary>
    /// 명시 방향을 해제하고 Transform.forward를 사용합니다.
    /// </summary>
    public void ClearForwardOverride()
    {
        if (!_hasRuntimeForward)
        {
            RefreshRegistration();
            return;
        }

        _hasRuntimeForward = false;
        NotifySourceChanged();
    }

    /// <summary>
    /// 런타임 생성 시야원의 주요 파라미터를 한 번에 설정합니다.
    /// </summary>
    public void Configure(
        VisionSourceType sourceType,
        VisionSourceShape shape,
        float range,
        float angle,
        int revealedTeamMask,
        LayerMask obstacleLayers,
        float sampleHeight,
        float interestPadding,
        bool ignoreObstacles = false)
    {
        Configure(
            sourceType,
            shape,
            range,
            angle,
            revealedTeamMask,
            obstacleLayers,
            sampleHeight,
            interestPadding,
            Forward,
            ignoreObstacles);
    }

    /// <summary>
    /// 런타임 생성 시야원의 주요 파라미터와 방향을 한 번에 설정합니다.
    /// </summary>
    public void Configure(
        VisionSourceType sourceType,
        VisionSourceShape shape,
        float range,
        float angle,
        int revealedTeamMask,
        LayerMask obstacleLayers,
        float sampleHeight,
        float interestPadding,
        Vector3 forward,
        bool ignoreObstacles = false)
    {
        _sourceType = sourceType;
        _shape = shape;
        _range = Mathf.Max(0f, range);
        _angle = Mathf.Clamp(angle, 1f, 360f);
        _revealedTeamMask = revealedTeamMask;
        _obstacleLayers = obstacleLayers;
        _sampleHeight = Mathf.Max(0f, sampleHeight);
        _interestPadding = Mathf.Max(0f, interestPadding);
        _ignoreObstacles = ignoreObstacles;

        if (_angle >= 359f)
        {
            _shape = VisionSourceShape.Circle;
        }

        Vector3 flatForward = ResolveFlatForward(forward);
        if (flatForward.sqrMagnitude > 0.0001f)
        {
            _runtimeForward = flatForward;
            _hasRuntimeForward = true;
        }

        NotifySourceChanged();
    }

    /// <summary>
    /// 로컬 팀에서 이 시야원을 사용할 수 있는지 반환합니다.
    /// </summary>
    public bool IsRelevantForTeam(int localTeamMask)
    {
        return IsActive && (_revealedTeamMask & localTeamMask) != 0;
    }

    #endregion

    #region Registration Helpers

    private void NotifySourceChanged()
    {
        RefreshRegistration();
        VisionManager.InvalidateSourceCache();
        VisionSourceRegistry.MarkDirty();
    }

    private void RefreshRegistration()
    {
        if (!Application.isPlaying || !isActiveAndEnabled)
        {
            UnregisterFromAllRegistries();
            return;
        }

        bool shouldRegisterServer = ShouldRegisterServer();
        bool shouldRegisterClient = ShouldRegisterClient();

        if (shouldRegisterServer && !_registeredServer)
        {
            VisionSourceRegistry.Register(this);
            _registeredServer = true;
        }
        else if (!shouldRegisterServer && _registeredServer)
        {
            VisionSourceRegistry.Unregister(this);
            _registeredServer = false;
        }

        if (shouldRegisterClient && !_registeredClient)
        {
            VisionManager.RegisterSource(this);
            _registeredClient = true;
        }
        else if (!shouldRegisterClient && _registeredClient)
        {
            VisionManager.UnregisterSource(this);
            _registeredClient = false;
        }
    }

    private void UnregisterFromAllRegistries()
    {
        if (_registeredServer)
        {
            VisionSourceRegistry.Unregister(this);
            _registeredServer = false;
        }

        if (_registeredClient)
        {
            VisionManager.UnregisterSource(this);
            _registeredClient = false;
        }
    }

    private bool ShouldRegisterServer()
    {
        return _registrationScope != VisionSourceRegistrationScope.ClientOnly && InstanceFinder.IsServerStarted;
    }

    private bool ShouldRegisterClient()
    {
        if (_registrationScope == VisionSourceRegistrationScope.ServerOnly)
        {
            return false;
        }

        if (InstanceFinder.NetworkManager == null)
        {
            return true;
        }

        return InstanceFinder.NetworkManager.IsClientStarted;
    }

    private Vector3 ResolveForward()
    {
        if (_hasRuntimeForward && _runtimeForward.sqrMagnitude > 0.0001f)
        {
            return _runtimeForward.normalized;
        }

        return ResolveFlatForward(transform.forward, Vector3.forward);
    }

    private static Vector3 ResolveFlatForward(Vector3 forward)
    {
        return ResolveFlatForward(forward, Vector3.zero);
    }

    private static Vector3 ResolveFlatForward(Vector3 forward, Vector3 fallback)
    {
        forward.y = 0f;
        if (forward.sqrMagnitude <= 0.0001f)
        {
            fallback.y = 0f;
            return fallback.sqrMagnitude > 0.0001f ? fallback.normalized : Vector3.zero;
        }

        return forward.normalized;
    }

    #endregion
}

/// <summary>
/// 시야원이 서버 권한 판정과 클라이언트 표현 중 어디에 등록될지 정의합니다.
/// </summary>
public enum VisionSourceRegistrationScope
{
    ServerAndClient = 0,
    ServerOnly = 1,
    ClientOnly = 2,
}
