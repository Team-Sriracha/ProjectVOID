using UnityEngine;

namespace ProjectVoid.Bots.Items
{
    /// <summary>
    /// ItemData를 봇/ML 공용 feature로 변환합니다.
    /// </summary>
    public static class BotItemFeatureExtractor
    {
        #region Constants

        private const float DAMAGE_NORMALIZER = 120f;
        private const float DPS_NORMALIZER = 180f;
        private const float RANGE_NORMALIZER = 35f;
        private const float PROJECTILE_SPEED_NORMALIZER = 60f;
        private const float RELOAD_TIME_NORMALIZER = 5f;
        private const float MAGAZINE_NORMALIZER = 120f;
        private const float SPREAD_NORMALIZER = 45f;
        private const float EXPLOSION_RADIUS_NORMALIZER = 10f;
        private const float DEFENSE_NORMALIZER = 150f;
        private const float HEAL_NORMALIZER = 100f;
        private const float AMMO_NORMALIZER = 180f;

        #endregion

        #region Public Methods

        /// <summary>
        /// 아이템 데이터를 feature로 변환합니다. 미지원 아이템은 안전한 fallback feature를 반환합니다.
        /// </summary>
        public static BotItemFeature Extract(global::ItemData itemData)
        {
            if (itemData == null)
            {
                return default;
            }

            return itemData switch
            {
                global::GunData gunData => ExtractGun(gunData),
                global::MeleeWeaponData meleeWeaponData => ExtractMelee(meleeWeaponData),
                global::WeaponData weaponData => ExtractWeapon(weaponData),
                global::ArmorItemData armorItemData => ExtractArmor(armorItemData),
                global::UsableItemData usableItemData => ExtractUsable(usableItemData),
                global::ConsumableItemData consumableItemData => ExtractConsumable(consumableItemData),
                _ => CreateUnknown(itemData)
            };
        }

        #endregion

        #region Extractors

        private static BotItemFeature ExtractGun(global::GunData gunData)
        {
            BotItemCapabilityFlags flags = BotItemCapabilityFlags.RangedWeapon;
            flags |= gunData.UseBallisticTrajectory ? BotItemCapabilityFlags.Ballistic : BotItemCapabilityFlags.None;
            flags |= gunData.FireMode == global::FireMode.FullAuto ? BotItemCapabilityFlags.FullAuto : BotItemCapabilityFlags.SemiAuto;
            flags |= gunData.ExplosionRadius > 0f ? BotItemCapabilityFlags.AreaDenial : BotItemCapabilityFlags.None;

            float attackDelay = Mathf.Max(gunData.AttackDelay, 0.01f);
            float totalDamage = Mathf.Max(gunData.TotalDamage, 0f);
            float dps = totalDamage / attackDelay;
            float preferredRange = Mathf.Max(gunData.AimFOVRange, gunData.Range * 0.7f);

            return new BotItemFeature(
                gunData.ItemID,
                global::ItemType.Weapon,
                flags,
                Normalize(totalDamage, DAMAGE_NORMALIZER),
                Normalize(dps, DPS_NORMALIZER),
                Normalize(gunData.Range, RANGE_NORMALIZER),
                Normalize(gunData.ProjectileSpeed, PROJECTILE_SPEED_NORMALIZER),
                Normalize(gunData.ReloadTime, RELOAD_TIME_NORMALIZER),
                Normalize(gunData.MagazineSize, MAGAZINE_NORMALIZER),
                Normalize(gunData.SpreadAngle, SPREAD_NORMALIZER),
                Normalize(gunData.ExplosionRadius, EXPLOSION_RADIUS_NORMALIZER),
                preferredRange01: Normalize(preferredRange, RANGE_NORMALIZER),
                requiresAim: true,
                requiresLineOfSight: !gunData.UseBallisticTrajectory);
        }

        private static BotItemFeature ExtractMelee(global::MeleeWeaponData meleeWeaponData)
        {
            BotItemCapabilityFlags flags = BotItemCapabilityFlags.MeleeWeapon;
            flags |= meleeWeaponData.HasSkill ? BotItemCapabilityFlags.Mobility : BotItemCapabilityFlags.None;
            flags |= meleeWeaponData.AppliedStatusEffect != global::StatusEffectType.None ? BotItemCapabilityFlags.CrowdControl : BotItemCapabilityFlags.None;

            float attackDelay = Mathf.Max(meleeWeaponData.AttackDelay, 0.01f);
            float totalDamage = Mathf.Max(meleeWeaponData.TotalDamage, 0f);
            float dps = totalDamage / attackDelay;

            return new BotItemFeature(
                meleeWeaponData.ItemID,
                global::ItemType.Weapon,
                flags,
                Normalize(totalDamage, DAMAGE_NORMALIZER),
                Normalize(dps, DPS_NORMALIZER),
                Normalize(meleeWeaponData.Range, RANGE_NORMALIZER),
                preferredRange01: Normalize(meleeWeaponData.Range * 0.85f, RANGE_NORMALIZER),
                requiresAim: true,
                requiresLineOfSight: true);
        }

