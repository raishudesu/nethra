using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Tests;

public sealed class SecurityTests(PostgresFixture postgres) : IAsyncDisposable
{
    private const string Session = "/api/v1/auth/session";

    private readonly NethraApp _app = new(postgres.NewDatabase()) { Settings = { ["Nethra:LanHost"] = "192.168.1.5" } };

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task Every_endpoint_is_closed_unless_listed_here()
    {
        string[] anonymous =
        [
            "/api/v1/auth/login", "/api/v1/auth/logout",
            // Proves itself with a one-time code in the body.
            "/api/v1/helper/pair",
            "/health",
            // Static files of the API reference, which Scalar itself makes public. Like the reference, they exist only in Development.
            "/scalar/favicon.svg", "/scalar/scalar.aspnetcore.js", "/scalar/scalar.js",
        ];
        using var stranger = _app.CreateClient();
        var endpoints = _app.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>().Distinct().ToList();

        Assert.Equal(anonymous, endpoints.Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null).Select(Path).Order());
        Assert.Contains(endpoints, e => Path(e) == "/hubs/network");
        Assert.Equal(10, endpoints.Count(IsAgent));
        Assert.Equal(3, endpoints.Count(IsHelper));
        foreach (var endpoint in endpoints.Where(e => !anonymous.Contains(Path(e))))
        {
            var policies = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy);
            Assert.Equal(IsAgent(endpoint) ? ["AgentKey"] : IsHelper(endpoint) ? ["HelperKey"] : [], policies);

