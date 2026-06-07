using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using UnityEngine;

/// <summary>
/// PDF 카드 중 이벤트/조건 기반 효과를 구현한 Modifier 모음입니다.
/// </summary>
public static class CardModifierUtility
{
    #region Constants

    public const float DEFAULT_CRITICAL_MULTIPLIER = 2f;

    #endregion

    #region Public Methods

    public static bool TryApplyCritical(ref DamagePipelineData data, float chance)
    {
        if (data.IsCritical || chance <= 0f)
        {
            return false;
        }

        if (Random.value > Mathf.Clamp01(chance))
        {
            return false;
        }

        float multiplier = data.CriticalMultiplier > 0f ? data.CriticalMultiplier : DEFAULT_CRITICAL_MULTIPLIER;
        data.FinalDamage *= multiplier;
        data.IsCritical = true;
        data.CriticalMultiplier = multiplier;
        return true;
    }

    public static StatusEffectController GetStatusController(IDamageable target)
    {
        return (target as Component)?.GetComponentInParent<StatusEffectController>();
    }

    public static NetworkObject GetNetworkObject(IDamageable target)
    {
        return (target as Component)?.GetComponentInParent<NetworkObject>();
    }

    public static bool IsTargetCrowdControlled(IDamageable target)
    {
        StatusEffectController statusController = GetStatusController(target);
        if (statusController == null)
        {
            return false;
        }

        return statusController.IsStatusEffectActive(StatusEffectType.Slow) ||
               statusController.IsStatusEffectActive(StatusEffectType.AntiGravity) ||
               statusController.IsStatusEffectActive(StatusEffectType.Freeze) ||
               statusController.IsStatusEffectActive(StatusEffectType.Stun);
    }

    /// <summary>
    /// 공격자 연결에서 실제 플레이어 전투 컴포넌트를 조회합니다.
    /// </summary>
    /// <param name="connection">공격자 네트워크 연결입니다.</param>
    /// <param name="combat">조회된 플레이어 전투 컴포넌트입니다.</param>
    /// <returns>플레이어 전투 컴포넌트를 찾았으면 true입니다.</returns>
    public static bool TryGetPlayerCombat(NetworkConnection connection, out PlayerCombat combat)
    {
        return TryGetPlayerCombat(connection, null, out combat);
    }

    /// <summary>
    /// 공격자 연결 또는 서버 권한 봇 전투 컴포넌트에서 실제 플레이어 전투 컴포넌트를 조회합니다.
    /// </summary>
    /// <param name="connection">공격자 네트워크 연결입니다.</param>
    /// <param name="fallbackCombat">연결이 없는 봇 등에서 직접 전달된 전투 컴포넌트입니다.</param>
    /// <param name="combat">조회된 플레이어 전투 컴포넌트입니다.</param>
    /// <returns>플레이어 전투 컴포넌트를 찾았으면 true입니다.</returns>
    public static bool TryGetPlayerCombat(NetworkConnection connection, PlayerCombat fallbackCombat, out PlayerCombat combat)
    {
        combat = CombatDamageUtility.ResolveAttackerCombat(connection, fallbackCombat);
        return combat != null;
    }

    #endregion
}

/// <summary>
/// 적 처치 시 3초간 이동속도 +2를 부여합니다.
/// </summary>
public class AdrenalineModifier : CardModifierBase
{
    #region Constants

    private const float SPEED_BONUS = 2f;
    private const float DURATION = 3f;

    #endregion

    #region Public Methods

    public override void OnKill(PlayerCombat killer, IDamageable victim)
    {
        if (killer == null || !killer.IsServerInitialized)
        {
            return;
        }

        killer.GetComponent<PlayerCardSystem>()?.ApplyTimedSpeedBonus(SPEED_BONUS, DURATION);
    }

    #endregion
}

/// <summary>
/// HP 30% 이하일 때 공격력 +15%를 부여합니다.
/// </summary>
public class OverclockModifier : CardModifierBase, IDynamicStatCardModifier
{
    #region Constants

