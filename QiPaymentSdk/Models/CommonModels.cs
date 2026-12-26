using System.Text.Json;
using System.Text.Json.Serialization;

namespace QiPaymentSdk.Models;

/// <summary>
/// The gateway's payment object. Base of <see cref="CreatePayment.Response"/>, <see cref="GetPaymentStatus.Response"/>,
/// <see cref="CancelPayment.Response"/> and <see cref="PaymentNotification.Request"/>.
/// </summary>
public abstract record PaymentDetails
{
    [JsonPropertyName("requestId")]
    public string? RequestId { get; init; }

    [JsonPropertyName("paymentId")]
    public string? PaymentId { get; init; }

    [JsonPropertyName("status")]
    public PaymentStatus? Status { get; init; }

    [JsonPropertyName("canceled")]
    public bool? Canceled { get; init; }

    [JsonPropertyName("amount")]
    public decimal? Amount { get; init; }

    [JsonPropertyName("confirmedAmount")]
    public decimal? ConfirmedAmount { get; init; }

    [JsonPropertyName("currency")]
    public string? Currency { get; init; }

    [JsonPropertyName("paymentType")]
    public PaymentType? PaymentType { get; init; }

    /// <summary>Kept as the raw string because webhook signature verification uses it verbatim.</summary>
    [JsonPropertyName("creationDate")]
    public string? CreationDate { get; init; }

    /// <summary>Hosted payment page link. Redirect the payer here for web flows.</summary>
    [JsonPropertyName("formUrl")]
    public string? FormUrl { get; init; }

    [JsonPropertyName("withoutAuthenticate")]
    public bool? WithoutAuthenticate { get; init; }

    [JsonPropertyName("cancels")]
    public IReadOnlyList<CancelOperation>? Cancels { get; init; }

    [JsonPropertyName("details")]
    public OperationDetails? Details { get; init; }

    /// <summary>Present when the payment was created with <c>needPaymentToken = true</c> and tokenization succeeded.</summary>
    [JsonPropertyName("paymentToken")]
    public PaymentToken? PaymentToken { get; init; }

    [JsonPropertyName("additionalInfo")]
    public Dictionary<string, JsonElement>? AdditionalInfo { get; init; }

    public bool IsSuccess => Status == PaymentStatus.Success;
}

public sealed record CancelOperation
{
    [JsonPropertyName("requestId")]
    public string? RequestId { get; init; }

    [JsonPropertyName("created")]
    public string? Created { get; init; }

    [JsonPropertyName("successfully")]
    public bool? Successfully { get; init; }

    [JsonPropertyName("amount")]
    public decimal? Amount { get; init; }
}

public sealed record OperationDetails
{
    [JsonPropertyName("resultCode")]
    public string? ResultCode { get; init; }

    [JsonPropertyName("resultDescription")]
    public string? ResultDescription { get; init; }

    [JsonPropertyName("rrn")]
    public string? Rrn { get; init; }

    [JsonPropertyName("externalRrn")]
    public string? ExternalRrn { get; init; }

    [JsonPropertyName("authId")]
    public string? AuthId { get; init; }

    [JsonPropertyName("authDate")]
    public string? AuthDate { get; init; }

    [JsonPropertyName("maskedPan")]
    public string? MaskedPan { get; init; }

    /// <summary>e.g. VISA, MASTER_CARD.</summary>
    [JsonPropertyName("paymentSystem")]
    public string? PaymentSystem { get; init; }

    [JsonPropertyName("customDetails")]
    public Dictionary<string, JsonElement>? CustomDetails { get; init; }
}

public sealed record PaymentToken
{
    /// <summary>Store this against your customer and send it as <c>paymentData.paymentToken</c> later.</summary>
    [JsonPropertyName("token")]
    public string? Token { get; init; }

    /// <summary>Issued type. May be less capable than the type requested.</summary>
    [JsonPropertyName("type")]
    public TokenType? Type { get; init; }

    [JsonPropertyName("validTo")]
    public string? ValidTo { get; init; }

    [JsonPropertyName("blocked")]
    public bool? Blocked { get; init; }
}

public sealed record CustomerInfo
{
    [JsonPropertyName("firstName")]
    public string? FirstName { get; init; }

    [JsonPropertyName("middleName")]
    public string? MiddleName { get; init; }

    [JsonPropertyName("lastName")]
    public string? LastName { get; init; }

    [JsonPropertyName("phone")]
    public string? Phone { get; init; }

    [JsonPropertyName("email")]
    public string? Email { get; init; }

    [JsonPropertyName("accountId")]
    public string? AccountId { get; init; }

    [JsonPropertyName("accountNumber")]
    public string? AccountNumber { get; init; }

    [JsonPropertyName("address")]
    public string? Address { get; init; }

    [JsonPropertyName("city")]
    public string? City { get; init; }
}

public sealed record PaymentData
{
    /// <summary>Payment method. Use <see cref="Models.PaymentType.PaymentToken"/> to charge a saved card.</summary>
    [JsonPropertyName("paymentType")]
    public required PaymentType PaymentType { get; init; }

    /// <summary>Saved token value (max 100 chars) when <see cref="PaymentType"/> is <see cref="Models.PaymentType.PaymentToken"/>.</summary>
    [JsonPropertyName("paymentToken")]
    public string? PaymentToken { get; init; }

    public static PaymentData FromToken(string token) =>
        new() { PaymentType = Models.PaymentType.PaymentToken, PaymentToken = token };
}

internal sealed record ErrorEnvelope
{
    [JsonPropertyName("error")]
    public ErrorBody? Error { get; init; }
}

internal sealed record ErrorBody
{
    [JsonPropertyName("code")]
    public int? Code { get; init; }

    [JsonPropertyName("description")]
    public string? Description { get; init; }
}
