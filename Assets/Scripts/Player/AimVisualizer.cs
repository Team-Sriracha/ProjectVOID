using UnityEngine;
using FishNet.Object;

/// <summary>
/// 조준선을 시각화합니다.
/// 세그먼트별 장애물 감지를 구현합니다.
/// </summary>
public class AimVisualizer : MonoBehaviour
{
    #region Serialized Fields

    [Header("조준선 설정")]
    [SerializeField] private Material _aimMaterial;
    [SerializeField] private Material _impactFillMaterial;
    [SerializeField] private Transform _aimPoint;
    [SerializeField] private float _lineWidth = 0.2f;
    [SerializeField] private float _lineHeightOffset = 0.1f;
    [SerializeField] private Color _blockedIndicatorColor = new(1f, 0.3f, 0.3f, 0.9f);
    [SerializeField] private Color _blockedOutlineColor = new(1f, 0.15f, 0.15f, 1f);
    [SerializeField] private Color _blockedImpactFillColor = new(1f, 0.25f, 0.25f, 0.28f);
    [SerializeField] private Color _blockedImpactRimColor = new(1f, 0.45f, 0.45f, 0.85f);

    [Header("부채꼴 설정")]
    [SerializeField] private int _fanSegments = 15;
    [SerializeField] private float _fanHeightOffset = 0.1f;

    [Header("스킬 조준선 설정")]
    [Tooltip("스킬 캡슐 조준선의 뒤쪽 끝이 플레이어 중심에서 얼마나 앞에서 시작할지 정합니다.")]
    [SerializeField] private float _skillIndicatorStartOffset = 0.75f;

    [Header("장애물 감지")]
    [SerializeField] private LayerMask _obstacleLayers;
    [SerializeField] private float _raycastOffset = 0.5f;

    #endregion

    #region Private Fields

    private GameObject _lineQuad;
    private GameObject _fanMesh;
    private MeshFilter _fanMeshFilter;
    private MeshRenderer _fanMeshRenderer;
    private GameObject _ballisticLineObject;
    private LineRenderer _ballisticLineRenderer;
    private GameObject _impactCircleObject;
    private MeshFilter _impactCircleMeshFilter;
    private MeshRenderer _impactCircleMeshRenderer;
    private GameObject _securityCameraPreviewObject;
    private Renderer[] _securityCameraPreviewRenderers;
    private GameObject _securityCameraPreviewPrefab;
    private bool _securityCameraPreviewUsesPrefab;
    private Vector3[] _ballisticSampleBuffer = new Vector3[64];
    private MeshRenderer _lineQuadRenderer;
    private MeshRenderer _skillCapsuleMeshRenderer;
    private bool _indicatorAvailable = true;
    private bool _visualDefaultsCached;
    private Color _readyIndicatorColor = Color.white;
    private Color _readyOutlineColor = Color.black;
    private Color _readyImpactFillColor = new(0.66460484f, 0.9716981f, 0.672794f, 0.22f);
    private Color _readyImpactRimColor = new(0.85f, 1f, 0.86f, 0.75f);

    #endregion

    #region Properties

    /// <summary>
    /// AimPoint Transform을 반환합니다.
    /// </summary>
    public Transform AimPoint => _aimPoint;

    /// <summary>
    /// 현재 조준 방향(AimPoint의 forward)을 반환합니다.
    /// </summary>
    public Vector3 GetAimDirection() => _aimPoint != null ? _aimPoint.forward : transform.forward;

    /// <summary>
    /// 포물선 발사 시작 위치를 반환합니다.
    /// </summary>
    public Vector3 GetBallisticOrigin()
    {
        Vector3 basePosition = _aimPoint != null ? _aimPoint.position : transform.position;
        return basePosition + Vector3.up * _lineHeightOffset;
    }

    #endregion

    #region Raycast Helper

    /// <summary>
    /// Raycast를 수행합니다.
    /// </summary>
    private bool DoRaycast(Vector3 origin, Vector3 direction, out RaycastHit hit, float maxDistance, LayerMask layerMask)
    {
        // Fishnet: 세션당 별도 프로세스이므로 기본 Physics 사용
        return Physics.Raycast(origin, direction, out hit, maxDistance, layerMask);
    }

    #endregion

    #region Public Methods

    public void SetIndicatorAvailability(bool canFire)
    {
        _indicatorAvailable = canFire;
        ApplyIndicatorVisualState();
    }

