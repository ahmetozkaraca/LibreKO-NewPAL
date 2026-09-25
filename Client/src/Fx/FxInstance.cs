using System.Collections.Generic;
using Godot;

namespace LibreKO;

internal readonly record struct FxPartRecord(FxBucket Bucket, int Id, float End);

public partial class FxInstance : Node3D, IFxTickSlot, IFxCapped
{
    private const float DefaultArriveRadius = 0.6f;
    private const float DefaultMaxFlightTime = 4f;
    private const float TeleportDistance = 6f;
    private const float MaxDriftSpeed = 30f;
    private const int SeedRange = 65536;
    private const int OwnerSearchDepth = 8;
    private const float DirectionEpsilon = 1e-8f;
    private const float AxisSnap = 1e-4f;
    private const float AxisEpsilon = 1e-12f;
    private const int SettleFrames = 2;

    public float BundleLife;
    public float AuthoredVelocity;

    public Node3D? FollowNode;
    public Node3D? FacingNode;
    public Vector3 FollowOffset;
    public Vector3 FollowDirection = Vector3.Back;
    public bool InheritFollowScale = true;

    public Node3D? HomingTarget;
    public Vector3 HomingPoint;
    public float HomingHeight;
    public float FlightSpeed;
    public float ArriveRadius = DefaultArriveRadius;
    public float MaxFlightTime = DefaultMaxFlightTime;

    internal bool Poolable;
    internal bool Parked;
    internal bool Owned;

    private readonly List<FxPartRecord> _records = new();
    private FxDefinition? _def;
    private FxGrade _grade = FxGrade.Full;
    private FxAudience _audience;
    private float _sizeScale = 1f;
    private bool _forceAdditive;
    private bool _budgeted;
    private int _budgetParts;
    private float _boundsRadius;
    private int _slot = -1;
    private float _fade = 1f;
    private double _spawnAt;
    private double _lastTick;
    private double _heldAt;
    private bool _held;
    private float _nextEnd = float.PositiveInfinity;
    private bool _visibleInTree = true;
    private bool _capAllowed = true;
    private bool _markedPersistent;
    private bool _capForced;
    private bool _near = true;
    private double _nextDetail;
    private Node3D? _anchor;
    private Transform3D _local = Transform3D.Identity;
    private bool _localDirty = true;
    private Skeleton3D? _followSkeleton;
    private int _followBone = -1;
    private Transform3D _flight = Transform3D.Identity;
    private float _flightAge;
    private Aabb? _scatter;
    private int _moving;
    private bool _sourced;
    private bool _pinTracked;
    private Basis _facingRel = Basis.Identity;
    private bool _facingRelKnown;
    private int _tickSlot = -1;
    private int _capSlot = -1;

    int IFxTickSlot.TickSlot { get => _tickSlot; set => _tickSlot = value; }
    int IFxCapped.CapSlot { get => _capSlot; set => _capSlot = value; }
    Vector3 IFxCapped.CapPosition => _slot >= 0 ? FxRenderer.Slots.World[_slot].Origin : Vector3.Zero;
    bool IFxCapped.CapForced => _capForced;
    bool IFxCapped.CapExcluded => !_visibleInTree;

    internal bool Shown => _slot >= 0 && FxRenderer.Slots.Shown[_slot];

    public float Fade
    {
        get => _fade;
        set
        {
            _fade = Mathf.Clamp(value, 0f, 1f);
            if (_slot < 0) return;
            FxRenderer.Slots.Alpha[_slot] = _fade;
            RefreshShown();
            Touch();
        }
    }

    public FxInstance()
    {
        SetNotifyLocalTransform(true);
        SetNotifyTransform(true);
    }

