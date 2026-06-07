using UnityEngine;

/// <summary>
/// 설치형 사용 아이템 배치 위치를 계산합니다.
/// </summary>
public static class DeployablePlacementUtility
{
    #region Constants

    private const float GROUND_RAYCAST_HEIGHT = 5f;
    private const float GROUND_RAYCAST_DISTANCE = 16f;
    private const float BLOCK_CHECK_HEIGHT = 0.35f;
    private const float BLOCK_SPHERE_RADIUS = 0.25f;
    private const float DEFAULT_WALL_PREVIEW_HEIGHT_OFFSET = 2.05f;
    private const float MAX_WALL_NORMAL_Y = 0.35f;
    private const float FALLBACK_ROOT_CLEARANCE = 0.25f;

    #endregion

    #region Public Methods

    public static bool TryResolvePlacement(
        Transform owner,
        AimVisualizer aimVisualizer,
        Vector3 aimDirection,
        float forwardDistance,
        LayerMask blockLayers,
        LayerMask groundLayers,
        out Vector3 placementPosition,
        out Vector3 placementNormal)
    {
        return TryGetPlacementPreview(
            owner,
            aimVisualizer,
            aimDirection,
            forwardDistance,
            blockLayers,
            groundLayers,
            out placementPosition,
            out placementNormal,
            out _);
    }

    public static bool TryGetPlacementPreview(
        Transform owner,
        AimVisualizer aimVisualizer,
        Vector3 aimDirection,
        float forwardDistance,
        LayerMask blockLayers,
        LayerMask groundLayers,
        out Vector3 previewPosition,
        out Vector3 previewNormal,
        out bool isBlocked)
    {
        previewPosition = owner != null ? owner.position : Vector3.zero;
        previewNormal = Vector3.up;
        isBlocked = true;

        if (owner == null)
        {
            return false;
        }

        Vector3 resolvedDirection = ResolveFlatDirection(owner, aimDirection);
        Vector3 desiredCenter = owner.position + resolvedDirection * Mathf.Max(forwardDistance, 0.1f);

        bool hasGround = TryProjectToGround(desiredCenter, groundLayers, out previewPosition, out previewNormal);
        if (!hasGround)
        {
            previewPosition = desiredCenter;
            previewNormal = Vector3.up;
            return false;
        }

        Vector3 blockOrigin = aimVisualizer != null
            ? aimVisualizer.GetBallisticOrigin()
            : owner.position + Vector3.up * BLOCK_CHECK_HEIGHT;
        Vector3 blockDirection = previewPosition - blockOrigin;
        float blockDistance = blockDirection.magnitude;

        if (blockDistance <= 0.01f)
        {
            isBlocked = false;
            return true;
        }

        blockDirection /= blockDistance;
        bool blockedByForwardObstacle = Physics.SphereCast(
            blockOrigin,
            BLOCK_SPHERE_RADIUS,
            blockDirection,
            out _,
            blockDistance,
            blockLayers,
            QueryTriggerInteraction.Ignore);
        bool blockedAtPlacement = Physics.CheckSphere(
            previewPosition + Vector3.up * BLOCK_CHECK_HEIGHT,
            BLOCK_SPHERE_RADIUS,
            blockLayers,
            QueryTriggerInteraction.Ignore);

        isBlocked = blockedByForwardObstacle || blockedAtPlacement;
        return !isBlocked;
    }

    public static bool TryResolveWallAttachment(
        Transform owner,
        AimVisualizer aimVisualizer,
        Vector3 aimDirection,
        float attachDistance,
        LayerMask attachLayers,
        float attachOffset,
        float attachHeight,
        GameObject attachmentPrefab,
        string attachPointName,
        out Vector3 attachmentPosition,
        out Quaternion attachmentRotation,
        out Vector3 attachmentForward)
    {
        return TryGetWallAttachmentPreview(
            owner,
            aimVisualizer,
            aimDirection,
            attachDistance,
            attachLayers,
            attachOffset,
            attachHeight,
            attachmentPrefab,
            attachPointName,
            out attachmentPosition,
            out attachmentRotation,
            out attachmentForward,
            out _);
    }

