using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace ForLantern.SSSS {
public class SSSSRenderPass : ScriptableRenderPass
{
    private Material compositeMaterial;
    private Material SSSSMaterial;
    private SSSSSettings settings;

    // Shared global SSSS properties.
    // Read by ArtistFriendlyKernel.shader, Compositor.shader and SSSSTransmission.hlsl.
    private static readonly int GlobalNearFarBalanceID = Shader.PropertyToID("_SSSS_NearFarBalance");
    private static readonly int GlobalNearSigmaID = Shader.PropertyToID("_SSSS_NearSigma");
    private static readonly int GlobalFarSigmaID = Shader.PropertyToID("_SSSS_FarSigma");
    private static readonly int GlobalStepCountID = Shader.PropertyToID("_SSSS_StepCount");
    private static readonly int GlobalScatterScaleID = Shader.PropertyToID("_SSSS_ScatterScale");
    private static readonly int GlobalSubsurfaceWeightID = Shader.PropertyToID("_SSSS_SubsurfaceWeight");
    private static readonly int GlobalDepthRejectScaleID = Shader.PropertyToID("_SSSS_DepthRejectScale");
    private static readonly int GlobalDepthRejectPowerID = Shader.PropertyToID("_SSSS_DepthRejectPower");

    // ----- Frame data -----

    private class SSSSFrameData : ContextItem
    {
        public TextureHandle diffuseTexture;
        public TextureHandle processedDiffuseTexture;
        public TextureHandle specularTexture;
        public TextureHandle ambientTexture;
        public TextureHandle ssssDepthTexture;

        public override void Reset()
        {
            diffuseTexture = TextureHandle.nullHandle;
            processedDiffuseTexture = TextureHandle.nullHandle;
            specularTexture = TextureHandle.nullHandle;
            ambientTexture = TextureHandle.nullHandle;
            ssssDepthTexture = TextureHandle.nullHandle;
        }
    }

    // ----- Per-pass data containers -----

    private class MRTPassData
    {
        public RendererListHandle rendererList;
    }

    private class SSSSPassData
    {
        public TextureHandle inputTexture;
        public Material material;
    }

    private class CompositePassData
    {
        public TextureHandle sceneTexture;
        public TextureHandle diffuseTexture;
        public TextureHandle processedDiffuseTexture;
        public TextureHandle specularTexture;
        public TextureHandle ambientTexture;
        public Material compositeMaterial;
    }

    private class FinalBlitPassData
    {
        public TextureHandle sourceTexture;
        public Material blitMaterial;
    }

    // ----- Public API -----

    public SSSSRenderPass(Material ssssMaterial, Material compositeMaterial, SSSSSettings settings)
    {
        this.SSSSMaterial = ssssMaterial;
        this.compositeMaterial = compositeMaterial;
        this.settings = settings;
        
        ConfigureInput(ScriptableRenderPassInput.Depth);
    }

    public void SetMaterials(Material ssssMaterial, Material compositeMaterial)
    {
        this.SSSSMaterial = ssssMaterial;
        this.compositeMaterial = compositeMaterial;
    }

    public void SetSettings(SSSSSettings settings)
    {
        this.settings = settings;
    }

    // ----- Helpers -----

    private void ApplyGlobalSettings()
    {
        // NOTE: these globals are process-wide. With multiple cameras per frame
        // the last camera that records wins. If you need per-camera settings,
        // move these onto MaterialPropertyBlocks and set them inside the render
        // funcs (see notes below).
        Shader.SetGlobalFloat(GlobalNearFarBalanceID, settings.nearFarBalance);
        Shader.SetGlobalVector(GlobalNearSigmaID, settings.nearSigma);
        Shader.SetGlobalVector(GlobalFarSigmaID, settings.farSigma);
        Shader.SetGlobalInt(GlobalStepCountID, settings.sampleCount);
        Shader.SetGlobalFloat(GlobalScatterScaleID, settings.scatterScale);
        Shader.SetGlobalFloat(GlobalSubsurfaceWeightID, settings.subsurfaceWeight);
        Shader.SetGlobalFloat(GlobalDepthRejectScaleID, settings.depthRejectScale);
        Shader.SetGlobalFloat(GlobalDepthRejectPowerID, settings.depthRejectPower);
    }

    // ----- RenderGraph -----

    public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
    {
        // 0) Frame data
        var renderingData = frameData.Get<UniversalRenderingData>();
        var cameraData = frameData.Get<UniversalCameraData>();
        var lightData = frameData.Get<UniversalLightData>();
        var resourceData = frameData.Get<UniversalResourceData>();

        // Bail out early if the camera cannot render (preview, reflection probe, etc.)
        // or if we have nothing to draw into.
        if (!resourceData.activeColorTexture.IsValid())
            return;
            
        if (cameraData.cameraType == CameraType.Preview || cameraData.cameraType == CameraType.Reflection)
            return;

        // 1) Push globals before recording the passes that read them.
        //    ArtistFriendlyKernel.shader reads _SSSS_NearFarBalance / _SSSS_NearSigma /
        //    _SSSS_FarSigma / _SSSS_StepCount / _SSSS_ScatterScale at draw time.
        //    Compositor.shader reads _SSSS_SubsurfaceWeight.
        ApplyGlobalSettings();

        // 2) SSSS working textures. MSAA is forced off because the blur and
        //    composite passes sample these textures directly; MSAA targets cannot
        //    be sampled. horizontalTemp and compositeOutput are transient — they
        //    only live inside this pass and can be aliased by the graph.
        RenderTextureDescriptor desc = cameraData.cameraTargetDescriptor;
        desc.msaaSamples = 1;
        desc.depthBufferBits = 0; // ignored by RenderGraph, kept for clarity
		desc.graphicsFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm;
		
        TextureHandle ambientTexture = UniversalRenderer.CreateRenderGraphTexture(
			renderGraph, desc, "_SSSSAmbientTexture", false
		);
        
        TextureHandle diffuseTexture = UniversalRenderer.CreateRenderGraphTexture(
			renderGraph, desc, "_SSSSDiffuseTexture", false
		);
        
        TextureHandle horizontalTempTexture = UniversalRenderer.CreateRenderGraphTexture(
			renderGraph, desc, "_SSSSHorizontalTempTexture", true
		);
        
        TextureHandle processedDiffuseTexture = UniversalRenderer.CreateRenderGraphTexture(
			renderGraph, desc, "_SSSSProcessedDiffuseTexture", false
		);
		
        TextureHandle specularTexture = UniversalRenderer.CreateRenderGraphTexture(
			renderGraph, desc, "_SSSSSpecularTexture", false
		);
		
        TextureHandle compositeOutputTexture = UniversalRenderer.CreateRenderGraphTexture(
			renderGraph, desc, "_SSSSCompositeOutputTexture", true
		);

		TextureHandle cameraDepthTexture = resourceData.cameraDepthTexture;

		if (!cameraDepthTexture.IsValid())
		{
			Debug.LogError("SSSS: Camera depth texture is not valid.");
			return;
		}

        // Publish the MRT textures for later passes this frame.
		var customData = frameData.GetOrCreate<SSSSFrameData>();

        customData.ambientTexture = ambientTexture;
        customData.diffuseTexture = diffuseTexture;
        customData.processedDiffuseTexture = processedDiffuseTexture;
        customData.specularTexture = specularTexture;

        // =================================================================
        // 3) MRT pass — render SSSS-layer geometry into diffuse/specular/ambient
        // =================================================================
        using (var builder = renderGraph.AddRasterRenderPass<MRTPassData>("SSSSMRTPass", out var passData))
        {
            var shaderTag = new ShaderTagId("UniversalForward");
            var sortFlags = cameraData.defaultOpaqueSortFlags;

            // Prefer a serialized LayerMask over a hard-coded layer name.
            var filtering = new FilteringSettings(RenderQueueRange.opaque, settings.ssssLayerMask);
            
            var drawingSettings = RenderingUtils.CreateDrawingSettings(
				shaderTag, renderingData, cameraData, lightData, sortFlags
			);
            
            var rendererListParams = new RendererListParams(renderingData.cullResults, drawingSettings, filtering);

            passData.rendererList = renderGraph.CreateRendererList(rendererListParams);
            builder.UseRendererList(passData.rendererList);

            // MRT bindings: SV_Target0=diffuse, SV_Target1=specular, SV_Target2=ambient
            builder.SetRenderAttachment(diffuseTexture, 0);
            builder.SetRenderAttachment(specularTexture, 1);
            builder.SetRenderAttachment(ambientTexture, 2);

            // Read-only depth: SSSS-layer shaders only depth-test; they should
            // not write depth. Change to ReadWrite only if any of them use ZWrite On.
            builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.Read);

            builder.SetRenderFunc(static (MRTPassData data, RasterGraphContext ctx) =>
            {
                ctx.cmd.ClearRenderTarget(false, true, Color.clear);
                ctx.cmd.DrawRendererList(data.rendererList);
            });
        }

        // =================================================================
        // 4a) Horizontal blur — diffuse -> horizontalTemp
        //     ArtistFriendlyKernel.shader reads _BlitTexture, NOT _MainTex.
        //     Blitter.BlitTexture binds _BlitTexture itself, so no manual
        //     SetTexture call is needed (and the old one was a no-op).
        // =================================================================
        using (var builder = renderGraph.AddRasterRenderPass<SSSSPassData>("SSSSHorizontalPass", out var passData))
        {
            passData.inputTexture = diffuseTexture;
            passData.material = SSSSMaterial;

            builder.UseTexture(passData.inputTexture, AccessFlags.Read);
            builder.UseTexture(resourceData.cameraDepthTexture, AccessFlags.Read);
            builder.SetRenderAttachment(horizontalTempTexture, 0);

            builder.SetRenderFunc(static (SSSSPassData data, RasterGraphContext ctx) =>
            {
                Blitter.BlitTexture(ctx.cmd, data.inputTexture, new Vector4(1, 1, 0, 0), data.material, 0);
            });
        }

        // =================================================================
        // 4b) Vertical blur — horizontalTemp -> processedDiffuse
        // =================================================================
        using (var builder = renderGraph.AddRasterRenderPass<SSSSPassData>("SSSSVerticalPass", out var passData))
        {
            passData.inputTexture = horizontalTempTexture;
            passData.material = SSSSMaterial;

            builder.UseTexture(passData.inputTexture, AccessFlags.Read);
			builder.UseTexture(resourceData.cameraDepthTexture, AccessFlags.Read);
            builder.SetRenderAttachment(processedDiffuseTexture, 0);

            builder.SetRenderFunc(static (SSSSPassData data, RasterGraphContext ctx) =>
            {
                Blitter.BlitTexture(ctx.cmd, data.inputTexture, new Vector4(1, 1, 0, 0), data.material, 1);
            });
        }

        // =================================================================
        // 5) Composite — scene + processed diffuse + specular + ambient -> compositeOutput
        //    We sample activeColorTexture as _SceneTex, so we cannot also write
        //    to it in this pass. Stage the result into compositeOutputTexture
        //    and copy back in pass 6.
        // =================================================================
        using (var builder = renderGraph.AddRasterRenderPass<CompositePassData>("SSSSCompositePass", out var cpData))
        {
            cpData.sceneTexture = resourceData.activeColorTexture;
            cpData.diffuseTexture = customData.diffuseTexture;
            cpData.processedDiffuseTexture = customData.processedDiffuseTexture;
            cpData.specularTexture = customData.specularTexture;
            cpData.ambientTexture = customData.ambientTexture;
            cpData.compositeMaterial = compositeMaterial;

            builder.UseTexture(cpData.sceneTexture, AccessFlags.Read);
            builder.UseTexture(cpData.diffuseTexture, AccessFlags.Read);
            builder.UseTexture(cpData.processedDiffuseTexture, AccessFlags.Read);
            builder.UseTexture(cpData.specularTexture, AccessFlags.Read);
            builder.UseTexture(cpData.ambientTexture, AccessFlags.Read);

            builder.SetRenderAttachment(compositeOutputTexture, 0);

            builder.SetRenderFunc(static (CompositePassData data, RasterGraphContext ctx) =>
            {
                data.compositeMaterial.SetTexture("_SceneTex", data.sceneTexture);
                data.compositeMaterial.SetTexture("_DiffuseTex", data.diffuseTexture);
                data.compositeMaterial.SetTexture("_ProcessedDiffuseTex", data.processedDiffuseTexture);
                data.compositeMaterial.SetTexture("_SpecularTex", data.specularTexture);
                data.compositeMaterial.SetTexture("_AmbientTex", data.ambientTexture);
                Blitter.BlitTexture(ctx.cmd, data.sceneTexture, new Vector4(1, 1, 0, 0), data.compositeMaterial, 0);
            });
        }

        // =================================================================
        // 6) Final blit — compositeOutput -> activeColorTexture
        //    Compositor.shader pass 1 is CopyFrag, a pure _BlitTexture copy.
        // =================================================================
        using (var builder = renderGraph.AddRasterRenderPass<FinalBlitPassData>("SSSSFinalBlitPass", out var cpData))
        {
            cpData.sourceTexture = compositeOutputTexture;
            cpData.blitMaterial = compositeMaterial;

            builder.UseTexture(cpData.sourceTexture, AccessFlags.Read);
            builder.SetRenderAttachment(resourceData.activeColorTexture, 0);

            builder.SetRenderFunc(static (FinalBlitPassData data, RasterGraphContext ctx) =>
            {
                Blitter.BlitTexture(ctx.cmd, data.sourceTexture, new Vector4(1, 1, 0, 0), data.blitMaterial, 1);
            });
        }
    }

    public void Dispose()
    {
        // RenderGraph owns the textures. Materials / settings are owned by the
        // ScriptableRendererFeature and should be disposed there.
    }
}}
