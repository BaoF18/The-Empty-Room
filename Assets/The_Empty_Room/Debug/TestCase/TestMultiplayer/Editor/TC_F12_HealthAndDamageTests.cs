using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TER.EnemyAI;
using UnityEngine;
using UnityEngine.Events;

namespace TER.Tests.Multiplayer
{
    /// <summary>
    /// Auto Test Cases (Owner: Quyen) for F-12 HealthComponent & DamageDealer Authority/Rules.
    /// Calls real Unity classes: HealthComponent, DamageDealer, and ShadowDiverEnemy (EnemyBase).
    /// </summary>
    [TestFixture]
    public class TC_F12_HealthAndDamageTests
    {
        private readonly List<Object> createdObjects = new List<Object>();
        private GameObject playerGo;
        private HealthComponent health;

        [SetUp]
        public void SetUp()
        {
            playerGo = new GameObject("TestPlayer_F12");
            createdObjects.Add(playerGo);

            health = playerGo.AddComponent<HealthComponent>();
            InvokeNonPublic(health, "Awake");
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

        private static void InvokeNonPublic(object target, string methodName)
        {
            var method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(method, $"Expected non-public method '{methodName}' on {target.GetType().Name}.");
            method.Invoke(target, null);
        }

        [Test]
        [Description("[TC-080] Normal: HealthComponent deducts positive damage (100->65) and heals up to MaxHP (65->85)")]
        public void TC080_HealthComponent_DeductsDamageAndHealsUpToMaxHP()
        {
            Assert.AreEqual(100f, health.CurrentHealth, 0.001f);

            health.TakeDamage(35f);
            Assert.AreEqual(65f, health.CurrentHealth, 0.001f, "100 HP - 35 damage must equal 65 HP.");

            health.Heal(20f);
            Assert.AreEqual(85f, health.CurrentHealth, 0.001f, "65 HP + 20 heal must equal 85 HP.");
        }

        [Test]
        [Description("[TC-081] Boundary: HealthComponent clamps HP at 0 (no negative) and MaxHP (no overheal)")]
        public void TC081_HealthComponent_ClampsAtZeroAndMaxHP()
        {
            health.TakeDamage(20f);
            health.Heal(500f);
            Assert.AreEqual(100f, health.CurrentHealth, 0.001f, "Overheal must clamp cleanly at MaxHP (100).");

            health.TakeDamage(999f);
            Assert.AreEqual(0f, health.CurrentHealth, 0.001f, "Overkill damage must clamp cleanly at 0.");
            Assert.IsTrue(health.IsDead, "HealthComponent must transition to IsDead at 0 HP.");
        }

        [Test]
        [Description("[TC-082] Abnormal: DamageDealer blocks enemy-on-enemy friendly fire and dead enemy attacks")]
        public void TC082_DamageDealer_BlocksFriendlyFireAndDeadEnemyAttacks()
        {
            var enemy1Go = new GameObject("TestEnemy1_TC082");
            createdObjects.Add(enemy1Go);
            enemy1Go.AddComponent<ShadowDiverEnemy>();
            // EnemyBase has [RequireComponent(typeof(HealthComponent))], so reuse the existing component.
            var enemy1Health = enemy1Go.GetComponent<HealthComponent>();
            Assert.IsNotNull(enemy1Health);
            InvokeNonPublic(enemy1Health, "Awake");
            var enemy1Dealer = enemy1Go.AddComponent<DamageDealer>();
            enemy1Dealer.damageAmount = 25f;

            var enemy2Go = new GameObject("TestEnemy2_TC082");
            createdObjects.Add(enemy2Go);
            enemy2Go.AddComponent<ShadowDiverEnemy>();
            var enemy2Health = enemy2Go.GetComponent<HealthComponent>();
            Assert.IsNotNull(enemy2Health);
            InvokeNonPublic(enemy2Health, "Awake");

            // 1. Enemy-on-Enemy friendly fire blocked
            enemy1Dealer.DealDamageTo(enemy2Go);
            Assert.AreEqual(100f, enemy2Health.CurrentHealth, 0.001f, "Friendly fire between EnemyBase entities must deal 0 damage.");

            // 2. Dead enemy attack blocked
            enemy1Health.TakeDamage(999f);
            Assert.IsTrue(enemy1Health.IsDead);
            enemy1Dealer.DealDamageTo(playerGo);
            Assert.AreEqual(100f, health.CurrentHealth, 0.001f, "Dead enemy DamageDealer must deal 0 damage.");

            // 3. Living enemy deals damage normally to Player
            var enemy2Dealer = enemy2Go.AddComponent<DamageDealer>();
            enemy2Dealer.damageAmount = 20f;
            enemy2Dealer.DealDamageTo(playerGo);
            Assert.AreEqual(80f, health.CurrentHealth, 0.001f, "Living enemy must deal configured damage to player.");
        }

        [Test]
        [Description("[F-12] GDD Difficulty Scaling & Network Health Sync: ConfigureGddStats scales HP (1.0x/1.2x/1.5x) and ApplyNetworkHealth syncs client")]
        public void F12_HealthComponent_GddScalingAndNetworkHealthSync()
        {
            health.ConfigureGddStats(baseHp: 100f, multiplier: 1.5f);
            Assert.AreEqual(150f, health.MaxHealth, 0.001f, "Hard multiplier (1.5x) must scale 100 base HP to 150.");
            Assert.AreEqual(150f, health.CurrentHealth, 0.001f);

            int damageEvents = 0;
            int healEvents = 0;
            health.OnTakeDamage ??= new UnityEvent();
            health.OnHeal ??= new UnityEvent();
            health.OnTakeDamage.AddListener(() => damageEvents++);
            health.OnHeal.AddListener(() => healEvents++);

            health.ApplyNetworkHealth(90f);
            Assert.AreEqual(90f, health.CurrentHealth, 0.001f);
            Assert.AreEqual(1, damageEvents, "Lower synced HP must invoke OnTakeDamage.");

            health.ApplyNetworkHealth(120f);
            Assert.AreEqual(120f, health.CurrentHealth, 0.001f);
            Assert.AreEqual(1, healEvents, "Higher synced HP must invoke OnHeal.");
        }
    }
}

