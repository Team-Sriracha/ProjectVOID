using ProjectVoid.SceneManagement;
using ProjectVoid.UI.Loading;

namespace ProjectVoid.UI.Navigation
{
    /// <summary>
    /// 메뉴 라우트와 로딩 정책을 정의합니다.
    /// </summary>
    public sealed class MenuDefinition
    {
        #region Properties

        /// <summary>
        /// 메뉴 라우트 식별자입니다.
        /// </summary>
        public MenuRouteId MenuRouteId { get; }

        /// <summary>
        /// 연결된 씬 라우트입니다.
        /// </summary>
        public SceneRouteId SceneRouteId { get; }

        /// <summary>
        /// 전체 로딩 오버레이 사용 여부입니다.
        /// </summary>
        public bool UseFullScreenLoading { get; }

        /// <summary>
        /// 로딩 프리셋입니다.
        /// </summary>
        public LoadingPreset LoadingPreset { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// 메뉴 정의를 생성합니다.
        /// </summary>
        public MenuDefinition(MenuRouteId menuRouteId, SceneRouteId sceneRouteId, bool useFullScreenLoading, LoadingPreset loadingPreset)
        {
            MenuRouteId = menuRouteId;
            SceneRouteId = sceneRouteId;
            UseFullScreenLoading = useFullScreenLoading;
            LoadingPreset = loadingPreset;
        }

        #endregion
    }
}
