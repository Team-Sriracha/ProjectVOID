using FishNet;
using FishNet.Connection;
using FishNet.Object;
using UnityEngine;

/// <summary>
/// 서버 권한 피격 결과를 공격자 팀의 실제 대상 실루엣/데미지 숫자 피드백으로 변환합니다.
/// </summary>
public static class HitRevealFeedbackDispatcher
{
    #region Constants

    private const float DEFAULT_REVEAL_DURATION = 0.9f;
    private const float OBSERVER_GRACE_DURATION = 0.2f;

    #endregion

    #region Public Methods

    /// <summary>
    /// 공격자 팀에 실제 피격 대상을 잠깐 공개하고, 로컬 시야 밖 클라이언트에서만 실루엣/데미지 숫자를 표시합니다.
    /// </summary>
    /// <param name="attacker">공격자 연결</param>
    /// <param name="targetObject">피격 대상 NetworkObject</param>
    /// <param name="targetRoot">피격 대상 루트 GameObject</param>
    /// <param name="indicatorPosition">데미지 숫자를 표시할 피격 위치</param>
    /// <param name="damage">실제 적용된 데미지</param>
    /// <param name="duration">실루엣 표시 시간</param>
    /// <param name="indicatorType">데미지 숫자 표시 타입</param>
    /// <param name="isCritical">치명타 여부</param>
    /// <param name="isShieldBreak">보호막 파괴 여부</param>
    /// <param name="isKill">처치 여부</param>
    /// <param name="attackerClientId">공격자 클라이언트 ID</param>
    /// <param name="targetOwnerClientId">대상 소유자 클라이언트 ID</param>
    /// <param name="normalizedIntensity">정규화된 타격 강도</param>
    /// <param name="reactionFlags">재생할 피격 반응입니다.</param>
    public static void DispatchToAttackerTeam(
        NetworkConnection attacker,
        NetworkObject targetObject,
        GameObject targetRoot,
        Vector3 indicatorPosition,
        float damage,
        float duration = DEFAULT_REVEAL_DURATION,
        DamageIndicatorType indicatorType = DamageIndicatorType.Damage,
        bool isCritical = false,
        bool isShieldBreak = false,
        bool isKill = false,
        int attackerClientId = -1,
        int targetOwnerClientId = -1,
        float normalizedIntensity = 0f,
        DamageReactionFlags reactionFlags = DamageReactionFlags.Default)
    {
        if (attacker == null || targetObject == null || targetRoot == null || damage <= 0f)
        {
            return;
        }

        if (InstanceFinder.ServerManager == null || !InstanceFinder.ServerManager.Started)
        {
            return;
        }

        int attackerTeamMask = VisionTeamUtility.NormalizeTeamMask(VisionTeamUtility.GetTeamMaskForConnection(attacker));
        if (attackerTeamMask == 0)
        {
            return;
        }

        if (IsFriendlyPlayerTarget(targetObject, attackerTeamMask))
        {
            return;
        }

        int targetId = ResolveTargetId(targetObject, targetRoot);
        int resolvedAttackerClientId = attackerClientId >= 0 ? attackerClientId : attacker.ClientId;
        int resolvedTargetOwnerClientId = targetOwnerClientId >= 0
            ? targetOwnerClientId
            : ResolveOwnerClientId(targetObject);
        float revealDuration = Mathf.Max(0.05f, duration);
        float clampedIntensity = Mathf.Clamp01(normalizedIntensity);

        HitRevealObserverRegistry.RevealToTeam(targetObject, attackerTeamMask, revealDuration + OBSERVER_GRACE_DURATION);

        foreach (NetworkConnection recipient in InstanceFinder.ServerManager.Clients.Values)
        {
            if (!ShouldSendToRecipient(recipient, attackerTeamMask))
            {
                continue;
            }

            if (!TryGetRecipientCombat(recipient, out PlayerCombat recipientCombat))
            {
                continue;
            }

            recipientCombat.SendHitRevealFeedback(
                recipient,
                targetObject.ObjectId,
                indicatorPosition,
                damage,
                indicatorType,
                targetId,
                revealDuration,
                showDamageIndicator: true,
                isCritical,
                isShieldBreak,
                isKill,
                resolvedAttackerClientId,
                resolvedTargetOwnerClientId,
                clampedIntensity,
                reactionFlags);
        }
    }

    #endregion

    #region Helper Methods

    private static bool ShouldSendToRecipient(NetworkConnection recipient, int attackerTeamMask)
    {
        if (recipient == null)
        {
            return false;
        }

        int recipientTeamMask = VisionTeamUtility.NormalizeTeamMask(VisionTeamUtility.GetTeamMaskForConnection(recipient));
        return (recipientTeamMask & attackerTeamMask) != 0;
    }

    private static bool IsFriendlyPlayerTarget(NetworkObject targetObject, int attackerTeamMask)
    {
        NetworkConnection targetOwner = targetObject != null ? targetObject.Owner : null;
        if (targetOwner == null)
        {
            return false;
        }

        int targetTeamMask = VisionTeamUtility.NormalizeTeamMask(VisionTeamUtility.GetTeamMaskForConnection(targetOwner));
        return (targetTeamMask & attackerTeamMask) != 0;
    }

    private static bool TryGetRecipientCombat(NetworkConnection recipient, out PlayerCombat recipientCombat)
    {
        recipientCombat = null;

        NetworkObject playerObject = recipient?.FirstObject;
        if (playerObject == null)
        {
            return false;
        }

        return playerObject.TryGetComponent(out recipientCombat);
    }

    private static int ResolveTargetId(NetworkObject targetObject, GameObject targetRoot)
    {
        if (targetObject != null && targetObject.ObjectId != NetworkObject.UNSET_OBJECTID_VALUE)
        {
            return targetObject.ObjectId;
        }

        return targetRoot != null ? targetRoot.GetInstanceID() : 0;
    }

    private static int ResolveOwnerClientId(NetworkObject targetObject)
    {
        NetworkConnection owner = targetObject != null ? targetObject.Owner : null;
        return owner != null ? owner.ClientId : -1;
    }

    #endregion
}
