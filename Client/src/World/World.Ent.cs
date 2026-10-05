using System.Collections.Generic;
using Godot;
using LibreKO.Crowd;

namespace LibreKO;

public partial class World
{
    private sealed class Ent
    {
        public int Id;
        public Node3D Body = null!;
        public bool Infiltrating;
        public bool StealthUndetected;
        public float ActionTimeScale = 1f;
        public StaticBody3D? GateBlocker;
        public EntityVisual Visual;
        public Node3D? Rig;
        public PooledRig? Pooled;
        public Skeleton3D? Skeleton;
        public Label3D? NameTag;
        public PlateStack? Plate;
        public Node3D? IndicatorFx;
        public string IndicatorName = "";
        public Node3D? RoleFx;
        public AnimationPlayer? Anim;
        public AnimationPlayer? RigAnim;
        public Flinch? Flinch;
        public string? Clip;
        public AnimationPlayer?[]? WingAnims;
        public string?[] WingClips = new string?[WingSlotCount];
        public HoverClips? Hover;
        public double ActionUntil;
        public int ActionRank;
        public int ActionAnim = NoActionAnim;
        public string? ActionClip;
        public bool Gathering;
        public bool GatherFishing;
        public double CombatStanceUntil;
        public bool CombatStance;
        public bool Dead;
        public double CorpseRemoveAt;
        public double LastMoveAt;
        public Vector3 Pos;
        public float Yaw;
        public Vector3 Target;
        public bool HasTarget;
        public bool Grounded;
        public float Speed;
        public float Lift;
        public float KoX, KoZ, KoY;
        public bool IsNpc, IsMonster;
        public bool Statue;
        public bool Attackable;
        public float TargetYaw;
        public bool Backwards;
        public bool Sitting;
        public float OriginalTagY;
        public Aabb? HitFxBox;
        public float Radius = DefaultFootprint;
        public float BoundRadius = DefaultBound;
        public string Name = "";
        public int GateOpen;
        public Node3D? BridgeVisual;
        public StaticBody3D? BridgeFloor;
        public int ObjectType;
        public int Level;
        public int Hp, MaxHp;
        public int ModelId, Size, Nation, NpcId, NpcType;
        public int Race, Face, Hair;
        public int CapeId, CapeR, CapeG, CapeB, KnightsId, ClanGrade, ClanRanking;
        public bool IsGm;
        public bool HelmetHidden;
        public int PersonalRank = NationRankAura.Unranked;
        public int[] Gear = System.Array.Empty<int>();
        public Dictionary<int, (Mesh? Mesh, Skin? Skin)> DefaultParts = new();
        public float SpawnX, SpawnZ, SpawnY, SpawnDir;
        public string ModelStem = "";
        public AnimationRate Rate;
        public bool AnimActive = true;
        public bool WingsActive = true;
        public AttachmentTier Tier;
        public bool TierStale;
        public int LodSlot;
        public float Alpha = 1f;
        public bool Parked;
        public string? StepClip;
        public int StepPlays;
        public double StepPos;
        public int StepPhase;
        public int StrikeTarget = -1;
        public double AnimAccum;
        public float Scale = 1f;
        public CrowdModel? CrowdModel;
        public int CrowdSlot = -1;
        public readonly List<int> CrowdBuckets = new();
        public readonly CrowdAnimator Motion = new();
        public int CrowdFrame = -1;
        public bool CrowdPosed;
        public double CrowdSampledAt;
        public bool WantDetailed;
        public bool BodyStale;
        public Vector3 FlushedPos;
        public float FlushedYaw;
        public double FlushedAt;
        public int BodyCarried;
        public bool Transformed;
        public string[]? RigPaths;
        public bool RenderShadows;
        public float RenderDistance = -1f;
        public double BodyFollowUntil;
        public double TierChangedAt = double.NegativeInfinity;

        public bool AnimPaused => Rate == AnimationRate.Paused;

        public VisualFacts Facts => new(Visual, CrowdModel is { Ready: true }, Parked, Transformed, Anim != null, Alpha);
    }

    private sealed class PendingSpawn
    {
        public PendingSpawn(EntitySnapshot info) => Info = info;

        public EntitySnapshot Info { get; }
        public string[]? Paths;
    }

    private static bool InCrowd(Ent e) => e.Visual == EntityVisual.Crowd;

    private static bool NodeVisual(Ent e) => EntityVisualRules.UsesNodes(e.Visual);

    private static void SetVisual(Ent e, EntityVisual visual, double changedAt = double.NegativeInfinity)
    {
        e.Visual = visual;
        e.TierChangedAt = changedAt;
    }

    private static Transform3D EntityXform(Ent e) => CrowdPacking.EntityTransform(e.Pos, Mathf.DegToRad(e.Yaw));
}
