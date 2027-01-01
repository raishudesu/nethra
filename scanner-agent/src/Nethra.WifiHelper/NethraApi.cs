using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nethra.WifiHelper;

/// <summary>The three calls to the API. The helper only calls out and never listens.</summary>
internal sealed class NethraApi(HttpClient http)
{
    private const int Protocol = 1;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static HttpClient CreateClient(Uri api, string? key = null)
    {
        var http = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(api, "/api/v1/helper/"), Timeout = TimeSpan.FromSeconds(15),
        };
        if (key is not null)
            http.DefaultRequestHeaders.Add("X-Helper-Key", key);
        return http;
    }

    /// <summary>Returns the key, or null when the code was refused.</summary>
    public async Task<string?> PairAsync(string code)
    {
        using var response = await http.PostAsJsonAsync("pair", new { code }, Json);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            return null;
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PairResponse>(Json))!.Key;
    }

    /// <summary>The API holds this call for some seconds until there is something to do.</summary>
    public async Task<HelperRequest?> GetNextAsync(CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync($"requests/next?protocol={Protocol}", cancellationToken);
        response.EnsureSuccessStatusCode();
        return response.StatusCode == HttpStatusCode.NoContent ? null : await response.Content.ReadFromJsonAsync<HelperRequest>(Json, cancellationToken);
    }

    public async Task AnswerAsync(Guid id, HelperAnswer answer, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync($"requests/{id}/answer", answer, Json, cancellationToken);
        // Nobody waits any more. The user has seen a message about it.
        if (response.StatusCode != HttpStatusCode.Conflict)
            response.EnsureSuccessStatusCode();
    }

    private sealed record PairResponse(string Key);
}
