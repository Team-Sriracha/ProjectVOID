using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Connection;
using UnityEngine;

/// <summary>
/// 네트워크 동기화 발사체
/// 직선 이동 및 충돌 시 데미지 처리
/// </summary>
public class Projectile : NetworkBehaviour
{
    #region Constants

    private const float REFLECT_POSITION_PADDING = 0.08f;
    private const float RICOCHET_OCCLUSION_ORIGIN_OFFSET = 0.05f;
    private const string LAYER_GROUND = "Ground";
    private const string LAYER_WALL = "Wall";
    private const string LAYER_LOOT_BOX = "LootBox";
    private const string LAYER_MAP_OBJECT = "MapObject";
    private const string LAYER_DEPLOYABLE_HITBOX = "DeployableHitbox";

    #endregion

    #region Serialized Fields

    [Header("발사체 설정")]
    [SerializeField] private float _maxLifetime = 5f;

    [Header("시각 효과")]
    [SerializeField] private GameObject _hitEffectPrefab;

    [Header("사운드")]
    [SerializeField] private AudioCue _impactAudioCue;

    #endregion

    #region SyncVars

    public readonly SyncVar<Vector3> Direction = new();
    public readonly SyncVar<float> Speed = new();
    public readonly SyncVar<float> Damage = new();
    public readonly SyncVar<NetworkConnection> OwnerConnection = new();
    public readonly SyncVar<float> MaxRange = new();
    public readonly SyncVar<int> CollisionLayerMask = new();
    public readonly SyncVar<int> DamageLayerMask = new();
    public readonly SyncVar<bool> UseBallisticTrajectory = new();
    public readonly SyncVar<float> BallisticGravity = new();
    public readonly SyncVar<Vector3> CurrentVelocity = new();
    public readonly SyncVar<float> ExplosionRadius = new();
    public readonly SyncVar<int> ExplosionBlockLayerMask = new();
    public readonly SyncVar<bool> IsInitialized = new();
    public readonly SyncVar<bool> AllowOwnerlessDamage = new();
    public readonly SyncVar<bool> CanPierce = new();
    public readonly SyncVar<bool> CanRicochet = new();
    public readonly SyncVar<int> RemainingRicochets = new();
    public readonly SyncVar<float> RicochetDamageMultiplier = new();
    public readonly SyncVar<float> RicochetSearchRadius = new();
    public readonly SyncVar<int> ReactionFlags = new();
    public readonly SyncVar<bool> UseExplicitKnockback = new();
    public readonly SyncVar<float> KnockbackDistance = new();
    public readonly SyncVar<float> KnockbackDuration = new();
    
    // Timer replacements
    private readonly SyncVar<float> _lifeEndTime = new();
    private readonly SyncVar<Vector3> _startPosition = new();
    private readonly SyncVar<float> _despawnTime = new();
    private readonly SyncVar<bool> _despawnScheduled = new();

    #endregion

    #region Private Fields

    private bool _hasHit;
    private Collider _projectileCollider;
    private Rigidbody _projectileRigidbody;
    private bool _waitingForFuseAfterImpact;
    private Vector3 _fuseExplosionPosition;
    private Vector3 _fuseExplosionNormal = Vector3.up;
    private float _configuredLifetime;
    private float _impactFuseDelay;
    private bool _useLifetimeWhileFlying;
    private StatusEffectType _statusEffectType;
    private float _statusEffectDuration;
    private float _statusEffectMagnitude;
    private readonly HashSet<IDamageable> _piercedTargets = new();
    private GameObject _sourcePrefab;
    private NetworkObject _ignoredOwnerObject;
    private PlayerCombat _ownerCombat;

    #endregion

    #region Fishnet Lifecycle

    public override void OnStartServer()
    {
        base.OnStartServer();
        
        _hasHit = false;
        _waitingForFuseAfterImpact = false;
        _fuseExplosionPosition = Vector3.zero;
        _fuseExplosionNormal = Vector3.up;
        _configuredLifetime = Mathf.Max(_maxLifetime, 0.1f);
        _impactFuseDelay = 0f;
        _useLifetimeWhileFlying = true;
        _projectileCollider = GetComponent<Collider>();
        _projectileRigidbody = GetComponent<Rigidbody>();
        ConfigurePhysicsComponents();

        if (IsInitialized.Value)
        {
            if (_useLifetimeWhileFlying)
            {
                _lifeEndTime.Value = Time.time + _configuredLifetime;
            }
            _startPosition.Value = transform.position;
        }

        // TimeManager.OnTick 이벤트 구독
        TimeManager.OnTick += OnTick;
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        
        _projectileCollider = GetComponent<Collider>();
        _projectileRigidbody = GetComponent<Rigidbody>();
        ConfigurePhysicsComponents();
        FOVRevealAgent.Ensure(gameObject, FOVRevealMode.WholeObjectVisibility);
        
        // 발사자의 모든 Collider와 충돌 무시 설정
        NetworkObject ownerObject = OwnerConnection.Value != null
            ? OwnerConnection.Value.FirstObject
            : Owner?.FirstObject;
        if (ownerObject != null)
        {
            IgnoreCollisionWithOwner(ownerObject);
        }
    }

    public override void OnStopServer()
    {
        base.OnStopServer();
        ClearOwnerCollisionIgnore();
        _ownerCombat = null;
        
        // TimeManager.OnTick 이벤트 구독 해제
        if (TimeManager != null)
        {
            TimeManager.OnTick -= OnTick;
        }
    }

    public override void OnStopClient()
    {
        base.OnStopClient();
        ClearOwnerCollisionIgnore();
    }

