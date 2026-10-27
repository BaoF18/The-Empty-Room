using UnityEngine;

namespace TER.Cheats
{
    public sealed class CheatCodeRunner : MonoBehaviour
    {
        void Update()
        {
            CheatCodes.Poll();
        }
    }
}
