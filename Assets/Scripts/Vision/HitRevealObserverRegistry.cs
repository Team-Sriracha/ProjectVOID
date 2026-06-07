using System;
using System.Collections.Generic;
using FishNet;
using FishNet.Connection;
using FishNet.Object;
using UnityEngine;

/// <summary>
/// 피격된 대상을 공격자 팀에게 짧게 관찰 가능하게 만드는 서버 권한 임시 공개 레지스트리입니다.
/// </summary>
public static class HitRevealObserverRegistry
{
    #region Nested Types

    private readonly struct RevealKey : IEquatable<RevealKey>
    {
        public RevealKey(int objectId, int teamMask)
        {
            ObjectId = objectId;
            TeamMask = teamMask;
        }

        public int ObjectId { get; }
        public int TeamMask { get; }

        public bool Equals(RevealKey other)
        {
            return ObjectId == other.ObjectId && TeamMask == other.TeamMask;
        }

        public override bool Equals(object obj)
        {
            return obj is RevealKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (ObjectId * 397) ^ TeamMask;
            }
        }
    }

    private sealed class RevealEntry
    {
        public NetworkObject Target;
        public int TeamMask;
        public float EndTime;
    }

    #endregion

    #region Static Fields

    private static readonly Dictionary<RevealKey, RevealEntry> s_entries = new();
    private static readonly List<RevealKey> s_expiredKeys = new();
    private static bool s_isTickRegistered;

    #endregion

    #region Public Methods

    /// <summary>
    /// 지정한 팀에게 대상을 duration 동안 임시 Observer 대상으로 공개합니다.
    /// </summary>
    /// <param name="target">공개할 실제 대상 NetworkObject</param>
    /// <param name="teamMask">공개 대상 팀 마스크</param>
    /// <param name="duration">공개 시간</param>
    public static void RevealToTeam(NetworkObject target, int teamMask, float duration)
    {
        if (target == null || !target.IsSpawned)
        {
            return;
        }

        if (InstanceFinder.ServerManager == null || !InstanceFinder.ServerManager.Started)
        {
            return;
        }

        int normalizedTeamMask = VisionTeamUtility.NormalizeTeamMask(teamMask);
        if (normalizedTeamMask == 0)
        {
            return;
        }

        int objectId = target.ObjectId;
        if (objectId == NetworkObject.UNSET_OBJECTID_VALUE)
        {
            return;
        }

        EnsureExpirationTick();

        RevealKey key = new(objectId, normalizedTeamMask);
        float endTime = Time.time + Mathf.Max(0.05f, duration);
        if (s_entries.TryGetValue(key, out RevealEntry entry))
        {
            entry.Target = target;
            entry.EndTime = Mathf.Max(entry.EndTime, endTime);
        }
        else
        {
            s_entries[key] = new RevealEntry
            {
                Target = target,
                TeamMask = normalizedTeamMask,
                EndTime = endTime
            };
        }

        RebuildTargetForTeam(target, normalizedTeamMask);
    }

    /// <summary>
    /// 지정 연결이 대상의 임시 공개 대상인지 반환합니다.
    /// </summary>
    public static bool IsRevealedToConnection(NetworkObject target, NetworkConnection connection)
    {
        if (target == null || connection == null || s_entries.Count == 0)
        {
            return false;
        }

        int objectId = target.ObjectId;
        if (objectId == NetworkObject.UNSET_OBJECTID_VALUE)
        {
            return false;
        }

        int connectionTeamMask = VisionTeamUtility.NormalizeTeamMask(VisionTeamUtility.GetTeamMaskForConnection(connection));
        float now = Time.time;

        foreach (RevealEntry entry in s_entries.Values)
        {
            if (entry == null || entry.Target == null || entry.Target.ObjectId != objectId)
            {
                continue;
            }

            if (entry.EndTime <= now)
            {
                continue;
            }

            if ((entry.TeamMask & connectionTeamMask) != 0)
            {
                return true;
            }
        }

        return false;
    }

    #endregion

    #region Expiration

    private static void EnsureExpirationTick()
    {
        if (s_isTickRegistered || InstanceFinder.TimeManager == null)
        {
            return;
        }

        InstanceFinder.TimeManager.OnTick += RemoveExpiredEntries;
        s_isTickRegistered = true;
    }

    private static void RemoveExpiredEntries()
    {
        if (s_entries.Count == 0)
        {
            return;
        }

        float now = Time.time;
        s_expiredKeys.Clear();

        foreach (KeyValuePair<RevealKey, RevealEntry> pair in s_entries)
        {
            RevealEntry entry = pair.Value;
            if (entry == null || entry.Target == null || !entry.Target.IsSpawned || entry.EndTime <= now)
            {
                s_expiredKeys.Add(pair.Key);
            }
        }

        for (int i = 0; i < s_expiredKeys.Count; i++)
        {
            RevealKey key = s_expiredKeys[i];
            if (!s_entries.TryGetValue(key, out RevealEntry entry))
            {
                continue;
            }

            s_entries.Remove(key);

            if (entry?.Target != null && entry.Target.IsSpawned)
            {
                RebuildTargetForTeam(entry.Target, entry.TeamMask);
            }
        }
    }

    private static void RebuildTargetForTeam(NetworkObject target, int teamMask)
    {
        if (target == null ||
            InstanceFinder.ServerManager == null ||
            !InstanceFinder.ServerManager.Started)
        {
            return;
        }

        foreach (NetworkConnection connection in InstanceFinder.ServerManager.Clients.Values)
        {
            if (connection == null)
            {
                continue;
            }

            int connectionTeamMask = VisionTeamUtility.NormalizeTeamMask(VisionTeamUtility.GetTeamMaskForConnection(connection));
            if ((connectionTeamMask & teamMask) == 0)
            {
                continue;
            }

            InstanceFinder.ServerManager.Objects.RebuildObservers(target, connection, timedOnly: false);
        }
    }

    #endregion
}
