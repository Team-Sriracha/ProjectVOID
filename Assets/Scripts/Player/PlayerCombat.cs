using System.Collections;
using DG.Tweening;
using FishNet;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using ProjectVoid.Bots.Runtime;
using ProjectVoid.Practice;
using ProjectVoid.Tutorial;
using UnityEngine;

// FishNet.Managing.NetworkManager와 커스텀 NetworkManager 구분을 위한 alias
using CustomNetworkManager = NetworkManager;

/// <summary>
/// 플레이어 체력, 피해, 사망, 레벨업 로직 관리
/// </summary>
public class PlayerCombat : NetworkBehaviour, IDamageable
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

    private const float DEFAULT_MAX_HP = 100f;
    private const float DEFAULT_MAX_SHIELD = 0f;
    private const float DEFAULT_XP_TO_NEXT_LEVEL = 100f;
    private const float MINIMUM_DAMAGE = 1f;
    private const float CARD_STEALTH_OWNER_ALPHA = 0.55f;
    private const int STARTING_LEVEL = 1;
    private const int INVALID_CLIENT_ID = -1;

    #endregion

    #region Serialized Fields

    [Header("Stats")]
    [SerializeField] private PlayerStats _stats;

    [Header("사운드")]
    [SerializeField] private AudioCue _hitAudioCue;
    [SerializeField] private AudioCue _healAudioCue;
    [SerializeField] private AudioCue _deathAudioCue;
    [SerializeField] private AudioCue _victoryAudioCue;
    [SerializeField] private AudioCue _levelUpAudioCue;
    [SerializeField] private AudioCue _killConfirmAudioCue;

    [Header("레벨업 이펙트")]
    [SerializeField] private GameObject _levelUpEffectPrefab;
    [SerializeField] private float _levelUpEffectDuration = 2f;
    [SerializeField] private Vector3 _levelUpEffectOffset = Vector3.zero;

    [Header("카드 이펙트")]
    [SerializeField] private GameObject _scrapAssemblerEffectPrefab;
    [SerializeField] private float _scrapAssemblerEffectDuration = 1.5f;
    [SerializeField] private Vector3 _scrapAssemblerEffectOffset = Vector3.up;
    [SerializeField] private GameObject _cyberneticRevivalPendingEffectPrefab;
    [SerializeField] private Vector3 _cyberneticRevivalPendingEffectOffset = Vector3.zero;

    [Header("보호막 VFX")]
    [SerializeField] private GameObject _shieldVisualEffectPrefab;
    [SerializeField] private Transform _shieldVisualAnchor;
    [SerializeField] private Vector3 _shieldVisualOffset = new(0f, 1.2f, 0f);
    [SerializeField] private Vector3 _shieldVisualScale = new(2.4f, 2.4f, 2.4f);
    [SerializeField] private Color _fallbackShieldColor = new(0.12f, 0.75f, 1f, 0.22f);
    [SerializeField] [Min(0.01f)] private float _shieldBreakHideDelay = 0.22f;

    [Header("피격 반응")]
    [SerializeField] private bool _enableHitFlash = true;
    [SerializeField] private Color _healthHitFlashColor = new(1f, 0.15f, 0.08f, 1f);
    [SerializeField] private Color _shieldHitFlashColor = new(0.35f, 0.9f, 1f, 1f);
    [SerializeField] private Color _criticalHitFlashColor = new(1f, 0.9f, 0.35f, 1f);
    [SerializeField] [Min(0.01f)] private float _hitFlashDuration = 0.1f;
    [SerializeField] [Range(0f, 2f)] private float _hitFlashIntensity = 1f;
    [SerializeField] private bool _enableHitKnockback = true;
    [SerializeField] [Min(0f)] private float _minHitKnockbackDistance = 0.08f;
    [SerializeField] [Min(0f)] private float _maxHitKnockbackDistance = 0.28f;
    [SerializeField] [Min(0.01f)] private float _hitKnockbackDuration = 0.16f;
    [SerializeField] private LayerMask _hitKnockbackBlockLayers;

    #endregion

    #region Private Fields

    private PlayerAnimationController _animationController;
    private PlayerController _playerController;
    private NetworkedArmor _armorSystem;
    private PlayerInventory _inventory;
    private PlayerCombatStateTracker _combatStateTracker;
    private Coroutine _cardStealthCoroutine;
    private Coroutine _cardRevivalCoroutine;
    private Coroutine _shieldVisualHideCoroutine;
    private GameObject _activeCyberneticRevivalPendingEffect;
    private GameObject _activeShieldVisualEffect;
    private Tween _shieldVisualTween;
    private bool _isShieldVisualSuppressed;
    private bool _isCardStealthActive;

    #endregion

    #region SyncVars

    public readonly SyncVar<float> HP = new();
    public readonly SyncVar<float> Shield = new();
    public readonly SyncVar<int> KillCount = new();
    public readonly SyncVar<int> Level = new();
    public readonly SyncVar<float> CurrentXP = new();
    public readonly SyncVar<bool> InfiniteHealth = new();

    #endregion

    #region Properties

    /// <summary>
    /// 플레이어 생존 여부
    /// </summary>
    public bool IsAlive => HP.Value > 0;

    /// <summary>
    /// 서버 게임플레이 기준 카드 은신 활성 여부를 반환합니다.
    /// </summary>
    public bool IsCardStealthActive => _isCardStealthActive;

    public bool IsInfiniteHealthEnabled => InfiniteHealth.Value;

    /// <summary>
    /// 현재 HP와 보호막을 합친 실질 생존력을 반환합니다.
    /// </summary>
    public float CurrentEffectiveHP => HP.Value + Shield.Value;

    /// <summary>
    /// 최대 HP와 최대 보호막을 합친 최대 실질 생존력을 반환합니다.
    /// </summary>
    public float MaxEffectiveHP => MaxHP + MaxShield;

    /// <summary>
    /// 플레이어 최대 체력(HP) 반환 (카드 보너스 적용)
    /// </summary>
    public float MaxHP
    {
        get
        {
            float baseMaxHP = _stats != null ? _stats.MaxHP : DEFAULT_MAX_HP;

            // PlayerCardSystem이 있으면 고정값 보너스 적용
            var cardSystem = GetComponent<PlayerCardSystem>();
            if (cardSystem != null)
            {
                baseMaxHP += cardSystem.GetHealthBonus();
            }

            return baseMaxHP;
        }
    }

    /// <summary>
    /// 플레이어 최대 보호막을 반환합니다.
    /// </summary>
    public float MaxShield => _stats != null ? _stats.MaxShield : DEFAULT_MAX_SHIELD;

    /// <summary>
    /// 다음 레벨까지 필요한 XP 반환
    /// </summary>
    public float XPToNextLevel => _stats != null ? _stats.GetXPForLevel(Level.Value + 1) : DEFAULT_XP_TO_NEXT_LEVEL;

    #endregion

    #region Fishnet Lifecycle

    public override void OnStartNetwork()
    {
        base.OnStartNetwork();

        _animationController = GetComponent<PlayerAnimationController>();
        _playerController = GetComponent<PlayerController>();
        _armorSystem = GetComponent<NetworkedArmor>();
        _inventory = GetComponent<PlayerInventory>();
        _combatStateTracker = PlayerCombatStateTracker.GetOrAdd(gameObject);
        HP.OnChange += OnHpChanged;
        Shield.OnChange += OnShieldChanged;

        if (IsServerInitialized)
        {
            InitializeStats();
        }
    }

    public override void OnStopNetwork()
    {
        base.OnStopNetwork();
        HP.OnChange -= OnHpChanged;
        Shield.OnChange -= OnShieldChanged;
        ClearCyberneticRevivalPendingEffect();
        ClearShieldVisualEffect();
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        RefreshGroundRingAliveState(HP.Value > 0f);
        RefreshShieldVisualEffect();
    }

    public override void OnStopClient()
    {
        base.OnStopClient();
        ClearShieldVisualEffect();
    }

    #endregion

    #region Audio

    private void OnHpChanged(float prev, float next, bool asServer)
    {
        RefreshGroundRingAliveState(next > 0f);

        if (asServer)
        {
            return;
        }

        if (prev <= 0f && next > 0f)
        {
            return;
        }

        if (next > prev)
        {
            AudioManager.Instance?.PlayAttachedOneShot(_healAudioCue, transform, Vector3.up);
            return;
        }

        if (next <= 0f && prev > 0f)
        {
            AudioManager.Instance?.PlayAttachedOneShot(_deathAudioCue, transform, Vector3.up);
            return;
        }

        if (next < prev)
        {
            AudioManager.Instance?.PlayAttachedOneShot(_hitAudioCue, transform, Vector3.up);
        }
    }

    private void RefreshGroundRingAliveState(bool isAlive)
    {
        GetComponent<PlayerController>()?.SetGroundRingAliveState(isAlive);
    }

    private void OnShieldChanged(float prev, float next, bool asServer)
    {
        if (asServer || Application.isBatchMode)
        {
            return;
        }

        if (next > 0f)
        {
            RefreshShieldVisualEffect();
            return;
        }

        if (prev > 0f)
        {
            ScheduleShieldVisualHide();
            return;
        }

        RefreshShieldVisualEffect();
    }

    #endregion

    #region Initialization

    /// <summary>
    /// 플레이어 초기 스탯 설정
    /// </summary>
    private void InitializeStats()
    {
        RestoreFullHealthWithEmptyShield();
        Level.Value = STARTING_LEVEL;
        CurrentXP.Value = 0f;
    }

    private void RestoreFullHealthWithEmptyShield()
    {
        HP.Value = MaxHP;
        Shield.Value = 0f;
    }

    /// <summary>
    /// 서버 권한 봇/테스트 세션에서 플레이어 전투 상태를 초기값으로 되돌립니다.
    /// </summary>
    public void ResetForPracticeTraining()
    {
        if (!IsServerInitialized)
        {
            return;
        }

        if (TryGetComponent(out PlayerCardSystem cardSystem))
        {
            cardSystem.ResetSession();
        }

        Level.Value = STARTING_LEVEL;
        CurrentXP.Value = 0f;
        InfiniteHealth.Value = false;
        RestoreFullHealthWithEmptyShield();
    }

    #endregion

    #region Damage & Healing

    /// <summary>
    /// 플레이어에게 데미지 적용 (IDamageable 구현)
    /// </summary>
    /// <param name="damage">적용할 피해량입니다.</param>
    /// <param name="attacker">공격자 연결입니다.</param>
    /// <param name="hitPosition">피격 위치 (Vector3.zero면 transform.position 사용)</param>
    /// <param name="reactionData">데미지와 함께 재생할 피격 반응 수치입니다.</param>
    public void TakeDamage(
        float damage,
        NetworkConnection attacker,
        Vector3 hitPosition = default,
        DamageReactionData reactionData = default)
    {
        if (!GameStateGate.CanProcessCombat()) return;
        if (!IsAlive) return;

        // hitPosition이 zero면 대상 중심 사용
        Vector3 indicatorPos = hitPosition == Vector3.zero
            ? transform.position + Vector3.up * 1.5f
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
            ? transform.position + Vector3.up * 1.5f
            : hitPosition;

        if (IsServerInitialized)
        {
            ApplyDamageInternal(damage, attacker, attackerCombat, indicatorPos, reactionData);
        }
    }

    /// <summary>
    /// 플레이어 체력 회복
    /// </summary>
    public void ApplyHeal(float amount)
    {
        if (!GameStateGate.CanProcessCombat()) return;
        if (!IsAlive) return;
        if (IsServerInitialized)
        {
            float prevHP = HP.Value;
            HP.Value = Mathf.Min(HP.Value + amount, MaxHP);

            float healedAmount = HP.Value - prevHP;
            if (healedAmount > 0)
            {
                // 머리 위 1.5f 위치에 표시
                RPC_ShowFloatingText(transform.position + Vector3.up * 1.5f, healedAmount, isHeal: true);
            }
        }
    }

    /// <summary>
    /// 플레이어 보호막을 충전합니다.
    /// </summary>
    /// <param name="amount">충전할 보호막 양입니다.</param>
    public void ApplyShield(float amount)
    {
        ApplyShield(amount, MaxShield);
    }

    /// <summary>
    /// 지정한 보호막 상한을 기준으로 플레이어 보호막을 충전합니다.
    /// </summary>
    /// <param name="amount">충전할 보호막 양입니다.</param>
    /// <param name="maxShieldOverride">이번 충전에 사용할 보호막 상한입니다.</param>
    public void ApplyShield(float amount, float maxShieldOverride)
    {
        if (!GameStateGate.CanProcessCombat()) return;
        if (!IsAlive) return;
        if (!IsServerInitialized) return;

        float targetMaxShield = Mathf.Max(MaxShield, maxShieldOverride, 0f);
        if (targetMaxShield <= 0f)
        {
            return;
        }

        float prevShield = Shield.Value;
        Shield.Value = Mathf.Min(Shield.Value + amount, targetMaxShield);

        float restoredAmount = Shield.Value - prevShield;
        if (restoredAmount > 0f)
        {
            RPC_ShowFloatingTextByType(
                transform.position + Vector3.up * 1.5f,
                restoredAmount,
                DamageIndicatorType.ShieldHeal);
        }
    }

    /// <summary>
    /// 보호막을 무시하고 HP에 직접 피해를 적용합니다.
    /// </summary>
    /// <param name="damage">적용할 피해량입니다.</param>
    /// <param name="attacker">공격자 연결입니다.</param>
    /// <param name="hitPosition">피격 위치입니다.</param>
    /// <param name="applyDefense">방어력 계산 적용 여부입니다.</param>
    /// <param name="reactionData">데미지와 함께 재생할 피격 반응 수치입니다.</param>
    public void TakeDirectHealthDamage(
        float damage,
        NetworkConnection attacker = null,
        Vector3 hitPosition = default,
        bool applyDefense = true,
        DamageReactionData reactionData = default)
    {
        if (!GameStateGate.CanProcessCombat()) return;
        if (!IsAlive) return;

        Vector3 indicatorPos = hitPosition == Vector3.zero
            ? transform.position + Vector3.up * 1.5f
            : hitPosition;

        if (IsServerInitialized)
        {
            DamageReactionData resolvedReactionData = reactionData.IsSpecified
                ? reactionData
                : DamageReactionData.None;
            ApplyHealthDamageInternal(damage, attacker, null, indicatorPos, applyDefense, resolvedReactionData);
        }
    }

    /// <summary>
    /// 보호막을 무시하고 HP에 직접 피해를 적용합니다. 연결 없는 봇 공격자까지 포함합니다.
    /// </summary>
    /// <param name="damage">적용할 피해량입니다.</param>
    /// <param name="attacker">공격자 연결입니다.</param>
    /// <param name="attackerCombat">공격자 전투 컴포넌트입니다.</param>
    /// <param name="hitPosition">피격 위치입니다.</param>
    /// <param name="applyDefense">방어력 계산 적용 여부입니다.</param>
    /// <param name="reactionData">데미지와 함께 재생할 피격 반응 수치입니다.</param>
    public void TakeDirectHealthDamage(
        float damage,
        NetworkConnection attacker,
        PlayerCombat attackerCombat,
        Vector3 hitPosition = default,
        bool applyDefense = true,
        DamageReactionData reactionData = default)
    {
        if (!GameStateGate.CanProcessCombat()) return;
        if (!IsAlive) return;

        Vector3 indicatorPos = hitPosition == Vector3.zero
            ? transform.position + Vector3.up * 1.5f
            : hitPosition;

        if (IsServerInitialized)
        {
            DamageReactionData resolvedReactionData = reactionData.IsSpecified
                ? reactionData
                : DamageReactionData.None;
            ApplyHealthDamageInternal(damage, attacker, attackerCombat, indicatorPos, applyDefense, resolvedReactionData);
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

        if (InfiniteHealth.Value)
        {
            HP.Value = MaxHP;
            Shield.Value = MaxShield;
            return;
        }

        float incomingDamage = Mathf.Max(damage, 0f);
        if (incomingDamage <= 0f)
        {
            return;
        }

        _combatStateTracker?.RecordDamaged();

        float shieldBefore = Shield.Value;
        float shieldDamage = Mathf.Min(shieldBefore, incomingDamage);
        if (shieldDamage > 0f)
        {
            Shield.Value = Mathf.Max(Shield.Value - shieldDamage, 0f);
        }

        float remainingRawDamage = incomingDamage - shieldDamage;
        PlayerCombat resolvedAttackerCombat = CombatDamageUtility.ResolveAttackerCombat(attacker, attackerCombat);
        DamageCalculationResult damageResult = remainingRawDamage > 0f
            ? CalculateDamageResult(remainingRawDamage, attacker, resolvedAttackerCombat, indicatorPosition)
            : new DamageCalculationResult(0f, false);

        float hpDamage = damageResult.FinalDamage;
        if (hpDamage > 0f)
        {
            HP.Value = Mathf.Max(HP.Value - hpDamage, 0f);
        }

        float displayedDamage = shieldDamage + hpDamage;
        if (displayedDamage <= 0f)
        {
            return;
        }

        bool isShieldBreak = shieldBefore > 0f && shieldDamage > 0f && Shield.Value <= 0f;
        bool isKillConfirmed = false;
        if (HP.Value <= 0)
        {
            if (TryHandleCardFatalDamage(attacker, indicatorPosition))
            {
                SendDamageFeedback(attacker, indicatorPosition, displayedDamage, shieldDamage, hpDamage, damageResult.IsCritical, isShieldBreak, false, reactionData);
                NotifyCardDamageEvents(attacker, resolvedAttackerCombat, displayedDamage, indicatorPosition);
                return;
            }

            isKillConfirmed = true;
        }

        SendDamageFeedback(attacker, indicatorPosition, displayedDamage, shieldDamage, hpDamage, damageResult.IsCritical, isShieldBreak, isKillConfirmed, reactionData);
        NotifyCardDamageEvents(attacker, resolvedAttackerCombat, displayedDamage, indicatorPosition);

        if (shieldDamage > 0f && hpDamage <= 0f)
        {
            RPC_PlayHitAudio();
        }

        if (isKillConfirmed)
        {
            Die(attacker, resolvedAttackerCombat);
        }
        else if (_animationController != null)
        {
            PlayHitAnimationIfAvailable();
        }
    }

    private void ApplyHealthDamageInternal(
        float damage,
        NetworkConnection attacker,
        PlayerCombat attackerCombat,
        Vector3 indicatorPosition,
        bool applyDefense,
        DamageReactionData reactionData)
    {
        if (!IsServerInitialized || !IsAlive) return;
        if (!GameStateGate.CanProcessCombat()) return;

        if (InfiniteHealth.Value)
        {
            HP.Value = MaxHP;
            Shield.Value = MaxShield;
            return;
        }

        float incomingDamage = Mathf.Max(damage, 0f);
        if (incomingDamage <= 0f)
        {
            return;
        }

        _combatStateTracker?.RecordDamaged();

        PlayerCombat resolvedAttackerCombat = CombatDamageUtility.ResolveAttackerCombat(attacker, attackerCombat);
        DamageCalculationResult damageResult = applyDefense
            ? CalculateDamageResult(incomingDamage, attacker, resolvedAttackerCombat, indicatorPosition)
            : new DamageCalculationResult(Mathf.Max(MINIMUM_DAMAGE, incomingDamage), false);

        float finalDamage = damageResult.FinalDamage;
        HP.Value = Mathf.Max(HP.Value - finalDamage, 0f);

        bool isKillConfirmed = false;
        if (HP.Value <= 0)
        {
            if (TryHandleCardFatalDamage(attacker, indicatorPosition))
            {
                SendDamageFeedback(attacker, indicatorPosition, finalDamage, 0f, finalDamage, damageResult.IsCritical, false, false, reactionData);
                NotifyCardDamageEvents(attacker, resolvedAttackerCombat, finalDamage, indicatorPosition);
                return;
            }

            isKillConfirmed = true;
        }

        SendDamageFeedback(attacker, indicatorPosition, finalDamage, 0f, finalDamage, damageResult.IsCritical, false, isKillConfirmed, reactionData);
        NotifyCardDamageEvents(attacker, resolvedAttackerCombat, finalDamage, indicatorPosition);

        if (isKillConfirmed)
        {
            Die(attacker, resolvedAttackerCombat);
        }
        else
        {
            PlayHitAnimationIfAvailable();
        }
    }

    private void PlayHitAnimationIfAvailable()
    {
        if (_animationController == null)
        {
            return;
        }

        // IsUsingSkill은 스킬 발동 시점부터 true라 이동 시작 전에도 Hit 중단을 막을 수 있습니다.
        var playerController = GetComponent<PlayerController>();
        var weapon = GetComponent<NetworkedWeapon>();
        bool isSkillActive = (playerController != null && playerController.IsSkillMoving)
                          || (weapon != null && weapon.IsUsingSkill.Value);
        bool isDashActive = playerController != null && playerController.IsDashVisualLocked;

        // 공격/스킬/대시 표현 중에는 Hit가 현재 우선 애니메이션을 끊지 않도록 건너뜁니다.
        bool isAttackActive = weapon != null && weapon.IsAttacking.Value;

        if (!isSkillActive && !isAttackActive && !isDashActive)
        {
            _animationController.PlayHit();
        }
    }

    /// <summary>
    /// 최대 체력 스탯이 변경되었을 때 호출 (PlayerCardSystem 등에서 호출)
    /// </summary>
    public void OnMaxHealthModified(float previousMaxHP)
    {
        if (!IsServerInitialized || !IsAlive) return;

        float currentMaxHP = MaxHP;
        float difference = currentMaxHP - previousMaxHP;

        // 최대 체력이 늘어난 만큼 현재 체력도 회복시켜 줌
        if (difference > 0)
        {
            HP.Value += difference;
            // 최대 체력 증가로 인한 회복도 표시
            RPC_ShowFloatingText(transform.position + Vector3.up * 1.5f, difference, isHeal: true);
        }

        // 현재 체력이 최대 체력을 넘지 않도록 (혹은 줄어들었을 때 깎이도록) 클램핑
        HP.Value = Mathf.Clamp(HP.Value, 0, currentMaxHP);

        if (InfiniteHealth.Value)
        {
            HP.Value = currentMaxHP;
            Shield.Value = MaxShield;
        }
    }

    public void SetInfiniteHealth(bool enabled)
    {
        if (!IsServerInitialized)
        {
            return;
        }

        InfiniteHealth.Value = enabled;

        if (enabled)
        {
            HP.Value = MaxHP;
            Shield.Value = MaxShield;
        }
    }

    [ObserversRpc]
    private void RPC_ShowFloatingText(Vector3 position, float amount, bool isHeal)
    {
        DamageIndicatorType indicatorType = isHeal ? DamageIndicatorType.Heal : DamageIndicatorType.Damage;
        ShowFloatingTextLocal(position, amount, indicatorType);
    }

    [ObserversRpc]
    private void RPC_ShowFloatingTextByType(Vector3 position, float amount, DamageIndicatorType indicatorType)
    {
        ShowFloatingTextLocal(position, amount, indicatorType);
    }

    [ObserversRpc]
    private void RPC_PlayHitAudio()
    {
        AudioManager.Instance?.PlayAttachedOneShot(_hitAudioCue, transform, Vector3.up);
    }

    private void ShowFloatingTextLocal(Vector3 position, float amount, DamageIndicatorType indicatorType)
    {
        // 로컬 플레이어(Owner)가 대상인 경우
        // 데미지: 빨간색(isLocalHit=true), 힐: 초록색(isLocalHit 무관하게 힐 색상)
        bool isLocalTarget = IsOwner;

        // 실제 피격 위치(position)에 표시, 타겟 ID는 같은 타겟 합산용
        int targetId = ResolveLocalIndicatorTargetId();
        DamageIndicatorManager.Instance?.SpawnIndicator(position, amount, indicatorType, isLocalTarget, targetId);
    }

    private void SendDamageFeedback(
        NetworkConnection attacker,
        Vector3 indicatorPosition,
        float displayedDamage,
        float shieldDamage,
        float hpDamage,
        bool isCritical,
        bool isShieldBreak,
        bool isKill,
        DamageReactionData reactionData)
    {
        DamageReactionData resolvedReactionData = reactionData.ResolveDefault();
        DamageReactionFlags reactionFlags = resolvedReactionData.ResolvedFlags;
        DamageIndicatorType indicatorType = ResolveDamageIndicatorType(shieldDamage, hpDamage, isCritical, isShieldBreak, isKill);
        int attackerClientId = ResolveConnectionClientId(attacker);
        int targetOwnerClientId = ResolveOwnerClientId();
        int targetObjectId = ResolveNetworkObjectId();
        float normalizedIntensity = CalculateNormalizedHitIntensity(displayedDamage, MaxEffectiveHP);
        ApplyHitKnockbackIfNeeded(attacker, indicatorPosition, normalizedIntensity, resolvedReactionData);

        HitRevealFeedbackDispatcher.DispatchToAttackerTeam(
            attacker,
            NetworkObject,
            gameObject,
            indicatorPosition,
            displayedDamage,
            indicatorType: indicatorType,
            isCritical: isCritical,
            isShieldBreak: isShieldBreak,
            isKill: isKill,
            attackerClientId: attackerClientId,
            targetOwnerClientId: targetOwnerClientId,
            normalizedIntensity: normalizedIntensity,
            reactionFlags: reactionFlags);

        RPC_ShowDamageFeedback(
            indicatorPosition,
            displayedDamage,
            indicatorType,
            normalizedIntensity,
            isCritical,
            isShieldBreak,
            isKill,
            attackerClientId,
            targetOwnerClientId,
            targetObjectId,
            reactionFlags);
    }

    [ObserversRpc]
    private void RPC_ShowDamageFeedback(
        Vector3 position,
        float amount,
        DamageIndicatorType indicatorType,
        float normalizedIntensity,
        bool isCritical,
        bool isShieldBreak,
        bool isKill,
        int attackerClientId,
        int targetOwnerClientId,
        int targetObjectId,
        DamageReactionFlags reactionFlags)
    {
        PlayHitFlashLocal(indicatorType, normalizedIntensity, reactionFlags);
        ShowFloatingTextLocal(position, amount, indicatorType);
        PlayShieldVisualImpactLocal(normalizedIntensity, isShieldBreak);

        if (!ShouldRaiseObservedHitFeedback(position, attackerClientId, targetOwnerClientId))
        {
            return;
        }

        RaiseHitFeedbackLocal(
            gameObject,
            targetObjectId,
            targetOwnerClientId,
            attackerClientId,
            position,
            amount,
            indicatorType,
            normalizedIntensity,
            isCritical,
            isShieldBreak,
            isKill);
    }

    private bool ShouldRaiseObservedHitFeedback(Vector3 position, int attackerClientId, int targetOwnerClientId)
    {
        if (CombatFeedbackBus.IsLocalClient(targetOwnerClientId))
        {
            return true;
        }

        bool isVisibleLocally = VisionVisibilityQuery.IsPointVisible(position);
        if (CombatFeedbackBus.IsLocalClient(attackerClientId))
        {
            return isVisibleLocally;
        }

        return isVisibleLocally;
    }

    private static void RaiseHitFeedbackLocal(
        GameObject targetRoot,
        int targetObjectId,
        int targetOwnerClientId,
        int attackerClientId,
        Vector3 position,
        float amount,
        DamageIndicatorType indicatorType,
        float normalizedIntensity,
        bool isCritical,
        bool isShieldBreak,
        bool isKill)
    {
        CombatFeedbackBus.RaiseHitFeedback(new CombatHitFeedbackEvent(
            targetRoot,
            targetObjectId,
            targetOwnerClientId,
            attackerClientId,
            position,
            amount,
            indicatorType,
            normalizedIntensity,
            isCritical,
            isShieldBreak,
            isKill));
    }

    private void PlayHitFlashLocal(
        DamageIndicatorType indicatorType,
        float normalizedIntensity,
        DamageReactionFlags reactionFlags)
    {
        if (!_enableHitFlash || !HasDamageReaction(reactionFlags, DamageReactionFlags.HitFlash))
        {
            return;
        }

        Color flashColor = ResolveHitFlashColor(indicatorType);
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

        _playerController ??= GetComponent<PlayerController>();
        if (_playerController == null)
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
        _playerController.ApplyHitKnockback(
            direction,
            distance,
            duration,
            ResolveHitKnockbackBlockLayers());
    }

    private Color ResolveHitFlashColor(DamageIndicatorType indicatorType)
    {
        return indicatorType switch
        {
            DamageIndicatorType.ShieldDamage or DamageIndicatorType.ShieldBreak => _shieldHitFlashColor,
            DamageIndicatorType.Critical or DamageIndicatorType.Kill => _criticalHitFlashColor,
            _ => _healthHitFlashColor
        };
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

    /// <summary>
    /// 이 플레이어를 소유한 클라이언트에게 시야 밖 피격 피드백을 전송합니다.
    /// </summary>
    /// <param name="recipient">피드백을 받을 클라이언트 연결</param>
    /// <param name="targetObjectId">실제로 표시할 피격 대상 NetworkObject ID</param>
    /// <param name="indicatorPosition">데미지 숫자 표시 위치</param>
    /// <param name="damage">표시할 데미지</param>
    /// <param name="indicatorType">데미지 숫자 표시 타입</param>
    /// <param name="targetId">동일 대상 갱신/합산용 식별자</param>
    /// <param name="duration">실루엣 표시 시간</param>
    /// <param name="showDamageIndicator">데미지 숫자 표시 여부</param>
    /// <param name="isCritical">치명타 여부</param>
    /// <param name="isShieldBreak">보호막 파괴 여부</param>
    /// <param name="isKill">처치 여부</param>
    /// <param name="attackerClientId">공격자 클라이언트 ID</param>
    /// <param name="targetOwnerClientId">대상 소유자 클라이언트 ID</param>
    /// <param name="normalizedIntensity">정규화된 타격 강도</param>
    /// <param name="reactionFlags">재생할 피격 반응입니다.</param>
    public void SendHitRevealFeedback(
        NetworkConnection recipient,
        int targetObjectId,
        Vector3 indicatorPosition,
        float damage,
        DamageIndicatorType indicatorType,
        int targetId,
        float duration,
        bool showDamageIndicator,
        bool isCritical,
        bool isShieldBreak,
        bool isKill,
        int attackerClientId,
        int targetOwnerClientId,
        float normalizedIntensity,
        DamageReactionFlags reactionFlags)
    {
        if (!IsServerInitialized || recipient == null)
        {
            return;
        }

        TargetRpc_ShowHitRevealFeedback(
            recipient,
            targetObjectId,
            indicatorPosition,
            damage,
            indicatorType,
            targetId,
            duration,
            showDamageIndicator,
            isCritical,
            isShieldBreak,
            isKill,
            attackerClientId,
            targetOwnerClientId,
            normalizedIntensity,
            reactionFlags);
    }

    [TargetRpc]
    private void TargetRpc_ShowHitRevealFeedback(
        NetworkConnection recipient,
        int targetObjectId,
        Vector3 indicatorPosition,
        float damage,
        DamageIndicatorType indicatorType,
        int targetId,
        float duration,
        bool showDamageIndicator,
        bool isCritical,
        bool isShieldBreak,
        bool isKill,
        int attackerClientId,
        int targetOwnerClientId,
        float normalizedIntensity,
        DamageReactionFlags reactionFlags)
    {
        StartCoroutine(ShowHitRevealFeedbackWhenSpawned(
            targetObjectId,
            indicatorPosition,
            damage,
            indicatorType,
            targetId,
            duration,
            showDamageIndicator,
            isCritical,
            isShieldBreak,
            isKill,
            attackerClientId,
            targetOwnerClientId,
            normalizedIntensity,
            reactionFlags));
    }

    private IEnumerator ShowHitRevealFeedbackWhenSpawned(
        int targetObjectId,
        Vector3 indicatorPosition,
        float damage,
        DamageIndicatorType indicatorType,
        int targetId,
        float duration,
        bool showDamageIndicator,
        bool isCritical,
        bool isShieldBreak,
        bool isKill,
        int attackerClientId,
        int targetOwnerClientId,
        float normalizedIntensity,
        DamageReactionFlags reactionFlags)
    {
        const float spawnWaitTimeout = 0.35f;
        float endTime = Time.unscaledTime + spawnWaitTimeout;
        NetworkObject targetObject = null;

        while (Time.unscaledTime <= endTime)
        {
            if (TryResolveClientNetworkObject(targetObjectId, out targetObject))
            {
                break;
            }

            yield return null;
        }

        if (targetObject == null)
        {
            yield break;
        }

        if (VisionVisibilityQuery.IsPointVisible(indicatorPosition))
        {
            yield break;
        }

        VisionTarget target = targetObject.GetComponentInChildren<VisionTarget>(true);
        if (target == null)
        {
            FOVRevealAgent.Ensure(targetObject.gameObject);
            target = targetObject.GetComponentInChildren<VisionTarget>(true);
        }

        target?.RevealTemporarily(duration);

        if (!showDamageIndicator)
        {
            yield break;
        }

        DamageIndicatorManager.Instance?.SpawnIndicator(
            indicatorPosition,
            damage,
            indicatorType,
            isLocalHit: false,
            targetId: targetId,
            ignoreVisibility: true);

        if (targetObject.TryGetComponent(out PlayerCombat targetCombat))
        {
            targetCombat.PlayShieldVisualImpactLocal(normalizedIntensity, isShieldBreak);
        }

        if (HasDamageReaction(reactionFlags, DamageReactionFlags.HitFlash))
        {
            Color flashColor = isCritical || isKill
                ? _criticalHitFlashColor
                : ResolveHitFlashColor(indicatorType);
            float intensity = _hitFlashIntensity * Mathf.Lerp(0.75f, 1.25f, Mathf.Clamp01(normalizedIntensity));
            HitFlashEffect.Play(targetObject.gameObject, flashColor, _hitFlashDuration, intensity);
        }

        RaiseHitFeedbackLocal(
            targetObject.gameObject,
            targetObjectId,
            targetOwnerClientId,
            attackerClientId,
            indicatorPosition,
            damage,
            indicatorType,
            normalizedIntensity,
            isCritical,
            isShieldBreak,
            isKill);
    }

    private static bool TryResolveClientNetworkObject(int objectId, out NetworkObject targetObject)
    {
        targetObject = null;

        if (objectId == NetworkObject.UNSET_OBJECTID_VALUE)
        {
            return false;
        }

        if (InstanceFinder.ClientManager != null &&
            InstanceFinder.ClientManager.Objects.Spawned.TryGetValue(objectId, out targetObject))
        {
            return targetObject != null;
        }

        if (InstanceFinder.ServerManager != null &&
            InstanceFinder.ServerManager.Objects.Spawned.TryGetValue(objectId, out targetObject))
        {
            return targetObject != null;
        }

        return false;
    }

    private int ResolveLocalIndicatorTargetId()
    {
        int networkObjectId = ResolveNetworkObjectId();
        return networkObjectId != NetworkObject.UNSET_OBJECTID_VALUE
            ? networkObjectId
            : gameObject.GetInstanceID();
    }

    private int ResolveNetworkObjectId()
    {
        return NetworkObject != null ? NetworkObject.ObjectId : NetworkObject.UNSET_OBJECTID_VALUE;
    }

    private int ResolveOwnerClientId()
    {
        return Owner != null ? Owner.ClientId : INVALID_CLIENT_ID;
    }

    private static int ResolveConnectionClientId(NetworkConnection connection)
    {
        return connection != null ? connection.ClientId : INVALID_CLIENT_ID;
    }

    private static DamageIndicatorType ResolveDamageIndicatorType(
        float shieldDamage,
        float hpDamage,
        bool isCritical,
        bool isShieldBreak,
        bool isKill)
    {
        if (isKill)
        {
            return DamageIndicatorType.Kill;
        }

        if (isShieldBreak)
        {
            return DamageIndicatorType.ShieldBreak;
        }

        if (isCritical)
        {
            return DamageIndicatorType.Critical;
        }

        return shieldDamage > 0f && hpDamage <= 0f
            ? DamageIndicatorType.ShieldDamage
            : DamageIndicatorType.Damage;
    }

    private static float CalculateNormalizedHitIntensity(float amount, float maxReference)
    {
        float reference = Mathf.Max(maxReference * 0.25f, MINIMUM_DAMAGE);
        return Mathf.Clamp01(amount / reference);
    }

    /// <summary>
    /// 실제 적용되는 방어력 (기본 방어력 + 카드 보너스)
    /// UI 표시 및 데미지 계산에 사용됨
    /// </summary>
    public float EffectiveDefense
    {
        get
        {
            // 1. 기본 방어력 (아이템 등)
            float baseDefense = _armorSystem?.CurrentDefense ?? 0f;

            // 2. 카드 시스템의 방어력 보너스 적용
            var cardSystem = GetComponent<PlayerCardSystem>();
            if (cardSystem != null)
            {
                float defBonus = cardSystem.GetStatBonus(StatType.Defense);
                float flatDefenseBonus = cardSystem.GetFlatDefenseBonus();
                return Mathf.Max(0f, (baseDefense + flatDefenseBonus) * (1f + defBonus));
            }

            return baseDefense;
        }
    }

    /// <summary>
    /// 방어력을 고려한 최종 데미지 계산
    /// 역치 공식: 감소율 = 방어력 / (방어력 + 100)
    /// </summary>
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

        PlayerCardSystem attackerCardSystem = ResolveAttackerCardSystem(attacker, attackerCombat);
        if (attackerCardSystem != null)
        {
            pipelineData = attackerCardSystem.ProcessOutgoingDamage(pipelineData);
        }

        // 1 & 2. 유효 방어력 계산 (EffectiveDefense 속성 사용)
        float finalDefense = EffectiveDefense;

        // 3. 역치 공식을 통한 감소율 계산 using K = 100
        // (NetworkedArmor.ARMOR_CONSTANT가 private이므로 여기서 hardcode or make public. Assuming 100 based on NetworkedArmor)
        const float ARMOR_CONSTANT = 100f;
        float damageReduction = 0f;
        if (finalDefense > 0f)
        {
            damageReduction = finalDefense / (finalDefense + ARMOR_CONSTANT);
        }

        // 4. 방어자 파이프라인 처리 (추가 감소 효과 등)
        pipelineData.IncomingDamage = pipelineData.FinalDamage;
        pipelineData.FinalDamage = pipelineData.IncomingDamage * (1f - damageReduction);
        pipelineData.DamageReduction = damageReduction;

        var cardSystem = GetComponent<PlayerCardSystem>();
        if (cardSystem != null)
        {
            pipelineData = cardSystem.ProcessDamage(pipelineData);
        }

        return new DamageCalculationResult(
            Mathf.Max(MINIMUM_DAMAGE, pipelineData.FinalDamage),
            pipelineData.IsCritical);
    }

    private static PlayerCardSystem ResolveAttackerCardSystem(NetworkConnection attacker, PlayerCombat attackerCombat)
    {
        if (!CardModifierUtility.TryGetPlayerCombat(attacker, attackerCombat, out PlayerCombat resolvedAttackerCombat))
        {
            return null;
        }

        return resolvedAttackerCombat.GetComponent<PlayerCardSystem>();
    }

    private void NotifyCardDamageEvents(NetworkConnection attacker, PlayerCombat attackerCombat, float damageDealt, Vector3 hitPosition)
    {
        PlayerCardSystem defenderCardSystem = GetComponent<PlayerCardSystem>();
        defenderCardSystem?.NotifyDamaged(this, attacker, damageDealt, hitPosition);

        if (CardModifierUtility.TryGetPlayerCombat(attacker, attackerCombat, out PlayerCombat resolvedAttackerCombat))
        {
            PlayerCardSystem attackerCardSystem = resolvedAttackerCombat.GetComponent<PlayerCardSystem>();
            attackerCardSystem?.NotifyHit(resolvedAttackerCombat, this, damageDealt, hitPosition);
        }
    }

    private bool TryHandleCardFatalDamage(NetworkConnection attacker, Vector3 hitPosition)
    {
        PlayerCardSystem cardSystem = GetComponent<PlayerCardSystem>();
        if (cardSystem != null && cardSystem.TryHandleFatalDamage(this, attacker, hitPosition))
        {
            return true;
        }

        Shield.Value = 0f;
        return false;
    }

    #endregion

    #region Shield Visuals

    private void RefreshShieldVisualEffect()
    {
        if (!ShouldShowShieldVisualEffect())
        {
            if (_activeShieldVisualEffect != null)
            {
                _activeShieldVisualEffect.SetActive(false);
            }

            if (Shield.Value <= 0f)
            {
                ScheduleShieldVisualHide();
            }

            return;
        }

        if (_shieldVisualHideCoroutine != null)
        {
            StopCoroutine(_shieldVisualHideCoroutine);
            _shieldVisualHideCoroutine = null;
        }

        EnsureShieldVisualEffect();
        if (_activeShieldVisualEffect == null)
        {
            return;
        }

        Transform effectTransform = _activeShieldVisualEffect.transform;
        Transform anchor = ResolveShieldVisualAnchor();
        if (effectTransform.parent != anchor)
        {
            effectTransform.SetParent(anchor, false);
        }

        effectTransform.localPosition = _shieldVisualOffset;
        effectTransform.localRotation = Quaternion.identity;
        effectTransform.localScale = _shieldVisualScale;

        if (!_activeShieldVisualEffect.activeSelf)
        {
            _activeShieldVisualEffect.SetActive(true);
        }

        RefreshShieldVisionTargets();
    }

    private bool ShouldShowShieldVisualEffect()
    {
        return IsClientInitialized &&
               !Application.isBatchMode &&
               IsAlive &&
               Shield.Value > 0f &&
               !_isShieldVisualSuppressed;
    }

    private void EnsureShieldVisualEffect()
    {
        if (_activeShieldVisualEffect != null)
        {
            return;
        }

        Transform anchor = ResolveShieldVisualAnchor();
        _activeShieldVisualEffect = _shieldVisualEffectPrefab != null
            ? Instantiate(_shieldVisualEffectPrefab, anchor)
            : CreateFallbackShieldVisualEffect(anchor);

        if (_activeShieldVisualEffect == null)
        {
            return;
        }

        _activeShieldVisualEffect.name = "Shield_Visual_Effect";
        _activeShieldVisualEffect.transform.localPosition = _shieldVisualOffset;
        _activeShieldVisualEffect.transform.localRotation = Quaternion.identity;
        _activeShieldVisualEffect.transform.localScale = _shieldVisualScale;

        Collider[] colliders = _activeShieldVisualEffect.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] != null)
            {
                colliders[i].enabled = false;
            }
        }

        RefreshShieldVisionTargets();
    }

    private GameObject CreateFallbackShieldVisualEffect(Transform anchor)
    {
        GameObject shieldObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        shieldObject.transform.SetParent(anchor, false);

        Collider collider = shieldObject.GetComponent<Collider>();
        if (collider != null)
        {
            Destroy(collider);
        }

        Renderer renderer = shieldObject.GetComponent<Renderer>();
        if (renderer != null)
        {
            renderer.sharedMaterial = CreateFallbackShieldMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        return shieldObject;
    }

    private Material CreateFallbackShieldMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
            ?? Shader.Find("Universal Render Pipeline/Unlit")
            ?? Shader.Find("Sprites/Default")
            ?? Shader.Find("Standard");

        if (shader == null)
        {
            return null;
        }

        Material material = new Material(shader);
        ConfigureFallbackShieldMaterial(material);
        return material;
    }

    private void ConfigureFallbackShieldMaterial(Material material)
    {
        if (material == null)
        {
            return;
        }

        if (material.HasProperty("_BaseColor"))
        {
            material.SetColor("_BaseColor", _fallbackShieldColor);
        }

        if (material.HasProperty("_Color"))
        {
            material.SetColor("_Color", _fallbackShieldColor);
        }

        if (material.HasProperty("_Surface"))
        {
            material.SetFloat("_Surface", 1f);
        }

        if (material.HasProperty("_Blend"))
        {
            material.SetFloat("_Blend", 0f);
        }

        material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
    }

    private void PlayShieldVisualImpactLocal(float normalizedIntensity, bool isBreak)
    {
        if (_activeShieldVisualEffect == null && Shield.Value > 0f)
        {
            RefreshShieldVisualEffect();
        }

        if (_activeShieldVisualEffect == null || _isShieldVisualSuppressed)
        {
            return;
        }

        _activeShieldVisualEffect.SetActive(true);
        Transform effectTransform = _activeShieldVisualEffect.transform;
        effectTransform.localPosition = _shieldVisualOffset;

        _shieldVisualTween?.Kill();
        float clampedIntensity = Mathf.Clamp01(normalizedIntensity);
        float pulseScale = isBreak ? 1.22f : Mathf.Lerp(1.08f, 1.16f, clampedIntensity);
        float pulseDuration = isBreak ? 0.09f : 0.07f;
        float settleDuration = isBreak ? 0.16f : 0.12f;

        _shieldVisualTween = DOTween.Sequence()
            .SetUpdate(true)
            .Append(effectTransform.DOScale(_shieldVisualScale * pulseScale, pulseDuration).SetEase(Ease.OutQuad))
            .Join(effectTransform.DOLocalMove(_shieldVisualOffset + Vector3.up * Mathf.Lerp(0.02f, 0.08f, clampedIntensity), pulseDuration).SetEase(Ease.OutQuad))
            .Append(effectTransform.DOScale(_shieldVisualScale, settleDuration).SetEase(Ease.OutBack))
            .Join(effectTransform.DOLocalMove(_shieldVisualOffset, settleDuration).SetEase(Ease.OutQuad));

        if (isBreak)
        {
            ScheduleShieldVisualHide();
        }
    }

    private void ScheduleShieldVisualHide()
    {
        if (_shieldVisualHideCoroutine != null)
        {
            StopCoroutine(_shieldVisualHideCoroutine);
        }

        if (_activeShieldVisualEffect == null)
        {
            return;
        }

        _shieldVisualHideCoroutine = StartCoroutine(ShieldVisualHideRoutine());
    }

    private IEnumerator ShieldVisualHideRoutine()
    {
        yield return new WaitForSeconds(Mathf.Max(0.01f, _shieldBreakHideDelay));

        _shieldVisualHideCoroutine = null;
        if (Shield.Value <= 0f || _isShieldVisualSuppressed || !IsAlive)
        {
            ClearShieldVisualEffect();
        }
        else
        {
            RefreshShieldVisualEffect();
        }
    }

    private void ClearShieldVisualEffect()
    {
        if (_shieldVisualHideCoroutine != null)
        {
            StopCoroutine(_shieldVisualHideCoroutine);
            _shieldVisualHideCoroutine = null;
        }

        _shieldVisualTween?.Kill();
        _shieldVisualTween = null;

        if (_activeShieldVisualEffect == null)
        {
            return;
        }

        Destroy(_activeShieldVisualEffect);
        _activeShieldVisualEffect = null;
        RefreshShieldVisionTargets();
    }

    private Transform ResolveShieldVisualAnchor()
    {
        return ResolvePlayerVisualAnchor(_shieldVisualAnchor);
    }

    private Transform ResolvePlayerVisualAnchor(Transform explicitAnchor = null)
    {
        return PlayerVisualAnchorUtility.Resolve(transform, explicitAnchor);
    }

    private GameObject InstantiateAttachedPlayerEffect(GameObject prefab, Vector3 localOffset, Quaternion localRotation)
    {
        Transform anchor = ResolvePlayerVisualAnchor();
        GameObject effect = Instantiate(prefab, anchor);
        effect.transform.localPosition = localOffset;
        effect.transform.localRotation = localRotation;
        return effect;
    }

    private void RefreshShieldVisionTargets()
    {
        VisionTarget[] targets = GetComponentsInChildren<VisionTarget>(true);
        for (int i = 0; i < targets.Length; i++)
        {
            targets[i]?.RefreshRenderers();
        }
    }

    #endregion

    #region Death

    /// <summary>
    /// 플레이어 사망 처리
    /// </summary>
    private void Die(NetworkConnection killer, PlayerCombat killerCombat = null)
    {
        if (!IsServerInitialized) return;

        HP.Value = 0f;
        Shield.Value = 0f;

        bool isTutorialTrainingTarget = IsTutorialTrainingTarget();
        bool isBotParticipant = IsBotParticipant();

        if (_animationController != null)
        {
            _animationController.PlayDie();
        }

        PlayerCombat resolvedKillerCombat = CombatDamageUtility.ResolveAttackerCombat(killer, killerCombat);
        ProcessKillerReward(killer, resolvedKillerCombat);
        _inventory?.DropAllItemsOnDeath();
        DisableColliders();

        int defeatRank = CalculateCurrentDefeatRank();
        // 서버에서 확정된 순위를 TargetRpc로 직접 전달하여 클라이언트 동기화 타이밍 오차를 제거
        if (!isBotParticipant && !isTutorialTrainingTarget && CanSendDefeatUIToOwner())
        {
            RPC_ShowDefeatUI(Owner, KillCount.Value, defeatRank);
        }

        // 킬러의 무기 ID 가져오기
        string killerWeaponID = null;
        NetworkedWeapon killerWeapon = null;
        if (resolvedKillerCombat != null &&
            resolvedKillerCombat.TryGetComponent(out killerWeapon) &&
            killerWeapon.CurrentWeaponData != null)
        {
            killerWeaponID = killerWeapon.CurrentWeaponData.ItemID;
        }
        else if (killer != null)
        {
            var killerObject = CustomNetworkManager.Instance?.GetPlayerNetworkObject(killer);
            if (killerObject != null &&
                killerObject.TryGetComponent(out killerWeapon) &&
                killerWeapon.CurrentWeaponData != null)
            {
                killerWeaponID = killerWeapon.CurrentWeaponData.ItemID;
            }
        }

        // GameStateManager에 사망 알림
        var networkGameStateManager = CustomNetworkManager.Instance?.GameStateManager;
        if (networkGameStateManager != null)
        {
            if (isBotParticipant)
            {
                string botName = ResolveBotDisplayName();
                networkGameStateManager.OnBotPlayerDied(this, botName, killer, killerWeaponID, resolvedKillerCombat);
            }
            else if (!isTutorialTrainingTarget && Owner.IsValid())
            {
                networkGameStateManager.OnPlayerDied(Owner, killer, killerWeaponID, resolvedKillerCombat);
            }
        }
    }

    private bool CanSendDefeatUIToOwner()
    {
        return Owner.IsValid() &&
               NetworkObject != null &&
               NetworkObject.IsSpawned &&
               NetworkObject.Observers.Contains(Owner);
    }

    /// <summary>
    /// 킬러에게 보상 지급 (킬 카운트, XP)
    /// </summary>
    private void ProcessKillerReward(NetworkConnection killer, PlayerCombat killerCombat)
    {
        if (killerCombat == null || killerCombat == this) return;
        if (killer != null && killer == Owner) return;
        if (IsTutorialTrainingTarget()) return;

        // 서버에서 직접 KillCount 증가 (RPC 권한 문제 해결)
        killerCombat.AddPlayerKill();
        killerCombat.GetComponent<PlayerCardSystem>()?.NotifyKill(killerCombat, this);
    }

    /// <summary>
    /// 사망 시 모든 Collider 비활성화 및 Rigidbody kinematic 변경
    /// </summary>
    private void DisableColliders()
    {
        foreach (var col in GetComponentsInChildren<Collider>())
        {
            if (col != null) col.enabled = false;
        }

        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.isKinematic = true;
        }
    }

    private void EnableColliders()
    {
        foreach (var col in GetComponentsInChildren<Collider>())
        {
            if (col != null) col.enabled = true;
        }

        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.isKinematic = true;
        }
    }

    /// <summary>
    /// 카드 효과로 일정 시간 후 플레이어를 부활시킵니다.
    /// </summary>
    /// <param name="delay">부활까지 걸리는 시간입니다.</param>
    /// <param name="healthRatio">부활 시 최대 HP 대비 회복 비율입니다.</param>
    public void BeginCardRevival(float delay, float healthRatio)
    {
        if (!IsServerInitialized || _cardRevivalCoroutine != null)
        {
            return;
        }

        _cardRevivalCoroutine = StartCoroutine(CardRevivalRoutine(delay, healthRatio));
    }

    /// <summary>
    /// 카드 전용 임시 보호막을 적용합니다.
    /// </summary>
    /// <param name="amount">보호막 양입니다.</param>
    /// <param name="duration">지속시간입니다.</param>
    /// <param name="remainingHealRatio">만료 시 남은 보호막을 HP로 전환할 비율입니다.</param>
    public void ApplyCardTemporaryShield(float amount, float duration, float remainingHealRatio)
    {
        if (!IsServerInitialized || !IsAlive || amount <= 0f)
        {
            return;
        }

        StartCoroutine(CardTemporaryShieldRoutine(amount, duration, remainingHealRatio));
    }

    /// <summary>
    /// 카드 은신 상태를 설정합니다.
    /// </summary>
    /// <param name="isActive">은신 활성 여부입니다.</param>
    /// <param name="duration">자동 해제까지의 시간입니다.</param>
    public void SetCardStealth(bool isActive, float duration)
    {
        if (!IsServerInitialized)
        {
            return;
        }

        if (_cardStealthCoroutine != null)
        {
            StopCoroutine(_cardStealthCoroutine);
            _cardStealthCoroutine = null;
        }

        _isCardStealthActive = isActive;
        RPC_SetCardStealth(isActive);

        if (isActive && duration > 0f)
        {
            _cardStealthCoroutine = StartCoroutine(CardStealthRoutine(duration));
        }
    }

    private IEnumerator CardRevivalRoutine(float delay, float healthRatio)
    {
        HP.Value = 0f;
        Shield.Value = 0f;
        SetCardStealth(false, 0f);

        if (_animationController != null)
        {
            _animationController.PlayDie();
        }

        DisableColliders();
        RPC_SetCyberneticRevivalPendingEffect(true, Mathf.Max(0f, delay));

        yield return new WaitForSeconds(Mathf.Max(0f, delay));

        if (!IsServerInitialized || !GameStateGate.CanProcessCombat())
        {
            RPC_SetCyberneticRevivalPendingEffect(false, 0f);
            _cardRevivalCoroutine = null;
            yield break;
        }

        RPC_SetCyberneticRevivalPendingEffect(false, 0f);
        EnableColliders();
        HP.Value = Mathf.Max(1f, MaxHP * Mathf.Clamp01(healthRatio));
        Shield.Value = 0f;
        RPC_ShowFloatingText(transform.position + Vector3.up * 1.5f, HP.Value, isHeal: true);
        _cardRevivalCoroutine = null;
    }

    private IEnumerator CardTemporaryShieldRoutine(float amount, float duration, float remainingHealRatio)
    {
        float shieldBefore = Shield.Value;
        Shield.Value += Mathf.Max(0f, amount);
        RPC_ShowFloatingTextByType(
            transform.position + Vector3.up * 1.5f,
            amount,
            DamageIndicatorType.ShieldHeal);

        yield return new WaitForSeconds(Mathf.Max(0.05f, duration));

        if (!IsServerInitialized || !IsAlive)
        {
            yield break;
        }

        float remainingTemporaryShield = Mathf.Clamp(Shield.Value - shieldBefore, 0f, amount);
        if (remainingTemporaryShield <= 0f)
        {
            yield break;
        }

        Shield.Value = Mathf.Max(Shield.Value - remainingTemporaryShield, 0f);
        float healAmount = remainingTemporaryShield * Mathf.Clamp01(remainingHealRatio);
        if (healAmount > 0f)
        {
            ApplyHeal(healAmount);
        }
    }

    private IEnumerator CardStealthRoutine(float duration)
    {
        yield return new WaitForSeconds(Mathf.Max(0.05f, duration));
        _isCardStealthActive = false;
        RPC_SetCardStealth(false);
        _cardStealthCoroutine = null;
    }

    [ObserversRpc(RunLocally = true)]
    private void RPC_SetCardStealth(bool isActive)
    {
        _isCardStealthActive = isActive;
        bool suppressForThisClient = isActive && !IsOwner;
        float ownerAlpha = isActive && IsOwner ? CARD_STEALTH_OWNER_ALPHA : 1f;
        PlayerCardStealthVisualController stealthVisualController = null;
        if (isActive)
        {
            stealthVisualController = PlayerCardStealthVisualController.GetOrAdd(gameObject);
        }
        else if (TryGetComponent(out stealthVisualController))
        {
            stealthVisualController.ClearStealthVisual();
        }

        VisionTarget[] targets = GetComponentsInChildren<VisionTarget>(true);
        for (int i = 0; i < targets.Length; i++)
        {
            VisionTarget target = targets[i];
            if (target == null)
            {
                continue;
            }

            target.SetExternalRenderSuppressed(suppressForThisClient);
            target.SetExternalRenderAlpha(1f);
        }

        GetComponent<PlayerController>()?.SetGroundRingRenderSuppressed(suppressForThisClient);

        _isShieldVisualSuppressed = suppressForThisClient;
        RefreshShieldVisualEffect();

        if (isActive)
        {
            stealthVisualController?.SetStealthVisual(true, IsOwner, ownerAlpha);
        }
    }

    private int CalculateCurrentDefeatRank()
    {
        if (ShouldUsePracticeParticipantRules())
        {
            return CalculatePracticeDefeatRank();
        }

        var players = CustomNetworkManager.Instance?.GetSpawnedPlayers();
        if (players == null)
        {
            return 1;
        }

        int aliveCount = 0;
        foreach (var kvp in players)
        {
            if (kvp.Value == null) continue;

            if (kvp.Value.TryGetComponent<PlayerCombat>(out var combat) && combat.IsAlive)
            {
                aliveCount++;
            }
        }

        return Mathf.Max(1, aliveCount + 1);
    }

    private static bool ShouldUsePracticeParticipantRules()
    {
        return GameStateManager.Instance != null &&
               (GameModeCatalog.IsPracticeMode(GameStateManager.Instance.CurrentGameMode) ||
                GameStateManager.Instance.HasManagedBotParticipants);
    }

    private static int CalculatePracticeDefeatRank()
    {
        PlayerCombat[] participants = FindObjectsByType<PlayerCombat>(FindObjectsSortMode.None);
        int aliveCount = 0;

        for (int i = 0; i < participants.Length; i++)
        {
            PlayerCombat combat = participants[i];
            if (!IsPracticeParticipant(combat) || !combat.IsAlive)
            {
                continue;
            }

            aliveCount++;
        }

        return Mathf.Max(1, aliveCount + 1);
    }

    private bool IsBotParticipant()
    {
        return TryGetComponent<GamePlayTestBotPlayer>(out _) ||
               TryGetComponent<BotParticipant>(out _);
    }

    private bool IsTutorialTrainingTarget()
    {
        return TryGetComponent<TutorialPlayerBotTarget>(out _);
    }

    private static bool IsPracticeParticipant(PlayerCombat combat)
    {
        if (combat == null)
        {
            return false;
        }

        NetworkObject networkObject = combat.GetComponent<NetworkObject>();
        if (networkObject == null || !networkObject.IsSpawned)
        {
            return false;
        }

        return combat.IsOwner ||
               combat.TryGetComponent<GamePlayTestBotPlayer>(out _) ||
               combat.TryGetComponent<BotParticipant>(out _);
    }

    private string ResolveBotDisplayName()
    {
        if (TryGetComponent<BotParticipant>(out BotParticipant botParticipant) &&
            !string.IsNullOrWhiteSpace(botParticipant.DisplayName))
        {
            return botParticipant.DisplayName;
        }

        if (TryGetComponent<GamePlayTestBotPlayer>(out GamePlayTestBotPlayer botPlayer) &&
            !string.IsNullOrWhiteSpace(botPlayer.DisplayName))
        {
            return botPlayer.DisplayName;
        }

        if (TryGetComponent<PlayerIdentityRegistrar>(out PlayerIdentityRegistrar identityRegistrar) &&
            !string.IsNullOrWhiteSpace(identityRegistrar.PlayerDisplayName.Value))
        {
            return identityRegistrar.PlayerDisplayName.Value.Trim();
        }

        return "Bot";
    }

    #endregion

    #region Victory

    /// <summary>
    /// Victory 애니메이션 재생
    /// </summary>
    public void PlayVictory()
    {
        if (!IsServerInitialized) return;

        if (_animationController != null)
        {
            _animationController.PlayVictory();
        }

        RPC_PlayVictoryAudio();
    }

    #endregion

    #region XP & Leveling

    /// <summary>
    /// XP 추가 및 레벨업 조건 확인
    /// </summary>
    public void AddXP(float xpAmount)
    {
        if (!IsServerInitialized) return;

        CurrentXP.Value += xpAmount;

        float xpToNext = XPToNextLevel;
        while (CurrentXP.Value >= xpToNext)
        {
            LevelUp(xpToNext);
            xpToNext = XPToNextLevel;
        }
    }

    /// <summary>
    /// 플레이어 레벨업 처리
    /// </summary>
    private void LevelUp(float xpToNextLevel)
    {
        CurrentXP.Value -= xpToNextLevel;
        Level.Value++;

        // 카드 스택 추가
        PlayerCardSystem cardSystem = GetComponent<PlayerCardSystem>();
        if (cardSystem != null)
        {
            cardSystem.AddCardStack();
        }

        RPC_PlayLevelUpAudio(Owner);
        RPC_PlayLevelUpEffect();
    }

    #endregion

    #region Card Feedback

    /// <summary>
    /// 카드 데이터에 등록된 월드 VFX를 모든 관찰자에게 재생합니다.
    /// </summary>
    /// <param name="cardData">재생할 VFX를 가진 카드 데이터입니다.</param>
    /// <param name="position">이펙트를 재생할 월드 위치입니다.</param>
    public void PlayCardWorldEffect(CardData cardData, Vector3 position)
    {
        if (!IsServerInitialized || cardData == null || string.IsNullOrEmpty(cardData.CardID))
        {
            return;
        }

        RPC_PlayCardWorldEffect(cardData.CardID, position);
    }

    /// <summary>
    /// 스크랩 조립기 카드가 실제로 쿨타임/탄창을 갱신했을 때 발동 이펙트를 재생합니다.
    /// </summary>
    public void PlayScrapAssemblerEffect()
    {
        if (!IsServerInitialized)
        {
            return;
        }

        RPC_PlayScrapAssemblerEffect(_scrapAssemblerEffectOffset);
    }

    #endregion

    #region RPC Methods

    /// <summary>
    /// 플레이어 처치 시 킬 카운트 증가 (서버 전용)
    /// </summary>
    public void AddPlayerKill()
    {
        if (!IsServerInitialized) return;

        KillCount.Value++;
        if (_stats != null) AddXP(_stats.XPPerPlayerKill);
        RPC_PlayKillConfirmAudio(Owner);
    }

    /// <summary>
    /// 특정 플레이어에게 패배 UI 표시 (서버 → 해당 플레이어)
    /// </summary>
    [TargetRpc]
    private void RPC_ShowDefeatUI(NetworkConnection target, int killCount, int rank)
    {
        if (UIManager.Instance != null)
        {
            UIManager.Instance.ShowDefeat(killCount, rank);
        }
    }

    [TargetRpc]
    private void RPC_PlayLevelUpAudio(NetworkConnection target)
    {
        AudioManager.Instance?.PlayUi(_levelUpAudioCue);
    }

    [TargetRpc]
    private void RPC_PlayKillConfirmAudio(NetworkConnection target)
    {
        AudioManager.Instance?.PlayUi(_killConfirmAudioCue);
    }

    [ObserversRpc]
    private void RPC_PlayLevelUpEffect()
    {
        if (_levelUpEffectPrefab == null)
        {
            return;
        }

        GameObject levelUpEffect = InstantiateAttachedPlayerEffect(
            _levelUpEffectPrefab,
            _levelUpEffectOffset,
            _levelUpEffectPrefab.transform.rotation);

        Destroy(levelUpEffect, _levelUpEffectDuration);
    }

    [ObserversRpc]
    private void RPC_PlayCardWorldEffect(string cardId, Vector3 position)
    {
        CardData cardData = CardConfig.Instance?.GetCardById(cardId);
        if (cardData == null || cardData.EffectPrefab == null)
        {
            return;
        }

        GameObject effect = Instantiate(
            cardData.EffectPrefab,
            position,
            cardData.EffectPrefab.transform.rotation);
        FOVRevealAgent.Ensure(effect, FOVRevealMode.WholeObjectVisibility);
        Destroy(effect, Mathf.Max(cardData.EffectDuration, 0.01f));
    }

    [ObserversRpc(RunLocally = true)]
    private void RPC_PlayScrapAssemblerEffect(Vector3 localOffset)
    {
        if (_scrapAssemblerEffectPrefab == null)
        {
            return;
        }

        GameObject effect = InstantiateAttachedPlayerEffect(
            _scrapAssemblerEffectPrefab,
            localOffset,
            _scrapAssemblerEffectPrefab.transform.rotation);
        FOVRevealAgent.Ensure(effect, FOVRevealMode.WholeObjectVisibility);
        Destroy(effect, _scrapAssemblerEffectDuration);
    }

    [ObserversRpc(RunLocally = true)]
    private void RPC_SetCyberneticRevivalPendingEffect(bool isActive, float duration)
    {
        ClearCyberneticRevivalPendingEffect();

        if (!isActive || _cyberneticRevivalPendingEffectPrefab == null)
        {
            return;
        }

        _activeCyberneticRevivalPendingEffect = InstantiateAttachedPlayerEffect(
            _cyberneticRevivalPendingEffectPrefab,
            _cyberneticRevivalPendingEffectOffset,
            _cyberneticRevivalPendingEffectPrefab.transform.rotation);
        FOVRevealAgent.Ensure(_activeCyberneticRevivalPendingEffect, FOVRevealMode.WholeObjectVisibility);

        if (duration > 0f)
        {
            Destroy(_activeCyberneticRevivalPendingEffect, duration);
        }
    }

    private void ClearCyberneticRevivalPendingEffect()
    {
        if (_activeCyberneticRevivalPendingEffect == null)
        {
            return;
        }

        Destroy(_activeCyberneticRevivalPendingEffect);
        _activeCyberneticRevivalPendingEffect = null;
    }

    [ObserversRpc]
    private void RPC_PlayVictoryAudio()
    {
        AudioManager.Instance?.PlayAttachedOneShot(_victoryAudioCue, transform, Vector3.up);
    }

    #endregion
}
