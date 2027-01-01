using Microsoft.Extensions.Options;
using Nethra.ScannerAgent;

var scanOnce = args.Contains("--scan-once");

// A Windows service starts in System32, so the settings are always read from the program folder.
var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { ContentRootPath = AppContext.BaseDirectory });
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true);
builder.Configuration.AddEnvironmentVariables();
builder.Services.AddWindowsService(options => options.ServiceName = "Nethra Scanner Agent");
builder.Services.Configure<AgentOptions>(builder.Configuration.GetSection("Nethra"));
builder.Services.AddSingleton<INetworkScanner, NetworkScanner>();
builder.Services.AddSingleton(services => NethraApi.Create(
    services.GetRequiredService<IOptions<AgentOptions>>().Value,
    // A redirect would forward the agent key to another host.
    new SocketsHttpHandler { AllowAutoRedirect = false }));
if (!scanOnce)
    builder.Services.AddHostedService<AgentWorker>();

using var host = builder.Build();
var logger = host.Services.GetRequiredService<ILogger<Program>>();

if (scanOnce)
{
    var scanner = host.Services.GetRequiredService<INetworkScanner>();
    try
    {
        var network = scanner.Detect();
        Console.WriteLine($"Scanning {network.Subnet} on '{network.Name}', gateway {network.Gateway} ({network.GatewayMac ?? "MAC unknown"})");
        var devices = await scanner.ScanAsync(network, ScanType.Full, null, CancellationToken.None);
        Console.WriteLine($"{"IP",-16}{"MAC",-19}{"Hostname",-40}Sources");
        foreach (var device in devices)
        {
            Console.WriteLine($"{device.IpAddress,-16}{device.MacAddress,-19}{device.Hostname ?? "-",-40}{string.Join(", ", device.DiscoverySources)}");
            if (device.Advertised is { } advertised)
                Console.WriteLine($"{"",-16}Name: {advertised.Name ?? "-"} | Model: {advertised.Model ?? "-"} | Manufacturer: {advertised.Manufacturer ?? "-"} | Services: {string.Join(", ", advertised.Services)}");
        }
        Console.WriteLine($"{devices.Count} devices");
        return 0;
    }
    catch (Exception ex) when (ex is NoUsableNetworkException or InvalidOperationException)
    {
        logger.LogError("{Message}", ex.Message);
        return 1;
    }
}

var options = host.Services.GetRequiredService<IOptions<AgentOptions>>().Value;
if (options.Validate() is { } problem)
{
    logger.LogCritical("{Problem}", problem);
    return 1;
}

using var instance = SingleInstance.TryAcquire(options.ApiUrl);
if (instance is null)
{
    logger.LogCritical("Another scanner agent on this PC already works for {ApiUrl}. Stop the console window or the Windows service first.", options.ApiUrl);
    return 1;
}

await host.RunAsync();
return 0;
