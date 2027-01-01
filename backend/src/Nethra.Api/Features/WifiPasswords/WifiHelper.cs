using System.Security.Cryptography;

namespace Nethra.Api.Features.WifiPasswords;

public enum HelperRequestKind { List, Show }

/// <param name="PublicKey">The one-time key of the browser. The helper encrypts the password for it, so the API never sees the password.</param>
public record HelperRequest(Guid Id, HelperRequestKind Kind, Guid? NetworkId = null, string? PublicKey = null);

public enum HelperOutcome { Done, NoPassword, NotReadable, Enterprise, UnknownNetwork, TooMany, Failed }

/// <param name="Ssid">The exact name, or null when it is no plain text. A QR code with a changed name would not work.</param>
public record SavedNetwork(Guid Id, string? Name, string? Ssid, SavedNetworkSecurity Security, bool IsHidden);

public enum SavedNetworkSecurity { Unknown, Open, EnhancedOpen, Wep, Wpa, Wpa2, Wpa3, Enterprise }

public record HelperAnswer(HelperOutcome Outcome, List<SavedNetwork>? Networks = null, string? EncryptedPassword = null);

/// <summary>
/// Connects a waiting browser to the helper program. An answer goes straight to the request that waits for it and is kept nowhere,
/// so it can be read once at most.
/// </summary>
public sealed class WifiHelper(TimeProvider clock, IHostApplicationLifetime lifetime)
{
    /// <summary>The form of the requests. A helper that speaks another one must be installed again.</summary>
    public const int Protocol = 1;
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);

    // Longer than one poll, with room for a slow answer.
    private static readonly TimeSpan ConnectedWindow = TimeSpan.FromSeconds(15);

    private readonly Lock _lock = new();
    private string? _codeHash;
    private DateTimeOffset _codeExpiresAt;
    private DateTimeOffset? _lastPollAt;
    private int _protocol;
    private HelperRequest? _request;
    private bool _isTaken;
    private int _pairing;
    private TaskCompletionSource<HelperAnswer>? _answer;
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>How long a poll of the helper waits for a request.</summary>
    public TimeSpan HoldTime { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>How long a browser waits for the helper. Less than the 15 seconds after which the dashboard gives up.</summary>
    public TimeSpan AnswerTime { get; set; } = TimeSpan.FromSeconds(8);

    public bool IsConnected { get { lock (_lock) return HasPolled && _protocol == Protocol; } }
    public bool IsOutdated { get { lock (_lock) return HasPolled && _protocol != Protocol; } }
    private bool HasPolled => clock.GetUtcNow() - _lastPollAt < ConnectedWindow;

    /// <summary>Ends everything of the helper so far. The code has 128 random bits, so guessing needs no limit.</summary>
    public (string Code, DateTimeOffset ExpiresAt) CreateCode()
    {
        lock (_lock)
        {
            Reset();
            var code = string.Join('-', RandomNumberGenerator.GetHexString(32).Chunk(4).Select(part => new string(part)));
            _codeHash = Secret.ToHash(code);
            _codeExpiresAt = clock.GetUtcNow() + CodeLifetime;
            return (code, _codeExpiresAt);
        }
    }

    /// <summary>Returns whether the code is right. It works once.</summary>
    public bool TryUseCode(string code)
    {
        lock (_lock)
        {
            if (_codeHash is null || clock.GetUtcNow() >= _codeExpiresAt || !Secret.Matches(Secret.ToHash(code), _codeHash))
                return false;
            _codeHash = null;
            return true;
        }
    }

    /// <summary>Forgets the code and the helper, and ends a request that waits.</summary>
    public void Reset()
    {
        lock (_lock)
        {
            _codeHash = null;
            _lastPollAt = null;
            _answer?.TrySetResult(new HelperAnswer(HelperOutcome.Failed));
            (_request, _answer) = (null, null);
            _pairing++;
            Signal();
        }
    }

    /// <summary>Returns null when the helper does not answer, or when another request is still waiting.</summary>
    public async Task<HelperAnswer?> AskAsync(HelperRequest request, CancellationToken ct)
    {
        var answer = new TaskCompletionSource<HelperAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_lock)
        {
            if (_request is not null)
                return null;
            (_request, _answer, _isTaken) = (request, answer, false);
            Signal();
        }

        try
        {
            return await answer.Task.WaitAsync(AnswerTime, ct);
        }
        catch (TimeoutException)
        {
            return null;
        }
        finally
        {
            lock (_lock)
            {
                if (_request == request)
                    (_request, _answer) = (null, null);
            }
        }
    }

    /// <summary>Hands the waiting request to the helper, or returns null when none comes within <see cref="HoldTime"/>.</summary>
    public async Task<HelperRequest?> ClaimAsync(int protocol, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct, lifetime.ApplicationStopping);
        limit.CancelAfter(HoldTime);
        int pairing;
        lock (_lock)
            (_lastPollAt, _protocol, pairing) = (clock.GetUtcNow(), protocol, _pairing);
        while (true)
        {
            Task changed;
            lock (_lock)
            {
                // This helper lost its key while it waited.
                if (pairing != _pairing)
                    return null;
                if (_request is not null && !_isTaken && protocol == Protocol && !ct.IsCancellationRequested)
                {
                    _isTaken = true;
                    return _request;
                }
                changed = _changed.Task;
            }

            try
            {
                await changed.WaitAsync(limit.Token);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }
    }

    /// <summary>Returns false when nobody waits for this answer any more.</summary>
    public bool TryAnswer(Guid id, HelperAnswer answer)
    {
        lock (_lock)
            return _request?.Id == id && _isTaken && _answer!.TrySetResult(answer);
    }

    private void Signal()
    {
        _changed.SetResult();
        _changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
