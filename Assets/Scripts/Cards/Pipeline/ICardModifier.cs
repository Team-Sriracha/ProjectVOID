using FishNet.Connection;
using UnityEngine;

/// <summary>
/// 카드 효과 인터페이스입니다.
/// 발사/피해 파이프라인과 전투 이벤트 훅을 통해 카드별 효과를 확장합니다.
/// </summary>
public interface ICardModifier
{
    /// <summary>
    /// 실행 우선순위입니다. 낮을수록 먼저 실행됩니다.
    /// </summary>
    int Priority { get; }
    
    /// <summary>
    /// Modifier 생성 또는 카드 재구성 시 호출합니다.
    /// </summary>
    /// <param name="owner">카드를 보유한 플레이어 전투 컴포넌트입니다.</param>
    void Initialize(PlayerCombat owner);

    /// <summary>
    /// Modifier 생성 또는 카드 재구성 시 카드 데이터와 함께 호출합니다.
    /// </summary>
    /// <param name="owner">카드를 보유한 플레이어 전투 컴포넌트입니다.</param>
    /// <param name="cardData">Modifier를 생성한 카드 데이터입니다.</param>
    void Initialize(PlayerCombat owner, CardData cardData);

    /// <summary>
    /// 카드 최초 획득 시 1회 호출합니다.
    /// </summary>
    /// <param name="owner">카드를 보유한 플레이어 전투 컴포넌트입니다.</param>
    void OnAcquired(PlayerCombat owner);
    
    /// <summary>
    /// 서버 틱마다 호출합니다.
    /// </summary>
    /// <param name="tickDelta">틱 간격입니다.</param>
    void OnTick(float tickDelta);
    
    /// <summary>
    /// 공격/발사 데이터를 수정합니다.
    /// </summary>
    /// <param name="data">발사 파이프라인 데이터입니다.</param>
    void ModifyFire(ref FirePipelineData data);

    /// <summary>
    /// 공격자가 대상 정보를 알고 난 뒤 최종 피해량을 수정합니다.
    /// </summary>
    /// <param name="data">피해 파이프라인 데이터입니다.</param>
    void ModifyOutgoingDamage(ref DamagePipelineData data);
    
    /// <summary>
    /// 방어자 기준으로 받는 피해량을 수정합니다.
    /// </summary>
    /// <param name="data">피해 파이프라인 데이터입니다.</param>
    void ModifyDamage(ref DamagePipelineData data);

    /// <summary>
    /// 타격 성공 후 호출합니다.
    /// </summary>
    /// <param name="attacker">공격자입니다.</param>
    /// <param name="target">피격 대상입니다.</param>
    /// <param name="damageDealt">실제로 적용된 피해량입니다.</param>
    /// <param name="hitPosition">피격 위치입니다.</param>
    void OnHit(PlayerCombat attacker, IDamageable target, float damageDealt, Vector3 hitPosition);

    /// <summary>
    /// 보유자가 피해를 받은 뒤 호출합니다.
    /// </summary>
    /// <param name="owner">피해를 받은 보유자입니다.</param>
    /// <param name="attacker">공격자 연결입니다.</param>
    /// <param name="damageTaken">실제로 받은 피해량입니다.</param>
    /// <param name="hitPosition">피격 위치입니다.</param>
    void OnDamaged(PlayerCombat owner, NetworkConnection attacker, float damageTaken, Vector3 hitPosition);

    /// <summary>
    /// 보유자가 대시를 시작했을 때 호출합니다.
    /// </summary>
    /// <param name="controller">대시를 시작한 컨트롤러입니다.</param>
    void OnDash(PlayerController controller);

    /// <summary>
    /// 보유자의 사망 직전 피해를 카드가 가로채 처리할 수 있는지 확인합니다.
    /// </summary>
    /// <param name="owner">사망 직전의 보유자입니다.</param>
    /// <param name="killer">공격자 연결입니다.</param>
    /// <param name="hitPosition">피격 위치입니다.</param>
    /// <returns>카드가 사망 처리를 대체했으면 true입니다.</returns>
    bool TryHandleFatalDamage(PlayerCombat owner, NetworkConnection killer, Vector3 hitPosition);

    /// <summary>
    /// 킬 발생 시 호출합니다.
    /// </summary>
    /// <param name="killer">킬을 기록한 플레이어입니다.</param>
    /// <param name="victim">처치된 대상입니다. 플레이어와 몹 모두 포함합니다.</param>
    void OnKill(PlayerCombat killer, IDamageable victim);

    /// <summary>
    /// 정적 패시브 스탯 보너스를 조회합니다.
    /// </summary>
    /// <param name="type">스탯 타입입니다.</param>
    /// <returns>스탯 보너스 값입니다.</returns>
    float GetStatBonus(StatType type);
}
