using UnityEngine;

/// <summary>
/// 근접 무기 프리팹에서 TrailRenderer가 따라갈 기준 Transform을 인스펙터로 지정합니다.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Project VOID/Weapons/Melee Weapon Trail Point")]
public class MeleeWeaponTrailPoint : MonoBehaviour
{
    #region Serialized Fields

    [Tooltip("TrailRenderer가 따라갈 무기 끝점입니다. 비워두면 이 컴포넌트의 Transform을 사용합니다.")]
    [SerializeField] private Transform _trailPoint;

    #endregion

    #region Properties

    /// <summary>
    /// TrailRenderer가 따라갈 기준 Transform을 반환합니다.
    /// </summary>
    public Transform TrailPoint => _trailPoint != null ? _trailPoint : transform;

    #endregion
}
