using Godot;
using LibreKO.Domain;

namespace LibreKO;

public enum FxPartKind { Unknown, Particles, Billboard, Ground, Mesh }

public sealed class FxDefinition
{
    public const float MinOneShotLife = 0.05f;

    public string Name = "";
    public int ScaleMode;
    public float Life;
    public float Velocity;
    public float CentreY;
    public FxPartDef[] Parts = System.Array.Empty<FxPartDef>();

    public const float MeshReach = 2f;

    public float OneShotLife(FxGrade grade)
    {
        float end = 0f;
        foreach (var part in Parts)
            if (Shows(part, grade))
                end = Mathf.Max(end, part.OneShotEnd);
        float life = Life > FxPartDef.Epsilon ? Mathf.Min(Life, end) : end;
        return Mathf.Max(MinOneShotLife, life);
    }

    public bool LoopsForever
    {
        get
        {
            foreach (var part in Parts)
                if (part.End <= FxPartDef.Epsilon) return true;
            return false;
        }
    }

    public FxPartDef? CorePart
    {
        get
        {
            FxPartDef? particles = null;
            foreach (var part in Parts)
            {
                if (part.Kind == FxPartKind.Billboard) return part;
                if (part.Kind == FxPartKind.Particles) particles ??= part;
            }
            return particles;
        }
    }

    public bool Shows(FxPartDef part, FxGrade grade) => grade switch
    {
        FxGrade.Full => true,
        FxGrade.Lite => !part.LiteSkips,
        FxGrade.Core => part == CorePart,
        _ => false,
    };

    private float _boundsScale = float.NaN;
    private Aabb _bounds;

    public Aabb Bounds(float scale)
    {
        if (scale == _boundsScale) return _bounds;
        _boundsScale = scale;
        _bounds = MeasureBounds(scale);
        return _bounds;
    }

    private Aabb MeasureBounds(float scale)
    {
        Aabb? all = null;
        foreach (var part in Parts)
        {
            Aabb? box = part.Kind switch
            {
                FxPartKind.Particles => part.ParticleBounds(scale),
                FxPartKind.Billboard or FxPartKind.Ground => part.BillboardBounds(scale),
                FxPartKind.Mesh => MeshBounds(part, scale),
                _ => null,
            };
            if (box is { } b) all = all is { } a ? a.Merge(b) : b;
        }
        return all ?? new Aabb(-Vector3.One, Vector3.One * 2f);
    }

    public float Radius(float scale)
    {
        var box = Bounds(scale);
        var lo = box.Position.Abs();
        var hi = (box.Position + box.Size).Abs();
        return lo.Max(hi).Length();
    }

    private static Aabb MeshBounds(FxPartDef part, float scale)
    {
        var unit = part.UnitScale.Abs() * scale;
        float reach = MeshReach * Mathf.Max(1f, Mathf.Max(unit.X, Mathf.Max(unit.Y, unit.Z)));
        var half = new Vector3(reach, reach, reach);
        return new Aabb(part.InitPos * 2f - half, half * 2f);
    }
}

public sealed class FxPartDef
{
    public const int RfAlphaBlending = 0x001;
    public const int RfDoubleSided = 0x004;
    public const int RfNotZWrite = 0x100;
    public const int RfNotZBuffer = 0x400;
    public const int DefaultRenderFlags = RfAlphaBlending | RfNotZWrite | RfDoubleSided;
    public const int DefaultSrcBlend = FxBlendMath.SrcAlpha;
    public const int DefaultDestBlend = FxBlendMath.InvSrcAlpha;
    public const int DefaultParticlePool = 16;
    public const float Epsilon = 0.001f;
    public const float SilentFrameSeconds = 0.05f;
    public const float AutoSpinDegrees = 50f;
    public const float SpinEpsilon = 1e-4f;
    public const float BoundsHorizon = 10f;
    public const float BoundsLimit = 400f;
    public const float MinBillboardSize = 0.01f;
    public const float MinAnimatedSize = 0.001f;
    public const float MinParticleLife = 0.01f;
    public const float MaxExplosiveness = 0.85f;

