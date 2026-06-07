using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// FOV 마스크/시각 메시의 현재 프레임 렌더 데이터를 공유합니다.
/// 패스가 직접 정적 상태를 소유하지 않도록 분리한 저장소입니다.
/// </summary>
public static class FOVRenderData
{
    #region Types

    public readonly struct FOVMeshRenderEntry
    {
        public FOVMeshRenderEntry(Mesh mesh, Matrix4x4 visualMatrix, float viewRadius)
            : this(mesh, visualMatrix, viewRadius, Vector3.forward, 360f)
        {
        }

        public FOVMeshRenderEntry(Mesh mesh, Matrix4x4 visualMatrix, float viewRadius, Vector3 forward, float viewAngle)
        {
            Mesh = mesh;
            VisualMatrix = visualMatrix;
            ViewRadius = viewRadius;
            Forward = ResolveFlatForward(forward);
            ViewAngle = Mathf.Clamp(viewAngle, 0f, 360f);
        }

        public Mesh Mesh { get; }
        public Matrix4x4 VisualMatrix { get; }
        public float ViewRadius { get; }
        public Vector3 Forward { get; }
        public float ViewAngle { get; }
        public bool IsValid => Mesh != null;
    }

    #endregion

    #region Static Fields

    private static Mesh s_fovMesh;
    private static object s_fovOwner;
    private static Matrix4x4 s_fovVisualMatrix;
    private static bool s_hasFovData;
    private static float s_fovViewRadius;
    private static Vector3 s_fovForward = Vector3.forward;
    private static float s_fovViewAngle = 360f;
    private static readonly Dictionary<object, FOVMeshRenderEntry> s_additionalFovMeshes = new();

    #endregion

    #region Properties

    public static bool HasFOVMeshData => (s_hasFovData && s_fovMesh != null) || HasAdditionalFOVMeshData();
    public static Mesh FOVMesh => s_fovMesh;
    public static Matrix4x4 FOVVisualMatrix => s_fovVisualMatrix;
    public static float FOVViewRadius => s_fovViewRadius;

    #endregion

    #region Public Methods

    public static void SetFOVMeshData(Mesh mesh, Matrix4x4 visualMatrix)
    {
        SetFOVMeshData(null, mesh, visualMatrix, 0f, Vector3.forward, 360f);
    }

    public static void SetFOVMeshData(Mesh mesh, Matrix4x4 visualMatrix, float viewRadius)
    {
        SetFOVMeshData(null, mesh, visualMatrix, viewRadius, Vector3.forward, 360f);
    }

    public static void SetFOVMeshData(Mesh mesh, Matrix4x4 visualMatrix, float viewRadius, Vector3 forward, float viewAngle)
    {
        SetFOVMeshData(null, mesh, visualMatrix, viewRadius, forward, viewAngle);
    }

    public static void SetFOVMeshData(object owner, Mesh mesh, Matrix4x4 visualMatrix, float viewRadius, Vector3 forward, float viewAngle)
    {
        s_fovMesh = mesh;
        s_fovOwner = owner;
        s_fovVisualMatrix = visualMatrix;
        s_fovViewRadius = Mathf.Max(0f, viewRadius);
        s_fovForward = ResolveFlatForward(forward);
        s_fovViewAngle = Mathf.Clamp(viewAngle, 0f, 360f);
        s_hasFovData = mesh != null;
    }

    public static void ClearFOVMeshData()
    {
        ClearFOVMeshDataInternal();
    }

    public static void ClearFOVMeshData(object owner)
    {
        if (owner == null || s_fovOwner != owner)
        {
            return;
        }

        ClearFOVMeshDataInternal();
    }

    private static void ClearFOVMeshDataInternal()
    {
        s_fovMesh = null;
        s_fovOwner = null;
        s_fovVisualMatrix = Matrix4x4.identity;
        s_fovViewRadius = 0f;
        s_fovForward = Vector3.forward;
        s_fovViewAngle = 360f;
        s_hasFovData = false;
    }

    /// <summary>
    /// 로컬 플레이어 FOV 외에 보안 카메라 같은 추가 시야 메시를 등록합니다.
    /// </summary>
    public static void SetAdditionalFOVMesh(
        object owner,
        Mesh mesh,
        Matrix4x4 visualMatrix,
        float viewRadius)
    {
        SetAdditionalFOVMesh(owner, mesh, visualMatrix, viewRadius, Vector3.forward, 360f);
    }

    public static void SetAdditionalFOVMesh(
        object owner,
        Mesh mesh,
        Matrix4x4 visualMatrix,
        float viewRadius,
        Vector3 forward,
        float viewAngle)
    {
        if (owner == null)
        {
            return;
        }

        if (mesh == null)
        {
            s_additionalFovMeshes.Remove(owner);
            return;
        }

        s_additionalFovMeshes[owner] = new FOVMeshRenderEntry(
            mesh,
            visualMatrix,
            Mathf.Max(0f, viewRadius),
            forward,
            viewAngle);
    }

    /// <summary>
    /// 등록된 추가 시야 메시를 제거합니다.
    /// </summary>
    public static void RemoveAdditionalFOVMesh(object owner)
    {
        if (owner == null)
        {
            return;
        }

        s_additionalFovMeshes.Remove(owner);
    }

    /// <summary>
    /// 현재 렌더 가능한 모든 FOV 메시를 대상 리스트에 복사합니다.
    /// </summary>
    public static void CopyRenderEntries(List<FOVMeshRenderEntry> entries)
    {
        if (entries == null)
        {
            return;
        }

        entries.Clear();

        if (s_hasFovData && s_fovMesh != null)
        {
            entries.Add(new FOVMeshRenderEntry(
                s_fovMesh,
                s_fovVisualMatrix,
                s_fovViewRadius,
                s_fovForward,
                s_fovViewAngle));
        }

        foreach (FOVMeshRenderEntry entry in s_additionalFovMeshes.Values)
        {
            if (entry.IsValid)
            {
                entries.Add(entry);
            }
        }
    }

    #endregion

    #region Helper Methods

    private static bool HasAdditionalFOVMeshData()
    {
        foreach (FOVMeshRenderEntry entry in s_additionalFovMeshes.Values)
        {
            if (entry.IsValid)
            {
                return true;
            }
        }

        return false;
    }

    private static Vector3 ResolveFlatForward(Vector3 forward)
    {
        forward.y = 0f;
        if (forward.sqrMagnitude <= 0.0001f)
        {
            return Vector3.forward;
        }

        return forward.normalized;
    }

    #endregion
}