    private const float HP_THRESHOLD_RATIO = 0.3f;
    private const float ATTACK_BONUS = 0.15f;

    #endregion

    #region Private Fields

    private PlayerCombat _owner;

    #endregion

    #region Public Methods

    public override void Initialize(PlayerCombat owner)
    {
        _owner = owner;
    }

    public float GetDynamicStatBonus(StatType type)
    {
        if (type != StatType.Attack || _owner == null || !_owner.IsAlive || _owner.MaxHP <= 0f)
        {
            return 0f;
        }

        return _owner.HP.Value <= _owner.MaxHP * HP_THRESHOLD_RATIO ? ATTACK_BONUS : 0f;
    }

    #endregion
}

/// <summary>
/// 피격 시 2초간 고정 방어력 +20을 부여합니다. 쿨타임은 5초입니다.
/// </summary>
public class ReactiveArmorModifier : CardModifierBase, IDynamicStatCardModifier
{
    #region Constants

    private const float DEFENSE_BONUS = 20f;
    private const float DURATION = 2f;
    private const float COOLDOWN = 5f;

    #endregion

    #region Private Fields

    private float _bonusEndTime;
    private float _cooldownEndTime;

    #endregion

    #region Public Methods

    public override void OnDamaged(PlayerCombat owner, NetworkConnection attacker, float damageTaken, Vector3 hitPosition)
    {
        if (Time.time < _cooldownEndTime)
        {
            return;
        }

        _bonusEndTime = Time.time + DURATION;
        _cooldownEndTime = Time.time + COOLDOWN;
    }

    public float GetDynamicStatBonus(StatType type)
    {
        return type == StatType.DefenseFlat && Time.time < _bonusEndTime ? DEFENSE_BONUS : 0f;
    }

    #endregion
}

/// <summary>
/// 타격 시 5% 확률로 입힌 피해의 10%만큼 회복합니다.
/// </summary>
public class EnergyVampireModifier : CardModifierBase
{
    #region Constants

    private const float PROC_CHANCE = 0.05f;
    private const float LEECH_RATIO = 0.1f;

    #endregion

    #region Public Methods

    public override void OnHit(PlayerCombat attacker, IDamageable target, float damageDealt, Vector3 hitPosition)
    {
        if (attacker == null || !attacker.IsServerInitialized || damageDealt <= 0f)
        {
            return;
        }

        if (Random.value > PROC_CHANCE)
        {
            return;
        }

        attacker.ApplyHeal(damageDealt * LEECH_RATIO);
    }

    #endregion
}

/// <summary>
/// 서버 시야 시스템에서 드러난 대상에게 주는 피해를 10% 증가시킵니다.
/// </summary>
public class SensorSyncModifier : CardModifierBase
{
    #region Constants

    private const float DAMAGE_BONUS = 0.1f;

    #endregion

    #region Public Methods

    public override void ModifyOutgoingDamage(ref DamagePipelineData data)
    {
        NetworkObject targetObject = CardModifierUtility.GetNetworkObject(data.Target);
        if (targetObject == null || data.Attacker == null)
        {
            return;
        }

        int attackerTeamMask = VisionTeamUtility.GetTeamMaskForConnection(data.Attacker);
        if (!VisionSourceRegistry.IsNetworkObjectVisibleToTeam(targetObject, attackerTeamMask))
        {
            return;
        }

        data.FinalDamage *= 1f + DAMAGE_BONUS;
    }

    #endregion
}

/// <summary>
/// 대시 직후 2초간 방어력 +15%를 부여합니다.
/// </summary>
public class KineticConverterModifier : CardModifierBase, IDynamicStatCardModifier
{
    #region Constants

    private const float DEFENSE_BONUS = 0.15f;
    private const float DURATION = 2f;

    #endregion

    #region Private Fields

    private float _bonusEndTime;

    #endregion

    #region Public Methods

    public override void OnDash(PlayerController controller)
    {
        _bonusEndTime = Time.time + DURATION;
    }

