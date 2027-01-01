using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;

namespace Nethra.ScannerAgent;

/// <summary>One DNS record. Target is set for PTR and SRV, Address for A, and Text for TXT.</summary>
internal sealed record DnsRecord(string Name, int Type, string? Target = null, IPAddress? Address = null, IReadOnlyDictionary<string, string>? Text = null);

/// <summary>The small part of the DNS message format that mDNS discovery and the DNS tool need. Packets are hostile input, so parsing never throws.</summary>
internal static class DnsMessage
{
    public const int A = 1, Ns = 2, Cname = 5, Ptr = 12, Mx = 15, Txt = 16, Aaaa = 28, Srv = 33;

    private const int HeaderLength = 12;
    private const int MaxNameLength = 255;
    private const int MaxLabelLength = 63;
    private const int MaxRecords = 200;
    private const int MaxTextEntries = 100;
    private const int MaxTextBytes = 800;

    /// <summary>Returns a query with one question, or null when the name cannot be written as a DNS name. The top bit of the class asks for a unicast answer.</summary>
    public static byte[]? Query(int type, IEnumerable<string> labels, bool unicastAnswer)
    {
        var message = new List<byte> { 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (var label in labels)
        {
            var bytes = Encoding.UTF8.GetBytes(label);
            if (bytes.Length is 0 or > MaxLabelLength)
                return null;
            message.Add((byte)bytes.Length);
            message.AddRange(bytes);
        }
        message.Add(0);
        if (message.Count - HeaderLength > MaxNameLength)
            return null;
        message.AddRange([0, (byte)type, (byte)(unicastAnswer ? 0x80 : 0), 1]);
        return [.. message];
    }

    /// <summary>Returns the records of a response up to the first malformed one, and nothing for a query.</summary>
    public static IReadOnlyList<DnsRecord> Parse(ReadOnlySpan<byte> packet)
    {
        var records = new List<DnsRecord>();
        if (packet.Length < HeaderLength || (packet[2] & 0x80) == 0)
            return records;

        var offset = HeaderLength;
        for (var questions = UInt16(packet, 4); questions > 0; questions--)
        {
            if (!TryReadName(packet, ref offset, out _))
                return records;
            offset += 4;
        }

        var count = Math.Min(UInt16(packet, 6) + UInt16(packet, 8) + UInt16(packet, 10), MaxRecords);
        for (; count > 0; count--)
        {
            if (!TryReadName(packet, ref offset, out var name) || offset + 10 > packet.Length)
                break;
            int type = UInt16(packet, offset), length = UInt16(packet, offset + 8), start = offset + 10;
            // In mDNS the top bit of the class is a flag. A lifetime of zero announces that the record is gone.
            var isUsable = (UInt16(packet, offset + 2) & 0x7FFF) == 1 && BinaryPrimitives.ReadUInt32BigEndian(packet[(offset + 4)..]) != 0;
            offset = start + length;
            if (offset > packet.Length)
                break;
            if (isUsable && ReadRecord(packet, name, type, start, length) is { } record)
                records.Add(record);
        }
        return records;
    }

    /// <summary>Returns the answers of one type as text, as far as the response can be read. The text is untrusted.</summary>
    public static IReadOnlyList<string> Values(ReadOnlySpan<byte> packet, int type, int max)
    {
        var values = new List<string>();
        if (packet.Length < HeaderLength)
            return values;

        var offset = HeaderLength;
        for (var questions = UInt16(packet, 4); questions > 0; questions--)
        {
            if (!TryReadName(packet, ref offset, out _))
                return values;
            offset += 4;
        }

        for (var count = UInt16(packet, 6); count > 0 && values.Count < max; count--)
        {
            if (!TryReadName(packet, ref offset, out _) || offset + 10 > packet.Length)
                break;
            int recordType = UInt16(packet, offset), length = UInt16(packet, offset + 8), start = offset + 10;
            offset = start + length;
            if (offset > packet.Length)
                break;
            if (recordType == type && ReadValue(packet, type, start, length) is { } value)
                values.Add(value);
        }
        return values;
    }

    private static string? ReadValue(ReadOnlySpan<byte> packet, int type, int start, int length)
    {
        switch (type)
        {
            case A when length == 4:
            case Aaaa when length == 16:
                return new IPAddress(packet.Slice(start, length)).ToString();
            case Cname or Ns when length > 0:
                return TryReadName(packet, ref start, out var target) ? target : null;
            case Mx when length > 2:
                var preference = UInt16(packet, start);
                start += 2;
                return TryReadName(packet, ref start, out var host) ? $"{preference} {host}" : null;
            case Txt:
                // One value can come in several parts of up to 255 bytes.
                var data = packet.Slice(start, length);
                var text = new List<byte>();
                while (!data.IsEmpty && data[0] < data.Length && text.Count < MaxTextBytes)
                {
                    text.AddRange(data.Slice(1, data[0]));
                    data = data[(1 + data[0])..];
                }
                return Encoding.UTF8.GetString([.. text]);
            default:
                return null;
        }
    }

    private static DnsRecord? ReadRecord(ReadOnlySpan<byte> packet, string name, int type, int start, int length)
    {
        switch (type)
        {
            case A when length == 4:
                return new DnsRecord(name, type, Address: new IPAddress(packet.Slice(start, 4)));
            case Ptr when length > 0:
                return TryReadName(packet, ref start, out var target) ? new DnsRecord(name, type, target) : null;
            case Srv when length > 6:
                start += 6;
                return TryReadName(packet, ref start, out var host) ? new DnsRecord(name, type, host) : null;
            case Txt:
                return new DnsRecord(name, type, Text: ReadText(packet.Slice(start, length)));
            default:
                return null;
        }
    }

    private static Dictionary<string, string> ReadText(ReadOnlySpan<byte> data)
    {
        var text = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var entries = 0; entries < MaxTextEntries && !data.IsEmpty && data[0] < data.Length; entries++)
        {
            var entry = Encoding.UTF8.GetString(data.Slice(1, data[0]));
            data = data[(1 + data[0])..];
            var separator = entry.IndexOf('=');
            if (separator > 0)
                text.TryAdd(entry[..separator], entry[(separator + 1)..]);
        }
        return text;
    }

    private static bool TryReadName(ReadOnlySpan<byte> packet, ref int offset, [NotNullWhen(true)] out string? name)
    {
        name = null;
        var labels = new StringBuilder();
        int position = offset, partStart = offset, nameLength = 1;
        int? afterPointer = null;
        while (position < packet.Length)
        {
            int length = packet[position];
            if (length == 0)
            {
                offset = afterPointer ?? position + 1;
                name = labels.ToString();
                return true;
            }

            if (length >= 0xC0)
            {
                if (position + 1 >= packet.Length)
                    return false;
                var target = (length & 0x3F) << 8 | packet[position + 1];
                // Every pointer must lead further back than the part it ends, so a loop is impossible.
                if (target >= partStart)
                    return false;
                afterPointer ??= position + 2;
                position = partStart = target;
                continue;
            }

            nameLength += length + 1;
            if (length > MaxLabelLength || nameLength > MaxNameLength || position + 1 + length > packet.Length)
                return false;
            if (labels.Length > 0)
                labels.Append('.');
            labels.Append(Encoding.UTF8.GetString(packet.Slice(position + 1, length)));
            position += length + 1;
        }
        return false;
    }

    private static int UInt16(ReadOnlySpan<byte> packet, int offset) => BinaryPrimitives.ReadUInt16BigEndian(packet[offset..]);
}
