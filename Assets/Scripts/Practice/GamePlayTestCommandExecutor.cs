using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using UnityEngine;

namespace ProjectVoid.Practice
{
    /// <summary>
    /// 클라이언트의 GamePlayTest 명령을 서버에 중계하는 실행자입니다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GamePlayTestCommandExecutor : NetworkBehaviour
    {
        #region Events

        public event Action<string, bool> OnCommandResult;

        #endregion

        #region ServerRpc Methods

        [ServerRpc(RequireOwnership = false)]
        public void ServerRpc_GrantCard(string cardId, NetworkConnection sender = null)
        {
            if (TryRejectCommandWhenBlocked(sender)) return;

            PlayerCardSystem cardSystem = FindPlayerComponent<PlayerCardSystem>(sender);
            CardData card = ResolveCardData(cardId);
            bool success = GamePlayTestRuntimeCommands.TryGrantCard(cardSystem, card, out string message);
            TargetRpc_OnCommandResult(sender, message, success);
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRpc_SpawnItem(string itemId, ItemTier tier, NetworkConnection sender = null)
        {
            if (TryRejectCommandWhenBlocked(sender)) return;

            PlayerInventory inventory = FindPlayerComponent<PlayerInventory>(sender);
            ItemData item = ResolveItemData(itemId);
            bool success = GamePlayTestRuntimeCommands.TrySpawnItem(inventory, item, tier, out string message);
            TargetRpc_OnCommandResult(sender, message, success);
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRpc_FillHealth(NetworkConnection sender = null)
        {
            if (TryRejectCommandWhenBlocked(sender)) return;

            PlayerCombat combat = FindPlayerComponent<PlayerCombat>(sender);
            bool success = GamePlayTestRuntimeCommands.TryFillHealth(combat, out string message);
            TargetRpc_OnCommandResult(sender, message, success);
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRpc_FillAmmo(NetworkConnection sender = null)
        {
            if (TryRejectCommandWhenBlocked(sender)) return;

            NetworkedWeapon weapon = FindPlayerComponent<NetworkedWeapon>(sender);
            bool success = GamePlayTestRuntimeCommands.TryFillAmmo(weapon, out string message);
            TargetRpc_OnCommandResult(sender, message, success);
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRpc_SetInfiniteHealth(bool enabled, NetworkConnection sender = null)
        {
            if (TryRejectCommandWhenBlocked(sender)) return;

            PlayerCombat combat = FindPlayerComponent<PlayerCombat>(sender);
            bool success = GamePlayTestRuntimeCommands.TrySetInfiniteHealth(combat, enabled, out string message);
            TargetRpc_OnCommandResult(sender, message, success);
        }

        [ServerRpc(RequireOwnership = false)]
        public void ServerRpc_SetInfiniteAmmo(bool enabled, NetworkConnection sender = null)
        {
            if (TryRejectCommandWhenBlocked(sender)) return;

            NetworkedWeapon weapon = FindPlayerComponent<NetworkedWeapon>(sender);
            bool success = GamePlayTestRuntimeCommands.TrySetInfiniteAmmo(weapon, enabled, out string message);
            TargetRpc_OnCommandResult(sender, message, success);
        }

        #endregion

        #region TargetRpc Methods

        [TargetRpc]
        private void TargetRpc_OnCommandResult(NetworkConnection conn, string message, bool success)
        {
            OnCommandResult?.Invoke(message, success);
        }

        #endregion

        #region Helper Methods

        private static T FindPlayerComponent<T>(NetworkConnection conn) where T : Component
        {
            if (conn == null)
            {
                return null;
            }

            foreach (NetworkObject nob in conn.Objects)
            {
                if (nob != null && nob.TryGetComponent<T>(out T component))
                {
                    return component;
                }
            }

            return null;
        }

        private bool TryRejectCommandWhenBlocked(NetworkConnection sender)
        {
            if (GameStateGate.CanUsePracticeDebugCommands())
            {
                return false;
            }

            if (sender != null)
            {
                TargetRpc_OnCommandResult(sender, "게임 진행 중에만 사용할 수 있습니다.", false);
            }

            return true;
        }

        private static CardData ResolveCardData(string cardId)
        {
            CardConfig config = CardConfig.Instance;
            return config != null ? config.GetCardById(cardId) : null;
        }

        private static ItemData ResolveItemData(string itemId)
        {
            if (string.IsNullOrEmpty(itemId))
            {
                return null;
            }

            IReadOnlyList<ItemData> items = ItemDatabase.GetLootableItems();
            if (items == null)
            {
                return null;
            }

            foreach (ItemData item in items)
            {
                if (item != null && item.ItemID == itemId)
                {
                    return item;
                }
            }

            return null;
        }

        #endregion
    }
}
