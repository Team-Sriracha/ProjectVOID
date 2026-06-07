using FishNet.Connection;
using FishNet.Object;
using UnityEngine;
using System;
using System.Collections.Generic;

/// <summary>
/// 피격 시 개방 및 아이템 드랍을 서버 권한으로 처리합니다.
/// </summary>
public class LootBox : NetworkBehaviour, IDamageable
{
    #region Serialized Fields

    [Header("체력 설정")]
    [Tooltip("LootBox의 최대 체력")]
    [SerializeField] private float _maxHealth = 50f;

    [Header("아이템 설정")]
    [Tooltip("최소 드랍 개수")]
    [SerializeField] private int _minItemCount = 1;

    [Tooltip("최대 드랍 개수")]
    [SerializeField] private int _maxItemCount = 3;

    [Tooltip("앞으로 날아가는 속도")]
    [SerializeField] private float _forwardSpeed = 3f;

    [Tooltip("위로 튀어오르는 속도")]
    [SerializeField] private float _upwardSpeed = 5f;

    [Tooltip("아이템이 퍼지는 범위 (반지름)")]
    [SerializeField] private float _spreadRadius = .5f;

    [Tooltip("드랍 위치 안전 검사용 아이템 반경")]
    [Min(0.05f)]
    [SerializeField] private float _dropCollisionRadius = 0.35f;

    [Tooltip("드랍 방향 무작위 흔들림 각도")]
    [Range(0f, 45f)]
    [SerializeField] private float _dropDirectionJitterAngle = 18f;

    [Header("초기화 설정")]
    [Tooltip("LootBox가 다시 사용 가능해지는 시간 (초)")]
    private float _resetTime = 30f;

    [Header("상태 공개 설정")]
    [Tooltip("열림/닫힘 상태를 시야 안 클라이언트에게만 갱신하는 주기")]
    [SerializeField, Min(0.05f)] private float _stateVisibilityCheckInterval = 0.15f;

    [Header("오디오 설정")]
    [Tooltip("LootBox가 열릴 때 재생할 사운드")]
    [SerializeField] private AudioCue _openAudioCue;

    [Tooltip("LootBox가 닫힐 때 재생할 사운드")]
    [SerializeField] private AudioCue _closeAudioCue;

    [Header("아이템 풀 설정")]
    [Tooltip("이 LootBox에서 드랍 가능한 아이템 풀")]
    [SerializeField] private LootBoxItemPool _itemPool;

    #endregion

    #region Private Fields

    private readonly HashSet<NetworkConnection> _stateVisibleConnections = new();
    private readonly Dictionary<int, bool> _knownOpenedByClientId = new();
    private readonly List<NetworkConnection> _connectionsToForget = new();
    private readonly List<int> _clientIdsToForget = new();

    private Animator _animator;
    private Collider _collider;
    private float _resetEndTime;
    private float _serverHealth;
    private bool _serverIsOpened;
    private float _nextStateVisibilityCheckTime;

    #endregion

    #region Properties

    public bool IsAlive => !IsServerInitialized || (_serverHealth > 0f && !_serverIsOpened);

    /// <summary>
    /// 서버 권한 LootBox 최대 체력입니다.
    /// </summary>
    public float MaxHealth => _maxHealth;

    /// <summary>
    /// 서버 권한 LootBox 현재 체력입니다.
    /// </summary>
    public float ServerHealth => _serverHealth;

    /// <summary>
    /// 서버 권한 LootBox 현재 체력 비율입니다.
    /// </summary>
    public float Health01 => Mathf.Clamp01(_serverHealth / Mathf.Max(_maxHealth, 0.01f));

    public void SetResetTime(float time)
    {
        _resetTime = time;
    }

    #endregion

    #region Animation Hashes

    private static readonly int ANIM_HIT = Animator.StringToHash("Hit");
    private static readonly int ANIM_IS_OPEN = Animator.StringToHash("isOpen");

    #endregion

