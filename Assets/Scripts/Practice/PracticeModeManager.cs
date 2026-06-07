using System.Collections;
using System.Collections.Generic;
using FishNet;
using FishNet.Connection;
using FishNet.Object;
using ProjectVoid.App;
using ProjectVoid.Network; // NetworkMapManager namespace
using ProjectVoid.Map; // Added for MapGenerationSettings
using ProjectVoid.Tutorial;
using UnityEngine;

namespace ProjectVoid.Practice
{
    public class PracticeModeManager : NetworkBehaviour
    {
        /// <summary>
        /// 튜토리얼 모드에서 강제로 선택할 맵 템플릿 이름입니다.
        /// </summary>
        public const string TUTORIAL_MAP_TEMPLATE_NAME = "Tutorial";

        [Header("Prefabs")]
        [SerializeField] private GameObject _networkMapManagerPrefab;
        [SerializeField] private GameObject _gameStateManagerPrefab;
        [SerializeField] private GameObject _playerPrefab;

        [Header("Map Settings")]
        [SerializeField] private MapGenerationSettings _mapSettings;

        [Header("Tutorial")]
        [SerializeField] private MapGenerationSettings _tutorialMapSettings;
        [SerializeField] private NetworkObject _tutorialMeleeLootBoxPrefab;
        [SerializeField] private NetworkObject _tutorialRangedLootBoxPrefab;
        [SerializeField] private NetworkObject _tutorialCardRewardMobPrefab;
        [SerializeField] private MobData _tutorialCardRewardMobData;

        private NetworkMapManager _spawnedMapManager;
        private GameStateManager _spawnedGameStateManager;
        private bool _isInitializing = false;

        /// <summary>
        /// 연습/튜토리얼에서 스폰할 실제 플레이어 프리팹입니다.
        /// </summary>
        public GameObject PlayerPrefab => _playerPrefab;

        /// <summary>
        /// 튜토리얼 근접 무기 획득 단계에서 사용할 실제 LootBox 프리팹입니다.
        /// </summary>
        public NetworkObject TutorialMeleeLootBoxPrefab => _tutorialMeleeLootBoxPrefab;

        /// <summary>
        /// 튜토리얼 원거리 무기 획득 단계에서 사용할 실제 LootBox 프리팹입니다.
        /// </summary>
        public NetworkObject TutorialRangedLootBoxPrefab => _tutorialRangedLootBoxPrefab;

        /// <summary>
        /// 튜토리얼 카드 보상 단계에서 스폰할 실제 몹 프리팹입니다.
        /// </summary>
        public NetworkObject TutorialCardRewardMobPrefab => _tutorialCardRewardMobPrefab;

        /// <summary>
        /// 튜토리얼 카드 보상 단계에서 몹에 적용할 데이터입니다.
        /// </summary>
        public MobData TutorialCardRewardMobData => _tutorialCardRewardMobData;

        public override void OnStartServer()
        {
            base.OnStartServer();

            // Only execute on Host (Server)
            if (!IsServerInitialized) return;

            Debug.Log("[PracticeModeManager] OnStartServer called. Starting initialization...");
            StartCoroutine(InitializePracticeMode());


        }

        private IEnumerator InitializePracticeMode()
        {
            if (_isInitializing) yield break;
            _isInitializing = true;

            // 0. Show Loading Panel
            // Why: 맵 생성에 시간이 걸리므로 로딩 화면을 표시하여 UX 개선. 연습 모드는 대기 패널 생략(true)
            if (AppRoot.TryGet(out AppRoot appRoot))
            {
                appRoot.GameReadiness.BeginGameLoading(true, "연습장 준비 중...");
                appRoot.GameReadiness.StartReadinessWait(true);
            }

            // 1. Spawn Managers
            yield return SpawnManagers();

            // 2. Initialize Game State
            InitializeGameState();

            // 3. Generate Map
            InitializeMap();

            // 4. Wait for Map Ready
            yield return WaitForMapReady();

            // 5. Spawn Player (Host Client)
            SpawnPlayer();

            // 6. Register Host Client as Scene Observer
            // Host 모드(Yak 포함)에서는 Host Client가 명시적으로 Observer로 등록되어야
            // 렌더러 가시성 및 RPC(이펙트, 애니메이션) 수신이 정상 작동합니다.
            StartCoroutine(RegisterHostClientAsSceneObserverRoutine());

            if (IsTutorialSession())
            {
                TutorialFlowManager.CreateIfNeeded();
            }

            _isInitializing = false;
        }

