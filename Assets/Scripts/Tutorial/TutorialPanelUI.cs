using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectVoid.Tutorial
{
    /// <summary>
    /// Tutorial 씬 Canvas에 배치된 튜토리얼 진행 패널을 제어합니다.
    /// </summary>
    public sealed class TutorialPanelUI : MonoBehaviour
    {
        #region Serialized Fields

        [Header("표시 루트")]
        [SerializeField] private Canvas _canvas;
        [SerializeField] private GameObject _panelRoot;

        [Header("텍스트")]
        [SerializeField] private TMP_Text _titleText;
        [SerializeField] private TMP_Text _bodyText;
        [SerializeField] private TMP_Text _progressText;

        [Header("완료 버튼")]
        [SerializeField] private Button _primaryButton;
        [SerializeField] private Button _secondaryButton;
        [SerializeField] private TMP_Text _primaryButtonText;
        [SerializeField] private TMP_Text _secondaryButtonText;

        #endregion

        #region Unity Lifecycle

        private void Awake()
        {
            ResolveMissingReferences();
            SetButtonsVisible(false);
            SetVisible(true);
        }

        private void OnDestroy()
        {
            RemoveButtonListeners(_primaryButton);
            RemoveButtonListeners(_secondaryButton);
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// Tutorial 씬에 미리 배치된 튜토리얼 패널을 찾습니다.
        /// </summary>
        /// <returns>씬에 배치된 TutorialPanelUI입니다.</returns>
        public static TutorialPanelUI FindInScene()
        {
            TutorialPanelUI panel = FindFirstObjectByType<TutorialPanelUI>(FindObjectsInactive.Include);
            if (panel != null)
            {
                panel.ResolveMissingReferences();
                return panel;
            }

            Debug.LogError("[TutorialPanelUI] Tutorial 씬 Canvas에 배치된 TutorialPanelUI를 찾지 못했습니다. 패널을 코드로 생성하지 않으므로 씬 구성을 확인해 주세요.");
            return null;
        }

        /// <summary>
        /// 현재 튜토리얼 단계 문구를 표시합니다.
        /// </summary>
        /// <param name="title">단계 제목입니다.</param>
        /// <param name="body">단계 설명입니다.</param>
        /// <param name="currentStep">현재 단계 번호입니다.</param>
        /// <param name="totalSteps">전체 단계 수입니다.</param>
        public void ShowStep(string title, string body, int currentStep, int totalSteps)
        {
            SetVisible(true);

            if (_titleText != null)
            {
                _titleText.text = title ?? string.Empty;
            }

            if (_bodyText != null)
            {
                _bodyText.text = body ?? string.Empty;
            }

            if (_progressText != null)
            {
                _progressText.text = totalSteps > 0
                    ? $"{Mathf.Clamp(currentStep, 1, totalSteps)} / {totalSteps}"
                    : string.Empty;
            }

            SetButtonsVisible(false);
        }

        /// <summary>
        /// 완료 상태와 선택 버튼을 표시합니다.
        /// </summary>
        /// <param name="onReturnToLobby">로비 복귀 버튼 콜백입니다.</param>
        /// <param name="onRestart">튜토리얼 재시작 버튼 콜백입니다.</param>
        public void ShowCompletion(Action onReturnToLobby, Action onRestart)
        {
            SetVisible(true);

            if (_titleText != null)
            {
                _titleText.text = "튜토리얼 완료";
            }

            if (_bodyText != null)
            {
                _bodyText.text = "기본 조작과 전투 흐름을 모두 확인했습니다. 이제 로비로 돌아가 실제 매치에 참여할 수 있습니다.";
            }

            if (_progressText != null)
            {
                _progressText.text = "완료";
            }

            ConfigureButton(_primaryButton, _primaryButtonText, "로비로 돌아가기", onReturnToLobby);
            ConfigureButton(_secondaryButton, _secondaryButtonText, "처음부터 다시", onRestart);
            SetButtonsVisible(true);
        }

        /// <summary>
        /// 패널 표시 여부를 설정합니다.
        /// </summary>
        /// <param name="isVisible">패널 표시 여부입니다.</param>
        public void SetVisible(bool isVisible)
        {
            if (_panelRoot != null)
            {
                _panelRoot.SetActive(isVisible);
                return;
            }

            if (_canvas != null)
            {
                _canvas.enabled = isVisible;
                return;
            }

            gameObject.SetActive(isVisible);
        }

        #endregion

        #region Initialization

        private void ResolveMissingReferences()
        {
            if (_canvas == null)
            {
                _canvas = GetComponentInParent<Canvas>(true);
            }

            if (_panelRoot == null)
            {
                _panelRoot = gameObject;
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
                else if (_progressText == null && string.Equals(objectName, "Progress", StringComparison.OrdinalIgnoreCase))
                {
                    _progressText = text;
                }
                else if (_primaryButtonText == null && string.Equals(objectName, "PrimaryButtonLabel", StringComparison.OrdinalIgnoreCase))
                {
                    _primaryButtonText = text;
                }
                else if (_secondaryButtonText == null && string.Equals(objectName, "SecondaryButtonLabel", StringComparison.OrdinalIgnoreCase))
                {
                    _secondaryButtonText = text;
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
                if (_primaryButton == null && string.Equals(objectName, "PrimaryButton", StringComparison.OrdinalIgnoreCase))
                {
                    _primaryButton = button;
                }
                else if (_secondaryButton == null && string.Equals(objectName, "SecondaryButton", StringComparison.OrdinalIgnoreCase))
                {
                    _secondaryButton = button;
                }
            }
        }

        #endregion

        #region Helper Methods

        private void ConfigureButton(Button button, TMP_Text label, string text, Action callback)
        {
            if (button == null)
            {
                return;
            }

            if (label != null)
            {
                label.text = text ?? string.Empty;
            }

            button.onClick.RemoveAllListeners();
            if (callback != null)
            {
                button.onClick.AddListener(() => callback.Invoke());
            }
        }

        private void SetButtonsVisible(bool isVisible)
        {
            if (_primaryButton != null)
            {
                _primaryButton.gameObject.SetActive(isVisible);
            }

            if (_secondaryButton != null)
            {
                _secondaryButton.gameObject.SetActive(isVisible);
            }
        }

        private static void RemoveButtonListeners(Button button)
        {
            if (button != null)
            {
                button.onClick.RemoveAllListeners();
            }
        }

        #endregion
    }
}
