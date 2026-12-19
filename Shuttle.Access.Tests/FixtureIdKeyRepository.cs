using Shuttle.Recall.SqlServer.Storage;

namespace Shuttle.Access.Tests;

public class FixtureIdKeyRepository : IIdKeyRepository
{
    private readonly Dictionary<string, Guid> _keys = new();

    public IReadOnlyDictionary<string, Guid> Keys => _keys;

    public Task AddAsync(Guid id, string key, CancellationToken cancellationToken = default)
    {
        _keys.Add(key, id);

        return Task.CompletedTask;
    }

    public ValueTask<bool> ContainsAsync(string key, CancellationToken cancellationToken = default)
    {
        return ValueTask.FromResult(_keys.ContainsKey(key));
    }

    public ValueTask<bool> ContainsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return ValueTask.FromResult(_keys.ContainsValue(id));
    }

    public ValueTask<Guid?> FindAsync(string key, CancellationToken cancellationToken = default)
    {
        return ValueTask.FromResult(_keys.TryGetValue(key, out var id) ? id : (Guid?)null);
    }

    public Task RekeyAsync(string key, string rekey, CancellationToken cancellationToken = default)
    {
        if (_keys.Remove(key, out var id))
        {
            _keys.Add(rekey, id);
        }

        return Task.CompletedTask;
    }

    public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        _keys.Remove(key);

        return Task.CompletedTask;
    }

    public Task RemoveAsync(Guid id, CancellationToken cancellationToken = default)
    {
        foreach (var key in _keys.Where(pair => pair.Value == id).Select(pair => pair.Key).ToList())
        {
            _keys.Remove(key);
        }

        return Task.CompletedTask;
    }
}
