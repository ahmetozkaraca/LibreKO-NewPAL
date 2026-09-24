namespace LibreKO.Game.World;

public sealed class NpcAilments
{
    public const int NeutralPercent = 100;

    private long _slowUntil;
    private long _stunUntil;
    private long _silenceUntil;
    private long _armorUntil;

    public int SpeedPercent { get; private set; } = NeutralPercent;
    public int ArmorPercent { get; private set; } = NeutralPercent;

    public void Slow(int speedPercent, long untilTicks)
    {
        SpeedPercent = Math.Min(SpeedPercent, speedPercent);
        _slowUntil = Math.Max(_slowUntil, untilTicks);
    }

    public void Stun(long untilTicks) => _stunUntil = Math.Max(_stunUntil, untilTicks);

    public void Silence(long untilTicks) => _silenceUntil = Math.Max(_silenceUntil, untilTicks);

    public void BreakArmor(int armorPercent, long untilTicks)
    {
        ArmorPercent = Math.Min(ArmorPercent, armorPercent);
        _armorUntil = Math.Max(_armorUntil, untilTicks);
    }

    public bool IsStunned(long nowTicks) => nowTicks < _stunUntil;

    public bool IsSilenced(long nowTicks) => nowTicks < _silenceUntil;

    public void Expire(long nowTicks)
    {
        if (nowTicks >= _slowUntil)
            SpeedPercent = NeutralPercent;
        if (nowTicks >= _armorUntil)
            ArmorPercent = NeutralPercent;
    }

    public void Clear()
    {
        _slowUntil = _stunUntil = _silenceUntil = _armorUntil = 0;
        SpeedPercent = ArmorPercent = NeutralPercent;
    }
}
