using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 보안 카메라의 클라이언트 표시, 로컬 시야원, FOV 오버레이 메시를 관리합니다.
/// 서버 판정체는 SecurityCameraDeployable이 담당합니다.
/// </summary>
public class SecurityCameraClientView : MonoBehaviour
{
    #region Constants

    private const int FOV_RAY_COUNT = 72;
    private const float FOV_UPDATE_INTERVAL = 0.08f;
    private const float FOV_EDGE_SOFTNESS = 2.6f;
    private const float UNBLOCKED_DISTANCE_EPSILON = 0.05f;
    private const float SOFT_EDGE_OUTER_EXTENSION_MULTIPLIER = 0.75f;
    private const float MAX_SOFT_EDGE_DISTANCE_RATIO = 0.45f;
    private const float VISION_SAMPLE_HEIGHT = 0.9f;
    private const float VISION_INTEREST_PADDING = 3f;
    private const float FOV_VISUAL_HEIGHT = 2.5f;
    private const float EDGE_REFINEMENT_DISTANCE_THRESHOLD = 1.0f;
    private const int EDGE_REFINEMENT_ITERATIONS = 3;

    #endregion

    #region Static Fields

    private static readonly Dictionary<int, SecurityCameraClientView> s_views = new();
    private static Material s_bodyMaterial;
    private static Material s_lensMaterial;

    #endregion

    #region Private Fields

    private readonly FOVCalculator _calculator = new();
    private readonly float[] _rayMaxDistances = new float[FOV_RAY_COUNT + 1];
    private Mesh _fovMesh;
    private Vector3[] _fovVertices;
    private Vector2[] _fovUvs;
    private int[] _fovTriangles;
    private Transform _visionAnchor;
    private VisionSource _visionSource;
    private VisionTarget _visionTarget;
    private string _itemId;
    private int _cameraId;
    private int _revealedTeamMask = VisionTeamUtility.DefaultTeamMask;
    private float _visionRange;
    private float _visionAngle;
    private Vector3 _visionForward = Vector3.forward;
    private LayerMask _obstacleLayers;
    private float _nextFovUpdateTime;
    private bool _usesLocalTeamVision;
    private Vector3 _lastFovOrigin;
    private Vector3 _lastFovForward = Vector3.forward;
    private float _lastFovRange;
    private float _lastFovAngle;
    private int _lastObstacleLayerMask;
    private bool _isFovMeshDirty = true;

    #endregion

    #region Static API

    /// <summary>
    /// 보안 카메라 클라이언트 뷰를 생성하거나 갱신합니다.
    /// </summary>
    public static void SpawnOrUpdate(
        string itemId,
        int cameraId,
        Vector3 position,
        Quaternion rotation,
        Vector3 forward,
        int ownerClientId,
        int revealedTeamMask,
        float visionRange,
        float visionAngle,
        int obstacleLayerMask)
    {
        if (cameraId == 0)
        {
            return;
        }

        if (!s_views.TryGetValue(cameraId, out SecurityCameraClientView view) || view == null)
        {
            GameObject viewObject = new($"SecurityCameraClientView_{cameraId}");
            view = viewObject.AddComponent<SecurityCameraClientView>();
            s_views[cameraId] = view;
        }

        view.Initialize(itemId, cameraId, position, rotation, forward, ownerClientId, revealedTeamMask, visionRange, visionAngle, obstacleLayerMask);
    }

    /// <summary>
    /// 보안 카메라 클라이언트 뷰를 제거합니다.
    /// </summary>
    public static void Despawn(int cameraId)
    {
        if (!s_views.TryGetValue(cameraId, out SecurityCameraClientView view) || view == null)
        {
            s_views.Remove(cameraId);
            return;
        }

        s_views.Remove(cameraId);
        Destroy(view.gameObject);
    }

    #endregion

    #region Unity Lifecycle

    private void LateUpdate()
    {
        bool shouldUseLocalTeamVision = IsRelevantForLocalTeam();
        if (shouldUseLocalTeamVision != _usesLocalTeamVision)
        {
            ConfigureVision();
        }

        if (!_usesLocalTeamVision)
        {
            return;
        }

        if (Time.unscaledTime < _nextFovUpdateTime)
        {
            return;
        }

        _nextFovUpdateTime = Time.unscaledTime + FOV_UPDATE_INTERVAL;
        UpdateFovMesh();
    }

    private void OnDestroy()
    {
        if (_cameraId != 0 && s_views.TryGetValue(_cameraId, out SecurityCameraClientView view) && view == this)
        {
            s_views.Remove(_cameraId);
        }

        FOVRenderData.RemoveAdditionalFOVMesh(this);

        if (_fovMesh != null)
        {
            Destroy(_fovMesh);
            _fovMesh = null;
        }
    }

