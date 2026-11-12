using System.Net;
using System.Text;

namespace QiPaymentSdk.Tests;

internal static class TestHelpers
{
    public static QiPaymentService CreateService(
        FakeHandler handler, Func<QiPaymentOptions, QiPaymentOptions>? configure = null)
    {
        var options = new QiPaymentOptions { TerminalId = "237984", Username = "user", Password = "pass" };
        return new QiPaymentService(new FakeFactory(handler), configure?.Invoke(options) ?? options);
    }
}

internal sealed record CapturedRequest(HttpMethod Method, string Uri, Dictionary<string, string> Headers, string? Body);

internal sealed class FakeHandler(HttpStatusCode status = HttpStatusCode.OK, string body = "{}") : HttpMessageHandler
{
    public List<CapturedRequest> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Requests.Add(new CapturedRequest(
            request.Method,
            request.RequestUri!.GetLeftPart(UriPartial.Path),
            request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value)),
            request.Content is null ? null : await request.Content.ReadAsStringAsync(ct)));

        return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}

internal sealed class FakeFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
}
