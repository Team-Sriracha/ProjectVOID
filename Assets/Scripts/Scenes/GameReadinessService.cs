using System;
using System.Threading;
using System.Threading.Tasks;
using ProjectVoid.App;
using ProjectVoid.Network;
using ProjectVoid.UI.Loading;
using UnityEngine;

namespace ProjectVoid.SceneManagement
{
    /// <summary>
    /// GamePlay 씬 로드 이후 맵, 로컬 플레이어, Observer 준비 상태를 대기합니다.
    /// </summary>
    public sealed class GameReadinessService : MonoBehaviour
    {
        #region Constants

        private const float MAP_MANAGER_TIMEOUT_SECONDS = 60f;
        private const float MAP_READY_TIMEOUT_SECONDS = 45f;
        private const float LOCAL_PLAYER_TIMEOUT_SECONDS = 30f;
        private const int POLL_DELAY_MS = 100;

        #endregion

        #region Private Fields

        private AppRoot _appRoot;
        private int _loadingRequestId;
        private bool _skipWaitingPanel;
        private CancellationTokenSource _readinessCancellation;
        private Task _readinessTask;

        #endregion

        #region Properties

        /// <summary>
        /// 게임 진입 로딩이 활성화되어 있는지 여부입니다.
        /// </summary>
        public bool HasActiveGameLoading => _loadingRequestId > 0;

        /// <summary>
        /// 활성 로딩 요청 ID입니다.
        /// </summary>
        public int LoadingRequestId => _loadingRequestId;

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
        /// GamePlay 준비 대기 로딩을 시작합니다.
        /// </summary>
        public int BeginGameLoading(bool skipWaitingPanel, string message = "게임 로딩 중...")
        {
            CancelReadinessWait();
            _skipWaitingPanel = skipWaitingPanel;
            _loadingRequestId = _appRoot.LoadingScreen.BeginOrReuseLoading(LoadingPresentation.ForGameTransition(message));
            _appRoot.LoadingScreen.Report(_loadingRequestId, 0.02f, message);
            return _loadingRequestId;
        }

        /// <summary>
        /// FishNet 씬 로딩 진행률을 GamePlay 전체 진행률 구간으로 반영합니다.
        /// </summary>
        public void ReportNetworkSceneProgress(float fishNetProgress)
        {
            if (!HasActiveGameLoading)
            {
                BeginGameLoading(false);
            }

            float progress = Mathf.Lerp(0.05f, 0.55f, Mathf.Clamp01(fishNetProgress));
            _appRoot.LoadingScreen.Report(_loadingRequestId, progress, "게임 씬 로딩 중...");
        }

        /// <summary>
        /// 씬 로드 이후 GamePlay 준비 상태 대기를 시작합니다.
        /// </summary>
        public void StartReadinessWait(bool skipWaitingPanel)
        {
            if (HasActiveGameLoading && _skipWaitingPanel && !skipWaitingPanel)
            {
                // 연습 모드처럼 대기 패널을 생략해야 하는 흐름이 이미 시작된 경우,
                // 뒤늦게 들어온 FishNet 씬 이벤트가 정책을 일반 매칭용으로 되돌리지 않도록 유지합니다.
                skipWaitingPanel = true;
            }

            _skipWaitingPanel = skipWaitingPanel;
            if (!HasActiveGameLoading)
            {
                BeginGameLoading(skipWaitingPanel);
            }

            CancelReadinessWait();
            _readinessCancellation = new CancellationTokenSource();
            _readinessTask = WaitForGameReadyAsync(_readinessCancellation.Token);
        }

        /// <summary>
        /// 진행 중인 GamePlay 준비 대기를 취소합니다.
        /// </summary>
        public void CancelReadinessWait()
        {
            if (_readinessCancellation == null)
            {
                return;
            }

            _readinessCancellation.Cancel();
            _readinessCancellation.Dispose();
            _readinessCancellation = null;
            _readinessTask = null;
        }

