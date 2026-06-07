using System;

namespace ProjectVoid.Bots.Items
{
    /// <summary>
    /// 봇이 아이템을 일반화해서 이해하기 위한 능력 플래그입니다.
    /// </summary>
    [Flags]
    public enum BotItemCapabilityFlags
    {
        None = 0,
        RangedWeapon = 1 << 0,
        MeleeWeapon = 1 << 1,
        Ballistic = 1 << 2,
        FullAuto = 1 << 3,
        SemiAuto = 1 << 4,
        Throwable = 1 << 5,
        Deployable = 1 << 6,
        VisionUtility = 1 << 7,
        AreaDenial = 1 << 8,
        CrowdControl = 1 << 9,
        Mobility = 1 << 10,
        ImmediateActivation = 1 << 11,
        ReleaseAim = 1 << 12,
        Healing = 1 << 13,
        AmmoSupply = 1 << 14,
        UnknownUtility = 1 << 15
    }
}