    public void ShowAimIndicator(
        WeaponData weaponData,
        Vector3 aimDirection,
        float ballisticLaunchSpeedOverride = -1f,
        float ballisticLaunchHeightOverride = -1f,
        float rangeOverride = -1f)
    {
        Vector3 direction = aimDirection.sqrMagnitude > 0.01f
            ? new Vector3(aimDirection.x, 0f, aimDirection.z).normalized
            : (_aimPoint != null ? _aimPoint.forward : transform.forward);
        float resolvedRange = rangeOverride > 0f ? rangeOverride : weaponData.Range;

        if (weaponData is GunData gunData)
        {
            if (gunData.UseBallisticTrajectory)
            {
                ShowBallisticIndicator(
                    direction,
                    ballisticLaunchSpeedOverride > 0f ? ballisticLaunchSpeedOverride : gunData.ProjectileSpeed,
                    ballisticLaunchHeightOverride >= 0f ? ballisticLaunchHeightOverride : gunData.BallisticLaunchHeight,
                    gunData.BallisticGravity,
                    BallisticTrajectoryUtility.EstimateFlightDuration(
                        ballisticLaunchSpeedOverride > 0f ? ballisticLaunchSpeedOverride : gunData.ProjectileSpeed,
                        ballisticLaunchHeightOverride >= 0f ? ballisticLaunchHeightOverride : gunData.BallisticLaunchHeight,
                        gunData.BallisticGravity,
                        resolvedRange),
                    gunData.TrajectorySampleCount,
                    gunData.BallisticCollisionLayers.value | _obstacleLayers.value,
                    gunData.ImpactIndicatorRadius,
                    resolvedRange);
                HideLineIndicator();
                HideFanIndicator();
            }
            else
            {
                ShowLineIndicator(resolvedRange, direction);
                HideFanIndicator();
                HideBallisticIndicator();
            }
        }
        else if (weaponData is MeleeWeaponData meleeData)
        {
            ShowFanIndicator(resolvedRange, meleeData.AttackAngle, direction);
            HideLineIndicator();
            HideBallisticIndicator();
        }
    }

    /// <summary>
    /// 투척형 사용 아이템 조준선을 표시합니다.
    /// </summary>
    public void ShowThrowableIndicator(
        UsableItemData usableData,
        Vector3 aimDirection,
        float launchSpeedOverride = -1f,
        float launchHeightOverride = -1f)
    {
        if (usableData == null || !usableData.IsThrowable)
        {
            HideBallisticIndicator();
            return;
        }

        Vector3 direction = aimDirection.sqrMagnitude > 0.01f
            ? new Vector3(aimDirection.x, 0f, aimDirection.z).normalized
            : (_aimPoint != null ? _aimPoint.forward : transform.forward);
        ThrowableItemConfig throwable = usableData.Throwable;
        ShowBallisticIndicator(
            direction,
            launchSpeedOverride > 0f ? launchSpeedOverride : throwable.LaunchSpeed,
            launchHeightOverride >= 0f ? launchHeightOverride : throwable.LaunchHeight,
            throwable.Gravity,
            BallisticTrajectoryUtility.EstimateFlightDuration(
                launchSpeedOverride > 0f ? launchSpeedOverride : throwable.LaunchSpeed,
                launchHeightOverride >= 0f ? launchHeightOverride : throwable.LaunchHeight,
                throwable.Gravity,
                throwable.MaxRange),
            throwable.TrajectorySampleCount,
            throwable.CollisionLayers.value | _obstacleLayers.value,
            throwable.ImpactIndicatorRadius,
            throwable.MaxRange);
        HideLineIndicator();
        HideFanIndicator();
    }

    public void HideAimIndicator()
    {
        HideLineIndicator();
        HideFanIndicator();
        HideBallisticIndicator();
        HideSecurityCameraPreview();
    }

    /// <summary>
    /// 설치형 사용 아이템의 전방 원형 범위를 표시합니다.
    /// </summary>
    public void ShowDeployableIndicator(Vector3 placementPoint, float radius)
    {
        if (_impactCircleMeshRenderer == null)
        {
            CreateImpactCircle();
        }

        HideLineIndicator();
        HideFanIndicator();
        HideSecurityCameraPreview();

        if (radius > 0.01f)
        {
            ShowImpactCircle(placementPoint, radius);
        }
        else
        {
            HideImpactCircle();
        }

        if (_ballisticLineObject != null)
        {
            _ballisticLineObject.SetActive(false);
        }
    }

