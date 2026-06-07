using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 대상 기준 상태이상 VFX를 관리합니다.
/// 실제 상태 로직은 대상 컨트롤러(PlayerController/MobAI)가 담당하고,
/// 이 컴포넌트는 상태별 지속 VFX만 책임집니다.
/// </summary>
[DisallowMultipleComponent]
public class StatusEffectController : MonoBehaviour
{
    [Serializable]
    private struct StatusEffectVfxEntry
    {
        public StatusEffectType Type;
        public GameObject VfxPrefab;
        public Vector3 LocalOffset;
        public Vector3 LocalScale;
    }

    private struct ActiveStatusEffectState
    {
        public float EndTime;
        public float Magnitude;
    }

    #region Serialized Fields

    [Header("상태이상 VFX")]
    [SerializeField] private Transform _vfxAnchor;
    [SerializeField] private StatusEffectVfxEntry[] _vfxEntries;

    #endregion

    #region Private Fields

    private readonly Dictionary<StatusEffectType, GameObject> _activeInstances = new();
    private readonly Dictionary<StatusEffectType, StatusEffectVfxEntry> _entryLookup = new();
    private readonly Dictionary<StatusEffectType, ActiveStatusEffectState> _activeStates = new();
    private readonly Dictionary<StatusEffectType, float> _nextApplyAllowedTimes = new();
    private readonly List<StatusEffectType> _expiredTypes = new();
    private PlayerAnimationController _playerAnimationController;
    private MobAnimationController _mobAnimationController;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        _playerAnimationController = GetComponent<PlayerAnimationController>();
        _mobAnimationController = GetComponent<MobAnimationController>();

        _entryLookup.Clear();
        if (_vfxEntries == null)
        {
            return;
        }

