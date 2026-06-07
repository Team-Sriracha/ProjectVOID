using System.Collections.Generic;
using FishNet.Object;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 시야 시스템에 의해 전체 표시/숨김이 제어되는 렌더링 대상입니다.
/// 모든 셰이더에서 동작하도록 Renderer 활성화 상태를 제어합니다.
/// </summary>
[DisallowMultipleComponent]
public class VisionTarget : MonoBehaviour
{
    #region Serialized Fields

    [Header("렌더러 제어")]
    [SerializeField] private bool _controlRenderers = true;
    [SerializeField] private bool _controlShadows = true;
    [SerializeField] private bool _includeInactiveRenderers = true;
    [SerializeField] private bool _alwaysVisibleForOwner = true;

    [Header("자연스러운 전환")]
    [Tooltip("시야 밖으로 나간 뒤 실제로 숨기기 전 유지 시간입니다.")]
    [Min(0f)]
    [SerializeField] private float _hideGraceDuration = 0.18f;
    [Tooltip("관심 영역 밖으로 완전히 벗어나면 grace를 기다리지 않고 즉시 숨깁니다.")]
    [SerializeField] private bool _hideImmediatelyWhenFar = true;

    [Header("표시 페이드")]
    [Tooltip("대부분의 캐릭터/아이템 셰이더는 MaterialPropertyBlock으로 색을 제어하므로 기본값은 끕니다. 켜면 재질 색상 alpha를 직접 조정합니다.")]
    [SerializeField] private bool _enableRendererFade;
    [Min(0f)]
    [SerializeField] private float _fadeInDuration = 0.12f;
    [Min(0f)]
    [SerializeField] private float _fadeOutDuration = 0.16f;

    [Header("판정")]
    [SerializeField] private Collider _targetCollider;

    [Header("애니메이션 유지")]
    [Tooltip("시야 밖에서 렌더러가 꺼져도 Animator 시간이 멈추지 않게 합니다.")]
    [SerializeField] private bool _keepAnimatorsUpdatingWhenHidden = true;

    [Header("피격 실루엣")]
    [Tooltip("시야 밖 피격 시 실제 대상 모델 외곽선에 사용할 색상입니다.")]
    [SerializeField] private Color _hitRevealOutlineColor = new(1f, 0.05f, 0.02f, 1f);
    [Tooltip("실제 대상 모델 외곽선을 부풀릴 월드/오브젝트 공간 기준 폭입니다.")]
    [Min(0.001f)]
    [SerializeField] private float _hitRevealOutlineWidth = 0.065f;
    [Tooltip("조명/Bloom과 무관하게 외곽선 색을 더 밝게 그리는 배율입니다.")]
    [Min(0f)]
    [SerializeField] private float _hitRevealOutlineBrightness = 2.25f;
    [Tooltip("외곽선 바깥쪽 밝은 번짐 폭입니다. 0이면 선 자체만 밝아집니다.")]
    [Min(0f)]
    [SerializeField] private float _hitRevealBrightHaloWidth = 0.04f;
    [Tooltip("외곽선 바깥쪽 밝은 번짐 투명도입니다.")]
    [Range(0f, 1f)]
    [SerializeField] private float _hitRevealBrightHaloAlpha = 0.35f;

    #endregion

    #region Properties

    public Collider TargetCollider => _targetCollider;
    public VisionVisibilityState CurrentState { get; private set; } = VisionVisibilityState.FarHidden;
    public bool IsVisible => CurrentState == VisionVisibilityState.Visible;

    /// <summary>
    /// 외부 연출이 이 클라이언트에서 렌더링을 강제로 숨기는 중인지 반환합니다.
    /// </summary>
    public bool IsExternalRenderSuppressed => _externalRenderSuppressed;

    #endregion

    #region Private Fields

    private static readonly int s_baseColorPropertyId = Shader.PropertyToID("_BaseColor");
    private static readonly int s_colorPropertyId = Shader.PropertyToID("_Color");
    private static readonly int s_tintPropertyId = Shader.PropertyToID("_Tint");
    private static readonly int s_outlineColorPropertyId = Shader.PropertyToID("_OutlineColor");
    private static readonly int s_outlineWidthPropertyId = Shader.PropertyToID("_OutlineWidth");
    private static readonly int s_outlineBrightnessPropertyId = Shader.PropertyToID("_OutlineBrightness");
    private static readonly int s_brightHaloWidthPropertyId = Shader.PropertyToID("_BrightHaloWidth");
    private static readonly int s_brightHaloAlphaPropertyId = Shader.PropertyToID("_BrightHaloAlpha");
    private static Material s_hitRevealOutlineMaterial;
    private static Material s_hitRevealDepthMaskMaterial;