            foreach (var method in endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["GET"])
            {
                foreach (var client in IsAgent(endpoint) ? [stranger, _app.Web] : IsHelper(endpoint) ? [stranger, _app.Web, _app.Agent] : new[] { stranger, _app.Agent })
                {
                    // The body is invalid on purpose: access is checked first.
                    using var request = new HttpRequestMessage(new HttpMethod(method), Regex.Replace(Path(endpoint), @"\{[^}]+\}", Guid.NewGuid().ToString()));
                    if (method != "GET")
                        request.Content = Json("nonsense");
                    var response = await client.SendAsync(request);
                    Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, $"{method} {Path(endpoint)}: {response.StatusCode}");
                    Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
                }
            }
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.GetAsync("/api/v1/nothing-here")).StatusCode);
        stranger.DefaultRequestHeaders.Add("X-Agent-Key", "wrong");
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.GetAsync("/api/v1/agents/jobs/next")).StatusCode);

        static string Path(RouteEndpoint endpoint) => "/" + endpoint.RoutePattern.RawText!.TrimStart('/');
        static bool IsAgent(RouteEndpoint endpoint) => Path(endpoint).StartsWith("/api/v1/agents/");
        static bool IsHelper(RouteEndpoint endpoint) => Path(endpoint).StartsWith("/api/v1/helper/");
    }

    [Theory]
    [InlineData("Nethra:AgentApiKey", "CHANGE_ME")]
    [InlineData("Nethra:AdminPassword", "CHANGE_ME")]
    [InlineData("Nethra:AdminPassword", "")]
    [InlineData("Nethra:LanHost", "*")]
    [InlineData("Nethra:LanHost", "192.168.1.5:3443")]
    [InlineData("Nethra:LanHost", "https://nethra")]
    [InlineData("Nethra:LanHost", "nethra;evil.example")]
    public void Bad_settings_stop_the_start(string name, string value)
    {
        using var app = new NethraApp(postgres.NewDatabase()) { Settings = { [name] = value } };
        Assert.Throws<OptionsValidationException>(() => app.CreateClient());
    }

    [Theory]
    [InlineData("http", false)]
    [InlineData("https", true)]
    public async Task Session_starts_with_the_password_and_ends_with_logout(string scheme, bool secure)
    {
        using var client = _app.CreateClient();
        client.BaseAddress = new Uri($"{scheme}://localhost");
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", scheme);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await NethraApp.LoginAsync(client, "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await NethraApp.LoginAsync(client, new string('a', 201))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Session)).StatusCode);

        var login = await NethraApp.LoginAsync(client);
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        var cookie = login.Headers.GetValues("Set-Cookie").Single();
        Assert.StartsWith("nethra_session=", cookie);
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=strict", cookie);
        Assert.Contains("expires=", cookie);
        Assert.Equal(secure, cookie.Contains("secure"));

        var session = await client.GetAsync(Session);
        Assert.Equal(HttpStatusCode.NoContent, session.StatusCode);
        Assert.True(session.Headers.CacheControl!.NoStore);
        Assert.Equal("nosniff", session.Headers.GetValues("X-Content-Type-Options").Single());

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Session)).StatusCode);
    }

    [Fact]
    public async Task Session_lasts_seven_days_from_the_last_use()
    {
        const int day = 24 * 60 * 60;
        for (var i = 0; i < 2; i++)
        {
            _app.Clock.Advance(3 * day);
            Assert.Equal(HttpStatusCode.NoContent, (await _app.Web.GetAsync(Session)).StatusCode);
            _app.Clock.Advance(7 * day - 60);
            Assert.Equal(HttpStatusCode.NoContent, (await _app.Web.GetAsync(Session)).StatusCode);
        }

        _app.Clock.Advance(7 * day + 60);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _app.Web.GetAsync(Session)).StatusCode);
    }

    [Fact]
    public async Task Hub_connection_ends_with_the_session()
    {
        await _app.RegisterAsync();
        // The session of this connection ends 5 seconds from now in real time, which is what SignalR looks at.
        _app.Clock.Advance(5 - 7 * 24 * 60 * 60);
        var (connection, _) = await _app.ConnectHubAsync();
        await using var _ = connection;
        var closed = new TaskCompletionSource();
        connection.Closed += _ => { closed.TrySetResult(); return Task.CompletedTask; };
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Session_survives_a_restart_but_not_a_new_password()
    {
        var keys = Directory.CreateTempSubdirectory("nethra-keys-");
        try
        {
            string cookie;
            await using (var app = App(keys.FullName))
                cookie = await app.GetCookieAsync();

            await using var restarted = App(keys.FullName);
            Assert.Equal(HttpStatusCode.NoContent, await SessionAsync(restarted, cookie));
            await using var newPassword = App(keys.FullName, "another password");
            Assert.Equal(HttpStatusCode.Unauthorized, await SessionAsync(newPassword, cookie));
            // Proves that the session depends on the configured directory.
            await using var newKeys = App(keys.CreateSubdirectory("other").FullName);
            Assert.Equal(HttpStatusCode.Unauthorized, await SessionAsync(newKeys, cookie));
        }
        finally
        {
            keys.Delete(recursive: true);
        }

        NethraApp App(string path, string password = NethraApp.AdminPassword) => new(postgres.NewDatabase())
        {
            Settings = { ["Nethra:DataProtectionPath"] = path, ["Nethra:AdminPassword"] = password },
        };

        static async Task<HttpStatusCode> SessionAsync(NethraApp app, string cookie)
        {
            using var client = app.CreateClient();
            client.DefaultRequestHeaders.Add("Cookie", cookie);
            return (await client.GetAsync(Session)).StatusCode;
        }
    }

    [Fact]
    public async Task Only_failed_sign_ins_are_limited()
    {
        using var client = _app.CreateClient();
        for (var i = 0; i < 12; i++)
            Assert.Equal(HttpStatusCode.NoContent, (await NethraApp.LoginAsync(client)).StatusCode);

        var responses = await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => NethraApp.LoginAsync(client, "wrong")));
        Assert.Equal(10, responses.Count(r => r.StatusCode == HttpStatusCode.Unauthorized));
        Assert.Equal(30, responses.Count(r => r.StatusCode == HttpStatusCode.TooManyRequests));

        var blocked = await NethraApp.LoginAsync(client);
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.Equal(TimeSpan.FromMinutes(1), blocked.Headers.RetryAfter?.Delta);
        Assert.Equal("application/problem+json", blocked.Content.Headers.ContentType?.MediaType);
        // The session from before the block still works.
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync(Session)).StatusCode);
    }

    [Theory]
    [InlineData("localhost:3000", null, "http://localhost:3000", true)]
    [InlineData("127.0.0.1:3000", "http", "http://127.0.0.1:3000", true)]
    [InlineData("192.168.1.5:3443", "https", "https://192.168.1.5:3443", true)]
    [InlineData("localhost:3000", null, null, true)]
    [InlineData("localhost:3000", null, "http://127.0.0.1:3000", false)]
    [InlineData("localhost:3000", null, "http://localhost:5173", false)]
    [InlineData("192.168.1.5:3443", "https", "http://192.168.1.5:3443", false)]
    [InlineData("192.168.1.5:3443", "https", "https://192.168.1.5", false)]
    [InlineData("localhost:3000", null, "http://evil.example", false)]
    [InlineData("localhost:3000", null, "null", false)]
    public async Task Only_the_own_origin_can_write(string host, string? forwardedProto, string? origin, bool allowed)
    {
        (HttpMethod, string)[] requests =
        [
            (HttpMethod.Post, "/api/v1/auth/logout"),
            (HttpMethod.Post, "/hubs/network/negotiate?negotiateVersion=1"),
            (HttpMethod.Get, "/hubs/network?id=unknown"),
        ];
        var cookie = await _app.GetCookieAsync();
        foreach (var (method, path) in requests)
        {
            using var client = _app.CreateClient();
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Host = host;
            request.Headers.Add("Cookie", cookie);
            request.Headers.Add("X-Forwarded-Host", "evil.example");
            if (forwardedProto is not null)
                request.Headers.Add("X-Forwarded-Proto", forwardedProto);
            if (origin is not null)
                request.Headers.Add("Origin", origin);
            var response = await client.SendAsync(request);
            Assert.Equal(allowed, response.StatusCode != HttpStatusCode.Forbidden);
            Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
            if (!allowed)
                Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        }
    }

    [Fact]
    public async Task Html_forms_cannot_write()
    {
        await _app.RegisterAsync();
        foreach (var mediaType in new[] { "text/plain", "application/x-www-form-urlencoded" })
        {
            var response = await _app.Web.PostAsync("/api/v1/scans", new StringContent("""{ "scanType": "Full" }""", Encoding.UTF8, mediaType));
            Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        }
    }

    [Theory]
    [InlineData("192.168.1.5:3443", HttpStatusCode.OK)]
    [InlineData("127.0.0.1:5080", HttpStatusCode.OK)]
    [InlineData("192.168.1.6", HttpStatusCode.BadRequest)]
    [InlineData("evil.example", HttpStatusCode.BadRequest)]
    public async Task Only_known_hosts_are_served(string host, HttpStatusCode expected)
    {
        using var client = _app.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health") { Headers = { Host = host } };
        request.Headers.Add("X-Forwarded-Host", "localhost");
        Assert.Equal(expected, (await client.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Unexpected_errors_reveal_nothing()
    {
        using var client = _app.Web;
        await using (var db = new NethraDbContext(new DbContextOptionsBuilder<NethraDbContext>().UseNpgsql(_app.ConnectionString).Options))
            await db.Database.ExecuteSqlRawAsync("""DROP TABLE "Networks" CASCADE""");

        var response = await client.GetAsync("/api/v1/overview");
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        var problem = await NethraApp.ReadAsync(response);
        Assert.Equal(["status", "title", "traceId", "type"], problem.AsObject().Select(p => p.Key).Order());
        Assert.Equal("An error occurred while processing your request.", (string?)problem["title"]);
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");
}
