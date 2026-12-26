namespace QiPaymentSdk.Models;

/// <summary>Webhook POSTed by the gateway to your <c>notificationUrl</c>.</summary>
public static class PaymentNotification
{
    /// <summary>The webhook body: the payment object with its new status.</summary>
    public sealed record Request : PaymentDetails;
}