    #region Fishnet Lifecycle

    public override void OnStartServer()
    {
        base.OnStartServer();

        CacheComponents();
        _serverHealth = _maxHealth;
        _serverIsOpened = false;
        _resetEndTime = 0f;
        _nextStateVisibilityCheckTime = 0f;
        _stateVisibleConnections.Clear();
        _knownOpenedByClientId.Clear();
        ApplyServerColliderState(true);

        TimeManager.OnTick += OnTick;
    }

    public override void OnStartClient()
    {
        base.OnStartClient();

        CacheComponents();
        ApplyUnknownState();
    }

    public override void OnStopServer()
    {
        base.OnStopServer();

        if (TimeManager != null)
        {
            TimeManager.OnTick -= OnTick;
        }

        _stateVisibleConnections.Clear();
        _knownOpenedByClientId.Clear();
        _connectionsToForget.Clear();
        _clientIdsToForget.Clear();
    }

    private void OnTick()
    {
        if (!IsServerInitialized)
        {
            return;
        }

        if (!GameStateGate.CanProcessCombat())
        {
            return;
        }

        if (_serverIsOpened && _resetEndTime > 0f && Time.time >= _resetEndTime)
        {
            ResetBox();
        }

        if (Time.time >= _nextStateVisibilityCheckTime)
        {
            _nextStateVisibilityCheckTime = Time.time + _stateVisibilityCheckInterval;
            RefreshStateVisibility(true);
        }
    }

    #endregion

    #region IDamageable Implementation

    /// <inheritdoc />
    public void TakeDamage(
        float damage,
        NetworkConnection attacker,
        Vector3 hitPosition = default,
        DamageReactionData reactionData = default)
    {
        if (!GameStateGate.CanProcessCombat() ||
            !IsServerInitialized ||
            _serverIsOpened ||
            _serverHealth <= 0f)
        {
            return;
        }

        _serverHealth -= damage;
        RefreshStateVisibility(false);
        SendToStateVisibleConnections(TargetRpc_PlayHitAnimation);

        if (_serverHealth <= 0f)
        {
            OpenBox();
        }
    }

    #endregion

    #region Box Opening

    private void OpenBox()
    {
        if (!IsServerInitialized || _serverIsOpened)
        {
            return;
        }

        RefreshStateVisibility(false);
        _serverIsOpened = true;
        _serverHealth = 0f;
        ApplyServerColliderState(false);

        SendOpenAnimationToVisibleConnections();

        SpawnLoot();

        _resetEndTime = Time.time + _resetTime;
    }

    private void ResetBox()
    {
        if (!IsServerInitialized || !_serverIsOpened)
        {
            return;
        }

        RefreshStateVisibility(false);
        _serverHealth = _maxHealth;
        _serverIsOpened = false;
        _resetEndTime = 0f;
        ApplyServerColliderState(true);
        SendCloseAnimationToKnownOpenConnections();
    }

