using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using FishNet;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Managing.Server;
using FishNet.Managing.Scened;
using FishNet.Object;
using FishNet.Transporting;
using ProjectVoid.App;
using ProjectVoid.Bots.Runtime;
using ProjectVoid.Core;
using ProjectVoid.Network;
using ProjectVoid.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Fishnet 네트워크 연결 및 플레이어 스폰 관리
/// 서버/클라이언트 모드에서 동작
/// </summary>
public class NetworkManager : MonoBehaviour
{
    #region Types

    /// <summary>
    /// 신원 검증 처리 결과입니다.
    /// </summary>
    public readonly struct IdentityVerificationResult
    {
        public bool IsSuccess { get; }
        public string ErrorMessage { get; }

        public IdentityVerificationResult(bool isSuccess, string errorMessage)
        {
            IsSuccess = isSuccess;
            ErrorMessage = string.IsNullOrWhiteSpace(errorMessage) ? string.Empty : errorMessage.Trim();
        }
    }

    #endregion

    #region Constants

    private const string MATCHMAKING_SCENE_NAME = "Matchmaking";
    private const string UNEXPECTED_DISCONNECT_RETURN_MESSAGE = "인터넷 연결 또는 서버 연결이 끊어져 로비로 돌아갑니다.";
    private const int SERVER_SESSION_CREATE_MAX_ATTEMPTS = 24;
    private const int SERVER_SESSION_CREATE_RETRY_DELAY_MS = 5000;
    private const int CONNECTION_STOP_TIMEOUT_MS = 3000;
    private const int CONNECTION_STOP_POLL_INTERVAL_MS = 50;
    private const float LOCAL_TEST_SCENE_OBSERVER_REGISTER_DELAY_SECONDS = 0.1f;
    private const string PROJECTVOID_PUBLIC_IP_ENV_KEY = "PROJECTVOID_PUBLIC_IP";
    private const string PROJECTVOID_PUBLIC_PORT_ENV_KEY = "PROJECTVOID_PUBLIC_PORT";
    private const string UNITY_SERVER_PORT_ENV_KEY = "UNITY_SERVER_PORT";
    private const string PROJECTVOID_SERVER_PORT_ENV_KEY = "PROJECTVOID_SERVER_PORT";
    private const float RECONNECT_PARTICIPANT_RETENTION_SECONDS = 1200f;
    private const float RECONNECT_PARTICIPANT_CLEANUP_INTERVAL_SECONDS = 1f;
    private const float RECONNECT_SCENE_OBSERVER_REGISTER_DELAY_SECONDS = 0.1f;
    private const int RECONNECT_CLIENT_STARTED_TIMEOUT_MS = 10000;
    private const int RECONNECT_GAME_STATE_TIMEOUT_MS = 15000;
    private const float RECONNECT_IDENTITY_VERIFICATION_TIMEOUT_SECONDS = 20f;
    private const float EMPTY_SESSION_SHUTDOWN_CHECK_INTERVAL_SECONDS = 0.5f;
    private const float IDENTITY_REJECTION_KICK_DELAY_SECONDS = 0.25f;
    private const float CLIENT_TRANSIENT_RECONNECT_GRACE_SECONDS = 30f;
    private const int CLIENT_TRANSIENT_RECONNECT_RETRY_DELAY_MS = 2000;

    #endregion

    #region Singleton

    public static NetworkManager Instance { get; private set; }

    #endregion

    #region Serialized Fields

    [Header("플레이어 설정")]
    [SerializeField] private GameObject _playerPrefab;

    [Header("맵 설정")]
    [SerializeField] private GameObject _mapManagerPrefab;

    [Header("게임 상태 관리")]
    [SerializeField] private GameObject _gameStateManagerPrefab;

    #endregion

    #region Properties

    /// <summary>
    /// Fishnet NetworkManager 참조
    /// </summary>
    public FishNet.Managing.NetworkManager FishnetManager => InstanceFinder.NetworkManager;

    public int MaxPlayers => _currentConnectionInfo?.MaxPlayers ?? 0;
    public string SessionName => _currentConnectionInfo?.SessionName ?? string.Empty;
    public GameMode? CurrentGameMode => _currentConnectionInfo?.GameMode;

    /// <summary>
    /// 현재 세션의 GameStateManager
    /// </summary>
    public GameStateManager GameStateManager => _gameStateManager;

    /// <summary>
    /// 현재 세션의 NetworkMapManager
    /// </summary>
    public NetworkMapManager NetworkMapManager => _networkMapManager;

    public bool HasSpawnedMapManager => _mapManagerSpawned && _networkMapManager != null;

    /// <summary>
    /// 서버인지 확인
    /// </summary>
    public bool IsServer => InstanceFinder.IsServerStarted;

    /// <summary>
    /// 클라이언트인지 확인
    /// </summary>
    public bool IsClient => InstanceFinder.IsClientStarted;

    /// <summary>
    /// 호스트인지 확인 (서버 + 클라이언트)
    /// </summary>
    public bool IsHost => InstanceFinder.IsHostStarted;

    /// <summary>
    /// 오프라인 모드인지 확인 (연습장 모드)
    /// </summary>
    public bool IsOfflineMode => _currentConnectionInfo.HasValue &&
                                 GameModeCatalog.IsPracticeMode(_currentConnectionInfo.Value.GameMode);

    #endregion

    #region Private Fields

    private Dictionary<NetworkConnection, NetworkObject> _spawnedPlayers = new Dictionary<NetworkConnection, NetworkObject>();
    private readonly Dictionary<NetworkConnection, PlayerIdentity> _playerIdentities = new();
    private readonly Dictionary<NetworkConnection, string> _uidByConnection = new();
    private readonly Dictionary<string, ReconnectableParticipant> _participantsByUid = new(StringComparer.Ordinal);
    private readonly HashSet<NetworkConnection> _pendingReconnectConnections = new();
    private readonly HashSet<NetworkConnection> _acceptedPlayerConnections = new();
    private readonly HashSet<NetworkConnection> _verifiedPendingGameModeConnections = new();

    // 매니저 참조 저장
    private GameStateManager _gameStateManager;
    private NetworkMapManager _networkMapManager;

    private bool _mapManagerSpawned = false;
    private bool _isGameStarted = false;

    private GameConnectionInfo? _currentConnectionInfo;
    private string _lobbySceneName = "Lobby";

    private List<NetworkConnection> _pendingPlayerSpawns = new List<NetworkConnection>();
    private bool _isWaitingForGameStart = false;

    // 맵 초기화 대기용
    private GameMode _pendingGameMode;
    private int _pendingPlayerCount;
    private string _pendingMapTemplateName;
    private bool _hasPendingMapInit = false;
    private bool _ignoreNextClientStopEvent;
    private bool _isHandlingUnexpectedClientDisconnect;
    private bool _isServerSessionRegistrationRunning;
    private bool _isReconnectJoinInProgress;
    private float _nextReconnectParticipantCleanupTime;
    private float _nextEmptySessionShutdownCheckTime;
    private int _serverSessionRegistrationGeneration;
    private bool _hasAcceptedSessionClient;
    private bool _isEmptySessionShutdownRequested;

    // 비활성화된 플레이어 오브젝트 목록
    private readonly List<NetworkObject> _deactivatedPlayers = new();

    #endregion

    #region Reconnection Types

