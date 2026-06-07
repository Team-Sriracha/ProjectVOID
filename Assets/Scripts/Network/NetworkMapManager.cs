using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Connection;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using ProjectVoid.Map;
using System.Collections.Generic;
using System;

namespace ProjectVoid.Network
{
    /// <summary>
    /// 네트워크 맵 생성/렌더링 로딩 단계입니다.
    /// </summary>
    public enum MapLoadingPhase
    {
        None,
        SelectingTemplate,
        GeneratingLayout,
        SpawningLoot,
        InitializingOxygen,
        CreatingGround,
        BakingNavMesh,
        SpawningMobs,
        SyncingMapData,
        RenderingClientMap,
        Ready,
        Failed
    }

    public partial class NetworkMapManager : NetworkBehaviour
    {
        private const int MAX_CHUNK_CAPACITY = 500;
        private const int MAX_WALL_SEGMENT_CAPACITY = 800;
        private const float DEFAULT_SPAWN_HEIGHT = 0f;
        private const float NAVMESH_SPAWN_HEIGHT_OFFSET = 0f;
        private const float GROUND_SURFACE_Y = 0.1f;
        private const float GROUND_COLLIDER_THICKNESS = 0.1f;
        private const float SPAWN_CHUNK_PADDING = 2f;
        private const float SPAWN_NAVMESH_SAMPLE_DISTANCE = 4f;
        private const string PLAYER_LAYER_NAME = "Player";
        private const int SPECIAL_DOOR_PLAYER_BUFFER_SIZE = 32;

        private static readonly Vector2[] SPAWN_CHUNK_SEARCH_PATTERN =
        {
            Vector2.zero,
            new Vector2(0f, 0.35f),
            new Vector2(0.35f, 0f),
            new Vector2(0f, -0.35f),
            new Vector2(-0.35f, 0f),
            new Vector2(0.25f, 0.25f),
            new Vector2(0.25f, -0.25f),
            new Vector2(-0.25f, 0.25f),
            new Vector2(-0.25f, -0.25f),
            new Vector2(0.6f, 0f),
            new Vector2(0f, 0.6f),
            new Vector2(-0.6f, 0f),
            new Vector2(0f, -0.6f)
        };

        [Header("맵 생성 설정")]
        [SerializeField] private MapGenerationSettings _mapSettings;

        [Header("LootBox 관리")]
        [Tooltip("스폰할 LootBoxSpawnManager 프리팹 (NetworkObject 필요)")]
        [SerializeField] private NetworkObject _lootBoxSpawnManagerPrefab;

        [Header("산소 고갈 구역 관리")]
        [Tooltip("스폰할 OxygenDepletionManager 프리팹 (NetworkObject 필요)")]
        [SerializeField] private NetworkObject _oxygenDepletionManagerPrefab;

        [Header("몹 관리")]
        [Tooltip("스폰할 MobSpawnManager 프리팹 (NetworkObject 필요)")]
        [SerializeField] private NetworkObject _mobSpawnManagerPrefab;

        [Tooltip("스폰할 NavMeshBaker 프리팹 (NetworkObject 필요)")]
        [SerializeField] private NetworkObject _navMeshBakerPrefab;

        public readonly SyncVar<int> MapSeed = new();
        public readonly SyncVar<bool> IsMapReady = new();

        /// <summary>
        /// 현재 맵 로딩 단계를 동기화합니다.
        /// </summary>
        public readonly SyncVar<MapLoadingPhase> LoadingPhase = new();

        /// <summary>
        /// 현재 맵 로딩 진행률을 동기화합니다.
        /// </summary>
        public readonly SyncVar<float> LoadingProgress = new();

        // SyncList for chunk data
        private readonly SyncList<NetworkChunkData> _chunkList = new SyncList<NetworkChunkData>();
        private readonly SyncList<WallSegmentData> _wallSegmentList = new SyncList<WallSegmentData>();
        private readonly SyncList<bool> _specialDoorOpenStates = new SyncList<bool>();

        private MapGenerator _mapGenerator;
        private bool _hasGeneratedMap;
        private LootBoxSpawnManager _spawnedLootBoxManager;
        private ProjectVoid.Map.OxygenDepletionManager _spawnedOxygenDepletionManager;
        private MobSpawnManager _spawnedMobSpawnManager;
        private NavMeshBaker _spawnedNavMeshBaker;
        private GameObject _groundObject;
        private MapLayoutTemplate _selectedTemplate;
        private GameMode _currentGameMode;
        private int _currentPlayerCount;
        private readonly Collider[] _specialDoorPlayerBuffer = new Collider[SPECIAL_DOOR_PLAYER_BUFFER_SIZE];
        private readonly List<float> _specialDoorCloseReadyTimes = new();
        private float _nextSpecialDoorDetectionTime;
        private int _playerLayerMask;

        public MapGenerator MapGenerator => _mapGenerator;
        public int ChunkCount => _chunkList.Count;
        public int WallSegmentCount => _wallSegmentList.Count;
        
        #region Fishnet Lifecycle

