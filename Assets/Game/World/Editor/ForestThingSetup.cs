using UnityEditor;
using UnityEngine;

namespace DeliveryGame.World.EditorTools
{
    // Gives something people made the realistic surface of ForestThing.shader. Its own colors and maps stay.
    public static class ForestThingSetup
    {
        public enum Skin { Plain, PaintedWood, Cloth, House, Painted }
        public static Material Dress(Material material, Skin skin, float grain = 1)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Game/World/Resources/ForestThing.shader");
            if (!shader) throw new System.IO.FileNotFoundException("ForestThing.shader");
            if (material.shader != shader) material.shader = shader;
            material.SetFloat("_Skin", (float)skin); material.SetFloat("_Grain", grain); EditorUtility.SetDirty(material);
            return material;
        }
    }
}
