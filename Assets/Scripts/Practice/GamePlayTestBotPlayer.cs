using FishNet;
using FishNet.Object;
using UnityEngine;

namespace ProjectVoid.Practice
{
    /// <summary>
    /// GamePlayTest에서 서버가 추가 스폰한 봇 플레이어를 식별하고 간단한 테스트 발사를 수행합니다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GamePlayTestBotPlayer : MonoBehaviour
    {
        #region Constants

        private const string DEFAULT_TEST_GUN_ITEM_ID = "Rifle";
        private const float TARGET_AIM_HEIGHT = 1.2f;
        private const float MIN_SEMI_AUTO_CLICK_INTERVAL = 0.05f;

        #endregion

        #region Serialized Fields

        [SerializeField] private string _displayName = "Bot";
        [SerializeField] private bool _autoFireEnabled;
        [SerializeField] [Min(0f)] private float _initialFireDelaySeconds = 1f;
        [SerializeField] private bool _grantInfiniteAmmo;
        [SerializeField] private string _testGunItemId = DEFAULT_TEST_GUN_ITEM_ID;
        [SerializeField] private LayerMask _visionBlockLayers;

        #endregion

        #region Private Fields

        private PlayerCombat _ownCombat;
        private PlayerCombat _preferredTargetCombat;
        private PlayerCombat _targetCombat;
        private NetworkedWeapon _weapon;
        private PlayerInventory _inventory;
        private PlayerController _playerController;
        private StatusEffectController _statusEffectController;
        private AimVisualizer _aimVisualizer;
        private float _fireAllowedTime;
        private float _nextSemiAutoClickTime;
        private bool _ammoSettingApplied;
        private bool _missingGunWarningLogged;

        #endregion

        #region Properties

        public string DisplayName => string.IsNullOrWhiteSpace(_displayName)
            ? "Bot"
            : _displayName.Trim();

        #endregion

        #region Unity Lifecycle

        private void Awake()
        {
            _ownCombat = GetComponent<PlayerCombat>();
            _weapon = GetComponent<NetworkedWeapon>();
            _inventory = GetComponent<PlayerInventory>();
            _playerController = GetComponent<PlayerController>();
            _statusEffectController = GetComponent<StatusEffectController>();
            _aimVisualizer = GetComponent<AimVisualizer>();
            EnsureVisionBlockLayers();
        }

        private void Update()
        {
            TickAutoFire();
        }

        private void OnValidate()
        {
            _initialFireDelaySeconds = Mathf.Max(0f, _initialFireDelaySeconds);
            EnsureVisionBlockLayers();
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// 봇 표시 이름을 설정합니다.
        /// </summary>
        public void SetDisplayName(string displayName)
        {
            _displayName = string.IsNullOrWhiteSpace(displayName)
                ? "Bot"
                : displayName.Trim();
        }

        /// <summary>
        /// 테스트용 자동 조준/발사 설정을 적용합니다.
        /// </summary>
        public void ConfigureAutoFire(
            PlayerCombat targetCombat,
            bool enabled,
            float initialFireDelaySeconds,
            bool grantInfiniteAmmo,
            string testGunItemId)
        {
            _preferredTargetCombat = targetCombat;
            _targetCombat = null;
            _autoFireEnabled = enabled;
            _initialFireDelaySeconds = Mathf.Max(0f, initialFireDelaySeconds);
            _grantInfiniteAmmo = grantInfiniteAmmo;
            _testGunItemId = string.IsNullOrWhiteSpace(testGunItemId)
                ? DEFAULT_TEST_GUN_ITEM_ID
                : testGunItemId.Trim();
            _fireAllowedTime = Time.time + _initialFireDelaySeconds;
            _nextSemiAutoClickTime = _fireAllowedTime;
            _ammoSettingApplied = false;
            _missingGunWarningLogged = false;
        }

        #endregion

        #region Auto Fire

        private void TickAutoFire()
        {
            if (!_autoFireEnabled)
            {
                return;
            }

            if (!GameStateGate.CanProcessAI() || !GameStateGate.CanUseWeaponActions())
            {
                _targetCombat = null;
                return;
            }

            if (_weapon == null)
            {
                _weapon = GetComponent<NetworkedWeapon>();
            }

            if (_weapon == null || !_weapon.IsServerInitialized)
            {
                return;
            }

            if (_ownCombat == null)
            {
                _ownCombat = GetComponent<PlayerCombat>();
            }

            if (_ownCombat == null || !_ownCombat.IsAlive)
            {
                return;
            }

            if (ArePlayerActionsBlocked())
            {
                _targetCombat = null;
                return;
            }

            ApplyAmmoSettingIfNeeded();
            if (!EnsureGunEquipped(out GunData gunData))
            {
                return;
            }

            _targetCombat = ResolveVisibleTarget(gunData);
            if (_targetCombat == null)
            {
                return;
            }

            if (!TryResolveFireSolution(
                    gunData,
                    _targetCombat,
                    out Vector3 aimDirection,
                    out float ballisticChargeNormalized,
                    out float ballisticLaunchHeight))
            {
                return;
            }

            if (aimDirection.sqrMagnitude <= 0.0001f)
            {
                return;
            }

            transform.rotation = Quaternion.LookRotation(aimDirection);

            if (Time.time < _fireAllowedTime || !ShouldTryFire(gunData))
            {
                return;
            }

            if (TryReloadIfNeeded())
            {
                return;
            }

            _weapon.Fire(aimDirection, ballisticChargeNormalized, ballisticLaunchHeight);
        }

        private void ApplyAmmoSettingIfNeeded()
        {
            if (_ammoSettingApplied)
            {
                return;
            }

            _weapon.SetInfiniteAmmo(_grantInfiniteAmmo);
            _ammoSettingApplied = true;
        }

        private bool EnsureGunEquipped(out GunData gunData)
        {
            gunData = null;

            if (_inventory == null)
            {
                _inventory = GetComponent<PlayerInventory>();
            }

            NetworkedItem equippedWeaponItem = _inventory != null
                ? _inventory.GetEquippedItem(ItemType.Weapon)
                : null;
            if (equippedWeaponItem != null && equippedWeaponItem.GetItemData() is GunData equippedGunData)
            {
                gunData = equippedGunData;
                return true;
            }

            if (ItemDatabase.Instance == null)
            {
                return false;
            }

            if (ItemDatabase.GetItem(_testGunItemId) is GunData loadedGunData)
            {
                if (_inventory != null && TrySpawnAndEquipGun(loadedGunData, out gunData))
                {
                    _missingGunWarningLogged = false;
                    return true;
                }

                LogMissingGunWarningOnce();
                return false;
            }

            LogMissingGunWarningOnce();
            return false;
        }

        private bool TrySpawnAndEquipGun(GunData gunData, out GunData equippedGunData)
        {
            equippedGunData = null;
            if (gunData == null || _inventory == null || _inventory.NetworkObject == null)
            {
                return false;
            }

            if (gunData.ModelPrefab == null)
            {
                return false;
            }

            NetworkObject itemPrefab = gunData.ModelPrefab.GetComponent<NetworkObject>();
            if (itemPrefab == null)
            {
                return false;
            }

            Transform attachPoint = _weapon != null && _weapon.WeaponAttachPoint != null
                ? _weapon.WeaponAttachPoint
                : transform;
            NetworkObject itemObject = Instantiate(itemPrefab, attachPoint.position, attachPoint.rotation);
            NetworkedItem networkedItem = itemObject.GetComponent<NetworkedItem>();
            if (networkedItem == null)
            {
                Destroy(itemObject.gameObject);
                return false;
            }

            networkedItem.ItemID.Value = gunData.ItemID;
            networkedItem.Tier.Value = ItemTier.Normal;
            networkedItem.CurrentAmmo.Value = gunData.MagazineSize;
            networkedItem.TotalAmmo.Value = gunData.MaxAmmo;
            networkedItem.CurrentVelocity.Value = Vector3.zero;
            networkedItem.HasLanded.Value = false;
            networkedItem.IsDropped.Value = false;
            networkedItem.OwnerObjectId.Value = _inventory.NetworkObject.ObjectId;
            networkedItem.OwnerConnection.Value = _inventory.Owner;

            InstanceFinder.ServerManager.Spawn(itemObject);
            if (!_inventory.TryAddItem(networkedItem))
            {
                InstanceFinder.ServerManager.Despawn(itemObject);
                return false;
            }

            equippedGunData = _weapon != null && _weapon.CurrentWeaponData is GunData currentGunData
                ? currentGunData
                : gunData;
            return true;
        }

        private bool ArePlayerActionsBlocked()
        {
            if (!GameStateGate.CanUseWeaponActions())
            {
                return true;
            }

            if (_playerController == null)
            {
                _playerController = GetComponent<PlayerController>();
            }

            if (_playerController != null &&
                (_playerController.IsSkillMoving || _playerController.IsAntiGravityActive))
            {
                return true;
            }

            if (_statusEffectController == null)
            {
                _statusEffectController = GetComponent<StatusEffectController>();
            }

            return _statusEffectController != null && _statusEffectController.BlocksWeaponActions();
        }

        private PlayerCombat ResolveVisibleTarget(GunData gunData)
        {
            if (IsValidVisibleTarget(_preferredTargetCombat, gunData))
            {
                return _preferredTargetCombat;
            }

            PlayerCombat[] candidates = FindObjectsByType<PlayerCombat>(FindObjectsSortMode.None);
            PlayerCombat closestTarget = null;
            float closestDistanceSqr = float.MaxValue;

            for (int i = 0; i < candidates.Length; i++)
            {
                PlayerCombat candidate = candidates[i];
                if (!IsValidVisibleTarget(candidate, gunData))
                {
                    continue;
                }

                float distanceSqr = (candidate.transform.position - transform.position).sqrMagnitude;
                if (distanceSqr >= closestDistanceSqr)
                {
                    continue;
                }

                closestTarget = candidate;
                closestDistanceSqr = distanceSqr;
            }

            return closestTarget;
        }

        private bool IsValidVisibleTarget(PlayerCombat candidate, GunData gunData)
        {
            if (candidate == null ||
                candidate == _ownCombat ||
                !candidate.IsAlive ||
                candidate.GetComponent<GamePlayTestBotPlayer>() != null)
            {
                return false;
            }

            return IsTargetInWeaponVision(candidate, gunData);
        }

        private bool IsTargetInWeaponVision(PlayerCombat candidate, GunData gunData)
        {
            Vector3 origin = transform.position + Vector3.up * TARGET_AIM_HEIGHT;
            Vector3 targetPosition = candidate.transform.position + Vector3.up * TARGET_AIM_HEIGHT;
            Vector3 toTarget = targetPosition - origin;
            Vector3 flatToTarget = new Vector3(toTarget.x, 0f, toTarget.z);
            float distance = flatToTarget.magnitude;

            if (distance <= 0.0001f)
            {
                return true;
            }

            if (distance > Mathf.Max(gunData.AimFOVRange, 0f))
            {
                return false;
            }

            return HasLineOfSight(origin, targetPosition);
        }

        private bool HasLineOfSight(Vector3 origin, Vector3 targetPosition)
        {
            if (_visionBlockLayers.value == 0)
            {
                return true;
            }

            Vector3 toTarget = targetPosition - origin;
            float distance = toTarget.magnitude;
            if (distance <= 0.0001f)
            {
                return true;
            }

            return !Physics.Raycast(
                origin,
                toTarget / distance,
                distance,
                _visionBlockLayers,
                QueryTriggerInteraction.Ignore);
        }

        private bool ShouldTryFire(GunData gunData)
        {
            if (gunData.FireMode == FireMode.FullAuto)
            {
                return true;
            }

            if (Time.time < _nextSemiAutoClickTime)
            {
                return false;
            }

            _nextSemiAutoClickTime = Time.time + Mathf.Max(gunData.AttackDelay, MIN_SEMI_AUTO_CLICK_INTERVAL);
            return true;
        }

        private bool TryReloadIfNeeded()
        {
            if (_weapon.IsReloading.Value)
            {
                return true;
            }

            if (_weapon.CurrentAmmo.Value > 0)
            {
                return false;
            }

            if (_weapon.CanReload())
            {
                _weapon.Reload();
            }

            return true;
        }

        private Vector3 GetAimDirectionToTarget(PlayerCombat targetCombat)
        {
            Vector3 targetPosition = targetCombat.transform.position + Vector3.up * TARGET_AIM_HEIGHT;
            Vector3 direction = targetPosition - transform.position;
            direction.y = 0f;

            if (direction.sqrMagnitude <= 0.0001f)
            {
                return Vector3.zero;
            }

            return direction.normalized;
        }

        private bool TryResolveFireSolution(
            GunData gunData,
            PlayerCombat targetCombat,
            out Vector3 aimDirection,
            out float ballisticChargeNormalized,
            out float ballisticLaunchHeight)
        {
            ballisticChargeNormalized = 1f;
            ballisticLaunchHeight = -1f;

            if (gunData != null && gunData.UseBallisticTrajectory)
            {
                return TryResolveBallisticFireSolution(
                    gunData,
                    targetCombat,
                    out aimDirection,
                    out ballisticChargeNormalized,
                    out ballisticLaunchHeight);
            }

            aimDirection = GetAimDirectionToTarget(targetCombat);
            return aimDirection.sqrMagnitude > 0.0001f;
        }

        private bool TryResolveBallisticFireSolution(
            GunData gunData,
            PlayerCombat targetCombat,
            out Vector3 aimDirection,
            out float ballisticChargeNormalized,
            out float ballisticLaunchHeight)
        {
            aimDirection = Vector3.zero;
            ballisticChargeNormalized = 1f;
            ballisticLaunchHeight = gunData.BallisticLaunchHeight;

            if (targetCombat == null)
            {
                return false;
            }

            Vector3 origin = GetBallisticOrigin();
            Vector3 targetPoint = GetBallisticTargetPoint(targetCombat);
            if (!BallisticTrajectoryUtility.TrySolveLaunchToTarget(
                    origin,
                    targetPoint,
                    ballisticLaunchHeight,
                    gunData.BallisticGravity,
                    out Vector3 solvedDirection,
                    out float requiredSpeed))
            {
                aimDirection = GetAimDirectionToTarget(targetCombat);
                return aimDirection.sqrMagnitude > 0.0001f;
            }

            float maxLaunchSpeed = Mathf.Max(gunData.ProjectileSpeed, 0.01f);
            float minLaunchSpeed = Mathf.Max(
                maxLaunchSpeed * gunData.BallisticMinLaunchSpeedMultiplier,
                0.01f);
            float clampedLaunchSpeed = Mathf.Clamp(requiredSpeed, minLaunchSpeed, maxLaunchSpeed);

            ballisticChargeNormalized = Mathf.InverseLerp(minLaunchSpeed, maxLaunchSpeed, clampedLaunchSpeed);
            aimDirection = solvedDirection.sqrMagnitude > 0.0001f
                ? solvedDirection.normalized
                : GetAimDirectionToTarget(targetCombat);
            return aimDirection.sqrMagnitude > 0.0001f;
        }

        private Vector3 GetBallisticOrigin()
        {
            if (_aimVisualizer == null)
            {
                _aimVisualizer = GetComponent<AimVisualizer>();
            }

            return _aimVisualizer != null
                ? _aimVisualizer.GetBallisticOrigin()
                : transform.position + Vector3.up * TARGET_AIM_HEIGHT;
        }

        private Vector3 GetBallisticTargetPoint(PlayerCombat targetCombat)
        {
            Vector3 targetPoint = targetCombat.transform.position;
            return TryProjectToGround(targetPoint, out Vector3 groundPoint)
                ? groundPoint
                : targetPoint;
        }

        private static bool TryProjectToGround(Vector3 sourcePoint, out Vector3 groundPoint)
        {
            int groundMask = LayerMask.GetMask("Ground");
            if (groundMask == 0)
            {
                groundPoint = sourcePoint;
                return false;
            }

            Vector3 rayOrigin = sourcePoint + Vector3.up * 50f;
            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 100f, groundMask, QueryTriggerInteraction.Ignore))
            {
                groundPoint = hit.point;
                return true;
            }

            groundPoint = sourcePoint;
            return false;
        }

        private void LogMissingGunWarningOnce()
        {
            if (_missingGunWarningLogged)
            {
                return;
            }

            _missingGunWarningLogged = true;
            Debug.LogWarning($"[GamePlayTestBotPlayer] {DisplayName}의 테스트 총기를 찾지 못해 자동 발사를 건너뜁니다. ItemID={_testGunItemId}");
        }

        private void EnsureVisionBlockLayers()
        {
            if (_visionBlockLayers.value != 0)
            {
                return;
            }

            _visionBlockLayers = LayerMask.GetMask("Wall", "MapObject", "LootBox");
        }

        #endregion
    }
}