    internal void Launch(FxDefinition def, Vector3 position, float life, bool poolable, bool budgeted, FxGrade grade,
        float sizeScale, bool forceAdditive, FxAudience audience)
    {
        Transform = new Transform3D(Basis.Identity, position);
        Visible = true;
        ProcessMode = ProcessModeEnum.Inherit;
        _def = def;
        _grade = grade;
        _audience = audience;
        _sizeScale = sizeScale;
        _forceAdditive = forceAdditive;
        _budgeted = budgeted;
        _boundsRadius = def.Radius(sizeScale);
        AuthoredVelocity = def.Velocity;
        BundleLife = life;
        Poolable = poolable;
        Parked = false;
        Owned = false;
        FollowNode = null;
        FacingNode = null;
        FollowOffset = Vector3.Zero;
        FollowDirection = Vector3.Back;
        InheritFollowScale = true;
        HomingTarget = null;
        HomingPoint = Vector3.Zero;
        HomingHeight = 0f;
        FlightSpeed = 0f;
        ArriveRadius = DefaultArriveRadius;
        MaxFlightTime = DefaultMaxFlightTime;
        _flightAge = 0f;
        _followSkeleton = null;
        _followBone = -1;
        _scatter = null;
        _fade = 1f;
        _held = false;
        _near = true;
        _nextDetail = 0;
        _capAllowed = true;
        _capForced = false;
        _markedPersistent = false;
        _pinTracked = false;
        _facingRelKnown = false;
        _moving = SettleFrames;
        _localDirty = true;
        _spawnAt = FxClock.Now;
        _lastTick = _spawnAt;
    }

    internal void MarkPersistent()
    {
        _markedPersistent = true;
        if (_slot < 0 || _budgeted || Owned) return;
        if (!CharacterAttached()) _capForced = IsUnderLocalBody(this);
        FxSystem.Capped.Add(this);
    }

    internal void Scatter(Aabb box) => _scatter = box;

    public void Pin(Node3D anchor, Node3D facing, Vector3 offset, Vector3 direction, bool inheritScale = true)
    {
        FollowNode = anchor;
        FacingNode = facing;
        FollowOffset = offset;
        FollowDirection = direction;
        InheritFollowScale = inheritScale;
        TrackPin(anchor, facing);
        Refresh();
    }

    public void PinBone(Skeleton3D skeleton, int bone, Node3D facing, Vector3 offset, Vector3 direction)
    {
        _followSkeleton = skeleton;
        _followBone = bone;
        FollowNode = skeleton;
        FacingNode = facing;
        FollowOffset = offset;
        FollowDirection = direction;
        InheritFollowScale = true;
        TrackPin(skeleton, facing);
        _facingRelKnown = false;
        Refresh();
    }

    private void TrackPin(Node3D anchor, Node3D facing)
    {
        bool anchorAbove = anchor == GetParent() || anchor.IsAncestorOf(this);
        _pinTracked = anchorAbove && !FxFollow.Covers(anchor);
        _facingRelKnown = facing == anchor || anchor.IsAncestorOf(facing);
        if (_facingRelKnown) _facingRel = anchor.GlobalBasis.Inverse() * facing.GlobalBasis;
    }

    public void AimAlong(Vector3 direction)
    {
        if (_slot < 0) return;
        var world = FxRenderer.Slots.World[_slot];
        _flight = new Transform3D(AimBasis(direction).Scaled(world.Basis.Scale), world.Origin);
        Store(_flight, 0f);
    }

    public static Basis AimBasis(Vector3 dir)
    {
        if (dir.LengthSquared() < DirectionEpsilon) return Basis.Identity;
        dir = dir.Normalized();
        Vector3 fwd = Vector3.Back;
        Vector3 cross = fwd.Cross(dir);
        Vector3 axis = new(Mathf.Snapped(cross.X, AxisSnap), Mathf.Snapped(cross.Y, AxisSnap), Mathf.Snapped(cross.Z, AxisSnap));
        if (axis.LengthSquared() < AxisEpsilon) axis = Vector3.Up;
        return new Basis(axis.Normalized(), Mathf.Acos(Mathf.Clamp(fwd.Dot(dir), -1f, 1f)));
    }

    internal void SyncNodeTransform()
    {
        if (_slot < 0 || !IsInsideTree()) return;
        if (FollowNode != null || FlightSpeed > 0f) GlobalTransform = FxRenderer.Slots.World[_slot];
    }

