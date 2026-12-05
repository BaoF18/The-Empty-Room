using System;
using System.Collections;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;

namespace TER.Auth
{
    /// <summary>
    /// Starts one PayOS checkout and waits for the verified backend webhook.
    /// Assign OnPurchaseButtonClicked to the Store item's Purchase button.
    /// </summary>
    public class StoreUI : MonoBehaviour
    {
        [Header("Catalog")]
        [SerializeField] private PaidItemCard itemCardPrefab;
        [SerializeField] private Transform itemsContainer;
        [SerializeField] private Texture2D placeholderTexture;

        [Header("Status")]
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private GameObject congratulationsModal;
        [SerializeField] private GameObject homePanel;

        [Header("Images")]
        [SerializeField] private string itemImagesResourcesFolder = "PaidItems";

        [Header("Polling")]
        [SerializeField] private float statusPollSeconds = 2f;
        [SerializeField] private float statusTimeoutSeconds = 300f;

        private Coroutine statusCoroutine;
        private bool purchaseInProgress;

        private void OnEnable()
        {
            if (congratulationsModal != null)
                congratulationsModal.SetActive(false);
            LoadCatalog();
        }

        private void LoadCatalog(bool clearStatus = true)
        {
            if (AuthManager.Instance == null || !AuthManager.Instance.IsLoggedIn)
            {
                SetStatus("Please log in before opening the store.");
                return;
            }
            if (itemCardPrefab == null || itemsContainer == null)
            {
                SetStatus("Store item card is not configured.");
                return;
            }
            StartCoroutine(GetCatalog(clearStatus));
        }

        public void OnBackToHomeButtonClicked()
        {
            if (purchaseInProgress)
                return;

            if (homePanel == null)
            {
                Debug.LogWarning("[StoreUI] homePanel reference is not assigned.");
                return;
            }

            homePanel.SetActive(true);
            gameObject.SetActive(false);
        }

        private IEnumerator GetCatalog(bool clearStatus)
        {
            using var request = UnityWebRequest.Get($"{AuthManager.ApiBaseUrl}/api/paid-items");
            request.SetRequestHeader("Authorization", $"Bearer {AuthManager.Instance.Token}");
            request.SetRequestHeader("Accept", "application/json");
            yield return request.SendWebRequest();

            if (!IsSuccessful(request))
            {
                SetStatus($"Unable to load store: {GetError(request)}");
                yield break;
            }

            PaidItemsApiResponse response;
            try
            {
                response = JsonUtility.FromJson<PaidItemsApiResponse>(request.downloadHandler.text);
            }
            catch (Exception ex)
            {
                SetStatus($"Invalid store response: {ex.Message}");
                yield break;
            }

            if (response == null || !response.success || response.data == null)
            {
                SetStatus(response != null ? response.GetErrorMessage() : "Store response was empty.");
                yield break;
            }

            ClearCards();
            foreach (var item in response.data)
            {
                var card = Instantiate(itemCardPrefab, itemsContainer);
                var texture = string.IsNullOrWhiteSpace(item.imageKey)
                    ? placeholderTexture
                    : Resources.Load<Texture2D>($"{itemImagesResourcesFolder}/{item.imageKey}");
                card.Configure(item, texture != null ? texture : placeholderTexture, StartPurchase);
            }
            if (clearStatus)
                SetStatus(string.Empty);
        }

        private void StartPurchase(string itemKey)
        {
            if (purchaseInProgress)
                return;

            if (AuthManager.Instance == null || !AuthManager.Instance.IsLoggedIn)
            {
                SetStatus("Please log in before purchasing.");
                return;
            }

            purchaseInProgress = true;
            SetStatus("Creating payment...");
            StartCoroutine(CreateCheckout(itemKey));
        }

        private IEnumerator CreateCheckout(string itemKey)
        {
            var payload = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new CheckoutRequest { itemKey = itemKey }));
            using var request = new UnityWebRequest($"{AuthManager.ApiBaseUrl}/api/payments/checkout", "POST");
            request.uploadHandler = new UploadHandlerRaw(payload);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Authorization", $"Bearer {AuthManager.Instance.Token}");
            request.SetRequestHeader("Accept", "application/json");

            yield return request.SendWebRequest();

            if (!IsSuccessful(request))
            {
                SetStatus($"Unable to create payment: {GetError(request)}");
                purchaseInProgress = false;
                yield break;
            }

            PaymentApiResponse response;
            try
            {
                response = JsonUtility.FromJson<PaymentApiResponse>(request.downloadHandler.text);
            }
            catch (Exception ex)
            {
                SetStatus($"Invalid payment response: {ex.Message}");
                purchaseInProgress = false;
                yield break;
            }

            if (response == null || !response.success || response.data == null ||
                string.IsNullOrWhiteSpace(response.data.checkoutUrl))
            {
                SetStatus(response != null ? response.GetErrorMessage() : "Payment response was empty.");
                purchaseInProgress = false;
                yield break;
            }

            SetStatus("Complete payment in your external browser. Waiting for confirmation...");
            Application.OpenURL(response.data.checkoutUrl);
            statusCoroutine = StartCoroutine(PollPaymentStatus(response.data.orderCode));
        }

        private IEnumerator PollPaymentStatus(long orderCode)
        {
            var startedAt = Time.realtimeSinceStartup;

            while (Time.realtimeSinceStartup - startedAt < statusTimeoutSeconds)
            {
                using var request = UnityWebRequest.Get(
                    $"{AuthManager.ApiBaseUrl}/api/payments/{orderCode}/status");
                request.SetRequestHeader("Authorization", $"Bearer {AuthManager.Instance.Token}");
                request.SetRequestHeader("Accept", "application/json");

                yield return request.SendWebRequest();

                if (IsSuccessful(request))
                {
                    var response = JsonUtility.FromJson<PaymentApiResponse>(request.downloadHandler.text);
                    if (response != null && response.success && response.data != null &&
                        string.Equals(response.data.status, "Paid", StringComparison.OrdinalIgnoreCase))
                    {
                        purchaseInProgress = false;
                        statusCoroutine = null;
                        SetStatus("Payment successful. Your item is now available in the Store.");
                        AuthManager.Instance?.RefreshOwnedItems();
                        LoadCatalog(false);
                        yield break;
                    }
                }

                yield return new WaitForSecondsRealtime(statusPollSeconds);
            }

            statusCoroutine = null;
            purchaseInProgress = false;
            SetStatus("Payment confirmation timed out. You can try again.");
        }

        private void ClearCards()
        {
            for (var index = itemsContainer.childCount - 1; index >= 0; index--)
                Destroy(itemsContainer.GetChild(index).gameObject);
        }

        private void OnDisable()
        {
            if (statusCoroutine != null)
            {
                StopCoroutine(statusCoroutine);
                statusCoroutine = null;
            }
            purchaseInProgress = false;
        }

        private void SetStatus(string message)
        {
            if (statusText != null)
                statusText.text = message;
            Debug.Log($"[StoreUI] {message}");
        }

        private static bool IsSuccessful(UnityWebRequest request)
        {
            return request.result == UnityWebRequest.Result.Success &&
                   request.responseCode >= 200 && request.responseCode < 300;
        }

        private static string GetError(UnityWebRequest request)
        {
            if (!string.IsNullOrWhiteSpace(request.downloadHandler?.text))
                return request.downloadHandler.text;
            return $"HTTP {request.responseCode}: {request.error}";
        }
    }
}