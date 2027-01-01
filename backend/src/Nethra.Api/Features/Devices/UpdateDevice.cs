using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nethra.Infrastructure.Persistence;
using Nethra.Api.Hubs;

namespace Nethra.Api.Features.Devices;

public class UpdateDeviceRequest
{
    // The setters run only for properties in the body, which tells an absent property from a null one.
    [MaxLength(100)]
    public string? FriendlyName { get; set { field = value; HasFriendlyName = true; } }

    [MaxLength(50)]
    public string? DeviceType { get; set { field = value; HasDeviceType = true; } }

    [MaxLength(1000)]
    public string? Note { get; set { field = value; HasNote = true; } }

    public List<string>? Tags { get; set { field = value; HasTags = true; } }

    internal bool HasFriendlyName { get; private set; }
    internal bool HasDeviceType { get; private set; }
    internal bool HasNote { get; private set; }
    internal bool HasTags { get; private set; }
}

public static class UpdateDevice
{
    private const int MaxTags = 10;
    private const int MaxTagLength = 30;

    public static void Map(RouteGroupBuilder api) =>
        api.MapPatch("/devices/{id:guid}", HandleAsync).Produces<DeviceDetailResponse>();

    private static async Task<IResult> HandleAsync(
        Guid id, UpdateDeviceRequest request, NethraDbContext db, IHubContext<NetworkHub> hub, CancellationToken ct)
    {
        // The JSON reader does not reject null items in a list.
        var tags = (request.Tags ?? []).Select(t => t?.Trim() ?? "").Where(t => t != "").DistinctBy(t => t.ToLowerInvariant()).ToList();
        // The dashboard separates tags with commas.
        if (tags.Count > MaxTags || tags.Any(t => t.Length > MaxTagLength || t.Any(c => c == ',' || char.IsControl(c))))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["tags"] = [$"Use at most {MaxTags} tags of at most {MaxTagLength} characters, without commas."],
            });
        }

        if (await db.Devices.FindAsync([id], ct) is { } device)
        {
            if (request.HasFriendlyName)
                device.FriendlyName = Clean(request.FriendlyName);
            if (request.HasDeviceType)
                device.DeviceType = Clean(request.DeviceType);
            if (request.HasNote)
                device.Note = Clean(request.Note);
            if (request.HasTags)
                device.Tags = tags;

            await db.SaveChangesAsync(ct);
            await hub.NotifyChangedAsync();
        }

        return await DeviceDetailResponse.GetAsync(db, id, ct);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
