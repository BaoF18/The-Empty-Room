using System;
using UnityEngine;
using TER.Interaction;
using TER.Story;
using TER.TDKHOA.NPC;

namespace TER.TDKHOA.PangeaTrade
{
    /// <summary>
    /// Gắn vào khu vực Thang Máy bị hỏng (Lv4ElevatorBroken).
    /// Hỗ trợ cả 2 mốc tương tác chính:
    /// - Mốc 2: Bấm [E] (hoặc bước vào trigger) -> Phát hiện thang máy hỏng (bật cờ, âm thanh lỗi, chống spam).
    /// - Mốc 5: Bấm [E] khi đủ 3 linh kiện và Pangea đứng gần (<=3m) -> Bắt đầu sửa chữa và thoát hiểm.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class ElevatorBrokenTrigger : MonoBehaviour, IInteractable
    {
        [Header("Audio (Mốc 2: Báo hỏng)")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip errorElevatorClip;

        [Header("Settings (Mốc 2: Báo hỏng)")]
        [SerializeField] private bool triggerOnlyOnce = true;
        [Tooltip("Mặc định FALSE: Người chơi phải bấm [E] mới kích hoạt, không tự động kích hoạt khi bước vào trigger")]
        [SerializeField] private bool triggerOnEnter = false;
        private bool hasTriggeredBroken = false;
        private bool isCheckingBroken = false;

        [Header("Subtitle Settings (Khởi đầu phát hiện hỏng)")]
        [Tooltip("Sequence phụ đề ScriptableObject (hỗ trợ voice, gõ chữ)")]
        [SerializeField] private SubtitleSequenceDefinition brokenSubtitleSequence;
        [Tooltip("Nội dung phụ đề thay thế nếu không gán ScriptableObject Sequence")]
        [TextArea(2, 4)]
        [SerializeField] private string fallbackSubtitleText = "Thang máy đã bị chập điện hỏng hoàn toàn... Mình phải tìm ai đó quanh đây giúp đỡ!";
        [Tooltip("Thời gian hiển thị phụ đề fallback (giây)")]
        [SerializeField] private float fallbackSubtitleDuration = 3.5f;

        [Header("Mốc 5: Sửa Thang Máy & Thoát Hiểm (Kéo thả Inspector)")]
        [Tooltip("Script chuyên trách quy trình sửa thang máy của Pangea")]
        [SerializeField] private PangeaElevatorRepairer pangeaRepairer;
        [Tooltip("Điểm đứng của Pangea trước bảng điện thang máy")]
        [SerializeField] private Transform pangeaRepairPoint;
        [Tooltip("Pangea Companion Handler (nếu để trống sẽ tự tìm Pangea trong scene)")]
        [SerializeField] private NPCCompanionHandler companionHandler;
        [SerializeField] private PangeaElevatorHandler elevatorHandler;
        [Tooltip("Đèn xanh bật sáng khi sửa xong")]
        [SerializeField] private GameObject greenLight;
        [Tooltip("Script ElevatorTransition (hoặc ElevatorRepairTransition) trên ElevatorOpen (sẽ bị khóa khi hỏng)")]
        [SerializeField] private ElevatorTransition elevatorTransition;

        [Header("Door Controls (Mở sẵn lúc đầu, bấm E để đóng & thoát sau khi sửa)")]
        [SerializeField] private Transform leftDoor;
        [SerializeField] private Transform rightDoor;
        [SerializeField] private float doorOpenDistance = 0.6f;
        [SerializeField] private float doorCloseSpeed = 0.2f;
        [SerializeField] private float delayAfterClose = 0.5f;
        [Tooltip("Animator mở/đóng cửa thang máy (nếu dùng animator)")]
        [SerializeField] private Animator elevatorDoorAnimator;
        [SerializeField] private AudioClip elevatorFixedClip;

        [Header("Escape Settings (Thoát Hiểm Kết Màn)")]
        [SerializeField] private AudioClip doorCloseClip;
        [SerializeField] private AudioClip elevatorMovingClip;
        [SerializeField] private float movingSoundDuration = 5.0f;

        [Header("Escape Camera Shake Settings")]
        [SerializeField] private float shakeIntensity = 0.05f;
        [SerializeField] private float rotationalShakeIntensity = 1.2f;
        [SerializeField] private float shakeRoughness = 18.0f;

        [Header("Cabin Interior Detection (Escape Only)")]
        [SerializeField] private Vector3 cabinInteriorCenter = new Vector3(0f, 1.15f, 0.50f);
        [SerializeField] private Vector3 cabinInteriorSize = new Vector3(1.75f, 2.40f, 2.25f);
        [SerializeField] private string stepInsidePrompt = "Bước vào bên trong thang máy để thoát hiểm";
        [SerializeField] private string stepInsideMessage = "Hãy bước vào bên trong thang máy để đóng cửa & thoát hiểm!";

        [Header("In-Elevator LED Display")]
        [Tooltip("Optional reference to the ElevatorCabinDisplay component on ElevatorOpen. Auto-found or created at runtime if unassigned.")]
        [SerializeField] private ElevatorCabinDisplay cabinDisplay;

        [Header("Lighting Effects (Chớp tắt khi hỏng, tắt khi sửa, bật lại khi xong)")]
        [Tooltip("Đèn cabin thang máy (Point Light)")]
        [SerializeField] private Light elevatorPointLight;
        [SerializeField] private float flickerMinDelay = 0.05f;
        [SerializeField] private float flickerMaxDelay = 0.35f;

        [Header("Guidance Indicator (Mũi tên chỉ dẫn trước cửa)")]
        [Tooltip("Floating arrow indicator shown in front of the exit elevator until the player inspects it.")]
        [SerializeField] private GameObject floatingIndicator;

        public static bool isElevatorRepaired = false;
        public static bool isFirstCheckCompleted = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            isElevatorRepaired = false;
            isFirstCheckCompleted = false;
        }
        private bool isRepairing = false;
        private bool isEscaping = false;
        private bool sealedByThisInstance = false;
        private GameObject doorwayBarrier;
        private Coroutine flickerCoroutine;
        private Coroutine openDoorsCoroutine;
        private Coroutine escapeShakeCoroutine;
        private Transform cachedCameraTransform;
        private Vector3 cachedOriginalLocalPos;
        private Quaternion cachedOriginalLocalRot;
        private Transform cachedPlayerTransform;
        private ElevatorInteractRelay interactRelay;
        private Vector3 openLeftPos;
        private Vector3 openRightPos;
        private Vector3 closedLeftPos;
        private Vector3 closedRightPos;

        private Transform CabinRoot =>
            leftDoor != null && leftDoor.parent != null
                ? leftDoor.parent
                : (elevatorTransition != null ? elevatorTransition.CabinRoot : transform);

        private bool IsPlayerInsideCabin(GameObject player = null)
        {
            Transform playerTransform = ElevatorTransition.FindActivePlayerTransform(ref cachedPlayerTransform, player);
            return ElevatorTransition.IsPlayerInsideCabinBounds(CabinRoot, cabinInteriorCenter, cabinInteriorSize, playerTransform);
        }

        public string Prompt
        {
            get
            {
                if (isEscaping)
                    return string.Empty;

                if (isElevatorRepaired)
                {
                    if (!IsPlayerInsideCabin())
                    {
                        return string.IsNullOrEmpty(stepInsidePrompt)
                            ? "Bước vào bên trong thang máy để thoát hiểm"
                            : stepInsidePrompt;
                    }

                    return "[E] Đóng cửa thang máy & Thoát hiểm";
                }

                if (isRepairing)
                    return "Pangea đang sửa bảng điện...";

                if (isCheckingBroken)
                    return "Đang kiểm tra thang máy...";

                // Nếu chưa kiểm tra Lần 1 (thang máy đang đóng, chờ ElevatorTransition kiểm tra tiếng động lạ)
                if (!isFirstCheckCompleted)
                    return string.Empty;

                // Kiểm tra Mốc 5: Đã gom đủ 3 linh kiện
                if (PangeaElevatorHandler.IsRepairQuestAccepted)
                {
                    var pangea = GetCompanionHandler();
                    if (pangea != null && pangea.IsCompanionFollowActive)
                    {
                        float dist = Vector3.Distance(transform.position, pangea.transform.position);
                        if (dist <= 5.0f)
                        {
                            return "[E] Bắt đầu sửa thang máy";
                        }
                        else
                        {
                            return "Đang chờ Pangea đi tới...";
                        }
                    }
                }

                // Nếu đã kiểm tra hỏng xong nhưng chưa nhận quest của Pangea
                if (hasTriggeredBroken)
                {
                    return "Thang máy bị hỏng (Hãy tìm sự giúp đỡ)";
                }

                // Mốc 2: Bấm E lần đầu
                return "[E] Kiểm tra thang máy";
            }
        }

        public bool CanInteract(InteractionContext context)
        {
            // Nếu chưa qua Lần 1 (thang máy còn đang đóng), nhường quyền tương tác cho ElevatorTransition
            if (!isFirstCheckCompleted) return false;

            if (isRepairing || isEscaping || isCheckingBroken) return false;
            if (hasTriggeredBroken && !PangeaElevatorHandler.IsRepairQuestAccepted && !isElevatorRepaired) return false;

            if (!isElevatorRepaired && PangeaElevatorHandler.IsRepairQuestAccepted)
            {
                var pangea = GetCompanionHandler();
                if (pangea != null && pangea.IsCompanionFollowActive &&
                    Vector3.Distance(transform.position, pangea.transform.position) > 5.0f)
                {
                    return false;
                }
            }

            return true;
        }

        private void Awake()
        {
            var col = GetComponent<Collider>();
            if (col != null)
                col.isTrigger = true;

            if (audioSource == null)
                audioSource = GetComponent<AudioSource>();

            if (pangeaRepairer == null)
                pangeaRepairer = GetComponent<PangeaElevatorRepairer>() ??
                                 GetComponentInParent<PangeaElevatorRepairer>() ??
                                 GetComponentInChildren<PangeaElevatorRepairer>() ??
                                 FindFirstObjectByType<PangeaElevatorRepairer>();

            // Nếu Green Light bị kéo trùng với Elevator Point Light, không tắt GameObject để đèn còn chớp nháy được
            if (greenLight != null)
            {
                if (elevatorPointLight == null || greenLight != elevatorPointLight.gameObject)
                {
                    greenLight.SetActive(false);
                }
            }

            // Tự động tìm ElevatorTransition nếu chưa gán
            if (elevatorTransition == null)
                elevatorTransition = GetComponentInParent<ElevatorTransition>();

            // Keep doors closed and hand interaction directly to ElevatorBrokenTrigger (skip initial open/shake).
            if (elevatorTransition != null)
            {
                elevatorTransition.StopAllCoroutines();
                elevatorTransition.enabled = false;

                // Attach an active relay on ElevatorOpen so cabin/door rays forward directly to this broken elevator trigger.
                interactRelay = elevatorTransition.GetComponent<ElevatorInteractRelay>();
                if (interactRelay == null)
                    interactRelay = elevatorTransition.gameObject.AddComponent<ElevatorInteractRelay>();
                interactRelay.Bind(this);
                interactRelay.enabled = true;
            }

            // Reset static flags on scene load; doors stay closed until Pangea completes the repair.
            isElevatorRepaired = false;
            isFirstCheckCompleted = true;

            // Match ElevatorTransition door slide direction: prefab (-0.4, +0.4) is closed; (+distance, -distance) is open
            if (leftDoor != null && rightDoor != null)
            {
                closedLeftPos = leftDoor.localPosition;
                closedRightPos = rightDoor.localPosition;

                openLeftPos = new Vector3(closedLeftPos.x + doorOpenDistance, closedLeftPos.y, closedLeftPos.z);
                openRightPos = new Vector3(closedRightPos.x - doorOpenDistance, closedRightPos.y, closedRightPos.z);
            }
        }

        private void OnEnable()
        {
            TER.Flags.GameFlagStore.FlagSet += HandleFlagSet;
        }

        private void OnDisable()
        {
            TER.Flags.GameFlagStore.FlagSet -= HandleFlagSet;
            StopEscapeShake();
        }

        private void OnDestroy()
        {
            if (sealedByThisInstance)
            {
                sealedByThisInstance = false;
                ElevatorTransition.SetExitElevatorSealed(false);
            }
        }

        private void HandleFlagSet(string flag)
        {
            if (flag == "pangea_companion_started")
            {
                hasTriggeredBroken = true;
                HideFloatingIndicator();
                OnFirstCheckDone();
            }
            else if (flag == "elevator_quest_accepted")
            {
                HideFloatingIndicator();
                OnFirstCheckDone();
            }
        }

        private void HideFloatingIndicator()
        {
            if (floatingIndicator != null && floatingIndicator.activeSelf)
            {
                floatingIndicator.SetActive(false);
            }
        }

        private void Update()
        {
            // Safety fallback: complete initial check if doors have already slid past the threshold
            if (!isFirstCheckCompleted && leftDoor != null &&
                Mathf.Abs(leftDoor.localPosition.x - closedLeftPos.x) > 0.2f)
            {
                NotifyFirstCheckCompleted();
            }
        }

        /// <summary>
        /// Gọi khi Lần 1 (kiểm tra tiếng động lạ và mở cửa thang máy) hoàn tất.
        /// Chuyển giao quyền điều khiển cho ElevatorBrokenTrigger để chuẩn bị cho Lần 2.
        /// </summary>
        public static void NotifyFirstCheckCompleted()
        {
            var trigger = FindFirstObjectByType<ElevatorBrokenTrigger>();
            if (trigger != null)
            {
                trigger.OnFirstCheckDone();
            }
            else
            {
                isFirstCheckCompleted = true;
            }
        }

        public void OnFirstCheckDone()
        {
            bool wasCompleted = isFirstCheckCompleted;
            isFirstCheckCompleted = true;

            if (elevatorTransition != null)
            {
                elevatorTransition.enabled = false;
            }

            if (interactRelay != null)
            {
                interactRelay.enabled = true;
            }

            if (!wasCompleted)
            {
                Debug.Log("<color=cyan>[ELEVATOR]</color> Lần 1 hoàn thành (thang máy đã mở). Chuyển sang Lần 2: Tương tác kiểm tra thang máy hỏng để hiện Subtitle!");
            }
        }

        private void Start()
        {
            if (elevatorPointLight == null)
            {
                elevatorPointLight = GetComponentInChildren<Light>();
            }

            // Skip initial ElevatorTransition phase if the repair quest is already accepted
            if (PangeaElevatorHandler.IsRepairQuestAccepted)
            {
                HideFloatingIndicator();
                OnFirstCheckDone();
            }

            // Bắt đầu chớp nháy đèn khi thang máy đang bị hỏng
            if (!isElevatorRepaired && elevatorPointLight != null)
            {
                flickerCoroutine = StartCoroutine(FlickerLightRoutine());
            }
        }

        public void Interact(InteractionContext context)
        {
            // After repair completes, require the player to stand inside the cabin before closing doors and departing.
            if (isElevatorRepaired && !isEscaping)
            {
                if (!IsPlayerInsideCabin(context != null ? context.Player : null))
                {
                    string message = string.IsNullOrEmpty(stepInsideMessage)
                        ? "Hãy bước vào bên trong thang máy để đóng cửa & thoát hiểm!"
                        : stepInsideMessage;
                    StoryFeedback.Notify(context, message);
                    return;
                }

                StartCoroutine(EscapeSequenceRoutine());
                return;
            }

            // Xử lý Mốc 5: Bắt đầu sửa thang máy
            if (PangeaElevatorHandler.IsRepairQuestAccepted && !isElevatorRepaired && !isRepairing)
            {
                var pangea = GetElevatorHandler();
                if (pangea != null)
                {
                    float dist = Vector3.Distance(transform.position, pangea.transform.position);
                    if (dist <= 5.0f)
                    {
                        if (pangeaRepairer == null)
                            pangeaRepairer = GetComponent<PangeaElevatorRepairer>() ??
                                             GetComponentInParent<PangeaElevatorRepairer>() ??
                                             GetComponentInChildren<PangeaElevatorRepairer>() ??
                                             FindFirstObjectByType<PangeaElevatorRepairer>();

                        if (pangeaRepairer != null)
                        {
                            pangeaRepairer.StartRepairProcess(pangea);
                        }
                        else
                        {
                            StartRepairSequence(pangea);
                        }
                        return;
                    }
                }
            }

            // Xử lý Mốc 2: Bấm E phát hiện thang máy hỏng (chạy Subtitle, hết subtitle mới mở pop up Nhiệm vụ 2)
            if (!hasTriggeredBroken && !isCheckingBroken)
            {
                StartCoroutine(InspectBrokenRoutine(context != null ? context.Player : null));
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!triggerOnEnter) return;
            if (hasTriggeredBroken && triggerOnlyOnce) return;
            if (isCheckingBroken) return;

            // Kiểm tra xem có phải Player bước vào không
            if (other.CompareTag("Player") || other.GetComponentInParent<TER.Player.Core.PlayerMovementController>() != null || other.name.Contains("Player"))
            {
                StartCoroutine(InspectBrokenRoutine(other.gameObject));
            }
        }

        private System.Collections.IEnumerator InspectBrokenRoutine(GameObject player = null)
        {
            isCheckingBroken = true;
            HideFloatingIndicator();
            TER.Flags.GameFlagStore.FindActiveStore()?.Set("elevator_broken_found");

            // 1. Âm thanh lỗi chập điện thang máy
            if (audioSource != null && errorElevatorClip != null)
            {
                audioSource.PlayOneShot(errorElevatorClip);
            }

            // 2. Chớp nháy đèn cabin thang máy
            if (elevatorPointLight != null && flickerCoroutine == null)
            {
                flickerCoroutine = StartCoroutine(FlickerLightRoutine());
            }

            // 3. Hiển thị Subtitle
            StorySubtitleUI subtitleUi = null;
            if (player != null)
            {
                subtitleUi = StoryFeedback.EnsureUi(player);
            }
            if (subtitleUi == null)
            {
                subtitleUi = FindFirstObjectByType<StorySubtitleUI>();
            }

            if (brokenSubtitleSequence != null && subtitleUi != null)
            {
                subtitleUi.Play(brokenSubtitleSequence);
                yield return null; // Chờ 1 frame để StorySubtitleUI bắt đầu chạy PlayRoutine
                while (subtitleUi != null && subtitleUi.IsSequencePlaying)
                {
                    yield return null;
                }
            }
            else if (!string.IsNullOrWhiteSpace(fallbackSubtitleText))
            {
                if (subtitleUi != null)
                {
                    subtitleUi.ShowNotice(fallbackSubtitleText);
                }
                else
                {
                    Debug.Log($"<color=cyan>[SUBTITLE]</color> {fallbackSubtitleText}");
                }
                yield return new WaitForSeconds(fallbackSubtitleDuration);
            }

            // 4. KHI SUBTITLE ĐÃ HẾT -> MỚI HOÀN THÀNH M1 VÀ POP UP NHIỆM VỤ THỨ 2!
            isCheckingBroken = false;
            hasTriggeredBroken = true;

            Debug.Log("<color=yellow>[ELEVATOR]</color> Subtitle kết thúc -> Phát hiện thang máy hỏng! (Mốc 2). Kích hoạt pop up Nhiệm vụ 2.");

            FindFirstObjectByType<MissionManager>()?.ReceiveSignal("elevator_broken_found");
        }

        public void CutPowerForRepair()
        {
            // Ensure ElevatorTransition cannot run or interfere once repair begins
            hasTriggeredBroken = true;
            HideFloatingIndicator();
            OnFirstCheckDone();
            if (elevatorTransition != null)
            {
                elevatorTransition.StopAllCoroutines();
            }

            isRepairing = true;
            if (flickerCoroutine != null)
            {
                StopCoroutine(flickerCoroutine);
                flickerCoroutine = null;
            }
            if (elevatorPointLight != null)
            {
                elevatorPointLight.enabled = false;
            }
        }

        private void StartRepairSequence(PangeaElevatorHandler pangea)
        {
            CutPowerForRepair();

            Transform standPoint = pangeaRepairPoint != null ? pangeaRepairPoint : transform;

            pangea.StartElevatorRepair(standPoint, () =>
            {
                OnElevatorRepairCompleted();
            });
        }

        public void OnElevatorRepairCompleted()
        {
            isRepairing = false;
            isElevatorRepaired = true;

            // 2. BẬT LẠI ĐÈN SÁNG BÌNH THƯỜNG khi đã sửa xong
            if (flickerCoroutine != null)
            {
                StopCoroutine(flickerCoroutine);
                flickerCoroutine = null;
            }
            if (elevatorPointLight != null)
            {
                elevatorPointLight.enabled = true;
            }

            if (greenLight != null)
                greenLight.SetActive(true);

            // Smoothly slide doors to the open position if they are not already open
            if (leftDoor != null && rightDoor != null)
            {
                if (openDoorsCoroutine != null)
                    StopCoroutine(openDoorsCoroutine);
                openDoorsCoroutine = StartCoroutine(OpenDoorsRoutine());
            }

            // Phát tín hiệu Signal hoàn thành sửa thang máy cho GameFlagStore và MissionManager (Mốc 5)
            TER.Flags.GameFlagStore.FindActiveStore()?.Set("elevator_repaired");
            FindFirstObjectByType<MissionManager>()?.ReceiveSignal("elevator_repaired");

            if (audioSource != null && elevatorFixedClip != null)
                audioSource.PlayOneShot(elevatorFixedClip);

            Debug.Log("<color=#33FF33>[ELEVATOR]</color> Thang máy đã được sửa hoàn tất! Đèn sáng trở lại, cửa đang mở sẵn, hãy bước vào bên trong và nhấn [E] để đóng cửa thoát hiểm (Mốc 5)!");
        }

        private System.Collections.IEnumerator FlickerLightRoutine()
        {
            while (!isElevatorRepaired && !isRepairing)
            {
                if (elevatorPointLight != null)
                {
                    elevatorPointLight.enabled = !elevatorPointLight.enabled;
                }
                float delay = UnityEngine.Random.Range(flickerMinDelay, flickerMaxDelay);
                yield return new WaitForSeconds(delay);
            }
        }

        private System.Collections.IEnumerator OpenDoorsRoutine()
        {
            while (Vector3.Distance(leftDoor.localPosition, openLeftPos) > 0.001f ||
                   Vector3.Distance(rightDoor.localPosition, openRightPos) > 0.001f)
            {
                leftDoor.localPosition = Vector3.MoveTowards(leftDoor.localPosition, openLeftPos, doorCloseSpeed * Time.deltaTime);
                rightDoor.localPosition = Vector3.MoveTowards(rightDoor.localPosition, openRightPos, doorCloseSpeed * Time.deltaTime);
                yield return null;
            }

            leftDoor.localPosition = openLeftPos;
            rightDoor.localPosition = openRightPos;
            openDoorsCoroutine = null;
        }

        private System.Collections.IEnumerator EscapeSequenceRoutine()
        {
            isEscaping = true;
            if (openDoorsCoroutine != null)
            {
                StopCoroutine(openDoorsCoroutine);
                openDoorsCoroutine = null;
            }
            FindFirstObjectByType<MissionManager>()?.ReceiveSignal("elevator_escaped");
            Debug.Log("<color=yellow>[ELEVATOR]</color> Bắt đầu quy trình thoát hiểm! Đang đóng cửa thang máy...");

            // 1. Âm thanh đóng cửa
            if (audioSource != null && doorCloseClip != null)
            {
                audioSource.PlayOneShot(doorCloseClip);
            }

            if (elevatorDoorAnimator != null)
            {
                elevatorDoorAnimator.SetTrigger("Close");
            }

            // Seal immediately when the player initiates departure so enemies cannot enter or attack through closing doors.
            sealedByThisInstance = true;
            ElevatorTransition.SetExitElevatorSealed(true);

            // 2. Trượt đóng 2 cánh cửa kín lại
            if (leftDoor != null && rightDoor != null)
            {
                ElevatorTransition.EnsureDoorwayBarrier(leftDoor, rightDoor, ref doorwayBarrier, enableSolidCollider: true);

                while (Vector3.Distance(leftDoor.localPosition, closedLeftPos) > 0.001f ||
                       Vector3.Distance(rightDoor.localPosition, closedRightPos) > 0.001f)
                {
                    leftDoor.localPosition = Vector3.MoveTowards(leftDoor.localPosition, closedLeftPos, doorCloseSpeed * Time.deltaTime);
                    rightDoor.localPosition = Vector3.MoveTowards(rightDoor.localPosition, closedRightPos, doorCloseSpeed * Time.deltaTime);
                    yield return null;
                }

                leftDoor.localPosition = closedLeftPos;
                rightDoor.localPosition = closedRightPos;

                // Refresh doorway seal bounds once the doors reach their final closed positions.
                ElevatorTransition.EnsureDoorwayBarrier(leftDoor, rightDoor, ref doorwayBarrier, enableSolidCollider: true);
            }

            yield return new WaitForSeconds(delayAfterClose);

            string destinationScene = elevatorTransition != null ? elevatorTransition.TargetSceneName : string.Empty;
            float rideDuration = Mathf.Max(0.5f, movingSoundDuration);

            // 3. Start camera shake, LED travel indicator, and moving loop sound in this scene before transition.
            StartEscapeShake(rideDuration);

            ElevatorCabinDisplay activeDisplay = cabinDisplay != null
                ? cabinDisplay
                : (elevatorTransition != null ? elevatorTransition.CabinDisplay : ElevatorCabinDisplay.EnsureOn(CabinRoot));
            activeDisplay?.StartTravelDisplay(destinationScene, rideDuration);

            if (audioSource != null && elevatorMovingClip != null)
            {
                if (AudioManager.Instance != null)
                    audioSource.volume = AudioManager.Instance.GetFinalVolume(AudioType.SFX);

                audioSource.clip = elevatorMovingClip;
                audioSource.loop = true;
                audioSource.Play();
            }

            yield return new WaitForSeconds(rideDuration);

            if (audioSource != null && audioSource.isPlaying)
                audioSource.Stop();

            StopEscapeShake();

            // 4. Auto-save for next level, or clear completed-run save when returning to a menu scene so Continue cannot reload inside the exit cabin.
            bool isRunCompleted = string.IsNullOrEmpty(destinationScene)
                || string.Equals(destinationScene, "TestUI", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(destinationScene, "CharSelect", System.StringComparison.OrdinalIgnoreCase);
            var saveSystem = FindFirstObjectByType<TER.TDKHOA.SaveSystem.LocalSaveSystem>();

            if (isRunCompleted)
            {
                if (saveSystem != null)
                    saveSystem.DeleteSaveFile();
                else
                    TER.TDKHOA.SaveSystem.LocalSaveSystem.ClearCompletedRunSave();

                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (saveSystem != null)
            {
                saveSystem.UIButton_SaveGame();
                TER.TDKHOA.SaveSystem.LocalSaveSystem.IsLoadingFromSave = true;
                TER.TDKHOA.SaveSystem.LocalSaveSystem.LoadInventoryOnly = true;
            }

            // 5. Chuyển scene mục tiêu (lấy từ ElevatorTransition)
            if (!string.IsNullOrEmpty(destinationScene) && GameSceneManager.Instance != null)
            {
                GameSceneManager.Instance.LoadScene(destinationScene);
            }
            else
            {
                Debug.Log("<color=green>[ELEVATOR] THOÁT HIỂM THÀNH CÔNG! ĐÃ HOÀN THÀNH MÀN CHƠI!</color>");
            }
        }

        private void StartEscapeShake(float duration)
        {
            StopEscapeShake();
            escapeShakeCoroutine = StartCoroutine(
                ElevatorTransition.RunCameraShakeRoutine(
                    duration,
                    shakeIntensity,
                    rotationalShakeIntensity,
                    shakeRoughness,
                    (cam, origPos, origRot) =>
                    {
                        cachedCameraTransform = cam;
                        cachedOriginalLocalPos = origPos;
                        cachedOriginalLocalRot = origRot;
                    },
                    () =>
                    {
                        cachedCameraTransform = null;
                        escapeShakeCoroutine = null;
                    }));
        }

        private void StopEscapeShake()
        {
            if (escapeShakeCoroutine != null)
            {
                StopCoroutine(escapeShakeCoroutine);
                escapeShakeCoroutine = null;
            }

            ElevatorTransition.RestoreCameraTransform(
                ref cachedCameraTransform,
                cachedOriginalLocalPos,
                cachedOriginalLocalRot);
        }

        private NPCCompanionHandler GetCompanionHandler()
        {
            if (companionHandler != null) return companionHandler;
            companionHandler = FindFirstObjectByType<NPCCompanionHandler>();
            return companionHandler;
        }

        private PangeaElevatorHandler GetElevatorHandler()
        {
            if (elevatorHandler != null) return elevatorHandler;
            elevatorHandler = FindFirstObjectByType<PangeaElevatorHandler>();
            return elevatorHandler;
        }
    }
}
