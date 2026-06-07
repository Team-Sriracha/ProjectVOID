using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

/// <summary>
/// Canvas에 배치해 전역 게임 알림을 표시하고, 알림 문구 프리셋을 관리합니다.
/// </summary>
public sealed class GameGlobalNotificationUI : MonoBehaviour
{
    #region Constants

    private const float DEFAULT_DURATION_SECONDS = 3.5f;

    #endregion

    #region Static Fields

    private static GameGlobalNotificationUI _instance;
    private static bool _hasWarnedMissingInstance;

    #endregion

    #region Serialized Fields

    [Header("Root")]
    [Tooltip("Notification panel root. If empty, this GameObject is used.")]
    [SerializeField] private GameObject _root;

    [Tooltip("CanvasGroup used to show or hide notifications. If empty, it is resolved automatically.")]
    [SerializeField] private CanvasGroup _canvasGroup;

    [Header("Text")]
    [SerializeField] private TextMeshProUGUI _titleText;
    [SerializeField] private TextMeshProUGUI _messageText;

    [Header("Button")]
    [SerializeField] private Button _actionButton;
    [SerializeField] private TextMeshProUGUI _actionButtonText;

    [Header("Panel")]
    [Tooltip("Optional notification panel image. This script keeps its Inspector color unchanged.")]
    [SerializeField] private Image _backgroundImage;

    [Header("Text Colors")]
    [FormerlySerializedAs("_infoColor")]
    [SerializeField] private Color _infoTextColor = new Color(0.35f, 0.7f, 1f, 1f);

    [FormerlySerializedAs("_warningColor")]
    [SerializeField] private Color _warningTextColor = new Color(1f, 0.78f, 0.25f, 1f);

    [FormerlySerializedAs("_dangerColor")]
    [SerializeField] private Color _dangerTextColor = new Color(1f, 0.35f, 0.32f, 1f);

    [FormerlySerializedAs("_successColor")]
    [SerializeField] private Color _successTextColor = new Color(0.35f, 0.95f, 0.55f, 1f);

