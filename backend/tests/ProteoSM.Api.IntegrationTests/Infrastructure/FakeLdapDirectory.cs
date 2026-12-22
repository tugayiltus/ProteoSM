using ProteoSM.Application.Abstractions;

namespace ProteoSM.Api.IntegrationTests.Infrastructure;

/// <summary>An in-memory directory: entries answer to their user name or email (any case), with one password each.
/// An entry added for a provider exists only there; without a provider it exists in every directory.</summary>
public sealed class FakeLdapDirectory : ILdapDirectory
{
    private readonly List<(Guid? ProviderId, string UserName, string Email, string Password, LdapPerson Person)> _entries = [];
    private readonly System.Collections.Concurrent.ConcurrentQueue<Guid> _calledProviders = new();
    private int _bindAttempts;

    public bool IsDown { get; set; }

    public LdapTestResult TestResult { get; set; } = new(true, null);

    /// <summary>Password checks that reached the directory; a throttle must keep this at or under its limit.</summary>
    public int BindAttempts => _bindAttempts;

    /// <summary>The provider of every lookup and password check, in order.</summary>
    public IReadOnlyCollection<Guid> CalledProviders => _calledProviders;

    public void Reset()
    {
        _entries.Clear();
        _calledProviders.Clear();
        IsDown = false;
        TestResult = new(true, null);
        _bindAttempts = 0;
    }

    public LdapPerson Add(string userName, string email, string password, string firstName = "Ahmet", string lastName = "Yılmaz", Guid? providerId = null)
    {
        var person = new LdapPerson(Guid.NewGuid().ToString(), email, firstName, lastName);
        _entries.Add((providerId, userName, email, password, person));
        return person;
    }

    public Task<LdapEntryMatch> FindAsync(LdapConnectionSettings settings, string identifier, CancellationToken cancellationToken)
    {
        _calledProviders.Enqueue(settings.ProviderId);
        if (IsDown)
        {
            return Task.FromResult(new LdapEntryMatch(LdapStatus.Unavailable, null, null));
        }

        var entry = _entries.FirstOrDefault(e => IsIn(settings, e.ProviderId) &&
            (string.Equals(e.UserName, identifier, StringComparison.OrdinalIgnoreCase) || string.Equals(e.Email, identifier, StringComparison.OrdinalIgnoreCase)));
        return Task.FromResult(entry.Person is null
            ? new LdapEntryMatch(LdapStatus.NotFound, null, null)
            : new LdapEntryMatch(LdapStatus.Ok, "CN=" + entry.UserName, entry.Person));
    }

    public Task<LdapStatus> CheckPasswordAsync(LdapConnectionSettings settings, string distinguishedName, string password, CancellationToken cancellationToken)
    {
        _calledProviders.Enqueue(settings.ProviderId);
        Interlocked.Increment(ref _bindAttempts);
        var entry = _entries.FirstOrDefault(e => IsIn(settings, e.ProviderId) && "CN=" + e.UserName == distinguishedName);
        return Task.FromResult(entry.Password == password ? LdapStatus.Ok : LdapStatus.InvalidCredentials);
    }

    public Task<LdapTestResult> TestAsync(LdapConnectionSettings settings, CancellationToken cancellationToken) => Task.FromResult(TestResult);

    private static bool IsIn(LdapConnectionSettings settings, Guid? providerId) => providerId is null || providerId == settings.ProviderId;
}