    private Renderer[] _renderers;
    private Animator[] _animators;
    private ShadowCastingMode[] _originalShadowCastingModes;
    private readonly List<Renderer> _rendererCache = new();
    private readonly List<HitRevealOutlineProxy> _hitRevealOutlineProxies = new();
    private readonly Dictionary<Renderer, ExternalAlphaRendererState> _externalAlphaStates = new();
    private readonly List<Renderer> _externalAlphaRenderersToRemove = new();
    private NetworkObject _networkObject;
    private MaterialPropertyBlock _propertyBlock;
    private float _hiddenCandidateSince = -1f;
    private float _currentVisibilityAlpha;
    private float _targetVisibilityAlpha;
    private float _fadeStartAlpha = 1f;
    private float _fadeStartTime = -1f;
    private float _fadeDuration;
    private float _externalRenderAlpha = 1f;
    private bool _externalRenderSuppressed;
    private bool _disableAfterFade;
    private float _hitRevealEndTime = -1f;
    private bool _isHitRevealActive;

    #endregion

    #region Nested Types

    private sealed class HitRevealOutlineProxy
    {
        public GameObject Root;
        public Renderer DepthRenderer;
        public Renderer OutlineRenderer;
    }

    private sealed class ExternalAlphaRendererState
    {
        public Material[] OriginalMaterials;
        public Material[] RuntimeMaterials;
    }

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        CacheComponents();

