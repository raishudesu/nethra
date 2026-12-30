using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace Nethra.ScannerAgent;

/// <summary>The parts of an SSDP answer that are used.</summary>
internal sealed record SsdpAnswer(IReadOnlyList<string> DeviceTypes, string? Location);

/// <summary>The parts of a UPnP device description that are used.</summary>
internal sealed record UpnpDescription(string? FriendlyName, string? ModelName, string? Manufacturer, string? DeviceType);

internal static partial class SsdpDiscovery
{
    internal const int MaxDescriptionLength = 256 * 1024;

    private const int Rounds = 4;
    private const int RoundsWithQuestion = 2;
    private const int MaxDeviceTypes = 50;
    private const int MaxLocationsPerDevice = 3;
    private const int DownloadConcurrency = 16;
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan AllDownloadsTimeout = TimeSpan.FromSeconds(6);
    public static readonly IPEndPoint Group = new(IPAddress.Parse("239.255.255.250"), 1900);
    private static readonly byte[] Search = Encoding.ASCII.GetBytes(
        "M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: ssdp:all\r\n\r\n");

    // Devices choose these URLs, so nothing may lead the request to another host or give it any credentials.
    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        UseCookies = false,
        MaxResponseHeadersLength = 16,
        PooledConnectionLifetime = TimeSpan.Zero,
    })
    { Timeout = DownloadTimeout };

    public static async Task<IReadOnlyDictionary<IPAddress, Advertised?>> RunAsync(LocalNetwork network, IPEndPoint group, CancellationToken cancellationToken)
    {
        var types = new Dictionary<IPAddress, HashSet<string>>();
        var locations = new HashSet<(IPAddress Source, Uri Location)>();
        await MulticastProbe.RunAsync(network, group, Rounds, round => round < RoundsWithQuestion ? [Search] : [], (source, packet) =>
        {
            if (Parse(packet.Span) is not { } answer)
                return;
            if (!types.TryGetValue(source, out var known))
                types[source] = known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            known.UnionWith(answer.DeviceTypes.Take(MaxDeviceTypes - known.Count));
            if (AllowedLocation(answer.Location, source, network) is { } location && locations.Count(l => l.Source.Equals(source)) < MaxLocationsPerDevice)
                locations.Add((source, location));
        }, cancellationToken);

        var descriptions = new ConcurrentDictionary<(IPAddress, Uri), UpnpDescription>();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(AllDownloadsTimeout);
        try
        {
            await Parallel.ForEachAsync(locations, new ParallelOptions { MaxDegreeOfParallelism = DownloadConcurrency, CancellationToken = limit.Token }, async (location, token) =>
            {
                if (await DownloadAsync(location.Location, token) is { } description)
                    descriptions[location] = description;
            });
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The devices that did answer in time still count.
        }

        return types.ToDictionary(pair => pair.Key, pair =>
        {
            var own = locations.Where(l => l.Source.Equals(pair.Key)).Select(l => descriptions.GetValueOrDefault(l)).OfType<UpnpDescription>().ToArray();
            return Advertised.Create(own.Select(d => d.FriendlyName), own.Select(d => d.ModelName), own.Select(d => d.Manufacturer),
                pair.Value.Concat(own.Select(d => d.DeviceType).OfType<string>().Where(t => DeviceType().IsMatch(t))));
        });
    }

    /// <summary>Returns null for anything that is not a successful answer to a search.</summary>
    internal static SsdpAnswer? Parse(ReadOnlySpan<byte> packet)
    {
        var lines = Encoding.UTF8.GetString(packet).Split('\n');
        if (!StatusLine().IsMatch(lines[0]))
            return null;

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Skip(1))
        {
            var separator = line.IndexOf(':');
            if (separator > 0)
                headers.TryAdd(line[..separator].Trim(), line[(separator + 1)..].Trim());
        }

        // A USN is "uuid:...", or that followed by "::" and the type.
        var types = new[] { headers.GetValueOrDefault("ST"), headers.GetValueOrDefault("USN")?.Split("::")[^1] };
        return new SsdpAnswer([.. types.OfType<string>().Where(t => DeviceType().IsMatch(t)).Distinct(StringComparer.OrdinalIgnoreCase)], headers.GetValueOrDefault("LOCATION"));
    }

    /// <summary>
    /// Returns the URL only when it is plain http to the device that sent it. This PC is left out, so that a forged answer cannot reach its own services.
    /// </summary>
    internal static Uri? AllowedLocation(string? location, IPAddress responder, LocalNetwork network) =>
        Uri.TryCreate(location, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttp
        && uri.UserInfo.Length == 0
        && uri.Host == responder.ToString()
        && network.Subnet.Contains(responder)
        && !responder.Equals(network.Address)
            ? uri
            : null;

    /// <summary>Returns null when the description cannot be had. Only a cancelled <paramref name="cancellationToken"/> throws.</summary>
    internal static async Task<UpnpDescription?> DownloadAsync(Uri location, CancellationToken cancellationToken)
    {
        // The timeout of HttpClient stops at the headers here, so the body needs its own.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(DownloadTimeout);
        try
        {
            using var response = await Http.GetAsync(location, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (response.StatusCode != HttpStatusCode.OK)
                return null;

            await using var body = await response.Content.ReadAsStreamAsync(limit.Token);
            var buffer = new byte[MaxDescriptionLength + 1];
            var length = await body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, limit.Token);
            return length > MaxDescriptionLength ? null : ParseDescription(buffer.AsSpan(0, length).ToArray());
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>Reads the first value of each property, which is the one of the root device. Returns null for XML that is malformed or has a DTD.</summary>
    internal static UpnpDescription? ParseDescription(byte[] xml)
    {
        var values = new Dictionary<string, string>();
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            string? element = null;
            while (reader.Read())
            {
                if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA && element is "friendlyName" or "modelName" or "manufacturer" or "deviceType")
                    values.TryAdd(element, reader.Value.Trim());
                element = reader.NodeType == XmlNodeType.Element ? reader.LocalName : null;
            }
        }
        catch (XmlException)
        {
            return null;
        }
        return new UpnpDescription(
            values.GetValueOrDefault("friendlyName"), values.GetValueOrDefault("modelName"), values.GetValueOrDefault("manufacturer"), values.GetValueOrDefault("deviceType"));
    }

    [GeneratedRegex(@"\AHTTP/1\.[01] 200\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StatusLine();

    [GeneratedRegex(@"\Aurn:[!-~]+:device:[!-~]+\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DeviceType();
}
