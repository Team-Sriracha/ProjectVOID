using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

/// <summary>
/// 몹 애니메이션 관리
/// Counter + Trigger 패턴으로 네트워크 동기화
/// </summary>
public class MobAnimationController : NetworkBehaviour
{
    #region Constants

    private static readonly int HASH_IS_MOVING = Animator.StringToHash("isMoving");
    private static readonly int HASH_ATTACK = Animator.StringToHash("Attack");
    private static readonly int HASH_ATTACK_TYPE = Animator.StringToHash("AttackType");
    private static readonly int HASH_HIT = Animator.StringToHash("Hit");
    private static readonly int HASH_DIE = Animator.StringToHash("Die");
    private static readonly int HASH_ALERT = Animator.StringToHash("Alert");
    private static readonly int HASH_TRIGGER_ANTI_GRAVITY = Animator.StringToHash("TriggerAntiGravity");
    private static readonly int HASH_TRIGGER_STUN = Animator.StringToHash("TriggerStun");
    private const string HIT_LAYER_NAME = "HitLayer";
    private const byte ACTION_NONE = 0;
    private const byte ACTION_ATTACK = 1;
    private const byte ACTION_HIT = 2;
    private const byte ACTION_DIE = 3;
    private const byte ACTION_ALERT = 4;

    private static readonly string[] s_attackStateCandidates0 =
    {
        "Armature_Attack",
        "EnemyDrone_Attack",
        "BrokenMachine_Attack_01",
        "Attack01",
        "Attack",
        "Attack02ST"
    };

    private static readonly string[] s_attackStateCandidates1 =
    {
        "BrokenMachine_Attack_02",
        "Attack02",
        "Attack02ST",
        "Attack02RPT",
        "Attack"
    };

    private static readonly string[] s_attackStateCandidates2 =
    {
        "Attack03",
        "Attack",
        "Armature_Attack",
        "EnemyDrone_Attack"
    };

    private static readonly string[] s_hitStateCandidates =
    {
        "Armature_Hit",
        "EnemyDrone_Hit",
        "BrokenMachine_Hit",
        "GetHit",
        "Hit"
    };

    private static readonly string[] s_dieStateCandidates =
    {
        "Armature_Dead",
        "EnemyDrone_Dead",
        "BrokenMachine_Dead",
        "Die",
        "Dead"
    };

    private static readonly string[] s_alertStateCandidates =
    {
        "Armature_Alert",
        "EnemyDrone_Alert",
        "BrokenMachine_Alert",
        "SenseSomethingST",
        "Alert"
    };

    private static readonly string[] s_idleStateCandidates =
    {
        "BrokenMachine_Idle",
        "EnemyDrone_Idle",
        "Armature_Idle",
        "IdleNormal",
        "IdleBattle",
        "Idle"
    };

    #endregion

    #region Serialized Fields

    [Header("애니메이터")]
    [Tooltip("몹의 Animator 컴포넌트")]
    [SerializeField] private Animator _animator;

    [Header("애니메이션 복원")]
    [SerializeField] private float _attackAnimationDuration = 1f;
    [SerializeField] private float _hitAnimationDuration = 0.35f;
    [SerializeField] private float _dieAnimationDuration = 5f;
    [SerializeField] private float _alertAnimationDuration = 1.5f;

    #endregion

    #region SyncVars

    public readonly SyncVar<bool> IsMoving = new();
    public readonly SyncVar<int> AttackPatternIndex = new();
    public readonly SyncVar<int> AttackCounter = new();
    public readonly SyncVar<int> HitCounter = new();
    public readonly SyncVar<int> DieCounter = new();
    public readonly SyncVar<int> AlertCounter = new();
    public readonly SyncVar<int> ResetCounter = new();
    public readonly SyncVar<byte> ActiveAction = new();
    public readonly SyncVar<uint> ActiveActionStartTick = new();
    public readonly SyncVar<float> ActiveActionDuration = new();

