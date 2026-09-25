using Godot;

namespace LibreKO;

public enum FxRelation { Own, Ally, Other }

public enum FxAudience { Self, Party, Ally, Enemy }

public enum FxGrade { Skip, Core, Lite, Full }

public static class FxGrades
{
    public const float LiteDensity = 0.4f;
    public const float CoreDensity = 0.25f;

    public static FxGrade Of(FxQuality quality) => quality switch
    {
        FxQuality.Full => FxGrade.Full,
        FxQuality.Reduced => FxGrade.Lite,
        FxQuality.Minimal => FxGrade.Core,
        _ => FxGrade.Skip,
    };

    public static float Density(FxGrade grade) => grade switch
    {
        FxGrade.Full => 1f,
        FxGrade.Lite => LiteDensity,
        FxGrade.Core => CoreDensity,
        _ => 0f,
    };

    public static int Drawn(int amount, FxGrade grade) =>
        Mathf.Clamp(Mathf.CeilToInt(amount * Density(grade)), 1, Mathf.Max(1, amount));

    public static FxQuality Setting(FxAudience audience) => audience switch
    {
        FxAudience.Self => CrowdSettings.SelfFx,
        FxAudience.Party => CrowdSettings.PartyFx,
        FxAudience.Ally => CrowdSettings.AllyFx,
        _ => CrowdSettings.EnemyFx,
    };

    public static FxQuality Lower(FxQuality a, FxQuality b) => (FxQuality)Mathf.Max((int)a, (int)b);
}

public sealed class FxBudget
{
    public const int OthersPerFrame = 24;
    public const int LivePartCap = 16000;
    public const float OthersShareOfCap = 0.75f;
    public const float OthersRange = 80f;

    private readonly FxAutoDegrade _degrade = new();
    private int _othersThisFrame;
    private bool _sampling = true;

    public int LiveParts { get; private set; }

    public int DegradeLevel => _degrade.Level;

    public void BeginFrame(float frameSeconds, float targetFrameSeconds)
    {
        _othersThisFrame = 0;
        if (_sampling) _degrade.Observe(frameSeconds, targetFrameSeconds);
    }

    public void Suspend()
    {
        _sampling = false;
        _othersThisFrame = 0;
        _degrade.Reset();
    }

    public void Resume()
    {
        if (_sampling) return;
        _sampling = true;
        _degrade.Reset();
    }

    public void AddLive(int parts) => LiveParts += parts;

    public void RemoveLive(int parts) => LiveParts = Mathf.Max(0, LiveParts - parts);

    public FxQuality Effective(FxAudience audience, FxQuality setting) =>
        FxGrades.Lower(setting, _degrade.Floor(audience));

    public float Density(FxAudience audience) => _degrade.Density(audience);

    public int PerFrameCap => Mathf.Max(1, Mathf.RoundToInt(OthersPerFrame * _degrade.SpawnShare));

    public FxGrade Decide(FxAudience audience, float distance, bool onScreen, FxQuality setting)
    {
        var grade = FxGrades.Of(Effective(audience, setting));
        if (audience == FxAudience.Self || grade == FxGrade.Skip) return grade;
        if (audience == FxAudience.Party) return LiveParts >= LivePartCap ? FxGrade.Skip : grade;
        if (!onScreen || distance > OthersRange) return FxGrade.Skip;
        if (_othersThisFrame >= PerFrameCap || LiveParts >= LivePartCap * OthersShareOfCap) return FxGrade.Skip;
        _othersThisFrame++;
        return grade;
    }
}

public sealed class FxAutoDegrade
{
    public const int MaxLevel = 5;
    public const float TargetBudgetRatio = 1.2f;
    public const float TargetRecoverRatio = 1.05f;
    public const float StepDownSeconds = 0.75f;
    public const float StepUpSeconds = 4f;
    public const float Smoothing = 0.1f;
    public const float MaxObservedFrame = 0.1f;

    private static readonly float[] DensityByLevel = { 1f, 0.75f, 0.55f, 0.4f, 0.3f, 0.25f };
    private static readonly float[] SpawnShareByLevel = { 1f, 0.75f, 0.5f, 0.5f, 0.35f, 0.25f };
    private static readonly FxQuality[] AllyFloorByLevel =
        { FxQuality.Full, FxQuality.Full, FxQuality.Full, FxQuality.Reduced, FxQuality.Reduced, FxQuality.Minimal };
    private static readonly FxQuality[] EnemyFloorByLevel =
        { FxQuality.Full, FxQuality.Full, FxQuality.Reduced, FxQuality.Reduced, FxQuality.Minimal, FxQuality.Minimal };

    private float _smoothed;
    private float _over;
    private float _under;

    public int Level { get; private set; }

    public float SpawnShare => SpawnShareByLevel[Level];

    public FxQuality Floor(FxAudience audience) => audience switch
    {
        FxAudience.Ally => AllyFloorByLevel[Level],
        FxAudience.Enemy => EnemyFloorByLevel[Level],
        _ => FxQuality.Full,
    };

    public float Density(FxAudience audience) =>
        audience is FxAudience.Self or FxAudience.Party ? 1f : DensityByLevel[Level];

    public void Reset()
    {
        Level = 0;
        _smoothed = 0f;
        _over = 0f;
        _under = 0f;
    }

    public void Observe(float frameSeconds, float targetFrameSeconds)
    {
        float budget = targetFrameSeconds * TargetBudgetRatio;
        float recover = targetFrameSeconds * TargetRecoverRatio;
        float dt = Mathf.Clamp(frameSeconds, 0f, MaxObservedFrame);
        _smoothed += (dt - _smoothed) * Smoothing;
        if (_smoothed > budget)
        {
            _under = 0f;
            _over += dt;
            if (_over < StepDownSeconds) return;
            _over = 0f;
            if (Level < MaxLevel) Level++;
        }
        else if (_smoothed < recover)
        {
            _over = 0f;
            _under += dt;
            if (_under < StepUpSeconds) return;
            _under = 0f;
            if (Level > 0) Level--;
        }
        else
        {
            _over = 0f;
            _under = 0f;
        }
    }
}