    /// <summary>
    /// 전방 특정 지점에 적용되는 원형 스킬 범위를 표시합니다.
    /// </summary>
    public void ShowSkillCircleIndicator(float forwardDistance, float attackRadius, Vector3 direction)
    {
        if (_impactCircleMeshRenderer == null)
        {
            CreateImpactCircle();
        }

        HideLineIndicator();
        HideFanIndicator();
        HideBallisticIndicator();
        HideSecurityCameraPreview();
        HideSkillCapsuleIndicator();

        Vector3 fallbackDirection = GetAimDirection();
        Vector3 flatDirection = direction.sqrMagnitude > 0.01f
            ? new Vector3(direction.x, 0f, direction.z).normalized
            : new Vector3(fallbackDirection.x, 0f, fallbackDirection.z).normalized;
        if (flatDirection.sqrMagnitude <= 0.01f)
        {
            flatDirection = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
        }
        if (flatDirection.sqrMagnitude <= 0.01f)
        {
            flatDirection = Vector3.forward;
        }

        Vector3 origin = transform.position;
        Vector3 center = origin + flatDirection * Mathf.Max(forwardDistance, 0f);
        ShowImpactCircle(center, attackRadius);
        _skillIndicatorVisible = true;
    }

    /// <summary>
    /// 지정된 월드 지점에 원형 스킬 범위를 표시합니다.
    /// </summary>
    /// <param name="center">원형 스킬 범위를 표시할 월드 중심점입니다.</param>
    /// <param name="attackRadius">스킬 타격 반경입니다.</param>
    public void ShowSkillCircleIndicatorAt(Vector3 center, float attackRadius)
    {
        if (_impactCircleMeshRenderer == null)
        {
            CreateImpactCircle();
        }

        HideLineIndicator();
        HideFanIndicator();
        HideBallisticIndicator();
        HideSecurityCameraPreview();
        HideSkillCapsuleIndicator();

        ShowImpactCircle(center, attackRadius);
        _skillIndicatorVisible = true;
    }

    /// <summary>
    /// 벽 부착형 보안 카메라의 청사진과 전방 시야 부채꼴을 표시합니다.
    /// </summary>
    public void ShowSecurityCameraIndicator(
        Vector3 attachmentPosition,
        Quaternion attachmentRotation,
        Vector3 forward,
        float visionRange,
        float visionAngle,
        LayerMask obstacleLayers,
        float blueprintScale,
        GameObject previewPrefab = null)
    {
        if (_securityCameraPreviewObject == null || _securityCameraPreviewPrefab != previewPrefab)
        {
            CreateSecurityCameraPreview(previewPrefab);
        }

        HideLineIndicator();
        HideBallisticIndicator();
        HideImpactCircle();

        Vector3 resolvedForward = forward.sqrMagnitude > 0.0001f
            ? new Vector3(forward.x, 0f, forward.z).normalized
            : attachmentRotation * Vector3.forward;
        if (resolvedForward.sqrMagnitude <= 0.0001f)
        {
            resolvedForward = transform.forward;
        }

        _securityCameraPreviewObject.SetActive(true);
        _securityCameraPreviewObject.transform.SetPositionAndRotation(attachmentPosition, attachmentRotation);
        float scale = Mathf.Max(blueprintScale, 0.1f);
        _securityCameraPreviewObject.transform.localScale = _securityCameraPreviewUsesPrefab
            ? Vector3.one * scale
            : new Vector3(0.7f, 0.42f, 0.42f) * scale;

        ShowFanIndicator(
            Mathf.Max(visionRange, 0.1f),
            Mathf.Clamp(visionAngle, 1f, 360f),
            resolvedForward,
            attachmentPosition + Vector3.up * _fanHeightOffset,
            obstacleLayers.value != 0 ? obstacleLayers : _obstacleLayers);
    }

    #endregion

    #region Line Indicator (원거리)

    private void ShowLineIndicator(float range, Vector3 direction)
    {
        if (_lineQuad == null) CreateLineQuad();

        _lineQuad.SetActive(true);

        Vector3 startPos = _aimPoint.position + Vector3.up * _lineHeightOffset;
        Vector3 rayStart = startPos + Vector3.up * _raycastOffset;

        // 장애물 감지 - 벽에 맞으면 거리 단축
        float actualRange = range;
        if (DoRaycast(rayStart, direction, out RaycastHit hit, range, _obstacleLayers))
        {
            actualRange = Mathf.Min(range, Vector3.Distance(startPos, hit.point));
        }

        // 조준선을 중앙 위치에 배치 (Quad 피벗이 중앙)
        _lineQuad.transform.position = startPos + direction * (actualRange * 0.5f);
        _lineQuad.transform.rotation = Quaternion.LookRotation(direction) * Quaternion.Euler(90, 0, 0);
        _lineQuad.transform.localScale = new Vector3(_lineWidth, actualRange, 1);
    }

    private void HideLineIndicator()
    {
        if (_lineQuad != null) _lineQuad.SetActive(false);
    }

