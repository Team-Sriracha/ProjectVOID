using System.Collections.Generic;
using System.Linq;
using FishNet;
using FishNet.Object;
using UnityEngine;

namespace ProjectVoid.Practice
{
    /// <summary>
    /// GamePlayTest 전용 런타임 테스트 명령 모음입니다.
    /// </summary>
    public static class GamePlayTestRuntimeCommands
    {
        #region Constants

        private const float ITEM_SPAWN_FORWARD_DISTANCE = 1.5f;
        private const float ITEM_SPAWN_HEIGHT = 0.6f;
        private const float ITEM_SPAWN_UPWARD_SPEED = 3f;
        private const float ITEM_SPAWN_FORWARD_SPEED = 4f;

        #endregion

        #region Public Methods

        public static List<CardData> GetAvailableCards()
        {
            CardConfig config = CardConfig.Instance;
            if (config == null || config.AllCards == null)
            {
                return new List<CardData>();
            }

            return config.AllCards
                .Where(card => card != null && !string.IsNullOrEmpty(card.CardID))
                .OrderBy(card => card.CardName)
                .ThenBy(card => card.CardID)
                .ToList();
        }

        public static List<ItemData> GetAvailableSpawnableItems()
        {
            if (ItemDatabase.Instance == null)
            {
                return new List<ItemData>();
            }

            IReadOnlyList<ItemData> lootableItems = ItemDatabase.GetLootableItems();
            if (lootableItems == null)
            {
                return new List<ItemData>();
            }

            return lootableItems
                .Where(item => item != null && IsSupportedSpawnItemType(item.ItemType))
                .OrderBy(item => GetItemTypeOrder(item.ItemType))
                .ThenBy(item => item.ItemName)
                .ThenBy(item => item.ItemID)
                .ToList();
        }

        public static List<ItemTier> GetAvailableItemTiers(ItemData selectedItem = null)
        {
            if (selectedItem is UsableItemData usableItem)
            {
                return new List<ItemTier> { usableItem.FixedTier };
            }

            return new List<ItemTier>
            {
                ItemTier.Normal,
                ItemTier.Rare,
                ItemTier.Epic,
                ItemTier.Unique,
                ItemTier.Legendary
            };
        }

        public static bool TryGrantCard(PlayerCardSystem cardSystem, CardData selectedCard, out string message)
        {
            if (cardSystem == null)
            {
                message = "로컬 플레이어의 카드 시스템을 찾을 수 없습니다.";
                return false;
            }

            if (selectedCard == null)
            {
                message = "지급할 카드를 선택하세요.";
                return false;
            }

            if (!cardSystem.IsServerInitialized)
            {
                message = "테스트 카드 지급은 Host/서버 상태에서만 가능합니다.";
                return false;
            }

            bool succeeded = cardSystem.EditorGrantTestCard(selectedCard.CardID);
            message = succeeded
                ? $"카드를 지급했습니다: {selectedCard.CardName} ({selectedCard.CardID})"
                : $"카드 지급에 실패했습니다: {selectedCard.CardID}";
            return succeeded;
        }

        public static bool TrySpawnItem(PlayerInventory inventory, ItemData selectedItem, ItemTier selectedTier, out string message)
        {
            if (inventory == null)
            {
                message = "로컬 플레이어 인벤토리를 찾을 수 없습니다.";
                return false;
            }

            if (selectedItem == null)
            {
                message = "드랍할 아이템을 선택하세요.";
                return false;
            }

            if (!inventory.IsServerInitialized)
            {
                message = "테스트 아이템 드랍은 Host/서버 상태에서만 가능합니다.";
                return false;
            }

            if (InstanceFinder.ServerManager == null || !InstanceFinder.ServerManager.Started)
            {
                message = "ServerManager가 준비되지 않아 아이템을 드랍할 수 없습니다.";
                return false;
            }

            if (!IsSupportedSpawnItemType(selectedItem.ItemType))
            {
                message = $"지원하지 않는 테스트 아이템 타입입니다: {selectedItem.ItemType}";
                return false;
            }

            if (selectedItem.ModelPrefab == null)
            {
                message = $"아이템 프리팹이 없습니다: {selectedItem.ItemName}";
                return false;
            }

            NetworkObject itemPrefab = selectedItem.ModelPrefab.GetComponent<NetworkObject>();
            if (itemPrefab == null)
            {
                message = $"아이템 프리팹에 NetworkObject가 없습니다: {selectedItem.ItemName}";
                return false;
            }

            Vector3 forward = inventory.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f)
            {
                forward = Vector3.forward;
            }
            forward.Normalize();

            Vector3 spawnPosition = inventory.transform.position +
                                    forward * ITEM_SPAWN_FORWARD_DISTANCE +
                                    Vector3.up * ITEM_SPAWN_HEIGHT;

