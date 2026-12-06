using System;
using UnityEngine;

[Obsolete("Unused after Mission Journal simplification. Safe to delete when no longer needed.")]
public sealed class SecretSectionVisibility : MonoBehaviour
{
    [SerializeField] private GameObject secretSection;

    private void Awake()
    {
        if (secretSection != null)
            secretSection.SetActive(false);
    }
}
