using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using DG.Tweening;
using FishNet;
using FishNet.Managing.Timing;
using FishNet.Object;
using ProjectVoid.App;
using ProjectVoid.SceneManagement;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 게임 UI를 관리하는 싱글톤 (전장 정보, 킬로그, 인벤토리, 오버헤드 UI 등)
/// 전역 로딩 화면은 AppRoot의 LoadingScreenController가 관리합니다.
/// </summary>
public class UIManager : MonoBehaviour
{
    #region Singleton

    protected static UIManager _instance;
    public static UIManager Instance => _instance;

    public Transform OverheadUIContainer => _overheadUIContainer;
    public Canvas MainCanvas => _canvas;

    #endregion

    #region Serialized Fields

    [Header("전장 정보")]
    [SerializeField] private TextMeshProUGUI _alivePlayersText;
    [SerializeField] private TextMeshProUGUI _currentPhaseText;
    [SerializeField] private TextMeshProUGUI _gameTimeText;
    [SerializeField] private TextMeshProUGUI _killCountText;
    [SerializeField] private TextMeshProUGUI _nextPhaseTimeText;
    [SerializeField] private Slider _currentPhaseTimeBar;

    [Header("네트워크 상태")]
    [SerializeField] private TextMeshProUGUI _latencyText;
    [SerializeField, Min(0.05f)] private float _latencyUpdateInterval = 0.25f;
    [SerializeField, Min(1)] private int _latencyWarningThresholdMs = 100;
    [SerializeField, Min(1)] private int _latencyCriticalThresholdMs = 200;
    [SerializeField] private Color _latencyNormalColor = Color.white;
    [SerializeField] private Color _latencyWarningColor = Color.yellow;
    [SerializeField] private Color _latencyCriticalColor = Color.red;

    [Header("킬로그")]
    [SerializeField] private Transform _killLogContainer;
    [SerializeField] private KillLogEntry _killLogPrefab;

    [Header("플레이어 스탯")]
    [SerializeField] private TextMeshProUGUI _attackText;
    [SerializeField] private TextMeshProUGUI _defenseText;
    [SerializeField] private TextMeshProUGUI _speedText;
    [SerializeField] private TextMeshProUGUI _xpText;
    [SerializeField] private TextMeshProUGUI _xpMaxText;
    [SerializeField] private Slider _expSlider;
    [SerializeField] private TextMeshProUGUI _hpText;
    [SerializeField] private TextMeshProUGUI _hpMaxText;
    [SerializeField] private TextMeshProUGUI _hpShieldText;
    [SerializeField] private Slider _hpSlider;
    [SerializeField] private SegmentedHealthBar _hpSegmentedBar;

    [Header("인벤토리 슬롯")]
    [SerializeField] private ItemSlotUI[] _itemSlots = new ItemSlotUI[7];

    [Header("게임 결과")]
    [SerializeField] private GameObject _gameResultPanel;
    [SerializeField] private TextMeshProUGUI _gameResultText;
    [SerializeField] private TextMeshProUGUI _gameResultStatsText;
    [SerializeField] private Button _gameResultReturnToLobbyButton;

    [Header("플레이어 오버헤드 UI")]
    [SerializeField] private PlayerOverheadUI _overheadUIPrefab;
    [SerializeField] private Transform _overheadUIContainer;

    [Header("카드 뽑기")]
    [SerializeField] private Button _cardDrawButton;
    [SerializeField] private TextMeshProUGUI _cardStackText;
    [SerializeField, Tooltip("카드 뽑기 스택이 0일 때 표시할 이미지 또는 패널입니다.")]
    private GameObject _zeroCardStackImage;

    [Header("카드 선택 UI")]
    [SerializeField] private GameObject _cardSelectionPanel;
    [SerializeField] private Transform _cardContainer;
    [SerializeField] private CanvasGroup _cardSelectionCanvasGroup;
    [SerializeField] private float _cardScaleDuration = 0.5f;
    [SerializeField] private float _cardMoveDuration = 0.6f;
    [SerializeField] private float _cardDelay = 0.2f;
    [SerializeField] private float _cardSpacing = 400f;

    [Header("보유 능력 UI")]
    [SerializeField] private Transform _abilityContainer;
    [SerializeField] private GameObject _abilityButtonPrefab;
    [SerializeField, Tooltip("능력 카드 프리뷰 미리보기 크기 (0.5 = 50%)")]
    private float _abilityPreviewScale = 0.5f;
    [SerializeField, Tooltip("능력 카드 프리뷰 투명도 (0.8 = 80%)")]
    private float _abilityPreviewAlpha = 0.9f;

    [Header("아이템 정보 UI")]
    [SerializeField] private GameObject _itemInfoPanelPrefab;
    [SerializeField, Tooltip("아이템 정보 패널 표시 크기입니다.")]
    private float _itemInfoPreviewScale = 1f;
    [SerializeField, Tooltip("아이템 정보 패널 투명도입니다.")]
    private float _itemInfoPreviewAlpha = 0.95f;
    [SerializeField, Tooltip("아이템 슬롯 상단 기준 정보 패널 위치 오프셋입니다.")]
    private Vector2 _itemInfoSlotOffset = new Vector2(0f, 16f);
    [SerializeField, Tooltip("아이템 정보 패널 등장 애니메이션 시간입니다.")]
    private float _itemInfoShowDuration = 0.2f;

    // ... (중략) ...

    [Header("아이템 픽업 UI")]
    [SerializeField] private GameObject _pickupPanel;
    [SerializeField] private Transform _entryContainer;
    [SerializeField] private ItemPickupEntry _entryPrefab;

    [Header("일시정지 시스템")]
    [SerializeField] private GameObject _pausePanel;
    [SerializeField] private Button _pauseButton; // 우측 상단 열기 버튼
    [SerializeField] private Button _pauseCloseButton; // 패널 내 닫기 버튼
    [SerializeField] private Button _optionsButton;
    [SerializeField] private Button _exitGameButton;
    [Header("일시정지 - 종료 팝업")]
    [SerializeField] private GameObject _exitPopup;
    [SerializeField] private Button _confirmExitButton;
    [SerializeField] private Button _cancelExitButton;
    [SerializeField] private string _lobbySceneName = "Lobby";
    [Header("일시정지 - 환경설정 팝업")]
    [SerializeField] private GameObject _settingsPopup;
    [SerializeField] private Button _closeSettingsButton;

    [Header("스킬 쿨타임 UI")]
    [SerializeField] private Image _skillIcon;
    [SerializeField, Tooltip("SkillIcon 루트 아래에서 실제 스킬 아이콘 Sprite를 표시할 Image입니다.")]
    private Image _skillIconImage;
    [SerializeField] private Image _skillCooldownFill;
    [SerializeField, Tooltip("SkillIcon 루트 아래에서 스킬 남은 횟수를 표시할 TMP_Text입니다. 비워두면 SkillChargeText 자식만 찾고, 없으면 표시하지 않습니다.")]
    private TextMeshProUGUI _skillChargeText;

    [Header("대시 쿨타임 UI")]
    [SerializeField, Tooltip("대시 쿨타임 중에만 표시할 루트 패널입니다. 비워두면 Fill 이미지 오브젝트를 직접 표시/숨김 처리합니다.")]
    private GameObject _dashCooldownPanel;
    [SerializeField, Tooltip("Filled/Radial360 타입으로 사용할 대시 쿨타임 이미지입니다.")]
    private Image _dashCooldownFill;
    [SerializeField, Tooltip("대시 쿨타임 이미지를 자동으로 Filled/Radial360 설정으로 맞춥니다. 끄면 인스펙터의 Image 설정을 그대로 사용합니다.")]
    private bool _autoConfigureDashCooldownFill = false;
    [SerializeField] private Image.Origin360 _dashCooldownFillOrigin = Image.Origin360.Top;
    [SerializeField] private bool _dashCooldownFillClockwise = true;

    [Header("커서")]
    [SerializeField] private Texture2D _buttonCursor;
    [SerializeField] private Texture2D _gameplayCursor;
    [SerializeField] private Texture2D _aimCursor;
    [SerializeField] private Vector2 _buttonCursorHotspot = new(8f, 8f);
    [SerializeField] private Vector2 _gameplayCursorHotspot = new(32f, 32f);
    [SerializeField] private Vector2 _aimCursorHotspot = new(32f, 32f);

    #endregion

    #region Private Fields

    private Queue<KillLogEntry> _killLogPool = new Queue<KillLogEntry>();
    private PlayerInventory _cachedInventory;
    private NetworkedWeapon _cachedWeapon;
    private NetworkedArmor _cachedArmor;
    private PlayerController _cachedController;
    private PlayerAimController _cachedAimController;
    private PlayerCardSystem _cachedCardSystem;
    private Canvas _canvas;
    private Dictionary<Transform, PlayerOverheadUI> _overheadUIs = new Dictionary<Transform, PlayerOverheadUI>();
    private List<GameObject> _currentDisplayedCards = new List<GameObject>();
    private List<GameObject> _currentAbilityButtons = new List<GameObject>();
    private GameObject _abilityPreviewCard;
    private Tween _abilityPreviewTween;
    private int _lastOwnedAbilityCount = -1;
    private GameObject _itemInfoPanelInstance;
    private Sequence _itemInfoPanelTween;
    private bool _hasWarnedMissingItemInfoPanelPrefab;
    private bool _isGameResultInitialized;
    private bool _isLoadingRankedMmr;
    private bool _hasLoadedRankedMmr;
    private bool _isResultVisible;
    private int _cachedRankedMmr;
    private int _currentResultKillCount;
    private int _currentResultRank = 1;
    private bool _cardDrawShortcutArmed = true;
    private bool _isDashCooldownVisible;
    private TimeManager _subscribedLatencyTimeManager;
    private long _lastLatencyMs = -1;
    private float _lastLatencySampleTime = -1f;
    private float _lastLatencyUiUpdateTime = -1f;