    public override void _EnterTree()
    {
        if (_def == null || Parked) return;
        _anchor = GetParentOrNull<Node3D>();
        _sourced = _anchor != null && FxFollow.Covers(_anchor);
        SetNotifyTransform(!_sourced);
        _moving = SettleFrames;
        _visibleInTree = IsVisibleInTree();
        _slot = FxRenderer.Slots.Allocate();
        var slots = FxRenderer.Slots;
        slots.Spawn[_slot] = (float)_spawnAt;
        slots.Alpha[_slot] = _fade;
        slots.Density[_slot] = FxSystem.DensityFor(_audience, _budgeted);
        _local = Transform;
        _localDirty = false;
        var world = FollowNode != null ? Follow() : Anchored();
        slots.World[_slot] = world;
        slots.Radius[_slot] = _boundsRadius * MaxScale(world.Basis);
        _flight = world;
        BuildRecords();
        FxSystem.Roots.Add(this);
        bool attached = CharacterAttached();
        if (!attached && _markedPersistent) _capForced = IsUnderLocalBody(this);
        if (!_budgeted && !Owned && (_markedPersistent || (BundleLife <= FxPartDef.Epsilon && attached)))
            FxSystem.Capped.Add(this);
        if (!CanProcess()) Hold();
        RefreshShown();
    }

    public override void _ExitTree()
    {
        if (_slot < 0) return;
        FxSystem.Roots.Remove(this);
        FxSystem.Capped.Remove(this);
        foreach (var record in _records) FxRenderer.Remove(record.Bucket, record.Id);
        if (_budgetParts > 0) FxSystem.Budget.RemoveLive(_budgetParts);
        _budgetParts = 0;
        _records.Clear();
        FxRenderer.Slots.Release(_slot);
        _slot = -1;
        _anchor = null;
    }

    public override void _Notification(int what)
    {
        switch (what)
        {
            case (int)NotificationLocalTransformChanged:
                _localDirty = true;
                break;
            case (int)NotificationTransformChanged:
                _moving = SettleFrames;
                break;
            case (int)NotificationVisibilityChanged:
                _visibleInTree = IsVisibleInTree();
                RefreshShown();
                break;
            case (int)NotificationPaused or (int)NotificationDisabled:
                Hold();
                break;
            case (int)NotificationUnpaused or (int)NotificationEnabled:
                Resume();
                break;
            case (int)NotificationPredelete:
                FxRegistry.Untrack(this);
                break;
        }
    }

    void IFxCapped.SetCapAllowed(bool allowed) => SetCapAllowed(allowed);

    internal void SetCapAllowed(bool allowed)
    {
        if (_capAllowed == allowed) return;
        _capAllowed = allowed;
        RefreshShown();
    }

    internal void RefreshDensity()
    {
        if (_slot < 0) return;
        float density = FxSystem.DensityFor(_audience, _budgeted);
        if (FxRenderer.Slots.Density[_slot] == density) return;
        FxRenderer.Slots.Density[_slot] = density;
        Touch();
    }

    internal void Tick(double now)
    {
        if (_held || _slot < 0) return;
        float age = (float)(now - _spawnAt);
        if (BundleLife > FxPartDef.Epsilon && age > BundleLife)
        {
            Fx.Release(this);
            return;
        }
        if (age >= _nextEnd) DropEnded(age);
        if (!FxRenderer.Slots.Shown[_slot] && FlightSpeed <= 0f) return;
        if (now >= _nextDetail)
        {
            _nextDetail = now + FxSystem.DetailInterval;
            _near = FxSystem.NearPoint(FxRenderer.Slots.World[_slot].Origin, _near);
        }
        float delta = (float)(now - _lastTick);
        if (!_near && delta < FxSystem.FarTickStep) return;
        _lastTick = now;
        if (!NeedsUpdate())
        {
            Settle();
            return;
        }
        if (_moving > 0) _moving--;
        Transform3D world;
        if (FlightSpeed > 0f)
        {
            if (!Fly(delta, out world)) return;
        }
        else world = FollowNode != null ? Follow() : Anchored();
        Store(world, delta);
    }

