using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using TER.Auth;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

namespace TER.Tests.Multiplayer
{
    /// <summary>
    /// Auto Test Cases (Owner: Quyen) for F-01 User Authentication/OTP and TR-01/TR-02 Auth State Transitions.
    /// Calls real Unity classes: RegisterUI, LoginUI, AuthManager, and AuthModels.
    /// </summary>
    [TestFixture]
    public class TC_F01_AuthSystemsTests
    {
        private readonly List<UnityEngine.Object> createdObjects = new List<UnityEngine.Object>();
        private GameObject registerGo;
        private RegisterUI registerUI;
        private TMP_InputField usernameInput;
        private TMP_InputField emailInput;
        private TMP_InputField passwordInput;
        private TMP_InputField confirmPasswordInput;
        private TextMeshProUGUI registerMessageText;
        private AuthManager previousAuthInstance;

        private const string MissingAuthManagerErrorLog =
            "[RegisterUI] AuthManager.Instance is null! Make sure an AuthManager GameObject exists in the scene.";

        [SetUp]
        public void SetUp()
        {
            previousAuthInstance = AuthManager.Instance;
            SetAuthManagerInstance(null);

            registerGo = new GameObject("TestRegisterUI_F01");
            createdObjects.Add(registerGo);
            registerUI = registerGo.AddComponent<RegisterUI>();

            usernameInput = CreateInputField("UsernameInput");
            emailInput = CreateInputField("EmailInput");
            passwordInput = CreateInputField("PasswordInput");
            confirmPasswordInput = CreateInputField("ConfirmPasswordInput");
            registerMessageText = CreateText("RegisterMessageText");

            SetPrivateField(registerUI, "usernameInput", usernameInput);
            SetPrivateField(registerUI, "emailInput", emailInput);
            SetPrivateField(registerUI, "passwordInput", passwordInput);
            SetPrivateField(registerUI, "confirmPasswordInput", confirmPasswordInput);
            SetPrivateField(registerUI, "messageText", registerMessageText);
        }

        [TearDown]
        public void TearDown()
        {
            SetAuthManagerInstance(previousAuthInstance);

            for (int i = createdObjects.Count - 1; i >= 0; i--)
            {
                if (createdObjects[i] != null)
                    UnityEngine.Object.DestroyImmediate(createdObjects[i]);
            }
            createdObjects.Clear();
        }

        private TMP_InputField CreateInputField(string name)
        {
            var go = new GameObject(name);
            createdObjects.Add(go);
            return go.AddComponent<TMP_InputField>();
        }

        private TextMeshProUGUI CreateText(string name)
        {
            var go = new GameObject(name);
            createdObjects.Add(go);
            return go.AddComponent<TextMeshProUGUI>();
        }

        private AuthManager CreateIsolatedAuthManager(string name)
        {
            var go = new GameObject(name);
            createdObjects.Add(go);
            return go.AddComponent<AuthManager>();
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            var field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Expected private field '{fieldName}' on {target.GetType().Name}.");
            field.SetValue(target, value);
        }

        private static void SetAuthManagerInstance(AuthManager instance)
        {
            var prop = typeof(AuthManager).GetProperty("Instance", BindingFlags.Static | BindingFlags.Public);
            prop?.SetValue(null, instance);
        }

