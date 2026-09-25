using System;
using System.Collections.Generic;
using System.Globalization;

namespace LibreKO.Domain;

public sealed record BenchPlan(
    string Account,
    string Password,
    string Character,
    int Crowd,
    double WarmupSeconds,
    double RecordSeconds,
    bool QuitWhenDone,
    GraphicsPreset? Preset = null,
    float? RenderScale = null,
    int? FpsCap = null,
    IReadOnlyList<string>? CrowdSetup = null)
{
    public const int DefaultCrowd = 300;
    public const double DefaultWarmupSeconds = 20;
    public const double DefaultRecordSeconds = 60;
    public const int MaxCrowd = 2000;
    public const double MaxSeconds = 600;

    private const string Prefix = "--bench-";
    private const string LoginKey = "login";
    private const string CharacterKey = "char";
    private const string CrowdKey = "crowd";
    private const string WarmupKey = "warmup";
    private const string SecondsKey = "seconds";
    private const string QuitKey = "quit";
    private const string PresetKey = "preset";
    private const string ScaleKey = "scale";
    private const string FpsKey = "fps";
    private const string CrowdSetupKey = "crowd-setup";
    private const char SetupSeparator = ';';
    public const int MaxFpsCap = 1000;
    private const char CredentialSeparator = ':';

    public bool AutoLogin => Account.Length > 0 && Password.Length > 0;

    public static BenchPlan Manual(double recordSeconds, int crowd) =>
        new("", "", "", Math.Clamp(crowd, 0, MaxCrowd), DefaultWarmupSeconds,
            Math.Clamp(recordSeconds, 1, MaxSeconds), false);

    public static BenchPlan? FromArgs(IEnumerable<string> args)
    {
        bool any = false;
        string account = "", password = "", character = "";
        int crowd = DefaultCrowd;
        double warmup = DefaultWarmupSeconds, seconds = DefaultRecordSeconds;
        bool quit = false;
        GraphicsPreset? preset = null;
        float? scale = null;
        int? fps = null;
        var setup = new List<string>();
        foreach (string arg in args)
        {
            if (!arg.StartsWith(Prefix, StringComparison.Ordinal)) continue;
            any = true;
            string body = arg[Prefix.Length..];
            int eq = body.IndexOf('=');
            string key = eq < 0 ? body : body[..eq];
            string value = eq < 0 ? "" : body[(eq + 1)..];
            switch (key)
            {
                case LoginKey:
                    int split = value.IndexOf(CredentialSeparator);
                    if (split > 0)
                    {
                        account = value[..split];
                        password = value[(split + 1)..];
                    }
                    break;
                case CharacterKey: character = value; break;
                case CrowdSetupKey:
                    foreach (string part in value.Split(SetupSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        setup.Add(part);
                    break;
                case CrowdKey: crowd = Math.Clamp(ParseInt(value, crowd), 0, MaxCrowd); break;
                case WarmupKey: warmup = Math.Clamp(ParseDouble(value, warmup), 0, MaxSeconds); break;
                case SecondsKey: seconds = Math.Clamp(ParseDouble(value, seconds), 1, MaxSeconds); break;
                case QuitKey: quit = true; break;
                case PresetKey: preset = ParsePreset(value) ?? preset; break;
                case ScaleKey:
                    if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float s))
                        scale = Math.Clamp(s, Config.RenderScaleMin, Config.RenderScaleMax);
                    break;
                case FpsKey:
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int f))
                        fps = Math.Clamp(f, 0, MaxFpsCap);
                    break;
            }
        }
        return any ? new BenchPlan(account, password, character, crowd, warmup, seconds, quit, preset, scale, fps, setup) : null;
    }

    private static GraphicsPreset? ParsePreset(string value) =>
        Enum.TryParse(value, ignoreCase: true, out GraphicsPreset p) && p != GraphicsPreset.Custom
            && Enum.IsDefined(p) && !int.TryParse(value, out _)
            ? p
            : null;

    private static int ParseInt(string value, int fallback) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;

    private static double ParseDouble(string value, double fallback) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : fallback;
}
