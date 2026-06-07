using FishNet;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

/// <summary>
/// 플레이어 인벤토리 (5칸: 무기, 방어구, 공용 아이템 3개)
/// </summary>
public class PlayerInventory : NetworkBehaviour
{
    #region Constants

    public const int SlotWeapon = 0;
    public const int SlotArmor = 1;
    public const int SlotItemStart = 2;
    // 사용 아이템 퀵슬롯 입력은 공용 아이템 슬롯 2~4번에 대응합니다.
    public const int SlotUsableStart = SlotItemStart;
    public const int SlotCount = 5;

    private const int SLOT_WEAPON = SlotWeapon;
    private const int SLOT_ARMOR = SlotArmor;
    private const int SLOT_ITEM_START = SlotItemStart;
    private const int SLOT_COUNT = SlotCount;
    private const int INVALID_USABLE_SLOT = -1;
    private const float EQUIPMENT_DEBUG_RETRY_INTERVAL = 1f;
    private const float EMPTY_CHARGE_RATIO = -1f;

    #endregion

    #region Serialized Fields

    [Header("디버그")]
    [SerializeField] private bool _enableEquipmentVisibilityDebug = false;

    [Header("사망 드랍")]
    [Tooltip("사망 시 아이템이 떠오르는 초기 속도입니다.")]
    [Min(0.1f)]
    [SerializeField] private float _deathDropUpwardSpeed = 5f;
    [Tooltip("사망 시 아이템이 퍼지는 최소 거리입니다.")]
    [Min(0.1f)]
    [SerializeField] private float _deathDropMinDistance = 1.25f;
    [Tooltip("사망 시 아이템이 퍼지는 최대 거리입니다.")]
    [Min(0.1f)]
    [SerializeField] private float _deathDropMaxDistance = 3.25f;
    [Tooltip("사망 시 아이템 드랍 시작 높이입니다.")]
    [Min(0f)]
    [SerializeField] private float _deathDropSpawnHeight = 1f;
    [Tooltip("사망 시 아이템 방향 무작위 흔들림 각도입니다.")]
    [Range(0f, 45f)]
    [SerializeField] private float _deathDropDirectionJitterAngle = 18f;
    [Tooltip("드랍 위치 안전 검사용 아이템 반경입니다.")]
    [Min(0.05f)]
    [SerializeField] private float _dropCollisionRadius = 0.35f;

    #endregion

    #region SyncVars

    /// <summary>
    /// 5칸 인벤토리 (NetworkedItem의 ObjectId 저장)
    /// 각 NetworkedItem은 독립적인 개체(탄약, 내구도 등 고유 상태 보유)이므로 ObjectId로 관리
    /// </summary>
    public readonly SyncList<int> ItemSlots = new SyncList<int>();

    /// <summary>
    /// 잔량형 아이템의 슬롯별 잔량 비율입니다.
    /// -1이면 해당 슬롯에 잔량 UI가 필요 없는 상태입니다.
    /// </summary>
    public readonly SyncList<float> ItemSlotChargeRatios = new SyncList<float>();

    /// <summary>
    /// 현재 장착 무기 슬롯
    /// </summary>
    public readonly SyncVar<int> CurrentWeaponSlot = new();

    /// <summary>
    /// 현재 선택된 사용 아이템 슬롯 (실제 인벤토리 슬롯 인덱스)
    /// </summary>
    public readonly SyncVar<int> SelectedUsableSlot = new(INVALID_USABLE_SLOT);

    /// <summary>
    /// 사용 애니메이션 중 손에 표시할 사용 아이템 NetworkObject ObjectId입니다.
    /// </summary>
    public readonly SyncVar<int> ActiveUsableUseVisualItemObjectId = new();

    #endregion

    #region Private Fields

    private NetworkedWeapon _weaponSystem;
    private NetworkedArmor _armorSystem;
    private PlayerAnimationController _animationController;
    private PlayerAimController _aimController;
    [SerializeField] private PlayerStats _playerStats;
    private int _predictedSelectedUsableSlot = INVALID_USABLE_SLOT;
    private int _localActiveUsableUseVisualItemObjectId;
    private int _appliedWeaponSlotObjectId = int.MinValue;
    private int _appliedArmorSlotObjectId = int.MinValue;
    private bool _needsEquipmentResolveRetry;
    private string _lastEquipmentRetryDebugKey = string.Empty;
    private float _nextEquipmentRetryDebugTime;
    private readonly System.Collections.Generic.List<int> _deathDropSlots = new();

    #endregion

    #region Fishnet Lifecycle

    public override void OnStartNetwork()
    {
        base.OnStartNetwork();
        
        _weaponSystem = GetComponent<NetworkedWeapon>();
        _armorSystem = GetComponent<NetworkedArmor>();
        _animationController = GetComponent<PlayerAnimationController>();
        _aimController = GetComponent<PlayerAimController>();
        PlayerCombatStateTracker.GetOrAdd(gameObject);
        PlayerItemEffectController.GetOrAdd(gameObject)?.Initialize(this);
        PlayerItemVisualController.GetOrAdd(gameObject)?.Initialize(this);
        SelectedUsableSlot.OnChange += OnSelectedUsableSlotChanged;
        ActiveUsableUseVisualItemObjectId.OnChange += OnActiveUsableUseVisualItemObjectIdChanged;

        // 서버 초기화 시 슬롯을 비우고 기본 무기 장착
        if (IsServerInitialized)
        {
            // 슬롯 초기화 (5칸)
            ItemSlots.Clear();
            ItemSlotChargeRatios.Clear();
            for (int i = 0; i < SLOT_COUNT; i++)
            {
                ItemSlots.Add(0); // 0 = 빈 슬롯
                ItemSlotChargeRatios.Add(EMPTY_CHARGE_RATIO);
            }

            SelectedUsableSlot.Value = INVALID_USABLE_SLOT;
            ActiveUsableUseVisualItemObjectId.Value = 0;
            
            InitializeDefaultWeapon();
        }

        ItemSlots.OnChange += OnItemSlotsChanged;

        if (base.Owner.IsLocalClient)
        {
            _predictedSelectedUsableSlot = SelectedUsableSlot.Value;
        }

        RefreshSelectedUsableAnimatorOverride();
        ApplyActiveUsableUseVisualItemObjectId(ActiveUsableUseVisualItemObjectId.Value);
        if (!IsServerInitialized)
        {
            RefreshEquipmentFromSlots(playWeaponEquipAudio: false);
        }

        LogEquipmentDebug("OnStartNetwork 완료");
    }

