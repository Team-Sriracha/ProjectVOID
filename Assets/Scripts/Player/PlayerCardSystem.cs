using System.Collections.Generic;
using System.Linq;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

/// <summary>
/// 플레이어 카드 시스템 (서버 권한)
/// </summary>
public partial class PlayerCardSystem : NetworkBehaviour
{
    #region Serialized Fields

    [SerializeField] private CardConfig _cardConfig;

    #endregion

    #region SyncVars

    /// <summary>
    /// 사용 가능한 카드 뽑기 스택
    /// </summary>
    public readonly SyncVar<int> CardDrawStacks = new();

    /// <summary>
    /// 보유 중인 카드 ID 목록 (최대 20개)
    /// </summary>
    public readonly SyncList<string> OwnedCardIds = new();

    /// <summary>
    /// 속도 고정값 보너스 (CSP 동기화용 - 즉시 반영)
    /// </summary>
    public readonly SyncVar<float> SyncSpeedBonus = new(0f);

    /// <summary>
    /// 처치 트리거처럼 런타임에 잠시 적용되는 고정 이동속도 보너스입니다.
    /// </summary>
    public readonly SyncVar<float> SyncRuntimeSpeedBonus = new(0f);

    #endregion

    #region Properties

    /// <summary>
    /// 최대 카드 보유 수를 반환합니다.
    /// </summary>
    public int MaxOwnedCardCount => _cardConfig != null ? _cardConfig.MaxOwnedCards : 20;

    #endregion

    #region Private Fields

    // 스탯 누적 추적 (서버)
    private Dictionary<StatType, float> _statBonuses = new();

    // 보유 특수능력 (서버)
    private string _commonAbilityId;
    private string _weaponAbilityId;

    // 활성화된 카드 효과들 (ID로 관리)
    private Dictionary<string, ICardModifier> _modifierById = new();
    private List<ICardModifier> _sortedModifiers = new();
    private bool _modifiersDirty = false;

    // 타이머
    private float _cardGrantTimer;
    private float _runtimeSpeedBonusEndTime;

    // 현재 뽑기 중인 카드 목록 (서버 전용)
    private CardData[] _currentDrawnCards;

    // 참조
    private PlayerCombat _playerCombat;
    private NetworkedWeapon _weaponSystem;

    #endregion

    #region Fishnet Lifecycle

    public override void OnStartServer()
    {
        base.OnStartServer();

        if (_cardConfig == null)
        {
            Debug.LogError("[PlayerCardSystem] CardConfig가 할당되지 않았습니다!");
            return;
        }

        CardConfig.Instance = _cardConfig;

        _playerCombat = GetComponent<PlayerCombat>();
        _weaponSystem = GetComponent<NetworkedWeapon>();

        TimeManager.OnTick += OnTick;
    }

    public override void OnStopServer()
    {
        base.OnStopServer();

        if (TimeManager != null)
        {
            TimeManager.OnTick -= OnTick;
        }
    }

    public override void OnStartClient()
    {
        base.OnStartClient();

        _playerCombat = GetComponent<PlayerCombat>();
        _weaponSystem = GetComponent<NetworkedWeapon>();

        if (_cardConfig != null && CardConfig.Instance == null)
        {
            CardConfig.Instance = _cardConfig;
        }

        // 클라이언트에서 카드 변경 감지하여 스탯/Modifier 동기화
        OwnedCardIds.OnChange += OnOwnedCardsChanged;
        
        // 초기 스탯 계산 (이미 보유한 카드가 있을 경우)
        if (OwnedCardIds.Count > 0)
        {
            RebuildStats();
        }
    }

    public override void OnStopClient()
    {
        base.OnStopClient();
        OwnedCardIds.OnChange -= OnOwnedCardsChanged;
    }

    #endregion

    #region Client Sync Logic

    /// <summary>
    /// SyncList 변경 시 호출 (클라이언트)
    /// </summary>
    private void OnOwnedCardsChanged(SyncListOperation op, int index, string oldItem, string newItem, bool asServer)
    {
        // 서버에서 실행된 콜백은 무시 (이미 적용됨)
        if (asServer) return;

        // 클라이언트 사이드 스탯 재계산
        RebuildStats();
    }