    #endregion

    #region Initialization

    private void Initialize(
        string itemId,
        int cameraId,
        Vector3 position,
        Quaternion rotation,
        Vector3 forward,
        int ownerClientId,
        int revealedTeamMask,
        float visionRange,
        float visionAngle,
        int obstacleLayerMask)
    {
        float resolvedRange = Mathf.Max(visionRange, 1f);
        float resolvedAngle = Mathf.Clamp(visionAngle, 15f, 120f);
        Vector3 resolvedForward = ResolveFlatForward(forward, rotation);
        LayerMask resolvedObstacleLayers = obstacleLayerMask != 0
            ? obstacleLayerMask
            : LayerMask.GetMask("Wall", "LootBox", "MapObject");
        bool valuesChanged = _cameraId != cameraId ||
                             (transform.position - position).sqrMagnitude > 0.0009f ||
                             Quaternion.Angle(transform.rotation, rotation) > 0.5f ||
                             !Mathf.Approximately(_visionRange, resolvedRange) ||
                             !Mathf.Approximately(_visionAngle, resolvedAngle) ||
                             Vector3.Angle(_visionForward, resolvedForward) > 0.5f ||
                             _obstacleLayers.value != resolvedObstacleLayers.value;

        _itemId = itemId;
        _cameraId = cameraId;
        _ = ownerClientId;
        _revealedTeamMask = VisionTeamUtility.NormalizeTeamMask(revealedTeamMask);
        _visionRange = resolvedRange;
        _visionAngle = resolvedAngle;
        _visionForward = resolvedForward;
        _obstacleLayers = resolvedObstacleLayers;
        _isFovMeshDirty |= valuesChanged;

        transform.SetPositionAndRotation(position, rotation);
        EnsureVisualModel();
        ConfigureVision();
        UpdateFovMesh();
    }

    private void EnsureVisualModel()
    {
        if (transform.Find("SecurityCameraVisual") == null)
        {
            CreateVisualModel();
        }

        if (!TryGetComponent(out BoxCollider boxCollider))
        {
            boxCollider = gameObject.AddComponent<BoxCollider>();
        }

        boxCollider.isTrigger = true;
        ConfigureCollider(boxCollider);

        FOVRevealAgent.Ensure(gameObject, FOVRevealMode.WholeObjectVisibility);
        _visionTarget = GetComponent<VisionTarget>();
        _visionTarget?.RefreshRenderers();
    }

    private void ConfigureCollider(BoxCollider boxCollider)
    {
        if (boxCollider == null)
        {
            return;
        }

        UsableItemData cameraData = GetSecurityCameraData();
        GameObject visualPrefab = cameraData != null
            ? cameraData.SecurityCamera.GetVisualPrefab(cameraData.ModelPrefab)
            : null;
        if (DeployablePlacementUtility.TryGetPrefabLocalRenderBounds(visualPrefab, out Bounds localBounds))
        {
            Vector3 size = localBounds.size;
            boxCollider.center = localBounds.center;
            boxCollider.size = new Vector3(
                Mathf.Max(size.x, 0.25f),
                Mathf.Max(size.y, 0.25f),
                Mathf.Max(size.z, 0.25f));
            return;
        }

        boxCollider.center = new Vector3(0f, 0f, 0.08f);
        boxCollider.size = new Vector3(0.7f, 0.42f, 0.42f);
    }

    private void CreateVisualModel()
    {
        GameObject visualRoot = new("SecurityCameraVisual");
        visualRoot.transform.SetParent(transform, false);
        visualRoot.transform.localPosition = Vector3.zero;
        visualRoot.transform.localRotation = Quaternion.identity;
        visualRoot.transform.localScale = Vector3.one;

        UsableItemData cameraData = GetSecurityCameraData();
        GameObject visualPrefab = cameraData != null
            ? cameraData.SecurityCamera.GetVisualPrefab(cameraData.ModelPrefab)
            : null;
        if (visualPrefab != null)
        {
            GameObject prefabInstance = Instantiate(visualPrefab, visualRoot.transform);
            prefabInstance.name = visualPrefab.name;
            prefabInstance.transform.localPosition = Vector3.zero;
            prefabInstance.transform.localRotation = Quaternion.identity;
            prefabInstance.transform.localScale = Vector3.one;
            DisableRuntimeComponents(prefabInstance.transform);
            return;
        }

        Material bodyMaterial = GetBodyMaterial();
        Material lensMaterial = GetLensMaterial();

        GameObject bracket = CreatePrimitiveChild(visualRoot.transform, "WallBracket", PrimitiveType.Cube, bodyMaterial);
        bracket.transform.localPosition = new Vector3(0f, 0f, -0.12f);
        bracket.transform.localRotation = Quaternion.identity;
        bracket.transform.localScale = new Vector3(0.62f, 0.34f, 0.08f);

        GameObject body = CreatePrimitiveChild(visualRoot.transform, "CameraBody", PrimitiveType.Cube, bodyMaterial);
        body.transform.localPosition = new Vector3(0f, 0f, 0.08f);
        body.transform.localRotation = Quaternion.identity;
        body.transform.localScale = new Vector3(0.52f, 0.28f, 0.28f);

        GameObject lens = CreatePrimitiveChild(visualRoot.transform, "CameraLens", PrimitiveType.Cylinder, lensMaterial);
        lens.transform.localPosition = new Vector3(0f, 0f, 0.28f);
        lens.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        lens.transform.localScale = new Vector3(0.12f, 0.08f, 0.12f);
    }

