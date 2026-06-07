using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// FOV 시스템을 위한 URP Renderer Feature입니다.
/// </summary>
public class FOVRendererFeature : ScriptableRendererFeature
{
    #region Settings

    [System.Serializable]
    public class Settings
    {
        [Header("Materials")]
        public Material fovMeshMaterial;
        public Material overlayMaterial;

        [Header("Visibility Mask Depth")]
        [Tooltip("시야 마스크 깊이 테스트에 사용할 정적 가림막 레이어입니다. Player/Mob처럼 시야 대상인 동적 오브젝트는 제외해야 합니다.")]
        public LayerMask visibilityOccluderLayers = (1 << 6) | (1 << 13); // Wall + MapObject
    }

    public Settings settings = new Settings();

    #endregion

    #region Private Fields

    private FOVOverlayPass _overlayPass;

    #endregion

    #region ScriptableRendererFeature Implementation

    public override void Create()
    {
        _overlayPass = new FOVOverlayPass(
            settings.fovMeshMaterial,
            settings.overlayMaterial,
            settings.visibilityOccluderLayers)
        {
            renderPassEvent = RenderPassEvent.AfterRenderingOpaques + 2
        };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        var cam = renderingData.cameraData.camera;
        bool isMainCamera = cam.CompareTag("MainCamera");

        if (isMainCamera && settings.fovMeshMaterial != null && settings.overlayMaterial != null)
        {
            renderer.EnqueuePass(_overlayPass);
        }
    }

    #endregion
}
