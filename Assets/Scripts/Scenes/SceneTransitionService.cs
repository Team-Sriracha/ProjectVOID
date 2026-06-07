using System;
using System.Threading;
using System.Threading.Tasks;
using FishNet.Managing.Scened;
using ProjectVoid.App;
using ProjectVoid.UI.Loading;
using UnityEngine;

namespace ProjectVoid.SceneManagement
{
    /// <summary>
    /// 프로젝트의 모든 씬 전환을 중앙에서 관리합니다.
    /// </summary>
    public sealed class SceneTransitionService : MonoBehaviour, ILoadingProgress
    {
        #region Private Fields

        private readonly SceneCatalog _sceneCatalog = new SceneCatalog();
        private readonly LocalSceneTransitionDriver _localDriver = new LocalSceneTransitionDriver();
        private readonly NetworkSceneTransitionDriver _networkDriver = new NetworkSceneTransitionDriver();
        private AppRoot _appRoot;
        private CancellationTokenSource _transitionCancellation;
        private int _loadingRequestId;
        private bool _isTransitioning;
        private SceneRouteId _currentRoute = SceneRouteId.Bootstrap;

        #endregion

        #region Properties

        /// <summary>
        /// 씬 카탈로그입니다.
        /// </summary>
        public SceneCatalog SceneCatalog => _sceneCatalog;

        /// <summary>
        /// 현재 씬 전환 중인지 여부입니다.
        /// </summary>
        public bool IsTransitioning => _isTransitioning;

        /// <summary>
        /// 현재 라우트입니다.
        /// </summary>
        public SceneRouteId CurrentRoute => _currentRoute;

        #endregion

        #region Initialization

        /// <summary>
        /// 서비스를 초기화합니다.
        /// </summary>
        public void Initialize(AppRoot appRoot)
        {
            _appRoot = appRoot;
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// 지정된 라우트로 전환합니다.
        /// </summary>
        public async Task<SceneTransitionResult> GoToAsync(SceneRouteId routeId, SceneTransitionOptions options, CancellationToken cancellationToken = default)
        {
            if (_isTransitioning)
            {
                Debug.LogWarning($"[SceneTransitionService] 이미 씬 전환 중입니다. 요청을 무시합니다. Route={routeId}");
                return SceneTransitionResult.Failed(routeId, "이미 씬 전환 중입니다.");
            }

            SceneDefinition definition;
            try
            {
                definition = _sceneCatalog.GetDefinition(routeId);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SceneTransitionService] 라우트 조회 실패: {ex.Message}");
                return SceneTransitionResult.Failed(routeId, ex.Message);
            }

            _isTransitioning = true;
            _transitionCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _loadingRequestId = _appRoot.LoadingScreen.BeginLoading(ResolvePresentation(definition, options));

            try
            {
                bool success;
                if (ShouldUseLocalDriver(definition, options))
                {
                    success = await _localDriver.LoadAsync(definition, this, _transitionCancellation.Token);
                }
                else if (definition.Kind == SceneRouteKind.NetworkGlobal)
                {
                    success = _networkDriver.LoadGlobal(definition, this);
                }
                else
                {
                    success = await _localDriver.LoadAsync(definition, this, _transitionCancellation.Token);
                }

                if (!success)
                {
                    await _appRoot.LoadingScreen.CompleteAsync(_loadingRequestId);
                    return SceneTransitionResult.Failed(routeId, "씬 전환에 실패했습니다.");
                }

                _currentRoute = routeId;
                _isTransitioning = false;

                if (options.HideOnComplete && definition.Kind != SceneRouteKind.NetworkGlobal)
                {
                    await _appRoot.LoadingScreen.CompleteAsync(_loadingRequestId);
                }

                return SceneTransitionResult.Succeeded(routeId);
            }
            catch (OperationCanceledException)
            {
                _appRoot.LoadingScreen.HideImmediate();
                return SceneTransitionResult.Failed(routeId, "씬 전환이 취소되었습니다.");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SceneTransitionService] 씬 전환 중 예외 발생: {ex}");
                _appRoot.LoadingScreen.HideImmediate();
                return SceneTransitionResult.Failed(routeId, ex.Message);
            }
            finally
            {
                _transitionCancellation?.Dispose();
                _transitionCancellation = null;
                _isTransitioning = false;
                _loadingRequestId = 0;
            }
        }