    private GameObject CreatePrimitiveChild(Transform parent, string childName, PrimitiveType primitiveType, Material material)
    {
        GameObject child = GameObject.CreatePrimitive(primitiveType);
        child.name = childName;
        child.transform.SetParent(parent, false);

        Collider childCollider = child.GetComponent<Collider>();
        if (childCollider != null)
        {
            Destroy(childCollider);
        }

        MeshRenderer renderer = child.GetComponent<MeshRenderer>();
        if (renderer != null)
        {
            renderer.sharedMaterial = material;
        }

        return child;
    }

    private void ConfigureVision()
    {
        _usesLocalTeamVision = IsRelevantForLocalTeam();

        if (!_usesLocalTeamVision)
        {
            FOVRenderData.RemoveAdditionalFOVMesh(this);
            if (_visionSource != null)
            {
                Destroy(_visionSource);
                _visionSource = null;
            }

            return;
        }

        if (_visionSource == null)
        {
            _visionAnchor = EnsureVisionAnchor();
            _visionSource = _visionAnchor.gameObject.AddComponent<VisionSource>();
        }
        _visionSource.SetRegistrationScope(VisionSourceRegistrationScope.ClientOnly);

        _visionAnchor = EnsureVisionAnchor();
        _visionAnchor.SetPositionAndRotation(GetVisionOriginWorld(), Quaternion.LookRotation(_visionForward, Vector3.up));

        _visionSource.Configure(
            VisionSourceType.SecurityCamera,
            VisionSourceShape.Cone,
            _visionRange,
            _visionAngle,
            _revealedTeamMask,
            _obstacleLayers,
            VISION_SAMPLE_HEIGHT,
            VISION_INTEREST_PADDING,
            _visionForward);
    }

    #endregion

    #region FOV Mesh

    private void UpdateFovMesh()
    {
        if (!_usesLocalTeamVision)
        {
            return;
        }

        if (_fovMesh == null)
        {
            _fovMesh = new Mesh
            {
                name = $"SecurityCameraFOV_{_cameraId}"
            };
            _fovMesh.MarkDynamic();
        }

        _calculator.Initialize(_obstacleLayers);
        _calculator.ConfigureEdgeRefinement(true, EDGE_REFINEMENT_DISTANCE_THRESHOLD, EDGE_REFINEMENT_ITERATIONS);
        Vector3 origin = GetVisionOriginWorld();
        Vector3 forward = _visionForward.sqrMagnitude > 0.0001f ? _visionForward : GetFlatForward();
        if (!ShouldRebuildFovMesh(origin, forward))
        {
            return;
        }

        float[] hitDistances = _calculator.CalculateFanFOV(
            origin,
            forward,
            _visionRange,
            _visionAngle,
            FOV_RAY_COUNT,
            VISION_SAMPLE_HEIGHT,
            _rayMaxDistances);

        BuildFovMesh(hitDistances, forward);

        Vector3 visualOrigin = new(origin.x, FOV_VISUAL_HEIGHT, origin.z);
        FOVRenderData.SetAdditionalFOVMesh(
            this,
            _fovMesh,
            Matrix4x4.TRS(visualOrigin, Quaternion.identity, Vector3.one),
            _visionRange,
            forward,
            _visionAngle);
        MarkFovMeshSnapshot(origin, forward);
    }

