using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 피격 순간 대상 모델 렌더러에 짧은 플래시를 재생합니다.
/// </summary>
[DisallowMultipleComponent]
public sealed class HitFlashEffect : MonoBehaviour
{
    #region Constants

    private const float DEFAULT_DURATION = 0.1f;
    private const float DEFAULT_INTENSITY = 1f;
    private const float MIN_VISIBLE_TINT_STRENGTH = 0.82f;
    private const float EMISSION_FLASH_MULTIPLIER = 2f;
    private static readonly int s_hitFlashColorPropertyId = Shader.PropertyToID("_HitFlashColor");
    private static readonly int s_hitFlashStrengthPropertyId = Shader.PropertyToID("_HitFlashStrength");
    private static readonly int s_baseColorPropertyId = Shader.PropertyToID("_BaseColor");
    private static readonly int s_colorPropertyId = Shader.PropertyToID("_Color");
    private static readonly int s_tintPropertyId = Shader.PropertyToID("_Tint");
    private static readonly int s_baseColorTintPropertyId = Shader.PropertyToID("_BaseColorTint");
    private static readonly int s_emissionColorPropertyId = Shader.PropertyToID("_EmissionColor");

    #endregion

    #region Private Fields

    private readonly List<RendererFlashState> _rendererStates = new();
    private readonly List<int> _colorPropertyIds = new();
    private readonly List<Color> _baseColors = new();
    private readonly List<bool> _emissionProperties = new();
    private MaterialPropertyBlock _workingBlock;
    private Coroutine _flashCoroutine;

    #endregion

    #region Public Methods

    /// <summary>
    /// 지정한 대상 루트에 히트 플래시를 재생합니다.
    /// </summary>
    /// <param name="targetRoot">플래시를 재생할 대상 루트입니다.</param>
    /// <param name="flashColor">플래시 색상입니다.</param>
    /// <param name="duration">플래시 지속 시간입니다.</param>
    /// <param name="intensity">플래시 강도입니다.</param>
    public static void Play(GameObject targetRoot, Color flashColor, float duration, float intensity)
    {
        if (targetRoot == null || !targetRoot.activeInHierarchy || Application.isBatchMode)
        {
            return;
        }

        HitFlashEffect effect = targetRoot.GetComponent<HitFlashEffect>();
        if (effect == null)
        {
            effect = targetRoot.AddComponent<HitFlashEffect>();
        }

        if (!effect.isActiveAndEnabled)
        {
            return;
        }

        effect.Play(flashColor, duration, intensity);
    }

    /// <summary>
    /// 현재 GameObject에 히트 플래시를 재생합니다.
    /// </summary>
    /// <param name="flashColor">플래시 색상입니다.</param>
    /// <param name="duration">플래시 지속 시간입니다.</param>
    /// <param name="intensity">플래시 강도입니다.</param>
    public void Play(Color flashColor, float duration = DEFAULT_DURATION, float intensity = DEFAULT_INTENSITY)
    {
        if (!isActiveAndEnabled || !gameObject.activeInHierarchy)
        {
            return;
        }

        if (_flashCoroutine != null)
        {
            StopCoroutine(_flashCoroutine);
            RestoreRendererBlocks();
        }

        CacheRendererStates();
        if (_rendererStates.Count == 0)
        {
            return;
        }

        _flashCoroutine = StartCoroutine(PlayFlashRoutine(
            flashColor,
            Mathf.Max(duration, 0.01f),
            Mathf.Max(intensity, 0f)));
    }

    #endregion

    #region Unity Lifecycle

    private void OnDisable()
    {
        if (_flashCoroutine != null)
        {
            StopCoroutine(_flashCoroutine);
            _flashCoroutine = null;
        }

        RestoreRendererBlocks();
    }

    private void OnDestroy()
    {
        RestoreRendererBlocks();
    }

    #endregion

    #region Flash Logic

    private IEnumerator PlayFlashRoutine(Color flashColor, float duration, float intensity)
    {
        float elapsed = 0f;
        _workingBlock ??= new MaterialPropertyBlock();
        float peakStrength = ResolvePeakStrength(intensity);

        // 시작 강도가 0이면 회색/흰색 기본 머티리얼 변화만 보일 수 있어 피격 순간 즉시 색을 찍습니다.
        ApplyFlashColor(flashColor, peakStrength);
        yield return null;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float normalizedTime = Mathf.Clamp01(elapsed / duration);
            float decay = 1f - Mathf.SmoothStep(0f, 1f, normalizedTime);
            float strength = Mathf.Clamp01(peakStrength * decay);
            ApplyFlashColor(flashColor, strength);

            yield return null;
        }

