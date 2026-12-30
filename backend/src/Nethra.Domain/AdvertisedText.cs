using System.Globalization;
using System.Text;

namespace Nethra.Domain;

/// <summary>Cleans text that a device announces about itself, which can be anything.</summary>
public static class AdvertisedText
{
    public const int MaxLength = 200;

    /// <summary>
    /// Removes control and invisible formatting characters, which include the ones that reverse the reading
    /// direction, and cuts long text. Returns null when nothing visible is left.
    /// </summary>
    public static string? Clean(string? value)
    {
        var text = new StringBuilder();
        // Whole code points, because cutting a surrogate pair in half gives text that PostgreSQL refuses.
        foreach (var rune in (value ?? "").EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                continue;
            if (text.Length == 0 && Rune.IsWhiteSpace(rune))
                continue;
            if (text.Length + rune.Utf16SequenceLength > MaxLength)
                break;

            text.Append(rune.ToString());
        }

        return text.Length == 0 ? null : text.ToString().TrimEnd();
    }
}
