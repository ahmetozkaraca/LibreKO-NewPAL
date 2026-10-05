using System;
using System.Collections.Generic;
using Godot;

namespace LibreKO;

public partial class World
{
    private const float SendHz = 10.0f;
    private const float FacingFlipDeg = 180f;

    private const float CapsuleHalf = 1.0f;
    private const uint WorldCollisionLayer = 1;
    private const uint BlockerCollisionLayer = 2;
    private const float PlayerCapsuleRadius = 0.4f;
    private const float PlayerCapsuleHeight = 1.3f;
    private const float PlayerCapsuleOffsetY = 1.15f;
    private readonly BlockedProgress _blocked = new();
    private Node3D _self = null!;
    private CharacterBody3D? _selfBody;
    private Node3D _selfVisual = null!;
    private Transform3D _selfStandingVisualTransform;
    private CapsuleShape3D? _selfCapsule;
    private float _selfCapsuleOffsetY;
    private Vector3 _lastFreePos;
    private AnimationPlayer? _selfAnim;
    private string? _selfClip;
    private double _selfActionUntil;
    private int _selfActionRank;
    private int _selfActionAnim = NoActionAnim;
    private Flinch? _selfFlinch;
    private float _selfLift = CapsuleHalf;
    private bool _selfMoving;
    private bool _selfMovingBackward;
    private bool _selfDead;

    private float _myKoX, _myKoZ, _myKoY;
    private double _sendAccum;
    private bool _moveSent;
    private float _lastSentHeading = float.NaN;
    private bool _running = true;
    private bool _isGm;
    private bool _collisionsOff;
    private bool NoClip => _isGm && _collisionsOff;

    private bool GmSpeedHeld => (_isGm || Net.I.GmSpeedGranted) && Held(KeyAction.GmSpeed);
    private Vector3 _moveWish;
    private Vector3 _faceDir = Vector3.Forward;
    private void HandleInput(double delta)
    {
        _movePressedEdge = false;
        _walkPressedEdge = false;
        _walkKeyHeld = false;

        if (_selfDead) { _selfMoving = false; _moveSent = false; return; }
        bool typing = GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit or SpinBox;
        if (typing && !WhisperInputHasFocus()) { _selfMoving = false; SendMoveStop(); return; }

        if (_selfSitting)
        {
            if (!SeatedMoveIntent())
            {
                _selfMoving = false;
                _moveWish = Vector3.Zero;
                if (_selfBody != null) _selfBody.Velocity = Vector3.Zero;
                SendMoveStop();
                return;
            }
            StandUp();
        }

        var wish = ProfileMoveWish(delta, typing);
        _moveWish = MotorRules.Normalize(wish);

        _selfMoving = wish != Vector3.Zero;
        if (_selfMoving) CloseInteractionDialogs();
        if (wish == Vector3.Zero && !_turning)
        {
            SendMoveStop();
            return;
        }

        wish = _moveWish;
        bool rooted = IsRootedByCast();
        float speed = MotorRules.Speed(_selfMovingBackward, _running, MoveSpeedMultiplier(), GmSpeedHeld,
                                       rooted || IsStunned());

        var wasAt = _self.Position;
        bool slid = false;
        if (_selfBody != null)
        {
            _selfBody.Velocity = wish * speed;
            slid = _selfBody.MoveAndSlide();
        }
        var resolved = _selfBody != null ? _self.Position : wasAt + wish * speed * (float)delta;

        var (koX, koZ) = WorldToKo(resolved);
        var grounded = GroundPos(koX, koZ, resolved.Y - _selfLift, _selfLift);
        float objY = ObjectFloorY(grounded, resolved.Y - _selfLift);
        bool onObject = objY > grounded.Y || (_zone == JuraidZone && objY > float.NegativeInfinity / 2f);
        if (onObject) grounded.Y = objY + _selfLift;

        bool mayOverlap = slid || onObject || MayHaveObjectFloor(koX, koZ);
        var final = grounded;
        if (mayOverlap && CapsuleOverlaps(grounded))
            final = StepOffLedge(grounded, resolved.Y, out var ledge) ? ledge : _lastFreePos;
        _lastFreePos = final;
        if (_selfBody == null || final != resolved) _self.Position = final;

        (koX, koZ) = WorldToKo(final);
        _myKoX = koX; _myKoZ = koZ; _myKoY = final.Y - _selfLift;

        if (!rooted && (_selfMoving || _turning))
            _self.RotationDegrees = new Vector3(0, FacingFlipDeg - Coord.KoHeading(-_faceDir.X, _faceDir.Z), 0);

        var moved = new Vector2(final.X - wasAt.X, final.Z - wasAt.Z).Length();
        if (_blocked.Step(moved, speed, delta, _selfMoving))
        {
            _selfMoving = false;
            speed = 0f;
        }
        if (_blocked.GiveUp)
        {
            _hasMoveTarget = false;
            _autoMoveForward = false;
            _terrainMoveHeld = false;
        }

        bool travelling = _selfMoving && speed > 0f;
        _sendAccum += delta;
        if (!travelling && _moveSent)
        {
            SendMoveStop();
            SendHeadingIfChanged(koX, koZ);
        }
        else if (_sendAccum >= 1.0 / SendHz)
        {
            _sendAccum = 0;
            if (travelling)
            {
                Net.I.SendMove(koX, koZ, _myKoY, _selfMovingBackward ? -speed : speed,
                               _moveSent ? Net.MoveEchoMove : Net.MoveEchoStart);
                _moveSent = true;
            }
            SendHeadingIfChanged(koX, koZ);
        }
    }