    /// <summary>
    /// 카드 선택 UI가 열려있는지 여부 (읽기 전용)
    /// </summary>
    public bool IsCardSelectionOpen { get; private set; }

    private List<ItemPickupEntry> _activePickupEntries = new List<ItemPickupEntry>();
    private Dictionary<int, ItemPickupEntry> _pickupEntriesByObjectId = new Dictionary<int, ItemPickupEntry>();
    private ItemPickupDetector _pickupDetector;

    private const int DEFAULT_RANKED_MMR = 0;
    private const int MIN_RANKED_MMR = 0;
    private const int MAX_RANKED_MMR = 5000;
    private const int MIN_RANK_SCORE_DELTA = -40;
    private const int MAX_RANK_SCORE_DELTA = 40;
    private const float RANK_PLACEMENT_WEIGHT = 20f;
    private const int RANK_KILL_WEIGHT = 2;
    private const string SKILL_CHARGE_TEXT_NAME = "SkillChargeText";

    #endregion

    #region Unity Lifecycle

    protected virtual void Awake()
    {
        if (_instance == null)
        {
            _instance = this;
        }
        else
        {
            Destroy(gameObject);
            return;
        }

        InitializeItemSlots();
        InitializePauseSystem();
        InitializeGameResultUI();
        InitializeSkillCooldownUI();
        InitializeDashCooldownUI();
        InitializeLatencyUI();
    }

    private void Start()
    {
        // Late Joiner를 위해 기존 플레이어들의 OverheadUI 생성
        RegisterExistingPlayersUI();
        _ = CacheLocalRankedMmrAsync();
    }

    protected virtual void Update()
    {
        UpdateBattlefieldInfo();
        UpdateLatencyUI();
        UpdatePlayerStats();
        UpdateInventoryUI();
        UpdateCardDrawButton();
        UpdatePcCardDrawShortcut();
        UpdateOwnedAbilityUI();
        UpdatePickupUI();
        UpdatePauseInput();
        UpdateSkillCooldownUI();
        UpdateDashCooldownUI();
        UpdateCursorState();
    }

    protected virtual void OnDestroy()
    {
        if (_pickupDetector != null)
        {
            _pickupDetector.OnItemsChanged -= UpdatePickupPanel;
        }

        if (_gameResultReturnToLobbyButton != null)
        {
            _gameResultReturnToLobbyButton.onClick.RemoveListener(OnReturnToLobbyFromResult);
        }

        CloseItemDetail();
        CloseAbilityDetail();
        UnsubscribeLatencyTimeManager();
        UICursorUtility.ApplyDefaultCursor();
    }

    #endregion

    #region Initialization

    private void InitializeItemSlots()
    {
        _canvas = ResolvePrimaryCanvas();
        if (_canvas == null) { Debug.LogError("[UIManager] Canvas를 찾을 수 없습니다!"); return; }

        int requiredSlotCount = PlayerInventory.SlotCount;
        EnsureRuntimeItemSlots(requiredSlotCount);
        for (int i = 0; i < _itemSlots.Length; i++)
        {
            if (_itemSlots[i] == null)
            {
                continue;
            }

            bool isActiveSlot = i < requiredSlotCount;
            if (_itemSlots[i].gameObject.activeSelf != isActiveSlot)
            {
                _itemSlots[i].gameObject.SetActive(isActiveSlot);
            }

            if (!isActiveSlot)
            {
                continue;
            }

            _itemSlots[i].name = GetRuntimeItemSlotName(i);
            _itemSlots[i].Initialize(i, _canvas);
        }
    }

    private void EnsureRuntimeItemSlots(int requiredSlotCount)
    {
        if (_itemSlots == null)
        {
            _itemSlots = new ItemSlotUI[0];
        }

        if (_itemSlots.Length >= requiredSlotCount)
        {
            return;
        }

        ItemSlotUI template = null;
        for (int i = _itemSlots.Length - 1; i >= 0; i--)
        {
            if (_itemSlots[i] != null)
            {
                template = _itemSlots[i];
                break;
            }
        }

        if (template == null)
        {
            Debug.LogWarning("[UIManager] 추가 인벤토리 슬롯을 생성할 템플릿이 없습니다.");
            return;
        }

        ItemSlotUI[] expandedSlots = new ItemSlotUI[requiredSlotCount];
        for (int i = 0; i < _itemSlots.Length; i++)
        {
            expandedSlots[i] = _itemSlots[i];
        }

        Transform parent = template.transform.parent;
        Vector2 slotSpacing = ResolveRuntimeSlotSpacing();
        for (int i = _itemSlots.Length; i < requiredSlotCount; i++)
        {
            ItemSlotUI slot = Instantiate(template, parent);
            slot.name = GetRuntimeItemSlotName(i);
            ApplyRuntimeSlotPosition(slot, expandedSlots, i, slotSpacing);
            if (_canvas != null)
            {
                slot.Initialize(i, _canvas);
            }

            expandedSlots[i] = slot;
        }

        _itemSlots = expandedSlots;
    }

    private static string GetRuntimeItemSlotName(int slotIndex)
    {
        return slotIndex switch
        {
            PlayerInventory.SlotWeapon => "WeaponSlot",
            PlayerInventory.SlotArmor => "ArmorSlot",
            2 => "ItemSlot1",
            3 => "ItemSlot2",
            4 => "ItemSlot3",
            _ => $"ItemSlot{slotIndex}"
        };
    }

    private Vector2 ResolveRuntimeSlotSpacing()
    {
        if (_itemSlots == null || _itemSlots.Length < 2)
        {
            return new Vector2(136f, 0f);
        }

        RectTransform last = null;
        RectTransform previous = null;
        for (int i = _itemSlots.Length - 1; i >= 0; i--)
        {
            if (_itemSlots[i] == null)
            {
                continue;
            }

            if (last == null)
            {
                last = _itemSlots[i].transform as RectTransform;
                continue;
            }

            previous = _itemSlots[i].transform as RectTransform;
            break;
        }

        if (last == null || previous == null)
        {
            return new Vector2(136f, 0f);
        }

        Vector2 spacing = last.anchoredPosition - previous.anchoredPosition;
        return spacing.sqrMagnitude > 0.01f ? spacing : new Vector2(last.sizeDelta.x + 16f, 0f);
    }

    private static void ApplyRuntimeSlotPosition(
        ItemSlotUI slot,
        ItemSlotUI[] expandedSlots,
        int slotIndex,
        Vector2 slotSpacing)
    {
        if (slot == null ||
            expandedSlots == null ||
            slotIndex <= 0 ||
            expandedSlots[slotIndex - 1] == null ||
            slot.transform is not RectTransform slotRect ||
            expandedSlots[slotIndex - 1].transform is not RectTransform previousRect)
        {
            return;
        }

        slotRect.anchoredPosition = previousRect.anchoredPosition + slotSpacing;
    }

    private Canvas ResolvePrimaryCanvas()
    {
        Canvas cardCanvas = _cardContainer != null ? _cardContainer.GetComponentInParent<Canvas>() : null;
        if (cardCanvas != null)
        {
            return cardCanvas;
        }

        Canvas abilityCanvas = _abilityContainer != null ? _abilityContainer.GetComponentInParent<Canvas>() : null;
        if (abilityCanvas != null)
        {
            return abilityCanvas;
        }

        foreach (ItemSlotUI itemSlot in _itemSlots)
        {
            if (itemSlot == null)
            {
                continue;
            }

            Canvas itemSlotCanvas = itemSlot.GetComponentInParent<Canvas>();
            if (itemSlotCanvas != null)
            {
                return itemSlotCanvas;
            }
        }

        Canvas parentCanvas = GetComponentInParent<Canvas>();
        return parentCanvas != null ? parentCanvas : FindFirstObjectByType<Canvas>();
    }

    private void InitializeGameResultUI()
    {
        if (_isGameResultInitialized)
        {
            return;
        }

        if (_gameResultReturnToLobbyButton != null)
        {
            _gameResultReturnToLobbyButton.onClick.RemoveListener(OnReturnToLobbyFromResult);
            _gameResultReturnToLobbyButton.onClick.AddListener(OnReturnToLobbyFromResult);
        }

        _isGameResultInitialized = true;
    }

    private void InitializeLatencyUI()
    {
        _lastLatencyUiUpdateTime = -_latencyUpdateInterval;

        if (_latencyText == null)
        {
            return;
        }

        _latencyText.raycastTarget = false;
        _latencyText.text = "지연률: -";
        _latencyText.color = _latencyNormalColor;
    }

    private void InitializeDashCooldownUI()
    {
        ConfigureDashCooldownFillImage();
        SetDashCooldownVisible(false, true);
    }

    private void InitializeSkillCooldownUI()
    {
        if (_skillIcon == null)
        {
            return;
        }

        if (_skillIconImage == null)
        {
            Transform iconImageTransform = _skillIcon.transform.Find("SkillIconImage");
            if (iconImageTransform != null)
            {
                _skillIconImage = iconImageTransform.GetComponent<Image>();
            }
        }

        InitializeSkillChargeText(_skillIcon.transform, ref _skillChargeText);
    }

    protected void InitializeSkillChargeText(Transform root, ref TextMeshProUGUI chargeText)
    {
        if (chargeText != null || root == null)
        {
            return;
        }

        Transform existingTransform = root.Find(SKILL_CHARGE_TEXT_NAME);
        if (existingTransform != null && existingTransform.TryGetComponent(out TextMeshProUGUI existingText))
        {
            chargeText = existingText;
            ConfigureSkillChargeText(chargeText);
            return;
        }

        // SkillChargeText는 UI 프리팹/씬에서 명시적으로 배치해야 합니다.
        // 런타임 생성은 계층 구조와 레이아웃 의도를 숨기므로 수행하지 않습니다.
    }

