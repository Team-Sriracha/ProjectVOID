/// <summary>
/// 조건부/시간제 카드가 런타임 스탯 보너스를 제공하기 위한 인터페이스입니다.
/// 정적 스탯 누적치와 별도로 매 조회 시점의 상태를 반영합니다.
/// </summary>
public interface IDynamicStatCardModifier
{
    /// <summary>
    /// 현재 시점의 동적 스탯 보너스를 반환합니다.
    /// </summary>
    /// <param name="type">조회할 스탯 타입입니다.</param>
    /// <returns>동적 보너스 값입니다.</returns>
    float GetDynamicStatBonus(StatType type);
}
