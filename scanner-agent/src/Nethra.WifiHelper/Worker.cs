using System.Net;

namespace Nethra.WifiHelper;

/// <summary>Waits for requests until it is stopped, or until the API no longer accepts the key.</summary>
internal sealed class Worker(NethraApi api, RequestHandler handler, Action<string> setStatus)
{
    internal TimeSpan PollPause { get; init; } = TimeSpan.FromMilliseconds(200);
    internal TimeSpan FirstRetryDelay { get; init; } = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(1);

    /// <summary>Returns when the feature was turned off in Nethra, or another helper was paired.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var delay = FirstRetryDelay;
        while (true)
        {
            try
            {
                var request = await api.GetNextAsync(cancellationToken);
                setStatus("Waiting for Nethra");
                if (request is not null)
                    await api.AnswerAsync(request.Id, Handle(request), cancellationToken);
                delay = FirstRetryDelay;
                await Task.Delay(PollPause, cancellationToken);
            }
            catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
            {
                return;
            }
            // Also after the PC slept, or while Nethra restarts.
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                setStatus("Cannot reach Nethra, trying again");
                await Task.Delay(delay, cancellationToken);
                delay = delay * 2 < MaxRetryDelay ? delay * 2 : MaxRetryDelay;
            }
        }
    }

    private HelperAnswer Handle(HelperRequest request)
    {
        try
        {
            return handler.Handle(request);
        }
        catch (Exception ex) when (ex is InvalidOperationException or DllNotFoundException)
        {
            return new HelperAnswer(Outcome.Failed);
        }
    }
}
