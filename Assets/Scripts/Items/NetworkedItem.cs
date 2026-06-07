using FishNet;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Connection;
using FishNet.Component.Transforming;
using UnityEngine;

/// <summary>
/// 월드 드랍 아이템 (서버 권한)
/// </summary>
public class NetworkedItem : NetworkBehaviour
{
    #region SyncVars

    public readonly SyncVar<string> ItemID = new();

    /// <summary>
    /// 아이템 소유자 (null이면 월드에 드랍된 상태)
    /// </summary>
    public readonly SyncVar<NetworkConnection> OwnerConnection = new();

    /// <summary>
    /// 아이템을 장착한 플레이어 NetworkObject의 ObjectId입니다.
    /// 실제 클라이언트 소유자가 없는 서버 봇도 플레이어와 같은 장착 흐름을 사용하기 위해 보관합니다.
    /// </summary>
    public readonly SyncVar<int> OwnerObjectId = new();

    /// <summary>
    /// 드랍 상태 여부 (클라이언트 동기화를 위한 명시적 플래그)
    /// </summary>
    public readonly SyncVar<bool> IsDropped = new(new SyncTypeSettings(WritePermission.ServerOnly, ReadPermission.Observers));

    /// <summary>
    /// 총기 아이템의 현재 탄약 (드랍/픽업 간 유지용)
    /// </summary>
    public readonly SyncVar<int> CurrentAmmo = new();

    /// <summary>
    /// 총기 아이템의 보유 탄약 (드랍/픽업 간 유지용)
    /// </summary>
    public readonly SyncVar<int> TotalAmmo = new();

    /// <summary>
    /// 근접무기 스킬의 남은 충전 횟수 (드랍/픽업 간 유지용)
    /// </summary>
    public readonly SyncVar<int> SkillCharges = new();

    /// <summary>
    /// 잔량형 아이템의 남은 충전량입니다.
    /// </summary>
    public readonly SyncVar<float> RemainingCharge = new();

    /// <summary>
    /// 잔량형 아이템의 최대 충전량입니다.
    /// </summary>
    public readonly SyncVar<float> MaxCharge = new();

    /// <summary>
    /// 드랍된 위치 (떠다니기 기준점)
    /// </summary>
    public readonly SyncVar<Vector3> DroppedPosition = new();

    /// <summary>
    /// 현재 속도 (서버에서 수동 물리 계산용)
    /// </summary>
    public readonly SyncVar<Vector3> CurrentVelocity = new();

    /// <summary>
    /// 착지 여부 (클라이언트 동기화용)
    /// </summary>
    public readonly SyncVar<bool> HasLanded = new();

    /// <summary>
    /// 아이템 등급 (드랍 시 서버에서 랜덤 결정)
    /// </summary>
    public readonly SyncVar<ItemTier> Tier = new(ItemTier.Normal);

    #endregion

    #region Serialized Fields

    [Header("드랍 효과 설정")]
    [Tooltip("착지 후 아이템 본체에 위아래 이동과 회전을 적용할지 여부입니다. 드론처럼 모델 자체가 살아 움직이는 것처럼 보이면 끕니다.")]
    [SerializeField] private bool _enableDroppedIdleMotion = true;

    [Tooltip("위아래로 떠다니는 속도")]
    [SerializeField] private float _bobbingSpeed = 1f;

    [Tooltip("떠다니는 높이")]
    [SerializeField] private float _bobbingHeight = 0.3f;

    [Tooltip("회전 속도 (도/초)")]
    [SerializeField] private float _rotationSpeed = 30f;

    [Header("물리 설정")]
    [Tooltip("중력 가속도")]
    [SerializeField] private float _gravity = 9.81f;

    [Tooltip("바닥 감지 거리")]
    [SerializeField] private float _groundCheckDistance = 0.1f;
    
    [Tooltip("바닥 감지 레이어 마스크 (예: Ground)")]
    [SerializeField] private LayerMask _groundLayerMask = 1;

    [Header("드랍 안전 보정")]
    [Tooltip("드랍 이동 중 벽/오브젝트와 겹치지 않도록 검사할 반경입니다.")]
    [Min(0.05f)]
    [SerializeField] private float _dropCollisionRadius = 0.35f;

    [Tooltip("드랍 이동과 착지 시 끼임을 막는 장애물 레이어입니다. 비어 있으면 Wall, MapObject, LootBox, DeployableHitbox를 사용합니다.")]
    [SerializeField] private LayerMask _dropObstacleLayers;

    [Header("픽업 판정")]
    [Tooltip("서버에서 허용하는 최대 픽업 거리입니다.")]
    [Min(0.1f)]
    [SerializeField] private float _pickupRadius = 2f;

    [Tooltip("플레이어 위치에서 픽업 시야선을 검사할 높이입니다.")]
    [Min(0f)]
    [SerializeField] private float _pickupSampleHeight = 1f;

    [Tooltip("픽업을 막는 레이어입니다. 비어 있으면 Wall, MapObject, LootBox를 사용합니다.")]
    [SerializeField] private LayerMask _pickupObstacleLayers;

    [Header("디버그")]
    [SerializeField] private bool _enableEquipmentVisibilityDebug = false;

    #endregion

    #region Private Fields

    private ItemData _itemData;
    private Collider _collider;
    private NetworkConnection _previousOwner;
    private int _previousOwnerObjectId;
    private float _bobbingTime;
    private GameObject _dropEffectInstance;
    private Rigidbody _rigidbody;
    private Transform _currentAttachPoint;
    private Vector3 _prefabLocalScale = Vector3.one;
    private bool _hasPrefabLocalScale;
    private VisionTarget _visionTarget;
    private string _lastOwnerResolutionDebugKey = string.Empty;
    private string _lastAttachPointFailureDebugKey = string.Empty;
    private string _lastAttachmentStateDebugKey = string.Empty;
    private bool _hasRenderSuppressionDebugState;
    private bool _lastRenderSuppressionDebugState;
    
    /// <summary>
    /// LootBox에서 스폰 시 설정되는 부모 Transform (같은 씬에 배치)
    /// </summary>
    [HideInInspector]
    public Transform TargetParent;

    private NetworkTransform _networkTransform;

