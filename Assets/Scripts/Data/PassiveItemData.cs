using UnityEngine;

/// <summary>
/// 패시브 슬롯에 장착되어 보유 중 지속 효과를 제공하는 아이템 데이터입니다.
/// </summary>
public abstract class PassiveItemData : ItemData
{
    #region Properties

    /// <summary>
    /// 아이템 타입을 반환합니다.
    /// </summary>
    public override global::ItemType ItemType => global::ItemType.Passive;

    #endregion
}