        #endregion

        #region Private Methods

        private async Task WaitForGameReadyAsync(CancellationToken cancellationToken)
        {
            try
            {
                _appRoot.LoadingScreen.Report(_loadingRequestId, 0.58f, "맵 매니저 대기 중...");
                NetworkMapManager mapManager = await WaitForMapManagerAsync(cancellationToken);
                if (mapManager == null)
                {
                    Debug.LogWarning("[GameReadinessService] NetworkMapManager 대기 시간이 초과되었습니다.");
                    await CompleteGameLoadingAsync();
                    return;
                }

                _appRoot.LoadingScreen.Report(_loadingRequestId, 0.65f, "맵 생성 중...");
                await WaitForMapReadyAsync(mapManager, cancellationToken);

                _appRoot.LoadingScreen.Report(_loadingRequestId, 0.92f, "플레이어 준비 중...");
                await WaitForLocalPlayerAsync(cancellationToken);

                _appRoot.LoadingScreen.Report(_loadingRequestId, 1f, "게임 준비 완료!");
                await CompleteGameLoadingAsync();
            }
            catch (OperationCanceledException)
            {
                // 정상 취소 흐름입니다.
            }
            catch (Exception ex)
            {
                Debug.LogError($"[GameReadinessService] 게임 준비 대기 중 예외 발생: {ex}");
                await CompleteGameLoadingAsync();
            }
            finally
            {
                if (_readinessCancellation != null)
                {
                    _readinessCancellation.Dispose();
                    _readinessCancellation = null;
                }

                _readinessTask = null;
            }
        }

        private async Task<NetworkMapManager> WaitForMapManagerAsync(CancellationToken cancellationToken)
        {
            float elapsed = 0f;
            while (elapsed < MAP_MANAGER_TIMEOUT_SECONDS)
            {
                cancellationToken.ThrowIfCancellationRequested();

                global::NetworkManager projectNetworkManager = FindFirstObjectByType<global::NetworkManager>();
                if (projectNetworkManager != null && projectNetworkManager.HasSpawnedMapManager && projectNetworkManager.NetworkMapManager != null)
                {
                    NetworkMapManager managerFromProjectNetwork = projectNetworkManager.NetworkMapManager;
                    if (managerFromProjectNetwork.NetworkObject != null && managerFromProjectNetwork.NetworkObject.IsSpawned)
                    {
                        return managerFromProjectNetwork;
                    }
                }

                NetworkMapManager[] managers = FindObjectsByType<NetworkMapManager>(FindObjectsSortMode.None);
                for (int i = 0; i < managers.Length; i++)
                {
                    NetworkMapManager manager = managers[i];
                    if (manager != null && manager.NetworkObject != null && manager.NetworkObject.IsSpawned)
                    {
                        return manager;
                    }
                }

                await Task.Delay(POLL_DELAY_MS, cancellationToken);
                elapsed += POLL_DELAY_MS / 1000f;
            }

            return null;
        }

        private async Task WaitForMapReadyAsync(NetworkMapManager mapManager, CancellationToken cancellationToken)
        {
            float elapsed = 0f;
            while (elapsed < MAP_READY_TIMEOUT_SECONDS)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (mapManager == null)
                {
                    return;
                }

                if (mapManager.NetworkObject != null && mapManager.NetworkObject.IsSpawned && mapManager.IsMapReady.Value && mapManager.IsReady())
                {
                    return;
                }

                if (IsGameplayAlreadyStarted())
                {
                    Debug.LogWarning("[GameReadinessService] GameState가 이미 진행 중이어서 맵 대기를 조기 종료합니다.");
                    return;
                }

                float localProgress = Mathf.Clamp01(elapsed / MAP_READY_TIMEOUT_SECONDS);
                float mapProgress = Mathf.Clamp01(mapManager.LoadingProgress.Value);
                float readinessProgress = Mathf.Max(localProgress, mapProgress);
                string phaseMessage = ResolveMapPhaseMessage(mapManager.LoadingPhase.Value);
                _appRoot.LoadingScreen.Report(_loadingRequestId, Mathf.Lerp(0.65f, 0.88f, readinessProgress), phaseMessage);

                await Task.Delay(POLL_DELAY_MS, cancellationToken);
                elapsed += POLL_DELAY_MS / 1000f;
            }

