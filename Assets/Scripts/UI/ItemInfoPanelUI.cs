using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 아이템 정보 프리팹에 아이템 데이터를 주입해 표시합니다.
/// </summary>
public class ItemInfoPanelUI : MonoBehaviour
{
    #region Constants

    private const float ARMOR_CONSTANT = 100f;

    #endregion

    #region Serialized Fields

    [Header("UI 참조")]
    [SerializeField] private Image _iconImage;
    [SerializeField] private TextMeshProUGUI _nameText;
    [SerializeField] private TextMeshProUGUI _tierText;
    [SerializeField] private TextMeshProUGUI _descriptionText;
    [SerializeField] private TextMeshProUGUI _statText;

    #endregion

    #region Public Methods

    /// <summary>
    /// 아이템 정보 UI에 아이템 데이터를 표시합니다.
    /// </summary>
    /// <param name="itemData">표시할 아이템 데이터입니다.</param>
    /// <param name="tier">표시할 아이템 등급입니다.</param>
    public void SetItem(ItemData itemData, ItemTier tier)
    {
        EnsureReferences();

        if (itemData == null)
        {
            Clear();
            return;
        }

        ApplyIcon(itemData);
        ApplyName(itemData, tier);
        ApplyTier(tier);
        ApplyDescription(itemData);
        ApplyStats(itemData, tier);
    }

    #endregion

    #region Apply Methods

    private void ApplyIcon(ItemData itemData)
    {
        if (_iconImage == null)
        {
            return;
        }

        _iconImage.sprite = itemData.Icon;
        _iconImage.enabled = itemData.Icon != null;
    }

    private void ApplyName(ItemData itemData, ItemTier tier)
    {
        if (_nameText == null)
        {
            return;
        }

        _nameText.text = itemData.ItemName;
        _nameText.color = GetTierColor(tier);
    }

    private void ApplyTier(ItemTier tier)
    {
        if (_tierText == null)
        {
            return;
        }

        _tierText.text = GetTierDisplayName(tier);
        _tierText.color = GetTierColor(tier);
    }

    private void ApplyDescription(ItemData itemData)
    {
        if (_descriptionText == null)
        {
            return;
        }

        _descriptionText.text = itemData.DetailDescription;
    }

    private void ApplyStats(ItemData itemData, ItemTier tier)
    {
        if (_statText == null)
        {
            return;
        }

        _statText.text = BuildStatText(itemData, tier);
    }

    #endregion

    #region Stat Formatting

    private string BuildStatText(ItemData itemData, ItemTier tier)
    {
        if (itemData is WeaponData weaponData)
        {
            return BuildWeaponStatText(weaponData, tier);
        }

        if (itemData is ArmorItemData armorData)
        {
            return BuildArmorStatText(armorData, tier);
        }

        if (itemData is AcceleratorPendantItemData acceleratorPendant)
        {
            return BuildAcceleratorPendantStatText(acceleratorPendant);
        }

        if (itemData is EmergencyRepairDroneItemData repairDrone)
        {
            return BuildEmergencyRepairDroneStatText(repairDrone);
        }

        if (itemData is ReconDroneItemData reconDrone)
        {
            return BuildReconDroneStatText(reconDrone);
        }

        if (itemData is OxygenTankItemData oxygenTank)
        {
            return BuildOxygenTankStatText(oxygenTank);
        }

        if (itemData is NeuralReactionBoosterItemData neuralBooster)
        {
            return BuildNeuralReactionBoosterStatText(neuralBooster);
        }

        if (itemData is UsableItemData usableData)
        {
            return BuildUsableStatText(usableData);
        }

        if (itemData is ConsumableItemData consumableData)
        {
            return BuildConsumableStatText(consumableData);
        }

        return GetItemTypeDisplayName(itemData.ItemType);
    }

    private string BuildWeaponStatText(WeaponData weaponData, ItemTier tier)
    {
        float damage = Mathf.Round(weaponData.TotalDamage * GetDamageMultiplier(tier));
        float attackSpeed = weaponData.AttackDelay > 0f
            ? 1f / weaponData.AttackDelay
            : 0f;

        return $"종류: {GetItemTypeDisplayName(ItemType.Weapon)}\n" +
               $"데미지: {damage:F0}\n" +
               $"공격속도: {attackSpeed:F1}/초\n" +
               $"사거리: {weaponData.Range:F1}";
    }

