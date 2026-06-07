using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.InputSystem;

/// <summary>
/// 인벤토리 슬롯 UI (드래그 앤 드롭 지원)
/// Why: 슬롯 Image 자체가 빈 슬롯, ItemIcon은 동적 생성
/// </summary>
public class ItemSlotUI : MonoBehaviour, IInputBlocker, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IDropHandler, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    #region Serialized Fields

    [SerializeField] private Image _slotBackground;
    [SerializeField] private Color _selectedFrameColor = new Color(1f, 0.86f, 0.12f, 1f);
    [SerializeField] private float _selectedFrameThickness = 5f;

    #endregion

    #region Private Fields

    private int _slotIndex;
    private ItemData _currentItem;
    private ItemTier _currentTier = ItemTier.Normal;
    private Canvas _canvas;
    private GameObject _itemIconObject;
    private Image _itemIconImage;
    private GameObject _tierImageObject;
    private Image _tierImage;
    private RectTransform _draggingIcon;
    private RectTransform _inventoryPanelRect;
    private CanvasGroup _canvasGroup;
    private bool _isDragging = false;
    private bool _wasCancelled = false; // 드래그가 취소되었는지 여부
    private Color _defaultSlotColor = Color.white;
    private GameObject _selectionFrameObject;
    private bool _isShowingItemDetail;
    private GameObject _chargeGaugeObject;
    private Image _chargeGaugeFillImage;

    #endregion

    #region Public Properties

    /// <summary>
    /// 슬롯에 아이템이 있는지 확인합니다.
    /// </summary>
    public bool HasItem => _currentItem != null;

    #endregion

    #region Unity Callbacks
    
    /// <summary>
    /// 매 프레임마다 드래그 중 우클릭을 감지합니다.
    /// OnDrag는 마우스가 움직일 때만 호출되므로, 제자리에서 우클릭해도 취소되도록 Update에서 체크합니다.
    /// </summary>
    private void Update()
    {
        // Why: 드래그 중 우클릭하면 드래그 취소하고 조준 모드 전환 (PC Only)
        // Input System 마우스 우클릭 감지
        if (_isDragging && Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)
        {
            CancelDrag();
        }
    }

    private void OnDisable()
    {
        CloseItemDetailIfShowing();
    }
    
    #endregion

    #region Initialization

    public void Initialize(int slotIndex, Canvas canvas)
    {
        _slotIndex = slotIndex;
        _canvas = GetComponentInParent<Canvas>() ?? canvas;
        if (_slotBackground != null)
        {
            _defaultSlotColor = _slotBackground.color;
        }

        // Why: CanvasGroup 초기화 (마우스 오버 효과용)
        _canvasGroup = GetComponent<CanvasGroup>();
        if (_canvasGroup == null)
        {
            _canvasGroup = gameObject.AddComponent<CanvasGroup>();
        }
        _canvasGroup.alpha = 0.8f;

        EnsureSelectionFrame();
        SetSelected(false);
        ClearSlot();
    }

    #endregion

    #region Item Management

    public void SetItem(ItemData itemData)
    {
        SetItem(itemData, ItemTier.Normal);
    }

    /// <summary>
    /// 등급 정보와 함께 아이템을 설정합니다.
    /// </summary>
    public void SetItem(ItemData itemData, ItemTier tier)
    {
        _currentItem = itemData;
        _currentTier = tier;

        if (itemData != null)
        {
            // Why: ItemIcon이 없으면 동적 생성
            if (_itemIconObject == null)
            {
                CreateItemIcon();
            }

            _itemIconImage.sprite = itemData.Icon;
            
            // Why: 드래그 중에는 아이콘을 숨긴 상태 유지
            if (!_isDragging)
            {
                _itemIconObject.SetActive(true);
            }
            
            // 등급 이미지 업데이트
            UpdateTierImage();
        }
        else
        {
            ClearSlot();
        }
    }

    public void ClearSlot()
    {
        _currentItem = null;
        _currentTier = ItemTier.Normal;

        if (_itemIconObject != null)
        {
            _itemIconObject.SetActive(false);
        }
        
        if (_tierImageObject != null)
        {
            _tierImageObject.SetActive(false);
        }

        SetChargeGauge(false, 0f);
    }

    /// <summary>
    /// 슬롯 선택 상태를 반영합니다.
    /// </summary>
    public void SetSelected(bool isSelected)
    {
        EnsureSelectionFrame();
        if (_selectionFrameObject != null)
        {
            _selectionFrameObject.transform.SetAsLastSibling();
        }

        if (_slotBackground != null)
        {
            _slotBackground.color = isSelected
                ? Color.Lerp(_defaultSlotColor, _selectedFrameColor, 0.35f)
                : _defaultSlotColor;
        }

        if (_selectionFrameObject != null)
        {
            _selectionFrameObject.SetActive(isSelected);
        }
    }

    /// <summary>
    /// 슬롯 아이콘 옆 잔량 게이지 표시 상태를 갱신합니다.
    /// </summary>
    /// <param name="isVisible">게이지 표시 여부입니다.</param>
    /// <param name="normalizedValue">0~1 사이 잔량 비율입니다.</param>
    public void SetChargeGauge(bool isVisible, float normalizedValue)
    {
        SetChargeGauge(isVisible, normalizedValue, Color.white);
    }

    /// <summary>
    /// 슬롯 아이콘 옆 잔량 게이지 표시 상태를 갱신합니다.
    /// </summary>
    /// <param name="isVisible">게이지 표시 여부입니다.</param>
    /// <param name="normalizedValue">0~1 사이 잔량 비율입니다.</param>
    /// <param name="fillColor">게이지 채움 색상입니다.</param>
    public void SetChargeGauge(bool isVisible, float normalizedValue, Color fillColor)
    {
        if (!isVisible)
        {
            if (_chargeGaugeObject != null)
            {
                _chargeGaugeObject.SetActive(false);
            }

            return;
        }

        EnsureChargeGauge();
        if (_chargeGaugeObject == null || _chargeGaugeFillImage == null)
        {
            return;
        }

        _chargeGaugeObject.SetActive(true);
        _chargeGaugeFillImage.color = fillColor;
        _chargeGaugeFillImage.fillAmount = Mathf.Clamp01(normalizedValue);
    }

    /// <summary>
    /// ItemIcon GameObject를 동적으로 생성합니다.
    /// </summary>
    private void CreateItemIcon()
    {
        _itemIconObject = new GameObject("ItemIcon");
        _itemIconObject.transform.SetParent(transform, false);

        _itemIconImage = _itemIconObject.AddComponent<Image>();
        _itemIconImage.raycastTarget = false; // Why: 드래그 이벤트는 슬롯이 받음

        RectTransform rt = _itemIconObject.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.sizeDelta = Vector2.zero;
        rt.anchoredPosition = Vector2.zero;
        
        // TierImage 오버레이 생성 (아이콘 뒤에 배경으로)
        _tierImageObject = new GameObject("TierImage");
        _tierImageObject.transform.SetParent(transform, false);
        _tierImageObject.transform.SetAsFirstSibling(); // 맨 뒤로 (아이콘 뒤에 배치)
        
        _tierImage = _tierImageObject.AddComponent<Image>();
        _tierImage.raycastTarget = false;
        
        RectTransform tierRt = _tierImageObject.GetComponent<RectTransform>();
        tierRt.anchorMin = Vector2.zero;
        tierRt.anchorMax = Vector2.one;
        tierRt.sizeDelta = Vector2.zero;
        tierRt.anchoredPosition = Vector2.zero;
        
        _tierImageObject.SetActive(false);
    }

    private void EnsureChargeGauge()
    {
        if (_chargeGaugeObject != null)
        {
            return;
        }

        _chargeGaugeObject = new GameObject("ChargeGauge", typeof(RectTransform));
        _chargeGaugeObject.transform.SetParent(transform, false);
        _chargeGaugeObject.transform.SetAsLastSibling();

        RectTransform gaugeRect = _chargeGaugeObject.GetComponent<RectTransform>();
        gaugeRect.anchorMin = new Vector2(1f, 0.15f);
        gaugeRect.anchorMax = new Vector2(1f, 0.85f);
        gaugeRect.pivot = new Vector2(0f, 0.5f);
        gaugeRect.sizeDelta = new Vector2(8f, 0f);
        gaugeRect.anchoredPosition = new Vector2(6f, 0f);

        Image backgroundImage = _chargeGaugeObject.AddComponent<Image>();
        backgroundImage.color = new Color(0f, 0f, 0f, 0.65f);
        backgroundImage.raycastTarget = false;

        GameObject fillObject = new GameObject("Fill", typeof(RectTransform));
        fillObject.transform.SetParent(_chargeGaugeObject.transform, false);

        _chargeGaugeFillImage = fillObject.AddComponent<Image>();
        _chargeGaugeFillImage.type = Image.Type.Filled;
        _chargeGaugeFillImage.fillMethod = Image.FillMethod.Vertical;
        _chargeGaugeFillImage.fillOrigin = (int)Image.OriginVertical.Bottom;
        _chargeGaugeFillImage.raycastTarget = false;

        RectTransform fillRect = fillObject.GetComponent<RectTransform>();
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.sizeDelta = Vector2.zero;
        fillRect.anchoredPosition = Vector2.zero;

        _chargeGaugeObject.SetActive(false);
    }

    /// <summary>
    /// 등급에 따라 TierImage를 업데이트합니다.
    /// </summary>
    private void UpdateTierImage()
    {
        if (_tierImageObject == null) return;
        
        var config = ItemTierConfig.Instance;
        if (config == null)
        {
            _tierImageObject.SetActive(false);
            return;
        }
        
        var settings = config.GetSettings(_currentTier);
        _tierImage.sprite = settings.TierOverlaySprite;
        _tierImage.color = settings.TierColor;
        
        // Why: 드래그 중에는 티어 이미지도 숨긴 상태 유지
        if (!_isDragging)
        {
            _tierImageObject.SetActive(settings.TierOverlaySprite != null);
        }
    }

    /// <summary>
    /// 아이콘과 등급 이미지 위에 보이는 선택 테두리를 생성합니다.
    /// </summary>
    private void EnsureSelectionFrame()
    {
        if (_selectionFrameObject != null)
        {
            return;
        }

        _selectionFrameObject = new GameObject("SelectionFrame", typeof(RectTransform));
        _selectionFrameObject.transform.SetParent(transform, false);
        _selectionFrameObject.transform.SetAsLastSibling();

        RectTransform frameRect = _selectionFrameObject.GetComponent<RectTransform>();
        frameRect.anchorMin = Vector2.zero;
        frameRect.anchorMax = Vector2.one;
        frameRect.sizeDelta = Vector2.zero;
        frameRect.anchoredPosition = Vector2.zero;

        CreateSelectionFrameEdge("Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -_selectedFrameThickness), Vector2.zero);
        CreateSelectionFrameEdge("Bottom", Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, _selectedFrameThickness));
        CreateSelectionFrameEdge("Left", Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(_selectedFrameThickness, 0f));
        CreateSelectionFrameEdge("Right", new Vector2(1f, 0f), Vector2.one, new Vector2(-_selectedFrameThickness, 0f), Vector2.zero);

        _selectionFrameObject.SetActive(false);
    }

    private void CreateSelectionFrameEdge(
        string edgeName,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 offsetMin,
        Vector2 offsetMax)
    {
        GameObject edgeObject = new GameObject(edgeName);
        edgeObject.transform.SetParent(_selectionFrameObject.transform, false);

        Image edgeImage = edgeObject.AddComponent<Image>();
        edgeImage.color = _selectedFrameColor;
        edgeImage.raycastTarget = false;

        RectTransform edgeRect = edgeObject.GetComponent<RectTransform>();
        edgeRect.anchorMin = anchorMin;
        edgeRect.anchorMax = anchorMax;
        edgeRect.offsetMin = offsetMin;
        edgeRect.offsetMax = offsetMax;
    }

    #endregion

    #region Drag & Drop

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (_currentItem == null) return;

        CloseItemDetailIfShowing();

        // Why: 슬롯이 실제로 속한 Canvas를 우선 사용해야 다중 Canvas/비활성 Canvas 구조에서도 위치가 어긋나지 않습니다.
        _canvas = ResolveSlotCanvas();
        if (_canvas == null)
        {
            Debug.LogError("[ItemSlotUI] Canvas를 찾을 수 없습니다! Initialize()를 호출하세요.");
            return;
        }

        _isDragging = true;
        _wasCancelled = false; // 취소 플래그 초기화

        // Why: 드래그 시작 시 플레이어 회전/발사 차단
        ItemPickupEntry.IsAnyItemDragging = true;

        // Why: 원본 아이콘 숨기기 (드래그 중에만 복제 아이콘 표시)
        if (_itemIconObject != null) _itemIconObject.SetActive(false);
        if (_tierImageObject != null) _tierImageObject.SetActive(false);

        // 드래그 아이콘 생성
        _draggingIcon = CreateDragIcon();
    }

    public void OnDrag(PointerEventData eventData)
    {
        CloseItemDetailIfShowing();

        if (_draggingIcon != null)
        {
            _draggingIcon.position = eventData.position;
        }
    }
    
    /// <summary>
    /// 드래그를 즉시 취소합니다.
    /// </summary>
    private void CancelDrag()
    {
        if (!_isDragging) return;

        CloseItemDetailIfShowing();
        
        _isDragging = false;
        _wasCancelled = true; // 취소로 표시하여 OnEndDrag에서 드롭 방지
        ItemPickupEntry.IsAnyItemDragging = false;
        
        // 드래그 아이콘 제거
        if (_draggingIcon != null)
        {
            Destroy(_draggingIcon.gameObject);
            _draggingIcon = null;
        }
        
        // 원본 아이콘 복원
        if (_itemIconObject != null) _itemIconObject.SetActive(true);
        if (_tierImageObject != null) UpdateTierImage();
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        CloseItemDetailIfShowing();
        _isDragging = false;

        // Why: 드래그 종료 시 플레이어 회전 허용
        ItemPickupEntry.IsAnyItemDragging = false;

        if (_draggingIcon != null)
        {
            Destroy(_draggingIcon.gameObject);
            _draggingIcon = null;
        }

        // Why: 원본 아이콘 다시 표시
        if (_itemIconObject != null && _currentItem != null) _itemIconObject.SetActive(true);
        UpdateTierImage(); // 등급 표시도 복원

        if (_currentItem == null) return;
        
        // Why: 취소된 드래그는 아이템을 드롭하지 않음
        if (_wasCancelled)
        {
            _wasCancelled = false;
            return;
        }

        // Why: 다른 슬롯에 드롭했으면 OnDrop에서 처리됨
        if (eventData.pointerEnter != null && eventData.pointerEnter.GetComponent<ItemSlotUI>() != null)
        {
            return; // 다른 슬롯 위에 놓음
        }

        // Why: InventoryPanel 영역을 찾아서 그 밖에 놓았는지 체크
        RectTransform inventoryRect = GetInventoryPanelRect();
        if (inventoryRect != null)
        {
            // Why: InventoryPanel 밖에 놓았으면 바닥에 드랍
            if (!RectTransformUtility.RectangleContainsScreenPoint(inventoryRect, eventData.position, _canvas.worldCamera))
            {
                RequestDropItem();
            }
        }
    }

    /// <summary>
    /// 다른 슬롯 또는 픽업 패널에서 드롭되었을 때 호출됩니다.
    /// </summary>
    public void OnDrop(PointerEventData eventData)
    {
        // Case 1: 픽업 패널에서 드래그한 경우
        ItemPickupEntry pickupEntry = eventData.pointerDrag?.GetComponent<ItemPickupEntry>();
        if (pickupEntry != null)
        {
            HandlePickupEntryDrop(pickupEntry);
            return;
        }

        // Case 2: 인벤토리 슬롯에서 드래그한 경우
        ItemSlotUI draggedSlot = eventData.pointerDrag?.GetComponent<ItemSlotUI>();
        if (draggedSlot == null || draggedSlot == this) return;

        // 공용 아이템 슬롯끼리만 교환 가능
        if (!PlayerInventory.IsSharedItemSlot(_slotIndex) || !PlayerInventory.IsSharedItemSlot(draggedSlot._slotIndex))
        {
            Debug.Log("[ItemSlotUI] 공용 아이템 슬롯끼리만 교환할 수 있습니다!");
            return;
        }

        // 로컬에서 UI만 교환
        ExchangeItems(draggedSlot);
    }

    /// <summary>
    /// 픽업 패널에서 드롭된 아이템을 처리합니다.
    /// </summary>
    private void HandlePickupEntryDrop(ItemPickupEntry pickupEntry)
    {
        NetworkedItem networkedItem = pickupEntry.GetNetworkedItem();
        if (networkedItem == null) return;

        ItemData itemData = networkedItem.GetItemData();
        if (itemData == null) return;

        PlayerInventory localInventory = PlayerUtils.GetLocalPlayerInventory();

        // Why: 아이템 타입과 슬롯이 맞는지 확인
        bool isValidSlot = localInventory != null &&
                           localInventory.NetworkObject != null &&
                           localInventory.NetworkObject.IsSpawned
            ? localInventory.CanPlaceItemInSlot(_slotIndex, itemData)
            : itemData.ItemType switch
            {
                ItemType.Weapon => _slotIndex == PlayerInventory.SlotWeapon,
                ItemType.Armor => _slotIndex == PlayerInventory.SlotArmor,
                ItemType.Passive => PlayerInventory.IsSharedItemSlot(_slotIndex),
                ItemType.Utility => PlayerInventory.IsSharedItemSlot(_slotIndex),
                ItemType.Usable => PlayerInventory.IsSharedItemSlot(_slotIndex),
                ItemType.Consumable => PlayerInventory.IsSharedItemSlot(_slotIndex),
                _ => false
            };

        if (!isValidSlot)
        {
            Debug.Log($"[ItemSlotUI] {itemData.ItemName}을(를) 슬롯 {_slotIndex}에 놓을 수 없습니다!");
            return;
        }

        // Why: 서버에 아이템 교체 요청
        if (localInventory != null)
        {
            localInventory.RPC_RequestSwapItem(_slotIndex, networkedItem.NetworkObject.ObjectId);
            Debug.Log($"[ItemSlotUI] {itemData.ItemName}을(를) 슬롯 {_slotIndex}에 교체 요청!");
        }
    }

    /// <summary>
    /// 다른 슬롯과 아이템을 교환합니다 (로컬 UI만).
    /// </summary>
    private void ExchangeItems(ItemSlotUI otherSlot)
    {
        ItemData tempItem = _currentItem;
        SetItem(otherSlot._currentItem);
        otherSlot.SetItem(tempItem);

        Debug.Log($"[ItemSlotUI] 슬롯 {_slotIndex}와 슬롯 {otherSlot._slotIndex}의 아이템을 교환했습니다!");
    }

    private RectTransform CreateDragIcon()
    {
        GameObject iconObj = new GameObject("DragIcon");
        Canvas targetCanvas = ResolveSlotCanvas();
        if (targetCanvas == null)
        {
            Debug.LogError("[ItemSlotUI] 드래그 아이콘을 생성할 Canvas를 찾을 수 없습니다.");
            return null;
        }

        iconObj.transform.SetParent(targetCanvas.transform, false);
        iconObj.transform.SetAsLastSibling();

        Image image = iconObj.AddComponent<Image>();
        image.sprite = _currentItem.Icon;
        image.color = Color.white;
        image.raycastTarget = false;

        RectTransform rt = iconObj.GetComponent<RectTransform>();
        // Why: 원래 슬롯의 크기를 그대로 사용
        RectTransform slotRect = GetComponent<RectTransform>();
        rt.sizeDelta = slotRect.rect.size;
        rt.localScale = Vector3.one;

        return rt;
    }

    private Canvas ResolveSlotCanvas()
    {
        Canvas slotCanvas = GetComponentInParent<Canvas>();
        if (slotCanvas != null)
        {
            _canvas = slotCanvas;
            return slotCanvas;
        }

        if (_canvas != null)
        {
            return _canvas;
        }

        _canvas = FindFirstObjectByType<Canvas>();
        return _canvas;
    }

    private void RequestDropItem()
    {
        PlayerInventory localInventory = PlayerUtils.GetLocalPlayerInventory();
        if (localInventory != null)
        {
            localInventory.RPC_RequestDropItem(_slotIndex);
        }
    }

    /// <summary>
    /// InventoryPanel의 RectTransform을 찾아 반환합니다.
    /// </summary>
    private RectTransform GetInventoryPanelRect()
    {
        if (_inventoryPanelRect != null) return _inventoryPanelRect;

        // Why: 슬롯의 부모 컨테이너를 찾기
        Transform current = transform;
        while (current != null)
        {
            if (current.name.Contains("Inventory") || current.name.Contains("Slot"))
            {
                _inventoryPanelRect = current.GetComponent<RectTransform>();
                if (_inventoryPanelRect != null) return _inventoryPanelRect;
            }
            current = current.parent;
        }

        return null;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (_currentItem == null)
        {
            UIManager.Instance?.CloseItemDetail();
            _isShowingItemDetail = false;
            return;
        }

        if (_isDragging)
        {
            return;
        }

        RectTransform slotRect = GetComponent<RectTransform>();
        UIManager.Instance?.ShowItemDetailAboveSlot(_currentItem, _currentTier, slotRect);
        _isShowingItemDetail = true;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        CloseItemDetailIfShowing();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (!PlayerInventory.IsSharedItemSlot(_slotIndex) || _currentItem is not UsableItemData)
        {
            return;
        }

        PlayerInputHandler inputHandler = PlayerUtils.GetLocalPlayerCombat()
            ?.GetComponent<PlayerInputHandler>();

        inputHandler?.TriggerUseItem(_slotIndex - PlayerInventory.SlotItemStart);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        // Why: 마우스 오버 시 더 진하게 표시 (alpha 1.0)
        if (_canvasGroup != null && !_isDragging)
        {
            _canvasGroup.alpha = 1.0f;
        }
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        CloseItemDetailIfShowing();

        // Why: 마우스가 벗어나면 원래 alpha로 복원
        if (_canvasGroup != null && !_isDragging)
        {
            _canvasGroup.alpha = 0.8f;
        }
    }

    public bool ShouldBlockInput() => HasItem;

    private void CloseItemDetailIfShowing()
    {
        if (!_isShowingItemDetail)
        {
            return;
        }

        UIManager.Instance?.CloseItemDetail();
        _isShowingItemDetail = false;
    }

    #endregion
}
