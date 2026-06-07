using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Connection;
using UnityEngine;

/// <summary>
/// 몹 체력, 피해, 사망, 리스폰 로직 관리
/// IDamageable 구현, 플레이어와 동일한 데미지 처리 방식
/// </summary>
public class MobCombat : NetworkBehaviour, IDamageable
{
    #region Types

    private readonly struct DamageCalculationResult
    {
        public readonly float FinalDamage;
        public readonly bool IsCritical;

        public DamageCalculationResult(float finalDamage, bool isCritical)
        {
            FinalDamage = Mathf.Max(finalDamage, 0f);
            IsCritical = isCritical;
        }
    }

    #endregion

    #region Constants

    private const float MINIMUM_DAMAGE = 1f;
    private const float ARMOR_CONSTANT = 100f;
    private const int INVALID_CLIENT_ID = -1;

    #endregion

    #region Serialized Fields

    [Header("Mob 데이터")]
    [Tooltip("Mob 스탯 데이터")]
    [SerializeField] private MobData _data;

    [Header("이펙트")]
    [Tooltip("공격 이펙트가 발생할 위치. 비어 있으면 몹 루트를 사용합니다.")]
    [SerializeField] private Transform _attackEffectPoint;

    [Header("피격 반응")]
    [SerializeField] private bool _enableHitFlash = true;
    [SerializeField] private Color _hitFlashColor = new(1f, 0.15f, 0.08f, 1f);
    [SerializeField] private Color _criticalHitFlashColor = new(1f, 0.9f, 0.35f, 1f);
    [SerializeField] [Min(0.01f)] private float _hitFlashDuration = 0.14f;
    [SerializeField] [Range(0f, 2f)] private float _hitFlashIntensity = 1.25f;
    [SerializeField] private bool _enableHitKnockback = true;
    [SerializeField] [Min(0f)] private float _minHitKnockbackDistance = 0.15f;
    [SerializeField] [Min(0f)] private float _maxHitKnockbackDistance = 0.45f;
    [SerializeField] [Min(0.01f)] private float _hitKnockbackDuration = 0.18f;
    [SerializeField] private LayerMask _hitKnockbackBlockLayers;

    [Header("리스폰")]
    [Tooltip("사망 후 RespawnTime이 지나면 다시 활성화할지 여부입니다. 터렛처럼 일회성 오브젝트는 false로 설정합니다.")]
    [SerializeField] private bool _enableRespawn = true;

    #endregion

    #region SyncVars

    public readonly SyncVar<float> HP = new();
    public readonly SyncVar<bool> IsDead = new();
    private readonly SyncVar<bool> IsHidden = new();

    // Timer replacements
    private float _dieAnimationEndTime;
    private float _respawnEndTime;

    #endregion

    #region Properties

    public bool IsAlive => HP.Value > 0 && !IsDead.Value;

    /// <summary>
    /// 사망 후 리스폰을 수행하는지 반환합니다.
    /// </summary>
    public bool RespawnEnabled => _enableRespawn;

    public MobData GetMobData() => _data;
    public Transform AttackEffectPoint => _attackEffectPoint != null ? _attackEffectPoint : transform;

    #endregion

    #region Private Fields

    private MobAI _mobAI;
    private MobAnimationController _animationController;
    private Vector3 _spawnPosition;
    private Quaternion _spawnRotation;

    #endregion

    #region Fishnet Lifecycle

    public override void OnStartServer()
    {
        base.OnStartServer();

        _mobAI = GetComponent<MobAI>();
        _animationController = GetComponent<MobAnimationController>();

        _spawnPosition = transform.position;
        _spawnRotation = transform.rotation;

        InitializeStats();



        TimeManager.OnTick += OnTick;
    }

    public override void OnStartClient()
    {
        base.OnStartClient();

        _mobAI = GetComponent<MobAI>();
        _animationController = GetComponent<MobAnimationController>();
        HP.OnChange += OnHpChanged;


        if (MobSpawnManager.Instance != null)
        {
            MobSpawnManager.Instance.RegisterMob(NetworkObject);
        }

        if (IsDead.Value)
        {
            ApplyColliderStateLocal(false);
        }

        if (IsHidden.Value)
        {
            ApplyVisibilityLocal(false);
        }
    }

