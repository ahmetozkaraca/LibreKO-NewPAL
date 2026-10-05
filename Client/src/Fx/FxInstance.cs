using System.Collections.Generic;
using Godot;

namespace LibreKO;

public enum FxGroup { None, HandFx, GmAura }

public partial class FxInstance : Node3D, IFxTickSlot, IFxCapped
{
    private const int SeedRange = 65536;
    private const int OwnerSearchDepth = 8;
    private const int SettleFrames = 2;
    private const string NamePrefix = "fx";

    private static int _serial;

    public float BundleLife;
    public float AuthoredVelocity;

    internal bool Poolable;
    internal bool Parked;
    internal bool Owned;
    internal FxGroup Group;
    internal bool DetailOnly;
    internal object? Holder;

    private readonly List<FxPartRecord> _records = new();
    private FxDefinition? _def;
    private FxGrade _grade = FxGrade.Full;
    private FxAudience _audience;
    private float _sizeScale = 1f;
    private bool _forceAdditive;
    private bool _budgeted;
    private int _budgetParts;
    private float _boundsRadius;
    private float _seed;
    private int _slot = -1;
    private Rid _scenario;
    private bool _detached;
    private bool _attached;
    private float _fade = 1f;
    private double _spawnAt;
    private double _lastTick;
    private double _heldAt;
    private bool _held;
    private bool _asleep;
    private float _nextEnd = float.PositiveInfinity;
    private bool _visibleInTree = true;
    private bool _anchorVisible = true;
    private bool _detailShown = true;
    private bool _capAllowed = true;
    private bool _markedPersistent;
    private bool _capForced;
    private bool _near = true;
    private double _nextDetail;
    private Node3D? _anchor;
    private bool _anchorRooted;
    private Transform3D _local = Transform3D.Identity;
    private bool _localDirty = true;
    private Node3D? _pinNode;
    private Node3D? _pinKey;
    private Skeleton3D? _pinSkeleton;
    private int _pinBone = -1;
    private Node3D? _facingNode;
    private FxPin _pin;
    private FxFlight _flight;
    private Node3D? _homingTarget;
    private Vector3 _homingPoint;
    private float _homingHeight;
    private Aabb? _scatter;
    private int _moving;
    private int _tickSlot = -1;
    private int _capSlot = -1;

    int IFxTickSlot.TickSlot { get => _tickSlot; set => _tickSlot = value; }
    int IFxCapped.CapSlot { get => _capSlot; set => _capSlot = value; }
    Vector3 IFxCapped.CapPosition => _slot >= 0 ? FxRenderer.Slots.World[_slot].Origin : Vector3.Zero;
    bool IFxCapped.CapForced => _capForced;
    bool IFxCapped.CapExcluded => !_visibleInTree || !_anchorVisible || !_detailShown;

    internal bool Shown => _slot >= 0 && FxRenderer.Slots.Shown[_slot];

    internal bool Detached => _detached;

    public bool Asleep
    {
        get => _asleep;
        set
        {
            if (_asleep == value) return;
            _asleep = value;
            if (value) Hold();
            else if (CanProcess()) Resume();
        }
    }

