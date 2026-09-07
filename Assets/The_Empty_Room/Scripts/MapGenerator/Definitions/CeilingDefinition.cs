using System;
using System.Collections.Generic;
using UnityEngine;

namespace TER.Definitions
{
    [CreateAssetMenu(
        fileName = "CeilingDefinition",
        menuName = "TER/Definitions/Ceiling Definition"
    )]
    public class CeilingDefinition : ScriptableObject
    {
        //==================================================
        // Ceiling Variants
        //==================================================

        [Header("Ceiling Variants")]
        [SerializeField]
        private List<CeilingVariant> variants =
            new List<CeilingVariant>();

        public IReadOnlyList<CeilingVariant> Variants
            => variants;

        //==================================================
        // Get Random Prefab
        //==================================================

        public GameObject GetRandomPrefab(System.Random random)
        {
            if (random == null)
                throw new ArgumentNullException(nameof(random));

            if (
                variants == null ||
                variants.Count == 0)
            {
                return null;
            }

            //==================================================
            // Calculate Total Weight
            //==================================================

            int totalWeight = 0;

            foreach (CeilingVariant variant in variants)
            {
                if (variant == null)
                    continue;

                if (variant.Prefab == null)
                    continue;

                if (variant.Weight <= 0)
                    continue;

                totalWeight += variant.Weight;
            }

            if (totalWeight <= 0)
                return null;

            //==================================================
            // Random Value
            //==================================================

            int value =
                random.Next(
                    0,
                    totalWeight
                );

            //==================================================
            // Find Variant
            //==================================================

            int accumulated = 0;

            foreach (CeilingVariant variant in variants)
            {
                if (variant == null)
                    continue;

                if (variant.Prefab == null)
                    continue;

                if (variant.Weight <= 0)
                    continue;

                accumulated += variant.Weight;

                if (value < accumulated)
                {
                    return variant.Prefab;
                }
            }

            return null;
        }
    }

    //======================================================
    // Ceiling Variant
    //======================================================

    [Serializable]
    public class CeilingVariant
    {
        //==================================================
        // Prefab
        //==================================================

        [SerializeField]
        private GameObject prefab;

        public GameObject Prefab
            => prefab;

        //==================================================
        // Weight
        //==================================================

        [SerializeField]
        [Min(1)]
        private int weight = 1;

        public int Weight
            => weight;
    }
}