    private void OnTick()
    {
        // 서버(State Authority)만 처리
        if (!IsServerInitialized) return;

        if (!GameStateGate.CanProcessProjectiles())
        {
            DespawnProjectile();
            return;
        }

        // DespawnTimer 시작 시 충돌로 인한 제거 예약됨
        if (_despawnScheduled.Value)
        {
            if (Time.time >= _despawnTime.Value)
            {
                DespawnProjectile();
            }
            return;
        }

        if (!IsInitialized.Value || _hasHit) return;

        if (_waitingForFuseAfterImpact)
        {
            if (Time.time >= _lifeEndTime.Value)
            {
                ExplodeAt(_fuseExplosionPosition, _fuseExplosionNormal);
            }

            return;
        }

        // Why: 지연 폭발 발사체는 공중 비행 중에는 타이머를 사용하지 않고,
        // 실제 충돌 시점부터만 fuse를 시작합니다.
        if (_useLifetimeWhileFlying && Time.time >= _lifeEndTime.Value)
        {
            if (ExplosionRadius.Value > 0f)
            {
                ExplodeAt(transform.position, Vector3.up);
            }
            else
            {
                DespawnProjectile();
            }
            return;
        }

        // 무기 사거리만큼 비행
        float traveledDistance = Vector3.Distance(_startPosition.Value, transform.position);
        if (traveledDistance >= MaxRange.Value)
        {
            if (ExplosionRadius.Value > 0f)
            {
                ExplodeAt(transform.position, Vector3.up);
            }
            else
            {
                DespawnProjectile();
            }
            return;
        }
        float deltaTime = (float)TimeManager.TickDelta;

        if (UseBallisticTrajectory.Value)
        {
            ProcessBallisticMovement(deltaTime);
        }
        else
        {
            ProcessLinearMovement(deltaTime);
        }
    }

    #endregion

    #region Collision Ignore

    private void ConfigurePhysicsComponents()
    {
        if (_projectileRigidbody != null)
        {
            // Why: 발사체 이동은 Projectile 스크립트가 직접 처리하므로 Rigidbody 물리를 끕니다.
            _projectileRigidbody.useGravity = false;
            _projectileRigidbody.isKinematic = true;
            _projectileRigidbody.linearVelocity = Vector3.zero;
            _projectileRigidbody.angularVelocity = Vector3.zero;
        }
    }

    /// <summary>
    /// 발사자 Collider와 충돌 무시
    /// </summary>
    private void IgnoreCollisionWithOwner(NetworkObject ownerObject)
    {
        if (_ignoredOwnerObject != null && _ignoredOwnerObject != ownerObject)
        {
            SetCollisionIgnoreWithOwner(_ignoredOwnerObject, false);
            _ignoredOwnerObject = null;
        }

        SetCollisionIgnoreWithOwner(ownerObject, true);
        _ignoredOwnerObject = ownerObject;
    }

    private void ClearOwnerCollisionIgnore()
    {
        if (_ignoredOwnerObject == null)
        {
            return;
        }

        SetCollisionIgnoreWithOwner(_ignoredOwnerObject, false);
        _ignoredOwnerObject = null;
    }

    private void SetCollisionIgnoreWithOwner(NetworkObject ownerObject, bool ignore)
    {
        if (_projectileCollider == null)
        {
            Debug.LogWarning("[Projectile] Collider가 없습니다!");
            return;
        }

        if (ownerObject == null)
        {
            return;
        }

        // Why: 발사자의 모든 Collider 찾기 (본체 + 자식 포함)
        Collider[] ownerColliders = ownerObject.GetComponentsInChildren<Collider>(true);

        foreach (Collider ownerCollider in ownerColliders)
        {
            // Why: Trigger는 제외 (데미지 판정용 Trigger 등)
            if (ownerCollider.isTrigger) continue;

            // 풀링 재사용 시 ClearOwnerCollisionIgnore로 되돌릴 수 있도록 현재 소유자와의 충돌만 토글합니다.
            Physics.IgnoreCollision(_projectileCollider, ownerCollider, ignore);
        }
    }

    #endregion

    #region Collision Handling

    private void HandleHit(RaycastHit hit)
    {
        if (_hasHit) return;
        if (!GameStateGate.CanProcessProjectiles())
        {
            _hasHit = true;
            DespawnProjectile();
            return;
        }

        if (OwnerConnection.Value == null && !AllowOwnerlessDamage.Value)
        {
            _hasHit = true;
            DespawnProjectile();
            return;
        }

        if (CanPierce.Value && TryProcessPiercingHit(hit))
        {
            return;
        }

        MoveToImpactSurface(hit.point, hit.normal);

        if (ExplosionRadius.Value > 0f)
        {
            if (_impactFuseDelay <= 0f)
            {
                ExplodeAt(hit.point, Vector3.up);
            }
            else
            {
                ArmDelayedExplosion(hit.point, Vector3.up);
            }
            return;
        }

        _hasHit = true;
        ApplyDirectHitDamage(hit.collider, hit.point);
        if (TryStartRicochet(hit.collider, hit.point, hit.normal))
        {
            return;
        }

        ScheduleDespawn(hit.point, hit.normal);
    }

    private void ProcessLinearMovement(float deltaTime)
    {
        float moveDistance = Speed.Value * deltaTime;
        Vector3 movement = Direction.Value.normalized * moveDistance;
        Vector3 segmentStart = transform.position;
        Vector3 segmentEnd = segmentStart + movement;

        bool hasHit = TryGetFirstCollisionHit(
            segmentStart,
            Direction.Value,
            moveDistance,
            CollisionLayerMask.Value,
            out RaycastHit hit);
        float maxSegmentT = hasHit && moveDistance > 0.0001f
            ? Mathf.Clamp01(hit.distance / moveDistance)
            : 1f;

        if (TryReflectBeforeCollision(segmentStart, segmentEnd, maxSegmentT))
        {
            return;
        }

        if (hasHit)
        {
            HandleHit(hit);
            return;
        }

        transform.position = segmentEnd;
    }

