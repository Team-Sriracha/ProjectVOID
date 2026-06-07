using UnityEngine;

/// <summary>
/// 플레이어의 최근 전투 행동 시각을 추적해 비전투 상태 판정에 사용합니다.
/// </summary>
public class PlayerCombatStateTracker : MonoBehaviour
{
    #region Private Fields

    private float _lastCombatActionTime = float.NegativeInfinity;

    #endregion

    #region Properties

    /// <summary>
    /// 마지막 전투 행동 시각을 반환합니다.
    /// </summary>
    public float LastCombatActionTime => _lastCombatActionTime;

    #endregion

    #region Public Methods

    /// <summary>
    /// 지정된 게임 오브젝트에서 트래커를 찾거나 새로 추가합니다.
    /// </summary>
    /// <param name="owner">트래커를 보유할 게임 오브젝트입니다.</param>
    /// <returns>트래커 인스턴스입니다.</returns>
    public static PlayerCombatStateTracker GetOrAdd(GameObject owner)
    {
        if (owner == null)
        {
            return null;
        }

        if (!owner.TryGetComponent(out PlayerCombatStateTracker tracker))
        {
            tracker = owner.AddComponent<PlayerCombatStateTracker>();
        }

        return tracker;
    }

    /// <summary>
    /// 피해를 받았음을 기록합니다.
    /// </summary>
    public void RecordDamaged()
    {
        RecordCombatAction();
    }

    /// <summary>
    /// 공격 또는 스킬 사용을 기록합니다.
    /// </summary>
    public void RecordAttackAction()
    {
        RecordCombatAction();
    }

    /// <summary>
    /// 액티브 아이템 사용을 기록합니다.
    /// </summary>
    public void RecordUsableAction()
    {
        RecordCombatAction();
    }

    /// <summary>
    /// 지정된 시간 이상 전투 행동이 없었는지 반환합니다.
    /// </summary>
    /// <param name="requiredDuration">필요한 비전투 유지 시간입니다.</param>
    /// <returns>비전투 상태이면 true입니다.</returns>
    public bool IsOutOfCombatFor(float requiredDuration)
    {
        return Time.time >= _lastCombatActionTime + Mathf.Max(requiredDuration, 0f);
    }

    #endregion

    #region Helper Methods

    private void RecordCombatAction()
    {
        _lastCombatActionTime = Time.time;
    }

    #endregion
}
