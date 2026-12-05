using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TER.Services;
using UnityEngine;

namespace TER.Tests.Multiplayer
{
    /// <summary>
    /// Auto Test Cases (Owner: Quyen) for F-13 Multiplayer Lobby, FloorRoundRules Scaling, ConnectionApproval & Room Full.
    /// Calls real Unity classes: FloorRoundRules, FloorRecipe, and SessionManager.
    /// </summary>
    [TestFixture]
    public class TC_F13_MultiplayerLobbyTests
    {
        private readonly List<Object> createdObjects = new List<Object>();
        private FloorRoundRules rules;
        private GameObject sessionGo;
        private SessionManager sessionManager;

        [SetUp]
        public void SetUp()
        {
            rules = FloorRoundRules.CreateDefault();

            sessionGo = new GameObject("TestSessionManager_F13");
            createdObjects.Add(sessionGo);
            sessionManager = sessionGo.AddComponent<SessionManager>();
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = createdObjects.Count - 1; i >= 0; i--)
            {
                if (createdObjects[i] != null)
                    Object.DestroyImmediate(createdObjects[i]);
            }
            createdObjects.Clear();
        }

        [Test]
        [Description("[TC-087] Normal: FloorRoundRules computes deterministic FloorSeed and Round 1 Easy/Medium/Hard recipes")]
        public void TC087_FloorRules_ComputesDeterministicFloorSeedAndRound1Recipes()
        {
            const int runSeed = 100;

            FloorRecipe easyR1 = rules.Evaluate(GameDifficulty.Easy, roundIndex: 0, roundCount: 5, runSeed: runSeed);
            FloorRecipe medR1 = rules.Evaluate(GameDifficulty.Medium, roundIndex: 0, roundCount: 5, runSeed: runSeed);
            FloorRecipe hardR1 = rules.Evaluate(GameDifficulty.Hard, roundIndex: 0, roundCount: 5, runSeed: runSeed);

            // Round 2 (roundIndex = 1): FloorSeed = 100 + 1 * 10007 = 10107
            FloorRecipe easyR2 = rules.Evaluate(GameDifficulty.Easy, roundIndex: 1, roundCount: 5, runSeed: runSeed);
            Assert.AreEqual(10107, easyR2.FloorSeed, "Round 2 FloorSeed must deterministically equal 10107.");

            // Easy Round 1: 16 / 20% / 10 / 3 / 1.0
            Assert.AreEqual(16, easyR1.ChunkSize);
            Assert.AreEqual(0.20f, easyR1.LoopChance, 0.0001f);
            Assert.AreEqual(10, easyR1.KillQuota);
            Assert.AreEqual(3, easyR1.AliveCap);
            Assert.AreEqual(1.0f, rules.Row(GameDifficulty.Easy).healthMultiplier, 0.0001f);

            // Medium Round 1: 20 / 35% / 15 / 4 / 1.2
            Assert.AreEqual(20, medR1.ChunkSize);
            Assert.AreEqual(0.35f, medR1.LoopChance, 0.0001f);
            Assert.AreEqual(15, medR1.KillQuota);
            Assert.AreEqual(4, medR1.AliveCap);
            Assert.AreEqual(1.2f, rules.Row(GameDifficulty.Medium).healthMultiplier, 0.0001f);

            // Hard Round 1: 22 / 50% / 20 / 5 / 1.5
            Assert.AreEqual(22, hardR1.ChunkSize);
            Assert.AreEqual(0.50f, hardR1.LoopChance, 0.0001f);
            Assert.AreEqual(20, hardR1.KillQuota);
            Assert.AreEqual(5, hardR1.AliveCap);
            Assert.AreEqual(1.5f, rules.Row(GameDifficulty.Hard).healthMultiplier, 0.0001f);
        }

        [Test]
        [Description("[TC-088] Boundary: High round numbers clamp chunkSize (26/30/32) and loopChance (70%/80%/85%) at max caps")]
        public void TC088_FloorRules_ClampsHighRoundsAtMaxCaps()
        {
            FloorRecipe easyExtreme = rules.Evaluate(GameDifficulty.Easy, roundIndex: 50, roundCount: 10, runSeed: 12345);
            FloorRecipe medExtreme = rules.Evaluate(GameDifficulty.Medium, roundIndex: 50, roundCount: 10, runSeed: 12345);
            FloorRecipe hardExtreme = rules.Evaluate(GameDifficulty.Hard, roundIndex: 50, roundCount: 10, runSeed: 12345);

            Assert.AreEqual(26, easyExtreme.ChunkSize, "Easy chunkSize must clamp at 26.");
            Assert.AreEqual(0.70f, easyExtreme.LoopChance, 0.0001f, "Easy loopChance must clamp at 70%.");

            Assert.AreEqual(30, medExtreme.ChunkSize, "Medium chunkSize must clamp at 30.");
            Assert.AreEqual(0.80f, medExtreme.LoopChance, 0.0001f, "Medium loopChance must clamp at 80%.");

            Assert.AreEqual(32, hardExtreme.ChunkSize, "Hard chunkSize must clamp at 32.");
            Assert.AreEqual(0.85f, hardExtreme.LoopChance, 0.0001f, "Hard loopChance must clamp at 85%.");
        }

