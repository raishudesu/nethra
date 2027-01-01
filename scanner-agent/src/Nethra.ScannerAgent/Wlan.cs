using System.Runtime.InteropServices;

namespace Nethra.ScannerAgent;

/// <summary>The few Wi-Fi calls of Windows that Nethra uses. None of them changes a setting or reads a password or profile.</summary>
/// <remarks>Each call returns the Windows error code, and the answer as a managed copy. The copy is empty after an error.</remarks>
internal interface IWlan : IDisposable
{
    uint GetAdapters(out byte[] data);
    uint Query(Guid adapter, int property, out byte[] data);
    uint GetAccessPoints(Guid adapter, out byte[] data);
    uint Scan(Guid adapter);
}

internal sealed class Wlan : IWlan
{
    private const int MaxListBytes = 16 * 1024 * 1024;
    private const int MaxAdapters = 64;
    private const int AnyBssType = 3;

    private readonly nint _handle;
    private readonly uint _openError;

    public Wlan() => _openError = WlanOpenHandle(2, 0, out _, out _handle);

    public void Dispose()
    {
        if (_openError == 0)
            _ = WlanCloseHandle(_handle, 0);
    }

    public uint GetAdapters(out byte[] data)
    {
        data = [];
        if (_openError != 0)
            return _openError;
        var error = WlanEnumInterfaces(_handle, 0, out var list);
        // The list has no size, only a number of items.
        return Copy(error, list, pointer => WifiData.AdapterListHeader + Math.Clamp(Marshal.ReadInt32(pointer), 0, MaxAdapters) * WifiData.AdapterSize, ref data);
    }

    public uint Query(Guid adapter, int property, out byte[] data)
    {
        data = [];
        var error = WlanQueryInterface(_handle, adapter, property, 0, out var size, out var value, 0);
        return Copy(error, value, _ => (int)Math.Min(size, MaxListBytes), ref data);
    }

    public uint GetAccessPoints(Guid adapter, out byte[] data)
    {
        data = [];
        var error = WlanGetNetworkBssList(_handle, adapter, 0, AnyBssType, 0, 0, out var list);
        return Copy(error, list, pointer => (int)Math.Min((uint)Marshal.ReadInt32(pointer), MaxListBytes), ref data);
    }

    public uint Scan(Guid adapter) => WlanScan(_handle, adapter, 0, 0, 0);

    private static uint Copy(uint error, nint source, Func<nint, int> getSize, ref byte[] data)
    {
        if (source == 0)
            return error;
        try
        {
            if (error == 0)
            {
                data = new byte[getSize(source)];
                Marshal.Copy(source, data, 0, data.Length);
            }
            return error;
        }
        finally
        {
            WlanFreeMemory(source);
        }
    }

    [DllImport("wlanapi.dll")]
    private static extern uint WlanOpenHandle(uint clientVersion, nint reserved, out uint negotiatedVersion, out nint handle);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanCloseHandle(nint handle, nint reserved);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanEnumInterfaces(nint handle, nint reserved, out nint list);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanQueryInterface(nint handle, in Guid adapter, int property, nint reserved, out uint size, out nint data, nint valueType);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanGetNetworkBssList(nint handle, in Guid adapter, nint ssid, int bssType, int securityEnabled, nint reserved, out nint list);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanScan(nint handle, in Guid adapter, nint ssid, nint informationElements, nint reserved);

    [DllImport("wlanapi.dll")]
    private static extern void WlanFreeMemory(nint memory);
}