    #endregion

    #region Fishnet Lifecycle

    private MobCombat _mobCombat;
    private MobAI _mobAI;
    private StatusEffectController _statusEffectController;
    private bool _hasMoveBoolParameter;
    private bool _hasAttackTypeParameter;
    private bool _hasAntiGravityTriggerParameter;
    private bool _hasStunTriggerParameter;
    private int _hitLayerIndex = -1;
    private Vector3 _defaultAnimatorLocalPosition;
    private bool _hasCachedAnimatorLocalPosition;
    private int _lastHandledAttackCounter;
    private int _lastHandledHitCounter;
    private int _lastHandledDieCounter;
    private int _lastHandledAlertCounter;
    private int _lastHandledResetCounter;

    public override void OnStartNetwork()
    {
        base.OnStartNetwork();
        _mobCombat = GetComponent<MobCombat>();
        _mobAI = GetComponent<MobAI>();
        _statusEffectController = GetComponent<StatusEffectController>();
        
        if (_animator == null)
        {
            _animator = GetComponentInChildren<Animator>();
        }

        if (_animator == null)
        {
            Debug.LogError($"[MobAnimationController] {gameObject.name}: Animator를 찾을 수 없습니다!");
        }
        else
        {
            CacheAnimatorParameters();
            UpdateHitLayerWeight();
            _defaultAnimatorLocalPosition = _animator.transform.localPosition;
            _hasCachedAnimatorLocalPosition = true;
        }

        // OnChange 이벤트 구독
        AttackPatternIndex.OnChange += OnAttackPatternIndexChanged;
        AttackCounter.OnChange += OnAttackCounterChanged;
        HitCounter.OnChange += OnHitCounterChanged;
        DieCounter.OnChange += OnDieCounterChanged;
        AlertCounter.OnChange += OnAlertCounterChanged;
        ResetCounter.OnChange += OnResetCounterChanged;
    }

    public override void OnStartClient()
    {
        base.OnStartClient();

        CaptureHandledCounters();
        RestoreActiveActionForLateObserver();
    }

    public override void OnStopNetwork()
    {
        base.OnStopNetwork();
        
        // OnChange 이벤트 구독 해제
        AttackPatternIndex.OnChange -= OnAttackPatternIndexChanged;
        AttackCounter.OnChange -= OnAttackCounterChanged;
        HitCounter.OnChange -= OnHitCounterChanged;
        DieCounter.OnChange -= OnDieCounterChanged;
        AlertCounter.OnChange -= OnAlertCounterChanged;
        ResetCounter.OnChange -= OnResetCounterChanged;
    }

    private void Update()
    {
        if (_animator == null) return;

        UpdateAnimatorParameters();
        UpdateHitLayerWeight();
    }

    #endregion

    #region Movement Animation

    public Transform VisualRoot => _animator != null ? _animator.transform : transform;

    public void SetMovement(bool isMoving)
    {
        if (!IsServerInitialized) return;

        IsMoving.Value = isMoving;
    }

    public void SetExternalVerticalOffset(float offset)
    {
        if (_animator == null || !_hasCachedAnimatorLocalPosition)
        {
            return;
        }

        Vector3 nextLocalPosition = _defaultAnimatorLocalPosition;
        nextLocalPosition.y += offset;
        _animator.transform.localPosition = nextLocalPosition;
    }

    public void SetAntiGravityState(bool isActive)
    {
        if (_animator == null || !isActive || !_hasAntiGravityTriggerParameter)
        {
            return;
        }

        ResetInterruptibleActionAnimationState();
        _animator.SetTrigger(HASH_TRIGGER_ANTI_GRAVITY);
    }

    public void SetStunState(bool isActive)
    {
        if (_animator == null || !isActive || !_hasStunTriggerParameter)
        {
            return;
        }

        ResetInterruptibleActionAnimationState();
        _animator.SetTrigger(HASH_TRIGGER_STUN);
    }

    #endregion

