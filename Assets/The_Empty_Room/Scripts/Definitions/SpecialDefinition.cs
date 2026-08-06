using UnityEngine;
namespace TER.Definitions
{
    [CreateAssetMenu(fileName = "SpecialDefinition", menuName = "Scriptable Objects/SpecialDefinition")]
    public class SpecialDefinition : ScriptableObject
    {
        public string Id;

        public GameObject Prefab;
    }

}
