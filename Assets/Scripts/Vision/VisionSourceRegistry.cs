using System;
using System.Collections.Generic;
using FishNet.Object;
using UnityEngine;

/// <summary>
/// 서버 Observer 판정에서 사용할 서버 권한 시야원 목록을 관리합니다.
/// 클라이언트 표현용 시야원은 VisionManager가 별도로 관리합니다.
/// </summary>
public static class VisionSourceRegistry
{
    #region Constants

    private const int PROBE_COUNT = 9;
    private const float FULL_CIRCLE_ANGLE = 359f;
    private const float SPATIAL_CELL_SIZE = 12f;

    #endregion

    #region Types

    private readonly struct VisibilityCacheKey : IEquatable<VisibilityCacheKey>
    {
        public VisibilityCacheKey(int objectId, int teamMask)
        {
            ObjectId = objectId;
            TeamMask = teamMask;
        }

        private int ObjectId { get; }
        private int TeamMask { get; }

        public bool Equals(VisibilityCacheKey other)
        {
            return ObjectId == other.ObjectId && TeamMask == other.TeamMask;
        }

        public override bool Equals(object obj)
        {
            return obj is VisibilityCacheKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (ObjectId * 397) ^ TeamMask;
            }
        }
    }

    #endregion

    #region Static Fields

    private static readonly List<VisionSource> s_sources = new();
    private static readonly Vector3[] s_probeBuffer = new Vector3[PROBE_COUNT];
    private static readonly Dictionary<Vector2Int, List<VisionSource>> s_sourcesByCell = new();
    private static readonly HashSet<VisionSource> s_candidateSources = new();
    private static readonly Dictionary<VisibilityCacheKey, bool> s_visibilityCache = new();
    private static bool s_spatialIndexDirty = true;
    private static int s_spatialIndexFrame = -1;
    private static int s_visibilityCacheFrame = -1;
    private static float s_maxSourceReach;

    #endregion

    #region Public Methods

    /// <summary>
    /// 서버 권한 시야원을 등록합니다.
    /// </summary>
    public static void Register(VisionSource source)
    {
        if (source == null || s_sources.Contains(source))
        {
            return;
        }

        s_sources.Add(source);
        MarkDirty();
    }

    /// <summary>
    /// 서버 권한 시야원을 해제합니다.
    /// </summary>
    public static void Unregister(VisionSource source)
    {
        if (source == null)
        {
            return;
        }

        if (s_sources.Remove(source))
        {
            MarkDirty();
        }
    }

    /// <summary>
    /// 시야원 파라미터가 바뀌었음을 알려 서버 판정 캐시를 무효화합니다.
    /// </summary>
    public static void MarkDirty()
    {
        s_spatialIndexDirty = true;
        s_visibilityCache.Clear();
        s_visibilityCacheFrame = Time.frameCount;
    }

    /// <summary>
    /// 네트워크 오브젝트가 해당 팀 시야 안에 있는지 반환합니다.
    /// </summary>
    public static bool IsNetworkObjectVisibleToTeam(NetworkObject networkObject, int teamMask)
    {
        if (networkObject == null)
        {
            return false;
        }

        int normalizedTeamMask = VisionTeamUtility.NormalizeTeamMask(teamMask);
        EnsureVisibilityCacheFrame();

        int objectId = networkObject.ObjectId != NetworkObject.UNSET_OBJECTID_VALUE
            ? networkObject.ObjectId
            : networkObject.GetInstanceID();
        VisibilityCacheKey cacheKey = new(objectId, normalizedTeamMask);
        if (s_visibilityCache.TryGetValue(cacheKey, out bool cachedResult))
        {
            return cachedResult;
        }

        if (!TryGetObjectBounds(networkObject.gameObject, out Bounds bounds, out Collider collider))
        {
            bounds = new Bounds(networkObject.transform.position, Vector3.one);
        }

        bool result = IsBoundsVisibleToTeam(bounds, collider, normalizedTeamMask);
        s_visibilityCache[cacheKey] = result;
        return result;
    }

    /// <summary>
    /// 바운드가 해당 팀 시야 안에 있는지 반환합니다.
    /// </summary>
    public static bool IsBoundsVisibleToTeam(Bounds bounds, Collider collider, int teamMask)
    {
        int normalizedTeamMask = VisionTeamUtility.NormalizeTeamMask(teamMask);
        int probeCount = FillProbeBuffer(bounds);
        CollectCandidateSources(bounds);

        foreach (VisionSource source in s_candidateSources)
        {
            if (source == null || !source.IsRelevantForTeam(normalizedTeamMask) || !CanSourcePossiblyReachBounds(source, bounds))
            {
                continue;
            }

            for (int probeIndex = 0; probeIndex < probeCount; probeIndex++)
            {
                if (VisionServerValidator.CanSourceSeePoint(source, s_probeBuffer[probeIndex], normalizedTeamMask))
                {
                    return true;
                }
            }

            if (collider != null &&
                VisionServerValidator.CanSourceSeePoint(source, collider.ClosestPoint(bounds.center), normalizedTeamMask))
            {
                return true;
            }
        }

        return false;
    }

    #endregion

    #region Spatial Index

    private static void CollectCandidateSources(Bounds bounds)
    {
        EnsureSpatialIndex();
        s_candidateSources.Clear();

        if (s_sourcesByCell.Count == 0 || s_maxSourceReach <= 0f)
        {
            return;
        }

        Vector3 min = bounds.min - new Vector3(s_maxSourceReach, 0f, s_maxSourceReach);
        Vector3 max = bounds.max + new Vector3(s_maxSourceReach, 0f, s_maxSourceReach);
        Vector2Int minCell = WorldToCell(min);
        Vector2Int maxCell = WorldToCell(max);

        for (int x = minCell.x; x <= maxCell.x; x++)
        {
            for (int z = minCell.y; z <= maxCell.y; z++)
            {
                if (!s_sourcesByCell.TryGetValue(new Vector2Int(x, z), out List<VisionSource> cellSources))
                {
                    continue;
                }

                for (int i = 0; i < cellSources.Count; i++)
                {
                    VisionSource source = cellSources[i];
                    if (source != null)
                    {
                        s_candidateSources.Add(source);
                    }
                }
            }
        }
    }

    private static void EnsureSpatialIndex()
    {
        int frame = Time.frameCount;
        if (!s_spatialIndexDirty && s_spatialIndexFrame == frame)
        {
            return;
        }

        RebuildSpatialIndex(frame);
    }

    private static void RebuildSpatialIndex(int frame)
    {
        s_sourcesByCell.Clear();
        s_maxSourceReach = 0f;

        for (int i = s_sources.Count - 1; i >= 0; i--)
        {
            VisionSource source = s_sources[i];
            if (source == null)
            {
                s_sources.RemoveAt(i);
                continue;
            }

            if (!source.IsActive)
            {
                continue;
            }

            Vector2Int cell = WorldToCell(source.Position);
            if (!s_sourcesByCell.TryGetValue(cell, out List<VisionSource> cellSources))
            {
                cellSources = new List<VisionSource>();
                s_sourcesByCell.Add(cell, cellSources);
            }

            cellSources.Add(source);
            s_maxSourceReach = Mathf.Max(s_maxSourceReach, Mathf.Max(0f, source.Range + source.InterestPadding));
        }

        s_spatialIndexFrame = frame;
        s_spatialIndexDirty = false;
    }

    private static Vector2Int WorldToCell(Vector3 position)
    {
        return new Vector2Int(
            Mathf.FloorToInt(position.x / SPATIAL_CELL_SIZE),
            Mathf.FloorToInt(position.z / SPATIAL_CELL_SIZE));
    }

    private static void EnsureVisibilityCacheFrame()
    {
        int frame = Time.frameCount;
        if (s_visibilityCacheFrame == frame)
        {
            return;
        }

        s_visibilityCache.Clear();
        s_visibilityCacheFrame = frame;
    }

    #endregion

    #region Helper Methods

    private static bool TryGetObjectBounds(GameObject gameObject, out Bounds bounds, out Collider collider)
    {
        bounds = default;
        collider = null;

        if (gameObject == null)
        {
            return false;
        }

        collider = gameObject.GetComponentInChildren<Collider>();
        if (collider != null)
        {
            bounds = collider.bounds;
            return true;
        }

        Renderer renderer = gameObject.GetComponentInChildren<Renderer>();
        if (renderer != null)
        {
            bounds = renderer.bounds;
            return true;
        }

        return false;
    }

    private static int FillProbeBuffer(Bounds bounds)
    {
        Vector3 center = bounds.center;
        Vector3 min = bounds.min;
        Vector3 max = bounds.max;

        s_probeBuffer[0] = center;
        s_probeBuffer[1] = new Vector3(min.x, center.y, min.z);
        s_probeBuffer[2] = new Vector3(max.x, center.y, min.z);
        s_probeBuffer[3] = new Vector3(min.x, center.y, max.z);
        s_probeBuffer[4] = new Vector3(max.x, center.y, max.z);
        s_probeBuffer[5] = new Vector3(center.x, min.y, center.z);
        s_probeBuffer[6] = new Vector3(center.x, max.y, center.z);
        s_probeBuffer[7] = new Vector3(min.x, max.y, min.z);
        s_probeBuffer[8] = new Vector3(max.x, max.y, max.z);
        return PROBE_COUNT;
    }

    private static bool CanSourcePossiblyReachBounds(VisionSource source, Bounds bounds)
    {
        Vector3 closest = bounds.ClosestPoint(source.Position);
        Vector3 offset = closest - source.Position;
        offset.y = 0f;

        float range = Mathf.Max(0f, source.Range + source.InterestPadding);
        if (offset.sqrMagnitude > range * range)
        {
            return false;
        }

        if (source.Angle >= FULL_CIRCLE_ANGLE || offset.sqrMagnitude <= 0.0001f)
        {
            return true;
        }

        return IsWithinHorizontalAngle(source.Forward, bounds.center - source.Position, source.Angle * 0.5f + 12f);
    }

    private static bool IsWithinHorizontalAngle(Vector3 forward, Vector3 offset, float halfAngleDegrees)
    {
        Vector3 flatForward = forward;
        flatForward.y = 0f;
        if (flatForward.sqrMagnitude <= 0.0001f)
        {
            flatForward = Vector3.forward;
        }

        Vector3 flatOffset = offset;
        flatOffset.y = 0f;
        if (flatOffset.sqrMagnitude <= 0.0001f)
        {
            return true;
        }

        float dot = Vector3.Dot(flatForward.normalized, flatOffset.normalized);
        float threshold = Mathf.Cos(Mathf.Clamp(halfAngleDegrees, 0f, 180f) * Mathf.Deg2Rad);
        return dot >= threshold;
    }

    #endregion
}
