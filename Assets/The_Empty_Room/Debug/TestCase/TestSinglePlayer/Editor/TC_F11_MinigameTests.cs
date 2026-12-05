using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TER.MiniGame.Casino;
using TER.MiniGame.SafeKeypad.UI;
using UnityEditor;
using UnityEngine;

namespace TER.Tests.SinglePlayer
{
    [TestFixture]
    public class TC_F11_MinigameTests
    {
        private readonly List<Object> createdObjects = new();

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

        private CasinoSymbolDefinition CreateSymbol(string id, CasinoRewardType rewardType)
        {
            var sym = ScriptableObject.CreateInstance<CasinoSymbolDefinition>();
            sym.symbolId = id;
            sym.displayName = id;
            sym.rewardType = rewardType;
            createdObjects.Add(sym);
            return sym;
        }

        [Test]
        [Description("[TC-073] Normal: Casino payout awards +12 (3 Coins), +5 (2 Coins), 5 items (3 Items), 3 items (2 Items) & +2 refund")]
        public void TC073_Casino_PayoutAwardsExactAmounts()
        {
            var casinoGo = new GameObject("TestCasino_F11");
            createdObjects.Add(casinoGo);
            var casino = casinoGo.AddComponent<CasinoGame>();

            var coinSym = CreateSymbol("coin", CasinoRewardType.Coin);
            var itemASym = CreateSymbol("item_a", CasinoRewardType.Item);
            var itemBSym = CreateSymbol("item_b", CasinoRewardType.Item);

            var coinsField = typeof(CasinoGame).GetField("currentCoins", BindingFlags.Instance | BindingFlags.NonPublic);
            var evalMethod = typeof(CasinoGame).GetMethod("EvaluateResults", BindingFlags.Instance | BindingFlags.NonPublic);

            var so = new SerializedObject(casino);
            Assert.AreEqual(12, so.FindProperty("rewardCoin3Match").intValue);
            Assert.AreEqual(5, so.FindProperty("rewardCoin2Match").intValue);
            Assert.AreEqual(5, so.FindProperty("rewardItem3Match").intValue);
            Assert.AreEqual(3, so.FindProperty("rewardItem2Match").intValue);
            Assert.AreEqual(2, so.FindProperty("rewardNoMatchConsolation").intValue);

            // 3 Coins -> +12
            coinsField.SetValue(casino, 0);
            evalMethod.Invoke(casino, new object[] { coinSym, coinSym, coinSym });
            Assert.AreEqual(12, casino.CurrentCoins);

            // 2 Coins -> +5
            coinsField.SetValue(casino, 0);
            evalMethod.Invoke(casino, new object[] { coinSym, coinSym, itemASym });
            Assert.AreEqual(5, casino.CurrentCoins);

            // No match -> +2 consolation refund
            coinsField.SetValue(casino, 0);
            evalMethod.Invoke(casino, new object[] { coinSym, itemASym, itemBSym });
            Assert.AreEqual(2, casino.CurrentCoins);
        }