        public override void OnStartServer()
        {
            base.OnStartServer();
            
            SpawnLootBoxManager();
            SpawnOxygenDepletionManager();
            SpawnNavMeshBaker();
            SpawnMobSpawnManager();

            // OnChange 이벤트 구독
            IsMapReady.OnChange += OnMapReadyChanged;
            _chunkList.OnChange += OnChunkListChanged;
            _playerLayerMask = ResolvePlayerLayerMask();
            
            Debug.Log("[NetworkMapManager] Managers spawned. Waiting for game mode info to generate map...");
        }

        public override void OnStartClient()
        {
            base.OnStartClient();

            // OnChange 이벤트 구독
            IsMapReady.OnChange += OnMapReadyChanged;
            _chunkList.OnChange += OnChunkListChanged;
            _specialDoorOpenStates.OnChange += OnSpecialDoorStateChanged;
            
            // 호스트 모드에서는 서버가 이미 맵을 생성했으므로 클라이언트 렌더링 스킵
            if (IsServerInitialized)
            {
                _hasGeneratedMap = true;
                Debug.Log("[NetworkMapManager] Host mode detected - skipping client render");
                return;
            }
            
            // 늦게 접속한 클라이언트: SyncList에서 데이터를 읽어 렌더링
            TryRenderMapFromSyncList();
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            IsMapReady.OnChange -= OnMapReadyChanged;
            _chunkList.OnChange -= OnChunkListChanged;
            _specialDoorOpenStates.OnChange -= OnSpecialDoorStateChanged;
            CleanupEscapeObjectiveClientVisual();
        }

        private void Update()
        {
            UpdateEscapeObjectiveClient();

            if (!IsServerInitialized)
            {
                return;
            }

            UpdateSpecialRoomDoorStates();
            UpdateEscapeObjectiveServer();
        }

        private void OnMapReadyChanged(bool prev, bool next, bool asServer)
        {
            if (IsServerInitialized || asServer) return;
            if (!next || _hasGeneratedMap) return;
            
            TryRenderMapFromSyncList();
        }
        
        /// <summary>
        /// SyncList 변경 콜백 - 맵 데이터 수신 완료 시 렌더링
        /// </summary>
        private void OnChunkListChanged(SyncListOperation op, int index, 
            NetworkChunkData oldItem, NetworkChunkData newItem, bool asServer)
        {
            if (IsServerInitialized || asServer) return;
            if (_hasGeneratedMap) return;
            
            // Add 작업일 때만 체크 (Clear는 무시)
            if (op == SyncListOperation.Add)
            {
                TryRenderMapFromSyncList();
            }
        }

        private void OnSpecialDoorStateChanged(SyncListOperation op, int index, bool oldItem, bool newItem, bool asServer)
        {
            if (asServer || _mapGenerator == null)
            {
                return;
            }

            if (index >= 0 && index < _specialDoorOpenStates.Count)
            {
                ApplySpecialDoorStateToMap(index, _specialDoorOpenStates[index], false);
                return;
            }

            ApplyAllSpecialDoorStatesToMap(false);
        }
        
        /// <summary>
        /// 맵 렌더링 조건 확인 및 실행
        /// </summary>
        private void TryRenderMapFromSyncList()
        {
            // 조건: IsMapReady=true, 청크 데이터 있음, 아직 생성 안함
            if (!IsMapReady.Value || _chunkList.Count == 0 || _hasGeneratedMap) return;
            
            Debug.Log($"[Client] SyncList data ready - Chunks={_chunkList.Count}, Walls={_wallSegmentList.Count}");
            RenderMapFromSyncList();
        }
        
        /// <summary>
        /// SyncList 데이터 기반 맵 렌더링
        /// </summary>
        private void RenderMapFromSyncList()
        {
            _hasGeneratedMap = true;
            
            NetworkChunkData[] chunks = new NetworkChunkData[_chunkList.Count];
            for (int i = 0; i < _chunkList.Count; i++)
            {
                chunks[i] = _chunkList[i];
            }

            WallSegmentData[] wallSegments = new WallSegmentData[_wallSegmentList.Count];
            for (int i = 0; i < _wallSegmentList.Count; i++)
            {
                wallSegments[i] = _wallSegmentList[i];
            }

            RenderMapOnClient(MapSeed.Value, chunks, wallSegments);
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            IsMapReady.OnChange -= OnMapReadyChanged;
            _chunkList.OnChange -= OnChunkListChanged;
            ResetEscapeObjectiveServerState();
            
            if (_spawnedLootBoxManager != null)
            {
                NetworkObject managerObj = _spawnedLootBoxManager.GetComponent<NetworkObject>();
                TryDespawnSpawnedManager(managerObj, "LootBoxSpawnManager");
            }

            if (_spawnedOxygenDepletionManager != null)
            {
                NetworkObject oxygenManagerObj = _spawnedOxygenDepletionManager.GetComponent<NetworkObject>();
                TryDespawnSpawnedManager(oxygenManagerObj, "OxygenDepletionManager");
            }

            if (_spawnedMobSpawnManager != null)
            {
                NetworkObject mobManagerObj = _spawnedMobSpawnManager.GetComponent<NetworkObject>();
                TryDespawnSpawnedManager(mobManagerObj, "MobSpawnManager");
            }

            if (_spawnedNavMeshBaker != null)
            {
                NetworkObject navMeshBakerObj = _spawnedNavMeshBaker.GetComponent<NetworkObject>();
                TryDespawnSpawnedManager(navMeshBakerObj, "NavMeshBaker");
            }
        }

