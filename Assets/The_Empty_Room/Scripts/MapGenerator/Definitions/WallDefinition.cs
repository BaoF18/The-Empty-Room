using System;
using System.Collections.Generic;
using UnityEngine;

namespace TER.Definitions
{
    [CreateAssetMenu(
        fileName = "WallDefinition",
        menuName = "TER/Definitions/Wall Definition"
    )]
    public class WallDefinition : ScriptableObject
    {
        //==================================================
        // Wall Variants
        //==================================================

        [Header("Wall Variants")]
        [SerializeField]
        private List<WallVariant> variants =
            new List<WallVariant>();

        public IReadOnlyList<WallVariant> Variants
            => variants;

        //==================================================
        // Select Variant
        //==================================================

        public GameObject GetRandomPrefab(System.Random random)
        {
            if (variants == null ||
                variants.Count == 0)
            {
                return null;
            }

            int totalWeight = 0;

            foreach (WallVariant variant in variants)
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
            {
                return null;
            }

            int value =
                random.Next(0, totalWeight);

            int accumulated = 0;

            foreach (WallVariant variant in variants)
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
    // Wall Variant
    //======================================================

    [Serializable]
    public class WallVariant
    {
        [SerializeField]
        private GameObject prefab;

        [SerializeField]
        [Min(1)]
        private int weight = 1;

        public GameObject Prefab
            => prefab;

        public int Weight
            => weight;
    }
}