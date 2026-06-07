using UnityEngine;

namespace ProjectVoid.Map
{
    /// <summary>
    /// 게임 모드별 템플릿 세트
    /// </summary>
    [System.Serializable]
    public struct MapTemplateSet
    {
        public GameMode GameMode;
        public int MinPlayers;
        public int MaxPlayers;
        public MapLayoutTemplate[] Templates;
    }

    /// <summary>
    /// 맵 생성 설정을 저장하는 ScriptableObject
    /// </summary>
    [CreateAssetMenu(fileName = "MapGenerationSettings", menuName = "Project VOID/Map/Generation Settings")]
    public class MapGenerationSettings : ScriptableObject
    {
        #region Serialized Fields

        [Header("청크 기본 설정")]
        [Tooltip("청크 하나의 크기 (타일 개수)")]
        [SerializeField] private int _chunkSize = 10;

        [Header("중앙 클러스터")]
        [Tooltip("중앙 클러스터용 청크 프리팹 데이터")]
        [SerializeField] private ChunkPrefabData[] _centralChunks;

        [Header("청크 타입")]
        [Tooltip("일반 청크 프리팹 데이터 풀")]
        [SerializeField] private ChunkPrefabData[] _normalChunks;

        [Tooltip("스페셜 청크 프리팹 데이터 풀")]
        [SerializeField] private ChunkPrefabData[] _specialChunks;

        [Header("게임 모드별 템플릿")]
        [Tooltip("게임 모드 및 인원수에 따른 템플릿 세트")]
        [SerializeField] private MapTemplateSet[] _templateSets;

        [Tooltip("이웃 청크가 있을 때 문 생성 확률 (0-1, 낮을수록 막힌 벽이 많음)")]
        [SerializeField] [Range(0f, 1f)] private float _doorGenerationProbability = 0.7f;

        [Header("벽/문 프리팹")]
        [Tooltip("벽 GameObject 프리팹 (이웃이 없는 방향에 생성)")]
        [SerializeField] private GameObject _wallPrefab;

        [Tooltip("문 GameObject 프리팹 (이웃이 있는 방향에 생성, 선택사항)")]
        [SerializeField] private GameObject _doorPrefab;

        [Tooltip("벽 배치 간격 (벽을 몇 유닛마다 배치할지)")]
        [SerializeField] [Range(0.1f, 10f)] private float _wallSpacing = 1f;

        [Header("스페셜방 자동문")]
        [Tooltip("스페셜방과 연결된 문을 닫힌 자동문으로 생성할지 여부")]
        [SerializeField] private bool _enableSpecialRoomDoors = true;

        [Tooltip("스페셜방에 배치할 닫힌 자동문 프리팹입니다. 기존 열린 문 프리팹과 별도로 사용합니다.")]
        [SerializeField] private GameObject _specialDoorPrefab;

        [Tooltip("자동문 패널 높이입니다. FOV 차폐 레이 높이보다 높아야 합니다.")]
        [SerializeField] [Min(0.5f)] private float _specialDoorPanelHeight = 6f;

        [Tooltip("자동문 중앙 차폐 패널의 두께입니다.")]
        [SerializeField] [Min(0.05f)] private float _specialDoorPanelThickness = 0.45f;

        [Tooltip("좌우 패널이 열릴 때 각 패널이 이동하는 거리입니다.")]
        [SerializeField] [Min(0.1f)] private float _specialDoorPanelOpenOffset = 3.2f;

        [Tooltip("자동문 패널 이동 속도입니다.")]
        [SerializeField] [Min(0.1f)] private float _specialDoorAnimationSpeed = 9f;

        [Tooltip("문 주변 플레이어 감지 박스의 가로 폭입니다.")]
        [SerializeField] [Min(0.5f)] private float _specialDoorDetectionWidth = 8f;

        [Tooltip("문 앞뒤 플레이어 감지 박스의 깊이입니다.")]
        [SerializeField] [Min(0.5f)] private float _specialDoorDetectionDepth = 8f;

