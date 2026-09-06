using UnityEngine;

public class VenomController : MonoBehaviour
{
    public float moveSpeed = 5f;       // Tốc độ di chuyển
    public float rotationSpeed = 10f;  // Tốc độ xoay người

    private CharacterController controller;
    private Animator animator;

    void Start()
    {
        // Tự động lấy các Component gắn trên quái vật
        controller = GetComponent<CharacterController>();
        animator = GetComponent<Animator>();
    }

    void Update()
    {
        // 1. Nhận phím điều khiển từ bàn phím (WASD hoặc Phím mũi tên)
        float horizontal = Input.GetAxis("Horizontal");
        float vertical = Input.GetAxis("Vertical");

        Vector3 moveDirection = new Vector3(horizontal, 0f, vertical).normalized;

        // 2. Nếu có bấm phím di chuyển
        if (moveDirection.magnitude >= 0.1f)
        {
            // Bật Animation Walk
            animator.SetBool("IsMoving", true);

            // Xoay nhân vật theo hướng di chuyển
            Quaternion targetRotation = Quaternion.LookRotation(moveDirection);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationSpeed * Time.deltaTime);

            // Di chuyển nhân vật
            controller.Move(moveDirection * moveSpeed * Time.deltaTime);
        }
        else
        {
            // Tắt Animation Walk (quay về Idle)
            animator.SetBool("IsMoving", false);
        }

        // Tác động lực hấp dẫn đơn giản để nhân vật bám sàn
        Vector3 gravity = new Vector3(0, -9.81f, 0);
        controller.Move(gravity * Time.deltaTime);
    }
}