    // 스탯 재계산 중 이벤트 발생 방지 플래그
    private bool _suppressStatEvents = false;

    /// <summary>
    /// 보유한 카드 ID 목록을 기반으로 스탯과 Modifier를 재구성 (클라이언트/Host용)
    /// </summary>
    private void RebuildStats()
    {
        // 재계산 전 MaxHP 저장
        float initialMaxHP = (_playerCombat != null) ? _playerCombat.MaxHP : 0f;

        // 이벤트 억제 시작
        _suppressStatEvents = true;

        // 초기화
        _statBonuses.Clear();
        _modifierById.Clear();
        _sortedModifiers.Clear();
        _modifiersDirty = false;
        _commonAbilityId = null;
        _weaponAbilityId = null;

        foreach (var cardId in OwnedCardIds)
        {
            var cardData = _cardConfig.GetCard(cardId);
            if (cardData != null)
            {
                ApplyCardEffectInternal(cardData);
            }
        }

        // 이벤트 억제 해제
        _suppressStatEvents = false;

        // MaxHP 변경분 체크 및 적용 (Host/Client 모두)
        if (_playerCombat != null)
        {
            float finalMaxHP = _playerCombat.MaxHP;
            if (!Mathf.Approximately(initialMaxHP, finalMaxHP))
            {
                _playerCombat.OnMaxHealthModified(initialMaxHP);
            }
        }
    }

    /// <summary>
    /// 내부적으로 카드 효과 적용 (서버/클라이언트 공용)
    /// 통합 구조: 모든 카드는 AbilityID로 Modifier 생성
    /// </summary>
    private ICardModifier ApplyCardEffectInternal(CardData card)
    {
        if (string.IsNullOrEmpty(card.AbilityID))
        {
            Debug.LogWarning($"[PlayerCardSystem] 카드 {card.CardID}에 AbilityID가 없습니다.");
            return null;
        }

        // Factory로 Modifier 생성
        ICardModifier modifier = CardModifierFactory.Create(card.AbilityID);
        bool isStatBoost = modifier is StatBoostModifierBase || modifier is FixedStatBoostModifierBase;

        if (modifier != null)
        {
            // 스탯 부스트 Modifier인 경우 스탯 보너스 업데이트
            if (modifier is StatBoostModifierBase statModifier)
            {
                UpdateStatBonus(statModifier.TargetStat, statModifier.GetStatBonus(statModifier.TargetStat));
            }
            // 고정값 스탯 부스트 Modifier인 경우
            else if (modifier is FixedStatBoostModifierBase fixedModifier)
            {
                UpdateStatBonus(fixedModifier.TargetStat, fixedModifier.GetStatBonus(fixedModifier.TargetStat));
            }

            modifier.Initialize(_playerCombat, card);
            AddModifier(card.AbilityID, modifier);
        }
        
        return modifier;
    }

    /// <summary>
    /// 스탯 보너스 업데이트
    /// </summary>
    private void UpdateStatBonus(StatType stat, float bonusToAdd)
    {
        float prevMaxHP = (_playerCombat != null) ? _playerCombat.MaxHP : 0f;

        float currentBonus = _statBonuses.GetValueOrDefault(stat, 0f);
        float newBonus = currentBonus + bonusToAdd;
        float maxBonus = _cardConfig.GetMaxBonus(stat);

        newBonus = Mathf.Min(newBonus, maxBonus);
        _statBonuses[stat] = newBonus;

        // Speed 타입인 경우 SyncVar 즉시 업데이트 (고정값 동기화)
        if (stat == StatType.Speed && IsServerInitialized)
        {
            SyncSpeedBonus.Value = newBonus;
        }

        // Health 타입은 OnAcquired(서버) 또는 RebuildStats(클라이언트)에서 처리
        // 여기서 OnMaxHealthModified를 호출하면 이중 회복 발생
    }

