using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FishNet;
using FishNet.Managing;
using FishNet.Transporting;
using FishNet.Object; // Added for NetworkObject
using ProjectVoid.App;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectVoid.Core; // Added for TransportUtils
using ProjectVoid.Practice;
using ProjectVoid.SceneManagement;
using ProjectVoid.UI.Loading;

/// <summary>
/// Fishnet 기반 매칭 매니저
/// 서버 검색, 방 생성/참가, 씬 전환 관리
/// </summary>
public class MatchmakingManager : MonoBehaviour
{
    #region Serialized Fields

    [Header("프리팹")]
    [SerializeField] private GameObject _networkManagerPrefab;
    [SerializeField] private NetworkObject _practiceModeManagerPrefab; // New field for dynamic spawn

    [Header("씬 이름")]
    [SerializeField] private string _gamePlaySceneName = "GamePlay";
    [SerializeField] private string _lobbySceneName = "Lobby";

    [Header("연결 설정")]
    [SerializeField] private float _connectionTimeout = 10f;
    [SerializeField] private float _sessionSearchTimeout = 30f;
    [SerializeField] private float _sessionSearchInterval = 2f;

    [Header("사운드")]
    [SerializeField] private AudioCue _matchCompleteAudioCue;
    [SerializeField] private AudioCue _sceneTransitionAudioCue;
    [SerializeField] private AudioCue _gameStartedAudioCue;
    [SerializeField] private AudioCue _cancelAudioCue;

    #endregion

    #region Constants

    private const int DEFAULT_CUSTOM_GAME_TIME_SECONDS = 600;
    private const int MIN_CUSTOM_GAME_TIME_SECONDS = 180;
    private const int MAX_CUSTOM_GAME_TIME_SECONDS = 900;
    private const int DEFAULT_CUSTOM_PLAYER_COUNT = 4;
    private const int MIN_CUSTOM_PLAYER_COUNT = 2;
    private const int MAX_CUSTOM_PLAYER_COUNT = 8;
    private const float IDENTITY_VERIFICATION_TIMEOUT_SECONDS = 15f;
    private const int IDENTITY_VERIFICATION_MAX_RETRY_COUNT = 1;
    private const int IDENTITY_VERIFICATION_RETRY_DELAY_MS = 1000;
    private const int DISCONNECT_RETURN_DELAY_MS = 1500;
    private const int MATCHMAKING_CONNECTION_STOP_TIMEOUT_MS = 3000;
    private const string GUEST_RANKED_BLOCKED_MESSAGE = "게스트는 랭크 매칭에 참여할 수 없습니다. Google 또는 Apple 로그인 후 다시 시도해 주세요.";
    private const string LOBBY_RETURN_DISCONNECT_MESSAGE = "인터넷 연결 또는 서버 연결이 끊어져 로비로 돌아갑니다.";

    #endregion
    
    #region Public Properties
    
    public static MatchmakingManager Instance { get; private set; }
    public MatchmakingState CurrentState => _currentState;
    public GameMode CurrentGameMode => _currentGameMode;
    public bool IsMatchmaking => _currentState != MatchmakingState.Idle && _currentState != MatchmakingState.Failed;
    public bool IsCustomGame => _currentGameMode == GameMode.Custom;
    public string StatusMessage => _statusMessage;
    public int CurrentPlayers => _currentPlayersInLobby;
    public int MaxPlayers => _targetPlayerCount;
    public string RoomCode => _currentRoomCode;
    public GameConnectionInfo? PendingGameConnection => _pendingGameConnection;
    public CustomRoomSettings CurrentCustomRoomSettings => _currentCustomRoomSettings;
    public bool IsCleanupInProgress => _isCleanupInProgress;
    public bool CanStartNewMatchmaking =>
        !_isCleanupInProgress &&
        !_isCancelling &&
        !_isMatchmakingOperationActive &&
        (_activeCleanupTask == null || _activeCleanupTask.IsCompleted) &&
        (_currentState == MatchmakingState.Idle || _currentState == MatchmakingState.Failed);

    #endregion

    #region Private Fields

    private MatchmakingState _currentState = MatchmakingState.Idle;
    private GameMode _currentGameMode;
    private int _targetPlayerCount;
    private string _currentRoomCode;
    private GameConnectionInfo? _pendingGameConnection;

    private Dictionary<string, string> _roomCodeToSessionMap = new Dictionary<string, string>();
    private Dictionary<string, string> _sessionToRoomCodeMap = new Dictionary<string, string>();

    private string _statusMessage = "Idle";
    private int _currentPlayersInLobby = 0;

    private bool _isCancelling = false;
    private bool _isReturningToLobbyAfterDisconnect = false;
    private int _matchmakingOperationId;
    private CancellationTokenSource _matchmakingCancellationSource;
    private bool _isMatchmakingOperationActive;
    private Task _activeCleanupTask;
    private bool _isCleanupInProgress;
    
    // Prepare된 매칭 정보 (Matching 씬에서 실제 접속 시 사용)
    private GameMode _preparedGameMode = GameMode.None;
    private int _preparedPlayerCount = 0;
    private string _preparedRoomCode = null;
    private bool _isPreparedToCreate = false;
    private CustomRoomSettings _preparedCustomRoomSettings = CustomRoomSettings.Disabled;
    private CustomRoomSettings _currentCustomRoomSettings = CustomRoomSettings.Disabled;
    private bool _isPreparedTutorialMode;

    // 서버 목록 캐시
    private List<SessionData> _availableSessions = new List<SessionData>();
    
    // GameState 모니터링
    private Coroutine _gameStateMonitorCoroutine;
    private bool _isMonitoringGameState = false;
    private bool _hasGameStartNotified = false;


    // 세션 병합 (매칭 중 더 나은 세션으로 이동)
    private Coroutine _sessionConsolidationCoroutine;
    private bool _isConsolidating = false;
    private string _currentSessionId;

    // 내 공인 IP (NAT Loopback 우회용)
    private string _myPublicIp;
    private static string _pendingLobbyRestrictionMessage = string.Empty;
    private static readonly bool _sessionConsolidationEnabled = false;

    #endregion

    #region Events

    public event Action<string> OnMatchmakingUIUpdate;
    public event Action<string> OnCustomRoomCreated;
    public event Action<string> OnRoomJoined;
    public event Action<string> OnMatchmakingFailed;
    public event Action OnMatchmakingCancelled;
    public event Action<int, int> OnPlayerCountChanged;
    public event Action OnMatchmakingSuccess;
    public event Action OnAllPlayersReady;
    public event Action MatchCompleted;

    #endregion
    
