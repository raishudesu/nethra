using System.Net;

namespace Nethra.ScannerAgent.Tests;

public sealed class SpeedTestTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(200);

    [Fact]
    public async Task Measures_both_directions_and_the_latency()
    {
        var result = await SpeedTest.RunAsync(new FakeServer(), Short, Short, CancellationToken.None);

        Assert.True(result.DownloadMbps > 0);
        Assert.True(result.UploadMbps > 0);
        Assert.True(result.LatencyMs > 0);
    }

    [Theory]
    [InlineData("__down?bytes=0", HttpStatusCode.ServiceUnavailable, "could not be used")]
    [InlineData("__down?bytes=25000000", HttpStatusCode.TooManyRequests, "too many tests")]
    [InlineData("__up", HttpStatusCode.TooManyRequests, "too many tests")]
    public async Task A_refusal_is_an_error_and_not_a_low_speed(string path, HttpStatusCode status, string message)
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => SpeedTest.RunAsync(new FakeServer { Path = path, Status = status }, Short, Short, CancellationToken.None));
        Assert.Contains(message, error.Message);
    }

    [Fact]
    public async Task Can_be_cancelled()
    {
        using var cancel = new CancellationTokenSource(Short);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => SpeedTest.RunAsync(new FakeServer(), TimeSpan.FromMinutes(1), Short, cancel.Token));
    }

    private sealed class FakeServer : HttpMessageHandler
    {
        public string? Path { get; init; }
        public HttpStatusCode Status { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(5, cancellationToken);
            var path = request.RequestUri!.PathAndQuery.TrimStart('/');
            if (path == Path)
                return new HttpResponseMessage(Status);
            if (request.Content is not null)
                await request.Content.CopyToAsync(Stream.Null, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[path.EndsWith("=0") ? 0 : 100_000]) };
        }
    }
}