    #endregion

    #region Card Grant Timer

    private void OnTick()
    {
        if (!IsServerInitialized) return;
        UpdateRuntimeSpeedBonus();
        if (!GameStateGate.CanProcessCards()) return;
        if (_playerCombat != null && !_playerCombat.IsAlive) return;

        float tickDelta = (float)TimeManager.TickDelta;

        // Modifier들의 OnTick 호출 (패시브 효과용)
        foreach (var modifier in GetSortedModifiers())
        {
            modifier.OnTick(tickDelta);
        }

        // 카드 지급 로직
        if (OwnedCardIds.Count + CardDrawStacks.Value >= _cardConfig.MaxOwnedCards) return;

        _cardGrantTimer += tickDelta;
        if (_cardGrantTimer >= _cardConfig.CardGrantInterval)
        {
            _cardGrantTimer = 0f;
            CardDrawStacks.Value++;
        }
    }

    public void AddCardStack()
    {
        if (!IsServerInitialized) return;
        if (!GameStateGate.CanProcessCards()) return;
        if (OwnedCardIds.Count + CardDrawStacks.Value >= _cardConfig.MaxOwnedCards) return;

        CardDrawStacks.Value++;
    }

    #endregion

    #region Bot Card Selection

    /// <summary>
    /// 학습/봇 전용으로 서버에서 카드 선택 후보를 준비합니다.
    /// </summary>
    /// <param name="drawnCount">현재 선택 가능한 카드 수입니다.</param>
    /// <returns>카드 선택 후보가 있으면 true입니다.</returns>
    public bool TryPrepareTrainingCardDraw(out int drawnCount)
    {
        drawnCount = 0;
        if (!IsServerInitialized || !GameStateGate.CanProcessCards())
        {
            return false;
        }

        if (_cardConfig == null || CardDrawStacks.Value <= 0 || OwnedCardIds.Count >= _cardConfig.MaxOwnedCards)
        {
            return false;
        }

        if (_currentDrawnCards != null && _currentDrawnCards.Length > 0)
        {
            drawnCount = _currentDrawnCards.Count(card => card != null);
            return drawnCount > 0;
        }

        List<CardData> availableCards = GetAvailableCards();
        if (availableCards.Count == 0)
        {
            return false;
        }

        int countToDraw = Mathf.Min(3, availableCards.Count);
        _currentDrawnCards = DrawCards(availableCards, countToDraw);
        drawnCount = _currentDrawnCards.Count(card => card != null);
        return drawnCount > 0;
    }

    /// <summary>
    /// 학습/봇 전용으로 현재 카드 선택 후보를 복사합니다.
    /// </summary>
    /// <param name="destination">카드 후보를 받을 배열입니다.</param>
    /// <returns>복사된 카드 수입니다.</returns>
    public int CopyTrainingDrawnCards(CardData[] destination)
    {
        if (destination == null || _currentDrawnCards == null)
        {
            return 0;
        }

        int copyCount = Mathf.Min(destination.Length, _currentDrawnCards.Length);
        for (int i = 0; i < copyCount; i++)
        {
            destination[i] = _currentDrawnCards[i];
        }

        return copyCount;
    }

    /// <summary>
    /// 학습/봇 전용으로 이미 관측에 노출된 카드 후보만 선택합니다.
    /// </summary>
    /// <param name="cardIndex">선택할 카드 인덱스입니다.</param>
    /// <param name="selectedCardId">선택된 카드 ID입니다.</param>
    /// <returns>카드를 실제로 획득했으면 true입니다.</returns>
    public bool TrySelectPreparedTrainingCardIndex(int cardIndex, out string selectedCardId)
    {
        selectedCardId = null;
        if (_currentDrawnCards == null || _currentDrawnCards.Length == 0)
        {
            return false;
        }

        if (cardIndex < 0 || cardIndex >= _currentDrawnCards.Length)
        {
            return false;
        }

        if (!IsServerInitialized
            || !GameStateGate.CanProcessCards()
            || _cardConfig == null
            || CardDrawStacks.Value <= 0
            || OwnedCardIds.Count >= _cardConfig.MaxOwnedCards)
        {
            return false;
        }

        CardData selected = _currentDrawnCards[cardIndex];
        if (selected == null)
        {
            return false;
        }

        ApplyCard(selected);
        CardDrawStacks.Value = Mathf.Max(CardDrawStacks.Value - 1, 0);
        OwnedCardIds.Add(selected.CardID);
        _currentDrawnCards = null;
        selectedCardId = selected.CardID;
        return true;
    }

