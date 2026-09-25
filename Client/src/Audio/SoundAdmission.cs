using System.Collections.Generic;

namespace LibreKO;

public sealed class SoundAdmission
{
    public const double MinRepeatSeconds = 0.05;
    public const int StartsPerFrame = 3;

    private readonly Dictionary<int, int> _live = new();
    private readonly Dictionary<int, double> _lastStart = new();
    private int _startsThisFrame;

    public void BeginFrame() => _startsThisFrame = 0;

    public bool Admit(int soundId, int cap, double now)
    {
        _live.TryGetValue(soundId, out int live);
        if (live >= cap || _startsThisFrame >= StartsPerFrame) return false;
        if (_lastStart.TryGetValue(soundId, out double last) && now - last < MinRepeatSeconds) return false;
        _live[soundId] = live + 1;
        _lastStart[soundId] = now;
        _startsThisFrame++;
        return true;
    }

    public void Release(int soundId)
    {
        if (_live.TryGetValue(soundId, out int live) && live > 0) _live[soundId] = live - 1;
    }
}
