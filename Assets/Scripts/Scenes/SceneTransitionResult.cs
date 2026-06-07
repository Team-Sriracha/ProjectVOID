namespace ProjectVoid.SceneManagement
{
    /// <summary>
    /// 씬 전환 결과입니다.
    /// </summary>
    public readonly struct SceneTransitionResult
    {
        #region Properties

        /// <summary>
        /// 전환 성공 여부입니다.
        /// </summary>
        public bool Success { get; }

        /// <summary>
        /// 전환된 라우트입니다.
        /// </summary>
        public SceneRouteId RouteId { get; }

        /// <summary>
        /// 실패 시 오류 메시지입니다.
        /// </summary>
        public string ErrorMessage { get; }

        #endregion

        #region Constructors

        private SceneTransitionResult(bool success, SceneRouteId routeId, string errorMessage)
        {
            Success = success;
            RouteId = routeId;
            ErrorMessage = errorMessage ?? string.Empty;
        }

        #endregion

        #region Factory Methods

        /// <summary>
        /// 성공 결과를 생성합니다.
        /// </summary>
        public static SceneTransitionResult Succeeded(SceneRouteId routeId)
        {
            return new SceneTransitionResult(true, routeId, string.Empty);
        }

        /// <summary>
        /// 실패 결과를 생성합니다.
        /// </summary>
        public static SceneTransitionResult Failed(SceneRouteId routeId, string errorMessage)
        {
            return new SceneTransitionResult(false, routeId, errorMessage);
        }

        #endregion
    }
}
