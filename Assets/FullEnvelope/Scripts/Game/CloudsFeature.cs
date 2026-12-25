using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace FullEnvelope.Game
{
    /// <summary>Draws the clouds into a small picture, then lays it over the solid things (see Clouds.shader).</summary>
    public sealed class CloudsFeature : ScriptableRendererFeature
    {
        /// <summary>Set by Quality: how much smaller than the screen, how many steps along a line of sight and towards the sun, how far.</summary>
        public static int Shrink = 2, Steps = 64, LightSteps = 5;
        public static float Reach = 90000f;
        /// <summary>How far from the eye they begin, metres: in a cockpit, outside its windows.</summary>
        public static float From;
        public static bool On = true;

        [SerializeField] private Shader shader;
        private Material material;
        private Pass pass;

        public void Use(Shader s) => shader = s;

        public override void Create()
        {
            if (shader != null && material == null) material = CoreUtils.CreateEngineMaterial(shader);
            pass = new Pass { renderPassEvent = RenderPassEvent.BeforeRenderingTransparents };
        }

        protected override void Dispose(bool disposing) { CoreUtils.Destroy(material); material = null; }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData data)
        {
            if (!On || material == null || !Application.isPlaying) return;
            if (data.cameraData.cameraType != CameraType.Game) return;
            pass.material = material;
            pass.ConfigureInput(ScriptableRenderPassInput.Depth);
            renderer.EnqueuePass(pass);
        }

        private sealed class Pass : ScriptableRenderPass
        {
            public Material material;
            private static readonly int SizeId = Shader.PropertyToID("_FE_CloudSize"), StepsId = Shader.PropertyToID("_FE_CloudSteps"), PictureId = Shader.PropertyToID("_FE_CloudPicture");

            private static readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();

            private sealed class Data { public Material material; public TextureHandle small; }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                var camera = frame.Get<UniversalCameraData>();
                if (!resources.cameraDepthTexture.IsValid()) return;
                int w = Mathf.Max(1, camera.cameraTargetDescriptor.width / Shrink), h = Mathf.Max(1, camera.cameraTargetDescriptor.height / Shrink);
                material.SetVector(SizeId, new Vector4(w, h, 1f / w, 1f / h));
                material.SetVector(StepsId, new Vector4(Steps, LightSteps, Reach, From));
                var small = graph.CreateTexture(new TextureDesc(w, h)
                {
                    name = "FE clouds", format = UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat,
                    filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, clearBuffer = false,
                });
                using (var b = graph.AddRasterRenderPass<Data>("Clouds: march", out var d))
                {
                    d.material = material;
                    b.UseTexture(resources.cameraDepthTexture);
                    b.SetRenderAttachment(small, 0, AccessFlags.WriteAll);
                    b.SetRenderFunc(static (Data data, RasterGraphContext c) => c.cmd.DrawProcedural(Matrix4x4.identity, data.material, 0, MeshTopology.Triangles, 3));
                }
                var smooth = graph.CreateTexture(new TextureDesc(w, h)
                {
                    name = "FE clouds, smooth", format = UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat,
                    filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, clearBuffer = false,
                });
                using (var b = graph.AddRasterRenderPass<Data>("Clouds: smooth", out var d))
                {
                    d.material = material;
                    d.small = small;
                    b.UseTexture(small);
                    b.UseTexture(resources.cameraDepthTexture);
                    b.SetRenderAttachment(smooth, 0, AccessFlags.WriteAll);
                    b.SetRenderFunc(static (Data data, RasterGraphContext c) =>
                    {
                        Block.SetTexture(PictureId, data.small);
                        c.cmd.DrawProcedural(Matrix4x4.identity, data.material, 1, MeshTopology.Triangles, 3, 1, Block);
                    });
                }
                using (var b = graph.AddRasterRenderPass<Data>("Clouds: lay", out var d))
                {
                    d.material = material;
                    d.small = smooth;
                    b.UseTexture(smooth);
                    b.UseTexture(resources.cameraDepthTexture);
                    b.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                    b.SetRenderFunc(static (Data data, RasterGraphContext c) =>
                    {
                        Block.SetTexture(PictureId, data.small);
                        c.cmd.DrawProcedural(Matrix4x4.identity, data.material, 2, MeshTopology.Triangles, 3, 1, Block);
                    });
                }
            }
        }
    }
}
