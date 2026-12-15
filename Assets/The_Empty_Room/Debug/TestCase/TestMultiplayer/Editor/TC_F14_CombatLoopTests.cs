using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TER.Combat;
using TER.EnemyAI;
using TER.Interaction;
using TER.Items;
using TER.Player.Survival;
using TER.Player.Visibility;
using TER.RunEnd;
using TER.Services;
using UnityEngine;

namespace TER.Tests.Multiplayer
{
    /// <summary>
    /// Auto Test Cases (Owner: Quyen) for F-14 Co-op Combat Loop, Survival/Revive, ThrowableBomb, ShadowDiver Flashlight Sync,
    /// and TR-09/TR-11/TR-12 State Transitions.
    /// Calls real Unity classes: HealthComponent, PlayerSurvivalState, CombatFloorDirector, ThrowableBomb, ShadowDiverEnemy, RunSession.
    /// </summary>
    [TestFixture]
    public class TC_F14_CombatLoopTests
    {
        private readonly List<Object> createdObjects = new List<Object>();
        private readonly List<PlayerVisibilityController> registeredTestPlayers = new List<PlayerVisibilityController>();
        private GameObject playerGo;
        private HealthComponent health;
        private PlayerSurvivalState survival;

        [SetUp]
        public void SetUp()
        {
            playerGo = new GameObject("TestPlayer_F14");
            createdObjects.Add(playerGo);

            health = playerGo.AddComponent<HealthComponent>();
            InvokeNonPublic(health, "Awake");

            survival = playerGo.AddComponent<PlayerSurvivalState>();
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = registeredTestPlayers.Count - 1; i >= 0; i--)
            {
                PlayerVisibilityController.ActivePlayers.Remove(registeredTestPlayers[i]);
            }
            registeredTestPlayers.Clear();

            for (int i = createdObjects.Count - 1; i >= 0; i--)
            {
                if (createdObjects[i] != null)
                    Object.DestroyImmediate(createdObjects[i]);
            }
            createdObjects.Clear();
        }

        private static void InvokeNonPublic(object target, string methodName)
        {
            var method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(method, $"Expected non-public method '{methodName}' on {target.GetType().Name}.");
            method.Invoke(target, null);
        }

        [Test]
        [Description("[TC-094] Normal: PlayerSurvivalState transitions Alive -> Downed (40s timer) and 3s revive restores 50 HP")]
        public void TC094_Survival_DownedAndReviveTransitions()
        {
            Assert.AreEqual(SurvivalStatus.Alive, survival.CurrentStatus);
            Assert.AreEqual(40f, survival.BleedOutRemaining.Value, 0.001f, "Default bleed-out timer must be 40s.");
            Assert.AreEqual(3.0f, survival.ReviveHoldDuration, 0.001f, "Revive hold duration must be 3.0s.");
            Assert.AreEqual(50.0f, survival.ReviveHealth, 0.001f, "Revive restore HP must be 50.");

            bool interceptedToDowned = false;
            health.interceptDeathWithDowned = true;
            health.OnBeforeDeath += () =>
            {
                interceptedToDowned = true;
                health.ignoreFurtherDamage = true;
                return true;
            };

            health.TakeDamage(health.MaxHealth);

            Assert.IsTrue(interceptedToDowned, "Fatal damage must intercept death into Downed.");
            Assert.IsFalse(health.IsDead, "Player must enter Downed instead of immediately dying.");
            Assert.AreEqual(0f, health.CurrentHealth, 0.001f);

            Assert.IsTrue(survival.IsReviveHoldComplete(3.0f), "3.0s hold must satisfy revive completion.");
            Assert.IsTrue(survival.IsReviveDistanceValid(2.0f), "2.0m distance must be valid for revive.");

            health.ignoreFurtherDamage = false;
            health.ReviveWithHealth(survival.ReviveHealth);

            Assert.IsFalse(health.IsDead);
            Assert.AreEqual(50f, health.CurrentHealth, 0.001f, "Revived player must restore exact 50 HP.");
        }

