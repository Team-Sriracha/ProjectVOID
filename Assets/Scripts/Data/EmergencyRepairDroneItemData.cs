using UnityEngine;

/// <summary>
/// 비전투 상태에서 보호막을 수리하는 긴급 수리드론 데이터입니다.
/// </summary>
[CreateAssetMenu(fileName = "NewEmergencyRepairDrone", menuName = "Project VOID/Items/Passive/Emergency Repair Drone")]
public class EmergencyRepairDroneItemData : PassiveItemData, ICompanionDroneItemData
{
    #region Serialized Fields

    [Header("수리 설정")]
    [Tooltip("전투 행동 이후 수리가 시작되기까지 필요한 시간입니다.")]
    [Min(0f)]
    [SerializeField] private float _outOfCombatDelay = 5f;

    [Tooltip("초당 보호막 회복량입니다.")]
    [Min(0f)]
    [SerializeField] private float _shieldRepairPerSecond = 8f;

    [Tooltip("기본 최대 보호막이 없을 때 수리드론이 재생성할 수 있는 보호막 상한입니다.")]
    [Min(0f)]
    [SerializeField] private float _repairShieldCapacity = 30f;

    [Tooltip("보호막 수리 틱 간격입니다.")]
    [Min(0.05f)]
    [SerializeField] private float _repairTickInterval = 0.25f;

    [Header("드론 시각")]
    [SerializeField] private GameObject _companionVisualPrefab;
    [SerializeField] private Vector3 _companionLocalOffset = new(-0.45f, 2.35f, 0f);
    [SerializeField] private Vector3 _companionLocalScale = Vector3.one;
    [Min(0.01f)]
    [SerializeField] private float _companionFollowSmoothTime = 0.12f;
    [Min(0f)]
    [SerializeField] private float _companionBobAmplitude = 0.12f;
    [Min(0f)]
    [SerializeField] private float _companionBobFrequency = 1.4f;
    [Min(0f)]
    [SerializeField] private float _companionRotationSpeed = 180f;

    #endregion

    #region Properties

    /// <summary>
    /// 비전투 판정 지연 시간을 반환합니다.
    /// </summary>
    public float OutOfCombatDelay => Mathf.Max(_outOfCombatDelay, 0f);

    /// <summary>
    /// 초당 보호막 회복량을 반환합니다.
    /// </summary>
    public float ShieldRepairPerSecond => Mathf.Max(_shieldRepairPerSecond, 0f);

    /// <summary>
    /// 수리드론이 재생성할 수 있는 보호막 상한을 반환합니다.
    /// </summary>
    public float RepairShieldCapacity => Mathf.Max(_repairShieldCapacity, 0f);

    /// <summary>
    /// 보호막 수리 틱 간격을 반환합니다.
    /// </summary>
    public float RepairTickInterval => Mathf.Max(_repairTickInterval, 0.05f);

    /// <inheritdoc />
    public GameObject CompanionVisualPrefab => _companionVisualPrefab;

    /// <inheritdoc />
    public Vector3 CompanionLocalOffset => _companionLocalOffset;

    /// <inheritdoc />
    public Vector3 CompanionLocalScale => _companionLocalScale;

    /// <inheritdoc />
    public float CompanionFollowSmoothTime => Mathf.Max(_companionFollowSmoothTime, 0.01f);

    /// <inheritdoc />
    public float CompanionBobAmplitude => Mathf.Max(_companionBobAmplitude, 0f);

    /// <inheritdoc />
    public float CompanionBobFrequency => Mathf.Max(_companionBobFrequency, 0f);

    /// <inheritdoc />
    public float CompanionRotationSpeed => Mathf.Max(_companionRotationSpeed, 0f);

    #endregion
}
