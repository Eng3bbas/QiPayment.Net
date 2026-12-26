using System.Text.Json;
using System.Text.Json.Serialization;

namespace QiPaymentSdk.Models;

/// <summary>POST /payment/{paymentId}/refund or /payment/refund/by/request/{paymentRequestId}.
/// Full or partial refund; total refunds cannot exceed the payment amount.</summary>
public static class RefundPayment
{
    public sealed record Request
    {
        /// <summary>Gateway payment ID to refund. Set this or <see cref="PaymentRequestId"/>.</summary>
        [JsonIgnore]
        public string? PaymentId { get; init; }

        /// <summary>The <c>requestId</c> used when the payment was created. Set this or <see cref="PaymentId"/>.</summary>
        [JsonIgnore]
        public string? PaymentRequestId { get; init; }

        /// <summary>Unique per request (UUID v4). Generated automatically when null.</summary>
        [JsonPropertyName("requestId")]
        public string? RequestId { get; init; }

        [JsonPropertyName("amount")]
        public required decimal Amount { get; init; }

        /// <summary>Free text, e.g. the refund reason.</summary>
        [JsonPropertyName("message")]
        public string? Message { get; init; }

        /// <summary>Optional extra parameters (e.g. phone, recipientBankId, processRefundAsOct).</summary>
        [JsonPropertyName("extParams")]
        public Dictionary<string, object?>? ExtParams { get; init; }
    }

    public sealed record Response
    {
        [JsonPropertyName("refundId")]
        public string? RefundId { get; init; }

        [JsonPropertyName("requestId")]
        public string? RequestId { get; init; }

        [JsonPropertyName("paymentId")]
        public string? PaymentId { get; init; }

        [JsonPropertyName("amount")]
        public decimal? Amount { get; init; }

        [JsonPropertyName("status")]
        public PaymentStatus? Status { get; init; }

        [JsonPropertyName("canceled")]
        public bool? Canceled { get; init; }

        [JsonPropertyName("currency")]
        public string? Currency { get; init; }

        [JsonPropertyName("creationDate")]
        public string? CreationDate { get; init; }

        [JsonPropertyName("message")]
        public string? Message { get; init; }

        [JsonPropertyName("details")]
        public OperationDetails? Details { get; init; }

        [JsonPropertyName("additionalInfo")]
        public Dictionary<string, JsonElement>? AdditionalInfo { get; init; }

        public bool IsSuccess => Status == PaymentStatus.Success;
    }
}
