using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using ProjectVoid.App;
using UnityEngine;

namespace ProjectVoid.UI.Loading
{
    /// <summary>
    /// 전역 로딩 화면의 요청 생명주기, 중복 요청, 페이드 정책을 관리합니다.
    /// </summary>
    public sealed class LoadingScreenController : MonoBehaviour, ILoadingProgress
    {
        #region Serialized Fields

        [Header("View")]
        [SerializeField] private LoadingScreenView _view;

        [Header("Timing")]
        [SerializeField] private float _fadeOutSeconds = 0.25f;

        #endregion

        #region Private Fields

        private AppRoot _appRoot;
        private int _requestSequence;
        private int _activeRequestId;
        private float _visibleStartedAt;
        private LoadingPresentation _activePresentation;
        private Coroutine _delayedShowCoroutine;
        private CancellationTokenSource _hideCancellation;
        private float _lastProgress;
        private bool _warnedMissingPrefab;

        #endregion

        #region Properties

        /// <summary>
        /// 현재 활성 로딩 요청 ID입니다.
        /// </summary>
        public int ActiveRequestId => _activeRequestId;

        /// <summary>
        /// 로딩 화면이 표시 중인지 여부입니다.
        /// </summary>
        public bool IsVisible => _view != null && _view.IsVisible;

        #endregion

        #region Initialization

