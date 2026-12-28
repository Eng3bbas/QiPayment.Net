using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using QiPaymentSdk.Models;

namespace QiPaymentSdk.Tests;

public class ServiceTests
{
    private const string PaymentJson = """
        {"requestId":"r1","paymentId":"p1","status":"CREATED","canceled":false,"amount":1000.0,
         "currency":"IQD","creationDate":"2024-08-04T15:34:33Z",
         "formUrl":"https://uat-sandbox-3ds-api.qi.iq/api/v1/payment/p1","additionalInfo":{"k":"v"}}
        """;

    [Fact]
    public async Task CreatePayment_sends_basic_auth_terminal_and_omits_nulls()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, PaymentJson);
        var service = TestHelpers.CreateService(handler);

        var payment = await service.CreatePaymentAsync(new CreatePayment.Request
        {
            Amount = 1000m,
            Currency = "IQD",
            FinishPaymentUrl = "https://m/finish",
            NotificationUrl = "https://m/notify"
        });

        var req = handler.Requests.Single();
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.Equal("https://uat-sandbox-3ds-api.qi.iq/api/v1/payment", req.Uri);
        Assert.Equal("237984", req.Headers["X-Terminal-Id"]);
        Assert.Equal("Basic dXNlcjpwYXNz", req.Headers["Authorization"]);
        Assert.False(req.Headers.ContainsKey("X-Signature"));

        using var body = JsonDocument.Parse(req.Body!);
        Assert.True(Guid.TryParse(body.RootElement.GetProperty("requestId").GetString(), out _));
        Assert.False(body.RootElement.TryGetProperty("locale", out _));
        Assert.False(body.RootElement.TryGetProperty("paymentData", out _));

        Assert.Equal("p1", payment.PaymentId);
        Assert.Equal(PaymentStatus.Created, payment.Status);
        Assert.Equal("https://uat-sandbox-3ds-api.qi.iq/api/v1/payment/p1", payment.FormUrl);
    }

    [Fact]
    public async Task Signature_mode_adds_valid_X_Signature()
    {
        using var merchantKey = RSA.Create(2048);
        var handler = new FakeHandler(HttpStatusCode.OK, """{"refundId":"rf1","status":"SUCCESS","amount":10}""");
        var service = TestHelpers.CreateService(handler, o => o with { PrivateKey = Convert.ToBase64String(merchantKey.ExportPkcs8PrivateKey()) });

        var refund = await service.RefundPaymentAsync(new RefundPayment.Request { PaymentId = "p1", RequestId = "r9", Amount = 10m });

        var req = handler.Requests.Single();
        Assert.Equal("https://uat-sandbox-3ds-api.qi.iq/api/v1/payment/p1/refund", req.Uri);
        Assert.True(QiSignature.Verify("237984|r9|10.000|p1", req.Headers["X-Signature"], merchantKey));
        Assert.True(refund.IsSuccess);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Blank_private_key_is_ignored(string? privateKey)
    {
        var handler = new FakeHandler(HttpStatusCode.OK, """{"refundId":"rf1","status":"SUCCESS","amount":10}""");
        var service = TestHelpers.CreateService(handler, o => o with { PrivateKey = privateKey });

        await service.RefundPaymentAsync(new RefundPayment.Request { PaymentId = "p1", Amount = 10m });

        var req = handler.Requests.Single();
        Assert.False(req.Headers.ContainsKey("X-Signature"));
        Assert.Equal("Basic dXNlcjpwYXNz", req.Headers["Authorization"]);
    }

    [Fact]
    public async Task Status_cancel_and_block_hit_documented_paths()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, PaymentJson);
        var service = TestHelpers.CreateService(handler);

        await service.GetPaymentStatusAsync(new GetPaymentStatus.Request { PaymentId = "p1" });
        await service.GetPaymentStatusAsync(new GetPaymentStatus.Request { PaymentRequestId = "r1" });
        await service.CancelPaymentAsync(new CancelPayment.Request { PaymentId = "p1" });
        await service.CancelPaymentAsync(new CancelPayment.Request { PaymentRequestId = "r1" });
        await service.RefundPaymentAsync(new RefundPayment.Request { PaymentRequestId = "r1", Amount = 1m });
        var blocked = await service.BlockTokenAsync(new BlockToken.Request { Token = "tok/1" });
        Assert.Equal("tok/1", blocked.Token);

        Assert.Equal(
            [
                "GET /payment/p1/status",
                "GET /payment/status/by/request/r1",
                "POST /payment/p1/cancel",
                "POST /payment/cancel/by/request/r1",
                "POST /payment/refund/by/request/r1",
                "POST /token/tok%2F1/block"
            ],
            handler.Requests.Select(r => $"{r.Method} {r.Uri.Replace(QiPaymentEnvironments.SandboxUrl, "")}"));
    }

    [Fact]
    public async Task Error_response_becomes_QiPaymentException()
    {
        var handler = new FakeHandler(HttpStatusCode.BadRequest,
            """{"error":{"code":27,"description":"Authentication required: Incorrect credentials"}}""");
        var service = TestHelpers.CreateService(handler);

        var ex = await Assert.ThrowsAsync<QiPaymentException>(() => service.GetPaymentStatusAsync(new GetPaymentStatus.Request { PaymentId = "p1" }));
        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
        Assert.Equal(27, ex.Code);
        Assert.Equal(QiErrorCode.BadCredentials, ex.ErrorCode);
    }

    [Fact]
    public void ParseWebhook_reads_token_and_details()
    {
        var service = TestHelpers.CreateService(new FakeHandler());
        var payment = service.ParseWebhook("""
            {"paymentId":"p1","status":"SUCCESS","amount":3000,"currency":"IQD",
             "details":{"rrn":"505700009817","maskedPan":"521372******8582","paymentSystem":"MASTER_CARD"},
             "paymentToken":{"token":"t1","type":"AUTH","validTo":"2032-01-31","blocked":false}}
            """);

        Assert.True(payment.IsSuccess);
        Assert.Equal("MASTER_CARD", payment.Details!.PaymentSystem);
        Assert.Equal(TokenType.Auth, payment.PaymentToken!.Type);
    }
}