    public override void OnStopNetwork()
    {
        base.OnStopNetwork();
        ItemSlots.OnChange -= OnItemSlotsChanged;
        SelectedUsableSlot.OnChange -= OnSelectedUsableSlotChanged;
        ActiveUsableUseVisualItemObjectId.OnChange -= OnActiveUsableUseVisualItemObjectIdChanged;
    }

    private void Update()
    {
        if (!_needsEquipmentResolveRetry)
        {
            return;
        }

        LogEquipmentRetryDebug("장착 슬롯 ObjectId를 아직 NetworkedItem으로 해석하지 못해 재시도합니다.");
        RefreshEquipmentFromSlots(playWeaponEquipAudio: false);
    }

    #endregion

    #region Initialization

    /// <summary>
    /// 기본 무기를 장착합니다.
    /// </summary>
    private void InitializeDefaultWeapon()
    {
        CurrentWeaponSlot.Value = SLOT_WEAPON;

        // 기본 무기는 NetworkedItem이 아니므로 ItemSlots에는 추가하지 않고
        // NetworkedWeapon 컴포넌트에 직접 설정
        if (_playerStats != null && _playerStats.DefaultWeapon != null)
        {
            if (_weaponSystem != null)
            {
                _weaponSystem.ApplyWeaponFromInventory(_playerStats.DefaultWeapon);
                Debug.Log($"[PlayerInventory] 기본 무기 {_playerStats.DefaultWeapon.ItemName} 장착 완료!");
            }
        }
        else
        {
            Debug.LogWarning("[PlayerInventory] PlayerStats 또는 DefaultWeapon이 없습니다!");
        }
    }

    #endregion

    #region Item Management

    /// <summary>
    /// 무기가 장착되어 있는지 확인합니다.
    /// </summary>
    public bool HasWeaponEquipped()
    {
        return ItemSlots.Count > SLOT_WEAPON && ItemSlots[SLOT_WEAPON] != 0;
    }

    /// <summary>
    /// 현재 선택된 사용 아이템 슬롯 인덱스를 반환합니다.
    /// </summary>
    public int GetSelectedUsableSlotIndex()
    {
        if (IsOwner && !IsServerInitialized)
        {
            return _predictedSelectedUsableSlot;
        }

        return SelectedUsableSlot.Value;
    }

    /// <summary>
    /// 사용 아이템 슬롯 선택을 요청합니다.
    /// </summary>
    public void RequestSelectUsableQuickSlot(int quickSlotIndex)
    {
        if (!IsOwner) return;
        if (_aimController != null && _aimController.IsUsableUseLocked) return;

        if (!GameStateGate.CanUseWeaponActions())
        {
            _predictedSelectedUsableSlot = INVALID_USABLE_SLOT;
            RefreshSelectedUsableAnimatorOverride();
            ServerRpc_SelectUsableSlot(INVALID_USABLE_SLOT);
            return;
        }

        int inventorySlot = SLOT_ITEM_START + quickSlotIndex;
        if (!IsSharedItemSlot(inventorySlot))
        {
            return;
        }

        if (!IsUsableItemSlot(inventorySlot))
        {
            _predictedSelectedUsableSlot = INVALID_USABLE_SLOT;
            RefreshSelectedUsableAnimatorOverride();
            ServerRpc_SelectUsableSlot(INVALID_USABLE_SLOT);
            return;
        }

        int nextSlot = GetSelectedUsableSlotIndex() == inventorySlot
            ? INVALID_USABLE_SLOT
            : inventorySlot;

        _predictedSelectedUsableSlot = nextSlot;
        RefreshSelectedUsableAnimatorOverride();
        ServerRpc_SelectUsableSlot(nextSlot);
    }

    /// <summary>
    /// 선택된 사용 아이템의 데이터를 반환합니다.
    /// </summary>
    public UsableItemData GetSelectedUsableItemData()
    {
        int slotIndex = GetSelectedUsableSlotIndex();
        if (!IsValidUsableSlot(slotIndex))
        {
            return null;
        }

        int itemId = GetItemSlotObjectId(slotIndex);
        if (itemId == 0)
        {
            return null;
        }

        NetworkedItem item = GetNetworkedItemById(itemId);
        return item != null ? item.GetItemData() as UsableItemData : null;
    }

    /// <summary>
    /// 선택된 사용 아이템을 소모합니다.
    /// </summary>
    public bool ConsumeSelectedUsableItem()
    {
        if (!IsServerInitialized) return false;
        if (!GameStateGate.CanUseWeaponActions()) return false;

        int slotIndex = SelectedUsableSlot.Value;
        if (!IsValidUsableSlot(slotIndex))
        {
            return false;
        }

        int itemId = GetItemSlotObjectId(slotIndex);
        if (itemId == 0)
        {
            return false;
        }

        NetworkedItem item = GetNetworkedItemById(itemId);
        ItemSlots[slotIndex] = 0;
        ClearItemSlotChargeRatio(slotIndex);
        SelectedUsableSlot.Value = INVALID_USABLE_SLOT;
        RefreshSelectedUsableAnimatorOverride();

        if (item != null)
        {
            ServerManager.Despawn(item.gameObject);
        }

        return true;
    }

    /// <summary>
    /// 지정한 슬롯의 아이템을 소모 처리하고 네트워크 오브젝트를 제거합니다.
    /// </summary>
    /// <param name="slotIndex">소모할 슬롯 인덱스입니다.</param>
    /// <returns>아이템을 소모했으면 true입니다.</returns>
    public bool ConsumeItemAtSlot(int slotIndex)
    {
        if (!IsServerInitialized)
        {
            return false;
        }

        if (slotIndex < 0 || slotIndex >= SLOT_COUNT)
        {
            return false;
        }

        int itemId = GetItemSlotObjectId(slotIndex);
        if (itemId == 0)
        {
            return false;
        }

        NetworkedItem item = GetNetworkedItemById(itemId);
        ItemSlots[slotIndex] = 0;
        ClearItemSlotChargeRatio(slotIndex);
        if (SelectedUsableSlot.Value == slotIndex)
        {
            SelectedUsableSlot.Value = INVALID_USABLE_SLOT;
            RefreshSelectedUsableAnimatorOverride();
        }

        if (item != null)
        {
            ServerManager.Despawn(item.gameObject);
        }

        return true;
    }