    /// <summary>
    /// 학습/봇 전용으로 정책이 선택한 카드 인덱스를 적용합니다.
    /// </summary>
    /// <param name="cardIndex">선택할 카드 인덱스입니다.</param>
    /// <param name="selectedCardId">선택된 카드 ID입니다.</param>
    /// <returns>카드를 실제로 획득했으면 true입니다.</returns>
    public bool TrySelectTrainingCardIndex(int cardIndex, out string selectedCardId)
    {
        selectedCardId = null;
        if (!TryPrepareTrainingCardDraw(out _) || _currentDrawnCards == null)
        {
            return false;
        }

        if (cardIndex < 0 || cardIndex >= _currentDrawnCards.Length)
        {
            return false;
        }

        CardData selected = _currentDrawnCards[cardIndex];
        if (selected == null)
        {
            return false;
        }

        ApplyCard(selected);
        CardDrawStacks.Value = Mathf.Max(CardDrawStacks.Value - 1, 0);
        OwnedCardIds.Add(selected.CardID);
        _currentDrawnCards = null;
        selectedCardId = selected.CardID;
        return true;
    }

    /// <summary>
    /// 학습/봇 전용으로 기존 자동 선택 로직이 고를 카드 후보 인덱스를 반환합니다.
    /// </summary>
    /// <param name="cardIndex">자동 선택 로직이 고른 후보 인덱스입니다.</param>
    /// <returns>선택할 후보가 있으면 true입니다.</returns>
    public bool TryResolveTrainingAutoSelectCardIndex(out int cardIndex)
    {
        cardIndex = -1;
        if (!TryPrepareTrainingCardDraw(out _) || _currentDrawnCards == null)
        {
            return false;
        }

        CardData selected = SelectTrainingCard(_currentDrawnCards);
        if (selected == null)
        {
            return false;
        }

        cardIndex = System.Array.IndexOf(_currentDrawnCards, selected);
        return cardIndex >= 0;
    }

    /// <summary>
    /// 학습/봇 전용으로 UI 선택 과정을 거치지 않고 서버에서 즉시 카드 1장을 자동 선택합니다.
    /// </summary>
    /// <param name="selectedCardId">선택된 카드 ID입니다.</param>
    /// <returns>카드를 실제로 획득했으면 true입니다.</returns>
    public bool TryAutoSelectTrainingCard(out string selectedCardId)
    {
        selectedCardId = null;
        return TryResolveTrainingAutoSelectCardIndex(out int selectedIndex)
               && TrySelectTrainingCardIndex(selectedIndex, out selectedCardId);
    }

    #endregion

    #region Card Draw

    [ServerRpc(RequireOwnership = true)]
    public void RPC_RequestDrawCards()
    {
        if (!GameStateGate.CanProcessCards())
        {
            return;
        }

        if (CardDrawStacks.Value <= 0)
        {
            Debug.LogWarning("[PlayerCardSystem] 카드 스택이 0입니다.");
            return;
        }
        if (OwnedCardIds.Count >= _cardConfig.MaxOwnedCards)
        {
            Debug.LogWarning("[PlayerCardSystem] 최대 카드 보유량 도달.");
            return;
        }

        var availableCards = GetAvailableCards();
        
        // 카드가 0장이면 뽑기 불가
        if (availableCards.Count == 0)
        {
            Debug.LogWarning("[PlayerCardSystem] 뽑을 카드가 없습니다.");
            return;
        }

        int countToDraw = Mathf.Min(3, availableCards.Count);
        _currentDrawnCards = DrawCards(availableCards, countToDraw);
        string[] cardIds = _currentDrawnCards.Select(c => c.CardID).ToArray();
        
        RPC_ShowCardSelection(Owner, cardIds);
    }

