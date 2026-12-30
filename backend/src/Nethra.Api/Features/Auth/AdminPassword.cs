using System.Security.Cryptography;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace Nethra.Api.Features.Auth;

public enum PasswordCheck { Correct, Wrong, Blocked }

public sealed class AdminPassword(IOptions<NethraOptions> options, ILogger<AdminPassword> logger) : IDisposable
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private readonly Lock _lock = new();
    private readonly SlidingWindowRateLimiter _failures = new(new SlidingWindowRateLimiterOptions
    {
        PermitLimit = 10, Window = Window, SegmentsPerWindow = 60,
    });

    /// <summary>
    /// Stored in every session, so a new password ends the old ones. Slow to derive on purpose: whoever gets
    /// hold of the encryption keys and a cookie still cannot guess the password quickly.
    /// </summary>
    public string Stamp { get; } = Convert.ToBase64String(
        Rfc2898DeriveBytes.Pbkdf2(options.Value.AdminPassword, "nethra-session-stamp"u8, 600_000, HashAlgorithmName.SHA256, 32));

    public PasswordCheck Check(string password)
    {
        // One at a time, so parallel guesses cannot all pass the limit before the first failure is counted.
        lock (_lock)
        {
            // Zero permits only asks whether one is left. A correct password must not use one up.
            if (!_failures.AttemptAcquire(0).IsAcquired)
                return PasswordCheck.Blocked;

            if (Secret.Matches(password, options.Value.AdminPassword))
            {
                logger.LogInformation("Sign-in succeeded.");
                return PasswordCheck.Correct;
            }

            _failures.AttemptAcquire();
            logger.LogWarning("Sign-in failed: wrong password.");
            return PasswordCheck.Wrong;
        }
    }

    public void Dispose() => _failures.Dispose();
}
