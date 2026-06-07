/// <summary>
/// 카드가 탄약 소비 정책을 변경할 때 사용하는 인터페이스입니다.
/// </summary>
public interface IAmmoPolicyCardModifier
{
    /// <summary>
    /// 현재 공격에서 탄약 소비를 막아야 하는지 반환합니다.
    /// </summary>
    /// <param name="weaponType">현재 무기 타입입니다.</param>
    /// <returns>탄약 소비를 막으면 true입니다.</returns>
    bool ShouldPreserveAmmo(WeaponType weaponType);
}

/// <summary>
/// 카드가 상태이상 적용을 무시할 수 있을 때 사용하는 인터페이스입니다.
/// </summary>
public interface IStatusImmunityCardModifier
{
    /// <summary>
    /// 지정한 상태이상을 무시할 수 있는지 반환합니다.
    /// </summary>
    /// <param name="statusEffectType">상태이상 타입입니다.</param>
    /// <returns>무시 가능하면 true입니다.</returns>
    bool BlocksStatusEffect(StatusEffectType statusEffectType);
}