        /// <summary>
        /// 로컬 씬 로드를 강제합니다.
        /// </summary>
        public Task<SceneTransitionResult> GoToLocalAsync(SceneRouteId routeId, LoadingPresentation presentation, CancellationToken cancellationToken = default)
        {
            return GoToLocalAsync(routeId, presentation, true, cancellationToken);
        }

        /// <summary>
        /// 로컬 씬 로드를 강제하고 완료 후 로딩 화면 유지 여부를 선택합니다.
        /// </summary>
        public Task<SceneTransitionResult> GoToLocalAsync(
            SceneRouteId routeId,
            LoadingPresentation presentation,
            bool hideOnComplete,
            CancellationToken cancellationToken = default)
        {
            SceneTransitionOptions options = new SceneTransitionOptions(presentation, true, hideOnComplete);
            return GoToAsync(routeId, options, cancellationToken);
        }

        /// <summary>
        /// 현재 씬 전환이 끝날 때까지 대기합니다.
        /// </summary>
        public async Task WaitUntilIdleAsync(CancellationToken cancellationToken = default)
        {
            while (_isTransitioning)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Yield();
            }
        }

        /// <summary>
        /// 현재 전환을 취소합니다.
        /// </summary>
        public void CancelCurrentTransition()
        {
            _transitionCancellation?.Cancel();
            _appRoot?.LoadingScreen.HideImmediate();
        }

        /// <summary>
        /// 현재 진행률을 보고합니다.
        /// </summary>
        public void Report(float progress, string message = null, string tip = null)
        {
            if (_loadingRequestId <= 0 || _appRoot == null)
            {
                return;
            }

            _appRoot.LoadingScreen.Report(_loadingRequestId, progress, message, tip);
        }

        /// <summary>
        /// 서버에서 FishNet 전역 씬 로드를 시작합니다.
        /// </summary>
        public bool LoadNetworkGlobal(SceneRouteId routeId, ReplaceOption replaceOption = ReplaceOption.All)
        {
            SceneDefinition definition = _sceneCatalog.GetDefinition(routeId);
            SceneDefinition runtimeDefinition = new SceneDefinition(
                definition.RouteId,
                definition.SceneName,
                SceneRouteKind.NetworkGlobal,
                definition.LocalLoadMode,
                replaceOption,
                definition.LoadingPreset,
                definition.RequiresAuthentication);

            return _networkDriver.LoadGlobal(runtimeDefinition, this);
        }

        #endregion

        #region Private Methods

        private static bool ShouldUseLocalDriver(SceneDefinition definition, SceneTransitionOptions options)
        {
            if (options.ForceLocalLoad)
            {
                return true;
            }

            return definition.Kind == SceneRouteKind.LocalSingle ||
                   definition.Kind == SceneRouteKind.LocalAdditive ||
                   definition.Kind == SceneRouteKind.ServerOnly;
        }

        private static LoadingPresentation ResolvePresentation(SceneDefinition definition, SceneTransitionOptions options)
        {
            if (!string.IsNullOrWhiteSpace(options.Presentation.Message))
            {
                return options.Presentation;
            }

            switch (definition.LoadingPreset)
            {
                case LoadingPreset.GamePlay:
                    return LoadingPresentation.ForGameTransition("게임 로딩 중...");
                case LoadingPreset.Practice:
                    return LoadingPresentation.ForGameTransition("연습장 로딩 중...");
                case LoadingPreset.Matchmaking:
                    return LoadingPresentation.ForSceneTransition("매치메이킹 화면으로 이동 중...");
                case LoadingPreset.Menu:
                    return LoadingPresentation.ForOperation("메뉴 불러오는 중...");
                default:
                    return LoadingPresentation.ForSceneTransition("화면 전환 중...");
            }
        }

        #endregion
    }
}
