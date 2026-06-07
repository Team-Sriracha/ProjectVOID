using FishNet.Object;
using ProjectVoid.Map;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectVoid.Bots
{
    /// <summary>
    /// 봇이 추적 중인 월드 목적지 종류입니다.
    /// </summary>
    public enum BotWorldObjectiveKind
    {
        None = 0,
        ExplorationPoint = 1,
        LootBox = 2,
        ConsumableItem = 3,
        WeaponItem = 4,
        ArmorItem = 5,
        RoomTransition = 6,
        Mob = 7
    }

    /// <summary>
    /// 봇이 방을 순회하고 무기/소모품을 확보하기 위한 월드 목적지를 찾습니다.
    /// </summary>
    public static class BotWorldObjectiveUtility
    {
        #region Constants

        private const float DEFAULT_NAVMESH_SAMPLE_DISTANCE = 3f;
        private const float DEFAULT_PICKUP_RADIUS = 2f;
        private const float CONSUMABLE_NAME_BONUS = 8f;
        private const float WEAPON_UPGRADE_SCORE_MARGIN = 0.15f;
        private const float ARMOR_UPGRADE_DEFENSE_MARGIN = 0.01f;
        private const int RANDOM_NAVMESH_SAMPLE_COUNT = 24;

        #endregion

        #region Public Methods

        /// <summary>
        /// 현재 HP 기준으로 회복 소모품이 필요한지 반환합니다.
        /// </summary>
        public static bool NeedsHealth(PlayerCombat combat, float healthThreshold01)
        {
            if (combat == null || !combat.IsAlive)
            {
                return false;
            }

            return GetHealth01(combat) < Mathf.Clamp01(healthThreshold01);
        }

        /// <summary>
        /// 현재 탄약 기준으로 탄약 소모품이 필요한지 반환합니다.
        /// </summary>
        public static bool NeedsAmmo(NetworkedWeapon weapon, float ammoThreshold01)
        {
            if (weapon == null || weapon.IsInfiniteAmmoEnabled || weapon.CurrentWeaponData is not GunData gunData)
            {
                return false;
            }

            float totalAmmo01 = Mathf.Clamp01((float)weapon.TotalAmmo.Value / Mathf.Max(gunData.MaxAmmo, 1));
            return totalAmmo01 < Mathf.Clamp01(ammoThreshold01);
        }

        /// <summary>
        /// 기본 Hand 무기만 가진 상태라 LootBox 무기가 필요한지 반환합니다.
        /// </summary>
        public static bool NeedsWeapon(PlayerInventory inventory)
        {
            return inventory == null || !inventory.HasWeaponEquipped();
        }

        /// <summary>
        /// 방어구 슬롯이 비어 있어 LootBox 또는 드랍 방어구가 필요한지 반환합니다.
        /// </summary>
        public static bool NeedsArmor(PlayerInventory inventory)
        {
            return inventory == null || inventory.GetEquippedItem(ItemType.Armor) == null;
        }

        /// <summary>
        /// LootBox 이름 기준으로 소모품 상자인지 반환합니다.
        /// </summary>
        public static bool IsConsumableNamedLootBox(LootBox lootBox)
        {
            return lootBox != null && IsConsumableNamedObject(lootBox.gameObject);
        }

        /// <summary>
        /// 봇 주변의 유용한 월드 아이템을 서버 권한으로 즉시 획득하거나 소비합니다.
        /// </summary>
        public static bool TryPickupUsefulWorldItemsNearby(
            NetworkObject actorObject,
            PlayerInventory inventory,
            PlayerCombat combat,
            NetworkedWeapon weapon,
            float pickupRadius,
            int ignoredWeaponObjectId = 0,
            bool includeWeaponItems = true)
        {
            if (actorObject == null)
            {
                return false;
            }

            bool consumedAny = false;
            NetworkedItem[] items = Object.FindObjectsByType<NetworkedItem>(FindObjectsSortMode.None);
            for (int i = 0; i < items.Length; i++)
            {
                NetworkedItem item = items[i];
                if (!IsUsefulWorldItem(item, inventory, combat, weapon, ignoredWeaponObjectId, includeWeaponItems))
                {
                    continue;
                }

                float allowedRadius = Mathf.Max(pickupRadius, DEFAULT_PICKUP_RADIUS);
                if ((item.transform.position - actorObject.transform.position).sqrMagnitude > allowedRadius * allowedRadius)
                {
                    continue;
                }

                consumedAny |= item.TryPickupForServerBot(actorObject);
            }

            return consumedAny;
        }

        /// <summary>
        /// 봇 주변의 유용한 소모품을 서버 권한으로 즉시 소비합니다.
        /// </summary>
        public static bool TryPickupUsefulConsumablesNearby(
            NetworkObject actorObject,
            PlayerCombat combat,
            NetworkedWeapon weapon,
            float pickupRadius)
        {
            if (actorObject == null)
            {
                return false;
            }

            bool consumedAny = false;
            NetworkedItem[] items = Object.FindObjectsByType<NetworkedItem>(FindObjectsSortMode.None);
            for (int i = 0; i < items.Length; i++)
            {
                NetworkedItem item = items[i];
                if (!IsUsefulConsumable(item, combat, weapon))
                {
                    continue;
                }

                float allowedRadius = Mathf.Max(pickupRadius, DEFAULT_PICKUP_RADIUS);
                if ((item.transform.position - actorObject.transform.position).sqrMagnitude > allowedRadius * allowedRadius)
                {
                    continue;
                }

                consumedAny |= item.TryPickupForServerBot(actorObject);
            }

            return consumedAny;
        }

        /// <summary>
        /// 현재 상태에서 가장 우선도가 높은 소모품 드랍 아이템을 찾습니다.
        /// </summary>
        public static bool TryFindUsefulConsumable(
            Transform actorTransform,
            PlayerCombat combat,
            NetworkedWeapon weapon,
            float searchRadius,
            out NetworkedItem selectedItem,
            OxygenDepletionManager oxygenDepletionManager = null)
        {
            selectedItem = null;
            if (actorTransform == null)
            {
                return false;
            }

            float searchRadiusSqr = searchRadius * searchRadius;
            float bestScore = float.MinValue;
            NetworkedItem[] items = Object.FindObjectsByType<NetworkedItem>(FindObjectsSortMode.None);
            for (int i = 0; i < items.Length; i++)
            {
                NetworkedItem item = items[i];
                if (!IsUsefulConsumable(item, combat, weapon))
                {
                    continue;
                }

                Vector3 itemPosition = item.transform.position;
                if (IsRestrictedObjectivePosition(oxygenDepletionManager, itemPosition))
                {
                    continue;
                }

                float directDistanceSqr = (itemPosition - actorTransform.position).sqrMagnitude;
                if (directDistanceSqr > searchRadiusSqr)
                {
                    continue;
                }

                if (!TryGetNavMeshPathDistance(actorTransform.position, itemPosition, out float pathDistance))
                {
                    continue;
                }

                float score = GetConsumableUtility(item, combat, weapon) * 100f - pathDistance;
                if (score > bestScore)
                {
                    bestScore = score;
                    selectedItem = item;
                }
            }

            return selectedItem != null;
        }

        /// <summary>
        /// 실제 시야에 보이는 드랍 무기 중 현재 장비보다 유용한 아이템을 찾습니다.
        /// </summary>
        public static bool TryFindVisibleUsefulWeaponItem(
            Transform actorTransform,
            PlayerInventory inventory,
            NetworkedWeapon weapon,
            VisionSource visionSource,
            float searchRadius,
            out NetworkedItem selectedItem,
            OxygenDepletionManager oxygenDepletionManager = null,
            int ignoredWeaponObjectId = 0)
        {
            selectedItem = null;
            if (actorTransform == null)
            {
                return false;
            }

            float searchRadiusSqr = searchRadius * searchRadius;
            float bestScore = float.MinValue;
            NetworkedItem[] items = Object.FindObjectsByType<NetworkedItem>(FindObjectsSortMode.None);
            for (int i = 0; i < items.Length; i++)
            {
                NetworkedItem item = items[i];
                if (!IsUsefulWeaponItem(item, inventory, weapon, ignoredWeaponObjectId)
                    || !IsVisibleDroppedItem(actorTransform, visionSource, item))
                {
                    continue;
                }

                Vector3 itemPosition = item.transform.position;
                if (IsRestrictedObjectivePosition(oxygenDepletionManager, itemPosition))
                {
                    continue;
                }

                float directDistanceSqr = (itemPosition - actorTransform.position).sqrMagnitude;
                if (directDistanceSqr > searchRadiusSqr)
                {
                    continue;
                }

                if (!TryGetNavMeshPathDistance(actorTransform.position, itemPosition, out float pathDistance))
                {
                    continue;
                }

                float score = GetWeaponItemUtility(item) * 100f - pathDistance;
                if (score > bestScore)
                {
                    bestScore = score;
                    selectedItem = item;
                }
            }

            return selectedItem != null;
        }

        /// <summary>
        /// 실제 시야에 보이는 드랍 방어구 중 현재 장비보다 유용한 아이템을 찾습니다.
        /// </summary>
        public static bool TryFindVisibleUsefulArmorItem(
            Transform actorTransform,
            PlayerInventory inventory,
            VisionSource visionSource,
            float searchRadius,
            out NetworkedItem selectedItem,
            OxygenDepletionManager oxygenDepletionManager = null)
        {
            selectedItem = null;
            if (actorTransform == null)
            {
                return false;
            }

            float searchRadiusSqr = searchRadius * searchRadius;
            float bestScore = float.MinValue;
            NetworkedItem[] items = Object.FindObjectsByType<NetworkedItem>(FindObjectsSortMode.None);
            for (int i = 0; i < items.Length; i++)
            {
                NetworkedItem item = items[i];
                if (!IsUsefulArmorItem(item, inventory)
                    || !IsVisibleDroppedItem(actorTransform, visionSource, item))
                {
                    continue;
                }

                Vector3 itemPosition = item.transform.position;
                if (IsRestrictedObjectivePosition(oxygenDepletionManager, itemPosition))
                {
                    continue;
                }

                float directDistanceSqr = (itemPosition - actorTransform.position).sqrMagnitude;
                if (directDistanceSqr > searchRadiusSqr)
                {
                    continue;
                }

                if (!TryGetNavMeshPathDistance(actorTransform.position, itemPosition, out float pathDistance))
                {
                    continue;
                }

                float score = GetArmorItemUtility(item) * 100f - pathDistance;
                if (score > bestScore)
                {
                    bestScore = score;
                    selectedItem = item;
                }
            }

            return selectedItem != null;
        }

        /// <summary>
        /// 자원 확보 또는 탐색용 LootBox를 찾습니다.
        /// </summary>
        public static bool TryFindLootBox(
            Transform actorTransform,
            bool preferConsumableBox,
            float searchRadius,
            out LootBox selectedLootBox,
            OxygenDepletionManager oxygenDepletionManager = null,
            bool excludeConsumableNamedBox = false)
        {
            return TryFindLootBox(
                actorTransform,
                preferConsumableBox,
                false,
                searchRadius,
                out selectedLootBox,
                oxygenDepletionManager,
                excludeConsumableNamedBox);
        }

        /// <summary>
        /// 자원 확보 또는 장비 확보용 LootBox를 찾습니다.
        /// 장비 확보 목적이면 이름 가중치 없이 가장 가까운 상자를 우선합니다.
        /// </summary>
        public static bool TryFindLootBox(
            Transform actorTransform,
            bool preferConsumableBox,
            bool preferEquipmentBox,
            float searchRadius,
            out LootBox selectedLootBox,
            OxygenDepletionManager oxygenDepletionManager = null,
            bool excludeConsumableNamedBox = false)
        {
            selectedLootBox = null;
            if (actorTransform == null)
            {
                return false;
            }

            float searchRadiusSqr = searchRadius * searchRadius;
            LootBox[] lootBoxes = Object.FindObjectsByType<LootBox>(FindObjectsSortMode.None);
            bool hasEquipmentBoxCandidate = preferEquipmentBox
                                            && HasLootBoxCandidate(
                                                actorTransform,
                                                lootBoxes,
                                                searchRadiusSqr,
                                                oxygenDepletionManager,
                                                excludeConsumableNamedBox: true);
            float bestScore = float.MinValue;
            for (int i = 0; i < lootBoxes.Length; i++)
            {
                LootBox lootBox = lootBoxes[i];
                if (lootBox == null || !lootBox.IsAlive)
                {
                    continue;
                }

                Vector3 lootBoxPosition = lootBox.transform.position;
                if (IsRestrictedObjectivePosition(oxygenDepletionManager, lootBoxPosition))
                {
                    continue;
                }

                float directDistanceSqr = (lootBoxPosition - actorTransform.position).sqrMagnitude;
                if (directDistanceSqr > searchRadiusSqr)
                {
                    continue;
                }

                if (!TryGetNavMeshPathDistance(actorTransform.position, lootBoxPosition, out float pathDistance))
                {
                    continue;
                }

                float score = -pathDistance;
                bool isConsumableNamedBox = IsConsumableNamedObject(lootBox.gameObject);
                if (excludeConsumableNamedBox && isConsumableNamedBox)
                {
                    continue;
                }

                if (hasEquipmentBoxCandidate && isConsumableNamedBox)
                {
                    continue;
                }

                if (!preferEquipmentBox && preferConsumableBox && isConsumableNamedBox)
                {
                    score += CONSUMABLE_NAME_BONUS;
                }
                else if (preferEquipmentBox && isConsumableNamedBox)
                {
                    score -= CONSUMABLE_NAME_BONUS;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    selectedLootBox = lootBox;
                }
            }

            return selectedLootBox != null;
        }

        /// <summary>
        /// Hand 상태 fallback용으로 거리 제한이나 NavMesh 경로 실패에 덜 민감하게 가장 가까운 살아있는 LootBox를 찾습니다.
        /// </summary>
        public static bool TryFindAnyReachableLootBox(
            Transform actorTransform,
            bool preferConsumableBox,
            bool preferEquipmentBox,
            out LootBox selectedLootBox,
            OxygenDepletionManager oxygenDepletionManager = null,
            bool excludeConsumableNamedBox = false)
        {
            selectedLootBox = null;
            if (actorTransform == null)
            {
                return false;
            }

            LootBox[] lootBoxes = Object.FindObjectsByType<LootBox>(FindObjectsSortMode.None);
            float bestScore = float.MinValue;
            for (int i = 0; i < lootBoxes.Length; i++)
            {
                LootBox lootBox = lootBoxes[i];
                if (lootBox == null || !lootBox.IsAlive)
                {
                    continue;
                }

                Vector3 lootBoxPosition = lootBox.transform.position;
                if (IsRestrictedObjectivePosition(oxygenDepletionManager, lootBoxPosition))
                {
                    continue;
                }

                float directDistance = Vector3.Distance(actorTransform.position, lootBoxPosition);
                bool hasPath = TryGetNavMeshPathDistance(actorTransform.position, lootBoxPosition, out float pathDistance);
                float score = hasPath ? -pathDistance : -(directDistance + 100f);
                bool isConsumableNamedBox = IsConsumableNamedObject(lootBox.gameObject);
                if (excludeConsumableNamedBox && isConsumableNamedBox)
                {
                    continue;
                }

                if (!preferEquipmentBox && preferConsumableBox && isConsumableNamedBox)
                {
                    score += CONSUMABLE_NAME_BONUS;
                }
                else if (preferEquipmentBox && isConsumableNamedBox)
                {
                    score -= CONSUMABLE_NAME_BONUS;
                }

                if (score <= bestScore)
                {
                    continue;
                }

                bestScore = score;
                selectedLootBox = lootBox;
            }

            return selectedLootBox != null;
        }

        /// <summary>
        /// 현재 방에 머무르지 않도록 다음 탐색 지점을 선택합니다.
        /// </summary>
        public static bool TrySelectExplorationPoint(
            Transform actorTransform,
            float minDistance,
            float searchRadius,
            Vector3 previousPoint,
            bool hasPreviousPoint,
            float previousAvoidRadius,
            out Vector3 selectedPoint,
            OxygenDepletionManager oxygenDepletionManager = null)
        {
            selectedPoint = Vector3.zero;
            if (actorTransform == null)
            {
                return false;
            }

            float bestScore = float.MinValue;
            bool found = false;
            EvaluateLootBoxPoints(
                actorTransform,
                minDistance,
                searchRadius,
                previousPoint,
                hasPreviousPoint,
                previousAvoidRadius,
                ref selectedPoint,
                ref bestScore,
                ref found,
                oxygenDepletionManager);
            EvaluateSpawnPoints(
                actorTransform,
                minDistance,
                searchRadius,
                previousPoint,
                hasPreviousPoint,
                previousAvoidRadius,
                ref selectedPoint,
                ref bestScore,
                ref found,
                oxygenDepletionManager);
            EvaluateRandomNavMeshPoints(
                actorTransform,
                minDistance,
                searchRadius,
                previousPoint,
                hasPreviousPoint,
                previousAvoidRadius,
                ref selectedPoint,
                ref bestScore,
                ref found,
                oxygenDepletionManager);

            return found;
        }

        /// <summary>
        /// 봇이 공격 가능한 살아있는 몹 중 가장 유용한 대상을 찾습니다.
        /// </summary>
        public static bool TryFindVisibleMob(
            Transform actorTransform,
            VisionSource visionSource,
            float searchRadius,
            out MobCombat selectedMob,
            OxygenDepletionManager oxygenDepletionManager = null,
            bool requireVisibility = true)
        {
            selectedMob = null;
            if (actorTransform == null)
            {
                return false;
            }

            float searchRadiusSqr = Mathf.Max(searchRadius, 0.1f) * Mathf.Max(searchRadius, 0.1f);
            float bestScore = float.MinValue;
            MobCombat[] mobs = Object.FindObjectsByType<MobCombat>(FindObjectsSortMode.None);
            for (int i = 0; i < mobs.Length; i++)
            {
                MobCombat mob = mobs[i];
                if (mob == null || !mob.IsAlive)
                {
                    continue;
                }

                Vector3 mobPosition = mob.transform.position;
                if (IsRestrictedObjectivePosition(oxygenDepletionManager, mobPosition))
                {
                    continue;
                }

                float directDistanceSqr = (mobPosition - actorTransform.position).sqrMagnitude;
                if (directDistanceSqr > searchRadiusSqr)
                {
                    continue;
                }

                if (requireVisibility && !IsVisibleCombatTarget(actorTransform, visionSource, mob))
                {
                    continue;
                }

                bool hasPath = TryGetNavMeshPathDistance(actorTransform.position, mobPosition, out float pathDistance);
                float directDistance = Mathf.Sqrt(directDistanceSqr);
                float remainingHealth = Mathf.Max(mob.HP.Value, 1f);
                float score = (hasPath ? -pathDistance : -(directDistance + 25f)) - remainingHealth * 0.01f;
                if (score <= bestScore)
                {
                    continue;
                }

                bestScore = score;
                selectedMob = mob;
            }

            return selectedMob != null;
        }

        /// <summary>
        /// 대상 컴포넌트의 조준 위치를 반환합니다.
        /// </summary>
        public static Vector3 GetAimPoint(Component target)
        {
            if (target == null)
            {
                return Vector3.zero;
            }

            Collider targetCollider = target.GetComponentInChildren<Collider>();
            return targetCollider != null
                ? targetCollider.bounds.center
                : target.transform.position + Vector3.up;
        }

        /// <summary>
        /// 월드 위치까지 사격을 막는 벽/맵 오브젝트가 없는지 검사합니다.
        /// </summary>
        public static bool HasCombatLineOfSight(Vector3 origin, Vector3 target)
        {
            Vector3 direction = target - origin;
            float distance = direction.magnitude;
            if (distance <= 0.001f)
            {
                return true;
            }

            int obstacleMask = LayerMask.GetMask("Wall", "MapObject");
            return obstacleMask == 0 || !Physics.Raycast(origin, direction / distance, distance, obstacleMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>
        /// 대상 자신에게 속한 Collider를 제외하고 공격 라인이 막혔는지 검사합니다.
        /// </summary>
        public static bool HasCombatLineOfSightToTarget(Vector3 origin, Component targetComponent, Vector3 target)
        {
            if (targetComponent == null)
            {
                return HasCombatLineOfSight(origin, target);
            }

            Vector3 direction = target - origin;
            float distance = direction.magnitude;
            if (distance <= 0.001f)
            {
                return true;
            }

            int obstacleMask = LayerMask.GetMask("Wall", "MapObject");
            if (obstacleMask == 0)
            {
                return true;
            }

            RaycastHit[] hits = Physics.RaycastAll(origin, direction / distance, distance, obstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider hitCollider = hits[i].collider;
                if (hitCollider == null || hitCollider.transform.IsChildOf(targetComponent.transform))
                {
                    continue;
                }

                return false;
            }

            return true;
        }

        /// <summary>
        /// 두 컴포넌트의 Collider 표면 사이 최단 거리를 반환합니다.
        /// </summary>
        public static float GetColliderSurfaceDistance(Component sourceComponent, Component targetComponent)
        {
            if (sourceComponent == null || targetComponent == null)
            {
                return float.MaxValue;
            }

            Collider[] sourceColliders = sourceComponent.GetComponentsInChildren<Collider>();
            Collider[] targetColliders = targetComponent.GetComponentsInChildren<Collider>();
            float bestDistance = float.MaxValue;

            for (int i = 0; i < sourceColliders.Length; i++)
            {
                Collider sourceCollider = sourceColliders[i];
                if (sourceCollider == null || sourceCollider.isTrigger)
                {
                    continue;
                }

                for (int j = 0; j < targetColliders.Length; j++)
                {
                    Collider targetCollider = targetColliders[j];
                    if (targetCollider == null || targetCollider.isTrigger)
                    {
                        continue;
                    }

                    Vector3 targetPoint = targetCollider.ClosestPoint(sourceCollider.bounds.center);
                    Vector3 sourcePoint = sourceCollider.ClosestPoint(targetPoint);
                    Vector3 refinedTargetPoint = targetCollider.ClosestPoint(sourcePoint);
                    float distance = Vector3.Distance(sourcePoint, refinedTargetPoint);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                    }
                }
            }

            return bestDistance < float.MaxValue
                ? bestDistance
                : Vector3.Distance(sourceComponent.transform.position, targetComponent.transform.position);
        }

        /// <summary>
        /// 실제 근접 무기 판정과 같은 기준으로 대상 Collider가 무기 유효 범위 안에 있는지 검사합니다.
        /// </summary>
        public static bool CanMeleeWeaponReachTarget(
            Transform actorTransform,
            MeleeWeaponData meleeData,
            Component targetComponent,
            Vector3 aimPoint,
            float originHeight,
            float reachPadding = 0.45f,
            float anglePadding = 10f)
        {
            if (actorTransform == null || meleeData == null || targetComponent == null)
            {
                return false;
            }

            Vector3 origin = actorTransform.position + Vector3.up * originHeight;
            Vector3 aimDirection = aimPoint - origin;
            aimDirection.y = 0f;
            if (aimDirection.sqrMagnitude <= 0.0001f)
            {
                aimDirection = actorTransform.forward;
                aimDirection.y = 0f;
            }

            if (aimDirection.sqrMagnitude <= 0.0001f)
            {
                aimDirection = Vector3.forward;
            }

            aimDirection.Normalize();
            float reach = Mathf.Max(meleeData.Range, 0.1f) + Mathf.Max(reachPadding, 0f);
            float halfAngle = Mathf.Clamp(meleeData.AttackAngle * 0.5f + Mathf.Max(anglePadding, 0f), 0f, 180f);
            Collider[] targetColliders = targetComponent.GetComponentsInChildren<Collider>();

            for (int i = 0; i < targetColliders.Length; i++)
            {
                Collider targetCollider = targetColliders[i];
                if (targetCollider == null || targetCollider.isTrigger)
                {
                    continue;
                }

                Vector3 targetPoint = targetCollider.ClosestPoint(origin);
                Vector3 toTarget = targetPoint - origin;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude <= 0.0001f)
                {
                    return true;
                }

                float distance = toTarget.magnitude;
                float angle = Vector3.Angle(aimDirection, toTarget / distance);
                if (distance <= reach && angle <= halfAngle)
                {
                    return true;
                }
            }

            Vector3 fallbackDirection = targetComponent.transform.position - origin;
            fallbackDirection.y = 0f;
            if (fallbackDirection.sqrMagnitude <= 0.0001f)
            {
                return true;
            }

            float fallbackDistance = fallbackDirection.magnitude;
            return fallbackDistance <= reach
                   && Vector3.Angle(aimDirection, fallbackDirection / fallbackDistance) <= halfAngle;
        }

        #endregion

        #region Candidate Evaluation

        private static void EvaluateLootBoxPoints(
            Transform actorTransform,
            float minDistance,
            float searchRadius,
            Vector3 previousPoint,
            bool hasPreviousPoint,
            float previousAvoidRadius,
            ref Vector3 selectedPoint,
            ref float bestScore,
            ref bool found,
            OxygenDepletionManager oxygenDepletionManager)
        {
            LootBox[] lootBoxes = Object.FindObjectsByType<LootBox>(FindObjectsSortMode.None);
            for (int i = 0; i < lootBoxes.Length; i++)
            {
                LootBox lootBox = lootBoxes[i];
                if (lootBox == null || !lootBox.IsAlive)
                {
                    continue;
                }

                EvaluateExplorationCandidate(
                    actorTransform,
                    lootBox.transform.position,
                    minDistance,
                    searchRadius,
                    previousPoint,
                    hasPreviousPoint,
                    previousAvoidRadius,
                    ref selectedPoint,
                    ref bestScore,
                    ref found,
                    oxygenDepletionManager);
            }
        }

        private static bool HasLootBoxCandidate(
            Transform actorTransform,
            LootBox[] lootBoxes,
            float searchRadiusSqr,
            OxygenDepletionManager oxygenDepletionManager,
            bool excludeConsumableNamedBox)
        {
            for (int i = 0; i < lootBoxes.Length; i++)
            {
                LootBox lootBox = lootBoxes[i];
                if (lootBox == null || !lootBox.IsAlive)
                {
                    continue;
                }

                if (excludeConsumableNamedBox && IsConsumableNamedObject(lootBox.gameObject))
                {
                    continue;
                }

                Vector3 lootBoxPosition = lootBox.transform.position;
                if (IsRestrictedObjectivePosition(oxygenDepletionManager, lootBoxPosition))
                {
                    continue;
                }

                float directDistanceSqr = (lootBoxPosition - actorTransform.position).sqrMagnitude;
                if (directDistanceSqr > searchRadiusSqr)
                {
                    continue;
                }

                if (TryGetNavMeshPathDistance(actorTransform.position, lootBoxPosition, out _))
                {
                    return true;
                }
            }

            return false;
        }

        private static void EvaluateSpawnPoints(
            Transform actorTransform,
            float minDistance,
            float searchRadius,
            Vector3 previousPoint,
            bool hasPreviousPoint,
            float previousAvoidRadius,
            ref Vector3 selectedPoint,
            ref float bestScore,
            ref bool found,
            OxygenDepletionManager oxygenDepletionManager)
        {
            LootBoxSpawnPoint[] spawnPoints = Object.FindObjectsByType<LootBoxSpawnPoint>(FindObjectsSortMode.None);
            for (int i = 0; i < spawnPoints.Length; i++)
            {
                LootBoxSpawnPoint spawnPoint = spawnPoints[i];
                if (spawnPoint == null || !spawnPoint.IsEnabled)
                {
                    continue;
                }

                EvaluateExplorationCandidate(
                    actorTransform,
                    spawnPoint.transform.position,
                    minDistance,
                    searchRadius,
                    previousPoint,
                    hasPreviousPoint,
                    previousAvoidRadius,
                    ref selectedPoint,
                    ref bestScore,
                    ref found,
                    oxygenDepletionManager);
            }
        }

        private static void EvaluateRandomNavMeshPoints(
            Transform actorTransform,
            float minDistance,
            float searchRadius,
            Vector3 previousPoint,
            bool hasPreviousPoint,
            float previousAvoidRadius,
            ref Vector3 selectedPoint,
            ref float bestScore,
            ref bool found,
            OxygenDepletionManager oxygenDepletionManager)
        {
            for (int i = 0; i < RANDOM_NAVMESH_SAMPLE_COUNT; i++)
            {
                Vector2 randomCircle = Random.insideUnitCircle.normalized * Random.Range(minDistance, searchRadius);
                Vector3 candidate = actorTransform.position + new Vector3(randomCircle.x, 0f, randomCircle.y);
                EvaluateExplorationCandidate(
                    actorTransform,
                    candidate,
                    minDistance,
                    searchRadius,
                    previousPoint,
                    hasPreviousPoint,
                    previousAvoidRadius,
                    ref selectedPoint,
                    ref bestScore,
                    ref found,
                    oxygenDepletionManager);
            }
        }

        private static void EvaluateExplorationCandidate(
            Transform actorTransform,
            Vector3 candidate,
            float minDistance,
            float searchRadius,
            Vector3 previousPoint,
            bool hasPreviousPoint,
            float previousAvoidRadius,
            ref Vector3 selectedPoint,
            ref float bestScore,
            ref bool found,
            OxygenDepletionManager oxygenDepletionManager)
        {
            float directDistance = Vector3.Distance(actorTransform.position, candidate);
            if (directDistance < minDistance || directDistance > searchRadius)
            {
                return;
            }

            if (hasPreviousPoint && Vector3.Distance(previousPoint, candidate) < previousAvoidRadius)
            {
                return;
            }

            if (!TrySampleNavMesh(candidate, out Vector3 sampledPoint)
                || !TryGetNavMeshPathDistance(actorTransform.position, sampledPoint, out float pathDistance))
            {
                return;
            }

            if (IsRestrictedObjectivePosition(oxygenDepletionManager, sampledPoint))
            {
                return;
            }

            float score = pathDistance + Random.Range(0f, 2f);
            if (score <= bestScore)
            {
                return;
            }

            bestScore = score;
            selectedPoint = sampledPoint;
            found = true;
        }

        #endregion

        #region Item Utility Helpers

        private static bool IsUsefulConsumable(NetworkedItem item, PlayerCombat combat, NetworkedWeapon weapon)
        {
            if (item == null || !item.IsDropped.Value || item.OwnerConnection.Value != null || item.OwnerObjectId.Value != 0)
            {
                return false;
            }

            return GetConsumableData(item) != null && GetConsumableUtility(item, combat, weapon) > 0f;
        }

        private static bool IsUsefulWorldItem(
            NetworkedItem item,
            PlayerInventory inventory,
            PlayerCombat combat,
            NetworkedWeapon weapon,
            int ignoredWeaponObjectId = 0,
            bool includeWeaponItems = true)
        {
            return IsUsefulConsumable(item, combat, weapon)
                   || (includeWeaponItems && IsUsefulWeaponItem(item, inventory, weapon, ignoredWeaponObjectId))
                   || IsUsefulArmorItem(item, inventory);
        }

        private static bool IsUsefulWeaponItem(
            NetworkedItem item,
            PlayerInventory inventory,
            NetworkedWeapon weapon,
            int ignoredWeaponObjectId = 0)
        {
            if (item == null || !item.IsDropped.Value || item.OwnerConnection.Value != null || item.OwnerObjectId.Value != 0)
            {
                return false;
            }

            if (ignoredWeaponObjectId != 0
                && item.NetworkObject != null
                && item.NetworkObject.ObjectId == ignoredWeaponObjectId)
            {
                return false;
            }

            WeaponData candidateWeapon = GetWeaponData(item);
            if (candidateWeapon == null)
            {
                return false;
            }

            if (IsFullyDepletedGunItem(item, candidateWeapon))
            {
                // 탄약이 완전히 빈 총을 다시 줍게 두면 Stage02F에서
                // "빈 총 드랍 → 즉시 재줍기 → 다시 드랍" 루프가 발생합니다.
                return false;
            }

            if (NeedsWeapon(inventory))
            {
                return true;
            }

            if (CurrentWeaponNeedsReplacement(weapon))
            {
                return true;
            }

            WeaponData currentWeapon = ResolveCurrentWeaponData(inventory, weapon);
            return IsWeaponUpgrade(candidateWeapon, currentWeapon);
        }

        private static bool IsFullyDepletedGunItem(NetworkedItem item, WeaponData candidateWeapon)
        {
            return item != null
                   && candidateWeapon is GunData
                   && item.CurrentAmmo.Value <= 0
                   && item.TotalAmmo.Value <= 0;
        }

        private static bool IsUsefulArmorItem(NetworkedItem item, PlayerInventory inventory)
        {
            if (item == null || !item.IsDropped.Value || item.OwnerConnection.Value != null || item.OwnerObjectId.Value != 0)
            {
                return false;
            }

            ArmorItemData candidateArmor = GetArmorData(item);
            if (candidateArmor == null)
            {
                return false;
            }

            ArmorItemData currentArmor = ResolveCurrentArmorData(inventory);
            return IsArmorUpgrade(candidateArmor, currentArmor);
        }

        private static float GetConsumableUtility(NetworkedItem item, PlayerCombat combat, NetworkedWeapon weapon)
        {
            ConsumableItemData consumableData = GetConsumableData(item);
            if (consumableData == null)
            {
                return 0f;
            }

            if (consumableData.ConsumableType == ConsumableType.Health)
            {
                return combat != null ? 1f - GetHealth01(combat) : 0f;
            }

            if (consumableData.ConsumableType == ConsumableType.Ammo)
            {
                return GetAmmoNeed01(weapon);
            }

            return 0f;
        }

        private static ConsumableItemData GetConsumableData(NetworkedItem item)
        {
            if (item == null)
            {
                return null;
            }

            if (item.GetItemData() is ConsumableItemData consumableData)
            {
                return consumableData;
            }

            return ItemDatabase.GetItem(item.ItemID.Value) as ConsumableItemData;
        }

        private static WeaponData GetWeaponData(NetworkedItem item)
        {
            if (item == null)
            {
                return null;
            }

            if (item.GetItemData() is WeaponData weaponData)
            {
                return weaponData;
            }

            return ItemDatabase.GetItem(item.ItemID.Value) as WeaponData;
        }

        private static ArmorItemData GetArmorData(NetworkedItem item)
        {
            if (item == null)
            {
                return null;
            }

            if (item.GetItemData() is ArmorItemData armorData)
            {
                return armorData;
            }

            return ItemDatabase.GetItem(item.ItemID.Value) as ArmorItemData;
        }

        private static bool IsVisibleDroppedItem(Transform actorTransform, VisionSource visionSource, NetworkedItem item)
        {
            if (item == null)
            {
                return false;
            }

            Vector3 itemPoint = GetAimPoint(item);
            if (visionSource != null && visionSource.IsActive)
            {
                int teamMask = VisionTeamUtility.NormalizeTeamMask(visionSource.RevealedTeamMask);
                return VisionServerValidator.CanSourceSeePoint(visionSource, itemPoint, teamMask);
            }

            if (actorTransform == null)
            {
                return false;
            }

            Vector3 origin = actorTransform.position + Vector3.up * 0.9f;
            return HasCombatLineOfSight(origin, itemPoint);
        }

        private static bool IsVisibleCombatTarget(Transform actorTransform, VisionSource visionSource, Component target)
        {
            if (target == null)
            {
                return false;
            }

            Vector3 targetPoint = GetAimPoint(target);
            if (visionSource != null && visionSource.IsActive)
            {
                int teamMask = VisionTeamUtility.NormalizeTeamMask(visionSource.RevealedTeamMask);
                return VisionServerValidator.CanSourceSeePoint(visionSource, targetPoint, teamMask);
            }

            if (actorTransform == null)
            {
                return false;
            }

            Vector3 origin = actorTransform.position + Vector3.up * 0.9f;
            return HasCombatLineOfSight(origin, targetPoint);
        }

        private static WeaponData ResolveCurrentWeaponData(PlayerInventory inventory, NetworkedWeapon weapon)
        {
            NetworkedItem equippedWeaponItem = inventory != null ? inventory.GetEquippedItem(ItemType.Weapon) : null;
            if (equippedWeaponItem != null && equippedWeaponItem.GetItemData() is WeaponData equippedWeaponData)
            {
                return equippedWeaponData;
            }

            return weapon != null ? weapon.CurrentWeaponData : null;
        }

        private static ArmorItemData ResolveCurrentArmorData(PlayerInventory inventory)
        {
            NetworkedItem equippedArmorItem = inventory != null ? inventory.GetEquippedItem(ItemType.Armor) : null;
            if (equippedArmorItem != null && equippedArmorItem.GetItemData() is ArmorItemData equippedArmorData)
            {
                return equippedArmorData;
            }

            return null;
        }

        /// <summary>
        /// 후보 무기가 현재 무기보다 명확히 좋은지 반환합니다.
        /// </summary>
        public static bool IsWeaponUpgrade(WeaponData candidateWeapon, WeaponData currentWeapon)
        {
            if (candidateWeapon == null)
            {
                return false;
            }

            if (currentWeapon == null)
            {
                return true;
            }

            return GetWeaponUtility(candidateWeapon) > GetWeaponUtility(currentWeapon) + WEAPON_UPGRADE_SCORE_MARGIN;
        }

        /// <summary>
        /// 후보 방어구가 현재 방어구보다 명확히 좋은지 반환합니다.
        /// </summary>
        public static bool IsArmorUpgrade(ArmorItemData candidateArmor, ArmorItemData currentArmor)
        {
            if (candidateArmor == null)
            {
                return false;
            }

            if (currentArmor == null)
            {
                return true;
            }

            return candidateArmor.Defense > currentArmor.Defense + ARMOR_UPGRADE_DEFENSE_MARGIN;
        }

        private static bool CurrentWeaponNeedsReplacement(NetworkedWeapon weapon)
        {
            return weapon != null
                   && !weapon.IsInfiniteAmmoEnabled
                   && weapon.CurrentWeaponData is GunData
                   && weapon.CurrentAmmo.Value <= 0
                   && weapon.TotalAmmo.Value <= 0;
        }

        private static bool IsRestrictedObjectivePosition(OxygenDepletionManager oxygenDepletionManager, Vector3 position)
        {
            return oxygenDepletionManager != null
                   && oxygenDepletionManager.HasRuntimeZoneData()
                   && (oxygenDepletionManager.IsWorldPositionDepleted(position)
                       || oxygenDepletionManager.IsWorldPositionWarning(position));
        }

        private static float GetWeaponItemUtility(NetworkedItem item)
        {
            WeaponData weaponData = GetWeaponData(item);
            if (weaponData == null)
            {
                return 0f;
            }

            return GetWeaponUtility(weaponData);
        }

        private static float GetArmorItemUtility(NetworkedItem item)
        {
            ArmorItemData armorData = GetArmorData(item);
            if (armorData == null)
            {
                return 0f;
            }

            return GetArmorUtility(armorData);
        }

        private static float GetWeaponUtility(WeaponData weaponData)
        {
            if (weaponData == null)
            {
                return 0f;
            }

            float rangeScore = Mathf.Clamp01(weaponData.Range / 20f);
            float damageScore = Mathf.Clamp01(weaponData.TotalDamage / 60f);
            float delayScore = 1f / Mathf.Max(weaponData.AttackDelay, 0.1f);
            float normalizedDelayScore = Mathf.Clamp01(delayScore / 5f);
            float rangedBonus = weaponData is GunData ? 0.25f : 0f;
            float skillBonus = weaponData is MeleeWeaponData meleeWeaponData && meleeWeaponData.HasSkill ? 0.15f : 0f;
            return 1f + rangeScore + damageScore + normalizedDelayScore + rangedBonus + skillBonus;
        }

        private static float GetArmorUtility(ArmorItemData armorData)
        {
            if (armorData == null)
            {
                return 0f;
            }

            return 1f + Mathf.Clamp01(armorData.Defense / 100f);
        }

        private static float GetHealth01(PlayerCombat combat)
        {
            return combat == null ? 0f : Mathf.Clamp01(combat.HP.Value / Mathf.Max(combat.MaxHP, 0.01f));
        }

        private static float GetAmmoNeed01(NetworkedWeapon weapon)
        {
            if (weapon == null || weapon.IsInfiniteAmmoEnabled || weapon.CurrentWeaponData is not GunData gunData)
            {
                return 0f;
            }

            float totalAmmo01 = Mathf.Clamp01((float)weapon.TotalAmmo.Value / Mathf.Max(gunData.MaxAmmo, 1));
            return 1f - totalAmmo01;
        }

        #endregion

        #region NavMesh Helpers

        private static bool TryGetNavMeshPathDistance(Vector3 start, Vector3 end, out float pathDistance)
        {
            pathDistance = 0f;
            if (!TrySampleNavMesh(start, out Vector3 sampledStart) || !TrySampleNavMesh(end, out Vector3 sampledEnd))
            {
                return false;
            }

            NavMeshPath path = new();
            if (!NavMesh.CalculatePath(sampledStart, sampledEnd, NavMesh.AllAreas, path)
                || path.status != NavMeshPathStatus.PathComplete)
            {
                return false;
            }

            if (BotGameplayTrainingRuntimeOptions.UseSafeNavMeshStraightLineFallback)
            {
                pathDistance = Vector3.Distance(sampledStart, sampledEnd);
                return true;
            }

            Vector3[] corners = path.corners;
            if (corners.Length <= 1)
            {
                pathDistance = Vector3.Distance(sampledStart, sampledEnd);
                return true;
            }

            for (int i = 1; i < corners.Length; i++)
            {
                pathDistance += Vector3.Distance(corners[i - 1], corners[i]);
            }

            return true;
        }

        private static bool TrySampleNavMesh(Vector3 position, out Vector3 sampledPosition)
        {
            if (NavMesh.SamplePosition(position, out NavMeshHit hit, DEFAULT_NAVMESH_SAMPLE_DISTANCE, NavMesh.AllAreas))
            {
                sampledPosition = hit.position;
                return true;
            }

            sampledPosition = Vector3.zero;
            return false;
        }

        private static bool IsConsumableNamedObject(GameObject gameObject)
        {
            if (gameObject == null)
            {
                return false;
            }

            string objectName = gameObject.name;
            return objectName.Contains("Consumable") || objectName.Contains("Health") || objectName.Contains("Ammo");
        }

        #endregion
    }

    /// <summary>
    /// headless 학습 런타임에서 Unity NavMeshPath corner 계산 네이티브 크래시를 회피하기 위한 옵션을 제공합니다.
    /// </summary>
    internal static class BotGameplayTrainingRuntimeOptions
    {
        #region Constants

        private const string SAFE_NAVMESH_ENVIRONMENT_KEY = "PV_BOTGAMEPLAY_SAFE_NAVMESH";

        #endregion

        #region Properties

        /// <summary>
        /// NavMeshPath.corners 접근 대신 직선 거리/방향 근사값을 사용해야 하는지 반환합니다.
        /// </summary>
        public static bool UseSafeNavMeshStraightLineFallback { get; } = ReadBooleanEnvironment(SAFE_NAVMESH_ENVIRONMENT_KEY);

        /// <summary>
        /// headless 학습에서 네이티브 크래시 가능성이 있는 비필수 시각 초기화를 우회해야 하는지 반환합니다.
        /// </summary>
        public static bool UseHeadlessTrainingSafetyFallback => UseSafeNavMeshStraightLineFallback;

        #endregion

        #region Helper Methods

        private static bool ReadBooleanEnvironment(string key)
        {
            string value = System.Environment.GetEnvironmentVariable(key);
            return value == "1"
                   || string.Equals(value, "true", System.StringComparison.OrdinalIgnoreCase)
                   || string.Equals(value, "yes", System.StringComparison.OrdinalIgnoreCase)
                   || string.Equals(value, "on", System.StringComparison.OrdinalIgnoreCase);
        }

        #endregion
    }
}
