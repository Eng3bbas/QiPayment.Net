using System.Net;

namespace QiPaymentSdk;

/// <summary>Numeric error codes returned by the Payment Gateway in <c>error.code</c>.</summary>
public enum QiErrorCode
{
    OrderAlreadyExists = 1,
    OrderNotFound = 2,
    OrderAlreadyCancelled = 3,
    NoCompatibleServicesFound = 4,
    CanNotProcessRequest = 5,
    RequisitesNotFound = 6,
    RequisitesAlreadyExists = 7,
    CanNotCreateNewRequisites = 8,
    TerminalNotFound = 9,
    PaymentAlreadyExists = 10,
    MaxNumberOfPaymentsForOrderExceeded = 11,
    PaymentNotFound = 12,
    UnknownStrategy = 13,
    ProcessingImpossible = 14,
    CanNotCancelPayment = 15,
    CanNotConfirmPayment = 16,
    CanNotFinishAuthentication = 17,
    RefundsNotAllowed = 18,
    PaymentParamsNotFound = 19,
    RefundError = 20,
    ValidationError = 21,
    IncorrectPaymentState = 22,
    InternalSystemError = 23,
    ExternalSystemError = 24,
    InvalidPaymentFormDomain = 26,
    BadCredentials = 27,
    LimitViolation = 28,
    TransferNotFound = 29,
    IncorrectTransferState = 30,
    TokenNotFound = 31,
    TokenProcessNotAllowed = 32,
    CanNotCancelTransfer = 33,
    TransferAlreadyExists = 34,
    InvalidTokenType = 35
}

/// <summary>Thrown when the gateway returns a non-success HTTP status.</summary>
public sealed class QiPaymentException : Exception
{
    public QiPaymentException(HttpStatusCode statusCode, int? code, string? description, string? rawBody)
        : base(BuildMessage(statusCode, code, description))
    {
        StatusCode = statusCode;
        Code = code;
        Description = description;
        RawBody = rawBody;
    }

    public HttpStatusCode StatusCode { get; }

    /// <summary>Raw numeric <c>error.code</c>, if the gateway returned one.</summary>
    public int? Code { get; }

    /// <summary><see cref="Code"/> as a known enum value, or null when absent or not documented.</summary>
    public QiErrorCode? ErrorCode =>
        Code is { } c && Enum.IsDefined(typeof(QiErrorCode), c) ? (QiErrorCode)c : null;

    public string? Description { get; }

    public string? RawBody { get; }

    private static string BuildMessage(HttpStatusCode status, int? code, string? description) =>
        code is null
            ? $"Qi gateway request failed with HTTP {(int)status}."
            : $"Qi gateway error {code}: {description} (HTTP {(int)status}).";
}