    #region Combat Animation

    public void PlayAttack(int attackPatternIndex = 0, float attackDuration = 0f)
    {
        if (!IsServerInitialized) return;
        if (ShouldBlockActionAnimation(ACTION_ATTACK)) return;

        AttackPatternIndex.Value = attackPatternIndex;
        SetActiveAction(ACTION_ATTACK, attackDuration > 0f ? attackDuration : _attackAnimationDuration);
        AttackCounter.Value++;
    }

    public void PlayHit()
    {
        if (!IsServerInitialized) return;
        if (ShouldBlockActionAnimation(ACTION_HIT)) return;

        SetActiveAction(ACTION_HIT, _hitAnimationDuration);
        HitCounter.Value++;
    }

    public void PlayDie()
    {
        if (!IsServerInitialized) return;
        SetActiveAction(ACTION_DIE, _dieAnimationDuration);
        DieCounter.Value++;
    }

    public void PlayAlert()
    {
        if (!IsServerInitialized) return;
        if (ShouldBlockActionAnimation(ACTION_ALERT)) return;

        float alertDuration = _mobCombat?.GetMobData()?.AlertDuration ?? _alertAnimationDuration;
        SetActiveAction(ACTION_ALERT, alertDuration);
        AlertCounter.Value++;
    }

    // Animation Event에서 호출
    public void OnMobAttackHit()
    {
        if (!IsServerInitialized) return;
        
        if (_mobAI != null)
        {
            _mobAI.OnAnimationEvent_AttackHit();
        }
    }

    #endregion

    #region OnChange Callbacks

    private void OnAttackPatternIndexChanged(int prev, int next, bool asServer)
    {
        if (_animator == null || !_hasAttackTypeParameter) return;
        _animator.SetInteger(HASH_ATTACK_TYPE, next);
    }

    private void OnAttackCounterChanged(int prev, int next, bool asServer)
    {
        if (_animator == null) return;
        if (ShouldSkipCounterCallback(asServer, next, ref _lastHandledAttackCounter)) return;
        if (ShouldBlockActionAnimation(ACTION_ATTACK)) return;

        if (_hasAttackTypeParameter)
        {
            _animator.SetInteger(HASH_ATTACK_TYPE, AttackPatternIndex.Value);
        }

        bool isHostClientCallback = !asServer && IsServerInitialized;
        if (!isHostClientCallback)
        {
            _animator.SetTrigger(HASH_ATTACK);
        }

        if (!asServer)
        {
            SpawnAttackEffect();
            AudioManager.Instance?.PlayAttachedOneShot(_mobCombat?.GetMobData()?.AttackAudioCue, transform, Vector3.up);
        }
    }

    private void OnHitCounterChanged(int prev, int next, bool asServer)
    {
        if (_animator == null) return;
        if (ShouldSkipCounterCallback(asServer, next, ref _lastHandledHitCounter)) return;
        if (ShouldBlockActionAnimation(ACTION_HIT)) return;

        _animator.SetTrigger(HASH_HIT);
    }

    private void OnDieCounterChanged(int prev, int next, bool asServer)
    {
        if (_animator == null) return;
        if (ShouldSkipCounterCallback(asServer, next, ref _lastHandledDieCounter)) return;
        // Hit 트리거 리셋 후 Die 재생 (Hit 중에도 Die가 우선)
        _animator.ResetTrigger(HASH_HIT);
        _animator.ResetTrigger(HASH_ATTACK);
        _animator.SetTrigger(HASH_DIE);
    }

    private void OnAlertCounterChanged(int prev, int next, bool asServer)
    {
        if (_animator == null) return;
        if (ShouldSkipCounterCallback(asServer, next, ref _lastHandledAlertCounter)) return;
        if (ShouldBlockActionAnimation(ACTION_ALERT)) return;

        _animator.SetTrigger(HASH_ALERT);

        if (!asServer)
        {
            AudioManager.Instance?.PlayAttachedOneShot(_mobCombat?.GetMobData()?.AlertAudioCue, transform, Vector3.up);
        }
    }