    // 클라이언트 물리 보간용
    private bool _clientSimulating = false;
    private Vector3 _clientVelocity;
    private Vector3 _interpolateFrom;
    private float _interpolateProgress = 1f;
    private const float INTERPOLATE_DURATION = 0.2f;
    private const float SCALE_EPSILON = 0.0001f;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        CachePrefabLocalScale();
        EnsureFovRevealReady();
    }

    #endregion

    #region Fishnet Lifecycle

    public override void OnStartNetwork()
    {
        base.OnStartNetwork();

        OwnerObjectId.OnChange += OnOwnerObjectIdChanged;
        IsDropped.OnChange += OnIsDroppedChanged;
    }

    public override void OnStartServer()
    {
        base.OnStartServer();
        
        InitializeItem();
        LogEquipmentDebug("OnStartServer 완료");
        
        TimeManager.OnTick += OnTick;
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        EnsureFovRevealReady();
        
        // Tier 변경 콜백 구독 (클라이언트에서 등급 동기화 시 이펙트 갱신)
        Tier.OnChange += OnTierChanged;
        
        // 착지 상태 변경 콜백 구독 (클라이언트 보간용)
        HasLanded.OnChange += OnHasLandedChanged;
        
        // 클라이언트 물리 시뮬레이션 시작
        if (!IsServerInitialized && IsDropped.Value && !HasLanded.Value)
        {
            _clientSimulating = true;
            _clientVelocity = CurrentVelocity.Value;
        }
        
        InitializeItem();
        LogEquipmentDebug("OnStartClient 완료");
    }

    public override void OnStopNetwork()
    {
        base.OnStopNetwork();

        OwnerObjectId.OnChange -= OnOwnerObjectIdChanged;
        IsDropped.OnChange -= OnIsDroppedChanged;
    }

    public override void OnStopServer()
    {
        base.OnStopServer();
        
        if (TimeManager != null)
        {
            TimeManager.OnTick -= OnTick;
        }
    }

    public override void OnStopClient()
    {
        base.OnStopClient();
        
        Tier.OnChange -= OnTierChanged;
        HasLanded.OnChange -= OnHasLandedChanged;
    }

    /// <summary>
    /// Tier 변경 콜백 (클라이언트 동기화 시)
    /// </summary>
    private void OnTierChanged(ItemTier prev, ItemTier next, bool asServer)
    {
        // 클라이언트에서 등급이 변경되면 이펙트 재생성
        if (!asServer && IsDropped.Value)
        {
            RecreateDropEffect();
        }
    }

    /// <summary>
    /// 착지 상태 변경 콜백 (클라이언트 보간용)
    /// </summary>
    private void OnHasLandedChanged(bool prev, bool next, bool asServer)
    {
        // 서버에서는 무시
        if (asServer) return;
        
        // 착지 상태로 변경되면 부드러운 보간 시작
        if (next && !prev)
        {
            _clientSimulating = false;
            _interpolateFrom = transform.position;
            _interpolateProgress = 0f;
        }
    }

    private void OnOwnerObjectIdChanged(int prev, int next, bool asServer)
    {
        LogEquipmentDebug($"OwnerObjectId 변경: Prev={prev}, Next={next}, AsServer={asServer}");
    }

    private void OnIsDroppedChanged(bool prev, bool next, bool asServer)
    {
        LogEquipmentDebug($"IsDropped 변경: Prev={prev}, Next={next}, AsServer={asServer}");
    }

    /// <summary>
    /// 드랍 이펙트를 재생성합니다.
    /// </summary>
    private void RecreateDropEffect()
    {
        // 기존 이펙트 제거
        if (_dropEffectInstance != null)
        {
            Destroy(_dropEffectInstance);
            _dropEffectInstance = null;
        }
        
        // 새 이펙트 생성
        EnsureDropEffect();
    }

    private void InitializeItem()
    {
        CachePrefabLocalScale();

        // ItemID로 ItemData 로드
        _itemData = ItemDatabase.GetItem(ItemID.Value);

        if (_itemData == null)
        {
            Debug.LogError($"[NetworkedItem] ItemID '{ItemID.Value}'에 해당하는 ItemData를 찾을 수 없습니다!");
            return;
        }

        // Why: Rigidbody 가져오기 (항상 kinematic으로 설정)
        _rigidbody = GetComponent<Rigidbody>();
        if (_rigidbody != null)
        {
            _rigidbody.isKinematic = true;
            _rigidbody.useGravity = false;
        }

        // NetworkTransform 캐싱
        _networkTransform = GetComponent<NetworkTransform>();

        // Collider는 이미 프리팹에 설정됨
        _collider = GetComponent<Collider>();
        _visionTarget = GetComponent<VisionTarget>();

        // Owner 설정 시 즉시 위치 설정
        _previousOwner = OwnerConnection.Value;
        _previousOwnerObjectId = OwnerObjectId.Value;
        NetworkObject ownerObject = ResolveOwnerNetworkObject();
        if (ownerObject != null)
        {
            ApplyOwnerState(ownerObject);
        }
        else
        {
            // 드랍된 상태로 스폰
            if (_collider != null)
            {
                _collider.enabled = true;
                _collider.isTrigger = true;
            }

            // 서버에서 초기 상태 설정
            if (IsServerInitialized)
            {
                // 드랍 상태로 시작
                IsDropped.Value = true;
                
                // 총기 아이템 탄약 초기화
                if (_itemData is GunData gunData)
                {
                    if (CurrentAmmo.Value <= 0) CurrentAmmo.Value = gunData.MagazineSize;
                    if (TotalAmmo.Value <= 0) TotalAmmo.Value = gunData.MaxAmmo;
                }
                else if (_itemData is MeleeWeaponData meleeData &&
                         meleeData.HasSkill &&
                         meleeData.SkillData != null &&
                         meleeData.SkillData.UsesCharges &&
                         SkillCharges.Value <= 0)
                {
                    SkillCharges.Value = meleeData.SkillData.MaxCharges;
                }
                else if (_itemData is OxygenTankItemData oxygenTankData)
                {
                    InitializeChargeIfNeeded(oxygenTankData.TotalDamageCapacity);
                }

                if (CurrentVelocity.Value == Vector3.zero)
                {
                    // 초기 속도 없으면 즉시 착지 상태
                    HasLanded.Value = true;
                    DroppedPosition.Value = transform.position;
                }
            }
        }
        
        UpdateNetworkTransformState();
    }

    private void OnTick()
    {
        if (!IsServerInitialized) return;

        // Owner 변경 처리
        if (OwnerConnection.Value != _previousOwner || OwnerObjectId.Value != _previousOwnerObjectId)
        {
            _previousOwner = OwnerConnection.Value;
            _previousOwnerObjectId = OwnerObjectId.Value;
            ApplyOwnerState(ResolveOwnerNetworkObject());
        }

        // 서버 전용 물리 계산 (미착지 시)
        if (IsDropped.Value && !HasLanded.Value)
        {
            SimulatePhysics();
        }

        // 상태 기반 Collider 설정
        if (_collider != null)
        {
            _collider.enabled = IsDropped.Value;
            if (_collider.enabled) _collider.isTrigger = true;
        }
    }

    private void Update()
    {
        // Render() 역할 - 모든 클라이언트 매 프레임 실행
        // IsDropped SyncVar로 드랍 상태 판단 (NetworkConnection보다 안정적)
        bool isEquipped = !IsDropped.Value;
        bool shouldAttachToPlayer = ShouldAttachToPlayer(isEquipped);
        bool shouldSuppressEquippedRender = ShouldSuppressEquippedRender(isEquipped, shouldAttachToPlayer);

        RefreshColliderState(isEquipped);
        LogAttachmentStateIfChanged(isEquipped, shouldAttachToPlayer);
        
        if (shouldAttachToPlayer)
        {
            // 장착 표시가 필요한 상태 - 플레이어에게 부착
            UpdateAttachment();

            // 드랍 이펙트 비활성화 (Destroy 대신)
            if (_dropEffectInstance != null && _dropEffectInstance.activeSelf)
            {
                _dropEffectInstance.SetActive(false);
            }
        }
        else
        {
            DetachFromPlayer();

            if (!isEquipped)
            {
                // 드랍 이펙트 활성화 또는 생성
                EnsureDropEffect();

                // 클라이언트 물리 시뮬레이션 (서버가 아닌 경우)
                if (!IsServerInitialized)
                {
                    SimulateClientPhysics();
                }

                // 착지 완료 + 보간 완료 상태면 떠다니기 효과 적용
                if (HasLanded.Value && DroppedPosition.Value != Vector3.zero && _interpolateProgress >= 1f)
                {
                    UpdateDroppedEffects();
                }
            }
            else if (_dropEffectInstance != null && _dropEffectInstance.activeSelf)
            {
                _dropEffectInstance.SetActive(false);
            }
        }

        UpdateEquippedRenderVisibility(shouldSuppressEquippedRender);
    }

    private bool ShouldAttachToPlayer(bool isEquipped)
    {
        if (!isEquipped)
        {
            return false;
        }

        if (!TryResolveOwnerNetworkObject(out NetworkObject ownerObject))
        {
            return false;
        }

        PlayerInventory ownerInventory = ownerObject.GetComponent<PlayerInventory>();

        // 사용 아이템은 사용 애니메이션 중에만 손에 부착합니다.
        if (_itemData is UsableItemData)
        {
            return ownerInventory != null && ownerInventory.IsUsableItemVisibleForUse(this);
        }

        if (_itemData is PassiveItemData or UtilityItemData)
        {
            return false;
        }

        return true;
    }

    private bool ShouldSuppressEquippedRender(bool isEquipped, bool shouldAttachToPlayer)
    {
        if (!isEquipped)
        {
            return false;
        }

        if (!shouldAttachToPlayer)
        {
            return true;
        }

        if (_itemData is not WeaponData)
        {
            return false;
        }

        if (!TryResolveOwnerNetworkObject(out NetworkObject ownerObject))
        {
            return false;
        }

        PlayerInventory ownerInventory = ownerObject.GetComponent<PlayerInventory>();
        return ownerInventory != null && ownerInventory.IsUsableUseVisualActive();
    }

    private void RefreshColliderState(bool isEquipped)
    {
        if (_collider == null)
        {
            return;
        }

        _collider.enabled = !isEquipped;
        if (_collider.enabled)
        {
            _collider.isTrigger = true;
        }
    }

    private void UpdateEquippedRenderVisibility(bool shouldSuppressForEquipState)
    {
        // 드랍 상태에서는 NetworkedItem이 렌더러를 직접 켜지 않습니다.
        // 실제 표시 여부는 VisionTarget이 시야 판정에 따라 단독으로 결정해야 깜빡임이 없습니다.
        bool isVisionControlled = SetVisionRenderSuppressed(shouldSuppressForEquipState);
        if (!isVisionControlled)
        {
            SetRenderersEnabled(!shouldSuppressForEquipState);
        }

        if (!_hasRenderSuppressionDebugState ||
            _lastRenderSuppressionDebugState != shouldSuppressForEquipState)
        {
            _hasRenderSuppressionDebugState = true;
            _lastRenderSuppressionDebugState = shouldSuppressForEquipState;
            LogEquipmentDebug($"렌더 숨김 상태 변경: Suppressed={shouldSuppressForEquipState}, VisionControlled={isVisionControlled}");
        }
    }

    private bool SetVisionRenderSuppressed(bool isSuppressed)
    {
        if (_visionTarget == null)
        {
            EnsureFovRevealReady();
            _visionTarget = GetComponent<VisionTarget>();
        }

        if (_visionTarget == null)
        {
            return false;
        }

        _visionTarget.SetExternalRenderSuppressed(isSuppressed);
        return true;
    }

    private void SetRenderersEnabled(bool isEnabled)
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null) continue;
            if (_dropEffectInstance != null && renderer.transform.IsChildOf(_dropEffectInstance.transform)) continue;

            renderer.enabled = isEnabled;
        }
    }

    /// <summary>
    /// 드랍 이펙트를 생성하거나 활성화합니다.
    /// </summary>
    private void EnsureDropEffect()
    {
        // 이미 존재하면 활성화만
        if (_dropEffectInstance != null)
        {
            if (!_dropEffectInstance.activeSelf)
            {
                _dropEffectInstance.SetActive(true);
            }
            return;
        }
        
        // 없으면 생성
        if (_itemData == null)
        {
            _itemData = ItemDatabase.GetItem(ItemID.Value);
        }
        
        // 등급별 이펙트 사용 (ItemTierConfig에서 관리)
        GameObject effectPrefab = GetTierDropEffectPrefab();
        if (effectPrefab != null)
        {
            _dropEffectInstance = Instantiate(effectPrefab, transform);
            _dropEffectInstance.transform.localPosition = Vector3.zero;
            FOVRevealAgent.Ensure(_dropEffectInstance, FOVRevealMode.WholeObjectVisibility);
        }
    }

    /// <summary>
    /// 등급에 해당하는 드랍 이펙트 프리팹을 반환합니다.
    /// </summary>
    private GameObject GetTierDropEffectPrefab()
    {
        var config = ItemTierConfig.Instance;
        if (config == null) return null;
        
        var settings = config.GetSettings(Tier.Value);
        return settings.DropEffectPrefab;
    }

    #endregion

    #region FOV Helpers

    private void EnsureFovRevealReady()
    {
        FOVRevealAgent.Ensure(gameObject, FOVRevealMode.WholeObjectVisibility);
    }

    #endregion

    #region Attachment

    private void UpdateAttachment()
    {
        if (ResolveOwnerNetworkObject() == null)
        {
            _currentAttachPoint = null;
            return;
        }

        Transform attachPoint = GetPlayerAttachPoint();

        if (attachPoint == null)
        {
            // attachPoint를 찾지 못하면 DroppedPosition으로 폴백
            _currentAttachPoint = null;
            if (transform.parent != null)
            {
                transform.SetParent(null, true);
            }
            RestorePrefabLocalScale();

            if (DroppedPosition.Value != Vector3.zero)
            {
                transform.position = DroppedPosition.Value;
            }
            return;
        }

        if (_currentAttachPoint != attachPoint)
        {
            AttachToPoint(attachPoint);

            _currentAttachPoint = attachPoint;

            // 부착 시 해당 컴포넌트에 알림
            NotifyAttachment();
        }
        else
        {
            if (transform.parent != attachPoint)
            {
                AttachToPoint(attachPoint);
            }
            else
            {
                ApplyAttachedLocalTransform(attachPoint);
            }
        }
    }

    private void DetachFromPlayer()
    {
        if (transform.parent != null)
        {
            transform.SetParent(null, true);
        }
        RestorePrefabLocalScale();

        if (_currentAttachPoint != null)
        {
            NotifyDetachment(_currentAttachPoint);
            _currentAttachPoint = null;
        }
    }

    private void AttachToPoint(Transform attachPoint)
    {
        transform.SetParent(attachPoint, false);
        ApplyAttachedLocalTransform(attachPoint);
    }

    private void ApplyAttachedLocalTransform(Transform attachPoint)
    {
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;
        ApplyAttachedLocalScale(attachPoint);
    }

    private void CachePrefabLocalScale()
    {
        if (_hasPrefabLocalScale)
        {
            return;
        }

        _prefabLocalScale = transform.localScale;
        _hasPrefabLocalScale = true;
    }

    private void RestorePrefabLocalScale()
    {
        if (!_hasPrefabLocalScale)
        {
            CachePrefabLocalScale();
        }

        if ((transform.localScale - _prefabLocalScale).sqrMagnitude > SCALE_EPSILON)
        {
            transform.localScale = _prefabLocalScale;
        }
    }

    private void ApplyAttachedLocalScale(Transform attachPoint)
    {
        if (!_hasPrefabLocalScale)
        {
            CachePrefabLocalScale();
        }

        Vector3 targetScale = GetLocalScaleForWorldScale(_prefabLocalScale, attachPoint);
        if ((transform.localScale - targetScale).sqrMagnitude > SCALE_EPSILON)
        {
            transform.localScale = targetScale;
        }
    }

    private static Vector3 GetLocalScaleForWorldScale(Vector3 desiredWorldScale, Transform parent)
    {
        if (parent == null)
        {
            return desiredWorldScale;
        }

        Vector3 parentScale = parent.lossyScale;
        return new Vector3(
            DivideScaleComponent(desiredWorldScale.x, parentScale.x),
            DivideScaleComponent(desiredWorldScale.y, parentScale.y),
            DivideScaleComponent(desiredWorldScale.z, parentScale.z));
    }

    private static float DivideScaleComponent(float value, float divisor)
    {
        return Mathf.Abs(divisor) > SCALE_EPSILON
            ? value / divisor
            : value;
    }

    private Transform GetPlayerAttachPoint()
    {
        // 드랍 과정에서 소유 오브젝트를 아직 찾지 못할 수 있습니다.
        NetworkObject playerObj = ResolveOwnerNetworkObject();
        if (playerObj == null)
        {
            return null;
        }

        // 아이템 타입에 따라 AttachPoint 결정
        if (_itemData is ArmorItemData)
        {
            NetworkedArmor armor = playerObj.GetComponent<NetworkedArmor>();
            if (armor != null && armor.ArmorAttachPoint != null)
            {
                return armor.ArmorAttachPoint;
            }
            Debug.LogWarning($"[NetworkedItem] Player에 ArmorAttachPoint가 없습니다!");
            return playerObj.transform;
        }

        // 무기 타입 (기본)
        NetworkedWeapon weapon = playerObj.GetComponent<NetworkedWeapon>();
        if (weapon == null)
        {
            LogAttachPointFailure(
                playerObj,
                "장착 소유자에 NetworkedWeapon이 없습니다.");
            return playerObj.transform;
        }

        if (weapon.WeaponAttachPoint != null)
        {
            return weapon.WeaponAttachPoint;
        }

        Debug.LogWarning($"[NetworkedItem] Player에 WeaponAttachPoint가 없습니다!");
        return playerObj.transform;
    }

    /// <summary>
    /// 부착 시 해당 컴포넌트에 알림
    /// </summary>
    private void NotifyAttachment()
    {
        NetworkObject playerObj = ResolveOwnerNetworkObject();
        if (playerObj == null)
        {
            return;
        }

        if (_itemData is ArmorItemData)
        {
            var armor = playerObj.GetComponent<NetworkedArmor>();
            armor?.OnArmorAttached(this);
            LogEquipmentDebug($"방어구 부착 알림: ArmorSystem={(armor != null)}");
        }
        else if (_itemData is WeaponData)
        {
            var weapon = playerObj.GetComponent<NetworkedWeapon>();
            weapon?.OnWeaponAttached(this);
            LogEquipmentDebug($"무기 부착 알림: WeaponSystem={(weapon != null)}");
        }
    }

    /// <summary>
    /// 탈착 시 해당 컴포넌트에 알림
    /// </summary>
    private void NotifyDetachment(Transform previousAttachPoint)
    {
        if (previousAttachPoint == null)
        {
            return;
        }

        if (_itemData is WeaponData)
        {
            NetworkedWeapon weapon = previousAttachPoint.GetComponentInParent<NetworkedWeapon>();
            weapon?.OnWeaponDetached(this);
        }
        else if (_itemData is ArmorItemData)
        {
            NetworkedArmor armor = previousAttachPoint.GetComponentInParent<NetworkedArmor>();
            armor?.OnArmorDetached();
        }
    }

    #endregion

    #region Physics Simulation

    private void SimulatePhysics()
    {
        if (!IsServerInitialized) return;

        float deltaTime = (float)TimeManager.TickDelta;

        // 중력 적용
        CurrentVelocity.Value += Vector3.down * _gravity * deltaTime;

        Vector3 currentPosition = transform.position;
        Vector3 newPosition = currentPosition + CurrentVelocity.Value * deltaTime;

        if (ItemDropUtility.TryResolveMovementCollision(
                currentPosition,
                newPosition,
                _dropCollisionRadius,
                out Vector3 obstacleSafePosition,
                _dropObstacleLayers.value,
                _groundLayerMask.value))
        {
            CompleteLanding(obstacleSafePosition);
            return;
        }

        // 바닥 충돌 감지
        if (CheckGroundCollision(newPosition, out Vector3 hitPoint))
        {
            Vector3 landingPosition = hitPoint + Vector3.up * ItemDropUtility.DEFAULT_ITEM_CENTER_HEIGHT;
            landingPosition = ItemDropUtility.ResolveSafeLandingPosition(
                landingPosition,
                currentPosition,
                _dropCollisionRadius,
                _dropObstacleLayers.value,
                _groundLayerMask.value);
            CompleteLanding(landingPosition);
        }
        else
        {
            transform.position = newPosition;
        }
    }

    private bool CheckGroundCollision(Vector3 position, out Vector3 hitPoint)
    {
        hitPoint = position;
        float rayDistance = _groundCheckDistance + 0.5f;

        if (Physics.Raycast(position, Vector3.down, out RaycastHit hit, rayDistance, _groundLayerMask))
        {
            hitPoint = hit.point;
            return true;
        }

        return false;
    }

    private void CompleteLanding(Vector3 landingPosition)
    {
        HasLanded.Value = true;
        DroppedPosition.Value = landingPosition;
        transform.position = DroppedPosition.Value;
        CurrentVelocity.Value = Vector3.zero;

        Debug.Log($"[NetworkedItem] 착지! 위치: {DroppedPosition.Value}");
    }

    /// <summary>
    /// 클라이언트 측 물리 시뮬레이션 (서버 물리와 동일한 로직)
    /// 서버에서 HasLanded=true가 오면 보간으로 전환
    /// </summary>
    private void SimulateClientPhysics()
    {
        // 보간 중이면 보간 처리
        if (_interpolateProgress < 1f)
        {
            _interpolateProgress += Time.deltaTime / INTERPOLATE_DURATION;
            _interpolateProgress = Mathf.Clamp01(_interpolateProgress);
            
            Vector3 targetPos = _enableDroppedIdleMotion
                ? DroppedPosition.Value + Vector3.up * 0.5f
                : DroppedPosition.Value;
            transform.position = Vector3.Lerp(_interpolateFrom, targetPos, _interpolateProgress);
            return;
        }
        
        // 클라이언트 시뮬레이션 중이면 물리 계산
        if (_clientSimulating && !HasLanded.Value)
        {
            // 중력 적용
            _clientVelocity += Vector3.down * _gravity * Time.deltaTime;
            transform.position += _clientVelocity * Time.deltaTime;
        }
    }

    #endregion

    #region Dropped Effects

    private void UpdateDroppedEffects()
    {
        if (!_enableDroppedIdleMotion)
        {
            transform.position = DroppedPosition.Value;
            return;
        }

        _bobbingTime += Time.deltaTime * _bobbingSpeed;
        float yOffset = Mathf.Sin(_bobbingTime) * _bobbingHeight;

        Vector3 targetPosition = DroppedPosition.Value + Vector3.up * yOffset;
        transform.position = targetPosition;

        transform.Rotate(Vector3.up, _rotationSpeed * Time.deltaTime);
    }

    #endregion

    #region RPC Methods

    [ServerRpc(RequireOwnership = false)]
    public void RPC_RequestPickup(NetworkConnection conn = null)
    {
        if (!GameStateGate.CanInteractWithWorldItems())
        {
            return;
        }

        if (!CanBePickedUpBy(conn))
        {
            return;
        }

        if (_itemData is ConsumableItemData consumableData)
        {
            if (TryConsumeItem(conn.FirstObject.gameObject, consumableData))
            {
                Debug.Log($"[NetworkedItem] Player가 {_itemData.ItemName} 소모");
                TargetRpc_PlayPickupAudio(conn, ItemID.Value, transform.position);
                ServerManager.Despawn(gameObject);
            }
            else
            {
                Debug.Log($"[NetworkedItem] {_itemData.ItemName} 소모 조건을 만족하지 않아 픽업하지 않음");
            }

            return;
        }

        PlayerInventory inventory = conn.FirstObject.GetComponent<PlayerInventory>();
        if (inventory == null)
        {
            Debug.LogWarning($"[NetworkedItem] PlayerInventory를 찾을 수 없습니다!");
            return;
        }

        if (inventory.TryAddItem(this))
        {
            Debug.Log($"[NetworkedItem] Player가 {_itemData.ItemName} 픽업");
        }
        else
        {
            Debug.Log($"[NetworkedItem] Player 인벤토리가 가득 차거나 이미 소지중인 아이템");
        }
    }

    [TargetRpc]
    private void TargetRpc_PlayPickupAudio(NetworkConnection conn, string itemId, Vector3 pickupPosition)
    {
        AudioCue pickupAudioCue = ItemDatabase.GetItem(itemId)?.PickupAudioCue;
        AudioManager.Instance?.PlayWorldOneShot(pickupAudioCue, pickupPosition);
    }

    #endregion

    #region Public Methods

    /// <summary>
    /// 이 네트워크 아이템의 데이터 에셋을 반환합니다.
    /// </summary>
    public ItemData GetItemData() => _itemData;

    /// <summary>
    /// 잔량형 아이템의 충전량을 필요 시 초기화합니다.
    /// </summary>
    /// <param name="maxCharge">최대 충전량입니다.</param>
    public void InitializeChargeIfNeeded(float maxCharge)
    {
        if (!IsServerInitialized)
        {
            return;
        }

        float resolvedMaxCharge = Mathf.Max(maxCharge, 1f);
        if (MaxCharge.Value <= 0f)
        {
            MaxCharge.Value = resolvedMaxCharge;
            RemainingCharge.Value = MaxCharge.Value;
            return;
        }

        if (RemainingCharge.Value < 0f)
        {
            RemainingCharge.Value = 0f;
        }
    }

    /// <summary>
    /// 서버 권한으로 잔량을 소모하고 실제 흡수량을 반환합니다.
    /// </summary>
    /// <param name="amount">소모하려는 양입니다.</param>
    /// <returns>실제로 소모된 양입니다.</returns>
    public float ConsumeCharge(float amount)
    {
        if (!IsServerInitialized || amount <= 0f || RemainingCharge.Value <= 0f)
        {
            return 0f;
        }

        float consumed = Mathf.Min(RemainingCharge.Value, amount);
        RemainingCharge.Value = Mathf.Max(0f, RemainingCharge.Value - consumed);
        return consumed;
    }

    /// <summary>
    /// 잔량이 비었는지 반환합니다.
    /// </summary>
    public bool IsChargeEmpty => MaxCharge.Value > 0f && RemainingCharge.Value <= 0f;

    /// <summary>
    /// 잔량 비율을 반환합니다.
    /// </summary>
    public float ChargeRatio => MaxCharge.Value > 0f
        ? Mathf.Clamp01(RemainingCharge.Value / MaxCharge.Value)
        : 0f;

    /// <summary>
    /// 현재 아이템을 장착한 플레이어 NetworkObject를 반환합니다.
    /// </summary>
    public NetworkObject ResolveOwnerNetworkObject()
    {
        return TryResolveOwnerNetworkObject(out NetworkObject ownerObject)
            ? ownerObject
            : null;
    }

    /// <summary>
    /// 현재 아이템을 장착한 플레이어 NetworkObject를 안전하게 찾습니다.
    /// </summary>
    /// <param name="ownerObject">장착 소유 플레이어 오브젝트입니다.</param>
    /// <returns>현재 클라이언트/서버에서 소유 플레이어 오브젝트를 찾았으면 true입니다.</returns>
    public bool TryResolveOwnerNetworkObject(out NetworkObject ownerObject)
    {
        if (OwnerObjectId.Value != 0 &&
            TryGetSpawnedNetworkObject(OwnerObjectId.Value, out ownerObject))
        {
            return true;
        }

        if (OwnerObjectId.Value != 0)
        {
            LogOwnerResolutionDebug(
                "OwnerObjectId가 있지만 Spawned NetworkObject에서 찾지 못했습니다.",
                null);
        }

        ownerObject = null;
        return false;
    }

    /// <summary>
    /// 장착 소유자가 해당 연결에 보이는지 반환합니다.
    /// </summary>
    public bool IsOwnedByVisibleOwner(NetworkConnection observerConnection)
    {
        if (observerConnection == null || IsDropped.Value)
        {
            return false;
        }

        return TryResolveOwnerNetworkObject(out NetworkObject ownerObject) &&
               (ownerObject.Owner == observerConnection || ownerObject.Observers.Contains(observerConnection));
    }

    /// <summary>
    /// 드랍 탄도 계산에 사용할 중력 가속도입니다.
    /// </summary>
    public float DropGravity => Mathf.Max(0.01f, _gravity);

    /// <summary>
    /// 서버 권한으로 아이템을 월드 드랍 상태로 전환하고 초기 이동 속도를 적용합니다.
    /// </summary>
    /// <param name="dropPosition">드랍 시작 위치입니다.</param>
    /// <param name="dropRotation">드랍 시작 회전입니다.</param>
    /// <param name="initialVelocity">드랍 애니메이션에 사용할 초기 속도입니다.</param>
    public void PrepareAsWorldDrop(Vector3 dropPosition, Quaternion dropRotation, Vector3 initialVelocity)
    {
        if (transform.parent != null)
        {
            transform.SetParent(null, true);
        }

        RestorePrefabLocalScale();
        transform.SetPositionAndRotation(dropPosition, dropRotation);

        bool shouldSimulateDrop = initialVelocity.sqrMagnitude > 0.0001f;
        OwnerConnection.Value = null;
        OwnerObjectId.Value = 0;
        _previousOwner = null;
        _previousOwnerObjectId = 0;
        IsDropped.Value = true;
        CurrentVelocity.Value = initialVelocity;
        HasLanded.Value = !shouldSimulateDrop;
        DroppedPosition.Value = shouldSimulateDrop ? Vector3.zero : dropPosition;

        if (_collider != null)
        {
            _collider.enabled = true;
            _collider.isTrigger = true;
        }

        if (IsServerInitialized)
        {
            UpdateNetworkParentState(null);
            UpdateNetworkTransformState();
        }
    }

    /// <summary>
    /// 서버 권한으로 아이템의 소유 연결과 드랍 상태를 즉시 일관되게 갱신합니다.
    /// </summary>
    /// <param name="ownerConnection">새 소유 연결입니다. null이면 월드 드랍 상태가 됩니다.</param>
    public void SetOwnerConnection(NetworkConnection ownerConnection)
    {
        NetworkObject resolvedOwner = null;
        if (ownerConnection != null &&
            !TryResolveConnectionPlayerObject(ownerConnection, out resolvedOwner))
        {
            Debug.LogError($"[NetworkedItem] 소유 연결의 플레이어 오브젝트를 찾지 못해 소유 변경을 중단합니다. {BuildOwnerDebugContext(null)}");
            return;
        }

        SetOwner(resolvedOwner, ownerConnection);
    }

    /// <summary>
    /// 서버 권한으로 아이템의 소유 플레이어 오브젝트와 드랍 상태를 즉시 일관되게 갱신합니다.
    /// </summary>
    /// <param name="ownerObject">새 소유 플레이어 오브젝트입니다. null이면 월드 드랍 상태가 됩니다.</param>
    public void SetOwnerObject(NetworkObject ownerObject)
    {
        SetOwner(ownerObject, ownerObject != null ? ownerObject.Owner : null);
    }

    /// <summary>
    /// 서버 기준으로 해당 연결의 플레이어가 이 아이템을 픽업할 수 있는지 검증합니다.
    /// </summary>
    public bool CanBePickedUpBy(NetworkConnection conn)
    {
        if (!GameStateGate.CanInteractWithWorldItems())
        {
            return false;
        }

        if (!IsServerInitialized || conn == null || conn.FirstObject == null)
        {
            return false;
        }

        if (!IsDropped.Value || OwnerConnection.Value != null || OwnerObjectId.Value != 0)
        {
            return false;
        }

        PlayerController playerController = conn.FirstObject.GetComponent<PlayerController>();
        if (playerController != null && playerController.IsDashActionLocked)
        {
            return false;
        }

        Vector3 origin = GetPickupOrigin(conn.FirstObject.transform);
        Vector3 target = GetPickupTarget(origin);
        PlayerCardSystem cardSystem = conn.FirstObject.GetComponent<PlayerCardSystem>();
        float pickupRadiusMultiplier = cardSystem?.GetPickupRadiusMultiplier() ?? 1f;
        float pickupRadius = Mathf.Max(0.1f, _pickupRadius * pickupRadiusMultiplier);
        if ((target - origin).sqrMagnitude > pickupRadius * pickupRadius)
        {
            return false;
        }

        return HasPickupLineOfSight(origin, target);
    }

    /// <summary>
    /// 서버 권한 봇이 소유 연결 없이 월드 아이템을 직접 획득하거나 소비합니다.
    /// </summary>
    /// <param name="playerObject">아이템을 획득하거나 소모품 효과를 받을 봇 플레이어 NetworkObject입니다.</param>
    /// <returns>획득 또는 소비가 성공했으면 true입니다.</returns>
    public bool TryPickupForServerBot(NetworkObject playerObject)
    {
        if (!CanBePickedUpByServerBot(playerObject))
        {
            return false;
        }

        if (_itemData is ConsumableItemData consumableData)
        {
            if (!TryConsumeItem(playerObject.gameObject, consumableData))
            {
                return false;
            }

            ServerManager.Despawn(gameObject);
            return true;
        }

        PlayerInventory inventory = playerObject.GetComponent<PlayerInventory>();
        return inventory != null && inventory.TryAddItem(this);
    }

    /// <summary>
    /// 서버 권한 봇이 이 아이템을 획득하거나 소비할 수 있는지 검증합니다.
    /// </summary>
    /// <param name="playerObject">아이템을 획득하거나 소모품 효과를 받을 봇 플레이어 NetworkObject입니다.</param>
    /// <returns>획득 또는 소비 가능한 상태이면 true입니다.</returns>
    public bool CanBePickedUpByServerBot(NetworkObject playerObject)
    {
        if (!GameStateGate.CanInteractWithWorldItems())
        {
            return false;
        }

        if (!IsServerInitialized || playerObject == null)
        {
            return false;
        }

        if (!IsDropped.Value || OwnerConnection.Value != null || OwnerObjectId.Value != 0)
        {
            return false;
        }

        if (_itemData == null)
        {
            return false;
        }

        PlayerController playerController = playerObject.GetComponent<PlayerController>();
        if (playerController != null && playerController.IsDashActionLocked)
        {
            return false;
        }

        Vector3 origin = GetPickupOrigin(playerObject.transform);
        Vector3 target = GetPickupTarget(origin);
        PlayerCardSystem cardSystem = playerObject.GetComponent<PlayerCardSystem>();
        float pickupRadiusMultiplier = cardSystem?.GetPickupRadiusMultiplier() ?? 1f;
        float pickupRadius = Mathf.Max(0.1f, _pickupRadius * pickupRadiusMultiplier);
        if ((target - origin).sqrMagnitude > pickupRadius * pickupRadius)
        {
            return false;
        }

        return HasPickupLineOfSight(origin, target);
    }

    /// <summary>
    /// 등급 배율이 적용된 최종 데미지를 반환합니다. (반올림)
    /// </summary>
    /// <returns>최종 데미지 (무기가 아니면 0)</returns>
    public float GetFinalDamage()
    {
        if (_itemData is WeaponData weapon)
        {
            var config = ItemTierConfig.Instance;
            float multiplier = config?.GetSettings(Tier.Value).DamageMultiplier ?? 1f;
            return Mathf.Round(weapon.Damage * multiplier);
        }
        return 0f;
    }

    private Vector3 GetPickupOrigin(Transform playerTransform)
    {
        if (playerTransform == null)
        {
            return transform.position;
        }

        Collider playerCollider = playerTransform.GetComponent<Collider>();
        if (playerCollider != null)
        {
            Vector3 center = playerCollider.bounds.center;
            return new Vector3(center.x, playerTransform.position.y + _pickupSampleHeight, center.z);
        }

        return playerTransform.position + Vector3.up * _pickupSampleHeight;
    }

    private Vector3 GetPickupTarget(Vector3 origin)
    {
        if (_collider == null)
        {
            _collider = GetComponent<Collider>();
        }

        if (_collider == null)
        {
            return transform.position + Vector3.up * Mathf.Min(_pickupSampleHeight, 0.5f);
        }

        Vector3 target = _collider.ClosestPoint(origin);
        if ((target - origin).sqrMagnitude <= 0.0001f)
        {
            target = _collider.bounds.center;
        }

        return target;
    }

    private bool HasPickupLineOfSight(Vector3 origin, Vector3 target)
    {
        Vector3 direction = target - origin;
        float distance = direction.magnitude;
        if (distance <= 0.001f)
        {
            return true;
        }

        LayerMask obstacleLayers = ResolvePickupObstacleLayers();
        if (obstacleLayers.value == 0)
        {
            return true;
        }

        return !Physics.Raycast(
            origin,
            direction / distance,
            distance,
            obstacleLayers,
            QueryTriggerInteraction.Ignore);
    }

    private LayerMask ResolvePickupObstacleLayers()
    {
        return _pickupObstacleLayers.value != 0
            ? _pickupObstacleLayers
            : LayerMask.GetMask("Wall", "MapObject", "LootBox");
    }

    /// <summary>
    /// 등급 배율이 적용된 최종 방어력을 반환합니다. (반올림)
    /// </summary>
    /// <returns>최종 방어력 (방어구가 아니면 0)</returns>
    public float GetFinalDefense()
    {
        if (_itemData is ArmorItemData armor)
        {
            var config = ItemTierConfig.Instance;
            float multiplier = config?.GetSettings(Tier.Value).DefenseMultiplier ?? 1f;
            return Mathf.Round(armor.Defense * multiplier);
        }
        return 0f;
    }

    private void UpdateNetworkTransformState()
    {
        if (_networkTransform != null)
        {
            // 드랍 상태일 때만 NetworkTransform 활성화
            // 장착 시에는 부모(Player)에 따라가므로 비활성화하여 충돌 방지
            bool shouldEnable = IsDropped.Value;
            if (_networkTransform.enabled != shouldEnable)
            {
                _networkTransform.enabled = shouldEnable;
            }
        }
    }

    private void SetOwner(NetworkObject ownerObject, NetworkConnection ownerConnection)
    {
        if (!IsServerInitialized)
        {
            return;
        }

        OwnerConnection.Value = ownerConnection;
        OwnerObjectId.Value = ownerObject != null ? ownerObject.ObjectId : 0;
        _previousOwner = ownerConnection;
        _previousOwnerObjectId = OwnerObjectId.Value;
        _lastOwnerResolutionDebugKey = string.Empty;
        _lastAttachPointFailureDebugKey = string.Empty;
        LogEquipmentDebug($"SetOwner 적용: Owner={FormatNetworkObjectDebug(ownerObject)}, OwnerClient={ownerConnection?.ClientId ?? -1}");
        ApplyOwnerState(ownerObject);
    }

    private void LogOwnerResolutionDebug(string reason, NetworkObject resolvedObject)
    {
    }

    private void LogAttachPointFailure(NetworkObject resolvedOwner, string reason)
    {
    }

    private void LogAttachmentStateIfChanged(bool isEquipped, bool shouldAttachToPlayer)
    {
    }

    private void LogEquipmentDebug(string message)
    {
    }

    private static bool TryResolveConnectionPlayerObject(NetworkConnection connection, out NetworkObject playerObject)
    {
        playerObject = null;

        if (connection == null || connection.FirstObject == null)
        {
            return false;
        }

        NetworkObject candidate = connection.FirstObject;
        if (!candidate.IsSpawned)
        {
            return false;
        }

        if (candidate.GetComponent<PlayerInventory>() == null &&
            candidate.GetComponent<NetworkedWeapon>() == null &&
            candidate.GetComponent<NetworkedArmor>() == null)
        {
            return false;
        }

        playerObject = candidate;
        return true;
    }

    private string BuildOwnerDebugContext(NetworkObject resolvedObject)
    {
        NetworkObject firstObject = OwnerConnection.Value != null ? OwnerConnection.Value.FirstObject : null;
        string itemName = _itemData != null ? _itemData.ItemName : "null";
        int thisObjectId = NetworkObject != null ? NetworkObject.ObjectId : 0;

        return $"ItemID={ItemID.Value}, ItemName={itemName}, IsDropped={IsDropped.Value}, " +
               $"OwnerObjectId={OwnerObjectId.Value}, OwnerClient={OwnerConnection.Value?.ClientId ?? -1}, " +
               $"This={name}(ObjectId={thisObjectId}), " +
               $"FirstObject={FormatNetworkObjectDebug(firstObject)}, " +
               $"ResolvedOwner={FormatNetworkObjectDebug(resolvedObject)}";
    }

    private static string FormatTransformDebug(Transform target)
    {
        return target == null ? "null" : $"{target.name}";
    }

    private string FormatRuntimeParentDebug()
    {
        if (NetworkObject == null || NetworkObject.RuntimeParentNetworkBehaviour == null)
        {
            return "null";
        }

        NetworkObject parentObject = NetworkObject.RuntimeParentNetworkBehaviour.NetworkObject;
        return FormatNetworkObjectDebug(parentObject);
    }

    private string FormatVisionDebug()
    {
        if (_visionTarget == null)
        {
            return "null";
        }

        Collider targetCollider = _visionTarget.TargetCollider;
        string colliderText = targetCollider != null
            ? $"{targetCollider.name}(Enabled={targetCollider.enabled}, BoundsCenter={targetCollider.bounds.center})"
            : "null";

        return $"State={_visionTarget.CurrentState}, IsVisible={_visionTarget.IsVisible}, Collider={colliderText}";
    }

    private string FormatRendererDebug()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        int enabledCount = 0;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null && renderers[i].enabled)
            {
                enabledCount++;
            }
        }

        return $"{enabledCount}/{renderers.Length}";
    }

    private static string FormatNetworkObjectDebug(NetworkObject networkObject)
    {
        if (networkObject == null)
        {
            return "null";
        }

        bool hasInventory = networkObject.GetComponent<PlayerInventory>() != null;
        bool hasWeapon = networkObject.GetComponent<NetworkedWeapon>() != null;
        bool hasArmor = networkObject.GetComponent<NetworkedArmor>() != null;
        bool hasProjectile = networkObject.GetComponent<Projectile>() != null;

        return $"{networkObject.name}(ObjectId={networkObject.ObjectId}, OwnerClient={networkObject.Owner?.ClientId ?? -1}, " +
               $"IsSpawned={networkObject.IsSpawned}, HasInventory={hasInventory}, HasWeapon={hasWeapon}, " +
               $"HasArmor={hasArmor}, HasProjectile={hasProjectile})";
    }

    private static bool TryGetSpawnedNetworkObject(int objectId, out NetworkObject networkObject)
    {
        networkObject = null;

        if (objectId == 0)
        {
            return false;
        }

        if (InstanceFinder.ServerManager != null &&
            InstanceFinder.ServerManager.Objects.Spawned.TryGetValue(objectId, out networkObject))
        {
            return true;
        }

        if (InstanceFinder.ClientManager != null &&
            InstanceFinder.ClientManager.Objects.Spawned.TryGetValue(objectId, out networkObject))
        {
            return true;
        }

        return false;
    }

    private void ApplyOwnerState(NetworkObject ownerObject)
    {
        if (ownerObject != null)
        {
            if (IsServerInitialized)
            {
                IsDropped.Value = false;
                HasLanded.Value = false;
                CurrentVelocity.Value = Vector3.zero;
                UpdateNetworkParentState(ownerObject);
            }

            if (_collider != null)
            {
                _collider.enabled = false;
            }
        }
        else
        {
            if (IsServerInitialized)
            {
                IsDropped.Value = true;
                CurrentVelocity.Value = Vector3.zero;
                DroppedPosition.Value = transform.position;
                HasLanded.Value = true;
                UpdateNetworkParentState(null);
            }

            if (_collider != null)
            {
                _collider.enabled = true;
                _collider.isTrigger = true;
            }
        }

        UpdateNetworkTransformState();
    }

    private void UpdateNetworkParentState(NetworkObject ownerObject)
    {
        if (!IsServerInitialized || NetworkObject == null)
        {
            return;
        }

        if (ownerObject != null)
        {
            NetworkObject.SetParent(ownerObject);
            bool isRuntimeChild = NetworkObject.RuntimeParentNetworkBehaviour != null &&
                                  NetworkObject.RuntimeParentNetworkBehaviour.NetworkObject == ownerObject;
            LogEquipmentDebug($"FishNet 런타임 부모 설정 요청: Owner={FormatNetworkObjectDebug(ownerObject)}, Success={isRuntimeChild}");
            return;
        }

        NetworkObject.UnsetParent();
        LogEquipmentDebug("FishNet 런타임 부모 해제 요청");
    }

    private bool TryConsumeItem(GameObject playerObject, ConsumableItemData consumableData)
    {
        if (playerObject == null || consumableData == null)
        {
            return false;
        }

        return consumableData.ConsumableType switch
        {
            ConsumableType.Health => TryConsumeHealthItem(playerObject, consumableData),
            ConsumableType.Ammo => TryConsumeAmmoItem(playerObject, consumableData),
            _ => false
        };
    }

    private bool TryConsumeHealthItem(GameObject playerObject, ConsumableItemData consumableData)
    {
        PlayerCombat combat = playerObject.GetComponent<PlayerCombat>();
        if (combat == null || !combat.IsAlive)
        {
            return false;
        }

        float previousHP = combat.HP.Value;
        if (previousHP >= combat.MaxHP)
        {
            return false;
        }

        combat.ApplyHeal(consumableData.Amount);
        return combat.HP.Value > previousHP;
    }

    private bool TryConsumeAmmoItem(GameObject playerObject, ConsumableItemData consumableData)
    {
        NetworkedWeapon weapon = playerObject.GetComponent<NetworkedWeapon>();
        if (weapon == null)
        {
            return false;
        }

        if (weapon.CurrentWeaponData is MeleeWeaponData meleeData && meleeData.HasSkill)
        {
            return weapon.TryRechargeSkillCharge(1);
        }

        if (weapon.CurrentWeaponData is not GunData gunData)
        {
            return false;
        }

        int ammoAmount = Mathf.Max(Mathf.RoundToInt(consumableData.Amount), 0);
        if (ammoAmount <= 0)
        {
            return false;
        }

        int previousTotalAmmo = weapon.TotalAmmo.Value;
        if (previousTotalAmmo >= gunData.MaxAmmo)
        {
            return false;
        }

        weapon.TotalAmmo.Value = Mathf.Clamp(previousTotalAmmo + ammoAmount, 0, gunData.MaxAmmo);
        return weapon.TotalAmmo.Value > previousTotalAmmo;
    }

    #endregion
}