    private bool Pinned => _pinNode != null;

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
        Name = NamePrefix + ++_serial;
        SetNotifyLocalTransform(true);
        SetNotifyTransform(true);
    }

    internal void Launch(FxDefinition def, Vector3 position, float life, bool poolable, bool budgeted, FxGrade grade,
        float sizeScale, bool forceAdditive, FxAudience audience)
    {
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
        Group = FxGroup.None;
        DetailOnly = false;
        Holder = null;
        _local = new Transform3D(Basis.Identity, position);
        _localDirty = false;
        _pinNode = null;
        _pinSkeleton = null;
        _pinBone = -1;
        _facingNode = null;
        _pin = default;
        _flight = default;
        _homingTarget = null;
        _scatter = null;
        _fade = 1f;
        _held = false;
        _asleep = false;
        _near = true;
        _nextDetail = 0;
        _capAllowed = true;
        _capForced = false;
        _detailShown = true;
        _anchorVisible = true;
        _markedPersistent = false;
        _moving = SettleFrames;
        _spawnAt = FxClock.Now;
        _lastTick = _spawnAt;
    }

    internal void PlaceInTree()
    {
        _detached = false;
        Transform = _local;
        Visible = true;
        ProcessMode = ProcessModeEnum.Inherit;
    }

    internal void PlaceDetached(Rid scenario, Transform3D world)
    {
        _detached = true;
        _local = world;
        _anchor = null;
        _anchorRooted = false;
        _visibleInTree = true;
        Activate(scenario);
    }

    internal void MarkPersistent()
    {
        _markedPersistent = true;
        if (_slot < 0 || _budgeted || Owned) return;
        if (!CharacterAttached()) _capForced = IsUnderLocalBody(this);
        FxSystem.Capped.Add(this);
    }

    internal void Scatter(Aabb box) => _scatter = box;

    internal void SetDetail(bool near)
    {
        if (_detailShown == near) return;
        _detailShown = near;
        RefreshShown();
    }

    public void Pin(Node3D anchor, Node3D facing, Vector3 offset, Vector3 direction, bool inheritScale = true)
    {
        _pinSkeleton = null;
        _pinBone = -1;
        _pin = FxPin.Aimed(offset, direction, inheritScale);
        if (facing == anchor || anchor.IsAncestorOf(facing))
        {
            _pin.FacingKnown = true;
            _pin.FacingRelative = FxFollow.Global(anchor).Basis.Inverse() * FxFollow.Global(facing).Basis;
        }
        PinTo(anchor, facing);
    }

    public void PinBone(Skeleton3D skeleton, int bone, Node3D? facing, Vector3 offset, Vector3 direction,
        bool inheritScale = true)
    {
        _pinSkeleton = skeleton;
        _pinBone = bone;
        _pin = FxPin.Aimed(offset, direction, inheritScale);
        _pin.FacingKnown = facing == null;
        PinTo(skeleton, facing);
    }

    public void PinBoneFixed(Skeleton3D skeleton, int bone, Vector3 offset)
    {
        _pinSkeleton = skeleton;
        _pinBone = bone;
        _pin = FxPin.Fixed(offset);
        PinTo(skeleton, null);
    }

    private void PinTo(Node3D anchor, Node3D? facing)
    {
        Unindex();
        _pinNode = anchor;
        _facingNode = facing;
        if (_detached)
        {
            _pinKey = anchor;
            FxSystem.Pins.Add(anchor, this);
        }
        else SetNotifyTransform(false);
        Refresh();
    }

    private void Unindex()
    {
        if (_pinKey == null) return;
        FxSystem.Pins.Remove(_pinKey, this);
        _pinKey = null;
    }

    internal void Fly(Node3D? target, Vector3 point, float height, float speed, Vector3 direction)
    {
        _homingTarget = target;
        _homingPoint = point;
        _homingHeight = height;
        var from = _slot >= 0 ? FxRenderer.Slots.World[_slot] : _local;
        _flight = FxFlight.Launch(from, direction, speed);
        if (_slot >= 0) Store(_flight.At, 0f);
    }

    internal void SyncNodeTransform()
    {
        if (_slot < 0 || _detached || !IsInsideTree()) return;
        if (Pinned || _flight.Flying) GlobalTransform = FxRenderer.Slots.World[_slot];
    }

    public override void _EnterTree()
    {
        if (_def == null || Parked || _detached) return;
        _anchor = GetParentOrNull<Node3D>();
        _anchorRooted = _anchor != null && FxFollow.Rooted(_anchor);
        SetNotifyTransform(!_anchorRooted && !Pinned);
        _visibleInTree = IsVisibleInTree();
        _local = Transform;
        _localDirty = false;
        Activate(GetWorld3D().Scenario);
        if (!CanProcess()) Hold();
    }

    public override void _ExitTree()
    {
        if (!_detached) Deactivate();
    }

    internal void Deactivate()
    {
        Unindex();
        if (_slot < 0) return;
        FxSystem.Roots.Remove(this);
        FxSystem.Capped.Remove(this);
        DetachRecords();
        if (_budgetParts > 0) FxSystem.Budget.RemoveLive(_budgetParts);
        _budgetParts = 0;
        _records.Clear();
        if (FxRenderer.Slots.Shown[_slot]) FxSystem.ShownChanged(false);
        FxRenderer.Slots.Release(_slot);
        _slot = -1;
        _anchor = null;
        _pinNode = null;
        _pinSkeleton = null;
        _facingNode = null;
        _homingTarget = null;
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
                if (!_asleep) Resume();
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

    internal void Rebase()
    {
        if (_slot < 0) return;
        FxRenderer.Slots.Spawn[_slot] = FxClock.ShaderTime(_spawnAt);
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
        if (now >= _nextDetail)
        {
            _nextDetail = now + FxSystem.DetailInterval;
            if (_detached && Pinned && !PollAnchor()) return;
            _near = FxSystem.NearPoint(FxRenderer.Slots.World[_slot].Origin, _near);
        }
        bool shown = FxRenderer.Slots.Shown[_slot];
        if (!shown && !_flight.Flying) return;
        float delta = (float)(now - _lastTick);
        if (!_near && delta < FxSystem.FarTickStep) return;
        _lastTick = now;
        if (!NeedsUpdate())
        {
            Settle();
            return;
        }
        if (_moving > 0) _moving--;
        if (_flight.Flying)
        {
            if (Fly(delta)) Store(_flight.At, delta);
            return;
        }
        if (Pinned)
        {
            if (!Follow(out var pinned)) return;
            Store(pinned, delta);
            return;
        }
        Store(Anchored(), delta);
    }

    private bool PollAnchor()
    {
        if (!IsInstanceValid(_pinNode))
        {
            Fx.Release(this);
            return false;
        }
        bool visible = _pinNode!.IsVisibleInTree();
        if (visible == _anchorVisible) return true;
        _anchorVisible = visible;
        RefreshShown();
        return true;
    }

    private bool NeedsUpdate() =>
        _flight.Flying || Pinned || _scatter != null || _localDirty || _moving > 0 || _anchorRooted;

    private void Settle()
    {
        if (FxRenderer.Slots.Drift[_slot] == Vector3.Zero) return;
        FxRenderer.Slots.Drift[_slot] = Vector3.Zero;
        Touch();
    }

    private void Activate(Rid scenario)
    {
        _scenario = scenario;
        _slot = FxRenderer.Slots.Allocate();
        var slots = FxRenderer.Slots;
        slots.Spawn[_slot] = FxClock.ShaderTime(_spawnAt);
        slots.Alpha[_slot] = _fade;
        slots.Density[_slot] = FxSystem.DensityFor(_audience, _budgeted);
        var world = Pinned && Follow(out var pinned) ? pinned : Anchored();
        slots.World[_slot] = world;
        slots.Radius[_slot] = _boundsRadius * MaxScale(world.Basis);
        _flight.At = world;
        BuildRecords();
        FxSystem.Roots.Add(this);
        bool attached = !_detached && CharacterAttached();
        if (!attached && _markedPersistent) _capForced = IsUnderLocalBody(this);
        if (!_budgeted && !Owned && (_markedPersistent || (BundleLife <= FxPartDef.Epsilon && attached)))
            FxSystem.Capped.Add(this);
        RefreshShown();
    }

    private void BuildRecords()
    {
        var def = _def!;
        _seed = GD.Randi() % SeedRange;
        _budgetParts = 0;
        _nextEnd = float.PositiveInfinity;
        foreach (var part in def.Parts)
        {
            if (!def.Shows(part, _grade)) continue;
            bool additive = _forceAdditive;
            switch (part.Kind)
            {
                case FxPartKind.Billboard or FxPartKind.Ground:
                    if (FxMaterials.Part(part, additive) is { } board)
                        AddRecord(board, part.Kind == FxPartKind.Ground ? FxMeshes.Fan(part.MirroredQuarterUv) : FxMeshes.Quad,
                            part.VisibleEnd);
                    break;
                case FxPartKind.Particles:
                    if (Perf.SkipEmitters) break;
                    int drawn = FxGrades.Drawn(part.ParticleAmount, _grade);
                    if (FxMaterials.Particles(part, additive, drawn) is { } particles)
                        AddRecord(particles, FxMeshes.Particles(drawn), part.VisibleEnd);
                    break;
                case FxPartKind.Mesh:
                    if (part.MeshRef == null || FxLibrary.Shape(part.MeshRef) is not { } shape) break;
                    for (int i = 0; i < shape.Surfaces.Length; i++)
                        if (FxMaterials.Surface(part, shape, i, additive) is { } surface)
                            AddRecord(surface, FxMeshes.Surface(shape, i), part.VisibleEnd);
                    break;
            }
        }
        if (_budgeted && _records.Count > 0)
        {
            _budgetParts = _records.Count;
            FxSystem.Budget.AddLive(_budgetParts);
        }
    }

    private void AddRecord(ShaderMaterial material, Mesh mesh, float end)
    {
        _records.Add(new FxPartRecord(material, mesh, end));
        _nextEnd = Mathf.Min(_nextEnd, end);
    }

    private void AttachRecords()
    {
        if (_attached) return;
        _attached = true;
        var at = FxRenderer.Slots.World[_slot].Origin;
        for (int i = 0; i < _records.Count; i++)
        {
            var record = _records[i];
            var bucket = FxRenderer.Bucket(_scenario, record.Material, record.Mesh, at);
            _records[i] = record with { Bucket = bucket, Id = FxRenderer.Add(bucket, _slot, _sizeScale, _seed) };
        }
    }

    private void DetachRecords()
    {
        if (!_attached) return;
        _attached = false;
        for (int i = 0; i < _records.Count; i++)
        {
            var record = _records[i];
            if (record.Bucket == null) continue;
            FxRenderer.Remove(record.Bucket, record.Id);
            _records[i] = record with { Bucket = null, Id = -1 };
        }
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
            if (record.Bucket != null) FxRenderer.Remove(record.Bucket, record.Id);
            _records.RemoveAt(i);
            if (_budgetParts <= 0) continue;
            _budgetParts--;
            FxSystem.Budget.RemoveLive(1);
        }
        _nextEnd = next;
        if (_records.Count == 0) RefreshShown();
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
        if (Pinned)
        {
            if (Follow(out var pinned)) Store(pinned, 0f);
            return;
        }
        Store(Anchored(), 0f);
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
        Rebase();
    }

    private void RefreshShown()
    {
        if (_slot < 0) return;
        bool shown = _visibleInTree && _anchorVisible && _detailShown && _capAllowed && _fade > 0f && _records.Count > 0;
        if (FxRenderer.Slots.Shown[_slot] == shown) return;
        FxRenderer.Slots.Shown[_slot] = shown;
        FxSystem.ShownChanged(shown);
        if (!shown)
        {
            DetachRecords();
            return;
        }
        if (!_flight.Flying) Refresh();
        AttachRecords();
    }

    private void Touch()
    {
        if (!_attached) return;
        foreach (var record in _records)
            if (record.Bucket != null) FxRenderer.Touch(record.Bucket, record.Id);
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

    private bool Follow(out Transform3D world)
    {
        world = default;
        Transform3D anchor;
        if (_pinSkeleton != null && IsInstanceValid(_pinSkeleton) && _pinBone >= 0)
            anchor = FxFollow.Bone(_pinSkeleton, _pinBone);
        else if (_pinNode != null && IsInstanceValid(_pinNode))
            anchor = FxFollow.Global(_pinNode);
        else
        {
            Unpin();
            return false;
        }
        var facing = _facingNode != null && IsInstanceValid(_facingNode) ? FxFollow.Global(_facingNode).Basis
            : FxRenderer.Slots.World[_slot].Basis;
        world = _pin.Place(anchor, facing);
        return true;
    }

    private void Unpin()
    {
        Unindex();
        _pinNode = null;
        _pinSkeleton = null;
        _facingNode = null;
        if (_detached) Fx.Release(this);
    }

    private bool Fly(float delta)
    {
        Vector3 aim = _homingTarget != null && IsInstanceValid(_homingTarget)
            ? FxFollow.Global(_homingTarget).Origin + new Vector3(0, _homingHeight, 0)
            : _homingPoint;
        if (_flight.Step(aim, delta)) return true;
        Fx.Release(this);
        return false;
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
        slots.Drift[_slot] = _scatter == null ? FxDrift.Of(world.Origin - current.Origin, delta) : Vector3.Zero;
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
