using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[AddComponentMenu("UI/Cursor Manager")]
public sealed class CursorManager : MonoBehaviour
{
    [Serializable]
    private sealed class SceneCursorOverride
    {
        [SerializeField] private string _sceneName;
        [SerializeField] private Texture2D _cursorTexture;
        [SerializeField] private Vector2 _hotSpot;

        public string SceneName => _sceneName;
        public Texture2D CursorTexture => _cursorTexture;
        public Vector2 HotSpot => _hotSpot;
    }

    private enum CursorKind
    {
        Default,
        Button
    }

    private static CursorManager _instance;

    [Header("Default Cursor")]
    [SerializeField] private Texture2D _defaultCursor;
    [SerializeField] private Vector2 _defaultHotSpot;

    [Header("Scene Default Cursor")]
    [SerializeField] private SceneCursorOverride[] _sceneCursorOverrides = Array.Empty<SceneCursorOverride>();

    [Header("Button Cursor")]
    [SerializeField] private Texture2D _buttonCursor;
    [SerializeField] private Vector2 _buttonHotSpot;

    [Header("Options")]
    [SerializeField] private CursorMode _cursorMode = CursorMode.Auto;
    [SerializeField] private bool _persistAcrossScenes = true;

    private readonly List<RaycastResult> _raycastResults = new List<RaycastResult>(16);

    private EventSystem _eventSystem;
    private PointerEventData _pointerEventData;
    private CursorKind? _appliedKind;
    private Texture2D _appliedTexture;
    private Vector2 _appliedHotSpot;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;

        if (_persistAcrossScenes)
        {
            DontDestroyOnLoad(gameObject);
        }
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
        RefreshCursor(force: true);
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
    }

    private void OnDestroy()
    {
        if (_instance == this)
        {
            _instance = null;
            Cursor.SetCursor(null, Vector2.zero, _cursorMode);
        }
    }

    private void Update()
    {
        RefreshCursor(force: false);
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        RefreshCursor(force: true);
    }

    private void RefreshCursor(bool force)
    {
        CursorKind kind = IsPointerOverInteractableButton() ? CursorKind.Button : CursorKind.Default;
        Texture2D texture;
        Vector2 hotSpot;

        if (kind == CursorKind.Button && _buttonCursor != null)
        {
            texture = _buttonCursor;
            hotSpot = _buttonHotSpot;
        }
        else
        {
            texture = GetCurrentDefaultCursor(out hotSpot);
        }

        if (!force && _appliedKind == kind && _appliedTexture == texture && _appliedHotSpot == hotSpot)
        {
            return;
        }

        _appliedKind = kind;
        _appliedTexture = texture;
        _appliedHotSpot = hotSpot;
        Cursor.SetCursor(texture, hotSpot, _cursorMode);
    }

    private Texture2D GetCurrentDefaultCursor(out Vector2 hotSpot)
    {
        string activeSceneName = SceneManager.GetActiveScene().name;

        for (int i = 0; i < _sceneCursorOverrides.Length; i++)
        {
            SceneCursorOverride sceneOverride = _sceneCursorOverrides[i];
            if (sceneOverride == null)
            {
                continue;
            }

            if (string.Equals(sceneOverride.SceneName, activeSceneName, StringComparison.Ordinal))
            {
                hotSpot = sceneOverride.HotSpot;
                return sceneOverride.CursorTexture != null ? sceneOverride.CursorTexture : _defaultCursor;
            }
        }

        hotSpot = _defaultHotSpot;
        return _defaultCursor;
    }

    private bool IsPointerOverInteractableButton()
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
        {
            return false;
        }

        if (_pointerEventData == null || _eventSystem != eventSystem)
        {
            _eventSystem = eventSystem;
            _pointerEventData = new PointerEventData(eventSystem);
        }

        if (!TryGetPointerPosition(out Vector2 pointerPosition))
        {
            return false;
        }

        _pointerEventData.Reset();
        _pointerEventData.position = pointerPosition;

        _raycastResults.Clear();
        eventSystem.RaycastAll(_pointerEventData, _raycastResults);

        for (int i = 0; i < _raycastResults.Count; i++)
        {
            Button button = _raycastResults[i].gameObject.GetComponentInParent<Button>();
            if (button != null && button.IsActive() && button.IsInteractable())
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryGetPointerPosition(out Vector2 position)
    {
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null)
        {
            position = Mouse.current.position.ReadValue();
            return true;
        }
#endif

#if ENABLE_LEGACY_INPUT_MANAGER
        position = Input.mousePosition;
        return true;
#else
        position = Vector2.zero;
        return false;
#endif
    }
}