    public int Index;
    public FxPartKind Kind;
    public int SrcBlend = DefaultSrcBlend;
    public int DestBlend = DefaultDestBlend;
    public int RenderFlags = DefaultRenderFlags;
    public bool HasRenderFlags;
    public string[] Textures = System.Array.Empty<string>();
    public int FrameCount = 1;
    public float TexFps;
    public bool HasAtlas;
    public int AtlasCols = 1;
    public int AtlasRows = 1;
    public int AtlasFrames = 1;

    public float Life;
    public float FadeIn;
    public float FadeOut;
    public float HideTime;
    public float ShowTime;
    public float StartTime;
    public Vector3 InitPos;
    public Vector3 InitVel;
    public Vector3 Accel;
    public Vector3 RotVel;
    public Vector3 Rot;

    public int NumParticles = DefaultParticlePool;
    public int NumCreate = 1;
    public float SizeMin = 1f;
    public float SizeMax = 1f;
    public float SizeOffset;
    public float LifeMin;
    public float LifeMax = 1f;
    public float EmitInterval;
    public float Spread;
    public float Speed;
    public float RollRate;
    public float OrbitRate;
    public bool Gather;
    public Vector3 GatherPoint;
    public Vector3 EmitBoxCentre;
    public Vector3 EmitBoxExtent;
    public Vector3 EmitDir;
    public Vector3 Gravity;
    public Vector2 SizeVel;
    public bool VelAlign;
    public bool RotAbs;
    public Color[]? ColorLut;
    public string? EmitterRef;
    public Vector3? EmitCentre;
    public float EmitterFps = FxShapeDef.KeyRateDefault;

    public float SizeW = 1f;
    public float SizeH = 1f;
    public int Num = 1;
    public Vector2 SizeAccel;
    public bool AutoSpin;
    public bool RotEnable;
    public bool FrameWrap;
    public bool MirroredQuarterUv;
    public float Gap;
    public float[]? Matrix;

    public string? MeshRef;
    public float MeshFps = FxShapeDef.KeyRateDefault;
    public bool TextureLoop;
    public bool ShapeLoop;
    public bool ViewFix;
    public Vector3 UnitScale = Vector3.One;
    public Vector3 ScaleVel;
    public Vector3 ScaleAccel;
    public int TextureMoveDirection;
    public Vector2 TextureMove;

    public bool WritesDepth => (RenderFlags & RfNotZWrite) == 0;
    public bool MeshWritesDepth => !HasRenderFlags || WritesDepth;
    public bool DoubleSided => (RenderFlags & RfDoubleSided) != 0;
    public bool NoDepthTest => (RenderFlags & RfNotZBuffer) != 0;
    public bool Blended => (RenderFlags & RfAlphaBlending) != 0;
    public int BoardLayers => Mathf.Clamp(Num, 1, FxBlendMath.MaxLayers);
    public bool LiteSkips => Kind is FxPartKind.Mesh or FxPartKind.Ground;
    public bool HasColorRamp => ColorLut is { Length: > 0 };
    public bool Blinks => HideTime > Epsilon && ShowTime > Epsilon;

    public int BlendWord(bool forceAdditive, int layers) => forceAdditive
        ? FxBlendMath.Pack(FxBlendMath.SrcAlpha, FxBlendMath.One, true, layers)
        : FxBlendMath.Pack(SrcBlend, DestBlend, Blended, layers);

    public float ParticleLife =>
        Mathf.Max(MinParticleLife, LifeMax) + (HasColorRamp ? 0f : FadeIn + FadeOut);

    public bool SingleBurst => EmitInterval > Epsilon && Life > Epsilon && EmitInterval >= Life;

    public float Explosiveness =>
        ParticleLife > MinParticleLife ? Mathf.Clamp(EmitInterval / ParticleLife, 0f, MaxExplosiveness) : 0f;

