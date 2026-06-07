namespace ProjectVoid.Bots.Items
{
    /// <summary>
    /// 봇이 아이템 가치를 계산할 때 사용하는 현재 상태입니다.
    /// </summary>
    public struct BotItemEvaluationContext
    {
        #region Properties

        public float Health01 { get; }
        public float Ammo01 { get; }
        public bool HasWeapon { get; }
        public float CurrentWeaponDps01 { get; }
        public float CurrentArmorDefense01 { get; }
        public float EnemyPressure01 { get; }
        public float LootGreed01 { get; }
        public float SurvivalBias01 { get; }

        #endregion

        #region Constructors

        public BotItemEvaluationContext(
            float health01,
            float ammo01,
            bool hasWeapon,
            float currentWeaponDps01,
            float currentArmorDefense01,
            float enemyPressure01,
            float lootGreed01,
            float survivalBias01)
        {
            Health01 = UnityEngine.Mathf.Clamp01(health01);
            Ammo01 = UnityEngine.Mathf.Clamp01(ammo01);
            HasWeapon = hasWeapon;
            CurrentWeaponDps01 = UnityEngine.Mathf.Clamp01(currentWeaponDps01);
            CurrentArmorDefense01 = UnityEngine.Mathf.Clamp01(currentArmorDefense01);
            EnemyPressure01 = UnityEngine.Mathf.Clamp01(enemyPressure01);
            LootGreed01 = UnityEngine.Mathf.Clamp01(lootGreed01);
            SurvivalBias01 = UnityEngine.Mathf.Clamp01(survivalBias01);
        }

        #endregion
    }
}
