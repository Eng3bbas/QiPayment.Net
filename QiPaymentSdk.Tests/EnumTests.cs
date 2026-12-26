using System.Text.Json;
using QiPaymentSdk.Models;

namespace QiPaymentSdk.Tests;

public class EnumTests
{
    [Theory]
    [InlineData("CREATED", PaymentStatus.Created)]
    [InlineData("SUCCESS", PaymentStatus.Success)]
    [InlineData("FAILED", PaymentStatus.Failed)]
    [InlineData("AUTHENTICATION_FAILED", PaymentStatus.AuthenticationFailed)]
    [InlineData("PENDING", PaymentStatus.Unknown)]
    public void Reads_payment_status(string wire, PaymentStatus expected)
    {
        var payment = JsonSerializer.Deserialize<PaymentNotification.Request>($$"""{"status":"{{wire}}"}""")!;
        Assert.Equal(expected, payment.Status);
    }

    [Fact]
    public void Unknown_values_do_not_break_deserialization()
    {
        var payment = JsonSerializer.Deserialize<PaymentNotification.Request>("""
            {"status":"SOMETHING_NEW","paymentType":"SUPERQI","paymentToken":{"type":"FUTURE"}}
            """)!;

        Assert.Equal(PaymentStatus.Unknown, payment.Status);
        Assert.Equal(PaymentType.Unknown, payment.PaymentType);
        Assert.Equal(TokenType.Unknown, payment.PaymentToken!.Type);
        Assert.False(payment.IsSuccess);
    }

    [Fact]
    public void Missing_values_are_null()
    {
        var payment = JsonSerializer.Deserialize<PaymentNotification.Request>("{}")!;
        Assert.Null(payment.Status);
        Assert.Null(payment.PaymentType);
    }

    [Fact]
    public void Request_enums_are_written_as_gateway_strings()
    {
        var request = new CreatePayment.Request
        {
            Amount = 1m,
            Currency = "IQD",
            TokenType = TokenType.NonRecur,
            PaymentData = PaymentData.FromToken("t1"),
            FinishPaymentUrl = "f",
            NotificationUrl = "n"
        };

        var json = JsonSerializer.Serialize(request, QiPaymentService.JsonOptions);

        Assert.Contains("\"tokenType\":\"NON_RECUR\"", json);
        Assert.Contains("\"paymentType\":\"PAYMENT_TOKEN\"", json);
    }

    [Fact]
    public void Sending_Unknown_throws()
    {
        var request = new CreatePayment.Request
        {
            Currency = "IQD", TokenType = TokenType.Unknown, FinishPaymentUrl = "f", NotificationUrl = "n"
        };

        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(request, QiPaymentService.JsonOptions));
    }
}

public class CreatePaymentRequestTests
{
    [Fact]
    public void Urls_are_optional_and_omitted_when_null()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(
            new CreatePayment.Request { Amount = 1m, Currency = "IQD" }, QiPaymentService.JsonOptions);

        Assert.DoesNotContain("finishPaymentUrl", json);
        Assert.DoesNotContain("notificationUrl", json);
    }
}
