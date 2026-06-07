using UnityEngine;

namespace ProjectVoid.Map
{
    /// <summary>
    /// 스페셜방 출입문 패널의 시각 애니메이션, 충돌, FOV 차폐 상태를 관리합니다.
    /// </summary>
    [DisallowMultipleComponent]
    public class SpecialRoomDoorController : MonoBehaviour
    {
        #region Constants

        private const string LEFT_PANEL_NAME = "LeftPanel";
        private const string RIGHT_PANEL_NAME = "RightPanel";
        private const string BLOCKING_COLLIDER_NAME = "BlockingCollider";
        private const string DETECTION_TRIGGER_NAME = "DetectionTrigger";
        private const string WALL_LAYER_NAME = "Wall";
        private const string IGNORE_RAYCAST_LAYER_NAME = "Ignore Raycast";
        private const float POSITION_EPSILON = 0.01f;

        #endregion

        #region Serialized Fields

        [Header("닫힌 문 프리팹 참조")]
        [Tooltip("닫힌 문 프리팹 내부에 미리 배치한 왼쪽 패널입니다. 비워두면 LeftPanel 이름의 자식을 찾습니다.")]
        [SerializeField] private Transform _leftPanel;

        [Tooltip("닫힌 문 프리팹 내부에 미리 배치한 오른쪽 패널입니다. 비워두면 RightPanel 이름의 자식을 찾습니다.")]
        [SerializeField] private Transform _rightPanel;

        [Tooltip("닫힌 상태에서 통로를 막는 Collider입니다. 비워두면 BlockingCollider 이름의 자식을 찾고, 없으면 런타임 보조 Collider를 생성합니다.")]
        [SerializeField] private BoxCollider _blockingCollider;

        [Tooltip("플레이어 접근 감지 Trigger입니다. 비워두면 DetectionTrigger 이름의 자식을 찾고, 없으면 런타임 보조 Trigger를 생성합니다.")]
        [SerializeField] private BoxCollider _detectionTrigger;

        #endregion

        #region Properties

        /// <summary>
        /// 네트워크 상태 동기화에 사용하는 자동문 인덱스입니다.
        /// </summary>
        public int DoorIndex { get; private set; } = -1;

        /// <summary>
        /// 문이 배치된 방향입니다.
        /// </summary>
        public Direction Direction { get; private set; }

        /// <summary>
        /// 서버 상태 기준 목표 열림 여부입니다.
        /// </summary>
        public bool IsOpen => _targetOpen;

        /// <summary>
        /// 감지 박스 중심의 월드 좌표입니다.
        /// </summary>
        public Vector3 DetectionCenter => transform.TransformPoint(_detectionLocalCenter);

        /// <summary>
        /// 감지 박스 반지름입니다. 회전은 문 Transform 회전을 사용합니다.
        /// </summary>
        public Vector3 DetectionHalfExtents => GetWorldHalfExtents(_detectionHalfExtents, transform);

        /// <summary>
        /// 감지 박스 회전입니다.
        /// </summary>
        public Quaternion DetectionRotation => transform.rotation;

        #endregion

        #region Private Fields

        private Vector3 _leftClosedLocalPosition;
        private Vector3 _rightClosedLocalPosition;
        private Vector3 _leftOpenLocalPosition;
        private Vector3 _rightOpenLocalPosition;
        private Vector3 _detectionLocalCenter;
        private Vector3 _detectionHalfExtents;
        private float _animationSpeed = 9f;
        private bool _targetOpen;
        private bool _isInitialized;

        #endregion

        #region Unity Lifecycle

        private void Update()
        {
            if (!_isInitialized)
            {
                return;
            }

            UpdatePanelAnimation();
        }

        #endregion

        #region Initialization

