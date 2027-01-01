using System.Text;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Nethra.ScannerAgent;

/// <summary>One access point that the adapter heard. Stays in the agent, because the BSSIDs of neighbours can reveal where this PC is.</summary>
internal sealed record AccessPoint(byte[] Ssid, string Bssid, int SignalDbm, string Band, int Channel, int? WidthMhz, string Security);

internal sealed record CurrentAccessPoint(byte[] Ssid, string Bssid, int? Generation, double ReceiveMbps, double SendMbps, string Security);

/// <summary>
/// Reads the structures of wlanapi.h and the beacon data inside them. Beacons come from strangers, so every length is checked and
/// nothing throws.
/// </summary>
internal static class WifiData
{
    internal const int AdapterListHeader = 8, AdapterSize = 532;
    private const int Connected = 1;
    private const int RadioOff = 2;
    private const int ListHeader = 8, EntrySize = 360, CurrentSize = 604;
    private const int HtOperation = 61, VhtOperation = 192, Rsn = 48, Vendor = 221, Extension = 255, HeOperation = 36, EhtOperation = 106;

    /// <summary>The connected adapter, else the first one. Null when there is none.</summary>
    public static Guid? SelectAdapter(ReadOnlySpan<byte> list)
    {
        Guid? first = null;
        for (var start = AdapterListHeader; start + AdapterSize <= list.Length; start += AdapterSize)
        {
            var id = new Guid(list.Slice(start, 16));
            if (ReadInt32LittleEndian(list[(start + 528)..]) == Connected)
                return id;
            first ??= id;
        }
        return first;
    }

    /// <summary>Whether every radio is off, by a switch of Windows or of the PC.</summary>
    public static bool IsOff(ReadOnlySpan<byte> radio)
    {
        if (radio.Length < 4)
            return false;
        var count = Math.Min(ReadUInt32LittleEndian(radio), (radio.Length - 4) / 12);
        for (var i = 0; i < count; i++)
        {
            var state = radio.Slice(4 + i * 12, 12);
            if (ReadInt32LittleEndian(state[4..]) != RadioOff && ReadInt32LittleEndian(state[8..]) != RadioOff)
                return false;
        }
        return count > 0;
    }

    public static CurrentAccessPoint? ReadCurrent(ReadOnlySpan<byte> data) => data.Length < CurrentSize ? null : new CurrentAccessPoint(
        ReadSsid(data[520..]), Convert.ToHexString(data.Slice(560, 6)),
        ReadInt32LittleEndian(data[568..]) switch { 7 => 4, 8 => 5, 10 => 6, 11 => 7, _ => null },
        ReadUInt32LittleEndian(data[580..]) / 1000.0, ReadUInt32LittleEndian(data[584..]) / 1000.0,
        ReadInt32LittleEndian(data[588..]) == 0 ? "Open" : ReadInt32LittleEndian(data[596..]) switch
        {
            // With a cipher, plain "open" and "shared key" are both WEP.
            1 or 2 => "Wep",
            4 => "Wpa",
            7 => "Wpa2",
            9 => "Wpa3",
            10 => "EnhancedOpen",
            3 or 6 or 8 or 11 => "Enterprise",
            _ => "Unknown",
        });

    public static IReadOnlyList<AccessPoint> ReadAccessPoints(ReadOnlySpan<byte> list)
    {
        var result = new List<AccessPoint>();
        if (list.Length < ListHeader)
            return result;
        var count = Math.Min(ReadUInt32LittleEndian(list[4..]), (list.Length - ListHeader) / EntrySize);
        for (var i = 0; i < count; i++)
        {
            var start = ListHeader + i * EntrySize;
            var entry = list.Slice(start, EntrySize);
            if (GetChannel(ReadUInt32LittleEndian(entry[92..]) / 1000) is not var (band, channel))
                continue;
            // The beacon data lies behind all entries, at an offset from its own entry.
            long elementsStart = start + (long)ReadUInt32LittleEndian(entry[352..]), elementsSize = ReadUInt32LittleEndian(entry[356..]);
            var elements = elementsStart + elementsSize <= list.Length ? list.Slice((int)elementsStart, (int)elementsSize) : [];
            var (width, security) = ReadElements(elements, isPrivate: (ReadUInt16LittleEndian(entry[88..]) & 0x10) != 0);
            result.Add(new AccessPoint(ReadSsid(entry), Convert.ToHexString(entry.Slice(40, 6)),
                Math.Clamp(ReadInt32LittleEndian(entry[56..]), -120, 0), band, channel, width, security));
        }
        return result;
    }

