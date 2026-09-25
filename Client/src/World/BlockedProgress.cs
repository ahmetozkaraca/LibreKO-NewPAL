namespace LibreKO;

public sealed class BlockedProgress
{
    public const float ProgressFraction = 0.25f;
    public const double IdleAfter = 0.15;
    public const double GiveUpAfter = 0.7;

    private double _blockedFor;

    public bool GiveUp => _blockedFor >= GiveUpAfter;

    public bool Step(float moved, float speed, double delta, bool moving)
    {
        if (!moving || speed <= 0f || moved >= speed * (float)delta * ProgressFraction)
        {
            _blockedFor = 0;
            return false;
        }
        _blockedFor += delta;
        return _blockedFor >= IdleAfter;
    }
}
