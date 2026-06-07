using Unity.Cinemachine;
using FishNet.Object;
using UnityEngine;

/// <summary>
/// 로컬 플레이어에게 Cinemachine Virtual Camera를 할당하는 컴포넌트.
/// Fishnet Server 모드에서 Owner를 가진 클라이언트만 카메라를 생성합니다.
/// </summary>
public class PlayerCameraAssigner : NetworkBehaviour
{
    #region Constants

    private static readonly Vector3 AUDIO_LISTENER_OFFSET = new(0f, 1.6f, 0f);
    private const int HIT_IMPULSE_CHANNEL = 1;
    private const float BASE_HIT_SHAKE_FORCE = 0.18f;
    private const float CRITICAL_HIT_SHAKE_FORCE = 0.34f;
    private const float SHIELD_BREAK_SHAKE_FORCE = 0.3f;
    private const float KILL_SHAKE_FORCE = 0.42f;

    #endregion

    #region Serialized Fields

    [Header("카메라 설정")]
    [Tooltip("플레이어에 할당할 Virtual Camera 프리팹")]
    [SerializeField] private CinemachineCamera _virtualCameraPrefab;

    [Header("동적 조준 카메라")]
    [Tooltip("조준 중 카메라가 조준 방향으로 자연스럽게 이동하도록 합니다.")]
    [SerializeField] private bool _enableDynamicAimCamera = true;

    [Tooltip("조준 중 카메라 타겟이 플레이어 앞쪽으로 이동할 수 있는 최대 거리")]
    [SerializeField] [Min(0f)] private float _maxAimCameraOffset = 5.5f;

    [Tooltip("플레이어와 조준 지점 사이 거리 중 카메라 오프셋으로 반영할 비율")]
    [SerializeField] [Range(0f, 1f)] private float _aimCameraDistanceRatio = 0.42f;

    [Tooltip("이 거리 이하의 미세 조준은 카메라 오프셋에 반영하지 않습니다.")]
    [SerializeField] [Min(0f)] private float _aimCameraDeadZone = 1.5f;

    [Tooltip("모바일 조준 스틱 최대 입력을 월드 거리로 환산할 때 사용하는 기준 거리")]
    [SerializeField] [Min(0.1f)] private float _mobileAimReferenceDistance = 14f;

    [Tooltip("플레이어가 화면 가장자리에서 최소한 이 비율만큼 안쪽에 남도록 카메라 이동을 제한합니다.")]
    [SerializeField] [Range(0.01f, 0.45f)] private float _cameraViewportSafeMargin = 0.14f;

    [Tooltip("조준 방향으로 이동할 때의 스무딩 시간")]
    [SerializeField] [Min(0f)] private float _aimCameraSmoothTime = 0.16f;

    [Tooltip("조준 해제 후 플레이어 중심으로 복귀할 때의 스무딩 시간")]
    [SerializeField] [Min(0f)] private float _aimCameraReturnSmoothTime = 0.26f;

    #endregion

    #region Private Fields

    private CinemachineCamera _localCamera;
    private GameObject _audioListenerAnchor;
    private AudioListener _audioListener;
    private Transform _cameraFollowSource;
    private DynamicAimCameraTarget _dynamicAimCameraTarget;
    private CinemachineImpulseSource _hitImpulseSource;
    private CinemachineImpulseListener _hitImpulseListener;

    #endregion

    #region Fishnet Lifecycle

    public override void OnStartClient()
    {
        base.OnStartClient();
        
        // Why: Owner를 가진 클라이언트(로컬 플레이어)만 카메라 생성
        if (!IsOwner)
            return;

        CreateCamera();
        CombatFeedbackBus.HitFeedbackReceived += OnHitFeedbackReceived;
    }

    public override void OnStopClient()
    {
        base.OnStopClient();
        
        try
        {
            CombatFeedbackBus.HitFeedbackReceived -= OnHitFeedbackReceived;

            // Debug: 어떤 플레이어가 Stop되는지 확인
            int ownerId = OwnerId;
            bool isLocal = IsOwner;
            Debug.LogWarning($"[PlayerCameraAssigner] OnStopClient called - OwnerId: {ownerId}, IsLocalPlayer: {isLocal}");
            
            // Why: 로컬 플레이어만 카메라가 있으므로, 카메라가 있을 때만 제거
            if (_localCamera != null)
            {
                DestroyCamera();
            }
        }
        catch (System.Exception ex)
        {
            Debug.LogError($"[PlayerCameraAssigner] Error in OnStopClient: {ex}");
        }
    }

    #endregion

    #region Camera Management