    public override void OnStopClient()
    {
        base.OnStopClient();
        HP.OnChange -= OnHpChanged;

        if (MobSpawnManager.Instance != null)
        {
            MobSpawnManager.Instance.UnregisterMob(NetworkObject);
        }
    }

    public override void OnStopServer()
    {
        base.OnStopServer();

        if (TimeManager != null)
        {
            TimeManager.OnTick -= OnTick;
        }
    }

    private void OnTick()
    {
        if (!IsServerInitialized) return;
        if (!GameStateGate.CanProcessAI()) return;

        if (IsDead.Value)
        {
            // Phase 1: Die 애니메이션 5초 후 비활성화
            if (!IsHidden.Value && _dieAnimationEndTime > 0 && Time.time >= _dieAnimationEndTime)
            {
                HideMob();
            }
            // Phase 2: RespawnTime 후 스폰 위치에서 활성화
            else if (IsHidden.Value && _respawnEndTime > 0 && Time.time >= _respawnEndTime)
            {
                RespawnMob();
            }
        }
    }

    #endregion

    #region Audio

    private void OnHpChanged(float prev, float next, bool asServer)
    {
        if (asServer || _data == null)
        {
            return;
        }

        if (prev <= 0f && next > 0f)
        {
            return;
        }

        if (next <= 0f && prev > 0f)
        {
            AudioManager.Instance?.PlayAttachedOneShot(_data.DeathAudioCue, transform, Vector3.up);
            return;
        }

        if (next < prev)
        {
            AudioManager.Instance?.PlayAttachedOneShot(_data.HitAudioCue, transform, Vector3.up);
        }
    }

    #endregion

    #region Initialization

    private void InitializeStats()
    {
        if (_data == null)
        {
            Debug.LogError($"[MobCombat] {gameObject.name}: MobData가 설정되지 않았습니다!");
            return;
        }

        HP.Value = _data.MaxHP;
        IsDead.Value = false;
    }

    public void InitializeWithData(MobData data)
    {
        _data = data;

        if (IsServerInitialized)
        {
            InitializeStats();
        }
    }

    /// <summary>
    /// 사망 후 리스폰 여부를 설정합니다.
    /// </summary>
    /// <param name="isEnabled">리스폰을 허용하면 true입니다.</param>
    public void SetRespawnEnabled(bool isEnabled)
    {
        _enableRespawn = isEnabled;
    }

    #endregion

    #region Damage & Death

    /// <inheritdoc />
    public void TakeDamage(
        float damage,
        NetworkConnection attacker,
        Vector3 hitPosition = default,
        DamageReactionData reactionData = default)
    {
        if (!GameStateGate.CanProcessCombat()) return;
        if (!IsAlive) return;

        Vector3 indicatorPos = hitPosition == Vector3.zero
            ? transform.position + Vector3.up * 1f
            : hitPosition;

        // 서버에서 직접 데미지 처리
        if (IsServerInitialized)
        {
            ApplyDamageInternal(damage, attacker, null, indicatorPos, reactionData);
        }
    }

    /// <summary>
    /// 연결 소유자가 없는 서버 권한 봇 공격자의 데미지를 받습니다.
    /// </summary>
    /// <param name="damage">받을 데미지량입니다.</param>
    /// <param name="attacker">공격자 연결입니다.</param>
    /// <param name="attackerCombat">공격자 전투 컴포넌트입니다.</param>
    /// <param name="hitPosition">피격 위치입니다.</param>
    /// <param name="reactionData">데미지와 함께 재생할 피격 반응 수치입니다.</param>
    public void TakeDamage(
        float damage,
        NetworkConnection attacker,
        PlayerCombat attackerCombat,
        Vector3 hitPosition = default,
        DamageReactionData reactionData = default)
    {
        if (!GameStateGate.CanProcessCombat()) return;
        if (!IsAlive) return;

        Vector3 indicatorPos = hitPosition == Vector3.zero
            ? transform.position + Vector3.up * 1f
            : hitPosition;

        if (IsServerInitialized)
        {
            ApplyDamageInternal(damage, attacker, attackerCombat, indicatorPos, reactionData);
        }
    }

