using System.IO;
using System.Globalization;
using Godot;

namespace LibreKO;

public static class Config
{
    private static bool _loaded;

    public static string ServerHost { get; private set; } = "127.0.0.1";
    public static string PatchUrl { get; private set; } = "";
    public static int ServerPort { get; private set; } = 15100;

    public static int GamePort { get; private set; } = 15001;

    public static int ServerVersion { get; private set; } = 0;

    public static bool PingEnabled { get; private set; } = true;

    public static bool Development { get; private set; }
    public static bool LegacyQuestFallback { get; private set; } = true;

    public static string PluginDirs { get; private set; } = "";
    private static readonly Dictionary<string, bool> _pluginEnabled = new(System.StringComparer.OrdinalIgnoreCase);

    public static bool PluginEnabled(string id) => _pluginEnabled.TryGetValue(id, out bool on) && on;

    public static void SetPluginEnabled(string id, bool enabled)
    {
        _pluginEnabled[id] = enabled;
        Save();
    }

    public static string GameHostFor(string advertisedIp) => Development ? "127.0.0.1" : advertisedIp;

    public enum VideoMode { Windowed, BorderlessFullscreen, Fullscreen }

    public enum SyncMode { Off, On, Adaptive, Mailbox }

    public const int MinWindowWidth = 640;
    public const int MinWindowHeight = 480;
    public const int CurrentMonitor = -1;

    public static LibreKO.Network.GameLanguage Language { get; private set; } = LibreKO.Network.GameLanguage.English;
    public static VideoMode WindowMode { get; private set; } = VideoMode.Windowed;
    public static SyncMode VSyncMode { get; private set; } = SyncMode.On;
    public static bool VSync => VSyncMode != SyncMode.Off;
    public static int WinWidth { get; private set; } = 1280;
    public static int WinHeight { get; private set; } = 720;
    public static int Monitor { get; private set; } = CurrentMonitor;

    public const float UiScaleMin = 0.75f;
    public const float UiScaleMax = 2.0f;
    public const float UiScaleStep = 0.05f;
    public const float UiScaleMobileDefault = 1.6f;

    public static float UiScale { get; private set; } = 1f;

    public const float NamePlateScaleMin = 0.75f;
    public const float NamePlateScaleMax = 2.0f;
    public const float NamePlateScaleStep = 0.05f;

    public static float NamePlateScale { get; private set; } = 1.25f;

    public const float StickSensitivityMin = 0.5f;
    public const float StickSensitivityMax = 2.0f;
    public const float StickSensitivityStep = 0.05f;

    public static float MoveStickSensitivity { get; private set; } = 1f;
    public static float LookStickSensitivity { get; private set; } = 1f;

    public enum AaMode { Off, Fxaa, Msaa2X, Msaa4X, Smaa, Taa }
    public enum UpscaleMode { Off, Fsr1, Fsr2 }
    public enum UpscaleLevel { UltraQuality, Quality, Balanced, Performance, UltraPerformance }
    public enum FpsCap { Unlimited, Fps30, Fps60, Fps120, Fps144, Fps240, Fps90, Fps165 }

    public const float RenderScaleMin = 0.5f;
    public const float RenderScaleMax = 2f;
    public const float RenderScaleStep = 0.05f;
    public const float DetailMin = 0.5f;
    public const float DetailMax = 1.5f;
    public const float ShadowDistanceMin = 30f;
    public const float ShadowDistanceMax = 300f;
    public const float ShadowDistanceStep = 10f;
    public const float ToneMin = 0.5f;
    public const float ToneMax = 1.5f;
    public const float ToneStep = 0.05f;

    public static GraphicsOptions Graphics { get; private set; } = GraphicsPresets.For(GraphicsPreset.High);

    public static ShadowQuality ShadowLevel => Graphics.Shadows;
    public static bool Shadows => ShadowLevel != ShadowQuality.Off;
    public static bool Ssao => Graphics.AmbientOcclusion != AoQuality.Off;
    public static bool VolumetricFog => Graphics.VolumetricFog != FogQuality.Off;
    public static bool Bloom => Graphics.Bloom;
    public static bool Clouds => Graphics.Clouds;
    public static bool Capes => Graphics.Crowd.SimulatedCapes > 0;
    public static bool WaterRefraction => Graphics.WaterRefraction;
    public static bool DynamicResolution => Graphics.DynamicResolution;
    public static float ObjectDetail => Graphics.ObjectDetail;
    public static float TerrainDetail => Graphics.TerrainDetail;
    public static float ShadowDistance => Graphics.ShadowDistance;
    public static float WeatherDensity => Graphics.WeatherDensity;
    public static bool FxLayer { get; private set; } = true;

    public const float ViewDistanceMin = 0.35f;
    public const float ViewDistanceMax = 1f;
    public const FpsCap FpsMobileDefault = FpsCap.Fps30;

    public static float ViewDistance => Graphics.ViewDistance;

    public const float FsrSharpness = 0.2f;

    public static Platform.UiMode TouchUi { get; private set; } = Platform.UiMode.Auto;
    public static AaMode AntiAlias => Graphics.AntiAlias;
    public static UpscaleMode Upscale => Graphics.Upscale;
    public static FpsCap FpsLimit { get; private set; } = FpsCap.Fps120;
    public static FpsCap BackgroundFps { get; private set; } = FpsCap.Fps30;
    public static float Brightness { get; private set; } = 1f;
    public static float Contrast { get; private set; } = 1f;

    public static float RenderScale => GraphicsRules.EffectiveScale(Graphics, UpscaleSupported);

    public static float ScaleFor(UpscaleLevel level) => level switch
    {
        UpscaleLevel.UltraQuality => 1f / 1.3f,
        UpscaleLevel.Balanced => 1f / 1.7f,
        UpscaleLevel.Performance => 0.5f,
        UpscaleLevel.UltraPerformance => 1f / 3f,
        _ => 1f / 1.5f,
    };

    public static PerfOverlayMode PerfOverlay { get; private set; } = PerfOverlayMode.Fps;
    public static bool ShowStats => PerfOverlay != PerfOverlayMode.Off;

    public const float CamTurnSpeedMin = 90f;
    public const float CamTurnSpeedMax = 1080f;
    public const float CamEdgePanSpeedMin = 20f;
    public const float CamEdgePanSpeedMax = 300f;
    public const float CamEdgePanSpeedRetail = 114.6f;
    public static float CamTurnSpeed { get; private set; } = 360f;
    public static bool CamEdgePan { get; private set; } = true;
    public static float CamEdgePanSpeed { get; private set; } = CamEdgePanSpeedRetail;


    public static bool FxAmbient { get; private set; } = true;
    public const int FxDistanceMin = 40;
    public const int FxDistanceMax = 400;
    public const int FxDistanceStep = 10;
    public static int FxDistance => Graphics.FxDistance;

    public const float AnimFullDistMin = 5f;
    public const float AnimFullDistMax = 160f;
    public const int AnimThrottleHzMin = 1;
    public const int AnimThrottleHzMax = 60;
    public static bool EntityAnim { get; private set; } = true;
    public static float AnimFullDist { get; private set; } = 25f;
    public static float AnimMidDist { get; private set; } = 60f;
    public static int AnimMidHz { get; private set; } = 20;
    public static int AnimThrottleHz { get; private set; } = 10;
    public const int AnimCountMin = 1;
    public const int AnimCountMax = 2000;
    public static int AnimFullCount { get; private set; } = 48;
    public static int AnimMidCount { get; private set; } = 96;
    public const int AnimEveryMin = 1;
    public const int AnimEveryMax = 16;
    public static int AnimMidEvery { get; private set; } = 2;
    public static int AnimFarEvery { get; private set; } = 4;
    public static int MoveFarEvery { get; private set; } = 2;
    public const int ShineLightBudgetMax = 500;
    public static int ShineLightBudget { get; private set; } = 12;
    public static int LampLightBudget { get; private set; } = 24;
    public static bool MergeCharacters { get; private set; } = true;
    public static bool DamageNumbers { get; private set; } = true;

