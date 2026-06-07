using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProjectVoid.Practice
{
    /// <summary>
    /// GamePlayTest에서 사용하는 수동 바인딩형 테스트 UI입니다.
    /// </summary>
    [DefaultExecutionOrder(-900)]
    public sealed class GamePlayTestDebugToolUI : MonoBehaviour
    {
        #region Constants

        private const string GAMEPLAY_TEST_SCENE_NAME = "GamePlayTest";
        private const string GAMEPLAY_SCENE_NAME = "GamePlay";
        private const float REFRESH_INTERVAL = 1f;

        #endregion

        #region Singleton

        private static GamePlayTestDebugToolUI _instance;

        #endregion

        #region Serialized Fields

        [Header("루트")]
        [SerializeField] private GameObject _panelRoot;
        [SerializeField] private GameObject _contentRoot;

        [Header("동작 옵션")]
        [SerializeField] private bool _startCollapsed = false;

        [Header("드롭다운")]
        [SerializeField] private TMP_Dropdown _cardDropdown;
        [SerializeField] private TMP_Dropdown _itemDropdown;
        [SerializeField] private TMP_Dropdown _itemTierDropdown;

        [Header("체크박스")]
        [SerializeField] private Toggle _infiniteHealthToggle;
        [SerializeField] private Toggle _infiniteAmmoToggle;

        [Header("버튼")]
        [SerializeField] private Button _grantCardButton;
        [SerializeField] private Button _spawnItemButton;
        [SerializeField] private Button _fillHealthButton;
        [SerializeField] private Button _fillAmmoButton;
        [SerializeField] private Button _collapseButton;

        [Header("텍스트")]
        [SerializeField] private TextMeshProUGUI _statusText;

        #endregion

        #region Private Fields

        private readonly List<CardData> _availableCards = new List<CardData>();
        private readonly List<ItemData> _availableItems = new List<ItemData>();
        private readonly List<ItemTier> _availableItemTiers = new List<ItemTier>();

        private PlayerCombat _cachedCombat;
        private PlayerInventory _cachedInventory;
        private PlayerCardSystem _cachedCardSystem;
        private NetworkedWeapon _cachedWeapon;
        private GamePlayTestCommandExecutor _cachedExecutor;

        private float _lastRefreshTime;
        private bool _isCollapsed;
        private bool _isVisible = true;

        #endregion

        #region Unity Lifecycle

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;

            // Bootstrap 흐름(GamePlayTest → GamePlay 씬 전환)에서만 DontDestroyOnLoad 필요
            if (SceneManager.GetActiveScene().name != GAMEPLAY_SCENE_NAME)
            {
                transform.SetParent(null);
                DontDestroyOnLoad(gameObject);
            }

            // 접기/펼치기는 다른 바인딩 누락과 무관하게 항상 동작
            if (_collapseButton != null)
            {
                _collapseButton.onClick.RemoveListener(ToggleCollapsed);
                _collapseButton.onClick.AddListener(ToggleCollapsed);
            }

            if (_contentRoot != null)
            {
                _contentRoot.SetActive(!_startCollapsed);
            }

            if (_collapseButton != null)
            {
                SetButtonLabel(_collapseButton, _startCollapsed ? "펼치기" : "접기");
            }

            _isCollapsed = _startCollapsed;

            if (!ValidateBindings())
            {
                Debug.LogError("[GamePlayTestDebugToolUI] 인스펙터 바인딩이 비어 있습니다. 씬에서 모든 참조를 직접 연결하세요.");
                enabled = false;
                return;
            }

            BindUiEvents();
            ApplyInitialFoldState();
            RefreshPlayerReferences(force: true);
            RefreshDataSources(force: true);
            UpdateControlState();
            UpdatePanelVisibility();
            SetStatus("GamePlayTest 테스트 툴이 준비되었습니다. (F10 토글)");

            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void Update()
        {
            HandleToggleInput();
            RefreshPlayerReferences();

            if (Time.unscaledTime - _lastRefreshTime >= REFRESH_INTERVAL)
            {
                _lastRefreshTime = Time.unscaledTime;
                RefreshDataSources(force: false);
            }

            UpdateControlState();
            UpdatePanelVisibility();
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }

            UnsubscribeFromExecutor();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            UnbindUiEvents();
        }

        #endregion

        #region Initialization

        private bool ValidateBindings()
        {
            return _panelRoot != null &&
                   _contentRoot != null &&
                   _cardDropdown != null &&
                   _itemDropdown != null &&
                   _itemTierDropdown != null &&
                   _grantCardButton != null &&
                   _spawnItemButton != null &&
                   _fillHealthButton != null &&
                   _fillAmmoButton != null &&
                   _collapseButton != null &&
                   _statusText != null &&
                   _infiniteHealthToggle != null &&
                   _infiniteAmmoToggle != null;
        }

        private void BindUiEvents()
        {
            _collapseButton.onClick.RemoveListener(ToggleCollapsed);
            _grantCardButton.onClick.RemoveListener(OnGrantCardButtonClicked);
            _spawnItemButton.onClick.RemoveListener(OnSpawnItemButtonClicked);
            _fillHealthButton.onClick.RemoveListener(OnFillHealthButtonClicked);
            _fillAmmoButton.onClick.RemoveListener(OnFillAmmoButtonClicked);
            _infiniteHealthToggle.onValueChanged.RemoveListener(OnInfiniteHealthToggleChanged);
            _infiniteAmmoToggle.onValueChanged.RemoveListener(OnInfiniteAmmoToggleChanged);

            _collapseButton.onClick.AddListener(ToggleCollapsed);
            _grantCardButton.onClick.AddListener(OnGrantCardButtonClicked);
            _spawnItemButton.onClick.AddListener(OnSpawnItemButtonClicked);
            _fillHealthButton.onClick.AddListener(OnFillHealthButtonClicked);
            _fillAmmoButton.onClick.AddListener(OnFillAmmoButtonClicked);
            _infiniteHealthToggle.onValueChanged.AddListener(OnInfiniteHealthToggleChanged);
            _infiniteAmmoToggle.onValueChanged.AddListener(OnInfiniteAmmoToggleChanged);
        }

        private void ApplyInitialFoldState()
        {
            _isCollapsed = _startCollapsed;

            if (_contentRoot != null)
            {
                _contentRoot.SetActive(!_isCollapsed);
            }

            SetButtonLabel(_collapseButton, _isCollapsed ? "펼치기" : "접기");
        }

        private void UnbindUiEvents()
        {
            if (_collapseButton != null)
            {
                _collapseButton.onClick.RemoveListener(ToggleCollapsed);
            }

            if (_grantCardButton != null)
            {
                _grantCardButton.onClick.RemoveListener(OnGrantCardButtonClicked);
            }

            if (_spawnItemButton != null)
            {
                _spawnItemButton.onClick.RemoveListener(OnSpawnItemButtonClicked);
            }

            if (_fillHealthButton != null)
            {
                _fillHealthButton.onClick.RemoveListener(OnFillHealthButtonClicked);
            }

            if (_fillAmmoButton != null)
            {
                _fillAmmoButton.onClick.RemoveListener(OnFillAmmoButtonClicked);
            }

            if (_infiniteHealthToggle != null)
            {
                _infiniteHealthToggle.onValueChanged.RemoveListener(OnInfiniteHealthToggleChanged);
            }

            if (_infiniteAmmoToggle != null)
            {
                _infiniteAmmoToggle.onValueChanged.RemoveListener(OnInfiniteAmmoToggleChanged);
            }
        }

        #endregion

        #region UI Events

        private void OnGrantCardButtonClicked()
        {
            CardData selectedCard = GetSelectedCard();

            if (_cachedExecutor != null)
            {
                if (selectedCard == null)
                {
                    SetStatus("지급할 카드를 선택하세요.", false);
                    return;
                }
                _cachedExecutor.ServerRpc_GrantCard(selectedCard.CardID);
                return;
            }

            if (!CanExecuteLocally())
            {
                SetStatus("서버 테스트 실행자 연결 대기 중입니다.", false);
                return;
            }

            bool success = GamePlayTestRuntimeCommands.TryGrantCard(_cachedCardSystem, selectedCard, out string message);
            SetStatus(message, success);
        }

        private void OnSpawnItemButtonClicked()
        {
            ItemData selectedItem = GetSelectedItem();
            ItemTier selectedTier = GetSelectedItemTier();

            if (_cachedExecutor != null)
            {
                if (selectedItem == null)
                {
                    SetStatus("드랍할 아이템을 선택하세요.", false);
                    return;
                }
                _cachedExecutor.ServerRpc_SpawnItem(selectedItem.ItemID, selectedTier);
                return;
            }

            if (!CanExecuteLocally())
            {
                SetStatus("서버 테스트 실행자 연결 대기 중입니다.", false);
                return;
            }

            bool success = GamePlayTestRuntimeCommands.TrySpawnItem(_cachedInventory, selectedItem, selectedTier, out string message);
            SetStatus(message, success);
        }

        private void OnFillHealthButtonClicked()
        {
            if (_cachedExecutor != null)
            {
                _cachedExecutor.ServerRpc_FillHealth();
                return;
            }

            if (!CanExecuteLocally())
            {
                SetStatus("서버 테스트 실행자 연결 대기 중입니다.", false);
                return;
            }

            bool success = GamePlayTestRuntimeCommands.TryFillHealth(_cachedCombat, out string message);
            SetStatus(message, success);
        }

        private void OnFillAmmoButtonClicked()
        {
            if (_cachedExecutor != null)
            {
                _cachedExecutor.ServerRpc_FillAmmo();
                return;
            }

            if (!CanExecuteLocally())
            {
                SetStatus("서버 테스트 실행자 연결 대기 중입니다.", false);
                return;
            }

            bool success = GamePlayTestRuntimeCommands.TryFillAmmo(_cachedWeapon, out string message);
            SetStatus(message, success);
        }

        private void OnInfiniteHealthToggleChanged(bool isOn)
        {
            if (_cachedExecutor != null)
            {
                _cachedExecutor.ServerRpc_SetInfiniteHealth(isOn);
                return;
            }

            if (!CanExecuteLocally())
            {
                SetStatus("서버 테스트 실행자 연결 대기 중입니다.", false);
                _infiniteHealthToggle?.SetIsOnWithoutNotify(_cachedCombat != null && _cachedCombat.IsInfiniteHealthEnabled);
                return;
            }

            bool success = GamePlayTestRuntimeCommands.TrySetInfiniteHealth(_cachedCombat, isOn, out string message);
            SetStatus(message, success);

            if (!success && _infiniteHealthToggle != null && _cachedCombat != null)
            {
                _infiniteHealthToggle.SetIsOnWithoutNotify(_cachedCombat.IsInfiniteHealthEnabled);
            }
        }

        private void OnInfiniteAmmoToggleChanged(bool isOn)
        {
            if (_cachedExecutor != null)
            {
                _cachedExecutor.ServerRpc_SetInfiniteAmmo(isOn);
                return;
            }

            if (!CanExecuteLocally())
            {
                SetStatus("서버 테스트 실행자 연결 대기 중입니다.", false);
                _infiniteAmmoToggle?.SetIsOnWithoutNotify(_cachedWeapon != null && _cachedWeapon.IsInfiniteAmmoEnabled);
                return;
            }

            bool success = GamePlayTestRuntimeCommands.TrySetInfiniteAmmo(_cachedWeapon, isOn, out string message);
            SetStatus(message, success);

            if (!success && _infiniteAmmoToggle != null && _cachedWeapon != null)
            {
                _infiniteAmmoToggle.SetIsOnWithoutNotify(_cachedWeapon.IsInfiniteAmmoEnabled);
            }
        }

        private void ToggleCollapsed()
        {
            _isCollapsed = !_isCollapsed;

            if (_contentRoot != null)
            {
                _contentRoot.SetActive(!_isCollapsed);
            }

            SetButtonLabel(_collapseButton, _isCollapsed ? "펼치기" : "접기");
        }

        #endregion

        #region Refresh Logic

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            UnsubscribeFromExecutor();
            RefreshPlayerReferences(force: true);
            RefreshDataSources(force: true);
            UpdateControlState();
            UpdatePanelVisibility();
        }

        private void RefreshPlayerReferences(bool force = false)
        {
            if (_cachedExecutor == null)
            {
                GamePlayTestCommandExecutor executor =
                    FindFirstObjectByType<GamePlayTestCommandExecutor>();
                if (executor != null)
                {
                    _cachedExecutor = executor;
                    _cachedExecutor.OnCommandResult += OnExecutorCommandResult;
                }
            }

            if (!force &&
                IsValidNetworkBehaviour(_cachedCombat) &&
                _cachedInventory != null &&
                _cachedCardSystem != null &&
                _cachedWeapon != null)
            {
                return;
            }

            _cachedCombat = PlayerUtils.GetLocalPlayerCombat();
            _cachedInventory = null;
            _cachedCardSystem = null;
            _cachedWeapon = null;

            if (_cachedCombat == null)
            {
                return;
            }

            _cachedInventory = _cachedCombat.GetComponent<PlayerInventory>();
            _cachedCardSystem = _cachedCombat.GetComponent<PlayerCardSystem>();
            _cachedWeapon = _cachedCombat.GetComponent<NetworkedWeapon>();
        }

        private void RefreshDataSources(bool force)
        {
            List<CardData> nextCards = GamePlayTestRuntimeCommands.GetAvailableCards();
            if (force || !AreCardListsEqual(_availableCards, nextCards))
            {
                UpdateCardOptions(nextCards);
            }

            List<ItemData> nextItems = GamePlayTestRuntimeCommands.GetAvailableSpawnableItems();
            if (force || !AreItemListsEqual(_availableItems, nextItems))
            {
                UpdateItemOptions(nextItems);
            }

            List<ItemTier> nextItemTiers = GamePlayTestRuntimeCommands.GetAvailableItemTiers(GetSelectedItem());
            if (force || !AreItemTierListsEqual(_availableItemTiers, nextItemTiers))
            {
                UpdateItemTierOptions(nextItemTiers);
            }
        }

        private void UpdateCardOptions(List<CardData> nextCards)
        {
            string selectedCardId = GetSelectedCard()?.CardID;

            _availableCards.Clear();
            _availableCards.AddRange(nextCards);

            _cardDropdown.ClearOptions();

            if (_availableCards.Count == 0)
            {
                _cardDropdown.options = new List<TMP_Dropdown.OptionData>
                {
                    new TMP_Dropdown.OptionData("사용 가능한 카드가 없습니다.")
                };
                _cardDropdown.interactable = false;
                _cardDropdown.RefreshShownValue();
                return;
            }

            _cardDropdown.interactable = true;
            _cardDropdown.options = _availableCards
                .Select(card => new TMP_Dropdown.OptionData($"{card.CardName} | {card.CardID}"))
                .ToList();

            int selectedIndex = Mathf.Max(0, _availableCards.FindIndex(card => card.CardID == selectedCardId));
            _cardDropdown.value = selectedIndex;
            _cardDropdown.RefreshShownValue();
        }

        private void UpdateItemOptions(List<ItemData> nextItems)
        {
            string selectedItemId = GetSelectedItem()?.ItemID;

            _availableItems.Clear();
            _availableItems.AddRange(nextItems);

            _itemDropdown.ClearOptions();

            if (_availableItems.Count == 0)
            {
                _itemDropdown.options = new List<TMP_Dropdown.OptionData>
                {
                    new TMP_Dropdown.OptionData("사용 가능한 아이템이 없습니다.")
                };
                _itemDropdown.interactable = false;
                _itemDropdown.RefreshShownValue();
                return;
            }

            _itemDropdown.interactable = true;
            _itemDropdown.options = _availableItems
                .Select(item => new TMP_Dropdown.OptionData($"{GetItemTypeLabel(item.ItemType)} {item.ItemName} | {item.ItemID}"))
                .ToList();

            int selectedIndex = Mathf.Max(0, _availableItems.FindIndex(item => item.ItemID == selectedItemId));
            _itemDropdown.value = selectedIndex;
            _itemDropdown.RefreshShownValue();
        }

        private void UpdateItemTierOptions(List<ItemTier> nextItemTiers)
        {
            ItemTier selectedTier = GetSelectedItemTier();

            _availableItemTiers.Clear();
            _availableItemTiers.AddRange(nextItemTiers);

            _itemTierDropdown.ClearOptions();

            if (_availableItemTiers.Count == 0)
            {
                _itemTierDropdown.options = new List<TMP_Dropdown.OptionData>
                {
                    new TMP_Dropdown.OptionData("사용 가능한 티어가 없습니다.")
                };
                _itemTierDropdown.interactable = false;
                _itemTierDropdown.RefreshShownValue();
                return;
            }

            _itemTierDropdown.interactable = true;
            _itemTierDropdown.options = _availableItemTiers
                .Select(tier => new TMP_Dropdown.OptionData(GetItemTierLabel(tier)))
                .ToList();

            int selectedIndex = Mathf.Max(0, _availableItemTiers.FindIndex(tier => tier == selectedTier));
            _itemTierDropdown.value = selectedIndex;
            _itemTierDropdown.RefreshShownValue();
        }

        private void UpdateControlState()
        {
            bool hasCommandPath = _cachedExecutor != null || CanExecuteLocally();
            bool canUsePlayerActions = _cachedCombat != null && hasCommandPath;

            _grantCardButton.interactable = _availableCards.Count > 0 && _cachedCardSystem != null && hasCommandPath;
            _spawnItemButton.interactable = _availableItems.Count > 0 && _cachedInventory != null && hasCommandPath;
            _itemTierDropdown.interactable = _availableItemTiers.Count > 0;
            _fillHealthButton.interactable = canUsePlayerActions;
            _fillAmmoButton.interactable = _cachedWeapon != null && hasCommandPath;
            _infiniteHealthToggle.interactable = canUsePlayerActions;
            _infiniteAmmoToggle.interactable = _cachedWeapon != null && hasCommandPath;

            _infiniteHealthToggle.SetIsOnWithoutNotify(_cachedCombat != null && _cachedCombat.IsInfiniteHealthEnabled);
            _infiniteAmmoToggle.SetIsOnWithoutNotify(_cachedWeapon != null && _cachedWeapon.IsInfiniteAmmoEnabled);
        }

        #endregion

        #region Helpers

        private void OnExecutorCommandResult(string message, bool success)
        {
            SetStatus(message, success);
            UpdateControlState();
        }

        private void UnsubscribeFromExecutor()
        {
            if (_cachedExecutor != null)
            {
                _cachedExecutor.OnCommandResult -= OnExecutorCommandResult;
                _cachedExecutor = null;
            }
        }

        private void HandleToggleInput()
        {
            if (Keyboard.current != null && Keyboard.current.f10Key.wasPressedThisFrame)
            {
                _isVisible = !_isVisible;
                UpdatePanelVisibility();
            }
        }

        private void UpdatePanelVisibility()
        {
            bool shouldShow = _isVisible && IsSupportedScene(SceneManager.GetActiveScene().name);
            if (_panelRoot.activeSelf != shouldShow)
            {
                _panelRoot.SetActive(shouldShow);
            }
        }

        private static bool IsSupportedScene(string sceneName)
        {
            return sceneName == GAMEPLAY_TEST_SCENE_NAME || sceneName == GAMEPLAY_SCENE_NAME;
        }

        private CardData GetSelectedCard()
        {
            if (_availableCards.Count == 0)
            {
                return null;
            }

            int index = Mathf.Clamp(_cardDropdown.value, 0, _availableCards.Count - 1);
            return _availableCards[index];
        }

        private ItemData GetSelectedItem()
        {
            if (_availableItems.Count == 0)
            {
                return null;
            }

            int index = Mathf.Clamp(_itemDropdown.value, 0, _availableItems.Count - 1);
            return _availableItems[index];
        }

        private ItemTier GetSelectedItemTier()
        {
            if (_availableItemTiers.Count == 0)
            {
                return ItemTier.Normal;
            }

            int index = Mathf.Clamp(_itemTierDropdown.value, 0, _availableItemTiers.Count - 1);
            return _availableItemTiers[index];
        }

        private void SetStatus(string message, bool isSuccess = true)
        {
            _statusText.color = isSuccess
                ? new Color(0.65f, 1f, 0.72f)
                : new Color(1f, 0.72f, 0.72f);
            _statusText.text = message;
        }

        private static void SetButtonLabel(Button button, string label)
        {
            if (button == null)
            {
                return;
            }

            TextMeshProUGUI text = button.GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null)
            {
                text.text = label;
            }
        }

        private static bool IsValidNetworkBehaviour(FishNet.Object.NetworkBehaviour behaviour)
        {
            return behaviour != null &&
                   behaviour.NetworkObject != null &&
                   behaviour.NetworkObject.IsSpawned;
        }

        private bool CanExecuteLocally()
        {
            return _cachedCombat != null && _cachedCombat.IsServerInitialized;
        }

        private static bool AreCardListsEqual(List<CardData> left, List<CardData> right)
        {
            if (left.Count != right.Count)
            {
                return false;
            }

            for (int i = 0; i < left.Count; i++)
            {
                if (left[i] == null || right[i] == null || left[i].CardID != right[i].CardID)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool AreItemListsEqual(List<ItemData> left, List<ItemData> right)
        {
            if (left.Count != right.Count)
            {
                return false;
            }

            for (int i = 0; i < left.Count; i++)
            {
                if (left[i] == null || right[i] == null || left[i].ItemID != right[i].ItemID)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool AreItemTierListsEqual(List<ItemTier> left, List<ItemTier> right)
        {
            if (left.Count != right.Count)
            {
                return false;
            }

            for (int i = 0; i < left.Count; i++)
            {
                if (left[i] != right[i])
                {
                    return false;
                }
            }

            return true;
        }

        private static string GetItemTypeLabel(ItemType itemType)
        {
            return itemType switch
            {
                ItemType.Weapon => "[무기]",
                ItemType.Armor => "[방어구]",
                ItemType.Passive => "[패시브]",
                ItemType.Utility => "[유틸]",
                ItemType.Usable => "[사용]",
                _ => "[기타]"
            };
        }

        private static string GetItemTierLabel(ItemTier itemTier)
        {
            return itemTier switch
            {
                ItemTier.Normal => "일반",
                ItemTier.Rare => "레어",
                ItemTier.Epic => "에픽",
                ItemTier.Unique => "유니크",
                ItemTier.Legendary => "레전더리",
                _ => itemTier.ToString()
            };
        }

        #endregion
    }
}