    protected void UpdateSkillChargeText(TextMeshProUGUI chargeText, NetworkedWeapon weapon, MeleeSkillData skillData)
    {
        if (chargeText == null)
        {
            return;
        }

        bool shouldShow = weapon != null && skillData != null && skillData.UsesCharges;
        chargeText.gameObject.SetActive(shouldShow);
        if (!shouldShow)
        {
            chargeText.text = string.Empty;
            return;
        }

        int maxCharges = skillData.MaxCharges;
        int currentCharges = Mathf.Clamp(weapon.CurrentSkillCharges, 0, maxCharges);
        chargeText.text = $"{currentCharges}/{maxCharges}";
    }

    private static void ConfigureSkillChargeText(TextMeshProUGUI chargeText)
    {
        if (chargeText == null)
        {
            return;
        }

        chargeText.alignment = TextAlignmentOptions.BottomRight;
        chargeText.fontSize = 18f;
        chargeText.fontStyle = FontStyles.Bold;
        chargeText.color = Color.white;
        chargeText.raycastTarget = false;
        chargeText.text = string.Empty;
        chargeText.gameObject.SetActive(false);
    }

    public void RegisterDashCooldownUI(GameObject cooldownPanel, Image cooldownFill)
    {
        _dashCooldownPanel = cooldownPanel;
        _dashCooldownFill = cooldownFill;
        InitializeDashCooldownUI();
    }

    private void ConfigureDashCooldownFillImage()
    {
        if (!_autoConfigureDashCooldownFill || _dashCooldownFill == null)
        {
            return;
        }

        _dashCooldownFill.type = Image.Type.Filled;
        _dashCooldownFill.fillMethod = Image.FillMethod.Radial360;
        _dashCooldownFill.fillOrigin = (int)_dashCooldownFillOrigin;
        _dashCooldownFill.fillClockwise = _dashCooldownFillClockwise;
        _dashCooldownFill.fillAmount = 0f;
    }

    private void UpdateCursorState()
    {
        if (UICursorUtility.TryApplyButtonCursor(_buttonCursor, _buttonCursorHotspot))
        {
            return;
        }

        if (UICursorUtility.IsPointerOverAnyUi())
        {
            UICursorUtility.ApplyCursor(_gameplayCursor, _gameplayCursorHotspot);
            return;
        }

        PlayerAimController aimController = ResolveLocalAimController();
        bool isAiming = aimController != null && aimController.IsLocalCursorAiming;
        Texture2D cursor = isAiming ? _aimCursor : _gameplayCursor;
        Vector2 hotspot = isAiming ? _aimCursorHotspot : _gameplayCursorHotspot;
        UICursorUtility.ApplyCursor(cursor, hotspot);
    }

    private PlayerAimController ResolveLocalAimController()
    {
        if (_cachedAimController != null &&
            _cachedAimController.NetworkObject != null &&
            _cachedAimController.NetworkObject.IsSpawned)
        {
            return _cachedAimController;
        }

        PlayerCombat localCombat = PlayerUtils.GetLocalPlayerCombat();
        _cachedAimController = localCombat != null
            ? localCombat.GetComponent<PlayerAimController>()
            : null;
        return _cachedAimController;
    }

    #endregion

    #region 전장 정보

    private void UpdateBattlefieldInfo()
    {
        if (GameStateManager.Instance == null) return;

        if (_alivePlayersText != null) _alivePlayersText.text = $"{GameStateManager.Instance.AlivePlayers.Value}";
        if (_currentPhaseText != null) _currentPhaseText.text = $"{GameStateManager.Instance.CurrentPhase.Value}";

        if (_gameTimeText != null)
        {
            float time = GameStateManager.Instance.RemainingTime;
            _gameTimeText.text = $"{(int)time / 60:00}:{(int)time % 60:00}";
        }

        if (_nextPhaseTimeText != null)
        {
            float timeToNext = GameStateManager.Instance.TimeToNextPhase;
            if (GameStateManager.Instance.IsLastPhase || timeToNext <= 0f) _nextPhaseTimeText.text = "--:--";
            else _nextPhaseTimeText.text = $"{(int)timeToNext / 60:00}:{(int)timeToNext % 60:00}";
        }

        if (_currentPhaseTimeBar != null)
        {
            float timeToNext = GameStateManager.Instance.TimeToNextPhase;
            float phaseDuration = GameStateManager.Instance.CurrentPhaseDuration;
            _currentPhaseTimeBar.value = (GameStateManager.Instance.IsLastPhase || phaseDuration <= 0f) ? 0f : timeToNext / phaseDuration;
        }

        if (_killCountText != null)
        {
            PlayerCombat localCombat = PlayerUtils.GetLocalPlayerCombat();
            if (localCombat != null)
            {
                _killCountText.text = $"{localCombat.KillCount.Value}";
            }
        }
    }

    #endregion

    #region 네트워크 상태

    private void UpdateLatencyUI()
    {
        if (_latencyText == null)
        {
            return;
        }

        float safeUpdateInterval = Mathf.Max(_latencyUpdateInterval, 0.05f);
        if (Time.unscaledTime - _lastLatencyUiUpdateTime < safeUpdateInterval)
        {
            return;
        }

        _lastLatencyUiUpdateTime = Time.unscaledTime;
        EnsureLatencyTimeManagerSubscription();
        _latencyText.text = FormatLatencyText(out Color latencyColor);
        _latencyText.color = latencyColor;
    }

    private string FormatLatencyText(out Color latencyColor)
    {
        latencyColor = _latencyNormalColor;

        if (!InstanceFinder.IsClientStarted)
        {
            return "지연률: -";
        }

        TimeManager timeManager = InstanceFinder.TimeManager;
        if (timeManager == null)
        {
            return "지연률: -";
        }

        long currentRoundTripTimeMs = timeManager.RoundTripTime;
        if (currentRoundTripTimeMs > 0 && _lastLatencyMs <= 0)
        {
            _lastLatencyMs = Math.Max(1, timeManager.HalfRoundTripTime);
            _lastLatencySampleTime = Time.unscaledTime;
        }

        if (_lastLatencyMs > 0)
        {
            float elapsedSinceSample = Time.unscaledTime - _lastLatencySampleTime;
            float staleThreshold = Mathf.Max(timeManager.PingInterval * 3f, 3f);
            bool isStale = elapsedSinceSample > staleThreshold;
            string staleSuffix = isStale ? " / 응답 지연" : string.Empty;
            latencyColor = ResolveLatencyColor(_lastLatencyMs, isStale);
            return $"지연률: {_lastLatencyMs} ms{staleSuffix}";
        }

        return InstanceFinder.IsServerStarted ? "지연률: Local" : "지연률: 측정 중";
    }

    private Color ResolveLatencyColor(long latencyMs, bool isStale)
    {
        int warningThreshold = Mathf.Max(1, _latencyWarningThresholdMs);
        int criticalThreshold = Mathf.Max(warningThreshold, _latencyCriticalThresholdMs);

        if (isStale || latencyMs >= criticalThreshold)
        {
            return _latencyCriticalColor;
        }

        if (latencyMs >= warningThreshold)
        {
            return _latencyWarningColor;
        }

        return _latencyNormalColor;
    }

    private void EnsureLatencyTimeManagerSubscription()
    {
        TimeManager timeManager = InstanceFinder.TimeManager;
        if (_subscribedLatencyTimeManager == timeManager)
        {
            return;
        }

        UnsubscribeLatencyTimeManager();
        ResetLatencySample();

        _subscribedLatencyTimeManager = timeManager;
        if (_subscribedLatencyTimeManager != null)
        {
            _subscribedLatencyTimeManager.OnRoundTripTimeUpdated += OnRoundTripTimeUpdated;
        }
    }

    private void UnsubscribeLatencyTimeManager()
    {
        if (_subscribedLatencyTimeManager == null)
        {
            return;
        }

        _subscribedLatencyTimeManager.OnRoundTripTimeUpdated -= OnRoundTripTimeUpdated;
        _subscribedLatencyTimeManager = null;
    }

    private void ResetLatencySample()
    {
        _lastLatencyMs = -1;
        _lastLatencySampleTime = -1f;
    }

    private void OnRoundTripTimeUpdated(long roundTripTimeMs)
    {
        if (roundTripTimeMs <= 0)
        {
            return;
        }

        _lastLatencyMs = Math.Max(1, (long)Math.Round(roundTripTimeMs / 2d));
        _lastLatencySampleTime = Time.unscaledTime;
    }

    #endregion

    #region 킬로그

    public void AddKillLog(string killerName, string victimName, Sprite weaponIcon = null)
    {
        KillLogEntry entry = (_killLogPool.Count > 0) ? _killLogPool.Dequeue() : Instantiate(_killLogPrefab, _killLogContainer);
        entry.gameObject.SetActive(true);
        entry.Initialize(killerName, victimName, weaponIcon);
    }

    public void ReturnKillLogEntry(KillLogEntry entry)
    {
        entry.gameObject.SetActive(false);
        _killLogPool.Enqueue(entry);
    }

    #endregion

    #region 플레이어 스탯

