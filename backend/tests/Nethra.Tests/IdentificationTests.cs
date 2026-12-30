using Nethra.Domain;

namespace Nethra.Tests;

public class IdentificationTests
{
    [Theory]
    [InlineData("Living Room TV", "Living Room TV")]
    [InlineData("  Ann\u2019s \u00e9cran \r\n", "Ann\u2019s \u00e9cran")]
    [InlineData("a\0b\u001b[31mc", "ab[31mc")]
    [InlineData("\u202egnp.exe\u202c \u2066x\u2069\u200f", "gnp.exe x")]
    [InlineData(" \t\u200b\u202e ", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Advertised_text_is_cleaned(string? text, string? expected) => Assert.Equal(expected, AdvertisedText.Clean(text));

    [Fact]
    public void Long_advertised_text_is_cut_between_characters()
    {
        Assert.Equal(new string('a', 200), AdvertisedText.Clean(new string(' ', 300) + new string('a', 5000)));
        Assert.Equal(new string('a', 199), AdvertisedText.Clean(new string('a', 199) + "\U0001F600"));
    }

    [Theory]
    [InlineData("Chromecast", null, "TV", "Reports the model Chromecast")]
    [InlineData("Chromecast Audio", "_googlecast._tcp", "Speaker", "Reports the model Chromecast Audio")]
    [InlineData("LG Smart TV", "_hap._tcp", "TV", "Reports the model LG Smart TV")]
    [InlineData("MacBookPro18,1", "_ipp._tcp", "Computer", "Reports the model MacBookPro18,1")]
    [InlineData("iPhone15,2", null, "Phone", "Reports the model iPhone15,2")]
    [InlineData(null, "_IPP._tcp", "Printer", "Announces a printing service")]
    [InlineData(null, "_pdl-datastream._tcp", "Printer", "Announces a printing service")]
    [InlineData(null, "_hap._tcp", "SmartHome", "Announces HomeKit")]
    [InlineData(null, "urn:schemas-upnp-org:device:ZonePlayer:1", "Speaker", "Announces a Sonos player")]
    [InlineData(null, "_googlecast._tcp", null, null)]
    [InlineData("Nest Hub", "_googlecast._tcp", null, null)]
    [InlineData(null, "urn:schemas-upnp-org:device:MediaRenderer:1", null, null)]
    [InlineData(null, "urn:schemas-upnp-org:device:InternetGatewayDevice:1", null, null)]
    [InlineData(null, "_ipp._tcp.evil", null, null)]
    public void Type_comes_from_the_model_and_services(string? model, string? service, string? type, string? reason)
    {
        var detection = DeviceClassifier.Detect(false, service is null ? [] : [service], model, [], "Example Inc.");
        Assert.Equal(type, detection?.Type.ToString());
        Assert.Equal(reason, detection?.Reason);
    }

    [Theory]
    [InlineData(9100, null, "Printer", "Has port 9100 open (Raw printing)")]
    [InlineData(631, "Espressif Inc.", "Printer", "Has port 631 open (IPP)")]
    [InlineData(554, null, null, null)]
    [InlineData(80, "Espressif Inc.", "SmartHome", "Uses a network chip made by Espressif Inc.")]
    [InlineData(80, "Tuya Smart Inc.", "SmartHome", "Uses a network chip made by Tuya Smart Inc.")]
    [InlineData(80, "Nintendo Co., Ltd.", "Console", "Made by Nintendo Co., Ltd.")]
    public void Type_comes_from_ports_and_then_the_manufacturer(int port, string? manufacturer, string? type, string? reason)
    {
        var detection = DeviceClassifier.Detect(false, [], null, [port], manufacturer);
        Assert.Equal(type, detection?.Type.ToString());
        Assert.Equal(reason, detection?.Reason);
    }

    [Fact]
    public void Gateway_is_a_router_whatever_else_it_announces() =>
        Assert.Equal(
            new Detection(DetectedType.Router, "Is the network gateway"),
            DeviceClassifier.Detect(true, ["_ipp._tcp"], "Chromecast", [9100], "Espressif Inc."));
}
