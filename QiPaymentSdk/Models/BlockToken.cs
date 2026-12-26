using System.Text.Json.Serialization;

namespace QiPaymentSdk.Models;

/// <summary>POST /token/{token}/block. Permanently stops a saved card token from being charged.</summary>
public static class BlockToken
{
    public sealed record Request
    {
        /// <summary>The token to block: the value you send as <c>PaymentData.PaymentToken</c>. Sent in the URL, not the body.</summary>
        public required string Token { get; init; }

        /// <summary>Unique per request (UUID v4). Generated automatically when null.</summary>
        public string? RequestId { get; init; }
    }

    internal sealed record Body([property: JsonPropertyName("requestId")] string RequestId);

    /// <summary>The gateway documents no success body; reaching this means the token was blocked.</summary>
    public sealed record Response
    {
        /// <summary>The token that was blocked.</summary>
        public required string Token { get; init; }
    }
}
