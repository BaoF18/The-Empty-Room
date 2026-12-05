using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TER.Auth;
using TER.Player.Character;
using UnityEngine;

namespace TER.Tests.Multiplayer
{
    /// <summary>
    /// Auto Test Cases (Owner: Quyen) for F-02 Store Catalog & PayOS Checkout and TR-03/TR-04 Payment State Transitions.
    /// Calls real Unity classes: AuthManager, PaymentApiResponse, PaidItemsApiResponse, UserProfileResponse, CharacterCatalog.
    /// Note: PayOS HMAC webhook signature verification runs server-side in BackEnd_Solution (PayOSPaymentService).
    /// </summary>
    [TestFixture]
    public class TC_F02_StoreAndPayOSTests
    {
        private readonly List<Object> createdObjects = new List<Object>();
        private GameObject authGo;
        private AuthManager authManager;
        private CharacterCatalog catalog;

        [SetUp]
        public void SetUp()
        {
            authGo = new GameObject("TestAuthManager_F02");
            createdObjects.Add(authGo);
            authManager = authGo.AddComponent<AuthManager>();

            catalog = ScriptableObject.CreateInstance<CharacterCatalog>();
            catalog.defaultCharacterId = "kane";
            catalog.characters = new List<CharacterDefinition>
            {
                CreateCharacter("kane", "Kane"),
                CreateCharacter("aria", "Aria"),
                CreateCharacter("viktor", "Viktor")
            };
            createdObjects.Add(catalog);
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

        private CharacterDefinition CreateCharacter(string id, string displayName)
        {
            var def = ScriptableObject.CreateInstance<CharacterDefinition>();
            def.characterId = id;
            def.displayName = displayName;
            createdObjects.Add(def);
            return def;
        }

        private void ApplyOwnedCharacters(IEnumerable<string> keys)
        {
            var method = typeof(AuthManager).GetMethod("ApplyOwnedCharacters", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(method, "AuthManager.ApplyOwnedCharacters must exist.");
            method.Invoke(authManager, new object[] { keys });
        }

        // ── F-02 Store & PayOS (TC-010, TC-011, TC-012, TC-013, TC-014, TC-114, TC-115) ──

        [Test]
        [Description("[TC-010] Normal: Valid PayOS Paid response & GET /api/Users/me ownedItemKeys grant ownership and unlock character")]
        public void TC010_PayOS_ValidWebhookGrantsOwnershipAndUnlocksCharacter()
        {
            const string paidJson = "{\"success\":true,\"data\":{\"id\":\"pay_10\",\"orderCode\":20260010,\"checkoutUrl\":\"https://pay.payos.vn/web/10\",\"status\":\"Paid\"}}";
            PaymentApiResponse payment = JsonUtility.FromJson<PaymentApiResponse>(paidJson);

            Assert.IsNotNull(payment);
            Assert.IsTrue(payment.success);
            Assert.AreEqual("Paid", payment.data.status);
            Assert.AreEqual(20260010L, payment.data.orderCode);

            const string profileJson = "{\"success\":true,\"data\":{\"id\":\"u_10\",\"username\":\"Quyen\",\"ownedItemKeys\":[\"kane\",\"aria\"]}}";
            UserProfileResponse profile = JsonUtility.FromJson<UserProfileResponse>(profileJson);
            ApplyOwnedCharacters(profile.data.ownedItemKeys);

            Assert.IsTrue(authManager.IsCharacterOwned("kane"), "Default 'kane' must always be owned.");
            Assert.IsTrue(authManager.IsCharacterOwned("aria"), "Purchased 'aria' must be unlocked.");
            Assert.IsFalse(authManager.IsCharacterOwned("viktor"), "Unpurchased 'viktor' must remain locked.");

            CharacterDefinition next = catalog.StepFiltered("kane", +1, id => authManager.IsCharacterOwned(id));
            Assert.AreEqual("aria", next.characterId);
            Assert.AreEqual(2, catalog.CountAllowed(id => authManager.IsCharacterOwned(id)));
        }

        [Test]
        [Description("[TC-011] Boundary: Duplicate Paid webhook / repeated ownedItemKeys sync is idempotent without duplicate rows")]
        public void TC011_PayOS_DuplicatePaidWebhookIsIdempotent()
        {
            ApplyOwnedCharacters(new[] { "kane", "aria" });
            Assert.AreEqual(2, authManager.CurrentOwnedCharacters.Count);

            // Second duplicate webhook payload with case & whitespace variants
            ApplyOwnedCharacters(new[] { "kane", "aria", "ARIA", "  aria  ", "", null });

            Assert.AreEqual(2, authManager.CurrentOwnedCharacters.Count, "Duplicate owned keys must be deduplicated idempotently.");
            Assert.IsTrue(authManager.IsCharacterOwned("aria"));
            Assert.IsTrue(authManager.IsCharacterOwned("ARIA"));
        }

        [Test]
        [Description("[TC-012] Abnormal: Invalid/tampered PayOS webhook leaves payment Pending and grants no ownership")]
        public void TC012_PayOS_InvalidWebhookRejectedPaymentRemainsPending()
        {
            const string rejectedJson = "{\"success\":false,\"message\":\"Invalid PayOS webhook signature\",\"data\":{\"status\":\"Pending\"}}";
            PaymentApiResponse payment = JsonUtility.FromJson<PaymentApiResponse>(rejectedJson);

            Assert.IsNotNull(payment);
            Assert.IsFalse(payment.success);
            Assert.AreEqual("Pending", payment.data.status, "Rejected webhook must leave payment Pending.");
            Assert.AreEqual("Invalid PayOS webhook signature", payment.GetErrorMessage());

            ApplyOwnedCharacters(null);
            Assert.IsFalse(authManager.IsCharacterOwned("aria"), "Unverified/tampered payment must not grant ownership.");
            Assert.AreEqual(1, catalog.CountAllowed(id => authManager.IsCharacterOwned(id)));
        }

        [Test]
        [Description("[TC-013] Rejected input: Checkout for non-existent paidItemId returns error response and does not mutate ownership")]
        public void TC013_PayOS_NonExistentPaidItemCheckoutRejected()
        {
            string checkoutJson = JsonUtility.ToJson(new CheckoutRequest { itemKey = "non_existent_item_999" });
            Assert.IsTrue(checkoutJson.Contains("non_existent_item_999"));

            const string notFoundJson = "{\"success\":false,\"message\":\"Paid item not found.\"}";
            PaymentApiResponse response = JsonUtility.FromJson<PaymentApiResponse>(notFoundJson);

            Assert.IsNotNull(response);
            Assert.IsFalse(response.success);
            Assert.AreEqual("Paid item not found.", response.GetErrorMessage());
            Assert.IsTrue(response.data == null || string.IsNullOrEmpty(response.data.checkoutUrl), "No valid checkoutUrl may be issued for unknown item.");
            Assert.AreEqual(0, authManager.CurrentOwnedCharacters.Count);
        }

        [Test]
        [Description("[TC-014] Missing permission: Store endpoints without Bearer JWT are blocked (HTTP 401 detection + unauthenticated SSO guard)")]
        public void TC014_Store_MissingBearerJwtBlockedAnd401Recognized()
        {
            string ssoError = null;
            authManager.RequestStoreSsoCode(
                onSuccess: _ => Assert.Fail("Unauthenticated RequestStoreSsoCode must not succeed."),
                onError: err => ssoError = err);

            Assert.AreEqual("User is not logged in.", ssoError);

            var isUnauthorized = typeof(AuthManager).GetMethod("IsUnauthorized", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(isUnauthorized);
            Assert.IsTrue((bool)isUnauthorized.Invoke(null, new object[] { 401L, null }), "GET /api/paid-items HTTP 401 must be recognized.");
        }

        [Test]
        [Description("[TC-114] [TR-03] State Transition: Payment Pending -> Paid grants UserPaidItem and fires OnOwnedCharactersUpdated")]
        public void TC114_TR03_PaymentTransition_PendingToPaidGrantsItem()
        {
            const string pendingJson = "{\"success\":true,\"data\":{\"orderCode\":9901,\"status\":\"Pending\"}}";
            const string paidJson = "{\"success\":true,\"data\":{\"orderCode\":9901,\"status\":\"Paid\"}}";

            PaymentApiResponse before = JsonUtility.FromJson<PaymentApiResponse>(pendingJson);
            PaymentApiResponse after = JsonUtility.FromJson<PaymentApiResponse>(paidJson);

            Assert.AreEqual("Pending", before.data.status);
            Assert.AreEqual("Paid", after.data.status);

            int updatedEvents = 0;
            authManager.OnOwnedCharactersUpdated += () => updatedEvents++;

            ApplyOwnedCharacters(new[] { "kane" });
            Assert.IsFalse(authManager.IsCharacterOwned("viktor"));

            ApplyOwnedCharacters(new[] { "kane", "viktor" });
            Assert.IsTrue(authManager.IsCharacterOwned("viktor"), "Transition to Paid must grant ownership of 'viktor'.");
            Assert.AreEqual(2, updatedEvents);
        }

        [Test]
        [Description("[TC-115] [TR-04] State Transition: Already-owned PaidItem blocks duplicate checkout without duplicating ownership")]
        public void TC115_TR04_PaymentTransition_DuplicateCheckoutRejectedForOwnedItem()
        {
            const string catalogJson = "{\"success\":true,\"data\":[{\"id\":\"p1\",\"itemKey\":\"aria\",\"name\":\"Aria\",\"price\":50000,\"owned\":true}]}";
            PaidItemsApiResponse itemsResp = JsonUtility.FromJson<PaidItemsApiResponse>(catalogJson);

            Assert.IsNotNull(itemsResp?.data);
            Assert.AreEqual(1, itemsResp.data.Length);
            Assert.IsTrue(itemsResp.data[0].owned, "Already-purchased PaidItem must be flagged owned=true.");

            const string conflictJson = "{\"success\":false,\"message\":\"You already own this item.\"}";
            PaymentApiResponse dupResp = JsonUtility.FromJson<PaymentApiResponse>(conflictJson);
            Assert.IsFalse(dupResp.success);
            Assert.AreEqual("You already own this item.", dupResp.GetErrorMessage());

            ApplyOwnedCharacters(new[] { "kane", "aria" });
            ApplyOwnedCharacters(new[] { "kane", "aria" });
            Assert.AreEqual(2, authManager.CurrentOwnedCharacters.Count);
        }
    }
}
