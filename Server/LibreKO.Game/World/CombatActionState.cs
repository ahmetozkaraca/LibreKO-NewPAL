using System.Collections.Concurrent;

namespace LibreKO.Game.World;

public sealed class CombatActionState
{
    public long NextSwingTicks { get; set; }
    public static readonly TimeSpan CombatWindow = TimeSpan.FromSeconds(GameConstants.CombatStateSeconds);

    public long LastActionTicks { get; set; }
    public long LastStrikeTicks { get; set; }
    public long LastHitTicks { get; set; }

    public bool InCombat(long nowTicks)
    {
        var last = Math.Max(LastStrikeTicks, LastHitTicks);
        return last != 0 && nowTicks - last < CombatWindow.Ticks;
    }
    public ConcurrentDictionary<int, MagicCastBinding> CastBindings { get; } = new();
}
