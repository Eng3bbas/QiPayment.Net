using System.Security.Cryptography;

namespace QiPaymentSdk;

/// <summary>
/// Loads RSA keys from a base64 string of the DER key bytes
/// (PKCS#8 / PKCS#1 private, SubjectPublicKeyInfo / PKCS#1 public). PEM is not supported.
/// </summary>
internal static class RsaKeyLoader
{
    public static RSA LoadPrivate(string base64Key)
    {
        var der = DecodeBase64(base64Key, nameof(QiPaymentOptions.PrivateKey));
        return Import(nameof(QiPaymentOptions.PrivateKey),
            rsa => rsa.ImportPkcs8PrivateKey(der, out _),
            rsa => rsa.ImportRSAPrivateKey(der, out _));
    }

    public static RSA LoadPublic(string base64Key)
    {
        var der = DecodeBase64(base64Key, nameof(QiPaymentOptions.GatewayPublicKey));
        return Import(nameof(QiPaymentOptions.GatewayPublicKey),
            rsa => rsa.ImportSubjectPublicKeyInfo(der, out _),
            rsa => rsa.ImportRSAPublicKey(der, out _));
    }

    private static byte[] DecodeBase64(string base64Key, string name)
    {
        try
        {
            return Convert.FromBase64String(base64Key.Trim());
        }
        catch (FormatException ex)
        {
            throw new FormatException($"{name} must be a base64-encoded DER key.", ex);
        }
    }

    private static RSA Import(string name, params Action<RSA>[] importers)
    {
        foreach (var import in importers)
        {
            var rsa = RSA.Create();
            try
            {
                import(rsa);
                return rsa;
            }
            catch (CryptographicException)
            {
                rsa.Dispose();
            }
        }

        throw new CryptographicException($"{name} is valid base64 but not a DER-encoded RSA key.");
    }
}
