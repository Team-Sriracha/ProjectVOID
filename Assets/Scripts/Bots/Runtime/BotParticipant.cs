using UnityEngine;

namespace ProjectVoid.Bots.Runtime
{
    /// <summary>
    /// 실제 플레이어 슬롯을 대체하는 서버 권한 봇 참가자 표식입니다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BotParticipant : MonoBehaviour
    {
        #region Properties

        /// <summary>
        /// 매치 내부에서 표시할 봇 이름입니다.
        /// </summary>
        public string DisplayName { get; private set; } = "Guest_0000";

        /// <summary>
        /// 게스트 플레이어와 동일한 표시 규칙에 사용할 게스트 ID입니다.
        /// </summary>
        public string GuestId { get; private set; } = "G-BOT0000";

        /// <summary>
        /// 플레이어 스폰 슬롯 인덱스입니다.
        /// </summary>
        public int SlotIndex { get; private set; } = -1;

        #endregion

        #region Initialization

        /// <summary>
        /// 봇 참가자 표시 정보를 초기화합니다.
        /// </summary>
        /// <param name="displayName">표시 이름입니다.</param>
        /// <param name="guestId">게스트 ID입니다.</param>
        /// <param name="slotIndex">스폰 슬롯 인덱스입니다.</param>
        public void Initialize(string displayName, string guestId, int slotIndex)
        {
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? "Guest_0000" : displayName.Trim();
            GuestId = string.IsNullOrWhiteSpace(guestId) ? "G-BOT0000" : guestId.Trim().ToUpperInvariant();
            SlotIndex = slotIndex;
        }

        #endregion
    }
}
