using System.Text.Json.Serialization;

namespace QiPaymentSdk.Models;

/// <summary>Body of a refund call. Full or partial; total refunds cannot exceed the payment amount.</summary>
public sealed record RefundPaymentRequest
{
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