    public enum OthersFxLevel { Full, Reduced, Off }

    public static bool CombatLog { get; private set; } = false;

    private static bool _userGraphics;
    private static readonly OverrideSnapshot<PersistedGraphics> BenchSnapshot = new();
    private static int? _benchFps;
    private static bool _focusHooked;
    private static bool _focused = true;

    public static bool AudioEnabled { get; private set; } = true;
    public static bool AudioMuted { get; private set; } = false;
    public static float MasterVolume { get; private set; } = 0.8f;
    public static float MusicVolume { get; private set; } = 0.5f;
    public static float SfxVolume { get; private set; } = 0.9f;
    public static float UiVolume { get; private set; } = 0.7f;
    public static float VoiceVolume { get; private set; } = 0.9f;

    public static bool HotbarLocked { get; private set; } = false;
    public static bool HotbarVertical { get; private set; } = false;
    public static int HotbarExtraBars { get; private set; } = 0;
    private static readonly int[] _hotbarExtraPages = { 1, 2 };

    public static int HotbarExtraPage(int extraBar) =>
        extraBar >= 0 && extraBar < _hotbarExtraPages.Length ? _hotbarExtraPages[extraBar] : 0;

    public static int TooltipHeight { get; private set; } = 11;
    public static bool TooltipBold { get; private set; } = false;
    public static bool TooltipBack { get; private set; } = false;
    private static readonly Color[] DefaultTooltipColors =
    {
        Argb(0xFFFFFFFF), Argb(0xFFADFF2F), Argb(0xFFF15F5F), Argb(0xFF5CD1E5),
        Argb(0xFF86E57F), Argb(0xFF1E90FF), Argb(0xFFEAF50C), Argb(0xFFADFF2F),
        Argb(0xFFCDC300), Argb(0xFFFFFF00), Argb(0xFFFFFF00), Argb(0xFF7FFF00),
        Argb(0xFFFFFFFF), Argb(0xFFFF0000),
        Argb(0xFFFFFFFF), Argb(0xFFD68CFF), Argb(0xFFFFCC33), Argb(0xFFFF66CC), Argb(0xFFFF9933),
        Argb(0xFF87CEEB), Argb(0xFFFFFF00), Argb(0xFF7FFF00), Argb(0xFF00BFFF), Argb(0xFF00FFCC),
    };

    public const int RarityNameRegular = 14;
    public const int RarityNameUpgrade = 15;
    public const int RarityNameUnique = 16;
    public const int RarityNameReverse = 17;
    public const int RarityNameReverseUnique = 18;
    public const int RarityNameMagic = 19;
    public const int RarityNameRare = 20;
    public const int RarityNameCraft = 21;
    public const int RarityNameEvent = 22;
    public const int RarityNameCospre = 23;
    private static Color[] _tooltipColors = (Color[])DefaultTooltipColors.Clone();

    private const string GraphicsSection = "graphics";
    private const string VideoSection = "video";
    private const string EffectsSection = "effects";
    private const string CrowdSection = "crowd";
    private const string NameplateSection = "nameplates";
    private const string HudSection = "hud";

    private static T ReadEnum<T>(ConfigFile cfg, string section, string key, T fallback)
        where T : struct, System.Enum
    {
        int raw = cfg.GetValue(section, key, System.Convert.ToInt32(fallback)).AsInt32();
        var parsed = (T)System.Enum.ToObject(typeof(T), raw);
        return System.Enum.IsDefined(parsed) ? parsed : fallback;
    }

    private static float ReadFloat(ConfigFile cfg, string section, string key, float fallback) =>
        (float)cfg.GetValue(section, key, fallback).AsDouble();

    private static bool ReadBool(ConfigFile cfg, string section, string key, bool fallback) =>
        cfg.GetValue(section, key, fallback).AsBool();

    private static int ReadInt(ConfigFile cfg, string section, string key, int fallback) =>
        cfg.GetValue(section, key, fallback).AsInt32();

    public static int FpsValue(FpsCap c) => c switch
    {
        FpsCap.Fps30 => 30, FpsCap.Fps60 => 60, FpsCap.Fps90 => 90, FpsCap.Fps120 => 120,
        FpsCap.Fps144 => 144, FpsCap.Fps165 => 165, FpsCap.Fps240 => 240, _ => 0,
    };

    public static FpsCap CapFor(int fps)
    {
        foreach (var cap in System.Enum.GetValues<FpsCap>())
            if (FpsValue(cap) == fps) return cap;
        return FpsCap.Unlimited;
    }

    public static int FrameCapFor(int foreground, int background, bool focused)
    {
        if (focused || background == 0) return foreground;
        return foreground == 0 ? background : Mathf.Min(foreground, background);
    }

    public static event System.Action? GraphicsChanged;

    public static event System.Action? AudioChanged;

    public static event System.Action? EffectsChanged;

    public static event System.Action? ToneChanged;

    public readonly record struct PersistedGraphics(GraphicsOptions Graphics, FpsCap Fps, SyncMode Sync);

    public static int TargetFps => _benchFps ?? FpsValue(FpsLimit);

    public static void Load()
    {
        if (_loaded) return;
        _loaded = true;

        ReadLayer(DefaultsResPath, server: true, shipped: true);

        string installPath = Path.Combine(InstallDir(), SettingsFileName);
        bool haveInstall = ReadLayer(installPath, server: true);

        InstallDirWritable = DirIsWritable(InstallDir());
        SettingsSavePath = InstallDirWritable ? installPath : Path.Combine(UserDir(), SettingsFileName);

        if (!InstallDirWritable)
            ReadLayer(SettingsSavePath, server: false);

        GD.Print($"[config] host={ServerHost}:{ServerPort} game={GamePort} v={ServerVersion} dev={Development}");
        GD.Print($"[config] source={(haveInstall ? installPath : "shipped defaults")} save={SettingsSavePath}");
        GD.Print($"[config] uiScale={UiScale:0.00} viewDistance={ViewDistance:0.00} "
                 + $"touchUi={Platform.TouchUi} mode={TouchUi} screen={Platform.HasTouchscreen}");
        if (!InstallDirWritable)
            GD.PushWarning($"[config] '{InstallDir()}' is not writable — preferences go to {SettingsSavePath}. " +
                           "Server settings still come from the install directory.");

        bool autoPicked = !_userGraphics && DisplayServer.GetName() != "headless";
        if (autoPicked)
        {
            var preset = Platform.TouchUi ? TouchPreset : DetectPreset();
            ApplyOptions(GraphicsPresets.Apply(preset, Graphics));
            if (!Platform.TouchUi) GpuProbe.Schedule(preset);
            GD.Print($"[config] first run: graphics preset {preset} for '{RenderingServer.GetVideoAdapterName()}'");
        }

        if ((!haveInstall && InstallDirWritable) || autoPicked)
            Save();

        ApplyCommandLineOverrides();
        ApplyGraphicsToViewport();
        ApplyUiScale();
        SavedAccount.Load();
    }

    private static ConfigFile? _shippedDefaults;

    public static void PinShippedDefaults()
    {
        var cfg = new ConfigFile();
        if (cfg.Load(DefaultsResPath) == Error.Ok) _shippedDefaults = cfg;
    }

