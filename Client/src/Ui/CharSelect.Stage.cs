using Godot;
using LibreKO.Domain;

namespace LibreKO;

public partial class CharSelect
{
    private const float StageFov = 45f;
    private const float StageNear = 0.1f;
    private const float StageFillLightRange = 6f;
    private const float StageSceneryRadius = 190f;

    private const float CreateCameraDistance = 4.6f;
    private const float CreateCameraHeight = 1.25f;
    private const float CreateCameraAimHeight = 1.05f;
    private const float CreateCameraFov = 34f;
    private const float CreateCameraHeadHeight = 1.6f;
    private const float CreateZoomMin = 0.35f;
    private const float CreateZoomStep = 0.1f;
    private float _createZoom = 1f;

    private Terrain? _stageTerrain;
    private CharStage.Frame _stageFrame;
    private Sky? _stageSky;
    private Camera3D _stageCamera = null!;
    private float _stageStandYaw;
    private Vector3 _stageFacing = Vector3.Back;

    internal static int PreviewNation = Nations.Unknown;

    private int StageNation()
    {
        if (PreviewNation is Nations.Karus or Nations.ElMorad)
            return PreviewNation;
        if (Net.I.Nation is Nations.Karus or Nations.ElMorad)
            return Net.I.Nation;
        foreach (var c in _characters)
            return NationOf(c.Race);
        return Nations.ElMorad;
    }

    private Vector3 StageToWorld(Vector3 ko) =>
        _stageTerrain != null ? _stageTerrain.KoToWorld(ko.X, ko.Y, ko.Z)
                              : Coord.ToGodot(ko.X, ko.Y, ko.Z);

    private void BuildStage()
    {
        _stageSky = new Sky { Name = "Sky" };
        AddChild(_stageSky);

        var spot = CharStage.For(StageNation());
        var terrain = new Terrain { Name = "Terrain", RenderDistance = RenderRange.Terrain(Config.ViewDistanceMax) };
        AddChild(terrain);
        float groundY = 0f;
        if (terrain.BuildStem(spot.Stem) && terrain.SampleHeight(spot.StandX, spot.StandZ, out groundY))
        {
            _stageTerrain = terrain;
            _stageFrame = CharStage.Place(spot, groundY);
            if (KoScenery.Build(terrain, _stageFrame.Stand, StageSceneryRadius) is { } scenery)
                AddChild(scenery);
        }
        else
        {
            terrain.QueueFree();
            _stageFrame = CharStage.Place(spot, groundY);
            BuildFallbackGround();
        }

        Vector3 eye = StageToWorld(_stageFrame.Eye);
        Vector3 aim = StageToWorld(_stageFrame.Aim);
        Vector3 stand = StageToWorld(_stageFrame.Stand);

        _stageCamera = new Camera3D
        {
            Name = "SelectionCamera",
            Current = true,
            Fov = StageFov,
            Near = StageNear,
            Far = terrain.CameraFar,
        };
        AddChild(_stageCamera);
        _stageCamera.LookAtFromPosition(eye, aim, Vector3.Up);

        _stageStandYaw = -Coord.KoHeading(_stageFrame.Eye.X - _stageFrame.Stand.X, _stageFrame.Eye.Z - _stageFrame.Stand.Z);

        _characterAnchor = new Node3D
        {
            Name = "SelectedCharacter",
            Position = stand,
            RotationDegrees = new Vector3(0, _stageStandYaw, 0),
        };
        AddChild(_characterAnchor);

        var toCamera = (eye - stand) with { Y = 0f };
        toCamera = toCamera.LengthSquared() > 0.0001f ? toCamera.Normalized() : Vector3.Back;
        _stageFacing = toCamera;
        AddChild(new OmniLight3D
        {
            Name = "StandFill",
            Position = stand + toCamera * 2.2f + new Vector3(0, 2.6f, 0),
            OmniRange = StageFillLightRange,
            LightEnergy = 0.7f,
            LightColor = new Color(1f, 0.97f, 0.9f),
        });

        _stageSky.Tick(StageDayFraction, Weather.Sunny, eye);
    }

    private const float StageDayFraction = 0.42f;

    private void BuildFallbackGround()
    {
        AddChild(new MeshInstance3D
        {
            Name = "SelectionGround",
            Mesh = new PlaneMesh { Size = new Vector2(120, 120) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.20f, 0.28f, 0.14f),
                Roughness = 0.94f,
            },
        });
    }

    private void TickStage(double delta)
    {
        _stageSky?.Tick(StageDayFraction, Weather.Sunny, _stageCamera.GlobalPosition);
    }

    private void ZoomCreateCamera(int steps)
    {
        _createZoom = Mathf.Clamp(_createZoom + steps * CreateZoomStep, CreateZoomMin, 1f);
        FrameStageCamera(forCreate: true);
    }

    private void FrameStageCamera(bool forCreate)
    {
        if (_stageCamera == null) return;
        if (forCreate)
        {
            Vector3 stand = _characterAnchor.Position;
            float closeness = (1f - _createZoom) / (1f - CreateZoomMin);
            float eyeY = Mathf.Lerp(CreateCameraHeight, CreateCameraHeadHeight, closeness);
            float aimY = Mathf.Lerp(CreateCameraAimHeight, CreateCameraHeadHeight, closeness);
            _stageCamera.Fov = CreateCameraFov;
            _stageCamera.LookAtFromPosition(
                stand + _stageFacing * CreateCameraDistance * _createZoom + new Vector3(0, eyeY, 0),
                stand + new Vector3(0, aimY, 0),
                Vector3.Up);
            return;
        }
        _stageCamera.Fov = StageFov;
        _stageCamera.LookAtFromPosition(StageToWorld(_stageFrame.Eye), StageToWorld(_stageFrame.Aim), Vector3.Up);
    }
}
