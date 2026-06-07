using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// GamePlay 씬에서 게임 시작 전 대기/카운트다운 오버레이를 표시합니다.
/// GameplayCountdownCanvas에 붙이고, 자식 CountdownPanel만 활성/비활성화합니다.
/// </summary>
public sealed class GameStartCountdownView : MonoBehaviour
{
    #region Constants

    private const int COUNTDOWN_TICK_START_SECOND = 3;

    #endregion

    #region Serialized Fields

    [Header("Panel")]
    [SerializeField] private GameObject _panel;
    [SerializeField] private CanvasGroup _panelCanvasGroup;

    [Header("Text")]
    [SerializeField] private TextMeshProUGUI _messageText;

    [Header("Timing")]
    [SerializeField] private float _gameStartHoldSeconds = 0.5f;
    [SerializeField] private float _fadeOutSeconds = 0.3f;

    [Header("사운드")]
    [SerializeField] private AudioCue _countdownTickAudioCue;
    [SerializeField] private AudioCue _countdownStartAudioCue;

    #endregion

    #region Private Fields

    private Coroutine _countdownCoroutine;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        InitializeReferences();
        HideImmediate();
    }

    private void OnDestroy()
    {
        StopCountdownCoroutine();
    }

    #endregion

    #region Public Methods

    /// <summary>
    /// 현재 GamePlay 씬의 카운트다운 뷰를 찾습니다.
    /// </summary>
    public static bool TryGetSceneView(out GameStartCountdownView view)
    {
        view = FindFirstObjectByType<GameStartCountdownView>(FindObjectsInactive.Include);
        return view != null;
    }

    /// <summary>
    /// 플레이어 대기 상태를 표시합니다.
    /// </summary>
    public void ShowWaiting()
    {
        StopCountdownCoroutine();
        ShowMessage("플레이어 대기 중...");
    }

    /// <summary>
    /// 게임 시작 카운트다운을 표시합니다.
    /// </summary>
    public void ShowCountdown(float durationSeconds)
    {
        if (!ValidateView())
        {
            return;
        }

        StopCountdownCoroutine();
        ShowPanel();
        _countdownCoroutine = StartCoroutine(CountdownRoutine(durationSeconds));
    }

    /// <summary>
    /// 카운트다운 패널을 즉시 숨깁니다.
    /// </summary>
    public void HideImmediate()
    {
        StopCountdownCoroutine();
        InitializeReferences();
        HidePanel();
    }

    #endregion

    #region Private Methods

    private void InitializeReferences()
    {
        if (_messageText == null)
        {
            _messageText = GetComponentInChildren<TextMeshProUGUI>(true);
        }

        if (_panel == null && _messageText != null)
        {
            _panel = _messageText.transform.parent != null
                ? _messageText.transform.parent.gameObject
                : null;
        }

        if (_panel == null && transform.childCount > 0)
        {
            _panel = transform.GetChild(0).gameObject;
        }

        if (_panelCanvasGroup == null && _panel != null)
        {
            _panelCanvasGroup = _panel.GetComponent<CanvasGroup>();
        }
    }

    private bool ValidateView()
    {
        InitializeReferences();

        if (_panel == null || _messageText == null)
        {
            Debug.LogWarning("[GameStartCountdownView] CountdownPanel 또는 MessageText 참조가 비어 있습니다.", this);
            return false;
        }

        return true;
    }

    private void ShowMessage(string message)
    {
        if (!ValidateView())
        {
            return;
        }

        ShowPanel();
        _messageText.text = message;
    }

    private void ShowPanel()
    {
        _panel.SetActive(true);

        if (_panelCanvasGroup != null)
        {
            _panelCanvasGroup.alpha = 1f;
            _panelCanvasGroup.interactable = true;
            _panelCanvasGroup.blocksRaycasts = true;
        }
    }

    private IEnumerator CountdownRoutine(float durationSeconds)
    {
        float remaining = Mathf.Max(0f, durationSeconds);
        int lastAnnouncedSecond = -1;

        while (remaining > 0f)
        {
            int countdownSecond = Mathf.CeilToInt(remaining);
            _messageText.text = countdownSecond.ToString();

            if (countdownSecond != lastAnnouncedSecond)
            {
                TryPlayCountdownTick(countdownSecond);
                lastAnnouncedSecond = countdownSecond;
            }

            yield return null;
            remaining -= Time.deltaTime;
        }

        _messageText.text = "게임 시작!";
        AudioManager.Instance?.PlayUi(_countdownStartAudioCue);

        if (_gameStartHoldSeconds > 0f)
        {
            yield return new WaitForSeconds(_gameStartHoldSeconds);
        }

        yield return FadeOutAsync();
        HidePanel();
        _countdownCoroutine = null;
    }

    private IEnumerator FadeOutAsync()
    {
        if (_panelCanvasGroup == null || _fadeOutSeconds <= 0f)
        {
            yield break;
        }

        float elapsed = 0f;
        float startAlpha = _panelCanvasGroup.alpha;
        while (elapsed < _fadeOutSeconds)
        {
            elapsed += Time.deltaTime;
            _panelCanvasGroup.alpha = Mathf.Lerp(startAlpha, 0f, elapsed / _fadeOutSeconds);
            yield return null;
        }

        _panelCanvasGroup.alpha = 0f;
    }

    private void HidePanel()
    {
        if (_messageText != null)
        {
            _messageText.text = string.Empty;
        }

        if (_panelCanvasGroup != null)
        {
            _panelCanvasGroup.alpha = 0f;
            _panelCanvasGroup.interactable = false;
            _panelCanvasGroup.blocksRaycasts = false;
        }

        if (_panel != null)
        {
            _panel.SetActive(false);
        }
    }

    private void TryPlayCountdownTick(int countdownSecond)
    {
        if (countdownSecond > COUNTDOWN_TICK_START_SECOND)
        {
            return;
        }

        AudioManager.Instance?.PlayUi(_countdownTickAudioCue);
    }

    private void StopCountdownCoroutine()
    {
        if (_countdownCoroutine == null)
        {
            return;
        }

        StopCoroutine(_countdownCoroutine);
        _countdownCoroutine = null;
    }

    #endregion
}