    /// <summary>
    /// 아이템을 인벤토리에 추가합니다 (서버만).
    /// </summary>
    /// <param name="networkedItem">NetworkedItem 참조</param>
    /// <returns>성공 여부</returns>
    public bool TryAddItem(NetworkedItem networkedItem)
    {
        if (!IsServerInitialized || networkedItem == null)
            return false;

        ItemData itemData = networkedItem.GetItemData();
        if (itemData == null)
        {
            Debug.LogWarning($"[PlayerInventory] NetworkedItem의 ItemData를 찾을 수 없습니다!");
            return false;
        }

        int itemObjectId = networkedItem.NetworkObject.ObjectId;

        // 이미 인벤토리에 같은 NetworkedItem이 있으면 중복 추가 방지
        if (HasNetworkedItem(itemObjectId))
        {
            Debug.Log($"[PlayerInventory] 이미 같은 아이템을 소지하고 있습니다!");
            return false;
        }

        // 아이템 타입별로 슬롯 결정
        int targetSlot = GetSlotForItemType(itemData.ItemType);

        if (targetSlot == -1)
        {
            Debug.LogWarning($"[PlayerInventory] 알 수 없는 아이템 타입: {itemData.ItemType}");
            return false;
        }

        // 슬롯에 아이템이 이미 있는지 확인
        int currentItemId = ItemSlots[targetSlot];

        // 이미 해당 슬롯에 아이템이 있다면, 기존 아이템을 드랍하고 교체
        if (currentItemId != 0)
        {
            // 기존 아이템 드랍 (Owner를 null로 설정)
            DropItemToWorld(targetSlot);
            Debug.Log($"[PlayerInventory] 슬롯 {targetSlot}의 아이템을 교체하기 위해 드랍했습니다!");
        }

        // 아이템 추가
        SetItemSlotChargeRatioFromItem(targetSlot, networkedItem, itemData);
        ItemSlots[targetSlot] = itemObjectId;

        // NetworkedItem의 소유 플레이어를 현재 인벤토리 오브젝트로 설정하여 봇도 같은 장착 흐름을 사용합니다.
        networkedItem.SetOwnerObject(NetworkObject);
        Debug.Log($"[PlayerInventory] NetworkedItem Owner 설정: ObjectId {NetworkObject.ObjectId}, ClientId {Owner?.ClientId}");

        if (targetSlot == SelectedUsableSlot.Value && itemData is not UsableItemData)
        {
            SelectedUsableSlot.Value = INVALID_USABLE_SLOT;
        }

        if (targetSlot == SelectedUsableSlot.Value)
        {
            RefreshSelectedUsableAnimatorOverride();
        }

        Debug.Log($"[PlayerInventory] {itemData.ItemName}을(를) 슬롯 {targetSlot}에 추가했습니다!");
        return true;
    }

    /// <summary>
    /// 특정 슬롯의 아이템을 교체합니다 (서버만).
    /// </summary>
    /// <param name="slotIndex">교체할 슬롯 인덱스</param>
    /// <param name="newItem">새 NetworkedItem</param>
    /// <returns>성공 여부</returns>
    public bool SwapItem(int slotIndex, NetworkedItem newItem)
    {
        if (!IsServerInitialized || newItem == null)
            return false;

        if (!GameStateGate.CanInteractWithWorldItems())
            return false;

        if (slotIndex < 0 || slotIndex >= SLOT_COUNT)
        {
            Debug.LogWarning($"[PlayerInventory] 잘못된 슬롯 인덱스: {slotIndex}");
            return false;
        }

        ItemData newItemData = newItem.GetItemData();
        if (newItemData == null)
        {
            Debug.LogWarning($"[PlayerInventory] NetworkedItem의 ItemData를 찾을 수 없습니다!");
            return false;
        }

        if (!IsSlotCompatibleWithItem(slotIndex, newItemData))
        {
            Debug.LogWarning($"[PlayerInventory] 슬롯 {slotIndex}에 {newItemData.ItemName}을(를) 배치할 수 없습니다.");
            return false;
        }

        // 기존 아이템 드랍 (있을 경우)
        int currentItemId = ItemSlots[slotIndex];
        if (currentItemId != 0)
        {
            DropItemToWorld(slotIndex);

        }

        // 새 아이템 추가
        SetItemSlotChargeRatioFromItem(slotIndex, newItem, newItemData);
        ItemSlots[slotIndex] = newItem.NetworkObject.ObjectId;
        newItem.SetOwnerObject(NetworkObject);
        Debug.Log($"[PlayerInventory] SwapItem - NetworkedItem Owner 설정: ObjectId {NetworkObject.ObjectId}, ClientId {Owner?.ClientId}");

        if (slotIndex == SelectedUsableSlot.Value && newItemData is not UsableItemData)
        {
            SelectedUsableSlot.Value = INVALID_USABLE_SLOT;
        }

        if (slotIndex == SelectedUsableSlot.Value)
        {
            RefreshSelectedUsableAnimatorOverride();
        }

        Debug.Log($"[PlayerInventory] 슬롯 {slotIndex}을(를) {newItemData.ItemName}(으)로 교체했습니다!");
        return true;
    }

    /// <summary>
    /// 아이템을 드랍합니다 (서버만).
    /// </summary>
    /// <param name="slotIndex">슬롯 인덱스</param>
    public void DropItem(int slotIndex)
    {
        if (!IsServerInitialized)
            return;

        if (!GameStateGate.CanInteractWithWorldItems())
            return;

        if (slotIndex < 0 || slotIndex >= SLOT_COUNT)
        {
            Debug.LogWarning($"[PlayerInventory] 잘못된 슬롯 인덱스: {slotIndex}");
            return;
        }

        int itemId = ItemSlots[slotIndex];
        if (itemId == 0)
        {
            Debug.LogWarning($"[PlayerInventory] 슬롯 {slotIndex}이 비어있습니다!");
            return;
        }

        // 월드 드랍에 실패한 경우 슬롯을 비우지 않아 아이템 유실을 막습니다.
        if (!DropItemToWorld(slotIndex))
        {
            return;
        }

        // 슬롯 비우기
        ItemSlots[slotIndex] = 0;
        ClearItemSlotChargeRatio(slotIndex);
        if (SelectedUsableSlot.Value == slotIndex)
        {
            SelectedUsableSlot.Value = INVALID_USABLE_SLOT;
            RefreshSelectedUsableAnimatorOverride();
        }

        Debug.Log($"[PlayerInventory] 슬롯 {slotIndex}의 아이템을 드랍했습니다!");
    }

