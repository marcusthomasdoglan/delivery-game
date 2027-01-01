using System.Collections.Generic;
using UnityEngine;

namespace DeliveryGame.Gameplay
{
    // What a player sees in deep water: a warning while he still paddles, then darkness that closes in as the air runs out.
    // The murky water itself is part of ForestHaze.shader.
    // Added to the own player only.
    public sealed class WaterView : MonoBehaviour
    {
        private FirstPersonPlayer player;
        private Texture2D edge;
        private GUIStyle style;
        private float under, lost;

        private void Awake()
        {
            player = GetComponent<FirstPersonPlayer>();
            const int size = 96; edge = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                float u = (x + .5f) / size * 2 - 1, v = (y + .5f) / size * 2 - 1;
                edge.SetPixel(x, y, new Color(1, 1, 1, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.25f, 1.15f, Mathf.Sqrt(u * u + v * v)))));
            }
            edge.Apply();
        }
        private void OnDestroy() { if (edge != null) Destroy(edge); }

        private void Update()
        {
            if (player == null || !player.IsSpawned || !player.IsOwner) { under = lost = 0; return; }
            float eyes = player.EyesUnder; bool dead = player.Life == FirstPersonPlayer.LifeStage.Dead;
            under = Mathf.MoveTowards(under, eyes > 0 ? Mathf.Lerp(.12f, .5f, eyes / 5) : 0, (eyes > 0 ? 5 : 2.2f) * Time.deltaTime);
            lost = Mathf.MoveTowards(lost, eyes > 0 ? dead ? 1 : player.Breathless : 0, (dead ? .7f : 2) * Time.deltaTime);
        }
        // What lies over the picture, from back to front.
        internal IEnumerable<(Texture2D texture, Color color)> Layers()
        {
            if (under <= .001f) yield break;
            yield return (Texture2D.whiteTexture, new Color(.016f, .06f, .046f, under));
            yield return (edge, new Color(0, .008f, .006f, Mathf.Clamp01(.45f + lost * .9f) * Mathf.Clamp01(under * 6)));
            if (lost > .55f) yield return (Texture2D.whiteTexture, new Color(0, .006f, .005f, Mathf.InverseLerp(.55f, 1, lost)));
        }
        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || player == null) return;
            GUI.depth = 20; var full = new Rect(0, 0, Screen.width, Screen.height); var old = GUI.color;
            foreach (var (texture, color) in Layers()) { GUI.color = color; GUI.DrawTexture(full, texture); }
            string text = player.Life == FirstPersonPlayer.LifeStage.Dead ? "" : player.IsSinking ? "You are going under!" : player.IsSwimming ? "You can't swim! Back to the bank!" : "";
            if (text.Length > 0)
            {
                if (style == null) style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 26 };
                GUI.color = new Color(.02f, .03f, .03f, .8f); GUI.Label(new Rect(2, Screen.height * .2f + 2, Screen.width, 50), text, style);
                GUI.color = new Color(.95f, .87f, .74f); GUI.Label(new Rect(0, Screen.height * .2f, Screen.width, 50), text, style);
            }
            GUI.color = old;
        }
    }
}
