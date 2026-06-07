using FishNet.Connection;
using FishNet.Object;
using UnityEngine;

/// <summary>
/// 실제 연결 소유자가 없는 서버 권한 봇까지 포함해 데미지 출처를 일관되게 전달합니다.
/// </summary>
public static class CombatDamageUtility
{
    #region Public Methods

    /// <summary>
    /// 데미지 대상 타입에 맞춰 공격자 연결과 공격자 전투 컴포넌트를 함께 전달합니다.
    /// </summary>
    /// <param name="damageable">데미지를 받을 대상입니다.</param>
    /// <param name="damage">적용할 데미지입니다.</param>
    /// <param name="attacker">공격자 연결입니다.</param>
    /// <param name="attackerCombat">공격자 전투 컴포넌트입니다.</param>
    /// <param name="hitPosition">피격 위치입니다.</param>
    /// <param name="reactionData">피격 반응 데이터입니다.</param>
    public static void ApplyDamage(
        IDamageable damageable,
        float damage,
        NetworkConnection attacker,
        PlayerCombat attackerCombat,
        Vector3 hitPosition = default,
        DamageReactionData reactionData = default)
    {
        if (damageable == null)
        {
            return;
        }

        PlayerCombat resolvedAttackerCombat = ResolveAttackerCombat(attacker, attackerCombat);
        if (damageable is PlayerCombat playerCombat)
        {
            playerCombat.TakeDamage(damage, attacker, resolvedAttackerCombat, hitPosition, reactionData);
            return;
        }

        if (damageable is MobCombat mobCombat)
        {
            mobCombat.TakeDamage(damage, attacker, resolvedAttackerCombat, hitPosition, reactionData);
            return;
        }

        damageable.TakeDamage(damage, attacker, hitPosition, reactionData);
    }

    /// <summary>
    /// 공격자 연결 또는 명시 전투 컴포넌트에서 공격자 PlayerCombat을 해석합니다.
    /// </summary>
    /// <param name="attacker">공격자 연결입니다.</param>
    /// <param name="fallbackCombat">연결이 없는 봇 등에서 직접 전달된 전투 컴포넌트입니다.</param>
    /// <returns>해석된 공격자 전투 컴포넌트입니다.</returns>
    public static PlayerCombat ResolveAttackerCombat(NetworkConnection attacker, PlayerCombat fallbackCombat)
    {
        if (fallbackCombat != null)
        {
            return fallbackCombat;
        }

        if (attacker == null)
        {
            return null;
        }

        NetworkObject attackerObject = global::NetworkManager.Instance != null
            ? global::NetworkManager.Instance.GetPlayerNetworkObject(attacker)
            : null;
        if (attackerObject != null && attackerObject.TryGetComponent(out PlayerCombat attackerCombat))
        {
            return attackerCombat;
        }

        return attacker.FirstObject != null && attacker.FirstObject.TryGetComponent(out attackerCombat)
            ? attackerCombat
            : null;
    }

    #endregion
}
