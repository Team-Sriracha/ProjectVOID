using UnityEngine;

namespace ProjectVoid.Bots
{
    /// <summary>
    /// 전투 정책이 명령을 계산할 때 사용하는 현재 상황 정보입니다.
    /// </summary>
    public struct BotCombatContext
    {
        #region Properties

        public Vector3 SelfPosition { get; }
        public Vector3 SelfForward { get; }
        public float Health01 { get; }
        public float Ammo01 { get; }
        public bool CanFire { get; }
        public bool CanDash { get; }
        public bool IsReloading { get; }
        public Vector3 TargetPosition { get; }
        public Vector3 TargetVelocity { get; }
        public float TargetHealth01 { get; }
        public bool HasVisibleTarget { get; }
        public float PreferredRange { get; }
        public float MaxWeaponRange { get; }
        public float Time { get; }

        public Vector3 FlatToTarget
        {
            get
            {
                Vector3 toTarget = TargetPosition - SelfPosition;
                toTarget.y = 0f;
                return toTarget;
            }
        }

        public float TargetDistance => FlatToTarget.magnitude;

        #endregion

        #region Constructors

        public BotCombatContext(
            Vector3 selfPosition,
            Vector3 selfForward,
            float health01,
            float ammo01,
            bool canFire,
            bool canDash,
            bool isReloading,
            Vector3 targetPosition,
            Vector3 targetVelocity,
            float targetHealth01,
            bool hasVisibleTarget,
            float preferredRange,
            float maxWeaponRange,
            float time)
        {
            SelfPosition = selfPosition;
            SelfForward = Flatten(selfForward, Vector3.forward);
            Health01 = Mathf.Clamp01(health01);
            Ammo01 = Mathf.Clamp01(ammo01);
            CanFire = canFire;
            CanDash = canDash;
            IsReloading = isReloading;
            TargetPosition = targetPosition;
            TargetVelocity = targetVelocity;
            TargetHealth01 = Mathf.Clamp01(targetHealth01);
            HasVisibleTarget = hasVisibleTarget;
            PreferredRange = Mathf.Max(0.1f, preferredRange);
            MaxWeaponRange = Mathf.Max(PreferredRange, maxWeaponRange);
            Time = time;
        }

        #endregion

        #region Helper Methods

        private static Vector3 Flatten(Vector3 value, Vector3 fallback)
        {
            value.y = 0f;
            if (value.sqrMagnitude <= 0.0001f)
            {
                fallback.y = 0f;
                return fallback.sqrMagnitude > 0.0001f ? fallback.normalized : Vector3.forward;
            }

            return value.normalized;
        }

        #endregion
    }
}
