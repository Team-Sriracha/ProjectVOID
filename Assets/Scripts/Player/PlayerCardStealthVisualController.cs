using System.Collections.Generic;
using FishNet.Object;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// EscapeProtocol 카드 은신 중 플레이어 시각 요소의 클라이언트별 표시 상태를 제어합니다.
/// </summary>
[DisallowMultipleComponent]
public class PlayerCardStealthVisualController : MonoBehaviour
{
    #region Types

    private enum StealthVisualMode
    {
        None,
        OwnerAlpha,
        ObserverHidden
    }

    private sealed class RendererStealthState
    {
        public Material[] OriginalMaterials;
        public Material[] RuntimeMaterials;
        public bool OriginalEnabled;
        public ShadowCastingMode OriginalShadowCastingMode;
        public bool OriginalReceiveShadows;
        public bool UsesRuntimeMaterials;
    }

    #endregion

    #region Constants

    private const float DEFAULT_REFRESH_INTERVAL = 0.05f;

    #endregion

    #region Static Fields

    private static readonly int s_baseColorPropertyId = Shader.PropertyToID("_BaseColor");
    private static readonly int s_colorPropertyId = Shader.PropertyToID("_Color");
    private static readonly int s_tintPropertyId = Shader.PropertyToID("_Tint");
    private static readonly int s_outlineColorPropertyId = Shader.PropertyToID("_OutlineColor");
    private static readonly int s_baseMapPropertyId = Shader.PropertyToID("_BaseMap");
    private static readonly int s_mainTexPropertyId = Shader.PropertyToID("_MainTex");

    #endregion

    #region Private Fields

