using System.Net;

namespace WiReWrap.Tests;

/// <summary>Stands in for the net: every address gets the answer the test gives.</summary>
internal sealed class Fake(Func<string, byte[]> get) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken stop) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(get(r.RequestUri!.ToString())) });
}
