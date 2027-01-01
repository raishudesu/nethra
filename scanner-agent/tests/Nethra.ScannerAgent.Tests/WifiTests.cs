using System.Buffers.Binary;
using System.Text;
using Nethra.ScannerAgent;

namespace Nethra.ScannerAgent.Tests;

public sealed class WifiTests
{
    private static readonly byte[] Rsn2 = Rsn(2), Rsn3 = Rsn(8);

    [Theory]
    [InlineData(2412, "Ghz2", 1)]
    [InlineData(2437, "Ghz2", 6)]
    [InlineData(2472, "Ghz2", 13)]
    [InlineData(2484, "Ghz2", 14)]
    [InlineData(5180, "Ghz5", 36)]
    [InlineData(5500, "Ghz5", 100)]
    [InlineData(5825, "Ghz5", 165)]
    [InlineData(5935, "Ghz6", 2)]
    [InlineData(5955, "Ghz6", 1)]
    [InlineData(7115, "Ghz6", 233)]
    public void A_frequency_gives_the_band_and_channel(uint megahertz, string band, int channel) =>
        Assert.Equal((band, channel), WifiData.GetChannel(megahertz));

    [Theory]
    [InlineData(0)]
    [InlineData(2413)]
    [InlineData(2477)]
    [InlineData(5181)]
    [InlineData(5900)]
    [InlineData(60480)]
    [InlineData(uint.MaxValue)]
    public void Other_frequencies_are_left_out(uint megahertz) => Assert.Null(WifiData.GetChannel(megahertz));

    [Fact]
    public void The_width_comes_from_the_newest_element()
    {
        byte[] ht20 = [61, 2, 36, 0], ht40 = [61, 2, 36, 1];
        byte[] vht80 = [192, 3, 1, 42, 0], vht160 = [192, 3, 1, 42, 50], vht40 = [192, 3, 0, 0, 0];
        // Parameters with the 6 GHz bit, color, rates, then channel, control, two centers and a rate.
        byte[] he80 = [255, 12, 36, 0, 0, 2, 0, 0, 0, 37, 2, 39, 0, 6];
        byte[] heWithExtras = [255, 16, 36, 0, 0xC0, 2, 0, 0, 0, 1, 1, 1, 1, 37, 3, 39, 0, 6];
        byte[] eht320 = [255, 9, 106, 1, 0, 0, 0, 0, 4, 0, 0];

        Assert.Equal(20, Width(ht20));
        Assert.Equal(40, Width(ht40));
        Assert.Equal(40, Width(ht40, vht40));
        Assert.Equal(80, Width(ht40, vht80));
        Assert.Equal(160, Width(ht40, vht160));
        Assert.Equal(80, Width(he80));
        Assert.Equal(160, Width(heWithExtras));
        Assert.Equal(320, Width(he80, eht320));
        Assert.Null(Width(Rsn2));

        static int? Width(params byte[][] elements) => WifiData.ReadElements([.. elements.SelectMany(e => e)], true).WidthMhz;
    }

    [Fact]
    public void The_security_comes_from_the_key_methods()
    {
        byte[] wpa = [221, 4, 0x00, 0x50, 0xF2, 0x01], other = [0, 1, 65];
        Assert.Equal("Wpa2", Security(Rsn2));
        Assert.Equal("Wpa3", Security(Rsn3));
        Assert.Equal("Wpa2Wpa3", Security(Rsn(2, 8)));
        Assert.Equal("Enterprise", Security(Rsn(1)));
        Assert.Equal("EnhancedOpen", Security(Rsn(18)));
        Assert.Equal("Unknown", Security(Rsn(99)));
        Assert.Equal("Wpa2", Security([.. wpa, .. Rsn2]));
        Assert.Equal("Wpa", Security(wpa));
        Assert.Equal("Wep", Security(other));
        Assert.Equal("Open", WifiData.ReadElements(other, false).Security);
        Assert.Equal("Unknown", Security([]));

        static string Security(byte[] elements) => WifiData.ReadElements(elements, true).Security;
    }

