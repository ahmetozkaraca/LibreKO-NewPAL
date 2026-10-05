namespace LibreKO.Plugins;

public enum GameHpState { Normal, Poisoned, Undead, Lasting }

public enum GameEntityKind { None, Player, Npc, Monster, Boss }

public readonly record struct GameChatLine(byte Channel, string Sender, string BbCode)
{
    public const byte SystemChannel = 0;
}

public readonly record struct GameMapEntity(
    int Id,
    string Name,
    GameEntityKind Kind,
    float X,
    float Z,
    int NpcType,
    bool Dead,
    bool InParty,
    bool QuestTarget,
    bool Selected);

public readonly record struct GameWarState(
    bool Active,
    int Zone,
    string ZoneName,
    int RemainingSeconds,
    int KarusScore,
    int ElmoradScore)
{
    public static readonly GameWarState None = new(false, 0, "", 0, 0, 0);
}

public interface IGameStatus
{
    int MinuteOfDay { get; }
    string ClockText { get; }
    string WeatherText { get; }
    bool IsDay { get; }
    bool PremiumActive { get; }
    bool PcRoom { get; }
    int PremiumType { get; }
    int PremiumHours { get; }
    bool ClanPremiumActive { get; }
    int UnreadMail { get; }
    int AttendanceClaimable { get; }
    int AchievementsClaimable { get; }
    bool LotteryActive { get; }

    void ToggleMail();
    void OpenAttendance();
    void ToggleAchievements();
    void OpenPowerUpStore();
    void ToggleLottery();

    event Action? ClockChanged;
    event Action? Changed;
}