        [Test]
        [Description("[TC-089] Abnormal: Invalid round number (<=0 or >10) handled/clamped safely without exception")]
        public void TC089_FloorRules_ClampsInvalidRoundNumbers()
        {
            FloorRecipe negativeRecipe = default;
            Assert.DoesNotThrow(
                () => negativeRecipe = rules.Evaluate(GameDifficulty.Easy, roundIndex: -5, roundCount: 0, runSeed: 100),
                "Negative roundIndex and zero roundCount must not throw.");

            Assert.AreEqual(0, negativeRecipe.RoundIndex, "Negative roundIndex must clamp to 0.");
            Assert.AreEqual(1, negativeRecipe.RoundCount, "roundCount <= 0 must clamp to 1.");
            Assert.GreaterOrEqual(negativeRecipe.ChunkSize, 1);

            FloorRecipe overflowRecipe = rules.Evaluate(GameDifficulty.Hard, roundIndex: 0, roundCount: 15, runSeed: 100);
            Assert.AreEqual(10, overflowRecipe.RoundCount, "roundCount > 10 must clamp to maxRounds (10).");
        }

        [Test]
        [Description("[TC-091c] Boundary: 5th player attempts to join a 4/4 room -> Server rejects 'Room is full' and Client formats Room Full popup")]
        public void TC091c_Connection_RejectsFifthPlayer()
        {
            for (ulong clientId = 0; clientId < 4; clientId++)
            {
                int slot = sessionManager.GetOrAllocatePlayerSlot(clientId);
                Assert.AreEqual((int)clientId, slot);
            }

            bool approved = sessionManager.EvaluateConnectionApproval(
                clientNetworkId: 4,
                incomingAccountId: "account_player_5",
                isLocalHostApproval: false,
                activeSceneName: SessionManager.MultiplayerSceneName,
                connectedClientCount: 4,
                out string disconnectReason);

            Assert.IsFalse(approved, "Server must reject 5th player when room already has 4 players.");
            Assert.AreEqual(SessionManager.ReasonRoomFull, disconnectReason, "Disconnect reason must be 'Room is full'.");

            string popupText = SessionManager.FormatDisconnectReason(disconnectReason, "Fallback");
            Assert.AreEqual(SessionManager.RoomFullUserMessage, popupText, "Client must format 'Room is full' into the Room Full popup text.");

            sessionManager.ReleasePlayerSlot(2);
            bool approvedAfterFree = sessionManager.EvaluateConnectionApproval(
                clientNetworkId: 5,
                incomingAccountId: "account_player_6",
                isLocalHostApproval: false,
                activeSceneName: SessionManager.MultiplayerSceneName,
                connectedClientCount: 3,
                out string emptyReason);

            Assert.IsTrue(approvedAfterFree);
            Assert.IsEmpty(emptyReason);
            Assert.AreEqual(2, sessionManager.GetOrAllocatePlayerSlot(5), "Rejoining player should reuse the lowest freed slot (2).");
        }

        [Test]
        [Description("[F-13] ConnectionApproval Guards: Rejects late-join when room is In-Game and blocks duplicate AccountId in same room")]
        public void F13_ConnectionApproval_RejectsInGameLateJoinAndDuplicateAccount()
        {
            // 1. Late-join while Host is in a combat scene (Level_0_Net) must be rejected with ReasonMatchInProgress
            bool lateJoinApproved = sessionManager.EvaluateConnectionApproval(
                clientNetworkId: 2,
                incomingAccountId: "acc_late",
                isLocalHostApproval: false,
                activeSceneName: FloorRecipe.ProceduralMapScene,
                connectedClientCount: 2,
                out string lateReason);

            Assert.IsFalse(lateJoinApproved, "Late-join outside Lobby scene must be rejected.");
            Assert.AreEqual(SessionManager.ReasonMatchInProgress, lateReason);
            Assert.AreEqual("Trận đấu đã bắt đầu, phòng đã bị khóa!", SessionManager.FormatDisconnectReason(lateReason, "Fallback"));

            // 2. Duplicate AccountId already in the room must be rejected with ReasonDuplicateAccount
            var accountsField = typeof(SessionManager).GetField("connectedAccountIds", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(accountsField);
            var accounts = (Dictionary<ulong, string>)accountsField.GetValue(sessionManager);
            accounts[0] = "acc_quyen_001";

            bool dupApproved = sessionManager.EvaluateConnectionApproval(
                clientNetworkId: 1,
                incomingAccountId: "ACC_QUYEN_001",
                isLocalHostApproval: false,
                activeSceneName: SessionManager.MultiplayerSceneName,
                connectedClientCount: 1,
                out string dupReason);

            Assert.IsFalse(dupApproved, "Same account joining the same room twice must be rejected.");
            Assert.AreEqual(SessionManager.ReasonDuplicateAccount, dupReason);
            Assert.AreEqual("Tài khoản này đang có mặt trong phòng chơi!", SessionManager.FormatDisconnectReason(dupReason, "Fallback"));
        }
    }
}
