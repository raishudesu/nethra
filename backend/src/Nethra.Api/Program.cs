using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Nethra.Api;
using Nethra.Api.Features.Agents;
using Nethra.Api.Features.Alerts;
using Nethra.Api.Features.Auth;
using Nethra.Api.Features.Connection;
using Nethra.Api.Features.Devices;
using Nethra.Api.Features.Monitoring;
using Nethra.Api.Features.Helper;
using Nethra.Api.Features.Overview;
using Nethra.Api.Features.Router;
using Nethra.Api.Features.Scans;
using Nethra.Api.Features.Settings;
using Nethra.Api.Features.SpeedTests;
using Nethra.Api.Features.Tools;
using Nethra.Api.Features.WifiPasswords;
using Nethra.Api.Hubs;
using Nethra.Api.Middleware;
using Nethra.Infrastructure.Persistence;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOptions<NethraOptions>().BindConfiguration("Nethra").ValidateDataAnnotations();
builder.Services.AddDbContext<NethraDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Database")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<NetworkMonitor>();
builder.Services.AddHostedService(services => services.GetRequiredService<NetworkMonitor>());

builder.Services.AddSingleton<ToolQueue>();
builder.Services.AddSingleton<WifiHelper>();
builder.Services.AddSingleton<AdminPassword>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(SessionCookie.Configure)
    .AddScheme<AuthenticationSchemeOptions, AgentKeyHandler>(AgentKeyHandler.Name, null)
    .AddScheme<AuthenticationSchemeOptions, HelperKeyHandler>(HelperKeyHandler.Name, null);
// The fallback covers every endpoint that says nothing about authorization, so a new one is closed by default.
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder(CookieAuthenticationDefaults.AuthenticationScheme).RequireAuthenticatedUser().Build())
    .AddPolicy(AgentKeyHandler.Name, policy => policy.AddAuthenticationSchemes(AgentKeyHandler.Name).RequireAuthenticatedUser())
    .AddPolicy(HelperKeyHandler.Name, policy => policy.AddAuthenticationSchemes(HelperKeyHandler.Name).RequireAuthenticatedUser());
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("Nethra");
if (builder.Configuration["Nethra:DataProtectionPath"] is { Length: > 0 } keyPath)
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keyPath));

builder.Services.AddOptions<HostFilteringOptions>().Configure<IOptions<NethraOptions>>((options, settings) =>
{
    options.AllowedHosts = ["localhost", "127.0.0.1"];
    if (settings.Value.LanHost is { Length: > 0 } lanHost)
        options.AllowedHosts.Add(lanHost);
    options.AllowEmptyHosts = false;
});
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
    // Accepted from any sender, because the address of the proxy container changes. This is safe: only this PC and the
    // other containers reach the API directly, a web page cannot add the header, and it opens nothing by itself.
    options.KnownProxies.Clear();
    options.KnownIPNetworks.Clear();
});

builder.Services.AddSignalR();
builder.Services.AddOpenApi();
builder.Services.AddValidation();
builder.Services.AddProblemDetails();
// Development throws on a malformed body by default, which would turn a 400 into an error page.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
    options.SerializerOptions.Converters.Add(new SafeStringConverter());
    options.SerializerOptions.RespectNullableAnnotations = true;
    options.SerializerOptions.RespectRequiredConstructorParameters = true;
});

var app = builder.Build();

// Reading the options validates them, so a bad secret stops the start before anything else runs.
_ = app.Services.GetRequiredService<IOptions<NethraOptions>>().Value;

app.UseForwardedHeaders();
app.UseSecurityHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseOriginCheck();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.MapHub<NetworkHub>("/hubs/network", options => options.CloseOnAuthenticationExpiration = true);
app.MapGet("/health", async (NethraDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct)
        ? Results.Ok(new { status = "Healthy" })
        : Results.Problem("The database is not reachable.", statusCode: StatusCodes.Status503ServiceUnavailable))
    .AllowAnonymous();

var api = app.MapGroup("/api/v1");
Login.Map(api);
Logout.Map(api);
GetSession.Map(api);
GetOverview.Map(api);
GetActivity.Map(api);
GetDevices.Map(api);
GetDevice.Map(api);
UpdateDevice.Map(api);
UpdateDeviceTrust.Map(api);
GetDeviceHistory.Map(api);
GetDeviceActivity.Map(api);
GetDeviceServices.Map(api);
InspectDevice.Map(api);
CreateScan.Map(api);
GetScans.Map(api);
GetScan.Map(api);
CancelScan.Map(api);
GetConnection.Map(api);
GetRouter.Map(api);
AcceptRouter.Map(api);
JoinNetwork.Map(api);
GetAlerts.Map(api);
ReadAlerts.Map(api);
CreateSpeedTest.Map(api);
GetSpeedTests.Map(api);
StartTool.Map(api);
GetTool.Map(api);
GetSettings.Map(api);
UpdateSettings.Map(api);
GetWifiPasswords.Map(api);
EnableWifiPasswords.Map(api);
DisableWifiPasswords.Map(api);
ListSavedNetworks.Map(api);
ShowWifiPassword.Map(api);

var agents = api.MapGroup("/agents").RequireAuthorization(AgentKeyHandler.Name);
RegisterAgent.Map(agents);
Heartbeat.Map(agents);
ClaimJob.Map(agents);
SubmitResults.Map(agents);
SubmitServices.Map(agents);
SubmitSpeed.Map(agents);
SubmitConnection.Map(agents);
CompleteJob.Map(agents);
ClaimTool.Map(agents);
SubmitTool.Map(agents);

var helpers = api.MapGroup("/helper").RequireAuthorization(HelperKeyHandler.Name);
PairHelper.Map(helpers);
ClaimHelperRequest.Map(helpers);
AnswerHelperRequest.Map(helpers);

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<NethraDbContext>();
    await db.Database.MigrateAsync();
    await GetSettings.CreateMissingAsync(db, app.Services.GetRequiredService<IOptions<NethraOptions>>().Value);
}

await app.RunAsync();
