using System.Collections.Generic;
using UnityEngine;

namespace ProjectVoid.Bots.Slots
{
    /// <summary>
    /// 현재 참가자 수를 기준으로 일반 매치에 추가할 봇 수와 스폰 요청을 계산합니다.
    /// </summary>
    public static class BotSlotFillPlanner
    {
        #region Public Methods

        /// <summary>
        /// 현재 사람/봇 참가자 수를 기반으로 추가 봇 생성 계획을 계산합니다.
        /// </summary>
        public static BotSlotFillPlan CreatePlan(
            int humanPlayerCount,
            int existingBotCount,
            BotSlotFillSettings settings)
        {
            if (settings == null || !settings.FillEmptySlots)
            {
                return new BotSlotFillPlan(
                    humanPlayerCount,
                    existingBotCount,
                    humanPlayerCount + existingBotCount,
                    0);
            }

            int safeHumanCount = Mathf.Max(0, humanPlayerCount);
            int safeExistingBotCount = Mathf.Max(0, existingBotCount);
            int occupiedSlots = safeHumanCount + safeExistingBotCount;
            int missingParticipants = Mathf.Max(0, settings.TargetParticipantCount - occupiedSlots);
            int remainingBotCapacity = Mathf.Max(0, settings.MaxBotCount - safeExistingBotCount);
            int requiredBotCount = Mathf.Min(missingParticipants, remainingBotCapacity);

            return new BotSlotFillPlan(
                safeHumanCount,
                safeExistingBotCount,
                settings.TargetParticipantCount,
                requiredBotCount);
        }

        /// <summary>
        /// 계산된 슬롯 채우기 계획을 실제 봇 스폰 요청 목록으로 변환합니다.
        /// </summary>
        public static List<BotSpawnRequest> CreateSpawnRequests(
            BotSlotFillPlan plan,
            BotSlotFillSettings settings,
            BotRuntimeMode runtimeMode,
            IReadOnlyList<Vector3> spawnPositions)
        {
            List<BotSpawnRequest> requests = new(plan.RequiredBotCount);
            if (!plan.HasBotsToSpawn || settings == null)
            {
                return requests;
            }

            for (int i = 0; i < plan.RequiredBotCount; i++)
            {
                int botIndex = plan.ExistingBotCount + i + 1;
                Vector3 spawnPosition = GetSpawnPosition(spawnPositions, i);
                BotDifficultyProfile difficultyProfile = settings.GetDifficultyProfile(botIndex);

                requests.Add(new BotSpawnRequest(
                    settings.CreateDisplayName(botIndex),
                    spawnPosition,
                    Quaternion.identity,
                    difficultyProfile,
                    runtimeMode));
            }

            return requests;
        }

        #endregion

        #region Helper Methods

        private static Vector3 GetSpawnPosition(IReadOnlyList<Vector3> spawnPositions, int index)
        {
            if (spawnPositions == null || spawnPositions.Count == 0)
            {
                return Vector3.zero;
            }

            return spawnPositions[Mathf.Abs(index) % spawnPositions.Count];
        }

        #endregion
    }
}