        #endregion

        private void SpawnLootBoxManager()
        {
            if (!IsServerInitialized) return;

            if (_lootBoxSpawnManagerPrefab == null)
            {
                Debug.LogWarning("[NetworkMapManager] LootBoxSpawnManager 프리팹이 설정되지 않았습니다.");
                return;
            }

            NetworkObject spawnedObj = Instantiate(_lootBoxSpawnManagerPrefab);
            ServerManager.Spawn(spawnedObj);

            if (spawnedObj != null)
            {
                _spawnedLootBoxManager = spawnedObj.GetComponent<LootBoxSpawnManager>();
                Debug.Log("[NetworkMapManager] LootBoxSpawnManager 스폰 완료");
            }
        }

        private void TryDespawnSpawnedManager(NetworkObject networkObject, string managerName)
        {
            if (networkObject == null || !networkObject.IsSpawned)
            {
                return;
            }

            if (!networkObject.gameObject.scene.IsValid())
            {
                // Fish-Net Despawn은 프리팹 에셋에 호출할 수 없으므로 씬 인스턴스만 정리합니다.
                Debug.LogWarning($"[NetworkMapManager] {managerName} 제거 건너뜀: 씬 인스턴스가 아닌 프리팹 참조입니다.");
                return;
            }

            ServerManager.Despawn(networkObject);
            Debug.Log($"[NetworkMapManager] {managerName} 제거 완료");
        }

        private void SpawnOxygenDepletionManager()
        {
            if (!IsServerInitialized) return;

            if (_oxygenDepletionManagerPrefab == null)
            {
                Debug.LogWarning("[NetworkMapManager] OxygenDepletionManager 프리팹이 설정되지 않았습니다.");
                return;
            }

            NetworkObject spawnedObj = Instantiate(_oxygenDepletionManagerPrefab);
            ServerManager.Spawn(spawnedObj);

            if (spawnedObj != null)
            {
                _spawnedOxygenDepletionManager = spawnedObj.GetComponent<ProjectVoid.Map.OxygenDepletionManager>();
                Debug.Log("[NetworkMapManager] OxygenDepletionManager 스폰 완료");
            }
        }

        private void SpawnMobSpawnManager()
        {
            if (!IsServerInitialized) return;

            if (_mobSpawnManagerPrefab == null)
            {
                Debug.LogWarning("[NetworkMapManager] MobSpawnManager 프리팹이 설정되지 않았습니다.");
                return;
            }

            NetworkObject spawnedObj = Instantiate(_mobSpawnManagerPrefab);
            ServerManager.Spawn(spawnedObj);

            if (spawnedObj != null)
            {
                _spawnedMobSpawnManager = spawnedObj.GetComponent<MobSpawnManager>();
                Debug.Log("[NetworkMapManager] MobSpawnManager 스폰 완료");
            }
        }

        private void SpawnNavMeshBaker()
        {
            if (!IsServerInitialized) return;

            if (_navMeshBakerPrefab == null)
            {
                Debug.LogWarning("[NetworkMapManager] NavMeshBaker 프리팹이 설정되지 않았습니다.");
                return;
            }

            NetworkObject spawnedObj = Instantiate(_navMeshBakerPrefab);
            ServerManager.Spawn(spawnedObj);

            if (spawnedObj != null)
            {
                _spawnedNavMeshBaker = spawnedObj.GetComponent<NavMeshBaker>();
                Debug.Log("[NetworkMapManager] NavMeshBaker 스폰 완료");
            }
        }

        /// <summary>
        /// 맵 생성 전에 사용할 MapGenerationSettings를 교체합니다.
        /// </summary>
        /// <param name="mapSettings">적용할 맵 생성 설정입니다.</param>
        public void ApplyMapSettingsOverride(MapGenerationSettings mapSettings)
        {
            if (mapSettings == null)
            {
                Debug.LogWarning("[NetworkMapManager] null MapGenerationSettings override는 적용하지 않습니다.");
                return;
            }

            if (IsReady())
            {
                Debug.LogWarning("[NetworkMapManager] 이미 맵이 준비된 뒤에는 MapGenerationSettings override를 적용할 수 없습니다.");
                return;
            }

            _mapSettings = mapSettings;
            Debug.Log($"[NetworkMapManager] MapGenerationSettings override 적용: {mapSettings.name}");
        }

