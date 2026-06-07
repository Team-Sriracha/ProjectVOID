using UnityEngine;

/// <summary>
/// 탄도 투척형 사용 아이템 데이터입니다.
/// </summary>
[CreateAssetMenu(fileName = "NewThrowableUsableItem", menuName = "Project VOID/Items/Throwable Usable Item")]
public class ThrowableUsableItemData : UsableItemData
{
    #region Serialized Fields

    [Header("Throwable Settings")]
    [SerializeField] private ThrowableItemConfig _throwable = new();

    [Header("Status Effect")]
    [SerializeField] private StatusEffectConfig _statusEffect = new();

    #endregion

    #region Properties

    /// <inheritdoc />
    public override bool SupportsUse => true;

    /// <inheritdoc />
    public override global::UsableItemType UsableItemType => global::UsableItemType.Throwable;

    /// <inheritdoc />
    public override bool IsThrowable => true;

    /// <inheritdoc />
    public override ThrowableItemConfig Throwable => _throwable;

    /// <inheritdoc />
    public override StatusEffectConfig StatusEffect => _statusEffect;

    #endregion
}