    private void CreateLineQuad()
    {
        _lineQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        _lineQuad.name = "AimLine";
        _lineQuad.transform.SetParent(transform);
        Destroy(_lineQuad.GetComponent<Collider>());
        _lineQuadRenderer = _lineQuad.GetComponent<MeshRenderer>();
        _lineQuadRenderer.material = _aimMaterial;
        ApplyIndicatorVisualState();
    }

    #endregion

    #region Ballistic Indicator

    private void ShowBallisticIndicator(
        Vector3 direction,
        float launchSpeed,
        float launchHeight,
        float gravity,
        float maxLifetime,
        int sampleCount,
        int collisionMask,
        float radius,
        float maxTravelDistance)
    {
        if (_ballisticLineRenderer == null)
        {
            CreateBallisticLine();
        }

        if (_impactCircleMeshRenderer == null)
        {
            CreateImpactCircle();
        }

        int resolvedCollisionMask = collisionMask | _obstacleLayers.value | LayerMask.GetMask("Ground");

        int pointCount = BallisticTrajectoryUtility.SampleTrajectory(
            GetBallisticOrigin(),
            direction,
            launchSpeed,
            launchHeight,
            gravity,
            maxLifetime,
            sampleCount,
            resolvedCollisionMask,
            _ballisticSampleBuffer,
            out bool hit,
            out Vector3 hitPoint,
            out Vector3 hitNormal,
            maxTravelDistance);

        Vector3 finalDisplayPoint = hitPoint;
        if (hit &&
            ShouldProjectBallisticTerminalPoint(finalDisplayPoint, hitNormal) &&
            TryProjectPointToGround(finalDisplayPoint, out Vector3 projectedGroundPoint))
        {
            finalDisplayPoint = projectedGroundPoint;
        }

        _ballisticLineObject.SetActive(pointCount > 1);
        _ballisticLineRenderer.positionCount = pointCount;
        for (int i = 0; i < pointCount; i++)
        {
            _ballisticLineRenderer.SetPosition(i, _ballisticSampleBuffer[i]);
        }

        if (hit && radius > 0.01f)
        {
            ShowImpactCircle(finalDisplayPoint, radius);
        }
        else
        {
            HideImpactCircle();
        }
    }

    private void HideBallisticIndicator()
    {
        if (_ballisticLineObject != null)
        {
            _ballisticLineObject.SetActive(false);
        }

        HideImpactCircle();
    }

    private void ShowImpactCircle(Vector3 hitPoint, float radius)
    {
        _impactCircleObject.SetActive(true);
        float baseY = (_aimPoint != null ? _aimPoint.position.y : transform.position.y) + _fanHeightOffset;
        Vector3 center = new Vector3(hitPoint.x, baseY, hitPoint.z);
        _impactCircleObject.transform.SetPositionAndRotation(center, Quaternion.identity);
        _impactCircleMeshFilter.sharedMesh = CreateFilledCircleMesh(radius);
    }

    private void HideImpactCircle()
    {
        if (_impactCircleObject != null)
        {
            _impactCircleObject.SetActive(false);
        }
    }

    private void CreateBallisticLine()
    {
        _ballisticLineObject = new GameObject("BallisticAimLine");
        _ballisticLineObject.transform.SetParent(transform);
        _ballisticLineRenderer = _ballisticLineObject.AddComponent<LineRenderer>();
        _ballisticLineRenderer.material = _aimMaterial;
        _ballisticLineRenderer.widthMultiplier = _lineWidth;
        _ballisticLineRenderer.positionCount = 0;
        _ballisticLineRenderer.useWorldSpace = true;
        _ballisticLineRenderer.loop = false;
        _ballisticLineRenderer.numCapVertices = 4;
        _ballisticLineRenderer.numCornerVertices = 4;
        _ballisticLineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _ballisticLineRenderer.receiveShadows = false;
        ApplyIndicatorVisualState();
    }

    private void CreateImpactCircle()
    {
        _impactCircleObject = new GameObject("BallisticImpactCircle");
        _impactCircleObject.transform.SetParent(transform);
        _impactCircleMeshFilter = _impactCircleObject.AddComponent<MeshFilter>();
        _impactCircleMeshRenderer = _impactCircleObject.AddComponent<MeshRenderer>();
        _impactCircleMeshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _impactCircleMeshRenderer.receiveShadows = false;

        bool shouldUseAssignedMaterial = _impactFillMaterial != null &&
                                         _impactFillMaterial.shader != null &&
                                         _impactFillMaterial.shader.name == "Custom/AimImpactRadial";
        Material materialToUse = shouldUseAssignedMaterial ? _impactFillMaterial : CreateRuntimeImpactFillMaterial();
        _impactCircleMeshRenderer.material = materialToUse;
        ApplyIndicatorVisualState();
    }

