using System.Collections;
using System.Collections.Generic;
using ProjectVoid.App;
using ProjectVoid.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectVoid.Tutorial
{
    /// <summary>
    /// 로비 진입 시 계정별 튜토리얼 진행 여부를 확인하고 안내 팝업을 표시합니다.
    /// </summary>
    public sealed class TutorialOfferBootstrap : MonoBehaviour
    {
        #region Constants

        private const string LOBBY_SCENE_NAME = "Lobby";
        private const string TUTORIAL_SCENE_NAME = "Tutorial";
        private const float SERVICE_WAIT_TIMEOUT_SECONDS = 8f;

        #endregion

        #region Static Fields

        private static TutorialOfferBootstrap _instance;
        private static readonly HashSet<string> _offeredUidsThisSession = new();

        #endregion

        #region Private Fields

        private Coroutine _offerRoutine;
        private TutorialOfferPopupUI _currentPopup;

        #endregion

        #region Runtime Initialization

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitializeOnLoad()
        {
            if (_instance != null)
            {
                return;
            }

            GameObject go = new GameObject("TutorialOfferBootstrap");
            _instance = go.AddComponent<TutorialOfferBootstrap>();
            DontDestroyOnLoad(go);
        }

        #endregion

        #region Unity Lifecycle

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.IsValid() && activeScene.isLoaded)
            {
                TryStartOfferRoutine(activeScene);
                TryCreateTutorialFlow(activeScene);
            }
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }

        #endregion

        #region Scene Events

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            TryStartOfferRoutine(scene);
            TryCreateTutorialFlow(scene);
        }

        private void TryStartOfferRoutine(Scene scene)
        {
            if (!scene.IsValid() || !string.Equals(scene.name, LOBBY_SCENE_NAME, System.StringComparison.Ordinal))
            {
                return;
            }

            if (_offerRoutine != null)
            {
                StopCoroutine(_offerRoutine);
            }

            _offerRoutine = StartCoroutine(OfferRoutine());
        }

        private static void TryCreateTutorialFlow(Scene scene)
        {
            if (!scene.IsValid() || !string.Equals(scene.name, TUTORIAL_SCENE_NAME, System.StringComparison.Ordinal))
            {
                return;
            }

            Debug.Log("[TutorialOfferBootstrap] Tutorial 씬 로드를 감지해 튜토리얼 플로우 생성을 보장합니다.");
            TutorialFlowManager.CreateIfNeeded();
        }

        #endregion

        #region Offer Flow

        private IEnumerator OfferRoutine()
        {
            float elapsed = 0f;
            while (elapsed < SERVICE_WAIT_TIMEOUT_SECONDS)
            {
                if (TryResolveServices(out IAuthService authService, out ITutorialProgressService progressService))
                {
                    yield return CheckAndShowOffer(authService, progressService);
                    _offerRoutine = null;
                    yield break;
                }

                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            Debug.LogWarning("[TutorialOfferBootstrap] 인증/튜토리얼 서비스를 찾지 못해 튜토리얼 안내 팝업을 건너뜁니다.");
            _offerRoutine = null;
        }

        private IEnumerator CheckAndShowOffer(IAuthService authService, ITutorialProgressService progressService)
        {
            string uid = authService.UserId.Trim();
            if (_offeredUidsThisSession.Contains(uid))
            {
                yield break;
            }

            System.Threading.Tasks.Task<TutorialProgressRecord> task = progressService.GetProgressAsync(uid);
            while (!task.IsCompleted)
            {
                yield return null;
            }

            if (task.IsFaulted)
            {
                Debug.LogWarning($"[TutorialOfferBootstrap] 튜토리얼 상태 조회 실패: {task.Exception?.GetBaseException().Message}");
                yield break;
            }

            TutorialProgressRecord record = task.Result ?? TutorialProgressRecord.CreateDefault();
            if (record.Status != TutorialProgressStatus.NotDecided)
            {
                _offeredUidsThisSession.Add(uid);
                yield break;
            }

            _currentPopup = TutorialOfferPopupUI.FindInScene();
            if (_currentPopup == null)
            {
                yield break;
            }

            _currentPopup.Show(
                () => StartTutorial(uid),
                () => SkipTutorial(uid));
            _offeredUidsThisSession.Add(uid);
        }

        private static bool TryResolveServices(out IAuthService authService, out ITutorialProgressService progressService)
        {
            authService = ServiceLocator.Get<IAuthService>();
            progressService = ServiceLocator.Get<ITutorialProgressService>();
            return authService != null &&
                   progressService != null &&
                   authService.IsSignedIn &&
                   !string.IsNullOrWhiteSpace(authService.UserId);
        }

        private async void StartTutorial(string uid)
        {
            MatchmakingManager matchmakingManager = MatchmakingManager.Instance ?? FindFirstObjectByType<MatchmakingManager>();
            if (matchmakingManager == null)
            {
                Debug.LogError("[TutorialOfferBootstrap] MatchmakingManager를 찾지 못해 튜토리얼을 시작할 수 없습니다.");
                return;
            }

            matchmakingManager.PrepareTutorialMode();

            if (!AppRoot.TryGet(out AppRoot appRoot) || appRoot.SceneTransitions == null)
            {
                Debug.LogError("[TutorialOfferBootstrap] AppRoot.SceneTransitions를 찾지 못해 튜토리얼 씬으로 이동할 수 없습니다.");
                return;
            }

            SceneTransitionResult result = await appRoot.SceneTransitions.GoToAsync(SceneRouteId.Matchmaking, SceneTransitionOptions.Default);
            if (!result.Success)
            {
                Debug.LogError($"[TutorialOfferBootstrap] 매치메이킹 씬 전환 실패: {result.ErrorMessage}");
            }
        }

        private async void SkipTutorial(string uid)
        {
            if (ServiceLocator.TryGet<ITutorialProgressService>(out ITutorialProgressService progressService) && progressService != null)
            {
                await progressService.SetProgressAsync(uid, TutorialProgressStatus.Skipped, "skipped");
            }
        }

        #endregion
    }
}