        public void InitializeMap(GameMode mode, int playerCount, string preferredTemplateName = "")
        {
            SetLoadingPhase(MapLoadingPhase.SelectingTemplate, 0.05f);

            string normalizedPreferredTemplate = string.IsNullOrWhiteSpace(preferredTemplateName)
                ? string.Empty
                : preferredTemplateName.Trim();
            Debug.Log($"[NetworkMapManager] InitializeMap called - Mode: {mode}, Players: {playerCount}, PreferredTemplate: {normalizedPreferredTemplate}");

            if (!IsServerInitialized)
            {
                Debug.LogWarning("[NetworkMapManager] InitializeMap은 서버에서만 호출할 수 있습니다.");
                return;
            }

            if (_mapSettings == null)
            {
                Debug.LogError("[NetworkMapManager] MapGenerationSettings가 설정되지 않았습니다!");
                SetLoadingPhase(MapLoadingPhase.Failed, 1f);
                return;
            }

            if (IsReady())
            {
                Debug.LogWarning($"[NetworkMapManager] Map already initialized!");
                return;
            }

            _currentGameMode = mode;
            _currentPlayerCount = playerCount;

            MapLayoutTemplate[] templates = _mapSettings.GetTemplatesForMode(mode, playerCount);

            if (templates == null || templates.Length == 0)
            {
                Debug.LogWarning($"[NetworkMapManager] {mode} ({playerCount}명)에 맞는 템플릿이 없습니다. 기본 템플릿 사용.");
                GenerateMapOnServer();
                return;
            }

            _selectedTemplate = SelectTemplate(templates, normalizedPreferredTemplate, _mapSettings);
            if (_selectedTemplate == null)
            {
                _selectedTemplate = templates[UnityEngine.Random.Range(0, templates.Length)];
            }
            Debug.Log($"[NetworkMapManager] InitializeMap: Mode={mode}, Players={playerCount}, Template={_selectedTemplate.TemplateName}");

            GenerateMapOnServer();
        }

        private static MapLayoutTemplate SelectTemplate(MapLayoutTemplate[] templates, string preferredTemplateName, MapGenerationSettings mapSettings)
        {
            MapLayoutTemplate scopedTemplate = FindTemplateByName(templates, preferredTemplateName);
            if (scopedTemplate != null)
            {
                return scopedTemplate;
            }

            return FindTemplateAcrossAllSets(mapSettings, preferredTemplateName);
        }

        private static MapLayoutTemplate FindTemplateByName(MapLayoutTemplate[] templates, string preferredTemplateName)
        {
            if (templates == null || templates.Length == 0 || string.IsNullOrWhiteSpace(preferredTemplateName))
            {
                return null;
            }

            for (int i = 0; i < templates.Length; i++)
            {
                MapLayoutTemplate template = templates[i];
                if (template == null)
                {
                    continue;
                }

                if (string.Equals(template.TemplateName, preferredTemplateName, StringComparison.OrdinalIgnoreCase))
                {
                    return template;
                }
            }

            return null;
        }

        private static MapLayoutTemplate FindTemplateAcrossAllSets(MapGenerationSettings mapSettings, string preferredTemplateName)
        {
            if (mapSettings == null || string.IsNullOrWhiteSpace(preferredTemplateName))
            {
                return null;
            }

            MapTemplateSet[] templateSets = mapSettings.TemplateSets;
            if (templateSets == null || templateSets.Length == 0)
            {
                return null;
            }

            for (int i = 0; i < templateSets.Length; i++)
            {
                MapLayoutTemplate template = FindTemplateByName(templateSets[i].Templates, preferredTemplateName);
                if (template != null)
                {
                    Debug.Log($"[NetworkMapManager] Preferred template '{preferredTemplateName}' found outside current mode/player filter. Using direct template override.");
                    return template;
                }
            }

            return null;
        }

        private void GenerateMapOnServer()
        {
            if (_mapSettings == null)
            {
                Debug.LogError("[NetworkMapManager] MapGenerationSettings가 설정되지 않았습니다!");
                SetLoadingPhase(MapLoadingPhase.Failed, 1f);
                return;
            }

            MapSeed.Value = _mapSettings.GenerateSeed();

            Debug.Log($"[NetworkMapManager] Creating new map | Seed: {MapSeed.Value}");
            SetLoadingPhase(MapLoadingPhase.GeneratingLayout, 0.15f);
            _mapGenerator = new MapGenerator(_mapSettings, this.transform, IsServerInitialized);

            if (!_mapGenerator.GenerateMap(MapSeed.Value, _selectedTemplate))
            {
                Debug.LogError("[Server] 맵 생성 실패!");
                SetLoadingPhase(MapLoadingPhase.Failed, 1f);
                return;
            }

            InitializeSpecialRoomDoorStatesForServer();
            bool isTutorialTemplate = IsTutorialTemplate(_selectedTemplate);

            SetLoadingPhase(MapLoadingPhase.SpawningLoot, 0.35f);
            if (isTutorialTemplate)
            {
                Debug.Log("[NetworkMapManager] Tutorial 템플릿에서는 튜토리얼 플로우가 지정 LootBox를 직접 스폰하므로 자동 LootBox 스폰을 건너뜁니다.");
            }
            else if (_spawnedLootBoxManager != null)
            {
                _spawnedLootBoxManager.SpawnLootBoxesForAllChunks(_mapGenerator);
            }
            else
            {
                Debug.LogError("[NetworkMapManager] _spawnedLootBoxManager is null during GenerateMapOnServer!");
            }

            SetLoadingPhase(MapLoadingPhase.InitializingOxygen, 0.45f);
            if (_spawnedOxygenDepletionManager != null)
            {
                var gameStateManager = FindFirstObjectByType<GameStateManager>();
                _spawnedOxygenDepletionManager.Initialize(_mapGenerator, gameStateManager, _mapSettings);
            }

            SetLoadingPhase(MapLoadingPhase.CreatingGround, 0.52f);
            CreateGroundObject();
            InitializeEscapeObjectiveForServer();

            SetLoadingPhase(MapLoadingPhase.BakingNavMesh, 0.62f);
            if (_spawnedNavMeshBaker != null)
            {
                _spawnedNavMeshBaker.BakeNavMeshForMap(_mapGenerator);
                Debug.Log("[NetworkMapManager] NavMesh 베이킹 완료");
            }

            SetLoadingPhase(MapLoadingPhase.SpawningMobs, 0.78f);
            if (isTutorialTemplate)
            {
                Debug.Log("[NetworkMapManager] Tutorial 템플릿에서는 튜토리얼 플로우가 카드 보상용 몹을 직접 스폰하므로 자동 몹 스폰을 건너뜁니다.");
            }
            else if (_spawnedMobSpawnManager != null)
            {
                _spawnedMobSpawnManager.SpawnMobsForAllChunks(_mapGenerator);
                Debug.Log("[NetworkMapManager] 몹 스폰 완료");
            }
            else
            {
                Debug.LogError("[NetworkMapManager] _spawnedMobSpawnManager is null during GenerateMapOnServer!");
            }

            SetLoadingPhase(MapLoadingPhase.SyncingMapData, 0.9f);
            SyncMapDataToClients();
        }

