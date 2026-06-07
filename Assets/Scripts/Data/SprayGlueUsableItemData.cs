using UnityEngine;

/// <summary>
/// 스프레이 접착제 설치형 사용 아이템 데이터입니다.
/// </summary>
[CreateAssetMenu(fileName = "NewSprayGlueUsableItem", menuName = "Project VOID/Items/Spray Glue Usable Item")]
public class SprayGlueUsableItemData : UsableItemData
{
    #region Serialized Fields

    [Header("Deployable Settings")]
    [SerializeField] private DeployableItemConfig _deployable = new();

    [Header("Status Effect")]
    [SerializeField] private StatusEffectConfig _statusEffect = new();

    #endregion

    #region Properties

    /// <inheritdoc />
    public override bool SupportsUse => true;

    /// <inheritdoc />
    public override global::UsableItemType UsableItemType => global::UsableItemType.Deployable;

    /// <inheritdoc />
    public override bool IsDeployable => true;

    /// <inheritdoc />
    public override DeployableItemConfig Deployable => _deployable;

    /// <inheritdoc />
    public override global::DeployableItemKind DeployableItemKind => global::DeployableItemKind.SprayGlue;

    /// <inheritdoc />
    public override StatusEffectConfig StatusEffect => _statusEffect;

    #endregion
}
