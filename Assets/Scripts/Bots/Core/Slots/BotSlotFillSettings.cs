using UnityEngine;

namespace ProjectVoid.Bots.Slots
{
    /// <summary>
    /// 일반 매치 빈 슬롯을 봇으로 채울 때 사용하는 정책 설정입니다.
    /// </summary>
    [CreateAssetMenu(fileName = "NewBotSlotFillSettings", menuName = "Project VOID/Bots/Slot Fill Settings")]
    public class BotSlotFillSettings : ScriptableObject
    {
        #region Serialized Fields

        [Header("슬롯 채우기")]
        [SerializeField] private bool _fillEmptySlots = true;
        [SerializeField] [Min(1)] private int _targetParticipantCount = 10;
        [SerializeField] [Min(0)] private int _maxBotCount = 10;

        [Header("봇 표시")]
        [SerializeField] private string _botNamePrefix = "Bot";
        [SerializeField] private BotDifficultyProfile[] _difficultyProfiles;

        #endregion

        #region Properties

        /// <summary>
        /// 빈 슬롯 채우기 기능을 사용할지 반환합니다.
        /// </summary>
        public bool FillEmptySlots => _fillEmptySlots;

        /// <summary>
        /// 목표 참가자 수를 반환합니다.
        /// </summary>
        public int TargetParticipantCount => Mathf.Max(1, _targetParticipantCount);

        /// <summary>
        /// 한 매치에 허용할 최대 봇 수를 반환합니다.
        /// </summary>
        public int MaxBotCount => Mathf.Max(0, _maxBotCount);

        /// <summary>
        /// 봇 표시 이름 접두사를 반환합니다.
        /// </summary>
        public string BotNamePrefix => string.IsNullOrWhiteSpace(_botNamePrefix) ? "Bot" : _botNamePrefix.Trim();

        #endregion

        #region Public Methods

        /// <summary>
        /// 지정한 인덱스에 사용할 난이도 프로필을 반환합니다.
        /// </summary>
        public BotDifficultyProfile GetDifficultyProfile(int botIndex)
        {
            if (_difficultyProfiles == null || _difficultyProfiles.Length == 0)
            {
                return null;
            }

            int safeIndex = Mathf.Abs(botIndex) % _difficultyProfiles.Length;
            return _difficultyProfiles[safeIndex];
        }

        /// <summary>
        /// 지정한 인덱스의 봇 표시 이름을 생성합니다.
        /// </summary>
        public string CreateDisplayName(int botIndex)
        {
            return $"{BotNamePrefix}_{Mathf.Max(1, botIndex):00}";
        }

        #endregion

        #region Unity Lifecycle

        private void OnValidate()
        {
            _targetParticipantCount = Mathf.Max(1, _targetParticipantCount);
            _maxBotCount = Mathf.Max(0, _maxBotCount);
        }

        #endregion
    }
}
