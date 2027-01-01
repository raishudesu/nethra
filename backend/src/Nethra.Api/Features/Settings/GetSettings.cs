using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.Settings;

public record SettingsResponse(
    int QuickScanSeconds, int FullScanSeconds, int OfflineThreshold, int GoneAfterHours, bool ServiceInspectionEnabled,
    bool ConnectionMonitorEnabled, int SpeedTestHours, int HistoryDays)
{
    public SettingsResponse(Domain.Entities.Settings settings) : this(
        settings.QuickScanSeconds, settings.FullScanSeconds, settings.OfflineThreshold, settings.GoneAfterHours, settings.ServiceInspectionEnabled,
        settings.ConnectionMonitorEnabled, settings.SpeedTestHours, settings.HistoryDays)
    {
    }
}

public static class GetSettings
{
    public static void Map(RouteGroupBuilder api) => api.MapGet("/settings", HandleAsync);

    /// <summary>Stores the values of the environment when there are no settings yet.</summary>
    public static async Task CreateMissingAsync(NethraDbContext db, NethraOptions options)
    {
        if (await db.Settings.AnyAsync())
            return;

        db.Settings.Add(new Domain.Entities.Settings
        {
            QuickScanSeconds = options.QuickScanSeconds,
            FullScanSeconds = options.FullScanSeconds,
            ServiceInspectionEnabled = options.ServiceInspectionEnabled,
        });
        await db.SaveChangesAsync();
    }

    private static async Task<SettingsResponse> HandleAsync(NethraDbContext db, CancellationToken ct) =>
        new(await db.GetSettingsAsync(ct));
}
