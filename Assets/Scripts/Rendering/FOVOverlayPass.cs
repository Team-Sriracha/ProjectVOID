using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;

/// <summary>
/// FOV 바깥 영역을 어둡게 덮는 오버레이 전용 Render Pass입니다.
/// </summary>
public class FOVOverlayPass : ScriptableRenderPass
{
    #region Constants

    private const string DEPTH_PASS_NAME = "FOV Visibility Occluder Depth";
    private const string MASK_PASS_NAME = "FOV Visibility Mask";
    private const string PASS_NAME = "FOV Overlay";
    private const string VISIBILITY_DEPTH_TEXTURE_NAME = "_FOVVisibilityOccluderDepth";
    private const string VISIBILITY_MASK_TEXTURE_NAME = "_FOVVisibilityMask";
    private const int VISIBILITY_MASK_RESOLUTION_DIVISOR = 2;
    private static readonly int s_visibilityDepthTextureId = Shader.PropertyToID(VISIBILITY_DEPTH_TEXTURE_NAME);
    private static readonly int s_visibilityMaskTextureId = Shader.PropertyToID(VISIBILITY_MASK_TEXTURE_NAME);
    private static readonly int s_visibilityMaskTexelSizeId = Shader.PropertyToID("_FOVVisibilityMask_TexelSize");
    private static readonly int s_viewRadiusPropertyId = Shader.PropertyToID("_ViewRadius");
    private static readonly int s_fovForwardXZPropertyId = Shader.PropertyToID("_FOVForwardXZ");
    private static readonly int s_fovAnglePropertyId = Shader.PropertyToID("_FOVAngle");

    #endregion

    #region Private Fields

    private readonly Material _visibilityMaskMaterial;
    private readonly Material _overlayMaterial;
    private readonly LayerMask _visibilityOccluderLayers;
    private readonly List<ShaderTagId> _depthShaderTagIds = new()
    {
        new ShaderTagId("DepthOnly"),
        new ShaderTagId("DepthNormals"),
        new ShaderTagId("UniversalForwardOnly"),
        new ShaderTagId("UniversalForward"),
        new ShaderTagId("SRPDefaultUnlit"),
        new ShaderTagId("LightweightForward")
    };
    private readonly List<FOVRenderData.FOVMeshRenderEntry> _renderEntries = new();
    private readonly MaterialPropertyBlock _propertyBlock = new();

    #endregion

    #region Constructor

    public FOVOverlayPass(Material visibilityMaskMaterial, Material overlayMaterial, LayerMask visibilityOccluderLayers)
    {
        _visibilityMaskMaterial = visibilityMaskMaterial;
        _overlayMaterial = overlayMaterial;
        _visibilityOccluderLayers = visibilityOccluderLayers.value != 0
            ? visibilityOccluderLayers
            : LayerMask.GetMask("Wall", "MapObject");
        profilingSampler = new ProfilingSampler(PASS_NAME);
    }

    #endregion

    #region Camera Setup

    [System.Obsolete("Use RecordRenderGraph instead.")]
    public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
    {
        ConfigureTarget(
            renderingData.cameraData.renderer.cameraColorTargetHandle,
            renderingData.cameraData.renderer.cameraDepthTargetHandle);
    }

    #endregion

    #region RenderGraph Implementation

    private class DepthPassData
    {
        public RendererListHandle RendererListHandle;
    }

    private class MaskPassData
    {
        public Material VisibilityMaskMaterial;
        public List<FOVRenderData.FOVMeshRenderEntry> RenderEntries;
        public MaterialPropertyBlock PropertyBlock;
    }

    private class OverlayPassData
    {
        public Material OverlayMaterial;
        public TextureHandle VisibilityMask;
        public TextureHandle VisibilityDepth;
        public Vector4 VisibilityMaskTexelSize;
    }

