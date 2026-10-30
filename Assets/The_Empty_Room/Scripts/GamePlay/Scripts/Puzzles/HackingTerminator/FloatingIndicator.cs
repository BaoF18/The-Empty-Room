using UnityEngine;

public class FloatingIndicator : MonoBehaviour
{
    public float amplitude = 0.5f; // Height of the bounce
    public float speed = 2f; // Speed of the bounce
    public float rotationSpeed = 50f; // Speed of rotation (optional)

    private Vector3 startPos;

    void Start()
    {
        startPos = transform.localPosition;
    }

    void Update()
    {
        // Bounce up and down using a sine wave
        float newY = startPos.y + Mathf.Sin(Time.time * speed) * amplitude;
        transform.localPosition = new Vector3(startPos.x, newY, startPos.z);

        // Rotate the indicator around the Z-axis
        transform.Rotate(Vector3.forward * rotationSpeed * Time.deltaTime);
    }
}
