using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Nethra.WifiHelper.Tests;

public sealed class HelperTests
{
    private const string Password = "made-up password";
    private static readonly RSA Browser = RSA.Create(2048);
    private static readonly string PublicKey = Convert.ToBase64String(Browser.ExportSubjectPublicKeyInfo());

    private readonly FakeNetworks _networks = new();
    private readonly FakeClock _clock = new();
    private readonly List<string?> _shown = [];
    private readonly RequestHandler _handler;

    public HelperTests() => _handler = new RequestHandler(_networks, _clock, _shown.Add);

    [Fact]
    public void Shows_one_password_only_to_the_browser_that_asked()
    {
        var network = Assert.Single(List());
        Assert.Equal(("Demo", Security.Wpa2), (network.Ssid, network.Security));
        Assert.DoesNotContain(true, _networks.Reads);

        var answer = Show(network.Id);
        Assert.Equal(Outcome.Done, answer.Outcome);
        Assert.Equal(Password, Encoding.UTF8.GetString(Browser.Decrypt(Convert.FromBase64String(answer.EncryptedPassword!), RSAEncryptionPadding.OaepSHA256)));
        Assert.Equal(["Demo"], _shown);
        // The id stays the same, so two browsers can use the list at the same time.
        Assert.Equal(network.Id, List()[0].Id);
    }

    [Fact]
    public void Only_a_listed_network_can_be_shown()
    {
        Assert.Equal(Outcome.UnknownNetwork, Show(Guid.NewGuid()).Outcome);
        Assert.Equal(Outcome.UnknownNetwork, Show(Guid.Empty).Outcome);
        Assert.Empty(_networks.Reads);

        var id = List()[0].Id;
        _networks.Profiles.Clear();
        Assert.Equal(Outcome.UnknownNetwork, Show(id).Outcome);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not base64!")]
    [InlineData("AAAA")]
    public void A_bad_key_gets_nothing(string publicKey) => AssertRefusedKey(publicKey);

    [Fact]
    public void A_short_key_gets_nothing()
    {
        using var rsa = RSA.Create(1024);
        AssertRefusedKey(Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo()));
    }

    [Fact]
    public void Shows_at_most_ten_passwords_an_hour()
    {
        var id = List()[0].Id;
        for (var i = 0; i < RequestHandler.MaxShownPerHour; i++)
            Assert.Equal(Outcome.Done, Show(id).Outcome);
        _networks.Reads.Clear();
        Assert.Equal(Outcome.TooMany, Show(id).Outcome);
        Assert.Empty(_networks.Reads);

        _clock.Now += TimeSpan.FromMinutes(59);
        Assert.Equal(Outcome.TooMany, Show(id).Outcome);
        _clock.Now += TimeSpan.FromMinutes(1);
        Assert.Equal(Outcome.Done, Show(id).Outcome);
        Assert.Equal(11, _shown.Count);
    }

    [Fact]
    public void Says_why_there_is_no_password()
    {
        foreach (var (xml, outcome) in new[]
        {
            (WifiProfileTests.Xml("WPA2"), Outcome.Enterprise),
            (WifiProfileTests.Xml(key: null), Outcome.NoPassword),
            (WifiProfileTests.Xml(encrypted: true), Outcome.NotReadable),
            (WifiProfileTests.Xml(key: new string('a', 300)), Outcome.Failed),
        })
        {
            _networks.Profiles["Demo"] = xml;
            var answer = Show(List()[0].Id);
            Assert.Equal((outcome, null), (answer.Outcome, answer.EncryptedPassword));
        }
        Assert.Empty(_shown);
    }

    [Fact]
    public void Leaves_out_a_profile_that_cannot_be_read()
    {
        _networks.Profiles["Broken"] = "<";
        _networks.Profiles["Denied"] = null;
        Assert.Single(List());
    }

    [Theory]
    [InlineData("http://localhost:5080", true)]
    [InlineData("http://127.0.0.1:5080", true)]
    [InlineData("https://nethra.example", true)]
    [InlineData("http://192.168.1.5:5080", false)]
    [InlineData("http://localhost.evil.example", false)]
    [InlineData("ftp://localhost", false)]
    public void The_key_goes_only_to_this_pc_or_over_https(string url, bool allowed) => Assert.Equal(allowed, Pairing.IsAllowed(new Uri(url)));

