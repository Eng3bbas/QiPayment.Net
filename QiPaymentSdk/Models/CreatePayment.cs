using System.Text.Json.Serialization;

namespace QiPaymentSdk.Models;

/// <summary>POST /payment. Creates a payment and returns it with a <c>formUrl</c>.
/// Also used to save a card (tokenize) and to pay with a saved token.</summary>
public static class CreatePayment
{
    internal const string Endpoint = "/payment";

    public sealed record Request
    {
        /// <summary>Unique per request (UUID v4). Generated automatically when null.</summary>
        [JsonPropertyName("requestId")]
        public string? RequestId { get; init; }

        /// <summary>Required for payments. Must be omitted (null) when <see cref="NonPaymentOperation"/> is true.</summary>
        [JsonPropertyName("amount")]
        public decimal? Amount { get; init; }

        /// <summary>ISO 4217 code, e.g. IQD.</summary>
        [JsonPropertyName("currency")]
        public required string Currency { get; init; }

        /// <summary>Payment form locale, e.g. en_US. Terminal default when null.</summary>
        [JsonPropertyName("locale")]
        public string? Locale { get; init; }

        /// <summary>Merchant fees.</summary>
        [JsonPropertyName("fees")]
        public decimal? Fees { get; init; }

        /// <summary>Where the payer is redirected after finishing on the hosted page (max 1024 chars). Optional; not sent when null or empty.</summary>
        [JsonPropertyName("finishPaymentUrl")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? FinishPaymentUrl { get; init; }

        /// <summary>Public HTTPS webhook URL that receives the payment result. Optional; not sent when null or empty. Without it no webhook is sent and you must poll the status.</summary>
        [JsonPropertyName("notificationUrl")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? NotificationUrl { get; init; }

        [JsonPropertyName("customerInfo")]
        public CustomerInfo? CustomerInfo { get; init; }

        /// <summary>Optional browser details. If sent, the gateway requires its mandatory fields.</summary>
        [JsonPropertyName("browserInfo")]
        public Dictionary<string, object?>? BrowserInfo { get; init; }

        [JsonPropertyName("additionalInfo")]
        public Dictionary<string, string>? AdditionalInfo { get; init; }

        /// <summary>True for payments started from a mobile app (Mobile SDK).</summary>
        [JsonPropertyName("appChannel")]
        public bool? AppChannel { get; init; }

        /// <summary>When false, 3DS challenge is enabled.</summary>
        [JsonPropertyName("withoutAuthenticate")]
        public bool? WithoutAuthenticate { get; init; }

        /// <summary>Ask the gateway to issue a payment token for the payer's card.</summary>
        [JsonPropertyName("needPaymentToken")]
        public bool? NeedPaymentToken { get; init; }

        /// <summary>Requested token type.</summary>
        [JsonPropertyName("tokenType")]
        public TokenType? TokenType { get; init; }

        /// <summary>Save the card without charging. Requires NeedPaymentToken = true and Amount = null.</summary>
        [JsonPropertyName("nonPaymentOperation")]
        public bool? NonPaymentOperation { get; init; }

        /// <summary>Merchant-initiated recurring charge on an AUTH token.</summary>
        [JsonPropertyName("recurrent")]
        public bool? Recurrent { get; init; }

        /// <summary>Use <see cref="Models.PaymentData.FromToken"/> to charge a saved card.</summary>
        [JsonPropertyName("paymentData")]
        public PaymentData? PaymentData { get; init; }
    }

    public sealed record Response : PaymentDetails;
}