    public float GetDynamicStatBonus(StatType type)
    {
        return type == StatType.Defense && Time.time < _bonusEndTime ? DEFENSE_BONUS : 0f;
    }

    #endregion
}

/// <summary>
/// 둔화/공중/빙결/기절 대상에게 치명타 확률 +15%를 추가 판정합니다.
/// </summary>
public class ZeroGCalibratorModifier : CardModifierBase
{
    #region Constants

    private const float CONDITIONAL_CRITICAL_CHANCE = 0.15f;

    #endregion

    #region Public Methods

    public override void ModifyOutgoingDamage(ref DamagePipelineData data)
    {
        if (!CardModifierUtility.IsTargetCrowdControlled(data.Target))
        {
            return;
        }

        CardModifierUtility.TryApplyCritical(ref data, CONDITIONAL_CRITICAL_CHANCE);
    }

    #endregion
}

/// <summary>
/// HP 50% 이하에서 스킬 쿨타임 회복 속도를 20% 증가시킵니다.
/// </summary>
public class EmergencyCoolantModifier : CardModifierBase, IDynamicStatCardModifier
{
    #region Constants

    private const float HP_THRESHOLD_RATIO = 0.5f;
    private const float RECOVERY_BONUS = 0.2f;

    #endregion

    #region Private Fields

    private PlayerCombat _owner;

    #endregion

    #region Public Methods

    public override void Initialize(PlayerCombat owner)
    {
        _owner = owner;
    }

    public float GetDynamicStatBonus(StatType type)
    {
        if (type != StatType.SkillCooldownRecovery || _owner == null || !_owner.IsAlive || _owner.MaxHP <= 0f)
        {
            return 0f;
        }

        return _owner.HP.Value <= _owner.MaxHP * HP_THRESHOLD_RATIO ? RECOVERY_BONUS : 0f;
    }

    #endregion
}

/// <summary>
/// 처치 시 15% 확률로 원거리 탄약을 재장전하거나 근거리 대시 쿨타임을 초기화합니다.
/// </summary>
public class ScrapAssemblerModifier : CardModifierBase
{
    #region Constants

    private const float PROC_CHANCE = 0.15f;

    #endregion

    #region Public Methods

    public override void OnKill(PlayerCombat killer, IDamageable victim)
    {
        if (killer == null || Random.value > PROC_CHANCE)
        {
            return;
        }

        bool wasApplied = false;
        NetworkedWeapon weapon = killer.GetComponent<NetworkedWeapon>();
        if (weapon != null && weapon.CurrentWeaponData is GunData)
        {
            wasApplied = weapon.TryRefillCurrentMagazineFromReserve();
        }
        else
        {
            PlayerController controller = killer.GetComponent<PlayerController>();
            wasApplied = controller != null && controller.ResetDashCooldown();
        }

        if (wasApplied)
        {
            killer.PlayScrapAssemblerEffect();
        }
    }

    #endregion
}

/// <summary>
/// 3회 타격마다 대상에게 냉각 둔화를 적용하고 치명타 확률 +20%를 제공합니다.
/// </summary>
public class FrozenWeaponModifier : CardModifierBase
{
    #region Constants

    private const float CRITICAL_CHANCE = 0.2f;
    private const int REQUIRED_HIT_COUNT = 3;
    private const float CHILL_DURATION = 5f;
    private const float CHILL_SLOW = 0.2f;

    #endregion

    #region Private Fields

    private readonly Dictionary<int, int> _hitCounts = new();

    #endregion

    #region Public Methods

    public override void OnHit(PlayerCombat attacker, IDamageable target, float damageDealt, Vector3 hitPosition)
    {
        if (target == null || !target.IsAlive)
        {
            return;
        }

        int targetKey = (target as Component)?.GetInstanceID() ?? target.GetHashCode();
        _hitCounts.TryGetValue(targetKey, out int hitCount);
        hitCount++;

        if (hitCount < REQUIRED_HIT_COUNT)
        {
            _hitCounts[targetKey] = hitCount;
            return;
        }

        _hitCounts[targetKey] = 0;
        ApplyChill(target);
    }