    private void SpawnLoot()
    {
        if (!IsServerInitialized)
            return;

        // ItemPool 우선, 없으면 ItemDatabase 폴백
        IReadOnlyList<ItemData> itemList = null;
        bool useItemPool = _itemPool != null && !_itemPool.IsEmpty;

        if (!useItemPool)
        {
            itemList = ItemDatabase.GetLootableItems();
            if (itemList == null || itemList.Count == 0)
            {
                Debug.LogError($"[LootBox] 드랍 가능한 아이템이 없습니다!");
                return;
            }
        }

        TierDropRateByTime tierRates = new TierDropRateByTime { NormalRate = 100f };
        if (GameStateManager.Instance != null)
        {
            tierRates = GameStateManager.Instance.GetCurrentTierDropRates();
        }
        else
        {
            Debug.LogWarning("[LootBox] GameStateManager.Instance가 null입니다!");
        }

        int spawnCount = UnityEngine.Random.Range(_minItemCount, _maxItemCount + 1);

        Vector3 dropOrigin = transform.position;
        Vector3 spawnCenter = dropOrigin + Vector3.up * 1f;
        Vector3 forwardDir = transform.forward;
        float estimatedLandingDistance = ItemDropUtility.EstimateHorizontalFlightDistance(
            _forwardSpeed,
            _upwardSpeed,
            ItemDropUtility.DEFAULT_GRAVITY,
            0.5f);

        for (int i = 0; i < spawnCount; i++)
        {
            ItemTier selectedTier = SelectTierByProbability(tierRates);

            ItemData randomItem;
            if (useItemPool)
            {
                randomItem = _itemPool.GetRandomItem();
            }
            else
            {
                randomItem = itemList[UnityEngine.Random.Range(0, itemList.Count)];
            }

            if (randomItem == null || randomItem.ModelPrefab == null)
            {
                Debug.LogWarning($"[LootBox] 아이템 스폰 실패 (null)");
                continue;
            }

            float baseAngle = spawnCount > 0 ? (360f / spawnCount) * i : 0f;
            float jitterAngle = UnityEngine.Random.Range(-_dropDirectionJitterAngle, _dropDirectionJitterAngle);
            Vector3 launchDirection = Quaternion.Euler(0f, baseAngle + jitterAngle, 0f) * forwardDir;
            float landingDistance = Mathf.Max(
                _spreadRadius,
                estimatedLandingDistance * UnityEngine.Random.Range(0.75f, 1.15f));

            if (!ItemDropUtility.TryFindSafeDropPosition(
                    dropOrigin,
                    launchDirection,
                    landingDistance,
                    out Vector3 landingPosition,
                    _dropCollisionRadius))
            {
                landingPosition = dropOrigin + launchDirection.normalized * Mathf.Max(_spreadRadius, 0.5f) +
                                  Vector3.up * ItemDropUtility.DEFAULT_ITEM_CENTER_HEIGHT;
            }

            try
            {
                Vector3 spawnPosition = spawnCenter;

                NetworkObject itemPrefab = randomItem.ModelPrefab.GetComponent<NetworkObject>();
                if (itemPrefab == null)
                {
                    Debug.LogError($"[LootBox] {randomItem.ItemName}의 ModelPrefab에 NetworkObject가 없습니다!");
                    continue;
                }

                NetworkObject itemObj = Instantiate(itemPrefab, spawnPosition, Quaternion.Euler(0, -90, 0));
                PrepareDroppedItemForSpawn(itemObj);

                NetworkedItem networkedItem = itemObj.GetComponent<NetworkedItem>();
                if (networkedItem != null)
                {
                    networkedItem.ItemID.Value = randomItem.ItemID;
                    Vector3 initialVelocity = ItemDropUtility.CalculateLaunchVelocity(
                        spawnPosition,
                        landingPosition,
                        _upwardSpeed,
                        networkedItem.DropGravity);
                    networkedItem.PrepareAsWorldDrop(spawnPosition, Quaternion.Euler(0, -90, 0), initialVelocity);

                    if (randomItem is ConsumableItemData consumable)
                    {
                        networkedItem.Tier.Value = consumable.ConsumableType switch
                        {
                            ConsumableType.Health => ItemTier.Normal,
                            ConsumableType.Ammo => ItemTier.Rare,
                            _ => ItemTier.Normal
                        };
                    }
                    else if (randomItem is UsableItemData usableItem)
                    {
                        networkedItem.Tier.Value = usableItem.FixedTier;
                    }
                    else
                    {
                        networkedItem.Tier.Value = selectedTier;
                    }
                }

                ServerManager.Spawn(itemObj);
            }
            catch (Exception e)
            {
                Debug.LogError($"[LootBox] Exception during Spawn: {e.Message}\n{e.StackTrace}");
            }
        }
    }

