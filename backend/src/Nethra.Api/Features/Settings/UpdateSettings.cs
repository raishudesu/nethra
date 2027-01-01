using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Api.Hubs;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Settings;

public record UpdateSettingsRequest(
    [Range(10, 86400)] int QuickScanSeconds, [Range(10, 86400)] int FullScanSeconds, [Range(1, 100)] int OfflineThreshold,
    [Range(0, 8760)] int GoneAfterHours,
    bool ServiceInspectionEnabled, bool ConnectionMonitorEnabled);

public static class UpdateSettings
{
    public static void Map(RouteGroupBuilder api) => api.MapPut("/settings", HandleAsync);

    private static async Task<SettingsResponse> HandleAsync(
        UpdateSettingsRequest request, NethraDbContext db, IHubContext<NetworkHub> hub, ILogger<UpdateSettingsRequest> logger,
        CancellationToken ct)
    {
        var settings = await db.Settings.SingleAsync(ct);
        settings.QuickScanSeconds = request.QuickScanSeconds;
        settings.FullScanSeconds = request.FullScanSeconds;
        settings.OfflineThreshold = request.OfflineThreshold;
        settings.GoneAfterHours = request.GoneAfterHours;
        settings.ServiceInspectionEnabled = request.ServiceInspectionEnabled;
        settings.ConnectionMonitorEnabled = request.ConnectionMonitorEnabled;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Settings changed: {Settings}", request);
        await hub.NotifyChangedAsync();
        return new SettingsResponse(settings);
    }
}
