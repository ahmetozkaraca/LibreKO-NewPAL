using System;
using System.Collections.Generic;

namespace LibreKO;

public sealed class PendingLoads
{
    private readonly List<string> _keys = new();

    public int Count => _keys.Count;

    public void Add(string key) => _keys.Add(key);

    public bool TakeFinished(Func<string, bool> finished, Action<string> take, Func<bool> stop)
    {
        bool took = false;
        for (int i = _keys.Count - 1; i >= 0; i--)
        {
            string key = _keys[i];
            if (!finished(key)) continue;
            _keys.RemoveAt(i);
            took = true;
            take(key);
            if (stop()) break;
        }
        return took;
    }
}
