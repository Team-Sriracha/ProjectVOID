using UnityEngine;

namespace ProjectVoid.Bots
{
    /// <summary>
    /// 사람 입력, 규칙 기반 AI, ML 정책이 공통으로 사용하는 봇 명령 프레임입니다.
    /// </summary>
    public struct BotCommandFrame
    {
        #region Constants

        public const int OBJECTIVE_INTENT_NONE = 0;
        public const int OBJECTIVE_INTENT_COMBAT_TARGET = 1;
        public const int OBJECTIVE_INTENT_EXPLORATION = 2;
        public const int OBJECTIVE_INTENT_LOOT_BOX = 3;
        public const int OBJECTIVE_INTENT_WEAPON_ITEM = 4;
        public const int OBJECTIVE_INTENT_ARMOR_ITEM = 5;
        public const int OBJECTIVE_INTENT_CONSUMABLE_ITEM = 6;
        public const int OBJECTIVE_INTENT_MOB = 7;
        public const int OBJECTIVE_INTENT_ROOM_TRANSITION = 8;
        public const int OBJECTIVE_INTENT_RESTRICTED_ZONE_ESCAPE = 9;
        public const int OBJECTIVE_INTENT_MAX = OBJECTIVE_INTENT_RESTRICTED_ZONE_ESCAPE;

        #endregion

        #region Static Fields

        public static readonly BotCommandFrame Empty = new(Vector3.zero, Vector3.forward);

        #endregion

        #region Properties

        public Vector3 MoveDirection { get; }
        public Vector3 AimDirection { get; }
        public Vector3 AimWorldPoint { get; }
        public bool HasAimWorldPoint { get; }
        public bool DashPressed { get; }
        public bool AimHeld { get; }
        public bool FireHeld { get; }
        public bool FirePressed { get; }
        public bool ReloadPressed { get; }
        public bool DropWeaponPressed { get; }
        public bool SkillHeld { get; }
        public bool SkillPressed { get; }
        public bool SkillReleased { get; }
        public float BallisticChargeNormalized { get; }
        public int ObjectiveIntentValue { get; }

        #endregion

        #region Constructors

        public BotCommandFrame(
            Vector3 moveDirection,
            Vector3 aimDirection,
            Vector3 aimWorldPoint = default,
            bool hasAimWorldPoint = false,
            bool dashPressed = false,
            bool aimHeld = false,
            bool fireHeld = false,
            bool firePressed = false,
            bool reloadPressed = false,
            bool skillHeld = false,
            bool skillPressed = false,
            bool skillReleased = false,
            float ballisticChargeNormalized = 1f,
            bool dropWeaponPressed = false,
            int objectiveIntentValue = OBJECTIVE_INTENT_NONE)
        {
            MoveDirection = FlattenAndNormalize(moveDirection);
            AimDirection = FlattenAndNormalize(aimDirection, Vector3.forward);
            AimWorldPoint = aimWorldPoint;
            HasAimWorldPoint = hasAimWorldPoint;
            DashPressed = dashPressed;
            AimHeld = aimHeld;
            FireHeld = fireHeld;
            FirePressed = firePressed;
            ReloadPressed = reloadPressed;
            DropWeaponPressed = dropWeaponPressed;
            SkillHeld = skillHeld;
            SkillPressed = skillPressed;
            SkillReleased = skillReleased;
            BallisticChargeNormalized = Mathf.Clamp01(ballisticChargeNormalized);
            ObjectiveIntentValue = Mathf.Clamp(objectiveIntentValue, OBJECTIVE_INTENT_NONE, OBJECTIVE_INTENT_MAX);
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// 주어진 이동/조준 방향만 사용하는 기본 명령을 생성합니다.
        /// </summary>
        public static BotCommandFrame CreateMovement(Vector3 moveDirection, Vector3 aimDirection)
        {
            return new BotCommandFrame(moveDirection, aimDirection);
        }

        #endregion

        #region Helper Methods

        private static Vector3 FlattenAndNormalize(Vector3 value)
        {
            return FlattenAndNormalize(value, Vector3.zero);
        }

        private static Vector3 FlattenAndNormalize(Vector3 value, Vector3 fallback)
        {
            value.y = 0f;
            if (value.sqrMagnitude <= 0.0001f)
            {
                fallback.y = 0f;
                return fallback.sqrMagnitude > 0.0001f ? fallback.normalized : Vector3.zero;
            }

            return value.normalized;
        }

        #endregion
    }
}
