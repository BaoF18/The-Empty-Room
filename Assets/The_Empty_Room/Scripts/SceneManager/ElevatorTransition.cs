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

    [Header("Repair Settings")]
    [SerializeField] private bool isRepair = false;
    [SerializeField] private string textBeforeRepair = "Hình như có tiếng động đập vào thang máy - [E tiếp tục]";
    [SerializeField] private string textAfterRepair = "Sửa thang máy thôi [E để sửa]";
    [SerializeField] private string textDuringRepair = "Thay thế 3 nút thang máy";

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
    [Tooltip("Prompt shown when this elevator has already been used.")]
    [SerializeField] private string usedPrompt = "Thang máy đã sử dụng — Hãy đi tìm thang máy Exit";
    [Tooltip("Notification shown if the player interacts again with an already-used elevator.")]
    [SerializeField] private string usedMessage = "Thang máy này đã sử dụng rồi. Hãy đi tìm thang máy Exit!";

    private Coroutine cameraShakeCoroutine;
    private Transform cachedCameraTransform;
    private Vector3 cachedOriginalLocalPos;
    private Quaternion cachedOriginalLocalRot;
    
    private bool isTransitioning = false;
    private bool isUsed = false;
    private bool sealedByThisInstance = false;
    private GameObject doorwayBarrier;
    Vector3 leftTargetPos;
    Vector3 rightTargetPos;

    /// <summary>
    /// True while any exit elevator has closed its doors and is departing the level.
    /// </summary>
    public static bool IsAnyExitElevatorSealed { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticSealState()
    {
        IsAnyExitElevatorSealed = false;
    }

    public static void SetExitElevatorSealed(bool sealedState)
    {
        IsAnyExitElevatorSealed = sealedState;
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

    private void Start()
    {
        int playLiveOrDie = -1;
        if (PlayerPrefs.HasKey("LiveOrDieWin"))
        {
            playLiveOrDie = PlayerPrefs.GetInt("LiveOrDieWin", 0);
        }
        else
        {
            playLiveOrDie = -1;
        }

        // Only pre-open and mark as used on entry elevators when returning from LiveOrDie.
        if (isOpen && !isRepair && playLiveOrDie == 1 && leftDoor != null && rightDoor != null)
        {
            leftTargetPos = new Vector3(leftDoor.localPosition.x + movingDistance, leftDoor.localPosition.y, leftDoor.localPosition.z);
            rightTargetPos = new Vector3(rightDoor.localPosition.x - movingDistance, rightDoor.localPosition.y, rightDoor.localPosition.z);

            leftDoor.localPosition = leftTargetPos;
            rightDoor.localPosition = rightTargetPos;

            isUsed = true;
            StartCoroutine(ResetLiveOrDieFlagNextFrame());
        }
    }

    private IEnumerator ResetLiveOrDieFlagNextFrame()
    {
        // Delay clearing the flag by one frame so other Start() listeners can read it.
        yield return null;
        PlayerPrefs.SetInt("LiveOrDieWin", 0);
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

            if (locked){
                return requirement.ResolveLockedPrompt("Nhấn E — Thang máy đang khóa");
            }
            if (isRepair)
                return textBeforeRepair;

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

        if (locked)
        {
            if (!requirement.IsSatisfied(context))
            {
                StoryFeedback.Notify(
                    context,
                    requirement.ResolveFailMessage("Thang máy đang khóa."));
                    if(isOpen){
                        requirement.ResolveFailMessage(textDuringRepair);
                    }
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
            // Carve NavMesh across the doorway immediately so NavMeshAgent enemies cannot enter while doors close.
            EnsureDoorwayBarrier(leftDoor, rightDoor, ref doorwayBarrier, enableSolidCollider: false);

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
            // Doors are now fully closed: seal with a solid Wall collider + NavMeshObstacle and mark exit sealed.
            EnsureDoorwayBarrier(leftDoor, rightDoor, ref doorwayBarrier, enableSolidCollider: true);
            sealedByThisInstance = true;
            SetExitElevatorSealed(true);

            yield return new WaitForSeconds(delayAfterClose);

            // 2. Chạy âm thanh thang máy di chuyển dựa trên AudioType đã chọn từ Dropdown
            if (elevatorAudioSource != null && elevatorMovingLoopSound != null)
            {
                float loopVolume = AudioManager.Instance != null
                    ? AudioManager.Instance.GetFinalVolume(movingLoopAudioType)
                    : 1.0f;

                elevatorAudioSource.clip = elevatorMovingLoopSound;
                elevatorAudioSource.volume = loopVolume;
                elevatorAudioSource.loop = true;
                elevatorAudioSource.Play();
                yield return new WaitForSeconds(movingSoundDuration);
            }
        }


        if (!isOpen)
        {
            // Prevent re-triggering the exit elevator while/after transitioning scenes.
            isUsed = true;

            // =========================================================================
            // ĐOẠN CODE THÊM MỚI VÀO ĐÂY:
            // 1. Tự động gọi lệnh lưu game hiện tại trước khi đổi cảnh
            TER.TDKHOA.SaveSystem.LocalSaveSystem saveSystem = FindFirstObjectByType<TER.TDKHOA.SaveSystem.LocalSaveSystem>();
            if (saveSystem != null)
            {
                saveSystem.UIButton_SaveGame();
                Debug.Log("<color=yellow>[ELEVATOR] Đã tự động lưu game trước khi đi thang máy!</color>");
            }

            // 2. Bật cờ đánh dấu: Sang Scene mới chỉ nạp túi đồ, không đè vị trí Player
            TER.TDKHOA.SaveSystem.LocalSaveSystem.IsLoadingFromSave = true;
            TER.TDKHOA.SaveSystem.LocalSaveSystem.LoadInventoryOnly = true;
            // =========================================================================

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

            if (isRepair)
            {
                locked = true;
                requirement.ResolveLockedPrompt(textDuringRepair);
                requirement.lockedPrompt = textDuringRepair;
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

    private void StartCameraShake()
    {
        StopCameraShake();
        cameraShakeCoroutine = StartCoroutine(CameraShakeRoutine());
    }

    private void StopCameraShake()
    {
        if (cameraShakeCoroutine != null)
        {
            StopCoroutine(cameraShakeCoroutine);
            cameraShakeCoroutine = null;
        }

        if (cachedCameraTransform != null)
        {
            cachedCameraTransform.localPosition = cachedOriginalLocalPos;
            cachedCameraTransform.localRotation = cachedOriginalLocalRot;
            cachedCameraTransform = null;
        }
    }

    private IEnumerator CameraShakeRoutine()
    {
        Camera targetCamera = GetPlayerCamera();
        if (targetCamera == null)
        {
            Debug.LogWarning("<color=yellow>[ElevatorTransition] Không tìm thấy Camera trong Player để tạo hiệu ứng rung lắc!</color>");
            yield break;
        }

        cachedCameraTransform = targetCamera.transform;
        cachedOriginalLocalPos = cachedCameraTransform.localPosition;
        cachedOriginalLocalRot = cachedCameraTransform.localRotation;

        float elapsed = 0f;
        float seedX = Random.Range(0f, 100f);
        float seedY = Random.Range(100f, 200f);
        float seedRot = Random.Range(200f, 300f);

        while (elapsed < shakeDuration)
        {
            elapsed += Time.deltaTime;

            // Giảm dần (fade out) ở 0.5s cuối để camera hồi về mượt mà không bị khựng giật
            float remaining = shakeDuration - elapsed;
            float damper = remaining < 0.5f ? Mathf.Clamp01(remaining / 0.5f) : 1f;

            float time = Time.time * shakeRoughness;

            // Dùng Perlin Noise mô phỏng độ rung lắc cạ quẹt kim loại
            float offsetX = (Mathf.PerlinNoise(seedX, time) * 2f - 1f) * shakeIntensity * damper;
            float offsetY = (Mathf.PerlinNoise(seedY, time) * 2f - 1f) * shakeIntensity * damper;
            float offsetZ = (Mathf.PerlinNoise(time, seedX) * 2f - 1f) * (shakeIntensity * 0.5f) * damper;

            float pitch = (Mathf.PerlinNoise(seedRot, time) * 2f - 1f) * rotationalShakeIntensity * damper;
            float yaw = (Mathf.PerlinNoise(time, seedRot) * 2f - 1f) * rotationalShakeIntensity * damper;
            float roll = (Mathf.PerlinNoise(time, time) * 2f - 1f) * rotationalShakeIntensity * damper;

            if (cachedCameraTransform != null)
            {
                cachedCameraTransform.localPosition = cachedOriginalLocalPos + new Vector3(offsetX, offsetY, offsetZ);
                cachedCameraTransform.localRotation = cachedOriginalLocalRot * Quaternion.Euler(pitch, yaw, roll);
            }

            yield return null;
        }

        if (cachedCameraTransform != null)
        {
            cachedCameraTransform.localPosition = cachedOriginalLocalPos;
            cachedCameraTransform.localRotation = cachedOriginalLocalRot;
            cachedCameraTransform = null;
        }

        cameraShakeCoroutine = null;
    }

    private Camera GetPlayerCamera()
    {
        // 1. Dò GameObject có tag "Player" và lấy Camera bên trong nó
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

        // 2. Dự phòng nếu không tìm thấy Camera con trong Player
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