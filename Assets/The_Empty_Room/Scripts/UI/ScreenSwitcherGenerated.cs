using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class MultiScreenSwitcher : MonoBehaviour
{
    [Serializable]
    public struct ScreenMapping
    {
        public string keyBinding;

        public List<GameObject> panelsToEnable;

        public List<GameObject> panelsToDisable;
    }

    public List<ScreenMapping> screenMappings = new List<ScreenMapping>();

    private InputSystem_Actions inputActions;

    private void Awake()
    {
        inputActions = new InputSystem_Actions();
    }

    private void OnEnable()
    {
        if (inputActions != null)
        {
            inputActions.Enable();
            inputActions.Player.SwitchScreen.performed += OnSwitchScreenPressed;
        }
    }

    private void OnDisable()
    {
        if (inputActions != null)
        {
            inputActions.Player.SwitchScreen.performed -= OnSwitchScreenPressed;
            inputActions.Disable();
        }
    }

    private void OnDestroy()
    {
        if (inputActions != null)
        {
            inputActions.Player.SwitchScreen.performed -= OnSwitchScreenPressed;
            inputActions.Disable();
            inputActions.Dispose();
            inputActions = null;
        }
    }

    private void OnSwitchScreenPressed(InputAction.CallbackContext context)
    {
        if (this == null || gameObject == null) return;

        // Lấy tên phím vừa nhấn từ Input System (Ví dụ: "7", "8", "0")
        string keyPressed = context.control.name;

        // Tìm đúng mapping cấu hình cho phím đó
        foreach (var mapping in screenMappings)
        {
            if (mapping.keyBinding.Equals(keyPressed, StringComparison.OrdinalIgnoreCase))
            {
                ExecuteScreenSwitch(mapping);
                break;
            }
        }
    }

    private void ExecuteScreenSwitch(ScreenMapping mapping)
    {
        // 1. TẮT tất cả Panel khai báo trong danh sách panelsToDisable của phím này
        if (mapping.panelsToDisable != null)
        {
            foreach (var panel in mapping.panelsToDisable)
            {
                if (panel != null)
                {
                    panel.SetActive(false);
                }
            }
        }

        // 2. BẬT tất cả Panel khai báo trong danh sách panelsToEnable của phím này
        if (mapping.panelsToEnable != null)
        {
            foreach (var panel in mapping.panelsToEnable)
            {
                if (panel != null)
                {
                    panel.SetActive(true);
                }
            }
        }
    }
}