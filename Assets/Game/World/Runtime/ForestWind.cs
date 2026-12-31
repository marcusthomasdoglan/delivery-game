using UnityEngine;

namespace DeliveryGame.World
{
    // Puts the wind and moss shader on runtime copies of the plant materials.
    // The saved material in Resources keeps the instancing variants in player builds.
    internal static class ForestWind
    {
        private static readonly int Shape = Shader.PropertyToID("_WindShape"), Move = Shader.PropertyToID("_WindMove"), Moss = Shader.PropertyToID("_Moss"),
            Root = Shader.PropertyToID("_RootShape"), Heights = Shader.PropertyToID("_GroundHeights");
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
        // Moss climbs the sides up to "side" metres and lies on top up to "top" metres.
        internal static void Mossy(Material material, float strength, float side, float top)
        {
            if (Use(material)) material.SetVector(Moss,new Vector4(strength,side,top,0));
        }
        // Painted bark or rock on wood and stone, painted leaves. Grain: 0 up, 1 along x, 2 along z.
        internal static void Surface(Material material, float bark, float metres, float leaves, float grain = 0, bool rock = false)
        {
            if (!Use(material)) return;
            var saved = Resources.Load<Material>("ForestWind");
            material.SetTexture("_BarkMap",saved.GetTexture(rock ? "_RockMap" : "_BarkMap")); material.SetTexture("_LeafMap",saved.GetTexture("_LeafMap"));
            material.SetVector("_Detail",new Vector4(bark,metres,leaves,grain));
        }
        // Everything below "top" metres follows the ground, given as heights of a square map.
        internal static void Rooted(Material material, float top, float lift, Texture heights, float mapSize)
        {
            if (!Use(material)) return;
            material.SetVector(Root,new Vector4(top,lift,1/mapSize,heights.width)); material.SetTexture(Heights,heights);
        }
    }
}