        [Tooltip("문 주변 플레이어 감지 박스의 높이입니다.")]
        [SerializeField] [Min(0.5f)] private float _specialDoorDetectionHeight = 4f;

        [Tooltip("감지 영역에서 플레이어가 사라진 뒤 닫기까지 기다리는 시간입니다.")]
        [SerializeField] [Min(0f)] private float _specialDoorCloseDelay = 0.35f;

        [Tooltip("서버가 자동문 감지 영역을 검사하는 주기입니다.")]
        [SerializeField] [Min(0.02f)] private float _specialDoorDetectionInterval = 0.1f;

        [Header("청크 라이트맵")]
        [Tooltip("청크 프리팹에 연결된 사전 베이크 라이트맵 데이터를 런타임에 적용할지 여부입니다.")]
        [SerializeField] private bool _enableChunkLightmaps = true;

        [Tooltip("라이트맵 적용이 성공한 청크의 실시간 Light 컴포넌트를 비활성화합니다.")]
        [SerializeField] private bool _disableChunkRealtimeLightsWhenLightmapped = true;

        [Tooltip("라이트맵 데이터 누락이나 Renderer 매핑 오류를 경고 로그로 출력합니다.")]
        [SerializeField] private bool _logChunkLightmapWarnings = true;

        [Header("시드")]
        [Tooltip("랜덤 시드 사용 (체크 해제 시 고정 시드 사용)")]
        [SerializeField] private bool _useRandomSeed = true;

        [Tooltip("고정 시드 값 (디버깅용)")]
        [SerializeField] private int _fixedSeed = 12345;

        #endregion

        #region Properties

        /// <summary>
        /// 청크 크기 (타일 개수)
        /// </summary>
        public int ChunkSize => _chunkSize;

        /// <summary>
        /// 중앙 청크 배열
        /// </summary>
        public ChunkPrefabData[] CentralChunks => _centralChunks;

        /// <summary>
        /// 일반 청크 배열
        /// </summary>
        public ChunkPrefabData[] NormalChunks => _normalChunks;

        /// <summary>
        /// 스페셜 청크 배열
        /// </summary>
        public ChunkPrefabData[] SpecialChunks => _specialChunks;

        /// <summary>
        /// 랜덤 시드 사용 여부
        /// </summary>
        public bool UseRandomSeed => _useRandomSeed;

        /// <summary>
        /// 고정 시드 값
        /// </summary>
        public int FixedSeed => _fixedSeed;

        /// <summary>
        /// 게임 모드별 템플릿 세트 배열
        /// </summary>
        public MapTemplateSet[] TemplateSets => _templateSets;

        /// <summary>
        /// 맵 레이아웃 템플릿 배열 (첫 번째 템플릿 세트에서 가져옴, 호환성 유지용)
        /// </summary>
        public MapLayoutTemplate[] MapTemplates => _templateSets != null && _templateSets.Length > 0 ? _templateSets[0].Templates : null;

        /// <summary>
        /// 문 생성 확률 (0-1)
        /// </summary>
        public float DoorGenerationProbability => _doorGenerationProbability;

        /// <summary>
        /// 벽 프리팹
        /// </summary>
        public GameObject WallPrefab => _wallPrefab;

        /// <summary>
        /// 문 프리팹
        /// </summary>
        public GameObject DoorPrefab => _doorPrefab;

        /// <summary>
        /// 벽 배치 간격
        /// </summary>
        public float WallSpacing => _wallSpacing;

        /// <summary>
        /// 스페셜방 자동문 사용 여부입니다.
        /// </summary>
        public bool EnableSpecialRoomDoors => _enableSpecialRoomDoors;

        /// <summary>
        /// 스페셜방에 배치할 닫힌 자동문 프리팹입니다.
        /// </summary>
        public GameObject SpecialDoorPrefab => _specialDoorPrefab;

        /// <summary>
        /// 스페셜방 자동문 패널 높이입니다.
        /// </summary>
        public float SpecialDoorPanelHeight => _specialDoorPanelHeight;

