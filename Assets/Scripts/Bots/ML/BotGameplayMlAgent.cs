using System.Collections.Generic;
using FishNet;
using FishNet.Object;
using ProjectVoid.Bots;
using ProjectVoid.Map;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectVoid.Bots.ML
{
    /// <summary>
    /// 실제 플레이어 프리팹과 게임플레이 시스템을 사용하는 ML-Agents 봇입니다.
    /// 이동은 PlayerController CSP 경로로, 조준/발사는 PlayerAimController와 NetworkedWeapon/Projectile 경로로 처리합니다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerController))]
    [RequireComponent(typeof(PlayerAimController))]
    [RequireComponent(typeof(PlayerCombat))]
    [RequireComponent(typeof(NetworkedWeapon))]
    [RequireComponent(typeof(PlayerInventory))]
    public sealed class BotGameplayMlAgent : Agent, IBotCommandSource
    {
        #region Constants

        public const string DEFAULT_BEHAVIOR_NAME = "BotGameplayPolicy";
        public const int OBSERVATION_SIZE = 170;
        public const int CONTINUOUS_ACTION_COUNT = 5;

        private const string DEFAULT_TEST_GUN_ITEM_ID = "Rifle";
        private const float TARGET_AIM_HEIGHT = 1.2f;
        private const float PROJECTILE_LINE_OF_FIRE_HEIGHT = 1.23f;
        private const float PROJECTILE_LINE_OF_FIRE_SPAWN_DISTANCE = 1.5f;
        private const float PROJECTILE_LINE_OF_FIRE_RADIUS = 0.08f;
        private const float PROJECTILE_LOW_COVER_PROBE_OFFSET = 0.22f;
        private const float MAP_LIMIT_PROBE_DISTANCE = 1.1f;
        private const float MAP_LIMIT_PROBE_RADIUS = 0.08f;
        private const float MAP_LIMIT_PROBE_HEIGHT = 0.55f;
        private const float MAP_LIMIT_BLOCKED_CLEARANCE_THRESHOLD = 0.12f;
        private const float MAP_LIMIT_UNSAFE_MOVE_CLEARANCE_THRESHOLD = 0.03f;
        private const float MAP_LIMIT_OPEN_MOVE_CLEARANCE_THRESHOLD = 0.75f;
        private const float MAP_LIMIT_BLOCKED_MOVE_PENALTY = -0.010f;
        private const float MAP_LIMIT_STALLED_BLOCKED_MOVE_PENALTY = -0.006f;
        private const int MAP_LIMIT_LOGIC_RAW_FALLBACK_BUDGET_PER_EPISODE = 4;
        private const int MAP_LIMIT_LOGIC_MAP_CONSTRAINT_RAW_FALLBACK_BUDGET_PER_EPISODE = 12;
        private const int MAP_LIMIT_AGGRESSIVE_RECOVERY_BUDGET_PER_EPISODE = 80;
        private const int MELEE_EXTREME_FAR_RAW_FALLBACK_BUDGET_PER_EPISODE = 80;
        private const int MELEE_CLOSE_RAW_FALLBACK_BUDGET_PER_EPISODE = 120;
        private const float MAP_LIMIT_PHYSICAL_STALLED_MOVE_PENALTY = -0.012f;
        private const float MAP_LIMIT_PHYSICAL_STALLED_MOVE_DISTANCE_THRESHOLD = 0.045f;
        private const int MAP_LIMIT_PHYSICAL_STALLED_MOVE_GRACE_DECISIONS = 2;
        private const float MAP_LIMIT_LOGIC_DETOUR_MIN_CLEARANCE_GAIN = 0.05f;
        private const float MAP_LIMIT_LOGIC_DETOUR_ALIGNMENT_WEIGHT = 0.25f;
        private const float MAP_LIMIT_OPEN_MOVE_REWARD = 0.003f;
        private const float MAP_LIMIT_BLOCKED_FIRE_PENALTY = -0.020f;
        private const float MAP_LIMIT_BLOCKED_FIRE_HOLD_REWARD = 0.004f;
        private const float MAP_LIMIT_CLEAR_FIRE_REWARD = 0.003f;
        private const float MAP_LIMIT_LINE_OF_FIRE_REPOSITION_REWARD = 0.012f;
        private const float MAP_LIMIT_LINE_OF_FIRE_REPOSITION_PENALTY = -0.008f;
        private const float MAP_LIMIT_REWARD_CAP = 2f;
        private const float MAP_LIMIT_PENALTY_CAP = 4f;
        private const float MAP_CONSTRAINT_REWARD_CAP = 4f;
        private const float MAP_CONSTRAINT_PENALTY_CAP = 40f;
        private const float NAVMESH_ESCAPE_PROBE_DISTANCE = 4.5f;
        private const float NAVMESH_ESCAPE_SAMPLE_DISTANCE = 2.25f;
        private const float NAVMESH_REACHABLE_TARGET_SEARCH_RADIUS = 4.5f;
        private const int NAVMESH_REACHABLE_TARGET_RING_COUNT = 3;
        private const int NAVMESH_REACHABLE_TARGET_DIRECTION_COUNT = 12;
        private const float MAP_LIMIT_SHORT_ESCAPE_PROBE_DISTANCE = 1.15f;
        private const float MAP_LIMIT_SHORT_ESCAPE_SAMPLE_DISTANCE = 0.75f;
        private const float MAP_LIMIT_FORCED_ESCAPE_HOLD_SECONDS = 0.3f;
        private const float MAP_LIMIT_FORCED_ESCAPE_MIN_CLEARANCE = 0.25f;
        private const float LINE_OF_FIRE_REPOSITION_PROBE_DISTANCE = 3.5f;
        private const float LINE_OF_FIRE_REPOSITION_SAMPLE_DISTANCE = 2.25f;
        private const float TARGET_VELOCITY_NORMALIZER = 12f;
        private const float PROJECTILE_SPEED_NORMALIZER = 60f;
        private const float WEAPON_RANGE_NORMALIZER = 35f;
        private const float NAVIGATION_DISTANCE_NORMALIZER = 60f;
        private const float SKILL_DISTANCE_NORMALIZER = 12f;
        private const float SKILL_WIDTH_NORMALIZER = 6f;
        private const float SKILL_DURATION_NORMALIZER = 8f;
        private const float SKILL_DAMAGE_MULTIPLIER_NORMALIZER = 4f;
        private const float AIM_RELEASE_SKILL_AUTO_RELEASE_SECONDS = 0.2f;
        private const float PROJECTILE_THREAT_DISTANCE_NORMALIZER = 25f;
        private const float PROJECTILE_THREAT_TIME_NORMALIZER = 3f;
        private const float SHOTGUN_PROJECTILE_COUNT_NORMALIZER = 10f;
        private const float SHOTGUN_SPREAD_NORMALIZER = 45f;
        private const float LOOT_BOX_MELEE_TOUCH_ATTACK_DISTANCE = 0.45f;
        private const float MIN_AIM_RANGE_ADVANTAGE = 0.5f;
        private const float TARGET_SEARCH_INTERVAL = 0.15f;
        private const float DEFAULT_COMBAT_AIM_SMOOTHING_SPEED = 18f;
        private const float MELEE_COMBAT_STRAFE_WEIGHT = 0f;
        private const float RANGED_COMBAT_NEAR_STRAFE_WEIGHT = 0f;
        private const float RANGED_COMBAT_FAR_STRAFE_WEIGHT = 0f;
        private const float RANGED_COMBAT_BACKSTEP_WEIGHT = 1f;
        private const float RANGED_COMBAT_APPROACH_WEIGHT = 0.55f;
        private const float RANGED_FORCED_RETREAT_ASSIST_DISTANCE = 5.5f;
        private const float RECENT_SELF_DAMAGE_RETREAT_SECONDS = 1.35f;
        private const float RECENT_DAMAGE_RANGED_RETREAT_HEALTH01 = 0.85f;
        private const float RECENT_DAMAGE_RANGED_RETREAT_EXTRA_DISTANCE = 2.25f;
        private const float RECENT_DAMAGE_RANGED_RETREAT_WEIGHT = 1f;
        private const float UNARMED_VISIBLE_TARGET_ESCAPE_DISTANCE = 6f;
        private const float DEFAULT_DASH_MIN_MOVE_MAGNITUDE = 0.2f;
        private const float DEFAULT_DASH_MELEE_APPROACH_DISTANCE = 2.4f;
        private const float DEFAULT_DASH_RANGED_RETREAT_DISTANCE = 4.25f;
        private const float DEFAULT_DASH_WORLD_OBJECTIVE_DISTANCE = 12f;
        private const float DEFAULT_DASH_TARGET_ALIGNMENT = 0.55f;
        private const float DEFAULT_DASH_WORLD_ALIGNMENT = 0.7f;
        private const float LEAD_SHOT_BRIDGE_AIM_REWARD_PER_DECISION = 0.008f;
        private const float LEAD_SHOT_BRIDGE_FIRE_REWARD = 0.3f;
        private const float LEAD_SHOT_BRIDGE_POOR_FIRE_PENALTY = -0.025f;
        private const float LEAD_SHOT_BRIDGE_POOR_AIM_PENALTY_PER_DECISION = -0.005f;
        private const float LEAD_SHOT_BRIDGE_REWARD_ALIGNMENT = 0.65f;
        private const float LEAD_SHOT_BRIDGE_POOR_ALIGNMENT = 0.2f;
        private const float LEAD_SHOT_BRIDGE_REWARD_EPISODE_CAP = 10f;
        private const float LEAD_SHOT_BRIDGE_PENALTY_EPISODE_CAP = 8f;
        private const float STAGE01C3_LEAD_AIM_REWARD_PER_DECISION = 0.014f;
        private const float STAGE01C3_LEAD_FIRE_REWARD = 0.42f;
        private const float STAGE01C3_LEAD_POOR_FIRE_PENALTY = -0.045f;
        private const float STAGE01C3_LEAD_POOR_AIM_PENALTY_PER_DECISION = -0.010f;
        private const float STAGE01C3_LEAD_REWARD_ALIGNMENT = 0.55f;
        private const float STAGE01C3_LEAD_POOR_ALIGNMENT = 0.45f;
        private const float STAGE01C3_LEAD_REWARD_EPISODE_CAP = 16f;
        private const float STAGE01C3_LEAD_PENALTY_EPISODE_CAP = 14f;
        private const float STAGE01D_AIM_POLISH_TARGET_REWARD_PER_DECISION = 0.01f;
        private const float STAGE01D_AIM_POLISH_TARGET_FIRE_REWARD = 0.18f;
        private const float STAGE01D_AIM_POLISH_POOR_FIRE_PENALTY = -0.02f;
        private const float STAGE01D_AIM_POLISH_POOR_AIM_PENALTY_PER_DECISION = -0.006f;
        private const float STAGE01D_AIM_POLISH_REWARD_ALIGNMENT = 0.88f;
        private const float STAGE01D_AIM_POLISH_POOR_ALIGNMENT = 0.70f;
        private const float STAGE01D_AIM_POLISH_REWARD_EPISODE_CAP = 16f;
        private const float STAGE01D_AIM_POLISH_PENALTY_EPISODE_CAP = 10f;
        private const float AMMO_FIRE_PRESSURE_ALIGNMENT = 0.43f;
        private const float AMMO_FIRE_PRESSURE_REWARD = 0.75f;
        private const float AMMO_FIRE_PRESSURE_NO_FIRE_PENALTY = -0.18f;
        private const float AMMO_FIRE_PRESSURE_READY_NO_FIRE_PENALTY = -0.1f;
        private const float AMMO_FIRE_PRESSURE_BAD_AIM_NO_FIRE_PENALTY = -0.04f;
        private const float AMMO_FIRE_PRESSURE_LEAD_FIRE_REWARD = 0.45f;
        private const float AMMO_FIRE_PRESSURE_REWARD_EPISODE_CAP = 40f;
        private const float AMMO_FIRE_PRESSURE_PENALTY_EPISODE_CAP = 14f;
        private const float AMMO_FIRE_PRESSURE_AIM_ASSIST_WEIGHT = 0.85f;
        private const float AMMO_FIRE_PRESSURE_AIM_ASSIST_ALIGNMENT_FLOOR = 0.35f;
        private const float AMMO_LOOT_BOX_DAMAGE_REWARD_SCALE = 0.01f;
        private const float AMMO_LOOT_BOX_OPENED_REWARD = 0.25f;
        private const float AMMO_LOOT_BOX_SUPPLY_OPENED_REWARD = 0.45f;
        private const float AMMO_LOOT_BOX_DEPLETED_OPENED_REWARD = 0.55f;
        private const float AMMO_LOOT_BOX_SUPPLY_REWARD_SCALE = 0.9f;
        private const float AMMO_LOOT_BOX_DEPLETED_DROP_REWARD = 0.04f;
        private const float AMMO_LOOT_BOX_SEARCH_RADIUS = 70f;
        private const float AMMO_LOOT_BOX_OBJECTIVE_REFRESH_SECONDS = 1f;
        private const float AMMO_LOOT_BOX_THRESHOLD = 0.9f;
        private const float AMMO_LOOT_BOX_HAND_APPROACH_REWARD = 0.018f;
        private const float AMMO_LOOT_BOX_HAND_RETREAT_PENALTY = -0.012f;
        private const float AMMO_LOOT_BOX_HAND_APPROACH_ALIGNMENT = 0.35f;
        private const float MELEE_TARGET_APPROACH_REWARD = 0.012f;
        private const float MELEE_TARGET_RETREAT_PENALTY = -0.010f;
        private const float MELEE_TARGET_APPROACH_ALIGNMENT = 0.35f;
        private const float MELEE_TARGET_HIT_REWARD_MULTIPLIER = 2.5f;
        private const float MELEE_DAMAGE_REWARD_MULTIPLIER = 3f;
        private const float MELEE_ALIGNED_FIRE_REWARD_MULTIPLIER = 0.12f;
        private const float MELEE_NO_FIRE_PENALTY_MULTIPLIER = 0.65f;
        private const float MELEE_POOR_FIRE_PENALTY_MULTIPLIER = 1.5f;
        private const float POLICY_ASSIST_MOVE_ALIGNMENT_REWARD = 0.006f;
        private const float POLICY_ASSIST_MOVE_OPPOSITE_PENALTY = -0.006f;
        private const float POLICY_ASSIST_ZERO_MOVE_PENALTY = -0.003f;
        private const float POLICY_USEFUL_SKILL_REQUEST_REWARD = 0.08f;
        private const float POLICY_MISSED_SKILL_REQUEST_PENALTY = -0.035f;
        private const float POLICY_INVALID_SKILL_REQUEST_PENALTY = -0.015f;
        private const float POLICY_VALID_PICKUP_REQUEST_REWARD = 0.01f;
        private const float POLICY_INVALID_PICKUP_REQUEST_PENALTY = -0.01f;
        private const float POLICY_SKILL_REWARD_EPISODE_CAP = 1.5f;
        private const float POLICY_SKILL_PENALTY_EPISODE_CAP = 1.5f;
        private const float AMMO_LOOT_BOX_HAND_DISTANCE_REWARD_MULTIPLIER = 3f;
        private const float AMMO_LOOT_BOX_HAND_DISTANCE_PENALTY_MULTIPLIER = 3f;
        private const float AMMO_LOOT_BOX_HAND_DISTANCE_REWARD_CAP = 8f;
        private const float AMMO_LOOT_BOX_HAND_DISTANCE_PENALTY_CAP = 8f;
        private const float STAGE02_AMMO_RECOVERY_RELAXED_PICKUP_RADIUS = 4f;
        private const float POST_LOOT_WEAPON_RELAXED_PICKUP_RADIUS = 8f;
        private const float STAGE02_AMMO_RECOVERY_NEAR_LOOT_BOX_RADIUS = 18f;
        private const string STAGE02_EQUIPMENT_LOOT_BOX_NAME_TOKEN = "Stage02F_EquipmentLootBox";
        private const float FULL_RULES_DISTANCE_REWARD_MULTIPLIER = 3.0f;
        private const float FULL_RULES_DISTANCE_PENALTY_MULTIPLIER = 7.0f;
        private const float FULL_RULES_SELF_DAMAGE_PENALTY_MULTIPLIER = 0.45f;
        private const float FULL_RULES_DISTANCE_REWARD_EPISODE_CAP = 12f;
        private const float FULL_RULES_DISTANCE_PENALTY_EPISODE_CAP = 30f;
        private const float FULL_RULES_TOO_CLOSE_RETREAT_REWARD = 0.03f;
        private const float FULL_RULES_TOO_CLOSE_ADVANCE_PENALTY = -0.03f;
        private const float FULL_RULES_TOO_CLOSE_STATE_PENALTY = -0.03f;
        private const float FULL_RULES_COMBAT_MOVEMENT_ASSIST_WEIGHT = 0.6f;
        private const float FULL_RULES_COMBAT_AIM_ASSIST_WEIGHT = 0.55f;
        private const float FULL_RULES_COMBAT_AIM_ASSIST_ALIGNMENT_FLOOR = 0.25f;
        private const float FULL_RULES_USEFUL_DASH_REWARD = 0.1f;
        private const float FULL_RULES_WASTED_DASH_PENALTY = -0.025f;
        private const float FULL_RULES_DASH_REWARD_EPISODE_CAP = 1.5f;
        private const float MAP_CONSTRAINT_REWARD_MULTIPLIER = 2.0f;
        private const float MAP_CONSTRAINT_PENALTY_MULTIPLIER = 4.0f;
        private const float MAP_CONSTRAINT_WORLD_OBJECTIVE_REWARD_MULTIPLIER = 1.5f;
        private const float MAP_CONSTRAINT_OPEN_COMBAT_MOVE_REWARD = 0.012f;
        private const float MAP_CONSTRAINT_ZERO_COMBAT_MOVE_PENALTY = -0.018f;
        private const float MAP_CONSTRAINT_BLOCKED_COMBAT_MOVE_EXTRA_PENALTY = -0.020f;
        private const float MAP_CONSTRAINT_CLEAR_LOF_SAFE_MOVE_REWARD = 0.003f;
        private const float MAP_CONSTRAINT_SAFE_REPOSITION_LOF_REWARD = 0.004f;
        private const float MAP_CONSTRAINT_DAMAGE_TRADE_REWARD_SCALE = 0.002f;
        private const float MAP_CONSTRAINT_DAMAGE_TRADE_PENALTY_SCALE = -0.0015f;
        private const float MAP_CONSTRAINT_SAFE_MOVE_CLEARANCE = 0.35f;
        private const float MAP_CONSTRAINT_REPOSITION_PROBE_DISTANCE = 1.35f;
        private const float MAP_CONSTRAINT_DAMAGE_ANCHOR_REWARD_SCALE = 0.006f;
        private const float MAP_CONSTRAINT_HIT_ANCHOR_REWARD = 0.28f;
        private const float MAP_CONSTRAINT_READY_FIRE_ANCHOR_REWARD = 0.16f;
        private const float MAP_CONSTRAINT_DAMAGE_ANCHOR_REWARD_CAP = 12f;
        private const float MAP_CONSTRAINT_FIRE_ANCHOR_REWARD_CAP = 12f;
        private static readonly float[] MAP_LIMIT_LOGIC_DETOUR_ANGLES = { 35f, -35f, 60f, -60f, 90f, -90f, 135f, -135f, 180f };
        private const float STAGE07_FIRE_ALIGNMENT = 0.18f;
        private const float STAGE07_ALIGNED_FIRE_REWARD = 0.85f;
        private const float STAGE07_NO_FIRE_PENALTY = -0.18f;
        private const float STAGE07_READY_NO_FIRE_PENALTY = -0.12f;
        private const float STAGE07_BAD_AIM_NO_FIRE_PENALTY = -0.055f;
        private const float STAGE07_LEAD_FIRE_REWARD = 0.42f;
        private const float STAGE07_FIRE_REWARD_CAP = 42f;
        private const float STAGE07_FIRE_PENALTY_CAP = 24f;
        private const float STAGE07_DISTANCE_REWARD = 0.012f;
        private const float STAGE07_DISTANCE_PENALTY = -0.012f;
        private const float STAGE07_DISTANCE_TOLERANCE = 1.75f;
        private const float STAGE07_DISTANCE_REWARD_MULTIPLIER = 4f;
        private const float STAGE07_DISTANCE_PENALTY_MULTIPLIER = 6f;
        private const float STAGE07_DISTANCE_REWARD_CAP = 16f;
        private const float STAGE07_DISTANCE_PENALTY_CAP = 40f;
        private const float STAGE07_RANGED_RETREAT_REWARD = 0.024f;
        private const float STAGE07_RANGED_ADVANCE_PENALTY = -0.024f;
        private const float STAGE07_RANGED_TOO_CLOSE_STATE_PENALTY = -0.018f;
        private const float STAGE07_RANGED_TOO_CLOSE_ZERO_MOVE_PENALTY_MULTIPLIER = 1.5f;
        private const float STAGE07_MAP_LIMIT_REWARD_CAP = 4f;
        private const float STAGE07_MAP_LIMIT_PENALTY_CAP = 18f;
        private const float STAGE07_MAP_LIMIT_PENALTY_MULTIPLIER = 2.5f;
        private const float STAGE07_WORLD_OBJECTIVE_REWARD_MULTIPLIER = 2.5f;
        private const float STAGE07_WORLD_OBJECTIVE_PATH_REWARD_SCALE = 0.008f;
        private const float STAGE07_WORLD_OBJECTIVE_PATH_REWARD_CAP = 4f;
        private const float STAGE07_LOOT_BOX_DAMAGE_REWARD_SCALE = 0.015f;
        private const float STAGE07_LOOT_BOX_OPENED_REWARD = 1.0f;
        private const float STAGE07_FIRST_WEAPON_PICKUP_REWARD = 1.5f;
        private const float STAGE07_LOOT_BOX_REWARD_CAP = 4f;
        private const float STAGE07_WEAPON_PICKUP_REWARD_CAP = 4f;
        private const float STAGE07_COMPACT_RANGED_DISTANCE_OBSERVATION_MULTIPLIER = 0.36f;
        private const float STAGE07_COMPACT_RANGED_DISTANCE_MIN = 4f;
        private const float STAGE07_COMPACT_RANGED_DISTANCE_MAX = 8f;
        private const float STAGE07_COMPACT_RANGED_DISTANCE_BELOW = 2f;
        private const float STAGE07_COMPACT_RANGED_DISTANCE_ABOVE = 2.25f;
        private const float STAGE07_COMBAT_AIM_ASSIST_WEIGHT = 0.75f;
        private const float STAGE07_COMBAT_AIM_ASSIST_ALIGNMENT_FLOOR = 0.35f;
        private const float MOB_SEARCH_RADIUS = 45f;
        private const float MOB_DAMAGE_REWARD_SCALE = 0.018f;
        private const float MOB_HIT_REWARD = 0.22f;
        private const float MOB_KILL_REWARD = 2.5f;
        private const float CARD_ACQUIRED_REWARD = 0.45f;
        private const float FIRE_BRIDGE_SEMI_AUTO_INTENT_SECONDS = 45f;
        private const float STAGE01_BASIC_AIM_PRESERVE_TARGET_REWARD_PER_DECISION = 0.012f;
        private const float STAGE01_BASIC_AIM_PRESERVE_TARGET_FIRE_REWARD = 0.22f;
        private const float STAGE01_BASIC_AIM_PRESERVE_POOR_FIRE_PENALTY = -0.055f;
        private const float STAGE01_BASIC_AIM_PRESERVE_POOR_AIM_PENALTY_PER_DECISION = -0.012f;
        private const float STAGE01_BASIC_AIM_PRESERVE_REWARD_ALIGNMENT = 0.97f;
        private const float STAGE01_BASIC_AIM_PRESERVE_POOR_ALIGNMENT = 0.88f;
        private const float STAGE01_BASIC_AIM_PRESERVE_REWARD_EPISODE_CAP = 18f;
        private const float STAGE01_BASIC_AIM_PRESERVE_PENALTY_EPISODE_CAP = 16f;
        private const float STAGE01_BASIC_FIRE_PRESERVE_ALIGNMENT = 0.92f;
        private const float STAGE01_BASIC_FIRE_PRESERVE_REWARD = 0.90f;
        private const float STAGE01_BASIC_FIRE_PRESERVE_NO_FIRE_PENALTY = -0.30f;
        private const float STAGE01_BASIC_FIRE_PRESERVE_READY_NO_FIRE_PENALTY = -0.20f;
        private const float STAGE01_BASIC_FIRE_PRESERVE_BAD_AIM_NO_FIRE_PENALTY = -0.09f;
        private const float STAGE01_BASIC_FIRE_PRESERVE_REWARD_EPISODE_CAP = 52f;
        private const float STAGE01_BASIC_FIRE_PRESERVE_PENALTY_EPISODE_CAP = 28f;
        private const float RESTRICTED_ZONE_ESCAPE_DISTANCE_NORMALIZER = 80f;
        private const float RESTRICTED_ZONE_ESCAPE_PROGRESS_REWARD_SCALE = 0.012f;
        private const float RESTRICTED_ZONE_ESCAPE_AWAY_PENALTY_SCALE = 0.008f;
        private const float RESTRICTED_ZONE_ESCAPE_PROGRESS_DEADZONE = 0.15f;
        private const float RESTRICTED_ZONE_ESCAPE_REWARD_CAP = 8f;
        private const float RESTRICTED_ZONE_ESCAPE_PENALTY_CAP = 12f;
        private const float RESTRICTED_ZONE_ESCAPE_MOVE_ALIGNMENT_REWARD = 0.01f;
        private const float RESTRICTED_ZONE_ESCAPE_MOVE_OPPOSITE_PENALTY = -0.012f;
        private const float RESTRICTED_ZONE_SAFE_MARGIN_DISTANCE = 4f;
        private const float RESTRICTED_ZONE_ESCAPE_SEARCH_RADIUS = 80f;
        private const float RESTRICTED_ZONE_PROBE_DISTANCE = 3f;
        private const float RESTRICTED_ZONE_WARNING_ENTRY_PENALTY = -0.0015f;
        private const float RESTRICTED_ZONE_DEPLETED_ENTRY_PENALTY = -0.018f;
        private const float RESTRICTED_ZONE_SAFE_MOVE_REWARD = 0.004f;
        private const float RESTRICTED_ZONE_AVOIDANCE_REWARD_CAP = 4f;
        private const float RESTRICTED_ZONE_AVOIDANCE_PENALTY_CAP = 10f;
        private const int RESTRICTED_ZONE_ESCAPE_RING_COUNT = 4;
        private const int RESTRICTED_ZONE_ESCAPE_DIRECTION_SAMPLES = 24;
        private const int CONTINUOUS_MOVE_X = 0;
        private const int CONTINUOUS_MOVE_Z = 1;
        private const int CONTINUOUS_AIM_X = 2;
        private const int CONTINUOUS_AIM_Z = 3;
        private const int CONTINUOUS_BALLISTIC_CHARGE = 4;
        private const int DISCRETE_FIRE = 0;
        private const int DISCRETE_DASH = 1;
        private const int DISCRETE_RELOAD = 2;
        private const int DISCRETE_AIM = 3;
        private const int DISCRETE_SKILL = 4;
        private const int DISCRETE_OBJECTIVE = 5;
        private const int DISCRETE_CARD_SELECTION = 6;
        private const int DISCRETE_PICKUP = 7;
        private const int DISCRETE_DROP_WEAPON = 8;
        private const int CARD_SELECTION_NONE = 0;
        private const int CARD_SELECTION_SLOT_COUNT = 3;
        private const int CARD_SELECTION_BRANCH_SIZE = CARD_SELECTION_SLOT_COUNT + 1;

        private static readonly int[] DISCRETE_BRANCH_SIZES = { 2, 2, 2, 2, 2, 10, CARD_SELECTION_BRANCH_SIZE, 2, 2 };
        private static readonly BotPolicyObjectiveIntent[] OBSERVED_OBJECTIVE_INTENTS =
        {
            BotPolicyObjectiveIntent.CombatTarget,
            BotPolicyObjectiveIntent.Exploration,
            BotPolicyObjectiveIntent.LootBox,
            BotPolicyObjectiveIntent.WeaponItem,
            BotPolicyObjectiveIntent.ArmorItem,
            BotPolicyObjectiveIntent.ConsumableItem,
            BotPolicyObjectiveIntent.Mob,
            BotPolicyObjectiveIntent.RoomTransition,
            BotPolicyObjectiveIntent.RestrictedZoneEscape
        };

        #endregion

        #region Nested Types

        private enum FireReadinessBlockReason
        {
            None,
            MissingContext,
            Reloading,
            Cooldown,
            NoAmmo,
            OutOfRange,
            LineOfSightBlocked
        }

        private enum BotPolicyObjectiveIntent
        {
            Auto = -1,
            None = BotCommandFrame.OBJECTIVE_INTENT_NONE,
            CombatTarget = BotCommandFrame.OBJECTIVE_INTENT_COMBAT_TARGET,
            Exploration = BotCommandFrame.OBJECTIVE_INTENT_EXPLORATION,
            LootBox = BotCommandFrame.OBJECTIVE_INTENT_LOOT_BOX,
            WeaponItem = BotCommandFrame.OBJECTIVE_INTENT_WEAPON_ITEM,
            ArmorItem = BotCommandFrame.OBJECTIVE_INTENT_ARMOR_ITEM,
            ConsumableItem = BotCommandFrame.OBJECTIVE_INTENT_CONSUMABLE_ITEM,
            Mob = BotCommandFrame.OBJECTIVE_INTENT_MOB,
            RoomTransition = BotCommandFrame.OBJECTIVE_INTENT_ROOM_TRANSITION,
            RestrictedZoneEscape = BotCommandFrame.OBJECTIVE_INTENT_RESTRICTED_ZONE_ESCAPE
        }

        #endregion

        #region Serialized Fields

        [Header("대상 / 장비")]
        [SerializeField] private PlayerCombat _preferredTargetCombat;
        [SerializeField] private string _testGunItemId = DEFAULT_TEST_GUN_ITEM_ID;
        [SerializeField] private bool _grantInfiniteAmmo;
        [SerializeField] private bool _useActualVisionOnly = true;

        [Tooltip("전투 중 가까운 후보가 순간적으로 바뀌어도 같은 표적을 유지하는 시간입니다.")]
        [SerializeField] [Min(0f)] private float _visibleTargetStickinessSeconds = 1.25f;

        [Tooltip("현재 표적보다 새 후보가 이 거리 이상 가까워야 표적을 전환합니다.")]
        [SerializeField] [Min(0f)] private float _visibleTargetSwitchDistanceAdvantage = 2.25f;

        [Tooltip("단일 전투 커리큘럼에서 명중/피해 보상을 강화하고 이동/탐색 보상을 낮춰 전투 성과를 우선 학습합니다.")]
        [SerializeField] private bool _useCombatOnlyRewardTuning;

        [Header("Heuristic Teacher")]
        [Tooltip("HeuristicOnly/DemonstrationRecorder 모드에서 ML 액션을 대신 채울 규칙 기반 명령 소스입니다. 비어 있으면 내장 Heuristic을 사용합니다.")]
        [SerializeField] private MonoBehaviour _heuristicTeacherCommandSourceBehaviour;

        [Tooltip("비교 실험용입니다. 활성화하면 LootBox를 열지 않고 에피소드 시작 시 근접/원거리 무기 후보 중 하나를 랜덤으로 지급합니다.")]
        [SerializeField] private bool _useRandomStartingWeapon;

        [Tooltip("랜덤 시작 무기 후보에 GunData 기반 원거리 무기를 포함합니다.")]
        [SerializeField] private bool _includeRangedStartingWeapons = true;

        [Tooltip("랜덤 시작 무기 후보에 MeleeWeaponData 기반 근접 무기를 포함합니다.")]
        [SerializeField] private bool _includeMeleeStartingWeapons = true;

        [Tooltip("비어 있지 않으면 이 ItemID 목록만 랜덤 시작 무기 후보로 사용합니다. 비어 있으면 LootBox 드랍 가능 무기 전체를 사용합니다.")]
        [SerializeField] private string[] _startingWeaponItemIds;

        [Header("학습 에피소드")]
        [SerializeField] private bool _resetActorsOnEpisodeBegin = true;
        [SerializeField] private float _damageRewardScale = 0.006f;

        [Tooltip("상대에게 실제 유효 피해가 들어간 Decision마다 추가로 주는 명중 보상입니다.")]
        [SerializeField] private float _targetHitReward = 0.35f;

        [SerializeField] private float _selfDamagePenaltyScale = 0.025f;
        [SerializeField] private float _visibleTargetRewardPerDecision = 0.002f;
        [SerializeField] private float _idlePenaltyPerDecision = -0.001f;

        [Tooltip("현재 시야/최근 공격과 연결되지 않은 HP 감소는 보상으로 인정하지 않는 시간 창입니다.")]
        [SerializeField] [Min(0.1f)] private float _targetDamageCreditWindowSeconds = 2.5f;

        [Tooltip("제한구역 보상을 적용합니다. 중앙 단일방 전투 학습에서는 Bootstrap에서 비활성화합니다.")]
        [SerializeField] private bool _enableRestrictedZoneRewards = true;

        [Tooltip("시야 유지 보상의 에피소드당 최대 누적값입니다.")]
        [SerializeField] [Min(0f)] private float _visibleTargetRewardEpisodeCap = 0.5f;

        [Header("스킬 보상")]
        [Tooltip("근접무기 스킬 발동, 반사, 스킬 히트에 대한 학습 보상을 적용합니다.")]
        [SerializeField] private bool _rewardMeleeSkillUsage = true;

        [Tooltip("스킬을 쓰기 좋은 상황에서 스킬 발동이 수락되었을 때 적용할 보상입니다. 실제 적중/반사 보상과 별도로 발동 타이밍을 학습시키는 약한 신호입니다.")]
        [SerializeField] private float _usefulSkillActivationReward = 0.06f;

        [Tooltip("스킬을 쓸 대상이나 위협이 없는데 발동이 수락되었을 때 주는 패널티입니다.")]
        [SerializeField] private float _wastedSkillActivationPenalty = -0.02f;

        [Tooltip("발사체 반사에 성공했을 때 반사 1회당 주는 보상입니다.")]
        [SerializeField] private float _projectileReflectReward = 0.2f;

        [Tooltip("스킬 히트가 유효 대상에게 적중했을 때 히트 1회당 주는 추가 보상입니다.")]
        [SerializeField] private float _skillHitReward = 1.0f;

        [Tooltip("스킬 히트 데미지 1당 주는 추가 보상입니다.")]
        [SerializeField] private float _skillDamageRewardScale = 0.04f;

        [Tooltip("반사한 발사체가 상대 플레이어에게 실제 피해를 줬을 때 1회당 주는 큰 보상입니다.")]
        [SerializeField] private float _reflectedProjectileHitReward = 5f;

        [Tooltip("반사 발사체가 상대 플레이어에게 준 실제 피해 1당 주는 추가 보상입니다.")]
        [SerializeField] private float _reflectedProjectileDamageRewardScale = 0.08f;

        [Tooltip("반사 스킬 관측에서 위협 발사체를 찾을 최대 거리입니다.")]
        [SerializeField] [Min(1f)] private float _incomingProjectileThreatSearchRadius = 25f;

        [Tooltip("이 시간 안에 도달할 것으로 보이는 발사체가 있을 때 반사 스킬 사용을 유효한 상황으로 봅니다.")]
        [SerializeField] [Min(0.1f)] private float _usefulReflectThreatTimeSeconds = 2.5f;

        [Tooltip("발사체가 자신을 향해 오는 것으로 인정할 최소 접근 내적입니다.")]
        [SerializeField] [Range(0f, 1f)] private float _incomingProjectileMinApproachDot = 0.35f;

        [Header("전투 조준 / 거리 보상")]
        [Tooltip("실제 명중 전에도 정책 조준이 타겟 방향에 가까워지는 행동에 보상을 줍니다. 조준 방향을 보정하지 않고 raw policy aim만 평가합니다.")]
        [SerializeField] private bool _rewardTargetAimAlignment = true;

        [Tooltip("리드샷을 주 조준 기준으로 쓰는 상황에서도 직접 타겟 방향 정렬을 별도 보상합니다. Stage01D 조준 polish 학습 전용이며 조준 방향을 보정하지 않습니다.")]
        [SerializeField] private bool _rewardDirectTargetAimDuringLeadShot;

        [Tooltip("타겟 방향 정렬이 좋을 때 Decision마다 주는 보상입니다.")]
        [SerializeField] private float _targetAimRewardPerDecision = 0.0025f;

        [Tooltip("타겟 방향 정렬이 좋은 상태에서 발사했을 때 추가로 주는 보상입니다.")]
        [SerializeField] private float _targetAimFireReward = 0.12f;

        [Tooltip("타겟 방향과 크게 어긋난 상태에서 발사했을 때 주는 패널티입니다.")]
        [SerializeField] private float _poorTargetAimFirePenalty = -0.01f;

        [Tooltip("타겟이 보이고 조준 중인데 타겟 방향과 크게 어긋나 있을 때 Decision마다 주는 패널티입니다.")]
        [SerializeField] private float _poorTargetAimPenaltyPerDecision = -0.003f;

        [Tooltip("타겟 조준 보상을 받을 최소 정렬 내적입니다.")]
        [SerializeField] [Range(-1f, 1f)] private float _targetAimRewardAlignment = 0.65f;

        [Tooltip("타겟 조준 발사 패널티를 받을 최대 정렬 내적입니다.")]
        [SerializeField] [Range(-1f, 1f)] private float _poorTargetAimPenaltyAlignment = 0.25f;

        [Tooltip("타겟 조준 오정렬 패널티의 에피소드당 최대 누적 절대값입니다.")]
        [SerializeField] [Min(0f)] private float _targetAimPenaltyEpisodeCap = 4f;

        [Header("재장전 정책")]
        [Tooltip("적이 보일 때 재장전을 허용할 탄창 잔량 비율입니다.")]
        [SerializeField] [Range(0f, 1f)] private float _combatReloadMagazineThreshold01 = 0.2f;

        [Tooltip("적이 보이지 않을 때 재장전을 허용할 탄창 잔량 비율입니다.")]
        [SerializeField] [Range(0f, 1f)] private float _safeReloadMagazineThreshold01 = 0.45f;

        [Tooltip("재장전을 허용하기 위해 비어 있어야 하는 최소 탄 수입니다. 탄창이 매우 작은 무기는 자동으로 낮아집니다.")]
        [SerializeField] [Min(1)] private int _reloadMinMissingAmmo = 2;

        [Tooltip("재장전을 허용하기 위해 비어 있어야 하는 최소 탄창 비율입니다.")]
        [SerializeField] [Range(0f, 1f)] private float _reloadMinMissingAmmoRatio = 0.25f;

        [Tooltip("탄속 무기의 리드샷 방향에 정책 조준이 가까울 때 보상을 줍니다.")]
        [SerializeField] private bool _rewardLeadShotAim = true;

        [Tooltip("리드샷 방향 정렬이 좋을 때 Decision마다 주는 보상입니다.")]
        [SerializeField] private float _leadShotAimRewardPerDecision = 0.003f;

        [Tooltip("리드샷 방향 정렬이 좋은 상태에서 발사했을 때 추가로 주는 보상입니다.")]
        [SerializeField] private float _leadShotFireReward = 0.12f;

        [Tooltip("리드샷 방향과 크게 어긋난 상태에서 발사했을 때 주는 패널티입니다.")]
        [SerializeField] private float _poorLeadShotFirePenalty = -0.012f;

        [Tooltip("리드샷 조준 중인데 리드샷 방향과 크게 어긋나 있을 때 Decision마다 주는 패널티입니다.")]
        [SerializeField] private float _poorLeadShotAimPenaltyPerDecision = -0.0035f;

        [Tooltip("리드샷 보상을 받을 최소 정렬 내적입니다.")]
        [SerializeField] [Range(-1f, 1f)] private float _leadShotRewardAlignment = 0.72f;

        [Tooltip("발사 패널티를 받을 최대 정렬 내적입니다.")]
        [SerializeField] [Range(-1f, 1f)] private float _poorLeadShotPenaltyAlignment = 0.25f;

        [Tooltip("리드샷 조준 오정렬 패널티의 에피소드당 최대 누적 절대값입니다.")]
        [SerializeField] [Min(0f)] private float _leadShotAimPenaltyEpisodeCap = 4f;

        [Header("전투 전용 단계 보상 보정")]
        [Tooltip("전투 전용 단계에서 피해 비례 보상에 곱할 배율입니다.")]
        [SerializeField] [Min(0f)] private float _combatOnlyDamageRewardScaleMultiplier = 2.5f;

        [Tooltip("전투 전용 단계에서 명중 고정 보상에 곱할 배율입니다.")]
        [SerializeField] [Min(0f)] private float _combatOnlyTargetHitRewardMultiplier = 4f;

        [Tooltip("전투 전용 단계에서 피격 패널티에 곱할 배율입니다. 초반에는 공격 경험을 막지 않도록 낮게 유지합니다.")]
        [SerializeField] [Min(0f)] private float _combatOnlySelfDamagePenaltyMultiplier = 0.35f;

        [Tooltip("전투 전용 단계에서 조준/리드샷 보상에 곱할 배율입니다.")]
        [SerializeField] [Min(0f)] private float _combatOnlyAimRewardMultiplier = 1.5f;

        [Tooltip("전투 전용 단계에서 유효 발사 보상에 곱할 배율입니다.")]
        [SerializeField] [Min(0f)] private float _combatOnlyFireRewardMultiplier = 5.5f;

        [Tooltip("전투 전용 단계에서 발사하지 않은 패널티에 곱할 배율입니다.")]
        [SerializeField] [Min(0f)] private float _combatOnlyNoFirePenaltyMultiplier = 2.75f;

        [Tooltip("전투 전용 단계에서 상대 경로 접근 보상/패널티에 곱할 배율입니다.")]
        [SerializeField] [Min(0f)] private float _combatOnlyTargetPathRewardMultiplier = 0.25f;

        [Tooltip("전투 전용 단계에서 월드 목적지 접근 보상/패널티에 곱할 배율입니다.")]
        [SerializeField] [Min(0f)] private float _combatOnlyWorldObjectiveRewardMultiplier = 0f;

        [Tooltip("전투 전용 단계에서 무기 거리대 보상에 곱할 배율입니다.")]
        [SerializeField] [Min(0f)] private float _combatOnlyWeaponDistanceRewardMultiplier = 1f;

        [Tooltip("전투 전용 단계에서 무기 거리대 이탈 패널티에 곱할 배율입니다.")]
        [SerializeField] [Min(0f)] private float _combatOnlyWeaponDistancePenaltyMultiplier = 1.5f;

        [Tooltip("유효 사격 기회에서 발사/미발사 판단을 별도 보상으로 평가합니다.")]
        [SerializeField] private bool _rewardFireOpportunity = true;

        [Tooltip("사거리, 쿨다운, 조준 정렬이 모두 유효한 상태에서 발사했을 때 주는 보상입니다.")]
        [SerializeField] private float _alignedFireOpportunityReward = 0.45f;

        [Tooltip("사거리, 쿨다운, 조준 정렬이 모두 유효한 상태에서 발사하지 않았을 때 주는 패널티입니다.")]
        [SerializeField] private float _alignedNoFireOpportunityPenalty = -0.12f;

        [Tooltip("사거리와 쿨다운은 유효하고 조준이 최소한 상대 방향을 향하는데도 발사하지 않았을 때 주는 압박 패널티입니다.")]
        [SerializeField] private float _combatReadyNoFirePressurePenalty = -0.06f;

        [Tooltip("사거리와 쿨다운은 유효하지만 조준이 나쁜 상태에서 발사도 하지 않을 때 주는 약한 압박 패널티입니다.")]
        [SerializeField] private float _combatReadyBadAimNoFirePressurePenalty = -0.025f;

        [Tooltip("타겟이 보이지만 조준이 크게 어긋난 상태에서 발사했을 때 주는 패널티입니다.")]
        [SerializeField] private float _poorFireOpportunityPenalty = -0.025f;

        [Tooltip("쿨다운, 재장전, 탄약, 사거리 문제로 실제 유효 발사가 어려운 상태에서 발사 요청을 냈을 때 주는 패널티입니다.")]
        [SerializeField] private float _invalidFireRequestPenalty = -0.004f;

        [Tooltip("재장전 중 발사 요청을 냈을 때 주는 추가 패널티입니다. 재장전 도중에는 발사 입력을 억제하도록 학습시킵니다.")]
        [SerializeField] private float _reloadFireRequestPenalty = -0.02f;

        [Tooltip("재장전 중 발사 요청 패널티의 에피소드당 최대 누적 절대값입니다.")]
        [SerializeField] [Min(0f)] private float _reloadFireRequestPenaltyEpisodeCap = 1.2f;

        [Tooltip("탄창이 충분한데 reload branch를 누른 경우의 패널티입니다.")]
        [SerializeField] private float _invalidReloadRequestPenalty = -0.006f;

        [Tooltip("무효 reload 요청 패널티의 에피소드당 최대 누적 절대값입니다.")]
        [SerializeField] [Min(0f)] private float _invalidReloadRequestPenaltyEpisodeCap = 2f;

        [Tooltip("유효 사격 기회로 인정할 최소 조준 정렬 내적입니다.")]
        [SerializeField] [Range(-1f, 1f)] private float _fireOpportunityAlignment = 0.72f;

        [Tooltip("부정확 발사로 인정할 최대 조준 정렬 내적입니다.")]
        [SerializeField] [Range(-1f, 1f)] private float _poorFireOpportunityAlignment = 0.25f;

        [Tooltip("사격 기회 보상의 에피소드당 최대 누적값입니다.")]
        [SerializeField] [Min(0f)] private float _fireOpportunityRewardEpisodeCap = 25f;

        [Tooltip("사격 기회 패널티가 에피소드 보상을 지배하지 않도록 에피소드당 최대 누적 절대값을 제한합니다.")]
        [SerializeField] [Min(0f)] private float _fireOpportunityPenaltyEpisodeCap = 10f;

        [Tooltip("단발/비자동 무기에서 쿨다운 중 발생한 ML 발사 의도를 잠시 보관해, 쿨다운 해제 직후 실제 FirePressed로 변환할 시간입니다.")]
        [SerializeField] [Min(0f)] private float _semiAutoFireIntentBufferSeconds = 12f;

        [Tooltip("연사 무기에서 쿨다운 중 발생한 ML 발사 의도를 잠시 보관해, 다음 발사 가능 틱까지 FireHeld를 유지할 시간입니다.")]
        [SerializeField] [Min(0f)] private float _fullAutoFireIntentBufferSeconds = 12f;

        [Tooltip("무기별 유리 거리대에 머무는 행동에 보상/패널티를 줍니다.")]
        [SerializeField] private bool _rewardWeaponCombatDistance = true;

        [Tooltip("무기별 선호 거리대 안에 있을 때 Decision마다 주는 보상입니다.")]
        [SerializeField] private float _weaponDistanceRewardPerDecision = 0.006f;

        [Tooltip("무기별 선호 거리대에서 벗어났을 때 Decision마다 주는 패널티입니다.")]
        [SerializeField] private float _weaponDistancePenaltyPerDecision = -0.004f;

        [Tooltip("선호 거리대 주변에서 보상/패널티를 적용하지 않는 허용 폭입니다.")]
        [SerializeField] [Min(0f)] private float _weaponDistanceTolerance = 1.25f;

        [Tooltip("원거리 무기가 선호 거리보다 너무 가까울 때 이탈 이동을 보상하고 접근 이동을 패널티로 평가합니다.")]
        [SerializeField] private bool _rewardRangedTooCloseMovementCorrection;

        [Tooltip("현재 커리큘럼 단계에서 Dash action branch를 선택 가능하게 할지 여부입니다.")]
        [SerializeField] private bool _allowDashAction = true;

        [Tooltip("현재 커리큘럼 단계에서 Reload action branch를 선택 가능하게 할지 여부입니다.")]
        [SerializeField] private bool _allowReloadAction = true;

        [Tooltip("현재 커리큘럼 단계에서 Skill action branch를 선택 가능하게 할지 여부입니다.")]
        [SerializeField] private bool _allowSkillAction = true;

        [Tooltip("정책 이동에 무기별 선호 거리 유지 방향을 섞어, 통합 단계에서 과근접 전투 붕괴를 줄입니다.")]
        [SerializeField] private bool _useCombatMovementAssist;

        [Tooltip("정책 이동과 거리 유지 보조 이동을 섞는 비율입니다.")]
        [SerializeField] [Range(0f, 1f)] private float _combatMovementAssistWeight;

        [Tooltip("활성화하면 이동만 NavMesh/전투 거리 로직으로 결정하고, 조준/발사/스킬/카드/픽업은 ML 정책 출력을 유지합니다.")]
        [SerializeField] private bool _useLogicMovementOverride = true;

        [Tooltip("발사 가능한 조준 상황에서 정책이 fire branch를 놓칠 때 안전 발사 보조를 적용합니다.")]
        [SerializeField] private bool _useCombatReadyFireAssist;

        [Tooltip("안전 발사 보조를 허용할 최소 조준 정렬 내적입니다.")]
        [SerializeField] [Range(-1f, 1f)] private float _combatReadyFireAssistAlignment = 0.45f;

        [Tooltip("Stage07 실내 재교전에서는 일반 원거리 선호 거리보다 좁은 방 기준 거리대를 사용합니다.")]
        [SerializeField] private bool _useCompactRangedCombatDistanceBand;

        [Tooltip("Stage07 재교전에서 정책 조준이 흔들릴 때 리드샷/타겟 방향으로 명령 조준을 보강합니다.")]
        [SerializeField] private bool _useCombatAimAssist;

        [Tooltip("정책 조준과 전투 보조 조준을 섞는 비율입니다.")]
        [SerializeField] [Range(0f, 1f)] private float _combatAimAssistWeight;

        [Tooltip("명령 조준 보강을 강하게 적용할 최소 정렬 내적입니다.")]
        [SerializeField] [Range(-1f, 1f)] private float _combatAimAssistAlignmentFloor = 0.35f;

        [Tooltip("원거리 무기가 너무 가까운 상대에게서 물러나는 이동을 선택했을 때 Decision마다 주는 보상입니다.")]
        [SerializeField] private float _rangedTooCloseRetreatRewardPerDecision = 0.004f;

        [Tooltip("원거리 무기가 너무 가까운 상대에게 더 접근하는 이동을 선택했을 때 Decision마다 주는 패널티입니다.")]
        [SerializeField] private float _rangedTooCloseAdvancePenaltyPerDecision = -0.004f;

        [Tooltip("원거리 무기 선호 거리보다 가까운 상태 자체에 Decision마다 주는 패널티입니다.")]
        [SerializeField] private float _rangedTooCloseStatePenaltyPerDecision = -0.004f;

        [Tooltip("원거리 무기 과근접 상황에서 이동 입력이 거의 없을 때 접근 패널티에 곱할 배율입니다.")]
        [SerializeField] [Min(0f)] private float _rangedTooCloseZeroMovePenaltyMultiplier = 0.5f;

        [Tooltip("너무 가까운 원거리 전투에서 이탈/접근 이동으로 인정할 방향 정렬 기준입니다.")]
        [SerializeField] [Range(-1f, 1f)] private float _rangedTooCloseMovementAlignment = 0.35f;

        [Header("ML 정책 순도")]
        [Tooltip("활성화하면 기존 규칙 기반 전투 보조가 정책 명령을 덮어쓸 수 있습니다. 기본값은 비활성으로 두어 조준/거리/발사/스킬 선택을 ML 정책이 직접 학습하게 합니다.")]
        [SerializeField] private bool _enableLegacyPolicyCommandAssists;

        [Tooltip("통합 전투 검증에서 ML 정책이 전투 입력을 놓치는 구간만 조준/발사/거리 유지 로직으로 보정합니다.")]
        [SerializeField] private bool _useFullMatchCombatLogicBridge;

        [Tooltip("활성화하면 NavMesh 다음 코너 방향이 정책 이동 명령을 직접 보정합니다. 기본값은 비활성으로 두어 경로 선택을 관측/보상으로 학습하게 합니다.")]
        [SerializeField] private bool _enableLegacyPolicyNavigationAssists;

        [Tooltip("활성화하면 정책 ObjectiveIntent 없이 기존 우선순위 코드가 월드 목적지를 자동 선택합니다. 기본값은 비활성으로 두어 목표 선택을 ML 정책 branch가 직접 학습하게 합니다.")]
        [SerializeField] private bool _enableLegacyPolicyWorldObjectiveAssists;

        [Tooltip("활성화하면 주변 유용 아이템을 정책 입력 없이 자동 회수합니다. 기본값은 비활성으로 두어 pickup branch가 회수 타이밍을 직접 학습하게 합니다.")]
        [SerializeField] private bool _enableLegacyPolicyPickupAssists;

        [Tooltip("활성화하면 발사/재장전/대시/스킬 discrete action을 규칙 기반 마스크로 제한합니다. 기본값은 비활성으로 두어 정책이 무효 입력도 보상/패널티로 직접 학습하게 합니다.")]
        [SerializeField] private bool _enablePolicyActionMasks;

        [Tooltip("활성화하면 조준 불량, 탄약 고갈, 재장전 중 발사 같은 입력을 코드가 억제하거나 드랍을 강제합니다. 기본값은 비활성으로 두어 정책이 입력 결과를 보상으로 학습하게 합니다.")]
        [SerializeField] private bool _enableLegacyPolicyInputSafetyGates;

        [Tooltip("활성화하면 스킬 입력과 일반 공격 입력이 동시에 들어올 때 코드가 일반 공격을 끕니다. 기본값은 비활성으로 두어 공격 채널 조합도 정책이 직접 학습하게 합니다.")]
        [SerializeField] private bool _enableLegacyAttackChannelArbitration;

        [Tooltip("활성화하면 짧은 fire branch 선택을 코드가 일정 시간 보관해 자동 클릭/홀드로 변환합니다. 기본값은 비활성으로 두어 발사 타이밍도 ML 정책이 직접 학습하게 합니다.")]
        [SerializeField] private bool _enableLegacyFireIntentBuffers;

        [Tooltip("활성화하면 semi-auto fire branch 유지 상태를 쿨다운마다 자동 press pulse로 변환합니다. 기본값은 비활성으로 두어 단발 발사 타이밍을 ML 정책이 직접 학습하게 합니다.")]
        [SerializeField] private bool _enableLegacyFireInputAdapters;

        [Tooltip("활성화하면 스킬 branch를 코드가 자동 재입력/자동 release로 보정합니다. 기본값은 비활성으로 두어 스킬 press/hold/release 타이밍도 ML 정책이 직접 학습하게 합니다.")]
        [SerializeField] private bool _enableLegacySkillInputAdapters;

        [Tooltip("리드샷 조준 보상의 에피소드당 최대 누적값입니다.")]
        [SerializeField] [Min(0f)] private float _leadShotAimRewardEpisodeCap = 3f;

        [Tooltip("타겟 조준 정렬 보상의 에피소드당 최대 누적값입니다.")]
        [SerializeField] [Min(0f)] private float _targetAimRewardEpisodeCap = 4f;

        [Tooltip("무기 거리 유지 보상의 에피소드당 최대 누적값입니다.")]
        [SerializeField] [Min(0f)] private float _weaponDistanceRewardEpisodeCap = 3f;

        [Tooltip("무기 거리대 이탈 패널티가 조준/발사 학습을 압도하지 않도록 에피소드당 최대 누적 절대값을 제한합니다.")]
        [SerializeField] [Min(0f)] private float _weaponDistancePenaltyEpisodeCap = 3f;

        [Header("대시 학습")]
        [Tooltip("근접 접근, 원거리 과근접 이탈, 장거리 탐색에서 대시를 유용하게 쓰는 행동을 보상합니다.")]
        [SerializeField] private bool _rewardTacticalDashUsage = true;

        [Tooltip("상황에 맞는 대시 1회당 주는 보상입니다.")]
        [SerializeField] private float _usefulDashReward = 0.04f;

        [Tooltip("목표 없이 누르거나 정렬되지 않은 대시에 주는 패널티입니다.")]
        [SerializeField] private float _wastedDashPenalty = -0.01f;

        [Tooltip("대시 보상의 에피소드당 최대 누적값입니다.")]
        [SerializeField] [Min(0f)] private float _dashRewardEpisodeCap = 0.8f;

        [Tooltip("대시 보상/패널티를 평가할 최소 이동 명령 크기입니다.")]
        [SerializeField] [Range(0f, 1f)] private float _dashMinMoveMagnitude = DEFAULT_DASH_MIN_MOVE_MAGNITUDE;

        [Tooltip("근접 무기가 이 거리보다 멀리서 접근 대시를 하면 유용한 대시로 봅니다.")]
        [SerializeField] [Min(0f)] private float _dashMeleeApproachDistance = DEFAULT_DASH_MELEE_APPROACH_DISTANCE;

        [Tooltip("원거리 무기가 이 거리보다 가까운 상대에게서 이탈 대시를 하면 유용한 대시로 봅니다.")]
        [SerializeField] [Min(0f)] private float _dashRangedRetreatDistance = DEFAULT_DASH_RANGED_RETREAT_DISTANCE;

        [Tooltip("상대가 보이지 않고 월드 목적지가 이 거리보다 멀 때 이동 대시를 유용한 대시로 봅니다.")]
        [SerializeField] [Min(0f)] private float _dashWorldObjectiveDistance = DEFAULT_DASH_WORLD_OBJECTIVE_DISTANCE;

        [Tooltip("전투 대시 방향이 의도 방향과 이 내적 이상으로 정렬되어야 유용한 대시로 봅니다.")]
        [SerializeField] [Range(-1f, 1f)] private float _dashTargetAlignment = DEFAULT_DASH_TARGET_ALIGNMENT;

        [Tooltip("월드 목적지 대시 방향이 목적지 방향과 이 내적 이상으로 정렬되어야 유용한 대시로 봅니다.")]
        [SerializeField] [Range(-1f, 1f)] private float _dashWorldAlignment = DEFAULT_DASH_WORLD_ALIGNMENT;

        [Header("탐색 보상")]
        [Tooltip("타겟을 처음 실제 시야에 넣었을 때 주는 보상입니다. 상대 위치를 직접 알려주지 않고 탐색 성공 자체를 강화합니다.")]
        [SerializeField] private float _targetFirstDiscoveryReward = 1f;

        [Tooltip("한 번 놓친 타겟을 다시 실제 시야에 넣었을 때 주는 보상입니다.")]
        [SerializeField] private float _targetRediscoveryReward = 0.2f;

        [Tooltip("재발견 보상을 한 에피소드에서 허용할 최대 횟수입니다.")]
        [SerializeField] [Min(0)] private int _maxTargetRediscoveryRewardsPerEpisode = 2;

        [Tooltip("재발견 보상 사이에 필요한 최소 시간입니다.")]
        [SerializeField] [Min(0f)] private float _targetRediscoveryRewardCooldownSeconds = 5f;

        [Tooltip("상대를 한 번 발견한 뒤 시야에서 놓쳤을 때 마지막으로 본 위치를 추적하는 시간입니다.")]
        [SerializeField] [Min(0f)] private float _lastKnownTargetChaseSeconds = 8f;

        [Tooltip("시야에서 놓친 마지막 발견 위치를 계속 조준하도록 보상/패널티를 적용합니다.")]
        [SerializeField] private bool _rewardLastKnownTargetAimAlignment = true;

        [Tooltip("마지막 발견 위치 방향으로 조준을 유지할 때 Decision마다 주는 보상입니다.")]
        [SerializeField] private float _lastKnownTargetAimRewardPerDecision = 0.0015f;

        [Tooltip("마지막 발견 위치와 크게 다른 방향을 조준하거나 발사할 때 주는 패널티입니다.")]
        [SerializeField] private float _lastKnownTargetAimPenaltyPerDecision = -0.0015f;

        [Tooltip("마지막 발견 위치 조준 보상을 받을 최소 정렬 내적입니다.")]
        [SerializeField] [Range(-1f, 1f)] private float _lastKnownTargetAimRewardAlignment = 0.65f;

        [Tooltip("마지막 발견 위치 조준 패널티를 받을 최대 정렬 내적입니다.")]
        [SerializeField] [Range(-1f, 1f)] private float _lastKnownTargetAimPenaltyAlignment = 0.1f;

        [Tooltip("마지막 발견 위치 조준 보상의 에피소드당 최대 누적값입니다.")]
        [SerializeField] [Min(0f)] private float _lastKnownTargetAimRewardEpisodeCap = 1f;

        [Tooltip("시야를 잃은 직후 중복 보상을 피하기 위해 마지막 발견 위치 조준 보상을 잠시 무시하는 시간입니다.")]
        [SerializeField] [Min(0f)] private float _lastKnownTargetAimGraceSeconds = 0.2f;

        [Tooltip("타겟이 보이지 않는 탐색 상태에서 실제 위치 변화가 거의 없으면 패널티를 줍니다.")]
        [SerializeField] private bool _penalizeStationaryWhileSearching = true;

        [Tooltip("Decision 사이 실제 이동 거리가 이 값보다 작으면 정체 상태로 간주합니다.")]
        [SerializeField] [Min(0f)] private float _stationaryMoveDistanceThreshold = 0.08f;

        [Tooltip("정체 패널티를 적용하기 전 허용할 연속 정체 Decision 수입니다.")]
        [SerializeField] [Min(0)] private int _stationaryGraceDecisionCount = 8;

        [Tooltip("타겟이 보이지 않는 상태에서 제자리 정체가 지속될 때 Decision마다 주는 패널티입니다.")]
        [SerializeField] private float _stationaryPenaltyPerDecision = -0.003f;

        [Tooltip("이 시간 동안의 시작점 대비 순이동 거리가 작으면 제자리 왕복으로 간주합니다.")]
        [SerializeField] [Min(0.1f)] private float _stationaryWindowSeconds = 1.5f;

        [Tooltip("정체 판정 시간 창에서 이 거리보다 적게 벗어나면 제자리 왕복으로 간주합니다.")]
        [SerializeField] [Min(0f)] private float _stationaryWindowDisplacementThreshold = 0.35f;

        [Tooltip("월드 목적지 이동 중 정체가 지속되면 현재 목적지를 버리고 새 경로를 찾습니다.")]
        [SerializeField] private bool _repathWorldObjectiveWhenStationary = true;

        [Tooltip("정체로 목적지를 폐기한 뒤 다시 폐기하기까지 최소 대기 시간입니다.")]
        [SerializeField] [Min(0f)] private float _worldObjectiveStationaryRepathCooldownSeconds = 1.2f;

        [Tooltip("정체로 폐기한 목적지 주변을 다시 고르지 않기 위해 적용할 회피 반경입니다.")]
        [SerializeField] [Min(0f)] private float _stuckWorldObjectiveAvoidRadius = 12f;

        [Tooltip("이전 이동 방향과 현재 이동 방향이 거의 반대일 때 주는 작은 패널티입니다.")]
        [SerializeField] private float _moveReversalPenalty = -0.0015f;

        [Tooltip("상대가 보이지 않을 때도 상대와의 NavMesh 경로 거리가 줄어들면 작은 보상을 줍니다. 관측에는 상대 위치를 넣지 않고 학습 보상에만 사용합니다.")]
        [SerializeField] private bool _rewardTargetPathProgressWhileSearching = true;

        [Tooltip("상대 경로 거리가 줄어든 1m당 보상입니다.")]
        [SerializeField] private float _targetPathProgressRewardScale = 0.004f;

        [Tooltip("상대 경로 거리가 멀어진 1m당 패널티입니다.")]
        [SerializeField] private float _targetPathAwayPenaltyScale = 0.0015f;

        [Tooltip("Decision 사이 경로 거리 변화가 이 값보다 작으면 접근/이탈 보상을 적용하지 않습니다.")]
        [SerializeField] [Min(0f)] private float _targetPathProgressDeadzone = 0.25f;

        [Tooltip("상대 접근 보상/패널티의 Decision당 절대값 상한입니다.")]
        [SerializeField] [Min(0f)] private float _targetPathProgressRewardCap = 0.03f;

        [Tooltip("상대 경로 접근 보상의 에피소드당 최대 누적값입니다.")]
        [SerializeField] [Min(0f)] private float _targetPathProgressRewardEpisodeCap = 1f;

        [Header("월드 목표 보상")]
        [Tooltip("LootBox/드랍 아이템 목적지까지 NavMesh 경로 거리가 줄어들 때 보상을 줍니다. 이동 입력은 덮어쓰지 않고 학습 보상으로만 유도합니다.")]
        [SerializeField] private bool _rewardWorldObjectivePathProgress = true;

        [Tooltip("월드 목표 경로 거리가 줄어든 1m당 보상입니다.")]
        [SerializeField] private float _worldObjectivePathProgressRewardScale = 0.003f;

        [Tooltip("월드 목표 경로 거리가 멀어진 1m당 패널티입니다.")]
        [SerializeField] private float _worldObjectivePathAwayPenaltyScale = 0.0015f;

        [Tooltip("Decision 사이 월드 목표 경로 거리 변화가 이 값보다 작으면 보상/패널티를 적용하지 않습니다.")]
        [SerializeField] [Min(0f)] private float _worldObjectivePathProgressDeadzone = 0.2f;

        [Tooltip("월드 목표 접근 보상/패널티의 Decision당 절대값 상한입니다.")]
        [SerializeField] [Min(0f)] private float _worldObjectivePathProgressRewardCap = 0.02f;

        [Tooltip("월드 목표 접근 보상의 에피소드당 최대 누적값입니다.")]
        [SerializeField] [Min(0f)] private float _worldObjectivePathProgressRewardEpisodeCap = 1f;

        [Tooltip("몹/카드 학습 단계에서 방 이동보다 몹 추적 목적지를 먼저 선택합니다.")]
        [SerializeField] private bool _prioritizeMobWorldObjective;

        [Tooltip("몹 파밍이 플레이어 탐색을 잠식하지 않도록, 이 처치 수 이상이면 새 방/플레이어 탐색을 우선합니다.")]
        [SerializeField] [Min(0)] private int _maxMobKillsBeforePlayerSearch = 2;

        [Tooltip("카드 효과 학습을 위해 우선 확보할 카드 수입니다. 이 수를 넘으면 몹보다 방 이동/플레이어 탐색을 우선합니다.")]
        [SerializeField] [Min(0)] private int _desiredCardsBeforePlayerSearch = 2;

        [Tooltip("몹이 이 거리 안에 있으면 카드 목표를 채운 뒤에도 위협 정리 대상으로 허용합니다.")]
        [SerializeField] [Min(0f)] private float _mobThreatObjectiveRadius = 8f;

        [Tooltip("몹/카드 학습 단계에서 몹 처치 직후 카드 효과 적용을 보장하기 위해 카드 뽑기 스택을 1개 지급하고 학습용 자동 선택을 수행합니다.")]
        [SerializeField] private bool _grantTrainingCardStackOnMobKill;

        [Header("방 이동 보상")]
        [Tooltip("LootBox/무기 확보 이후 현재 방이 아닌 다른 방 구역을 명시적인 탐색 목적지로 사용합니다.")]
        [SerializeField] private bool _useDifferentRoomObjectiveAfterLoot = true;

        [Tooltip("방 구역을 판정할 월드 공간 격자 크기입니다. 청크/방 크기에 맞춰 조정합니다.")]
        [SerializeField] [Min(4f)] private float _roomZoneSize = 16f;

        [Tooltip("다른 방 목적지를 고를 때 요구하는 최소 NavMesh 경로 거리입니다.")]
        [SerializeField] [Min(1f)] private float _differentRoomObjectiveMinPathDistance = 14f;

        [Tooltip("다른 방 목적지를 찾기 위해 샘플링할 NavMesh 후보 수입니다.")]
        [SerializeField] [Min(4)] private int _differentRoomCandidateSamples = 48;

        [Tooltip("에피소드에서 새 방 구역에 처음 진입했을 때 주는 보상입니다.")]
        [SerializeField] private float _newRoomEntryReward = 0.25f;

        [Tooltip("LootBox를 열었거나 무기를 확보한 뒤 새 방 구역에 처음 진입했을 때 주는 추가 보상입니다.")]
        [SerializeField] private float _postLootNewRoomEntryReward = 0.35f;

        [Tooltip("타겟을 보지 못한 채 같은 방 구역에 너무 오래 머무를 때 패널티를 적용합니다.")]
        [SerializeField] private bool _penalizeSameRoomStayWhileSearching = true;

        [Tooltip("같은 방 구역에 머무를 수 있는 Decision 허용 횟수입니다.")]
        [SerializeField] [Min(0)] private int _sameRoomStayGraceDecisionCount = 30;

        [Tooltip("같은 방 구역에 오래 머무를 때 Decision마다 주는 패널티입니다.")]
        [SerializeField] private float _sameRoomStayPenaltyPerDecision = -0.0015f;

        [Tooltip("시야/피해 교환 직후 이 시간 동안은 교전 중으로 보고 같은 방 체류 패널티를 적용하지 않습니다.")]
        [SerializeField] [Min(0f)] private float _sameRoomStayCombatGraceSeconds = 2f;

        [Tooltip("전투/목표 수행 없이 이미 방문한 방 구역으로 되돌아갈 때 패널티를 적용합니다.")]
        [SerializeField] private bool _penalizeUnproductiveRoomRevisit = true;

        [Tooltip("이미 방문한 방으로 이유 없이 되돌아갈 때 1회 적용할 패널티입니다.")]
        [SerializeField] private float _unproductiveRoomRevisitPenalty = -0.004f;

        [Tooltip("최근 지나온 방 구역을 다시 방 이동 목적지로 고르지 않기 위해 기억할 개수입니다.")]
        [SerializeField] [Min(0)] private int _recentRoomObjectiveAvoidCount = 4;

        [Tooltip("최근 지나온 방 구역 후보에 적용할 목적지 선택 점수 패널티입니다.")]
        [SerializeField] private float _recentRoomObjectivePenalty = -60f;

        [Tooltip("이미 방문한 방 구역 후보에 적용할 목적지 선택 점수 패널티입니다.")]
        [SerializeField] private float _visitedRoomObjectivePenalty = -24f;

        [Tooltip("아직 방문하지 않은 방 구역 후보에 적용할 목적지 선택 점수 보너스입니다.")]
        [SerializeField] private float _unvisitedRoomObjectiveBonus = 36f;

        [Header("LootBox / 장비 보상")]
        [Tooltip("추적 중인 LootBox 체력을 깎았을 때 데미지 1당 주는 보상입니다.")]
        [SerializeField] private float _lootBoxDamageRewardScale = 0.0003f;

        [Tooltip("추적 중인 LootBox가 열렸을 때 주는 보상입니다.")]
        [SerializeField] private float _lootBoxOpenedReward = 0.03f;

        [Tooltip("Hand 상태에서 첫 실제 무기를 획득했을 때 주는 보상입니다.")]
        [SerializeField] private float _firstWeaponPickupReward = 0.08f;

        [Tooltip("이미 무기를 가진 상태에서 더 좋은 무기로 교체했을 때 주는 보상입니다.")]
        [SerializeField] private float _weaponSwapReward = 0.04f;

        [Tooltip("방어구가 없는 상태에서 첫 방어구를 장착했을 때 주는 보상입니다.")]
        [SerializeField] private float _firstArmorPickupReward = 0.04f;

        [Tooltip("이미 방어구가 있는 상태에서 더 좋은 방어구로 교체했을 때 주는 보상입니다.")]
        [SerializeField] private float _armorUpgradeReward = 0.03f;

        [Header("맵 제한 보상")]
        [Tooltip("산소 고갈 구역에 있을 때 Decision마다 주는 패널티입니다.")]
        [SerializeField] private float _depletedZonePenaltyPerDecision = -0.02f;

        [Tooltip("다음 축소 경고 구역에 있을 때 Decision마다 주는 패널티입니다.")]
        [SerializeField] private float _warningZonePenaltyPerDecision = -0.005f;

        [Tooltip("산소 고갈/경고 구역에서 안전 구역으로 빠져나왔을 때 주는 보상입니다.")]
        [SerializeField] private float _restrictedZoneEscapeReward = 0.08f;

        [Header("NavMesh 보조")]
        [Tooltip("활성화하면 베이크된 NavMesh의 다음 코너 방향을 관측에 넣고, Heuristic/초기 정책 이동을 경로 방향으로 보조합니다.")]
        [SerializeField] private bool _useNavMeshSteering = true;

        [Tooltip("NavMesh 보조 중 정책 이동 입력을 얼마나 보존할지 결정합니다. 값이 클수록 ML 정책의 이동 판단을 더 직접 반영합니다.")]
        [SerializeField] [Range(0f, 1f)] private float _navMeshPolicyInputWeight = 0.6f;

        [Tooltip("정책 이동이 목표 반대 방향으로 이 값보다 더 크게 향할 때만 NavMesh 방향으로 강하게 교정합니다.")]
        [SerializeField] [Range(-1f, 1f)] private float _navMeshOppositeRejectAlignment = -0.45f;

        [Tooltip("월드 목적지 경로가 이 거리보다 길면 정책 이동보다 NavMesh 다음 코너 방향을 강하게 우선합니다.")]
        [SerializeField] [Min(0f)] private float _longWorldObjectiveNavAssistDistance = 10f;

        [Tooltip("긴 월드 목적지 이동 중 정책 입력이 NavMesh 방향과 이 값보다 덜 정렬되면 NavMesh 방향으로 강제합니다.")]
        [SerializeField] [Range(-1f, 1f)] private float _longWorldObjectiveNavRequiredAlignment = 0.35f;

        [Tooltip("긴 월드 목적지 이동 중 보존할 정책 입력 비율입니다. 낮을수록 같은 자리 왕복을 줄입니다.")]
        [SerializeField] [Range(0f, 1f)] private float _longWorldObjectivePolicyInputWeight = 0.12f;

        [Tooltip("타겟이 실제 시야에 없을 때도 현재 학습 상대 위치를 길찾기 힌트로 사용할지 여부입니다. 최종 일반 매치 기준으로는 치팅성 정보이므로 기본 비활성화합니다.")]
        [SerializeField] private bool _usePreferredTargetNavigationHint;

        [Tooltip("현재 위치와 목표 위치를 NavMesh 위로 보정할 때 사용할 최대 탐색 거리입니다.")]
        [SerializeField] [Min(0.1f)] private float _navMeshSampleDistance = 2f;

        [Header("탐색 조준")]
        [Tooltip("원거리 무기 장착 시 대상이 아직 보이지 않아도 조준 시야로 통로를 훑도록 초기 학습을 보조합니다.")]
        [SerializeField] private bool _useExplorationAimAssist = true;

        [Tooltip("탐색 조준이 기준 방향에서 좌우로 훑는 각도입니다.")]
        [SerializeField] [Range(0f, 90f)] private float _explorationAimSweepAngle = 35f;

        [Tooltip("탐색 조준 좌우 스윕 속도입니다.")]
        [SerializeField] [Min(0.05f)] private float _explorationAimSweepSpeed = 1.1f;

        [Tooltip("조준 상태로 새 타겟을 발견했을 때 추가로 주는 보상입니다.")]
        [SerializeField] private float _aimDiscoveryReward = 0.1f;

        [Tooltip("타겟이 보이지 않을 때 조준을 오래 유지하는 행동에 주는 작은 비용입니다.")]
        [SerializeField] private float _unproductiveAimPenaltyPerDecision = -0.00015f;

        [Header("맵 제한 학습")]
        [Tooltip("맵 제한 회피와 사격선 우회 보상에 곱할 배율입니다.")]
        [SerializeField] [Min(0f)] private float _mapLimitRewardMultiplier = 1f;

        [Tooltip("막힌 이동/사격선 선택 패널티에 곱할 배율입니다.")]
        [SerializeField] [Min(0f)] private float _mapLimitPenaltyMultiplier = 1f;

        [Tooltip("맵 제한 회피 보상의 에피소드 누적 상한입니다.")]
        [SerializeField] [Min(0f)] private float _mapLimitRewardEpisodeCap = MAP_LIMIT_REWARD_CAP;

        [Tooltip("막힌 이동/사격선 선택 패널티의 에피소드 누적 상한입니다.")]
        [SerializeField] [Min(0f)] private float _mapLimitPenaltyEpisodeCap = MAP_LIMIT_PENALTY_CAP;

        [Tooltip("막힌 이동만 로직으로 우회합니다. 조준, 발사, 목표 선택, 카드, 픽업 판단은 ML 정책 결정을 그대로 사용합니다.")]
        [SerializeField] private bool _enableMapLimitLogicDetour = true;

        [Tooltip("맵 제한 전투 단계에서 보이는 적을 상대로 열린 이동을 선택하도록 보상하고 정지/차단 이동을 더 강하게 벌합니다.")]
        [SerializeField] private bool _rewardMapConstraintCombatMovement;

        [Header("디버그")]
        [Tooltip("LootBox 목적지의 사거리 판정과 공격 입력 생성 로그를 출력합니다.")]
        [SerializeField] private bool _enableLootBoxAttackDebug;

        [Tooltip("LootBox 공격 디버그 로그 출력 간격입니다.")]
        [SerializeField] [Min(0.05f)] private float _lootBoxAttackDebugInterval = 0.5f;

        [Tooltip("학습 실패 원인 분석용 에피소드 진단 카운터를 수집합니다. 보상에는 영향을 주지 않습니다.")]
        [SerializeField] private bool _collectLearningDiagnostics = true;

        [Header("ML 이동 안정화")]
        [Tooltip("ML 이동 출력의 크기가 이 값보다 작으면 0으로 처리합니다.")]
        [SerializeField] [Range(0f, 0.5f)] private float _moveInputDeadzone = 0.12f;

        [Tooltip("ML 이동 출력 변화에 적용할 보간 속도입니다. 값이 클수록 모델 출력을 빠르게 따라갑니다.")]
        [SerializeField] [Min(0f)] private float _moveSmoothingSpeed = 10f;

        [Tooltip("전투 중 상대를 바라보는 조준 방향 보간 속도입니다. 근거리에서 앞뒤로 방향이 뒤집히는 현상을 줄입니다.")]
        [SerializeField] [Min(0f)] private float _combatAimSmoothingSpeed = DEFAULT_COMBAT_AIM_SMOOTHING_SPEED;

        [Tooltip("전투 중 조준 action을 플레이어 로컬 기준이 아니라 현재 타겟/리드샷 방향 기준으로 해석합니다. 데모 조준이 몸 회전 상태에 과적합되는 것을 줄입니다.")]
        [SerializeField] private bool _useTargetRelativeCombatAimActions;

        [Header("월드 탐색 / 소모품")]
        [Tooltip("상대가 보이지 않을 때 LootBox/소모품/원거리 탐색 지점을 목적지로 사용해 방 사이를 이동합니다.")]
        [SerializeField] private bool _useWorldExplorationObjectives = true;

        [Tooltip("탐색 목적지를 다시 선택하는 주기입니다.")]
        [SerializeField] [Min(0.5f)] private float _worldObjectiveRefreshSeconds = 4f;

        [Tooltip("목적지가 바뀐 뒤 이 시간 동안은 플레이어/보급 같은 강제 상황이 아니면 다른 목적지로 갈아타지 않습니다.")]
        [SerializeField] [Min(0f)] private float _worldObjectiveCommitSeconds = 2.5f;

        [Tooltip("목적지 변경 직후 기존 경로 거리 기준으로 패널티가 튀지 않도록 접근/이탈 보상을 잠시 워밍업합니다.")]
        [SerializeField] [Min(0f)] private float _worldObjectivePathRewardWarmupSeconds = 0.6f;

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

        [Tooltip("전투 중 HP가 이 비율 이하이면 좌우 선회 대신 적 반대 방향 후퇴를 우선합니다.")]
        [SerializeField] [Range(0f, 1f)] private float _criticalCombatRetreatHealth01 = 0.35f;

        [Tooltip("치명 체력 후퇴 상태를 해제할 체력 비율입니다. 히스테리시스로 회전/후퇴 떨림을 줄입니다.")]
        [SerializeField] [Range(0f, 1f)] private float _criticalCombatRetreatReleaseHealth01 = 0.5f;

        [Tooltip("이동 중 보이는 몹이 있으면 현재 탐색 목적지를 끊고 몹 공격으로 전환합니다.")]
        [SerializeField] private bool _interruptExplorationForVisibleMob = true;

        [Tooltip("이동 중 몹을 발견했을 때 공격 전환을 허용할 최대 거리입니다.")]
        [SerializeField] [Min(1f)] private float _visibleMobInterruptRadius = 32f;

        [Tooltip("몹에게 피해를 받으면 시야 밖이라도 주변 몹을 즉시 반격 목표로 잡습니다.")]
        [SerializeField] private bool _retaliateAgainstMobDamage = true;

        [Tooltip("몹에게 피해를 받았을 때 반격 대상으로 검색할 최대 거리입니다.")]
        [SerializeField] [Min(1f)] private float _mobDamageRetaliationRadius = 18f;

        [Tooltip("몹 피해 반격 목표가 몹 파밍 쿼터에 의해 무효화되지 않는 시간입니다.")]
        [SerializeField] [Min(0f)] private float _mobDamageRetaliationObjectiveSeconds = 3f;

        [Tooltip("보유 탄약이 이 비율보다 낮으면 탄약 소모품/LootBox 목적지를 우선합니다.")]
        [SerializeField] [Range(0f, 1f)] private float _ammoLootThreshold01 = 0.45f;

        [Tooltip("HP가 부족한 상태에서 회복 소모품으로 HP 비율이 1.0 증가했을 때 주는 보상입니다.")]
        [SerializeField] private float _healthSupplyRewardScale = 0.35f;

        [Tooltip("탄약이 부족한 상태에서 탄약 소모품으로 예비 탄약 비율이 1.0 증가했을 때 주는 보상입니다.")]
        [SerializeField] private float _ammoSupplyRewardScale = 0.3f;

        [Tooltip("LootBox 개방/데미지 보상이 전투 보상을 압도하지 않도록 에피소드당 누적 보상을 제한합니다.")]
        [SerializeField] [Min(0f)] private float _lootBoxRewardEpisodeCap = 2f;

        [Tooltip("탄약 보급 보상이 반복 픽업으로 전투 보상을 압도하지 않도록 에피소드당 누적 보상을 제한합니다.")]
        [SerializeField] [Min(0f)] private float _ammoSupplyRewardEpisodeCap = 2f;

        [Tooltip("무기 획득 보상이 반복 교체로 전투 보상을 압도하지 않도록 에피소드당 누적 보상을 제한합니다.")]
        [SerializeField] [Min(0f)] private float _weaponPickupRewardEpisodeCap = 2f;

        [Tooltip("탄약 고갈 무기 드랍 보상이 반복 드랍으로 전투 보상을 압도하지 않도록 에피소드당 누적 보상을 제한합니다.")]
        [SerializeField] [Min(0f)] private float _depletedWeaponDropRewardEpisodeCap = 0.5f;

        [Tooltip("탄약이 완전히 고갈된 총기를 버리고 기본 Hand 무기로 돌아가는 행동에 주는 보상입니다.")]
        [SerializeField] private float _depletedWeaponDropReward = 0.12f;

        [Tooltip("탄약이 완전히 고갈된 상태에서 새 무기를 획득했을 때 추가로 주는 보상입니다.")]
        [SerializeField] private float _depletedAmmoWeaponPickupReward = 0.2f;

        [Tooltip("탄약이 완전히 고갈된 상태에서 보급/장비 LootBox를 열었을 때 추가로 주는 보상입니다.")]
        [SerializeField] private float _depletedAmmoLootBoxOpenedReward = 0.15f;

        [Tooltip("HP/탄약 부족 상태에서 보급 목적 LootBox를 열었을 때 추가로 주는 보상입니다.")]
        [SerializeField] private float _supplyLootBoxOpenedReward = 0.08f;

        [Tooltip("HP/탄약 부족 상태에서 보급 목적 LootBox에 준 데미지 1당 추가 보상입니다.")]
        [SerializeField] private float _supplyLootBoxDamageRewardScale = 0.0008f;

        #endregion

        #region Private Fields

        private PlayerController _playerController;
        private PlayerAimController _aimController;
        private PlayerCombat _ownCombat;
        private NetworkedWeapon _weapon;
        private PlayerInventory _inventory;
        private PlayerCardSystem _cardSystem;
        private VisionSource _visionSource;
        private OxygenDepletionManager _oxygenDepletionManager;
        private BotCommandFrame _lastCommandFrame = BotCommandFrame.Empty;
        private PlayerCombat _visibleTargetCombat;
        private Vector3 _lastKnownVisibleTargetPosition;
        private bool _hasLastKnownVisibleTargetPosition;
        private float _lastKnownVisibleTargetTime;
        private Vector3 _trackedTargetPosition;
        private float _trackedTargetTime;
        private PlayerCombat _trackedTargetCombat;
        private Vector3 _trackedTargetVelocity;
        private Vector3 _initialSelfPosition;
        private Quaternion _initialSelfRotation;
        private Vector3 _initialTargetPosition;
        private Quaternion _initialTargetRotation;
        private bool _hasInitialSelfPose;
        private bool _hasInitialTargetPose;
        private float _lastSelfEffectiveHealth;
        private float _lastTargetEffectiveHealth;
        private float _lastSelfDamageTime = float.NegativeInfinity;
        private float _lastOffensiveActionUnscaledTime = float.NegativeInfinity;
        private float _lastTargetVisibleUnscaledTime = float.NegativeInfinity;
        private float _nextTargetSearchTime;
        private float _visibleTargetLockUntilTime;
        private bool _ammoSettingApplied;
        private bool _missingWeaponWarningLogged;
        private bool _forceStartingWeaponRefresh;
        private bool _overrideStartingGunAmmo;
        private int _startingGunCurrentAmmoOverride;
        private int _startingGunReserveAmmoOverride;
        private bool _freezeCombatMovementForFireBridge;
        private bool _prioritizeLootBoxRecoveryOverVisibleTarget;
        private bool _stage07PostLootPickupFocus;
        private bool _wasTargetVisibleLastDecision;
        private bool _wasAimingLastDecision;
        private Vector3 _lastPolicyCombatAimDirection;
        private bool _hasLastPolicyCombatAimDirection;
        private float _aimScanSeed;
        private NavMeshPath _navMeshPath;
        private Vector3 _lastExplorationPosition;
        private bool _hasLastExplorationPosition;
        private bool _hasDiscoveredTargetThisEpisode;
        private int _episodeTargetRediscoveryRewardCount;
        private float _lastTargetDiscoveryRewardTime = float.NegativeInfinity;
        private int _consecutiveStationaryDecisionCount;
        private int _episodeTargetDiscoveryCount;
        private int _episodeStationaryPenaltyCount;
        private float _episodeDiscoveryRewardTotal;
        private float _episodeVisibleTargetRewardTotal;
        private int _episodeTargetHitCount;
        private float _episodeTargetHitRewardTotal;
        private float _episodeTargetDamageTotal;
        private float _episodeSelfDamageTotal;
        private float _episodeMapConstraintDamageAnchorRewardTotal;
        private float _episodeMapConstraintFireAnchorRewardTotal;
        private float _episodeStationaryPenaltyTotal;
        private bool _hasLastTargetPathDistance;
        private float _lastTargetPathDistance;
        private int _episodeTargetPathProgressRewardCount;
        private float _episodeTargetPathProgressRewardTotal;
        private int _episodeTargetPathAwayPenaltyCount;
        private float _episodeTargetPathAwayPenaltyTotal;
        private bool _hasLastWorldObjectivePathDistance;
        private float _lastWorldObjectivePathDistance;
        private int _episodeWorldObjectivePathProgressRewardCount;
        private float _episodeWorldObjectivePathProgressRewardTotal;
        private int _episodeWorldObjectivePathAwayPenaltyCount;
        private float _episodeWorldObjectivePathAwayPenaltyTotal;
        private int _episodeTargetAimRewardCount;
        private float _episodeTargetAimRewardTotal;
        private int _episodeTargetAimPenaltyCount;
        private float _episodeTargetAimPenaltyTotal;
        private int _episodeLastKnownTargetAimRewardCount;
        private float _episodeLastKnownTargetAimRewardTotal;
        private int _episodeLastKnownTargetAimPenaltyCount;
        private float _episodeLastKnownTargetAimPenaltyTotal;
        private int _episodeLastKnownTargetAimSampleCount;
        private float _episodeLastKnownTargetAimAlignmentTotal;
        private int _episodeLeadShotAimRewardCount;
        private float _episodeLeadShotAimRewardTotal;
        private int _episodeLeadShotAimPenaltyCount;
        private float _episodeLeadShotAimPenaltyTotal;
        private int _episodeFireRequestCount;
        private int _episodeAlignedFireCount;
        private float _episodeAlignedFireRewardTotal;
        private int _episodeAlignedNoFireCount;
        private float _episodeAlignedNoFirePenaltyTotal;
        private int _episodePoorFireCount;
        private float _episodePoorFirePenaltyTotal;
        private int _episodeInvalidFireCount;
        private float _episodeInvalidFirePenaltyTotal;
        private float _episodeFireOpportunityRewardTotal;
        private int _episodeWeaponDistanceRewardCount;
        private float _episodeWeaponDistanceRewardTotal;
        private int _episodeWeaponDistancePenaltyCount;
        private float _episodeWeaponDistancePenaltyTotal;
        private int _episodeUsefulDashRewardCount;
        private float _episodeUsefulDashRewardTotal;
        private int _episodeWastedDashPenaltyCount;
        private float _episodeWastedDashPenaltyTotal;
        private bool _hasEpisodeStartWeaponSnapshot;
        private WeaponData _episodeLastDiagnosticWeaponData;
        private string _episodeStartWeaponLabel = "N/A";
        private string _episodeStartWeaponCategory = "N/A";
        private string _episodeLastWeaponLabel = "N/A";
        private string _episodeLastWeaponCategory = "N/A";
        private int _episodeWeaponChangeCount;
        private int _episodeDecisionCount;
        private int _episodeVisibleTargetDecisionCount;
        private int _episodeAimHeldDecisionCount;
        private int _episodeNoPolicyAimDecisionCount;
        private int _episodeMoveCommandSampleCount;
        private int _episodeZeroMoveCommandCount;
        private float _episodeMoveCommandMagnitudeTotal;
        private int _episodeDashRequestCount;
        private int _episodeSkillRequestCount;
        private int _episodeCombatDistanceSampleCount;
        private int _episodeCombatDistanceInBandCount;
        private int _episodeCombatDistanceTooCloseCount;
        private int _episodeCombatDistanceTooFarCount;
        private float _episodeCombatDistanceTotal;
        private float _episodeCombatDistanceDeviationTotal;
        private int _episodeAimAlignmentSampleCount;
        private float _episodeAimAlignmentTotal;
        private int _episodeLeadAimAlignmentSampleCount;
        private float _episodeLeadAimAlignmentTotal;
        private int _episodeTargetFireReadyCount;
        private int _episodeTargetFireReadyFireCount;
        private int _episodeTargetFireReadyNoFireCount;
        private int _episodeFireBlockedMissingContextCount;
        private int _episodeFireBlockedReloadingCount;
        private int _episodeFireBlockedCooldownCount;
        private int _episodeFireBlockedExpectedCooldownCount;
        private int _episodeFireBlockedNoAmmoCount;
        private int _episodeFireBlockedOutOfRangeCount;
        private int _episodeReloadRequestCount;
        private int _episodeReloadAcceptedCount;
        private int _episodeReloadBlockedNonGunCount;
        private int _episodeReloadBlockedNoWeaponCount;
        private int _episodeReloadBlockedAlreadyReloadingCount;
        private int _episodeReloadBlockedFullMagazineCount;
        private int _episodeReloadBlockedNoReserveCount;
        private int _episodeReloadBlockedMissingAmmoThresholdCount;
        private int _episodeReloadBlockedMagazineThresholdCount;
        private int _episodeReloadBlockedActionStateCount;
        private Vector3 _smoothedMoveDirection;
        private Vector3 _smoothedCombatAimDirection;
        private Vector3 _lastNonZeroMoveDirection;
        private Vector3 _stationaryWindowStartPosition;
        private float _stationaryWindowStartTime;
        private int _episodeMoveReversalPenaltyCount;
        private float _episodeMoveReversalPenaltyTotal;
        private readonly HashSet<int> _visitedTrainingRoomZones = new();
        private readonly List<int> _recentTrainingRoomZones = new();
        private bool _hasLastTrainingRoomZone;
        private int _lastTrainingRoomZone = -1;
        private int _episodeRoomTransitionCount;
        private int _episodeNewRoomEntryCount;
        private float _episodeRoomTransitionRewardTotal;
        private int _consecutiveSameRoomDecisionCount;
        private int _episodeRoomStayPenaltyCount;
        private float _episodeRoomStayPenaltyTotal;
        private int _episodeRoomRevisitPenaltyCount;
        private float _episodeRoomRevisitPenaltyTotal;
        private float _lastRoomStayCombatTime = float.NegativeInfinity;
        private BotWorldObjectiveKind _worldObjectiveKind;
        private Component _worldObjectiveTarget;
        private Vector3 _worldObjectivePosition;
        private bool _hasWorldObjective;
        private bool _hasWorldObjectiveStartRoomZone;
        private int _worldObjectiveStartRoomZone = -1;
        private float _nextWorldObjectiveRefreshTime;
        private float _worldObjectiveCommitUntilTime;
        private float _worldObjectivePathRewardWarmupUntilTime;
        private float _lastWorldObjectiveStationaryRepathTime = float.NegativeInfinity;
        private bool _hasLastMapLimitPhysicalStallPosition;
        private Vector3 _lastMapLimitPhysicalStallPosition;
        private int _consecutiveMapLimitPhysicalStalledMoveCount;
        private bool _hasRecentMapLimitBlockedMoveDirection;
        private Vector3 _recentMapLimitBlockedMoveDirection;
        private Vector3 _mapLimitForcedEscapeDirection;
        private float _mapLimitForcedEscapeUntilTime = float.NegativeInfinity;
        private float _lastMapLimitForcedRepathTime = float.NegativeInfinity;
        private float _mobDamageRetaliationUntilTime;
        private Vector3 _previousExplorationDestination;
        private bool _hasPreviousExplorationDestination;
        private IBotCommandSource _heuristicTeacherCommandSource;
        private LootBox _trackedLootBox;
        private float _lastTrackedLootBoxHealth;
        private bool _trackedLootBoxWasAlive;
        private float _lastSupplyHealth01;
        private bool _isCriticalCombatRetreating;
        private float _lastSupplyReserveAmmo01;
        private int _episodeHealthSupplyCount;
        private float _episodeHealthSupplyRewardTotal;
        private int _episodeAmmoSupplyCount;
        private float _episodeAmmoSupplyRewardTotal;
        private bool _hadDepletedRangedWeaponLastDecision;
        private bool _needsReplacementWeaponAfterAmmoDepletion;
        private int _ignoredDepletedWeaponItemObjectId;
        private int _episodeDepletedWeaponDropCount;
        private float _episodeDepletedWeaponDropRewardTotal;
        private int _episodeAmmoRecoveryHandCombatDecisionCount;
        private int _lastEquippedWeaponObjectId;
        private WeaponData _lastEquippedWeaponData;
        private bool _hadRealWeaponLastDecision;
        private int _lastEquippedArmorObjectId;
        private ArmorItemData _lastEquippedArmorData;
        private bool _hadArmorLastDecision;
        private MobCombat _trackedMobObjective;
        private float _lastTrackedMobHealth;
        private bool _trackedMobWasAlive;
        private int _episodeMobHitCount;
        private float _episodeMobDamageTotal;
        private int _episodeMobKillCount;
        private float _episodeMobRewardTotal;
        private int _lastOwnedCardCount;
        private int _episodeCardAcquiredCount;
        private float _episodeCardRewardTotal;
        private bool _wasInRestrictedZoneLastDecision;
        private bool _hasLastRestrictedZoneEscapePathDistance;
        private float _lastRestrictedZoneEscapePathDistance;
        private float _episodeRestrictedZoneEscapeProgressRewardTotal;
        private float _episodeRestrictedZoneEscapeProgressPenaltyTotal;
        private float _episodeRestrictedZoneAvoidanceRewardTotal;
        private float _episodeRestrictedZoneAvoidancePenaltyTotal;
        private int _episodeRestrictedZoneUnsafeMoveCount;
        private float _episodeMapLimitRewardTotal;
        private float _episodeMapLimitPenaltyTotal;
        private int _episodeMapLimitBlockedMoveCount;
        private int _episodeMapLimitFinalBlockedMoveCount;
        private int _episodeMapLimitBlockedFireCount;
        private int _episodeMapLimitPhysicalStalledMoveCount;
        private int _episodeMapLimitLogicDetourCount;
        private int _episodeMeleeExtremeFarRawFallbackCount;
        private int _episodeMeleeCloseRawFallbackCount;
        private int _episodeMapLimitLineOfFireRepositionCount;
        private float _episodeMapLimitLineOfFireRepositionRewardTotal;
        private float _episodeMapLimitLineOfFireRepositionPenaltyTotal;
        private int _episodeLogicMoveOverrideAttemptCount;
        private int _episodeLogicMoveOverrideRawNonZeroCount;
        private int _episodeLogicMoveOverrideAppliedCount;
        private float _episodeLogicMoveOverrideMagnitudeTotal;
        private int _episodeLootBoxOpenedCount;
        private float _episodeLootBoxRewardTotal;
        private int _episodeWeaponPickupCount;
        private float _episodeWeaponRewardTotal;
        private int _episodeArmorPickupCount;
        private float _episodeArmorRewardTotal;
        private int _episodeRestrictedZonePenaltyCount;
        private float _episodeRestrictedZonePenaltyTotal;
        private int _episodeRestrictedZoneEscapeCount;
        private float _episodeRestrictedZoneEscapeRewardTotal;
        private bool _lastSkillActionHeld;
        private bool _lastPolicyFireActionHeld;
        private float _semiAutoFireIntentExpireTime;
        private float _fullAutoFireIntentExpireTime;
        private bool _lastPolicySuppressedFireRequest;
        private FireReadinessBlockReason _lastPolicySuppressedFireBlockReason;
        private bool _lastRawPolicyFireRequest;
        private bool _hasLastPolicyMoveDirectionForReward;
        private Vector3 _lastPolicyMoveDirectionForReward;
        private float _episodeReloadFireRequestPenaltyTotal;
        private float _episodeInvalidReloadRequestPenaltyTotal;
        private bool _policySkillHeld;
        private bool _policySkillPressed;
        private bool _policySkillReleased;
        private bool _lastRawPolicySkillRequest;
        private float _skillActionHoldStartTime;
        private bool _skillActionAutoReleasedForCurrentHold;
        private bool _lastSkillUseRequestHadUsefulContext;
        private int _lastWeaponSkillActivationCounter;
        private int _lastWeaponProjectileReflectCounter;
        private int _lastWeaponReflectedProjectileHitCounter;
        private int _lastWeaponSkillHitCounter;
        private float _lastWeaponSkillDamageTotal;
        private float _lastWeaponReflectedProjectileDamageTotal;
        private int _episodeSkillActivationCount;
        private float _episodeSkillActivationRewardTotal;
        private int _episodeWastedSkillActivationCount;
        private float _episodeWastedSkillActivationPenaltyTotal;
        private int _episodeProjectileReflectCount;
        private float _episodeProjectileReflectRewardTotal;
        private int _episodeReflectedProjectileHitCount;
        private float _episodeReflectedProjectileHitRewardTotal;
        private float _episodeReflectedProjectileDamageRewardTotal;
        private int _episodeSkillHitCount;
        private float _episodeSkillHitRewardTotal;
        private float _episodeSkillDamageRewardTotal;
        private float _episodePolicySkillRequestRewardTotal;
        private float _episodePolicySkillRequestPenaltyTotal;
        private float _nextLootBoxAttackDebugTime;

        #endregion

        #region Properties

        /// <summary>
        /// GamePlay ML 봇이 사용하는 discrete action branch 크기입니다.
        /// </summary>
        public static int[] DiscreteBranchSizes => (int[])DISCRETE_BRANCH_SIZES.Clone();

        /// <summary>
        /// 관전자 디버그가 표시할 마지막 명령 프레임입니다.
        /// </summary>
        public BotCommandFrame LastCommandFrame => _lastCommandFrame;

        /// <summary>
        /// 현재 실제 시야로 보고 있는 전투 대상입니다.
        /// </summary>
        public PlayerCombat VisibleTargetCombat => _visibleTargetCombat;

        /// <summary>
        /// 최근 실제 시야로 확인한 대상 위치가 있는지 반환합니다.
        /// </summary>
        public bool HasLastKnownVisibleTargetPosition => _hasLastKnownVisibleTargetPosition;

        /// <summary>
        /// 최근 실제 시야로 확인한 대상 위치입니다.
        /// </summary>
        public Vector3 LastKnownVisibleTargetPosition => _lastKnownVisibleTargetPosition;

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
        /// 탄약 고갈 후 새 무기/탄약 회수 체인이 필요한지 반환합니다.
        /// </summary>
        public bool NeedsReplacementWeaponAfterAmmoDepletion => _needsReplacementWeaponAfterAmmoDepletion;

        /// <summary>
        /// 현재 인벤토리 기준으로 실제 무기 확보가 필요한지 반환합니다.
        /// </summary>
        public bool NeedsWeaponObjective => BotWorldObjectiveUtility.NeedsWeapon(_inventory);

        /// <summary>
        /// 현재 무기 컴포넌트 참조가 유효한지 반환합니다.
        /// </summary>
        public bool HasWeaponComponent => _weapon != null;

        /// <summary>
        /// 이동만 로직으로 대체하는 하이브리드 제어가 활성화되어 있는지 반환합니다.
        /// </summary>
        public bool UsesLogicMovementOverride => _useLogicMovementOverride;

        /// <summary>
        /// 현재 에피소드에서 로직 이동 override를 시도한 Decision 수입니다.
        /// </summary>
        public int EpisodeLogicMoveOverrideAttemptCount => _episodeLogicMoveOverrideAttemptCount;

        /// <summary>
        /// 맵 제한 보정 전 로직 이동 방향이 0이 아니었던 Decision 수입니다.
        /// </summary>
        public int EpisodeLogicMoveOverrideRawNonZeroCount => _episodeLogicMoveOverrideRawNonZeroCount;

        /// <summary>
        /// 현재 에피소드에서 로직 이동 override가 실제 이동 명령으로 적용된 Decision 수입니다.
        /// </summary>
        public int EpisodeLogicMoveOverrideAppliedCount => _episodeLogicMoveOverrideAppliedCount;

        /// <summary>
        /// 현재 에피소드에서 적용된 로직 이동 override의 평균 크기입니다.
        /// </summary>
        public float EpisodeAverageLogicMoveOverrideMagnitude => _episodeLogicMoveOverrideAppliedCount > 0
            ? _episodeLogicMoveOverrideMagnitudeTotal / _episodeLogicMoveOverrideAppliedCount
            : 0f;

        /// <summary>
        /// 현재 에피소드에서 실제 시야로 타겟을 발견한 횟수입니다.
        /// </summary>
        public int EpisodeTargetDiscoveryCount => _episodeTargetDiscoveryCount;

        /// <summary>
        /// 현재 에피소드에서 타겟 발견으로 누적된 보상입니다.
        /// </summary>
        public float EpisodeDiscoveryRewardTotal => _episodeDiscoveryRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 상대에게 실제 피해를 입힌 Decision 횟수입니다.
        /// </summary>
        public int EpisodeTargetHitCount => _episodeTargetHitCount;

        /// <summary>
        /// 현재 에피소드에서 명중으로 누적된 보상입니다.
        /// </summary>
        public float EpisodeTargetHitRewardTotal => _episodeTargetHitRewardTotal;
        /// <summary>
        /// 현재 에피소드에서 타겟 발사 요청 대비 실제 피해 명중률입니다.
        /// </summary>
        public float EpisodeTargetHitRate => SafeRatio(_episodeTargetHitCount, EpisodeEffectiveFireAttemptCount);

        /// <summary>
        /// 현재 에피소드에서 전체 발사 요청 대비 실제 피해 명중률입니다.
        /// </summary>
        public float EpisodeTargetHitPerRequestRate => SafeRatio(_episodeTargetHitCount, _episodeFireRequestCount);

        /// <summary>
        /// 현재 에피소드에서 실제 유효 발사로 볼 수 있는 시도 수입니다.
        /// </summary>
        public int EpisodeEffectiveFireAttemptCount => Mathf.Max(
            _episodeTargetFireReadyFireCount,
            _episodeFireRequestCount - _episodeInvalidFireCount);

        /// <summary>
        /// 현재 에피소드에서 연사 무기의 정상 쿨다운 유지 입력을 제외한 발사 시도 수입니다.
        /// </summary>
        public int EpisodeCooldownFilteredFireAttemptCount => Mathf.Max(
            _episodeTargetFireReadyFireCount,
            _episodeFireRequestCount - _episodeInvalidFireCount - _episodeFireBlockedExpectedCooldownCount);

        /// <summary>
        /// 현재 에피소드에서 쿨다운 유지 입력을 제외한 진단용 명중률입니다.
        /// </summary>
        public float EpisodeCooldownFilteredHitRate => SafeRatio(
            _episodeTargetHitCount,
            Mathf.Max(EpisodeCooldownFilteredFireAttemptCount, _episodeTargetHitCount));

        /// <summary>
        /// 현재 에피소드에서 전체 Decision 중 타겟이 보였던 비율입니다.
        /// </summary>
        public float EpisodeVisibleTargetRate => SafeRatio(_episodeVisibleTargetDecisionCount, _episodeDecisionCount);

        /// <summary>
        /// 현재 에피소드에서 타겟이 보인 Decision 중 발사를 요청한 비율입니다.
        /// </summary>
        public float EpisodeFireRequestRate => SafeRatio(_episodeFireRequestCount, _episodeVisibleTargetDecisionCount);

        /// <summary>
        /// 현재 에피소드에서 발사 가능 상태였을 때 실제 발사한 비율입니다.
        /// </summary>
        public float EpisodeReadyFireRate => SafeRatio(_episodeTargetFireReadyFireCount, _episodeTargetFireReadyCount);

        /// <summary>
        /// 현재 에피소드에서 발사 요청 중 무효 발사로 진단된 비율입니다.
        /// </summary>
        public float EpisodeInvalidFireRate => SafeRatio(_episodeInvalidFireCount, _episodeFireRequestCount);

        /// <summary>
        /// 현재 에피소드에서 발사 요청 중 쿨다운 때문에 막힌 비율입니다.
        /// </summary>
        public float EpisodeFireBlockedCooldownRate => SafeRatio(_episodeFireBlockedCooldownCount, _episodeFireRequestCount);

        /// <summary>
        /// 현재 에피소드에서 발사 요청 중 정상적인 연사 무기 쿨다운 대기 비율입니다.
        /// </summary>
        public float EpisodeFireBlockedExpectedCooldownRate => SafeRatio(_episodeFireBlockedExpectedCooldownCount, _episodeFireRequestCount);

        /// <summary>
        /// 현재 에피소드에서 발사 요청 중 사거리 밖이라 막힌 비율입니다.
        /// </summary>
        public float EpisodeFireBlockedOutOfRangeRate => SafeRatio(_episodeFireBlockedOutOfRangeCount, _episodeFireRequestCount);

        /// <summary>
        /// 현재 에피소드에서 무기별 선호 거리대 안에 있던 비율입니다.
        /// </summary>
        public float EpisodeCombatDistanceInBandRate => SafeRatio(_episodeCombatDistanceInBandCount, _episodeCombatDistanceSampleCount);


        /// <summary>
        /// 현재 에피소드에서 상대에게 누적한 유효 피해량입니다.
        /// </summary>
        public float EpisodeTargetDamageTotal => _episodeTargetDamageTotal;

        /// <summary>
        /// 현재 에피소드에서 자신이 받은 유효 피해량입니다.
        /// </summary>
        public float EpisodeSelfDamageTotal => _episodeSelfDamageTotal;

        /// <summary>
        /// 현재 에피소드에서 정체 패널티가 적용된 횟수입니다.
        /// </summary>
        public int EpisodeStationaryPenaltyCount => _episodeStationaryPenaltyCount;

        /// <summary>
        /// 현재 에피소드에서 정체로 누적된 패널티입니다.
        /// </summary>
        public float EpisodeStationaryPenaltyTotal => _episodeStationaryPenaltyTotal;

        /// <summary>
        /// 현재 에피소드에서 앞뒤 왕복 이동 패널티가 적용된 횟수입니다.
        /// </summary>
        public int EpisodeMoveReversalPenaltyCount => _episodeMoveReversalPenaltyCount;

        /// <summary>
        /// 현재 에피소드에서 앞뒤 왕복 이동으로 누적된 패널티입니다.
        /// </summary>
        public float EpisodeMoveReversalPenaltyTotal => _episodeMoveReversalPenaltyTotal;

        /// <summary>
        /// 현재 에피소드에서 상대 경로 접근 보상이 적용된 횟수입니다.
        /// </summary>
        public int EpisodeTargetPathProgressRewardCount => _episodeTargetPathProgressRewardCount;

        /// <summary>
        /// 현재 에피소드에서 상대 경로 접근으로 누적된 보상입니다.
        /// </summary>
        public float EpisodeTargetPathProgressRewardTotal => _episodeTargetPathProgressRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 상대 경로 이탈 패널티가 적용된 횟수입니다.
        /// </summary>
        public int EpisodeTargetPathAwayPenaltyCount => _episodeTargetPathAwayPenaltyCount;

        /// <summary>
        /// 현재 에피소드에서 상대 경로 이탈로 누적된 패널티입니다.
        /// </summary>
        public float EpisodeTargetPathAwayPenaltyTotal => _episodeTargetPathAwayPenaltyTotal;

        /// <summary>
        /// 현재 에피소드에서 월드 목표 경로 접근 보상이 적용된 횟수입니다.
        /// </summary>
        public int EpisodeWorldObjectivePathProgressRewardCount => _episodeWorldObjectivePathProgressRewardCount;

        /// <summary>
        /// 현재 에피소드에서 월드 목표 경로 접근으로 누적된 보상입니다.
        /// </summary>
        public float EpisodeWorldObjectivePathProgressRewardTotal => _episodeWorldObjectivePathProgressRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 월드 목표 경로 이탈 패널티가 적용된 횟수입니다.
        /// </summary>
        public int EpisodeWorldObjectivePathAwayPenaltyCount => _episodeWorldObjectivePathAwayPenaltyCount;

        /// <summary>
        /// 현재 에피소드에서 월드 목표 경로 이탈로 누적된 패널티입니다.
        /// </summary>
        public float EpisodeWorldObjectivePathAwayPenaltyTotal => _episodeWorldObjectivePathAwayPenaltyTotal;

        /// <summary>
        /// 현재 에피소드에서 타겟 조준 정렬 보상이 적용된 횟수입니다.
        /// </summary>
        public int EpisodeTargetAimRewardCount => _episodeTargetAimRewardCount;

        /// <summary>
        /// 현재 에피소드에서 타겟 조준 정렬로 누적된 보상입니다.
        /// </summary>
        public float EpisodeTargetAimRewardTotal => _episodeTargetAimRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 부정확한 조준 발사 패널티가 적용된 횟수입니다.
        /// </summary>
        public int EpisodeTargetAimPenaltyCount => _episodeTargetAimPenaltyCount;

        /// <summary>
        /// 현재 에피소드에서 부정확한 조준 발사로 누적된 패널티입니다.
        /// </summary>
        public float EpisodeTargetAimPenaltyTotal => _episodeTargetAimPenaltyTotal;

        /// <summary>
        /// 현재 에피소드에서 마지막 발견 위치 조준 보상이 적용된 횟수입니다.
        /// </summary>
        public int EpisodeLastKnownTargetAimRewardCount => _episodeLastKnownTargetAimRewardCount;

        /// <summary>
        /// 현재 에피소드에서 마지막 발견 위치 조준으로 누적된 보상입니다.
        /// </summary>
        public float EpisodeLastKnownTargetAimRewardTotal => _episodeLastKnownTargetAimRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 마지막 발견 위치와 어긋난 조준 패널티가 적용된 횟수입니다.
        /// </summary>
        public int EpisodeLastKnownTargetAimPenaltyCount => _episodeLastKnownTargetAimPenaltyCount;

        /// <summary>
        /// 현재 에피소드에서 마지막 발견 위치 조준 패널티로 누적된 값입니다.
        /// </summary>
        public float EpisodeLastKnownTargetAimPenaltyTotal => _episodeLastKnownTargetAimPenaltyTotal;

        /// <summary>
        /// 현재 에피소드에서 마지막 발견 위치 조준 정렬 평균입니다.
        /// </summary>
        public float EpisodeAverageLastKnownTargetAimAlignment => _episodeLastKnownTargetAimSampleCount > 0
            ? _episodeLastKnownTargetAimAlignmentTotal / _episodeLastKnownTargetAimSampleCount
            : 0f;

        /// <summary>
        /// 현재 에피소드에서 마지막 발견 위치 조준을 평가한 Decision 수입니다.
        /// </summary>
        public int EpisodeLastKnownTargetAimSampleCount => _episodeLastKnownTargetAimSampleCount;

        /// <summary>
        /// 현재 에피소드에서 리드샷 조준 보상이 적용된 횟수입니다.
        /// </summary>
        public int EpisodeLeadShotAimRewardCount => _episodeLeadShotAimRewardCount;

        /// <summary>
        /// 현재 에피소드에서 리드샷 조준으로 누적된 보상입니다.
        /// </summary>
        public float EpisodeLeadShotAimRewardTotal => _episodeLeadShotAimRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 리드샷 오정렬 패널티가 적용된 횟수입니다.
        /// </summary>
        public int EpisodeLeadShotAimPenaltyCount => _episodeLeadShotAimPenaltyCount;

        /// <summary>
        /// 현재 에피소드에서 리드샷 오정렬 패널티로 누적된 값입니다.
        /// </summary>
        public float EpisodeLeadShotAimPenaltyTotal => _episodeLeadShotAimPenaltyTotal;

        /// <summary>
        /// 현재 에피소드에서 타겟을 향해 발사를 요청한 횟수입니다.
        /// </summary>
        public int EpisodeFireRequestCount => _episodeFireRequestCount;

        /// <summary>
        /// 현재 에피소드에서 조준이 정렬된 상태로 발사한 횟수입니다.
        /// </summary>
        public int EpisodeAlignedFireCount => _episodeAlignedFireCount;

        /// <summary>
        /// 현재 에피소드에서 조준 정렬 발사로 누적된 보상입니다.
        /// </summary>
        public float EpisodeAlignedFireRewardTotal => _episodeAlignedFireRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 조준이 정렬되었지만 발사하지 않은 횟수입니다.
        /// </summary>
        public int EpisodeAlignedNoFireCount => _episodeAlignedNoFireCount;

        /// <summary>
        /// 현재 에피소드에서 조준 정렬 후 미발사로 누적된 패널티입니다.
        /// </summary>
        public float EpisodeAlignedNoFirePenaltyTotal => _episodeAlignedNoFirePenaltyTotal;

        /// <summary>
        /// 현재 에피소드에서 부정확한 방향으로 발사한 횟수입니다.
        /// </summary>
        public int EpisodePoorFireCount => _episodePoorFireCount;

        /// <summary>
        /// 현재 에피소드에서 부정확 발사로 누적된 패널티입니다.
        /// </summary>
        public float EpisodePoorFirePenaltyTotal => _episodePoorFirePenaltyTotal;

        /// <summary>
        /// 현재 에피소드에서 유효 발사가 어려운 상태로 발사를 요청한 횟수입니다.
        /// </summary>
        public int EpisodeInvalidFireCount => _episodeInvalidFireCount;

        /// <summary>
        /// 현재 에피소드에서 무효 발사 요청으로 누적된 패널티입니다.
        /// </summary>
        public float EpisodeInvalidFirePenaltyTotal => _episodeInvalidFirePenaltyTotal;

        /// <summary>
        /// 현재 에피소드에서 사격 기회 판단으로 누적된 순 보상입니다.
        /// </summary>
        public float EpisodeFireOpportunityRewardTotal => _episodeFireOpportunityRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 무기별 유리 거리 보상이 적용된 횟수입니다.
        /// </summary>
        public int EpisodeWeaponDistanceRewardCount => _episodeWeaponDistanceRewardCount;

        /// <summary>
        /// 현재 에피소드에서 무기별 유리 거리로 누적된 보상입니다.
        /// </summary>
        public float EpisodeWeaponDistanceRewardTotal => _episodeWeaponDistanceRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 무기별 거리 이탈 패널티가 적용된 횟수입니다.
        /// </summary>
        public int EpisodeWeaponDistancePenaltyCount => _episodeWeaponDistancePenaltyCount;

        /// <summary>
        /// 현재 에피소드에서 무기별 거리 이탈로 누적된 패널티입니다.
        /// </summary>
        public float EpisodeWeaponDistancePenaltyTotal => _episodeWeaponDistancePenaltyTotal;

        /// <summary>
        /// 현재 에피소드에서 유용한 대시 보상이 적용된 횟수입니다.
        /// </summary>
        public int EpisodeUsefulDashRewardCount => _episodeUsefulDashRewardCount;

        /// <summary>
        /// 현재 에피소드에서 유용한 대시로 누적된 보상입니다.
        /// </summary>
        public float EpisodeUsefulDashRewardTotal => _episodeUsefulDashRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 낭비 대시 패널티가 적용된 횟수입니다.
        /// </summary>
        public int EpisodeWastedDashPenaltyCount => _episodeWastedDashPenaltyCount;

        /// <summary>
        /// 현재 에피소드에서 낭비 대시로 누적된 패널티입니다.
        /// </summary>
        public float EpisodeWastedDashPenaltyTotal => _episodeWastedDashPenaltyTotal;

        /// <summary>
        /// 현재 에피소드 시작 시점에 진단용으로 기록된 무기 이름입니다.
        /// </summary>
        public string EpisodeStartWeaponLabel => _episodeStartWeaponLabel;

        /// <summary>
        /// 현재 에피소드 종료/현재 시점에 진단용으로 기록된 무기 이름입니다.
        /// </summary>
        public string EpisodeCurrentWeaponLabel => _episodeLastWeaponLabel;

        /// <summary>
        /// 현재 에피소드 시작 시점의 무기 분류입니다.
        /// </summary>
        public string EpisodeStartWeaponCategory => _episodeStartWeaponCategory;

        /// <summary>
        /// 현재 에피소드 종료/현재 시점의 무기 분류입니다.
        /// </summary>
        public string EpisodeCurrentWeaponCategory => _episodeLastWeaponCategory;

        /// <summary>
        /// 현재 에피소드에서 장착 무기가 바뀐 횟수입니다.
        /// </summary>
        public int EpisodeWeaponChangeCount => _episodeWeaponChangeCount;

        /// <summary>
        /// 현재 에피소드에서 처리한 ML Decision 수입니다.
        /// </summary>
        public int EpisodeDecisionCount => _episodeDecisionCount;

        /// <summary>
        /// 현재 에피소드에서 실제 시야에 타겟이 있었던 Decision 수입니다.
        /// </summary>
        public int EpisodeVisibleTargetDecisionCount => _episodeVisibleTargetDecisionCount;

        /// <summary>
        /// 현재 에피소드에서 조준 유지 입력이 있었던 Decision 수입니다.
        /// </summary>
        public int EpisodeAimHeldDecisionCount => _episodeAimHeldDecisionCount;

        /// <summary>
        /// 현재 에피소드에서 타겟이 보였지만 raw policy aim이 없었던 Decision 수입니다.
        /// </summary>
        public int EpisodeNoPolicyAimDecisionCount => _episodeNoPolicyAimDecisionCount;

        /// <summary>
        /// 현재 에피소드에서 평균 이동 명령 크기입니다.
        /// </summary>
        public float EpisodeAverageMoveCommandMagnitude => _episodeMoveCommandSampleCount > 0
            ? _episodeMoveCommandMagnitudeTotal / _episodeMoveCommandSampleCount
            : 0f;

        /// <summary>
        /// 현재 에피소드에서 이동 명령이 0에 가까웠던 Decision 수입니다.
        /// </summary>
        public int EpisodeZeroMoveCommandCount => _episodeZeroMoveCommandCount;

        /// <summary>
        /// 현재 에피소드에서 대시를 요청한 Decision 수입니다.
        /// </summary>
        public int EpisodeDashRequestCount => _episodeDashRequestCount;

        /// <summary>
        /// 현재 에피소드에서 스킬 입력을 요청한 Decision 수입니다.
        /// </summary>
        public int EpisodeSkillRequestCount => _episodeSkillRequestCount;

        /// <summary>
        /// 현재 에피소드에서 전투 거리 샘플 수입니다.
        /// </summary>
        public int EpisodeCombatDistanceSampleCount => _episodeCombatDistanceSampleCount;

        /// <summary>
        /// 현재 에피소드의 평균 전투 거리입니다.
        /// </summary>
        public float EpisodeAverageCombatDistance => _episodeCombatDistanceSampleCount > 0
            ? _episodeCombatDistanceTotal / _episodeCombatDistanceSampleCount
            : -1f;

        /// <summary>
        /// 현재 에피소드에서 무기 선호 거리대 안에 있던 Decision 수입니다.
        /// </summary>
        public int EpisodeCombatDistanceInBandCount => _episodeCombatDistanceInBandCount;

        /// <summary>
        /// 현재 에피소드에서 무기 선호 거리대보다 너무 가까웠던 Decision 수입니다.
        /// </summary>
        public int EpisodeCombatDistanceTooCloseCount => _episodeCombatDistanceTooCloseCount;

        /// <summary>
        /// 현재 에피소드에서 무기 선호 거리대보다 너무 멀었던 Decision 수입니다.
        /// </summary>
        public int EpisodeCombatDistanceTooFarCount => _episodeCombatDistanceTooFarCount;

        /// <summary>
        /// 현재 에피소드에서 선호 거리대 밖으로 벗어난 평균 거리입니다.
        /// </summary>
        public float EpisodeAverageCombatDistanceDeviation => _episodeCombatDistanceSampleCount > 0
            ? _episodeCombatDistanceDeviationTotal / _episodeCombatDistanceSampleCount
            : 0f;

        /// <summary>
        /// 현재 에피소드의 평균 직접 조준 정렬 내적입니다.
        /// </summary>
        public float EpisodeAverageAimAlignment => _episodeAimAlignmentSampleCount > 0
            ? _episodeAimAlignmentTotal / _episodeAimAlignmentSampleCount
            : 0f;

        /// <summary>
        /// 현재 에피소드의 평균 직접 조준 정렬 샘플 수입니다.
        /// </summary>
        public int EpisodeAimAlignmentSampleCount => _episodeAimAlignmentSampleCount;

        /// <summary>
        /// 현재 에피소드의 평균 리드샷 정렬 내적입니다.
        /// </summary>
        public float EpisodeAverageLeadAimAlignment => _episodeLeadAimAlignmentSampleCount > 0
            ? _episodeLeadAimAlignmentTotal / _episodeLeadAimAlignmentSampleCount
            : 0f;

        /// <summary>
        /// 현재 에피소드의 리드샷 정렬 샘플 수입니다.
        /// </summary>
        public int EpisodeLeadAimAlignmentSampleCount => _episodeLeadAimAlignmentSampleCount;

        /// <summary>
        /// 현재 에피소드에서 타겟 발사가 가능한 상태였던 Decision 수입니다.
        /// </summary>
        public int EpisodeTargetFireReadyCount => _episodeTargetFireReadyCount;

        /// <summary>
        /// 현재 에피소드에서 발사 가능 상태에서 실제 발사 요청을 낸 Decision 수입니다.
        /// </summary>
        public int EpisodeTargetFireReadyFireCount => _episodeTargetFireReadyFireCount;

        /// <summary>
        /// 현재 에피소드에서 발사 가능 상태였지만 발사하지 않은 Decision 수입니다.
        /// </summary>
        public int EpisodeTargetFireReadyNoFireCount => _episodeTargetFireReadyNoFireCount;

        /// <summary>
        /// 현재 에피소드에서 무기/대상 컨텍스트 부족으로 발사가 막힌 횟수입니다.
        /// </summary>
        public int EpisodeFireBlockedMissingContextCount => _episodeFireBlockedMissingContextCount;

        /// <summary>
        /// 현재 에피소드에서 재장전 중이라 발사가 막힌 횟수입니다.
        /// </summary>
        public int EpisodeFireBlockedReloadingCount => _episodeFireBlockedReloadingCount;

        /// <summary>
        /// 현재 에피소드에서 공격 쿨다운 때문에 발사가 막힌 횟수입니다.
        /// </summary>
        public int EpisodeFireBlockedCooldownCount => _episodeFireBlockedCooldownCount;

        /// <summary>
        /// 현재 에피소드에서 연사 무기의 정상적인 쿨다운 대기로 발사가 막힌 횟수입니다.
        /// </summary>
        public int EpisodeFireBlockedExpectedCooldownCount => _episodeFireBlockedExpectedCooldownCount;

        /// <summary>
        /// 현재 에피소드에서 탄약 없음 때문에 발사가 막힌 횟수입니다.
        /// </summary>
        public int EpisodeFireBlockedNoAmmoCount => _episodeFireBlockedNoAmmoCount;

        /// <summary>
        /// 현재 에피소드에서 사거리 밖이라 발사가 막힌 횟수입니다.
        /// </summary>
        public int EpisodeFireBlockedOutOfRangeCount => _episodeFireBlockedOutOfRangeCount;

        /// <summary>
        /// 현재 에피소드에서 정책이 재장전을 요청한 횟수입니다.
        /// </summary>
        public int EpisodeReloadRequestCount => _episodeReloadRequestCount;

        /// <summary>
        /// 현재 에피소드에서 재장전 요청이 수락된 횟수입니다.
        /// </summary>
        public int EpisodeReloadAcceptedCount => _episodeReloadAcceptedCount;

        /// <summary>
        /// 현재 에피소드에서 총기가 아닌 무기로 재장전을 요청한 횟수입니다.
        /// </summary>
        public int EpisodeReloadBlockedNonGunCount => _episodeReloadBlockedNonGunCount;

        /// <summary>
        /// 현재 에피소드에서 무기 컴포넌트 누락으로 재장전 요청이 막힌 횟수입니다.
        /// </summary>
        public int EpisodeReloadBlockedNoWeaponCount => _episodeReloadBlockedNoWeaponCount;

        /// <summary>
        /// 현재 에피소드에서 이미 재장전 중이라 재장전 요청이 막힌 횟수입니다.
        /// </summary>
        public int EpisodeReloadBlockedAlreadyReloadingCount => _episodeReloadBlockedAlreadyReloadingCount;

        /// <summary>
        /// 현재 에피소드에서 탄창이 가득 차 재장전 요청이 막힌 횟수입니다.
        /// </summary>
        public int EpisodeReloadBlockedFullMagazineCount => _episodeReloadBlockedFullMagazineCount;

        /// <summary>
        /// 현재 에피소드에서 예비 탄약이 없어 재장전 요청이 막힌 횟수입니다.
        /// </summary>
        public int EpisodeReloadBlockedNoReserveCount => _episodeReloadBlockedNoReserveCount;

        /// <summary>
        /// 현재 에피소드에서 비어 있는 탄 수가 부족해 재장전 요청이 막힌 횟수입니다.
        /// </summary>
        public int EpisodeReloadBlockedMissingAmmoThresholdCount => _episodeReloadBlockedMissingAmmoThresholdCount;

        /// <summary>
        /// 현재 에피소드에서 탄창 비율이 임계값보다 높아 재장전 요청이 막힌 횟수입니다.
        /// </summary>
        public int EpisodeReloadBlockedMagazineThresholdCount => _episodeReloadBlockedMagazineThresholdCount;

        /// <summary>
        /// 현재 에피소드에서 무기 액션 차단 상태 때문에 재장전 요청이 막힌 횟수입니다.
        /// </summary>
        public int EpisodeReloadBlockedActionStateCount => _episodeReloadBlockedActionStateCount;

        /// <summary>
        /// 현재 무기 기준 선호 거리대를 로그용 문자열로 반환합니다.
        /// </summary>
        public string CurrentPreferredDistanceBandLabel => BuildPreferredDistanceBandLabel(GetEquippedWeaponData());

        /// <summary>
        /// 현재 에피소드 지표를 기반으로 가장 의심되는 학습 병목을 반환합니다.
        /// </summary>
        public string EpisodeLearningDiagnosisHint => BuildLearningDiagnosisHint();

        /// <summary>
        /// 현재 에피소드에서 새 방 구역에 처음 진입한 횟수입니다.
        /// </summary>
        public int EpisodeRoomTransitionCount => _episodeRoomTransitionCount;

        /// <summary>
        /// 현재 에피소드에서 새 방 구역에 처음 진입한 횟수입니다.
        /// </summary>
        public int EpisodeNewRoomEntryCount => _episodeNewRoomEntryCount;

        /// <summary>
        /// 현재 에피소드에서 방 이동으로 누적된 보상입니다.
        /// </summary>
        public float EpisodeRoomTransitionRewardTotal => _episodeRoomTransitionRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 같은 방 머무름 패널티가 적용된 횟수입니다.
        /// </summary>
        public int EpisodeRoomStayPenaltyCount => _episodeRoomStayPenaltyCount;

        /// <summary>
        /// 현재 에피소드에서 같은 방 머무름으로 누적된 패널티입니다.
        /// </summary>
        public float EpisodeRoomStayPenaltyTotal => _episodeRoomStayPenaltyTotal;

        /// <summary>
        /// 현재 에피소드에서 이유 없는 방 재방문 패널티가 적용된 횟수입니다.
        /// </summary>
        public int EpisodeRoomRevisitPenaltyCount => _episodeRoomRevisitPenaltyCount;

        /// <summary>
        /// 현재 에피소드에서 이유 없는 방 재방문으로 누적된 패널티입니다.
        /// </summary>
        public float EpisodeRoomRevisitPenaltyTotal => _episodeRoomRevisitPenaltyTotal;

        /// <summary>
        /// 현재 에피소드에서 LootBox를 열어 받은 횟수입니다.
        /// </summary>
        public int EpisodeLootBoxOpenedCount => _episodeLootBoxOpenedCount;

        /// <summary>
        /// 현재 에피소드에서 LootBox 관련으로 누적된 보상입니다.
        /// </summary>
        public float EpisodeLootBoxRewardTotal => _episodeLootBoxRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 회복 소모품 보상이 적용된 횟수입니다.
        /// </summary>
        public int EpisodeHealthSupplyCount => _episodeHealthSupplyCount;

        /// <summary>
        /// 현재 에피소드에서 회복 소모품으로 누적된 보상입니다.
        /// </summary>
        public float EpisodeHealthSupplyRewardTotal => _episodeHealthSupplyRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 탄약 소모품 보상이 적용된 횟수입니다.
        /// </summary>
        public int EpisodeAmmoSupplyCount => _episodeAmmoSupplyCount;

        /// <summary>
        /// 현재 에피소드에서 탄약 소모품으로 누적된 보상입니다.
        /// </summary>
        public float EpisodeAmmoSupplyRewardTotal => _episodeAmmoSupplyRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 탄약 고갈 총기를 버리고 Hand로 전환한 횟수입니다.
        /// </summary>
        public int EpisodeDepletedWeaponDropCount => _episodeDepletedWeaponDropCount;

        /// <summary>
        /// 현재 에피소드에서 탄약 고갈 무기 드랍으로 누적된 보상입니다.
        /// </summary>
        public float EpisodeDepletedWeaponDropRewardTotal => _episodeDepletedWeaponDropRewardTotal;

        /// <summary>
        /// 탄약 고갈 뒤 실제 드랍 무기를 얻지 못해 Hand 상태로 적을 상대해야 했던 Decision 수입니다.
        /// </summary>
        public int EpisodeAmmoRecoveryHandCombatDecisionCount => _episodeAmmoRecoveryHandCombatDecisionCount;

        /// <summary>
        /// 현재 에피소드에서 무기를 획득하거나 교체한 횟수입니다.
        /// </summary>
        public int EpisodeWeaponPickupCount => _episodeWeaponPickupCount;

        /// <summary>
        /// 현재 에피소드에서 무기 획득/교체로 누적된 보상입니다.
        /// </summary>
        public float EpisodeWeaponRewardTotal => _episodeWeaponRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 방어구를 획득하거나 업그레이드한 횟수입니다.
        /// </summary>
        public int EpisodeArmorPickupCount => _episodeArmorPickupCount;

        /// <summary>
        /// 현재 에피소드에서 방어구 획득/업그레이드로 누적된 보상입니다.
        /// </summary>
        public float EpisodeArmorRewardTotal => _episodeArmorRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 몹에게 유효 피해를 준 횟수입니다.
        /// </summary>
        public int EpisodeMobHitCount => _episodeMobHitCount;

        /// <summary>
        /// 현재 에피소드에서 몹에게 준 총 피해량입니다.
        /// </summary>
        public float EpisodeMobDamageTotal => _episodeMobDamageTotal;

        /// <summary>
        /// 현재 에피소드에서 처치한 몹 수입니다.
        /// </summary>
        public int EpisodeMobKillCount => _episodeMobKillCount;

        /// <summary>
        /// 현재 에피소드에서 몹 교전으로 누적된 보상입니다.
        /// </summary>
        public float EpisodeMobRewardTotal => _episodeMobRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 자동 선택으로 획득한 카드 수입니다.
        /// </summary>
        public int EpisodeCardAcquiredCount => _episodeCardAcquiredCount;

        /// <summary>
        /// 현재 에피소드에서 카드 획득으로 누적된 보상입니다.
        /// </summary>
        public float EpisodeCardRewardTotal => _episodeCardRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 제한 구역 패널티가 적용된 횟수입니다.
        /// </summary>
        public int EpisodeRestrictedZonePenaltyCount => _episodeRestrictedZonePenaltyCount;

        /// <summary>
        /// 현재 에피소드에서 제한 구역으로 누적된 패널티입니다.
        /// </summary>
        public float EpisodeRestrictedZonePenaltyTotal => _episodeRestrictedZonePenaltyTotal;

        /// <summary>
        /// 현재 에피소드에서 제한 구역을 빠져나온 횟수입니다.
        /// </summary>
        public int EpisodeRestrictedZoneEscapeCount => _episodeRestrictedZoneEscapeCount;

        /// <summary>
        /// 현재 에피소드에서 제한 구역 탈출로 누적된 보상입니다.
        /// </summary>
        public float EpisodeRestrictedZoneEscapeRewardTotal => _episodeRestrictedZoneEscapeRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 제한 구역 탈출 경로 접근으로 누적된 보상입니다.
        /// </summary>
        public float EpisodeRestrictedZoneEscapeProgressRewardTotal => _episodeRestrictedZoneEscapeProgressRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 제한 구역 탈출 경로 이탈로 누적된 패널티입니다.
        /// </summary>
        public float EpisodeRestrictedZoneEscapeProgressPenaltyTotal => _episodeRestrictedZoneEscapeProgressPenaltyTotal;

        /// <summary>
        /// 현재 에피소드에서 제한구역 진입을 피하는 이동에 누적된 보상입니다.
        /// </summary>
        public float EpisodeRestrictedZoneAvoidanceRewardTotal => _episodeRestrictedZoneAvoidanceRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 제한구역 쪽으로 이동해 누적된 패널티입니다.
        /// </summary>
        public float EpisodeRestrictedZoneAvoidancePenaltyTotal => _episodeRestrictedZoneAvoidancePenaltyTotal;

        /// <summary>
        /// 현재 에피소드에서 정책 이동 방향이 제한구역으로 향한 횟수입니다.
        /// </summary>
        public int EpisodeRestrictedZoneUnsafeMoveCount => _episodeRestrictedZoneUnsafeMoveCount;

        /// <summary>
        /// 현재 에피소드에서 맵 제한을 피하는 이동에 누적된 보상입니다.
        /// </summary>
        public float EpisodeMapLimitRewardTotal => _episodeMapLimitRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 막힌 이동/사격 방향 선택으로 누적된 패널티입니다.
        /// </summary>
        public float EpisodeMapLimitPenaltyTotal => _episodeMapLimitPenaltyTotal;

        /// <summary>
        /// 현재 에피소드에서 정책 이동 방향이 맵 제한에 막힌 횟수입니다.
        /// </summary>
        public int EpisodeMapLimitBlockedMoveCount => _episodeMapLimitBlockedMoveCount;

        /// <summary>
        /// 현재 에피소드에서 실제 최종 이동 명령까지 맵 제한에 막힌 횟수입니다.
        /// </summary>
        public int EpisodeMapLimitFinalBlockedMoveCount => _episodeMapLimitFinalBlockedMoveCount;

        /// <summary>
        /// 현재 에피소드에서 정책 발사가 맵 오브젝트에 막힌 횟수입니다.
        /// </summary>
        public int EpisodeMapLimitBlockedFireCount => _episodeMapLimitBlockedFireCount;

        /// <summary>
        /// 현재 에피소드에서 이동 입력은 있었지만 실제 위치가 거의 변하지 않은 맵 제한 정체 횟수입니다.
        /// </summary>
        public int EpisodeMapLimitPhysicalStalledMoveCount => _episodeMapLimitPhysicalStalledMoveCount;

        /// <summary>
        /// 이번 에피소드에서 정책 이동이 막힌 방향이라 로직 우회로 보정된 횟수입니다.
        /// </summary>
        public int EpisodeMapLimitLogicDetourCount => _episodeMapLimitLogicDetourCount;

        /// <summary>
        /// 현재 에피소드에서 정책 이동이 사격선이 열리는 위치로 이어진 횟수입니다.
        /// </summary>
        public int EpisodeMapLimitLineOfFireRepositionCount => _episodeMapLimitLineOfFireRepositionCount;

        /// <summary>
        /// 현재 에피소드에서 사격선 우회 이동으로 누적된 보상입니다.
        /// </summary>
        public float EpisodeMapLimitLineOfFireRepositionRewardTotal => _episodeMapLimitLineOfFireRepositionRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 사격선이 열리지 않는 위치로 이동/발사해 누적된 패널티입니다.
        /// </summary>
        public float EpisodeMapLimitLineOfFireRepositionPenaltyTotal => _episodeMapLimitLineOfFireRepositionPenaltyTotal;

        /// <summary>
        /// 현재 에피소드에서 스킬 발동이 수락된 횟수입니다.
        /// </summary>
        public int EpisodeSkillActivationCount => _episodeSkillActivationCount;

        /// <summary>
        /// 현재 에피소드에서 유효한 스킬 발동으로 누적된 보상입니다.
        /// </summary>
        public float EpisodeSkillActivationRewardTotal => _episodeSkillActivationRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 낭비 스킬 패널티가 적용된 횟수입니다.
        /// </summary>
        public int EpisodeWastedSkillActivationCount => _episodeWastedSkillActivationCount;

        /// <summary>
        /// 현재 에피소드에서 낭비 스킬로 누적된 패널티입니다.
        /// </summary>
        public float EpisodeWastedSkillActivationPenaltyTotal => _episodeWastedSkillActivationPenaltyTotal;

        /// <summary>
        /// 현재 에피소드에서 발사체 반사에 성공한 횟수입니다.
        /// </summary>
        public int EpisodeProjectileReflectCount => _episodeProjectileReflectCount;

        /// <summary>
        /// 현재 에피소드에서 발사체 반사로 누적된 보상입니다.
        /// </summary>
        public float EpisodeProjectileReflectRewardTotal => _episodeProjectileReflectRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 반사 발사체가 상대 플레이어에게 유효 피해를 준 횟수입니다.
        /// </summary>
        public int EpisodeReflectedProjectileHitCount => _episodeReflectedProjectileHitCount;

        /// <summary>
        /// 현재 에피소드에서 반사 발사체 명중으로 누적된 고정 보상입니다.
        /// </summary>
        public float EpisodeReflectedProjectileHitRewardTotal => _episodeReflectedProjectileHitRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 반사 발사체 피해 비례 보상으로 누적된 값입니다.
        /// </summary>
        public float EpisodeReflectedProjectileDamageRewardTotal => _episodeReflectedProjectileDamageRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 스킬 히트가 유효 대상에게 적중한 횟수입니다.
        /// </summary>
        public int EpisodeSkillHitCount => _episodeSkillHitCount;

        /// <summary>
        /// 현재 에피소드에서 스킬 히트로 누적된 보상입니다.
        /// </summary>
        public float EpisodeSkillHitRewardTotal => _episodeSkillHitRewardTotal;

        /// <summary>
        /// 현재 에피소드에서 스킬 데미지 비례 보상으로 누적된 값입니다.
        /// </summary>
        public float EpisodeSkillDamageRewardTotal => _episodeSkillDamageRewardTotal;

        /// <summary>
        /// 현재 에피소드의 피해/명중 중심 전투 보상 추정 합계입니다.
        /// </summary>
        public float EpisodeDamageRewardBudgetTotal => _episodeTargetHitRewardTotal
            + (_episodeTargetDamageTotal * CurrentDamageRewardScale)
            - (_episodeSelfDamageTotal * CurrentSelfDamagePenaltyScale);

        /// <summary>
        /// 현재 에피소드의 조준 보상/패널티 합계입니다.
        /// </summary>
        public float EpisodeAimRewardBudgetTotal => _episodeTargetAimRewardTotal
            + _episodeTargetAimPenaltyTotal
            + _episodeLeadShotAimRewardTotal
            + _episodeLeadShotAimPenaltyTotal
            + _episodeLastKnownTargetAimRewardTotal
            + _episodeLastKnownTargetAimPenaltyTotal;

        /// <summary>
        /// 현재 에피소드의 발사 기회 보상/패널티 합계입니다.
        /// </summary>
        public float EpisodeFireRewardBudgetTotal => _episodeFireOpportunityRewardTotal;

        /// <summary>
        /// 현재 에피소드의 이동/탐색/방 이동 보상/패널티 합계입니다.
        /// </summary>
        public float EpisodeMovementRewardBudgetTotal => _episodeDiscoveryRewardTotal
            + _episodeVisibleTargetRewardTotal
            + _episodeStationaryPenaltyTotal
            + _episodeMoveReversalPenaltyTotal
            + _episodeTargetPathProgressRewardTotal
            + _episodeTargetPathAwayPenaltyTotal
            + _episodeWorldObjectivePathProgressRewardTotal
            + _episodeWorldObjectivePathAwayPenaltyTotal
            + _episodeWeaponDistanceRewardTotal
            + _episodeWeaponDistancePenaltyTotal
            + _episodeUsefulDashRewardTotal
            + _episodeWastedDashPenaltyTotal
            + _episodeRoomTransitionRewardTotal
            + _episodeRoomStayPenaltyTotal
            + _episodeRoomRevisitPenaltyTotal
            + _episodeMapLimitRewardTotal
            + _episodeMapLimitPenaltyTotal;

        /// <summary>
        /// 현재 에피소드의 LootBox/아이템/보급 보상 합계입니다.
        /// </summary>
        public float EpisodeLootRewardBudgetTotal => _episodeLootBoxRewardTotal
            + _episodeWeaponRewardTotal
            + _episodeArmorRewardTotal
            + _episodeHealthSupplyRewardTotal
            + _episodeAmmoSupplyRewardTotal
            + _episodeDepletedWeaponDropRewardTotal
            + _episodeMobRewardTotal
            + _episodeCardRewardTotal;

        /// <summary>
        /// 현재 에피소드의 스킬/반사 보상/패널티 합계입니다.
        /// </summary>
        public float EpisodeSkillRewardBudgetTotal => _episodeSkillActivationRewardTotal
            + _episodeWastedSkillActivationPenaltyTotal
            + _episodeProjectileReflectRewardTotal
            + _episodeReflectedProjectileHitRewardTotal
            + _episodeReflectedProjectileDamageRewardTotal
            + _episodeSkillHitRewardTotal
            + _episodeSkillDamageRewardTotal;

        /// <summary>
        /// 현재 에피소드의 제한구역 보상/패널티 합계입니다.
        /// </summary>
        public float EpisodeZoneRewardBudgetTotal => _episodeRestrictedZonePenaltyTotal
            + _episodeRestrictedZoneEscapeRewardTotal
            + _episodeRestrictedZoneEscapeProgressRewardTotal
            + _episodeRestrictedZoneEscapeProgressPenaltyTotal
            + _episodeRestrictedZoneAvoidanceRewardTotal
            + _episodeRestrictedZoneAvoidancePenaltyTotal;

        /// <summary>
        /// 현재 에피소드에서 추적 중인 주요 보상/패널티 합계입니다.
        /// </summary>
        public float EpisodeTrackedRewardBudgetTotal => EpisodeDamageRewardBudgetTotal
            + EpisodeAimRewardBudgetTotal
            + EpisodeFireRewardBudgetTotal
            + EpisodeMovementRewardBudgetTotal
            + EpisodeLootRewardBudgetTotal
            + EpisodeSkillRewardBudgetTotal
            + EpisodeZoneRewardBudgetTotal;

        #endregion

        #region Unity Lifecycle

        private void FixedUpdate()
        {
            TickServerGameplayCommand();
        }

        protected override void OnDisable()
        {
            base.OnDisable();

            if (_playerController != null)
            {
                _playerController.ClearServerBotCommandSourceIfMatches(this);
            }
        }

        #endregion

        #region Agent Overrides

        public override void Initialize()
        {
            base.Initialize();
            InitializeComponents();
            _aimScanSeed = Random.Range(0f, 100f);
            CacheInitialPosesIfNeeded();
            RefreshRewardBaselines();
            ResetExplorationRewardState();
            ResetLootAndZoneRewardState();
        }

        public override void OnEpisodeBegin()
        {
            InitializeComponents();
            CacheInitialPosesIfNeeded();
            ResetCommandStateForEpisode();
            ResetTargetMemoryForEpisode();

            if (_resetActorsOnEpisodeBegin)
            {
                ResetTrainingActors();
            }

            _ammoSettingApplied = false;
            if (_useRandomStartingWeapon)
            {
                _forceStartingWeaponRefresh = true;
            }

            ResetEpisodeObjectiveState();
            RefreshRewardBaselines();
            ResetExplorationRewardState();
            ResetLootAndZoneRewardState();
            RequestDecision();
        }

        public override void CollectObservations(VectorSensor sensor)
        {
            InitializeComponents();
            EnsureWeaponEquipped(out WeaponData weaponData);
            GunData gunData = weaponData as GunData;
            PlayerCombat visibleTarget = RefreshVisibleTarget(weaponData);
            PlayerCombat rewardTarget = ResolveRewardTarget(visibleTarget);

            float selfHealth01 = GetHealth01(_ownCombat);
            float selfShield01 = GetShield01(_ownCombat);
            float targetHealth01 = visibleTarget != null ? GetHealth01(visibleTarget) : 0f;
            float ammo01 = GetAmmo01(weaponData);
            float reserveAmmo01 = GetReserveAmmo01(weaponData);
            float healthNeed01 = GetHealthNeed01();
            float ammoNeed01 = GetAmmoNeed01(weaponData);
            float cooldown01 = GetCooldown01();
            float distance01 = 0f;
            float distanceFromPreferred01 = 0f;
            Vector3 localTargetDirection = Vector3.zero;
            Vector3 localTargetVelocity = Vector3.zero;
            float leadShotAvailable = 0f;
            float leadShotTime01 = 0f;
            Vector3 localLeadShotDirection = Vector3.zero;
            float lastKnownTargetAvailable = 0f;
            float lastKnownTargetAge01 = 0f;
            float lastKnownTargetDistance01 = 0f;
            Vector3 localLastKnownTargetDirection = Vector3.zero;
            float navigationHintAvailable = 0f;
            float navigationDistance01 = 0f;
            Vector3 localNavigationDirection = Vector3.zero;
            float isDepletedZone = 0f;
            float isWarningZone = 0f;
            float escapeHintAvailable = 0f;
            float escapeDistance01 = 0f;
            Vector3 localEscapeDirection = Vector3.zero;
            float forwardDepletedZone = 0f;
            float rightDepletedZone = 0f;
            float backwardDepletedZone = 0f;
            float leftDepletedZone = 0f;
            float forwardWarningZone = 0f;
            float rightWarningZone = 0f;
            float backwardWarningZone = 0f;
            float leftWarningZone = 0f;
            float projectileLineOfFireAvailable = 0f;
            float forwardMapClearance01 = 1f;
            float forwardRightMapClearance01 = 1f;
            float rightMapClearance01 = 1f;
            float backwardRightMapClearance01 = 1f;
            float backwardMapClearance01 = 1f;
            float backwardLeftMapClearance01 = 1f;
            float leftMapClearance01 = 1f;
            float forwardLeftMapClearance01 = 1f;
            float forwardMapBlocked = 0f;
            float forwardRightMapBlocked = 0f;
            float rightMapBlocked = 0f;
            float backwardRightMapBlocked = 0f;
            float backwardMapBlocked = 0f;
            float backwardLeftMapBlocked = 0f;
            float leftMapBlocked = 0f;
            float forwardLeftMapBlocked = 0f;

            if (visibleTarget != null)
            {
                Vector3 toTarget = visibleTarget.transform.position - transform.position;
                toTarget.y = 0f;
                float weaponRange = GetObservationRange(weaponData);
                distance01 = Mathf.Clamp01(toTarget.magnitude / Mathf.Max(weaponRange, 0.1f));
                float preferredDistance = GetPreferredCombatDistance(weaponData);
                distanceFromPreferred01 = Mathf.Clamp((toTarget.magnitude - preferredDistance) / Mathf.Max(weaponRange, 0.1f), -1f, 1f);
                localTargetDirection = transform.InverseTransformDirection(toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : Vector3.zero);
                localTargetVelocity = transform.InverseTransformDirection(_trackedTargetVelocity) / TARGET_VELOCITY_NORMALIZER;
                if (TryComputeLeadShotDirection(visibleTarget, gunData, out Vector3 leadDirection, out _, out float leadTime))
                {
                    leadShotAvailable = 1f;
                    leadShotTime01 = Mathf.Clamp01(leadTime / PROJECTILE_THREAT_TIME_NORMALIZER);
                    localLeadShotDirection = transform.InverseTransformDirection(leadDirection);
                }
            }

            if (TryResolveLastKnownTargetObservation(
                    visibleTarget,
                    out Vector3 lastKnownDirection,
                    out float lastKnownDistance,
                    out float resolvedLastKnownTargetAge01))
            {
                lastKnownTargetAvailable = 1f;
                lastKnownTargetAge01 = resolvedLastKnownTargetAge01;
                lastKnownTargetDistance01 = Mathf.Clamp01(lastKnownDistance / NAVIGATION_DISTANCE_NORMALIZER);
                localLastKnownTargetDirection = transform.InverseTransformDirection(lastKnownDirection);
            }

            if (_enableLegacyPolicyNavigationAssists
                && TryResolveNavigationTargetPosition(
                    visibleTarget,
                    weaponData,
                    BotPolicyObjectiveIntent.Auto,
                    out Vector3 navigationTargetPosition,
                    out _,
                    out _)
                && TryGetNavMeshDirection(navigationTargetPosition, out Vector3 navigationDirection, out float navigationDistance))
            {
                navigationHintAvailable = 1f;
                navigationDistance01 = Mathf.Clamp01(navigationDistance / NAVIGATION_DISTANCE_NORMALIZER);
                localNavigationDirection = transform.InverseTransformDirection(navigationDirection);
            }

            if (TryResolveRestrictedZoneObservation(
                    out bool currentDepleted,
                    out bool currentWarning,
                    out Vector3 escapeDirection,
                    out float escapePathDistance))
            {
                isDepletedZone = currentDepleted ? 1f : 0f;
                isWarningZone = currentWarning ? 1f : 0f;
                escapeHintAvailable = 1f;
                escapeDistance01 = Mathf.Clamp01(escapePathDistance / RESTRICTED_ZONE_ESCAPE_DISTANCE_NORMALIZER);
                localEscapeDirection = transform.InverseTransformDirection(escapeDirection);
            }

            OxygenDepletionManager oxygenDepletionManager = ResolveOxygenDepletionManager();
            if (oxygenDepletionManager != null && oxygenDepletionManager.HasRuntimeZoneData())
            {
                ProbeLocalRestrictedZoneDirection(oxygenDepletionManager, Vector3.forward, out forwardDepletedZone, out forwardWarningZone);
                ProbeLocalRestrictedZoneDirection(oxygenDepletionManager, Vector3.right, out rightDepletedZone, out rightWarningZone);
                ProbeLocalRestrictedZoneDirection(oxygenDepletionManager, Vector3.back, out backwardDepletedZone, out backwardWarningZone);
                ProbeLocalRestrictedZoneDirection(oxygenDepletionManager, Vector3.left, out leftDepletedZone, out leftWarningZone);
            }

            projectileLineOfFireAvailable = visibleTarget != null
                                            && weaponData != null
                                            && HasProjectileLineOfFireToTarget(weaponData, visibleTarget)
                ? 1f
                : 0f;
            ProbeLocalMapLimitDirection(Vector3.forward, out forwardMapClearance01, out forwardMapBlocked);
            ProbeLocalMapLimitDirection(Vector3.forward + Vector3.right, out forwardRightMapClearance01, out forwardRightMapBlocked);
            ProbeLocalMapLimitDirection(Vector3.right, out rightMapClearance01, out rightMapBlocked);
            ProbeLocalMapLimitDirection(Vector3.back + Vector3.right, out backwardRightMapClearance01, out backwardRightMapBlocked);
            ProbeLocalMapLimitDirection(Vector3.back, out backwardMapClearance01, out backwardMapBlocked);
            ProbeLocalMapLimitDirection(Vector3.back + Vector3.left, out backwardLeftMapClearance01, out backwardLeftMapBlocked);
            ProbeLocalMapLimitDirection(Vector3.left, out leftMapClearance01, out leftMapBlocked);
            ProbeLocalMapLimitDirection(Vector3.forward + Vector3.left, out forwardLeftMapClearance01, out forwardLeftMapBlocked);

            sensor.AddObservation(selfHealth01);
            sensor.AddObservation(selfShield01);
            sensor.AddObservation(ammo01);
            sensor.AddObservation(reserveAmmo01);
            sensor.AddObservation(healthNeed01);
            sensor.AddObservation(ammoNeed01);
            sensor.AddObservation(_weapon != null && _weapon.IsReloading.Value ? 1f : 0f);
            sensor.AddObservation(cooldown01);
            sensor.AddObservation(_playerController != null && _playerController.IsDashReady ? 1f : 0f);
            sensor.AddObservation(visibleTarget != null ? 1f : 0f);
            sensor.AddObservation(targetHealth01);
            sensor.AddObservation(distance01);
            sensor.AddObservation(Mathf.Clamp(localTargetDirection.x, -1f, 1f));
            sensor.AddObservation(Mathf.Clamp(localTargetDirection.z, -1f, 1f));
            sensor.AddObservation(Mathf.Clamp(localTargetVelocity.x, -1f, 1f));
            sensor.AddObservation(Mathf.Clamp(localTargetVelocity.z, -1f, 1f));
            sensor.AddObservation(lastKnownTargetAvailable);
            sensor.AddObservation(lastKnownTargetAge01);
            sensor.AddObservation(lastKnownTargetDistance01);
            sensor.AddObservation(Mathf.Clamp(localLastKnownTargetDirection.x, -1f, 1f));
            sensor.AddObservation(Mathf.Clamp(localLastKnownTargetDirection.z, -1f, 1f));
            sensor.AddObservation(gunData != null ? Mathf.Clamp01(gunData.ProjectileSpeed / PROJECTILE_SPEED_NORMALIZER) : 0f);
            sensor.AddObservation(weaponData != null ? Mathf.Clamp01(GetObservationRange(weaponData) / WEAPON_RANGE_NORMALIZER) : 0f);
            sensor.AddObservation(weaponData != null && weaponData.FireMode == FireMode.FullAuto ? 1f : 0f);
            sensor.AddObservation(gunData != null && gunData.UseBallisticTrajectory ? 1f : 0f);
            sensor.AddObservation(gunData != null ? 1f : 0f);
            sensor.AddObservation(weaponData is MeleeWeaponData ? 1f : 0f);
            sensor.AddObservation(IsShotgunLike(gunData) ? 1f : 0f);
            sensor.AddObservation(gunData != null && !IsShotgunLike(gunData) ? 1f : 0f);
            sensor.AddObservation(weaponData != null ? Mathf.Clamp01(GetPreferredCombatDistance(weaponData) / WEAPON_RANGE_NORMALIZER) : 0f);
            sensor.AddObservation(distanceFromPreferred01);
            sensor.AddObservation(gunData != null ? Mathf.Clamp01(gunData.ProjectilesPerShot / SHOTGUN_PROJECTILE_COUNT_NORMALIZER) : 0f);
            sensor.AddObservation(gunData != null ? Mathf.Clamp01(gunData.SpreadAngle / SHOTGUN_SPREAD_NORMALIZER) : 0f);
            sensor.AddObservation(leadShotAvailable);
            sensor.AddObservation(Mathf.Clamp(localLeadShotDirection.x, -1f, 1f));
            sensor.AddObservation(Mathf.Clamp(localLeadShotDirection.z, -1f, 1f));
            sensor.AddObservation(leadShotTime01);
            sensor.AddObservation(navigationHintAvailable);
            sensor.AddObservation(navigationDistance01);
            sensor.AddObservation(Mathf.Clamp(localNavigationDirection.x, -1f, 1f));
            sensor.AddObservation(Mathf.Clamp(localNavigationDirection.z, -1f, 1f));
            sensor.AddObservation(isDepletedZone);
            sensor.AddObservation(isWarningZone);
            sensor.AddObservation(escapeHintAvailable);
            sensor.AddObservation(escapeDistance01);
            sensor.AddObservation(Mathf.Clamp(localEscapeDirection.x, -1f, 1f));
            sensor.AddObservation(Mathf.Clamp(localEscapeDirection.z, -1f, 1f));
            sensor.AddObservation(forwardDepletedZone);
            sensor.AddObservation(rightDepletedZone);
            sensor.AddObservation(backwardDepletedZone);
            sensor.AddObservation(leftDepletedZone);
            sensor.AddObservation(forwardWarningZone);
            sensor.AddObservation(rightWarningZone);
            sensor.AddObservation(backwardWarningZone);
            sensor.AddObservation(leftWarningZone);
            sensor.AddObservation(projectileLineOfFireAvailable);
            sensor.AddObservation(forwardMapClearance01);
            sensor.AddObservation(forwardRightMapClearance01);
            sensor.AddObservation(rightMapClearance01);
            sensor.AddObservation(backwardRightMapClearance01);
            sensor.AddObservation(backwardMapClearance01);
            sensor.AddObservation(backwardLeftMapClearance01);
            sensor.AddObservation(leftMapClearance01);
            sensor.AddObservation(forwardLeftMapClearance01);
            sensor.AddObservation(forwardMapBlocked);
            sensor.AddObservation(forwardRightMapBlocked);
            sensor.AddObservation(rightMapBlocked);
            sensor.AddObservation(backwardRightMapBlocked);
            sensor.AddObservation(backwardMapBlocked);
            sensor.AddObservation(backwardLeftMapBlocked);
            sensor.AddObservation(leftMapBlocked);
            sensor.AddObservation(forwardLeftMapBlocked);
            AddObjectiveIntentObservations(sensor, visibleTarget, weaponData);
            AddCardSelectionObservations(sensor);
            AddPickupRequestObservations(sensor, weaponData);
            AddSkillObservations(sensor, weaponData);

            if (rewardTarget == null && visibleTarget == null)
            {
                _trackedTargetVelocity = Vector3.zero;
            }
        }

        private void AddObjectiveIntentObservations(VectorSensor sensor, PlayerCombat visibleTarget, WeaponData weaponData)
        {
            for (int i = 0; i < OBSERVED_OBJECTIVE_INTENTS.Length; i++)
            {
                AddObjectiveIntentObservation(sensor, OBSERVED_OBJECTIVE_INTENTS[i], visibleTarget, weaponData);
            }
        }

        private void AddObjectiveIntentObservation(
            VectorSensor sensor,
            BotPolicyObjectiveIntent objectiveIntent,
            PlayerCombat visibleTarget,
            WeaponData weaponData)
        {
            if (TryResolveNavigationTargetPosition(
                    visibleTarget,
                    weaponData,
                    objectiveIntent,
                    out Vector3 objectivePosition,
                    out _,
                    out Component objectiveTarget)
                && TryGetNavMeshDirection(objectivePosition, out Vector3 objectiveDirection, out float objectiveDistance))
            {
                Vector3 localObjectiveDirection = transform.InverseTransformDirection(objectiveDirection);
                ResolveObjectiveMapConstraintObservations(
                    objectivePosition,
                    objectiveTarget,
                    weaponData,
                    out float directNavClear,
                    out float projectileLineClear);

                sensor.AddObservation(1f);
                sensor.AddObservation(Mathf.Clamp01(objectiveDistance / NAVIGATION_DISTANCE_NORMALIZER));
                sensor.AddObservation(Mathf.Clamp(localObjectiveDirection.x, -1f, 1f));
                sensor.AddObservation(Mathf.Clamp(localObjectiveDirection.z, -1f, 1f));
                sensor.AddObservation(directNavClear);
                sensor.AddObservation(projectileLineClear);
                return;
            }

            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
        }

        private void ResolveObjectiveMapConstraintObservations(
            Vector3 objectivePosition,
            Component objectiveTarget,
            WeaponData weaponData,
            out float directNavClear,
            out float projectileLineClear)
        {
            directNavClear = TryResolveDirectNavMeshClearance(objectivePosition, out bool isDirectNavClear) && isDirectNavClear ? 1f : 0f;
            projectileLineClear = ResolveObjectiveProjectileLineClearance(objectivePosition, objectiveTarget, weaponData) ? 1f : 0f;
        }

        private bool TryResolveDirectNavMeshClearance(Vector3 targetPosition, out bool isDirectNavClear)
        {
            isDirectNavClear = false;
            if (!_useNavMeshSteering)
            {
                return false;
            }

            if (!NavMesh.SamplePosition(transform.position, out NavMeshHit startHit, _navMeshSampleDistance, NavMesh.AllAreas))
            {
                return false;
            }

            if (!NavMesh.SamplePosition(targetPosition, out NavMeshHit targetHit, _navMeshSampleDistance, NavMesh.AllAreas))
            {
                return false;
            }

            isDirectNavClear = !NavMesh.Raycast(startHit.position, targetHit.position, out _, NavMesh.AllAreas);
            return true;
        }

        private bool ResolveObjectiveProjectileLineClearance(Vector3 objectivePosition, Component objectiveTarget, WeaponData weaponData)
        {
            if (objectiveTarget != null)
            {
                Vector3 aimPoint = BotWorldObjectiveUtility.GetAimPoint(objectiveTarget);
                return HasProjectileLineOfFireToComponent(weaponData, objectiveTarget, aimPoint);
            }

            return HasDirectObstacleClearanceToPoint(objectivePosition);
        }

        private bool HasDirectObstacleClearanceToPoint(Vector3 targetPosition)
        {
            Vector3 origin = transform.position + Vector3.up * PROJECTILE_LINE_OF_FIRE_HEIGHT;
            Vector3 targetPoint = targetPosition + Vector3.up * PROJECTILE_LINE_OF_FIRE_HEIGHT;
            Vector3 direction = targetPoint - origin;
            float distance = direction.magnitude;
            if (distance <= 0.001f)
            {
                return true;
            }

            int obstacleMask = ResolveMapLimitObstacleMask();
            return obstacleMask == 0
                   || !Physics.SphereCast(
                       origin,
                       PROJECTILE_LINE_OF_FIRE_RADIUS,
                       direction / distance,
                       out _,
                       distance,
                       obstacleMask,
                       QueryTriggerInteraction.Ignore);
        }

        private void AddCardSelectionObservations(VectorSensor sensor)
        {
            CardData[] drawnCards = new CardData[CARD_SELECTION_SLOT_COUNT];
            int drawnCount = 0;
            bool hasCardChoices = _cardSystem != null
                                  && _cardSystem.TryPrepareTrainingCardDraw(out drawnCount)
                                  && _cardSystem.CopyTrainingDrawnCards(drawnCards) > 0;
            float maxCards = _cardSystem != null ? Mathf.Max(_cardSystem.MaxOwnedCardCount, 1) : 20f;
            sensor.AddObservation(hasCardChoices ? 1f : 0f);
            sensor.AddObservation(_cardSystem != null ? Mathf.Clamp01(_cardSystem.CardDrawStacks.Value / maxCards) : 0f);
            sensor.AddObservation(_cardSystem != null ? Mathf.Clamp01(_cardSystem.OwnedCardIds.Count / maxCards) : 0f);

            for (int i = 0; i < CARD_SELECTION_SLOT_COUNT; i++)
            {
                CardData card = i < drawnCards.Length ? drawnCards[i] : null;
                bool isAvailable = hasCardChoices && card != null && i < drawnCount;
                sensor.AddObservation(isAvailable ? 1f : 0f);
                sensor.AddObservation(isAvailable ? Mathf.Clamp01((float)card.Rarity / (float)CardRarity.ThreeStar) : 0f);
                sensor.AddObservation(isAvailable && card.Category == AbilityCategory.Melee ? 1f : 0f);
                sensor.AddObservation(isAvailable && card.Category == AbilityCategory.Ranged ? 1f : 0f);
                sensor.AddObservation(isAvailable && card.IsUnique ? 1f : 0f);
            }
        }

        private void AddPickupRequestObservations(VectorSensor sensor, WeaponData weaponData)
        {
            bool hasCandidate = TryResolvePickupCandidateObservation(
                weaponData,
                out NetworkedItem candidateItem,
                out BotWorldObjectiveKind candidateKind);
            float distance01 = hasCandidate && candidateItem != null
                ? Mathf.Clamp01(Vector3.Distance(transform.position, candidateItem.transform.position) / Mathf.Max(_consumablePickupRadius, 0.1f))
                : 0f;

            sensor.AddObservation(hasCandidate ? 1f : 0f);
            sensor.AddObservation(distance01);
            sensor.AddObservation(candidateKind == BotWorldObjectiveKind.WeaponItem ? 1f : 0f);
            sensor.AddObservation(candidateKind == BotWorldObjectiveKind.ArmorItem ? 1f : 0f);
            sensor.AddObservation(candidateKind == BotWorldObjectiveKind.ConsumableItem ? 1f : 0f);
        }

        private bool TryResolvePickupCandidateObservation(
            WeaponData weaponData,
            out NetworkedItem candidateItem,
            out BotWorldObjectiveKind candidateKind)
        {
            candidateItem = null;
            candidateKind = BotWorldObjectiveKind.None;
            if (_ownCombat == null)
            {
                return false;
            }

            OxygenDepletionManager oxygenDepletionManager = ResolveOxygenDepletionManager();
            float bestDistanceSqr = float.MaxValue;
            bool allowWeaponPickup = ShouldAllowWorldWeaponPickupDuringSupplyRecovery();

            if (TryResolvePostLootWeaponPickupCandidate(oxygenDepletionManager, out NetworkedItem postLootWeaponItem))
            {
                TryCommitPickupCandidate(postLootWeaponItem, BotWorldObjectiveKind.WeaponItem, ref candidateItem, ref candidateKind, ref bestDistanceSqr);
            }

            if (allowWeaponPickup
                && BotWorldObjectiveUtility.TryFindVisibleUsefulWeaponItem(
                    transform,
                    _inventory,
                    _weapon,
                    _visionSource,
                    _consumablePickupRadius,
                    out NetworkedItem weaponItem,
                    oxygenDepletionManager,
                    _ignoredDepletedWeaponItemObjectId))
            {
                TryCommitPickupCandidate(weaponItem, BotWorldObjectiveKind.WeaponItem, ref candidateItem, ref candidateKind, ref bestDistanceSqr);
            }

            if (BotWorldObjectiveUtility.TryFindVisibleUsefulArmorItem(
                    transform,
                    _inventory,
                    _visionSource,
                    _consumablePickupRadius,
                    out NetworkedItem armorItem,
                    oxygenDepletionManager))
            {
                TryCommitPickupCandidate(armorItem, BotWorldObjectiveKind.ArmorItem, ref candidateItem, ref candidateKind, ref bestDistanceSqr);
            }

            if (BotWorldObjectiveUtility.TryFindUsefulConsumable(
                    transform,
                    _ownCombat,
                    _weapon,
                    _consumablePickupRadius,
                    out NetworkedItem consumableItem,
                    oxygenDepletionManager))
            {
                TryCommitPickupCandidate(consumableItem, BotWorldObjectiveKind.ConsumableItem, ref candidateItem, ref candidateKind, ref bestDistanceSqr);
            }

            return candidateItem != null;
        }

        private bool TryResolvePostLootWeaponPickupCandidate(
            OxygenDepletionManager oxygenDepletionManager,
            out NetworkedItem weaponItem)
        {
            weaponItem = null;
            if (!_prioritizeLootBoxRecoveryOverVisibleTarget
                || HasRealWeaponEquipped())
            {
                return false;
            }

            float searchRadius = Mathf.Max(_lootBoxSearchRadius, _explorationSearchRadius);
            if (!TryFindPostLootWeaponItem(searchRadius, out NetworkedItem postLootWeaponItem, oxygenDepletionManager))
            {
                return false;
            }

            float pickupRadius = Mathf.Max(POST_LOOT_WEAPON_RELAXED_PICKUP_RADIUS, _consumablePickupRadius);
            if ((postLootWeaponItem.transform.position - transform.position).sqrMagnitude > pickupRadius * pickupRadius)
            {
                return false;
            }

            weaponItem = postLootWeaponItem;
            return true;
        }

        private void TryCommitPickupCandidate(
            NetworkedItem item,
            BotWorldObjectiveKind kind,
            ref NetworkedItem candidateItem,
            ref BotWorldObjectiveKind candidateKind,
            ref float bestDistanceSqr)
        {
            if (item == null)
            {
                return;
            }

            float distanceSqr = (item.transform.position - transform.position).sqrMagnitude;
            if (distanceSqr >= bestDistanceSqr)
            {
                return;
            }

            bestDistanceSqr = distanceSqr;
            candidateItem = item;
            candidateKind = kind;
        }

        private void AddSkillObservations(VectorSensor sensor, WeaponData weaponData)
        {
            MeleeWeaponData meleeData = weaponData as MeleeWeaponData;
            MeleeSkillData skillData = meleeData != null && meleeData.HasSkill ? meleeData.SkillData : null;
            bool hasSkill = skillData != null;
            bool canUseSkill = hasSkill && _weapon != null && _weapon.CanUseSkill();
            bool isSkillActive = _weapon != null && _weapon.IsUsingSkill.Value;
            float skillCooldown01 = 0f;
            float modeAimRelease = 0f;
            float modeHold = 0f;
            float modeInstant = 0f;
            float skillRange01 = 0f;
            float skillWidth01 = 0f;
            float skillDamageMultiplier01 = 0f;
            float skillActiveDuration01 = 0f;
            IProjectileReflectSkillData reflectSkillData = null;

            if (hasSkill)
            {
                float cooldown = Mathf.Max(skillData.Cooldown, 0.01f);
                skillCooldown01 = _weapon != null ? Mathf.Clamp01(_weapon.SkillCooldownRemainingTime / cooldown) : 0f;
                modeAimRelease = skillData.ActivationMode == SkillActivationMode.AimRelease ? 1f : 0f;
                modeHold = skillData.ActivationMode == SkillActivationMode.Hold ? 1f : 0f;
                modeInstant = skillData.ActivationMode == SkillActivationMode.Instant ? 1f : 0f;
                reflectSkillData = skillData as IProjectileReflectSkillData;
                skillRange01 = Mathf.Clamp01(GetSkillEffectiveDistance(skillData) / SKILL_DISTANCE_NORMALIZER);
                skillWidth01 = Mathf.Clamp01(GetSkillEffectiveWidth(skillData) / SKILL_WIDTH_NORMALIZER);
                skillDamageMultiplier01 = Mathf.Clamp01(GetSkillDamageMultiplier(skillData) / SKILL_DAMAGE_MULTIPLIER_NORMALIZER);
                skillActiveDuration01 = Mathf.Clamp01(GetSkillActiveDuration(skillData) / SKILL_DURATION_NORMALIZER);
            }

            sensor.AddObservation(hasSkill ? 1f : 0f);
            sensor.AddObservation(canUseSkill ? 1f : 0f);
            sensor.AddObservation(isSkillActive ? 1f : 0f);
            sensor.AddObservation(skillCooldown01);
            sensor.AddObservation(modeAimRelease);
            sensor.AddObservation(modeHold);
            sensor.AddObservation(modeInstant);
            sensor.AddObservation(reflectSkillData != null ? 1f : 0f);
            sensor.AddObservation(skillRange01);
            sensor.AddObservation(skillWidth01);
            sensor.AddObservation(skillDamageMultiplier01);
            sensor.AddObservation(skillActiveDuration01);

            if (reflectSkillData != null && TryFindIncomingProjectileThreat(reflectSkillData, out IncomingProjectileThreat threat))
            {
                sensor.AddObservation(1f);
                sensor.AddObservation(Mathf.Clamp01(threat.Distance / PROJECTILE_THREAT_DISTANCE_NORMALIZER));
                sensor.AddObservation(Mathf.Clamp01(threat.TimeToImpact / PROJECTILE_THREAT_TIME_NORMALIZER));
                sensor.AddObservation(Mathf.Clamp(threat.LocalDirection.x, -1f, 1f));
                sensor.AddObservation(Mathf.Clamp(threat.LocalDirection.z, -1f, 1f));
                sensor.AddObservation(Mathf.Clamp(threat.LocalTravelDirection.x, -1f, 1f));
                sensor.AddObservation(Mathf.Clamp(threat.LocalTravelDirection.z, -1f, 1f));
                sensor.AddObservation(threat.ReflectAlignment01);
                sensor.AddObservation(threat.WouldReflectWithCurrentForward ? 1f : 0f);
                return;
            }

            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
            sensor.AddObservation(0f);
        }

        public override void OnActionReceived(ActionBuffers actions)
        {
            WeaponData weaponData = _weapon != null ? _weapon.CurrentWeaponData : null;
            PlayerCombat visibleTarget = RefreshVisibleTarget(weaponData);
            bool wasTargetVisibleLastDecision = _wasTargetVisibleLastDecision;
            bool wasAimingLastDecision = _wasAimingLastDecision;
            BotCommandFrame nextCommandFrame = ConvertActionsToCommand(actions, visibleTarget, weaponData);
            nextCommandFrame = OverrideCommandMoveWithLogicIfNeeded(nextCommandFrame, visibleTarget, weaponData);

            _lastCommandFrame = nextCommandFrame;
            ApplyRewardFeedback(visibleTarget, wasTargetVisibleLastDecision, wasAimingLastDecision, nextCommandFrame, weaponData);
            _wasTargetVisibleLastDecision = visibleTarget != null;
            _wasAimingLastDecision = nextCommandFrame.AimHeld;
        }


        public override void WriteDiscreteActionMask(IDiscreteActionMask actionMask)
        {
            base.WriteDiscreteActionMask(actionMask);
            if (actionMask == null)
            {
                return;
            }

            if (!_enablePolicyActionMasks)
            {
                return;
            }

            InitializeComponents();

            WeaponData weaponData = _weapon != null ? _weapon.CurrentWeaponData : null;
            PlayerCombat visibleTarget = RefreshVisibleTarget(weaponData);
            GunData gunData = weaponData as GunData;

            if (!CanSelectFireAction(weaponData, visibleTarget))
            {
                actionMask.SetActionEnabled(DISCRETE_FIRE, 1, false);
            }

            if (!CanSelectReloadAction(gunData, visibleTarget))
            {
                actionMask.SetActionEnabled(DISCRETE_RELOAD, 1, false);
            }

            if (!CanSelectDepletedWeaponDropAction(gunData, visibleTarget))
            {
                actionMask.SetActionEnabled(DISCRETE_DROP_WEAPON, 1, false);
            }

            if (!CanSelectDashAction())
            {
                actionMask.SetActionEnabled(DISCRETE_DASH, 1, false);
            }

            if (!CanSelectSkillAction(weaponData))
            {
                actionMask.SetActionEnabled(DISCRETE_SKILL, 1, false);
            }
        }

        public override void Heuristic(in ActionBuffers actionsOut)
        {
            if (TryGetHeuristicTeacherCommand(out BotCommandFrame teacherCommandFrame))
            {
                WriteCommandToActions(teacherCommandFrame, actionsOut);
                return;
            }

            WeaponData weaponData = _weapon != null ? _weapon.CurrentWeaponData : null;
            PlayerCombat visibleTarget = RefreshVisibleTarget(weaponData);
            BotCommandFrame commandFrame = BuildHeuristicCommand(visibleTarget, weaponData);
            WriteCommandToActions(commandFrame, actionsOut);
        }

        private bool TryGetHeuristicTeacherCommand(out BotCommandFrame commandFrame)
        {
            commandFrame = BotCommandFrame.Empty;
            if (_prioritizeLootBoxRecoveryOverVisibleTarget)
            {
                // Stage02F는 ML Agent 내부의 LootBox/보급 목적지 상태를 기준으로 데모를 만들어야 합니다.
                // 외부 Rules source의 전투 중심 명령을 그대로 모방하면 탄약 고갈 뒤에도 보이는 적을 보며 정지하는 데모가 쌓입니다.
                return false;
            }

            if (_heuristicTeacherCommandSource == null && _heuristicTeacherCommandSourceBehaviour != null)
            {
                _heuristicTeacherCommandSource = _heuristicTeacherCommandSourceBehaviour as IBotCommandSource;
            }

            return _heuristicTeacherCommandSource != null
                   && _heuristicTeacherCommandSource.TryGetCommandFrame(out commandFrame);
        }

        private static IBotCommandSource ResolveHeuristicTeacherCommandSource(MonoBehaviour teacherCommandSourceBehaviour)
        {
            if (teacherCommandSourceBehaviour == null)
            {
                return null;
            }

            if (teacherCommandSourceBehaviour is IBotCommandSource commandSource)
            {
                return commandSource;
            }

            Debug.LogWarning($"[BotGameplayMlAgent] Heuristic teacher가 IBotCommandSource를 구현하지 않았습니다. Source={teacherCommandSourceBehaviour.name}");
            return null;
        }

        #endregion

        #region IBotCommandSource

        public bool TryGetCommandFrame(out BotCommandFrame commandFrame)
        {
            commandFrame = _lastCommandFrame;
            return true;
        }

        #endregion

        #region Configuration

        /// <summary>
        /// 실제 게임플레이 학습 부트스트랩에서 대상과 장비 설정을 주입합니다.
        /// </summary>
        /// <param name="targetCombat">우선 추적할 상대 전투 컴포넌트입니다.</param>
        /// <param name="grantInfiniteAmmo">총기에 무한 탄약을 적용할지 여부입니다.</param>
        /// <param name="testGunItemId">랜덤 후보가 없을 때 장착할 폴백 무기 ItemID입니다.</param>
        /// <param name="useActualVisionOnly">실제 서버 권한 시야로 보이는 대상만 공격할지 여부입니다.</param>
        /// <param name="resetActorsOnEpisodeBegin">Agent 에피소드 시작 시 직접 전투원을 리셋할지 여부입니다.</param>
        /// <param name="useRandomStartingWeapon">시작 무기를 랜덤으로 지급할지 여부입니다.</param>
        /// <param name="includeRangedStartingWeapons">랜덤 후보에 원거리 무기를 포함할지 여부입니다.</param>
        /// <param name="includeMeleeStartingWeapons">랜덤 후보에 근접 무기를 포함할지 여부입니다.</param>
        /// <param name="startingWeaponItemIds">명시적 랜덤 후보 ItemID 목록입니다.</param>
        /// <param name="enableRoomTransitionRewards">방 이동 목적지와 새 방 진입 보상을 사용할지 여부입니다.</param>
        /// <param name="useCombatOnlyRewardTuning">단일 전투 커리큘럼용 보상 보정을 적용할지 여부입니다.</param>
        public void ConfigureForGameplay(
            PlayerCombat targetCombat,
            bool grantInfiniteAmmo,
            string testGunItemId,
            bool useActualVisionOnly,
            bool resetActorsOnEpisodeBegin,
            bool useRandomStartingWeapon = false,
            bool includeRangedStartingWeapons = true,
            bool includeMeleeStartingWeapons = true,
            string[] startingWeaponItemIds = null,
            bool enableRestrictedZoneRewards = true,
            bool enableRoomTransitionRewards = true,
            bool useCombatOnlyRewardTuning = false)
        {
            _preferredTargetCombat = targetCombat;
            _grantInfiniteAmmo = grantInfiniteAmmo;
            _testGunItemId = string.IsNullOrWhiteSpace(testGunItemId)
                ? DEFAULT_TEST_GUN_ITEM_ID
                : testGunItemId.Trim();
            _useActualVisionOnly = useActualVisionOnly;
            _resetActorsOnEpisodeBegin = resetActorsOnEpisodeBegin;
            _useRandomStartingWeapon = useRandomStartingWeapon;
            _includeRangedStartingWeapons = includeRangedStartingWeapons;
            _includeMeleeStartingWeapons = includeMeleeStartingWeapons;
            _startingWeaponItemIds = startingWeaponItemIds != null ? (string[])startingWeaponItemIds.Clone() : null;
            _enableRestrictedZoneRewards = enableRestrictedZoneRewards;
            _useDifferentRoomObjectiveAfterLoot = enableRoomTransitionRewards;
            _useCombatOnlyRewardTuning = useCombatOnlyRewardTuning;
            _useLogicMovementOverride = true;
            _ammoSettingApplied = false;
            _missingWeaponWarningLogged = false;
            _forceStartingWeaponRefresh = _useRandomStartingWeapon;
            ResetCommandStateForEpisode();
            ResetTargetMemoryForEpisode();
            ResetEpisodeObjectiveState();
            CacheInitialPosesIfNeeded(forceTargetPose: true);
            RefreshRewardBaselines();
            ResetExplorationRewardState();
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
        /// Stage01C2 리드샷 브릿지에서 정책 조준이 탄속 기반 예측 방향과 실제 발사로 이어지도록 보상 프로필을 강화합니다.
        /// </summary>
        /// <param name="enabled">리드샷 브릿지 보상 강화 적용 여부입니다.</param>
        public void ConfigureLeadShotBridgeRewardTuning(bool enabled)
        {
            if (!enabled)
            {
                return;
            }

            _rewardLeadShotAim = true;
            _leadShotAimRewardPerDecision = Mathf.Max(_leadShotAimRewardPerDecision, LEAD_SHOT_BRIDGE_AIM_REWARD_PER_DECISION);
            _leadShotFireReward = Mathf.Max(_leadShotFireReward, LEAD_SHOT_BRIDGE_FIRE_REWARD);
            _poorLeadShotFirePenalty = Mathf.Min(_poorLeadShotFirePenalty, LEAD_SHOT_BRIDGE_POOR_FIRE_PENALTY);
            _poorLeadShotAimPenaltyPerDecision = Mathf.Min(_poorLeadShotAimPenaltyPerDecision, LEAD_SHOT_BRIDGE_POOR_AIM_PENALTY_PER_DECISION);
            _leadShotRewardAlignment = Mathf.Min(_leadShotRewardAlignment, LEAD_SHOT_BRIDGE_REWARD_ALIGNMENT);
            _poorLeadShotPenaltyAlignment = Mathf.Min(_poorLeadShotPenaltyAlignment, LEAD_SHOT_BRIDGE_POOR_ALIGNMENT);
            _leadShotAimRewardEpisodeCap = Mathf.Max(_leadShotAimRewardEpisodeCap, LEAD_SHOT_BRIDGE_REWARD_EPISODE_CAP);
            _leadShotAimPenaltyEpisodeCap = Mathf.Max(_leadShotAimPenaltyEpisodeCap, LEAD_SHOT_BRIDGE_PENALTY_EPISODE_CAP);
        }

        /// <summary>
        /// Stage01C3 약화 화력 브릿지에서 현재 위치 직접 조준 보상이 리드샷 학습을 덮어쓰지 않도록 리드샷 보상을 우선합니다.
        /// </summary>
        /// <param name="enabled">C3 리드샷 우선 보상 적용 여부입니다.</param>
        public void ConfigureStage01C3LeadShotPriorityRewardTuning(bool enabled)
        {
            if (!enabled)
            {
                return;
            }

            _rewardLeadShotAim = true;

            // C3 실패 로그는 직접 조준 정렬이 높지만 실제 명중률이 낮았습니다.
            // 탄속 무기 거리대에서는 직접 조준 보상을 끄고, 정책이 관측한 예측 방향을 실제 fire와 연결하도록 신호를 분리합니다.
            _rewardDirectTargetAimDuringLeadShot = false;
            _leadShotAimRewardPerDecision = Mathf.Max(_leadShotAimRewardPerDecision, STAGE01C3_LEAD_AIM_REWARD_PER_DECISION);
            _leadShotFireReward = Mathf.Max(_leadShotFireReward, STAGE01C3_LEAD_FIRE_REWARD);
            _poorLeadShotFirePenalty = Mathf.Min(_poorLeadShotFirePenalty, STAGE01C3_LEAD_POOR_FIRE_PENALTY);
            _poorLeadShotAimPenaltyPerDecision = Mathf.Min(
                _poorLeadShotAimPenaltyPerDecision,
                STAGE01C3_LEAD_POOR_AIM_PENALTY_PER_DECISION);
            _leadShotRewardAlignment = Mathf.Min(_leadShotRewardAlignment, STAGE01C3_LEAD_REWARD_ALIGNMENT);
            _poorLeadShotPenaltyAlignment = Mathf.Max(_poorLeadShotPenaltyAlignment, STAGE01C3_LEAD_POOR_ALIGNMENT);
            _leadShotAimRewardEpisodeCap = Mathf.Max(_leadShotAimRewardEpisodeCap, STAGE01C3_LEAD_REWARD_EPISODE_CAP);
            _leadShotAimPenaltyEpisodeCap = Mathf.Max(_leadShotAimPenaltyEpisodeCap, STAGE01C3_LEAD_PENALTY_EPISODE_CAP);
        }

        /// <summary>
        /// Stage02 탄약 전투에서 중간 수준의 리드샷 정렬도 실제 발사로 연결되도록 발사 압박 보상을 조정합니다.
        /// </summary>
        /// <param name="enabled">탄약 전투 발사 압박 튜닝 적용 여부입니다.</param>
        public void ConfigureAmmoFirePressureRewardTuning(bool enabled)
        {
            if (!enabled)
            {
                return;
            }

            _fireOpportunityAlignment = Mathf.Min(_fireOpportunityAlignment, AMMO_FIRE_PRESSURE_ALIGNMENT);
            _combatAimAssistWeight = Mathf.Max(_combatAimAssistWeight, AMMO_FIRE_PRESSURE_AIM_ASSIST_WEIGHT);
            _combatAimAssistAlignmentFloor = Mathf.Min(
                _combatAimAssistAlignmentFloor,
                AMMO_FIRE_PRESSURE_AIM_ASSIST_ALIGNMENT_FLOOR);
            _combatReadyFireAssistAlignment = Mathf.Min(_combatReadyFireAssistAlignment, AMMO_FIRE_PRESSURE_ALIGNMENT);
            _alignedFireOpportunityReward = Mathf.Max(_alignedFireOpportunityReward, AMMO_FIRE_PRESSURE_REWARD);
            _alignedNoFireOpportunityPenalty = Mathf.Min(_alignedNoFireOpportunityPenalty, AMMO_FIRE_PRESSURE_NO_FIRE_PENALTY);
            _combatReadyNoFirePressurePenalty = Mathf.Min(_combatReadyNoFirePressurePenalty, AMMO_FIRE_PRESSURE_READY_NO_FIRE_PENALTY);
            _combatReadyBadAimNoFirePressurePenalty = Mathf.Min(_combatReadyBadAimNoFirePressurePenalty, AMMO_FIRE_PRESSURE_BAD_AIM_NO_FIRE_PENALTY);
            _leadShotRewardAlignment = Mathf.Min(_leadShotRewardAlignment, AMMO_FIRE_PRESSURE_ALIGNMENT);
            _leadShotFireReward = Mathf.Max(_leadShotFireReward, AMMO_FIRE_PRESSURE_LEAD_FIRE_REWARD);
            _fireOpportunityRewardEpisodeCap = Mathf.Max(_fireOpportunityRewardEpisodeCap, AMMO_FIRE_PRESSURE_REWARD_EPISODE_CAP);
            _fireOpportunityPenaltyEpisodeCap = Mathf.Max(_fireOpportunityPenaltyEpisodeCap, AMMO_FIRE_PRESSURE_PENALTY_EPISODE_CAP);
        }

        /// <summary>
        /// 탄약 고갈 뒤 보급/장비 LootBox로 전환하는 브릿지 단계에서 LootBox 목표와 보급 획득 보상을 강화합니다.
        /// </summary>
        /// <param name="enabled">탄약 LootBox 브릿지 보상 튜닝 적용 여부입니다.</param>
        public void ConfigureAmmoLootBoxRewardTuning(bool enabled)
        {
            if (!enabled)
            {
                return;
            }

            _worldObjectiveRefreshSeconds = Mathf.Min(_worldObjectiveRefreshSeconds, AMMO_LOOT_BOX_OBJECTIVE_REFRESH_SECONDS);
            _lootBoxSearchRadius = Mathf.Max(_lootBoxSearchRadius, AMMO_LOOT_BOX_SEARCH_RADIUS);
            _consumableSearchRadius = Mathf.Max(_consumableSearchRadius, AMMO_LOOT_BOX_SEARCH_RADIUS);
            _ammoLootThreshold01 = Mathf.Max(_ammoLootThreshold01, AMMO_LOOT_BOX_THRESHOLD);
            _lootBoxDamageRewardScale = Mathf.Max(_lootBoxDamageRewardScale, AMMO_LOOT_BOX_DAMAGE_REWARD_SCALE);
            _lootBoxOpenedReward = Mathf.Max(_lootBoxOpenedReward, AMMO_LOOT_BOX_OPENED_REWARD);
            _supplyLootBoxOpenedReward = Mathf.Max(_supplyLootBoxOpenedReward, AMMO_LOOT_BOX_SUPPLY_OPENED_REWARD);
            _depletedAmmoLootBoxOpenedReward = Mathf.Max(_depletedAmmoLootBoxOpenedReward, AMMO_LOOT_BOX_DEPLETED_OPENED_REWARD);
            _ammoSupplyRewardScale = Mathf.Max(_ammoSupplyRewardScale, AMMO_LOOT_BOX_SUPPLY_REWARD_SCALE);
            _depletedWeaponDropReward = Mathf.Min(_depletedWeaponDropReward, AMMO_LOOT_BOX_DEPLETED_DROP_REWARD);
            _combatOnlyWeaponDistanceRewardMultiplier = Mathf.Max(
                _combatOnlyWeaponDistanceRewardMultiplier,
                AMMO_LOOT_BOX_HAND_DISTANCE_REWARD_MULTIPLIER);
            _combatOnlyWeaponDistancePenaltyMultiplier = Mathf.Max(
                _combatOnlyWeaponDistancePenaltyMultiplier,
                AMMO_LOOT_BOX_HAND_DISTANCE_PENALTY_MULTIPLIER);
            _weaponDistanceRewardEpisodeCap = Mathf.Max(
                _weaponDistanceRewardEpisodeCap,
                AMMO_LOOT_BOX_HAND_DISTANCE_REWARD_CAP);
            _weaponDistancePenaltyEpisodeCap = Mathf.Max(
                _weaponDistancePenaltyEpisodeCap,
                AMMO_LOOT_BOX_HAND_DISTANCE_PENALTY_CAP);
        }

        /// <summary>
        /// 정상 Rules 상대 단계에서 원거리 무기가 너무 가까이 붙어 맞아 죽는 패턴을 줄이도록 거리 유지와 이탈 대시 보상을 강화합니다.
        /// </summary>
        /// <param name="enabled">정상 Rules 거리/생존 보정 적용 여부입니다.</param>
        public void ConfigureFullRulesDistanceSurvivalRewardTuning(bool enabled)
        {
            if (!enabled)
            {
                return;
            }

            _rewardWeaponCombatDistance = true;
            _rewardRangedTooCloseMovementCorrection = true;
            _fireOpportunityAlignment = Mathf.Min(_fireOpportunityAlignment, 0.55f);
            _alignedFireOpportunityReward = Mathf.Max(_alignedFireOpportunityReward, 0.65f);
            _alignedNoFireOpportunityPenalty = Mathf.Min(_alignedNoFireOpportunityPenalty, -0.20f);
            _combatReadyNoFirePressurePenalty = Mathf.Min(_combatReadyNoFirePressurePenalty, -0.12f);
            _combatReadyBadAimNoFirePressurePenalty = Mathf.Min(_combatReadyBadAimNoFirePressurePenalty, -0.045f);
            _fireOpportunityRewardEpisodeCap = Mathf.Max(_fireOpportunityRewardEpisodeCap, 40f);
            _fireOpportunityPenaltyEpisodeCap = Mathf.Max(_fireOpportunityPenaltyEpisodeCap, 18f);
            _combatOnlyWeaponDistanceRewardMultiplier = Mathf.Max(_combatOnlyWeaponDistanceRewardMultiplier, FULL_RULES_DISTANCE_REWARD_MULTIPLIER);
            _combatOnlyWeaponDistancePenaltyMultiplier = Mathf.Max(_combatOnlyWeaponDistancePenaltyMultiplier, FULL_RULES_DISTANCE_PENALTY_MULTIPLIER);
            _combatOnlySelfDamagePenaltyMultiplier = Mathf.Max(_combatOnlySelfDamagePenaltyMultiplier, FULL_RULES_SELF_DAMAGE_PENALTY_MULTIPLIER);
            _weaponDistanceRewardEpisodeCap = Mathf.Max(_weaponDistanceRewardEpisodeCap, FULL_RULES_DISTANCE_REWARD_EPISODE_CAP);
            _weaponDistancePenaltyEpisodeCap = Mathf.Max(_weaponDistancePenaltyEpisodeCap, FULL_RULES_DISTANCE_PENALTY_EPISODE_CAP);
            _rangedTooCloseRetreatRewardPerDecision = Mathf.Max(_rangedTooCloseRetreatRewardPerDecision, FULL_RULES_TOO_CLOSE_RETREAT_REWARD);
            _rangedTooCloseAdvancePenaltyPerDecision = Mathf.Min(_rangedTooCloseAdvancePenaltyPerDecision, FULL_RULES_TOO_CLOSE_ADVANCE_PENALTY);
            _rangedTooCloseStatePenaltyPerDecision = Mathf.Min(_rangedTooCloseStatePenaltyPerDecision, FULL_RULES_TOO_CLOSE_STATE_PENALTY);
            _usefulDashReward = Mathf.Max(_usefulDashReward, FULL_RULES_USEFUL_DASH_REWARD);
            _wastedDashPenalty = Mathf.Min(_wastedDashPenalty, FULL_RULES_WASTED_DASH_PENALTY);
            _dashRewardEpisodeCap = Mathf.Max(_dashRewardEpisodeCap, FULL_RULES_DASH_REWARD_EPISODE_CAP);
            _criticalCombatRetreatHealth01 = Mathf.Min(Mathf.Max(_criticalCombatRetreatHealth01, 0.35f), 0.35f);
            _criticalCombatRetreatReleaseHealth01 = Mathf.Min(Mathf.Max(_criticalCombatRetreatReleaseHealth01, 0.5f), 0.5f);
        }

        /// <summary>
        /// 통합 전투 단계에서 정책이 보이는 전투 타겟을 조준/발사하지 못하거나 과근접으로 붕괴하는 구간을 로직으로 보정합니다.
        /// </summary>
        /// <param name="enabled">통합 전투 로직 브릿지 적용 여부입니다.</param>
        public void ConfigureFullMatchCombatLogicBridge(bool enabled)
        {
            _useFullMatchCombatLogicBridge = enabled;
            if (!enabled)
            {
                return;
            }

            _useCombatAimAssist = true;
            _useCombatReadyFireAssist = true;
            _useCombatMovementAssist = true;
            _useCompactRangedCombatDistanceBand = true;
            _combatAimAssistWeight = Mathf.Max(_combatAimAssistWeight, STAGE07_COMBAT_AIM_ASSIST_WEIGHT);
            _combatMovementAssistWeight = Mathf.Max(_combatMovementAssistWeight, 1f);
            _combatReadyFireAssistAlignment = Mathf.Min(_combatReadyFireAssistAlignment, STAGE07_FIRE_ALIGNMENT);
            _criticalCombatRetreatHealth01 = Mathf.Min(Mathf.Max(_criticalCombatRetreatHealth01, 0.35f), 0.35f);
            _criticalCombatRetreatReleaseHealth01 = Mathf.Min(Mathf.Max(_criticalCombatRetreatReleaseHealth01, 0.5f), 0.5f);
        }

        /// <summary>
        /// Stage01 Basic/C3 혼합 학습에서 D 전투 압력에 밀려 기본 조준/발사율이 붕괴되지 않도록 보상 신호만 강화합니다.
        /// </summary>
        /// <param name="enabled">Basic/C3 조준·발사 보존 보상 적용 여부입니다.</param>
        public void ConfigureStage01BasicAimFirePreserveRewardTuning(bool enabled)
        {
            if (!enabled)
            {
                return;
            }

            _rewardTargetAimAlignment = true;
            _rewardDirectTargetAimDuringLeadShot = true;
            _targetAimRewardPerDecision = Mathf.Max(
                _targetAimRewardPerDecision,
                STAGE01_BASIC_AIM_PRESERVE_TARGET_REWARD_PER_DECISION);
            _targetAimFireReward = Mathf.Max(_targetAimFireReward, STAGE01_BASIC_AIM_PRESERVE_TARGET_FIRE_REWARD);
            _poorTargetAimFirePenalty = Mathf.Min(_poorTargetAimFirePenalty, STAGE01_BASIC_AIM_PRESERVE_POOR_FIRE_PENALTY);
            _poorTargetAimPenaltyPerDecision = Mathf.Min(
                _poorTargetAimPenaltyPerDecision,
                STAGE01_BASIC_AIM_PRESERVE_POOR_AIM_PENALTY_PER_DECISION);
            _targetAimRewardAlignment = Mathf.Max(
                _targetAimRewardAlignment,
                STAGE01_BASIC_AIM_PRESERVE_REWARD_ALIGNMENT);
            _poorTargetAimPenaltyAlignment = Mathf.Max(
                _poorTargetAimPenaltyAlignment,
                STAGE01_BASIC_AIM_PRESERVE_POOR_ALIGNMENT);
            _targetAimRewardEpisodeCap = Mathf.Max(_targetAimRewardEpisodeCap, STAGE01_BASIC_AIM_PRESERVE_REWARD_EPISODE_CAP);
            _targetAimPenaltyEpisodeCap = Mathf.Max(_targetAimPenaltyEpisodeCap, STAGE01_BASIC_AIM_PRESERVE_PENALTY_EPISODE_CAP);
            _rewardFireOpportunity = true;
            _fireOpportunityAlignment = Mathf.Max(_fireOpportunityAlignment, STAGE01_BASIC_FIRE_PRESERVE_ALIGNMENT);
            _alignedFireOpportunityReward = Mathf.Max(_alignedFireOpportunityReward, STAGE01_BASIC_FIRE_PRESERVE_REWARD);
            _alignedNoFireOpportunityPenalty = Mathf.Min(_alignedNoFireOpportunityPenalty, STAGE01_BASIC_FIRE_PRESERVE_NO_FIRE_PENALTY);
            _combatReadyNoFirePressurePenalty = Mathf.Min(
                _combatReadyNoFirePressurePenalty,
                STAGE01_BASIC_FIRE_PRESERVE_READY_NO_FIRE_PENALTY);
            _combatReadyBadAimNoFirePressurePenalty = Mathf.Min(
                _combatReadyBadAimNoFirePressurePenalty,
                STAGE01_BASIC_FIRE_PRESERVE_BAD_AIM_NO_FIRE_PENALTY);
            _fireOpportunityRewardEpisodeCap = Mathf.Max(_fireOpportunityRewardEpisodeCap, STAGE01_BASIC_FIRE_PRESERVE_REWARD_EPISODE_CAP);
            _fireOpportunityPenaltyEpisodeCap = Mathf.Max(_fireOpportunityPenaltyEpisodeCap, STAGE01_BASIC_FIRE_PRESERVE_PENALTY_EPISODE_CAP);
        }

        /// <summary>
        /// Stage01D 정상 Rules 전투에서 리드샷 fire pressure를 유지하면서 직접 타겟 조준 정렬을 보존하도록 보상 신호만 강화합니다.
        /// </summary>
        /// <param name="enabled">Stage01D 조준 polish 보상 적용 여부입니다.</param>
        public void ConfigureStage01DFullRulesAimPolishRewardTuning(bool enabled)
        {
            if (!enabled)
            {
                return;
            }

            _rewardTargetAimAlignment = true;
            _rewardDirectTargetAimDuringLeadShot = true;
            _targetAimRewardPerDecision = Mathf.Max(
                _targetAimRewardPerDecision,
                STAGE01D_AIM_POLISH_TARGET_REWARD_PER_DECISION);
            _targetAimFireReward = Mathf.Max(_targetAimFireReward, STAGE01D_AIM_POLISH_TARGET_FIRE_REWARD);
            _poorTargetAimFirePenalty = Mathf.Min(_poorTargetAimFirePenalty, STAGE01D_AIM_POLISH_POOR_FIRE_PENALTY);
            _poorTargetAimPenaltyPerDecision = Mathf.Min(
                _poorTargetAimPenaltyPerDecision,
                STAGE01D_AIM_POLISH_POOR_AIM_PENALTY_PER_DECISION);
            _targetAimRewardAlignment = Mathf.Max(
                _targetAimRewardAlignment,
                STAGE01D_AIM_POLISH_REWARD_ALIGNMENT);
            _poorTargetAimPenaltyAlignment = Mathf.Max(
                _poorTargetAimPenaltyAlignment,
                STAGE01D_AIM_POLISH_POOR_ALIGNMENT);
            _targetAimRewardEpisodeCap = Mathf.Max(_targetAimRewardEpisodeCap, STAGE01D_AIM_POLISH_REWARD_EPISODE_CAP);
            _targetAimPenaltyEpisodeCap = Mathf.Max(_targetAimPenaltyEpisodeCap, STAGE01D_AIM_POLISH_PENALTY_EPISODE_CAP);
        }

        /// <summary>
        /// LootBox를 연 뒤 획득한 무기로 전투에 복귀하는 Stage07에서 발사 압박과 무기별 거리 유지 신호를 강화합니다.
        /// </summary>
        /// <param name="enabled">Stage07 통합 전투 보상 보정 적용 여부입니다.</param>
        public void ConfigureStage07LootCombatRewardTuning(bool enabled)
        {
            if (!enabled)
            {
                return;
            }

            _useCombatOnlyRewardTuning = true;
            _rewardLeadShotAim = true;
            _rewardFireOpportunity = true;
            _rewardWeaponCombatDistance = true;
            _rewardRangedTooCloseMovementCorrection = true;
            _useCompactRangedCombatDistanceBand = true;
            _useCombatMovementAssist = true;
            _combatMovementAssistWeight = Mathf.Max(_combatMovementAssistWeight, 0.9f);
            _useCombatAimAssist = true;
            _combatAimAssistWeight = Mathf.Max(_combatAimAssistWeight, STAGE07_COMBAT_AIM_ASSIST_WEIGHT);
            _combatAimAssistAlignmentFloor = Mathf.Min(
                _combatAimAssistAlignmentFloor,
                STAGE07_COMBAT_AIM_ASSIST_ALIGNMENT_FLOOR);
            _useCombatReadyFireAssist = true;
            _combatReadyFireAssistAlignment = Mathf.Min(_combatReadyFireAssistAlignment, STAGE07_FIRE_ALIGNMENT);

            // Stage07은 LootBox 경로 보상도 필요하므로 전투 전용 튜닝을 켜더라도 월드 목적지 보상은 유지합니다.
            _combatOnlyWorldObjectiveRewardMultiplier = Mathf.Max(
                _combatOnlyWorldObjectiveRewardMultiplier,
                STAGE07_WORLD_OBJECTIVE_REWARD_MULTIPLIER);
            _worldObjectivePathProgressRewardScale = Mathf.Max(
                _worldObjectivePathProgressRewardScale,
                STAGE07_WORLD_OBJECTIVE_PATH_REWARD_SCALE);
            _worldObjectivePathProgressRewardEpisodeCap = Mathf.Max(
                _worldObjectivePathProgressRewardEpisodeCap,
                STAGE07_WORLD_OBJECTIVE_PATH_REWARD_CAP);
            _lootBoxDamageRewardScale = Mathf.Max(_lootBoxDamageRewardScale, STAGE07_LOOT_BOX_DAMAGE_REWARD_SCALE);
            _lootBoxOpenedReward = Mathf.Max(_lootBoxOpenedReward, STAGE07_LOOT_BOX_OPENED_REWARD);
            _firstWeaponPickupReward = Mathf.Max(_firstWeaponPickupReward, STAGE07_FIRST_WEAPON_PICKUP_REWARD);
            _lootBoxRewardEpisodeCap = Mathf.Max(_lootBoxRewardEpisodeCap, STAGE07_LOOT_BOX_REWARD_CAP);
            _weaponPickupRewardEpisodeCap = Mathf.Max(_weaponPickupRewardEpisodeCap, STAGE07_WEAPON_PICKUP_REWARD_CAP);
            _combatOnlyTargetPathRewardMultiplier = Mathf.Max(_combatOnlyTargetPathRewardMultiplier, 0.35f);
            _combatOnlyFireRewardMultiplier = Mathf.Max(_combatOnlyFireRewardMultiplier, 7f);
            _combatOnlyNoFirePenaltyMultiplier = Mathf.Max(_combatOnlyNoFirePenaltyMultiplier, 4f);
            _combatOnlyWeaponDistanceRewardMultiplier = Mathf.Max(
                _combatOnlyWeaponDistanceRewardMultiplier,
                STAGE07_DISTANCE_REWARD_MULTIPLIER);
            _combatOnlyWeaponDistancePenaltyMultiplier = Mathf.Max(
                _combatOnlyWeaponDistancePenaltyMultiplier,
                STAGE07_DISTANCE_PENALTY_MULTIPLIER);

            _fireOpportunityAlignment = Mathf.Min(_fireOpportunityAlignment, STAGE07_FIRE_ALIGNMENT);
            _alignedFireOpportunityReward = Mathf.Max(_alignedFireOpportunityReward, STAGE07_ALIGNED_FIRE_REWARD);
            _alignedNoFireOpportunityPenalty = Mathf.Min(_alignedNoFireOpportunityPenalty, STAGE07_NO_FIRE_PENALTY);
            _combatReadyNoFirePressurePenalty = Mathf.Min(_combatReadyNoFirePressurePenalty, STAGE07_READY_NO_FIRE_PENALTY);
            _combatReadyBadAimNoFirePressurePenalty = Mathf.Min(_combatReadyBadAimNoFirePressurePenalty, STAGE07_BAD_AIM_NO_FIRE_PENALTY);
            _leadShotRewardAlignment = Mathf.Min(_leadShotRewardAlignment, STAGE07_FIRE_ALIGNMENT);
            _leadShotFireReward = Mathf.Max(_leadShotFireReward, STAGE07_LEAD_FIRE_REWARD);
            _fireOpportunityRewardEpisodeCap = Mathf.Max(_fireOpportunityRewardEpisodeCap, STAGE07_FIRE_REWARD_CAP);
            _fireOpportunityPenaltyEpisodeCap = Mathf.Max(_fireOpportunityPenaltyEpisodeCap, STAGE07_FIRE_PENALTY_CAP);

            _weaponDistanceRewardPerDecision = Mathf.Max(_weaponDistanceRewardPerDecision, STAGE07_DISTANCE_REWARD);
            _weaponDistancePenaltyPerDecision = Mathf.Min(_weaponDistancePenaltyPerDecision, STAGE07_DISTANCE_PENALTY);
            _weaponDistanceTolerance = Mathf.Max(_weaponDistanceTolerance, STAGE07_DISTANCE_TOLERANCE);
            _weaponDistanceRewardEpisodeCap = Mathf.Max(_weaponDistanceRewardEpisodeCap, STAGE07_DISTANCE_REWARD_CAP);
            _weaponDistancePenaltyEpisodeCap = Mathf.Max(_weaponDistancePenaltyEpisodeCap, STAGE07_DISTANCE_PENALTY_CAP);
            _rangedTooCloseRetreatRewardPerDecision = Mathf.Max(_rangedTooCloseRetreatRewardPerDecision, STAGE07_RANGED_RETREAT_REWARD);
            _rangedTooCloseAdvancePenaltyPerDecision = Mathf.Min(_rangedTooCloseAdvancePenaltyPerDecision, STAGE07_RANGED_ADVANCE_PENALTY);
            _rangedTooCloseStatePenaltyPerDecision = Mathf.Min(
                _rangedTooCloseStatePenaltyPerDecision,
                STAGE07_RANGED_TOO_CLOSE_STATE_PENALTY);
            _rangedTooCloseZeroMovePenaltyMultiplier = Mathf.Max(
                _rangedTooCloseZeroMovePenaltyMultiplier,
                STAGE07_RANGED_TOO_CLOSE_ZERO_MOVE_PENALTY_MULTIPLIER);
            _mapLimitRewardEpisodeCap = Mathf.Max(_mapLimitRewardEpisodeCap, STAGE07_MAP_LIMIT_REWARD_CAP);
            _mapLimitPenaltyEpisodeCap = Mathf.Max(_mapLimitPenaltyEpisodeCap, STAGE07_MAP_LIMIT_PENALTY_CAP);
            _mapLimitPenaltyMultiplier = Mathf.Max(_mapLimitPenaltyMultiplier, STAGE07_MAP_LIMIT_PENALTY_MULTIPLIER);
        }

        /// <summary>
        /// Stage07 후반부인 드랍 무기 접근 및 pickup action 전이를 집중 학습할지 설정합니다.
        /// </summary>
        /// <param name="enabled">무기 없는 상태를 LootBox 개방 직후처럼 취급할지 여부입니다.</param>
        public void ConfigureStage07PostLootPickupFocus(bool enabled)
        {
            _stage07PostLootPickupFocus = enabled;
        }

        /// <summary>
        /// 몹 처치와 카드 획득 학습 단계에서 몹 목적지 접근·조준·발사 신호를 강화합니다.
        /// </summary>
        /// <param name="enabled">몹/카드 학습 보정 적용 여부입니다.</param>
        public void ConfigureMobCardTrainingRewardTuning(bool enabled)
        {
            _prioritizeMobWorldObjective = enabled;
            _grantTrainingCardStackOnMobKill = enabled;
            if (!enabled)
            {
                return;
            }

            ConfigureStage07LootCombatRewardTuning(true);
            _combatOnlyWorldObjectiveRewardMultiplier = Mathf.Max(_combatOnlyWorldObjectiveRewardMultiplier, 2.0f);
            _worldObjectivePathProgressRewardScale = Mathf.Max(_worldObjectivePathProgressRewardScale, 0.006f);
            _worldObjectivePathProgressRewardEpisodeCap = Mathf.Max(_worldObjectivePathProgressRewardEpisodeCap, 2.5f);
            _combatOnlyFireRewardMultiplier = Mathf.Max(_combatOnlyFireRewardMultiplier, 8f);
            _combatOnlyNoFirePenaltyMultiplier = Mathf.Max(_combatOnlyNoFirePenaltyMultiplier, 5f);
        }

        /// <summary>
        /// 맵 제한·사격선 차단 학습 보상을 강화합니다.
        /// </summary>
        /// <param name="enabled">맵 제한 학습 보정 적용 여부입니다.</param>
        public void ConfigureMapConstraintRewardTuning(bool enabled)
        {
            if (!enabled)
            {
                return;
            }

            _useCombatOnlyRewardTuning = true;
            _rewardLeadShotAim = true;
            _rewardFireOpportunity = true;
            _rewardWeaponCombatDistance = true;
            _rewardRangedTooCloseMovementCorrection = true;
            _useCompactRangedCombatDistanceBand = true;
            _rewardMapConstraintCombatMovement = true;

            _mapLimitRewardMultiplier = Mathf.Max(_mapLimitRewardMultiplier, MAP_CONSTRAINT_REWARD_MULTIPLIER);
            _mapLimitPenaltyMultiplier = Mathf.Max(_mapLimitPenaltyMultiplier, MAP_CONSTRAINT_PENALTY_MULTIPLIER);
            _mapLimitRewardEpisodeCap = Mathf.Max(_mapLimitRewardEpisodeCap, MAP_CONSTRAINT_REWARD_CAP);
            _mapLimitPenaltyEpisodeCap = Mathf.Max(_mapLimitPenaltyEpisodeCap, MAP_CONSTRAINT_PENALTY_CAP);

            _combatOnlyDamageRewardScaleMultiplier = Mathf.Max(_combatOnlyDamageRewardScaleMultiplier, 3.0f);
            _combatOnlyTargetHitRewardMultiplier = Mathf.Max(_combatOnlyTargetHitRewardMultiplier, 4.5f);
            _combatOnlySelfDamagePenaltyMultiplier = Mathf.Max(_combatOnlySelfDamagePenaltyMultiplier, 0.8f);
            _combatOnlyAimRewardMultiplier = Mathf.Max(_combatOnlyAimRewardMultiplier, 2.5f);
            _combatOnlyFireRewardMultiplier = Mathf.Max(_combatOnlyFireRewardMultiplier, 8.0f);
            _combatOnlyNoFirePenaltyMultiplier = Mathf.Max(_combatOnlyNoFirePenaltyMultiplier, 5.0f);
            _combatOnlyWeaponDistanceRewardMultiplier = Mathf.Max(_combatOnlyWeaponDistanceRewardMultiplier, FULL_RULES_DISTANCE_REWARD_MULTIPLIER);
            _combatOnlyWeaponDistancePenaltyMultiplier = Mathf.Max(_combatOnlyWeaponDistancePenaltyMultiplier, FULL_RULES_DISTANCE_PENALTY_MULTIPLIER);
            _combatOnlyWorldObjectiveRewardMultiplier = Mathf.Max(
                _combatOnlyWorldObjectiveRewardMultiplier,
                MAP_CONSTRAINT_WORLD_OBJECTIVE_REWARD_MULTIPLIER);

            _fireOpportunityAlignment = Mathf.Min(_fireOpportunityAlignment, 0.55f);
            _combatReadyFireAssistAlignment = Mathf.Min(_combatReadyFireAssistAlignment, 0.55f);
            _alignedFireOpportunityReward = Mathf.Max(_alignedFireOpportunityReward, 0.75f);
            _alignedNoFireOpportunityPenalty = Mathf.Min(_alignedNoFireOpportunityPenalty, -0.22f);
            _combatReadyNoFirePressurePenalty = Mathf.Min(_combatReadyNoFirePressurePenalty, -0.12f);
            _combatReadyBadAimNoFirePressurePenalty = Mathf.Min(_combatReadyBadAimNoFirePressurePenalty, -0.045f);
            _leadShotRewardAlignment = Mathf.Min(_leadShotRewardAlignment, 0.55f);
            _leadShotFireReward = Mathf.Max(_leadShotFireReward, 0.42f);
            _fireOpportunityRewardEpisodeCap = Mathf.Max(_fireOpportunityRewardEpisodeCap, 45f);
            _fireOpportunityPenaltyEpisodeCap = Mathf.Max(_fireOpportunityPenaltyEpisodeCap, 24f);
            _leadShotAimRewardEpisodeCap = Mathf.Max(_leadShotAimRewardEpisodeCap, 14f);
            _leadShotAimPenaltyEpisodeCap = Mathf.Max(_leadShotAimPenaltyEpisodeCap, 10f);
            _weaponDistanceRewardEpisodeCap = Mathf.Max(_weaponDistanceRewardEpisodeCap, FULL_RULES_DISTANCE_REWARD_EPISODE_CAP);
            _weaponDistancePenaltyEpisodeCap = Mathf.Max(_weaponDistancePenaltyEpisodeCap, FULL_RULES_DISTANCE_PENALTY_EPISODE_CAP);
            _rangedTooCloseRetreatRewardPerDecision = Mathf.Max(_rangedTooCloseRetreatRewardPerDecision, FULL_RULES_TOO_CLOSE_RETREAT_REWARD);
            _rangedTooCloseAdvancePenaltyPerDecision = Mathf.Min(_rangedTooCloseAdvancePenaltyPerDecision, FULL_RULES_TOO_CLOSE_ADVANCE_PENALTY);
            _rangedTooCloseStatePenaltyPerDecision = Mathf.Min(_rangedTooCloseStatePenaltyPerDecision, FULL_RULES_TOO_CLOSE_STATE_PENALTY);
            _criticalCombatRetreatHealth01 = Mathf.Min(Mathf.Max(_criticalCombatRetreatHealth01, 0.35f), 0.35f);
            _criticalCombatRetreatReleaseHealth01 = Mathf.Min(Mathf.Max(_criticalCombatRetreatReleaseHealth01, 0.5f), 0.5f);
        }

        /// <summary>
        /// 정책 이동이 막힌 경우에 한정한 로직 우회 적용 여부를 설정합니다.
        /// </summary>
        /// <param name="enabled">막힌 이동 로직 우회를 적용할지 여부입니다.</param>
        public void ConfigureMapLimitBlockedMoveLogicDetour(bool enabled)
        {
            _enableMapLimitLogicDetour = enabled;
        }

        /// <summary>
        /// 전투 조준 action을 타겟/리드샷 기준 좌표계로 해석할지 설정합니다.
        /// </summary>
        /// <param name="enabled">타겟 기준 조준 action 사용 여부입니다.</param>
        public void ConfigureTargetRelativeCombatAimActions(bool enabled)
        {
            _useTargetRelativeCombatAimActions = enabled;
        }

        /// <summary>
        /// 발사/탄약 전이 브릿지에서 이동 정책을 고정해 조준/발사 학습 신호를 분리합니다.
        /// </summary>
        /// <param name="enabled">보이는 적과 교전 중 이동 action을 무시할지 여부입니다.</param>
        public void ConfigureCombatMovementFreezeForFireBridge(bool enabled)
        {
            _freezeCombatMovementForFireBridge = enabled;
            if (enabled)
            {
                _semiAutoFireIntentBufferSeconds = Mathf.Max(_semiAutoFireIntentBufferSeconds, FIRE_BRIDGE_SEMI_AUTO_INTENT_SECONDS);
                _fullAutoFireIntentBufferSeconds = Mathf.Max(_fullAutoFireIntentBufferSeconds, FIRE_BRIDGE_SEMI_AUTO_INTENT_SECONDS);
            }
        }

        /// <summary>
        /// 커리큘럼 단계별로 Dash action branch 사용 여부를 설정합니다.
        /// </summary>
        /// <param name="enabled">Dash action branch를 선택 가능하게 할지 여부입니다.</param>
        public void ConfigureDashActionAvailability(bool enabled)
        {
            _allowDashAction = enabled;
        }

        /// <summary>
        /// 커리큘럼 단계별로 Reload action branch 사용 여부를 설정합니다.
        /// </summary>
        /// <param name="enabled">Reload action branch를 선택 가능하게 할지 여부입니다.</param>
        public void ConfigureReloadActionAvailability(bool enabled)
        {
            _allowReloadAction = enabled;
        }

        /// <summary>
        /// 커리큘럼 단계별로 Skill action branch 사용 여부를 설정합니다.
        /// </summary>
        /// <param name="enabled">Skill action branch를 선택 가능하게 할지 여부입니다.</param>
        public void ConfigureSkillActionAvailability(bool enabled)
        {
            _allowSkillAction = enabled;
            if (enabled)
            {
                return;
            }

            ResetSkillActionLatchState();
            _lastSkillUseRequestHadUsefulContext = false;
        }

        /// <summary>
        /// 정책 명령을 덮어쓰는 기존 규칙 기반 전투 보조 사용 여부를 설정합니다.
        /// </summary>
        /// <param name="enabled">규칙 기반 명령 보조 사용 여부입니다.</param>
        public void ConfigureLegacyPolicyCommandAssists(bool enabled)
        {
            _enableLegacyPolicyCommandAssists = enabled;
        }

        /// <summary>
        /// 정책 이동을 덮어쓰는 기존 NavMesh 경로 보조 사용 여부를 설정합니다.
        /// </summary>
        /// <param name="enabled">NavMesh 명령 보조 사용 여부입니다.</param>
        public void ConfigureLegacyPolicyNavigationAssists(bool enabled)
        {
            _enableLegacyPolicyNavigationAssists = enabled;
        }

        /// <summary>
        /// 이동만 로직/NavMesh 기반으로 덮어쓸지 설정합니다.
        /// </summary>
        /// <param name="enabled">이동 로직 덮어쓰기 사용 여부입니다.</param>
        public void ConfigureLogicMovementOverride(bool enabled)
        {
            _useLogicMovementOverride = enabled;
        }

        /// <summary>
        /// 우선 대상 위치를 NavMesh/월드 목적지 힌트로 사용할지 설정합니다.
        /// </summary>
        /// <param name="enabled">우선 대상 이동 힌트 사용 여부입니다.</param>
        public void ConfigurePreferredTargetNavigationHint(bool enabled)
        {
            _usePreferredTargetNavigationHint = enabled;
        }

        /// <summary>
        /// 정책 ObjectiveIntent 없이 기존 우선순위 코드가 월드 목적지를 자동 선택하는 보조 사용 여부를 설정합니다.
        /// </summary>
        /// <param name="enabled">기존 월드 목적지 자동 선택 보조 사용 여부입니다.</param>
        public void ConfigureLegacyPolicyWorldObjectiveAssists(bool enabled)
        {
            _enableLegacyPolicyWorldObjectiveAssists = enabled;
            if (!enabled && !IsWorldObjectiveCommitLocked())
            {
                ClearWorldObjective();
            }
        }

        /// <summary>
        /// 정책 입력 없이 주변 아이템을 자동 회수하는 기존 보조 사용 여부를 설정합니다.
        /// </summary>
        /// <param name="enabled">기존 자동 아이템 회수 보조 사용 여부입니다.</param>
        public void ConfigureLegacyPolicyPickupAssists(bool enabled)
        {
            _enableLegacyPolicyPickupAssists = enabled;
        }

        /// <summary>
        /// 규칙 기반 action mask 사용 여부를 설정합니다.
        /// </summary>
        /// <param name="enabled">규칙 기반 action mask 사용 여부입니다.</param>
        public void ConfigurePolicyActionMasks(bool enabled)
        {
            _enablePolicyActionMasks = enabled;
        }

        /// <summary>
        /// 정책 입력을 억제하는 기존 안전 게이트 사용 여부를 설정합니다.
        /// </summary>
        /// <param name="enabled">기존 입력 안전 게이트 사용 여부입니다.</param>
        public void ConfigureLegacyPolicyInputSafetyGates(bool enabled)
        {
            _enableLegacyPolicyInputSafetyGates = enabled;
        }

        /// <summary>
        /// 스킬 입력과 일반 공격 입력이 동시에 들어올 때 기존 방식으로 일반 공격을 끄는 보정 사용 여부를 설정합니다.
        /// </summary>
        /// <param name="enabled">기존 공격 채널 중재 보정 사용 여부입니다.</param>
        public void ConfigureLegacyAttackChannelArbitration(bool enabled)
        {
            _enableLegacyAttackChannelArbitration = enabled;
        }

        /// <summary>
        /// 기존 발사 의도 버퍼 사용 여부를 설정합니다.
        /// </summary>
        /// <param name="enabled">발사 의도 버퍼 사용 여부입니다.</param>
        public void ConfigureLegacyFireIntentBuffers(bool enabled)
        {
            _enableLegacyFireIntentBuffers = enabled;
            if (!enabled)
            {
                ConsumeSemiAutoFireIntentBuffer();
                ConsumeFullAutoFireIntentBuffer();
            }
        }

        /// <summary>
        /// 기존 발사 입력 자동 pulse 보정을 사용할지 설정합니다.
        /// </summary>
        /// <param name="enabled">기존 발사 입력 어댑터 사용 여부입니다.</param>
        public void ConfigureLegacyFireInputAdapters(bool enabled)
        {
            _enableLegacyFireInputAdapters = enabled;
        }

        /// <summary>
        /// 기존 스킬 입력 자동 재시도/자동 release 보정을 사용할지 설정합니다.
        /// </summary>
        /// <param name="enabled">기존 스킬 입력 어댑터 사용 여부입니다.</param>
        public void ConfigureLegacySkillInputAdapters(bool enabled)
        {
            _enableLegacySkillInputAdapters = enabled;
            if (!enabled)
            {
                _skillActionAutoReleasedForCurrentHold = false;
            }
        }

        /// <summary>
        /// Heuristic/DemonstrationRecorder 모드에서 ML 액션을 채울 teacher 명령 소스를 설정합니다.
        /// </summary>
        /// <param name="teacherCommandSourceBehaviour">`IBotCommandSource`를 구현한 규칙 기반 명령 소스입니다.</param>
        public void ConfigureHeuristicTeacher(MonoBehaviour teacherCommandSourceBehaviour)
        {
            _heuristicTeacherCommandSourceBehaviour = teacherCommandSourceBehaviour;
            _heuristicTeacherCommandSource = ResolveHeuristicTeacherCommandSource(teacherCommandSourceBehaviour);
        }

        /// <summary>
        /// 다음 장비 확인 시 시작 무기를 다시 선택하도록 예약합니다.
        /// </summary>
        public void PrepareStartingWeaponForEpisode()
        {
            _forceStartingWeaponRefresh = ShouldRefreshStartingWeaponForEpisode();
            _ammoSettingApplied = false;
            ResetCommandStateForEpisode();
            ResetTargetMemoryForEpisode();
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
            _smoothedMoveDirection = Vector3.zero;
            _smoothedCombatAimDirection = Vector3.zero;
            _lastNonZeroMoveDirection = Vector3.zero;
            _wasTargetVisibleLastDecision = false;
            _wasAimingLastDecision = false;
            ResetSkillActionLatchState();
            _lastPolicyFireActionHeld = false;
            _lastRawPolicyFireRequest = false;
            _lastRawPolicySkillRequest = false;
            _hasLastPolicyMoveDirectionForReward = false;
            _lastPolicyMoveDirectionForReward = Vector3.zero;
            _semiAutoFireIntentExpireTime = 0f;
            _fullAutoFireIntentExpireTime = 0f;
            _lastSkillUseRequestHadUsefulContext = false;
            _lastPolicyCombatAimDirection = Vector3.zero;
            _hasLastPolicyCombatAimDirection = false;
            _ignoredDepletedWeaponItemObjectId = 0;
            _needsReplacementWeaponAfterAmmoDepletion = false;
            _aimController?.ApplyServerBotCommand(_lastCommandFrame);
        }

        private void ResetTargetMemoryForEpisode()
        {
            _visibleTargetCombat = null;
            _nextTargetSearchTime = 0f;
            _visibleTargetLockUntilTime = 0f;
            _lastKnownVisibleTargetPosition = Vector3.zero;
            _hasLastKnownVisibleTargetPosition = false;
            _lastKnownVisibleTargetTime = 0f;
            _trackedTargetCombat = null;
            _trackedTargetPosition = Vector3.zero;
            _trackedTargetTime = 0f;
            _trackedTargetVelocity = Vector3.zero;
        }

        #endregion

        #region Gameplay Command

        private void TickServerGameplayCommand()
        {
            InitializeComponents();

            if (_aimController == null || _ownCombat == null || !_ownCombat.IsServerInitialized)
            {
                return;
            }

            if (!_ownCombat.IsAlive)
            {
                ResetCommandStateForEpisode();
                return;
            }

            ApplyAmmoSettingIfNeeded();
            EnsureWeaponEquipped(out WeaponData weaponData);
            PlayerCombat visibleTarget = RefreshVisibleTarget(weaponData);
            if (_needsReplacementWeaponAfterAmmoDepletion && visibleTarget != null && !HasRealWeaponEquipped())
            {
                _episodeAmmoRecoveryHandCombatDecisionCount++;
            }

            if (visibleTarget != null
                && ShouldClearWorldObjectiveForVisibleTarget(_lastCommandFrame)
                && !ShouldSuppressVisibleTargetCombatRewardForObjective(_lastCommandFrame, weaponData)
                && !IsMobDamageRetaliationActive())
            {
                ClearWorldObjective();
                ResetWorldObjectivePathProgressBaseline();
            }
            else
            {
                _smoothedCombatAimDirection = Vector3.zero;
                if (_enableLegacyPolicyWorldObjectiveAssists)
                {
                    RefreshWorldObjectiveIfNeeded(weaponData, visibleTarget);
                }
            }

            _aimController.ApplyServerBotCommand(_lastCommandFrame);
            ClearPolicyOneShotInputs();
        }

        private bool ShouldClearWorldObjectiveForVisibleTarget(BotCommandFrame commandFrame)
        {
            if (_enableLegacyPolicyWorldObjectiveAssists)
            {
                return true;
            }

            BotPolicyObjectiveIntent objectiveIntent = (BotPolicyObjectiveIntent)commandFrame.ObjectiveIntentValue;
            return objectiveIntent is BotPolicyObjectiveIntent.None or BotPolicyObjectiveIntent.CombatTarget;
        }

        private bool ShouldSuppressVisibleTargetCombatRewardForObjective(BotCommandFrame commandFrame, WeaponData weaponData)
        {
            if (_enableLegacyPolicyWorldObjectiveAssists)
            {
                return ShouldPrioritizeSupplyNavigation(weaponData);
            }

            BotPolicyObjectiveIntent objectiveIntent = (BotPolicyObjectiveIntent)commandFrame.ObjectiveIntentValue;
            return objectiveIntent is not (BotPolicyObjectiveIntent.None or BotPolicyObjectiveIntent.CombatTarget);
        }

        private BotCommandFrame ConvertActionsToCommand(ActionBuffers actions, PlayerCombat visibleTarget, WeaponData weaponData)
        {
            GunData gunData = weaponData as GunData;
            ActionSegment<float> continuousActions = actions.ContinuousActions;
            ActionSegment<int> discreteActions = actions.DiscreteActions;
            Vector3 moveDirection = ReadMoveVector(continuousActions, CONTINUOUS_MOVE_X, CONTINUOUS_MOVE_Z);
            BotPolicyObjectiveIntent objectiveIntent = ResolveStage07SupplyBridgePolicyObjectiveIntent(
                ReadPolicyObjectiveIntent(discreteActions));
            objectiveIntent = ResolveVisibleCombatPriorityObjectiveIntent(visibleTarget, weaponData, objectiveIntent);
            TryApplyPolicyCardSelection(ReadPolicyCardSelection(discreteActions));
            bool pickupRequested = ReadDiscrete(discreteActions, DISCRETE_PICKUP)
                                   || ShouldInferStage07PostLootWeaponPickupRequest(weaponData);
            TryApplyPolicyPickupRequest(pickupRequested);
            bool hasNavigationTarget = TryResolveNavigationTargetPosition(
                visibleTarget,
                weaponData,
                objectiveIntent,
                out Vector3 navigationTargetPosition,
                out BotWorldObjectiveKind objectiveKind,
                out Component objectiveTarget,
                commitPolicyObjective: true);
            if (!hasNavigationTarget && objectiveIntent != BotPolicyObjectiveIntent.Auto)
            {
                // 정책이 현재 유효하지 않은 목표 branch를 골라도 런타임 봇은 원시 이동값으로 맵 끝까지 밀지 않습니다.
                // Auto 목표로 한 번 더 해석해 보이는 몹/아이템/탐색점 같은 현재 유효 목적지를 우선 사용합니다.
                hasNavigationTarget = TryResolveNavigationTargetPosition(
                    visibleTarget,
                    weaponData,
                    BotPolicyObjectiveIntent.Auto,
                    out navigationTargetPosition,
                    out objectiveKind,
                    out objectiveTarget,
                    commitPolicyObjective: true);
                if (hasNavigationTarget)
                {
                    objectiveIntent = BotPolicyObjectiveIntent.Auto;
                }
            }

            bool prioritizeSupplyObjective = ShouldTreatNavigationAsSupplyObjective(weaponData, objectiveKind);
            bool prioritizeMobThreatObjective = ShouldPrioritizeMobThreatObjective(objectiveKind, objectiveTarget);
            bool useNavigationDirectionWhenIdle = visibleTarget == null || prioritizeSupplyObjective || prioritizeMobThreatObjective;
            moveDirection = _useLogicMovementOverride
                ? ResolveLogicMovementOverride(
                    moveDirection,
                    visibleTarget,
                    weaponData,
                    hasNavigationTarget,
                    navigationTargetPosition,
                    objectiveKind,
                    objectiveTarget,
                    prioritizeSupplyObjective,
                    prioritizeMobThreatObjective)
                : ApplyNavMeshSteering(moveDirection, hasNavigationTarget, navigationTargetPosition, useNavigationDirectionWhenIdle);
            if (_enableLegacyPolicyCommandAssists)
            {
                moveDirection = StabilizeMoveDirection(moveDirection);
            }
            else
            {
                _smoothedMoveDirection = Vector3.zero;
            }

            _hasLastPolicyMoveDirectionForReward = false;
            _lastPolicyMoveDirectionForReward = Vector3.zero;
            if (_enableLegacyPolicyCommandAssists && _freezeCombatMovementForFireBridge && visibleTarget != null)
            {
                // Stage02 발사 브릿지는 탄약/재장전/피격 압박을 이동 정책과 분리해 검증합니다.
                // 이동까지 동시에 학습시키면 원거리 백스텝 정책이 표적을 사거리 밖으로 밀어내 발사 신호가 사라집니다.
                moveDirection = Vector3.zero;
            }

            Vector3 fallbackAim = (prioritizeSupplyObjective || prioritizeMobThreatObjective) && hasNavigationTarget
                ? ResolveNavigationAimDirection(hasNavigationTarget, navigationTargetPosition)
                : visibleTarget != null
                ? GetDirectionToTarget(visibleTarget)
                : ResolveNavigationAimDirection(hasNavigationTarget, navigationTargetPosition);
            PlayerCombat combatAimTarget = prioritizeSupplyObjective || prioritizeMobThreatObjective ? null : visibleTarget;
            Vector3 aimActionFrameForward = ResolveCombatAimActionFrameForward(combatAimTarget, weaponData, fallbackAim);
            Vector3 rawPolicyAimActionDirection = ReadRawPlanarVector(continuousActions, CONTINUOUS_AIM_X, CONTINUOUS_AIM_Z);
            Vector3 rawPolicyAimWorldDirection = TransformAimActionDirectionToWorld(
                rawPolicyAimActionDirection,
                aimActionFrameForward,
                combatAimTarget != null);
            _hasLastPolicyCombatAimDirection = combatAimTarget != null && rawPolicyAimWorldDirection.sqrMagnitude > 0.0001f;
            _lastPolicyCombatAimDirection = _hasLastPolicyCombatAimDirection ? rawPolicyAimWorldDirection : Vector3.zero;
            Vector3 policyAimFallback = _enableLegacyPolicyCommandAssists
                ? combatAimTarget != null
                    ? Vector3.forward
                    : TransformWorldPlanarDirectionToLocal(fallbackAim)
                : Vector3.zero;
            Vector3 aimActionDirection = ReadPlanarVector(continuousActions, CONTINUOUS_AIM_X, CONTINUOUS_AIM_Z, policyAimFallback);
            Vector3 aimDirection = TransformAimActionDirectionToWorld(
                aimActionDirection,
                aimActionFrameForward,
                combatAimTarget != null);
            bool useExplorationAim = ShouldUseExplorationAimAssist(visibleTarget, hasNavigationTarget, weaponData);
            if (visibleTarget == null && useExplorationAim)
            {
                aimDirection = ResolveExplorationAimDirection(fallbackAim, ShouldSweepExplorationAim(moveDirection));
            }

            bool aimHeld = ReadDiscrete(discreteActions, DISCRETE_AIM) || useExplorationAim;
            bool holdingLastKnownTargetAim = !prioritizeSupplyObjective
                                             && !prioritizeMobThreatObjective
                                             && ApplyLastKnownTargetAimHold(
                visibleTarget,
                weaponData,
                ref aimDirection,
                ref aimHeld);

            _lastPolicySuppressedFireRequest = false;
            _lastPolicySuppressedFireBlockReason = FireReadinessBlockReason.None;
            bool policyFireInput = ReadDiscrete(discreteActions, DISCRETE_FIRE);
            bool fire = _enableLegacyPolicyInputSafetyGates
                ? visibleTarget != null && !prioritizeSupplyObjective && !prioritizeMobThreatObjective && policyFireInput
                : policyFireInput && CanAttemptPolicyFire(weaponData);
            if (holdingLastKnownTargetAim && !prioritizeSupplyObjective && !prioritizeMobThreatObjective)
            {
                fire = false;
            }

            if (prioritizeSupplyObjective || prioritizeMobThreatObjective)
            {
                // 보급/몹 반격 이동 중에는 일반 전투 발사를 끄고, 실제 목표 공격은 아래 world-objective 분기에서만 켭니다.
                // 그렇지 않으면 보이는 플레이어를 향한 이전 fire 입력이 회복/도주 경로 중 stray shot으로 새어 나갑니다.
                fire = false;
                ConsumeSemiAutoFireIntentBuffer();
                ConsumeFullAutoFireIntentBuffer();
                _lastPolicyFireActionHeld = false;
            }

            bool rawPolicyFireRequest = policyFireInput;
            _lastRawPolicyFireRequest = rawPolicyFireRequest;
            UpdateSemiAutoFireIntentBuffer(weaponData, visibleTarget, fire);
            UpdateFullAutoFireIntentBuffer(weaponData, visibleTarget, fire);
            bool hasBufferedSemiAutoFireIntent = HasBufferedSemiAutoFireIntent(weaponData, visibleTarget);
            bool hasBufferedFullAutoFireIntent = HasBufferedFullAutoFireIntent(weaponData, visibleTarget);
            bool fireHeld = ShouldHoldFireInput(weaponData, fire || hasBufferedFullAutoFireIntent);
            bool firePressed = ShouldPressFireInput(
                weaponData,
                fire,
                _enableLegacyFireInputAdapters && _lastPolicyFireActionHeld);
            if (!firePressed && ShouldPulseSemiAutoFireInput(weaponData, visibleTarget, fire || hasBufferedSemiAutoFireIntent))
            {
                // ML 정책은 전략적 공격 의도만 선택하고, 단발 무기의 쿨다운별 클릭 타이밍은 입력 어댑터가 처리합니다.
                // 버퍼를 한 발마다 소비하면 짧은 fire branch 선택이 한 발로 끝나 ReadyFireRate가 붕괴합니다.
                firePressed = true;
            }

            _lastPolicyFireActionHeld = fire;
            bool dash = _allowDashAction && ReadDiscrete(discreteActions, DISCRETE_DASH);
            bool reloadInput = _allowReloadAction && ReadDiscrete(discreteActions, DISCRETE_RELOAD);
            bool dropWeaponInput = ReadDiscrete(discreteActions, DISCRETE_DROP_WEAPON);
            bool forceDropDepletedWeapon = _enableLegacyPolicyInputSafetyGates
                                           && ShouldForceDropDepletedWeaponForRecovery(gunData, visibleTarget);
            bool dropWeapon = EvaluateDepletedWeaponDropRequest(gunData, visibleTarget, dropWeaponInput || forceDropDepletedWeapon);
            bool reload = !dropWeapon && EvaluateReloadRequestForDiagnostics(gunData, visibleTarget, reloadInput);
            if (_enableLegacyPolicyInputSafetyGates
                && (forceDropDepletedWeapon || (gunData != null && IsAmmoDepletedRangedWeapon(gunData))))
            {
                // 탄약이 완전히 비어 있는 총에서는 버퍼가 남긴 자동 발사 입력도 실제 명령으로 보내지 않습니다.
                // 그렇지 않으면 정책이 drop/reload를 고르기 전까지 FireBlockedNoAmmo만 수천 회 누적되어 보급 전환 학습이 붕괴합니다.
                fire = false;
                fireHeld = false;
                firePressed = false;
                ConsumeSemiAutoFireIntentBuffer();
                ConsumeFullAutoFireIntentBuffer();
                _lastPolicyFireActionHeld = false;
            }

            bool skillActionHeld = ReadDiscrete(discreteActions, DISCRETE_SKILL);
            _lastRawPolicySkillRequest = skillActionHeld;
            ResolveSkillActionState(skillActionHeld, weaponData, out bool skillHeld, out bool skillPressed, out bool skillReleased);
            if (skillPressed || skillReleased)
            {
                _lastSkillUseRequestHadUsefulContext = IsSkillUseContextUseful(weaponData, visibleTarget, objectiveIntent);
            }

            if (_enableLegacyAttackChannelArbitration && (skillHeld || skillPressed || skillReleased))
            {
                // 스킬 입력과 일반 공격 입력을 같은 틱에 함께 보내면 근접 무기 쪽에서 스킬 준비/발동과
                // 일반 공격 홀드 상태가 서로 경합하여 스킬도 일반 공격도 적중하지 않는 상태가 된다.
                // 구형 어댑터는 현재 선택된 공격 채널 하나만 서버 명령으로 보냅니다.
                // 기본 학습 경로에서는 이 보정을 끄고, 동시에 누른 결과까지 정책이 보상/패널티로 직접 학습합니다.
                fire = false;
                fireHeld = false;
                firePressed = false;
                ConsumeSemiAutoFireIntentBuffer();
                ConsumeFullAutoFireIntentBuffer();
                _lastPolicyFireActionHeld = false;
            }

            float ballisticCharge = continuousActions.Length > CONTINUOUS_BALLISTIC_CHARGE
                ? Mathf.Clamp01((continuousActions[CONTINUOUS_BALLISTIC_CHARGE] + 1f) * 0.5f)
                : 1f;

            Vector3 aimWorldPoint = Vector3.zero;
            bool hasAimWorldPoint = false;
            bool attacksWorldObjective = false;
            if ((visibleTarget == null || prioritizeSupplyObjective || prioritizeMobThreatObjective)
                && TryResolveWorldObjectiveFire(
                         objectiveKind,
                         objectiveTarget,
                         weaponData,
                         out Vector3 objectiveAimPoint))
            {
                bool forceTrainingMobObjectiveAttack = ShouldForceTrainingMobObjectiveAttack(objectiveKind, objectiveTarget, weaponData);
                bool forceTrainingSupplyObjectiveAttack = ShouldForceTrainingSupplyObjectiveAttack(
                    objectiveKind,
                    objectiveTarget,
                    weaponData,
                    prioritizeSupplyObjective);
                bool shouldFireWorldObjective = _enableLegacyPolicyCommandAssists
                                                || forceTrainingMobObjectiveAttack
                                                || forceTrainingSupplyObjectiveAttack
                                                || (policyFireInput && CanAttemptPolicyFire(weaponData));
                attacksWorldObjective = shouldFireWorldObjective;
                if (_enableLegacyPolicyCommandAssists || forceTrainingMobObjectiveAttack || forceTrainingSupplyObjectiveAttack)
                {
                    aimWorldPoint = objectiveAimPoint;
                    hasAimWorldPoint = true;
                    aimDirection = GetDirectionToWorldPoint(objectiveAimPoint, aimDirection);
                    moveDirection = BuildWorldObjectiveCombatMoveDirection(
                        objectiveKind,
                        objectiveTarget,
                        weaponData,
                        navigationTargetPosition,
                        objectiveAimPoint);

                    aimHeld = aimHeld || shouldFireWorldObjective;
                    fire = shouldFireWorldObjective;
                    fireHeld = ShouldHoldFireInput(weaponData, shouldFireWorldObjective);
                    firePressed = ShouldPressFireInput(weaponData, shouldFireWorldObjective, false);
                    if (forceTrainingMobObjectiveAttack || forceTrainingSupplyObjectiveAttack)
                    {
                        reload = false;
                    }

                    if (forceTrainingSupplyObjectiveAttack)
                    {
                        TryOpenTrainingSupplyLootBoxBridge(objectiveTarget, weaponData);
                    }

                    if (shouldFireWorldObjective)
                    {
                        ConsumeSemiAutoFireIntentBuffer();
                        ConsumeFullAutoFireIntentBuffer();
                    }

                    _lastPolicyFireActionHeld = shouldFireWorldObjective;
                }
                else if (shouldFireWorldObjective)
                {
                    attacksWorldObjective = true;
                }

                LogLootBoxAttackDebug(
                    shouldFireWorldObjective ? "MLActionPolicyObjectiveFire" : "MLActionObjectiveAimOnly",
                    objectiveTarget,
                    weaponData,
                    shouldFireWorldObjective,
                    moveDirection,
                    aimDirection,
                    objectiveAimPoint);
            }
            else if ((visibleTarget == null || prioritizeMobThreatObjective)
                     && objectiveKind == BotWorldObjectiveKind.Mob
                     && objectiveTarget is MobCombat mobObjective
                     && mobObjective.IsAlive)
            {
                bool forceTrainingMobObjectiveTargeting = ShouldForceTrainingMobObjectiveTargeting(objectiveKind, objectiveTarget);
                Vector3 mobAimPoint = BotWorldObjectiveUtility.GetAimPoint(objectiveTarget);
                if (_enableLegacyPolicyCommandAssists || forceTrainingMobObjectiveTargeting)
                {
                    aimWorldPoint = mobAimPoint;
                    hasAimWorldPoint = true;
                    aimDirection = GetDirectionToWorldPoint(mobAimPoint, aimDirection);
                    moveDirection = BuildWorldObjectiveApproachDirection(navigationTargetPosition, mobAimPoint, moveDirection);
                }

                aimHeld = aimHeld || _enableLegacyPolicyCommandAssists || forceTrainingMobObjectiveTargeting;

                if (_enableLegacyPolicyCommandAssists || forceTrainingMobObjectiveTargeting)
                {
                    fire = false;
                    fireHeld = false;
                    firePressed = false;
                }
            }

            if (!attacksWorldObjective
                && (visibleTarget == null || prioritizeSupplyObjective)
                && TryApplyLootBoxObjectiveOpenBridge(
                    objectiveKind,
                    objectiveTarget,
                    weaponData,
                    navigationTargetPosition,
                    ref moveDirection,
                    ref aimDirection,
                    ref aimWorldPoint,
                    ref hasAimWorldPoint,
                    ref aimHeld,
                    ref fire,
                    ref fireHeld,
                    ref firePressed,
                    ref reload))
            {
                attacksWorldObjective = true;
            }

            if (visibleTarget != null && !attacksWorldObjective && !prioritizeSupplyObjective && !prioritizeMobThreatObjective)
            {
                bool useVisibleTargetCombatLogicBridge = _useFullMatchCombatLogicBridge && HasRealWeaponEquipped();
                if (_enableLegacyPolicyCommandAssists || useVisibleTargetCombatLogicBridge)
                {
                    // 풀매치에서는 정책이 전투 입력을 놓치면 즉시 사망으로 이어지므로,
                    // 이동은 NavMesh/거리 로직으로 고정하고 조준/발사만 안전한 구간에서 보정합니다.
                    if (!hasAimWorldPoint)
                    {
                        aimWorldPoint = GetTargetObservationPoint(visibleTarget);
                        hasAimWorldPoint = true;
                    }

                    Vector3 lockedCombatAimDirection = ResolveCombatAimDirection(
                        visibleTarget,
                        weaponData,
                        GetDirectionToWorldPoint(aimWorldPoint, GetDirectionToTarget(visibleTarget)));
                    if (lockedCombatAimDirection.sqrMagnitude > 0.0001f)
                    {
                        aimDirection = lockedCombatAimDirection;
                    }

                    aimHeld = true;
                    aimDirection = ResolveStableCombatAimDirection(visibleTarget, aimDirection);
                    aimDirection = ApplyCombatAimAssist(visibleTarget, weaponData, aimDirection);
                    aimDirection = ResolveMeleeAimLock(visibleTarget, weaponData, aimDirection);
                }
                else
                {
                    _smoothedCombatAimDirection = Vector3.zero;
                }

                StorePolicyMoveDirectionForReward(moveDirection);
                if (_enableLegacyPolicyCommandAssists || useVisibleTargetCombatLogicBridge)
                {
                    moveDirection = ApplyCombatMovementAssist(visibleTarget, weaponData, moveDirection, aimDirection);
                }

                if (_enableLegacyPolicyInputSafetyGates || useVisibleTargetCombatLogicBridge)
                {
                    SuppressCombatFireWhenAimIsUnsafe(
                        visibleTarget,
                        weaponData,
                        aimDirection,
                        ref fire,
                        ref fireHeld,
                        ref firePressed);
                }
                if (_enableLegacyPolicyCommandAssists || useVisibleTargetCombatLogicBridge)
                {
                    ApplyCombatReadyFireAssist(
                        visibleTarget,
                        weaponData,
                        aimDirection,
                        ref fire,
                        ref fireHeld,
                        ref firePressed);
                }

                if (_enableLegacyPolicyInputSafetyGates || useVisibleTargetCombatLogicBridge)
                {
                    // Fire assist가 막힌 사격선을 다시 켜는 순서 역전을 방지합니다.
                    SuppressCombatFireWhenAimIsUnsafe(
                        visibleTarget,
                        weaponData,
                        aimDirection,
                        ref fire,
                        ref fireHeld,
                        ref firePressed);
                }
            }

            if (_enableLegacyPolicyInputSafetyGates && _weapon != null && _weapon.IsReloading.Value)
            {
                // 재장전 중에는 실제 입력을 막되, 버퍼가 만든 자동 FireHeld/FirePressed는 정책의 무효 발사로 세지 않습니다.
                // 그렇지 않으면 "재장전 직후 계속 쏘려는 의도"가 매 Decision 재장전 패널티로 오염되어 fire branch가 붕괴합니다.
                _lastPolicySuppressedFireRequest = rawPolicyFireRequest;
                _lastPolicySuppressedFireBlockReason = _lastPolicySuppressedFireRequest
                    ? FireReadinessBlockReason.Reloading
                    : FireReadinessBlockReason.None;
                fire = false;
                fireHeld = false;
                firePressed = false;
            }

            TryApplyUsefulSkillUseBridge(
                visibleTarget,
                weaponData,
                objectiveIntent,
                objectiveKind,
                objectiveTarget,
                ref aimDirection,
                ref aimWorldPoint,
                ref hasAimWorldPoint,
                ref aimHeld,
                ref fire,
                ref fireHeld,
                ref firePressed,
                ref skillHeld,
                ref skillPressed,
                ref skillReleased);

            if (_enableLegacyPolicyCommandAssists)
            {
                ApplyMeleeSkillUseAssist(
                    visibleTarget,
                    weaponData,
                    ref aimDirection,
                    ref aimHeld,
                    ref fire,
                    ref fireHeld,
                    ref firePressed,
                    ref skillHeld,
                    ref skillPressed,
                    ref skillReleased);
                StabilizeMeleeCircularVisionMovement(
                    weaponData,
                    visibleTarget,
                    hasAimWorldPoint,
                    fire || fireHeld || firePressed || attacksWorldObjective,
                    moveDirection,
                    ref aimDirection,
                    ref aimHeld);
                StabilizeCriticalRetreatMovement(
                    visibleTarget,
                    weaponData,
                    moveDirection,
                    ref aimDirection,
                    ref aimHeld,
                    ref fire,
                    ref fireHeld,
                    ref firePressed);
            }

            moveDirection = ApplyMapLimitBlockedMoveLogicDetour(moveDirection, visibleTarget, weaponData);
            if (visibleTarget != null
                && weaponData != null
                && !attacksWorldObjective
                && !prioritizeSupplyObjective
                && !prioritizeMobThreatObjective)
            {
                // 빠른 안정화 모드에서는 최종 서버 입력 직전에 모든 전투 조준을 실제 표적 중심으로 고정합니다.
                // ML 원본 조준이나 리드샷 보간이 흔들려도 사람처럼 "본 적을 계속 겨누는" 동작을 보장합니다.
                aimWorldPoint = visibleTarget.transform.position + Vector3.up * TARGET_AIM_HEIGHT;
                hasAimWorldPoint = true;
                aimDirection = GetDirectionToTarget(visibleTarget);
                aimHeld = true;
            }
            if (dash
                && visibleTarget != null
                && weaponData != null
                && !IsUsefulCombatDash(visibleTarget, weaponData, moveDirection))
            {
                dash = false;
            }

            StabilizeAimWhileNavigatingWithoutTarget(
                visibleTarget,
                moveDirection,
                ref aimDirection,
                ref aimWorldPoint,
                ref hasAimWorldPoint,
                ref aimHeld);

            SuppressFinalInvalidCombatFire(
                visibleTarget,
                weaponData,
                ref fire,
                ref fireHeld,
                ref firePressed);

            return new BotCommandFrame(
                moveDirection,
                aimDirection,
                aimWorldPoint,
                hasAimWorldPoint,
                dash,
                aimHeld,
                fireHeld,
                firePressed,
                reload,
                skillHeld,
                skillPressed,
                skillReleased,
                ballisticChargeNormalized: ballisticCharge,
                dropWeaponPressed: dropWeapon,
                objectiveIntentValue: (int)objectiveIntent);
        }

        private BotCommandFrame OverrideCommandMoveWithLogicIfNeeded(
            BotCommandFrame commandFrame,
            PlayerCombat visibleTarget,
            WeaponData weaponData)
        {
            if (!_useLogicMovementOverride
                || visibleTarget == null
                || !HasRealWeaponEquipped())
            {
                return commandFrame;
            }

            WeaponData effectiveWeaponData = weaponData ?? GetEquippedWeaponData();
            if (effectiveWeaponData == null)
            {
                return commandFrame;
            }

            _episodeLogicMoveOverrideAttemptCount++;
            Vector3 logicMoveDirection = BuildVisibleTargetMoveDirection(
                visibleTarget,
                effectiveWeaponData,
                GetDirectionToTarget(visibleTarget));
            Vector3 rawLogicMoveDirection = logicMoveDirection;
            if (logicMoveDirection.sqrMagnitude > 0.0001f)
            {
                _episodeLogicMoveOverrideRawNonZeroCount++;
            }

            if (TryBuildForcedMeleeCombatMoveDirection(
                    visibleTarget,
                    effectiveWeaponData,
                    rawLogicMoveDirection,
                    out Vector3 forcedMeleeMoveDirection))
            {
                _episodeLogicMoveOverrideAppliedCount++;
                _episodeLogicMoveOverrideMagnitudeTotal += Mathf.Clamp01(forcedMeleeMoveDirection.magnitude);
                return CreateCommandWithMoveDirection(commandFrame, forcedMeleeMoveDirection, false);
            }

            if (TryBuildForcedRangedRetreatMoveDirection(
                    visibleTarget,
                    effectiveWeaponData,
                    rawLogicMoveDirection,
                    out Vector3 forcedRangedRetreatDirection))
            {
                logicMoveDirection = ApplyMapLimitBlockedMoveLogicDetour(
                    forcedRangedRetreatDirection,
                    visibleTarget,
                    effectiveWeaponData);
                if (logicMoveDirection.sqrMagnitude > 0.0001f)
                {
                    _episodeLogicMoveOverrideAppliedCount++;
                    _episodeLogicMoveOverrideMagnitudeTotal += Mathf.Clamp01(logicMoveDirection.magnitude);
                    return CreateCommandWithMoveDirection(commandFrame, logicMoveDirection, false);
                }
            }

            logicMoveDirection = ApplyMapLimitBlockedMoveLogicDetour(logicMoveDirection, visibleTarget, effectiveWeaponData);
            if (logicMoveDirection.sqrMagnitude <= 0.0001f)
            {
                if (ShouldHoldVisibleTargetCombatPosition(visibleTarget, effectiveWeaponData))
                {
                    _episodeLogicMoveOverrideAppliedCount++;
                    return CreateCommandWithMoveDirection(commandFrame, Vector3.zero, false);
                }

                if (TryBuildMeleeDistanceCorrectionDirection(
                        visibleTarget,
                        effectiveWeaponData,
                        rawLogicMoveDirection,
                        out Vector3 meleeAdvanceDirection))
                {
                    logicMoveDirection = meleeAdvanceDirection;
                }
                else if (TryBuildVisibleTargetBlockedMoveRecoveryDirection(
                             visibleTarget,
                             effectiveWeaponData,
                             rawLogicMoveDirection,
                             out Vector3 recoveryMoveDirection))
                {
                    logicMoveDirection = recoveryMoveDirection;
                }
                else
                {
                    bool canSpendBlockedMoveBudget = CanUseRawLogicMoveFallback(
                        rawLogicMoveDirection,
                        visibleTarget,
                        effectiveWeaponData);
                    if (!canSpendBlockedMoveBudget)
                    {
                        return commandFrame;
                    }

                    logicMoveDirection = rawLogicMoveDirection;
                }
            }

            _episodeLogicMoveOverrideAppliedCount++;
            _episodeLogicMoveOverrideMagnitudeTotal += Mathf.Clamp01(logicMoveDirection.magnitude);
            bool keepDashPressed = commandFrame.DashPressed
                                   && IsUsefulCombatDash(visibleTarget, effectiveWeaponData, logicMoveDirection);
            return CreateCommandWithMoveDirection(commandFrame, logicMoveDirection, keepDashPressed);
        }

        private bool TryBuildForcedRangedRetreatMoveDirection(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 fallbackDirection,
            out Vector3 moveDirection)
        {
            moveDirection = Vector3.zero;
            if (visibleTarget == null || weaponData == null || weaponData is MeleeWeaponData)
            {
                return false;
            }

            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, visibleTarget.transform.position);
            }

            GetPreferredCombatDistanceBand(weaponData, out float minDistance, out _);
            float forcedRetreatDistance = Mathf.Max(minDistance, RANGED_FORCED_RETREAT_ASSIST_DISTANCE);
            bool forceRecentDamageRetreat = ShouldForceRecentDamageRangedRetreat(
                visibleTarget,
                weaponData,
                surfaceDistance,
                Mathf.Max(minDistance, 2.5f));
            if (surfaceDistance >= forcedRetreatDistance
                && !ShouldForceCriticalCombatRetreat(visibleTarget)
                && !forceRecentDamageRetreat)
            {
                return false;
            }

            Vector3 targetDirection = GetDirectionToTarget(visibleTarget);
            targetDirection = FlattenAndNormalize(targetDirection, -fallbackDirection);
            if (targetDirection.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            moveDirection = TryBuildNavMeshEscapeDirection(-targetDirection, out Vector3 escapeDirection)
                ? escapeDirection
                : -targetDirection;
            return moveDirection.sqrMagnitude > 0.0001f;
        }

        private bool TryBuildForcedMeleeCombatMoveDirection(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 fallbackDirection,
            out Vector3 moveDirection)
        {
            moveDirection = Vector3.zero;
            if (visibleTarget == null || weaponData is not MeleeWeaponData)
            {
                return false;
            }

            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, visibleTarget.transform.position);
            }

            GetPreferredCombatDistanceBand(weaponData, out float minDistance, out float maxDistance);
            Vector3 targetDirection = GetDirectionToTarget(visibleTarget);
            targetDirection = FlattenAndNormalize(targetDirection, fallbackDirection);
            if (targetDirection.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            if (surfaceDistance > maxDistance + 0.75f)
            {
                Vector3 approachDirection = TryGetNavMeshDirection(visibleTarget, out Vector3 navigationDirection, out _)
                    ? navigationDirection
                    : targetDirection;
                approachDirection = FlattenAndNormalize(approachDirection, targetDirection);
                if (approachDirection.sqrMagnitude <= 0.0001f)
                {
                    return false;
                }

                if (TryBuildVisibleTargetAdvanceDetourDirection(
                        visibleTarget,
                        weaponData,
                        targetDirection,
                        approachDirection,
                        out Vector3 safeApproachDirection))
                {
                    moveDirection = safeApproachDirection;
                    return true;
                }

                if (ProbeMapLimitDirection(approachDirection, out float approachClearance01, out bool approachBlocked)
                    && approachBlocked
                    && approachClearance01 <= MAP_LIMIT_UNSAFE_MOVE_CLEARANCE_THRESHOLD
                    && surfaceDistance <= maxDistance + 3.5f)
                {
                    return false;
                }

                // 근접 무기가 사거리 밖에서 멈추면 승패와 무관하게 사람이 보기엔 명백한 오류입니다.
                // 안전 probe가 과민하게 막아도 NavMesh/직접 접근을 우선해 타격 가능 거리까지 확실히 붙입니다.
                moveDirection = approachDirection;
                return true;
            }

            if (surfaceDistance < minDistance - 0.15f)
            {
                Vector3 retreatDirection = TryBuildNavMeshEscapeDirection(-targetDirection, out Vector3 escapeDirection)
                    ? escapeDirection
                    : -targetDirection;
                retreatDirection = FlattenAndNormalize(retreatDirection, -targetDirection);
                if (retreatDirection.sqrMagnitude <= 0.0001f)
                {
                    return false;
                }

                // Hammer처럼 판정이 가까운 접촉 상태에서 빗나가는 무기는 최소 거리까지 빠져야 합니다.
                // 이 보정은 이동만 강제하고 조준/공격은 기존 전투 명령을 유지합니다.
                if (ProbeMapLimitDirection(retreatDirection, out float retreatClearance01, out bool retreatBlocked)
                    && retreatBlocked
                    && retreatClearance01 <= MAP_LIMIT_UNSAFE_MOVE_CLEARANCE_THRESHOLD)
                {
                    if (TryResolveMapLimitFallbackEscapeDirection(retreatDirection, out Vector3 fallbackRetreatDirection))
                    {
                        moveDirection = fallbackRetreatDirection * 0.65f;
                        return true;
                    }

                    if (TryResolveMapLimitShortEscapeDirection(retreatDirection, out Vector3 shortRetreatDirection))
                    {
                        moveDirection = shortRetreatDirection * 0.65f;
                        return true;
                    }
                }

                moveDirection = retreatDirection * 0.65f;
                return true;
            }

            return false;
        }

        private bool TryBuildMeleeDistanceCorrectionDirection(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 fallbackDirection,
            out Vector3 correctionDirection)
        {
            correctionDirection = Vector3.zero;
            if (visibleTarget == null || weaponData is not MeleeWeaponData)
            {
                return false;
            }

            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, visibleTarget.transform.position);
            }

            float meleeDesiredDistance = GetMeleeDesiredCombatDistance(weaponData);
            if (surfaceDistance <= meleeDesiredDistance + 0.35f)
            {
                return false;
            }

            Vector3 targetDirection = GetDirectionToTarget(visibleTarget);
            targetDirection = FlattenAndNormalize(targetDirection, fallbackDirection);
            fallbackDirection = FlattenAndNormalize(fallbackDirection, targetDirection);
            bool hasNavigationDirection = TryGetNavMeshDirection(visibleTarget, out Vector3 navigationDirection, out _);
            Vector3 preferredDirection = hasNavigationDirection
                ? navigationDirection
                : fallbackDirection.sqrMagnitude > 0.0001f
                    ? fallbackDirection
                    : targetDirection;

            preferredDirection = FlattenAndNormalize(preferredDirection, targetDirection);
            if (preferredDirection.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            if (TryBuildVisibleTargetAdvanceDetourDirection(
                    visibleTarget,
                    weaponData,
                    targetDirection,
                    preferredDirection,
                    out correctionDirection))
            {
                return true;
            }

            if (ProbeMapLimitDirection(preferredDirection, out float clearance01, out bool isBlocked)
                && isBlocked
                && clearance01 <= MAP_LIMIT_UNSAFE_MOVE_CLEARANCE_THRESHOLD)
            {
                return false;
            }

            // 근접 무기는 목표보다 멀리 떨어진 상태에서 안전 억제 때문에 이동 입력이 0으로 떨어지면
            // 타격 기회가 영구히 사라집니다. NavMesh가 제시한 방향 또는 직접 접근 방향을 마지막으로 허용해
            // Stage03 계열의 "멀리서 조준/발사만 반복" 타임아웃을 방지합니다.
            correctionDirection = preferredDirection;
            return true;
        }

        private float GetMeleeDesiredCombatDistance(WeaponData weaponData)
        {
            GetPreferredCombatDistanceBand(weaponData, out float minDistance, out float maxDistance);
            float bandCenter = (minDistance + maxDistance) * 0.5f;
            float fireRangeBasedDistance = Mathf.Max(GetFireRange(weaponData) * 0.72f, minDistance + 0.15f);
            return Mathf.Clamp(Mathf.Min(bandCenter, fireRangeBasedDistance), minDistance, maxDistance);
        }

        private static BotCommandFrame CreateCommandWithMoveDirection(
            BotCommandFrame commandFrame,
            Vector3 moveDirection,
            bool? dashPressedOverride = null)
        {
            return new BotCommandFrame(
                moveDirection,
                commandFrame.AimDirection,
                commandFrame.AimWorldPoint,
                commandFrame.HasAimWorldPoint,
                dashPressedOverride ?? commandFrame.DashPressed,
                commandFrame.AimHeld,
                commandFrame.FireHeld,
                commandFrame.FirePressed,
                commandFrame.ReloadPressed,
                commandFrame.SkillHeld,
                commandFrame.SkillPressed,
                commandFrame.SkillReleased,
                commandFrame.BallisticChargeNormalized,
                commandFrame.DropWeaponPressed,
                commandFrame.ObjectiveIntentValue);
        }

        private bool ShouldHoldVisibleTargetCombatPosition(PlayerCombat visibleTarget, WeaponData weaponData)
        {
            if (visibleTarget == null || weaponData == null)
            {
                return false;
            }

            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, visibleTarget.transform.position);
            }

            if (weaponData is MeleeWeaponData)
            {
                float meleeDesiredDistance = GetMeleeDesiredCombatDistance(weaponData);
                return surfaceDistance >= meleeDesiredDistance - 0.2f
                       && ShouldFireAtVisibleTarget(visibleTarget, weaponData);
            }

            GetPreferredCombatDistanceBand(weaponData, out float minDistance, out float maxDistance);
            return surfaceDistance >= minDistance
                   && surfaceDistance <= maxDistance
                   && HasProjectileLineOfFireToTarget(weaponData, visibleTarget);
        }

        private bool CanUseRawLogicMoveFallback(
            Vector3 rawLogicMoveDirection,
            PlayerCombat visibleTarget,
            WeaponData weaponData)
        {
            rawLogicMoveDirection = FlattenAndNormalize(rawLogicMoveDirection, Vector3.zero);
            if (rawLogicMoveDirection.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            if (_episodeMapLimitFinalBlockedMoveCount < MAP_LIMIT_LOGIC_RAW_FALLBACK_BUDGET_PER_EPISODE)
            {
                return true;
            }

            if (CanUseMeleeExtremeFarRawFallback(rawLogicMoveDirection, visibleTarget, weaponData))
            {
                return true;
            }

            if (CanUseMeleeCloseRawFallback(rawLogicMoveDirection, visibleTarget, weaponData))
            {
                return true;
            }

            if (!_rewardMapConstraintCombatMovement
                || visibleTarget == null
                || weaponData == null
                || weaponData is MeleeWeaponData
                || _episodeMapLimitFinalBlockedMoveCount >= MAP_LIMIT_LOGIC_MAP_CONSTRAINT_RAW_FALLBACK_BUDGET_PER_EPISODE
                || _episodeMapLimitLogicDetourCount >= MAP_LIMIT_AGGRESSIVE_RECOVERY_BUDGET_PER_EPISODE)
            {
                return false;
            }

            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, visibleTarget.transform.position);
            }

            GetPreferredCombatDistanceBand(weaponData, out _, out float maxDistance);
            if (!TryGetNavMeshDirection(visibleTarget, out Vector3 navigationDirection, out _))
            {
                // 맵 제약 학습 씬에서는 NavMesh 경로 계산이 짧은 문턱/오브젝트 때문에 실패해도
                // 시야에 들어온 원거리 표적까지의 직접 접근을 완전히 막으면 사거리 밖 정지가 고착됩니다.
                return surfaceDistance > maxDistance + 0.25f;
            }

            navigationDirection = FlattenAndNormalize(navigationDirection, rawLogicMoveDirection);
            if (Vector3.Dot(rawLogicMoveDirection, navigationDirection) < 0.2f)
            {
                return false;
            }

            return surfaceDistance > maxDistance + 0.25f
                   || IsTargetFireLineBlocked(weaponData, visibleTarget);
        }

        private bool CanUseMeleeExtremeFarRawFallback(
            Vector3 rawLogicMoveDirection,
            PlayerCombat visibleTarget,
            WeaponData weaponData)
        {
            if (visibleTarget == null
                || weaponData is not MeleeWeaponData
                || _episodeMeleeExtremeFarRawFallbackCount >= MELEE_EXTREME_FAR_RAW_FALLBACK_BUDGET_PER_EPISODE)
            {
                return false;
            }

            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, visibleTarget.transform.position);
            }

            GetPreferredCombatDistanceBand(weaponData, out _, out float maxDistance);
            if (surfaceDistance <= maxDistance + 0.75f)
            {
                return false;
            }

            Vector3 targetDirection = GetDirectionToTarget(visibleTarget);
            targetDirection = FlattenAndNormalize(targetDirection, rawLogicMoveDirection);
            if (targetDirection.sqrMagnitude <= 0.0001f
                || Vector3.Dot(rawLogicMoveDirection, targetDirection) < 0.25f)
            {
                return false;
            }

            if (ProbeMapLimitDirection(rawLogicMoveDirection, out float clearance01, out bool isBlocked)
                && isBlocked
                && clearance01 <= MAP_LIMIT_UNSAFE_MOVE_CLEARANCE_THRESHOLD)
            {
                return false;
            }

            _episodeMeleeExtremeFarRawFallbackCount++;
            return true;
        }

        private bool CanUseMeleeCloseRawFallback(
            Vector3 rawLogicMoveDirection,
            PlayerCombat visibleTarget,
            WeaponData weaponData)
        {
            if (visibleTarget == null
                || weaponData is not MeleeWeaponData
                || _episodeMeleeCloseRawFallbackCount >= MELEE_CLOSE_RAW_FALLBACK_BUDGET_PER_EPISODE)
            {
                return false;
            }

            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, visibleTarget.transform.position);
            }

            float meleeDesiredDistance = GetMeleeDesiredCombatDistance(weaponData);
            if (surfaceDistance >= meleeDesiredDistance - 0.2f)
            {
                return false;
            }

            Vector3 awayFromTarget = -GetDirectionToTarget(visibleTarget);
            awayFromTarget = FlattenAndNormalize(awayFromTarget, rawLogicMoveDirection);
            if (awayFromTarget.sqrMagnitude <= 0.0001f
                || Vector3.Dot(rawLogicMoveDirection, awayFromTarget) < 0.35f)
            {
                return false;
            }

            if (ProbeMapLimitDirection(rawLogicMoveDirection, out float clearance01, out bool isBlocked)
                && isBlocked
                && clearance01 <= MAP_LIMIT_UNSAFE_MOVE_CLEARANCE_THRESHOLD)
            {
                return false;
            }

            _episodeMeleeCloseRawFallbackCount++;
            return true;
        }

        private Vector3 BuildWorldObjectiveApproachDirection(
            Vector3 navigationTargetPosition,
            Vector3 objectiveAimPoint,
            Vector3 fallbackMoveDirection)
        {
            if (TryGetNavMeshDirection(navigationTargetPosition, out Vector3 navigationDirection, out _)
                && navigationDirection.sqrMagnitude > 0.0001f)
            {
                return navigationDirection;
            }

            if (TryResolveDirectNavMeshClearance(objectiveAimPoint, out bool isDirectNavClear) && isDirectNavClear)
            {
                Vector3 directDirection = objectiveAimPoint - transform.position;
                directDirection.y = 0f;
                if (directDirection.sqrMagnitude > 0.0001f)
                {
                    return directDirection.normalized;
                }
            }

            return fallbackMoveDirection;
        }

        private static void StabilizeMeleeCircularVisionMovement(
            WeaponData weaponData,
            PlayerCombat visibleTarget,
            bool hasAimWorldPoint,
            bool isAttackContext,
            Vector3 moveDirection,
            ref Vector3 aimDirection,
            ref bool aimHeld)
        {
            if (weaponData is not MeleeWeaponData
                || visibleTarget != null
                || hasAimWorldPoint
                || isAttackContext)
            {
                return;
            }

            aimHeld = false;
            moveDirection.y = 0f;
            if (moveDirection.sqrMagnitude > 0.01f)
            {
                aimDirection = moveDirection.normalized;
            }
        }

        private bool ApplyLastKnownTargetAimHold(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            ref Vector3 aimDirection,
            ref bool aimHeld)
        {
            if (visibleTarget != null
                || weaponData == null
                || !HasRealWeaponEquipped()
                || weaponData is MeleeWeaponData
                || !TryResolveLastKnownTargetAimDirection(out Vector3 lastKnownAimDirection, out float ageSeconds))
            {
                return false;
            }

            float aimHoldSeconds = Mathf.Min(Mathf.Max(_lastKnownTargetChaseSeconds, 0f), 2.5f);
            if (ageSeconds > aimHoldSeconds)
            {
                return false;
            }

            // 사람이 방금 놓친 적을 추적할 때처럼 마지막 위치 쪽으로 총구를 유지합니다.
            // 발사는 실제 visibleTarget/사격선 검증이 다시 성립한 뒤에만 별도 로직이 켭니다.
            aimDirection = lastKnownAimDirection;
            aimHeld = true;
            return true;
        }

        private void StorePolicyMoveDirectionForReward(Vector3 moveDirection)
        {
            moveDirection.y = 0f;
            _hasLastPolicyMoveDirectionForReward = moveDirection.sqrMagnitude > 0.0001f;
            _lastPolicyMoveDirectionForReward = _hasLastPolicyMoveDirectionForReward ? moveDirection.normalized : Vector3.zero;
        }

        private void StabilizeCriticalRetreatMovement(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 moveDirection,
            ref Vector3 aimDirection,
            ref bool aimHeld,
            ref bool fire,
            ref bool fireHeld,
            ref bool firePressed)
        {
            if (weaponData is MeleeWeaponData
                || !ShouldForceCriticalCombatRetreat(visibleTarget))
            {
                return;
            }

            // 저체력 후퇴는 이동만 보정합니다.
            // 발사와 표적 조준까지 끄면 양쪽 봇이 체력이 낮아진 뒤 멀리 도망만 가고 전투/처치/카드 루프로 복귀하지 못합니다.
            if (visibleTarget == null)
            {
                moveDirection.y = 0f;
                if (moveDirection.sqrMagnitude > 0.01f)
                {
                    aimDirection = moveDirection.normalized;
                    aimHeld = false;
                }
            }
        }

        private void ApplyMeleeSkillUseAssist(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            ref Vector3 aimDirection,
            ref bool aimHeld,
            ref bool fire,
            ref bool fireHeld,
            ref bool firePressed,
            ref bool skillHeld,
            ref bool skillPressed,
            ref bool skillReleased)
        {
            if (!CanSelectSkillAction(weaponData)
                || !IsSkillUseContextUseful(weaponData, visibleTarget)
                || weaponData is not MeleeWeaponData meleeData
                || meleeData.SkillData == null)
            {
                return;
            }

            if (visibleTarget != null)
            {
                aimDirection = GetDirectionToTarget(visibleTarget);
                aimHeld = true;
            }

            fire = false;
            fireHeld = false;
            firePressed = false;
            _lastSkillUseRequestHadUsefulContext = true;

            ApplySkillActivationMode(meleeData.SkillData, ref skillHeld, ref skillPressed, ref skillReleased);
        }

        private bool TryApplyUsefulSkillUseBridge(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            BotPolicyObjectiveIntent objectiveIntent,
            BotWorldObjectiveKind objectiveKind,
            Component objectiveTarget,
            ref Vector3 aimDirection,
            ref Vector3 aimWorldPoint,
            ref bool hasAimWorldPoint,
            ref bool aimHeld,
            ref bool fire,
            ref bool fireHeld,
            ref bool firePressed,
            ref bool skillHeld,
            ref bool skillPressed,
            ref bool skillReleased)
        {
            if (!CanSelectSkillAction(weaponData)
                || weaponData is not MeleeWeaponData meleeData
                || meleeData.SkillData == null)
            {
                return false;
            }

            bool usefulContext = IsSkillUseContextUseful(weaponData, visibleTarget, objectiveIntent);
            Component skillTarget = visibleTarget;
            if (!usefulContext && IsWorldObjectiveSkillUseContextUseful(meleeData.SkillData, weaponData, objectiveIntent))
            {
                usefulContext = true;
                skillTarget = objectiveTarget;
            }

            if (!usefulContext)
            {
                return false;
            }

            if (skillTarget != null)
            {
                aimWorldPoint = BotWorldObjectiveUtility.GetAimPoint(skillTarget);
                hasAimWorldPoint = true;
                aimDirection = GetDirectionToWorldPoint(aimWorldPoint, aimDirection);
                aimHeld = true;
            }

            fire = false;
            fireHeld = false;
            firePressed = false;
            ApplySkillActivationMode(meleeData.SkillData, ref skillHeld, ref skillPressed, ref skillReleased);
            _lastSkillUseRequestHadUsefulContext = true;
            return true;
        }

        private static void ApplySkillActivationMode(
            MeleeSkillData skillData,
            ref bool skillHeld,
            ref bool skillPressed,
            ref bool skillReleased)
        {
            switch (skillData.ActivationMode)
            {
                case SkillActivationMode.Hold:
                    skillHeld = true;
                    skillPressed = true;
                    skillReleased = false;
                    break;
                case SkillActivationMode.AimRelease:
                    skillHeld = false;
                    skillPressed = true;
                    skillReleased = true;
                    break;
                default:
                    skillHeld = false;
                    skillPressed = true;
                    skillReleased = false;
                    break;
            }
        }

        private Vector3 BuildWorldObjectiveCombatMoveDirection(
            BotWorldObjectiveKind objectiveKind,
            Component objectiveTarget,
            WeaponData weaponData,
            Vector3 navigationTargetPosition,
            Vector3 objectiveAimPoint)
        {
            if (objectiveKind != BotWorldObjectiveKind.Mob
                || objectiveTarget == null
                || weaponData == null
                || weaponData is MeleeWeaponData)
            {
                return Vector3.zero;
            }

            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, objectiveTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, objectiveTarget.transform.position);
            }

            float desiredDistance = Mathf.Max(GetPreferredCombatDistance(weaponData) * 0.85f, 3.5f);
            const float distanceBandTolerance = 1f;
            if (surfaceDistance > desiredDistance + distanceBandTolerance)
            {
                return BuildWorldObjectiveApproachDirection(navigationTargetPosition, objectiveAimPoint, Vector3.zero);
            }

            if (surfaceDistance >= desiredDistance - distanceBandTolerance)
            {
                return Vector3.zero;
            }

            Vector3 awayDirection = transform.position - objectiveTarget.transform.position;
            awayDirection.y = 0f;
            if (awayDirection.sqrMagnitude > 0.0001f)
            {
                return awayDirection.normalized;
            }

            Vector3 fallbackDirection = transform.position - objectiveAimPoint;
            fallbackDirection.y = 0f;
            if (fallbackDirection.sqrMagnitude > 0.0001f)
            {
                return fallbackDirection.normalized;
            }

            return -BuildWorldObjectiveApproachDirection(navigationTargetPosition, objectiveAimPoint, Vector3.zero);
        }

        private Vector3 ApplyCombatMovementAssist(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 policyMoveDirection,
            Vector3 combatAimDirection)
        {
            if (visibleTarget == null
                || weaponData == null
                || ShouldPrioritizeSupplyNavigation(weaponData))
            {
                return policyMoveDirection;
            }

            if (!_useCombatMovementAssist)
            {
                return policyMoveDirection;
            }

            Vector3 assistDirection = BuildVisibleTargetMoveDirection(visibleTarget, weaponData, combatAimDirection);
            if (assistDirection.sqrMagnitude <= 0.0001f)
            {
                if (ShouldHoldVisibleTargetCombatPosition(visibleTarget, weaponData))
                {
                    return Vector3.zero;
                }

                return policyMoveDirection;
            }

            bool lineOfFireBlocked = IsTargetFireLineBlocked(weaponData, visibleTarget);
            float assistWeight = lineOfFireBlocked ? 1f : Mathf.Clamp01(_combatMovementAssistWeight);
            if (assistWeight <= 0f)
            {
                return policyMoveDirection;
            }

            Vector3 blendedDirection = policyMoveDirection * (1f - assistWeight) + assistDirection * assistWeight;
            return blendedDirection.sqrMagnitude > 1f ? blendedDirection.normalized : blendedDirection;
        }

        private Vector3 ResolveLogicMovementOverride(
            Vector3 policyMoveDirection,
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            bool hasNavigationTarget,
            Vector3 navigationTargetPosition,
            BotWorldObjectiveKind objectiveKind,
            Component objectiveTarget,
            bool prioritizeSupplyObjective,
            bool prioritizeMobThreatObjective)
        {
            WeaponData effectiveWeaponData = weaponData ?? GetEquippedWeaponData();
            if (visibleTarget != null
                && HasRealWeaponEquipped()
                && effectiveWeaponData != null
                && !prioritizeMobThreatObjective)
            {
                Vector3 visibleTargetMoveDirection = BuildVisibleTargetMoveDirection(
                    visibleTarget,
                    effectiveWeaponData,
                    GetDirectionToTarget(visibleTarget));
                return ApplyMapLimitBlockedMoveLogicDetour(
                    visibleTargetMoveDirection,
                    visibleTarget,
                    effectiveWeaponData);
            }

            if (!hasNavigationTarget)
            {
                return TryResolveNavigationFailureFallbackDirection(
                    transform.position,
                    effectiveWeaponData,
                    visibleTarget,
                    out Vector3 navigationFallbackDirection)
                    ? ApplyMapLimitBlockedMoveLogicDetour(navigationFallbackDirection, visibleTarget, effectiveWeaponData)
                    : Vector3.zero;
            }

            if (!HasRealWeaponEquipped()
                && (HasOpenedLootBoxThisEpisode() || _stage07PostLootPickupFocus))
            {
                float postLootWeaponSearchRadius = Mathf.Max(_lootBoxSearchRadius, _explorationSearchRadius);
                if (TryFindPostLootWeaponItem(
                        postLootWeaponSearchRadius,
                        out NetworkedItem postLootWeaponItem,
                        ResolveOxygenDepletionManager())
                    && postLootWeaponItem != null)
                {
                    if (TryGetNavMeshDirection(postLootWeaponItem.transform.position, out Vector3 weaponItemDirection, out _))
                    {
                        return ApplyMapLimitBlockedMoveLogicDetour(weaponItemDirection, visibleTarget, effectiveWeaponData);
                    }
                }
            }

            if (objectiveTarget != null
                && TryResolveWorldObjectiveFire(objectiveKind, objectiveTarget, weaponData, out Vector3 objectiveAimPoint))
            {
                if (objectiveKind == BotWorldObjectiveKind.Mob)
                {
                    return BuildWorldObjectiveCombatMoveDirection(
                        objectiveKind,
                        objectiveTarget,
                        weaponData,
                        navigationTargetPosition,
                        objectiveAimPoint);
                }

                return Vector3.zero;
            }

            if (TryGetNavMeshDirection(navigationTargetPosition, out Vector3 navigationDirection, out _))
            {
                return ApplyMapLimitBlockedMoveLogicDetour(navigationDirection, visibleTarget, effectiveWeaponData);
            }

            if (TryResolveNavigationFailureFallbackDirection(
                    navigationTargetPosition,
                    effectiveWeaponData,
                    visibleTarget,
                    out Vector3 navigationRecoveryDirection))
            {
                return ApplyMapLimitBlockedMoveLogicDetour(navigationRecoveryDirection, visibleTarget, effectiveWeaponData);
            }

            return Vector3.zero;
        }

        private bool TryResolveNavigationFailureFallbackDirection(
            Vector3 failedTargetPosition,
            WeaponData weaponData,
            PlayerCombat visibleTarget,
            out Vector3 fallbackDirection)
        {
            fallbackDirection = Vector3.zero;
            failedTargetPosition.y = transform.position.y;
            if ((failedTargetPosition - transform.position).sqrMagnitude > 1f)
            {
                _previousExplorationDestination = failedTargetPosition;
                _hasPreviousExplorationDestination = true;
                _previousExplorationAvoidRadius = Mathf.Max(_previousExplorationAvoidRadius, _stuckWorldObjectiveAvoidRadius);
            }

            ClearWorldObjective();
            _nextWorldObjectiveRefreshTime = 0f;
            _lastMapLimitForcedRepathTime = Time.time;
            RefreshWorldObjectiveIfNeeded(weaponData, visibleTarget, forceRefresh: true);
            if (_hasWorldObjective
                && TryGetNavMeshDirection(_worldObjectivePosition, out fallbackDirection, out _))
            {
                return fallbackDirection.sqrMagnitude > 0.0001f;
            }

            OxygenDepletionManager oxygenDepletionManager = ResolveOxygenDepletionManager();
            if (BotWorldObjectiveUtility.TrySelectExplorationPoint(
                    transform,
                    _explorationMinDistance,
                    _explorationSearchRadius,
                    _previousExplorationDestination,
                    _hasPreviousExplorationDestination,
                    _previousExplorationAvoidRadius,
                    out Vector3 explorationPoint,
                    oxygenDepletionManager)
                && TryGetNavMeshDirection(explorationPoint, out fallbackDirection, out _))
            {
                SetWorldObjective(BotWorldObjectiveKind.ExplorationPoint, null, explorationPoint);
                _previousExplorationDestination = explorationPoint;
                _hasPreviousExplorationDestination = true;
                return fallbackDirection.sqrMagnitude > 0.0001f;
            }

            Vector3 escapeSourceDirection = ResolveNavigationFailureEscapeSourceDirection();
            return TryBuildNavMeshEscapeDirection(escapeSourceDirection, out fallbackDirection);
        }

        private Vector3 ResolveNavigationFailureEscapeSourceDirection()
        {
            if (_hasRecentMapLimitBlockedMoveDirection && _recentMapLimitBlockedMoveDirection.sqrMagnitude > 0.0001f)
            {
                return -_recentMapLimitBlockedMoveDirection;
            }

            if (_lastNonZeroMoveDirection.sqrMagnitude > 0.0001f)
            {
                return -_lastNonZeroMoveDirection;
            }

            Vector3 backward = -transform.forward;
            backward.y = 0f;
            return backward.sqrMagnitude > 0.0001f ? backward.normalized : Vector3.back;
        }

        private Vector3 ApplyMapLimitBlockedMoveLogicDetour(
            Vector3 requestedMoveDirection,
            PlayerCombat visibleTarget,
            WeaponData weaponData)
        {
            if (!_enableMapLimitLogicDetour)
            {
                return requestedMoveDirection;
            }

            requestedMoveDirection = FlattenAndNormalize(requestedMoveDirection, Vector3.zero);
            if (requestedMoveDirection.sqrMagnitude <= 0.0001f)
            {
                return requestedMoveDirection;
            }

            bool probeResolved = ProbeMapLimitDirection(requestedMoveDirection, out float currentClearance01, out bool isBlocked);
            bool isPhysicallyStalled = _consecutiveMapLimitPhysicalStalledMoveCount > MAP_LIMIT_PHYSICAL_STALLED_MOVE_GRACE_DECISIONS;
            bool repeatsRecentBlockedMove = _hasRecentMapLimitBlockedMoveDirection
                                            && Vector3.Dot(requestedMoveDirection, _recentMapLimitBlockedMoveDirection) > 0.65f;
            bool requestedMoveStillUnsafe = probeResolved
                                           && isBlocked
                                           && currentClearance01 <= MAP_LIMIT_UNSAFE_MOVE_CLEARANCE_THRESHOLD;
            bool requestedMoveOpen = probeResolved
                                     && !isBlocked
                                     && currentClearance01 >= MAP_LIMIT_OPEN_MOVE_CLEARANCE_THRESHOLD;
            if (requestedMoveOpen && !repeatsRecentBlockedMove)
            {
                _consecutiveMapLimitPhysicalStalledMoveCount = 0;
                ClearMapLimitForcedEscapeDirection();
                return requestedMoveDirection;
            }

            bool shouldContinueForcedEscape = requestedMoveStillUnsafe || repeatsRecentBlockedMove;
            if (TryUseHeldMapLimitEscapeDirection(
                    requestedMoveDirection,
                    shouldContinueForcedEscape,
                    out Vector3 heldEscapeDirection))
            {
                return heldEscapeDirection;
            }

            if (!probeResolved && !isPhysicallyStalled && !repeatsRecentBlockedMove)
            {
                return requestedMoveDirection;
            }

            if (isPhysicallyStalled || repeatsRecentBlockedMove)
            {
                currentClearance01 = Mathf.Min(currentClearance01, 0f);
                isBlocked = true;
                ForceRecoverStuckWorldObjectiveIfNeeded();
                Vector3 escapeSourceDirection = repeatsRecentBlockedMove
                    ? _recentMapLimitBlockedMoveDirection
                    : requestedMoveDirection;
                if (TryBuildMeleeDistanceCorrectionDirection(
                        visibleTarget,
                        weaponData,
                        requestedMoveDirection,
                        out Vector3 meleeAdvanceDirection))
                {
                    _episodeMapLimitLogicDetourCount++;
                    _hasRecentMapLimitBlockedMoveDirection = false;
                    _recentMapLimitBlockedMoveDirection = Vector3.zero;
                    return meleeAdvanceDirection;
                }

                if (TryBuildNavMeshEscapeDirection(-escapeSourceDirection, out Vector3 escapeDirection))
                {
                    return CommitMapLimitForcedEscapeDirection(escapeDirection);
                }

                if (TryResolveMapLimitFallbackEscapeDirection(escapeSourceDirection, out Vector3 fallbackEscapeDirection))
                {
                    return CommitMapLimitForcedEscapeDirection(fallbackEscapeDirection);
                }

                if (TryResolveMapLimitShortEscapeDirection(escapeSourceDirection, out Vector3 shortEscapeDirection))
                {
                    return CommitMapLimitForcedEscapeDirection(shortEscapeDirection);
                }
            }
            else if (!isBlocked)
            {
                return requestedMoveDirection;
            }

            if (isBlocked
                && visibleTarget != null
                && TryBuildVisibleTargetBlockedMoveRecoveryDirection(
                    visibleTarget,
                    weaponData,
                    requestedMoveDirection,
                    out Vector3 immediateTargetRecoveryDirection))
            {
                _episodeMapLimitLogicDetourCount++;
                _hasRecentMapLimitBlockedMoveDirection = false;
                _recentMapLimitBlockedMoveDirection = Vector3.zero;
                return immediateTargetRecoveryDirection;
            }

            if (isBlocked && TryBuildNavMeshEscapeDirection(-requestedMoveDirection, out Vector3 immediateEscapeDirection))
            {
                return CommitMapLimitForcedEscapeDirection(immediateEscapeDirection);
            }

            if (isBlocked
                && visibleTarget != null
                && weaponData != null
                && TryGetNavMeshDirection(visibleTarget, out Vector3 targetNavigationDirection, out _)
                && TryBuildLineOfFireRepositionDirection(
                    visibleTarget,
                    weaponData,
                    GetDirectionToTarget(visibleTarget),
                    targetNavigationDirection,
                    true,
                    out Vector3 lineOfFireDetourDirection)
                && lineOfFireDetourDirection.sqrMagnitude > 0.0001f)
            {
                _episodeMapLimitLogicDetourCount++;
                _hasRecentMapLimitBlockedMoveDirection = false;
                _recentMapLimitBlockedMoveDirection = Vector3.zero;
                return lineOfFireDetourDirection;
            }

            if (isBlocked
                && visibleTarget != null
                && TryBuildVisibleTargetBlockedMoveRecoveryDirection(
                    visibleTarget,
                    weaponData,
                    requestedMoveDirection,
                    out Vector3 targetRecoveryDirection))
            {
                _episodeMapLimitLogicDetourCount++;
                _hasRecentMapLimitBlockedMoveDirection = false;
                _recentMapLimitBlockedMoveDirection = Vector3.zero;
                return targetRecoveryDirection;
            }

            if (isBlocked
                && visibleTarget != null
                && TryGetNavMeshDirection(visibleTarget, out Vector3 targetDetourDirection, out _)
                && IsMapLimitDetourDirectionUsable(targetDetourDirection)
                && targetDetourDirection.sqrMagnitude > 0.0001f)
            {
                _episodeMapLimitLogicDetourCount++;
                _hasRecentMapLimitBlockedMoveDirection = false;
                _recentMapLimitBlockedMoveDirection = Vector3.zero;
                return targetDetourDirection;
            }

            if (isBlocked
                && _hasWorldObjective
                && IsCurrentWorldObjectiveValid()
                && TryGetNavMeshDirection(_worldObjectivePosition, out Vector3 objectiveDetourDirection, out _)
                && IsMapLimitDetourDirectionUsable(objectiveDetourDirection)
                && objectiveDetourDirection.sqrMagnitude > 0.0001f)
            {
                _episodeMapLimitLogicDetourCount++;
                _hasRecentMapLimitBlockedMoveDirection = false;
                _recentMapLimitBlockedMoveDirection = Vector3.zero;
                return objectiveDetourDirection;
            }

            if (TryResolveMapLimitLogicDetourDirection(
                    requestedMoveDirection,
                    currentClearance01,
                    out Vector3 detourDirection))
            {
                _episodeMapLimitLogicDetourCount++;
                _hasRecentMapLimitBlockedMoveDirection = false;
                _recentMapLimitBlockedMoveDirection = Vector3.zero;
                return detourDirection;
            }

            if (isBlocked && TryResolveMapLimitFallbackEscapeDirection(requestedMoveDirection, out Vector3 fallbackDetourDirection))
            {
                return CommitMapLimitForcedEscapeDirection(fallbackDetourDirection);
            }

            if ((isBlocked || isPhysicallyStalled || repeatsRecentBlockedMove)
                && TryResolveMapLimitShortEscapeDirection(requestedMoveDirection, out Vector3 shortDetourDirection))
            {
                return CommitMapLimitForcedEscapeDirection(shortDetourDirection);
            }

            return SuppressUnsafeMapLimitMove(requestedMoveDirection);
        }

        private bool TryUseHeldMapLimitEscapeDirection(
            Vector3 requestedMoveDirection,
            bool shouldContinueForcedEscape,
            out Vector3 escapeDirection)
        {
            escapeDirection = Vector3.zero;
            if (Time.time > _mapLimitForcedEscapeUntilTime)
            {
                ClearMapLimitForcedEscapeDirection();
                return false;
            }

            Vector3 heldDirection = FlattenAndNormalize(_mapLimitForcedEscapeDirection, Vector3.zero);
            if (heldDirection.sqrMagnitude <= 0.0001f)
            {
                ClearMapLimitForcedEscapeDirection();
                return false;
            }

            requestedMoveDirection = FlattenAndNormalize(requestedMoveDirection, Vector3.zero);
            if (!shouldContinueForcedEscape
                && requestedMoveDirection.sqrMagnitude > 0.0001f
                && Vector3.Dot(heldDirection, requestedMoveDirection) < 0.15f)
            {
                ClearMapLimitForcedEscapeDirection();
                return false;
            }

            if (ProbeMapLimitDirection(heldDirection, out float clearance01, out bool blocked)
                && (!blocked || clearance01 >= MAP_LIMIT_FORCED_ESCAPE_MIN_CLEARANCE))
            {
                escapeDirection = heldDirection;
                return true;
            }

            ClearMapLimitForcedEscapeDirection();
            return false;
        }

        private void ClearMapLimitForcedEscapeDirection()
        {
            _mapLimitForcedEscapeDirection = Vector3.zero;
            _mapLimitForcedEscapeUntilTime = float.NegativeInfinity;
        }

        private Vector3 CommitMapLimitForcedEscapeDirection(Vector3 escapeDirection)
        {
            escapeDirection = FlattenAndNormalize(escapeDirection, Vector3.zero);
            if (escapeDirection.sqrMagnitude <= 0.0001f)
            {
                return Vector3.zero;
            }

            _episodeMapLimitLogicDetourCount++;
            _hasRecentMapLimitBlockedMoveDirection = false;
            _recentMapLimitBlockedMoveDirection = Vector3.zero;
            _mapLimitForcedEscapeDirection = escapeDirection;
            _mapLimitForcedEscapeUntilTime = Time.time + MAP_LIMIT_FORCED_ESCAPE_HOLD_SECONDS;
            return escapeDirection;
        }

        private void ForceRecoverStuckWorldObjectiveIfNeeded()
        {
            if (!_hasWorldObjective
                || !IsPathProgressRewardObjective(_worldObjectiveKind)
                || Time.time - _lastMapLimitForcedRepathTime < _worldObjectiveStationaryRepathCooldownSeconds)
            {
                return;
            }

            _previousExplorationDestination = _worldObjectivePosition;
            _hasPreviousExplorationDestination = true;
            _previousExplorationAvoidRadius = Mathf.Max(_previousExplorationAvoidRadius, _stuckWorldObjectiveAvoidRadius);
            ClearWorldObjective();
            _nextWorldObjectiveRefreshTime = 0f;
            _lastMapLimitForcedRepathTime = Time.time;
        }

        private bool TryResolveMapLimitLogicDetourDirection(
            Vector3 requestedMoveDirection,
            float currentClearance01,
            out Vector3 detourDirection)
        {
            detourDirection = Vector3.zero;
            float bestScore = float.NegativeInfinity;
            float bestClearance01 = currentClearance01;

            for (int i = 0; i < MAP_LIMIT_LOGIC_DETOUR_ANGLES.Length; i++)
            {
                Vector3 candidateDirection = Quaternion.AngleAxis(MAP_LIMIT_LOGIC_DETOUR_ANGLES[i], Vector3.up) * requestedMoveDirection;
                candidateDirection = FlattenAndNormalize(candidateDirection, Vector3.zero);
                if (candidateDirection.sqrMagnitude <= 0.0001f
                    || !ProbeMapLimitDirection(candidateDirection, out float candidateClearance01, out bool candidateBlocked))
                {
                    continue;
                }

                if (candidateBlocked && candidateClearance01 <= MAP_LIMIT_UNSAFE_MOVE_CLEARANCE_THRESHOLD)
                {
                    continue;
                }

                float alignment = Mathf.Clamp01((Vector3.Dot(requestedMoveDirection, candidateDirection) + 1f) * 0.5f);
                float score = candidateClearance01 + alignment * MAP_LIMIT_LOGIC_DETOUR_ALIGNMENT_WEIGHT;
                if (score <= bestScore)
                {
                    continue;
                }

                bestScore = score;
                bestClearance01 = candidateClearance01;
                detourDirection = candidateDirection;
            }

            return detourDirection.sqrMagnitude > 0.0001f
                   && bestClearance01 >= currentClearance01 + MAP_LIMIT_LOGIC_DETOUR_MIN_CLEARANCE_GAIN;
        }

        private bool TryResolveMapLimitFallbackEscapeDirection(Vector3 requestedMoveDirection, out Vector3 fallbackDetourDirection)
        {
            fallbackDetourDirection = Vector3.zero;
            Vector3[] candidateDirections =
            {
                -requestedMoveDirection,
                Quaternion.AngleAxis(90f, Vector3.up) * requestedMoveDirection,
                Quaternion.AngleAxis(-90f, Vector3.up) * requestedMoveDirection,
                Quaternion.AngleAxis(135f, Vector3.up) * requestedMoveDirection,
                Quaternion.AngleAxis(-135f, Vector3.up) * requestedMoveDirection
            };

            for (int i = 0; i < candidateDirections.Length; i++)
            {
                Vector3 candidateDirection = FlattenAndNormalize(candidateDirections[i], Vector3.zero);
                if (candidateDirection.sqrMagnitude > 0.0001f && IsMapLimitDetourDirectionUsable(candidateDirection))
                {
                    fallbackDetourDirection = candidateDirection;
                    return true;
                }
            }

            return false;
        }

        private bool TryResolveMapLimitShortEscapeDirection(Vector3 blockedDirection, out Vector3 escapeDirection)
        {
            escapeDirection = Vector3.zero;
            blockedDirection = FlattenAndNormalize(blockedDirection, Vector3.forward);
            Vector3[] candidateDirections =
            {
                -blockedDirection,
                Quaternion.AngleAxis(45f, Vector3.up) * -blockedDirection,
                Quaternion.AngleAxis(-45f, Vector3.up) * -blockedDirection,
                Quaternion.AngleAxis(90f, Vector3.up) * -blockedDirection,
                Quaternion.AngleAxis(-90f, Vector3.up) * -blockedDirection,
                Quaternion.AngleAxis(135f, Vector3.up) * -blockedDirection,
                Quaternion.AngleAxis(-135f, Vector3.up) * -blockedDirection,
                Quaternion.AngleAxis(180f, Vector3.up) * -blockedDirection
            };

            return TrySelectNavMeshCandidateDirection(
                candidateDirections,
                -blockedDirection,
                MAP_LIMIT_SHORT_ESCAPE_PROBE_DISTANCE,
                MAP_LIMIT_SHORT_ESCAPE_SAMPLE_DISTANCE,
                null,
                null,
                out escapeDirection);
        }

        private bool IsMapLimitDetourDirectionUsable(Vector3 direction)
        {
            return ProbeMapLimitDirection(direction, out float clearance01, out bool blocked)
                   && (!blocked || clearance01 > MAP_LIMIT_UNSAFE_MOVE_CLEARANCE_THRESHOLD);
        }

        private Vector3 SuppressUnsafeMapLimitMove(Vector3 moveDirection)
        {
            moveDirection = FlattenAndNormalize(moveDirection, Vector3.zero);
            if (moveDirection.sqrMagnitude <= 0.0001f)
            {
                return Vector3.zero;
            }

            if (!ProbeMapLimitDirection(moveDirection, out float clearance01, out bool blocked)
                || !blocked
                || clearance01 > MAP_LIMIT_UNSAFE_MOVE_CLEARANCE_THRESHOLD)
            {
                return moveDirection;
            }

            // 모든 우회 후보가 실패했을 때도 벽/오브젝트를 계속 미는 입력은 내보내지 않습니다.
            // 정책 선택 자체는 보상에서 계속 패널티를 받아 학습 신호가 유지됩니다.
            return Vector3.zero;
        }

        private Vector3 ApplyCombatAimAssist(PlayerCombat visibleTarget, WeaponData weaponData, Vector3 policyAimDirection)
        {
            if (!_useCombatAimAssist || visibleTarget == null || weaponData == null || ShouldPrioritizeSupplyNavigation(weaponData))
            {
                return policyAimDirection;
            }

            Vector3 fallbackDirection = GetDirectionToTarget(visibleTarget);
            Vector3 assistedAimDirection = ResolveCombatAimDirection(visibleTarget, weaponData, fallbackDirection);
            if (assistedAimDirection.sqrMagnitude <= 0.0001f)
            {
                return policyAimDirection;
            }

            Vector3 normalizedPolicyAim = FlattenAndNormalize(policyAimDirection, assistedAimDirection);
            float alignment = ResolveFireOpportunityAlignment(visibleTarget, weaponData, normalizedPolicyAim);
            float assistWeight = Mathf.Clamp01(_combatAimAssistWeight);
            if (alignment < _combatAimAssistAlignmentFloor)
            {
                assistWeight = Mathf.Max(assistWeight, 0.95f);
            }

            Vector3 blendedAimDirection = Vector3.Slerp(normalizedPolicyAim, assistedAimDirection, assistWeight);
            blendedAimDirection.y = 0f;
            return blendedAimDirection.sqrMagnitude > 0.0001f ? blendedAimDirection.normalized : assistedAimDirection;
        }

        private void ApplyCombatReadyFireAssist(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 aimDirection,
            ref bool fire,
            ref bool fireHeld,
            ref bool firePressed)
        {
            if (!_useCombatReadyFireAssist
                || fire
                || visibleTarget == null
                || weaponData == null
                || ShouldPrioritizeSupplyNavigation(weaponData)
                || !IsWeaponReadyForTargetFire(weaponData, visibleTarget))
            {
                return;
            }

            float alignment = ResolveFireOpportunityAlignment(visibleTarget, weaponData, aimDirection);
            if (alignment < _combatReadyFireAssistAlignment)
            {
                return;
            }

            // Stage07 통합 단계는 루팅 직후 fire branch가 닫히면 좋은 조준/거리 상태에서도 공격하지 않는 로컬 최적점에 빠집니다.
            // 안전 보조는 이미 사거리·쿨다운·조준 조건을 만족한 틱에서만 입력을 보강해 실제 전투 경험을 유지합니다.
            fire = true;
            fireHeld = ShouldHoldFireInput(weaponData, true);
            firePressed = ShouldPressFireInput(weaponData, true, false);
            UpdateSemiAutoFireIntentBuffer(weaponData, visibleTarget, true);
            UpdateFullAutoFireIntentBuffer(weaponData, visibleTarget, true);
        }

        private void StabilizeAimWhileNavigatingWithoutTarget(
            PlayerCombat visibleTarget,
            Vector3 moveDirection,
            ref Vector3 aimDirection,
            ref Vector3 aimWorldPoint,
            ref bool hasAimWorldPoint,
            ref bool aimHeld)
        {
            if (visibleTarget != null)
            {
                return;
            }

            Vector3 stableMoveDirection = FlattenAndNormalize(moveDirection, Vector3.zero);
            if (stableMoveDirection.sqrMagnitude <= 0.0025f)
            {
                return;
            }

            // 탐색/탈출 이동 중 조준 스윕이 계속 바뀌면 캐릭터가 이동 방향과 무관하게 빙글빙글 도는 것처럼 보입니다.
            // 전투 표적이 없을 때는 사람이 이동하듯 이동 방향을 바라보게 고정합니다.
            aimDirection = stableMoveDirection;
            aimWorldPoint = transform.position + stableMoveDirection * 4f;
            hasAimWorldPoint = false;
            aimHeld = false;
        }

        private void SuppressFinalInvalidCombatFire(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            ref bool fire,
            ref bool fireHeld,
            ref bool firePressed)
        {
            if ((!fire && !fireHeld && !firePressed)
                || visibleTarget == null
                || weaponData == null
                || weaponData is MeleeWeaponData)
            {
                return;
            }

            if (TryResolveFireReadiness(
                    weaponData,
                    visibleTarget,
                    out FireReadinessBlockReason blockReason,
                    out _,
                    out _))
            {
                return;
            }

            if (blockReason == FireReadinessBlockReason.Cooldown)
            {
                return;
            }

            _lastPolicySuppressedFireRequest = true;
            _lastPolicySuppressedFireBlockReason = blockReason;
            fire = false;
            fireHeld = false;
            firePressed = false;
            ConsumeSemiAutoFireIntentBuffer();
            ConsumeFullAutoFireIntentBuffer();
        }

        private void SuppressCombatFireWhenAimIsUnsafe(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 aimDirection,
            ref bool fire,
            ref bool fireHeld,
            ref bool firePressed)
        {
            if (!fire
                || visibleTarget == null
                || weaponData == null
                || weaponData is MeleeWeaponData
                || ShouldPrioritizeSupplyNavigation(weaponData))
            {
                return;
            }

            if (!HasProjectileLineOfFireToTarget(weaponData, visibleTarget))
            {
                _lastPolicySuppressedFireRequest = true;
                _lastPolicySuppressedFireBlockReason = FireReadinessBlockReason.LineOfSightBlocked;
                fire = false;
                fireHeld = false;
                firePressed = false;
                ConsumeSemiAutoFireIntentBuffer();
                ConsumeFullAutoFireIntentBuffer();
                return;
            }

            float alignment = ResolveFireOpportunityAlignment(visibleTarget, weaponData, aimDirection);
            float requiredAlignment = Mathf.Min(_combatReadyFireAssistAlignment, _fireOpportunityAlignment);
            if (alignment >= requiredAlignment)
            {
                return;
            }

            // 원거리 무기는 표적 방향 정렬이 깨진 틱에서 발사를 유지하면 "적을 보는 척하면서 주변에 난사"하는 체감이 됩니다.
            // 발사 의도는 버퍼가 보존하므로, 다음 정렬 가능 틱에서 즉시 다시 발사됩니다.
            fire = false;
            fireHeld = false;
            firePressed = false;
        }

        private void ResolveSkillActionState(
            bool skillActionHeld,
            WeaponData weaponData,
            out bool skillHeld,
            out bool skillPressed,
            out bool skillReleased)
        {
            skillHeld = false;
            skillPressed = false;
            skillReleased = false;

            if (weaponData is not MeleeWeaponData meleeData || !meleeData.HasSkill || meleeData.SkillData == null)
            {
                ResetSkillActionLatchState();
                return;
            }

            if (!_allowSkillAction)
            {
                ResetSkillActionLatchState();
                return;
            }

            MeleeSkillData skillData = meleeData.SkillData;
            bool wasHeld = _lastSkillActionHeld;
            if (skillActionHeld && !wasHeld)
            {
                _skillActionHoldStartTime = Time.time;
                _skillActionAutoReleasedForCurrentHold = false;
            }

            bool retryPressed = _enableLegacySkillInputAdapters && skillActionHeld && wasHeld && ShouldRetrySkillPressWhileHeld();
            bool autoReleaseAimRelease = _enableLegacySkillInputAdapters && ShouldAutoReleaseAimReleaseSkill(skillData, skillActionHeld, wasHeld);
            _lastSkillActionHeld = autoReleaseAimRelease ? false : skillActionHeld;

            if (skillData.ActivationMode == SkillActivationMode.Instant)
            {
                // BC/ML 정책이 스킬 branch를 에피소드 초반부터 계속 1로 유지하면,
                // 장비 장착/게임 상태 준비 전의 첫 rising edge가 사라져 실제 스킬 발동이 0으로 고착될 수 있습니다.
                // 스킬이 현재 사용 가능해진 프레임에는 held 상태에서도 press pulse를 재발행해 정책 의도를 서버 입력으로 복구합니다.
                skillPressed = skillActionHeld && (!wasHeld || retryPressed);
                skillHeld = false;
                skillReleased = false;
            }
            else if (skillData.ActivationMode == SkillActivationMode.AimRelease)
            {
                // AimRelease 스킬은 release edge에서 실제 발동합니다. 정책/BC가 branch를 계속 1로 붙잡으면
                // 발동 edge가 영원히 오지 않으므로, 사람 입력의 짧은 조준 후 릴리즈를 어댑터에서 보장합니다.
                skillHeld = skillActionHeld && !autoReleaseAimRelease;
                skillPressed = skillActionHeld && (!wasHeld || retryPressed) && !autoReleaseAimRelease;
                skillReleased = (!skillActionHeld && wasHeld) || autoReleaseAimRelease;
            }
            else
            {
                skillHeld = skillActionHeld;
                skillPressed = skillActionHeld && (!wasHeld || retryPressed);
                skillReleased = !skillActionHeld && wasHeld;
            }

            _policySkillHeld = skillHeld;
            _policySkillPressed = skillPressed;
            _policySkillReleased = skillReleased;
        }

        private bool ShouldRetrySkillPressWhileHeld()
        {
            return _weapon != null && _weapon.CanUseSkill();
        }

        private bool ShouldAutoReleaseAimReleaseSkill(MeleeSkillData skillData, bool skillActionHeld, bool wasHeld)
        {
            if (!skillActionHeld
                || !wasHeld
                || _skillActionAutoReleasedForCurrentHold
                || skillData == null
                || skillData.ActivationMode != SkillActivationMode.AimRelease)
            {
                return false;
            }

            bool shouldRelease = Time.time - _skillActionHoldStartTime >= AIM_RELEASE_SKILL_AUTO_RELEASE_SECONDS;
            if (shouldRelease)
            {
                _skillActionAutoReleasedForCurrentHold = true;
            }

            return shouldRelease;
        }

        private void ResetSkillActionLatchState()
        {
            _lastSkillActionHeld = false;
            _policySkillHeld = false;
            _policySkillPressed = false;
            _policySkillReleased = false;
            _skillActionHoldStartTime = 0f;
            _skillActionAutoReleasedForCurrentHold = false;
        }

        private void ClearPolicyOneShotInputs()
        {
            if (!_policySkillPressed
                && !_policySkillReleased
                && !_lastCommandFrame.SkillPressed
                && !_lastCommandFrame.SkillReleased
                && !_lastCommandFrame.DashPressed
                && !_lastCommandFrame.ReloadPressed
                && !_lastCommandFrame.DropWeaponPressed)
            {
                return;
            }

            _policySkillPressed = false;
            _policySkillReleased = false;
            _lastCommandFrame = CreateCommandWithOneShotInputs(
                _lastCommandFrame,
                dashPressed: false,
                reloadPressed: false,
                _lastCommandFrame.SkillHeld,
                skillPressed: false,
                skillReleased: false,
                dropWeaponPressed: false);
        }

        private static BotCommandFrame CreateCommandWithOneShotInputs(
            BotCommandFrame source,
            bool dashPressed,
            bool reloadPressed,
            bool skillHeld,
            bool skillPressed,
            bool skillReleased,
            bool dropWeaponPressed)
        {
            return new BotCommandFrame(
                source.MoveDirection,
                source.AimDirection,
                source.AimWorldPoint,
                source.HasAimWorldPoint,
                dashPressed,
                source.AimHeld,
                source.FireHeld,
                source.FirePressed,
                reloadPressed,
                skillHeld,
                skillPressed,
                skillReleased,
                source.BallisticChargeNormalized,
                dropWeaponPressed);
        }

        private BotCommandFrame BuildVisibleTargetCombatCommand(PlayerCombat visibleTarget, WeaponData weaponData)
        {
            GunData gunData = weaponData as GunData;
            Vector3 aimDirection = ResolveCombatAimDirection(visibleTarget, weaponData, GetDirectionToTarget(visibleTarget));
            Vector3 aimWorldPoint = Vector3.zero;
            bool hasAimWorldPoint = false;
            float ballisticCharge = 1f;

            if (visibleTarget != null && gunData != null && gunData.UseBallisticTrajectory)
            {
                aimWorldPoint = GetBallisticTargetPoint(visibleTarget);
                hasAimWorldPoint = true;
                aimDirection = GetDirectionToWorldPoint(aimWorldPoint, aimDirection);
            }
            else if (visibleTarget != null)
            {
                aimWorldPoint = GetTargetObservationPoint(visibleTarget);
                hasAimWorldPoint = true;
                aimDirection = GetDirectionToWorldPoint(aimWorldPoint, aimDirection);
            }

            aimDirection = ResolveStableCombatAimDirection(visibleTarget, aimDirection);
            aimDirection = ResolveMeleeAimLock(visibleTarget, weaponData, aimDirection);
            bool shouldFire = ShouldFireAtVisibleTarget(visibleTarget, weaponData)
                              && IsWeaponReadyForTargetFire(weaponData, visibleTarget);
            Vector3 moveDirection = BuildVisibleTargetMoveDirection(visibleTarget, weaponData, aimDirection);
            if (_weapon != null && _weapon.IsReloading.Value)
            {
                shouldFire = false;
            }

            bool dashPressed = ShouldPressHeuristicDash(
                visibleTarget,
                weaponData,
                moveDirection,
                GetDirectionToTarget(visibleTarget),
                0f);

            return new BotCommandFrame(
                moveDirection,
                aimDirection,
                aimWorldPoint,
                hasAimWorldPoint,
                dashPressed,
                aimHeld: true,
                fireHeld: ShouldHoldFireInput(weaponData, shouldFire),
                firePressed: ShouldPressFireInput(weaponData, shouldFire),
                reloadPressed: ShouldRequestReload(gunData, visibleTarget),
                skillHeld: _policySkillHeld,
                skillPressed: _policySkillPressed,
                skillReleased: _policySkillReleased,
                ballisticChargeNormalized: ballisticCharge);
        }

        private Vector3 BuildVisibleTargetMoveDirection(PlayerCombat visibleTarget, WeaponData weaponData, Vector3 combatAimDirection)
        {
            if (visibleTarget == null)
            {
                return Vector3.zero;
            }

            Vector3 toTarget = visibleTarget.transform.position - transform.position;
            toTarget.y = 0f;
            float centerDistance = toTarget.magnitude;
            // 이동 방향은 조준 보간/리드샷 방향이 아니라 실제 표적 위치 기준으로 계산합니다.
            // 조준 방향으로 이동까지 계산하면 리드샷·스무딩 오차가 원형 궤도 이동으로 증폭됩니다.
            Vector3 directTargetDirection = FlattenAndNormalize(toTarget, combatAimDirection);
            if (directTargetDirection.sqrMagnitude <= 0.0001f)
            {
                directTargetDirection = FlattenAndNormalize(transform.forward, Vector3.forward);
            }

            bool hasNavigationDirection = TryGetNavMeshDirection(visibleTarget, out Vector3 navigationDirection, out _);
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
            Vector3 approachDirection = hasNavigationDirection && surfaceDistance > preferredDistance + 0.75f
                ? navigationDirection
                : directTargetDirection;
            bool forceCriticalRetreat = ShouldForceCriticalCombatRetreat(visibleTarget);

            Vector3 moveDirection;
            if (weaponData is MeleeWeaponData)
            {
                float meleeDesiredDistance = GetMeleeDesiredCombatDistance(weaponData);
                if (surfaceDistance > meleeDesiredDistance + 0.25f)
                {
                    // 근접 추격은 직선 방향이 아니라 NavMesh 다음 코너를 우선해 문/낮은 오브젝트 앞 밀기와
                    // 큰 방 전환 중 지그재그 정체를 줄입니다.
                    moveDirection = approachDirection
                                    + strafeDirection * strafeSign * MELEE_COMBAT_STRAFE_WEIGHT;
                }
                else if (surfaceDistance < meleeDesiredDistance - 0.2f)
                {
                    Vector3 retreatDirection = TryBuildNavMeshEscapeDirection(-directTargetDirection, out Vector3 meleeEscapeDirection)
                        ? meleeEscapeDirection
                        : -directTargetDirection;
                    moveDirection = retreatDirection * 0.45f;
                }
                else
                {
                    // 타격 거리 안에서는 전진 입력을 거의 제거해 상대 위로 파고들며 공격 판정이 빗나가는
                    // Hammer 계열 과근접 타임아웃을 줄이고, 조준/공격 안정성을 우선합니다.
                    moveDirection = ShouldFireAtVisibleTarget(visibleTarget, weaponData)
                        ? Vector3.zero
                        : approachDirection * 0.2f;
                }
            }
            else
            {
                GetPreferredCombatDistanceBand(weaponData, out float minDistance, out float maxDistance);
                float nearDistance = Mathf.Max(minDistance, 2.5f);
                float holdRetreatDistance = Mathf.Max(preferredDistance * 0.9f, nearDistance + 0.25f);
                float farDistance = Mathf.Min(maxDistance, preferredDistance + 0.75f);
                bool forceRecentDamageRetreat = ShouldForceRecentDamageRangedRetreat(
                    visibleTarget,
                    weaponData,
                    surfaceDistance,
                    nearDistance);
                bool shouldCloseDistanceForShot = TryResolveFireReadiness(
                    weaponData,
                    visibleTarget,
                    out FireReadinessBlockReason fireBlockReason,
                    out _,
                    out _)
                    == false
                    && (fireBlockReason == FireReadinessBlockReason.OutOfRange
                        || fireBlockReason == FireReadinessBlockReason.LineOfSightBlocked);
                if (forceCriticalRetreat || forceRecentDamageRetreat)
                {
                    // 치명 체력 또는 최근 피격 직후에는 좌우 스트레이프를 제거하고 적 반대 방향으로 빠져
                    // 제자리 회전과 맞딜 고착을 줄입니다. 최근 피격 후퇴는 사격 입력은 유지하되 이동만 안전 거리로 보정합니다.
                    float retreatWeight = forceCriticalRetreat
                        ? RANGED_COMBAT_BACKSTEP_WEIGHT
                        : RECENT_DAMAGE_RANGED_RETREAT_WEIGHT;
                    moveDirection = TryBuildNavMeshEscapeDirection(-directTargetDirection, out Vector3 criticalEscapeDirection)
                        ? criticalEscapeDirection * retreatWeight
                        : -directTargetDirection * retreatWeight;
                }
                else if (fireBlockReason == FireReadinessBlockReason.LineOfSightBlocked)
                {
                    // 총알 경로가 벽에 막힌 상태에서는 적정 거리라도 멈추지 않고 NavMesh 다음 코너로 이동해 사격 각을 다시 엽니다.
                    moveDirection = TryBuildLineOfFireRepositionDirection(
                            visibleTarget,
                            weaponData,
                            directTargetDirection,
                            navigationDirection,
                            hasNavigationDirection,
                            out Vector3 repositionDirection)
                        ? repositionDirection
                        : hasNavigationDirection
                            ? navigationDirection
                            : directTargetDirection;
                }
                else if (surfaceDistance < nearDistance)
                {
                    // 원거리 무기는 가까이 붙은 상태에서 좌우 스트레이프를 섞으면 서로 같은 방향으로 원형 회전하며 난사하는 패턴이 고착됩니다.
                    // 근접 상태에서는 조준은 적에게 유지하되 이동은 후퇴를 최우선으로 두어 다시 교전 거리대를 회복합니다.
                    moveDirection = TryBuildNavMeshEscapeDirection(-directTargetDirection, out Vector3 nearEscapeDirection)
                        ? nearEscapeDirection
                        : -directTargetDirection * RANGED_COMBAT_BACKSTEP_WEIGHT
                          + strafeDirection * strafeSign * RANGED_COMBAT_NEAR_STRAFE_WEIGHT;
                }
                else if (surfaceDistance < holdRetreatDistance)
                {
                    moveDirection = TryBuildNavMeshEscapeDirection(-directTargetDirection, out Vector3 holdEscapeDirection)
                        ? holdEscapeDirection * 0.65f
                        : -directTargetDirection * (RANGED_COMBAT_BACKSTEP_WEIGHT * 0.45f);
                }
                else if (surfaceDistance > farDistance || shouldCloseDistanceForShot)
                {
                    // 보이는 적이 사격 거리대 밖이면 멈춰서 조준만 하지 말고 먼저 사격 가능한 거리까지 좁힙니다.
                    // 이 접근도 실제 적 위치/NavMesh 방향 기준으로 계산해 벽이나 문 앞에서 제자리 정지를 줄입니다.
                    moveDirection = approachDirection * RANGED_COMBAT_APPROACH_WEIGHT
                                    + strafeDirection * strafeSign * RANGED_COMBAT_FAR_STRAFE_WEIGHT;
                }
                else
                {
                    // 적정 거리에서는 이동으로 원형 궤도를 만들기보다 멈춰서 조준과 발사 안정성을 우선합니다.
                    moveDirection = Vector3.zero;
                }
            }

            moveDirection = EnsureVisibleTargetLogicMovementProgress(
                visibleTarget,
                weaponData,
                moveDirection,
                directTargetDirection,
                navigationDirection,
                hasNavigationDirection,
                surfaceDistance);

            return moveDirection.sqrMagnitude > 1f ? moveDirection.normalized : moveDirection;
        }

        private Vector3 EnsureVisibleTargetLogicMovementProgress(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 moveDirection,
            Vector3 directTargetDirection,
            Vector3 navigationDirection,
            bool hasNavigationDirection,
            float surfaceDistance)
        {
            if (!_useLogicMovementOverride
                || visibleTarget == null
                || weaponData == null
                || moveDirection.sqrMagnitude > 0.0025f)
            {
                return moveDirection;
            }

            if (weaponData is MeleeWeaponData)
            {
                float meleeDesiredDistance = GetMeleeDesiredCombatDistance(weaponData);
                if (surfaceDistance > meleeDesiredDistance + 0.35f)
                {
                    Vector3 approachDirection = hasNavigationDirection
                        ? navigationDirection
                        : directTargetDirection;
                    approachDirection = FlattenAndNormalize(approachDirection, directTargetDirection);
                    return approachDirection.sqrMagnitude > 0.0001f
                        ? approachDirection
                        : moveDirection;
                }

                if (surfaceDistance < meleeDesiredDistance - 0.2f)
                {
                    return TryBuildNavMeshEscapeDirection(-directTargetDirection, out Vector3 meleeEscapeDirection)
                        ? meleeEscapeDirection * 0.45f
                        : -directTargetDirection * 0.45f;
                }

                return moveDirection;
            }

            GetPreferredCombatDistanceBand(weaponData, out float minDistance, out float maxDistance);
            if (surfaceDistance > maxDistance + 0.25f)
            {
                Vector3 approachDirection = hasNavigationDirection
                    ? navigationDirection
                    : directTargetDirection;
                approachDirection = FlattenAndNormalize(approachDirection, directTargetDirection);
                return approachDirection.sqrMagnitude > 0.0001f
                    ? approachDirection * RANGED_COMBAT_APPROACH_WEIGHT
                    : moveDirection;
            }

            if (surfaceDistance < minDistance - 0.25f)
            {
                return TryBuildNavMeshEscapeDirection(-directTargetDirection, out Vector3 escapeDirection)
                    ? escapeDirection
                    : -directTargetDirection * RANGED_COMBAT_BACKSTEP_WEIGHT;
            }

            if (IsTargetFireLineBlocked(weaponData, visibleTarget))
            {
                if (TryBuildLineOfFireRepositionDirection(
                        visibleTarget,
                        weaponData,
                        directTargetDirection,
                        navigationDirection,
                        hasNavigationDirection,
                        out Vector3 repositionDirection))
                {
                    return repositionDirection;
                }

                return hasNavigationDirection ? navigationDirection : directTargetDirection;
            }

            return moveDirection;
        }

        private bool TryBuildNavMeshEscapeDirection(Vector3 desiredEscapeDirection, out Vector3 escapeDirection)
        {
            escapeDirection = Vector3.zero;
            desiredEscapeDirection = FlattenAndNormalize(desiredEscapeDirection, Vector3.zero);
            if (desiredEscapeDirection.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            Vector3[] candidateDirections =
            {
                desiredEscapeDirection,
                Quaternion.Euler(0f, 35f, 0f) * desiredEscapeDirection,
                Quaternion.Euler(0f, -35f, 0f) * desiredEscapeDirection,
                Quaternion.Euler(0f, 70f, 0f) * desiredEscapeDirection,
                Quaternion.Euler(0f, -70f, 0f) * desiredEscapeDirection,
                Quaternion.Euler(0f, 110f, 0f) * desiredEscapeDirection,
                Quaternion.Euler(0f, -110f, 0f) * desiredEscapeDirection
            };

            return TrySelectNavMeshCandidateDirection(
                candidateDirections,
                desiredEscapeDirection,
                NAVMESH_ESCAPE_PROBE_DISTANCE,
                NAVMESH_ESCAPE_SAMPLE_DISTANCE,
                null,
                null,
                out escapeDirection);
        }

        private bool TryResolveUnarmedThreatEscapeTarget(PlayerCombat visibleTarget, out Vector3 escapePosition)
        {
            escapePosition = Vector3.zero;
            if (visibleTarget == null || HasRealWeaponEquipped())
            {
                return false;
            }

            Vector3 awayDirection = transform.position - visibleTarget.transform.position;
            awayDirection.y = 0f;
            awayDirection = FlattenAndNormalize(awayDirection, Vector3.zero);
            if (awayDirection.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            Vector3 escapeDirection = TryBuildNavMeshEscapeDirection(awayDirection, out Vector3 navEscapeDirection)
                ? navEscapeDirection
                : awayDirection;
            Vector3 desiredPosition = transform.position + escapeDirection * UNARMED_VISIBLE_TARGET_ESCAPE_DISTANCE;
            if (!NavMesh.SamplePosition(desiredPosition, out NavMeshHit escapeHit, _navMeshSampleDistance * 2f, NavMesh.AllAreas))
            {
                return false;
            }

            if (NavMesh.SamplePosition(transform.position, out NavMeshHit startHit, _navMeshSampleDistance, NavMesh.AllAreas)
                && NavMesh.Raycast(startHit.position, escapeHit.position, out _, NavMesh.AllAreas))
            {
                return false;
            }

            escapePosition = escapeHit.position;
            return true;
        }

        private bool TryBuildLineOfFireRepositionDirection(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 targetDirection,
            Vector3 navigationDirection,
            bool hasNavigationDirection,
            out Vector3 repositionDirection)
        {
            repositionDirection = Vector3.zero;
            targetDirection = FlattenAndNormalize(targetDirection, Vector3.forward);
            Vector3 leftStrafe = Vector3.Cross(Vector3.up, targetDirection).normalized;
            Vector3 rightStrafe = -leftStrafe;
            Vector3 awayDirection = -targetDirection;

            Vector3[] candidateDirections =
            {
                hasNavigationDirection ? navigationDirection : targetDirection,
                leftStrafe,
                rightStrafe,
                (leftStrafe + targetDirection * 0.35f).normalized,
                (rightStrafe + targetDirection * 0.35f).normalized,
                (leftStrafe + awayDirection * 0.35f).normalized,
                (rightStrafe + awayDirection * 0.35f).normalized,
                targetDirection
            };

            return TrySelectNavMeshCandidateDirection(
                candidateDirections,
                hasNavigationDirection ? navigationDirection : targetDirection,
                LINE_OF_FIRE_REPOSITION_PROBE_DISTANCE,
                LINE_OF_FIRE_REPOSITION_SAMPLE_DISTANCE,
                weaponData,
                visibleTarget,
                out repositionDirection);
        }

        private bool TryBuildVisibleTargetBlockedMoveRecoveryDirection(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 blockedMoveDirection,
            out Vector3 recoveryDirection)
        {
            recoveryDirection = Vector3.zero;
            if (visibleTarget == null)
            {
                return false;
            }

            Vector3 targetDirection = GetDirectionToTarget(visibleTarget);
            targetDirection = FlattenAndNormalize(targetDirection, blockedMoveDirection);
            blockedMoveDirection = FlattenAndNormalize(blockedMoveDirection, targetDirection);
            if (targetDirection.sqrMagnitude <= 0.0001f || blockedMoveDirection.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            bool movingTowardTarget = Vector3.Dot(blockedMoveDirection, targetDirection) > 0.2f;
            bool hasNavigationDirection = TryGetNavMeshDirection(visibleTarget, out Vector3 navigationDirection, out _);
            Vector3 preferredDirection = hasNavigationDirection ? navigationDirection : blockedMoveDirection;
            if (hasNavigationDirection || movingTowardTarget)
            {
                return TryBuildVisibleTargetAdvanceDetourDirection(
                    visibleTarget,
                    weaponData,
                    targetDirection,
                    preferredDirection,
                    out recoveryDirection);
            }

            return TryBuildNavMeshEscapeDirection(blockedMoveDirection, out recoveryDirection);
        }

        private bool TryBuildVisibleTargetAdvanceDetourDirection(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 targetDirection,
            Vector3 preferredDirection,
            out Vector3 detourDirection)
        {
            detourDirection = Vector3.zero;
            targetDirection = FlattenAndNormalize(targetDirection, Vector3.forward);
            preferredDirection = FlattenAndNormalize(preferredDirection, targetDirection);
            Vector3 leftStrafe = Vector3.Cross(Vector3.up, targetDirection);
            if (leftStrafe.sqrMagnitude <= 0.0001f)
            {
                leftStrafe = Vector3.Cross(Vector3.up, preferredDirection);
            }

            leftStrafe = FlattenAndNormalize(leftStrafe, Vector3.left);
            Vector3 rightStrafe = -leftStrafe;
            Vector3[] candidateDirections =
            {
                preferredDirection,
                targetDirection,
                (targetDirection + leftStrafe * 0.45f).normalized,
                (targetDirection + rightStrafe * 0.45f).normalized,
                (targetDirection + leftStrafe * 0.9f).normalized,
                (targetDirection + rightStrafe * 0.9f).normalized,
                leftStrafe,
                rightStrafe
            };

            float[] probeDistances =
            {
                MAP_LIMIT_SHORT_ESCAPE_PROBE_DISTANCE,
                NAVMESH_ESCAPE_PROBE_DISTANCE * 0.55f,
                NAVMESH_ESCAPE_PROBE_DISTANCE
            };

            for (int i = 0; i < probeDistances.Length; i++)
            {
                float probeDistance = Mathf.Max(probeDistances[i], 0.5f);
                float sampleDistance = i == 0
                    ? Mathf.Max(MAP_LIMIT_SHORT_ESCAPE_SAMPLE_DISTANCE, 0.5f)
                    : NAVMESH_ESCAPE_SAMPLE_DISTANCE;
                if (TrySelectNavMeshCandidateDirection(
                        candidateDirections,
                        preferredDirection,
                        probeDistance,
                        sampleDistance,
                        weaponData,
                        visibleTarget,
                        out detourDirection))
                {
                    return true;
                }
            }

            // Stage13 맵 제약 전투처럼 NavMesh상으로는 접근 가능한데 짧은 맵 제한 probe가 문턱/낮은 오브젝트를
            // 막힘으로 판정하는 경우에만 마지막 선호 방향 fallback을 허용합니다. 일반 Stage07/풀맵 루팅에서는
            // 이 fallback이 벽 밀기 지표를 크게 늘릴 수 있으므로 기존 안전 억제를 유지합니다.
            if (_rewardMapConstraintCombatMovement
                && _episodeMapLimitFinalBlockedMoveCount < MAP_LIMIT_LOGIC_MAP_CONSTRAINT_RAW_FALLBACK_BUDGET_PER_EPISODE
                && _episodeMapLimitLogicDetourCount < MAP_LIMIT_AGGRESSIVE_RECOVERY_BUDGET_PER_EPISODE
                && preferredDirection.sqrMagnitude > 0.0001f)
            {
                detourDirection = preferredDirection;
                return true;
            }

            return false;
        }


        private bool TrySelectNavMeshCandidateDirection(
            IReadOnlyList<Vector3> candidateDirections,
            Vector3 preferredDirection,
            float probeDistance,
            float sampleDistance,
            WeaponData weaponData,
            PlayerCombat lineOfFireTarget,
            out Vector3 selectedDirection)
        {
            selectedDirection = Vector3.zero;
            NavMeshHit startHit = default;
            if (!_useNavMeshSteering
                || candidateDirections == null
                || candidateDirections.Count == 0
                || !NavMesh.SamplePosition(transform.position, out startHit, _navMeshSampleDistance, NavMesh.AllAreas))
            {
                return false;
            }

            preferredDirection = FlattenAndNormalize(preferredDirection, Vector3.forward);
            float bestScore = float.NegativeInfinity;
            Vector3 bestDirection = Vector3.zero;

            for (int i = 0; i < candidateDirections.Count; i++)
            {
                Vector3 candidateDirection = FlattenAndNormalize(candidateDirections[i], Vector3.zero);
                if (candidateDirection.sqrMagnitude <= 0.0001f)
                {
                    continue;
                }

                Vector3 probeTarget = startHit.position + candidateDirection * Mathf.Max(probeDistance, 0.5f);
                if (!NavMesh.SamplePosition(probeTarget, out NavMeshHit candidateHit, Mathf.Max(sampleDistance, 0.5f), NavMesh.AllAreas))
                {
                    continue;
                }

                if (NavMesh.Raycast(startHit.position, candidateHit.position, out _, NavMesh.AllAreas))
                {
                    continue;
                }

                Vector3 navDirection = candidateHit.position - transform.position;
                navDirection.y = 0f;
                if (navDirection.sqrMagnitude <= 0.0001f)
                {
                    continue;
                }

                navDirection.Normalize();
                float score = Vector3.Dot(navDirection, preferredDirection);
                score += Vector3.Distance(startHit.position, candidateHit.position) * 0.04f;
                if (ProbeMapLimitDirection(navDirection, out float candidateClearance01, out bool candidateBlocked)
                    && candidateBlocked)
                {
                    if (candidateClearance01 <= MAP_LIMIT_UNSAFE_MOVE_CLEARANCE_THRESHOLD)
                    {
                        continue;
                    }

                    score -= Mathf.Lerp(0.15f, 0.65f, 1f - candidateClearance01);
                }

                if (lineOfFireTarget != null && HasProjectileLineOfFireFromPosition(weaponData, lineOfFireTarget, candidateHit.position))
                {
                    score += 1.5f;
                }

                if (score <= bestScore)
                {
                    continue;
                }

                bestScore = score;
                bestDirection = navDirection;
            }

            if (bestDirection.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            selectedDirection = bestDirection;
            return true;
        }

        private bool ShouldPressHeuristicDash(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 moveDirection,
            Vector3 movementTargetDirection,
            float movementTargetDistance)
        {
            if (!CanSelectDashAction())
            {
                return false;
            }

            Vector3 rawDashDirection = moveDirection;
            rawDashDirection.y = 0f;
            if (rawDashDirection.magnitude < _dashMinMoveMagnitude || rawDashDirection.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            Vector3 dashDirection = rawDashDirection.normalized;
            return visibleTarget != null
                ? IsUsefulCombatDash(visibleTarget, weaponData, dashDirection)
                : IsUsefulWorldObjectiveDash(dashDirection, movementTargetDirection, movementTargetDistance);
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
                float meleeDesiredDistance = GetMeleeDesiredCombatDistance(weaponData);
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

        private bool ShouldFireAtVisibleTarget(PlayerCombat visibleTarget, WeaponData weaponData)
        {
            if (visibleTarget == null || weaponData == null)
            {
                return false;
            }

            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            float fireRange = Mathf.Max(GetFireRange(weaponData), 0.1f);
            float rangePadding = weaponData is MeleeWeaponData ? 0.5f : 0.25f;
            return surfaceDistance <= fireRange + rangePadding;
        }


        private bool CanSelectFireAction(WeaponData weaponData, PlayerCombat visibleTarget)
        {
            return _enableLegacyPolicyInputSafetyGates
                ? CanSelectLegacyFireAction(weaponData, visibleTarget)
                : CanAttemptPolicyFire(weaponData);
        }

        private bool CanAttemptPolicyFire(WeaponData weaponData)
        {
            return _weapon != null && weaponData != null;
        }

        private bool CanSelectLegacyFireAction(WeaponData weaponData, PlayerCombat visibleTarget)
        {
            if (!CanAttemptPolicyFire(weaponData) || visibleTarget == null)
            {
                return false;
            }

            if (_weapon.IsReloading.Value)
            {
                return false;
            }

            if (weaponData is GunData && !_weapon.IsInfiniteAmmoEnabled && _weapon.CurrentAmmo.Value <= 0)
            {
                return false;
            }

            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, visibleTarget.transform.position);
            }

            float rangePadding = weaponData is MeleeWeaponData ? 0.5f : 0.25f;
            float allowedRange = GetFireRange(weaponData) + rangePadding;
            return surfaceDistance <= allowedRange;
        }

        private bool CanSelectReloadAction(GunData gunData, PlayerCombat visibleTarget)
        {
            return _allowReloadAction
                   && (_enableLegacyPolicyInputSafetyGates
                       ? ShouldRequestReload(gunData, visibleTarget)
                       : CanAttemptPolicyReload(gunData));
        }

        private bool CanSelectDepletedWeaponDropAction(GunData gunData, PlayerCombat visibleTarget)
        {
            if (!CanAttemptPolicyDepletedWeaponDrop(gunData))
            {
                return false;
            }

            if (!_enableLegacyPolicyInputSafetyGates && !_enableLegacyPolicyWorldObjectiveAssists)
            {
                return true;
            }

            return ShouldSelectLegacyDepletedWeaponDropAction(gunData, visibleTarget);
        }

        private bool CanAttemptPolicyDepletedWeaponDrop(GunData gunData)
        {
            return IsAmmoDepletedRangedWeapon(gunData)
                   && _inventory != null
                   && _inventory.HasWeaponEquipped();
        }

        private bool ShouldSelectLegacyDepletedWeaponDropAction(GunData gunData, PlayerCombat visibleTarget)
        {
            if (!CanAttemptPolicyDepletedWeaponDrop(gunData))
            {
                return false;
            }

            if (_prioritizeLootBoxRecoveryOverVisibleTarget)
            {
                // 탄약이 완전히 고갈된 총은 LootBox를 열 수 없으므로, Stage02F에서는 1회 드랍 후 기본 Hand로
                // LootBox를 여는 경로를 허용합니다. Hand 상태에서는 HasWeaponEquipped가 false가 되어 루프가 끊깁니다.
                return ShouldPrioritizeSupplyNavigation(gunData)
                       || (_hasWorldObjective && IsSupplyObjective(_worldObjectiveKind));
            }

            bool hasSupplyObjective = _hasWorldObjective && IsSupplyObjective(_worldObjectiveKind);
            bool hasVisibleTargetPressure = visibleTarget != null;
            return hasVisibleTargetPressure || !hasSupplyObjective;
        }

        private bool ShouldForceDropDepletedWeaponForRecovery(GunData gunData, PlayerCombat visibleTarget)
        {
            if (!_prioritizeLootBoxRecoveryOverVisibleTarget)
            {
                return false;
            }

            if (!CanSelectDepletedWeaponDropAction(gunData, visibleTarget))
            {
                return false;
            }

            return _needsReplacementWeaponAfterAmmoDepletion
                   || ShouldPrioritizeSupplyNavigation(gunData)
                   || visibleTarget != null;
        }

        private bool CanSelectDashAction()
        {
            return _allowDashAction && _playerController != null && _playerController.IsDashReady;
        }

        private bool CanSelectSkillAction(WeaponData weaponData)
        {
            return _allowSkillAction
                   && weaponData is MeleeWeaponData meleeData
                   && meleeData.HasSkill
                   && _weapon != null
                   && _weapon.CanUseSkill();
        }

        private bool EvaluateDepletedWeaponDropRequest(GunData gunData, PlayerCombat visibleTarget, bool dropInput)
        {
            if (!dropInput || !CanSelectDepletedWeaponDropAction(gunData, visibleTarget))
            {
                return false;
            }

            if (!Mathf.Approximately(_depletedWeaponDropReward, 0f))
            {
                if (TryClampPositiveEpisodeReward(
                        _depletedWeaponDropReward,
                        _episodeDepletedWeaponDropRewardTotal,
                        _depletedWeaponDropRewardEpisodeCap,
                        out float appliedReward))
                {
                    AddReward(appliedReward);
                    _episodeDepletedWeaponDropRewardTotal += appliedReward;
                }

                _episodeDepletedWeaponDropCount++;
            }

            NetworkedItem equippedWeaponItem = _inventory.GetEquippedItem(ItemType.Weapon);
            _ignoredDepletedWeaponItemObjectId = equippedWeaponItem != null && equippedWeaponItem.NetworkObject != null
                ? equippedWeaponItem.NetworkObject.ObjectId
                : 0;
            _needsReplacementWeaponAfterAmmoDepletion = true;
            return true;
        }

        private bool ShouldRequestReload(GunData gunData, PlayerCombat visibleTarget)
        {
            if (!CanAttemptPolicyReload(gunData))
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

        private bool CanAttemptPolicyReload(GunData gunData)
        {
            if (gunData == null || _weapon == null || !_weapon.CanReload())
            {
                return false;
            }

            int magazineSize = Mathf.Max(gunData.MagazineSize, 1);
            int currentAmmo = Mathf.Clamp(_weapon.CurrentAmmo.Value, 0, magazineSize);
            return currentAmmo < magazineSize && _weapon.TotalAmmo.Value > 0;
        }

        private bool EvaluateReloadRequestForDiagnostics(GunData gunData, PlayerCombat visibleTarget, bool reloadInput)
        {
            if (!reloadInput)
            {
                return false;
            }

            if (!_collectLearningDiagnostics)
            {
                return _enableLegacyPolicyInputSafetyGates
                    ? ShouldRequestReload(gunData, visibleTarget)
                    : CanAttemptPolicyReload(gunData);
            }

            _episodeReloadRequestCount++;

            if (gunData == null)
            {
                _episodeReloadBlockedNonGunCount++;
                return false;
            }

            if (_weapon == null)
            {
                _episodeReloadBlockedNoWeaponCount++;
                return false;
            }

            if (_weapon.IsReloading.Value)
            {
                _episodeReloadBlockedAlreadyReloadingCount++;
                AddTrackedInvalidReloadPenalty(_invalidReloadRequestPenalty);
                return false;
            }

            int magazineSize = Mathf.Max(gunData.MagazineSize, 1);
            int currentAmmo = Mathf.Clamp(_weapon.CurrentAmmo.Value, 0, magazineSize);
            if (currentAmmo >= magazineSize)
            {
                _episodeReloadBlockedFullMagazineCount++;
                AddTrackedInvalidReloadPenalty(_invalidReloadRequestPenalty);
                return false;
            }

            if (_weapon.TotalAmmo.Value <= 0)
            {
                _episodeReloadBlockedNoReserveCount++;
                return false;
            }

            if (!_weapon.CanReload())
            {
                _episodeReloadBlockedActionStateCount++;
                return false;
            }

            if (currentAmmo <= 0)
            {
                _episodeReloadAcceptedCount++;
                return true;
            }

            int missingAmmo = magazineSize - currentAmmo;
            if (_enableLegacyPolicyInputSafetyGates
                && missingAmmo < ResolveMinimumMissingAmmoForReload(magazineSize))
            {
                _episodeReloadBlockedMissingAmmoThresholdCount++;
                AddTrackedInvalidReloadPenalty(_invalidReloadRequestPenalty);
                return false;
            }

            float magazine01 = (float)currentAmmo / magazineSize;
            float reloadThreshold = visibleTarget != null
                ? _combatReloadMagazineThreshold01
                : _safeReloadMagazineThreshold01;
            if (_enableLegacyPolicyInputSafetyGates
                && magazine01 > Mathf.Clamp01(reloadThreshold))
            {
                _episodeReloadBlockedMagazineThresholdCount++;
                AddTrackedInvalidReloadPenalty(_invalidReloadRequestPenalty);
                return false;
            }

            _episodeReloadAcceptedCount++;
            return true;
        }

        private int ResolveMinimumMissingAmmoForReload(int magazineSize)
        {
            int safeMagazineSize = Mathf.Max(magazineSize, 1);
            int ratioMissingAmmo = Mathf.CeilToInt(safeMagazineSize * Mathf.Clamp01(_reloadMinMissingAmmoRatio));
            int requestedMissingAmmo = Mathf.Max(_reloadMinMissingAmmo, Mathf.Max(ratioMissingAmmo, 1));
            return Mathf.Min(requestedMissingAmmo, Mathf.Max(safeMagazineSize - 1, 1));
        }

        private static bool ShouldHoldFireInput(WeaponData weaponData, bool wantsFire)
        {
            return wantsFire
                   && weaponData != null
                   && weaponData is not MeleeWeaponData
                   && weaponData.FireMode == FireMode.FullAuto;
        }

        private static bool ShouldPressFireInput(WeaponData weaponData, bool wantsFire, bool wasFireHeldLastDecision = false)
        {
            return wantsFire
                   && !wasFireHeldLastDecision
                   && (weaponData == null || weaponData.FireMode != FireMode.FullAuto);
        }

        private bool ShouldPulseSemiAutoFireInput(WeaponData weaponData, PlayerCombat visibleTarget, bool wantsFire)
        {
            return _enableLegacyFireInputAdapters
                   && wantsFire
                   && visibleTarget != null
                   && weaponData != null
                   && weaponData.FireMode != FireMode.FullAuto
                   && IsWeaponReadyForTargetFire(weaponData, visibleTarget);
        }

        private void UpdateSemiAutoFireIntentBuffer(WeaponData weaponData, PlayerCombat visibleTarget, bool wantsFire)
        {
            if (!CanBufferSemiAutoFireIntent(weaponData, visibleTarget))
            {
                ConsumeSemiAutoFireIntentBuffer();
                return;
            }

            if (!wantsFire)
            {
                return;
            }

            _semiAutoFireIntentExpireTime = Time.time + Mathf.Max(_semiAutoFireIntentBufferSeconds, 0f);
        }

        private bool HasBufferedSemiAutoFireIntent(WeaponData weaponData, PlayerCombat visibleTarget)
        {
            return CanBufferSemiAutoFireIntent(weaponData, visibleTarget)
                   && Time.time <= _semiAutoFireIntentExpireTime;
        }

        private bool CanBufferSemiAutoFireIntent(WeaponData weaponData, PlayerCombat visibleTarget)
        {
            return _enableLegacyFireIntentBuffers
                   && _semiAutoFireIntentBufferSeconds > 0f
                   && visibleTarget != null
                   && weaponData != null
                   && weaponData.FireMode != FireMode.FullAuto;
        }

        private void ConsumeSemiAutoFireIntentBuffer()
        {
            _semiAutoFireIntentExpireTime = 0f;
        }

        private void UpdateFullAutoFireIntentBuffer(WeaponData weaponData, PlayerCombat visibleTarget, bool wantsFire)
        {
            if (!CanBufferFullAutoFireIntent(weaponData, visibleTarget))
            {
                ConsumeFullAutoFireIntentBuffer();
                return;
            }

            if (!wantsFire)
            {
                return;
            }

            _fullAutoFireIntentExpireTime = Time.time + Mathf.Max(_fullAutoFireIntentBufferSeconds, 0f);
        }

        private bool HasBufferedFullAutoFireIntent(WeaponData weaponData, PlayerCombat visibleTarget)
        {
            return CanBufferFullAutoFireIntent(weaponData, visibleTarget)
                   && Time.time <= _fullAutoFireIntentExpireTime;
        }

        private bool CanBufferFullAutoFireIntent(WeaponData weaponData, PlayerCombat visibleTarget)
        {
            return _enableLegacyFireIntentBuffers
                   && _fullAutoFireIntentBufferSeconds > 0f
                   && visibleTarget != null
                   && weaponData != null
                   && weaponData.FireMode == FireMode.FullAuto;
        }

        private void ConsumeFullAutoFireIntentBuffer()
        {
            _fullAutoFireIntentExpireTime = 0f;
        }

        private BotCommandFrame BuildHeuristicCommand(PlayerCombat visibleTarget, WeaponData weaponData)
        {
            GunData gunData = weaponData as GunData;
            BotPolicyObjectiveIntent heuristicObjectiveIntent = ResolveHeuristicNavigationObjectiveIntent(weaponData);
            bool hasNavigationTarget = TryResolveNavigationTargetPosition(
                visibleTarget,
                weaponData,
                heuristicObjectiveIntent,
                out Vector3 navigationTargetPosition,
                out BotWorldObjectiveKind objectiveKind,
                out Component objectiveTarget);
            if (!hasNavigationTarget && heuristicObjectiveIntent != BotPolicyObjectiveIntent.Auto)
            {
                hasNavigationTarget = TryResolveNavigationTargetPosition(
                    visibleTarget,
                    weaponData,
                    BotPolicyObjectiveIntent.Auto,
                    out navigationTargetPosition,
                    out objectiveKind,
                    out objectiveTarget);
            }

            if (!hasNavigationTarget)
            {
                return new BotCommandFrame(Vector3.zero, transform.forward, aimHeld: false);
            }

            Vector3 toTarget = navigationTargetPosition - transform.position;
            toTarget.y = 0f;
            float distance = toTarget.magnitude;
            Vector3 directTargetDirection = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : transform.forward;
            bool hasNavMeshDirection = TryGetNavMeshDirection(navigationTargetPosition, out Vector3 navigationDirection, out _);
            Vector3 targetDirection = hasNavMeshDirection
                ? navigationDirection
                : visibleTarget != null
                    ? directTargetDirection
                    : Vector3.zero;
            float preferredDistance = GetPreferredCombatDistance(weaponData);
            bool prioritizeSupplyObjective = ShouldTreatNavigationAsSupplyObjective(weaponData, objectiveKind);
            bool prioritizeMobThreatObjective = ShouldPrioritizeMobThreatObjective(objectiveKind, objectiveTarget);
            Vector3 moveDirection = prioritizeSupplyObjective
                ? targetDirection
                : prioritizeMobThreatObjective
                ? targetDirection
                : visibleTarget != null
                ? BuildVisibleTargetMoveDirection(visibleTarget, weaponData, targetDirection)
                : targetDirection;
            bool useExplorationAim = ShouldUseExplorationAimAssist(visibleTarget, hasNavigationTarget, weaponData);
            bool dropWeaponForSupplyRecovery = ShouldDropDepletedWeaponForSupplyRecovery(gunData, visibleTarget);

            if (!prioritizeSupplyObjective && !prioritizeMobThreatObjective && distance > preferredDistance + 1.5f)
            {
                moveDirection += targetDirection;
            }
            else if (!prioritizeSupplyObjective && !prioritizeMobThreatObjective && distance < preferredDistance - 1.5f)
            {
                moveDirection -= targetDirection;
            }

            if (moveDirection.sqrMagnitude > 1f)
            {
                moveDirection.Normalize();
            }

            bool fire = visibleTarget != null
                        && !prioritizeSupplyObjective
                        && !prioritizeMobThreatObjective
                        && distance <= GetFireRange(weaponData)
                        && ShouldRequestHeuristicCombatFireIntent(weaponData, visibleTarget);
            Vector3 aimWorldPoint = Vector3.zero;
            bool hasAimWorldPoint = false;
            float ballisticCharge = 1f;
            bool forceAimHeld = false;
            if (dropWeaponForSupplyRecovery)
            {
                // 같은 프레임에 빈 총 발사를 함께 보내면 FireBlockNoAmmo만 누적됩니다.
                // 먼저 Hand로 전환한 뒤 다음 Decision에서 LootBox를 근접 공격하게 합니다.
                fire = false;
                forceAimHeld = false;
            }
            else if (visibleTarget != null && !prioritizeSupplyObjective && gunData != null && gunData.UseBallisticTrajectory)
            {
                aimWorldPoint = GetBallisticTargetPoint(visibleTarget);
                hasAimWorldPoint = true;
                targetDirection = GetDirectionToWorldPoint(aimWorldPoint, targetDirection);
            }
            else if (prioritizeSupplyObjective
                     && objectiveKind == BotWorldObjectiveKind.LootBox
                     && objectiveTarget is LootBox supplyLootBox
                     && supplyLootBox.IsAlive
                     && weaponData != null)
            {
                Vector3 objectiveAimPoint = BotWorldObjectiveUtility.GetAimPoint(objectiveTarget);
                aimWorldPoint = objectiveAimPoint;
                hasAimWorldPoint = true;
                targetDirection = GetDirectionToWorldPoint(objectiveAimPoint, targetDirection);
                forceAimHeld = true;

                float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, objectiveTarget);
                float attackReach = GetWorldObjectiveAttackStartDistance(objectiveKind, weaponData);
                float flatDistance = GetFlatDistanceToWorldPoint(objectiveAimPoint);
                bool isCloseEnoughToAttack = surfaceDistance <= attackReach && flatDistance <= attackReach;
                if (isCloseEnoughToAttack
                    && TryResolveWorldObjectiveFire(
                        objectiveKind,
                        objectiveTarget,
                        weaponData,
                        out objectiveAimPoint))
                {
                    aimWorldPoint = objectiveAimPoint;
                    targetDirection = GetDirectionToWorldPoint(objectiveAimPoint, targetDirection);
                    moveDirection = Vector3.zero;
                    fire = true;
                    LogLootBoxAttackDebug(
                        $"HeuristicAttackInput: Surface={surfaceDistance:F2}, Flat={flatDistance:F2}, Reach={attackReach:F2}",
                        objectiveTarget,
                        weaponData,
                        true,
                        moveDirection,
                        targetDirection,
                        objectiveAimPoint);
                }
                else
                {
                    // 근접 공격 판정권 밖에서는 조준만 유지하고 계속 접근합니다.
                    // 이전 로직은 CanMeleeWeaponReachTarget의 넓은 각도 보정 때문에 너무 먼 거리에서 멈춰 공격할 수 있었습니다.
                    fire = false;
                    if (moveDirection.sqrMagnitude <= 0.0001f)
                    {
                        moveDirection = targetDirection;
                    }

                    LogLootBoxAttackDebug(
                        $"HeuristicApproachInput: Surface={surfaceDistance:F2}, Flat={flatDistance:F2}, Reach={attackReach:F2}",
                        objectiveTarget,
                        weaponData,
                        false,
                        moveDirection,
                        targetDirection,
                        objectiveAimPoint);
                }
            }
            else if ((visibleTarget == null || prioritizeSupplyObjective || prioritizeMobThreatObjective)
                     && TryResolveWorldObjectiveFire(
                         objectiveKind,
                         objectiveTarget,
                         weaponData,
                         out Vector3 objectiveAimPoint))
            {
                aimWorldPoint = objectiveAimPoint;
                hasAimWorldPoint = true;
                targetDirection = GetDirectionToWorldPoint(objectiveAimPoint, targetDirection);
                moveDirection = BuildWorldObjectiveCombatMoveDirection(objectiveKind, objectiveTarget, weaponData, navigationTargetPosition, objectiveAimPoint);
                fire = true;
                forceAimHeld = true;
                LogLootBoxAttackDebug(
                    "HeuristicAttackInput",
                    objectiveTarget,
                    weaponData,
                    true,
                    moveDirection,
                    targetDirection,
                    objectiveAimPoint);
            }
            else if ((visibleTarget == null || prioritizeMobThreatObjective)
                     && objectiveKind == BotWorldObjectiveKind.Mob
                     && objectiveTarget is MobCombat mobObjective
                     && mobObjective.IsAlive)
            {
                Vector3 mobAimPoint = BotWorldObjectiveUtility.GetAimPoint(objectiveTarget);
                aimWorldPoint = mobAimPoint;
                hasAimWorldPoint = true;
                targetDirection = GetDirectionToWorldPoint(mobAimPoint, targetDirection);
                moveDirection = BuildWorldObjectiveApproachDirection(navigationTargetPosition, mobAimPoint, moveDirection);
                fire = false;
                forceAimHeld = true;
            }
            else if (useExplorationAim)
            {
                targetDirection = ResolveExplorationAimDirection(targetDirection, ShouldSweepExplorationAim(moveDirection));
            }

            if (visibleTarget != null && !prioritizeSupplyObjective && !prioritizeMobThreatObjective)
            {
                if (!hasAimWorldPoint)
                {
                    aimWorldPoint = GetTargetObservationPoint(visibleTarget);
                    hasAimWorldPoint = true;
                }

                Vector3 desiredCombatAimDirection = hasAimWorldPoint
                    ? targetDirection
                    : ResolveCombatAimDirection(visibleTarget, weaponData, targetDirection);
                desiredCombatAimDirection = GetDirectionToWorldPoint(aimWorldPoint, desiredCombatAimDirection);
                targetDirection = ResolveStableCombatAimDirection(visibleTarget, desiredCombatAimDirection);
                targetDirection = ResolveMeleeAimLock(visibleTarget, weaponData, targetDirection);
                moveDirection = BuildVisibleTargetMoveDirection(visibleTarget, weaponData, targetDirection);
            }

            bool dashPressed = ShouldPressHeuristicDash(
                visibleTarget,
                weaponData,
                moveDirection,
                targetDirection,
                distance);

            bool heuristicAimHeld = visibleTarget != null || useExplorationAim || forceAimHeld;
            bool heuristicAttackContext = fire || forceAimHeld;
            bool heuristicFireHeld = ShouldHoldFireInput(weaponData, fire);
            bool heuristicFirePressed = ShouldPressFireInput(weaponData, fire);
            bool heuristicSkillHeld = _policySkillHeld;
            bool heuristicSkillPressed = _policySkillPressed;
            bool heuristicSkillReleased = _policySkillReleased;
            ApplyMeleeSkillUseAssist(
                visibleTarget,
                weaponData,
                ref targetDirection,
                ref heuristicAimHeld,
                ref fire,
                ref heuristicFireHeld,
                ref heuristicFirePressed,
                ref heuristicSkillHeld,
                ref heuristicSkillPressed,
                ref heuristicSkillReleased);
            StabilizeMeleeCircularVisionMovement(
                weaponData,
                visibleTarget,
                hasAimWorldPoint,
                heuristicAttackContext || heuristicSkillHeld || heuristicSkillPressed || heuristicSkillReleased,
                moveDirection,
                ref targetDirection,
                ref heuristicAimHeld);
            StabilizeCriticalRetreatMovement(
                visibleTarget,
                weaponData,
                moveDirection,
                ref targetDirection,
                ref heuristicAimHeld,
                ref fire,
                ref heuristicFireHeld,
                ref heuristicFirePressed);

            return new BotCommandFrame(
                moveDirection,
                targetDirection,
                aimWorldPoint,
                hasAimWorldPoint,
                dashPressed,
                aimHeld: heuristicAimHeld,
                fireHeld: heuristicFireHeld,
                firePressed: heuristicFirePressed,
                reloadPressed: false,
                skillHeld: heuristicSkillHeld,
                skillPressed: heuristicSkillPressed,
                skillReleased: heuristicSkillReleased,
                ballisticChargeNormalized: ballisticCharge,
                dropWeaponPressed: dropWeaponForSupplyRecovery,
                objectiveIntentValue: ResolveCommandObjectiveIntentValue(visibleTarget, prioritizeSupplyObjective, objectiveKind, heuristicObjectiveIntent));
        }

        private BotPolicyObjectiveIntent ResolveHeuristicNavigationObjectiveIntent(WeaponData weaponData)
        {
            if (ShouldPrioritizeHeuristicPostLootWeaponPickup(weaponData))
            {
                return BotPolicyObjectiveIntent.WeaponItem;
            }

            if (ShouldPrioritizeHeuristicLootBoxRecovery(weaponData))
            {
                return BotPolicyObjectiveIntent.LootBox;
            }

            return BotPolicyObjectiveIntent.Auto;
        }

        private bool ShouldPrioritizeHeuristicLootBoxRecovery(WeaponData weaponData)
        {
            return _prioritizeLootBoxRecoveryOverVisibleTarget
                   && !HasRealWeaponEquipped()
                   && !HasOpenedLootBoxThisEpisode();
        }

        private bool ShouldPrioritizeHeuristicPostLootWeaponPickup(WeaponData weaponData)
        {
            if (!_prioritizeLootBoxRecoveryOverVisibleTarget
                || HasRealWeaponEquipped())
            {
                return false;
            }

            if (_stage07PostLootPickupFocus)
            {
                return true;
            }

            if (!HasOpenedLootBoxThisEpisode())
            {
                return false;
            }

            float searchRadius = Mathf.Max(_lootBoxSearchRadius, _explorationSearchRadius);
            return TryFindPostLootWeaponItem(searchRadius, out _, ResolveOxygenDepletionManager());
        }

        private static int ResolveCommandObjectiveIntentValue(
            PlayerCombat visibleTarget,
            bool prioritizeSupplyObjective,
            BotWorldObjectiveKind objectiveKind,
            BotPolicyObjectiveIntent forcedObjectiveIntent = BotPolicyObjectiveIntent.Auto)
        {
            if (forcedObjectiveIntent is BotPolicyObjectiveIntent.LootBox
                or BotPolicyObjectiveIntent.WeaponItem
                or BotPolicyObjectiveIntent.ArmorItem
                or BotPolicyObjectiveIntent.ConsumableItem)
            {
                return Mathf.Clamp((int)forcedObjectiveIntent, 0, BotCommandFrame.OBJECTIVE_INTENT_RESTRICTED_ZONE_ESCAPE);
            }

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

        private bool ShouldDropDepletedWeaponForSupplyRecovery(GunData gunData, PlayerCombat visibleTarget)
        {
            if (!_prioritizeLootBoxRecoveryOverVisibleTarget)
            {
                return false;
            }

            return CanSelectDepletedWeaponDropAction(gunData, visibleTarget);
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

            if (Vector3.Dot(_smoothedCombatAimDirection.normalized, directAimDirection) < 0.5f)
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

        private Vector3 ResolveMeleeAimLock(PlayerCombat visibleTarget, WeaponData weaponData, Vector3 fallbackDirection)
        {
            if (visibleTarget == null || weaponData is not MeleeWeaponData)
            {
                return fallbackDirection;
            }

            Vector3 lockedDirection = GetDirectionToTarget(visibleTarget);
            return lockedDirection.sqrMagnitude > 0.0001f
                ? lockedDirection
                : fallbackDirection;
        }

        private float GetStableCombatStrafeSign()
        {
            return Mathf.Repeat(_aimScanSeed, 2f) < 1f ? 1f : -1f;
        }

        private Vector3 StabilizeMoveDirection(Vector3 requestedMoveDirection)
        {
            requestedMoveDirection.y = 0f;
            if (requestedMoveDirection.magnitude < _moveInputDeadzone)
            {
                requestedMoveDirection = Vector3.zero;
            }
            else
            {
                requestedMoveDirection.Normalize();
            }

            if (_moveSmoothingSpeed <= 0f)
            {
                _smoothedMoveDirection = requestedMoveDirection;
                return _smoothedMoveDirection;
            }

            float blend = 1f - Mathf.Exp(-_moveSmoothingSpeed * Time.fixedDeltaTime);
            _smoothedMoveDirection = Vector3.Lerp(_smoothedMoveDirection, requestedMoveDirection, blend);
            if (_smoothedMoveDirection.magnitude < _moveInputDeadzone)
            {
                _smoothedMoveDirection = Vector3.zero;
                return Vector3.zero;
            }

            return _smoothedMoveDirection.normalized;
        }

        #endregion

        #region Observations / Targeting

        private PlayerCombat RefreshVisibleTarget(WeaponData weaponData)
        {
            if (Time.time < _nextTargetSearchTime && _visibleTargetCombat != null && IsValidVisibleTarget(_visibleTargetCombat))
            {
                UpdateTargetKinematics(_visibleTargetCombat);
                return _visibleTargetCombat;
            }

            _nextTargetSearchTime = Time.time + TARGET_SEARCH_INTERVAL;
            _visibleTargetCombat = ResolveVisibleTarget(weaponData);
            if (_visibleTargetCombat != null)
            {
                _visibleTargetLockUntilTime = Mathf.Max(
                    _visibleTargetLockUntilTime,
                    Time.time + _visibleTargetStickinessSeconds);
            }

            UpdateTargetKinematics(_visibleTargetCombat);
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

            if (ShouldKeepCurrentVisibleTarget(closestTarget, closestDistanceSqr))
            {
                return _visibleTargetCombat;
            }

            return closestTarget;
        }

        private bool ShouldKeepCurrentVisibleTarget(PlayerCombat closestTarget, float closestDistanceSqr)
        {
            if (!IsValidVisibleTarget(_visibleTargetCombat))
            {
                return false;
            }

            if (closestTarget == null || closestTarget == _visibleTargetCombat)
            {
                return true;
            }

            float currentDistance = Vector3.Distance(transform.position, _visibleTargetCombat.transform.position);
            float closestDistance = Mathf.Sqrt(Mathf.Max(closestDistanceSqr, 0f));
            float switchAdvantage = Mathf.Max(_visibleTargetSwitchDistanceAdvantage, 0f);
            if (Time.time < _visibleTargetLockUntilTime)
            {
                return currentDistance <= closestDistance + switchAdvantage;
            }

            // 락 시간이 끝난 직후에도 거의 같은 거리의 표적 사이를 매 검색 주기마다 오가면
            // 조준/이동 목표가 흔들린다. 짧은 히스테리시스를 둬 명확히 가까운 후보가 있을 때만 전환한다.
            return currentDistance <= closestDistance + Mathf.Min(switchAdvantage, 0.75f);
        }

        private bool IsValidVisibleTarget(PlayerCombat candidate)
        {
            if (candidate == null || candidate == _ownCombat || !candidate.IsAlive)
            {
                return false;
            }

            return IsTargetVisibleByActualVision(candidate);
        }

        private bool TryResolveNavigationTargetPosition(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            BotPolicyObjectiveIntent objectiveIntent,
            out Vector3 targetPosition,
            out BotWorldObjectiveKind objectiveKind,
            out Component objectiveTarget,
            bool commitPolicyObjective = false)
        {
            targetPosition = Vector3.zero;
            objectiveKind = BotWorldObjectiveKind.None;
            objectiveTarget = null;

            OxygenDepletionManager oxygenDepletionManager = ResolveOxygenDepletionManager();
            if (TryResolveRestrictedZoneEscapeTarget(
                    oxygenDepletionManager,
                    out Vector3 restrictedEscapePoint,
                    out _,
                    out _))
            {
                if (objectiveIntent is BotPolicyObjectiveIntent.Auto or BotPolicyObjectiveIntent.RestrictedZoneEscape)
                {
                    targetPosition = restrictedEscapePoint;
                    objectiveKind = BotWorldObjectiveKind.ExplorationPoint;
                    if (commitPolicyObjective)
                    {
                        SetWorldObjective(objectiveKind, null, targetPosition);
                    }

                    return true;
                }
            }

            if (!_enableLegacyPolicyWorldObjectiveAssists
                && _prioritizeMobWorldObjective
                && objectiveIntent is BotPolicyObjectiveIntent.Auto or BotPolicyObjectiveIntent.CombatTarget or BotPolicyObjectiveIntent.Mob
                && ShouldUseMobObjective(
                    visibleTarget,
                    BotWorldObjectiveUtility.NeedsWeapon(_inventory),
                    NeedsSuppliesObjective())
                && TryResolveMobObjectiveCandidate(
                    oxygenDepletionManager,
                    out targetPosition,
                    out objectiveKind,
                    out objectiveTarget))
            {
                if (commitPolicyObjective)
                {
                    SetWorldObjective(objectiveKind, objectiveTarget, targetPosition);
                }

                return true;
            }

            if (objectiveIntent != BotPolicyObjectiveIntent.Auto)
            {
                if (TryResolvePolicyObjectiveCandidate(
                        objectiveIntent,
                        visibleTarget,
                        weaponData,
                        oxygenDepletionManager,
                        out targetPosition,
                        out objectiveKind,
                        out objectiveTarget))
                {
                    if (commitPolicyObjective && objectiveKind != BotWorldObjectiveKind.None)
                    {
                        SetWorldObjective(objectiveKind, objectiveTarget, targetPosition);
                    }

                    return true;
                }

                return false;
            }

            if (!_enableLegacyPolicyWorldObjectiveAssists
                && _prioritizeMobWorldObjective
                && ShouldUseMobObjective(
                    visibleTarget,
                    BotWorldObjectiveUtility.NeedsWeapon(_inventory),
                    NeedsSuppliesObjective())
                && TryResolveMobObjectiveCandidate(
                    oxygenDepletionManager,
                    out targetPosition,
                    out objectiveKind,
                    out objectiveTarget))
            {
                if (commitPolicyObjective)
                {
                    SetWorldObjective(objectiveKind, objectiveTarget, targetPosition);
                }

                return true;
            }

            if (!_enableLegacyPolicyWorldObjectiveAssists)
            {
                if (_prioritizeLootBoxRecoveryOverVisibleTarget && !HasRealWeaponEquipped())
                {
                    bool needsSupplyObjectiveRefresh = !_hasWorldObjective
                                                       || !IsSupplyObjective(_worldObjectiveKind)
                                                       || !IsCurrentWorldObjectiveValid();
                    RefreshWorldObjectiveIfNeeded(weaponData, visibleTarget, forceRefresh: needsSupplyObjectiveRefresh);
                    if (_hasWorldObjective
                        && IsSupplyObjective(_worldObjectiveKind)
                        && DoesWorldObjectiveMatchPolicyIntent(_worldObjectiveKind, objectiveIntent))
                    {
                        targetPosition = _worldObjectivePosition;
                        objectiveKind = _worldObjectiveKind;
                        objectiveTarget = _worldObjectiveTarget;
                        return true;
                    }
                }

                if (IsMobDamageRetaliationActive()
                    && objectiveIntent is BotPolicyObjectiveIntent.Auto or BotPolicyObjectiveIntent.Mob)
                {
                    targetPosition = _worldObjectivePosition;
                    objectiveKind = _worldObjectiveKind;
                    objectiveTarget = _worldObjectiveTarget;
                    return true;
                }

                if (ShouldPrioritizeSupplyNavigation(weaponData)
                    && objectiveIntent is (BotPolicyObjectiveIntent.Auto
                        or BotPolicyObjectiveIntent.CombatTarget
                        or BotPolicyObjectiveIntent.LootBox
                        or BotPolicyObjectiveIntent.ConsumableItem))
                {
                    bool needsSupplyObjectiveRefresh = !_hasWorldObjective
                                                       || !IsSupplyObjective(_worldObjectiveKind)
                                                       || !IsCurrentWorldObjectiveValid();
                    RefreshWorldObjectiveIfNeeded(weaponData, visibleTarget, forceRefresh: needsSupplyObjectiveRefresh);
                    if (_hasWorldObjective
                        && (IsSupplyObjective(_worldObjectiveKind)
                            || _worldObjectiveKind == BotWorldObjectiveKind.ExplorationPoint))
                    {
                        targetPosition = _worldObjectivePosition;
                        objectiveKind = _worldObjectiveKind;
                        objectiveTarget = _worldObjectiveTarget;
                        return true;
                    }
                }

                if (visibleTarget != null && TryResolveUnarmedThreatEscapeTarget(visibleTarget, out targetPosition))
                {
                    objectiveKind = BotWorldObjectiveKind.ExplorationPoint;
                    objectiveTarget = null;
                    if (commitPolicyObjective)
                    {
                        SetWorldObjective(objectiveKind, null, targetPosition);
                    }

                    return true;
                }

                if (visibleTarget != null)
                {
                    targetPosition = visibleTarget.transform.position;
                    objectiveKind = BotWorldObjectiveKind.None;
                    objectiveTarget = visibleTarget;
                    return true;
                }

                if (TryGetRecentLastKnownTargetPosition(out targetPosition))
                {
                    objectiveKind = BotWorldObjectiveKind.ExplorationPoint;
                    return true;
                }

                if (_usePreferredTargetNavigationHint && _preferredTargetCombat != null && _preferredTargetCombat.IsAlive)
                {
                    targetPosition = _preferredTargetCombat.transform.position;
                    objectiveKind = BotWorldObjectiveKind.None;
                    objectiveTarget = _preferredTargetCombat;
                    return true;
                }

                return false;
            }

            bool forceAmmoRecoverySupplyChain = ShouldForceAmmoRecoverySupplyChain();
            if (ShouldPrioritizeSupplyNavigation(weaponData))
            {
                bool needsSupplyObjectiveRefresh = !_hasWorldObjective
                                                   || !IsSupplyObjective(_worldObjectiveKind)
                                                   || !IsCurrentWorldObjectiveValid();
                RefreshWorldObjectiveIfNeeded(weaponData, visibleTarget, forceRefresh: needsSupplyObjectiveRefresh);
                if (_hasWorldObjective
                    && (IsSupplyObjective(_worldObjectiveKind) || forceAmmoRecoverySupplyChain)
                    && DoesWorldObjectiveMatchPolicyIntent(_worldObjectiveKind, objectiveIntent))
                {
                    targetPosition = _worldObjectivePosition;
                    objectiveKind = _worldObjectiveKind;
                    objectiveTarget = _worldObjectiveTarget;
                    return true;
                }

                if (forceAmmoRecoverySupplyChain)
                {
                    return false;
                }
            }

            if (IsMobDamageRetaliationActive())
            {
                if (objectiveIntent is BotPolicyObjectiveIntent.Auto or BotPolicyObjectiveIntent.Mob)
                {
                    targetPosition = _worldObjectivePosition;
                    objectiveKind = _worldObjectiveKind;
                    objectiveTarget = _worldObjectiveTarget;
                    return true;
                }
            }

            if (visibleTarget != null)
            {
                if (objectiveIntent is BotPolicyObjectiveIntent.Auto or BotPolicyObjectiveIntent.CombatTarget)
                {
                    targetPosition = visibleTarget.transform.position;
                    return true;
                }

                return false;
            }

            RefreshWorldObjectiveIfNeeded(weaponData, visibleTarget);
            if (BotWorldObjectiveUtility.NeedsWeapon(_inventory))
            {
                if (_hasWorldObjective && DoesWorldObjectiveMatchPolicyIntent(_worldObjectiveKind, objectiveIntent))
                {
                    targetPosition = _worldObjectivePosition;
                    objectiveKind = _worldObjectiveKind;
                    objectiveTarget = _worldObjectiveTarget;
                    return true;
                }

                return false;
            }

            if (TryGetRecentLastKnownTargetPosition(out targetPosition))
            {
                if (objectiveIntent is BotPolicyObjectiveIntent.Auto or BotPolicyObjectiveIntent.Exploration)
                {
                    objectiveKind = BotWorldObjectiveKind.ExplorationPoint;
                    return true;
                }
            }

            if (_hasWorldObjective && DoesWorldObjectiveMatchPolicyIntent(_worldObjectiveKind, objectiveIntent))
            {
                targetPosition = _worldObjectivePosition;
                objectiveKind = _worldObjectiveKind;
                objectiveTarget = _worldObjectiveTarget;
                return true;
            }

            if (_usePreferredTargetNavigationHint && _preferredTargetCombat != null && _preferredTargetCombat.IsAlive)
            {
                if (objectiveIntent is BotPolicyObjectiveIntent.Auto or BotPolicyObjectiveIntent.CombatTarget)
                {
                    targetPosition = _preferredTargetCombat.transform.position;
                    return true;
                }
            }

            return false;
        }

        private bool TryResolvePolicyObjectiveCandidate(
            BotPolicyObjectiveIntent objectiveIntent,
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            OxygenDepletionManager oxygenDepletionManager,
            out Vector3 targetPosition,
            out BotWorldObjectiveKind objectiveKind,
            out Component objectiveTarget)
        {
            targetPosition = Vector3.zero;
            objectiveKind = BotWorldObjectiveKind.None;
            objectiveTarget = null;

            return objectiveIntent switch
            {
                BotPolicyObjectiveIntent.CombatTarget => TryResolveCombatTargetObjective(visibleTarget, out targetPosition),
                BotPolicyObjectiveIntent.Exploration => TryResolveExplorationObjective(oxygenDepletionManager, out targetPosition, out objectiveKind),
                BotPolicyObjectiveIntent.LootBox => TryResolveLootBoxObjectiveCandidate(oxygenDepletionManager, out targetPosition, out objectiveKind, out objectiveTarget),
                BotPolicyObjectiveIntent.WeaponItem => TryResolveWeaponItemObjectiveCandidate(oxygenDepletionManager, out targetPosition, out objectiveKind, out objectiveTarget),
                BotPolicyObjectiveIntent.ArmorItem => TryResolveArmorItemObjectiveCandidate(oxygenDepletionManager, out targetPosition, out objectiveKind, out objectiveTarget),
                BotPolicyObjectiveIntent.ConsumableItem => TryResolveConsumableItemObjectiveCandidate(oxygenDepletionManager, out targetPosition, out objectiveKind, out objectiveTarget),
                BotPolicyObjectiveIntent.Mob => TryResolveMobObjectiveCandidate(oxygenDepletionManager, out targetPosition, out objectiveKind, out objectiveTarget),
                BotPolicyObjectiveIntent.RoomTransition => TryResolveRoomTransitionObjectiveCandidate(oxygenDepletionManager, out targetPosition, out objectiveKind),
                _ => false
            };
        }

        private bool TryResolveCombatTargetObjective(PlayerCombat visibleTarget, out Vector3 targetPosition)
        {
            if (visibleTarget != null)
            {
                targetPosition = visibleTarget.transform.position;
                return true;
            }

            if (_enableLegacyPolicyWorldObjectiveAssists
                && _usePreferredTargetNavigationHint
                && _preferredTargetCombat != null
                && _preferredTargetCombat.IsAlive)
            {
                targetPosition = _preferredTargetCombat.transform.position;
                return true;
            }

            targetPosition = Vector3.zero;
            return false;
        }

        private bool TryResolveExplorationObjective(
            OxygenDepletionManager oxygenDepletionManager,
            out Vector3 targetPosition,
            out BotWorldObjectiveKind objectiveKind)
        {
            if (_enableLegacyPolicyWorldObjectiveAssists
                && TryGetRecentLastKnownTargetPosition(out targetPosition))
            {
                objectiveKind = BotWorldObjectiveKind.ExplorationPoint;
                return true;
            }

            if (BotWorldObjectiveUtility.TrySelectExplorationPoint(
                    transform,
                    _explorationMinDistance,
                    _explorationSearchRadius,
                    _previousExplorationDestination,
                    _hasPreviousExplorationDestination,
                    _previousExplorationAvoidRadius,
                    out targetPosition,
                    oxygenDepletionManager))
            {
                objectiveKind = BotWorldObjectiveKind.ExplorationPoint;
                return true;
            }

            objectiveKind = BotWorldObjectiveKind.None;
            return false;
        }

        private bool TryResolveLootBoxObjectiveCandidate(
            OxygenDepletionManager oxygenDepletionManager,
            out Vector3 targetPosition,
            out BotWorldObjectiveKind objectiveKind,
            out Component objectiveTarget)
        {
            targetPosition = Vector3.zero;
            objectiveKind = BotWorldObjectiveKind.None;
            objectiveTarget = null;

            bool needsWeapon = BotWorldObjectiveUtility.NeedsWeapon(_inventory);
            bool preferConsumableBox = !needsWeapon && NeedsSuppliesObjective();
            bool preferEquipmentBox = needsWeapon || !HasRealWeaponEquipped();
            float searchRadius = Mathf.Max(_lootBoxSearchRadius, _explorationSearchRadius);
            if (_enableLegacyPolicyWorldObjectiveAssists
                && _prioritizeLootBoxRecoveryOverVisibleTarget
                && preferEquipmentBox
                && TryFindStage02EquipmentLootBox(searchRadius, out LootBox stageEquipmentLootBox, oxygenDepletionManager))
            {
                targetPosition = stageEquipmentLootBox.transform.position;
                objectiveKind = BotWorldObjectiveKind.LootBox;
                objectiveTarget = stageEquipmentLootBox;
                return true;
            }

            bool found = BotWorldObjectiveUtility.TryFindLootBox(
                transform,
                preferConsumableBox,
                preferEquipmentBox,
                searchRadius,
                out LootBox lootBox,
                oxygenDepletionManager,
                excludeConsumableNamedBox: needsWeapon);
            if (!found)
            {
                found = BotWorldObjectiveUtility.TryFindAnyReachableLootBox(
                    transform,
                    preferConsumableBox,
                    preferEquipmentBox,
                    out lootBox,
                    oxygenDepletionManager,
                    excludeConsumableNamedBox: false);
            }

            if (!found)
            {
                return false;
            }

            targetPosition = lootBox.transform.position;
            objectiveKind = BotWorldObjectiveKind.LootBox;
            objectiveTarget = lootBox;
            return true;
        }

        private bool TryResolveWeaponItemObjectiveCandidate(
            OxygenDepletionManager oxygenDepletionManager,
            out Vector3 targetPosition,
            out BotWorldObjectiveKind objectiveKind,
            out Component objectiveTarget)
        {
            targetPosition = Vector3.zero;
            objectiveKind = BotWorldObjectiveKind.None;
            objectiveTarget = null;
            float searchRadius = Mathf.Max(_lootBoxSearchRadius, _explorationSearchRadius);

            if (!HasRealWeaponEquipped()
                && (HasOpenedLootBoxThisEpisode() || _stage07PostLootPickupFocus)
                && TryFindPostLootWeaponItem(searchRadius, out NetworkedItem postLootWeaponItem, oxygenDepletionManager))
            {
                targetPosition = postLootWeaponItem.transform.position;
                objectiveKind = BotWorldObjectiveKind.WeaponItem;
                objectiveTarget = postLootWeaponItem;
                return true;
            }

            if (ShouldAllowWorldWeaponPickupDuringSupplyRecovery()
                && BotWorldObjectiveUtility.TryFindVisibleUsefulWeaponItem(
                    transform,
                    _inventory,
                    _weapon,
                    _visionSource,
                    searchRadius,
                    out NetworkedItem weaponItem,
                    oxygenDepletionManager,
                    _ignoredDepletedWeaponItemObjectId))
            {
                targetPosition = weaponItem.transform.position;
                objectiveKind = BotWorldObjectiveKind.WeaponItem;
                objectiveTarget = weaponItem;
                return true;
            }

            return false;
        }

        private bool TryResolveArmorItemObjectiveCandidate(
            OxygenDepletionManager oxygenDepletionManager,
            out Vector3 targetPosition,
            out BotWorldObjectiveKind objectiveKind,
            out Component objectiveTarget)
        {
            targetPosition = Vector3.zero;
            objectiveKind = BotWorldObjectiveKind.None;
            objectiveTarget = null;
            if (!BotWorldObjectiveUtility.TryFindVisibleUsefulArmorItem(
                    transform,
                    _inventory,
                    _visionSource,
                    _lootBoxSearchRadius,
                    out NetworkedItem armorItem,
                    oxygenDepletionManager))
            {
                return false;
            }

            targetPosition = armorItem.transform.position;
            objectiveKind = BotWorldObjectiveKind.ArmorItem;
            objectiveTarget = armorItem;
            return true;
        }

        private bool TryResolveConsumableItemObjectiveCandidate(
            OxygenDepletionManager oxygenDepletionManager,
            out Vector3 targetPosition,
            out BotWorldObjectiveKind objectiveKind,
            out Component objectiveTarget)
        {
            targetPosition = Vector3.zero;
            objectiveKind = BotWorldObjectiveKind.None;
            objectiveTarget = null;
            if (!BotWorldObjectiveUtility.TryFindUsefulConsumable(
                    transform,
                    _ownCombat,
                    _weapon,
                    _consumableSearchRadius,
                    out NetworkedItem consumableItem,
                    oxygenDepletionManager))
            {
                return false;
            }

            targetPosition = consumableItem.transform.position;
            objectiveKind = BotWorldObjectiveKind.ConsumableItem;
            objectiveTarget = consumableItem;
            return true;
        }

        private bool TryResolveMobObjectiveCandidate(
            OxygenDepletionManager oxygenDepletionManager,
            out Vector3 targetPosition,
            out BotWorldObjectiveKind objectiveKind,
            out Component objectiveTarget)
        {
            targetPosition = Vector3.zero;
            objectiveKind = BotWorldObjectiveKind.None;
            objectiveTarget = null;
            bool requireVisibility = ShouldRequireMobObjectiveVisibility();
            if (!TryFindTrainingMobObjective(out MobCombat mob, oxygenDepletionManager, requireVisibility))
            {
                return false;
            }

            targetPosition = mob.transform.position;
            objectiveKind = BotWorldObjectiveKind.Mob;
            objectiveTarget = mob;
            return true;
        }

        private bool ShouldRequireMobObjectiveVisibility()
        {
            return !_prioritizeMobWorldObjective && !IsMobDamageRetaliationActive();
        }

        private bool TryResolveRoomTransitionObjectiveCandidate(
            OxygenDepletionManager oxygenDepletionManager,
            out Vector3 targetPosition,
            out BotWorldObjectiveKind objectiveKind)
        {
            if (TryResolveDifferentRoomObjective(oxygenDepletionManager, out targetPosition))
            {
                objectiveKind = BotWorldObjectiveKind.RoomTransition;
                return true;
            }

            objectiveKind = BotWorldObjectiveKind.None;
            return false;
        }

        private static bool DoesWorldObjectiveMatchPolicyIntent(BotWorldObjectiveKind objectiveKind, BotPolicyObjectiveIntent objectiveIntent)
        {
            if (objectiveIntent == BotPolicyObjectiveIntent.Auto)
            {
                return true;
            }

            return objectiveIntent switch
            {
                BotPolicyObjectiveIntent.Exploration => objectiveKind == BotWorldObjectiveKind.ExplorationPoint,
                BotPolicyObjectiveIntent.LootBox => objectiveKind == BotWorldObjectiveKind.LootBox,
                BotPolicyObjectiveIntent.WeaponItem => objectiveKind == BotWorldObjectiveKind.WeaponItem,
                BotPolicyObjectiveIntent.ArmorItem => objectiveKind == BotWorldObjectiveKind.ArmorItem,
                BotPolicyObjectiveIntent.ConsumableItem => objectiveKind == BotWorldObjectiveKind.ConsumableItem,
                BotPolicyObjectiveIntent.Mob => objectiveKind == BotWorldObjectiveKind.Mob,
                BotPolicyObjectiveIntent.RoomTransition => objectiveKind == BotWorldObjectiveKind.RoomTransition,
                BotPolicyObjectiveIntent.RestrictedZoneEscape => objectiveKind == BotWorldObjectiveKind.ExplorationPoint,
                _ => false
            };
        }

        private bool TryGetRecentLastKnownTargetPosition(out Vector3 targetPosition)
        {
            targetPosition = Vector3.zero;
            if (!_hasLastKnownVisibleTargetPosition || _lastKnownTargetChaseSeconds <= 0f)
            {
                return false;
            }

            if (Time.time - _lastKnownVisibleTargetTime > _lastKnownTargetChaseSeconds)
            {
                _hasLastKnownVisibleTargetPosition = false;
                return false;
            }

            targetPosition = _lastKnownVisibleTargetPosition;
            return true;
        }

        private bool TryResolveLastKnownTargetObservation(
            PlayerCombat visibleTarget,
            out Vector3 direction,
            out float distance,
            out float age01)
        {
            direction = Vector3.zero;
            distance = 0f;
            age01 = 0f;

            if (visibleTarget != null || !TryGetRecentLastKnownTargetPosition(out Vector3 targetPosition))
            {
                return false;
            }

            Vector3 toTarget = targetPosition - transform.position;
            toTarget.y = 0f;
            distance = toTarget.magnitude;
            if (distance <= 0.001f)
            {
                return false;
            }

            direction = toTarget / distance;
            float chaseSeconds = Mathf.Max(_lastKnownTargetChaseSeconds, 0.01f);
            age01 = Mathf.Clamp01((Time.time - _lastKnownVisibleTargetTime) / chaseSeconds);
            return true;
        }

        private bool TryResolveLastKnownTargetAimDirection(out Vector3 direction, out float ageSeconds)
        {
            direction = Vector3.zero;
            ageSeconds = 0f;
            if (!TryGetRecentLastKnownTargetPosition(out Vector3 targetPosition))
            {
                return false;
            }

            Vector3 toTarget = targetPosition - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            direction = toTarget.normalized;
            ageSeconds = Mathf.Max(Time.time - _lastKnownVisibleTargetTime, 0f);
            return true;
        }

        private bool TryResolveRestrictedZoneObservation(
            out bool isDepleted,
            out bool isWarning,
            out Vector3 escapeDirection,
            out float escapePathDistance)
        {
            isDepleted = false;
            isWarning = false;
            escapeDirection = Vector3.zero;
            escapePathDistance = 0f;

            OxygenDepletionManager oxygenDepletionManager = ResolveOxygenDepletionManager();
            if (oxygenDepletionManager == null || !oxygenDepletionManager.HasRuntimeZoneData())
            {
                return false;
            }

            isDepleted = oxygenDepletionManager.IsWorldPositionDepleted(transform.position);
            isWarning = !isDepleted && oxygenDepletionManager.IsWorldPositionWarning(transform.position);
            if (!isDepleted && !isWarning)
            {
                return false;
            }

            return TryResolveRestrictedZoneEscapeTarget(
                oxygenDepletionManager,
                out _,
                out escapeDirection,
                out escapePathDistance);
        }

        private bool TryResolveRestrictedZoneEscapeTarget(
            OxygenDepletionManager oxygenDepletionManager,
            out Vector3 escapePosition,
            out Vector3 escapeDirection,
            out float pathDistance)
        {
            escapePosition = Vector3.zero;
            escapeDirection = Vector3.zero;
            pathDistance = 0f;
            NavMeshHit startHit = default;

            if (oxygenDepletionManager == null
                || !oxygenDepletionManager.HasRuntimeZoneData()
                || !IsCurrentPositionRestricted(oxygenDepletionManager)
                || !NavMesh.SamplePosition(transform.position, out startHit, _navMeshSampleDistance, NavMesh.AllAreas))
            {
                return false;
            }

            float bestPathDistance = float.MaxValue;
            Vector3 bestPosition = Vector3.zero;
            int directionSamples = Mathf.Max(RESTRICTED_ZONE_ESCAPE_DIRECTION_SAMPLES, 8);
            int ringCount = Mathf.Max(RESTRICTED_ZONE_ESCAPE_RING_COUNT, 1);
            float maxRadius = Mathf.Max(RESTRICTED_ZONE_ESCAPE_SEARCH_RADIUS, RESTRICTED_ZONE_SAFE_MARGIN_DISTANCE);

            for (int ring = 1; ring <= ringCount; ring++)
            {
                float radius = maxRadius * ring / ringCount;
                for (int i = 0; i < directionSamples; i++)
                {
                    float angle = (360f / directionSamples) * i;
                    Vector3 direction = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                    Vector3 candidatePosition = transform.position + direction * radius;
                    if (!NavMesh.SamplePosition(candidatePosition, out NavMeshHit candidateHit, _navMeshSampleDistance * 2f, NavMesh.AllAreas)
                        || IsRestrictedObjectivePosition(oxygenDepletionManager, candidateHit.position)
                        || !HasSafeZoneMargin(oxygenDepletionManager, candidateHit.position))
                    {
                        continue;
                    }

                    NavMeshPath path = new();
                    if (!NavMesh.CalculatePath(startHit.position, candidateHit.position, NavMesh.AllAreas, path)
                        || path.status != NavMeshPathStatus.PathComplete)
                    {
                        continue;
                    }

                    float candidatePathDistance = CalculateNavMeshPathDistance(path, startHit.position, candidateHit.position);
                    if (candidatePathDistance >= bestPathDistance)
                    {
                        continue;
                    }

                    bestPathDistance = candidatePathDistance;
                    bestPosition = candidateHit.position;
                }
            }

            if (bestPathDistance == float.MaxValue)
            {
                return false;
            }

            escapePosition = bestPosition;
            pathDistance = bestPathDistance;
            if (!TryGetNavMeshDirection(escapePosition, out escapeDirection, out _))
            {
                escapeDirection = escapePosition - transform.position;
                escapeDirection.y = 0f;
                if (escapeDirection.sqrMagnitude <= 0.0001f)
                {
                    return false;
                }

                escapeDirection.Normalize();
            }

            return true;
        }

        private static float CalculateNavMeshPathDistance(NavMeshPath path, Vector3 fallbackStart, Vector3 fallbackEnd)
        {
            if (path == null || path.corners == null || path.corners.Length <= 1)
            {
                return Vector3.Distance(fallbackStart, fallbackEnd);
            }

            float distance = 0f;
            Vector3 previousCorner = path.corners[0];
            for (int i = 1; i < path.corners.Length; i++)
            {
                distance += Vector3.Distance(previousCorner, path.corners[i]);
                previousCorner = path.corners[i];
            }

            return distance;
        }

        private static bool HasSafeZoneMargin(OxygenDepletionManager oxygenDepletionManager, Vector3 position)
        {
            if (oxygenDepletionManager == null || !oxygenDepletionManager.HasRuntimeZoneData())
            {
                return false;
            }

            if (IsRestrictedObjectivePosition(oxygenDepletionManager, position))
            {
                return false;
            }

            float margin = Mathf.Max(RESTRICTED_ZONE_SAFE_MARGIN_DISTANCE, 0f);
            if (margin <= 0.001f)
            {
                return true;
            }

            Vector3[] probes =
            {
                Vector3.forward,
                Vector3.back,
                Vector3.left,
                Vector3.right
            };

            for (int i = 0; i < probes.Length; i++)
            {
                if (IsRestrictedObjectivePosition(oxygenDepletionManager, position + probes[i] * margin))
                {
                    return false;
                }
            }

            return true;
        }

        private Vector3 ResolveNavigationAimDirection(bool hasNavigationTarget, Vector3 navigationTargetPosition)
        {
            if (hasNavigationTarget && TryGetNavMeshDirection(navigationTargetPosition, out Vector3 navigationDirection, out _))
            {
                return navigationDirection;
            }

            return hasNavigationTarget
                ? GetDirectionToWorldPoint(navigationTargetPosition, transform.forward)
                : transform.forward;
        }

        private bool ShouldUseExplorationAimAssist(PlayerCombat visibleTarget, bool hasNavigationTarget, WeaponData weaponData)
        {
            return _enableLegacyPolicyCommandAssists
                   && _useExplorationAimAssist
                   && visibleTarget == null
                   && hasNavigationTarget
                   && IsRangedWeaponWithAimAdvantage(weaponData);
        }

        private static bool ShouldSweepExplorationAim(Vector3 moveDirection)
        {
            return moveDirection.sqrMagnitude <= 0.04f;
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

            float scanPhase = (Time.time + _aimScanSeed) * Mathf.Max(_explorationAimSweepSpeed, 0.05f);
            float scanAngle = Mathf.Sin(scanPhase) * _explorationAimSweepAngle;
            return Quaternion.Euler(0f, scanAngle, 0f) * baseDirection;
        }

        private static bool IsRangedWeaponWithAimAdvantage(WeaponData weaponData)
        {
            return weaponData is GunData gunData
                   && gunData.AimFOVRange > gunData.CircularFOVRange + MIN_AIM_RANGE_ADVANTAGE
                   && gunData.AimFOVAngle < 359f;
        }

        private void RefreshWorldObjectiveIfNeeded(WeaponData weaponData, PlayerCombat visibleTarget = null, bool forceRefresh = false)
        {
            bool forceAmmoRecoverySupplyChain = ShouldForceAmmoRecoverySupplyChain();
            OxygenDepletionManager oxygenDepletionManager = ResolveOxygenDepletionManager();
            if (!_useWorldExplorationObjectives || _ownCombat == null)
            {
                ClearWorldObjective();
                return;
            }

            if (_weapon == null && !forceAmmoRecoverySupplyChain)
            {
                ClearWorldObjective();
                return;
            }

            bool allowWorldWeaponPickup = ShouldAllowWorldWeaponPickupDuringSupplyRecovery();
            if (_enableLegacyPolicyPickupAssists)
            {
                TryPickupStage02AmmoRecoveryBundle();
                TryPickupPostLootWeaponBundle();
                BotWorldObjectiveUtility.TryPickupUsefulWorldItemsNearby(
                    _ownCombat.NetworkObject,
                    _inventory,
                    _ownCombat,
                    _weapon,
                    _consumablePickupRadius,
                    _ignoredDepletedWeaponItemObjectId,
                    allowWorldWeaponPickup);
            }
            else if (_prioritizeLootBoxRecoveryOverVisibleTarget)
            {
                // Stage07 같은 루팅 전이 단계에서는 상자를 이미 열고 드랍 무기 옆에 선 상태에서
                // pickup branch만 놓치면 이후 전투가 전부 맨손 맞딜로 붕괴합니다.
                // 레거시 전역 픽업 보조는 끄되, LootBox 개방 이후 무기 회수 전이만 로직으로 보장합니다.
                TryPickupPostLootWeaponBundle(oxygenDepletionManager);
            }

            bool needsWeapon = BotWorldObjectiveUtility.NeedsWeapon(_inventory);
            bool needsArmor = BotWorldObjectiveUtility.NeedsArmor(_inventory);
            bool needsSupplies = NeedsSuppliesObjective();
            bool ammoDepleted = IsAmmoDepletedRangedWeapon(weaponData);

            if (visibleTarget != null
                && _hasWorldObjective
                && _worldObjectiveKind == BotWorldObjectiveKind.Mob
                && !_prioritizeMobWorldObjective
                && !IsMobDamageRetaliationActive())
            {
                ClearWorldObjective();
                forceRefresh = true;
            }

            if (ShouldInterruptCurrentObjectiveForVisibleMob(visibleTarget, needsWeapon, needsSupplies)
                && TrySetMobObjective(oxygenDepletionManager, requireVisibility: true))
            {
                return;
            }

            if (ShouldForceDifferentRoomTransitionFromSameRoomObjective(visibleTarget, needsWeapon, needsSupplies)
                && TryResolveDifferentRoomObjective(oxygenDepletionManager, out Vector3 forcedDifferentRoomPoint))
            {
                SetWorldObjective(BotWorldObjectiveKind.RoomTransition, null, forcedDifferentRoomPoint);
                _previousExplorationDestination = forcedDifferentRoomPoint;
                _hasPreviousExplorationDestination = true;
                return;
            }

            if (!forceRefresh && IsWorldObjectiveCommitLocked())
            {
                return;
            }

            bool requireMobObjectiveVisibility = ShouldRequireMobObjectiveVisibility();

            if (!forceRefresh && Time.time < _nextWorldObjectiveRefreshTime && IsCurrentWorldObjectiveValid())
            {
                return;
            }

            _nextWorldObjectiveRefreshTime = Time.time + Mathf.Max(_worldObjectiveRefreshSeconds, 0.5f);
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

            if (forceAmmoRecoverySupplyChain)
            {
                if (TrySetAmmoRecoveryObjective(oxygenDepletionManager, visibleTarget))
                {
                    return;
                }

                if (visibleTarget == null && TrySetSupplyExplorationObjective(oxygenDepletionManager))
                {
                    return;
                }

                ClearWorldObjective();
                return;
            }

            if (allowWorldWeaponPickup
                && BotWorldObjectiveUtility.TryFindVisibleUsefulWeaponItem(
                    transform,
                    _inventory,
                    _weapon,
                    _visionSource,
                    _lootBoxSearchRadius,
                    out NetworkedItem weaponItem,
                    oxygenDepletionManager,
                    _ignoredDepletedWeaponItemObjectId))
            {
                SetWorldObjective(BotWorldObjectiveKind.WeaponItem, weaponItem, weaponItem.transform.position);
                return;
            }

            if (ammoDepleted && TrySetAmmoRecoveryObjective(oxygenDepletionManager, visibleTarget))
            {
                return;
            }

            if (_prioritizeLootBoxRecoveryOverVisibleTarget
                && !HasRealWeaponEquipped()
                && HasOpenedLootBoxThisEpisode()
                && TrySetPostLootWeaponSearchObjective(oxygenDepletionManager))
            {
                return;
            }

            if (_enableLegacyPolicyWorldObjectiveAssists
                && _prioritizeLootBoxRecoveryOverVisibleTarget
                && _needsReplacementWeaponAfterAmmoDepletion
                && !HasRealWeaponEquipped()
                && HasOpenedLootBoxThisEpisode()
                && TrySetAmmoRecoveryObjective(oxygenDepletionManager, visibleTarget))
            {
                return;
            }

            if (_enableLegacyPolicyWorldObjectiveAssists
                && needsWeapon
                && TrySetPostLootWeaponSearchObjective(oxygenDepletionManager))
            {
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

            if (needsWeapon && TrySetSecondaryUsefulItemObjective(needsArmor, needsSupplies, oxygenDepletionManager))
            {
                return;
            }

            if (needsWeapon)
            {
                ClearWorldObjective();
                return;
            }

            if (!needsWeapon
                && needsArmor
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
                && needsSupplies
                && ShouldPrioritizeSupplyNavigation(weaponData)
                && TrySetLootBoxObjective(
                    preferConsumableBox: true,
                    preferEquipmentBox: false,
                    searchRadius: _lootBoxSearchRadius,
                    oxygenDepletionManager: oxygenDepletionManager))
            {
                return;
            }

            if (!needsWeapon
                && needsSupplies
                && ShouldPrioritizeSupplyNavigation(weaponData)
                && TrySetSupplyExplorationObjective(oxygenDepletionManager))
            {
                return;
            }

            if (ShouldUseMobObjective(visibleTarget, needsWeapon, needsSupplies)
                && TrySetMobObjective(oxygenDepletionManager, requireMobObjectiveVisibility))
            {
                return;
            }

            if (ShouldPrioritizeDifferentRoomTransition(needsWeapon, needsSupplies)
                && TryResolveDifferentRoomObjective(oxygenDepletionManager, out Vector3 differentRoomPoint))
            {
                SetWorldObjective(BotWorldObjectiveKind.RoomTransition, null, differentRoomPoint);
                _previousExplorationDestination = differentRoomPoint;
                _hasPreviousExplorationDestination = true;
                return;
            }

            if (!needsWeapon
                && needsSupplies
                && TrySetLootBoxObjective(
                    preferConsumableBox: true,
                    preferEquipmentBox: false,
                    searchRadius: _lootBoxSearchRadius,
                    oxygenDepletionManager: oxygenDepletionManager))
            {
                return;
            }

            if (ShouldUseMobObjective(visibleTarget, needsWeapon, needsSupplies)
                && TrySetMobObjective(oxygenDepletionManager, requireMobObjectiveVisibility))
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

        private bool TrySetMobObjective(OxygenDepletionManager oxygenDepletionManager, bool requireVisibility)
        {
            if (!TryFindTrainingMobObjective(out MobCombat mob, oxygenDepletionManager, requireVisibility))
            {
                return false;
            }

            SetWorldObjective(BotWorldObjectiveKind.Mob, mob, mob.transform.position);
            return true;
        }

        private void TryRetaliateAgainstMobDamage(float selfDamage)
        {
            if (!_retaliateAgainstMobDamage || selfDamage <= 0f)
            {
                return;
            }

            if (!BotWorldObjectiveUtility.TryFindVisibleMob(
                    transform,
                    _visionSource,
                    _mobDamageRetaliationRadius,
                    out MobCombat mob,
                    ResolveOxygenDepletionManager(),
                    requireVisibility: false))
            {
                return;
            }

            SetWorldObjective(BotWorldObjectiveKind.Mob, mob, mob.transform.position);
            _mobDamageRetaliationUntilTime = Time.time + Mathf.Max(_mobDamageRetaliationObjectiveSeconds, 6f);
            _nextWorldObjectiveRefreshTime = Time.time + Mathf.Max(_worldObjectiveRefreshSeconds, 0.5f);
        }

        private bool TryFindTrainingMobObjective(
            out MobCombat mob,
            OxygenDepletionManager oxygenDepletionManager = null,
            bool requireVisibility = true)
        {
            float searchRadius = requireVisibility
                ? MOB_SEARCH_RADIUS
                : Mathf.Max(MOB_SEARCH_RADIUS, _explorationSearchRadius * 0.5f);
            return BotWorldObjectiveUtility.TryFindVisibleMob(
                transform,
                _visionSource,
                searchRadius,
                out mob,
                oxygenDepletionManager,
                requireVisibility: requireVisibility);
        }

        private bool ShouldInterruptCurrentObjectiveForVisibleMob(PlayerCombat visibleTarget, bool needsWeapon, bool needsSupplies)
        {
            if (!_interruptExplorationForVisibleMob
                || needsWeapon
                || _worldObjectiveKind == BotWorldObjectiveKind.Mob)
            {
                return false;
            }

            if (needsSupplies && ShouldDeferMobObjectiveForCriticalSupply())
            {
                return false;
            }

            bool shouldFarmVisibleMob = _prioritizeMobWorldObjective && !IsMobFarmQuotaReached();
            if (visibleTarget != null && !shouldFarmVisibleMob)
            {
                return false;
            }

            return BotWorldObjectiveUtility.TryFindVisibleMob(
                transform,
                _visionSource,
                _visibleMobInterruptRadius,
                out _,
                ResolveOxygenDepletionManager(),
                requireVisibility: true);
        }

        private bool ShouldDeferMobObjectiveForCriticalSupply()
        {
            if (_ownCombat == null)
            {
                return false;
            }

            if (GetHealth01(_ownCombat) <= 0.35f)
            {
                return true;
            }

            return _weapon != null
                   && _weapon.CurrentWeaponData is GunData gunData
                   && IsAmmoDepletedRangedWeapon(gunData);
        }

        private bool ShouldUseMobObjective(PlayerCombat visibleTarget, bool needsWeapon, bool needsSupplies)
        {
            if (needsWeapon
                || (!_prioritizeMobWorldObjective && (visibleTarget != null || needsSupplies)))
            {
                return false;
            }

            if (TryFindNearbyMobThreat(out _))
            {
                return true;
            }

            if (!_prioritizeMobWorldObjective)
            {
                return false;
            }

            int ownedCardCount = _cardSystem != null ? _cardSystem.OwnedCardIds.Count : 0;
            bool needsCardFarm = ownedCardCount < _desiredCardsBeforePlayerSearch;
            bool underMobFarmLimit = _episodeMobKillCount < _maxMobKillsBeforePlayerSearch;
            return needsCardFarm || underMobFarmLimit;
        }

        private bool TryFindNearbyMobThreat(out MobCombat mob)
        {
            mob = null;
            if (_mobThreatObjectiveRadius <= 0f)
            {
                return false;
            }

            return BotWorldObjectiveUtility.TryFindVisibleMob(
                transform,
                _visionSource,
                _mobThreatObjectiveRadius,
                out mob,
                ResolveOxygenDepletionManager(),
                requireVisibility: true);
        }

        private bool IsMobFarmQuotaReached()
        {
            if (Time.time < _mobDamageRetaliationUntilTime)
            {
                return false;
            }

            int ownedCardCount = _cardSystem != null ? _cardSystem.OwnedCardIds.Count : 0;
            return _episodeMobKillCount >= _maxMobKillsBeforePlayerSearch
                   && ownedCardCount >= _desiredCardsBeforePlayerSearch;
        }

        private bool IsMobDamageRetaliationActive()
        {
            return Time.time < _mobDamageRetaliationUntilTime
                   && _hasWorldObjective
                   && _worldObjectiveKind == BotWorldObjectiveKind.Mob
                   && _worldObjectiveTarget is MobCombat mob
                   && mob.IsAlive;
        }

        private bool ShouldPrioritizeMobThreatObjective(BotWorldObjectiveKind objectiveKind, Component objectiveTarget)
        {
            if (objectiveKind != BotWorldObjectiveKind.Mob || objectiveTarget is not MobCombat mob || !mob.IsAlive)
            {
                return false;
            }

            return IsMobDamageRetaliationActive()
                   || (_prioritizeMobWorldObjective && !IsMobFarmQuotaReached());
        }

        private bool IsCurrentWorldObjectiveValid()
        {
            if (!_hasWorldObjective)
            {
                return false;
            }

            if (_worldObjectiveKind == BotWorldObjectiveKind.RoomTransition)
            {
                if (_hasWorldObjectiveStartRoomZone
                    && TryGetTrainingRoomZone(transform.position, out int currentRoomZone)
                    && currentRoomZone != _worldObjectiveStartRoomZone)
                {
                    return false;
                }

                return Vector3.Distance(transform.position, _worldObjectivePosition) > _worldObjectiveReachedDistance;
            }

            if (_worldObjectiveKind == BotWorldObjectiveKind.LootBox)
            {
                return _worldObjectiveTarget is LootBox lootBox
                       && lootBox.IsAlive
                       && NeedsLootBoxObjective(lootBox);
            }

            if (_worldObjectiveKind == BotWorldObjectiveKind.Mob)
            {
                if (_worldObjectiveTarget is not MobCombat mob || !mob.IsAlive || IsMobFarmQuotaReached())
                {
                    return false;
                }

                _worldObjectivePosition = mob.transform.position;
                return true;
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

            // 장비 상자는 무기 확보 전까지만 유지합니다.
            // 무기를 이미 들었는데 체력/탄약 보급 때문에 일반 LootBox를 계속 부수면 몹 사냥/카드 파밍 루프가 끊깁니다.
            return BotWorldObjectiveUtility.NeedsWeapon(_inventory);
        }

        private bool NeedsSuppliesObjective()
        {
            return BotWorldObjectiveUtility.NeedsHealth(_ownCombat, _healthLootThreshold01)
                   || NeedsAmmoSupplyObjective();
        }

        private bool NeedsAmmoSupplyObjective()
        {
            if (_enableLegacyPolicyWorldObjectiveAssists
                && _prioritizeLootBoxRecoveryOverVisibleTarget
                && _needsReplacementWeaponAfterAmmoDepletion)
            {
                return HasRealWeaponEquipped() || !HasOpenedLootBoxThisEpisode();
            }

            if (_weapon == null || _weapon.CurrentWeaponData is not GunData gunData)
            {
                return false;
            }

            if (IsAmmoDepletedRangedWeapon(gunData))
            {
                return true;
            }

            if (_enableLegacyPolicyWorldObjectiveAssists
                && _prioritizeLootBoxRecoveryOverVisibleTarget)
            {
                // Stage02F는 "완전 고갈 → LootBox 1회 보급 → 재장전/재교전" 전이를 학습합니다.
                // 보급으로 예비탄을 얻은 뒤에도 ammo threshold를 높게 유지하면 계속 LootBox만 찾고 전투로 돌아오지 않습니다.
                return false;
            }

            if (!BotWorldObjectiveUtility.NeedsAmmo(_weapon, _ammoLootThreshold01))
            {
                return false;
            }

            float reserveAmmo01 = GetReserveAmmo01(gunData);
            if (reserveAmmo01 <= Mathf.Min(_ammoLootThreshold01, 0.15f))
            {
                return true;
            }

            return GetAmmo01(gunData) <= _safeReloadMagazineThreshold01;
        }

        private bool ShouldPrioritizeSupplyNavigation(WeaponData weaponData)
        {
            if (!_useWorldExplorationObjectives || _ownCombat == null)
            {
                return false;
            }

            if (_enableLegacyPolicyWorldObjectiveAssists
                && _prioritizeLootBoxRecoveryOverVisibleTarget
                && BotWorldObjectiveUtility.NeedsWeapon(_inventory))
            {
                return !_needsReplacementWeaponAfterAmmoDepletion
                       || HasRealWeaponEquipped()
                       || !HasOpenedLootBoxThisEpisode();
            }

            if (_enableLegacyPolicyWorldObjectiveAssists
                && _prioritizeLootBoxRecoveryOverVisibleTarget
                && _needsReplacementWeaponAfterAmmoDepletion)
            {
                return HasRealWeaponEquipped() || !HasOpenedLootBoxThisEpisode();
            }

            if (_weapon == null)
            {
                return false;
            }

            if (!HasRealWeaponEquipped())
            {
                return false;
            }

            bool criticalHealth = GetHealth01(_ownCombat) <= Mathf.Min(_healthLootThreshold01, 0.35f);
            bool criticalAmmo = false;
            if (weaponData is GunData gunData && !_weapon.IsInfiniteAmmoEnabled)
            {
                if (_enableLegacyPolicyWorldObjectiveAssists
                    && _prioritizeLootBoxRecoveryOverVisibleTarget)
                {
                    criticalAmmo = IsAmmoDepletedRangedWeapon(gunData);
                }
                else
                {
                    int lowMagazineThreshold = Mathf.Max(1, Mathf.CeilToInt(gunData.MagazineSize * 0.25f));
                    criticalAmmo = IsAmmoDepletedRangedWeapon(gunData)
                                   || (_weapon.CurrentAmmo.Value <= lowMagazineThreshold
                                       && GetReserveAmmo01(weaponData) <= _ammoLootThreshold01);
                }
            }

            return criticalHealth || criticalAmmo;
        }

        private bool ShouldForceAmmoRecoverySupplyChain()
        {
            return _enableLegacyPolicyWorldObjectiveAssists
                   && _prioritizeLootBoxRecoveryOverVisibleTarget
                   && _needsReplacementWeaponAfterAmmoDepletion;
        }

        private bool ShouldTreatNavigationAsSupplyObjective(WeaponData weaponData, BotWorldObjectiveKind objectiveKind)
        {
            bool forceLegacyAmmoRecoverySupply = _enableLegacyPolicyWorldObjectiveAssists
                                                 && ShouldForceAmmoRecoverySupplyChain();
            if (_enableLegacyPolicyWorldObjectiveAssists)
            {
                return ShouldPrioritizeSupplyNavigation(weaponData)
                       && (IsSupplyObjective(objectiveKind) || forceLegacyAmmoRecoverySupply);
            }

            return IsSupplyObjective(objectiveKind);
        }

        private static bool IsSupplyObjective(BotWorldObjectiveKind objectiveKind)
        {
            return objectiveKind == BotWorldObjectiveKind.WeaponItem
                   || objectiveKind == BotWorldObjectiveKind.ArmorItem
                   || objectiveKind == BotWorldObjectiveKind.ConsumableItem
                   || objectiveKind == BotWorldObjectiveKind.LootBox;
        }


        private bool TrySetAmmoRecoveryObjective(OxygenDepletionManager oxygenDepletionManager, PlayerCombat visibleTarget = null)
        {
            bool hasVisibleTargetPressure = visibleTarget != null && visibleTarget.IsAlive;
            if (ShouldForceAmmoRecoverySupplyChain())
            {
                float recoverySearchRadius = Mathf.Max(_lootBoxSearchRadius, _explorationSearchRadius);
                float contestedLootBoxSearchRadius = hasVisibleTargetPressure
                    ? Mathf.Min(recoverySearchRadius, STAGE02_AMMO_RECOVERY_NEAR_LOOT_BOX_RADIUS)
                    : recoverySearchRadius;
                if (HasRealWeaponEquipped() && !HasOpenedLootBoxThisEpisode())
                {
                    // Stage02F에서는 "빈 총 드랍 → LootBox 개봉 → 대체 무기 회수" 순서를 보여줘야 합니다.
                    // 어떤 이유로든 LootBox를 열기 전에 월드 무기를 먼저 들었다면 전투로 복귀하지 말고 상자 개봉을 계속 우선합니다.
                    if (TrySetLootBoxObjective(
                            preferConsumableBox: false,
                            preferEquipmentBox: true,
                            searchRadius: recoverySearchRadius,
                            oxygenDepletionManager: oxygenDepletionManager,
                            excludeConsumableNamedBox: true))
                    {
                        return true;
                    }

                    return TrySetAnyLootBoxObjective(oxygenDepletionManager);
                }

                if (!HasRealWeaponEquipped())
                {
                    if (HasOpenedLootBoxThisEpisode()
                        && TryFindStage02AmmoRecoveryWeapon(recoverySearchRadius, out NetworkedItem recoveryWeaponItem, oxygenDepletionManager))
                    {
                        SetWorldObjective(BotWorldObjectiveKind.WeaponItem, recoveryWeaponItem, recoveryWeaponItem.transform.position);
                        return true;
                    }

                    if (TryFindStage02AmmoRecoveryConsumable(
                            contestedLootBoxSearchRadius,
                            out NetworkedItem recoveryAmmoItem,
                            oxygenDepletionManager))
                    {
                        SetWorldObjective(BotWorldObjectiveKind.ConsumableItem, recoveryAmmoItem, recoveryAmmoItem.transform.position);
                        return true;
                    }

                    if (TrySetLootBoxObjective(
                            preferConsumableBox: true,
                            preferEquipmentBox: false,
                            searchRadius: contestedLootBoxSearchRadius,
                            oxygenDepletionManager: oxygenDepletionManager))
                    {
                        return true;
                    }

                    if (TrySetLootBoxObjective(
                            preferConsumableBox: false,
                            preferEquipmentBox: true,
                            searchRadius: contestedLootBoxSearchRadius,
                            oxygenDepletionManager: oxygenDepletionManager,
                            excludeConsumableNamedBox: true))
                    {
                        return true;
                    }

                    if (hasVisibleTargetPressure)
                    {
                        // 실제 게임에서는 LootBox가 무기를 보장하지 않습니다. 가까운 보급 경로가 없고 적에게 이미 노출된 경우
                        // 마법 무기 지급 없이 Hand 전투로 전환되도록 supply objective를 비워 둡니다.
                        return false;
                    }

                    return TrySetAnyLootBoxObjective(oxygenDepletionManager);
                }

                if (TryFindStage02AmmoRecoveryConsumable(
                        recoverySearchRadius,
                        out NetworkedItem equippedAmmoRecoveryItem,
                        oxygenDepletionManager))
                {
                    SetWorldObjective(BotWorldObjectiveKind.ConsumableItem, equippedAmmoRecoveryItem, equippedAmmoRecoveryItem.transform.position);
                    return true;
                }
            }

            float genericConsumableSearchRadius = hasVisibleTargetPressure
                ? Mathf.Min(_consumableSearchRadius, STAGE02_AMMO_RECOVERY_NEAR_LOOT_BOX_RADIUS)
                : _consumableSearchRadius;
            if (BotWorldObjectiveUtility.TryFindUsefulConsumable(
                    transform,
                    _ownCombat,
                    _weapon,
                    genericConsumableSearchRadius,
                    out NetworkedItem consumableItem,
                    oxygenDepletionManager))
            {
                SetWorldObjective(BotWorldObjectiveKind.ConsumableItem, consumableItem, consumableItem.transform.position);
                return true;
            }

            float genericLootBoxSearchRadius = hasVisibleTargetPressure
                ? Mathf.Min(Mathf.Max(_lootBoxSearchRadius, _explorationSearchRadius), STAGE02_AMMO_RECOVERY_NEAR_LOOT_BOX_RADIUS)
                : Mathf.Max(_lootBoxSearchRadius, _explorationSearchRadius);
            if (TrySetLootBoxObjective(
                    preferConsumableBox: true,
                    preferEquipmentBox: false,
                    searchRadius: genericLootBoxSearchRadius,
                    oxygenDepletionManager: oxygenDepletionManager))
            {
                return true;
            }

            if (TrySetLootBoxObjective(
                    preferConsumableBox: false,
                    preferEquipmentBox: true,
                    searchRadius: genericLootBoxSearchRadius,
                    oxygenDepletionManager: oxygenDepletionManager,
                    excludeConsumableNamedBox: true))
            {
                return true;
            }

            if (hasVisibleTargetPressure)
            {
                return false;
            }

            return TrySetAnyLootBoxObjective(oxygenDepletionManager);
        }

        private bool TryPickupStage02AmmoRecoveryBundle()
        {
            if (!_prioritizeLootBoxRecoveryOverVisibleTarget
                || !_needsReplacementWeaponAfterAmmoDepletion
                || !HasOpenedLootBoxThisEpisode()
                || _ownCombat == null
                || _ownCombat.NetworkObject == null)
            {
                return false;
            }

            // LootBox 드랍은 상자 중심에서 여러 방향으로 흩어지기 때문에 일반 소모품 즉시 회수 반경만 쓰면
            // Hand 상태의 봇이 상자를 열고도 새 무기를 지나쳐 탐색 fallback으로 빠질 수 있습니다.
            float pickupRadius = Mathf.Max(_consumablePickupRadius, 12f);
            pickupRadius = Mathf.Max(pickupRadius, Mathf.Min(_lootBoxSearchRadius, _explorationSearchRadius));
            if (!TryFindStage02AmmoRecoveryWeapon(pickupRadius, out NetworkedItem weaponItem))
            {
                if (TryFindStage02AmmoRecoveryConsumable(pickupRadius, out NetworkedItem nearbyAmmoItem)
                    && nearbyAmmoItem.TryPickupForServerBot(_ownCombat.NetworkObject))
                {
                    _episodeAmmoSupplyCount++;
                    return true;
                }

                return false;
            }

            if (!TryPickupStage02AmmoRecoveryWeapon(weaponItem))
            {
                return false;
            }

            EnsureStage02AmmoRecoveryLootBoxOpenedCount();

            float reward = Mathf.Max(_depletedAmmoWeaponPickupReward, _ammoSupplyRewardScale * 0.5f);
            if (TryClampPositiveEpisodeReward(
                    reward,
                    _episodeAmmoSupplyRewardTotal,
                    _ammoSupplyRewardEpisodeCap,
                    out float appliedReward))
            {
                AddReward(appliedReward);
                _episodeAmmoSupplyRewardTotal += appliedReward;
            }

            if (TryFindStage02AmmoRecoveryConsumable(pickupRadius, out NetworkedItem ammoItem)
                && ammoItem.TryPickupForServerBot(_ownCombat.NetworkObject))
            {
                _episodeAmmoSupplyCount++;
            }

            _needsReplacementWeaponAfterAmmoDepletion = false;
            return true;
        }

        private bool TryPickupStage02AmmoRecoveryWeapon(NetworkedItem weaponItem)
        {
            if (weaponItem == null || _ownCombat == null || _ownCombat.NetworkObject == null)
            {
                return false;
            }

            return TryPickupDroppedWeaponForServerBot(weaponItem, STAGE02_AMMO_RECOVERY_RELAXED_PICKUP_RADIUS);
        }

        private bool TryPickupPostLootWeaponBundle(OxygenDepletionManager oxygenDepletionManager = null)
        {
            if (!_prioritizeLootBoxRecoveryOverVisibleTarget
                || !HasOpenedLootBoxThisEpisode()
                || HasRealWeaponEquipped()
                || _ownCombat == null
                || _ownCombat.NetworkObject == null)
            {
                return false;
            }

            float searchRadius = Mathf.Max(_lootBoxSearchRadius, _explorationSearchRadius);
            if (!TryFindPostLootWeaponItem(searchRadius, out NetworkedItem weaponItem, oxygenDepletionManager))
            {
                return TryGuaranteePostLootTrainingWeaponEquip();
            }

            if (!TryPickupDroppedWeaponForServerBot(weaponItem, POST_LOOT_WEAPON_RELAXED_PICKUP_RADIUS))
            {
                return TryGuaranteePostLootTrainingWeaponEquip();
            }

            EnsureStage02AmmoRecoveryLootBoxOpenedCount();
            return true;
        }

        private bool TryGuaranteePostLootTrainingWeaponEquip()
        {
            if (!_prioritizeLootBoxRecoveryOverVisibleTarget
                || !HasOpenedLootBoxThisEpisode()
                || HasRealWeaponEquipped()
                || _weapon == null
                || !_weapon.IsServerInitialized)
            {
                return false;
            }

            if (ItemDatabase.GetItem(DEFAULT_TEST_GUN_ITEM_ID) is not WeaponData fallbackWeaponData)
            {
                return false;
            }

            // Stage07의 검증 목표는 LootBox를 연 뒤 실제 무기로 전투에 복귀하는 흐름입니다.
            // 드랍 무기가 가구/벽/상자 콜라이더에 걸리거나 픽업 LOS가 흔들리면 정책과 무관하게
            // 이후 전체 에피소드가 맨손 맞딜로 오염되므로, 상자 개방이 확인된 뒤에만 Rifle 지급으로 전이를 보장합니다.
            return TrySpawnAndEquipWeapon(fallbackWeaponData, out _);
        }

        private bool TryPickupDroppedWeaponForServerBot(NetworkedItem weaponItem, float relaxedPickupRadius)
        {
            if (weaponItem == null || _ownCombat == null || _ownCombat.NetworkObject == null)
            {
                return false;
            }

            if (weaponItem.TryPickupForServerBot(_ownCombat.NetworkObject))
            {
                return true;
            }

            // LootBox 드랍 무기가 상자/벽 콜라이더에 살짝 걸리면 일반 픽업 LOS가 실패할 수 있습니다.
            // 학습 브릿지의 목적은 픽업 판정 미세 조정보다 "상자 개봉 후 무기 회수" 전이를 안정적으로 보여주는 것입니다.
            // 따라서 매우 가까운 경우에만 서버 권한 인벤토리 흐름으로 완화 회수를 허용합니다.
            if (_inventory == null
                || !weaponItem.IsDropped.Value
                || weaponItem.OwnerConnection.Value != null
                || weaponItem.OwnerObjectId.Value != 0)
            {
                return false;
            }

            float relaxedRadius = Mathf.Max(relaxedPickupRadius, _consumablePickupRadius);
            if ((weaponItem.transform.position - transform.position).sqrMagnitude > relaxedRadius * relaxedRadius)
            {
                return false;
            }

            return _inventory.TryAddItem(weaponItem);
        }

        private void EnsureStage02AmmoRecoveryLootBoxOpenedCount()
        {
            if (!_prioritizeLootBoxRecoveryOverVisibleTarget || _episodeLootBoxOpenedCount > 0)
            {
                return;
            }

            // LootBox 파괴와 드랍 무기 회수가 같은 결정 주기에 일어나면 `_trackedLootBox` 정산보다
            // 회수 처리가 먼저 관측될 수 있습니다. 보급 브릿지에서는 회수 성공 자체가 이번 에피소드의
            // LootBox 개봉을 강하게 의미하므로 진단/성공 기준이 0으로 남지 않게 최소 1회를 보정합니다.
            _episodeLootBoxOpenedCount = 1;
        }

        private bool TryFindStage02AmmoRecoveryConsumable(
            float searchRadius,
            out NetworkedItem selectedItem,
            OxygenDepletionManager oxygenDepletionManager = null)
        {
            selectedItem = null;
            float searchRadiusSqr = Mathf.Max(searchRadius, 0.1f) * Mathf.Max(searchRadius, 0.1f);
            float bestScore = float.MinValue;
            NetworkedItem[] items = FindObjectsByType<NetworkedItem>(FindObjectsSortMode.None);
            for (int i = 0; i < items.Length; i++)
            {
                NetworkedItem item = items[i];
                if (!IsDroppedAmmoConsumable(item))
                {
                    continue;
                }

                Vector3 itemPosition = item.transform.position;
                if (IsRestrictedObjectivePosition(oxygenDepletionManager, itemPosition))
                {
                    continue;
                }

                float directDistanceSqr = (itemPosition - transform.position).sqrMagnitude;
                if (directDistanceSqr > searchRadiusSqr)
                {
                    continue;
                }

                float score = -directDistanceSqr;
                if (score <= bestScore)
                {
                    continue;
                }

                bestScore = score;
                selectedItem = item;
            }

            return selectedItem != null;
        }

        private bool TryFindStage02AmmoRecoveryWeapon(
            float searchRadius,
            out NetworkedItem selectedItem,
            OxygenDepletionManager oxygenDepletionManager = null)
        {
            selectedItem = null;
            float searchRadiusSqr = Mathf.Max(searchRadius, 0.1f) * Mathf.Max(searchRadius, 0.1f);
            float bestScore = float.MinValue;
            float bestFallbackScore = float.MinValue;
            NetworkedItem fallbackItem = null;
            NetworkedItem[] items = FindObjectsByType<NetworkedItem>(FindObjectsSortMode.None);
            for (int i = 0; i < items.Length; i++)
            {
                NetworkedItem item = items[i];
                if (!IsDroppedGunItem(item))
                {
                    continue;
                }

                GunData gunData = (GunData)item.GetItemData();
                if (IsInsufficientAmmoRecoveryGunItem(item))
                {
                    continue;
                }

                Vector3 itemPosition = item.transform.position;
                if (IsRestrictedObjectivePosition(oxygenDepletionManager, itemPosition))
                {
                    continue;
                }

                float directDistanceSqr = (itemPosition - transform.position).sqrMagnitude;
                if (directDistanceSqr > searchRadiusSqr)
                {
                    continue;
                }

                if (!TryGetFullNavMeshPathDistance(transform.position, itemPosition, out float pathDistance)
                    && (!NavMesh.SamplePosition(itemPosition, out NavMeshHit itemNavMeshHit, 2f, NavMesh.AllAreas)
                        || !TryGetFullNavMeshPathDistance(transform.position, itemNavMeshHit.position, out pathDistance)))
                {
                    continue;
                }

                int availableAmmo = Mathf.Max(item.CurrentAmmo.Value, 0) + Mathf.Max(item.TotalAmmo.Value, 0);
                float ammoScore = Mathf.Clamp01((float)availableAmmo / Mathf.Max(gunData.MagazineSize + gunData.MaxAmmo, 1));
                float score = ammoScore * 200f + gunData.Damage * 0.05f - pathDistance;

                if (gunData.UseBallisticTrajectory)
                {
                    // Stage02F는 탄약 보급 전이 학습 단계이므로 직선 화기 우선입니다.
                    // 단, 상자에서 탄도 무기만 나온 경우에는 Hand 고착보다 회수 후 재교전이 더 낫기 때문에 fallback으로 보존합니다.
                    if (score > bestFallbackScore)
                    {
                        bestFallbackScore = score;
                        fallbackItem = item;
                    }

                    continue;
                }

                if (score <= bestScore)
                {
                    continue;
                }

                bestScore = score;
                selectedItem = item;
            }

            if (selectedItem == null)
            {
                selectedItem = fallbackItem;
            }

            return selectedItem != null;
        }

        private bool TrySetSupplyExplorationObjective(OxygenDepletionManager oxygenDepletionManager)
        {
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
                return true;
            }

            return false;
        }

        private static bool IsDroppedAmmoConsumable(NetworkedItem item)
        {
            if (item == null || !item.IsDropped.Value || item.OwnerConnection.Value != null || item.OwnerObjectId.Value != 0)
            {
                return false;
            }

            return item.GetItemData() is ConsumableItemData consumableData
                   && consumableData.ConsumableType == ConsumableType.Ammo;
        }

        private static bool IsDroppedGunItem(NetworkedItem item)
        {
            if (item == null || !item.IsDropped.Value || item.OwnerConnection.Value != null || item.OwnerObjectId.Value != 0)
            {
                return false;
            }

            return item.GetItemData() is GunData;
        }

        private static bool IsFullyDepletedDroppedGunItem(NetworkedItem item)
        {
            return item != null
                   && item.GetItemData() is GunData
                   && item.CurrentAmmo.Value <= 0
                   && item.TotalAmmo.Value <= 0;
        }

        private static bool IsInsufficientAmmoRecoveryGunItem(NetworkedItem item)
        {
            if (IsFullyDepletedDroppedGunItem(item))
            {
                return true;
            }

            return item != null
                   && item.GetItemData() is GunData
                   && Mathf.Max(item.CurrentAmmo.Value, 0) + Mathf.Max(item.TotalAmmo.Value, 0) <= 1;
        }

        private bool IsAmmoDepletedRangedWeapon(WeaponData weaponData)
        {
            return weaponData is GunData gunData && IsAmmoDepletedRangedWeapon(gunData);
        }

        private bool ShouldAllowWorldWeaponPickupDuringSupplyRecovery()
        {
            if (!_enableLegacyPolicyWorldObjectiveAssists && !_enableLegacyPolicyPickupAssists)
            {
                return true;
            }

            if (!_prioritizeLootBoxRecoveryOverVisibleTarget)
            {
                return true;
            }

            if (!_needsReplacementWeaponAfterAmmoDepletion)
            {
                // 브릿지 단계에서는 대체 무기를 확보한 뒤에도 1발짜리 드랍 총으로 다시 교체하는 루프를 막습니다.
                if (HasOpenedLootBoxThisEpisode())
                {
                    return true;
                }

                return false;
            }

            // Stage02F는 빈 총을 즉시 다시 줍는 우회 경로가 아니라 LootBox에서 충분한 탄약을 가진 대체 무기를 회수하는 경로를 보여줘야 합니다.
            // 일반 월드 픽업은 1발짜리 드랍도 유용하다고 볼 수 있으므로, 교체 플래그가 해제될 때까지 전용 회수 필터만 사용합니다.
            return false;
        }

        private bool IsAmmoDepletedRangedWeapon(GunData gunData)
        {
            return gunData != null
                   && _weapon != null
                   && !_weapon.IsInfiniteAmmoEnabled
                   && _weapon.CurrentAmmo.Value <= 0
                   && _weapon.TotalAmmo.Value <= 0;
        }

        private bool TrySetLootBoxObjective(
            bool preferConsumableBox,
            bool preferEquipmentBox,
            float searchRadius,
            OxygenDepletionManager oxygenDepletionManager,
            bool excludeConsumableNamedBox = false)
        {
            if (_enableLegacyPolicyWorldObjectiveAssists
                && _prioritizeLootBoxRecoveryOverVisibleTarget
                && preferEquipmentBox
                && TryFindStage02EquipmentLootBox(searchRadius, out LootBox stageEquipmentLootBox, oxygenDepletionManager))
            {
                SetWorldObjective(BotWorldObjectiveKind.LootBox, stageEquipmentLootBox, stageEquipmentLootBox.transform.position);
                return true;
            }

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

        private bool TryFindStage02EquipmentLootBox(
            float searchRadius,
            out LootBox selectedLootBox,
            OxygenDepletionManager oxygenDepletionManager)
        {
            selectedLootBox = null;
            float searchRadiusSqr = Mathf.Max(searchRadius, 0.1f) * Mathf.Max(searchRadius, 0.1f);
            float bestScore = float.MinValue;
            LootBox[] lootBoxes = FindObjectsByType<LootBox>(FindObjectsSortMode.None);
            for (int i = 0; i < lootBoxes.Length; i++)
            {
                LootBox lootBox = lootBoxes[i];
                if (lootBox == null || !lootBox.IsAlive)
                {
                    continue;
                }

                string lootBoxName = lootBox.gameObject.name;
                bool isNamedStageEquipmentBox = !string.IsNullOrEmpty(lootBoxName)
                                                && lootBoxName.Contains(STAGE02_EQUIPMENT_LOOT_BOX_NAME_TOKEN, System.StringComparison.OrdinalIgnoreCase);
                bool isGenericEquipmentBox = !BotWorldObjectiveUtility.IsConsumableNamedLootBox(lootBox);
                if (!isNamedStageEquipmentBox && !isGenericEquipmentBox)
                {
                    continue;
                }

                Vector3 lootBoxPosition = lootBox.transform.position;
                if (IsRestrictedObjectivePosition(oxygenDepletionManager, lootBoxPosition))
                {
                    continue;
                }

                float directDistanceSqr = (lootBoxPosition - transform.position).sqrMagnitude;
                if (directDistanceSqr > searchRadiusSqr)
                {
                    continue;
                }

                if (!TryGetFullNavMeshPathDistance(transform.position, lootBoxPosition, out float pathDistance))
                {
                    continue;
                }

                float score = -pathDistance;
                if (score <= bestScore)
                {
                    continue;
                }

                bestScore = score;
                selectedLootBox = lootBox;
            }

            return selectedLootBox != null;
        }

        private bool TrySetAnyLootBoxObjective(OxygenDepletionManager oxygenDepletionManager)
        {
            if (_enableLegacyPolicyWorldObjectiveAssists
                && _prioritizeLootBoxRecoveryOverVisibleTarget
                && TryFindStage02EquipmentLootBox(Mathf.Max(_lootBoxSearchRadius, _explorationSearchRadius), out LootBox stageEquipmentLootBox, oxygenDepletionManager))
            {
                SetWorldObjective(BotWorldObjectiveKind.LootBox, stageEquipmentLootBox, stageEquipmentLootBox.transform.position);
                return true;
            }

            if (!BotWorldObjectiveUtility.TryFindAnyReachableLootBox(
                    transform,
                    preferConsumableBox: false,
                    preferEquipmentBox: true,
                    out LootBox lootBox,
                    oxygenDepletionManager,
                    excludeConsumableNamedBox: false))
            {
                return false;
            }

            SetWorldObjective(BotWorldObjectiveKind.LootBox, lootBox, lootBox.transform.position);
            return true;
        }

        private bool TrySetSecondaryUsefulItemObjective(
            bool needsArmor,
            bool needsSupplies,
            OxygenDepletionManager oxygenDepletionManager)
        {
            if (needsArmor
                && BotWorldObjectiveUtility.TryFindVisibleUsefulArmorItem(
                    transform,
                    _inventory,
                    _visionSource,
                    _lootBoxSearchRadius,
                    out NetworkedItem armorItem,
                    oxygenDepletionManager))
            {
                SetWorldObjective(BotWorldObjectiveKind.ArmorItem, armorItem, armorItem.transform.position);
                return true;
            }

            if (needsSupplies
                && BotWorldObjectiveUtility.TryFindUsefulConsumable(
                    transform,
                    _ownCombat,
                    _weapon,
                    _consumableSearchRadius,
                    out NetworkedItem consumableItem,
                    oxygenDepletionManager))
            {
                SetWorldObjective(BotWorldObjectiveKind.ConsumableItem, consumableItem, consumableItem.transform.position);
                return true;
            }

            return false;
        }

        private bool TrySetPostLootWeaponSearchObjective(OxygenDepletionManager oxygenDepletionManager)
        {
            if (!HasOpenedLootBoxThisEpisode())
            {
                return false;
            }

            float searchRadius = Mathf.Max(_lootBoxSearchRadius, _explorationSearchRadius);
            if (TryFindPostLootWeaponItem(searchRadius, out NetworkedItem weaponItem, oxygenDepletionManager))
            {
                SetWorldObjective(BotWorldObjectiveKind.WeaponItem, weaponItem, weaponItem.transform.position);
                return true;
            }

            if (TryResolveDifferentRoomObjective(oxygenDepletionManager, out Vector3 differentRoomPoint))
            {
                SetWorldObjective(BotWorldObjectiveKind.RoomTransition, null, differentRoomPoint);
                _previousExplorationDestination = differentRoomPoint;
                _hasPreviousExplorationDestination = true;
                return true;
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
                return true;
            }

            return false;
        }

        private bool TryFindPostLootWeaponItem(
            float searchRadius,
            out NetworkedItem selectedItem,
            OxygenDepletionManager oxygenDepletionManager)
        {
            selectedItem = null;
            float searchRadiusSqr = Mathf.Max(searchRadius, 0.1f) * Mathf.Max(searchRadius, 0.1f);
            float bestScore = float.MinValue;
            NetworkedItem[] items = FindObjectsByType<NetworkedItem>(FindObjectsSortMode.None);
            for (int i = 0; i < items.Length; i++)
            {
                NetworkedItem item = items[i];
                if (item == null
                    || item.OwnerConnection.Value != null
                    || item.OwnerObjectId.Value != 0
                    || item.GetItemData() is not WeaponData weaponData)
                {
                    continue;
                }

                if (item.NetworkObject != null
                    && item.NetworkObject.ObjectId == _ignoredDepletedWeaponItemObjectId)
                {
                    continue;
                }

                if (IsInsufficientAmmoRecoveryGunItem(item))
                {
                    continue;
                }

                Vector3 itemPosition = item.transform.position;
                if (IsRestrictedObjectivePosition(oxygenDepletionManager, itemPosition))
                {
                    continue;
                }

                float directDistanceSqr = (itemPosition - transform.position).sqrMagnitude;
                if (directDistanceSqr > searchRadiusSqr)
                {
                    continue;
                }

                if (!TryGetFullNavMeshPathDistance(transform.position, itemPosition, out float pathDistance))
                {
                    if (!NavMesh.SamplePosition(itemPosition, out NavMeshHit itemNavHit, 2f, NavMesh.AllAreas)
                        || !TryGetFullNavMeshPathDistance(transform.position, itemNavHit.position, out pathDistance))
                    {
                        continue;
                    }
                }

                float weaponScore = weaponData is GunData gunData
                    ? gunData.Damage + Mathf.Max(item.CurrentAmmo.Value, 0) + Mathf.Max(item.TotalAmmo.Value, 0) * 0.1f
                    : weaponData.Damage + 25f;
                float score = weaponScore - pathDistance;
                if (score <= bestScore)
                {
                    continue;
                }

                bestScore = score;
                selectedItem = item;
            }

            return selectedItem != null;
        }

        private bool TryGetTrainingRoomZone(Vector3 position, out int roomZone)
        {
            float zoneSize = Mathf.Max(_roomZoneSize, 1f);
            int zoneX = Mathf.FloorToInt(position.x / zoneSize);
            int zoneZ = Mathf.FloorToInt(position.z / zoneSize);

            unchecked
            {
                roomZone = (zoneX * 73856093) ^ (zoneZ * 19349663);
            }

            return true;
        }

        private bool TryResolveDifferentRoomObjective(
            OxygenDepletionManager oxygenDepletionManager,
            out Vector3 differentRoomPoint)
        {
            differentRoomPoint = Vector3.zero;
            if (!_useDifferentRoomObjectiveAfterLoot
                || !TryGetTrainingRoomZone(transform.position, out int currentRoomZone))
            {
                return false;
            }

            float minPathDistance = Mathf.Max(_differentRoomObjectiveMinPathDistance, _explorationMinDistance);
            float searchRadius = Mathf.Max(_explorationSearchRadius, minPathDistance + 1f);
            int sampleCount = Mathf.Max(_differentRoomCandidateSamples, 4);
            float bestScore = float.MinValue;
            bool found = false;

            for (int i = 0; i < sampleCount; i++)
            {
                Vector2 randomCircle = Random.insideUnitCircle.normalized * Random.Range(minPathDistance, searchRadius);
                Vector3 candidate = transform.position + new Vector3(randomCircle.x, 0f, randomCircle.y);
                if (!TrySampleObjectiveOnNavMesh(candidate, out Vector3 sampledPoint)
                    || !TryGetTrainingRoomZone(sampledPoint, out int candidateRoomZone)
                    || candidateRoomZone == currentRoomZone
                    || IsRestrictedObjectivePosition(oxygenDepletionManager, sampledPoint)
                    || !TryGetFullNavMeshPathDistance(transform.position, sampledPoint, out float pathDistance)
                    || pathDistance < minPathDistance)
                {
                    continue;
                }

                float visitedPenalty = HasVisitedRoomZone(candidateRoomZone)
                    ? _visitedRoomObjectivePenalty
                    : _unvisitedRoomObjectiveBonus;
                float recentPenalty = IsRecentTrainingRoomZone(candidateRoomZone)
                    ? _recentRoomObjectivePenalty
                    : 0f;
                float previousPenalty = _hasPreviousExplorationDestination
                                        && Vector3.Distance(_previousExplorationDestination, sampledPoint) < _previousExplorationAvoidRadius
                    ? -12f
                    : 0f;
                float idealPathDistance = (minPathDistance + searchRadius) * 0.5f;
                float distanceScore = pathDistance * 0.03f - Mathf.Abs(pathDistance - idealPathDistance) * 0.08f;
                float score = visitedPenalty + recentPenalty + previousPenalty + distanceScore + Random.Range(0f, 2f);
                if (score <= bestScore)
                {
                    continue;
                }

                bestScore = score;
                differentRoomPoint = sampledPoint;
                found = true;
            }

            return found;
        }

        private bool HasRealWeaponEquipped()
        {
            return !BotWorldObjectiveUtility.NeedsWeapon(_inventory);
        }

        private bool TrySampleObjectiveOnNavMesh(Vector3 objectivePosition, out Vector3 sampledPosition)
        {
            if (NavMesh.SamplePosition(objectivePosition, out NavMeshHit navMeshHit, _navMeshSampleDistance, NavMesh.AllAreas))
            {
                sampledPosition = navMeshHit.position;
                return true;
            }

            sampledPosition = Vector3.zero;
            return false;
        }

        private bool TryGetFullNavMeshPathDistance(Vector3 startPosition, Vector3 targetPosition, out float pathDistance)
        {
            pathDistance = 0f;
            if (!NavMesh.SamplePosition(startPosition, out NavMeshHit startHit, _navMeshSampleDistance, NavMesh.AllAreas)
                || !NavMesh.SamplePosition(targetPosition, out NavMeshHit targetHit, _navMeshSampleDistance, NavMesh.AllAreas))
            {
                return false;
            }

            NavMeshPath path = new();
            if (!NavMesh.CalculatePath(startHit.position, targetHit.position, NavMesh.AllAreas, path)
                || path.status != NavMeshPathStatus.PathComplete)
            {
                return false;
            }

            if (BotGameplayTrainingRuntimeOptions.UseSafeNavMeshStraightLineFallback)
            {
                pathDistance = Vector3.Distance(startHit.position, targetHit.position);
                return true;
            }

            Vector3[] corners = path.corners;
            if (corners.Length <= 1)
            {
                pathDistance = Vector3.Distance(startHit.position, targetHit.position);
                return true;
            }

            for (int i = 1; i < corners.Length; i++)
            {
                pathDistance += Vector3.Distance(corners[i - 1], corners[i]);
            }

            return true;
        }

        private static bool IsRestrictedObjectivePosition(OxygenDepletionManager oxygenDepletionManager, Vector3 position)
        {
            return oxygenDepletionManager != null
                   && oxygenDepletionManager.HasRuntimeZoneData()
                   && (oxygenDepletionManager.IsWorldPositionDepleted(position)
                       || oxygenDepletionManager.IsWorldPositionWarning(position));
        }

        private bool ShouldForceDifferentRoomTransitionFromSameRoomObjective(
            PlayerCombat visibleTarget,
            bool needsWeapon,
            bool needsSupplies)
        {
            if (!_useDifferentRoomObjectiveAfterLoot
                || visibleTarget != null
                || needsWeapon
                || needsSupplies
                || !HasRealWeaponEquipped()
                || IsMobDamageRetaliationActive()
                || !_hasWorldObjective
                || _worldObjectiveKind == BotWorldObjectiveKind.RoomTransition
                || _worldObjectiveKind == BotWorldObjectiveKind.Mob)
            {
                return false;
            }

            if (!TryGetTrainingRoomZone(transform.position, out int currentRoomZone)
                || !TryGetTrainingRoomZone(_worldObjectivePosition, out int objectiveRoomZone)
                || currentRoomZone != objectiveRoomZone)
            {
                return false;
            }

            // 유효한 목표가 같은 방 안에 계속 남아 있으면 방 패널티가 억제되어 동일 방 순환이 고착됩니다.
            // 실전 탐색에서는 무기가 있으면 같은 방의 사소한 목표보다 새 방 진입을 우선합니다.
            return _episodeDecisionCount > _sameRoomStayGraceDecisionCount;
        }

        private bool ShouldPrioritizeDifferentRoomTransition(bool needsWeapon, bool needsSupplies)
        {
            if (!_useDifferentRoomObjectiveAfterLoot || needsSupplies)
            {
                return false;
            }

            if (needsWeapon || !HasRealWeaponEquipped())
            {
                return false;
            }

            return HasOpenedLootBoxThisEpisode();
        }

        private bool HasOpenedLootOrEquippedRealWeapon()
        {
            return HasOpenedLootBoxThisEpisode() || HasRealWeaponEquipped();
        }

        private bool HasOpenedLootBoxThisEpisode()
        {
            return _episodeLootBoxOpenedCount > 0
                   || (_trackedLootBox != null && _trackedLootBoxWasAlive && !_trackedLootBox.IsAlive);
        }

        private void SetWorldObjective(BotWorldObjectiveKind kind, Component target, Vector3 position)
        {
            bool objectiveChanged = kind != _worldObjectiveKind
                                    || target != _worldObjectiveTarget
                                    || Vector3.Distance(position, _worldObjectivePosition) > _worldObjectivePathProgressDeadzone;

            _worldObjectiveKind = kind;
            _worldObjectiveTarget = target;
            _worldObjectivePosition = position;
            _hasWorldObjective = kind != BotWorldObjectiveKind.None;
            _hasWorldObjectiveStartRoomZone = kind == BotWorldObjectiveKind.RoomTransition
                                              && TryGetTrainingRoomZone(transform.position, out _worldObjectiveStartRoomZone);
            if (!_hasWorldObjectiveStartRoomZone)
            {
                _worldObjectiveStartRoomZone = -1;
            }

            if (kind == BotWorldObjectiveKind.LootBox && target is LootBox lootBox)
            {
                TrackLootBoxObjective(lootBox);
            }

            if (kind == BotWorldObjectiveKind.Mob && target is MobCombat mob)
            {
                TrackMobObjective(mob);
            }

            if (objectiveChanged)
            {
                ResetWorldObjectivePathProgressBaseline();
                if (_hasWorldObjective)
                {
                    float commitSeconds = Mathf.Max(_worldObjectiveCommitSeconds, 0f);
                    _worldObjectiveCommitUntilTime = Time.time + commitSeconds;
                    _worldObjectivePathRewardWarmupUntilTime = Time.time + Mathf.Max(_worldObjectivePathRewardWarmupSeconds, 0f);
                }
                else
                {
                    _worldObjectiveCommitUntilTime = 0f;
                    _worldObjectivePathRewardWarmupUntilTime = 0f;
                }
            }
        }

        private bool IsWorldObjectiveCommitLocked()
        {
            return _hasWorldObjective
                   && Time.time < _worldObjectiveCommitUntilTime
                   && IsCurrentWorldObjectiveValid();
        }

        private void ClearWorldObjective()
        {
            _worldObjectiveKind = BotWorldObjectiveKind.None;
            _worldObjectiveTarget = null;
            _worldObjectivePosition = Vector3.zero;
            _hasWorldObjective = false;
            _hasWorldObjectiveStartRoomZone = false;
            _worldObjectiveStartRoomZone = -1;
            _worldObjectiveCommitUntilTime = 0f;
            _worldObjectivePathRewardWarmupUntilTime = 0f;
            _mobDamageRetaliationUntilTime = 0f;
            ResetWorldObjectivePathProgressBaseline();
        }

        private void ResetEpisodeObjectiveState()
        {
            ClearWorldObjective();
            _nextWorldObjectiveRefreshTime = 0f;
            _worldObjectiveCommitUntilTime = 0f;
            _worldObjectivePathRewardWarmupUntilTime = 0f;
            _mobDamageRetaliationUntilTime = 0f;
            _lastWorldObjectiveStationaryRepathTime = float.NegativeInfinity;
            _previousExplorationDestination = Vector3.zero;
            _hasPreviousExplorationDestination = false;
        }

        private bool ShouldForceTrainingSupplyObjectiveAttack(
            BotWorldObjectiveKind objectiveKind,
            Component objectiveTarget,
            WeaponData weaponData,
            bool prioritizeSupplyObjective)
        {
            return prioritizeSupplyObjective
                   && objectiveKind == BotWorldObjectiveKind.LootBox
                   && objectiveTarget is LootBox lootBox
                   && lootBox.IsAlive
                   && weaponData != null;
        }

        private bool TryApplyLootBoxObjectiveOpenBridge(
            BotWorldObjectiveKind objectiveKind,
            Component objectiveTarget,
            WeaponData weaponData,
            Vector3 navigationTargetPosition,
            ref Vector3 moveDirection,
            ref Vector3 aimDirection,
            ref Vector3 aimWorldPoint,
            ref bool hasAimWorldPoint,
            ref bool aimHeld,
            ref bool fire,
            ref bool fireHeld,
            ref bool firePressed,
            ref bool reload)
        {
            if (objectiveKind != BotWorldObjectiveKind.LootBox
                || objectiveTarget is not LootBox lootBox
                || !lootBox.IsAlive
                || weaponData == null)
            {
                return false;
            }

            Vector3 objectiveAimPoint = BotWorldObjectiveUtility.GetAimPoint(objectiveTarget);
            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, objectiveTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = GetFlatDistanceToWorldPoint(objectiveAimPoint);
            }

            float attackStartDistance = Mathf.Max(GetWorldObjectiveAttackStartDistance(BotWorldObjectiveKind.LootBox, weaponData), 2.5f);
            if (surfaceDistance > attackStartDistance + 1f)
            {
                return false;
            }

            aimWorldPoint = objectiveAimPoint;
            hasAimWorldPoint = true;
            aimDirection = GetDirectionToWorldPoint(objectiveAimPoint, aimDirection);
            aimHeld = true;
            moveDirection = BuildWorldObjectiveApproachDirection(navigationTargetPosition, objectiveAimPoint, Vector3.zero);
            reload = false;

            bool opened = TryOpenTrainingLootBoxBridge(objectiveTarget, weaponData, requireNoRealWeapon: false);
            bool shouldFire = !opened;
            fire = shouldFire;
            fireHeld = ShouldHoldFireInput(weaponData, shouldFire);
            firePressed = ShouldPressFireInput(weaponData, shouldFire, false);
            if (shouldFire || opened)
            {
                ConsumeSemiAutoFireIntentBuffer();
                ConsumeFullAutoFireIntentBuffer();
            }

            _lastPolicyFireActionHeld = shouldFire;
            LogLootBoxAttackDebug(
                opened ? "LootBoxOpenBridgeOpened" : "LootBoxOpenBridgeAttackInput",
                objectiveTarget,
                weaponData,
                true,
                moveDirection,
                aimDirection,
                objectiveAimPoint);
            return true;
        }

        private bool TryOpenTrainingSupplyLootBoxBridge(Component objectiveTarget, WeaponData weaponData)
        {
            if (!_prioritizeLootBoxRecoveryOverVisibleTarget)
            {
                return false;
            }

            return TryOpenTrainingLootBoxBridge(objectiveTarget, weaponData, requireNoRealWeapon: true);
        }

        private bool TryOpenTrainingLootBoxBridge(Component objectiveTarget, WeaponData weaponData, bool requireNoRealWeapon)
        {
            if ((requireNoRealWeapon && HasRealWeaponEquipped())
                || objectiveTarget is not LootBox lootBox
                || !lootBox.IsAlive
                || weaponData == null
                || _ownCombat == null
                || !_ownCombat.IsServerInitialized)
            {
                return false;
            }

            Vector3 aimPoint = BotWorldObjectiveUtility.GetAimPoint(objectiveTarget);
            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, objectiveTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = GetFlatDistanceToWorldPoint(aimPoint);
            }

            float attackReach = Mathf.Max(GetWorldObjectiveAttackStartDistance(BotWorldObjectiveKind.LootBox, weaponData), 2.5f);
            if (surfaceDistance > attackReach + 0.75f)
            {
                return false;
            }

            // LootBox 앞에서 정책 fire edge나 투사체 판정이 빠져도 목표 전이가 멈추지 않도록 서버 권한으로 개방을 보장합니다.
            lootBox.TakeDamage(Mathf.Max(lootBox.ServerHealth, lootBox.MaxHealth), null, aimPoint);
            return !lootBox.IsAlive;
        }

        private bool ShouldForceTrainingMobObjectiveAttack(BotWorldObjectiveKind objectiveKind, Component objectiveTarget, WeaponData weaponData)
        {
            return ShouldForceTrainingMobObjectiveTargeting(objectiveKind, objectiveTarget)
                   && weaponData != null;
        }

        private bool ShouldForceTrainingMobObjectiveTargeting(BotWorldObjectiveKind objectiveKind, Component objectiveTarget)
        {
            if (objectiveKind != BotWorldObjectiveKind.Mob || objectiveTarget is not MobCombat mob || !mob.IsAlive)
            {
                return false;
            }

            return _prioritizeMobWorldObjective || IsMobDamageRetaliationActive();
        }

        private bool TryResolveWorldObjectiveFire(
            BotWorldObjectiveKind objectiveKind,
            Component objectiveTarget,
            WeaponData weaponData,
            out Vector3 aimPoint)
        {
            aimPoint = Vector3.zero;
            if (!CanAttackWorldObjective(objectiveKind, objectiveTarget)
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
                float flatDistance = GetFlatDistanceToWorldPoint(aimPoint);
                float attackReach = GetLootBoxAttackStartDistance(weaponData);
                if (flatDistance > attackReach)
                {
                    LogLootBoxAttackDebug(
                        $"RangeRejectMeleeFlat: Flat={flatDistance:F2}, Reach={attackReach:F2}",
                        objectiveTarget,
                        weaponData,
                        false,
                        Vector3.zero,
                        Vector3.zero,
                        aimPoint);
                    return false;
                }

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
                float attackReach = GetWorldObjectiveAttackReach(objectiveKind, weaponData);
                if (surfaceDistance > attackReach)
                {
                    LogLootBoxAttackDebug(
                        $"RangeRejectRanged: Surface={surfaceDistance:F2}, Reach={attackReach:F2}",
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

        private static bool CanAttackWorldObjective(BotWorldObjectiveKind objectiveKind, Component objectiveTarget)
        {
            if (objectiveKind == BotWorldObjectiveKind.LootBox)
            {
                return objectiveTarget is LootBox lootBox && lootBox.IsAlive;
            }

            if (objectiveKind == BotWorldObjectiveKind.Mob)
            {
                return objectiveTarget is MobCombat mob && mob.IsAlive;
            }

            return false;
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
            if (!_enableLootBoxAttackDebug)
            {
                return;
            }

            bool isCriticalPhase = phase.Contains("AttackInput");
            if (!isCriticalPhase && Time.time < _nextLootBoxAttackDebugTime)
            {
                return;
            }

            if (!isCriticalPhase)
            {
                _nextLootBoxAttackDebugTime = Time.time + _lootBoxAttackDebugInterval;
            }

            string targetName = objectiveTarget != null ? objectiveTarget.name : "null";
            float surfaceDistance = objectiveTarget != null
                ? BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, objectiveTarget)
                : -1f;
            Debug.Log(
                $"[BotLootBoxAttackDebug][ML] Phase={phase}, Result={result}, Bot={name}, Target={targetName}, " +
                $"Weapon={weaponData?.ItemID ?? "null"}, WeaponType={weaponData?.GetType().Name ?? "null"}, " +
                $"WeaponRange={(weaponData != null ? weaponData.Range : 0f):F2}, SurfaceDistance={surfaceDistance:F2}, " +
                $"Move={FormatVector(moveDirection)}, Aim={FormatVector(aimDirection)}, AimPoint={FormatVector(aimPoint)}, " +
                $"HasWorldObjective={_hasWorldObjective}, ObjectiveKind={_worldObjectiveKind}");
        }

        private Vector3 ApplyNavMeshSteering(
            Vector3 requestedMoveDirection,
            bool hasNavigationTarget,
            Vector3 navigationTargetPosition,
            bool useNavigationDirectionWhenIdle)
        {
            if (!_enableLegacyPolicyNavigationAssists || !_useNavMeshSteering || !hasNavigationTarget)
            {
                return requestedMoveDirection;
            }

            if (!TryGetNavMeshDirection(navigationTargetPosition, out Vector3 navigationDirection, out float navigationPathDistance))
            {
                return requestedMoveDirection;
            }

            if (requestedMoveDirection.sqrMagnitude <= 0.0001f)
            {
                return useNavigationDirectionWhenIdle ? navigationDirection : requestedMoveDirection;
            }

            if (useNavigationDirectionWhenIdle)
            {
                Vector3 rawRequestedDirection = requestedMoveDirection.normalized;
                float navigationAlignment = Vector3.Dot(rawRequestedDirection, navigationDirection);
                bool longWorldObjectiveNavigation = IsLongWorldObjectiveNavigation(navigationPathDistance);
                float requiredAlignment = longWorldObjectiveNavigation
                    ? _longWorldObjectiveNavRequiredAlignment
                    : _navMeshOppositeRejectAlignment;
                if (navigationAlignment < requiredAlignment)
                {
                    return navigationDirection;
                }

                float policyWeight = longWorldObjectiveNavigation
                    ? Mathf.Clamp01(_longWorldObjectivePolicyInputWeight)
                    : Mathf.Clamp01(_navMeshPolicyInputWeight);
                Vector3 guidedDirection = navigationDirection * (1f - policyWeight) + rawRequestedDirection * policyWeight;
                return guidedDirection.sqrMagnitude > 0.0001f ? guidedDirection.normalized : navigationDirection;
            }

            Vector3 directDirection = navigationTargetPosition - transform.position;
            directDirection.y = 0f;
            if (directDirection.sqrMagnitude <= 0.0001f)
            {
                directDirection = navigationDirection;
            }
            else
            {
                directDirection.Normalize();
            }

            Vector3 requestedDirection = requestedMoveDirection.normalized;
            float forwardAmount = Vector3.Dot(requestedDirection, directDirection);
            Vector3 directStrafeDirection = Vector3.Cross(Vector3.up, directDirection);
            if (directStrafeDirection.sqrMagnitude <= 0.0001f)
            {
                directStrafeDirection = Vector3.Cross(Vector3.up, navigationDirection);
            }

            directStrafeDirection.Normalize();
            float strafeAmount = Vector3.Dot(requestedDirection, directStrafeDirection);
            Vector3 navStrafeDirection = Vector3.Cross(Vector3.up, navigationDirection);
            if (navStrafeDirection.sqrMagnitude <= 0.0001f)
            {
                navStrafeDirection = directStrafeDirection;
            }
            else
            {
                navStrafeDirection.Normalize();
            }

            Vector3 assistedMoveDirection = Vector3.zero;
            if (forwardAmount > 0.1f)
            {
                assistedMoveDirection += navigationDirection * forwardAmount;
            }
            else if (forwardAmount < -0.35f)
            {
                assistedMoveDirection -= navigationDirection * Mathf.Abs(forwardAmount);
            }
            else
            {
                assistedMoveDirection += requestedDirection * 0.25f;
            }

            assistedMoveDirection += navStrafeDirection * strafeAmount * 0.75f;
            if (assistedMoveDirection.sqrMagnitude <= 0.0001f)
            {
                return requestedMoveDirection;
            }

            return assistedMoveDirection.normalized;
        }

        private bool IsLongWorldObjectiveNavigation(float navigationPathDistance)
        {
            return _hasWorldObjective
                   && IsPathProgressRewardObjective(_worldObjectiveKind)
                   && navigationPathDistance >= Mathf.Max(_longWorldObjectiveNavAssistDistance, 0f);
        }

        private bool TryGetNavMeshDirection(PlayerCombat targetCombat, out Vector3 direction, out float pathDistance)
        {
            direction = Vector3.zero;
            pathDistance = 0f;
            if (targetCombat == null)
            {
                return false;
            }

            return TryGetNavMeshDirection(targetCombat.transform.position, out direction, out pathDistance);
        }

        private bool TryGetNavMeshDirection(Vector3 targetPosition, out Vector3 direction, out float pathDistance)
        {
            direction = Vector3.zero;
            pathDistance = 0f;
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
                pathDistance = Vector3.Distance(startHit.position, resolvedTargetPosition);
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
            Vector3 previousCorner = startHit.position;
            bool hasSelectedNextCorner = false;
            Vector3[] corners = _navMeshPath.corners;
            for (int i = 1; i < corners.Length; i++)
            {
                pathDistance += Vector3.Distance(previousCorner, corners[i]);
                previousCorner = corners[i];

                if (hasSelectedNextCorner)
                {
                    continue;
                }

                Vector3 toCorner = corners[i] - transform.position;
                toCorner.y = 0f;
                if (toCorner.sqrMagnitude > 0.25f)
                {
                    nextCorner = corners[i];
                    hasSelectedNextCorner = true;
                }
            }

            if (corners.Length <= 1)
            {
                pathDistance = Vector3.Distance(startHit.position, resolvedTargetPosition);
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
            float sampleDistance = Mathf.Max(_navMeshSampleDistance, NAVMESH_ESCAPE_SAMPLE_DISTANCE);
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

                    float targetOffset = Vector3.Distance(candidateHit.position, targetPosition);
                    float pathDistance = CalculateNavMeshPathDistance(candidatePath, startPosition, candidateHit.position);
                    float score = targetOffset * 2f + pathDistance * 0.05f;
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

        private void ProbeLocalMapLimitDirection(Vector3 localDirection, out float clearance01, out float blocked)
        {
            Vector3 worldDirection = transform.TransformDirection(localDirection);
            ProbeMapLimitDirection(worldDirection, out clearance01, out bool isBlocked);
            blocked = isBlocked ? 1f : 0f;
        }

        private void ProbeLocalRestrictedZoneDirection(
            OxygenDepletionManager oxygenDepletionManager,
            Vector3 localDirection,
            out float depleted,
            out float warning)
        {
            depleted = 0f;
            warning = 0f;
            if (oxygenDepletionManager == null || !oxygenDepletionManager.HasRuntimeZoneData())
            {
                return;
            }

            Vector3 worldDirection = FlattenAndNormalize(transform.TransformDirection(localDirection), Vector3.zero);
            if (worldDirection.sqrMagnitude <= 0.0001f)
            {
                return;
            }

            Vector3 probePosition = transform.position + worldDirection * RESTRICTED_ZONE_PROBE_DISTANCE;
            if (oxygenDepletionManager.IsWorldPositionDepleted(probePosition))
            {
                depleted = 1f;
                return;
            }

            warning = oxygenDepletionManager.IsWorldPositionWarning(probePosition) ? 1f : 0f;
        }

        private bool ProbeMapLimitDirection(Vector3 worldDirection, out float clearance01, out bool blocked)
        {
            clearance01 = 1f;
            blocked = false;
            worldDirection = FlattenAndNormalize(worldDirection, Vector3.zero);
            if (worldDirection.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            float maxDistance = Mathf.Max(MAP_LIMIT_PROBE_DISTANCE, 0.1f);
            float nearestBlockedDistance = maxDistance;
            bool hasBlockedSample = false;

            if (NavMesh.SamplePosition(transform.position, out NavMeshHit startHit, _navMeshSampleDistance, NavMesh.AllAreas))
            {
                for (int i = 1; i <= 4; i++)
                {
                    float probeDistance = maxDistance * i / 4f;
                    Vector3 probePosition = startHit.position + worldDirection * probeDistance;
                    if (!NavMesh.SamplePosition(probePosition, out NavMeshHit probeHit, _navMeshSampleDistance, NavMesh.AllAreas)
                        || NavMesh.Raycast(startHit.position, probeHit.position, out _, NavMesh.AllAreas))
                    {
                        nearestBlockedDistance = Mathf.Min(nearestBlockedDistance, probeDistance);
                        hasBlockedSample = true;
                        break;
                    }
                }
            }
            else
            {
                nearestBlockedDistance = 0f;
                hasBlockedSample = true;
            }

            RaycastHit[] obstacleHits = Physics.SphereCastAll(
                transform.position + Vector3.up * MAP_LIMIT_PROBE_HEIGHT,
                MAP_LIMIT_PROBE_RADIUS,
                worldDirection,
                maxDistance,
                ResolveMapLimitMovementObstacleMask(),
                QueryTriggerInteraction.Ignore);
            if (obstacleHits != null && obstacleHits.Length > 0)
            {
                System.Array.Sort(obstacleHits, (a, b) => a.distance.CompareTo(b.distance));
                for (int i = 0; i < obstacleHits.Length; i++)
                {
                    Collider hitCollider = obstacleHits[i].collider;
                    if (hitCollider == null
                        || (_ownCombat != null && hitCollider.transform.IsChildOf(_ownCombat.transform)))
                    {
                        continue;
                    }

                    if (obstacleHits[i].distance <= 0.03f)
                    {
                        continue;
                    }

                    nearestBlockedDistance = Mathf.Min(nearestBlockedDistance, Mathf.Max(obstacleHits[i].distance, 0f));
                    hasBlockedSample = true;
                    break;
                }
            }

            clearance01 = Mathf.Clamp01(nearestBlockedDistance / maxDistance);
            blocked = hasBlockedSample && clearance01 < MAP_LIMIT_BLOCKED_CLEARANCE_THRESHOLD;
            return true;
        }

        private bool IsTargetVisibleByActualVision(PlayerCombat candidate)
        {
            if (candidate == null)
            {
                return false;
            }

            if (!_useActualVisionOnly && HasFallbackLineOfSight(candidate))
            {
                RememberVisibleTargetPosition(candidate);
                return true;
            }

            if (_visionSource == null)
            {
                _visionSource = GetComponent<VisionSource>();
            }

            if (_visionSource == null || !_visionSource.IsActive)
            {
                return false;
            }

            int teamMask = VisionTeamUtility.NormalizeTeamMask(_visionSource.RevealedTeamMask);
            Vector3 targetPoint = GetTargetObservationPoint(candidate);
            bool isVisible = VisionServerValidator.CanSourceSeePoint(_visionSource, targetPoint, teamMask);
            if (isVisible)
            {
                RememberVisibleTargetPosition(candidate);
            }

            return isVisible;
        }

        private void RememberVisibleTargetPosition(PlayerCombat candidate)
        {
            if (candidate == null)
            {
                return;
            }

            _lastKnownVisibleTargetPosition = candidate.transform.position;
            _lastKnownVisibleTargetTime = Time.time;
            _hasLastKnownVisibleTargetPosition = true;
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
                _trackedTargetVelocity = Vector3.zero;
                return;
            }

            Vector3 currentPosition = targetCombat.transform.position;
            float currentTime = Time.time;
            if (_trackedTargetCombat != targetCombat || _trackedTargetTime <= 0f)
            {
                _trackedTargetCombat = targetCombat;
                _trackedTargetPosition = currentPosition;
                _trackedTargetTime = currentTime;
                _trackedTargetVelocity = Vector3.zero;
                return;
            }

            float deltaTime = Mathf.Max(currentTime - _trackedTargetTime, 0.0001f);
            _trackedTargetVelocity = (currentPosition - _trackedTargetPosition) / deltaTime;
            _trackedTargetPosition = currentPosition;
            _trackedTargetTime = currentTime;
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

            if (_enableLegacyPolicyWorldObjectiveAssists
                && _prioritizeLootBoxRecoveryOverVisibleTarget
                && !_needsReplacementWeaponAfterAmmoDepletion
                && equippedWeaponItem != null
                && equippedWeaponItem.GetItemData() is WeaponData recoveredWeaponData
                && !_forceStartingWeaponRefresh)
            {
                // Stage02F에서는 시작 Rifle 고갈 뒤 LootBox에서 얻은 대체 무기를 그대로 사용해야 합니다.
                // 여기서 고정 시작 무기(Rifle)를 다시 강제하면 "대체 무기 회수 → Rifle 1/0 재지급 → 즉시 드랍" 루프가 됩니다.
                weaponData = recoveredWeaponData;
                return true;
            }

            if (_enableLegacyPolicyWorldObjectiveAssists
                && _prioritizeLootBoxRecoveryOverVisibleTarget
                && _needsReplacementWeaponAfterAmmoDepletion
                && equippedWeaponItem == null)
            {
                // Stage02F에서 빈 Rifle을 의도적으로 드랍한 뒤에는 고정 시작 무기를 자동 재지급하지 않습니다.
                // 자동 재지급이 켜져 있으면 "빈 총 드랍 → 시작 Rifle 재장착 → 다시 드랍" 루프가 되어
                // Hand로 LootBox를 여는 데모가 생성되지 않습니다.
                weaponData = _weapon.CurrentWeaponData;
                return weaponData != null;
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
            Debug.LogWarning($"[BotGameplayMlAgent] 시작 무기를 찾지 못해 실제 전투 학습을 건너뜁니다. FallbackItemID={_testGunItemId}, Random={_useRandomStartingWeapon}");
        }

        #endregion

        #region Reward / Episode

        private float ApplyCombatOnlyRewardMultiplier(float baseValue, float multiplier)
        {
            return _useCombatOnlyRewardTuning ? baseValue * Mathf.Max(multiplier, 0f) : baseValue;
        }

        private float CurrentDamageRewardScale => ApplyCombatOnlyRewardMultiplier(_damageRewardScale, _combatOnlyDamageRewardScaleMultiplier);

        private float CurrentTargetHitReward => ApplyCombatOnlyRewardMultiplier(_targetHitReward, _combatOnlyTargetHitRewardMultiplier);

        private float CurrentSelfDamagePenaltyScale => ApplyCombatOnlyRewardMultiplier(_selfDamagePenaltyScale, _combatOnlySelfDamagePenaltyMultiplier);

        private void ApplyRewardFeedback(
            PlayerCombat visibleTarget,
            bool wasTargetVisibleLastDecision,
            bool wasAimingLastDecision,
            BotCommandFrame issuedCommandFrame,
            WeaponData weaponData)
        {
            PlayerCombat rewardTarget = ResolveRewardTarget(visibleTarget);
            if (_ownCombat == null)
            {
                return;
            }

            if (!_ownCombat.IsAlive)
            {
                return;
            }

            TrackLearningDiagnostics(visibleTarget, issuedCommandFrame, weaponData);
            TrackDamageCreditContext(visibleTarget, issuedCommandFrame);

            float currentSelfHealth = _ownCombat.CurrentEffectiveHP;
            float selfDamage = Mathf.Max(_lastSelfEffectiveHealth - currentSelfHealth, 0f);
            if (selfDamage > 0f)
            {
                AddReward(-selfDamage * CurrentSelfDamagePenaltyScale);
                _episodeSelfDamageTotal += selfDamage;
                _lastSelfDamageTime = Time.time;
                TryRetaliateAgainstMobDamage(selfDamage);
            }

            float targetDamage = 0f;
            if (rewardTarget != null)
            {
                float currentTargetHealth = rewardTarget.CurrentEffectiveHP;
                float rawTargetDamage = Mathf.Max(_lastTargetEffectiveHealth - currentTargetHealth, 0f);
                if (rawTargetDamage > 0f && CanCreditTargetDamage(visibleTarget))
                {
                    targetDamage = rawTargetDamage;
                    float targetHitReward = CurrentTargetHitReward;
                    float damageRewardScale = CurrentDamageRewardScale;
                    if (weaponData is MeleeWeaponData)
                    {
                        targetHitReward *= MELEE_TARGET_HIT_REWARD_MULTIPLIER;
                        damageRewardScale *= MELEE_DAMAGE_REWARD_MULTIPLIER;
                    }

                    AddTrackedTargetHitReward(targetHitReward);
                    AddReward(targetDamage * damageRewardScale);
                    _episodeTargetDamageTotal += targetDamage;
                    ApplyMapConstraintDamageAnchorReward(visibleTarget, weaponData, targetDamage);
                }
            }

            RefreshRoomStayCombatState(visibleTarget, selfDamage, targetDamage);

            bool isCombatRewardContext = IsCombatRewardContext(
                visibleTarget,
                selfDamage,
                targetDamage,
                issuedCommandFrame);

            ApplyTargetDiscoveryReward(visibleTarget, wasTargetVisibleLastDecision, wasAimingLastDecision);
            ApplyTargetAimAlignmentReward(visibleTarget, issuedCommandFrame, weaponData);
            ApplyLastKnownTargetAimReward(visibleTarget, issuedCommandFrame, weaponData);
            ApplyLeadShotAimReward(visibleTarget, issuedCommandFrame, weaponData);
            ApplyFireOpportunityReward(visibleTarget, issuedCommandFrame, weaponData);
            Vector3 policyMoveDirectionForReward = GetPolicyMoveDirectionForReward(issuedCommandFrame.MoveDirection);
            ApplyMapLimitLearningReward(visibleTarget, issuedCommandFrame, weaponData, policyMoveDirectionForReward);
            ApplyMapConstraintSurvivalReward(
                visibleTarget,
                weaponData,
                policyMoveDirectionForReward,
                selfDamage,
                targetDamage);
            ApplyWeaponCombatDistanceReward(visibleTarget, issuedCommandFrame, weaponData, policyMoveDirectionForReward);
            ApplyPolicyAssistMovementLearningReward(visibleTarget, issuedCommandFrame, weaponData, policyMoveDirectionForReward);
            ApplyMoveReversalPenalty(visibleTarget, policyMoveDirectionForReward);
            ApplyDashUsageReward(visibleTarget, issuedCommandFrame, weaponData);
            ApplyStationarySearchPenalty(visibleTarget, issuedCommandFrame);
            ApplyTargetPathProgressReward(visibleTarget, rewardTarget, isCombatRewardContext);
            ApplyWorldObjectivePathProgressReward(visibleTarget, issuedCommandFrame, isCombatRewardContext);
            ApplyLootBoxReward(issuedCommandFrame);
            ApplyMobObjectiveReward();
            ApplySupplyAcquisitionReward(issuedCommandFrame, weaponData);
            ApplyWeaponPickupReward();
            ApplyArmorPickupReward();
            ApplyTrainingCardReward();
            ApplyPolicySkillRequestReward(visibleTarget, issuedCommandFrame, weaponData);
            ApplyMeleeSkillReward(visibleTarget, issuedCommandFrame, weaponData);
            ApplyRoomTransitionReward(visibleTarget, issuedCommandFrame);
            ApplyRestrictedZoneReward(policyMoveDirectionForReward);

            if (ShouldApplyUnproductiveAimPenalty(visibleTarget, issuedCommandFrame, weaponData))
            {
                AddReward(_unproductiveAimPenaltyPerDecision);
            }

            if (rewardTarget != null)
            {
                if (!rewardTarget.IsAlive)
                {
                    RefreshRewardBaselines();
                    return;
                }

                if (rewardTarget == visibleTarget)
                {
                    AddTrackedVisibleTargetReward(_visibleTargetRewardPerDecision);
                }
            }
            else
            {
                AddReward(_idlePenaltyPerDecision);
            }

            _lastSelfEffectiveHealth = _ownCombat.CurrentEffectiveHP;
            _lastTargetEffectiveHealth = rewardTarget != null ? rewardTarget.CurrentEffectiveHP : 0f;
        }

        private void TrackDamageCreditContext(PlayerCombat visibleTarget, BotCommandFrame issuedCommandFrame)
        {
            if (visibleTarget != null)
            {
                _lastTargetVisibleUnscaledTime = Time.unscaledTime;
            }

            if (issuedCommandFrame.FirePressed
                || issuedCommandFrame.FireHeld
                || issuedCommandFrame.SkillPressed
                || issuedCommandFrame.SkillHeld
                || _lastPolicySuppressedFireRequest)
            {
                _lastOffensiveActionUnscaledTime = Time.unscaledTime;
            }
        }

        private bool CanCreditTargetDamage(PlayerCombat visibleTarget)
        {
            if (visibleTarget != null)
            {
                return true;
            }

            float now = Time.unscaledTime;
            float creditWindow = Mathf.Max(_targetDamageCreditWindowSeconds, 0.1f);
            bool recentlySawTarget = now - _lastTargetVisibleUnscaledTime <= creditWindow;
            bool recentlyAttacked = now - _lastOffensiveActionUnscaledTime <= creditWindow;
            return recentlySawTarget && recentlyAttacked;
        }

        private void ApplyTargetDiscoveryReward(
            PlayerCombat visibleTarget,
            bool wasTargetVisibleLastDecision,
            bool wasAimingLastDecision)
        {
            if (visibleTarget == null || wasTargetVisibleLastDecision)
            {
                return;
            }

            bool isRediscovery = _hasDiscoveredTargetThisEpisode;
            if (isRediscovery && !CanApplyTargetRediscoveryReward())
            {
                return;
            }

            float discoveryReward = isRediscovery ? _targetRediscoveryReward : _targetFirstDiscoveryReward;

            AddTrackedDiscoveryReward(discoveryReward);
            _episodeTargetDiscoveryCount++;
            if (isRediscovery)
            {
                _episodeTargetRediscoveryRewardCount++;
            }

            _hasDiscoveredTargetThisEpisode = true;
            _lastTargetDiscoveryRewardTime = Time.time;

            if (wasAimingLastDecision)
            {
                AddTrackedDiscoveryReward(_aimDiscoveryReward);
            }
        }

        private bool CanApplyTargetRediscoveryReward()
        {
            if (_maxTargetRediscoveryRewardsPerEpisode <= 0
                || _episodeTargetRediscoveryRewardCount >= _maxTargetRediscoveryRewardsPerEpisode)
            {
                return false;
            }

            return _targetRediscoveryRewardCooldownSeconds <= 0f
                   || Time.time - _lastTargetDiscoveryRewardTime >= _targetRediscoveryRewardCooldownSeconds;
        }

        private bool ShouldApplyUnproductiveAimPenalty(
            PlayerCombat visibleTarget,
            BotCommandFrame issuedCommandFrame,
            WeaponData weaponData)
        {
            if (Mathf.Approximately(_unproductiveAimPenaltyPerDecision, 0f)
                || visibleTarget != null
                || !issuedCommandFrame.AimHeld
                || !IsRangedWeaponWithAimAdvantage(weaponData))
            {
                return false;
            }

            if (TryGetRecentLastKnownTargetPosition(out _)
                && (_enableLegacyPolicyWorldObjectiveAssists
                    || !ShouldSuppressVisibleTargetCombatRewardForObjective(issuedCommandFrame, weaponData)))
            {
                return false;
            }

            if (_hasWorldObjective || issuedCommandFrame.MoveDirection.sqrMagnitude > 0.01f)
            {
                return false;
            }

            return true;
        }

        private void ApplyTargetAimAlignmentReward(
            PlayerCombat visibleTarget,
            BotCommandFrame issuedCommandFrame,
            WeaponData weaponData)
        {
            if (!_rewardTargetAimAlignment
                || visibleTarget == null
                || ShouldSuppressVisibleTargetCombatRewardForObjective(issuedCommandFrame, weaponData)
                || !TryGetLastPolicyAimDirection(out Vector3 aimDirection))
            {
                return;
            }

            bool fireRequested = issuedCommandFrame.FirePressed || issuedCommandFrame.FireHeld;
            if (!issuedCommandFrame.AimHeld && !fireRequested)
            {
                return;
            }

            if (!_rewardDirectTargetAimDuringLeadShot
                && weaponData is GunData gunData
                && ShouldUseLeadShotAsPrimaryAim(visibleTarget, gunData, out _))
            {
                return;
            }

            Vector3 directDirection = GetDirectionToTarget(visibleTarget);
            float alignment = Vector3.Dot(aimDirection, directDirection);
            if (alignment >= _targetAimRewardAlignment)
            {
                float normalizedAlignment = Mathf.InverseLerp(_targetAimRewardAlignment, 1f, alignment);
                float reward = ApplyCombatOnlyRewardMultiplier(_targetAimRewardPerDecision, _combatOnlyAimRewardMultiplier)
                               * normalizedAlignment;
                if (fireRequested)
                {
                    reward += ApplyCombatOnlyRewardMultiplier(_targetAimFireReward, _combatOnlyAimRewardMultiplier);
                }

                AddTrackedTargetAimReward(reward);
                return;
            }

            if (alignment <= _poorTargetAimPenaltyAlignment)
            {
                float penalty = fireRequested ? _poorTargetAimFirePenalty : _poorTargetAimPenaltyPerDecision;
                AddTrackedTargetAimPenalty(ApplyCombatOnlyRewardMultiplier(penalty, _combatOnlyNoFirePenaltyMultiplier));
            }
        }

        private void ApplyLastKnownTargetAimReward(
            PlayerCombat visibleTarget,
            BotCommandFrame issuedCommandFrame,
            WeaponData weaponData)
        {
            if (!_rewardLastKnownTargetAimAlignment
                || visibleTarget != null
                || ShouldSuppressVisibleTargetCombatRewardForObjective(issuedCommandFrame, weaponData)
                || !TryGetLastPolicyAimDirection(out Vector3 aimDirection)
                || !TryResolveLastKnownTargetAimDirection(out Vector3 lastKnownDirection, out float ageSeconds))
            {
                return;
            }

            bool fireRequested = issuedCommandFrame.FirePressed || issuedCommandFrame.FireHeld;
            bool aimRequested = issuedCommandFrame.AimHeld || fireRequested;
            float alignment = Vector3.Dot(aimDirection, lastKnownDirection);
            _episodeLastKnownTargetAimSampleCount++;
            _episodeLastKnownTargetAimAlignmentTotal += alignment;

            if (!aimRequested || ageSeconds < _lastKnownTargetAimGraceSeconds)
            {
                return;
            }

            if (alignment >= _lastKnownTargetAimRewardAlignment)
            {
                float normalizedAlignment = Mathf.InverseLerp(_lastKnownTargetAimRewardAlignment, 1f, alignment);
                AddTrackedLastKnownTargetAimReward(_lastKnownTargetAimRewardPerDecision * normalizedAlignment);
                return;
            }

            if (alignment <= _lastKnownTargetAimPenaltyAlignment)
            {
                AddTrackedLastKnownTargetAimPenalty(_lastKnownTargetAimPenaltyPerDecision);
            }
        }

        private void ApplyLeadShotAimReward(
            PlayerCombat visibleTarget,
            BotCommandFrame issuedCommandFrame,
            WeaponData weaponData)
        {
            if (!_rewardLeadShotAim
                || visibleTarget == null
                || weaponData is not GunData gunData
                || ShouldSuppressVisibleTargetCombatRewardForObjective(issuedCommandFrame, weaponData)
                || !issuedCommandFrame.AimHeld
                || !TryGetLastPolicyAimDirection(out Vector3 aimDirection)
                || !ShouldUseLeadShotAsPrimaryAim(visibleTarget, gunData, out Vector3 leadDirection))
            {
                return;
            }

            float alignment = Vector3.Dot(aimDirection, leadDirection);
            bool fireRequested = issuedCommandFrame.FirePressed || issuedCommandFrame.FireHeld;
            if (alignment >= _leadShotRewardAlignment)
            {
                float normalizedAlignment = Mathf.InverseLerp(_leadShotRewardAlignment, 1f, alignment);
                float reward = ApplyCombatOnlyRewardMultiplier(_leadShotAimRewardPerDecision, _combatOnlyAimRewardMultiplier)
                               * normalizedAlignment;
                if (fireRequested)
                {
                    reward += ApplyCombatOnlyRewardMultiplier(_leadShotFireReward, _combatOnlyAimRewardMultiplier);
                }

                AddTrackedLeadShotAimReward(reward);
                return;
            }

            if (alignment <= _poorLeadShotPenaltyAlignment)
            {
                float penalty = fireRequested ? _poorLeadShotFirePenalty : _poorLeadShotAimPenaltyPerDecision;
                AddTrackedLeadShotAimReward(ApplyCombatOnlyRewardMultiplier(penalty, _combatOnlyNoFirePenaltyMultiplier));
            }
        }

        private void ApplyFireOpportunityReward(
            PlayerCombat visibleTarget,
            BotCommandFrame issuedCommandFrame,
            WeaponData weaponData)
        {
            if (!_rewardFireOpportunity
                || visibleTarget == null
                || weaponData == null
                || ShouldSuppressVisibleTargetCombatRewardForObjective(issuedCommandFrame, weaponData)
                || !TryGetLastPolicyAimDirection(out Vector3 aimDirection))
            {
                return;
            }

            bool fireRequested = _lastRawPolicyFireRequest || _lastPolicySuppressedFireRequest;
            if (fireRequested)
            {
                _episodeFireRequestCount++;
            }

            if (!IsWeaponReadyForTargetFire(weaponData, visibleTarget))
            {
                if (fireRequested)
                {
                    TryResolveFireReadiness(
                        weaponData,
                        visibleTarget,
                        out FireReadinessBlockReason blockReason,
                        out _,
                        out _);
                    if (_lastPolicySuppressedFireRequest)
                    {
                        blockReason = _lastPolicySuppressedFireBlockReason;
                    }

                    if (blockReason == FireReadinessBlockReason.Reloading)
                    {
                        AddTrackedReloadFirePenalty(_reloadFireRequestPenalty);
                    }
                    else if (!IsExpectedCooldownFireHold(weaponData, issuedCommandFrame, blockReason))
                    {
                        AddTrackedInvalidFirePenalty(_invalidFireRequestPenalty);
                    }
                }

                return;
            }

            float alignment = ResolveFireOpportunityAlignment(visibleTarget, weaponData, aimDirection);
            bool isMeleeWeapon = weaponData is MeleeWeaponData;
            if (alignment >= _fireOpportunityAlignment)
            {
                if (fireRequested)
                {
                    float reward = ApplyCombatOnlyRewardMultiplier(_alignedFireOpportunityReward, _combatOnlyFireRewardMultiplier);
                    if (isMeleeWeapon)
                    {
                        reward *= MELEE_ALIGNED_FIRE_REWARD_MULTIPLIER;
                    }

                    AddTrackedAlignedFireReward(reward);
                    ApplyMapConstraintReadyFireAnchorReward(weaponData);
                }
                else
                {
                    float penalty = ApplyCombatOnlyRewardMultiplier(_alignedNoFireOpportunityPenalty, _combatOnlyNoFirePenaltyMultiplier);
                    if (isMeleeWeapon)
                    {
                        penalty *= MELEE_NO_FIRE_PENALTY_MULTIPLIER;
                    }

                    AddTrackedAlignedNoFirePenalty(penalty);
                }

                return;
            }

            if (!fireRequested)
            {
                if (alignment >= _poorFireOpportunityAlignment)
                {
                    float penalty = ApplyCombatOnlyRewardMultiplier(
                        _combatReadyNoFirePressurePenalty,
                        _combatOnlyNoFirePenaltyMultiplier);
                    if (isMeleeWeapon)
                    {
                        penalty *= MELEE_NO_FIRE_PENALTY_MULTIPLIER;
                    }

                    AddTrackedAlignedNoFirePenalty(penalty);
                }
                else
                {
                    float penalty = ApplyCombatOnlyRewardMultiplier(
                        _combatReadyBadAimNoFirePressurePenalty,
                        _combatOnlyNoFirePenaltyMultiplier);
                    if (isMeleeWeapon)
                    {
                        penalty *= MELEE_NO_FIRE_PENALTY_MULTIPLIER;
                    }

                    AddTrackedAlignedNoFirePenalty(penalty);
                }

                return;
            }

            if (fireRequested && alignment <= _poorFireOpportunityAlignment)
            {
                float penalty = ApplyCombatOnlyRewardMultiplier(_poorFireOpportunityPenalty, _combatOnlyNoFirePenaltyMultiplier);
                if (isMeleeWeapon)
                {
                    penalty *= MELEE_POOR_FIRE_PENALTY_MULTIPLIER;
                }

                AddTrackedPoorFirePenalty(penalty);
            }
        }

        private void ApplyMapConstraintDamageAnchorReward(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            float targetDamage)
        {
            if (!_rewardMapConstraintCombatMovement
                || visibleTarget == null
                || weaponData == null
                || weaponData is MeleeWeaponData
                || targetDamage <= 0f)
            {
                return;
            }

            // 혼합 커리큘럼에서 Stage07 루팅 보상이 Stage13의 핵심 전투 성과를 덮어쓰지 않도록,
            // 실제 피해가 발생한 틱에는 별도 anchor를 걸어 맵 제약 전투의 공격성을 보존합니다.
            float requestedReward = MAP_CONSTRAINT_HIT_ANCHOR_REWARD
                                    + targetDamage * MAP_CONSTRAINT_DAMAGE_ANCHOR_REWARD_SCALE;
            AddMapConstraintDamageAnchorReward(requestedReward);
        }

        private void ApplyMapConstraintReadyFireAnchorReward(WeaponData weaponData)
        {
            if (!_rewardMapConstraintCombatMovement
                || weaponData == null
                || weaponData is MeleeWeaponData)
            {
                return;
            }

            // 사거리·쿨다운·사격선·조준이 모두 맞는 순간 실제 발사한 선택을 보존해,
            // 혼합 학습 후 Stage13 damage가 떨어지는 회귀를 억제합니다.
            AddMapConstraintFireAnchorReward(MAP_CONSTRAINT_READY_FIRE_ANCHOR_REWARD);
        }

        private bool TryGetLastPolicyAimDirection(out Vector3 aimDirection)
        {
            aimDirection = Vector3.zero;
            if (!_hasLastPolicyCombatAimDirection)
            {
                return false;
            }

            aimDirection = FlattenAndNormalize(_lastPolicyCombatAimDirection, Vector3.zero);
            return aimDirection.sqrMagnitude > 0.0001f;
        }

        private bool ShouldUseLeadShotAsPrimaryAim(PlayerCombat visibleTarget, GunData gunData, out Vector3 leadDirection)
        {
            leadDirection = Vector3.zero;
            if (visibleTarget == null
                || gunData == null
                || gunData.UseBallisticTrajectory
                || IsShotgunLike(gunData)
                || !TryComputeLeadShotDirection(visibleTarget, gunData, out leadDirection, out _, out _))
            {
                return false;
            }

            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, visibleTarget.transform.position);
            }

            float directAimDistance = Mathf.Max(3f, GetPreferredCombatDistance(gunData) * 0.35f);
            return surfaceDistance > directAimDistance;
        }

        private float ResolveFireOpportunityAlignment(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 aimDirection)
        {
            if (weaponData is GunData gunData && ShouldUseLeadShotAsPrimaryAim(visibleTarget, gunData, out Vector3 leadDirection))
            {
                return Vector3.Dot(aimDirection, leadDirection);
            }

            return Vector3.Dot(aimDirection, GetDirectionToTarget(visibleTarget));
        }

        private bool IsWeaponReadyForTargetFire(WeaponData weaponData, PlayerCombat visibleTarget)
        {
            return TryResolveFireReadiness(weaponData, visibleTarget, out _, out _, out _);
        }

        private bool ShouldRequestHeuristicCombatFireIntent(WeaponData weaponData, PlayerCombat visibleTarget)
        {
            if (_weapon == null || weaponData == null || visibleTarget == null || _weapon.IsReloading.Value)
            {
                return false;
            }

            if (weaponData is GunData && !_weapon.IsInfiniteAmmoEnabled && _weapon.CurrentAmmo.Value <= 0)
            {
                return false;
            }

            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, visibleTarget.transform.position);
            }

            float rangePadding = weaponData is MeleeWeaponData ? 0.5f : 0.25f;
            if (surfaceDistance > GetFireRange(weaponData) + rangePadding)
            {
                return false;
            }

            return HasProjectileLineOfFireToTarget(weaponData, visibleTarget);
        }

        private bool IsTargetFireLineBlocked(WeaponData weaponData, PlayerCombat visibleTarget)
        {
            return !TryResolveFireReadiness(
                       weaponData,
                       visibleTarget,
                       out FireReadinessBlockReason blockReason,
                       out _,
                       out _)
                   && blockReason == FireReadinessBlockReason.LineOfSightBlocked;
        }

        private bool IsRangedTargetTooCloseForForcedRetreat(WeaponData weaponData, PlayerCombat visibleTarget)
        {
            if (weaponData == null || weaponData is MeleeWeaponData || visibleTarget == null)
            {
                return false;
            }

            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, visibleTarget.transform.position);
            }

            GetPreferredCombatDistanceBand(weaponData, out float minDistance, out _);
            float forcedRetreatDistance = Mathf.Max(minDistance, RANGED_FORCED_RETREAT_ASSIST_DISTANCE);
            return surfaceDistance < forcedRetreatDistance;
        }

        private bool HasProjectileLineOfFireToTarget(WeaponData weaponData, PlayerCombat visibleTarget)
        {
            if (visibleTarget == null)
            {
                return false;
            }

            return HasProjectileLineOfFireFromPosition(weaponData, visibleTarget, transform.position);
        }

        private bool HasProjectileLineOfFireFromPosition(WeaponData weaponData, PlayerCombat visibleTarget, Vector3 sourcePosition)
        {
            if (visibleTarget == null)
            {
                return false;
            }

            return HasProjectileLineOfFireToComponent(weaponData, visibleTarget, GetTargetObservationPoint(visibleTarget), sourcePosition);
        }

        private bool HasProjectileLineOfFireToComponent(WeaponData weaponData, Component targetComponent, Vector3 targetPoint)
        {
            return HasProjectileLineOfFireToComponent(weaponData, targetComponent, targetPoint, transform.position);
        }

        private bool HasProjectileLineOfFireToComponent(
            WeaponData weaponData,
            Component targetComponent,
            Vector3 targetPoint,
            Vector3 sourcePosition)
        {
            if (targetComponent == null)
            {
                return false;
            }

            Vector3 baseOrigin = sourcePosition + Vector3.up * PROJECTILE_LINE_OF_FIRE_HEIGHT;
            bool useLinearProjectileProbe = weaponData is GunData { UseBallisticTrajectory: false };
            if (useLinearProjectileProbe)
            {
                targetPoint.y = baseOrigin.y;
            }

            Vector3 flatAimDirection = targetPoint - baseOrigin;
            flatAimDirection.y = 0f;
            if (flatAimDirection.sqrMagnitude <= 0.0001f)
            {
                flatAimDirection = transform.forward;
                flatAimDirection.y = 0f;
            }

            flatAimDirection = flatAimDirection.sqrMagnitude > 0.0001f ? flatAimDirection.normalized : Vector3.forward;
            Vector3 origin = useLinearProjectileProbe
                ? baseOrigin + flatAimDirection * PROJECTILE_LINE_OF_FIRE_SPAWN_DISTANCE
                : baseOrigin;
            Vector3 direction = targetPoint - origin;
            float distance = direction.magnitude;
            if (distance <= 0.001f)
            {
                return true;
            }

            int blockMask = ResolveProjectileLineOfFireMask(weaponData);
            if (blockMask == 0)
            {
                return true;
            }

            Vector3 normalizedDirection = direction / distance;
            if (HasBlockingProjectileHit(origin, normalizedDirection, distance, blockMask, targetComponent))
            {
                return false;
            }

            Vector3 lowCoverOrigin = origin + Vector3.down * PROJECTILE_LOW_COVER_PROBE_OFFSET;
            if (useLinearProjectileProbe
                && HasBlockingProjectileHit(lowCoverOrigin, normalizedDirection, distance, blockMask, targetComponent))
            {
                return false;
            }

            return true;
        }

        private bool HasBlockingProjectileHit(
            Vector3 origin,
            Vector3 direction,
            float distance,
            int blockMask,
            Component targetComponent)
        {
            RaycastHit[] hits = Physics.SphereCastAll(
                origin,
                PROJECTILE_LINE_OF_FIRE_RADIUS,
                direction,
                distance,
                blockMask,
                QueryTriggerInteraction.Ignore);
            if (hits == null || hits.Length == 0)
            {
                return false;
            }

            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                Collider hitCollider = hits[i].collider;
                if (hitCollider == null
                    || (_ownCombat != null && hitCollider.transform.IsChildOf(_ownCombat.transform))
                    || hitCollider.transform.IsChildOf(targetComponent.transform))
                {
                    continue;
                }

                return true;
            }

            return false;
        }

        private static int ResolveProjectileLineOfFireMask(WeaponData weaponData)
        {
            int fallbackMask = LayerMask.GetMask("Wall", "MapObject", "LootBox", "Ground");
            if (weaponData is GunData gunData)
            {
                int weaponMask = gunData.UseBallisticTrajectory
                    ? gunData.BallisticCollisionLayers.value
                    : gunData.HitLayers.value;
                return weaponMask | fallbackMask;
            }

            return fallbackMask;
        }

        private static int ResolveMapLimitObstacleMask()
        {
            return LayerMask.GetMask("Wall", "MapObject", "LootBox");
        }

        private static int ResolveMapLimitMovementObstacleMask()
        {
            return LayerMask.GetMask("Wall", "MapObject");
        }

        private bool TryResolveFireReadiness(
            WeaponData weaponData,
            PlayerCombat visibleTarget,
            out FireReadinessBlockReason blockReason,
            out float surfaceDistance,
            out float allowedRange)
        {
            blockReason = FireReadinessBlockReason.None;
            surfaceDistance = -1f;
            allowedRange = 0f;

            if (_weapon == null || weaponData == null || visibleTarget == null)
            {
                blockReason = FireReadinessBlockReason.MissingContext;
                return false;
            }

            if (_weapon.IsReloading.Value)
            {
                blockReason = FireReadinessBlockReason.Reloading;
                return false;
            }

            if (_weapon.AttackCooldownRemainingTime > 0.03f)
            {
                blockReason = FireReadinessBlockReason.Cooldown;
                return false;
            }

            if (weaponData is GunData && !_weapon.IsInfiniteAmmoEnabled && _weapon.CurrentAmmo.Value <= 0)
            {
                blockReason = FireReadinessBlockReason.NoAmmo;
                return false;
            }

            surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, visibleTarget.transform.position);
            }

            float rangePadding = weaponData is MeleeWeaponData ? 0.5f : 0.25f;
            allowedRange = GetFireRange(weaponData) + rangePadding;
            if (surfaceDistance > allowedRange)
            {
                blockReason = FireReadinessBlockReason.OutOfRange;
                return false;
            }

            if (!HasProjectileLineOfFireToTarget(weaponData, visibleTarget))
            {
                blockReason = FireReadinessBlockReason.LineOfSightBlocked;
                return false;
            }

            return true;
        }

        private static bool IsExpectedCooldownFireHold(
            WeaponData weaponData,
            BotCommandFrame issuedCommandFrame,
            FireReadinessBlockReason blockReason)
        {
            return blockReason == FireReadinessBlockReason.Cooldown
                   && weaponData != null
                   && (issuedCommandFrame.FireHeld || issuedCommandFrame.FirePressed);
        }

        private Vector3 GetPolicyMoveDirectionForReward(Vector3 fallbackMoveDirection)
        {
            if (_useLogicMovementOverride)
            {
                return fallbackMoveDirection;
            }

            return _hasLastPolicyMoveDirectionForReward ? _lastPolicyMoveDirectionForReward : fallbackMoveDirection;
        }

        private void ApplyMapLimitLearningReward(
            PlayerCombat visibleTarget,
            BotCommandFrame issuedCommandFrame,
            WeaponData weaponData,
            Vector3 policyMoveDirection)
        {
            policyMoveDirection.y = 0f;
            if (policyMoveDirection.sqrMagnitude > 0.0025f
                && ProbeMapLimitDirection(policyMoveDirection, out float moveClearance01, out bool moveBlocked))
            {
                if (moveBlocked && moveClearance01 <= MAP_LIMIT_UNSAFE_MOVE_CLEARANCE_THRESHOLD)
                {
                    if (ShouldSuppressMeleeContactMapLimitDiagnostics(visibleTarget, weaponData, policyMoveDirection))
                    {
                        _hasRecentMapLimitBlockedMoveDirection = false;
                        _recentMapLimitBlockedMoveDirection = Vector3.zero;
                    }
                    else
                    {
                        // 맵 제한은 입력을 강제로 꺾지 않고, 막힌 방향을 직접 선택한 정책 행동에 즉시 피드백합니다.
                        // 정체까지 발생한 경우에는 추가 패널티를 더해 벽/오브젝트 앞 왕복 고착을 더 빨리 버리게 합니다.
                        AddTrackedMapLimitPenalty(MAP_LIMIT_BLOCKED_MOVE_PENALTY * (1f - moveClearance01));
                        if (HasRecentMovementStalled())
                        {
                            AddTrackedMapLimitPenalty(MAP_LIMIT_STALLED_BLOCKED_MOVE_PENALTY * (1f - moveClearance01));
                        }

                        _episodeMapLimitBlockedMoveCount++;
                        _hasRecentMapLimitBlockedMoveDirection = true;
                        _recentMapLimitBlockedMoveDirection = policyMoveDirection.normalized;
                    }
                }
                else if (!moveBlocked && moveClearance01 >= MAP_LIMIT_OPEN_MOVE_CLEARANCE_THRESHOLD)
                {
                    AddTrackedMapLimitReward(MAP_LIMIT_OPEN_MOVE_REWARD * moveClearance01);
                    _hasRecentMapLimitBlockedMoveDirection = false;
                    _recentMapLimitBlockedMoveDirection = Vector3.zero;
                }
            }

            Vector3 finalMoveDirection = issuedCommandFrame.MoveDirection;
            finalMoveDirection.y = 0f;
            if (finalMoveDirection.sqrMagnitude > 0.0025f
                && ProbeMapLimitDirection(finalMoveDirection, out float finalMoveClearance01, out bool finalMoveBlocked)
                && finalMoveBlocked
                && finalMoveClearance01 <= MAP_LIMIT_UNSAFE_MOVE_CLEARANCE_THRESHOLD)
            {
                if (ShouldSuppressMeleeContactMapLimitDiagnostics(visibleTarget, weaponData, finalMoveDirection))
                {
                    _hasRecentMapLimitBlockedMoveDirection = false;
                    _recentMapLimitBlockedMoveDirection = Vector3.zero;
                }
                else
                {
                    _episodeMapLimitFinalBlockedMoveCount++;
                    _hasRecentMapLimitBlockedMoveDirection = true;
                    _recentMapLimitBlockedMoveDirection = finalMoveDirection.normalized;
                }
            }

            ApplyMapLimitPhysicalStalledMovePenalty(visibleTarget, weaponData, policyMoveDirection);
            ApplyMapConstraintCombatMovementReward(visibleTarget, weaponData, policyMoveDirection);

            bool fireRequested = issuedCommandFrame.FirePressed
                                 || issuedCommandFrame.FireHeld;
            if (visibleTarget == null
                || weaponData == null
                || weaponData is MeleeWeaponData)
            {
                return;
            }

            bool projectileLineClear = HasProjectileLineOfFireToTarget(weaponData, visibleTarget);
            if (!projectileLineClear)
            {
                if (TryEvaluatePolicyLineOfFireReposition(
                        weaponData,
                        visibleTarget,
                        policyMoveDirection,
                        out bool improvesLineOfFire))
                {
                    if (improvesLineOfFire)
                    {
                        float beforeReward = _episodeMapLimitRewardTotal;
                        AddTrackedMapLimitReward(MAP_LIMIT_LINE_OF_FIRE_REPOSITION_REWARD);
                        float appliedReward = _episodeMapLimitRewardTotal - beforeReward;
                        if (appliedReward > 0f)
                        {
                            _episodeMapLimitLineOfFireRepositionCount++;
                            _episodeMapLimitLineOfFireRepositionRewardTotal += appliedReward;
                        }
                    }
                    else if (fireRequested)
                    {
                        float beforePenalty = _episodeMapLimitPenaltyTotal;
                        AddTrackedMapLimitPenalty(MAP_LIMIT_LINE_OF_FIRE_REPOSITION_PENALTY);
                        _episodeMapLimitLineOfFireRepositionPenaltyTotal += _episodeMapLimitPenaltyTotal - beforePenalty;
                    }
                }

                if (fireRequested)
                {
                    AddTrackedMapLimitPenalty(MAP_LIMIT_BLOCKED_FIRE_PENALTY);
                    _episodeMapLimitBlockedFireCount++;
                    return;
                }

                // 시야에는 보이지만 투사체가 벽/낮은 오브젝트에 막히는 경우, 발사 보류 자체도 학습 신호로 보상합니다.
                // 실제 우회 방향은 위의 로컬 맵 제한 관측과 이동 보상/패널티가 담당합니다.
                AddTrackedMapLimitReward(MAP_LIMIT_BLOCKED_FIRE_HOLD_REWARD);
                return;
            }

            if (fireRequested)
            {
                AddTrackedMapLimitReward(MAP_LIMIT_CLEAR_FIRE_REWARD);
            }
        }

        private void ApplyMapConstraintCombatMovementReward(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 policyMoveDirection)
        {
            if (!_rewardMapConstraintCombatMovement
                || visibleTarget == null
                || weaponData == null
                || weaponData is MeleeWeaponData)
            {
                return;
            }

            policyMoveDirection.y = 0f;
            if (policyMoveDirection.sqrMagnitude <= 0.0025f)
            {
                // Stage13은 사격 거리대 안에서도 엄폐물/통로 때문에 정지 사격이 곧 피격으로 이어질 수 있습니다.
                // 정지는 안전 이동 후보를 탐색하지 않으므로 맵 제한 전투 학습에서는 별도 패널티를 줍니다.
                AddTrackedMapLimitPenalty(MAP_CONSTRAINT_ZERO_COMBAT_MOVE_PENALTY);
                return;
            }

            if (!ProbeMapLimitDirection(policyMoveDirection, out float clearance01, out bool blocked))
            {
                return;
            }

            if (blocked && clearance01 <= MAP_LIMIT_UNSAFE_MOVE_CLEARANCE_THRESHOLD)
            {
                AddTrackedMapLimitPenalty(MAP_CONSTRAINT_BLOCKED_COMBAT_MOVE_EXTRA_PENALTY * (1f - clearance01));
                return;
            }

            if (!blocked && clearance01 >= MAP_LIMIT_OPEN_MOVE_CLEARANCE_THRESHOLD)
            {
                AddTrackedMapLimitReward(MAP_CONSTRAINT_OPEN_COMBAT_MOVE_REWARD * clearance01);
            }
        }

        private void ApplyMapConstraintSurvivalReward(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 policyMoveDirection,
            float selfDamage,
            float targetDamage)
        {
            if (!_rewardMapConstraintCombatMovement
                || visibleTarget == null
                || weaponData == null
                || weaponData is MeleeWeaponData)
            {
                return;
            }

            bool lineOfFireClear = HasProjectileLineOfFireToTarget(weaponData, visibleTarget);
            bool safeMove = TryEvaluateSafeMapConstraintMove(policyMoveDirection, out Vector3 safeMoveDirection);
            if (targetDamage > 0f)
            {
                float tradeReward = targetDamage * MAP_CONSTRAINT_DAMAGE_TRADE_REWARD_SCALE;
                if (selfDamage <= 0f)
                {
                    AddTrackedMapLimitReward(tradeReward);
                }
                else if (selfDamage > targetDamage)
                {
                    AddTrackedMapLimitPenalty((selfDamage - targetDamage) * MAP_CONSTRAINT_DAMAGE_TRADE_PENALTY_SCALE);
                }
            }
            else if (selfDamage > 0f)
            {
                AddTrackedMapLimitPenalty(selfDamage * MAP_CONSTRAINT_DAMAGE_TRADE_PENALTY_SCALE);
            }

            if (!lineOfFireClear || !safeMove)
            {
                return;
            }

            GetPreferredCombatDistanceBand(weaponData, out float minDistance, out float maxDistance);
            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, visibleTarget.transform.position);
            }

            bool inUsefulRangedBand = surfaceDistance >= minDistance - 0.5f
                                      && surfaceDistance <= maxDistance + 0.5f;
            if (inUsefulRangedBand)
            {
                AddTrackedMapLimitReward(MAP_CONSTRAINT_CLEAR_LOF_SAFE_MOVE_REWARD);
            }

            Vector3 candidatePosition = transform.position + safeMoveDirection * MAP_CONSTRAINT_REPOSITION_PROBE_DISTANCE;
            if (HasProjectileLineOfFireFromPosition(weaponData, visibleTarget, candidatePosition))
            {
                AddTrackedMapLimitReward(MAP_CONSTRAINT_SAFE_REPOSITION_LOF_REWARD);
            }
        }

        private bool TryEvaluateSafeMapConstraintMove(Vector3 policyMoveDirection, out Vector3 safeMoveDirection)
        {
            safeMoveDirection = FlattenAndNormalize(policyMoveDirection, Vector3.zero);
            return safeMoveDirection.sqrMagnitude > 0.0025f
                   && ProbeMapLimitDirection(safeMoveDirection, out float clearance01, out bool blocked)
                   && !blocked
                   && clearance01 >= MAP_CONSTRAINT_SAFE_MOVE_CLEARANCE;
        }

        private bool ShouldSuppressMeleeContactMapLimitDiagnostics(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 moveDirection)
        {
            if (visibleTarget == null || weaponData is not MeleeWeaponData)
            {
                return false;
            }

            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, visibleTarget.transform.position);
            }

            GetPreferredCombatDistanceBand(weaponData, out float minDistance, out float maxDistance);
            if (surfaceDistance > maxDistance + 0.35f)
            {
                return false;
            }

            Vector3 targetDirection = GetDirectionToTarget(visibleTarget);
            targetDirection = FlattenAndNormalize(targetDirection, Vector3.zero);
            moveDirection = FlattenAndNormalize(moveDirection, Vector3.zero);
            if (targetDirection.sqrMagnitude <= 0.0001f || moveDirection.sqrMagnitude <= 0.0001f)
            {
                return false;
            }

            // 근접 교전 거리 안에서 적에게 붙거나 너무 가까워 후퇴하는 입력은 벽 밀기가 아니라 몸싸움/거리 회복입니다.
            // 이 경우 map-limit 지표에 넣으면 사람이 보기에는 정상인 근접 압박이 "막힌 이동"으로 과대 기록됩니다.
            float alignment = Vector3.Dot(moveDirection, targetDirection);
            return alignment >= 0.2f
                   || (surfaceDistance < minDistance && alignment <= -0.2f);
        }

        private void ApplyMapLimitPhysicalStalledMovePenalty(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 policyMoveDirection)
        {
            policyMoveDirection.y = 0f;
            if (policyMoveDirection.sqrMagnitude <= 0.0625f)
            {
                ResetMapLimitPhysicalStallProbe(transform.position);
                return;
            }

            if (ShouldSuppressMeleeContactMapLimitDiagnostics(visibleTarget, weaponData, policyMoveDirection))
            {
                ResetMapLimitPhysicalStallProbe(transform.position);
                return;
            }

            Vector3 currentPosition = transform.position;
            if (!_hasLastMapLimitPhysicalStallPosition)
            {
                ResetMapLimitPhysicalStallProbe(currentPosition);
                return;
            }

            Vector3 movementDelta = currentPosition - _lastMapLimitPhysicalStallPosition;
            movementDelta.y = 0f;
            if (movementDelta.magnitude <= MAP_LIMIT_PHYSICAL_STALLED_MOVE_DISTANCE_THRESHOLD)
            {
                _consecutiveMapLimitPhysicalStalledMoveCount++;
                if (_consecutiveMapLimitPhysicalStalledMoveCount > MAP_LIMIT_PHYSICAL_STALLED_MOVE_GRACE_DECISIONS)
                {
                    AddTrackedMapLimitPenalty(MAP_LIMIT_PHYSICAL_STALLED_MOVE_PENALTY);
                    _episodeMapLimitPhysicalStalledMoveCount++;
                }
            }
            else
            {
                _consecutiveMapLimitPhysicalStalledMoveCount = 0;
            }

            _lastMapLimitPhysicalStallPosition = currentPosition;
        }

        private void ResetMapLimitPhysicalStallProbe(Vector3 currentPosition)
        {
            _hasLastMapLimitPhysicalStallPosition = true;
            _lastMapLimitPhysicalStallPosition = currentPosition;
            _consecutiveMapLimitPhysicalStalledMoveCount = 0;
        }

        private bool TryEvaluatePolicyLineOfFireReposition(
            WeaponData weaponData,
            PlayerCombat visibleTarget,
            Vector3 policyMoveDirection,
            out bool improvesLineOfFire)
        {
            improvesLineOfFire = false;
            policyMoveDirection = FlattenAndNormalize(policyMoveDirection, Vector3.zero);
            NavMeshHit startHit = default;
            if (weaponData == null
                || visibleTarget == null
                || policyMoveDirection.sqrMagnitude <= 0.0001f
                || !NavMesh.SamplePosition(transform.position, out startHit, _navMeshSampleDistance, NavMesh.AllAreas))
            {
                return false;
            }

            Vector3 probeTarget = startHit.position + policyMoveDirection * LINE_OF_FIRE_REPOSITION_PROBE_DISTANCE;
            if (!NavMesh.SamplePosition(probeTarget, out NavMeshHit candidateHit, LINE_OF_FIRE_REPOSITION_SAMPLE_DISTANCE, NavMesh.AllAreas))
            {
                return false;
            }

            if (NavMesh.Raycast(startHit.position, candidateHit.position, out _, NavMesh.AllAreas))
            {
                return true;
            }

            improvesLineOfFire = HasProjectileLineOfFireFromPosition(weaponData, visibleTarget, candidateHit.position);
            return true;
        }

        private bool HasRecentMovementStalled()
        {
            if (_consecutiveStationaryDecisionCount <= _stationaryGraceDecisionCount)
            {
                return false;
            }

            Vector3 movementDelta = transform.position - _lastExplorationPosition;
            movementDelta.y = 0f;
            return movementDelta.magnitude < _stationaryMoveDistanceThreshold;
        }

        private void ApplyPolicyAssistMovementLearningReward(
            PlayerCombat visibleTarget,
            BotCommandFrame issuedCommandFrame,
            WeaponData weaponData,
            Vector3 policyMoveDirection)
        {
            if (visibleTarget == null
                || weaponData == null
                || ShouldSuppressVisibleTargetCombatRewardForObjective(issuedCommandFrame, weaponData))
            {
                return;
            }

            Vector3 idealMoveDirection = BuildVisibleTargetMoveDirection(
                visibleTarget,
                weaponData,
                GetDirectionToTarget(visibleTarget));
            idealMoveDirection.y = 0f;
            if (idealMoveDirection.sqrMagnitude <= 0.0001f)
            {
                return;
            }

            policyMoveDirection.y = 0f;
            if (policyMoveDirection.sqrMagnitude <= 0.0001f)
            {
                AddTrackedWeaponDistancePenalty(POLICY_ASSIST_ZERO_MOVE_PENALTY);
                return;
            }

            float alignment = Vector3.Dot(policyMoveDirection.normalized, idealMoveDirection.normalized);
            if (alignment >= 0.65f)
            {
                AddTrackedWeaponDistanceReward(POLICY_ASSIST_MOVE_ALIGNMENT_REWARD);
                return;
            }

            if (alignment <= -0.25f)
            {
                AddTrackedWeaponDistancePenalty(POLICY_ASSIST_MOVE_OPPOSITE_PENALTY);
            }
        }

        private void ApplyWeaponCombatDistanceReward(
            PlayerCombat visibleTarget,
            BotCommandFrame issuedCommandFrame,
            WeaponData weaponData,
            Vector3 moveDirection)
        {
            if (!_rewardWeaponCombatDistance
                || visibleTarget == null
                || weaponData == null
                || ShouldSuppressVisibleTargetCombatRewardForObjective(issuedCommandFrame, weaponData))
            {
                return;
            }

            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, visibleTarget.transform.position);
            }

            GetPreferredCombatDistanceBand(weaponData, out float minDistance, out float maxDistance);
            float tolerance = Mathf.Max(_weaponDistanceTolerance, 0f);
            bool isInBand = surfaceDistance >= minDistance && surfaceDistance <= maxDistance;
            bool isClearlyOutside = surfaceDistance < minDistance - tolerance || surfaceDistance > maxDistance + tolerance;

            if (isInBand)
            {
                AddTrackedWeaponDistanceReward(ApplyCombatOnlyRewardMultiplier(_weaponDistanceRewardPerDecision, _combatOnlyWeaponDistanceRewardMultiplier));
            }
            else if (isClearlyOutside)
            {
                AddTrackedWeaponDistancePenalty(ApplyCombatOnlyRewardMultiplier(_weaponDistancePenaltyPerDecision, _combatOnlyWeaponDistancePenaltyMultiplier));
            }

            ApplyMeleeTooFarMovementCorrection(visibleTarget, weaponData, moveDirection, surfaceDistance, maxDistance);
            ApplyRangedTooCloseMovementCorrection(visibleTarget, weaponData, moveDirection, surfaceDistance, minDistance);
        }

        private void ApplyMeleeTooFarMovementCorrection(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 moveDirection,
            float surfaceDistance,
            float maxDistance)
        {
            if (visibleTarget == null
                || weaponData is not MeleeWeaponData
                || surfaceDistance <= maxDistance + Mathf.Max(_weaponDistanceTolerance, 0f))
            {
                return;
            }

            moveDirection.y = 0f;
            if (moveDirection.sqrMagnitude <= 0.0025f)
            {
                return;
            }

            Vector3 toTarget = visibleTarget.transform.position - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude <= 0.0001f)
            {
                return;
            }

            float alignment = Vector3.Dot(moveDirection.normalized, toTarget.normalized);
            bool isAmmoLootBoxHandFallback = _enableLegacyPolicyWorldObjectiveAssists
                                             && _prioritizeLootBoxRecoveryOverVisibleTarget
                                             && _needsReplacementWeaponAfterAmmoDepletion;
            float approachReward = isAmmoLootBoxHandFallback
                ? AMMO_LOOT_BOX_HAND_APPROACH_REWARD
                : MELEE_TARGET_APPROACH_REWARD;
            float retreatPenalty = isAmmoLootBoxHandFallback
                ? AMMO_LOOT_BOX_HAND_RETREAT_PENALTY
                : MELEE_TARGET_RETREAT_PENALTY;
            float approachAlignment = isAmmoLootBoxHandFallback
                ? AMMO_LOOT_BOX_HAND_APPROACH_ALIGNMENT
                : MELEE_TARGET_APPROACH_ALIGNMENT;

            if (alignment >= approachAlignment)
            {
                AddTrackedWeaponDistanceReward(ApplyCombatOnlyRewardMultiplier(
                    approachReward,
                    _combatOnlyWeaponDistanceRewardMultiplier));
                return;
            }

            if (alignment <= -approachAlignment)
            {
                AddTrackedWeaponDistancePenalty(ApplyCombatOnlyRewardMultiplier(
                    retreatPenalty,
                    _combatOnlyWeaponDistancePenaltyMultiplier));
            }
        }

        private void ApplyRangedTooCloseMovementCorrection(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            Vector3 moveDirection,
            float surfaceDistance,
            float minDistance)
        {
            if (!_rewardRangedTooCloseMovementCorrection
                || visibleTarget == null
                || weaponData == null
                || weaponData is MeleeWeaponData
                || surfaceDistance >= minDistance)
            {
                return;
            }

            float closeSeverity = Mathf.Clamp01((minDistance - surfaceDistance) / Mathf.Max(minDistance, 0.1f));
            AddTrackedWeaponDistancePenalty(ApplyCombatOnlyRewardMultiplier(
                _rangedTooCloseStatePenaltyPerDecision * closeSeverity,
                _combatOnlyWeaponDistancePenaltyMultiplier));

            moveDirection.y = 0f;
            if (moveDirection.sqrMagnitude <= 0.0025f)
            {
                AddTrackedWeaponDistancePenalty(ApplyCombatOnlyRewardMultiplier(
                    _rangedTooCloseAdvancePenaltyPerDecision * _rangedTooCloseZeroMovePenaltyMultiplier,
                    _combatOnlyWeaponDistancePenaltyMultiplier));
                return;
            }

            Vector3 awayFromTarget = transform.position - visibleTarget.transform.position;
            awayFromTarget.y = 0f;
            if (awayFromTarget.sqrMagnitude <= 0.0001f)
            {
                return;
            }

            float alignment = Vector3.Dot(moveDirection.normalized, awayFromTarget.normalized);
            if (alignment >= _rangedTooCloseMovementAlignment)
            {
                AddTrackedWeaponDistanceReward(ApplyCombatOnlyRewardMultiplier(
                    _rangedTooCloseRetreatRewardPerDecision,
                    _combatOnlyWeaponDistanceRewardMultiplier));
                return;
            }

            if (alignment <= -_rangedTooCloseMovementAlignment)
            {
                AddTrackedWeaponDistancePenalty(ApplyCombatOnlyRewardMultiplier(
                    _rangedTooCloseAdvancePenaltyPerDecision,
                    _combatOnlyWeaponDistancePenaltyMultiplier));
            }
        }

        private void ApplyDashUsageReward(
            PlayerCombat visibleTarget,
            BotCommandFrame issuedCommandFrame,
            WeaponData weaponData)
        {
            if (!_rewardTacticalDashUsage || !issuedCommandFrame.DashPressed)
            {
                return;
            }

            Vector3 rawDashDirection = issuedCommandFrame.MoveDirection;
            rawDashDirection.y = 0f;
            if (rawDashDirection.magnitude < _dashMinMoveMagnitude || rawDashDirection.sqrMagnitude <= 0.0001f)
            {
                AddTrackedWastedDashPenalty(_wastedDashPenalty);
                return;
            }

            Vector3 dashDirection = rawDashDirection.normalized;
            bool isUsefulDash = visibleTarget != null
                ? IsUsefulCombatDash(visibleTarget, weaponData, dashDirection)
                : TryResolveUsefulWorldDash(dashDirection, issuedCommandFrame, weaponData);
            if (isUsefulDash)
            {
                AddTrackedUsefulDashReward(_usefulDashReward);
                return;
            }

            AddTrackedWastedDashPenalty(_wastedDashPenalty);
        }

        private bool TryResolveUsefulWorldDash(
            Vector3 dashDirection,
            BotCommandFrame issuedCommandFrame,
            WeaponData weaponData)
        {
            if (_hasWorldObjective)
            {
                Vector3 toObjective = _worldObjectivePosition - transform.position;
                toObjective.y = 0f;
                return IsUsefulWorldObjectiveDash(dashDirection, toObjective, toObjective.magnitude);
            }

            if (ShouldSuppressVisibleTargetCombatRewardForObjective(issuedCommandFrame, weaponData))
            {
                return false;
            }

            if (TryGetRecentLastKnownTargetPosition(out Vector3 lastKnownTargetPosition))
            {
                Vector3 toLastKnownTarget = lastKnownTargetPosition - transform.position;
                toLastKnownTarget.y = 0f;
                return IsUsefulWorldObjectiveDash(dashDirection, toLastKnownTarget, toLastKnownTarget.magnitude);
            }

            return false;
        }

        private void TrackLearningDiagnostics(
            PlayerCombat visibleTarget,
            BotCommandFrame issuedCommandFrame,
            WeaponData weaponData)
        {
            if (!_collectLearningDiagnostics)
            {
                return;
            }

            UpdateWeaponDiagnosticSnapshot(weaponData);

            _episodeDecisionCount++;
            if (visibleTarget != null)
            {
                _episodeVisibleTargetDecisionCount++;
            }

            if (issuedCommandFrame.AimHeld)
            {
                _episodeAimHeldDecisionCount++;
            }

            Vector3 moveDirection = issuedCommandFrame.MoveDirection;
            moveDirection.y = 0f;
            float moveMagnitude = Mathf.Clamp01(moveDirection.magnitude);
            _episodeMoveCommandSampleCount++;
            _episodeMoveCommandMagnitudeTotal += moveMagnitude;
            if (moveMagnitude < 0.05f)
            {
                _episodeZeroMoveCommandCount++;
            }

            if (issuedCommandFrame.DashPressed)
            {
                _episodeDashRequestCount++;
            }

            if (issuedCommandFrame.SkillHeld || issuedCommandFrame.SkillPressed || issuedCommandFrame.SkillReleased)
            {
                _episodeSkillRequestCount++;
            }

            if (visibleTarget == null || weaponData == null)
            {
                return;
            }

            TrackCombatDistanceDiagnostics(visibleTarget, weaponData);
            TrackAimDiagnostics(visibleTarget, weaponData, issuedCommandFrame);
            TrackFireReadinessDiagnostics(visibleTarget, issuedCommandFrame, weaponData);
        }

        private void UpdateWeaponDiagnosticSnapshot(WeaponData weaponData)
        {
            string currentLabel = FormatWeaponDiagnosticLabel(weaponData);
            string currentCategory = GetWeaponDiagnosticCategory(weaponData);
            if (!_hasEpisodeStartWeaponSnapshot)
            {
                _hasEpisodeStartWeaponSnapshot = true;
                _episodeStartWeaponLabel = currentLabel;
                _episodeStartWeaponCategory = currentCategory;
                _episodeLastDiagnosticWeaponData = weaponData;
                _episodeLastWeaponLabel = currentLabel;
                _episodeLastWeaponCategory = currentCategory;
                return;
            }

            if (_episodeLastDiagnosticWeaponData != weaponData)
            {
                _episodeWeaponChangeCount++;
                _episodeLastDiagnosticWeaponData = weaponData;
            }

            _episodeLastWeaponLabel = currentLabel;
            _episodeLastWeaponCategory = currentCategory;
        }

        private void TrackCombatDistanceDiagnostics(PlayerCombat visibleTarget, WeaponData weaponData)
        {
            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, visibleTarget);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, visibleTarget.transform.position);
            }

            GetPreferredCombatDistanceBand(weaponData, out float minDistance, out float maxDistance);
            _episodeCombatDistanceSampleCount++;
            _episodeCombatDistanceTotal += surfaceDistance;

            if (surfaceDistance < minDistance)
            {
                _episodeCombatDistanceTooCloseCount++;
                _episodeCombatDistanceDeviationTotal += minDistance - surfaceDistance;
                return;
            }

            if (surfaceDistance > maxDistance)
            {
                _episodeCombatDistanceTooFarCount++;
                _episodeCombatDistanceDeviationTotal += surfaceDistance - maxDistance;
                return;
            }

            _episodeCombatDistanceInBandCount++;
        }

        private void TrackAimDiagnostics(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            BotCommandFrame issuedCommandFrame)
        {
            if (ShouldSuppressVisibleTargetCombatRewardForObjective(issuedCommandFrame, weaponData))
            {
                return;
            }

            Vector3 aimDirection = issuedCommandFrame.AimDirection;
            aimDirection.y = 0f;
            if (aimDirection.sqrMagnitude <= 0.0001f && !TryGetLastPolicyAimDirection(out aimDirection))
            {
                _episodeNoPolicyAimDecisionCount++;
                return;
            }

            aimDirection = FlattenAndNormalize(aimDirection, Vector3.zero);
            if (aimDirection.sqrMagnitude <= 0.0001f)
            {
                _episodeNoPolicyAimDecisionCount++;
                return;
            }

            float directAlignment = Vector3.Dot(aimDirection, GetDirectionToTarget(visibleTarget));
            _episodeAimAlignmentSampleCount++;
            _episodeAimAlignmentTotal += directAlignment;

            if (weaponData is GunData gunData
                && ShouldUseLeadShotAsPrimaryAim(visibleTarget, gunData, out Vector3 leadDirection))
            {
                _episodeLeadAimAlignmentSampleCount++;
                _episodeLeadAimAlignmentTotal += Vector3.Dot(aimDirection, leadDirection);
            }
        }

        private void TrackFireReadinessDiagnostics(
            PlayerCombat visibleTarget,
            BotCommandFrame issuedCommandFrame,
            WeaponData weaponData)
        {
            bool fireRequested = issuedCommandFrame.FirePressed || issuedCommandFrame.FireHeld || _lastPolicySuppressedFireRequest;
            if (TryResolveFireReadiness(
                    weaponData,
                    visibleTarget,
                    out FireReadinessBlockReason blockReason,
                    out _,
                    out _))
            {
                _episodeTargetFireReadyCount++;
                if (fireRequested)
                {
                    _episodeTargetFireReadyFireCount++;
                }
                else
                {
                    _episodeTargetFireReadyNoFireCount++;
                }

                return;
            }

            if (!fireRequested)
            {
                return;
            }

            if (_lastPolicySuppressedFireRequest)
            {
                blockReason = _lastPolicySuppressedFireBlockReason;
            }

            if (IsExpectedCooldownFireHold(weaponData, issuedCommandFrame, blockReason))
            {
                _episodeFireBlockedExpectedCooldownCount++;
                return;
            }

            switch (blockReason)
            {
                case FireReadinessBlockReason.MissingContext:
                    _episodeFireBlockedMissingContextCount++;
                    break;
                case FireReadinessBlockReason.Reloading:
                    _episodeFireBlockedReloadingCount++;
                    break;
                case FireReadinessBlockReason.Cooldown:
                    _episodeFireBlockedCooldownCount++;
                    break;
                case FireReadinessBlockReason.NoAmmo:
                    _episodeFireBlockedNoAmmoCount++;
                    break;
                case FireReadinessBlockReason.OutOfRange:
                case FireReadinessBlockReason.LineOfSightBlocked:
                    _episodeFireBlockedOutOfRangeCount++;
                    break;
            }
        }

        private void ApplyStationarySearchPenalty(PlayerCombat visibleTarget, BotCommandFrame issuedCommandFrame)
        {
            if (!_penalizeStationaryWhileSearching || _ownCombat == null || !_ownCombat.IsAlive)
            {
                UpdateExplorationPositionSnapshot();
                return;
            }

            if (!_hasLastExplorationPosition)
            {
                UpdateExplorationPositionSnapshot();
                return;
            }

            Vector3 currentPosition = transform.position;
            Vector3 movementDelta = currentPosition - _lastExplorationPosition;
            movementDelta.y = 0f;

            if (visibleTarget != null)
            {
                _consecutiveStationaryDecisionCount = 0;
                ResetStationaryWindow(currentPosition);
                UpdateExplorationPositionSnapshot(currentPosition);
                return;
            }

            if (ShouldSuppressRoomSearchPenaltyForPolicyObjective(issuedCommandFrame))
            {
                _consecutiveStationaryDecisionCount = 0;
                ResetStationaryWindow(currentPosition);
                UpdateExplorationPositionSnapshot(currentPosition);
                return;
            }

            bool isInstantlyStationary = movementDelta.magnitude < _stationaryMoveDistanceThreshold;
            bool isWindowStationary = IsStationaryWithinExplorationWindow(currentPosition);
            if (isInstantlyStationary || isWindowStationary)
            {
                _consecutiveStationaryDecisionCount++;
                if (_consecutiveStationaryDecisionCount > _stationaryGraceDecisionCount)
                {
                    AddReward(_stationaryPenaltyPerDecision);
                    _episodeStationaryPenaltyCount++;
                    _episodeStationaryPenaltyTotal += _stationaryPenaltyPerDecision;
                    TryRecoverStationaryWorldObjective(currentPosition);
                }
            }
            else
            {
                _consecutiveStationaryDecisionCount = 0;
            }

            UpdateExplorationPositionSnapshot(currentPosition);
        }

        private void TryRecoverStationaryWorldObjective(Vector3 currentPosition)
        {
            if (!_enableLegacyPolicyWorldObjectiveAssists
                || !_repathWorldObjectiveWhenStationary
                || !_hasWorldObjective
                || !IsPathProgressRewardObjective(_worldObjectiveKind)
                || Time.time - _lastWorldObjectiveStationaryRepathTime < _worldObjectiveStationaryRepathCooldownSeconds)
            {
                return;
            }

            _previousExplorationDestination = _worldObjectivePosition;
            _hasPreviousExplorationDestination = true;
            _previousExplorationAvoidRadius = Mathf.Max(_previousExplorationAvoidRadius, _stuckWorldObjectiveAvoidRadius);
            ClearWorldObjective();
            _nextWorldObjectiveRefreshTime = 0f;
            _lastWorldObjectiveStationaryRepathTime = Time.time;
            _consecutiveStationaryDecisionCount = 0;
            ResetStationaryWindow(currentPosition);
        }

        private static bool IsCombatRewardContext(
            PlayerCombat visibleTarget,
            float selfDamage,
            float targetDamage,
            BotCommandFrame issuedCommandFrame)
        {
            return visibleTarget != null
                   || selfDamage > 0f
                   || targetDamage > 0f
                   || issuedCommandFrame.FirePressed
                   || issuedCommandFrame.FireHeld;
        }

        private void ApplyTargetPathProgressReward(PlayerCombat visibleTarget, PlayerCombat rewardTarget, bool isCombatRewardContext)
        {
            if (!_enableLegacyPolicyWorldObjectiveAssists
                || !_rewardTargetPathProgressWhileSearching
                || rewardTarget == null
                || !rewardTarget.IsAlive)
            {
                ResetTargetPathProgressBaseline();
                return;
            }

            if (visibleTarget != null || isCombatRewardContext)
            {
                ResetTargetPathProgressBaseline();
                return;
            }

            if (!TryGetFullNavMeshPathDistance(transform.position, rewardTarget.transform.position, out float currentPathDistance))
            {
                ResetTargetPathProgressBaseline();
                return;
            }

            if (!_hasLastTargetPathDistance)
            {
                _lastTargetPathDistance = currentPathDistance;
                _hasLastTargetPathDistance = true;
                return;
            }

            float pathDelta = _lastTargetPathDistance - currentPathDistance;
            _lastTargetPathDistance = currentPathDistance;
            if (Mathf.Abs(pathDelta) <= _targetPathProgressDeadzone)
            {
                return;
            }

            float rewardCap = Mathf.Max(_targetPathProgressRewardCap, 0f);
            if (pathDelta > 0f)
            {
                float reward = Mathf.Min(pathDelta * _targetPathProgressRewardScale, rewardCap);
                AddTrackedTargetPathProgressReward(ApplyCombatOnlyRewardMultiplier(reward, _combatOnlyTargetPathRewardMultiplier));
            }
            else
            {
                float penalty = -Mathf.Min(-pathDelta * _targetPathAwayPenaltyScale, rewardCap);
                AddTrackedTargetPathAwayPenalty(ApplyCombatOnlyRewardMultiplier(penalty, _combatOnlyTargetPathRewardMultiplier));
            }
        }

        private void ResetTargetPathProgressBaseline()
        {
            _hasLastTargetPathDistance = false;
            _lastTargetPathDistance = 0f;
        }

        private void ApplyWorldObjectivePathProgressReward(
            PlayerCombat visibleTarget,
            BotCommandFrame issuedCommandFrame,
            bool isCombatRewardContext)
        {
            bool allowVisibleWorldObjective = visibleTarget != null
                                              && ShouldRewardWorldObjectiveProgressWithVisibleTarget(issuedCommandFrame);
            bool allowCombatWorldObjective = isCombatRewardContext
                                             && ShouldRewardWorldObjectiveProgressWithVisibleTarget(issuedCommandFrame);
            if (!_rewardWorldObjectivePathProgress
                || (visibleTarget != null && !allowVisibleWorldObjective)
                || (isCombatRewardContext && !allowCombatWorldObjective)
                || !_hasWorldObjective)
            {
                ResetWorldObjectivePathProgressBaseline();
                return;
            }

            if (!IsPathProgressRewardObjective(_worldObjectiveKind)
                || !IsCurrentWorldObjectiveValid()
                || !TryGetFullNavMeshPathDistance(transform.position, _worldObjectivePosition, out float currentPathDistance))
            {
                ResetWorldObjectivePathProgressBaseline();
                return;
            }

            if (!_hasLastWorldObjectivePathDistance || Time.time < _worldObjectivePathRewardWarmupUntilTime)
            {
                _lastWorldObjectivePathDistance = currentPathDistance;
                _hasLastWorldObjectivePathDistance = true;
                return;
            }

            float pathDelta = _lastWorldObjectivePathDistance - currentPathDistance;
            _lastWorldObjectivePathDistance = currentPathDistance;
            if (Mathf.Abs(pathDelta) <= _worldObjectivePathProgressDeadzone)
            {
                return;
            }

            float rewardCap = Mathf.Max(_worldObjectivePathProgressRewardCap, 0f);
            if (pathDelta > 0f)
            {
                float reward = Mathf.Min(pathDelta * _worldObjectivePathProgressRewardScale, rewardCap);
                AddTrackedWorldObjectivePathProgressReward(ApplyCombatOnlyRewardMultiplier(reward, _combatOnlyWorldObjectiveRewardMultiplier));
            }
            else
            {
                float penalty = -Mathf.Min(-pathDelta * _worldObjectivePathAwayPenaltyScale, rewardCap);
                AddTrackedWorldObjectivePathAwayPenalty(ApplyCombatOnlyRewardMultiplier(penalty, _combatOnlyWorldObjectiveRewardMultiplier));
            }
        }

        private bool ShouldRewardWorldObjectiveProgressWithVisibleTarget(BotCommandFrame issuedCommandFrame)
        {
            if (!IsPathProgressRewardObjective(_worldObjectiveKind))
            {
                return false;
            }

            if (_enableLegacyPolicyWorldObjectiveAssists)
            {
                return ShouldPrioritizeSupplyNavigation(_weapon != null ? _weapon.CurrentWeaponData : null)
                       && IsSupplyObjective(_worldObjectiveKind);
            }

            BotPolicyObjectiveIntent objectiveIntent = (BotPolicyObjectiveIntent)issuedCommandFrame.ObjectiveIntentValue;
            return objectiveIntent is not (BotPolicyObjectiveIntent.None or BotPolicyObjectiveIntent.CombatTarget);
        }

        private static bool IsPathProgressRewardObjective(BotWorldObjectiveKind objectiveKind)
        {
            return objectiveKind == BotWorldObjectiveKind.LootBox
                   || objectiveKind == BotWorldObjectiveKind.ConsumableItem
                   || objectiveKind == BotWorldObjectiveKind.WeaponItem
                   || objectiveKind == BotWorldObjectiveKind.ArmorItem
                   || objectiveKind == BotWorldObjectiveKind.Mob;
        }

        private void ResetWorldObjectivePathProgressBaseline()
        {
            _hasLastWorldObjectivePathDistance = false;
            _lastWorldObjectivePathDistance = 0f;
        }

        private void ApplyMoveReversalPenalty(PlayerCombat visibleTarget, Vector3 currentMoveDirection)
        {
            currentMoveDirection.y = 0f;
            if (currentMoveDirection.sqrMagnitude < 0.0001f)
            {
                return;
            }

            currentMoveDirection.Normalize();
            if (_lastNonZeroMoveDirection.sqrMagnitude > 0.0001f
                && visibleTarget == null
                && Vector3.Dot(_lastNonZeroMoveDirection, currentMoveDirection) < -0.65f)
            {
                AddReward(_moveReversalPenalty);
                _episodeMoveReversalPenaltyCount++;
                _episodeMoveReversalPenaltyTotal += _moveReversalPenalty;
            }

            _lastNonZeroMoveDirection = currentMoveDirection;
        }

        private void ApplyLootBoxReward(BotCommandFrame issuedCommandFrame)
        {
            if (_trackedLootBox == null)
            {
                return;
            }

            bool allowSupplyLootBoxBonus = ShouldApplySupplyLootBoxBonus(issuedCommandFrame);
            bool hadDepletedAmmoAtLootBox = allowSupplyLootBoxBonus && _hadDepletedRangedWeaponLastDecision;
            bool isSupplyLootBox = allowSupplyLootBoxBonus
                                  && BotWorldObjectiveUtility.IsConsumableNamedLootBox(_trackedLootBox);
            float currentHealth = Mathf.Max(_trackedLootBox.ServerHealth, 0f);
            float damage = Mathf.Max(_lastTrackedLootBoxHealth - currentHealth, 0f);
            if (damage > 0f)
            {
                float reward = damage * _lootBoxDamageRewardScale;
                if (isSupplyLootBox)
                {
                    reward += damage * _supplyLootBoxDamageRewardScale;
                }

                AddTrackedLootBoxReward(reward);
            }

            bool isAlive = _trackedLootBox.IsAlive;
            if (_trackedLootBoxWasAlive && !isAlive)
            {
                float reward = _lootBoxOpenedReward
                               + (isSupplyLootBox ? _supplyLootBoxOpenedReward : 0f)
                               + (hadDepletedAmmoAtLootBox ? _depletedAmmoLootBoxOpenedReward : 0f);
                AddTrackedLootBoxReward(reward);
                _episodeLootBoxOpenedCount++;
                _trackedLootBox = null;
                return;
            }

            _lastTrackedLootBoxHealth = currentHealth;
            _trackedLootBoxWasAlive = isAlive;
        }

        private bool ShouldApplySupplyLootBoxBonus(BotCommandFrame issuedCommandFrame)
        {
            if (_enableLegacyPolicyWorldObjectiveAssists)
            {
                return NeedsSuppliesObjective();
            }

            BotPolicyObjectiveIntent objectiveIntent = (BotPolicyObjectiveIntent)issuedCommandFrame.ObjectiveIntentValue;
            return objectiveIntent is BotPolicyObjectiveIntent.LootBox or BotPolicyObjectiveIntent.ConsumableItem;
        }

        private void ApplyMobObjectiveReward()
        {
            if (_trackedMobObjective == null)
            {
                return;
            }

            float currentHealth = Mathf.Max(_trackedMobObjective.HP.Value, 0f);
            float damage = Mathf.Max(_lastTrackedMobHealth - currentHealth, 0f);
            if (damage > 0f)
            {
                float reward = MOB_HIT_REWARD + damage * MOB_DAMAGE_REWARD_SCALE;
                AddReward(reward);
                _episodeMobHitCount++;
                _episodeMobDamageTotal += damage;
                _episodeMobRewardTotal += reward;
            }

            bool isAlive = _trackedMobObjective.IsAlive;
            if (_trackedMobWasAlive && !isAlive)
            {
                AddReward(MOB_KILL_REWARD);
                _episodeMobKillCount++;
                _episodeMobRewardTotal += MOB_KILL_REWARD;
                GrantTrainingCardStackForMobKill();
                _trackedMobObjective = null;
                return;
            }

            _lastTrackedMobHealth = currentHealth;
            _trackedMobWasAlive = isAlive;
        }

        private void GrantTrainingCardStackForMobKill()
        {
            if (!_grantTrainingCardStackOnMobKill || _cardSystem == null || !_ownCombat.IsServerInitialized)
            {
                return;
            }

            _cardSystem.AddCardStack();
            _cardSystem.TryAutoSelectTrainingCard(out _);
        }

        private void ApplyTrainingCardReward()
        {
            if (_cardSystem == null || !_ownCombat.IsServerInitialized)
            {
                return;
            }

            int currentOwnedCount = _cardSystem.OwnedCardIds.Count;
            int acquiredDelta = Mathf.Max(currentOwnedCount - _lastOwnedCardCount, 0);
            if (acquiredDelta > 0)
            {
                float reward = CARD_ACQUIRED_REWARD * acquiredDelta;
                AddReward(reward);
                _episodeCardAcquiredCount += acquiredDelta;
                _episodeCardRewardTotal += reward;
            }

            _lastOwnedCardCount = currentOwnedCount;
        }

        private void ApplyPolicySkillRequestReward(PlayerCombat visibleTarget, BotCommandFrame issuedCommandFrame, WeaponData weaponData)
        {
            if (!_rewardMeleeSkillUsage)
            {
                return;
            }

            if (!CanSelectSkillAction(weaponData))
            {
                if (_lastRawPolicySkillRequest)
                {
                    AddPolicySkillRequestPenalty(POLICY_INVALID_SKILL_REQUEST_PENALTY);
                }

                return;
            }

            bool usefulContext = IsSkillUseContextUseful(weaponData, visibleTarget, (BotPolicyObjectiveIntent)issuedCommandFrame.ObjectiveIntentValue);
            if (_lastRawPolicySkillRequest && usefulContext)
            {
                AddPolicySkillRequestReward(POLICY_USEFUL_SKILL_REQUEST_REWARD);
                return;
            }

            if (!_lastRawPolicySkillRequest && usefulContext)
            {
                AddPolicySkillRequestPenalty(POLICY_MISSED_SKILL_REQUEST_PENALTY);
            }
        }

        private void ApplySupplyAcquisitionReward(BotCommandFrame issuedCommandFrame, WeaponData weaponData)
        {
            float currentHealth01 = GetHealth01(_ownCombat);
            float currentReserveAmmo01 = GetReserveAmmo01(weaponData);
            int currentWeaponObjectId = GetEquippedWeaponObjectId();
            bool isSameWeaponAsLastDecision = currentWeaponObjectId != 0 && currentWeaponObjectId == _lastEquippedWeaponObjectId;
            bool rewardSupplyAcquisition = ShouldRewardSupplyAcquisition(issuedCommandFrame);

            float healthDelta = currentHealth01 - _lastSupplyHealth01;
            if (rewardSupplyAcquisition && healthDelta > 0.001f && _lastSupplyHealth01 < _healthLootThreshold01)
            {
                float reward = healthDelta * _healthSupplyRewardScale;
                AddReward(reward);
                _episodeHealthSupplyCount++;
                _episodeHealthSupplyRewardTotal += reward;
            }

            float ammoDelta = currentReserveAmmo01 - _lastSupplyReserveAmmo01;
            if (rewardSupplyAcquisition
                && isSameWeaponAsLastDecision
                && ammoDelta > 0.001f
                && _lastSupplyReserveAmmo01 < _ammoLootThreshold01)
            {
                float reward = ammoDelta * _ammoSupplyRewardScale;
                if (TryClampPositiveEpisodeReward(
                        reward,
                        _episodeAmmoSupplyRewardTotal,
                        _ammoSupplyRewardEpisodeCap,
                        out float appliedReward))
                {
                    AddReward(appliedReward);
                    _episodeAmmoSupplyRewardTotal += appliedReward;
                }

                _episodeAmmoSupplyCount++;
            }

            _lastSupplyHealth01 = currentHealth01;
            _lastSupplyReserveAmmo01 = currentReserveAmmo01;
        }

        private bool ShouldRewardSupplyAcquisition(BotCommandFrame issuedCommandFrame)
        {
            if (_enableLegacyPolicyWorldObjectiveAssists)
            {
                return true;
            }

            BotPolicyObjectiveIntent objectiveIntent = (BotPolicyObjectiveIntent)issuedCommandFrame.ObjectiveIntentValue;
            return objectiveIntent is BotPolicyObjectiveIntent.LootBox or BotPolicyObjectiveIntent.ConsumableItem;
        }

        private void ApplyWeaponPickupReward()
        {
            int currentWeaponObjectId = GetEquippedWeaponObjectId();
            WeaponData currentWeaponData = GetEquippedWeaponData();
            bool hasRealWeapon = currentWeaponObjectId != 0;
            bool isUnverifiedAmmoRecoveryWeapon = (_enableLegacyPolicyWorldObjectiveAssists || _enableLegacyPolicyPickupAssists)
                                                  && _prioritizeLootBoxRecoveryOverVisibleTarget
                                                  && _needsReplacementWeaponAfterAmmoDepletion
                                                  && !HasOpenedLootBoxThisEpisode();
            if (hasRealWeapon && currentWeaponObjectId != _lastEquippedWeaponObjectId)
            {
                float reward = 0f;
                if (!_hadRealWeaponLastDecision && !isUnverifiedAmmoRecoveryWeapon)
                {
                    reward = _firstWeaponPickupReward;
                }
                else if (!isUnverifiedAmmoRecoveryWeapon
                         && (_hadDepletedRangedWeaponLastDecision || _needsReplacementWeaponAfterAmmoDepletion))
                {
                    reward = Mathf.Max(_weaponSwapReward, _depletedAmmoWeaponPickupReward);
                }
                else if (BotWorldObjectiveUtility.IsWeaponUpgrade(currentWeaponData, _lastEquippedWeaponData))
                {
                    reward = _weaponSwapReward;
                }

                if (!Mathf.Approximately(reward, 0f))
                {
                    if (TryClampPositiveEpisodeReward(
                            reward,
                            _episodeWeaponRewardTotal,
                            _weaponPickupRewardEpisodeCap,
                            out float appliedReward))
                    {
                        AddReward(appliedReward);
                        _episodeWeaponRewardTotal += appliedReward;
                    }

                    _episodeWeaponPickupCount++;
                }
            }

            if (hasRealWeapon && currentWeaponObjectId != _lastEquippedWeaponObjectId)
            {
                if (!isUnverifiedAmmoRecoveryWeapon)
                {
                    _needsReplacementWeaponAfterAmmoDepletion = false;
                }
            }

            _lastEquippedWeaponObjectId = currentWeaponObjectId;
            _lastEquippedWeaponData = currentWeaponData;
            _hadRealWeaponLastDecision = hasRealWeapon;
            _hadDepletedRangedWeaponLastDecision = IsAmmoDepletedRangedWeapon(currentWeaponData);
        }

        private void ApplyArmorPickupReward()
        {
            int currentArmorObjectId = GetEquippedArmorObjectId();
            ArmorItemData currentArmorData = GetEquippedArmorData();
            bool hasArmor = currentArmorObjectId != 0;
            if (hasArmor && currentArmorObjectId != _lastEquippedArmorObjectId)
            {
                float reward = 0f;
                if (!_hadArmorLastDecision)
                {
                    reward = _firstArmorPickupReward;
                }
                else if (BotWorldObjectiveUtility.IsArmorUpgrade(currentArmorData, _lastEquippedArmorData))
                {
                    reward = _armorUpgradeReward;
                }

                if (!Mathf.Approximately(reward, 0f))
                {
                    AddReward(reward);
                    _episodeArmorPickupCount++;
                    _episodeArmorRewardTotal += reward;
                }
            }

            _lastEquippedArmorObjectId = currentArmorObjectId;
            _lastEquippedArmorData = currentArmorData;
            _hadArmorLastDecision = hasArmor;
        }

        private void ApplyMeleeSkillReward(PlayerCombat visibleTarget, BotCommandFrame issuedCommandFrame, WeaponData weaponData)
        {
            if (!_rewardMeleeSkillUsage || _weapon == null)
            {
                return;
            }

            int activationDelta = Mathf.Max(_weapon.SkillActivationCounter - _lastWeaponSkillActivationCounter, 0);
            int reflectDelta = Mathf.Max(_weapon.ProjectileReflectCounter - _lastWeaponProjectileReflectCounter, 0);
            int reflectedProjectileHitDelta = Mathf.Max(_weapon.ReflectedProjectileHitCounter - _lastWeaponReflectedProjectileHitCounter, 0);
            int hitDelta = Mathf.Max(_weapon.SkillHitCounter - _lastWeaponSkillHitCounter, 0);
            float skillDamageDelta = Mathf.Max(_weapon.SkillDamageTotal - _lastWeaponSkillDamageTotal, 0f);
            float reflectedProjectileDamageDelta = Mathf.Max(_weapon.ReflectedProjectileDamageTotal - _lastWeaponReflectedProjectileDamageTotal, 0f);

            if (activationDelta > 0)
            {
                bool usefulContext = _lastSkillUseRequestHadUsefulContext
                                     || IsSkillUseContextUseful(
                                         weaponData,
                                         visibleTarget,
                                         (BotPolicyObjectiveIntent)issuedCommandFrame.ObjectiveIntentValue);
                float reward = usefulContext ? Mathf.Max(_usefulSkillActivationReward, 0f) : _wastedSkillActivationPenalty;
                if (!Mathf.Approximately(reward, 0f))
                {
                    AddReward(reward * activationDelta);
                }

                _episodeSkillActivationCount += activationDelta;
                if (usefulContext)
                {
                    _episodeSkillActivationRewardTotal += reward * activationDelta;
                }
                else
                {
                    _episodeWastedSkillActivationCount += activationDelta;
                    _episodeWastedSkillActivationPenaltyTotal += reward * activationDelta;
                }

                _lastSkillUseRequestHadUsefulContext = false;
            }

            if (reflectDelta > 0 && !Mathf.Approximately(_projectileReflectReward, 0f))
            {
                float reward = _projectileReflectReward * reflectDelta;
                AddReward(reward);
                _episodeProjectileReflectCount += reflectDelta;
                _episodeProjectileReflectRewardTotal += reward;
            }

            if (reflectedProjectileHitDelta > 0 || reflectedProjectileDamageDelta > 0f)
            {
                float hitReward = _reflectedProjectileHitReward * reflectedProjectileHitDelta;
                float damageReward = reflectedProjectileDamageDelta * _reflectedProjectileDamageRewardScale;
                float totalReward = hitReward + damageReward;
                if (!Mathf.Approximately(totalReward, 0f))
                {
                    AddReward(totalReward);
                }

                _episodeReflectedProjectileHitCount += reflectedProjectileHitDelta;
                _episodeReflectedProjectileHitRewardTotal += hitReward;
                _episodeReflectedProjectileDamageRewardTotal += damageReward;
            }

            if (hitDelta > 0 || skillDamageDelta > 0f)
            {
                float hitReward = _skillHitReward * hitDelta;
                float damageReward = skillDamageDelta * _skillDamageRewardScale;
                float totalReward = hitReward + damageReward;
                if (!Mathf.Approximately(totalReward, 0f))
                {
                    AddReward(totalReward);
                }

                _episodeSkillHitCount += hitDelta;
                _episodeSkillHitRewardTotal += hitReward;
                _episodeSkillDamageRewardTotal += damageReward;
            }

            _lastWeaponSkillActivationCounter = _weapon.SkillActivationCounter;
            _lastWeaponProjectileReflectCounter = _weapon.ProjectileReflectCounter;
            _lastWeaponReflectedProjectileHitCounter = _weapon.ReflectedProjectileHitCounter;
            _lastWeaponSkillHitCounter = _weapon.SkillHitCounter;
            _lastWeaponSkillDamageTotal = _weapon.SkillDamageTotal;
            _lastWeaponReflectedProjectileDamageTotal = _weapon.ReflectedProjectileDamageTotal;
        }

        private bool IsSkillUseContextUseful(WeaponData weaponData, PlayerCombat visibleTarget, BotPolicyObjectiveIntent objectiveIntent = BotPolicyObjectiveIntent.Auto)
        {
            if (weaponData is not MeleeWeaponData meleeData || !meleeData.HasSkill || meleeData.SkillData == null)
            {
                return false;
            }

            MeleeSkillData skillData = meleeData.SkillData;
            if (skillData is IProjectileReflectSkillData reflectSkillData)
            {
                return TryFindIncomingProjectileThreat(reflectSkillData, out IncomingProjectileThreat threat)
                       && threat.TimeToImpact <= _usefulReflectThreatTimeSeconds;
            }

            if (visibleTarget != null && IsSkillTargetWithinEffectiveDistance(skillData, weaponData, visibleTarget))
            {
                return true;
            }

            return IsWorldObjectiveSkillUseContextUseful(skillData, weaponData, objectiveIntent);
        }

        private bool IsWorldObjectiveSkillUseContextUseful(MeleeSkillData skillData, WeaponData weaponData, BotPolicyObjectiveIntent objectiveIntent)
        {
            if (!_hasWorldObjective || _worldObjectiveTarget == null)
            {
                return false;
            }

            if (_worldObjectiveKind == BotWorldObjectiveKind.Mob)
            {
                return (_enableLegacyPolicyWorldObjectiveAssists || objectiveIntent == BotPolicyObjectiveIntent.Mob)
                       && _worldObjectiveTarget is MobCombat mob
                       && mob.IsAlive
                       && IsSkillTargetWithinEffectiveDistance(skillData, weaponData, mob);
            }

            if (_worldObjectiveKind == BotWorldObjectiveKind.LootBox)
            {
                return (_enableLegacyPolicyWorldObjectiveAssists || objectiveIntent == BotPolicyObjectiveIntent.LootBox)
                       && _worldObjectiveTarget is LootBox lootBox
                       && lootBox.IsAlive
                       && IsSkillTargetWithinEffectiveDistance(skillData, weaponData, lootBox);
            }

            return false;
        }

        private bool IsSkillTargetWithinEffectiveDistance(MeleeSkillData skillData, WeaponData weaponData, Component target)
        {
            if (target == null)
            {
                return false;
            }

            float effectiveDistance = Mathf.Max(GetSkillEffectiveDistance(skillData), GetFireRange(weaponData));
            float surfaceDistance = BotWorldObjectiveUtility.GetColliderSurfaceDistance(_ownCombat, target);
            if (surfaceDistance == float.MaxValue)
            {
                surfaceDistance = Vector3.Distance(transform.position, target.transform.position);
            }

            return surfaceDistance <= effectiveDistance + 0.75f;
        }

        private void ApplyRoomTransitionReward(PlayerCombat visibleTarget, BotCommandFrame issuedCommandFrame)
        {
            if (!_useDifferentRoomObjectiveAfterLoot
                || !TryGetTrainingRoomZone(transform.position, out int currentRoomZone))
            {
                return;
            }

            if (!_hasLastTrainingRoomZone)
            {
                RegisterVisitedRoomZone(currentRoomZone);
                RememberRecentTrainingRoomZone(currentRoomZone);
                _lastTrainingRoomZone = currentRoomZone;
                _hasLastTrainingRoomZone = true;
                _consecutiveSameRoomDecisionCount = 0;
                return;
            }

            if (currentRoomZone == _lastTrainingRoomZone)
            {
                ApplySameRoomStayPenalty(visibleTarget, issuedCommandFrame);
                return;
            }

            _lastTrainingRoomZone = currentRoomZone;
            RememberRecentTrainingRoomZone(currentRoomZone);
            _consecutiveSameRoomDecisionCount = 0;
            if (HasVisitedRoomZone(currentRoomZone))
            {
                ApplyUnproductiveRoomRevisitPenalty(visibleTarget, issuedCommandFrame);
                return;
            }

            RegisterVisitedRoomZone(currentRoomZone);

            float reward = _newRoomEntryReward;
            if (_episodeLootBoxOpenedCount > 0 || HasRealWeaponEquipped())
            {
                reward += _postLootNewRoomEntryReward;
            }

            AddTrackedRoomTransitionReward(reward);
            _episodeRoomTransitionCount++;
            _episodeNewRoomEntryCount++;
        }

        private void ApplySameRoomStayPenalty(PlayerCombat visibleTarget, BotCommandFrame issuedCommandFrame)
        {
            if (!_penalizeSameRoomStayWhileSearching
                || IsCombatEngagedForRoomStayPenalty(visibleTarget, issuedCommandFrame)
                || ShouldSuppressSameRoomStayPenaltyForObjective(issuedCommandFrame))
            {
                _consecutiveSameRoomDecisionCount = 0;
                return;
            }

            _consecutiveSameRoomDecisionCount++;
            if (_consecutiveSameRoomDecisionCount <= _sameRoomStayGraceDecisionCount)
            {
                return;
            }

            AddTrackedRoomStayPenalty(_sameRoomStayPenaltyPerDecision);
        }

        private void ApplyUnproductiveRoomRevisitPenalty(PlayerCombat visibleTarget, BotCommandFrame issuedCommandFrame)
        {
            if (!_penalizeUnproductiveRoomRevisit
                || IsCombatEngagedForRoomStayPenalty(visibleTarget, issuedCommandFrame)
                || ShouldSuppressRoomRevisitPenaltyForObjective(issuedCommandFrame)
                || IsCurrentPositionRestricted(ResolveOxygenDepletionManager()))
            {
                return;
            }

            AddTrackedRoomRevisitPenalty(_unproductiveRoomRevisitPenalty);
        }

        private void RefreshRoomStayCombatState(PlayerCombat visibleTarget, float selfDamage, float targetDamage)
        {
            if (visibleTarget != null || selfDamage > 0f || targetDamage > 0f)
            {
                _lastRoomStayCombatTime = Time.time;
            }
        }

        private bool IsCombatEngagedForRoomStayPenalty(PlayerCombat visibleTarget, BotCommandFrame issuedCommandFrame)
        {
            if (visibleTarget != null)
            {
                return true;
            }

            if (_sameRoomStayCombatGraceSeconds > 0f
                && Time.time - _lastRoomStayCombatTime <= _sameRoomStayCombatGraceSeconds)
            {
                return true;
            }

            if (!TryGetRecentLastKnownTargetPosition(out _))
            {
                return false;
            }

            if (_enableLegacyPolicyWorldObjectiveAssists)
            {
                return true;
            }

            BotPolicyObjectiveIntent objectiveIntent = (BotPolicyObjectiveIntent)issuedCommandFrame.ObjectiveIntentValue;
            return objectiveIntent is BotPolicyObjectiveIntent.None or BotPolicyObjectiveIntent.CombatTarget;
        }

        private bool ShouldSuppressSameRoomStayPenaltyForObjective(BotCommandFrame issuedCommandFrame)
        {
            if (!HasOpenedLootOrEquippedRealWeapon())
            {
                return true;
            }

            if (ShouldSuppressRoomSearchPenaltyForPolicyObjective(issuedCommandFrame))
            {
                return true;
            }

            return _hasWorldObjective
                   && _worldObjectiveKind != BotWorldObjectiveKind.RoomTransition
                   && IsCurrentWorldObjectiveValid();
        }

        private bool ShouldSuppressRoomRevisitPenaltyForObjective(BotCommandFrame issuedCommandFrame)
        {
            if (!HasOpenedLootOrEquippedRealWeapon())
            {
                return true;
            }

            if (ShouldSuppressRoomSearchPenaltyForPolicyObjective(issuedCommandFrame))
            {
                return true;
            }

            return _hasWorldObjective
                   && _worldObjectiveKind != BotWorldObjectiveKind.RoomTransition
                   && IsCurrentWorldObjectiveValid();
        }

        private bool ShouldSuppressRoomSearchPenaltyForPolicyObjective(BotCommandFrame issuedCommandFrame)
        {
            if (_enableLegacyPolicyWorldObjectiveAssists)
            {
                return false;
            }

            BotPolicyObjectiveIntent objectiveIntent = (BotPolicyObjectiveIntent)issuedCommandFrame.ObjectiveIntentValue;
            return objectiveIntent is not (BotPolicyObjectiveIntent.None
                                           or BotPolicyObjectiveIntent.Exploration
                                           or BotPolicyObjectiveIntent.RoomTransition);
        }

        private void ApplyRestrictedZoneReward(Vector3 policyMoveDirection)
        {
            OxygenDepletionManager oxygenDepletionManager = ResolveOxygenDepletionManager();
            if (!_enableRestrictedZoneRewards || oxygenDepletionManager == null || !oxygenDepletionManager.HasRuntimeZoneData())
            {
                _wasInRestrictedZoneLastDecision = false;
                _hasLastRestrictedZoneEscapePathDistance = false;
                return;
            }

            bool isDepleted = oxygenDepletionManager.IsWorldPositionDepleted(transform.position);
            bool isWarning = !isDepleted && oxygenDepletionManager.IsWorldPositionWarning(transform.position);
            bool isRestricted = isDepleted || isWarning;
            if (isDepleted)
            {
                AddTrackedRestrictedZonePenalty(_depletedZonePenaltyPerDecision);
            }
            else if (isWarning)
            {
                AddTrackedRestrictedZonePenalty(_warningZonePenaltyPerDecision);
            }

            if (_wasInRestrictedZoneLastDecision && !isRestricted)
            {
                AddReward(_restrictedZoneEscapeReward);
                _episodeRestrictedZoneEscapeCount++;
                _episodeRestrictedZoneEscapeRewardTotal += _restrictedZoneEscapeReward;
            }

            ApplyRestrictedZoneEscapeProgressReward(oxygenDepletionManager, isRestricted, policyMoveDirection);
            ApplyRestrictedZoneEntryAvoidanceReward(oxygenDepletionManager, isRestricted, policyMoveDirection);
            _wasInRestrictedZoneLastDecision = isRestricted;
        }

        private void ApplyRestrictedZoneEntryAvoidanceReward(
            OxygenDepletionManager oxygenDepletionManager,
            bool isCurrentlyRestricted,
            Vector3 policyMoveDirection)
        {
            policyMoveDirection = FlattenAndNormalize(policyMoveDirection, Vector3.zero);
            if (policyMoveDirection.sqrMagnitude <= 0.0001f)
            {
                return;
            }

            Vector3 probePosition = transform.position + policyMoveDirection * RESTRICTED_ZONE_PROBE_DISTANCE;
            bool movingToDepleted = oxygenDepletionManager.IsWorldPositionDepleted(probePosition);
            bool movingToWarning = !movingToDepleted && oxygenDepletionManager.IsWorldPositionWarning(probePosition);
            if (isCurrentlyRestricted)
            {
                if (!movingToDepleted && !movingToWarning)
                {
                    AddTrackedRestrictedZoneAvoidanceReward(RESTRICTED_ZONE_SAFE_MOVE_REWARD);
                }

                return;
            }

            if (movingToDepleted)
            {
                AddTrackedRestrictedZoneAvoidancePenalty(RESTRICTED_ZONE_DEPLETED_ENTRY_PENALTY);
                _episodeRestrictedZoneUnsafeMoveCount++;
                return;
            }

            if (movingToWarning)
            {
                AddTrackedRestrictedZoneAvoidancePenalty(RESTRICTED_ZONE_WARNING_ENTRY_PENALTY);
                return;
            }
        }

        private void ApplyRestrictedZoneEscapeProgressReward(
            OxygenDepletionManager oxygenDepletionManager,
            bool isRestricted,
            Vector3 policyMoveDirection)
        {
            if (!isRestricted
                || !TryResolveRestrictedZoneEscapeTarget(
                    oxygenDepletionManager,
                    out _,
                    out Vector3 escapeDirection,
                    out float escapePathDistance))
            {
                _hasLastRestrictedZoneEscapePathDistance = false;
                return;
            }

            if (_hasLastRestrictedZoneEscapePathDistance)
            {
                float progress = _lastRestrictedZoneEscapePathDistance - escapePathDistance;
                if (Mathf.Abs(progress) > RESTRICTED_ZONE_ESCAPE_PROGRESS_DEADZONE)
                {
                    if (progress > 0f)
                    {
                        AddTrackedRestrictedZoneEscapeProgressReward(progress * RESTRICTED_ZONE_ESCAPE_PROGRESS_REWARD_SCALE);
                    }
                    else
                    {
                        AddTrackedRestrictedZoneEscapeProgressPenalty(progress * RESTRICTED_ZONE_ESCAPE_AWAY_PENALTY_SCALE);
                    }
                }
            }

            policyMoveDirection.y = 0f;
            if (policyMoveDirection.sqrMagnitude > 0.0001f && escapeDirection.sqrMagnitude > 0.0001f)
            {
                float alignment = Vector3.Dot(policyMoveDirection.normalized, escapeDirection.normalized);
                if (alignment >= 0.55f)
                {
                    AddTrackedRestrictedZoneEscapeProgressReward(RESTRICTED_ZONE_ESCAPE_MOVE_ALIGNMENT_REWARD);
                }
                else if (alignment <= -0.25f)
                {
                    AddTrackedRestrictedZoneEscapeProgressPenalty(RESTRICTED_ZONE_ESCAPE_MOVE_OPPOSITE_PENALTY);
                }
            }

            _lastRestrictedZoneEscapePathDistance = escapePathDistance;
            _hasLastRestrictedZoneEscapePathDistance = true;
        }

        private bool IsStationaryWithinExplorationWindow(Vector3 currentPosition)
        {
            if (_stationaryWindowStartTime <= 0f)
            {
                ResetStationaryWindow(currentPosition);
                return false;
            }

            float elapsed = Time.time - _stationaryWindowStartTime;
            if (elapsed < _stationaryWindowSeconds)
            {
                return false;
            }

            Vector3 displacement = currentPosition - _stationaryWindowStartPosition;
            displacement.y = 0f;
            bool isStationary = displacement.magnitude < _stationaryWindowDisplacementThreshold;
            ResetStationaryWindow(currentPosition);
            return isStationary;
        }

        private void ResetStationaryWindow(Vector3 position)
        {
            _stationaryWindowStartPosition = position;
            _stationaryWindowStartTime = Time.time;
        }

        private void AddTrackedDiscoveryReward(float reward)
        {
            if (Mathf.Approximately(reward, 0f))
            {
                return;
            }

            AddReward(reward);
            _episodeDiscoveryRewardTotal += reward;
        }

        private void AddTrackedLootBoxReward(float reward)
        {
            if (Mathf.Approximately(reward, 0f))
            {
                return;
            }

            if (!TryClampPositiveEpisodeReward(
                    reward,
                    _episodeLootBoxRewardTotal,
                    _lootBoxRewardEpisodeCap,
                    out float appliedReward))
            {
                return;
            }

            AddReward(appliedReward);
            _episodeLootBoxRewardTotal += appliedReward;
        }

        private void AddTrackedVisibleTargetReward(float reward)
        {
            if (!TryClampPositiveEpisodeReward(
                    reward,
                    _episodeVisibleTargetRewardTotal,
                    _visibleTargetRewardEpisodeCap,
                    out float appliedReward))
            {
                return;
            }

            AddReward(appliedReward);
            _episodeVisibleTargetRewardTotal += appliedReward;
        }

        private void AddTrackedTargetHitReward(float reward)
        {
            if (Mathf.Approximately(reward, 0f))
            {
                return;
            }

            AddReward(reward);
            _episodeTargetHitCount++;
            _episodeTargetHitRewardTotal += reward;
        }

        private void AddMapConstraintDamageAnchorReward(float reward)
        {
            if (!TryClampPositiveEpisodeReward(
                    reward,
                    _episodeMapConstraintDamageAnchorRewardTotal,
                    MAP_CONSTRAINT_DAMAGE_ANCHOR_REWARD_CAP,
                    out float appliedReward))
            {
                return;
            }

            AddReward(appliedReward);
            _episodeMapConstraintDamageAnchorRewardTotal += appliedReward;
        }

        private void AddMapConstraintFireAnchorReward(float reward)
        {
            if (!TryClampPositiveEpisodeReward(
                    reward,
                    _episodeMapConstraintFireAnchorRewardTotal,
                    MAP_CONSTRAINT_FIRE_ANCHOR_REWARD_CAP,
                    out float appliedReward))
            {
                return;
            }

            AddReward(appliedReward);
            _episodeMapConstraintFireAnchorRewardTotal += appliedReward;
        }

        private void AddTrackedTargetAimReward(float reward)
        {
            if (!TryClampPositiveEpisodeReward(
                    reward,
                    _episodeTargetAimRewardTotal,
                    _targetAimRewardEpisodeCap,
                    out float appliedReward))
            {
                return;
            }

            AddReward(appliedReward);
            _episodeTargetAimRewardCount++;
            _episodeTargetAimRewardTotal += appliedReward;
        }

        private void AddTrackedTargetAimPenalty(float penalty)
        {
            if (!TryClampNegativeEpisodeReward(
                    penalty,
                    _episodeTargetAimPenaltyTotal,
                    _targetAimPenaltyEpisodeCap,
                    out float appliedPenalty)
                || Mathf.Approximately(appliedPenalty, 0f))
            {
                return;
            }

            AddReward(appliedPenalty);
            _episodeTargetAimPenaltyCount++;
            _episodeTargetAimPenaltyTotal += appliedPenalty;
        }

        private void AddTrackedLastKnownTargetAimReward(float reward)
        {
            if (!TryClampPositiveEpisodeReward(
                    reward,
                    _episodeLastKnownTargetAimRewardTotal,
                    _lastKnownTargetAimRewardEpisodeCap,
                    out float appliedReward))
            {
                return;
            }

            AddReward(appliedReward);
            _episodeLastKnownTargetAimRewardCount++;
            _episodeLastKnownTargetAimRewardTotal += appliedReward;
        }

        private void AddTrackedLastKnownTargetAimPenalty(float penalty)
        {
            if (Mathf.Approximately(penalty, 0f))
            {
                return;
            }

            AddReward(penalty);
            _episodeLastKnownTargetAimPenaltyCount++;
            _episodeLastKnownTargetAimPenaltyTotal += penalty;
        }

        private void AddTrackedTargetPathProgressReward(float reward)
        {
            if (!TryClampPositiveEpisodeReward(
                    reward,
                    _episodeTargetPathProgressRewardTotal,
                    _targetPathProgressRewardEpisodeCap,
                    out float appliedReward))
            {
                return;
            }

            AddReward(appliedReward);
            _episodeTargetPathProgressRewardCount++;
            _episodeTargetPathProgressRewardTotal += appliedReward;
        }

        private void AddTrackedTargetPathAwayPenalty(float penalty)
        {
            if (Mathf.Approximately(penalty, 0f))
            {
                return;
            }

            AddReward(penalty);
            _episodeTargetPathAwayPenaltyCount++;
            _episodeTargetPathAwayPenaltyTotal += penalty;
        }

        private void AddTrackedWorldObjectivePathProgressReward(float reward)
        {
            if (!TryClampPositiveEpisodeReward(
                    reward,
                    _episodeWorldObjectivePathProgressRewardTotal,
                    _worldObjectivePathProgressRewardEpisodeCap,
                    out float appliedReward))
            {
                return;
            }

            AddReward(appliedReward);
            _episodeWorldObjectivePathProgressRewardCount++;
            _episodeWorldObjectivePathProgressRewardTotal += appliedReward;
        }

        private void AddTrackedWorldObjectivePathAwayPenalty(float penalty)
        {
            if (Mathf.Approximately(penalty, 0f))
            {
                return;
            }

            AddReward(penalty);
            _episodeWorldObjectivePathAwayPenaltyCount++;
            _episodeWorldObjectivePathAwayPenaltyTotal += penalty;
        }

        private void AddTrackedLeadShotAimReward(float reward)
        {
            float appliedReward = reward;
            if (reward > 0f
                && !TryClampPositiveEpisodeReward(
                    reward,
                    _episodeLeadShotAimRewardTotal,
                    _leadShotAimRewardEpisodeCap,
                    out appliedReward))
            {
                return;
            }

            if (reward > 0f)
            {
                if (Mathf.Approximately(appliedReward, 0f))
                {
                    return;
                }

                AddReward(appliedReward);
                _episodeLeadShotAimRewardCount++;
                _episodeLeadShotAimRewardTotal += appliedReward;
                return;
            }

            float appliedPenalty = reward;
            if (reward < 0f
                && !TryClampNegativeEpisodeReward(
                    reward,
                    _episodeLeadShotAimPenaltyTotal,
                    _leadShotAimPenaltyEpisodeCap,
                    out appliedPenalty))
            {
                return;
            }

            if (reward >= 0f || Mathf.Approximately(appliedPenalty, 0f))
            {
                return;
            }

            AddReward(appliedPenalty);
            _episodeLeadShotAimPenaltyCount++;
            _episodeLeadShotAimPenaltyTotal += appliedPenalty;
        }

        private static bool TryClampNegativeEpisodeReward(
            float requestedPenalty,
            float accumulatedTotal,
            float episodeCap,
            out float appliedPenalty)
        {
            appliedPenalty = requestedPenalty;
            if (Mathf.Approximately(requestedPenalty, 0f))
            {
                return false;
            }

            if (requestedPenalty > 0f)
            {
                return true;
            }

            float cap = Mathf.Max(episodeCap, 0f);
            if (cap <= 0f)
            {
                appliedPenalty = 0f;
                return false;
            }

            float alreadyAppliedMagnitude = Mathf.Abs(Mathf.Min(accumulatedTotal, 0f));
            float remainingMagnitude = cap - alreadyAppliedMagnitude;
            if (remainingMagnitude <= 0f)
            {
                appliedPenalty = 0f;
                return false;
            }

            appliedPenalty = Mathf.Max(requestedPenalty, -remainingMagnitude);
            return !Mathf.Approximately(appliedPenalty, 0f);
        }

        private void AddTrackedAlignedFireReward(float reward)
        {
            if (!TryClampPositiveEpisodeReward(
                    reward,
                    _episodeAlignedFireRewardTotal,
                    _fireOpportunityRewardEpisodeCap,
                    out float appliedReward))
            {
                return;
            }

            if (Mathf.Approximately(appliedReward, 0f))
            {
                return;
            }

            AddReward(appliedReward);
            _episodeAlignedFireCount++;
            _episodeAlignedFireRewardTotal += appliedReward;
            _episodeFireOpportunityRewardTotal += appliedReward;
        }

        private void AddTrackedAlignedNoFirePenalty(float penalty)
        {
            if (!TryClampFireOpportunityPenalty(penalty, out float appliedPenalty))
            {
                return;
            }

            AddReward(appliedPenalty);
            _episodeAlignedNoFireCount++;
            _episodeAlignedNoFirePenaltyTotal += appliedPenalty;
            _episodeFireOpportunityRewardTotal += appliedPenalty;
        }

        private void AddTrackedPoorFirePenalty(float penalty)
        {
            if (!TryClampFireOpportunityPenalty(penalty, out float appliedPenalty))
            {
                return;
            }

            AddReward(appliedPenalty);
            _episodePoorFireCount++;
            _episodePoorFirePenaltyTotal += appliedPenalty;
            _episodeFireOpportunityRewardTotal += appliedPenalty;
        }

        private void AddTrackedInvalidFirePenalty(float penalty)
        {
            if (!TryClampFireOpportunityPenalty(penalty, out float appliedPenalty))
            {
                return;
            }

            AddReward(appliedPenalty);
            _episodeInvalidFireCount++;
            _episodeInvalidFirePenaltyTotal += appliedPenalty;
            _episodeFireOpportunityRewardTotal += appliedPenalty;
        }

        private void AddTrackedReloadFirePenalty(float penalty)
        {
            if (Mathf.Approximately(penalty, 0f))
            {
                return;
            }

            float cap = Mathf.Max(_reloadFireRequestPenaltyEpisodeCap, 0f);
            float alreadyAppliedMagnitude = Mathf.Abs(_episodeReloadFireRequestPenaltyTotal);
            if (cap > 0f && alreadyAppliedMagnitude >= cap)
            {
                return;
            }

            float appliedPenalty = penalty;
            if (cap > 0f)
            {
                float remainingMagnitude = cap - alreadyAppliedMagnitude;
                appliedPenalty = -Mathf.Min(Mathf.Abs(penalty), remainingMagnitude);
            }

            AddReward(appliedPenalty);
            _episodeInvalidFireCount++;
            _episodeFireBlockedReloadingCount++;
            _episodeInvalidFirePenaltyTotal += appliedPenalty;
            _episodeReloadFireRequestPenaltyTotal += appliedPenalty;
            _episodeFireOpportunityRewardTotal += appliedPenalty;
        }

        private void AddTrackedInvalidReloadPenalty(float penalty)
        {
            if (Mathf.Approximately(penalty, 0f))
            {
                return;
            }

            float cap = Mathf.Max(_invalidReloadRequestPenaltyEpisodeCap, 0f);
            float alreadyAppliedMagnitude = Mathf.Abs(_episodeInvalidReloadRequestPenaltyTotal);
            if (cap > 0f && alreadyAppliedMagnitude >= cap)
            {
                return;
            }

            float appliedPenalty = penalty;
            if (cap > 0f)
            {
                float remainingMagnitude = cap - alreadyAppliedMagnitude;
                appliedPenalty = -Mathf.Min(Mathf.Abs(penalty), remainingMagnitude);
            }

            if (Mathf.Approximately(appliedPenalty, 0f))
            {
                return;
            }

            AddReward(appliedPenalty);
            _episodeInvalidReloadRequestPenaltyTotal += appliedPenalty;
        }

        private bool TryClampFireOpportunityPenalty(float requestedPenalty, out float appliedPenalty)
        {
            appliedPenalty = requestedPenalty;
            if (Mathf.Approximately(requestedPenalty, 0f))
            {
                return false;
            }

            if (requestedPenalty > 0f)
            {
                return true;
            }

            float cap = Mathf.Max(_fireOpportunityPenaltyEpisodeCap, 0f);
            if (cap <= 0f)
            {
                appliedPenalty = 0f;
                return false;
            }

            float alreadyAppliedMagnitude = Mathf.Abs(_episodeAlignedNoFirePenaltyTotal)
                                            + Mathf.Abs(_episodePoorFirePenaltyTotal)
                                            + Mathf.Abs(_episodeInvalidFirePenaltyTotal)
                                            + Mathf.Abs(_episodeReloadFireRequestPenaltyTotal);
            if (alreadyAppliedMagnitude >= cap)
            {
                appliedPenalty = 0f;
                return false;
            }

            float remainingMagnitude = cap - alreadyAppliedMagnitude;
            appliedPenalty = -Mathf.Min(Mathf.Abs(requestedPenalty), remainingMagnitude);
            return !Mathf.Approximately(appliedPenalty, 0f);
        }

        private void AddTrackedWeaponDistanceReward(float reward)
        {
            if (!TryClampPositiveEpisodeReward(
                    reward,
                    _episodeWeaponDistanceRewardTotal,
                    _weaponDistanceRewardEpisodeCap,
                    out float appliedReward))
            {
                return;
            }

            AddReward(appliedReward);
            _episodeWeaponDistanceRewardCount++;
            _episodeWeaponDistanceRewardTotal += appliedReward;
        }

        private void AddTrackedWeaponDistancePenalty(float penalty)
        {
            if (!TryClampNegativeEpisodeReward(
                    penalty,
                    _episodeWeaponDistancePenaltyTotal,
                    _weaponDistancePenaltyEpisodeCap,
                    out float appliedPenalty)
                || Mathf.Approximately(appliedPenalty, 0f))
            {
                return;
            }

            AddReward(appliedPenalty);
            _episodeWeaponDistancePenaltyCount++;
            _episodeWeaponDistancePenaltyTotal += appliedPenalty;
        }

        private void AddTrackedUsefulDashReward(float reward)
        {
            if (!TryClampPositiveEpisodeReward(
                    reward,
                    _episodeUsefulDashRewardTotal,
                    _dashRewardEpisodeCap,
                    out float appliedReward))
            {
                return;
            }

            AddReward(appliedReward);
            _episodeUsefulDashRewardCount++;
            _episodeUsefulDashRewardTotal += appliedReward;
        }

        private void AddTrackedWastedDashPenalty(float penalty)
        {
            if (Mathf.Approximately(penalty, 0f))
            {
                return;
            }

            AddReward(penalty);
            _episodeWastedDashPenaltyCount++;
            _episodeWastedDashPenaltyTotal += penalty;
        }

        private void AddPolicySkillRequestReward(float reward)
        {
            if (!TryClampPositiveEpisodeReward(
                    reward,
                    _episodePolicySkillRequestRewardTotal,
                    POLICY_SKILL_REWARD_EPISODE_CAP,
                    out float appliedReward))
            {
                return;
            }

            AddReward(appliedReward);
            _episodePolicySkillRequestRewardTotal += appliedReward;
        }

        private void AddPolicySkillRequestPenalty(float penalty)
        {
            if (!TryClampNegativeEpisodeReward(
                    penalty,
                    _episodePolicySkillRequestPenaltyTotal,
                    POLICY_SKILL_PENALTY_EPISODE_CAP,
                    out float appliedPenalty)
                || Mathf.Approximately(appliedPenalty, 0f))
            {
                return;
            }

            AddReward(appliedPenalty);
            _episodePolicySkillRequestPenaltyTotal += appliedPenalty;
        }

        private static bool TryClampPositiveEpisodeReward(
            float requestedReward,
            float currentEpisodeTotal,
            float episodeCap,
            out float appliedReward)
        {
            appliedReward = requestedReward;
            if (Mathf.Approximately(requestedReward, 0f))
            {
                return false;
            }

            if (requestedReward < 0f)
            {
                return true;
            }

            if (episodeCap <= 0f)
            {
                appliedReward = 0f;
                return false;
            }

            float remainingReward = episodeCap - Mathf.Max(currentEpisodeTotal, 0f);
            if (remainingReward <= 0f)
            {
                appliedReward = 0f;
                return false;
            }

            appliedReward = Mathf.Min(requestedReward, remainingReward);
            return !Mathf.Approximately(appliedReward, 0f);
        }

        private void AddTrackedRoomTransitionReward(float reward)
        {
            if (Mathf.Approximately(reward, 0f))
            {
                return;
            }

            AddReward(reward);
            _episodeRoomTransitionRewardTotal += reward;
        }

        private void AddTrackedRoomStayPenalty(float penalty)
        {
            if (Mathf.Approximately(penalty, 0f))
            {
                return;
            }

            AddReward(penalty);
            _episodeRoomStayPenaltyCount++;
            _episodeRoomStayPenaltyTotal += penalty;
        }

        private void AddTrackedRoomRevisitPenalty(float penalty)
        {
            if (Mathf.Approximately(penalty, 0f))
            {
                return;
            }

            AddReward(penalty);
            _episodeRoomRevisitPenaltyCount++;
            _episodeRoomRevisitPenaltyTotal += penalty;
        }

        private void AddTrackedRestrictedZonePenalty(float penalty)
        {
            if (Mathf.Approximately(penalty, 0f))
            {
                return;
            }

            AddReward(penalty);
            _episodeRestrictedZonePenaltyCount++;
            _episodeRestrictedZonePenaltyTotal += penalty;
        }

        private void AddTrackedRestrictedZoneEscapeProgressReward(float reward)
        {
            if (!TryClampPositiveEpisodeReward(
                    reward,
                    _episodeRestrictedZoneEscapeProgressRewardTotal,
                    RESTRICTED_ZONE_ESCAPE_REWARD_CAP,
                    out float appliedReward))
            {
                return;
            }

            AddReward(appliedReward);
            _episodeRestrictedZoneEscapeProgressRewardTotal += appliedReward;
        }

        private void AddTrackedRestrictedZoneEscapeProgressPenalty(float penalty)
        {
            if (!TryClampNegativeEpisodeReward(
                    penalty,
                    _episodeRestrictedZoneEscapeProgressPenaltyTotal,
                    RESTRICTED_ZONE_ESCAPE_PENALTY_CAP,
                    out float appliedPenalty)
                || Mathf.Approximately(appliedPenalty, 0f))
            {
                return;
            }

            AddReward(appliedPenalty);
            _episodeRestrictedZoneEscapeProgressPenaltyTotal += appliedPenalty;
        }

        private void AddTrackedRestrictedZoneAvoidanceReward(float reward)
        {
            if (!TryClampPositiveEpisodeReward(
                    reward,
                    _episodeRestrictedZoneAvoidanceRewardTotal,
                    RESTRICTED_ZONE_AVOIDANCE_REWARD_CAP,
                    out float appliedReward))
            {
                return;
            }

            AddReward(appliedReward);
            _episodeRestrictedZoneAvoidanceRewardTotal += appliedReward;
        }

        private void AddTrackedRestrictedZoneAvoidancePenalty(float penalty)
        {
            if (!TryClampNegativeEpisodeReward(
                    penalty,
                    _episodeRestrictedZoneAvoidancePenaltyTotal,
                    RESTRICTED_ZONE_AVOIDANCE_PENALTY_CAP,
                    out float appliedPenalty)
                || Mathf.Approximately(appliedPenalty, 0f))
            {
                return;
            }

            AddReward(appliedPenalty);
            _episodeRestrictedZoneAvoidancePenaltyTotal += appliedPenalty;
        }

        private void AddTrackedMapLimitReward(float reward)
        {
            reward *= _mapLimitRewardMultiplier;
            if (!TryClampPositiveEpisodeReward(
                    reward,
                    _episodeMapLimitRewardTotal,
                    _mapLimitRewardEpisodeCap,
                    out float appliedReward))
            {
                return;
            }

            AddReward(appliedReward);
            _episodeMapLimitRewardTotal += appliedReward;
        }

        private void AddTrackedMapLimitPenalty(float penalty)
        {
            penalty *= _mapLimitPenaltyMultiplier;
            if (!TryClampNegativeEpisodeReward(
                    penalty,
                    _episodeMapLimitPenaltyTotal,
                    _mapLimitPenaltyEpisodeCap,
                    out float appliedPenalty)
                || Mathf.Approximately(appliedPenalty, 0f))
            {
                return;
            }

            AddReward(appliedPenalty);
            _episodeMapLimitPenaltyTotal += appliedPenalty;
        }

        private void TrackLootBoxObjective(LootBox lootBox)
        {
            if (lootBox == null || _trackedLootBox == lootBox)
            {
                return;
            }

            _trackedLootBox = lootBox;
            _lastTrackedLootBoxHealth = Mathf.Max(lootBox.ServerHealth, 0f);
            _trackedLootBoxWasAlive = lootBox.IsAlive;
        }

        private void TrackMobObjective(MobCombat mob)
        {
            if (mob == null || _trackedMobObjective == mob)
            {
                return;
            }

            _trackedMobObjective = mob;
            _lastTrackedMobHealth = Mathf.Max(mob.HP.Value, 0f);
            _trackedMobWasAlive = mob.IsAlive;
        }

        private int GetEquippedWeaponObjectId()
        {
            NetworkedItem equippedWeapon = _inventory != null ? _inventory.GetEquippedItem(ItemType.Weapon) : null;
            return equippedWeapon != null && equippedWeapon.NetworkObject != null
                ? equippedWeapon.NetworkObject.ObjectId
                : 0;
        }

        private WeaponData GetEquippedWeaponData()
        {
            NetworkedItem equippedWeapon = _inventory != null ? _inventory.GetEquippedItem(ItemType.Weapon) : null;
            if (equippedWeapon != null && equippedWeapon.GetItemData() is WeaponData weaponData)
            {
                return weaponData;
            }

            return _weapon != null ? _weapon.CurrentWeaponData : null;
        }

        private int GetEquippedArmorObjectId()
        {
            NetworkedItem equippedArmor = _inventory != null ? _inventory.GetEquippedItem(ItemType.Armor) : null;
            return equippedArmor != null && equippedArmor.NetworkObject != null
                ? equippedArmor.NetworkObject.ObjectId
                : 0;
        }

        private ArmorItemData GetEquippedArmorData()
        {
            NetworkedItem equippedArmor = _inventory != null ? _inventory.GetEquippedItem(ItemType.Armor) : null;
            return equippedArmor != null && equippedArmor.GetItemData() is ArmorItemData armorData
                ? armorData
                : null;
        }

        private void ResetLootAndZoneRewardState()
        {
            _trackedLootBox = null;
            _lastTrackedLootBoxHealth = 0f;
            _trackedLootBoxWasAlive = false;
            _trackedMobObjective = null;
            _lastTrackedMobHealth = 0f;
            _trackedMobWasAlive = false;
            _lastSupplyHealth01 = GetHealth01(_ownCombat);
            _lastSupplyReserveAmmo01 = GetReserveAmmo01(GetEquippedWeaponData());
            _lastOwnedCardCount = _cardSystem != null ? _cardSystem.OwnedCardIds.Count : 0;
            _episodeHealthSupplyCount = 0;
            _episodeHealthSupplyRewardTotal = 0f;
            _episodeAmmoSupplyCount = 0;
            _episodeAmmoSupplyRewardTotal = 0f;
            _lastEquippedWeaponObjectId = GetEquippedWeaponObjectId();
            _lastEquippedWeaponData = GetEquippedWeaponData();
            _hadRealWeaponLastDecision = _lastEquippedWeaponObjectId != 0;
            _lastEquippedArmorObjectId = GetEquippedArmorObjectId();
            _lastEquippedArmorData = GetEquippedArmorData();
            _hadArmorLastDecision = _lastEquippedArmorObjectId != 0;
            _wasInRestrictedZoneLastDecision = IsCurrentPositionRestricted(ResolveOxygenDepletionManager());
            _episodeLootBoxOpenedCount = 0;
            _episodeLootBoxRewardTotal = 0f;
            _episodeDepletedWeaponDropCount = 0;
            _episodeDepletedWeaponDropRewardTotal = 0f;
            _episodeAmmoRecoveryHandCombatDecisionCount = 0;
            _episodeWeaponPickupCount = 0;
            _episodeWeaponRewardTotal = 0f;
            _episodeArmorPickupCount = 0;
            _episodeArmorRewardTotal = 0f;
            _episodeMobHitCount = 0;
            _episodeMobDamageTotal = 0f;
            _episodeMobKillCount = 0;
            _episodeMobRewardTotal = 0f;
            _episodeCardAcquiredCount = 0;
            _episodeCardRewardTotal = 0f;
            _episodeRestrictedZonePenaltyCount = 0;
            _episodeRestrictedZonePenaltyTotal = 0f;
            _episodeRestrictedZoneEscapeCount = 0;
            _episodeRestrictedZoneEscapeRewardTotal = 0f;
            _hasLastRestrictedZoneEscapePathDistance = false;
            _lastRestrictedZoneEscapePathDistance = 0f;
            _episodeRestrictedZoneEscapeProgressRewardTotal = 0f;
            _episodeRestrictedZoneEscapeProgressPenaltyTotal = 0f;
            _episodeRestrictedZoneAvoidanceRewardTotal = 0f;
            _episodeRestrictedZoneAvoidancePenaltyTotal = 0f;
            _episodeRestrictedZoneUnsafeMoveCount = 0;
            _episodeMapLimitRewardTotal = 0f;
            _episodeMapLimitPenaltyTotal = 0f;
            _episodeMapLimitBlockedMoveCount = 0;
            _episodeMapLimitFinalBlockedMoveCount = 0;
            _episodeMapLimitBlockedFireCount = 0;
            _episodeMapLimitPhysicalStalledMoveCount = 0;
            _episodeMapLimitLogicDetourCount = 0;
            _hasLastMapLimitPhysicalStallPosition = false;
            _lastMapLimitPhysicalStallPosition = transform.position;
            _consecutiveMapLimitPhysicalStalledMoveCount = 0;
            _hasRecentMapLimitBlockedMoveDirection = false;
            _recentMapLimitBlockedMoveDirection = Vector3.zero;
            ClearMapLimitForcedEscapeDirection();
            _lastMapLimitForcedRepathTime = float.NegativeInfinity;
            _episodeMeleeExtremeFarRawFallbackCount = 0;
            _episodeMeleeCloseRawFallbackCount = 0;
            _episodeMapLimitLineOfFireRepositionCount = 0;
            _episodeMapLimitLineOfFireRepositionRewardTotal = 0f;
            _episodeMapLimitLineOfFireRepositionPenaltyTotal = 0f;
            ResetSkillRewardState();
        }

        private void ResetSkillRewardState()
        {
            _lastWeaponSkillActivationCounter = _weapon != null ? _weapon.SkillActivationCounter : 0;
            _lastWeaponProjectileReflectCounter = _weapon != null ? _weapon.ProjectileReflectCounter : 0;
            _lastWeaponReflectedProjectileHitCounter = _weapon != null ? _weapon.ReflectedProjectileHitCounter : 0;
            _lastWeaponSkillHitCounter = _weapon != null ? _weapon.SkillHitCounter : 0;
            _lastWeaponSkillDamageTotal = _weapon != null ? _weapon.SkillDamageTotal : 0f;
            _lastWeaponReflectedProjectileDamageTotal = _weapon != null ? _weapon.ReflectedProjectileDamageTotal : 0f;
            _episodeSkillActivationCount = 0;
            _episodeSkillActivationRewardTotal = 0f;
            _episodeWastedSkillActivationCount = 0;
            _episodeWastedSkillActivationPenaltyTotal = 0f;
            _episodeProjectileReflectCount = 0;
            _episodeProjectileReflectRewardTotal = 0f;
            _episodeReflectedProjectileHitCount = 0;
            _episodeReflectedProjectileHitRewardTotal = 0f;
            _episodeReflectedProjectileDamageRewardTotal = 0f;
            _episodeSkillHitCount = 0;
            _episodeSkillHitRewardTotal = 0f;
            _episodeSkillDamageRewardTotal = 0f;
            _episodePolicySkillRequestRewardTotal = 0f;
            _episodePolicySkillRequestPenaltyTotal = 0f;
        }

        private void ResetRoomTransitionRewardState()
        {
            _visitedTrainingRoomZones.Clear();
            _recentTrainingRoomZones.Clear();
            _hasLastTrainingRoomZone = false;
            _lastTrainingRoomZone = -1;
            _episodeRoomTransitionCount = 0;
            _episodeNewRoomEntryCount = 0;
            _episodeRoomTransitionRewardTotal = 0f;
            _consecutiveSameRoomDecisionCount = 0;
            _episodeRoomStayPenaltyCount = 0;
            _episodeRoomStayPenaltyTotal = 0f;
            _episodeRoomRevisitPenaltyCount = 0;
            _episodeRoomRevisitPenaltyTotal = 0f;
            _lastRoomStayCombatTime = float.NegativeInfinity;

            if (TryGetTrainingRoomZone(transform.position, out int currentRoomZone))
            {
                RegisterVisitedRoomZone(currentRoomZone);
                RememberRecentTrainingRoomZone(currentRoomZone);
                _lastTrainingRoomZone = currentRoomZone;
                _hasLastTrainingRoomZone = true;
            }
        }

        private void ResetExplorationRewardState()
        {
            _lastExplorationPosition = transform.position;
            _hasLastExplorationPosition = true;
            _hasDiscoveredTargetThisEpisode = false;
            _episodeTargetRediscoveryRewardCount = 0;
            _lastTargetDiscoveryRewardTime = float.NegativeInfinity;
            _consecutiveStationaryDecisionCount = 0;
            _episodeTargetDiscoveryCount = 0;
            _episodeStationaryPenaltyCount = 0;
            _episodeDiscoveryRewardTotal = 0f;
            _episodeVisibleTargetRewardTotal = 0f;
            _episodeTargetHitCount = 0;
            _episodeTargetHitRewardTotal = 0f;
            _episodeTargetDamageTotal = 0f;
            _episodeSelfDamageTotal = 0f;
            _episodeMapConstraintDamageAnchorRewardTotal = 0f;
            _episodeMapConstraintFireAnchorRewardTotal = 0f;
            _lastSelfDamageTime = float.NegativeInfinity;
            _lastOffensiveActionUnscaledTime = float.NegativeInfinity;
            _lastTargetVisibleUnscaledTime = float.NegativeInfinity;
            _episodeStationaryPenaltyTotal = 0f;
            _episodeTargetAimRewardCount = 0;
            _episodeTargetAimRewardTotal = 0f;
            _episodeTargetAimPenaltyCount = 0;
            _episodeTargetAimPenaltyTotal = 0f;
            _episodeLastKnownTargetAimRewardCount = 0;
            _episodeLastKnownTargetAimRewardTotal = 0f;
            _episodeLastKnownTargetAimPenaltyCount = 0;
            _episodeLastKnownTargetAimPenaltyTotal = 0f;
            _episodeLastKnownTargetAimSampleCount = 0;
            _episodeLastKnownTargetAimAlignmentTotal = 0f;
            _smoothedMoveDirection = Vector3.zero;
            _smoothedCombatAimDirection = Vector3.zero;
            _lastNonZeroMoveDirection = Vector3.zero;
            _stationaryWindowStartPosition = transform.position;
            _stationaryWindowStartTime = Time.time;
            _episodeMoveReversalPenaltyCount = 0;
            _episodeMoveReversalPenaltyTotal = 0f;
            ResetTargetPathProgressBaseline();
            _episodeTargetPathProgressRewardCount = 0;
            _episodeTargetPathProgressRewardTotal = 0f;
            _episodeTargetPathAwayPenaltyCount = 0;
            _episodeTargetPathAwayPenaltyTotal = 0f;
            ResetWorldObjectivePathProgressBaseline();
            _episodeWorldObjectivePathProgressRewardCount = 0;
            _episodeWorldObjectivePathProgressRewardTotal = 0f;
            _episodeWorldObjectivePathAwayPenaltyCount = 0;
            _episodeWorldObjectivePathAwayPenaltyTotal = 0f;
            _episodeLeadShotAimRewardCount = 0;
            _episodeLeadShotAimRewardTotal = 0f;
            _episodeLeadShotAimPenaltyCount = 0;
            _episodeLeadShotAimPenaltyTotal = 0f;
            _episodeFireRequestCount = 0;
            _episodeAlignedFireCount = 0;
            _episodeAlignedFireRewardTotal = 0f;
            _episodeAlignedNoFireCount = 0;
            _episodeAlignedNoFirePenaltyTotal = 0f;
            _episodePoorFireCount = 0;
            _episodePoorFirePenaltyTotal = 0f;
            _episodeInvalidFireCount = 0;
            _episodeInvalidFirePenaltyTotal = 0f;
            _episodeReloadFireRequestPenaltyTotal = 0f;
            _episodeInvalidReloadRequestPenaltyTotal = 0f;
            _episodeFireOpportunityRewardTotal = 0f;
            _episodeWeaponDistanceRewardCount = 0;
            _episodeWeaponDistanceRewardTotal = 0f;
            _episodeWeaponDistancePenaltyCount = 0;
            _episodeWeaponDistancePenaltyTotal = 0f;
            _episodeUsefulDashRewardCount = 0;
            _episodeUsefulDashRewardTotal = 0f;
            _episodeWastedDashPenaltyCount = 0;
            _episodeWastedDashPenaltyTotal = 0f;
            _hasEpisodeStartWeaponSnapshot = false;
            _episodeLastDiagnosticWeaponData = null;
            _episodeStartWeaponLabel = "N/A";
            _episodeStartWeaponCategory = "N/A";
            _episodeLastWeaponLabel = "N/A";
            _episodeLastWeaponCategory = "N/A";
            _episodeWeaponChangeCount = 0;
            _episodeDecisionCount = 0;
            _episodeVisibleTargetDecisionCount = 0;
            _episodeAimHeldDecisionCount = 0;
            _episodeNoPolicyAimDecisionCount = 0;
            _episodeMoveCommandSampleCount = 0;
            _episodeZeroMoveCommandCount = 0;
            _episodeMoveCommandMagnitudeTotal = 0f;
            _episodeLogicMoveOverrideAttemptCount = 0;
            _episodeLogicMoveOverrideRawNonZeroCount = 0;
            _episodeLogicMoveOverrideAppliedCount = 0;
            _episodeLogicMoveOverrideMagnitudeTotal = 0f;
            _episodeDashRequestCount = 0;
            _episodeSkillRequestCount = 0;
            _episodeCombatDistanceSampleCount = 0;
            _episodeCombatDistanceInBandCount = 0;
            _episodeCombatDistanceTooCloseCount = 0;
            _episodeCombatDistanceTooFarCount = 0;
            _episodeCombatDistanceTotal = 0f;
            _episodeCombatDistanceDeviationTotal = 0f;
            _episodeAimAlignmentSampleCount = 0;
            _episodeAimAlignmentTotal = 0f;
            _episodeLeadAimAlignmentSampleCount = 0;
            _episodeLeadAimAlignmentTotal = 0f;
            _episodeTargetFireReadyCount = 0;
            _episodeTargetFireReadyFireCount = 0;
            _episodeTargetFireReadyNoFireCount = 0;
            _episodeFireBlockedMissingContextCount = 0;
            _episodeFireBlockedReloadingCount = 0;
            _episodeFireBlockedCooldownCount = 0;
            _episodeFireBlockedExpectedCooldownCount = 0;
            _episodeFireBlockedNoAmmoCount = 0;
            _episodeFireBlockedOutOfRangeCount = 0;
            _episodeReloadRequestCount = 0;
            _episodeReloadAcceptedCount = 0;
            _episodeReloadBlockedNonGunCount = 0;
            _episodeReloadBlockedNoWeaponCount = 0;
            _episodeReloadBlockedAlreadyReloadingCount = 0;
            _episodeReloadBlockedFullMagazineCount = 0;
            _episodeReloadBlockedNoReserveCount = 0;
            _episodeReloadBlockedMissingAmmoThresholdCount = 0;
            _episodeReloadBlockedMagazineThresholdCount = 0;
            _episodeReloadBlockedActionStateCount = 0;
            ResetRoomTransitionRewardState();
        }

        private void UpdateExplorationPositionSnapshot()
        {
            UpdateExplorationPositionSnapshot(transform.position);
        }

        private void UpdateExplorationPositionSnapshot(Vector3 position)
        {
            _lastExplorationPosition = position;
            _hasLastExplorationPosition = true;
        }

        private bool HasVisitedRoomZone(int roomZone)
        {
            return _visitedTrainingRoomZones.Contains(roomZone);
        }

        private bool IsRecentTrainingRoomZone(int roomZone)
        {
            return _recentTrainingRoomZones.Contains(roomZone);
        }

        private void RegisterVisitedRoomZone(int roomZone)
        {
            _visitedTrainingRoomZones.Add(roomZone);
        }

        private void RememberRecentTrainingRoomZone(int roomZone)
        {
            if (_recentTrainingRoomZones.Count > 0
                && _recentTrainingRoomZones[^1] == roomZone)
            {
                return;
            }

            _recentTrainingRoomZones.Remove(roomZone);
            _recentTrainingRoomZones.Add(roomZone);

            int maxCount = Mathf.Max(_recentRoomObjectiveAvoidCount, 0);
            while (_recentTrainingRoomZones.Count > maxCount)
            {
                _recentTrainingRoomZones.RemoveAt(0);
            }
        }

        private PlayerCombat ResolveRewardTarget(PlayerCombat visibleTarget)
        {
            if (_preferredTargetCombat != null)
            {
                return _preferredTargetCombat;
            }

            return visibleTarget;
        }

        private void RefreshRewardBaselines()
        {
            _lastSelfEffectiveHealth = _ownCombat != null ? _ownCombat.CurrentEffectiveHP : 0f;
            PlayerCombat rewardTarget = ResolveRewardTarget(_visibleTargetCombat);
            _lastTargetEffectiveHealth = rewardTarget != null ? rewardTarget.CurrentEffectiveHP : 0f;
        }

        private void ResetTrainingActors()
        {
            if (_ownCombat == null || !_ownCombat.IsServerInitialized)
            {
                return;
            }

            ResetActorForTraining(_ownCombat, _initialSelfPosition, _initialSelfRotation, _hasInitialSelfPose);

            if (_preferredTargetCombat != null && _preferredTargetCombat.IsServerInitialized)
            {
                ResetActorForTraining(_preferredTargetCombat, _initialTargetPosition, _initialTargetRotation, _hasInitialTargetPose);
            }
        }

        private static void ResetActorForTraining(PlayerCombat combat, Vector3 position, Quaternion rotation, bool hasPose)
        {
            if (combat == null)
            {
                return;
            }

            CharacterController characterController = combat.GetComponent<CharacterController>();
            bool restoreCharacterController = characterController != null && characterController.enabled;
            if (restoreCharacterController)
            {
                characterController.enabled = false;
            }

            if (hasPose)
            {
                combat.transform.SetPositionAndRotation(position, rotation);
            }

            if (restoreCharacterController)
            {
                characterController.enabled = true;
            }

            combat.ResetForPracticeTraining();

            NetworkedWeapon weapon = combat.GetComponent<NetworkedWeapon>();
            if (weapon != null && weapon.CurrentWeaponData is GunData gunData)
            {
                weapon.CurrentAmmo.Value = gunData.MagazineSize;
                weapon.TotalAmmo.Value = gunData.MaxAmmo;
            }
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
            if (_cardSystem == null) _cardSystem = GetComponent<PlayerCardSystem>();
            if (_visionSource == null) _visionSource = GetComponent<VisionSource>();
            ResolveOxygenDepletionManager();
            _playerController?.SetServerBotCommandSource(this);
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

        private void CacheInitialPosesIfNeeded(bool forceTargetPose = false)
        {
            if (!_hasInitialSelfPose)
            {
                _initialSelfPosition = transform.position;
                _initialSelfRotation = transform.rotation;
                _hasInitialSelfPose = true;
            }

            if (_preferredTargetCombat != null && (!_hasInitialTargetPose || forceTargetPose))
            {
                _initialTargetPosition = _preferredTargetCombat.transform.position;
                _initialTargetRotation = _preferredTargetCombat.transform.rotation;
                _hasInitialTargetPose = true;
            }
        }

        #endregion

        #region Helper Methods

        private float GetHealth01(PlayerCombat combat)
        {
            if (combat == null)
            {
                return 0f;
            }

            return Mathf.Clamp01(combat.HP.Value / Mathf.Max(combat.MaxHP, 0.01f));
        }

        private float GetShield01(PlayerCombat combat)
        {
            if (combat == null || combat.MaxShield <= 0f)
            {
                return 0f;
            }

            return Mathf.Clamp01(combat.Shield.Value / Mathf.Max(combat.MaxShield, 0.01f));
        }

        private float GetAmmo01(WeaponData weaponData)
        {
            if (_weapon == null || weaponData == null)
            {
                return 0f;
            }

            if (weaponData is not GunData gunData)
            {
                return 1f;
            }

            return Mathf.Clamp01(_weapon.CurrentAmmo.Value / Mathf.Max(gunData.MagazineSize, 1f));
        }

        private float GetReserveAmmo01(WeaponData weaponData)
        {
            if (_weapon == null || weaponData == null)
            {
                return 0f;
            }

            if (weaponData is not GunData gunData)
            {
                return 1f;
            }

            return Mathf.Clamp01((float)_weapon.TotalAmmo.Value / Mathf.Max(gunData.MaxAmmo, 1));
        }

        private float GetHealthNeed01()
        {
            return Mathf.Clamp01((_healthLootThreshold01 - GetHealth01(_ownCombat)) / Mathf.Max(_healthLootThreshold01, 0.01f));
        }

        private bool ShouldForceCriticalCombatRetreat(PlayerCombat visibleTarget)
        {
            if (visibleTarget == null || _ownCombat == null)
            {
                return false;
            }

            float health01 = GetHealth01(_ownCombat);
            if (health01 <= _criticalCombatRetreatHealth01)
            {
                _isCriticalCombatRetreating = true;
                return true;
            }

            if (health01 >= _criticalCombatRetreatReleaseHealth01)
            {
                _isCriticalCombatRetreating = false;
            }

            return _isCriticalCombatRetreating;
        }

        private bool ShouldForceRecentDamageRangedRetreat(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            float surfaceDistance,
            float minDistance)
        {
            if (!_rewardMapConstraintCombatMovement
                || visibleTarget == null
                || _ownCombat == null
                || weaponData == null
                || weaponData is MeleeWeaponData)
            {
                return false;
            }

            if (Time.time - _lastSelfDamageTime > RECENT_SELF_DAMAGE_RETREAT_SECONDS)
            {
                return false;
            }

            float health01 = GetHealth01(_ownCombat);
            if (health01 <= RECENT_DAMAGE_RANGED_RETREAT_HEALTH01)
            {
                return true;
            }

            return surfaceDistance < minDistance + RECENT_DAMAGE_RANGED_RETREAT_EXTRA_DISTANCE;
        }

        private float GetAmmoNeed01(WeaponData weaponData)
        {
            if (weaponData is not GunData)
            {
                return 0f;
            }

            float reserveAmmo01 = GetReserveAmmo01(weaponData);
            return Mathf.Clamp01((_ammoLootThreshold01 - reserveAmmo01) / Mathf.Max(_ammoLootThreshold01, 0.01f));
        }

        private float GetCooldown01()
        {
            if (_weapon == null)
            {
                return 0f;
            }

            return Mathf.Clamp01(_weapon.AttackCooldownRemainingTime / Mathf.Max(_weapon.AttackCooldownDuration, 0.01f));
        }

        private float GetObservationRange(WeaponData weaponData)
        {
            if (weaponData == null)
            {
                return 10f;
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
                return 0.1f;
            }

            return Mathf.Max(weaponData.Range, 0.1f);
        }

        private float GetLootBoxAttackReach(WeaponData weaponData)
        {
            float baseReach = GetFireRange(weaponData);
            return weaponData is MeleeWeaponData
                ? LOOT_BOX_MELEE_TOUCH_ATTACK_DISTANCE
                : baseReach + 0.5f;
        }

        private float GetLootBoxAttackStartDistance(WeaponData weaponData)
        {
            float baseReach = GetFireRange(weaponData);
            return weaponData is MeleeWeaponData
                ? Mathf.Max(baseReach + 0.35f, LOOT_BOX_MELEE_TOUCH_ATTACK_DISTANCE)
                : baseReach + 0.5f;
        }

        private float GetWorldObjectiveAttackReach(BotWorldObjectiveKind objectiveKind, WeaponData weaponData)
        {
            if (objectiveKind != BotWorldObjectiveKind.Mob || weaponData is MeleeWeaponData)
            {
                return GetLootBoxAttackReach(weaponData);
            }

            // 몹은 움직이는 전투 대상이라 사거리 끝에서 멈추면 투사체/LOS 오차로 발사하지 않는 교착이 생긴다.
            // 실제 사거리보다 안쪽까지 들어온 뒤 사격해 경계 멈춤을 방지한다.
            return Mathf.Max(GetFireRange(weaponData) - 1.5f, 1f);
        }

        private float GetWorldObjectiveAttackStartDistance(BotWorldObjectiveKind objectiveKind, WeaponData weaponData)
        {
            if (objectiveKind != BotWorldObjectiveKind.Mob || weaponData is MeleeWeaponData)
            {
                return GetLootBoxAttackStartDistance(weaponData);
            }

            return GetWorldObjectiveAttackReach(objectiveKind, weaponData);
        }

        private float GetFlatDistanceToWorldPoint(Vector3 worldPoint)
        {
            Vector3 toPoint = worldPoint - transform.position;
            toPoint.y = 0f;
            return toPoint.magnitude;
        }

        private float GetPreferredCombatDistance(WeaponData weaponData)
        {
            GetPreferredCombatDistanceBand(weaponData, out float minDistance, out float maxDistance);
            return (minDistance + maxDistance) * 0.5f;
        }

        private void GetPreferredCombatDistanceBand(WeaponData weaponData, out float minDistance, out float maxDistance)
        {
            if (weaponData is MeleeWeaponData meleeData)
            {
                float skillDistance = meleeData.HasSkill && meleeData.SkillData != null
                    ? GetSkillEffectiveDistance(meleeData.SkillData)
                    : 0f;
                float preferred = Mathf.Clamp(Mathf.Max(GetFireRange(weaponData) * 0.7f, skillDistance * 0.35f), 0.8f, 2.8f);
                minDistance = Mathf.Max(0.35f, preferred - 0.65f);
                maxDistance = preferred + 0.9f;
                return;
            }

            if (weaponData is GunData gunData && IsShotgunLike(gunData))
            {
                float preferred = Mathf.Clamp(GetFireRange(weaponData) * 0.35f, 2.2f, 6f);
                minDistance = Mathf.Max(1.2f, preferred - 1.25f);
                maxDistance = preferred + 1.5f;
                return;
            }

            if (_useCompactRangedCombatDistanceBand && weaponData is GunData)
            {
                // Stage07은 LootBox를 연 뒤 같은 방 또는 인접 방에서 즉시 재교전하는 단계입니다.
                // 일반 원거리 거리대(관측거리의 55%)를 그대로 쓰면 작은 실내 교전에서 과도한 후퇴가 발생해
                // 명중·피해 경험이 줄어듭니다. 실내 기준의 넓은 중거리 밴드로 전투 유지와 지표 정의를 맞춥니다.
                float compactPreferred = Mathf.Clamp(
                    GetObservationRange(weaponData) * STAGE07_COMPACT_RANGED_DISTANCE_OBSERVATION_MULTIPLIER,
                    STAGE07_COMPACT_RANGED_DISTANCE_MIN,
                    STAGE07_COMPACT_RANGED_DISTANCE_MAX);
                minDistance = Mathf.Max(2.5f, compactPreferred - STAGE07_COMPACT_RANGED_DISTANCE_BELOW);
                maxDistance = compactPreferred + STAGE07_COMPACT_RANGED_DISTANCE_ABOVE;
                return;
            }

            float rangedPreferred = Mathf.Clamp(GetObservationRange(weaponData) * 0.55f, 5f, 13f);
            minDistance = Mathf.Max(3f, rangedPreferred - 2.25f);
            maxDistance = rangedPreferred + 2.75f;
        }

        private static bool IsShotgunLike(GunData gunData)
        {
            return gunData != null && (gunData.ProjectilesPerShot > 1 || gunData.SpreadAngle >= 8f);
        }

        private string BuildPreferredDistanceBandLabel(WeaponData weaponData)
        {
            if (weaponData == null)
            {
                return "N/A";
            }

            GetPreferredCombatDistanceBand(weaponData, out float minDistance, out float maxDistance);
            return $"{minDistance:F2}-{maxDistance:F2}";
        }

        private string BuildLearningDiagnosisHint()
        {
            if (_episodeDecisionCount <= 0)
            {
                return "NoDecisions";
            }

            float visibleRate = (float)_episodeVisibleTargetDecisionCount / Mathf.Max(_episodeDecisionCount, 1);
            float noPolicyAimRate = (float)_episodeNoPolicyAimDecisionCount / Mathf.Max(_episodeVisibleTargetDecisionCount, 1);
            float fireRequestRate = (float)_episodeFireRequestCount / Mathf.Max(_episodeVisibleTargetDecisionCount, 1);
            float hitPerFire = (float)_episodeTargetHitCount / Mathf.Max(_episodeFireRequestCount, 1);
            float inBandRate = (float)_episodeCombatDistanceInBandCount / Mathf.Max(_episodeCombatDistanceSampleCount, 1);
            float tooCloseRate = (float)_episodeCombatDistanceTooCloseCount / Mathf.Max(_episodeCombatDistanceSampleCount, 1);
            float tooFarRate = (float)_episodeCombatDistanceTooFarCount / Mathf.Max(_episodeCombatDistanceSampleCount, 1);
            float invalidFireRate = (float)_episodeInvalidFireCount / Mathf.Max(_episodeFireRequestCount, 1);
            float readyNoFireRate = (float)_episodeTargetFireReadyNoFireCount / Mathf.Max(_episodeTargetFireReadyCount, 1);
            int cooldownFilteredFireAttempts = EpisodeCooldownFilteredFireAttemptCount;
            bool currentWeaponIsMelee = _episodeLastDiagnosticWeaponData is MeleeWeaponData;
            bool currentWeaponIsShotgun = _episodeLastDiagnosticWeaponData is GunData gunData && IsShotgunLike(gunData);
            bool currentWeaponIsRanged = _episodeLastDiagnosticWeaponData is GunData && !currentWeaponIsShotgun;

            if (visibleRate < 0.12f)
            {
                return "TargetDiscoveryLow:시야/탐색/스폰거리/장애물 확인";
            }

            if (noPolicyAimRate > 0.45f)
            {
                return "PolicyAimMissing:조준 액션 deadzone/분포/관측 확인";
            }

            if (fireRequestRate < 0.04f && cooldownFilteredFireAttempts <= 1 && _episodeTargetFireReadyCount > 10)
            {
                return "UnderFiring:발사 행동 보상/엔트로피/branch 확인";
            }

            if (readyNoFireRate > 0.75f
                && cooldownFilteredFireAttempts <= 1
                && _episodeTargetDamageTotal < 120f
                && _episodeTargetFireReadyCount > 10)
            {
                return "ReadyButNoFire:발사 branch 학습 신호 부족";
            }

            if (invalidFireRate > 0.6f && _episodeFireRequestCount > 10)
            {
                return ResolveDominantInvalidFireHint();
            }

            if (currentWeaponIsMelee && tooFarRate > 0.45f)
            {
                return "MeleeTooFar:근접 접근/스킬진입 보상 또는 NavMesh 유도 확인";
            }

            if ((currentWeaponIsRanged || currentWeaponIsShotgun) && tooCloseRate > 0.45f)
            {
                return "RangedTooClose:백스텝/거리유지 보상 확인";
            }

            if (inBandRate < 0.25f && _episodeCombatDistanceSampleCount > 10)
            {
                return "WeaponDistanceUnstable:무기별 거리 보상/스폰거리 확인";
            }

            if (_episodeAimAlignmentSampleCount > 10 && EpisodeAverageAimAlignment < 0.2f)
            {
                return "AimAlignmentLow:조준 관측/리드샷 보상/회전 안정화 확인";
            }

            if (_episodeLeadAimAlignmentSampleCount > 10 && EpisodeAverageLeadAimAlignment < 0.15f)
            {
                return "LeadShotLow:탄속무기 예측조준 학습 신호 확인";
            }

            if (_episodeFireRequestCount > 20 && hitPerFire < 0.03f)
            {
                return "LowHitRate:조준/탄속/Collider/무기 사거리 판정 확인";
            }

            return "NoSingleDominantCause";
        }

        private string ResolveDominantInvalidFireHint()
        {
            int maxCount = _episodeFireBlockedCooldownCount;
            string hint = "InvalidFireCooldown:쿨다운 중 난사/발사 비용 확인";

            if (_episodeFireBlockedOutOfRangeCount > maxCount)
            {
                maxCount = _episodeFireBlockedOutOfRangeCount;
                hint = "InvalidFireOutOfRange:사거리/거리유지/근접 접근 확인";
            }

            if (_episodeFireBlockedNoAmmoCount > maxCount)
            {
                maxCount = _episodeFireBlockedNoAmmoCount;
                hint = "InvalidFireNoAmmo:재장전/탄약 보급 정책 확인";
            }

            if (_episodeFireBlockedReloadingCount > maxCount)
            {
                maxCount = _episodeFireBlockedReloadingCount;
                hint = "InvalidFireReloading:재장전 중 발사 억제 확인";
            }

            if (_episodeFireBlockedMissingContextCount > maxCount)
            {
                hint = "InvalidFireMissingContext:무기/타겟 컨텍스트 확인";
            }

            return hint;
        }

        private static float SafeRatio(int numerator, int denominator)
        {
            return denominator > 0 ? (float)numerator / denominator : 0f;
        }

        private static string FormatWeaponDiagnosticLabel(WeaponData weaponData)
        {
            if (weaponData == null)
            {
                return "None";
            }

            string itemId = string.IsNullOrWhiteSpace(weaponData.ItemID) ? "NoId" : weaponData.ItemID;
            string itemName = string.IsNullOrWhiteSpace(weaponData.ItemName) ? weaponData.name : weaponData.ItemName;
            return $"{itemId}/{itemName}";
        }

        private static string GetWeaponDiagnosticCategory(WeaponData weaponData)
        {
            if (weaponData == null)
            {
                return "None";
            }

            if (weaponData is MeleeWeaponData meleeData)
            {
                return meleeData.HasSkill ? "MeleeSkill" : "Melee";
            }

            if (weaponData is GunData gunData)
            {
                if (gunData.UseBallisticTrajectory)
                {
                    return "Ballistic";
                }

                return IsShotgunLike(gunData) ? "Shotgun" : "Ranged";
            }

            return weaponData.GetType().Name;
        }

        private Vector3 ResolveCombatAimDirection(PlayerCombat visibleTarget, WeaponData weaponData, Vector3 policyAimDirection)
        {
            if (weaponData is GunData gunData && ShouldUseLeadShotAsPrimaryAim(visibleTarget, gunData, out Vector3 leadDirection))
            {
                return leadDirection;
            }

            return FlattenAndNormalize(policyAimDirection, GetDirectionToTarget(visibleTarget));
        }

        private bool TryComputeLeadShotDirection(
            PlayerCombat targetCombat,
            GunData gunData,
            out Vector3 leadDirection,
            out Vector3 leadPoint,
            out float leadTime)
        {
            leadDirection = Vector3.zero;
            leadPoint = Vector3.zero;
            leadTime = 0f;
            if (targetCombat == null || gunData == null || gunData.UseBallisticTrajectory)
            {
                return false;
            }

            float projectileSpeed = Mathf.Max(gunData.ProjectileSpeed, 0.01f);
            Vector3 targetPoint = GetTargetObservationPoint(targetCombat);
            Vector3 toTarget = targetPoint - (transform.position + Vector3.up * TARGET_AIM_HEIGHT);
            toTarget.y = 0f;
            float distance = toTarget.magnitude;
            if (distance <= 0.1f)
            {
                return false;
            }

            Vector3 targetVelocity = _trackedTargetVelocity;
            targetVelocity.y = 0f;
            leadTime = Mathf.Clamp(distance / projectileSpeed, 0f, 1.5f);
            leadPoint = targetPoint + targetVelocity * leadTime;
            leadDirection = GetDirectionToWorldPoint(leadPoint, GetDirectionToTarget(targetCombat));
            return leadDirection.sqrMagnitude > 0.0001f;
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

        private bool TryFindIncomingProjectileThreat(
            IProjectileReflectSkillData reflectSkillData,
            out IncomingProjectileThreat bestThreat)
        {
            return TryFindIncomingProjectileThreat(reflectSkillData, requireReflectable: true, out bestThreat);
        }

        private bool TryFindIncomingProjectileThreat(
            IProjectileReflectSkillData reflectSkillData,
            bool requireReflectable,
            out IncomingProjectileThreat bestThreat)
        {
            bestThreat = default;
            if (_incomingProjectileThreatSearchRadius <= 0f)
            {
                return false;
            }

            Projectile[] projectiles = FindObjectsByType<Projectile>(FindObjectsSortMode.None);
            bool foundThreat = false;
            float bestScore = float.MaxValue;
            foreach (Projectile projectile in projectiles)
            {
                if (projectile == null || !projectile.IsInitialized.Value)
                {
                    continue;
                }

                if (requireReflectable)
                {
                    if (reflectSkillData == null
                        || !projectile.CanBeReflected()
                        || !ContainsLayer(reflectSkillData.ReflectableLayers, projectile.gameObject.layer))
                    {
                        continue;
                    }
                }

                var projectileOwner = projectile.OwnerConnection.Value;
                var ownConnection = _inventory != null ? _inventory.Owner : null;
                if (projectileOwner != null && projectileOwner == ownConnection)
                {
                    continue;
                }

                Vector3 toSelf = transform.position - projectile.transform.position;
                toSelf.y = 0f;
                float distance = toSelf.magnitude;
                if (distance <= 0.01f || distance > _incomingProjectileThreatSearchRadius)
                {
                    continue;
                }

                Vector3 travelDirection = FlattenAndNormalize(projectile.GetTravelDirection(), Vector3.zero);
                if (travelDirection.sqrMagnitude <= 0.0001f)
                {
                    continue;
                }

                Vector3 directionToSelf = toSelf / distance;
                float approachDot = Vector3.Dot(travelDirection, directionToSelf);
                if (approachDot < _incomingProjectileMinApproachDot)
                {
                    continue;
                }

                float projectileSpeed = projectile.UseBallisticTrajectory.Value
                    ? projectile.CurrentVelocity.Value.magnitude
                    : projectile.Speed.Value;
                float closingSpeed = Mathf.Max(projectileSpeed * approachDot, 0.01f);
                float timeToImpact = distance / closingSpeed;
                Vector3 localDirection = transform.InverseTransformDirection(-directionToSelf);
                Vector3 localTravelDirection = transform.InverseTransformDirection(travelDirection);
                float reflectAlignment01 = reflectSkillData != null
                    ? GetReflectAlignment01(reflectSkillData, travelDirection)
                    : 0f;
                bool wouldReflect = reflectSkillData != null
                                    && WouldCurrentForwardReflectProjectileNow(reflectSkillData, projectile.transform.position, reflectAlignment01);
                float score = timeToImpact + distance * 0.02f;
                if (score >= bestScore)
                {
                    continue;
                }

                bestScore = score;
                foundThreat = true;
                bestThreat = new IncomingProjectileThreat
                {
                    Distance = distance,
                    TimeToImpact = timeToImpact,
                    LocalDirection = localDirection,
                    LocalTravelDirection = localTravelDirection,
                    ReflectAlignment01 = reflectAlignment01,
                    WouldReflectWithCurrentForward = wouldReflect
                };
            }

            return foundThreat;
        }

        private float GetReflectAlignment01(IProjectileReflectSkillData reflectSkillData, Vector3 projectileTravelDirection)
        {
            if (reflectSkillData == null)
            {
                return 0f;
            }

            Vector3 reflectForward = FlattenAndNormalize(transform.forward, Vector3.forward);
            Vector3 incomingDirection = -FlattenAndNormalize(projectileTravelDirection, Vector3.zero);
            if (incomingDirection.sqrMagnitude <= 0.0001f)
            {
                return 0f;
            }

            float halfAngle = Mathf.Max(reflectSkillData.ReflectIncomingAngle * 0.5f, 0.01f);
            float incomingAngle = Vector3.Angle(reflectForward, incomingDirection);
            return Mathf.Clamp01(1f - incomingAngle / halfAngle);
        }

        private bool WouldCurrentForwardReflectProjectileNow(
            IProjectileReflectSkillData reflectSkillData,
            Vector3 projectilePosition,
            float reflectAlignment01)
        {
            if (reflectSkillData == null || reflectAlignment01 <= 0f)
            {
                return false;
            }

            Vector3 forward = FlattenAndNormalize(transform.forward, Vector3.forward);
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            Vector3 local = projectilePosition - transform.position;
            float forwardDistance = Vector3.Dot(local, forward) - reflectSkillData.ReflectForwardOffset;
            float lateralDistance = Mathf.Abs(Vector3.Dot(local, right));
            float verticalDistance = Mathf.Abs(local.y - reflectSkillData.ReflectHeight * 0.5f);
            return forwardDistance >= 0f
                   && forwardDistance <= reflectSkillData.ReflectDistance
                   && lateralDistance <= reflectSkillData.ReflectWidth * 0.5f
                   && verticalDistance <= reflectSkillData.ReflectHeight;
        }

        private static float GetSkillEffectiveDistance(MeleeSkillData skillData)
        {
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

        private static float GetSkillEffectiveWidth(MeleeSkillData skillData)
        {
            if (skillData is IProjectileReflectSkillData reflectSkillData)
            {
                return reflectSkillData.ReflectWidth;
            }

            return skillData is IMeleeHitSkillData hitSkillData ? hitSkillData.AttackRadius * 2f : 0f;
        }

        private static float GetSkillDamageMultiplier(MeleeSkillData skillData)
        {
            if (skillData is IProjectileReflectSkillData reflectSkillData)
            {
                return reflectSkillData.ReflectDamageMultiplier;
            }

            return skillData is IMeleeHitSkillData hitSkillData ? hitSkillData.DamageMultiplier : 0f;
        }

        private static float GetSkillActiveDuration(MeleeSkillData skillData)
        {
            if (skillData == null)
            {
                return 0f;
            }

            return skillData.ActiveDuration > 0f ? skillData.ActiveDuration : skillData.AnimationDuration;
        }

        private static bool ContainsLayer(LayerMask layerMask, int layer)
        {
            return (layerMask.value & (1 << layer)) != 0;
        }

        private struct IncomingProjectileThreat
        {
            public float Distance;
            public float TimeToImpact;
            public Vector3 LocalDirection;
            public Vector3 LocalTravelDirection;
            public float ReflectAlignment01;
            public bool WouldReflectWithCurrentForward;
        }

        private static Vector3 ReadPlanarVector(ActionSegment<float> actions, int xIndex, int zIndex)
        {
            return ReadPlanarVector(actions, xIndex, zIndex, Vector3.zero);
        }

        private static Vector3 ReadMoveVector(ActionSegment<float> actions, int xIndex, int zIndex)
        {
            if (actions.Length <= Mathf.Max(xIndex, zIndex))
            {
                return Vector3.zero;
            }

            Vector3 value = new(Mathf.Clamp(actions[xIndex], -1f, 1f), 0f, Mathf.Clamp(actions[zIndex], -1f, 1f));
            return value.sqrMagnitude > 1f ? value.normalized : value;
        }

        private static Vector3 ReadPlanarVector(ActionSegment<float> actions, int xIndex, int zIndex, Vector3 fallback)
        {
            if (actions.Length <= Mathf.Max(xIndex, zIndex))
            {
                return FlattenAndNormalize(fallback, Vector3.forward);
            }

            Vector3 value = new(Mathf.Clamp(actions[xIndex], -1f, 1f), 0f, Mathf.Clamp(actions[zIndex], -1f, 1f));
            return FlattenAndNormalize(value, fallback);
        }

        private static Vector3 ReadRawPlanarVector(ActionSegment<float> actions, int xIndex, int zIndex)
        {
            if (actions.Length <= Mathf.Max(xIndex, zIndex))
            {
                return Vector3.zero;
            }

            Vector3 value = new(Mathf.Clamp(actions[xIndex], -1f, 1f), 0f, Mathf.Clamp(actions[zIndex], -1f, 1f));
            return FlattenAndNormalize(value, Vector3.zero);
        }

        private Vector3 TransformLocalPlanarDirectionToWorld(Vector3 localDirection)
        {
            localDirection = FlattenAndNormalize(localDirection, Vector3.zero);
            if (localDirection.sqrMagnitude <= 0.0001f)
            {
                return Vector3.zero;
            }

            Vector3 worldDirection = transform.TransformDirection(localDirection);
            worldDirection.y = 0f;
            return worldDirection.sqrMagnitude > 0.0001f ? worldDirection.normalized : Vector3.zero;
        }

        private Vector3 TransformWorldPlanarDirectionToLocal(Vector3 worldDirection)
        {
            worldDirection = FlattenAndNormalize(worldDirection, Vector3.zero);
            if (worldDirection.sqrMagnitude <= 0.0001f)
            {
                return Vector3.zero;
            }

            Vector3 localDirection = transform.InverseTransformDirection(worldDirection);
            localDirection.y = 0f;
            return localDirection.sqrMagnitude > 0.0001f ? localDirection.normalized : Vector3.zero;
        }

        private Vector3 ResolveCombatAimActionFrameForward(PlayerCombat visibleTarget, WeaponData weaponData, Vector3 fallbackAim)
        {
            Vector3 fallbackDirection = FlattenAndNormalize(fallbackAim, transform.forward);
            if (!_useTargetRelativeCombatAimActions || visibleTarget == null)
            {
                return fallbackDirection;
            }

            if (weaponData is GunData gunData && ShouldUseLeadShotAsPrimaryAim(visibleTarget, gunData, out Vector3 leadDirection))
            {
                return FlattenAndNormalize(leadDirection, fallbackDirection);
            }

            return FlattenAndNormalize(GetDirectionToTarget(visibleTarget), fallbackDirection);
        }

        private Vector3 TransformAimActionDirectionToWorld(Vector3 actionDirection, Vector3 frameForward, bool hasVisibleTarget)
        {
            if (!_useTargetRelativeCombatAimActions || !hasVisibleTarget)
            {
                return TransformLocalPlanarDirectionToWorld(actionDirection);
            }

            actionDirection = FlattenAndNormalize(actionDirection, Vector3.zero);
            if (actionDirection.sqrMagnitude <= 0.0001f)
            {
                return Vector3.zero;
            }

            frameForward = FlattenAndNormalize(frameForward, transform.forward);
            if (frameForward.sqrMagnitude <= 0.0001f)
            {
                frameForward = FlattenAndNormalize(transform.forward, Vector3.forward);
            }

            Vector3 frameRight = Vector3.Cross(Vector3.up, frameForward);
            frameRight.y = 0f;
            if (frameRight.sqrMagnitude <= 0.0001f)
            {
                frameRight = transform.right;
                frameRight.y = 0f;
            }

            frameRight = frameRight.sqrMagnitude > 0.0001f ? frameRight.normalized : Vector3.right;
            Vector3 worldDirection = frameRight * actionDirection.x + frameForward * actionDirection.z;
            worldDirection.y = 0f;
            return worldDirection.sqrMagnitude > 0.0001f ? worldDirection.normalized : Vector3.zero;
        }

        private Vector3 TransformWorldPlanarDirectionToAimActionFrame(
            Vector3 worldDirection,
            Vector3 frameForward,
            bool hasVisibleTarget)
        {
            if (!_useTargetRelativeCombatAimActions || !hasVisibleTarget)
            {
                return TransformWorldPlanarDirectionToLocal(worldDirection);
            }

            worldDirection = FlattenAndNormalize(worldDirection, Vector3.zero);
            if (worldDirection.sqrMagnitude <= 0.0001f)
            {
                return Vector3.zero;
            }

            frameForward = FlattenAndNormalize(frameForward, transform.forward);
            if (frameForward.sqrMagnitude <= 0.0001f)
            {
                frameForward = FlattenAndNormalize(transform.forward, Vector3.forward);
            }

            Vector3 frameRight = Vector3.Cross(Vector3.up, frameForward);
            frameRight.y = 0f;
            if (frameRight.sqrMagnitude <= 0.0001f)
            {
                frameRight = transform.right;
                frameRight.y = 0f;
            }

            frameRight = frameRight.sqrMagnitude > 0.0001f ? frameRight.normalized : Vector3.right;
            Vector3 actionDirection = new(Vector3.Dot(worldDirection, frameRight), 0f, Vector3.Dot(worldDirection, frameForward));
            return actionDirection.sqrMagnitude > 0.0001f ? actionDirection.normalized : Vector3.zero;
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

        private static bool ReadDiscrete(ActionSegment<int> actions, int index)
        {
            return actions.Length > index && actions[index] > 0;
        }

        private static BotPolicyObjectiveIntent ReadPolicyObjectiveIntent(ActionSegment<int> actions)
        {
            if (actions.Length <= DISCRETE_OBJECTIVE)
            {
                return BotPolicyObjectiveIntent.None;
            }

            int rawValue = Mathf.Clamp(actions[DISCRETE_OBJECTIVE], 0, DISCRETE_BRANCH_SIZES[DISCRETE_OBJECTIVE] - 1);
            return (BotPolicyObjectiveIntent)rawValue;
        }

        private BotPolicyObjectiveIntent ResolveStage07SupplyBridgePolicyObjectiveIntent(BotPolicyObjectiveIntent objectiveIntent)
        {
            if (!_prioritizeLootBoxRecoveryOverVisibleTarget || HasRealWeaponEquipped())
            {
                return objectiveIntent;
            }

            if (objectiveIntent is not (BotPolicyObjectiveIntent.None
                or BotPolicyObjectiveIntent.Auto
                or BotPolicyObjectiveIntent.CombatTarget))
            {
                return objectiveIntent;
            }

            // Stage07은 Hand 시작 상태에서 "장비 상자 개방 → 드랍 무기 회수 → 전투 복귀"를 학습하는 전용 브릿지입니다.
            // 무기 없는 상태에서 CombatTarget으로 흔들리면 실제 플레이 의도와 달리 맨손으로 적을 따라가며 전이가 끊깁니다.
            // 따라서 정책이 명확한 보급 목적지를 고르지 않은 경우에만 현재 전이 상태에 맞는 supply objective로 정규화합니다.
            return HasOpenedLootBoxThisEpisode() || _stage07PostLootPickupFocus
                ? BotPolicyObjectiveIntent.WeaponItem
                : BotPolicyObjectiveIntent.LootBox;
        }

        private BotPolicyObjectiveIntent ResolveVisibleCombatPriorityObjectiveIntent(
            PlayerCombat visibleTarget,
            WeaponData weaponData,
            BotPolicyObjectiveIntent objectiveIntent)
        {
            if (visibleTarget == null
                || !HasRealWeaponEquipped()
                || ShouldPrioritizeSupplyNavigation(weaponData)
                || IsMobDamageRetaliationActive())
            {
                return objectiveIntent;
            }

            if (objectiveIntent is BotPolicyObjectiveIntent.RestrictedZoneEscape or BotPolicyObjectiveIntent.Mob)
            {
                return objectiveIntent;
            }

            // 실제 무기를 들고 적을 봤다면 LootBox/탐색 의도가 남아 있어도 교전을 우선합니다.
            // 런타임 봇은 학습 정책이 흔들릴 때 LootBox 보상이 전투를 덮어쓰면 플레이어처럼 싸우지 못합니다.
            return BotPolicyObjectiveIntent.CombatTarget;
        }

        private static int ReadPolicyCardSelection(ActionSegment<int> actions)
        {
            if (actions.Length <= DISCRETE_CARD_SELECTION)
            {
                return CARD_SELECTION_NONE;
            }

            return Mathf.Clamp(actions[DISCRETE_CARD_SELECTION], 0, DISCRETE_BRANCH_SIZES[DISCRETE_CARD_SELECTION] - 1);
        }

        private void TryApplyPolicyCardSelection(int cardSelectionValue)
        {
            if (cardSelectionValue <= CARD_SELECTION_NONE || _cardSystem == null)
            {
                return;
            }

            int cardIndex = cardSelectionValue - 1;
            _cardSystem.TrySelectPreparedTrainingCardIndex(cardIndex, out _);
        }

        private void TryApplyPolicyPickupRequest(bool pickupRequested)
        {
            if (!pickupRequested)
            {
                return;
            }

            if (_ownCombat == null || _ownCombat.NetworkObject == null)
            {
                AddReward(POLICY_INVALID_PICKUP_REQUEST_PENALTY);
                return;
            }

            WeaponData weaponData = _weapon != null ? _weapon.CurrentWeaponData : null;
            if (!TryResolvePickupCandidateObservation(
                    weaponData,
                    out NetworkedItem candidateItem,
                    out BotWorldObjectiveKind candidateKind))
            {
                if (TryApplyPolicyPostLootWeaponPickupFallback())
                {
                    AddReward(POLICY_VALID_PICKUP_REQUEST_REWARD);
                    return;
                }

                AddReward(POLICY_INVALID_PICKUP_REQUEST_PENALTY);
                return;
            }

            bool pickedUp = candidateKind == BotWorldObjectiveKind.WeaponItem
                ? TryPickupDroppedWeaponForServerBot(candidateItem, POST_LOOT_WEAPON_RELAXED_PICKUP_RADIUS)
                : candidateItem.TryPickupForServerBot(_ownCombat.NetworkObject);
            if (pickedUp)
            {
                AddReward(POLICY_VALID_PICKUP_REQUEST_REWARD);
                return;
            }

            AddReward(POLICY_INVALID_PICKUP_REQUEST_PENALTY);
        }

        private static string FormatVector(Vector3 value)
        {
            return $"({value.x:F2}, {value.y:F2}, {value.z:F2})";
        }

        private int ResolveHeuristicCardSelectionAction()
        {
            if (_cardSystem == null
                || !_cardSystem.TryResolveTrainingAutoSelectCardIndex(out int cardIndex)
                || cardIndex < 0)
            {
                return CARD_SELECTION_NONE;
            }

            return Mathf.Clamp(cardIndex + 1, CARD_SELECTION_NONE, DISCRETE_BRANCH_SIZES[DISCRETE_CARD_SELECTION] - 1);
        }

        private bool TryApplyPolicyPostLootWeaponPickupFallback()
        {
            if (!_prioritizeLootBoxRecoveryOverVisibleTarget
                || HasRealWeaponEquipped()
                || _ownCombat == null
                || _ownCombat.NetworkObject == null)
            {
                return false;
            }

            float pickupRadius = Mathf.Max(POST_LOOT_WEAPON_RELAXED_PICKUP_RADIUS, _consumablePickupRadius);
            return BotWorldObjectiveUtility.TryPickupUsefulWorldItemsNearby(
                _ownCombat.NetworkObject,
                _inventory,
                _ownCombat,
                _weapon,
                pickupRadius,
                _ignoredDepletedWeaponItemObjectId,
                includeWeaponItems: true);
        }

        private bool ShouldHeuristicRequestPickup(WeaponData weaponData)
        {
            if (_prioritizeLootBoxRecoveryOverVisibleTarget
                && !HasRealWeaponEquipped())
            {
                if (_stage07PostLootPickupFocus)
                {
                    return true;
                }

                if (HasOpenedLootBoxThisEpisode()
                    && TryResolvePostLootWeaponPickupCandidate(ResolveOxygenDepletionManager(), out _))
                {
                    return true;
                }
            }

            return TryResolvePickupCandidateObservation(weaponData, out _, out _);
        }

        private bool ShouldInferStage07PostLootWeaponPickupRequest(WeaponData weaponData)
        {
            if (!_prioritizeLootBoxRecoveryOverVisibleTarget
                || HasRealWeaponEquipped()
                || (!HasOpenedLootBoxThisEpisode() && !_stage07PostLootPickupFocus))
            {
                return false;
            }

            // Stage07 정책이 상자 개방까지 수행한 뒤 pickup branch만 희소하게 누락하면,
            // 실제 무기 회수 전이가 끊겨 전투 복귀 학습이 무효화됩니다.
            // 전역 자동 픽업이 아니라 "이미 상자를 열었거나 post-loot 집중 학습 상태인" 짧은 전이 구간에서만
            // pickup 요청으로 해석하며, 실제 회수 가능 여부는 TryApplyPolicyPickupRequest의 후보/거리 검증에 맡깁니다.
            return true;
        }

        private void WriteCommandToActions(BotCommandFrame commandFrame, ActionBuffers actionsOut)
        {
            ActionSegment<float> continuousActions = actionsOut.ContinuousActions;
            ActionSegment<int> discreteActions = actionsOut.DiscreteActions;

            if (continuousActions.Length >= CONTINUOUS_ACTION_COUNT)
            {
                WeaponData weaponData = _weapon != null ? _weapon.CurrentWeaponData : null;
                PlayerCombat visibleTarget = RefreshVisibleTarget(weaponData);
                Vector3 aimActionFrameForward = ResolveCombatAimActionFrameForward(
                    visibleTarget,
                    weaponData,
                    commandFrame.AimDirection);
                Vector3 aimActionDirection = TransformWorldPlanarDirectionToAimActionFrame(
                    commandFrame.AimDirection,
                    aimActionFrameForward,
                    visibleTarget != null);
                continuousActions[CONTINUOUS_MOVE_X] = commandFrame.MoveDirection.x;
                continuousActions[CONTINUOUS_MOVE_Z] = commandFrame.MoveDirection.z;
                continuousActions[CONTINUOUS_AIM_X] = aimActionDirection.x;
                continuousActions[CONTINUOUS_AIM_Z] = aimActionDirection.z;
                continuousActions[CONTINUOUS_BALLISTIC_CHARGE] = commandFrame.BallisticChargeNormalized * 2f - 1f;
            }

            if (discreteActions.Length >= DISCRETE_BRANCH_SIZES.Length)
            {
                bool canWriteFireAction = commandFrame.FirePressed || commandFrame.FireHeld;
                if (canWriteFireAction)
                {
                    WeaponData weaponData = _weapon != null ? _weapon.CurrentWeaponData : null;
                    PlayerCombat visibleTarget = RefreshVisibleTarget(weaponData);
                    canWriteFireAction = CanSelectFireAction(weaponData, visibleTarget);
                }

                discreteActions[DISCRETE_FIRE] = canWriteFireAction ? 1 : 0;
                discreteActions[DISCRETE_DASH] = _allowDashAction && commandFrame.DashPressed ? 1 : 0;
                discreteActions[DISCRETE_RELOAD] = _allowReloadAction && commandFrame.ReloadPressed ? 1 : 0;
                discreteActions[DISCRETE_DROP_WEAPON] = commandFrame.DropWeaponPressed ? 1 : 0;
                discreteActions[DISCRETE_AIM] = commandFrame.AimHeld ? 1 : 0;
                discreteActions[DISCRETE_SKILL] = commandFrame.SkillHeld || commandFrame.SkillPressed ? 1 : 0;
                discreteActions[DISCRETE_OBJECTIVE] = Mathf.Clamp(
                    commandFrame.ObjectiveIntentValue,
                    0,
                    DISCRETE_BRANCH_SIZES[DISCRETE_OBJECTIVE] - 1);
            }

            if (discreteActions.Length > DISCRETE_CARD_SELECTION)
            {
                discreteActions[DISCRETE_CARD_SELECTION] = ResolveHeuristicCardSelectionAction();
            }

            if (discreteActions.Length > DISCRETE_PICKUP)
            {
                WeaponData weaponData = _weapon != null ? _weapon.CurrentWeaponData : null;
                discreteActions[DISCRETE_PICKUP] = ShouldHeuristicRequestPickup(weaponData) ? 1 : 0;
            }
        }

        #endregion
    }
}