    private readonly Dictionary<Renderer, RendererStealthState> _rendererStates = new();
    private readonly HashSet<Renderer> _targetRenderers = new();
    private readonly List<Renderer> _rendererBuffer = new();
    private readonly List<Renderer> _renderersToRestore = new();
    private PlayerAnimationController _animationController;
    private PlayerItemVisualController _itemVisualController;
    private StealthVisualMode _currentMode = StealthVisualMode.None;
    private float _ownerAlpha = 1f;
    private float _nextRefreshTime;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        CacheComponents();
    }

    private void Update()
    {
        if (_currentMode == StealthVisualMode.None || Time.unscaledTime < _nextRefreshTime)
        {
            return;
        }

        RefreshCurrentMode();
    }

    private void OnDisable()
    {
        ClearStealthVisual();
    }

    private void OnDestroy()
    {
        ClearStealthVisual();
    }

    #endregion

    #region Public Methods

    /// <summary>
    /// 지정한 플레이어 오브젝트에서 카드 은신 시각 컨트롤러를 찾거나 추가합니다.
    /// </summary>
    /// <param name="owner">플레이어 루트 오브젝트입니다.</param>
    /// <returns>카드 은신 시각 컨트롤러입니다.</returns>
    public static PlayerCardStealthVisualController GetOrAdd(GameObject owner)
    {
        if (owner == null)
        {
            return null;
        }

        if (!owner.TryGetComponent(out PlayerCardStealthVisualController controller))
        {
            controller = owner.AddComponent<PlayerCardStealthVisualController>();
        }

        controller.CacheComponents();
        return controller;
    }

    /// <summary>
    /// 카드 은신 시각 상태를 적용합니다.
    /// </summary>
    /// <param name="isActive">은신 활성 여부입니다.</param>
    /// <param name="isOwnerView">현재 클라이언트가 은신 플레이어의 Owner인지 여부입니다.</param>
    /// <param name="ownerAlpha">Owner 화면에서 적용할 반투명 알파입니다.</param>
    public void SetStealthVisual(bool isActive, bool isOwnerView, float ownerAlpha)
    {
        if (!isActive)
        {
            ClearStealthVisual();
            return;
        }

        StealthVisualMode nextMode = isOwnerView
            ? StealthVisualMode.OwnerAlpha
            : StealthVisualMode.ObserverHidden;

        if (_currentMode != StealthVisualMode.None && _currentMode != nextMode)
        {
            ClearStealthVisual();
        }

        _currentMode = nextMode;
        _ownerAlpha = Mathf.Clamp01(ownerAlpha);
        RefreshCurrentMode();
    }

    /// <summary>
    /// 카드 은신으로 변경한 렌더러 상태를 원래대로 복구합니다.
    /// </summary>
    public void ClearStealthVisual()
    {
        foreach (KeyValuePair<Renderer, RendererStealthState> pair in _rendererStates)
        {
            RestoreRenderer(pair.Key, pair.Value);
        }

        _rendererStates.Clear();
        _targetRenderers.Clear();
        _rendererBuffer.Clear();
        _renderersToRestore.Clear();
        _currentMode = StealthVisualMode.None;
        _ownerAlpha = 1f;
        _nextRefreshTime = 0f;
    }

    #endregion

    #region Core Functionality

    private void RefreshCurrentMode()
    {
        _nextRefreshTime = Time.unscaledTime + DEFAULT_REFRESH_INTERVAL;
        _targetRenderers.Clear();

        if (_currentMode == StealthVisualMode.OwnerAlpha)
        {
            CollectOwnerAlphaRenderers();
            ApplyOwnerAlphaRenderers();
        }
        else if (_currentMode == StealthVisualMode.ObserverHidden)
        {
            CollectObserverHiddenRenderers();
            ApplyObserverHiddenRenderers();
        }

        RestoreNonTargetRenderers();
    }

    private void ApplyOwnerAlphaRenderers()
    {
        foreach (Renderer targetRenderer in _targetRenderers)
        {
            if (targetRenderer == null)
            {
                continue;
            }

            RendererStealthState state = GetOrCreateState(targetRenderer, useRuntimeMaterials: true);
            if (state == null)
            {
                continue;
            }

            targetRenderer.enabled = state.OriginalEnabled;
            targetRenderer.shadowCastingMode = ShadowCastingMode.Off;
            targetRenderer.receiveShadows = false;
            ApplyRuntimeMaterialAlpha(state.RuntimeMaterials, _ownerAlpha);
            targetRenderer.sharedMaterials = state.RuntimeMaterials;
        }
    }

    private void ApplyObserverHiddenRenderers()
    {
        foreach (Renderer targetRenderer in _targetRenderers)
        {
            if (targetRenderer == null)
            {
                continue;
            }

            RendererStealthState state = GetOrCreateState(targetRenderer, useRuntimeMaterials: false);
            if (state == null)
            {
                continue;
            }

            targetRenderer.enabled = false;
        }
    }

    #endregion

    #region Renderer Collection

    private void CollectOwnerAlphaRenderers()
    {
        CacheComponents();

        Transform visualRoot = _animationController != null
            ? _animationController.VisualRoot
            : PlayerVisualAnchorUtility.Resolve(transform);
        CollectRenderersFromRoot(visualRoot, ShouldUseOwnerAlphaRenderer);

        NetworkedItem[] equippedItems = GetComponentsInChildren<NetworkedItem>(true);
        for (int i = 0; i < equippedItems.Length; i++)
        {
            NetworkedItem item = equippedItems[i];
            if (!ShouldUseOwnerAlphaItem(item))
            {
                continue;
            }

            CollectRenderersFromRoot(item.transform, ShouldUseOwnerAlphaRenderer);
        }
    }

    private void CollectObserverHiddenRenderers()
    {
        CollectRenderersFromRoot(transform, ShouldUseObserverHiddenRenderer);
        CollectItemVisualRenderers();
    }

    private void CollectRenderersFromRoot(Transform root, System.Func<Renderer, bool> predicate)
    {
        if (root == null)
        {
            return;
        }

        root.GetComponentsInChildren(true, _rendererBuffer);
        for (int i = 0; i < _rendererBuffer.Count; i++)
        {
            Renderer targetRenderer = _rendererBuffer[i];
            if (targetRenderer == null || !predicate(targetRenderer))
            {
                continue;
            }

            _targetRenderers.Add(targetRenderer);
        }

        _rendererBuffer.Clear();
    }

    private void CollectItemVisualRenderers()
    {
        CacheComponents();
        if (_itemVisualController == null)
        {
            return;
        }

        _itemVisualController.GetActiveVisualRenderers(_rendererBuffer);
        for (int i = 0; i < _rendererBuffer.Count; i++)
        {
            Renderer targetRenderer = _rendererBuffer[i];
            if (ShouldUseObserverHiddenRenderer(targetRenderer))
            {
                _targetRenderers.Add(targetRenderer);
            }
        }

        _rendererBuffer.Clear();
    }

    private static bool ShouldUseOwnerAlphaItem(NetworkedItem item)
    {
        if (item == null || item.IsDropped.Value)
        {
            return false;
        }

        return item.GetItemData() is WeaponData or ArmorItemData;
    }

    private static bool ShouldUseOwnerAlphaRenderer(Renderer targetRenderer)
    {
        if (targetRenderer == null)
        {
            return false;
        }

        if (targetRenderer is ParticleSystemRenderer or TrailRenderer or LineRenderer)
        {
            return false;
        }

        if (targetRenderer.GetComponentInParent<GroundRingRotator>(true) != null)
        {
            return false;
        }

        if (targetRenderer.GetComponentInParent<HitRevealOutlineProxyMarker>(true) != null)
        {
            return false;
        }

        return targetRenderer is MeshRenderer or SkinnedMeshRenderer;
    }

    private static bool ShouldUseObserverHiddenRenderer(Renderer targetRenderer)
    {
        return targetRenderer != null;
    }

    #endregion

    #region Material Handling

    private RendererStealthState GetOrCreateState(Renderer targetRenderer, bool useRuntimeMaterials)
    {
        if (targetRenderer == null)
        {
            return null;
        }

        if (_rendererStates.TryGetValue(targetRenderer, out RendererStealthState state))
        {
            if (!state.UsesRuntimeMaterials && useRuntimeMaterials)
            {
                state.RuntimeMaterials = CreateRuntimeMaterials(state.OriginalMaterials, _ownerAlpha);
                state.UsesRuntimeMaterials = true;
            }

            return state;
        }

        Material[] originalMaterials = targetRenderer.sharedMaterials;
        state = new RendererStealthState
        {
            OriginalMaterials = originalMaterials,
            RuntimeMaterials = useRuntimeMaterials ? CreateRuntimeMaterials(originalMaterials, _ownerAlpha) : null,
            OriginalEnabled = targetRenderer.enabled,
            OriginalShadowCastingMode = targetRenderer.shadowCastingMode,
            OriginalReceiveShadows = targetRenderer.receiveShadows,
            UsesRuntimeMaterials = useRuntimeMaterials
        };

        _rendererStates[targetRenderer] = state;
        return state;
    }

    private static Material[] CreateRuntimeMaterials(Material[] originalMaterials, float alpha)
    {
        if (originalMaterials == null || originalMaterials.Length == 0)
        {
            return originalMaterials;
        }

        Material[] runtimeMaterials = new Material[originalMaterials.Length];
        for (int i = 0; i < originalMaterials.Length; i++)
        {
            Material originalMaterial = originalMaterials[i];
            if (originalMaterial == null)
            {
                continue;
            }

            runtimeMaterials[i] = CreateRuntimeMaterial(originalMaterial, alpha);
        }

        return runtimeMaterials;
    }

    private static Material CreateRuntimeMaterial(Material originalMaterial, float alpha)
    {
        Material runtimeMaterial = new(originalMaterial)
        {
            name = $"{originalMaterial.name}_CardStealthRuntime"
        };

        bool supportsBlendControls = HasRuntimeBlendControls(runtimeMaterial);
        ConfigureTransparentMaterial(runtimeMaterial);
        SetMaterialAlpha(runtimeMaterial, alpha);

        if (supportsBlendControls)
        {
            return runtimeMaterial;
        }

        Material fallbackMaterial = CreateUniversalTransparentMaterial(originalMaterial, alpha);
        if (fallbackMaterial == null)
        {
            return runtimeMaterial;
        }

        UnityEngine.Object.Destroy(runtimeMaterial);
        return fallbackMaterial;
    }

    private static bool HasRuntimeBlendControls(Material material)
    {
        return material != null &&
               material.HasProperty("_SrcBlend") &&
               material.HasProperty("_DstBlend") &&
               material.HasProperty("_ZWrite");
    }

    private static Material CreateUniversalTransparentMaterial(Material originalMaterial, float alpha)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
        {
            shader = Shader.Find("Universal Render Pipeline/Unlit");
        }

        if (shader == null)
        {
            return null;
        }

        Material fallbackMaterial = new(shader)
        {
            name = $"{originalMaterial.name}_CardStealthFallback"
        };

        CopyMainTexture(originalMaterial, fallbackMaterial);
        CopyMainColor(originalMaterial, fallbackMaterial);
        ConfigureTransparentMaterial(fallbackMaterial);
        SetMaterialAlpha(fallbackMaterial, alpha);
        return fallbackMaterial;
    }

    private static void CopyMainTexture(Material source, Material target)
    {
        if (source == null || target == null)
        {
            return;
        }

        Texture texture = null;
        Vector2 scale = Vector2.one;
        Vector2 offset = Vector2.zero;

        if (source.HasProperty(s_baseMapPropertyId))
        {
            texture = source.GetTexture(s_baseMapPropertyId);
            scale = source.GetTextureScale(s_baseMapPropertyId);
            offset = source.GetTextureOffset(s_baseMapPropertyId);
        }
        else if (source.HasProperty(s_mainTexPropertyId))
        {
            texture = source.GetTexture(s_mainTexPropertyId);
            scale = source.GetTextureScale(s_mainTexPropertyId);
            offset = source.GetTextureOffset(s_mainTexPropertyId);
        }

        SetTextureIfSupported(target, s_baseMapPropertyId, texture, scale, offset);
        SetTextureIfSupported(target, s_mainTexPropertyId, texture, scale, offset);
    }

    private static void SetTextureIfSupported(Material target, int propertyId, Texture texture, Vector2 scale, Vector2 offset)
    {
        if (target == null || !target.HasProperty(propertyId))
        {
            return;
        }

        target.SetTexture(propertyId, texture);
        target.SetTextureScale(propertyId, scale);
        target.SetTextureOffset(propertyId, offset);
    }

    private static void CopyMainColor(Material source, Material target)
    {
        if (source == null || target == null)
        {
            return;
        }

        Color color = Color.white;
        if (TryGetMaterialColor(source, s_baseColorPropertyId, out Color baseColor))
        {
            color = baseColor;
        }
        else if (TryGetMaterialColor(source, s_colorPropertyId, out Color mainColor))
        {
            color = mainColor;
        }
        else if (TryGetMaterialColor(source, s_tintPropertyId, out Color tintColor))
        {
            color = tintColor;
        }

        SetMaterialColorIfSupported(target, s_baseColorPropertyId, color);
        SetMaterialColorIfSupported(target, s_colorPropertyId, color);
        SetMaterialColorIfSupported(target, s_tintPropertyId, color);
    }

    private static bool TryGetMaterialColor(Material material, int propertyId, out Color color)
    {
        color = Color.white;
        if (material == null || !material.HasProperty(propertyId))
        {
            return false;
        }

        color = material.GetColor(propertyId);
        return true;
    }

    private static void SetMaterialColorIfSupported(Material material, int propertyId, Color color)
    {
        if (material == null || !material.HasProperty(propertyId))
        {
            return;
        }

        material.SetColor(propertyId, color);
    }

    private static void ConfigureTransparentMaterial(Material material)
    {
        if (material == null)
        {
            return;
        }

        material.SetOverrideTag("RenderType", "Transparent");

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

    private static void ApplyRuntimeMaterialAlpha(Material[] runtimeMaterials, float alpha)
    {
        if (runtimeMaterials == null)
        {
            return;
        }

        for (int i = 0; i < runtimeMaterials.Length; i++)
        {
            SetMaterialAlpha(runtimeMaterials[i], alpha);
        }
    }

    private static void SetMaterialAlpha(Material material, float alpha)
    {
        if (material == null)
        {
            return;
        }

        float clampedAlpha = Mathf.Clamp01(alpha);
        SetMaterialColorAlpha(material, s_baseColorPropertyId, clampedAlpha);
        SetMaterialColorAlpha(material, s_colorPropertyId, clampedAlpha);
        SetMaterialColorAlpha(material, s_tintPropertyId, clampedAlpha);
        SetMaterialColorAlpha(material, s_outlineColorPropertyId, clampedAlpha);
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

    #endregion

    #region Restoration

    private void RestoreNonTargetRenderers()
    {
        _renderersToRestore.Clear();
        foreach (KeyValuePair<Renderer, RendererStealthState> pair in _rendererStates)
        {
            if (pair.Key == null || !_targetRenderers.Contains(pair.Key))
            {
                RestoreRenderer(pair.Key, pair.Value);
                _renderersToRestore.Add(pair.Key);
            }
        }

        for (int i = 0; i < _renderersToRestore.Count; i++)
        {
            _rendererStates.Remove(_renderersToRestore[i]);
        }

        _renderersToRestore.Clear();
    }

    private static void RestoreRenderer(Renderer targetRenderer, RendererStealthState state)
    {
        if (targetRenderer != null && state != null)
        {
            if (state.OriginalMaterials != null)
            {
                targetRenderer.sharedMaterials = state.OriginalMaterials;
            }

            targetRenderer.enabled = state.OriginalEnabled;
            targetRenderer.shadowCastingMode = state.OriginalShadowCastingMode;
            targetRenderer.receiveShadows = state.OriginalReceiveShadows;
        }

        DestroyRuntimeMaterials(state);
    }

    private static void DestroyRuntimeMaterials(RendererStealthState state)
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

        state.RuntimeMaterials = null;
    }

    #endregion

    #region Helper Methods

    private void CacheComponents()
    {
        if (_animationController == null)
        {
            _animationController = GetComponent<PlayerAnimationController>();
        }

        if (_itemVisualController == null)
        {
            _itemVisualController = GetComponent<PlayerItemVisualController>();
        }
    }

    #endregion
}