    private void BuildFovMesh(float[] hitDistances, Vector3 forward)
    {
        if (hitDistances == null)
        {
            return;
        }

        int sampleCount = Mathf.Min(hitDistances.Length, _rayMaxDistances.Length);
        if (sampleCount < 2)
        {
            return;
        }

        int segmentCount = sampleCount - 1;
        int vertexCount = 1 + (segmentCount + 1) * 2;
        int triangleCount = (segmentCount * 3) + (segmentCount * 6);
        EnsureFovMeshBuffers(vertexCount, triangleCount);

        _fovVertices[0] = Vector3.zero;
        _fovUvs[0] = new Vector2(0f, 0.5f);

        int innerRingStart = 1;
        int outerRingStart = innerRingStart + segmentCount + 1;
        float halfAngle = _visionAngle * 0.5f;
        Vector3 baseForward = ResolveFlatForward(forward, transform.rotation);

        for (int i = 0; i <= segmentCount; i++)
        {
            float currentAngle = Mathf.Lerp(-halfAngle, halfAngle, (float)i / segmentCount);
            Vector3 direction = RotateFlatForward(baseForward, currentAngle);
            float raySoftWidth = GetRaySoftWidth(hitDistances[i]);
            float innerDistance = Mathf.Max(0.1f, hitDistances[i] - raySoftWidth);
            float outerDistance = GetSoftOuterDistance(hitDistances[i], _rayMaxDistances[i], raySoftWidth);

            _fovVertices[innerRingStart + i] = direction * innerDistance;
            _fovUvs[innerRingStart + i] = new Vector2(0f, (float)i / segmentCount);
            _fovVertices[outerRingStart + i] = direction * outerDistance;
            _fovUvs[outerRingStart + i] = new Vector2(1f, (float)i / segmentCount);
        }

        int triangleIndex = 0;
        for (int i = 0; i < segmentCount; i++)
        {
            _fovTriangles[triangleIndex++] = 0;
            _fovTriangles[triangleIndex++] = innerRingStart + i;
            _fovTriangles[triangleIndex++] = innerRingStart + i + 1;
        }

        for (int i = 0; i < segmentCount; i++)
        {
            int inner0 = innerRingStart + i;
            int inner1 = innerRingStart + i + 1;
            int outer0 = outerRingStart + i;
            int outer1 = outerRingStart + i + 1;

            _fovTriangles[triangleIndex++] = inner0;
            _fovTriangles[triangleIndex++] = outer0;
            _fovTriangles[triangleIndex++] = outer1;

            _fovTriangles[triangleIndex++] = inner0;
            _fovTriangles[triangleIndex++] = outer1;
            _fovTriangles[triangleIndex++] = inner1;
        }

        _fovMesh.Clear();
        _fovMesh.SetVertices(_fovVertices, 0, vertexCount);
        _fovMesh.SetUVs(0, _fovUvs, 0, vertexCount);
        _fovMesh.SetTriangles(_fovTriangles, 0, triangleCount, 0);
        _fovMesh.RecalculateBounds();
    }

    private void EnsureFovMeshBuffers(int vertexCount, int triangleCount)
    {
        if (_fovVertices == null || _fovVertices.Length < vertexCount)
        {
            _fovVertices = new Vector3[vertexCount];
            _fovUvs = new Vector2[vertexCount];
        }

        if (_fovTriangles == null || _fovTriangles.Length < triangleCount)
        {
            _fovTriangles = new int[triangleCount];
        }
    }

    private static float GetSoftOuterDistance(float hitDistance, float rayMaxDistance, float raySoftWidth)
    {
        if (hitDistance < rayMaxDistance - UNBLOCKED_DISTANCE_EPSILON)
        {
            return hitDistance;
        }

        return hitDistance + (raySoftWidth * SOFT_EDGE_OUTER_EXTENSION_MULTIPLIER);
    }

    private static float GetRaySoftWidth(float hitDistance)
    {
        return Mathf.Min(FOV_EDGE_SOFTNESS, Mathf.Max(0.1f, hitDistance * MAX_SOFT_EDGE_DISTANCE_RATIO));
    }

    #endregion

    #region Helper Methods

    private Vector3 GetFlatForward()
    {
        Vector3 forward = transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude <= 0.0001f)
        {
            return Vector3.forward;
        }

