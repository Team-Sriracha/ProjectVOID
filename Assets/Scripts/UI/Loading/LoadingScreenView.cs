using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectVoid.UI.Loading
{
    /// <summary>
    /// 로딩 화면의 시각 요소만 담당하는 View입니다.
    /// </summary>
    public sealed class LoadingScreenView : MonoBehaviour
    {
        #region Serialized Fields

        [Header("Root")]
        [SerializeField] private GameObject _root;
        [SerializeField] private CanvasGroup _canvasGroup;

        [Header("Text")]
        [SerializeField] private TextMeshProUGUI _messageText;
        [SerializeField] private TextMeshProUGUI _tipText;

        [Header("Progress")]
        [SerializeField] private Slider _progressSlider;
        [SerializeField] private TextMeshProUGUI _progressText;

        [Header("Input")]
        [SerializeField] private GraphicRaycaster _graphicRaycaster;

        #endregion

        #region Private Fields

        private bool _isInitialized;

        #endregion

        #region Properties

        /// <summary>
        /// 현재 로딩 화면 표시 여부입니다.
        /// </summary>
        public bool IsVisible => _root != null && _root.activeSelf && (_canvasGroup == null || _canvasGroup.alpha > 0.001f);

        #endregion

        #region Public Methods

        /// <summary>
        /// 런타임 생성 뷰의 참조를 설정합니다.
        /// </summary>
        public void Configure(
            GameObject root,
            CanvasGroup canvasGroup,
            TextMeshProUGUI messageText,
            TextMeshProUGUI tipText,
            Slider progressSlider,
            TextMeshProUGUI progressText,
            GraphicRaycaster graphicRaycaster)
        {
            _root = root;
            _canvasGroup = canvasGroup;
            _messageText = messageText;
            _tipText = tipText;
            _progressSlider = progressSlider;
            _progressText = progressText;
            _graphicRaycaster = graphicRaycaster;
            InitializeIfNeeded();
        }

        /// <summary>
        /// 로딩 화면을 표시합니다.
        /// </summary>
        public void Show(LoadingPresentation presentation)
        {
            InitializeIfNeeded();

            if (_root != null)
            {
                _root.SetActive(true);
            }

            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = 1f;
                _canvasGroup.blocksRaycasts = presentation.BlockInput;
                _canvasGroup.interactable = presentation.BlockInput;
            }

            if (_graphicRaycaster != null)
            {
                _graphicRaycaster.enabled = presentation.BlockInput;
            }

            SetMessage(presentation.Message);
            SetTip(presentation.Tip);
            SetProgress(0f);
        }

        /// <summary>
        /// 정규화된 진행률을 갱신합니다.
        /// </summary>
        public void SetProgress(float progress)
        {
            float normalizedProgress = Mathf.Clamp01(progress);
            if (_progressSlider != null)
            {
                _progressSlider.value = normalizedProgress;
            }

            if (_progressText != null)
            {
                _progressText.text = $"{Mathf.RoundToInt(normalizedProgress * 100f)}%";
            }
        }

        /// <summary>
        /// 로딩 주 메시지를 갱신합니다.
        /// </summary>
        public void SetMessage(string message)
        {
            if (_messageText != null && !string.IsNullOrWhiteSpace(message))
            {
                _messageText.text = message;
            }
        }

        /// <summary>
        /// 로딩 팁 메시지를 갱신합니다.
        /// </summary>
        public void SetTip(string tip)
        {
            if (_tipText != null)
            {
                _tipText.text = tip ?? string.Empty;
            }
        }

        /// <summary>
        /// 로딩 화면을 즉시 숨깁니다.
        /// </summary>
        public void HideImmediate()
        {
            InitializeIfNeeded();

            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = 0f;
                _canvasGroup.blocksRaycasts = false;
                _canvasGroup.interactable = false;
            }

            if (_graphicRaycaster != null)
            {
                _graphicRaycaster.enabled = false;
            }

            if (_root != null)
            {
                _root.SetActive(false);
            }
        }

        /// <summary>
        /// 지정된 시간 동안 페이드 아웃한 뒤 숨깁니다.
        /// </summary>
        public async Task FadeOutAsync(float durationSeconds, CancellationToken cancellationToken)
        {
            InitializeIfNeeded();

            if (_canvasGroup == null || durationSeconds <= 0f)
            {
                HideImmediate();
                return;
            }

            float startAlpha = _canvasGroup.alpha;
            float elapsed = 0f;
            while (elapsed < durationSeconds)
            {
                cancellationToken.ThrowIfCancellationRequested();
                elapsed += Time.unscaledDeltaTime;
                _canvasGroup.alpha = Mathf.Lerp(startAlpha, 0f, elapsed / durationSeconds);
                await Task.Yield();
            }

            HideImmediate();
        }

        #endregion

        #region Initialization

        private void Awake()
        {
            InitializeIfNeeded();
        }

        private void InitializeIfNeeded()
        {
            if (_isInitialized)
            {
                return;
            }

            if (_root == null)
            {
                _root = gameObject;
            }

            if (_canvasGroup == null)
            {
                _canvasGroup = _root.GetComponent<CanvasGroup>();
            }

            if (_canvasGroup == null)
            {
                Debug.LogError("[LoadingScreenView] CanvasGroup이 연결되지 않았습니다. 로딩 화면 루트에 CanvasGroup을 추가하고 참조를 연결해 주세요.", this);
            }

            _isInitialized = true;
            HideImmediate();
        }

        #endregion
    }
}
