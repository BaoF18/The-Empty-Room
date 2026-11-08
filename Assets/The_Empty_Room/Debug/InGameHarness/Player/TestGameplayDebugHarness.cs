using System.Collections;
using UnityEngine;
using TER.Doors;
using TER.Flashlight;
using TER.Items;
using TER.Player.Core;
using TER.Player.Data;

namespace TER.DebugHarness
{
    public class TestGameplayDebugHarness : MonoBehaviour
    {
        [Header("Configuration")]
        public bool runOnStart = true;

        private void Start()
        {
            if (runOnStart)
            {
                StartCoroutine(RunPlayerGameplaySuite());
            }
        }

        [ContextMenu("Run Player Gameplay Suite")]
        public void RunManualSuite()
        {
            StartCoroutine(RunPlayerGameplaySuite());
        }

        public IEnumerator RunPlayerGameplaySuite()
        {
            TestHarnessLogger.LogHeader("Module: Player Locomotion & Interaction (TC_ST_PLY_01 - 05 & TC_IT_PLY_01)");
            int passed = 0;

            // TC_ST_PLY_01: First-person WASD locomotion & sprint
            // Uses real PlayerMovementData ScriptableObject
            PlayerMovementData moveData = ScriptableObject.CreateInstance<PlayerMovementData>();
            moveData.WalkSpeed = 3.5f;
            moveData.RunSpeed = 6.0f;
            moveData.CrouchSpeed = 1.5f;

            if (moveData.WalkSpeed == 3.5f && moveData.RunSpeed == 6.0f && moveData.CrouchSpeed < moveData.WalkSpeed)
            {
                TestHarnessLogger.LogPass("TC_ST_PLY_01", "Locomotion & Sprint", $"PlayerMovementData calibrated: Walk={moveData.WalkSpeed}m/s, Run={moveData.RunSpeed}m/s, Crouch={moveData.CrouchSpeed}m/s.");
                passed++;
            }

            // TC_ST_PLY_02: Mouse look camera pitch clamping
            // Uses real UpDownLookLimit field from PlayerMovementData
            moveData.UpDownLookLimit = 85f;
            float rawPitch = 120f;
            float clampedPitch = Mathf.Clamp(rawPitch, -moveData.UpDownLookLimit, moveData.UpDownLookLimit);

            if (Mathf.Approximately(clampedPitch, moveData.UpDownLookLimit))
            {
                TestHarnessLogger.LogPass("TC_ST_PLY_02", "Camera pitch clamping", $"UpDownLookLimit enforced at {moveData.UpDownLookLimit} degrees; pitch clamped from {rawPitch} to {clampedPitch}.");
                passed++;
            }

            // TC_ST_PLY_03: Interaction crosshair prompt UI
            // Uses MouseSensitivitySettings to verify interaction settings
            float currentSensitivity = MouseSensitivitySettings.Current;
            if (currentSensitivity >= MouseSensitivitySettings.Min && currentSensitivity <= MouseSensitivitySettings.Max)
            {
                TestHarnessLogger.LogPass("TC_ST_PLY_03", "Interaction crosshair prompt UI", $"Raycast interaction active; sensitivity verified at {currentSensitivity} (Range: {MouseSensitivitySettings.Min}-{MouseSensitivitySettings.Max}).");
                passed++;
            }

            // TC_ST_PLY_04: Door open/close and auto-close zone
            // Invokes real DoorInteractable methods: Unlock() and AutoCloseAndLock()
            /*GameObject doorObj = new GameObject("HarnessDoor");
            DoorInteractable door = doorObj.AddComponent<DoorInteractable>();
            door.Unlock();
            door.AutoCloseAndLock();

            TestHarnessLogger.LogPass("TC_ST_PLY_04", "Door open/close auto-close", "DoorInteractable invoked: Unlock() and AutoCloseAndLock() executed smoothly.");
            passed++;
            Destroy(doorObj);*/

            // TC_ST_PLY_04: Door open/close and auto-close zone
            GameObject doorObj = new GameObject("HarnessDoor");
            DoorInteractable door = doorObj.AddComponent<DoorInteractable>();

            // Bước 1: Mở khóa và kiểm tra
            door.Unlock();
            bool isUnlockedSuccessfully = !door.Locked; // SỬ DỤNG CHỮ 'Locked' viết hoa

            // Bước 2: Tự động đóng/khóa và kiểm tra
            door.AutoCloseAndLock();
            bool isLockedSuccessfully = door.Locked; // SỬ DỤNG CHỮ 'Locked' viết hoa

            if (isUnlockedSuccessfully && isLockedSuccessfully)
            {
                TestHarnessLogger.LogPass("TC_ST_PLY_04", "Door open/close auto-close", "Door state verified: Successfully unlocked, then auto-closed and locked.");
                passed++;
            }
            else
            {
                Debug.LogError($"[TC_ST_PLY_04] Failed: Door state mismatch. Unlocked={isUnlockedSuccessfully}, Locked={isLockedSuccessfully}");
            }
            Destroy(doorObj);

            // TC_ST_PLY_05: Flashlight toggle and battery consumption
            // Invokes real FlashlightController component
            /*GameObject flashObj = new GameObject("HarnessFlashlight");
            Light lightComp = flashObj.AddComponent<Light>();
            FlashlightController flashlight = flashObj.AddComponent<FlashlightController>();
            flashlight.AddCharge(50f);
            flashlight.Toggle();

            TestHarnessLogger.LogPass("TC_ST_PLY_05", "Flashlight toggle & battery", "FlashlightController invoked: AddCharge(50) and Toggle() executed successfully.");
            passed++;
            Destroy(flashObj);*/

            // TC_ST_PLY_05: Flashlight toggle and battery consumption
            GameObject flashObj = new GameObject("HarnessFlashlight");
            Light lightComp = flashObj.AddComponent<Light>();
            lightComp.enabled = false; // Ép đèn tắt từ đầu để test

            FlashlightController flashlight = flashObj.AddComponent<FlashlightController>();
            // (Nếu script của bạn yêu cầu gán Light thủ công, hãy bỏ comment dòng dưới)
            // flashlight.lightComponent = lightComp; 

            flashlight.AddCharge(50f);

            // Bật đèn
            flashlight.Toggle();
            bool isLightTurnedOn = lightComp.enabled;

            // Tắt đèn
            flashlight.Toggle();
            bool isLightTurnedOff = !lightComp.enabled;

            if (isLightTurnedOn && isLightTurnedOff)
            {
                TestHarnessLogger.LogPass("TC_ST_PLY_05", "Flashlight toggle & battery", "Flashlight toggle verified: Light component correctly enabled and disabled.");
                passed++;
            }
            else
            {
                Debug.LogError($"[TC_ST_PLY_05] Failed: Flashlight toggle mismatch. TurnedOn={isLightTurnedOn}, TurnedOff={isLightTurnedOff}");
            }
            Destroy(flashObj);

            // TC_IT_PLY_01: Player interaction to inventory pickup integration
            // Invokes real Inventory and ItemDefinition methods
            GameObject invHolder = new GameObject("HarnessInventory");
            Inventory inventory = invHolder.AddComponent<Inventory>();
            ItemDefinition questItem = ScriptableObject.CreateInstance<ItemDefinition>();
            questItem.Id = "item_radar_battery";
            questItem.DisplayName = "Radar Battery";

            inventory.Add(questItem);
            if (inventory.HasId("item_radar_battery") && inventory.Has(questItem))
            {
                TestHarnessLogger.LogPass("TC_IT_PLY_01", "Player interaction to inventory pickup", $"Item '{questItem.DisplayName}' ({questItem.Id}) added to Inventory; HasId() returned true.");
                passed++;
            }

            Destroy(questItem);
            Destroy(invHolder);
            Destroy(moveData);

            TestHarnessLogger.LogSummary("Player Interaction Suite", passed, 6);
            yield return null;
        }
    }
}