    private static bool ReadLayer(string path, bool server, bool shipped = false)
    {
        var cfg = shipped ? _shippedDefaults : null;
        if (cfg == null)
        {
            cfg = new ConfigFile();
            if (cfg.Load(path) != Error.Ok)
                return false;
        }
        if (!shipped && cfg.HasSection(GraphicsSection))
            _userGraphics = true;

        if (server)
        {
            ServerHost = cfg.GetValue("server", "host", ServerHost).AsString();
            ServerPort = cfg.GetValue("server", "login_port", ServerPort).AsInt32();
            GamePort = cfg.GetValue("server", "game_port", GamePort).AsInt32();
            ServerVersion = cfg.GetValue("server", "version", ServerVersion).AsInt32();
            PingEnabled = cfg.GetValue("server", "ping_enabled", PingEnabled).AsBool();
            Development = cfg.GetValue("server", "development", Development).AsBool();
        }
        PatchUrl = cfg.GetValue("patch", "url", PatchUrl).AsString();
        LegacyQuestFallback = cfg.GetValue("quests", "legacy_fallback", LegacyQuestFallback).AsBool();
        if (cfg.HasSection("plugins"))
        {
            foreach (string key in cfg.GetSectionKeys("plugins"))
            {
                if (key == "dirs") PluginDirs = cfg.GetValue("plugins", key, PluginDirs).AsString();
                else _pluginEnabled[key] = cfg.GetValue("plugins", key, false).AsBool();
            }
        }
        WindowMode = ReadEnum(cfg, VideoSection, "mode", WindowMode);
        Language = ReadEnum(cfg, "game", "language", Language);
        WinWidth = cfg.GetValue(VideoSection, "width", WinWidth).AsInt32();
        WinHeight = cfg.GetValue(VideoSection, "height", WinHeight).AsInt32();
        Monitor = ReadInt(cfg, VideoSection, "monitor", Monitor);
        UiScale = Mathf.Clamp((float)cfg.GetValue(VideoSection, "ui_scale",
                              Platform.TouchUi ? UiScaleMobileDefault : UiScale).AsDouble(),
                              UiScaleMin, UiScaleMax);
        NamePlateScale = Mathf.Clamp((float)cfg.GetValue(VideoSection, "name_plate_scale", NamePlateScale).AsDouble(),
                                     NamePlateScaleMin, NamePlateScaleMax);
        MoveStickSensitivity = Mathf.Clamp(
            (float)cfg.GetValue("controls", "move_stick", MoveStickSensitivity).AsDouble(),
            StickSensitivityMin, StickSensitivityMax);
        LookStickSensitivity = Mathf.Clamp(
            (float)cfg.GetValue("controls", "look_stick", LookStickSensitivity).AsDouble(),
            StickSensitivityMin, StickSensitivityMax);
        Graphics = ReadGraphics(cfg, Graphics);
        FxLayer = ReadBool(cfg, GraphicsSection, "fx_layer", FxLayer);
        if (cfg.HasSectionKey(VideoSection, "vsync"))
            VSyncMode = SettingsMigration.SyncFromToggle(ReadBool(cfg, VideoSection, "vsync", VSync));
        VSyncMode = ReadEnum(cfg, VideoSection, "vsync_mode", VSyncMode);
        if (shipped && Platform.TouchUi) FpsLimit = FpsMobileDefault;
        else FpsLimit = ReadEnum(cfg, GraphicsSection, "fps_limit", FpsLimit);
        BackgroundFps = ReadEnum(cfg, GraphicsSection, "background_fps", BackgroundFps);
        Brightness = Mathf.Clamp(ReadFloat(cfg, GraphicsSection, "brightness", Brightness), ToneMin, ToneMax);
        Contrast = Mathf.Clamp(ReadFloat(cfg, GraphicsSection, "contrast", Contrast), ToneMin, ToneMax);
        if (cfg.HasSectionKey(HudSection, "show_stats"))
            PerfOverlay = ReadBool(cfg, HudSection, "show_stats", ShowStats) ? PerfOverlayMode.Fps : PerfOverlayMode.Off;
        PerfOverlay = ReadEnum(cfg, HudSection, "perf_overlay", PerfOverlay);
        CamTurnSpeed = Mathf.Clamp((float)cfg.GetValue("controls", "cam_turn_speed", CamTurnSpeed).AsDouble(),
            CamTurnSpeedMin, CamTurnSpeedMax);
        CamEdgePan = cfg.GetValue("controls", "cam_edge_pan", CamEdgePan).AsBool();
        CamEdgePanSpeed = Mathf.Clamp((float)cfg.GetValue("controls", "cam_edge_pan_speed", CamEdgePanSpeed).AsDouble(),
            CamEdgePanSpeedMin, CamEdgePanSpeedMax);
        FxAmbient = cfg.GetValue(EffectsSection, "ambient", FxAmbient).AsBool();
        EntityAnim = cfg.GetValue("debug", "entity_anim", EntityAnim).AsBool();
        AnimFullDist = Mathf.Clamp((float)cfg.GetValue("debug", "anim_full_dist", AnimFullDist).AsDouble(),
            AnimFullDistMin, AnimFullDistMax);
        AnimThrottleHz = Mathf.Clamp(cfg.GetValue("debug", "anim_throttle_hz", AnimThrottleHz).AsInt32(),
            AnimThrottleHzMin, AnimThrottleHzMax);
        AnimMidDist = Mathf.Clamp((float)cfg.GetValue("debug", "anim_mid_dist", AnimMidDist).AsDouble(),
            AnimFullDistMin, AnimFullDistMax);
        AnimMidHz = Mathf.Clamp(cfg.GetValue("debug", "anim_mid_hz", AnimMidHz).AsInt32(),
            AnimThrottleHzMin, AnimThrottleHzMax);
        AnimFullCount = Mathf.Clamp(cfg.GetValue("debug", "anim_full_count", AnimFullCount).AsInt32(),
            AnimCountMin, AnimCountMax);
        AnimMidCount = Mathf.Clamp(cfg.GetValue("debug", "anim_mid_count", AnimMidCount).AsInt32(),
            AnimCountMin, AnimCountMax);
        AnimMidEvery = Mathf.Clamp(cfg.GetValue("debug", "anim_mid_every", AnimMidEvery).AsInt32(),
            AnimEveryMin, AnimEveryMax);
        AnimFarEvery = Mathf.Clamp(cfg.GetValue("debug", "anim_far_every", AnimFarEvery).AsInt32(),
            AnimEveryMin, AnimEveryMax);
        MoveFarEvery = Mathf.Clamp(cfg.GetValue("debug", "move_far_every", MoveFarEvery).AsInt32(),
            AnimEveryMin, AnimEveryMax);
        ShineLightBudget = Mathf.Clamp(cfg.GetValue("debug", "shine_light_budget", ShineLightBudget).AsInt32(),
            0, ShineLightBudgetMax);
        LampLightBudget = Mathf.Clamp(cfg.GetValue("debug", "lamp_light_budget", LampLightBudget).AsInt32(),
            0, ShineLightBudgetMax);
        MergeCharacters = cfg.GetValue("debug", "merge_characters", MergeCharacters).AsBool();
        TouchUi = ReadEnum(cfg, VideoSection, "touch_ui", TouchUi);
        DamageNumbers = cfg.GetValue(EffectsSection, "damage_numbers", DamageNumbers).AsBool();
        CombatLog = cfg.GetValue(HudSection, "combat_log", CombatLog).AsBool();
        AudioEnabled = cfg.GetValue("audio", "enabled", AudioEnabled).AsBool();
        AudioMuted = cfg.GetValue("audio", "muted", AudioMuted).AsBool();
        MasterVolume = Vol(cfg, "master", MasterVolume);
        MusicVolume = Vol(cfg, "music", MusicVolume);
        SfxVolume = Vol(cfg, "sfx", SfxVolume);
        UiVolume = Vol(cfg, "ui", UiVolume);
        VoiceVolume = Vol(cfg, "voice", VoiceVolume);
        HotbarLocked = cfg.GetValue("hotbar", "locked", HotbarLocked).AsBool();
        HotbarVertical = cfg.GetValue("hotbar", "vertical", HotbarVertical).AsBool();
        HotbarExtraBars = Mathf.Clamp(cfg.GetValue("hotbar", "extra_bars", HotbarExtraBars).AsInt32(),
                                      0, HotbarLayout.MaxBars - 1);
        for (int i = 0; i < _hotbarExtraPages.Length; i++)
            _hotbarExtraPages[i] = Mathf.Clamp(cfg.GetValue("hotbar", $"extra_page_{i}", _hotbarExtraPages[i]).AsInt32(),
                                               0, HotbarLayout.Pages - 1);
        TooltipHeight = Mathf.Max(1, cfg.GetValue("fontstate", "tooltipheight", TooltipHeight).AsInt32());
        TooltipBold = cfg.GetValue("fontstate", "tooltipbold", TooltipBold).AsBool();
        TooltipBack = cfg.GetValue("fontstate", "tooltipback", TooltipBack).AsBool();
        for (int i = 0; i < _tooltipColors.Length; i++)
            _tooltipColors[i] = ReadTooltipColor(cfg, i);
        return true;
    }

