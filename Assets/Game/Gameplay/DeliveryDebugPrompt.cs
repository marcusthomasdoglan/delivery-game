using UnityEngine;
namespace DeliveryGame.Gameplay
{
    [RequireComponent(typeof(PlayerInteraction))]
    public sealed class DeliveryDebugPrompt : MonoBehaviour
    {
        [SerializeField] private bool showPrompt = true;
        [SerializeField] private float feedbackSeconds = 2;
        public bool ShowPrompt { get => showPrompt; set => showPrompt = value; }
        private PlayerInteraction player;
        private HandLight handLight;
        private string feedback;
        private float until;
        private void Awake() { player = GetComponent<PlayerInteraction>(); handLight = GetComponent<HandLight>(); }
        private void OnEnable() { player.LocalFeedback += Feedback; }
        private void OnDisable() { player.LocalFeedback -= Feedback; }
        private void Feedback(string key, string text) { feedback = text; until = Time.unscaledTime + feedbackSeconds; }
        private void OnGUI()
        {
            if (!showPrompt || !player.IsSpawned || !player.IsOwner || player.Player.MenuOpen) return;
            string text = Time.unscaledTime < until ? feedback : player.HasInteractionPrompt ? "E - " + player.InteractionPromptText : "";
            if (text.Length > 0) GUI.Box(new Rect(Screen.width / 2f - 160, Screen.height - 90, 320, 35), text);
            if (player.BoatHint.Length > 0) GUI.Box(new Rect(Screen.width / 2f - 210, Screen.height - 50, 420, 28), player.BoatHint);
            if (handLight != null && handLight.Offer.Length > 0) GUI.Box(new Rect(Screen.width / 2f - 210, Screen.height - 125, 420, 28), handLight.Offer);
        }
    }
}