        ApplyImmediateVisibility(false);
    }

    private void OnEnable()
    {
        if (!Application.isPlaying) return;

        VisionManager.RegisterTarget(this);
    }

    private void OnDisable()
    {
        if (!Application.isPlaying) return;

        VisionManager.UnregisterTarget(this);
        SetHitRevealOutlineVisible(false);
        RestoreExternalRenderAlpha();
    }

    private void Update()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        UpdateHitReveal();

        if (_fadeStartTime >= 0f)
        {
            UpdateVisibilityFade();
        }
    }

    #endregion

    #region Public Methods

    /// <summary>
    /// 렌더러 캐시를 갱신합니다.
    /// </summary>
    public void RefreshRenderers()
    {
        CacheComponents();
    }

    /// <summary>
    /// 생성/활성화 직후 현재 시야 상태를 즉시 반영합니다.
    /// </summary>
    public void EvaluateVisibilityImmediately()
    {
        CacheComponents();

        if (_externalRenderSuppressed)
        {
            _hiddenCandidateSince = -1f;
            ApplyImmediateVisibility(false);
            return;
        }

        if (ShouldForceVisibleForOwner())
        {
            CurrentState = VisionVisibilityState.Visible;
            _hiddenCandidateSince = -1f;
            ApplyImmediateVisibility(true);
            return;
        }

        if (!VisionVisibilityQuery.HasVisibilityBasis())
        {
            CurrentState = VisionVisibilityState.FarHidden;
            _hiddenCandidateSince = -1f;
            ApplyImmediateVisibility(false);
            return;
        }

        VisionVisibilityState state = VisionVisibilityQuery.GetVisibilityState(this);
        CurrentState = state;
        _hiddenCandidateSince = -1f;

        if (state == VisionVisibilityState.Visible)
        {
            ApplyImmediateVisibility(true);
            return;
        }

        // 새로 스폰된 오브젝트는 warm hidden grace를 기다리면 한두 프레임 보일 수 있습니다.
        // 생성 직후에는 시야 밖 상태를 즉시 숨겨 스폰 플래시를 방지합니다.
        ApplyImmediateVisibility(false);
    }

    /// <summary>
    /// 인벤토리/연출 시스템처럼 시야보다 우선하는 숨김 상태를 설정합니다.
    /// </summary>
    public void SetExternalRenderSuppressed(bool isSuppressed)
    {
        if (_externalRenderSuppressed == isSuppressed)
        {
            return;
        }

        _externalRenderSuppressed = isSuppressed;
        if (_externalRenderSuppressed)
        {
            _hiddenCandidateSince = -1f;
            ApplyImmediateVisibility(false);
            return;
        }

        ApplyVisibilityState(VisionVisibilityQuery.GetVisibilityState(this));
    }

    /// <summary>
    /// 외부 연출이 렌더러 표시 상태와 별개로 로컬 전용 알파를 강제로 적용합니다.
    /// </summary>
    /// <param name="alpha">적용할 알파 값입니다. 1이면 원래 재질로 복구합니다.</param>
    public void SetExternalRenderAlpha(float alpha)
    {
        float clampedAlpha = Mathf.Clamp01(alpha);
        if (Mathf.Approximately(_externalRenderAlpha, clampedAlpha))
        {
            if (_externalRenderAlpha >= 0.999f)
            {
                RestoreExternalRenderAlpha();
                return;
            }

            CacheComponents();
            ApplyExternalRenderAlpha();
            return;
        }

        _externalRenderAlpha = clampedAlpha;
        if (_externalRenderAlpha >= 0.999f)
        {
            RestoreExternalRenderAlpha();
            return;
        }

        CacheComponents();
        ApplyExternalRenderAlpha();
    }

    /// <summary>
    /// 시야 밖에서 피격된 실제 대상 모델을 잠깐 실루엣으로 표시합니다.
    /// </summary>
    /// <param name="duration">표시 시간</param>
    public void RevealTemporarily(float duration)
    {
        if (_externalRenderSuppressed)
        {
            return;
        }

        CacheComponents();

        _hitRevealEndTime = Mathf.Max(_hitRevealEndTime, Time.unscaledTime + Mathf.Max(0.05f, duration));
        _isHitRevealActive = true;
        _hiddenCandidateSince = -1f;
        _fadeStartTime = -1f;
        _disableAfterFade = false;

        ApplyHitRevealVisibility();
    }

    /// <summary>
    /// 시야 상태를 적용합니다.
    /// </summary>
    public void ApplyVisibilityState(VisionVisibilityState state)
    {
        if (_externalRenderSuppressed)
        {
            CurrentState = state;
            _hiddenCandidateSince = -1f;
            ApplyImmediateVisibility(false);
            return;
        }

        if (ShouldForceVisibleForOwner())
        {
            CurrentState = VisionVisibilityState.Visible;
            _hiddenCandidateSince = -1f;
            ApplyImmediateVisibility(true);
            return;
        }

        CurrentState = state;

        if (IsHitRevealActive())
        {
            if (state == VisionVisibilityState.Visible)
            {
                EndHitReveal();
                _hiddenCandidateSince = -1f;
                StartVisibilityFade(true);
                return;
            }

            _hiddenCandidateSince = -1f;
            ApplyHitRevealVisibility();
            return;
        }

        if (state == VisionVisibilityState.Visible)
        {
            _hiddenCandidateSince = -1f;
            StartVisibilityFade(true);
            return;
        }

        SetShadowsVisible(false);

        if (state == VisionVisibilityState.FarHidden && _hideImmediatelyWhenFar)
        {
            _hiddenCandidateSince = -1f;
            StartVisibilityFade(false);
            return;
        }

        if (_hiddenCandidateSince < 0f)
        {
            _hiddenCandidateSince = Time.unscaledTime;
        }

        if (Time.unscaledTime - _hiddenCandidateSince >= _hideGraceDuration)
        {
            StartVisibilityFade(false);
        }
    }

    #endregion

    #region Helper Methods

    private void CacheComponents()
    {
        if (_targetCollider == null)
        {
            _targetCollider = GetComponentInChildren<Collider>(_includeInactiveRenderers);
        }

        Renderer[] previousRenderers = _renderers;
        ShadowCastingMode[] previousShadowCastingModes = _originalShadowCastingModes;

        _networkObject = GetComponentInParent<NetworkObject>();
        _animators = GetComponentsInChildren<Animator>(_includeInactiveRenderers);
        ApplyAnimatorVisibilityPolicy();

        Renderer[] foundRenderers = GetComponentsInChildren<Renderer>(_includeInactiveRenderers);
        _rendererCache.Clear();
        for (int i = 0; i < foundRenderers.Length; i++)
        {
            Renderer foundRenderer = foundRenderers[i];
            if (foundRenderer == null || foundRenderer.GetComponentInParent<HitRevealOutlineProxyMarker>() != null)
            {
                continue;
            }

            _rendererCache.Add(foundRenderer);
        }

        _renderers = _rendererCache.ToArray();
        _originalShadowCastingModes = new ShadowCastingMode[_renderers.Length];

        for (int i = 0; i < _renderers.Length; i++)
        {
            Renderer targetRenderer = _renderers[i];
            if (targetRenderer == null)
            {
                _originalShadowCastingModes[i] = ShadowCastingMode.On;
                continue;
            }

            int previousIndex = FindRendererIndex(previousRenderers, targetRenderer);
            _originalShadowCastingModes[i] = previousIndex >= 0 && previousShadowCastingModes != null && previousIndex < previousShadowCastingModes.Length
                ? previousShadowCastingModes[previousIndex]
                : targetRenderer.shadowCastingMode;
        }

        if (_enableRendererFade)
        {
            ApplyRendererAlpha(_currentVisibilityAlpha);
        }

        if (_externalRenderAlpha < 0.999f)
        {
            ApplyExternalRenderAlpha();
        }
    }

    private void ApplyAnimatorVisibilityPolicy()
    {
        if (!_keepAnimatorsUpdatingWhenHidden || _animators == null)
        {
            return;
        }

        for (int i = 0; i < _animators.Length; i++)
        {
            Animator animator = _animators[i];
            if (animator == null)
            {
                continue;
            }

            if (animator.cullingMode != AnimatorCullingMode.AlwaysAnimate)
            {
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
        }
    }

    private bool ShouldForceVisibleForOwner()
    {
        if (!_alwaysVisibleForOwner)
        {
            return false;
        }

        FOVController localFov = FOVController.LocalInstance;
        if (localFov == null)
        {
            return false;
        }

        if (_networkObject != null &&
            localFov.TryGetComponent(out NetworkObject localNetworkObject) &&
            _networkObject == localNetworkObject)
        {
            return true;
        }

        Transform localTransform = localFov.transform;
        return transform == localTransform ||
               transform.IsChildOf(localTransform) ||
               localTransform.IsChildOf(transform);
    }

    private void SetRenderersVisible(bool isVisible)
    {
        if (!_controlRenderers || _renderers == null)
        {
            return;
        }

        SetShadowsVisible(isVisible);

        for (int i = 0; i < _renderers.Length; i++)
        {
            Renderer targetRenderer = _renderers[i];
            if (targetRenderer == null)
            {
                continue;
            }

            if (targetRenderer.enabled != isVisible)
            {
                targetRenderer.enabled = isVisible;
            }
        }
    }

    private void StartVisibilityFade(bool isVisible)
    {
        float targetAlpha = isVisible ? 1f : 0f;
        if (!_enableRendererFade)
        {
            ApplyImmediateVisibility(isVisible);
            return;
        }

        if (Mathf.Approximately(_targetVisibilityAlpha, targetAlpha) && _fadeStartTime >= 0f)
        {
            return;
        }

        if (Mathf.Approximately(_currentVisibilityAlpha, targetAlpha) && _fadeStartTime < 0f)
        {
            if (!isVisible && _disableAfterFade)
            {
                SetRenderersVisible(false);
            }

            return;
        }

        _targetVisibilityAlpha = targetAlpha;
        _fadeStartAlpha = _currentVisibilityAlpha;
        _fadeStartTime = Time.unscaledTime;
        _fadeDuration = Mathf.Max(0f, isVisible ? _fadeInDuration : _fadeOutDuration);
        _disableAfterFade = !isVisible;

        SetRenderersVisible(true);
        SetShadowsVisible(isVisible);

        if (_fadeDuration <= 0f)
        {
            ApplyImmediateVisibility(isVisible);
        }
    }

    private void ApplyImmediateVisibility(bool isVisible)
    {
        _fadeStartTime = -1f;
        _disableAfterFade = false;
        _targetVisibilityAlpha = isVisible ? 1f : 0f;
        _currentVisibilityAlpha = _targetVisibilityAlpha;
        SetRenderersVisible(isVisible);
        SetShadowsVisible(isVisible);

        if (_enableRendererFade)
        {
            ApplyRendererAlpha(_currentVisibilityAlpha);
        }
    }

    private bool IsHitRevealActive()
    {
        return _isHitRevealActive && Time.unscaledTime < _hitRevealEndTime;
    }

    private void UpdateHitReveal()
    {
        if (!_isHitRevealActive)
        {
            return;
        }

        if (Time.unscaledTime < _hitRevealEndTime)
        {
            ApplyHitRevealOutlineProperties();
            return;
        }

        EndHitReveal();
    }

    private void ApplyHitRevealVisibility()
    {
        SetRenderersVisible(false);
        EnsureHitRevealOutlineProxies();
        ApplyHitRevealOutlineProperties();
        SetHitRevealOutlineVisible(true);
    }

    private void EndHitReveal()
    {
        _isHitRevealActive = false;
        _hitRevealEndTime = -1f;
        SetHitRevealOutlineVisible(false);
        ApplyVisibilityState(VisionVisibilityQuery.GetVisibilityState(this));
    }

    private void EnsureHitRevealOutlineProxies()
    {
        if (_renderers == null)
        {
            return;
        }

        for (int i = 0; i < _renderers.Length; i++)
        {
            Renderer sourceRenderer = _renderers[i];
            if (sourceRenderer == null || HasOutlineProxyFor(sourceRenderer))
            {
                continue;
            }

            HitRevealOutlineProxy proxy = CreateHitRevealOutlineProxy(sourceRenderer);
            if (proxy != null)
            {
                _hitRevealOutlineProxies.Add(proxy);
            }
        }
    }

    private bool HasOutlineProxyFor(Renderer sourceRenderer)
    {
        for (int i = 0; i < _hitRevealOutlineProxies.Count; i++)
        {
            HitRevealOutlineProxy proxy = _hitRevealOutlineProxies[i];
            if (proxy?.Root != null && proxy.Root.transform.parent == sourceRenderer.transform)
            {
                return true;
            }
        }

        return false;
    }

    private HitRevealOutlineProxy CreateHitRevealOutlineProxy(Renderer sourceRenderer)
    {
        if (sourceRenderer is SkinnedMeshRenderer skinnedSource)
        {
            return CreateSkinnedOutlineProxy(skinnedSource);
        }

        return CreateMeshOutlineProxy(sourceRenderer);
    }

    private HitRevealOutlineProxy CreateMeshOutlineProxy(Renderer sourceRenderer)
    {
        if (!sourceRenderer.TryGetComponent(out MeshFilter sourceMeshFilter) || sourceMeshFilter.sharedMesh == null)
        {
            return null;
        }

        GameObject proxyRoot = CreateOutlineProxyRoot(sourceRenderer);
        Renderer depthRenderer = CreateMeshProxyRenderer(proxyRoot.transform, sourceMeshFilter.sharedMesh, GetHitRevealDepthMaskMaterial());
        Renderer outlineRenderer = CreateMeshProxyRenderer(proxyRoot.transform, sourceMeshFilter.sharedMesh, GetHitRevealOutlineMaterial());

        CopyRendererSettings(sourceRenderer, depthRenderer, GetHitRevealDepthMaskMaterial());
        CopyRendererSettings(sourceRenderer, outlineRenderer, GetHitRevealOutlineMaterial());

        return new HitRevealOutlineProxy
        {
            Root = proxyRoot,
            DepthRenderer = depthRenderer,
            OutlineRenderer = outlineRenderer
        };
    }

    private HitRevealOutlineProxy CreateSkinnedOutlineProxy(SkinnedMeshRenderer sourceRenderer)
    {
        if (sourceRenderer.sharedMesh == null)
        {
            return null;
        }

        GameObject proxyRoot = CreateOutlineProxyRoot(sourceRenderer);
        SkinnedMeshRenderer depthRenderer = CreateSkinnedProxyRenderer(proxyRoot.transform, sourceRenderer, GetHitRevealDepthMaskMaterial());
        SkinnedMeshRenderer outlineRenderer = CreateSkinnedProxyRenderer(proxyRoot.transform, sourceRenderer, GetHitRevealOutlineMaterial());

        CopyRendererSettings(sourceRenderer, depthRenderer, GetHitRevealDepthMaskMaterial());
        CopyRendererSettings(sourceRenderer, outlineRenderer, GetHitRevealOutlineMaterial());

        return new HitRevealOutlineProxy
        {
            Root = proxyRoot,
            DepthRenderer = depthRenderer,
            OutlineRenderer = outlineRenderer
        };
    }

    private Renderer CreateMeshProxyRenderer(Transform parent, Mesh mesh, Material material)
    {
        GameObject rendererObject = CreateOutlineRendererObject(parent, material != null ? material.name : "MissingMaterial");
        MeshFilter meshFilter = rendererObject.AddComponent<MeshFilter>();
        meshFilter.sharedMesh = mesh;

        MeshRenderer meshRenderer = rendererObject.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = material;
        return meshRenderer;
    }

    private SkinnedMeshRenderer CreateSkinnedProxyRenderer(Transform parent, SkinnedMeshRenderer sourceRenderer, Material material)
    {
        GameObject rendererObject = CreateOutlineRendererObject(parent, material != null ? material.name : "MissingMaterial");
        SkinnedMeshRenderer skinnedRenderer = rendererObject.AddComponent<SkinnedMeshRenderer>();
        skinnedRenderer.sharedMesh = sourceRenderer.sharedMesh;
        skinnedRenderer.bones = sourceRenderer.bones;
        skinnedRenderer.rootBone = sourceRenderer.rootBone;
        skinnedRenderer.localBounds = sourceRenderer.localBounds;
        skinnedRenderer.updateWhenOffscreen = true;
        skinnedRenderer.quality = sourceRenderer.quality;
        skinnedRenderer.sharedMaterial = material;
        return skinnedRenderer;
    }

    private GameObject CreateOutlineRendererObject(Transform parent, string rendererName)
    {
        GameObject rendererObject = new(rendererName);
        rendererObject.transform.SetParent(parent, false);
        rendererObject.transform.localPosition = Vector3.zero;
        rendererObject.transform.localRotation = Quaternion.identity;
        rendererObject.transform.localScale = Vector3.one;
        rendererObject.AddComponent<HitRevealOutlineProxyMarker>();
        return rendererObject;
    }

    private GameObject CreateOutlineProxyRoot(Renderer sourceRenderer)
    {
        GameObject proxyRoot = new($"{sourceRenderer.gameObject.name}_HitRevealOutline");
        proxyRoot.transform.SetParent(sourceRenderer.transform, false);
        proxyRoot.transform.localPosition = Vector3.zero;
        proxyRoot.transform.localRotation = Quaternion.identity;
        proxyRoot.transform.localScale = Vector3.one;
        proxyRoot.AddComponent<HitRevealOutlineProxyMarker>();
        proxyRoot.SetActive(false);
        return proxyRoot;
    }

    private void CopyRendererSettings(Renderer sourceRenderer, Renderer targetRenderer, Material material)
    {
        if (targetRenderer == null)
        {
            return;
        }

        ApplyRepeatedMaterial(sourceRenderer, targetRenderer, material);
        targetRenderer.lightProbeUsage = LightProbeUsage.Off;
        targetRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        targetRenderer.shadowCastingMode = ShadowCastingMode.Off;
        targetRenderer.receiveShadows = false;
        targetRenderer.sortingLayerID = sourceRenderer.sortingLayerID;
        targetRenderer.sortingOrder = sourceRenderer.sortingOrder;
        targetRenderer.enabled = material != null;
    }

    private static void ApplyRepeatedMaterial(Renderer sourceRenderer, Renderer targetRenderer, Material material)
    {
        if (targetRenderer == null)
        {
            return;
        }

        if (material == null)
        {
            targetRenderer.sharedMaterial = null;
            return;
        }

        int materialCount = Mathf.Max(1, sourceRenderer != null ? sourceRenderer.sharedMaterials.Length : 1);
        Material[] materials = new Material[materialCount];
        for (int i = 0; i < materials.Length; i++)
        {
            materials[i] = material;
        }

        targetRenderer.sharedMaterials = materials;
    }

    private static Material GetHitRevealOutlineMaterial()
    {
        if (s_hitRevealOutlineMaterial != null)
        {
            return s_hitRevealOutlineMaterial;
        }

        Shader shader = Resources.Load<Shader>("Shaders/HitRevealOutline");
        if (shader == null)
        {
            shader = Shader.Find("ProjectVOID/HitRevealOutline");
        }

        if (shader == null)
        {
            Debug.LogError("[VisionTarget] HitRevealOutline 셰이더를 찾을 수 없습니다.");
            return null;
        }

        s_hitRevealOutlineMaterial = new Material(shader)
        {
            name = "HitRevealOutlineRuntime"
        };
        s_hitRevealOutlineMaterial.renderQueue = (int)RenderQueue.Overlay;
        if (s_hitRevealOutlineMaterial.HasProperty(s_outlineColorPropertyId))
        {
            s_hitRevealOutlineMaterial.SetColor(s_outlineColorPropertyId, new Color(1f, 0.05f, 0.02f, 1f));
        }

        if (s_hitRevealOutlineMaterial.HasProperty(s_outlineWidthPropertyId))
        {
            s_hitRevealOutlineMaterial.SetFloat(s_outlineWidthPropertyId, 0.065f);
        }

        if (s_hitRevealOutlineMaterial.HasProperty(s_outlineBrightnessPropertyId))
        {
            s_hitRevealOutlineMaterial.SetFloat(s_outlineBrightnessPropertyId, 2.25f);
        }

        if (s_hitRevealOutlineMaterial.HasProperty(s_brightHaloWidthPropertyId))
        {
            s_hitRevealOutlineMaterial.SetFloat(s_brightHaloWidthPropertyId, 0.04f);
        }

        if (s_hitRevealOutlineMaterial.HasProperty(s_brightHaloAlphaPropertyId))
        {
            s_hitRevealOutlineMaterial.SetFloat(s_brightHaloAlphaPropertyId, 0.35f);
        }

        return s_hitRevealOutlineMaterial;
    }

    private static Material GetHitRevealDepthMaskMaterial()
    {
        if (s_hitRevealDepthMaskMaterial != null)
        {
            return s_hitRevealDepthMaskMaterial;
        }

        Shader shader = Resources.Load<Shader>("Shaders/HitRevealDepthMask");
        if (shader == null)
        {
            shader = Shader.Find("ProjectVOID/HitRevealDepthMask");
        }

        if (shader == null)
        {
            Debug.LogError("[VisionTarget] HitRevealDepthMask 셰이더를 찾을 수 없습니다.");
            return null;
        }

        s_hitRevealDepthMaskMaterial = new Material(shader)
        {
            name = "HitRevealDepthMaskRuntime"
        };
        s_hitRevealDepthMaskMaterial.renderQueue = (int)RenderQueue.Overlay - 1;
        return s_hitRevealDepthMaskMaterial;
    }

    private void ApplyHitRevealOutlineProperties()
    {
        _propertyBlock ??= new MaterialPropertyBlock();

        for (int i = 0; i < _hitRevealOutlineProxies.Count; i++)
        {
            Renderer outlineRenderer = _hitRevealOutlineProxies[i]?.OutlineRenderer;
            if (outlineRenderer == null)
            {
                continue;
            }

            outlineRenderer.GetPropertyBlock(_propertyBlock);
            _propertyBlock.SetColor(s_outlineColorPropertyId, _hitRevealOutlineColor);
            _propertyBlock.SetFloat(s_outlineWidthPropertyId, _hitRevealOutlineWidth);
            _propertyBlock.SetFloat(s_outlineBrightnessPropertyId, _hitRevealOutlineBrightness);
            _propertyBlock.SetFloat(s_brightHaloWidthPropertyId, _hitRevealBrightHaloWidth);
            _propertyBlock.SetFloat(s_brightHaloAlphaPropertyId, _hitRevealBrightHaloAlpha);
            outlineRenderer.SetPropertyBlock(_propertyBlock);
        }
    }

    private void SetHitRevealOutlineVisible(bool isVisible)
    {
        for (int i = 0; i < _hitRevealOutlineProxies.Count; i++)
        {
            GameObject proxyRoot = _hitRevealOutlineProxies[i]?.Root;
            if (proxyRoot != null && proxyRoot.activeSelf != isVisible)
            {
                proxyRoot.SetActive(isVisible);
            }
        }
    }

    private void UpdateVisibilityFade()
    {
        float elapsed = Time.unscaledTime - _fadeStartTime;
        float t = _fadeDuration > 0f ? Mathf.Clamp01(elapsed / _fadeDuration) : 1f;
        t = Mathf.SmoothStep(0f, 1f, t);
        _currentVisibilityAlpha = Mathf.Lerp(_fadeStartAlpha, _targetVisibilityAlpha, t);
        ApplyRendererAlpha(_currentVisibilityAlpha);

        if (t < 1f)
        {
            return;
        }

        _fadeStartTime = -1f;
        _currentVisibilityAlpha = _targetVisibilityAlpha;
        ApplyRendererAlpha(_currentVisibilityAlpha);

        if (_disableAfterFade)
        {
            _disableAfterFade = false;
            SetRenderersVisible(false);
        }
    }

    private void ApplyRendererAlpha(float alpha)
    {
        if (!_controlRenderers || _renderers == null)
        {
            return;
        }

        _propertyBlock ??= new MaterialPropertyBlock();

        for (int i = 0; i < _renderers.Length; i++)
        {
            Renderer targetRenderer = _renderers[i];
            if (targetRenderer == null)
            {
                continue;
            }

            Material material = targetRenderer.sharedMaterial;
            if (material == null)
            {
                continue;
            }

            targetRenderer.GetPropertyBlock(_propertyBlock);
            ApplyMaterialAlpha(material, _propertyBlock, s_baseColorPropertyId, alpha);
            ApplyMaterialAlpha(material, _propertyBlock, s_colorPropertyId, alpha);
            ApplyMaterialAlpha(material, _propertyBlock, s_tintPropertyId, alpha);
            targetRenderer.SetPropertyBlock(_propertyBlock);
        }
    }

    private static void ApplyMaterialAlpha(Material material, MaterialPropertyBlock propertyBlock, int propertyId, float alpha)
    {
        if (!material.HasProperty(propertyId))
        {
            return;
        }

        Color color = material.GetColor(propertyId);
        color.a *= Mathf.Clamp01(alpha);
        propertyBlock.SetColor(propertyId, color);
    }

    private void ApplyExternalRenderAlpha()
    {
        if (!_controlRenderers || _renderers == null)
        {
            return;
        }

        RemoveStaleExternalAlphaStates();

        for (int i = 0; i < _renderers.Length; i++)
        {
            Renderer targetRenderer = _renderers[i];
            if (targetRenderer == null)
            {
                continue;
            }

            ExternalAlphaRendererState state = GetOrCreateExternalAlphaState(targetRenderer);
            if (state?.RuntimeMaterials == null)
            {
                continue;
            }

            for (int materialIndex = 0; materialIndex < state.RuntimeMaterials.Length; materialIndex++)
            {
                SetRuntimeMaterialAlpha(state.RuntimeMaterials[materialIndex], _externalRenderAlpha);
            }

            targetRenderer.sharedMaterials = state.RuntimeMaterials;
        }
    }

    private void RemoveStaleExternalAlphaStates()
    {
        _externalAlphaRenderersToRemove.Clear();
        foreach (KeyValuePair<Renderer, ExternalAlphaRendererState> pair in _externalAlphaStates)
        {
            if (pair.Key == null || FindRendererIndex(_renderers, pair.Key) < 0)
            {
                _externalAlphaRenderersToRemove.Add(pair.Key);
            }
        }

        for (int i = 0; i < _externalAlphaRenderersToRemove.Count; i++)
        {
            Renderer staleRenderer = _externalAlphaRenderersToRemove[i];
            if (_externalAlphaStates.TryGetValue(staleRenderer, out ExternalAlphaRendererState staleState))
            {
                DestroyRuntimeMaterials(staleState);
            }

            _externalAlphaStates.Remove(staleRenderer);
        }
    }

    private ExternalAlphaRendererState GetOrCreateExternalAlphaState(Renderer targetRenderer)
    {
        if (_externalAlphaStates.TryGetValue(targetRenderer, out ExternalAlphaRendererState state))
        {
            return state;
        }

        Material[] originalMaterials = targetRenderer.sharedMaterials;
        if (originalMaterials == null || originalMaterials.Length == 0)
        {
            return null;
        }

        Material[] runtimeMaterials = new Material[originalMaterials.Length];
        for (int i = 0; i < originalMaterials.Length; i++)
        {
            Material originalMaterial = originalMaterials[i];
            if (originalMaterial == null)
            {
                continue;
            }

            Material runtimeMaterial = new(originalMaterial)
            {
                name = $"{originalMaterial.name}_ExternalAlphaRuntime"
            };
            ConfigureTransparentMaterial(runtimeMaterial);
            SetRuntimeMaterialAlpha(runtimeMaterial, _externalRenderAlpha);
            runtimeMaterials[i] = runtimeMaterial;
        }

        state = new ExternalAlphaRendererState
        {
            OriginalMaterials = originalMaterials,
            RuntimeMaterials = runtimeMaterials
        };
        _externalAlphaStates[targetRenderer] = state;
        return state;
    }

    private static void ConfigureTransparentMaterial(Material material)
    {
        if (material == null)
        {
            return;
        }

        if (material.HasProperty("_Surface"))
        {
            material.SetFloat("_Surface", 1f);
        }

        if (material.HasProperty("_Blend"))
        {
            material.SetFloat("_Blend", 0f);
        }

        if (material.HasProperty("_SrcBlend"))
        {
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        }

        if (material.HasProperty("_DstBlend"))
        {
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        }

        if (material.HasProperty("_ZWrite"))
        {
            material.SetFloat("_ZWrite", 0f);
        }

        if (material.HasProperty("_AlphaClip"))
        {
            material.SetFloat("_AlphaClip", 0f);
        }

        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.EnableKeyword("_ALPHABLEND_ON");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.renderQueue = (int)RenderQueue.Transparent;
    }

    private static void SetRuntimeMaterialAlpha(Material material, float alpha)
    {
        if (material == null)
        {
            return;
        }

        float clampedAlpha = Mathf.Clamp01(alpha);
        SetMaterialColorAlpha(material, s_baseColorPropertyId, clampedAlpha);
        SetMaterialColorAlpha(material, s_colorPropertyId, clampedAlpha);
        SetMaterialColorAlpha(material, s_tintPropertyId, clampedAlpha);
    }

    private static void SetMaterialColorAlpha(Material material, int propertyId, float alpha)
    {
        if (material == null || !material.HasProperty(propertyId))
        {
            return;
        }

        Color color = material.GetColor(propertyId);
        color.a = alpha;
        material.SetColor(propertyId, color);
    }

    private void RestoreExternalRenderAlpha()
    {
        foreach (KeyValuePair<Renderer, ExternalAlphaRendererState> pair in _externalAlphaStates)
        {
            Renderer targetRenderer = pair.Key;
            ExternalAlphaRendererState state = pair.Value;
            if (targetRenderer != null && state?.OriginalMaterials != null)
            {
                targetRenderer.sharedMaterials = state.OriginalMaterials;
            }

            DestroyRuntimeMaterials(state);
        }

        _externalAlphaStates.Clear();
    }

    private static void DestroyRuntimeMaterials(ExternalAlphaRendererState state)
    {
        if (state?.RuntimeMaterials == null)
        {
            return;
        }

        for (int i = 0; i < state.RuntimeMaterials.Length; i++)
        {
            Material material = state.RuntimeMaterials[i];
            if (material != null)
            {
                UnityEngine.Object.Destroy(material);
            }
        }
    }

    private void SetShadowsVisible(bool isVisible)
    {
        if (!_controlShadows || _renderers == null || _originalShadowCastingModes == null)
        {
            return;
        }

        for (int i = 0; i < _renderers.Length; i++)
        {
            Renderer targetRenderer = _renderers[i];
            if (targetRenderer == null)
            {
                continue;
            }

            ShadowCastingMode targetMode = isVisible && i < _originalShadowCastingModes.Length
                ? _originalShadowCastingModes[i]
                : ShadowCastingMode.Off;

            if (targetRenderer.shadowCastingMode != targetMode)
            {
                targetRenderer.shadowCastingMode = targetMode;
            }
        }
    }

    private static int FindRendererIndex(Renderer[] renderers, Renderer targetRenderer)
    {
        if (renderers == null || targetRenderer == null)
        {
            return -1;
        }

        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == targetRenderer)
            {
                return i;
            }
        }

        return -1;
    }

    #endregion
}