    private void ProcessBallisticMovement(float deltaTime)
    {
        Vector3 currentVelocity = CurrentVelocity.Value;
        Vector3 nextPosition = BallisticTrajectoryUtility.GetNextPosition(transform.position, currentVelocity, BallisticGravity.Value, deltaTime);
        Vector3 segmentStart = transform.position;
        float segmentDistance = Vector3.Distance(segmentStart, nextPosition);

        Vector3 segmentDirection = nextPosition - segmentStart;
        bool hasHit = TryGetFirstCollisionHit(
            segmentStart,
            segmentDirection,
            segmentDistance,
            CollisionLayerMask.Value,
            out RaycastHit hit);
        float maxSegmentT = hasHit && segmentDistance > 0.0001f
            ? Mathf.Clamp01(hit.distance / segmentDistance)
            : 1f;

        if (TryReflectBeforeCollision(segmentStart, nextPosition, maxSegmentT))
        {
            return;
        }

        if (hasHit)
        {
            HandleHit(hit);
            return;
        }

        transform.position = nextPosition;
        CurrentVelocity.Value = BallisticTrajectoryUtility.GetNextVelocity(currentVelocity, BallisticGravity.Value, deltaTime);
    }

    private bool TryReflectBeforeCollision(Vector3 segmentStart, Vector3 segmentEnd, float maxSegmentT)
    {
        if (!CanBeReflected())
        {
            return false;
        }

        if (!ProjectileReflectionRegistry.TryReflectProjectile(this, segmentStart, segmentEnd, maxSegmentT, out ProjectileReflectionResult result))
        {
            return false;
        }

        Reflect(result);
        return true;
    }

    private void ApplyDirectHitDamage(Collider hitCollider, Vector3 hitPoint)
    {
        if (!GameStateGate.CanProcessCombat())
        {
            return;
        }

        if (hitCollider == null)
        {
            return;
        }

        if (IsOwnerCollider(hitCollider))
        {
            return;
        }

        IDamageable damageable = hitCollider.GetComponentInParent<IDamageable>();
        if (damageable != null && damageable.IsAlive && !IsOwnerDamageable(damageable))
        {
            CombatDamageUtility.ApplyDamage(damageable, Damage.Value, OwnerConnection.Value, _ownerCombat, hitPoint, CreateDamageReactionData());
            TryApplySpecialEffects(hitCollider, damageable);
        }
    }

    private bool TryProcessPiercingHit(RaycastHit hit)
    {
        if (hit.collider == null)
        {
            MoveBeyondHit(hit.point);
            return true;
        }

        if (IsOwnerCollider(hit.collider))
        {
            MoveBeyondHit(hit.point);
            return true;
        }

        IDamageable damageable = hit.collider.GetComponentInParent<IDamageable>();
        if (damageable != null && damageable.IsAlive && !IsOwnerDamageable(damageable) && !_piercedTargets.Contains(damageable))
        {
            _piercedTargets.Add(damageable);
            ApplyDirectHitDamage(hit.collider, hit.point);
        }

        MoveBeyondHit(hit.point);
        return true;
    }

    private void MoveBeyondHit(Vector3 hitPoint)
    {
        Vector3 travelDirection = GetTravelDirection();
        transform.position = hitPoint + travelDirection * 0.15f;
    }

    private bool TryStartRicochet(Collider hitCollider, Vector3 hitPoint, Vector3 hitNormal)
    {
        if (!CanRicochet.Value || RemainingRicochets.Value <= 0)
        {
            return false;
        }

        if (!TryFindRicochetTarget(hitCollider, hitPoint, hitNormal, out IDamageable target, out Vector3 targetPoint))
        {
            return false;
        }

        RemainingRicochets.Value--;
        Vector3 nextDirection = targetPoint - hitPoint;
        nextDirection.y = 0f;
        if (nextDirection.sqrMagnitude <= 0.0001f)
        {
            return false;
        }

        Vector3 ricochetDirection = nextDirection.normalized;
        float ricochetDamage = Damage.Value * Mathf.Clamp(RicochetDamageMultiplier.Value, 0f, 1f);
        Vector3 spawnPosition = hitPoint + ricochetDirection * REFLECT_POSITION_PADDING;

        if (!TrySpawnReplacementProjectile(
                spawnPosition,
                ricochetDirection,
                OwnerConnection.Value,
                _ownerCombat,
                ricochetDamage,
                Speed.Value,
                MaxRange.Value,
                CanPierce.Value,
                RemainingRicochets.Value > 0,
                RemainingRicochets.Value,
                RicochetDamageMultiplier.Value,
                RicochetSearchRadius.Value,
                1f))
        {
            return false;
        }

        ScheduleDespawn(hitPoint, Vector3.up);
        return true;
    }

