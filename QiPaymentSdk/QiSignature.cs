using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace QiPaymentSdk;

/// <summary>
/// Builds the pipe-delimited strings the gateway signs, and signs/verifies them with RSA-SHA256 (PKCS#1 v1.5).
/// Missing values are written as <c>-</c>; parameter order is fixed per operation.
/// </summary>
public static class QiSignature
{
    private const string Missing = "-";

    // createPayment: terminalId|requestId|amount|currency|withoutAuthenticate|recurrent|paymentToken
    public static string ForCreatePayment(string terminalId, Models.CreatePayment.Request r) =>
        Join(terminalId, r.RequestId, FormatAmount(r.Amount, r.Currency), r.Currency,
            FormatBool(r.WithoutAuthenticate), FormatBool(r.Recurrent), r.PaymentData?.PaymentToken);

    // getPaymentStatus / getPaymentStatusByRequest: terminalId|requestId|paymentId (or paymentRequestId)
    public static string ForStatus(string terminalId, string requestId, string paymentOrRequestId) =>
        Join(terminalId, requestId, paymentOrRequestId);

    // refund / cancel (+ by-request): terminalId|requestId|amount|paymentId (or paymentRequestId)
    public static string ForAmountOperation(
        string terminalId, string requestId, decimal? amount, string? currency, string paymentOrRequestId) =>
        Join(terminalId, requestId, FormatAmount(amount, currency), paymentOrRequestId);

    /// <summary>
    /// Webhook verification string: paymentId|amount|currency|creationDate|status, mirroring the gateway's
    /// reference implementation (amount is the JSON number followed by ".000"; empty/zero values become "-").
    /// </summary>
    public static string ForWebhook(string rawJsonBody)
    {
        using var doc = JsonDocument.Parse(rawJsonBody);
        var root = doc.RootElement;

        string Str(string name) =>
            root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s
                ? s
                : Missing;

        var amount = Missing;
        if (root.TryGetProperty("amount", out var a) && a.ValueKind == JsonValueKind.Number)
        {
            var d = a.GetDouble();
            // JS: amount ? amount.toString() + '.000' : '-'
            if (d != 0) amount = d.ToString("R", CultureInfo.InvariantCulture) + ".000";
        }

        return string.Join('|', Str("paymentId"), amount, Str("currency"), Str("creationDate"), Str("status"));
    }

    /// <summary>Amount with the currency's minor-unit digits (IQD = 3), e.g. 10 → "10.000".</summary>
    public static string FormatAmount(decimal? amount, string? currency) =>
        amount is { } v
            ? v.ToString("F" + CurrencyDecimals(currency), CultureInfo.InvariantCulture)
            : Missing;

    public static int CurrencyDecimals(string? currency) => currency?.ToUpperInvariant() switch
    {
        "IQD" or "KWD" or "BHD" or "JOD" or "OMR" or "TND" or "LYD" => 3,
        "JPY" or "KRW" or "VND" or "CLP" or "ISK" or "UGX" or "XAF" or "XOF" => 0,
        _ => 2
    };

    public static string Sign(string data, RSA privateKey) =>
        Convert.ToBase64String(privateKey.SignData(
            Encoding.UTF8.GetBytes(data), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));

    public static bool Verify(string data, string base64Signature, RSA publicKey)
    {
        byte[] sig;
        try { sig = Convert.FromBase64String(base64Signature.Trim()); }
        catch (FormatException) { return false; }

        return publicKey.VerifyData(
            Encoding.UTF8.GetBytes(data), sig, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    }

    private static string FormatBool(bool? b) => b is null ? Missing : (b.Value ? "true" : "false");

    private static string Join(params string?[] parts) =>
        string.Join('|', parts.Select(p => string.IsNullOrEmpty(p) ? Missing : p));
}