    public int ParticleAmount =>
        SingleBurst ? Mathf.Clamp(NumCreate, 1, NumParticles)
        : EmitInterval > Epsilon ? Mathf.Clamp(Mathf.RoundToInt(ParticleLife * NumCreate / EmitInterval), 1, NumParticles)
        : NumParticles;

    public Aabb ParticleBounds(float scale)
    {
        float life = ParticleLife;
        float growth = Mathf.Max(0f, Mathf.Max(SizeVel.X, SizeVel.Y));
        float size = (Mathf.Max(SizeMax, SizeMin) + SizeOffset) * scale + life * growth;
        float travel = Speed * scale * life + 0.5f * Gravity.Length() * life * life;
        float reach = Mathf.Clamp(travel + size * 0.5f + 1f, 1f, BoundsLimit);
        Vector3 half = EmitBoxExtent * scale + new Vector3(reach, reach, reach);
        return new Aabb(EmitBoxCentre * scale - half, half * 2f);
    }

    public float End
    {
        get
        {
            if (Life <= Epsilon) return 0f;
            float end = StartTime + FadeIn + Life;
            return end + (Kind == FxPartKind.Particles ? ParticleLife : FadeOut);
        }
    }

    public float VisibleEnd => End > Epsilon ? End : float.PositiveInfinity;

    public bool BlinkHidden(float t) => Blinks && Mathf.PosMod(t, ShowTime + HideTime) >= ShowTime;

    public float FadeAlpha(float t)
    {
        float total = Life > Epsilon ? FadeIn + Life + FadeOut : 0f;
        if (total > Epsilon)
        {
            if (FadeIn > Epsilon && t < FadeIn) return Mathf.Clamp(t / FadeIn, 0f, 1f);
            if (FadeOut > Epsilon && t > FadeIn + Life) return Mathf.Clamp((total - t) / FadeOut, 0f, 1f);
            return 1f;
        }
        return FadeIn > Epsilon ? Mathf.Clamp(t / FadeIn, 0f, 1f) : 1f;
    }

    public float OneShotEnd
    {
        get
        {
            float end = End;
            if (end > Epsilon) return end;
            int frames = Mathf.Max(1, FrameCount);
            return StartTime + (TexFps > Epsilon ? frames / TexFps : SilentFrameSeconds);
        }
    }

    public float BillboardSpin
    {
        get
        {
            float spin = Kind == FxPartKind.Ground ? RotVel.Y : RotVel.X;
            if (AutoSpin && Mathf.Abs(spin) < SpinEpsilon) spin = Mathf.DegToRad(AutoSpinDegrees);
            return spin;
        }
    }

    public Basis KoMatrixBasis
    {
        get
        {
            if (Matrix is not { Length: 16 } m) return Basis.Identity;
            float R(int row, int col)
            {
                float v = m[row * 4 + col];
                return (row == 0) != (col == 0) ? -v : v;
            }
            return new Basis(
                new Vector3(R(0, 0), R(1, 0), R(2, 0)),
                new Vector3(R(0, 1), R(1, 1), R(2, 1)),
                new Vector3(R(0, 2), R(1, 2), R(2, 2)));
        }
    }

    public Basis RotBasis
    {
        get
        {
            var koBasis = Basis.FromEuler(new Vector3(
                Mathf.DegToRad(Rot.X), Mathf.DegToRad(Rot.Y), Mathf.DegToRad(Rot.Z)));
            var koQ = koBasis.GetRotationQuaternion();
            return new Basis(new Quaternion(koQ.X, -koQ.Y, -koQ.Z, koQ.W));
        }
    }

    public Basis ExplicitBasis => KoMatrixBasis * RotBasis;

