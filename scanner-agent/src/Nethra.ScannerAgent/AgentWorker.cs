using System.Net;

namespace Nethra.ScannerAgent;

public sealed class AgentWorker(NethraApi api, INetworkScanner scanner, ILogger<AgentWorker> logger) : BackgroundService
{
    internal TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(3);
    internal TimeSpan HeartbeatInterval { get; init; } = TimeSpan.FromSeconds(10);
    internal TimeSpan ConnectionInterval { get; init; } = TimeSpan.FromSeconds(30);
    // Only between two polls. The API answers a poll as soon as there is a request.
    internal TimeSpan ToolInterval { get; init; } = TimeSpan.FromMilliseconds(200);
    internal TimeSpan ToolTimeout { get; init; } = TimeSpan.FromSeconds(15);
    internal TimeSpan FirstRetryDelay { get; init; } = TimeSpan.FromSeconds(1);
    internal TimeSpan BadKeyRetryDelay { get; init; } = TimeSpan.FromMinutes(1);

    // Two hours. The oldest samples go first, because the newest ones tell whether the connection works now.
    internal const int MaxBufferedSamples = 240;

    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan JobLease = TimeSpan.FromSeconds(60);
    // Twice what a sample takes when nothing answers.
    private static readonly TimeSpan MaxSampleTime = TimeSpan.FromSeconds(10);

    private Registration? _registration;
    private volatile ActiveJob? _activeJob;
    private volatile bool _monitorConnection;
    private volatile bool _toolRequests;
    private string? _lastProblem;

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(RunJobsAsync(stoppingToken), SendHeartbeatsAsync(stoppingToken), MonitorConnectionAsync(stoppingToken), RunToolsAsync(stoppingToken));

