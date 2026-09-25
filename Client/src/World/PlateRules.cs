using Godot;

namespace LibreKO;

public enum PlateKind { Own, Player, Npc, Monster }

public readonly record struct PlateFilter(
    float Distance, bool Own, bool Players, bool Npcs, bool Monsters)
{
    public static PlateFilter Current => new(
        CrowdSettings.NameplateDistance, CrowdSettings.ShowOwnName, CrowdSettings.ShowPlayerNames,
        CrowdSettings.ShowNpcNames, CrowdSettings.ShowMonsterNames);
}

public static class PlateRules
{
    public const float CullMarginPx = 256f;
    private const int ShrinkRatio = 4;
    private const int ShrinkHeadroom = 2;

    public static PlateKind KindOf(bool isNpc, bool isMonster, bool attackable) =>
        !isNpc ? PlateKind.Player : isMonster || attackable ? PlateKind.Monster : PlateKind.Npc;

    public static bool KindShown(PlateKind kind, in PlateFilter filter) => kind switch
    {
        PlateKind.Own => filter.Own,
        PlateKind.Player => filter.Players,
        PlateKind.Npc => filter.Npcs,
        _ => filter.Monsters,
    };

    public static bool Near(float distanceSquared, in PlateFilter filter) =>
        distanceSquared <= filter.Distance * filter.Distance;

    public static bool ShowsName(PlateKind kind, bool near, in PlateFilter filter) =>
        near && KindShown(kind, filter);

    public static bool OnScreen(Vector2 screen, Vector2 viewport) =>
        screen.X >= -CullMarginPx && screen.Y >= -CullMarginPx
        && screen.X <= viewport.X + CullMarginPx && screen.Y <= viewport.Y + CullMarginPx;

    public static int MeshCapacity(int count, int current)
    {
        if (count <= current && (current <= PlateBuffer.InitialCapacity || count * ShrinkRatio > current)) return current;
        int target = count <= current ? count * ShrinkHeadroom : count;
        int capacity = PlateBuffer.InitialCapacity;
        while (capacity < target) capacity *= 2;
        return capacity;
    }

    public static float TitleLine(bool hasTitle) => hasTitle ? 1f : 0f;

    public static float ClanLine(bool hasTitle, bool hasClan) => hasClan ? TitleLine(hasTitle) + 1f : 0f;
}