        RestoreRendererBlocks();
        _flashCoroutine = null;
    }

    private void ApplyFlashColor(Color flashColor, float strength)
    {
        for (int i = 0; i < _rendererStates.Count; i++)
        {
            RendererFlashState state = _rendererStates[i];
            if (state.Renderer == null)
            {
                continue;
            }

            _workingBlock.Clear();
            state.Renderer.GetPropertyBlock(_workingBlock, state.MaterialIndex);

            if (state.UseDedicatedHitFlash)
            {
                Color dedicatedFlashColor = flashColor;
                dedicatedFlashColor.a = 1f;
                _workingBlock.SetColor(s_hitFlashColorPropertyId, dedicatedFlashColor);
                _workingBlock.SetFloat(s_hitFlashStrengthPropertyId, strength);
            }
            else
            {
                for (int propertyIndex = 0; propertyIndex < state.ColorPropertyIds.Length; propertyIndex++)
                {
                    int propertyId = state.ColorPropertyIds[propertyIndex];
                    Color baseColor = state.BaseColors[propertyIndex];
                    bool isEmission = state.EmissionProperties[propertyIndex];

                    Color targetColor = flashColor;
                    targetColor.a = baseColor.a;
                    Color blendedColor = isEmission
                        ? flashColor * (strength * EMISSION_FLASH_MULTIPLIER)
                        : Color.Lerp(baseColor, targetColor, strength);

                    if (isEmission)
                    {
                        blendedColor.a = 1f;
                    }

                    _workingBlock.SetColor(propertyId, blendedColor);
                }
            }

            state.Renderer.SetPropertyBlock(_workingBlock, state.MaterialIndex);
        }
    }

    private void CacheRendererStates()
    {
        RestoreRendererBlocks();
        _rendererStates.Clear();

        Renderer[] renderers = ResolveTargetRenderers();
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer targetRenderer = renderers[i];
            if (!IsValidFlashRenderer(targetRenderer))
            {
                continue;
            }

            Material[] materials = targetRenderer.sharedMaterials;
            for (int materialIndex = 0; materialIndex < materials.Length; materialIndex++)
            {
                Material material = materials[materialIndex];
                if (material == null)
                {
                    continue;
                }

                bool useDedicatedHitFlash = SupportsDedicatedHitFlash(material);
                if (!useDedicatedHitFlash)
                {
                    ResolveSupportedColorProperties(material);
                }
                else
                {
                    ClearFallbackColorProperties();
                }

                if (!useDedicatedHitFlash && _colorPropertyIds.Count == 0)
                {
                    continue;
                }

                MaterialPropertyBlock originalBlock = new();
                targetRenderer.GetPropertyBlock(originalBlock, materialIndex);

                _rendererStates.Add(new RendererFlashState(
                    targetRenderer,
                    materialIndex,
                    originalBlock,
                    useDedicatedHitFlash,
                    _colorPropertyIds.ToArray(),
                    _baseColors.ToArray(),
                    _emissionProperties.ToArray()));
            }
        }
    }

    private Renderer[] ResolveTargetRenderers()
    {
        Animator animator = GetComponentInChildren<Animator>(true);
        return animator != null
            ? animator.GetComponentsInChildren<Renderer>(true)
            : GetComponentsInChildren<Renderer>(true);
    }

    private void ResolveSupportedColorProperties(Material material)
    {
        _colorPropertyIds.Clear();
        _baseColors.Clear();
        _emissionProperties.Clear();

        AddColorPropertyIfSupported(material, s_baseColorPropertyId, isEmission: false);
        AddColorPropertyIfSupported(material, s_colorPropertyId, isEmission: false);
        AddColorPropertyIfSupported(material, s_tintPropertyId, isEmission: false);
        AddColorPropertyIfSupported(material, s_baseColorTintPropertyId, isEmission: false);
        AddColorPropertyIfSupported(material, s_emissionColorPropertyId, isEmission: true);
    }

    private void ClearFallbackColorProperties()
    {
        _colorPropertyIds.Clear();
        _baseColors.Clear();
        _emissionProperties.Clear();
    }

    private static bool SupportsDedicatedHitFlash(Material material)
    {
        return material != null &&
               material.HasProperty(s_hitFlashColorPropertyId) &&
               material.HasProperty(s_hitFlashStrengthPropertyId);
    }

    private void AddColorPropertyIfSupported(Material material, int propertyId, bool isEmission)
    {
        if (material == null || !material.HasProperty(propertyId))
        {
            return;
        }

        _colorPropertyIds.Add(propertyId);
        _baseColors.Add(material.GetColor(propertyId));
        _emissionProperties.Add(isEmission);
    }

    private static bool IsValidFlashRenderer(Renderer targetRenderer)
    {
        if (targetRenderer == null || !targetRenderer.enabled)
        {
            return false;
        }

        if (targetRenderer is ParticleSystemRenderer ||
            targetRenderer is TrailRenderer ||
            targetRenderer is LineRenderer)
        {
            return false;
        }

        return targetRenderer.GetComponentInParent<HitRevealOutlineProxyMarker>() == null;
    }

    private static float ResolvePeakStrength(float intensity)
    {
        if (intensity <= 0f)
        {
            return 0f;
        }

        return Mathf.Clamp01(Mathf.Max(intensity, MIN_VISIBLE_TINT_STRENGTH));
    }

    private void RestoreRendererBlocks()
    {
        for (int i = 0; i < _rendererStates.Count; i++)
        {
            RendererFlashState state = _rendererStates[i];
            if (state.Renderer != null)
            {
                state.Renderer.SetPropertyBlock(state.OriginalBlock, state.MaterialIndex);
            }
        }

        _rendererStates.Clear();
    }

    #endregion

    #region Types

    private sealed class RendererFlashState
    {
        public readonly Renderer Renderer;
        public readonly int MaterialIndex;
        public readonly MaterialPropertyBlock OriginalBlock;
        public readonly bool UseDedicatedHitFlash;
        public readonly int[] ColorPropertyIds;
        public readonly Color[] BaseColors;
        public readonly bool[] EmissionProperties;

        public RendererFlashState(
            Renderer renderer,
            int materialIndex,
            MaterialPropertyBlock originalBlock,
            bool useDedicatedHitFlash,
            int[] colorPropertyIds,
            Color[] baseColors,
            bool[] emissionProperties)
        {
            Renderer = renderer;
            MaterialIndex = materialIndex;
            OriginalBlock = originalBlock;
            UseDedicatedHitFlash = useDedicatedHitFlash;
            ColorPropertyIds = colorPropertyIds;
            BaseColors = baseColors;
            EmissionProperties = emissionProperties;
        }
    }

    #endregion
}
