using System;
using System.Collections.Generic;
using FishNet.Object;
using UnityEngine;

/// <summary>
/// 플레이어 주변 아이템을 감지합니다 (로컬 클라이언트만).
/// </summary>
public class ItemPickupDetector : MonoBehaviour
{
    #region Constants

    private const float CONSUMABLE_AUTO_PICKUP_RETRY_INTERVAL = 0.25f;

    #endregion

    #region Serialized Fields

    [Header("감지 설정")]
    [Tooltip("아이템 감지 범위 (미터)")]
    [SerializeField] private float _detectionRadius = 2f;

    [Tooltip("아이템 레이어")]
    [SerializeField] private LayerMask _itemLayer;

    [Tooltip("감지 주기 (초)")]
    [SerializeField] private float _detectionInterval = 0.1f;

    [Tooltip("한 번의 감지에서 검사할 최대 콜라이더 수입니다.")]
    [Min(1)]
    [SerializeField] private int _maxDetectedColliders = 32;

    [Tooltip("픽업 시야를 막는 레이어입니다. 비어 있으면 Wall, MapObject, LootBox를 사용합니다.")]
    [SerializeField] private LayerMask _pickupObstacleLayers;

    #endregion

    #region Events

    /// <summary>
    /// 감지된 아이템 목록이 변경되었을 때 발생합니다.
    /// </summary>
    public event Action<List<NetworkedItem>> OnItemsChanged;

    #endregion

    #region Private Fields

