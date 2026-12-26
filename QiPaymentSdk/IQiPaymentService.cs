using QiPaymentSdk.Models;

namespace QiPaymentSdk;

public interface IQiPaymentService
{
    /// <summary>Create a payment (also used to tokenize a card or pay with a saved token).</summary>
    Task<CreatePayment.Response> CreatePaymentAsync(
        CreatePayment.Request request, CancellationToken cancellationToken = default);

    /// <summary>Get a payment by <c>PaymentId</c> or by the <c>PaymentRequestId</c> used to create it.</summary>
    Task<GetPaymentStatus.Response> GetPaymentStatusAsync(
        GetPaymentStatus.Request request, CancellationToken cancellationToken = default);

    /// <summary>Full or partial refund, by <c>PaymentId</c> or <c>PaymentRequestId</c>.</summary>
    Task<RefundPayment.Response> RefundPaymentAsync(
        RefundPayment.Request request, CancellationToken cancellationToken = default);

    /// <summary>Cancel a payment, by <c>PaymentId</c> or <c>PaymentRequestId</c>.</summary>
    Task<CancelPayment.Response> CancelPaymentAsync(
        CancelPayment.Request request, CancellationToken cancellationToken = default);

    /// <summary>Block a saved card token so it can no longer be charged.</summary>
    Task<BlockToken.Response> BlockTokenAsync(
        BlockToken.Request request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Verify a webhook's <c>X-Signature</c> header against the raw request body using
    /// <see cref="QiPaymentOptions.GatewayPublicKey"/>. Pass the body exactly as received.
    /// </summary>
    bool VerifyWebhookSignature(string rawBody, string signature);

    /// <summary>Deserialize a webhook body.</summary>
    PaymentNotification.Request ParseWebhook(string rawBody);
}
