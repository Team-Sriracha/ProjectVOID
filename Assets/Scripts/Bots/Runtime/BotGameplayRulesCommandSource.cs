using FishNet;
using FishNet.Object;
using ProjectVoid.Bots;
using ProjectVoid.Map;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectVoid.Bots.Runtime
{
    /// <summary>
    /// 실제 플레이어 프리팹의 서버 봇 입력 경로를 사용하는 규칙 기반 전투 상대입니다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerController))]
    [RequireComponent(typeof(PlayerAimController))]
    [RequireComponent(typeof(PlayerCombat))]
    [RequireComponent(typeof(NetworkedWeapon))]
    [RequireComponent(typeof(PlayerInventory))]
    public sealed class BotGameplayRulesCommandSource : MonoBehaviour, IBotCommandSource
    {
        #region Constants

        private const string DEFAULT_TEST_GUN_ITEM_ID = "Rifle";
        private const string HAND_WEAPON_ID = "Hand";
        private const float TARGET_AIM_HEIGHT = 1.2f;
        private const float TARGET_SEARCH_INTERVAL = 0.15f;
        private const float MIN_FIRE_DISTANCE = 1.25f;
        private const float DEFAULT_WEAPON_RANGE = 10f;
        private const float DEFAULT_PREFERRED_DISTANCE = 13f;
        private const float LOOT_BOX_MELEE_TOUCH_ATTACK_DISTANCE = 0.45f;
        private const float MIN_AIM_RANGE_ADVANTAGE = 0.5f;
        private const float DEFAULT_COMBAT_AIM_SMOOTHING_SPEED = 18f;
        private const float MELEE_COMBAT_STRAFE_WEIGHT = 0.38f;
        private const float RANGED_COMBAT_STRAFE_WEIGHT = 0.28f;
        private const float RANGED_COMBAT_BACKSTEP_WEIGHT = 1f;
        private const float RANGED_COMBAT_APPROACH_WEIGHT = 0.55f;
        private const float DEFAULT_LEAD_SHOT_MAX_PREDICTION_TIME = 1.5f;
        private const float DEFAULT_LEAD_SHOT_MIN_SURFACE_DISTANCE = 3f;
        private const float SHOTGUN_LIKE_SPREAD_ANGLE = 4f;
        private const float MIN_LEAD_TARGET_SPEED = 0.05f;
        private const float DEFAULT_TEACHER_DASH_COOLDOWN_SECONDS = 2.75f;
        private const float DEFAULT_DASH_MIN_MOVE_MAGNITUDE = 0.2f;
        private const float DEFAULT_DASH_MELEE_APPROACH_DISTANCE = 2.4f;
        private const float DEFAULT_DASH_RANGED_RETREAT_DISTANCE = 4.25f;
        private const float DEFAULT_DASH_WORLD_OBJECTIVE_DISTANCE = 12f;
        private const float DEFAULT_DASH_TARGET_ALIGNMENT = 0.55f;
        private const float DEFAULT_DASH_WORLD_ALIGNMENT = 0.7f;
        private const float DEFAULT_HANDICAP_FIRE_INTERVAL_SECONDS = 0.35f;
        private const float DEFAULT_HANDICAP_FIRE_BURST_SECONDS = 0.08f;
        private const float TEACHER_SKILL_RETRY_INTERVAL_SECONDS = 0.35f;
        private const float TEACHER_AIM_RELEASE_SKILL_HOLD_SECONDS = 0.18f;
        private const float TEACHER_HOLD_SKILL_HOLD_SECONDS = 0.45f;
        private const float TEACHER_SKILL_RANGE_PADDING = 0.85f;
        private const float MAP_LIMIT_STEERING_PROBE_DISTANCE = 2.4f;
        private const float MAP_LIMIT_STEERING_PROBE_RADIUS = 0.32f;
        private const float MAP_LIMIT_STEERING_PROBE_HEIGHT = 0.55f;
        private const float MAP_LIMIT_STEERING_NAVMESH_SAMPLE_DISTANCE = 0.8f;
        private const float NAVMESH_REACHABLE_TARGET_SEARCH_RADIUS = 4.5f;
        private const int NAVMESH_REACHABLE_TARGET_RING_COUNT = 3;
        private const int NAVMESH_REACHABLE_TARGET_DIRECTION_COUNT = 12;

        #endregion

        #region Serialized Fields

        [Header("대상 / 장비")]
        [SerializeField] private PlayerCombat _preferredTargetCombat;
        [SerializeField] private string _testGunItemId = DEFAULT_TEST_GUN_ITEM_ID;
        [SerializeField] private bool _grantInfiniteAmmo;
        [SerializeField] private bool _useActualVisionOnly = true;

        [Tooltip("비교 실험용입니다. 활성화하면 LootBox를 열지 않고 에피소드 시작 시 근접/원거리 무기 후보 중 하나를 랜덤으로 지급합니다.")]
        [SerializeField] private bool _useRandomStartingWeapon;

        [Tooltip("랜덤 시작 무기 후보에 GunData 기반 원거리 무기를 포함합니다.")]
        [SerializeField] private bool _includeRangedStartingWeapons = true;

        [Tooltip("랜덤 시작 무기 후보에 MeleeWeaponData 기반 근접 무기를 포함합니다.")]
        [SerializeField] private bool _includeMeleeStartingWeapons = true;

        [Tooltip("비어 있지 않으면 이 ItemID 목록만 랜덤 시작 무기 후보로 사용합니다. 비어 있으면 LootBox 드랍 가능 무기 전체를 사용합니다.")]
        [SerializeField] private string[] _startingWeaponItemIds;

        [Header("명령 적용")]
        [Tooltip("활성화하면 계산한 규칙 명령을 PlayerController에 직접 적용합니다. ML-Agents 데모 teacher로 사용할 때는 끄고 Heuristic 입력 생성에만 사용합니다.")]
        [SerializeField] private bool _applyCommandsToPlayerController;

        [Tooltip("활성화하면 규칙 소스가 주변 유용 아이템을 직접 줍습니다. ML teacher로 사용할 때는 명령 라벨만 제공하도록 꺼야 합니다.")]
        [SerializeField] private bool _allowWorldItemPickupSideEffects = true;

        [Tooltip("활성화하면 규칙 소스가 시작 무기 지급과 탄약 설정 같은 게임 상태 변경을 직접 수행합니다. ML teacher로 사용할 때는 꺼야 합니다.")]
        [SerializeField] private bool _allowGameplayStateSideEffects = true;

        [Header("규칙 기반 전투")]
        [SerializeField] [Min(0f)] private float _preferredDistance = DEFAULT_PREFERRED_DISTANCE;
        [SerializeField] [Range(0f, 1f)] private float _strafeWeight = 0.55f;
        [SerializeField] [Range(0f, 1f)] private float _seekHiddenTargetWeight = 0.75f;
        [SerializeField] [Min(0f)] private float _fireRangePadding = 0.5f;
        [SerializeField] [Min(0f)] private float _combatAimSmoothingSpeed = DEFAULT_COMBAT_AIM_SMOOTHING_SPEED;

        [Header("예측 조준")]
        [Tooltip("원거리 teacher가 현재 위치가 아니라 탄속과 대상 속도를 고려한 리드샷 방향을 조준합니다.")]
        [SerializeField] private bool _useLeadShotAim = true;

        [Tooltip("리드샷이 너무 멀리 앞질러 가지 않도록 예측 시간을 제한합니다.")]
        [SerializeField] [Min(0.1f)] private float _leadShotMaxPredictionTime = DEFAULT_LEAD_SHOT_MAX_PREDICTION_TIME;

        [Tooltip("이 거리보다 가까우면 리드샷 대신 직접 조준합니다.")]
        [SerializeField] [Min(0f)] private float _leadShotMinSurfaceDistance = DEFAULT_LEAD_SHOT_MIN_SURFACE_DISTANCE;

        [Header("대시 시연")]
        [Tooltip("Heuristic teacher가 근접 접근, 원거리 과근접 이탈, 장거리 탐색에서 실제 대시 입력을 시연합니다.")]
        [SerializeField] private bool _useTacticalDash = true;

        [Tooltip("Teacher가 대시를 다시 누르기 전 기다릴 최소 시간입니다. 실제 PlayerController 쿨다운과 별도로 대시 남발을 막습니다.")]
        [SerializeField] [Min(0.1f)] private float _teacherDashCooldownSeconds = DEFAULT_TEACHER_DASH_COOLDOWN_SECONDS;

        [Tooltip("대시 입력을 허용할 최소 이동 명령 크기입니다.")]
        [SerializeField] [Range(0f, 1f)] private float _dashMinMoveMagnitude = DEFAULT_DASH_MIN_MOVE_MAGNITUDE;

        [Tooltip("근접 무기가 이 거리보다 멀리서 접근 중이면 대시 접근을 시연합니다.")]
        [SerializeField] [Min(0f)] private float _dashMeleeApproachDistance = DEFAULT_DASH_MELEE_APPROACH_DISTANCE;

        [Tooltip("원거리 무기가 이 거리보다 가까운 상대에게서 멀어지는 중이면 대시 이탈을 시연합니다.")]
        [SerializeField] [Min(0f)] private float _dashRangedRetreatDistance = DEFAULT_DASH_RANGED_RETREAT_DISTANCE;

        [Tooltip("상대가 보이지 않고 월드 목적지가 이 거리보다 멀면 이동 대시를 시연합니다.")]
        [SerializeField] [Min(0f)] private float _dashWorldObjectiveDistance = DEFAULT_DASH_WORLD_OBJECTIVE_DISTANCE;

        [Tooltip("전투 대시 방향이 의도 방향과 이 내적 이상으로 정렬되어야 대시합니다.")]
        [SerializeField] [Range(-1f, 1f)] private float _dashTargetAlignment = DEFAULT_DASH_TARGET_ALIGNMENT;

        [Tooltip("월드 목적지 대시 방향이 목적지 방향과 이 내적 이상으로 정렬되어야 대시합니다.")]
        [SerializeField] [Range(-1f, 1f)] private float _dashWorldAlignment = DEFAULT_DASH_WORLD_ALIGNMENT;

        [Header("재장전 정책")]
        [Tooltip("적이 보일 때 재장전을 허용할 탄창 잔량 비율입니다.")]
        [SerializeField] [Range(0f, 1f)] private float _combatReloadMagazineThreshold01 = 0.2f;

        [Tooltip("적이 보이지 않을 때 재장전을 허용할 탄창 잔량 비율입니다.")]
        [SerializeField] [Range(0f, 1f)] private float _safeReloadMagazineThreshold01 = 0.45f;

        [Tooltip("재장전을 허용하기 위해 비어 있어야 하는 최소 탄 수입니다. 탄창이 매우 작은 무기는 자동으로 낮아집니다.")]
        [SerializeField] [Min(1)] private int _reloadMinMissingAmmo = 2;

        [Tooltip("재장전을 허용하기 위해 비어 있어야 하는 최소 탄창 비율입니다.")]
        [SerializeField] [Range(0f, 1f)] private float _reloadMinMissingAmmoRatio = 0.25f;

        [Header("NavMesh 보조")]
        [Tooltip("활성화하면 숨은 대상에게 직선으로 박지 않고 베이크된 NavMesh 경로의 다음 코너를 향해 이동합니다.")]
        [SerializeField] private bool _useNavMeshSteering = true;

        [Tooltip("현재 위치와 목표 위치를 NavMesh 위로 보정할 때 사용할 최대 탐색 거리입니다.")]
        [SerializeField] [Min(0.1f)] private float _navMeshSampleDistance = 2f;

        [Tooltip("Teacher/Rules 이동 시 벽과 MapObject로 막힌 방향을 그대로 시연하지 않고 가까운 열린 방향으로 우회합니다.")]
        [SerializeField] private bool _useMapLimitAwareSteering = true;

        [Header("탐색 조준")]
        [Tooltip("원거리 무기 장착 시 대상이 아직 보이지 않아도 조준 시야로 통로를 훑습니다.")]
        [SerializeField] private bool _useExplorationAimAssist = true;

        [Tooltip("탐색 조준이 기준 방향에서 좌우로 훑는 각도입니다.")]
        [SerializeField] [Range(0f, 90f)] private float _explorationAimSweepAngle = 35f;

        [Tooltip("탐색 조준 좌우 스윕 속도입니다.")]
        [SerializeField] [Min(0.05f)] private float _explorationAimSweepSpeed = 1.1f;

        [Header("학습 상대 난이도 보정")]
        [Tooltip("비활성화하면 규칙 상대가 조준만 하고 이동하지 않습니다.")]
        [SerializeField] private bool _trainingOpponentCanMove = true;

        [Tooltip("비활성화하면 규칙 상대가 조준/이동만 하고 발사하지 않습니다.")]
        [SerializeField] private bool _trainingOpponentCanFire = true;

        [Tooltip("비활성화하면 규칙 상대가 근접 무기 스킬을 사용하지 않습니다.")]
        [SerializeField] private bool _trainingOpponentCanUseSkills = true;

        [Tooltip("활성화하면 규칙 상대의 조준/발사 압박을 낮춰 ML 봇이 초반 발사 경험을 더 많이 쌓게 합니다. Teacher 시연에는 사용하지 않습니다.")]
        [SerializeField] private bool _useTrainingOpponentHandicap;

        [Tooltip("난이도 보정 중 규칙 상대 조준에 적용할 최대 좌우 오차 각도입니다.")]
        [SerializeField] [Range(0f, 30f)] private float _trainingOpponentAimErrorDegrees;

        [Tooltip("난이도 보정 중 규칙 상대가 새 발사 버스트를 시작하기 전 기다리는 시간입니다.")]
        [SerializeField] [Min(0f)] private float _trainingOpponentFireIntervalSeconds = DEFAULT_HANDICAP_FIRE_INTERVAL_SECONDS;

        [Tooltip("난이도 보정 중 규칙 상대가 한 번 발사 버스트를 유지하는 시간입니다.")]
        [SerializeField] [Min(0f)] private float _trainingOpponentFireBurstSeconds = DEFAULT_HANDICAP_FIRE_BURST_SECONDS;

        [Tooltip("난이도 보정 중 규칙 상대의 원거리 선호 거리에 곱할 배율입니다.")]
        [SerializeField] [Min(0.1f)] private float _trainingOpponentPreferredDistanceMultiplier = 1f;

        [Tooltip("난이도 보정 중 규칙 상대의 좌우 이동량에 곱할 배율입니다.")]
        [SerializeField] [Range(0f, 1f)] private float _trainingOpponentStrafeMultiplier = 1f;

        [Header("디버그")]
        [Tooltip("LootBox 목적지의 사거리 판정과 공격 입력 생성 로그를 출력합니다.")]
        [SerializeField] private bool _enableLootBoxAttackDebug;

        [Tooltip("LootBox 공격 디버그 로그 출력 간격입니다.")]
        [SerializeField] [Min(0.05f)] private float _lootBoxAttackDebugInterval = 0.5f;

        [Header("월드 탐색 / 소모품")]
        [Tooltip("상대가 보이지 않을 때 LootBox/소모품/원거리 탐색 지점을 목적지로 사용해 방 사이를 이동합니다.")]
        [SerializeField] private bool _useWorldExplorationObjectives = true;

        [Tooltip("탐색 목적지를 다시 선택하는 주기입니다.")]
        [SerializeField] [Min(0.5f)] private float _worldObjectiveRefreshSeconds = 4f;

        [Tooltip("탐색 목적지에 이 거리 안으로 접근하면 다음 목적지를 선택합니다.")]
        [SerializeField] [Min(0.5f)] private float _worldObjectiveReachedDistance = 2f;

        [Tooltip("소모품 드랍 아이템을 찾을 최대 거리입니다.")]
        [SerializeField] [Min(1f)] private float _consumableSearchRadius = 28f;

        [Tooltip("LootBox를 찾을 최대 거리입니다.")]
        [SerializeField] [Min(1f)] private float _lootBoxSearchRadius = 42f;

        [Tooltip("방 이동용 탐색 지점을 찾을 최대 거리입니다.")]
        [SerializeField] [Min(1f)] private float _explorationSearchRadius = 55f;

        [Tooltip("현재 위치와 너무 가까운 탐색 지점은 제외하기 위한 최소 거리입니다.")]
        [SerializeField] [Min(0f)] private float _explorationMinDistance = 10f;

        [Tooltip("이전 탐색 지점 근처를 다시 고르지 않기 위한 거리입니다.")]
        [SerializeField] [Min(0f)] private float _previousExplorationAvoidRadius = 8f;

        [Tooltip("봇이 이 거리 안의 유용한 소모품을 즉시 소비합니다.")]
        [SerializeField] [Min(0.1f)] private float _consumablePickupRadius = 2.1f;

        [Tooltip("HP가 이 비율보다 낮으면 회복 소모품/LootBox 목적지를 우선합니다.")]
        [SerializeField] [Range(0f, 1f)] private float _healthLootThreshold01 = 0.75f;

        [Tooltip("보유 탄약이 이 비율보다 낮으면 탄약 소모품/LootBox 목적지를 우선합니다.")]
        [SerializeField] [Range(0f, 1f)] private float _ammoLootThreshold01 = 0.45f;

        #endregion

        #region Private Fields

        private PlayerController _playerController;
        private PlayerAimController _aimController;
        private PlayerCombat _ownCombat;
        private NetworkedWeapon _weapon;
        private PlayerInventory _inventory;
        private VisionSource _visionSource;
        private OxygenDepletionManager _oxygenDepletionManager;
        private BotCommandFrame _lastCommandFrame = BotCommandFrame.Empty;
        private PlayerCombat _visibleTargetCombat;
        private bool _ammoSettingApplied;
        private bool _missingWeaponWarningLogged;
        private bool _forceStartingWeaponRefresh;
        private bool _overrideStartingGunAmmo;
        private bool _prioritizeLootBoxRecoveryOverVisibleTarget;
        private int _startingGunCurrentAmmoOverride;
        private int _startingGunReserveAmmoOverride;
        private float _nextTargetSearchTime;
        private float _strafeSeed;
        private Vector3 _smoothedCombatAimDirection;
        private PlayerCombat _trackedTargetCombat;
        private Vector3 _trackedTargetPosition;
        private Vector3 _trackedTargetVelocity;
        private float _trackedTargetTime;
        private float _nextDashAllowedTime;
        private NavMeshPath _navMeshPath;
        private BotWorldObjectiveKind _worldObjectiveKind;
        private Component _worldObjectiveTarget;
        private Vector3 _worldObjectivePosition;
        private bool _hasWorldObjective;
        private float _nextWorldObjectiveRefreshTime;
        private Vector3 _previousExplorationDestination;
        private bool _hasPreviousExplorationDestination;
        private float _nextLootBoxAttackDebugTime;
        private float _nextTrainingHandicapFireBurstTime;
        private float _trainingHandicapFireBurstEndTime;
        private bool _teacherSkillInputActive;
        private float _teacherSkillReleaseTime;
        private SkillActivationMode _teacherSkillActivationMode;
        private float _nextTeacherSkillAttemptTime;

        #endregion

        #region Properties

        /// <summary>
        /// 관전자 디버그가 표시할 마지막 명령 프레임입니다.
        /// </summary>
        public BotCommandFrame LastCommandFrame => _lastCommandFrame;

        /// <summary>
        /// 현재 실제 시야로 보고 있는 전투 대상입니다.
        /// </summary>
        public PlayerCombat VisibleTargetCombat => _visibleTargetCombat;

        /// <summary>
        /// 현재 이동/루팅 판단에서 사용하는 월드 목적지 종류입니다.
        /// </summary>
        public BotWorldObjectiveKind CurrentWorldObjectiveKind => _worldObjectiveKind;

        /// <summary>
        /// 현재 이동/루팅 판단에서 추적 중인 월드 목적지 컴포넌트입니다.
        /// </summary>
        public Component CurrentWorldObjectiveTarget => _worldObjectiveTarget;

        /// <summary>
        /// 현재 이동/루팅 판단에서 사용하는 월드 목적지 위치입니다.
        /// </summary>
        public Vector3 CurrentWorldObjectivePosition => _worldObjectivePosition;

        /// <summary>
        /// 현재 명시적인 월드 목적지가 있는지 반환합니다.
        /// </summary>
        public bool HasWorldObjective => _hasWorldObjective;

        /// <summary>
        /// 규칙 명령을 PlayerController에 직접 적용하는지 반환합니다.
        /// </summary>
        public bool AppliesCommandsToPlayerController => _applyCommandsToPlayerController;

        #endregion

        #region Unity Lifecycle

        private void OnEnable()
        {
            InitializeComponents();
            if (_applyCommandsToPlayerController)
            {
                _playerController?.SetServerBotCommandSource(this);
            }
            _strafeSeed = Random.Range(0f, 100f);
        }

        private void FixedUpdate()
        {
            TickServerCommand();
        }

        private void OnDisable()
        {
            if (_applyCommandsToPlayerController && _playerController != null)
            {
                _playerController.ClearServerBotCommandSourceIfMatches(this);
            }
        }

        #endregion

        #region IBotCommandSource

        /// <summary>
        /// 현재 프레임의 규칙 기반 봇 명령을 반환합니다.
        /// </summary>
        /// <param name="commandFrame">실제 플레이어 입력 파이프라인에 주입할 명령입니다.</param>
        public bool TryGetCommandFrame(out BotCommandFrame commandFrame)
        {
            commandFrame = _lastCommandFrame;
            return true;
        }

        #endregion

        #region Configuration

        /// <summary>
        /// 규칙 기반 명령을 실제 플레이어 입력 소스로 직접 적용할지 설정합니다.
        /// </summary>
        /// <param name="applyCommands">직접 적용 여부입니다. 데모 teacher 모드에서는 false로 둡니다.</param>
        public void SetCommandApplicationEnabled(bool applyCommands)
        {
            if (!applyCommands && _applyCommandsToPlayerController && _playerController != null)
            {
                _playerController.ClearServerBotCommandSourceIfMatches(this);
            }

            _applyCommandsToPlayerController = applyCommands;
            if (_applyCommandsToPlayerController)
            {
                InitializeComponents();
                _playerController?.SetServerBotCommandSource(this);
            }
        }

        /// <summary>
        /// 규칙 소스가 명령 계산 외에 월드 아이템 줍기 같은 직접 게임 상태 변경을 수행할지 설정합니다.
        /// </summary>
        /// <param name="allowSideEffects">직접 게임 상태 변경 허용 여부입니다.</param>
        public void ConfigureWorldItemPickupSideEffects(bool allowSideEffects)
        {
            _allowWorldItemPickupSideEffects = allowSideEffects;
        }

        /// <summary>
        /// 규칙 소스가 시작 무기 지급과 탄약 설정 같은 게임 상태 변경을 직접 수행할지 설정합니다.
        /// </summary>
        /// <param name="allowSideEffects">직접 게임 상태 변경 허용 여부입니다.</param>
        public void ConfigureGameplayStateSideEffects(bool allowSideEffects)
        {
            _allowGameplayStateSideEffects = allowSideEffects;
        }

        /// <summary>
        /// 학습 랩 부트스트랩에서 상대, 장비, 시야 정책을 설정합니다.
        /// </summary>
        /// <param name="targetCombat">우선 추적할 상대 전투 컴포넌트입니다.</param>
        /// <param name="grantInfiniteAmmo">총기에 무한 탄약을 적용할지 여부입니다.</param>
        /// <param name="testGunItemId">랜덤 후보가 없을 때 장착할 폴백 무기 ItemID입니다.</param>
        /// <param name="useActualVisionOnly">실제 서버 권한 시야로 보이는 대상만 공격할지 여부입니다.</param>
        /// <param name="useRandomStartingWeapon">시작 무기를 랜덤으로 지급할지 여부입니다.</param>
        /// <param name="includeRangedStartingWeapons">랜덤 후보에 원거리 무기를 포함할지 여부입니다.</param>
        /// <param name="includeMeleeStartingWeapons">랜덤 후보에 근접 무기를 포함할지 여부입니다.</param>
        /// <param name="startingWeaponItemIds">명시적 랜덤 후보 ItemID 목록입니다.</param>
        public void ConfigureForGameplay(
            PlayerCombat targetCombat,
            bool grantInfiniteAmmo,
            string testGunItemId,
            bool useActualVisionOnly,
            bool useRandomStartingWeapon = false,
            bool includeRangedStartingWeapons = true,
            bool includeMeleeStartingWeapons = true,
            string[] startingWeaponItemIds = null)
        {
            _preferredTargetCombat = targetCombat;
            _grantInfiniteAmmo = grantInfiniteAmmo;
            _testGunItemId = string.IsNullOrWhiteSpace(testGunItemId)
                ? DEFAULT_TEST_GUN_ITEM_ID
                : testGunItemId.Trim();
            _useActualVisionOnly = useActualVisionOnly;
            _useRandomStartingWeapon = useRandomStartingWeapon;
            _includeRangedStartingWeapons = includeRangedStartingWeapons;
            _includeMeleeStartingWeapons = includeMeleeStartingWeapons;
            _startingWeaponItemIds = startingWeaponItemIds != null ? (string[])startingWeaponItemIds.Clone() : null;
            _ammoSettingApplied = false;
            _missingWeaponWarningLogged = false;
            _forceStartingWeaponRefresh = _useRandomStartingWeapon;
            ResetCommandStateForEpisode();
            ResetEpisodeObjectiveState();
        }

        /// <summary>
        /// 학습 단계에서 스폰 지급되는 시작 총기의 탄창/예비 탄약을 덮어씁니다.
        /// </summary>
        /// <param name="enabled">탄약 덮어쓰기 활성화 여부입니다.</param>
        /// <param name="currentAmmo">시작 탄창 탄약입니다.</param>
        /// <param name="reserveAmmo">시작 예비 탄약입니다.</param>
        public void ConfigureStartingGunAmmoOverride(bool enabled, int currentAmmo, int reserveAmmo)
        {
            _overrideStartingGunAmmo = enabled;
            _startingGunCurrentAmmoOverride = Mathf.Max(0, currentAmmo);
            _startingGunReserveAmmoOverride = Mathf.Max(0, reserveAmmo);
        }

        /// <summary>
        /// 탄약 고갈/무기 없음 상태에서는 보이는 상대보다 LootBox 회복 목적지를 우선합니다.
        /// </summary>
        /// <param name="enabled">LootBox 회복 우선순위 활성화 여부입니다.</param>
        public void ConfigureLootBoxRecoveryPriority(bool enabled)
        {
            _prioritizeLootBoxRecoveryOverVisibleTarget = enabled;
        }

        /// <summary>
        /// 학습용 규칙 상대의 압박 강도를 낮춥니다.
        /// </summary>
        /// <param name="enabled">난이도 보정 활성화 여부입니다.</param>
        /// <param name="aimErrorDegrees">조준에 적용할 최대 좌우 오차 각도입니다.</param>
        /// <param name="fireIntervalSeconds">새 발사 버스트를 시작하기 전 기다릴 시간입니다.</param>
        /// <param name="fireBurstSeconds">한 번 발사 버스트를 유지할 시간입니다.</param>
        /// <param name="preferredDistanceMultiplier">원거리 선호 거리 배율입니다.</param>
        /// <param name="strafeMultiplier">좌우 이동량 배율입니다.</param>
        public void ConfigureTrainingOpponentHandicap(
            bool enabled,
            float aimErrorDegrees,
            float fireIntervalSeconds,
            float fireBurstSeconds,
            float preferredDistanceMultiplier,
            float strafeMultiplier = 1f)
        {
            _useTrainingOpponentHandicap = enabled;
            _trainingOpponentAimErrorDegrees = Mathf.Clamp(aimErrorDegrees, 0f, 30f);
            _trainingOpponentFireBurstSeconds = Mathf.Max(0f, fireBurstSeconds);
            _trainingOpponentFireIntervalSeconds = Mathf.Max(
                _trainingOpponentFireBurstSeconds,
                fireIntervalSeconds);
            _trainingOpponentPreferredDistanceMultiplier = Mathf.Max(0.1f, preferredDistanceMultiplier);
            _trainingOpponentStrafeMultiplier = Mathf.Clamp01(strafeMultiplier);
            _nextTrainingHandicapFireBurstTime = 0f;
            _trainingHandicapFireBurstEndTime = 0f;
        }

        /// <summary>
        /// Stage01 진단 학습에서 규칙 상대의 이동/발사를 제한합니다.
        /// </summary>
        /// <param name="canMove">이동 명령 허용 여부입니다.</param>
        /// <param name="canFire">발사 명령 허용 여부입니다.</param>
        /// <param name="canUseSkills">근접 스킬 명령 허용 여부입니다.</param>
        public void ConfigureTrainingOpponentBehaviorLimits(bool canMove, bool canFire, bool canUseSkills = true)
        {
            _trainingOpponentCanMove = canMove;
            _trainingOpponentCanFire = canFire;
            _trainingOpponentCanUseSkills = canUseSkills;
            if (!canFire)
            {
                _nextTrainingHandicapFireBurstTime = 0f;
                _trainingHandicapFireBurstEndTime = 0f;
            }

            if (!canUseSkills)
            {
                _teacherSkillInputActive = false;
                _nextTeacherSkillAttemptTime = 0f;
            }
        }

        /// <summary>
        /// 다음 장비 확인 시 시작 무기를 다시 선택하도록 예약합니다.
        /// </summary>
        public void PrepareStartingWeaponForEpisode()
        {
            _forceStartingWeaponRefresh = ShouldRefreshStartingWeaponForEpisode();
            _ammoSettingApplied = false;
            ResetCommandStateForEpisode();
            ResetEpisodeObjectiveState();
        }

        private bool ShouldRefreshStartingWeaponForEpisode()
        {
            return _useRandomStartingWeapon && !HasSingleExplicitStartingWeapon();
        }

        private bool HasSingleExplicitStartingWeapon()
        {
            int validCount = 0;
            if (_startingWeaponItemIds == null)
            {
                return false;
            }

            for (int i = 0; i < _startingWeaponItemIds.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(_startingWeaponItemIds[i]))
                {
                    continue;
                }

                validCount++;
                if (validCount > 1)
                {
                    return false;
                }
            }

            return validCount == 1;
        }

        private void ResetCommandStateForEpisode()
        {
            _lastCommandFrame = BotCommandFrame.Empty;
            _visibleTargetCombat = null;
            _nextTargetSearchTime = 0f;
            _smoothedCombatAimDirection = Vector3.zero;
            _nextDashAllowedTime = 0f;
            _nextTrainingHandicapFireBurstTime = 0f;
            _trainingHandicapFireBurstEndTime = 0f;
            _teacherSkillInputActive = false;
            _teacherSkillReleaseTime = 0f;
            _teacherSkillActivationMode = SkillActivationMode.AimRelease;
            _nextTeacherSkillAttemptTime = 0f;
            ResetTargetKinematics();
            if (_applyCommandsToPlayerController)
            {
                _aimController?.ApplyServerBotCommand(_lastCommandFrame);
            }
        }

        #endregion

        #region Command Loop

        private void TickServerCommand()
        {
            InitializeComponents();

            if (_aimController == null || _ownCombat == null || !_ownCombat.IsServerInitialized)
            {
                return;
            }

            if (!_ownCombat.IsAlive)
            {
                _lastCommandFrame = BotCommandFrame.Empty;
                if (_applyCommandsToPlayerController)
                {
                    _aimController.ApplyServerBotCommand(_lastCommandFrame);
                }
                return;
            }

            WeaponData weaponData;
            if (_allowGameplayStateSideEffects)
            {
                ApplyAmmoSettingIfNeeded();
                EnsureWeaponEquipped(out weaponData);
            }
            else
            {
                weaponData = ResolveCurrentWeaponData();
            }

            PlayerCombat visibleTarget = RefreshVisibleTarget(weaponData);
            UpdateTargetKinematics(visibleTarget);
            if (visibleTarget != null && !ShouldPrioritizeSupplyNavigation(weaponData))
            {
                ClearWorldObjective();
            }
            else
            {
                _smoothedCombatAimDirection = Vector3.zero;
                RefreshWorldObjectiveIfNeeded(weaponData);
            }

            bool hasMovementTarget = TryResolveMovementTargetPosition(
                visibleTarget,
                weaponData,
                out Vector3 movementTargetPosition,
                out BotWorldObjectiveKind objectiveKind,
                out Component objectiveTarget);
            _lastCommandFrame = BuildCommand(
                visibleTarget,
                hasMovementTarget,
                movementTargetPosition,
                objectiveKind,
                objectiveTarget,
                weaponData);
            if (_applyCommandsToPlayerController)
            {
                _aimController.ApplyServerBotCommand(_lastCommandFrame);
            }
        }

        private BotCommandFrame BuildCommand(
            PlayerCombat visibleTarget,
            bool hasMovementTarget,
            Vector3 movementTargetPosition,
            BotWorldObjectiveKind objectiveKind,
            Component objectiveTarget,
            WeaponData weaponData)
        {
            GunData gunData = weaponData as GunData;
            if (!hasMovementTarget)
            {
                Vector3 idleAimDirection = transform.forward.sqrMagnitude > 0.0001f ? transform.forward : Vector3.forward;
                return new BotCommandFrame(Vector3.zero, idleAimDirection, aimHeld: false);
            }

            Vector3 toMoveTarget = movementTargetPosition - transform.position;
            toMoveTarget.y = 0f;
            float distanceToMovementTarget = toMoveTarget.magnitude;
            Vector3 directTargetDirection = toMoveTarget.sqrMagnitude > 0.0001f ? toMoveTarget.normalized : transform.forward;
            bool hasNavMeshDirection = TryGetNavMeshDirection(movementTargetPosition, out Vector3 navMeshDirection);
            Vector3 moveBasisDirection = hasNavMeshDirection
                ? navMeshDirection
                : visibleTarget != null
                    ? directTargetDirection
                    : Vector3.zero;
            bool prioritizeSupplyObjective = ShouldPrioritizeSupplyNavigation(weaponData) && IsSupplyObjective(objectiveKind);
            bool useExplorationAim = ShouldUseExplorationAimAssist(visibleTarget, hasMovementTarget, weaponData);
            Vector3 aimDirection = visibleTarget != null && !prioritizeSupplyObjective
                ? GetDirectionToTarget(visibleTarget)
                : ResolveExplorationAimDirection(moveBasisDirection, useExplorationAim);

            bool canFire = visibleTarget != null && !prioritizeSupplyObjective && IsInsideFireRange(visibleTarget, weaponData);
            bool shouldReload = ShouldRequestReload(gunData, visibleTarget);
            Vector3 aimWorldPoint = Vector3.zero;
            bool hasAimWorldPoint = false;
            float ballisticCharge = 1f;
            bool forceAimHeld = false;
            bool forceStopForWorldObjectiveFire = false;

            if (visibleTarget != null && !prioritizeSupplyObjective && gunData != null && gunData.UseBallisticTrajectory)
            {
                aimWorldPoint = GetBallisticTargetPoint(visibleTarget);
                hasAimWorldPoint = true;
                aimDirection = GetDirectionToWorldPoint(aimWorldPoint, aimDirection);
            }
            else if (visibleTarget != null
                     && !prioritizeSupplyObjective
                     && TryResolveLeadShotAim(visibleTarget, gunData, out Vector3 leadAimPoint, out Vector3 leadAimDirection))
            {
                aimWorldPoint = leadAimPoint;
                hasAimWorldPoint = true;
                aimDirection = leadAimDirection;
            }
            else if ((visibleTarget == null || prioritizeSupplyObjective)
                     && TryResolveWorldObjectiveFire(
                         objectiveKind,
                         objectiveTarget,
                         weaponData,
                         out Vector3 objectiveAimPoint))
            {
                aimWorldPoint = objectiveAimPoint;
                hasAimWorldPoint = true;
                aimDirection = GetDirectionToWorldPoint(objectiveAimPoint, aimDirection);
                forceStopForWorldObjectiveFire = true;
                canFire = true;
                forceAimHeld = true;
                LogLootBoxAttackDebug(
                    "RulesAttackInput",
                    objectiveTarget,
                    weaponData,
                    true,
                    Vector3.zero,
                    aimDirection,
                    objectiveAimPoint);
            }

            if (visibleTarget != null && !prioritizeSupplyObjective)
            {
                aimDirection = ResolveStableCombatAimDirection(visibleTarget, aimDirection);
            }

            PlayerCombat movementVisibleTarget = prioritizeSupplyObjective ? null : visibleTarget;
            Vector3 moveDirection = BuildMoveDirection(
                moveBasisDirection,
                distanceToMovementTarget,
                movementVisibleTarget,
                weaponData,
                aimDirection);
            bool isReloading = _weapon != null && _weapon.IsReloading.Value;
            if (isReloading)
            {
                canFire = false;
            }

            if (forceStopForWorldObjectiveFire && !isReloading)
            {
                moveDirection = Vector3.zero;
            }

            moveDirection = ResolveMapLimitAwareMoveDirection(moveDirection);

            if (!_trainingOpponentCanMove)
            {
                moveDirection = Vector3.zero;
            }

            bool dashPressed = ShouldPressTacticalDash(
                movementVisibleTarget,
                weaponData,
                moveDirection,
                moveBasisDirection,
                distanceToMovementTarget,
                forceStopForWorldObjectiveFire && !isReloading);
            canFire = _trainingOpponentCanFire
                && ResolveTrainingHandicappedFire(canFire, movementVisibleTarget);
            if (visibleTarget != null && !prioritizeSupplyObjective)
            {
                aimDirection = ApplyTrainingOpponentAimError(aimDirection);
            }

            ResolveTeacherMeleeSkillCommand(
                visibleTarget,
                weaponData,
                prioritizeSupplyObjective,
                out bool skillHeld,
                out bool skillPressed,
                out bool skillReleased);
            if (skillHeld || skillPressed || skillReleased)
            {
                canFire = false;
            }

            return new BotCommandFrame(
                moveDirection,
                aimDirection,
                aimWorldPoint,
                hasAimWorldPoint,
                dashPressed,
                aimHeld: visibleTarget != null || useExplorationAim || forceAimHeld,
                fireHeld: canFire,
                firePressed: canFire,
                reloadPressed: shouldReload,
                skillHeld: skillHeld,
                skillPressed: skillPressed,
                skillReleased: skillReleased,
                ballisticChargeNormalized: ballisticCharge,
                objectiveIntentValue: ResolveCommandObjectiveIntentValue(visibleTarget, prioritizeSupplyObjective, objectiveKind));
        }

        private static int ResolveCommandObjectiveIntentValue(
            PlayerCombat visibleTarget,
            bool prioritizeSupplyObjective,
            BotWorldObjectiveKind objectiveKind)
        {
            if (visibleTarget != null && !prioritizeSupplyObjective)
            {
                return BotCommandFrame.OBJECTIVE_INTENT_COMBAT_TARGET;
            }

            return objectiveKind switch
            {
                BotWorldObjectiveKind.ExplorationPoint => BotCommandFrame.OBJECTIVE_INTENT_EXPLORATION,
                BotWorldObjectiveKind.LootBox => BotCommandFrame.OBJECTIVE_INTENT_LOOT_BOX,
                BotWorldObjectiveKind.WeaponItem => BotCommandFrame.OBJECTIVE_INTENT_WEAPON_ITEM,
                BotWorldObjectiveKind.ArmorItem => BotCommandFrame.OBJECTIVE_INTENT_ARMOR_ITEM,
                BotWorldObjectiveKind.ConsumableItem => BotCommandFrame.OBJECTIVE_INTENT_CONSUMABLE_ITEM,
                BotWorldObjectiveKind.Mob => BotCommandFrame.OBJECTIVE_INTENT_MOB,
                BotWorldObjectiveKind.RoomTransition => BotCommandFrame.OBJECTIVE_INTENT_ROOM_TRANSITION,
                _ => BotCommandFrame.OBJECTIVE_INTENT_NONE
            };
        }

        private void ResolveTeacherMeleeSkillCommand(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            bool prioritizeSupplyObjective,
            out bool skillHeld,
            out bool skillPressed,
            out bool skillReleased)
        {
            skillHeld = false;
            skillPressed = false;
            skillReleased = false;

            float now = Time.time;
            if (_teacherSkillInputActive)
            {
                if (now >= _teacherSkillReleaseTime)
                {
                    skillReleased = true;
                    _teacherSkillInputActive = false;
                    _nextTeacherSkillAttemptTime = now + TEACHER_SKILL_RETRY_INTERVAL_SECONDS;
                    return;
                }

                skillHeld = true;
                return;
            }

            if (!_trainingOpponentCanUseSkills
                || prioritizeSupplyObjective
                || visibleTarget == null
                || weaponData is not MeleeWeaponData meleeWeaponData
                || !meleeWeaponData.HasSkill
                || meleeWeaponData.SkillData == null
                || _weapon == null
                || !_weapon.CanUseSkill()
                || now < _nextTeacherSkillAttemptTime)
            {
                return;
            }

            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, visibleTarget.transform.position);
            }

            float skillDistance = GetSkillEffectiveDistance(meleeWeaponData.SkillData);
            if (meleeWeaponData.SkillData is IProjectileReflectSkillData reflectSkillData)
            {
                float reflectedRange = reflectSkillData.ReflectedMaxRange > 0f
                    ? reflectSkillData.ReflectedMaxRange
                    : skillDistance + GetFireRange(weaponData);
                skillDistance = Mathf.Max(skillDistance, reflectedRange, 12f);
            }

            float usableDistance = Mathf.Max(GetFireRange(weaponData), skillDistance) + TEACHER_SKILL_RANGE_PADDING;
            if (surfaceDistance > usableDistance)
            {
                return;
            }

            skillPressed = true;
            _teacherSkillActivationMode = meleeWeaponData.SkillData.ActivationMode;
            switch (_teacherSkillActivationMode)
            {
                case SkillActivationMode.Instant:
                    _nextTeacherSkillAttemptTime = now + TEACHER_SKILL_RETRY_INTERVAL_SECONDS;
                    break;
                case SkillActivationMode.Hold:
                    skillHeld = true;
                    _teacherSkillInputActive = true;
                    _teacherSkillReleaseTime = now + TEACHER_HOLD_SKILL_HOLD_SECONDS;
                    break;
                default:
                    skillHeld = true;
                    _teacherSkillInputActive = true;
                    _teacherSkillReleaseTime = now + TEACHER_AIM_RELEASE_SKILL_HOLD_SECONDS;
                    break;
            }
        }

        private bool ResolveTrainingHandicappedFire(bool canFire, PlayerCombat visibleTarget)
        {
            if (!_useTrainingOpponentHandicap
                || visibleTarget == null
                || !canFire
                || _trainingOpponentFireIntervalSeconds <= 0f)
            {
                return canFire;
            }

            float now = Time.time;
            if (now <= _trainingHandicapFireBurstEndTime)
            {
                return true;
            }

            if (now < _nextTrainingHandicapFireBurstTime)
            {
                return false;
            }

            _trainingHandicapFireBurstEndTime = now + _trainingOpponentFireBurstSeconds;
            _nextTrainingHandicapFireBurstTime = now + _trainingOpponentFireIntervalSeconds;
            return true;
        }

        private Vector3 ApplyTrainingOpponentAimError(Vector3 aimDirection)
        {
            if (!_useTrainingOpponentHandicap || _trainingOpponentAimErrorDegrees <= 0f)
            {
                return aimDirection;
            }

            Vector3 flatAim = FlattenAndNormalize(aimDirection, transform.forward);
            if (flatAim.sqrMagnitude <= 0.0001f)
            {
                return aimDirection;
            }

            float oscillation = Mathf.Sin((Time.time + _strafeSeed) * 1.37f);
            Vector3 offsetDirection = Quaternion.AngleAxis(
                    oscillation * _trainingOpponentAimErrorDegrees,
                    Vector3.up)
                * flatAim;
            offsetDirection.y = 0f;
            return offsetDirection.sqrMagnitude > 0.0001f ? offsetDirection.normalized : flatAim;
        }

        private Vector3 BuildMoveDirection(
            Vector3 targetDirection,
            float distance,
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 combatAimDirection)
        {
            bool hasVisibleTarget = visibleTarget != null;
            if (hasVisibleTarget)
            {
                return BuildVisibleTargetMoveDirection(visibleTarget, weaponData, combatAimDirection, targetDirection, distance);
            }

            float preferredDistance = GetPreferredCombatDistance(weaponData);
            Vector3 strafeDirection = Vector3.Cross(Vector3.up, targetDirection);
            if (strafeDirection.sqrMagnitude > 0.0001f)
            {
                strafeDirection.Normalize();
            }

            float strafeSign = Mathf.Sin((Time.time + _strafeSeed) * 0.85f) >= 0f ? 1f : -1f;
            Vector3 moveDirection = hasVisibleTarget
                ? strafeDirection * strafeSign * _strafeWeight * GetTrainingOpponentStrafeMultiplier()
                : Vector3.zero;

            if (distance > preferredDistance + 1.25f)
            {
                moveDirection += targetDirection * (hasVisibleTarget ? 1f : _seekHiddenTargetWeight);
            }
            else if (hasVisibleTarget && distance < Mathf.Max(preferredDistance - 1.25f, MIN_FIRE_DISTANCE))
            {
                moveDirection -= targetDirection;
            }
            else if (!hasVisibleTarget)
            {
                moveDirection += targetDirection * _seekHiddenTargetWeight;
            }

            return moveDirection.sqrMagnitude > 1f ? moveDirection.normalized : moveDirection;
        }

        private Vector3 BuildVisibleTargetMoveDirection(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 combatAimDirection,
            Vector3 navigationDirection,
            float centerDistance)
        {
            Vector3 toTarget = visibleTarget.transform.position - transform.position;
            toTarget.y = 0f;
            Vector3 directTargetDirection = FlattenAndNormalize(toTarget, combatAimDirection);
            if (directTargetDirection.sqrMagnitude <= 0.0001f)
            {
                directTargetDirection = FlattenAndNormalize(transform.forward, Vector3.forward);
            }

            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = centerDistance;
            }

            float preferredDistance = GetPreferredCombatDistance(weaponData);
            Vector3 strafeDirection = Vector3.Cross(Vector3.up, directTargetDirection);
            if (strafeDirection.sqrMagnitude > 0.0001f)
            {
                strafeDirection.Normalize();
            }

            float strafeSign = GetStableCombatStrafeSign();
            Vector3 approachDirection = navigationDirection.sqrMagnitude > 0.0001f && surfaceDistance > preferredDistance + 2f
                ? navigationDirection.normalized
                : directTargetDirection;

            Vector3 moveDirection;
            if (weaponData is MeleeWeaponData)
            {
                float meleeDesiredDistance = Mathf.Clamp(GetFireRange(weaponData) * 0.65f, 0.8f, 2.4f);
                float forwardWeight = surfaceDistance > meleeDesiredDistance + 0.25f
                    ? 1f
                    : (surfaceDistance < 0.45f ? -0.35f : 0.28f);
                moveDirection = directTargetDirection * forwardWeight
                                + strafeDirection * strafeSign * MELEE_COMBAT_STRAFE_WEIGHT * GetTrainingOpponentStrafeMultiplier();
            }
            else
            {
                float nearDistance = Mathf.Max(preferredDistance * 0.85f, 2.5f);
                float farDistance = preferredDistance + 1.75f;
                if (surfaceDistance < nearDistance)
                {
                    // 원거리 teacher는 너무 가까운 상태에서 좌우 스트레이프를 섞지 않고 먼저 거리를 회복합니다.
                    // 그렇지 않으면 BC가 과근접 원형 이동을 그대로 학습합니다.
                    moveDirection = -directTargetDirection * RANGED_COMBAT_BACKSTEP_WEIGHT;
                }
                else if (surfaceDistance > farDistance)
                {
                    moveDirection = approachDirection * RANGED_COMBAT_APPROACH_WEIGHT
                                    + strafeDirection * strafeSign * (RANGED_COMBAT_STRAFE_WEIGHT * 0.45f * GetTrainingOpponentStrafeMultiplier());
                }
                else
                {
                    // 적정 거리에서는 이동보다 조준/발사 시연을 우선해 원형 회전 데모를 만들지 않습니다.
                    moveDirection = Vector3.zero;
                }
            }

            return moveDirection.sqrMagnitude > 1f ? moveDirection.normalized : moveDirection;
        }

        private Vector3 ResolveMapLimitAwareMoveDirection(Vector3 desiredMoveDirection)
        {
            if (!_useMapLimitAwareSteering || desiredMoveDirection.sqrMagnitude <= 0.0001f)
            {
                return desiredMoveDirection;
            }

            Vector3 flattenedDesired = desiredMoveDirection;
            flattenedDesired.y = 0f;
            float moveMagnitude = Mathf.Clamp01(flattenedDesired.magnitude);
            if (moveMagnitude <= 0.0001f)
            {
                return Vector3.zero;
            }

            Vector3 desiredDirection = flattenedDesired.normalized;
            if (!IsMapLimitDirectionBlocked(desiredDirection))
            {
                return desiredDirection * moveMagnitude;
            }

            Vector3 bestDirection = Vector3.zero;
            float bestAlignment = float.NegativeInfinity;
            float[] candidateAngles = { 35f, -35f, 70f, -70f, 110f, -110f, 145f, -145f, 180f };
            foreach (float candidateAngle in candidateAngles)
            {
                Vector3 candidateDirection = Quaternion.AngleAxis(candidateAngle, Vector3.up) * desiredDirection;
                candidateDirection.y = 0f;
                if (candidateDirection.sqrMagnitude <= 0.0001f || IsMapLimitDirectionBlocked(candidateDirection.normalized))
                {
                    continue;
                }

                float alignment = Vector3.Dot(candidateDirection.normalized, desiredDirection);
                if (alignment > bestAlignment)
                {
                    bestAlignment = alignment;
                    bestDirection = candidateDirection.normalized;
                }
            }

            return bestDirection.sqrMagnitude > 0.0001f
                ? bestDirection * moveMagnitude
                : Vector3.zero;
        }

        private bool IsMapLimitDirectionBlocked(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            direction.Normalize();
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit startHit, _navMeshSampleDistance, NavMesh.AllAreas))
            {
                Vector3 probePosition = startHit.position + direction * MAP_LIMIT_STEERING_PROBE_DISTANCE;
                if (!NavMesh.SamplePosition(
                        probePosition,
                        out NavMeshHit endHit,
                        MAP_LIMIT_STEERING_NAVMESH_SAMPLE_DISTANCE,
                        NavMesh.AllAreas)
                    || NavMesh.Raycast(startHit.position, endHit.position, out _, NavMesh.AllAreas))
                {
                    return true;
                }
            }

            Vector3 origin = transform.position + Vector3.up * MAP_LIMIT_STEERING_PROBE_HEIGHT;
            RaycastHit[] hits = Physics.SphereCastAll(
                origin,
                MAP_LIMIT_STEERING_PROBE_RADIUS,
                direction,
                MAP_LIMIT_STEERING_PROBE_DISTANCE,
                ResolveMapLimitObstacleMask(),
                QueryTriggerInteraction.Ignore);
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider == null || hit.collider.transform.IsChildOf(transform))
                {
                    continue;
                }

                return true;
            }

            return false;
        }

        private static int ResolveMapLimitObstacleMask()
        {
            return LayerMask.GetMask("Wall", "MapObject", "LootBox");
        }

        private float GetTrainingOpponentStrafeMultiplier()
        {
            return _useTrainingOpponentHandicap ? _trainingOpponentStrafeMultiplier : 1f;
        }

        private bool ShouldPressTacticalDash(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 moveDirection,
            Vector3 movementTargetDirection,
            float movementTargetDistance,
            bool isForcedStationaryForObjectiveFire)
        {
            if (!_useTacticalDash
                || _playerController == null
                || !_playerController.IsDashReady
                || Time.time < _nextDashAllowedTime
                || isForcedStationaryForObjectiveFire)
            {
                return false;
            }

            Vector3 rawDashDirection = moveDirection;
            rawDashDirection.y = 0f;
            float moveMagnitude = rawDashDirection.magnitude;
            if (moveMagnitude < _dashMinMoveMagnitude || rawDashDirection.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            Vector3 dashDirection = rawDashDirection.normalized;
            bool shouldDash = visibleTarget != null
                ? IsUsefulCombatDash(visibleTarget, weaponData, dashDirection)
                : IsUsefulWorldObjectiveDash(dashDirection, movementTargetDirection, movementTargetDistance);
            if (!shouldDash)
            {
                return false;
            }

            _nextDashAllowedTime = Time.time + Mathf.Max(_teacherDashCooldownSeconds, 0.1f);
            return true;
        }

        private bool IsUsefulCombatDash(PlayerCombat visibleTarget, WeaponData weaponData, Vector3 dashDirection)
        {
            if (visibleTarget == null || weaponData == null)
            {
                return false;
            }

            Vector3 targetDirection = GetDirectionToTarget(visibleTarget);
            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, visibleTarget.transform.position);
            }

            if (weaponData is MeleeWeaponData)
            {
                float meleeDesiredDistance = Mathf.Clamp(GetFireRange(weaponData) * 0.65f, 0.8f, 2.4f);
                float approachDistance = Mathf.Max(_dashMeleeApproachDistance, meleeDesiredDistance + 0.75f);
                return surfaceDistance > approachDistance
                       && Vector3.Dot(dashDirection, targetDirection) >= _dashTargetAlignment;
            }

            float preferredDistance = GetPreferredCombatDistance(weaponData);
            float retreatDistance = Mathf.Max(2.5f, Mathf.Min(_dashRangedRetreatDistance, preferredDistance * 0.85f));
            if (surfaceDistance < retreatDistance
                && Vector3.Dot(dashDirection, -targetDirection) >= _dashTargetAlignment)
            {
                return true;
            }

            float nearBandDistance = Mathf.Max(preferredDistance * 0.75f, 2.5f);
            float farBandDistance = preferredDistance + 1.75f;
            float lateralAlignment = Mathf.Abs(Vector3.Dot(dashDirection, targetDirection));
            return surfaceDistance >= nearBandDistance
                   && surfaceDistance <= farBandDistance
                   && lateralAlignment <= 1f - _dashTargetAlignment;
        }

        private bool IsUsefulWorldObjectiveDash(
            Vector3 dashDirection,
            Vector3 movementTargetDirection,
            float movementTargetDistance)
        {
            if (movementTargetDistance < _dashWorldObjectiveDistance)
            {
                return false;
            }

            Vector3 objectiveDirection = FlattenAndNormalize(movementTargetDirection, Vector3.zero);
            return objectiveDirection.sqrMagnitude > 0.0001f
                   && Vector3.Dot(dashDirection, objectiveDirection) >= _dashWorldAlignment;
        }

        private Vector3 ResolveStableCombatAimDirection(PlayerCombat visibleTarget, Vector3 desiredAimDirection)
        {
            if (visibleTarget == null)
            {
                _smoothedCombatAimDirection = Vector3.zero;
                return FlattenAndNormalize(desiredAimDirection, transform.forward);
            }

            Vector3 directAimDirection = FlattenAndNormalize(desiredAimDirection, GetDirectionToTarget(visibleTarget));
            if (directAimDirection.sqrMagnitude <= 0.0001f)
            {
                directAimDirection = FlattenAndNormalize(transform.forward, Vector3.forward);
            }

            if (_smoothedCombatAimDirection.sqrMagnitude <= 0.0001f || _combatAimSmoothingSpeed <= 0f)
            {
                _smoothedCombatAimDirection = directAimDirection;
                return directAimDirection;
            }

            float delta = Time.fixedDeltaTime > 0f ? Time.fixedDeltaTime : Time.deltaTime;
            float blend = 1f - Mathf.Exp(-_combatAimSmoothingSpeed * Mathf.Max(delta, 0.0001f));
            _smoothedCombatAimDirection = Vector3.Slerp(_smoothedCombatAimDirection, directAimDirection, blend);
            _smoothedCombatAimDirection.y = 0f;
            return _smoothedCombatAimDirection.sqrMagnitude > 0.0001f
                ? _smoothedCombatAimDirection.normalized
                : directAimDirection;
        }

        private bool TryResolveLeadShotAim(
            PlayerCombat visibleTarget,
            GunData gunData,
            out Vector3 leadPoint,
            out Vector3 leadDirection)
        {
            leadPoint = Vector3.zero;
            leadDirection = Vector3.zero;
            if (!_useLeadShotAim
                || visibleTarget == null
                || gunData == null
                || gunData.UseBallisticTrajectory
                || IsShotgunLike(gunData))
            {
                return false;
            }

            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, visibleTarget.transform.position);
            }

            float directAimDistance = Mathf.Max(_leadShotMinSurfaceDistance, GetPreferredCombatDistance(gunData) * 0.35f);
            if (surfaceDistance <= directAimDistance)
            {
                return false;
            }

            Vector3 targetVelocity = _trackedTargetVelocity;
            targetVelocity.y = 0f;
            if (targetVelocity.sqrMagnitude <= MIN_LEAD_TARGET_SPEED * MIN_LEAD_TARGET_SPEED)
            {
                return false;
            }

            Vector3 origin = transform.position + Vector3.up * TARGET_AIM_HEIGHT;
            Vector3 targetPoint = GetTargetObservationPoint(visibleTarget);
            Vector3 toTarget = targetPoint - origin;
            toTarget.y = 0f;
            float distance = toTarget.magnitude;
            if (distance <= 0.1f)
            {
                return false;
            }

            float projectileSpeed = Mathf.Max(gunData.ProjectileSpeed, 0.01f);
            float leadTime = Mathf.Clamp(distance / projectileSpeed, 0f, Mathf.Max(0.1f, _leadShotMaxPredictionTime));
            leadPoint = targetPoint + targetVelocity * leadTime;
            leadDirection = GetDirectionToWorldPoint(leadPoint, GetDirectionToTarget(visibleTarget));
            return leadDirection.sqrMagnitude > 0.0001f;
        }

        private static bool IsShotgunLike(GunData gunData)
        {
            return gunData != null && (gunData.ProjectilesPerShot > 1 || gunData.SpreadAngle >= SHOTGUN_LIKE_SPREAD_ANGLE);
        }

        private bool ShouldRequestReload(GunData gunData, PlayerCombat visibleTarget)
        {
            if (gunData == null || _weapon == null || !_weapon.CanReload())
            {
                return false;
            }

            int magazineSize = Mathf.Max(gunData.MagazineSize, 1);
            int currentAmmo = Mathf.Clamp(_weapon.CurrentAmmo.Value, 0, magazineSize);
            if (currentAmmo <= 0)
            {
                return true;
            }

            int missingAmmo = magazineSize - currentAmmo;
            if (missingAmmo < ResolveMinimumMissingAmmoForReload(magazineSize))
            {
                return false;
            }

            float magazine01 = (float)currentAmmo / magazineSize;
            float reloadThreshold = visibleTarget != null
                ? _combatReloadMagazineThreshold01
                : _safeReloadMagazineThreshold01;
            return magazine01 <= Mathf.Clamp01(reloadThreshold);
        }

        private int ResolveMinimumMissingAmmoForReload(int magazineSize)
        {
            int safeMagazineSize = Mathf.Max(magazineSize, 1);
            int ratioMissingAmmo = Mathf.CeilToInt(safeMagazineSize * Mathf.Clamp01(_reloadMinMissingAmmoRatio));
            int requestedMissingAmmo = Mathf.Max(_reloadMinMissingAmmo, Mathf.Max(ratioMissingAmmo, 1));
            return Mathf.Min(requestedMissingAmmo, Mathf.Max(safeMagazineSize - 1, 1));
        }

        private float GetStableCombatStrafeSign()
        {
            return Mathf.Repeat(_strafeSeed, 2f) < 1f ? 1f : -1f;
        }

        private static Vector3 FlattenAndNormalize(Vector3 value, Vector3 fallback)
        {
            value.y = 0f;
            if (value.sqrMagnitude > 0.0001f)
            {
                return value.normalized;
            }

            fallback.y = 0f;
            return fallback.sqrMagnitude > 0.0001f ? fallback.normalized : Vector3.zero;
        }

        private bool TryGetNavMeshDirection(Vector3 targetPosition, out Vector3 direction)
        {
            direction = Vector3.zero;
            if (!_useNavMeshSteering)
            {
                return false;
            }

            if (!NavMesh.SamplePosition(transform.position, out NavMeshHit startHit, _navMeshSampleDistance, NavMesh.AllAreas))
            {
                return false;
            }

            float targetSampleDistance = Mathf.Max(_navMeshSampleDistance, 0.1f);
            if (!NavMesh.SamplePosition(targetPosition, out NavMeshHit targetHit, targetSampleDistance, NavMesh.AllAreas))
            {
                return false;
            }

            if (!TryCalculateReachableNavMeshPath(
                    startHit.position,
                    targetPosition,
                    targetHit,
                    out Vector3 resolvedTargetPosition))
            {
                return false;
            }

            if (BotGameplayTrainingRuntimeOptions.UseSafeNavMeshStraightLineFallback)
            {
                direction = resolvedTargetPosition - transform.position;
                direction.y = 0f;
                if (direction.sqrMagnitude <= 0.0001f)
                {
                    direction = targetPosition - transform.position;
                    direction.y = 0f;
                }

                if (direction.sqrMagnitude <= 0.0001f)
                {
                    return false;
                }

                direction.Normalize();
                return true;
            }

            Vector3 nextCorner = resolvedTargetPosition;
            Vector3[] corners = _navMeshPath.corners;
            for (int i = 1; i < corners.Length; i++)
            {
                Vector3 toCorner = corners[i] - transform.position;
                toCorner.y = 0f;
                if (toCorner.sqrMagnitude > 0.25f)
                {
                    nextCorner = corners[i];
                    break;
                }
            }

            direction = nextCorner - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude <= 0.0001f)
            {
                direction = resolvedTargetPosition - transform.position;
                direction.y = 0f;
            }

            if (direction.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            direction.Normalize();
            return true;
        }

        private bool TryCalculateReachableNavMeshPath(
            Vector3 startPosition,
            Vector3 targetPosition,
            NavMeshHit initialTargetHit,
            out Vector3 resolvedTargetPosition)
        {
            resolvedTargetPosition = initialTargetHit.position;
            _navMeshPath ??= new NavMeshPath();

            bool hasInitialPath = NavMesh.CalculatePath(
                startPosition,
                initialTargetHit.position,
                NavMesh.AllAreas,
                _navMeshPath);
            if (hasInitialPath && _navMeshPath.status == NavMeshPathStatus.PathComplete)
            {
                return true;
            }

            float bestScore = float.MaxValue;
            Vector3 bestTargetPosition = Vector3.zero;
            float searchRadius = Mathf.Max(NAVMESH_REACHABLE_TARGET_SEARCH_RADIUS, _navMeshSampleDistance);
            float sampleDistance = Mathf.Max(
                _navMeshSampleDistance,
                MAP_LIMIT_STEERING_NAVMESH_SAMPLE_DISTANCE * 2f);
            int ringCount = Mathf.Max(NAVMESH_REACHABLE_TARGET_RING_COUNT, 1);
            int directionCount = Mathf.Max(NAVMESH_REACHABLE_TARGET_DIRECTION_COUNT, 4);
            NavMeshPath candidatePath = new();

            for (int ring = 1; ring <= ringCount; ring++)
            {
                float radius = searchRadius * ring / ringCount;
                for (int i = 0; i < directionCount; i++)
                {
                    float angle = 360f * i / directionCount;
                    Vector3 candidateDirection = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                    Vector3 candidateProbePosition = targetPosition + candidateDirection * radius;
                    if (!NavMesh.SamplePosition(candidateProbePosition, out NavMeshHit candidateHit, sampleDistance, NavMesh.AllAreas)
                        || (candidateHit.position - initialTargetHit.position).sqrMagnitude <= 0.01f)
                    {
                        continue;
                    }

                    if (!NavMesh.CalculatePath(startPosition, candidateHit.position, NavMesh.AllAreas, candidatePath)
                        || candidatePath.status != NavMeshPathStatus.PathComplete)
                    {
                        continue;
                    }

                    float score = Vector3.Distance(candidateHit.position, targetPosition);
                    if (score >= bestScore)
                    {
                        continue;
                    }

                    bestScore = score;
                    bestTargetPosition = candidateHit.position;
                }
            }

            if (bestScore < float.MaxValue
                && NavMesh.CalculatePath(startPosition, bestTargetPosition, NavMesh.AllAreas, _navMeshPath)
                && _navMeshPath.status == NavMeshPathStatus.PathComplete)
            {
                resolvedTargetPosition = bestTargetPosition;
                return true;
            }

            return false;
        }

        private bool ShouldUseExplorationAimAssist(PlayerCombat visibleTarget, bool hasMovementTarget, WeaponData weaponData)
        {
            return _useExplorationAimAssist
                   && visibleTarget == null
                   && hasMovementTarget
                   && IsRangedWeaponWithAimAdvantage(weaponData);
        }

        private Vector3 ResolveExplorationAimDirection(Vector3 baseDirection, bool useExplorationAim)
        {
            baseDirection.y = 0f;
            if (baseDirection.sqrMagnitude <= 0.0001f)
            {
                baseDirection = transform.forward;
                baseDirection.y = 0f;
            }

            if (baseDirection.sqrMagnitude <= 0.0001f)
            {
                baseDirection = Vector3.forward;
            }

            baseDirection.Normalize();
            if (!useExplorationAim || _explorationAimSweepAngle <= 0f)
            {
                return baseDirection;
            }

            float scanPhase = (Time.time + _strafeSeed) * Mathf.Max(_explorationAimSweepSpeed, 0.05f);
            float scanAngle = Mathf.Sin(scanPhase) * _explorationAimSweepAngle;
            return Quaternion.Euler(0f, scanAngle, 0f) * baseDirection;
        }

        private static bool IsRangedWeaponWithAimAdvantage(WeaponData weaponData)
        {
            return weaponData is GunData gunData
                   && gunData.AimFOVRange > gunData.CircularFOVRange + MIN_AIM_RANGE_ADVANTAGE
                   && gunData.AimFOVAngle < 359f;
        }

        private void RefreshWorldObjectiveIfNeeded(WeaponData weaponData, bool forceRefresh = false)
        {
            if (!_useWorldExplorationObjectives || _ownCombat == null || _weapon == null)
            {
                ClearWorldObjective();
                return;
            }

            if (_allowWorldItemPickupSideEffects)
            {
                BotWorldObjectiveUtility.TryPickupUsefulWorldItemsNearby(
                    _ownCombat.NetworkObject,
                    _inventory,
                    _ownCombat,
                    _weapon,
                    _consumablePickupRadius);
            }

            if (!forceRefresh && Time.time < _nextWorldObjectiveRefreshTime && IsCurrentWorldObjectiveValid())
            {
                return;
            }

            _nextWorldObjectiveRefreshTime = Time.time + Mathf.Max(_worldObjectiveRefreshSeconds, 0.5f);
            OxygenDepletionManager oxygenDepletionManager = ResolveOxygenDepletionManager();
            if (IsCurrentPositionRestricted(oxygenDepletionManager)
                && BotWorldObjectiveUtility.TrySelectExplorationPoint(
                    transform,
                    _explorationMinDistance,
                    _explorationSearchRadius,
                    _previousExplorationDestination,
                    _hasPreviousExplorationDestination,
                    _previousExplorationAvoidRadius,
                    out Vector3 safePoint,
                    oxygenDepletionManager))
            {
                SetWorldObjective(BotWorldObjectiveKind.ExplorationPoint, null, safePoint);
                _previousExplorationDestination = safePoint;
                _hasPreviousExplorationDestination = true;
                return;
            }

            bool needsWeapon = BotWorldObjectiveUtility.NeedsWeapon(_inventory);
            bool needsArmor = BotWorldObjectiveUtility.NeedsArmor(_inventory);
            bool needsSupplies = BotWorldObjectiveUtility.NeedsHealth(_ownCombat, _healthLootThreshold01)
                                 || BotWorldObjectiveUtility.NeedsAmmo(_weapon, _ammoLootThreshold01);

            if (BotWorldObjectiveUtility.TryFindVisibleUsefulWeaponItem(
                    transform,
                    _inventory,
                    _weapon,
                    _visionSource,
                    _lootBoxSearchRadius,
                    out NetworkedItem weaponItem,
                    oxygenDepletionManager))
            {
                SetWorldObjective(BotWorldObjectiveKind.WeaponItem, weaponItem, weaponItem.transform.position);
                return;
            }

            if (needsWeapon
                && TrySetLootBoxObjective(
                    preferConsumableBox: false,
                    preferEquipmentBox: true,
                    searchRadius: Mathf.Max(_lootBoxSearchRadius, _explorationSearchRadius),
                    oxygenDepletionManager: oxygenDepletionManager,
                    excludeConsumableNamedBox: true))
            {
                return;
            }

            if (needsWeapon && TrySetAnyLootBoxObjective(oxygenDepletionManager))
            {
                return;
            }

            if (needsWeapon)
            {
                ClearWorldObjective();
                return;
            }

            if (!needsWeapon
                && BotWorldObjectiveUtility.TryFindVisibleUsefulArmorItem(
                    transform,
                    _inventory,
                    _visionSource,
                    _lootBoxSearchRadius,
                    out NetworkedItem armorItem,
                    oxygenDepletionManager))
            {
                SetWorldObjective(BotWorldObjectiveKind.ArmorItem, armorItem, armorItem.transform.position);
                return;
            }

            if (!needsWeapon
                && needsSupplies
                && BotWorldObjectiveUtility.TryFindUsefulConsumable(
                    transform,
                    _ownCombat,
                    _weapon,
                    _consumableSearchRadius,
                    out NetworkedItem consumableItem,
                    oxygenDepletionManager))
            {
                SetWorldObjective(BotWorldObjectiveKind.ConsumableItem, consumableItem, consumableItem.transform.position);
                return;
            }

            if (!needsWeapon
                && (needsSupplies || needsArmor)
                && TrySetLootBoxObjective(
                    preferConsumableBox: needsSupplies && !needsArmor,
                    preferEquipmentBox: needsArmor,
                    searchRadius: _lootBoxSearchRadius,
                    oxygenDepletionManager: oxygenDepletionManager,
                    excludeConsumableNamedBox: !needsSupplies))
            {
                return;
            }

            if (BotWorldObjectiveUtility.TrySelectExplorationPoint(
                    transform,
                    _explorationMinDistance,
                    _explorationSearchRadius,
                    _previousExplorationDestination,
                    _hasPreviousExplorationDestination,
                    _previousExplorationAvoidRadius,
                    out Vector3 explorationPoint,
                    oxygenDepletionManager))
            {
                SetWorldObjective(BotWorldObjectiveKind.ExplorationPoint, null, explorationPoint);
                _previousExplorationDestination = explorationPoint;
                _hasPreviousExplorationDestination = true;
                return;
            }

            ClearWorldObjective();
        }

        private bool IsCurrentWorldObjectiveValid()
        {
            if (!_hasWorldObjective)
            {
                return false;
            }

            if (_worldObjectiveKind == BotWorldObjectiveKind.LootBox)
            {
                return _worldObjectiveTarget is LootBox lootBox
                       && lootBox.IsAlive
                       && NeedsLootBoxObjective(lootBox);
            }

            OxygenDepletionManager oxygenDepletionManager = ResolveOxygenDepletionManager();
            if (oxygenDepletionManager != null
                && oxygenDepletionManager.HasRuntimeZoneData()
                && (oxygenDepletionManager.IsWorldPositionDepleted(_worldObjectivePosition)
                    || oxygenDepletionManager.IsWorldPositionWarning(_worldObjectivePosition)))
            {
                return false;
            }

            if (Vector3.Distance(transform.position, _worldObjectivePosition) <= _worldObjectiveReachedDistance)
            {
                return false;
            }

            if (_worldObjectiveKind == BotWorldObjectiveKind.ConsumableItem
                || _worldObjectiveKind == BotWorldObjectiveKind.WeaponItem
                || _worldObjectiveKind == BotWorldObjectiveKind.ArmorItem)
            {
                if (_worldObjectiveKind == BotWorldObjectiveKind.ConsumableItem && !NeedsSuppliesObjective())
                {
                    return false;
                }

                return _worldObjectiveTarget is NetworkedItem item
                       && item != null
                       && item.IsDropped.Value
                       && item.OwnerConnection.Value == null
                       && item.OwnerObjectId.Value == 0;
            }

            return true;
        }

        private bool NeedsLootBoxObjective(LootBox lootBox = null)
        {
            if (BotWorldObjectiveUtility.IsConsumableNamedLootBox(lootBox))
            {
                return NeedsSuppliesObjective();
            }

            return BotWorldObjectiveUtility.NeedsWeapon(_inventory)
                   || BotWorldObjectiveUtility.NeedsArmor(_inventory)
                   || NeedsSuppliesObjective();
        }

        private bool NeedsSuppliesObjective()
        {
            return BotWorldObjectiveUtility.NeedsHealth(_ownCombat, _healthLootThreshold01)
                   || NeedsAmmoSupplyObjective();
        }

        private bool NeedsAmmoSupplyObjective()
        {
            if (_weapon == null || _weapon.CurrentWeaponData is not GunData gunData)
            {
                return false;
            }

            if (IsAmmoDepletedRangedWeapon(gunData))
            {
                return true;
            }

            if (_prioritizeLootBoxRecoveryOverVisibleTarget)
            {
                // Stage02F Teacher는 "완전 고갈 → LootBox 1회 보급 → 재장전/재교전" 데모만 생성해야 합니다.
                // 보급 뒤에도 계속 LootBox를 찾으면 PPO가 전투 복귀 대신 파밍 루프를 모방합니다.
                return false;
            }

            return BotWorldObjectiveUtility.NeedsAmmo(_weapon, _ammoLootThreshold01);
        }

        private bool ShouldPrioritizeSupplyNavigation(WeaponData weaponData)
        {
            if (!_useWorldExplorationObjectives || _ownCombat == null || _weapon == null)
            {
                return false;
            }

            if (_prioritizeLootBoxRecoveryOverVisibleTarget && BotWorldObjectiveUtility.NeedsWeapon(_inventory))
            {
                return true;
            }

            if (!HasRealWeaponEquipped())
            {
                return false;
            }

            bool criticalHealth = _ownCombat.MaxHP > 0f
                                  && _ownCombat.HP.Value / _ownCombat.MaxHP <= Mathf.Min(_healthLootThreshold01, 0.45f);
            bool criticalAmmo = weaponData is GunData gunData && !_weapon.IsInfiniteAmmoEnabled
                && (_prioritizeLootBoxRecoveryOverVisibleTarget
                    ? IsAmmoDepletedRangedWeapon(gunData)
                    : BotWorldObjectiveUtility.NeedsAmmo(_weapon, _ammoLootThreshold01));

            return criticalHealth || criticalAmmo;
        }

        private bool HasRealWeaponEquipped()
        {
            return _weapon != null && _weapon.CurrentWeaponData != null && _weapon.CurrentWeaponData.ItemID != HAND_WEAPON_ID;
        }

        private bool IsAmmoDepletedRangedWeapon(GunData gunData)
        {
            return gunData != null
                   && _weapon != null
                   && !_weapon.IsInfiniteAmmoEnabled
                   && _weapon.CurrentAmmo.Value <= 0
                   && _weapon.TotalAmmo.Value <= 0;
        }

        private static bool IsSupplyObjective(BotWorldObjectiveKind objectiveKind)
        {
            return objectiveKind == BotWorldObjectiveKind.ConsumableItem
                   || objectiveKind == BotWorldObjectiveKind.LootBox;
        }

        private bool TrySetLootBoxObjective(
            bool preferConsumableBox,
            bool preferEquipmentBox,
            float searchRadius,
            OxygenDepletionManager oxygenDepletionManager,
            bool excludeConsumableNamedBox = false)
        {
            if (!BotWorldObjectiveUtility.TryFindLootBox(
                    transform,
                    preferConsumableBox,
                    preferEquipmentBox,
                    searchRadius,
                    out LootBox lootBox,
                    oxygenDepletionManager,
                    excludeConsumableNamedBox))
            {
                return false;
            }

            SetWorldObjective(BotWorldObjectiveKind.LootBox, lootBox, lootBox.transform.position);
            return true;
        }

        private bool TrySetAnyLootBoxObjective(OxygenDepletionManager oxygenDepletionManager)
        {
            if (!BotWorldObjectiveUtility.TryFindAnyReachableLootBox(
                    transform,
                    preferConsumableBox: false,
                    preferEquipmentBox: true,
                    out LootBox lootBox,
                    oxygenDepletionManager,
                    excludeConsumableNamedBox: true))
            {
                return false;
            }

            SetWorldObjective(BotWorldObjectiveKind.LootBox, lootBox, lootBox.transform.position);
            return true;
        }

        private void SetWorldObjective(BotWorldObjectiveKind kind, Component target, Vector3 position)
        {
            _worldObjectiveKind = kind;
            _worldObjectiveTarget = target;
            _worldObjectivePosition = position;
            _hasWorldObjective = kind != BotWorldObjectiveKind.None;
        }

        private void ClearWorldObjective()
        {
            _worldObjectiveKind = BotWorldObjectiveKind.None;
            _worldObjectiveTarget = null;
            _worldObjectivePosition = Vector3.zero;
            _hasWorldObjective = false;
        }

        private void ResetEpisodeObjectiveState()
        {
            ClearWorldObjective();
            _nextWorldObjectiveRefreshTime = 0f;
            _previousExplorationDestination = Vector3.zero;
            _hasPreviousExplorationDestination = false;
        }

        private bool TryResolveWorldObjectiveFire(
            BotWorldObjectiveKind objectiveKind,
            Component objectiveTarget,
            WeaponData weaponData,
            out Vector3 aimPoint)
        {
            aimPoint = Vector3.zero;
            if (objectiveKind != BotWorldObjectiveKind.LootBox
                || objectiveTarget is not LootBox lootBox
                || !lootBox.IsAlive
                || weaponData == null)
            {
                LogLootBoxAttackDebug(
                    "RangeRejectInvalid",
                    objectiveTarget,
                    weaponData,
                    false,
                    Vector3.zero,
                    Vector3.zero,
                    aimPoint);
                return false;
            }

            aimPoint = BotWorldObjectiveUtility.GetAimPoint(objectiveTarget);
            if (weaponData is MeleeWeaponData meleeData)
            {
                bool canReachByWeaponShape = BotWorldObjectiveUtility.CanMeleeWeaponReachTarget(
                        transform,
                        meleeData,
                        objectiveTarget,
                        aimPoint,
                        TARGET_AIM_HEIGHT,
                        anglePadding: 90f);
                float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, objectiveTarget);
                if (!canReachByWeaponShape && surfaceDistance > meleeData.Range + 0.5f)
                {
                    LogLootBoxAttackDebug(
                        $"RangeRejectMelee: CanReach={canReachByWeaponShape}, Surface={surfaceDistance:F2}, Range={meleeData.Range:F2}",
                        objectiveTarget,
                        weaponData,
                        false,
                        Vector3.zero,
                        Vector3.zero,
                        aimPoint);
                    return false;
                }

                LogLootBoxAttackDebug(
                    $"RangeAcceptMelee: CanReach={canReachByWeaponShape}, Surface={surfaceDistance:F2}, Range={meleeData.Range:F2}",
                    objectiveTarget,
                    weaponData,
                    true,
                    Vector3.zero,
                    GetDirectionToWorldPoint(aimPoint, transform.forward),
                    aimPoint);
                return true;
            }
            else
            {
                float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, objectiveTarget);
                if (surfaceDistance > GetLootBoxAttackReach(weaponData))
                {
                    LogLootBoxAttackDebug(
                        $"RangeRejectRanged: Surface={surfaceDistance:F2}, Reach={GetLootBoxAttackReach(weaponData):F2}",
                        objectiveTarget,
                        weaponData,
                        false,
                        Vector3.zero,
                        Vector3.zero,
                        aimPoint);
                    return false;
                }
            }

            Vector3 origin = transform.position + Vector3.up * TARGET_AIM_HEIGHT;
            bool hasLineOfSight = BotWorldObjectiveUtility.HasCombatLineOfSightToTarget(origin, objectiveTarget, aimPoint);
            LogLootBoxAttackDebug(
                $"RangeRangedLineOfSight: HasLineOfSight={hasLineOfSight}",
                objectiveTarget,
                weaponData,
                hasLineOfSight,
                Vector3.zero,
                GetDirectionToWorldPoint(aimPoint, transform.forward),
                aimPoint);
            return hasLineOfSight;
        }

        private void LogLootBoxAttackDebug(
            string phase,
            Component objectiveTarget,
            WeaponData weaponData,
            bool result,
            Vector3 moveDirection,
            Vector3 aimDirection,
            Vector3 aimPoint)
        {
            if (!_enableLootBoxAttackDebug || Time.time < _nextLootBoxAttackDebugTime)
            {
                return;
            }

            _nextLootBoxAttackDebugTime = Time.time + _lootBoxAttackDebugInterval;
            string targetName = objectiveTarget != null ? objectiveTarget.name : "null";
            float surfaceDistance = objectiveTarget != null
                ? BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, objectiveTarget)
                : -1f;
            Debug.Log(
                $"[BotLootBoxAttackDebug][Rules] Phase={phase}, Result={result}, Bot={name}, Target={targetName}, " +
                $"Weapon={weaponData?.ItemID ?? "null"}, WeaponType={weaponData?.GetType().Name ?? "null"}, " +
                $"WeaponRange={(weaponData != null ? weaponData.Range : 0f):F2}, SurfaceDistance={surfaceDistance:F2}, " +
                $"Move={FormatVector(moveDirection)}, Aim={FormatVector(aimDirection)}, AimPoint={FormatVector(aimPoint)}, " +
                $"HasWorldObjective={_hasWorldObjective}, ObjectiveKind={_worldObjectiveKind}");
        }

        #endregion

        #region Targeting / Vision

        private PlayerCombat RefreshVisibleTarget(WeaponData weaponData)
        {
            if (Time.time < _nextTargetSearchTime && _visibleTargetCombat != null && IsValidVisibleTarget(_visibleTargetCombat))
            {
                return _visibleTargetCombat;
            }

            _nextTargetSearchTime = Time.time + TARGET_SEARCH_INTERVAL;
            _visibleTargetCombat = ResolveVisibleTarget(weaponData);
            return _visibleTargetCombat;
        }

        private PlayerCombat ResolveVisibleTarget(WeaponData weaponData)
        {
            if (IsValidVisibleTarget(_preferredTargetCombat))
            {
                return _preferredTargetCombat;
            }

            PlayerCombat[] candidates = FindObjectsByType<PlayerCombat>(FindObjectsSortMode.None);
            PlayerCombat closestTarget = null;
            float closestDistanceSqr = float.MaxValue;

            for (int i = 0; i < candidates.Length; i++)
            {
                PlayerCombat candidate = candidates[i];
                if (!IsValidVisibleTarget(candidate))
                {
                    continue;
                }

                float distanceSqr = (candidate.transform.position - transform.position).sqrMagnitude;
                if (distanceSqr >= closestDistanceSqr)
                {
                    continue;
                }

                closestTarget = candidate;
                closestDistanceSqr = distanceSqr;
            }

            return closestTarget;
        }

        private bool TryResolveMovementTargetPosition(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            out Vector3 targetPosition,
            out BotWorldObjectiveKind objectiveKind,
            out Component objectiveTarget)
        {
            targetPosition = Vector3.zero;
            objectiveKind = BotWorldObjectiveKind.None;
            objectiveTarget = null;

            if (visibleTarget != null && !ShouldPrioritizeSupplyNavigation(weaponData))
            {
                targetPosition = visibleTarget.transform.position;
                return true;
            }

            RefreshWorldObjectiveIfNeeded(weaponData);
            if (_hasWorldObjective)
            {
                targetPosition = _worldObjectivePosition;
                objectiveKind = _worldObjectiveKind;
                objectiveTarget = _worldObjectiveTarget;
                return true;
            }

            if (_preferredTargetCombat != null && _preferredTargetCombat != _ownCombat && _preferredTargetCombat.IsAlive)
            {
                targetPosition = _preferredTargetCombat.transform.position;
                return true;
            }

            return false;
        }

        private bool IsValidVisibleTarget(PlayerCombat candidate)
        {
            if (candidate == null || candidate == _ownCombat || !candidate.IsAlive)
            {
                return false;
            }

            return IsTargetVisibleByActualVision(candidate);
        }

        private bool IsTargetVisibleByActualVision(PlayerCombat candidate)
        {
            if (candidate == null)
            {
                return false;
            }

            if (_visionSource == null)
            {
                _visionSource = GetComponent<VisionSource>();
            }

            if (_visionSource == null || !_visionSource.IsActive)
            {
                return !_useActualVisionOnly && HasFallbackLineOfSight(candidate);
            }

            int teamMask = VisionTeamUtility.NormalizeTeamMask(_visionSource.RevealedTeamMask);
            Vector3 targetPoint = GetTargetObservationPoint(candidate);
            return VisionServerValidator.CanSourceSeePoint(_visionSource, targetPoint, teamMask);
        }

        private bool HasFallbackLineOfSight(PlayerCombat candidate)
        {
            Vector3 origin = transform.position + Vector3.up * TARGET_AIM_HEIGHT;
            Vector3 target = GetTargetObservationPoint(candidate);
            Vector3 direction = target - origin;
            float distance = direction.magnitude;
            if (distance <= 0.001f)
            {
                return true;
            }

            int obstacleMask = LayerMask.GetMask("Wall", "MapObject", "LootBox");
            return obstacleMask == 0 || !Physics.Raycast(origin, direction / distance, distance, obstacleMask, QueryTriggerInteraction.Ignore);
        }

        private bool IsInsideFireRange(PlayerCombat targetCombat, WeaponData weaponData)
        {
            if (targetCombat == null)
            {
                return false;
            }

            float distance = weaponData is MeleeWeaponData
                ? BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, targetCombat)
                : Vector3.Distance(transform.position, targetCombat.transform.position);
            if (distance == float.MaxValue)
            {
                distance = Vector3.Distance(transform.position, targetCombat.transform.position);
            }

            return distance <= Mathf.Max(GetFireRange(weaponData) + _fireRangePadding, MIN_FIRE_DISTANCE);
        }

        private Vector3 GetTargetObservationPoint(PlayerCombat targetCombat)
        {
            Collider targetCollider = targetCombat != null ? targetCombat.GetComponentInChildren<Collider>() : null;
            return targetCollider != null
                ? targetCollider.bounds.center
                : targetCombat.transform.position + Vector3.up * TARGET_AIM_HEIGHT;
        }

        private void UpdateTargetKinematics(PlayerCombat targetCombat)
        {
            if (targetCombat == null)
            {
                ResetTargetKinematics();
                return;
            }

            Vector3 currentPosition = targetCombat.transform.position;
            float currentTime = Time.time;
            if (_trackedTargetCombat != targetCombat || _trackedTargetTime <= 0f)
            {
                _trackedTargetCombat = targetCombat;
                _trackedTargetPosition = currentPosition;
                _trackedTargetVelocity = Vector3.zero;
                _trackedTargetTime = currentTime;
                return;
            }

            float deltaTime = Mathf.Max(currentTime - _trackedTargetTime, 0.0001f);
            _trackedTargetVelocity = (currentPosition - _trackedTargetPosition) / deltaTime;
            _trackedTargetPosition = currentPosition;
            _trackedTargetTime = currentTime;
        }

        private void ResetTargetKinematics()
        {
            _trackedTargetCombat = null;
            _trackedTargetPosition = Vector3.zero;
            _trackedTargetVelocity = Vector3.zero;
            _trackedTargetTime = 0f;
        }

        #endregion

        #region Equipment

        private void ApplyAmmoSettingIfNeeded()
        {
            if (_ammoSettingApplied || _weapon == null || !_weapon.IsServerInitialized)
            {
                return;
            }

            _weapon.SetInfiniteAmmo(_grantInfiniteAmmo);
            _ammoSettingApplied = true;
        }

        private bool EnsureWeaponEquipped(out WeaponData weaponData)
        {
            weaponData = null;

            if (_inventory == null || _weapon == null || !_weapon.IsServerInitialized)
            {
                return false;
            }

            NetworkedItem equippedWeaponItem = _inventory.GetEquippedItem(ItemType.Weapon);
            bool hasFixedExplicitStartingWeapon = !_useRandomStartingWeapon && HasSingleExplicitStartingWeapon();
            if (equippedWeaponItem != null
                && equippedWeaponItem.GetItemData() is WeaponData equippedWeaponData
                && !_forceStartingWeaponRefresh
                && (!hasFixedExplicitStartingWeapon || IsConfiguredFixedStartingWeapon(equippedWeaponData)))
            {
                weaponData = equippedWeaponData;
                return true;
            }

            if ((_forceStartingWeaponRefresh || hasFixedExplicitStartingWeapon) && equippedWeaponItem != null)
            {
                ClearEquippedWeaponForTraining(equippedWeaponItem);
            }

            if (!_useRandomStartingWeapon && !hasFixedExplicitStartingWeapon)
            {
                weaponData = _weapon.CurrentWeaponData;
                return weaponData != null;
            }

            WeaponData startingWeaponData = BotStartingWeaponResolver.ResolveWeapon(
                _testGunItemId,
                _useRandomStartingWeapon,
                _includeRangedStartingWeapons,
                _includeMeleeStartingWeapons,
                _startingWeaponItemIds,
                out _);
            if (startingWeaponData == null)
            {
                LogMissingWeaponWarningOnce();
                return false;
            }

            if (TrySpawnAndEquipWeapon(startingWeaponData, out weaponData))
            {
                _missingWeaponWarningLogged = false;
                _forceStartingWeaponRefresh = false;
                _ammoSettingApplied = false;
                ApplyAmmoSettingIfNeeded();
                return true;
            }

            LogMissingWeaponWarningOnce();
            return false;
        }

        private WeaponData ResolveCurrentWeaponData()
        {
            if (_inventory != null)
            {
                NetworkedItem equippedWeaponItem = _inventory.GetEquippedItem(ItemType.Weapon);
                if (equippedWeaponItem != null && equippedWeaponItem.GetItemData() is WeaponData equippedWeaponData)
                {
                    return equippedWeaponData;
                }
            }

            return _weapon != null ? _weapon.CurrentWeaponData : null;
        }

        private bool IsConfiguredFixedStartingWeapon(WeaponData weaponData)
        {
            if (weaponData == null)
            {
                return false;
            }

            string configuredItemId = string.IsNullOrWhiteSpace(_testGunItemId)
                ? DEFAULT_TEST_GUN_ITEM_ID
                : _testGunItemId.Trim();
            return string.Equals(weaponData.ItemID, configuredItemId, System.StringComparison.OrdinalIgnoreCase);
        }

        private bool TrySpawnAndEquipWeapon(WeaponData weaponData, out WeaponData equippedWeaponData)
        {
            equippedWeaponData = null;
            if (weaponData == null || _inventory == null || _inventory.NetworkObject == null || weaponData.ModelPrefab == null)
            {
                return false;
            }

            NetworkObject itemPrefab = weaponData.ModelPrefab.GetComponent<NetworkObject>();
            if (itemPrefab == null)
            {
                return false;
            }

            Transform attachPoint = _weapon != null && _weapon.WeaponAttachPoint != null
                ? _weapon.WeaponAttachPoint
                : transform;
            NetworkObject itemObject = Instantiate(itemPrefab, attachPoint.position, attachPoint.rotation);
            NetworkedItem networkedItem = itemObject.GetComponent<NetworkedItem>();
            if (networkedItem == null)
            {
                Destroy(itemObject.gameObject);
                return false;
            }

            networkedItem.ItemID.Value = weaponData.ItemID;
            networkedItem.Tier.Value = ItemTier.Normal;
            if (weaponData is GunData gunData)
            {
                ResolveStartingGunAmmo(gunData, out int currentAmmo, out int reserveAmmo);
                networkedItem.CurrentAmmo.Value = currentAmmo;
                networkedItem.TotalAmmo.Value = reserveAmmo;
            }
            else
            {
                networkedItem.CurrentAmmo.Value = 0;
                networkedItem.TotalAmmo.Value = 0;
            }

            networkedItem.CurrentVelocity.Value = Vector3.zero;
            networkedItem.HasLanded.Value = false;
            networkedItem.IsDropped.Value = false;
            networkedItem.OwnerObjectId.Value = _inventory.NetworkObject.ObjectId;
            networkedItem.OwnerConnection.Value = _inventory.Owner;

            InstanceFinder.ServerManager.Spawn(itemObject);
            if (!_inventory.TryAddItem(networkedItem))
            {
                InstanceFinder.ServerManager.Despawn(itemObject);
                return false;
            }

            if (weaponData is GunData equippedGunData)
            {
                ResolveStartingGunAmmo(equippedGunData, out int currentAmmo, out int reserveAmmo);
                _weapon.CurrentAmmo.Value = currentAmmo;
                _weapon.TotalAmmo.Value = reserveAmmo;
            }

            equippedWeaponData = _weapon.CurrentWeaponData != null
                ? _weapon.CurrentWeaponData
                : weaponData;
            return true;
        }

        private void ResolveStartingGunAmmo(GunData gunData, out int currentAmmo, out int reserveAmmo)
        {
            if (gunData == null)
            {
                currentAmmo = 0;
                reserveAmmo = 0;
                return;
            }

            if (_overrideStartingGunAmmo)
            {
                currentAmmo = Mathf.Clamp(_startingGunCurrentAmmoOverride, 0, Mathf.Max(gunData.MagazineSize, 1));
                reserveAmmo = Mathf.Clamp(_startingGunReserveAmmoOverride, 0, Mathf.Max(gunData.MaxAmmo, 0));
                return;
            }

            currentAmmo = gunData.MagazineSize;
            reserveAmmo = gunData.MaxAmmo;
        }

        private void ClearEquippedWeaponForTraining(NetworkedItem equippedWeaponItem)
        {
            if (equippedWeaponItem == null)
            {
                return;
            }

            if (_inventory != null && _inventory.ItemSlots.Count > 0)
            {
                _inventory.ItemSlots[0] = 0;
            }

            _weapon?.ApplyWeaponFromInventory(null);

            NetworkObject itemNetworkObject = equippedWeaponItem.NetworkObject;
            if (itemNetworkObject != null && itemNetworkObject.IsSpawned && InstanceFinder.ServerManager != null)
            {
                InstanceFinder.ServerManager.Despawn(itemNetworkObject);
                return;
            }

            Destroy(equippedWeaponItem.gameObject);
        }

        private void LogMissingWeaponWarningOnce()
        {
            if (_missingWeaponWarningLogged)
            {
                return;
            }

            _missingWeaponWarningLogged = true;
            Debug.LogWarning($"[BotGameplayRulesCommandSource] 시작 무기를 찾지 못해 실제 전투 상대 봇을 구성하지 못했습니다. FallbackItemID={_testGunItemId}, Random={_useRandomStartingWeapon}");
        }

        #endregion

        #region Initialization

        private void InitializeComponents()
        {
            if (_playerController == null) _playerController = GetComponent<PlayerController>();
            if (_aimController == null) _aimController = GetComponent<PlayerAimController>();
            if (_ownCombat == null) _ownCombat = GetComponent<PlayerCombat>();
            if (_weapon == null) _weapon = GetComponent<NetworkedWeapon>();
            if (_inventory == null) _inventory = GetComponent<PlayerInventory>();
            if (_visionSource == null) _visionSource = GetComponent<VisionSource>();
            ResolveOxygenDepletionManager();
            if (_applyCommandsToPlayerController)
            {
                _playerController?.SetServerBotCommandSource(this);
            }
        }

        private OxygenDepletionManager ResolveOxygenDepletionManager()
        {
            if (_oxygenDepletionManager != null)
            {
                return _oxygenDepletionManager;
            }

            _oxygenDepletionManager = FindFirstObjectByType<OxygenDepletionManager>(FindObjectsInactive.Include);
            return _oxygenDepletionManager;
        }

        private bool IsCurrentPositionRestricted(OxygenDepletionManager oxygenDepletionManager)
        {
            return oxygenDepletionManager != null
                   && oxygenDepletionManager.HasRuntimeZoneData()
                   && (oxygenDepletionManager.IsWorldPositionDepleted(transform.position)
                       || oxygenDepletionManager.IsWorldPositionWarning(transform.position));
        }

        #endregion

        #region Helper Methods

        private float GetObservationRange(WeaponData weaponData)
        {
            if (weaponData == null)
            {
                return DEFAULT_WEAPON_RANGE;
            }

            if (weaponData is GunData gunData)
            {
                return Mathf.Max(gunData.AimFOVRange, gunData.Range, 0.1f);
            }

            if (weaponData is MeleeWeaponData meleeWeaponData)
            {
                return Mathf.Max(meleeWeaponData.CircularFOVRange, meleeWeaponData.Range, 0.1f);
            }

            return Mathf.Max(weaponData.Range, 0.1f);
        }

        private float GetFireRange(WeaponData weaponData)
        {
            if (weaponData == null)
            {
                return MIN_FIRE_DISTANCE;
            }

            return Mathf.Max(weaponData.Range, MIN_FIRE_DISTANCE);
        }

        private float GetLootBoxAttackReach(WeaponData weaponData)
        {
            float baseReach = GetFireRange(weaponData);
            return weaponData is MeleeWeaponData
                ? LOOT_BOX_MELEE_TOUCH_ATTACK_DISTANCE
                : baseReach + _fireRangePadding;
        }

        private float GetPreferredCombatDistance(WeaponData weaponData)
        {
            if (weaponData is MeleeWeaponData)
            {
                return Mathf.Clamp(GetFireRange(weaponData) * 0.85f, MIN_FIRE_DISTANCE, 3f);
            }

            float weaponRange = GetObservationRange(weaponData);
            float preferredDistance = Mathf.Clamp(
                _preferredDistance > 0f ? _preferredDistance : weaponRange * 0.55f,
                2.5f,
                Mathf.Max(weaponRange * 0.85f, 3f));
            if (_useTrainingOpponentHandicap)
            {
                preferredDistance = Mathf.Clamp(
                    preferredDistance * _trainingOpponentPreferredDistanceMultiplier,
                    2.5f,
                    Mathf.Max(weaponRange * 0.9f, 3f));
            }

            return preferredDistance;
        }

        private static float GetSkillEffectiveDistance(MeleeSkillData skillData)
        {
            if (skillData == null)
            {
                return 0f;
            }

            if (skillData is IProjectileReflectSkillData reflectSkillData)
            {
                return reflectSkillData.ReflectForwardOffset + reflectSkillData.ReflectDistance;
            }

            if (skillData is IMeleeMovementSkillData movementSkillData && movementSkillData.ForwardDistance > 0f)
            {
                return movementSkillData.ForwardDistance;
            }

            return skillData is IMeleeHitSkillData hitSkillData ? hitSkillData.AttackRadius : 0f;
        }

        private Vector3 GetDirectionToTarget(PlayerCombat targetCombat)
        {
            if (targetCombat == null)
            {
                return transform.forward;
            }

            return GetDirectionToWorldPoint(targetCombat.transform.position + Vector3.up * TARGET_AIM_HEIGHT, transform.forward);
        }

        private Vector3 GetDirectionToWorldPoint(Vector3 worldPoint, Vector3 fallback)
        {
            Vector3 direction = worldPoint - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude <= 0.0001f)
            {
                fallback.y = 0f;
                return fallback.sqrMagnitude > 0.0001f ? fallback.normalized : Vector3.forward;
            }

            return direction.normalized;
        }

        private Vector3 GetBallisticTargetPoint(PlayerCombat targetCombat)
        {
            Vector3 targetPoint = targetCombat != null ? targetCombat.transform.position : transform.position + transform.forward;
            return TryProjectToGround(targetPoint, out Vector3 groundPoint)
                ? groundPoint
                : targetPoint;
        }

        private static bool TryProjectToGround(Vector3 sourcePoint, out Vector3 groundPoint)
        {
            int groundMask = LayerMask.GetMask("Ground");
            if (groundMask == 0)
            {
                groundPoint = sourcePoint;
                return false;
            }

            Vector3 rayOrigin = sourcePoint + Vector3.up * 50f;
            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 100f, groundMask, QueryTriggerInteraction.Ignore))
            {
                groundPoint = hit.point;
                return true;
            }

            groundPoint = sourcePoint;
            return false;
        }

        private static string FormatVector(Vector3 value)
        {
            return $"({value.x:F2}, {value.y:F2}, {value.z:F2})";
        }

        #endregion
    }
}
