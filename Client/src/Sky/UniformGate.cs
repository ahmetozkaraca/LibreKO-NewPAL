using Godot;

namespace LibreKO;

public sealed class UniformGate
{
    private readonly Vector4[] _pushed;
    private readonly bool[] _seen;
    private readonly double _interval;
    private readonly float _jump;
    private double _lastTick = double.NegativeInfinity;
    private bool _due;

    public UniformGate(int slots, double interval, float jump)
    {
        _pushed = new Vector4[slots];
        _seen = new bool[slots];
        _interval = interval;
        _jump = jump;
    }

    public bool Due => _due;

    public void BeginFrame(double now, bool urgent = false)
    {
        bool elapsed = now - _lastTick >= _interval;
        if (elapsed) _lastTick = now;
        _due = elapsed || urgent;
    }

    public bool Offer(int slot, Vector4 value, float epsilon)
    {
        float change = _seen[slot] ? MaxDelta(_pushed[slot], value) : float.PositiveInfinity;
        if (change <= epsilon) return false;
        if (!_due && change < _jump) return false;
        _pushed[slot] = value;
        _seen[slot] = true;
        return true;
    }

    private static float MaxDelta(Vector4 a, Vector4 b)
    {
        var d = (a - b).Abs();
        return Mathf.Max(Mathf.Max(d.X, d.Y), Mathf.Max(d.Z, d.W));
    }
}
