using System.Net;
using System.Text.RegularExpressions;

namespace Nethra.ScannerAgent;

internal sealed record MdnsDevice(string? Hostname, Advertised? Advertised);

internal static class MdnsDiscovery
{
    private const int Rounds = 5;
    private const int TimesAsked = 3;
    private const int MaxQuestionsPerRound = 100;
    private const string AllServices = "_services._dns-sd._udp.local";
    public static readonly IPEndPoint Group = new(IPAddress.Parse("224.0.0.251"), 5353);

    // Asked directly as well, because some devices do not answer the question for all service types.
    private static readonly string[] CommonServices =
    [
        "_googlecast._tcp", "_airplay._tcp", "_raop._tcp", "_companion-link._tcp", "_device-info._tcp", "_hap._tcp", "_androidtvremote2._tcp",
        "_amzn-wplay._tcp", "_spotify-connect._tcp", "_ipp._tcp", "_ipps._tcp", "_printer._tcp", "_pdl-datastream._tcp", "_smb._tcp", "_workstation._tcp", "_http._tcp",
    ];

    public static async Task<IReadOnlyDictionary<IPAddress, MdnsDevice>> RunAsync(LocalNetwork network, IPEndPoint group, CancellationToken cancellationToken)
    {
        var answers = new Dictionary<IPAddress, MdnsAnswers>();
        var asked = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        IEnumerable<byte[]> Questions(int round)
        {
            // The last round only listens.
            if (round == Rounds - 1)
                yield break;

            var sent = 0;
            foreach (var (type, labels) in FirstQuestions().Concat(answers.Values.SelectMany(a => a.OpenQuestions())))
            {
                var key = $"{type} {string.Join('.', labels)}";
                var times = asked.GetValueOrDefault(key);
                // An answer to the group never reaches this socket. Some devices answer directly only when the question asks for it (Spotify does),
                // so the first and third question do. The second does not, for simple devices that do not know that flag.
                if (times >= TimesAsked || DnsMessage.Query(type, labels, unicastAnswer: times != 1) is not { } query)
                    continue;
                asked[key] = times + 1;
                yield return query;
                if (++sent == MaxQuestionsPerRound)
                    yield break;
            }
        }

        await MulticastProbe.RunAsync(network, group, Rounds, Questions, (source, packet) =>
        {
            var records = DnsMessage.Parse(packet.Span);
            if (records.Count == 0)
                return;
            if (!answers.TryGetValue(source, out var known))
                answers[source] = known = new MdnsAnswers(source);
            known.Add(records);
        }, cancellationToken);
        return answers.ToDictionary(pair => pair.Key, pair => pair.Value.ToDevice());
    }

    private static IEnumerable<(int Type, string[] Labels)> FirstQuestions() =>
        CommonServices.Select(service => $"{service}.local").Prepend(AllServices).Select(name => (DnsMessage.Ptr, name.Split('.')));
}

/// <summary>Everything that one source address answered.</summary>
internal sealed partial class MdnsAnswers(IPAddress source)
{
    private const int MaxRecords = 500;
    private const int MaxOpenQuestions = 20;
    private const string LocalSuffix = ".local";

    // Only services whose instance name is meant for people. Others use serial numbers or random text.
    private static readonly string[] NamedServices =
    [
        "_airplay._tcp", "_androidtvremote2._tcp", "_companion-link._tcp", "_raop._tcp", "_ipp._tcp", "_ipps._tcp", "_printer._tcp", "_pdl-datastream._tcp", "_hap._tcp", "_smb._tcp",
    ];

    private static readonly (string Service, string Key)[] NameKeys = [("_googlecast._tcp", "fn"), ("_amzn-wplay._tcp", "n")];

    private static readonly (string Service, string Key)[] ModelKeys =
    [
        ("_googlecast._tcp", "md"), ("_airplay._tcp", "model"), ("_device-info._tcp", "model"), ("_raop._tcp", "am"), ("_hap._tcp", "md"),
        ("_ipp._tcp", "ty"), ("_ipps._tcp", "ty"), ("_printer._tcp", "ty"), ("_pdl-datastream._tcp", "ty"),
    ];

    private static readonly (string Service, string Key)[] ManufacturerKeys =
        [("_airplay._tcp", "manufacturer"), ("_ipp._tcp", "usb_MFG"), ("_ipps._tcp", "usb_MFG"), ("_printer._tcp", "usb_MFG"), ("_pdl-datastream._tcp", "usb_MFG")];

    private readonly Dictionary<string, DnsRecord> _records = new(StringComparer.OrdinalIgnoreCase);

    public void Add(IEnumerable<DnsRecord> records)
    {
        foreach (var record in records)
        {
            var key = $"{record.Type} {record.Name} {record.Target}{record.Address}";
            if (_records.Count < MaxRecords || _records.ContainsKey(key))
                _records[key] = record;
        }
    }