    #region Unity Lifecycle

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        transform.SetParent(null);
        Instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        _ = FetchMyPublicIp();
#endif
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            CancelCurrentMatchmakingOperation();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Instance = null;
        }
    }

    #endregion

    #region Public Methods - Prepare (Lobby에서 호출)

    /// <summary>
    /// 일반 매칭 준비 (Lobby에서 호출, Matching 씬에서 실제 접속)
    /// </summary>
    public void PrepareMatchmaking(GameMode mode)
    {
        if (mode == GameMode.PracticeRange)
        {
            PreparePracticeMode(string.Empty);
            return;
        }

        Debug.Log($"[Matchmaking] PrepareMatchmaking - Mode: {mode}");
        if (!CanStartNewMatchmaking)
        {
            UpdateStatus("이전 매칭 정리 중입니다. 잠시 후 다시 시도해 주세요.");
            Debug.LogWarning("[Matchmaking] PrepareMatchmaking blocked because previous matchmaking is still active or cleaning up.");
            return;
        }

        ResetState();

        if (IsGuestRankedBlocked(mode))
        {
            UpdateStatus(GUEST_RANKED_BLOCKED_MESSAGE);
            Debug.LogWarning($"[Matchmaking] 게스트 랭크 차단: Mode={mode}");
            return;
        }
        
        _preparedGameMode = mode;
        _preparedPlayerCount = GameModeCatalog.GetMaxPlayers(mode, mode == GameMode.PracticeRange ? 1 : 4);
        _preparedRoomCode = null;
        _isPreparedToCreate = false;
        _preparedCustomRoomSettings = CustomRoomSettings.Disabled;
        _currentCustomRoomSettings = CustomRoomSettings.Disabled;
        _isPreparedTutorialMode = false;
        
        _currentGameMode = mode;
        _targetPlayerCount = _preparedPlayerCount;
    }

    /// <summary>
    /// 연습장 모드 준비 시 선택한 맵 템플릿 이름을 보존합니다.
    /// </summary>
    /// <param name="mapTemplateName">선택한 맵 템플릿 이름</param>
    public void PreparePracticeMode(string mapTemplateName)
    {
        string normalizedMapTemplateName = string.IsNullOrWhiteSpace(mapTemplateName)
            ? string.Empty
            : mapTemplateName.Trim();

        Debug.Log($"[Matchmaking] PreparePracticeMode - Map: {normalizedMapTemplateName}");
        if (!CanStartNewMatchmaking)
        {
            UpdateStatus("이전 매칭 정리 중입니다. 잠시 후 다시 시도해 주세요.");
            Debug.LogWarning("[Matchmaking] PreparePracticeMode blocked because previous matchmaking is still active or cleaning up.");
            return;
        }

        ResetState();

        CustomRoomSettings practiceSettings = string.IsNullOrWhiteSpace(normalizedMapTemplateName)
            ? CustomRoomSettings.Disabled
            : new CustomRoomSettings
            {
                IsEnabled = true,
                PlayerCount = 1,
                BotCount = 0,
                GameTimeSeconds = 0,
                MapTemplateName = normalizedMapTemplateName
            };

        _preparedGameMode = GameMode.PracticeRange;
        _preparedPlayerCount = 1;
        _preparedRoomCode = null;
        _isPreparedToCreate = false;
        _preparedCustomRoomSettings = practiceSettings;
        _currentCustomRoomSettings = practiceSettings;
        _isPreparedTutorialMode = false;

        _currentGameMode = GameMode.PracticeRange;
        _targetPlayerCount = 1;
    }

    /// <summary>
    /// 튜토리얼 모드를 준비합니다.
    /// </summary>
    public void PrepareTutorialMode()
    {
        Debug.Log("[Matchmaking] PrepareTutorialMode");
        if (!CanStartNewMatchmaking)
        {
            UpdateStatus("이전 매칭 정리 중입니다. 잠시 후 다시 시도해 주세요.");
            Debug.LogWarning("[Matchmaking] PrepareTutorialMode blocked because previous matchmaking is still active or cleaning up.");
            return;
        }

        ResetState();

        CustomRoomSettings tutorialSettings = new CustomRoomSettings
        {
            IsEnabled = true,
            PlayerCount = 1,
            BotCount = 0,
            GameTimeSeconds = 0,
            MapTemplateName = PracticeModeManager.TUTORIAL_MAP_TEMPLATE_NAME
        };

        _preparedGameMode = GameMode.PracticeRange;
        _preparedPlayerCount = 1;
        _preparedRoomCode = null;
        _isPreparedToCreate = false;
        _preparedCustomRoomSettings = tutorialSettings;
        _currentCustomRoomSettings = tutorialSettings;
        _isPreparedTutorialMode = true;

        _currentGameMode = GameMode.PracticeRange;
        _targetPlayerCount = 1;
    }

    /// <summary>
    /// 커스텀 방 생성 준비 (Lobby에서 호출, Matching 씬에서 실제 생성)
    /// </summary>
    public void PrepareCustomRoom(int playerCount)
    {
        PrepareCustomRoom(new CustomRoomSettings
        {
            IsEnabled = true,
            PlayerCount = playerCount,
            BotCount = 0,
            GameTimeSeconds = DEFAULT_CUSTOM_GAME_TIME_SECONDS,
            MapTemplateName = string.Empty
        });
    }

    /// <summary>
    /// 커스텀 방 생성 준비 (Lobby에서 호출, Matching 씬에서 실제 생성)
    /// </summary>
    public void PrepareCustomRoom(CustomRoomSettings customSettings)
    {
        CustomRoomSettings normalizedSettings = NormalizeCustomRoomSettings(customSettings);
        Debug.Log($"[Matchmaking] PrepareCustomRoom - PlayerCount: {normalizedSettings.PlayerCount}, Bots: {normalizedSettings.BotCount}, Time: {normalizedSettings.GameTimeSeconds}, Map: {normalizedSettings.MapTemplateName}");
        if (!CanStartNewMatchmaking)
        {
            UpdateStatus("이전 매칭 정리 중입니다. 잠시 후 다시 시도해 주세요.");
            Debug.LogWarning("[Matchmaking] PrepareCustomRoom blocked because previous matchmaking is still active or cleaning up.");
            return;
        }

        ResetState();
        
        _preparedGameMode = GameMode.Custom;
        _preparedPlayerCount = normalizedSettings.PlayerCount;
        _preparedRoomCode = null;
        _isPreparedToCreate = true;
        _preparedCustomRoomSettings = normalizedSettings;
        _currentCustomRoomSettings = normalizedSettings;
        
        _currentGameMode = GameMode.Custom;
        _targetPlayerCount = normalizedSettings.PlayerCount;
    }

    /// <summary>
    /// 커스텀 방 참가 준비 (Lobby에서 호출, Matching 씬에서 실제 참가)
    /// </summary>
    public void PrepareJoinRoom(string roomCode)
    {
        Debug.Log($"[Matchmaking] PrepareJoinRoom - RoomCode: {roomCode}");
        if (!CanStartNewMatchmaking)
        {
            UpdateStatus("이전 매칭 정리 중입니다. 잠시 후 다시 시도해 주세요.");
            Debug.LogWarning("[Matchmaking] PrepareJoinRoom blocked because previous matchmaking is still active or cleaning up.");
            return;
        }

        ResetState();
        
        _preparedGameMode = GameMode.Custom;
        _preparedPlayerCount = 0;
        _preparedRoomCode = roomCode?.ToUpper().Trim() ?? "";
        _isPreparedToCreate = false;
        _preparedCustomRoomSettings = CustomRoomSettings.Disabled;
        _currentCustomRoomSettings = CustomRoomSettings.Disabled;
        
        _currentGameMode = GameMode.Custom;
        _currentRoomCode = _preparedRoomCode;
    }

    /// <summary>
    /// Matching 씬에서 호출 - 준비된 매칭 정보로 실제 서버 접속 시작
    /// </summary>
    public void ExecuteMatchmaking()
    {
        Debug.Log($"[Matchmaking] ExecuteMatchmaking - Mode: {_preparedGameMode}, PlayerCount: {_preparedPlayerCount}, RoomCode: {_preparedRoomCode}, IsCreate: {_isPreparedToCreate}, CustomTime: {_preparedCustomRoomSettings.GameTimeSeconds}, CustomMap: {_preparedCustomRoomSettings.MapTemplateName}");

        if (_isCleanupInProgress || (_activeCleanupTask != null && !_activeCleanupTask.IsCompleted))
        {
            Debug.LogWarning("[Matchmaking] 이전 매칭 정리 중이라 새 매칭 실행을 보류합니다.");
            HandleFailure("이전 매칭 정리 중입니다. 잠시 후 다시 시도해 주세요.");
            _ = ReturnToLobbySceneAsync();
            return;
        }
        
        if (_preparedGameMode == GameMode.None)
        {
            Debug.LogWarning("[Matchmaking] No prepared matchmaking info! Returning to Lobby.");
            _ = ReturnToLobbySceneAsync();
            return;
        }
        
        // 실제 매칭 시작
        if (_preparedGameMode == GameMode.Custom)
        {
            if (_isPreparedToCreate)
            {
                _ = CreateCustomRoomAsync(_preparedCustomRoomSettings);
            }
            else if (!string.IsNullOrEmpty(_preparedRoomCode))
            {
                _ = JoinCustomRoomAsync(_preparedRoomCode);
            }
        }
        else if (_preparedGameMode == GameMode.PracticeRange)
        {
            _ = StartPracticeModeAsync(_preparedCustomRoomSettings);
        }
        else
        {
            _ = StartMatchmakingAsync(_preparedGameMode);
        }
    }

    /// <summary>
    /// 매칭 취소 후 Lobby로 돌아가기
    /// </summary>
    public void CancelAndReturnToLobby()
    {
        _ = CancelAndReturnToLobbyAsync();
    }

    /// <summary>
    /// 로비 진입 시 잔여 매칭 상태를 정리합니다.
    /// </summary>
    public void ResetForLobbyEntry()
    {
        _ = ResetForLobbyEntryAsync();
    }

    #endregion

    #region Public Methods - Matchmaking

    public async void StartMatchmaking(GameMode mode)
    {
        await StartMatchmakingAsync(mode);
    }

    public async void CreateCustomRoom(int playerCount)
    {
        await CreateCustomRoomAsync(new CustomRoomSettings
        {
            IsEnabled = true,
            PlayerCount = playerCount,
            BotCount = 0,
            GameTimeSeconds = DEFAULT_CUSTOM_GAME_TIME_SECONDS,
            MapTemplateName = string.Empty
        });
    }

    public async void CreateCustomRoom(CustomRoomSettings customSettings)
    {
        await CreateCustomRoomAsync(customSettings);
    }

    public async void JoinCustomRoom(string roomCode)
    {
        await JoinCustomRoomAsync(roomCode);
    }
    
    public void EnterPracticeRange()
    {
        _ = StartPracticeModeAsync(CustomRoomSettings.Disabled);
    }

    public void CancelMatchmaking()
    {
        _ = CancelMatchmakingAsync();
    }

    public Task CancelMatchmakingAsync()
    {
        if (_activeCleanupTask != null && !_activeCleanupTask.IsCompleted)
        {
            return _activeCleanupTask;
        }

        _activeCleanupTask = CancelMatchmakingInternalAsync(true);
        return _activeCleanupTask;
    }

    private async Task CancelAndReturnToLobbyAsync()
    {
        await CancelMatchmakingAsync();
        await ReturnToLobbySceneAsync();
    }

    private async Task ResetForLobbyEntryAsync()
    {
        if (_activeCleanupTask != null && !_activeCleanupTask.IsCompleted)
        {
            await _activeCleanupTask;
            return;
        }

        _activeCleanupTask = ResetForLobbyEntryInternalAsync();
        await _activeCleanupTask;
    }

    private async Task ResetForLobbyEntryInternalAsync()
    {
        _isCleanupInProgress = true;
        CancelCurrentMatchmakingOperation();
        UnsubscribeClientConnectionState();
        StopMonitoringGameState();

        try
        {
            await StopNetworkConnectionIfAnyAsync();
            await LeaveCurrentUgsSessionIfAnyAsync("로비 진입 시 잔여 Unity Session 정리");
        }
        finally
        {
            ResetState();
            _isCleanupInProgress = false;
        }
    }

    private async Task CancelMatchmakingInternalAsync(bool notifyCancelled)
    {
        if (_isCancelling)
        {
            Debug.LogWarning("[Matchmaking] CancelMatchmaking already in progress, waiting for cleanup...");
            return;
        }

        _isCancelling = true;
        _isCleanupInProgress = true;
        CancelCurrentMatchmakingOperation();

        Debug.Log("[Matchmaking] CancelMatchmaking - Start");
        UpdateStatus("취소 중...");
        AudioManager.Instance?.PlayUi(_cancelAudioCue);
        ActiveMatchReconnectStore.Clear();

        StopMonitoringGameState();
        UnsubscribeClientConnectionState();

        try
        {
            await StopNetworkConnectionIfAnyAsync();
            await LeaveCurrentUgsSessionIfAnyAsync("매칭 취소");
        }
        catch (Exception ex)
        {
            Debug.LogError($"[Matchmaking] Error during cancel: {ex.Message}");
        }
        finally
        {
            ResetState();

            if (AppRoot.TryGet(out AppRoot appRoot))
            {
                appRoot.LoadingScreen.HideImmediate();
            }

            if (GameStartCountdownView.TryGetSceneView(out GameStartCountdownView countdownView))
            {
                countdownView.HideImmediate();
            }

            _isCancelling = false;
            _isCleanupInProgress = false;

            if (notifyCancelled)
            {
                OnMatchmakingCancelled?.Invoke();
            }

            Debug.Log("[Matchmaking] CancelMatchmaking - Complete");
        }
    }

    /// <summary>
    /// 서버에서 매칭 완료 알림이 왔을 때 호출
    /// </summary>
    public void HandleMatchComplete()
    {
        Debug.Log("[Matchmaking] 매칭 완료!");
        UpdateStatus("매칭완료!");
        AudioManager.Instance?.PlayUi(_matchCompleteAudioCue);
        SaveActiveMatchReconnectState(true);
        MatchCompleted?.Invoke();
    }

    /// <summary>
    /// 게임 시작 즉시 내부 매칭 상태를 갱신합니다.
    /// </summary>
    public void HandleGameStartedImmediate()
    {
        if (_hasGameStartNotified)
        {
            return;
        }

        _hasGameStartNotified = true;
        _currentState = MatchmakingState.Completed;
        SetInternalStatus("게임 시작!");
        AudioManager.Instance?.PlayUi(_gameStartedAudioCue);
        OnMatchmakingSuccess?.Invoke();
        MarkActiveMatchReconnectStateStarted();
        StopMonitoringGameState();
    }

    /// <summary>
    /// 서버의 씬 전환 시 호출
    /// </summary>
    public void OnServerRequestedSceneTransition()
    {
        Debug.Log("[Matchmaking] 서버에서 씬 전환 요청!");
        
        _currentState = MatchmakingState.ConnectingToServer;
        SetInternalStatus("게임 로딩 중...");
        AudioManager.Instance?.PlayUi(_sceneTransitionAudioCue);
        SaveActiveMatchReconnectState(true);

        if (!GameModeCatalog.IsPracticeMode(_currentGameMode) &&
            AppRoot.TryGet(out AppRoot appRoot))
        {
            appRoot.GameReadiness.BeginGameLoading(false);
        }
        
        OnAllPlayersReady?.Invoke();
    }

    public void NotifyAllPlayersReady()
    {
        OnServerRequestedSceneTransition();
    }

    #endregion

    #region Private Methods - Async Matchmaking

    private async Task StartMatchmakingAsync(GameMode mode)
    {
        Debug.Log($"[Matchmaking] StartMatchmaking - Mode: {mode}");

        if (!GameModeCatalog.IsQueueMatchmakingMode(mode))
        {
            Debug.LogError($"[Matchmaking] Invalid mode for matchmaking: {mode}");
            return;
        }

        if (IsGuestRankedBlocked(mode))
        {
            HandleFailure(GUEST_RANKED_BLOCKED_MESSAGE);
            return;
        }

        if (!TryBeginMatchmaking(out int operationId, out CancellationToken cancellationToken))
            return;

        _currentGameMode = mode;
        _targetPlayerCount = GameModeCatalog.GetMaxPlayers(mode, 8);
        _currentCustomRoomSettings = CustomRoomSettings.Disabled;

        UpdateStatus("사용 가능한 서버 검색 중...");

        try
        {
            var serverInfo = await FindAvailableServerAsync(_targetPlayerCount, false, operationId, cancellationToken);
            EnsureOperationIsCurrent(operationId, cancellationToken);
            if (serverInfo == null)
            {
                CompleteMatchmakingOperation(operationId);
                HandleFailure($"사용 가능한 게임 서버가 없습니다 ({_sessionSearchTimeout}초 타임아웃)");
                return;
            }

            SessionInfo sessionInfo = await JoinMatchedSessionAsync(serverInfo.Value, false, operationId, cancellationToken);
            EnsureOperationIsCurrent(operationId, cancellationToken);
            if (sessionInfo == null)
            {
                CompleteMatchmakingOperation(operationId);
                return;
            }

            bool connected = await ConnectToServerAsync(serverInfo.Value, operationId, cancellationToken);
            if (!connected)
            {
                CompleteMatchmakingOperation(operationId);
                return;
            }
        }
        catch (OperationCanceledException)
        {
            Debug.Log($"[Matchmaking] StartMatchmaking 취소됨 - OperationId: {operationId}");
        }
        catch (Exception ex)
        {
            if (IsCurrentOperation(operationId, cancellationToken))
            {
                await LeaveCurrentUgsSessionIfAnyAsync("일반 매칭 예외");
                if (!IsCurrentOperation(operationId, cancellationToken))
                {
                    return;
                }

                CompleteMatchmakingOperation(operationId);
                HandleFailure($"오류: {ex.Message}");
            }
            Debug.LogError($"[Matchmaking] Error: {ex}");
        }
    }

    private async Task CreateCustomRoomAsync(CustomRoomSettings customSettings)
    {
        CustomRoomSettings normalizedSettings = NormalizeCustomRoomSettings(customSettings);
        int playerCount = normalizedSettings.PlayerCount;
        Debug.Log($"[Matchmaking] CreateCustomRoom - PlayerCount: {playerCount}, Bots: {normalizedSettings.BotCount}, Time: {normalizedSettings.GameTimeSeconds}, Map: {normalizedSettings.MapTemplateName}");

        int minPlayers = MIN_CUSTOM_PLAYER_COUNT;
        int maxPlayers = MAX_CUSTOM_PLAYER_COUNT;

        if (playerCount < minPlayers || playerCount > maxPlayers)
        {
            Debug.LogError($"[Matchmaking] Invalid player count: {playerCount}");
            return;
        }

        if (!TryBeginMatchmaking(out int operationId, out CancellationToken cancellationToken))
            return;

        _currentGameMode = GameMode.Custom;
        _targetPlayerCount = playerCount;
        _currentCustomRoomSettings = normalizedSettings;

        UpdateStatus("사용 가능한 서버 검색 중...");

        try
        {
            var serverInfo = await FindAvailableServerAsync(playerCount, true, operationId, cancellationToken);
            EnsureOperationIsCurrent(operationId, cancellationToken);
            if (serverInfo == null)
            {
                CompleteMatchmakingOperation(operationId);
                HandleFailure($"사용 가능한 게임 서버가 없습니다");
                return;
            }

            // 세션에 참가하여 RoomCode 획득
            SessionInfo sessionInfo = await JoinMatchedSessionAsync(serverInfo.Value, true, operationId, cancellationToken);
            EnsureOperationIsCurrent(operationId, cancellationToken);
            if (sessionInfo == null)
            {
                CompleteMatchmakingOperation(operationId);
                return;
            }

            // 서버에 연결 (FishNet 직접 연결)
            bool connected = await ConnectToServerAsync(serverInfo.Value, operationId, cancellationToken);
            if (!connected)
            {
                CompleteMatchmakingOperation(operationId);
                return;
            }
            
            Debug.Log($"[Matchmaking] Created room with code: {_currentRoomCode}, IsCustomGame: {IsCustomGame}");
            OnCustomRoomCreated?.Invoke(_currentRoomCode);
        }
        catch (OperationCanceledException)
        {
            Debug.Log($"[Matchmaking] CreateCustomRoom 취소됨 - OperationId: {operationId}");
        }
        catch (Exception ex)
        {
            if (IsCurrentOperation(operationId, cancellationToken))
            {
                await LeaveCurrentUgsSessionIfAnyAsync("커스텀 방 생성 예외");
                if (!IsCurrentOperation(operationId, cancellationToken))
                {
                    return;
                }

                CompleteMatchmakingOperation(operationId);
                HandleFailure($"오류: {ex.Message}");
            }
            Debug.LogError($"[Matchmaking] Error: {ex}");
        }
    }

    private async Task JoinCustomRoomAsync(string roomCode)
    {
        Debug.Log($"[Matchmaking] JoinCustomRoom - RoomCode: {roomCode}");

        roomCode = roomCode?.ToUpper().Trim() ?? "";

        if (string.IsNullOrEmpty(roomCode) || roomCode.Length != 6)
        {
            HandleFailure("잘못된 방 코드 형식입니다");
            return;
        }

        if (!TryBeginMatchmaking(out int operationId, out CancellationToken cancellationToken))
            return;

        _currentGameMode = GameMode.Custom;
        _currentRoomCode = roomCode;
        _currentCustomRoomSettings = CustomRoomSettings.Disabled;

        UpdateStatus("방 검색 중...");

        try
        {
            // 방 코드로 서버 찾기
            var serverInfo = await FindServerByRoomCodeAsync(roomCode, operationId, cancellationToken);
            EnsureOperationIsCurrent(operationId, cancellationToken);
            if (serverInfo == null)
            {
                string failureMessage = string.Equals(_statusMessage, "방 검색 중...", StringComparison.Ordinal)
                    ? "해당 방을 찾을 수 없습니다"
                    : _statusMessage;
                CompleteMatchmakingOperation(operationId);
                HandleFailure(failureMessage);
                CancelAndReturnToLobby();
                return;
            }

            bool connected = await ConnectToServerAsync(serverInfo.Value, operationId, cancellationToken);
            if (!connected)
            {
                CompleteMatchmakingOperation(operationId);
                return;
            }

            OnRoomJoined?.Invoke(roomCode);
        }
        catch (OperationCanceledException)
        {
            Debug.Log($"[Matchmaking] JoinCustomRoom 취소됨 - OperationId: {operationId}");
        }
        catch (Exception ex)
        {
            if (IsCurrentOperation(operationId, cancellationToken))
            {
                await LeaveCurrentUgsSessionIfAnyAsync("커스텀 방 참가 예외");
                if (!IsCurrentOperation(operationId, cancellationToken))
                {
                    return;
                }

                CompleteMatchmakingOperation(operationId);
                HandleFailure($"오류: {ex.Message}");
            }
            Debug.LogError($"[Matchmaking] Error: {ex}");
        }
    }

    private async Task StartPracticeModeAsync(CustomRoomSettings practiceSettings)
    {
        Debug.Log($"[Matchmaking] StartPracticeMode with Yak Transport (Offline) - Map: {practiceSettings.MapTemplateName}");
        bool isTutorialMode = _isPreparedTutorialMode;

        if (!TryBeginMatchmaking(out int operationId, out CancellationToken cancellationToken))
        {
            return;
        }

        _currentState = MatchmakingState.ConnectingToServer;
        _currentGameMode = GameMode.PracticeRange;
        _targetPlayerCount = 1;
        _currentCustomRoomSettings = practiceSettings;
        UpdateStatus(isTutorialMode ? "튜토리얼 준비 중..." : "연습장 준비 중...");

        try
        {
            await StartOfflinePracticeMode(practiceSettings, operationId, cancellationToken, isTutorialMode);
        }
        catch (OperationCanceledException)
        {
            Debug.Log($"[Matchmaking] PracticeMode 시작 취소됨 - OperationId: {operationId}");
        }
        catch (Exception ex)
        {
            if (IsCurrentOperation(operationId, cancellationToken))
            {
                CompleteMatchmakingOperation(operationId);
                HandleFailure($"오류: {ex.Message}");
            }
            Debug.LogError($"[Matchmaking] Error: {ex}");
        }
    }

    /// <summary>
    /// Yak Transport를 사용한 오프라인 연습장 모드 시작
    /// </summary>
    private async Task StartOfflinePracticeMode(CustomRoomSettings practiceSettings, int operationId, CancellationToken cancellationToken, bool isTutorialMode)
    {
        Debug.Log(isTutorialMode
            ? "[Matchmaking] Starting tutorial mode with Yak Transport"
            : "[Matchmaking] Starting offline practice mode with Yak Transport");
        EnsureOperationIsCurrent(operationId, cancellationToken);

        FishNet.Managing.NetworkManager fishnetNetworkManager = InstanceFinder.NetworkManager;
        if (fishnetNetworkManager == null && _networkManagerPrefab != null)
        {
            Debug.Log("[Matchmaking] Creating NetworkManager from prefab...");
            GameObject go = Instantiate(_networkManagerPrefab);
            go.name = "FishNetNetworkManager";
            DontDestroyOnLoad(go);

            await Task.Delay(200, cancellationToken);
            EnsureOperationIsCurrent(operationId, cancellationToken);
            fishnetNetworkManager = go.GetComponent<FishNet.Managing.NetworkManager>();
        }

        if (fishnetNetworkManager == null)
        {
            CompleteMatchmakingOperation(operationId);
            HandleFailure("NetworkManager를 찾을 수 없습니다.");
            return;
        }

        if (!TransportUtils.SwitchToYakTransport(fishnetNetworkManager))
        {
            CompleteMatchmakingOperation(operationId);
            HandleFailure("Yak Transport를 찾을 수 없습니다. Fish-Net Pro와 Yak Transport가 필요합니다.");
            return;
        }

        _pendingGameConnection = CreatePracticeConnectionInfo(practiceSettings, isTutorialMode);

        if (NetworkManager.Instance == null)
        {
            CompleteMatchmakingOperation(operationId);
            HandleFailure("Project NetworkManager를 찾을 수 없습니다.");
            return;
        }

        NetworkManager.Instance.SetConnectionInfo(_pendingGameConnection.Value);

        _currentState = MatchmakingState.WaitingForPlayers;
        SetInternalStatus(isTutorialMode ? "튜토리얼 로딩 중..." : "연습장 로딩 중...");

        bool sceneLoaded = await LoadPracticeSceneAsync(cancellationToken, isTutorialMode);
        EnsureOperationIsCurrent(operationId, cancellationToken);
        if (!sceneLoaded)
        {
            CompleteMatchmakingOperation(operationId);
            HandleFailure(isTutorialMode ? "튜토리얼 씬 로드에 실패했습니다." : "연습장 씬 로드에 실패했습니다.");
            return;
        }

        bool serverStarted = await NetworkManager.Instance.StartGameServer(_pendingGameConnection.Value);
        EnsureOperationIsCurrent(operationId, cancellationToken);
        if (!serverStarted)
        {
            CompleteMatchmakingOperation(operationId);
            HandleFailure(isTutorialMode ? "튜토리얼 서버를 시작하지 못했습니다." : "연습장 서버를 시작하지 못했습니다.");
            return;
        }

        SpawnPracticeModeManagerIfNeeded();

        _currentState = MatchmakingState.InGame;
        _currentPlayersInLobby = 1;
        OnPlayerCountChanged?.Invoke(_currentPlayersInLobby, _targetPlayerCount);
        SetInternalStatus(isTutorialMode ? "튜토리얼 시작됨" : "연습장 시작됨");
    }

    private GameConnectionInfo CreatePracticeConnectionInfo(CustomRoomSettings practiceSettings, bool isTutorialMode)
    {
        return new GameConnectionInfo
        {
            SessionName = isTutorialMode ? "TutorialMode" : "PracticeMode",
            ServerInfo = new ServerInfo
            {
                ServerId = isTutorialMode ? "offline-tutorial" : "offline-practice",
                IpAddress = "localhost",
                Port = 7777,
                Region = "Offline"
            },
            GameMode = GameMode.PracticeRange,
            MaxPlayers = 1,
            DirectServerIP = "localhost",
            DirectServerPort = 7777,
            RoomCode = string.Empty,
            CustomSettings = practiceSettings
        };
    }

    private void SpawnPracticeModeManagerIfNeeded()
    {
        if (InstanceFinder.ServerManager == null || !InstanceFinder.ServerManager.Started)
        {
            Debug.LogError("[Matchmaking] ServerManager가 시작되지 않아 PracticeModeManager를 스폰할 수 없습니다.");
            return;
        }

        PracticeModeManager existingPracticeModeManager =
            FindFirstObjectByType<PracticeModeManager>(FindObjectsInactive.Include);

        if (existingPracticeModeManager != null)
        {
            NetworkObject existingNetworkObject = existingPracticeModeManager.NetworkObject;
            if (existingNetworkObject != null && existingNetworkObject.IsSpawned)
            {
                Debug.Log("[Matchmaking] PracticeModeManager가 이미 스폰되어 추가 생성하지 않습니다.");
                return;
            }

            if (existingNetworkObject != null)
            {
                Debug.Log("[Matchmaking] 기존 PracticeModeManager 인스턴스를 네트워크 스폰합니다.");
                InstanceFinder.ServerManager.Spawn(existingNetworkObject);
                return;
            }

            Debug.LogWarning("[Matchmaking] 기존 PracticeModeManager에서 NetworkObject를 찾지 못했습니다. 프리팹으로 생성합니다.");
        }

        if (_practiceModeManagerPrefab == null)
        {
            Debug.LogError("[Matchmaking] PracticeModeManagerPrefab이 할당되지 않았습니다.");
            return;
        }

        Debug.Log("[Matchmaking] PracticeModeManager 프리팹을 새로 스폰합니다.");
        NetworkObject practiceModeManager = Instantiate(_practiceModeManagerPrefab);
        InstanceFinder.ServerManager.Spawn(practiceModeManager);
    }

    private async Task<bool> LoadPracticeSceneAsync(CancellationToken cancellationToken, bool isTutorialMode)
    {
        if (!AppRoot.TryGet(out AppRoot appRoot))
        {
            return false;
        }

        SceneTransitionResult result = await appRoot.SceneTransitions.GoToLocalAsync(
            isTutorialMode ? SceneRouteId.Tutorial : SceneRouteId.GamePlay,
            LoadingPresentation.ForGameTransition(isTutorialMode ? "튜토리얼 씬 로딩 중..." : "연습장 씬 로딩 중..."),
            false,
            cancellationToken);
        return result.Success;
    }


    #endregion

    #region Private Methods - Server Discovery

    private async Task<SessionInfo> JoinMatchedSessionAsync(
        ServerInfo serverInfo,
        bool captureRoomCode,
        int operationId,
        CancellationToken cancellationToken)
    {
        EnsureOperationIsCurrent(operationId, cancellationToken);

        if (UnityLobbyManager.Instance == null)
        {
            HandleFailure("Unity Lobby Manager를 찾을 수 없습니다.");
            return null;
        }

        if (string.IsNullOrWhiteSpace(serverInfo.ServerId))
        {
            HandleFailure("참가할 Unity Session ID가 비어 있습니다.");
            return null;
        }

        if (!UnityLobbyManager.Instance.IsInitialized)
        {
            bool initialized = await UnityLobbyManager.Instance.Initialize();
            EnsureOperationIsCurrent(operationId, cancellationToken);
            if (!initialized)
            {
                HandleFailure("Unity Services 초기화에 실패했습니다.");
                return null;
            }
        }

        if (UnityLobbyManager.Instance.IsInSession)
        {
            await LeaveCurrentUgsSessionIfAnyAsync("새 Unity Session 참가 전 기존 세션 정리");
        }
        EnsureOperationIsCurrent(operationId, cancellationToken);

        Debug.Log($"[Matchmaking] Unity Session 참가 시도 - ServerId: {serverInfo.ServerId}");
        SessionInfo sessionInfo = await UnityLobbyManager.Instance.JoinSessionById(serverInfo.ServerId);
        if (!IsCurrentOperation(operationId, cancellationToken))
        {
            if (sessionInfo != null)
            {
                await UnityLobbyManager.Instance.LeaveSessionIfCurrent(sessionInfo.SessionId);
            }

            throw new OperationCanceledException(cancellationToken);
        }

        if (sessionInfo == null)
        {
            HandleFailure("Unity Session 참가에 실패했습니다.");
            Debug.LogWarning($"[Matchmaking] JoinSessionById 실패 - ServerId: {serverInfo.ServerId}");
            return null;
        }

        _currentSessionId = sessionInfo.SessionId;

        Debug.Log($"[Matchmaking] Unity Session 참가 성공 - SessionId: {sessionInfo.SessionId}, SessionCode: {sessionInfo.SessionCode}, RoomCode: {sessionInfo.RoomCode}, Players: {sessionInfo.CurrentPlayers}/{sessionInfo.MaxPlayers}");

        if (captureRoomCode)
        {
            if (!string.IsNullOrEmpty(sessionInfo.RoomCode))
            {
                _currentRoomCode = sessionInfo.RoomCode;
                _roomCodeToSessionMap[_currentRoomCode] = serverInfo.ServerId;
                _sessionToRoomCodeMap[serverInfo.ServerId] = _currentRoomCode;
                Debug.Log($"[Matchmaking] RoomCode 설정 완료: {_currentRoomCode}");
            }
            else
            {
                Debug.LogWarning("[Matchmaking] sessionInfo.RoomCode가 비어있습니다!");
            }
        }

        return sessionInfo;
    }

    private async Task LeaveCurrentUgsSessionIfAnyAsync(string reason)
    {
        if (UnityLobbyManager.Instance == null || !UnityLobbyManager.Instance.IsInSession)
        {
            return;
        }

        try
        {
            Debug.Log($"[Matchmaking] Unity Session 나가기 - Reason: {reason}");
            await UnityLobbyManager.Instance.LeaveSession();
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Matchmaking] Unity Session 나가기 실패: {ex.Message}");
        }
        finally
        {
            _currentSessionId = null;
        }
    }

    /// <summary>
    /// 사용 가능한 서버 검색
    /// Unity Sessions API를 우선 사용하고, 실패 시 ServerPoolConfig 사용
    /// </summary>
    private async Task<ServerInfo?> FindAvailableServerAsync(
        int targetPlayerCount,
        bool requireUnassignedEmptySession,
        int operationId,
        CancellationToken cancellationToken)
    {
        float elapsedTime = 0f;
        int attemptCount = 0;

        while (elapsedTime < _sessionSearchTimeout && IsCurrentOperation(operationId, cancellationToken))
        {
            attemptCount++;
            Debug.Log($"[Matchmaking] Server search attempt {attemptCount}");

            try
            {
                // 1. Unity Sessions API로 검색 시도 (초기화 대기)
                if (UnityLobbyManager.Instance != null)
                {
                    // 초기화되지 않았으면 초기화 시도
                    if (!UnityLobbyManager.Instance.IsInitialized)
                    {
                        Debug.Log("[Matchmaking] UnityLobbyManager 초기화 대기 중...");
                        await UnityLobbyManager.Instance.Initialize();
                        EnsureOperationIsCurrent(operationId, cancellationToken);
                    }

                    if (UnityLobbyManager.Instance.IsInitialized)
                    {
                        var gameMode = GameModeCatalog.GetModeId(_currentGameMode);
                        Debug.Log($"[Matchmaking] Unity Sessions 검색 중... GameMode: {gameMode}");
                        var sessions = await UnityLobbyManager.Instance.QuerySessions(gameMode);
                        EnsureOperationIsCurrent(operationId, cancellationToken);
                        
                        if (sessions != null && sessions.Count > 0)
                        {
                            Debug.Log($"[Matchmaking] {sessions.Count}개의 세션 발견!");
                            SessionInfo bestSession = SelectBestJoinableSession(sessions, gameMode, targetPlayerCount, requireUnassignedEmptySession);
                            if (bestSession != null)
                            {
                                Debug.Log($"[Matchmaking] 선택된 세션: {bestSession.SessionName} at {bestSession.ServerIp}:{bestSession.ServerPort}, Players={bestSession.CurrentPlayers}/{bestSession.MaxPlayers}, GameMode={bestSession.GameMode}");
                                return new ServerInfo
                                {
                                    ServerId = bestSession.SessionId,
                                    IpAddress = bestSession.ServerIp,
                                    Port = bestSession.ServerPort,
                                    Region = "Unity Sessions"
                                };
                            }

                            Debug.Log("[Matchmaking] 참가 조건에 맞는 세션이 없습니다.");
                        }
                        else
                        {
                            Debug.Log("[Matchmaking] Unity Sessions에서 세션을 찾지 못함");
                        }
                    }
                }

                // Unity Sessions에서 못 찾으면 재시도
                Debug.Log($"[Matchmaking] No server found on attempt {attemptCount}, waiting {_sessionSearchInterval}s...");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Matchmaking] Search attempt {attemptCount} failed: {ex.Message}");
            }

            await Task.Delay((int)(_sessionSearchInterval * 1000), cancellationToken);
            elapsedTime += _sessionSearchInterval;
        }

        if (!IsCurrentOperation(operationId, cancellationToken))
        {
            Debug.Log("[Matchmaking] Server search cancelled by user.");
            return null;
        }

        Debug.LogWarning($"[Matchmaking] Server search timed out after {_sessionSearchTimeout}s");
        return null;
    }

    /// <summary>
    /// 방 코드로 서버를 검색합니다.
    /// Unity Sessions API의 JoinSessionByCode 사용
    /// </summary>
    private async Task<ServerInfo?> FindServerByRoomCodeAsync(
        string roomCode,
        int operationId,
        CancellationToken cancellationToken)
    {
        float elapsedTime = 0f;
        int attemptCount = 0;

        while (elapsedTime < _sessionSearchTimeout && IsCurrentOperation(operationId, cancellationToken))
        {
            attemptCount++;
            Debug.Log($"[Matchmaking] Room code search attempt {attemptCount}: {roomCode}");

            try
            {
                // Unity Sessions API의 JoinSessionByCode 사용
                if (UnityLobbyManager.Instance != null)
                {
                    if (!UnityLobbyManager.Instance.IsInitialized)
                    {
                        await UnityLobbyManager.Instance.Initialize();
                        EnsureOperationIsCurrent(operationId, cancellationToken);
                    }

                    Debug.Log($"[Matchmaking] Calling JoinSessionByCode with code: {roomCode}");
                    var session = await UnityLobbyManager.Instance.JoinSessionByCode(roomCode);
                    if (!IsCurrentOperation(operationId, cancellationToken))
                    {
                        if (session != null)
                        {
                            await UnityLobbyManager.Instance.LeaveSessionIfCurrent(session.SessionId);
                        }

                        throw new OperationCanceledException(cancellationToken);
                    }
                    
                    if (session != null)
                    {
                        if (!IsJoinableWaitingSession(session))
                        {
                            Debug.LogWarning($"[Matchmaking] Room code session rejected: 진행 중 또는 종료된 세션입니다. GameState={session.GameState}, Started={session.IsGameStarted}, Ended={session.IsGameEnded}");
                            await LeaveCurrentUgsSessionIfAnyAsync("방 코드 세션이 참가 가능 상태가 아님");
                            UpdateStatus("이미 진행 중이거나 종료된 방입니다.");
                            return null;
                        }

                        if (session.HasIdentityVerificationReady && !session.IsIdentityVerificationReady)
                        {
                            string reason = string.IsNullOrWhiteSpace(session.IdentityVerificationStatus)
                                ? "인증 백엔드가 준비되지 않은 서버입니다."
                                : session.IdentityVerificationStatus;
                            Debug.LogWarning($"[Matchmaking] Room code session rejected: Auth backend unavailable. Reason={reason}");
                            await LeaveCurrentUgsSessionIfAnyAsync("방 코드 세션 인증 백엔드가 준비되지 않음");
                            UpdateStatus(reason);
                            await Task.Delay((int)(_sessionSearchInterval * 1000), cancellationToken);
                            elapsedTime += _sessionSearchInterval;
                            continue;
                        }

                        Debug.Log($"[Matchmaking] Found session by code: {session.SessionName} at {session.ServerIp}:{session.ServerPort}");
                        _currentSessionId = session.SessionId;
                        _currentRoomCode = roomCode;
                        if (session.MaxPlayers > 0)
                        {
                            _targetPlayerCount = session.MaxPlayers;
                        }
                        else
                        {
                            _targetPlayerCount = GameModeCatalog.GetMaxPlayers(GameMode.Custom, 8);
                        }

                        if (session.CustomGameTimeSeconds > 0 || !string.IsNullOrWhiteSpace(session.CustomMapTemplate) || session.CustomBotCount > 0)
                        {
                            _currentCustomRoomSettings = NormalizeCustomRoomSettings(new CustomRoomSettings
                            {
                                IsEnabled = true,
                                PlayerCount = _targetPlayerCount > 0 ? _targetPlayerCount : session.MaxPlayers,
                                BotCount = session.CustomBotCount,
                                GameTimeSeconds = session.CustomGameTimeSeconds,
                                MapTemplateName = session.CustomMapTemplate
                            });
                        }
                        
                        return new ServerInfo
                        {
                            ServerId = session.SessionId,
                            IpAddress = session.ServerIp,
                            Port = session.ServerPort,
                            Region = "Unity Sessions"
                        };
                    }
                    else
                    {
                        Debug.Log($"[Matchmaking] JoinSessionByCode returned null for code: {roomCode}");
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Matchmaking] Room code search failed: {ex.Message}");
            }

            await Task.Delay((int)(_sessionSearchInterval * 1000), cancellationToken);
            elapsedTime += _sessionSearchInterval;
        }

        if (!IsCurrentOperation(operationId, cancellationToken))
        {
            Debug.Log("[Matchmaking] Room code search cancelled by user.");
            return null;
        }

        Debug.LogWarning($"[Matchmaking] Room code '{roomCode}' not found after {_sessionSearchTimeout}s");
        return null;
    }

    #endregion

    #region Private Methods - Connection

    /// <summary>
    /// 서버에 연결합니다 (직접 IP/Port 연결)
    /// </summary>
    private async Task<bool> ConnectToServerAsync(ServerInfo serverInfo, int operationId, CancellationToken cancellationToken)
    {
        EnsureOperationIsCurrent(operationId, cancellationToken);
        _currentState = MatchmakingState.ConnectingToServer;
        UpdateStatus("서버에 연결 중...");

        string resolvedClientAddress = ResolveClientAddress(serverInfo.IpAddress);

        _pendingGameConnection = new GameConnectionInfo
        {
            SessionName = serverInfo.ServerId,
            ServerInfo = serverInfo,
            GameMode = _currentGameMode,
            MaxPlayers = _targetPlayerCount,
            DirectServerIP = resolvedClientAddress,
            DirectServerPort = serverInfo.Port,
            RoomCode = _currentRoomCode,
            CustomSettings = (_currentGameMode == GameMode.Custom && _currentCustomRoomSettings.IsEnabled)
                ? _currentCustomRoomSettings
                : CustomRoomSettings.Disabled
        };

        // NetworkManager에 연결 정보 전달
        if (NetworkManager.Instance == null)
        {
            await LeaveCurrentUgsSessionIfAnyAsync("Project NetworkManager 없음");
            EnsureOperationIsCurrent(operationId, cancellationToken);
            HandleFailure("Project NetworkManager를 찾을 수 없습니다.");
            return false;
        }

        NetworkManager.Instance.SetConnectionInfo(_pendingGameConnection.Value);
        Debug.Log($"[Matchmaking] Connecting to server: {resolvedClientAddress}:{serverInfo.Port}");

        try
        {
            UnsubscribeClientConnectionState();

            bool clientStarted = await NetworkManager.Instance.JoinGameServer(_pendingGameConnection.Value);
            EnsureOperationIsCurrent(operationId, cancellationToken);
            if (!clientStarted)
            {
                await LeaveCurrentUgsSessionIfAnyAsync("Fish-Net 클라이언트 시작 실패");
                EnsureOperationIsCurrent(operationId, cancellationToken);
                HandleFailure("서버 연결 시작에 실패했습니다.");
                return false;
            }

            if (InstanceFinder.ClientManager != null)
            {
                InstanceFinder.ClientManager.OnClientConnectionState += OnClientConnectionStateChanged;
            }

            // 연결 완료 대기 (타임아웃)
            float elapsed = 0f;
            while (!InstanceFinder.IsClientStarted && elapsed < _connectionTimeout)
            {
                await Task.Delay(100, cancellationToken);
                EnsureOperationIsCurrent(operationId, cancellationToken);
                elapsed += 0.1f;
            }

            if (!InstanceFinder.IsClientStarted)
            {
                UnsubscribeClientConnectionState();
                await LeaveCurrentUgsSessionIfAnyAsync("Fish-Net 서버 연결 시간 초과");
                EnsureOperationIsCurrent(operationId, cancellationToken);
                HandleFailure("서버 연결 시간 초과");
                return false;
            }

            bool isIdentityVerified = await VerifyIdentityBeforeWaitingStateAsync(operationId, cancellationToken);
            EnsureOperationIsCurrent(operationId, cancellationToken);
            if (!isIdentityVerified)
            {
                UnsubscribeClientConnectionState();

                if (InstanceFinder.ClientManager != null && InstanceFinder.IsClientStarted)
                {
                    InstanceFinder.ClientManager.StopConnection();
                }

                string failReason = string.IsNullOrWhiteSpace(_statusMessage)
                    ? "신원 검증에 실패했습니다."
                    : _statusMessage;
                await LeaveCurrentUgsSessionIfAnyAsync("신원 검증 실패");
                EnsureOperationIsCurrent(operationId, cancellationToken);
                HandleFailure(failReason);
                return false;
            }

            NetworkManager.Instance.SendGameModeInfoAfterIdentityVerified();
            SaveActiveMatchReconnectState(false);

            _currentState = MatchmakingState.WaitingForPlayers;
            UpdateStatus("플레이어 대기 중...");
            Debug.Log("[Matchmaking] 서버 연결 성공!");
            
            StartMonitoringGameState();
            
            // 세션 병합 모니터링 시작 (Custom 모드 제외)
            StartSessionConsolidation();
            return true;
        }
        catch (OperationCanceledException)
        {
            UnsubscribeClientConnectionState();
            throw;
        }
        catch (Exception ex)
        {
            UnsubscribeClientConnectionState();
            if (IsCurrentOperation(operationId, cancellationToken))
            {
                await LeaveCurrentUgsSessionIfAnyAsync("Fish-Net 연결 예외");
                if (!IsCurrentOperation(operationId, cancellationToken))
                {
                    return false;
                }

                HandleFailure($"연결 오류: {ex.Message}");
            }
            Debug.LogError($"[Matchmaking] Connection error: {ex}");
            return false;
        }
    }

    private void OnClientConnectionStateChanged(FishNet.Transporting.ClientConnectionStateArgs args)
    {
        Debug.Log($"[Matchmaking] Client connection state: {args.ConnectionState}");

        switch (args.ConnectionState)
        {
            case LocalConnectionState.Started:
                // 실제 인원 수는 서버 권한 GameStateManager의 SyncVar를 기준으로 갱신합니다.
                break;

            case LocalConnectionState.Stopped:
                if (AutoReconnectManager.IsReconnectInProgress ||
                    AutoReconnectManager.HasPendingStartedMatchForCurrentUser())
                {
                    Debug.Log("[Matchmaking] 자동 재접속 대상 연결 종료이므로 일반 매칭 실패 처리를 건너뜁니다.");
                    break;
                }

                bool shouldHandleDisconnect =
                    _currentState == MatchmakingState.ConnectingToServer ||
                    _currentState == MatchmakingState.WaitingForPlayers;
                if (shouldHandleDisconnect && !_isCancelling)
                {
                    _ = LeaveCurrentUgsSessionIfAnyAsync("Fish-Net 클라이언트 연결 종료 감지");
                    HandleFailure(LOBBY_RETURN_DISCONNECT_MESSAGE);
                    QueueLobbyRestrictionMessage(LOBBY_RETURN_DISCONNECT_MESSAGE);
                    ReturnToLobbyAfterDisconnect();
                }
                break;
        }
    }

    #endregion

    #region Private Methods - Identity Verification

    private async Task<bool> VerifyIdentityBeforeWaitingStateAsync(int operationId, CancellationToken cancellationToken)
    {
        EnsureOperationIsCurrent(operationId, cancellationToken);

        if (_currentGameMode == GameMode.PracticeRange)
        {
            return true;
        }

        if (!ServiceLocator.TryGet<IAuthService>(out IAuthService authService) || authService == null || !authService.IsSignedIn)
        {
            UpdateStatus("로그인 정보가 없어 신원 검증을 진행할 수 없습니다.");
            Debug.LogWarning("[Matchmaking] AuthService가 없거나 로그인 상태가 아닙니다.");
            return false;
        }

        string idToken = await authService.GetIdTokenAsync();
        EnsureOperationIsCurrent(operationId, cancellationToken);
        if (string.IsNullOrWhiteSpace(idToken))
        {
            UpdateStatus("ID Token을 가져오지 못해 신원 검증에 실패했습니다.");
            Debug.LogWarning("[Matchmaking] ID Token이 비어 있습니다.");
            return false;
        }

        GameStateManager gameStateManager = await WaitForSpawnedGameStateManagerAsync(_connectionTimeout, operationId, cancellationToken);
        EnsureOperationIsCurrent(operationId, cancellationToken);
        if (gameStateManager == null)
        {
            UpdateStatus("GameStateManager를 찾지 못해 신원 검증을 진행할 수 없습니다.");
            Debug.LogWarning("[Matchmaking] GameStateManager 대기 시간 초과");
            return false;
        }

        float timeoutSeconds = Mathf.Max(IDENTITY_VERIFICATION_TIMEOUT_SECONDS, _connectionTimeout);
        for (int attempt = 0; attempt <= IDENTITY_VERIFICATION_MAX_RETRY_COUNT; attempt++)
        {
            bool isVerified = await gameStateManager.VerifyIdentityOnServerAsync(idToken, timeoutSeconds);
            EnsureOperationIsCurrent(operationId, cancellationToken);
            if (isVerified)
            {
                Debug.Log("[Matchmaking] 로비 진입 전 신원 검증 완료");
                return true;
            }

            string reason = string.IsNullOrWhiteSpace(gameStateManager.LastIdentityVerificationErrorMessage)
                ? "서버에서 신원 검증에 실패했습니다."
                : gameStateManager.LastIdentityVerificationErrorMessage;
            bool isRetryableFailure = IsRetryableIdentityVerificationFailure(reason);
            bool canRetry = isRetryableFailure && attempt < IDENTITY_VERIFICATION_MAX_RETRY_COUNT;
            int displayAttempt = attempt + 1;

            if (!canRetry)
            {
                UpdateStatus(reason);
                Debug.LogWarning($"[Matchmaking] 신원 검증 실패: {reason}");
                return false;
            }

            Debug.LogWarning($"[Matchmaking] 신원 검증 재시도 예정 ({displayAttempt}/{IDENTITY_VERIFICATION_MAX_RETRY_COUNT + 1}). Reason={reason}");
            await Task.Delay(IDENTITY_VERIFICATION_RETRY_DELAY_MS, cancellationToken);
        }

        UpdateStatus("신원 검증에 실패했습니다.");
        return false;
    }

    private static bool IsRetryableIdentityVerificationFailure(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return false;
        }

        return reason.Contains("시간 초과", StringComparison.Ordinal) ||
               reason.Contains("Request timeout", StringComparison.OrdinalIgnoreCase) ||
               BackendIdentityVerificationService.IsInfrastructureFailureMessage(reason);
    }

    private async Task<GameStateManager> WaitForSpawnedGameStateManagerAsync(
        float timeoutSeconds,
        int operationId,
        CancellationToken cancellationToken)
    {
        float elapsed = 0f;
        while (elapsed < timeoutSeconds)
        {
            EnsureOperationIsCurrent(operationId, cancellationToken);
            GameStateManager gameStateManager = GameStateManager.Instance;
            if (gameStateManager != null &&
                gameStateManager.NetworkObject != null &&
                gameStateManager.NetworkObject.IsSpawned)
            {
                return gameStateManager;
            }

            await Task.Delay(100, cancellationToken);
            elapsed += 0.1f;
        }

        return null;
    }

    #endregion

    #region Private Methods - GameState Monitoring

    /// <summary>
    /// GameState 모니터링 시작 (Fusion MonitorGameStateCoroutine 동등)
    /// </summary>
    private void StartMonitoringGameState()
    {
        if (_isMonitoringGameState) return;
        _isMonitoringGameState = true;
        _gameStateMonitorCoroutine = StartCoroutine(MonitorGameStateCoroutine());
    }

    /// <summary>
    /// GameState 모니터링 중지
    /// </summary>
    private void StopMonitoringGameState()
    {
        if (_gameStateMonitorCoroutine != null)
        {
            StopCoroutine(_gameStateMonitorCoroutine);
            _gameStateMonitorCoroutine = null;
        }
        _isMonitoringGameState = false;
    }

    /// <summary>
    /// GameState 모니터링 코루틴 (플레이어 수 추적, 게임 시작 감지)
    /// </summary>
    private IEnumerator MonitorGameStateCoroutine()
    {
        GameStateManager gsm = null;
        float maxWaitTime = 30f;
        float waitTime = 0f;
        float checkInterval = 0.5f;

        // GameStateManager 대기
        while (gsm == null && waitTime < maxWaitTime)
        {
            gsm = GameStateManager.Instance;
            if (gsm == null || gsm.NetworkObject == null || !gsm.NetworkObject.IsSpawned)
            {
                gsm = null;
                waitTime += checkInterval;
                yield return new WaitForSeconds(checkInterval);
            }
        }

        if (gsm == null)
        {
            Debug.LogError("[Matchmaking] GameStateManager를 찾을 수 없습니다!");
            HandleFailure("GameStateManager를 찾을 수 없습니다.");
            _isMonitoringGameState = false;
            yield break;
        }

        Debug.Log("[Matchmaking] GameStateManager 발견. 모니터링 시작.");

        // 게임 상태 모니터링
        while (_isMonitoringGameState)
        {
            if (gsm == null || gsm.NetworkObject == null || !gsm.NetworkObject.IsSpawned)
            {
                Debug.LogWarning("[Matchmaking] GameStateManager가 유효하지 않음");
                break;
            }

            int currentPlayerCount = gsm.ConnectedPlayers.Value;
            int targetPlayerCount = gsm.TargetPlayerCount.Value;

            // 플레이어 수 변경 감지
            if (currentPlayerCount != _currentPlayersInLobby || targetPlayerCount != _targetPlayerCount)
            {
                Debug.Log($"[Matchmaking] Player count changed: {_currentPlayersInLobby}/{_targetPlayerCount} -> {currentPlayerCount}/{targetPlayerCount}");
                _currentPlayersInLobby = currentPlayerCount;
                _targetPlayerCount = targetPlayerCount;
                OnPlayerCountChanged?.Invoke(_currentPlayersInLobby, _targetPlayerCount);
            }

            // 게임 시작 감지
            if (gsm.IsGameStarted)
            {
                Debug.Log("[Matchmaking] 게임 시작됨! 즉시 UI 갱신 처리.");
                HandleGameStartedImmediate();
                yield break;
            }

            yield return new WaitForSeconds(checkInterval);
        }

        _isMonitoringGameState = false;
    }

    #endregion

    #region Private Methods - Utilities

    private static bool IsGuestRankedBlocked(GameMode mode)
    {
        if (mode != GameMode.Ranked)
        {
            return false;
        }

        if (!ServiceLocator.TryGet<IAuthService>(out IAuthService authService) || authService == null)
        {
            return false;
        }

        return authService.IsSignedIn && authService.IsAnonymous;
    }

    private static SessionInfo SelectBestJoinableSession(
        List<SessionInfo> sessions,
        string requestedGameMode,
        int targetPlayerCount,
        bool requireUnassignedEmptySession)
    {
        if (sessions == null || sessions.Count == 0)
        {
            return null;
        }

        var candidates = new List<SessionInfo>();
        foreach (SessionInfo session in sessions)
        {
            if (!CanUseSessionForMatch(session, requestedGameMode, targetPlayerCount, requireUnassignedEmptySession))
            {
                continue;
            }

            candidates.Add(session);
        }

        candidates.Sort((left, right) =>
            CalculateSessionSelectionScore(right, requestedGameMode)
                .CompareTo(CalculateSessionSelectionScore(left, requestedGameMode)));

        return candidates.Count > 0 ? candidates[0] : null;
    }

    private static bool CanUseSessionForMatch(
        SessionInfo session,
        string requestedGameMode,
        int targetPlayerCount,
        bool requireUnassignedEmptySession)
    {
        if (session == null || !IsJoinableWaitingSession(session))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(session.ServerIp) || session.ServerPort <= 0)
        {
            return false;
        }

        if (session.CurrentPlayers >= session.MaxPlayers)
        {
            return false;
        }

        if (targetPlayerCount > 0 && session.MaxPlayers > 0 && session.MaxPlayers < targetPlayerCount)
        {
            return false;
        }

        if (!requireUnassignedEmptySession)
        {
            return true;
        }

        return session.CurrentPlayers == 0 && IsUnassignedWaitingSession(session);
    }

    private static int CalculateSessionSelectionScore(SessionInfo session, string requestedGameMode)
    {
        int score = 0;
        if (GameModeCatalog.AreSameModeKey(session.GameMode, requestedGameMode))
        {
            score += 10000;
        }
        else if (IsUnassignedWaitingSession(session))
        {
            score += 1000;
        }

        score += Mathf.Clamp(session.CurrentPlayers, 0, 99) * 10;

        if (session.HasIdentityVerificationReady && session.IsIdentityVerificationReady)
        {
            score += 5;
        }

        return score;
    }

    private static bool IsUnassignedWaitingSession(SessionInfo session)
    {
        return session != null &&
               (string.IsNullOrWhiteSpace(session.GameMode) ||
                string.Equals(session.GameMode, "None", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsJoinableWaitingSession(SessionInfo session)
    {
        if (session == null)
        {
            return false;
        }

        if (session.IsGameStarted || session.IsGameEnded)
        {
            return false;
        }

        return string.IsNullOrWhiteSpace(session.GameState) ||
               string.Equals(session.GameState, GameState.WaitingForPlayers.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private void UpdateStatus(string message)
    {
        _statusMessage = message;
        OnMatchmakingUIUpdate?.Invoke(message);
    }

    private void SetInternalStatus(string message)
    {
        _statusMessage = message;
    }

    private void UnsubscribeClientConnectionState()
    {
        if (InstanceFinder.ClientManager != null)
        {
            InstanceFinder.ClientManager.OnClientConnectionState -= OnClientConnectionStateChanged;
        }
    }

    private string ResolveClientAddress(string serverIpAddress)
    {
        if (string.IsNullOrWhiteSpace(serverIpAddress))
        {
            return "localhost";
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (!string.IsNullOrWhiteSpace(_myPublicIp) &&
            string.Equals(serverIpAddress, _myPublicIp, StringComparison.OrdinalIgnoreCase))
        {
            Debug.Log($"[Matchmaking] Detected connection to self (Public IP: {_myPublicIp}). Redirecting to localhost.");
            return "127.0.0.1";
        }
#endif

        return serverIpAddress;
    }
    
    private void HandleFailure(string errorMessage)
    {
        _currentState = MatchmakingState.Failed;
        UpdateStatus(errorMessage);
        OnMatchmakingFailed?.Invoke(errorMessage);
    }

    private async void ReturnToLobbyAfterDisconnect()
    {
        if (_isReturningToLobbyAfterDisconnect)
        {
            return;
        }

        _isReturningToLobbyAfterDisconnect = true;

        try
        {
            await Task.Delay(DISCONNECT_RETURN_DELAY_MS);

            if (!this || !gameObject.scene.IsValid())
            {
                return;
            }

            CancelAndReturnToLobby();
        }
        finally
        {
            _isReturningToLobbyAfterDisconnect = false;
        }
    }

    public static void QueueLobbyRestrictionMessage(string message)
    {
        _pendingLobbyRestrictionMessage = string.IsNullOrWhiteSpace(message)
            ? string.Empty
            : message.Trim();
    }

    public static bool TryConsumePendingLobbyRestrictionMessage(out string message)
    {
        message = _pendingLobbyRestrictionMessage;
        _pendingLobbyRestrictionMessage = string.Empty;
        return !string.IsNullOrWhiteSpace(message);
    }

    private void SaveActiveMatchReconnectState(bool isGameStarted)
    {
        if (!_pendingGameConnection.HasValue)
        {
            return;
        }

        GameConnectionInfo connectionInfo = _pendingGameConnection.Value;
        if (GameModeCatalog.IsPracticeMode(connectionInfo.GameMode))
        {
            return;
        }

        if (!ServiceLocator.TryGet<IAuthService>(out IAuthService authService) ||
            authService == null ||
            !authService.IsSignedIn ||
            string.IsNullOrWhiteSpace(authService.UserId))
        {
            Debug.LogWarning("[Matchmaking] 로그인 UID가 없어 매치 재접속 상태를 저장하지 않습니다.");
            return;
        }

        ActiveMatchReconnectStore.SaveFromConnectionInfo(connectionInfo, authService.UserId, isGameStarted);
    }

    private void MarkActiveMatchReconnectStateStarted()
    {
        if (!ServiceLocator.TryGet<IAuthService>(out IAuthService authService) || authService == null)
        {
            return;
        }

        ActiveMatchReconnectStore.MarkGameStartedForCurrentUser(authService);
    }

    private bool TryBeginMatchmaking(out int operationId, out CancellationToken cancellationToken)
    {
        operationId = 0;
        cancellationToken = default;

        if (_isCleanupInProgress || (_activeCleanupTask != null && !_activeCleanupTask.IsCompleted))
        {
            Debug.LogWarning("[Matchmaking] 이전 매칭 정리 중이라 새 매칭을 시작할 수 없습니다.");
            UpdateStatus("이전 매칭 정리 중입니다. 잠시 후 다시 시도해 주세요.");
            return false;
        }

        if (_isMatchmakingOperationActive || IsMatchmaking)
        {
            Debug.LogWarning($"[Matchmaking] Already in progress. Current state: {_currentState}, ActiveOperation={_isMatchmakingOperationActive}");
            return false;
        }

        if (!AutoReconnectManager.IsReconnectInProgress)
        {
            ActiveMatchReconnectStore.Clear();
        }

        ResetState();

        _matchmakingCancellationSource?.Dispose();
        _matchmakingCancellationSource = new CancellationTokenSource();
        _matchmakingOperationId++;
        _isMatchmakingOperationActive = true;

        operationId = _matchmakingOperationId;
        cancellationToken = _matchmakingCancellationSource.Token;
        _currentState = MatchmakingState.SelectingServer;
        return true;
    }

    private bool IsCurrentOperation(int operationId, CancellationToken cancellationToken)
    {
        return operationId == _matchmakingOperationId &&
               !cancellationToken.IsCancellationRequested &&
               !_isCancelling &&
               !_isCleanupInProgress;
    }

    private void EnsureOperationIsCurrent(int operationId, CancellationToken cancellationToken)
    {
        if (!IsCurrentOperation(operationId, cancellationToken))
        {
            throw new OperationCanceledException(cancellationToken);
        }
    }

    private void CompleteMatchmakingOperation(int operationId)
    {
        if (operationId != _matchmakingOperationId)
        {
            return;
        }

        _matchmakingOperationId++;
        _isMatchmakingOperationActive = false;
        _matchmakingCancellationSource?.Dispose();
        _matchmakingCancellationSource = null;
    }

    private void CancelCurrentMatchmakingOperation()
    {
        _matchmakingOperationId++;
        _isMatchmakingOperationActive = false;

        if (_matchmakingCancellationSource == null)
        {
            return;
        }

        try
        {
            if (!_matchmakingCancellationSource.IsCancellationRequested)
            {
                _matchmakingCancellationSource.Cancel();
            }
        }
        catch (ObjectDisposedException)
        {
            // 이미 정리된 토큰은 무시합니다.
        }
        finally
        {
            _matchmakingCancellationSource.Dispose();
            _matchmakingCancellationSource = null;
        }
    }

    private async Task StopNetworkConnectionIfAnyAsync()
    {
        if (NetworkManager.Instance != null)
        {
            await NetworkManager.Instance.StopConnectionAsync(MATCHMAKING_CONNECTION_STOP_TIMEOUT_MS);
            return;
        }

        if (InstanceFinder.IsServerStarted)
        {
            InstanceFinder.ServerManager.StopConnection(true);
            Debug.Log("[Matchmaking] Server (and Client) connection stopped");
        }
        else if (InstanceFinder.IsClientStarted)
        {
            InstanceFinder.ClientManager.StopConnection();
            Debug.Log("[Matchmaking] Client connection stopped");
        }

        int elapsedMs = 0;
        while ((InstanceFinder.IsServerStarted || InstanceFinder.IsClientStarted) &&
               elapsedMs < MATCHMAKING_CONNECTION_STOP_TIMEOUT_MS)
        {
            await Task.Delay(50);
            elapsedMs += 50;
        }
    }

    private CustomRoomSettings NormalizeCustomRoomSettings(CustomRoomSettings customSettings)
    {
        int minPlayers = MIN_CUSTOM_PLAYER_COUNT;
        int maxPlayers = MAX_CUSTOM_PLAYER_COUNT;

        int playerCount = customSettings.PlayerCount <= 0 ? DEFAULT_CUSTOM_PLAYER_COUNT : customSettings.PlayerCount;
        playerCount = Mathf.Clamp(playerCount, minPlayers, maxPlayers);
        int botCount = Mathf.Clamp(customSettings.BotCount, 0, Mathf.Max(0, playerCount - 1));

        int gameTimeSeconds = customSettings.GameTimeSeconds <= 0
            ? DEFAULT_CUSTOM_GAME_TIME_SECONDS
            : customSettings.GameTimeSeconds;
        gameTimeSeconds = Mathf.Clamp(gameTimeSeconds, MIN_CUSTOM_GAME_TIME_SECONDS, MAX_CUSTOM_GAME_TIME_SECONDS);

        return new CustomRoomSettings
        {
            IsEnabled = customSettings.IsEnabled,
            PlayerCount = playerCount,
            BotCount = botCount,
            GameTimeSeconds = gameTimeSeconds,
            MapTemplateName = string.IsNullOrWhiteSpace(customSettings.MapTemplateName)
                ? string.Empty
                : customSettings.MapTemplateName.Trim()
        };
    }

    private void ResetState()
    {
        Debug.Log($"[Matchmaking] ResetState - Start (Current State: {_currentState})");

        if (!string.IsNullOrEmpty(_currentRoomCode))
        {
            Debug.Log($"[Matchmaking] Clearing room code: {_currentRoomCode}");
            if (_roomCodeToSessionMap.ContainsKey(_currentRoomCode))
            {
                string sessionName = _roomCodeToSessionMap[_currentRoomCode];
                _sessionToRoomCodeMap.Remove(sessionName);
                _roomCodeToSessionMap.Remove(_currentRoomCode);
            }
        }

        _currentState = MatchmakingState.Idle;
        _currentGameMode = GameMode.None;
        _currentRoomCode = null;
        _pendingGameConnection = null;
        _currentPlayersInLobby = 0;
        _targetPlayerCount = 0;
        _currentSessionId = null;
        _preparedGameMode = GameMode.None;
        _preparedPlayerCount = 0;
        _preparedRoomCode = null;
        _isPreparedToCreate = false;
        _preparedCustomRoomSettings = CustomRoomSettings.Disabled;
        _currentCustomRoomSettings = CustomRoomSettings.Disabled;
        _isPreparedTutorialMode = false;
        _availableSessions.Clear();
        _hasGameStartNotified = false;

        // 세션 병합 모니터링 정리
        StopSessionConsolidation();

        UpdateStatus("Idle");
        Debug.Log($"[Matchmaking] ResetState - Complete");
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Debug.Log($"[Matchmaking] OnSceneLoaded - Scene: {scene.name}");

        if (scene.name == _lobbySceneName)
        {
            if (AutoReconnectManager.ShouldDelayLobbyResetForReconnect())
            {
                Debug.Log("[Matchmaking] 진행 중 매치 자동 재접속 대상이므로 로비 진입 정리를 보류합니다.");
                _ = AutoReconnectManager.TryAutoReconnectAsync("MatchmakingManager.OnSceneLoaded");
                return;
            }

            Debug.Log("[Matchmaking] Lobby scene detected - calling ResetForLobbyEntry");
            ResetForLobbyEntry();
        }
        else if (scene.name == _gamePlaySceneName)
        {
            if (_currentState == MatchmakingState.Completed)
            {
                Debug.Log("[Matchmaking] GamePlay scene already handled (Completed), skipping...");
                return;
            }

            Debug.Log($"[Matchmaking] GamePlay scene detected - State: {_currentState}");
            _currentState = MatchmakingState.Completed;
        }
    }

    #endregion

    #region Session Consolidation (세션 병합)

    /// <summary>
    /// 세션 병합 모니터링 시작 - 대기 중 더 나은 세션으로 이동
    /// Custom 모드는 병합하지 않음 (방장이 만든 방이므로)
    /// </summary>
    private void StartSessionConsolidation()
    {
        if (!_sessionConsolidationEnabled)
        {
            Debug.Log("[Matchmaking] SessionConsolidation은 서버 예약/락 구조 적용 전까지 비활성화되어 있습니다.");
            return;
        }

        if (_isConsolidating || _currentGameMode == GameMode.Custom) return;
        
        _isConsolidating = true;
        _sessionConsolidationCoroutine = StartCoroutine(SessionConsolidationCoroutine());
        Debug.Log($"[Matchmaking] SessionConsolidation started for session: {_currentSessionId}");
    }

    private void StopSessionConsolidation()
    {
        if (_sessionConsolidationCoroutine != null)
        {
            StopCoroutine(_sessionConsolidationCoroutine);
            _sessionConsolidationCoroutine = null;
        }
        _isConsolidating = false;
        Debug.Log("[Matchmaking] SessionConsolidation stopped");
    }

    /// <summary>
    /// 대기 중 같은 모드 + 더 많은 인원 세션 발견 시 이동
    /// </summary>
    private IEnumerator SessionConsolidationCoroutine()
    {
        float checkInterval = 3f; // 3초마다 체크

        while (_isConsolidating && _currentState == MatchmakingState.WaitingForPlayers)
        {
            yield return new WaitForSeconds(checkInterval);

            if (_isCancelling || _currentState != MatchmakingState.WaitingForPlayers) break;

            // Unity Sessions에서 세션 목록 검색
            var searchTask = SearchForBetterSession();
            while (!searchTask.IsCompleted) yield return null;

            if (_isCancelling || _isCleanupInProgress || !_isMatchmakingOperationActive || _currentState != MatchmakingState.WaitingForPlayers)
            {
                break;
            }

            if (searchTask.IsFaulted)
            {
                Debug.LogWarning($"[Matchmaking] 세션 병합 검색 작업 실패: {searchTask.Exception?.GetBaseException().Message}");
                continue;
            }

            if (searchTask.Result != null)
            {
                Debug.Log($"[Matchmaking] Found better session: {searchTask.Result.SessionId} with {searchTask.Result.CurrentPlayers} players");
                
                // 현재 세션보다 더 많은 플레이어가 있는 세션으로 이동
                var migrateTask = MigrateToSessionAsync(searchTask.Result);
                while (!migrateTask.IsCompleted) yield return null;
                
                break;
            }
        }

        _isConsolidating = false;
    }

    /// <summary>
    /// 더 나은 세션 검색 (같은 GameMode + 더 많은 플레이어)
    /// </summary>
    private async Task<SessionInfo> SearchForBetterSession()
    {
        if (UnityLobbyManager.Instance == null || !UnityLobbyManager.Instance.IsInitialized)
            return null;

        try
        {
            var gameMode = GameModeCatalog.GetModeId(_currentGameMode);
            var sessions = await UnityLobbyManager.Instance.QuerySessions(gameMode);

            if (sessions == null || sessions.Count == 0)
                return null;

            // 현재 세션 플레이어 수 확인
            int currentPlayers = _currentPlayersInLobby;

            foreach (var session in sessions)
            {
                // 현재 세션 제외
                if (session.SessionId == _currentSessionId) continue;
                
                // 게임 시작 전 + 빈자리 있음 + 더 많은 플레이어
                if (IsJoinableWaitingSession(session) && 
                    session.CurrentPlayers < session.MaxPlayers && 
                    session.CurrentPlayers > currentPlayers)
                {
                    Debug.Log($"[Matchmaking] Better session found: {session.SessionName} ({session.CurrentPlayers} players vs current {currentPlayers})");
                    return session;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Matchmaking] SearchForBetterSession failed: {ex.Message}");
        }

        return null;
    }

    /// <summary>
    /// 다른 세션으로 이동
    /// </summary>
    private async Task MigrateToSessionAsync(SessionInfo targetSession)
    {
        Debug.Log($"[Matchmaking] Migrating to session: {targetSession.SessionName}");
        UpdateStatus("더 나은 세션으로 이동 중...");

        int operationId = _matchmakingOperationId;
        CancellationToken cancellationToken = _matchmakingCancellationSource?.Token ?? CancellationToken.None;

        try
        {
            EnsureOperationIsCurrent(operationId, cancellationToken);

            // 1. 기존 UGS 세션 슬롯을 먼저 반환합니다.
            await LeaveCurrentUgsSessionIfAnyAsync("세션 병합 전 기존 Unity Session 정리");
            EnsureOperationIsCurrent(operationId, cancellationToken);

            // 2. 기존 Fish-Net 연결을 의도적으로 끊습니다.
            UnsubscribeClientConnectionState();
            if (InstanceFinder.IsClientStarted)
            {
                InstanceFinder.ClientManager.StopConnection();
                await Task.Delay(500, cancellationToken);
            }
            EnsureOperationIsCurrent(operationId, cancellationToken);

            var serverInfo = new ServerInfo
            {
                ServerId = targetSession.SessionId,
                IpAddress = targetSession.ServerIp,
                Port = targetSession.ServerPort,
                Region = "Unity Sessions"
            };

            // 3. 새 UGS 세션 슬롯을 확보합니다.
            SessionInfo joinedSession = await JoinMatchedSessionAsync(serverInfo, false, operationId, cancellationToken);
            EnsureOperationIsCurrent(operationId, cancellationToken);
            if (joinedSession == null)
            {
                return;
            }

            // 4. 새 세션으로 연결합니다.
            bool connected = await ConnectToServerAsync(serverInfo, operationId, cancellationToken);
            if (!connected)
            {
                return;
            }
            
            Debug.Log($"[Matchmaking] Successfully migrated to {targetSession.SessionName}");
        }
        catch (OperationCanceledException)
        {
            Debug.Log($"[Matchmaking] 세션 병합 취소됨 - OperationId: {operationId}");
        }
        catch (Exception ex)
        {
            if (IsCurrentOperation(operationId, cancellationToken))
            {
                Debug.LogError($"[Matchmaking] Migration failed: {ex.Message}");
                CompleteMatchmakingOperation(operationId);
                HandleFailure($"세션 이동 실패: {ex.Message}");
            }
        }
    }


    private async Task TransitionToGameScene()
    {
        Debug.Log("[Matchmaking] Loading GamePlay scene...");
        if (!AppRoot.TryGet(out AppRoot appRoot))
        {
            Debug.LogError("[Matchmaking] AppRoot를 찾지 못해 GamePlay 씬을 로드할 수 없습니다.");
            return;
        }

        SceneTransitionResult result = await appRoot.SceneTransitions.GoToLocalAsync(
            SceneRouteId.GamePlay,
            LoadingPresentation.ForGameTransition("게임 씬 로딩 중..."),
            false);
        if (!result.Success)
        {
            Debug.LogError($"[Matchmaking] GamePlay scene load failed: {result.ErrorMessage}");
        }
        else
        {
            Debug.Log("[Matchmaking] GamePlay scene loaded.");
        }
    }

    private async Task ReturnToLobbySceneAsync()
    {
        if (!AppRoot.TryGet(out AppRoot appRoot))
        {
            Debug.LogError("[Matchmaking] AppRoot를 찾지 못해 로비 씬으로 전환할 수 없습니다.");
            return;
        }

        SceneTransitionResult result = await appRoot.SceneTransitions.GoToAsync(
            SceneRouteId.Lobby,
            SceneTransitionOptions.Default);
        if (!result.Success)
        {
            Debug.LogError($"[Matchmaking] 로비 씬 전환 실패: {result.ErrorMessage}");
        }
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private async Task FetchMyPublicIp()
    {
        try
        {
            using (var client = new System.Net.Http.HttpClient())
            {
                client.Timeout = TimeSpan.FromSeconds(5);
                _myPublicIp = await client.GetStringAsync("https://api.ipify.org");
                Debug.Log($"[Matchmaking] My Public IP fetched: {_myPublicIp}");
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Matchmaking] Failed to fetch Public IP: {ex.Message}");
        }
    }
#endif

    #endregion
}

/// <summary>
/// 세션 데이터 (Fishnet용)
/// </summary>
[Serializable]
public struct SessionData
{
    public string SessionId;
    public string ServerIP;
    public int ServerPort;
    public int PlayerCount;
    public int MaxPlayers;
    public bool IsInGame;
    public bool IsCustom;
    public string RoomCode;
    public GameMode GameMode;
}