        /// <summary>
        /// 스페셜방 자동문 패널 두께입니다.
        /// </summary>
        public float SpecialDoorPanelThickness => _specialDoorPanelThickness;

        /// <summary>
        /// 스페셜방 자동문 패널 열림 이동 거리입니다.
        /// </summary>
        public float SpecialDoorPanelOpenOffset => _specialDoorPanelOpenOffset;

        /// <summary>
        /// 스페셜방 자동문 애니메이션 속도입니다.
        /// </summary>
        public float SpecialDoorAnimationSpeed => _specialDoorAnimationSpeed;

        /// <summary>
        /// 스페셜방 자동문 감지 박스 가로 폭입니다.
        /// </summary>
        public float SpecialDoorDetectionWidth => _specialDoorDetectionWidth;

        /// <summary>
        /// 스페셜방 자동문 감지 박스 깊이입니다.
        /// </summary>
        public float SpecialDoorDetectionDepth => _specialDoorDetectionDepth;

        /// <summary>
        /// 스페셜방 자동문 감지 박스 높이입니다.
        /// </summary>
        public float SpecialDoorDetectionHeight => _specialDoorDetectionHeight;

        /// <summary>
        /// 스페셜방 자동문 닫힘 지연 시간입니다.
        /// </summary>
        public float SpecialDoorCloseDelay => _specialDoorCloseDelay;

        /// <summary>
        /// 스페셜방 자동문 감지 주기입니다.
        /// </summary>
        public float SpecialDoorDetectionInterval => _specialDoorDetectionInterval;

        /// <summary>
        /// 청크 사전 베이크 라이트맵 적용 여부입니다.
        /// </summary>
        public bool EnableChunkLightmaps => _enableChunkLightmaps;

        /// <summary>
        /// 라이트맵 적용 성공 시 청크 내부 실시간 Light를 비활성화할지 여부입니다.
        /// </summary>
        public bool DisableChunkRealtimeLightsWhenLightmapped => _disableChunkRealtimeLightsWhenLightmapped;

        /// <summary>
        /// 청크 라이트맵 적용 경고 로그 출력 여부입니다.
        /// </summary>
        public bool LogChunkLightmapWarnings => _logChunkLightmapWarnings;

        #endregion

        #region Public Methods

        /// <summary>
        /// 현재 설정에 따라 시드를 생성합니다.
        /// </summary>
        public int GenerateSeed()
        {
            return _useRandomSeed ? Random.Range(int.MinValue, int.MaxValue) : _fixedSeed;
        }

        /// <summary>
        /// 가중치를 고려하여 일반 청크를 랜덤하게 선택합니다.
        /// </summary>
        public ChunkPrefabData GetRandomNormalChunk()
        {
            return GetWeightedRandomChunk(_normalChunks, "Normal");
        }

        /// <summary>
        /// 가중치를 고려하여 스페셜 청크를 랜덤하게 선택합니다.
        /// </summary>
        public ChunkPrefabData GetRandomSpecialChunk()
        {
            return GetWeightedRandomChunk(_specialChunks, "Special");
        }

        /// <summary>
        /// 가중치를 고려하여 중앙 청크를 랜덤하게 선택합니다.
        /// </summary>
        public ChunkPrefabData GetRandomCentralChunk()
        {
            return GetWeightedRandomChunk(_centralChunks, "Central");
        }

