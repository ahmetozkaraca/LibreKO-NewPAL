using System.ComponentModel.DataAnnotations;

namespace LibreKO.Game.Configuration;

public class WeaponRulesSettings
{
    public const int MaxSwapCooldownSeconds = 60;

    public bool Enabled { get; set; }

    [Range(0, MaxSwapCooldownSeconds)]
    public int SwapCooldownSeconds { get; set; } = 3;
}