    private bool NeedsUpdate()
    {
        if (FlightSpeed > 0f || _followSkeleton != null || _scatter != null || _localDirty || _moving > 0) return true;
        return FollowNode != null ? !_pinTracked : _sourced;
    }

    private void Settle()
    {
        if (FxRenderer.Slots.Drift[_slot] == Vector3.Zero) return;
        FxRenderer.Slots.Drift[_slot] = Vector3.Zero;
        Touch();
    }

    private void BuildRecords()
    {
        var def = _def!;
        float seed = GD.Randi() % SeedRange;
        _budgetParts = 0;
        _nextEnd = float.PositiveInfinity;
        var scenario = GetWorld3D().Scenario;
        foreach (var part in def.Parts)
        {
            if (!def.Shows(part, _grade)) continue;
            bool additive = part.Additive || _forceAdditive;
            float density = part.Kind == FxPartKind.Particles ? FxGrades.Density(_grade) : 1f;
            switch (part.Kind)
            {
                case FxPartKind.Billboard or FxPartKind.Ground or FxPartKind.Particles:
                    if (FxMaterials.Part(part, additive) is not { } mat) break;
                    var mesh = part.Kind switch
                    {
                        FxPartKind.Particles => FxMeshes.Particles(part.ParticleAmount),
                        FxPartKind.Ground => FxMeshes.Fan(part.MirroredQuarterUv),
                        _ => FxMeshes.Quad,
                    };
                    AddRecord(scenario, mat, mesh, part, seed, density);
                    break;
                case FxPartKind.Mesh:
                    if (part.MeshRef == null || Fx.Shape(part.MeshRef) is not { } shape) break;
                    for (int i = 0; i < shape.Surfaces.Length; i++)
                        if (FxMaterials.Surface(part, shape, i, additive) is { } surfaceMat)
                            AddRecord(scenario, surfaceMat, FxMeshes.Surface(shape, i), part, seed, density);
                    break;
            }
        }
        if (_budgeted && _records.Count > 0)
        {
            _budgetParts = _records.Count;
            FxSystem.Budget.AddLive(_budgetParts);
        }
    }

    private void AddRecord(Rid scenario, ShaderMaterial material, Mesh mesh, FxPartDef part, float seed, float density)
    {
        var bucket = FxRenderer.Bucket(scenario, material, mesh);
        int id = FxRenderer.Add(bucket, _slot, _sizeScale, seed, density);
        float end = part.VisibleEnd;
        _records.Add(new FxPartRecord(bucket, id, end));
        _nextEnd = Mathf.Min(_nextEnd, end);
    }

    private void DropEnded(float age)
    {
        float next = float.PositiveInfinity;
        for (int i = _records.Count - 1; i >= 0; i--)
        {
            var record = _records[i];
            if (age < record.End)
            {
                next = Mathf.Min(next, record.End);
                continue;
            }
            FxRenderer.Remove(record.Bucket, record.Id);
            _records.RemoveAt(i);
            if (_budgetParts <= 0) continue;
            _budgetParts--;
            FxSystem.Budget.RemoveLive(1);
        }
        _nextEnd = next;
    }

    private bool CharacterAttached()
    {
        _capForced = false;
        Node? node = GetParent();
        for (int depth = 0; node != null && depth < OwnerSearchDepth; depth++, node = node.GetParent())
        {
            if (node == FxSystem.LocalBody)
            {
                _capForced = true;
                return true;
            }
            if (node is BoneAttachment3D or Skeleton3D || FxSystem.IsCharacterBody(node))
            {
                _capForced = IsUnderLocalBody(node);
                return true;
            }
        }
        return false;
    }

    private static bool IsUnderLocalBody(Node from)
    {
        var body = FxSystem.LocalBody;
        return body != null && IsInstanceValid(body) && body.IsAncestorOf(from);
    }

    private void Refresh()
    {
        if (_slot < 0) return;
        Store(FollowNode != null ? Follow() : Anchored(), 0f);
    }

    private void Hold()
    {
        if (_held) return;
        _held = true;
        _heldAt = FxClock.Now;
    }