    [Header("Notification Presets")]
    [Tooltip("Code calls notifications by Key. Edit title, message, button label, type, duration, and priority here.")]
    [SerializeField] private NotificationPreset[] _presets =
    {
        new NotificationPreset
        {
            Key = GameNotificationKeys.MapPhaseWarning,
            Title = "맵 제한 경고",
            Message = "곧 일부 구역이 제한됩니다. 안전 구역으로 이동하세요.",
            NotificationType = GameNotificationType.Warning,
            DurationSeconds = 5f,
            Priority = 90
        },
        new NotificationPreset
        {
            Key = GameNotificationKeys.MapRestricted,
            Title = "맵 제한 시작",
            Message = "제한구역이 확장되었습니다. 붉은 구역 밖으로 이동하세요.",
            NotificationType = GameNotificationType.Danger,
            DurationSeconds = 4f,
            Priority = 100
        },
        new NotificationPreset
        {
            Key = GameNotificationKeys.EscapeObjectiveActivated,
            Title = "중앙 탈출선",
            Message = "중앙 탈출선이 활성화되었습니다.",
            NotificationType = GameNotificationType.Info,
            DurationSeconds = 3.5f,
            Priority = 80
        },
        new NotificationPreset
        {
            Key = GameNotificationKeys.EscapeOvertimeStarted,
            Title = "오버타임",
            Message = "오버타임: 모든 구역이 산소 제한구역입니다. 터미널에서 탈출선을 활성화하세요.",
            NotificationType = GameNotificationType.Danger,
            DurationSeconds = 5f,
            Priority = 120
        },
        new NotificationPreset
        {
            Key = GameNotificationKeys.EscapeActivationStarted,
            Title = "탈출선 활성화",
            Message = "{0:F0}초 동안 점령구역 안에서 버티세요.",
            NotificationType = GameNotificationType.Success,
            DurationSeconds = 3f,
            Priority = 120
        },
        new NotificationPreset
        {
            Key = GameNotificationKeys.EscapeStatusActivatingSelf,
            Title = "중앙 탈출선",
            Message = "점령구역에서 탈출선 활성화 중 {0:F1}/{1:F1}초",
            NotificationType = GameNotificationType.Info,
            DurationSeconds = 3f,
            Priority = 100
        },
        new NotificationPreset
        {
            Key = GameNotificationKeys.EscapeStatusActivatingSelfContested,
            Title = "중앙 탈출선",
            Message = "점령구역에서 탈출선 활성화 중 {0:F1}/{1:F1}초\n방해 중: 적을 밀어내야 진행됩니다.",
            NotificationType = GameNotificationType.Warning,
            DurationSeconds = 3f,
            Priority = 100
        },
        new NotificationPreset
        {
            Key = GameNotificationKeys.EscapeStatusActivatingOther,
            Title = "중앙 탈출선",
            Message = "다른 플레이어가 탈출선 활성화 중 {0:F1}/{1:F1}초",
            NotificationType = GameNotificationType.Info,
            DurationSeconds = 3f,
            Priority = 100
        },
        new NotificationPreset
        {
            Key = GameNotificationKeys.EscapeStatusContestingOther,
            Title = "중앙 탈출선",
            Message = "방해 성공: 타이머 정지 {0:F1}/{1:F1}초",
            NotificationType = GameNotificationType.Warning,
            DurationSeconds = 3f,
            Priority = 100
        },
        new NotificationPreset
        {
            Key = GameNotificationKeys.EscapeStatusZoneContested,
            Title = "중앙 탈출선",
            Message = "점령구역에 다른 플레이어가 있습니다.\n혼자 남아야 터미널에서 활성화를 시작할 수 있습니다.",
            NotificationType = GameNotificationType.Warning,
            DurationSeconds = 3f,
            Priority = 100
        },
        new NotificationPreset
        {
            Key = GameNotificationKeys.EscapeStatusReady,
            Title = "중앙 탈출선",
            Message = "터미널에서 {0} 키로 탈출선 활성화 시작\n시작 후 {1:F0}초 동안 점령구역 안에서 버티세요.",
            ButtonLabel = "탈출선 활성화",
            NotificationType = GameNotificationType.Info,
            DurationSeconds = 3f,
            Priority = 100
        },
        new NotificationPreset
        {
            Key = GameNotificationKeys.EscapeStatusMoveToTerminal,
            Title = "중앙 탈출선",
            Message = "탈출선 터미널로 이동하세요.\n터미널에서 {0} 키를 눌러 활성화를 시작할 수 있습니다.",
            NotificationType = GameNotificationType.Info,
            DurationSeconds = 3f,
            Priority = 100
        },
        new NotificationPreset
        {
            Key = GameNotificationKeys.EscapeStatusMoveToZoneOvertime,
            Title = "중앙 탈출선",
            Message = "탈출선 점령구역과 터미널로 이동하세요.\n오버타임: 모든 구역에서 산소 데미지를 받습니다.",
            NotificationType = GameNotificationType.Danger,
            DurationSeconds = 3f,
            Priority = 100
        }
    };

    #endregion

    #region Private Fields

