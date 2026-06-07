using UnityEngine;

/// <summary>
/// 서버에서 확정된 피격 결과를 로컬 UI/카메라/애니메이션 피드백으로 전달하기 위한 데이터입니다.
/// </summary>
public readonly struct CombatHitFeedbackEvent
{
    #region Properties

    public GameObject TargetRoot { get; }
    public Transform TargetTransform { get; }
    public int TargetObjectId { get; }
    public int TargetOwnerClientId { get; }
    public int AttackerClientId { get; }
    public Vector3 WorldPosition { get; }
    public float Amount { get; }
    public DamageIndicatorType IndicatorType { get; }
    public float NormalizedIntensity { get; }
    public bool IsCritical { get; }
    public bool IsShieldBreak { get; }
    public bool IsKill { get; }
    public bool IsShieldHit => IndicatorType == DamageIndicatorType.ShieldDamage || IndicatorType == DamageIndicatorType.ShieldBreak;
    public bool IsLocalTarget => CombatFeedbackBus.IsLocalClient(TargetOwnerClientId);
    public bool IsLocalAttacker => CombatFeedbackBus.IsLocalClient(AttackerClientId);

    #endregion

    #region Initialization

    public CombatHitFeedbackEvent(
        GameObject targetRoot,
        int targetObjectId,
        int targetOwnerClientId,
        int attackerClientId,
        Vector3 worldPosition,
        float amount,
        DamageIndicatorType indicatorType,
        float normalizedIntensity,
        bool isCritical,
        bool isShieldBreak,
        bool isKill)
    {
        TargetRoot = targetRoot;
        TargetTransform = targetRoot != null ? targetRoot.transform : null;
        TargetObjectId = targetObjectId;
        TargetOwnerClientId = targetOwnerClientId;
        AttackerClientId = attackerClientId;
        WorldPosition = worldPosition;
        Amount = Mathf.Max(amount, 0f);
        IndicatorType = indicatorType;
        NormalizedIntensity = Mathf.Clamp01(normalizedIntensity);
        IsCritical = isCritical;
        IsShieldBreak = isShieldBreak;
        IsKill = isKill;
    }

    #endregion
}
