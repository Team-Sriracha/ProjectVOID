using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Observing;
using UnityEngine;

/// <summary>
/// 시야 밖 네트워크 오브젝트가 클라이언트에 스폰되지 않도록 제한하는 Fish-Net Observer 조건입니다.
/// </summary>
[CreateAssetMenu(menuName = "Project VOID/Vision/Vision Observer Condition", fileName = "VisionObserverCondition")]
public class VisionObserverCondition : ObserverCondition
{
    #region Serialized Fields

    [Header("디버그")]
    [SerializeField] private bool _enableEquipmentVisibilityDebug = false;
    [Min(0.1f)]
    [SerializeField] private float _equipmentVisibilityDebugInterval = 1f;

    #endregion

    #region Private Fields

    private readonly Dictionary<string, float> _nextEquipmentDebugTimes = new();

    #endregion

    #region ObserverCondition

    /// <summary>
    /// 연결이 이 NetworkObject를 관찰할 수 있는지 반환합니다.
    /// </summary>
    public override bool ConditionMet(NetworkConnection connection, bool currentlyAdded, out bool notProcessed)
    {
        notProcessed = false;

        if (connection == null || NetworkObject == null)
        {
            return false;
        }

        if (NetworkObject.TryGetComponent(out NetworkedItem item) && !item.IsDropped.Value)
        {
            return EvaluateEquippedItemVisibility(item, connection, currentlyAdded);
        }

        if (IsExplicitlyVisibleToConnection(NetworkObject, connection))
        {
            return true;
        }

        if (HitRevealObserverRegistry.IsRevealedToConnection(NetworkObject, connection))
        {
            return true;
        }

        int teamMask = VisionTeamUtility.GetTeamMaskForConnection(connection);
        return VisionSourceRegistry.IsNetworkObjectVisibleToTeam(NetworkObject, teamMask);
    }

    /// <summary>
    /// 위치/시야원 변화에 따라 주기적으로 재평가합니다.
    /// </summary>
    public override ObserverConditionType GetConditionType() => ObserverConditionType.Timed;

    #endregion

    #region Helper Methods

    private bool EvaluateEquippedItemVisibility(NetworkedItem item, NetworkConnection connection, bool currentlyAdded)
    {
        NetworkObject ownerObject = item.ResolveOwnerNetworkObject();
        bool ownerIsConnection = ownerObject != null && ownerObject.Owner == connection;
        bool ownerHasObserver = ownerObject != null && ownerObject.Observers.Contains(connection);
        bool isVisible = ownerIsConnection || ownerHasObserver;

        LogEquippedItemObserverDecision(
            item,
            connection,
            currentlyAdded,
            ownerObject,
            ownerIsConnection,
            ownerHasObserver,
            isVisible);

        return isVisible;
    }

    private static bool IsExplicitlyVisibleToConnection(NetworkObject networkObject, NetworkConnection connection)
    {
        if (networkObject.TryGetComponent(out NetworkedItem item))
        {
            return IsOwnedItemVisibleToConnection(item, connection);
        }

        if (networkObject.Owner == connection)
        {
            return true;
        }

        if (networkObject.TryGetComponent(out Projectile projectile))
        {
            return IsOwnerLinkedObjectVisibleToConnection(projectile.OwnerConnection.Value, connection);
        }

        return false;
    }

    private static bool IsOwnedItemVisibleToConnection(NetworkedItem item, NetworkConnection connection)
    {
        return item != null && item.IsOwnedByVisibleOwner(connection);
    }

    private static bool IsOwnerLinkedObjectVisibleToConnection(NetworkConnection ownerConnection, NetworkConnection observerConnection)
    {
        if (ownerConnection == null || observerConnection == null)
        {
            return false;
        }

        if (ownerConnection == observerConnection)
        {
            return true;
        }

        if (!TryResolveConnectionPlayerObject(ownerConnection, out NetworkObject ownerObject))
        {
            return false;
        }

        return ownerObject.Observers.Contains(observerConnection);
    }

    private static bool TryResolveConnectionPlayerObject(NetworkConnection connection, out NetworkObject playerObject)
    {
        playerObject = null;

        if (connection == null || connection.FirstObject == null)
        {
            return false;
        }

        NetworkObject candidate = connection.FirstObject;
        if (!candidate.IsSpawned)
        {
            return false;
        }

        if (candidate.GetComponent<PlayerInventory>() == null &&
            candidate.GetComponent<NetworkedWeapon>() == null &&
            candidate.GetComponent<NetworkedArmor>() == null)
        {
            return false;
        }

        playerObject = candidate;
        return true;
    }

    private void LogEquippedItemObserverDecision(
        NetworkedItem item,
        NetworkConnection connection,
        bool currentlyAdded,
        NetworkObject ownerObject,
        bool ownerIsConnection,
        bool ownerHasObserver,
        bool isVisible)
    {
    }

    private static string FormatNetworkObjectDebug(NetworkObject networkObject)
    {
        if (networkObject == null)
        {
            return "null";
        }

        return $"{networkObject.name}(ObjectId={networkObject.ObjectId}, Owner={networkObject.Owner?.ClientId ?? -1}, " +
               $"Spawned={networkObject.IsSpawned}, Observers={networkObject.Observers.Count})";
    }

    #endregion
}