    public Aabb BillboardBounds(float scale)
    {
        float horizon = Life > Epsilon ? FadeIn + Life + FadeOut : BoundsHorizon;
        float w = QuadraticMax(Mathf.Max(MinBillboardSize, SizeW * scale), SizeVel.X, SizeAccel.X, horizon);
        float h = QuadraticMax(Mathf.Max(MinBillboardSize, SizeH * scale), SizeVel.Y, SizeAccel.Y, horizon);
        var basis = KoMatrixBasis;
        float stretch = Mathf.Max(1f, Mathf.Max(basis.Column0.Length(), Mathf.Max(basis.Column1.Length(), basis.Column2.Length())));
        float reach = Mathf.Min(BoundsLimit, Mathf.Max(w, h) * 0.5f * Mathf.Sqrt2 * stretch);
        var lo = new Vector3(
            QuadraticMin(InitPos.X, InitVel.X, Accel.X, horizon),
            QuadraticMin(InitPos.Y, InitVel.Y, Accel.Y, horizon),
            QuadraticMin(InitPos.Z, InitVel.Z, Accel.Z, horizon));
        var hi = new Vector3(
            QuadraticMax(InitPos.X, InitVel.X, Accel.X, horizon),
            QuadraticMax(InitPos.Y, InitVel.Y, Accel.Y, horizon),
            QuadraticMax(InitPos.Z, InitVel.Z, Accel.Z, horizon));
        var limit = new Vector3(BoundsLimit, BoundsLimit, BoundsLimit);
        lo = (lo - new Vector3(reach, reach, reach)).Clamp(-limit, limit);
        hi = (hi + new Vector3(reach, reach, reach)).Clamp(-limit, limit);
        return new Aabb(lo, hi - lo);
    }

    private static float Quadratic(float p, float v, float a, float t) => p + v * t + 0.5f * a * t * t;

    private static float QuadraticMax(float p, float v, float a, float horizon)
    {
        float best = Mathf.Max(Quadratic(p, v, a, 0f), Quadratic(p, v, a, horizon));
        if (Mathf.Abs(a) > Epsilon)
        {
            float turn = -v / a;
            if (turn > 0f && turn < horizon) best = Mathf.Max(best, Quadratic(p, v, a, turn));
        }
        return best;
    }

    private static float QuadraticMin(float p, float v, float a, float horizon) =>
        -QuadraticMax(-p, -v, -a, horizon);
}

public sealed class FxShapeDef
{
    public const float KeyRateDefault = 30f;

    public Vector3 BaseScale = Vector3.One;
    public Quaternion BaseRot = Quaternion.Identity;
    public float WholeFrame;
    public Vector3[]? PosKeys;
    public Quaternion[]? RotKeys;
    public Vector3[]? ScaleKeys;
    public float PosRate = KeyRateDefault;
    public float RotRate = KeyRateDefault;
    public float ScaleRate = KeyRateDefault;
    public FxShapeSurface[] Surfaces = System.Array.Empty<FxShapeSurface>();

    public bool Keyframed => WholeFrame > FxPartDef.Epsilon && (PosKeys != null || RotKeys != null || ScaleKeys != null);

    public static Vector3 SampleVec(Vector3[] keys, float rate, float frame)
    {
        float kp = frame * rate / KeyRateDefault;
        int i = Mathf.Clamp((int)kp, 0, keys.Length - 1);
        int j = Mathf.Min(i + 1, keys.Length - 1);
        return keys[i].Lerp(keys[j], Mathf.Clamp(kp - i, 0f, 1f));
    }

    public static Quaternion SampleQuat(Quaternion[] keys, float rate, float frame)
    {
        float kp = frame * rate / KeyRateDefault;
        int i = Mathf.Clamp((int)kp, 0, keys.Length - 1);
        int j = Mathf.Min(i + 1, keys.Length - 1);
        return keys[i].Slerp(keys[j], Mathf.Clamp(kp - i, 0f, 1f));
    }
}

public sealed class FxShapeSurface
{
    public Vector3[] Vertices = System.Array.Empty<Vector3>();
    public Vector2[] Uvs = System.Array.Empty<Vector2>();
    public int[] Indices = System.Array.Empty<int>();
    public Color Color = Colors.White;
    public string[] Textures = System.Array.Empty<string>();
}
