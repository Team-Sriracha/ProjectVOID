using UnityEngine;

/// <summary>
/// 사용자 주변 대상들을 밀쳐내고 기절시키는 자력 발생기 사용 아이템 데이터입니다.
/// </summary>
[CreateAssetMenu(fileName = "NewMagneticGeneratorUsableItem", menuName = "Project VOID/Items/Magnetic Generator Usable Item")]
public class MagneticGeneratorUsableItemData : UsableItemData
{
    #region Serialized Fields

    [Header("Effect Range")]
    [Tooltip("Radius affected by the magnetic pulse.")]
    [Min(0.1f)]
    [SerializeField] private float _radius = 4f;

    [Tooltip("Distance targets are knocked back.")]
    [Min(0f)]
    [SerializeField] private float _knockbackDistance = 3f;

    [Tooltip("Stun duration in seconds.")]
    [Min(0.05f)]
    [SerializeField] private float _stunDuration = 0.7f;

    [Header("Layers")]
    [Tooltip("Layers affected by the magnetic pulse. Uses Player and Mob when empty.")]
    [SerializeField] private LayerMask _targetLayers;

    [Tooltip("Layers that block the magnetic pulse. Uses Wall, LootBox, and MapObject when empty.")]
    [SerializeField] private LayerMask _blockLayers;

    #endregion

    #region Properties

    /// <inheritdoc />
    public override bool SupportsUse => true;

    /// <inheritdoc />
    public override global::UsableItemType UsableItemType => global::UsableItemType.None;

    /// <inheritdoc />
    public override bool UsesImmediateActivation => true;

    /// <summary>
    /// 효과 반경을 반환합니다.
    /// </summary>
    public float Radius => Mathf.Max(_radius, 0.1f);

    /// <summary>
    /// 넉백 거리를 반환합니다.
    /// </summary>
    public float KnockbackDistance => Mathf.Max(_knockbackDistance, 0f);

    /// <summary>
    /// 기절 지속시간을 반환합니다.
    /// </summary>
    public float StunDuration => Mathf.Max(_stunDuration, 0.05f);

    /// <summary>
    /// 효과 대상 레이어를 반환합니다.
    /// </summary>
    public LayerMask TargetLayers => _targetLayers.value != 0
        ? _targetLayers
        : LayerMask.GetMask("Player", "Mob");

    /// <summary>
    /// 효과 차폐 레이어를 반환합니다.
    /// </summary>
    public LayerMask BlockLayers => _blockLayers.value != 0
        ? _blockLayers
        : LayerMask.GetMask("Wall", "LootBox", "MapObject");

    #endregion
}