    private void ApplyDamageInternal(
        float damage,
        NetworkConnection attacker,
        PlayerCombat attackerCombat,
        Vector3 indicatorPosition,
        DamageReactionData reactionData)
    {
        if (!IsServerInitialized || !IsAlive) return;
        if (!GameStateGate.CanProcessCombat()) return;

        PlayerCombat resolvedAttackerCombat = CombatDamageUtility.ResolveAttackerCombat(attacker, attackerCombat);
        DamageCalculationResult damageResult = CalculateDamageResult(damage, attacker, resolvedAttackerCombat, indicatorPosition);
        float finalDamage = damageResult.FinalDamage;
        HP.Value = Mathf.Max(HP.Value - finalDamage, 0);
        bool isKillConfirmed = HP.Value <= 0f;
        DamageIndicatorType indicatorType = ResolveDamageIndicatorType(damageResult.IsCritical, isKillConfirmed);
        int attackerClientId = ResolveConnectionClientId(attacker);
        float normalizedIntensity = CalculateNormalizedHitIntensity(finalDamage);
        DamageReactionData resolvedReactionData = reactionData.ResolveDefault();
        DamageReactionFlags reactionFlags = resolvedReactionData.ResolvedFlags;
        ApplyHitKnockbackIfNeeded(attacker, indicatorPosition, normalizedIntensity, resolvedReactionData);

        // 공격자 팀이 시야 밖 몹의 실제 모델 실루엣과 피격 숫자를 짧게 확인할 수 있게 합니다.
        HitRevealFeedbackDispatcher.DispatchToAttackerTeam(
            attacker,
            NetworkObject,
            gameObject,
            indicatorPosition,
            finalDamage,
            indicatorType: indicatorType,
            isCritical: damageResult.IsCritical,
            isKill: isKillConfirmed,
            attackerClientId: attackerClientId,
            targetOwnerClientId: INVALID_CLIENT_ID,
            normalizedIntensity: normalizedIntensity,
            reactionFlags: reactionFlags);

        RPC_ShowDamageFeedback(
            indicatorPosition,
            finalDamage,
            indicatorType,
            normalizedIntensity,
            damageResult.IsCritical,
            isKillConfirmed,
            attackerClientId,
            ResolveNetworkObjectId(),
            reactionFlags);
        NotifyAttackerCardHit(attacker, resolvedAttackerCombat, finalDamage, indicatorPosition);

        if (HP.Value > 0)
        {
            if (_mobAI != null)
            {
                _mobAI.OnDamaged(attacker, resolvedAttackerCombat);
            }

            if (_animationController != null)
            {
                _animationController.PlayHit();
            }
        }

        Debug.Log($"[MobCombat] {gameObject.name}이(가) {finalDamage} 데미지를 받음. 남은 HP: {HP.Value}");

        if (isKillConfirmed)
        {
            Die(attacker, resolvedAttackerCombat);
        }
    }

    [ObserversRpc]
    private void RPC_ShowDamageFeedback(
        Vector3 position,
        float damage,
        DamageIndicatorType indicatorType,
        float normalizedIntensity,
        bool isCritical,
        bool isKill,
        int attackerClientId,
        int targetObjectId,
        DamageReactionFlags reactionFlags)
    {
        PlayHitFlashLocal(isCritical, isKill, normalizedIntensity, reactionFlags);

        // 실제 피격 위치(position)에 표시, 타겟 ID는 같은 타겟 데미지 합산용
        int targetId = targetObjectId != NetworkObject.UNSET_OBJECTID_VALUE
            ? targetObjectId
            : gameObject.GetInstanceID();
        DamageIndicatorManager.Instance?.SpawnIndicator(position, damage, indicatorType, isLocalHit: false, targetId: targetId);

        if (!ShouldRaiseObservedHitFeedback(position, attackerClientId))
        {
            return;
        }

        CombatFeedbackBus.RaiseHitFeedback(new CombatHitFeedbackEvent(
            gameObject,
            targetObjectId,
            INVALID_CLIENT_ID,
            attackerClientId,
            position,
            damage,
            indicatorType,
            normalizedIntensity,
            isCritical,
            isShieldBreak: false,
            isKill: isKill));
    }

