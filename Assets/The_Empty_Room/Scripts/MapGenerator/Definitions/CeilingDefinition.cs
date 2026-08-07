using UnityEngine;
namespace TER.Definitions
{
    [CreateAssetMenu(fileName = "CeilingDefinition", menuName = "Scriptable Objects/Ceiling Definition")]
    public class CeilingDefinition : ScriptableObject
    {
        public string Id;

        public GameObject Prefab;

    }
}