    public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
    {
        if (_visibilityMaskMaterial == null || _overlayMaterial == null || !FOVRenderData.HasFOVMeshData)
        {
            return;
        }

        TextureHandle visibilityDepth = CreateVisibilityDepthTexture(renderGraph, frameData);
        RecordVisibilityDepthPass(renderGraph, frameData, visibilityDepth);

        TextureHandle visibilityMask = CreateVisibilityMaskTexture(renderGraph, frameData);

        using (var builder = renderGraph.AddRasterRenderPass<MaskPassData>(MASK_PASS_NAME, out var passData))
        {
            FOVRenderData.CopyRenderEntries(_renderEntries);
            passData.VisibilityMaskMaterial = _visibilityMaskMaterial;
            passData.RenderEntries = _renderEntries;
            passData.PropertyBlock = _propertyBlock;

            builder.SetRenderAttachment(visibilityMask, 0);
            builder.SetRenderAttachmentDepth(visibilityDepth, AccessFlags.Read);
            builder.SetRenderFunc((MaskPassData data, RasterGraphContext context) =>
            {
                for (int i = 0; i < data.RenderEntries.Count; i++)
                {
                    FOVRenderData.FOVMeshRenderEntry entry = data.RenderEntries[i];
                    PreparePropertyBlock(data.PropertyBlock, entry);
                    context.cmd.DrawMesh(entry.Mesh, entry.VisualMatrix, data.VisibilityMaskMaterial, 0, 0, data.PropertyBlock);
                }
            });
        }

        using (var builder = renderGraph.AddRasterRenderPass<OverlayPassData>(PASS_NAME, out var passData, profilingSampler))
        {
            passData.OverlayMaterial = _overlayMaterial;
            passData.VisibilityMask = visibilityMask;
            passData.VisibilityDepth = visibilityDepth;
            passData.VisibilityMaskTexelSize = CreateVisibilityMaskTexelSize(frameData);

            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            builder.UseTexture(visibilityMask, AccessFlags.Read);
            builder.UseTexture(visibilityDepth, AccessFlags.Read);
            builder.SetRenderAttachment(resourceData.activeColorTexture, 0);
            builder.AllowGlobalStateModification(true);

            builder.SetRenderFunc((OverlayPassData data, RasterGraphContext context) =>
            {
                context.cmd.SetGlobalTexture(s_visibilityMaskTextureId, data.VisibilityMask);
                context.cmd.SetGlobalTexture(s_visibilityDepthTextureId, data.VisibilityDepth);
                context.cmd.SetGlobalVector(s_visibilityMaskTexelSizeId, data.VisibilityMaskTexelSize);
                context.cmd.DrawProcedural(Matrix4x4.identity, data.OverlayMaterial, 0, MeshTopology.Triangles, 3);
            });
        }
    }

    #endregion

    #region Compatibility Execute

