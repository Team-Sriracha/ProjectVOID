using UnityEngine;

/// <summary>
/// 보유 중 이동속도와 공격속도를 증가시키는 가속기 펜던트 데이터입니다.
/// </summary>
[CreateAssetMenu(fileName = "NewAcceleratorPendant", menuName = "Project VOID/Items/Passive/Accelerator Pendant")]
public class AcceleratorPendantItemData : PassiveItemData
{
    #region Serialized Fields

    [Header("가속 효과")]
    [Tooltip("이동속도 비율 보너스입니다. 0.1은 10% 증가를 의미합니다.")]
    [Min(0f)]
    [SerializeField] private float _moveSpeedPercentBonus = 0.1f;

    [Tooltip("공격속도 비율 보너스입니다. 0.1은 10% 증가를 의미합니다.")]
    [Min(0f)]
    [SerializeField] private float _attackSpeedPercentBonus = 0.1f;

    #endregion

    #region Properties

    /// <summary>
    /// 이동속도 비율 보너스를 반환합니다.
    /// </summary>
    public float MoveSpeedPercentBonus => Mathf.Max(_moveSpeedPercentBonus, 0f);

    /// <summary>
    /// 공격속도 비율 보너스를 반환합니다.
    /// </summary>
    public float AttackSpeedPercentBonus => Mathf.Max(_attackSpeedPercentBonus, 0f);

    #endregion
}