    private readonly Dictionary<string, NotificationEntry> _notifications = new(StringComparer.Ordinal);
    private readonly List<NotificationEntry> _drawBuffer = new();
    private string _currentKey = string.Empty;
    private Action _currentButtonAction;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Debug.LogWarning("[GameGlobalNotificationUI] Multiple global notification UI instances exist in the scene. The first registered instance will be used.", this);
        }
        else
        {
            _instance = this;
            _hasWarnedMissingInstance = false;
        }

        InitializeReferences();
        SetVisible(false);
    }

    private void Update()
    {
        PruneExpiredNotifications();
        RefreshCurrentNotification();
    }

    private void OnDestroy()
    {
        if (_actionButton != null)
        {
            _actionButton.onClick.RemoveListener(HandleActionButtonClicked);
        }

        if (_instance == this)
        {
            _instance = null;
        }
    }

    #endregion

    #region Public Static API

    /// <summary>
    /// 프리셋 키로 전역 알림을 표시합니다.
    /// </summary>
    /// <param name="presetKey">인스펙터에 등록된 알림 프리셋 키입니다.</param>
    public static void ShowPreset(string presetKey)
    {
        if (!TryGetInstance(out GameGlobalNotificationUI notificationUI))
        {
            return;
        }

        notificationUI.ShowPresetInternal(presetKey);
    }

    /// <summary>
    /// 프리셋 키와 포맷 인자로 일정 시간 뒤 자동으로 사라지는 전역 알림을 표시합니다.
    /// </summary>
    /// <param name="presetKey">인스펙터에 등록된 알림 프리셋 키입니다.</param>
    /// <param name="formatArgs">프리셋 Title/Message/ButtonLabel에 적용할 string.Format 인자입니다.</param>
    public static void ShowPresetTimed(string presetKey, params object[] formatArgs)
    {
        if (!TryGetInstance(out GameGlobalNotificationUI notificationUI))
        {
            return;
        }

        notificationUI.ShowPresetTimedInternal(presetKey, formatArgs);
    }

    /// <summary>
    /// 프리셋 키와 포맷 인자로 명시적으로 숨길 때까지 유지되는 전역 알림을 표시하거나 갱신합니다.
    /// </summary>
    /// <param name="notificationKey">같은 알림을 갱신하기 위한 고유 키입니다.</param>
    /// <param name="presetKey">인스펙터에 등록된 알림 프리셋 키입니다.</param>
    /// <param name="formatArgs">프리셋 Title/Message/ButtonLabel에 적용할 string.Format 인자입니다.</param>
    public static void ShowPresetPersistent(string notificationKey, string presetKey, params object[] formatArgs)
    {
        if (!TryGetInstance(out GameGlobalNotificationUI notificationUI))
        {
            return;
        }

        notificationUI.ShowPresetPersistentInternal(notificationKey, presetKey, null, formatArgs);
    }

    /// <summary>
    /// 프리셋 키와 포맷 인자로 명시적으로 숨길 때까지 유지되는 전역 알림을 표시하거나 갱신합니다.
    /// </summary>
    /// <param name="notificationKey">같은 알림을 갱신하기 위한 고유 키입니다.</param>
    /// <param name="presetKey">인스펙터에 등록된 알림 프리셋 키입니다.</param>
    /// <param name="buttonAction">선택 버튼 클릭 시 실행할 동작입니다.</param>
    /// <param name="formatArgs">프리셋 Title/Message/ButtonLabel에 적용할 string.Format 인자입니다.</param>
    public static void ShowPresetPersistent(string notificationKey, string presetKey, Action buttonAction, params object[] formatArgs)
    {
        if (!TryGetInstance(out GameGlobalNotificationUI notificationUI))
        {
            return;
        }

        notificationUI.ShowPresetPersistentInternal(notificationKey, presetKey, buttonAction, formatArgs);
    }

    /// <summary>
    /// 일정 시간 뒤 자동으로 사라지는 전역 알림을 표시합니다.
    /// </summary>
    /// <param name="key">같은 알림을 갱신하기 위한 고유 키입니다.</param>
    /// <param name="title">알림 제목입니다.</param>
    /// <param name="message">알림 본문입니다.</param>
    /// <param name="durationSeconds">표시 시간입니다.</param>
    /// <param name="notificationType">알림 종류입니다.</param>
    /// <param name="priority">동시에 여러 알림이 있을 때의 우선순위입니다.</param>
    public static void ShowTimed(
        string key,
        string title,
        string message,
        float durationSeconds = DEFAULT_DURATION_SECONDS,
        GameNotificationType notificationType = GameNotificationType.Info,
        int priority = 0)
    {
        if (!TryGetInstance(out GameGlobalNotificationUI notificationUI))
        {
            return;
        }

        notificationUI.ShowTimedInternal(key, title, message, durationSeconds, notificationType, priority);
    }

    /// <summary>
    /// 명시적으로 숨길 때까지 유지되는 전역 알림을 표시하거나 갱신합니다.
    /// </summary>
    /// <param name="key">같은 알림을 갱신하기 위한 고유 키입니다.</param>
    /// <param name="title">알림 제목입니다.</param>
    /// <param name="message">알림 본문입니다.</param>
    /// <param name="notificationType">알림 종류입니다.</param>
    /// <param name="priority">동시에 여러 알림이 있을 때의 우선순위입니다.</param>
    /// <param name="buttonLabel">선택 버튼 문구입니다. 비어 있으면 버튼을 표시하지 않습니다.</param>
    /// <param name="buttonAction">선택 버튼 클릭 시 실행할 동작입니다.</param>
    public static void ShowPersistent(
        string key,
        string title,
        string message,
        GameNotificationType notificationType = GameNotificationType.Info,
        int priority = 0,
        string buttonLabel = "",
        Action buttonAction = null)
    {
        if (!TryGetInstance(out GameGlobalNotificationUI notificationUI))
        {
            return;
        }

        notificationUI.ShowPersistentInternal(key, title, message, notificationType, priority, buttonLabel, buttonAction);
    }

    /// <summary>
    /// 지정한 키의 전역 알림을 숨깁니다.
    /// </summary>
    /// <param name="key">숨길 알림 키입니다.</param>
    public static void Hide(string key)
    {
        if (_instance == null)
        {
            return;
        }

        _instance.HideInternal(key);
    }

    /// <summary>
    /// 모든 전역 알림을 제거합니다.
    /// </summary>
    public static void ClearAll()
    {
        if (_instance == null)
        {
            return;
        }

        _instance.ClearInternal();
    }

    #endregion

    #region Initialization

    private void InitializeReferences()
    {
        if (_root == null)
        {
            _root = gameObject;
        }

        if (_canvasGroup == null)
        {
            _canvasGroup = GetComponent<CanvasGroup>();
        }

        if (_backgroundImage == null && _root != null)
        {
            _backgroundImage = _root.GetComponent<Image>();
        }

        if (_actionButton != null)
        {
            _actionButton.onClick.RemoveListener(HandleActionButtonClicked);
            _actionButton.onClick.AddListener(HandleActionButtonClicked);
        }
    }

    private static bool TryGetInstance(out GameGlobalNotificationUI notificationUI)
    {
        notificationUI = _instance;
        if (notificationUI != null)
        {
            return true;
        }

        if (!_hasWarnedMissingInstance)
        {
            _hasWarnedMissingInstance = true;
            Debug.LogWarning("[GameGlobalNotificationUI] GameGlobalNotificationUI is missing from the scene Canvas. Create a global notification object and add this script.");
        }

        return false;
    }

    #endregion

    #region Instance API

    private void ShowPresetInternal(string presetKey)
    {
        if (!TryGetPreset(presetKey, out NotificationPreset preset))
        {
            return;
        }

        ShowTimedInternal(
            preset.Key,
            FormatPresetText(preset.Title),
            FormatPresetText(preset.Message),
            preset.DurationSeconds,
            preset.NotificationType,
            preset.Priority);
    }

    private void ShowPresetTimedInternal(string presetKey, object[] formatArgs)
    {
        if (!TryGetPreset(presetKey, out NotificationPreset preset))
        {
            return;
        }

        ShowTimedInternal(
            preset.Key,
            FormatPresetText(preset.Title, formatArgs),
            FormatPresetText(preset.Message, formatArgs),
            preset.DurationSeconds,
            preset.NotificationType,
            preset.Priority);
    }

    private void ShowPresetPersistentInternal(string notificationKey, string presetKey, Action buttonAction, object[] formatArgs)
    {
        if (!TryGetPreset(presetKey, out NotificationPreset preset))
        {
            return;
        }

        string buttonLabel = buttonAction != null ? FormatPresetText(preset.ButtonLabel, formatArgs) : string.Empty;
        ShowPersistentInternal(
            notificationKey,
            FormatPresetText(preset.Title, formatArgs),
            FormatPresetText(preset.Message, formatArgs),
            preset.NotificationType,
            preset.Priority,
            buttonLabel,
            buttonAction);
    }

    private void ShowTimedInternal(
        string key,
        string title,
        string message,
        float durationSeconds = DEFAULT_DURATION_SECONDS,
        GameNotificationType notificationType = GameNotificationType.Info,
        int priority = 0)
    {
        float safeDuration = Mathf.Max(0.1f, durationSeconds);
        SetNotification(
            key,
            title,
            message,
            notificationType,
            priority,
            Time.unscaledTime + safeDuration,
            string.Empty,
            null);
    }

    private void ShowPersistentInternal(
        string key,
        string title,
        string message,
        GameNotificationType notificationType = GameNotificationType.Info,
        int priority = 0,
        string buttonLabel = "",
        Action buttonAction = null)
    {
        SetNotification(
            key,
            title,
            message,
            notificationType,
            priority,
            -1f,
            buttonLabel,
            buttonAction);
    }

    private void HideInternal(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        _notifications.Remove(key);
        if (string.Equals(_currentKey, key, StringComparison.Ordinal))
        {
            _currentKey = string.Empty;
            RefreshCurrentNotification();
        }
    }

    private void ClearInternal()
    {
        _notifications.Clear();
        _currentKey = string.Empty;
        _currentButtonAction = null;
        SetVisible(false);
    }

    private bool TryGetPreset(string presetKey, out NotificationPreset preset)
    {
        preset = null;
        if (string.IsNullOrWhiteSpace(presetKey) || _presets == null)
        {
            return false;
        }

        for (int i = 0; i < _presets.Length; i++)
        {
            NotificationPreset candidate = _presets[i];
            if (candidate != null && string.Equals(candidate.Key, presetKey, StringComparison.Ordinal))
            {
                preset = candidate;
                return true;
            }
        }

        Debug.LogWarning($"[GameGlobalNotificationUI] Notification preset not found. Key={presetKey}", this);
        return false;
    }

    private string FormatPresetText(string template, object[] formatArgs = null)
    {
        if (string.IsNullOrEmpty(template) || formatArgs == null || formatArgs.Length == 0)
        {
            return template ?? string.Empty;
        }

        try
        {
            return string.Format(template, formatArgs);
        }
        catch (FormatException exception)
        {
            Debug.LogWarning($"[GameGlobalNotificationUI] Invalid notification format. Template={template}, Error={exception.Message}", this);
            return template;
        }
    }

    #endregion

    #region Notification Management

    private void SetNotification(
        string key,
        string title,
        string message,
        GameNotificationType notificationType,
        int priority,
        float expiresAt,
        string buttonLabel,
        Action buttonAction)
    {
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        string safeKey = key.Trim();
        _notifications[safeKey] = new NotificationEntry
        {
            Key = safeKey,
            Title = title ?? string.Empty,
            Message = message.Trim(),
            NotificationType = notificationType,
            Priority = priority,
            ExpiresAt = expiresAt,
            ButtonLabel = buttonLabel ?? string.Empty,
            ButtonAction = buttonAction,
            UpdatedAt = Time.unscaledTime
        };

        RefreshCurrentNotification();
    }

    private void PruneExpiredNotifications()
    {
        if (_notifications.Count == 0)
        {
            return;
        }

        float now = Time.unscaledTime;
        _drawBuffer.Clear();

        foreach (NotificationEntry entry in _notifications.Values)
        {
            if (entry.ExpiresAt > 0f && now >= entry.ExpiresAt)
            {
                _drawBuffer.Add(entry);
            }
        }

        for (int i = 0; i < _drawBuffer.Count; i++)
        {
            _notifications.Remove(_drawBuffer[i].Key);
        }

        _drawBuffer.Clear();
    }

    private void RefreshCurrentNotification()
    {
        NotificationEntry entry = SelectCurrentNotification();
        if (entry == null)
        {
            _currentKey = string.Empty;
            _currentButtonAction = null;
            SetVisible(false);
            return;
        }

        _currentKey = entry.Key;
        _currentButtonAction = entry.ButtonAction;
        ApplyNotification(entry);
        SetVisible(true);
    }

    private NotificationEntry SelectCurrentNotification()
    {
        NotificationEntry selected = null;
        foreach (NotificationEntry entry in _notifications.Values)
        {
            if (selected == null || CompareNotificationEntries(entry, selected) < 0)
            {
                selected = entry;
            }
        }

        return selected;
    }

    private static int CompareNotificationEntries(NotificationEntry left, NotificationEntry right)
    {
        int priorityCompare = right.Priority.CompareTo(left.Priority);
        if (priorityCompare != 0)
        {
            return priorityCompare;
        }

        return right.UpdatedAt.CompareTo(left.UpdatedAt);
    }

    #endregion

    #region Display

    private void ApplyNotification(NotificationEntry entry)
    {
        Color textColor = ResolveNotificationTextColor(entry.NotificationType);

        if (_titleText != null)
        {
            _titleText.text = entry.Title;
            _titleText.color = textColor;
            _titleText.gameObject.SetActive(!string.IsNullOrWhiteSpace(entry.Title));
        }

        if (_messageText != null)
        {
            _messageText.text = entry.Message;
            _messageText.color = textColor;
        }

        bool hasButton = !string.IsNullOrWhiteSpace(entry.ButtonLabel) && entry.ButtonAction != null;
        if (_actionButton != null)
        {
            _actionButton.gameObject.SetActive(hasButton);
        }

        if (_actionButtonText != null)
        {
            _actionButtonText.text = hasButton ? entry.ButtonLabel : string.Empty;
            _actionButtonText.color = textColor;
        }
    }

    private void SetVisible(bool isVisible)
    {
        if (_root != null)
        {
            _root.SetActive(isVisible);
        }

        if (_canvasGroup == null)
        {
            return;
        }

        _canvasGroup.alpha = isVisible ? 1f : 0f;
        _canvasGroup.interactable = isVisible;
        _canvasGroup.blocksRaycasts = isVisible;
    }

    private Color ResolveNotificationTextColor(GameNotificationType notificationType)
    {
        return notificationType switch
        {
            GameNotificationType.Warning => _warningTextColor,
            GameNotificationType.Danger => _dangerTextColor,
            GameNotificationType.Success => _successTextColor,
            _ => _infoTextColor
        };
    }

    private void HandleActionButtonClicked()
    {
        _currentButtonAction?.Invoke();
    }

    #endregion

    #region Nested Types

    private sealed class NotificationEntry
    {
        public string Key;
        public string Title;
        public string Message;
        public GameNotificationType NotificationType;
        public int Priority;
        public float ExpiresAt;
        public string ButtonLabel;
        public Action ButtonAction;
        public float UpdatedAt;
    }

    [Serializable]
    private sealed class NotificationPreset
    {
        [Tooltip("Unique key used by code.")]
        public string Key;

        [Tooltip("Notification title.")]
        public string Title;

        [Tooltip("Notification body. You may use string.Format placeholders such as {0} or {1:F0}.")]
        [TextArea(2, 4)]
        public string Message;

        [Tooltip("Optional action button label.")]
        public string ButtonLabel;

        [Tooltip("Notification type.")]
        public GameNotificationType NotificationType = GameNotificationType.Info;

        [Tooltip("Display duration.")]
        [Min(0.1f)] public float DurationSeconds = DEFAULT_DURATION_SECONDS;

        [Tooltip("Priority when multiple notifications are active at the same time.")]
        public int Priority;
    }

    #endregion
}