        /// <summary>
        /// 자동문 런타임 오브젝트를 초기화합니다.
        /// </summary>
        public void Initialize(
            Direction direction,
            float openingWidth,
            float panelHeight,
            float panelThickness,
            float panelOpenOffset,
            float detectionWidth,
            float detectionDepth,
            float detectionHeight,
            float animationSpeed)
        {
            Direction = direction;
            _animationSpeed = Mathf.Max(0.1f, animationSpeed);

            float safeOpeningWidth = Mathf.Max(0.5f, openingWidth);
            float safePanelHeight = Mathf.Max(0.5f, panelHeight);
            float safePanelThickness = Mathf.Max(0.05f, panelThickness);
            float safePanelOpenOffset = Mathf.Max(0.1f, panelOpenOffset);

            ConfigureDoorPanels(safePanelOpenOffset);
            BuildBlockingCollider(safeOpeningWidth, safePanelHeight, safePanelThickness);
            ConfigureDetectionVolume(detectionWidth, detectionDepth, detectionHeight, safePanelHeight);

            _isInitialized = true;
            ApplyOpenState(false, true);
        }

        /// <summary>
        /// 자동문 인덱스를 설정합니다.
        /// </summary>
        public void AssignDoorIndex(int doorIndex)
        {
            DoorIndex = doorIndex;
            name = $"SpecialRoomDoor_{doorIndex}_{Direction}";
        }

        #endregion

        #region State Control

        /// <summary>
        /// 서버에서 동기화된 열림 상태를 적용합니다.
        /// </summary>
        public void ApplyOpenState(bool isOpen, bool immediate = false)
        {
            if (!_isInitialized)
            {
                _targetOpen = isOpen;
                return;
            }

            bool changed = _targetOpen != isOpen || immediate;
            _targetOpen = isOpen;

            // 열림 시작 시점에 충돌과 FOV 차폐를 먼저 해제해 플레이어 끼임을 방지합니다.
            if (_targetOpen)
            {
                SetBlockingColliderEnabled(false);
            }

            if (immediate)
            {
                SetPanelLocalPositions(
                    _targetOpen ? _leftOpenLocalPosition : _leftClosedLocalPosition,
                    _targetOpen ? _rightOpenLocalPosition : _rightClosedLocalPosition);

                SetBlockingColliderEnabled(!_targetOpen);
            }

            if (changed)
            {
                NotifyVisionObstaclesChanged();
            }
        }

        /// <summary>
        /// 감지 박스 안의 플레이어 Collider를 수집합니다.
        /// </summary>
        public int OverlapPlayerColliders(Collider[] results, LayerMask playerLayerMask)
        {
            if (results == null || results.Length == 0)
            {
                return 0;
            }

            Vector3 center = _detectionTrigger != null
                ? _detectionTrigger.transform.TransformPoint(_detectionTrigger.center)
                : DetectionCenter;
            Vector3 halfExtents = _detectionTrigger != null
                ? GetWorldHalfExtents(_detectionTrigger.size * 0.5f, _detectionTrigger.transform)
                : DetectionHalfExtents;
            Quaternion rotation = _detectionTrigger != null
                ? _detectionTrigger.transform.rotation
                : DetectionRotation;

            return Physics.OverlapBoxNonAlloc(
                center,
                halfExtents,
                results,
                rotation,
                playerLayerMask,
                QueryTriggerInteraction.Ignore);
        }

        #endregion

        #region Animation

        private void UpdatePanelAnimation()
        {
            if (_leftPanel == null || _rightPanel == null)
            {
                if (!_targetOpen)
                {
                    SetBlockingColliderEnabled(true);
                }
                return;
            }

            Vector3 leftTarget = _targetOpen ? _leftOpenLocalPosition : _leftClosedLocalPosition;
            Vector3 rightTarget = _targetOpen ? _rightOpenLocalPosition : _rightClosedLocalPosition;
            float step = _animationSpeed * Time.deltaTime;

            _leftPanel.localPosition = Vector3.MoveTowards(_leftPanel.localPosition, leftTarget, step);
            _rightPanel.localPosition = Vector3.MoveTowards(_rightPanel.localPosition, rightTarget, step);

            if (!_targetOpen && IsPanelAtClosedPosition())
            {
                SetBlockingColliderEnabled(true);
            }
        }

