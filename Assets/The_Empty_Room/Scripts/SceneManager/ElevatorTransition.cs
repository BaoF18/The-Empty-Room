using System.Collections;
using System.Collections.Generic;
using TER.Combat;
using TER.Interaction;
using TER.Story;
using Unity.Netcode;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.AI;

public class ElevatorTransition : MonoBehaviour, IInteractable
{
    [Header("Scene Settings")]
    [SerializeField] private string targetSceneName;

    public string TargetSceneName => targetSceneName;

    [Header("Door References")]
    [SerializeField] private Transform leftDoor;
    [SerializeField] private Transform rightDoor;

    [Header("Door Movement Settings")]
    [SerializeField] private float movingDistance = 0.6f;
    [SerializeField] private float closeSpeed = 2.0f;
    [SerializeField] private float delayAfterClose = 0.5f;
    [SerializeField] private float delayAfterOpen = 5f;

    [Header("Light")]
    [SerializeField] private List<Light> elevatorLights;
    [SerializeField] private float lightFlashDuration = 0.2f;
    [SerializeField] private int flashCount = 3;
    [SerializeField] private float minLightOffDuration = 0.4f;
    [SerializeField] private float maxLightOffDuration = 3.0f;

    [Header("Lock & Completion")]
    [SerializeField] private InteractionGate requirement;
    [SerializeField] private bool locked;
    [Tooltip("Flag / Signal sẽ được bật khi sử dụng thang máy thành công (dùng để hoàn thành Task).")]
    [SerializeField] private string usedFlag;

    [Header("Elevator Audio Settings")]
    [SerializeField] private AudioSource elevatorAudioSource;

    [Header("Door Close Audio Config")]
    [SerializeField] private AudioClip doorCloseSound;
    [SerializeField] private AudioType doorCloseAudioType = AudioType.SFX; // Dropdown chọn loại âm thanh


    [Header("Elevator Loop Audio Config")]
    [SerializeField] private AudioClip elevatorMovingLoopSound;
    [SerializeField] private AudioClip elevatorErrorLoopSound;
    [SerializeField] private AudioType movingLoopAudioType = AudioType.SFX; // Dropdown chọn loại âm thanh
    [SerializeField] private float movingSoundDuration = 3.0f;

    [Header("Camera Shake Settings")]
    [Tooltip("Thời gian rung lắc camera (mặc định khoảng 5s)")]
    [SerializeField] private float shakeDuration = 5.0f;
    [Tooltip("Độ mạnh rung lắc vị trí camera")]
    [SerializeField] private float shakeIntensity = 0.04f;
    [Tooltip("Độ mạnh rung lắc góc xoay camera (độ)")]
    [SerializeField] private float rotationalShakeIntensity = 1.2f;
    [Tooltip("Tần số rung lắc / độ giật cạ quẹt (tần số càng cao rung càng dồn dập)")]
    [SerializeField] private float shakeRoughness = 25.0f;

    [Header("Elevator Open/Close Settings")]
    [SerializeField] private bool isOpen = false;
    [Tooltip("Automatically open arrival (entry) elevator doors shortly after scene load without requiring E.")]
    [SerializeField] private bool autoOpenOnArrival = true;
    [Tooltip("Short delay before arrival elevator doors begin opening after the scene loads.")]
    [SerializeField] private float arrivalOpenDelay = 0.8f;
    [Tooltip("Prompt shown when this elevator has already been used.")]
    [SerializeField] private string usedPrompt = "Thang máy đã sử dụng — Hãy đi tìm thang máy Exit";
    [Tooltip("Notification shown if the player interacts again with an already-used elevator.")]
    [SerializeField] private string usedMessage = "Thang máy này đã sử dụng rồi. Hãy đi tìm thang máy Exit!";

