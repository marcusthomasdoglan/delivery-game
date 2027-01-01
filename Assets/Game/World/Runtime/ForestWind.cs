using UnityEngine;

namespace DeliveryGame.World
{
    // Puts the forest shader (wind, moss, realistic surfaces) on runtime copies of the plant materials.
    // The saved material in Resources keeps the instancing variants in player builds.
    internal enum ForestSkin { Plain, Tree, Plant, Carpet, Stone, Wood, Moss, Bamboo, Liana }
    internal static class ForestWind
    {
        private static readonly int Shape = Shader.PropertyToID("_WindShape"), Move = Shader.PropertyToID("_WindMove"), Moss = Shader.PropertyToID("_Moss"), Skin = Shader.PropertyToID("_Skin"),
            Root = Shader.PropertyToID("_RootShape"), Heights = Shader.PropertyToID("_GroundHeights"), See = Shader.PropertyToID("_SeeThrough");
        private static Shader shader;
        private static bool Use(Material material)
        {
            if (shader == null) { var saved = Resources.Load<Material>("ForestWind"); shader = saved != null ? saved.shader : null; }
            if (shader == null || !shader.isSupported) return false;
            if (material.shader != shader) { int queue = material.renderQueue; material.shader = shader; material.renderQueue = queue; }
            material.enableInstancing = true;
            return true;
        }
        // Still below "from" metres and moving fully at "full". A second pair does the same for the distance from the middle.
        internal static void Sway(Material material, float from, float full, float metres, float flutter, float near = 0, float far = 0, bool grass = false)
        {
            if (!Use(material)) return;
            material.SetVector(Shape,new Vector4(from,full,near,far)); material.SetVector(Move,new Vector4(metres,flutter,grass ? 1 : 0,0));
        }
        // What it is made of decides the surface: real bark, wet leaves, stone and so on.
        internal static Material Made(Material material, ForestSkin skin)
        {
            if (Use(material)) material.SetFloat(Skin,(float)skin);
            return material;
        }
        // Moss climbs the sides up to "side" metres and lies on top up to "top" metres.
        internal static void Mossy(Material material, float strength, float side, float top)
        {
            if (Use(material)) material.SetVector(Moss,new Vector4(strength,side,top,0));
        }
        // Makes a plant fade near the eye. Two copies draw the part that fades, see ForestLook.VeilPass: all its leaves mixed, and only the nearest.
        internal const int VeilQueue = 3100;
        internal static Material[] Veil(Material material)
        {
            if (!Use(material)) return null;
            material.SetVector(See,new Vector4(1,0,0,0));
            Material Copy(int turn)
            {
                var copy = new Material(material) { renderQueue = VeilQueue+turn }; copy.SetVector(See,new Vector4(2,0,0,0));
                copy.SetFloat("_SrcBlend",1); copy.SetFloat("_SrcBlendAlpha",1); copy.SetFloat("_DstBlend",1-turn); copy.SetFloat("_DstBlendAlpha",1-turn); copy.SetFloat("_ZWrite",turn);
                return copy;
            }
            return new[] { Copy(0),Copy(1) };
        }
        // Everything below "top" metres follows the ground, given as heights of a square map.
        internal static void Rooted(Material material, float top, float lift, Texture heights, float mapSize)
        {
            if (!Use(material)) return;
            material.SetVector(Root,new Vector4(top,lift,1/mapSize,heights.width)); material.SetTexture(Heights,heights);
        }
    }
}
