using UnityEngine;

namespace ProjectVoid.Bots
{
    /// <summary>
    /// ML 모델이 없을 때도 즉시 동작하는 규칙 기반 전투 정책입니다.
    /// </summary>
    public static class RulesCombatPolicy
    {
        #region Constants

        private const float MIN_FIRE_DISTANCE = 0.5f;
        private const float STRAFE_SWITCH_INTERVAL = 1.35f;
        private const float REACQUIRE_DISTANCE_RATIO = 0.55f;
        private const float REACQUIRE_STRAFE_WEIGHT = 0.25f;

        #endregion

        #region Public Methods

        /// <summary>
        /// 현재 전투 상황과 난이도 설정을 바탕으로 봇 명령을 계산합니다.
        /// </summary>
        public static BotCommandFrame Evaluate(BotCombatContext context, BotDifficultyProfile difficultyProfile)
        {
            Vector3 toTarget = context.FlatToTarget;
            Vector3 aimDirection = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : context.SelfForward;

            if (!context.HasVisibleTarget)
            {
                return CreateReacquireCommand(context, aimDirection);
            }

            aimDirection = ApplyAimError(aimDirection, difficultyProfile, context.Time);

            float distance = Mathf.Max(context.TargetDistance, MIN_FIRE_DISTANCE);
            float preferredRange = Mathf.Max(context.PreferredRange, MIN_FIRE_DISTANCE);
            Vector3 moveDirection = CalculateMoveDirection(context, difficultyProfile, aimDirection, distance, preferredRange);
            bool shouldReload = context.Ammo01 <= 0.05f && !context.IsReloading;
            bool inRange = distance <= Mathf.Max(context.MaxWeaponRange, preferredRange);
            float confidence = CalculateFireConfidence(context, difficultyProfile, distance, preferredRange, inRange);
            bool fire = context.CanFire && !shouldReload && confidence >= GetFireThreshold(difficultyProfile);
            bool dash = context.CanDash && ShouldDash(context, difficultyProfile, distance, preferredRange);

            return new BotCommandFrame(
                moveDirection,
                aimDirection,
                aimHeld: true,
                fireHeld: fire,
                firePressed: fire,
                reloadPressed: shouldReload,
                dashPressed: dash,
                ballisticChargeNormalized: 1f);
        }

        #endregion

        #region Helper Methods

        private static BotCommandFrame CreateReacquireCommand(BotCombatContext context, Vector3 aimDirection)
        {
            float distance = Mathf.Max(context.TargetDistance, MIN_FIRE_DISTANCE);
            float preferredRange = Mathf.Max(context.PreferredRange, MIN_FIRE_DISTANCE);
            Vector3 moveDirection = CalculateReacquireMoveDirection(context, aimDirection, distance, preferredRange);
            bool shouldReload = context.Ammo01 <= 0.05f && !context.IsReloading;

            return new BotCommandFrame(
                moveDirection,
                aimDirection,
                aimHeld: true,
                reloadPressed: shouldReload,
                ballisticChargeNormalized: 1f);
        }

        private static Vector3 CalculateReacquireMoveDirection(
            BotCombatContext context,
            Vector3 aimDirection,
            float distance,
            float preferredRange)
        {
            Vector3 approachDirection = distance > preferredRange * REACQUIRE_DISTANCE_RATIO
                ? aimDirection
                : -aimDirection;
            Vector3 strafe = new(-aimDirection.z, 0f, aimDirection.x);
            float strafeSign = Mathf.FloorToInt(context.Time / STRAFE_SWITCH_INTERVAL) % 2 == 0 ? 1f : -1f;
            Vector3 desired = approachDirection + strafe * (REACQUIRE_STRAFE_WEIGHT * strafeSign);
            return desired.sqrMagnitude > 0.0001f ? desired.normalized : Vector3.zero;
        }

        private static Vector3 CalculateMoveDirection(
            BotCombatContext context,
            BotDifficultyProfile difficultyProfile,
            Vector3 aimDirection,
            float distance,
            float preferredRange)
        {
            float distanceError = distance - preferredRange;
            Vector3 radial = distanceError > 0f ? aimDirection : -aimDirection;
            Vector3 strafe = new(-aimDirection.z, 0f, aimDirection.x);
            float strafeSign = Mathf.FloorToInt(context.Time / STRAFE_SWITCH_INTERVAL) % 2 == 0 ? 1f : -1f;
            float strafeWeight = difficultyProfile != null ? difficultyProfile.StrafePreference : 0.5f;
            float radialWeight = Mathf.Clamp01(Mathf.Abs(distanceError) / preferredRange);
            Vector3 desired = radial * radialWeight + strafe * (strafeWeight * strafeSign);
            return desired.sqrMagnitude > 0.0001f ? desired.normalized : Vector3.zero;
        }

        private static Vector3 ApplyAimError(Vector3 aimDirection, BotDifficultyProfile difficultyProfile, float time)
        {
            float errorDegrees = difficultyProfile != null ? difficultyProfile.AimErrorDegrees : 0f;
            if (errorDegrees <= 0.01f)
            {
                return aimDirection;
            }

            float noise = Mathf.PerlinNoise(time * 0.73f, 0.37f) * 2f - 1f;
            Quaternion errorRotation = Quaternion.Euler(0f, noise * errorDegrees, 0f);
            return (errorRotation * aimDirection).normalized;
        }

        private static float CalculateFireConfidence(
            BotCombatContext context,
            BotDifficultyProfile difficultyProfile,
            float distance,
            float preferredRange,
            bool inRange)
        {
            if (!inRange || context.Ammo01 <= 0.05f)
            {
                return 0f;
            }

            float distanceScore = 1f - Mathf.Clamp01(Mathf.Abs(distance - preferredRange) / Mathf.Max(preferredRange, 0.1f));
            float aggression = difficultyProfile != null ? difficultyProfile.Aggression : 0.5f;
            return Mathf.Clamp01(distanceScore * 0.7f + aggression * 0.3f);
        }

        private static float GetFireThreshold(BotDifficultyProfile difficultyProfile)
        {
            return difficultyProfile != null ? difficultyProfile.FireConfidenceThreshold : 0.5f;
        }

        private static bool ShouldDash(
            BotCombatContext context,
            BotDifficultyProfile difficultyProfile,
            float distance,
            float preferredRange)
        {
            if (difficultyProfile == null || difficultyProfile.DashPreference <= 0.01f)
            {
                return false;
            }

            if (context.Health01 > 0.35f && distance >= preferredRange * 0.6f)
            {
                return false;
            }

            float dashRoll = Mathf.PerlinNoise(context.Time * 0.41f, 0.81f);
            return dashRoll < difficultyProfile.DashPreference * 0.15f;
        }

        #endregion
    }
}
