using System.Collections.Generic;
using Godot;

namespace LibreKO;

internal interface IFxPart
{
    FxPartDef Def { get; }
    bool Animated { get; }
    void Launch(double spawnAt);
    void Advance(float age);
    void Retime(double spawnAt);
    void Close();
    void Reveal(double now);
}

internal readonly record struct FxPoolKey(FxDefinition Def, float Scale, bool Additive, bool Lite);

public partial class FxInstance : Node3D, IFxTickSlot
{
    private const float DefaultArriveRadius = 0.6f;
    private const float DefaultMaxFlightTime = 4f;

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

    internal FxPoolKey Key;
    internal bool Poolable;
    internal bool Parked;

    private readonly List<IFxPart> _parts = new();
    private bool[] _done = System.Array.Empty<bool>();
    private int _animated;
    private float _nextEnd = float.PositiveInfinity;
    private double _spawnAt;
    private double _lastTick;
    private double _heldAt;
    private bool _held;
    private float _flightAge;
    private int _budgetParts;
    private bool _counted;
    private Node? _anchor;
    private bool _near = true;
    private double _nextDetail;
    private Transform3D _followed;
    private int _tickSlot = -1;

    int IFxTickSlot.TickSlot { get => _tickSlot; set => _tickSlot = value; }

    internal void AddPart(Node3D node)
    {
        if (node is not IFxPart part) return;
        _parts.Add(part);
        AddChild(node);
    }

    internal void Launch(Vector3 position, float life, bool poolable, bool budgeted)
    {
        TopLevel = false;
        Transform = new Transform3D(Basis.Identity, position);
        Visible = true;
        ProcessMode = ProcessModeEnum.Inherit;
        BundleLife = life;
        Poolable = poolable;
        Parked = false;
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
        _held = false;
        _near = true;
        _followed = default;
        _budgetParts = budgeted ? _parts.Count : 0;
        _spawnAt = FxClock.Now;
        _lastTick = _spawnAt;
        if (_done.Length != _parts.Count) _done = new bool[_parts.Count];
        _animated = 0;
        _nextEnd = float.PositiveInfinity;
        for (int i = 0; i < _parts.Count; i++)
        {
            _done[i] = false;
            var part = _parts[i];
            if (part is GeometryInstance3D geometry) ClearBorrowedLook(geometry);
            part.Launch(_spawnAt);
            if (part.Animated) _animated++;
            _nextEnd = Mathf.Min(_nextEnd, part.Def.VisibleEnd);
        }
    }

    private static void ClearBorrowedLook(GeometryInstance3D geometry)
    {
        if (geometry.Transparency != 0f) geometry.Transparency = 0f;
        if (geometry.VisibilityRangeEnd != 0f) geometry.VisibilityRangeEnd = 0f;
    }

    internal void Reveal()
    {
        Hold();
        foreach (var part in _parts) part.Reveal(FxClock.Now);
    }

    internal void OwnAnchor(Node anchor) => _anchor = anchor;

    internal void DropAnchor()
    {
        if (_anchor != null && IsInstanceValid(_anchor) && !_anchor.IsQueuedForDeletion())
            _anchor.QueueFree();
        _anchor = null;
    }

    public void Pin(Node3D anchor, Node3D facing, Vector3 offset, Vector3 direction,
        bool inheritScale = true)
    {
        TopLevel = true;
        FollowNode = anchor;
        FacingNode = facing;
        FollowOffset = offset;
        FollowDirection = direction;
        InheritFollowScale = inheritScale;
        Follow();
    }

    public static Basis AimBasis(Vector3 dir)
    {
        if (dir.LengthSquared() < 1e-8f) return Basis.Identity;
        dir = dir.Normalized();
        Vector3 fwd = Vector3.Back;
        Vector3 cross = fwd.Cross(dir);
        Vector3 axis = new(Mathf.Snapped(cross.X, 1e-4f), Mathf.Snapped(cross.Y, 1e-4f), Mathf.Snapped(cross.Z, 1e-4f));
        if (axis.LengthSquared() < 1e-12f) axis = Vector3.Up;
        return new Basis(axis.Normalized(), Mathf.Acos(Mathf.Clamp(fwd.Dot(dir), -1f, 1f)));
    }

    public override void _EnterTree()
    {
        FxSystem.Roots.Add(this);
        if (_budgetParts > 0 && !_counted)
        {
            FxSystem.Budget.AddLive(_budgetParts);
            _counted = true;
        }
        if (!CanProcess()) Hold();
    }

    public override void _ExitTree()
    {
        FxSystem.Roots.Remove(this);
        if (!_counted) return;
        FxSystem.Budget.RemoveLive(_budgetParts);
        _counted = false;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationPaused) Hold();
        else if (what == NotificationUnpaused) Resume();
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
        foreach (var part in _parts) part.Retime(_spawnAt);
    }

    internal void Tick(double now)
    {
        if (_held || Fx.ShuttingDown) return;
        bool busy = _animated > 0 || FollowNode != null || FlightSpeed > 0f;
        if (busy && now >= _nextDetail)
        {
            _nextDetail = now + FxSystem.DetailInterval;
            _near = FxSystem.Near(this, _near);
        }
        float delta = (float)(now - _lastTick);
        if (busy && !_near && delta < FxSystem.FarTickStep) return;
        _lastTick = now;
        if (FollowNode != null) Follow();
        else if (FlightSpeed > 0f && Fly(delta)) return;
        float age = (float)(now - _spawnAt);
        if (_animated > 0 || age >= _nextEnd) AdvanceParts(age);
        if (BundleLife > FxPartDef.Epsilon && age > BundleLife) Fx.Release(this);
    }

    private void AdvanceParts(float age)
    {
        float next = float.PositiveInfinity;
        for (int i = 0; i < _parts.Count; i++)
        {
            if (_done[i]) continue;
            var part = _parts[i];
            float end = part.Def.VisibleEnd;
            if (age >= end)
            {
                part.Close();
                _done[i] = true;
                if (part.Animated) _animated--;
                continue;
            }
            if (part.Animated) part.Advance(age);
            next = Mathf.Min(next, end);
        }
        _nextEnd = next;
    }

    private void Follow()
    {
        if (FollowNode == null) return;
        if (!IsInstanceValid(FollowNode)) { FollowNode = null; return; }
        var facing = FacingNode != null && IsInstanceValid(FacingNode)
            ? FacingNode.GlobalBasis * FollowDirection
            : GlobalBasis.Z;
        var basis = AimBasis(facing);
        float scale = InheritFollowScale ? FollowNode.GlobalBasis.Scale.Y : 1f;
        if (scale <= FxPartDef.Epsilon) scale = 1f;
        var want = new Transform3D(basis.Scaled(Vector3.One * scale), FollowNode.ToGlobal(FollowOffset));
        if (want == _followed) return;
        _followed = want;
        GlobalTransform = want;
    }

    private bool Fly(float delta)
    {
        _flightAge += delta;
        Vector3 aim = HomingTarget != null && IsInstanceValid(HomingTarget)
            ? HomingTarget.GlobalPosition + new Vector3(0, HomingHeight, 0)
            : HomingPoint;
        Vector3 at = GlobalPosition;
        Vector3 to = aim - at;
        if (to.Length() <= ArriveRadius || _flightAge > MaxFlightTime)
        {
            Fx.Release(this);
            return true;
        }
        Vector3 dir = to.Normalized();
        GlobalTransform = new Transform3D(AimBasis(dir).Scaled(GlobalBasis.Scale), at + dir * FlightSpeed * delta);
        return false;
    }
}