        for (int i = 0; i < _vfxEntries.Length; i++)
        {
            StatusEffectVfxEntry entry = _vfxEntries[i];
            if (entry.Type == StatusEffectType.None || entry.VfxPrefab == null)
            {
                continue;
            }

            _entryLookup[entry.Type] = entry;
        }
    }

    private void OnDisable()
    {
        ClearAllEffects();
        _activeStates.Clear();
        _nextApplyAllowedTimes.Clear();
    }

    private void Update()
    {
        if (_activeStates.Count == 0)
        {
            return;
        }

        _expiredTypes.Clear();

        foreach (KeyValuePair<StatusEffectType, ActiveStatusEffectState> pair in _activeStates)
        {
            if (Time.time >= pair.Value.EndTime)
            {
                _expiredTypes.Add(pair.Key);
            }
        }

        for (int i = 0; i < _expiredTypes.Count; i++)
        {
            ClearStatusEffect(_expiredTypes[i]);
        }
    }

    #endregion

    #region Public Methods

    public bool HasStatusEffectVisual(StatusEffectType type)
    {
        return _activeInstances.ContainsKey(type);
    }

    public void SetStatusActive(StatusEffectType type, bool isActive)
    {
        if (type == StatusEffectType.None)
        {
            return;
        }

        if (isActive)
        {
            EnsureEffect(type);
        }
        else
        {
            RemoveEffect(type);
        }
    }

    public void ApplyStatusEffect(StatusEffectType type, float duration, float magnitude)
    {
        if (type == StatusEffectType.None)
        {
            return;
        }

        float safeDuration = Mathf.Max(duration, 0.05f);
        float safeMagnitude = Mathf.Max(magnitude, 0f);
        float nextEndTime = Time.time + safeDuration;

        if (_activeStates.TryGetValue(type, out ActiveStatusEffectState currentState))
        {
            currentState.EndTime = Mathf.Max(currentState.EndTime, nextEndTime);
            currentState.Magnitude = Mathf.Max(currentState.Magnitude, safeMagnitude);
            _activeStates[type] = currentState;
        }
        else
        {
            _activeStates[type] = new ActiveStatusEffectState
            {
                EndTime = nextEndTime,
                Magnitude = safeMagnitude
            };
        }

        SetStatusActive(type, true);
    }

    /// <summary>
    /// 지정한 상태이상을 대상에게 다시 적용할 수 있는지 확인하고, 가능하면 재적용 제한 시간을 시작합니다.
    /// </summary>
    /// <param name="type">확인할 상태이상 타입입니다.</param>
    /// <param name="reapplyCooldown">재적용 제한 시간입니다.</param>
    /// <returns>상태이상을 적용할 수 있으면 true, 아직 재적용 제한 중이면 false를 반환합니다.</returns>
    public bool TryBeginStatusEffectReapplyCooldown(StatusEffectType type, float reapplyCooldown)
    {
        if (type == StatusEffectType.None)
        {
            return false;
        }

        float safeCooldown = Mathf.Max(reapplyCooldown, 0f);
        if (safeCooldown <= 0f)
        {
            return true;
        }

        if (_nextApplyAllowedTimes.TryGetValue(type, out float nextAllowedTime) &&
            Time.time < nextAllowedTime)
        {
            return false;
        }

        _nextApplyAllowedTimes[type] = Time.time + safeCooldown;
        return true;
    }

    /// <summary>
    /// 지정한 상태이상을 다시 적용할 수 있기까지 남은 시간을 반환합니다.
    /// </summary>
    /// <param name="type">확인할 상태이상 타입입니다.</param>
    /// <returns>재적용 제한이 남아 있으면 남은 시간, 없으면 0을 반환합니다.</returns>
    public float GetStatusEffectReapplyRemainingDuration(StatusEffectType type)
    {
        if (type == StatusEffectType.None)
        {
            return 0f;
        }

        if (_nextApplyAllowedTimes.TryGetValue(type, out float nextAllowedTime))
        {
            return Mathf.Max(nextAllowedTime - Time.time, 0f);
        }

        return 0f;
    }

    public void ClearStatusEffect(StatusEffectType type)
    {
        if (type == StatusEffectType.None)
        {
            return;
        }

        _activeStates.Remove(type);
        SetStatusActive(type, false);
    }

    public bool IsStatusEffectActive(StatusEffectType type)
    {
        if (type == StatusEffectType.None)
        {
            return false;
        }

        if (_activeStates.TryGetValue(type, out ActiveStatusEffectState state))
        {
            return Time.time < state.EndTime;
        }

        return HasStatusEffectVisual(type);
    }

    public float GetStatusMagnitude(StatusEffectType type)
    {
        if (type == StatusEffectType.None)
        {
            return 0f;
        }

        if (_activeStates.TryGetValue(type, out ActiveStatusEffectState state) &&
            Time.time < state.EndTime)
        {
            return Mathf.Max(state.Magnitude, 0f);
        }

        return 0f;
    }

    /// <summary>
    /// 지정한 상태이상의 남은 지속 시간을 반환합니다.
    /// </summary>
    /// <param name="type">확인할 상태이상 타입입니다.</param>
    /// <returns>상태이상이 활성 중이면 남은 시간을, 아니면 0을 반환합니다.</returns>
    public float GetStatusRemainingDuration(StatusEffectType type)
    {
        if (type == StatusEffectType.None)
        {
            return 0f;
        }

        if (_activeStates.TryGetValue(type, out ActiveStatusEffectState state))
        {
            return Mathf.Max(state.EndTime - Time.time, 0f);
        }

        return 0f;
    }

    public float GetMovementSpeedMultiplier()
    {
        float slowReduction = GetStatusMagnitude(StatusEffectType.Slow);
        return Mathf.Clamp(1f - slowReduction, 0.05f, 1f);
    }

    /// <summary>
    /// 현재 상태이상이 무기 발사, 재장전, 스킬, 사용 아이템 행동을 막는지 반환합니다.
    /// </summary>
    public bool BlocksWeaponActions()
    {
        return IsStatusEffectActive(StatusEffectType.AntiGravity) ||
               IsStatusEffectActive(StatusEffectType.Stun) ||
               IsStatusEffectActive(StatusEffectType.Freeze);
    }

    #endregion

    #region Private Methods

    private Transform GetResolvedAnchor()
    {
        if (_playerAnimationController != null)
        {
            return PlayerVisualAnchorUtility.Resolve(transform, _vfxAnchor);
        }

        if (_vfxAnchor != null)
        {
            return _vfxAnchor;
        }

        if (_mobAnimationController != null && _mobAnimationController.VisualRoot != null)
        {
            return _mobAnimationController.VisualRoot;
        }

        return transform;
    }

    private void EnsureEffect(StatusEffectType type)
    {
        if (_activeInstances.ContainsKey(type))
        {
            return;
        }

        if (!_entryLookup.TryGetValue(type, out StatusEffectVfxEntry entry) || entry.VfxPrefab == null)
        {
            return;
        }

        Transform anchor = GetResolvedAnchor();
        GameObject effectInstance = Instantiate(
            entry.VfxPrefab,
            anchor.position,
            entry.VfxPrefab.transform.rotation,
            anchor);
        effectInstance.transform.localPosition = entry.LocalOffset;
        effectInstance.transform.localRotation = Quaternion.identity;
        effectInstance.transform.localScale = entry.LocalScale == Vector3.zero ? Vector3.one : entry.LocalScale;

        FOVRevealAgent.Ensure(effectInstance, FOVRevealMode.WholeObjectVisibility);
        _activeInstances[type] = effectInstance;
    }

    private void RemoveEffect(StatusEffectType type)
    {
        if (!_activeInstances.TryGetValue(type, out GameObject effectInstance))
        {
            return;
        }

        if (effectInstance != null)
        {
            Destroy(effectInstance);
        }

        _activeInstances.Remove(type);
    }

    private void ClearAllEffects()
    {
        foreach (KeyValuePair<StatusEffectType, GameObject> pair in _activeInstances)
        {
            if (pair.Value != null)
            {
                Destroy(pair.Value);
            }
        }

        _activeInstances.Clear();
    }

    #endregion
}