    internal static (string Band, int Channel)? GetChannel(uint megahertz) => megahertz switch
    {
        2484 => ("Ghz2", 14),
        >= 2412 and <= 2472 when megahertz % 5 == 2 => ("Ghz2", (int)(megahertz - 2407) / 5),
        >= 5160 and <= 5885 when megahertz % 5 == 0 => ("Ghz5", (int)(megahertz - 5000) / 5),
        5935 => ("Ghz6", 2),
        >= 5955 and <= 7115 when megahertz % 5 == 0 => ("Ghz6", (int)(megahertz - 5950) / 5),
        _ => null,
    };

    /// <summary>Null for a hidden network, which sends no name or only zeros.</summary>
    public static string? GetName(byte[] ssid) => ssid.All(b => b == 0) ? null : Encoding.UTF8.GetString(ssid).Replace("\0", "");

    private static byte[] ReadSsid(ReadOnlySpan<byte> data) => data.Slice(4, (int)Math.Min(ReadUInt32LittleEndian(data), 32)).ToArray();

    /// <summary>The channel width that the access point announces, and its security.</summary>
    internal static (int? WidthMhz, string Security) ReadElements(ReadOnlySpan<byte> elements, bool isPrivate)
    {
        int? ht = null, vht = null, he = null, eht = null;
        string? rsn = null;
        var hasWpa = false;
        var isEmpty = elements.Length < 2;
        while (elements.Length >= 2 && elements.Length >= 2 + elements[1])
        {
            var id = elements[0];
            var data = elements.Slice(2, elements[1]);
            elements = elements[(2 + data.Length)..];
            switch (id)
            {
                case HtOperation when data.Length >= 2:
                    ht = (data[1] & 3) is 1 or 3 ? 40 : 20;
                    break;
                case VhtOperation when data.Length >= 3:
                    vht = data[0] switch { 1 => data[2] == 0 ? 80 : 160, 2 or 3 => 160, _ => null };
                    break;
                case Extension when data.Length >= 1 && data[0] == HeOperation:
                    he = ReadHeWidth(data[1..]);
                    break;
                case Extension when data.Length >= 7 && data[0] == EhtOperation && (data[1] & 1) != 0 && (data[6] & 7) <= 4:
                    eht = 20 << (data[6] & 7);
                    break;
                case Rsn:
                    rsn = ReadRsn(data);
                    break;
                case Vendor when data.StartsWith((ReadOnlySpan<byte>)[0x00, 0x50, 0xF2, 0x01]):
                    hasWpa = true;
                    break;
            }
        }
        return (eht ?? he ?? vht ?? ht, isEmpty ? "Unknown" : rsn ?? (hasWpa ? "Wpa" : isPrivate ? "Wep" : "Open"));
    }

    /// <summary>Only the part for 6 GHz has a width. Other bands keep using the older elements.</summary>
    private static int? ReadHeWidth(ReadOnlySpan<byte> data)
    {
        if (data.Length < 6 || (data[2] & 0x02) == 0)
            return null;
        var start = 6 + ((data[1] & 0x40) != 0 ? 3 : 0) + ((data[1] & 0x80) != 0 ? 1 : 0);
        return data.Length < start + 5 ? null : 20 << (data[start + 1] & 3);
    }

    private static string ReadRsn(ReadOnlySpan<byte> data)
    {
        // Version, group cipher, then the lists of ciphers and of key methods, each after its length.
        if (data.Length < 8)
            return "Unknown";
        var start = 8 + ReadUInt16LittleEndian(data[6..]) * 4;
        if (data.Length < start + 2)
            return "Unknown";
        var count = ReadUInt16LittleEndian(data[start..]);
        bool password = false, sae = false, enterprise = false, encryptedOpen = false;
        for (var i = 0; i < count && start + 6 + i * 4 <= data.Length; i++)
        {
            var method = data.Slice(start + 2 + i * 4, 4);
            if (!method.StartsWith((ReadOnlySpan<byte>)[0x00, 0x0F, 0xAC]))
                continue;
            password |= method[3] is 2 or 4 or 6 or 19 or 20;
            sae |= method[3] is 8 or 9 or 24 or 25;
            enterprise |= method[3] is 1 or 3 or 5 or 11 or 12 or 13;
            encryptedOpen |= method[3] is 18;
        }
        return sae ? password ? "Wpa2Wpa3" : "Wpa3" : password ? "Wpa2" : enterprise ? "Enterprise" : encryptedOpen ? "EnhancedOpen" : "Unknown";
    }
}