    public override float GetStatBonus(StatType type)
    {
        return type == StatType.CriticalChance ? CRITICAL_CHANCE : 0f;
    }

    #endregion

    #region Private Methods

    private static void ApplyChill(IDamageable target)
    {
        Component component = target as Component;
        if (component == null)
        {
            return;
        }

        PlayerController playerController = component.GetComponentInParent<PlayerController>();
        if (playerController != null)
        {
            playerController.ApplySlowEffect(CHILL_DURATION, CHILL_SLOW);
            return;
        }

        MobAI mobAI = component.GetComponentInParent<MobAI>();
        if (mobAI != null)
        {
            mobAI.ApplySlowEffect(CHILL_DURATION, CHILL_SLOW);
        }
    }

    #endregion
}

/// <summary>
/// 대시 시 3초간 은신하고 대시 쿨타임을 2초 증가시키며, 타격 시 은신을 해제합니다.
/// </summary>
public class EscapeProtocolModifier : CardModifierBase
{
    #region Constants

    private const float STEALTH_DURATION = 3f;
    private const float DASH_COOLDOWN_PENALTY = 2f;

    #endregion

    #region Private Fields

    private PlayerCombat _owner;

    #endregion

    #region Public Methods

    public override void Initialize(PlayerCombat owner)
    {
        _owner = owner;
    }

    public override void OnDash(PlayerController controller)
    {
        if (_owner == null || !_owner.IsServerInitialized)
        {
            return;
        }

        _owner.SetCardStealth(true, STEALTH_DURATION);
        controller?.AddDashCooldownPenalty(DASH_COOLDOWN_PENALTY);
    }

    public override void OnHit(PlayerCombat attacker, IDamageable target, float damageDealt, Vector3 hitPosition)
    {
        _owner?.SetCardStealth(false, 0f);
    }

    #endregion
}

/// <summary>
/// 타격 시 화상을 적용하고 치명타 확률 +20%를 제공합니다.
/// </summary>
public class BurningWeaponModifier : CardModifierBase
{
    #region Constants

    private const float CRITICAL_CHANCE = 0.2f;
    private const float BURN_DURATION = 3f;
    private const float BURN_TICK_INTERVAL = 1f;

    #endregion

    #region Private Fields

    private PlayerCombat _owner;

    #endregion

    #region Public Methods

    public override void Initialize(PlayerCombat owner)
    {
        _owner = owner;
    }

    public override void OnHit(PlayerCombat attacker, IDamageable target, float damageDealt, Vector3 hitPosition)
    {
        if (_owner == null || target == null || !target.IsAlive)
        {
            return;
        }

        float tickDamage = ResolveBurnTickDamage(_owner.GetComponent<NetworkedWeapon>());
        CardBurnRuntime.Apply(target, _owner.Owner, tickDamage, BURN_DURATION, BURN_TICK_INTERVAL);
    }

    public override float GetStatBonus(StatType type)
    {
        return type == StatType.CriticalChance ? CRITICAL_CHANCE : 0f;
    }

    #endregion

    #region Private Methods

    private static float ResolveBurnTickDamage(NetworkedWeapon weapon)
    {
        ItemTier tier = weapon != null ? weapon.CurrentEquippedTier : ItemTier.Normal;
        return tier switch
        {
            ItemTier.Rare => 10f,
            ItemTier.Epic => 15f,
            ItemTier.Unique => 20f,
            ItemTier.Legendary => 25f,
            _ => 5f
        };
    }

    #endregion
}

/// <summary>
/// 공격속도와 장전속도 +25%를 제공합니다.
/// </summary>
public class SpeedManiacModifier : CardModifierBase
{
    #region Constants

    private const float SPEED_BONUS = 0.25f;

    #endregion

    #region Public Methods

    public override float GetStatBonus(StatType type)
    {
        return type is StatType.AttackSpeed or StatType.ReloadSpeed ? SPEED_BONUS : 0f;
    }

    #endregion
}

