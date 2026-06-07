using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 전역 시간 배율을 변경하지 않고 Animator만 짧게 정지시키는 로컬 타격 정지 연출입니다.
/// </summary>
public static class CombatHitStop
{
    #region Constants

    private const float BASE_TARGET_STOP_DURATION = 0.035f;
    private const float CRITICAL_STOP_DURATION = 0.055f;
    private const float SHIELD_BREAK_STOP_DURATION = 0.05f;
    private const float KILL_STOP_DURATION = 0.075f;
    private const float ATTACKER_STOP_DURATION = 0.025f;

    #endregion

    #region Private Fields

    private static readonly Dictionary<Animator, Coroutine> s_activeRoutines = new();
    private static readonly Dictionary<Animator, float> s_originalSpeeds = new();
    private static HitStopRunner s_runner;

    #endregion

    #region Public Methods

    /// <summary>
    /// 피격 대상에게 로컬 타격 정지를 적용합니다.
    /// </summary>
    /// <param name="feedbackEvent">피격 피드백 데이터입니다.</param>
    public static void PlayTargetHitStop(CombatHitFeedbackEvent feedbackEvent)
    {
        if (feedbackEvent.TargetRoot == null)
        {
            return;
        }

        float duration = ResolveTargetDuration(feedbackEvent);
        Play(feedbackEvent.TargetRoot, duration);
    }

    /// <summary>
    /// 공격자에게 짧은 로컬 타격 정지를 적용합니다.
    /// </summary>
    /// <param name="attackerRoot">공격자 루트 오브젝트입니다.</param>
    /// <param name="feedbackEvent">피격 피드백 데이터입니다.</param>
    public static void PlayAttackerHitStop(GameObject attackerRoot, CombatHitFeedbackEvent feedbackEvent)
    {
        if (attackerRoot == null)
        {
            return;
        }

        float duration = feedbackEvent.IsKill
            ? Mathf.Max(ATTACKER_STOP_DURATION, CRITICAL_STOP_DURATION)
            : ATTACKER_STOP_DURATION;
        Play(attackerRoot, duration);
    }

    #endregion

    #region Core

    private static void Play(GameObject root, float duration)
    {
        if (root == null || duration <= 0f || Application.isBatchMode)
        {
            return;
        }

        Animator[] animators = root.GetComponentsInChildren<Animator>(true);
        for (int i = 0; i < animators.Length; i++)
        {
            Animator animator = animators[i];
            if (animator == null || !animator.isActiveAndEnabled)
            {
                continue;
            }

            Play(animator, duration);
        }
    }

    private static void Play(Animator animator, float duration)
    {
        EnsureRunner();
        if (s_runner == null)
        {
            return;
        }

        if (!s_originalSpeeds.ContainsKey(animator))
        {
            s_originalSpeeds[animator] = animator.speed;
        }

        if (s_activeRoutines.TryGetValue(animator, out Coroutine routine) && routine != null)
        {
            s_runner.StopCoroutine(routine);
        }

        s_activeRoutines[animator] = s_runner.StartCoroutine(HitStopRoutine(animator, Mathf.Max(duration, 0.01f)));
    }

    private static IEnumerator HitStopRoutine(Animator animator, float duration)
    {
        if (animator == null)
        {
            yield break;
        }

        animator.speed = 0f;
        float endTime = Time.unscaledTime + duration;

        while (animator != null && Time.unscaledTime < endTime)
        {
            yield return null;
        }

        RestoreAnimator(animator);
    }

    private static void RestoreAnimator(Animator animator)
    {
        if (ReferenceEquals(animator, null))
        {
            return;
        }

        if (animator == null)
        {
            s_originalSpeeds.Remove(animator);
            s_activeRoutines.Remove(animator);
            return;
        }

        if (s_originalSpeeds.TryGetValue(animator, out float originalSpeed))
        {
            animator.speed = originalSpeed;
            s_originalSpeeds.Remove(animator);
        }

        s_activeRoutines.Remove(animator);
    }

    #endregion

    #region Helpers

    private static float ResolveTargetDuration(CombatHitFeedbackEvent feedbackEvent)
    {
        if (feedbackEvent.IsKill)
        {
            return KILL_STOP_DURATION;
        }

        if (feedbackEvent.IsShieldBreak)
        {
            return SHIELD_BREAK_STOP_DURATION;
        }

        if (feedbackEvent.IsCritical)
        {
            return CRITICAL_STOP_DURATION;
        }

        return Mathf.Lerp(BASE_TARGET_STOP_DURATION, CRITICAL_STOP_DURATION, feedbackEvent.NormalizedIntensity);
    }

    private static void EnsureRunner()
    {
        if (s_runner != null)
        {
            return;
        }

        GameObject runnerObject = new("CombatHitStopRunner");
        Object.DontDestroyOnLoad(runnerObject);
        s_runner = runnerObject.AddComponent<HitStopRunner>();
    }

    #endregion

    #region Nested Types

    private sealed class HitStopRunner : MonoBehaviour
    {
    }

    #endregion
}