public class CreatePaymentUrlTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Null_or_empty_urls_are_not_sent(string? url)
    {
        var handler = new FakeHandler(System.Net.HttpStatusCode.OK, """{"paymentId":"p1"}""");
        var service = TestHelpers.CreateService(handler);

        await service.CreatePaymentAsync(new CreatePayment.Request
        {
            Amount = 1m, Currency = "IQD", FinishPaymentUrl = url, NotificationUrl = url
        });

        var body = handler.Requests.Single().Body!;
        Assert.DoesNotContain("finishPaymentUrl", body);
        Assert.DoesNotContain("notificationUrl", body);
    }

    [Fact]
    public async Task Urls_are_sent_when_set()
    {
        var handler = new FakeHandler(System.Net.HttpStatusCode.OK, """{"paymentId":"p1"}""");
        var service = TestHelpers.CreateService(handler);

        await service.CreatePaymentAsync(new CreatePayment.Request
        {
            Amount = 1m, Currency = "IQD", FinishPaymentUrl = "https://m/f", NotificationUrl = "https://m/n"
        });

        var body = handler.Requests.Single().Body!;
        Assert.Contains("\"finishPaymentUrl\":\"https://m/f\"", body);
        Assert.Contains("\"notificationUrl\":\"https://m/n\"", body);
    }
}

public class PaymentTargetTests
{
    [Fact]
    public async Task Requires_exactly_one_id()
    {
        var service = TestHelpers.CreateService(new FakeHandler());

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.GetPaymentStatusAsync(new GetPaymentStatus.Request()));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.CancelPaymentAsync(new CancelPayment.Request { PaymentId = "p1", PaymentRequestId = "r1" }));
    }

    [Fact]
    public async Task Path_ids_are_not_sent_in_body()
    {
        var handler = new FakeHandler(System.Net.HttpStatusCode.OK, """{"status":"SUCCESS"}""");
        var service = TestHelpers.CreateService(handler);

        await service.RefundPaymentAsync(new RefundPayment.Request { PaymentId = "p1", Amount = 5m });
        await service.BlockTokenAsync(new BlockToken.Request { Token = "t1" });

        Assert.All(handler.Requests, r =>
        {
            Assert.DoesNotContain("paymentId", r.Body);
            Assert.DoesNotContain("token", r.Body, StringComparison.OrdinalIgnoreCase);
        });
    }
}
