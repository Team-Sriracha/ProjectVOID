using System.Collections.Generic;
using UnityEngine;

namespace ProjectVoid.Bots
{
    /// <summary>
    /// 학습/테스트 봇에게 지급할 시작 무기를 ItemDatabase에서 선택합니다.
    /// </summary>
    public static class BotStartingWeaponResolver
    {
        #region Public Methods

        /// <summary>
        /// 설정된 후보 목록 또는 LootBox 드랍 가능 무기 목록에서 시작 무기를 선택합니다.
        /// </summary>
        /// <param name="fallbackItemId">랜덤 후보를 찾지 못했을 때 사용할 폴백 ItemID입니다.</param>
        /// <param name="useRandomStartingWeapon">랜덤 시작 무기 사용 여부입니다.</param>
        /// <param name="includeRangedStartingWeapons">원거리 무기를 랜덤 후보에 포함할지 여부입니다.</param>
        /// <param name="includeMeleeStartingWeapons">근접 무기를 랜덤 후보에 포함할지 여부입니다.</param>
        /// <param name="startingWeaponItemIds">비어 있지 않으면 이 ItemID 목록만 랜덤 후보로 사용합니다.</param>
        /// <param name="resolvedItemId">선택된 무기의 ItemID입니다.</param>
        /// <returns>선택된 무기 데이터입니다. 찾지 못하면 null을 반환합니다.</returns>
        public static WeaponData ResolveWeapon(
            string fallbackItemId,
            bool useRandomStartingWeapon,
            bool includeRangedStartingWeapons,
            bool includeMeleeStartingWeapons,
            IReadOnlyList<string> startingWeaponItemIds,
            out string resolvedItemId)
        {
            resolvedItemId = string.Empty;
            if (ItemDatabase.Instance == null)
            {
                return null;
            }

            if (useRandomStartingWeapon
                && TrySelectRandomWeapon(
                    includeRangedStartingWeapons,
                    includeMeleeStartingWeapons,
                    startingWeaponItemIds,
                    out WeaponData randomWeaponData))
            {
                resolvedItemId = randomWeaponData.ItemID;
                return randomWeaponData;
            }

            string normalizedFallbackItemId = string.IsNullOrWhiteSpace(fallbackItemId)
                ? string.Empty
                : fallbackItemId.Trim();
            if (!string.IsNullOrEmpty(normalizedFallbackItemId)
                && ItemDatabase.GetItem(normalizedFallbackItemId) is WeaponData fallbackWeaponData)
            {
                resolvedItemId = fallbackWeaponData.ItemID;
                return fallbackWeaponData;
            }

            if (TrySelectRandomWeapon(
                    includeRangedStartingWeapons,
                    includeMeleeStartingWeapons,
                    startingWeaponItemIds,
                    out WeaponData fallbackRandomWeaponData))
            {
                resolvedItemId = fallbackRandomWeaponData.ItemID;
                return fallbackRandomWeaponData;
            }

            return null;
        }

        #endregion

        #region Helper Methods

        private static bool TrySelectRandomWeapon(
            bool includeRangedStartingWeapons,
            bool includeMeleeStartingWeapons,
            IReadOnlyList<string> startingWeaponItemIds,
            out WeaponData weaponData)
        {
            List<WeaponData> candidates = new();
            bool hasExplicitCandidateList = HasExplicitCandidateList(startingWeaponItemIds);
            AddExplicitCandidates(
                candidates,
                includeRangedStartingWeapons,
                includeMeleeStartingWeapons,
                startingWeaponItemIds);

            if (!hasExplicitCandidateList && candidates.Count == 0)
            {
                AddLootableCandidates(candidates, includeRangedStartingWeapons, includeMeleeStartingWeapons);
            }

            if (!hasExplicitCandidateList && candidates.Count == 0)
            {
                AddAllWeaponCandidates(candidates, includeRangedStartingWeapons, includeMeleeStartingWeapons);
            }

            if (candidates.Count == 0)
            {
                weaponData = null;
                return false;
            }

            weaponData = candidates[Random.Range(0, candidates.Count)];
            return weaponData != null;
        }

        private static bool HasExplicitCandidateList(IReadOnlyList<string> startingWeaponItemIds)
        {
            if (startingWeaponItemIds == null)
            {
                return false;
            }

            for (int i = 0; i < startingWeaponItemIds.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(startingWeaponItemIds[i]))
                {
                    return true;
                }
            }

            return false;
        }

        private static void AddExplicitCandidates(
            List<WeaponData> candidates,
            bool includeRangedStartingWeapons,
            bool includeMeleeStartingWeapons,
            IReadOnlyList<string> startingWeaponItemIds)
        {
            if (startingWeaponItemIds == null || startingWeaponItemIds.Count == 0)
            {
                return;
            }

            for (int i = 0; i < startingWeaponItemIds.Count; i++)
            {
                string itemId = startingWeaponItemIds[i];
                if (string.IsNullOrWhiteSpace(itemId))
                {
                    continue;
                }

                if (ItemDatabase.GetItem(itemId.Trim()) is WeaponData weaponData
                    && IsAllowedWeaponType(weaponData, includeRangedStartingWeapons, includeMeleeStartingWeapons))
                {
                    candidates.Add(weaponData);
                }
            }
        }

        private static void AddLootableCandidates(
            List<WeaponData> candidates,
            bool includeRangedStartingWeapons,
            bool includeMeleeStartingWeapons)
        {
            IReadOnlyList<ItemData> lootableItems = ItemDatabase.GetLootableItems();
            for (int i = 0; i < lootableItems.Count; i++)
            {
                if (lootableItems[i] is WeaponData weaponData
                    && IsAllowedWeaponType(weaponData, includeRangedStartingWeapons, includeMeleeStartingWeapons))
                {
                    candidates.Add(weaponData);
                }
            }
        }

        private static void AddAllWeaponCandidates(
            List<WeaponData> candidates,
            bool includeRangedStartingWeapons,
            bool includeMeleeStartingWeapons)
        {
            IReadOnlyDictionary<string, ItemData> allItems = ItemDatabase.GetAllItems();
            if (allItems == null)
            {
                return;
            }

            foreach (KeyValuePair<string, ItemData> itemPair in allItems)
            {
                if (itemPair.Value is WeaponData weaponData
                    && IsAllowedWeaponType(weaponData, includeRangedStartingWeapons, includeMeleeStartingWeapons))
                {
                    candidates.Add(weaponData);
                }
            }
        }

        private static bool IsAllowedWeaponType(
            WeaponData weaponData,
            bool includeRangedStartingWeapons,
            bool includeMeleeStartingWeapons)
        {
            if (!includeRangedStartingWeapons && !includeMeleeStartingWeapons)
            {
                return true;
            }

            if (weaponData is GunData)
            {
                return includeRangedStartingWeapons;
            }

            if (weaponData is MeleeWeaponData)
            {
                return includeMeleeStartingWeapons;
            }

            return false;
        }

        #endregion
    }
}
