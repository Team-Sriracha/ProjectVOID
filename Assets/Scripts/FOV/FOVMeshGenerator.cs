using UnityEngine;

/// <summary>
/// FOV 메시를 동적으로 생성하고 렌더 패스에 마스크 데이터를 전달합니다.
/// </summary>
public class FOVMeshGenerator
{
    #region Constants

    private const int MAX_SEGMENTS = 180;
    private const float UNBLOCKED_DISTANCE_EPSILON = 0.05f;
    private const float SOFT_EDGE_OUTER_EXTENSION_MULTIPLIER = 0.75f;
    private const float MAX_SOFT_EDGE_DISTANCE_RATIO = 0.45f;

    #endregion

    #region Private Fields

    private readonly object _owner;
    private Mesh _mesh;
    private Mesh _additionalMesh;
    private Vector3[] _vertices;
    private Vector2[] _uvs;
    private int[] _triangles;

    #endregion

    #region Constructors

    public FOVMeshGenerator(object owner)
    {
        _owner = owner;
    }

    #endregion

    #region Initialization

    public void Initialize()
    {
        _mesh = new Mesh
        {
            name = "FOV_Mesh"
        };
        _mesh.MarkDynamic();

        // 중심(1) + 내부 링(MAX+1) + 외부 링(MAX+1)
        int maxVertices = 1 + (MAX_SEGMENTS + 1) * 2;
        // 내부 삼각형(MAX) + 외부 링 삼각형(MAX*2)
        int maxTriangles = MAX_SEGMENTS * 3 + MAX_SEGMENTS * 6;

        _vertices = new Vector3[maxVertices];
        _uvs = new Vector2[maxVertices];
        _triangles = new int[maxTriangles];

    }

    #endregion

    #region Mesh Generation

    public void UpdateMesh(float[] hitDistances, float startAngle, float endAngle,
        Vector3 visualOrigin, Vector3 forward,
        bool enableSoftEdge = true, float edgeSoftness = 0.5f, float viewRadius = 0f,
        float[] rayMaxDistances = null)
    {
        if (!UpdateMeshData(_mesh, hitDistances, startAngle, endAngle, forward, enableSoftEdge, edgeSoftness,
                viewRadius, rayMaxDistances, out Vector3 baseForward))
        {
            return;
        }

        Matrix4x4 visualMatrix = Matrix4x4.TRS(visualOrigin, Quaternion.identity, Vector3.one);
        FOVRenderData.SetFOVMeshData(
            _owner,
            _mesh,
            visualMatrix,
            viewRadius,
            baseForward,
            Mathf.Abs(endAngle - startAngle));
    }

    public void UpdateAdditionalMesh(float[] hitDistances, float startAngle, float endAngle,
        Vector3 visualOrigin, Vector3 forward,
        bool enableSoftEdge = true, float edgeSoftness = 0.5f, float viewRadius = 0f,
        float[] rayMaxDistances = null)
    {
        EnsureAdditionalMesh();

        if (!UpdateMeshData(_additionalMesh, hitDistances, startAngle, endAngle, forward, enableSoftEdge, edgeSoftness,
                viewRadius, rayMaxDistances, out Vector3 baseForward))
        {
            FOVRenderData.RemoveAdditionalFOVMesh(this);
            return;
        }

        Matrix4x4 visualMatrix = Matrix4x4.TRS(visualOrigin, Quaternion.identity, Vector3.one);
        FOVRenderData.SetAdditionalFOVMesh(
            this,
            _additionalMesh,
            visualMatrix,
            viewRadius,
            baseForward,
            Mathf.Abs(endAngle - startAngle));
    }

    public void ClearAdditionalMesh()
    {
        FOVRenderData.RemoveAdditionalFOVMesh(this);
    }

