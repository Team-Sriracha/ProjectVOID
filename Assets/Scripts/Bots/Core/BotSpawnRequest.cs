using UnityEngine;

namespace ProjectVoid.Bots
{
    /// <summary>
    /// 봇 참가자 생성을 요청할 때 사용하는 데이터입니다.
    /// </summary>
    public readonly struct BotSpawnRequest
    {
        #region Properties

        public string DisplayName { get; }
        public Vector3 Position { get; }
        public Quaternion Rotation { get; }
        public BotDifficultyProfile DifficultyProfile { get; }
        public BotRuntimeMode RuntimeMode { get; }

        #endregion

        #region Constructors

        public BotSpawnRequest(
            string displayName,
            Vector3 position,
            Quaternion rotation,
            BotDifficultyProfile difficultyProfile,
            BotRuntimeMode runtimeMode)
        {
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? "Bot" : displayName.Trim();
            Position = position;
            Rotation = rotation;
            DifficultyProfile = difficultyProfile;
            RuntimeMode = runtimeMode;
        }

        #endregion
    }
}
