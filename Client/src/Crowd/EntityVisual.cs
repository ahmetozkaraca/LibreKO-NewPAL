using LibreKO.Domain;

namespace LibreKO.Crowd;

public enum EntityVisual
{
    Node,
    Crowd,
    Detailed,
}

public readonly record struct VisualFacts(
    EntityVisual Visual, bool ModelReady, bool Parked, bool Transformed, bool HasAnim, float Alpha);

public static class EntityVisualRules
{
    public static bool UsesNodes(EntityVisual visual) => visual != EntityVisual.Crowd;

    public static bool TierEligible(in VisualFacts f) =>
        f.Visual != EntityVisual.Node && f.ModelReady && !f.Parked && !f.Transformed;

    public static bool Demotable(in VisualFacts f, bool wantDetailed, bool hasRig, bool holdsRigAnim) =>
        hasRig && !wantDetailed && !holdsRigAnim && TierEligible(f);

    public static bool BakedAnimation(in VisualFacts f) =>
        f.Visual == EntityVisual.Crowd && f.ModelReady && !f.HasAnim;

    public static bool CrowdPoseShown(in VisualFacts f, float cullAlpha, float distanceSq, float rangeSq) =>
        BakedAnimation(f) && !f.Parked && f.Alpha >= cullAlpha && distanceSq <= rangeSq;

    public static bool PoseSampleDue(float distanceSq, bool inView, double sinceSample) =>
        inView ? EntityLod.SampleDue(distanceSq, sinceSample) : sinceSample >= EntityLod.ThrottledStep;
}