    /// <summary>
    /// Virtual Camera를 생성하고 타겟을 설정합니다.
    /// </summary>
    private void CreateCamera()
    {
        if (_virtualCameraPrefab == null)
        {
            Debug.LogError("[PlayerCameraAssigner] Virtual Camera 프리팹이 할당되지 않았습니다.");
            return;
        }

        // Why: 로컬 플레이어만 Audio Listener 필요
        // 씬에 있는 기존 AudioListener 비활성화
        DisableExistingAudioListeners();

        // 카메라는 시각 보간된 위치(_animator.transform)를 직접 추적해 Reconcile/Replay 점프를 흡수한다.
        // 별도 중간 CameraTarget GameObject는 SmoothTime=0이라 의미가 없었으므로 제거.
        _cameraFollowSource = ResolveCameraFollowSource();

        _localCamera = Instantiate(_virtualCameraPrefab);
        _localCamera.name = $"PlayerCamera_{OwnerId}";

        Transform trackingTarget = CreateCameraTrackingTarget(_cameraFollowSource);
        _localCamera.Target.TrackingTarget = trackingTarget;
        _localCamera.Target.LookAtTarget = trackingTarget;
        EnsureImpulseComponents();

        // Why: 로컬 플레이어의 카메라에만 AudioListener 추가
        CreateAudioListenerAnchor();

        Debug.Log($"[PlayerCameraAssigner] 로컬 플레이어 카메라 생성 완료: {_localCamera.name}");
    }

    /// <summary>
    /// Virtual Camera를 제거합니다.
    /// </summary>
    private void DestroyCamera()
    {
        if (_localCamera != null)
        {
            Destroy(_localCamera.gameObject);
            _localCamera = null;
        }

        _hitImpulseListener = null;
        _hitImpulseSource = null;

        if (_dynamicAimCameraTarget != null)
        {
            Destroy(_dynamicAimCameraTarget.gameObject);
            _dynamicAimCameraTarget = null;
        }

        _cameraFollowSource = null;

        if (_audioListenerAnchor != null)
        {
            Destroy(_audioListenerAnchor);
            _audioListenerAnchor = null;
            _audioListener = null;
        }

        Debug.Log("[PlayerCameraAssigner] 로컬 플레이어 카메라 제거 완료");
    }

    /// <summary>
    /// 씬에 있는 기존 AudioListener를 모두 비활성화합니다.
    /// </summary>
    private void DisableExistingAudioListeners()
    {
        var allListeners = FindObjectsByType<AudioListener>(FindObjectsSortMode.None);
        foreach (var listener in allListeners)
        {
            listener.enabled = false;
            Debug.Log($"[PlayerCameraAssigner] 기존 AudioListener 비활성화: {listener.gameObject.name}");
        }
    }

    private void LateUpdate()
    {
        UpdateAudioListenerAnchor();
    }

    private void CreateAudioListenerAnchor()
    {
        _audioListenerAnchor = new GameObject($"AudioListener_{OwnerId}");
        _audioListener = _audioListenerAnchor.AddComponent<AudioListener>();
        UpdateAudioListenerAnchor();
    }

    private void UpdateAudioListenerAnchor()
    {
        if (_audioListenerAnchor == null)
        {
            return;
        }

        // 시각 보간된 위치를 기준으로 audio listener 배치하여 카메라 추적과 일치시킴
        Vector3 anchorPosition = _cameraFollowSource != null ? _cameraFollowSource.position : transform.position;
        _audioListenerAnchor.transform.position = anchorPosition + AUDIO_LISTENER_OFFSET;

        if (_localCamera != null)
        {
            _audioListenerAnchor.transform.rotation = _localCamera.transform.rotation;
        }
    }

    /// <summary>
    /// 카메라가 따라갈 transform을 반환합니다.
    /// NetworkObject의 PredictionSmoother가 GraphicalObject를 detach해서 부드럽게 보간하므로
    /// 카메라는 그 GraphicalObject를 따라가야 자연스럽게 부드러움.
    /// </summary>
    private Transform ResolveCameraFollowSource()
    {
        if (NetworkObject != null)
        {
            Transform graphical = NetworkObject.GetGraphicalObject();
            if (graphical != null)
            {
                return graphical;
            }
        }

        return transform;
    }

    private Transform CreateCameraTrackingTarget(Transform followSource)
    {
        if (!_enableDynamicAimCamera || followSource == null)
        {
            return followSource != null ? followSource : transform;
        }

        GameObject targetObject = new($"DynamicAimCameraTarget_{OwnerId}");
        targetObject.transform.SetPositionAndRotation(followSource.position, followSource.rotation);

        _dynamicAimCameraTarget = targetObject.AddComponent<DynamicAimCameraTarget>();
        _dynamicAimCameraTarget.Initialize(
            followSource,
            GetComponent<PlayerInputHandler>(),
            GetComponent<PlayerAimController>(),
            Camera.main);
        _dynamicAimCameraTarget.Configure(
            _maxAimCameraOffset,
            _aimCameraDistanceRatio,
            _aimCameraDeadZone,
            _mobileAimReferenceDistance,
            _cameraViewportSafeMargin,
            _aimCameraSmoothTime,
            _aimCameraReturnSmoothTime);

        return _dynamicAimCameraTarget.transform;
    }