        private bool IsPanelAtClosedPosition()
        {
            if (_leftPanel == null || _rightPanel == null)
            {
                return true;
            }

            return (_leftPanel.localPosition - _leftClosedLocalPosition).sqrMagnitude <= POSITION_EPSILON * POSITION_EPSILON &&
                   (_rightPanel.localPosition - _rightClosedLocalPosition).sqrMagnitude <= POSITION_EPSILON * POSITION_EPSILON;
        }

        private void SetPanelLocalPositions(Vector3 leftLocalPosition, Vector3 rightLocalPosition)
        {
            if (_leftPanel != null)
            {
                _leftPanel.localPosition = leftLocalPosition;
            }

            if (_rightPanel != null)
            {
                _rightPanel.localPosition = rightLocalPosition;
            }
        }

        #endregion

        #region Object Building

        private void ConfigureDoorPanels(float panelOpenOffset)
        {
            _leftPanel = PreparePanel(_leftPanel, LEFT_PANEL_NAME);
            _rightPanel = PreparePanel(_rightPanel, RIGHT_PANEL_NAME);

            if (_leftPanel == null || _rightPanel == null)
            {
                _leftClosedLocalPosition = Vector3.zero;
                _rightClosedLocalPosition = Vector3.zero;
                _leftOpenLocalPosition = Vector3.left * panelOpenOffset;
                _rightOpenLocalPosition = Vector3.right * panelOpenOffset;
                return;
            }

            _leftClosedLocalPosition = _leftPanel.localPosition;
            _rightClosedLocalPosition = _rightPanel.localPosition;
            _leftOpenLocalPosition = _leftClosedLocalPosition + Vector3.left * panelOpenOffset;
            _rightOpenLocalPosition = _rightClosedLocalPosition + Vector3.right * panelOpenOffset;
        }

        private Transform PreparePanel(Transform existingPanel, string objectName)
        {
            Transform panel = existingPanel != null ? existingPanel : FindChildByName(transform, objectName);

            if (panel == null)
            {
                Debug.LogWarning($"[{nameof(SpecialRoomDoorController)}] {objectName} 패널 자식/참조가 없습니다. 스페셜방 닫힌 문 프리팹에 {LEFT_PANEL_NAME}/{RIGHT_PANEL_NAME} 자식을 넣거나 컨트롤러 참조를 지정하세요.");
                return null;
            }

            SetPanelCollidersEnabled(panel, false);
            return panel;
        }

        private void BuildBlockingCollider(float openingWidth, float panelHeight, float panelThickness)
        {
            _blockingCollider = _blockingCollider != null
                ? _blockingCollider
                : FindChildCollider<BoxCollider>(transform, BLOCKING_COLLIDER_NAME);

            if (_blockingCollider != null)
            {
                _blockingCollider.isTrigger = false;
                _blockingCollider.gameObject.layer = ResolveWallLayer();
                return;
            }

            GameObject blockingObject = new GameObject(BLOCKING_COLLIDER_NAME);
            blockingObject.transform.SetParent(transform, false);
            blockingObject.transform.localPosition = new Vector3(0f, panelHeight * 0.5f, 0f);
            blockingObject.transform.localRotation = Quaternion.identity;
            blockingObject.layer = ResolveWallLayer();

            _blockingCollider = blockingObject.AddComponent<BoxCollider>();
            _blockingCollider.isTrigger = false;
            _blockingCollider.size = new Vector3(openingWidth, panelHeight, panelThickness);
            _blockingCollider.center = Vector3.zero;
        }

