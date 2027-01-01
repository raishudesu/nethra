using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Api.Hubs;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Settings;

public record UpdateSettingsRequest(
    [Range(10, 86400)] int QuickScanSeconds, [Range(10, 86400)] int FullScanSeconds, [Range(1, 100)] int OfflineThreshold,
    [Range(0, 8760)] int GoneAfterHours,
    bool ServiceInspectionEnabled, bool ConnectionMonitorEnabled,
    // Nothing between 0 and 90 days, because the alerts and charts look back up to 30 days.
    [AllowedValues(0, 6, 12, 24, 168)] int SpeedTestHours, [AllowedValues(0, 90, 180, 365)] int HistoryDays);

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
        settings.SpeedTestHours = request.SpeedTestHours;
        settings.HistoryDays = request.HistoryDays;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Settings changed: {Settings}", request);
        await hub.NotifyChangedAsync();
        return new SettingsResponse(settings);
    }
}
