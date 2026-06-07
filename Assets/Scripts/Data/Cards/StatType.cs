/// <summary>
/// 스탯 타입
/// </summary>
public enum StatType
{
    Attack,         // 공격력
    Defense,        // 방어력
    DefenseFlat,    // 고정 방어력
    Health,         // 최대 체력
    Speed,          // 이동 속도
    SpeedPercent,   // 이동 속도 비율
    AttackSpeed,    // 공격 속도
    ReloadSpeed,    // 장전 속도
    DashCooldown,   // 대시 쿨다운
    CriticalChance, // 치명타 확률
    VisionRange,    // 시야 범위
    StatusDurationReduction, // 상태이상 지속시간 감소
    PickupRadius,   // 아이템 획득 반경
    SkillCooldownRecovery // 스킬 쿨타임 회복 속도
}