    private void UpdatePlayerStats()
    {
        PlayerCombat localCombat = PlayerUtils.GetLocalPlayerCombat();
        if (localCombat == null) return;

        // 캐싱하여 매 프레임 GetComponent 호출 방지
        if (_cachedWeapon == null) _cachedWeapon = localCombat.GetComponent<NetworkedWeapon>();
        if (_cachedArmor == null) _cachedArmor = localCombat.GetComponent<NetworkedArmor>();
        if (_cachedController == null) _cachedController = localCombat.GetComponent<PlayerController>();

        PlayerCardSystem cardSystem = localCombat.GetComponent<PlayerCardSystem>();

        // ATK 표시 (카드 보너스 포함)
        if (_attackText != null && _cachedWeapon != null)
        {
            float atkBonus = cardSystem != null ? cardSystem.GetStatBonus(StatType.Attack) * 100f : 0f;
            string bonusText = atkBonus > 0 ? $" (+{atkBonus:F0}%)" : "";
            _attackText.text = $"{_cachedWeapon.CurrentTotalDamage:F0}{bonusText}";
        }

        // DEF 표시 (카드 보너스 포함)
        if (_defenseText != null)
        {
            float def = _cachedArmor != null ? _cachedArmor.CurrentDefense : 0f;
            float defBonus = cardSystem != null ? cardSystem.GetStatBonus(StatType.Defense) * 100f : 0f;
            string bonusText = defBonus > 0 ? $" (+{defBonus:F0}%)" : "";
            _defenseText.text = $"{def:F0}{bonusText}";
        }

        // SPD 표시
        if (_speedText != null && _cachedController != null)
        {
            _speedText.text = $"{_cachedController.GetCurrentMoveSpeed():F0}";
        }

        // XP 표시
        if (_xpText != null && _xpMaxText != null)
        {
            // _xpText.text = $"XP: {localCombat.CurrentXP.Value:F0} / {localCombat.XPToNextLevel:F0}";
            _xpText.text = $"{localCombat.CurrentXP.Value:F0}";
            _xpMaxText.text = $"{localCombat.XPToNextLevel:F0}";
        }

        if (_expSlider != null)
        {
            _expSlider.value = localCombat.CurrentXP.Value / localCombat.XPToNextLevel;
        }

        // HP 표시
        if (_hpText != null)
        {
            _hpText.text = $"{localCombat.HP.Value:F0}";
        }

        if (_hpMaxText != null)
        {
            _hpMaxText.text = $"{localCombat.MaxHP:F0}";
        }

        if (_hpShieldText != null)
        {
            float shieldValue = localCombat.Shield.Value;
            bool hasShield = shieldValue > 0.5f;
            _hpShieldText.gameObject.SetActive(hasShield);
            _hpShieldText.text = hasShield ? $"+ {shieldValue:F0}" : "";
        }

        if (_hpSegmentedBar == null && _hpSlider != null)
        {
            _hpSegmentedBar = SegmentedHealthBar.AttachToSlider(_hpSlider);
        }

        if (_hpSegmentedBar != null)
        {
            _hpSegmentedBar.SetValues(
                localCombat.HP.Value,
                localCombat.MaxHP,
                localCombat.Shield.Value,
                localCombat.MaxShield);
        }
        else if (_hpSlider != null)
        {
            float maxHP = localCombat.MaxHP;
            _hpSlider.value = maxHP > 0f ? Mathf.Clamp01(localCombat.HP.Value / maxHP) : 0f;
        }
    }

    /// <summary>
    /// 스킬 쿨타임 UI 업데이트 (근접무기 스킬 전용)
    /// </summary>
    protected virtual void UpdateSkillCooldownUI()
    {
        if (_skillIcon == null) return;

        // 무기 캐싱
        if (_cachedWeapon == null)
        {
            var combat = PlayerUtils.GetLocalPlayerCombat();
            _cachedWeapon = combat?.GetComponent<NetworkedWeapon>();
        }
        if (_cachedWeapon == null) return;

        // 근접무기 + 스킬이 있는지 확인
        if (_cachedWeapon.CurrentWeaponData is MeleeWeaponData meleeData && meleeData.HasSkill)
        {
            var skillData = meleeData.SkillData;
            if (skillData == null)
            {
                _skillIcon.gameObject.SetActive(false);
                UpdateSkillChargeText(_skillChargeText, null, null);
                return;
            }

            // UI 표시
            if (!_skillIcon.gameObject.activeSelf)
                _skillIcon.gameObject.SetActive(true);

            // SkillIcon 루트는 배경/쿨다운 묶음으로 유지하고, 실제 아이콘 이미지만 교체합니다.
            if (_skillIconImage != null && skillData.SkillIcon != null)
                _skillIconImage.sprite = skillData.SkillIcon;

            // 쿨타임 오버레이 (줄어드는 방식: 쿨다운 중에는 덮이고, 준비되면 사라짐)
            float remaining = _cachedWeapon.SkillCooldownRemainingTime;
            // 쿨다운 중: fillAmount = 남은시간/전체시간 (1→0으로 줄어듦)
            // 준비 완료: fillAmount = 0 (오버레이 안 보임)
            float cooldown = skillData.Cooldown;
            float fillAmount = (remaining <= 0f || cooldown <= 0f) ? 0f : remaining / cooldown;
            if (skillData.UsesCharges && _cachedWeapon.CurrentSkillCharges <= 0)
            {
                fillAmount = 1f;
            }

            if (_skillCooldownFill != null)
                _skillCooldownFill.fillAmount = fillAmount;

            UpdateSkillChargeText(_skillChargeText, _cachedWeapon, skillData);
        }
        else
        {
            // 스킬이 없으면 UI 숨김
            if (_skillIcon.gameObject.activeSelf)
                _skillIcon.gameObject.SetActive(false);

            UpdateSkillChargeText(_skillChargeText, null, null);
        }
    }

    protected virtual void UpdateDashCooldownUI()
    {
        PlayerController controller = ResolveLocalPlayerController();
        if (controller == null || InstanceFinder.TimeManager == null)
        {
            ApplyDashCooldownFill(0f);
            SetDashCooldownVisible(false);
            return;
        }

        uint currentTick = InstanceFinder.TimeManager.LocalTick;
        bool isOnCooldown = currentTick < controller.DashCooldownEndTick;
        if (!isOnCooldown)
        {
            ApplyDashCooldownFill(0f);
            SetDashCooldownVisible(false);
            return;
        }

        float remainingTicks = controller.DashCooldownEndTick - currentTick;
        float totalTicks = controller.GetDashCooldown() * controller.TickRate;
        float fillAmount = totalTicks > 0f ? Mathf.Clamp01(remainingTicks / totalTicks) : 0f;

        SetDashCooldownVisible(true);
        ApplyDashCooldownFill(fillAmount);
    }

    private PlayerController ResolveLocalPlayerController()
    {
        if (_cachedController != null &&
            _cachedController.NetworkObject != null &&
            _cachedController.NetworkObject.IsSpawned)
        {
            return _cachedController;
        }

        PlayerCombat localCombat = PlayerUtils.GetLocalPlayerCombat();
        _cachedController = localCombat != null
            ? localCombat.GetComponent<PlayerController>()
            : null;
        return _cachedController;
    }

    private void ApplyDashCooldownFill(float fillAmount)
    {
        if (_dashCooldownFill != null)
        {
            _dashCooldownFill.fillAmount = fillAmount;
        }
    }

    private void SetDashCooldownVisible(bool isVisible, bool force = false)
    {
        if (!force && _isDashCooldownVisible == isVisible)
        {
            return;
        }

        _isDashCooldownVisible = isVisible;
        GameObject root = _dashCooldownPanel != null
            ? _dashCooldownPanel
            : _dashCooldownFill != null
                ? _dashCooldownFill.gameObject
                : null;

        if (root != null && root.activeSelf != isVisible)
        {
            root.SetActive(isVisible);
        }
    }

    #endregion

    #region 인벤토리 UI

    private void UpdateInventoryUI()
    {
        if (_cachedInventory == null) _cachedInventory = PlayerUtils.GetLocalPlayerInventory();
        if (_cachedInventory == null || _itemSlots == null) return;
        if (_cachedInventory.NetworkObject == null || !_cachedInventory.NetworkObject.IsSpawned) return;

        int selectedUsableSlotIndex = _cachedInventory.GetSelectedUsableSlotIndex();
        EnsureRuntimeItemSlots(PlayerInventory.SlotCount);
        for (int i = 0; i < _itemSlots.Length && i < PlayerInventory.SlotCount; i++)
        {
            if (_itemSlots[i] == null) continue;

            _itemSlots[i].SetItem(null);
            _itemSlots[i].SetChargeGauge(false, 0f);
            int itemNetObjId = _cachedInventory.GetItemSlotObjectId(i);

            if (itemNetObjId != 0)
            {
                // FishNet Spawned 딕셔너리 직접 조회 (FindObjectsByType보다 효율적)
                if (InstanceFinder.ClientManager != null &&
                    InstanceFinder.ClientManager.Objects.Spawned.TryGetValue(itemNetObjId, out var nob) &&
                    nob.TryGetComponent<NetworkedItem>(out var networkedItem))
                {
                    // Tier 정보와 함께 아이템 설정
                    ItemData itemData = networkedItem.GetItemData();
                    _itemSlots[i].SetItem(itemData, networkedItem.Tier.Value);
                    ApplyItemChargeGauge(_itemSlots[i], _cachedInventory, i, networkedItem, itemData);
                }
            }

            _itemSlots[i].SetSelected(i == selectedUsableSlotIndex);
        }
    }

    private static void ApplyItemChargeGauge(
        ItemSlotUI itemSlot,
        PlayerInventory inventory,
        int slotIndex,
        NetworkedItem networkedItem,
        ItemData itemData)
    {
        if (itemSlot == null || networkedItem == null || itemData is not OxygenTankItemData oxygenTankData)
        {
            itemSlot?.SetChargeGauge(false, 0f);
            return;
        }

        float chargeRatio = inventory != null && inventory.TryGetItemSlotChargeRatio(slotIndex, out float inventoryChargeRatio)
            ? inventoryChargeRatio
            : networkedItem.ChargeRatio;

        itemSlot.SetChargeGauge(true, chargeRatio, oxygenTankData.GaugeFillColor);
    }

