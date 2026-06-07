using TMPro;
using UnityEngine;

namespace ProjectVoid.Tutorial
{
    /// <summary>
    /// 튜토리얼 목표 위치를 플레이어가 따라갈 수 있도록 월드 경로선, 마커, 라벨로 안내합니다.
    /// </summary>
    public sealed class TutorialObjectiveGuide : MonoBehaviour
    {
        #region Constants

        private const float LINE_HEIGHT = 0.12f;
        private const float MARKER_HEIGHT_OFFSET = 0.04f;
        private const float LABEL_HEIGHT_OFFSET = 1.45f;
        private const float MIN_LINE_DISTANCE = 0.75f;

        #endregion

        #region Private Fields

        private Transform _playerTransform;
        private LineRenderer _lineRenderer;
        private Transform _markerTransform;
        private Transform _arrowTransform;
        private TextMeshPro _labelText;
        private Material _lineMaterial;
        private Material _markerMaterial;
        private Material _arrowMaterial;
        private Vector3 _targetPosition;
        private Vector3 _baseMarkerScale;
        private bool _isVisible;

        #endregion

        #region Static Methods

        /// <summary>
        /// 튜토리얼 목표 가이드 인스턴스를 생성합니다.
        /// </summary>
        public static TutorialObjectiveGuide Create()
        {
            GameObject go = new GameObject("TutorialObjectiveGuide");
            TutorialObjectiveGuide guide = go.AddComponent<TutorialObjectiveGuide>();
            guide.Initialize();
            return guide;
        }

        #endregion

        #region Unity Lifecycle

        private void Update()
        {
            if (!_isVisible)
            {
                return;
            }

            RefreshGuideVisuals();
        }

