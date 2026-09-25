using System.Collections.Generic;

namespace LibreKO;

public enum LoadState { Missing, Loading, Ready, Failed }

public sealed class LoadingCache<T> where T : class
{
    private readonly Dictionary<string, T?> _done = new();
    private readonly HashSet<string> _loading = new();

    public IReadOnlyCollection<string> Loading => _loading;

    public LoadState State(string key, out T? value)
    {
        if (_done.TryGetValue(key, out value)) return value != null ? LoadState.Ready : LoadState.Failed;
        return _loading.Contains(key) ? LoadState.Loading : LoadState.Missing;
    }

    public bool Begin(string key) => !_done.ContainsKey(key) && _loading.Add(key);

    public void Finish(string key, T? value)
    {
        _loading.Remove(key);
        _done[key] = value;
    }
}