    public static bool TryGetWallAttachmentPreview(
        Transform owner,
        AimVisualizer aimVisualizer,
        Vector3 aimDirection,
        float attachDistance,
        LayerMask attachLayers,
        float attachOffset,
        float attachHeight,
        GameObject attachmentPrefab,
        string attachPointName,
        out Vector3 previewPosition,
        out Quaternion previewRotation,
        out Vector3 previewForward,
        out bool hasWallHit)
    {
        previewForward = ResolveFlatDirection(owner, aimDirection);
        previewRotation = Quaternion.LookRotation(previewForward, Vector3.up);
        float resolvedAttachHeight = attachHeight > 0.01f ? attachHeight : DEFAULT_WALL_PREVIEW_HEIGHT_OFFSET;
        previewPosition = owner != null
            ? owner.position + Vector3.up * resolvedAttachHeight + previewForward * Mathf.Max(attachDistance, 0.1f)
            : Vector3.zero;
        hasWallHit = false;

        if (owner == null)
        {
            return false;
        }

        Vector3 rayOrigin = owner.position + Vector3.up * resolvedAttachHeight;

        float maxDistance = Mathf.Max(attachDistance, 0.1f);

        if (!Physics.Raycast(
                rayOrigin,
                previewForward,
                out RaycastHit hit,
                maxDistance,
                attachLayers,
                QueryTriggerInteraction.Ignore))
        {
            return false;
        }

        hasWallHit = true;
        Vector3 flatNormal = new(hit.normal.x, 0f, hit.normal.z);
        if (flatNormal.sqrMagnitude <= 0.0001f || Mathf.Abs(hit.normal.y) > MAX_WALL_NORMAL_Y)
        {
            previewPosition = hit.point;
            return false;
        }

        previewForward = flatNormal.normalized;
        ResolveAttachmentRootPose(
            hit.point + previewForward * Mathf.Max(attachOffset, 0f),
            previewForward,
            attachmentPrefab,
            attachPointName,
            out previewPosition,
            out previewRotation);
        return true;
    }

    /// <summary>
    /// 프리팹 렌더러들의 루트 기준 로컬 Bounds를 계산합니다.
    /// </summary>
    public static bool TryGetPrefabLocalRenderBounds(GameObject prefab, out Bounds localBounds)
    {
        localBounds = default;
        if (prefab == null)
        {
            return false;
        }

        Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
        if (renderers == null || renderers.Length == 0)
        {
            return false;
        }

        Matrix4x4 worldToRootLocal = prefab.transform.worldToLocalMatrix;
        bool hasBounds = false;
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer targetRenderer = renderers[i];
            if (targetRenderer == null)
            {
                continue;
            }

            EncapsulateWorldBoundsAsRootLocal(targetRenderer.bounds, worldToRootLocal, ref localBounds, ref hasBounds);
        }

