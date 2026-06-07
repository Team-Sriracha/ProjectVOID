using ProjectVoid.SceneManagement;
using ProjectVoid.UI.Loading;
using ProjectVoid.UI.Navigation;
using UnityEngine;

namespace ProjectVoid.App
{
    /// <summary>
    /// 씬 전환 후에도 유지되는 전역 애플리케이션 서비스 루트입니다.
    /// </summary>
    [RequireComponent(typeof(LoadingScreenController))]
    [RequireComponent(typeof(SceneTransitionService))]
    [RequireComponent(typeof(GameReadinessService))]
    [RequireComponent(typeof(MenuNavigationService))]
    [RequireComponent(typeof(FishNetSceneLoadReporter))]
    public sealed class AppRoot : MonoBehaviour
    {
        #region Singleton

        private static AppRoot _instance;
        private static bool _loggedMissingRoot;

        /// <summary>
        /// 현재 활성화된 전역 애플리케이션 루트입니다.
        /// </summary>
        public static AppRoot Instance => FindExistingRoot(logIfMissing: false);

        #endregion

        #region Properties

        /// <summary>
        /// 전역 로딩 화면 컨트롤러를 반환합니다.
        /// </summary>
        public LoadingScreenController LoadingScreen { get; private set; }

        /// <summary>
        /// 씬 전환 서비스를 반환합니다.
        /// </summary>
        public SceneTransitionService SceneTransitions { get; private set; }

        /// <summary>
        /// 게임 플레이 준비 상태 대기 서비스를 반환합니다.
        /// </summary>
        public GameReadinessService GameReadiness { get; private set; }

        /// <summary>
        /// 로비/메뉴 전환 서비스를 반환합니다.
        /// </summary>
        public MenuNavigationService MenuNavigation { get; private set; }

        #endregion

        #region Unity Lifecycle

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);
            InitializeServices();
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// 씬에 배치된 전역 애플리케이션 루트를 찾아 반환합니다.
        /// </summary>
        public static AppRoot Ensure()
        {
            return FindExistingRoot(logIfMissing: true);
        }

        /// <summary>
        /// 씬에 배치된 전역 애플리케이션 루트를 찾습니다.
        /// </summary>
        public static bool TryGet(out AppRoot appRoot)
        {
            appRoot = FindExistingRoot(logIfMissing: true);
            return appRoot != null;
        }

        #endregion

        #region Initialization

        private static AppRoot FindExistingRoot(bool logIfMissing)
        {
            if (_instance != null)
            {
                return _instance;
            }

            AppRoot existingRoot = FindFirstObjectByType<AppRoot>(FindObjectsInactive.Include);
            if (existingRoot != null)
            {
                _instance = existingRoot;
                _instance.InitializeServices();
                return _instance;
            }

            if (logIfMissing && !_loggedMissingRoot)
            {
                _loggedMissingRoot = true;
                Debug.LogError("[AppRoot] 씬에 AppRoot가 없습니다. Login 씬에 AppRoot 오브젝트를 미리 배치하고 " +
                               "LoadingScreenController, SceneTransitionService, GameReadinessService, " +
                               "MenuNavigationService, FishNetSceneLoadReporter, LoadingScreenView를 연결해 주세요.");
            }

            return null;
        }

        private void InitializeServices()
        {
            LoadingScreen = GetRequiredComponent<LoadingScreenController>();
            GameReadiness = GetRequiredComponent<GameReadinessService>();
            SceneTransitions = GetRequiredComponent<SceneTransitionService>();
            MenuNavigation = GetRequiredComponent<MenuNavigationService>();
            FishNetSceneLoadReporter fishNetSceneLoadReporter = GetRequiredComponent<FishNetSceneLoadReporter>();

            LoadingScreen?.Initialize(this);
            GameReadiness?.Initialize(this);
            SceneTransitions?.Initialize(this);
            MenuNavigation?.Initialize(this);
            fishNetSceneLoadReporter?.Initialize(this);
        }

        private T GetRequiredComponent<T>() where T : Component
        {
            T component = GetComponent<T>();
            if (component != null)
            {
                return component;
            }

            Debug.LogError($"[AppRoot] 필수 컴포넌트가 없습니다. Component={typeof(T).Name}", this);
            return null;
        }

        #endregion
    }
}
