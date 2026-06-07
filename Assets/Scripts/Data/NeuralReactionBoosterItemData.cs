using UnityEngine;

/// <summary>
/// 사용 시 일정 시간 근접 무기 공격속도를 증가시키는 신경반응 가속 약 데이터입니다.
/// </summary>
[CreateAssetMenu(fileName = "NewNeuralReactionBooster", menuName = "Project VOID/Items/Usable/Neural Reaction Booster")]
public class NeuralReactionBoosterItemData : UsableItemData
{
    #region Serialized Fields

    [Header("신경반응 가속")]
    [Tooltip("근접 무기 공격속도 비율 보너스입니다. 0.35는 35% 증가를 의미합니다.")]
    [Min(0f)]
    [SerializeField] private float _meleeAttackSpeedPercentBonus = 0.35f;

    [Tooltip("버프 지속 시간입니다.")]
    [Min(0.1f)]
    [SerializeField] private float _duration = 5f;

    #endregion

    #region Properties

    /// <inheritdoc />
    public override bool SupportsUse => true;

    /// <inheritdoc />
    public override global::UsableItemType UsableItemType => global::UsableItemType.None;

    /// <inheritdoc />
    public override bool UsesImmediateActivation => true;

    /// <summary>
    /// 근접 무기 공격속도 비율 보너스를 반환합니다.
    /// </summary>
    public float MeleeAttackSpeedPercentBonus => Mathf.Max(_meleeAttackSpeedPercentBonus, 0f);

    /// <summary>
    /// 버프 지속 시간을 반환합니다.
    /// </summary>
    public float Duration => Mathf.Max(_duration, 0.1f);

    #endregion
}
