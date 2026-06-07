using System;

namespace ProjectVoid.Bots.Runtime
{
    /// <summary>
    /// 봇 표시 이름을 게스트 플레이어와 같은 형식으로 생성합니다.
    /// </summary>
    public static class BotGuestNameResolver
    {
        #region Public Methods

        /// <summary>
        /// 봇 인덱스와 매치 시드로 게스트형 표시 정보를 생성합니다.
        /// </summary>
        /// <param name="botIndex">봇 생성 순서입니다.</param>
        /// <param name="matchSeed">매치별 시드입니다.</param>
        /// <param name="displayName">생성된 표시 이름입니다.</param>
        /// <param name="guestId">생성된 게스트 ID입니다.</param>
        public static void BuildGuestLikeIdentity(int botIndex, string matchSeed, out string displayName, out string guestId)
        {
            string seed = string.IsNullOrWhiteSpace(matchSeed) ? Guid.NewGuid().ToString("N") : matchSeed.Trim();
            string suffix = GetSafeSuffix($"{seed}{botIndex:00}", 4);
            guestId = $"G-BOT{suffix}".ToUpperInvariant();
            displayName = $"Guest_{GetSafeSuffix(guestId, 4)}";
        }

        #endregion

        #region Helper Methods

        private static string GetSafeSuffix(string value, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "0000";
            }

            string normalized = value.Trim().Replace("-", string.Empty).Replace("_", string.Empty);
            return normalized.Length <= maxLength
                ? normalized.ToUpperInvariant()
                : normalized[^maxLength..].ToUpperInvariant();
        }

        #endregion
    }
}
