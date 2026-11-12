using System.Text.Json;
using System.Text.Json.Serialization;

namespace QiPaymentSdk.Models;

/// <summary>Result of a refund call.</summary>
public sealed record RefundPaymentResponse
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
