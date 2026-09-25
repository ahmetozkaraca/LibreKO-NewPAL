using Godot;

namespace LibreKO.Domain;

public enum AttachmentTier
{
    Full,
    WeaponsOnly,
    Bare,
}

public enum AnimationRate
{
    Full,
    OffScreen,
    Throttled,
    Paused,
}

public static class EntityLod
{
    public const float FullAttachmentRange = 50f;
    public const float WeaponRange = 90f;
    public const float TierHysteresis = 5f;

    public const float AnimFullRange = 45f;
    public const float AnimPauseHysteresis = 12f;
    public const double ThrottledStep = 0.1;

    public const float ViewConeCos = 0.26f;
    public const float ViewMargin = 1f;

    public const int PassSlots = 12;

    public static AttachmentTier TierFor(float distance, AttachmentTier current)
    {
        float fullEdge = FullAttachmentRange + (current == AttachmentTier.Full ? TierHysteresis : -TierHysteresis);
        float weaponEdge = WeaponRange + (current == AttachmentTier.Bare ? -TierHysteresis : TierHysteresis);
        if (distance <= fullEdge) return AttachmentTier.Full;
        return distance <= weaponEdge ? AttachmentTier.WeaponsOnly : AttachmentTier.Bare;
    }

    public static AnimationRate RateFor(float distanceSq, bool inView, float renderDistance, AnimationRate current)
    {
        float pause = current == AnimationRate.Paused ? renderDistance - AnimPauseHysteresis : renderDistance;
        if (pause <= 0f || distanceSq > pause * pause) return AnimationRate.Paused;
        if (!inView) return AnimationRate.OffScreen;
        return distanceSq > AnimFullRange * AnimFullRange ? AnimationRate.Throttled : AnimationRate.Full;
    }

    public static bool InView(Vector3 toEntity, Vector3 cameraForward, float radius) =>
        toEntity.Dot(cameraForward) >= toEntity.Length() * ViewConeCos - radius - ViewMargin;

    public static bool PassDue(int slot, ulong frame) => (frame + (ulong)slot) % PassSlots == 0;

    public static bool SampleDue(float distanceSq, double sinceSample) =>
        distanceSq <= AnimFullRange * AnimFullRange || sinceSample >= ThrottledStep;
}

public static class BodyFlush
{
    public const float MoveEpsilon = 0.002f;
    public const float TurnEpsilonDegrees = 0.05f;

    public static bool Drifted(float movedSq, float turnedDegrees) =>
        movedSq > MoveEpsilon * MoveEpsilon || turnedDegrees > TurnEpsilonDegrees;

    public static bool Due(AnimationRate rate, bool drifted, double sinceFlush) =>
        drifted && (rate == AnimationRate.Full || sinceFlush >= EntityLod.ThrottledStep);
}