    /// <summary>
    /// 플레이어 사망 시 보유 중인 모든 NetworkedItem을 월드에 흩뿌립니다.
    /// </summary>
    public void DropAllItemsOnDeath()
    {
        if (!IsServerInitialized || ItemSlots.Count == 0)
        {
            return;
        }

        _deathDropSlots.Clear();
        for (int i = 0; i < SLOT_COUNT; i++)
        {
            if (GetItemSlotObjectId(i) != 0)
            {
                _deathDropSlots.Add(i);
            }
        }

        int dropCount = _deathDropSlots.Count;
        if (dropCount == 0)
        {
            return;
        }

        Vector3 origin = transform.position;
        float baseAngle = UnityEngine.Random.Range(0f, 360f);
        float maxDistance = Mathf.Max(_deathDropMinDistance, _deathDropMaxDistance);

        int droppedCount = 0;
        for (int i = 0; i < dropCount; i++)
        {
            int slotIndex = _deathDropSlots[i];
            int itemObjectId = GetItemSlotObjectId(slotIndex);
            if (itemObjectId == 0)
            {
                continue;
            }

            float spreadAngle = baseAngle + (360f / dropCount) * i +
                                UnityEngine.Random.Range(-_deathDropDirectionJitterAngle, _deathDropDirectionJitterAngle);
            Vector3 dropDirection = Quaternion.Euler(0f, spreadAngle, 0f) * Vector3.forward;
            float dropDistance = UnityEngine.Random.Range(_deathDropMinDistance, maxDistance);

            if (DropItemToWorld(slotIndex, origin, dropDirection, dropDistance, _deathDropUpwardSpeed, true))
            {
                droppedCount++;
            }

            // 사망한 플레이어의 유령 소유 슬롯이 남지 않도록 드랍 실패 슬롯도 정리합니다.
            ItemSlots[slotIndex] = 0;
            ClearItemSlotChargeRatio(slotIndex);
        }

        SelectedUsableSlot.Value = INVALID_USABLE_SLOT;
        ActiveUsableUseVisualItemObjectId.Value = 0;
        _predictedSelectedUsableSlot = INVALID_USABLE_SLOT;
        RefreshSelectedUsableAnimatorOverride();
        RefreshEquipmentFromSlots(playWeaponEquipAudio: false);

        Debug.Log($"[PlayerInventory] 사망으로 보유 아이템 {droppedCount}/{dropCount}개를 드랍했습니다.");
    }

    /// <summary>
    /// 아이템을 월드에 드랍합니다 (Owner를 null로 설정).
    /// </summary>
    private bool DropItemToWorld(int slotIndex)
    {
        Vector3 dropDirection = transform.forward.sqrMagnitude > 0.0001f
            ? transform.forward
            : Vector3.forward;
        return DropItemToWorld(
            slotIndex,
            transform.position,
            dropDirection,
            0.85f,
            0f,
            false);
    }

    private bool DropItemToWorld(
        int slotIndex,
        Vector3 dropOrigin,
        Vector3 dropDirection,
        float dropDistance,
        float upwardSpeed,
        bool useScatterAnimation)
    {
        int itemId = ItemSlots[slotIndex];
        if (itemId == 0) return false;

        // ObjectId로 NetworkedItem 찾기
        NetworkedItem item = GetNetworkedItemById(itemId);
        if (item != null)
        {
            // 무기 드랍 시 현재 탄약 상태를 아이템 데이터에 백업하여 유지
            if (slotIndex == SLOT_WEAPON && _weaponSystem != null && item.GetItemData() is GunData gunData)
            {
                item.CurrentAmmo.Value = Mathf.Clamp(_weaponSystem.CurrentAmmo.Value, 0, gunData.MagazineSize);
                item.TotalAmmo.Value = Mathf.Clamp(_weaponSystem.TotalAmmo.Value, 0, gunData.MaxAmmo);
            }
            else if (slotIndex == SLOT_WEAPON &&
                     _weaponSystem != null &&
                     item.GetItemData() is MeleeWeaponData meleeData &&
                     meleeData.HasSkill &&
                     meleeData.SkillData != null &&
                     meleeData.SkillData.UsesCharges)
            {
                item.SkillCharges.Value = Mathf.Clamp(
                    _weaponSystem.CurrentSkillCharges,
                    0,
                    meleeData.SkillData.MaxCharges);
            }

            Vector3 spawnPosition = dropOrigin + Vector3.up * (useScatterAnimation
                ? _deathDropSpawnHeight
                : ItemDropUtility.DEFAULT_ITEM_CENTER_HEIGHT);

            if (!ItemDropUtility.TryFindSafeDropPosition(
                    dropOrigin,
                    dropDirection,
                    dropDistance,
                    out Vector3 landingPosition,
                    _dropCollisionRadius))
            {
                Vector3 flattenedDirection = dropDirection;
                flattenedDirection.y = 0f;
                if (flattenedDirection.sqrMagnitude <= 0.0001f)
                {
                    flattenedDirection = Vector3.forward;
                }

                landingPosition = dropOrigin + flattenedDirection.normalized * Mathf.Max(0.35f, dropDistance * 0.5f) +
                                  Vector3.up * ItemDropUtility.DEFAULT_ITEM_CENTER_HEIGHT;
            }

            Vector3 initialVelocity = useScatterAnimation
                ? ItemDropUtility.CalculateLaunchVelocity(
                    spawnPosition,
                    landingPosition,
                    upwardSpeed,
                    item.DropGravity)
                : Vector3.zero;
            Vector3 dropPosition = useScatterAnimation ? spawnPosition : landingPosition;
            item.PrepareAsWorldDrop(dropPosition, Quaternion.Euler(0, -90, 0), initialVelocity);
            return true;
        }

        Debug.LogWarning($"[PlayerInventory] ObjectId {itemId}에 해당하는 NetworkedItem을 찾을 수 없습니다!");
        return false;
    }

    #endregion

    #region RPC Methods

    /// <summary>
    /// 클라이언트 → 서버: 아이템 드랍 요청
    /// </summary>
    [ServerRpc]
    public void RPC_RequestDropItem(int slotIndex)
    {
        if (!GameStateGate.CanInteractWithWorldItems())
        {
            return;
        }

        DropItem(slotIndex);
    }

    /// <summary>
    /// 클라이언트 → 서버: 현재 무기 드랍 요청 (G키)
    /// </summary>
    [ServerRpc]
    public void RPC_RequestDropCurrentWeapon()
    {
        if (!GameStateGate.CanInteractWithWorldItems())
        {
            return;
        }

        DropItem(SLOT_WEAPON);
    }

    /// <summary>
    /// 클라이언트 → 서버: 사용 아이템 슬롯 선택 요청
    /// </summary>
    [ServerRpc]
    private void ServerRpc_SelectUsableSlot(int slotIndex)
    {
        if (!GameStateGate.CanUseWeaponActions())
        {
            SelectedUsableSlot.Value = INVALID_USABLE_SLOT;
            RefreshSelectedUsableAnimatorOverride();
            return;
        }

        if (_aimController != null && _aimController.IsUsableUseLocked)
        {
            return;
        }

        if (slotIndex != INVALID_USABLE_SLOT && !IsValidUsableSlot(slotIndex))
        {
            return;
        }

        if (slotIndex != INVALID_USABLE_SLOT && !IsUsableItemSlot(slotIndex))
        {
            SelectedUsableSlot.Value = INVALID_USABLE_SLOT;
            RefreshSelectedUsableAnimatorOverride();
            return;
        }

        SelectedUsableSlot.Value = slotIndex;
        RefreshSelectedUsableAnimatorOverride();
    }

