using Godot;

namespace LibreKO;

public partial class Sky
{
    public float CloudBias;
    public float CloudScale = 0.00080f;
    public float CloudHeight = 700f;
    public float CloudDensity = 1.0f;
    public float CirrusAmount = 0.18f;
    public float WindSpeed = 1.0f;
    public float WindAngleDeg = 35f;
    public float SunCloudInfluence = 0.25f;
    public float CloudShadowStrength = 0.34f;
    public bool CloudsEnabled = true;

    public Vector3 MoonDir => _moonDir;
    public Vector3 SunDir => _sunDir;

    private Vector2 _cloudPan;
    private Vector2 _cirrusPan;
    private float _cloudCover = 0.45f;
    private float _coverTarget = 0.45f;
    private bool _coverInit;
    private float _sunBlock;
    private float _moonBlock;
    private float _moonLit;
    private Vector3 _sunDir = Vector3.Up;
    private Vector3 _moonDir = Vector3.Down;
    private Vector3 _followPos;
    private ShaderMaterial? _skyTexOn;

    private const float CirrusSpeedRatio = 2.4f;
    private const float CirrusScaleRatio = 0.4f;
    private const float MinCloudScale = 1e-6f;
    private const float CoverChangeRate = 0.12f;
    private const float BlockSettleRate = 1.2f;
    private const float CloudLitWhiten = 0.35f;
    private const float CloudLitNight = 0.62f;
    private const float CloudDarkBlend = 0.55f;
    private const float CloudDarkNight = 0.55f;
    private const float CloudDarkDay = 0.88f;
    private const float StormCloudBlend = 0.85f;
    private const float OvercastCirrusDim = 0.8f;
    private static readonly Color CloudDarkTint = new(0.44f, 0.48f, 0.56f);
    private static readonly Color CloudLitNightColor = new(0.07f, 0.09f, 0.14f);
    private static readonly Color CloudDarkNightColor = new(0.02f, 0.03f, 0.05f);
    private static readonly Color StormCloudLit = new(0.26f, 0.27f, 0.31f);
    private static readonly Color StormCloudDark = new(0.08f, 0.09f, 0.12f);

    private static readonly StringName EyeGlobal = "sky_eye";
    private static readonly StringName CloudPanGlobal = "sky_cloud_pan";
    private static readonly StringName CirrusPanGlobal = "sky_cirrus_pan";
    private static readonly StringName CloudCoverGlobal = "sky_cloud_cover";

    // At 16 u/s a cloud crossed the sun every ~40s and every shadow pulsed with it.
    private static float BaseWindSpeed(Weather w) => w switch
    {
        Weather.Windy => 11f,
        Weather.Rainy => 14f,
        Weather.Snow => 5.5f,
        _ => 4f,
    };

    private static float CoverFor(Weather w) => w switch
    {
        Weather.Windy => 0.62f,
        Weather.Rainy => 0.95f,
        Weather.Snow => 0.78f,
        _ => 0.45f,
    };

    private Vector2 WindDir
    {
        get
        {
            float a = Mathf.DegToRad(WindAngleDeg);
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        }
    }

    private void ProcessClouds(float dt)
    {
        var wind = WindDir;
        float speed = BaseWindSpeed(_lastWeather) * WindSpeed;
        _cloudPan += wind * speed * dt;
        _cirrusPan += wind * speed * CirrusSpeedRatio * dt;

        _cloudPan = _cloudPan.PosMod(1f / Mathf.Max(CloudScale, MinCloudScale));
        _cirrusPan = _cirrusPan.PosMod(1f / Mathf.Max(CloudScale * CirrusScaleRatio, MinCloudScale));

        _coverTarget = Mathf.Clamp(CoverFor(_lastWeather) + CloudBias, 0f, 1f);
        if (_coverInit) _cloudCover = Mathf.MoveToward(_cloudCover, _coverTarget, dt * CoverChangeRate);
        else { _cloudCover = _coverTarget; _coverInit = true; }

        float k = 1f - Mathf.Exp(-dt * BlockSettleRate);
        float sunTarget = CloudsEnabled && _sunDir.Y > 0f
            ? CloudField.CoverAt(CloudField.DeckHit(_followPos, _sunDir, CloudHeight), _cloudPan, CloudScale, _cloudCover)
            : 0f;
        _sunBlock = Mathf.Lerp(_sunBlock, sunTarget, k);

        float moonTarget = CloudsEnabled && _moonLit > SkyCurves.MoonVisibleAbove
            ? CloudField.CoverAt(CloudField.DeckHit(_followPos, _moonDir, CloudHeight), _cloudPan, CloudScale, _cloudCover)
            : 0f;
        _moonBlock = Mathf.Lerp(_moonBlock, moonTarget, k);
    }

    private float ApplyClouds(float day, float amb, float overcast, Color sunLight, Color horizon, Vector3 eye)
    {
        var litDay = sunLight.Lerp(Colors.White, CloudLitWhiten) * Mathf.Lerp(CloudLitNight, 1f, day);
        var darkDay = horizon.Lerp(CloudDarkTint, CloudDarkBlend) * Mathf.Lerp(CloudDarkNight, CloudDarkDay, day);
        var lit = CloudLitNightColor.Lerp(litDay, amb);
        var dark = CloudDarkNightColor.Lerp(darkDay, amb);
        if (_storm)
        {
            lit = lit.Lerp(StormCloudLit, StormCloudBlend);
            dark = dark.Lerp(StormCloudDark, StormCloudBlend);
        }

        if (!ReferenceEquals(_skyMat, _skyTexOn))
        {
            _skyMat.SetShaderParameter(Uniforms.CloudTex, CloudField.Texture);
            _skyTexOn = _skyMat;
        }
        RenderingServer.GlobalShaderParameterSet(EyeGlobal, new Vector2(eye.X, eye.Z));
        RenderingServer.GlobalShaderParameterSet(CloudPanGlobal, _cloudPan);
        RenderingServer.GlobalShaderParameterSet(CirrusPanGlobal, _cirrusPan);
        RenderingServer.GlobalShaderParameterSet(CloudCoverGlobal, CloudsEnabled ? _cloudCover : 0f);
        Push(Slot.CloudScale, CloudScale, ExactEpsilon);
        Push(Slot.CloudHeight, CloudHeight, ExactEpsilon);
        Push(Slot.CloudDensity, CloudsEnabled ? CloudDensity : 0f);
        Push(Slot.CloudLit, lit);
        Push(Slot.CloudDark, dark);
        Push(Slot.Cirrus, CloudsEnabled ? CirrusAmount * (1f - overcast * OvercastCirrusDim) : 0f);
        Push(Slot.SunDir, _sunDir);

        return 1f - SunCloudInfluence * _sunBlock;
    }

    public float CloudShadowAt(Vector3 world)
    {
        if (!CloudsEnabled) return 1f;
        var hit = new Vector2(world.X, world.Z) + CloudField.RayStep(_sunDir) * Mathf.Max(CloudHeight - world.Y, 0f);
        return 1f - CloudShadowStrength * CloudField.CoverAt(hit, _cloudPan, CloudScale, _cloudCover);
    }

}
