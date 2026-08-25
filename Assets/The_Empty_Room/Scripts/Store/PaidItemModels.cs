using System;

namespace TER.Auth
{
    [Serializable]
    public class PaidItem
    {
        public string id;
        public string itemKey;
        public string name;
        public int price;
        public string imageKey;
        public bool owned;
    }

    [Serializable]
    public class PaidItemsApiResponse : ApiResponse<PaidItem[]> { }

    [Serializable]
    public class CheckoutRequest
    {
        public string itemKey;
    }
}