    private List<CardData> GetAvailableCards()
    {
        var result = new List<CardData>();
        WeaponType currentWeaponType = GetCurrentWeaponType();

        foreach (var card in _cardConfig.AllCards)
        {
            if (card == null || string.IsNullOrEmpty(card.AbilityID)) continue;

            // 1. 고유 카드 중복 체크 (IsUnique가 true이고 이미 가지고 있으면 제외)
            if (card.IsUnique && OwnedCardIds.Contains(card.CardID)) continue;

            // 2. 상호 배제 카드 체크 (MutuallyExclusiveCards에 있는 카드를 보유 중이면 제외)
            if (card.MutuallyExclusiveCards != null && card.MutuallyExclusiveCards.Count > 0)
            {
                bool isExcluded = false;
                foreach (var exCard in card.MutuallyExclusiveCards)
                {
                    if (exCard != null && OwnedCardIds.Contains(exCard.CardID))
                    {
                        isExcluded = true;
                        break;
                    }
                }
                if (isExcluded) continue;
            }

            // Modifier 미리 생성하여 타입 확인
            ICardModifier tempModifier = CardModifierFactory.Create(card.AbilityID);
            if (tempModifier == null)
            {
                Debug.LogWarning($"[PlayerCardSystem] 처리할 수 없는 AbilityID라 카드 후보에서 제외합니다: {card.AbilityID}");
                continue;
            }
            bool isStatBoost = (tempModifier is StatBoostModifierBase) || (tempModifier is FixedStatBoostModifierBase);

            if (tempModifier is StatBoostModifierBase statModifier)
            {
                float currentBonus = _statBonuses.GetValueOrDefault(statModifier.TargetStat, 0f);
                float maxBonus = _cardConfig.GetMaxBonus(statModifier.TargetStat);
                
                // 현재 보너스가 이미 최대치 이상이면 제외
                if (currentBonus >= maxBonus) continue;
            }
            else if (tempModifier is FixedStatBoostModifierBase fixedModifier)
            {
                float currentBonus = _statBonuses.GetValueOrDefault(fixedModifier.TargetStat, 0f);
                float maxBonus = _cardConfig.GetMaxBonus(fixedModifier.TargetStat);
                
                // 현재 보너스가 이미 최대치 이상이면 제외
                if (currentBonus >= maxBonus) continue;
            }
            // 무기 전용 카드 무기 타입 체크
            if (card.Category == AbilityCategory.Melee && currentWeaponType != WeaponType.Melee)
                continue;
            if (card.Category == AbilityCategory.Ranged && currentWeaponType != WeaponType.Ranged)
                continue;

            result.Add(card);
        }

        return result;
    }

    private CardData[] DrawCards(List<CardData> availableCards, int count)
    {
        var result = new CardData[count];
        var tempAvailable = new List<CardData>(availableCards);

        for (int i = 0; i < count; i++)
        {
            // 카드가 없으면 중단 (이론상 발생 안 함)
            if (tempAvailable.Count == 0) break;

            CardRarity rarity = RollRarity();
            var candidates = tempAvailable.Where(c => c.Rarity == rarity).ToList();

            if (candidates.Count == 0)
            {
                candidates = tempAvailable; // 해당 등급 없으면 전체 중에서
            }

            var picked = candidates[Random.Range(0, candidates.Count)];
            result[i] = picked;
            tempAvailable.Remove(picked); // 중복 뽑기 방지
        }

        return result;
    }

    private static CardData SelectTrainingCard(CardData[] drawnCards)
    {
        if (drawnCards == null || drawnCards.Length == 0)
        {
            return null;
        }

        CardData selected = null;
        for (int i = 0; i < drawnCards.Length; i++)
        {
            CardData candidate = drawnCards[i];
            if (candidate == null)
            {
                continue;
            }

            if (selected == null || candidate.Rarity > selected.Rarity)
            {
                selected = candidate;
            }
        }

        return selected;
    }