    private void Resume()
    {
        if (!_held) return;
        _held = false;
        double shift = FxClock.Now - _heldAt;
        _spawnAt += shift;
        _lastTick += shift;
        if (_slot < 0) return;
        FxRenderer.Slots.Spawn[_slot] = (float)_spawnAt;
        Touch();
    }

    private void RefreshShown()
    {
        if (_slot < 0) return;
        bool shown = _visibleInTree && _capAllowed && _fade > 0f && _records.Count > 0;
        if (FxRenderer.Slots.Shown[_slot] == shown) return;
        FxRenderer.Slots.Shown[_slot] = shown;
        if (shown && FlightSpeed <= 0f) Refresh();
        Touch();
    }

    private void Touch()
    {
        foreach (var record in _records) FxRenderer.Touch(record.Bucket, record.Id);
    }

    private Transform3D Anchored()
    {
        if (_localDirty)
        {
            _local = Transform;
            _localDirty = false;
        }
        var local = _local;
        if (_scatter is { } box) local.Origin = box.Position + box.Size * new Vector3(System.Random.Shared.NextSingle(), System.Random.Shared.NextSingle(), System.Random.Shared.NextSingle());
        return _anchor != null && IsInstanceValid(_anchor) ? FxFollow.Global(_anchor) * local : local;
    }

    private Transform3D Follow()
    {
        Transform3D anchor;
        if (_followSkeleton != null && IsInstanceValid(_followSkeleton) && _followBone >= 0)
            anchor = FxFollow.Bone(_followSkeleton, _followBone);
        else if (FollowNode != null && IsInstanceValid(FollowNode))
            anchor = FxFollow.Global(FollowNode);
        else
        {
            FollowNode = null;
            _followSkeleton = null;
            return Anchored();
        }
        var facing = _facingRelKnown ? anchor.Basis * _facingRel * FollowDirection
            : FacingNode != null && IsInstanceValid(FacingNode) ? FxFollow.Global(FacingNode).Basis * FollowDirection
            : FxRenderer.Slots.World[_slot].Basis.Z;
        float scale = InheritFollowScale ? anchor.Basis.Scale.Y : 1f;
        if (scale <= FxPartDef.Epsilon) scale = 1f;
        return new Transform3D(AimBasis(facing).Scaled(Vector3.One * scale), anchor * FollowOffset);
    }

    private bool Fly(float delta, out Transform3D world)
    {
        _flightAge += delta;
        Vector3 aim = HomingTarget != null && IsInstanceValid(HomingTarget)
            ? FxFollow.Global(HomingTarget).Origin + new Vector3(0, HomingHeight, 0)
            : HomingPoint;
        Vector3 at = _flight.Origin;
        Vector3 to = aim - at;
        if (to.Length() <= ArriveRadius || _flightAge > MaxFlightTime)
        {
            world = _flight;
            Fx.Release(this);
            return false;
        }
        Vector3 dir = to.Normalized();
        _flight = new Transform3D(AimBasis(dir).Scaled(_flight.Basis.Scale), at + dir * FlightSpeed * delta);
        world = _flight;
        return true;
    }

    private void Store(Transform3D world, float delta)
    {
        var slots = FxRenderer.Slots;
        var current = slots.World[_slot];
        if (world == current)
        {
            if (slots.Drift[_slot] == Vector3.Zero) return;
            slots.Drift[_slot] = Vector3.Zero;
            Touch();
            return;
        }
        Vector3 moved = world.Origin - current.Origin;
        slots.Drift[_slot] = _scatter == null && delta > 0f && moved.LengthSquared() < TeleportDistance * TeleportDistance
            ? (moved / delta).LimitLength(MaxDriftSpeed)
            : Vector3.Zero;
        if (world.Basis != current.Basis) slots.Radius[_slot] = _boundsRadius * MaxScale(world.Basis);
        slots.World[_slot] = world;
        Touch();
    }

    private static float MaxScale(Basis basis)
    {
        var scale = basis.Scale.Abs();
        return Mathf.Max(scale.X, Mathf.Max(scale.Y, scale.Z));
    }
}