        return forward.normalized;
    }

    private static Vector3 ResolveFlatForward(Vector3 forward, Quaternion fallbackRotation)
    {
        Vector3 flatForward = new(forward.x, 0f, forward.z);
        if (flatForward.sqrMagnitude <= 0.0001f)
        {
            flatForward = fallbackRotation * Vector3.forward;
            flatForward.y = 0f;
        }

        return flatForward.sqrMagnitude > 0.0001f
            ? flatForward.normalized
            : Vector3.forward;
    }

    private static Vector3 RotateFlatForward(Vector3 forward, float degrees)
    {
        float radians = degrees * Mathf.Deg2Rad;
        float sin = Mathf.Sin(radians);
        float cos = Mathf.Cos(radians);
        return new Vector3(
            (forward.x * cos) + (forward.z * sin),
            0f,
            (-forward.x * sin) + (forward.z * cos));
    }

    private bool ShouldRebuildFovMesh(Vector3 origin, Vector3 forward)
    {
        if (_isFovMeshDirty)
        {
            return true;
        }

        if ((origin - _lastFovOrigin).sqrMagnitude > 0.0009f)
        {
            return true;
        }

        if (Vector3.Angle(_lastFovForward, forward) > 0.5f)
        {
            return true;
        }

        return !Mathf.Approximately(_lastFovRange, _visionRange) ||
               !Mathf.Approximately(_lastFovAngle, _visionAngle) ||
               _lastObstacleLayerMask != _obstacleLayers.value;
    }

    private void MarkFovMeshSnapshot(Vector3 origin, Vector3 forward)
    {
        _lastFovOrigin = origin;
        _lastFovForward = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
        _lastFovRange = _visionRange;
        _lastFovAngle = _visionAngle;
        _lastObstacleLayerMask = _obstacleLayers.value;
        _isFovMeshDirty = false;
    }

    private Transform EnsureVisionAnchor()
    {
        if (_visionAnchor != null)
        {
            return _visionAnchor;
        }

        Transform existingAnchor = transform.Find("VisionSourceAnchor");
        if (existingAnchor != null)
        {
            _visionAnchor = existingAnchor;
            return _visionAnchor;
        }

        GameObject anchorObject = new("VisionSourceAnchor");
        anchorObject.transform.SetParent(transform, false);
        _visionAnchor = anchorObject.transform;
        return _visionAnchor;
    }

    private Vector3 GetVisionOriginWorld()
    {
        UsableItemData cameraData = GetSecurityCameraData();
        if (cameraData != null)
        {
            Transform visionOrigin = FindChildByName(transform, cameraData.SecurityCamera.VisionOriginName);
            if (visionOrigin != null && visionOrigin != _visionAnchor)
            {
                return visionOrigin.position;
            }
        }

        return transform.position;
    }

    private UsableItemData GetSecurityCameraData()
    {
        if (string.IsNullOrEmpty(_itemId))
        {
            return null;
        }

        return ItemDatabase.GetItem(_itemId) as UsableItemData;
    }

    private static void DisableRuntimeComponents(Transform root)
    {
        if (root == null)
        {
            return;
        }

        Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] != null)
            {
                colliders[i].enabled = false;
            }
        }

        Rigidbody[] rigidbodies = root.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < rigidbodies.Length; i++)
        {
            if (rigidbodies[i] != null)
            {
                rigidbodies[i].isKinematic = true;
                rigidbodies[i].detectCollisions = false;
                rigidbodies[i].useGravity = false;
            }
        }

        Behaviour[] behaviours = root.GetComponentsInChildren<Behaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
        {
            Behaviour behaviour = behaviours[i];
            if (behaviour != null)
            {
                behaviour.enabled = false;
            }
        }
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

    private bool IsRelevantForLocalTeam()
    {
        int localTeamMask = VisionManager.InstanceOrNull != null
            ? VisionManager.InstanceOrNull.LocalTeamMask
            : VisionTeamUtility.GetLocalClientTeamMask();
        return (VisionTeamUtility.NormalizeTeamMask(_revealedTeamMask) & localTeamMask) != 0;
    }

    private static Material GetBodyMaterial()
    {
        if (s_bodyMaterial == null)
        {
            s_bodyMaterial = CreateRuntimeMaterial(new Color(0.08f, 0.09f, 0.11f, 1f));
        }

        return s_bodyMaterial;
    }

    private static Material GetLensMaterial()
    {
        if (s_lensMaterial == null)
        {
            s_lensMaterial = CreateRuntimeMaterial(new Color(0.1f, 0.45f, 0.95f, 1f));
        }

        return s_lensMaterial;
    }

    private static Material CreateRuntimeMaterial(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
        {
            shader = Shader.Find("Standard");
        }

        if (shader == null)
        {
            shader = Shader.Find("Sprites/Default");
        }

        if (shader == null)
        {
            return null;
        }

        Material material = new(shader);

        if (material.HasProperty("_BaseColor"))
        {
            material.SetColor("_BaseColor", color);
        }
        else if (material.HasProperty("_Color"))
        {
            material.SetColor("_Color", color);
        }

        return material;
    }

    #endregion
}
