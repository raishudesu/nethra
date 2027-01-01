namespace Nethra.WifiHelper.Tests;

public sealed class WifiProfileTests
{
    internal static string Xml(
        string authentication = "WPA2PSK", string encryption = "AES", string? key = "made-up password", bool encrypted = false,
        string ssid = "<hex>44656D6F</hex><name>Demo</name>", string more = "", string oneX = "false") => $"""
        <?xml version="1.0"?>
        <WLANProfile xmlns="http://www.microsoft.com/networking/WLAN/profile/v1">
          <name>Demo</name>
          <SSIDConfig><SSID>{ssid}</SSID>{more}</SSIDConfig>
          <MSM><security>
            <authEncryption><authentication>{authentication}</authentication><encryption>{encryption}</encryption><useOneX>{oneX}</useOneX></authEncryption>
            {(key is null ? "" : $"<sharedKey><keyType>passPhrase</keyType><protected>{(encrypted ? "true" : "false")}</protected><keyMaterial>{key}</keyMaterial></sharedKey>")}
          </security></MSM>
        </WLANProfile>
        """;

    [Theory]
    [InlineData("open", "none", "Open")]
    [InlineData("open", "WEP", "Wep")]
    [InlineData("shared", "WEP", "Wep")]
    [InlineData("OWE", "AES", "EnhancedOpen")]
    [InlineData("WPAPSK", "TKIP", "Wpa")]
    [InlineData("WPA2PSK", "AES", "Wpa2")]
    [InlineData("WPA3SAE", "AES", "Wpa3")]
    [InlineData("WPA2", "AES", "Enterprise")]
    [InlineData("WPA3ENT192", "GCMP256", "Enterprise")]
    [InlineData("something new", "AES", "Unknown")]
    public void Reads_the_security_type(string authentication, string encryption, string expected) =>
        Assert.Equal(expected, WifiProfile.Parse(Xml(authentication, encryption))!.Security.ToString());

    [Fact]
    public void Reads_the_name_the_password_and_whether_it_is_hidden()
    {
        var profile = WifiProfile.Parse(Xml(key: " a&amp;b;\"c\\ ", more: "<nonBroadcast>true</nonBroadcast>"))!;
        Assert.Equal(("Demo", " a&b;\"c\\ ", true), (profile.Ssid, profile.Password, profile.IsHidden));
        Assert.False(WifiProfile.Parse(Xml())!.IsHidden);
        Assert.Equal(Security.Enterprise, WifiProfile.Parse(Xml(oneX: "true"))!.Security);
    }

    [Fact]
    public void An_encrypted_password_is_never_taken_for_the_password()
    {
        var profile = WifiProfile.Parse(Xml(key: "01000000D08C9DDF", encrypted: true))!;
        Assert.Null(profile.Password);
        Assert.True(profile.IsPasswordEncrypted);
        Assert.Equal((null, false), (WifiProfile.Parse(Xml(key: null))!.Password, WifiProfile.Parse(Xml(key: null))!.IsPasswordEncrypted));
    }

    [Theory]
    [InlineData("<hex>C3BC</hex><name>wrong</name>", "ü")]
    [InlineData("<name>Only a name</name>", "Only a name")]
    [InlineData("<hex>FF41</hex><name>A</name>", null)] // Not UTF-8.
    [InlineData("<hex>410A42</hex>", null)] // A line break.
    [InlineData("<hex>0000</hex>", null)]
    [InlineData("<hex>4</hex>", null)]
    [InlineData("", null)]
    [InlineData("<hex>414141414141414141414141414141414141414141414141414141414141414141</hex>", null)] // 33 bytes.
    public void Only_an_exact_name_counts(string ssid, string? expected) => Assert.Equal(expected, WifiProfile.Parse(Xml(ssid: ssid))!.Ssid);

    [Theory]
    [InlineData("")]
    [InlineData("<WLANProfile>")]
    [InlineData("""<!DOCTYPE a [<!ENTITY x SYSTEM "file:///c:/windows/win.ini">]><WLANProfile><name>&x;</name></WLANProfile>""")]
    [InlineData("""<!DOCTYPE a [<!ENTITY x "1"><!ENTITY y "&x;&x;&x;&x;">]><WLANProfile>&y;</WLANProfile>""")]
    public void Refuses_what_is_no_plain_profile(string xml) => Assert.Null(WifiProfile.Parse(xml));

    [Fact]
    public void Survives_a_profile_without_content()
    {
        var profile = WifiProfile.Parse("<WLANProfile/>")!;
        Assert.Equal((null, Security.Unknown, null), (profile.Ssid, profile.Security, profile.Password));
    }
}
