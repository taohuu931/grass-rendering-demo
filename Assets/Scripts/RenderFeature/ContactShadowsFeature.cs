using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class ContactShadowsFeature : ScriptableRendererFeature
{
    public Material material;

    private ContactShadowsPass pass; 

    public override void Create()
    {
        pass = new ContactShadowsPass(material); //实例化一个 ContactShadowsPass
        pass.renderPassEvent = RenderPassEvent.AfterRenderingOpaques; //定义RenderFeature的插入顺序
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (material != null)
            renderer.EnqueuePass(pass);  //正式添加到渲染管线环节内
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

            var cameraTarget = renderingData.cameraData.renderer.cameraColorTargetHandle;
            if (cameraTarget == null || cameraTarget.rt == null) return;

            var cmd = CommandBufferPool.Get("ContactShadows");
            Blitter.BlitCameraTexture(cmd, cameraTarget, cameraTarget, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store, material, 0);

            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }
    }
}

