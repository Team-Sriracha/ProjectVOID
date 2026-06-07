using UnityEngine;

namespace ProjectVoid.Bots
{
    /// <summary>
    /// 봇 참가자 생성 결과입니다.
    /// </summary>
    public readonly struct BotSpawnResult
    {
        #region Properties

        public bool Success { get; }
        public GameObject BotObject { get; }
        public string Message { get; }

        #endregion

        #region Constructors

        public BotSpawnResult(bool success, GameObject botObject, string message)
        {
            Success = success;
            BotObject = botObject;
            Message = message ?? string.Empty;
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// 성공 결과를 생성합니다.
        /// </summary>
        public static BotSpawnResult CreateSuccess(GameObject botObject)
        {
            return new BotSpawnResult(true, botObject, string.Empty);
        }

        /// <summary>
        /// 실패 결과를 생성합니다.
        /// </summary>
        public static BotSpawnResult CreateFailure(string message)
        {
            return new BotSpawnResult(false, null, message);
        }

        #endregion
    }
}
