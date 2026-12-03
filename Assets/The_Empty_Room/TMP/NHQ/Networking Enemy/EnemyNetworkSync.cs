using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Unity.Netcode;
using TER.EnemyAI.Base;
using TER.Player.Core;
using TER.Player.Visibility;
using TER.Flashlight;
using TER.Items;

namespace TER.EnemyAI.Networking
{
    [RequireComponent(typeof(NetworkObject))]
    public class EnemyNetworkSync : NetworkBehaviour
    {
        private const byte FlagShadowFleeing = 1 << 7;

        public struct EnemySyncState : INetworkSerializable, System.IEquatable<EnemySyncState>
        {
            public Vector3 Position;
            public float Yaw;
            public byte StateByte;       // EnemyState
            public byte AnimSpeedByte;   // 0..255 -> 0f..17f m/s (step ~0.067 m/s)
            public byte AngerByte;       // 0..255 -> 0f..1f (Dành cho SensoryBorrowEnemy)
            public byte SpecialFlags;    // Bit 0: SuperChase, Bit 1: Hunting, Bit 2: Reaching, Bit 3: Jumpscaring, Bit 4: ActivelyChasing, Bit 5: HeadTwist, Bit 6: ProximityAggro, Bit 7: ShadowFleeing

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Position);
                serializer.SerializeValue(ref Yaw);
                serializer.SerializeValue(ref StateByte);
                serializer.SerializeValue(ref AnimSpeedByte);
                serializer.SerializeValue(ref AngerByte);
                serializer.SerializeValue(ref SpecialFlags);
            }

