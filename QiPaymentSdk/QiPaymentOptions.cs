namespace QiPaymentSdk;

public static class QiPaymentEnvironments
{
    /// <summary>QiCard UAT / sandbox host.</summary>
    public const string SandboxUrl = "https://uat-sandbox-3ds-api.qi.iq/api/v1";
}

public sealed record QiPaymentOptions
{
    /// <summary>API base URL including <c>/api/v1</c>, e.g. <see cref="QiPaymentEnvironments.SandboxUrl"/>.</summary>
    public string BaseUrl { get; init; } = QiPaymentEnvironments.SandboxUrl;

    /// <summary>Merchant Terminal ID, sent as <c>X-Terminal-Id</c> on every request.</summary>
    public required string TerminalId { get; init; }

    /// <summary>Basic Auth username. When Username and Password are set, an <c>Authorization: Basic</c> header is sent.</summary>
    public string? Username { get; init; }

    /// <summary>Basic Auth password.</summary>
    public string? Password { get; init; }

    /// <summary>
    /// Merchant RSA-2048 private key for signature-based auth. When set, an <c>X-Signature</c> header is sent.
    /// Base64-encoded DER key (PKCS#8 or PKCS#1), e.g. <c>base64 -i rsakey.der</c>. PEM is not accepted.
    /// </summary>
    public string? PrivateKey { get; init; }

    /// <summary>
    /// The Payment Gateway's RSA public key, used to verify webhook <c>X-Signature</c> headers.
    /// Base64-encoded DER key (SubjectPublicKeyInfo or PKCS#1). PEM is not accepted.
    /// </summary>
    public string? GatewayPublicKey { get; init; }

    /// <summary>
    /// Currency used to format amounts in refund/cancel signature strings (those operations don't carry a currency).
    /// Defaults to IQD (3 decimals).
    /// </summary>
    public string DefaultCurrency { get; init; } = "IQD";

    /// <summary>HTTP timeout for gateway calls. Defaults to 30 seconds.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);
}
