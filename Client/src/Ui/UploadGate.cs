using System;

namespace LibreKO;

public sealed class UploadGate
{
    private float[] _last = Array.Empty<float>();
    private int _length = -1;

    public bool Changed(ReadOnlySpan<float> data)
    {
        if (data.Length == _length && data.SequenceEqual(_last.AsSpan(0, _length))) return false;
        if (_last.Length < data.Length) _last = new float[data.Length];
        data.CopyTo(_last);
        _length = data.Length;
        return true;
    }

    public void Invalidate() => _length = -1;
}