    private Material CreateRuntimeImpactFillMaterial()
    {
        Shader radialShader = Shader.Find("Custom/AimImpactRadial");
        Material runtimeMaterial = radialShader != null
            ? new Material(radialShader)
            : new Material(_aimMaterial != null ? _aimMaterial : new Material(Shader.Find("Custom/AimIndicator")));

        if (runtimeMaterial.HasProperty("_Color"))
        {
            runtimeMaterial.SetColor("_Color", new Color(0.66460484f, 0.9716981f, 0.672794f, 0.22f));
        }

        if (runtimeMaterial.HasProperty("_Emission"))
        {
            runtimeMaterial.SetFloat("_Emission", 0.7f);
        }

        if (runtimeMaterial.HasProperty("_CenterBoost"))
        {
            runtimeMaterial.SetFloat("_CenterBoost", 0.75f);
        }

        if (runtimeMaterial.HasProperty("_EdgeSoftness"))
        {
            runtimeMaterial.SetFloat("_EdgeSoftness", 0.2f);
        }

        if (runtimeMaterial.HasProperty("_RimColor"))
        {
            runtimeMaterial.SetColor("_RimColor", new Color(0.85f, 1f, 0.86f, 0.75f));
        }

        if (runtimeMaterial.HasProperty("_RimWidth"))
        {
            runtimeMaterial.SetFloat("_RimWidth", 0.08f);
        }

        if (runtimeMaterial.HasProperty("_RimIntensity"))
        {
            runtimeMaterial.SetFloat("_RimIntensity", 1.6f);
        }

        return runtimeMaterial;
    }

    private Mesh CreateFilledCircleMesh(float radius)
    {
        const int circleSegments = 48;
        Vector3[] vertices = new Vector3[circleSegments + 2];
        Vector2[] uvs = new Vector2[circleSegments + 2];
        int[] triangles = new int[circleSegments * 3];

        vertices[0] = Vector3.zero;
        uvs[0] = new Vector2(0.5f, 0.5f);

        for (int i = 0; i <= circleSegments; i++)
        {
            float angle = (Mathf.PI * 2f * i) / circleSegments;
            float x = Mathf.Cos(angle) * radius;
            float z = Mathf.Sin(angle) * radius;

            vertices[i + 1] = new Vector3(x, 0f, z);
            uvs[i + 1] = new Vector2((x / (radius * 2f)) + 0.5f, (z / (radius * 2f)) + 0.5f);
        }

        for (int i = 0; i < circleSegments; i++)
        {
            int triangleIndex = i * 3;
            triangles[triangleIndex] = 0;
            triangles[triangleIndex + 1] = i + 1;
            triangles[triangleIndex + 2] = i + 2;
        }

        Mesh mesh = new Mesh
        {
            vertices = vertices,
            triangles = triangles,
            uv = uvs
        };
        mesh.RecalculateNormals();
        return mesh;
    }

    #endregion

    #region Fan Indicator (근거리)

    private void ShowFanIndicator(float range, float angle, Vector3 direction)
    {
        Vector3 startPos = _aimPoint.position + Vector3.up * _fanHeightOffset;
        ShowFanIndicator(range, angle, direction, startPos, _obstacleLayers);
    }

    private void ShowFanIndicator(float range, float angle, Vector3 direction, Vector3 startPos, LayerMask obstacleLayers)
    {
        if (_fanMesh == null) CreateFanMesh();

        _fanMesh.SetActive(true);

        Vector3 rayStart = startPos + Vector3.up * _raycastOffset;
        float[] segmentRanges = new float[_fanSegments + 1];
        float halfAngle = angle * 0.5f;
        Quaternion rotation = Quaternion.LookRotation(direction);

        // 각 세그먼트마다 개별 레이캐스트로 장애물까지의 거리 계산
        for (int i = 0; i <= _fanSegments; i++)
        {
            float currentAngle = Mathf.Lerp(-halfAngle, halfAngle, (float)i / _fanSegments);
            Vector3 segmentDirection = rotation * Quaternion.Euler(0, currentAngle, 0) * Vector3.forward;

            segmentRanges[i] = DoRaycast(rayStart, segmentDirection, out RaycastHit hit, range, obstacleLayers)
                ? Vector3.Distance(startPos, hit.point)
                : range;
        }

        UpdateFanMesh(segmentRanges, angle, direction, startPos);
    }

    private void HideFanIndicator()
    {
        if (_fanMesh != null) _fanMesh.SetActive(false);
    }

    private void CreateFanMesh()
    {
        _fanMesh = new GameObject("AimFan");
        _fanMesh.transform.SetParent(transform);
        _fanMeshFilter = _fanMesh.AddComponent<MeshFilter>();
        _fanMeshRenderer = _fanMesh.AddComponent<MeshRenderer>();
        _fanMeshRenderer.material = _aimMaterial;
        ApplyIndicatorVisualState();
    }

