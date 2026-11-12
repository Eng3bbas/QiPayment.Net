using System.Text.Json.Serialization;

namespace QiPaymentSdk.Models;

/// <summary>Optional body of a cancel call.</summary>
public sealed record CancelPaymentRequest
{
    /// <summary>Unique per request (UUID v4). Generated automatically when null.</summary>
    [JsonPropertyName("requestId")]
    public string? RequestId { get; init; }

    /// <summary>Optional. Not in the documented body, but part of the cancel signature string.</summary>
    [JsonPropertyName("amount")]
    public decimal? Amount { get; init; }
}
