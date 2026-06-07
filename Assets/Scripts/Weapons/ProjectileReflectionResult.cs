using FishNet.Connection;
using UnityEngine;

/// <summary>
/// 발사체 반사 처리에 필요한 서버 전용 결과 데이터입니다.
/// </summary>
public struct ProjectileReflectionResult
{
    #region Fields

    public NetworkedWeapon Reflector;
    public NetworkConnection Owner;
    public PlayerCombat OwnerCombat;
    public Vector3 Direction;
    public Vector3 ReflectPoint;
    public Vector3 ReflectNormal;
    public float SegmentT;
    public float DamageMultiplier;
    public float SpeedMultiplier;
    public float BallisticSpeedMultiplier;
    public float MaxRangeOverride;

    #endregion
}