    private void PlayHitFlashLocal(
        bool isCritical,
        bool isKill,
        float normalizedIntensity,
        DamageReactionFlags reactionFlags)
    {
        if (!_enableHitFlash || !HasDamageReaction(reactionFlags, DamageReactionFlags.HitFlash))
        {
            return;
        }

        Color flashColor = isCritical || isKill ? _criticalHitFlashColor : _hitFlashColor;
        float intensity = _hitFlashIntensity * Mathf.Lerp(0.75f, 1.25f, Mathf.Clamp01(normalizedIntensity));
        HitFlashEffect.Play(gameObject, flashColor, _hitFlashDuration, intensity);
    }

    private void ApplyHitKnockbackIfNeeded(
        NetworkConnection attacker,
        Vector3 hitPosition,
        float normalizedIntensity,
        DamageReactionData reactionData)
    {
        DamageReactionData resolvedReactionData = reactionData.ResolveDefault();
        DamageReactionFlags reactionFlags = resolvedReactionData.ResolvedFlags;

        if (!_enableHitKnockback ||
            !HasDamageReaction(reactionFlags, DamageReactionFlags.Knockback) ||
            !IsServerInitialized ||
            !IsAlive)
        {
            return;
        }

        _mobAI ??= GetComponent<MobAI>();
        if (_mobAI == null)
        {
            return;
        }

        float distance;
        float duration;
        if (!resolvedReactionData.TryGetExplicitKnockback(out distance, out duration))
        {
            float minDistance = Mathf.Max(_minHitKnockbackDistance, 0f);
            float maxDistance = Mathf.Max(_maxHitKnockbackDistance, minDistance);
            distance = Mathf.Lerp(minDistance, maxDistance, Mathf.Clamp01(normalizedIntensity));
            duration = _hitKnockbackDuration;
        }

        if (distance <= 0f || duration <= 0f)
        {
            return;
        }

        Vector3 direction = ResolveHitKnockbackDirection(attacker, hitPosition);
        _mobAI.ApplyHitKnockback(
            direction,
            distance,
            duration,
            ResolveHitKnockbackBlockLayers());
    }

    private Vector3 ResolveHitKnockbackDirection(NetworkConnection attacker, Vector3 hitPosition)
    {
        if (TryResolveAttackerPosition(attacker, out Vector3 attackerPosition))
        {
            Vector3 attackerDirection = transform.position - attackerPosition;
            attackerDirection.y = 0f;
            if (attackerDirection.sqrMagnitude > 0.0001f)
            {
                return attackerDirection.normalized;
            }
        }

        Vector3 hitDirection = transform.position - hitPosition;
        hitDirection.y = 0f;
        if (hitDirection.sqrMagnitude > 0.0001f)
        {
            return hitDirection.normalized;
        }

        Vector3 fallbackDirection = -transform.forward;
        fallbackDirection.y = 0f;
        return fallbackDirection.sqrMagnitude > 0.0001f
            ? fallbackDirection.normalized
            : Vector3.back;
    }

    private static bool TryResolveAttackerPosition(NetworkConnection attacker, out Vector3 position)
    {
        position = default;
        if (attacker == null)
        {
            return false;
        }

        NetworkObject attackerObject = global::NetworkManager.Instance != null
            ? global::NetworkManager.Instance.GetPlayerNetworkObject(attacker)
            : null;
        if (attackerObject == null)
        {
            attackerObject = attacker.FirstObject;
        }

        if (attackerObject == null)
        {
            return false;
        }

        position = attackerObject.transform.position;
        return true;
    }

