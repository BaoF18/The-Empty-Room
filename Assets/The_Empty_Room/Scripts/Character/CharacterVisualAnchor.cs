using System.Collections.Generic;
using UnityEngine;

namespace TER.Player.Character
{
    /// <summary>
    /// Marks the mesh that is swapped, and lists the renderers hidden from the local first-person camera.
    /// </summary>
    public class CharacterVisualAnchor : MonoBehaviour
    {
        [SerializeField] private List<Renderer> firstPersonHiddenParts = new List<Renderer>();

        public IReadOnlyList<Renderer> FirstPersonHiddenParts => firstPersonHiddenParts;
    }
}
