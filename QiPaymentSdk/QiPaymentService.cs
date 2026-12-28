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
        _privateKey = new(() => string.IsNullOrWhiteSpace(options.PrivateKey) ? null : RsaKeyLoader.LoadPrivate(options.PrivateKey));
        _gatewayPublicKey = new(() => string.IsNullOrWhiteSpace(options.GatewayPublicKey) ? null : RsaKeyLoader.LoadPublic(options.GatewayPublicKey));
    }

    public Task<CreatePayment.Response> CreatePaymentAsync(
        CreatePayment.Request request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        request = request with
        {
            RequestId = request.RequestId ?? NewRequestId(),
            FinishPaymentUrl = string.IsNullOrWhiteSpace(request.FinishPaymentUrl) ? null : request.FinishPaymentUrl,
            NotificationUrl = string.IsNullOrWhiteSpace(request.NotificationUrl) ? null : request.NotificationUrl
        };
        var toSign = QiSignature.ForCreatePayment(_options.TerminalId, request);
        return SendAsync<CreatePayment.Response>(HttpMethod.Post, CreatePayment.Endpoint, request, toSign, cancellationToken);
    }

    public Task<GetPaymentStatus.Response> GetPaymentStatusAsync(
        GetPaymentStatus.Request request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (endpoint, id) = Target(request.PaymentId, request.PaymentRequestId,
            "/payment/{0}/status", "/payment/status/by/request/{0}");

        string? toSign = null;
        if (_privateKey.Value is not null)
        {
            // GET has no body; the docs don't say where requestId goes for signed status calls.
            // It is sent as a query parameter here.
            var requestId = NewRequestId();
            toSign = QiSignature.ForStatus(_options.TerminalId, requestId, id);
            endpoint += $"?requestId={Uri.EscapeDataString(requestId)}";
        }

        return SendAsync<GetPaymentStatus.Response>(HttpMethod.Get, endpoint, body: null, toSign, cancellationToken);
    }

    public Task<RefundPayment.Response> RefundPaymentAsync(
        RefundPayment.Request request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (endpoint, id) = Target(request.PaymentId, request.PaymentRequestId,
            "/payment/{0}/refund", "/payment/refund/by/request/{0}");
        request = request with { RequestId = request.RequestId ?? NewRequestId() };
        var toSign = QiSignature.ForAmountOperation(
            _options.TerminalId, request.RequestId!, request.Amount, _options.DefaultCurrency, id);
        return SendAsync<RefundPayment.Response>(HttpMethod.Post, endpoint, request, toSign, cancellationToken);
    }

    public Task<CancelPayment.Response> CancelPaymentAsync(
        CancelPayment.Request request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (endpoint, id) = Target(request.PaymentId, request.PaymentRequestId,
            "/payment/{0}/cancel", "/payment/cancel/by/request/{0}");
        request = request with { RequestId = request.RequestId ?? NewRequestId() };
        var toSign = QiSignature.ForAmountOperation(
            _options.TerminalId, request.RequestId!, request.Amount, _options.DefaultCurrency, id);
        return SendAsync<CancelPayment.Response>(HttpMethod.Post, endpoint, request, toSign, cancellationToken);
    }

    public async Task<BlockToken.Response> BlockTokenAsync(
        BlockToken.Request request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var endpoint = $"/token/{Escape(request.Token)}/block";
        request = request with { RequestId = request.RequestId ?? NewRequestId() };
        // The block-token signature string is not documented; terminalId|requestId|token is assumed.
        var toSign = string.Join('|', _options.TerminalId, request.RequestId, request.Token);
        using var response = await SendRawAsync(
            HttpMethod.Post, endpoint, new BlockToken.Body(request.RequestId!), toSign, cancellationToken);
        return new BlockToken.Response { Token = request.Token };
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

    public PaymentNotification.Request ParseWebhook(string rawBody) =>
        JsonSerializer.Deserialize<PaymentNotification.Request>(rawBody, JsonOptions)
        ?? throw new JsonException("Webhook body is empty.");

    public void Dispose()
    {
        if (_privateKey.IsValueCreated) _privateKey.Value?.Dispose();
        if (_gatewayPublicKey.IsValueCreated) _gatewayPublicKey.Value?.Dispose();
    }

    /// <summary>Picks the by-paymentId or by-requestId path; exactly one ID must be set.</summary>
    private static (string Endpoint, string Id) Target(
        string? paymentId, string? paymentRequestId, string byPaymentId, string byRequestId)
    {
        var hasPayment = !string.IsNullOrWhiteSpace(paymentId);
        var hasRequest = !string.IsNullOrWhiteSpace(paymentRequestId);

        return (hasPayment, hasRequest) switch
        {
            (true, false) => (string.Format(byPaymentId, Escape(paymentId!)), paymentId!),
            (false, true) => (string.Format(byRequestId, Escape(paymentRequestId!)), paymentRequestId!),
            _ => throw new ArgumentException("Set exactly one of PaymentId or PaymentRequestId.")
        };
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