    private const GraphicsPreset TouchPreset = GraphicsPreset.Low;

    private static GraphicsOptions ReadGraphics(ConfigFile cfg, GraphicsOptions g)
    {
        const string s = GraphicsSection;
        if (cfg.HasSectionKey(s, "shadows"))
            g = g with { Shadows = ReadBool(cfg, s, "shadows", true) ? ShadowQuality.High : ShadowQuality.Off };
        if (cfg.HasSection(s) && !cfg.HasSectionKey(s, "object_detail") && !cfg.HasSection(CrowdSection))
            g = SettingsMigration.LegacyBase(ReadEnum(cfg, s, "shadow_quality", g.Shadows), g);
        if (cfg.HasSectionKey(s, "ssao"))
            g = g with { AmbientOcclusion = SettingsMigration.AoFromToggle(ReadBool(cfg, s, "ssao", false)) };
        if (cfg.HasSectionKey(s, "volumetric_fog"))
            g = g with { VolumetricFog = SettingsMigration.FogFromToggle(ReadBool(cfg, s, "volumetric_fog", false)) };
        if (cfg.HasSectionKey(s, "upscale_quality") && !cfg.HasSectionKey(s, "render_scale"))
            g = g with
            {
                RenderScale = SettingsMigration.ScaleFromUpscale(
                    ReadEnum(cfg, s, "upscale", g.Upscale), ReadEnum(cfg, s, "upscale_quality", UpscaleLevel.Quality)),
            };
        var crowd = g.Crowd;
        if (cfg.HasSectionKey(s, "capes") && !cfg.HasSectionKey(CrowdSection, "capes"))
            crowd = crowd with { SimulatedCapes = SettingsMigration.CapesFromToggle(ReadBool(cfg, s, "capes", false)) };
        if (cfg.HasSectionKey(EffectsSection, "others") && !cfg.HasSectionKey(CrowdSection, "ally_fx"))
        {
            var others = SettingsMigration.FxFromOthers(ReadEnum(cfg, EffectsSection, "others", OthersFxLevel.Full));
            crowd = crowd with { AllyFx = others, EnemyFx = others };
        }

        g = g with
        {
            Shadows = ReadEnum(cfg, s, "shadow_quality", g.Shadows),
            ShadowDistance = ReadFloat(cfg, s, "shadow_distance", g.ShadowDistance),
            AmbientOcclusion = ReadEnum(cfg, s, "ao_quality", g.AmbientOcclusion),
            VolumetricFog = ReadEnum(cfg, s, "fog_quality", g.VolumetricFog),
            Bloom = ReadBool(cfg, s, "bloom", g.Bloom),
            Clouds = ReadBool(cfg, s, "clouds", g.Clouds),
            WaterRefraction = ReadBool(cfg, s, "water_refraction", g.WaterRefraction),
            DynamicResolution = ReadBool(cfg, s, "dynamic_resolution", g.DynamicResolution),
            AntiAlias = ReadEnum(cfg, s, "aa", g.AntiAlias),
            Upscale = ReadEnum(cfg, s, "upscale", g.Upscale),
            RenderScale = ReadFloat(cfg, s, "render_scale", g.RenderScale),
            ViewDistance = ReadFloat(cfg, s, "view_distance", g.ViewDistance),
            ObjectDetail = ReadFloat(cfg, s, "object_detail", g.ObjectDetail),
            TerrainDetail = ReadFloat(cfg, s, "terrain_detail", g.TerrainDetail),
            Textures = ReadEnum(cfg, s, "texture_quality", g.Textures),
            Anisotropy = ReadEnum(cfg, s, "anisotropy", g.Anisotropy),
            WeatherDensity = ReadFloat(cfg, s, "weather_density", g.WeatherDensity),
            FxDistance = ReadInt(cfg, EffectsSection, "distance", g.FxDistance),
            Crowd = crowd with
            {
                MaxVisiblePlayers = ReadInt(cfg, CrowdSection, "max_visible", crowd.MaxVisiblePlayers),
                DetailedCharacters = ReadInt(cfg, CrowdSection, "detailed", crowd.DetailedCharacters),
                CharacterDistance = ReadFloat(cfg, CrowdSection, "distance", crowd.CharacterDistance),
                CharacterShadows = ReadEnum(cfg, CrowdSection, "shadows", crowd.CharacterShadows),
                SelfFx = ReadEnum(cfg, CrowdSection, "self_fx", crowd.SelfFx),
                PartyFx = ReadEnum(cfg, CrowdSection, "party_fx", crowd.PartyFx),
                AllyFx = ReadEnum(cfg, CrowdSection, "ally_fx", crowd.AllyFx),
                EnemyFx = ReadEnum(cfg, CrowdSection, "enemy_fx", crowd.EnemyFx),
                ParticleDensity = ReadFloat(cfg, CrowdSection, "particles", crowd.ParticleDensity),
                SimulatedCapes = ReadInt(cfg, CrowdSection, "capes", crowd.SimulatedCapes),
                NameplateDistance = ReadFloat(cfg, NameplateSection, "distance", crowd.NameplateDistance),
                ShowOwnName = ReadBool(cfg, NameplateSection, "own", crowd.ShowOwnName),
                ShowPlayerNames = ReadBool(cfg, NameplateSection, "players", crowd.ShowPlayerNames),
                ShowNpcNames = ReadBool(cfg, NameplateSection, "npcs", crowd.ShowNpcNames),
                ShowMonsterNames = ReadBool(cfg, NameplateSection, "monsters", crowd.ShowMonsterNames),
            },
        };
        var sane = GraphicsRules.Sanitize(g);
        CrowdSettings.Apply(sane.Crowd);
        return sane;
    }

    private static readonly (string Section, string Key)[] LegacyKeys =
    {
        (GraphicsSection, "shadows"), (GraphicsSection, "ssao"), (GraphicsSection, "volumetric_fog"),
        (GraphicsSection, "capes"), (GraphicsSection, "upscale_quality"), (VideoSection, "vsync"),
        (EffectsSection, "others"), (HudSection, "show_stats"),
    };