    private static void PrepareDroppedItemForSpawn(NetworkObject itemObj)
    {
        if (itemObj == null || itemObj.IsGlobal || !IsLocalMultiplayerTestMode())
        {
            return;
        }

        itemObj.SetIsGlobal(true);
    }

    private static bool IsLocalMultiplayerTestMode()
    {
        if (global::NetworkManager.Instance == null)
        {
            return false;
        }

        var connectionInfo = global::NetworkManager.Instance.GetCurrentConnectionInfo();
        return connectionInfo.HasValue && connectionInfo.Value.IsLocalTest;
    }

    /// <summary>
    /// 확률에 따라 등급을 랜덤 선택합니다.
    /// </summary>
    private ItemTier SelectTierByProbability(TierDropRateByTime rates)
    {
        float roll = UnityEngine.Random.Range(0f, 100f);
        float cumulative = 0f;

        cumulative += rates.LegendaryRate;
        if (roll < cumulative) return ItemTier.Legendary;

        cumulative += rates.UniqueRate;
        if (roll < cumulative) return ItemTier.Unique;

        cumulative += rates.EpicRate;
        if (roll < cumulative) return ItemTier.Epic;

        cumulative += rates.RareRate;
        if (roll < cumulative) return ItemTier.Rare;

        return ItemTier.Normal;
    }

    #endregion

    #region Visibility State Sync

    private void RefreshStateVisibility(bool sendStateToNewVisible)
    {
        if (!IsServerInitialized || ServerManager == null || NetworkObject == null)
        {
            return;
        }

        RemoveDisconnectedKnownStates();
        _connectionsToForget.Clear();

        foreach (NetworkConnection connection in _stateVisibleConnections)
        {
            if (!IsRegisteredConnection(connection) || !CanConnectionSeeState(connection))
            {
                _connectionsToForget.Add(connection);
            }
        }

        for (int i = 0; i < _connectionsToForget.Count; i++)
        {
            _stateVisibleConnections.Remove(_connectionsToForget[i]);
        }

        _connectionsToForget.Clear();

        foreach (NetworkConnection connection in ServerManager.Clients.Values)
        {
            if (!IsRegisteredConnection(connection) || _stateVisibleConnections.Contains(connection))
            {
                continue;
            }

            if (!CanConnectionSeeState(connection))
            {
                continue;
            }

            _stateVisibleConnections.Add(connection);

            if (sendStateToNewVisible)
            {
                SendKnownStateIfChanged(connection, _serverIsOpened);
            }
        }
    }

    private bool IsRegisteredConnection(NetworkConnection connection)
    {
        return connection != null &&
               connection.IsActive &&
               ServerManager != null &&
               ServerManager.Clients.ContainsKey(connection.ClientId);
    }

    private bool CanConnectionSeeState(NetworkConnection connection)
    {
        int teamMask = VisionTeamUtility.GetTeamMaskForConnection(connection);
        return VisionSourceRegistry.IsNetworkObjectVisibleToTeam(NetworkObject, teamMask);
    }

    private void SendToStateVisibleConnections(Action<NetworkConnection> send)
    {
        if (send == null)
        {
            return;
        }

        _connectionsToForget.Clear();

        foreach (NetworkConnection connection in _stateVisibleConnections)
        {
            if (!IsRegisteredConnection(connection))
            {
                _connectionsToForget.Add(connection);
                continue;
            }

            send(connection);
        }

        for (int i = 0; i < _connectionsToForget.Count; i++)
        {
            _stateVisibleConnections.Remove(_connectionsToForget[i]);
        }

        _connectionsToForget.Clear();
    }

    private void SendOpenAnimationToVisibleConnections()
    {
        SendToStateVisibleConnections(connection =>
        {
            MarkKnownState(connection, true);
            TargetRpc_PlayOpenAnimation(connection);
        });
    }