    private bool TryFindRicochetTarget(Collider currentHitCollider, Vector3 origin, Vector3 hitNormal, out IDamageable target, out Vector3 targetPoint)
    {
        target = null;
        targetPoint = Vector3.zero;

        float radius = Mathf.Max(RicochetSearchRadius.Value, 0.1f);
        Collider[] hits = Physics.OverlapSphere(origin, radius, DamageLayerMask.Value, QueryTriggerInteraction.Ignore);
        float bestDistanceSqr = float.MaxValue;
        IDamageable currentDamageable = currentHitCollider != null
            ? currentHitCollider.GetComponentInParent<IDamageable>()
            : null;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider candidateCollider = hits[i];
            if (candidateCollider == null || candidateCollider == currentHitCollider)
            {
                continue;
            }

            if (IsOwnerCollider(candidateCollider))
            {
                continue;
            }

            IDamageable candidate = candidateCollider.GetComponentInParent<IDamageable>();
            if (candidate == null ||
                !candidate.IsAlive ||
                candidate == currentDamageable ||
                IsOwnerDamageable(candidate) ||
                _piercedTargets.Contains(candidate))
            {
                continue;
            }

            Vector3 candidatePoint = candidateCollider.ClosestPoint(origin);
            if (!HasRicochetLineOfSight(currentHitCollider, candidate, origin, hitNormal, candidatePoint))
            {
                continue;
            }

            float distanceSqr = (candidatePoint - origin).sqrMagnitude;
            if (distanceSqr >= bestDistanceSqr)
            {
                continue;
            }

            target = candidate;
            targetPoint = candidatePoint;
            bestDistanceSqr = distanceSqr;
        }