    #endregion

    #region 카드 뽑기

    private void UpdateCardDrawButton()
    {
        if (_cardDrawButton == null || _cardStackText == null)
        {
            SetZeroCardStackImageVisible(false);
            return;
        }

        // 캐싱
        if (_cachedCardSystem == null)
        {
            var combat = PlayerUtils.GetLocalPlayerCombat();
            _cachedCardSystem = combat?.GetComponent<PlayerCardSystem>();

            if (_cachedCardSystem == null)
            {
                SetZeroCardStackImageVisible(false);
                return;
            }
        }

        int stacks = _cachedCardSystem.CardDrawStacks.Value;
        int ownedCards = _cachedCardSystem.OwnedCardIds.Count;
        int maxCards = CardConfig.Instance?.MaxOwnedCards ?? 20;

        // MAX 표시
        if (ownedCards >= maxCards)
        {
            _cardStackText.text = "MAX";
            _cardDrawButton.interactable = false;
            SetZeroCardStackImageVisible(false);
        }
        else
        {
            _cardStackText.text = stacks.ToString();
            // 카드 선택 패널이 열려 있거나 닫히는 중이면 버튼 비활성화 (재뽑기 방지)
            _cardDrawButton.interactable = stacks > 0 && !IsCardSelectionBlockingInput();
            SetZeroCardStackImageVisible(stacks == 0);
        }
    }

    private void SetZeroCardStackImageVisible(bool isVisible)
    {
        if (_zeroCardStackImage != null && _zeroCardStackImage.activeSelf != isVisible)
        {
            _zeroCardStackImage.SetActive(isVisible);
        }
    }

    private void UpdatePcCardDrawShortcut()
    {
        if (Keyboard.current == null)
        {
            return;
        }

        if (!Keyboard.current.cKey.isPressed)
        {
            _cardDrawShortcutArmed = true;
            return;
        }

        if (!_cardDrawShortcutArmed || !Keyboard.current.cKey.wasPressedThisFrame)
        {
            return;
        }

        if (IsCardSelectionBlockingInput())
        {
            _cardDrawShortcutArmed = false;
            return;
        }

        if (_cardDrawButton == null || !_cardDrawButton.interactable)
        {
            return;
        }

        _cardDrawShortcutArmed = false;
        OnCardDrawButtonClicked();
    }

    /// <summary>
    /// 카드 뽑기 버튼 클릭 (Button OnClick에 연결)
    /// </summary>
    public void OnCardDrawButtonClicked()
    {
        if (IsCardSelectionBlockingInput())
        {
            return;
        }

        if (_cachedCardSystem == null)
        {
            Debug.LogError("[UIManager] _cachedCardSystem이 null입니다! PlayerCardSystem을 찾을 수 없습니다.");
            return;
        }

        Debug.Log($"[UIManager] 카드 뽑기 요청. Stacks: {_cachedCardSystem.CardDrawStacks.Value}");
        _cachedCardSystem.RPC_RequestDrawCards();
    }

    private bool IsCardSelectionBlockingInput()
    {
        return IsCardSelectionOpen || (_cardSelectionPanel != null && _cardSelectionPanel.activeSelf);
    }

    #endregion

    #region 카드 선택 UI

    /// <summary>
    /// 카드 선택 UI 표시 (PlayerCardSystem에서 호출)
    /// </summary>
    public void ShowCardSelection(string[] cardIds)
    {
        if (_cardSelectionPanel == null || _cardContainer == null)
        {
            Debug.LogError("[UIManager] 카드 선택 UI가 설정되지 않았습니다!");
            return;
        }

        // 카드 선택 상태 설정
        IsCardSelectionOpen = true;

        // 기존 카드 제거
        foreach (var card in _currentDisplayedCards)
        {
            Destroy(card);
        }
        _currentDisplayedCards.Clear();

        _cardSelectionPanel.SetActive(true);

        if (_cardSelectionCanvasGroup != null)
        {
            _cardSelectionCanvasGroup.alpha = 0f;
            _cardSelectionCanvasGroup.DOFade(1f, 0.2f);
        }

        Vector3 startPos = _cardDrawButton != null
            ? _cardDrawButton.transform.position
            : new Vector3(Screen.width / 2f, 100f, 0f);

        for (int i = 0; i < cardIds.Length && i < 3; i++)
        {
            CreateCardUI(cardIds[i], i, startPos);
        }
    }

    private void CreateCardUI(string cardId, int index, Vector3 startPos)
    {
        CardData cardData = CardConfig.Instance?.GetCardById(cardId);
        if (cardData == null)
        {
            Debug.LogError($"[UIManager] CardID '{cardId}'를 찾을 수 없습니다!");
            return;
        }

        GameObject prefab = GetCardPrefab(cardData.Rarity);
        if (prefab == null)
        {
            Debug.LogError($"[UIManager] {cardData.Rarity} 등급 Prefab이 설정되지 않았습니다!");
            return;
        }

        GameObject cardObj = Instantiate(prefab, _cardContainer);
        _currentDisplayedCards.Add(cardObj);

        SetupCardUI(cardObj, cardData, index);

        // 애니메이션
        RectTransform rect = cardObj.GetComponent<RectTransform>();
        rect.position = startPos;
        rect.localScale = Vector3.zero;

        Vector3 targetPos = GetCardTargetPosition(index);

        Sequence seq = DOTween.Sequence();
        seq.Append(rect.DOScale(1f, _cardScaleDuration).SetEase(Ease.OutBack).SetDelay(index * _cardDelay));
        seq.Join(rect.DOMove(targetPos, _cardMoveDuration).SetEase(Ease.OutQuad).SetDelay(index * _cardDelay));
    }

    private GameObject GetCardPrefab(CardRarity rarity)
    {
        var config = CardConfig.Instance;
        if (config == null) return null;

        return rarity switch
        {
            CardRarity.OneStar => config.OneStarCardPrefab,
            CardRarity.TwoStar => config.TwoStarCardPrefab,
            CardRarity.ThreeStar => config.ThreeStarCardPrefab,
            _ => null
        };
    }

    private void SetupCardUI(GameObject cardObj, CardData data, int index)
    {
        // 아이콘
        Image iconImage = cardObj.transform.Find("Icon")?.GetComponent<Image>();
        if (iconImage != null && data.Icon != null)
        {
            iconImage.sprite = data.Icon;
            iconImage.enabled = true;
        }

        // 이름
        TextMeshProUGUI nameText = cardObj.transform.Find("Name")?.GetComponent<TextMeshProUGUI>();
        if (nameText != null)
        {
            nameText.text = data.CardName;
        }

        // 설명
        TextMeshProUGUI descText = cardObj.transform.Find("Description")?.GetComponent<TextMeshProUGUI>();
        if (descText != null)
        {
            descText.text = data.Description;
        }

        // 선택 버튼
        Button selectButton = cardObj.transform.Find("SelectButton")?.GetComponent<Button>();
        if (selectButton != null)
        {
            int capturedIndex = index;
            selectButton.onClick.AddListener(() => OnCardSelected(capturedIndex));
        }
    }

    private Vector3 GetCardTargetPosition(int index)
    {
        float scaleFactor = _canvas != null ? _canvas.scaleFactor : 1f;
        float offset = (index - 1) * _cardSpacing * scaleFactor;
        return _cardContainer.position + Vector3.right * offset;
    }

    private void OnCardSelected(int index)
    {
        if (_cachedCardSystem == null)
        {
            var combat = PlayerUtils.GetLocalPlayerCombat();
            _cachedCardSystem = combat?.GetComponent<PlayerCardSystem>();
        }

        // 카드 선택과 C 단축키가 같은 프레임에 겹쳐도 추가 드로우가 나가지 않도록
        // 키를 한 번 뗄 때까지 단축키를 비활성화합니다.
        _cardDrawShortcutArmed = false;
        _cachedCardSystem?.RPC_SelectCard(index);
        HideCardSelection();
    }

    private void HideCardSelection()
    {
        IsCardSelectionOpen = false;

        if (_cardSelectionCanvasGroup != null)
        {
            _cardSelectionCanvasGroup.DOFade(0f, 0.2f).OnComplete(() => _cardSelectionPanel.SetActive(false));
        }
        else
        {
            _cardSelectionPanel.SetActive(false);
        }
    }

    #endregion

    #region 보유 능력 UI

    private void UpdateOwnedAbilityUI()
    {
        if (_abilityContainer == null || _abilityButtonPrefab == null)
        {
            return;
        }

        if (_cachedCardSystem == null)
        {
            var combat = PlayerUtils.GetLocalPlayerCombat();
            _cachedCardSystem = combat?.GetComponent<PlayerCardSystem>();
            if (_cachedCardSystem == null)
            {
                return;
            }
        }

        var config = CardConfig.Instance;
        if (config == null) return;

        // 변경 감지를 위한 간단한 체크 (성능 최적화)
        int currentCount = 0;
        foreach (var cardId in _cachedCardSystem.OwnedCardIds)
        {
            CardData cardData = config.GetCardById(cardId);
            if (cardData != null && IsSpecialAbilityCard(cardData))
            {
                currentCount++;
            }
        }

        // 개수가 같으면 업데이트 불필요
        if (currentCount == _lastOwnedAbilityCount && currentCount == _currentAbilityButtons.Count) return;

        _lastOwnedAbilityCount = currentCount;

        // 기존 버튼 제거
        foreach (var btn in _currentAbilityButtons)
        {
            Destroy(btn);
        }
        _currentAbilityButtons.Clear();

        // 보유한 특수 능력 카드만 표시
        foreach (var cardId in _cachedCardSystem.OwnedCardIds)
        {
            CardData cardData = config.GetCardById(cardId);
            if (cardData != null && IsSpecialAbilityCard(cardData))
            {
                CreateAbilityButton(cardData);
            }
        }
    }

