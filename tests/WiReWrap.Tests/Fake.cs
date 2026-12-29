using System.IO.Compression;
using System.Net;

namespace WiReWrap.Tests;

/// <summary>Stands in for the net: an address gets the answer the test gives, or is not found.</summary>
internal sealed class Fake(Func<string, byte[]?> get, HttpStatusCode refusal = HttpStatusCode.NotFound) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken stop) =>
        Task.FromResult(get(r.RequestUri!.ToString()) is { } answer ? new HttpResponseMessage { Content = new ByteArrayContent(answer) } : new HttpResponseMessage(refusal));

    /// <summary>A package in which every file has the same content.</summary>
    public static byte[] Zip(ReadOnlySpan<byte> content, params string[] names)
    {
        var package = new MemoryStream();
        using (var zip = new ZipArchive(package, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in names)
            {
                using var file = zip.CreateEntry(name).Open();
                file.Write(content);
            }
        }
        return package.ToArray();
    }
}
