namespace HeritageTrail.Web.Application.Authentication;

/// <summary>
/// Limits password guessing: ten failed sign-ins for one account from one network address close that pair
/// for five minutes. The counters live in memory, so a restart clears them.
/// </summary>
/// <remarks>
/// The address is part of the key so that a stranger's failures cannot lock the administrator out elsewhere.
/// <see cref="Hosting.Authentication.VisitorAddress"/> finds it behind the web server.
/// </remarks>
public sealed class LoginThrottle(TimeProvider clock)
{
    public const int MaxFailures = 10;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    private readonly Dictionary<string, (int Count, DateTimeOffset Ends)> _attempts = new();
    private readonly object _gate = new();

    /// <summary>
    /// Counts one attempt before the password is checked, so parallel guesses cannot slip through together.
    /// Returns false when the limit is already reached.
    /// </summary>
    public bool TryBegin(string email, string? address)
    {
        var now = clock.GetUtcNow();
        var key = Key(email, address);
        lock (_gate)
        {
            // Expired rows are dropped only when the table grows; ordinary use never reaches this size.
            if (_attempts.Count > 1000)
                foreach (var old in _attempts.Where(row => row.Value.Ends <= now).Select(row => row.Key).ToList())
                    _attempts.Remove(old);

            var current = _attempts.TryGetValue(key, out var saved) && saved.Ends > now
                ? saved : (Count: 0, Ends: now + Window);
            if (current.Count >= MaxFailures) return false;
            _attempts[key] = (current.Count + 1, current.Ends);
            return true;
        }
    }

    /// <summary>A correct password clears the count for that account and address.</summary>
    public void Succeeded(string email, string? address)
    {
        lock (_gate) _attempts.Remove(Key(email, address));
    }

    // Same normalisation as AuthService, so changing the letter case does not open a new allowance.
    private static string Key(string email, string? address) => email.Trim().ToLowerInvariant() + "|" + address;
}