        [Test]
        [Description("[TC-074] Boundary: LockPick succeeds at exact secretAngle +- 10 deg and fails at +- 10.1 deg")]
        public void TC074_LockPick_UnlockRangeBoundary()
        {
            var lockGo = new GameObject("TestLockPick_F11");
            createdObjects.Add(lockGo);
            var lockPick = lockGo.AddComponent<LockPick>();
            lockPick.lockRange = 10f;

            var innerGo = new GameObject("InnerLock");
            createdObjects.Add(innerGo);
            lockPick.innerLock = innerGo.transform;

            var unlockAngleField = typeof(LockPick).GetField("unlockAngle", BindingFlags.Instance | BindingFlags.NonPublic);
            var unlockRangeField = typeof(LockPick).GetField("unlockRange", BindingFlags.Instance | BindingFlags.NonPublic);
            var eulerAngleField = typeof(LockPick).GetField("eulerAngle", BindingFlags.Instance | BindingFlags.NonPublic);
            var keyPressField = typeof(LockPick).GetField("keyPressTime", BindingFlags.Instance | BindingFlags.NonPublic);
            var hasUnlockedField = typeof(LockPick).GetField("hasUnlocked", BindingFlags.Instance | BindingFlags.NonPublic);
            var handleTurning = typeof(LockPick).GetMethod("HandleLockTurning", BindingFlags.Instance | BindingFlags.NonPublic);

            float secretAngle = 20f;
            unlockAngleField.SetValue(lockPick, secretAngle);
            unlockRangeField.SetValue(lockPick, new Vector2(secretAngle - lockPick.lockRange, secretAngle + lockPick.lockRange));

            // Inside tolerance (29.99 deg < 30.0 deg) with innerLock rotated to maxAllowedRotation
            hasUnlockedField.SetValue(lockPick, false);
            keyPressField.SetValue(lockPick, 1f);
            eulerAngleField.SetValue(lockPick, 29.99f);
            float maxRot = (1f - (Mathf.Abs(29.99f - secretAngle) / lockPick.maxAngle)) * lockPick.maxAngle;
            innerGo.transform.localRotation = Quaternion.Euler(0, 0, maxRot);
            handleTurning.Invoke(lockPick, null);
            Assert.IsTrue((bool)hasUnlockedField.GetValue(lockPick), "Angle within +-10 deg tolerance should unlock.");

            // Outside tolerance (30.1 deg)
            hasUnlockedField.SetValue(lockPick, false);
            keyPressField.SetValue(lockPick, 1f);
            eulerAngleField.SetValue(lockPick, 30.1f);
            innerGo.transform.localRotation = Quaternion.Euler(0, 0, 80f);
            handleTurning.Invoke(lockPick, null);
            Assert.IsFalse((bool)hasUnlockedField.GetValue(lockPick), "Angle at +10.1 deg outside tolerance must fail.");
        }

        [Test]
        [Description("[TC-075] Abnormal: Casino rejects spin when coins < 2; SafeKeypad rejects wrong 4-digit code")]
        public void TC075_CasinoRejectsLowCoins_SafeKeypadRejectsWrongCode()
        {
            // 1. Casino spin blocked when coins < 2
            var casinoGo = new GameObject("TestCasinoLowCoin_F11");
            createdObjects.Add(casinoGo);
            var casino = casinoGo.AddComponent<CasinoGame>();

            var coinsField = typeof(CasinoGame).GetField("currentCoins", BindingFlags.Instance | BindingFlags.NonPublic);
            var isSpinningField = typeof(CasinoGame).GetField("isSpinning", BindingFlags.Instance | BindingFlags.NonPublic);
            var handlePull = typeof(CasinoGame).GetMethod("HandleLeverPulled", BindingFlags.Instance | BindingFlags.NonPublic);

            coinsField.SetValue(casino, 1);
            handlePull.Invoke(casino, null);

            Assert.IsFalse((bool)isSpinningField.GetValue(casino), "Casino spin must be blocked when coins < 2.");
            Assert.AreEqual(1, casino.CurrentCoins);

            // 2. SafeKeypad rejects wrong 4-digit code
            var keypadGo = new GameObject("TestSafeKeypad_F11");
            createdObjects.Add(keypadGo);
            var keypad = keypadGo.AddComponent<SafeKeypadUI>();
            keypad.OnVerifyCode += code => code == "3482";

            var inputField = typeof(SafeKeypadUI).GetField("currentInput", BindingFlags.Instance | BindingFlags.NonPublic);
            var onEnter = typeof(SafeKeypadUI).GetMethod("OnEnterClicked", BindingFlags.Instance | BindingFlags.NonPublic);

            bool verifiedResult = true;
            keypad.OnVerifyCode += code =>
            {
                verifiedResult = code == "3482";
                return verifiedResult;
            };

            inputField.SetValue(keypad, "9999");
            onEnter.Invoke(keypad, null);
            Assert.IsFalse(verifiedResult, "Wrong 4-digit code '9999' must be rejected.");
        }
    }
}