        private void ConfigureDetectionVolume(float detectionWidth, float detectionDepth, float detectionHeight, float panelHeight)
        {
            float safeWidth = Mathf.Max(0.5f, detectionWidth);
            float safeDepth = Mathf.Max(0.5f, detectionDepth);
            float safeHeight = Mathf.Max(0.5f, detectionHeight);

            _detectionLocalCenter = new Vector3(0f, Mathf.Min(panelHeight, safeHeight) * 0.5f, 0f);
            _detectionHalfExtents = new Vector3(safeWidth * 0.5f, safeHeight * 0.5f, safeDepth * 0.5f);

            _detectionTrigger = _detectionTrigger != null
                ? _detectionTrigger
                : FindChildCollider<BoxCollider>(transform, DETECTION_TRIGGER_NAME);

            if (_detectionTrigger != null)
            {
                _detectionTrigger.isTrigger = true;
                _detectionTrigger.gameObject.layer = ResolveIgnoreRaycastLayer();
                _detectionLocalCenter = transform.InverseTransformPoint(_detectionTrigger.transform.TransformPoint(_detectionTrigger.center));
                return;
            }

            BuildDetectionTrigger(safeWidth, safeDepth, safeHeight);
        }

        private void BuildDetectionTrigger(float detectionWidth, float detectionDepth, float detectionHeight)
        {
            GameObject detectionObject = new GameObject(DETECTION_TRIGGER_NAME);
            detectionObject.transform.SetParent(transform, false);
            detectionObject.transform.localPosition = _detectionLocalCenter;
            detectionObject.transform.localRotation = Quaternion.identity;
            detectionObject.layer = ResolveIgnoreRaycastLayer();

            _detectionTrigger = detectionObject.AddComponent<BoxCollider>();
            _detectionTrigger.isTrigger = true;
            _detectionTrigger.size = new Vector3(detectionWidth, detectionHeight, detectionDepth);
            _detectionTrigger.center = Vector3.zero;
        }

        #endregion

        #region Helper Methods

        private void SetBlockingColliderEnabled(bool isEnabled)
        {
            if (_blockingCollider != null && _blockingCollider.enabled != isEnabled)
            {
                _blockingCollider.enabled = isEnabled;
                NotifyVisionObstaclesChanged();
            }
        }

        private static void NotifyVisionObstaclesChanged()
        {
            global::FOVController.RequestLocalFOVRebuild();
            global::VisionManager.EvaluateAllTargetsForClient(false);
            global::VisionSourceRegistry.MarkDirty();
        }

        private static int ResolveWallLayer()
        {
            int wallLayer = LayerMask.NameToLayer(WALL_LAYER_NAME);
            return wallLayer >= 0 ? wallLayer : 0;
        }

        private static int ResolveIgnoreRaycastLayer()
        {
            int ignoreRaycastLayer = LayerMask.NameToLayer(IGNORE_RAYCAST_LAYER_NAME);
            return ignoreRaycastLayer >= 0 ? ignoreRaycastLayer : 0;
        }

        private static Vector3 GetWorldHalfExtents(Vector3 localHalfExtents, Transform targetTransform)
        {
            if (targetTransform == null)
            {
                return localHalfExtents;
            }

            Vector3 scale = targetTransform.lossyScale;
            return new Vector3(
                Mathf.Abs(localHalfExtents.x * scale.x),
                Mathf.Abs(localHalfExtents.y * scale.y),
                Mathf.Abs(localHalfExtents.z * scale.z));
        }

        private static Transform FindChildByName(Transform root, string childName)
        {
            if (root == null)
            {
                return null;
            }

            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (child.name == childName)
                {
                    return child;
                }

                Transform found = FindChildByName(child, childName);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private static T FindChildCollider<T>(Transform root, string childName) where T : Collider
        {
            Transform child = FindChildByName(root, childName);
            return child != null ? child.GetComponent<T>() : null;
        }

        private static void SetPanelCollidersEnabled(Transform panelRoot, bool isEnabled)
        {
            if (panelRoot == null)
            {
                return;
            }

            Collider[] colliders = panelRoot.GetComponentsInChildren<Collider>(true);
            foreach (Collider panelCollider in colliders)
            {
                panelCollider.enabled = isEnabled;
            }
        }

        #endregion
    }
}