    private void CreateSecurityCameraPreview(GameObject previewPrefab)
    {
        if (_securityCameraPreviewObject != null)
        {
            Destroy(_securityCameraPreviewObject);
            _securityCameraPreviewObject = null;
        }

        _securityCameraPreviewPrefab = previewPrefab;
        _securityCameraPreviewUsesPrefab = previewPrefab != null;
        _securityCameraPreviewObject = previewPrefab != null
            ? Instantiate(previewPrefab, transform)
            : GameObject.CreatePrimitive(PrimitiveType.Cube);
        _securityCameraPreviewObject.name = "SecurityCameraBlueprint";
        _securityCameraPreviewObject.transform.SetParent(transform);
        _securityCameraPreviewObject.transform.localPosition = Vector3.zero;
        _securityCameraPreviewObject.transform.localRotation = Quaternion.identity;
        DisablePreviewColliders(_securityCameraPreviewObject);
        DisablePreviewRuntimeComponents(_securityCameraPreviewObject);
        _securityCameraPreviewRenderers = _securityCameraPreviewObject.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < _securityCameraPreviewRenderers.Length; i++)
        {
            if (_securityCameraPreviewRenderers[i] != null)
            {
                _securityCameraPreviewRenderers[i].material = _aimMaterial;
            }
        }