        private void OnDestroy()
        {
            DestroyMaterial(_lineMaterial);
            DestroyMaterial(_markerMaterial);
            DestroyMaterial(_arrowMaterial);
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// 플레이어 Transform을 설정합니다.
        /// </summary>
        public void SetPlayer(Transform playerTransform)
        {
            _playerTransform = playerTransform;
        }

        /// <summary>
        /// 지정 목표 위치를 안내합니다.
        /// </summary>
        public void Show(Vector3 targetPosition, string label, Color guideColor)
        {
            _targetPosition = targetPosition;
            _isVisible = true;

            SetColor(guideColor);
            SetVisualActive(true);

            if (_labelText != null)
            {
                _labelText.text = label ?? string.Empty;
            }

            RefreshGuideVisuals();
        }

        /// <summary>
        /// 목표 안내를 숨깁니다.
        /// </summary>
        public void Hide()
        {
            _isVisible = false;
            SetVisualActive(false);
        }

        #endregion

        #region Initialization

        private void Initialize()
        {
            _lineMaterial = CreateGuideMaterial(new Color(0.1f, 0.9f, 1f, 1f));
            _markerMaterial = CreateGuideMaterial(new Color(0.1f, 0.9f, 1f, 1f));
            _arrowMaterial = CreateGuideMaterial(new Color(1f, 0.95f, 0.2f, 1f));

            _lineRenderer = gameObject.AddComponent<LineRenderer>();
            _lineRenderer.useWorldSpace = true;
            _lineRenderer.positionCount = 2;
            _lineRenderer.startWidth = 0.12f;
            _lineRenderer.endWidth = 0.12f;
            _lineRenderer.numCapVertices = 4;
            _lineRenderer.material = _lineMaterial;

            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            marker.name = "GuideTargetMarker";
            marker.transform.SetParent(transform, false);
            _markerTransform = marker.transform;
            _baseMarkerScale = new Vector3(1.45f, 0.025f, 1.45f);
            _markerTransform.localScale = _baseMarkerScale;
            ApplyMaterial(marker, _markerMaterial);
            DisableCollider(marker);

            GameObject arrow = GameObject.CreatePrimitive(PrimitiveType.Cube);
            arrow.name = "GuideDirectionArrow";
            arrow.transform.SetParent(transform, false);
            _arrowTransform = arrow.transform;
            _arrowTransform.localScale = new Vector3(0.26f, 0.12f, 0.85f);
            ApplyMaterial(arrow, _arrowMaterial);
            DisableCollider(arrow);

            GameObject label = new GameObject("GuideLabel");
            label.transform.SetParent(transform, false);
            _labelText = label.AddComponent<TextMeshPro>();
            _labelText.alignment = TextAlignmentOptions.Center;
            _labelText.fontSize = 3.2f;
            _labelText.color = Color.white;
            _labelText.enableWordWrapping = false;
            _labelText.text = string.Empty;
            _labelText.transform.localScale = Vector3.one * 0.18f;

            Hide();
        }

        #endregion

        #region Visual Updates

        private void RefreshGuideVisuals()
        {
            Vector3 playerPosition = _playerTransform != null ? _playerTransform.position : transform.position;
            Vector3 lineStart = playerPosition + Vector3.up * LINE_HEIGHT;
            Vector3 lineEnd = _targetPosition + Vector3.up * LINE_HEIGHT;
            Vector3 flatDelta = lineEnd - lineStart;
            flatDelta.y = 0f;
            float distance = flatDelta.magnitude;
            bool showLine = distance >= MIN_LINE_DISTANCE;

            if (_lineRenderer != null)
            {
                _lineRenderer.enabled = showLine;
                if (showLine)
                {
                    _lineRenderer.SetPosition(0, lineStart);
                    _lineRenderer.SetPosition(1, lineEnd);
                }
            }

            if (_markerTransform != null)
            {
                float pulse = 1f + Mathf.Sin(Time.unscaledTime * 4.5f) * 0.08f;
                _markerTransform.position = _targetPosition + Vector3.up * MARKER_HEIGHT_OFFSET;
                _markerTransform.localScale = _baseMarkerScale * pulse;
            }

            if (_arrowTransform != null)
            {
                _arrowTransform.gameObject.SetActive(showLine);
                if (showLine)
                {
                    Vector3 direction = flatDelta.normalized;
                    _arrowTransform.position = Vector3.Lerp(lineStart, lineEnd, 0.62f) + Vector3.up * 0.08f;
                    _arrowTransform.rotation = Quaternion.LookRotation(direction, Vector3.up);
                }
            }

            if (_labelText != null)
            {
                _labelText.transform.position = _targetPosition + Vector3.up * LABEL_HEIGHT_OFFSET;
                Camera mainCamera = Camera.main;
                if (mainCamera != null)
                {
                    Vector3 lookDirection = _labelText.transform.position - mainCamera.transform.position;
                    if (lookDirection.sqrMagnitude > 0.001f)
                    {
                        _labelText.transform.rotation = Quaternion.LookRotation(lookDirection.normalized, Vector3.up);
                    }
                }
            }
        }

        private void SetVisualActive(bool isActive)
        {
            if (_lineRenderer != null)
            {
                _lineRenderer.enabled = isActive;
            }

            if (_markerTransform != null)
            {
                _markerTransform.gameObject.SetActive(isActive);
            }

            if (_arrowTransform != null)
            {
                _arrowTransform.gameObject.SetActive(isActive);
            }

            if (_labelText != null)
            {
                _labelText.gameObject.SetActive(isActive);
            }
        }

        private void SetColor(Color guideColor)
        {
            Color lineColor = new Color(guideColor.r, guideColor.g, guideColor.b, 1f);
            Color markerColor = new Color(guideColor.r, guideColor.g, guideColor.b, 1f);
            Color arrowColor = new Color(1f, 0.95f, 0.2f, 1f);

            if (_lineRenderer != null)
            {
                _lineRenderer.startColor = lineColor;
                _lineRenderer.endColor = lineColor;
            }

            SetMaterialColor(_lineMaterial, lineColor);
            SetMaterialColor(_markerMaterial, markerColor);
            SetMaterialColor(_arrowMaterial, arrowColor);
        }

        #endregion

        #region Helper Methods

        private static Material CreateGuideMaterial(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ??
                            Shader.Find("Sprites/Default") ??
                            Shader.Find("Unlit/Color");
            if (shader == null)
            {
                return null;
            }

            Material material = new Material(shader)
            {
                color = color
            };
            return material;
        }

        private static void ApplyMaterial(GameObject target, Material material)
        {
            if (target == null || material == null)
            {
                return;
            }

            Renderer renderer = target.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.material = material;
            }
        }

        private static void SetMaterialColor(Material material, Color color)
        {
            if (material != null)
            {
                material.color = color;
            }
        }

        private static void DisableCollider(GameObject target)
        {
            Collider collider = target != null ? target.GetComponent<Collider>() : null;
            if (collider != null)
            {
                collider.enabled = false;
            }
        }

        private static void DestroyMaterial(Material material)
        {
            if (material != null)
            {
                Destroy(material);
            }
        }

        #endregion
    }
}