    [Fact]
    public void The_stored_key_is_encrypted()
    {
        var path = Path.GetTempFileName();
        try
        {
            var pairing = new Pairing(new Uri("http://localhost:5080"), "0123456789ABCDEF");
            pairing.Save(path);
            Assert.DoesNotContain(pairing.Key, Encoding.Latin1.GetString(File.ReadAllBytes(path)));
            Assert.Equal(pairing, Pairing.Load(path));
            File.WriteAllText(path, "damaged");
            Assert.Null(Pairing.Load(path));
        }
        finally
        {
            File.Delete(path);
        }
        Assert.Null(Pairing.Load(path));
    }

    [Fact]
    public async Task Goes_on_after_errors_and_ends_when_the_key_is_refused()
    {
        var id = Guid.NewGuid();
        var web = new FakeWeb(
            () => throw new HttpRequestException("connection refused"),
            () => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
            () => new HttpResponseMessage(HttpStatusCode.NoContent),
            () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($$"""{ "id": "{{id}}", "kind": "List", "networkId": null }""", Encoding.UTF8, "application/json") },
            () => new HttpResponseMessage(HttpStatusCode.Conflict),
            () => new HttpResponseMessage(HttpStatusCode.Unauthorized));
        var statuses = new List<string>();
        using var http = new HttpClient(web) { BaseAddress = new Uri("http://localhost/api/v1/helper/") };
        await new Worker(new NethraApi(http), _handler, statuses.Add) { PollPause = TimeSpan.Zero, FirstRetryDelay = TimeSpan.FromMilliseconds(1) }
            .RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(6, web.Requests.Count);
        Assert.Equal("GET /api/v1/helper/requests/next?protocol=1 ", web.Requests[0]);
        Assert.StartsWith($$"""POST /api/v1/helper/requests/{{id}}/answer {"outcome":"Done","networks":[{"id":""", web.Requests[4]);
        Assert.EndsWith(""" "security":"Wpa2","isHidden":false,"ssid":"Demo"}],"encryptedPassword":null}""".TrimStart(), web.Requests[4]);
        Assert.Equal(["Cannot reach Nethra, trying again", "Cannot reach Nethra, trying again", "Waiting for Nethra", "Waiting for Nethra"], statuses);
    }

    private void AssertRefusedKey(string publicKey)
    {
        var id = List()[0].Id;
        _networks.Reads.Clear();
        Assert.Equal(Outcome.Failed, _handler.Handle(new HelperRequest(Guid.NewGuid(), RequestKind.Show, id, publicKey)).Outcome);
        Assert.Empty(_networks.Reads);
    }

    private IReadOnlyList<ListedNetwork> List() => _handler.Handle(new HelperRequest(Guid.NewGuid(), RequestKind.List)).Networks!;

    private HelperAnswer Show(Guid id) => _handler.Handle(new HelperRequest(Guid.NewGuid(), RequestKind.Show, id, PublicKey));

    private sealed class FakeNetworks : ISavedNetworks
    {
        public Dictionary<string, string?> Profiles { get; } = new() { ["Demo"] = WifiProfileTests.Xml(key: Password) };

        /// <summary>For each read, whether it asked for the password.</summary>
        public List<bool> Reads { get; } = [];

        public IReadOnlyList<ProfileName> GetNames() => [.. Profiles.Keys.Select(name => new ProfileName(Guid.Empty, name))];

        public string? GetProfile(ProfileName profile, bool withPassword)
        {
            Reads.Add(withPassword);
            return Profiles.GetValueOrDefault(profile.Name);
        }
    }

    private sealed class FakeClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeWeb(params Func<HttpResponseMessage>[] answers) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add($"{request.Method} {request.RequestUri!.PathAndQuery} {(request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken))}");
            return answers[Requests.Count - 1]();
        }
    }
}
