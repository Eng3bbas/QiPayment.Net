using System.Text.Json.Serialization;

namespace QiPaymentSdk.Models;

/// <summary>Optional body of POST /token/{token}/block.</summary>
public sealed record BlockTokenRequest
{
    /// <summary>Unique per request (UUID v4). Generated automatically when null.</summary>
    [JsonPropertyName("requestId")]
    public string? RequestId { get; init; }
}