    private void OnResetCounterChanged(int prev, int next, bool asServer)
    {
        if (_animator == null) return;
        if (ShouldSkipCounterCallback(asServer, next, ref _lastHandledResetCounter)) return;

        // 서버 콜백에서 이미 리셋했으므로 Host의 클라이언트 콜백은 중복 실행하지 않습니다.
        if (!asServer && IsServerInitialized)
        {
            return;
        }

        ResetAnimatorLocal();
    }

    #endregion

    #region Helper Methods

    private void SetActiveAction(byte action, float duration)
    {
        if (!IsServerInitialized)
        {
            return;
        }

        ActiveAction.Value = action;
        ActiveActionStartTick.Value = TimeManager != null ? TimeManager.Tick : 0u;
        ActiveActionDuration.Value = Mathf.Max(duration, 0.01f);
    }

    private void CaptureHandledCounters()
    {
        _lastHandledAttackCounter = AttackCounter.Value;
        _lastHandledHitCounter = HitCounter.Value;
        _lastHandledDieCounter = DieCounter.Value;
        _lastHandledAlertCounter = AlertCounter.Value;
        _lastHandledResetCounter = ResetCounter.Value;
    }

    private bool ShouldHandleCounter(int next, ref int lastHandledCounter)
    {
        if (next <= lastHandledCounter)
        {
            return false;
        }

        lastHandledCounter = next;
        return true;
    }

    private bool ShouldSkipCounterCallback(bool asServer, int next, ref int lastHandledCounter)
    {
        if (asServer && IsServerInitialized)
        {
            return false;
        }

        return !ShouldHandleCounter(next, ref lastHandledCounter);
    }

    private void RestoreActiveActionForLateObserver()
    {
        if (_animator == null || !IsClientInitialized)
        {
            return;
        }

        byte action = ActiveAction.Value;
        if (action == ACTION_NONE)
        {
            return;
        }

        if (ShouldBlockActionAnimation(action))
        {
            return;
        }

        float duration = Mathf.Max(ActiveActionDuration.Value, 0.01f);
        float elapsed = GetElapsedFromStartTick(ActiveActionStartTick.Value);
        bool isTerminalAction = action == ACTION_DIE;
        if (!isTerminalAction && elapsed >= duration)
        {
            return;
        }

        float normalizedTime = Mathf.Clamp01(elapsed / duration);

        switch (action)
        {
            case ACTION_ATTACK:
                RestoreAttack(normalizedTime);
                break;
            case ACTION_HIT:
                TryPlayStateAnyLayer(normalizedTime, s_hitStateCandidates);
                break;
            case ACTION_DIE:
                RestoreDie(normalizedTime);
                break;
            case ACTION_ALERT:
                TryPlayStateAnyLayer(normalizedTime, s_alertStateCandidates);
                break;
        }
    }

    private float GetElapsedFromStartTick(uint startTick)
    {
        if (TimeManager == null || startTick == 0u)
        {
            return 0f;
        }

        uint localStartTick = TimeManager.TickToLocalTick(startTick);
        uint currentLocalTick = TimeManager.LocalTick;
        if (currentLocalTick <= localStartTick)
        {
            return 0f;
        }

        return (currentLocalTick - localStartTick) * (float)TimeManager.TickDelta;
    }

    private void RestoreAttack(float normalizedTime)
    {
        if (_hasAttackTypeParameter)
        {
            _animator.SetInteger(HASH_ATTACK_TYPE, AttackPatternIndex.Value);
        }

        TryPlayStateAnyLayer(normalizedTime, GetAttackStateCandidates(AttackPatternIndex.Value));
    }

    private void RestoreDie(float normalizedTime)
    {
        _animator.ResetTrigger(HASH_HIT);
        _animator.ResetTrigger(HASH_ATTACK);
        TryPlayStateAnyLayer(normalizedTime, s_dieStateCandidates);
    }