        private void SyncMapDataToClients()
        {
            NetworkChunkData[] chunks = _mapGenerator.ToNetworkArray();
            WallSegmentData[] wallSegments = _mapGenerator.ToWallSegmentArray();
            
            // SyncList에도 저장 (추후 늦게 접속하는 클라이언트용)
            _chunkList.Clear();
            foreach (var chunk in chunks)
            {
                _chunkList.Add(chunk);
            }
            
            _wallSegmentList.Clear();
            foreach (var segment in wallSegments)
            {
                _wallSegmentList.Add(segment);
            }

            EnsureSpecialDoorStateCount(_mapGenerator.SpecialRoomDoors.Count);

            Debug.Log($"[Server] 맵 동기화: Chunks={chunks.Length}, WallSegments={wallSegments.Length}, SpecialDoors={_specialDoorOpenStates.Count}");

            // SyncList가 클라이언트에 동기화된 후 IsMapReady를 true로 설정
            // 클라이언트는 OnChunkListChanged 또는 OnMapReadyChanged 콜백에서 렌더링
            _hasGeneratedMap = true;
            IsMapReady.Value = true;
            SetLoadingPhase(MapLoadingPhase.Ready, 1f);
        }

        private static bool IsTutorialTemplate(MapLayoutTemplate template)
        {
            return template != null &&
                   string.Equals(template.TemplateName, "Tutorial", StringComparison.OrdinalIgnoreCase);
        }

        private void RenderMapOnClient(int seed, NetworkChunkData[] networkChunks, WallSegmentData[] wallSegments)
        {
            if (_mapSettings == null)
            {
                Debug.LogError("[Client] MapGenerationSettings가 설정되지 않았습니다!");
                SetClientLoadingPhase(MapLoadingPhase.Failed, 1f);
                return;
            }

            Debug.Log($"[Client] 맵 렌더링 시작: Seed={seed}, ChunkCount={networkChunks.Length}, WallSegmentCount={wallSegments.Length}");
            SetClientLoadingPhase(MapLoadingPhase.RenderingClientMap, 0.92f);

            _mapGenerator = new MapGenerator(_mapSettings, this.transform, IsServerInitialized);

            if (!_mapGenerator.RenderMapFromNetworkData(networkChunks, wallSegments, seed))
            {
                Debug.LogError("[Client] 맵 렌더링 실패!");
                SetClientLoadingPhase(MapLoadingPhase.Failed, 1f);
                return;
            }

            var oxygenManager = FindFirstObjectByType<ProjectVoid.Map.OxygenDepletionManager>();
            if (oxygenManager != null)
            {
                oxygenManager.InitializeForClient(_mapGenerator, _mapSettings);
            }

            CreateGroundObject();
            ApplyAllSpecialDoorStatesToMap(true);
            InitializeEscapeObjectiveForClient();
            Debug.Log("[Client] Ground 오브젝트 생성 완료");
            Debug.Log("[Client] 맵 준비 완료 - 로컬 렌더링 상태 갱신 완료");
            SetClientLoadingPhase(MapLoadingPhase.Ready, 1f);
        }

        private void InitializeSpecialRoomDoorStatesForServer()
        {
            if (!IsServerInitialized || _mapGenerator == null)
            {
                return;
            }

            EnsureSpecialDoorStateCount(_mapGenerator.SpecialRoomDoors.Count);
            ApplyAllSpecialDoorStatesToMap(true);
            _nextSpecialDoorDetectionTime = Time.time + GetSpecialDoorDetectionInterval();
        }

