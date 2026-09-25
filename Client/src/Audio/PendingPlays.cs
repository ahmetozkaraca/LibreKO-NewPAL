using System.Collections.Generic;

namespace LibreKO;

public sealed class PendingPlays<T>
{
    public const double FreshSeconds = 0.15;
    public const int Capacity = 16;

    private readonly List<(string File, T Play, double At)> _plays = new();

    public int Count => _plays.Count;

    public bool Add(string file, T play, double now)
    {
        Expire(now);
        if (_plays.Count >= Capacity) return false;
        _plays.Add((file, play, now));
        return true;
    }

    public void Take(string file, double now, List<T> fresh) => Keep(file, now, fresh);

    public void Expire(double now) => Keep(null, now, null);

    private void Keep(string? taken, double now, List<T>? fresh)
    {
        int kept = 0;
        for (int i = 0; i < _plays.Count; i++)
        {
            var play = _plays[i];
            bool isFresh = now - play.At <= FreshSeconds;
            if (play.File == taken)
            {
                if (isFresh) fresh!.Add(play.Play);
                continue;
            }
            if (isFresh) _plays[kept++] = play;
        }
        _plays.RemoveRange(kept, _plays.Count - kept);
    }
}
