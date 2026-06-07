#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// 청크 내부에서 오프스크린 인디케이터가 바라볼 정확한 목표 지점을 지정합니다.
/// </summary>
public class OffscreenIndicatorAnchor : MonoBehaviour
{
    #region Constants

    private const float DEFAULT_ESCAPE_CAPTURE_RADIUS = 7f;
    private const float DEFAULT_ESCAPE_TERMINAL_INTERACTION_RADIUS = 2f;
    private const float DEFAULT_ESCAPE_ACTIVATION_DURATION = 15f;
    private const float DEFAULT_ESCAPE_HEAL_PER_SECOND = 4f;
    private const float DEFAULT_ESCAPE_HEAL_INTERVAL = 1f;
    private const int GIZMO_CIRCLE_SEGMENTS = 72;
    private const float GIZMO_CENTER_SIZE = 0.35f;

    #endregion

    #region Serialized Fields

    [Header("Indicator Target")]
    [Tooltip("Target type represented by this offscreen indicator anchor.")]
    [SerializeField] private OffscreenIndicatorTargetType _targetType = OffscreenIndicatorTargetType.Special;

    [Header("Central Escape Settings")]
    [Tooltip("Actual escape capture radius when Target Type is Central. Both the Gizmo and server-side capture check use this value.")]
    [FormerlySerializedAs("_centralEscapeCaptureGizmoRadius")]
    [SerializeField] [Min(0.5f)] private float _escapeCaptureRadius = DEFAULT_ESCAPE_CAPTURE_RADIUS;

    [Tooltip("Required time to stay inside the capture zone after starting activation at the terminal.")]
    [SerializeField] [Min(1f)] private float _escapeActivationDuration = DEFAULT_ESCAPE_ACTIVATION_DURATION;

    [Tooltip("HP restored per second inside the capture zone while escape capture is in progress.")]
    [SerializeField] [Min(0f)] private float _escapeHealPerSecond = DEFAULT_ESCAPE_HEAL_PER_SECOND;

    [Tooltip("Interval at which capture zone healing is applied while escape capture is in progress.")]
    [SerializeField] [Min(0.05f)] private float _escapeHealInterval = DEFAULT_ESCAPE_HEAL_INTERVAL;

    [Header("Central Escape Capture VFX")]
    [Tooltip("VFX GameObjects enabled while escape capture is in progress.")]
    [SerializeField] private GameObject[] _escapeCaptureVfxObjects;

    [Tooltip("Disables capture VFX objects when this anchor starts.")]
    [SerializeField] private bool _disableEscapeCaptureVfxOnAwake = true;

    [Header("Central Escape Capture Gizmo")]
    [Tooltip("Shows the actual escape capture zone Gizmo when Target Type is Central.")]
    [SerializeField] private bool _showCentralEscapeCaptureGizmo = true;

    [Tooltip("Capture zone Gizmo color when this anchor is not selected.")]
    [SerializeField] private Color _centralEscapeCaptureGizmoColor = new Color(0.15f, 0.95f, 0.55f, 0.55f);

    [Tooltip("Capture zone Gizmo color when this anchor is selected.")]
    [SerializeField] private Color _selectedCentralEscapeCaptureGizmoColor = new Color(0.1f, 1f, 0.7f, 0.95f);

    [Header("Escape Terminal Settings")]
    [Tooltip("Actual terminal interaction radius when Target Type is EscapeTerminal. Both the Gizmo and server-side activation check use this value.")]
    [FormerlySerializedAs("_escapeTerminalInteractionGizmoRadius")]
    [SerializeField] [Min(0.25f)] private float _escapeTerminalInteractionRadius = DEFAULT_ESCAPE_TERMINAL_INTERACTION_RADIUS;

    [Header("Escape Terminal Interaction Gizmo")]
    [Tooltip("Shows the actual terminal interaction radius Gizmo when Target Type is EscapeTerminal.")]
    [SerializeField] private bool _showEscapeTerminalInteractionGizmo = true;

    [Tooltip("Terminal interaction Gizmo color when this anchor is not selected.")]
    [SerializeField] private Color _escapeTerminalInteractionGizmoColor = new Color(1f, 0.72f, 0.12f, 0.65f);

    [Tooltip("Terminal interaction Gizmo color when this anchor is selected.")]
    [SerializeField] private Color _selectedEscapeTerminalInteractionGizmoColor = new Color(1f, 0.9f, 0.2f, 0.95f);

    #endregion

    #region Properties

    /// <summary>
    /// 앵커가 나타내는 목표 종류를 반환합니다.
    /// </summary>
    public OffscreenIndicatorTargetType TargetType => _targetType;

    /// <summary>
    /// 인디케이터가 바라볼 월드 위치를 반환합니다.
    /// </summary>
    public Vector3 Position => transform.position;

    /// <summary>
    /// 중앙 탈출선 점령구역의 실제 반경을 반환합니다.
    /// </summary>
    public float EscapeCaptureRadius => Mathf.Max(0.5f, _escapeCaptureRadius);

