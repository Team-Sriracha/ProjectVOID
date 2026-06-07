using System.Collections.Generic;
using FishNet.Managing.Scened;
using ProjectVoid.App;
using UnityEngine;
using UnityEngine.SceneManagement;
using FishNetNetworkManager = FishNet.Managing.NetworkManager;
using FishNetSceneManager = FishNet.Managing.Scened.SceneManager;

namespace ProjectVoid.SceneManagement
{
    /// <summary>
    /// FishNet 씬 로딩 이벤트를 전역 로딩 화면 진행률로 변환합니다.
    /// </summary>
    public sealed class FishNetSceneLoadReporter : MonoBehaviour
    {
        #region Private Fields

        private AppRoot _appRoot;
        private bool _isSubscribed;
        private FishNetSceneManager _subscribedSceneManager;

        #endregion

        #region Unity Lifecycle

        private void OnEnable()
        {
            TrySubscribe();
        }

        private void Update()
        {
            if (!_isSubscribed)
            {
                TrySubscribe();
            }
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// FishNet SceneManager 이벤트 구독을 보장합니다.
        /// </summary>
        public void Initialize(AppRoot appRoot)
        {
            _appRoot = appRoot;
            TrySubscribe();
        }

        #endregion

        #region Event Handling

        private void OnLoadStart(SceneLoadStartEventArgs args)
        {
            if (ShouldIgnoreForUi())
            {
                return;
            }

            if (!EnsureAppRoot())
            {
                return;
            }

            if (_appRoot.GameReadiness.HasActiveGameLoading)
            {
                _appRoot.GameReadiness.ReportNetworkSceneProgress(0f);
            }
        }

        private void OnLoadPercentChange(SceneLoadPercentEventArgs args)
        {
            if (ShouldIgnoreForUi())
            {
                return;
            }

            if (!EnsureAppRoot())
            {
                return;
            }

            if (_appRoot.GameReadiness.HasActiveGameLoading)
            {
                _appRoot.GameReadiness.ReportNetworkSceneProgress(args.Percent);
            }
        }

        private void OnLoadEnd(SceneLoadEndEventArgs args)
        {
            if (ShouldIgnoreForUi())
            {
                return;
            }

            if (!EnsureAppRoot())
            {
                return;
            }

            bool loadedGamePlay = ContainsLoadedScene(args.LoadedScenes, "GamePlay");
            if (loadedGamePlay)
            {
                _appRoot.GameReadiness.StartReadinessWait(false);
            }
        }

        #endregion

        #region Private Methods

        private void TrySubscribe()
        {
            if (_isSubscribed || ShouldIgnoreForUi())
            {
                return;
            }

            FishNetSceneManager sceneManager = TryGetFishNetSceneManager();
            if (sceneManager == null)
            {
                return;
            }

            sceneManager.OnLoadStart += OnLoadStart;
            sceneManager.OnLoadPercentChange += OnLoadPercentChange;
            sceneManager.OnLoadEnd += OnLoadEnd;
            _subscribedSceneManager = sceneManager;
            _isSubscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_isSubscribed || _subscribedSceneManager == null)
            {
                _isSubscribed = false;
                _subscribedSceneManager = null;
                return;
            }

            _subscribedSceneManager.OnLoadStart -= OnLoadStart;
            _subscribedSceneManager.OnLoadPercentChange -= OnLoadPercentChange;
            _subscribedSceneManager.OnLoadEnd -= OnLoadEnd;
            _subscribedSceneManager = null;
            _isSubscribed = false;
        }

        private bool EnsureAppRoot()
        {
            if (_appRoot != null)
            {
                return true;
            }

            return AppRoot.TryGet(out _appRoot);
        }

        private static bool ContainsLoadedScene(Scene[] scenes, string sceneName)
        {
            if (scenes == null || scenes.Length == 0 || string.IsNullOrWhiteSpace(sceneName))
            {
                return false;
            }

            for (int i = 0; i < scenes.Length; i++)
            {
                if (string.Equals(scenes[i].name, sceneName, System.StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static FishNetSceneManager TryGetFishNetSceneManager()
        {
            IReadOnlyList<FishNetNetworkManager> networkManagers = FishNetNetworkManager.Instances;
            if (networkManagers == null || networkManagers.Count == 0)
            {
                return null;
            }

            for (int i = 0; i < networkManagers.Count; i++)
            {
                FishNetNetworkManager networkManager = networkManagers[i];
                if (networkManager != null && networkManager.SceneManager != null)
                {
                    return networkManager.SceneManager;
                }
            }

            return null;
        }

        private static bool ShouldIgnoreForUi()
        {
            return Application.isBatchMode;
        }

        #endregion
    }
}
