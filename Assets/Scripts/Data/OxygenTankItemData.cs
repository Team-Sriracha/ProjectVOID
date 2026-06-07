using UnityEngine;

/// <summary>
/// 산소 고갈 피해를 피해량 기반으로 흡수하는 비상용 산소통 데이터입니다.
/// </summary>
[CreateAssetMenu(fileName = "NewOxygenTank", menuName = "Project VOID/Items/Utility/Oxygen Tank")]
public class OxygenTankItemData : UtilityItemData
{
    #region Serialized Fields

    [Header("산소 보호")]
    [Tooltip("흡수 가능한 총 산소 고갈 피해량입니다.")]
    [Min(1f)]
    [SerializeField] private float _totalDamageCapacity = 150f;

    [Tooltip("잔량이 0이 되면 아이템을 자동 파괴합니다.")]
    [SerializeField] private bool _destroyWhenEmpty = true;

    [Header("UI")]
    [SerializeField] private Color _gaugeFillColor = new(0.35f, 0.85f, 1f, 1f);

    #endregion

    #region Properties

    /// <summary>
    /// 흡수 가능한 총 산소 고갈 피해량을 반환합니다.
    /// </summary>
    public float TotalDamageCapacity => Mathf.Max(_totalDamageCapacity, 1f);

    /// <summary>
    /// 잔량 소진 시 자동 파괴 여부를 반환합니다.
    /// </summary>
    public bool DestroyWhenEmpty => _destroyWhenEmpty;

    /// <summary>
    /// 게이지 채움 색상을 반환합니다.
    /// </summary>
    public Color GaugeFillColor => _gaugeFillColor;

    #endregion
}
