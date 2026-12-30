using Microsoft.AspNetCore.SignalR;

namespace Nethra.Api.Hubs;

public class NetworkHub : Hub;

public static class NetworkHubExtensions
{
    /// <summary>Tells every dashboard to refetch. Call only after the change is committed.</summary>
    public static Task NotifyChangedAsync(this IHubContext<NetworkHub> hub) => hub.Clients.All.SendAsync("changed");
}
