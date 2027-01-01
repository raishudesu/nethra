using System.Net.NetworkInformation;

namespace Nethra.ScannerAgent;

/// <param name="State">Ready, Off, NoAdapter or Refused. Only Ready has the rest.</param>
/// <param name="Connection">Null when the adapter is not connected.</param>
/// <param name="CarriesNetwork">Whether Nethra reaches the home network over this adapter, and not over a cable for example.</param>
/// <param name="Nearby">Null when the adapter could not scan yet.</param>
public sealed record WifiReport(
    string State, WifiConnection? Connection = null, bool CarriesNetwork = false, DateTime? ScannedAt = null, IReadOnlyList<WifiNetwork>? Nearby = null);

/// <param name="Generation">The number in "Wi-Fi 6". Null for an older or unknown standard.</param>
public sealed record WifiConnection(
    string? Name, int? SignalDbm, string? Band, int? Channel, int? WidthMhz, double ReceiveMbps, double SendMbps, int? Generation, string Security);

/// <param name="IsOwn">It has the name of the network that this PC is connected to.</param>
public sealed record WifiNetwork(string? Name, int SignalDbm, string Band, int Channel, int? WidthMhz, string Security, bool IsConnected, bool IsOwn);

/// <summary>Reads the Wi-Fi adapter of this PC. One call at a time.</summary>
/// <param name="line">Whoever holds it measures the connection, which a scan would disturb.</param>
internal sealed class WifiReader(Func<IWlan> open, SemaphoreSlim line)
{
    internal const int MaxNearby = 100;
    internal const int RadioState = 4, CurrentConnection = 7;
    internal const uint AccessDenied = 5, InvalidState = 5023, ServiceNotActive = 1062;

    // A sample of the connection takes 5 seconds at most, a speed test longer. Together with the scan this stays under the limit of a tool.
    private static readonly TimeSpan LineTimeout = TimeSpan.FromSeconds(6);

    /// <summary>Windows forgets most networks after a scan, so the list is kept here and a scan is not needed for every read.</summary>
    private IReadOnlyList<AccessPoint>? _nearby;
    private DateTime _scannedAt;
    private long _lastScan;

    internal TimeSpan ScanInterval { get; init; } = TimeSpan.FromMinutes(1);
    // Microsoft asks drivers to finish within 4 seconds.
    internal TimeSpan ScanTime { get; init; } = TimeSpan.FromSeconds(5);

    public async Task<WifiReport> ReadAsync(string networkAdapterName, CancellationToken cancellationToken)
    {
        try
        {
            using var wlan = open();
            var error = wlan.GetAdapters(out var adapters);
            if (error == ServiceNotActive)
                return new WifiReport("NoAdapter");
            Check(error);
            if (WifiData.SelectAdapter(adapters) is not { } adapter)
                return new WifiReport("NoAdapter");
            if (wlan.Query(adapter, RadioState, out var radio) == 0 && WifiData.IsOff(radio))
                return new WifiReport("Off");

            await ScanAsync(wlan, adapter, cancellationToken);

            error = wlan.Query(adapter, CurrentConnection, out var data);
            if (error != InvalidState)
                Check(error);
            var current = WifiData.ReadCurrent(data);
            Check(wlan.GetAccessPoints(adapter, out var list));
            return Create(current, WifiData.ReadAccessPoints(list), _nearby, _nearby is null ? null : _scannedAt, GetName(adapter) == networkAdapterName);
        }
        catch (DllNotFoundException)
        {
            // Windows Server has no Wi-Fi support until it is added.
            return new WifiReport("NoAdapter");
        }
        catch (UnauthorizedAccessException)
        {
            _nearby = null;
            return new WifiReport("Refused");
        }
    }

    private async Task ScanAsync(IWlan wlan, Guid adapter, CancellationToken cancellationToken)
    {
        if (_nearby is not null && Environment.TickCount64 - _lastScan < ScanInterval.TotalMilliseconds)
            return;
        if (!await line.WaitAsync(LineTimeout, cancellationToken))
            return;
        try
        {
            // A driver that is busy scanning refuses a second scan. Its list is still new, so only a refusal by Windows matters.
            if (wlan.Scan(adapter) == AccessDenied)
                throw new UnauthorizedAccessException();
            await Task.Delay(ScanTime, cancellationToken);
            Check(wlan.GetAccessPoints(adapter, out var list));
            (_nearby, _scannedAt, _lastScan) = (WifiData.ReadAccessPoints(list), DateTime.UtcNow, Environment.TickCount64);
        }
        finally
        {
            line.Release();
        }
    }

    internal static WifiReport Create(
        CurrentAccessPoint? current, IReadOnlyList<AccessPoint> heardNow, IReadOnlyList<AccessPoint>? nearby, DateTime? scannedAt, bool carriesNetwork)
    {
        var own = heardNow.Concat(nearby ?? []).FirstOrDefault(point => point.Bssid == current?.Bssid);
        return new WifiReport("Ready",
            current is null ? null : new WifiConnection(WifiData.GetName(current.Ssid), own?.SignalDbm, own?.Band, own?.Channel, own?.WidthMhz,
                current.ReceiveMbps, current.SendMbps, current.Generation, current.Security),
            carriesNetwork, scannedAt,
            nearby is null ? null :
            [
                .. nearby
                    .OrderByDescending(point => point.Bssid == current?.Bssid).ThenByDescending(point => point.SignalDbm)
                    .Take(MaxNearby)
                    .Select(point => new WifiNetwork(WifiData.GetName(point.Ssid), point.SignalDbm, point.Band, point.Channel, point.WidthMhz, point.Security,
                        point.Bssid == current?.Bssid, current is not null && WifiData.GetName(point.Ssid) is not null && point.Ssid.AsSpan().SequenceEqual(current.Ssid))),
            ]);
    }

    private static void Check(uint error)
    {
        if (error == AccessDenied)
            throw new UnauthorizedAccessException();
        if (error != 0)
            throw new InvalidOperationException($"Windows could not read the Wi-Fi adapter (error {error}).");
    }

    private static string? GetName(Guid adapter) =>
        NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(candidate => Guid.TryParse(candidate.Id, out var id) && id == adapter)?.Name;
}