    public static void Save()
    {
        if (SettingsSavePath.Length == 0)
            SettingsSavePath = Path.Combine(InstallDir(), SettingsFileName);

        var cfg = new ConfigFile();
        cfg.Load(SettingsSavePath);
        foreach (var (section, key) in LegacyKeys)
            if (cfg.HasSectionKey(section, key)) cfg.EraseSectionKey(section, key);

        var persisted = BenchSnapshot.Persisted(new PersistedGraphics(Graphics, FpsLimit, VSyncMode));
        var g = persisted.Graphics;
        cfg.SetValue("server", "host", ServerHost);
        cfg.SetValue("server", "login_port", ServerPort);
        cfg.SetValue("server", "game_port", GamePort);
        cfg.SetValue("server", "version", ServerVersion);
        cfg.SetValue("server", "ping_enabled", PingEnabled);
        cfg.SetValue("server", "development", Development);
        cfg.SetValue("quests", "legacy_fallback", LegacyQuestFallback);
        if (PluginDirs.Length > 0) cfg.SetValue("plugins", "dirs", PluginDirs);
        foreach (var (id, on) in _pluginEnabled) cfg.SetValue("plugins", id, on);
        cfg.SetValue(VideoSection, "mode", (int)WindowMode);
        cfg.SetValue(VideoSection, "width", WinWidth);
        cfg.SetValue(VideoSection, "height", WinHeight);
        cfg.SetValue(VideoSection, "monitor", Monitor);
        cfg.SetValue(VideoSection, "ui_scale", UiScale);
        cfg.SetValue(VideoSection, "name_plate_scale", NamePlateScale);
        cfg.SetValue("game", "language", (int)Language);
        cfg.SetValue(VideoSection, "touch_ui", (int)TouchUi);
        cfg.SetValue(VideoSection, "vsync_mode", (int)persisted.Sync);
        cfg.SetValue(GraphicsSection, "shadow_quality", (int)g.Shadows);
        cfg.SetValue(GraphicsSection, "shadow_distance", g.ShadowDistance);
        cfg.SetValue(GraphicsSection, "water_refraction", g.WaterRefraction);
        cfg.SetValue(GraphicsSection, "dynamic_resolution", g.DynamicResolution);
        cfg.SetValue(GraphicsSection, "ao_quality", (int)g.AmbientOcclusion);
        cfg.SetValue(GraphicsSection, "fog_quality", (int)g.VolumetricFog);
        cfg.SetValue(GraphicsSection, "bloom", g.Bloom);
        cfg.SetValue(GraphicsSection, "fx_layer", FxLayer);
        cfg.SetValue(GraphicsSection, "clouds", g.Clouds);
        cfg.SetValue(GraphicsSection, "aa", (int)g.AntiAlias);
        cfg.SetValue(GraphicsSection, "upscale", (int)g.Upscale);
        cfg.SetValue(GraphicsSection, "render_scale", g.RenderScale);
        cfg.SetValue(GraphicsSection, "view_distance", g.ViewDistance);
        cfg.SetValue(GraphicsSection, "object_detail", g.ObjectDetail);
        cfg.SetValue(GraphicsSection, "terrain_detail", g.TerrainDetail);
        cfg.SetValue(GraphicsSection, "texture_quality", (int)g.Textures);
        cfg.SetValue(GraphicsSection, "anisotropy", (int)g.Anisotropy);
        cfg.SetValue(GraphicsSection, "weather_density", g.WeatherDensity);
        cfg.SetValue(GraphicsSection, "fps_limit", (int)persisted.Fps);
        cfg.SetValue(GraphicsSection, "background_fps", (int)BackgroundFps);
        cfg.SetValue(GraphicsSection, "brightness", Brightness);
        cfg.SetValue(GraphicsSection, "contrast", Contrast);
        cfg.SetValue(CrowdSection, "max_visible", g.Crowd.MaxVisiblePlayers);
        cfg.SetValue(CrowdSection, "detailed", g.Crowd.DetailedCharacters);
        cfg.SetValue(CrowdSection, "distance", g.Crowd.CharacterDistance);
        cfg.SetValue(CrowdSection, "shadows", (int)g.Crowd.CharacterShadows);
        cfg.SetValue(CrowdSection, "self_fx", (int)g.Crowd.SelfFx);
        cfg.SetValue(CrowdSection, "party_fx", (int)g.Crowd.PartyFx);
        cfg.SetValue(CrowdSection, "ally_fx", (int)g.Crowd.AllyFx);
        cfg.SetValue(CrowdSection, "enemy_fx", (int)g.Crowd.EnemyFx);
        cfg.SetValue(CrowdSection, "particles", g.Crowd.ParticleDensity);
        cfg.SetValue(CrowdSection, "capes", g.Crowd.SimulatedCapes);
        cfg.SetValue(NameplateSection, "distance", g.Crowd.NameplateDistance);
        cfg.SetValue(NameplateSection, "own", g.Crowd.ShowOwnName);
        cfg.SetValue(NameplateSection, "players", g.Crowd.ShowPlayerNames);
        cfg.SetValue(NameplateSection, "npcs", g.Crowd.ShowNpcNames);
        cfg.SetValue(NameplateSection, "monsters", g.Crowd.ShowMonsterNames);
        cfg.SetValue(HudSection, "perf_overlay", (int)PerfOverlay);
        cfg.SetValue("hotbar", "locked", HotbarLocked);
        cfg.SetValue("hotbar", "vertical", HotbarVertical);
        cfg.SetValue("hotbar", "extra_bars", HotbarExtraBars);
        for (int i = 0; i < _hotbarExtraPages.Length; i++)
            cfg.SetValue("hotbar", $"extra_page_{i}", _hotbarExtraPages[i]);
        cfg.SetValue("controls", "move_stick", MoveStickSensitivity);
        cfg.SetValue("controls", "look_stick", LookStickSensitivity);
        cfg.SetValue("controls", "cam_turn_speed", CamTurnSpeed);
        cfg.SetValue("controls", "cam_edge_pan", CamEdgePan);
        cfg.SetValue("controls", "cam_edge_pan_speed", CamEdgePanSpeed);
        cfg.SetValue(EffectsSection, "ambient", FxAmbient);
        cfg.SetValue(EffectsSection, "distance", g.FxDistance);
        cfg.SetValue(EffectsSection, "damage_numbers", DamageNumbers);
        cfg.SetValue(HudSection, "combat_log", CombatLog);
        cfg.SetValue("audio", "enabled", AudioEnabled);
        cfg.SetValue("audio", "muted", AudioMuted);
        cfg.SetValue("audio", "master", MasterVolume);
        cfg.SetValue("audio", "music", MusicVolume);
        cfg.SetValue("audio", "sfx", SfxVolume);
        cfg.SetValue("audio", "ui", UiVolume);
        cfg.SetValue("audio", "voice", VoiceVolume);
        cfg.SetValue("fontstate", "tooltipheight", TooltipHeight);
        cfg.SetValue("fontstate", "tooltipbold", TooltipBold);
        cfg.SetValue("fontstate", "tooltipback", TooltipBack);
        for (int i = 0; i < _tooltipColors.Length; i++)
            cfg.SetValue("fontstate", $"tooltipcolor{i}", ArgbString(_tooltipColors[i]));

        var err = cfg.Save(SettingsSavePath);
        if (err != Error.Ok)
            GD.PushError($"[config] could not write {SettingsSavePath}: {err}");
    }

    public readonly record struct VideoState(VideoMode Mode, int Monitor, int Width, int Height, SyncMode Sync);

    public static VideoState Video => new(WindowMode, Monitor, WinWidth, WinHeight, VSyncMode);