        private void UpdateSpecialRoomDoorStates()
        {
            if (_mapGenerator == null || _mapGenerator.SpecialRoomDoors.Count == 0 || !IsMapReady.Value)
            {
                return;
            }

            float now = Time.time;
            if (now < _nextSpecialDoorDetectionTime)
            {
                return;
            }

            _nextSpecialDoorDetectionTime = now + GetSpecialDoorDetectionInterval();
            EnsureSpecialDoorStateCount(_mapGenerator.SpecialRoomDoors.Count);

            for (int i = 0; i < _mapGenerator.SpecialRoomDoors.Count; i++)
            {
                SpecialRoomDoorController door = _mapGenerator.SpecialRoomDoors[i];
                if (door == null)
                {
                    continue;
                }

                bool hasActivator = HasPlayerInDoorDetectionVolume(door);
                bool isCurrentlyOpen = i < _specialDoorOpenStates.Count && _specialDoorOpenStates[i];

                if (hasActivator)
                {
                    _specialDoorCloseReadyTimes[i] = -1f;
                    SetSpecialDoorOpenState(i, true);
                    continue;
                }

                if (!isCurrentlyOpen)
                {
                    _specialDoorCloseReadyTimes[i] = -1f;
                    continue;
                }

                if (_specialDoorCloseReadyTimes[i] < 0f)
                {
                    _specialDoorCloseReadyTimes[i] = now + GetSpecialDoorCloseDelay();
                    continue;
                }

                if (now >= _specialDoorCloseReadyTimes[i])
                {
                    _specialDoorCloseReadyTimes[i] = -1f;
                    SetSpecialDoorOpenState(i, false);
                }
            }
        }

        private bool HasPlayerInDoorDetectionVolume(SpecialRoomDoorController door)
        {
            if (door == null)
            {
                return false;
            }

            int hitCount = door.OverlapPlayerColliders(_specialDoorPlayerBuffer, ResolvePlayerLayerMask());
            for (int i = 0; i < hitCount; i++)
            {
                Collider hitCollider = _specialDoorPlayerBuffer[i];
                _specialDoorPlayerBuffer[i] = null;

                if (hitCollider == null)
                {
                    continue;
                }

                PlayerController player = hitCollider.GetComponentInParent<PlayerController>();
                if (player == null || !player.isActiveAndEnabled)
                {
                    continue;
                }

                PlayerCombat combat = player.GetComponent<PlayerCombat>();
                if (combat != null && !combat.IsAlive)
                {
                    continue;
                }

                return true;
            }

            return false;
        }

        private void SetSpecialDoorOpenState(int doorIndex, bool isOpen)
        {
            if (doorIndex < 0 || doorIndex >= _specialDoorOpenStates.Count)
            {
                return;
            }

            if (_specialDoorOpenStates[doorIndex] != isOpen)
            {
                _specialDoorOpenStates[doorIndex] = isOpen;
            }

            ApplySpecialDoorStateToMap(doorIndex, isOpen, false);
        }

        private void EnsureSpecialDoorStateCount(int targetCount)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            targetCount = Mathf.Max(0, targetCount);
            if (_specialDoorOpenStates.Count != targetCount)
            {
                _specialDoorOpenStates.Clear();
                for (int i = 0; i < targetCount; i++)
                {
                    _specialDoorOpenStates.Add(false);
                }
            }

            while (_specialDoorCloseReadyTimes.Count < targetCount)
            {
                _specialDoorCloseReadyTimes.Add(-1f);
            }

            while (_specialDoorCloseReadyTimes.Count > targetCount)
            {
                _specialDoorCloseReadyTimes.RemoveAt(_specialDoorCloseReadyTimes.Count - 1);
            }
        }

        private void ApplyAllSpecialDoorStatesToMap(bool immediate)
        {
            if (_mapGenerator == null)
            {
                return;
            }

            int doorCount = _mapGenerator.SpecialRoomDoors.Count;
            for (int i = 0; i < doorCount; i++)
            {
                bool isOpen = i < _specialDoorOpenStates.Count && _specialDoorOpenStates[i];
                ApplySpecialDoorStateToMap(i, isOpen, immediate);
            }
        }

        private void ApplySpecialDoorStateToMap(int doorIndex, bool isOpen, bool immediate)
        {
            if (_mapGenerator == null ||
                doorIndex < 0 ||
                doorIndex >= _mapGenerator.SpecialRoomDoors.Count)
            {
                return;
            }

            SpecialRoomDoorController door = _mapGenerator.SpecialRoomDoors[doorIndex];
            if (door != null)
            {
                door.ApplyOpenState(isOpen, immediate);
            }
        }

        private float GetSpecialDoorDetectionInterval()
        {
            return Mathf.Max(0.02f, _mapSettings != null ? _mapSettings.SpecialDoorDetectionInterval : 0.1f);
        }

        private float GetSpecialDoorCloseDelay()
        {
            return Mathf.Max(0f, _mapSettings != null ? _mapSettings.SpecialDoorCloseDelay : 0.35f);
        }

        private int ResolvePlayerLayerMask()
        {
            if (_playerLayerMask != 0)
            {
                return _playerLayerMask;
            }

            int playerLayer = LayerMask.NameToLayer(PLAYER_LAYER_NAME);
            _playerLayerMask = playerLayer >= 0 ? 1 << playerLayer : Physics.DefaultRaycastLayers;
            return _playerLayerMask;
        }

