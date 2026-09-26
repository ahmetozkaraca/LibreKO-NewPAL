namespace LibreKO.Game.World;

public enum HealSlot : byte
{
    None = 0,
    Single = 1,
    Area = 2,
}

public static class Mending
{
    public const byte TickSeconds = 2;
    private const int WholePercent = 100;

    public static byte Ticks(byte duration) => (byte)Math.Max(1, duration / TickSeconds);

    public static int PerTick(int maxHp, short percent, byte ticks) => maxHp * percent / (WholePercent * ticks);

    public static bool HoldsStronger(UserSession target, HealSlot slot, short percent) =>
        target.ActiveOverTimeEffects.Values.Any(effect =>
            effect.Slot == slot && effect.Percent > percent && effect.TickCount < effect.TickLimit);

    public static void DropWeaker(UserSession target, HealSlot slot)
    {
        foreach (var (skillId, effect) in target.ActiveOverTimeEffects)
        {
            if (effect.Slot == slot)
                target.ActiveOverTimeEffects.TryRemove(skillId, out _);
        }
    }
}
