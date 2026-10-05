using Godot;
using LibreKO.Domain;

namespace LibreKO;

public partial class World
{
    private double _moveBuffUntil;
    private float _moveBuffPercent = BuffKind.NeutralPercent;

    private int _castingSkillId;
    private double _castingUntil;
    private float _castAnimScale = 1f;

    private MoveKeys _movePrevMask;
    private bool _movePressedEdge;
    private bool _walkPressedEdge;
    private bool _clickMovePressedEdge;
    private bool _walkKeyHeld;
    private bool _moveInputHeld;
    private const double CastHoldCancelGraceSeconds = 0.15;

    private const float AnimSpeedDeltaMin = 0.01f;
    private const float AnimSpeedDeltaMax = 10.0f;

    private void ApplySelfAnimSpeed()
    {
        if (_selfAnim == null) return;
        float delta = IsRootedByCast() ? _castAnimScale
            : SelfSwinging() ? AttackSpeedMultiplier()
            : _selfMoving ? MoveSpeedMultiplier() : 1f;
        if (delta < AnimSpeedDeltaMin || delta >= AnimSpeedDeltaMax) return;
        if (!Mathf.IsEqualApprox(_selfAnim.SpeedScale, delta)) _selfAnim.SpeedScale = delta;
    }

    private float MoveSpeedMultiplier()
    {
        if (Now() >= _moveBuffUntil)
        {
            _moveBuffPercent = BuffKind.NeutralPercent;
            return 1f;
        }
        return _moveBuffPercent / BuffKind.NeutralPercent;
    }

    private void ApplyMoveSpeedBuff(SkillData.Skill s, int duration) =>
        ApplyMoveSpeedBuff(s.MoveSpeedPercent, duration);

    private void ApplyMoveSpeedBuff(int pct, int duration)
    {
        if (pct <= 0 || pct == BuffKind.NeutralPercent || duration <= 0) return;
        if (HasActiveFragmentOfManes() && pct > BuffKind.NeutralPercent) return;

        _moveBuffPercent = pct;
        _moveBuffUntil = Now() + duration;
    }

    private void ClearMoveSpeedBuff()
    {
        _moveBuffPercent = BuffKind.NeutralPercent;
        _moveBuffUntil = 0;
    }

    private bool IsRootedByCast() => _castingSkillId != 0 && Now() < _castingUntil;

    private void BeginCast(SkillData.Skill s)
    {
        if (!s.RootsCaster) return;
        _hasMoveTarget = false;
        if (_castingSkillId == s.Id && Now() < _castingUntil) return;
        _castingSkillId = s.Id;
        _castingUntil = Now() + s.CastSeconds;
    }

    private void EndCast(int skillId)
    {
        if (_castingSkillId == skillId || skillId == 0)
        {
            _castingSkillId = 0;
            _castingUntil = 0;
            _castAnimScale = 1f;
        }
    }

    private const float CastStretchMinSeconds = 0.1f;

    private void StretchCastAnimation(SkillData.Skill s)
    {
        _castAnimScale = 1f;
        if (s.CastSeconds <= CastStretchMinSeconds || _selfAnim == null) return;
        var clip = _selfAnim.GetAnimation(_selfAnim.CurrentAnimation);
        if (clip == null || clip.Length <= 0f) return;
        _castAnimScale = (float)(clip.Length / s.CastSeconds);
        _selfActionUntil = Now() + s.CastSeconds;
    }

    private const double RangedCommitSeconds = 0.4;

    private void CastMoveCancelTick()
    {
        if (_castingSkillId == 0) return;
        var s = SkillData.Get(_castingSkillId);
        if (s is not { HasCastPhase: true }) return;
        if (_movePressedEdge) { InterruptSelfCast(); return; }
        if (!_moveInputHeld) return;
        if (!s.NeedsFlying && Now() - (_castingUntil - s.CastSeconds) >= CastHoldCancelGraceSeconds)
            InterruptSelfCast();
    }

    private void InterruptSelfCast()
    {
        int skillId = _castingSkillId;
        if (skillId == 0) return;
        var s = SkillData.Get(skillId);
        if (s == null) return;
        bool pastCommit = Now() >= _castingUntil - s.CastSeconds + RangedCommitSeconds;
        bool released = CastInterrupt.IsReleased(Now(), _castingUntil, PendingCastPreEffect(skillId));
        switch (CastInterrupt.OnMove(s.HasCastPhase, released, s.NeedsFlying, pastCommit))
        {
            case CastInterruptAction.ReleaseEarly: ReleaseSelfCastEarly(skillId); break;
            case CastInterruptAction.Cancel: CancelSelfCast(skillId); break;
        }
    }

    private void ReleaseSelfCastEarly(int skillId)
    {
        double now = Now();
        for (int i = 0; i < _pendingCasts.Count; i++)
        {
            var pc = _pendingCasts[i];
            if (pc.SkillId != skillId || pc.Stage != PendingFlying) continue;
            pc.EffectTime = now;
            _pendingCasts[i] = pc;
        }
        StopSkillFx(_myId, skillId, MagicSub.Casting);
        EndCast(skillId);
        _selfActionUntil = 0;
        _selfClip = null;
    }

    private void CancelSelfCast(int skillId)
    {
        StopSkillFx(_myId, skillId);
        EndCast(skillId);
        ClearPendingCast(skillId);
        var s = SkillData.Get(skillId);
        if (s != null)
            CancelSkillCooldown(s);
        Net.I.SendMagic(MagicSub.Fail, skillId, _myId);
        _selfActionUntil = 0;
        _selfClip = null;
    }
}
