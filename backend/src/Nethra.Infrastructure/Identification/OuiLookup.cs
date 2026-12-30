using Nethra.Domain;

namespace Nethra.Infrastructure.Identification;

public static class OuiLookup
{
    private static readonly Lazy<Dictionary<string, string>> Names = new(Load);

    /// <summary>Returns the manufacturer, or null for randomized and unregistered addresses.</summary>
    public static string? Find(string macAddress)
    {
        if (MacAddress.IsRandomized(macAddress))
            return null;

        var digits = macAddress.Replace(":", "");
        // IEEE sells 36, 28 and 24 bit blocks. A smaller block is more specific, so it wins.
        foreach (var length in (int[])[9, 7, 6])
        {
            if (Names.Value.TryGetValue(digits[..length], out var name))
                return name;
        }

        return null;
    }

    private static Dictionary<string, string> Load()
    {
        using var reader = new StreamReader(typeof(OuiLookup).Assembly.GetManifestResourceStream("oui.tsv")!);
        var names = new Dictionary<string, string>();
        while (reader.ReadLine() is { } line)
        {
            var tab = line.IndexOf('\t');
            names[line[..tab]] = line[(tab + 1)..];
        }

        return names;
    }
}