        /// <summary>
        /// Host 모드에서 clientHost를 모든 로드된 Scene의 Observer로 등록합니다.
        /// 이렇게 하면 모든 ObserversRpc(이펙트, 애니메이션)가 Host의 클라이언트에게 정상적으로 전달됩니다.
        /// </summary>
        private static bool IsTutorialSession()
        {
            int sceneCount = UnityEngine.SceneManagement.SceneManager.sceneCount;
            for (int i = 0; i < sceneCount; i++)
            {
                UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (scene.IsValid() && scene.isLoaded && string.Equals(scene.name, "Tutorial", System.StringComparison.Ordinal))
                {
                    return true;
                }
            }

            if (global::NetworkManager.Instance == null)
            {
                return false;
            }

            GameConnectionInfo? connectionInfo = global::NetworkManager.Instance.GetCurrentConnectionInfo();
            if (!connectionInfo.HasValue)
            {
                return false;
            }

            GameConnectionInfo value = connectionInfo.Value;
            return string.Equals(value.SessionName, "TutorialMode", System.StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(value.ServerInfo.ServerId, "offline-tutorial", System.StringComparison.OrdinalIgnoreCase);
        }

        private IEnumerator RegisterHostClientAsSceneObserverRoutine()
        {
            if (!IsServerInitialized) yield break;

            // Wait until a local client connection is available
            NetworkConnection localClientConn = null;
            float timeout = 5f;
            float elapsed = 0f;

            while (localClientConn == null && elapsed < timeout)
            {
                foreach (var conn in InstanceFinder.ServerManager.Clients.Values)
                {
                    if (conn.IsLocalClient)
                    {
                        localClientConn = conn;
                        break;
                    }
                }

                if (localClientConn == null)
                {
                    yield return null;
                    elapsed += Time.deltaTime;
                }
            }

            if (localClientConn == null)
            {
                Debug.LogWarning("[PracticeModeManager] Failed to find local client connection for observer registration (Timeout).");
                yield break;
            }

            // Register as observer for ALL loaded scenes
            // This ensures we catch objects in map scene, persistent scene, etc.
            int sceneCount = UnityEngine.SceneManagement.SceneManager.sceneCount;
            for (int i = 0; i < sceneCount; i++)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (scene.isLoaded)
                {
                    InstanceFinder.SceneManager.AddConnectionToScene(localClientConn, scene);
                    Debug.Log($"[PracticeModeManager] Registered host client (ID: {localClientConn.ClientId}) as observer for scene: {scene.name}");
                }
            }
        }

        private IEnumerator SpawnManagers()
        {
            // Spawn GameStateManager if not exists
            if (GameStateManager.Instance != null)
            {
                _spawnedGameStateManager = GameStateManager.Instance;
                Debug.Log("[PracticeModeManager] Using existing GameStateManager.");
            }
            else if (_gameStateManagerPrefab != null)
            {
                var go = Instantiate(_gameStateManagerPrefab);
                InstanceFinder.ServerManager.Spawn(go);
                _spawnedGameStateManager = go.GetComponent<GameStateManager>();
                Debug.Log("[PracticeModeManager] GameStateManager spawned.");
            }
            else
            {
                Debug.LogError("[PracticeModeManager] GameStateManagerPrefab is missing and no instance found!");
            }

            yield return null;

            // Spawn NetworkMapManager
            // In Practice Mode, NetworkManager should NOT have spawned this (as we are not in GamePlay scene or it's disabled)
            if (_networkMapManagerPrefab != null)
            {
                var go = Instantiate(_networkMapManagerPrefab);
                InstanceFinder.ServerManager.Spawn(go);
                _spawnedMapManager = go.GetComponent<NetworkMapManager>();

                Debug.Log("[PracticeModeManager] NetworkMapManager spawned.");
            }
            else
            {
                Debug.LogError("[PracticeModeManager] NetworkMapManagerPrefab is missing!");
            }

            if (global::NetworkManager.Instance != null)
            {
                global::NetworkManager.Instance.RegisterSessionManagers(_spawnedGameStateManager, _spawnedMapManager);
            }

            yield return null;
        }