    private string[] GetAttackStateCandidates(int attackPatternIndex)
    {
        return attackPatternIndex switch
        {
            1 => s_attackStateCandidates1,
            2 => s_attackStateCandidates2,
            _ => s_attackStateCandidates0
        };
    }

    private bool TryPlayStateAnyLayer(float normalizedTime, string[] stateNames)
    {
        if (_animator == null)
        {
            return false;
        }

        for (int layerIndex = 0; layerIndex < _animator.layerCount; layerIndex++)
        {
            if (TryPlayStateOnLayer(layerIndex, normalizedTime, stateNames))
            {
                return true;
            }
        }

        return false;
    }

    private bool TryPlayStateOnLayer(int layerIndex, float normalizedTime, string[] stateNames)
    {
        if (_animator == null || layerIndex < 0 || layerIndex >= _animator.layerCount)
        {
            return false;
        }

        for (int i = 0; i < stateNames.Length; i++)
        {
            if (TryGetStateHash(layerIndex, stateNames[i], out int stateHash))
            {
                _animator.Play(stateHash, layerIndex, Mathf.Clamp01(normalizedTime));
                _animator.Update(0f);
                return true;
            }
        }

        return false;
    }

    private bool TryGetStateHash(int layerIndex, string stateName, out int stateHash)
    {
        string layerName = _animator.GetLayerName(layerIndex);
        stateHash = Animator.StringToHash($"{layerName}.{stateName}");
        if (_animator.HasState(layerIndex, stateHash))
        {
            return true;
        }

        stateHash = Animator.StringToHash(stateName);
        return _animator.HasState(layerIndex, stateHash);
    }

    private bool ShouldSuppressHitDuringAttack()
    {
        // 공격 판정이 애니메이션 이벤트에 묶여 있으므로,
        // Attack 상태에서는 Hit가 공격 애니메이션을 끊지 않도록 차단합니다.
        return _mobAI != null && _mobAI.CurrentState == MonsterState.Attack;
    }

    private bool ShouldBlockActionAnimation(byte action)
    {
        if (action == ACTION_DIE)
        {
            return false;
        }

        if (IsStatusAnimationLockActive())
        {
            return true;
        }

        if (action == ACTION_HIT && ShouldSuppressHitDuringAttack())
        {
            return true;
        }

        return false;
    }

    private bool IsStatusAnimationLockActive()
    {
        if (_mobAI != null && _mobAI.IsHardCrowdControlActive)
        {
            return true;
        }

        return _statusEffectController != null && _statusEffectController.BlocksWeaponActions();
    }

    private void ResetInterruptibleActionAnimationState()
    {
        _animator.ResetTrigger(HASH_ATTACK);
        _animator.ResetTrigger(HASH_HIT);
        _animator.ResetTrigger(HASH_ALERT);

        if (IsServerInitialized && ActiveAction.Value != ACTION_DIE)
        {
            ActiveAction.Value = ACTION_NONE;
            ActiveActionStartTick.Value = 0u;
            ActiveActionDuration.Value = 0f;
        }
    }

    private void UpdateAnimatorParameters()
    {
        if (_hasMoveBoolParameter)
        {
            _animator.SetBool(HASH_IS_MOVING, IsMoving.Value);
        }

        if (_hasAttackTypeParameter)
        {
            _animator.SetInteger(HASH_ATTACK_TYPE, AttackPatternIndex.Value);
        }
    }

    private void SpawnAttackEffect()
    {
        MobData mobData = _mobCombat?.GetMobData();
        if (mobData == null || mobData.AttackEffectPrefab == null)
        {
            return;
        }

        Transform effectAnchor = GetAttackEffectAnchor();
        GameObject effectInstance = Instantiate(
            mobData.AttackEffectPrefab,
            effectAnchor.position,
            effectAnchor.rotation,
            effectAnchor);

        Destroy(effectInstance, mobData.AttackEffectDuration);
    }