    [Header("Cabin Interior Detection")]
    [Tooltip("Require the player to stand inside the elevator cabin before departing.")]
    [SerializeField] private bool requirePlayerInsideToDepart = true;
    [SerializeField] private Vector3 cabinInteriorCenter = new Vector3(0f, 1.15f, 0.50f);
    [SerializeField] private Vector3 cabinInteriorSize = new Vector3(1.75f, 2.40f, 2.25f);
    [SerializeField] private string stepInsidePrompt = "Hãy bước vào bên trong thang máy";
    [SerializeField] private string stepInsideMessage = "Hãy bước vào bên trong thang máy để khởi hành!";

    [Header("In-Elevator LED Display")]
    [Tooltip("Optional reference to the ElevatorCabinDisplay component on this elevator. Auto-found or created at runtime if unassigned.")]
    [SerializeField] private ElevatorCabinDisplay cabinDisplay;

    public static readonly Vector3 DefaultCabinInteriorCenter = new Vector3(0f, 1.15f, 0.50f);
    public static readonly Vector3 DefaultCabinInteriorSize = new Vector3(1.75f, 2.40f, 2.25f);

    public Transform CabinRoot => leftDoor != null && leftDoor.parent != null ? leftDoor.parent : transform;
    public ElevatorCabinDisplay CabinDisplay => cabinDisplay != null ? cabinDisplay : (cabinDisplay = ElevatorCabinDisplay.EnsureOn(CabinRoot));

    private Coroutine cameraShakeCoroutine;
    private Transform cachedCameraTransform;
    private Vector3 cachedOriginalLocalPos;
    private Quaternion cachedOriginalLocalRot;
    private Transform cachedPlayerTransform;
    
    private bool isTransitioning = false;
    private bool isUsed = false;
    private ElevatorRepairTransition repairExtension;
    private bool sealedByThisInstance = false;
    private GameObject doorwayBarrier;
    Vector3 leftTargetPos;
    Vector3 rightTargetPos;

    /// <summary>
    /// True while any exit elevator has begun sealing/closing its doors to depart the level.
    /// </summary>
    public static bool IsAnyExitElevatorSealed { get; private set; }

    /// <summary>
    /// Broadcast whenever <see cref="IsAnyExitElevatorSealed"/> changes state.
    /// </summary>
    public static event System.Action<bool> ExitElevatorSealChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticSealState()
    {
        IsAnyExitElevatorSealed = false;
        ExitElevatorSealChanged = null;
    }

    public static void SetExitElevatorSealed(bool sealedState)
    {
        if (IsAnyExitElevatorSealed == sealedState)
            return;

        IsAnyExitElevatorSealed = sealedState;
        ExitElevatorSealChanged?.Invoke(sealedState);
    }

