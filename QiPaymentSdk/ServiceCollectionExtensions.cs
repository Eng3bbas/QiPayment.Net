using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace QiPaymentSdk;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers <see cref="IQiPaymentService"/> with the provided options.</summary>
    public static IServiceCollection AddQiPayment(this IServiceCollection services, QiPaymentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrEmpty(options.TerminalId);

        services.AddSingleton(options);
        services.AddHttpClient(QiPaymentService.HttpClientName, c => c.Timeout = options.Timeout);
        services.AddSingleton<IQiPaymentService, QiPaymentService>();
        return services;
    }

    /// <summary>Registers <see cref="IQiPaymentService"/> by binding a configuration section.</summary>
    /// <example>
    /// appsettings.json:
    /// <code>
    /// "QiPayment": {
    ///   "BaseUrl": "https://uat-sandbox-3ds-api.qi.iq/api/v1",
    ///   "TerminalId": "237984",
    ///   "Username": "...",
    ///   "Password": "...",
    ///   "GatewayPublicKey": "base64-encoded-pem"
    /// }
    /// </code>
    /// Usage: services.AddQiPayment(configuration.GetSection("QiPayment"));
    /// </example>
    public static IServiceCollection AddQiPayment(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.Get<QiPaymentOptions>()
            ?? throw new InvalidOperationException("QiPayment configuration section is missing or empty.");
        return services.AddQiPayment(options);
    }
}
