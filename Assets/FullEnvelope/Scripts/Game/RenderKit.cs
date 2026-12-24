using UnityEngine;
using UnityEngine.Rendering;

namespace FullEnvelope.Game
{
    /// <summary>
    /// The shaders, materials and baked assets the game draws with. Kept as one asset in Resources so
    /// that a build includes them (and only the shader variants they use). Made by ProjectSetup.
    /// </summary>
    public sealed class RenderKit : ScriptableObject
    {
        public Shader airTables, clouds;
        public Material terrain, sky, solid, glass, tree, tarmac, flame, ribbonLit, ribbonLight;
        public Texture3D cloudNoise;
        public VolumeProfile look;
        public Font font;
        public UnityEngine.UIElements.PanelSettings panel;

        private static RenderKit kit;
        public static RenderKit Get => kit != null ? kit : kit = Resources.Load<RenderKit>("RenderKit");
    }
}
