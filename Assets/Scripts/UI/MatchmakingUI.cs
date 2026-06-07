using System.Threading.Tasks;
using TMPro;
using ProjectVoid.App;
using ProjectVoid.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using FishNet;

/// <summary>
/// 매칭 UI 관리
/// 플레이어 수, 대기 상태, 방 코드 등 표시
/// </summary>
public class MatchmakingUI : MonoBehaviour
{
    #region Serialized Fields

    [Header("UI Elements")]
    [SerializeField] private TMP_Text _statusText;
    [SerializeField] private TMP_Text _playerCountText;
    [SerializeField] private TMP_Text _roomCodeText;
    [SerializeField] private Button _cancelButton;

    [Header("Optional")]
    [SerializeField] private TMP_Text _modeText;
    [SerializeField] private TMP_Text _mapText;
    [SerializeField] private GameObject _loadingIndicator;

    [Header("사운드")]
    [SerializeField] private AudioCue _uiClickAudioCue;

    [Header("커서")]
    [SerializeField] private Texture2D _buttonCursor;
    [SerializeField] private Vector2 _buttonCursorHotspot = new(8f, 8f);

    #endregion

    #region Private Fields

    private MatchmakingManager _matchmakingManager;

    #endregion

    #region Unity Lifecycle

    private async void Start()
    {
        Debug.Log("[MatchmakingUI] Start - Matchmaking 씬에서 대기 UI 초기화");

        // 서버 모드인 경우 UI 비활성화
        if (InstanceFinder.IsServerStarted && !InstanceFinder.IsClientStarted)
        {
            if (_statusText) _statusText.gameObject.SetActive(false);
            if (_playerCountText) _playerCountText.gameObject.SetActive(false);
            if (_roomCodeText) _roomCodeText.gameObject.SetActive(false);
            if (_cancelButton) _cancelButton.gameObject.SetActive(false);
            this.enabled = false;
            return;
        }

        // MatchmakingManager 찾기 (DontDestroyOnLoad)
        _matchmakingManager = MatchmakingManager.Instance;
        if (_matchmakingManager == null)
        {
            _matchmakingManager = FindFirstObjectByType<MatchmakingManager>();
        }

        if (_matchmakingManager == null)
        {
            Debug.LogWarning("[MatchmakingUI] MatchmakingManager not found! Returning to Lobby.");
            if (AppRoot.TryGet(out AppRoot appRoot))
            {
                _ = appRoot.SceneTransitions.GoToAsync(SceneRouteId.Lobby, SceneTransitionOptions.Default);
            }

            return;
        }

        // 이벤트 등록
        _matchmakingManager.OnMatchmakingUIUpdate += OnStatusUpdate;
        _matchmakingManager.OnPlayerCountChanged += OnPlayerCountChanged;
        _matchmakingManager.OnCustomRoomCreated += OnRoomCodeReceived;
        _matchmakingManager.OnRoomJoined += OnRoomCodeReceived;
        _matchmakingManager.OnMatchmakingCancelled += OnMatchmakingCancelled;

        // 취소 버튼 이벤트
        if (_cancelButton != null)
        {
            _cancelButton.onClick.AddListener(OnCancelClicked);
        }

        // 초기값 설정
        UpdateUI();

        await WaitForCurrentSceneTransitionAsync();
        await Task.Yield();

        if (this == null || !isActiveAndEnabled || _matchmakingManager == null)
        {
            return;
        }

        // Matchmaking 씬 로드 완료 및 서버 접속 시작
        Debug.Log("[MatchmakingUI] Executing prepared matchmaking...");
        _matchmakingManager.ExecuteMatchmaking();
    }

    private void Update()
    {
        UpdateCursorState();

        // Loading Indicator 회전 애니메이션 (시각적 효과만 Update 유지)
        if (_loadingIndicator != null && _loadingIndicator.activeSelf)
        {
            _loadingIndicator.transform.Rotate(0, 0, -200f * Time.deltaTime);
        }
    }

    private void OnDestroy()
    {
        if (_matchmakingManager != null)
        {
            _matchmakingManager.OnMatchmakingUIUpdate -= OnStatusUpdate;
            _matchmakingManager.OnPlayerCountChanged -= OnPlayerCountChanged;
            _matchmakingManager.OnCustomRoomCreated -= OnRoomCodeReceived;
            _matchmakingManager.OnRoomJoined -= OnRoomCodeReceived;
            _matchmakingManager.OnMatchmakingCancelled -= OnMatchmakingCancelled;
        }

        if (_cancelButton != null)
        {
            _cancelButton.onClick.RemoveListener(OnCancelClicked);
        }

        UICursorUtility.ApplyDefaultCursor();
    }

    #endregion

    #region Private Methods

    private static async Task WaitForCurrentSceneTransitionAsync()
    {
        if (!AppRoot.TryGet(out AppRoot appRoot) || appRoot.SceneTransitions == null)
        {
            return;
        }

        await appRoot.SceneTransitions.WaitUntilIdleAsync();
    }

    private void UpdateCursorState()
    {
        if (UICursorUtility.TryApplyButtonCursor(_buttonCursor, _buttonCursorHotspot))
        {
            return;
        }

        UICursorUtility.ApplyDefaultCursor();
    }

