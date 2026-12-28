using TMPro;
using UnityEngine;
namespace DeliveryGame.Gameplay
{
    internal sealed class DeliveryLabel
    {
        private readonly TMP_Text tmp;
        private readonly TextMesh legacy;
        public GameObject gameObject => tmp != null ? tmp.gameObject : legacy.gameObject;
        public string text { set { if (tmp != null) tmp.text = value; else { legacy.text = value; Fit(value); } } }
        public Color color { set { if (tmp != null) tmp.color = value; else legacy.color = value; } }
        public DeliveryLabel(TMP_Text value) { tmp = value; }
        private readonly float maxWidth;
        public DeliveryLabel(TextMesh value, float width) { legacy = value; maxWidth = width; }
        // Long house names shrink instead of running past the edge.
        private void Fit(string value)
        {
            legacy.font.RequestCharactersInTexture(value, legacy.fontSize);
            float width = 0;
            foreach (char c in value)
                if (legacy.font.GetCharacterInfo(c, out var info, legacy.fontSize)) width += info.advance * legacy.characterSize * 0.1f;
            legacy.transform.localScale = Vector3.one * (width > maxWidth ? maxWidth / width : 1);
        }
    }
    internal static class DeliveryLabels
    {
        private static Material textMaterial;
        private static Material TextMaterial(Font font)
        {
            if (textMaterial != null) return textMaterial;
            var shader = Resources.Load<Shader>("DeliveryLabel");
            if (shader == null) return font.material;
            textMaterial = new Material(shader) { name = "DeliveryLabel", mainTexture = font.material.mainTexture };
            Font.textureRebuilt += rebuilt => { if (rebuilt == font && textMaterial != null) textMaterial.mainTexture = font.material.mainTexture; };
            return textMaterial;
        }
        public static DeliveryLabel Create(Transform marker, float width, float height)
        {
            var obj = new GameObject("DeliveryLabel");
            obj.transform.SetParent(marker, false);
            // Text front faces local -Z; package/house fronts are +Z.
            obj.transform.localRotation = Quaternion.Euler(0, 180, 0);
            // UGUI includes TMP code, but this project has not imported TMP Essential Resources.
            // Use the built-in font until a usable TMP configuration is available.
            if (Resources.Load<TMP_Settings>("TMP Settings") != null && TMP_Settings.defaultFontAsset != null)
            {
                var text = obj.AddComponent<TextMeshPro>();
                text.rectTransform.sizeDelta = new Vector2(width, height);
                text.alignment = TextAlignmentOptions.Center;
                text.fontSize = 2;
                text.enableAutoSizing = true;
                text.fontSizeMin = 0.5f;
                text.fontSizeMax = 3;
                text.color = Color.black;
                return new DeliveryLabel(text);
            }
            var fallback = obj.AddComponent<TextMesh>();
            fallback.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            fallback.GetComponent<Renderer>().sharedMaterial = TextMaterial(fallback.font);
            fallback.anchor = TextAnchor.MiddleCenter;
            fallback.alignment = TextAlignment.Center;
            fallback.fontSize = 48;
            fallback.characterSize = height / 5;
            fallback.color = new Color(1, 0.93f, 0.75f);
            return new DeliveryLabel(fallback, width);
        }
    }
}
