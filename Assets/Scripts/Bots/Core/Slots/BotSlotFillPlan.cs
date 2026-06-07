namespace ProjectVoid.Bots.Slots
{
    /// <summary>
    /// 일반 매치 빈 슬롯을 봇으로 채우기 위해 계산된 계획입니다.
    /// </summary>
    public readonly struct BotSlotFillPlan
    {
        #region Properties

        /// <summary>
        /// 현재 사람 플레이어 수를 반환합니다.
        /// </summary>
        public int HumanPlayerCount { get; }

        /// <summary>
        /// 이미 존재하는 봇 수를 반환합니다.
        /// </summary>
        public int ExistingBotCount { get; }

        /// <summary>
        /// 목표 참가자 수를 반환합니다.
        /// </summary>
        public int TargetParticipantCount { get; }

        /// <summary>
        /// 새로 생성해야 하는 봇 수를 반환합니다.
        /// </summary>
        public int RequiredBotCount { get; }

        /// <summary>
        /// 생성할 봇이 있는지 반환합니다.
        /// </summary>
        public bool HasBotsToSpawn => RequiredBotCount > 0;

        #endregion

        #region Constructors

        /// <summary>
        /// 슬롯 채우기 계획을 생성합니다.
        /// </summary>
        public BotSlotFillPlan(
            int humanPlayerCount,
            int existingBotCount,
            int targetParticipantCount,
            int requiredBotCount)
        {
            HumanPlayerCount = UnityEngine.Mathf.Max(0, humanPlayerCount);
            ExistingBotCount = UnityEngine.Mathf.Max(0, existingBotCount);
            TargetParticipantCount = UnityEngine.Mathf.Max(0, targetParticipantCount);
            RequiredBotCount = UnityEngine.Mathf.Max(0, requiredBotCount);
        }

        #endregion
    }
}
