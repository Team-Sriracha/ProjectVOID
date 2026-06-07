using System.Collections.Generic;
using System.Text;
using FishNet;
using FishNet.Object;
using ProjectVoid.Bots.ML;
using Unity.InferenceEngine;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using UnityEngine;

namespace ProjectVoid.Bots.Runtime
{
    /// <summary>
    /// 원본 게임 세션에서 부족한 플레이어 슬롯을 ML 봇으로 채웁니다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BotParticipantManager : MonoBehaviour
    {
        #region Constants

        private const string BOT_PREFAB_RESOURCE_PATH = "Bots/MLBotPlayer";
        private const string BOT_ML_MODEL_RESOURCE_PATH = "ML/BotGameplayPolicy";
        private const string BOT_ML_MODEL_SPEC_RESOURCE_PATH = "ML/BotGameplayPolicySpec";
        private const string DEFAULT_STARTING_WEAPON_ITEM_ID = "Rifle";

        #endregion

        #region Private Fields

        private readonly List<NetworkObject> _spawnedBots = new();
        private NetworkObject _botPrefab;
        private ModelAsset _botModel;
        private string _matchSeed;

        #endregion

        #region Properties

        /// <summary>
        /// 현재 세션에서 살아 있는 매니저 인스턴스입니다.
        /// </summary>
        public static BotParticipantManager Instance { get; private set; }

        /// <summary>
        /// 이 매니저가 생성한 봇 수입니다.
        /// </summary>
        public int SpawnedBotCount => _spawnedBots.Count;

        #endregion

        #region Unity Lifecycle

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            _matchSeed = System.Guid.NewGuid().ToString("N");
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        #endregion

        #region Factory

        /// <summary>
        /// 세션 런타임에서 봇 참가자 매니저를 가져오거나 생성합니다.
        /// </summary>
        /// <returns>생성된 매니저입니다.</returns>
        public static BotParticipantManager GetOrCreate()
        {
            if (Instance != null)
            {
                return Instance;
            }

            GameObject host = NetworkManager.Instance != null
                ? NetworkManager.Instance.gameObject
                : new GameObject("BotParticipantManager");

            BotParticipantManager manager = host.GetComponent<BotParticipantManager>();
            return manager != null ? manager : host.AddComponent<BotParticipantManager>();
        }

        #endregion

        #region Spawn

        /// <summary>
        /// 현재 세션에 필요한 수만큼 봇을 스폰합니다.
        /// </summary>
        /// <param name="desiredBotCount">세션이 확보해야 하는 전체 봇 수입니다.</param>
        /// <returns>이번 호출에서 새로 스폰된 봇 수입니다.</returns>
        public int SpawnBotsUpTo(int desiredBotCount)
        {
            if (!InstanceFinder.IsServerStarted)
            {
                return 0;
            }

            desiredBotCount = Mathf.Max(0, desiredBotCount);
            int spawnCount = desiredBotCount - _spawnedBots.Count;
            if (spawnCount <= 0)
            {
                return 0;
            }

            if (!TryResolveBotPrefab(out NetworkObject prefab))
            {
                Debug.LogError($"[BotParticipantManager] ML 봇 프리팹을 찾지 못했습니다. Resource={BOT_PREFAB_RESOURCE_PATH}");
                return 0;
            }

            int spawned = 0;
            for (int i = 0; i < spawnCount; i++)
            {
                if (TrySpawnSingleBot(prefab, _spawnedBots.Count, out NetworkObject botObject))
                {
                    _spawnedBots.Add(botObject);
                    spawned++;
                }
            }

            return spawned;
        }

        /// <summary>
        /// 생성한 봇들을 모두 디스폰합니다.
        /// </summary>
        public void DespawnAllBots()
        {
            if (!InstanceFinder.IsServerStarted)
            {
                _spawnedBots.Clear();
                return;
            }

            for (int i = _spawnedBots.Count - 1; i >= 0; i--)
            {
                NetworkObject botObject = _spawnedBots[i];
                if (botObject != null && botObject.IsSpawned)
                {
                    InstanceFinder.ServerManager.Despawn(botObject);
                }
            }

            _spawnedBots.Clear();
        }

        private bool TrySpawnSingleBot(NetworkObject prefab, int botIndex, out NetworkObject botObject)
        {
            botObject = null;

            int slotIndex = ResolveNextSlotIndex(botIndex);
            Vector3 spawnPosition = ResolveSpawnPosition(slotIndex);
            Quaternion spawnRotation = ResolveSpawnRotation(slotIndex);

            NetworkObject instance = Instantiate(prefab, spawnPosition, spawnRotation);
            if (instance == null)
            {
                return false;
            }

            BotGuestNameResolver.BuildGuestLikeIdentity(botIndex, _matchSeed, out string displayName, out string guestId);
            instance.name = displayName;

            BotParticipant participant = instance.GetComponent<BotParticipant>();
            if (participant == null)
            {
                participant = instance.gameObject.AddComponent<BotParticipant>();
            }
            participant.Initialize(displayName, guestId, slotIndex);

            ApplyIdentity(instance.gameObject, displayName, guestId);
            BotGameplayMlAgent mlAgent = ConfigureMlAgent(instance.gameObject);
            if (mlAgent == null)
            {
                Destroy(instance.gameObject);
                return false;
            }

            InstanceFinder.ServerManager.Spawn(instance);
            ApplyIdentity(instance.gameObject, displayName, guestId);

            PlayerCombat combat = instance.GetComponent<PlayerCombat>();
            if (GameStateManager.Instance != null && combat != null)
            {
                GameStateManager.Instance.RegisterBotParticipant(combat, displayName);
                GameStateManager.Instance.OnBotPlayerSpawnedAlive(combat, displayName);
            }

            botObject = instance;
            Debug.Log($"[BotParticipantManager] ML 봇 스폰 완료. Name={displayName}, Slot={slotIndex}, Position={spawnPosition}");
            return true;
        }

        #endregion

        #region Configuration

        private BotGameplayMlAgent ConfigureMlAgent(GameObject botObject)
        {
            if (botObject.TryGetComponent(out BotGameplayRulesCommandSource rulesSource))
            {
                rulesSource.SetCommandApplicationEnabled(false);
                rulesSource.enabled = false;
            }

            BehaviorParameters behaviorParameters = EnsureBehaviorParameters(botObject);
            ModelAsset botModel = ResolveBotModel();
            if (botModel == null || !IsBotModelSpecCompatible())
            {
                behaviorParameters.BehaviorType = BehaviorType.InferenceOnly;
                behaviorParameters.Model = null;
                behaviorParameters.enabled = false;
                Debug.LogError($"[BotParticipantManager] ML 봇 모델 또는 스펙을 사용할 수 없습니다. Model={botModel != null}, Resource={BOT_ML_MODEL_RESOURCE_PATH}");
                return null;
            }

            behaviorParameters.enabled = true;
            behaviorParameters.BehaviorName = BotGameplayMlAgent.DEFAULT_BEHAVIOR_NAME;
            behaviorParameters.BehaviorType = BehaviorType.InferenceOnly;
            behaviorParameters.Model = botModel;
            behaviorParameters.TeamId = 0;
            behaviorParameters.BrainParameters.VectorObservationSize = BotGameplayMlAgent.OBSERVATION_SIZE;
            behaviorParameters.BrainParameters.NumStackedVectorObservations = 1;
            behaviorParameters.BrainParameters.ActionSpec = new ActionSpec(
                BotGameplayMlAgent.CONTINUOUS_ACTION_COUNT,
                BotGameplayMlAgent.DiscreteBranchSizes);

            BotGameplayMlAgent mlAgent = botObject.GetComponent<BotGameplayMlAgent>();
            if (mlAgent == null)
            {
                mlAgent = botObject.AddComponent<BotGameplayMlAgent>();
            }
            mlAgent.enabled = true;

            DecisionRequester decisionRequester = botObject.GetComponent<DecisionRequester>();
            if (decisionRequester == null)
            {
                decisionRequester = botObject.AddComponent<DecisionRequester>();
            }
            decisionRequester.enabled = true;
            decisionRequester.DecisionPeriod = 5;
            decisionRequester.DecisionStep = 0;
            decisionRequester.TakeActionsBetweenDecisions = true;

            mlAgent.ConfigureForGameplay(
                null,
                false,
                DEFAULT_STARTING_WEAPON_ITEM_ID,
                true,
                false,
                useRandomStartingWeapon: true,
                includeRangedStartingWeapons: true,
                includeMeleeStartingWeapons: true,
                startingWeaponItemIds: null,
                enableRestrictedZoneRewards: true,
                enableRoomTransitionRewards: true,
                useCombatOnlyRewardTuning: false);
            ConfigureGameplayRuntimeAssists(mlAgent);

            PlayerController playerController = botObject.GetComponent<PlayerController>();
            playerController?.SetServerBotCommandSource(mlAgent);
            return mlAgent;
        }

        private static void ConfigureGameplayRuntimeAssists(BotGameplayMlAgent mlAgent)
        {
            if (mlAgent == null)
            {
                return;
            }

            mlAgent.ConfigureLogicMovementOverride(true);
            mlAgent.ConfigureMapLimitBlockedMoveLogicDetour(true);
            mlAgent.ConfigurePreferredTargetNavigationHint(true);
            mlAgent.ConfigureFullMatchCombatLogicBridge(true);
            mlAgent.ConfigureTargetRelativeCombatAimActions(true);
            mlAgent.ConfigureDashActionAvailability(true);
            mlAgent.ConfigureReloadActionAvailability(true);
            mlAgent.ConfigureSkillActionAvailability(true);
            mlAgent.ConfigureMobCardTrainingRewardTuning(true);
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

        private static BehaviorParameters EnsureBehaviorParameters(GameObject botObject)
        {
            BehaviorParameters behaviorParameters = botObject.GetComponent<BehaviorParameters>();
            return behaviorParameters != null ? behaviorParameters : botObject.AddComponent<BehaviorParameters>();
        }

        private void ApplyIdentity(GameObject botObject, string displayName, string guestId)
        {
            if (botObject.TryGetComponent(out PlayerIdentityRegistrar identityRegistrar))
            {
                identityRegistrar.PlayerDisplayName.Value = displayName;
                identityRegistrar.PlayerGuestId.Value = guestId;
            }

        }

        #endregion

        #region Resource Resolution

        private bool TryResolveBotPrefab(out NetworkObject prefab)
        {
            if (_botPrefab != null)
            {
                prefab = _botPrefab;
                return true;
            }

            GameObject prefabObject = Resources.Load<GameObject>(BOT_PREFAB_RESOURCE_PATH);
            if (prefabObject == null || !prefabObject.TryGetComponent(out _botPrefab))
            {
                prefab = null;
                return false;
            }

            prefab = _botPrefab;
            return true;
        }

        private ModelAsset ResolveBotModel()
        {
            if (_botModel != null)
            {
                return _botModel;
            }

            _botModel = Resources.Load<ModelAsset>(BOT_ML_MODEL_RESOURCE_PATH);
            return _botModel;
        }

        private static bool IsBotModelSpecCompatible()
        {
            TextAsset specAsset = Resources.Load<TextAsset>(BOT_ML_MODEL_SPEC_RESOURCE_PATH);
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

        #endregion

        #region Spawn Point Resolution

        private static int ResolveNextSlotIndex(int botIndex)
        {
            int realPlayerCount = NetworkManager.Instance?.GetSpawnedPlayers()?.Count ?? 0;
            return Mathf.Max(0, realPlayerCount + botIndex);
        }

        private static Vector3 ResolveSpawnPosition(int slotIndex)
        {
            if (NetworkManager.Instance != null &&
                NetworkManager.Instance.NetworkMapManager != null &&
                NetworkManager.Instance.NetworkMapManager.IsReady())
            {
                return NetworkManager.Instance.NetworkMapManager.GetPlayerSpawnPosition(slotIndex);
            }

            return Vector3.zero;
        }

        private static Quaternion ResolveSpawnRotation(int slotIndex)
        {
            if (NetworkManager.Instance != null &&
                NetworkManager.Instance.NetworkMapManager != null &&
                NetworkManager.Instance.NetworkMapManager.IsReady())
            {
                float rotation = NetworkManager.Instance.NetworkMapManager.GetPlayerSpawnRotation(slotIndex);
                return Quaternion.Euler(0f, rotation, 0f);
            }

            return Quaternion.identity;
        }

        #endregion
    }
}
