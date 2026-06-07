using System;
using TMPro;
using ProjectVoid.Map;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectVoid.Practice
{
    /// <summary>
    /// GamePlayTest 씬에 직접 배치된 시작 설정 UI를 제어합니다.
    /// </summary>
    public sealed class GamePlayTestSetupUI : MonoBehaviour
    {
        #region Constants

        private const int MIN_TOTAL_PLAYER_COUNT = 1;
        private const int MAX_TOTAL_PLAYER_COUNT = 8;
        private const int MIN_BOT_PLAYER_COUNT = 0;
        private const int MAX_BOT_PLAYER_COUNT = 7;
        private const int MIN_GAME_TIME_MINUTES = 1;
        private const int MAX_GAME_TIME_MINUTES = 30;
        private const int MIN_LOCAL_PORT = 1;
        private const int MAX_LOCAL_PORT = ushort.MaxValue;
        private const int LOCAL_PORT_STEP = 1;
        private const int LOCAL_RETRY_COUNT_MIN = 1;
        private const int LOCAL_RETRY_COUNT_MAX = 60;
        private const float RETRY_DELAY_MIN = 0.1f;
        private const float RETRY_DELAY_MAX = 5f;
        private const float DELAY_STEP_SECONDS = 0.1f;
        private const float BOT_DELAY_MIN = 0f;
        private const float BOT_DELAY_MAX = 10f;

        #endregion

        #region Serialized Fields

        [Header("루트")]
        [SerializeField] private GameObject _panelRoot;

        [Header("기본 설정 텍스트")]
        [SerializeField] private TMP_Text _connectionModeText;
        [SerializeField] private TMP_Text _targetPlayerCountText;
        [SerializeField] private TMP_Text _mapTemplateText;
        [SerializeField] private TMP_Text _gameModeConfigText;
        [SerializeField] private TMP_Text _gameTimeText;

        [Header("멀티플레이 설정 텍스트")]
        [SerializeField] private TMP_Text _localAddressText;
        [SerializeField] private TMP_Text _localPortText;
        [SerializeField] private TMP_Text _localClientRetryCountText;
        [SerializeField] private TMP_Text _localClientRetryDelayText;

        [Header("봇 설정 텍스트")]
        [SerializeField] private TMP_Text _botPlayerCountText;
        [SerializeField] private TMP_Text _botAutoFireText;
        [SerializeField] private TMP_Text _botInfiniteAmmoText;
        [SerializeField] private TMP_Text _botSpawnDelayText;
        [SerializeField] private TMP_Text _botInitialFireDelayText;
        [SerializeField] private TMP_Text _botTestGunItemIdText;

        [Header("상태 텍스트")]
        [SerializeField] private TMP_Text _statusText;

        [Header("기본 설정 버튼")]
        [SerializeField] private Button _connectionModePreviousButton;
        [SerializeField] private Button _connectionModeNextButton;
        [SerializeField] private Button _targetPlayerCountPreviousButton;
        [SerializeField] private Button _targetPlayerCountNextButton;
        [SerializeField] private Button _mapTemplatePreviousButton;
        [SerializeField] private Button _mapTemplateNextButton;
        [SerializeField] private Button _gameModeConfigPreviousButton;
        [SerializeField] private Button _gameModeConfigNextButton;
        [SerializeField] private Button _gameTimePreviousButton;
        [SerializeField] private Button _gameTimeNextButton;

        [Header("멀티플레이 설정 버튼")]
        [SerializeField] private Button _localAddressPreviousButton;
        [SerializeField] private Button _localAddressNextButton;
        [SerializeField] private Button _localPortPreviousButton;
        [SerializeField] private Button _localPortNextButton;
        [SerializeField] private Button _localClientRetryCountPreviousButton;
        [SerializeField] private Button _localClientRetryCountNextButton;
        [SerializeField] private Button _localClientRetryDelayPreviousButton;
        [SerializeField] private Button _localClientRetryDelayNextButton;

        [Header("봇 설정 버튼")]
        [SerializeField] private Button _botPlayerCountPreviousButton;
        [SerializeField] private Button _botPlayerCountNextButton;
        [SerializeField] private Button _botAutoFireToggleButton;
        [SerializeField] private Button _botInfiniteAmmoToggleButton;
        [SerializeField] private Button _botSpawnDelayPreviousButton;
        [SerializeField] private Button _botSpawnDelayNextButton;
        [SerializeField] private Button _botInitialFireDelayPreviousButton;
        [SerializeField] private Button _botInitialFireDelayNextButton;
        [SerializeField] private Button _botTestGunItemIdPreviousButton;
        [SerializeField] private Button _botTestGunItemIdNextButton;

        [Header("시작 버튼")]
        [SerializeField] private Button _startButton;

        [Header("선택 옵션")]
        [SerializeField] private MapLayoutTemplate[] _mapTemplateOptions;
        [SerializeField] private GameModeConfig[] _gameModeConfigOptions;
        [SerializeField] private string[] _localAddressOptions = { "localhost", "127.0.0.1" };
        [SerializeField] private string[] _botTestGunItemIdOptions = { "Rifle", "Pistol", "Shotgun", "Sniper", "GrenadeLauncher" };

        #endregion

        #region Private Fields

        private readonly GamePlayTestBootstrap.GamePlayTestConnectionMode[] _connectionModeOptions =
        {
            GamePlayTestBootstrap.GamePlayTestConnectionMode.OfflinePractice,
            GamePlayTestBootstrap.GamePlayTestConnectionMode.LocalMultiplayerAuto,
            GamePlayTestBootstrap.GamePlayTestConnectionMode.LocalMultiplayerHost,
            GamePlayTestBootstrap.GamePlayTestConnectionMode.LocalMultiplayerClient
        };

        private GamePlayTestBootstrap _bootstrap;
        private GamePlayTestBootstrap.GamePlayTestConnectionMode _selectedConnectionMode;
        private int _selectedTargetPlayerCount;
        private int _selectedMapTemplateIndex;
        private int _selectedGameModeConfigIndex;
        private int _selectedGameTimeMinutes;
        private int _selectedLocalAddressIndex;
        private int _selectedLocalPort;
        private int _selectedLocalClientRetryCount;
        private float _selectedLocalClientRetryDelaySeconds;
        private int _selectedBotPlayerCount;
        private bool _isBotAutoFireEnabled;
        private bool _isBotInfiniteAmmoEnabled;
        private float _selectedBotSpawnDelaySeconds;
        private float _selectedBotInitialFireDelaySeconds;
        private int _selectedBotTestGunItemIdIndex;

        #endregion

        #region Unity Lifecycle

        private void Awake()
        {
            BindButtons();
            SetPanelVisible(false);
        }

        private void OnDestroy()
        {
            UnbindButtons();
        }

        #endregion

        #region Public API

        /// <summary>
        /// 설정 UI를 열고 Bootstrap의 현재 설정을 UI에 반영합니다.
        /// </summary>
        /// <param name="bootstrap">시작 설정을 적용할 GamePlayTestBootstrap입니다.</param>
        public void Show(GamePlayTestBootstrap bootstrap)
        {
            _bootstrap = bootstrap;
            ApplyInitialSettings();
            RefreshTexts();
            SetPanelVisible(true);
            SetStatus("전체 설정을 확인한 뒤 시작하세요. Local Host에서는 목표 인원에 봇도 포함됩니다.");
        }

        #endregion

        #region Button Handlers - Basic

        private void SelectPreviousConnectionMode()
        {
            int currentIndex = Array.IndexOf(_connectionModeOptions, _selectedConnectionMode);
            int nextIndex = WrapIndex(currentIndex - 1, _connectionModeOptions.Length);
            _selectedConnectionMode = _connectionModeOptions[nextIndex];
            RefreshTexts();
        }

        private void SelectNextConnectionMode()
        {
            int currentIndex = Array.IndexOf(_connectionModeOptions, _selectedConnectionMode);
            int nextIndex = WrapIndex(currentIndex + 1, _connectionModeOptions.Length);
            _selectedConnectionMode = _connectionModeOptions[nextIndex];
            RefreshTexts();
        }

        private void DecreaseTargetPlayerCount()
        {
            _selectedTargetPlayerCount = Mathf.Max(MIN_TOTAL_PLAYER_COUNT, _selectedTargetPlayerCount - 1);
            ClampBotCountForTargetPlayers();
            RefreshTexts();
        }

        private void IncreaseTargetPlayerCount()
        {
            _selectedTargetPlayerCount = Mathf.Min(MAX_TOTAL_PLAYER_COUNT, _selectedTargetPlayerCount + 1);
            RefreshTexts();
        }

        private void SelectPreviousMapTemplate()
        {
            SelectPreviousIndex(ref _selectedMapTemplateIndex, _mapTemplateOptions);
        }

        private void SelectNextMapTemplate()
        {
            SelectNextIndex(ref _selectedMapTemplateIndex, _mapTemplateOptions);
        }

        private void SelectPreviousGameModeConfig()
        {
            SelectPreviousIndex(ref _selectedGameModeConfigIndex, _gameModeConfigOptions);
        }

        private void SelectNextGameModeConfig()
        {
            SelectNextIndex(ref _selectedGameModeConfigIndex, _gameModeConfigOptions);
        }

        private void DecreaseGameTime()
        {
            _selectedGameTimeMinutes = Mathf.Max(MIN_GAME_TIME_MINUTES, _selectedGameTimeMinutes - 1);
            RefreshTexts();
        }

        private void IncreaseGameTime()
        {
            _selectedGameTimeMinutes = Mathf.Min(MAX_GAME_TIME_MINUTES, _selectedGameTimeMinutes + 1);
            RefreshTexts();
        }

        #endregion

        #region Button Handlers - Multiplayer

        private void SelectPreviousLocalAddress()
        {
            SelectPreviousStringIndex(ref _selectedLocalAddressIndex, _localAddressOptions);
        }

        private void SelectNextLocalAddress()
        {
            SelectNextStringIndex(ref _selectedLocalAddressIndex, _localAddressOptions);
        }

        private void DecreaseLocalPort()
        {
            _selectedLocalPort = Mathf.Max(MIN_LOCAL_PORT, _selectedLocalPort - LOCAL_PORT_STEP);
            RefreshTexts();
        }

        private void IncreaseLocalPort()
        {
            _selectedLocalPort = Mathf.Min(MAX_LOCAL_PORT, _selectedLocalPort + LOCAL_PORT_STEP);
            RefreshTexts();
        }

        private void DecreaseLocalClientRetryCount()
        {
            _selectedLocalClientRetryCount = Mathf.Max(LOCAL_RETRY_COUNT_MIN, _selectedLocalClientRetryCount - 1);
            RefreshTexts();
        }

        private void IncreaseLocalClientRetryCount()
        {
            _selectedLocalClientRetryCount = Mathf.Min(LOCAL_RETRY_COUNT_MAX, _selectedLocalClientRetryCount + 1);
            RefreshTexts();
        }

        private void DecreaseLocalClientRetryDelay()
        {
            _selectedLocalClientRetryDelaySeconds = ClampStep(_selectedLocalClientRetryDelaySeconds - DELAY_STEP_SECONDS, RETRY_DELAY_MIN, RETRY_DELAY_MAX);
            RefreshTexts();
        }

        private void IncreaseLocalClientRetryDelay()
        {
            _selectedLocalClientRetryDelaySeconds = ClampStep(_selectedLocalClientRetryDelaySeconds + DELAY_STEP_SECONDS, RETRY_DELAY_MIN, RETRY_DELAY_MAX);
            RefreshTexts();
        }

        #endregion

        #region Button Handlers - Bot

        private void DecreaseBotPlayerCount()
        {
            _selectedBotPlayerCount = Mathf.Max(MIN_BOT_PLAYER_COUNT, _selectedBotPlayerCount - 1);
            RefreshTexts();
        }

        private void IncreaseBotPlayerCount()
        {
            _selectedBotPlayerCount = Mathf.Min(GetMaxBotPlayerCountForCurrentMode(), _selectedBotPlayerCount + 1);
            RefreshTexts();
        }

        private void ToggleBotAutoFire()
        {
            _isBotAutoFireEnabled = !_isBotAutoFireEnabled;
            RefreshTexts();
        }

        private void ToggleBotInfiniteAmmo()
        {
            _isBotInfiniteAmmoEnabled = !_isBotInfiniteAmmoEnabled;
            RefreshTexts();
        }

        private void DecreaseBotSpawnDelay()
        {
            _selectedBotSpawnDelaySeconds = ClampStep(_selectedBotSpawnDelaySeconds - DELAY_STEP_SECONDS, BOT_DELAY_MIN, BOT_DELAY_MAX);
            RefreshTexts();
        }

        private void IncreaseBotSpawnDelay()
        {
            _selectedBotSpawnDelaySeconds = ClampStep(_selectedBotSpawnDelaySeconds + DELAY_STEP_SECONDS, BOT_DELAY_MIN, BOT_DELAY_MAX);
            RefreshTexts();
        }

        private void DecreaseBotInitialFireDelay()
        {
            _selectedBotInitialFireDelaySeconds = ClampStep(_selectedBotInitialFireDelaySeconds - DELAY_STEP_SECONDS, BOT_DELAY_MIN, BOT_DELAY_MAX);
            RefreshTexts();
        }

        private void IncreaseBotInitialFireDelay()
        {
            _selectedBotInitialFireDelaySeconds = ClampStep(_selectedBotInitialFireDelaySeconds + DELAY_STEP_SECONDS, BOT_DELAY_MIN, BOT_DELAY_MAX);
            RefreshTexts();
        }

        private void SelectPreviousBotTestGunItemId()
        {
            SelectPreviousStringIndex(ref _selectedBotTestGunItemIdIndex, _botTestGunItemIdOptions);
        }

        private void SelectNextBotTestGunItemId()
        {
            SelectNextStringIndex(ref _selectedBotTestGunItemIdIndex, _botTestGunItemIdOptions);
        }

        #endregion

        #region Start

        private void StartSelectedSession()
        {
            if (_bootstrap == null)
            {
                SetStatus("GamePlayTestBootstrap 참조가 없어 시작할 수 없습니다.");
                return;
            }

            ClampBotCountForTargetPlayers();
            GamePlayTestSetupSettings settings = new GamePlayTestSetupSettings
            {
                ConnectionMode = _selectedConnectionMode,
                TargetPlayerCount = _selectedTargetPlayerCount,
                MapTemplate = GetSelectedMapTemplate(),
                GameModeConfig = GetSelectedGameModeConfig(),
                GameTimeSeconds = _selectedGameTimeMinutes * 60,
                LocalAddress = GetSelectedLocalAddress(),
                LocalPort = _selectedLocalPort,
                LocalClientRetryCount = _selectedLocalClientRetryCount,
                LocalClientRetryDelaySeconds = _selectedLocalClientRetryDelaySeconds,
                BotPlayerCount = _selectedBotPlayerCount,
                BotAutoFireEnabled = _isBotAutoFireEnabled,
                BotGrantInfiniteAmmo = _isBotInfiniteAmmoEnabled,
                BotSpawnDelaySeconds = _selectedBotSpawnDelaySeconds,
                BotInitialFireDelaySeconds = _selectedBotInitialFireDelaySeconds,
                BotTestGunItemId = GetSelectedBotTestGunItemId()
            };

            SetStatus("테스트 세션을 시작합니다...");
            SetPanelInteractable(false);
            _bootstrap.StartWithSetup(settings);
        }

        #endregion

        #region Initialization

        private void ApplyInitialSettings()
        {
            _selectedConnectionMode = _bootstrap != null
                ? _bootstrap.ConnectionMode
                : GamePlayTestBootstrap.GamePlayTestConnectionMode.OfflinePractice;
            _selectedTargetPlayerCount = Mathf.Clamp(
                _bootstrap != null ? _bootstrap.LocalMultiplayerTargetPlayers : 2,
                MIN_TOTAL_PLAYER_COUNT,
                MAX_TOTAL_PLAYER_COUNT);
            _selectedMapTemplateIndex = FindMapTemplateIndex(_bootstrap != null ? _bootstrap.MapTemplate : null);
            _selectedGameModeConfigIndex = FindGameModeConfigIndex(_bootstrap != null ? _bootstrap.GameModeConfig : null);
            int initialGameTimeSeconds = _bootstrap != null ? _bootstrap.ConfiguredGameTimeSeconds : 300;
            _selectedGameTimeMinutes = Mathf.Clamp(Mathf.CeilToInt(initialGameTimeSeconds / 60f), MIN_GAME_TIME_MINUTES, MAX_GAME_TIME_MINUTES);
            _selectedLocalAddressIndex = FindStringIndex(_localAddressOptions, _bootstrap != null ? _bootstrap.LocalMultiplayerAddress : "localhost");
            _selectedLocalPort = Mathf.Clamp(_bootstrap != null ? _bootstrap.LocalMultiplayerPort : 7777, MIN_LOCAL_PORT, MAX_LOCAL_PORT);
            _selectedLocalClientRetryCount = Mathf.Clamp(_bootstrap != null ? _bootstrap.LocalClientConnectMaxAttempts : 20, LOCAL_RETRY_COUNT_MIN, LOCAL_RETRY_COUNT_MAX);
            _selectedLocalClientRetryDelaySeconds = Mathf.Clamp(_bootstrap != null ? _bootstrap.LocalClientConnectRetryDelaySeconds : 0.5f, RETRY_DELAY_MIN, RETRY_DELAY_MAX);
            _selectedBotPlayerCount = Mathf.Clamp(
                _bootstrap != null ? _bootstrap.BotPlayerCount : 0,
                MIN_BOT_PLAYER_COUNT,
                GetMaxBotPlayerCountForCurrentMode());
            _isBotAutoFireEnabled = _bootstrap != null && _bootstrap.BotAutoFireEnabled;
            _isBotInfiniteAmmoEnabled = _bootstrap != null && _bootstrap.BotGrantInfiniteAmmo;
            _selectedBotSpawnDelaySeconds = Mathf.Clamp(_bootstrap != null ? _bootstrap.BotSpawnDelaySeconds : 0.5f, BOT_DELAY_MIN, BOT_DELAY_MAX);
            _selectedBotInitialFireDelaySeconds = Mathf.Clamp(_bootstrap != null ? _bootstrap.BotInitialFireDelaySeconds : 1f, BOT_DELAY_MIN, BOT_DELAY_MAX);
            _selectedBotTestGunItemIdIndex = FindStringIndex(_botTestGunItemIdOptions, _bootstrap != null ? _bootstrap.BotTestGunItemId : "Rifle");
            ClampBotCountForTargetPlayers();
        }

        private void BindButtons()
        {
            _connectionModePreviousButton?.onClick.AddListener(SelectPreviousConnectionMode);
            _connectionModeNextButton?.onClick.AddListener(SelectNextConnectionMode);
            _targetPlayerCountPreviousButton?.onClick.AddListener(DecreaseTargetPlayerCount);
            _targetPlayerCountNextButton?.onClick.AddListener(IncreaseTargetPlayerCount);
            _mapTemplatePreviousButton?.onClick.AddListener(SelectPreviousMapTemplate);
            _mapTemplateNextButton?.onClick.AddListener(SelectNextMapTemplate);
            _gameModeConfigPreviousButton?.onClick.AddListener(SelectPreviousGameModeConfig);
            _gameModeConfigNextButton?.onClick.AddListener(SelectNextGameModeConfig);
            _gameTimePreviousButton?.onClick.AddListener(DecreaseGameTime);
            _gameTimeNextButton?.onClick.AddListener(IncreaseGameTime);
            _localAddressPreviousButton?.onClick.AddListener(SelectPreviousLocalAddress);
            _localAddressNextButton?.onClick.AddListener(SelectNextLocalAddress);
            _localPortPreviousButton?.onClick.AddListener(DecreaseLocalPort);
            _localPortNextButton?.onClick.AddListener(IncreaseLocalPort);
            _localClientRetryCountPreviousButton?.onClick.AddListener(DecreaseLocalClientRetryCount);
            _localClientRetryCountNextButton?.onClick.AddListener(IncreaseLocalClientRetryCount);
            _localClientRetryDelayPreviousButton?.onClick.AddListener(DecreaseLocalClientRetryDelay);
            _localClientRetryDelayNextButton?.onClick.AddListener(IncreaseLocalClientRetryDelay);
            _botPlayerCountPreviousButton?.onClick.AddListener(DecreaseBotPlayerCount);
            _botPlayerCountNextButton?.onClick.AddListener(IncreaseBotPlayerCount);
            _botAutoFireToggleButton?.onClick.AddListener(ToggleBotAutoFire);
            _botInfiniteAmmoToggleButton?.onClick.AddListener(ToggleBotInfiniteAmmo);
            _botSpawnDelayPreviousButton?.onClick.AddListener(DecreaseBotSpawnDelay);
            _botSpawnDelayNextButton?.onClick.AddListener(IncreaseBotSpawnDelay);
            _botInitialFireDelayPreviousButton?.onClick.AddListener(DecreaseBotInitialFireDelay);
            _botInitialFireDelayNextButton?.onClick.AddListener(IncreaseBotInitialFireDelay);
            _botTestGunItemIdPreviousButton?.onClick.AddListener(SelectPreviousBotTestGunItemId);
            _botTestGunItemIdNextButton?.onClick.AddListener(SelectNextBotTestGunItemId);
            _startButton?.onClick.AddListener(StartSelectedSession);
        }

        private void UnbindButtons()
        {
            _connectionModePreviousButton?.onClick.RemoveListener(SelectPreviousConnectionMode);
            _connectionModeNextButton?.onClick.RemoveListener(SelectNextConnectionMode);
            _targetPlayerCountPreviousButton?.onClick.RemoveListener(DecreaseTargetPlayerCount);
            _targetPlayerCountNextButton?.onClick.RemoveListener(IncreaseTargetPlayerCount);
            _mapTemplatePreviousButton?.onClick.RemoveListener(SelectPreviousMapTemplate);
            _mapTemplateNextButton?.onClick.RemoveListener(SelectNextMapTemplate);
            _gameModeConfigPreviousButton?.onClick.RemoveListener(SelectPreviousGameModeConfig);
            _gameModeConfigNextButton?.onClick.RemoveListener(SelectNextGameModeConfig);
            _gameTimePreviousButton?.onClick.RemoveListener(DecreaseGameTime);
            _gameTimeNextButton?.onClick.RemoveListener(IncreaseGameTime);
            _localAddressPreviousButton?.onClick.RemoveListener(SelectPreviousLocalAddress);
            _localAddressNextButton?.onClick.RemoveListener(SelectNextLocalAddress);
            _localPortPreviousButton?.onClick.RemoveListener(DecreaseLocalPort);
            _localPortNextButton?.onClick.RemoveListener(IncreaseLocalPort);
            _localClientRetryCountPreviousButton?.onClick.RemoveListener(DecreaseLocalClientRetryCount);
            _localClientRetryCountNextButton?.onClick.RemoveListener(IncreaseLocalClientRetryCount);
            _localClientRetryDelayPreviousButton?.onClick.RemoveListener(DecreaseLocalClientRetryDelay);
            _localClientRetryDelayNextButton?.onClick.RemoveListener(IncreaseLocalClientRetryDelay);
            _botPlayerCountPreviousButton?.onClick.RemoveListener(DecreaseBotPlayerCount);
            _botPlayerCountNextButton?.onClick.RemoveListener(IncreaseBotPlayerCount);
            _botAutoFireToggleButton?.onClick.RemoveListener(ToggleBotAutoFire);
            _botInfiniteAmmoToggleButton?.onClick.RemoveListener(ToggleBotInfiniteAmmo);
            _botSpawnDelayPreviousButton?.onClick.RemoveListener(DecreaseBotSpawnDelay);
            _botSpawnDelayNextButton?.onClick.RemoveListener(IncreaseBotSpawnDelay);
            _botInitialFireDelayPreviousButton?.onClick.RemoveListener(DecreaseBotInitialFireDelay);
            _botInitialFireDelayNextButton?.onClick.RemoveListener(IncreaseBotInitialFireDelay);
            _botTestGunItemIdPreviousButton?.onClick.RemoveListener(SelectPreviousBotTestGunItemId);
            _botTestGunItemIdNextButton?.onClick.RemoveListener(SelectNextBotTestGunItemId);
            _startButton?.onClick.RemoveListener(StartSelectedSession);
        }

        #endregion

        #region UI Refresh

        private void RefreshTexts()
        {
            ClampBotCountForTargetPlayers();

            SetText(_connectionModeText, GetConnectionModeLabel(_selectedConnectionMode));
            SetText(_targetPlayerCountText, $"{_selectedTargetPlayerCount}명");
            SetText(_mapTemplateText, GetMapTemplateLabel(GetSelectedMapTemplate()));
            SetText(_gameModeConfigText, GetGameModeConfigLabel(GetSelectedGameModeConfig()));
            SetText(_gameTimeText, $"{_selectedGameTimeMinutes}분");
            SetText(_localAddressText, GetSelectedLocalAddress());
            SetText(_localPortText, _selectedLocalPort.ToString());
            SetText(_localClientRetryCountText, $"{_selectedLocalClientRetryCount}회");
            SetText(_localClientRetryDelayText, $"{_selectedLocalClientRetryDelaySeconds:0.0}초");
            SetText(_botPlayerCountText, $"{_selectedBotPlayerCount}명");
            SetText(_botAutoFireText, _isBotAutoFireEnabled ? "ON" : "OFF");
            SetText(_botInfiniteAmmoText, _isBotInfiniteAmmoEnabled ? "ON" : "OFF");
            SetText(_botSpawnDelayText, $"{_selectedBotSpawnDelaySeconds:0.0}초");
            SetText(_botInitialFireDelayText, $"{_selectedBotInitialFireDelaySeconds:0.0}초");
            SetText(_botTestGunItemIdText, GetSelectedBotTestGunItemId());

            bool hasMapOptions = _mapTemplateOptions != null && _mapTemplateOptions.Length > 1;
            bool hasConfigOptions = _gameModeConfigOptions != null && _gameModeConfigOptions.Length > 1;
            bool hasAddressOptions = _localAddressOptions != null && _localAddressOptions.Length > 1;
            bool hasGunOptions = _botTestGunItemIdOptions != null && _botTestGunItemIdOptions.Length > 1;

            SetButtonInteractable(_mapTemplatePreviousButton, hasMapOptions);
            SetButtonInteractable(_mapTemplateNextButton, hasMapOptions);
            SetButtonInteractable(_gameModeConfigPreviousButton, hasConfigOptions);
            SetButtonInteractable(_gameModeConfigNextButton, hasConfigOptions);
            SetButtonInteractable(_localAddressPreviousButton, hasAddressOptions);
            SetButtonInteractable(_localAddressNextButton, hasAddressOptions);
            SetButtonInteractable(_botTestGunItemIdPreviousButton, hasGunOptions);
            SetButtonInteractable(_botTestGunItemIdNextButton, hasGunOptions);
            SetButtonInteractable(_targetPlayerCountPreviousButton, _selectedTargetPlayerCount > MIN_TOTAL_PLAYER_COUNT);
            SetButtonInteractable(_targetPlayerCountNextButton, _selectedTargetPlayerCount < MAX_TOTAL_PLAYER_COUNT);
            SetButtonInteractable(_localPortPreviousButton, _selectedLocalPort > MIN_LOCAL_PORT);
            SetButtonInteractable(_localPortNextButton, _selectedLocalPort < MAX_LOCAL_PORT);
            SetButtonInteractable(_localClientRetryCountPreviousButton, _selectedLocalClientRetryCount > LOCAL_RETRY_COUNT_MIN);
            SetButtonInteractable(_localClientRetryCountNextButton, _selectedLocalClientRetryCount < LOCAL_RETRY_COUNT_MAX);
            SetButtonInteractable(_localClientRetryDelayPreviousButton, _selectedLocalClientRetryDelaySeconds > RETRY_DELAY_MIN + 0.001f);
            SetButtonInteractable(_localClientRetryDelayNextButton, _selectedLocalClientRetryDelaySeconds < RETRY_DELAY_MAX - 0.001f);
            SetButtonInteractable(_botPlayerCountPreviousButton, _selectedBotPlayerCount > MIN_BOT_PLAYER_COUNT);
            SetButtonInteractable(_botPlayerCountNextButton, _selectedBotPlayerCount < GetMaxBotPlayerCountForCurrentMode());
            SetButtonInteractable(_gameTimePreviousButton, _selectedGameTimeMinutes > MIN_GAME_TIME_MINUTES);
            SetButtonInteractable(_gameTimeNextButton, _selectedGameTimeMinutes < MAX_GAME_TIME_MINUTES);
            SetButtonInteractable(_botSpawnDelayPreviousButton, _selectedBotSpawnDelaySeconds > BOT_DELAY_MIN + 0.001f);
            SetButtonInteractable(_botSpawnDelayNextButton, _selectedBotSpawnDelaySeconds < BOT_DELAY_MAX - 0.001f);
            SetButtonInteractable(_botInitialFireDelayPreviousButton, _selectedBotInitialFireDelaySeconds > BOT_DELAY_MIN + 0.001f);
            SetButtonInteractable(_botInitialFireDelayNextButton, _selectedBotInitialFireDelaySeconds < BOT_DELAY_MAX - 0.001f);
        }

        private void SetPanelVisible(bool isVisible)
        {
            if (_panelRoot != null)
            {
                _panelRoot.SetActive(isVisible);
            }
        }

        private void SetPanelInteractable(bool isInteractable)
        {
            Button[] buttons =
            {
                _connectionModePreviousButton,
                _connectionModeNextButton,
                _targetPlayerCountPreviousButton,
                _targetPlayerCountNextButton,
                _mapTemplatePreviousButton,
                _mapTemplateNextButton,
                _gameModeConfigPreviousButton,
                _gameModeConfigNextButton,
                _gameTimePreviousButton,
                _gameTimeNextButton,
                _localAddressPreviousButton,
                _localAddressNextButton,
                _localPortPreviousButton,
                _localPortNextButton,
                _localClientRetryCountPreviousButton,
                _localClientRetryCountNextButton,
                _localClientRetryDelayPreviousButton,
                _localClientRetryDelayNextButton,
                _botPlayerCountPreviousButton,
                _botPlayerCountNextButton,
                _botAutoFireToggleButton,
                _botInfiniteAmmoToggleButton,
                _botSpawnDelayPreviousButton,
                _botSpawnDelayNextButton,
                _botInitialFireDelayPreviousButton,
                _botInitialFireDelayNextButton,
                _botTestGunItemIdPreviousButton,
                _botTestGunItemIdNextButton,
                _startButton
            };

            foreach (Button button in buttons)
            {
                SetButtonInteractable(button, isInteractable);
            }
        }

        private void SetStatus(string message)
        {
            SetText(_statusText, message);
        }

        #endregion

        #region Helpers

        private int GetMaxBotPlayerCountForCurrentMode()
        {
            if (_selectedConnectionMode == GamePlayTestBootstrap.GamePlayTestConnectionMode.OfflinePractice)
            {
                return MAX_BOT_PLAYER_COUNT;
            }

            return Mathf.Clamp(_selectedTargetPlayerCount - 1, MIN_BOT_PLAYER_COUNT, MAX_BOT_PLAYER_COUNT);
        }

        private void ClampBotCountForTargetPlayers()
        {
            _selectedBotPlayerCount = Mathf.Clamp(_selectedBotPlayerCount, MIN_BOT_PLAYER_COUNT, GetMaxBotPlayerCountForCurrentMode());
        }

        private MapLayoutTemplate GetSelectedMapTemplate()
        {
            if (_mapTemplateOptions == null || _mapTemplateOptions.Length == 0)
            {
                return _bootstrap != null ? _bootstrap.MapTemplate : null;
            }

            int index = Mathf.Clamp(_selectedMapTemplateIndex, 0, _mapTemplateOptions.Length - 1);
            return _mapTemplateOptions[index];
        }

        private GameModeConfig GetSelectedGameModeConfig()
        {
            if (_gameModeConfigOptions == null || _gameModeConfigOptions.Length == 0)
            {
                return _bootstrap != null ? _bootstrap.GameModeConfig : null;
            }

            int index = Mathf.Clamp(_selectedGameModeConfigIndex, 0, _gameModeConfigOptions.Length - 1);
            return _gameModeConfigOptions[index];
        }

        private string GetSelectedLocalAddress()
        {
            return GetSelectedString(_localAddressOptions, _selectedLocalAddressIndex, _bootstrap != null ? _bootstrap.LocalMultiplayerAddress : "localhost");
        }

        private string GetSelectedBotTestGunItemId()
        {
            return GetSelectedString(_botTestGunItemIdOptions, _selectedBotTestGunItemIdIndex, _bootstrap != null ? _bootstrap.BotTestGunItemId : "Rifle");
        }

        private int FindMapTemplateIndex(MapLayoutTemplate targetTemplate)
        {
            if (_mapTemplateOptions == null || _mapTemplateOptions.Length == 0)
            {
                return 0;
            }

            int foundIndex = Array.IndexOf(_mapTemplateOptions, targetTemplate);
            return foundIndex >= 0 ? foundIndex : 0;
        }

        private int FindGameModeConfigIndex(GameModeConfig targetConfig)
        {
            if (_gameModeConfigOptions == null || _gameModeConfigOptions.Length == 0)
            {
                return 0;
            }

            int foundIndex = Array.IndexOf(_gameModeConfigOptions, targetConfig);
            return foundIndex >= 0 ? foundIndex : 0;
        }

        private static int FindStringIndex(string[] options, string value)
        {
            if (options == null || options.Length == 0)
            {
                return 0;
            }

            int foundIndex = Array.FindIndex(options, x => string.Equals(x, value, StringComparison.OrdinalIgnoreCase));
            return foundIndex >= 0 ? foundIndex : 0;
        }

        private void SelectPreviousIndex<T>(ref int index, T[] options)
        {
            if (options == null || options.Length == 0)
            {
                return;
            }

            index = WrapIndex(index - 1, options.Length);
            RefreshTexts();
        }

        private void SelectNextIndex<T>(ref int index, T[] options)
        {
            if (options == null || options.Length == 0)
            {
                return;
            }

            index = WrapIndex(index + 1, options.Length);
            RefreshTexts();
        }

        private void SelectPreviousStringIndex(ref int index, string[] options)
        {
            if (options == null || options.Length == 0)
            {
                return;
            }

            index = WrapIndex(index - 1, options.Length);
            RefreshTexts();
        }

        private void SelectNextStringIndex(ref int index, string[] options)
        {
            if (options == null || options.Length == 0)
            {
                return;
            }

            index = WrapIndex(index + 1, options.Length);
            RefreshTexts();
        }

        private static int WrapIndex(int value, int count)
        {
            if (count <= 0)
            {
                return 0;
            }

            return (value % count + count) % count;
        }

        private static float ClampStep(float value, float min, float max)
        {
            float steppedValue = Mathf.Round(value * 10f) / 10f;
            return Mathf.Clamp(steppedValue, min, max);
        }

        private static string GetSelectedString(string[] options, int index, string fallback)
        {
            if (options == null || options.Length == 0)
            {
                return string.IsNullOrWhiteSpace(fallback) ? string.Empty : fallback.Trim();
            }

            int clampedIndex = Mathf.Clamp(index, 0, options.Length - 1);
            string value = options[clampedIndex];
            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }

        private static string GetConnectionModeLabel(GamePlayTestBootstrap.GamePlayTestConnectionMode mode)
        {
            return mode switch
            {
                GamePlayTestBootstrap.GamePlayTestConnectionMode.OfflinePractice => "Offline Practice",
                GamePlayTestBootstrap.GamePlayTestConnectionMode.LocalMultiplayerAuto => "Local Auto",
                GamePlayTestBootstrap.GamePlayTestConnectionMode.LocalMultiplayerHost => "Local Host",
                GamePlayTestBootstrap.GamePlayTestConnectionMode.LocalMultiplayerClient => "Local Client",
                _ => mode.ToString()
            };
        }

        private static string GetMapTemplateLabel(MapLayoutTemplate template)
        {
            if (template == null)
            {
                return "랜덤";
            }

            return string.IsNullOrWhiteSpace(template.TemplateName) ? template.name : template.TemplateName;
        }

        private static string GetGameModeConfigLabel(GameModeConfig config)
        {
            if (config == null)
            {
                return "기본값";
            }

            return string.IsNullOrWhiteSpace(config.DisplayName) ? config.name : config.DisplayName;
        }

        private static void SetText(TMP_Text text, string value)
        {
            if (text != null)
            {
                text.text = value;
            }
        }

        private static void SetButtonInteractable(Button button, bool interactable)
        {
            if (button != null)
            {
                button.interactable = interactable;
            }
        }

        #endregion
    }

    /// <summary>
    /// GamePlayTest 시작 UI에서 선택한 설정 값입니다.
    /// </summary>
    public struct GamePlayTestSetupSettings
    {
        public GamePlayTestBootstrap.GamePlayTestConnectionMode ConnectionMode;
        public int TargetPlayerCount;
        public MapLayoutTemplate MapTemplate;
        public GameModeConfig GameModeConfig;
        public int GameTimeSeconds;
        public string LocalAddress;
        public int LocalPort;
        public int LocalClientRetryCount;
        public float LocalClientRetryDelaySeconds;
        public int BotPlayerCount;
        public bool BotAutoFireEnabled;
        public bool BotGrantInfiniteAmmo;
        public float BotSpawnDelaySeconds;
        public float BotInitialFireDelaySeconds;
        public string BotTestGunItemId;
    }
}
