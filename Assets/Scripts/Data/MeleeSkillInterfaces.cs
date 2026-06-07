using UnityEngine;

/// <summary>
/// 스킬 발동 중 플레이어를 이동시키는 근접 스킬 데이터 계약입니다.
/// </summary>
public interface IMeleeMovementSkillData
{
    /// <summary>
    /// 스킬 발동 중 전방으로 이동할 거리입니다.
    /// </summary>
    float ForwardDistance { get; }

    /// <summary>
    /// 스킬 이동에 걸리는 시간(초)입니다.
    /// </summary>
    float MoveDuration { get; }
}

/// <summary>
/// 스킬 히트 판정을 수행하는 근접 스킬 데이터 계약입니다.
/// </summary>
public interface IMeleeHitSkillData
{
    /// <summary>
    /// 스킬 히트 판정 반경입니다.
    /// </summary>
    float AttackRadius { get; }

    /// <summary>
    /// 스킬 히트 판정 각도입니다.
    /// </summary>
    float AttackAngle { get; }

    /// <summary>
    /// 스킬 히트 대상 레이어입니다.
    /// </summary>
    LayerMask HitLayers { get; }

    /// <summary>
    /// 기본 무기 데미지에 곱할 스킬 데미지 배율입니다.
    /// </summary>
    float DamageMultiplier { get; }

    /// <summary>
    /// 스킬 히트 시 생성할 시각 효과 프리팹입니다.
    /// </summary>
    GameObject SkillHitEffectPrefab { get; }

    /// <summary>
    /// 스킬 히트 시 재생할 사운드 큐입니다.
    /// </summary>
    AudioCue HitAudioCue { get; }

    /// <summary>
    /// 스킬 일반 히트의 피격 반응 설정입니다.
    /// </summary>
    DamageReactionConfig HitReaction { get; }

    /// <summary>
    /// 스킬 일반 히트의 상태이상 설정입니다.
    /// </summary>
    StatusEffectConfig StatusEffect { get; }
}

/// <summary>
/// 플레이어가 직접 지정한 위치를 기준으로 판정과 이동 거리를 계산하는 근접 스킬 데이터 계약입니다.
/// </summary>
public interface IPositionTargetedMeleeSkillData
{
    /// <summary>
    /// 위치 지정 조준을 사용하는지 여부입니다.
    /// </summary>
    bool UsePositionTargeting { get; }

    /// <summary>
    /// 위치 지정 시 허용되는 최소 수평 거리입니다.
    /// </summary>
    float PositionTargetingMinDistance { get; }

    /// <summary>
    /// 위치 지정 시 허용되는 최대 수평 거리입니다.
    /// </summary>
    float PositionTargetingMaxDistance { get; }
}

/// <summary>
/// 발사체 반사 판정을 수행하는 근접 스킬 데이터 계약입니다.
/// </summary>
public interface IProjectileReflectSkillData
{
    /// <summary>
    /// 플레이어 정면으로 유지되는 반사 영역의 전방 길이입니다.
    /// </summary>
    float ReflectDistance { get; }

    /// <summary>
    /// 반사 영역의 좌우 폭입니다.
    /// </summary>
    float ReflectWidth { get; }

    /// <summary>
    /// 반사 영역의 높이입니다.
    /// </summary>
    float ReflectHeight { get; }

    /// <summary>
    /// 플레이어 중심에서 반사 영역 시작점까지의 전방 오프셋입니다.
    /// </summary>
    float ReflectForwardOffset { get; }

    /// <summary>
    /// 정면에서 날아오는 발사체로 인정할 입사각입니다.
    /// </summary>
    float ReflectIncomingAngle { get; }

    /// <summary>
    /// 반사 가능한 발사체 레이어입니다.
    /// </summary>
    LayerMask ReflectableLayers { get; }

    /// <summary>
    /// 반사된 발사체의 데미지 배율입니다.
    /// </summary>
    float ReflectDamageMultiplier { get; }

    /// <summary>
    /// 반사된 직선 발사체의 속도 배율입니다.
    /// </summary>
    float ReflectSpeedMultiplier { get; }

    /// <summary>
    /// 반사된 포물선 발사체의 수평 속도 배율입니다.
    /// </summary>
    float ReflectBallisticSpeedMultiplier { get; }

    /// <summary>
    /// 0보다 크면 반사 후 최대 사거리를 이 값으로 덮어씁니다.
    /// </summary>
    float ReflectedMaxRange { get; }

    /// <summary>
    /// 반사 성공 시 생성할 시각 효과 프리팹입니다.
    /// </summary>
    GameObject ReflectEffectPrefab { get; }

    /// <summary>
    /// 반사 성공 시 재생할 사운드 큐입니다.
    /// </summary>
    AudioCue ReflectAudioCue { get; }
}
