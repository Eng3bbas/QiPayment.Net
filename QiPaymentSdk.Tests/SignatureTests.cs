using System.Security.Cryptography;
using System.Text;
using QiPaymentSdk.Models;

namespace QiPaymentSdk.Tests;

public class SignatureTests
{
    [Fact]
    public void CreatePayment_string_follows_documented_order()
    {
        var request = new CreatePayment.Request
        {
            RequestId = "6b3d1423-644e-4ec7-92dd-b837e62294e4",
            Amount = 10,
            Currency = "IQD",
            WithoutAuthenticate = true,
            FinishPaymentUrl = "https://m/finish",
            NotificationUrl = "https://m/notify"
        };

        Assert.Equal(
            "012345|6b3d1423-644e-4ec7-92dd-b837e62294e4|10.000|IQD|true|-|-",
            QiSignature.ForCreatePayment("012345", request));
    }

    [Fact]
    public void CreatePayment_string_includes_recurrent_and_token()
    {
        var request = new CreatePayment.Request
        {
            RequestId = "r1",
            Amount = 1000.5m,
            Currency = "IQD",
            Recurrent = true,
            PaymentData = PaymentData.FromToken("tok-1"),
            FinishPaymentUrl = "https://m/finish",
            NotificationUrl = "https://m/notify"
        };

        Assert.Equal("T|r1|1000.500|IQD|-|true|tok-1", QiSignature.ForCreatePayment("T", request));
    }

    [Fact]
    public void Refund_and_status_strings()
    {
        Assert.Equal("T|r1|52000.150|pay-1", QiSignature.ForAmountOperation("T", "r1", 52000.15m, "IQD", "pay-1"));
        Assert.Equal("T|r1|-|pay-1", QiSignature.ForAmountOperation("T", "r1", null, "IQD", "pay-1"));
        Assert.Equal("T|r1|pay-1", QiSignature.ForStatus("T", "r1", "pay-1"));
    }

    [Fact]
    public void Webhook_string_matches_documented_example()
    {
        const string body = """
            {"requestId":"20250113-212519-073","paymentId":"b91e8d70-1ab7-4275-85a2-61f7dbb31410",
             "status":"SUCCESS","amount":10000,"currency":"IQD","creationDate":"2025-01-13T21:25:19"}
            """;

        Assert.Equal(
            "b91e8d70-1ab7-4275-85a2-61f7dbb31410|10000.000|IQD|2025-01-13T21:25:19|SUCCESS",
            QiSignature.ForWebhook(body));
    }

    [Fact]
    public void Webhook_verification_round_trip()
    {
        using var gatewayKey = RSA.Create(2048);
        var publicDer = Convert.ToBase64String(gatewayKey.ExportSubjectPublicKeyInfo());
        var service = TestHelpers.CreateService(new FakeHandler(), o => o with { GatewayPublicKey = publicDer });

        const string body = """{"paymentId":"p1","status":"SUCCESS","amount":3000,"currency":"IQD","creationDate":"2025-02-26T17:13:51"}""";
        var signature = QiSignature.Sign("p1|3000.000|IQD|2025-02-26T17:13:51|SUCCESS", gatewayKey);

        Assert.True(service.VerifyWebhookSignature(body, signature));
        Assert.False(service.VerifyWebhookSignature(body.Replace("3000", "9000"), signature));
        Assert.False(service.VerifyWebhookSignature(body, "not-base64!"));
        Assert.False(service.VerifyWebhookSignature("[]", signature));
        Assert.False(service.VerifyWebhookSignature("not json", signature));
    }

    [Fact]
    public void Rejects_raw_pem_text()
    {
        using var rsa = RSA.Create(2048);
        var ex = Assert.Throws<FormatException>(() => RsaKeyLoader.LoadPrivate(rsa.ExportPkcs8PrivateKeyPem()));
        Assert.Contains("base64", ex.Message);
    }

    [Fact]
    public void Rejects_base64_encoded_pem()
    {
        using var rsa = RSA.Create(2048);
        var base64Pem = Convert.ToBase64String(Encoding.UTF8.GetBytes(rsa.ExportPkcs8PrivateKeyPem()));
        var base64PubPem = Convert.ToBase64String(Encoding.UTF8.GetBytes(rsa.ExportSubjectPublicKeyInfoPem()));

        Assert.Throws<CryptographicException>(() => RsaKeyLoader.LoadPrivate(base64Pem));
        Assert.Throws<CryptographicException>(() => RsaKeyLoader.LoadPublic(base64PubPem));
    }

    [Fact]
    public void Loads_keys_from_base64_der()
    {
        using var rsa = RSA.Create(2048);
        string[] privateForms =
        [
            Convert.ToBase64String(rsa.ExportRSAPrivateKey()),   // openssl rsa -outform der (PKCS#1)
            Convert.ToBase64String(rsa.ExportPkcs8PrivateKey())  // PKCS#8
        ];
        string[] publicForms =
        [
            Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo()), // openssl rsa -pubout -outform der
            Convert.ToBase64String(rsa.ExportRSAPublicKey())          // PKCS#1
        ];

        foreach (var priv in privateForms)
        {
            using var signer = RsaKeyLoader.LoadPrivate(priv);
            var sig = QiSignature.Sign("data", signer);
            foreach (var pub in publicForms)
            {
                using var verifier = RsaKeyLoader.LoadPublic(pub);
                Assert.True(QiSignature.Verify("data", sig, verifier));
            }
        }
    }
}