    private bool IsSpecialAbilityCard(CardData card)
    {
        if (string.IsNullOrEmpty(card.AbilityID)) return false;
        return !card.AbilityID.Contains("Boost");
    }

    private void CreateAbilityButton(CardData card)
    {
        GameObject btnObj = Instantiate(_abilityButtonPrefab, _abilityContainer);
        _currentAbilityButtons.Add(btnObj);

        // 프리팹 자체가 Icon Image
        Image iconImage = btnObj.GetComponent<Image>();
        if (iconImage != null && card.Icon != null)
        {
            iconImage.sprite = card.Icon;
        }

        // 입력 차단 컴포넌트 추가
        UIInputBlocker blocker = btnObj.GetComponent<UIInputBlocker>();
        if (blocker == null) blocker = btnObj.AddComponent<UIInputBlocker>();
        // 기본값 true이므로 별도 설정 불필요

        // PointerDown/PointerUp으로 누르고 있는 동안만 팝업 표시
        EventTrigger trigger = btnObj.GetComponent<EventTrigger>();
        if (trigger == null) trigger = btnObj.AddComponent<EventTrigger>();

        // PointerDown - 팝업 표시
        EventTrigger.Entry pointerDown = new EventTrigger.Entry();
        pointerDown.eventID = EventTriggerType.PointerDown;
        pointerDown.callback.AddListener((data) => {
            var pData = data as PointerEventData;
            if (pData != null) ShowAbilityDetail(card, pData.position);
        });
        trigger.triggers.Add(pointerDown);

        // PointerUp - 팝업 숨김
        EventTrigger.Entry pointerUp = new EventTrigger.Entry();
        pointerUp.eventID = EventTriggerType.PointerUp;
        pointerUp.callback.AddListener((_) => CloseAbilityDetail());
        trigger.triggers.Add(pointerUp);

        // PointerExit - 버튼 밖으로 나가도 숨김
        EventTrigger.Entry pointerExit = new EventTrigger.Entry();
        pointerExit.eventID = EventTriggerType.PointerExit;
        pointerExit.callback.AddListener((_) => CloseAbilityDetail());
        trigger.triggers.Add(pointerExit);
    }