    private async Task RunJobsAsync(CancellationToken stoppingToken)
    {
        var failures = 0;
        while (true)
        {
            var delay = PollInterval;
            try
            {
                var registration = await EnsureRegisteredAsync(stoppingToken);
                if (await api.GetNextJobAsync(registration.AgentId, stoppingToken) is { } job)
                    await RunJobAsync(registration, job, stoppingToken);

                failures = 0;
                if (_lastProblem is not null)
                    logger.LogInformation("The agent is working again");
                _lastProblem = null;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
            catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
            {
                logger.LogInformation("The API does not know this agent, so it registers again");
                Volatile.Write(ref _registration, null);
            }
            catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
            {
                Volatile.Write(ref _registration, null);
                ReportProblem("The API rejected the agent key. Nethra:AgentApiKey must equal AGENT_API_KEY of the API.", LogLevel.Error);
                delay = BadKeyRetryDelay;
            }
            catch (NoUsableNetworkException ex)
            {
                Volatile.Write(ref _registration, null);
                ReportProblem(ex.Message, LogLevel.Warning);
                delay = RetryDelay(failures++);
            }
            catch (Exception ex)
            {
                ReportProblem(ex.Message, LogLevel.Warning);
                logger.LogDebug(ex, "Agent cycle failed");
                delay = RetryDelay(failures++);
            }
            await Task.Delay(delay, stoppingToken);
        }
    }

    private async Task<Registration> EnsureRegisteredAsync(CancellationToken stoppingToken)
    {
        var network = scanner.Detect();
        if (Volatile.Read(ref _registration) is { } current && current.Network == network)
            return current;

        Volatile.Write(ref _registration, null);
        var agentId = await api.RegisterAsync(Environment.MachineName, network, stoppingToken);
        ReadSwitches(await api.HeartbeatAsync(agentId, null, stoppingToken));
        var registration = new Registration(agentId, network);
        Volatile.Write(ref _registration, registration);
        logger.LogInformation("Registered for {Subnet} on adapter {Adapter}", network.Subnet, network.Name);
        return registration;
    }

    private async Task RunJobAsync(Registration registration, ScanJob job, CancellationToken stoppingToken)
    {
        logger.LogInformation("Scan {ScanId} started: {ScanType}, attempt {Attempt}", job.ScanId, job.ScanType, job.Attempt);
        // Not disposed, because a late heartbeat answer can still cancel it.
        var cancelledByApi = new CancellationTokenSource();
        _activeJob = new ActiveJob(job.ScanId, job.ScanType, cancelledByApi);
        try
        {
            string? error;
            try
            {
                error = await ScanAndSubmitAsync(registration, job, cancelledByApi.Token, stoppingToken);
            }
            catch (OperationCanceledException) when (cancelledByApi.IsCancellationRequested && !stoppingToken.IsCancellationRequested)
            {
                // The API has already closed this scan, so there is nothing to complete.
                logger.LogInformation("Scan {ScanId} was cancelled", job.ScanId);
                return;
            }

            using var completion = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            completion.CancelAfter(JobLease);
            await RetryAsync(token => api.CompleteAsync(registration.AgentId, job, error, token), completion.Token);
            if (error is null)
                logger.LogInformation("Scan {ScanId} completed", job.ScanId);
            else
                logger.LogWarning("Scan {ScanId} failed: {Error}", job.ScanId, error);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Conflict)
        {
            logger.LogWarning("The API no longer accepts scan {ScanId}: {Message}", job.ScanId, ex.Message);
        }
        finally
        {
            _activeJob = null;
        }
    }

    /// <summary>Returns null on success, else the reason to report to the API.</summary>
    private async Task<string?> ScanAndSubmitAsync(Registration registration, ScanJob job, CancellationToken cancelledByApi, CancellationToken stoppingToken)
    {
        var network = registration.Network;
        if (job.Subnet != network.Subnet.ToString())
            return $"The scan is for {job.Subnet}, but this agent is on {network.Subnet}.";

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancelledByApi, stoppingToken);
        try
        {
            limit.CancelAfter(TimeSpan.FromSeconds(job.TimeoutSeconds));
            switch (job.ScanType)
            {
                case nameof(ScanType.Quick):
                    return await DiscoverAsync(ScanType.Quick);
                case nameof(ScanType.Full):
                    return await DiscoverAsync(ScanType.Full);
                case "Services" when job.Target is { } target:
                    return await InspectAsync(target);
                case "Services":
                    return "The API sent no target for the port check.";
                case "SpeedTest":
                    return await MeasureSpeedAsync();
                default:
                    return $"This agent does not know the scan type '{job.ScanType}'. It may be older than the API.";
            }
        }
        catch (OperationCanceledException) when (!cancelledByApi.IsCancellationRequested && !stoppingToken.IsCancellationRequested)
        {
            return $"The scan did not finish within {job.TimeoutSeconds} seconds.";
        }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.NotFound or HttpStatusCode.Unauthorized)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "Scan {ScanId} threw", job.ScanId);
            return ex.Message;
        }

        async Task<string?> DiscoverAsync(ScanType type)
        {
            var devices = await scanner.ScanAsync(network, type, job.Sources, limit.Token);
            return await SubmitAsync($"{devices.Count} devices", (observedAt, token) => api.SubmitResultsAsync(registration.AgentId, job, observedAt, devices, token));
        }

        async Task<string?> InspectAsync(ScanTarget target)
        {
            var ports = await scanner.InspectAsync(network, target, limit.Token);
            return await SubmitAsync($"{ports.Count} open ports", (observedAt, token) => api.SubmitServicesAsync(registration.AgentId, job, observedAt, target.MacAddress, ports, token));
        }

        async Task<string?> MeasureSpeedAsync()
        {
            var speed = await scanner.MeasureSpeedAsync(limit.Token);
            return await SubmitAsync($"{speed.DownloadMbps:F0} Mbps down, {speed.UploadMbps:F0} Mbps up", (observedAt, token) => api.SubmitSpeedAsync(registration.AgentId, job, observedAt, speed, token));
        }

        async Task<string?> SubmitAsync(string summary, Func<DateTime, CancellationToken, Task> submit)
        {
            var observedAt = DateTime.UtcNow;
            if (scanner.Detect() != network)
                return "The network changed during the scan.";

            await RetryAsync(token => submit(observedAt, token), limit.Token);
            logger.LogInformation("Scan {ScanId} reported {Summary}", job.ScanId, summary);
            return null;
        }
    }

    private async Task SendHeartbeatsAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(HeartbeatInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (Volatile.Read(ref _registration) is not { } registration)
                continue;

            var job = _activeJob;
            try
            {
                var answer = await api.HeartbeatAsync(registration.AgentId, job?.ScanId, stoppingToken);
                ReadSwitches(answer);
                if (answer.CancelCurrentScan)
                    job?.Cancellation.Cancel();
            }
            catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
            {
                Interlocked.CompareExchange(ref _registration, null, registration);
                job?.Cancellation.Cancel();
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                // The job loop meets the same problem and reports it.
                logger.LogDebug(ex, "Heartbeat failed");
            }
        }
    }

    private void ReadSwitches(NethraApi.HeartbeatResponse answer)
    {
        _monitorConnection = answer.MonitorConnection;
        _toolRequests = answer.ToolRequests;
    }

    /// <summary>Has its own loop, because a user waits for the result and a scan can take a minute.</summary>
    private async Task RunToolsAsync(CancellationToken stoppingToken)
    {
        while (true)
        {
            var delay = PollInterval;
            try
            {
                if (_toolRequests && Volatile.Read(ref _registration) is { } registration)
                {
                    if (await api.GetNextToolAsync(registration.AgentId, stoppingToken) is { } request)
                        await api.SubmitToolAsync(registration.AgentId, request.Id, await RunToolAsync(registration.Network, request, stoppingToken), stoppingToken);
                    delay = ToolInterval;
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                // The job loop meets the same problem and reports it. A lost result is not sent again: the user has seen a timeout.
                logger.LogDebug(ex, "The tool requests could not be handled");
            }
            await Task.Delay(delay, stoppingToken);
        }
    }

    private async Task<ToolResult> RunToolAsync(LocalNetwork network, ToolRequest request, CancellationToken stoppingToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        limit.CancelAfter(ToolTimeout);
        try
        {
            var result = await scanner.RunToolAsync(network, request, limit.Token);
            logger.LogInformation("Tool {Tool} finished for {Target}", request.Type, request.Target);
            return result;
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            var error = ex is OperationCanceledException ? $"The tool did not finish within {ToolTimeout.TotalSeconds:F0} seconds." : ex.Message;
            logger.LogWarning("Tool {Tool} failed for {Target}: {Error}", request.Type, request.Target, error);
            return new ToolResult(error);
        }
    }

    /// <summary>Has its own loop, so that a long scan leaves no hole in the samples and a slow sample delays nothing else.</summary>
    private async Task MonitorConnectionAsync(CancellationToken stoppingToken)
    {
        var samples = new Queue<ConnectionSample>();
        LocalNetwork? measured = null;
        using var timer = new PeriodicTimer(ConnectionInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (!_monitorConnection)
            {
                samples.Clear();
                continue;
            }
            if (Volatile.Read(ref _registration) is not { } registration)
                continue;
            // Samples of one network must not be stored for another.
            if (registration.Network != measured)
                samples.Clear();
            measured = registration.Network;

            try
            {
                if (await MeasureConnectionAsync(registration.Network, stoppingToken) is { } sample)
                    samples.Enqueue(sample);
                if (samples.Count > MaxBufferedSamples)
                    samples.Dequeue();
                if (samples.Count == 0)
                    continue;

                await api.SubmitConnectionAsync(registration.AgentId, samples, stoppingToken);
                samples.Clear();
            }
            catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.BadRequest)
            {
                logger.LogWarning("The API refused {Count} connection samples: {Message}", samples.Count, ex.Message);
                samples.Clear();
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                // The samples stay for the next time. The job loop meets the same problem and reports it.
                logger.LogDebug(ex, "The connection samples could not be sent");
            }
        }
    }

    /// <summary>Returns null when the sample would say nothing about the connection.</summary>
    private async Task<ConnectionSample?> MeasureConnectionAsync(LocalNetwork network, CancellationToken stoppingToken)
    {
        // A speed test fills the line, which looks like a bad connection.
        if (_activeJob is { ScanType: "SpeedTest" })
            return null;
        var sample = await scanner.MeasureConnectionAsync(network, stoppingToken);
        if (_activeJob is { ScanType: "SpeedTest" })
            return null;
        // The PC slept during the sample, so its times include the sleep.
        if (DateTime.UtcNow - sample.MeasuredAt > MaxSampleTime)
            return null;
        if (sample.InternetMs is not null)
            return sample;

        try
        {
            // Without this PC on the network, nobody knows how the connection is. Detecting can block for 3 seconds.
            var current = await Task.Factory.StartNew(scanner.Detect, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            return current == network ? sample : null;
        }
        catch (NoUsableNetworkException)
        {
            return null;
        }
    }

    private async Task RetryAsync(Func<CancellationToken, Task> send, CancellationToken cancellationToken)
    {
        for (var failures = 0; ; failures++)
        {
            try
            {
                await send(cancellationToken);
                return;
            }
            catch (HttpRequestException ex) when (ex.StatusCode is null or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError)
            {
                logger.LogWarning("Sending to the API failed and is tried again: {Message}", ex.Message);
                await Task.Delay(RetryDelay(failures), cancellationToken);
            }
        }
    }

    private TimeSpan RetryDelay(int failures)
    {
        var delay = FirstRetryDelay * Math.Pow(2, Math.Min(failures, 10));
        return delay < MaxRetryDelay ? delay : MaxRetryDelay;
    }

    private void ReportProblem(string message, LogLevel level)
    {
        // The same problem is logged once, not on every retry.
        if (message != _lastProblem)
            logger.Log(level, "{Problem}", message);
        _lastProblem = message;
    }

    private sealed record Registration(Guid AgentId, LocalNetwork Network);

    private sealed record ActiveJob(Guid ScanId, string ScanType, CancellationTokenSource Cancellation);
}
