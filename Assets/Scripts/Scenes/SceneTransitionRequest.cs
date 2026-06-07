namespace ProjectVoid.SceneManagement
{
    /// <summary>
    /// 씬 전환 요청 정보입니다.
    /// </summary>
    public readonly struct SceneTransitionRequest
    {
        #region Properties

        /// <summary>
        /// 대상 라우트입니다.
        /// </summary>
        public SceneRouteId RouteId { get; }

        /// <summary>
        /// 씬 전환 옵션입니다.
        /// </summary>
        public SceneTransitionOptions Options { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// 씬 전환 요청을 생성합니다.
        /// </summary>
        public SceneTransitionRequest(SceneRouteId routeId, SceneTransitionOptions options)
        {
            RouteId = routeId;
            Options = options;
        }

        #endregion
    }
}
