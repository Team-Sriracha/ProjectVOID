using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using FishNet;
using FishNet.Object;
using ProjectVoid.Bots.ML;
using ProjectVoid.Bots.Runtime;
using ProjectVoid.App;
using ProjectVoid.Core;
using ProjectVoid.Map;
using ProjectVoid.SceneManagement;
using ProjectVoid.UI.Loading;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.InferenceEngine;
using UnityEngine;

using CustomNetworkManager = global::NetworkManager;

namespace ProjectVoid.Practice
{
    /// <summary>
    /// GamePlayTest 씬에서 곧바로 GamePlay 테스트 세션을 시작하는 부트스트랩입니다.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public sealed class GamePlayTestBootstrap : MonoBehaviour
    {
        #region Types

        public enum GamePlayTestConnectionMode
        {
            OfflinePractice = 0,
            LocalMultiplayerAuto = 1,
            LocalMultiplayerHost = 2,
            LocalMultiplayerClient = 3
        }

        public enum BotControlMode
        {
            AutoFire = 0,
            MlAgent = 1
        }

        #endregion

        #region Singleton

        public static GamePlayTestBootstrap Instance { get; private set; }

        #endregion

        #region Constants

        private const string DEFAULT_GAMEPLAY_SCENE_NAME = "GamePlay";
        private const string DEFAULT_SESSION_NAME = "GamePlayTest";
        private const int DEFAULT_PORT = 7777;
        private const int MIN_TOTAL_PLAYER_COUNT = 1;
        private const int MAX_TOTAL_PLAYER_COUNT = 8;
        private const int MIN_BOT_PLAYER_COUNT = 0;
        private const int MAX_BOT_PLAYER_COUNT = MAX_TOTAL_PLAYER_COUNT - 1;
        private const int MIN_GAME_TIME_SECONDS = 10;
        private const int NETWORK_MANAGER_READY_DELAY_MS = 100;
        private const int HOST_START_TIMEOUT_MS = 10000;
        private const int CLIENT_START_TIMEOUT_MS = 5000;
        private const string DEFAULT_BOT_TEST_GUN_ITEM_ID = "Rifle";
        private const string DEFAULT_BOT_ML_MODEL_RESOURCE_PATH = "ML/BotGameplayPolicy";
        private const string DEFAULT_BOT_ML_MODEL_SPEC_RESOURCE_PATH = "ML/BotGameplayPolicySpec";
        private const string DEFAULT_GUEST_DISPLAY_NAME_PREFIX = "Guest";
        private const string LEGACY_BOT_DISPLAY_NAME = "Bot";
        private const string ML_BOT_PREFAB_NAME_TOKEN = "MLBot";
        private const int GUEST_DISPLAY_SUFFIX_LENGTH = 4;

        #endregion

        #region Serialized Fields

        [Header("테스트 씬")]
        [Tooltip("Play Mode 시작 후 자동으로 이동할 실제 게임플레이 씬 이름입니다.")]
        [SerializeField] private string _gamePlaySceneName = DEFAULT_GAMEPLAY_SCENE_NAME;

        [Header("연결 모드")]
        [Tooltip("OfflinePractice는 기존 Yak 단일 Host 테스트, LocalMultiplayerAuto는 원본 Editor=Host / ParrelSync Clone=Client로 실행합니다.")]
        [SerializeField] private GamePlayTestConnectionMode _connectionMode = GamePlayTestConnectionMode.OfflinePractice;

        [Tooltip("LocalMultiplayer 계열에서 Host가 열고 Client가 접속할 주소입니다.")]
        [SerializeField] private string _localMultiplayerAddress = "localhost";

        [Tooltip("LocalMultiplayer 계열에서 사용할 Tugboat 포트입니다.")]
        [SerializeField] private int _localMultiplayerPort = DEFAULT_PORT;

        [Tooltip("LocalMultiplayer 계열에서 게임 시작을 기다릴 실제 클라이언트 수입니다.")]
        [SerializeField] [Range(MIN_TOTAL_PLAYER_COUNT, MAX_TOTAL_PLAYER_COUNT)] private int _localMultiplayerTargetPlayers = 2;

        [Tooltip("LocalMultiplayer Client가 Host 시작 전 실행됐을 때 재접속을 시도할 최대 횟수입니다.")]
        [SerializeField] [Min(1)] private int _localClientConnectMaxAttempts = 20;

        [Tooltip("LocalMultiplayer Client 재접속 시도 간격(초)입니다.")]
        [SerializeField] [Min(0.1f)] private float _localClientConnectRetryDelaySeconds = 0.5f;

        [Header("맵 / 룰 설정")]
        [Tooltip("비워두면 현재 모드/인원 기준 템플릿 중 하나가 사용됩니다. 지정하면 해당 템플릿을 우선 사용합니다.")]
        [SerializeField] private MapLayoutTemplate _mapTemplate;

        [Tooltip("테스트에 사용할 GameModeConfig입니다. 총 게임 시간과 Phase 설정은 이 에셋에서 불러옵니다.")]
        [SerializeField] private GameModeConfig _gameModeConfig;

        [Header("필수 프리팹")]
        [Tooltip("FishNet 및 커스텀 NetworkManager가 포함된 프리팹입니다.")]
        [SerializeField] private GameObject _networkManagerPrefab;

        [Tooltip("GamePlay 씬 진입 후 연습 모드 초기화를 담당할 PracticeModeManager 프리팹입니다.")]
        [SerializeField] private NetworkObject _practiceModeManagerPrefab;

        [Header("플레이어 구성")]
        [Tooltip("추가로 스폰할 봇 플레이어 수입니다. 0이면 혼자 플레이하고, 총 참가자 수는 항상 1 + 봇 수입니다.")]
        [SerializeField] [Range(MIN_BOT_PLAYER_COUNT, MAX_BOT_PLAYER_COUNT)] private int _botPlayerCount = 0;

        [Tooltip("봇으로 사용할 일반 플레이어 프리팹입니다. 비워두면 봇은 스폰되지 않습니다.")]
        [SerializeField] private GameObject _botPlayerPrefab;

        [Tooltip("봇 플레이어 표시 이름의 기본값입니다. 비워두면 Guest_XXXX 형태의 게스트 스타일 이름을 자동 생성합니다.")]
        [SerializeField] private string _botDisplayName = string.Empty;

        [Tooltip("맵 스폰 위치를 사용할 수 없을 때 로컬 플레이어 기준으로 적용할 봇 위치 오프셋입니다.")]
        [SerializeField] private Vector3 _botFallbackOffset = new(4f, 0f, 4f);

        [Tooltip("Host 시작 후 첫 봇을 스폰하기 전 대기 시간(초)입니다.")]
        [SerializeField] [Min(0f)] private float _botSpawnDelaySeconds = 0.5f;

        [Header("봇 전투 테스트")]
        [Tooltip("활성화하면 봇이 무기 시야에 들어온 플레이어를 조준하고 실제 공격 입력처럼 발사를 시도합니다.")]
        [SerializeField] private bool _botAutoFireEnabled = true;

        [Tooltip("봇 스폰 후 첫 발사까지 기다리는 시간(초)입니다.")]
        [SerializeField] [Min(0f)] private float _botInitialFireDelaySeconds = 1f;

        [Tooltip("테스트 편의를 위해 봇 총기 탄약을 무한 탄약으로 설정합니다. 실제 플레이어와 같은 장전 동작을 보려면 꺼둡니다.")]
        [SerializeField] private bool _botGrantInfiniteAmmo;

        [Tooltip("봇이 자동 발사용으로 장착할 테스트 총기 ItemID입니다.")]
        [SerializeField] private string _botTestGunItemId = DEFAULT_BOT_TEST_GUN_ITEM_ID;

        [Header("ML 봇 학습")]
        [Tooltip("AutoFire는 기존 규칙 기반 테스트 봇, MlAgent는 실제 PlayerController/PlayerAimController/Projectile/FOV 경로를 사용하는 학습 봇입니다.")]
        [SerializeField] private BotControlMode _botControlMode = BotControlMode.MlAgent;

        [Tooltip("ML-Agents Behavior Name입니다. Python 설정의 behaviors 키와 일치해야 합니다.")]
        [SerializeField] private string _botMlBehaviorName = BotGameplayMlAgent.DEFAULT_BEHAVIOR_NAME;

        [Tooltip("Practice ML 봇이 InferenceOnly로 사용할 배포 ONNX 모델입니다. 비어 있으면 Resources/ML/BotGameplayPolicy를 로드합니다.")]
        [SerializeField] private ModelAsset _botMlModel;

        [Tooltip("ML 봇 DecisionRequester의 결정 주기입니다.")]
        [SerializeField] [Range(1, 20)] private int _botMlDecisionPeriod = 3;

        [Tooltip("활성화하면 봇 관측 대상은 실제 서버 권한 VisionSource/FOV로 보이는 대상만 사용합니다.")]
        [SerializeField] private bool _botMlUseActualVisionOnly = true;

        [Tooltip("활성화하면 ML 에피소드 시작 시 학습 봇과 대상의 위치/체력을 초기화합니다.")]
        [SerializeField] private bool _botMlResetActorsOnEpisodeBegin = true;

        [Tooltip("활성화하면 GamePlayTest 검수에서 ML 정책이 첫 Objective를 못 고른 경우에도 NavMesh/목표/전투 안전 보정으로 정지 봇을 방지합니다.")]
        [SerializeField] private bool _botMlEnableGameplayRuntimeAssists = true;

        [Tooltip("활성화하면 GamePlayTest에서 지정된 로컬 플레이어를 시야 밖 이동 힌트로 사용해 시작 직후 정지하지 않고 접근합니다.")]
        [SerializeField] private bool _botMlUsePreferredTargetNavigationHint = true;

        [Tooltip("ML 모델 또는 스펙 문제로 ML Agent를 사용할 수 없을 때 규칙 기반 명령 소스로 폴백합니다.")]
        [SerializeField] private bool _botMlFallbackToRulesOnModelFailure = true;

        [Header("시작 UI")]
        [Tooltip("GamePlayTest 씬에 직접 배치된 설정 UI입니다. 비어 있으면 기존처럼 즉시 시작합니다.")]
        [SerializeField] private GamePlayTestSetupUI _setupUI;

        [Tooltip("활성화하면 시작 전 설정 UI에서 사용자가 시작 버튼을 누를 때까지 대기합니다.")]
        [SerializeField] private bool _waitForSetupUI = true;

        [Tooltip("명령행 역할 인자가 있으면 설정 UI를 건너뛰고 바로 시작합니다.")]
        [SerializeField] private bool _autoStartWhenCommandLineRoleProvided = true;

        [Header("옵션")]
        [Tooltip("부트스트랩이 테스트 세션 시작을 끝내면 자신을 자동으로 제거합니다.")]
        [SerializeField] private bool _destroyAfterBootstrap = true;

        [Header("테스트 툴")]
        [Tooltip("GamePlayTest 명령 실행자 프리팹입니다. 비워두면 스폰하지 않습니다.")]
        [SerializeField] private NetworkObject _commandExecutorPrefab;

        #endregion

        #region Private Fields

        private bool _isBootstrapping;
        private bool _isWaitingForSetupUI;
        private int _gameTimeSecondsOverride;

        #endregion

        #region Unity Lifecycle

        private async void Start()
        {
            if (!InitializeSingleton())
            {
                return;
            }

            if (ShouldWaitForSetupUI())
            {
                _isWaitingForSetupUI = true;
                _setupUI.Show(this);
                return;
            }

            await BeginBootstrapAsync();
        }

        private void OnValidate()
        {
            _botPlayerCount = Mathf.Clamp(_botPlayerCount, MIN_BOT_PLAYER_COUNT, MAX_BOT_PLAYER_COUNT);
            _botInitialFireDelaySeconds = Mathf.Max(0f, _botInitialFireDelaySeconds);
            _localMultiplayerPort = Mathf.Clamp(_localMultiplayerPort, 1, ushort.MaxValue);
            _localMultiplayerTargetPlayers = Mathf.Clamp(_localMultiplayerTargetPlayers, MIN_TOTAL_PLAYER_COUNT, MAX_TOTAL_PLAYER_COUNT);
            _localClientConnectMaxAttempts = Mathf.Max(1, _localClientConnectMaxAttempts);
            _localClientConnectRetryDelaySeconds = Mathf.Max(0.1f, _localClientConnectRetryDelaySeconds);
            if (string.IsNullOrWhiteSpace(_botTestGunItemId))
            {
                _botTestGunItemId = DEFAULT_BOT_TEST_GUN_ITEM_ID;
            }

            if (string.IsNullOrWhiteSpace(_botMlBehaviorName))
            {
                _botMlBehaviorName = BotGameplayMlAgent.DEFAULT_BEHAVIOR_NAME;
            }

            if (IsLegacyBotDisplayName(_botDisplayName))
            {
                _botDisplayName = string.Empty;
            }

            if (IsMlBotPrefab(_botPlayerPrefab))
            {
                _botControlMode = BotControlMode.MlAgent;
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

        #region Properties

        public GamePlayTestConnectionMode ConnectionMode => _connectionMode;
        public int LocalMultiplayerTargetPlayers => _localMultiplayerTargetPlayers;
        public string LocalMultiplayerAddress => string.IsNullOrWhiteSpace(_localMultiplayerAddress) ? "localhost" : _localMultiplayerAddress.Trim();
        public int LocalMultiplayerPort => Mathf.Clamp(_localMultiplayerPort, 1, ushort.MaxValue);
        public int LocalClientConnectMaxAttempts => Mathf.Max(1, _localClientConnectMaxAttempts);
        public float LocalClientConnectRetryDelaySeconds => Mathf.Max(0.1f, _localClientConnectRetryDelaySeconds);
        public int BotPlayerCount => GetSanitizedBotPlayerCount();
        public MapLayoutTemplate MapTemplate => _mapTemplate;
        public GameModeConfig GameModeConfig => _gameModeConfig;
        public int ConfiguredGameTimeSeconds => GetConfiguredGameTimeSeconds();
        public bool BotAutoFireEnabled => _botAutoFireEnabled;
        public bool BotGrantInfiniteAmmo => _botGrantInfiniteAmmo;
        public BotControlMode CurrentBotControlMode => _botControlMode;
        public float BotSpawnDelaySeconds => Mathf.Max(0f, _botSpawnDelaySeconds);
        public float BotInitialFireDelaySeconds => Mathf.Max(0f, _botInitialFireDelaySeconds);
        public string BotTestGunItemId => string.IsNullOrWhiteSpace(_botTestGunItemId) ? DEFAULT_BOT_TEST_GUN_ITEM_ID : _botTestGunItemId.Trim();

        #endregion

        #region Public API

        /// <summary>
        /// GamePlayTest 시작 UI에서 선택한 설정을 적용하고 테스트 세션을 시작합니다.
        /// </summary>
        /// <param name="settings">시작 UI에서 확정한 설정입니다.</param>
        public async void StartWithSetup(GamePlayTestSetupSettings settings)
        {
            if (_isBootstrapping)
            {
                return;
            }

            ApplySetupSettings(settings);
            _isWaitingForSetupUI = false;
            await BeginBootstrapAsync();
        }

        #endregion

        #region Bootstrap Flow

        private bool InitializeSingleton()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[GamePlayTestBootstrap] 중복 인스턴스가 감지되어 새 인스턴스를 제거합니다.");
                Destroy(gameObject);
                return false;
            }

            Instance = this;
            transform.SetParent(null);
            DontDestroyOnLoad(gameObject);
            return true;
        }

        private bool ShouldWaitForSetupUI()
        {
            return _waitForSetupUI &&
                   _setupUI != null &&
                   !_isWaitingForSetupUI &&
                   !ShouldBypassSetupUI();
        }

        private bool ShouldBypassSetupUI()
        {
            if (!_autoStartWhenCommandLineRoleProvided)
            {
                return false;
            }

            return !string.IsNullOrWhiteSpace(ResolveCommandLineValue("--gameplay-test-role=")) ||
                   !string.IsNullOrWhiteSpace(ResolveCommandLineValue("--local-test-role=")) ||
                   IsCommandLineFlagEnabled("--gameplay-test-autostart");
        }

        private async Task BeginBootstrapAsync()
        {
            if (_isBootstrapping)
            {
                return;
            }

            _isBootstrapping = true;
            await BootstrapAsync();
        }

        private async Task BootstrapAsync()
        {
            if (!ValidateConfiguration())
            {
                return;
            }

            CustomNetworkManager networkManager = await EnsureNetworkManagerAsync();
            if (networkManager == null)
            {
                return;
            }

            await StopExistingConnectionsAsync(networkManager);

            GamePlayTestConnectionMode resolvedMode = ResolveConnectionMode();
            if (IsLocalMultiplayerMode(resolvedMode))
            {
                await BootstrapLocalMultiplayerAsync(networkManager, resolvedMode);
                return;
            }

            await BootstrapOfflinePracticeAsync(networkManager);
        }

        private async Task BootstrapOfflinePracticeAsync(CustomNetworkManager networkManager)
        {
            if (!ConfigureOfflinePracticeConnection(networkManager))
            {
                return;
            }

            if (!await LoadGamePlaySceneAsync())
            {
                return;
            }

            if (!networkManager.StartHost())
            {
                Debug.LogError("[GamePlayTestBootstrap] Host 시작에 실패했습니다.");
                return;
            }

            if (!await WaitForHostReadyAsync())
            {
                Debug.LogError("[GamePlayTestBootstrap] Host 시작 대기 시간이 초과되었습니다.");
                return;
            }

            if (!SpawnPracticeModeManager())
            {
                return;
            }

            await SpawnBotPlayerIfNeededAsync();
            SpawnCommandExecutor();

            Debug.Log($"[GamePlayTestBootstrap] 테스트 세션 시작 완료. Scene={_gamePlaySceneName}, Template={GetSelectedTemplateName()}, TotalPlayers={GetTotalParticipantCount()}, BotPlayers={GetSanitizedBotPlayerCount()}, GameModeConfig={GetSelectedGameModeConfigName()}, Time={GetConfiguredGameTimeSeconds()}");

            if (_destroyAfterBootstrap)
            {
                Destroy(gameObject);
            }
        }

        private async Task BootstrapLocalMultiplayerAsync(
            CustomNetworkManager networkManager,
            GamePlayTestConnectionMode resolvedMode)
        {
            GameConnectionInfo connectionInfo = BuildLocalMultiplayerConnectionInfo();

            if (!ConfigureLocalTugboatConnection(networkManager, connectionInfo))
            {
                return;
            }

            networkManager.SetConnectionInfo(connectionInfo);

            if (!await LoadGamePlaySceneAsync())
            {
                return;
            }

            if (resolvedMode == GamePlayTestConnectionMode.LocalMultiplayerHost)
            {
                await StartLocalMultiplayerHostAsync(networkManager, connectionInfo);
            }
            else
            {
                await StartLocalMultiplayerClientAsync(networkManager, connectionInfo);
            }
        }

        #endregion

        #region Setup UI

        private void ApplySetupSettings(GamePlayTestSetupSettings settings)
        {
            _connectionMode = settings.ConnectionMode;
            _localMultiplayerTargetPlayers = Mathf.Clamp(settings.TargetPlayerCount, MIN_TOTAL_PLAYER_COUNT, MAX_TOTAL_PLAYER_COUNT);
            _localMultiplayerAddress = string.IsNullOrWhiteSpace(settings.LocalAddress) ? "localhost" : settings.LocalAddress.Trim();
            _localMultiplayerPort = Mathf.Clamp(settings.LocalPort, 1, ushort.MaxValue);
            _localClientConnectMaxAttempts = Mathf.Max(1, settings.LocalClientRetryCount);
            _localClientConnectRetryDelaySeconds = Mathf.Max(0.1f, settings.LocalClientRetryDelaySeconds);
            _botPlayerCount = Mathf.Clamp(settings.BotPlayerCount, MIN_BOT_PLAYER_COUNT, MAX_BOT_PLAYER_COUNT);
            _mapTemplate = settings.MapTemplate;

            if (settings.GameModeConfig != null)
            {
                _gameModeConfig = settings.GameModeConfig;
            }

            _gameTimeSecondsOverride = Mathf.Max(0, settings.GameTimeSeconds);
            _botAutoFireEnabled = settings.BotAutoFireEnabled;
            _botGrantInfiniteAmmo = settings.BotGrantInfiniteAmmo;
            _botSpawnDelaySeconds = Mathf.Max(0f, settings.BotSpawnDelaySeconds);
            _botInitialFireDelaySeconds = Mathf.Max(0f, settings.BotInitialFireDelaySeconds);
            _botTestGunItemId = string.IsNullOrWhiteSpace(settings.BotTestGunItemId)
                ? DEFAULT_BOT_TEST_GUN_ITEM_ID
                : settings.BotTestGunItemId.Trim();

            Debug.Log($"[GamePlayTestBootstrap] 시작 UI 설정 적용. Mode={_connectionMode}, TargetPlayers={_localMultiplayerTargetPlayers}, Address={_localMultiplayerAddress}, Port={_localMultiplayerPort}, Retry={_localClientConnectMaxAttempts}/{_localClientConnectRetryDelaySeconds:0.0}s, BotPlayers={_botPlayerCount}, BotSpawnDelay={_botSpawnDelaySeconds:0.0}, BotInitialFireDelay={_botInitialFireDelaySeconds:0.0}, BotGun={_botTestGunItemId}, Map={GetSelectedTemplateName()}, Config={GetSelectedGameModeConfigName()}, Time={GetConfiguredGameTimeSeconds()}, AutoFire={_botAutoFireEnabled}, InfiniteAmmo={_botGrantInfiniteAmmo}");
        }

        #endregion

        #region Setup Helpers

        private bool ValidateConfiguration()
        {
            if (_networkManagerPrefab == null)
            {
                Debug.LogError("[GamePlayTestBootstrap] NetworkManager 프리팹이 필요합니다.");
                return false;
            }

            if (_practiceModeManagerPrefab == null)
            {
                Debug.LogError("[GamePlayTestBootstrap] PracticeModeManager 프리팹이 필요합니다.");
                return false;
            }

            if (_gameModeConfig == null)
            {
                Debug.LogError("[GamePlayTestBootstrap] GameModeConfig가 필요합니다.");
                return false;
            }

            if (!Application.CanStreamedLevelBeLoaded(_gamePlaySceneName))
            {
                Debug.LogError($"[GamePlayTestBootstrap] 씬 '{_gamePlaySceneName}'을(를) Build Settings에서 찾을 수 없습니다.");
                return false;
            }

            return true;
        }

        private GamePlayTestConnectionMode ResolveConnectionMode()
        {
            if (_connectionMode == GamePlayTestConnectionMode.OfflinePractice)
            {
                Debug.Log("[GamePlayTestBootstrap] 연결 모드 결정: OfflinePractice (Inspector 설정 우선)");
                return GamePlayTestConnectionMode.OfflinePractice;
            }

            string roleArgument = ResolveCommandLineValue("--gameplay-test-role=");
            if (string.IsNullOrWhiteSpace(roleArgument))
            {
                roleArgument = ResolveCommandLineValue("--local-test-role=");
            }

            if (!string.IsNullOrWhiteSpace(roleArgument))
            {
                string normalizedRole = roleArgument.Trim().ToLowerInvariant();
                if (normalizedRole is "host" or "server")
                {
                    Debug.Log($"[GamePlayTestBootstrap] 연결 모드 결정: LocalMultiplayerHost (명령행 인자: {roleArgument})");
                    return GamePlayTestConnectionMode.LocalMultiplayerHost;
                }

                if (normalizedRole is "client")
                {
                    Debug.Log($"[GamePlayTestBootstrap] 연결 모드 결정: LocalMultiplayerClient (명령행 인자: {roleArgument})");
                    return GamePlayTestConnectionMode.LocalMultiplayerClient;
                }

                if (normalizedRole is "practice" or "offline")
                {
                    Debug.Log($"[GamePlayTestBootstrap] 연결 모드 결정: OfflinePractice (명령행 인자: {roleArgument})");
                    return GamePlayTestConnectionMode.OfflinePractice;
                }

                Debug.LogWarning($"[GamePlayTestBootstrap] 알 수 없는 로컬 테스트 역할 인자를 무시합니다: {roleArgument}");
            }

            if (_connectionMode != GamePlayTestConnectionMode.LocalMultiplayerAuto)
            {
                Debug.Log($"[GamePlayTestBootstrap] 연결 모드 결정: {_connectionMode} (Inspector 설정)");
                return _connectionMode;
            }

            GamePlayTestConnectionMode autoMode = IsParrelSyncCloneProject()
                ? GamePlayTestConnectionMode.LocalMultiplayerClient
                : GamePlayTestConnectionMode.LocalMultiplayerHost;
            Debug.Log($"[GamePlayTestBootstrap] 연결 모드 결정: {autoMode} (LocalMultiplayerAuto)");
            return autoMode;
        }

        private static bool IsLocalMultiplayerMode(GamePlayTestConnectionMode mode)
        {
            return mode == GamePlayTestConnectionMode.LocalMultiplayerHost ||
                   mode == GamePlayTestConnectionMode.LocalMultiplayerClient;
        }

        private static bool IsParrelSyncCloneProject()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string cloneMarkerPath = Path.Combine(projectRoot, ".clone");
            return File.Exists(cloneMarkerPath);
        }

