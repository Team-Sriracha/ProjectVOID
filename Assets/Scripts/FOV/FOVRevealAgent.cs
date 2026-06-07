using System.Collections;
using UnityEngine;

/// <summary>
/// 게임플레이 오브젝트가 어떤 FOV reveal 정책을 사용할지 선언하는 런타임 에이전트입니다.
/// 기본 정책은 셰이더 비의존 전체 표시/숨김 방식입니다.
/// </summary>
[DisallowMultipleComponent]
public class FOVRevealAgent : MonoBehaviour
{
    #region Constants

    private const int INITIAL_RENDERER_REFRESH_FRAMES = 4;

    #endregion

    #region Serialized Fields

    [Header("Reveal 정책")]
    [SerializeField] private FOVRevealMode _revealMode = FOVRevealMode.WholeObjectVisibility;

    #endregion

    #region Private Fields

    private Coroutine _initialRefreshCoroutine;
    private bool _isApplied;

    #endregion

    #region Unity Lifecycle

    private void OnEnable()
    {
        ApplyRevealPolicy();
    }

    #endregion

    #region Public Methods

    /// <summary>
    /// 현재 reveal 정책을 갱신합니다.
    /// </summary>
    public void Configure(FOVRevealMode revealMode)
    {
        _revealMode = revealMode;
        _isApplied = false;
        ApplyRevealPolicy();
    }

    /// <summary>
    /// reveal 정책을 즉시 다시 적용합니다.
    /// </summary>
    public void RefreshRevealState()
    {
        _isApplied = false;
        ApplyRevealPolicy();
    }

    /// <summary>
    /// 루트 오브젝트에 reveal 에이전트를 보장합니다.
    /// </summary>
    public static FOVRevealAgent Ensure(GameObject root, FOVRevealMode revealMode = FOVRevealMode.WholeObjectVisibility)
    {
        if (root == null)
        {
            return null;
        }

        FOVRevealAgent agent = root.GetComponent<FOVRevealAgent>();
        if (agent == null)
        {
            agent = root.AddComponent<FOVRevealAgent>();
        }

        if (agent._revealMode != revealMode)
        {
            agent.Configure(revealMode);
        }
        else
        {
            agent.ApplyRevealPolicy();
        }

        return agent;
    }

    /// <summary>
    /// 게임 시작 시 이미 스폰되어 있는 주요 동적 오브젝트에 시야 제어를 보장합니다.
    /// </summary>
    public static void EnsureSceneVisionTargets()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        EnsureAll<PlayerController>();
        EnsureAll<MobAI>();
        EnsureAll<TurretAI>();
        EnsureAll<NetworkedItem>();
        EnsureAll<Projectile>();
        EnsureAll<SecurityCameraDeployable>();
        ReleaseAll<LootBox>();
    }

    #endregion

    #region Helper Methods

    private static void EnsureAll<T>() where T : Component
    {
        T[] components = Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < components.Length; i++)
        {
            T component = components[i];
            if (component == null)
            {
                continue;
            }

            Ensure(component.gameObject, FOVRevealMode.WholeObjectVisibility);
        }
    }

    private static void ReleaseAll<T>() where T : Component
    {
        T[] components = Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < components.Length; i++)
        {
            T component = components[i];
            if (component == null)
            {
                continue;
            }

            ReleaseVisionTarget(component.gameObject);
        }
    }

    private static void ReleaseVisionTarget(GameObject root)
    {
        if (root == null)
        {
            return;
        }

        VisionTarget target = root.GetComponent<VisionTarget>();
        if (target != null)
        {
            target.ApplyVisibilityState(VisionVisibilityState.Visible);
            Object.Destroy(target);
        }

        FOVRevealAgent agent = root.GetComponent<FOVRevealAgent>();
        if (agent != null)
        {
            Object.Destroy(agent);
        }
    }

    private void ApplyRevealPolicy()
    {
        if (!Application.isPlaying || _isApplied || !isActiveAndEnabled)
        {
            return;
        }

        switch (_revealMode)
        {
            case FOVRevealMode.None:
                break;
            case FOVRevealMode.WholeObjectVisibility:
                EnsureVisionTarget();
                break;
        }

        _isApplied = true;
    }

    private void EnsureVisionTarget()
    {
        VisionTarget target = GetComponent<VisionTarget>();
        if (target == null)
        {
            target = gameObject.AddComponent<VisionTarget>();
        }

        target.RefreshRenderers();
        target.EvaluateVisibilityImmediately();
        StartInitialRendererRefresh(target);
    }

    private void StartInitialRendererRefresh(VisionTarget target)
    {
        if (target == null || !isActiveAndEnabled)
        {
            return;
        }

        if (_initialRefreshCoroutine != null)
        {
            StopCoroutine(_initialRefreshCoroutine);
        }

        _initialRefreshCoroutine = StartCoroutine(RefreshRenderersForInitialFrames(target));
    }

    private IEnumerator RefreshRenderersForInitialFrames(VisionTarget target)
    {
        for (int i = 0; i < INITIAL_RENDERER_REFRESH_FRAMES; i++)
        {
            yield return null;

            if (target == null)
            {
                _initialRefreshCoroutine = null;
                yield break;
            }

            target.RefreshRenderers();
            target.EvaluateVisibilityImmediately();
        }

        _initialRefreshCoroutine = null;
    }

    #endregion
}
