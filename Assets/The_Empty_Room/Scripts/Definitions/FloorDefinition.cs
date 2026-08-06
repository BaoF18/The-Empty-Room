using UnityEngine;

namespace TER.Definitions
{
    [CreateAssetMenu(fileName = "FloorDefinition", menuName = "Scriptable Objects/FloorDefinition")]
    public class FloorDefinition : ScriptableObject
    {
        public string Id;

        public GameObject Prefab;

        public bool Walkable = true;
    }
}