    /// <summary>
    /// 탈출선 활성화 완료까지 필요한 시간을 반환합니다.
    /// </summary>
    public float EscapeActivationDuration => Mathf.Max(1f, _escapeActivationDuration);

    /// <summary>
    /// 점령구역에서 회복되는 초당 HP를 반환합니다.
    /// </summary>
    public float EscapeHealPerSecond => Mathf.Max(0f, _escapeHealPerSecond);

    /// <summary>
    /// 점령구역 회복 적용 주기를 반환합니다.
    /// </summary>
    public float EscapeHealInterval => Mathf.Max(0.05f, _escapeHealInterval);

    /// <summary>
    /// 중앙 탈출선 터미널 상호작용 반경을 반환합니다.
    /// </summary>
    public float EscapeTerminalInteractionRadius => Mathf.Max(0.25f, _escapeTerminalInteractionRadius);

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        if (_disableEscapeCaptureVfxOnAwake && _targetType == OffscreenIndicatorTargetType.Central)
        {
            SetEscapeCaptureVfxActive(false);
        }
    }

    private void OnDrawGizmos()
    {
        DrawCentralEscapeCaptureGizmo(false);
        DrawEscapeTerminalInteractionGizmo(false);
    }

    private void OnDrawGizmosSelected()
    {
        DrawCentralEscapeCaptureGizmo(true);
        DrawEscapeTerminalInteractionGizmo(true);
    }

    #endregion

    #region VFX Control

    /// <summary>
    /// 중앙 탈출선 점령 진행 중에 표시할 VFX 오브젝트 활성 상태를 설정합니다.
    /// </summary>
    /// <param name="isActive">VFX를 활성화할지 여부입니다.</param>
    public void SetEscapeCaptureVfxActive(bool isActive)
    {
        if (_escapeCaptureVfxObjects == null)
        {
            return;
        }

        for (int i = 0; i < _escapeCaptureVfxObjects.Length; i++)
        {
            GameObject vfxObject = _escapeCaptureVfxObjects[i];
            if (vfxObject != null && vfxObject.activeSelf != isActive)
            {
                vfxObject.SetActive(isActive);
            }
        }
    }

    #endregion

    #region Gizmo Drawing

    private void DrawCentralEscapeCaptureGizmo(bool isSelected)
    {
        if (!_showCentralEscapeCaptureGizmo || _targetType != OffscreenIndicatorTargetType.Central)
        {
            return;
        }

        Vector3 center = transform.position;
        float radius = EscapeCaptureRadius;
        Color previousColor = Gizmos.color;

        Gizmos.color = isSelected ? _selectedCentralEscapeCaptureGizmoColor : _centralEscapeCaptureGizmoColor;
        DrawFlatCircle(center, radius, GIZMO_CIRCLE_SEGMENTS);
        DrawCardinalLines(center, radius);
        Gizmos.DrawWireCube(center, Vector3.one * GIZMO_CENTER_SIZE);

        Gizmos.color = previousColor;

#if UNITY_EDITOR
        if (isSelected)
        {
            Handles.color = _selectedCentralEscapeCaptureGizmoColor;
            Handles.Label(center + Vector3.up * 0.75f, $"Escape Capture Radius {radius:F1}m");
        }
#endif
    }

    private void DrawEscapeTerminalInteractionGizmo(bool isSelected)
    {
        if (!_showEscapeTerminalInteractionGizmo || _targetType != OffscreenIndicatorTargetType.EscapeTerminal)
        {
            return;
        }

        Vector3 center = transform.position;
        float radius = EscapeTerminalInteractionRadius;
        Color previousColor = Gizmos.color;

        Gizmos.color = isSelected ? _selectedEscapeTerminalInteractionGizmoColor : _escapeTerminalInteractionGizmoColor;
        DrawFlatCircle(center, radius, GIZMO_CIRCLE_SEGMENTS);
        DrawCardinalLines(center, radius);
        Gizmos.DrawWireCube(center, Vector3.one * GIZMO_CENTER_SIZE);

        Gizmos.color = previousColor;

#if UNITY_EDITOR
        if (isSelected)
        {
            Handles.color = _selectedEscapeTerminalInteractionGizmoColor;
            Handles.Label(center + Vector3.up * 0.75f, $"Escape Terminal Radius {radius:F1}m");
        }
#endif
    }

    private static void DrawFlatCircle(Vector3 center, float radius, int segments)
    {
        int safeSegments = Mathf.Max(12, segments);
        Vector3 previousPoint = center + new Vector3(radius, 0f, 0f);

        for (int i = 1; i <= safeSegments; i++)
        {
            float angle = (Mathf.PI * 2f * i) / safeSegments;
            Vector3 nextPoint = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            Gizmos.DrawLine(previousPoint, nextPoint);
            previousPoint = nextPoint;
        }
    }

    private static void DrawCardinalLines(Vector3 center, float radius)
    {
        Gizmos.DrawLine(center + Vector3.left * radius, center + Vector3.right * radius);
        Gizmos.DrawLine(center + Vector3.back * radius, center + Vector3.forward * radius);
    }

    #endregion
}
