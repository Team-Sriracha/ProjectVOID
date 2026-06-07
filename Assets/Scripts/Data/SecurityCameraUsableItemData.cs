using UnityEngine;

/// <summary>
/// 보안 카메라 설치형 사용 아이템 데이터입니다.
/// </summary>
[CreateAssetMenu(fileName = "NewSecurityCameraUsableItem", menuName = "Project VOID/Items/Security Camera Usable Item")]
public class SecurityCameraUsableItemData : UsableItemData
{
    #region Serialized Fields

    [Header("Deployable Settings")]
    [SerializeField] private DeployableItemConfig _deployable = new();

    [Header("Security Camera Settings")]
    [SerializeField] private SecurityCameraItemConfig _securityCamera = new();

    #endregion

    #region Properties

    /// <inheritdoc />
    public override bool SupportsUse => true;

    /// <inheritdoc />
    public override global::UsableItemType UsableItemType => global::UsableItemType.Deployable;

    /// <inheritdoc />
    public override bool IsDeployable => true;

    /// <inheritdoc />
    public override bool IsSecurityCameraDeployable => true;

    /// <inheritdoc />
    public override DeployableItemConfig Deployable => _deployable;

    /// <inheritdoc />
    public override SecurityCameraItemConfig SecurityCamera => _securityCamera;

    /// <inheritdoc />
    public override global::DeployableItemKind DeployableItemKind => global::DeployableItemKind.SecurityCamera;

    /// <inheritdoc />
    public override bool UsesReleaseAim => false;

    #endregion
}
