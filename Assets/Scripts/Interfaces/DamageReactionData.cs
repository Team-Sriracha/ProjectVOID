using UnityEngine;

/// <summary>
/// 데미지와 함께 대상에게 전달할 피격 반응 수치를 정의합니다.
/// </summary>
public readonly struct DamageReactionData
{
    #region Properties

    /// <summary>
    /// 기본값이 아닌 명시적 피격 반응 데이터인지 반환합니다.
    /// </summary>
    public bool IsSpecified { get; }

    /// <summary>
    /// 재생할 피격 반응 플래그를 반환합니다.
    /// </summary>
    public DamageReactionFlags Flags { get; }

    /// <summary>
    /// 공격 패턴이 직접 지정한 넉백 수치를 사용할지 반환합니다.
    /// </summary>
    public bool UseExplicitKnockback { get; }

    /// <summary>
    /// 공격 패턴이 지정한 넉백 거리입니다.
    /// </summary>
    public float KnockbackDistance { get; }

    /// <summary>
    /// 공격 패턴이 지정한 넉백 지속 시간입니다.
    /// </summary>
    public float KnockbackDuration { get; }

    /// <summary>
    /// 실제 적용할 피격 반응 플래그입니다.
    /// </summary>
    public DamageReactionFlags ResolvedFlags => SanitizeFlags(IsSpecified ? Flags : DamageReactionFlags.Default);

    /// <summary>
    /// 기본 피격 반응 데이터입니다.
    /// </summary>
    public static DamageReactionData Default => Create(DamageReactionFlags.Default);

    /// <summary>
    /// 모든 피격 반응을 끄는 데이터입니다.
    /// </summary>
    public static DamageReactionData None => Create(DamageReactionFlags.None);

    #endregion

    #region Constructors

    private DamageReactionData(
        DamageReactionFlags flags,
        bool useExplicitKnockback,
        float knockbackDistance,
        float knockbackDuration)
    {
        IsSpecified = true;
        Flags = SanitizeFlags(flags);
        UseExplicitKnockback = useExplicitKnockback;
        KnockbackDistance = Mathf.Max(knockbackDistance, 0f);
        KnockbackDuration = Mathf.Max(knockbackDuration, 0f);
    }

    #endregion

    #region Factory Methods

    /// <summary>
    /// 저장된 값에 유효하지 않은 비트가 포함되어도 현재 지원하는 피격 반응만 남깁니다.
    /// </summary>
    /// <param name="flags">정규화할 피격 반응 플래그입니다.</param>
    public static DamageReactionFlags SanitizeFlags(DamageReactionFlags flags)
    {
        return flags & DamageReactionFlags.Default;
    }

    /// <summary>
    /// 플래그만 지정한 피격 반응 데이터를 생성합니다.
    /// </summary>
    /// <param name="flags">재생할 피격 반응 플래그입니다.</param>
    public static DamageReactionData Create(DamageReactionFlags flags)
    {
        return new DamageReactionData(flags, false, 0f, 0f);
    }

    /// <summary>
    /// 명시적 넉백 수치를 포함한 피격 반응 데이터를 생성합니다.
    /// </summary>
    /// <param name="flags">재생할 피격 반응 플래그입니다.</param>
    /// <param name="knockbackDistance">넉백 거리입니다.</param>
    /// <param name="knockbackDuration">넉백 지속 시간입니다.</param>
    public static DamageReactionData CreateExplicitKnockback(
        DamageReactionFlags flags,
        float knockbackDistance,
        float knockbackDuration)
    {
        return new DamageReactionData(flags, true, knockbackDistance, knockbackDuration);
    }

    /// <summary>
    /// 지정되지 않은 데이터면 기본 피격 반응 데이터로 변환합니다.
    /// </summary>
    public DamageReactionData ResolveDefault()
    {
        return IsSpecified ? this : Default;
    }

    /// <summary>
    /// 공격 패턴이 지정한 넉백 수치가 있으면 반환합니다.
    /// </summary>
    /// <param name="distance">넉백 거리입니다.</param>
    /// <param name="duration">넉백 지속 시간입니다.</param>
    public bool TryGetExplicitKnockback(out float distance, out float duration)
    {
        distance = Mathf.Max(KnockbackDistance, 0f);
        duration = Mathf.Max(KnockbackDuration, 0f);
        return IsSpecified && UseExplicitKnockback;
    }

    #endregion
}
