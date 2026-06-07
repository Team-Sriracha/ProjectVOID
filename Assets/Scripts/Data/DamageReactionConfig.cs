using UnityEngine;

/// <summary>
/// 인스펙터에서 설정하는 공격 패턴별 피격 반응 수치입니다.
/// </summary>
[System.Serializable]
public class DamageReactionConfig
{
    #region Serialized Fields

    [Tooltip("이 공격이 대상에게 재생할 피격 반응입니다. 기본값은 HitFlash만 사용하며 Knockback은 필요한 패턴에서만 켭니다.")]
    [SerializeField] private DamageReactionFlags _flags = DamageReactionFlags.HitFlash;

    [Tooltip("대상 기본 넉백 대신 이 공격 패턴의 넉백 거리/시간을 사용할지 여부입니다. Knockback 플래그를 켠 패턴에서만 사용합니다.")]
    [SerializeField] private bool _useExplicitKnockback = false;

    [Tooltip("대상을 밀어낼 총 거리입니다.")]
    [Min(0f)]
    [SerializeField] private float _knockbackDistance = 0.25f;

    [Tooltip("넉백이 부드럽게 감쇠되며 진행되는 시간입니다.")]
    [Min(0.01f)]
    [SerializeField] private float _knockbackDuration = 0.14f;

    #endregion

    #region Properties

    /// <summary>
    /// 재생할 피격 반응 플래그를 반환합니다.
    /// </summary>
    public DamageReactionFlags Flags => DamageReactionData.SanitizeFlags(_flags);

    /// <summary>
    /// 공격 패턴별 넉백 수치를 사용할지 반환합니다.
    /// </summary>
    public bool UseExplicitKnockback => _useExplicitKnockback;

    /// <summary>
    /// 넉백 거리를 반환합니다.
    /// </summary>
    public float KnockbackDistance => Mathf.Max(_knockbackDistance, 0f);

    /// <summary>
    /// 넉백 지속 시간을 반환합니다.
    /// </summary>
    public float KnockbackDuration => Mathf.Max(_knockbackDuration, 0.01f);

    #endregion

    #region Conversion

    /// <summary>
    /// 런타임 피격 반응 데이터로 변환합니다.
    /// </summary>
    public DamageReactionData ToReactionData()
    {
        return UseExplicitKnockback
            ? DamageReactionData.CreateExplicitKnockback(Flags, KnockbackDistance, KnockbackDuration)
            : DamageReactionData.Create(Flags);
    }

    #endregion
}
