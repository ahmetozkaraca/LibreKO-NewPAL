using Godot;
using System.Collections.Generic;

namespace LibreKO;

public partial class FxParticles : GpuParticles3D, IFxPart
{
    private const float LiteAmountRatio = 0.4f;
    private const float DirectionEpsilon = 1e-6f;
    private const float ExtentEpsilon = 1e-8f;

    private static readonly Dictionary<(FxPartDef Def, float Scale), ParticleProcessMaterial> Processes = new();
    private static readonly Dictionary<FxPartDef, GradientTexture1D?> Ramps = new();

    private FxPartDef _def = null!;
    private float _start;
    private float _emitEnd;
    private Vector3 _origin;
    private Vector3 _emitCentre;
    private FxShapeDef? _emitter;
    private bool _moves;
    private bool _shown;
    private bool _emitting;
    private bool _emitted;
    private Vector3 _placed;

    public FxPartDef Def => _def;
    public bool Animated => true;

    internal static FxParticles? Build(FxPartDef def, float scale, bool additive, bool lite)
    {
        var tex = Fx.FrameTexture(def, 0);
        if (tex == null) return null;
        var ramp = Ramp(def);
        var gp = new FxParticles
        {
            _def = def,
            Amount = def.ParticleAmount,
            Lifetime = def.ParticleLife,
            OneShot = def.SingleBurst,
            Explosiveness = def.Explosiveness,
            LocalCoords = false,
            CastShadow = ShadowCastingSetting.Off,
            VisibilityAabb = def.ParticleBounds(scale),
            ProcessMaterial = Process(def, scale, ramp),
            DrawPass1 = FxClock.Quad,
            MaterialOverride = FxParticleMaterial.Get(def, tex, additive, ramp != null),
            Visible = false,
            Emitting = false,
        };
        if (lite) gp.AmountRatio = LiteAmountRatio;
        gp._start = Mathf.Max(0f, def.StartTime);
        gp._emitEnd = def.Life > FxPartDef.Epsilon ? def.FadeIn + def.Life : def.Life;
        gp._origin = def.InitPos + (def.Gather ? def.GatherPoint : Vector3.Zero);
        if (def.EmitterRef != null && def.EmitCentre is { } centre && Fx.Shape(def.EmitterRef) is { } shape)
        {
            gp._emitter = shape;
            gp._emitCentre = centre;
        }
        gp._moves = def.InitVel != Vector3.Zero || def.Accel != Vector3.Zero || gp._emitter != null;
        gp._placed = gp._origin;
        gp.Position = gp._origin;
        return gp;
    }

    private static GradientTexture1D? Ramp(FxPartDef def)
    {
        if (Ramps.TryGetValue(def, out var cached)) return cached;
        GradientTexture1D? ramp = null;
        if (def.ColorLut is { Length: > 0 } lut)
        {
            var offsets = new float[lut.Length];
            for (int i = 0; i < lut.Length; i++) offsets[i] = lut.Length == 1 ? 0f : i / (float)(lut.Length - 1);
            ramp = new GradientTexture1D { Gradient = new Gradient { Offsets = offsets, Colors = lut } };
        }
        Ramps[def] = ramp;
        return ramp;
    }

    private static ParticleProcessMaterial Process(FxPartDef def, float scale, GradientTexture1D? ramp)
    {
        if (Processes.TryGetValue((def, scale), out var cached)) return cached;
        float speed = def.Speed * scale;
        Vector3 boxExtent = def.EmitBoxExtent * scale;
        Vector3 boxCentre = def.EmitBoxCentre * scale;
        Vector3 gatherPoint = def.Gather ? def.GatherPoint : Vector3.Zero;
        float lifeMax = Mathf.Max(FxPartDef.MinParticleLife, def.LifeMax);
        var pm = new ParticleProcessMaterial
        {
            Direction = def.EmitDir.LengthSquared() > DirectionEpsilon ? def.EmitDir.Normalized() : Vector3.Up,
            Spread = def.Spread,
            InitialVelocityMin = def.Gather ? 0f : speed,
            InitialVelocityMax = def.Gather ? 0f : speed,
            RadialVelocityMin = def.Gather ? -speed : 0f,
            RadialVelocityMax = def.Gather ? -speed : 0f,
            Gravity = def.Gravity,
            ScaleMin = (def.SizeMin + def.SizeOffset) * scale,
            ScaleMax = (def.SizeMax + def.SizeOffset) * scale,
            AngularVelocityMin = Mathf.RadToDeg(def.RollRate),
            AngularVelocityMax = Mathf.RadToDeg(def.RollRate),
            LifetimeRandomness = Mathf.Clamp((lifeMax - def.LifeMin) / def.ParticleLife, 0f, 1f),
        };
        if (boxExtent.LengthSquared() > ExtentEpsilon || def.Gather)
        {
            pm.EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box;
            pm.EmissionBoxExtents = boxExtent;
            pm.EmissionShapeOffset = boxCentre - gatherPoint;
        }
        else if (boxCentre.LengthSquared() > ExtentEpsilon)
        {
            pm.EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box;
            pm.EmissionBoxExtents = Vector3.Zero;
            pm.EmissionShapeOffset = boxCentre;
        }
        if (ramp != null) pm.ColorRamp = ramp;
        Processes[(def, scale)] = pm;
        return pm;
    }

    public void Launch(double spawnAt)
    {
        Display(false);
        Emit(false);
        Place(_origin);
    }

    public void Advance(float age)
    {
        float raw = age - _start;
        if (raw < 0f)
        {
            Display(false);
            Emit(false);
            return;
        }
        if (_emitEnd > FxPartDef.Epsilon && raw >= _emitEnd)
        {
            Emit(false);
            return;
        }
        if (_def.BlinkHidden(raw))
        {
            Display(false);
            return;
        }
        Display(true);
        Emit(true);
        if (_moves)
            Place(_origin + _def.InitVel * raw + 0.5f * _def.Accel * raw * raw + EmitterOffset(raw));
    }

    public void Retime(double spawnAt) { }

    public void Close()
    {
        Emit(false);
        Display(false);
    }

    public void Reveal(double now)
    {
        Display(true);
        Emit(true);
    }

    private void Display(bool shown)
    {
        if (_shown == shown) return;
        _shown = shown;
        Visible = shown;
    }

    private void Emit(bool emit)
    {
        if (_emitting == emit) return;
        _emitting = emit;
        if (!emit)
        {
            Emitting = false;
            return;
        }
        if (_emitted) Restart();
        else Emitting = true;
        _emitted = true;
    }

    private void Place(Vector3 at)
    {
        if (at == _placed) return;
        _placed = at;
        Position = at;
    }

    private Vector3 EmitterOffset(float t)
    {
        if (_emitter is not { } shape) return Vector3.Zero;
        var pos = Vector3.Zero;
        var rot = Quaternion.Identity;
        var scale = Vector3.One;
        if (shape.WholeFrame > 0f)
        {
            float frame = Mathf.PosMod(t * _def.EmitterFps, shape.WholeFrame);
            if (shape.PosKeys != null) pos = FxShapeDef.SampleVec(shape.PosKeys, shape.PosRate, frame);
            if (shape.ScaleKeys != null) scale = FxShapeDef.SampleVec(shape.ScaleKeys, shape.ScaleRate, frame);
            if (shape.RotKeys != null) rot = FxShapeDef.SampleQuat(shape.RotKeys, shape.RotRate, frame);
        }
        return pos + new Basis(rot) * (scale * _emitCentre);
    }
}
