namespace LibreKO.Game.World;

public sealed class NpcAilments
{
    public const int NeutralPercent = 100;

    private long _slowUntil;
    private long _stunUntil;
    private long _silenceUntil;
    private long _armorUntil;
    private long _weakenUntil;
    private long _crippleUntil;

    public int SpeedPercent { get; private set; } = NeutralPercent;
    public int ArmorPercent { get; private set; } = NeutralPercent;
    public int AttackPercent { get; private set; } = NeutralPercent;
    public int AttackSpeedPercent { get; private set; } = NeutralPercent;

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

    public void Weaken(int attackPercent, long untilTicks)
    {
        AttackPercent = Math.Min(AttackPercent, attackPercent);
        _weakenUntil = Math.Max(_weakenUntil, untilTicks);
    }

    public void Cripple(int attackSpeedPercent, long untilTicks)
    {
        AttackSpeedPercent = Math.Min(AttackSpeedPercent, attackSpeedPercent);
        _crippleUntil = Math.Max(_crippleUntil, untilTicks);
    }

    public int Weakened(int attack) => attack * AttackPercent / NeutralPercent;

    public long Delayed(long attackDelayTicks) => attackDelayTicks * NeutralPercent / Math.Max(1, AttackSpeedPercent);

    public bool IsStunned(long nowTicks) => nowTicks < _stunUntil;

    public bool IsSilenced(long nowTicks) => nowTicks < _silenceUntil;

    public void Expire(long nowTicks)
    {
        if (nowTicks >= _slowUntil)
            SpeedPercent = NeutralPercent;
        if (nowTicks >= _armorUntil)
            ArmorPercent = NeutralPercent;
        if (nowTicks >= _weakenUntil)
            AttackPercent = NeutralPercent;
        if (nowTicks >= _crippleUntil)
            AttackSpeedPercent = NeutralPercent;
    }

    public void Clear()
    {
        _slowUntil = _stunUntil = _silenceUntil = _armorUntil = _weakenUntil = _crippleUntil = 0;
        SpeedPercent = ArmorPercent = AttackPercent = AttackSpeedPercent = NeutralPercent;
    }
}
