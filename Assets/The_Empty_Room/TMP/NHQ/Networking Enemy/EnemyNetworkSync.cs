using System.Collections;
using System.Collections.Generic;
using System.Reflection;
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
        public struct EnemySyncState : INetworkSerializable, System.IEquatable<EnemySyncState>
        {
            public Vector3 Position;
            public float Yaw;
            public byte StateByte;       // EnemyState
            public byte AnimSpeedByte;   // 0..255 -> 0f..2f
            public byte AngerByte;       // 0..255 -> 0f..1f (Dành cho SensoryBorrowEnemy)
            public byte SpecialFlags;    // Bit 0: SuperChase, Bit 1: Hunting, Bit 2: Reaching, Bit 3: Jumpscaring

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

        // byte.MaxValue means this spawn does not play a sting. Set before NetworkObject.Spawn.
        private readonly NetworkVariable<byte> spawnClipIndex = new NetworkVariable<byte>(
            byte.MaxValue, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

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

        private float syncTimer;
        private float targetScanTimer;
        private float clientCheckTimer;
        private bool clientWasStaring;
        private bool wasReachingOnServer;
        private bool wasStalkJumpscaringOnServer;
        private ulong lockedVictimClientId = ulong.MaxValue;

        // Cached Reflection Fields (Để không phải sửa file gốc của nhóm)
        private static FieldInfo f_playerTransform;
        private static FieldInfo f_currentState;
        private static FieldInfo f_staticReceivingSignal;
        private static FieldInfo f_staticSignalOrigin;
        private static FieldInfo f_sensoryAnger;
        private static FieldInfo f_sensorySuperChasing;
        private static FieldInfo f_shadowHunting;
        private static FieldInfo f_shadowReaching;
        private static FieldInfo f_shadowJumpscaring;
        private static FieldInfo f_shadowActivelyChasing;

        private static MethodInfo m_sensoryCheckStare;
        private static MethodInfo m_sensoryTriggerSuperChase;
        private static MethodInfo m_shadowCancelAttack;
        private static MethodInfo m_shadowVanishRelocate;
        private static MethodInfo m_shadowInitiateFlee;

        private void Awake()
        {
            baseEnemy = GetComponent<EnemyBase>();
            staticEnemy = GetComponent<StaticDistanceEnemy>();
            sensoryEnemy = GetComponent<SensoryBorrowEnemy>();
            shadowEnemy = GetComponent<ShadowDiverEnemy>();
            agent = GetComponent<NavMeshAgent>();
            animator = GetComponentInChildren<Animator>();
            enemyHealth = GetComponent<HealthComponent>();

            CacheReflectionInfos();
        }

        private static void CacheReflectionInfos()
        {
            if (f_playerTransform != null) return;

            BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            f_playerTransform = typeof(EnemyBase).GetField("playerTransform", flags);
            f_currentState = typeof(EnemyBase).GetField("currentState", flags);

            f_staticReceivingSignal = typeof(StaticDistanceEnemy).GetField("isReceivingSignal", flags);
            f_staticSignalOrigin = typeof(StaticDistanceEnemy).GetField("signalOrigin", flags);

            f_sensoryAnger = typeof(SensoryBorrowEnemy).GetField("currentAnger", flags);
            f_sensorySuperChasing = typeof(SensoryBorrowEnemy).GetField("isSuperChasing", flags);
            m_sensoryCheckStare = typeof(SensoryBorrowEnemy).GetMethod("CheckDirectStare", flags);
            m_sensoryTriggerSuperChase = typeof(SensoryBorrowEnemy).GetMethod("TriggerSuperChase", flags);

            f_shadowHunting = typeof(ShadowDiverEnemy).GetField("isHuntingMode", flags);
            f_shadowReaching = typeof(ShadowDiverEnemy).GetField("isReaching", flags);
            f_shadowJumpscaring = typeof(ShadowDiverEnemy).GetField("isJumpscaring", flags);
            f_shadowActivelyChasing = typeof(ShadowDiverEnemy).GetField("isActivelyChasing", flags);
            m_shadowCancelAttack = typeof(ShadowDiverEnemy).GetMethod("CancelCinematicAttack", flags);
            m_shadowVanishRelocate = typeof(ShadowDiverEnemy).GetMethod("VanishAndRelocate", flags);
            m_shadowInitiateFlee = typeof(ShadowDiverEnemy).GetMethod("InitiateFleeSequence", flags);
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

            if (IsServer)
            {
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
                    enemyHealth.ApplyNetworkHealth(netEnemyHealth.Value);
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
            if (IsServer)
            {
                if (enemyHealth != null)
                    enemyHealth.OnServerHealthModified -= HandleServerEnemyHealthModified;
            }
            else
            {
                if (enemyHealth != null)
                    enemyHealth.OnServerHealthModified -= HandleServerEnemyHealthModified;
                netEnemyHealth.OnValueChanged -= HandleClientEnemyHealthChanged;
                netState.OnValueChanged -= OnNetStateChanged;
                if (sensoryEnemy != null) SensoryBorrowEnemy.AllEnemies.Remove(sensoryEnemy);
                if (shadowEnemy != null)
                {
                    ShadowDiverEnemy.activeDivers.Remove(shadowEnemy);
                    if (shadowEnemy.screamAudioSource != null && shadowEnemy.screamAudioSource.isPlaying)
                        shadowEnemy.screamAudioSource.Stop();
                    if (shadowEnemy.chaseAudioSource != null && shadowEnemy.chaseAudioSource.isPlaying)
                        shadowEnemy.chaseAudioSource.Stop();
                }
            }
        }

        private void HandleServerEnemyHealthModified(float currentHp)
        {
            if (IsServer && IsSpawned)
                netEnemyHealth.Value = currentHp;
        }

        private void HandleClientEnemyHealthChanged(float prev, float current)
        {
            if (!IsServer && enemyHealth != null)
                enemyHealth.ApplyNetworkHealth(current);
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

            // Chạy kiểm tra tương tác người chơi tại máy cục bộ (cả Host lẫn Client)
            UpdateLocalPlayerInteractions();
        }

        // =========================================================================
        // 1. LOGIC TRÊN SERVER: ĐỔI MỤC TIÊU ĐA NGƯỜI CHƠI & ĐỒNG BỘ SỰ KIỆN
        // =========================================================================
        private void UpdateServerAIAdapter()
        {
            targetScanTimer += Time.deltaTime;
            if (targetScanTimer >= targetRetargetInterval)
            {
                targetScanTimer = 0f;
                UpdateBestPlayerTargetOnServer();
            }

            // Kiểm tra sự kiện vồ người của ShadowDiverEnemy để gửi Jumpscare đúng nạn nhân
            if (shadowEnemy != null && f_shadowReaching != null && f_shadowJumpscaring != null)
            {
                bool isReaching = (bool)f_shadowReaching.GetValue(shadowEnemy);
                bool isJumpscaring = (bool)f_shadowJumpscaring.GetValue(shadowEnemy);

                // Bắt đầu kéo nạn nhân (Hunting Reach)
                if (isReaching && !wasReachingOnServer)
                {
                    wasReachingOnServer = true;
                    Transform victim = f_playerTransform?.GetValue(baseEnemy) as Transform;
                    NetworkObject victimNetObj = victim != null ? victim.GetComponent<NetworkObject>() : null;
                    if (victimNetObj != null)
                    {
                        lockedVictimClientId = victimNetObj.OwnerClientId;
                        TriggerShadowReachClientRpc(lockedVictimClientId);
                    }
                }
                else if (!isReaching && wasReachingOnServer)
                {
                    wasReachingOnServer = false;
                    lockedVictimClientId = ulong.MaxValue;
                }

                // Hù dọa nhẹ rồi biến mất (Stalking Jumpscare)
                bool isStalkScare = isJumpscaring && !isReaching;
                if (isStalkScare && !wasStalkJumpscaringOnServer)
                {
                    wasStalkJumpscaringOnServer = true;
                    Transform victim = f_playerTransform?.GetValue(baseEnemy) as Transform;
                    NetworkObject victimNetObj = victim != null ? victim.GetComponent<NetworkObject>() : null;
                    if (victimNetObj != null)
                    {
                        TriggerStalkJumpscareClientRpc(victimNetObj.OwnerClientId);
                    }
                }
                else if (!isStalkScare && wasStalkJumpscaringOnServer)
                {
                    wasStalkJumpscaringOnServer = false;
                }
            }
        }

        private void UpdateBestPlayerTargetOnServer()
        {
            if (baseEnemy == null || f_playerTransform == null) return;

            // Nếu ShadowDiver đang khóa cứng 1 nạn nhân thì giữ nguyên mục tiêu đó
            if (wasReachingOnServer) return;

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
                if (!isDowned && radar != null && radar.IsRadarActive && d < closestRadarDist)
                {
                    closestRadarDist = d;
                    activeRadarPlayer = p.transform;
                }
            }

            Transform closestPlayer = closestAlivePlayer != null ? closestAlivePlayer : closestDownedPlayer;

            // Nếu là StaticDistanceEnemy và có người đang bật Radar -> Ưu tiên bắt sóng người đó!
            if (staticEnemy != null && f_staticReceivingSignal != null && f_staticSignalOrigin != null)
            {
                if (activeRadarPlayer != null)
                {
                    f_staticReceivingSignal.SetValue(staticEnemy, true);
                    f_staticSignalOrigin.SetValue(staticEnemy, activeRadarPlayer.position);
                }
                else
                {
                    f_staticReceivingSignal.SetValue(staticEnemy, false);
                }
            }

            if (closestPlayer != null)
            {
                f_playerTransform.SetValue(baseEnemy, closestPlayer);
            }
        }

        private void UpdateServerNetworkSync()
        {
            syncTimer += Time.deltaTime;
            if (syncTimer < syncInterval) return;
            syncTimer = 0f;

            EnemyState currentState = f_currentState != null
                ? (EnemyState)f_currentState.GetValue(baseEnemy)
                : EnemyState.Idle;

            float animSpeed = 0f;
            if (animator != null)
            {
                animSpeed = animator.GetFloat("Speed");
            }
            else if (agent != null && agent.enabled)
            {
                animSpeed = agent.velocity.magnitude > 0.1f ? 1f : 0f;
            }

            byte angerByte = 0;
            byte flags = 0;

            if (sensoryEnemy != null)
            {
                angerByte = (byte)Mathf.RoundToInt(Mathf.Clamp01(sensoryEnemy.DangerPercentage) * 255f);
                if (f_sensorySuperChasing != null && (bool)f_sensorySuperChasing.GetValue(sensoryEnemy))
                    flags |= (1 << 0);
            }

            if (shadowEnemy != null)
            {
                if (f_shadowHunting != null && (bool)f_shadowHunting.GetValue(shadowEnemy)) flags |= (1 << 1);
                if (f_shadowReaching != null && (bool)f_shadowReaching.GetValue(shadowEnemy)) flags |= (1 << 2);
                if (f_shadowJumpscaring != null && (bool)f_shadowJumpscaring.GetValue(shadowEnemy)) flags |= (1 << 3);
                if (f_shadowActivelyChasing != null && (bool)f_shadowActivelyChasing.GetValue(shadowEnemy)) flags |= (1 << 4);
            }

            EnemySyncState newState = new EnemySyncState
            {
                Position = transform.position,
                Yaw = transform.eulerAngles.y,
                StateByte = (byte)currentState,
                AnimSpeedByte = (byte)Mathf.RoundToInt(Mathf.Clamp(animSpeed, 0f, 2f) * 127f),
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
                float targetSpeed = state.AnimSpeedByte / 127f;
                animator.SetFloat("Speed", targetSpeed, 0.1f, Time.deltaTime);
            }
        }

        private void OnNetStateChanged(EnemySyncState previous, EnemySyncState current)
        {
            ApplyRemoteVisualState(current, previous);
        }

        private void ApplyRemoteVisualState(EnemySyncState current, EnemySyncState previous)
        {
            EnemyState newState = (EnemyState)current.StateByte;
            if (f_currentState != null && baseEnemy != null)
            {
                f_currentState.SetValue(baseEnemy, newState);
            }

            // 1. Đồng bộ Tàng hình / Hiện hình và Nhạc rượt đuổi cho StaticDistanceEnemy
            if (staticEnemy != null)
            {
                if (staticEnemy.enemyRenderer != null && staticEnemy.originalMaterial != null && staticEnemy.transparentMaterial != null)
                {
                    staticEnemy.enemyRenderer.enabled = true;
                    bool showTrueForm = (newState == EnemyState.Attacking);
                    staticEnemy.enemyRenderer.materials = showTrueForm ? staticEnemy.originalMaterial : staticEnemy.transparentMaterial;
                }

                if (current.StateByte != previous.StateByte)
                {
                    staticEnemy.ChangeState(newState);
                    if (newState == EnemyState.Attacking && animator != null)
                    {
                        animator.SetTrigger("Attack");
                    }
                }
            }

            // 2. Đồng bộ độ giận dữ (DangerPercentage) và âm thanh cho SensoryBorrowEnemy
            if (sensoryEnemy != null && f_sensoryAnger != null)
            {
                float syncedAnger = (current.AngerByte / 255f) * sensoryEnemy.maxToleranceTime;
                f_sensoryAnger.SetValue(sensoryEnemy, syncedAnger);

                bool isSuperChase = (current.SpecialFlags & (1 << 0)) != 0;
                bool wasSuperChase = (previous.SpecialFlags & (1 << 0)) != 0;

                if (!isSuperChase)
                {
                    if (syncedAnger > 0.05f && sensoryEnemy.buildUpSource != null && sensoryEnemy.lookClip != null)
                    {
                        if (!sensoryEnemy.buildUpSource.isPlaying)
                        {
                            sensoryEnemy.buildUpSource.clip = sensoryEnemy.lookClip;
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
                    if (f_sensorySuperChasing != null) f_sensorySuperChasing.SetValue(sensoryEnemy, true);
                    m_sensoryTriggerSuperChase?.Invoke(sensoryEnemy, null);
                }
            }

            // 3. Đồng bộ Tiếng thét và Nhạc rượt đuổi mới cho ShadowDiverEnemy (AAA Chase Audio)
            if (shadowEnemy != null)
            {
                bool isChasing = (current.SpecialFlags & (1 << 4)) != 0;
                bool wasChasing = (previous.SpecialFlags & (1 << 4)) != 0;

                if (isChasing && !wasChasing)
                {
                    if (shadowEnemy.screamAudioSource != null && shadowEnemy.spotScreamClip != null)
                    {
                        shadowEnemy.screamAudioSource.clip = shadowEnemy.spotScreamClip;
                        shadowEnemy.screamAudioSource.Play();
                    }
                    if (shadowEnemy.chaseAudioSource != null && shadowEnemy.chaseMusicClip != null)
                    {
                        shadowEnemy.chaseAudioSource.clip = shadowEnemy.chaseMusicClip;
                        shadowEnemy.chaseAudioSource.loop = true;
                        shadowEnemy.chaseAudioSource.Play();
                    }
                }
                else if (!isChasing && wasChasing)
                {
                    if (shadowEnemy.screamAudioSource != null && shadowEnemy.screamAudioSource.isPlaying)
                        shadowEnemy.screamAudioSource.Stop();
                    if (shadowEnemy.chaseAudioSource != null && shadowEnemy.chaseAudioSource.isPlaying)
                        shadowEnemy.chaseAudioSource.Stop();
                }
            }
        }

        private void UpdateLocalPlayerInteractions()
        {
            clientCheckTimer += Time.deltaTime;
            if (clientCheckTimer < 0.15f) return;
            clientCheckTimer = 0f;

            ulong localId = (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                ? NetworkManager.Singleton.LocalClientId
                : 0;

            // A. NẾU LÀ SENSORY BORROW ENEMY: Kiểm tra xem người chơi tại máy này có đang nhìn vào quái hoặc dùng phím T không
            if (sensoryEnemy != null && m_sensoryCheckStare != null)
            {
                bool staringLocally = (bool)m_sensoryCheckStare.Invoke(sensoryEnemy, null) || sensoryEnemy.isObservedByDevice;
                if (staringLocally != clientWasStaring)
                {
                    clientWasStaring = staringLocally;
                    ReportPlayerStare(staringLocally, localId);
                }
                else if (staringLocally)
                {
                    ReportPlayerStare(true, localId);
                }
            }

            // B. NẾU LÀ SHADOW DIVER ENEMY: Kiểm tra xem người chơi ở máy này có đang rọi Đèn pin vào quái không!
            if (shadowEnemy != null && FlashlightController.Local != null && FlashlightController.Local.IsOn)
            {
                Vector3 targetPoint = transform.position + Vector3.up * 1.5f;
                LayerMask obstacleMask = LayerMask.GetMask("Default", "Wall", "Obstacle");

                if (FlashlightController.Local.IsIlluminating(targetPoint, transform, obstacleMask))
                {
                    TriggerFlashlightOnDiver();
                }
            }
        }

        // =========================================================================
        // 3. CÁC HÀM XỬ LÝ & RPC PHỐI HỢP ĐỒNG ĐỘI (CO-OP AAA MECHANICS)
        // =========================================================================

        private void ReportPlayerStare(bool isStaring, ulong starrerClientId)
        {
            if (IsServer)
            {
                ExecutePlayerStareOnServer(isStaring, starrerClientId);
            }
            else
            {
                ReportPlayerStareServerRpc(isStaring, starrerClientId);
            }
        }

        private void ExecutePlayerStareOnServer(bool isStaring, ulong starrerClientId)
        {
            if (sensoryEnemy == null || f_sensoryAnger == null) return;

            if (isStaring)
            {
                // Đổi mục tiêu sang người chơi đang dám nhìn chằm chằm vào quái
                if (NetworkManager.Singleton != null && NetworkManager.Singleton.ConnectedClients.TryGetValue(starrerClientId, out var client) && client.PlayerObject != null)
                {
                    f_playerTransform?.SetValue(baseEnemy, client.PlayerObject.transform);
                }

                float anger = (float)f_sensoryAnger.GetValue(sensoryEnemy);
                anger = Mathf.Min(sensoryEnemy.maxToleranceTime, anger + 0.25f);
                f_sensoryAnger.SetValue(sensoryEnemy, anger);

                bool isSuper = f_sensorySuperChasing != null && (bool)f_sensorySuperChasing.GetValue(sensoryEnemy);
                if (!isSuper && anger >= sensoryEnemy.maxToleranceTime)
                {
                    m_sensoryTriggerSuperChase?.Invoke(sensoryEnemy, null);
                }
            }
        }

        [Rpc(SendTo.Server)]
        private void ReportPlayerStareServerRpc(bool isStaring, ulong starrerClientId)
        {
            ExecutePlayerStareOnServer(isStaring, starrerClientId);
        }

        public void TriggerFlashlightOnDiver()
        {
            if (IsServer)
            {
                ExecuteFlashlightOnDiverOnServer();
            }
            else
            {
                ShineFlashlightOnDiverServerRpc();
            }
        }

        public void ExecuteFlashlightOnDiverOnServer()
        {
            if (shadowEnemy == null) return;

            bool wasAttackingSomeone = wasReachingOnServer;
            ulong rescuedVictimId = lockedVictimClientId;

            if (m_shadowCancelAttack != null) m_shadowCancelAttack.Invoke(shadowEnemy, null);
            if (m_shadowVanishRelocate != null) m_shadowVanishRelocate.Invoke(shadowEnemy, null);

            wasReachingOnServer = false;
            wasStalkJumpscaringOnServer = false;
            lockedVictimClientId = ulong.MaxValue;

            BroadcastDiverVanishedClientRpc(wasAttackingSomeone, rescuedVictimId, transform.position);
        }

        [Rpc(SendTo.Server)]
        private void ShineFlashlightOnDiverServerRpc()
        {
            ExecuteFlashlightOnDiverOnServer();
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void BroadcastDiverVanishedClientRpc(bool rescuedSomeone, ulong rescuedClientId, Vector3 vanishPos)
        {
            if (shadowEnemy == null) return;

            if (shadowEnemy.vanishClip != null)
            {
                AudioSource.PlayClipAtPoint(shadowEnemy.vanishClip, vanishPos);
            }

            if (shadowEnemy.reachParticles != null)
            {
                shadowEnemy.reachParticles.Stop();
            }

            // Nếu đồng đội vừa rọi đèn pin giải cứu người đang bị trói -> Mở khóa di chuyển cho nạn nhân ngay lập tức!
            if (rescuedSomeone && NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == rescuedClientId)
            {
                StopAllCoroutines();
                ReleaseLocalPlayerFromShadowDiver();
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void TriggerStalkJumpscareClientRpc(ulong targetClientId)
        {
            if (IsServer) return; // Host đã tự chạy trong script gốc
            if (NetworkManager.Singleton == null || NetworkManager.Singleton.LocalClientId != targetClientId) return;

            StartCoroutine(ClientStalkJumpscareRoutine());
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void TriggerShadowReachClientRpc(ulong victimClientId)
        {
            if (shadowEnemy != null && shadowEnemy.reachParticles != null)
            {
                shadowEnemy.reachParticles.Play();
            }

            if (IsServer) return; // Nếu nạn nhân là Host thì Host đã chạy trong script gốc
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClientId == victimClientId)
            {
                StartCoroutine(ClientVictimShadowReachRoutine());
            }
        }

        private IEnumerator ClientStalkJumpscareRoutine()
        {
            if (shadowEnemy == null) yield break;

            GameObject localPlayer = NetworkManager.Singleton.LocalClient?.PlayerObject?.gameObject;
            GameObject stalkUI = FindChildByName(localPlayer, "Jumpscare_Screen");

            if (shadowEnemy.audioSource != null && shadowEnemy.jumpscareClips != null && shadowEnemy.jumpscareClips.Length > 0)
            {
                AudioClip clip = shadowEnemy.jumpscareClips[Random.Range(0, shadowEnemy.jumpscareClips.Length)];
                shadowEnemy.audioSource.PlayOneShot(clip, 1f);
            }

            if (stalkUI != null) stalkUI.SetActive(true);
            yield return new WaitForSeconds(0.5f);
            if (stalkUI != null) stalkUI.SetActive(false);
        }

        private IEnumerator ClientVictimShadowReachRoutine()
        {
            if (shadowEnemy == null) yield break;

            GameObject localPlayer = NetworkManager.Singleton.LocalClient?.PlayerObject?.gameObject;
            if (localPlayer == null) yield break;

            var movement = localPlayer.GetComponent<PlayerMovementController>();
            var glitch = localPlayer.GetComponentInChildren<CameraGlitchEffect>(true);
            GameObject killUI = FindChildByName(localPlayer, "KillJumpscare_Screen");

            if (movement != null) movement.enabled = false;
            if (glitch != null) glitch.StartCinematicGlitch();

            if (shadowEnemy.audioSource != null && shadowEnemy.corruptionClip != null)
                shadowEnemy.audioSource.PlayOneShot(shadowEnemy.corruptionClip, 1f);

            yield return new WaitForSeconds(1f);

            if (shadowEnemy.audioSource != null && shadowEnemy.approachingClip != null)
                shadowEnemy.audioSource.PlayOneShot(shadowEnemy.approachingClip, 1f);

            yield return new WaitForSeconds(5f);

            if (shadowEnemy.audioSource != null && shadowEnemy.attackJumpscareClips != null && shadowEnemy.attackJumpscareClips.Length > 0)
            {
                AudioClip scareClip = shadowEnemy.attackJumpscareClips[Random.Range(0, shadowEnemy.attackJumpscareClips.Length)];
                shadowEnemy.audioSource.PlayOneShot(scareClip, 1f);
            }

            if (killUI != null) killUI.SetActive(true);
            yield return new WaitForSeconds(2f);

            ReleaseLocalPlayerFromShadowDiver();
        }

        private void ReleaseLocalPlayerFromShadowDiver()
        {
            GameObject localPlayer = NetworkManager.Singleton?.LocalClient?.PlayerObject?.gameObject;
            if (localPlayer == null) return;

            var movement = localPlayer.GetComponent<PlayerMovementController>();
            var glitch = localPlayer.GetComponentInChildren<CameraGlitchEffect>(true);
            GameObject killUI = FindChildByName(localPlayer, "KillJumpscare_Screen");
            GameObject stalkUI = FindChildByName(localPlayer, "Jumpscare_Screen");

            if (movement != null) movement.enabled = true;
            if (glitch != null) glitch.StopCinematicGlitch();
            if (killUI != null) killUI.SetActive(false);
            if (stalkUI != null) stalkUI.SetActive(false);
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