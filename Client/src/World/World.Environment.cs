using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace LibreKO;

public partial class World
{
    private Terrain? _terrain;
    private Water? _water;
    private sealed class ObjInfo(SceneryBuilder.Item slot)
    {
        public string Name = "";
        public Vector3 KoPos;
        public Quaternion KoRot;
        public Vector3 Scale;
        public Vector3 Origin;
        public int EventId;
        public int EventType;
        public int Belong;
        public int NpcId;

        public MeshInstance3D? Mi => slot.Node;
        public Mesh? HitMesh => slot.Node?.Mesh ?? slot.Mesh;
        public Transform3D HitXform => slot.Node != null ? slot.Node.GlobalTransform : slot.Xform;
    }
    private readonly List<ObjInfo> _objects = new();
    private ObjInfo? _pickedObject;
    private SceneryBuilder? _scenery;
    private WalkableCells? _walkable;
    private RayProbe? _entityFloorProbe;
    private RayProbe? _selfFloorProbe;
    private ShapeCast3D? _selfOverlapProbe;

    private sealed class FxInfo
    {
        public Node3D Node = null!;
        public string Fx = "";
        public Vector3 KoPos;
        public Quaternion KoRot;
        public float Scale;
        public Vector3 Origin;
        public bool SunShafts;
        public float ShaftFade = -1f;
    }
    private readonly List<FxInfo> _mapFx = new();
    private readonly Dictionary<Node3D, int> _mapFxIndex = new();
    private FxRegistry.Entry? _pickedFx;
    private double _fxCullAccum;
    private double _mapHudAccum;
    private const double MapHudInterval = 1.0 / 12.0;
    private static float MapFxCullDist => Config.FxDistance;
    private const float MapFxAlwaysRadius = 6f;
    private static float MapFxSleepDist => Config.FxDistance + 30f;
    private const float MapFxFrustumMargin = 40f;
    private const float MapFxFrustumSleepMargin = 70f;
    private const double FxCullInterval = 0.2;
    private const int MapFxWakeBudget = 3;
    private readonly List<(float D2, int Index)> _fxWakeQueue = new();
    private readonly Plane[] _frustum = new Plane[FrustumPlanes];
    private const int FrustumPlanes = 6;
    private const string SunShaftFxMarker = "sunshain";
    private const float SunShaftMinShine = 0.02f;
    private Sky _sky = null!;
    private RichTextLabel _clockLabel = null!;
    private int _lastClockMin = -1;
    private Weather _lastClockWeather = (Weather)(-1);
    private const float DayCycleSeconds = 4f * 3600f;
    private float _dayFrac = 0.30f;
    private const int WireWeatherRain = 2;
    private const int WireWeatherSnow = 3;
    private const int WireWeatherLeaves = 4;
    private const int WireWeatherLeafRain = 5;

    private Weather _weather = Weather.Sunny;