    public static void SetVideo(VideoState video)
    {
        bool paceChanged = video.Sync != VSyncMode || video.Monitor != Monitor;
        WindowMode = video.Mode;
        Monitor = video.Monitor;
        WinWidth = Mathf.Max(MinWindowWidth, video.Width);
        WinHeight = Mathf.Max(MinWindowHeight, video.Height);
        VSyncMode = video.Sync;
        ApplyVideo();
        if (DisplayServer.GetName() != "headless") ApplyFrameCap();
        Save();
        if (paceChanged) GraphicsChanged?.Invoke();
    }

    public static void SetGraphics(GraphicsOptions options, FpsCap fps, FpsCap background)
    {
        var before = Graphics;
        bool capsChanged = fps != FpsLimit || background != BackgroundFps || _benchFps != null;
        BenchSnapshot.Release();
        _benchFps = null;
        ApplyOptions(options);
        FpsLimit = fps;
        BackgroundFps = background;
        Save();
        if (before == Graphics && !capsChanged) return;
        ApplyGraphicsToViewport();
        GraphicsChanged?.Invoke();
        if (EffectsDiffer(before, Graphics)) EffectsChanged?.Invoke();
    }

    public static void SetTone(float brightness, float contrast)
    {
        float b = Mathf.Clamp(brightness, ToneMin, ToneMax);
        float c = Mathf.Clamp(contrast, ToneMin, ToneMax);
        if (Mathf.IsEqualApprox(b, Brightness) && Mathf.IsEqualApprox(c, Contrast)) return;
        Brightness = b;
        Contrast = c;
        Save();
        ToneChanged?.Invoke();
    }

    public static void SetPerfOverlay(PerfOverlayMode mode)
    {
        if (PerfOverlay == mode) return;
        PerfOverlay = mode;
        Save();
    }

    private static bool EffectsDiffer(GraphicsOptions a, GraphicsOptions b) =>
        a.FxDistance != b.FxDistance || a.Crowd.SelfFx != b.Crowd.SelfFx || a.Crowd.PartyFx != b.Crowd.PartyFx
        || a.Crowd.AllyFx != b.Crowd.AllyFx || a.Crowd.EnemyFx != b.Crowd.EnemyFx
        || !Mathf.IsEqualApprox(a.Crowd.ParticleDensity, b.Crowd.ParticleDensity);

    private static void ApplyOptions(GraphicsOptions options)
    {
        var sane = GraphicsRules.Sanitize(options);
        CrowdSettings.Apply(sane.Crowd);
        Graphics = sane with { Crowd = CrowdSettings.Current };
    }

    public static void ApplyBenchOverrides(GraphicsPreset? preset, float? renderScale, int? fps)
    {
        if (preset == null && renderScale == null && fps == null) return;
        BenchSnapshot.Begin(new PersistedGraphics(Graphics, FpsLimit, VSyncMode));
        var options = preset is { } p ? GraphicsPresets.Apply(p, Graphics) : Graphics;
        if (renderScale is { } scale)
            options = options with
            {
                RenderScale = scale,
                DynamicResolution = false,
                Upscale = scale < GraphicsRules.SupersampleThreshold && options.Upscale == UpscaleMode.Off
                    ? UpscaleMode.Fsr1
                    : options.Upscale,
            };
        ApplyOptions(options);
        if (fps is { } cap)
        {
            _benchFps = cap;
            VSyncMode = SyncMode.Off;
            ApplyVideo();
        }
        ApplyGraphicsToViewport();
        GraphicsChanged?.Invoke();
        EffectsChanged?.Invoke();
        GD.Print($"[config] bench overrides: preset={preset?.ToString() ?? "saved"} scale={RenderScale:0.00} "
                 + $"fps={TargetFps} vsync={VSyncMode}");
    }

    public static void EndBenchOverrides()
    {
        if (!BenchSnapshot.Active) return;
        var saved = BenchSnapshot.End();
        _benchFps = null;
        ApplyOptions(saved.Graphics);
        FpsLimit = saved.Fps;
        VSyncMode = saved.Sync;
        ApplyVideo();
        ApplyGraphicsToViewport();
        GraphicsChanged?.Invoke();
        EffectsChanged?.Invoke();
    }

    public static void RefineDetectedPreset(GraphicsPreset adapterPick, double probeGpuMs)
    {
        var refined = GraphicsAutoDetect.Refine(adapterPick, probeGpuMs);
        GD.Print($"[config] gpu probe {probeGpuMs:0.00} ms: preset {adapterPick} -> {refined}");
        if (refined == adapterPick || BenchSnapshot.Active) return;
        SetGraphics(GraphicsPresets.Apply(refined, Graphics), FpsLimit, BackgroundFps);
    }

    private static GraphicsPreset DetectPreset()
    {
        var kind = RenderingServer.GetVideoAdapterType() switch
        {
            RenderingDevice.DeviceType.DiscreteGpu => AdapterKind.Discrete,
            RenderingDevice.DeviceType.IntegratedGpu => AdapterKind.Integrated,
            RenderingDevice.DeviceType.VirtualGpu => AdapterKind.Virtual,
            RenderingDevice.DeviceType.Cpu => AdapterKind.Cpu,
            _ => AdapterKind.Other,
        };
        long memory = OS.GetMemoryInfo()["physical"].AsInt64();
        return GraphicsAutoDetect.Pick(kind, RenderingServer.GetVideoAdapterName(), memory, UpscaleSupported);
    }

    public static void SetFxLayer(bool on)
    {
        if (FxLayer == on) return;
        FxLayer = on;
        Save();
        GraphicsChanged?.Invoke();
    }

    private static float Vol(ConfigFile cfg, string key, float fallback) =>
        Mathf.Clamp((float)cfg.GetValue("audio", key, fallback).AsDouble(), 0f, 1f);

    public static void SetAudio(bool enabled, bool muted, float master, float music,
                                float sfx, float ui, float voice)
    {
        AudioEnabled = enabled;
        AudioMuted = muted;
        MasterVolume = Mathf.Clamp(master, 0f, 1f);
        MusicVolume = Mathf.Clamp(music, 0f, 1f);
        SfxVolume = Mathf.Clamp(sfx, 0f, 1f);
        UiVolume = Mathf.Clamp(ui, 0f, 1f);
        VoiceVolume = Mathf.Clamp(voice, 0f, 1f);
        Save();
        AudioChanged?.Invoke();
    }

    public static void SetEffects(bool ambient, bool damageNumbers, bool combatLog)
    {
        if (ambient == FxAmbient && damageNumbers == DamageNumbers && combatLog == CombatLog) return;
        FxAmbient = ambient;
        DamageNumbers = damageNumbers;
        CombatLog = combatLog;
        Save();
        EffectsChanged?.Invoke();
    }

    public static void CyclePerfOverlay() => SetPerfOverlay(PerfOverlays.Next(PerfOverlay));

    public static void SetHotbarLayout(bool locked, bool vertical, int extraBars)
    {
        HotbarLocked = locked;
        HotbarVertical = vertical;
        HotbarExtraBars = Mathf.Clamp(extraBars, 0, HotbarLayout.MaxBars - 1);
        Save();
    }

    public static void SetHotbarExtraPage(int extraBar, int page)
    {
        if (extraBar < 0 || extraBar >= _hotbarExtraPages.Length) return;
        _hotbarExtraPages[extraBar] = Mathf.Clamp(page, 0, HotbarLayout.Pages - 1);
        Save();
    }

    public static void SetControls(float camTurnSpeed, bool camEdgePan, float camEdgePanSpeed)
    {
        CamTurnSpeed = Mathf.Clamp(camTurnSpeed, CamTurnSpeedMin, CamTurnSpeedMax);
        CamEdgePan = camEdgePan;
        CamEdgePanSpeed = Mathf.Clamp(camEdgePanSpeed, CamEdgePanSpeedMin, CamEdgePanSpeedMax);
        Save();
    }