    private LayerMask ResolveHitKnockbackBlockLayers()
    {
        return _hitKnockbackBlockLayers.value != 0
            ? _hitKnockbackBlockLayers
            : LayerMask.GetMask("Wall", "LootBox", "MapObject");
    }

    private static bool HasDamageReaction(DamageReactionFlags flags, DamageReactionFlags reaction)
    {
        return (flags & reaction) == reaction;
    }

    private DamageCalculationResult CalculateDamageResult(float damage, NetworkConnection attacker, PlayerCombat attackerCombat, Vector3 hitPosition)
    {
        var pipelineData = new DamagePipelineData
        {
            IncomingDamage = damage,
            FinalDamage = damage,
            DamageReduction = 0f,
            Attacker = attacker,
            AttackerCombat = attackerCombat,
            Target = this,
            HitPosition = hitPosition,
            CriticalMultiplier = CardModifierUtility.DEFAULT_CRITICAL_MULTIPLIER
        };

        if (CardModifierUtility.TryGetPlayerCombat(attacker, attackerCombat, out PlayerCombat resolvedAttackerCombat))
        {
            PlayerCardSystem attackerCardSystem = resolvedAttackerCombat.GetComponent<PlayerCardSystem>();
            if (attackerCardSystem != null)
            {
                pipelineData = attackerCardSystem.ProcessOutgoingDamage(pipelineData);
            }
        }

        if (_data == null)
        {
            return new DamageCalculationResult(
                Mathf.Max(MINIMUM_DAMAGE, pipelineData.FinalDamage),
                pipelineData.IsCritical);
        }

        float finalDefense = _data.Defense;
        float damageReduction = 0f;

        if (finalDefense > 0f)
        {
            damageReduction = finalDefense / (finalDefense + ARMOR_CONSTANT);
        }

        pipelineData.IncomingDamage = pipelineData.FinalDamage;
        pipelineData.FinalDamage = pipelineData.IncomingDamage * (1f - damageReduction);
        pipelineData.DamageReduction = damageReduction;
        return new DamageCalculationResult(
            Mathf.Max(MINIMUM_DAMAGE, pipelineData.FinalDamage),
            pipelineData.IsCritical);
    }

    private static DamageIndicatorType ResolveDamageIndicatorType(bool isCritical, bool isKill)
    {
        if (isKill)
        {
            return DamageIndicatorType.Kill;
        }

        return isCritical ? DamageIndicatorType.Critical : DamageIndicatorType.Damage;
    }

    private float CalculateNormalizedHitIntensity(float amount)
    {
        float maxHP = _data != null ? _data.MaxHP : Mathf.Max(amount, MINIMUM_DAMAGE);
        float reference = Mathf.Max(maxHP * 0.25f, MINIMUM_DAMAGE);
        return Mathf.Clamp01(amount / reference);
    }

    private bool ShouldRaiseObservedHitFeedback(Vector3 position, int attackerClientId)
    {
        bool isVisibleLocally = VisionVisibilityQuery.IsPointVisible(position);
        if (CombatFeedbackBus.IsLocalClient(attackerClientId))
        {
            return isVisibleLocally;
        }

        return isVisibleLocally;
    }

    private int ResolveNetworkObjectId()
    {
        return NetworkObject != null ? NetworkObject.ObjectId : NetworkObject.UNSET_OBJECTID_VALUE;
    }

    private static int ResolveConnectionClientId(NetworkConnection connection)
    {
        return connection != null ? connection.ClientId : INVALID_CLIENT_ID;
    }

    private void NotifyAttackerCardHit(NetworkConnection attacker, PlayerCombat attackerCombat, float damageDealt, Vector3 hitPosition)
    {
        if (!CardModifierUtility.TryGetPlayerCombat(attacker, attackerCombat, out PlayerCombat resolvedAttackerCombat))
        {
            return;
        }

        PlayerCardSystem cardSystem = resolvedAttackerCombat.GetComponent<PlayerCardSystem>();
        cardSystem?.NotifyHit(resolvedAttackerCombat, this, damageDealt, hitPosition);
    }