        [Test]
        [Description("[TC-095] Boundary: CombatFloorDirector switches Combat -> GoToElevator at exact kills == requiredKills; TimeOut at 240s (4 minutes)")]
        public void TC095_CombatDirector_AdvancesPhaseOnKillTargetAnd240sTimeLimit()
        {
            const int requiredKills = 10;

            Assert.AreEqual(
                CombatPhase.Combat,
                CombatFloorDirector.EvaluatePhaseAfterKill(CombatPhase.Combat, currentKills: 9, targetKills: requiredKills),
                "Phase must remain Combat at 9/10 kills.");

            Assert.AreEqual(
                CombatPhase.GoToElevator,
                CombatFloorDirector.EvaluatePhaseAfterKill(CombatPhase.Combat, currentKills: 10, targetKills: requiredKills),
                "Phase must switch to GoToElevator at exact 10/10 kills.");

            FloorRoundRules rules = FloorRoundRules.CreateDefault();
            Assert.AreEqual(240f, rules.floorTimeLimitSeconds, 0.001f, "Floor time limit for GameOver(TimeOut) must be 240s (4 minutes).");
        }

        [Test]
        [Description("[TC-096] Abnormal: ThrowableBomb deals damage inside 5m radius and 0 damage outside 5m (at 5.5m)")]
        public void TC096_ThrowableBomb_DealsZeroDamageOutside5mRadius()
        {
            var insidePlayerGo = new GameObject("TestPlayerInside_TC096");
            createdObjects.Add(insidePlayerGo);
            insidePlayerGo.transform.position = new Vector3(2.0f, 0f, 0f);
            var insideCc = insidePlayerGo.AddComponent<CharacterController>();
            insideCc.radius = 0.3f;
            insideCc.height = 1.8f;
            var insideHealth = insidePlayerGo.AddComponent<HealthComponent>();
            InvokeNonPublic(insideHealth, "Awake");
            var insideVis = insidePlayerGo.AddComponent<PlayerVisibilityController>();
            insideVis.isInLobby = false;

            var outsidePlayerGo = new GameObject("TestPlayerOutside_TC096");
            createdObjects.Add(outsidePlayerGo);
            outsidePlayerGo.transform.position = new Vector3(5.5f, 0f, 0f);
            var outsideCc = outsidePlayerGo.AddComponent<CharacterController>();
            outsideCc.radius = 0.3f;
            outsideCc.height = 1.8f;
            var outsideHealth = outsidePlayerGo.AddComponent<HealthComponent>();
            InvokeNonPublic(outsideHealth, "Awake");
            var outsideVis = outsidePlayerGo.AddComponent<PlayerVisibilityController>();
            outsideVis.isInLobby = false;

            PlayerVisibilityController.ActivePlayers.Add(insideVis);
            PlayerVisibilityController.ActivePlayers.Add(outsideVis);
            registeredTestPlayers.Add(insideVis);
            registeredTestPlayers.Add(outsideVis);

            ThrowableBomb.ApplyExplosionDamageToActivePlayers(
                explosionCenter: Vector3.zero,
                radius: 5.0f,
                damage: 50f,
                layerMask: ~0,
                damageSource: null,
                alreadyDamaged: new HashSet<HealthComponent>());

            Assert.AreEqual(50f, insideHealth.CurrentHealth, 0.001f, "Target inside 5m radius (2.0m) must take 50 blast damage.");
            Assert.AreEqual(100f, outsideHealth.CurrentHealth, 0.001f, "Target outside 5m radius (5.5m) must take 0 blast damage.");
        }

        [Test]
        [Description("[TC-098c] Main path: ShadowDiverEnemy server flashlight hit triggers IsFleeing=true and prevents duplicate RPC spam")]
        public void TC098c_ShadowDiver_ServerFlashlightExposureTriggersFleeState()
        {
            var diverGo = new GameObject("TestShadowDiver_TC098c");
            createdObjects.Add(diverGo);
            diverGo.transform.position = new Vector3(0f, 0f, 5f);

            var diver = diverGo.AddComponent<ShadowDiverEnemy>();
            Assert.IsFalse(diver.IsFleeing, "ShadowDiver must not be fleeing initially.");
            Assert.AreEqual(12f, diver.fleeSpeed, 0.001f, "ShadowDiver flee speed must be 12 m/s.");
            Assert.AreEqual(3.5f, diver.fleeDuration, 0.001f, "ShadowDiver flee duration must be 3.5s.");

            bool startedFlee = diver.TryApplyFlashlightExposureFromServer(Vector3.zero);
            Assert.IsTrue(startedFlee, "First server flashlight hit must trigger flee transition.");
            Assert.IsTrue(diver.IsFleeing, "ShadowDiver.IsFleeing must become true.");

            bool repeatedTrigger = diver.TryApplyFlashlightExposureFromServer(Vector3.zero);
            Assert.IsFalse(repeatedTrigger, "Repeated exposure while already fleeing must not spam vanish RPC.");
            Assert.IsTrue(diver.IsFleeing);
        }