    [System.Obsolete("Use RecordRenderGraph instead.")]
    public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
    {
        if (_visibilityMaskMaterial == null || _overlayMaterial == null || !FOVRenderData.HasFOVMeshData)
        {
            return;
        }

        CommandBuffer cmd = CommandBufferPool.Get(PASS_NAME);
        RenderTextureDescriptor descriptor = CreateVisibilityMaskDescriptor(renderingData.cameraData.cameraTargetDescriptor);
        RenderTargetIdentifier visibilityMaskTarget = new(s_visibilityMaskTextureId);
        int visibilityDepthTargetId = s_visibilityDepthTextureId;
        RenderTextureDescriptor depthDescriptor = CreateVisibilityDepthDescriptor(renderingData.cameraData.cameraTargetDescriptor);
        RenderTargetIdentifier visibilityDepthTarget = new(visibilityDepthTargetId);

        cmd.GetTemporaryRT(visibilityDepthTargetId, depthDescriptor, FilterMode.Point);
        CoreUtils.SetRenderTarget(cmd, visibilityDepthTarget);
        cmd.ClearRenderTarget(true, false, Color.clear, 1f);
        context.ExecuteCommandBuffer(cmd);
        cmd.Clear();

        DrawingSettings depthDrawingSettings = CreateDrawingSettings(_depthShaderTagIds, ref renderingData, SortingCriteria.CommonOpaque);
        depthDrawingSettings.perObjectData = PerObjectData.None;
        FilteringSettings depthFilteringSettings = new(RenderQueueRange.opaque, _visibilityOccluderLayers);
        context.DrawRenderers(renderingData.cullResults, ref depthDrawingSettings, ref depthFilteringSettings);

        cmd.GetTemporaryRT(s_visibilityMaskTextureId, descriptor, FilterMode.Bilinear);
        CoreUtils.SetRenderTarget(
            cmd,
            visibilityMaskTarget,
            visibilityDepthTarget);
        cmd.ClearRenderTarget(false, true, Color.black);

        FOVRenderData.CopyRenderEntries(_renderEntries);
        for (int i = 0; i < _renderEntries.Count; i++)
        {
            FOVRenderData.FOVMeshRenderEntry entry = _renderEntries[i];
            PreparePropertyBlock(_propertyBlock, entry);
            cmd.DrawMesh(entry.Mesh, entry.VisualMatrix, _visibilityMaskMaterial, 0, 0, _propertyBlock);
        }

        CoreUtils.SetRenderTarget(
            cmd,
            renderingData.cameraData.renderer.cameraColorTargetHandle,
            renderingData.cameraData.renderer.cameraDepthTargetHandle);
        cmd.SetGlobalTexture(s_visibilityMaskTextureId, visibilityMaskTarget);
        cmd.SetGlobalTexture(s_visibilityDepthTextureId, visibilityDepthTarget);
        cmd.SetGlobalVector(s_visibilityMaskTexelSizeId, CreateVisibilityMaskTexelSize(descriptor));
        cmd.DrawProcedural(Matrix4x4.identity, _overlayMaterial, 0, MeshTopology.Triangles, 3);
        cmd.ReleaseTemporaryRT(s_visibilityMaskTextureId);
        cmd.ReleaseTemporaryRT(visibilityDepthTargetId);
        context.ExecuteCommandBuffer(cmd);
        CommandBufferPool.Release(cmd);
    }

    #endregion

    #region Helper Methods

