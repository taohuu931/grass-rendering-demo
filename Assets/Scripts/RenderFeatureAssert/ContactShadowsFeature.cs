using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace RenderFeatureAssert
{
public class ContactShadowsFeature : ScriptableRendererFeature
{
    public Material material;

    private ContactShadowsPass pass;

    public override void Create()
    {
        pass = new ContactShadowsPass(material);
        pass.renderPassEvent = RenderPassEvent.AfterRenderingOpaques;
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (material != null)
            renderer.EnqueuePass(pass);
    }

    private class ContactShadowsPass : ScriptableRenderPass
    {
        private Material material;

        public ContactShadowsPass(Material material)
        {
            this.material = material;
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            if (material == null) return;

            var cmd = CommandBufferPool.Get("ContactShadows");
            var cameraTarget = renderingData.cameraData.renderer.cameraColorTargetHandle;

            Blitter.BlitCameraTexture(cmd, cameraTarget, cameraTarget, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store, material, 0);

            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }
    }
}
}
