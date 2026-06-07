using UnityEngine;

namespace ProjectVoid.Bots.Items
{
    /// <summary>
    /// 아이템을 ML 관측과 규칙 기반 평가에 사용할 고정 길이 특징으로 변환한 결과입니다.
    /// </summary>
    public struct BotItemFeature
    {
        #region Constants

        public const int FEATURE_LENGTH = 32;

        #endregion

        #region Properties

        public string ItemId { get; }
        public global::ItemType ItemType { get; }
        public BotItemCapabilityFlags Capabilities { get; }
        public float Damage01 { get; }
        public float Dps01 { get; }
        public float Range01 { get; }
        public float ProjectileSpeed01 { get; }
        public float ReloadTime01 { get; }
        public float MagazineSize01 { get; }
        public float Spread01 { get; }
        public float ExplosionRadius01 { get; }
        public float Defense01 { get; }
        public float HealAmount01 { get; }
        public float AmmoAmount01 { get; }
        public float SelfRisk01 { get; }
        public float PreferredRange01 { get; }
        public bool RequiresAim { get; }
        public bool RequiresLineOfSight { get; }
        public bool IsValid => !string.IsNullOrWhiteSpace(ItemId) || ItemType != global::ItemType.None;

        #endregion

        #region Constructors

        public BotItemFeature(
            string itemId,
            global::ItemType itemType,
            BotItemCapabilityFlags capabilities,
            float damage01 = 0f,
            float dps01 = 0f,
            float range01 = 0f,
            float projectileSpeed01 = 0f,
            float reloadTime01 = 0f,
            float magazineSize01 = 0f,
            float spread01 = 0f,
            float explosionRadius01 = 0f,
            float defense01 = 0f,
            float healAmount01 = 0f,
            float ammoAmount01 = 0f,
            float selfRisk01 = 0f,
            float preferredRange01 = 0f,
            bool requiresAim = false,
            bool requiresLineOfSight = false)
        {
            ItemId = itemId ?? string.Empty;
            ItemType = itemType;
            Capabilities = capabilities;
            Damage01 = Mathf.Clamp01(damage01);
            Dps01 = Mathf.Clamp01(dps01);
            Range01 = Mathf.Clamp01(range01);
            ProjectileSpeed01 = Mathf.Clamp01(projectileSpeed01);
            ReloadTime01 = Mathf.Clamp01(reloadTime01);
            MagazineSize01 = Mathf.Clamp01(magazineSize01);
            Spread01 = Mathf.Clamp01(spread01);
            ExplosionRadius01 = Mathf.Clamp01(explosionRadius01);
            Defense01 = Mathf.Clamp01(defense01);
            HealAmount01 = Mathf.Clamp01(healAmount01);
            AmmoAmount01 = Mathf.Clamp01(ammoAmount01);
            SelfRisk01 = Mathf.Clamp01(selfRisk01);
            PreferredRange01 = Mathf.Clamp01(preferredRange01);
            RequiresAim = requiresAim;
            RequiresLineOfSight = requiresLineOfSight;
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// 고정 길이 feature vector에 값을 기록합니다.
        /// </summary>
        public void WriteTo(float[] buffer, int startIndex = 0)
        {
            if (buffer == null || buffer.Length < startIndex + FEATURE_LENGTH)
            {
                return;
            }

            for (int i = 0; i < FEATURE_LENGTH; i++)
            {
                buffer[startIndex + i] = 0f;
            }

            buffer[startIndex + 0] = ItemType == global::ItemType.Weapon ? 1f : 0f;
            buffer[startIndex + 1] = ItemType == global::ItemType.Armor ? 1f : 0f;
            buffer[startIndex + 2] = ItemType == global::ItemType.Usable ? 1f : 0f;
            buffer[startIndex + 3] = ItemType == global::ItemType.Consumable ? 1f : 0f;
            buffer[startIndex + 4] = Has(BotItemCapabilityFlags.RangedWeapon) ? 1f : 0f;
            buffer[startIndex + 5] = Has(BotItemCapabilityFlags.MeleeWeapon) ? 1f : 0f;
            buffer[startIndex + 6] = Has(BotItemCapabilityFlags.Ballistic) ? 1f : 0f;
            buffer[startIndex + 7] = Has(BotItemCapabilityFlags.FullAuto) ? 1f : 0f;
            buffer[startIndex + 8] = Has(BotItemCapabilityFlags.SemiAuto) ? 1f : 0f;
            buffer[startIndex + 9] = Damage01;
            buffer[startIndex + 10] = Dps01;
            buffer[startIndex + 11] = Range01;
            buffer[startIndex + 12] = ProjectileSpeed01;
            buffer[startIndex + 13] = ReloadTime01;
            buffer[startIndex + 14] = MagazineSize01;
            buffer[startIndex + 15] = Spread01;
            buffer[startIndex + 16] = ExplosionRadius01;
            buffer[startIndex + 17] = Defense01;
            buffer[startIndex + 18] = HealAmount01;
            buffer[startIndex + 19] = AmmoAmount01;
            buffer[startIndex + 20] = Has(BotItemCapabilityFlags.Throwable) ? 1f : 0f;
            buffer[startIndex + 21] = Has(BotItemCapabilityFlags.Deployable) ? 1f : 0f;
            buffer[startIndex + 22] = Has(BotItemCapabilityFlags.VisionUtility) ? 1f : 0f;
            buffer[startIndex + 23] = Has(BotItemCapabilityFlags.AreaDenial) ? 1f : 0f;
            buffer[startIndex + 24] = Has(BotItemCapabilityFlags.CrowdControl) ? 1f : 0f;
            buffer[startIndex + 25] = Has(BotItemCapabilityFlags.Mobility) ? 1f : 0f;
            buffer[startIndex + 26] = Has(BotItemCapabilityFlags.ImmediateActivation) ? 1f : 0f;
            buffer[startIndex + 27] = Has(BotItemCapabilityFlags.ReleaseAim) ? 1f : 0f;
            buffer[startIndex + 28] = SelfRisk01;
            buffer[startIndex + 29] = RequiresAim ? 1f : 0f;
            buffer[startIndex + 30] = RequiresLineOfSight ? 1f : 0f;
            buffer[startIndex + 31] = PreferredRange01;
        }

        /// <summary>
        /// 지정한 능력 플래그를 가지고 있는지 반환합니다.
        /// </summary>
        public bool Has(BotItemCapabilityFlags capability)
        {
            return (Capabilities & capability) != 0;
        }

        #endregion
    }
}
