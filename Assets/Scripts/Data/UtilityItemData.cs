using UnityEngine;

/// <summary>
/// 유틸리티 슬롯에 장착되어 특수 지속 효과나 잔량형 효과를 제공하는 아이템 데이터입니다.
/// </summary>
public abstract class UtilityItemData : ItemData
{
    #region Properties

    /// <summary>
    /// 아이템 타입을 반환합니다.
    /// </summary>
    public override global::ItemType ItemType => global::ItemType.Utility;

    #endregion
}