        private void SetLoadingPhase(MapLoadingPhase phase, float progress)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            LoadingPhase.Value = phase;
            LoadingProgress.Value = Mathf.Clamp01(progress);
        }

        private void SetClientLoadingPhase(MapLoadingPhase phase, float progress)
        {
            Debug.Log($"[NetworkMapManager] Client loading phase: {phase} ({Mathf.RoundToInt(Mathf.Clamp01(progress) * 100f)}%)");
        }

        private void CreateGroundObject()
        {
            if (_groundObject != null)
            {
                Destroy(_groundObject);
            }

            int chunkSize = _mapSettings.ChunkSize;
            float mapWidth = _mapGenerator.MapWidth * chunkSize;
            float mapHeight = _mapGenerator.MapHeight * chunkSize;
            float padding = 10f;

            float groundWidth = mapWidth + padding * 2;
            float groundDepth = mapHeight + padding * 2;

            Vector3 mapCenter = _mapGenerator.GetMapCenter();
            Vector3 groundPosition = new Vector3(
                mapCenter.x,
                GROUND_SURFACE_Y - (GROUND_COLLIDER_THICKNESS * 0.5f),
                mapCenter.z);

            _groundObject = new GameObject("Ground");
            _groundObject.transform.position = groundPosition;
            _groundObject.layer = LayerMask.NameToLayer("Ground");

            BoxCollider groundCollider = _groundObject.AddComponent<BoxCollider>();
            groundCollider.size = new Vector3(groundWidth, GROUND_COLLIDER_THICKNESS, groundDepth);
            groundCollider.center = Vector3.zero;

            Debug.Log($"[NetworkMapManager] Ground 생성: Size=({groundWidth}, {GROUND_COLLIDER_THICKNESS}, {groundDepth}), Position={groundPosition}");
        }

        public bool IsReady()
        {
            return IsMapReady.Value && _hasGeneratedMap;
        }

        public MapLayoutTemplate CurrentTemplate => _selectedTemplate != null
            ? _selectedTemplate
            : (_mapSettings?.MapTemplates?.Length > 0 ? _mapSettings.MapTemplates[0] : null);

        public int ChunkSize => _mapSettings?.ChunkSize ?? 50;

        public Vector3 GetPlayerSpawnPosition(int playerIndex)
        {
            if (!TryGetSpawnChunkGridPosition(playerIndex, out Vector2Int gridPosition))
            {
                return GetDefaultSpawnPosition(playerIndex);
            }

            if (TryGetNavMeshSpawnPosition(gridPosition, out Vector3 navMeshSpawnPosition))
            {
                Debug.Log($"[NetworkMapManager] Player {playerIndex} NavMesh 스폰 위치: {navMeshSpawnPosition}");
                return navMeshSpawnPosition;
            }

            Vector3 fallbackSpawnPosition = GetDoorFrontWorldPosition(gridPosition);
            Debug.LogWarning($"[NetworkMapManager] Player {playerIndex} NavMesh 스폰 탐색 실패. 문 앞 위치로 폴백: {fallbackSpawnPosition}");
            return fallbackSpawnPosition;
        }

        private Vector2 GetDoorFrontOffset(Vector2Int gridPosition)
        {
            if (_mapGenerator == null) return Vector2.zero;

            if (!_mapGenerator.PlacedChunks.TryGetValue(gridPosition, out var chunkInstance))
            {
                return Vector2.zero;
            }

            int chunkSize = ChunkSize;
            float offsetDistance = chunkSize * 0.25f;

            var doorDirections = chunkInstance.GetDoorDirections();

            if (doorDirections.Count == 0) return Vector2.zero;

            Direction[] priorityOrder = { Direction.North, Direction.East, Direction.South, Direction.West };

            foreach (var direction in priorityOrder)
            {
                if (doorDirections.Contains(direction))
                {
                    return direction switch
                    {
                        Direction.North => new Vector2(0, -offsetDistance),
                        Direction.South => new Vector2(0, offsetDistance),
                        Direction.East => new Vector2(-offsetDistance, 0),
                        Direction.West => new Vector2(offsetDistance, 0),
                        _ => Vector2.zero
                    };
                }
            }

            return Vector2.zero;
        }

        public float GetPlayerSpawnRotation(int playerIndex)
        {
            if (!TryGetSpawnChunkGridPosition(playerIndex, out Vector2Int gridPosition))
            {
                return 0f;
            }

            return GetDoorFacingRotation(gridPosition);
        }

        private bool TryGetSpawnChunkGridPosition(int playerIndex, out Vector2Int gridPosition)
        {
            gridPosition = default;

            MapLayoutTemplate template = CurrentTemplate;

            if (template == null)
            {
                Debug.LogWarning("[NetworkMapManager] MapLayoutTemplate이 없습니다. 기본 위치 반환.");
                return false;
            }

            if (template.ValidSpawnPointCount == 0)
            {
                Debug.LogWarning("[NetworkMapManager] 스폰 포인트가 설정되지 않았습니다. 기본 위치 반환.");
                return false;
            }

            PlayerSpawnPoint[] allSpawnPoints = template.PlayerSpawnPoints;
            if (allSpawnPoints == null || allSpawnPoints.Length == 0)
            {
                Debug.LogWarning("[NetworkMapManager] 스폰 포인트 배열이 비어있습니다. 기본 위치 반환.");
                return false;
            }

            Vector2Int templateCenter = template.GetCenterPosition();
            int validIndex = 0;
            int targetValidIndex = playerIndex % template.ValidSpawnPointCount;

            for (int i = 0; i < allSpawnPoints.Length; i++)
            {
                if (!allSpawnPoints[i].IsValid)
                {
                    continue;
                }

                if (validIndex != targetValidIndex)
                {
                    validIndex++;
                    continue;
                }

                gridPosition = new Vector2Int(
                    allSpawnPoints[i].GridPosition.x - templateCenter.x,
                    allSpawnPoints[i].GridPosition.y - templateCenter.y
                );

                if (_mapGenerator == null || !_mapGenerator.PlacedChunks.ContainsKey(gridPosition))
                {
                    Debug.LogError($"[NetworkMapManager] Player {playerIndex} 스폰 포인트에 청크가 없습니다!");
                    return false;
                }

                return true;
            }

            return false;
        }

        private bool TryGetNavMeshSpawnPosition(Vector2Int gridPosition, out Vector3 spawnPosition)
        {
            spawnPosition = Vector3.zero;

            if (_spawnedNavMeshBaker == null || !_spawnedNavMeshBaker.IsNavMeshBaked)
            {
                return false;
            }

            Bounds chunkBounds = GetSpawnChunkBounds(gridPosition);
            Vector3 doorFrontCandidate = GetDoorFrontWorldPosition(gridPosition);
            if (TrySampleNavMeshPositionInChunk(doorFrontCandidate, chunkBounds, out spawnPosition))
            {
                return true;
            }

            Vector3 chunkCenter = GetChunkCenterWorldPosition(gridPosition);
            Vector3 boundsExtents = chunkBounds.extents;

            for (int i = 0; i < SPAWN_CHUNK_SEARCH_PATTERN.Length; i++)
            {
                Vector2 pattern = SPAWN_CHUNK_SEARCH_PATTERN[i];
                Vector3 candidatePosition = new Vector3(
                    chunkCenter.x + (boundsExtents.x * pattern.x),
                    chunkCenter.y,
                    chunkCenter.z + (boundsExtents.z * pattern.y));

                if (TrySampleNavMeshPositionInChunk(candidatePosition, chunkBounds, out spawnPosition))
                {
                    return true;
                }
            }

            return false;
        }

        private bool TrySampleNavMeshPositionInChunk(Vector3 candidatePosition, Bounds chunkBounds, out Vector3 spawnPosition)
        {
            spawnPosition = Vector3.zero;

            if (!NavMesh.SamplePosition(candidatePosition, out NavMeshHit navMeshHit, SPAWN_NAVMESH_SAMPLE_DISTANCE, NavMesh.AllAreas))
            {
                return false;
            }

            Vector3 chunkCheckPosition = new Vector3(navMeshHit.position.x, chunkBounds.center.y, navMeshHit.position.z);
            if (!chunkBounds.Contains(chunkCheckPosition))
            {
                return false;
            }

            spawnPosition = navMeshHit.position + Vector3.up * NAVMESH_SPAWN_HEIGHT_OFFSET;
            return true;
        }

        private Bounds GetSpawnChunkBounds(Vector2Int gridPosition)
        {
            float paddedChunkSize = Mathf.Max(1f, ChunkSize - (SPAWN_CHUNK_PADDING * 2f));
            return new Bounds(
                GetChunkCenterWorldPosition(gridPosition),
                new Vector3(paddedChunkSize, 10f, paddedChunkSize));
        }

        private Vector3 GetChunkCenterWorldPosition(Vector2Int gridPosition)
        {
            int chunkSize = ChunkSize;
            float worldX = (gridPosition.x * chunkSize) + (chunkSize / 2f);
            float worldZ = (gridPosition.y * chunkSize) + (chunkSize / 2f);
            return new Vector3(worldX, DEFAULT_SPAWN_HEIGHT, worldZ);
        }

        private Vector3 GetDoorFrontWorldPosition(Vector2Int gridPosition)
        {
            Vector2 doorOffset = GetDoorFrontOffset(gridPosition);
            return GridToWorldPosition(gridPosition.x, gridPosition.y, doorOffset);
        }

        private float GetDoorFacingRotation(Vector2Int gridPosition)
        {
            if (_mapGenerator == null) return 0f;

            if (!_mapGenerator.PlacedChunks.TryGetValue(gridPosition, out var chunkInstance))
            {
                return 0f;
            }

            var doorDirections = chunkInstance.GetDoorDirections();
            
            if (doorDirections.Count == 0) return 0f;

            Direction[] priorityOrder = { Direction.North, Direction.East, Direction.South, Direction.West };
            
            foreach (var direction in priorityOrder)
            {
                if (doorDirections.Contains(direction))
                {
                    return direction switch
                    {
                        Direction.North => 0f,
                        Direction.South => 180f,
                        Direction.East => 90f,
                        Direction.West => 270f,
                        _ => 0f
                    };
                }
            }

            return 0f;
        }

        private Vector3 GridToWorldPosition(int gridX, int gridY, Vector2 localOffset)
        {
            int chunkSize = ChunkSize;

            float worldX = (gridX * chunkSize) + (chunkSize / 2f) + localOffset.x;
            float worldZ = (gridY * chunkSize) + (chunkSize / 2f) + localOffset.y;
            float worldY = DEFAULT_SPAWN_HEIGHT;

            return new Vector3(worldX, worldY, worldZ);
        }

        private Vector3 GetDefaultSpawnPosition(int playerIndex)
        {
            float radius = 10f;
            float angle = (playerIndex * 45f) * Mathf.Deg2Rad;
            float x = Mathf.Cos(angle) * radius;
            float z = Mathf.Sin(angle) * radius;
            return new Vector3(x, DEFAULT_SPAWN_HEIGHT, z);
        }
    }
}
