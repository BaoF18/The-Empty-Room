using System;
using System.Collections.Generic;

namespace TER.Auth
{
    [Serializable]
    public class PaymentResponse
    {
        public string id;
        public long orderCode;
        public decimal amount;
        public string checkoutUrl;
        public string status;
        public string paidAt;
    }

    [Serializable]
    public class PaymentApiResponse : ApiResponse<PaymentResponse> { }
}