using System;
using System.Collections;
using System.Collections.Generic;
using FishNet;
using FishNet.Object;
using ProjectVoid.App;
using ProjectVoid.Map;
using ProjectVoid.Network;
using ProjectVoid.Practice;
using ProjectVoid.SceneManagement;
using UnityEngine;

namespace ProjectVoid.Tutorial
{
    /// <summary>
    /// 튜토리얼 씬의 단계 진행, 목표 생성, 완료 감지를 담당합니다.
    /// </summary>
    public sealed class TutorialFlowManager : MonoBehaviour
    {
        #region Constants

        private const int SLOT_WEAPON = global::PlayerInventory.SlotWeapon;
        private const int SLOT_ARMOR = global::PlayerInventory.SlotArmor;
        private const int SLOT_USABLE_START = global::PlayerInventory.SlotUsableStart;
        private const int SLOT_USABLE_END = global::PlayerInventory.SlotCount - 1;
        private const float PLAYER_WAIT_TIMEOUT_SECONDS = 20f;
        private const float GAME_STATE_WAIT_TIMEOUT_SECONDS = 12f;
        private const float ITEM_DATABASE_WAIT_TIMEOUT_SECONDS = 8f;
        private const float STEP_ADVANCE_DELAY_SECONDS = 0.35f;
        private const float TUTORIAL_BOT_TARGET_HP = 500f;
        private const float TUTORIAL_FINAL_BOT_HP = 220f;
        private const float ROOM_MARKER_REACH_DISTANCE_SQR = 9f;
        private const float MAP_RESTRICTION_WARNING_SECONDS = 3f;
        private const float MARKER_HEIGHT_OFFSET = 0.2f;
        private const string COMPLETED_STEP_ID = "complete";

        #endregion

        #region Private Types

        private sealed class TutorialStep
        {
            public string Id;
            public string Title;
            public string Description;
            public Action OnEnter;
            public Func<bool> IsComplete;
        }

        #endregion

        #region Static Fields

        private static TutorialFlowManager _instance;

        #endregion

        #region Private Fields

        private readonly List<TutorialStep> _steps = new();
        private TutorialPanelUI _panelUI;
        private TutorialObjectiveGuide _objectiveGuide;
        private PlayerController _playerController;
        private PlayerInputHandler _inputHandler;
        private PlayerInventory _inventory;
        private NetworkedWeapon _weapon;
        private PlayerCombat _combat;
        private PlayerCardSystem _cardSystem;
        private PracticeModeManager _practiceModeManager;
        private NetworkMapManager _networkMapManager;
        private OxygenDepletionManager _oxygenManager;
        private int _currentStepIndex = -1;
        private float _stepEnterTime;
        private bool _isCompleted;
        private bool _stepAutoComplete;

        private Vector3 _moveStartPosition;
        private int _aimAttackStartFireCounter;
        private NetworkObject _meleeLootBox;
        private NetworkObject _rangedLootBox;
        private TutorialPlayerBotTarget _meleeBot;
        private TutorialPlayerBotTarget _rangedBot;
        private TutorialPlayerBotTarget _finalBot;
        private MobCombat _cardRewardMob;
        private GameObject _visionMarker;
        private GameObject _cardRoomMarker;
        private GameObject _mapRestrictionSafeMarker;
        private GameObject _escapeObjectiveMarker;
        private GunData _selectedGunData;
        private MeleeWeaponData _selectedMeleeData;
        private ConsumableItemData _selectedHealthData;
        private ArmorItemData _selectedArmorData;
        private UsableItemData _selectedUsableData;
        private uint _skillStartCooldownTick;
        private uint _dashStartCooldownTick;
        private int _reloadStartAmmo;
        private float _healthStepDamagedHp;
        private bool _healthItemSpawned;
        private int _usableObjectId;
        private bool _usableWasInInventory;
        private int _initialOwnedCardCount;
        private int _cardRewardStartCardStacks;
        private int _cardRewardStartLevel;
        private Vector3 _moveGuideTargetPosition;
        private Vector3 _cardRoomTargetPosition;
        private Vector3 _mapRestrictionSafePosition;
        private Vector3 _mapRestrictionTargetPosition;
        private Vector3 _escapeObjectiveTargetPosition;
        private bool _mapRestrictionWarningApplied;
        private bool _mapRestrictionDepletionApplied;
        private Coroutine _mapRestrictionRoutine;

        #endregion

        #region Static Methods

        /// <summary>
        /// 튜토리얼 플로우 매니저가 없으면 생성합니다.
        /// </summary>
        public static TutorialFlowManager CreateIfNeeded()
        {
            if (_instance != null)
            {
                return _instance;
            }

            TutorialFlowManager existing = FindFirstObjectByType<TutorialFlowManager>(FindObjectsInactive.Include);
            if (existing != null)
            {
                _instance = existing;
                return existing;
            }

            GameObject go = new GameObject("TutorialFlowManager");
            _instance = go.AddComponent<TutorialFlowManager>();
            return _instance;
        }

        #endregion

        #region Unity Lifecycle

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            BuildSteps();
        }

        private void Start()
        {
            _panelUI = TutorialPanelUI.FindInScene();
            _objectiveGuide = TutorialObjectiveGuide.Create();
            StartCoroutine(InitializeRoutine());
        }

        private void Update()
        {
            if (_isCompleted || _currentStepIndex < 0 || _currentStepIndex >= _steps.Count)
            {
                return;
            }

            if (Time.unscaledTime - _stepEnterTime < STEP_ADVANCE_DELAY_SECONDS)
            {
                return;
            }

            TutorialStep step = _steps[_currentStepIndex];
            if (_stepAutoComplete || (step.IsComplete != null && step.IsComplete.Invoke()))
            {
                AdvanceStep();
            }
        }

        private void OnDestroy()
        {
            CleanupRuntimeObjects();

            if (_instance == this)
            {
                _instance = null;
            }

            if (_objectiveGuide != null)
            {
                Destroy(_objectiveGuide.gameObject);
                _objectiveGuide = null;
            }

            if (_panelUI != null)
            {
                _panelUI.SetVisible(false);
                _panelUI = null;
            }
        }

        #endregion

        #region Initialization

        private IEnumerator InitializeRoutine()
        {
            _panelUI?.ShowStep(
                "튜토리얼 준비 중",
                "플레이어와 게임 시스템을 준비하고 있습니다. 잠시만 기다려 주세요.",
                1,
                Mathf.Max(1, _steps.Count));

            float elapsed = 0f;
            while (!TryBindLocalPlayer() && elapsed < PLAYER_WAIT_TIMEOUT_SECONDS)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            if (_playerController == null)
            {
                Debug.LogError("[TutorialFlowManager] 로컬 플레이어를 찾지 못해 튜토리얼을 시작할 수 없습니다.");
                _panelUI?.ShowStep(
                    "튜토리얼 시작 실패",
                    "플레이어 스폰을 찾지 못했습니다. 튜토리얼을 다시 진입해 주세요.",
                    1,
                    Mathf.Max(1, _steps.Count));
                yield break;
            }

            elapsed = 0f;
            while ((GameStateManager.Instance == null || !GameStateGate.IsPlaying) && elapsed < GAME_STATE_WAIT_TIMEOUT_SECONDS)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            if (GameStateManager.Instance == null || !GameStateGate.IsPlaying)
            {
                Debug.LogWarning("[TutorialFlowManager] 게임 상태가 Playing으로 전환되지 않아 튜토리얼 시작 복구를 시도합니다.");
                TryRecoverTutorialGameState();
            }

            while (GameStateManager.Instance == null || !GameStateGate.IsPlaying)
            {
                yield return null;
            }

            elapsed = 0f;
            while (ItemDatabase.Instance == null && elapsed < ITEM_DATABASE_WAIT_TIMEOUT_SECONDS)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            if (ItemDatabase.Instance == null)
            {
                Debug.LogWarning("[TutorialFlowManager] ItemDatabase를 찾지 못했습니다. 아이템 기반 튜토리얼 단계는 가능한 범위에서 자동 처리됩니다.");
            }

            ResolveSceneSystems();
            ResolveTutorialItems();
            AdvanceStep();
        }

