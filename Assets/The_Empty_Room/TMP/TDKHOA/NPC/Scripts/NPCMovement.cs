using UnityEngine;
using UnityEngine.AI;
using TER.Player.Input;
using TER.TDKHOA.Items;
using TER.Player.Core;
using TER.EnemyAI;
using TER.EnemyAI.Base;

[DisallowMultipleComponent]
[RequireComponent(typeof(NavMeshAgent))]
public class NPCMovement : MonoBehaviour, IDraggable
{
    [Header("Animation")]
    [SerializeField] private Animator animator;
    [SerializeField, Min(0f)] private float animationDampTime = 0.1f;
    [SerializeField, Min(0f)] private float transitionDuration = 0.1f;

    [Header("Stopping")]
    [Tooltip("Thoi gian bao truoc cho StopWalking. Chinh theo clip cua NPC.")]
    [SerializeField, Min(0f)] private float stopLeadTime = 0.35f;
    [SerializeField, Min(0.001f)] private float arrivalTolerance = 0.05f;

    [Header("Movement Test")]
    [SerializeField] private Transform testDestination;

    [Header("Cube Commands")]
    [SerializeField] private string greenCubeItemId = "NPC_GreenCube";
    [SerializeField] private string yellowCubeItemId = "NPC_YellowCube";
    [SerializeField, Min(0.1f)] private float pointDistance = 100f;
    private const float MaxPointCommandDistance = 10f;
    [SerializeField] private LayerMask pointLayers = ~0;
    [SerializeField, Min(0.1f)] private float followDistance = 2f;
    [SerializeField, Min(0.02f)] private float followRepathInterval = 0.25f;
    private HeldItemController commandPlayer;
    private PlayerInputReader commandInput;
    private string previousHeldItemId = string.Empty;
    private bool followingPlayer;
    private Transform dialogueFollowTarget;
    private float nextPlayerSearch;
    private float nextFollowRepath;
    public bool IsTestingMovement { get; private set; }

    [Header("Dragging")]
    [Tooltip("Cho phep enemy tum va keo NPC nay.")]
    [SerializeField] private bool canBeDragged;
    [Tooltip("Ghi lai cho NPC dung luc duoc bat. Abductor hay quay lai day. Diem khong di theo NPC.")]
    [SerializeField] private bool registerHomeAsInterest = true;
    [Tooltip("Empty con cua xuong co chan trai. Tay trai enemy nam vao day.")]
    [SerializeField] private Transform leftGrip;
    [Tooltip("Empty con cua xuong co chan phai. Tay phai enemy nam vao day.")]
    [SerializeField] private Transform rightGrip;
    [Tooltip("Neu clip Get Up khong goi GetUpFinished, NPC tu mo khoa sau khoang nay.")]
    [SerializeField, Min(0.5f)] private float getUpTimeout = 4f;
    private const float DragTurnSpeed = 8f;
    private Transform abductor;
    private AbductorInterestPoint homeInterest;
    private bool beingDragged;
    private bool recovering;
    private float recoverTimer;
    private static readonly int IsDraggedId = Animator.StringToHash("IsDragged");
    private static readonly int GetUpId = Animator.StringToHash("GetUp");

    public Transform Transform => transform;
    public bool IsBeingDragged => beingDragged;
    public bool IsRecovering => recovering;
    public Transform LeftGrip => leftGrip;
    public Transform RightGrip => rightGrip;
    public bool CanBeDragged => canBeDragged && isActiveAndEnabled && !beingDragged && !recovering && CanNavigate;

    private NavMeshAgent agent;
    private bool hasMoveRequest;
    private bool stoppingAnimation;
    private static readonly int SpeedId = Animator.StringToHash("Speed");
    private static readonly int IdleId = Animator.StringToHash("Base Layer.Idle");
    private static readonly int StartId = Animator.StringToHash("Base Layer.StartWalking");
    private static readonly int WalkId = Animator.StringToHash("Base Layer.Walking");
    private static readonly int StopId = Animator.StringToHash("Base Layer.StopWalking");

    private bool CanNavigate => agent != null &&
        agent.isActiveAndEnabled && agent.isOnNavMesh;