        return hasBounds;
    }

    #endregion

    #region Private Methods

    private static Vector3 ResolveFlatDirection(Transform owner, Vector3 aimDirection)
    {
        Vector3 flatDirection = new Vector3(aimDirection.x, 0f, aimDirection.z);
        if (flatDirection.sqrMagnitude <= 0.0001f)
        {
            Vector3 ownerForward = owner != null ? owner.forward : Vector3.forward;
            flatDirection = new Vector3(ownerForward.x, 0f, ownerForward.z);
        }

        return flatDirection.sqrMagnitude > 0.0001f
            ? flatDirection.normalized
            : Vector3.forward;
    }

    private static bool TryProjectToGround(
        Vector3 sourcePosition,
        LayerMask groundLayers,
        out Vector3 projectedPosition,
        out Vector3 projectedNormal)
    {
        Vector3 rayOrigin = sourcePosition + Vector3.up * GROUND_RAYCAST_HEIGHT;
        if (Physics.Raycast(
                rayOrigin,
                Vector3.down,
                out RaycastHit hit,
                GROUND_RAYCAST_DISTANCE,
                groundLayers,
                QueryTriggerInteraction.Ignore))
        {
            projectedPosition = hit.point;
            projectedNormal = hit.normal;
            return true;
        }

        projectedPosition = sourcePosition;
        projectedNormal = Vector3.up;
        return false;
    }

    private static void ResolveAttachmentRootPose(
        Vector3 attachmentPointPosition,
        Vector3 wallForward,
        GameObject attachmentPrefab,
        string attachPointName,
        out Vector3 rootPosition,
        out Quaternion rootRotation)
    {
        Quaternion desiredAttachRotation = Quaternion.LookRotation(wallForward, Vector3.up);

        if (!TryGetPrefabRelativeAttachPoint(
                attachmentPrefab,
                attachPointName,
                out Vector3 localAttachPosition,
                out Quaternion localAttachRotation))
        {
            rootPosition = attachmentPointPosition + wallForward * FALLBACK_ROOT_CLEARANCE;
            rootRotation = desiredAttachRotation;
            return;
        }

        rootRotation = desiredAttachRotation * Quaternion.Inverse(localAttachRotation);
        rootPosition = attachmentPointPosition - (rootRotation * localAttachPosition);
    }

    private static bool TryGetPrefabRelativeAttachPoint(
        GameObject attachmentPrefab,
        string attachPointName,
        out Vector3 localAttachPosition,
        out Quaternion localAttachRotation)
    {
        localAttachPosition = Vector3.zero;
        localAttachRotation = Quaternion.identity;

        if (attachmentPrefab == null)
        {
            return false;
        }

        Transform prefabRoot = attachmentPrefab.transform;
        Transform attachPoint = FindChildByName(prefabRoot, attachPointName);
        if (attachPoint == null || attachPoint == prefabRoot)
        {
            return false;
        }

        localAttachPosition = prefabRoot.InverseTransformPoint(attachPoint.position);
        localAttachRotation = Quaternion.Inverse(prefabRoot.rotation) * attachPoint.rotation;
        return true;
    }

    private static Transform FindChildByName(Transform root, string childName)
    {
        if (root == null || string.IsNullOrWhiteSpace(childName))
        {
            return null;
        }

        Transform[] children = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            Transform child = children[i];
            if (child != null && string.Equals(child.name, childName, System.StringComparison.OrdinalIgnoreCase))
            {
                return child;
            }
        }

        return null;
    }

    private static void EncapsulateWorldBoundsAsRootLocal(
        Bounds worldBounds,
        Matrix4x4 worldToRootLocal,
        ref Bounds localBounds,
        ref bool hasBounds)
    {
        Vector3 min = worldBounds.min;
        Vector3 max = worldBounds.max;

        EncapsulatePoint(worldToRootLocal.MultiplyPoint3x4(new Vector3(min.x, min.y, min.z)), ref localBounds, ref hasBounds);
        EncapsulatePoint(worldToRootLocal.MultiplyPoint3x4(new Vector3(min.x, min.y, max.z)), ref localBounds, ref hasBounds);
        EncapsulatePoint(worldToRootLocal.MultiplyPoint3x4(new Vector3(min.x, max.y, min.z)), ref localBounds, ref hasBounds);
        EncapsulatePoint(worldToRootLocal.MultiplyPoint3x4(new Vector3(min.x, max.y, max.z)), ref localBounds, ref hasBounds);
        EncapsulatePoint(worldToRootLocal.MultiplyPoint3x4(new Vector3(max.x, min.y, min.z)), ref localBounds, ref hasBounds);
        EncapsulatePoint(worldToRootLocal.MultiplyPoint3x4(new Vector3(max.x, min.y, max.z)), ref localBounds, ref hasBounds);
        EncapsulatePoint(worldToRootLocal.MultiplyPoint3x4(new Vector3(max.x, max.y, min.z)), ref localBounds, ref hasBounds);
        EncapsulatePoint(worldToRootLocal.MultiplyPoint3x4(new Vector3(max.x, max.y, max.z)), ref localBounds, ref hasBounds);
    }

    private static void EncapsulatePoint(Vector3 point, ref Bounds bounds, ref bool hasBounds)
    {
        if (!hasBounds)
        {
            bounds = new Bounds(point, Vector3.zero);
            hasBounds = true;
            return;
        }

        bounds.Encapsulate(point);
    }

    #endregion
}