    private CardRarity RollRarity()
    {
        float roll = Random.value;

        if (roll < _cardConfig.ThreeStarChance)
            return CardRarity.ThreeStar;
        else if (roll < _cardConfig.ThreeStarChance + _cardConfig.TwoStarChance)
            return CardRarity.TwoStar;
        else
            return CardRarity.OneStar;
    }

    private WeaponType GetCurrentWeaponType()
    {
        if (_weaponSystem == null || _weaponSystem.CurrentWeaponData == null)
            return WeaponType.Ranged;

        return _weaponSystem.CurrentWeaponData is MeleeWeaponData 
            ? WeaponType.Melee 
            : WeaponType.Ranged;
    }

    #endregion

    #region Card Selection

    [TargetRpc]
    private void RPC_ShowCardSelection(NetworkConnection conn, string[] cardIds)
    {
        if (UIManager.Instance == null)
        {
            Debug.LogError("[PlayerCardSystem] UIManager.Instance가 null입니다!");
            return;
        }

        UIManager.Instance.ShowCardSelection(cardIds);
    }

    [ServerRpc(RequireOwnership = true)]
    public void RPC_SelectCard(int cardIndex)
    {
        if (!GameStateGate.CanProcessCards())
        {
            return;
        }

        if (_currentDrawnCards == null || cardIndex < 0 || cardIndex >= _currentDrawnCards.Length)
        {
            Debug.LogWarning("[PlayerCardSystem] 유효하지 않은 카드 인덱스");
            return;
        }

        CardData selected = _currentDrawnCards[cardIndex];
        ApplyCard(selected);

        CardDrawStacks.Value--;
        OwnedCardIds.Add(selected.CardID);
        _currentDrawnCards = null;
    }

    #endregion

    #region Card Application

    private void ApplyCard(CardData card)
    {
        ICardModifier modifier = ApplyCardEffectInternal(card);
        
        // 새로 획득한 카드인 경우 OnAcquired 호출
        // HealthBoost는 OnAcquired에서 자동으로 HP 회복 처리
        if (modifier != null)
        {
            modifier.OnAcquired(_playerCombat);
        }
    }

    #endregion

    #region Runtime Stat Effects

    /// <summary>
    /// 일정 시간 동안 고정 이동속도 보너스를 적용합니다.
    /// </summary>
    /// <param name="amount">적용할 고정 이동속도 보너스입니다.</param>
    /// <param name="duration">지속 시간입니다.</param>
    public void ApplyTimedSpeedBonus(float amount, float duration)
    {
        if (!IsServerInitialized || amount <= 0f || duration <= 0f)
        {
            return;
        }

        SyncRuntimeSpeedBonus.Value = Mathf.Max(SyncRuntimeSpeedBonus.Value, amount);
        _runtimeSpeedBonusEndTime = Mathf.Max(_runtimeSpeedBonusEndTime, Time.time + duration);
    }

    private void UpdateRuntimeSpeedBonus()
    {
        if (SyncRuntimeSpeedBonus.Value <= 0f || Time.time < _runtimeSpeedBonusEndTime)
        {
            return;
        }

        SyncRuntimeSpeedBonus.Value = 0f;
        _runtimeSpeedBonusEndTime = 0f;
    }

    #endregion

    #region Modifier Management

    private void AddModifier(string id, ICardModifier modifier)
    {
        _modifierById[id] = modifier;
        _modifiersDirty = true;
    }

    private void RemoveModifier(string id)
    {
        if (_modifierById.Remove(id))
        {
            _modifiersDirty = true;
        }
    }

    private List<ICardModifier> GetSortedModifiers()
    {
        if (_modifiersDirty)
        {
            _sortedModifiers = _modifierById.Values.OrderBy(m => m.Priority).ToList();
            _modifiersDirty = false;
        }
        return _sortedModifiers;
    }

    #endregion

    #region Weapon Change Handler

