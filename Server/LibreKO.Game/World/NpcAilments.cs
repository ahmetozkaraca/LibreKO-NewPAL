namespace LibreKO.Game.World;

public sealed class NpcAilments
{
    public const int NeutralPercent = 100;
    private const int RootedPercent = 0;

    private long _slowUntil;
    private long _stunUntil;
    private long _silenceUntil;
    private long _armorUntil;
    private long _weakenUntil;
    private long _crippleUntil;
    private long _rootUntil;
    private long _markUntil;
    private long _blindUntil;
    private long _hexUntil;
    private long _frailUntil;
    private int _slowPercent = NeutralPercent;
    private bool _rooted;

    public int SpeedPercent => _rooted ? RootedPercent : _slowPercent;
    public int DamageTakenBonus { get; private set; }
    public int MissChance { get; private set; }
    public int ArmorPercent { get; private set; } = NeutralPercent;
    public int AttackPercent { get; private set; } = NeutralPercent;
    public int AttackSpeedPercent { get; private set; } = NeutralPercent;
    public int ResistCut { get; private set; }
    public int HealingCut { get; private set; }

    public void Slow(int speedPercent, long untilTicks)
    {
        _slowPercent = Math.Min(_slowPercent, speedPercent);
        _slowUntil = Math.Max(_slowUntil, untilTicks);
    }

    public void Root(long untilTicks)
    {
        _rooted = true;
        _rootUntil = Math.Max(_rootUntil, untilTicks);
    }

    public void Mark(int damageTakenBonus, long untilTicks)
    {
        DamageTakenBonus = Math.Max(DamageTakenBonus, damageTakenBonus);
        _markUntil = Math.Max(_markUntil, untilTicks);
    }

    public void Blind(int missChance, long untilTicks)
    {
        MissChance = Math.Max(MissChance, missChance);
        _blindUntil = Math.Max(_blindUntil, untilTicks);
    }

    public void Hex(int resistCut, long untilTicks)
    {
        ResistCut = Math.Max(ResistCut, resistCut);
        _hexUntil = Math.Max(_hexUntil, untilTicks);
    }

    public void Frail(int healingCut, long untilTicks)
    {
        HealingCut = Math.Clamp(Math.Max(HealingCut, healingCut), 0, NeutralPercent);
        _frailUntil = Math.Max(_frailUntil, untilTicks);
    }

    public int Mended(int amount) => amount * (NeutralPercent - HealingCut) / NeutralPercent;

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

    public bool IsControlled(long nowTicks) =>
        IsStunned(nowTicks) || IsSilenced(nowTicks)
        || (nowTicks < _slowUntil && _slowPercent < NeutralPercent)
        || nowTicks < _rootUntil || nowTicks < _markUntil || nowTicks < _blindUntil;

    public void Expire(long nowTicks)
    {
        if (nowTicks >= _slowUntil)
            _slowPercent = NeutralPercent;
        if (nowTicks >= _rootUntil)
            _rooted = false;
        if (nowTicks >= _markUntil)
            DamageTakenBonus = 0;
        if (nowTicks >= _blindUntil)
            MissChance = 0;
        if (nowTicks >= _armorUntil)
            ArmorPercent = NeutralPercent;
        if (nowTicks >= _weakenUntil)
            AttackPercent = NeutralPercent;
        if (nowTicks >= _crippleUntil)
            AttackSpeedPercent = NeutralPercent;
        if (nowTicks >= _hexUntil)
            ResistCut = 0;
        if (nowTicks >= _frailUntil)
            HealingCut = 0;
    }

    public void Clear()
    {
        _slowUntil = _stunUntil = _silenceUntil = _armorUntil = _weakenUntil = _crippleUntil = 0;
        _rootUntil = _markUntil = _blindUntil = _hexUntil = _frailUntil = 0;
        _rooted = false;
        DamageTakenBonus = MissChance = ResistCut = HealingCut = 0;
        _slowPercent = ArmorPercent = AttackPercent = AttackSpeedPercent = NeutralPercent;
    }
}