        [Test]
        [Description("[TC-120] [TR-09] State Transition: PlayerSurvivalState Dead -> Alive/Revived (invalid) rejected mid-round")]
        public void TC120_TR09_SurvivalTransition_DeadCannotBeRevivedMidRound()
        {
            survival.Status.Value = SurvivalStatus.Dead;

            Assert.IsTrue(survival.IsCompletelyDead, "Player must report IsCompletelyDead when Dead.");
            Assert.IsFalse(survival.IsDowned);

            var rescuerGo = new GameObject("TestRescuer_TC120");
            createdObjects.Add(rescuerGo);
            rescuerGo.AddComponent<PlayerSurvivalState>();

            var context = new InteractionContext(rescuerGo, null, null);
            Assert.IsFalse(survival.CanInteract(context), "Dead player must reject revive interaction mid-round.");
            Assert.AreEqual(SurvivalStatus.Dead, survival.CurrentStatus, "Status must remain Dead.");
        }

        [Test]
        [Description("[TC-122] [TR-11] State Transition: CombatFloor Combat -> GoToElevator before requiredKills (invalid) rejected")]
        public void TC122_TR11_CombatFloor_RejectsEarlyElevatorTransitionBeforeQuota()
        {
            for (int kills = 0; kills < 10; kills++)
            {
                CombatPhase result = CombatFloorDirector.EvaluatePhaseAfterKill(CombatPhase.Combat, kills, targetKills: 10);
                Assert.AreEqual(CombatPhase.Combat, result, $"Kills {kills}/10 must remain in Combat phase.");
            }

            // Server elevator guard rejects requests while phase is Combat/Briefing/GameOver or already resolved
            Assert.IsFalse(CombatFloorDirector.CanTriggerElevator(CombatPhase.Combat, isFloorResolved: false), "Elevator must be rejected while phase is Combat.");
            Assert.IsFalse(CombatFloorDirector.CanTriggerElevator(CombatPhase.Briefing, isFloorResolved: false), "Elevator must be rejected while phase is Briefing.");
            Assert.IsFalse(CombatFloorDirector.CanTriggerElevator(CombatPhase.GoToElevator, isFloorResolved: true), "Duplicate elevator trigger after floorResolved must be rejected.");
            Assert.IsTrue(CombatFloorDirector.CanTriggerElevator(CombatPhase.GoToElevator, isFloorResolved: false), "Elevator must be allowed only when phase is GoToElevator and unresolved.");
        }

        [Test]
        [Description("[TC-123] [TR-12] State Transition: RunSession Active -> Ended ignores duplicate end triggers")]
        public void TC123_TR12_RunSession_IgnoresDuplicateEndTriggers()
        {
            var runGo = new GameObject("TestRunSession_TC123");
            createdObjects.Add(runGo);
            var runSession = runGo.AddComponent<RunSession>();

            int endedCount = 0;
            string lastMessage = null;
            runSession.Ended += msg =>
            {
                endedCount++;
                lastMessage = msg;
            };

            Assert.IsFalse(runSession.HasEnded);

            runSession.RequestEnd("First Game Over");
            Assert.IsTrue(runSession.HasEnded);
            Assert.AreEqual(1, endedCount, "Ended event must fire exactly once.");
            Assert.AreEqual("First Game Over", lastMessage);

            runSession.RequestEnd("Duplicate Game Over");
            Assert.AreEqual(1, endedCount, "Duplicate RequestEnd must be ignored.");
            Assert.AreEqual("First Game Over", lastMessage, "Original end message must stay intact.");
        }
    }
}