    private List<NetworkedItem> _nearbyItems = new List<NetworkedItem>();
    private List<NetworkedItem> _previousItems = new List<NetworkedItem>();
    private Dictionary<int, float> _consumablePickupRequestTimes = new Dictionary<int, float>();
    private readonly List<int> _expiredConsumableRequestIds = new();
    private NetworkObject _networkObject;
    private PlayerController _playerController;
    private Collider[] _colliderBuffer;
    private float _detectionTimer;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        _colliderBuffer = new Collider[Mathf.Max(1, _maxDetectedColliders)];
    }

    private void Start()
    {
        _networkObject = GetComponent<NetworkObject>();
        _playerController = GetComponent<PlayerController>();
    }

    private void Update()
    {
        // Why: 로컬 플레이어만 감지
        if (_networkObject == null || !_networkObject.IsOwner)
            return;

        if (!GameStateGate.CanInteractWithWorldItems())
        {
            ClearDetectedItems();
            return;
        }

        if (_playerController != null && _playerController.IsDashActionLocked)
        {
            ClearDetectedItems();
            return;
        }

        // Why: 일정 주기마다 감지 (성능 최적화)
        _detectionTimer += Time.deltaTime;
        if (_detectionTimer >= _detectionInterval)
        {
            _detectionTimer = 0f;
            DetectNearbyItems();
        }
    }

    #endregion

    #region Detection

    /// <summary>
    /// 주변 아이템을 감지합니다.
    /// </summary>
    private void DetectNearbyItems()
    {
        _nearbyItems.Clear();

        Vector3 detectPos = transform.position + Vector3.up * 1f;
        float currentTime = Time.time;

        CleanupExpiredConsumableRequests(currentTime);
        
        // Why: Transform이 네트워크로 업데이트된 후 Collider 위치가 동기화되지 않을 수 있음
        // Physics.SyncTransforms()를 호출하여 모든 Collider 위치를 Transform에 동기화
        Physics.SyncTransforms();
        
        EnsureColliderBuffer();
        PlayerCardSystem cardSystem = GetComponent<PlayerCardSystem>();
        float detectionRadius = _detectionRadius * (cardSystem?.GetPickupRadiusMultiplier() ?? 1f);

        int colliderCount = Physics.OverlapSphereNonAlloc(
            detectPos,
            detectionRadius,
            _colliderBuffer,
            _itemLayer,
            QueryTriggerInteraction.Collide);

        for (int i = 0; i < colliderCount; i++)
        {
            Collider col = _colliderBuffer[i];
            if (col == null)
            {
                continue;
            }

            NetworkedItem item = col.GetComponentInParent<NetworkedItem>();
            if (item != null)
            {
                // Why: IsDropped가 true인 아이템만 픽업 가능 (드랍된 상태)
                if (item.IsDropped.Value && HasPickupLineOfSight(detectPos, col))
                {
                    ItemData itemData = item.GetItemData();
                    if (itemData != null && itemData is ConsumableItemData)
                    {
                        TryRequestConsumablePickup(item, currentTime);
                        continue;
                    }
                    
                    _nearbyItems.Add(item);
                }
            }
        }

        ClearColliderBuffer(colliderCount);

        // Why: 아이템 목록이 실제로 변경되었을 때만 이벤트 발생 (UI 재생성 최소화)
        if (HasItemsChanged())
        {
            OnItemsChanged?.Invoke(_nearbyItems);
            UpdatePreviousItems();
        }
    }

    /// <summary>
    /// 아이템 목록이 변경되었는지 확인합니다.
    /// </summary>
    private bool HasItemsChanged()
    {
        if (_nearbyItems.Count != _previousItems.Count)
            return true;

        // Why: 같은 아이템들인지 확인
        foreach (var item in _nearbyItems)
        {
            if (!_previousItems.Contains(item))
                return true;
        }

        return false;
    }

    /// <summary>
    /// 이전 아이템 목록을 업데이트합니다.
    /// </summary>
    private void UpdatePreviousItems()
    {
        _previousItems.Clear();
        _previousItems.AddRange(_nearbyItems);
    }

    /// <summary>
    /// 소모 아이템 자동 픽업 요청을 전송합니다.
    /// </summary>
    private void TryRequestConsumablePickup(NetworkedItem item, float currentTime)
    {
        if (item == null || item.NetworkObject == null || !item.NetworkObject.IsSpawned)
        {
            return;
        }

        int objectId = item.NetworkObject.ObjectId;
        if (_consumablePickupRequestTimes.TryGetValue(objectId, out float nextRequestTime) &&
            currentTime < nextRequestTime)
        {
            return;
        }

        _consumablePickupRequestTimes[objectId] = currentTime + CONSUMABLE_AUTO_PICKUP_RETRY_INTERVAL;
        item.RPC_RequestPickup();
    }

    private bool HasPickupLineOfSight(Vector3 detectPos, Collider itemCollider)
    {
        if (itemCollider == null)
        {
            return false;
        }

        Vector3 targetPoint = itemCollider.bounds.center;
        Vector3 direction = targetPoint - detectPos;
        float distance = direction.magnitude;
        if (distance <= 0.001f)
        {
            return true;
        }

        LayerMask obstacleLayers = ResolvePickupObstacleLayers();
        if (obstacleLayers.value == 0)
        {
            return true;
        }

        return !Physics.Raycast(
            detectPos,
            direction / distance,
            distance,
            obstacleLayers,
            QueryTriggerInteraction.Ignore);
    }

    private LayerMask ResolvePickupObstacleLayers()
    {
        return _pickupObstacleLayers.value != 0
            ? _pickupObstacleLayers
            : LayerMask.GetMask("Wall", "MapObject", "LootBox");
    }

    private void EnsureColliderBuffer()
    {
        int requiredSize = Mathf.Max(1, _maxDetectedColliders);
        if (_colliderBuffer == null || _colliderBuffer.Length != requiredSize)
        {
            _colliderBuffer = new Collider[requiredSize];
        }
    }

    private void ClearColliderBuffer(int colliderCount)
    {
        int count = Mathf.Min(colliderCount, _colliderBuffer.Length);
        for (int i = 0; i < count; i++)
        {
            _colliderBuffer[i] = null;
        }
    }

    private void ClearDetectedItems()
    {
        if (_previousItems.Count == 0 && _nearbyItems.Count == 0)
        {
            return;
        }

        _nearbyItems.Clear();
        _previousItems.Clear();
        _consumablePickupRequestTimes.Clear();
        OnItemsChanged?.Invoke(_nearbyItems);
    }

    /// <summary>
    /// 오래된 자동 픽업 요청 기록을 정리합니다.
    /// </summary>
    private void CleanupExpiredConsumableRequests(float currentTime)
    {
        if (_consumablePickupRequestTimes.Count == 0)
        {
            return;
        }

        _expiredConsumableRequestIds.Clear();
        foreach (KeyValuePair<int, float> pair in _consumablePickupRequestTimes)
        {
            if (pair.Value > currentTime)
            {
                continue;
            }

            _expiredConsumableRequestIds.Add(pair.Key);
        }

        if (_expiredConsumableRequestIds.Count == 0)
        {
            return;
        }

        for (int i = 0; i < _expiredConsumableRequestIds.Count; i++)
        {
            _consumablePickupRequestTimes.Remove(_expiredConsumableRequestIds[i]);
        }
    }

    #endregion

    #region Public Methods

    /// <summary>
    /// 현재 감지된 아이템 목록을 반환합니다.
    /// </summary>
    public List<NetworkedItem> GetNearbyItems() => _nearbyItems;

    #endregion

    #region Gizmos

    private void OnDrawGizmosSelected()
    {
        // 감지 범위 표시
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position + Vector3.up * 1f, _detectionRadius);
    }

    #endregion
}