    public static void ApplyGraphicsToViewport()
    {
        if (DisplayServer.GetName() == "headless")
            return;
        ApplyFrameCap();
        if (Engine.GetMainLoop() is not SceneTree { Root: { } vp })
            return;
        HookFocus(vp);
        var g = Graphics;
        bool supported = UpscaleSupported;
        vp.Scaling3DScale = RenderScale;
        vp.Scaling3DMode = GraphicsRules.ScalingMode(g, supported);
        vp.FsrSharpness = FsrSharpness;
        vp.Msaa3D = GraphicsRules.Msaa(g.AntiAlias);
        vp.ScreenSpaceAA = GraphicsRules.ScreenSpaceAa(g.AntiAlias);
        vp.UseTaa = supported && g.AntiAlias == AaMode.Taa;
        vp.AnisotropicFilteringLevel = g.Anisotropy;
        vp.TextureMipmapBias = GraphicsRules.MipBias(g.Textures);
        vp.MeshLodThreshold = GraphicsRules.MeshLodThreshold(g.ObjectDetail);
        var shadows = GraphicsPresets.Shadows(g.Shadows);
        RenderingServer.DirectionalShadowAtlasSetSize(shadows.AtlasSize, true);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(shadows.Filter);
        RenderingServer.PositionalSoftShadowFilterSetQuality(shadows.Filter);
        var ao = GraphicsPresets.AmbientOcclusion(g.AmbientOcclusion);
        RenderingServer.EnvironmentSetSsaoQuality(ao.Quality, ao.HalfSize, AoAdaptiveTarget, ao.BlurPasses,
            AoFadeoutFrom, AoFadeoutTo);
        var fog = GraphicsPresets.Fog(g.VolumetricFog);
        RenderingServer.EnvironmentSetVolumetricFogVolumeSize(fog.VolumeSize, fog.VolumeDepth);
        RenderingServer.EnvironmentSetVolumetricFogFilterActive(fog.Filter);
    }

    private const float AoAdaptiveTarget = 0.5f;
    private const float AoFadeoutFrom = 50f;
    private const float AoFadeoutTo = 300f;

    private static void HookFocus(Window root)
    {
        if (_focusHooked) return;
        _focusHooked = true;
        root.FocusEntered += () => SetFocused(true);
        root.FocusExited += () => SetFocused(false);
    }

    private static void SetFocused(bool focused)
    {
        _focused = focused;
        ApplyFrameCap();
    }

    private static void ApplyFrameCap() =>
        Engine.MaxFps = _benchFps ?? FrameLimit.EngineCap(
            FrameCapFor(FpsValue(FpsLimit), FpsValue(BackgroundFps), _focused || BenchRunner.Active != null),
            VSync, DisplayServer.ScreenGetRefreshRate(DisplayServer.WindowGetCurrentScreen()));

    public static bool UpscaleSupported =>
        RenderingServer.GetCurrentRenderingMethod() == "forward_plus";

    public static void ApplyUiScale()
    {
        if (DisplayServer.GetName() == "headless")
            return;
        if (Engine.GetMainLoop() is SceneTree { Root: not null } tree)
            tree.Root.ContentScaleFactor = UiScale * Platform.MenuScale;
    }

    public static void SetStickSensitivity(float move, float look)
    {
        MoveStickSensitivity = Mathf.Clamp(move, StickSensitivityMin, StickSensitivityMax);
        LookStickSensitivity = Mathf.Clamp(look, StickSensitivityMin, StickSensitivityMax);
        Save();
    }

    internal static void PreviewUiScale(float scale)
    {
        UiScale = Mathf.Clamp(scale, UiScaleMin, UiScaleMax);
        ApplyUiScale();
    }

    public static void SetLanguage(LibreKO.Network.GameLanguage language)
    {
        if (Language == language)
            return;
        Language = language;
        Save();
    }

    public static void SetUiScale(float scale)
    {
        UiScale = Mathf.Clamp(scale, UiScaleMin, UiScaleMax);
        ApplyUiScale();
        Save();
    }

    public static void SetNamePlateScale(float scale)
    {
        var clamped = Mathf.Clamp(scale, NamePlateScaleMin, NamePlateScaleMax);
        if (Mathf.IsEqualApprox(clamped, NamePlateScale))
            return;
        NamePlateScale = clamped;
        NamePlate.Rescale();
        Save();
    }