        /// <summary>
        /// 게임 모드와 플레이어 수에 맞는 템플릿 배열을 반환합니다.
        /// </summary>
        /// <param name="mode">게임 모드</param>
        /// <param name="playerCount">플레이어 수</param>
        /// <returns>해당 조건에 맞는 템플릿 배열, 없으면 기본 템플릿</returns>
        public MapLayoutTemplate[] GetTemplatesForMode(GameMode mode, int playerCount)
        {
            if (_templateSets == null || _templateSets.Length == 0)
            {
                Debug.LogError("[MapGenerationSettings] 템플릿 세트가 설정되지 않았습니다!");
                return null;
            }

            // 게임 모드와 플레이어 수에 맞는 템플릿 찾기
            foreach (var set in _templateSets)
            {
                if (set.GameMode == mode &&
                    playerCount >= set.MinPlayers &&
                    playerCount <= set.MaxPlayers &&
                    set.Templates != null && set.Templates.Length > 0)
                {
                    return set.Templates;
                }
            }

            // 랭크 템플릿이 별도로 없으면 일반 8인 템플릿으로 폴백
            if (mode == GameMode.Ranked)
            {
                foreach (var set in _templateSets)
                {
                    if (set.GameMode == GameMode.EightPlayer &&
                        playerCount >= set.MinPlayers &&
                        playerCount <= set.MaxPlayers &&
                        set.Templates != null && set.Templates.Length > 0)
                    {
                        Debug.LogWarning("[MapGenerationSettings] Ranked 템플릿이 없어 EightPlayer 템플릿으로 대체합니다.");
                        return set.Templates;
                    }
                }
            }

            // 매칭되는 세트가 없으면 첫 번째 템플릿 세트 반환 (fallback)
            Debug.LogWarning($"[MapGenerationSettings] {mode} ({playerCount}명)에 맞는 템플릿을 찾을 수 없어 첫 번째 템플릿 세트 사용");
            return _templateSets[0].Templates;
        }

        #endregion

        #region Helper Methods

        /// <summary>
        /// 가중치 기반 랜덤 선택
        /// </summary>
        private ChunkPrefabData GetWeightedRandomChunk(ChunkPrefabData[] chunks, string chunkType)
        {
            if (chunks == null || chunks.Length == 0)
            {
                Debug.LogError($"[{chunkType}] 청크 배열이 비어있습니다! MapGenerationSettings에서 {chunkType} Chunks를 설정해주세요.");
                return null;
            }

            // null이 아닌 청크만 필터링
            var validChunks = new System.Collections.Generic.List<ChunkPrefabData>();
            foreach (var chunk in chunks)
            {
                if (chunk != null && chunk.ChunkPrefab != null)
                {
                    validChunks.Add(chunk);
                }
                else if (chunk != null && chunk.ChunkPrefab == null)
                {
                    Debug.LogError($"[{chunkType}] ChunkPrefabData '{chunk.name}'의 ChunkPrefab 필드가 null입니다!");
                }
            }

            if (validChunks.Count == 0)
            {
                Debug.LogError($"[{chunkType}] 유효한 청크가 없습니다! 모든 ChunkPrefabData에 프리팹을 할당해주세요.");
                return null;
            }

            // 전체 가중치 합계 계산
            float totalWeight = 0f;
            foreach (var chunk in validChunks)
            {
                totalWeight += chunk.SpawnWeight;
            }

            // 랜덤 값 선택
            float randomValue = Random.Range(0f, totalWeight);

            // 가중치에 따라 청크 선택
            float currentWeight = 0f;
            foreach (var chunk in validChunks)
            {
                currentWeight += chunk.SpawnWeight;
                if (randomValue <= currentWeight)
                {
                    return chunk;
                }
            }

            // Fallback
            return validChunks[0];
        }

        #endregion

        #region Unity Lifecycle

        private void OnValidate()
        {
            // 유효성 검사
            if (_centralChunks == null || _centralChunks.Length == 0)
            {
                Debug.LogWarning("중앙 청크가 설정되지 않았습니다!");
            }

            if (_normalChunks == null || _normalChunks.Length == 0)
            {
                Debug.LogWarning("일반 청크가 설정되지 않았습니다!");
            }

            if (_specialChunks == null || _specialChunks.Length == 0)
            {
                Debug.LogWarning("스페셜 청크가 설정되지 않았습니다!");
            }

            if (_templateSets == null || _templateSets.Length == 0)
            {
                Debug.LogWarning("맵 템플릿 세트가 설정되지 않았습니다!");
            }
        }

        #endregion
    }
}