    private string BuildArmorStatText(ArmorItemData armorData, ItemTier tier)
    {
        float defense = Mathf.Round(armorData.Defense * GetDefenseMultiplier(tier));
        float reduction = defense > 0f
            ? defense / (defense + ARMOR_CONSTANT) * 100f
            : 0f;

        return $"종류: {GetItemTypeDisplayName(ItemType.Armor)}\n" +
               $"방어력: {defense:F0}\n" +
               $"피해 감소: {reduction:F0}%";
    }

    private string BuildAcceleratorPendantStatText(AcceleratorPendantItemData acceleratorPendant)
    {
        return $"종류: {GetItemTypeDisplayName(ItemType.Passive)}\n" +
               $"이동속도: +{acceleratorPendant.MoveSpeedPercentBonus * 100f:F0}%\n" +
               $"공격속도: +{acceleratorPendant.AttackSpeedPercentBonus * 100f:F0}%";
    }

    private string BuildEmergencyRepairDroneStatText(EmergencyRepairDroneItemData repairDrone)
    {
        return $"종류: {GetItemTypeDisplayName(ItemType.Passive)}\n" +
               $"비전투 대기: {repairDrone.OutOfCombatDelay:F1}초\n" +
               $"보호막 수리: {repairDrone.ShieldRepairPerSecond:F0}/초\n" +
               $"수리 상한: {repairDrone.RepairShieldCapacity:F0}";
    }

    private string BuildReconDroneStatText(ReconDroneItemData reconDrone)
    {
        return $"종류: {GetItemTypeDisplayName(ItemType.Utility)}\n" +
               $"시야 범위: +{reconDrone.VisionRangePercentBonus * 100f:F0}%";
    }

    private string BuildOxygenTankStatText(OxygenTankItemData oxygenTank)
    {
        return $"종류: {GetItemTypeDisplayName(ItemType.Utility)}\n" +
               $"피해 흡수량: {oxygenTank.TotalDamageCapacity:F0}\n" +
               $"소진 시 파괴: {(oxygenTank.DestroyWhenEmpty ? "예" : "아니오")}";
    }

    private string BuildNeuralReactionBoosterStatText(NeuralReactionBoosterItemData neuralBooster)
    {
        return $"종류: {GetItemTypeDisplayName(ItemType.Usable)}\n" +
               $"근접 공격속도: +{neuralBooster.MeleeAttackSpeedPercentBonus * 100f:F0}%\n" +
               $"지속 시간: {neuralBooster.Duration:F1}초";
    }

    private string BuildUsableStatText(UsableItemData usableData)
    {
        List<string> lines = new()
        {
            $"종류: {GetUsableTypeDisplayName(usableData.UsableItemType)}"
        };

        if (usableData.IsThrowable)
        {
            if (usableData.Damage > 0f)
            {
                lines.Add($"피해량: {usableData.Damage:F0}");
            }

            if (usableData.ExplosionRadius > 0f)
            {
                lines.Add($"범위: {usableData.ExplosionRadius:F1}");
            }

            if (usableData.MaxRange > 0f)
            {
                lines.Add($"최대 사거리: {usableData.MaxRange:F1}");
            }
        }

        if (usableData.IsDeployable)
        {
            lines.Add($"설치 유형: {GetDeployableKindDisplayName(usableData.DeployableItemKind)}");

            if (usableData.DeployableRadius > 0f)
            {
                lines.Add($"효과 범위: {usableData.DeployableRadius:F1}");
            }

            if (usableData.DeployableLifetime > 0f)
            {
                lines.Add($"지속 시간: {usableData.DeployableLifetime:F1}초");
            }

            if (usableData.IsSecurityCameraDeployable)
            {
                lines.Add($"시야 거리: {usableData.SecurityCameraVisionRange:F1}");
                lines.Add($"시야각: {usableData.SecurityCameraVisionAngle:F0}°");
            }
        }

        if (usableData.AppliedStatusEffect != StatusEffectType.None)
        {
            lines.Add($"상태이상: {GetStatusEffectDisplayName(usableData.AppliedStatusEffect)}");

            if (usableData.StatusEffectDuration > 0f)
            {
                lines.Add($"상태 지속: {usableData.StatusEffectDuration:F1}초");
            }
        }

        return string.Join("\n", lines);
    }

    private string BuildConsumableStatText(ConsumableItemData consumableData)
    {
        return $"종류: {GetConsumableTypeDisplayName(consumableData.ConsumableType)}\n" +
               $"효과 수치: {consumableData.Amount:F0}";
    }

