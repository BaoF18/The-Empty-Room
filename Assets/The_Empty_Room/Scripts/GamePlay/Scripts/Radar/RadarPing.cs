using UnityEngine;

namespace TER.Radar
{
    public class RadarPing : MonoBehaviour
    {
        [SerializeField] private RadarCategory category = RadarCategory.Item;
        [SerializeField] private string label;

        public RadarCategory Category
        {
            get => category;
            set => category = value;
        }

        public string Label
        {
            get => label;
            set => label = value;
        }

        public Vector3 WorldPosition => transform.position;

        private void OnEnable()
        {
            RadarRegistry.Register(this);
        }

        private void OnDisable()
        {
            RadarRegistry.Unregister(this);
        }
    }
}
