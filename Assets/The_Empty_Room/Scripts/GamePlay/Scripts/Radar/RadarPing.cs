using UnityEngine;

namespace TER.Radar
{
    public class RadarPing : MonoBehaviour
    {
        [SerializeField] private RadarCategory category = RadarCategory.Item;
        [SerializeField] private string label;
        [Tooltip("Để trống thì radar dùng icon theo Category trên RadarDisplay.")]
        [SerializeField] private Sprite icon;
        [Tooltip("0 = dùng Dot Size của RadarDisplay.")]
        [SerializeField] private float iconSize;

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

        public Sprite Icon
        {
            get => icon;
            set => icon = value;
        }

        public float IconSize
        {
            get => iconSize;
            set => iconSize = value;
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
