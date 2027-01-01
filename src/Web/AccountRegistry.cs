using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace HealthDataCollector.Web;

/// <summary>Kennt alle Konten und lässt für jedes einen eigenen Abruf laufen.</summary>
internal sealed class AccountRegistry : BackgroundService
{
    private const int MaxNameLength = 40;

    private readonly string _root;
    private readonly AccountFactory _factory;
    private readonly Lock _lock = new();
    private readonly List<Task> _loops = [];
    private volatile IReadOnlyList<Account> _accounts;
    private CancellationToken? _stoppingToken;

    public AccountRegistry(CollectorOptions options, AccountFactory factory)
    {
        _root = options.AccountsDirectory;
        _factory = factory;
        PrivateDirectory.Ensure(_root);
        var folders = AccountFolder.ReadAll(_root);
        if (options.Demo && folders.Count == 0)
        {
            folders = [AccountFolder.Create(_root, "demo-1", "Demo 1", SourceKind.Google), AccountFolder.Create(_root, "demo-2", "Demo 2", SourceKind.Google)];
        }

        _accounts = [.. folders.Select(factory.Create)];
    }

    public IReadOnlyList<Account> All => _accounts;

    public Account? Find(string? id) => _accounts.FirstOrDefault(a => a.Id == id);

    /// <summary>Zwei Konten derselben Person würden dieselben Daten doppelt sammeln.</summary>
    public bool IsTaken(Account account, string sourceUserId) =>
        _accounts.Any(a => a != account && a.Kind == account.Kind && a.SourceUserId == sourceUserId);

    /// <returns>false, wenn der Name leer, zu lang oder schon vergeben ist.</returns>
    public bool TryAdd(string? name, SourceKind source, [NotNullWhen(true)] out Account? account)
    {
        account = null;
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length is 0 or > MaxNameLength || trimmed.Any(char.IsControl))
        {
            return false;
        }

        lock (_lock)
        {
            if (_accounts.Any(a => string.Equals(a.Name, trimmed, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            // Zufällige Kennung statt Name: Der Ordnername kann so keine Pfadzeichen enthalten.
            var id = RandomNumberGenerator.GetHexString(12, lowercase: true);
            account = _factory.Create(AccountFolder.Create(_root, id, trimmed, source));
            _accounts = [.. _accounts, account];
            if (_stoppingToken is { } stoppingToken)
            {
                _loops.Add(account.RunLoopAsync(stoppingToken));
            }

            return true;
        }
    }

    public override void Dispose()
    {
        foreach (var account in _accounts)
        {
            account.Dispose();
        }

        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        lock (_lock)
        {
            _stoppingToken = stoppingToken;
            _loops.AddRange(_accounts.Select(a => a.RunLoopAsync(stoppingToken)));
        }

        await Task.Delay(Timeout.Infinite, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        Task[] loops;
        lock (_lock)
        {
            loops = [.. _loops];
        }

        await Task.WhenAll(loops);
    }
}
