using System.Diagnostics;
using System.Net;

namespace Nethra.ScannerAgent;

public sealed record SpeedResult(double DownloadMbps, double UploadMbps, double LatencyMs);

/// <summary>Measures the internet connection against the public speed test servers of Cloudflare. Runs when a user asks for it, or on the schedule that the user turned on.</summary>
public static class SpeedTest
{
    private const string Server = "https://speed.cloudflare.com/";
    private const int Connections = 4;
    private const int RequestBytes = 25_000_000;
    private const int LatencySamples = 7;

    /// <param name="warmUp">Time at the start of each direction that is not counted, because TCP is still getting up to speed.</param>
    public static async Task<SpeedResult> RunAsync(HttpMessageHandler handler, TimeSpan warmUp, TimeSpan measure, CancellationToken cancellationToken)
    {
        using var http = new HttpClient(handler) { BaseAddress = new Uri(Server), Timeout = TimeSpan.FromSeconds(30) };
        try
        {
            var latency = await MeasureLatencyAsync(http, cancellationToken);
            var download = await MeasureAsync((count, token) => DownloadAsync(http, count, token), warmUp, measure, cancellationToken);
            var upload = await MeasureAsync((count, token) => UploadAsync(http, count, token), warmUp, measure, cancellationToken);
            return new SpeedResult(download, upload, latency);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // Another type, because the worker reads an HttpRequestException as an answer of the Nethra API.
            throw new InvalidOperationException(
                ex is HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests }
                    ? "The speed test server refused, because there were too many tests. Try again later."
                    : $"The speed test server could not be used. {ex.Message}", ex);
        }
    }

    private static async Task<double> MeasureLatencyAsync(HttpClient http, CancellationToken cancellationToken)
    {
        var samples = new List<double>();
        for (var i = 0; i <= LatencySamples; i++)
        {
            var start = Stopwatch.GetTimestamp();
            using var response = await http.GetAsync("__down?bytes=0", cancellationToken);
            response.EnsureSuccessStatusCode();
            // The first request also opens the connection.
            if (i > 0)
                samples.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }

        samples.Sort();
        return samples[LatencySamples / 2];
    }

    /// <summary>Repeats a transfer on several connections and returns the megabits per second after the warm-up.</summary>
    private static async Task<double> MeasureAsync(
        Func<Action<int>, CancellationToken, Task> transfer, TimeSpan warmUp, TimeSpan measure, CancellationToken cancellationToken)
    {
        long bytes = 0;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var transfers = Enumerable.Range(0, Connections).Select(_ => RepeatAsync()).ToArray();
        // Ends early only when a transfer fails.
        var failure = Task.WhenAny(transfers);

        await Task.WhenAny(Task.Delay(warmUp, stop.Token), failure);
        var (startBytes, start) = (Interlocked.Read(ref bytes), Stopwatch.GetTimestamp());
        await Task.WhenAny(Task.Delay(measure, stop.Token), failure);
        var (endBytes, elapsed) = (Interlocked.Read(ref bytes), Stopwatch.GetElapsedTime(start));

        await stop.CancelAsync();
        await Task.WhenAll(transfers);
        cancellationToken.ThrowIfCancellationRequested();
        return (endBytes - startBytes) * 8 / 1_000_000d / elapsed.TotalSeconds;

        async Task RepeatAsync()
        {
            try
            {
                while (true)
                    await transfer(count => Interlocked.Add(ref bytes, count), stop.Token);
            }
            catch (Exception) when (stop.IsCancellationRequested)
            {
                // The time is up. An aborted upload can also end as an HttpRequestException.
            }
        }
    }

    private static async Task DownloadAsync(HttpClient http, Action<int> count, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync($"__down?bytes={RequestBytes}", HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[81920];
        while (await body.ReadAsync(buffer, cancellationToken) is > 0 and var read)
            count(read);
    }

    private static async Task UploadAsync(HttpClient http, Action<int> count, CancellationToken cancellationToken)
    {
        using var content = new CountedContent(count);
        using var response = await http.PostAsync("__up", content, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    /// <summary>A body of zeros that reports each part when the connection has taken it.</summary>
    private sealed class CountedContent(Action<int> count) : HttpContent
    {
        private static readonly byte[] Part = new byte[50_000];

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
        {
            for (var sent = 0; sent < RequestBytes; sent += Part.Length)
            {
                await stream.WriteAsync(Part, cancellationToken);
                count(Part.Length);
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = RequestBytes;
            return true;
        }
    }
}