    /// <summary>
    /// Creates or refreshes an invisible doorway barrier aligned to the elevator doors.
    /// Carves the NavMesh immediately to keep NavMeshAgent enemies out, and optionally enables a solid Wall collider once closed.
    /// </summary>
    public static void EnsureDoorwayBarrier(
        Transform leftDoorTransform,
        Transform rightDoorTransform,
        ref GameObject barrier,
        bool enableSolidCollider)
    {
        if (leftDoorTransform == null || rightDoorTransform == null)
            return;

        Transform parent = leftDoorTransform.parent != null ? leftDoorTransform.parent : leftDoorTransform;

        if (!TryComputeDoorwayLocalBounds(parent, leftDoorTransform, rightDoorTransform, out Bounds localBounds))
        {
            Vector3 midpoint = (leftDoorTransform.localPosition + rightDoorTransform.localPosition) * 0.5f;
            localBounds = new Bounds(midpoint + Vector3.up * 1.25f, new Vector3(2.0f, 2.5f, 0.6f));
        }

        Vector3 localSize = localBounds.size;
        Vector3 parentScale = parent.lossyScale;
        float absScaleX = Mathf.Max(0.01f, Mathf.Abs(parentScale.x));
        float absScaleY = Mathf.Max(0.01f, Mathf.Abs(parentScale.y));
        float absScaleZ = Mathf.Max(0.01f, Mathf.Abs(parentScale.z));

        // Enforce minimum world thickness along the thinner of Y/Z so fast NavMeshAgents cannot tunnel through.
        float worldY = localSize.y * absScaleY;
        float worldZ = localSize.z * absScaleZ;
        if (worldZ <= worldY)
        {
            localSize.z = Mathf.Max(localSize.z, 0.6f / absScaleZ);
            localSize.y = Mathf.Max(localSize.y, 2.2f / absScaleY);
        }
        else
        {
            localSize.y = Mathf.Max(localSize.y, 0.6f / absScaleY);
            localSize.z = Mathf.Max(localSize.z, 2.2f / absScaleZ);
        }
        localSize.x = Mathf.Max(localSize.x, 1.4f / absScaleX);

        if (barrier == null)
        {
            barrier = new GameObject("ElevatorDoorwaySeal");
            barrier.transform.SetParent(parent, false);

            int wallLayer = LayerMask.NameToLayer("Wall");
            if (wallLayer >= 0)
                barrier.layer = wallLayer;
        }

        barrier.transform.localPosition = localBounds.center;
        barrier.transform.localRotation = Quaternion.identity;
        barrier.transform.localScale = Vector3.one;

        NavMeshObstacle obstacle = barrier.GetComponent<NavMeshObstacle>();
        if (obstacle == null)
            obstacle = barrier.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.center = Vector3.zero;
        obstacle.size = localSize;
        obstacle.carving = true;
        obstacle.carveOnlyStationary = false;
        obstacle.carvingMoveThreshold = 0.1f;
        obstacle.carvingTimeToStationary = 0f;
        obstacle.enabled = true;

        BoxCollider box = barrier.GetComponent<BoxCollider>();
        if (box == null)
            box = barrier.AddComponent<BoxCollider>();
        box.isTrigger = false;
        box.center = Vector3.zero;
        box.size = localSize;
        box.enabled = enableSolidCollider;

        barrier.SetActive(true);
    }

    private static bool TryComputeDoorwayLocalBounds(
        Transform parent,
        Transform leftDoorTransform,
        Transform rightDoorTransform,
        out Bounds localBounds)
    {
        localBounds = default;
        bool hasAny = false;

        EncapsulateDoorWorldBounds(parent, leftDoorTransform, ref localBounds, ref hasAny);
        EncapsulateDoorWorldBounds(parent, rightDoorTransform, ref localBounds, ref hasAny);
        return hasAny;
    }

