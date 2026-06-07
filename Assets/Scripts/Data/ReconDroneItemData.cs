using UnityEngine;

/// <summary>
/// 보유 중 플레이어 시야 범위를 확장하는 정찰 드론 데이터입니다.
/// </summary>
[CreateAssetMenu(fileName = "NewReconDrone", menuName = "Project VOID/Items/Utility/Recon Drone")]
public class ReconDroneItemData : UtilityItemData, ICompanionDroneItemData
{
    #region Serialized Fields

    [Header("정찰 효과")]
    [Tooltip("시야 범위 비율 보너스입니다. 0.2는 20% 증가를 의미합니다.")]
    [Min(0f)]
    [SerializeField] private float _visionRangePercentBonus = 0.2f;

    [Header("드론 시각")]
    [SerializeField] private GameObject _companionVisualPrefab;
    [SerializeField] private Vector3 _companionLocalOffset = new(0.45f, 2.35f, 0f);
    [SerializeField] private Vector3 _companionLocalScale = Vector3.one;
    [Min(0.01f)]
    [SerializeField] private float _companionFollowSmoothTime = 0.12f;
    [Min(0f)]
    [SerializeField] private float _companionBobAmplitude = 0.12f;
    [Min(0f)]
    [SerializeField] private float _companionBobFrequency = 1.6f;
    [Min(0f)]
    [SerializeField] private float _companionRotationSpeed = 220f;

    #endregion

    #region Properties

    /// <summary>
    /// 시야 범위 비율 보너스를 반환합니다.
    /// </summary>
    public float VisionRangePercentBonus => Mathf.Max(_visionRangePercentBonus, 0f);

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
