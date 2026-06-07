using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectVoid.Tutorial
{
    /// <summary>
    /// 로비 씬 Canvas에 미리 배치된 튜토리얼 진행 여부 팝업을 제어합니다.
    /// </summary>
    public sealed class TutorialOfferPopupUI : MonoBehaviour
    {
        #region Serialized Fields

        [Header("표시 루트")]
        [SerializeField] private GameObject _root;

        [Header("텍스트")]
        [SerializeField] private TMP_Text _titleText;
        [SerializeField] private TMP_Text _bodyText;

        [Header("버튼")]
        [SerializeField] private Button _startButton;
        [SerializeField] private Button _skipButton;
        [SerializeField] private TMP_Text _startButtonText;
        [SerializeField] private TMP_Text _skipButtonText;

        #endregion

        #region Private Fields

        private Action _onStart;
        private Action _onSkip;

        #endregion

        #region Unity Lifecycle

        private void Awake()
        {
            ResolveMissingReferences();
            Hide();
        }

        private void OnDestroy()
        {
            RemoveButtonListeners();
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// 로비 씬에 미리 배치된 튜토리얼 안내 팝업을 찾습니다.
        /// </summary>
        /// <returns>씬에 배치된 TutorialOfferPopupUI입니다.</returns>
        public static TutorialOfferPopupUI FindInScene()
        {
            TutorialOfferPopupUI popup = FindFirstObjectByType<TutorialOfferPopupUI>(FindObjectsInactive.Include);
            if (popup != null)
            {
                popup.ResolveMissingReferences();
                return popup;
            }

            Debug.LogError("[TutorialOfferPopupUI] Lobby 씬 Canvas에 배치된 TutorialOfferPopupUI를 찾지 못했습니다. 팝업을 코드로 생성하지 않으므로 씬 구성을 확인해 주세요.");
            return null;
        }

        /// <summary>
        /// 튜토리얼 안내 팝업을 표시하고 버튼 콜백을 연결합니다.
        /// </summary>
        /// <param name="onStart">튜토리얼 시작 콜백입니다.</param>
        /// <param name="onSkip">튜토리얼 스킵 콜백입니다.</param>
        public void Show(Action onStart, Action onSkip)
        {
            ResolveMissingReferences();
            RemoveButtonListeners();

            _onStart = onStart;
            _onSkip = onSkip;

            if (_titleText != null)
            {
                _titleText.text = "튜토리얼을 진행하시겠습니까?";
            }

            if (_bodyText != null)
            {
                _bodyText.text = "기본 이동, 전투, 루팅, 카드 선택까지 실제 게임과 같은 방식으로 연습합니다.";
            }

            if (_startButtonText != null)
            {
                _startButtonText.text = "진행";
            }

            if (_skipButtonText != null)
            {
                _skipButtonText.text = "스킵";
            }

            if (_startButton != null)
            {
                _startButton.onClick.AddListener(HandleStartClicked);
            }

            if (_skipButton != null)
            {
                _skipButton.onClick.AddListener(HandleSkipClicked);
            }

            SetVisible(true);
        }

        /// <summary>
        /// 튜토리얼 안내 팝업을 숨깁니다.
        /// </summary>
        public void Hide()
        {
            RemoveButtonListeners();
            _onStart = null;
            _onSkip = null;
            SetVisible(false);
        }

        #endregion

        #region Button Handlers

        private void HandleStartClicked()
        {
            Action callback = _onStart;
            Hide();
            callback?.Invoke();
        }

        private void HandleSkipClicked()
        {
            Action callback = _onSkip;
            Hide();
            callback?.Invoke();
        }

        #endregion

        #region Initialization

        private void ResolveMissingReferences()
        {
            if (_root == null)
            {
                _root = gameObject;
            }

            TMP_Text[] texts = GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                TMP_Text text = texts[i];
                if (text == null)
                {
                    continue;
                }

                string objectName = text.gameObject.name;
                if (_titleText == null && string.Equals(objectName, "Title", StringComparison.OrdinalIgnoreCase))
                {
                    _titleText = text;
                }
                else if (_bodyText == null && string.Equals(objectName, "Body", StringComparison.OrdinalIgnoreCase))
                {
                    _bodyText = text;
                }
                else if (_startButtonText == null && string.Equals(objectName, "StartButtonLabel", StringComparison.OrdinalIgnoreCase))
                {
                    _startButtonText = text;
                }
                else if (_skipButtonText == null && string.Equals(objectName, "SkipButtonLabel", StringComparison.OrdinalIgnoreCase))
                {
                    _skipButtonText = text;
                }
            }

            Button[] buttons = GetComponentsInChildren<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                Button button = buttons[i];
                if (button == null)
                {
                    continue;
                }

                string objectName = button.gameObject.name;
                if (_startButton == null && string.Equals(objectName, "StartButton", StringComparison.OrdinalIgnoreCase))
                {
                    _startButton = button;
                }
                else if (_skipButton == null && string.Equals(objectName, "SkipButton", StringComparison.OrdinalIgnoreCase))
                {
                    _skipButton = button;
                }
            }
        }

        #endregion

        #region Helper Methods

        private void SetVisible(bool isVisible)
        {
            GameObject target = _root != null ? _root : gameObject;
            if (target.activeSelf != isVisible)
            {
                target.SetActive(isVisible);
            }
        }

        private void RemoveButtonListeners()
        {
            if (_startButton != null)
            {
                _startButton.onClick.RemoveListener(HandleStartClicked);
            }

            if (_skipButton != null)
            {
                _skipButton.onClick.RemoveListener(HandleSkipClicked);
            }
        }

        #endregion
    }
}