    private bool HasAnimator => animator != null && animator.isActiveAndEnabled &&
        animator.runtimeAnimatorController != null;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        // Agent di chuyen; animation khong tu day model.
        if (animator != null)
        {
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (animator.gameObject != gameObject && animator.GetComponent<NPCDragAnimationRelay>() == null)
                animator.gameObject.AddComponent<NPCDragAnimationRelay>();
        }
        else
            Debug.LogWarning($"{name}: Chua gan Animator.", this);
    }

    private void OnEnable()
    {
        DraggableRegistry.Register(this);
        RegisterHomeInterest();
    }

    private void RegisterHomeInterest()
    {
        if (!registerHomeAsInterest || homeInterest != null)
            return;

        var marker = new GameObject(name + " Home Interest");
        marker.transform.position = transform.position;
        homeInterest = marker.AddComponent<AbductorInterestPoint>();
    }

    private void Update()
    {
        if (beingDragged)
        {
            // Enemy bien mat ma chua kip tha thi tu tha; dang bi keo thi bo qua moi lenh di chuyen.
            if (abductor == null)
                EndDrag();
            return;
        }

        if (recovering)
        {
            recoverTimer += Time.deltaTime;
            if (recoverTimer >= getUpTimeout)
                GetUpFinished();
            return;
        }

        UpdateCubeCommands();
        float speed = CanNavigate ? agent.velocity.magnitude : 0f;

        if (hasMoveRequest && CanNavigate && !agent.pathPending)
        {
            float remaining = agent.remainingDistance;
            bool validPath = agent.hasPath &&
                agent.pathStatus == NavMeshPathStatus.PathComplete;

            if (!validPath || remaining <= agent.stoppingDistance + arrivalTolerance)
            {
                agent.isStopped = true;
                agent.ResetPath();
                hasMoveRequest = false;
                IsTestingMovement = false;
                BeginStopping();
            }
            else
            {
                // Bao Stop som theo van toc va quang duong phanh, khong tinh lai path moi frame.
                float brakingDistance = speed * speed / (2f * Mathf.Max(agent.acceleration, 0.01f));
                float leadDistance = Mathf.Max(brakingDistance, speed * stopLeadTime);
                if (speed > 0.05f && remaining <= agent.stoppingDistance + leadDistance)
                    BeginStopping();
            }
        }
        else if (hasMoveRequest && !CanNavigate)
        {
            hasMoveRequest = false;
            IsTestingMovement = false;
            BeginStopping();
        }

        if (!HasAnimator)
            return;

        bool hasStopState = animator.HasState(0, StopId);
        if (stoppingAnimation)
            animator.SetFloat(SpeedId, 0f);
        else
            animator.SetFloat(SpeedId, speed, animationDampTime, Time.deltaTime);

        // Keep Speed at zero until Idle is reached and the agent has settled.
        if (!hasMoveRequest && stoppingAnimation && !animator.IsInTransition(0))
        {
            var state = animator.GetCurrentAnimatorStateInfo(0);
            bool stopClipFinished = !hasStopState ||
                state.fullPathHash != StopId || state.normalizedTime >= 1f;
            if (stopClipFinished)
            {
                if (state.fullPathHash != IdleId && animator.HasState(0, IdleId))
                    animator.CrossFadeInFixedTime(IdleId, transitionDuration, 0);
                else if (state.fullPathHash == IdleId && speed <= 0.05f)
                    stoppingAnimation = false;
            }
        }
    }

    private void UpdateCubeCommands()
    {
        if (dialogueFollowTarget != null)
        {
            if (PlayerInteractionLock.IsBusy || Time.timeScale == 0f || !CanNavigate)
                return;

            if (Time.time >= nextFollowRepath)
            {
                nextFollowRepath = Time.time + followRepathInterval;
                Vector3 offset = dialogueFollowTarget.position - transform.position;
                offset.y = 0f;
                float distance = Mathf.Max(followDistance, agent.stoppingDistance + arrivalTolerance);
                if (offset.magnitude <= distance)
                {
                    if (hasMoveRequest)
                    {
                        agent.isStopped = true;
                        agent.ResetPath();
                        hasMoveRequest = false;
                        BeginStopping();
                    }
                }
                else if (hasMoveRequest || offset.magnitude > distance + 0.25f)
                {
                    if (!TryMoveTo(dialogueFollowTarget.position))
                    {
                        agent.isStopped = true;
                        agent.ResetPath();
                        hasMoveRequest = false;
                        BeginStopping();
                    }
                }
            }
            return;
        }

        if (commandPlayer == null && Time.time >= nextPlayerSearch)
        {
            nextPlayerSearch = Time.time + 1f;
            foreach (var player in FindObjectsByType<HeldItemController>(FindObjectsSortMode.None))
            {
                commandPlayer = player;
                commandInput = player.GetComponent<PlayerInputReader>();
                break;
            }
        }

        string heldId = commandPlayer != null ? commandPlayer.HeldItemId : string.Empty;
        if (heldId != previousHeldItemId)
        {
            bool wasFollowing = followingPlayer;
            previousHeldItemId = heldId;
            if (wasFollowing || heldId == greenCubeItemId || heldId == yellowCubeItemId)
                StopMoving();
            followingPlayer = heldId == yellowCubeItemId;
            nextFollowRepath = 0f;
        }

        if (commandPlayer == null || PlayerInteractionLock.IsBusy || Time.timeScale == 0f)
            return;

        if (followingPlayer && CanNavigate && Time.time >= nextFollowRepath)
        {
            nextFollowRepath = Time.time + followRepathInterval;
            Vector3 offset = commandPlayer.transform.position - transform.position;
            offset.y = 0f;
            float distance = Mathf.Max(followDistance, agent.stoppingDistance + arrivalTolerance);
            if (offset.magnitude <= distance)
            {
                if (hasMoveRequest)
                {
                    agent.isStopped = true;
                    agent.ResetPath();
                    hasMoveRequest = false;
                    BeginStopping();
                }
            }
            else if (hasMoveRequest || offset.magnitude > distance + 0.25f)
            {
                if (!TryMoveTo(commandPlayer.transform.position))
                {
                    agent.isStopped = true;
                    agent.ResetPath();
                    hasMoveRequest = false;
                    BeginStopping();
                }
            }
        }

        if (heldId != greenCubeItemId || commandInput == null ||
            !commandInput.WasUseItemPressedThisFrame() || Cursor.lockState != CursorLockMode.Locked)
            return;

        Camera aimCamera = commandPlayer.GetComponentInChildren<Camera>();
        if (aimCamera == null || !aimCamera.isActiveAndEnabled)
            aimCamera = Camera.main;
        if (aimCamera == null)
            return;

        Ray ray = aimCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        RaycastHit[] hits = Physics.RaycastAll(ray, pointDistance, pointLayers, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var hit in hits)
        {
            if (hit.transform.IsChildOf(commandPlayer.transform) || hit.transform.IsChildOf(transform))
                continue;
            // Reject out-of-range clicks without interrupting the current order.
            Vector3 playerPosition = commandPlayer.transform.position;
            if (Vector3.Distance(playerPosition, hit.point) <= MaxPointCommandDistance &&
                TryMoveTo(hit.point, playerPosition))
            {
                followingPlayer = false;
                IsTestingMovement = false;
            }
            break;
        }
    }

    private void BeginStopping()
    {
        if (stoppingAnimation)
            return;

        stoppingAnimation = true;
        if (!HasAnimator || !animator.HasState(0, StopId))
            return;

        animator.SetFloat(SpeedId, 0f);
        // Duong ngan co the ket thuc truoc clip StartWalking.
        if (IsInState(StartId) || IsInState(WalkId))
            animator.CrossFadeInFixedTime(StopId, transitionDuration, 0);
    }

    private bool IsInState(int stateId)
    {
        if (!HasAnimator)
            return false;
        return animator.GetCurrentAnimatorStateInfo(0).fullPathHash == stateId ||
            (animator.IsInTransition(0) &&
             animator.GetNextAnimatorStateInfo(0).fullPathHash == stateId);
    }

    public bool MoveTo(Vector3 destination)
    {
        StopMoving();
        return TryMoveTo(destination);
    }

    public void FollowPlayer(Transform target)
    {
        if (target == null)
            return;

        dialogueFollowTarget = target;
        followingPlayer = false;
        nextFollowRepath = 0f;
    }

    private bool TryMoveTo(Vector3 destination, Vector3? pointCommandOrigin = null)
    {
        if (!CanNavigate)
            return false;

        var filter = new NavMeshQueryFilter
        {
            agentTypeID = agent.agentTypeID,
            areaMask = agent.areaMask
        };
        if (!NavMesh.SamplePosition(destination, out NavMeshHit hit, 0.5f, filter))
            return false;

        // NavMesh projection must not move an otherwise valid click beyond 10 m.
        if (pointCommandOrigin.HasValue &&
            Vector3.Distance(pointCommandOrigin.Value, hit.position) > MaxPointCommandDistance)
            return false;

        var path = new NavMeshPath();
        if (!agent.CalculatePath(hit.position, path) ||
            path.status != NavMeshPathStatus.PathComplete)
            return false;

        bool restart = !hasMoveRequest || stoppingAnimation || agent.isStopped;
        if (!agent.SetPath(path))
            return false;

        hasMoveRequest = true;
        stoppingAnimation = false;
        agent.autoBraking = true;
        agent.isStopped = false;

        // Lenh moi trong luc Stop duoc chuyen ngay sang Start.
        if (restart && HasAnimator && animator.HasState(0, StartId) &&
            Vector3.Distance(transform.position, hit.position) >
            agent.stoppingDistance + arrivalTolerance)
        {
            animator.SetFloat(SpeedId, Mathf.Max(agent.speed, 0.06f));
            animator.CrossFadeInFixedTime(StartId, transitionDuration, 0);
        }
        return true;
    }

    // Dung ngay cho hoi thoai; khong cho StopWalking ghi de Talking.
    public void StopMoving()
    {
        dialogueFollowTarget = null;
        followingPlayer = false;
        IsTestingMovement = false;
        hasMoveRequest = false;
        stoppingAnimation = false;
        if (CanNavigate)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }
        if (!HasAnimator)
            return;
        animator.SetFloat(SpeedId, 0f);
        if ((IsInState(StartId) || IsInState(WalkId) || IsInState(StopId)) &&
            animator.HasState(0, IdleId))
            animator.CrossFadeInFixedTime(IdleId, transitionDuration, 0);
    }

    public bool BeginDrag(Transform newAbductor)
    {
        if (newAbductor == null || !CanBeDragged)
            return false;

        StopMoving();
        beingDragged = true;
        recovering = false;
        abductor = newAbductor;
        // Tat agent de no khong ne tranh va giang vi tri voi enemy.
        agent.enabled = false;
        SetDragPose(true);
        return true;
    }

    public void DragTo(Vector3 worldPosition)
    {
        if (!beingDragged)
            return;

        transform.position = worldPosition;
        if (abductor == null)
            return;

        // Quay mat ve phia ke dang keo.
        Vector3 toAbductor = abductor.position - worldPosition;
        toAbductor.y = 0f;
        if (toAbductor.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.Slerp(transform.rotation,
                Quaternion.LookRotation(toAbductor), DragTurnSpeed * Time.deltaTime);
    }

    public void EndDrag()
    {
        if (!beingDragged)
            return;

        beingDragged = false;
        abductor = null;
        SnapToNavMesh();
        SetDragPose(false);
        if (HasAnimator)
            animator.SetFloat(SpeedId, 0f);

        // Giu agent tat cho den GetUpFinished, ke ca khi clip Get Up chua duoc gan.
        recovering = true;
        recoverTimer = 0f;
        if (!TriggerGetUp())
            GetUpFinished();
    }

    /// <summary>Animation Event o cuoi clip Get Up. An toan khi goi them lan nua.</summary>
    public void GetUpFinished()
    {
        if (!recovering)
            return;

        recovering = false;
        if (agent != null && !agent.enabled)
            agent.enabled = true;
        SnapToNavMesh();
        // Dung yen tai cho tha, khong noi lai lenh follow cu.
        StopMoving();
    }

    private void SnapToNavMesh()
    {
        if (agent == null)
            return;

        var filter = new NavMeshQueryFilter
        {
            agentTypeID = agent.agentTypeID,
            areaMask = agent.areaMask
        };
        if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 2f, filter))
            transform.position = hit.position;
    }

    private void SetDragPose(bool dragged)
    {
        if (!HasAnimator || !HasParameter(IsDraggedId))
            return;
        animator.SetBool(IsDraggedId, dragged);
    }

    private bool TriggerGetUp()
    {
        if (!HasAnimator || !HasParameter(GetUpId))
            return false;
        animator.SetTrigger(GetUpId);
        return true;
    }

    private bool HasParameter(int parameterHash)
    {
        AnimatorControllerParameter[] parameters = animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].nameHash == parameterHash)
                return true;
        }
        return false;
    }

    private void OnDisable()
    {
        DraggableRegistry.Unregister(this);
        if (beingDragged)
        {
            beingDragged = false;
            abductor = null;
            SetDragPose(false);
        }
        if (recovering)
            GetUpFinished();
        else if (agent != null && !agent.enabled)
            agent.enabled = true;
        StopMoving();
    }

    private void OnDestroy()
    {
        if (homeInterest != null)
            Destroy(homeInterest.gameObject);
    }

    [ContextMenu("Test Move To Destination")]
    private void TestMoveToDestination()
    {
        if (!Application.isPlaying || testDestination == null)
            return;
        if (!MoveTo(testDestination.position))
            Debug.LogWarning($"{name}: Khong tim duoc duong toi diem thu.", this);
        else
            IsTestingMovement = true;
    }
}