    private void SendCloseAnimationToKnownOpenConnections()
    {
        RemoveDisconnectedKnownStates();

        foreach (NetworkConnection connection in ServerManager.Clients.Values)
        {
            if (!IsRegisteredConnection(connection) ||
                !_knownOpenedByClientId.TryGetValue(connection.ClientId, out bool knownOpened) ||
                !knownOpened)
            {
                continue;
            }

            bool playAudio = _stateVisibleConnections.Contains(connection);
            MarkKnownState(connection, false);
            TargetRpc_PlayIdleAnimation(connection, playAudio);
        }
    }

    private void SendKnownStateIfChanged(NetworkConnection connection, bool isOpened)
    {
        if (!IsRegisteredConnection(connection))
        {
            return;
        }

        if (_knownOpenedByClientId.TryGetValue(connection.ClientId, out bool knownOpened) && knownOpened == isOpened)
        {
            return;
        }

        MarkKnownState(connection, isOpened);
        TargetRpc_ApplyKnownState(connection, isOpened);
    }

    private void MarkKnownState(NetworkConnection connection, bool isOpened)
    {
        if (connection == null)
        {
            return;
        }

        _knownOpenedByClientId[connection.ClientId] = isOpened;
    }

    private void RemoveDisconnectedKnownStates()
    {
        if (ServerManager == null)
        {
            _knownOpenedByClientId.Clear();
            return;
        }

        _clientIdsToForget.Clear();

        foreach (int clientId in _knownOpenedByClientId.Keys)
        {
            if (!ServerManager.Clients.ContainsKey(clientId))
            {
                _clientIdsToForget.Add(clientId);
            }
        }

        for (int i = 0; i < _clientIdsToForget.Count; i++)
        {
            _knownOpenedByClientId.Remove(_clientIdsToForget[i]);
        }

        _clientIdsToForget.Clear();
    }

    #endregion

    #region RPC Methods

    [TargetRpc]
    private void TargetRpc_PlayHitAnimation(NetworkConnection conn)
    {
        CacheComponents();

        if (_animator != null)
        {
            _animator.enabled = true;
            _animator.SetTrigger(ANIM_HIT);
        }
    }

    [TargetRpc]
    private void TargetRpc_PlayOpenAnimation(NetworkConnection conn)
    {
        CacheComponents();
        ApplyKnownState(true);
        AudioManager.Instance?.PlayAttachedOneShot(_openAudioCue, transform, Vector3.up);
    }

    [TargetRpc]
    private void TargetRpc_PlayIdleAnimation(NetworkConnection conn, bool playAudio)
    {
        CacheComponents();
        ApplyKnownState(false);

        if (playAudio)
        {
            AudioManager.Instance?.PlayAttachedOneShot(_closeAudioCue, transform, Vector3.up);
        }
    }

    [TargetRpc]
    private void TargetRpc_ApplyKnownState(NetworkConnection conn, bool isOpened)
    {
        CacheComponents();
        ApplyKnownState(isOpened);
    }

    #endregion

    #region Helper Methods

    private void CacheComponents()
    {
        if (_animator == null)
        {
            _animator = GetComponent<Animator>();
        }

        if (_collider == null)
        {
            _collider = GetComponent<Collider>();
        }
    }

    private void ApplyServerColliderState(bool enabled)
    {
        CacheComponents();

        if (_collider != null)
        {
            _collider.enabled = enabled;
        }
    }

    private void ApplyKnownState(bool isOpened)
    {
        if (_animator != null)
        {
            _animator.enabled = true;
            _animator.ResetTrigger(ANIM_HIT);
            _animator.SetBool(ANIM_IS_OPEN, isOpened);
        }

        if (_collider != null && !IsServerInitialized)
        {
            _collider.enabled = !isOpened;
        }
    }

    private void ApplyUnknownState()
    {
        if (_animator != null)
        {
            _animator.enabled = true;
            _animator.ResetTrigger(ANIM_HIT);
            _animator.SetBool(ANIM_IS_OPEN, false);
        }

        if (_collider != null && !IsServerInitialized)
        {
            _collider.enabled = true;
        }
    }

    #endregion
}