    /// <summary>
    /// 클라이언트 → 서버: 특정 슬롯으로 아이템 교체 요청 (픽업 패널에서 드래그)
    /// </summary>
    [ServerRpc(RequireOwnership = false)]
    public void RPC_RequestSwapItem(int slotIndex, int itemObjectId, NetworkConnection sender = null)
    {
        if (!IsServerInitialized) return;

        if (!GameStateGate.CanInteractWithWorldItems())
        {
            return;
        }

        if (sender == null || sender.FirstObject == null || sender.FirstObject != NetworkObject)
        {
            Debug.LogWarning("[PlayerInventory] RPC_RequestSwapItem - 요청자가 이 인벤토리의 소유자가 아닙니다.");
            return;
        }

        PlayerController playerController = sender.FirstObject.GetComponent<PlayerController>();
        if (playerController != null && playerController.IsDashActionLocked)
        {
            return;
        }

        NetworkedItem item = GetNetworkedItemById(itemObjectId);
        if (item == null)
        {
            Debug.LogWarning($"[PlayerInventory] RPC_RequestSwapItem - ObjectId {itemObjectId} 아이템을 찾을 수 없습니다.");
            return;
        }

        if (item.OwnerConnection.Value != null || item.OwnerObjectId.Value != 0)
        {
            Debug.LogWarning($"[PlayerInventory] RPC_RequestSwapItem - 이미 소유된 아이템입니다: OwnerClient={item.OwnerConnection.Value?.ClientId}, OwnerObjectId={item.OwnerObjectId.Value}");
            return;
        }

        if (!item.CanBePickedUpBy(sender))
        {
            return;
        }

        if (!IsSlotCompatibleWithItem(slotIndex, item.GetItemData()))
        {
            Debug.LogWarning($"[PlayerInventory] RPC_RequestSwapItem - 슬롯 {slotIndex}에 배치할 수 없는 아이템입니다.");
            return;
        }

        Vector3 pickupPosition = item.transform.position;
        string pickupItemId = item.ItemID.Value;

        SwapItem(slotIndex, item);

        if (sender != null)
        {
            // Why: 픽업음은 로컬 피드백이므로 실제 픽업을 확정한 플레이어에게만 전달합니다.
            TargetRpc_PlayPickupAudio(sender, pickupItemId, pickupPosition);
        }
    }

    [TargetRpc]
    private void TargetRpc_PlayPickupAudio(NetworkConnection conn, string itemId, Vector3 pickupPosition)
    {
        AudioCue pickupAudioCue = ItemDatabase.GetItem(itemId)?.PickupAudioCue;
        AudioManager.Instance?.PlayWorldOneShot(pickupAudioCue, pickupPosition);
    }

    #endregion

    #region Helper Methods

    private void EnsureItemSlotChargeRatioSlots()
    {
        if (!IsServerInitialized)
        {
            return;
        }

        while (ItemSlotChargeRatios.Count < SLOT_COUNT)
        {
            ItemSlotChargeRatios.Add(EMPTY_CHARGE_RATIO);
        }
    }

    private void SetItemSlotChargeRatioFromItem(int slotIndex, NetworkedItem item, ItemData itemData)
    {
        if (!IsServerInitialized || slotIndex < 0 || slotIndex >= SLOT_COUNT)
        {
            return;
        }

        EnsureItemSlotChargeRatioSlots();
        if (item == null || itemData is not OxygenTankItemData oxygenTankData)
        {
            ItemSlotChargeRatios[slotIndex] = EMPTY_CHARGE_RATIO;
            return;
        }

        item.InitializeChargeIfNeeded(oxygenTankData.TotalDamageCapacity);
        ItemSlotChargeRatios[slotIndex] = item.ChargeRatio;
    }

    private void ClearItemSlotChargeRatio(int slotIndex)
    {
        if (!IsServerInitialized || slotIndex < 0 || slotIndex >= SLOT_COUNT)
        {
            return;
        }

        EnsureItemSlotChargeRatioSlots();
        ItemSlotChargeRatios[slotIndex] = EMPTY_CHARGE_RATIO;
    }

    /// <summary>
    /// 지정한 아이템을 자동 배치할 슬롯 인덱스를 반환합니다.
    /// </summary>
    /// <param name="itemData">배치할 아이템 데이터입니다.</param>
    /// <returns>배치 가능한 슬롯 인덱스입니다. 배치할 수 없으면 -1입니다.</returns>
    public int GetPreferredSlotForItem(ItemData itemData)
    {
        if (itemData == null)
        {
            return -1;
        }

        return GetSlotForItemType(itemData.ItemType);
    }

    /// <summary>
    /// 지정한 아이템을 특정 슬롯에 배치할 수 있는지 반환합니다.
    /// </summary>
    /// <param name="slotIndex">확인할 슬롯 인덱스입니다.</param>
    /// <param name="itemData">배치할 아이템 데이터입니다.</param>
    /// <returns>배치할 수 있으면 true입니다.</returns>
    public bool CanPlaceItemInSlot(int slotIndex, ItemData itemData)
    {
        return IsSlotCompatibleWithItem(slotIndex, itemData);
    }

    /// <summary>
    /// 아이템 타입에 맞는 슬롯 인덱스를 반환합니다.
    /// </summary>
    private int GetSlotForItemType(ItemType itemType)
    {
        return itemType switch
        {
            ItemType.Weapon => SLOT_WEAPON,
            ItemType.Armor => SLOT_ARMOR,
            ItemType.Passive => GetPassiveItemSlot(),
            ItemType.Utility => GetFirstEmptyItemSlot(),
            ItemType.Usable => GetFirstEmptyItemSlot(),
            ItemType.Consumable => GetFirstEmptyItemSlot(),
            _ => -1
        };
    }

    /// <summary>
    /// 패시브 아이템이 들어갈 슬롯을 반환합니다.
    /// </summary>
    private int GetPassiveItemSlot()
    {
        int existingPassiveSlot = GetFirstSlotIndexOfItemType(ItemType.Passive);
        return existingPassiveSlot != -1
            ? existingPassiveSlot
            : GetFirstEmptyItemSlot();
    }

    /// <summary>
    /// 빈 공용 아이템 슬롯을 찾아 반환
    /// 빈 슬롯이 없으면 -1 반환
    /// </summary>
    private int GetFirstEmptyItemSlot()
    {
        for (int i = SLOT_ITEM_START; i < SLOT_COUNT; i++)
        {
            if (i < ItemSlots.Count && ItemSlots[i] == 0)
            {
                return i;
            }
        }
        // 모든 슬롯이 차있으면 -1 반환
        return -1;
    }