        return target != null;
    }

    private bool HasRicochetLineOfSight(
        Collider currentHitCollider,
        IDamageable candidate,
        Vector3 origin,
        Vector3 hitNormal,
        Vector3 targetPoint)
    {
        Vector3 safeNormal = hitNormal.sqrMagnitude > 0.0001f
            ? hitNormal.normalized
            : -GetTravelDirection();
        Vector3 rayOrigin = origin + safeNormal * RICOCHET_OCCLUSION_ORIGIN_OFFSET;
        Vector3 toTarget = targetPoint - rayOrigin;
        float distance = toTarget.magnitude;
        if (distance <= 0.0001f)
        {
            return true;
        }

        int occlusionMask = GetRicochetOcclusionMask();
        float rayDistance = distance + RICOCHET_OCCLUSION_ORIGIN_OFFSET;
        RaycastHit[] hits = Physics.RaycastAll(
            rayOrigin,
            toTarget / distance,
            rayDistance,
            occlusionMask,
            QueryTriggerInteraction.Ignore);

        if (hits == null || hits.Length == 0)
        {
            return true;
        }

        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        IDamageable currentDamageable = currentHitCollider != null
            ? currentHitCollider.GetComponentInParent<IDamageable>()
            : null;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider hitCollider = hits[i].collider;
            if (hitCollider == null)
            {
                continue;
            }

            if (hitCollider == _projectileCollider ||
                hitCollider.transform == transform ||
                hitCollider.transform.IsChildOf(transform))
            {
                continue;
            }

            if (IsOwnerCollider(hitCollider))
            {
                continue;
            }

            IDamageable hitDamageable = hitCollider.GetComponentInParent<IDamageable>();
            if (currentDamageable != null && hitDamageable == currentDamageable)
            {
                continue;
            }

            if (hitDamageable == candidate)
            {
                return true;
            }

            // 벽/엄폐물/다른 피격체가 먼저 잡히면 도탄 탄도가 실제로 통과할 수 없으므로 제외합니다.
            return false;
        }

        return true;
    }

    private int GetRicochetOcclusionMask()
    {
        int obstacleMask = LayerMask.GetMask(
            LAYER_GROUND,
            LAYER_WALL,
            LAYER_LOOT_BOX,
            LAYER_MAP_OBJECT,
            LAYER_DEPLOYABLE_HITBOX);

        return CollisionLayerMask.Value | DamageLayerMask.Value | obstacleMask;
    }

    private void ExplodeAt(Vector3 position, Vector3 normal)
    {
        if (_hasHit) return;
        if (!GameStateGate.CanProcessProjectiles())
        {
            _hasHit = true;
            DespawnProjectile();
            return;
        }

        _hasHit = true;

        HashSet<IDamageable> damagedTargets = new HashSet<IDamageable>();
        float radius = Mathf.Max(ExplosionRadius.Value, 0f);
        Collider[] hits = Physics.OverlapSphere(position, radius, DamageLayerMask.Value, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hits.Length; i++)
        {
            Collider hitCollider = hits[i];
            if (hitCollider == null) continue;

            if (OwnerConnection.Value != null &&
                OwnerConnection.Value.FirstObject != null &&
                (hitCollider.transform == OwnerConnection.Value.FirstObject.transform ||
                 hitCollider.transform.IsChildOf(OwnerConnection.Value.FirstObject.transform)))
            {
                continue;
            }

            IDamageable damageable = hitCollider.GetComponentInParent<IDamageable>();
            if (damageable == null || !damageable.IsAlive) continue;
            if (!damagedTargets.Add(damageable)) continue;

            Vector3 hitPoint = hitCollider.ClosestPoint(position);
            if (IsExplosionOccluded(hitCollider, position, hitPoint))
            {
                continue;
            }

            CombatDamageUtility.ApplyDamage(damageable, Damage.Value, OwnerConnection.Value, _ownerCombat, hitPoint, CreateDamageReactionData());
            TryApplySpecialEffects(hitCollider, damageable);
        }

        ScheduleDespawn(position, normal);
    }

    private void TryApplySpecialEffects(Collider hitCollider, IDamageable damageable)
    {
        if (!GameStateGate.CanProcessCombat())
        {
            return;
        }

        if (_statusEffectType == StatusEffectType.None || hitCollider == null || damageable == null || !damageable.IsAlive)
        {
            return;
        }

        if (_statusEffectType == StatusEffectType.AntiGravity)
        {
            PlayerController playerController = hitCollider.GetComponentInParent<PlayerController>();
            if (playerController != null)
            {
                playerController.ApplyAntiGravityEffect(_statusEffectDuration, _statusEffectMagnitude);
                return;
            }

            MobAI mobAI = hitCollider.GetComponentInParent<MobAI>();
            if (mobAI != null)
            {
                mobAI.ApplyAntiGravityEffect(_statusEffectDuration, _statusEffectMagnitude);
            }

            return;
        }

        if (_statusEffectType == StatusEffectType.Slow)
        {
            PlayerController playerController = hitCollider.GetComponentInParent<PlayerController>();
            if (playerController != null)
            {
                playerController.ApplySlowEffect(_statusEffectDuration, _statusEffectMagnitude);
                return;
            }

            MobAI mobAI = hitCollider.GetComponentInParent<MobAI>();
            if (mobAI != null)
            {
                mobAI.ApplySlowEffect(_statusEffectDuration, _statusEffectMagnitude);
            }
        }

        if (_statusEffectType == StatusEffectType.Stun)
        {
            PlayerController playerController = hitCollider.GetComponentInParent<PlayerController>();
            if (playerController != null)
            {
                playerController.ApplyStunEffect(_statusEffectDuration);
                return;
            }

            MobAI mobAI = hitCollider.GetComponentInParent<MobAI>();
            if (mobAI != null)
            {
                mobAI.ApplyStunEffect(_statusEffectDuration);
            }
        }
    }

    private void ApplyDamageReactionData(DamageReactionData reactionData)
    {
        DamageReactionData resolvedReactionData = reactionData.ResolveDefault();
        ReactionFlags.Value = (int)resolvedReactionData.ResolvedFlags;
        UseExplicitKnockback.Value = resolvedReactionData.TryGetExplicitKnockback(
            out float distance,
            out float duration);
        KnockbackDistance.Value = distance;
        KnockbackDuration.Value = duration;
    }

    private DamageReactionData CreateDamageReactionData()
    {
        DamageReactionFlags flags = (DamageReactionFlags)ReactionFlags.Value;
        return UseExplicitKnockback.Value
            ? DamageReactionData.CreateExplicitKnockback(flags, KnockbackDistance.Value, KnockbackDuration.Value)
            : DamageReactionData.Create(flags);
    }

    private void ArmDelayedExplosion(Vector3 position, Vector3 normal)
    {
        _waitingForFuseAfterImpact = true;
        _fuseExplosionPosition = position;
        _fuseExplosionNormal = normal;
        CurrentVelocity.Value = Vector3.zero;
        _lifeEndTime.Value = Time.time + _impactFuseDelay;
    }

    private void ScheduleDespawn(Vector3 effectPosition, Vector3 effectNormal)
    {
        RPC_SpawnHitEffect(effectPosition, effectNormal);
        _despawnScheduled.Value = true;
        _despawnTime.Value = Time.time + 0.1f;
    }

    private bool TryGetFirstCollisionHit(
        Vector3 origin,
        Vector3 direction,
        float distance,
        int layerMask,
        out RaycastHit firstHit)
    {
        firstHit = default;

        if (distance <= 0.0001f || direction.sqrMagnitude <= 0.0001f)
        {
            return false;
        }

        RaycastHit[] hits = Physics.RaycastAll(
            origin,
            direction.normalized,
            distance,
            layerMask,
            QueryTriggerInteraction.Ignore);

        if (hits == null || hits.Length == 0)
        {
            return false;
        }

        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        for (int i = 0; i < hits.Length; i++)
        {
            Collider candidateCollider = hits[i].collider;
            if (candidateCollider == null)
            {
                continue;
            }

            if (candidateCollider == _projectileCollider ||
                candidateCollider.transform == transform ||
                candidateCollider.transform.IsChildOf(transform))
            {
                continue;
            }

            if (IsOwnerCollider(candidateCollider))
            {
                continue;
            }

            firstHit = hits[i];
            return true;
        }

        return false;
    }

    private bool IsOwnerCollider(Collider candidateCollider)
    {
        if (candidateCollider == null)
        {
            return false;
        }

        Transform ownerTransform = ResolveOwnerTransform();
        if (ownerTransform == null)
        {
            return false;
        }

        Transform candidateTransform = candidateCollider.transform;
        return candidateTransform == ownerTransform || candidateTransform.IsChildOf(ownerTransform);
    }

    private bool IsOwnerDamageable(IDamageable damageable)
    {
        if (damageable is not Component component)
        {
            return false;
        }

        Transform ownerTransform = ResolveOwnerTransform();
        if (ownerTransform == null)
        {
            return false;
        }

        Transform candidateTransform = component.transform;
        return candidateTransform == ownerTransform || candidateTransform.IsChildOf(ownerTransform);
    }

    private Transform ResolveOwnerTransform()
    {
        if (OwnerConnection.Value != null && OwnerConnection.Value.FirstObject != null)
        {
            return OwnerConnection.Value.FirstObject.transform;
        }

        return _ownerCombat != null ? _ownerCombat.transform : null;
    }

    private bool IsExplosionOccluded(Collider targetCollider, Vector3 explosionPosition, Vector3 fallbackTargetPoint)
    {
        if (ExplosionBlockLayerMask.Value == 0)
        {
            return false;
        }

        Vector3[] samplePoints = GetExposureSamplePoints(targetCollider, fallbackTargetPoint);
        for (int i = 0; i < samplePoints.Length; i++)
        {
            if (!IsSamplePointOccluded(explosionPosition, samplePoints[i]))
            {
                // Why: 일부라도 노출되어 있으면 폭발 피해를 허용합니다.
                return false;
            }
        }

        return true;
    }

    private bool IsSamplePointOccluded(Vector3 explosionPosition, Vector3 targetPoint)
    {
        Vector3 toTarget = targetPoint - explosionPosition;
        float distance = toTarget.magnitude;
        if (distance <= 0.01f)
        {
            return false;
        }

        Vector3 direction = toTarget / distance;
        Vector3 rayOrigin = explosionPosition + direction * 0.05f + Vector3.up * 0.05f;
        float rayDistance = Mathf.Max(distance - 0.05f, 0.01f);

        return Physics.Raycast(rayOrigin, direction, rayDistance, ExplosionBlockLayerMask.Value, QueryTriggerInteraction.Ignore);
    }

    private Vector3[] GetExposureSamplePoints(Collider targetCollider, Vector3 fallbackTargetPoint)
    {
        if (targetCollider == null)
        {
            return new[] { fallbackTargetPoint };
        }

        Bounds bounds = targetCollider.bounds;
        Vector3 center = bounds.center;
        Vector3 top = center + Vector3.up * (bounds.extents.y * 0.75f);

        return new[]
        {
            fallbackTargetPoint,
            center,
            top
        };
    }

    #endregion

    #region RPC Methods

    [ObserversRpc]
    private void RPC_SpawnHitEffect(Vector3 position, Vector3 normal)
    {
        AudioManager.Instance?.PlayWorldOneShot(_impactAudioCue, position);

        if (_hitEffectPrefab == null) return;

        GameObject effect = Instantiate(_hitEffectPrefab, position, Quaternion.LookRotation(normal));
        FOVRevealAgent.Ensure(effect, FOVRevealMode.WholeObjectVisibility);
        Destroy(effect, 2f);
    }

    #endregion

    #region Public Methods

    /// <summary>
    /// 현재 발사체 이동 방향을 반환합니다.
    /// </summary>
    public Vector3 GetTravelDirection()
    {
        if (UseBallisticTrajectory.Value && CurrentVelocity.Value.sqrMagnitude > 0.0001f)
        {
            return CurrentVelocity.Value.normalized;
        }

        return Direction.Value.sqrMagnitude > 0.0001f
            ? Direction.Value.normalized
            : transform.forward;
    }

    /// <summary>
    /// 현재 발사체가 아직 비행 중이며 반사 가능한 상태인지 반환합니다.
    /// </summary>
    public bool CanBeReflected()
    {
        return IsServerInitialized &&
               GameStateGate.CanProcessProjectiles() &&
               IsInitialized.Value &&
               !_hasHit &&
               !_despawnScheduled.Value &&
               !_waitingForFuseAfterImpact;
    }

    /// <summary>
    /// 서버에서 발사체를 반사 처리합니다.
    /// </summary>
    public void Reflect(ProjectileReflectionResult result)
    {
        if (!CanBeReflected())
        {
            return;
        }

        Vector3 reflectedDirection = result.Direction.sqrMagnitude > 0.0001f
            ? result.Direction.normalized
            : -GetTravelDirection();
        if (reflectedDirection.sqrMagnitude <= 0.0001f)
        {
            reflectedDirection = transform.forward;
        }

        float reflectedDamage = Damage.Value * Mathf.Max(result.DamageMultiplier, 0f);
        float reflectedSpeed = Speed.Value * Mathf.Max(result.SpeedMultiplier, 0.01f);
        float reflectedMaxRange = result.MaxRangeOverride > 0f ? result.MaxRangeOverride : MaxRange.Value;
        Vector3 spawnPosition = result.ReflectPoint + reflectedDirection * REFLECT_POSITION_PADDING;

        if (TrySpawnReplacementProjectile(
                spawnPosition,
                reflectedDirection,
                result.Owner,
                result.OwnerCombat,
                reflectedDamage,
                reflectedSpeed,
                reflectedMaxRange,
                CanPierce.Value,
                CanRicochet.Value && RemainingRicochets.Value > 0,
                RemainingRicochets.Value,
                RicochetDamageMultiplier.Value,
                RicochetSearchRadius.Value,
                Mathf.Max(result.BallisticSpeedMultiplier, 0.01f)))
        {
            result.Reflector?.NotifyProjectileReflected(result.ReflectPoint, reflectedDirection);
        }

        DespawnProjectile();
    }

    private bool TrySpawnReplacementProjectile(
        Vector3 spawnPosition,
        Vector3 direction,
        NetworkConnection owner,
        PlayerCombat ownerCombat,
        float damage,
        float speed,
        float maxRange,
        bool canPierce,
        bool canRicochet,
        int remainingRicochets,
        float ricochetDamageMultiplier,
        float ricochetSearchRadius,
        float ballisticSpeedMultiplier)
    {
        if (!IsServerInitialized)
        {
            return false;
        }

        GameObject prefab = _sourcePrefab != null ? _sourcePrefab : gameObject;
        if (prefab == null)
        {
            return false;
        }

        Vector3 safeDirection = direction.sqrMagnitude > 0.0001f
            ? direction.normalized
            : transform.forward;
        Quaternion spawnRotation = Quaternion.LookRotation(safeDirection);
        if (!TryGetPooledProjectileInstance(
                prefab,
                spawnPosition,
                spawnRotation,
                out NetworkObject replacementNetworkObject,
                out Projectile replacement))
        {
            return false;
        }

        if (UseBallisticTrajectory.Value)
        {
            replacement.InitializeBallistic(
                safeDirection,
                speed,
                0f,
                BallisticGravity.Value,
                damage,
                owner,
                maxRange,
                CollisionLayerMask.Value,
                DamageLayerMask.Value,
                ExplosionRadius.Value,
                ExplosionBlockLayerMask.Value,
                _statusEffectType,
                _statusEffectDuration,
                _statusEffectMagnitude,
                _impactFuseDelay,
                _configuredLifetime,
                _useLifetimeWhileFlying,
                owner == null,
                canPierce,
                canRicochet,
                ricochetDamageMultiplier,
                ricochetSearchRadius,
                _sourcePrefab,
                CreateDamageReactionData(),
                ownerCombat);

            Vector3 currentVelocity = CurrentVelocity.Value;
            Vector3 horizontalVelocity = new(currentVelocity.x, 0f, currentVelocity.z);
            float horizontalSpeed = horizontalVelocity.magnitude;
            if (horizontalSpeed <= 0.0001f)
            {
                horizontalSpeed = Mathf.Max(speed, 0.01f);
            }

            replacement.CurrentVelocity.Value =
                safeDirection * (horizontalSpeed * Mathf.Max(ballisticSpeedMultiplier, 0.01f)) +
                Vector3.up * currentVelocity.y;
        }
        else
        {
            replacement.Initialize(
                safeDirection,
                speed,
                damage,
                owner,
                maxRange,
                CollisionLayerMask.Value,
                DamageLayerMask.Value,
                owner == null,
                canPierce,
                canRicochet,
                ricochetDamageMultiplier,
                ricochetSearchRadius,
                _sourcePrefab,
                CreateDamageReactionData(),
                ownerCombat);
        }

        replacement.RemainingRicochets.Value = Mathf.Max(remainingRicochets, 0);
        ServerManager.Spawn(replacementNetworkObject, owner);
        return true;
    }

    private bool TryGetPooledProjectileInstance(
        GameObject projectilePrefab,
        Vector3 position,
        Quaternion rotation,
        out NetworkObject networkObject,
        out Projectile projectile)
    {
        networkObject = null;
        projectile = null;

        if (projectilePrefab == null)
        {
            return false;
        }

        if (NetworkManager != null)
        {
            networkObject = NetworkManager.GetPooledInstantiated(
                projectilePrefab,
                position,
                rotation,
                asServer: true);
        }

        GameObject fallbackObject = null;
        if (networkObject == null)
        {
            fallbackObject = Instantiate(projectilePrefab, position, rotation);
            networkObject = fallbackObject != null
                ? fallbackObject.GetComponent<NetworkObject>()
                : null;
        }

        projectile = networkObject != null
            ? networkObject.GetComponent<Projectile>()
            : null;

        if (networkObject != null && projectile != null)
        {
            return true;
        }

        if (networkObject != null)
        {
            Destroy(networkObject.gameObject);
        }
        else if (fallbackObject != null)
        {
            Destroy(fallbackObject);
        }

        return false;
    }

    private void DespawnProjectile()
    {
        if (!IsServerInitialized || ServerManager == null)
        {
            return;
        }

        ServerManager.Despawn(gameObject, DespawnType.Pool);
    }

    private void ApplyTravelRotation(Vector3 direction)
    {
        Vector3 flatDirection = new Vector3(direction.x, 0f, direction.z);
        if (flatDirection.sqrMagnitude <= 0.0001f)
        {
            return;
        }

        transform.rotation = Quaternion.LookRotation(flatDirection.normalized, Vector3.up);
    }

    [ObserversRpc]
    private void RPC_ApplyReflectedPose(Vector3 position, Vector3 direction)
    {
        transform.position = position;
        ApplyTravelRotation(direction);
    }

    /// <summary>
    /// 서버에서 발사체를 초기화합니다.
    /// </summary>
    public void Initialize(
        Vector3 direction,
        float speed,
        float damage,
        NetworkConnection owner,
        float maxRange,
        int collisionLayerMask,
        int damageLayerMask,
        bool allowOwnerlessDamage = false,
        bool canPierce = false,
        bool canRicochet = false,
        float ricochetDamageMultiplier = 0.7f,
        float ricochetSearchRadius = 12f,
        GameObject sourcePrefab = null,
        DamageReactionData reactionData = default,
        PlayerCombat ownerCombat = null)
    {
        _sourcePrefab = sourcePrefab != null ? sourcePrefab : _sourcePrefab;
        _ownerCombat = CombatDamageUtility.ResolveAttackerCombat(owner, ownerCombat);
        Direction.Value = direction.normalized;
        Speed.Value = speed;
        Damage.Value = damage;
        OwnerConnection.Value = owner;
        MaxRange.Value = maxRange;
        CollisionLayerMask.Value = collisionLayerMask;
        DamageLayerMask.Value = damageLayerMask;
        UseBallisticTrajectory.Value = false;
        BallisticGravity.Value = 0f;
        CurrentVelocity.Value = Vector3.zero;
        ExplosionRadius.Value = 0f;
        ExplosionBlockLayerMask.Value = 0;
        IsInitialized.Value = true;
        AllowOwnerlessDamage.Value = allowOwnerlessDamage;
        CanPierce.Value = canPierce;
        CanRicochet.Value = canRicochet;
        RemainingRicochets.Value = canRicochet ? 1 : 0;
        RicochetDamageMultiplier.Value = Mathf.Clamp(ricochetDamageMultiplier, 0f, 1f);
        RicochetSearchRadius.Value = Mathf.Max(0.1f, ricochetSearchRadius);
        ApplyDamageReactionData(reactionData);
        _configuredLifetime = Mathf.Max(_maxLifetime, 0.1f);
        _impactFuseDelay = 0f;
        _useLifetimeWhileFlying = true;
        _statusEffectType = StatusEffectType.None;
        _statusEffectDuration = 0f;
        _statusEffectMagnitude = 0f;
        
        _lifeEndTime.Value = Time.time + _configuredLifetime;
        _startPosition.Value = transform.position;
        _hasHit = false;
        _despawnScheduled.Value = false;
        _waitingForFuseAfterImpact = false;
        _fuseExplosionPosition = Vector3.zero;
        _fuseExplosionNormal = Vector3.up;
        _piercedTargets.Clear();

        if (_projectileCollider == null)
        {
            _projectileCollider = GetComponent<Collider>();
        }

        if (owner != null && owner.FirstObject != null)
        {
            IgnoreCollisionWithOwner(owner.FirstObject);
        }
        else if (_ownerCombat != null &&
                 _ownerCombat.TryGetComponent<NetworkObject>(out NetworkObject ownerObject))
        {
            IgnoreCollisionWithOwner(ownerObject);
        }
    }

    /// <summary>
    /// 서버에서 포물선 발사체를 초기화합니다.
    /// </summary>
    public void InitializeBallistic(
        Vector3 aimDirection,
        float speed,
        float launchHeight,
        float gravity,
        float damage,
        NetworkConnection owner,
        float maxRange,
        int collisionLayerMask,
        int damageLayerMask,
        float explosionRadius,
        int explosionBlockLayerMask,
        StatusEffectType statusEffectType,
        float statusEffectDuration,
        float statusEffectMagnitude,
        float impactFuseDelay,
        float maxLifetime,
        bool useLifetimeWhileFlying,
        bool allowOwnerlessDamage = false,
        bool canPierce = false,
        bool canRicochet = false,
        float ricochetDamageMultiplier = 0.7f,
        float ricochetSearchRadius = 12f,
        GameObject sourcePrefab = null,
        DamageReactionData reactionData = default,
        PlayerCombat ownerCombat = null)
    {
        _sourcePrefab = sourcePrefab != null ? sourcePrefab : _sourcePrefab;
        _ownerCombat = CombatDamageUtility.ResolveAttackerCombat(owner, ownerCombat);
        Vector3 initialVelocity = BallisticTrajectoryUtility.GetInitialVelocity(aimDirection, speed, launchHeight);

        Direction.Value = aimDirection.normalized;
        Speed.Value = speed;
        Damage.Value = damage;
        OwnerConnection.Value = owner;
        MaxRange.Value = maxRange;
        CollisionLayerMask.Value = collisionLayerMask;
        DamageLayerMask.Value = damageLayerMask;
        UseBallisticTrajectory.Value = true;
        BallisticGravity.Value = gravity;
        CurrentVelocity.Value = initialVelocity;
        ExplosionRadius.Value = Mathf.Max(explosionRadius, 0f);
        ExplosionBlockLayerMask.Value = explosionBlockLayerMask;
        IsInitialized.Value = true;
        AllowOwnerlessDamage.Value = allowOwnerlessDamage;
        CanPierce.Value = canPierce;
        CanRicochet.Value = canRicochet;
        RemainingRicochets.Value = canRicochet ? 1 : 0;
        RicochetDamageMultiplier.Value = Mathf.Clamp(ricochetDamageMultiplier, 0f, 1f);
        RicochetSearchRadius.Value = Mathf.Max(0.1f, ricochetSearchRadius);
        ApplyDamageReactionData(reactionData);
        _configuredLifetime = Mathf.Max(maxLifetime, 0.1f);
        _statusEffectType = statusEffectType;
        _statusEffectDuration = Mathf.Max(statusEffectDuration, 0f);
        _statusEffectMagnitude = Mathf.Max(statusEffectMagnitude, 0f);
        _impactFuseDelay = Mathf.Max(impactFuseDelay, 0f);
        _useLifetimeWhileFlying = useLifetimeWhileFlying;

        _lifeEndTime.Value = _useLifetimeWhileFlying
            ? Time.time + _configuredLifetime
            : 0f;
        _startPosition.Value = transform.position;
        _hasHit = false;
        _despawnScheduled.Value = false;
        _waitingForFuseAfterImpact = false;
        _fuseExplosionPosition = Vector3.zero;
        _fuseExplosionNormal = Vector3.up;
        _piercedTargets.Clear();

        if (_projectileCollider == null)
        {
            _projectileCollider = GetComponent<Collider>();
        }

        if (owner != null && owner.FirstObject != null)
        {
            IgnoreCollisionWithOwner(owner.FirstObject);
        }
        else if (_ownerCombat != null &&
                 _ownerCombat.TryGetComponent<NetworkObject>(out NetworkObject ownerObject))
        {
            IgnoreCollisionWithOwner(ownerObject);
        }
    }

    /// <summary>
    /// 발사 직후 즉시 충돌한 경우 충돌 지점에서 바로 처리합니다.
    /// </summary>
    public void ResolveImmediateImpact(Vector3 hitPoint, Vector3 hitNormal, Collider hitCollider = null)
    {
        if (_hasHit) return;

        MoveToImpactSurface(hitPoint, hitNormal);

        if (ExplosionRadius.Value > 0f)
        {
            if (_impactFuseDelay <= 0f)
            {
                ExplodeAt(hitPoint, Vector3.up);
            }
            else
            {
                ArmDelayedExplosion(hitPoint, Vector3.up);
            }

            return;
        }

        _hasHit = true;
        ApplyDirectHitDamage(hitCollider, hitPoint);
        ScheduleDespawn(hitPoint, hitNormal);
    }

    private void MoveToImpactSurface(Vector3 hitPoint, Vector3 hitNormal)
    {
        if (_projectileCollider == null)
        {
            return;
        }

        Bounds bounds = _projectileCollider.bounds;
        Vector3 boundsCenterOffset = bounds.center - transform.position;
        Vector3 safeNormal = hitNormal.sqrMagnitude > 0.0001f ? hitNormal.normalized : Vector3.up;
        Vector3 absNormal = new(Mathf.Abs(safeNormal.x), Mathf.Abs(safeNormal.y), Mathf.Abs(safeNormal.z));
        float surfaceOffset = Vector3.Dot(bounds.extents, absNormal);

        transform.position = hitPoint + (safeNormal * surfaceOffset) - boundsCenterOffset;
    }

    #endregion
}