    public void HandleWeaponChange(WeaponType newType)
    {
        // 무기 전용 카드는 획득 후보에서만 현재 무기 타입을 제한합니다.
        // 획득 후 무기를 바꿔도 카드를 제거하지 않고, 각 Modifier가 SourceWeaponType을 확인해 효과 적용 여부를 결정합니다.
    }

    #endregion

    #region Pipeline Processing

    public FirePipelineData ProcessFire(FirePipelineData data)
    {
        // 스탯 보너스 적용
        float atkBonus = GetStatBonus(StatType.Attack);
        data.FinalDamage = data.BaseDamage * (1f + atkBonus);
        data.FinalProjectileCount = data.BaseProjectileCount;
        data.FinalRange = data.BaseRange;

        // Modifier 적용 (정렬된 캐시 사용)
        foreach (var modifier in GetSortedModifiers())
        {
            modifier.ModifyFire(ref data);
        }
        
        return data;
    }

    public DamagePipelineData ProcessDamage(DamagePipelineData data)
    {
        data.FinalDamage = data.IncomingDamage * (1f - data.DamageReduction);

        // Modifier 적용
        foreach (var modifier in GetSortedModifiers())
        {
            modifier.ModifyDamage(ref data);
        }
        
        return data;
    }

    public DamagePipelineData ProcessOutgoingDamage(DamagePipelineData data)
    {
        data.CriticalMultiplier = data.CriticalMultiplier > 0f
            ? data.CriticalMultiplier
            : CardModifierUtility.DEFAULT_CRITICAL_MULTIPLIER;

        CardModifierUtility.TryApplyCritical(ref data, GetStatBonus(StatType.CriticalChance));

        foreach (var modifier in GetSortedModifiers())
        {
            modifier.ModifyOutgoingDamage(ref data);
        }

        return data;
    }

    public void NotifyHit(PlayerCombat attacker, IDamageable target, float damageDealt, Vector3 hitPosition)
    {
        foreach (var modifier in GetSortedModifiers())
        {
            modifier.OnHit(attacker, target, damageDealt, hitPosition);
        }
    }

    public void NotifyDamaged(PlayerCombat owner, NetworkConnection attacker, float damageTaken, Vector3 hitPosition)
    {
        foreach (var modifier in GetSortedModifiers())
        {
            modifier.OnDamaged(owner, attacker, damageTaken, hitPosition);
        }
    }

    public void NotifyDash(PlayerController controller)
    {
        foreach (var modifier in GetSortedModifiers())
        {
            modifier.OnDash(controller);
        }
    }

    public bool TryHandleFatalDamage(PlayerCombat owner, NetworkConnection killer, Vector3 hitPosition)
    {
        foreach (var modifier in GetSortedModifiers())
        {
            if (modifier.TryHandleFatalDamage(owner, killer, hitPosition))
            {
                return true;
            }
        }

        return false;
    }

    public void NotifyKill(PlayerCombat killer, IDamageable victim)
    {
        foreach (var modifier in GetSortedModifiers())
        {
            modifier.OnKill(killer, victim);
        }
    }

    #endregion

    #region Stat Getters

    public float GetStatBonus(StatType stat)
    {
        float totalBonus = _statBonuses.GetValueOrDefault(stat, 0f);

        foreach (var modifier in GetSortedModifiers())
        {
            if (modifier is not StatBoostModifierBase && modifier is not FixedStatBoostModifierBase)
            {
                totalBonus += modifier.GetStatBonus(stat);
            }

            if (modifier is IDynamicStatCardModifier dynamicStatModifier)
            {
                totalBonus += dynamicStatModifier.GetDynamicStatBonus(stat);
            }
        }

        return totalBonus;
    }

    /// <summary>
    /// 속도 고정값 보너스 (PlayerController에서 사용)
    /// </summary>
    public float GetSpeedBonus()
    {
        // SyncVar 값 직접 사용 (CSP 동기화를 위해 즉시 반영)
        return SyncSpeedBonus.Value + SyncRuntimeSpeedBonus.Value;
    }