    /// <summary>
    /// 공용 아이템 슬롯인지 확인합니다.
    /// </summary>
    public static bool IsSharedItemSlot(int slotIndex)
    {
        return slotIndex >= SLOT_ITEM_START && slotIndex < SLOT_COUNT;
    }

    /// <summary>
    /// 사용 아이템을 선택할 수 있는 슬롯인지 확인합니다.
    /// </summary>
    private bool IsValidUsableSlot(int slotIndex)
    {
        return IsSharedItemSlot(slotIndex);
    }

    private bool IsUsableItemSlot(int slotIndex)
    {
        if (!IsValidUsableSlot(slotIndex))
        {
            return false;
        }

        NetworkedItem item = GetNetworkedItemById(GetItemSlotObjectId(slotIndex));
        return item != null && item.GetItemData() is UsableItemData;
    }

    private bool IsSlotCompatibleWithItem(int slotIndex, ItemData itemData)
    {
        if (itemData == null || slotIndex < 0 || slotIndex >= SLOT_COUNT)
        {
            return false;
        }

        return itemData.ItemType switch
        {
            ItemType.Weapon => slotIndex == SLOT_WEAPON,
            ItemType.Armor => slotIndex == SLOT_ARMOR,
            ItemType.Passive => CanPlacePassiveItemInSlot(slotIndex),
            ItemType.Utility => IsSharedItemSlot(slotIndex),
            ItemType.Usable => IsSharedItemSlot(slotIndex),
            ItemType.Consumable => IsSharedItemSlot(slotIndex),
            _ => false
        };
    }

    private bool CanPlacePassiveItemInSlot(int slotIndex)
    {
        if (!IsSharedItemSlot(slotIndex))
        {
            return false;
        }

        int existingPassiveSlot = GetFirstSlotIndexOfItemType(ItemType.Passive);
        return existingPassiveSlot == -1 || existingPassiveSlot == slotIndex;
    }