    private void SendMoveStop()
    {
        if (!_moveSent) return;
        _moveSent = false;
        _sendAccum = 0;
        Net.I.SendMove(_myKoX, _myKoZ, _myKoY, 0f, Net.MoveEchoFinish);
    }

    private bool StepOffLedge(Vector3 below, float edgeY, out Vector3 ledge)
    {
        ledge = new Vector3(below.X, edgeY, below.Z);
        return edgeY > below.Y + StepUp && !CapsuleOverlaps(ledge);
    }

    private void SendHeadingIfChanged(float koX, float koZ)
    {
        var (faceX, faceZ) = WorldToKo(_self.Position + _faceDir);
        float koHeading = Coord.KoHeading(faceX - koX, faceZ - koZ);
        if (!MotorRules.HeadingChanged(koHeading, _lastSentHeading)) return;
        Net.I.SendRotate(koHeading);
        _lastSentHeading = koHeading;
    }

    private bool SeatedMoveIntent() =>
        _hasMoveTarget || _terrainMoveHeld || _autoMoveForward
        || Held(KeyAction.MoveForward) || Held(KeyAction.MoveBackward);

    private void OnWarp(float koX, float koZ)
    {
        if (_self == null) return;
        var pos = GroundPos(koX, koZ, _self.Position.Y - _selfLift, _selfLift);
        float objY = ObjectFloorY(pos, pos.Y - _selfLift);
        if (objY > pos.Y || (_zone == JuraidZone && objY > float.NegativeInfinity / 2f)) pos.Y = objY + _selfLift;
        _self.Position = pos;
        _lastFreePos = pos;
        _myKoX = koX; _myKoZ = koZ; _myKoY = pos.Y - _selfLift;
        if (Now() < _blinkWarpUntil)
        {
            _blinkWarpUntil = 0;
            return;
        }
        Fx.Spawn(Net.I.LastEnter.Nation == Nations.Karus ? "warp_ka" : "warp_el", _self, Vector3.Zero,
            oneShot: true);
        Audio.Play(Sfx.WarpZone, pos);
    }

    private static CapsuleShape3D CapsuleShape(float radius) =>
        new() { Radius = radius, Height = PlayerCapsuleHeight };

    private static CollisionShape3D BodyCapsule(Shape3D shape, float lift) => new()
    {
        Shape = shape,
        Position = new Vector3(0, PlayerCapsuleOffsetY - lift, 0),
    };

    private static CharacterBody3D MakePlayerBody(Node3D visual)
    {
        var body = new CharacterBody3D { MotionMode = CharacterBody3D.MotionModeEnum.Floating };
        body.AddChild(BodyCapsule(CapsuleShape(PlayerCapsuleRadius), 0f));
        body.AddChild(visual);
        return body;
    }

    private void ApplyCollisionPolicy()
    {
        if (_selfBody == null) return;
        _selfBody.CollisionMask = NoClip ? 0u : WorldCollisionLayer | BlockerCollisionLayer;
    }

    private void SetCollisions(bool on)
    {
        if (!_isGm) return;
        _collisionsOff = !on;
        ApplyCollisionPolicy();
        RefreshAdminCollisionSwitch();
        Chat.Info(on ? "Collision enabled." : "Collision disabled — you now walk through everything.");
    }

    private bool RunLocalCommand(string command)
    {
        string[] parts = command.Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
        if (TryBenchCommand(parts)) return true;
        if (parts.Length == 0 || !parts[0].Equals("collision", System.StringComparison.OrdinalIgnoreCase))
            return false;
        if (!_isGm) return false;
        bool on = parts.Length < 2
            ? _collisionsOff
            : parts[1].Equals("on", System.StringComparison.OrdinalIgnoreCase);
        SetCollisions(on);
        return true;
    }
}