    private bool UpdateMeshData(Mesh targetMesh, float[] hitDistances, float startAngle, float endAngle,
        Vector3 forward, bool enableSoftEdge, float edgeSoftness, float viewRadius,
        float[] rayMaxDistances, out Vector3 baseForward)
    {
        baseForward = Vector3.forward;
        if (targetMesh == null || hitDistances == null || hitDistances.Length < 2)
        {
            return false;
        }

        int segmentCount = hitDistances.Length - 1;
        float fallbackMaxDistance = viewRadius > 0.001f ? viewRadius : GetMaxDistance(hitDistances, segmentCount + 1);
        float softEdgeWidth = enableSoftEdge ? Mathf.Max(0.01f, edgeSoftness) : 0f;
        int vertexCount = 0;
        int triangleCount = 0;

        baseForward = GetFlatForward(forward);
        float angleStep = (endAngle - startAngle) / segmentCount;
        bool is360 = Mathf.Abs(endAngle - startAngle) >= 359f;

        // 중심점
        _vertices[vertexCount] = Vector3.zero;
        _uvs[vertexCount] = new Vector2(0f, 0.5f);
        int centerIndex = vertexCount++;

        // 내부 링 (Gradient 시작점)
        int innerRingStart = vertexCount;
        for (int i = 0; i <= segmentCount; i++)
        {
            float currentAngle = startAngle + (angleStep * i);
            Vector3 direction = RotateFlatForward(baseForward, currentAngle);
            float raySoftWidth = GetRaySoftWidth(hitDistances[i], softEdgeWidth, enableSoftEdge);
            float innerDistance = enableSoftEdge
                ? Mathf.Max(0.1f, hitDistances[i] - raySoftWidth)
                : Mathf.Max(0.1f, hitDistances[i]);

            _vertices[vertexCount] = direction * innerDistance;
            _uvs[vertexCount] = new Vector2(0f, is360 ? 0.5f : (float)i / segmentCount);
            vertexCount++;
        }

        // 외부 링 (Gradient 끝점). 열린 공간만 여유 링을 추가해 어둠 오버레이와 자연스럽게 연결합니다.
        int outerRingStart = vertexCount;
        for (int i = 0; i <= segmentCount; i++)
        {
            float currentAngle = startAngle + (angleStep * i);
            Vector3 direction = RotateFlatForward(baseForward, currentAngle);
            float rayMaxDistance = GetRayMaxDistance(rayMaxDistances, i, fallbackMaxDistance);
            float raySoftWidth = GetRaySoftWidth(hitDistances[i], softEdgeWidth, enableSoftEdge);
            float outerDistance = GetSoftOuterDistance(hitDistances[i], rayMaxDistance, raySoftWidth, enableSoftEdge);

            _vertices[vertexCount] = direction * outerDistance;
            _uvs[vertexCount] = new Vector2(enableSoftEdge ? 1f : 0f, is360 ? 0.5f : (float)i / segmentCount);
            vertexCount++;
        }

        // 내부 삼각형 (중심 → 내부 링)
        for (int i = 0; i < segmentCount; i++)
        {
            _triangles[triangleCount++] = centerIndex;
            _triangles[triangleCount++] = innerRingStart + i;
            _triangles[triangleCount++] = innerRingStart + i + 1;
        }

        // 외부 링 삼각형 (내부 링 → 외부 링)
        for (int i = 0; i < segmentCount; i++)
        {
            int inner0 = innerRingStart + i;
            int inner1 = innerRingStart + i + 1;
            int outer0 = outerRingStart + i;
            int outer1 = outerRingStart + i + 1;

            _triangles[triangleCount++] = inner0;
            _triangles[triangleCount++] = outer0;
            _triangles[triangleCount++] = outer1;

            _triangles[triangleCount++] = inner0;
            _triangles[triangleCount++] = outer1;
            _triangles[triangleCount++] = inner1;
        }

        ApplyMesh(targetMesh, vertexCount, triangleCount);
        return true;
    }

    private void ApplyMesh(Mesh targetMesh, int vertexCount, int triangleCount)
    {
        targetMesh.Clear();
        targetMesh.SetVertices(_vertices, 0, vertexCount);
        targetMesh.SetUVs(0, _uvs, 0, vertexCount);
        targetMesh.SetTriangles(_triangles, 0, triangleCount, 0);
        targetMesh.RecalculateBounds();
    }

    private void EnsureAdditionalMesh()
    {
        if (_additionalMesh != null)
        {
            return;
        }

        _additionalMesh = new Mesh
        {
            name = "FOV_Additional_Mesh"
        };
        _additionalMesh.MarkDynamic();
    }

    private static float GetSoftOuterDistance(float hitDistance, float rayMaxDistance, float softEdgeWidth, bool enableSoftEdge)
    {
        if (!enableSoftEdge || softEdgeWidth <= 0.001f)
        {
            return hitDistance;
        }

        // 장애물에 맞은 레이는 벽 뒤가 밝아지지 않도록 확장하지 않고,
        // 실제 최대 사거리까지 열린 레이만 검은 오버레이와 자연스럽게 이어지는 여유 링을 둡니다.
        if (hitDistance < rayMaxDistance - UNBLOCKED_DISTANCE_EPSILON)
        {
            return hitDistance;
        }

        return hitDistance + (softEdgeWidth * SOFT_EDGE_OUTER_EXTENSION_MULTIPLIER);
    }

    private static float GetRaySoftWidth(float hitDistance, float softEdgeWidth, bool enableSoftEdge)
    {
        if (!enableSoftEdge || softEdgeWidth <= 0.001f)
        {
            return 0f;
        }

        return Mathf.Min(softEdgeWidth, Mathf.Max(0.1f, hitDistance * MAX_SOFT_EDGE_DISTANCE_RATIO));
    }

    private static float GetRayMaxDistance(float[] rayMaxDistances, int index, float fallbackMaxDistance)
    {
        if (rayMaxDistances == null || index >= rayMaxDistances.Length || rayMaxDistances[index] <= 0.001f)
        {
            return fallbackMaxDistance;
        }

        return rayMaxDistances[index];
    }

    private static float GetMaxDistance(float[] distances, int count)
    {
        if (distances == null || distances.Length == 0)
        {
            return 0f;
        }

        int clampedCount = Mathf.Min(count, distances.Length);
        float maxDistance = 0f;
        for (int i = 0; i < clampedCount; i++)
        {
            if (distances[i] > maxDistance)
            {
                maxDistance = distances[i];
            }
        }

        return maxDistance;
    }

    private static Vector3 GetFlatForward(Vector3 forward)
    {
        forward.y = 0f;
        if (forward.sqrMagnitude <= 0.0001f)
        {
            return Vector3.forward;
        }

        return forward.normalized;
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

    #endregion

    #region Public Methods

    public void Show()
    {
        // RenderPass 방식에서는 별도 처리 불필요
    }

    public void Hide()
    {
        FOVRenderData.ClearFOVMeshData(_owner);
        ClearAdditionalMesh();
    }

    public void Destroy()
    {
        FOVRenderData.ClearFOVMeshData(_owner);
        ClearAdditionalMesh();
        if (_mesh != null)
        {
            Object.Destroy(_mesh);
        }

        if (_additionalMesh != null)
        {
            Object.Destroy(_additionalMesh);
        }
    }

    #endregion
}
