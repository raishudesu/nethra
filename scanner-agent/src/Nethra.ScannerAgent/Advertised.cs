using System.Globalization;

namespace Nethra.ScannerAgent;

/// <summary>What a device says about itself over mDNS and SSDP. Any device can claim anything, so this is only a hint.</summary>
public sealed record Advertised(string? Name, string? Model, string? Manufacturer, IReadOnlyList<string> Services)
{
    private const int MaxLength = 200;
    private const int MaxServices = 50;

    /// <summary>Returns null when there is nothing to report. For each text, the first usable value wins.</summary>
    public static Advertised? Create(IEnumerable<string?> names, IEnumerable<string?> models, IEnumerable<string?> manufacturers, IEnumerable<string> services)
    {
        var advertised = new Advertised(First(names), First(models), First(manufacturers), [.. services
            .Where(s => s.Length <= MaxLength && Clean(s, MaxLength) == s)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.Ordinal)
            .Take(MaxServices)]);
        return advertised is { Name: null, Model: null, Manufacturer: null, Services.Count: 0 } ? null : advertised;
    }

    public static Advertised? Combine(Advertised? mdns, Advertised? ssdp) =>
        Create([mdns?.Name, ssdp?.Name], [mdns?.Model, ssdp?.Model], [mdns?.Manufacturer, ssdp?.Manufacturer], [.. mdns?.Services ?? [], .. ssdp?.Services ?? []]);

    /// <summary>Drops control characters and invisible formatting such as text direction overrides, then trims and shortens.</summary>
    public static string? Clean(string? text, int maxLength)
    {
        if (text is null)
            return null;

        var clean = string.Concat(text.Where(c => char.GetUnicodeCategory(c)
            is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator))).Trim();
        if (clean.Length > maxLength)
            clean = clean[..(char.IsHighSurrogate(clean[maxLength - 1]) ? maxLength - 1 : maxLength)].TrimEnd();
        return clean.Length == 0 ? null : clean;
    }

    private static string? First(IEnumerable<string?> texts) => texts.Select(t => Clean(t, MaxLength)).FirstOrDefault(t => t is not null);
}