        /// <summary>
        /// 컨트롤러를 초기화합니다.
        /// </summary>
        public void Initialize(AppRoot appRoot)
        {
            _appRoot = appRoot;
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// 새 로딩 요청을 시작하고 요청 ID를 반환합니다.
        /// </summary>
        public int BeginLoading(LoadingPresentation presentation)
        {
            if (Application.isBatchMode)
            {
                _activeRequestId = ++_requestSequence;
                return _activeRequestId;
            }

            if (!EnsureView())
            {
                _activeRequestId = ++_requestSequence;
                return _activeRequestId;
            }

            CancelPendingHide();
            StopDelayedShow();

            _activeRequestId = ++_requestSequence;
            _activePresentation = presentation;
            _lastProgress = 0f;

            if (presentation.ShowImmediately || presentation.DelayBeforeShowSeconds <= 0f)
            {
                ShowNow(presentation);
            }
            else
            {
                _delayedShowCoroutine = StartCoroutine(ShowAfterDelay(_activeRequestId, presentation));
            }

            return _activeRequestId;
        }

        /// <summary>
        /// 현재 활성 요청이 없으면 로딩을 시작하고, 있으면 기존 요청을 반환합니다.
        /// </summary>
        public int BeginOrReuseLoading(LoadingPresentation presentation)
        {
            if (_activeRequestId > 0)
            {
                return _activeRequestId;
            }

            return BeginLoading(presentation);
        }

        /// <summary>
        /// 요청 ID가 활성 상태인지 확인합니다.
        /// </summary>
        public bool IsActiveRequest(int requestId)
        {
            return requestId > 0 && requestId == _activeRequestId;
        }

        /// <summary>
        /// 활성 요청의 진행률과 문구를 갱신합니다.
        /// </summary>
        public void Report(int requestId, float progress, string message = null, string tip = null)
        {
            if (!IsActiveRequest(requestId))
            {
                return;
            }

            if (Application.isBatchMode)
            {
                return;
            }

            if (!EnsureView())
            {
                return;
            }

            float normalizedProgress = Mathf.Clamp01(progress);
            _lastProgress = Mathf.Max(_lastProgress, normalizedProgress);
            _view.SetProgress(_lastProgress);

            if (!string.IsNullOrWhiteSpace(message))
            {
                _view.SetMessage(message);
            }

            if (tip != null)
            {
                _view.SetTip(tip);
            }
        }

        /// <summary>
        /// 활성 요청을 완료하고 로딩 화면을 숨깁니다.
        /// </summary>
        public async Task CompleteAsync(int requestId, bool hide = true)
        {
            if (!IsActiveRequest(requestId))
            {
                return;
            }

            StopDelayedShow();
            if (hide)
            {
                await WaitMinimumVisibleTimeAsync();
                if (!IsActiveRequest(requestId))
                {
                    return;
                }

                await HideAsync(requestId);
            }
            else
            {
                ClearActiveRequest(requestId);
            }
        }

        /// <summary>
        /// 현재 로딩 화면을 즉시 숨깁니다.
        /// </summary>
        public void HideImmediate()
        {
            StopDelayedShow();
            CancelPendingHide();
            _activeRequestId = 0;
            _lastProgress = 0f;
            if (Application.isBatchMode)
            {
                return;
            }

            if (EnsureView())
            {
                _view.HideImmediate();
            }
        }

        /// <summary>
        /// 현재 활성 요청 기준으로 진행률을 보고합니다.
        /// </summary>
        public void Report(float progress, string message = null, string tip = null)
        {
            Report(_activeRequestId, progress, message, tip);
        }

        #endregion

        #region Private Methods

        private bool EnsureView()
        {
            if (Application.isBatchMode)
            {
                return false;
            }

            if (_view != null)
            {
                return true;
            }

            _view = FindFirstObjectByType<LoadingScreenView>(FindObjectsInactive.Include);
            if (_view != null)
            {
                return true;
            }

            WarnMissingPrefabOnce();
            return false;
        }

        private IEnumerator ShowAfterDelay(int requestId, LoadingPresentation presentation)
        {
            float elapsed = 0f;
            while (elapsed < presentation.DelayBeforeShowSeconds)
            {
                if (!IsActiveRequest(requestId))
                {
                    yield break;
                }

                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            if (IsActiveRequest(requestId))
            {
                ShowNow(presentation);
            }

            _delayedShowCoroutine = null;
        }

        private void ShowNow(LoadingPresentation presentation)
        {
            if (!EnsureView())
            {
                return;
            }

            _visibleStartedAt = Time.unscaledTime;
            _view.Show(presentation);
        }

        private void WarnMissingPrefabOnce()
        {
            if (_warnedMissingPrefab)
            {
                return;
            }

            _warnedMissingPrefab = true;
            Debug.LogWarning("[LoadingScreenController] 씬에 LoadingScreenView가 없습니다. " +
                             "Login 씬의 AppRoot 아래에 로딩 화면 오브젝트를 미리 배치하고 " +
                             "LoadingScreenView 참조를 LoadingScreenController에 연결해 주세요.");
        }

        private async Task WaitMinimumVisibleTimeAsync()
        {
            if (!IsVisible)
            {
                return;
            }

            float elapsed = Time.unscaledTime - _visibleStartedAt;
            float remaining = Mathf.Max(0f, _activePresentation.MinimumVisibleSeconds - elapsed);
            if (remaining <= 0f)
            {
                return;
            }

            int milliseconds = Mathf.CeilToInt(remaining * 1000f);
            await Task.Delay(milliseconds);
        }

        private async Task HideAsync(int requestId)
        {
            CancelPendingHide();
            _hideCancellation = new CancellationTokenSource();

            try
            {
                if (_view != null && _view.IsVisible)
                {
                    await _view.FadeOutAsync(_fadeOutSeconds, _hideCancellation.Token);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            finally
            {
                if (_hideCancellation != null)
                {
                    _hideCancellation.Dispose();
                    _hideCancellation = null;
                }
            }

            ClearActiveRequest(requestId);
        }

        private void ClearActiveRequest(int requestId)
        {
            if (!IsActiveRequest(requestId))
            {
                return;
            }

            _activeRequestId = 0;
            _lastProgress = 0f;
        }

        private void StopDelayedShow()
        {
            if (_delayedShowCoroutine == null)
            {
                return;
            }

            StopCoroutine(_delayedShowCoroutine);
            _delayedShowCoroutine = null;
        }

        private void CancelPendingHide()
        {
            if (_hideCancellation == null)
            {
                return;
            }

            _hideCancellation.Cancel();
            _hideCancellation.Dispose();
            _hideCancellation = null;
        }

        #endregion
    }
}