/// <summary>
/// 게임당 1회, 치명적인 피해를 받으면 10초 후 최대 HP 30%로 부활합니다.
/// </summary>
public class CyberneticRevivalModifier : CardModifierBase
{
    #region Constants

    private const float REVIVE_DELAY = 10f;
    private const float REVIVE_HP_RATIO = 0.3f;

    #endregion

    #region Private Fields

    private bool _hasUsed;

    #endregion

    #region Public Methods

    public override bool TryHandleFatalDamage(PlayerCombat owner, NetworkConnection killer, Vector3 hitPosition)
    {
        if (_hasUsed || owner == null || !owner.IsServerInitialized)
        {
            return false;
        }

        _hasUsed = true;
        owner.BeginCardRevival(REVIVE_DELAY, REVIVE_HP_RATIO);
        return true;
    }

    #endregion
}

/// <summary>
/// 방어력 -15%, 공격속도/이동속도 +20%, 강한 제어 상태 면역을 제공합니다.
/// </summary>
public class BerserkerModifier : CardModifierBase, IDynamicStatCardModifier, IStatusImmunityCardModifier
{
    #region Constants

    private const float DEFENSE_PENALTY = -0.15f;
    private const float SPEED_BONUS = 0.2f;

    #endregion

    #region Public Methods

    public float GetDynamicStatBonus(StatType type)
    {
        return type switch
        {
            StatType.Defense => DEFENSE_PENALTY,
            StatType.AttackSpeed => SPEED_BONUS,
            StatType.SpeedPercent => SPEED_BONUS,
            _ => 0f
        };
    }

    public bool BlocksStatusEffect(StatusEffectType statusEffectType)
    {
        return statusEffectType is StatusEffectType.Stun or StatusEffectType.AntiGravity or StatusEffectType.Freeze;
    }

    #endregion
}

/// <summary>
/// 근접 기본 공격 3회 적중마다 반경 2m에 공격력 50% 광역 피해를 줍니다.
/// </summary>
public class ShockwaveStrikeModifier : CardModifierBase
{
    #region Constants

    private const int REQUIRED_HIT_COUNT = 3;
    private const float RADIUS = 2f;
    private const float DAMAGE_RATIO = 0.5f;

    #endregion

    #region Private Fields

    private PlayerCombat _owner;
    private int _hitCount;
    private bool _isApplyingShockwave;

    #endregion

    #region Public Methods

    public override void Initialize(PlayerCombat owner)
    {
        _owner = owner;
    }

    public override void OnHit(PlayerCombat attacker, IDamageable target, float damageDealt, Vector3 hitPosition)
    {
        if (_isApplyingShockwave || _owner == null || attacker != _owner || damageDealt <= 0f)
        {
            return;
        }

        NetworkedWeapon weapon = _owner.GetComponent<NetworkedWeapon>();
        if (weapon == null || weapon.CurrentWeaponData is not MeleeWeaponData)
        {
            return;
        }

        _hitCount++;
        if (_hitCount < REQUIRED_HIT_COUNT)
        {
            return;
        }

        _hitCount = 0;
        ApplyShockwave(target, hitPosition, damageDealt * DAMAGE_RATIO);
    }

    #endregion

    #region Private Methods

    private void ApplyShockwave(IDamageable primaryTarget, Vector3 center, float damage)
    {
        _isApplyingShockwave = true;
        _owner.PlayCardWorldEffect(SourceCardData, center);

        Collider[] hits = Physics.OverlapSphere(center, RADIUS, ~0, QueryTriggerInteraction.Ignore);
        HashSet<IDamageable> damagedTargets = new();
        damagedTargets.Add(primaryTarget);

        for (int i = 0; i < hits.Length; i++)
        {
            Collider hit = hits[i];
            if (hit == null || hit.transform == _owner.transform || hit.transform.IsChildOf(_owner.transform))
            {
                continue;
            }

            IDamageable damageable = hit.GetComponentInParent<IDamageable>();
            if (damageable == null || !damageable.IsAlive || !damagedTargets.Add(damageable))
            {
                continue;
            }

            Vector3 hitPoint = hit.ClosestPoint(center);
            CombatDamageUtility.ApplyDamage(damageable, damage, _owner.Owner, _owner, hitPoint);
        }

        _isApplyingShockwave = false;
    }

