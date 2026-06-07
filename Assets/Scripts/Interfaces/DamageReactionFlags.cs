using System;

/// <summary>
/// 데미지 적용 시 함께 재생할 피격 반응을 정의합니다.
/// </summary>
[Flags]
public enum DamageReactionFlags
{
    None = 0,
    HitFlash = 1 << 0,
    Knockback = 1 << 1,
    Default = HitFlash | Knockback
}