        private void InitializeGameState()
        {
            if (_spawnedGameStateManager == null) return;

            CustomRoomSettings practiceSettings = ResolvePracticeSettings();
            string selectedPracticeTemplateName = ResolvePracticeMapTemplateName(practiceSettings);
            int practicePlayerCount = ResolvePracticePlayerCount(practiceSettings);
            int practiceGameTimeSeconds = ResolvePracticeGameTimeSeconds(practiceSettings);

            // Practice Mode는 Server에서 직접 실행되므로 RPC 대신 직접 호출
            // RPC_SetGameModeInfo는 클라이언트가 아직 활성화되지 않아 실패할 수 있음
            // 대신 서버에서 직접 SetPendingMapInit 호출하여 GameModeConfig 로드
            _spawnedGameStateManager.SetPendingMapInit(GameMode.PracticeRange, practicePlayerCount, selectedPracticeTemplateName);

            if (GamePlayTestBootstrap.Instance != null &&
                GamePlayTestBootstrap.Instance.TryGetSelectedGameModeConfig(out GameModeConfig gameModeConfig))
            {
                _spawnedGameStateManager.ApplyGameModeConfigOverride(gameModeConfig);
                Debug.Log($"[PracticeModeManager] GameModeConfig override applied from GamePlayTestBootstrap: {gameModeConfig.name}");
            }

            if (practiceGameTimeSeconds > 0)
            {
                _spawnedGameStateManager.SyncTotalGameTime.Value = practiceGameTimeSeconds;
                Debug.Log($"[PracticeModeManager] Practice game time override applied: {practiceGameTimeSeconds}초");
            }

            // SyncVar 직접 설정 (서버이므로 가능)
            // TargetPlayerCount는 SyncVar의 직접 접근이 제한될 수 있으므로 SetPendingMapInit에서 처리

            Debug.Log($"[PracticeModeManager] Game State initialized for Practice Mode. Players={practicePlayerCount}, Map={selectedPracticeTemplateName}, Time={practiceGameTimeSeconds}");
        }

        private void InitializeMap()
        {
            if (_spawnedMapManager == null) return;

            CustomRoomSettings practiceSettings = ResolvePracticeSettings();
            string selectedPracticeTemplateName = ResolvePracticeMapTemplateName(practiceSettings);
            int practicePlayerCount = ResolvePracticePlayerCount(practiceSettings);

            ApplyTutorialMapSettingsIfNeeded();

            // Initialize Map for Practice Mode
            _spawnedMapManager.InitializeMap(GameMode.PracticeRange, practicePlayerCount, selectedPracticeTemplateName);
            Debug.Log($"[PracticeModeManager] Map initialization started. Players={practicePlayerCount}, Template={selectedPracticeTemplateName}");
        }

        private void ApplyTutorialMapSettingsIfNeeded()
        {
            if (!IsTutorialSession() || _spawnedMapManager == null)
            {
                return;
            }

            MapGenerationSettings mapSettings = _tutorialMapSettings;
            if (mapSettings == null)
            {
                Debug.LogWarning("[PracticeModeManager] 튜토리얼 전용 MapGenerationSettings가 비어 있어 일반 연습 모드 설정으로 폴백합니다.");
                mapSettings = _mapSettings;
            }

            if (mapSettings == null)
            {
                Debug.LogWarning("[PracticeModeManager] 튜토리얼 MapGenerationSettings가 없어 NetworkMapManager 기본 설정을 사용합니다.");
                return;
            }

            _spawnedMapManager.ApplyMapSettingsOverride(mapSettings);
            Debug.Log($"[PracticeModeManager] Tutorial MapGenerationSettings applied: {mapSettings.name}");
        }

        private static CustomRoomSettings ResolvePracticeSettings()
        {
            if (global::NetworkManager.Instance == null)
            {
                return CustomRoomSettings.Disabled;
            }

            GameConnectionInfo? currentConnectionInfo = global::NetworkManager.Instance.GetCurrentConnectionInfo();
            if (!currentConnectionInfo.HasValue)
            {
                return CustomRoomSettings.Disabled;
            }

            return currentConnectionInfo.Value.CustomSettings;
        }

        private static string ResolvePracticeMapTemplateName(CustomRoomSettings practiceSettings)
        {
            string mapTemplateName = practiceSettings.MapTemplateName;
            if (string.IsNullOrWhiteSpace(mapTemplateName))
            {
                return IsTutorialSession() ? TUTORIAL_MAP_TEMPLATE_NAME : string.Empty;
            }

            return mapTemplateName.Trim();
        }

        private static int ResolvePracticePlayerCount(CustomRoomSettings practiceSettings)
        {
            int configuredPlayerCount = practiceSettings.PlayerCount <= 0 ? 1 : practiceSettings.PlayerCount;
            return Mathf.Clamp(configuredPlayerCount, 1, MapLayoutTemplate.MAX_SPAWN_POINTS);
        }

        private static int ResolvePracticeGameTimeSeconds(CustomRoomSettings practiceSettings)
        {
            return practiceSettings.GameTimeSeconds <= 0 ? 0 : practiceSettings.GameTimeSeconds;
        }

