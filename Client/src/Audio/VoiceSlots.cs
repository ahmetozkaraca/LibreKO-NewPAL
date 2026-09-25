using System.Collections.Generic;

namespace LibreKO;

public sealed class VoiceSlots
{
    public const int Idle = 0;

    private readonly List<int> _sound = new();
    private readonly List<double> _until = new();

    public int Count => _sound.Count;

    public int Add()
    {
        _sound.Add(Idle);
        _until.Add(0);
        return _sound.Count - 1;
    }

    public int Take(double now, SoundAdmission admission)
    {
        for (int i = 0; i < _sound.Count; i++)
        {
            if (_sound[i] == Idle) return i;
            if (now < _until[i]) continue;
            admission.Release(Free(i));
            return i;
        }
        return -1;
    }

    public void Occupy(int slot, int soundId, double until)
    {
        _sound[slot] = soundId;
        _until[slot] = until;
    }

    public int Free(int slot)
    {
        int soundId = _sound[slot];
        _sound[slot] = Idle;
        return soundId;
    }
}
