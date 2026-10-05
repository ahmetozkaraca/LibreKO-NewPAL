using Godot;
using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class FxDefinitionTests
{
    private const string Impact = """
    {"name":"fire_sword_target0_1","scaleMode":0,"life":10.0,"velocity":2.5,"centreY":0.4,"parts":[
      {"type":"Particles","blend":"add","srcBlend":5,"destBlend":2,"renderFlags":455,"tex":["spark"],
       "frameCount":1,"texFPS":1.0,"life":0.2,"fadeIn":0.0,"fadeOut":0.0,"startTime":0.0,
       "numParticles":10,"numCreate":5,"sizeMin":1.0,"sizeMax":4.0,"lifeMin":0.0,"lifeMax":0.28,
       "emitInterval":0.01,"emitType":1,"spread":50.0,"gatherPoint":null,"speed":15.0,
       "gravity":[0.0,-30.0,0.0],"sizeVel":[10.0,-30.0],"colorLUT":[[1,1,1,1],[0.5,0.2,0,0.5]]},
      {"type":"BillBoard","blend":"add","srcBlend":5,"destBlend":2,"renderFlags":1479,"tex":["a","b"],
       "frameCount":3,"texFPS":15.0,"life":0.14,"fadeIn":0.0,"fadeOut":0.3,"startTime":0.05,
       "rotVel":[0.2,0.0,0.0],"sizeW":1.8,"sizeH":13.0,"num":6,"sizeVel":[0.0,0.0],"sizeAccel":[-17.0,50.0],
       "autoSpin":false,"rotEnable":false,"rot":[0,0,0],"frameWrap":true,
       "matrix":[0,1,0,0, -1,0,0,0, 0,0,1,0, 0,0,0,1]},
      {"type":"BottomBoard","blend":"alpha","tex":["ring"],"frameCount":1,"texFPS":0.0,"life":0.0,
       "flat":true,"autoSpin":true,"rotVel":[0,0,0],"gap":0.05,"mirroredQuarterUv":true,
       "atlas":[4,2],"atlasFrames":12},
      {"type":"Mesh","blend":"add","tex":[],"frameCount":1,"life":1.5,"fadeIn":0.2,"fadeOut":0.5,
       "startTime":0.1,"meshRef":"shell","meshFps":0.0,"unitScale":[2,2,2],"viewFix":null},
      {"type":"Sound","life":0.0}
    ]}
    """;

    private static FxDefinition Parsed() => FxDefinitionParser.Parse(Impact)!;

    [Fact]
    public void PartsKeepTheirKindAndOrder()
    {
        var def = Parsed();

        Assert.Equal("fire_sword_target0_1", def.Name);
        Assert.Equal(2.5f, def.Velocity);
        Assert.Equal(0.4f, def.CentreY);
        Assert.Equal(
            new[] { FxPartKind.Particles, FxPartKind.Billboard, FxPartKind.Ground, FxPartKind.Mesh, FxPartKind.Unknown },
            System.Array.ConvertAll(def.Parts, p => p.Kind));
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, System.Array.ConvertAll(def.Parts, p => p.Index));
    }

    [Fact]
    public void ParticleValuesAreReadOnce()
    {
        var p = Parsed().Parts[0];

        Assert.Equal(2, p.DestBlend);
        Assert.Equal(new[] { "spark" }, p.Textures);
        Assert.Equal(10, p.NumParticles);
        Assert.Equal(new Vector3(0f, -30f, 0f), p.Gravity);
        Assert.Equal(new Vector2(10f, -30f), p.SizeVel);
        Assert.False(p.Gather);
        Assert.Equal(Vector3.Zero, p.GatherPoint);
        Assert.Equal(2, p.ColorLut!.Length);
        Assert.Equal(new Color(0.5f, 0.2f, 0f, 0.5f), p.ColorLut[1]);
    }

    [Fact]
    public void MissingValuesFallBackToTheRetailDefaults()
    {
        var def = FxDefinitionParser.Parse("""{"parts":[{"type":"Particles","tex":["x"]}]}""")!;
        var p = def.Parts[0];

        Assert.Equal(FxPartDef.DefaultRenderFlags, p.RenderFlags);
        Assert.Equal(FxPartDef.DefaultSrcBlend, p.SrcBlend);
        Assert.Equal(FxPartDef.DefaultDestBlend, p.DestBlend);
        Assert.Equal(FxPartDef.DefaultParticlePool, p.NumParticles);
        Assert.Equal(1f, p.LifeMax);
        Assert.Equal(1, p.FrameCount);
        Assert.Equal(Vector3.One, p.UnitScale);
        Assert.Null(p.ColorLut);
        Assert.Null(p.EmitCentre);
    }

    [Fact]
    public void BillboardMatrixAndBoostComeFromTheDescriptor()
    {
        var b = Parsed().Parts[1];

        Assert.Equal(new[] { "a", "b" }, b.Textures);
        Assert.Equal(3, b.FrameCount);
        Assert.True(b.FrameWrap);
        Assert.Equal(0.2f, b.BillboardSpin);
        Assert.Equal(FxBlendMath.Pack(FxBlendMath.SrcAlpha, FxBlendMath.One, true, b.Num), b.BlendWord(true, b.BoardLayers));
        Assert.Equal(FxBlendMath.Pack(b.SrcBlend, b.DestBlend, true, b.Num), b.BlendWord(false, b.BoardLayers));
        Assert.True(b.NoDepthTest);
        Assert.True(b.DoubleSided);
        var basis = b.KoMatrixBasis;
        Assert.Equal(new Vector3(0f, 1f, 0f), basis.Column0);
        Assert.Equal(new Vector3(-1f, 0f, 0f), basis.Column1);
    }

    [Fact]
    public void GroundBoardSpinsByDefaultAndClampsItsAtlas()
    {
        var g = Parsed().Parts[2];

        Assert.Equal(FxBlendMath.Pack(FxPartDef.DefaultSrcBlend, FxPartDef.DefaultDestBlend, true, 1), g.BlendWord(false, g.BoardLayers));
        Assert.Equal(Mathf.DegToRad(FxPartDef.AutoSpinDegrees), g.BillboardSpin, 5);
        Assert.True(g.MirroredQuarterUv);
        Assert.Equal(0.05f, g.Gap);
        Assert.True(g.HasAtlas);
        Assert.Equal(4, g.AtlasCols);
        Assert.Equal(2, g.AtlasRows);
        Assert.Equal(8, g.AtlasFrames);
        Assert.True(g.LiteSkips);
    }

    [Fact]
    public void AnEndlessPartLoopsTheEffect()
    {
        var finite = FxDefinitionParser.Parse("""{"parts":[{"type":"BillBoard","tex":["a"],"life":0.5}]}""")!;

        Assert.True(Parsed().LoopsForever);
        Assert.False(finite.LoopsForever);
    }

    [Fact]
    public void ParticleOrbitTurnsAgainstTheDescriptorRotation()
    {
        var def = FxDefinitionParser.Parse("""{"parts":[{"type":"Particles","tex":["x"],"ptRotVel":2.5}]}""")!;

        Assert.Equal(-2.5f, def.Parts[0].OrbitRate);
    }

    [Fact]
    public void MeshesWithoutRenderFlagsWriteDepth()
    {
        var def = FxDefinitionParser.Parse("""
            {"parts":[{"type":"Mesh","meshRef":"a"},{"type":"Mesh","meshRef":"b","renderFlags":256}]}
            """)!;

        Assert.False(def.Parts[0].HasRenderFlags);
        Assert.True(def.Parts[0].MeshWritesDepth);
        Assert.True(def.Parts[1].HasRenderFlags);
        Assert.False(def.Parts[1].MeshWritesDepth);
    }

    [Fact]
    public void DefaultRenderFlagsBlend()
    {
        var def = FxDefinitionParser.Parse("""{"parts":[{"type":"Particles","tex":["x"]}]}""")!;

        Assert.True(def.Parts[0].Blended);
        Assert.False(def.Parts[0].WritesDepth);
    }

    [Fact]
    public void OneShotEndsWhenItsLastPartEnds()
    {
        var def = Parsed();

        float particleEnd = 0.2f + 0.28f;
        float boardEnd = 0.05f + 0.14f + 0.3f;
        float meshEnd = 0.1f + 0.2f + 1.5f + 0.5f;
        Assert.Equal(particleEnd, def.Parts[0].End, 4);
        Assert.Equal(boardEnd, def.Parts[1].End, 4);
        Assert.Equal(meshEnd, def.OneShotLife(FxGrade.Full), 4);
        Assert.Equal(boardEnd, def.OneShotLife(FxGrade.Lite), 4);
    }

    [Fact]
    public void OneShotNeverOutlivesAShorterDescriptorLife()
    {
        var def = FxDefinitionParser.Parse(
            """{"life":0.3,"parts":[{"type":"BillBoard","tex":["a"],"life":2.0}]}""")!;

        Assert.Equal(0.3f, def.OneShotLife(FxGrade.Full), 4);
    }

    [Fact]
    public void EndlessPartsInAOneShotPlayOneTextureCycle()
    {
        var def = FxDefinitionParser.Parse("""
            {"parts":[{"type":"BillBoard","tex":["a"],"frameCount":4,"texFPS":8.0,"startTime":0.1},
                      {"type":"BillBoard","tex":["b"]}]}
            """)!;

        Assert.Equal(float.PositiveInfinity, def.Parts[0].VisibleEnd);
        Assert.Equal(0.1f + 4f / 8f, def.OneShotLife(FxGrade.Full), 4);
        Assert.Equal(FxPartDef.SilentFrameSeconds, def.Parts[1].OneShotEnd, 4);
    }

    [Fact]
    public void ColourRampReplacesTheParticleFades()
    {
        var withRamp = new FxPartDef { Kind = FxPartKind.Particles, LifeMax = 0.5f, FadeIn = 0.2f, FadeOut = 0.3f,
            ColorLut = new[] { Colors.White } };
        var withoutRamp = new FxPartDef { Kind = FxPartKind.Particles, LifeMax = 0.5f, FadeIn = 0.2f, FadeOut = 0.3f };

        Assert.Equal(0.5f, withRamp.ParticleLife, 4);
        Assert.Equal(1.0f, withoutRamp.ParticleLife, 4);
    }

    [Fact]
    public void EmissionMatchesTheDescriptorRate()
    {
        var p = Parsed().Parts[0];
        var burst = new FxPartDef { Kind = FxPartKind.Particles, Life = 0.1f, EmitInterval = 0.5f, NumCreate = 40, NumParticles = 12 };
        var steady = new FxPartDef { Kind = FxPartKind.Particles, NumParticles = 7 };

        Assert.False(p.SingleBurst);
        Assert.Equal(10, p.ParticleAmount);
        Assert.Equal(0.01f / p.ParticleLife, p.Explosiveness, 4);
        Assert.True(burst.SingleBurst);
        Assert.Equal(12, burst.ParticleAmount);
        Assert.Equal(7, steady.ParticleAmount);
    }

    [Fact]
    public void FadeAndBlinkFollowThePartClock()
    {
        var part = new FxPartDef { Life = 1f, FadeIn = 0.5f, FadeOut = 0.5f, HideTime = 0.2f, ShowTime = 0.3f };

        Assert.Equal(0.5f, part.FadeAlpha(0.25f), 4);
        Assert.Equal(1f, part.FadeAlpha(1f), 4);
        Assert.Equal(0.5f, part.FadeAlpha(1.75f), 4);
        Assert.False(part.BlinkHidden(0.1f));
        Assert.True(part.BlinkHidden(0.4f));
        Assert.False(part.BlinkHidden(0.55f));
    }

    [Fact]
    public void BillboardBoundsCoverTheQuadAcrossItsLife()
    {
        var b = new FxPartDef
        {
            Kind = FxPartKind.Billboard, Life = 1f, SizeW = 1f, SizeH = 1f,
            SizeVel = new Vector2(4f, 0f), InitVel = new Vector3(0f, 3f, 0f),
        };

        var bounds = b.BillboardBounds(scale: 2f);

        float reach = (2f + 4f) * 0.5f * Mathf.Sqrt2;
        Assert.Equal(-reach, bounds.Position.X, 3);
        Assert.Equal(3f + reach, bounds.End.Y, 3);
    }

    [Fact]
    public void ParticleBoundsReachTheFarthestParticle()
    {
        var p = new FxPartDef
        {
            Kind = FxPartKind.Particles, LifeMax = 1f, Speed = 2f, SizeMin = 1f, SizeMax = 3f,
            EmitBoxExtent = new Vector3(1f, 0f, 0f),
        };

        var bounds = p.ParticleBounds(scale: 1f);

        float reach = 2f + 3f * 0.5f + 1f;
        Assert.Equal(-(1f + reach), bounds.Position.X, 4);
        Assert.Equal(reach * 2f, bounds.Size.Y, 4);
    }

    [Fact]
    public void BrokenJsonIsNoDescriptor()
    {
        Assert.Null(FxDefinitionParser.Parse("{\"parts\":["));
        Assert.Null(FxDefinitionParser.Parse("[]"));
    }

    [Fact]
    public void ShapesAddThePivotAndSkipDegenerateSurfaces()
    {
        var shape = FxDefinitionParser.ParseShape("""
        {"base":{"pos":[0,0,0],"rot":[0,0,0,2],"scale":[1,2,1]},"wholeFrame":10.0,
         "posKeys":[[0,0,0],[0,1,0]],"posRate":15.0,"rotKeys":null,"rotRate":30.0,"scaleKeys":null,"scaleRate":30.0,
         "parts":[
           {"pivot":[1,0,0],"blend":"add","tex":null,"texs":["t0","t1"],"color":[1,0.5,0.5,0.8],
            "pos":[0,0,0, 1,0,0, 0,1,0],"uv":[0,0, 1,0, 0,1],"idx":[0,1,2]},
           {"pivot":[0,0,0],"blend":"add","tex":"x","texs":[],"color":[1,1,1,1],"pos":[0,0,0],"uv":[0,0],"idx":[0]},
           {"pivot":[0,0,0],"blend":"add","tex":"only","color":null,
            "pos":[0,0,0, 1,0,0, 0,1,0],"uv":[0,0, 1,0, 0,1],"idx":[0,1,2]}
         ]}
        """)!;

        Assert.Equal(Quaternion.Identity, shape.BaseRot);
        Assert.Equal(new Vector3(1f, 2f, 1f), shape.BaseScale);
        Assert.True(shape.Keyframed);
        Assert.Equal(15f, shape.PosRate);
        Assert.Null(shape.RotKeys);
        Assert.Equal(2, shape.Surfaces.Length);
        Assert.Equal(new Vector3(2f, 0f, 0f), shape.Surfaces[0].Vertices[1]);
        Assert.Equal(new[] { "t0", "t1" }, shape.Surfaces[0].Textures);
        Assert.Equal(0.8f, shape.Surfaces[0].Color.A, 4);
        Assert.Equal(new[] { "only" }, shape.Surfaces[1].Textures);
        Assert.Equal(Colors.White, shape.Surfaces[1].Color);
    }

    [Fact]
    public void KeyframesInterpolateAtTheirOwnRate()
    {
        var keys = new[] { Vector3.Zero, new Vector3(0f, 2f, 0f) };

        Assert.Equal(new Vector3(0f, 1f, 0f), FxShapeDef.SampleVec(keys, rate: 15f, frame: 1f));
        Assert.Equal(new Vector3(0f, 2f, 0f), FxShapeDef.SampleVec(keys, rate: 30f, frame: 5f));
    }
}