    private Transform GetAttackEffectAnchor()
    {
        return _mobCombat != null ? _mobCombat.AttackEffectPoint : transform;
    }

    public void ResetAnimator()
    {
        if (IsServerInitialized)
        {
            IsMoving.Value = false;
            AttackPatternIndex.Value = 0;
            ActiveAction.Value = ACTION_NONE;
            ActiveActionStartTick.Value = 0u;
            ActiveActionDuration.Value = 0f;
            ResetCounter.Value++;
        }
    }

    private void ResetAnimatorLocal()
    {
        if (_animator == null)
        {
            return;
        }

        _animator.Rebind();

        if (_hasCachedAnimatorLocalPosition)
        {
            _animator.transform.localPosition = _defaultAnimatorLocalPosition;
        }

        ResetAnimatorParametersToDefault();
        TryPlayStateOnLayer(0, 0f, s_idleStateCandidates);
        _animator.Update(0f);
        UpdateHitLayerWeight();
    }

    private void ResetAnimatorParametersToDefault()
    {
        _animator.ResetTrigger(HASH_ATTACK);
        _animator.ResetTrigger(HASH_HIT);
        _animator.ResetTrigger(HASH_DIE);
        _animator.ResetTrigger(HASH_ALERT);

        if (_hasAntiGravityTriggerParameter)
        {
            _animator.ResetTrigger(HASH_TRIGGER_ANTI_GRAVITY);
        }

        if (_hasStunTriggerParameter)
        {
            _animator.ResetTrigger(HASH_TRIGGER_STUN);
        }

        if (_hasMoveBoolParameter)
        {
            _animator.SetBool(HASH_IS_MOVING, false);
        }

        if (_hasAttackTypeParameter)
        {
            _animator.SetInteger(HASH_ATTACK_TYPE, 0);
        }
    }

    private void CacheAnimatorParameters()
    {
        _hasMoveBoolParameter = false;
        _hasAttackTypeParameter = false;
        _hasAntiGravityTriggerParameter = false;
        _hasStunTriggerParameter = false;
        _hitLayerIndex = -1;

        if (_animator == null)
        {
            return;
        }

        AnimatorControllerParameter[] parameters = _animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            int parameterHash = parameters[i].nameHash;
            if (parameterHash == HASH_IS_MOVING)
            {
                _hasMoveBoolParameter = true;
            }
            else if (parameterHash == HASH_ATTACK_TYPE)
            {
                _hasAttackTypeParameter = true;
            }
            else if (parameterHash == HASH_TRIGGER_ANTI_GRAVITY)
            {
                _hasAntiGravityTriggerParameter = true;
            }
            else if (parameterHash == HASH_TRIGGER_STUN)
            {
                _hasStunTriggerParameter = true;
            }
        }

        for (int i = 0; i < _animator.layerCount; i++)
        {
            if (_animator.GetLayerName(i) == HIT_LAYER_NAME)
            {
                _hitLayerIndex = i;
                break;
            }
        }
    }

    private void UpdateHitLayerWeight()
    {
        if (_animator == null || _hitLayerIndex < 0)
        {
            return;
        }

        float layerWeight = ShouldEnableHitLayer() ? 1f : 0f;
        _animator.SetLayerWeight(_hitLayerIndex, layerWeight);
    }

    private bool ShouldEnableHitLayer()
    {
        if (_hitLayerIndex < 0)
        {
            return false;
        }

        if (_animator.IsInTransition(_hitLayerIndex))
        {
            if (_animator.GetCurrentAnimatorClipInfoCount(_hitLayerIndex) > 0)
            {
                return true;
            }

            if (_animator.GetNextAnimatorClipInfoCount(_hitLayerIndex) > 0)
            {
                return true;
            }
        }

        return _animator.GetCurrentAnimatorClipInfoCount(_hitLayerIndex) > 0;
    }

    #endregion
}