        ApplyIndicatorVisualState();
    }

    private void HideSecurityCameraPreview()
    {
        if (_securityCameraPreviewObject != null)
        {
            _securityCameraPreviewObject.SetActive(false);
        }
    }

    private void UpdateFanMesh(float[] segmentRanges, float angle, Vector3 forward, Vector3 origin)
    {
        _fanMesh.transform.SetPositionAndRotation(origin, Quaternion.identity);

        int segments = segmentRanges.Length - 1;
        Vector3[] vertices = new Vector3[segments + 2];
        int[] triangles = new int[segments * 3];
        Vector2[] uvs = new Vector2[segments + 2];

        // 중심점 (부채꼴의 꼭짓점)
        vertices[0] = Vector3.zero;
        uvs[0] = new Vector2(0.5f, 0);

        float halfAngle = angle * 0.5f;
        Quaternion rotation = Quaternion.LookRotation(forward);

        // 각 세그먼트의 끝점 정점 생성
        for (int i = 0; i <= segments; i++)
        {
            float currentAngle = Mathf.Lerp(-halfAngle, halfAngle, (float)i / segments);
            Vector3 direction = rotation * Quaternion.Euler(0, currentAngle, 0) * Vector3.forward;
            vertices[i + 1] = direction * segmentRanges[i];
            uvs[i + 1] = new Vector2((float)i / segments, 1);
        }

        // 삼각형 생성 (중심점 → 현재 끝점 → 다음 끝점)
        for (int i = 0; i < segments; i++)
        {
            int baseIndex = i * 3;
            triangles[baseIndex] = 0;
            triangles[baseIndex + 1] = i + 1;
            triangles[baseIndex + 2] = i + 2;
        }

        Mesh mesh = new Mesh
        {
            vertices = vertices,
            triangles = triangles,
            uv = uvs
        };
        mesh.RecalculateNormals();

        _fanMeshFilter.mesh = mesh;
    }

    #endregion

    #region Skill Capsule Indicator (스킬 범위)

    private GameObject _skillCapsuleMesh;
    private MeshFilter _skillCapsuleMeshFilter;
    private bool _skillIndicatorVisible;

    /// <summary>
    /// 스킬 캡슐 범위 인디케이터 표시 (전진 거리 + 공격 반경)
    /// </summary>
    public void ShowSkillCapsuleIndicator(float forwardDistance, float attackRadius, Vector3 direction)
    {
        if (_skillCapsuleMesh == null) CreateSkillCapsuleMesh();

        _skillCapsuleMesh.SetActive(true);
        _skillIndicatorVisible = true;
        HideImpactCircle();

        Vector3 fallbackDirection = GetAimDirection();
        Vector3 flatDirection = direction.sqrMagnitude > 0.01f
            ? new Vector3(direction.x, 0f, direction.z).normalized
            : new Vector3(fallbackDirection.x, 0f, fallbackDirection.z).normalized;
        if (flatDirection.sqrMagnitude <= 0.01f)
        {
            flatDirection = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
        }
        if (flatDirection.sqrMagnitude <= 0.01f)
        {
            flatDirection = Vector3.forward;
        }
        Vector3 origin = _aimPoint != null ? _aimPoint.position : transform.position;
        float rearCenterOffset = Mathf.Max(attackRadius, 0f) + Mathf.Max(_skillIndicatorStartOffset, 0f);
        Vector3 startPos = origin + flatDirection * rearCenterOffset + Vector3.up * _fanHeightOffset;
        UpdateSkillCapsuleMesh(startPos, flatDirection, forwardDistance, attackRadius);
    }

    /// <summary>
    /// 스킬 범위 인디케이터 숨기기
    /// </summary>
    public void HideSkillCapsuleIndicator()
    {
        if (_skillCapsuleMesh != null) _skillCapsuleMesh.SetActive(false);
        _skillIndicatorVisible = false;
    }

    public bool IsSkillIndicatorVisible => _skillIndicatorVisible;

    private void CreateSkillCapsuleMesh()
    {
        _skillCapsuleMesh = new GameObject("SkillCapsule");
        _skillCapsuleMesh.transform.SetParent(transform);
        _skillCapsuleMeshFilter = _skillCapsuleMesh.AddComponent<MeshFilter>();
        _skillCapsuleMeshRenderer = _skillCapsuleMesh.AddComponent<MeshRenderer>();
        _skillCapsuleMeshRenderer.material = _aimMaterial;
        ApplyIndicatorVisualState();
    }

    /// <summary>
    /// 캡슐 형태 메시 생성 (반원 + 직사각형 + 반원)
    /// </summary>
    private void UpdateSkillCapsuleMesh(Vector3 origin, Vector3 direction, float length, float radius)
    {
        _skillCapsuleMesh.transform.SetPositionAndRotation(origin, Quaternion.identity);

        int arcSegments = 12; // 반원당 세그먼트 수
        int totalVertices = (arcSegments + 1) * 2 + 2; // 앞 반원 + 뒤 반원 + 연결
        
        Vector3[] vertices = new Vector3[totalVertices];
        int[] triangles = new int[(arcSegments * 2 + 2) * 3];
        Vector2[] uvs = new Vector2[totalVertices];

        Quaternion rot = Quaternion.LookRotation(direction);
        Vector3 endPoint = direction * length;

        int vIndex = 0;
        
        // 시작점 반원 (뒤쪽, 180도 ~ 360도)
        for (int i = 0; i <= arcSegments; i++)
        {
            float angle = Mathf.PI + Mathf.PI * i / arcSegments;
            Vector3 offset = rot * new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius);
            vertices[vIndex] = offset;
            uvs[vIndex] = new Vector2((float)i / arcSegments, 0);
            vIndex++;
        }

        // 끝점 반원 (앞쪽, 0도 ~ 180도)
        for (int i = 0; i <= arcSegments; i++)
        {
            float angle = Mathf.PI * i / arcSegments;
            Vector3 offset = rot * new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius);
            vertices[vIndex] = endPoint + offset;
            uvs[vIndex] = new Vector2((float)i / arcSegments, 1);
            vIndex++;
        }

        // 삼각형 생성 (팬 방식으로 중심에서 연결)
        int tIndex = 0;
        int halfCount = arcSegments + 1;
        
        // 연속된 스트립으로 삼각형 생성
        for (int i = 0; i < arcSegments; i++)
        {
            // 시작 반원 삼각형
            triangles[tIndex++] = i;
            triangles[tIndex++] = i + 1;
            triangles[tIndex++] = halfCount + arcSegments - i;

            triangles[tIndex++] = i + 1;
            triangles[tIndex++] = halfCount + arcSegments - i - 1;
            triangles[tIndex++] = halfCount + arcSegments - i;
        }

        Mesh mesh = new Mesh
        {
            vertices = vertices,
            triangles = triangles,
            uv = uvs
        };
        mesh.RecalculateNormals();

        _skillCapsuleMeshFilter.mesh = mesh;
    }

    #endregion

    #region Visual State

    private void ApplyIndicatorVisualState()
    {
        CacheReadyVisualColors();

        Color indicatorColor = _indicatorAvailable ? _readyIndicatorColor : _blockedIndicatorColor;
        Color outlineColor = _indicatorAvailable ? _readyOutlineColor : _blockedOutlineColor;
        Color impactFillColor = _indicatorAvailable ? _readyImpactFillColor : _blockedImpactFillColor;
        Color impactRimColor = _indicatorAvailable ? _readyImpactRimColor : _blockedImpactRimColor;

        ApplyRendererColor(_lineQuadRenderer, indicatorColor, outlineColor);
        ApplyRendererColor(_fanMeshRenderer, indicatorColor, outlineColor);
        ApplyRendererColor(_skillCapsuleMeshRenderer, indicatorColor, outlineColor);
        ApplyPreviewRendererColors(indicatorColor, outlineColor);

        if (_ballisticLineRenderer != null)
        {
            _ballisticLineRenderer.startColor = indicatorColor;
            _ballisticLineRenderer.endColor = indicatorColor;
            ApplyMaterialColors(_ballisticLineRenderer.material, indicatorColor, outlineColor);
        }

        if (_impactCircleMeshRenderer != null)
        {
            Material impactMaterial = _impactCircleMeshRenderer.material;
            ApplyMaterialColors(impactMaterial, impactFillColor, impactRimColor);

            if (impactMaterial != null)
            {
                if (impactMaterial.HasProperty("_RimColor"))
                {
                    impactMaterial.SetColor("_RimColor", impactRimColor);
                }

                if (impactMaterial.HasProperty("_BaseColor"))
                {
                    impactMaterial.SetColor("_BaseColor", impactFillColor);
                }
            }
        }
    }

    private void CacheReadyVisualColors()
    {
        if (_visualDefaultsCached)
        {
            return;
        }

        _readyIndicatorColor = ReadMaterialColor(_aimMaterial, "_Color", _readyIndicatorColor);
        _readyOutlineColor = ReadMaterialColor(_aimMaterial, "_OutlineColor", _readyOutlineColor);

        if (_impactFillMaterial != null)
        {
            _readyImpactFillColor = ReadMaterialColor(_impactFillMaterial, "_Color", _readyImpactFillColor);
            _readyImpactRimColor = ReadMaterialColor(_impactFillMaterial, "_RimColor", _readyImpactRimColor);
        }

        _visualDefaultsCached = true;
    }

    private Color ReadMaterialColor(Material material, string propertyName, Color fallback)
    {
        if (material == null)
        {
            return fallback;
        }

        if (material.HasProperty(propertyName))
        {
            return material.GetColor(propertyName);
        }

        if (propertyName != "_BaseColor" && material.HasProperty("_BaseColor"))
        {
            return material.GetColor("_BaseColor");
        }

        if (propertyName != "_Color" && material.HasProperty("_Color"))
        {
            return material.GetColor("_Color");
        }

        return fallback;
    }

    private void ApplyRendererColor(MeshRenderer renderer, Color color, Color outlineColor)
    {
        if (renderer == null)
        {
            return;
        }

        ApplyMaterialColors(renderer.material, color, outlineColor);
    }

    private void ApplyPreviewRendererColors(Color color, Color outlineColor)
    {
        if (_securityCameraPreviewRenderers == null)
        {
            return;
        }

        for (int i = 0; i < _securityCameraPreviewRenderers.Length; i++)
        {
            Renderer renderer = _securityCameraPreviewRenderers[i];
            if (renderer != null)
            {
                ApplyMaterialColors(renderer.material, color, outlineColor);
            }
        }
    }

    private static void DisablePreviewColliders(GameObject previewObject)
    {
        if (previewObject == null)
        {
            return;
        }

        Collider[] colliders = previewObject.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] != null)
            {
                colliders[i].enabled = false;
            }
        }
    }

    private static void DisablePreviewRuntimeComponents(GameObject previewObject)
    {
        if (previewObject == null)
        {
            return;
        }

        Rigidbody[] rigidbodies = previewObject.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < rigidbodies.Length; i++)
        {
            if (rigidbodies[i] != null)
            {
                rigidbodies[i].isKinematic = true;
                rigidbodies[i].detectCollisions = false;
                rigidbodies[i].useGravity = false;
            }
        }

        Behaviour[] behaviours = previewObject.GetComponentsInChildren<Behaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
        {
            Behaviour behaviour = behaviours[i];
            if (behaviour != null)
            {
                behaviour.enabled = false;
            }
        }
    }

    private void ApplyMaterialColors(Material material, Color color, Color outlineColor)
    {
        if (material == null)
        {
            return;
        }

        if (material.HasProperty("_Color"))
        {
            material.SetColor("_Color", color);
        }

        if (material.HasProperty("_BaseColor"))
        {
            material.SetColor("_BaseColor", color);
        }

        if (material.HasProperty("_OutlineColor"))
        {
            material.SetColor("_OutlineColor", outlineColor);
        }
    }

    private bool ShouldProjectBallisticTerminalPoint(Vector3 hitPoint, Vector3 hitNormal)
    {
        return hitNormal.y > 0.9f &&
               hitPoint.y > GetBallisticOrigin().y + 0.1f;
    }

    private bool TryProjectPointToGround(Vector3 point, out Vector3 groundPoint)
    {
        Vector3 rayOrigin = point + Vector3.up * 50f;
        if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 100f, LayerMask.GetMask("Ground"), QueryTriggerInteraction.Ignore))
        {
            groundPoint = hit.point;
            return true;
        }

        groundPoint = point;
        return false;
    }

    #endregion
}
