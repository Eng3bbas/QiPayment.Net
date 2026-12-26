namespace QiPaymentSdk.Models;

/// <summary>GET /payment/{paymentId}/status or /payment/status/by/request/{paymentRequestId}.</summary>
public static class GetPaymentStatus
{
    public sealed record Request
    {
        /// <summary>Gateway payment ID. Set this or <see cref="PaymentRequestId"/>.</summary>
        public string? PaymentId { get; init; }

        /// <summary>The <c>requestId</c> used when the payment was created. Set this or <see cref="PaymentId"/>.</summary>
        public string? PaymentRequestId { get; init; }
    }

    public sealed record Response : PaymentDetails;
}
