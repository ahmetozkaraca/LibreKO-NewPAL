using System.ComponentModel.DataAnnotations;

namespace LibreKO.Game.Configuration;

public sealed class PhantomSettings
{
    public const int NpcIdFloor = 10001;

    public bool Enabled { get; set; }

    [Range(1, 1000)]
    public int MaxCount { get; set; } = 500;

    [Range(1, NpcIdFloor - 1)]
    public int FirstId { get; set; } = 9000;

    [Range(5, 200)]
    public float Radius { get; set; } = 30f;

    [Range(1, 20)]
    public int MoveHz { get; set; } = 10;

    [Range(0.5, 60)]
    public double CastSeconds { get; set; } = 4;

    [Range(0, 30)]
    public double PauseSeconds { get; set; } = 3;

    public bool FitsBelowNpcIds => FirstId + MaxCount <= NpcIdFloor;
}