    #endregion

    #region Reference Resolution

    private void EnsureReferences()
    {
        _iconImage ??= FindImage("Icon", "ItemIcon");
        _nameText ??= FindText("Name", "ItemName", "NameText");
        _tierText ??= FindText("Tier", "TierText", "Rarity");
        _descriptionText ??= FindText("Description", "DescriptionText");
        _statText ??= FindText("StatText", "Stats", "StatsText");
    }

    private Image FindImage(params string[] names)
    {
        foreach (string childName in names)
        {
            Transform child = FindChildRecursive(childName);
            if (child != null && child.TryGetComponent(out Image image))
            {
                return image;
            }
        }

        return null;
    }

    private TextMeshProUGUI FindText(params string[] names)
    {
        foreach (string childName in names)
        {
            Transform child = FindChildRecursive(childName);
            if (child != null && child.TryGetComponent(out TextMeshProUGUI text))
            {
                return text;
            }
        }

        return null;
    }

    private Transform FindChildRecursive(string childName)
    {
        Transform[] children = GetComponentsInChildren<Transform>(true);
        foreach (Transform child in children)
        {
            if (child != transform && child.name == childName)
            {
                return child;
            }
        }

        return null;
    }

    #endregion

    #region Helper Methods

    private void Clear()
    {
        if (_iconImage != null)
        {
            _iconImage.sprite = null;
            _iconImage.enabled = false;
        }

        if (_nameText != null)
        {
            _nameText.text = string.Empty;
        }

        if (_tierText != null)
        {
            _tierText.text = string.Empty;
        }

        if (_descriptionText != null)
        {
            _descriptionText.text = string.Empty;
        }

        if (_statText != null)
        {
            _statText.text = string.Empty;
        }
    }

    private Color GetTierColor(ItemTier tier)
    {
        ItemTierConfig config = ItemTierConfig.Instance;
        return config != null ? config.GetSettings(tier).TierColor : Color.white;
    }

    private float GetDamageMultiplier(ItemTier tier)
    {
        ItemTierConfig config = ItemTierConfig.Instance;
        return config != null ? config.GetSettings(tier).DamageMultiplier : 1f;
    }

    private float GetDefenseMultiplier(ItemTier tier)
    {
        ItemTierConfig config = ItemTierConfig.Instance;
        return config != null ? config.GetSettings(tier).DefenseMultiplier : 1f;
    }

    private static string GetItemTypeDisplayName(ItemType itemType)
    {
        return itemType switch
        {
            ItemType.Weapon => "무기",
            ItemType.Armor => "방어구",
            ItemType.Passive => "패시브 아이템",
            ItemType.Utility => "유틸리티 아이템",
            ItemType.Usable => "사용 아이템",
            ItemType.Consumable => "소모 아이템",
            _ => "아이템"
        };
    }

    private static string GetTierDisplayName(ItemTier tier)
    {
        return tier switch
        {
            ItemTier.Normal => "일반",
            ItemTier.Rare => "레어",
            ItemTier.Epic => "에픽",
            ItemTier.Unique => "유니크",
            ItemTier.Legendary => "레전더리",
            _ => tier.ToString()
        };
    }

    private static string GetUsableTypeDisplayName(UsableItemType usableType)
    {
        return usableType switch
        {
            UsableItemType.Throwable => "투척 아이템",
            UsableItemType.Deployable => "설치 아이템",
            _ => "사용 아이템"
        };
    }

    private static string GetDeployableKindDisplayName(DeployableItemKind kind)
    {
        return kind switch
        {
            DeployableItemKind.SprayGlue => "끈끈이 살포기",
            DeployableItemKind.SecurityCamera => "보안 카메라",
            _ => kind.ToString()
        };
    }

    private static string GetStatusEffectDisplayName(StatusEffectType effectType)
    {
        return effectType switch
        {
            StatusEffectType.AntiGravity => "반중력",
            StatusEffectType.Stun => "기절",
            StatusEffectType.Slow => "둔화",
            StatusEffectType.Burn => "화상",
            StatusEffectType.Freeze => "빙결",
            _ => effectType.ToString()
        };
    }

    private static string GetConsumableTypeDisplayName(ConsumableType consumableType)
    {
        return consumableType switch
        {
            ConsumableType.Health => "체력 회복",
            ConsumableType.Ammo => "탄약 충전",
            _ => consumableType.ToString()
        };
    }

    #endregion
}
