using UnityEngine;

/// <summary>
/// 플레이어가 보유한 패시브/유틸리티/액티브 아이템 효과를 계산하고 적용합니다.
/// </summary>
public class PlayerItemEffectController : MonoBehaviour
{
    #region Constants

    private const float MAX_ATTACK_SPEED_BONUS = 2f;
    private const float MAX_MOVE_SPEED_BONUS = 1.5f;
    private const float MAX_VISION_RANGE_BONUS = 2f;

    #endregion

    #region Private Fields

    private PlayerInventory _inventory;
    private PlayerCombat _combat;
    private PlayerCombatStateTracker _combatStateTracker;
    private float _nextRepairTickTime;
    private float _meleeAttackSpeedBuffBonus;
    private float _meleeAttackSpeedBuffEndTime;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        CacheComponents();
    }

    private void Update()
    {
        CacheComponents();
        UpdateMeleeAttackSpeedBuff();
        UpdateEmergencyRepairDrone();
    }

    #endregion

    #region Initialization

    /// <summary>
    /// 지정된 인벤토리를 기준으로 효과 컨트롤러를 초기화합니다.
    /// </summary>
    /// <param name="inventory">플레이어 인벤토리입니다.</param>
    public void Initialize(PlayerInventory inventory)
    {
        _inventory = inventory;
        CacheComponents();
    }

    /// <summary>
    /// 지정된 게임 오브젝트에서 효과 컨트롤러를 찾거나 새로 추가합니다.
    /// </summary>
    /// <param name="owner">효과 컨트롤러를 보유할 게임 오브젝트입니다.</param>
    /// <returns>효과 컨트롤러 인스턴스입니다.</returns>
    public static PlayerItemEffectController GetOrAdd(GameObject owner)
    {
        if (owner == null)
        {
            return null;
        }

        if (!owner.TryGetComponent(out PlayerItemEffectController controller))
        {
            controller = owner.AddComponent<PlayerItemEffectController>();
        }

        controller.CacheComponents();
        return controller;
    }

    #endregion

    #region Stat Query

    /// <summary>
    /// 아이템 이동속도 배수를 반환합니다.
    /// </summary>
    public float GetMoveSpeedMultiplier()
    {
        float bonus = 0f;

        foreach (AcceleratorPendantItemData accelerator in GetItemDataInSharedSlots<AcceleratorPendantItemData>())
        {
            bonus += accelerator.MoveSpeedPercentBonus;
        }

        return 1f + Mathf.Clamp(bonus, 0f, MAX_MOVE_SPEED_BONUS);
    }

    /// <summary>
    /// 아이템 공격속도 배수를 반환합니다.
    /// </summary>
    /// <param name="weaponData">현재 무기 데이터입니다.</param>
    public float GetAttackSpeedMultiplier(WeaponData weaponData)
    {
        float bonus = 0f;

        foreach (AcceleratorPendantItemData accelerator in GetItemDataInSharedSlots<AcceleratorPendantItemData>())
        {
            bonus += accelerator.AttackSpeedPercentBonus;
        }

        if (weaponData is MeleeWeaponData)
        {
            bonus += GetActiveMeleeAttackSpeedBonus();
        }

        return 1f + Mathf.Clamp(bonus, 0f, MAX_ATTACK_SPEED_BONUS);
    }

    /// <summary>
    /// 아이템 시야 범위 배수를 반환합니다.
    /// </summary>
    public float GetVisionRangeMultiplier()
    {
        float bonus = 0f;

        foreach (ReconDroneItemData reconDrone in GetItemDataInSharedSlots<ReconDroneItemData>())
        {
            bonus += reconDrone.VisionRangePercentBonus;
        }

        return 1f + Mathf.Clamp(bonus, 0f, MAX_VISION_RANGE_BONUS);
    }

    #endregion

    #region Runtime Effects

    /// <summary>
    /// 근접 공격속도 버프를 적용합니다.
    /// </summary>
    /// <param name="bonus">공격속도 비율 보너스입니다.</param>
    /// <param name="duration">지속 시간입니다.</param>
    public void ApplyMeleeAttackSpeedBuff(float bonus, float duration)
    {
        if (bonus <= 0f || duration <= 0f)
        {
            return;
        }

        _meleeAttackSpeedBuffBonus = Mathf.Max(_meleeAttackSpeedBuffBonus, bonus);
        _meleeAttackSpeedBuffEndTime = Mathf.Max(_meleeAttackSpeedBuffEndTime, Time.time + duration);
    }

    /// <summary>
    /// 산소 고갈 피해를 비상용 산소통 잔량으로 흡수합니다.
    /// </summary>
    /// <param name="incomingDamage">원래 받을 산소 고갈 피해량입니다.</param>
    /// <param name="remainingDamage">흡수 후 남은 피해량입니다.</param>
    /// <returns>일부라도 흡수했으면 true입니다.</returns>
    public bool TryAbsorbOxygenDamage(float incomingDamage, out float remainingDamage)
    {
        remainingDamage = Mathf.Max(incomingDamage, 0f);
        if (remainingDamage <= 0f || _inventory == null || !_inventory.IsServerInitialized)
        {
            return false;
        }

        bool absorbedAny = false;
        for (int slotIndex = PlayerInventory.SlotItemStart; slotIndex < PlayerInventory.SlotCount; slotIndex++)
        {
            NetworkedItem item = _inventory.GetNetworkedItemById(_inventory.GetItemSlotObjectId(slotIndex));
            if (item == null || item.GetItemData() is not OxygenTankItemData oxygenTank)
            {
                continue;
            }

            item.InitializeChargeIfNeeded(oxygenTank.TotalDamageCapacity);
            float absorbedDamage = item.ConsumeCharge(remainingDamage);
            remainingDamage = Mathf.Max(0f, remainingDamage - absorbedDamage);
            absorbedAny |= absorbedDamage > 0f;
            _inventory.SetItemSlotChargeRatio(slotIndex, item.ChargeRatio);

            if (oxygenTank.DestroyWhenEmpty && item.IsChargeEmpty)
            {
                _inventory.ConsumeItemAtSlot(slotIndex);
            }

            if (remainingDamage <= 0f)
            {
                break;
            }
        }

        return absorbedAny;
    }

    #endregion

    #region Helper Methods

    private void CacheComponents()
    {
        if (_inventory == null)
        {
            _inventory = GetComponent<PlayerInventory>();
        }

        if (_combat == null)
        {
            _combat = GetComponent<PlayerCombat>();
        }

        if (_combatStateTracker == null)
        {
            _combatStateTracker = PlayerCombatStateTracker.GetOrAdd(gameObject);
        }
    }

    private System.Collections.Generic.IEnumerable<T> GetItemDataInSharedSlots<T>() where T : ItemData
    {
        if (_inventory == null)
        {
            yield break;
        }

        for (int slotIndex = PlayerInventory.SlotItemStart; slotIndex < PlayerInventory.SlotCount; slotIndex++)
        {
            NetworkedItem item = _inventory.GetNetworkedItemById(_inventory.GetItemSlotObjectId(slotIndex));
            if (item != null && item.GetItemData() is T itemData)
            {
                yield return itemData;
            }
        }
    }

    private T GetFirstItemDataInSharedSlots<T>() where T : ItemData
    {
        foreach (T itemData in GetItemDataInSharedSlots<T>())
        {
            return itemData;
        }

        return null;
    }

    private float GetActiveMeleeAttackSpeedBonus()
    {
        if (_meleeAttackSpeedBuffBonus <= 0f || Time.time >= _meleeAttackSpeedBuffEndTime)
        {
            return 0f;
        }

        return _meleeAttackSpeedBuffBonus;
    }

    private void UpdateMeleeAttackSpeedBuff()
    {
        if (_meleeAttackSpeedBuffBonus <= 0f || Time.time < _meleeAttackSpeedBuffEndTime)
        {
            return;
        }

        _meleeAttackSpeedBuffBonus = 0f;
        _meleeAttackSpeedBuffEndTime = 0f;
    }

    private void UpdateEmergencyRepairDrone()
    {
        if (_inventory == null || !_inventory.IsServerInitialized)
        {
            return;
        }

        if (!GameStateGate.CanProcessCombat())
        {
            return;
        }

        if (_combat == null || !_combat.IsAlive)
        {
            return;
        }

        if (Time.time < _nextRepairTickTime)
        {
            return;
        }

        EmergencyRepairDroneItemData repairDrone = GetFirstItemDataInSharedSlots<EmergencyRepairDroneItemData>();
        if (repairDrone == null)
        {
            return;
        }

        _nextRepairTickTime = Time.time + repairDrone.RepairTickInterval;
        if (_combatStateTracker != null && !_combatStateTracker.IsOutOfCombatFor(repairDrone.OutOfCombatDelay))
        {
            return;
        }

        float targetMaxShield = Mathf.Max(_combat.MaxShield, repairDrone.RepairShieldCapacity);
        if (_combat.Shield.Value >= targetMaxShield)
        {
            return;
        }

        float repairAmount = repairDrone.ShieldRepairPerSecond * repairDrone.RepairTickInterval;
        _combat.ApplyShield(repairAmount, targetMaxShield);
    }

    #endregion
}
