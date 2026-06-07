using FishNet.Connection;
using UnityEngine;

/// <summary>
/// 카드 Modifier의 기본 no-op 구현입니다.
/// 신규 카드가 필요한 훅만 재정의할 수 있도록 공통 기본 동작을 제공합니다.
/// </summary>
public abstract class CardModifierBase : ICardModifier
{
    #region Properties

    public virtual int Priority => 10;

    protected CardData SourceCardData { get; private set; }

    #endregion

    #region ICardModifier Implementation

    public virtual void Initialize(PlayerCombat owner) { }

    public virtual void Initialize(PlayerCombat owner, CardData cardData)
    {
        SourceCardData = cardData;
        Initialize(owner);
    }

    public virtual void OnAcquired(PlayerCombat owner) { }

    public virtual void OnTick(float tickDelta) { }

    public virtual void ModifyFire(ref FirePipelineData data) { }

    public virtual void ModifyOutgoingDamage(ref DamagePipelineData data) { }

    public virtual void ModifyDamage(ref DamagePipelineData data) { }

    public virtual void OnHit(PlayerCombat attacker, IDamageable target, float damageDealt, Vector3 hitPosition) { }

    public virtual void OnDamaged(PlayerCombat owner, NetworkConnection attacker, float damageTaken, Vector3 hitPosition) { }

    public virtual void OnDash(PlayerController controller) { }

    public virtual bool TryHandleFatalDamage(PlayerCombat owner, NetworkConnection killer, Vector3 hitPosition)
    {
        return false;
    }

    public virtual void OnKill(PlayerCombat killer, IDamageable victim) { }

    public virtual float GetStatBonus(StatType type)
    {
        return 0f;
    }

    #endregion
}