    public static void ApplyVideo()
    {
        if (DisplayServer.GetName() == "headless")
            return;
        int screens = DisplayServer.GetScreenCount();
        if (Monitor >= 0 && Monitor < screens && DisplayServer.WindowGetCurrentScreen() != Monitor)
            DisplayServer.WindowSetCurrentScreen(Monitor);
        switch (WindowMode)
        {
            case VideoMode.Fullscreen:
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.ExclusiveFullscreen);
                break;
            case VideoMode.BorderlessFullscreen:
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
                break;
            default:
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
                int screen = DisplayServer.WindowGetCurrentScreen();
                var size = new Vector2I(WinWidth, WinHeight);
                DisplayServer.WindowSetSize(size);
                DisplayServer.WindowSetPosition(
                    DisplayServer.ScreenGetPosition(screen) + (DisplayServer.ScreenGetSize(screen) - size) / 2);
                break;
        }
        DisplayServer.WindowSetVsyncMode(VSyncMode switch
        {
            SyncMode.On => DisplayServer.VSyncMode.Enabled,
            SyncMode.Adaptive => DisplayServer.VSyncMode.Adaptive,
            SyncMode.Mailbox => DisplayServer.VSyncMode.Mailbox,
            _ => DisplayServer.VSyncMode.Disabled,
        });
    }

    private const string SettingsFileName = "settings.cfg";
    private const string WindowsFileName = "windows.cfg";
    private const string KeysFileName = "keys.cfg";
    private const string PresetsFileName = "presets.cfg";
    private const string DefaultsResPath = "res://settings.default.cfg";

    public static string SettingsSavePath { get; private set; } = "";

    public static bool InstallDirWritable { get; private set; } = true;

    public static string InstallDir() => OS.HasFeature("editor")
        ? ProjectSettings.GlobalizePath("res://")
        : Path.GetDirectoryName(OS.GetExecutablePath()) ?? ".";

    private static string UserDir() => ProjectSettings.GlobalizePath("user://");

    private static bool DirIsWritable(string dir)
    {
        try
        {
            string probe = Path.Combine(dir, ".gko_write_probe");
            File.WriteAllBytes(probe, System.Array.Empty<byte>());
            File.Delete(probe);
            return true;
        }
        catch (System.Exception)
        {
            return false;
        }
    }

    private static ConfigFile? _windowsCfg;

    private static ConfigFile WindowsCfg()
    {
        if (_windowsCfg != null) return _windowsCfg;
        _windowsCfg = new ConfigFile();
        _windowsCfg.Load(WindowsPath());
        return _windowsCfg;
    }

    public static Vector2 GetWindowPos(string id, Vector2 fallback)
    {
        var cfg = WindowsCfg();
        return cfg.HasSectionKey("pos", id) ? cfg.GetValue("pos", id, fallback).AsVector2() : fallback;
    }

    public static bool HasWindowPos(string id) => WindowsCfg().HasSectionKey("pos", id);

    public static void SaveWindowPos(string id, Vector2 pos)
    {
        var cfg = WindowsCfg();
        cfg.SetValue("pos", id, pos);
        ReportWindowsSave(cfg.Save(WindowsPath()));
    }

    public static void ForgetWindowPos(string id)
    {
        var cfg = WindowsCfg();
        if (!cfg.HasSectionKey("pos", id)) return;
        cfg.EraseSectionKey("pos", id);
        ReportWindowsSave(cfg.Save(WindowsPath()));
    }

    public static void ForgetWindowPositionsOnce(string migration, System.Collections.Generic.IEnumerable<string> ids)
    {
        var cfg = WindowsCfg();
        if (cfg.HasSectionKey("migrations", migration)) return;
        foreach (string id in ids)
            if (cfg.HasSectionKey("pos", id)) cfg.EraseSectionKey("pos", id);
        cfg.SetValue("migrations", migration, true);
        ReportWindowsSave(cfg.Save(WindowsPath()));
    }

    public static Vector2 GetWindowSize(string id, Vector2 fallback)
    {
        var cfg = WindowsCfg();
        return cfg.HasSectionKey("size", id) ? cfg.GetValue("size", id, fallback).AsVector2() : fallback;
    }

    public static void SaveWindowSize(string id, Vector2 size)
    {
        var cfg = WindowsCfg();
        cfg.SetValue("size", id, size);
        ReportWindowsSave(cfg.Save(WindowsPath()));
    }

    private static bool _windowsSaveFailed;

    private static void ReportWindowsSave(Error err)
    {
        if (err == Error.Ok || _windowsSaveFailed) return;
        _windowsSaveFailed = true;
        GD.PushError($"[config] could not write {WindowsPath()}: {err} — window layout will not persist");
    }

    private static string WindowsPath() => Path.Combine(
        InstallDirWritable ? InstallDir() : UserDir(), WindowsFileName);

    private static ConfigFile? _keysCfg;

    private static ConfigFile KeysCfg()
    {
        if (_keysCfg != null) return _keysCfg;
        _keysCfg = new ConfigFile();
        _keysCfg.Load(KeysPath());
        return _keysCfg;
    }

    public static string GetKeyBind(string id)
    {
        var cfg = KeysCfg();
        return cfg.HasSectionKey("keys", id) ? cfg.GetValue("keys", id, "").AsString() : "";
    }

    public static void SaveKeyBind(string id, string chord)
    {
        var cfg = KeysCfg();
        cfg.SetValue("keys", id, chord);
        ReportKeysSave(cfg.Save(KeysPath()));
    }

    public static void ClearKeyBinds()
    {
        var cfg = KeysCfg();
        if (cfg.HasSection("keys")) cfg.EraseSection("keys");
        ReportKeysSave(cfg.Save(KeysPath()));
    }

    public static string GetPadBind(string id)
    {
        var cfg = KeysCfg();
        return cfg.HasSectionKey("pad", id) ? cfg.GetValue("pad", id, "").AsString() : "";
    }

    public static void SavePadBind(string id, string chord)
    {
        var cfg = KeysCfg();
        cfg.SetValue("pad", id, chord);
        ReportKeysSave(cfg.Save(KeysPath()));
    }

    public static void ClearPadBinds()
    {
        var cfg = KeysCfg();
        if (cfg.HasSection("pad")) cfg.EraseSection("pad");
        ReportKeysSave(cfg.Save(KeysPath()));
    }

    private static bool _keysSaveFailed;

    private static void ReportKeysSave(Error err)
    {
        if (err == Error.Ok || _keysSaveFailed) return;
        _keysSaveFailed = true;
        GD.PushError($"[config] could not write {KeysPath()}: {err} — key bindings will not persist");
    }

    private static string KeysPath() => Path.Combine(
        InstallDirWritable ? InstallDir() : UserDir(), KeysFileName);

    private static ConfigFile? _presetsCfg;

    private static ConfigFile PresetsCfg()
    {
        if (_presetsCfg != null) return _presetsCfg;
        _presetsCfg = new ConfigFile();
        _presetsCfg.Load(PresetsPath());
        return _presetsCfg;
    }

    public static int[] GetPresetPlan(string character, string kind, int slot, int length)
    {
        var cfg = PresetsCfg();
        string key = $"{kind}{slot}";
        var values = new int[length];
        if (!cfg.HasSectionKey(character, key)) return values;

        var stored = cfg.GetValue(character, key, new int[0]).AsInt32Array();
        for (int i = 0; i < length && i < stored.Length; i++) values[i] = stored[i];
        return values;
    }

    public static void SavePresetPlan(string character, string kind, int slot, int[] values)
    {
        var cfg = PresetsCfg();
        cfg.SetValue(character, $"{kind}{slot}", values);
        ReportPresetsSave(cfg.Save(PresetsPath()));
    }

    private static bool _presetsSaveFailed;

    private static void ReportPresetsSave(Error err)
    {
        if (err == Error.Ok || _presetsSaveFailed) return;
        _presetsSaveFailed = true;
        GD.PushError($"[config] could not write {PresetsPath()}: {err} — stat presets will not persist");
    }

    private static string PresetsPath() => Path.Combine(
        InstallDirWritable ? InstallDir() : UserDir(), PresetsFileName);

    public static Color TooltipColor(int idx) =>
        _tooltipColors[Mathf.Clamp(idx, 0, _tooltipColors.Length - 1)];

    private static Color ReadTooltipColor(ConfigFile cfg, int idx)
    {
        string fallback = ArgbString(_tooltipColors[idx]);
        string s = cfg.GetValue("fontstate", $"tooltipcolor{idx}", fallback).AsString();
        return ParseArgb(s, _tooltipColors[idx]);
    }

    private static Color ParseArgb(string value, Color fallback)
    {
        string s = value.Trim();
        bool prefixedHex = s.StartsWith("0x", System.StringComparison.OrdinalIgnoreCase) || s.StartsWith("#");
        if (s.StartsWith("0x", System.StringComparison.OrdinalIgnoreCase)) s = s[2..];
        if (s.StartsWith("#")) s = s[1..];
        bool hasHexAlpha = false;
        foreach (char ch in s)
            if ((ch >= 'a' && ch <= 'f') || (ch >= 'A' && ch <= 'F')) { hasHexAlpha = true; break; }
        if (!prefixedHex && !hasHexAlpha)
        {
            if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int signed))
                return Argb(unchecked((uint)signed));
            if (uint.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint unsigned))
                return Argb(unsigned);
        }
        if (uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint hex))
            return Argb(hex);
        return fallback;
    }

    private static string ArgbString(Color c)
    {
        uint a = (uint)Mathf.Clamp(Mathf.RoundToInt(c.A * 255f), 0, 255);
        uint r = (uint)Mathf.Clamp(Mathf.RoundToInt(c.R * 255f), 0, 255);
        uint g = (uint)Mathf.Clamp(Mathf.RoundToInt(c.G * 255f), 0, 255);
        uint b = (uint)Mathf.Clamp(Mathf.RoundToInt(c.B * 255f), 0, 255);
        return $"{a:X2}{r:X2}{g:X2}{b:X2}";
    }

    private static Color Argb(uint argb) => new(
        ((argb >> 16) & 0xFF) / 255f,
        ((argb >> 8) & 0xFF) / 255f,
        (argb & 0xFF) / 255f,
        ((argb >> 24) & 0xFF) / 255f);

    private static void ApplyCommandLineOverrides()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--host="))
                ServerHost = arg["--host=".Length..];
            else if (arg.StartsWith("--login-port=") && int.TryParse(arg["--login-port=".Length..], out var port))
                ServerPort = port;
            else if (arg.StartsWith("--game-port=") && int.TryParse(arg["--game-port=".Length..], out var gport))
                GamePort = gport;
            else if (arg.StartsWith("--version=") && int.TryParse(arg["--version=".Length..], out var ver))
                ServerVersion = ver;
            else if (arg.StartsWith("--ping="))
                PingEnabled = arg["--ping=".Length..] is "1" or "true" or "True";
            else if (arg.StartsWith("--dev="))
                Development = arg["--dev=".Length..] is "1" or "true" or "True";
        }
    }
}
