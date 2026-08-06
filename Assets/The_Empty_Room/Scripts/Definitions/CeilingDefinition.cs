using UnityEngine;
namespace TER.Definitions
{
    [CreateAssetMenu(fileName = "CeilingDefinition", menuName = "Scriptable Objects/CeilingDefinition")]
    public class CeilingDefinition : ScriptableObject
    {
        public string Id;

        public GameObject Prefab;

    }
}
