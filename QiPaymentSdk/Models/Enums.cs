using System.Text.Json.Serialization;

namespace QiPaymentSdk.Models;

/// <summary>Payment status returned by the gateway.</summary>
[JsonConverter(typeof(QiEnumConverter<PaymentStatus>))]
public enum PaymentStatus
{
    /// <summary>A value the gateway sent that this SDK version doesn't recognize.</summary>
    Unknown = 0,

    /// <summary>Created; the payer hasn't finished yet.</summary>
    [JsonStringEnumMemberName("CREATED")]
    Created,

    /// <summary>Paid.</summary>
    [JsonStringEnumMemberName("SUCCESS")]
    Success,

    /// <summary>Declined or failed.</summary>
    [JsonStringEnumMemberName("FAILED")]
    Failed,

    /// <summary>3-D Secure authentication failed.</summary>
    [JsonStringEnumMemberName("AUTHENTICATION_FAILED")]
    AuthenticationFailed
}

/// <summary>Card token types, in descending order of capability.</summary>
[JsonConverter(typeof(QiEnumConverter<TokenType>))]
public enum TokenType
{
    /// <summary>A value the gateway sent that this SDK version doesn't recognize.</summary>
    Unknown = 0,

    /// <summary>Authenticated token usable for any operation, including recurring payments.</summary>
    [JsonStringEnumMemberName("AUTH")]
    Auth,

    /// <summary>Authenticated token usable for anything except recurring payments.</summary>
    [JsonStringEnumMemberName("NON_RECUR")]
    NonRecur,

    /// <summary>Unauthenticated token; the payer must authenticate each payment.</summary>
    [JsonStringEnumMemberName("UNAUTH")]
    Unauth
}

/// <summary>Payment method.</summary>
[JsonConverter(typeof(QiEnumConverter<PaymentType>))]
public enum PaymentType
{
    /// <summary>A value the gateway sent that this SDK version doesn't recognize.</summary>
    Unknown = 0,

    /// <summary>Card payment.</summary>
    [JsonStringEnumMemberName("CARD")]
    Card,

    /// <summary>Payment with a previously saved card token.</summary>
    [JsonStringEnumMemberName("PAYMENT_TOKEN")]
    PaymentToken
}