/// <summary>
/// 전역 게임 알림의 표시 종류입니다.
/// </summary>
public enum GameNotificationType
{
    Info,
    Warning,
    Danger,
    Success
}

/// <summary>
/// 전역 게임 알림 프리셋 키 모음입니다.
/// </summary>
public static class GameNotificationKeys
{
    public const string MapPhaseWarning = "map_phase_warning";
    public const string MapRestricted = "map_restricted";
    public const string EscapeObjectiveStatus = "escape_objective_status";
    public const string EscapeObjectiveActivated = "escape_objective_activated";
    public const string EscapeOvertimeStarted = "escape_overtime_started";
    public const string EscapeActivationStarted = "escape_activation_started";
    public const string EscapeStatusActivatingSelf = "escape_status_activating_self";
    public const string EscapeStatusActivatingSelfContested = "escape_status_activating_self_contested";
    public const string EscapeStatusActivatingOther = "escape_status_activating_other";
    public const string EscapeStatusContestingOther = "escape_status_contesting_other";
    public const string EscapeStatusZoneContested = "escape_status_zone_contested";
    public const string EscapeStatusReady = "escape_status_ready";
    public const string EscapeStatusMoveToTerminal = "escape_status_move_to_terminal";
    public const string EscapeStatusMoveToZoneOvertime = "escape_status_move_to_zone_overtime";
}
