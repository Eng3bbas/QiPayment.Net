using System.Text.Json.Serialization;

namespace QiPaymentSdk.Models;

/// <summary>POST /payment/{paymentId}/cancel or /payment/cancel/by/request/{paymentRequestId}.
/// Possible before processing starts, or while a completed payment awaits confirmation.</summary>
public static class CancelPayment
{
    public sealed record Request
    {
        /// <summary>Gateway payment ID to cancel. Set this or <see cref="PaymentRequestId"/>.</summary>
        [JsonIgnore]
        public string? PaymentId { get; init; }

        /// <summary>The <c>requestId</c> used when the payment was created. Set this or <see cref="PaymentId"/>.</summary>
        [JsonIgnore]
        public string? PaymentRequestId { get; init; }

        /// <summary>Unique per request (UUID v4). Generated automatically when null.</summary>
        [JsonPropertyName("requestId")]
        public string? RequestId { get; init; }

        /// <summary>Optional. Not in the documented body, but part of the cancel signature string.</summary>
        [JsonPropertyName("amount")]
        public decimal? Amount { get; init; }
    }

    public sealed record Response : PaymentDetails;
}
