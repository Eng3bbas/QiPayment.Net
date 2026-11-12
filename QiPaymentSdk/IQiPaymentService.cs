using QiPaymentSdk.Models;

namespace QiPaymentSdk;

public interface IQiPaymentService
{
    /// <summary>Create a payment (also used to tokenize a card or pay with a saved token).</summary>
    Task<Payment> CreatePaymentAsync(CreatePaymentRequest request, CancellationToken cancellationToken = default);

    /// <summary>Get a payment by the gateway's <c>paymentId</c>.</summary>
    Task<Payment> GetPaymentStatusAsync(string paymentId, CancellationToken cancellationToken = default);

    /// <summary>Get a payment by the merchant <c>requestId</c> used when creating it.</summary>
    Task<Payment> GetPaymentStatusByRequestIdAsync(string paymentRequestId, CancellationToken cancellationToken = default);

    /// <summary>Full or partial refund by <c>paymentId</c>.</summary>
    Task<RefundPaymentResponse> RefundPaymentAsync(
        string paymentId, RefundPaymentRequest request, CancellationToken cancellationToken = default);

    /// <summary>Full or partial refund by the merchant <c>requestId</c> used when creating the payment.</summary>
    Task<RefundPaymentResponse> RefundPaymentByRequestIdAsync(
        string paymentRequestId, RefundPaymentRequest request, CancellationToken cancellationToken = default);

    /// <summary>Cancel a payment by <c>paymentId</c>.</summary>
    Task<Payment> CancelPaymentAsync(
        string paymentId, CancelPaymentRequest? request = null, CancellationToken cancellationToken = default);

    /// <summary>Cancel a payment by the merchant <c>requestId</c> used when creating it.</summary>
    Task<Payment> CancelPaymentByRequestIdAsync(
        string paymentRequestId, CancelPaymentRequest? request = null, CancellationToken cancellationToken = default);

    /// <summary>Block a saved card token so it can no longer be charged.</summary>
    Task BlockTokenAsync(string token, BlockTokenRequest? request = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Verify a webhook's <c>X-Signature</c> header against the raw request body using
    /// <see cref="QiPaymentOptions.GatewayPublicKey"/>. Pass the body exactly as received.
    /// </summary>
    bool VerifyWebhookSignature(string rawBody, string signature);

    /// <summary>Deserialize a webhook body into a <see cref="Payment"/>.</summary>
    Payment ParseWebhook(string rawBody);
}