    private static TextureHandle CreateVisibilityMaskTexture(RenderGraph renderGraph, ContextContainer frameData)
    {
        UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
        RenderTextureDescriptor descriptor = CreateVisibilityMaskDescriptor(cameraData.cameraTargetDescriptor);
        TextureDesc textureDesc = new(descriptor)
        {
            name = VISIBILITY_MASK_TEXTURE_NAME,
            clearBuffer = true,
            clearColor = Color.black,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        return renderGraph.CreateTexture(textureDesc);
    }

    private static TextureHandle CreateVisibilityDepthTexture(RenderGraph renderGraph, ContextContainer frameData)
    {
        UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
        RenderTextureDescriptor descriptor = CreateVisibilityDepthDescriptor(cameraData.cameraTargetDescriptor);
        TextureDesc textureDesc = new(descriptor)
        {
            name = VISIBILITY_DEPTH_TEXTURE_NAME,
            clearBuffer = true,
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };

        return renderGraph.CreateTexture(textureDesc);
    }

    private static RenderTextureDescriptor CreateVisibilityMaskDescriptor(RenderTextureDescriptor cameraDescriptor)
    {
        ApplyVisibilityMaskResolution(ref cameraDescriptor);
        cameraDescriptor.msaaSamples = 1;
        cameraDescriptor.depthStencilFormat = GraphicsFormat.None;
        cameraDescriptor.graphicsFormat = GraphicsFormat.R8_UNorm;
        cameraDescriptor.useMipMap = false;
        cameraDescriptor.autoGenerateMips = false;
        return cameraDescriptor;
    }

    private static RenderTextureDescriptor CreateVisibilityDepthDescriptor(RenderTextureDescriptor cameraDescriptor)
    {
        ApplyVisibilityMaskResolution(ref cameraDescriptor);
        cameraDescriptor.msaaSamples = 1;
        cameraDescriptor.graphicsFormat = GraphicsFormat.None;
        if (cameraDescriptor.depthStencilFormat == GraphicsFormat.None)
        {
            cameraDescriptor.depthStencilFormat = GraphicsFormat.D32_SFloat;
        }

        cameraDescriptor.useMipMap = false;
        cameraDescriptor.autoGenerateMips = false;
        return cameraDescriptor;
    }

    private static void ApplyVisibilityMaskResolution(ref RenderTextureDescriptor descriptor)
    {
        descriptor.width = Mathf.Max(1, descriptor.width / VISIBILITY_MASK_RESOLUTION_DIVISOR);
        descriptor.height = Mathf.Max(1, descriptor.height / VISIBILITY_MASK_RESOLUTION_DIVISOR);
    }

    private static Vector4 CreateVisibilityMaskTexelSize(ContextContainer frameData)
    {
        UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
        RenderTextureDescriptor descriptor = CreateVisibilityMaskDescriptor(cameraData.cameraTargetDescriptor);
        return CreateVisibilityMaskTexelSize(descriptor);
    }

    private static Vector4 CreateVisibilityMaskTexelSize(RenderTextureDescriptor descriptor)
    {
        float width = Mathf.Max(1, descriptor.width);
        float height = Mathf.Max(1, descriptor.height);
        return new Vector4(1f / width, 1f / height, width, height);
    }

    private RendererListHandle CreateVisibilityDepthRendererList(ContextContainer frameData, RenderGraph renderGraph)
    {
        UniversalRenderingData renderingData = frameData.Get<UniversalRenderingData>();
        UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
        UniversalLightData lightData = frameData.Get<UniversalLightData>();
        FilteringSettings filteringSettings = new(RenderQueueRange.opaque, _visibilityOccluderLayers);
        DrawingSettings drawingSettings = RenderingUtils.CreateDrawingSettings(
            _depthShaderTagIds,
            renderingData,
            cameraData,
            lightData,
            cameraData.defaultOpaqueSortFlags);
        drawingSettings.perObjectData = PerObjectData.None;
        RendererListParams rendererListParams = new(renderingData.cullResults, drawingSettings, filteringSettings);
        return renderGraph.CreateRendererList(rendererListParams);
    }

    private void RecordVisibilityDepthPass(RenderGraph renderGraph, ContextContainer frameData, TextureHandle visibilityDepth)
    {
        using (var builder = renderGraph.AddRasterRenderPass<DepthPassData>(DEPTH_PASS_NAME, out var passData))
        {
            passData.RendererListHandle = CreateVisibilityDepthRendererList(frameData, renderGraph);
            builder.UseRendererList(passData.RendererListHandle);
            builder.SetRenderAttachmentDepth(visibilityDepth, AccessFlags.Write);
            builder.SetRenderFunc((DepthPassData data, RasterGraphContext context) =>
            {
                context.cmd.ClearRenderTarget(true, false, Color.clear, 1f);
                context.cmd.DrawRendererList(data.RendererListHandle);
            });
        }
    }

    private static void PreparePropertyBlock(MaterialPropertyBlock propertyBlock, FOVRenderData.FOVMeshRenderEntry entry)
    {
        if (propertyBlock == null)
        {
            return;
        }

        propertyBlock.Clear();
        if (entry.ViewRadius > 0.001f)
        {
            propertyBlock.SetFloat(s_viewRadiusPropertyId, entry.ViewRadius);
        }

        Vector3 forward = entry.Forward;
        propertyBlock.SetVector(s_fovForwardXZPropertyId, new Vector4(forward.x, forward.z, 0f, 0f));
        propertyBlock.SetFloat(s_fovAnglePropertyId, entry.ViewAngle);
    }

    #endregion
}
