using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Nethra.WifiHelper;

internal enum Security { Unknown, Open, EnhancedOpen, Wep, Wpa, Wpa2, Wpa3, Enterprise }

/// <summary>The parts of a Windows Wi-Fi profile that the helper needs.</summary>
/// <param name="Ssid">The exact name, or null when it is not plain text. A QR code with another name would not work.</param>
/// <param name="Password">Null when the profile has none, or only an encrypted one.</param>
internal sealed record WifiProfile(string? Ssid, Security Security, bool IsHidden, string? Password, bool IsPasswordEncrypted)
{
    private static readonly XmlReaderSettings Safe = new()
    {
        DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1_000_000,
    };
    private static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

    /// <summary>Returns null when this is no profile.</summary>
    public static WifiProfile? Parse(string xml)
    {
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), Safe);
            var root = XDocument.Load(reader).Root!;
            var config = Child(root, "SSIDConfig");
            var ssid = Child(config, "SSID");
            var security = Child(Child(root, "MSM"), "security");
            var encryption = Child(security, "authEncryption");
            var key = Child(security, "sharedKey");
            var isEncrypted = Text(key, "protected") == "true";
            return new WifiProfile(
                ReadSsid(Text(ssid, "hex"), Text(ssid, "name")),
                Text(encryption, "useOneX") == "true" ? Security.Enterprise : (Text(encryption, "authentication"), Text(encryption, "encryption")) switch
                {
                    ("open", "none") => Security.Open,
                    ("open" or "shared", _) => Security.Wep,
                    ("OWE", _) => Security.EnhancedOpen,
                    ("WPAPSK", _) => Security.Wpa,
                    ("WPA2PSK", _) => Security.Wpa2,
                    ("WPA3SAE", _) => Security.Wpa3,
                    ("WPA" or "WPA2" or "WPA3" or "WPA3ENT" or "WPA3ENT192", _) => Security.Enterprise,
                    _ => Security.Unknown,
                },
                Text(config, "nonBroadcast") == "true",
                isEncrypted || Text(key, "keyMaterial") is not { Length: > 0 } password ? null : password,
                isEncrypted);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static string? ReadSsid(string? hex, string? name)
    {
        try
        {
            var bytes = hex is null ? StrictUtf8.GetBytes(name ?? "") : Convert.FromHexString(hex);
            var text = StrictUtf8.GetString(bytes);
            return bytes.Length is 0 or > 32 || text.Any(char.IsControl) ? null : text;
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            return null;
        }
    }

    // By local name, because Windows adds newer namespaces for newer elements.
    private static XElement? Child(XElement? parent, string name) => parent?.Elements().FirstOrDefault(element => element.Name.LocalName == name);

    private static string? Text(XElement? parent, string name) => Child(parent, name)?.Value;
}
