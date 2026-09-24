using Godot;

namespace LibreKO;

public enum FxRelation { Own, Ally, Other }

public enum FxGrade { Skip, Lite, Full }

public sealed class FxBudget
{
    public const int OthersPerFrame = 8;
    public const int ReducedOthersPerFrame = 4;
    public const int LivePartCap = 800;
    public const int ReducedLivePartCap = 400;
    public const float OthersShareOfCap = 0.75f;
    public const float OthersRange = 60f;

    private readonly FxAutoDegrade _degrade = new();
    private int _othersThisFrame;
    private bool _sampling = true;

    public int LiveParts { get; private set; }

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

    public Config.OthersFxLevel Effective(Config.OthersFxLevel setting) =>
        (Config.OthersFxLevel)Mathf.Max((int)setting, (int)_degrade.Level);

    public FxGrade Decide(FxRelation relation, float distance, bool onScreen, Config.OthersFxLevel setting)
    {
        if (relation == FxRelation.Own) return FxGrade.Full;
        var level = Effective(setting);
        if (level == Config.OthersFxLevel.Off) return FxGrade.Skip;
        bool reduced = level == Config.OthersFxLevel.Reduced;
        int cap = reduced ? ReducedLivePartCap : LivePartCap;
        var granted = reduced ? FxGrade.Lite : FxGrade.Full;
        if (relation == FxRelation.Ally) return LiveParts >= cap ? FxGrade.Skip : granted;
        if (!onScreen || distance > OthersRange) return FxGrade.Skip;
        if (_othersThisFrame >= (reduced ? ReducedOthersPerFrame : OthersPerFrame)
            || LiveParts >= cap * OthersShareOfCap)
            return FxGrade.Skip;
        _othersThisFrame++;
        return granted;
    }
}

public sealed class FxAutoDegrade
{
    public const float FrameBudgetSeconds = 1f / 45f;
    public const float RecoverFrameSeconds = 1f / 55f;
    public const float TargetBudgetRatio = 1.3f;
    public const float TargetRecoverRatio = 1.1f;
    public const float StepDownSeconds = 1f;
    public const float StepUpSeconds = 5f;
    public const float Smoothing = 0.1f;
    public const float MaxObservedFrame = 0.1f;

    private float _smoothed;
    private float _over;
    private float _under;

    public Config.OthersFxLevel Level { get; private set; } = Config.OthersFxLevel.Full;

    public void Reset()
    {
        Level = Config.OthersFxLevel.Full;
        _smoothed = 0f;
        _over = 0f;
        _under = 0f;
    }

    public void Observe(float frameSeconds, float targetFrameSeconds)
    {
        float budget = Mathf.Max(FrameBudgetSeconds, targetFrameSeconds * TargetBudgetRatio);
        float recover = Mathf.Max(RecoverFrameSeconds, targetFrameSeconds * TargetRecoverRatio);
        float dt = Mathf.Clamp(frameSeconds, 0f, MaxObservedFrame);
        _smoothed += (dt - _smoothed) * Smoothing;
        if (_smoothed > budget)
        {
            _under = 0f;
            _over += dt;
            if (_over < StepDownSeconds) return;
            _over = 0f;
            if (Level != Config.OthersFxLevel.Off) Level++;
        }
        else if (_smoothed < recover)
        {
            _over = 0f;
            _under += dt;
            if (_under < StepUpSeconds) return;
            _under = 0f;
            if (Level != Config.OthersFxLevel.Full) Level--;
        }
        else
        {
            _over = 0f;
            _under = 0f;
        }
    }
}