    #endregion

    #region Hit Feedback

    private void OnHitFeedbackReceived(CombatHitFeedbackEvent feedbackEvent)
    {
        if (!HasCamera)
        {
            return;
        }

        if (!feedbackEvent.IsLocalAttacker && !feedbackEvent.IsLocalTarget)
        {
            return;
        }

        if (feedbackEvent.IsLocalAttacker)
        {
            CombatHitStop.PlayAttackerHitStop(gameObject, feedbackEvent);
        }

        // 화면 흔들림은 조작 피로도를 줄이기 위해 로컬 플레이어가 실제로 피격된 경우에만 적용합니다.
        if (!feedbackEvent.IsLocalTarget || !GameSettingsRuntime.IsScreenShakeEnabled)
        {
            return;
        }

        EnsureImpulseComponents();
        if (_hitImpulseSource == null)
        {
            return;
        }

        float force = ResolveShakeForce(feedbackEvent);
        Vector3 shakeDirection = ResolveShakeDirection();
        _hitImpulseSource.GenerateImpulseAtPositionWithVelocity(
            feedbackEvent.WorldPosition,
            shakeDirection * force);
    }

    private void EnsureImpulseComponents()
    {
        if (_localCamera == null)
        {
            return;
        }

        if (_hitImpulseListener == null)
        {
            _hitImpulseListener = _localCamera.GetComponent<CinemachineImpulseListener>();
            if (_hitImpulseListener == null)
            {
                _hitImpulseListener = _localCamera.gameObject.AddComponent<CinemachineImpulseListener>();
            }
        }

        _hitImpulseListener.ChannelMask = HIT_IMPULSE_CHANNEL;
        _hitImpulseListener.Gain = 1f;
        _hitImpulseListener.Use2DDistance = true;
        _hitImpulseListener.UseCameraSpace = true;
        _hitImpulseListener.ApplyAfter = CinemachineCore.Stage.Noise;

        if (_hitImpulseSource == null)
        {
            _hitImpulseSource = GetComponent<CinemachineImpulseSource>();
            if (_hitImpulseSource == null)
            {
                _hitImpulseSource = gameObject.AddComponent<CinemachineImpulseSource>();
            }
        }

        _hitImpulseSource.ImpulseDefinition.ImpulseChannel = HIT_IMPULSE_CHANNEL;
        _hitImpulseSource.ImpulseDefinition.ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Bump;
        _hitImpulseSource.ImpulseDefinition.ImpulseDuration = 0.16f;
        _hitImpulseSource.ImpulseDefinition.ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Uniform;
        _hitImpulseSource.ImpulseDefinition.DissipationDistance = 100f;
        _hitImpulseSource.ImpulseDefinition.DissipationRate = 0.25f;
    }

    private static float ResolveShakeForce(CombatHitFeedbackEvent feedbackEvent)
    {
        if (feedbackEvent.IsKill)
        {
            return KILL_SHAKE_FORCE;
        }

        if (feedbackEvent.IsShieldBreak)
        {
            return SHIELD_BREAK_SHAKE_FORCE;
        }

        if (feedbackEvent.IsCritical)
        {
            return CRITICAL_HIT_SHAKE_FORCE;
        }

        return Mathf.Lerp(BASE_HIT_SHAKE_FORCE, CRITICAL_HIT_SHAKE_FORCE, feedbackEvent.NormalizedIntensity);
    }

    private Vector3 ResolveShakeDirection()
    {
        Transform cameraTransform = _localCamera != null ? _localCamera.transform : null;
        if (cameraTransform == null)
        {
            return Vector3.down;
        }

        Vector2 random = Random.insideUnitCircle.normalized;
        if (random.sqrMagnitude < 0.01f)
        {
            random = Vector2.up;
        }

        return (cameraTransform.right * random.x + cameraTransform.up * random.y).normalized;
    }

    #endregion

    #region Public API

    /// <summary>
    /// 현재 로컬 플레이어의 Virtual Camera를 반환합니다.
    /// </summary>
    public CinemachineCamera LocalCamera => _localCamera;

    /// <summary>
    /// 카메라가 할당되었는지 확인합니다.
    /// </summary>
    public bool HasCamera => _localCamera != null;

    /// <summary>
    /// 카메라가 추적 중인 시각 보간된 Transform을 반환합니다 (FOV 등 외부용).
    /// </summary>
    public Transform CameraTargetTransform => _cameraFollowSource;

    #endregion
}