    private void ShowAbilityDetail(CardData card, Vector2 screenPos)
    {
        CloseAbilityDetail();

        if (card == null)
        {
            Debug.LogWarning("[UIManager] 표시할 능력 카드 데이터가 없습니다.");
            return;
        }

        GameObject prefab = GetCardPrefab(card.Rarity);
        if (prefab == null)
        {
            Debug.LogWarning($"[UIManager] {card.Rarity} 등급 능력 카드 프리뷰 Prefab이 설정되지 않았습니다.");
            return;
        }

        Canvas previewCanvas = ResolveAbilityPreviewCanvas();
        if (previewCanvas == null)
        {
            Debug.LogWarning("[UIManager] 능력 카드 프리뷰를 표시할 Canvas를 찾을 수 없습니다.");
            return;
        }

        _abilityPreviewCard = Instantiate(prefab, previewCanvas.transform, false);
        _abilityPreviewCard.transform.SetAsLastSibling();

        RectTransform rect = _abilityPreviewCard.GetComponent<RectTransform>();
        if (rect == null)
        {
            Debug.LogWarning("[UIManager] 능력 카드 프리뷰 Prefab에 RectTransform이 없습니다.");
            Destroy(_abilityPreviewCard);
            _abilityPreviewCard = null;
            return;
        }

        // [Smart Pivot] 터치 위치에 따라 피벗을 조정하여 화면 밖으로 나가지 않게 함
        // 화면 오른쪽이면 피벗을 오른쪽(1)으로 설정하여 왼쪽으로 커지게 함
        // 화면 위쪽이면 피벗을 위쪽(1)으로 설정하여 아래로 커지게 함
        float pivotX = (screenPos.x > Screen.width * 0.5f) ? 1.1f : -0.1f; // 손가락에 가리지 않게 약간의 여유(0.1)
        float pivotY = (screenPos.y > Screen.height * 0.5f) ? 1.1f : -0.1f;

        // Clamp to 0 and 1 for strict bounds if preferred, but slight offset helps visibility
        pivotX = (screenPos.x > Screen.width * 0.5f) ? 1f : 0f;
        pivotY = (screenPos.y > Screen.height * 0.5f) ? 1f : 0f;

        rect.pivot = new Vector2(pivotX, pivotY);

        // AbilityContainer와 같은 Canvas 기준 좌표로 변환해야 다른 Canvas에 잘못 생성되는 문제를 피할 수 있음
        RectTransform canvasRect = previewCanvas.transform as RectTransform;
        Camera eventCamera = GetCanvasEventCamera(previewCanvas);
        if (canvasRect != null &&
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPos, eventCamera, out Vector2 localPoint))
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = localPoint;
        }
        else
        {
            rect.position = screenPos;
        }

        // 초기 스케일 0
        rect.localScale = Vector3.zero;

        // 투명도 설정
        CanvasGroup cg = _abilityPreviewCard.GetComponent<CanvasGroup>();
        if (cg == null) cg = _abilityPreviewCard.AddComponent<CanvasGroup>();
        cg.alpha = _abilityPreviewAlpha;
        cg.blocksRaycasts = false;

        // 카드 내용 설정
        SetupCardUI(_abilityPreviewCard, card, 0);

        // 미리보기에서는 선택 버튼 숨기기
        Transform selectBtn = _abilityPreviewCard.transform.Find("SelectButton");
        if (selectBtn != null)
        {
            selectBtn.gameObject.SetActive(false);
        }

        // 등장 애니메이션 (Draw와 유사한 느낌)
        _abilityPreviewTween = rect.DOScale(_abilityPreviewScale, 0.25f)
            .SetEase(Ease.OutBack)
            .SetUpdate(true);
    }

    private void CloseAbilityDetail()
    {
        _abilityPreviewTween?.Kill();
        _abilityPreviewTween = null;

        if (_abilityPreviewCard != null)
        {
            Destroy(_abilityPreviewCard);
            _abilityPreviewCard = null;
        }
    }

    private Canvas ResolveAbilityPreviewCanvas()
    {
        Canvas abilityCanvas = _abilityContainer != null ? _abilityContainer.GetComponentInParent<Canvas>() : null;
        if (abilityCanvas != null)
        {
            return abilityCanvas;
        }

        if (_canvas != null)
        {
            return _canvas;
        }

        _canvas = ResolvePrimaryCanvas();
        return _canvas;
    }

    private Camera GetCanvasEventCamera(Canvas canvas)
    {
        if (canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay)
        {
            return null;
        }

        return canvas.worldCamera != null ? canvas.worldCamera : Camera.main;
    }

    #endregion

    #region 아이템 정보 UI

    /// <summary>
    /// 아이템 정보 패널을 슬롯 위쪽 고정 위치에 표시합니다.
    /// </summary>
    /// <param name="itemData">표시할 아이템 데이터입니다.</param>
    /// <param name="tier">표시할 아이템 등급입니다.</param>
    /// <param name="slotRect">기준이 되는 인벤토리 슬롯 RectTransform입니다.</param>
    public void ShowItemDetailAboveSlot(ItemData itemData, ItemTier tier, RectTransform slotRect)
    {
        if (itemData == null || slotRect == null)
        {
            return;
        }

        Canvas targetCanvas = ResolveCanvasForSlot(slotRect);
        if (targetCanvas == null)
        {
            return;
        }

        CloseItemDetail();

        if (_itemInfoPanelPrefab == null)
        {
            if (!_hasWarnedMissingItemInfoPanelPrefab)
            {
                Debug.LogWarning("[UIManager] 아이템 정보 패널 프리팹이 설정되지 않았습니다.");
                _hasWarnedMissingItemInfoPanelPrefab = true;
            }

            return;
        }

        _itemInfoPanelInstance = Instantiate(_itemInfoPanelPrefab, targetCanvas.transform);
        _itemInfoPanelInstance.transform.SetAsLastSibling();

        ItemInfoPanelUI panelUI = _itemInfoPanelInstance.GetComponent<ItemInfoPanelUI>();
        if (panelUI == null)
        {
            panelUI = _itemInfoPanelInstance.AddComponent<ItemInfoPanelUI>();
        }

        panelUI.SetItem(itemData, tier);

        RectTransform panelRect = _itemInfoPanelInstance.GetComponent<RectTransform>();
        if (panelRect == null)
        {
            Debug.LogWarning("[UIManager] 아이템 정보 패널 프리팹에 RectTransform이 없습니다.");
            CloseItemDetail();
            return;
        }

        CanvasGroup canvasGroup = _itemInfoPanelInstance.GetComponent<CanvasGroup>();
        if (canvasGroup == null)
        {
            canvasGroup = _itemInfoPanelInstance.AddComponent<CanvasGroup>();
        }

        canvasGroup.alpha = 0f;
        canvasGroup.blocksRaycasts = false;

        LayoutRebuilder.ForceRebuildLayoutImmediate(panelRect);
        PositionItemDetailPanel(panelRect, slotRect, targetCanvas);
        PlayItemDetailShowAnimation(panelRect, canvasGroup);
    }

    /// <summary>
    /// 현재 표시 중인 아이템 정보 패널을 닫습니다.
    /// </summary>
    public void CloseItemDetail()
    {
        _itemInfoPanelTween?.Kill();
        _itemInfoPanelTween = null;

        if (_itemInfoPanelInstance != null)
        {
            Destroy(_itemInfoPanelInstance);
            _itemInfoPanelInstance = null;
        }
    }

    private void PositionItemDetailPanel(RectTransform panelRect, RectTransform slotRect, Canvas targetCanvas)
    {
        RectTransform canvasRect = targetCanvas.transform as RectTransform;
        if (canvasRect == null)
        {
            return;
        }

        Vector3[] slotCorners = new Vector3[4];
        slotRect.GetWorldCorners(slotCorners);
        Vector3 slotTopCenter = (slotCorners[1] + slotCorners[2]) * 0.5f;

        Camera canvasCamera = GetCanvasCamera(targetCanvas);
        Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(canvasCamera, slotTopCenter);

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                canvasRect,
                screenPoint,
                canvasCamera,
                out Vector2 localPoint))
        {
            return;
        }

        panelRect.pivot = new Vector2(0.5f, 0f);
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.anchoredPosition = ClampItemDetailAnchoredPosition(
            panelRect,
            canvasRect,
            localPoint + _itemInfoSlotOffset);
    }

    private Vector2 ClampItemDetailAnchoredPosition(
        RectTransform panelRect,
        RectTransform canvasRect,
        Vector2 desiredPosition)
    {
        Rect canvasBounds = canvasRect.rect;
        Vector2 panelSize = panelRect.rect.size;
        float scale = Mathf.Max(_itemInfoPreviewScale, 0.01f);
        Vector2 scaledSize = panelSize * scale;

        if (scaledSize.x <= 0f || scaledSize.y <= 0f)
        {
            return desiredPosition;
        }

        float minX = canvasBounds.xMin + scaledSize.x * panelRect.pivot.x;
        float maxX = canvasBounds.xMax - scaledSize.x * (1f - panelRect.pivot.x);
        float minY = canvasBounds.yMin + scaledSize.y * panelRect.pivot.y;
        float maxY = canvasBounds.yMax - scaledSize.y * (1f - panelRect.pivot.y);

        return new Vector2(
            ClampToRange(desiredPosition.x, minX, maxX),
            ClampToRange(desiredPosition.y, minY, maxY));
    }

    private void PlayItemDetailShowAnimation(RectTransform panelRect, CanvasGroup canvasGroup)
    {
        float targetScale = Mathf.Max(_itemInfoPreviewScale, 0.01f);
        float duration = Mathf.Max(0f, _itemInfoShowDuration);

        panelRect.localScale = Vector3.zero;

        _itemInfoPanelTween = DOTween.Sequence()
            .SetUpdate(UpdateType.Normal, true)
            .Join(canvasGroup.DOFade(_itemInfoPreviewAlpha, duration))
            .Join(panelRect.DOScale(targetScale, duration).SetEase(Ease.OutBack));
    }

    private bool EnsureCanvas()
    {
        if (_canvas != null)
        {
            return true;
        }

        _canvas = GetComponentInParent<Canvas>();
        if (_canvas == null)
        {
            _canvas = FindFirstObjectByType<Canvas>();
        }

        if (_canvas != null)
        {
            return true;
        }

        Debug.LogError("[UIManager] Canvas를 찾을 수 없어 아이템 정보 UI를 표시할 수 없습니다.");
        return false;
    }

    private Canvas ResolveCanvasForSlot(RectTransform slotRect)
    {
        Canvas slotCanvas = slotRect.GetComponentInParent<Canvas>();
        if (slotCanvas != null)
        {
            return slotCanvas;
        }

        return EnsureCanvas() ? _canvas : null;
    }

    private Camera GetCanvasCamera(Canvas canvas)
    {
        return canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? canvas.worldCamera
            : null;
    }

    private static float ClampToRange(float value, float min, float max)
    {
        return min <= max
            ? Mathf.Clamp(value, min, max)
            : value;
    }

    #endregion

    #region 게임 결과

    /// <summary>
    /// 승리 결과를 표시합니다.
    /// </summary>
    public void ShowVictory(int killCount)
    {
        ShowGameResult(killCount, 1);
    }

    /// <summary>
    /// 패배 결과를 표시합니다.
    /// </summary>
    public void ShowDefeat(int killCount, int rank)
    {
        ShowGameResult(killCount, rank);
    }

    /// <summary>
    /// 무승부 결과를 표시합니다.
    /// </summary>
    public void ShowTie(int killCount, int rank = 1)
    {
        ShowGameResult(killCount, Mathf.Max(1, rank));
    }

    private void ShowGameResult(int killCount, int rank)
    {
        InitializeGameResultUI();

        if (_gameResultPanel == null)
        {
            Debug.LogWarning("[UIManager] 결과 패널 참조가 없어 결과 UI를 표시할 수 없습니다.");
            return;
        }

        _currentResultKillCount = Mathf.Max(0, killCount);
        _currentResultRank = Mathf.Max(1, rank);
        _isResultVisible = true;

        ApplyGameResultText();
        _gameResultPanel.SetActive(true);

        if (!_hasLoadedRankedMmr)
        {
            _ = CacheLocalRankedMmrAsync();
        }
    }

    private void ApplyGameResultText()
    {
        int delta = CalculateRankScoreDelta(_currentResultRank, _currentResultKillCount);
        int currentRankScore = Mathf.Clamp(_cachedRankedMmr + delta, MIN_RANKED_MMR, MAX_RANKED_MMR);

        if (_gameResultText != null)
        {
            _gameResultText.text = $"등수 {_currentResultRank}위";
        }

        if (_gameResultStatsText != null)
        {
            _gameResultStatsText.text = $"킬 수: {_currentResultKillCount}\n현재 랭크 점수: {currentRankScore} ({FormatSignedValue(delta)})";
        }
    }

    private int CalculateRankScoreDelta(int rank, int killCount)
    {
        if (GameStateManager.Instance == null || GameStateManager.Instance.CurrentGameMode != GameMode.Ranked)
        {
            return 0;
        }

        int participantCount = ResolveRankedParticipantCount();
        int safeParticipants = Mathf.Max(2, participantCount);
        int safeRank = Mathf.Clamp(rank, 1, safeParticipants);
        float expectedRank = (safeParticipants + 1) * 0.5f;
        float performanceScore = expectedRank - safeRank;
        int placementDelta = Mathf.RoundToInt(performanceScore * RANK_PLACEMENT_WEIGHT);
        int combatDelta = Mathf.Max(0, killCount) * RANK_KILL_WEIGHT;
        return Mathf.Clamp(placementDelta + combatDelta, MIN_RANK_SCORE_DELTA, MAX_RANK_SCORE_DELTA);
    }

    private int ResolveRankedParticipantCount()
    {
        if (GameStateManager.Instance == null)
        {
            return 2;
        }

        int targetPlayerCount = GameStateManager.Instance.TargetPlayerCount.Value;
        int connectedPlayers = GameStateManager.Instance.ConnectedPlayers.Value;
        return Mathf.Max(2, Mathf.Max(targetPlayerCount, connectedPlayers));
    }

    private async Task CacheLocalRankedMmrAsync()
    {
        if (_isLoadingRankedMmr)
        {
            return;
        }

        _isLoadingRankedMmr = true;

        try
        {
            if (!ServiceLocator.TryGet<IAuthService>(out IAuthService authService) ||
                authService == null ||
                !authService.IsSignedIn ||
                string.IsNullOrWhiteSpace(authService.UserId))
            {
                _cachedRankedMmr = DEFAULT_RANKED_MMR;
                _hasLoadedRankedMmr = true;
                RefreshVisibleGameResult();
                return;
            }

            if (!ServiceLocator.TryGet<IPlayerDataService>(out IPlayerDataService playerDataService) ||
                playerDataService == null)
            {
                _cachedRankedMmr = DEFAULT_RANKED_MMR;
                _hasLoadedRankedMmr = true;
                RefreshVisibleGameResult();
                return;
            }

            PlayerProfile profile = await playerDataService.GetPlayerProfileAsync(authService.UserId.Trim());
            _cachedRankedMmr = Mathf.Clamp(profile?.RankedMmr ?? DEFAULT_RANKED_MMR, MIN_RANKED_MMR, MAX_RANKED_MMR);
            _hasLoadedRankedMmr = true;
            RefreshVisibleGameResult();
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[UIManager] 랭크 점수 조회 실패: {ex.Message}");
        }
        finally
        {
            _isLoadingRankedMmr = false;
        }
    }

    private void RefreshVisibleGameResult()
    {
        if (!_isResultVisible)
        {
            return;
        }

        ApplyGameResultText();
    }

    private static string FormatSignedValue(int value)
    {
        return value >= 0 ? $"+{value}" : value.ToString();
    }

    private void OnReturnToLobbyFromResult()
    {
        OnConfirmExit();
    }

    #endregion

    #region 오버헤드 UI

    /// <summary>
    /// 기존 플레이어 OverheadUI 등록 (Late Joiner용)
    /// </summary>
    private void RegisterExistingPlayersUI()
    {
        // 지연 실행 (NetworkObject 완전 스폰 대기)
        StartCoroutine(RegisterExistingPlayersUICoroutine());
    }

    private IEnumerator RegisterExistingPlayersUICoroutine()
    {
        // 1프레임 대기 (모든 NetworkObject 스폰 완료 대기)
        yield return null;

        PlayerController[] allPlayers = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        int registeredCount = 0;

        foreach (PlayerController player in allPlayers)
        {
            if (player != null && player.NetworkObject != null && player.NetworkObject.IsSpawned)
            {
                // 이미 등록된 플레이어 생략
                if (!_overheadUIs.ContainsKey(player.transform))
                {
                    RegisterPlayerOverheadUI(player.transform);
                    registeredCount++;
                }
            }
        }

        if (registeredCount > 0)
        {
            Debug.Log($"[UIManager] Late Joiner - {registeredCount}개 플레이어 OverheadUI 등록 완료");
        }
    }

    public void RegisterPlayerOverheadUI(Transform playerTransform)
    {
        if (_overheadUIPrefab == null) { Debug.LogError("[UIManager] OverheadUI 프리팹이 설정되지 않았습니다!"); return; }
        if (_overheadUIs.ContainsKey(playerTransform)) { Debug.LogWarning($"[UIManager] {playerTransform.name}의 오버헤드 UI가 이미 등록되어 있습니다!"); return; }

        Transform container = _overheadUIContainer != null ? _overheadUIContainer : _canvas.transform;
        PlayerOverheadUI ui = Instantiate(_overheadUIPrefab, container);
        ui.SetTargetPlayer(playerTransform);
        _overheadUIs.Add(playerTransform, ui);
    }

    public void UnregisterPlayerOverheadUI(Transform playerTransform)
    {
        if (playerTransform == null) return;
        if (_overheadUIs.TryGetValue(playerTransform, out PlayerOverheadUI ui))
        {
            if (ui != null) Destroy(ui.gameObject);
            _overheadUIs.Remove(playerTransform);
        }
    }

    #endregion
    #region 아이템 픽업 UI

    private void UpdatePickupUI()
    {
        // 카드 선택 UI가 열려있으면 피킹 패널 숨김
        if (IsCardSelectionOpen)
        {
            if (_pickupPanel != null && _pickupPanel.activeSelf)
                _pickupPanel.SetActive(false);
            return;
        }

        // 아직 초기화 안 됐으면 로컬 플레이어 찾기 시도
        if (_pickupDetector == null)
        {
            var inventory = PlayerUtils.GetLocalPlayerInventory();
            if (inventory != null)
            {
                _pickupDetector = inventory.GetComponent<ItemPickupDetector>();

                if (_pickupDetector != null)
                {
                    _pickupDetector.OnItemsChanged += UpdatePickupPanel;
                    // 이미 감지된 아이템이 있다면 즉시 업데이트
                    UpdatePickupPanel(_pickupDetector.GetNearbyItems());
                }
            }
        }
    }

    private void UpdatePickupPanel(List<NetworkedItem> nearbyItems)
    {
        _activePickupEntries.Clear();

        if (nearbyItems == null || nearbyItems.Count == 0)
        {
            if (_pickupPanel != null)
                _pickupPanel.SetActive(false);

            foreach (var kvp in _pickupEntriesByObjectId)
            {
                if (kvp.Value != null)
                {
                    kvp.Value.gameObject.SetActive(false);
                }
            }
            return;
        }

        if (_pickupPanel != null)
        {
            if (!_pickupPanel.activeSelf)
            {
                _pickupPanel.SetActive(true);
            }
        }

        HashSet<int> visibleObjectIds = new HashSet<int>();
        int siblingIndex = 0;

        foreach (var item in nearbyItems)
        {
            if (item == null || item.NetworkObject == null) continue;

            ItemData itemData = item.GetItemData();
            if (itemData == null) continue;

            int objectId = item.NetworkObject.ObjectId;
            visibleObjectIds.Add(objectId);

            NetworkedItem currentEquipped = GetCurrentEquippedItem(itemData.ItemType);

            if (_entryPrefab == null || _entryContainer == null)
            {
                continue;
            }

            if (!_pickupEntriesByObjectId.TryGetValue(objectId, out ItemPickupEntry entry) || entry == null)
            {
                entry = Instantiate(_entryPrefab, _entryContainer);
                _pickupEntriesByObjectId[objectId] = entry;
            }

            entry.gameObject.SetActive(true);
            entry.transform.SetSiblingIndex(siblingIndex++);
            entry.Initialize(item, currentEquipped);
            _activePickupEntries.Add(entry);
        }

        List<int> removeIds = new List<int>();
        foreach (var kvp in _pickupEntriesByObjectId)
        {
            if (visibleObjectIds.Contains(kvp.Key))
            {
                continue;
            }

            if (kvp.Value != null)
            {
                kvp.Value.gameObject.SetActive(false);
            }
            removeIds.Add(kvp.Key);
        }

        for (int i = 0; i < removeIds.Count; i++)
        {
            _pickupEntriesByObjectId.Remove(removeIds[i]);
        }
    }

    private NetworkedItem GetCurrentEquippedItem(ItemType itemType)
    {
        if (_cachedInventory == null) return null;
        return _cachedInventory.GetEquippedItem(itemType);
    }

    #endregion

    #region 일시정지 시스템

    // Start나 Awake에서 이 메서드를 호출하거나, 리스너를 직접 Awake에 추가해도 됩니다.
    // 하지만 UIManager는 상속 구조이므로 InitializePauseSystem()을 Awake에서 호출하도록 수정합니다.
    private void InitializePauseSystem()
    {
        if (_pauseButton != null) _pauseButton.onClick.AddListener(OpenPauseMenu);
        if (_pauseCloseButton != null) _pauseCloseButton.onClick.AddListener(ClosePauseMenu);

        if (_optionsButton != null) _optionsButton.onClick.AddListener(OnOptionsClicked);
        if (_exitGameButton != null) _exitGameButton.onClick.AddListener(OnExitGameClicked);

        if (_confirmExitButton != null) _confirmExitButton.onClick.AddListener(OnConfirmExit);
        if (_cancelExitButton != null) _cancelExitButton.onClick.AddListener(OnCancelExit);
        if (_closeSettingsButton != null) _closeSettingsButton.onClick.AddListener(OnCloseOptions);

        if (_pausePanel != null) _pausePanel.SetActive(false);
        if (_exitPopup != null) _exitPopup.SetActive(false);
        if (_settingsPopup != null) _settingsPopup.SetActive(false);
    }

    private void UpdatePauseInput()
    {
        // PC: ESC 키로 일시정지 토글
        if (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            if (_exitPopup != null && _exitPopup.activeSelf)
            {
                OnCancelExit();
                return;
            }

            if (_settingsPopup != null && _settingsPopup.activeSelf)
            {
                OnCloseOptions();
                return;
            }

            TogglePauseMenu();
        }
    }

    public void TogglePauseMenu()
    {
        if (_pausePanel != null)
        {
            if (_pausePanel.activeSelf) ClosePauseMenu();
            else OpenPauseMenu();
        }
    }

    public void OpenPauseMenu()
    {
        if (_pausePanel != null) _pausePanel.SetActive(true);
        // 멀티플레이어 게임이므로 Time.timeScale 건드리지 않음
    }

    public void ClosePauseMenu()
    {
        if (_pausePanel != null) _pausePanel.SetActive(false);
        if (_exitPopup != null) _exitPopup.SetActive(false);
        if (_settingsPopup != null) _settingsPopup.SetActive(false);
    }

    private void OnOptionsClicked()
    {
        if (_settingsPopup != null)
        {
            EnsureSettingsPopupController();
            if (_pausePanel != null && !_settingsPopup.transform.IsChildOf(_pausePanel.transform))
            {
                _pausePanel.SetActive(false);
            }

            _settingsPopup.SetActive(true);
        }
    }

    private void OnExitGameClicked()
    {
        if (_exitPopup != null)
        {
            if (_pausePanel != null) _pausePanel.SetActive(false); // [Modify] 패널 숨김
            _exitPopup.SetActive(true);
        }
        else
        {
            OnConfirmExit();
        }
    }

    private void OnConfirmExit()
    {
        // 최우선: MatchmakingManager를 통해 정상적인 퇴장 절차 수행 (Lobby 세션 나가기, 네트워크 종료 등)
        if (MatchmakingManager.Instance != null)
        {
            MatchmakingManager.Instance.CancelAndReturnToLobby();
            return;
        }

        // Fallback: 매니저가 없을 경우 (예: 에디터 테스트) 수동 처리
        if (InstanceFinder.IsServerStarted)
        {
             InstanceFinder.ServerManager.StopConnection(true);
        }
        else if (InstanceFinder.ClientManager != null)
        {
            InstanceFinder.ClientManager.StopConnection();
        }
        if (AppRoot.TryGet(out AppRoot appRoot))
        {
            _ = appRoot.SceneTransitions.GoToAsync(SceneRouteId.Lobby, SceneTransitionOptions.Default);
        }
    }

    private void OnCancelExit()
    {
        if (_exitPopup != null) _exitPopup.SetActive(false);
        if (_pausePanel != null) _pausePanel.SetActive(true); // [Modify] 패널 다시 표시
    }

    private void OnCloseOptions()
    {
        if (_settingsPopup != null) _settingsPopup.SetActive(false);
        if (_pausePanel != null) _pausePanel.SetActive(true);
    }

    private void EnsureSettingsPopupController()
    {
        if (_settingsPopup == null)
        {
            return;
        }

        Type controllerType = FindSettingsPopupControllerType();
        if (controllerType == null)
        {
            Debug.LogWarning("[UIManager] SettingsPopupUI 타입을 찾지 못해 환경설정 컨트롤러를 연결하지 못했습니다.");
            return;
        }

        if (_settingsPopup.GetComponent(controllerType) == null)
        {
            _settingsPopup.AddComponent(controllerType);
        }
    }

    private static Type FindSettingsPopupControllerType()
    {
        Type controllerType = Type.GetType("SettingsPopupUI");
        if (controllerType != null && typeof(MonoBehaviour).IsAssignableFrom(controllerType))
        {
            return controllerType;
        }

        System.Reflection.Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
        for (int i = 0; i < assemblies.Length; i++)
        {
            controllerType = assemblies[i].GetType("SettingsPopupUI");
            if (controllerType != null && typeof(MonoBehaviour).IsAssignableFrom(controllerType))
            {
                return controllerType;
            }
        }

        return null;
    }

    #endregion
}
