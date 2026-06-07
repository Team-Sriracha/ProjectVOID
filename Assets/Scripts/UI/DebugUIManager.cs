using FishNet;
using FishNet.Managing.Timing;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

/// <summary>
/// 디버그 UI: FPS, RTT, 서버 세션 정보를 화면에 표시
/// F3 키로 디버그 버튼 전체를 토글하고, 패널은 버튼 클릭으로 열고 닫습니다.
/// </summary>
public class DebugUIManager : MonoBehaviour
{
    #region Singleton

    private static DebugUIManager _instance;
    public static DebugUIManager Instance => _instance;

    #endregion

    #region Serialized Fields

    [Header("UI 설정")]
    [SerializeField] private GameObject _debugPanel;
    [SerializeField] private TextMeshProUGUI _debugText;
    [SerializeField] private Button _toggleDebugButton;
    [SerializeField] private Key _toggleKey = Key.F3;

    [Header("업데이트 설정")]
    [SerializeField] private float _updateInterval = 0.1f;

    [Header("사운드")]
    [SerializeField] private AudioCue _toggleAudioCue;

    #endregion

    #region Private Fields

    private bool _isToolVisible = true;
    private bool _isPanelVisible = false;
    private float _lastUpdateTime = 0f;
    
    // FPS 계산용
    private int _frameCount = 0;
    private float _fpsAccumulatedTime = 0f;
    private float _currentFPS = 0f;
    private TimeManager _subscribedTimeManager;
    private long _lastRoundTripTimeMs = -1;
    private float _lastRoundTripTimeUpdateTime = -1f;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        if (_instance == null)
        {
            _instance = this;
            DontDestroyOnLoad(gameObject);

            // 버튼 리스너 연결
            if (_toggleDebugButton != null)
            {
                _toggleDebugButton.onClick.AddListener(ToggleDebugPanel);
            }

            ApplyToolVisibility();
        }
        else
        {
            Destroy(gameObject);
            return;
        }
    }

    private void Update()
    {
        // 툴 전체 표시 토글
        if (_toggleKey != Key.None && Keyboard.current != null && Keyboard.current[_toggleKey].wasPressedThisFrame)
        {
            ToggleDebugToolVisibility();
        }

        // FPS 계산 (항상)
        CalculateFPS();
        EnsureTimeManagerSubscription();

        // UI가 보일 때만 업데이트
        if (_isPanelVisible && Time.time - _lastUpdateTime >= _updateInterval)
        {
            _lastUpdateTime = Time.time;
            UpdateDebugText();
        }
    }

    private void OnDestroy()
    {
        if (_toggleDebugButton != null)
        {
            _toggleDebugButton.onClick.RemoveListener(ToggleDebugPanel);
        }

        if (_instance == this)
        {
            _instance = null;
        }

        UnsubscribeTimeManager();
    }

    #endregion

    #region Public Methods

    /// <summary>
    /// 디버그 패널 토글
    /// </summary>
    public void ToggleDebugPanel()
    {
        if (!_isToolVisible)
        {
            _isToolVisible = true;
        }

        PlayToggleAudio();
        _isPanelVisible = !_isPanelVisible;
        ApplyToolVisibility();

        if (_isPanelVisible)
        {
            UpdateDebugText();
        }
    }

    /// <summary>
    /// 디버그 패널 표시
    /// </summary>
    public void ShowDebugPanel()
    {
        _isToolVisible = true;
        _isPanelVisible = true;
        ApplyToolVisibility();
        UpdateDebugText();
    }

    /// <summary>
    /// 디버그 패널 숨김
    /// </summary>
    public void HideDebugPanel()
    {
        _isPanelVisible = false;
        ApplyToolVisibility();
    }

    #endregion

    #region Private Methods

    private void CalculateFPS()
    {
        _frameCount++;
        _fpsAccumulatedTime += Time.unscaledDeltaTime;

        // 0.5초마다 FPS 계산
        if (_fpsAccumulatedTime >= 0.5f)
        {
            _currentFPS = _frameCount / _fpsAccumulatedTime;
            _frameCount = 0;
            _fpsAccumulatedTime = 0f;
        }
    }

    private void ToggleDebugToolVisibility()
    {
        _isToolVisible = !_isToolVisible;

        if (!_isToolVisible)
        {
            _isPanelVisible = false;
        }

        PlayToggleAudio();
        ApplyToolVisibility();
    }

    private void ApplyToolVisibility()
    {
        if (_toggleDebugButton != null)
        {
            _toggleDebugButton.gameObject.SetActive(_isToolVisible);
        }

        if (_debugPanel != null)
        {
            _debugPanel.SetActive(_isToolVisible && _isPanelVisible);
        }
    }

    private void PlayToggleAudio()
    {
        AudioManager.Instance?.PlayUi(_toggleAudioCue);
    }

    private void UpdateDebugText()
    {
        if (_debugText == null) return;

        System.Text.StringBuilder sb = new System.Text.StringBuilder();

        // FPS
        sb.AppendLine($"<b>FPS:</b> {_currentFPS:F1}");

        // RTT (Ping)
        string rttValue = GetRTTString();
        sb.AppendLine($"<b>RTT:</b> {rttValue}");

        // 연결 상태
        string connectionStatus = GetConnectionStatus();
        sb.AppendLine($"<b>연결:</b> {connectionStatus}");

        // 서버 세션 정보
        if (MatchmakingManager.Instance != null)
        {
            // 게임 모드
            var gameMode = MatchmakingManager.Instance.CurrentGameMode;
            sb.AppendLine($"<b>모드:</b> {GetGameModeString(gameMode)}");

            // 방 코드 (있을 경우)
            string roomCode = MatchmakingManager.Instance.RoomCode;
            if (!string.IsNullOrEmpty(roomCode))
            {
                sb.AppendLine($"<b>방코드:</b> {roomCode}");
            }

            // 플레이어 수
            int currentPlayers = MatchmakingManager.Instance.CurrentPlayers;
            int maxPlayers = MatchmakingManager.Instance.MaxPlayers;
            if (maxPlayers > 0)
            {
                sb.AppendLine($"<b>플레이어:</b> {currentPlayers}/{maxPlayers}");
            }
        }

        // 로컬 플레이어 스탯 정보
        if (InstanceFinder.ClientManager != null && InstanceFinder.ClientManager.Connection != null)
        {
            var localPlayer = InstanceFinder.ClientManager.Connection.FirstObject;
            if (localPlayer != null)
            {
                sb.AppendLine();
                sb.AppendLine("<b>[Player Stats]</b>");

                var combat = localPlayer.GetComponent<PlayerCombat>();
                if (combat != null)
                {
                    sb.AppendLine($"<b>HP:</b> {Mathf.CeilToInt(combat.HP.Value)} / {Mathf.CeilToInt(combat.MaxHP)}");
                    sb.AppendLine($"<b>Shield:</b> {Mathf.CeilToInt(combat.Shield.Value)} / {Mathf.CeilToInt(combat.MaxShield)}");
                    sb.AppendLine($"<b>LV:</b> {combat.Level.Value}");
                    sb.AppendLine($"<b>XP:</b> {Mathf.FloorToInt(combat.CurrentXP.Value)} / {Mathf.FloorToInt(combat.XPToNextLevel)}");
                }

                var controller = localPlayer.GetComponent<PlayerController>();
                if (controller != null)
                {
                    sb.AppendLine($"<b>Move Speed:</b> {controller.GetCurrentMoveSpeed():F1}");
                    sb.AppendLine($"<b>Dash Speed:</b> {controller.GetDashSpeed():F1}");
                    sb.AppendLine($"<b>Dash Cooldown:</b> {controller.GetDashCooldown():F2}s");
                }

                var weapon = localPlayer.GetComponent<NetworkedWeapon>();
                if (weapon != null)
                {
                    if (weapon.CurrentWeaponData != null)
                    {
                        sb.AppendLine($"<b>Weapon:</b> {weapon.CurrentWeaponData.ItemName}");
                        
                        // GunData인 경우 발사 방식 표시
                        if (weapon.CurrentWeaponData is GunData gun)
                        {
                            // Reload Speed만 표시
                            sb.AppendLine($" - Reload Speed: {weapon.EffectiveReloadTime:F2}s");
                        }
                        
                        sb.AppendLine($" - Dmg: {weapon.GetFinalDamage():F0}");
                        sb.AppendLine($" - AtkDelay: {weapon.EffectiveAttackDelay:F2}s");
                    }
                }

                var armor = localPlayer.GetComponent<NetworkedArmor>();
                if (armor != null)
                {
                    // [Fix] 단순 기본 방어력이 아닌 카드 보너스가 적용된 EffectiveDefense 사용
                    if (combat != null)
                    {
                        sb.AppendLine($"<b>Defense:</b> {combat.EffectiveDefense:F0}");
                    }
                    else
                    {
                        sb.AppendLine($"<b>Defense:</b> {armor.CurrentDefense:F0}");
                    }
                }
            }
        }

        _debugText.text = sb.ToString();
    }

    private string GetRTTString()
    {
        if (!InstanceFinder.IsClientStarted)
        {
            return "-";
        }

        try
        {
            TimeManager timeManager = InstanceFinder.TimeManager;
            if (timeManager != null)
            {
                EnsureTimeManagerSubscription();
                long currentRttMs = timeManager.RoundTripTime;
                if (currentRttMs > 0)
                {
                    _lastRoundTripTimeMs = currentRttMs;
                    _lastRoundTripTimeUpdateTime = Time.unscaledTime;
                }

                if (_lastRoundTripTimeMs > 0)
                {
                    float elapsedSinceUpdate = Time.unscaledTime - _lastRoundTripTimeUpdateTime;
                    float staleThreshold = Mathf.Max(timeManager.PingInterval * 3f, 3f);
                    long pingMs = _lastRoundTripTimeMs / 2;
                    string staleSuffix = elapsedSinceUpdate > staleThreshold ? " / 응답 지연" : string.Empty;
                    return $"{_lastRoundTripTimeMs} ms (Ping: {pingMs} ms{staleSuffix})";
                }

                if (InstanceFinder.IsServerStarted)
                {
                    return "Local Host";
                }

                return "측정 중";
            }
        }
        catch
        {
            // RTT 접근 실패 시
        }

        return "-";
    }

    private void EnsureTimeManagerSubscription()
    {
        TimeManager timeManager = InstanceFinder.TimeManager;
        if (_subscribedTimeManager == timeManager)
        {
            return;
        }

        UnsubscribeTimeManager();

        _subscribedTimeManager = timeManager;
        if (_subscribedTimeManager != null)
        {
            _subscribedTimeManager.OnRoundTripTimeUpdated += OnRoundTripTimeUpdated;
        }
    }

    private void UnsubscribeTimeManager()
    {
        if (_subscribedTimeManager == null)
        {
            return;
        }

        _subscribedTimeManager.OnRoundTripTimeUpdated -= OnRoundTripTimeUpdated;
        _subscribedTimeManager = null;
    }

    private void OnRoundTripTimeUpdated(long roundTripTimeMs)
    {
        if (roundTripTimeMs <= 0)
        {
            return;
        }

        _lastRoundTripTimeMs = roundTripTimeMs;
        _lastRoundTripTimeUpdateTime = Time.unscaledTime;
    }

    private string GetConnectionStatus()
    {
        bool isServer = InstanceFinder.IsServerStarted;
        bool isClient = InstanceFinder.IsClientStarted;

        if (isServer && isClient)
        {
            return "Host";
        }
        else if (isServer)
        {
            return "Server";
        }
        else if (isClient)
        {
            return "Client";
        }
        else
        {
            return "Offline";
        }
    }

    private string GetGameModeString(GameMode mode)
    {
        return mode switch
        {
            GameMode.FourPlayer => "4인전",
            GameMode.EightPlayer => "8인전",
            GameMode.Ranked => "랭크 8인",
            GameMode.Custom => "커스텀",
            GameMode.PracticeRange => "연습장",
            _ => "없음"
        };
    }

    #endregion
}
