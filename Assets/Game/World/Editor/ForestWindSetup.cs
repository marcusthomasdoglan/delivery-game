using UnityEditor;
using UnityEngine;

namespace DeliveryGame.World.EditorTools
{
    // Saves the material that brings the wind shader, with instancing, into player builds.
    public static class ForestWindSetup
    {
        private const string Folder = "Assets/Game/World/Resources/";
        [MenuItem("Delivery Game/World/Save ground cover and wind material")]
        public static void Save()
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(Folder+"ForestWind.shader");
            var material = AssetDatabase.LoadAssetAtPath<Material>(Folder+"ForestWind.mat");
            if (!material) AssetDatabase.CreateAsset(material = new Material(shader),Folder+"ForestWind.mat");
            material.shader = shader; material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            var settings = AssetDatabase.LoadAssetAtPath<RainforestMapSettings>(RainforestSetup.SettingsPath);
            RainforestSetup.SaveGroundCover(settings);
            EditorUtility.SetDirty(settings); AssetDatabase.SaveAssets();
        }
    }
}
