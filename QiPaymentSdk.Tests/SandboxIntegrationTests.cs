using QiPaymentSdk.Models;

namespace QiPaymentSdk.Tests;

/// <summary>
/// Calls the real sandbox. Skipped unless QI_TERMINAL_ID, QI_USERNAME and QI_PASSWORD are set.
/// Run: dotnet test --filter "FullyQualifiedName~SandboxIntegrationTests"
/// </summary>
public class SandboxIntegrationTests
{
    private static QiPaymentService? CreateService()
    {
        var terminal = Environment.GetEnvironmentVariable("QI_TERMINAL_ID");
        var user = Environment.GetEnvironmentVariable("QI_USERNAME");
        var pass = Environment.GetEnvironmentVariable("QI_PASSWORD");
        if (string.IsNullOrEmpty(terminal) || string.IsNullOrEmpty(user) || string.IsNullOrEmpty(pass)) return null;

        var options = new QiPaymentOptions { TerminalId = terminal, Username = user, Password = pass };
        return new QiPaymentService(new RealFactory(), options);
    }

    [Fact]
    public async Task Create_then_get_status_then_cancel()
    {
        var service = CreateService();
        if (service is null) return; // not configured

        var created = await service.CreatePaymentAsync(new CreatePayment.Request
        {
            Amount = 1000m,
            Currency = "IQD",
            Locale = "en_US",
            FinishPaymentUrl = "https://example.com/finish",
            NotificationUrl = "https://example.com/webhook"
        });

        Assert.False(string.IsNullOrEmpty(created.PaymentId));
        Assert.False(string.IsNullOrEmpty(created.FormUrl));

        var status = await service.GetPaymentStatusAsync(new GetPaymentStatus.Request { PaymentId = created.PaymentId });
        Assert.Equal(created.PaymentId, status.PaymentId);

        var byRequest = await service.GetPaymentStatusAsync(new GetPaymentStatus.Request { PaymentRequestId = created.RequestId });
        Assert.Equal(created.PaymentId, byRequest.PaymentId);

        var canceled = await service.CancelPaymentAsync(new CancelPayment.Request { PaymentId = created.PaymentId });
        Assert.True(canceled.Canceled);
    }

    private sealed class RealFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }
}