        [Test]
        [Description("[TC-003] Normal: RegisterUI accepts valid registration fields & AuthManager AES-256 session encryption round-trips securely")]
        public void TC003_AuthValidation_AcceptsValidFieldsAndEncryptsSessionProperly()
        {
            usernameInput.text = "PlayerOne";
            emailInput.text = "playerone@example.com";
            passwordInput.text = "SecurePass123";
            confirmPasswordInput.text = "SecurePass123";

            LogAssert.Expect(LogType.Error, MissingAuthManagerErrorLog);
            registerUI.OnRegisterButtonClicked();

            Assert.AreEqual(
                "Error: AuthManager instance not found in scene!",
                registerMessageText.text,
                "Valid registration fields must pass all RegisterUI validation checks.");

            // Verify real AES-256 session encryption in AuthManager (Note: BCrypt password hashing runs in BackEnd_Solution AuthService)
            var encryptMethod = typeof(AuthManager).GetMethod("EncryptSessionBytes", BindingFlags.Static | BindingFlags.NonPublic);
            var decryptMethod = typeof(AuthManager).GetMethod("DecryptSessionBytes", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(encryptMethod);
            Assert.IsNotNull(decryptMethod);

            const string plainJson = "{\"userId\":\"u_01\",\"token\":\"secret.jwt.token\"}";
            byte[] encrypted = (byte[])encryptMethod.Invoke(null, new object[] { Encoding.UTF8.GetBytes(plainJson) });
            Assert.IsNotNull(encrypted);
            Assert.Greater(encrypted.Length, 16, "AES-256 output must include 16-byte IV + ciphertext.");
            Assert.IsFalse(Encoding.UTF8.GetString(encrypted).Contains("secret.jwt.token"), "Encrypted session must not contain plaintext token.");

            byte[] decrypted = (byte[])decryptMethod.Invoke(null, new object[] { encrypted });
            Assert.AreEqual(plainJson, Encoding.UTF8.GetString(decrypted));
        }

        [Test]
        [Description("[TC-004] Boundary: Username length boundaries (3 and 50 chars accepted; 2 and 51 rejected)")]
        public void TC004_AuthValidation_UsernameLengthBoundaries()
        {
            emailInput.text = "boundary@example.com";
            passwordInput.text = "ValidPass123";
            confirmPasswordInput.text = "ValidPass123";

            usernameInput.text = "ab";
            registerUI.OnRegisterButtonClicked();
            Assert.AreEqual("Username must be between 3 and 50 characters.", registerMessageText.text, "Length 2 should fail.");

            usernameInput.text = "abc";
            LogAssert.Expect(LogType.Error, MissingAuthManagerErrorLog);
            registerUI.OnRegisterButtonClicked();
            Assert.AreEqual("Error: AuthManager instance not found in scene!", registerMessageText.text, "Length 3 should pass.");

            usernameInput.text = new string('a', 50);
            LogAssert.Expect(LogType.Error, MissingAuthManagerErrorLog);
            registerUI.OnRegisterButtonClicked();
            Assert.AreEqual("Error: AuthManager instance not found in scene!", registerMessageText.text, "Length 50 should pass.");

            usernameInput.text = new string('a', 51);
            registerUI.OnRegisterButtonClicked();
            Assert.AreEqual("Username must be between 3 and 50 characters.", registerMessageText.text, "Length 51 should fail.");
        }

        [Test]
        [Description("[TC-005] Abnormal: Password < 6 chars or mismatched confirmPassword rejected")]
        public void TC005_AuthValidation_RejectsShortPasswordAndMismatch()
        {
            usernameInput.text = "ValidUser";
            emailInput.text = "user@example.com";

            passwordInput.text = "12345";
            confirmPasswordInput.text = "12345";
            registerUI.OnRegisterButtonClicked();
            Assert.AreEqual("Password must be at least 6 characters long.", registerMessageText.text, "Password < 6 chars must fail.");

            passwordInput.text = "SecurePass";
            confirmPasswordInput.text = "SecurePassWrong";
            registerUI.OnRegisterButtonClicked();
            Assert.AreEqual("Passwords do not match!", registerMessageText.text, "Mismatched confirmPassword must fail.");
        }

        [Test]
        [Description("[TC-006] Rejected input: Duplicate email HTTP 400/409 response is handled as auth error without creating active session")]
        public void TC006_AuthRegistration_DuplicateEmailErrorRejectedWithoutSession()
        {
            const string duplicateJson = "{\"success\":false,\"message\":\"Email is already registered.\",\"errors\":[\"Email already exists\"]}";
            SimpleApiResponse response = JsonUtility.FromJson<SimpleApiResponse>(duplicateJson);

            Assert.IsNotNull(response);
            Assert.IsFalse(response.success, "Duplicate email response must have success=false.");
            Assert.AreEqual("Email already exists", response.GetErrorMessage());

            AuthManager auth = CreateIsolatedAuthManager("TestAuth_TC006");
            string receivedError = null;
            auth.OnAuthError += err => receivedError = err;

            var handleErr = typeof(AuthManager).GetMethod("HandleAuthError", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(handleErr);

            LogAssert.Expect(LogType.Error, "[AuthManager] Register failed: Email already exists");
            handleErr.Invoke(auth, new object[] { "Register", response.GetErrorMessage(), null, true });

            Assert.AreEqual("Email already exists", receivedError, "OnAuthError must surface duplicate email error.");
            Assert.IsFalse(auth.IsLoggedIn, "Rejected registration must never create a logged-in session.");
            Assert.IsTrue(string.IsNullOrEmpty(auth.Token));
        }

        [Test]
        [Description("[TC-007] Missing permission: Protected GET /api/Users/me blocks unauthenticated caller and recognizes HTTP 401")]
        public void TC007_AuthProtection_UnauthenticatedUserProfileBlockedAnd401Detected()
        {
            AuthManager auth = CreateIsolatedAuthManager("TestAuth_TC007");
            string capturedError = null;

            // Calling FetchUserProfile without Bearer JWT must fail immediately without dispatching request
            auth.FetchUserProfile(
                onSuccess: _ => Assert.Fail("Unauthenticated FetchUserProfile must not succeed."),
                onError: err => capturedError = err);

            Assert.AreEqual("User is not logged in.", capturedError);

            // Verify AuthManager centralized 401 detector for both status code 401 and empty-body HTTP 401
            var isUnauthorized = typeof(AuthManager).GetMethod("IsUnauthorized", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(isUnauthorized);
            Assert.IsTrue((bool)isUnauthorized.Invoke(null, new object[] { 401L, null }), "HTTP status 401 must be detected.");
            Assert.IsTrue((bool)isUnauthorized.Invoke(null, new object[] { 0L, "HTTP 401 Unauthorized" }), "Empty-body HTTP 401 error string must be detected.");
            Assert.IsFalse((bool)isUnauthorized.Invoke(null, new object[] { 200L, null }), "HTTP 200 must not be flagged unauthorized.");
        }

        [Test]
        [Description("[TC-112] [TR-01] State Transition: User Unverified -> Verified upon valid VerifyOtpApiResponse issues JWT and logs session in")]
        public void TC112_TR01_AuthTransition_VerifyOtpActivatesSession()
        {
            const string otpJson =
                "{\"success\":true,\"data\":{\"purpose\":\"register\",\"token\":\"jwt.verified.token\",\"user\":{\"id\":\"u_112\",\"username\":\"QuyenPlayer\",\"email\":\"quyen@example.com\",\"ownedItemKeys\":[\"kane\"]}}}";

            VerifyOtpApiResponse parsed = JsonUtility.FromJson<VerifyOtpApiResponse>(otpJson);
            Assert.IsNotNull(parsed);
            Assert.IsTrue(parsed.success);
            Assert.IsNotNull(parsed.data);
            Assert.AreEqual("jwt.verified.token", parsed.data.token);
            Assert.IsNotNull(parsed.data.user);

            AuthManager auth = CreateIsolatedAuthManager("TestAuth_TC112");
            var applySession = typeof(AuthManager).GetMethod("ApplySession", BindingFlags.Instance | BindingFlags.NonPublic);
            var stopHeartbeat = typeof(AuthManager).GetMethod("StopHeartbeat", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(applySession);

            var authResponse = new AuthResponse
            {
                id = parsed.data.user.id,
                username = parsed.data.user.username,
                email = parsed.data.user.email,
                token = parsed.data.token,
                user = parsed.data.user
            };

            applySession.Invoke(auth, new object[] { authResponse });
            stopHeartbeat?.Invoke(auth, null);

            Assert.IsTrue(auth.IsLoggedIn, "Verified OTP must transition AuthManager into logged-in state.");
            Assert.AreEqual("u_112", auth.UserId);
            Assert.AreEqual("QuyenPlayer", auth.Username);
            Assert.AreEqual("jwt.verified.token", auth.Token);
        }

        [Test]
        [Description("[TC-113] [TR-02] State Transition: User Unverified -> LoggedIn is rejected with requiresVerification=true and routes to OTP")]
        public void TC113_TR02_AuthTransition_UnverifiedLoginRejected()
        {
            const string backendJson =
                "{\"success\":false,\"message\":\"Account is not verified.\",\"requiresVerification\":true,\"email\":\"unverified@example.com\"}";

            AuthApiResponse parsed = JsonUtility.FromJson<AuthApiResponse>(backendJson);
            Assert.IsNotNull(parsed);
            Assert.IsFalse(parsed.success, "Unverified login must return success=false.");
            Assert.IsTrue(parsed.requiresVerification, "AuthApiResponse must deserialize requiresVerification=true.");
            Assert.AreEqual("unverified@example.com", parsed.email);

            var loginGo = new GameObject("TestLoginUI_TC113");
            var otpPanelGo = new GameObject("TestOtpPanel_TC113");
            createdObjects.Add(loginGo);
            createdObjects.Add(otpPanelGo);
            otpPanelGo.SetActive(false);

            var loginUI = loginGo.AddComponent<LoginUI>();
            SetPrivateField(loginUI, "otpPanel", otpPanelGo);

            var isUnverified = typeof(LoginUI).GetMethod("IsUnverifiedAccountError", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(isUnverified);
            Assert.IsTrue((bool)isUnverified.Invoke(null, new object[] { parsed.message }));
            Assert.IsFalse((bool)isUnverified.Invoke(null, new object[] { "Invalid password" }));

            var routeMethod = typeof(LoginUI).GetMethod("RouteToVerification", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(routeMethod);
            routeMethod.Invoke(loginUI, new object[] { parsed.email });

            Assert.IsTrue(otpPanelGo.activeSelf, "LoginUI must open otpPanel for unverified accounts.");
            Assert.IsFalse(loginGo.activeSelf, "LoginUI must hide itself after routing to OTP.");
        }
    }
}