            Debug.LogWarning("[GameReadinessService] 맵 준비 대기 시간이 초과되었습니다.");
        }

        private async Task WaitForLocalPlayerAsync(CancellationToken cancellationToken)
        {
            float elapsed = 0f;
            while (elapsed < LOCAL_PLAYER_TIMEOUT_SECONDS)
            {
                cancellationToken.ThrowIfCancellationRequested();

                global::PlayerCombat localPlayer = global::PlayerUtils.GetLocalPlayerCombat();
                if (localPlayer != null)
                {
                    return;
                }

                float localProgress = Mathf.Clamp01(elapsed / LOCAL_PLAYER_TIMEOUT_SECONDS);
                _appRoot.LoadingScreen.Report(_loadingRequestId, Mathf.Lerp(0.92f, 0.98f, localProgress), "플레이어 준비 중...");

                await Task.Delay(POLL_DELAY_MS, cancellationToken);
                elapsed += POLL_DELAY_MS / 1000f;
            }

            Debug.LogWarning("[GameReadinessService] 로컬 플레이어 대기 시간이 초과되었습니다.");
        }

        private async Task CompleteGameLoadingAsync()
        {
            if (!HasActiveGameLoading)
            {
                return;
            }

            int requestId = _loadingRequestId;
            _loadingRequestId = 0;

            if (_skipWaitingPanel)
            {
                await _appRoot.LoadingScreen.CompleteAsync(requestId);
                return;
            }

            await _appRoot.LoadingScreen.CompleteAsync(requestId);
            if (Application.isBatchMode)
            {
                return;
            }

            if (IsGameplayAlreadyStarted())
            {
                return;
            }

            if (global::GameStartCountdownView.TryGetSceneView(out global::GameStartCountdownView countdownView))
            {
                countdownView.ShowWaiting();
            }
        }

        private static bool IsGameplayAlreadyStarted()
        {
            if (global::GameStateManager.Instance == null)
            {
                return false;
            }

            global::GameState state = global::GameStateManager.Instance.CurrentGameState.Value;
            return state == global::GameState.Countdown || state == global::GameState.Playing || state == global::GameState.Ended;
        }

        private static string ResolveMapPhaseMessage(MapLoadingPhase phase)
        {
            switch (phase)
            {
                case MapLoadingPhase.SelectingTemplate:
                    return "맵 템플릿 선택 중...";
                case MapLoadingPhase.GeneratingLayout:
                    return "맵 구조 생성 중...";
                case MapLoadingPhase.SpawningLoot:
                    return "아이템 배치 중...";
                case MapLoadingPhase.InitializingOxygen:
                    return "산소 구역 초기화 중...";
                case MapLoadingPhase.CreatingGround:
                    return "지형 충돌 영역 준비 중...";
                case MapLoadingPhase.BakingNavMesh:
                    return "이동 경로 계산 중...";
                case MapLoadingPhase.SpawningMobs:
                    return "몬스터 배치 중...";
                case MapLoadingPhase.SyncingMapData:
                    return "맵 데이터 동기화 중...";
                case MapLoadingPhase.RenderingClientMap:
                    return "맵 렌더링 중...";
                case MapLoadingPhase.Ready:
                    return "맵 준비 완료";
                case MapLoadingPhase.Failed:
                    return "맵 준비 실패";
                default:
                    return "맵 생성 중...";
            }
        }

        #endregion
    }
}
