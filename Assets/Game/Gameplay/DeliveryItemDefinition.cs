using UnityEngine;
namespace DeliveryGame.Gameplay
{
    [CreateAssetMenu(menuName = "Delivery Game/Delivery item")]
    public sealed class DeliveryItemDefinition : ScriptableObject
    {
        [SerializeField] private string displayName = "Sealed crate";
        [SerializeField] private GameObject visualPrefab = null;
        [SerializeField, Min(0)] private float weight = 1;
        [SerializeField, Min(0)] private int value = 25;
        public string DisplayName => displayName;
        public GameObject VisualPrefab => visualPrefab;
        public float Weight => Mathf.Max(0, weight);
        public int Value => value;
    }
}