    [Fact]
    public void Damaged_data_never_throws()
    {
        var list = List(new Ap("Home", 1, -50, 5180, [61, 2, 36, 1, .. Rsn2, 255, 12, 36, 0, 0, 2, 0, 0, 0, 37, 2, 39, 0, 6]), new Ap("B", 2, -60, 2412, Rsn3));
        var random = new Random(1);
        for (var length = 0; length <= list.Length; length++)
            WifiData.ReadAccessPoints(list.AsSpan(0, length));
        for (var round = 0; round < 5000; round++)
        {
            var damaged = (byte[])list.Clone();
            for (var i = 0; i < 20; i++)
                damaged[random.Next(4, damaged.Length)] = (byte)random.Next(256);
            Assert.InRange(WifiData.ReadAccessPoints(damaged).Count, 0, 2);
            WifiData.ReadCurrent(damaged);
            WifiData.IsOff(damaged);
            WifiData.SelectAdapter(damaged);
        }

        // A count, offsets, sizes and name length that lie.
        BinaryPrimitives.WriteUInt32LittleEndian(list.AsSpan(4), uint.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(list.AsSpan(8), uint.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(list.AsSpan(8 + 352), uint.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(list.AsSpan(8 + 356), uint.MaxValue);
        var first = WifiData.ReadAccessPoints(list)[0];
        Assert.Equal((32, "Unknown"), (first.Ssid.Length, first.Security));
    }

    [Fact]
    public void Hidden_and_broken_names_are_handled()
    {
        Assert.Null(WifiData.GetName([]));
        Assert.Null(WifiData.GetName(new byte[8]));
        Assert.Equal("a\uFFFDb", WifiData.GetName([(byte)'a', 0xFF, (byte)'b', 0]));
        Assert.Equal("Café", WifiData.GetName(Encoding.UTF8.GetBytes("Café")));
    }

    [Fact]
    public async Task A_report_marks_the_own_network_and_has_no_bssid()
    {
        var wlan = new FakeWlan
        {
            Current = Current("Home", 1),
            List = List(new Ap("Neighbour", 9, -40, 2412, Rsn2), new Ap("Home", 1, -55, 5500, [61, 2, 100, 1, .. Rsn3]), new Ap("Home", 2, -70, 2437, Rsn3), new Ap("", 3, -80, 2462, Rsn2)),
        };
        var report = await Reader(wlan).ReadAsync("", CancellationToken.None);

        Assert.Equal("Ready", report.State);
        Assert.Equal(new WifiConnection("Home", -55, "Ghz5", 100, 40, 720.5, 600, 6, "Wpa3"), report.Connection);
        Assert.Equal(
        [
            new WifiNetwork("Home", -55, "Ghz5", 100, 40, "Wpa3", true, true),
            new WifiNetwork("Neighbour", -40, "Ghz2", 1, null, "Wpa2", false, false),
            new WifiNetwork("Home", -70, "Ghz2", 6, null, "Wpa3", false, true),
            new WifiNetwork(null, -80, "Ghz2", 11, null, "Wpa2", false, false),
        ], report.Nearby!);
        Assert.NotNull(report.ScannedAt);
        Assert.Equal(1, wlan.Disposed);
    }

    [Fact]
    public async Task A_second_read_keeps_the_list_and_does_not_scan_again()
    {
        var wlan = new FakeWlan { Current = Current("Home", 1), List = List(new Ap("Home", 1, -55, 5180, Rsn2), new Ap("B", 2, -60, 2412, Rsn2)) };
        var reader = Reader(wlan);
        await reader.ReadAsync("", CancellationToken.None);
        // Windows has forgotten the others by now, and the PC has moved.
        wlan.List = List(new Ap("Home", 1, -70, 5180, Rsn2));
        var second = await reader.ReadAsync("", CancellationToken.None);

        Assert.Equal(1, wlan.Scans);
        Assert.Equal(-70, second.Connection!.SignalDbm);
        Assert.Equal(2, second.Nearby!.Count);
    }

    [Fact]
    public async Task A_measurement_of_the_line_is_not_disturbed()
    {
        using var line = new SemaphoreSlim(1, 1);
        await line.WaitAsync(CancellationToken.None);
        var wlan = new FakeWlan { Current = Current("Home", 1), List = List(new Ap("Home", 1, -55, 5180, Rsn2)) };
        var reading = new WifiReader(() => wlan, line) { ScanTime = TimeSpan.Zero }.ReadAsync("", CancellationToken.None);
        await Task.Delay(100, CancellationToken.None);
        Assert.Equal(0, wlan.Scans);
        line.Release();
        await reading;
        Assert.Equal((1, 1), (wlan.Scans, line.CurrentCount));
    }

    [Theory]
    [InlineData("adapters")]
    [InlineData("scan")]
    [InlineData("current")]
    [InlineData("list")]
    public async Task A_refusal_by_Windows_is_not_an_empty_list(string refused)
    {
        var wlan = new FakeWlan { Refused = refused };
        Assert.Equal(new WifiReport("Refused"), await Reader(wlan).ReadAsync("", CancellationToken.None));
        Assert.Equal(1, wlan.Disposed);
    }

    [Fact]
    public async Task Missing_off_and_disconnected_adapters_have_their_own_answer()
    {
        var token = CancellationToken.None;
        Assert.Equal("NoAdapter", (await Reader(new FakeWlan { Adapters = new byte[8] }).ReadAsync("", token)).State);
        Assert.Equal("NoAdapter", (await Reader(new FakeWlan { AdaptersError = WifiReader.ServiceNotActive }).ReadAsync("", token)).State);
        Assert.Equal("NoAdapter", (await new WifiReader(() => throw new DllNotFoundException(), new SemaphoreSlim(1)).ReadAsync("", token)).State);

        var off = new FakeWlan { Radio = Radio((1, 2), (2, 1)) };
        Assert.Equal("Off", (await Reader(off).ReadAsync("", token)).State);
        Assert.Equal(0, off.Scans);

        var idle = await Reader(new FakeWlan { Radio = Radio((1, 2), (1, 1)) }).ReadAsync("", token);
        Assert.Equal("Ready", idle.State);
        Assert.Null(idle.Connection);
        Assert.Empty(idle.Nearby!);
    }

    [Fact]
    public void The_connected_adapter_is_preferred()
    {
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        Assert.Equal(second, WifiData.SelectAdapter(AdapterList((first, 4), (second, 1))));
        Assert.Equal(first, WifiData.SelectAdapter(AdapterList((first, 4), (second, 5))));
        Assert.Null(WifiData.SelectAdapter([]));
    }

    private static WifiReader Reader(IWlan wlan) => new(() => wlan, new SemaphoreSlim(1, 1)) { ScanTime = TimeSpan.Zero };

    private static byte[] Rsn(params byte[] methods) =>
        [48, (byte)(14 + 4 * methods.Length), 1, 0, 0, 0x0F, 0xAC, 4, 1, 0, 0, 0x0F, 0xAC, 4, (byte)methods.Length, 0, .. methods.SelectMany(m => (byte[])[0, 0x0F, 0xAC, m]), 0, 0];

    private static byte[] AdapterList(params (Guid Id, int State)[] adapters)
    {
        var data = new byte[8 + adapters.Length * 532];
        for (var i = 0; i < adapters.Length; i++)
        {
            adapters[i].Id.TryWriteBytes(data.AsSpan(8 + i * 532));
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8 + i * 532 + 528), adapters[i].State);
        }
        return data;
    }

    private static byte[] Radio(params (int Software, int Hardware)[] radios)
    {
        var data = new byte[772];
        data[0] = (byte)radios.Length;
        for (var i = 0; i < radios.Length; i++)
            (data[4 + i * 12 + 4], data[4 + i * 12 + 8]) = ((byte)radios[i].Software, (byte)radios[i].Hardware);
        return data;
    }

    private static byte[] Current(string name, byte bssid)
    {
        var data = new byte[604];
        WriteSsid(data.AsSpan(520), name);
        data[565] = bssid;
        data[568] = 10;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(580), 720_500);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(584), 600_000);
        data[588] = 1;
        data[596] = 9;
        return data;
    }

    private sealed record Ap(string Name, byte Bssid, int Signal, uint Megahertz, byte[] Elements);

    private static byte[] List(params Ap[] points)
    {
        var size = 8 + points.Length * 360;
        var data = new byte[size + points.Sum(p => p.Elements.Length)];
        BinaryPrimitives.WriteInt32LittleEndian(data, data.Length);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), points.Length);
        for (var i = 0; i < points.Length; i++)
        {
            var (start, point) = (8 + i * 360, points[i]);
            var entry = data.AsSpan(start, 360);
            WriteSsid(entry, point.Name);
            entry[45] = point.Bssid;
            BinaryPrimitives.WriteInt32LittleEndian(entry[56..], point.Signal);
            entry[88] = 0x10;
            BinaryPrimitives.WriteUInt32LittleEndian(entry[92..], point.Megahertz * 1000);
            BinaryPrimitives.WriteInt32LittleEndian(entry[352..], size - start);
            BinaryPrimitives.WriteInt32LittleEndian(entry[356..], point.Elements.Length);
            point.Elements.CopyTo(data, size);
            size += point.Elements.Length;
        }
        return data;
    }

    private static void WriteSsid(Span<byte> target, string name) => target[0] = (byte)Encoding.UTF8.GetBytes(name, target[4..]);

    private sealed class FakeWlan : IWlan
    {
        public byte[] Adapters { get; init; } = AdapterList((Guid.NewGuid(), 1));
        public uint AdaptersError { get; init; }
        public byte[] Radio { get; init; } = Radio((1, 1));
        public byte[]? Current { get; init; }
        public byte[] List { get; set; } = WifiTests.List();
        public string? Refused { get; init; }
        public int Scans { get; private set; }
        public int Disposed { get; private set; }

        public uint GetAdapters(out byte[] data) => Answer("adapters", Adapters, out data, AdaptersError);

        public uint Query(Guid adapter, int property, out byte[] data) => property == WifiReader.RadioState
            ? Answer("radio", Radio, out data)
            : Answer("current", Current ?? [], out data, Current is null ? WifiReader.InvalidState : 0);

        public uint GetAccessPoints(Guid adapter, out byte[] data) => Answer("list", List, out data);

        public uint Scan(Guid adapter)
        {
            Scans++;
            return Answer("scan", [], out _);
        }

        public void Dispose() => Disposed++;

        private uint Answer(string call, byte[] answer, out byte[] data, uint error = 0)
        {
            error = Refused == call ? WifiReader.AccessDenied : error;
            data = error == 0 ? answer : [];
            return error;
        }
    }
}