        private IEnumerator WaitForMapReady()
        {
            if (_spawnedMapManager == null) yield break;

            Debug.Log("[PracticeModeManager] Waiting for map generation...");

            float timeout = 10f;
            float elapsed = 0f;

            while (!_spawnedMapManager.IsReady() && elapsed < timeout)
            {
                yield return new WaitForSeconds(0.5f);
                elapsed += 0.5f;
            }

            if (_spawnedMapManager.IsReady())
            {
                Debug.Log("[PracticeModeManager] Map is ready!");
            }
            else
            {
                Debug.LogError("[PracticeModeManager] Map generation timed out!");
            }
        }

        private void SpawnPlayer()
        {
            if (_playerPrefab == null)
            {
                Debug.LogError("[PracticeModeManager] PlayerPrefab is missing!");
                return;
            }

            if (_spawnedMapManager == null || !_spawnedMapManager.IsReady())
            {
                Debug.LogError("[PracticeModeManager] Cannot spawn player - Map not ready.");
                return;
            }

            // Get Spawn Position
            Vector3 spawnPos = _spawnedMapManager.GetPlayerSpawnPosition(0);
            Quaternion spawnRot = Quaternion.Euler(0, _spawnedMapManager.GetPlayerSpawnRotation(0), 0);

            // Spawn Player for the local connection (Owner)
            // Since this is Host mode, the local connection is ServerManager.Clients[?]
            NetworkConnection targetConn = null;
            Debug.Log($"[PracticeModeManager] Searching for Host Connection. Total Clients: {InstanceFinder.ServerManager.Clients.Count}");

            if (InstanceFinder.ServerManager.Clients.Count > 0)
            {
                foreach (var conn in InstanceFinder.ServerManager.Clients.Values)
                {
                    Debug.Log($"[PracticeModeManager] Checking Connection: Id={conn.ClientId}, IsLocalClient={conn.IsLocalClient}, IsActive={conn.IsActive}");
                    if (conn.IsLocalClient)
                    {
                        targetConn = conn;
                        break;
                    }
                }
            }

            if (targetConn == null && InstanceFinder.ServerManager.Clients.Count == 1)
            {
                var firstConn = InstanceFinder.ServerManager.Clients.Values.GetEnumerator();
                firstConn.MoveNext();
                targetConn = firstConn.Current;
                Debug.LogWarning($"[PracticeModeManager] IsLocalClient match failed. Using the only available connection: {targetConn.ClientId}");
            }

            if (targetConn != null)
            {
                GameObject playerGO = Instantiate(_playerPrefab, spawnPos, spawnRot);

                if (!playerGO.TryGetComponent(out NetworkObject playerNetworkObject))
                {
                    Debug.LogError("[PracticeModeManager] PlayerPrefab에서 NetworkObject를 찾지 못했습니다.");
                    Destroy(playerGO);
                    return;
                }

                // [DEBUG] Check Player Rendering State BEFORE Spawn
                Debug.Log($"[PracticeModeManager] Player Instantiated. Active: {playerGO.activeSelf}, Layer: {LayerMask.LayerToName(playerGO.layer)} ({playerGO.layer}), Scale: {playerGO.transform.localScale}");

                // [DEBUG] Check FOVController status
                var fov = playerGO.GetComponent<FOVController>();
                if (fov != null && !fov.enabled)
                {
                    Debug.LogWarning("[PracticeModeManager] FOVController found but disabled initially.");
                }

                InstanceFinder.ServerManager.Spawn(playerNetworkObject, targetConn);
                if (global::NetworkManager.Instance != null &&
                    !global::NetworkManager.Instance.TryRegisterExternallySpawnedPlayer(targetConn, playerNetworkObject))
                {
                    Debug.LogWarning($"[PracticeModeManager] NetworkManager에 연습장 플레이어 등록을 실패했습니다. ClientId={targetConn.ClientId}");
                }

                Debug.Log($"[PracticeModeManager] Player spawned for connection {targetConn.ClientId}");

                Camera cam = Camera.main;
                if (cam != null)
                {
                    Debug.Log($"[PracticeModeManager] Player spawned. Camera found: {cam.name}");
                }
                else
                {
                    Debug.LogWarning("[PracticeModeManager] No MainCamera found via tag!");
                }

                if (_spawnedGameStateManager != null)
                {
                    if (_spawnedGameStateManager.ConnectedPlayers.Value <= 0)
                    {
                        _spawnedGameStateManager.OnPlayerJoined();
                    }

                    if (_spawnedGameStateManager.AlivePlayers.Value <= 0)
                    {
                        _spawnedGameStateManager.OnPlayerSpawnedAlive();
                    }
                }
            }
            else
            {
                Debug.LogError("[PracticeModeManager] No client connection found to spawn player for!");
            }
        }
    }
}