    /// <summary>
    /// 인벤토리에 특정 NetworkedItem이 있는지 확인합니다.
    /// </summary>
    private bool HasNetworkedItem(int itemObjectId)
    {
        for (int i = 0; i < SLOT_COUNT; i++)
        {
            if (i < ItemSlots.Count && ItemSlots[i] == itemObjectId)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 특정 슬롯의 아이템 ObjectId를 반환합니다.
    /// </summary>
    public int GetItemSlotObjectId(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= ItemSlots.Count)
            return 0;
        return ItemSlots[slotIndex];
    }

    /// <summary>
    /// 지정 슬롯의 잔량형 아이템 게이지 비율을 반환합니다.
    /// </summary>
    /// <param name="slotIndex">확인할 슬롯 인덱스입니다.</param>
    /// <param name="chargeRatio">0~1 사이 잔량 비율입니다.</param>
    /// <returns>해당 슬롯에 표시할 잔량 비율이 있으면 true입니다.</returns>
    public bool TryGetItemSlotChargeRatio(int slotIndex, out float chargeRatio)
    {
        chargeRatio = 0f;
        if (slotIndex < 0 || slotIndex >= ItemSlotChargeRatios.Count)
        {
            return false;
        }

        float storedRatio = ItemSlotChargeRatios[slotIndex];
        if (storedRatio < 0f)
        {
            return false;
        }

        chargeRatio = Mathf.Clamp01(storedRatio);
        return true;
    }

    /// <summary>
    /// 서버 권한으로 지정 슬롯의 잔량형 아이템 게이지 비율을 갱신합니다.
    /// </summary>
    /// <param name="slotIndex">갱신할 슬롯 인덱스입니다.</param>
    /// <param name="chargeRatio">0~1 사이 잔량 비율입니다.</param>
    public void SetItemSlotChargeRatio(int slotIndex, float chargeRatio)
    {
        if (!IsServerInitialized || slotIndex < 0 || slotIndex >= SLOT_COUNT)
        {
            return;
        }

        EnsureItemSlotChargeRatioSlots();
        ItemSlotChargeRatios[slotIndex] = Mathf.Clamp01(chargeRatio);
    }

    /// <summary>
    /// ObjectId로 NetworkedItem을 찾습니다.
    /// </summary>
    public NetworkedItem GetNetworkedItemById(int objectId)
    {
        if (objectId == 0) return null;

        // ServerManager를 통해 ObjectId에 해당하는 NetworkObject 검색
        if (InstanceFinder.ServerManager != null &&   
            InstanceFinder.ServerManager.Objects.Spawned.TryGetValue(objectId, out NetworkObject netObj))
        {
            return netObj.GetComponent<NetworkedItem>();
        }
        
        // [Add] ClientManager에서도 검색 (클라이언트 로직용)
        if (InstanceFinder.ClientManager != null &&
            InstanceFinder.ClientManager.Objects.Spawned.TryGetValue(objectId, out NetworkObject netObjClient))
        {
            return netObjClient.GetComponent<NetworkedItem>();
        }

        return null;
    }

    /// <summary>
    /// 아이템 타입에 해당하는 슬롯에 장착된 NetworkedItem을 반환합니다.
    /// </summary>
    public NetworkedItem GetEquippedItem(ItemType itemType)
    {
        int slotIndex = itemType == ItemType.Usable
            ? GetSelectedUsableSlotIndex()
            : GetFirstSlotIndexOfItemType(itemType);
        if (slotIndex == -1) return null;

        int itemId = GetItemSlotObjectId(slotIndex);
        if (itemId == 0) return null;

        NetworkedItem item = GetNetworkedItemById(itemId);
        if (item != null && item.GetItemData()?.ItemType != itemType)
        {
            return null;
        }

        return item;
    }

    /// <summary>
    /// 공용 아이템 슬롯에서 지정 타입의 첫 아이템 슬롯 인덱스를 반환합니다.
    /// </summary>
    /// <param name="itemType">검색할 아이템 타입입니다.</param>
    /// <returns>아이템이 있으면 슬롯 인덱스, 없으면 -1입니다.</returns>
    public int GetFirstSlotIndexOfItemType(ItemType itemType)
    {
        if (itemType == ItemType.Weapon)
        {
            return SLOT_WEAPON;
        }

        if (itemType == ItemType.Armor)
        {
            return SLOT_ARMOR;
        }

        for (int i = SLOT_ITEM_START; i < SLOT_COUNT; i++)
        {
            NetworkedItem item = GetNetworkedItemById(GetItemSlotObjectId(i));
            if (item != null && item.GetItemData()?.ItemType == itemType)
            {
                return i;
            }
        }

        return -1;
    }

    private void OnItemSlotsChanged(SyncListOperation op, int index, int oldItem, int newItem, bool asServer)
    {
        LogEquipmentDebug($"ItemSlots 변경: Op={op}, Slot={GetSlotDebugName(index)}, Old={oldItem}, New={newItem}, AsServer={asServer}");

        if (op == SyncListOperation.Complete || op == SyncListOperation.Clear)
        {
            RefreshEquipmentFromSlots(playWeaponEquipAudio: false);
            RefreshSelectedUsableAnimatorOverride();
            return;
        }

        if (index == SLOT_WEAPON)
        {
            bool playEquipAudio = !asServer && oldItem != newItem && newItem != 0;
            if (!ApplyWeaponSlotFromInventory(playEquipAudio))
            {
                _needsEquipmentResolveRetry = true;
            }
        }
        else if (index == SLOT_ARMOR)
        {
            if (!ApplyArmorSlotFromInventory())
            {
                _needsEquipmentResolveRetry = true;
            }
        }

        if (index == SelectedUsableSlot.Value)
        {
            RefreshSelectedUsableAnimatorOverride();
        }
    }

    private void RefreshEquipmentFromSlots(bool playWeaponEquipAudio)
    {
        _needsEquipmentResolveRetry = false;

        if (!ApplyWeaponSlotFromInventory(playWeaponEquipAudio))
        {
            _needsEquipmentResolveRetry = true;
        }

        if (!ApplyArmorSlotFromInventory())
        {
            _needsEquipmentResolveRetry = true;
        }
    }

    private bool ApplyWeaponSlotFromInventory(bool playEquipAudio)
    {
        if (_weaponSystem == null)
        {
            return true;
        }

        int itemObjectId = GetItemSlotObjectId(SLOT_WEAPON);
        if (itemObjectId == 0)
        {
            if (_appliedWeaponSlotObjectId != itemObjectId)
            {
                EquipDefaultWeapon();
                _appliedWeaponSlotObjectId = itemObjectId;
            }

            return true;
        }

        if (_appliedWeaponSlotObjectId == itemObjectId && !playEquipAudio)
        {
            return true;
        }

        NetworkedItem item = GetNetworkedItemById(itemObjectId);
        if (item == null)
        {
            LogEquipmentRetryDebug($"무기 슬롯 아이템을 Spawned 목록에서 찾지 못했습니다. ObjectId={itemObjectId}");
            return false;
        }

        ItemData itemData = item.GetItemData();
        if (itemData == null)
        {
            LogEquipmentRetryDebug($"무기 슬롯 아이템의 ItemData가 아직 준비되지 않았습니다. {FormatNetworkedItemDebug(item)}");
            return false;
        }

        if (itemData is not WeaponData weaponData)
        {
            Debug.LogWarning($"[PlayerInventory] 무기 슬롯의 아이템이 WeaponData가 아닙니다. ObjectId={itemObjectId}");
            _appliedWeaponSlotObjectId = itemObjectId;
            return true;
        }

        EquipWeapon(weaponData, item, playEquipAudio);
        _appliedWeaponSlotObjectId = itemObjectId;
        LogEquipmentDebug($"무기 슬롯 적용 완료: Item={FormatNetworkedItemDebug(item)}, Weapon={weaponData.ItemName}, PlayAudio={playEquipAudio}");
        return true;
    }

    private bool ApplyArmorSlotFromInventory()
    {
        if (_armorSystem == null)
        {
            return true;
        }

        int itemObjectId = GetItemSlotObjectId(SLOT_ARMOR);
        if (itemObjectId == 0)
        {
            if (_appliedArmorSlotObjectId != itemObjectId)
            {
                UnequipArmor();
                _appliedArmorSlotObjectId = itemObjectId;
            }

            return true;
        }

        if (_appliedArmorSlotObjectId == itemObjectId)
        {
            return true;
        }

        NetworkedItem item = GetNetworkedItemById(itemObjectId);
        if (item == null)
        {
            LogEquipmentRetryDebug($"방어구 슬롯 아이템을 Spawned 목록에서 찾지 못했습니다. ObjectId={itemObjectId}");
            return false;
        }

        ItemData itemData = item.GetItemData();
        if (itemData == null)
        {
            LogEquipmentRetryDebug($"방어구 슬롯 아이템의 ItemData가 아직 준비되지 않았습니다. {FormatNetworkedItemDebug(item)}");
            return false;
        }

        if (itemData is not ArmorItemData armorData)
        {
            Debug.LogWarning($"[PlayerInventory] 방어구 슬롯의 아이템이 ArmorItemData가 아닙니다. ObjectId={itemObjectId}");
            _appliedArmorSlotObjectId = itemObjectId;
            return true;
        }

        EquipArmor(armorData, item);
        _appliedArmorSlotObjectId = itemObjectId;
        LogEquipmentDebug($"방어구 슬롯 적용 완료: Item={FormatNetworkedItemDebug(item)}, Armor={armorData.ItemName}");
        return true;
    }

    private void LogEquipmentRetryDebug(string message)
    {
    }

    private void LogEquipmentDebug(string message)
    {
    }

    private string BuildInventoryDebugContext(int objectId)
    {
        return $"Player={name}(ObjectId={objectId}, Owner={Owner?.ClientId ?? -1}, " +
               $"S={IsServerInitialized}, C={IsClientInitialized}, O={IsOwner}, Obs={Observers.Count}), " +
               $"Slots={FormatSlots()}, AppliedWeapon={_appliedWeaponSlotObjectId}, " +
               $"AppliedArmor={_appliedArmorSlotObjectId}, Retry={_needsEquipmentResolveRetry}";
    }

    private string FormatSlots()
    {
        if (ItemSlots.Count == 0)
        {
            return "[]";
        }

        string result = "[";
        for (int i = 0; i < ItemSlots.Count; i++)
        {
            if (i > 0)
            {
                result += ", ";
            }

            result += $"{GetSlotDebugName(i)}={ItemSlots[i]}";
        }

        return result + "]";
    }

    private static string GetSlotDebugName(int slotIndex)
    {
        return slotIndex switch
        {
            SLOT_WEAPON => "Weapon",
            SLOT_ARMOR => "Armor",
            2 => "Item0",
            3 => "Item1",
            4 => "Item2",
            _ => $"Slot{slotIndex}"
        };
    }

    private static string FormatNetworkedItemDebug(NetworkedItem item)
    {
        if (item == null)
        {
            return "null";
        }

        NetworkObject itemObject = item.NetworkObject;
        return $"{item.name}(ObjectId={itemObject?.ObjectId ?? 0}, ItemID={item.ItemID.Value}, " +
               $"Dropped={item.IsDropped.Value}, OwnerObjectId={item.OwnerObjectId.Value}, " +
               $"OwnerClient={item.OwnerConnection.Value?.ClientId ?? -1}, IsSpawned={itemObject?.IsSpawned ?? false})";
    }

    private void OnSelectedUsableSlotChanged(int prev, int next, bool asServer)
    {
        if (!asServer && IsOwner)
        {
            _predictedSelectedUsableSlot = next;
        }

        RefreshSelectedUsableAnimatorOverride();
    }

    private void RefreshSelectedUsableAnimatorOverride()
    {
        UsableItemData selectedUsable = GetSelectedUsableItemData();
        if (_animationController != null)
        {
            _animationController.SetUsableAnimator(selectedUsable != null ? selectedUsable.OverrideController : null);
        }

        if (selectedUsable == null)
        {
            SetSelectedUsableUseVisualActive(false);
        }
    }

    /// <summary>
    /// 사용 애니메이션 중 손에 보여줄 사용 아이템과 무기 비활성 상태를 갱신합니다.
    /// </summary>
    public void SetSelectedUsableUseVisualActive(bool isActive)
    {
        int visualItemObjectId = 0;
        if (isActive)
        {
            NetworkedItem selectedUsableItem = GetEquippedItem(ItemType.Usable);
            if (selectedUsableItem != null)
            {
                visualItemObjectId = selectedUsableItem.NetworkObject.ObjectId;
            }
        }

        if (IsServerInitialized)
        {
            ActiveUsableUseVisualItemObjectId.Value = visualItemObjectId;
        }

        ApplyActiveUsableUseVisualItemObjectId(visualItemObjectId);
    }

    private void OnActiveUsableUseVisualItemObjectIdChanged(int prev, int next, bool asServer)
    {
        if (asServer)
        {
            return;
        }

        ApplyActiveUsableUseVisualItemObjectId(next);
    }

    private void ApplyActiveUsableUseVisualItemObjectId(int visualItemObjectId)
    {
        _localActiveUsableUseVisualItemObjectId = visualItemObjectId;
        _weaponSystem?.SetWeaponDisabledByUsable(GetActiveUsableUseVisualItemObjectId() != 0);
    }

    /// <summary>
    /// 해당 사용 아이템이 현재 사용 애니메이션 표시 대상인지 반환합니다.
    /// </summary>
    public bool IsUsableItemVisibleForUse(NetworkedItem item)
    {
        int activeVisualItemObjectId = GetActiveUsableUseVisualItemObjectId();

        return item != null &&
               activeVisualItemObjectId != 0 &&
               item.NetworkObject != null &&
               item.NetworkObject.ObjectId == activeVisualItemObjectId;
    }

    /// <summary>
    /// 사용 아이템 사용 애니메이션 중 손 표시가 활성화되어 있는지 반환합니다.
    /// </summary>
    public bool IsUsableUseVisualActive()
    {
        return GetActiveUsableUseVisualItemObjectId() != 0;
    }

    private int GetActiveUsableUseVisualItemObjectId()
    {
        return ActiveUsableUseVisualItemObjectId.Value != 0
            ? ActiveUsableUseVisualItemObjectId.Value
            : _localActiveUsableUseVisualItemObjectId;
    }

    /// <summary>
    /// 무기를 장착합니다. NetworkedItem이 제공되면 저장된 탄약을 적용합니다.
    /// </summary>
    private void EquipWeapon(WeaponData weaponData, NetworkedItem sourceItem = null, bool playEquipAudio = false)
    {
        if (_weaponSystem == null)
            return;

        int currentAmmo = -1;
        int totalAmmo = -1;
        int skillCharges = -1;

        if (sourceItem != null && weaponData is GunData gunData)
        {
            currentAmmo = Mathf.Clamp(sourceItem.CurrentAmmo.Value, 0, gunData.MagazineSize);
            totalAmmo = Mathf.Clamp(sourceItem.TotalAmmo.Value, 0, gunData.MaxAmmo);
        }
        else if (sourceItem != null &&
                 weaponData is MeleeWeaponData meleeData &&
                 meleeData.HasSkill &&
                 meleeData.SkillData != null &&
                 meleeData.SkillData.UsesCharges)
        {
            skillCharges = Mathf.Clamp(sourceItem.SkillCharges.Value, 0, meleeData.SkillData.MaxCharges);
        }

        _weaponSystem.ApplyWeaponFromInventory(weaponData, currentAmmo, totalAmmo, playEquipAudio, skillCharges);
        string resourceLog = currentAmmo >= 0
            ? $"{currentAmmo}/{totalAmmo}"
            : skillCharges >= 0
                ? $"{skillCharges}/{(weaponData as MeleeWeaponData)?.SkillData?.MaxCharges ?? 0}"
                : "기본값";
        Debug.Log($"[PlayerInventory] {weaponData.ItemName} 장착! (자원 적용: {resourceLog})");
    }

    /// <summary>
    /// 무기를 해제합니다.
    /// </summary>
    private void UnequipWeapon()
    {
        if (_weaponSystem == null)
            return;

        _weaponSystem.ApplyWeaponFromInventory(null);
        Debug.Log("[PlayerInventory] 무기 해제!");
    }

    /// <summary>
    /// 기본 무기(주먹)로 돌아갑니다.
    /// </summary>
    private void EquipDefaultWeapon()
    {
        if (_weaponSystem == null)
            return;

        if (_playerStats != null && _playerStats.DefaultWeapon != null)
        {
            // [Fix] 드랍된 아이템 참조(currentEquippedItem)를 제거하기 위해 명시적으로 Detach 호출
            _weaponSystem.OnWeaponDetached();

            _weaponSystem.ApplyWeaponFromInventory(_playerStats.DefaultWeapon);
            Debug.Log($"[PlayerInventory] 기본 무기 {_playerStats.DefaultWeapon.ItemName}로 돌아감!");
        }
        else
        {
            _weaponSystem.ApplyWeaponFromInventory(null);
            Debug.LogWarning("[PlayerInventory] 기본 무기가 없습니다!");
        }
    }

    /// <summary>
    /// 방어구를 장착합니다.
    /// </summary>
    private void EquipArmor(ArmorItemData armorData, NetworkedItem sourceItem = null)
    {
        if (_armorSystem == null)
            return;

        _armorSystem.ApplyArmorFromInventory(armorData);
        Debug.Log($"[PlayerInventory] {armorData.ItemName} 장착! (방어력: {armorData.Defense})");
    }

    /// <summary>
    /// 방어구를 해제합니다.
    /// </summary>
    private void UnequipArmor()
    {
        if (_armorSystem == null)
            return;

        _armorSystem.ApplyArmorFromInventory(null);
        Debug.Log("[PlayerInventory] 방어구 해제!");
    }

    #endregion
}