        private bool TryBindLocalPlayer()
        {
            PlayerController[] players = FindObjectsByType<PlayerController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < players.Length; i++)
            {
                PlayerController candidate = players[i];
                if (candidate == null)
                {
                    continue;
                }

                if (candidate.IsOwner)
                {
                    BindPlayer(candidate);
                    return true;
                }
            }

            if (players.Length > 0 && InstanceFinder.IsServerStarted && InstanceFinder.IsClientStarted)
            {
                BindPlayer(players[0]);
                return true;
            }

            return false;
        }

        private void BindPlayer(PlayerController playerController)
        {
            _playerController = playerController;
            _inputHandler = playerController.GetComponent<PlayerInputHandler>();
            _inventory = playerController.GetComponent<PlayerInventory>();
            _weapon = playerController.GetComponent<NetworkedWeapon>();
            _combat = playerController.GetComponent<PlayerCombat>();
            _cardSystem = playerController.GetComponent<PlayerCardSystem>();
            _objectiveGuide?.SetPlayer(playerController.transform);
        }

        private void ResolveSceneSystems()
        {
            _practiceModeManager = FindFirstObjectByType<PracticeModeManager>(FindObjectsInactive.Include);
            _networkMapManager = FindFirstObjectByType<NetworkMapManager>(FindObjectsInactive.Include);
            _oxygenManager = FindFirstObjectByType<OxygenDepletionManager>(FindObjectsInactive.Include);
        }

        private void TryRecoverTutorialGameState()
        {
            if (!InstanceFinder.IsServerStarted || GameStateManager.Instance == null)
            {
                return;
            }

            GameStateManager gameStateManager = GameStateManager.Instance;
            if (gameStateManager.TargetPlayerCount.Value <= 0)
            {
                gameStateManager.SetPendingMapInit(GameMode.PracticeRange, 1, PracticeModeManager.TUTORIAL_MAP_TEMPLATE_NAME);
            }

            if (gameStateManager.ConnectedPlayers.Value <= 0)
            {
                gameStateManager.OnPlayerJoined();
            }

            if (gameStateManager.AlivePlayers.Value <= 0)
            {
                gameStateManager.OnPlayerSpawnedAlive();
            }
        }

        private void ResolveTutorialItems()
        {
            _selectedMeleeData = FindItem<MeleeWeaponData>(item => string.Equals(item.ItemID, "CrowBar", StringComparison.OrdinalIgnoreCase))
                ?? FindItem<MeleeWeaponData>(item =>
                item.ModelPrefab != null &&
                item.HasSkill &&
                !string.Equals(item.ItemID, "Hand", StringComparison.OrdinalIgnoreCase))
                ?? FindItem<MeleeWeaponData>(item => item.ModelPrefab != null && !string.Equals(item.ItemID, "Hand", StringComparison.OrdinalIgnoreCase));
            _selectedGunData = FindItem<GunData>(item => string.Equals(item.ItemID, "Rifle", StringComparison.OrdinalIgnoreCase))
                ?? FindItem<GunData>(item => item.ModelPrefab != null);
            _selectedHealthData = FindItem<ConsumableItemData>(item => item.ModelPrefab != null && item.ConsumableType == ConsumableType.Health);
            _selectedArmorData = FindItem<ArmorItemData>(item => item.ModelPrefab != null);
            _selectedUsableData = FindItem<UsableItemData>(item => item.ModelPrefab != null && item.SupportsUse);
        }

        private void BuildSteps()
        {
            _steps.Clear();
            _steps.Add(new TutorialStep
            {
                Id = "intro",
                Title = "Project VOID 튜토리얼",
                Description = "실제 Gameplay와 같은 조작/전투/루팅/맵 제한 시스템을 사용합니다. 키보드/마우스 기준으로 진행하며, 조작 설명은 우측 안내 또는 O키 안내를 참고하세요.",
                OnEnter = () => StartCoroutine(CompleteAfterDelay(2.5f)),
                IsComplete = () => _stepAutoComplete
            });
            _steps.Add(new TutorialStep
            {
                Id = "move",
                Title = "이동",
                Description = "W/A/S/D를 눌러 캐릭터를 이동하세요. 시작 위치에서 조금 떨어지면 다음 단계로 넘어갑니다.",
                OnEnter = EnterMoveStep,
                IsComplete = HasMovedEnough
            });
            _steps.Add(new TutorialStep
            {
                Id = "aim_attack",
                Title = "조준과 기본 공격",
                Description = "마우스 우클릭을 누른 상태로 방향을 조준하고, 마우스 좌클릭으로 기본 공격을 하세요. 조준과 공격 입력이 함께 감지되면 완료됩니다.",
                OnEnter = EnterAimAttackStep,
                IsComplete = HasAimedAndAttacked
            });
            _steps.Add(new TutorialStep
            {
                Id = "break_lootbox_pickup_melee",
                Title = "루트 박스와 무기 획득",
                Description = "LootBox 앞에서 마우스 좌클릭으로 공격해 상자를 부수세요. 떨어진 근접 무기는 화면의 아이템 항목을 클릭하거나 무기 슬롯으로 드래그해 장착합니다.",
                OnEnter = EnterLootCrateStep,
                IsComplete = HasPickedUpTutorialMeleeWeapon
            });
            _steps.Add(new TutorialStep
            {
                Id = "melee_attack_dummy",
                Title = "근접 공격",
                Description = "마우스 우클릭으로 방향을 잡고, 마우스 좌클릭으로 플레이어 모델 튜토리얼 봇을 근접 공격하세요.",
                OnEnter = EnterMeleeDummyStep,
                IsComplete = () => _meleeBot != null && _meleeBot.WasDamaged
            });
            _steps.Add(new TutorialStep
            {
                Id = "use_skill",
                Title = "스킬 사용",
                Description = "마우스 우클릭으로 방향을 잡고 R키를 눌러 현재 근접 무기 스킬을 사용하세요. 일부 스킬은 R키를 누르고 있다가 떼는 방식으로 발동됩니다.",
                OnEnter = EnterSkillStep,
                IsComplete = HasUsedSkill
            });
            _steps.Add(new TutorialStep
            {
                Id = "pickup_ranged_weapon",
                Title = "원거리 무기 획득과 교체",
                Description = "마우스 좌클릭으로 두 번째 LootBox를 부수고 원거리 무기를 획득하세요. 떨어진 무기는 아이템 항목을 클릭하거나 무기 슬롯으로 드래그해 기존 무기와 교체합니다.",
                OnEnter = EnterRangedPickupStep,
                IsComplete = HasEquippedInventoryWeapon<GunData>
            });
            _steps.Add(new TutorialStep
            {
                Id = "ranged_attack_dummy",
                Title = "원거리 공격",
                Description = "마우스 우클릭으로 조준을 유지하고, 마우스 좌클릭으로 원거리 무기를 발사하세요. 탄환이 플레이어 모델 봇에 명중하면 다음 단계로 넘어갑니다.",
                OnEnter = EnterRangedDummyStep,
                IsComplete = () => _rangedBot != null && _rangedBot.WasDamaged
            });
            _steps.Add(new TutorialStep
            {
                Id = "reload_ranged_weapon",
                Title = "재장전",
                Description = "R키를 눌러 원거리 무기를 재장전하세요. 튜토리얼을 위해 현재 탄창을 비워 둡니다.",
                OnEnter = EnterReloadStep,
                IsComplete = HasReloaded
            });
            _steps.Add(new TutorialStep
            {
                Id = "dash",
                Title = "대시",
                Description = "W/A/S/D로 이동 방향을 입력한 상태에서 Space키를 눌러 빠르게 대시하세요.",
                OnEnter = EnterDashStep,
                IsComplete = HasDashed
            });
            _steps.Add(new TutorialStep
            {
                Id = "use_health_consumable",
                Title = "회복 아이템",
                Description = "체력이 일부 감소했습니다. 생성된 회복 아이템 가까이 이동하면 자동으로 획득/사용되어 HP가 회복됩니다.",
                OnEnter = EnterHealthConsumableStep,
                IsComplete = HasRecoveredHealth
            });
            _steps.Add(new TutorialStep
            {
                Id = "equip_armor",
                Title = "방어구 장착",
                Description = "방어구 가까이 이동한 뒤 화면의 아이템 항목을 클릭하거나 방어구 슬롯으로 드래그해 장착하세요. 방어구는 받는 피해를 줄입니다.",
                OnEnter = EnterArmorStep,
                IsComplete = HasEquippedArmor
            });
            _steps.Add(new TutorialStep
            {
                Id = "use_usable_item",
                Title = "사용 아이템",
                Description = "사용 아이템을 클릭하거나 사용 아이템 슬롯으로 드래그해 획득하세요. 이후 퀵슬롯 1/2/3키 중 해당 슬롯 키를 눌러 사용합니다. 투척/설치 아이템은 마우스 우클릭으로 방향을 잡은 뒤 사용하세요.",
                OnEnter = EnterUsableStep,
                IsComplete = HasUsedUsableItem
            });
            _steps.Add(new TutorialStep
            {
                Id = "vision_guide",
                Title = "시야 확인",
                Description = "탑다운 전투에서는 시야가 중요합니다. W/A/S/D로 표시된 지점까지 이동해 FOV 변화와 주변 가시성을 확인하세요.",
                OnEnter = EnterVisionGuideStep,
                IsComplete = HasReachedVisionMarker
            });
            _steps.Add(new TutorialStep
            {
                Id = "defeat_mob_for_card",
                Title = "몹 처치와 레벨업",
                Description = "마우스 우클릭으로 조준하고 좌클릭으로 실제 몹을 처치하세요. 몹 처치 XP로 레벨업하면 실제 PlayerCombat.LevelUp() 흐름을 통해 카드 뽑기 스택을 얻습니다.",
                OnEnter = EnterCardRewardMobStep,
                IsComplete = HasEarnedCardStackFromMob
            });
            _steps.Add(new TutorialStep
            {
                Id = "card_selection",
                Title = "카드 선택",
                Description = "C키 또는 카드 버튼을 눌러 몹 처치로 얻은 카드 뽑기 스택을 사용하세요. 카드 3장이 뜨면 원하는 카드를 마우스 좌클릭으로 선택합니다.",
                OnEnter = EnterCardSelectionStep,
                IsComplete = HasSelectedCard
            });
            _steps.Add(new TutorialStep
            {
                Id = "move_to_card_room",
                Title = "중앙 방 이동",
                Description = "카드 선택을 마쳤다면 W/A/S/D로 표시된 중앙 방의 탈출선 터미널 앞으로 이동하세요. 다음 단계에서 일반 방이 제한되는 맵 제한 시스템을 이어서 배웁니다.",
                OnEnter = EnterCardRoomMoveStep,
                IsComplete = HasReachedCardRoom
            });
            _steps.Add(new TutorialStep
            {
                Id = "map_restriction",
                Title = "맵 제한 시스템",
                Description = "배틀로얄 중 일부 방은 경고 후 산소 고갈 구역이 됩니다. 붉은 경고 조명을 확인하고, W/A/S/D로 표시된 안전한 방 안에 머무르세요.",
                OnEnter = EnterMapRestrictionStep,
                IsComplete = HasCompletedMapRestriction
            });
            _steps.Add(new TutorialStep
            {
                Id = "final_combat",
                Title = "최종 전투 연습",
                Description = "마지막 생존자 승리 조건을 연습합니다. W/A/S/D 이동, 우클릭 조준, 좌클릭 공격, R키 스킬/재장전, Space키 대시를 사용해 플레이어 모델 봇을 처치하세요.",
                OnEnter = EnterFinalCombatStep,
                IsComplete = () => _finalBot != null && _finalBot.IsDefeated
            });
            _steps.Add(new TutorialStep
            {
                Id = "final_objective",
                Title = "중앙 탈출선 활성화",
                Description = "실전의 또 다른 승리 조건입니다. W/A/S/D로 중앙 청크의 탈출선 터미널 앞까지 이동한 뒤 E키 또는 안내 버튼으로 활성화를 시작하고, 완료될 때까지 점령구역 안에서 버티세요.",
                OnEnter = EnterFinalObjectiveStep,
                IsComplete = HasActivatedFinalEscapeObjective
            });
        }

        #endregion

        #region Step Flow

        private void AdvanceStep()
        {
            if (_isCompleted)
            {
                return;
            }

            _currentStepIndex++;
            if (_currentStepIndex >= _steps.Count)
            {
                CompleteTutorial();
                return;
            }

            EnterStep(_currentStepIndex);
        }

        private void EnterStep(int stepIndex)
        {
            _stepAutoComplete = false;
            _stepEnterTime = Time.unscaledTime;
            _objectiveGuide?.Hide();

            TutorialStep step = _steps[stepIndex];
            Debug.Log($"[TutorialFlowManager] Step Enter: {step.Id}");
            _panelUI?.ShowStep(step.Title, step.Description, stepIndex + 1, _steps.Count);
            step.OnEnter?.Invoke();
        }

        private IEnumerator CompleteAfterDelay(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            _stepAutoComplete = true;
        }

        private async void CompleteTutorial()
        {
            if (_isCompleted)
            {
                return;
            }

            _isCompleted = true;
            await SaveTutorialProgressAsync(TutorialProgressStatus.Completed, COMPLETED_STEP_ID);
            _objectiveGuide?.Hide();
            _panelUI?.ShowCompletion(ReturnToLobby, RestartTutorial);
        }

        private async System.Threading.Tasks.Task SaveTutorialProgressAsync(TutorialProgressStatus status, string completedStepId)
        {
            if (!ServiceLocator.TryGet<IAuthService>(out IAuthService authService) ||
                authService == null ||
                string.IsNullOrWhiteSpace(authService.UserId))
            {
                return;
            }

            if (ServiceLocator.TryGet<ITutorialProgressService>(out ITutorialProgressService progressService) && progressService != null)
            {
                await progressService.SetProgressAsync(authService.UserId, status, completedStepId);
            }
        }

        private void RestartTutorial()
        {
            CleanupRuntimeObjects();
            _objectiveGuide?.Hide();
            _isCompleted = false;
            _currentStepIndex = -1;
            AdvanceStep();
        }

        private void ReturnToLobby()
        {
            if (MatchmakingManager.Instance != null)
            {
                MatchmakingManager.Instance.CancelAndReturnToLobby();
                return;
            }

            if (AppRoot.TryGet(out AppRoot appRoot) && appRoot.SceneTransitions != null)
            {
                _ = appRoot.SceneTransitions.GoToAsync(SceneRouteId.Lobby, SceneTransitionOptions.Default);
            }
        }

        #endregion

        #region Step Enter Methods

        private void EnterMoveStep()
        {
            _moveStartPosition = GetPlayerPosition();
            _moveGuideTargetPosition = GetPointNearPlayer(4.0f, 0f, 0.1f);
            ShowObjectiveGuide(_moveGuideTargetPosition, "WASD로 여기까지 이동", new Color(0.1f, 0.9f, 1f, 1f));
        }

        private void EnterAimAttackStep()
        {
            _aimAttackStartFireCounter = _weapon != null ? _weapon.FireCounter.Value : 0;
            ShowObjectiveGuide(GetPlayerPosition(), "우클릭 조준 + 좌클릭 공격", new Color(1f, 0.82f, 0.2f, 1f));
        }

        private void EnterLootCrateStep()
        {
            CleanupLootBox(ref _meleeLootBox);

            Vector3 lootBoxPosition = GetPointNearPlayer(3.5f, 0f, 0.2f);
            _meleeLootBox = SpawnTutorialLootBox(
                _practiceModeManager != null ? _practiceModeManager.TutorialMeleeLootBoxPrefab : null,
                lootBoxPosition,
                "Tutorial_MeleeWeaponLootbox");

            if (_meleeLootBox == null)
            {
                Debug.LogWarning("[TutorialFlowManager] 튜토리얼 근접 LootBox 프리팹을 스폰하지 못했습니다.");
                _stepAutoComplete = true;
                return;
            }

            ShowObjectiveGuide(lootBoxPosition, "근접 무기 LootBox", new Color(1f, 0.55f, 0.15f, 1f));
        }

        private void EnterMeleeDummyStep()
        {
            CleanupLootBox(ref _meleeLootBox);
            CleanupBot(ref _meleeBot);

            Vector3 botPosition = GetPointNearPlayer(3.2f, 0f, 0f);
            _meleeBot = SpawnTutorialPlayerBot("근접 훈련 봇", botPosition, TUTORIAL_BOT_TARGET_HP);

            if (_meleeBot == null)
            {
                Debug.LogWarning("[TutorialFlowManager] 근접 훈련 봇을 스폰하지 못했습니다.");
                _stepAutoComplete = true;
                return;
            }

            ShowObjectiveGuide(_meleeBot.Position, "근접 공격 목표", new Color(1f, 0.25f, 0.2f, 1f));
        }

        private void EnterRangedPickupStep()
        {
            CleanupLootBox(ref _rangedLootBox);
            CleanupBot(ref _meleeBot);

            Vector3 lootBoxPosition = GetPointNearPlayer(3.4f, -1.5f, 0.2f);
            _rangedLootBox = SpawnTutorialLootBox(
                _practiceModeManager != null ? _practiceModeManager.TutorialRangedLootBoxPrefab : null,
                lootBoxPosition,
                "Tutorial_RangedWeaponLootbox");

            if (_rangedLootBox == null)
            {
                Debug.LogWarning("[TutorialFlowManager] 튜토리얼 원거리 LootBox 프리팹을 스폰하지 못했습니다.");
                _stepAutoComplete = true;
                return;
            }

            ShowObjectiveGuide(lootBoxPosition, "원거리 무기 LootBox", new Color(0.15f, 0.65f, 1f, 1f));
        }

        private void EnterRangedDummyStep()
        {
            CleanupLootBox(ref _rangedLootBox);
            CleanupBot(ref _rangedBot);

            Vector3 botPosition = GetPointNearPlayer(7.0f, 0f, 0f);
            _rangedBot = SpawnTutorialPlayerBot("원거리 훈련 봇", botPosition, TUTORIAL_BOT_TARGET_HP);

            if (_rangedBot == null)
            {
                Debug.LogWarning("[TutorialFlowManager] 원거리 훈련 봇을 스폰하지 못했습니다.");
                _stepAutoComplete = true;
                return;
            }

            ShowObjectiveGuide(_rangedBot.Position, "원거리 공격 목표", new Color(0.25f, 0.55f, 1f, 1f));
        }

        private void EnterReloadStep()
        {
            if (_weapon == null || _weapon.CurrentWeaponData is not GunData gunData)
            {
                _stepAutoComplete = true;
                return;
            }

            if (InstanceFinder.IsServerStarted)
            {
                _weapon.CurrentAmmo.Value = 0;
                _weapon.TotalAmmo.Value = Mathf.Max(_weapon.TotalAmmo.Value, gunData.MagazineSize);
            }

            _reloadStartAmmo = _weapon.CurrentAmmo.Value;
            ShowObjectiveGuide(GetPlayerPosition(), "R키로 재장전", new Color(1f, 0.82f, 0.2f, 1f));
        }

        private void EnterSkillStep()
        {
            if (_weapon == null || _weapon.CurrentWeaponData is not MeleeWeaponData meleeWeaponData || !meleeWeaponData.HasSkill)
            {
                Debug.LogWarning("[TutorialFlowManager] 스킬 사용 가능한 근접 무기가 없어 스킬 단계를 자동 완료합니다.");
                _stepAutoComplete = true;
                return;
            }

            _skillStartCooldownTick = _weapon.SyncSkillCooldownStartTick.Value;
            Vector3 targetPosition = _meleeBot != null ? _meleeBot.Position : GetPlayerPosition();
            ShowObjectiveGuide(targetPosition, "스킬을 사용하세요", new Color(0.85f, 0.35f, 1f, 1f));
        }

        private void EnterDashStep()
        {
            _dashStartCooldownTick = _playerController != null ? _playerController.DashCooldownEndTick : 0;
            ShowObjectiveGuide(GetPointNearPlayer(4.5f, 0f, 0.1f), "이동 입력 + 대시", new Color(0.1f, 0.9f, 1f, 1f));
        }

        private void EnterHealthConsumableStep()
        {
            _healthItemSpawned = false;
            if (_combat == null || _selectedHealthData == null)
            {
                _stepAutoComplete = true;
                return;
            }

            if (InstanceFinder.IsServerStarted && _combat.IsAlive)
            {
                _combat.TakeDirectHealthDamage(35f, null, _combat.transform.position + Vector3.up, false);
            }

            _healthStepDamagedHp = _combat.HP.Value;
            Vector3 pickupPosition = GetPointNearPlayer(2.4f, 1.4f, 0.5f);
            SpawnWorldItem(_selectedHealthData, pickupPosition);
            _healthItemSpawned = true;
            ShowObjectiveGuide(pickupPosition, "회복 아이템 줍기", new Color(0.25f, 1f, 0.35f, 1f));
        }

        private void EnterArmorStep()
        {
            if (_selectedArmorData == null)
            {
                _stepAutoComplete = true;
                return;
            }

            Vector3 pickupPosition = GetPointNearPlayer(2.6f, -1.4f, 0.5f);
            SpawnWorldItem(_selectedArmorData, pickupPosition);
            ShowObjectiveGuide(pickupPosition, "방어구 줍기", new Color(0.15f, 0.75f, 1f, 1f));
        }

        private void EnterUsableStep()
        {
            _usableObjectId = 0;
            _usableWasInInventory = false;

            if (_selectedUsableData == null)
            {
                _stepAutoComplete = true;
                return;
            }

            Vector3 pickupPosition = GetPointNearPlayer(2.6f, 1.4f, 0.5f);
            SpawnWorldItem(_selectedUsableData, pickupPosition);
            ShowObjectiveGuide(pickupPosition, "사용 아이템 줍기", new Color(1f, 0.75f, 0.2f, 1f));
        }

        private void EnterVisionGuideStep()
        {
            CleanupBot(ref _rangedBot);
            CleanupVisionMarker();
            _visionMarker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _visionMarker.name = "TutorialVisionMarker";
            _visionMarker.transform.position = GetPointNearPlayer(5.0f, 2.0f, 0.2f);
            _visionMarker.transform.localScale = new Vector3(1.2f, 0.15f, 1.2f);

            int ignoreRaycastLayer = LayerMask.NameToLayer("Ignore Raycast");
            if (ignoreRaycastLayer >= 0)
            {
                _visionMarker.layer = ignoreRaycastLayer;
            }

            Renderer renderer = _visionMarker.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.material.color = new Color(0.1f, 0.9f, 0.35f, 0.7f);
            }

            Collider collider = _visionMarker.GetComponent<Collider>();
            if (collider != null)
            {
                collider.isTrigger = true;
            }

            ShowObjectiveGuide(_visionMarker.transform.position, "시야 확인 지점", new Color(0.1f, 0.9f, 0.35f, 1f));
        }

        private void EnterCardRoomMoveStep()
        {
            CleanupVisionMarker();
            CleanupMarker(ref _cardRoomMarker);
            CleanupMob();

            _cardRoomTargetPosition = FindCentralChunkTarget(MARKER_HEIGHT_OFFSET);
            _cardRoomMarker = CreateMarker("TutorialCardRoomMarker", _cardRoomTargetPosition, new Color(0.95f, 0.75f, 0.2f, 0.7f));
            ShowObjectiveGuide(_cardRoomTargetPosition, "중앙 방 터미널 앞으로 이동", new Color(0.95f, 0.75f, 0.2f, 1f));
        }

        private void EnterCardRewardMobStep()
        {
            CleanupMarker(ref _cardRoomMarker);
            CleanupMob();

            if (_cardSystem == null || _combat == null)
            {
                _stepAutoComplete = true;
                return;
            }

            _cardRewardStartCardStacks = _cardSystem.CardDrawStacks.Value;
            _cardRewardStartLevel = _combat.Level.Value;

            Vector3 spawnPosition = GetPointNearPlayer(5.0f, 0f, 0f);
            spawnPosition.y = GetPlayerPosition().y;
            _cardRewardMob = SpawnTutorialMob(spawnPosition);

            if (_cardRewardMob == null)
            {
                Debug.LogWarning("[TutorialFlowManager] 카드 보상용 실제 몹을 스폰하지 못했습니다.");
                _stepAutoComplete = true;
                return;
            }

            ShowObjectiveGuide(_cardRewardMob.transform.position, "몹 처치 후 레벨업", new Color(1f, 0.35f, 0.25f, 1f));
        }

        private void EnterCardSelectionStep()
        {
            if (_cardSystem == null)
            {
                _stepAutoComplete = true;
                return;
            }

            _initialOwnedCardCount = _cardSystem.OwnedCardIds.Count;
            if (_cardSystem.CardDrawStacks.Value <= 0)
            {
                Debug.LogWarning("[TutorialFlowManager] 카드 선택 단계 진입 시 카드 스택이 없습니다. 이전 몹 처치 보상 흐름을 확인하세요.");
            }

            ShowObjectiveGuide(GetPlayerPosition(), "C키 또는 카드 버튼", new Color(0.9f, 0.7f, 1f, 1f));
        }

        private void EnterMapRestrictionStep()
        {
            CleanupMob();
            CleanupMarker(ref _mapRestrictionSafeMarker);

            _mapRestrictionWarningApplied = false;
            _mapRestrictionDepletionApplied = false;
            _mapRestrictionSafePosition = FindCentralChunkTarget(MARKER_HEIGHT_OFFSET);
            _mapRestrictionTargetPosition = FindNormalChunkCenterFrom(_mapRestrictionSafePosition, MARKER_HEIGHT_OFFSET);
            _mapRestrictionSafeMarker = CreateMarker("TutorialMapRestrictionSafeMarker", _mapRestrictionSafePosition, new Color(0.1f, 0.9f, 0.35f, 0.7f));

            if (_oxygenManager == null)
            {
                _oxygenManager = FindFirstObjectByType<OxygenDepletionManager>(FindObjectsInactive.Include);
            }

            if (_oxygenManager == null)
            {
                Debug.LogWarning("[TutorialFlowManager] OxygenDepletionManager를 찾지 못해 맵 제한 단계를 자동 완료합니다.");
                _stepAutoComplete = true;
                return;
            }

            if (InstanceFinder.IsServerStarted)
            {
                _mapRestrictionWarningApplied = _oxygenManager.TrySetTutorialWarningZoneByWorldPosition(_mapRestrictionTargetPosition);
                if (!_mapRestrictionWarningApplied)
                {
                    Debug.LogWarning("[TutorialFlowManager] 튜토리얼 산소 경고 구역 적용에 실패했습니다. 고갈 적용은 계속 시도합니다.");
                }
            }

            if (_mapRestrictionRoutine != null)
            {
                StopCoroutine(_mapRestrictionRoutine);
            }

            _mapRestrictionRoutine = StartCoroutine(ApplyTutorialMapRestrictionAfterDelay());
            ShowObjectiveGuide(_mapRestrictionSafePosition, "안전 방에 머무르세요", new Color(0.1f, 0.9f, 0.35f, 1f));
        }

        private void EnterFinalCombatStep()
        {
            CleanupMarker(ref _escapeObjectiveMarker);
            CleanupMarker(ref _mapRestrictionSafeMarker);
            CleanupBot(ref _finalBot);

            Vector3 botPosition = GetPointNearPlayer(5.0f, 0f, 0f);
            _finalBot = SpawnTutorialPlayerBot("최종 훈련 봇", botPosition, TUTORIAL_FINAL_BOT_HP);

            if (_finalBot == null)
            {
                Debug.LogWarning("[TutorialFlowManager] 최종 훈련 봇을 스폰하지 못했습니다.");
                _stepAutoComplete = true;
                return;
            }

            ShowObjectiveGuide(_finalBot.Position, "최종 전투 목표", new Color(0.85f, 0.2f, 1f, 1f));
        }

        private void EnterFinalObjectiveStep()
        {
            CleanupMarker(ref _mapRestrictionSafeMarker);
            CleanupMarker(ref _escapeObjectiveMarker);
            CleanupBot(ref _finalBot);

            _escapeObjectiveTargetPosition = ResolveEscapeObjectiveTargetPosition();
            _escapeObjectiveMarker = CreateMarker(
                "TutorialEscapeObjectiveMarker",
                _escapeObjectiveTargetPosition,
                new Color(0.25f, 0.85f, 1f, 0.75f));

            ShowObjectiveGuide(_escapeObjectiveTargetPosition, "E키로 탈출선 활성화", new Color(0.25f, 0.85f, 1f, 1f));
        }

        #endregion

        #region Step Completion Checks

        private bool HasMovedEnough()
        {
            Vector3 delta = GetPlayerPosition() - _moveStartPosition;
            delta.y = 0f;
            if (delta.sqrMagnitude >= 9f)
            {
                return true;
            }

            Vector3 markerDelta = GetPlayerPosition() - _moveGuideTargetPosition;
            markerDelta.y = 0f;
            return _moveGuideTargetPosition != Vector3.zero && markerDelta.sqrMagnitude <= 2.25f;
        }

        private bool HasAimedAndAttacked()
        {
            if (_weapon != null && _weapon.FireCounter.Value != _aimAttackStartFireCounter)
            {
                return true;
            }

            return _inputHandler != null && _inputHandler.IsAimPressed() && _inputHandler.IsAttackHeld();
        }

        private bool HasEquippedInventoryWeapon<TWeapon>() where TWeapon : WeaponData
        {
            return GetSlotItemData(SLOT_WEAPON) is TWeapon;
        }

        private bool HasPickedUpTutorialMeleeWeapon()
        {
            if (IsSlotItem(SLOT_WEAPON, _selectedMeleeData))
            {
                return true;
            }

            return GetSlotItemData(SLOT_WEAPON) is MeleeWeaponData meleeWeaponData &&
                   !string.Equals(meleeWeaponData.ItemID, "Hand", StringComparison.OrdinalIgnoreCase);
        }

        private bool HasUsedSkill()
        {
            if (_weapon == null)
            {
                return true;
            }

            return _weapon.IsUsingSkill.Value ||
                   _weapon.SyncSkillCooldownStartTick.Value != _skillStartCooldownTick ||
                   _weapon.SkillCooldownRemainingTime > 0f;
        }

        private bool HasReloaded()
        {
            if (_weapon == null || _weapon.CurrentWeaponData is not GunData)
            {
                return true;
            }

            return _weapon.IsReloading.Value || _weapon.CurrentAmmo.Value > _reloadStartAmmo;
        }

        private bool HasDashed()
        {
            if (_playerController == null)
            {
                return true;
            }

            return _playerController.SyncIsDashing.Value ||
                   _playerController.IsDashing ||
                   _playerController.DashCooldownEndTick != _dashStartCooldownTick;
        }

        private bool HasRecoveredHealth()
        {
            if (_combat == null || !_healthItemSpawned)
            {
                return true;
            }

            return _combat.HP.Value > _healthStepDamagedHp + 0.5f;
        }

        private bool HasEquippedArmor()
        {
            return GetSlotItemData(SLOT_ARMOR) is ArmorItemData;
        }

        private bool HasUsedUsableItem()
        {
            if (_inventory == null)
            {
                return true;
            }

            if (_weapon != null && _weapon.IsWeaponDisabledByUsable)
            {
                _usableWasInInventory = true;
                return true;
            }

            if (_usableObjectId == 0)
            {
                _usableObjectId = FindFirstUsableSlotObjectId();
                _usableWasInInventory = _usableObjectId != 0;
                return false;
            }

            return _usableWasInInventory && !HasUsableObject(_usableObjectId);
        }

        private bool HasReachedVisionMarker()
        {
            if (_visionMarker == null)
            {
                return true;
            }

            Vector3 delta = _visionMarker.transform.position - GetPlayerPosition();
            delta.y = 0f;
            return delta.sqrMagnitude <= 2.25f;
        }

        private bool HasReachedCardRoom()
        {
            if (_cardRoomTargetPosition == Vector3.zero)
            {
                return true;
            }

            Vector3 delta = _cardRoomTargetPosition - GetPlayerPosition();
            delta.y = 0f;
            return delta.sqrMagnitude <= ROOM_MARKER_REACH_DISTANCE_SQR;
        }

        private bool HasEarnedCardStackFromMob()
        {
            if (_cardSystem == null)
            {
                return true;
            }

            bool mobDefeated = _cardRewardMob == null || !_cardRewardMob.IsAlive;
            bool cardStackIncreased = _cardSystem.CardDrawStacks.Value > _cardRewardStartCardStacks;
            bool levelIncreased = _combat != null && _combat.Level.Value > _cardRewardStartLevel;
            return mobDefeated && (cardStackIncreased || levelIncreased);
        }

        private bool HasSelectedCard()
        {
            if (_cardSystem == null)
            {
                return true;
            }

            return _cardSystem.OwnedCardIds.Count > _initialOwnedCardCount;
        }

        private bool HasCompletedMapRestriction()
        {
            if (_oxygenManager == null)
            {
                return true;
            }

            if (!_mapRestrictionDepletionApplied)
            {
                return false;
            }

            Vector3 delta = _mapRestrictionSafePosition - GetPlayerPosition();
            delta.y = 0f;
            return _mapRestrictionSafePosition == Vector3.zero || delta.sqrMagnitude <= ROOM_MARKER_REACH_DISTANCE_SQR;
        }

        private bool HasActivatedFinalEscapeObjective()
        {
            if (_networkMapManager == null)
            {
                _networkMapManager = FindFirstObjectByType<NetworkMapManager>(FindObjectsInactive.Include);
            }

            if (_networkMapManager == null)
            {
                return true;
            }

            if (!_networkMapManager.IsEscapeObjectiveActive.Value && InstanceFinder.IsServerStarted)
            {
                _networkMapManager.TryActivateEscapeObjectiveForTutorial();
            }

            if (GameStateManager.Instance != null &&
                GameStateManager.Instance.CurrentGameState.Value == GameState.Ended &&
                GameStateManager.Instance.Winner.Value != null)
            {
                return true;
            }

            float duration = Mathf.Max(1f, _networkMapManager.EscapeActivationDuration.Value);
            return _networkMapManager.IsEscapeObjectiveActive.Value &&
                   _networkMapManager.EscapeActivationElapsedTime.Value >= duration;
        }

        #endregion

        #region Objective Helpers

        private NetworkObject SpawnTutorialLootBox(NetworkObject prefab, Vector3 position, string objectName)
        {
            if (!InstanceFinder.IsServerStarted || prefab == null)
            {
                return null;
            }

            Quaternion rotation = ResolveLookAtPlayerRotation(position);
            NetworkObject lootBoxObject = Instantiate(prefab, position, rotation);
            lootBoxObject.name = objectName;

            LootBox lootBox = lootBoxObject.GetComponent<LootBox>();
            if (lootBox != null)
            {
                lootBox.SetResetTime(float.MaxValue);
            }

            InstanceFinder.ServerManager.Spawn(lootBoxObject);
            return lootBoxObject;
        }

        private TutorialPlayerBotTarget SpawnTutorialPlayerBot(string displayName, Vector3 position, float hp)
        {
            if (!InstanceFinder.IsServerStarted || _practiceModeManager == null || _practiceModeManager.PlayerPrefab == null)
            {
                return null;
            }

            Quaternion rotation = ResolveLookAtPlayerRotation(position);
            GameObject botObject = Instantiate(_practiceModeManager.PlayerPrefab, position, rotation);
            botObject.name = displayName;

            if (!botObject.TryGetComponent(out NetworkObject networkObject))
            {
                Debug.LogError("[TutorialFlowManager] Player 프리팹에 NetworkObject가 없어 튜토리얼 봇을 스폰할 수 없습니다.");
                Destroy(botObject);
                return null;
            }

            if (botObject.TryGetComponent(out PlayerInputHandler inputHandler))
            {
                inputHandler.enabled = false;
            }

            if (botObject.TryGetComponent(out PlayerController playerController))
            {
                playerController.SetExternalMovementLocked(true);
            }

            TutorialPlayerBotTarget botTarget = botObject.GetComponent<TutorialPlayerBotTarget>();
            if (botTarget == null)
            {
                botTarget = botObject.AddComponent<TutorialPlayerBotTarget>();
            }

            InstanceFinder.ServerManager.Spawn(networkObject);

            PlayerCombat botCombat = botObject.GetComponent<PlayerCombat>();
            if (botCombat != null)
            {
                botCombat.HP.Value = Mathf.Max(botCombat.HP.Value, hp);
                botCombat.Shield.Value = 0f;
            }

            if (botObject.TryGetComponent(out PlayerIdentityRegistrar identityRegistrar))
            {
                identityRegistrar.PlayerDisplayName.Value = displayName;
                identityRegistrar.PlayerGuestId.Value = string.Empty;
            }

            botTarget.Initialize(botCombat);
            return botTarget;
        }

        private MobCombat SpawnTutorialMob(Vector3 position)
        {
            if (!InstanceFinder.IsServerStarted || _practiceModeManager == null)
            {
                return null;
            }

            NetworkObject prefab = _practiceModeManager.TutorialCardRewardMobPrefab;
            MobData mobData = _practiceModeManager.TutorialCardRewardMobData;
            if (prefab == null || mobData == null)
            {
                return null;
            }

            Quaternion rotation = ResolveLookAtPlayerRotation(position);
            NetworkObject mobObject = Instantiate(prefab, position, rotation);
            mobObject.name = "TutorialCardRewardMob";

            MobCombat mobCombat = mobObject.GetComponent<MobCombat>();
            if (mobCombat != null)
            {
                mobCombat.InitializeWithData(mobData);
            }

            InstanceFinder.ServerManager.Spawn(mobObject);
            return mobCombat;
        }

        private IEnumerator ApplyTutorialMapRestrictionAfterDelay()
        {
            yield return new WaitForSeconds(MAP_RESTRICTION_WARNING_SECONDS);

            if (_oxygenManager == null)
            {
                _mapRestrictionDepletionApplied = true;
                _mapRestrictionRoutine = null;
                yield break;
            }

            if (InstanceFinder.IsServerStarted)
            {
                _mapRestrictionDepletionApplied = _oxygenManager.TrySetTutorialDepletedZoneByWorldPosition(_mapRestrictionTargetPosition);
                if (!_mapRestrictionDepletionApplied)
                {
                    Debug.LogWarning("[TutorialFlowManager] 튜토리얼 산소 고갈 구역 적용에 실패해 단계 진행만 허용합니다.");
                    _mapRestrictionDepletionApplied = true;
                }
            }
            else
            {
                _mapRestrictionDepletionApplied = true;
            }

            _mapRestrictionRoutine = null;
        }

        private NetworkedItem SpawnWorldItem(ItemData itemData, Vector3 position)
        {
            if (!InstanceFinder.IsServerStarted || itemData == null || itemData.ModelPrefab == null)
            {
                return null;
            }

            NetworkObject itemPrefab = itemData.ModelPrefab.GetComponent<NetworkObject>();
            if (itemPrefab == null)
            {
                Debug.LogWarning($"[TutorialFlowManager] {itemData.ItemName} 프리팹에 NetworkObject가 없어 스폰할 수 없습니다.");
                return null;
            }

            NetworkObject itemObject = Instantiate(itemPrefab, position, Quaternion.Euler(0f, -90f, 0f));
            NetworkedItem networkedItem = itemObject.GetComponent<NetworkedItem>();
            if (networkedItem != null)
            {
                networkedItem.ItemID.Value = itemData.ItemID;
                networkedItem.CurrentVelocity.Value = Vector3.zero;
                networkedItem.DroppedPosition.Value = position;
                networkedItem.HasLanded.Value = true;
                networkedItem.IsDropped.Value = true;
                networkedItem.Tier.Value = ResolveTutorialItemTier(itemData);
            }

            InstanceFinder.ServerManager.Spawn(itemObject);
            return networkedItem;
        }

        private static ItemTier ResolveTutorialItemTier(ItemData itemData)
        {
            if (itemData is UsableItemData usableItem)
            {
                return usableItem.FixedTier;
            }

            if (itemData is ConsumableItemData consumableItem)
            {
                return consumableItem.ConsumableType == ConsumableType.Ammo ? ItemTier.Rare : ItemTier.Normal;
            }

            return ItemTier.Normal;
        }

        private T FindItem<T>(Func<T, bool> predicate) where T : ItemData
        {
            IReadOnlyDictionary<string, ItemData> items = ItemDatabase.GetAllItems();
            if (items == null)
            {
                return null;
            }

            foreach (ItemData item in items.Values)
            {
                if (item is T typedItem && (predicate == null || predicate.Invoke(typedItem)))
                {
                    return typedItem;
                }
            }

            return null;
        }

        private ItemData GetSlotItemData(int slotIndex)
        {
            if (_inventory == null)
            {
                return null;
            }

            int objectId = _inventory.GetItemSlotObjectId(slotIndex);
            if (objectId == 0)
            {
                return null;
            }

            NetworkedItem item = _inventory.GetNetworkedItemById(objectId);
            if (item == null)
            {
                return null;
            }

            return item.GetItemData() ?? ItemDatabase.GetItem(item.ItemID.Value);
        }

        private bool IsSlotItem(int slotIndex, ItemData expectedItem)
        {
            if (expectedItem == null)
            {
                return false;
            }

            ItemData currentItem = GetSlotItemData(slotIndex);
            if (currentItem == null)
            {
                return false;
            }

            return string.Equals(currentItem.ItemID, expectedItem.ItemID, StringComparison.OrdinalIgnoreCase);
        }

        private int FindFirstUsableSlotObjectId()
        {
            for (int slot = SLOT_USABLE_START; slot <= SLOT_USABLE_END; slot++)
            {
                int objectId = _inventory.GetItemSlotObjectId(slot);
                if (objectId != 0 && GetSlotItemData(slot) is UsableItemData)
                {
                    return objectId;
                }
            }

            return 0;
        }

        private bool HasUsableObject(int objectId)
        {
            if (_inventory == null || objectId == 0)
            {
                return false;
            }

            for (int slot = SLOT_USABLE_START; slot <= SLOT_USABLE_END; slot++)
            {
                if (_inventory.GetItemSlotObjectId(slot) == objectId && GetSlotItemData(slot) is UsableItemData)
                {
                    return true;
                }
            }

            return false;
        }

        #endregion

        #region Guide Helpers

        private void ShowObjectiveGuide(Vector3 targetPosition, string label, Color color)
        {
            if (_objectiveGuide == null)
            {
                return;
            }

            if (_playerController != null)
            {
                _objectiveGuide.SetPlayer(_playerController.transform);
            }

            _objectiveGuide.Show(targetPosition, label, color);
        }

        private GameObject CreateMarker(string markerName, Vector3 position, Color color)
        {
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = markerName;
            marker.transform.position = position;
            marker.transform.localScale = new Vector3(1.4f, 0.15f, 1.4f);

            int ignoreRaycastLayer = LayerMask.NameToLayer("Ignore Raycast");
            if (ignoreRaycastLayer >= 0)
            {
                marker.layer = ignoreRaycastLayer;
            }

            Renderer renderer = marker.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.material.color = color;
            }

            Collider markerCollider = marker.GetComponent<Collider>();
            if (markerCollider != null)
            {
                markerCollider.isTrigger = true;
            }

            return marker;
        }

        #endregion

        #region Position Helpers

        private Vector3 GetPlayerPosition()
        {
            return _playerController != null ? _playerController.transform.position : Vector3.zero;
        }

        private Vector3 GetPointNearPlayer(float forwardDistance, float rightDistance, float heightOffset)
        {
            Transform playerTransform = _playerController != null ? _playerController.transform : transform;
            Vector3 forward = playerTransform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f)
            {
                forward = Vector3.forward;
            }

            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            Vector3 position = playerTransform.position + forward * forwardDistance + right * rightDistance;
            position.y = playerTransform.position.y + heightOffset;
            return position;
        }

        private Vector3 FindNormalChunkCenterFrom(Vector3 worldPosition, float heightOffset)
        {
            if (_networkMapManager == null)
            {
                _networkMapManager = FindFirstObjectByType<NetworkMapManager>(FindObjectsInactive.Include);
            }

            if (_networkMapManager == null ||
                _networkMapManager.MapGenerator == null ||
                _networkMapManager.MapGenerator.PlacedChunks == null ||
                _networkMapManager.MapGenerator.PlacedChunks.Count == 0)
            {
                return GetPointNearPlayer(8.0f, 0f, heightOffset);
            }

            ChunkInstance selectedNormalChunk = null;
            ChunkInstance selectedFallbackChunk = null;
            float farthestNormalSqrDistance = float.MinValue;
            float farthestFallbackSqrDistance = float.MinValue;
            HashSet<ChunkInstance> processedChunks = new();

            foreach (KeyValuePair<Vector2Int, ChunkInstance> kvp in _networkMapManager.MapGenerator.PlacedChunks)
            {
                ChunkInstance chunkInstance = kvp.Value;
                if (chunkInstance == null ||
                    chunkInstance.ChunkData == null ||
                    !processedChunks.Add(chunkInstance))
                {
                    continue;
                }

                Vector3 chunkCenter = GridToChunkCenterWorld(chunkInstance.GridPosition, heightOffset);
                Vector3 delta = chunkCenter - worldPosition;
                delta.y = 0f;
                float sqrDistance = delta.sqrMagnitude;

                if (chunkInstance.ChunkData.ChunkType == ChunkType.Normal &&
                    sqrDistance > farthestNormalSqrDistance)
                {
                    farthestNormalSqrDistance = sqrDistance;
                    selectedNormalChunk = chunkInstance;
                }
                else if (chunkInstance.ChunkData.ChunkType != ChunkType.Central &&
                         sqrDistance > farthestFallbackSqrDistance)
                {
                    farthestFallbackSqrDistance = sqrDistance;
                    selectedFallbackChunk = chunkInstance;
                }
            }

            ChunkInstance selectedChunk = selectedNormalChunk != null ? selectedNormalChunk : selectedFallbackChunk;
            if (selectedChunk == null)
            {
                Debug.LogWarning("[TutorialFlowManager] 맵 제한 대상으로 사용할 Normal 청크를 찾지 못했습니다.");
                return GetPointNearPlayer(8.0f, 0f, heightOffset);
            }

            return GridToChunkCenterWorld(selectedChunk.GridPosition, heightOffset);
        }

        private Vector3 FindCurrentChunkCenter(Vector3 worldPosition, float heightOffset)
        {
            if (_networkMapManager == null)
            {
                _networkMapManager = FindFirstObjectByType<NetworkMapManager>(FindObjectsInactive.Include);
            }

            if (_networkMapManager == null || _networkMapManager.MapGenerator == null)
            {
                return new Vector3(worldPosition.x, worldPosition.y + heightOffset, worldPosition.z);
            }

            int chunkSize = Mathf.Max(1, _networkMapManager.ChunkSize);
            Vector2Int gridPosition = new Vector2Int(
                Mathf.FloorToInt(worldPosition.x / chunkSize),
                Mathf.FloorToInt(worldPosition.z / chunkSize));

            if (_networkMapManager.MapGenerator.PlacedChunks.TryGetValue(gridPosition, out ChunkInstance chunkInstance) && chunkInstance != null)
            {
                return ResolveChunkNavigationTarget(chunkInstance, heightOffset);
            }

            return new Vector3(worldPosition.x, worldPosition.y + heightOffset, worldPosition.z);
        }

        private Vector3 ResolveEscapeObjectiveTargetPosition()
        {
            if (_networkMapManager == null)
            {
                _networkMapManager = FindFirstObjectByType<NetworkMapManager>(FindObjectsInactive.Include);
            }

            if (_networkMapManager != null)
            {
                if (InstanceFinder.IsServerStarted)
                {
                    _networkMapManager.TryActivateEscapeObjectiveForTutorial();
                }

                Vector3 activationPosition = _networkMapManager.EscapeActivationPosition.Value;
                if (activationPosition != Vector3.zero)
                {
                    activationPosition.y += MARKER_HEIGHT_OFFSET;
                    return activationPosition;
                }

                Vector3 navigationPosition = _networkMapManager.GetEscapeActivationNavigationPosition();
                if (navigationPosition != Vector3.zero)
                {
                    navigationPosition.y += MARKER_HEIGHT_OFFSET;
                    return navigationPosition;
                }

                Vector3 objectivePosition = _networkMapManager.EscapeObjectivePosition.Value;
                if (objectivePosition != Vector3.zero)
                {
                    objectivePosition.y += MARKER_HEIGHT_OFFSET;
                    return objectivePosition;
                }

                return FindCentralChunkTarget(MARKER_HEIGHT_OFFSET);
            }

            return FindCurrentChunkCenter(GetPlayerPosition(), MARKER_HEIGHT_OFFSET);
        }

        private Vector3 FindCentralChunkTarget(float heightOffset)
        {
            if (_networkMapManager == null ||
                _networkMapManager.MapGenerator == null ||
                _networkMapManager.MapGenerator.PlacedChunks == null ||
                _networkMapManager.MapGenerator.PlacedChunks.Count == 0)
            {
                return FindCurrentChunkCenter(GetPlayerPosition(), heightOffset);
            }

            HashSet<ChunkInstance> processedChunks = new();
            foreach (KeyValuePair<Vector2Int, ChunkInstance> kvp in _networkMapManager.MapGenerator.PlacedChunks)
            {
                ChunkInstance chunkInstance = kvp.Value;
                if (chunkInstance == null ||
                    chunkInstance.ChunkData == null ||
                    !processedChunks.Add(chunkInstance) ||
                    chunkInstance.ChunkData.ChunkType != ChunkType.Central)
                {
                    continue;
                }

                return ResolveChunkNavigationTarget(chunkInstance, heightOffset);
            }

            return FindCurrentChunkCenter(GetPlayerPosition(), heightOffset);
        }

        private Vector3 ResolveChunkNavigationTarget(ChunkInstance chunkInstance, float heightOffset)
        {
            if (chunkInstance == null)
            {
                return GetPointNearPlayer(8.0f, 0f, heightOffset);
            }

            if (chunkInstance.ChunkData != null && chunkInstance.ChunkData.ChunkType == ChunkType.Central)
            {
                Vector3 terminalFrontPosition = ResolveEscapeTerminalFrontTarget(heightOffset);
                if (terminalFrontPosition != Vector3.zero)
                {
                    return terminalFrontPosition;
                }
            }

            return GridToChunkCenterWorld(chunkInstance.GridPosition, heightOffset);
        }

        private Vector3 ResolveEscapeTerminalFrontTarget(float heightOffset)
        {
            if (_networkMapManager == null)
            {
                _networkMapManager = FindFirstObjectByType<NetworkMapManager>(FindObjectsInactive.Include);
            }

            if (_networkMapManager == null)
            {
                return Vector3.zero;
            }

            Vector3 terminalFrontPosition = _networkMapManager.GetEscapeActivationNavigationPosition();
            if (terminalFrontPosition == Vector3.zero)
            {
                return Vector3.zero;
            }

            terminalFrontPosition.y += heightOffset;
            return terminalFrontPosition;
        }

        private Vector3 GridToChunkCenterWorld(Vector2Int gridPosition, float heightOffset)
        {
            int chunkSize = _networkMapManager != null ? Mathf.Max(1, _networkMapManager.ChunkSize) : 30;
            float worldX = (gridPosition.x * chunkSize) + (chunkSize * 0.5f);
            float worldZ = (gridPosition.y * chunkSize) + (chunkSize * 0.5f);
            return new Vector3(worldX, heightOffset, worldZ);
        }

        private Quaternion ResolveLookAtPlayerRotation(Vector3 position)
        {
            Vector3 direction = GetPlayerPosition() - position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.01f)
            {
                direction = Vector3.forward;
            }

            return Quaternion.LookRotation(direction.normalized, Vector3.up);
        }

        #endregion

        #region Cleanup

        private void CleanupRuntimeObjects()
        {
            _objectiveGuide?.Hide();
            CleanupLootBox(ref _meleeLootBox);
            CleanupLootBox(ref _rangedLootBox);
            CleanupBot(ref _meleeBot);
            CleanupBot(ref _rangedBot);
            CleanupBot(ref _finalBot);
            CleanupMob();
            CleanupVisionMarker();
            CleanupMarker(ref _cardRoomMarker);
            CleanupMarker(ref _mapRestrictionSafeMarker);
            CleanupMarker(ref _escapeObjectiveMarker);

            if (_mapRestrictionRoutine != null)
            {
                StopCoroutine(_mapRestrictionRoutine);
                _mapRestrictionRoutine = null;
            }
        }

        private void CleanupVisionMarker()
        {
            if (_visionMarker != null)
            {
                Destroy(_visionMarker);
                _visionMarker = null;
            }
        }

        private void CleanupMarker(ref GameObject marker)
        {
            if (marker != null)
            {
                Destroy(marker);
                marker = null;
            }
        }

        private void CleanupLootBox(ref NetworkObject lootBox)
        {
            if (lootBox == null)
            {
                return;
            }

            DespawnOrDestroy(lootBox);
            lootBox = null;
        }

        private void CleanupBot(ref TutorialPlayerBotTarget bot)
        {
            if (bot == null)
            {
                return;
            }

            bot.DespawnOrDestroy();
            bot = null;
        }

        private void CleanupMob()
        {
            if (_cardRewardMob == null)
            {
                return;
            }

            NetworkObject mobObject = _cardRewardMob.GetComponent<NetworkObject>();
            if (mobObject != null)
            {
                DespawnOrDestroy(mobObject);
            }
            else
            {
                Destroy(_cardRewardMob.gameObject);
            }

            _cardRewardMob = null;
        }

        private static void DespawnOrDestroy(NetworkObject networkObject)
        {
            if (networkObject == null)
            {
                return;
            }

            if (networkObject.IsSpawned && InstanceFinder.IsServerStarted)
            {
                InstanceFinder.ServerManager.Despawn(networkObject);
                return;
            }

            Destroy(networkObject.gameObject);
        }

        #endregion
    }
}
