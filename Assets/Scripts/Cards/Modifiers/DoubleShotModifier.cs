using UnityEngine;

/// <summary>
/// 더블샷 (특수능력) - 총알 2배
/// </summary>
public class DoubleShotModifier : CardModifierBase
{
    public override int Priority => 5; // 특수능력은 높은 우선순위

    public override void ModifyFire(ref FirePipelineData data)
    {
        if (data.SourceWeaponType != WeaponType.Ranged)
        {
            return;
        }

        // 연사 무기 (Automatic) -> 병렬 발사 (Parallel)
        if (data.FireMode == FireMode.FullAuto)
        {
            data.FinalProjectileCount *= 2;
            data.UseParallelFire = true;
            Debug.Log("[DoubleShotModifier] 연사 무기: 병렬 발사 (Parallel) 적용");
        }
        // 단발/반자동 무기 (SemiAuto) -> 점사 (Burst)
        else
        {
            data.BurstCount = 2; // 2점사
            data.BurstDelay = 0.15f; // 0.15초 간격
            Debug.Log("[DoubleShotModifier] 단발 무기: 점사 (Burst) 적용");
        }
    }

}