            NetworkObject spawnedObject = Object.Instantiate(itemPrefab, spawnPosition, Quaternion.Euler(0f, -90f, 0f));
            NetworkedItem networkedItem = spawnedObject.GetComponent<NetworkedItem>();
            if (networkedItem == null)
            {
                Object.Destroy(spawnedObject.gameObject);
                message = $"아이템 프리팹에 NetworkedItem이 없습니다: {selectedItem.ItemName}";
                return false;
            }

            ItemTier spawnTier = selectedItem is UsableItemData usableItem
                ? usableItem.FixedTier
                : selectedTier;

            networkedItem.ItemID.Value = selectedItem.ItemID;
            networkedItem.Tier.Value = spawnTier;
            networkedItem.CurrentVelocity.Value = forward * ITEM_SPAWN_FORWARD_SPEED + Vector3.up * ITEM_SPAWN_UPWARD_SPEED;

            InstanceFinder.ServerManager.Spawn(spawnedObject);

            message = $"아이템을 드랍했습니다: {selectedItem.ItemName} ({GetItemTierLabel(spawnTier)})";
            return true;
        }

        public static bool TryFillHealth(PlayerCombat combat, out string message)
        {
            if (combat == null)
            {
                message = "로컬 플레이어 전투 컴포넌트를 찾을 수 없습니다.";
                return false;
            }

            if (!combat.IsServerInitialized)
            {
                message = "체력 회복은 Host/서버 상태에서만 가능합니다.";
                return false;
            }

            if (!combat.IsAlive)
            {
                message = "사망한 상태에서는 체력을 채울 수 없습니다.";
                return false;
            }

            float missingHealth = combat.MaxHP - combat.HP.Value;
            if (missingHealth <= 0.01f)
            {
                message = "이미 체력이 가득 찼습니다.";
                return false;
            }

            combat.ApplyHeal(missingHealth);
            message = "체력을 최대치까지 회복했습니다.";
            return true;
        }

        public static bool TryFillAmmo(NetworkedWeapon weapon, out string message)
        {
            if (weapon == null)
            {
                message = "로컬 플레이어 무기 컴포넌트를 찾을 수 없습니다.";
                return false;
            }

            if (!weapon.IsServerInitialized)
            {
                message = "탄약 보충은 Host/서버 상태에서만 가능합니다.";
                return false;
            }

            if (weapon.CurrentWeaponData is not GunData gunData)
            {
                message = "현재 장착 무기가 총기가 아닙니다.";
                return false;
            }

            weapon.CurrentAmmo.Value = gunData.MagazineSize;
            weapon.TotalAmmo.Value = gunData.MaxAmmo;

            message = $"탄약을 최대치로 채웠습니다: {gunData.ItemName}";
            return true;
        }

        public static bool TrySetInfiniteHealth(PlayerCombat combat, bool enabled, out string message)
        {
            if (combat == null)
            {
                message = "로컬 플레이어 전투 컴포넌트를 찾을 수 없습니다.";
                return false;
            }

            if (!combat.IsServerInitialized)
            {
                message = "무한 체력 설정은 Host/서버 상태에서만 가능합니다.";
                return false;
            }

            combat.SetInfiniteHealth(enabled);
            message = enabled ? "무한 체력을 활성화했습니다." : "무한 체력을 비활성화했습니다.";
            return true;
        }

        public static bool TrySetInfiniteAmmo(NetworkedWeapon weapon, bool enabled, out string message)
        {
            if (weapon == null)
            {
                message = "로컬 플레이어 무기 컴포넌트를 찾을 수 없습니다.";
                return false;
            }

            if (!weapon.IsServerInitialized)
            {
                message = "무한 탄약 설정은 Host/서버 상태에서만 가능합니다.";
                return false;
            }

            weapon.SetInfiniteAmmo(enabled);
            message = enabled ? "무한 탄약을 활성화했습니다." : "무한 탄약을 비활성화했습니다.";
            return true;
        }

        #endregion

        #region Private Methods

        private static bool IsSupportedSpawnItemType(ItemType itemType)
        {
            return itemType == ItemType.Weapon ||
                   itemType == ItemType.Armor ||
                   itemType == ItemType.Passive ||
                   itemType == ItemType.Utility ||
                   itemType == ItemType.Usable;
        }

        private static int GetItemTypeOrder(ItemType itemType)
        {
            return itemType switch
            {
                ItemType.Weapon => 0,
                ItemType.Armor => 1,
                ItemType.Passive => 2,
                ItemType.Utility => 3,
                ItemType.Usable => 4,
                _ => 99
            };
        }

        private static string GetItemTierLabel(ItemTier itemTier)
        {
            return itemTier switch
            {
                ItemTier.Normal => "일반",
                ItemTier.Rare => "레어",
                ItemTier.Epic => "에픽",
                ItemTier.Unique => "유니크",
                ItemTier.Legendary => "레전더리",
                _ => itemTier.ToString()
            };
        }

        #endregion
    }
}