    private void BuildClockHud()
    {
        var layer = new CanvasLayer { Layer = 64 };
        AddChild(layer);
        _clockLabel = new RichTextLabel
        {
            BbcodeEnabled = true, FitContent = true, ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.Off,
            CustomMinimumSize = new Vector2(MiniMap.SquareSize, HudAnchor.ClockHeight),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _clockLabel.AddThemeFontSizeOverride("normal_font_size", 14);
        _clockLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
        _clockLabel.AddThemeConstantOverride("outline_size", 4);
        _clockLabel.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        layer.AddChild(_clockLabel);
        HudPlacement.Clock.ApplyTo(_clockLabel);
        _clockLabel.Visible = Platform.PointerUi;
    }

    private void UpdateClock(float frac, Weather w)
    {
        if (_clockLabel == null) return;
        int tm = ((int)(frac * 1440f) % 1440 + 1440) % 1440;
        if (tm == _lastClockMin && w == _lastClockWeather) return;
        _lastClockMin = tm; _lastClockWeather = w;
        bool day = frac >= 0.25f && frac < 0.75f;
        string tc = day ? "#ffe08a" : "#9fb8e6";
        string ww = w switch { Weather.Rainy => "Rain", Weather.Snow => "Snow", Weather.Windy => "Windy", _ => "Clear" };
        _clockLabel.Text = $"[right][color={tc}]{tm / 60:00}:{tm % 60:00}[/color]  [color=#ccd6e6]{ww}[/color][/right]";
        SetExpBarClock($"{tm / 60:00}:{tm % 60:00}   {ww}");
    }

    private void BuildEnvironment()
    {
        _sky = new Sky { Name = "Sky" };
        AddChild(_sky);
        AddChild(new PerfOverlay { Name = nameof(PerfOverlay) });
        Net.I.WarpEvent += OnWarp;
        Net.I.TimeEvent += OnServerTime;
        Net.I.WeatherEvent += OnServerWeather;

        _dayFrac = 0.5f;
        _weather = Weather.Sunny;
        if (Net.I.LastTime is { } t)
            OnServerTime(t.Hour, t.Minute);
        if (Net.I.LastWeather is { } w)
            OnServerWeather(w.Type, w.Amount);
    }

    private void OnServerWeather(int type, int amount) => _weather = type switch
    {
        WireWeatherRain or WireWeatherLeafRain => Weather.Rainy,
        WireWeatherSnow => Weather.Snow,
        WireWeatherLeaves => Weather.Windy,
        _ => Weather.Sunny,
    };

    private void OnServerTime(int hour, int minute)
    {
        float frac = (hour * 60 + minute) / 1440f;
        _dayFrac = frac;
    }

    private void UpdateSky(double delta)
    {
        _dayFrac += (float)delta / DayCycleSeconds;
        _dayFrac -= Mathf.Floor(_dayFrac);
        var weather = _weather;
        _sky.Tick(_dayFrac, weather, _self?.Position ?? Vector3.Zero);
        UpdateClock(_dayFrac, weather);
        Audio.Ambience(weather switch
        {
            Weather.Rainy => Sfx.WeatherRainy,
            Weather.Windy => Sfx.WeatherWindy,
            _ => 0,
        });
    }

    private void ApplyViewDistance()
    {
        _terrain?.ApplyViewDistance();
        _scenery?.ApplyViewDistance(Config.ViewDistance, Config.ObjectDetail);
        if (_terrain != null) _water?.ApplyRange(_terrain.RenderDistance);
        ApplyCameraRange();
        ReapplyEntityRanges();
    }

    private void OnGraphicsChanged()
    {
        _sky?.ApplyGraphics();
        _water?.ApplyQuality();
        ApplyViewDistance();
        if (Cape.Enabled != Config.Capes)
        {
            Cape.Enabled = Config.Capes;
            RefreshAllCapes();
        }
    }

    private string[]? _fxNames;
    private int _fxIdx = -1;
    private Node3D? _fxPreview;
    private Node3D? _fxDebug;

    private void PreviewNextFx()
    {
        if (_fxNames == null)
        {
            var names = new System.Collections.Generic.List<string>();
            using (var f = Godot.FileAccess.Open("res://assets/fx/index.json", Godot.FileAccess.ModeFlags.Read))
                if (f != null && Json.ParseString(f.GetAsText()).AsGodotDictionary() is { } d)
                    foreach (var k in d.Keys) names.Add(k.AsString());
            names.Sort();
            _fxNames = names.ToArray();
        }
        if (_fxNames.Length == 0) { GD.Print("[fx] no baked effects (run tools/bake_fx.py)"); return; }
        if (GodotObject.IsInstanceValid(_fxPreview)) _fxPreview!.QueueFree();
        _fxIdx = (_fxIdx + 1) % _fxNames.Length;
        string name = _fxNames[_fxIdx];
        var pos = _self.Position + new Vector3(0, 1f, 0);
        _fxPreview = Fx.Spawn(name, this, pos);
    }

    private Vector3 GroundPos(float koX, float koZ, float serverY) =>
        GroundPos(koX, koZ, serverY, CapsuleHalf);

    private Vector3 GroundPos(float koX, float koZ, float serverY, float lift)
    {
        float y = serverY;
        if (_terrain != null && _terrain.SampleHeight(koX, koZ, out float gy))
            y = gy;
        return _terrain != null
            ? _terrain.KoToWorld(koX, y + lift, koZ)
            : Coord.ToGodot(koX, y + lift, koZ);
    }

    private const float StepUp = 0.7f;
    private const float EntityFloorProbeUp = 2f;
    private const float EntityFloorProbeDown = 0.5f;
    private const float GroundNormalProbe = 0.6f;
    private const float SelfFloorProbeDown = 2f;

    private bool MayHaveObjectFloor(float koX, float koZ) => _walkable != null && _walkable.MayHaveFloor(koX, koZ);

    private Vector3 EntityGroundPos(float koX, float koZ, float serverY, float lift)
    {
        var onTerrain = GroundPos(koX, koZ, serverY, lift);
        if (_terrain == null || !MayHaveObjectFloor(koX, koZ)) return onTerrain;
        float terrainFeetY = onTerrain.Y - lift;
        float anchorY = Mathf.Max(terrainFeetY, _terrain.KoToWorld(koX, serverY, koZ).Y);
        var probe = _entityFloorProbe ??= RayProbe.Attach(this, WorldCollisionLayer, null);
        if (!probe.Cast(new Vector3(onTerrain.X, anchorY + EntityFloorProbeUp, onTerrain.Z),
                new Vector3(onTerrain.X, terrainFeetY - EntityFloorProbeDown, onTerrain.Z), out var point, out var normal)
            || normal.Y < WalkableCells.FloorMinNormalY) return onTerrain;
        float floorY = point.Y;
        return floorY > terrainFeetY ? new Vector3(onTerrain.X, floorY + lift, onTerrain.Z) : onTerrain;
    }

    private void RegroundEntities()
    {
        foreach (var e in _ents.Values)
        {
            if (e.HasTarget) continue;
            SetEntityPosition(e, EntityGroundPos(e.KoX, e.KoZ, e.KoY, e.Lift));
            e.Grounded = true;
        }
    }

    private Vector3 GroundNormalAt(Vector3 world)
    {
        if (_terrain == null) return Vector3.Up;
        float d = GroundNormalProbe;
        float hx = HeightNear(world + new Vector3(d, 0, 0)) - HeightNear(world - new Vector3(d, 0, 0));
        float hz = HeightNear(world + new Vector3(0, 0, d)) - HeightNear(world - new Vector3(0, 0, d));
        return new Vector3(-hx, 2f * d, -hz).Normalized();
    }

    private float HeightNear(Vector3 world)
    {
        var (kx, kz) = WorldToKo(world);
        return _terrain != null && _terrain.SampleHeight(kx, kz, out float y) ? _terrain.KoToWorld(kx, y, kz).Y : world.Y;
    }

    private float ObjectFloorY(Vector3 atGodot, float feetY)
    {
        if (_selfBody == null || NoClip) return float.NegativeInfinity;
        var (koX, koZ) = WorldToKo(atGodot);
        if (!MayHaveObjectFloor(koX, koZ)) return float.NegativeInfinity;
        var probe = _selfFloorProbe ??= RayProbe.Attach(this, WorldCollisionLayer, _selfBody);
        if (!probe.Cast(new Vector3(atGodot.X, feetY + StepUp, atGodot.Z),
                new Vector3(atGodot.X, Mathf.Min(atGodot.Y, feetY) - SelfFloorProbeDown, atGodot.Z),
                out var point, out var normal))
            return float.NegativeInfinity;
        if (normal.Y < WalkableCells.FloorMinNormalY) return float.NegativeInfinity;
        return point.Y;
    }

    private bool CapsuleOverlaps()
    {
        if (_selfBody == null || _selfCapsule == null || NoClip) return false;
        var t = _selfBody.GlobalTransform;
        t.Origin += t.Basis * new Vector3(0, _selfCapsuleOffsetY, 0);
        if (_selfOverlapProbe == null)
        {
            _selfOverlapProbe = new ShapeCast3D
            {
                TopLevel = true, Enabled = false, Shape = _selfCapsule, CollisionMask = WorldCollisionLayer,
                Margin = 0f, MaxResults = 1, TargetPosition = Vector3.Zero,
            };
            _selfOverlapProbe.AddException(_selfBody);
            AddChild(_selfOverlapProbe);
        }
        _selfOverlapProbe.GlobalTransform = t;
        _selfOverlapProbe.ForceShapecastUpdate();
        return _selfOverlapProbe.IsColliding();
    }

    public bool ObjectsPending { get; private set; } = true;

    internal string AimMapFxCamera(string fxName, Vector3 koNear, float dist, float heightAbove,
        float yawDeg = float.NaN)
    {
        if (_camera == null || _terrain == null) return "no camera";
        int best = -1;
        float bestD2 = float.MaxValue;
        var want = _terrain.KoToWorld(koNear.X, koNear.Y, koNear.Z);
        for (int i = 0; i < _mapFx.Count; i++)
        {
            if (_mapFx[i].Fx != fxName) continue;
            float d2 = _mapFx[i].Origin.DistanceSquaredTo(want);
            if (d2 < bestD2) { bestD2 = d2; best = i; }
        }
        if (best < 0) return $"no map fx named {fxName}";

        var info = _mapFx[best];
        string where = AimTestCamera(info.Origin, dist, heightAbove, yawDeg);
        return $"fx[{best}] {info.Fx} ko=({info.KoPos.X:F1},{info.KoPos.Z:F1}) " +
               $"visible={info.Node.Visible} {where} cull={MapFxCullDist:F0}{DescribeFxParts(info.Node)}";
    }

    internal string AimTestCameraKo(Vector3 koPos, float dist, float heightAbove, float yawDeg = float.NaN)
    {
        if (_camera == null || _terrain == null) return "no camera";
        return AimTestCamera(_terrain.KoToWorld(koPos.X, koPos.Y, koPos.Z), dist, heightAbove, yawDeg);
    }

    private string AimTestCamera(Vector3 target, float dist, float heightAbove, float yawDeg)
    {
        Vector3 dir;
        if (float.IsNaN(yawDeg))
        {
            dir = _camera.GlobalPosition - target;
            dir.Y = 0f;
            dir = dir.LengthSquared() > 1e-4f ? dir.Normalized() : Vector3.Back;
        }
        else
        {
            float yaw = Mathf.DegToRad(yawDeg);
            dir = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
        }
        _camera.GlobalPosition = target + dir * dist + Vector3.Up * heightAbove;
        _camera.LookAt(target, Vector3.Up);
        _fxCullAccum = FxCullInterval;
        CullMapFx();
        var screen = _camera.UnprojectPosition(target);
        return $"camDist={_camera.GlobalPosition.DistanceTo(target):F1} screen=({screen.X:F0},{screen.Y:F0})";
    }

    private static string DescribeFxParts(Node node)
    {
        var sb = new System.Text.StringBuilder();
        void Visit(Node n)
        {
            if (n is MeshInstance3D mi)
            {
                sb.Append($" | {n.Name} vis={mi.Visible} aabb={mi.GetAabb().Size.X:F2}x{mi.GetAabb().Size.Y:F2}");
                if (mi.MaterialOverride is StandardMaterial3D m)
                    sb.Append($" blend={m.BlendMode} tr={m.Transparency} depth={m.DepthDrawMode} " +
                              $"noZTest={m.NoDepthTest} prio={m.RenderPriority} albedo={m.AlbedoColor} " +
                              $"tex={(m.AlbedoTexture != null ? m.AlbedoTexture.GetSize().ToString() : "none")}");
            }
            foreach (Node c in n.Kids()) Visit(c);
        }
        Visit(node);
        return sb.ToString();
    }

    private async Task BuildObjects()
    {
        ObjectsPending = true;
        if (_terrain == null) { ObjectsPending = false; return; }
        string stem = _terrain.ZoneStem;
        var objs = await Task.Run(() => KoObjects.LoadJson(stem));
        if (!Alive) return;
        if (objs == null) { ObjectsPending = false; return; }

        _scenery = new SceneryBuilder { Name = "Objects" };
        AddChild(_scenery);
        _objects.Clear();
        KoTextureAnim.Reset();
        _pickedObject = null; ClearPickCandidates();
        var items = new List<SceneryBuilder.Item>(objs.Names.Length);
        foreach (var o in objs.Items)
        {
            var slot = new SceneryBuilder.Item
            {
                Key = SafeModelName(o.Name),
                Xform = SceneryBuilder.PlacementTransform(_terrain, o.KoPos, o.Rot, o.Scale),
                Standalone = o.EventId > 0,
            };
            items.Add(slot);
            _objects.Add(new ObjInfo(slot)
            {
                Name = o.Name, KoPos = o.KoPos, KoRot = o.Rot, Scale = o.Scale, Origin = slot.Xform.Origin,
                EventId = o.EventId, EventType = o.EventType, Belong = o.Belong, NpcId = o.NpcId,
            });
        }

        RebuildWarpGates();
        RebuildAnvils();
        await _scenery.BuildAsync(items);
        if (!Alive) return;
        ObjectsPending = false;
    }

    private StaticBody3D? _objCollision;
    private void BuildObjectCollision()
    {
        if (_terrain == null) return;
        var coll = KoCollision.Load(_terrain.ZoneStem);
        if (coll == null)
        {
            return;
        }
        _walkable = new WalkableCells(_terrain.WorldExtent, KoHeightmap.KoCellSize);
        for (int i = 0; i + 2 < coll.Verts.Length; i += 3)
            _walkable.AddTriangle(coll.Verts[i], coll.Verts[i + 1], coll.Verts[i + 2]);
        var verts = new Vector3[coll.Verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            var v = coll.Verts[i];
            verts[i] = _terrain.KoToWorld(v.X, v.Y, v.Z);
        }
        var shape = new ConcavePolygonShape3D();
        shape.SetFaces(verts);
        _objCollision = new StaticBody3D { Name = "ObjectCollision" };
        _objCollision.AddChild(new CollisionShape3D { Shape = shape });
        AddChild(_objCollision);
    }

    private void BuildFxPlacements()
    {
        if (_terrain == null) return;
        _mapFx.Clear(); _mapFxIndex.Clear();
        _pickedFx = null; ClearPickCandidates();
        var fxs = KoFxPlacements.LoadJson(_terrain.ZoneStem);
        if (fxs == null || fxs.Items.Length == 0)
        {
            return;
        }

        var root = new Node3D { Name = "MapFx" };
        AddChild(root);
        int placed = 0, missing = 0;
        foreach (var pl in fxs.Items)
        {
            var origin = _terrain.KoToWorld(pl.KoPos.X, pl.KoPos.Y, pl.KoPos.Z);
            var node = Fx.Spawn(pl.Fx, root, origin);
            if (node == null) { missing++; continue; }
            var q = new Quaternion(pl.Rot.X, -pl.Rot.Y, -pl.Rot.Z, pl.Rot.W);
            if (q.LengthSquared() > 0.0001f)
                node.Quaternion = q.Normalized();
            if (pl.Scale > 0f && !Mathf.IsEqualApprox(pl.Scale, 1f))
                node.Scale = Vector3.One * pl.Scale;
            node.Visible = false;
            node.ProcessMode = ProcessModeEnum.Disabled;
            AttachFxAmbience(node, pl.Fx);
            FxLampLight.Attach(node, pl.Fx);
            _mapFxIndex[node] = _mapFx.Count;
            _mapFx.Add(new FxInfo
            {
                Node = node, Fx = pl.Fx, KoPos = pl.KoPos, KoRot = pl.Rot,
                Scale = pl.Scale > 0f ? pl.Scale : 1f, Origin = origin,
                SunShafts = pl.Fx.Contains(SunShaftFxMarker, StringComparison.OrdinalIgnoreCase),
            });
            placed++;
        }
        CullMapFx(int.MaxValue);
    }

    private void CullMapFx() => CullMapFx(MapFxWakeBudget);

    private void CullMapFx(int wakeBudget)
    {
        if (_camera == null) return;
        var cp = _camera.GlobalPosition;
        _scenery?.SweepAnimations(cp);
        if (_mapFx.Count == 0) return;
        float far2 = MapFxCullDist * MapFxCullDist;
        float near2 = MapFxAlwaysRadius * MapFxAlwaysRadius;
        float sleepFar2 = MapFxSleepDist * MapFxSleepDist;
        int planeCount = CopyFrustum();
        float shine = _sky?.SunShine ?? 1f;
        _fxWakeQueue.Clear();
        for (int i = 0; i < _mapFx.Count; i++)
        {
            var info = _mapFx[i];
            var node = info.Node;
            if (!GodotObject.IsInstanceValid(node)) continue;
            var pos = info.Origin;
            float d2 = cp.DistanceSquaredTo(pos);
            bool awake = node.Visible;
            float margin = awake ? MapFxFrustumSleepMargin : MapFxFrustumMargin;
            bool inFrustum = true;
            for (int j = 0; j < planeCount; j++)
                if (_frustum[j].DistanceTo(pos) > margin) { inFrustum = false; break; }
            float far = awake ? sleepFar2 : far2;
            bool show = Config.FxAmbient
                && ((d2 <= far && (d2 <= near2 || inFrustum)) || node == _pickedFx?.Node);
            if (info.SunShafts)
            {
                show &= shine > SunShaftMinShine;
                if (show && !Mathf.IsEqualApprox(shine, info.ShaftFade))
                {
                    info.ShaftFade = shine;
                    if (info.Node is FxInstance shaft) shaft.Fade = shine;
                }
            }
            if (show == awake) continue;
            if (show)
            {
                _fxWakeQueue.Add((d2, i));
                continue;
            }
            node.Visible = false;
            node.ProcessMode = ProcessModeEnum.Disabled;
            SetFxAmbience(node, false);
        }
        if (_fxWakeQueue.Count == 0) return;
        _fxWakeQueue.Sort((a, b) => a.D2.CompareTo(b.D2));
        int wake = Mathf.Min(wakeBudget, _fxWakeQueue.Count);
        for (int k = 0; k < wake; k++)
        {
            var node = _mapFx[_fxWakeQueue[k].Index].Node;
            node.Visible = true;
            node.ProcessMode = ProcessModeEnum.Inherit;
            SetFxAmbience(node, true);
        }
        if (Diag.SlowLog) GD.Print($"[slow] mapfx woke {wake} of {_fxWakeQueue.Count}");
        _fxWakeQueue.Clear();
    }

    private int CopyFrustum()
    {
        var planes = _camera.GetFrustum();
        int count = Mathf.Min(planes.Count, FrustumPlanes);
        for (int i = 0; i < count; i++) _frustum[i] = planes[i];
        return count;
    }

    private const float ObjectCullFade = RenderRange.Hysteresis;

    private void BuildWater()
    {
        if (_terrain == null) return;
        _water = new Water { Name = "Water" };
        AddChild(_water);
        if (!_water.Build(_terrain, _terrain.ZoneStem))
        {
            _water.QueueFree();
            _water = null;
        }
    }
}