    /// <summary>
    /// 이동속도 비율 보너스 배수입니다.
    /// </summary>
    public float GetSpeedMultiplier()
    {
        return 1f + GetStatBonus(StatType.SpeedPercent);
    }

    /// <summary>
    /// HP 고정값 보너스 (PlayerCombat에서 사용)
    /// </summary>
    public float GetHealthBonus()
    {
        return GetStatBonus(StatType.Health);
    }

    /// <summary>
    /// 고정 방어력 보너스입니다.
    /// </summary>
    public float GetFlatDefenseBonus()
    {
        return GetStatBonus(StatType.DefenseFlat);
    }

    /// <summary>
    /// 공격속도 배수 (NetworkedWeapon에서 사용)
    /// 높을수록 빠름 (1.0 + bonus)
    /// </summary>
    public float GetAttackSpeedMultiplier()
    {
        return 1f + GetStatBonus(StatType.AttackSpeed);
    }

    /// <summary>
    /// 장전속도 배수 (NetworkedWeapon에서 사용)
    /// 높을수록 빠름 (1.0 + bonus)
    /// </summary>
    public float GetReloadSpeedMultiplier()
    {
        return 1f + GetStatBonus(StatType.ReloadSpeed);
    }

    /// <summary>
    /// 대시 쿨다운 배수 (PlayerController에서 사용)
    /// 감소이므로 (1.0 - bonus), 최소 0.1 보장
    /// </summary>
    public float GetDashCooldownMultiplier()
    {
        return Mathf.Max(0.1f, 1f - GetStatBonus(StatType.DashCooldown));
    }

    /// <summary>
    /// 시야 범위 배수입니다.
    /// </summary>
    public float GetVisionRangeMultiplier()
    {
        return 1f + GetStatBonus(StatType.VisionRange);
    }

    /// <summary>
    /// 상태이상 지속시간 배수입니다.
    /// </summary>
    public float GetIncomingStatusDurationMultiplier()
    {
        return Mathf.Clamp(1f - GetStatBonus(StatType.StatusDurationReduction), 0.1f, 1f);
    }

    /// <summary>
    /// 아이템 획득 반경 배수입니다.
    /// </summary>
    public float GetPickupRadiusMultiplier()
    {
        return 1f + GetStatBonus(StatType.PickupRadius);
    }

    /// <summary>
    /// 스킬 쿨타임 지속시간 배수입니다.
    /// 회복 속도가 증가할수록 실제 쿨타임은 짧아집니다.
    /// </summary>
    public float GetSkillCooldownDurationMultiplier()
    {
        return 1f / Mathf.Max(0.1f, 1f + GetStatBonus(StatType.SkillCooldownRecovery));
    }

    /// <summary>
    /// 현재 무기 타입 기준으로 탄약 소비를 보존해야 하는지 반환합니다.
    /// </summary>
    public bool ShouldPreserveAmmo(WeaponType weaponType)
    {
        foreach (var modifier in GetSortedModifiers())
        {
            if (modifier is IAmmoPolicyCardModifier ammoPolicy && ammoPolicy.ShouldPreserveAmmo(weaponType))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 카드가 지정 상태이상 적용을 막는지 반환합니다.
    /// </summary>
    public bool BlocksStatusEffect(StatusEffectType statusEffectType)
    {
        foreach (var modifier in GetSortedModifiers())
        {
            if (modifier is IStatusImmunityCardModifier immunity && immunity.BlocksStatusEffect(statusEffectType))
            {
                return true;
            }
        }

        return false;
    }

    #endregion

    #region Session Reset

    /// <summary>
    /// 세션 종료 시 초기화
    /// </summary>
    public void ResetSession()
    {
        _statBonuses.Clear();
        _modifierById.Clear();
        _sortedModifiers.Clear();
        _modifiersDirty = false;
        _commonAbilityId = null;
        _weaponAbilityId = null;
        _cardGrantTimer = 0f;
        _currentDrawnCards = null;

        OwnedCardIds.Clear();
        CardDrawStacks.Value = 0;
    }

    #endregion
}