    private static void EncapsulateDoorWorldBounds(
        Transform parent,
        Transform doorTransform,
        ref Bounds localBounds,
        ref bool hasAny)
    {
        Bounds worldBounds;
        Renderer rend = doorTransform.GetComponentInChildren<Renderer>();
        if (rend != null)
        {
            worldBounds = rend.bounds;
        }
        else
        {
            Collider col = doorTransform.GetComponentInChildren<Collider>();
            if (col == null) return;
            worldBounds = col.bounds;
        }

        Vector3 min = worldBounds.min;
        Vector3 max = worldBounds.max;

        for (int ix = 0; ix < 2; ix++)
        {
            for (int iy = 0; iy < 2; iy++)
            {
                for (int iz = 0; iz < 2; iz++)
                {
                    Vector3 worldCorner = new Vector3(
                        ix == 0 ? min.x : max.x,
                        iy == 0 ? min.y : max.y,
                        iz == 0 ? min.z : max.z);
                    Vector3 localCorner = parent.InverseTransformPoint(worldCorner);
                    if (!hasAny)
                    {
                        localBounds = new Bounds(localCorner, Vector3.zero);
                        hasAny = true;
                    }
                    else
                    {
                        localBounds.Encapsulate(localCorner);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Checks whether the specified (or local) player is standing inside the elevator cabin interior bounds.
    /// Uses cabin local space so rotated prefabs are evaluated accurately.
    /// </summary>
    public static bool IsPlayerInsideCabinBounds(
        Transform cabinRoot,
        Vector3 localCenter,
        Vector3 localSize,
        Transform playerTransform)
    {
        if (cabinRoot == null || playerTransform == null)
            return false;

        Vector3 worldPoint;
        if (playerTransform.TryGetComponent(out CharacterController controller))
        {
            worldPoint = controller.transform.TransformPoint(controller.center);
        }
        else if (playerTransform.TryGetComponent(out Collider col))
        {
            worldPoint = col.bounds.center;
        }
        else
        {
            worldPoint = playerTransform.position + Vector3.up * 0.9f;
        }

        Vector3 localPoint = cabinRoot.InverseTransformPoint(worldPoint);
        Vector3 delta = localPoint - localCenter;

        return Mathf.Abs(delta.x) <= localSize.x * 0.5f &&
               Mathf.Abs(delta.y) <= localSize.y * 0.5f &&
               Mathf.Abs(delta.z) <= localSize.z * 0.5f;
    }

    public static Transform FindActivePlayerTransform(ref Transform cachedTransform, GameObject explicitPlayer = null)
    {
        if (explicitPlayer != null)
        {
            cachedTransform = explicitPlayer.transform;
            return cachedTransform;
        }

        if (cachedTransform != null && cachedTransform.gameObject.activeInHierarchy)
            return cachedTransform;

        GameObject[] players = GameObject.FindGameObjectsWithTag("Player");
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i] != null && players[i].activeInHierarchy)
            {
                cachedTransform = players[i].transform;
                return cachedTransform;
            }
        }

        Camera mainCam = Camera.main;
        if (mainCam != null)
            return mainCam.transform;

        return null;
    }

    public bool IsPlayerInsideCabin(GameObject player = null)
    {
        Transform playerTransform = FindActivePlayerTransform(ref cachedPlayerTransform, player);
        return IsPlayerInsideCabinBounds(CabinRoot, cabinInteriorCenter, cabinInteriorSize, playerTransform);
    }

    private void Start()
    {
        if (!enabled)
            return;

        int playLiveOrDie = -1;
        if (TER.SaveSystem.SaveAccountScope.HasKey("LiveOrDieWin"))
        {
            playLiveOrDie = TER.SaveSystem.SaveAccountScope.GetInt("LiveOrDieWin", 0);
        }
        else
        {
            playLiveOrDie = -1;
        }

        repairExtension = GetComponent<ElevatorRepairTransition>();

        // Only pre-open and mark as used on entry elevators when returning from LiveOrDie.
        bool hasRepairExtension = repairExtension != null && repairExtension.enabled;
        if (isOpen && !hasRepairExtension && playLiveOrDie == 1 && leftDoor != null && rightDoor != null)
        {
            leftTargetPos = new Vector3(leftDoor.localPosition.x + movingDistance, leftDoor.localPosition.y, leftDoor.localPosition.z);
            rightTargetPos = new Vector3(rightDoor.localPosition.x - movingDistance, rightDoor.localPosition.y, rightDoor.localPosition.z);

            leftDoor.localPosition = leftTargetPos;
            rightDoor.localPosition = rightTargetPos;

            isUsed = true;
            StartCoroutine(ResetLiveOrDieFlagNextFrame());
        }
        else if (isOpen && !hasRepairExtension && autoOpenOnArrival && !IsNetworkSession() && leftDoor != null && rightDoor != null)
        {
            // Automatically open arrival elevator doors smoothly after scene load so the player only presses E once on exit.
            StartCoroutine(AutoOpenArrivalRoutine());
        }
    }

    private IEnumerator AutoOpenArrivalRoutine()
    {
        isTransitioning = true;

        CabinDisplay?.ShowArrivalDisplay();

        if (arrivalOpenDelay > 0f)
            yield return new WaitForSeconds(arrivalOpenDelay);

        HandleMovingDoorAudio();

        leftTargetPos = new Vector3(leftDoor.localPosition.x + movingDistance, leftDoor.localPosition.y, leftDoor.localPosition.z);
        rightTargetPos = new Vector3(rightDoor.localPosition.x - movingDistance, rightDoor.localPosition.y, rightDoor.localPosition.z);

        while (Vector3.Distance(leftDoor.localPosition, leftTargetPos) > 0.001f ||
               Vector3.Distance(rightDoor.localPosition, rightTargetPos) > 0.001f)
        {
            leftDoor.localPosition = Vector3.MoveTowards(leftDoor.localPosition, leftTargetPos, closeSpeed * Time.deltaTime);
            rightDoor.localPosition = Vector3.MoveTowards(rightDoor.localPosition, rightTargetPos, closeSpeed * Time.deltaTime);
            yield return null;
        }

        leftDoor.localPosition = leftTargetPos;
        rightDoor.localPosition = rightTargetPos;

        isUsed = true;
        isTransitioning = false;
    }

    private IEnumerator ResetLiveOrDieFlagNextFrame()
    {
        // Delay clearing the flag by one frame so other Start() listeners can read it.
        yield return null;
        TER.SaveSystem.SaveAccountScope.SetInt("LiveOrDieWin", 0);
    }

    public string Prompt
    {
        get
        {
            if (!isActiveAndEnabled || isTransitioning)
                return string.Empty;

            if (IsNetworkSession())
            {
                if (NetworkExitOpen())
                    return "Nhấn E — Đi thang máy";

                return requirement.ResolveLockedPrompt("Nhấn E — Thang máy đang khóa");
            }

            if (isUsed)
            {
                return string.IsNullOrEmpty(usedPrompt)
                    ? "Thang máy đã sử dụng — Hãy đi tìm thang máy Exit"
                    : usedPrompt;
            }

            if (!isOpen && requirePlayerInsideToDepart && !IsPlayerInsideCabin())
            {
                return string.IsNullOrEmpty(stepInsidePrompt)
                    ? "Hãy bước vào bên trong thang máy"
                    : stepInsidePrompt;
            }

            if (locked)
            {
                return requirement.ResolveLockedPrompt("Nhấn E — Thang máy đang khóa");
            }

            if (repairExtension != null && repairExtension.enabled && isOpen)
                return repairExtension.TextBeforeRepair;

            return "Nhấn E — Đi thang máy";
        }
    }

    public bool CanInteract(InteractionContext context)
    {
        return isActiveAndEnabled && !isTransitioning;
    }

    public void Interact(InteractionContext context)
    {
        if (!isActiveAndEnabled || isTransitioning)
            return;

        if (IsNetworkSession())
        {
            HandleNetworkInteract(context);
            return;
        }

        if (isUsed)
        {
            string message = string.IsNullOrEmpty(usedMessage)
                ? "Thang máy này đã sử dụng rồi. Hãy đi tìm thang máy Exit!"
                : usedMessage;
            StoryFeedback.Notify(context, message);
            return;
        }

        if (!isOpen && requirePlayerInsideToDepart && !IsPlayerInsideCabin(context != null ? context.Player : null))
        {
            string message = string.IsNullOrEmpty(stepInsideMessage)
                ? "Hãy bước vào bên trong thang máy để khởi hành!"
                : stepInsideMessage;
            StoryFeedback.Notify(context, message);
            return;
        }

        if (locked)
        {
            if (!requirement.IsSatisfied(context))
            {
                StoryFeedback.Notify(
                    context,
                    requirement.ResolveFailMessage("Thang máy đang khóa."));
                return;
            }

            requirement.ConsumeItemIfNeeded(context);
            locked = false;
        }

        if (!string.IsNullOrEmpty(usedFlag))
        {
            var flags = context != null && context.Flags != null
                ? context.Flags
                : TER.Flags.GameFlagStore.FindActiveStore();
            flags?.Set(usedFlag);
        }

        StartCoroutine(ElevatorSequence());
    }

    private static bool IsNetworkSession()
    {
        return NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
    }

    private void HandleNetworkInteract(InteractionContext context)
    {
        CombatFloorDirector director = CombatFloorDirector.Instance;
        if (director != null && director.IsSpawned && director.phase.Value == CombatPhase.GoToElevator)
        {
            director.RequestElevatorServerRpc();
            return;
        }

        StoryFeedback.Notify(
            context,
            requirement.ResolveFailMessage("Cần diệt đủ quái trước khi đi thang máy."));
    }

    private static bool NetworkExitOpen()
    {
        CombatFloorDirector director = CombatFloorDirector.Instance;
        return director != null &&
               director.IsSpawned &&
               director.phase.Value == CombatPhase.GoToElevator;
    }

    private IEnumerator ElevatorSequence()
    {
        isTransitioning = true;

        // 1. Phát âm thanh đóng cửa dựa trên AudioType đã chọn từ Dropdown
        if (isOpen)
        {
            if(elevatorAudioSource != null && elevatorErrorLoopSound != null)
            {
                float loopVolume = AudioManager.Instance != null
                ? AudioManager.Instance.GetFinalVolume(movingLoopAudioType)
                : 1.0f;

                elevatorAudioSource.clip = elevatorErrorLoopSound;
                elevatorAudioSource.volume = loopVolume;
                elevatorAudioSource.loop = true;
                elevatorAudioSource.Play();
            }
            // Bắt đầu mô phỏng rung lắc camera (thang máy bị cạ quẹt)
            StartCameraShake();


            // Chớp tắt đèn trong khoảng thời gian delayAfterOpen
            float flashStartTime = Time.time;
            yield return StartCoroutine(FlashLightsRoutine());

            float elapsed = Time.time - flashStartTime;
            if (elapsed < delayAfterOpen)
            {
                yield return new WaitForSeconds(delayAfterOpen - elapsed);
            }

            if (elevatorAudioSource != null)
            {
                elevatorAudioSource.Stop();
            }
            HandleMovingDoorAudio();
            
        }else
        {
            HandleMovingDoorAudio();

        }

        if(isOpen){
            // Calculate door close position
            leftTargetPos = new Vector3(leftDoor.localPosition.x + movingDistance, leftDoor.localPosition.y, leftDoor.localPosition.z);
            rightTargetPos = new Vector3(rightDoor.localPosition.x - movingDistance, rightDoor.localPosition.y, rightDoor.localPosition.z);

        }else{
            // Seal immediately when the player initiates departure so enemies cannot enter or jumpscare through closing doors.
            EnsureDoorwayBarrier(leftDoor, rightDoor, ref doorwayBarrier, enableSolidCollider: true);
            sealedByThisInstance = true;
            SetExitElevatorSealed(true);

            // Calculate door open position
            leftTargetPos = new Vector3(leftDoor.localPosition.x - movingDistance, leftDoor.localPosition.y, leftDoor.localPosition.z);
            rightTargetPos = new Vector3(rightDoor.localPosition.x + movingDistance, rightDoor.localPosition.y, rightDoor.localPosition.z);
        }

        // Moving door
        while (Vector3.Distance(leftDoor.localPosition, leftTargetPos) > 0.001f ||
               Vector3.Distance(rightDoor.localPosition, rightTargetPos) > 0.001f)
        {
            leftDoor.localPosition = Vector3.MoveTowards(leftDoor.localPosition, leftTargetPos, closeSpeed * Time.deltaTime);
            rightDoor.localPosition = Vector3.MoveTowards(rightDoor.localPosition, rightTargetPos, closeSpeed * Time.deltaTime);

            yield return null;
        }

        leftDoor.localPosition = leftTargetPos;
        rightDoor.localPosition = rightTargetPos;

        if(!isOpen){
            // Refresh doorway seal bounds once the doors reach their final closed positions.
            EnsureDoorwayBarrier(leftDoor, rightDoor, ref doorwayBarrier, enableSolidCollider: true);

            yield return new WaitForSeconds(delayAfterClose);

            float rideDuration = Mathf.Max(0.5f, movingSoundDuration);

            // Start cabin shake and LED travel indicator while departing this scene.
            StartCameraShake(rideDuration);
            CabinDisplay?.StartTravelDisplay(targetSceneName, rideDuration);

            // Play elevator movement loop audio using the configured AudioType.
            if (elevatorAudioSource != null && elevatorMovingLoopSound != null)
            {
                float loopVolume = AudioManager.Instance != null
                    ? AudioManager.Instance.GetFinalVolume(movingLoopAudioType)
                    : 1.0f;

                elevatorAudioSource.clip = elevatorMovingLoopSound;
                elevatorAudioSource.volume = loopVolume;
                elevatorAudioSource.loop = true;
                elevatorAudioSource.Play();
            }

            yield return new WaitForSeconds(rideDuration);

            if (elevatorAudioSource != null && elevatorAudioSource.isPlaying)
                elevatorAudioSource.Stop();

            StopCameraShake();
        }


        if (!isOpen)
        {
            // Prevent re-triggering the exit elevator while/after transitioning scenes.
            isUsed = true;

            // Auto-save for next level, or clear completed-run save when returning to a menu scene.
            bool isRunCompleted = string.IsNullOrEmpty(targetSceneName)
                || string.Equals(targetSceneName, "TestUI", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(targetSceneName, "CharSelect", System.StringComparison.OrdinalIgnoreCase);
            TER.TDKHOA.SaveSystem.LocalSaveSystem saveSystem = FindFirstObjectByType<TER.TDKHOA.SaveSystem.LocalSaveSystem>();

            if (isRunCompleted)
            {
                if (saveSystem != null)
                    saveSystem.DeleteSaveFile();
                else
                    TER.TDKHOA.SaveSystem.LocalSaveSystem.ClearCompletedRunSave();

                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else
            {
                if (saveSystem != null)
                {
                    saveSystem.UIButton_SaveGame();
                    Debug.Log("<color=yellow>[ELEVATOR] Đã tự động lưu game trước khi đi thang máy!</color>");
                }

                // Carry over inventory into the next level without overriding spawn position.
                TER.TDKHOA.SaveSystem.LocalSaveSystem.IsLoadingFromSave = true;
                TER.TDKHOA.SaveSystem.LocalSaveSystem.LoadInventoryOnly = true;
            }

            // 3. Load Scene mục tiêu
            if (GameSceneManager.Instance != null)
            {
                GameSceneManager.Instance.LoadScene(targetSceneName);
            }
            else
            {
                Debug.LogError("Không tìm thấy GameSceneManager trong Scene!");
            }
        }
        else
        {
            StopCameraShake();

            if (repairExtension != null && repairExtension.enabled)
            {
                locked = true;
                requirement.lockedPrompt = repairExtension.TextDuringRepair;
                isOpen = false;
            }
            else
            {
                // Entry elevator can only be opened once; direct the player to find the Exit elevator.
                isUsed = true;
            }

            isTransitioning = false;
        }
    }

    private IEnumerator FlashLightsRoutine()
    {
        if (elevatorLights == null || elevatorLights.Count == 0)
            yield break;

        for (int i = 0; i < flashCount; i++)
        {
            SetLightsState(false);
            float randomOffDuration = Random.Range(minLightOffDuration, maxLightOffDuration);
            yield return new WaitForSeconds(randomOffDuration);

            SetLightsState(true);
            yield return new WaitForSeconds(lightFlashDuration);
        }
    }

    private void SetLightsState(bool state)
    {
        if (elevatorLights == null) return;

        foreach (var light in elevatorLights)
        {
            if (light != null)
            {
                light.enabled = state;
            }
        }
    }

    private void HandleMovingDoorAudio()
    {
        if (elevatorAudioSource != null && doorCloseSound != null)
        {
            float closeVolume = AudioManager.Instance != null
                ? AudioManager.Instance.GetFinalVolume(doorCloseAudioType)
                : 1.0f;

            elevatorAudioSource.PlayOneShot(doorCloseSound, closeVolume);
        }     
    }

    private void StartCameraShake(float? durationOverride = null)
    {
        StopCameraShake();
        float duration = durationOverride.HasValue ? durationOverride.Value : shakeDuration;
        cameraShakeCoroutine = StartCoroutine(CameraShakeRoutine(duration));
    }

    private void StopCameraShake()
    {
        if (cameraShakeCoroutine != null)
        {
            StopCoroutine(cameraShakeCoroutine);
            cameraShakeCoroutine = null;
        }

        RestoreCameraTransform(ref cachedCameraTransform, cachedOriginalLocalPos, cachedOriginalLocalRot);
    }

    public static void RestoreCameraTransform(ref Transform cameraTransform, Vector3 originalLocalPos, Quaternion originalLocalRot)
    {
        if (cameraTransform != null)
        {
            cameraTransform.localPosition = originalLocalPos;
            cameraTransform.localRotation = originalLocalRot;
            cameraTransform = null;
        }
    }

    /// <summary>
    /// Shared Perlin-noise elevator shake routine used by both <see cref="ElevatorTransition"/>
    /// and <see cref="TER.TDKHOA.PangeaTrade.ElevatorBrokenTrigger"/>.
    /// </summary>
    public static IEnumerator RunCameraShakeRoutine(
        float duration,
        float intensity,
        float rotationalIntensity,
        float roughness,
        System.Action<Transform, Vector3, Quaternion> onCameraCaptured,
        System.Action onFinished)
    {
        Camera targetCamera = FindPlayerCamera();
        if (targetCamera == null)
        {
            Debug.LogWarning("<color=yellow>[ElevatorTransition] Không tìm thấy Camera trong Player để tạo hiệu ứng rung lắc!</color>");
            onFinished?.Invoke();
            yield break;
        }

        Transform camTransform = targetCamera.transform;
        Vector3 origPos = camTransform.localPosition;
        Quaternion origRot = camTransform.localRotation;
        onCameraCaptured?.Invoke(camTransform, origPos, origRot);

        float elapsed = 0f;
        float seedX = Random.Range(0f, 100f);
        float seedY = Random.Range(100f, 200f);
        float seedRot = Random.Range(200f, 300f);

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;

            // Fade out smoothly over the final 0.5s so the camera settles without snapping.
            float remaining = duration - elapsed;
            float damper = remaining < 0.5f ? Mathf.Clamp01(remaining / 0.5f) : 1f;

            float time = Time.time * roughness;

            float offsetX = (Mathf.PerlinNoise(seedX, time) * 2f - 1f) * intensity * damper;
            float offsetY = (Mathf.PerlinNoise(seedY, time) * 2f - 1f) * intensity * damper;
            float offsetZ = (Mathf.PerlinNoise(time, seedX) * 2f - 1f) * (intensity * 0.5f) * damper;

            float pitch = (Mathf.PerlinNoise(seedRot, time) * 2f - 1f) * rotationalIntensity * damper;
            float yaw = (Mathf.PerlinNoise(time, seedRot) * 2f - 1f) * rotationalIntensity * damper;
            float roll = (Mathf.PerlinNoise(time, time) * 2f - 1f) * rotationalIntensity * damper;

            if (camTransform != null)
            {
                camTransform.localPosition = origPos + new Vector3(offsetX, offsetY, offsetZ);
                camTransform.localRotation = origRot * Quaternion.Euler(pitch, yaw, roll);
            }

            yield return null;
        }

        if (camTransform != null)
        {
            camTransform.localPosition = origPos;
            camTransform.localRotation = origRot;
        }

        onFinished?.Invoke();
    }

    private IEnumerator CameraShakeRoutine(float duration)
    {
        yield return RunCameraShakeRoutine(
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
                cameraShakeCoroutine = null;
            });
    }

    public static Camera FindPlayerCamera()
    {
        // 1. Find active GameObject tagged "Player" and locate its enabled Camera.
        GameObject[] players = GameObject.FindGameObjectsWithTag("Player");
        foreach (GameObject player in players)
        {
            if (player != null && player.activeInHierarchy)
            {
                Camera cam = player.GetComponentInChildren<Camera>();
                if (cam != null && cam.enabled)
                {
                    return cam;
                }
            }
        }

        // 2. Fallback to Camera.main if no Player camera is found.
        return Camera.main;
    }

    private void OnDisable()
    {
        StopCameraShake();
    }

    private void OnDestroy()
    {
        if (sealedByThisInstance)
        {
            sealedByThisInstance = false;
            SetExitElevatorSealed(false);
        }
    }
}