            public bool Equals(EnemySyncState other)
            {
                return Vector3.SqrMagnitude(Position - other.Position) < 0.0004f &&
                       Mathf.Abs(Mathf.DeltaAngle(Yaw, other.Yaw)) < 0.5f &&
                       StateByte == other.StateByte &&
                       AnimSpeedByte == other.AnimSpeedByte &&
                       AngerByte == other.AngerByte &&
                       SpecialFlags == other.SpecialFlags;
            }
        }

        private readonly NetworkVariable<EnemySyncState> netState = new NetworkVariable<EnemySyncState>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<float> netEnemyHealth = new NetworkVariable<float>(
            100f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<float> netEnemyMaxHealth = new NetworkVariable<float>(
            100f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        // byte.MaxValue means this spawn does not play a sting. Set before NetworkObject.Spawn.
        private readonly NetworkVariable<byte> spawnClipIndex = new NetworkVariable<byte>(
            byte.MaxValue, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        // Authoritative client ID currently agitating or targeted by SensoryBorrowEnemy (ulong.MaxValue = none).
        private readonly NetworkVariable<ulong> netAggroClientId = new NetworkVariable<ulong>(
            ulong.MaxValue, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private HealthComponent enemyHealth;

        [Header("Cấu hình Đồng bộ AAA")]
        [SerializeField] private float syncInterval = 0.05f; // 20Hz
        [SerializeField] private float remoteLerpSpeed = 15f;
        [SerializeField] private float targetRetargetInterval = 0.25f;

        private EnemyBase baseEnemy;
        private StaticDistanceEnemy staticEnemy;
        private SensoryBorrowEnemy sensoryEnemy;
        private ShadowDiverEnemy shadowEnemy;
        private NavMeshAgent agent;
        private Animator animator;
        private bool hasAnimSpeedParam;
        private bool hasAnimIsMovingParam;
        private bool hasAnimAttackParam;
        private bool hasAnimAttackSpeedParam;
        private bool remoteDeathHandled;
        private bool remoteHeadTwisting;
        private Transform cachedRemoteLookTarget;
        private float nextRemoteLookTargetScanTime;

        private static readonly int AnimHashSpeed = Animator.StringToHash("Speed");
        private static readonly int AnimHashIsMoving = Animator.StringToHash("IsMoving");
        private static readonly int AnimHashAttack = Animator.StringToHash("Attack");
        private static readonly int AnimHashAttackSpeed = Animator.StringToHash("AttackSpeed");

        private float syncTimer;
        private float targetScanTimer;
        private float serverSensorTimer;
        private float clientCheckTimer;
        private bool clientWasDeviceObserving;
        private bool serverWasSensorySuperChasing;
        private ulong serverSensoryPenaltyClientId = ulong.MaxValue;
        private bool localSensoryPenaltyApplied;
        private static readonly HashSet<EnemyNetworkSync> ActiveLocalSensoryPenalties = new HashSet<EnemyNetworkSync>();
        private bool isLockingVictimOnServer;
        private ulong lockedVictimClientId = ulong.MaxValue;
        private int serverJumpscareSessionId;
        private bool localVictimLockedByThisEnemy;
        private int localLockedSessionId = -1;
        private float localVictimLockStartTime = -1f;
        private const float MaxClientJumpscareLockSeconds = 10.5f;
        private GameObject cachedLocalUiOwner;
        private GameObject cachedLocalKillUI;
        private GameObject cachedLocalStalkUI;
        private AudioSource remoteAttack3DAudioSource;

        public bool IsLockingVictimOnServer => isLockingVictimOnServer;
        public bool IsAggroOnLocalPlayer =>
            NetworkManager.Singleton != null &&
            netAggroClientId.Value != ulong.MaxValue &&
            netAggroClientId.Value == NetworkManager.Singleton.LocalClientId;

        private readonly RaycastHit[] sensorRayHits = new RaycastHit[16];
        private float nextFlashlightReactTime = 0f;

        private void Awake()
        {
            baseEnemy = GetComponent<EnemyBase>();
            staticEnemy = GetComponent<StaticDistanceEnemy>();
            sensoryEnemy = GetComponent<SensoryBorrowEnemy>();
            shadowEnemy = GetComponent<ShadowDiverEnemy>();
            agent = GetComponent<NavMeshAgent>();
            baseEnemy?.EnsureAnimatorSetup();
            animator = GetComponentInChildren<Animator>(true);
            enemyHealth = GetComponent<HealthComponent>();

            CacheAnimatorParams();
        }

        private void CacheAnimatorParams()
        {
            if (animator == null || animator.runtimeAnimatorController == null) return;

            AnimatorControllerParameter[] parameters = animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                int hash = parameters[i].nameHash;
                AnimatorControllerParameterType type = parameters[i].type;

                if (hash == AnimHashSpeed && type == AnimatorControllerParameterType.Float) hasAnimSpeedParam = true;
                else if (hash == AnimHashIsMoving && type == AnimatorControllerParameterType.Bool) hasAnimIsMovingParam = true;
                else if (hash == AnimHashAttack && type == AnimatorControllerParameterType.Trigger) hasAnimAttackParam = true;
                else if (hash == AnimHashAttackSpeed && type == AnimatorControllerParameterType.Float) hasAnimAttackSpeedParam = true;
            }
        }

        private void Start()
        {
            // Nếu đang chơi Single-player (không bật mạng), tự động tắt script đồng bộ này để game chạy 100% như gốc
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
            {
                if (agent != null) agent.enabled = true;
                if (baseEnemy != null) baseEnemy.enabled = true;
                enabled = false;
            }
        }

        public override void OnNetworkSpawn()
        {
            if (enemyHealth == null)
                enemyHealth = GetComponent<HealthComponent>();

            // Enforce 3D spatial audio with Linear rolloff on BOTH Server and Clients for all 3 enemy types.
            staticEnemy?.ConfigureMultiplayerAudio();
            sensoryEnemy?.ConfigureMultiplayerAudio();
            shadowEnemy?.ConfigureMultiplayerAudio();

            if (IsServer)
            {
                if (NetworkManager != null)
                {
                    NetworkManager.OnClientDisconnectCallback += HandleServerClientDisconnect;
                }

                var reporter = GetComponent<TER.Combat.EnemyDeathReporter>();
                if (reporter == null || !reporter.HasAppliedDifficultyStats)
                {
                    TER.Combat.EnemyDeathReporter.Ensure(gameObject);
                }

                // MÁY CHỦ: Bật NavMeshAgent và gắn vào NavMesh trước, rồi mới bật AI gốc
                if (agent != null)
                {
                    agent.enabled = true;
                    agent.Warp(transform.position);
                }
                if (baseEnemy != null) baseEnemy.enabled = true;

                if (enemyHealth != null)
                {
                    enemyHealth.isNetworkControlled = true;
                    enemyHealth.isServerAuthority = true;
                    netEnemyMaxHealth.Value = enemyHealth.MaxHealth;
                    netEnemyHealth.Value = enemyHealth.CurrentHealth;
                    enemyHealth.OnServerHealthModified += HandleServerEnemyHealthModified;
                }
            }
            else
            {
                // MÁY KHÁCH (CLIENT): Tắt AI gốc và NavMeshAgent để đi theo sự điều khiển của Host
                if (baseEnemy != null) baseEnemy.enabled = false;
                if (agent != null) agent.enabled = false;

                TER.Combat.EnemyDeathReporter.ApplyGddDifficultyStats(gameObject);
                if (enemyHealth == null) enemyHealth = GetComponent<HealthComponent>();
                if (enemyHealth != null)
                {
                    enemyHealth.isNetworkControlled = true;
                    enemyHealth.isServerAuthority = false;
                    // Prefer Server-synced MaxHealth so Client health bars stay exact even if RoomConfig arrives late.
                    if (netEnemyMaxHealth.Value > 0f)
                    {
                        enemyHealth.ConfigureGddStats(netEnemyMaxHealth.Value, 1f);
                    }
                    enemyHealth.ApplyNetworkHealth(netEnemyHealth.Value);
                    netEnemyMaxHealth.OnValueChanged += HandleClientEnemyMaxHealthChanged;
                    netEnemyHealth.OnValueChanged += HandleClientEnemyHealthChanged;
                }

                // Giữ đăng ký trong danh sách tĩnh để SensoryDevice (phím T) và đèn trên máy Client vẫn nhận diện được quái
                if (sensoryEnemy != null && !SensoryBorrowEnemy.AllEnemies.Contains(sensoryEnemy))
                {
                    SensoryBorrowEnemy.AllEnemies.Add(sensoryEnemy);
                }
                if (shadowEnemy != null && !ShadowDiverEnemy.activeDivers.Contains(shadowEnemy))
                {
                    ShadowDiverEnemy.activeDivers.Add(shadowEnemy);
                }

                netState.OnValueChanged += OnNetStateChanged;
                ApplyRemoteVisualState(netState.Value, default);
            }

            PlayArmedSpawnSound();
        }

        // Called by the spawner before Spawn so the chosen clip arrives with the object.
        public void ArmSpawnSound(byte clipIndex)
        {
            spawnClipIndex.Value = clipIndex;
        }

        private void PlayArmedSpawnSound()
        {
            if (!IsClient)
                return;

            byte index = spawnClipIndex.Value;
            if (index == byte.MaxValue)
                return;

            EnemySpawnerNetwork.PlaySpawnSting(index, transform.position);
        }

        public override void OnNetworkDespawn()
        {
            if (localVictimLockedByThisEnemy)
            {
                UnlockLocalVictimFromJumpscare(victimStillAlive: true);
            }
            ClearLocalSensoryPenalty();

            if (IsServer)
            {
                if (NetworkManager != null)
                {
                    NetworkManager.OnClientDisconnectCallback -= HandleServerClientDisconnect;
                }
                if (serverWasSensorySuperChasing)
                {
                    serverWasSensorySuperChasing = false;
                    ulong prevClient = serverSensoryPenaltyClientId;
                    serverSensoryPenaltyClientId = ulong.MaxValue;
                    SyncSensoryPenaltyClientRpc(prevClient, false);
                }
                if (isLockingVictimOnServer)
                {
                    ServerEndJumpscare(playVanishAtCurrentPos: false, transform.position, victimStillAlive: true);
                }
                if (enemyHealth != null)
                    enemyHealth.OnServerHealthModified -= HandleServerEnemyHealthModified;
            }
            else
            {
                netEnemyMaxHealth.OnValueChanged -= HandleClientEnemyMaxHealthChanged;
                netEnemyHealth.OnValueChanged -= HandleClientEnemyHealthChanged;
                netState.OnValueChanged -= OnNetStateChanged;
                if (staticEnemy != null)
                {
                    staticEnemy.ApplyRemoteStatePresentation(EnemyState.Idle);
                }
                if (sensoryEnemy != null)
                {
                    sensoryEnemy.StopChaseAndResetAudioFromNetwork(false);
                    SensoryBorrowEnemy.AllEnemies.Remove(sensoryEnemy);
                }
                if (shadowEnemy != null)
                {
                    StopAllShadowAttackAudio();
                    ShadowDiverEnemy.activeDivers.Remove(shadowEnemy);
                    shadowEnemy.RestoreDarkenedLights();
                }
            }
        }

        private void OnDisable()
        {
            if (localVictimLockedByThisEnemy)
            {
                UnlockLocalVictimFromJumpscare(victimStillAlive: true);
            }
            ClearLocalSensoryPenalty();
        }

        public override void OnDestroy()
        {
            if (localVictimLockedByThisEnemy)
            {
                UnlockLocalVictimFromJumpscare(victimStillAlive: true);
            }
            ClearLocalSensoryPenalty();
            if (sensoryEnemy != null) SensoryBorrowEnemy.AllEnemies.Remove(sensoryEnemy);
            if (shadowEnemy != null) ShadowDiverEnemy.activeDivers.Remove(shadowEnemy);
            base.OnDestroy();
        }

        private void HandleServerClientDisconnect(ulong clientId)
        {
            if (!IsServer || !IsSpawned) return;

            if (isLockingVictimOnServer && clientId == lockedVictimClientId)
            {
                ServerEndJumpscare(playVanishAtCurrentPos: false, transform.position, victimStillAlive: false);
                if (shadowEnemy != null)
                    shadowEnemy.CancelCinematicAttackFromNetwork();
                if (baseEnemy != null)
                    baseEnemy.SetNetworkTarget(null);
            }
        }

        private void HandleServerEnemyHealthModified(float currentHp)
        {
            if (IsServer && IsSpawned)
                netEnemyHealth.Value = currentHp;
        }

        private void HandleClientEnemyMaxHealthChanged(float prev, float current)
        {
            if (IsServer || enemyHealth == null || current <= 0f) return;
            enemyHealth.ConfigureGddStats(current, 1f);
            enemyHealth.ApplyNetworkHealth(netEnemyHealth.Value);
        }

        private void HandleClientEnemyHealthChanged(float prev, float current)
        {
            if (IsServer || enemyHealth == null) return;

            enemyHealth.ApplyNetworkHealth(current);

            if (current <= 0f)
            {
                HandleRemoteDeathVisuals();
            }
            else if (current < prev - 0.01f)
            {
                baseEnemy?.TriggerHitFeedback();
            }
        }

        private void HandleRemoteDeathVisuals()
        {
            if (remoteDeathHandled) return;
            remoteDeathHandled = true;

            if (localVictimLockedByThisEnemy)
            {
                UnlockLocalVictimFromJumpscare(victimStillAlive: true);
            }
            ClearLocalSensoryPenalty();

            Collider[] colliders = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] != null)
                    colliders[i].enabled = false;
            }

            if (staticEnemy != null)
            {
                staticEnemy.ApplyRemoteStatePresentation(EnemyState.Dead);
            }

            if (sensoryEnemy != null)
            {
                sensoryEnemy.StopChaseAndResetAudioFromNetwork(false);
            }

            if (shadowEnemy != null)
            {
                StopAllShadowAttackAudio();
                ShadowDiverEnemy.activeDivers.Remove(shadowEnemy);
                shadowEnemy.RestoreDarkenedLights();
            }

            baseEnemy?.TriggerDeathAnimation();
        }

        private void Update()
        {
            if (!IsSpawned) return;

            if (IsServer)
            {
                UpdateServerAIAdapter();
                UpdateServerNetworkSync();
            }
            else
            {
                InterpolateRemoteEnemy();
            }

            // Local victim watchdog (runs on BOTH Host and Client): guarantees victim can never stay locked
            // if this enemy died, got stunned, released its server lock, or timed out.
            if (localVictimLockedByThisEnemy)
            {
                bool enemyIncapacitated;
                if (IsServer)
                {
                    EnemyState serverState = baseEnemy != null ? baseEnemy.CurrentState : EnemyState.Idle;
                    enemyIncapacitated = serverState == EnemyState.Dead
                        || serverState == EnemyState.Stun
                        || (enemyHealth != null && enemyHealth.IsDead)
                        || !isLockingVictimOnServer;
                }
                else
                {
                    enemyIncapacitated = remoteDeathHandled
                        || (enemyHealth != null && enemyHealth.IsDead)
                        || (EnemyState)netState.Value.StateByte == EnemyState.Dead
                        || (EnemyState)netState.Value.StateByte == EnemyState.Stun;
                }

                bool lockTimedOut = localVictimLockStartTime > 0f
                    && (Time.time - localVictimLockStartTime) > MaxClientJumpscareLockSeconds;

                if (enemyIncapacitated || lockTimedOut)
                {
                    UnlockLocalVictimFromJumpscare(victimStillAlive: true);
                }
            }

            // Chạy kiểm tra tương tác người chơi tại máy cục bộ (cả Host lẫn Client)
            UpdateLocalPlayerInteractions();
        }

        private void LateUpdate()
        {
            if (!IsSpawned || IsServer || remoteDeathHandled || sensoryEnemy == null) return;

            if (remoteHeadTwisting && Time.time >= nextRemoteLookTargetScanTime)
            {
                nextRemoteLookTargetScanTime = Time.time + 0.2f;
                cachedRemoteLookTarget = ResolveAggroClientTransform() ?? FindClosestActivePlayerTransform();
            }

            sensoryEnemy.TickHeadTwist(cachedRemoteLookTarget, remoteHeadTwisting);
        }

        private Transform ResolveAggroClientTransform()
        {
            ulong aggroId = netAggroClientId.Value;
            if (aggroId == ulong.MaxValue) return null;

            var allPlayers = PlayerVisibilityController.ActivePlayers;
            for (int i = 0; i < allPlayers.Count; i++)
            {
                var p = allPlayers[i];
                if (p == null || p.isInLobby || !p.gameObject.activeInHierarchy) continue;
                if (p.OwnerClientId == aggroId)
                    return p.transform;
            }

            return null;
        }

        private Transform FindClosestActivePlayerTransform()
        {
            var allPlayers = PlayerVisibilityController.ActivePlayers;
            Transform best = null;
            float bestSqr = float.MaxValue;

            for (int i = 0; i < allPlayers.Count; i++)
            {
                var p = allPlayers[i];
                if (p == null || p.isInLobby || !p.gameObject.activeInHierarchy) continue;

                float sqr = (p.transform.position - transform.position).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = p.transform;
                }
            }

            return best;
        }

        // =========================================================================
        // 1. LOGIC TRÊN SERVER: ĐỔI MỤC TIÊU ĐA NGƯỜI CHƠI & ĐỒNG BỘ SỰ KIỆN
        // =========================================================================
        private void UpdateServerAIAdapter()
        {
            // Server-side watchdog: immediately release any jumpscare lock if the victim disconnected or this enemy is incapacitated.
            if (isLockingVictimOnServer)
            {
                bool victimDisconnected = lockedVictimClientId != ulong.MaxValue
                    && (NetworkManager.Singleton == null
                        || !NetworkManager.Singleton.ConnectedClients.TryGetValue(lockedVictimClientId, out var victimClient)
                        || victimClient == null
                        || victimClient.PlayerObject == null);

                EnemyState state = baseEnemy != null ? baseEnemy.CurrentState : EnemyState.Idle;
                bool isIncapacitated = state == EnemyState.Dead
                    || state == EnemyState.Stun
                    || (enemyHealth != null && enemyHealth.IsDead);
                bool shadowReleased = shadowEnemy != null
                    && !shadowEnemy.IsReaching
                    && !shadowEnemy.IsJumpscaring;

                if (victimDisconnected || isIncapacitated || shadowReleased)
                {
                    ServerEndJumpscare(playVanishAtCurrentPos: false, transform.position, victimStillAlive: !victimDisconnected);
                    if (victimDisconnected)
                    {
                        if (shadowEnemy != null)
                            shadowEnemy.CancelCinematicAttackFromNetwork();
                        if (baseEnemy != null)
                            baseEnemy.SetNetworkTarget(null);
                    }
                }
            }

            targetScanTimer += Time.deltaTime;
            if (targetScanTimer >= targetRetargetInterval)
            {
                targetScanTimer = 0f;
                UpdateBestPlayerTargetOnServer();
            }

            // Server-exclusive sensor pass: evaluates stare cones (SensoryBorrow) and flashlight beams (ShadowDiver)
            // directly on Server using synced player transforms/camera pitch so latency cannot cause false hits.
            serverSensorTimer += Time.deltaTime;
            if (serverSensorTimer >= 0.08f)
            {
                serverSensorTimer = 0f;
                UpdateServerSensors();
            }
        }

        private void UpdateServerSensors()
        {
            if (!IsServer || baseEnemy == null) return;
            if (enemyHealth != null && enemyHealth.IsDead) return;
            if (sensoryEnemy == null && shadowEnemy == null) return;

            var allPlayers = PlayerVisibilityController.ActivePlayers;
            for (int i = 0; i < allPlayers.Count; i++)
            {
                var p = allPlayers[i];
                if (p == null || p.isInLobby || !p.gameObject.activeInHierarchy) continue;

                var survival = p.GetComponent<TER.Player.Survival.PlayerSurvivalState>();
                if (survival != null && !survival.IsAlive) continue;

                var playerHealth = p.GetComponent<HealthComponent>();
                if (playerHealth != null && (playerHealth.IsDead || playerHealth.IsRespawnProtected)) continue;

                ulong clientId = p.OwnerClientId;

                // 1. SENSORY BORROW: Server-exclusive stare cone + obstacle LoS detection (aligned with centerScreenTolerance).
                if (sensoryEnemy != null)
                {
                    float allowedRange = sensoryEnemy.maxStareDistance + 1.5f;
                    if (ValidatePlayerConeAndLoSOnServer(
                            clientId,
                            allowedRange,
                            minDot: 0.88f,
                            obstacleMask: sensoryEnemy.obstacleMask,
                            requireFlashlightOn: false,
                            out Transform starrer,
                            out _))
                    {
                        sensoryEnemy.NotifyNetworkStare(starrer);
                    }
                }

                // 2. SHADOW DIVER: Server-exclusive flashlight beam + cone + obstacle LoS detection.
                // Both the grabbed victim (matching Single-player self-rescue) and teammates can break the grab with flashlight.
                if (shadowEnemy != null && Time.time >= nextFlashlightReactTime)
                {
                    FlashlightController fc = p.GetComponent<FlashlightController>();
                    if (fc == null || !fc.IsBeamActiveForServer)
                        continue;

                    float beamRange = fc.Range + 1.5f;
                    float minDot = Mathf.Cos((fc.SpotAngle * 0.5f + 8f) * Mathf.Deg2Rad);
                    LayerMask obstacleMask = LayerMask.GetMask("Default", "Wall", "Obstacle", "Door", "Wardrobes");

                    if (ValidatePlayerConeAndLoSOnServer(
                            clientId,
                            beamRange,
                            minDot,
                            obstacleMask,
                            requireFlashlightOn: true,
                            out _,
                            out Vector3 shinerPos))
                    {
                        ApplyValidatedFlashlightReactionOnServer(shinerPos);
                        break;
                    }
                }
            }
        }

        private void UpdateBestPlayerTargetOnServer()
        {
            if (baseEnemy == null) return;

            // Keep locked onto the active Jumpscare victim until ServerEndJumpscare releases the state.
            if (isLockingVictimOnServer) return;

            var allPlayers = PlayerVisibilityController.ActivePlayers;
            Transform closestAlivePlayer = null;
            float closestAliveDist = float.MaxValue;
            Transform closestDownedPlayer = null;
            float closestDownedDist = float.MaxValue;

            Transform activeRadarPlayer = null;
            float closestRadarDist = float.MaxValue;

            for (int i = 0; i < allPlayers.Count; i++)
            {
                var p = allPlayers[i];
                if (p == null || p.isInLobby || !p.gameObject.activeInHierarchy) continue;

                var survival = p.GetComponent<TER.Player.Survival.PlayerSurvivalState>();
                if (survival != null && survival.IsCompletelyDead) continue;

                // Skip dead or temporarily respawn-protected players so enemies target valid teammates instead.
                var playerHealth = p.GetComponent<HealthComponent>();
                if (playerHealth != null && (playerHealth.IsDead || playerHealth.IsRespawnProtected)) continue;

                // Bỏ qua người chơi đang đứng trong khu vực Base an toàn tuyệt đối (GDD Mục 2)
                if (TER.Combat.BaseSafeZone.IsPositionSafe(p.transform.position)) continue;

                float d = Vector3.Distance(transform.position, p.transform.position);
                bool isDowned = survival != null && survival.IsDowned;

                if (!isDowned)
                {
                    if (d < closestAliveDist)
                    {
                        closestAliveDist = d;
                        closestAlivePlayer = p.transform;
                    }
                }
                else if (d < closestDownedDist)
                {
                    closestDownedDist = d;
                    closestDownedPlayer = p.transform;
                }

                // Kiểm tra xem người chơi này có đang bật Radar không
                var radar = p.GetComponent<RadarSystem>();
                if (radar == null) radar = p.GetComponentInChildren<RadarSystem>(true);
                if (!isDowned && radar != null && radar.IsRadarActive && d < closestRadarDist)
                {
                    closestRadarDist = d;
                    activeRadarPlayer = p.transform;
                }
            }

            Transform closestPlayer = closestAlivePlayer != null ? closestAlivePlayer : closestDownedPlayer;

            // Nếu là StaticDistanceEnemy và có người đang bật Radar -> Ưu tiên bắt sóng người đó,
            // trừ khi đang có người chơi khác đứng ngay trong tầm tấn công cận chiến!
            if (staticEnemy != null)
            {
                if (activeRadarPlayer != null)
                {
                    staticEnemy.SetNetworkRadarSignal(true, activeRadarPlayer.position);

                    bool someoneInMeleeRange = closestAlivePlayer != null &&
                                               closestAliveDist <= staticEnemy.proximityAttackRadius + 0.5f;
                    if (staticEnemy.CurrentState != EnemyState.Attacking && !someoneInMeleeRange)
                    {
                        closestPlayer = activeRadarPlayer;
                    }
                }
                else
                {
                    staticEnemy.SetNetworkRadarSignal(false, Vector3.zero);
                }
            }

            if (closestPlayer != null)
            {
                baseEnemy.SetNetworkTarget(closestPlayer);
            }
        }

        private void UpdateServerNetworkSync()
        {
            syncTimer += Time.deltaTime;
            if (syncTimer < syncInterval) return;
            syncTimer = 0f;

            EnemyState currentState = baseEnemy != null ? baseEnemy.CurrentState : EnemyState.Idle;

            float animSpeed = 0f;
            if (currentState != EnemyState.Dead)
            {
                if (animator != null && hasAnimSpeedParam)
                {
                    animSpeed = animator.GetFloat(AnimHashSpeed);
                }
                else if (agent != null && agent.enabled)
                {
                    animSpeed = agent.velocity.magnitude;
                }
            }

            byte angerByte = 0;
            byte flags = 0;

            if (sensoryEnemy != null)
            {
                float dangerPct = sensoryEnemy.DangerPercentage;
                bool isSuperChasingNow = sensoryEnemy.IsSuperChasing;
                bool isHeadTwistingNow = sensoryEnemy.IsHeadTwisting;

                angerByte = (byte)Mathf.RoundToInt(Mathf.Clamp01(dangerPct) * 255f);
                if (isSuperChasingNow)
                    flags |= (1 << 0);
                if (isHeadTwistingNow)
                    flags |= (1 << 5);
                if (sensoryEnemy.LastAggroReason == SensoryAggroReason.Proximity)
                    flags |= (1 << 6);

                ulong desiredAggroClientId = ulong.MaxValue;
                if ((dangerPct > 0.01f || isSuperChasingNow || isHeadTwistingNow) && baseEnemy != null)
                {
                    Transform targetTf = baseEnemy.CurrentTargetPlayer;
                    if (targetTf != null)
                    {
                        var targetNet = targetTf.GetComponentInParent<NetworkObject>();
                        if (targetNet != null)
                            desiredAggroClientId = targetNet.OwnerClientId;
                    }
                }

                if (netAggroClientId.Value != desiredAggroClientId)
                    netAggroClientId.Value = desiredAggroClientId;

                if (isSuperChasingNow && !serverWasSensorySuperChasing)
                {
                    serverWasSensorySuperChasing = true;
                    serverSensoryPenaltyClientId = desiredAggroClientId;
                    SyncSensoryPenaltyClientRpc(desiredAggroClientId, true);
                }
                else if (!isSuperChasingNow && serverWasSensorySuperChasing)
                {
                    serverWasSensorySuperChasing = false;
                    ulong prevClient = serverSensoryPenaltyClientId;
                    serverSensoryPenaltyClientId = ulong.MaxValue;
                    SyncSensoryPenaltyClientRpc(prevClient, false);
                }
            }

            if (shadowEnemy != null)
            {
                if (shadowEnemy.IsHuntingMode) flags |= (1 << 1);
                if (shadowEnemy.IsReaching) flags |= (1 << 2);
                if (shadowEnemy.IsJumpscaring) flags |= (1 << 3);
                if (shadowEnemy.IsActivelyChasing) flags |= (1 << 4);
                if (shadowEnemy.IsFleeing) flags |= FlagShadowFleeing;
            }

            EnemySyncState newState = new EnemySyncState
            {
                Position = transform.position,
                Yaw = transform.eulerAngles.y,
                StateByte = (byte)currentState,
                AnimSpeedByte = (byte)Mathf.RoundToInt(Mathf.Clamp(animSpeed, 0f, 17f) * 15f),
                AngerByte = angerByte,
                SpecialFlags = flags
            };

            if (!newState.Equals(netState.Value))
            {
                netState.Value = newState;
            }
        }

        // =========================================================================
        // 2. LOGIC TRÊN CLIENT: NỘI SUY VỊ TRÍ, HÌNH ẢNH & TƯƠNG TÁC ĐÈN PIN/MẮT NHÌN
        // =========================================================================
        private void InterpolateRemoteEnemy()
        {
            EnemySyncState state = netState.Value;
            if (state.Position == Vector3.zero && state.StateByte == 0) return;
            if (remoteDeathHandled || (EnemyState)state.StateByte == EnemyState.Dead) return;

            // Nếu quái dịch chuyển tức thời (như ShadowDiver VanishAndRelocate > 6m) -> Warp ngay lập tức
            if (Vector3.Distance(transform.position, state.Position) > 6f)
            {
                transform.position = state.Position;
                transform.rotation = Quaternion.Euler(0f, state.Yaw, 0f);
            }
            else
            {
                transform.position = Vector3.Lerp(transform.position, state.Position, Time.deltaTime * remoteLerpSpeed);
                float smoothedYaw = Mathf.LerpAngle(transform.eulerAngles.y, state.Yaw, Time.deltaTime * remoteLerpSpeed);
                transform.rotation = Quaternion.Euler(0f, smoothedYaw, 0f);
            }

            if (animator != null)
            {
                float targetSpeed = state.AnimSpeedByte / 15f;
                if (hasAnimSpeedParam)
                {
                    animator.SetFloat(AnimHashSpeed, targetSpeed, 0.1f, Time.deltaTime);
                }
                if (hasAnimIsMovingParam)
                {
                    animator.SetBool(AnimHashIsMoving, targetSpeed > 0.15f);
                }
                baseEnemy?.ApplyLocomotionAnimSpeed(targetSpeed);
            }
        }

        private void OnNetStateChanged(EnemySyncState previous, EnemySyncState current)
        {
            ApplyRemoteVisualState(current, previous);
        }

        private void ApplyRemoteVisualState(EnemySyncState current, EnemySyncState previous)
        {
            EnemyState newState = (EnemyState)current.StateByte;
            baseEnemy?.SetSyncedStateForClient(newState);

            if (newState == EnemyState.Dead)
            {
                HandleRemoteDeathVisuals();
                return;
            }

            bool isStunned = (newState == EnemyState.Stun);
            baseEnemy?.SetStunAnimation(isStunned);
            if (isStunned && localVictimLockedByThisEnemy)
            {
                UnlockLocalVictimFromJumpscare(victimStillAlive: true);
            }
            if (isStunned)
            {
                ClearLocalSensoryPenalty();
            }

            // 1. Đồng bộ Tàng hình / Hiện hình, Thanh máu và Nhạc rượt đuổi cho StaticDistanceEnemy
            if (staticEnemy != null)
            {
                staticEnemy.ApplyRemoteStatePresentation(newState);
            }

            // 2. Đồng bộ độ giận dữ (DangerPercentage), animation Running/Walking, head-twist và âm thanh cho SensoryBorrowEnemy
            if (sensoryEnemy != null)
            {
                float syncedAnger = (current.AngerByte / 255f) * sensoryEnemy.maxToleranceTime;
                sensoryEnemy.SetSyncedAngerForClient(syncedAnger);

                bool isSuperChase = (current.SpecialFlags & (1 << 0)) != 0;
                bool wasSuperChase = (previous.SpecialFlags & (1 << 0)) != 0;
                remoteHeadTwisting = (current.SpecialFlags & (1 << 5)) != 0;
                sensoryEnemy.SetChasingAnimation(isSuperChase);

                if (!isSuperChase)
                {
                    if (wasSuperChase)
                    {
                        sensoryEnemy.StopChaseAndResetAudioFromNetwork(false);
                    }

                    if (syncedAnger > 0.05f && sensoryEnemy.buildUpSource != null && sensoryEnemy.lookClip != null)
                    {
                        if (!sensoryEnemy.buildUpSource.isPlaying)
                        {
                            sensoryEnemy.buildUpSource.clip = sensoryEnemy.lookClip;
                            sensoryEnemy.buildUpSource.loop = true;
                            sensoryEnemy.buildUpSource.Play();
                        }
                        sensoryEnemy.buildUpSource.volume = sensoryEnemy.DangerPercentage;
                    }
                    else if (syncedAnger <= 0.05f && sensoryEnemy.buildUpSource != null && sensoryEnemy.buildUpSource.isPlaying)
                    {
                        sensoryEnemy.buildUpSource.Stop();
                    }
                }
                else if (isSuperChase && !wasSuperChase)
                {
                    bool isProximityAggro = (current.SpecialFlags & (1 << 6)) != 0;
                    SensoryAggroReason aggroReason = isProximityAggro ? SensoryAggroReason.Proximity : SensoryAggroReason.Stare;
                    sensoryEnemy.SetSyncedSuperChasingForClient(true);
                    sensoryEnemy.TriggerSuperChaseFromNetwork(aggroReason);
                }
            }

            // 3. Đồng bộ Tiếng thét, Nhạc rượt đuổi và Animation bỏ chạy (Flee) cho ShadowDiverEnemy
            if (shadowEnemy != null)
            {
                bool isChasing = (current.SpecialFlags & (1 << 4)) != 0;
                bool wasChasing = (previous.SpecialFlags & (1 << 4)) != 0;
                bool isFleeing = (current.SpecialFlags & FlagShadowFleeing) != 0;

                shadowEnemy.SetChasingAnimation(isChasing || isFleeing);

                if (isChasing && !wasChasing)
                {
                    shadowEnemy.TriggerChaseAudioFromNetwork();
                }
                else if (!isChasing && wasChasing)
                {
                    shadowEnemy.EndChaseAudioFromNetwork();
                }
            }
        }

        private void UpdateLocalPlayerInteractions()
        {
            // Direct staring (SensoryBorrow) and flashlight beams (ShadowDiver) are now evaluated 100% on Server
            // inside UpdateServerSensors(). Only local-only SensoryDevice (T key) observation is forwarded here.
            if (sensoryEnemy == null) return;

            clientCheckTimer += Time.deltaTime;
            if (clientCheckTimer < 0.15f) return;
            clientCheckTimer = 0f;

            GameObject localPlayer = NetworkManager.Singleton?.LocalClient?.PlayerObject?.gameObject;
            if (localPlayer == null) return;

            var localVis = localPlayer.GetComponent<PlayerVisibilityController>();
            if (localVis != null && localVis.isInLobby) return;

            var survival = localPlayer.GetComponent<TER.Player.Survival.PlayerSurvivalState>();
            if (survival != null && !survival.IsAlive) return;

            ulong localId = (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                ? NetworkManager.Singleton.LocalClientId
                : 0;

            bool observedByDevice = sensoryEnemy.isObservedByDevice;
            if (observedByDevice != clientWasDeviceObserving)
            {
                clientWasDeviceObserving = observedByDevice;
                if (observedByDevice)
                    ReportPlayerStare(true, localId, observedByDevice: true);
            }
            else if (observedByDevice)
            {
                ReportPlayerStare(true, localId, observedByDevice: true);
            }
        }

        // =========================================================================
        // 3. SERVER-AUTHORITATIVE VALIDATION & AAA 4-STEP JUMPSCARE RPCs
        // =========================================================================

        private bool ValidatePlayerConeAndLoSOnServer(
            ulong clientId,
            float maxRange,
            float minDot,
            LayerMask obstacleMask,
            bool requireFlashlightOn,
            out Transform validPlayerTransform,
            out Vector3 shinerWorldPos)
        {
            validPlayerTransform = null;
            shinerWorldPos = Vector3.zero;
            if (!IsServer || NetworkManager.Singleton == null) return false;
            if (!NetworkManager.Singleton.ConnectedClients.TryGetValue(clientId, out var client) || client.PlayerObject == null)
                return false;

            GameObject playerObj = client.PlayerObject.gameObject;
            var survival = playerObj.GetComponent<TER.Player.Survival.PlayerSurvivalState>();
            if (survival != null && !survival.IsAlive)
                return false;

            if (requireFlashlightOn)
            {
                FlashlightController fc = playerObj.GetComponent<FlashlightController>();
                if (fc == null || !fc.IsBeamActiveForServer)
                    return false;
            }

            Camera cam = playerObj.GetComponentInChildren<Camera>(true);
            Transform eye = cam != null ? cam.transform : playerObj.transform;
            Vector3 origin = eye.position;
            Vector3 target = transform.position + Vector3.up * 1.5f;
            Vector3 toEnemy = target - origin;

            float distSq = toEnemy.sqrMagnitude;
            if (distSq > maxRange * maxRange || distSq < 0.0001f)
                return false;

            float dist = Mathf.Sqrt(distSq);
            Vector3 dir = toEnemy / dist;
            if (Vector3.Dot(eye.forward, dir) < minDot)
                return false;

            // Use RaycastNonAlloc and skip the player's and enemy's own colliders so player capsules
            // never mask walls/doors/wardrobes behind them.
            if (obstacleMask.value != 0)
            {
                Vector3 rayOrigin = origin + dir * 0.2f;
                float rayDist = Mathf.Max(0.05f, dist - 0.2f);
                int hitCount = Physics.RaycastNonAlloc(
                    rayOrigin,
                    dir,
                    sensorRayHits,
                    rayDist,
                    obstacleMask,
                    QueryTriggerInteraction.Ignore);

                for (int i = 0; i < hitCount; i++)
                {
                    Collider col = sensorRayHits[i].collider;
                    if (col == null) continue;
                    if (col.transform.IsChildOf(transform) || col.transform.root == playerObj.transform)
                        continue;

                    return false;
                }

                // Reverse cast catches single-sided wall MeshColliders when queriesHitBackfaces is disabled.
                int reverseHitCount = Physics.RaycastNonAlloc(
                    target,
                    -dir,
                    sensorRayHits,
                    rayDist,
                    obstacleMask,
                    QueryTriggerInteraction.Ignore);

                for (int i = 0; i < reverseHitCount; i++)
                {
                    Collider col = sensorRayHits[i].collider;
                    if (col == null) continue;
                    if (col.transform.IsChildOf(transform) || col.transform.root == playerObj.transform)
                        continue;

                    return false;
                }
            }

            validPlayerTransform = playerObj.transform;
            shinerWorldPos = playerObj.transform.position;
            return true;
        }

        private void ReportPlayerStare(bool isStaring, ulong starrerClientId, bool observedByDevice)
        {
            if (IsServer)
            {
                ExecutePlayerStareOnServer(isStaring, starrerClientId, observedByDevice);
            }
            else
            {
                ReportPlayerStareServerRpc(isStaring, observedByDevice);
            }
        }

        private void ExecutePlayerStareOnServer(bool isStaring, ulong starrerClientId, bool observedByDevice)
        {
            if (sensoryEnemy == null || !isStaring) return;

            Transform starrerTransform = null;
            if (observedByDevice)
            {
                if (NetworkManager.Singleton != null &&
                    NetworkManager.Singleton.ConnectedClients.TryGetValue(starrerClientId, out var client) &&
                    client.PlayerObject != null)
                {
                    GameObject playerObj = client.PlayerObject.gameObject;
                    var vis = playerObj.GetComponent<PlayerVisibilityController>();
                    var survival = playerObj.GetComponent<TER.Player.Survival.PlayerSurvivalState>();
                    var health = playerObj.GetComponent<HealthComponent>();

                    if ((vis != null && vis.isInLobby) ||
                        (survival != null && !survival.IsAlive) ||
                        (health != null && (health.IsDead || health.IsRespawnProtected)))
                    {
                        return;
                    }

                    starrerTransform = playerObj.transform;
                }
                else
                {
                    return;
                }
            }
            else
            {
                // Server-authoritative cone & obstacle validation (prevents latency/wall/spoofed stare triggers).
                float allowedRange = sensoryEnemy.maxStareDistance + 2.5f;
                if (!ValidatePlayerConeAndLoSOnServer(
                        starrerClientId,
                        allowedRange,
                        minDot: 0.85f,
                        obstacleMask: sensoryEnemy.obstacleMask,
                        requireFlashlightOn: false,
                        out starrerTransform,
                        out _))
                {
                    return;
                }
            }

            // Feed the unified grace timer so anger builds at exact 1.0x single-player speed for both Host and Clients.
            sensoryEnemy.NotifyNetworkStare(starrerTransform);
        }

        [Rpc(SendTo.Server)]
        private void ReportPlayerStareServerRpc(bool isStaring, bool observedByDevice, RpcParams rpcParams = default)
        {
            ulong actualSenderId = rpcParams.Receive.SenderClientId;
            ExecutePlayerStareOnServer(isStaring, actualSenderId, observedByDevice);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void SyncSensoryPenaltyClientRpc(ulong aggroClientId, bool active)
        {
            GameObject localPlayer = NetworkManager.Singleton?.LocalClient?.PlayerObject?.gameObject;
            if (localPlayer == null) return;

            if (!localPlayer.TryGetComponent<TER.PlayerSystems.SensoryDevice>(out var sensoryDevice))
                return;

            if (active)
            {
                bool isAffected = (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == aggroClientId)
                                  || (sensoryEnemy != null && sensoryDevice.IsBorrowingEnemy(sensoryEnemy));
                if (!isAffected) return;

                localSensoryPenaltyApplied = true;
                ActiveLocalSensoryPenalties.Add(this);
                sensoryDevice.ApplyNetworkPenalty(true);
            }
            else
            {
                ClearLocalSensoryPenalty();
            }
        }

        private void ClearLocalSensoryPenalty()
        {
            if (!localSensoryPenaltyApplied) return;
            localSensoryPenaltyApplied = false;
            ActiveLocalSensoryPenalties.Remove(this);
            ActiveLocalSensoryPenalties.RemoveWhere(e => e == null);

            if (ActiveLocalSensoryPenalties.Count > 0) return;

            GameObject localPlayer = NetworkManager.Singleton?.LocalClient?.PlayerObject?.gameObject;
            if (localPlayer != null && localPlayer.TryGetComponent<TER.PlayerSystems.SensoryDevice>(out var sensoryDevice))
            {
                sensoryDevice.ApplyNetworkPenalty(false);
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void TriggerStaticAttackAnimClientRpc()
        {
            PlayRemoteAttackAnim(1f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void TriggerAttackAnimClientRpc(float attackSpeed = 1f)
        {
            PlayRemoteAttackAnim(attackSpeed);
        }

        private void PlayRemoteAttackAnim(float attackSpeed)
        {
            if (IsServer || animator == null || remoteDeathHandled) return;
            if (hasAnimAttackSpeedParam)
            {
                animator.SetFloat(AnimHashAttackSpeed, Mathf.Max(0.1f, attackSpeed));
            }
            animator.SetTrigger(AnimHashAttack);
        }

        public void TriggerFlashlightOnDiver(ulong shinerClientId = ulong.MaxValue)
        {
            if (shinerClientId == ulong.MaxValue && NetworkManager.Singleton != null)
                shinerClientId = NetworkManager.Singleton.LocalClientId;

            if (IsServer)
            {
                ExecuteFlashlightOnDiverOnServer(shinerClientId);
            }
            else
            {
                ShineFlashlightOnDiverServerRpc();
            }
        }

        public void ExecuteFlashlightOnDiverOnServer(ulong shinerClientId)
        {
            if (shadowEnemy == null) return;
            if (Time.time < nextFlashlightReactTime) return;

            // Server-authoritative flashlight beam, range, cone & obstacle verification.
            // Both the grabbed victim (self-rescue) and teammates are allowed to shine the flashlight.
            float beamRange = 20.5f;
            float minDot = 0.65f;
            if (NetworkManager.Singleton != null &&
                NetworkManager.Singleton.ConnectedClients.TryGetValue(shinerClientId, out var client) &&
                client.PlayerObject != null)
            {
                FlashlightController fc = client.PlayerObject.GetComponent<FlashlightController>();
                if (fc != null)
                {
                    beamRange = fc.Range + 2.5f;
                    minDot = Mathf.Cos((fc.SpotAngle * 0.5f + 10f) * Mathf.Deg2Rad);
                }
            }

            LayerMask obstacleMask = LayerMask.GetMask("Default", "Wall", "Obstacle", "Door", "Wardrobes");
            if (!ValidatePlayerConeAndLoSOnServer(
                    shinerClientId,
                    beamRange,
                    minDot,
                    obstacleMask,
                    requireFlashlightOn: true,
                    out _,
                    out Vector3 shinerPos))
            {
                return;
            }

            ApplyValidatedFlashlightReactionOnServer(shinerPos);
        }

        private void ApplyValidatedFlashlightReactionOnServer(Vector3 shinerWorldPos)
        {
            nextFlashlightReactTime = Time.time + 0.15f;

            Vector3 vanishPos = transform.position;
            bool wasGrabbing = isLockingVictimOnServer;

            if (wasGrabbing)
            {
                // Call BEFORE TryApplyFlashlightExposureFromServer so the single EndJumpscare RPC
                // unlocks the victim and plays the 3D vanish SFX before CancelCinematicAttack clears lock state.
                ServerEndJumpscare(playVanishAtCurrentPos: true, vanishPos, victimStillAlive: true);
            }

            bool startedNewFlee = shadowEnemy.TryApplyFlashlightExposureFromServer(shinerWorldPos);

            if (!wasGrabbing && startedNewFlee)
            {
                PlayDiverVanish3DClientRpc(vanishPos);
            }
        }

        [Rpc(SendTo.Server)]
        private void ShineFlashlightOnDiverServerRpc(RpcParams rpcParams = default)
        {
            ulong actualSenderId = rpcParams.Receive.SenderClientId;
            ExecuteFlashlightOnDiverOnServer(actualSenderId);
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void PlayShadowAmbient3DClientRpc(int clipIndex)
        {
            shadowEnemy?.PlayAmbientClip3D(clipIndex);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void PlayDiverVanish3DClientRpc(Vector3 vanishPos)
        {
            if (shadowEnemy == null) return;

            StopAllShadowAttackAudio();

            if (shadowEnemy.vanishClip != null)
            {
                EnemyBase.PlayClipAtPoint3D(shadowEnemy.vanishClip, vanishPos + Vector3.up * 1.5f, 1f, 3f, 24f);
            }

            if (shadowEnemy.reachParticles != null)
            {
                shadowEnemy.reachParticles.Stop();
            }
        }

        // ---------------- AAA 4-STEP JUMPSCARE SYNCHRONIZATION ----------------

        /// <summary>
        /// Step 1 & 2 (Server): Locks target state on Server and broadcasts Jumpscare start to victim & teammates.
        /// </summary>
        public void ServerBeginJumpscare(ulong victimClientId, bool isLethalReach)
        {
            if (!IsServer || !IsSpawned) return;
            serverJumpscareSessionId++;
            isLockingVictimOnServer = true;
            lockedVictimClientId = victimClientId;
            BeginJumpscareClientRpc(serverJumpscareSessionId, victimClientId, isLethalReach);
        }

        /// <summary>
        /// Step 2.2 (Server): Broadcasts the approaching cue during lethal reach so victim & teammates stay in sync.
        /// </summary>
        public void ServerTriggerJumpscareApproaching(ulong victimClientId)
        {
            if (!IsServer || !IsSpawned) return;
            TriggerJumpscareApproachingClientRpc(serverJumpscareSessionId, victimClientId);
        }

        /// <summary>
        /// Step 2.5 (Server): Broadcasts exact Jumpscare Apex (full-screen UI + max 2D SFX for victim, 3D scream for teammates).
        /// </summary>
        public void ServerTriggerJumpscareApex(ulong victimClientId, int clipIndex, bool isLethalReach)
        {
            if (!IsServer || !IsSpawned) return;
            TriggerJumpscareApexClientRpc(serverJumpscareSessionId, victimClientId, clipIndex, isLethalReach);
        }

        /// <summary>
        /// Step 4 (Server): Always called on resolution, stun, death, disconnect, or flashlight rescue to unlock victim cleanly.
        /// </summary>
        public void ServerEndJumpscare(bool playVanishAtCurrentPos, Vector3 vanishPos, bool victimStillAlive = true, bool stopAttackAudio = true)
        {
            if (!IsServer || !IsSpawned) return;
            if (!isLockingVictimOnServer && lockedVictimClientId == ulong.MaxValue) return;

            ulong releasedVictim = lockedVictimClientId;
            int endedSession = serverJumpscareSessionId;
            isLockingVictimOnServer = false;
            lockedVictimClientId = ulong.MaxValue;
            EndJumpscareClientRpc(endedSession, releasedVictim, playVanishAtCurrentPos, vanishPos, victimStillAlive, stopAttackAudio);
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void BeginJumpscareClientRpc(int sessionId, ulong victimClientId, bool isLethalReach)
        {
            if (shadowEnemy == null) return;

            // Play 3D reach particles on ALL machines so teammates clearly see who is grabbed.
            if (isLethalReach && shadowEnemy.reachParticles != null)
            {
                shadowEnemy.reachParticles.Play();
            }

            bool amVictim = NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == victimClientId;
            if (amVictim)
            {
                // Keep mouse look & flashlight unlocked during the 6s reach approach so the victim can turn and self-rescue
                // just like Single-player; camera only locks at the lethal Apex bite if they fail to repel the diver.
                LockLocalVictimForJumpscare(sessionId, faceEnemy: false);

                if (isLethalReach && shadowEnemy.corruptionClip != null)
                {
                    PlayVictim2DJumpscareClip(shadowEnemy.corruptionClip, 1f);
                }
            }
            else if (isLethalReach && shadowEnemy.corruptionClip != null)
            {
                // Teammates hear directional 3D audio on a tracked source so it stops immediately if the diver flees.
                PlayTeammate3DAttackClip(shadowEnemy.corruptionClip, 1f, 26f);
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void TriggerJumpscareApproachingClientRpc(int sessionId, ulong victimClientId)
        {
            if (shadowEnemy == null || shadowEnemy.approachingClip == null) return;

            bool amVictim = NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == victimClientId;
            if (amVictim)
            {
                if (localLockedSessionId != -1 && sessionId < localLockedSessionId) return;
                PlayVictim2DJumpscareClip(shadowEnemy.approachingClip, 1f);
            }
            else
            {
                PlayTeammate3DAttackClip(shadowEnemy.approachingClip, 0.9f, 26f);
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void TriggerJumpscareApexClientRpc(int sessionId, ulong victimClientId, int clipIndex, bool isLethalReach)
        {
            if (shadowEnemy == null) return;

            AudioClip[] pool = isLethalReach ? shadowEnemy.attackJumpscareClips : shadowEnemy.jumpscareClips;
            AudioClip clip = (pool != null && pool.Length > 0)
                ? pool[Mathf.Clamp(clipIndex, 0, pool.Length - 1)]
                : null;

            bool amVictim = NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == victimClientId;
            if (amVictim)
            {
                if (localLockedSessionId != -1 && sessionId < localLockedSessionId) return;

                GameObject localPlayer = NetworkManager.Singleton.LocalClient?.PlayerObject?.gameObject;
                if (isLethalReach && localPlayer != null && localPlayer.TryGetComponent<PlayerCameraController>(out var camCtrl))
                {
                    camCtrl.StartForcedLookAt(transform, new Vector3(0f, 1.55f, 0f), 540f);
                }
                EnsureCachedLocalJumpscareUI(localPlayer);
                GameObject ui = isLethalReach ? cachedLocalKillUI : cachedLocalStalkUI;
                if (ui != null) ui.SetActive(true);

                if (clip != null)
                    PlayVictim2DJumpscareClip(clip, 1f);

                if (!isLethalReach && shadowEnemy.caveSoundClips != null && shadowEnemy.caveSoundClips.Length > 0)
                {
                    AudioClip caveClip = shadowEnemy.caveSoundClips[Random.Range(0, shadowEnemy.caveSoundClips.Length)];
                    if (caveClip != null) PlayVictim2DJumpscareClip(caveClip, shadowEnemy.caveSoundVolume);
                }
            }
            else
            {
                // Teammates see the grab/lunge animation and hear directional 3D Jumpscare scream.
                if (!IsServer && animator != null && hasAnimAttackParam && !remoteDeathHandled)
                {
                    animator.SetTrigger(AnimHashAttack);
                }

                if (clip != null)
                {
                    PlayTeammate3DAttackClip(clip, 0.9f, 28f);
                }
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void EndJumpscareClientRpc(int sessionId, ulong victimClientId, bool playVanish, Vector3 vanishPos, bool victimStillAlive, bool stopAttackAudio)
        {
            if (stopAttackAudio)
            {
                StopAllShadowAttackAudio();
            }

            if (shadowEnemy != null && shadowEnemy.reachParticles != null)
            {
                shadowEnemy.reachParticles.Stop();
            }

            if (playVanish && shadowEnemy != null && shadowEnemy.vanishClip != null)
            {
                EnemyBase.PlayClipAtPoint3D(shadowEnemy.vanishClip, vanishPos + Vector3.up * 1.5f, 1f, 3f, 24f);
            }

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == victimClientId)
            {
                if (localLockedSessionId != -1 && sessionId < localLockedSessionId) return;
                UnlockLocalVictimFromJumpscare(victimStillAlive);
            }
        }

        private void PlayTeammate3DAttackClip(AudioClip clip, float volumeScale, float maxDistance)
        {
            if (clip == null) return;

            if (remoteAttack3DAudioSource == null)
            {
                GameObject go = new GameObject("ShadowAttackAudio3D");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3(0f, 1.5f, 0f);
                remoteAttack3DAudioSource = go.AddComponent<AudioSource>();
            }

            EnemyBase.Configure3DAudioSource(remoteAttack3DAudioSource, 3f, maxDistance, loop: false);
            remoteAttack3DAudioSource.volume = 1f;
            remoteAttack3DAudioSource.PlayOneShot(clip, Mathf.Clamp01(volumeScale));
        }

        /// <summary>
        /// Immediately stops all ShadowDiver attack, jumpscare, and chase AudioSources on this machine
        /// (both 2D victim audio and 3D teammate/chase audio) when repelled by flashlight, stunned, or killed.
        /// </summary>
        private void StopAllShadowAttackAudio()
        {
            if (remoteAttack3DAudioSource != null && remoteAttack3DAudioSource.isPlaying)
            {
                remoteAttack3DAudioSource.Stop();
            }

            if (shadowEnemy != null)
            {
                if (shadowEnemy.audioSource != null && shadowEnemy.audioSource.isPlaying)
                {
                    shadowEnemy.audioSource.Stop();
                }

                shadowEnemy.ForceStopAllChaseAudio();
            }
        }

        private void PlayVictim2DJumpscareClip(AudioClip clip, float volumeScale)
        {
            if (clip == null || shadowEnemy == null || shadowEnemy.audioSource == null) return;
            shadowEnemy.audioSource.spatialBlend = 0f;
            shadowEnemy.audioSource.volume = 1f;
            shadowEnemy.audioSource.PlayOneShot(clip, Mathf.Clamp01(volumeScale));
        }

        private void EnsureCachedLocalJumpscareUI(GameObject localPlayer)
        {
            if (localPlayer == null) return;
            if (cachedLocalUiOwner == localPlayer && (cachedLocalKillUI != null || cachedLocalStalkUI != null))
                return;

            cachedLocalUiOwner = localPlayer;
            cachedLocalKillUI = FindChildByName(localPlayer, "KillJumpscare_Screen");
            cachedLocalStalkUI = FindChildByName(localPlayer, "Jumpscare_Screen");
        }

        private void LockLocalVictimForJumpscare(int sessionId, bool faceEnemy)
        {
            GameObject localPlayer = NetworkManager.Singleton?.LocalClient?.PlayerObject?.gameObject;
            if (localPlayer == null) return;

            // Close any active minigame/interaction UI (Lockpick, Safe, Terminal, Puzzle, Inspect) cleanly first
            // so PlayerInteractionLock.IsBusy and unlocked cursors cannot leave the camera stuck after rescue.
            PlayerInteractionLock.ForceInterruptAll();

            if (!PlayerCameraController.LookLocked)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            localVictimLockedByThisEnemy = true;
            localLockedSessionId = sessionId;
            localVictimLockStartTime = Time.time;

            if (localPlayer.TryGetComponent<TER.PlayerSystems.SensoryDevice>(out var sensoryDevice))
            {
                sensoryDevice.ForceAbortBorrowing();
                sensoryDevice.enabled = false;
            }

            if (localPlayer.TryGetComponent<RadarSystem>(out var radar))
            {
                radar.DeactivateLocal();
                radar.enabled = false;
            }

            if (localPlayer.TryGetComponent<PlayerMovementController>(out var movement))
                movement.enabled = false;

            if (localPlayer.TryGetComponent<TER.Interaction.PlayerInteractor>(out var interactor))
                interactor.enabled = false;

            if (localPlayer.TryGetComponent<TER.Combat.PlayerMeleeAttack>(out var melee))
                melee.enabled = false;

            // Lock throw, drop, and bomb arming, while keeping FlashlightController and mouse look active
            // during the 6s reach approach so the victim can aim their flashlight and self-rescue like Single-player.
            if (localPlayer.TryGetComponent<TER.TDKHOA.Items.ItemThrowController>(out var throwCtrl))
            {
                throwCtrl.CancelCharge();
                throwCtrl.enabled = false;
            }

            if (localPlayer.TryGetComponent<TER.TDKHOA.Items.ItemDropController>(out var dropCtrl))
                dropCtrl.enabled = false;

            if (localPlayer.TryGetComponent<TER.Items.PlayerBombHandler>(out var bombHandler))
            {
                bombHandler.CancelBombArming();
                bombHandler.enabled = false;
            }

            if (faceEnemy && localPlayer.TryGetComponent<PlayerCameraController>(out var camCtrl))
                camCtrl.StartForcedLookAt(transform, new Vector3(0f, 1.55f, 0f), 540f);

            CameraGlitchEffect glitch = FindValidGlitchEffect(localPlayer);
            if (glitch != null) glitch.StartCinematicGlitch();
        }

        private void UnlockLocalVictimFromJumpscare(bool victimStillAlive = true)
        {
            if (!localVictimLockedByThisEnemy) return;
            localVictimLockedByThisEnemy = false;
            localLockedSessionId = -1;
            localVictimLockStartTime = -1f;

            GameObject localPlayer = NetworkManager.Singleton?.LocalClient?.PlayerObject?.gameObject;
            if (localPlayer == null) return;

            if (localPlayer.TryGetComponent<PlayerCameraController>(out var camCtrl))
                camCtrl.StopForcedLookAt();

            var survival = localPlayer.GetComponent<TER.Player.Survival.PlayerSurvivalState>();
            bool canAct = survival == null || !survival.IsCompletelyDead;
            bool isAlive = (survival == null || survival.IsAlive) && victimStillAlive;

            if (localPlayer.TryGetComponent<PlayerMovementController>(out var movement))
                movement.enabled = canAct;

            if (localPlayer.TryGetComponent<TER.Interaction.PlayerInteractor>(out var interactor))
                interactor.enabled = canAct && isAlive;

            if (localPlayer.TryGetComponent<TER.Combat.PlayerMeleeAttack>(out var melee))
                melee.enabled = canAct && isAlive;

            if (localPlayer.TryGetComponent<TER.TDKHOA.Items.ItemThrowController>(out var throwCtrl))
                throwCtrl.enabled = canAct && isAlive;

            if (localPlayer.TryGetComponent<TER.TDKHOA.Items.ItemDropController>(out var dropCtrl))
                dropCtrl.enabled = canAct && isAlive;

            if (localPlayer.TryGetComponent<TER.Items.PlayerBombHandler>(out var bombHandler))
                bombHandler.enabled = canAct && isAlive;

            if (localPlayer.TryGetComponent<TER.PlayerSystems.SensoryDevice>(out var sensoryDevice))
                sensoryDevice.enabled = canAct && isAlive;

            if (localPlayer.TryGetComponent<RadarSystem>(out var radar))
                radar.enabled = canAct && isAlive;

            if (localPlayer.TryGetComponent<FlashlightController>(out var flashlight))
                flashlight.enabled = canAct;

            CameraGlitchEffect glitch = FindValidGlitchEffect(localPlayer);
            if (glitch != null) glitch.StopCinematicGlitch();

            EnsureCachedLocalJumpscareUI(localPlayer);
            if (cachedLocalKillUI != null) cachedLocalKillUI.SetActive(false);
            if (cachedLocalStalkUI != null) cachedLocalStalkUI.SetActive(false);

            if (canAct && !PlayerInteractionLock.IsBusy && !PlayerCameraController.LookLocked)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private static CameraGlitchEffect FindValidGlitchEffect(GameObject playerRoot)
        {
            if (playerRoot == null) return null;
            CameraGlitchEffect[] effects = playerRoot.GetComponentsInChildren<CameraGlitchEffect>(true);
            CameraGlitchEffect fallback = null;
            for (int i = 0; i < effects.Length; i++)
            {
                if (effects[i] == null) continue;
                if (effects[i].glitchVolume != null) return effects[i];
                if (fallback == null) fallback = effects[i];
            }
            return fallback;
        }

        private static GameObject FindChildByName(GameObject root, string targetName)
        {
            if (root == null) return null;
            Transform[] children = root.GetComponentsInChildren<Transform>(true);
            foreach (var c in children)
            {
                if (c.name == targetName) return c.gameObject;
            }
            return null;
        }
    }
}