        private static BotItemFeature ExtractWeapon(global::WeaponData weaponData)
        {
            float attackDelay = Mathf.Max(weaponData.AttackDelay, 0.01f);
            float totalDamage = Mathf.Max(weaponData.TotalDamage, 0f);
            return new BotItemFeature(
                weaponData.ItemID,
                global::ItemType.Weapon,
                BotItemCapabilityFlags.UnknownUtility,
                Normalize(totalDamage, DAMAGE_NORMALIZER),
                Normalize(totalDamage / attackDelay, DPS_NORMALIZER),
                Normalize(weaponData.Range, RANGE_NORMALIZER),
                preferredRange01: Normalize(weaponData.Range * 0.7f, RANGE_NORMALIZER),
                requiresAim: true,
                requiresLineOfSight: true);
        }

        private static BotItemFeature ExtractArmor(global::ArmorItemData armorItemData)
        {
            return new BotItemFeature(
                armorItemData.ItemID,
                global::ItemType.Armor,
                BotItemCapabilityFlags.None,
                defense01: Normalize(armorItemData.Defense, DEFENSE_NORMALIZER));
        }

        private static BotItemFeature ExtractUsable(global::UsableItemData usableItemData)
        {
            BotItemCapabilityFlags flags = BotItemCapabilityFlags.None;
            flags |= usableItemData.IsThrowable ? BotItemCapabilityFlags.Throwable : BotItemCapabilityFlags.None;
            flags |= usableItemData.IsDeployable ? BotItemCapabilityFlags.Deployable : BotItemCapabilityFlags.None;
            flags |= usableItemData.IsSecurityCameraDeployable ? BotItemCapabilityFlags.VisionUtility : BotItemCapabilityFlags.None;
            flags |= usableItemData.UsesImmediateActivation ? BotItemCapabilityFlags.ImmediateActivation : BotItemCapabilityFlags.None;
            flags |= usableItemData.UsesReleaseAim ? BotItemCapabilityFlags.ReleaseAim : BotItemCapabilityFlags.None;
            flags |= usableItemData.ExplosionRadius > 0f || usableItemData.DeployableRadius > 0f ? BotItemCapabilityFlags.AreaDenial : BotItemCapabilityFlags.None;
            flags |= usableItemData.StatusEffect != null && usableItemData.StatusEffect.EffectType != global::StatusEffectType.None
                ? BotItemCapabilityFlags.CrowdControl
                : BotItemCapabilityFlags.None;

            float preferredRange = Mathf.Max(usableItemData.MaxRange, usableItemData.DeployableForwardDistance);
            return new BotItemFeature(
                usableItemData.ItemID,
                global::ItemType.Usable,
                flags,
                Normalize(usableItemData.Damage, DAMAGE_NORMALIZER),
                range01: Normalize(usableItemData.MaxRange, RANGE_NORMALIZER),
                projectileSpeed01: Normalize(usableItemData.LaunchSpeed, PROJECTILE_SPEED_NORMALIZER),
                explosionRadius01: Normalize(Mathf.Max(usableItemData.ExplosionRadius, usableItemData.DeployableRadius), EXPLOSION_RADIUS_NORMALIZER),
                selfRisk01: usableItemData.ExplosionRadius > 0f ? 0.35f : 0f,
                preferredRange01: Normalize(preferredRange, RANGE_NORMALIZER),
                requiresAim: usableItemData.UsesReleaseAim,
                requiresLineOfSight: usableItemData.IsDeployable && !usableItemData.IsSecurityCameraDeployable);
        }

        private static BotItemFeature ExtractConsumable(global::ConsumableItemData consumableItemData)
        {
            BotItemCapabilityFlags flags = consumableItemData.ConsumableType == global::ConsumableType.Health
                ? BotItemCapabilityFlags.Healing
                : BotItemCapabilityFlags.AmmoSupply;

            return new BotItemFeature(
                consumableItemData.ItemID,
                global::ItemType.Consumable,
                flags,
                healAmount01: consumableItemData.ConsumableType == global::ConsumableType.Health
                    ? Normalize(consumableItemData.Amount, HEAL_NORMALIZER)
                    : 0f,
                ammoAmount01: consumableItemData.ConsumableType == global::ConsumableType.Ammo
                    ? Normalize(consumableItemData.Amount, AMMO_NORMALIZER)
                    : 0f);
        }

        private static BotItemFeature CreateUnknown(global::ItemData itemData)
        {
            return new BotItemFeature(
                itemData.ItemID,
                itemData.ItemType,
                BotItemCapabilityFlags.UnknownUtility);
        }

        #endregion

        #region Helper Methods

        private static float Normalize(float value, float normalizer)
        {
            if (normalizer <= 0f)
            {
                return 0f;
            }

            return Mathf.Clamp01(Mathf.Max(0f, value) / normalizer);
        }

        #endregion
    }
}