    /// <summary>What is still unknown: the instances of announced services, and the details of known instances.</summary>
    public IEnumerable<(int Type, string[] Labels)> OpenQuestions()
    {
        var services = Services().Select(service => (DnsMessage.Ptr, $"{service}{LocalSuffix}".Split('.')));
        var details = Instances().SelectMany(i => new (int Type, string[] Labels)[]
        {
            (DnsMessage.Txt, [i.Instance, .. i.Service.Split('.'), "local"]),
            (DnsMessage.Srv, [i.Instance, .. i.Service.Split('.'), "local"]),
            // Apple devices answer for this service only when it is asked by instance name.
            (DnsMessage.Txt, [i.Instance, "_device-info", "_tcp", "local"]),
        }).Where(q => !Has(q.Type, string.Join('.', q.Labels)));
        var hosts = OfType(DnsMessage.Srv).Where(srv => !Has(DnsMessage.A, srv.Target!)).Select(srv => (DnsMessage.A, srv.Target!.Split('.')));
        return hosts.Concat(details).Concat(services).Take(MaxOpenQuestions);
    }

    public MdnsDevice ToDevice()
    {
        var foreign = ForeignInstances();
        var instances = Instances().Where(i => !foreign.Contains(i.Instance)).ToArray();
        var texts = (
            from record in OfType(DnsMessage.Txt)
            let split = SplitInstance(record.Name)
            where split is not null && !foreign.Contains(split.Value.Instance)
            select (split.Value.Service, Text: record.Text!)).ToArray();

        IEnumerable<string?> Values((string Service, string Key)[] keys) =>
            from key in keys
            from text in texts
            where text.Service.Equals(key.Service, StringComparison.OrdinalIgnoreCase)
            select text.Text.GetValueOrDefault(key.Key);

        var instanceNames =
            from service in NamedServices
            from i in instances
            where i.Service.Equals(service, StringComparison.OrdinalIgnoreCase)
            // The AirPlay audio service puts the MAC address before the name: "AABBCCDDEEFF@Living Room".
            select service == "_raop._tcp" ? i.Instance[(i.Instance.IndexOf('@') + 1)..] : i.Instance;

        var hostname = OfType(DnsMessage.A)
            .Where(a => source.Equals(a.Address) && a.Name.EndsWith(LocalSuffix, StringComparison.OrdinalIgnoreCase))
            .Select(a => NetworkScanner.CleanHostname(Advertised.Clean(a.Name[..^LocalSuffix.Length], 253), source))
            .FirstOrDefault(name => name is not null);

        // A service whose only known instances belong to another device is not a service of this one.
        var foreignServices = Instances().Select(i => i.Service).Except(instances.Select(i => i.Service), StringComparer.OrdinalIgnoreCase);
        return new MdnsDevice(hostname, Advertised.Create(
            Values(NameKeys).Concat(instanceNames), Values(ModelKeys), Values(ManufacturerKeys),
            Services().Except(foreignServices, StringComparer.OrdinalIgnoreCase)));
    }

    /// <summary>Instances that this source answers for on behalf of a sleeping device, which Apple devices do for each other.</summary>
    private HashSet<string> ForeignInstances() =>
        (from srv in OfType(DnsMessage.Srv)
         let split = SplitInstance(srv.Name)
         where split is not null
         let addresses = OfType(DnsMessage.A).Where(a => a.Name.Equals(srv.Target, StringComparison.OrdinalIgnoreCase)).ToArray()
         where addresses.Length > 0 && !addresses.Any(a => source.Equals(a.Address))
         select split.Value.Instance).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private IEnumerable<string> Services() =>
        OfType(DnsMessage.Ptr).SelectMany(ptr => new[] { ServiceOf(ptr.Name), ServiceOf(ptr.Target!) }).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase);

    private IEnumerable<(string Instance, string Service)> Instances() =>
        OfType(DnsMessage.Ptr).Where(ptr => ServiceOf(ptr.Name) is not null).Select(ptr => SplitInstance(ptr.Target!)).OfType<(string, string)>().Distinct();

    private IEnumerable<DnsRecord> OfType(int type) => _records.Values.Where(r => r.Type == type);

    private bool Has(int type, string name) => OfType(type).Any(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static string? ServiceOf(string name) => ServiceName().IsMatch(name) ? name[..^LocalSuffix.Length] : null;

    /// <summary>Splits "Living Room._airplay._tcp.local". The instance name can contain dots itself.</summary>
    private static (string Instance, string Service)? SplitInstance(string name) =>
        InstanceName().Match(name) is { Success: true } match ? (match.Groups[1].Value, match.Groups[2].Value) : null;

    [GeneratedRegex(@"\A_[a-z0-9-]+\._(tcp|udp)\.local\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ServiceName();

    [GeneratedRegex(@"\A(.+)\.(_[a-z0-9-]+\._(?:tcp|udp))\.local\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex InstanceName();
}
