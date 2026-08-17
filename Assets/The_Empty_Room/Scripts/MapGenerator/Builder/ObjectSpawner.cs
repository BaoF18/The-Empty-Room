using UnityEngine;

public class ObjectSpawner : MonoBehaviour
{
    [Header("Spawn Settings")]
    [SerializeField] private GameObject[] spawnObjects;

    [SerializeField] private int minAmount = 3;
    [SerializeField] private int maxAmount = 8;

    [Header("Spawn Area")]
    [SerializeField] private BoxCollider spawnArea;

    [Header("Surface")]
    [SerializeField] private LayerMask surfaceLayer;

    [SerializeField] private float raycastHeight = 10f;

    private Transform spawnedParent;

    private void Awake()
    {
        spawnedParent = transform;
    }

    public void Spawn()
    {
        if (spawnObjects == null || spawnObjects.Length == 0)
        {
            Debug.LogWarning("Spawn Objects is empty!");
            return;
        }

        if (spawnArea == null)
        {
            Debug.LogWarning("Spawn Area is not assigned!");
            return;
        }

        int amount = Random.Range(minAmount, maxAmount + 1);

        for (int i = 0; i < amount; i++)
        {
            SpawnRandomObject();
        }
    }

    private void SpawnRandomObject()
    {
        // Lấy Bounds của BoxCollider
        Bounds bounds = spawnArea.bounds;

        // Random vị trí X/Z
        float x = Random.Range(bounds.min.x, bounds.max.x);
        float z = Random.Range(bounds.min.z, bounds.max.z);

        // Bắn Ray từ trên xuống
        Vector3 rayStart = new Vector3(
            x,
            bounds.max.y + raycastHeight,
            z
        );

        if (Physics.Raycast(
            rayStart,
            Vector3.down,
            out RaycastHit hit,
            raycastHeight * 2f,
            surfaceLayer))
        {
            // Random prefab
            GameObject prefab =
                spawnObjects[Random.Range(0, spawnObjects.Length)];

            // Random rotation
            Quaternion rotation = Quaternion.Euler(
                0f,
                Random.Range(0f, 360f),
                0f
            );

            Instantiate(
                prefab,
                hit.point,
                rotation,
                spawnedParent
            );
        }
    }
}