    private void UpdatePlayerCountFromNetwork()
    {
        if (_playerCountText == null || _matchmakingManager == null) return;

        int currentPlayers = _matchmakingManager.CurrentPlayers;
        int targetPlayers = _matchmakingManager.MaxPlayers;

        if (targetPlayers <= 0)
        {
            var gameState = GameStateManager.Instance;
            if (gameState != null && gameState.TargetPlayerCount.Value > 0)
            {
                targetPlayers = gameState.TargetPlayerCount.Value;
            }
        }

        if (targetPlayers > 0)
        {
            _playerCountText.text = $"{currentPlayers}/{targetPlayers}";
        }
        else
        {
            _playerCountText.text = $"{currentPlayers}/...";
        }
    }

    private void UpdateUI()
    {
        if (_matchmakingManager == null) return;

        if (_statusText != null)
        {
            _statusText.text = ResolveMatchmakingStatus(_matchmakingManager.StatusMessage);
        }

        if (_playerCountText != null)
        {
            _playerCountText.text = $"{_matchmakingManager.CurrentPlayers}/{_matchmakingManager.MaxPlayers}";
        }

        UpdateRoomCodeDisplay();
        UpdateModeDisplay();
        UpdateMapDisplay();
    }

    private void UpdateRoomCodeDisplay()
    {
        if (_roomCodeText == null || _matchmakingManager == null) return;

        if (_matchmakingManager.IsCustomGame && !string.IsNullOrEmpty(_matchmakingManager.RoomCode))
        {
            _roomCodeText.gameObject.SetActive(true);
            string formattedCode = _matchmakingManager.RoomCode?.ToUpper().Trim() ?? "";
            _roomCodeText.text = $"방 코드: {formattedCode}";
        }
        else
        {
            _roomCodeText.gameObject.SetActive(false);
        }
    }

    private void UpdateCancelButtonState()
    {
        if (_cancelButton == null || _matchmakingManager == null) return;

        var state = _matchmakingManager.CurrentState;
        bool canCancel = state != MatchmakingState.ConnectingToServer &&
                         !_matchmakingManager.IsCleanupInProgress;

        _cancelButton.interactable = canCancel;
    }

    private void UpdateModeDisplay()
    {
        if (_modeText == null || _matchmakingManager == null) return;

        GameMode mode = _matchmakingManager.CurrentGameMode;
        if (mode == GameMode.None)
        {
            _modeText.gameObject.SetActive(false);
            return;
        }

        _modeText.gameObject.SetActive(true);
        _modeText.text = $"모드: {ResolveModeDisplayName(mode)}";
    }

    private void UpdateMapDisplay()
    {
        if (_mapText == null || _matchmakingManager == null) return;

        CustomRoomSettings settings = _matchmakingManager.CurrentCustomRoomSettings;
        if (settings.IsEnabled && !string.IsNullOrWhiteSpace(settings.MapTemplateName))
        {
            _mapText.gameObject.SetActive(true);
            _mapText.text = $"맵: {settings.MapTemplateName}";
            return;
        }

        _mapText.gameObject.SetActive(false);
    }

    private static string ResolveMatchmakingStatus(string status)
    {
        if (string.IsNullOrWhiteSpace(status) || status == "Idle")
        {
            return "매칭 준비 중...";
        }

        if (IsGameTransitionStatus(status))
        {
            return "매칭 완료";
        }

        return status;
    }

    private static bool IsGameTransitionStatus(string status)
    {
        return status == "게임 로딩 중..." ||
               status == "게임 시작!" ||
               status == "연습장 로딩 중..." ||
               status == "연습장 시작됨";
    }

    private static string ResolveModeDisplayName(GameMode mode)
    {
        GameModeDefinition definition = GameModeCatalog.GetByMode(mode);
        if (definition != null && !string.IsNullOrWhiteSpace(definition.DisplayName))
        {
            return definition.DisplayName;
        }

        switch (mode)
        {
            case GameMode.FourPlayer:
                return "4인 매칭";
            case GameMode.EightPlayer:
                return "8인 매칭";
            case GameMode.Custom:
                return "커스텀 방";
            case GameMode.PracticeRange:
                return "연습장";
            case GameMode.Ranked:
                return "랭크";
            default:
                return mode.ToString();
        }
    }

    #endregion

    #region Event Handlers

    private void OnPlayerCountChanged(int current, int max)
    {
        UpdatePlayerCountFromNetwork();
    }

    private void OnRoomCodeReceived(string roomCode)
    {
        UpdateRoomCodeDisplay();
    }

    private void OnStatusUpdate(string status)
    {
        if (_statusText != null)
        {
            _statusText.text = ResolveMatchmakingStatus(status);
        }
        UpdateModeDisplay();
        UpdateMapDisplay();
        UpdateCancelButtonState(); // 상태 변경 시 버튼 상태도 갱신
    }

    private void OnCancelClicked()
    {
        AudioManager.Instance?.PlayUi(_uiClickAudioCue);
        if (_cancelButton != null)
        {
            _cancelButton.interactable = false;
        }

        _matchmakingManager?.CancelAndReturnToLobby();
    }

    private void OnMatchmakingCancelled()
    {
        UpdateCancelButtonState();
    }

    #endregion
}