    /// <summary>
    /// 매치 중 일시 이탈한 플레이어를 UID 기준으로 보존하기 위한 서버 런타임 상태입니다.
    /// </summary>
    private sealed class ReconnectableParticipant
    {
        public string FirebaseUid;
        public PlayerIdentity Identity;
        public NetworkConnection CurrentConnection;
        public NetworkObject PlayerObject;
        public bool IsConnected;
        public float DisconnectDeadlineRealtime;
        public DateTime DisconnectedAtUtc;
    }

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        EnsureSingleton();
    }

    private void Update()
    {
        CleanupExpiredReconnectableParticipants();
        ShutdownEmptySessionIfNeeded();
    }

    /// <summary>
    /// 싱글톤 패턴 보장 및 중복 제거
    /// </summary>
    public void EnsureSingleton()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning($"[NetworkManager] Duplicate instance detected on {gameObject.name}. Destroying this instance.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }



    private void OnEnable()
    {
        // FishNet NetworkManager가 아직 초기화되지 않았으면 대기
        if (InstanceFinder.NetworkManager == null)
        {
            StartCoroutine(WaitForFishNetAndSubscribe());
            return;
        }

        SubscribeToFishNetEvents();
    }

    private IEnumerator WaitForFishNetAndSubscribe()
    {
        float timeout = 5f;
        float elapsed = 0f;

        while (InstanceFinder.NetworkManager == null && elapsed < timeout)
        {
            yield return new WaitForSeconds(0.1f);
            elapsed += 0.1f;
        }

        if (InstanceFinder.NetworkManager != null)
        {
            SubscribeToFishNetEvents();
        }
        else
        {
            Debug.LogWarning("[NetworkManager] FishNet NetworkManager not found after timeout. Make sure FishNet NetworkManager prefab is in the scene.");
        }
    }

    private void SubscribeToFishNetEvents()
    {
        if (InstanceFinder.ServerManager != null)
        {
            InstanceFinder.ServerManager.OnRemoteConnectionState += OnRemoteConnectionState;
            InstanceFinder.ServerManager.OnServerConnectionState += OnServerConnectionState;
        }

        if (InstanceFinder.ClientManager != null)
        {
            InstanceFinder.ClientManager.OnClientConnectionState += OnClientConnectionState;
        }

        if (InstanceFinder.SceneManager != null)
        {
            InstanceFinder.SceneManager.OnLoadEnd += OnSceneLoadEnd;
        }
    }

    private void OnDisable()
    {
        UnsubscribeFromFishNetEvents();
    }

    private void UnsubscribeFromFishNetEvents()
    {
        if (InstanceFinder.NetworkManager == null) return;

        if (InstanceFinder.ServerManager != null)
        {
            InstanceFinder.ServerManager.OnRemoteConnectionState -= OnRemoteConnectionState;
            InstanceFinder.ServerManager.OnServerConnectionState -= OnServerConnectionState;
        }

        if (InstanceFinder.ClientManager != null)
        {
            InstanceFinder.ClientManager.OnClientConnectionState -= OnClientConnectionState;
        }

        if (InstanceFinder.SceneManager != null)
        {
            InstanceFinder.SceneManager.OnLoadEnd -= OnSceneLoadEnd;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    #endregion

    #region Connection Methods

    /// <summary>
    /// 서버 시작
    /// </summary>
    public bool StartServer()
    {
        if (InstanceFinder.ServerManager == null) return false;

        return InstanceFinder.ServerManager.StartConnection();
    }

    /// <summary>
    /// 클라이언트로 서버에 연결
    /// </summary>
    public bool StartClient(string address = "localhost")
    {
        if (InstanceFinder.ClientManager == null) return false;

        InstanceFinder.ClientManager.StartConnection(address);
        return true;
    }

    /// <summary>
    /// 호스트로 시작 (서버 + 클라이언트)
    /// </summary>
    public bool StartHost()
    {
        if (!StartServer()) return false;
        return StartClient("localhost");
    }

    /// <summary>
    /// 연결 종료
    /// </summary>
    public void StopConnection()
    {
        _ignoreNextClientStopEvent = _ignoreNextClientStopEvent || InstanceFinder.IsClientStarted;

        if (InstanceFinder.ServerManager != null && InstanceFinder.IsServerStarted)
        {
            InstanceFinder.ServerManager.StopConnection(true);
        }

        if (InstanceFinder.ClientManager != null && InstanceFinder.IsClientStarted)
        {
            InstanceFinder.ClientManager.StopConnection();
        }
    }

    /// <summary>
    /// 현재 Fish-Net 연결 종료를 요청하고 종료 상태가 반영될 때까지 대기합니다.
    /// </summary>
    /// <param name="timeoutMs">종료 대기 타임아웃(ms)</param>
    public async Task StopConnectionAsync(int timeoutMs = CONNECTION_STOP_TIMEOUT_MS)
    {
        bool hadServerConnection = InstanceFinder.ServerManager != null && InstanceFinder.IsServerStarted;
        bool hadClientConnection = InstanceFinder.ClientManager != null && InstanceFinder.IsClientStarted;

        StopConnection();

        if (!hadServerConnection && !hadClientConnection)
        {
            return;
        }

        int elapsedMs = 0;
        while (elapsedMs < timeoutMs)
        {
            bool isServerStarted = InstanceFinder.ServerManager != null && InstanceFinder.IsServerStarted;
            bool isClientStarted = InstanceFinder.ClientManager != null && InstanceFinder.IsClientStarted;
            if (!isServerStarted && !isClientStarted)
            {
                return;
            }

            await Task.Delay(CONNECTION_STOP_POLL_INTERVAL_MS);
            elapsedMs += CONNECTION_STOP_POLL_INTERVAL_MS;
        }

        Debug.LogWarning($"[NetworkManager] Fish-Net 연결 종료 대기 시간이 초과되었습니다. ServerStarted={InstanceFinder.IsServerStarted}, ClientStarted={InstanceFinder.IsClientStarted}");
    }

    /// <summary>
    /// <summary>
    /// 게임 서버 시작
    /// </summary>

    /// </summary>
    public async Task<bool> StartGameServer(GameConnectionInfo connectionInfo)
    {
        _currentConnectionInfo = connectionInfo;

        // 현재 연결된 세션이 있다면 종료

        await StopConnectionAsync();

        // 연습장 모드는 Host 모드 (Server + Client)
        bool success;
        if (GameModeCatalog.IsPracticeMode(connectionInfo.GameMode))
        {
            Debug.Log("[NetworkManager] Starting Host mode for Practice Range...");
            success = StartHost();
        }
        else
        {
            // 일반 모드는 Server만 시작
            success = StartServer();
        }

        if (success && IsServer)
        {
            await SpawnGameObjectsAsync();

            if (connectionInfo.IsLocalTest)
            {
                ApplyServerGameModeInfo(connectionInfo);
            }
        }

        return success;
    }

    /// <summary>
    /// <summary>
    /// 게임 서버 참가
    /// </summary>

    /// </summary>
    public async Task<bool> JoinGameServer(GameConnectionInfo connectionInfo)
    {
        _currentConnectionInfo = connectionInfo;

        // 현재 연결된 세션이 있다면 종료

        await StopConnectionAsync();

        FishNet.Managing.NetworkManager fishnetNetworkManager = InstanceFinder.NetworkManager;
        if (fishnetNetworkManager == null || fishnetNetworkManager.ClientManager == null)
        {
            Debug.LogError("[NetworkManager] FishNet NetworkManager 또는 ClientManager를 찾을 수 없습니다.");
            return false;
        }

        if (!GameModeCatalog.IsPracticeMode(connectionInfo.GameMode) &&
            fishnetNetworkManager.TransportManager != null &&
            fishnetNetworkManager.TransportManager.Transport is not FishNet.Transporting.Tugboat.Tugboat &&
            !TransportUtils.SwitchToTugboatTransport(fishnetNetworkManager))
        {
            Debug.LogError("[NetworkManager] 온라인 게임 서버 참가에는 Tugboat Transport가 필요합니다.");
            return false;
        }

        string address = connectionInfo.UseDirectConnection
            ? connectionInfo.DirectServerIP
            : connectionInfo.ServerInfo.ServerAddress;

        if (string.IsNullOrWhiteSpace(address))
        {
            address = "localhost";
        }

        int port = connectionInfo.UseDirectConnection
            ? connectionInfo.DirectServerPort
            : connectionInfo.ServerInfo.Port;

        if (fishnetNetworkManager.TransportManager != null &&
            fishnetNetworkManager.TransportManager.Transport is FishNet.Transporting.Tugboat.Tugboat tugboat)
        {
            tugboat.SetClientAddress(address);

            if (port > 0 && port <= ushort.MaxValue)
            {
                tugboat.SetPort((ushort)port);
            }

            Debug.Log($"[NetworkManager] Tugboat client target set to {tugboat.GetClientAddress()}:{tugboat.GetPort()}");
        }

        bool success = StartClient(address);

        return success;
    }

    /// <summary>
    /// 로컬에 저장된 진행 중 매치 정보로 기존 플레이어 오브젝트에 재접속합니다.
    /// </summary>
    /// <param name="reconnectState">로컬 저장소에서 복원한 재접속 정보입니다.</param>
    /// <returns>서버 접속과 신원 재검증이 모두 성공했는지 여부입니다.</returns>
    public async Task<bool> ReconnectToActiveMatchAsync(ActiveMatchReconnectState reconnectState)
    {
        if (reconnectState == null || !reconnectState.HasRequiredConnectionInfo())
        {
            Debug.LogWarning("[NetworkManager] 재접속 상태가 유효하지 않습니다.");
            return false;
        }

        if (!ServiceLocator.TryGet<IAuthService>(out IAuthService authService) ||
            authService == null ||
            !authService.IsSignedIn)
        {
            Debug.LogWarning("[NetworkManager] 로그인 정보가 없어 매치 재접속을 진행할 수 없습니다.");
            return false;
        }

        if (!string.Equals(
                NormalizeFirebaseUid(authService.UserId),
                NormalizeFirebaseUid(reconnectState.FirebaseUid),
                StringComparison.Ordinal))
        {
            Debug.LogWarning("[NetworkManager] 저장된 재접속 UID와 현재 로그인 UID가 다릅니다.");
            return false;
        }

        GameConnectionInfo connectionInfo = reconnectState.ToConnectionInfo();
        bool previousReconnectJoinState = _isReconnectJoinInProgress;
        _isReconnectJoinInProgress = true;

        try
        {
            Debug.Log($"[NetworkManager] 매치 재접속 시작. Endpoint={reconnectState.ServerIp}:{reconnectState.ServerPort}, Mode={reconnectState.GameMode}");

            bool clientStarted = await JoinGameServer(connectionInfo);
            if (!clientStarted)
            {
                Debug.LogWarning("[NetworkManager] 재접속 Fish-Net 클라이언트 시작 실패");
                return false;
            }

            if (!await WaitForClientStartedAsync(RECONNECT_CLIENT_STARTED_TIMEOUT_MS))
            {
                Debug.LogWarning("[NetworkManager] 재접속 서버 연결 시간 초과");
                await StopConnectionAsync();
                return false;
            }

            GameStateManager gameStateManager = await WaitForGameStateManagerAsync(RECONNECT_GAME_STATE_TIMEOUT_MS);
            if (gameStateManager == null)
            {
                Debug.LogWarning("[NetworkManager] 재접속 중 GameStateManager를 찾지 못했습니다.");
                await StopConnectionAsync();
                return false;
            }

            string idToken = await authService.GetIdTokenAsync(true);
            if (string.IsNullOrWhiteSpace(idToken))
            {
                Debug.LogWarning("[NetworkManager] 재접속용 ID Token을 가져오지 못했습니다.");
                await StopConnectionAsync();
                return false;
            }

            bool isVerified = await gameStateManager.VerifyIdentityOnServerAsync(
                idToken,
                RECONNECT_IDENTITY_VERIFICATION_TIMEOUT_SECONDS);
            if (!isVerified)
            {
                string reason = string.IsNullOrWhiteSpace(gameStateManager.LastIdentityVerificationErrorMessage)
                    ? "신원 재검증 실패"
                    : gameStateManager.LastIdentityVerificationErrorMessage;
                Debug.LogWarning($"[NetworkManager] 매치 재접속 신원 검증 실패: {reason}");
                await StopConnectionAsync();
                return false;
            }

            _currentConnectionInfo = connectionInfo;
            return true;
        }
        finally
        {
            _isReconnectJoinInProgress = previousReconnectJoinState;
        }
    }

    /// <summary>
    /// 로비로 돌아가기
    /// </summary>
    public async Task ReturnToLobby()
    {
        await StopConnectionAsync();

        _spawnedPlayers.Clear();
        _playerIdentities.Clear();
        _uidByConnection.Clear();
        _participantsByUid.Clear();
        _pendingReconnectConnections.Clear();
        _acceptedPlayerConnections.Clear();
        _verifiedPendingGameModeConnections.Clear();
        _pendingPlayerSpawns.Clear();
        _mapManagerSpawned = false;
        _gameStateManager = null;
        _networkMapManager = null;
        _currentConnectionInfo = null;
        _isWaitingForGameStart = false;
        _isGameStarted = false;
        _pendingMapTemplateName = string.Empty;

        await Task.Delay(100);

        if (AppRoot.TryGet(out AppRoot appRoot))
        {
            await appRoot.SceneTransitions.GoToAsync(SceneRouteId.Lobby, SceneTransitionOptions.Default);
        }
        else
        {
            Debug.LogError("[NetworkManager] AppRoot를 찾지 못해 로비 씬으로 전환할 수 없습니다.");
        }
    }

    #endregion

    #region Player Management

    public IReadOnlyDictionary<NetworkConnection, NetworkObject> GetSpawnedPlayers()
    {
        return _spawnedPlayers;
    }

    public NetworkObject GetPlayerNetworkObject(NetworkConnection conn)
    {
        _spawnedPlayers.TryGetValue(conn, out NetworkObject networkObject);
        return networkObject;
    }

    /// <summary>
    /// 연습장처럼 외부 매니저가 직접 스폰한 플레이어를 현재 연결의 플레이어로 등록합니다.
    /// </summary>
    /// <param name="conn">플레이어 소유 연결입니다.</param>
    /// <param name="networkObject">이미 서버에서 스폰된 플레이어 NetworkObject입니다.</param>
    /// <returns>등록에 성공했으면 true를 반환합니다.</returns>
    public bool TryRegisterExternallySpawnedPlayer(NetworkConnection conn, NetworkObject networkObject)
    {
        if (!IsServer || conn == null || !conn.IsValid || networkObject == null)
        {
            return false;
        }

        if (_spawnedPlayers.TryGetValue(conn, out NetworkObject existingObject) &&
            existingObject != null &&
            existingObject != networkObject)
        {
            Debug.LogWarning($"[NetworkManager] 이미 다른 플레이어가 등록된 연결입니다. ClientId={conn.ClientId}");
            return false;
        }

        _pendingPlayerSpawns.Remove(conn);
        _verifiedPendingGameModeConnections.Remove(conn);
        _acceptedPlayerConnections.Add(conn);
        _hasAcceptedSessionClient = true;
        _spawnedPlayers[conn] = networkObject;

        if (_playerIdentities.TryGetValue(conn, out PlayerIdentity identity))
        {
            string firebaseUid = NormalizeFirebaseUid(identity.FirebaseUid);
            if (!string.IsNullOrWhiteSpace(firebaseUid))
            {
                RegisterOrRefreshParticipant(conn, identity, firebaseUid, networkObject);
            }

            ApplyIdentityToPlayerObject(conn, identity);
        }

        Debug.Log($"[NetworkManager] 외부 스폰 플레이어 등록 완료. ClientId={conn.ClientId}, Player={networkObject.name}");
        return true;
    }

    /// <summary>
    /// 서버 검증을 거친 플레이어 신원을 등록합니다.
    /// </summary>
    public void RegisterPlayerIdentity(NetworkConnection conn, PlayerIdentity identity)
    {
        if (conn == null || !conn.IsValid || identity == null)
        {
            return;
        }

        string firebaseUid = NormalizeFirebaseUid(identity.FirebaseUid);
        if (!string.IsNullOrWhiteSpace(firebaseUid) &&
            TryReattachParticipantForIdentity(conn, identity, firebaseUid))
        {
            return;
        }

        _playerIdentities[conn] = identity;
        if (!string.IsNullOrWhiteSpace(firebaseUid))
        {
            _uidByConnection[conn] = firebaseUid;
            RegisterOrRefreshParticipant(conn, identity, firebaseUid);
        }

        ApplyIdentityToPlayerObject(conn, identity);
        Debug.Log($"[NetworkManager] Player identity registered. ClientId={conn.ClientId}, Uid={identity.FirebaseUid}, Guest={identity.IsAnonymous}");
    }

    /// <summary>
    /// 플레이어 신원을 조회합니다.
    /// </summary>
    public bool TryGetPlayerIdentity(NetworkConnection conn, out PlayerIdentity identity)
    {
        if (conn == null)
        {
            identity = null;
            return false;
        }

        return _playerIdentities.TryGetValue(conn, out identity);
    }

    private void ApplyIdentityToPlayerObject(NetworkConnection conn, PlayerIdentity identity)
    {
        if (conn == null || identity == null)
        {
            return;
        }

        if (!_spawnedPlayers.TryGetValue(conn, out NetworkObject playerObject) || playerObject == null)
        {
            return;
        }

        if (!playerObject.TryGetComponent<PlayerIdentityRegistrar>(out PlayerIdentityRegistrar identityRegistrar) ||
            identityRegistrar == null)
        {
            Debug.LogWarning($"[NetworkManager] PlayerIdentityRegistrar를 찾지 못했습니다. ClientId={conn.ClientId}");
            return;
        }

        string displayName = string.IsNullOrWhiteSpace(identity.DisplayName)
            ? string.Empty
            : identity.DisplayName.Trim();
        string guestId = string.IsNullOrWhiteSpace(identity.GuestId)
            ? string.Empty
            : identity.GuestId.Trim();

        identityRegistrar.PlayerDisplayName.Value = displayName;
        identityRegistrar.PlayerGuestId.Value = guestId;

        Debug.Log($"[NetworkManager] Player identity applied to spawned object. ClientId={conn.ClientId}, DisplayName={displayName}");
    }

    /// <summary>
    /// ID Token 검증 후 플레이어 신원을 등록합니다.
    /// </summary>
    public async Task<bool> TryVerifyAndRegisterIdentityAsync(NetworkConnection conn, string idToken)
    {
        IdentityVerificationResult result = await TryVerifyAndRegisterIdentityWithResultAsync(conn, idToken, true);
        return result.IsSuccess;
    }

    /// <summary>
    /// ID Token을 검증하고 플레이어 신원을 등록한 뒤 결과를 반환합니다.
    /// </summary>
    /// <param name="conn">검증할 연결</param>
    /// <param name="idToken">검증할 ID Token</param>
    /// <param name="kickOnFailure">실패 시 연결 강제 종료 여부</param>
    /// <returns>검증 결과</returns>
    public async Task<IdentityVerificationResult> TryVerifyAndRegisterIdentityWithResultAsync(NetworkConnection conn, string idToken, bool kickOnFailure)
    {
        if (conn == null || !conn.IsValid)
        {
            return CreateIdentityVerificationFailureResult(conn, "유효하지 않은 네트워크 연결입니다.", kickOnFailure);
        }

        if (_playerIdentities.TryGetValue(conn, out PlayerIdentity cachedIdentity))
        {
            ApplyIdentityToPlayerObject(conn, cachedIdentity);
            if (!AcceptVerifiedPlayerConnection(conn))
            {
                return CreateIdentityVerificationFailureResult(conn, "세션 정원이 초과되었습니다.", kickOnFailure);
            }

            return new IdentityVerificationResult(true, string.Empty);
        }

        if (IsOfflineIdentityAllowedForCurrentMode())
        {
            if (!TryBuildPracticeFallbackIdentity(idToken, out VerifiedIdentity practiceIdentity) ||
                !IsVerifiedIdentityUsable(practiceIdentity))
            {
                return CreateIdentityVerificationFailureResult(conn, "연습장 오프라인 신원 정보를 만들 수 없습니다.", kickOnFailure);
            }

            string practiceDisplayName = await ResolveRegisteredDisplayNameAsync(practiceIdentity);
            string practiceGuestId = practiceIdentity.IsAnonymous
                ? ResolveGuestId(practiceIdentity.GuestId, practiceIdentity.FirebaseUid)
                : string.Empty;

            PlayerIdentity offlineIdentity = new PlayerIdentity(
                practiceIdentity.FirebaseUid,
                practiceDisplayName,
                practiceGuestId,
                practiceIdentity.IsAnonymous,
                DateTime.UtcNow);

            if (TryCompleteReconnectIdentityVerification(conn, offlineIdentity, kickOnFailure, out IdentityVerificationResult offlineReconnectResult))
            {
                return offlineReconnectResult;
            }

            RegisterPlayerIdentity(conn, offlineIdentity);
            if (!AcceptVerifiedPlayerConnection(conn))
            {
                RemoveIdentityForConnection(conn, true);
                return CreateIdentityVerificationFailureResult(conn, "세션 정원이 초과되었습니다.", kickOnFailure);
            }

            return new IdentityVerificationResult(true, string.Empty);
        }

        VerifiedIdentity verified;
        bool tracksIdentityServiceHealth = false;
        try
        {
            IIdentityVerificationService verificationService = ResolveIdentityVerificationService();
            tracksIdentityServiceHealth = verificationService is BackendIdentityVerificationService;
            verified = await verificationService.VerifyIdTokenAsync(idToken);
        }
        catch (Exception ex)
        {
            if (tracksIdentityServiceHealth)
            {
                RefreshIdentityVerificationSessionStatus(false, $"토큰 검증 예외: {ex.Message}");
            }

            return CreateIdentityVerificationFailureResult(conn, $"토큰 검증 예외: {ex.Message}", kickOnFailure);
        }

        if (!IsVerifiedIdentityUsable(verified) &&
            TryBuildPracticeFallbackIdentity(idToken, out VerifiedIdentity practiceFallback))
        {
            Debug.LogWarning($"[NetworkManager] Practice 모드 fallback 신원 검증 사용. ClientId={conn.ClientId}, Uid={practiceFallback.FirebaseUid}");
            verified = practiceFallback;
        }

        if (!IsVerifiedIdentityUsable(verified))
        {
            string reason = verified?.ErrorMessage ?? "토큰 검증 실패";
            if (tracksIdentityServiceHealth &&
                BackendIdentityVerificationService.IsInfrastructureFailureMessage(reason))
            {
                RefreshIdentityVerificationSessionStatus(false, reason);
            }

            return CreateIdentityVerificationFailureResult(conn, reason, kickOnFailure);
        }

        string displayName = await ResolveRegisteredDisplayNameAsync(verified);
        string guestId = verified.IsAnonymous
            ? ResolveGuestId(verified.GuestId, verified.FirebaseUid)
            : string.Empty;

        PlayerIdentity identity = new PlayerIdentity(
            verified.FirebaseUid,
            displayName,
            guestId,
            verified.IsAnonymous,
            DateTime.UtcNow);

        if (TryCompleteReconnectIdentityVerification(conn, identity, kickOnFailure, out IdentityVerificationResult reconnectResult))
        {
            if (reconnectResult.IsSuccess && tracksIdentityServiceHealth)
            {
                RefreshIdentityVerificationSessionStatus(true, "인증 백엔드 정상");
            }

            return reconnectResult;
        }

        RegisterPlayerIdentity(conn, identity);
        if (!AcceptVerifiedPlayerConnection(conn))
        {
            RemoveIdentityForConnection(conn, true);
            return CreateIdentityVerificationFailureResult(conn, "세션 정원이 초과되었습니다.", kickOnFailure);
        }

        if (tracksIdentityServiceHealth)
        {
            RefreshIdentityVerificationSessionStatus(true, "인증 백엔드 정상");
        }

        return new IdentityVerificationResult(true, string.Empty);
    }

    /// <summary>
    /// 클라이언트 연결 상태 변경 (서버에서 호출)
    /// </summary>
    private void OnRemoteConnectionState(NetworkConnection conn, RemoteConnectionStateArgs args)
    {
        if (args.ConnectionState == RemoteConnectionState.Started)
        {
            OnPlayerJoined(conn);
        }
        else if (args.ConnectionState == RemoteConnectionState.Stopped)
        {
            OnPlayerLeft(conn);
        }
    }

    private void OnPlayerJoined(NetworkConnection conn)
    {
        if (!IsServer) return;

        Debug.Log($"[NetworkManager] Remote connection started. Waiting for identity verification - ClientId: {conn.ClientId}");

        // 신원 검증이 끝나기 전에는 인원 카운트와 스폰 대기열을 갱신하지 않습니다.
        bool isAlreadyTracked =
            _acceptedPlayerConnections.Contains(conn) ||
            _verifiedPendingGameModeConnections.Contains(conn) ||
            _spawnedPlayers.ContainsKey(conn) ||
            _pendingPlayerSpawns.Contains(conn) ||
            _pendingReconnectConnections.Contains(conn);
        if (isAlreadyTracked)
        {
            Debug.LogWarning($"[NetworkManager] Duplicate connection start event ignored - ClientId: {conn.ClientId}");
            return;
        }

        if (IsActiveMatchReconnectable())
        {
            _pendingReconnectConnections.Add(conn);
            RegisterConnectionToLoadedScenes(conn, true);
            StartCoroutine(RegisterConnectionToLoadedScenesRoutine(conn, true));
            Debug.Log($"[NetworkManager] 진행 중 매치 재접속 후보 연결을 등록했습니다. ClientId={conn.ClientId}");
            return;
        }

        Debug.Log($"[NetworkManager] 일반 매치 연결을 신원 검증 전 대기 상태로 유지합니다. ClientId={conn.ClientId}");
    }

    private bool AcceptVerifiedPlayerConnection(NetworkConnection conn)
    {
        if (!IsServer || conn == null || !conn.IsValid)
        {
            return false;
        }

        if (IsActiveMatchReconnectable())
        {
            Debug.Log($"[NetworkManager] 진행 중 매치 연결은 재접속 검증 흐름에서 처리됩니다. ClientId={conn.ClientId}");
            return true;
        }

        bool isAlreadyAccepted =
            _acceptedPlayerConnections.Contains(conn) ||
            _spawnedPlayers.ContainsKey(conn) ||
            _pendingPlayerSpawns.Contains(conn);
        if (isAlreadyAccepted)
        {
            Debug.Log($"[NetworkManager] 이미 참가 확정된 연결입니다. ClientId={conn.ClientId}");
            return true;
        }

        if (ShouldDeferVerifiedConnectionUntilGameMode())
        {
            _verifiedPendingGameModeConnections.Add(conn);
            Debug.Log($"[NetworkManager] 게임모드 확정 전 추가 검증 연결을 대기열에 보관합니다. ClientId={conn.ClientId}, PendingVerified={_verifiedPendingGameModeConnections.Count}");
            return true;
        }

        if (IsAcceptedPlayerCapacityReached())
        {
            Debug.LogWarning($"[NetworkManager] 세션 정원이 초과되어 검증된 연결을 거부합니다. ClientId={conn.ClientId}, Accepted={_acceptedPlayerConnections.Count}, Capacity={ResolveAcceptedPlayerCapacity()}");
            return false;
        }

        _hasAcceptedSessionClient = true;
        _acceptedPlayerConnections.Add(conn);

        Debug.Log($"[NetworkManager] Player identity accepted - ClientId: {conn.ClientId}");

        // GameStateManager에 플레이어 조인 알림 (인원 카운트)
        if (_gameStateManager != null)
        {
            _gameStateManager.OnPlayerJoined();
        }
        else
        {
            Debug.LogWarning("[NetworkManager] GameStateManager not found when player joined!");
        }

        // 대기 목록에 추가 (맵 완료 후 스폰됨)
        _pendingPlayerSpawns.Add(conn);
        Debug.Log($"[NetworkManager] Player {conn.ClientId} added to pending spawns. Total pending: {_pendingPlayerSpawns.Count}");

        StartCoroutine(RegisterConnectionToLoadedScenesForLocalTestRoutine(conn));

        // NetworkMapManager가 존재하면 즉시 스폰 시도, 없다면 맵 로드 후 스폰 대기

        TrySpawnPendingPlayers();
        return true;
    }

    /// <summary>
    /// 게임모드 확정 전 검증만 완료된 연결들을 현재 목표 인원 기준으로 참가 확정합니다.
    /// </summary>
    public void AcceptPendingVerifiedConnectionsAfterGameModeSet()
    {
        if (!IsServer || _verifiedPendingGameModeConnections.Count == 0)
        {
            return;
        }

        NetworkConnection[] pendingConnections = _verifiedPendingGameModeConnections.ToArray();
        _verifiedPendingGameModeConnections.Clear();

        foreach (NetworkConnection pendingConnection in pendingConnections)
        {
            if (pendingConnection == null || !pendingConnection.IsValid)
            {
                continue;
            }

            if (!AcceptVerifiedPlayerConnection(pendingConnection))
            {
                RemoveIdentityForConnection(pendingConnection, true);
                DisconnectRejectedIdentity(pendingConnection, "세션 정원이 초과되었습니다.");
            }
        }
    }

    private bool ShouldDeferVerifiedConnectionUntilGameMode()
    {
        return !IsOfflineMode &&
               _gameStateManager != null &&
               _gameStateManager.TargetPlayerCount.Value <= 0 &&
               _acceptedPlayerConnections.Count > 0;
    }

    private bool IsAcceptedPlayerCapacityReached()
    {
        int capacity = ResolveAcceptedPlayerCapacity();
        int reservedBotSeats = _gameStateManager != null ? _gameStateManager.ReservedBotSeatCount : 0;
        return capacity > 0 && _acceptedPlayerConnections.Count + reservedBotSeats >= capacity;
    }

    private int ResolveAcceptedPlayerCapacity()
    {
        if (_gameStateManager != null && _gameStateManager.TargetPlayerCount.Value > 0)
        {
            return _gameStateManager.TargetPlayerCount.Value;
        }

        return ResolveServerMaxPlayers();
    }

    private void OnPlayerLeft(NetworkConnection conn)
    {
        Debug.Log($"[NetworkManager] OnPlayerLeft - ClientId: {conn.ClientId}");

        if (_spawnedPlayers.TryGetValue(conn, out NetworkObject networkObject))
        {
            if (TrySuspendParticipantForReconnect(conn, networkObject))
            {
                return;
            }

            bool wasAcceptedConnection = _acceptedPlayerConnections.Remove(conn);
            _verifiedPendingGameModeConnections.Remove(conn);
            bool wasAlive = true;
            if (networkObject != null && networkObject.TryGetComponent<PlayerCombat>(out var combat))
            {
                wasAlive = combat.IsAlive;
            }

            _spawnedPlayers.Remove(conn);
            RemoveIdentityForConnection(conn, true);

            if (IsServer && _gameStateManager != null && wasAcceptedConnection)
            {
                _gameStateManager.OnPlayerLeft(wasAlive);
                EndSessionIfNoConnectedSessionClient("all_players_left_after_disconnect");
            }

            // 서버에서 오브젝트 디스폰
            if (networkObject != null && IsServer)
            {
                Debug.Log($"[NetworkManager] Despawning player object: {networkObject.name}");
                InstanceFinder.ServerManager.Despawn(networkObject);
            }
        }
        else if (_pendingPlayerSpawns.Contains(conn))
        {
            bool wasAcceptedConnection = _acceptedPlayerConnections.Remove(conn);
            _verifiedPendingGameModeConnections.Remove(conn);
            _pendingPlayerSpawns.Remove(conn);
            RemoveIdentityForConnection(conn, true);
            Debug.Log($"[NetworkManager] Pending player left - removed from pending list. Remaining pending: {_pendingPlayerSpawns.Count}");

            if (IsServer && _gameStateManager != null && wasAcceptedConnection)
            {
                _gameStateManager.OnPlayerLeft(false);
                EndSessionIfNoConnectedSessionClient("all_players_left_before_game");
            }
        }
        else if (_pendingReconnectConnections.Remove(conn))
        {
            _acceptedPlayerConnections.Remove(conn);
            _verifiedPendingGameModeConnections.Remove(conn);
            RemoveIdentityForConnection(conn, false);
            Debug.Log($"[NetworkManager] 인증 전에 재접속 후보 연결이 종료되었습니다. ClientId={conn.ClientId}");
        }
        else
        {
            _acceptedPlayerConnections.Remove(conn);
            _verifiedPendingGameModeConnections.Remove(conn);
            RemoveIdentityForConnection(conn, false);
            Debug.LogWarning($"[NetworkManager] Leave event for unknown connection ignored - ClientId: {conn.ClientId}");
        }
    }

    private IEnumerator WaitForGameStartAndSpawnPlayers()
    {
        float waitTime = 0f;
        float maxWaitTime = 120f;
        float checkInterval = 0.5f;

        Debug.Log($"[NetworkManager] Waiting for map and game start... (Pending players: {_pendingPlayerSpawns.Count})");

        bool mapReady = false;

        while (waitTime < maxWaitTime)
        {
            mapReady = _networkMapManager != null && _networkMapManager.IsReady();

            if (Mathf.Approximately(waitTime % 5f, 0f))
            {
                bool gameStarted = _gameStateManager != null && _gameStateManager.IsGameStarted;
                Debug.Log($"[NetworkManager] Wait status - MapReady: {mapReady}, GameStarted: {gameStarted}, Elapsed: {waitTime}s");
            }

            if (mapReady)
            {
                Debug.Log("[NetworkManager] Map ready! Spawning all pending players...");
                break;
            }

            waitTime += checkInterval;
            yield return new WaitForSeconds(checkInterval);
        }

        if (!mapReady)
        {
            Debug.LogError($"[NetworkManager] CRITICAL: Map not ready after {maxWaitTime}s! Cannot spawn players!");
            _isWaitingForGameStart = false;
            yield break;
        }

        Debug.Log($"[NetworkManager] Spawning {_pendingPlayerSpawns.Count} pending players...");
        foreach (var pendingConn in _pendingPlayerSpawns.ToArray())
        {
            SpawnPlayer(pendingConn);
        }
        _pendingPlayerSpawns.Clear();
        _gameStateManager?.SpawnReservedBotsIfNeeded();

        _isWaitingForGameStart = false;
    }

    private void SpawnPlayer(NetworkConnection conn)
    {
        if (_spawnedPlayers.ContainsKey(conn)) return;
        if (_playerPrefab == null)
        {
            Debug.LogError("[NetworkManager] Player prefab is not assigned!");
            return;
        }

        Vector3 spawnPosition = GetSpawnPositionForPlayer(conn);
        Quaternion spawnRotation = GetSpawnRotationForPlayer(conn);

        // Fishnet 스폰 - Instantiate 후 Spawn
        GameObject playerInstance = Instantiate(_playerPrefab, spawnPosition, spawnRotation);
        NetworkObject networkPlayerObject = playerInstance.GetComponent<NetworkObject>();
        InstanceFinder.ServerManager.Spawn(networkPlayerObject, conn);

        _spawnedPlayers.Add(conn, networkPlayerObject);
        if (_playerIdentities.TryGetValue(conn, out PlayerIdentity identity))
        {
            string firebaseUid = NormalizeFirebaseUid(identity.FirebaseUid);
            if (!string.IsNullOrWhiteSpace(firebaseUid))
            {
                RegisterOrRefreshParticipant(conn, identity, firebaseUid, networkPlayerObject);
            }

            ApplyIdentityToPlayerObject(conn, identity);
        }

        if (IsServer && _gameStateManager != null)
        {
            _gameStateManager.OnPlayerSpawnedAlive();
        }

        Debug.Log($"[NetworkManager] Player {conn.ClientId} spawned at {spawnPosition}. Total spawned: {_spawnedPlayers.Count}");
    }

    private Vector3 GetSpawnPositionForPlayer(NetworkConnection conn)
    {
        if (_networkMapManager == null || !_networkMapManager.IsReady())
        {
            Debug.LogError($"[NetworkManager] CRITICAL: Map not ready! Returning zero position.");
            return Vector3.zero;
        }

        int playerIndex = _spawnedPlayers.Count;
        Vector3 spawnPos = _networkMapManager.GetPlayerSpawnPosition(playerIndex);
        Debug.Log($"[NetworkManager] Player {conn.ClientId} (index {playerIndex}) spawn position: {spawnPos}");
        return spawnPos;
    }

    private Quaternion GetSpawnRotationForPlayer(NetworkConnection conn)
    {
        if (_networkMapManager == null || !_networkMapManager.IsReady())
        {
            return Quaternion.identity;
        }

        int playerIndex = _spawnedPlayers.Count;
        float rotation = _networkMapManager.GetPlayerSpawnRotation(playerIndex);
        return Quaternion.Euler(0, rotation, 0);
    }

    private bool TryCompleteReconnectIdentityVerification(
        NetworkConnection conn,
        PlayerIdentity identity,
        bool kickOnFailure,
        out IdentityVerificationResult result)
    {
        result = default;
        if (!IsActiveMatchReconnectable())
        {
            return false;
        }

        string firebaseUid = NormalizeFirebaseUid(identity?.FirebaseUid);
        if (string.IsNullOrWhiteSpace(firebaseUid))
        {
            result = CreateIdentityVerificationFailureResult(conn, "재접속 신원 UID가 비어 있습니다.", kickOnFailure);
            return true;
        }

        if (_participantsByUid.TryGetValue(firebaseUid, out ReconnectableParticipant participant) &&
            participant != null &&
            !participant.IsConnected &&
            participant.PlayerObject != null)
        {
            ReattachParticipantToConnection(conn, participant, identity, firebaseUid);
            result = new IdentityVerificationResult(true, string.Empty);
            return true;
        }

        if (_pendingReconnectConnections.Contains(conn))
        {
            result = CreateIdentityVerificationFailureResult(conn, "이미 진행 중인 매치에는 기존 참가자만 재접속할 수 있습니다.", kickOnFailure);
            return true;
        }

        return false;
    }

    private bool TryReattachParticipantForIdentity(NetworkConnection conn, PlayerIdentity identity, string firebaseUid)
    {
        if (!IsActiveMatchReconnectable())
        {
            return false;
        }

        if (!_participantsByUid.TryGetValue(firebaseUid, out ReconnectableParticipant participant) ||
            participant == null ||
            participant.IsConnected ||
            participant.PlayerObject == null)
        {
            return false;
        }

        ReattachParticipantToConnection(conn, participant, identity, firebaseUid);
        return true;
    }

    private void ReattachParticipantToConnection(
        NetworkConnection conn,
        ReconnectableParticipant participant,
        PlayerIdentity identity,
        string firebaseUid)
    {
        if (conn == null || !conn.IsValid || participant == null || participant.PlayerObject == null)
        {
            return;
        }

        NetworkConnection previousConnection = participant.CurrentConnection;
        if (previousConnection != null && previousConnection != conn)
        {
            if (_spawnedPlayers.TryGetValue(previousConnection, out NetworkObject previousObject) &&
                previousObject == participant.PlayerObject)
            {
                _spawnedPlayers.Remove(previousConnection);
            }

            _playerIdentities.Remove(previousConnection);
            _uidByConnection.Remove(previousConnection);
            _acceptedPlayerConnections.Remove(previousConnection);
            _verifiedPendingGameModeConnections.Remove(previousConnection);
        }

        _pendingReconnectConnections.Remove(conn);
        _pendingPlayerSpawns.Remove(conn);
        _acceptedPlayerConnections.Add(conn);
        _verifiedPendingGameModeConnections.Remove(conn);

        RegisterConnectionToLoadedScenes(conn, true);
        StartCoroutine(RegisterConnectionToLoadedScenesRoutine(conn, true));

        _spawnedPlayers[conn] = participant.PlayerObject;
        _playerIdentities[conn] = identity;
        _uidByConnection[conn] = firebaseUid;

        participant.CurrentConnection = conn;
        participant.Identity = identity;
        participant.IsConnected = true;
        participant.DisconnectDeadlineRealtime = 0f;
        participant.DisconnectedAtUtc = default;

        SetPlayerReconnectSuspended(participant.PlayerObject, false);
        if (participant.PlayerObject.IsSpawned)
        {
            participant.PlayerObject.GiveOwnership(conn);
        }

        ApplyIdentityToPlayerObject(conn, identity);
        Debug.Log($"[NetworkManager] 매치 재접속 완료. ClientId={conn.ClientId}, Uid={firebaseUid}");
    }

    private void RegisterOrRefreshParticipant(
        NetworkConnection conn,
        PlayerIdentity identity,
        string firebaseUid,
        NetworkObject playerObject = null)
    {
        if (string.IsNullOrWhiteSpace(firebaseUid))
        {
            return;
        }

        if (!_participantsByUid.TryGetValue(firebaseUid, out ReconnectableParticipant participant) ||
            participant == null)
        {
            participant = new ReconnectableParticipant
            {
                FirebaseUid = firebaseUid
            };
            _participantsByUid[firebaseUid] = participant;
        }

        participant.Identity = identity;
        participant.CurrentConnection = conn;
        participant.IsConnected = true;
        participant.DisconnectDeadlineRealtime = 0f;
        participant.DisconnectedAtUtc = default;

        if (playerObject != null)
        {
            participant.PlayerObject = playerObject;
        }
        else if (conn != null && _spawnedPlayers.TryGetValue(conn, out NetworkObject spawnedObject))
        {
            participant.PlayerObject = spawnedObject;
        }
    }

    private bool TrySuspendParticipantForReconnect(NetworkConnection conn, NetworkObject networkObject)
    {
        if (!IsActiveMatchReconnectable() || networkObject == null)
        {
            return false;
        }

        if (!_uidByConnection.TryGetValue(conn, out string firebaseUid) ||
            string.IsNullOrWhiteSpace(firebaseUid) ||
            !_participantsByUid.TryGetValue(firebaseUid, out ReconnectableParticipant participant) ||
            participant == null)
        {
            return false;
        }

        participant.CurrentConnection = conn;
        participant.PlayerObject = networkObject;
        participant.IsConnected = false;
        participant.DisconnectedAtUtc = DateTime.UtcNow;
        participant.DisconnectDeadlineRealtime = Time.realtimeSinceStartup + RECONNECT_PARTICIPANT_RETENTION_SECONDS;

        SetPlayerReconnectSuspended(networkObject, true);
        Debug.Log($"[NetworkManager] 플레이어 이탈을 재접속 대기 상태로 보존합니다. ClientId={conn.ClientId}, Uid={firebaseUid}, Retention={RECONNECT_PARTICIPANT_RETENTION_SECONDS}s");

        EndSessionIfNoConnectedSessionClient("all_players_left_after_disconnect", conn);

        return true;
    }

    private void EndSessionIfNoConnectedSessionClient(string reason, NetworkConnection excludedConnection = null)
    {
        if (!IsServer || _isEmptySessionShutdownRequested)
        {
            return;
        }

        if (HasStartedRemoteClient(excludedConnection))
        {
            return;
        }

        if (ShouldKeepSessionAliveForReconnect())
        {
            Debug.Log($"[NetworkManager] 모든 클라이언트 연결이 끊겼지만 재접속 보존 대상이 있어 세션 종료를 보류합니다. Reason={reason}, PendingReconnect={CountDisconnectedReconnectableParticipants()}");
            return;
        }

        _isEmptySessionShutdownRequested = true;
        Debug.Log($"[NetworkManager] 실제 Fish-Net 연결 클라이언트가 더 이상 없어 세션을 즉시 종료합니다. Reason={reason}");

        if (_gameStateManager != null)
        {
            _gameStateManager.EndSessionBecauseAllPlayersLeft(reason);
            return;
        }

        _ = StopConnectionAsync();
    }

    private bool HasStartedRemoteClient(NetworkConnection excludedConnection = null)
    {
        if (InstanceFinder.ServerManager == null)
        {
            return false;
        }

        foreach (NetworkConnection connection in InstanceFinder.ServerManager.Clients.Values)
        {
            if (connection != null && !IsSameConnection(connection, excludedConnection))
            {
                return true;
            }
        }

        return false;
    }

    private void ShutdownEmptySessionIfNeeded()
    {
        if (!IsServer ||
            IsOfflineMode ||
            !_hasAcceptedSessionClient ||
            _isEmptySessionShutdownRequested ||
            Time.unscaledTime < _nextEmptySessionShutdownCheckTime)
        {
            return;
        }

        _nextEmptySessionShutdownCheckTime = Time.unscaledTime + EMPTY_SESSION_SHUTDOWN_CHECK_INTERVAL_SECONDS;
        if (HasStartedRemoteClient())
        {
            return;
        }

        if (ShouldKeepSessionAliveForReconnect())
        {
            return;
        }

        EndSessionIfNoConnectedSessionClient("all_clients_disconnected_watchdog");
    }

    private bool ShouldKeepSessionAliveForReconnect()
    {
        return IsActiveMatchReconnectable() && CountDisconnectedReconnectableParticipants() > 0;
    }

    private int CountDisconnectedReconnectableParticipants()
    {
        int count = 0;
        foreach (ReconnectableParticipant participant in _participantsByUid.Values)
        {
            if (participant == null || participant.IsConnected || participant.DisconnectDeadlineRealtime <= 0f)
            {
                continue;
            }

            if (Time.realtimeSinceStartup < participant.DisconnectDeadlineRealtime)
            {
                count++;
            }
        }

        return count;
    }

    private static bool IsSameConnection(NetworkConnection first, NetworkConnection second)
    {
        if (first == null || second == null)
        {
            return false;
        }

        return first.ClientId == second.ClientId;
    }

    private void CleanupExpiredReconnectableParticipants()
    {
        if (!IsServer || Time.realtimeSinceStartup < _nextReconnectParticipantCleanupTime)
        {
            return;
        }

        _nextReconnectParticipantCleanupTime = Time.realtimeSinceStartup + RECONNECT_PARTICIPANT_CLEANUP_INTERVAL_SECONDS;
        if (_participantsByUid.Count == 0)
        {
            return;
        }

        List<ReconnectableParticipant> expiredParticipants = null;
        foreach (ReconnectableParticipant participant in _participantsByUid.Values)
        {
            if (participant == null || participant.IsConnected || participant.DisconnectDeadlineRealtime <= 0f)
            {
                continue;
            }

            if (Time.realtimeSinceStartup < participant.DisconnectDeadlineRealtime)
            {
                continue;
            }

            expiredParticipants ??= new List<ReconnectableParticipant>();
            expiredParticipants.Add(participant);
        }

        if (expiredParticipants == null)
        {
            return;
        }

        foreach (ReconnectableParticipant participant in expiredParticipants)
        {
            RemoveReconnectableParticipant(participant, "재접속 대기 시간 초과");
        }
    }

    private void RemoveReconnectableParticipant(ReconnectableParticipant participant, string reason)
    {
        if (participant == null)
        {
            return;
        }

        NetworkConnection connection = participant.CurrentConnection;
        NetworkObject playerObject = participant.PlayerObject;
        bool wasAlive = false;
        if (playerObject != null && playerObject.TryGetComponent<PlayerCombat>(out PlayerCombat combat))
        {
            wasAlive = combat.IsAlive;
        }

        if (connection != null)
        {
            if (_spawnedPlayers.TryGetValue(connection, out NetworkObject trackedObject) && trackedObject == playerObject)
            {
                _spawnedPlayers.Remove(connection);
            }

            _acceptedPlayerConnections.Remove(connection);
            _verifiedPendingGameModeConnections.Remove(connection);
            RemoveIdentityForConnection(connection, false);
        }

        if (!string.IsNullOrWhiteSpace(participant.FirebaseUid))
        {
            _participantsByUid.Remove(participant.FirebaseUid);
        }

        if (IsServer && _gameStateManager != null)
        {
            _gameStateManager.OnPlayerLeft(wasAlive);
        }

        if (playerObject != null && playerObject.IsSpawned && InstanceFinder.ServerManager != null)
        {
            Debug.Log($"[NetworkManager] 재접속 대기 플레이어 제거. Reason={reason}, Uid={participant.FirebaseUid}");
            InstanceFinder.ServerManager.Despawn(playerObject);
        }
    }

    private static void SetPlayerReconnectSuspended(NetworkObject networkObject, bool isSuspended)
    {
        if (networkObject == null)
        {
            return;
        }

        if (networkObject.TryGetComponent<PlayerController>(out PlayerController playerController))
        {
            playerController.SetExternalMovementLocked(isSuspended);
        }
    }

    private void RemoveIdentityForConnection(NetworkConnection conn, bool removeParticipant)
    {
        if (conn == null)
        {
            return;
        }

        _playerIdentities.Remove(conn);
        if (!_uidByConnection.TryGetValue(conn, out string firebaseUid))
        {
            return;
        }

        _uidByConnection.Remove(conn);
        if (removeParticipant && !string.IsNullOrWhiteSpace(firebaseUid))
        {
            _participantsByUid.Remove(firebaseUid);
        }
    }

    private bool IsActiveMatchReconnectable()
    {
        bool isMatchRuntimeActive = _gameStateManager != null &&
                                    (_gameStateManager.IsGameStarted ||
                                     _gameStateManager.CurrentGameState.Value == GameState.Countdown);

        return IsServer &&
               !IsOfflineMode &&
               isMatchRuntimeActive &&
               !_gameStateManager.IsGameEnded;
    }

    private static string NormalizeFirebaseUid(string firebaseUid)
    {
        return string.IsNullOrWhiteSpace(firebaseUid) ? string.Empty : firebaseUid.Trim();
    }

    #endregion

    #region Server/Client State Callbacks

    private void OnServerConnectionState(ServerConnectionStateArgs args)
    {
        Debug.Log($"[NetworkManager] Server connection state: {args.ConnectionState}");

        if (args.ConnectionState == LocalConnectionState.Started)
        {
            Debug.Log("[NetworkManager] Server started successfully");

            _hasAcceptedSessionClient = false;
            _isEmptySessionShutdownRequested = false;
            _nextEmptySessionShutdownCheckTime = 0f;
            _acceptedPlayerConnections.Clear();
            _verifiedPendingGameModeConnections.Clear();

            // 서버 시작 시 GameStateManager만 스폰 (인원 대기용)
            // NetworkMapManager는 GamePlay 씬 진입 시 스폰됨
            _ = SpawnGameStateManagerAsync();

            // Unity Sessions 등록은 UGS/백엔드가 일시 지연되어도 재시도합니다.
            BeginServerSessionRegistration();
        }
        else if (args.ConnectionState == LocalConnectionState.Stopped)
        {
            Debug.Log("[NetworkManager] Server stopped");

            // Unity Lobby에서 서버 제거
            _serverSessionRegistrationGeneration++;
            _ = RemoveLobbyForServer();
        }
    }

    #region Unity Session Management

    /// <summary>
    /// 서버 시작 시 Unity Session 등록 재시도를 시작합니다.
    /// </summary>
    private void BeginServerSessionRegistration()
    {
        if (_isServerSessionRegistrationRunning)
        {
            Debug.Log("[NetworkManager] 기존 서버 세션 등록 재시도 루프를 새 세대로 교체합니다.");
        }

        int generation = ++_serverSessionRegistrationGeneration;
        _ = RegisterServerSessionWithRetryAsync(generation);
    }

    /// <summary>
    /// UGS/백엔드 일시 지연에 대비해 Unity Session 등록을 재시도합니다.
    /// </summary>
    private async Task RegisterServerSessionWithRetryAsync(int generation)
    {
        _isServerSessionRegistrationRunning = true;

        try
        {
            for (int attempt = 1; attempt <= SERVER_SESSION_CREATE_MAX_ATTEMPTS; attempt++)
            {
                if (generation != _serverSessionRegistrationGeneration || !InstanceFinder.IsServerStarted)
                {
                    Debug.Log("[NetworkManager] 서버 세션 등록 재시도 루프를 중단합니다. 서버가 중지되었거나 새 세대가 시작되었습니다.");
                    return;
                }

                if (UnityLobbyManager.Instance != null && UnityLobbyManager.Instance.IsInSession)
                {
                    Debug.Log("[NetworkManager] 이미 Unity Session에 등록되어 있습니다.");
                    return;
                }

                bool isCreated = await TryCreateLobbyForServerAsync(attempt);
                if (isCreated)
                {
                    return;
                }

                await Task.Delay(SERVER_SESSION_CREATE_RETRY_DELAY_MS);
            }

            Debug.LogError($"[NetworkManager] Unity Session 등록 실패: 최대 {SERVER_SESSION_CREATE_MAX_ATTEMPTS}회 재시도 후 포기합니다.");
        }
        finally
        {
            if (generation == _serverSessionRegistrationGeneration)
            {
                _isServerSessionRegistrationRunning = false;
            }
        }
    }

    /// <summary>
    /// 서버 시작 시 Unity Session 생성을 1회 시도합니다.
    /// </summary>
    private async Task<bool> TryCreateLobbyForServerAsync(int attempt)
    {
        // 연습장/로컬 테스트는 Unity Sessions 등록을 건너뜁니다.
        if (_currentConnectionInfo.HasValue &&
            (GameModeCatalog.IsPracticeMode(_currentConnectionInfo.Value.GameMode) ||
             _currentConnectionInfo.Value.IsLocalTest))
        {
            Debug.Log("[NetworkManager] Offline/local test mode detected. Skipping Unity Sessions registration.");
            return true;
        }

        if (UnityLobbyManager.Instance == null)
        {
            Debug.LogWarning($"[NetworkManager] UnityLobbyManager not found. Session will not be created. Attempt={attempt}");
            return false;
        }

        try
        {
            BackendIdentityVerificationService.ServiceHealthInfo identityHealth =
                await GetIdentityVerificationServiceHealthAsync();

            if (identityHealth.IsReady)
            {
                Debug.Log($"[NetworkManager] 인증 백엔드 준비 완료. Endpoint={identityHealth.Endpoint}");
            }
            else
            {
                Debug.LogWarning($"[NetworkManager] 인증 백엔드 준비 안 됨. Status={identityHealth.StatusMessage}, Endpoint={identityHealth.Endpoint}");
            }

            string serverIp = GetServerIp();
            int serverPort = GetServerPort();
            string sessionName = $"Game_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{serverPort}";
            string gameMode = string.Empty;
            int maxPlayers = ResolveServerMaxPlayers();

            var session = await UnityLobbyManager.Instance.CreateSession(
                sessionName,
                maxPlayers,
                serverIp,
                serverPort,
                gameMode,
                identityHealth.IsReady,
                identityHealth.StatusMessage);

            if (session == null)
            {
                Debug.LogWarning($"[NetworkManager] Unity Session 생성 결과가 null입니다. Attempt={attempt}");
                return false;
            }

            Debug.Log($"[NetworkManager] Session created: {session.SessionName} (IP: {session.ServerIp}:{session.ServerPort}, RoomCode: {session.RoomCode})");
            Debug.Log($"[SESSION_STATUS] ADVERTISED port={serverPort} ip={serverIp} session={session.SessionId} roomCode={session.RoomCode}");
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError($"[NetworkManager] Failed to create session. Attempt={attempt}, Error={ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// 서버 종료 시 Unity Session 삭제
    /// </summary>
    private async Task RemoveLobbyForServer()
    {
        if (UnityLobbyManager.Instance != null && UnityLobbyManager.Instance.IsInSession)
        {
            await UnityLobbyManager.Instance.LeaveSession();
            Debug.Log("[NetworkManager] Session removed");
        }
    }

    private int ResolveServerMaxPlayers()
    {
        if (!_currentConnectionInfo.HasValue)
        {
            return 8;
        }

        int fallbackMaxPlayers = _currentConnectionInfo.Value.MaxPlayers > 0
            ? _currentConnectionInfo.Value.MaxPlayers
            : 8;
        return GameModeCatalog.GetMaxPlayers(_currentConnectionInfo.Value.GameMode, fallbackMaxPlayers);
    }

    private string GetServerIp()
    {
        string publicIp = ResolveCommandLineValue("--public-ip=");
        if (!string.IsNullOrWhiteSpace(publicIp))
        {
            ServerRuntimeInfo.SetPublicIp(publicIp);
            Debug.Log($"[NetworkManager] Using Public IP from args: {publicIp}");
            return publicIp;
        }

        publicIp = Environment.GetEnvironmentVariable(PROJECTVOID_PUBLIC_IP_ENV_KEY)?.Trim();
        if (!string.IsNullOrWhiteSpace(publicIp))
        {
            ServerRuntimeInfo.SetPublicIp(publicIp);
            Debug.Log($"[NetworkManager] Using Public IP from environment: {publicIp}");
            return publicIp;
        }

        if (!string.IsNullOrWhiteSpace(ServerRuntimeInfo.PublicIp))
        {
            Debug.Log($"[NetworkManager] Using Public IP from runtime info: {ServerRuntimeInfo.PublicIp}");
            return ServerRuntimeInfo.PublicIp;
        }

        string bindIp = ResolveCommandLineValue("--ip=");
        if (string.IsNullOrWhiteSpace(bindIp))
        {
            bindIp = ServerRuntimeInfo.ServerIp;
        }

        if (!string.IsNullOrWhiteSpace(bindIp) && bindIp != "0.0.0.0")
        {
            Debug.Log($"[NetworkManager] Using Bind IP for advertisement: {bindIp}");
            return bindIp;
        }

        if (IsDedicatedServerRuntime())
        {
            throw new InvalidOperationException("운영 서버에서 PROJECTVOID_PUBLIC_IP 또는 --public-ip가 없어 Unity Session 광고를 중단합니다.");
        }

        Debug.LogError("[NetworkManager] PROJECTVOID_PUBLIC_IP 또는 --public-ip가 없어 127.0.0.1로 세션을 광고합니다. 외부 매칭 서버에서는 반드시 공인 IP를 설정하세요.");
        return "127.0.0.1";
    }

    private static bool IsDedicatedServerRuntime()
    {
        return Application.isBatchMode;
    }

    private int GetServerPort()
    {
        string portText = ResolveCommandLineValue("--public-port=");
        if (int.TryParse(portText, out int publicPort) && publicPort > 0)
        {
            Debug.Log($"[NetworkManager] Using Public Port from args: {publicPort}");
            return publicPort;
        }

        portText = Environment.GetEnvironmentVariable(PROJECTVOID_PUBLIC_PORT_ENV_KEY)?.Trim();
        if (int.TryParse(portText, out publicPort) && publicPort > 0)
        {
            Debug.Log($"[NetworkManager] Using Public Port from environment: {publicPort}");
            return publicPort;
        }

        if (ServerRuntimeInfo.ServerPort > 0)
        {
            return ServerRuntimeInfo.ServerPort;
        }

        portText = Environment.GetEnvironmentVariable(UNITY_SERVER_PORT_ENV_KEY)?.Trim();
        if (int.TryParse(portText, out int envPort) && envPort > 0)
        {
            return envPort;
        }

        portText = Environment.GetEnvironmentVariable(PROJECTVOID_SERVER_PORT_ENV_KEY)?.Trim();
        if (int.TryParse(portText, out envPort) && envPort > 0)
        {
            return envPort;
        }

        if (InstanceFinder.NetworkManager?.TransportManager?.Transport is FishNet.Transporting.Tugboat.Tugboat tugboat)
        {
            return tugboat.GetPort();
        }

        return 7777;
    }

    private static string ResolveCommandLineValue(string prefix)
    {
        string[] args = Environment.GetCommandLineArgs();
        foreach (string arg in args)
        {
            if (arg.StartsWith(prefix, StringComparison.Ordinal))
            {
                return arg.Substring(prefix.Length).Trim();
            }
        }

        return string.Empty;
    }

    #endregion

    private void OnClientConnectionState(ClientConnectionStateArgs args)
    {
        Debug.Log($"[NetworkManager] Client connection state: {args.ConnectionState}");

        if (args.ConnectionState == LocalConnectionState.Started)
        {
            _ignoreNextClientStopEvent = false;
            _isHandlingUnexpectedClientDisconnect = false;
            Debug.Log("[NetworkManager] Connected to server");

            // 클라이언트: 게임 모드 정보 전송
            if (_currentConnectionInfo.HasValue)
            {
                GameConnectionInfo connectionInfo = _currentConnectionInfo.Value;
                if (_isReconnectJoinInProgress)
                {
                    Debug.Log("[NetworkManager] 재접속 경로에서는 기존 매치의 게임모드 설정을 변경하지 않습니다.");
                    return;
                }

                if (connectionInfo.IsLocalTest)
                {
                    if (IsServer)
                    {
                        ApplyServerGameModeInfo(connectionInfo);
                    }
                    else
                    {
                        Debug.Log("[NetworkManager] 로컬 테스트 Client는 게임모드 설정 RPC를 보내지 않습니다. Host 서버의 설정을 사용합니다.");
                    }

                    return;
                }

                if (GameModeCatalog.IsPracticeMode(connectionInfo.GameMode))
                {
                    return;
                }

                Debug.Log("[NetworkManager] 일반 매치 Client는 신원 검증 완료 후 게임모드 설정 RPC를 전송합니다.");
            }
        }
        else if (args.ConnectionState == LocalConnectionState.Stopped)
        {
            if (_ignoreNextClientStopEvent)
            {
                _ignoreNextClientStopEvent = false;
                Debug.Log("[NetworkManager] Intentional disconnect acknowledged");
                return;
            }

            Debug.Log("[NetworkManager] Disconnected from server");

            if (!IsOfflineMode)
            {
                HandleUnexpectedClientDisconnect();
            }
        }
    }

    private async void HandleUnexpectedClientDisconnect()
    {
        if (_isHandlingUnexpectedClientDisconnect)
        {
            return;
        }

        string activeSceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        if (string.Equals(activeSceneName, _lobbySceneName, StringComparison.Ordinal) ||
            string.Equals(activeSceneName, MATCHMAKING_SCENE_NAME, StringComparison.Ordinal))
        {
            return;
        }

        _isHandlingUnexpectedClientDisconnect = true;

        try
        {
            TryEnsureActiveMatchReconnectStateSaved(true);

            if (await TryReconnectWithinTransientGraceAsync())
            {
                return;
            }

            MatchmakingManager.QueueLobbyRestrictionMessage(UNEXPECTED_DISCONNECT_RETURN_MESSAGE);

            if (AppRoot.TryGet(out AppRoot appRoot))
            {
                appRoot.LoadingScreen.HideImmediate();
            }

            if (GameStartCountdownView.TryGetSceneView(out GameStartCountdownView countdownView))
            {
                countdownView.HideImmediate();
            }

            await ReturnToLobby();
        }
        catch (Exception ex)
        {
            Debug.LogError($"[NetworkManager] 예기치 않은 연결 종료 처리 실패: {ex.Message}");
        }
        finally
        {
            _isHandlingUnexpectedClientDisconnect = false;
        }
    }

    private async Task<bool> TryReconnectWithinTransientGraceAsync()
    {
        float deadline = Time.realtimeSinceStartup + CLIENT_TRANSIENT_RECONNECT_GRACE_SECONDS;
        int attempt = 0;

        while (Time.realtimeSinceStartup < deadline)
        {
            attempt++;
            TryEnsureActiveMatchReconnectStateSaved(true);

            if (AutoReconnectManager.HasPendingStartedMatchForCurrentUser(ignoreTemporarySuppression: true))
            {
                Debug.Log($"[NetworkManager] 예기치 않은 연결 종료 감지: 자동 재접속 시도 {attempt}회차");
                bool reconnected = await AutoReconnectManager.TryAutoReconnectAsync(
                    $"NetworkManager.TransientReconnect.Attempt{attempt}",
                    ignoreTemporarySuppression: true,
                    suppressOnFailure: false);
                if (reconnected)
                {
                    Debug.Log($"[NetworkManager] 일시 끊김 자동 재접속 성공. Attempt={attempt}");
                    return true;
                }
            }
            else
            {
                Debug.LogWarning($"[NetworkManager] 재접속 가능한 진행 중 매치 정보가 아직 없습니다. Attempt={attempt}");
            }

            float remainingSeconds = deadline - Time.realtimeSinceStartup;
            if (remainingSeconds <= 0f)
            {
                break;
            }

            Debug.LogWarning($"[NetworkManager] 자동 재접속 실패. {Mathf.CeilToInt(remainingSeconds)}초 동안 추가 재시도합니다.");
            await Task.Delay(CLIENT_TRANSIENT_RECONNECT_RETRY_DELAY_MS);
        }

        Debug.LogWarning("[NetworkManager] 일시 끊김 재접속 유예 시간이 만료되어 로비 복귀를 진행합니다.");
        return false;
    }

    private bool TryEnsureActiveMatchReconnectStateSaved(bool isGameStarted)
    {
        if (!_currentConnectionInfo.HasValue)
        {
            return false;
        }

        GameConnectionInfo connectionInfo = _currentConnectionInfo.Value;
        if (GameModeCatalog.IsPracticeMode(connectionInfo.GameMode))
        {
            return false;
        }

        if (!ServiceLocator.TryGet<IAuthService>(out IAuthService authService) ||
            authService == null ||
            !authService.IsSignedIn ||
            string.IsNullOrWhiteSpace(authService.UserId))
        {
            return false;
        }

        ActiveMatchReconnectStore.SaveFromConnectionInfo(connectionInfo, authService.UserId, isGameStarted);
        return true;
    }

    /// <summary>
    /// 현재 연결 정보의 게임모드 설정을 신원 검증 완료 이후 서버에 전송합니다.
    /// </summary>
    public void SendGameModeInfoAfterIdentityVerified()
    {
        if (!_currentConnectionInfo.HasValue)
        {
            Debug.LogWarning("[NetworkManager] 게임모드 정보를 전송할 연결 정보가 없습니다.");
            return;
        }

        GameConnectionInfo connectionInfo = _currentConnectionInfo.Value;
        if (_isReconnectJoinInProgress)
        {
            Debug.Log("[NetworkManager] 재접속 경로에서는 기존 매치의 게임모드 설정을 변경하지 않습니다.");
            return;
        }

        if (connectionInfo.IsLocalTest)
        {
            if (IsServer)
            {
                ApplyServerGameModeInfo(connectionInfo);
            }

            return;
        }

        if (GameModeCatalog.IsPracticeMode(connectionInfo.GameMode))
        {
            return;
        }

        StartCoroutine(WaitForGameStateManagerAndSendGameMode(
            connectionInfo.GameMode,
            connectionInfo.MaxPlayers,
            connectionInfo.CustomSettings));
    }

    private IEnumerator WaitForGameStateManagerAndSendGameMode(GameMode gameMode, int targetPlayers, CustomRoomSettings customSettings)
    {
        float waitTime = 0f;
        float maxWaitTime = 10f;
        float checkInterval = 0.1f;

        while (waitTime < maxWaitTime)
        {
            if (GameStateManager.Instance != null)
            {
                int customGameTimeSeconds = customSettings.IsEnabled ? customSettings.GameTimeSeconds : 0;
                string customMapTemplateName = customSettings.IsEnabled ? customSettings.MapTemplateName : string.Empty;
                int customBotCount = customSettings.IsEnabled ? customSettings.BotCount : 0;

                if (gameMode != GameMode.Custom)
                {
                    customGameTimeSeconds = 0;
                    customMapTemplateName = string.Empty;
                    customBotCount = 0;
                }

                Debug.Log($"[NetworkManager] GameStateManager found. Sending game mode info - GameMode: {gameMode}, TargetPlayers: {targetPlayers}, CustomTime: {customGameTimeSeconds}, CustomMap: {customMapTemplateName}, Bots: {customBotCount}");
                GameStateManager.Instance.RPC_SetGameModeInfoWithBots((int)gameMode, targetPlayers, customGameTimeSeconds, customMapTemplateName, customBotCount);
                yield break;
            }

            waitTime += checkInterval;
            yield return new WaitForSeconds(checkInterval);
        }

        Debug.LogWarning("[NetworkManager] Timeout waiting for GameStateManager!");
    }

    private void ApplyServerGameModeInfo(GameConnectionInfo connectionInfo)
    {
        if (!IsServer)
        {
            return;
        }

        GameStateManager gameStateManager = _gameStateManager != null
            ? _gameStateManager
            : GameStateManager.Instance;

        if (gameStateManager == null)
        {
            Debug.LogWarning("[NetworkManager] 서버 게임모드 정보를 적용할 GameStateManager를 찾지 못했습니다.");
            return;
        }

        if (gameStateManager.TargetPlayerCount.Value > 0)
        {
            return;
        }

        CustomRoomSettings customSettings = connectionInfo.CustomSettings;
        int customGameTimeSeconds = customSettings.IsEnabled ? customSettings.GameTimeSeconds : 0;
        string customMapTemplateName = customSettings.IsEnabled ? customSettings.MapTemplateName : string.Empty;
        int customBotCount = customSettings.IsEnabled ? customSettings.BotCount : 0;

        if (connectionInfo.GameMode != GameMode.Custom)
        {
            customGameTimeSeconds = 0;
            customMapTemplateName = string.Empty;
            customBotCount = 0;
        }

        Debug.Log($"[NetworkManager] 서버 권한으로 게임모드 정보를 적용합니다. GameMode={connectionInfo.GameMode}, TargetPlayers={connectionInfo.MaxPlayers}, CustomTime={customGameTimeSeconds}, CustomMap={customMapTemplateName}, Bots={customBotCount}");
        gameStateManager.ApplyGameModeInfoFromServer(
            connectionInfo.GameMode,
            connectionInfo.MaxPlayers,
            customGameTimeSeconds,
            customMapTemplateName,
            customBotCount);
    }

    #endregion

    #region Scene Management

    private void OnSceneLoadEnd(SceneLoadEndEventArgs args)
    {
        string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        Debug.Log($"[NetworkManager] OnSceneLoadEnd - Scene: {sceneName}, IsServer: {IsServer}");

        if (sceneName == "GamePlay")
        {
            TryEnsureActiveMatchReconnectStateSaved(true);
        }

        if (!IsServer) return;

        // GamePlay 씬에서만 NetworkMapManager 스폰 및 맵 생성
        if (sceneName == "GamePlay")
        {
            if (IsOfflineMode)
            {
                Debug.Log("[NetworkManager] Offline mode detected - PracticeModeManager가 맵 초기화를 담당합니다.");
                return;
            }

            Debug.Log("[NetworkManager] GamePlay scene loaded - Spawning NetworkMapManager and initializing map");
            _ = SpawnNetworkMapManagerAndInitAsync();
        }
    }

    public void SetPendingMapInit(GameMode gameMode, int playerCount, string mapTemplateName = "")
    {
        _pendingGameMode = gameMode;
        _pendingPlayerCount = playerCount;
        _pendingMapTemplateName = string.IsNullOrWhiteSpace(mapTemplateName) ? string.Empty : mapTemplateName.Trim();
        _hasPendingMapInit = true;
        Debug.Log($"[NetworkManager] Pending map init set: Mode={gameMode}, Players={playerCount}, MapTemplate={_pendingMapTemplateName}");

        // 즉시 맵 초기화 시도 (NetworkMapManager가 이미 스폰되어 있으면 바로 생성)
        InitializePendingMap();
    }

    private void InitializePendingMap()
    {
        if (!_hasPendingMapInit) return;

        if (_networkMapManager != null && !_networkMapManager.IsReady())
        {
            Debug.Log($"[NetworkManager] Initializing map: Mode={_pendingGameMode}, Players={_pendingPlayerCount}, MapTemplate={_pendingMapTemplateName}");
            _networkMapManager.InitializeMap(_pendingGameMode, _pendingPlayerCount, _pendingMapTemplateName);
            _hasPendingMapInit = false;
            _pendingMapTemplateName = string.Empty;
        }
    }

    #endregion

    #region Manager Spawning

    public void EnsureSessionManagers()
    {
        _ = EnsureSessionManagersAsync();
    }

    private async Task EnsureSessionManagersAndInitMapAsync()
    {
        if (!IsServer) return;

        await SpawnGameObjectsAsync();

        if (_hasPendingMapInit)
        {
            Debug.Log("[NetworkManager] Managers spawned, now initializing pending map...");
            InitializePendingMap();
        }
    }

    public async Task EnsureSessionManagersAsync()
    {
        if (!IsServer) return;
        await SpawnGameObjectsAsync();
    }

    private async Task SpawnGameObjectsAsync()
    {
        await SpawnGameStateManagerAsync();
        await SpawnNetworkMapManagerAndInitAsync();
    }

    /// <summary>
    /// GameStateManager만 스폰 (서버 시작 시 호출)
    /// </summary>
    private async Task SpawnGameStateManagerAsync()
    {
        if (!IsServer) return;

        // Skip spawning in Offline/Practice mode (PracticeModeManager handles it)
        if (IsOfflineMode)
        {
            Debug.Log("[NetworkManager] Info: Skipping GameStateManager spawn in Offline Mode.");
            return;
        }

        if (_gameStateManager != null)
        {
            Debug.Log("[NetworkManager] GameStateManager already spawned, skipping");
            return;
        }

        if (_gameStateManagerPrefab == null)
        {
            Debug.LogError("[NetworkManager] GameStateManagerPrefab is not assigned!");
            return;
        }

        try
        {
            Debug.Log("[NetworkManager] Spawning GameStateManager...");
            GameObject gameStateManagerGO = Instantiate(_gameStateManagerPrefab, Vector3.zero, Quaternion.identity);
            NetworkObject gameStateManagerObj = gameStateManagerGO.GetComponent<NetworkObject>();
            InstanceFinder.ServerManager.Spawn(gameStateManagerObj);

            _gameStateManager = gameStateManagerObj.GetComponent<GameStateManager>();
            Debug.Log("[NetworkManager] GameStateManager spawned successfully.");

            await Task.Delay(100);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[NetworkManager] Failed to spawn GameStateManager: {ex.Message}");
        }
    }

    /// <summary>
    /// NetworkMapManager 스폰 및 맵 초기화 (GamePlay 씬 진입 시 호출)
    /// </summary>
    private async Task SpawnNetworkMapManagerAndInitAsync()
    {
        if (!IsServer) return;

        if (_networkMapManager != null)
        {
            Debug.Log("[NetworkManager] NetworkMapManager already spawned, skipping");
            InitializePendingMap();
            // 맵이 이미 준비되었고 대기 중인 플레이어가 있다면 즉시 스폰을 시작합니다.

            TrySpawnPendingPlayers();
            return;
        }

        if (_mapManagerPrefab == null)
        {
            Debug.LogError("[NetworkManager] MapManagerPrefab is not assigned!");
            return;
        }

        try
        {
            Debug.Log("[NetworkManager] Spawning NetworkMapManager...");
            GameObject mapManagerGO = Instantiate(_mapManagerPrefab, Vector3.zero, Quaternion.identity);
            NetworkObject mapManagerObj = mapManagerGO.GetComponent<NetworkObject>();
            InstanceFinder.ServerManager.Spawn(mapManagerObj);

            _mapManagerSpawned = true;
            _networkMapManager = mapManagerObj.GetComponent<NetworkMapManager>();
            Debug.Log("[NetworkManager] NetworkMapManager spawned successfully.");

            await Task.Delay(100);

            // 맵 초기화
            InitializePendingMap();

            // 대기 중인 플레이어를 스폰합니다.

            TrySpawnPendingPlayers();
        }
        catch (Exception ex)
        {
            Debug.LogError($"[NetworkManager] Failed to spawn NetworkMapManager: {ex.Message}");
        }
    }

    /// <summary>
    /// pending 플레이어가 있으면 맵 준비 대기 후 스폰
    /// </summary>
    private void TrySpawnPendingPlayers()
    {
        if (_pendingPlayerSpawns.Count > 0 && !_isWaitingForGameStart && _networkMapManager != null)
        {
            if (_networkMapManager.IsMapReady.Value)
            {
                Debug.Log("[NetworkManager] Map is already ready. Spawning pending players immediately.");
                SpawnPendingPlayers();
            }
            else
            {
                Debug.Log($"[NetworkManager] Waiting for MapReady event for {_pendingPlayerSpawns.Count} pending players...");
                _isWaitingForGameStart = true;
                _networkMapManager.IsMapReady.OnChange += OnMapReadyChanged;
            }
        }
    }

    private void OnMapReadyChanged(bool prev, bool next, bool asServer)
    {
        if (next)
        {
            Debug.Log("[NetworkManager] Map Ready event received!");
            _networkMapManager.IsMapReady.OnChange -= OnMapReadyChanged;
            _isWaitingForGameStart = false;
            SpawnPendingPlayers();
        }
    }

    private void SpawnPendingPlayers()
    {
        Debug.Log($"[NetworkManager] Spawning {_pendingPlayerSpawns.Count} pending players.");
        List<NetworkConnection> spawns = new List<NetworkConnection>(_pendingPlayerSpawns);
        _pendingPlayerSpawns.Clear();

        foreach (var conn in spawns)
        {
            SpawnPlayer(conn);
        }

        _gameStateManager?.SpawnReservedBotsIfNeeded();
    }

    #endregion

    #region Utility

    public GameConnectionInfo? GetCurrentConnectionInfo()
    {
        return _currentConnectionInfo;
    }

    private IEnumerator RegisterConnectionToLoadedScenesForLocalTestRoutine(NetworkConnection connection)
    {
        if (!ShouldRegisterLoadedScenesForLocalTest(connection))
        {
            yield break;
        }

        yield return new WaitForSeconds(LOCAL_TEST_SCENE_OBSERVER_REGISTER_DELAY_SECONDS);

        if (!ShouldRegisterLoadedScenesForLocalTest(connection))
        {
            yield break;
        }

        int registeredSceneCount = RegisterConnectionToLoadedScenes(connection, false);

        Debug.Log($"[NetworkManager] Local test scene observer 등록 완료. ClientId={connection.ClientId}, Scenes={registeredSceneCount}");
    }

    private IEnumerator RegisterConnectionToLoadedScenesRoutine(NetworkConnection connection, bool force)
    {
        if (!CanRegisterConnectionToLoadedScenes(connection, force))
        {
            yield break;
        }

        yield return new WaitForSeconds(RECONNECT_SCENE_OBSERVER_REGISTER_DELAY_SECONDS);

        if (!CanRegisterConnectionToLoadedScenes(connection, force))
        {
            yield break;
        }

        int registeredSceneCount = RegisterConnectionToLoadedScenes(connection, force);
        Debug.Log($"[NetworkManager] Scene observer 등록 완료. ClientId={connection.ClientId}, Scenes={registeredSceneCount}, Force={force}");
    }

    private int RegisterConnectionToLoadedScenes(NetworkConnection connection, bool force)
    {
        if (!CanRegisterConnectionToLoadedScenes(connection, force))
        {
            return 0;
        }

        int registeredSceneCount = 0;
        int sceneCount = UnityEngine.SceneManagement.SceneManager.sceneCount;
        for (int i = 0; i < sceneCount; i++)
        {
            Scene scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
            if (!scene.IsValid() || !scene.isLoaded)
            {
                continue;
            }

            InstanceFinder.SceneManager.AddConnectionToScene(connection, scene);
            registeredSceneCount++;
        }

        return registeredSceneCount;
    }

    private bool CanRegisterConnectionToLoadedScenes(NetworkConnection connection, bool force)
    {
        if (!IsServer || connection == null || !connection.IsValid || InstanceFinder.SceneManager == null)
        {
            return false;
        }

        return force || ShouldRegisterLoadedScenesForLocalTest(connection);
    }

    private bool ShouldRegisterLoadedScenesForLocalTest(NetworkConnection connection)
    {
        if (!IsServer || connection == null || !connection.IsValid || InstanceFinder.SceneManager == null)
        {
            return false;
        }

        if (!_currentConnectionInfo.HasValue)
        {
            return false;
        }

        GameConnectionInfo connectionInfo = _currentConnectionInfo.Value;
        return connectionInfo.IsLocalTest || GameModeCatalog.IsPracticeMode(connectionInfo.GameMode);
    }

    private static async Task<bool> WaitForClientStartedAsync(int timeoutMs)
    {
        int elapsedMs = 0;
        int timeout = Mathf.Max(timeoutMs, 1);
        while (elapsedMs < timeout)
        {
            if (InstanceFinder.IsClientStarted)
            {
                return true;
            }

            await Task.Delay(CONNECTION_STOP_POLL_INTERVAL_MS);
            elapsedMs += CONNECTION_STOP_POLL_INTERVAL_MS;
        }

        return InstanceFinder.IsClientStarted;
    }

    private static async Task<GameStateManager> WaitForGameStateManagerAsync(int timeoutMs)
    {
        int elapsedMs = 0;
        int timeout = Mathf.Max(timeoutMs, 1);
        while (elapsedMs < timeout)
        {
            GameStateManager gameStateManager = GameStateManager.Instance;
            if (gameStateManager != null &&
                gameStateManager.NetworkObject != null &&
                gameStateManager.NetworkObject.IsSpawned)
            {
                return gameStateManager;
            }

            await Task.Delay(CONNECTION_STOP_POLL_INTERVAL_MS);
            elapsedMs += CONNECTION_STOP_POLL_INTERVAL_MS;
        }

        return null;
    }

    /// <summary>
    /// 오프라인/테스트 경로에서 외부가 생성한 세션 매니저 참조를 등록합니다.
    /// </summary>
    public void RegisterSessionManagers(GameStateManager gameStateManager, NetworkMapManager networkMapManager)
    {
        if (gameStateManager != null)
        {
            _gameStateManager = gameStateManager;
        }

        if (networkMapManager != null)
        {
            _networkMapManager = networkMapManager;
            _mapManagerSpawned = true;
        }

        Debug.Log($"[NetworkManager] Session managers registered externally. GameStateManager={_gameStateManager != null}, NetworkMapManager={_networkMapManager != null}");
    }

    /// <summary>
    /// 연결 정보 설정 (MatchmakingManager에서 호출)
    /// </summary>
    public void SetConnectionInfo(GameConnectionInfo connectionInfo)
    {
        _currentConnectionInfo = connectionInfo;
        Debug.Log($"[NetworkManager] ConnectionInfo set - GameMode: {connectionInfo.GameMode}, MaxPlayers: {connectionInfo.MaxPlayers}, CustomEnabled: {connectionInfo.CustomSettings.IsEnabled}, CustomBots: {connectionInfo.CustomSettings.BotCount}, CustomTime: {connectionInfo.CustomSettings.GameTimeSeconds}, CustomMap: {connectionInfo.CustomSettings.MapTemplateName}");
    }

    /// <summary>
    /// 게임 시작 상태 설정 (GameStateManager에서 호출)
    /// </summary>
    public void SetGameStarted(bool started)
    {
        _isGameStarted = started;
        if (started)
        {
            TryEnsureActiveMatchReconnectStateSaved(true);
        }
    }

    /// <summary>
    /// 세션 런타임 오브젝트를 초기화합니다.
    /// 플레이어/맵 매니저/대기열 상태를 정리하여 다음 세션을 받을 준비를 합니다.
    /// </summary>
    public void ResetSessionRuntimeObjects()
    {
        if (!IsServer)
        {
            return;
        }

        foreach (NetworkObject playerObj in _spawnedPlayers.Values.ToList())
        {
            if (playerObj != null && playerObj.IsSpawned)
            {
                InstanceFinder.ServerManager.Despawn(playerObj);
            }
        }
        BotParticipantManager.Instance?.DespawnAllBots();
        _spawnedPlayers.Clear();
        _playerIdentities.Clear();
        _uidByConnection.Clear();
        _participantsByUid.Clear();
        _pendingReconnectConnections.Clear();
        _acceptedPlayerConnections.Clear();
        _verifiedPendingGameModeConnections.Clear();
        _pendingPlayerSpawns.Clear();

        foreach (NetworkObject deactivatedPlayer in _deactivatedPlayers)
        {
            if (deactivatedPlayer != null && deactivatedPlayer.IsSpawned)
            {
                InstanceFinder.ServerManager.Despawn(deactivatedPlayer);
            }
        }
        _deactivatedPlayers.Clear();

        if (_networkMapManager != null)
        {
            NetworkObject mapManagerObject = _networkMapManager.GetComponent<NetworkObject>();
            if (mapManagerObject != null && mapManagerObject.IsSpawned)
            {
                InstanceFinder.ServerManager.Despawn(mapManagerObject);
            }

            _networkMapManager = null;
            _mapManagerSpawned = false;
        }

        _hasPendingMapInit = false;
        _pendingGameMode = GameMode.None;
        _pendingMapTemplateName = string.Empty;
        _pendingPlayerCount = 0;
        _isWaitingForGameStart = false;
        _isGameStarted = false;
        _hasAcceptedSessionClient = false;
        _isEmptySessionShutdownRequested = false;
        _nextEmptySessionShutdownCheckTime = 0f;
    }

    #endregion

    #region Identity Helpers

    private IIdentityVerificationService ResolveIdentityVerificationService()
    {
        IIdentityVerificationService verificationService = ServiceLocator.Get<IIdentityVerificationService>();
        if (verificationService != null)
        {
            return verificationService;
        }

        Debug.LogWarning("[NetworkManager] IIdentityVerificationService가 등록되지 않아 기본 스텁 검증기를 사용합니다.");
        return new BackendIdentityVerificationService();
    }

    private async Task<BackendIdentityVerificationService.ServiceHealthInfo> GetIdentityVerificationServiceHealthAsync()
    {
        IIdentityVerificationService verificationService = ResolveIdentityVerificationService();
        if (verificationService is BackendIdentityVerificationService)
        {
            return await BackendIdentityVerificationService.CheckServiceHealthAsync();
        }

        string serviceName = verificationService == null ? "Unknown" : verificationService.GetType().Name;
        return new BackendIdentityVerificationService.ServiceHealthInfo(true, $"{serviceName} 사용 중", string.Empty);
    }

    private void RefreshIdentityVerificationSessionStatus(bool isReady, string statusMessage)
    {
        if (UnityLobbyManager.Instance == null || !UnityLobbyManager.Instance.IsInSession)
        {
            return;
        }

        _ = RefreshIdentityVerificationSessionStatusAsync(isReady, statusMessage);
    }

    private async Task RefreshIdentityVerificationSessionStatusAsync(bool isReady, string statusMessage)
    {
        if (UnityLobbyManager.Instance == null || !UnityLobbyManager.Instance.IsInSession)
        {
            return;
        }

        bool updated = await UnityLobbyManager.Instance.UpdateSessionIdentityVerificationStatusAsync(isReady, statusMessage);
        if (!updated)
        {
            Debug.LogWarning($"[NetworkManager] 세션 인증 상태 갱신 실패: Ready={isReady}, Status={statusMessage}");
        }
    }

    private IdentityVerificationResult CreateIdentityVerificationFailureResult(NetworkConnection conn, string reason, bool kickOnFailure)
    {
        string sanitizedReason = string.IsNullOrWhiteSpace(reason)
            ? "토큰 검증 실패"
            : reason.Trim();

        if (kickOnFailure)
        {
            KickConnectionForInvalidIdentity(conn, sanitizedReason);
        }
        else
        {
            string clientIdText = conn == null ? "Unknown" : conn.ClientId.ToString();
            Debug.LogWarning($"[NetworkManager] Identity verification rejected without disconnect. ClientId={clientIdText}, Reason={sanitizedReason}");
        }

        return new IdentityVerificationResult(false, sanitizedReason);
    }

    /// <summary>
    /// 신원 검증이 거부된 연결을 클라이언트 결과 통지 이후 서버에서 종료합니다.
    /// </summary>
    /// <param name="conn">종료할 네트워크 연결입니다.</param>
    /// <param name="reason">거부 사유입니다.</param>
    public void DisconnectRejectedIdentity(NetworkConnection conn, string reason)
    {
        if (conn == null || !conn.IsValid)
        {
            return;
        }

        string sanitizedReason = string.IsNullOrWhiteSpace(reason)
            ? "토큰 검증 실패"
            : reason.Trim();

        if (!ShouldDisconnectRejectedIdentity(sanitizedReason))
        {
            Debug.LogWarning($"[NetworkManager] 재시도 가능한 신원 검증 실패로 연결 종료를 보류합니다. ClientId={conn.ClientId}, Reason={sanitizedReason}");
            return;
        }

        StartCoroutine(DisconnectRejectedIdentityRoutine(conn, sanitizedReason));
    }

    private IEnumerator DisconnectRejectedIdentityRoutine(NetworkConnection conn, string reason)
    {
        yield return new WaitForSeconds(IDENTITY_REJECTION_KICK_DELAY_SECONDS);
        KickConnectionForInvalidIdentity(conn, reason);
    }

    private static bool ShouldDisconnectRejectedIdentity(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return true;
        }

        if (reason.Contains("시간 초과", StringComparison.Ordinal) ||
            reason.Contains("Request timeout", StringComparison.OrdinalIgnoreCase) ||
            BackendIdentityVerificationService.IsInfrastructureFailureMessage(reason))
        {
            return false;
        }

        return true;
    }

    private static bool IsVerifiedIdentityUsable(VerifiedIdentity verified)
    {
        return verified != null &&
               verified.IsValid &&
               !string.IsNullOrWhiteSpace(verified.FirebaseUid);
    }

    private async Task<string> ResolveRegisteredDisplayNameAsync(VerifiedIdentity verified)
    {
        if (verified == null || string.IsNullOrWhiteSpace(verified.FirebaseUid))
        {
            return "Player_0000";
        }

        if (IsOfflineIdentityAllowedForCurrentMode() && verified.IsAnonymous)
        {
            return "Player";
        }

        if (verified.IsAnonymous)
        {
            if (!string.IsNullOrWhiteSpace(verified.DisplayName))
            {
                return verified.DisplayName.Trim();
            }

            string resolvedGuestId = ResolveGuestId(verified.GuestId, verified.FirebaseUid);
            return $"Guest_{GetSafeSuffix(resolvedGuestId, 4)}";
        }

        if (ServiceLocator.TryGet<IPlayerDataService>(out IPlayerDataService playerDataService) && playerDataService != null)
        {
            try
            {
                PlayerProfile profile = await playerDataService.GetPlayerProfileAsync(verified.FirebaseUid.Trim());
                if (profile != null && !string.IsNullOrWhiteSpace(profile.DisplayName))
                {
                    return profile.DisplayName.Trim();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[NetworkManager] 프로필 표시 이름 조회 실패: {ex.Message}");
            }
        }

        return string.IsNullOrWhiteSpace(verified.DisplayName)
            ? $"Player_{GetSafeSuffix(verified.FirebaseUid, 4)}"
            : verified.DisplayName.Trim();
    }

    private void KickConnectionForInvalidIdentity(NetworkConnection conn, string reason)
    {
        if (conn == null || !conn.IsValid)
        {
            return;
        }

        string message = $"Identity verification failed. ClientId={conn.ClientId}, Reason={reason}";
        Debug.LogWarning($"[NetworkManager] {message}");
        conn.Kick(KickReason.UnusualActivity, log: message);
    }

    private bool IsOfflineIdentityAllowedForCurrentMode()
    {
        if (!_currentConnectionInfo.HasValue)
        {
            return false;
        }

        GameConnectionInfo connectionInfo = _currentConnectionInfo.Value;
        return GameModeCatalog.IsPracticeMode(connectionInfo.GameMode) || connectionInfo.IsLocalTest;
    }

    private bool TryBuildPracticeFallbackIdentity(string idToken, out VerifiedIdentity identity)
    {
        identity = null;

        if (!IsOfflineIdentityAllowedForCurrentMode() || string.IsNullOrWhiteSpace(idToken))
        {
            return false;
        }

        if (TryParseJwtClaims(
                idToken,
                out string uidFromJwt,
                out string nameFromJwt,
                out string emailFromJwt,
                out string signInProviderFromJwt))
        {
            bool isAnonymous = string.Equals(signInProviderFromJwt, "anonymous", StringComparison.OrdinalIgnoreCase) ||
                               (string.IsNullOrWhiteSpace(emailFromJwt) &&
                                string.IsNullOrWhiteSpace(nameFromJwt) &&
                                uidFromJwt.StartsWith("guest_", StringComparison.OrdinalIgnoreCase));

            identity = new VerifiedIdentity
            {
                IsValid = true,
                FirebaseUid = uidFromJwt,
                GuestId = isAnonymous ? ResolveGuestId(string.Empty, uidFromJwt) : string.Empty,
                DisplayName = string.IsNullOrWhiteSpace(nameFromJwt)
                    ? (isAnonymous ? "Player" : $"Player_{GetSafeSuffix(uidFromJwt, 4)}")
                    : nameFromJwt.Trim(),
                Email = emailFromJwt ?? string.Empty,
                IsAnonymous = isAnonymous
            };

            return true;
        }

        string fallbackUid = $"practice_{GetSafeSuffix(idToken, 16)}";
        identity = new VerifiedIdentity
        {
            IsValid = true,
            FirebaseUid = fallbackUid,
            GuestId = string.Empty,
            DisplayName = $"Player_{GetSafeSuffix(fallbackUid, 4)}",
            Email = string.Empty,
            IsAnonymous = false
        };
        return true;
    }

    private static bool TryParseJwtClaims(
        string idToken,
        out string firebaseUid,
        out string displayName,
        out string email,
        out string signInProvider)
    {
        firebaseUid = string.Empty;
        displayName = string.Empty;
        email = string.Empty;
        signInProvider = string.Empty;

        if (string.IsNullOrWhiteSpace(idToken))
        {
            return false;
        }

        string[] parts = idToken.Split('.');
        if (parts.Length < 2)
        {
            return false;
        }

        string payloadJson = DecodeBase64Url(parts[1]);
        if (string.IsNullOrWhiteSpace(payloadJson))
        {
            return false;
        }

        firebaseUid = FirstNonEmpty(
            ExtractJsonStringValue(payloadJson, "user_id"),
            ExtractJsonStringValue(payloadJson, "sub"));
        displayName = FirstNonEmpty(
            ExtractJsonStringValue(payloadJson, "name"),
            ExtractJsonStringValue(payloadJson, "displayName"));
        email = FirstNonEmpty(
            ExtractJsonStringValue(payloadJson, "email"),
            ExtractJsonStringValue(payloadJson, "upn"));
        signInProvider = FirstNonEmpty(
            ExtractJsonStringValue(payloadJson, "sign_in_provider"),
            ExtractJsonStringValue(payloadJson, "provider_id"));

        return !string.IsNullOrWhiteSpace(firebaseUid);
    }

    private static string DecodeBase64Url(string base64Url)
    {
        if (string.IsNullOrWhiteSpace(base64Url))
        {
            return string.Empty;
        }

        string normalized = base64Url.Replace('-', '+').Replace('_', '/');
        int padding = (4 - (normalized.Length % 4)) % 4;
        if (padding > 0)
        {
            normalized = normalized.PadRight(normalized.Length + padding, '=');
        }

        try
        {
            byte[] bytes = Convert.FromBase64String(normalized);
            return Encoding.UTF8.GetString(bytes);
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string ExtractJsonStringValue(string json, string key)
    {
        if (string.IsNullOrWhiteSpace(json) || string.IsNullOrWhiteSpace(key))
        {
            return string.Empty;
        }

        string pattern = $"\\\"{Regex.Escape(key)}\\\"\\s*:\\s*\\\"([^\\\"]*)\\\"";
        Match match = Regex.Match(json, pattern);
        if (!match.Success || match.Groups.Count < 2)
        {
            return string.Empty;
        }

        return match.Groups[1].Value.Trim();
    }

    private static string FirstNonEmpty(params string[] values)
    {
        if (values == null)
        {
            return string.Empty;
        }

        for (int i = 0; i < values.Length; i++)
        {
            string value = values[i];
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        return string.Empty;
    }

    private static string ResolveGuestId(string guestId, string uid)
    {
        if (!string.IsNullOrWhiteSpace(guestId))
        {
            return guestId.Trim().ToUpperInvariant();
        }

        return $"G-{GetSafeSuffix(uid, 8)}";
    }

    private static string GetSafeSuffix(string value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "0000";
        }

        string trimmed = value.Trim();
        return trimmed.Length <= maxLength
            ? trimmed.ToUpperInvariant()
            : trimmed[^maxLength..].ToUpperInvariant();
    }

    #endregion
}
