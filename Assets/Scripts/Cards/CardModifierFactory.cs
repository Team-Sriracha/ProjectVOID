using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// 카드 Modifier 팩토리 (OCP 준수)
/// </summary>
public static class CardModifierFactory
{
    private static readonly Dictionary<string, Func<ICardModifier>> _modifierCreators = new()
    {
        // 특수 능력
        { "DoubleShot", () => new DoubleShotModifier() },
        { "NanoBloodClot", () => new NanoBloodClotModifier() },
        { "Adrenaline", () => new AdrenalineModifier() },
        { "Overclock", () => new OverclockModifier() },
        { "ReactiveArmor", () => new ReactiveArmorModifier() },
        { "EnergyVampire", () => new EnergyVampireModifier() },
        { "SensorSync", () => new SensorSyncModifier() },
        { "KineticConverter", () => new KineticConverterModifier() },
        { "ZeroGCalibrator", () => new ZeroGCalibratorModifier() },
        { "EmergencyCoolant", () => new EmergencyCoolantModifier() },
        { "ScrapAssembler", () => new ScrapAssemblerModifier() },
        { "FrozenWeapon", () => new FrozenWeaponModifier() },
        { "EscapeProtocol", () => new EscapeProtocolModifier() },
        { "BurningWeapon", () => new BurningWeaponModifier() },
        { "SpeedManiac", () => new SpeedManiacModifier() },
        { "CyberneticRevival", () => new CyberneticRevivalModifier() },
        { "Berserker", () => new BerserkerModifier() },
        { "ShockwaveStrike", () => new ShockwaveStrikeModifier() },
        { "ExtendedWeapon", () => new ExtendedWeaponModifier() },
        { "ReactiveNanoSuit", () => new ReactiveNanoSuitModifier() },
        { "Perfectionist", () => new PerfectionistModifier() },
        { "PiercingShot", () => new PiercingShotModifier() },
        { "RicochetShot", () => new RicochetShotModifier() },
        
        // 스탯 부스트 (5% 기본값, 카드별로 다르게 설정 가능)
        { "AttackBoost_5", () => new AttackBoostModifier(5f) },
        { "AttackBoost_10", () => new AttackBoostModifier(10f) },
        { "DefenseBoost_5", () => new DefenseBoostModifier(5f) },
        { "DefenseBoost_10", () => new DefenseBoostModifier(10f) },
        { "HealthBoost_20", () => new HealthBoostModifier(20f) },  // 고정 +20 HP
        { "SpeedBoost_1", () => new SpeedBoostModifier(1f) },      // 고정 +1 속도
        { "AttackSpeedBoost_5", () => new AttackSpeedBoostModifier(5f) },
        { "ReloadSpeedBoost_10", () => new ReloadSpeedBoostModifier(10f) },
        { "DashCooldownBoost_10", () => new DashCooldownBoostModifier(10f) },
    };

    /// <summary>
    /// AbilityID로 Modifier 생성
    /// </summary>
    public static ICardModifier Create(string abilityId)
    {
        if (string.IsNullOrEmpty(abilityId))
        {
            return null;
        }

        if (_modifierCreators.TryGetValue(abilityId, out var creator))
        {
            return creator();
        }

        if (TryCreateParameterizedModifier(abilityId, out ICardModifier modifier))
        {
            return modifier;
        }
        
        UnityEngine.Debug.LogWarning($"[CardModifierFactory] 등록되지 않은 AbilityID: {abilityId}");
        return null;
    }

    /// <summary>
    /// 런타임에 Modifier 등록 (확장용)
    /// </summary>
    public static void Register(string abilityId, Func<ICardModifier> creator)
    {
        _modifierCreators[abilityId] = creator;
    }

    private static bool TryCreateParameterizedModifier(string abilityId, out ICardModifier modifier)
    {
        modifier = null;

        int separatorIndex = abilityId.LastIndexOf('_');
        if (separatorIndex <= 0 || separatorIndex >= abilityId.Length - 1)
        {
            return false;
        }

        string modifierKey = abilityId.Substring(0, separatorIndex);
        string rawValue = abilityId.Substring(separatorIndex + 1);

        if (!float.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedValue))
        {
            return false;
        }

        modifier = modifierKey switch
        {
            "AttackBoost" => new AttackBoostModifier(parsedValue),
            "DefenseBoost" => new DefenseBoostModifier(parsedValue),
            "HealthBoost" => new HealthBoostModifier(parsedValue),
            "SpeedBoost" => new SpeedBoostModifier(parsedValue),
            "AttackSpeedBoost" => new AttackSpeedBoostModifier(parsedValue),
            "ReloadSpeedBoost" => new ReloadSpeedBoostModifier(parsedValue),
            "DashCooldownBoost" => new DashCooldownBoostModifier(parsedValue),
            "CriticalChanceBoost" => new CriticalChanceBoostModifier(parsedValue),
            "VisionRangeBoost" => new VisionRangeBoostModifier(parsedValue),
            "StatusDurationReduction" => new StatusDurationReductionModifier(parsedValue),
            "PickupRadiusBoost" => new PickupRadiusBoostModifier(parsedValue),
            "SpeedPercentBoost" => new SpeedPercentBoostModifier(parsedValue),
            "FlatDefenseBoost" => new FlatDefenseBoostModifier(parsedValue),
            "SkillCooldownRecoveryBoost" => new SkillCooldownRecoveryBoostModifier(parsedValue),
            _ => null
        };

        return modifier != null;
    }
}

