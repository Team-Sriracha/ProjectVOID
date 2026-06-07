using ProjectVoid.App;
using ProjectVoid.SceneManagement;
using UnityEngine;

namespace ProjectVoid.App
{
    /// <summary>
    /// Bootstrap 씬에서 전역 서비스를 생성하고 첫 화면으로 이동합니다.
    /// </summary>
    public sealed class Bootstrapper : MonoBehaviour
    {
        #region Serialized Fields

        [Header("초기 라우트")]
        [SerializeField] private SceneRouteId _clientInitialRoute = SceneRouteId.Login;
        [SerializeField] private SceneRouteId _serverInitialRoute = SceneRouteId.ServerScene;
        [SerializeField] private bool _loadInitialRouteOnStart = true;

        #endregion

        #region Unity Lifecycle

        private async void Start()
        {
            if (!AppRoot.TryGet(out AppRoot root))
            {
                return;
            }

            if (!_loadInitialRouteOnStart)
            {
                return;
            }

            SceneRouteId routeId = Application.isBatchMode ? _serverInitialRoute : _clientInitialRoute;
            await root.SceneTransitions.GoToAsync(routeId, SceneTransitionOptions.Default);
        }

        #endregion
    }
}