    private void Die(NetworkConnection killer, PlayerCombat killerCombat = null)
    {
        if (!IsServerInitialized) return;

        IsDead.Value = true;
        IsHidden.Value = false;

        if (_animationController != null)
        {
            _animationController.PlayDie();
        }

        if (_mobAI != null)
        {
            _mobAI.SetState(MonsterState.Dead);
        }

        ProcessKillerReward(killer, killerCombat);

        RPC_DisableColliders();

        // 5초 후 비활성화 (Die 애니메이션 시간)
        _dieAnimationEndTime = Time.time + 5f;
        if (_enableRespawn)
        {
            Debug.Log($"[MobCombat] {gameObject.name} 사망. 5초 후 비활성화, 이후 {_data?.RespawnTime ?? 30f}초 후 리스폰.");
        }
        else
        {
            Debug.Log($"[MobCombat] {gameObject.name} 사망. 5초 후 비활성화되며 리스폰하지 않습니다.");
        }
    }

    private void ProcessKillerReward(NetworkConnection killer, PlayerCombat killerCombat)
    {
        PlayerCombat resolvedKillerCombat = CombatDamageUtility.ResolveAttackerCombat(killer, killerCombat);
        if (resolvedKillerCombat == null) return;

        if (_data != null)
        {
            resolvedKillerCombat.AddXP(_data.XPReward);
            Debug.Log($"[MobCombat] Player에게 {_data.XPReward} XP 지급.");
        }

        resolvedKillerCombat.GetComponent<PlayerCardSystem>()?.NotifyKill(resolvedKillerCombat, this);
    }

    [ObserversRpc(RunLocally = true)]
    private void RPC_DisableColliders()
    {
        ApplyColliderStateLocal(false);
    }

    [ObserversRpc(RunLocally = true)]
    private void RPC_EnableColliders()
    {
        ApplyColliderStateLocal(true);
    }

    #endregion

    #region Respawn

    private void HideMob()
    {
        if (!IsServerInitialized) return;

        IsHidden.Value = true;
        _dieAnimationEndTime = 0;

        RPC_SetVisible(false);

        if (!_enableRespawn)
        {
            _respawnEndTime = 0;
            Debug.Log($"[MobCombat] {gameObject.name} 비활성화. 리스폰하지 않습니다.");
            return;
        }

        transform.position = _spawnPosition;
        transform.rotation = _spawnRotation;

        float respawnTime = _data?.RespawnTime ?? 30f;
        _respawnEndTime = Time.time + respawnTime;

        Debug.Log($"[MobCombat] {gameObject.name} 비활성화. {respawnTime}초 후 리스폰.");
    }

    private void RespawnMob()
    {
        if (!IsServerInitialized) return;
        if (!_enableRespawn) return;

        _respawnEndTime = 0;

        if (_data != null)
        {
            HP.Value = _data.MaxHP;
        }

        IsDead.Value = false;
        IsHidden.Value = false;

        RPC_EnableColliders();

        if (_mobAI != null)
        {
            _mobAI.SetState(MonsterState.Idle);
            _mobAI.ResetAI();
        }

        if (_animationController != null)
        {
            _animationController.ResetAnimator();
        }

        RPC_SetVisible(true);

        Debug.Log($"[MobCombat] {gameObject.name} 리스폰 완료.");
    }

    [ObserversRpc]
    private void RPC_SetVisible(bool visible)
    {
        ApplyVisibilityLocal(visible);
    }

    private void ApplyColliderStateLocal(bool isEnabled)
    {
        foreach (Collider col in GetComponentsInChildren<Collider>())
        {
            if (col != null)
            {
                col.enabled = isEnabled;
            }
        }
    }

    private void ApplyVisibilityLocal(bool visible)
    {
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>())
        {
            if (renderer != null)
            {
                renderer.enabled = visible;
            }
        }
    }

    #endregion
}
