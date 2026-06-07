using UnityEngine;

namespace ProjectVoid.Bots.Items
{
    /// <summary>
    /// 아이템 feature와 봇 상태를 기반으로 루팅 가치를 계산합니다.
    /// </summary>
    public static class BotItemEvaluator
    {
        #region Public Methods

        /// <summary>
        /// 아이템 데이터를 직접 평가합니다.
        /// </summary>
        public static BotItemEvaluationResult Evaluate(global::ItemData itemData, BotItemEvaluationContext context)
        {
            return Evaluate(BotItemFeatureExtractor.Extract(itemData), context);
        }

        /// <summary>
        /// 추출된 feature를 평가합니다.
        /// </summary>
        public static BotItemEvaluationResult Evaluate(BotItemFeature feature, BotItemEvaluationContext context)
        {
            float score = feature.ItemType switch
            {
                global::ItemType.Weapon => EvaluateWeapon(feature, context),
                global::ItemType.Armor => EvaluateArmor(feature, context),
                global::ItemType.Usable => EvaluateUsable(feature, context),
                global::ItemType.Consumable => EvaluateConsumable(feature, context),
                _ => feature.Has(BotItemCapabilityFlags.UnknownUtility) ? 0.1f : 0f
            };

            return new BotItemEvaluationResult(feature, score);
        }

        #endregion

        #region Helper Methods

        private static float EvaluateWeapon(BotItemFeature feature, BotItemEvaluationContext context)
        {
            float upgradeValue = Mathf.Max(0f, feature.Dps01 - context.CurrentWeaponDps01);
            float noWeaponBonus = context.HasWeapon ? 0f : 0.75f;
            float rangeValue = feature.Range01 * 0.2f;
            float riskPenalty = feature.SelfRisk01 * 0.2f;
            return Mathf.Clamp01(noWeaponBonus + upgradeValue * 0.8f + rangeValue - riskPenalty);
        }

        private static float EvaluateArmor(BotItemFeature feature, BotItemEvaluationContext context)
        {
            float upgradeValue = Mathf.Max(0f, feature.Defense01 - context.CurrentArmorDefense01);
            return Mathf.Clamp01(upgradeValue * 0.9f + context.SurvivalBias01 * 0.2f);
        }

        private static float EvaluateUsable(BotItemFeature feature, BotItemEvaluationContext context)
        {
            float utility = 0f;
            utility += feature.Has(BotItemCapabilityFlags.AreaDenial) ? 0.25f : 0f;
            utility += feature.Has(BotItemCapabilityFlags.CrowdControl) ? 0.2f : 0f;
            utility += feature.Has(BotItemCapabilityFlags.VisionUtility) ? 0.15f : 0f;
            utility += feature.Has(BotItemCapabilityFlags.Mobility) ? 0.15f : 0f;
            utility += feature.Damage01 * 0.35f;
            utility += feature.Range01 * 0.15f;
            utility -= feature.SelfRisk01 * Mathf.Lerp(0.1f, 0.35f, context.Health01 < 0.35f ? 1f : 0f);
            return Mathf.Clamp01(utility * Mathf.Lerp(0.75f, 1.25f, context.LootGreed01));
        }

        private static float EvaluateConsumable(BotItemFeature feature, BotItemEvaluationContext context)
        {
            float healthNeed = 1f - context.Health01;
            float ammoNeed = 1f - context.Ammo01;
            float healScore = feature.HealAmount01 * healthNeed * Mathf.Lerp(0.8f, 1.4f, context.SurvivalBias01);
            float ammoScore = feature.AmmoAmount01 * ammoNeed * (context.HasWeapon ? 1f : 0.35f);
            return Mathf.Clamp01(healScore + ammoScore);
        }

        #endregion
    }
}
