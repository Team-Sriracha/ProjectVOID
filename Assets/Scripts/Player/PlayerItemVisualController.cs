using System.Collections.Generic;
using FishNet.Object;
using FishNet.Component.Transforming;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// 장착 아이템에 따른 플레이어 주변 시각 오브젝트를 관리합니다.
/// </summary>
public class PlayerItemVisualController : MonoBehaviour
{
    #region Nested Types

    private sealed class DroneVisualState
    {
        public GameObject Instance;
        public ICompanionDroneItemData Data;
        public Vector3 Velocity;
        public float BobSeed;
    }

    #endregion

    #region Constants

    private const float FALLBACK_DRONE_SCALE = 0.28f;
    private const float SLOT_LANE_OFFSET = 0.15f;

    #endregion

    #region Private Fields

    private readonly Dictionary<int, DroneVisualState> _droneVisuals = new();
    private PlayerInventory _inventory;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        CacheComponents();
    }

    private void Update()
    {
        CacheComponents();
        RefreshDroneVisualsFromSharedItemSlots();
        UpdateDroneVisuals();
    }

    private void OnDisable()
    {
        ClearAllDroneVisuals();
    }

    private void OnDestroy()
    {
        ClearAllDroneVisuals();
    }

    #endregion

    #region Initialization

    /// <summary>
    /// 지정된 인벤토리를 기준으로 시각 컨트롤러를 초기화합니다.
    /// </summary>
    /// <param name="inventory">플레이어 인벤토리입니다.</param>
    public void Initialize(PlayerInventory inventory)
    {
        _inventory = inventory;
    }

    /// <summary>
    /// 지정된 게임 오브젝트에서 시각 컨트롤러를 찾거나 새로 추가합니다.
    /// </summary>
    /// <param name="owner">시각 컨트롤러를 보유할 게임 오브젝트입니다.</param>
    /// <returns>시각 컨트롤러 인스턴스입니다.</returns>
    public static PlayerItemVisualController GetOrAdd(GameObject owner)
    {
        if (owner == null)
        {
            return null;
        }

        if (!owner.TryGetComponent(out PlayerItemVisualController controller))
        {
            controller = owner.AddComponent<PlayerItemVisualController>();
        }

        controller.CacheComponents();
        return controller;
    }

    /// <summary>
    /// 현재 플레이어 주변에 생성된 아이템 시각 오브젝트의 Renderer를 결과 목록에 추가합니다.
    /// </summary>
    /// <param name="results">Renderer를 추가할 결과 목록입니다.</param>
    public void GetActiveVisualRenderers(List<Renderer> results)
    {
        if (results == null)
        {
            return;
        }

        foreach (DroneVisualState state in _droneVisuals.Values)
        {
            if (state?.Instance == null)
            {
                continue;
            }

            state.Instance.GetComponentsInChildren(true, results);
        }
    }

    #endregion

    #region Drone Visuals

    private void RefreshDroneVisualsFromSharedItemSlots()
    {
        if (_inventory == null)
        {
            ClearAllDroneVisuals();
            return;
        }

        for (int slotIndex = PlayerInventory.SlotItemStart; slotIndex < PlayerInventory.SlotCount; slotIndex++)
        {
            RefreshDroneVisual(slotIndex, CalculateSlotLaneOffset(slotIndex));
        }
    }

    private void RefreshDroneVisual(int slotIndex, float laneOffset)
    {
        ICompanionDroneItemData droneData = ResolveDroneData(slotIndex);
        if (droneData == null)
        {
            RemoveDroneVisual(slotIndex);
            return;
        }

        if (_droneVisuals.TryGetValue(slotIndex, out DroneVisualState state) && state.Data == droneData)
        {
            return;
        }

        RemoveDroneVisual(slotIndex);

        GameObject instance = CreateDroneInstance(droneData);
        if (instance == null)
        {
            return;
        }

        Vector3 startPosition = CalculateDroneTargetPosition(droneData, laneOffset, 0f);
        instance.transform.position = startPosition;
        instance.transform.rotation = transform.rotation;
        instance.transform.localScale = ResolveDroneScale(droneData);

        _droneVisuals[slotIndex] = new DroneVisualState
        {
            Instance = instance,
            Data = droneData,
            Velocity = Vector3.zero,
            BobSeed = Random.Range(0f, Mathf.PI * 2f)
        };
    }

    private void UpdateDroneVisuals()
    {
        foreach (KeyValuePair<int, DroneVisualState> pair in _droneVisuals)
        {
            DroneVisualState state = pair.Value;
            if (state == null || state.Instance == null || state.Data == null)
            {
                continue;
            }

            float laneOffset = CalculateSlotLaneOffset(pair.Key);
            float bob = Mathf.Sin((Time.time * state.Data.CompanionBobFrequency) + state.BobSeed) * state.Data.CompanionBobAmplitude;
            Vector3 targetPosition = CalculateDroneTargetPosition(state.Data, laneOffset, bob);
            float smoothTime = Mathf.Max(state.Data.CompanionFollowSmoothTime, 0.01f);

            state.Instance.transform.position = Vector3.SmoothDamp(
                state.Instance.transform.position,
                targetPosition,
                ref state.Velocity,
                smoothTime);

            Quaternion targetRotation = transform.rotation;
            if (state.Velocity.sqrMagnitude > 0.01f)
            {
                Vector3 flatVelocity = state.Velocity;
                flatVelocity.y = 0f;
                if (flatVelocity.sqrMagnitude > 0.0001f)
                {
                    targetRotation = Quaternion.LookRotation(flatVelocity.normalized, Vector3.up);
                }
            }

            state.Instance.transform.rotation = Quaternion.RotateTowards(
                state.Instance.transform.rotation,
                targetRotation,
                state.Data.CompanionRotationSpeed * Time.deltaTime);
        }
    }

    private ICompanionDroneItemData ResolveDroneData(int slotIndex)
    {
        if (_inventory == null)
        {
            return null;
        }

        NetworkedItem item = _inventory.GetNetworkedItemById(_inventory.GetItemSlotObjectId(slotIndex));
        if (item == null)
        {
            return null;
        }

        return item.GetItemData() as ICompanionDroneItemData;
    }

    private static float CalculateSlotLaneOffset(int slotIndex)
    {
        float itemSlotCenter = (PlayerInventory.SlotItemStart + PlayerInventory.SlotCount - 1) * 0.5f;
        return (slotIndex - itemSlotCenter) * SLOT_LANE_OFFSET;
    }

    private GameObject CreateDroneInstance(ICompanionDroneItemData droneData)
    {
        GameObject prefab = droneData.CompanionVisualPrefab;
        GameObject instance = prefab != null
            ? Instantiate(prefab)
            : CreateFallbackDroneVisual();

        if (instance == null)
        {
            return null;
        }

        instance.name = prefab != null ? $"Companion_{prefab.name}" : "Companion_FallbackDrone";
        PrepareVisualOnlyInstance(instance);
        return instance;
    }

    private GameObject CreateFallbackDroneVisual()
    {
        GameObject root = new("Companion_FallbackDrone");
        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        body.name = "Body";
        body.transform.SetParent(root.transform, false);
        body.transform.localScale = Vector3.one * FALLBACK_DRONE_SCALE;

        GameObject wing = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wing.name = "Wing";
        wing.transform.SetParent(root.transform, false);
        wing.transform.localScale = new Vector3(0.9f, 0.04f, 0.16f);

        return root;
    }

    private static void PrepareVisualOnlyInstance(GameObject instance)
    {
        NetworkBehaviour[] networkBehaviours = instance.GetComponentsInChildren<NetworkBehaviour>(true);
        for (int i = 0; i < networkBehaviours.Length; i++)
        {
            if (networkBehaviours[i] != null)
            {
                networkBehaviours[i].enabled = false;
            }
        }

        NetworkObject[] networkObjects = instance.GetComponentsInChildren<NetworkObject>(true);
        for (int i = 0; i < networkObjects.Length; i++)
        {
            if (networkObjects[i] != null)
            {
                networkObjects[i].enabled = false;
            }
        }

        NetworkTransform[] networkTransforms = instance.GetComponentsInChildren<NetworkTransform>(true);
        for (int i = 0; i < networkTransforms.Length; i++)
        {
            if (networkTransforms[i] != null)
            {
                networkTransforms[i].enabled = false;
            }
        }

        NavMeshAgent[] navMeshAgents = instance.GetComponentsInChildren<NavMeshAgent>(true);
        for (int i = 0; i < navMeshAgents.Length; i++)
        {
            if (navMeshAgents[i] != null)
            {
                navMeshAgents[i].enabled = false;
            }
        }

        Collider[] colliders = instance.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] != null)
            {
                colliders[i].enabled = false;
            }
        }

        Rigidbody[] rigidbodies = instance.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < rigidbodies.Length; i++)
        {
            Rigidbody body = rigidbodies[i];
            if (body == null)
            {
                continue;
            }

            body.isKinematic = true;
            body.useGravity = false;
            body.detectCollisions = false;
        }
    }

    private Vector3 CalculateDroneTargetPosition(ICompanionDroneItemData droneData, float laneOffset, float bobOffset)
    {
        Vector3 localOffset = droneData.CompanionLocalOffset + Vector3.right * laneOffset + Vector3.up * bobOffset;
        return transform.position + transform.rotation * localOffset;
    }

    private static Vector3 ResolveDroneScale(ICompanionDroneItemData droneData)
    {
        Vector3 scale = droneData.CompanionLocalScale;
        if (scale == Vector3.zero)
        {
            return Vector3.one;
        }

        return scale;
    }

    private void RemoveDroneVisual(int slotIndex)
    {
        if (!_droneVisuals.TryGetValue(slotIndex, out DroneVisualState state))
        {
            return;
        }

        if (state != null && state.Instance != null)
        {
            Destroy(state.Instance);
        }

        _droneVisuals.Remove(slotIndex);
    }

    private void ClearAllDroneVisuals()
    {
        foreach (DroneVisualState state in _droneVisuals.Values)
        {
            if (state != null && state.Instance != null)
            {
                Destroy(state.Instance);
            }
        }

        _droneVisuals.Clear();
    }

    #endregion

    #region Helper Methods

    private void CacheComponents()
    {
        if (_inventory == null)
        {
            _inventory = GetComponent<PlayerInventory>();
        }
    }

    #endregion
}
