using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class VerticalCategorySelector : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private List<Button> categoryButtons = new List<Button>();
    [SerializeField] private RectTransform activeBar;

    [Header("Selection")]
    [SerializeField] private int defaultIndex = 0;
    [SerializeField] private bool setHeightToSelectedButton = true;

    [Header("Animation")]
    [SerializeField] private bool useAnimation = true;
    [SerializeField] private float animationDuration = 0.2f;
    [SerializeField] private Ease ease = Ease.OutQuad;

    [Header("Events")]
    public UnityEvent<int> onCategoryChanged;

    private Tween moveTween;
    private Tween sizeTween;
    private int currentIndex = -1;
    private bool isInitialized;
    private readonly List<UnityAction> buttonActions = new List<UnityAction>();

    public int CurrentIndex => currentIndex;

    private void Awake()
    {
        Initialize();
    }

    private void OnEnable()
    {
        Initialize();
    }

    private void OnDestroy()
    {
        RemoveBindings();
        KillTweens();
    }

    private void Initialize()
    {
        if (isInitialized)
        {
            return;
        }

        BindButtons();

        if (categoryButtons.Count > 0)
        {
            Select(Mathf.Clamp(defaultIndex, 0, categoryButtons.Count - 1), true);
        }

        isInitialized = true;
    }

    private void BindButtons()
    {
        buttonActions.Clear();

        for (int i = 0; i < categoryButtons.Count; i++)
        {
            Button button = categoryButtons[i];
            if (button == null)
            {
                buttonActions.Add(null);
                continue;
            }

            int index = i;
            UnityAction action = () => Select(index);
            button.onClick.AddListener(action);
            buttonActions.Add(action);
        }
    }

    private void RemoveBindings()
    {
        for (int i = 0; i < categoryButtons.Count; i++)
        {
            Button button = categoryButtons[i];
            if (button == null)
            {
                continue;
            }

            if (i < buttonActions.Count && buttonActions[i] != null)
            {
                button.onClick.RemoveListener(buttonActions[i]);
            }
        }

        buttonActions.Clear();

        isInitialized = false;
    }

    public void Select(int index)
    {
        Select(index, false);
    }

    public void Select(int index, bool immediate)
    {
        if (index < 0 || index >= categoryButtons.Count)
        {
            return;
        }

        currentIndex = index;
        MoveActiveBarTo(index, immediate || !useAnimation);
        onCategoryChanged?.Invoke(currentIndex);
    }

    public void RefreshCurrentSelection(bool immediate = true)
    {
        if (currentIndex < 0)
        {
            return;
        }

        MoveActiveBarTo(currentIndex, immediate || !useAnimation);
    }

    private void MoveActiveBarTo(int index, bool immediate)
    {
        if (activeBar == null)
        {
            Debug.LogWarning("Active bar reference is missing.", this);
            return;
        }

        if (index < 0 || index >= categoryButtons.Count)
        {
            return;
        }

        RectTransform target = categoryButtons[index] != null ? categoryButtons[index].GetComponent<RectTransform>() : null;
        RectTransform parent = activeBar.parent as RectTransform;
        if (target == null || parent == null)
        {
            return;
        }

        Vector3 targetWorldCenter = target.TransformPoint(target.rect.center);
        Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(null, targetWorldCenter);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screenPoint, null, out Vector2 targetAnchoredPos);

        Vector2 nextPosition = activeBar.anchoredPosition;
        nextPosition.y = targetAnchoredPos.y;

        float targetHeight = setHeightToSelectedButton ? target.rect.height : activeBar.sizeDelta.y;

        KillTweens();

        if (immediate)
        {
            activeBar.anchoredPosition = nextPosition;
            if (setHeightToSelectedButton)
            {
                Vector2 size = activeBar.sizeDelta;
                size.y = targetHeight;
                activeBar.sizeDelta = size;
            }

            return;
        }

        moveTween = activeBar.DOAnchorPos(nextPosition, animationDuration).SetEase(ease);

        if (setHeightToSelectedButton)
        {
            Vector2 targetSize = activeBar.sizeDelta;
            targetSize.y = targetHeight;
            sizeTween = activeBar.DOSizeDelta(targetSize, animationDuration).SetEase(ease);
        }
    }

    private void KillTweens()
    {
        moveTween?.Kill();
        sizeTween?.Kill();
    }
}
