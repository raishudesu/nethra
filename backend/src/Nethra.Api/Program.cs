using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Nethra.Api;
using Nethra.Api.Features.Agents;
using Nethra.Api.Features.Devices;
using Nethra.Api.Features.Monitoring;
using Nethra.Api.Features.Overview;
using Nethra.Api.Features.Scans;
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

builder.Services.AddSignalR();
builder.Services.AddCors();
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

// Reading the options validates them, so a bad agent key stops the start before anything else runs.
var settings = app.Services.GetRequiredService<IOptions<NethraOptions>>().Value;

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors(policy => policy
    .WithOrigins(settings.FrontendOrigins)
    .WithMethods("GET", "POST", "PUT", "PATCH")
    .WithHeaders("Content-Type", "X-Requested-With", "X-SignalR-User-Agent")
    .AllowCredentials());
app.UseOriginCheck(settings.FrontendOrigins);
app.UseAgentKeyCheck(settings.AgentApiKey);

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.MapHub<NetworkHub>("/hubs/network");
app.MapGet("/health", async (NethraDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct)
        ? Results.Ok(new { status = "Healthy" })
        : Results.Problem("The database is not reachable.", statusCode: StatusCodes.Status503ServiceUnavailable));

var api = app.MapGroup("/api/v1");
GetOverview.Map(api);
GetDevices.Map(api);
GetDevice.Map(api);
UpdateDevice.Map(api);
UpdateDeviceTrust.Map(api);
GetDeviceHistory.Map(api);
GetDeviceServices.Map(api);
InspectDevice.Map(api);
CreateScan.Map(api);
GetScans.Map(api);
GetScan.Map(api);
CancelScan.Map(api);

var agents = api.MapGroup("/agents").RequireAgentKey();
RegisterAgent.Map(agents);
Heartbeat.Map(agents);
ClaimJob.Map(agents);
SubmitResults.Map(agents);
SubmitServices.Map(agents);
CompleteJob.Map(agents);

await using (var scope = app.Services.CreateAsyncScope())
    await scope.ServiceProvider.GetRequiredService<NethraDbContext>().Database.MigrateAsync();

await app.RunAsync();