    #endregion
}

/// <summary>
/// 근접 사거리 2배, 공격력 +50을 적용합니다.
/// </summary>
public class ExtendedWeaponModifier : CardModifierBase
{
    #region Constants

    private const float RANGE_MULTIPLIER = 2f;
    private const float DAMAGE_BONUS = 50f;

    #endregion

    #region Public Methods

    public override void ModifyFire(ref FirePipelineData data)
    {
        if (data.SourceWeaponType != WeaponType.Melee)
        {
            return;
        }

        data.FinalRange *= RANGE_MULTIPLIER;
        data.FinalDamage += DAMAGE_BONUS;
    }

    #endregion
}

/// <summary>
/// 피격 시 최대 HP 15% 보호막을 3초 부여하고 남은 보호막의 25%를 HP로 회복합니다.
/// </summary>
public class ReactiveNanoSuitModifier : CardModifierBase
{
    #region Constants

    private const float SHIELD_RATIO = 0.15f;
    private const float DURATION = 3f;
    private const float HEAL_RATIO = 0.25f;
    private const float COOLDOWN = 12f;

    #endregion

    #region Private Fields

    private float _cooldownEndTime;

    #endregion

    #region Public Methods

    public override void OnDamaged(PlayerCombat owner, NetworkConnection attacker, float damageTaken, Vector3 hitPosition)
    {
        if (owner == null || !owner.IsServerInitialized || Time.time < _cooldownEndTime)
        {
            return;
        }

        _cooldownEndTime = Time.time + COOLDOWN;
        owner.ApplyCardTemporaryShield(owner.MaxHP * SHIELD_RATIO, DURATION, HEAL_RATIO);
    }

    #endregion
}

/// <summary>
/// 원거리 장전 탄약을 보존하고 공격력/공속/이속/방어력 +2.5%를 제공합니다.
/// </summary>
public class PerfectionistModifier : CardModifierBase, IDynamicStatCardModifier, IAmmoPolicyCardModifier
{
    #region Constants

    private const float STAT_BONUS = 0.025f;

    #endregion

    #region Public Methods

    public float GetDynamicStatBonus(StatType type)
    {
        return type switch
        {
            StatType.Attack => STAT_BONUS,
            StatType.AttackSpeed => STAT_BONUS,
            StatType.SpeedPercent => STAT_BONUS,
            StatType.Defense => STAT_BONUS,
            _ => 0f
        };
    }

    public bool ShouldPreserveAmmo(WeaponType weaponType)
    {
        return weaponType == WeaponType.Ranged;
    }

    #endregion
}

/// <summary>
/// 원거리 발사체가 물체를 관통하도록 합니다.
/// </summary>
public class PiercingShotModifier : CardModifierBase
{
    #region Public Methods

    public override void ModifyFire(ref FirePipelineData data)
    {
        if (data.SourceWeaponType == WeaponType.Ranged)
        {
            data.HasPierce = true;
        }
    }

    #endregion
}

/// <summary>
/// 원거리 발사체가 1회 도탄되어 가까운 다른 대상을 추적하고 피해량 70%를 적용합니다.
/// </summary>
public class RicochetShotModifier : CardModifierBase
{
    #region Constants

    private const float DAMAGE_MULTIPLIER = 0.7f;
    private const float SEARCH_RADIUS = 12f;

    #endregion

    #region Public Methods

    public override void ModifyFire(ref FirePipelineData data)
    {
        if (data.SourceWeaponType != WeaponType.Ranged)
        {
            return;
        }

        data.HasRicochet = true;
        data.RicochetDamageMultiplier = DAMAGE_MULTIPLIER;
        data.RicochetSearchRadius = SEARCH_RADIUS;
    }

    #endregion
}
