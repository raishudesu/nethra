using Nethra.Infrastructure.Persistence;

namespace Nethra.Api.Features.WifiPasswords;

internal static class HelperCall
{
    /// <summary>Returns the answer, or the problem that tells the user what is wrong with the helper.</summary>
    public static async Task<(HelperAnswer? Answer, IResult? Problem)> AskAsync(
        NethraDbContext db, WifiHelper helper, HelperRequest request, CancellationToken ct)
    {
        var settings = await db.GetSettingsAsync(ct);
        if (!settings.WifiPasswordsEnabled)
            return (null, Conflict("Saved Wi-Fi passwords are turned off in the settings."));
        if (settings.WifiHelperKeyHash is null)
            return (null, Conflict("No helper is paired yet. Finish the installation first, see the settings."));
        if (helper.IsOutdated)
            return (null, Conflict("The helper does not fit this version of Nethra. Run its installer again."));
        if (!helper.IsConnected)
            return (null, Conflict("The helper does not answer. It runs only while you are signed in to Windows on the PC where you installed it."));
        return await helper.AskAsync(request, ct) is { } answer
            ? (answer, null)
            : (null, Conflict("The helper did not answer in time. Try again in a few seconds."));
    }

    private static IResult Conflict(string detail) => Results.Problem(detail, statusCode: StatusCodes.Status409Conflict);
}
