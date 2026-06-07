using FishNet.Object.Prediction;
using UnityEngine;

/// <summary>
/// 플레이어 이동 상태 데이터 (CSP Reconcile용)
/// 서버가 검증한 상태를 클라이언트에 전송하여 동기화합니다.
/// </summary>
public struct MoveReconcileData : IReconcileData
{
    /// <summary>
    /// 서버가 검증한 위치
    /// </summary>
    public Vector3 Position;

    /// <summary>
    /// 서버가 검증한 회전
    /// </summary>
    public Quaternion Rotation;

    /// <summary>
    /// 현재 이동 속도
    /// </summary>
    public Vector3 CurrentVelocity;

    /// <summary>
    /// 대시 쿨다운 종료 시간 (Tick 기준)
    /// </summary>
    public uint DashCooldownEndTick;

    /// <summary>
    /// 남은 대시 거리
    /// </summary>
    public float DashRemainingDistance;

    /// <summary>
    /// 대시 방향
    /// </summary>
    public Vector3 DashDirection;

    /// <summary>
    /// 대시 액션 잠금이 활성화되어 있는지 여부입니다.
    /// </summary>
    public bool DashActionLocked;

    /// <summary>
    /// 대시 액션 잠금이 종료되는 Tick입니다.
    /// </summary>
    public uint DashActionLockEndTick;

    /// <summary>
    /// 대시 시각 회전 잠금이 활성화되어 있는지 여부입니다.
    /// </summary>
    public bool DashVisualRotationLocked;

    /// <summary>
    /// 대시 시각 회전 잠금이 종료되는 Tick입니다.
    /// </summary>
    public uint DashVisualRotationLockEndTick;

    /// <summary>
    /// 대시 시각 표현이 바라볼 방향입니다.
    /// </summary>
    public Vector3 DashVisualDirection;

    /// <summary>
    /// 조작형 스킬 이동이 활성화되어 있는지 여부
    /// </summary>
    public bool ControlledSkillMovementActive;

    /// <summary>
    /// 조작형 스킬 이동 속도 배율
    /// </summary>
    public float ControlledSkillMoveSpeedMultiplier;

    /// <summary>
    /// 조작형 스킬 회전 속도 배율
    /// </summary>
    public float ControlledSkillTurnSpeedMultiplier;

    /// <summary>
    /// 스킬 전진 남은 거리 (PlasmaSaw 등 빠른 스킬 이동을 비-Owner도 자체 외삽 가능하게 동기화)
    /// </summary>
    public float SkillRemainingDistance;

    /// <summary>
    /// 스킬 전진 방향
    /// </summary>
    public Vector3 SkillDirection;

    /// <summary>
    /// 스킬 전진 속도
    /// </summary>
    public float SkillMoveSpeed;

    /// <summary>
    /// 히트 넉백 방향입니다.
    /// </summary>
    public Vector3 HitKnockbackDirection;

    /// <summary>
    /// 히트 넉백 전체 거리입니다.
    /// </summary>
    public float HitKnockbackTotalDistance;

    /// <summary>
    /// 히트 넉백 경과 시간입니다.
    /// </summary>
    public float HitKnockbackElapsedTime;

    /// <summary>
    /// 히트 넉백 지속 시간입니다.
    /// </summary>
    public float HitKnockbackDuration;

    /// <summary>
    /// 히트 넉백 충돌 차단 레이어 값입니다.
    /// </summary>
    public int HitKnockbackBlockLayers;

    /// <summary>
    /// 서버 기준 Slow 상태이상 남은 지속 시간입니다.
    /// </summary>
    public float SlowRemainingDuration;

    /// <summary>
    /// 서버 기준 Slow 상태이상 강도입니다.
    /// </summary>
    public float SlowMagnitude;

    private uint _tick;

    public MoveReconcileData(
        Vector3 position,
        Quaternion rotation,
        Vector3 currentVelocity,
        uint dashCooldownEndTick,
        float dashRemainingDistance,
        Vector3 dashDirection,
        bool dashActionLocked,
        uint dashActionLockEndTick,
        bool dashVisualRotationLocked,
        uint dashVisualRotationLockEndTick,
        Vector3 dashVisualDirection,
        bool controlledSkillMovementActive,
        float controlledSkillMoveSpeedMultiplier,
        float controlledSkillTurnSpeedMultiplier,
        float skillRemainingDistance,
        Vector3 skillDirection,
        float skillMoveSpeed,
        Vector3 hitKnockbackDirection,
        float hitKnockbackTotalDistance,
        float hitKnockbackElapsedTime,
        float hitKnockbackDuration,
        int hitKnockbackBlockLayers,
        float slowRemainingDuration,
        float slowMagnitude)
    {
        Position = position;
        Rotation = rotation;
        CurrentVelocity = currentVelocity;
        DashCooldownEndTick = dashCooldownEndTick;
        DashRemainingDistance = dashRemainingDistance;
        DashDirection = dashDirection;
        DashActionLocked = dashActionLocked;
        DashActionLockEndTick = dashActionLockEndTick;
        DashVisualRotationLocked = dashVisualRotationLocked;
        DashVisualRotationLockEndTick = dashVisualRotationLockEndTick;
        DashVisualDirection = dashVisualDirection;
        ControlledSkillMovementActive = controlledSkillMovementActive;
        ControlledSkillMoveSpeedMultiplier = controlledSkillMoveSpeedMultiplier;
        ControlledSkillTurnSpeedMultiplier = controlledSkillTurnSpeedMultiplier;
        SkillRemainingDistance = skillRemainingDistance;
        SkillDirection = skillDirection;
        SkillMoveSpeed = skillMoveSpeed;
        HitKnockbackDirection = hitKnockbackDirection;
        HitKnockbackTotalDistance = hitKnockbackTotalDistance;
        HitKnockbackElapsedTime = hitKnockbackElapsedTime;
        HitKnockbackDuration = hitKnockbackDuration;
        HitKnockbackBlockLayers = hitKnockbackBlockLayers;
        SlowRemainingDuration = slowRemainingDuration;
        SlowMagnitude = slowMagnitude;
        _tick = 0;
    }

    public void Dispose() { }
    public uint GetTick() => _tick;
    public void SetTick(uint value) => _tick = value;
}
