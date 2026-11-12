using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using QiPaymentSdk.Models;

namespace QiPaymentSdk;

public sealed class QiPaymentService : IQiPaymentService, IDisposable
{
    public const string HttpClientName = "QiPayment";

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly QiPaymentOptions _options;
    private readonly Lazy<RSA?> _privateKey;
    private readonly Lazy<RSA?> _gatewayPublicKey;

    public QiPaymentService(IHttpClientFactory httpClientFactory, QiPaymentOptions options)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _privateKey = new(() => options.PrivateKey is { Length: > 0 } k ? RsaKeyLoader.LoadPrivate(k) : null);
        _gatewayPublicKey = new(() => options.GatewayPublicKey is { Length: > 0 } k ? RsaKeyLoader.LoadPublic(k) : null);
    }

    public Task<Payment> CreatePaymentAsync(CreatePaymentRequest request, CancellationToken cancellationToken = default)
    {
        request = request with { RequestId = request.RequestId ?? NewRequestId() };
        var toSign = QiSignature.ForCreatePayment(_options.TerminalId, request);
        return SendAsync<Payment>(HttpMethod.Post, "/payment", request, toSign, cancellationToken);
    }

    public Task<Payment> GetPaymentStatusAsync(string paymentId, CancellationToken cancellationToken = default) =>
        GetStatusAsync($"/payment/{Escape(paymentId)}/status", paymentId, cancellationToken);

    public Task<Payment> GetPaymentStatusByRequestIdAsync(string paymentRequestId, CancellationToken cancellationToken = default) =>
        GetStatusAsync($"/payment/status/by/request/{Escape(paymentRequestId)}", paymentRequestId, cancellationToken);

    public Task<RefundPaymentResponse> RefundPaymentAsync(
        string paymentId, RefundPaymentRequest request, CancellationToken cancellationToken = default) =>
        RefundAsync($"/payment/{Escape(paymentId)}/refund", paymentId, request, cancellationToken);

    public Task<RefundPaymentResponse> RefundPaymentByRequestIdAsync(
        string paymentRequestId, RefundPaymentRequest request, CancellationToken cancellationToken = default) =>
        RefundAsync($"/payment/refund/by/request/{Escape(paymentRequestId)}", paymentRequestId, request, cancellationToken);

    public Task<Payment> CancelPaymentAsync(
        string paymentId, CancelPaymentRequest? request = null, CancellationToken cancellationToken = default) =>
        CancelAsync($"/payment/{Escape(paymentId)}/cancel", paymentId, request, cancellationToken);

    public Task<Payment> CancelPaymentByRequestIdAsync(
        string paymentRequestId, CancelPaymentRequest? request = null, CancellationToken cancellationToken = default) =>
        CancelAsync($"/payment/cancel/by/request/{Escape(paymentRequestId)}", paymentRequestId, request, cancellationToken);

    public async Task BlockTokenAsync(
        string token, BlockTokenRequest? request = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);
        request = (request ?? new BlockTokenRequest()) with { RequestId = request?.RequestId ?? NewRequestId() };
        // The block-token signature string is not documented; terminalId|requestId|token is assumed.
        var toSign = string.Join('|', _options.TerminalId, request.RequestId, token);
        using var response = await SendRawAsync(HttpMethod.Post, $"/token/{Escape(token)}/block", request, toSign, cancellationToken);
    }

    public bool VerifyWebhookSignature(string rawBody, string signature)
    {
        var key = _gatewayPublicKey.Value
            ?? throw new InvalidOperationException(
                $"{nameof(QiPaymentOptions.GatewayPublicKey)} must be configured to verify webhooks.");

        if (string.IsNullOrWhiteSpace(rawBody) || string.IsNullOrWhiteSpace(signature)) return false;

        string data;
        try { data = QiSignature.ForWebhook(rawBody); }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return false; }

        return QiSignature.Verify(data, signature, key);
    }

    public Payment ParseWebhook(string rawBody) =>
        JsonSerializer.Deserialize<Payment>(rawBody, JsonOptions)
        ?? throw new JsonException("Webhook body is empty.");

    public void Dispose()
    {
        if (_privateKey.IsValueCreated) _privateKey.Value?.Dispose();
        if (_gatewayPublicKey.IsValueCreated) _gatewayPublicKey.Value?.Dispose();
    }

    private Task<Payment> GetStatusAsync(string endpoint, string id, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        string? toSign = null;
        if (_privateKey.Value is not null)
        {
            // GET has no body; the docs don't say where requestId goes for signed status calls.
            // It is sent as a query parameter here.
            var requestId = NewRequestId();
            toSign = QiSignature.ForStatus(_options.TerminalId, requestId, id);
            endpoint += $"?requestId={Uri.EscapeDataString(requestId)}";
        }

        return SendAsync<Payment>(HttpMethod.Get, endpoint, body: null, toSign, ct);
    }

    private Task<RefundPaymentResponse> RefundAsync(
        string endpoint, string id, RefundPaymentRequest request, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(request);
        request = request with { RequestId = request.RequestId ?? NewRequestId() };
        var toSign = QiSignature.ForAmountOperation(
            _options.TerminalId, request.RequestId!, request.Amount, _options.DefaultCurrency, id);
        return SendAsync<RefundPaymentResponse>(HttpMethod.Post, endpoint, request, toSign, ct);
    }

    private Task<Payment> CancelAsync(string endpoint, string id, CancelPaymentRequest? request, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        request = (request ?? new CancelPaymentRequest()) with { RequestId = request?.RequestId ?? NewRequestId() };
        var toSign = QiSignature.ForAmountOperation(
            _options.TerminalId, request.RequestId!, request.Amount, _options.DefaultCurrency, id);
        return SendAsync<Payment>(HttpMethod.Post, endpoint, request, toSign, ct);
    }

    private async Task<T> SendAsync<T>(
        HttpMethod method, string endpoint, object? body, string? toSign, CancellationToken ct)
    {
        using var response = await SendRawAsync(method, endpoint, body, toSign, ct);
        return await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct)
               ?? throw new QiPaymentException(response.StatusCode, null, "Empty response body.", null);
    }

    private async Task<HttpResponseMessage> SendRawAsync(
        HttpMethod method, string endpoint, object? body, string? toSign, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, _options.BaseUrl.TrimEnd('/') + endpoint);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Add("X-Terminal-Id", _options.TerminalId);

        if (!string.IsNullOrEmpty(_options.Username) && _options.Password is not null)
        {
            var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_options.Username}:{_options.Password}"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        }

        if (toSign is not null && _privateKey.Value is { } key)
            request.Headers.Add("X-Signature", QiSignature.Sign(toSign, key));

        if (body is not null)
        {
            var json = JsonSerializer.Serialize(body, body.GetType(), JsonOptions);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        var client = _httpClientFactory.CreateClient(HttpClientName);
        var response = await client.SendAsync(request, ct);

        if (response.IsSuccessStatusCode) return response;

        using (response)
        {
            var raw = await response.Content.ReadAsStringAsync(ct);
            ErrorBody? error = null;
            try { error = JsonSerializer.Deserialize<ErrorEnvelope>(raw, JsonOptions)?.Error; }
            catch (JsonException) { /* non-JSON error body */ }

            throw new QiPaymentException(response.StatusCode, error?.Code, error?.Description, raw);
        }
    }

    private static string NewRequestId() => Guid.NewGuid().ToString();

    private static string Escape(string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        return Uri.EscapeDataString(value);
    }
}