        private static bool IsCommandLineFlagEnabled(string flagName)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], flagName, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static string ResolveCommandLineValue(string prefix)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (!string.IsNullOrEmpty(arg) &&
                    arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return arg.Substring(prefix.Length).Trim();
                }
            }

            return string.Empty;
        }

        private async Task<CustomNetworkManager> EnsureNetworkManagerAsync()
        {
            if (CustomNetworkManager.Instance != null)
            {
                return CustomNetworkManager.Instance;
            }

            Debug.Log("[GamePlayTestBootstrap] NetworkManager 인스턴스가 없어 프리팹으로 생성합니다.");
            GameObject networkManagerObject = Instantiate(_networkManagerPrefab);
            networkManagerObject.name = _networkManagerPrefab.name;

            await Task.Delay(NETWORK_MANAGER_READY_DELAY_MS);

            if (CustomNetworkManager.Instance != null)
            {
                return CustomNetworkManager.Instance;
            }

            CustomNetworkManager networkManager = networkManagerObject.GetComponent<CustomNetworkManager>();
            if (networkManager == null)
            {
                Debug.LogError("[GamePlayTestBootstrap] NetworkManager 프리팹에서 커스텀 NetworkManager 컴포넌트를 찾지 못했습니다.");
            }

            return networkManager;
        }

        private static async Task StopExistingConnectionsAsync(CustomNetworkManager networkManager)
        {
            if (networkManager == null)
            {
                return;
            }

            networkManager.StopConnection();
            await Task.Delay(NETWORK_MANAGER_READY_DELAY_MS);
        }

        private bool ConfigureOfflinePracticeConnection(CustomNetworkManager networkManager)
        {
            if (networkManager == null || networkManager.FishnetManager == null)
            {
                Debug.LogError("[GamePlayTestBootstrap] FishNet NetworkManager를 찾을 수 없습니다.");
                return false;
            }

            if (!TransportUtils.SwitchToYakTransport(networkManager.FishnetManager))
            {
                Debug.LogError("[GamePlayTestBootstrap] Yak Transport 전환에 실패했습니다.");
                return false;
            }

            GameConnectionInfo connectionInfo = BuildPracticeConnectionInfo();
            networkManager.SetConnectionInfo(connectionInfo);

            return true;
        }

        private bool ConfigureLocalTugboatConnection(
            CustomNetworkManager networkManager,
            GameConnectionInfo connectionInfo)
        {
            if (networkManager == null || networkManager.FishnetManager == null)
            {
                Debug.LogError("[GamePlayTestBootstrap] FishNet NetworkManager를 찾을 수 없습니다.");
                return false;
            }

            if (networkManager.FishnetManager.TransportManager == null)
            {
                Debug.LogError("[GamePlayTestBootstrap] FishNet TransportManager를 찾을 수 없습니다.");
                return false;
            }

            if (networkManager.FishnetManager.TransportManager.Transport is not FishNet.Transporting.Tugboat.Tugboat &&
                !TransportUtils.SwitchToTugboatTransport(networkManager.FishnetManager))
            {
                Debug.LogError("[GamePlayTestBootstrap] LocalMultiplayer 테스트에는 Tugboat Transport가 필요합니다.");
                return false;
            }

            if (networkManager.FishnetManager.TransportManager.Transport is not FishNet.Transporting.Tugboat.Tugboat tugboat)
            {
                Debug.LogError("[GamePlayTestBootstrap] Tugboat Transport 전환 후에도 활성 Transport를 찾지 못했습니다.");
                return false;
            }

            ushort port = (ushort)Mathf.Clamp(connectionInfo.DirectServerPort, 1, ushort.MaxValue);
            string address = string.IsNullOrWhiteSpace(connectionInfo.DirectServerIP)
                ? "localhost"
                : connectionInfo.DirectServerIP.Trim();

            tugboat.SetPort(port);
            tugboat.SetClientAddress(address);
            Debug.Log($"[GamePlayTestBootstrap] Tugboat 로컬 테스트 설정 완료. Address={address}, Port={port}");
            return true;
        }

        private GameConnectionInfo BuildPracticeConnectionInfo()
        {
            int totalParticipantCount = GetTotalParticipantCount();
            int configuredGameTimeSeconds = GetConfiguredGameTimeSeconds();

            return new GameConnectionInfo
            {
                SessionName = DEFAULT_SESSION_NAME,
                ServerInfo = new ServerInfo
                {
                    ServerId = "gameplay-test",
                    IpAddress = "localhost",
                    Port = DEFAULT_PORT,
                    Region = "Offline"
                },
                GameMode = GameMode.PracticeRange,
                MaxPlayers = totalParticipantCount,
                DirectServerIP = "localhost",
                DirectServerPort = DEFAULT_PORT,
                IsLocalTest = false,
                RoomCode = string.Empty,
                CustomSettings = new CustomRoomSettings
                {
                    IsEnabled = true,
                    PlayerCount = totalParticipantCount,
                    GameTimeSeconds = configuredGameTimeSeconds,
                    MapTemplateName = GetSelectedTemplateName()
                }
            };
        }

        private GameConnectionInfo BuildLocalMultiplayerConnectionInfo()
        {
            int targetPlayers = Mathf.Clamp(_localMultiplayerTargetPlayers, MIN_TOTAL_PLAYER_COUNT, MAX_TOTAL_PLAYER_COUNT);
            int port = Mathf.Clamp(_localMultiplayerPort, 1, ushort.MaxValue);
            string address = string.IsNullOrWhiteSpace(_localMultiplayerAddress)
                ? "localhost"
                : _localMultiplayerAddress.Trim();

            return new GameConnectionInfo
            {
                SessionName = $"{DEFAULT_SESSION_NAME}_Local",
                ServerInfo = new ServerInfo
                {
                    ServerId = "gameplay-test-local",
                    IpAddress = address,
                    Port = port,
                    Region = "Local"
                },
                GameMode = GameMode.Custom,
                MaxPlayers = targetPlayers,
                DirectServerIP = address,
                DirectServerPort = port,
                IsLocalTest = true,
                RoomCode = string.Empty,
                CustomSettings = new CustomRoomSettings
                {
                    IsEnabled = true,
                    PlayerCount = targetPlayers,
                    GameTimeSeconds = GetConfiguredGameTimeSeconds(),
                    MapTemplateName = GetSelectedTemplateName()
                }
            };
        }

        private async Task<bool> LoadGamePlaySceneAsync()
        {
            if (!AppRoot.TryGet(out AppRoot appRoot))
            {
                Debug.LogError("[GamePlayTestBootstrap] AppRoot를 찾지 못해 GamePlay 씬을 로드할 수 없습니다.");
                return false;
            }

            SceneTransitionResult result = await appRoot.SceneTransitions.GoToLocalAsync(
                SceneRouteId.GamePlay,
                LoadingPresentation.ForGameTransition("게임플레이 테스트 씬 로딩 중..."),
                false);
            if (!result.Success)
            {
                Debug.LogError($"[GamePlayTestBootstrap] 씬 '{_gamePlaySceneName}' 로드에 실패했습니다. {result.ErrorMessage}");
            }

            return result.Success;
        }

        private async Task StartLocalMultiplayerHostAsync(
            CustomNetworkManager networkManager,
            GameConnectionInfo connectionInfo)
        {
            Debug.Log($"[GamePlayTestBootstrap] LocalMultiplayer Host 시작. Address={connectionInfo.DirectServerIP}, Port={connectionInfo.DirectServerPort}, TargetPlayers={connectionInfo.MaxPlayers}");

            bool serverStarted = await networkManager.StartGameServer(connectionInfo);
            if (!serverStarted)
            {
                Debug.LogError("[GamePlayTestBootstrap] LocalMultiplayer Host 서버 시작에 실패했습니다.");
                return;
            }

            if (!networkManager.StartClient(connectionInfo.DirectServerIP))
            {
                Debug.LogError("[GamePlayTestBootstrap] LocalMultiplayer Host 클라이언트 시작에 실패했습니다.");
                return;
            }

            if (!await WaitForHostReadyAsync())
            {
                Debug.LogError("[GamePlayTestBootstrap] LocalMultiplayer Host 준비 대기 시간이 초과되었습니다.");
                return;
            }

            await SpawnBotPlayerIfNeededAsync();
            SpawnCommandExecutor();

            Debug.Log($"[GamePlayTestBootstrap] LocalMultiplayer Host 준비 완료. Clone Editor를 GamePlayTest 씬에서 실행하면 localhost:{connectionInfo.DirectServerPort}로 접속합니다.");

            if (_destroyAfterBootstrap)
            {
                Destroy(gameObject);
            }
        }

        private async Task StartLocalMultiplayerClientAsync(
            CustomNetworkManager networkManager,
            GameConnectionInfo connectionInfo)
        {
            Debug.Log($"[GamePlayTestBootstrap] LocalMultiplayer Client 접속 시작. Address={connectionInfo.DirectServerIP}, Port={connectionInfo.DirectServerPort}");

            int retryDelayMs = Mathf.Max(100, Mathf.RoundToInt(_localClientConnectRetryDelaySeconds * 1000f));
            for (int attempt = 1; attempt <= _localClientConnectMaxAttempts; attempt++)
            {
                if (!ConfigureLocalTugboatConnection(networkManager, connectionInfo))
                {
                    Debug.LogWarning($"[GamePlayTestBootstrap] LocalMultiplayer Client 연결 설정 실패. 재시도 예정. Attempt={attempt}/{_localClientConnectMaxAttempts}");
                    await Task.Delay(retryDelayMs);
                    continue;
                }

                bool started = await networkManager.JoinGameServer(connectionInfo);
                if (started && await WaitForClientReadyAsync())
                {
                    Debug.Log($"[GamePlayTestBootstrap] LocalMultiplayer Client 접속 완료. Attempt={attempt}");
                    if (_destroyAfterBootstrap)
                    {
                        Destroy(gameObject);
                    }

                    return;
                }

                Debug.LogWarning($"[GamePlayTestBootstrap] LocalMultiplayer Client 접속 재시도 예정. Attempt={attempt}/{_localClientConnectMaxAttempts}");
                networkManager.StopConnection();
                await Task.Delay(retryDelayMs);
            }

            Debug.LogError("[GamePlayTestBootstrap] LocalMultiplayer Client 접속에 실패했습니다. 원본 Editor Host가 먼저 실행되어 있는지 확인하세요.");
        }

        private static async Task<bool> WaitForHostReadyAsync()
        {
            int elapsedMs = 0;
            const int pollDelayMs = 100;

            while (elapsedMs < HOST_START_TIMEOUT_MS)
            {
                if (InstanceFinder.IsServerStarted && InstanceFinder.IsClientStarted)
                {
                    return true;
                }

                await Task.Delay(pollDelayMs);
                elapsedMs += pollDelayMs;
            }

            return false;
        }

        private static async Task<bool> WaitForClientReadyAsync()
        {
            int elapsedMs = 0;
            const int pollDelayMs = 100;

            while (elapsedMs < CLIENT_START_TIMEOUT_MS)
            {
                if (InstanceFinder.IsClientStarted)
                {
                    return true;
                }

                await Task.Delay(pollDelayMs);
                elapsedMs += pollDelayMs;
            }

            return false;
        }

        private bool SpawnPracticeModeManager()
        {
            if (InstanceFinder.ServerManager == null || !InstanceFinder.ServerManager.Started)
            {
                Debug.LogError("[GamePlayTestBootstrap] ServerManager가 시작되지 않아 PracticeModeManager를 스폰할 수 없습니다.");
                return false;
            }

            PracticeModeManager existingPracticeModeManager =
                FindFirstObjectByType<PracticeModeManager>(FindObjectsInactive.Include);

            if (existingPracticeModeManager != null)
            {
                NetworkObject existingNetworkObject = existingPracticeModeManager.NetworkObject;
                if (existingNetworkObject != null && existingNetworkObject.IsSpawned)
                {
                    Debug.Log("[GamePlayTestBootstrap] 기존 PracticeModeManager가 이미 스폰되어 있습니다.");
                    return true;
                }

                if (existingNetworkObject != null)
                {
                    Debug.Log("[GamePlayTestBootstrap] 기존 PracticeModeManager 인스턴스를 네트워크 스폰합니다.");
                    InstanceFinder.ServerManager.Spawn(existingNetworkObject);
                    return true;
                }
            }

            Debug.Log("[GamePlayTestBootstrap] PracticeModeManager 프리팹을 새로 스폰합니다.");
            NetworkObject practiceModeManager = Instantiate(_practiceModeManagerPrefab);
            InstanceFinder.ServerManager.Spawn(practiceModeManager);
            return true;
        }

        private async Task SpawnBotPlayerIfNeededAsync()
        {
            int botPlayerCount = GetSanitizedBotPlayerCount();
            if (botPlayerCount <= 0)
            {
                return;
            }

            if (_botPlayerPrefab == null)
            {
                Debug.LogWarning("[GamePlayTestBootstrap] 봇 플레이어 스폰이 활성화되어 있지만 Bot Player Prefab이 비어 있습니다.");
                return;
            }

            int delayMs = Mathf.Max(0, Mathf.RoundToInt(_botSpawnDelaySeconds * 1000f));
            if (delayMs > 0)
            {
                await Task.Delay(delayMs);
            }

            PlayerCombat localPlayerCombat = await WaitForLocalPlayerCombatAsync();
            ProjectVoid.Network.NetworkMapManager mapManager = await WaitForNetworkMapManagerAsync();
            BotControlMode runtimeBotControlMode = ResolveRuntimeBotControlMode();

            for (int botIndex = 0; botIndex < botPlayerCount; botIndex++)
            {
                int participantIndex = botIndex + 1;
                Vector3 botPosition = ResolveBotSpawnPosition(localPlayerCombat, mapManager, participantIndex);
                Quaternion botRotation = ResolveBotSpawnRotation(localPlayerCombat, mapManager, participantIndex);

                GameObject botPlayerObject = Instantiate(_botPlayerPrefab, botPosition, botRotation);
                botPlayerObject.name = $"{_botPlayerPrefab.name}_Bot_{participantIndex}";

                if (!botPlayerObject.TryGetComponent<NetworkObject>(out NetworkObject botNetworkObject))
                {
                    Debug.LogError("[GamePlayTestBootstrap] Bot Player Prefab에서 NetworkObject를 찾지 못했습니다.");
                    Destroy(botPlayerObject);
                    return;
                }

                if (!botPlayerObject.TryGetComponent<GamePlayTestBotPlayer>(out GamePlayTestBotPlayer botMarker))
                {
                    botMarker = botPlayerObject.AddComponent<GamePlayTestBotPlayer>();
                }

                string botDisplayName = ResolveBotDisplayName(participantIndex);
                botMarker.SetDisplayName(botDisplayName);
                PlayerCombat botCombat = botPlayerObject.GetComponent<PlayerCombat>();

                if (botPlayerObject.TryGetComponent<PlayerInputHandler>(out PlayerInputHandler inputHandler))
                {
                    inputHandler.enabled = false;
                }

                if (botPlayerObject.TryGetComponent<PlayerController>(out PlayerController playerController))
                {
                    playerController.SetExternalMovementLocked(runtimeBotControlMode != BotControlMode.MlAgent);
                }

                BotGameplayMlAgent mlAgent = null;
                BotGameplayRulesCommandSource rulesFallbackSource = null;
                if (runtimeBotControlMode == BotControlMode.MlAgent)
                {
                    mlAgent = ConfigureMlAgentBot(botPlayerObject, localPlayerCombat);
                    if (playerController != null && mlAgent != null)
                    {
                        playerController.SetServerBotCommandSource(mlAgent);
                    }
                    else if (mlAgent == null)
                    {
                        rulesFallbackSource = ConfigureRulesFallbackBot(botPlayerObject, localPlayerCombat, playerController);
                    }
                }

                InstanceFinder.ServerManager.Spawn(botNetworkObject);
                botMarker.ConfigureAutoFire(
                    localPlayerCombat,
                    runtimeBotControlMode == BotControlMode.AutoFire && _botAutoFireEnabled,
                    _botInitialFireDelaySeconds,
                    _botGrantInfiniteAmmo,
                    _botTestGunItemId);

                if (mlAgent != null)
                {
                    mlAgent.ConfigureForGameplay(
                        localPlayerCombat,
                        _botGrantInfiniteAmmo,
                        _botTestGunItemId,
                        _botMlUseActualVisionOnly,
                        _botMlResetActorsOnEpisodeBegin);
                    ConfigureMlAgentRuntimeAssists(mlAgent);
                    playerController?.SetServerBotCommandSource(mlAgent);
                    mlAgent.RequestDecision();
                }

                if (botPlayerObject.TryGetComponent<PlayerIdentityRegistrar>(out PlayerIdentityRegistrar identityRegistrar))
                {
                    identityRegistrar.PlayerDisplayName.Value = botDisplayName;
                    identityRegistrar.PlayerGuestId.Value = string.Empty;
                }

                GameStateManager gameStateManager = GameStateManager.Instance;
                if (gameStateManager != null)
                {
                    gameStateManager.RegisterBotParticipant(botCombat, botDisplayName);
                    gameStateManager.OnBotPlayerSpawnedAlive(botCombat, botDisplayName);
                }

                bool hasActiveCommandSource = playerController != null && playerController.HasActiveServerBotCommandSource;
                Debug.Log($"[GamePlayTestBootstrap] 봇 플레이어 스폰 완료. Name={botDisplayName}, Position={botPosition}, Prefab={_botPlayerPrefab.name}, RuntimeControlMode={runtimeBotControlMode}, InspectorControlMode={_botControlMode}, AutoFire={_botAutoFireEnabled}, HasMlAgent={mlAgent != null}, HasRulesFallback={rulesFallbackSource != null}, HasActiveCommandSource={hasActiveCommandSource}, MlBehavior={_botMlBehaviorName}");
            }
        }

        private BotGameplayMlAgent ConfigureMlAgentBot(GameObject botPlayerObject, PlayerCombat targetCombat)
        {
            if (botPlayerObject.TryGetComponent(out BotGameplayRulesCommandSource rulesSource))
            {
                rulesSource.SetCommandApplicationEnabled(false);
                rulesSource.enabled = false;
            }

            BehaviorParameters behaviorParameters = EnsureBehaviorParameters(botPlayerObject);
            behaviorParameters.BehaviorName = string.IsNullOrWhiteSpace(_botMlBehaviorName)
                ? BotGameplayMlAgent.DEFAULT_BEHAVIOR_NAME
                : _botMlBehaviorName.Trim();
            ModelAsset botMlModel = ResolveBotMlModel();
            if (botMlModel == null)
            {
                behaviorParameters.BehaviorType = BehaviorType.InferenceOnly;
                behaviorParameters.Model = null;
                behaviorParameters.enabled = false;
                DisableMlAgentRuntimeComponents(botPlayerObject);
                Debug.LogError($"[GamePlayTestBootstrap] Practice ML 봇 모델을 찾지 못해 ML 봇 구성을 중단합니다. Resource={DEFAULT_BOT_ML_MODEL_RESOURCE_PATH}");
                return null;
            }

            if (!IsBotMlModelSpecCompatible())
            {
                behaviorParameters.BehaviorType = BehaviorType.InferenceOnly;
                behaviorParameters.Model = null;
                behaviorParameters.enabled = false;
                DisableMlAgentRuntimeComponents(botPlayerObject);
                Debug.LogError($"[GamePlayTestBootstrap] Practice ML 봇 모델 스펙이 현재 코드와 맞지 않아 ML 봇 구성을 중단합니다. Resource={DEFAULT_BOT_ML_MODEL_SPEC_RESOURCE_PATH}, Observation={BotGameplayMlAgent.OBSERVATION_SIZE}, Actions={BotGameplayMlAgent.CONTINUOUS_ACTION_COUNT}/{string.Join(",", BotGameplayMlAgent.DiscreteBranchSizes)}");
                return null;
            }

            behaviorParameters.enabled = true;
            behaviorParameters.BehaviorType = BehaviorType.InferenceOnly;
            behaviorParameters.Model = botMlModel;
            behaviorParameters.TeamId = 0;
            behaviorParameters.BrainParameters.VectorObservationSize = BotGameplayMlAgent.OBSERVATION_SIZE;
            behaviorParameters.BrainParameters.NumStackedVectorObservations = 1;
            behaviorParameters.BrainParameters.ActionSpec = new ActionSpec(
                BotGameplayMlAgent.CONTINUOUS_ACTION_COUNT,
                BotGameplayMlAgent.DiscreteBranchSizes);

            BotGameplayMlAgent mlAgent = botPlayerObject.GetComponent<BotGameplayMlAgent>();
            if (mlAgent == null)
            {
                mlAgent = botPlayerObject.AddComponent<BotGameplayMlAgent>();
            }
            mlAgent.enabled = true;

            DecisionRequester decisionRequester = botPlayerObject.GetComponent<DecisionRequester>();
            if (decisionRequester == null)
            {
                decisionRequester = botPlayerObject.AddComponent<DecisionRequester>();
            }
            decisionRequester.enabled = true;

            decisionRequester.DecisionPeriod = Mathf.Clamp(_botMlDecisionPeriod, 1, 20);
            decisionRequester.DecisionStep = 0;
            decisionRequester.TakeActionsBetweenDecisions = true;

            mlAgent.ConfigureForGameplay(
                targetCombat,
                _botGrantInfiniteAmmo,
                _botTestGunItemId,
                _botMlUseActualVisionOnly,
                _botMlResetActorsOnEpisodeBegin);
            ConfigureMlAgentRuntimeAssists(mlAgent);
            return mlAgent;
        }

        private void ConfigureMlAgentRuntimeAssists(BotGameplayMlAgent mlAgent)
        {
            if (mlAgent == null)
            {
                return;
            }

            mlAgent.ConfigureLogicMovementOverride(true);
            mlAgent.ConfigureMapLimitBlockedMoveLogicDetour(true);
            mlAgent.ConfigurePreferredTargetNavigationHint(_botMlUsePreferredTargetNavigationHint);
            mlAgent.ConfigureFullMatchCombatLogicBridge(_botMlEnableGameplayRuntimeAssists);
            mlAgent.ConfigureTargetRelativeCombatAimActions(_botMlEnableGameplayRuntimeAssists);
            mlAgent.ConfigureDashActionAvailability(true);
            mlAgent.ConfigureReloadActionAvailability(true);
            mlAgent.ConfigureSkillActionAvailability(true);

            if (!_botMlEnableGameplayRuntimeAssists)
            {
                return;
            }

            mlAgent.ConfigureLegacyPolicyCommandAssists(true);
            mlAgent.ConfigureLegacyPolicyNavigationAssists(true);
            mlAgent.ConfigureLegacyPolicyWorldObjectiveAssists(true);
            mlAgent.ConfigureLegacyPolicyPickupAssists(true);
            mlAgent.ConfigurePolicyActionMasks(true);
            mlAgent.ConfigureLegacyPolicyInputSafetyGates(true);
            mlAgent.ConfigureLegacyAttackChannelArbitration(true);
            mlAgent.ConfigureLegacyFireIntentBuffers(true);
            mlAgent.ConfigureLegacyFireInputAdapters(true);
            mlAgent.ConfigureLegacySkillInputAdapters(true);
        }

        private BotGameplayRulesCommandSource ConfigureRulesFallbackBot(
            GameObject botPlayerObject,
            PlayerCombat targetCombat,
            PlayerController playerController)
        {
            if (!_botMlFallbackToRulesOnModelFailure || botPlayerObject == null)
            {
                return null;
            }

            BotGameplayRulesCommandSource rulesSource = botPlayerObject.GetComponent<BotGameplayRulesCommandSource>();
            if (rulesSource == null)
            {
                rulesSource = botPlayerObject.AddComponent<BotGameplayRulesCommandSource>();
            }

            rulesSource.enabled = true;
            rulesSource.ConfigureForGameplay(
                targetCombat,
                _botGrantInfiniteAmmo,
                _botTestGunItemId,
                _botMlUseActualVisionOnly);
            rulesSource.ConfigureWorldItemPickupSideEffects(true);
            rulesSource.ConfigureGameplayStateSideEffects(true);
            rulesSource.SetCommandApplicationEnabled(true);
            playerController?.SetServerBotCommandSource(rulesSource);

            Debug.LogWarning("[GamePlayTestBootstrap] ML 봇 구성이 실패해 규칙 기반 봇 명령 소스로 폴백했습니다.");
            return rulesSource;
        }

        private static void DisableMlAgentRuntimeComponents(GameObject botPlayerObject)
        {
            if (botPlayerObject.TryGetComponent(out BotGameplayMlAgent mlAgent))
            {
                mlAgent.enabled = false;
            }

            if (botPlayerObject.TryGetComponent(out DecisionRequester decisionRequester))
            {
                decisionRequester.enabled = false;
            }
        }

        private ModelAsset ResolveBotMlModel()
        {
            if (_botMlModel != null)
            {
                return _botMlModel;
            }

            _botMlModel = Resources.Load<ModelAsset>(DEFAULT_BOT_ML_MODEL_RESOURCE_PATH);
            return _botMlModel;
        }

        private static bool IsBotMlModelSpecCompatible()
        {
            TextAsset specAsset = Resources.Load<TextAsset>(DEFAULT_BOT_ML_MODEL_SPEC_RESOURCE_PATH);
            if (specAsset == null || string.IsNullOrWhiteSpace(specAsset.text))
            {
                return false;
            }

            string spec = RemoveJsonWhitespace(specAsset.text);
            return spec.Contains("\"behaviorName\":\"" + BotGameplayMlAgent.DEFAULT_BEHAVIOR_NAME + "\"")
                   && spec.Contains("\"observationSize\":" + BotGameplayMlAgent.OBSERVATION_SIZE)
                   && spec.Contains("\"continuousActions\":" + BotGameplayMlAgent.CONTINUOUS_ACTION_COUNT)
                   && spec.Contains("\"discreteBranches\":[" + string.Join(",", BotGameplayMlAgent.DiscreteBranchSizes) + "]");
        }

        private static string RemoveJsonWhitespace(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return string.Empty;
            }

            StringBuilder builder = new(json.Length);
            for (int i = 0; i < json.Length; i++)
            {
                char character = json[i];
                if (!char.IsWhiteSpace(character))
                {
                    builder.Append(character);
                }
            }

            return builder.ToString();
        }

        private static BehaviorParameters EnsureBehaviorParameters(GameObject botPlayerObject)
        {
            BehaviorParameters behaviorParameters = botPlayerObject.GetComponent<BehaviorParameters>();
            if (behaviorParameters == null)
            {
                behaviorParameters = botPlayerObject.AddComponent<BehaviorParameters>();
            }

            return behaviorParameters;
        }

        private static async Task<PlayerCombat> WaitForLocalPlayerCombatAsync()
        {
            const int timeoutMs = 10000;
            const int pollDelayMs = 100;
            int elapsedMs = 0;

            while (elapsedMs < timeoutMs)
            {
                PlayerCombat[] playerCombats = FindObjectsByType<PlayerCombat>(FindObjectsSortMode.None);
                for (int i = 0; i < playerCombats.Length; i++)
                {
                    PlayerCombat combat = playerCombats[i];
                    if (combat != null && combat.IsOwner)
                    {
                        return combat;
                    }
                }

                await Task.Delay(pollDelayMs);
                elapsedMs += pollDelayMs;
            }

            Debug.LogWarning("[GamePlayTestBootstrap] 로컬 플레이어를 찾지 못했습니다. 봇 위치를 폴백으로 계산합니다.");
            return null;
        }

        private static async Task<ProjectVoid.Network.NetworkMapManager> WaitForNetworkMapManagerAsync()
        {
            const int timeoutMs = 10000;
            const int pollDelayMs = 100;
            int elapsedMs = 0;

            while (elapsedMs < timeoutMs)
            {
                ProjectVoid.Network.NetworkMapManager mapManager =
                    FindFirstObjectByType<ProjectVoid.Network.NetworkMapManager>(FindObjectsInactive.Include);

                if (mapManager != null && mapManager.IsReady())
                {
                    return mapManager;
                }

                await Task.Delay(pollDelayMs);
                elapsedMs += pollDelayMs;
            }

            Debug.LogWarning("[GamePlayTestBootstrap] 준비된 NetworkMapManager를 찾지 못했습니다. 봇 위치를 폴백으로 계산합니다.");
            return null;
        }

        private Vector3 ResolveBotSpawnPosition(PlayerCombat localPlayerCombat, ProjectVoid.Network.NetworkMapManager mapManager, int participantIndex)
        {
            Vector3 fallbackPosition = localPlayerCombat != null
                ? localPlayerCombat.transform.position + (_botFallbackOffset * participantIndex)
                : (_botFallbackOffset * participantIndex);

            if (mapManager == null)
            {
                return fallbackPosition;
            }

            Vector3 candidatePosition = mapManager.GetPlayerSpawnPosition(participantIndex);
            if (localPlayerCombat == null)
            {
                return candidatePosition;
            }

            float distanceToLocalPlayer = Vector3.Distance(candidatePosition, localPlayerCombat.transform.position);
            if (distanceToLocalPlayer < 2f)
            {
                return fallbackPosition;
            }

            return candidatePosition;
        }

        private static Quaternion ResolveBotSpawnRotation(PlayerCombat localPlayerCombat, ProjectVoid.Network.NetworkMapManager mapManager, int participantIndex)
        {
            if (mapManager != null)
            {
                return Quaternion.Euler(0f, mapManager.GetPlayerSpawnRotation(participantIndex), 0f);
            }

            if (localPlayerCombat != null)
            {
                return localPlayerCombat.transform.rotation;
            }

            return Quaternion.identity;
        }

        private int GetSanitizedBotPlayerCount()
        {
            return Mathf.Clamp(_botPlayerCount, MIN_BOT_PLAYER_COUNT, MAX_BOT_PLAYER_COUNT);
        }

        private int GetTotalParticipantCount()
        {
            return Mathf.Clamp(1 + GetSanitizedBotPlayerCount(), MIN_TOTAL_PLAYER_COUNT, MAX_TOTAL_PLAYER_COUNT);
        }

        public bool TryGetSelectedGameModeConfig(out GameModeConfig gameModeConfig)
        {
            gameModeConfig = _gameModeConfig;
            return gameModeConfig != null;
        }

        private int GetConfiguredGameTimeSeconds()
        {
            if (_gameTimeSecondsOverride > 0)
            {
                return Mathf.Max(MIN_GAME_TIME_SECONDS, _gameTimeSecondsOverride);
            }

            if (_gameModeConfig == null)
            {
                return MIN_GAME_TIME_SECONDS;
            }

            return Mathf.Max(MIN_GAME_TIME_SECONDS, Mathf.RoundToInt(_gameModeConfig.TotalGameTime));
        }

        private string GetSelectedTemplateName()
        {
            return _mapTemplate == null || string.IsNullOrWhiteSpace(_mapTemplate.TemplateName)
                ? string.Empty
                : _mapTemplate.TemplateName.Trim();
        }

        private string GetSelectedGameModeConfigName()
        {
            return _gameModeConfig == null ? "None" : _gameModeConfig.name;
        }

        private void SpawnCommandExecutor()
        {
            if (_commandExecutorPrefab == null)
            {
                return;
            }

            if (InstanceFinder.ServerManager == null || !InstanceFinder.ServerManager.Started)
            {
                Debug.LogWarning("[GamePlayTestBootstrap] ServerManager가 시작되지 않아 GamePlayTestCommandExecutor를 스폰할 수 없습니다.");
                return;
            }

            GamePlayTestCommandExecutor existing =
                FindFirstObjectByType<GamePlayTestCommandExecutor>(FindObjectsInactive.Include);

            if (existing != null && existing.NetworkObject != null)
            {
                if (existing.NetworkObject.IsSpawned)
                {
                    Debug.Log("[GamePlayTestBootstrap] 기존 GamePlayTestCommandExecutor가 이미 스폰되어 있습니다.");
                    return;
                }

                Debug.Log("[GamePlayTestBootstrap] 기존 GamePlayTestCommandExecutor 인스턴스를 네트워크 스폰합니다.");
                InstanceFinder.ServerManager.Spawn(existing.NetworkObject);
                return;
            }

            NetworkObject executor = Instantiate(_commandExecutorPrefab);
            InstanceFinder.ServerManager.Spawn(executor);
            Debug.Log("[GamePlayTestBootstrap] GamePlayTestCommandExecutor 스폰 완료.");
        }

        private string ResolveBotDisplayName(int participantIndex)
        {
            if (!string.IsNullOrWhiteSpace(_botDisplayName) && !IsLegacyBotDisplayName(_botDisplayName))
            {
                string baseName = _botDisplayName.Trim();
                return GetSanitizedBotPlayerCount() <= 1 ? baseName : $"{baseName}_{participantIndex}";
            }

            return CreateGuestStyleBotDisplayName();
        }

        private BotControlMode ResolveRuntimeBotControlMode()
        {
            if (_botControlMode == BotControlMode.MlAgent || IsMlBotPrefab(_botPlayerPrefab))
            {
                return BotControlMode.MlAgent;
            }

            return _botControlMode;
        }

        private static bool IsMlBotPrefab(GameObject prefab)
        {
            return prefab != null &&
                   prefab.name.IndexOf(ML_BOT_PREFAB_NAME_TOKEN, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsLegacyBotDisplayName(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                return false;
            }

            string trimmed = displayName.Trim();
            return string.Equals(trimmed, LEGACY_BOT_DISPLAY_NAME, StringComparison.OrdinalIgnoreCase) ||
                   trimmed.StartsWith(LEGACY_BOT_DISPLAY_NAME + "_", StringComparison.OrdinalIgnoreCase);
        }

        private static string CreateGuestStyleBotDisplayName()
        {
            string guestId = global::OfflinePlayerDataService.GenerateGuestId();
            return $"{DEFAULT_GUEST_DISPLAY_NAME_PREFIX}_{GetSafeSuffix(guestId, GUEST_DISPLAY_SUFFIX_LENGTH)}";
        }

        private static string GetSafeSuffix(string value, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return new string('0', Mathf.Max(1, maxLength));
            }

            string trimmed = value.Trim();
            return trimmed.Length <= maxLength
                ? trimmed.ToUpperInvariant()
                : trimmed[^maxLength..].ToUpperInvariant();
        }

        #endregion
    }
}
