using Godot;
using Xunit;

namespace LibreKO.Tests;

public class FxLinksTests
{
    private const double Refresh = 1.0;
    private const double Frame = 1.0 / 60.0;

    private sealed class Node
    {
        public Node? Parent;
        public Transform3D Local = Transform3D.Identity;
        public bool Alive = true;
        public bool Anchored;
        public bool Moves;
        public int Reads;

        public Transform3D TrueWorld => Parent == null ? Local : Parent.TrueWorld * Local;
    }

    private sealed class Scene : IFxLinkNodes<Node>
    {
        public double Now { get; set; }

        public double RefreshAfter() => Refresh;

        public bool Valid(Node node) => node.Alive;

        public bool TryAnchor(Node node, out Transform3D world)
        {
            world = node.Anchored ? node.TrueWorld : default;
            return node.Anchored;
        }

        public Node? LinkParent(Node node) => node.Parent;

        public bool Moves(Node node) => node.Moves;

        public Transform3D Local(Node node)
        {
            node.Reads++;
            return node.Local;
        }

        public Transform3D World(Node node) => node.TrueWorld;
    }

    private static Transform3D At(float x, float y = 0f, float z = 0f) => new(Basis.Identity, new Vector3(x, y, z));

    private static Transform3D Turned(float yaw, Vector3 at) => new(new Basis(Vector3.Up, yaw), at);

    private static (Node Body, Node Visual, Node Skeleton, Node Bone, Node Weapon) Rig(Node world)
    {
        var body = new Node { Parent = world, Local = Turned(0.5f, new Vector3(10f, 0f, 3f)), Anchored = true };
        var visual = new Node { Parent = body, Local = Turned(0.2f, Vector3.Zero).Scaled(new Vector3(1.1f, 1.1f, 1.1f)) };
        var skeleton = new Node { Parent = visual, Local = At(0f, 0.9f) };
        var bone = new Node { Parent = skeleton, Local = At(0.3f, 0.4f), Moves = true };
        var weapon = new Node { Parent = bone, Local = Turned(1f, new Vector3(0f, 0.2f, 0f)) };
        return (body, visual, skeleton, bone, weapon);
    }

    private static void Frames(Scene scene, FxLinks<Node> links, int count, System.Action? each = null)
    {
        for (int i = 0; i < count; i++)
        {
            scene.Now += Frame;
            links.BeginFrame();
            each?.Invoke();
            links.EndFrame();
        }
    }

    private static void AssertNear(Transform3D expected, Transform3D actual)
    {
        Assert.True(expected.IsEqualApprox(actual), $"{expected} != {actual}");
    }

    [Fact]
    public void AStaticChainFollowsItsAnchoredBodyEveryFrame()
    {
        var scene = new Scene();
        var links = new FxLinks<Node>(scene);
        var (body, _, _, _, weapon) = Rig(new Node());

        Frames(scene, links, 200, () =>
        {
            body.Local = body.Local.Translated(Vector3.Forward * 0.1f);
            AssertNear(weapon.TrueWorld, links.Global(weapon));
        });
    }

    [Fact]
    public void SettledStaticLinksAreNotReadEveryFrame()
    {
        var scene = new Scene();
        var links = new FxLinks<Node>(scene);
        var (_, visual, skeleton, bone, weapon) = Rig(new Node());
        Frames(scene, links, 200, () => links.Global(weapon));
        visual.Reads = skeleton.Reads = weapon.Reads = bone.Reads = 0;

        const int frames = 30;
        Frames(scene, links, frames, () => links.Global(weapon));

        Assert.InRange(bone.Reads, frames, frames + 1);
        Assert.True(visual.Reads + skeleton.Reads + weapon.Reads <= 3);
    }

    [Fact]
    public void AMovingBoneIsFollowedTheFrameItMoves()
    {
        var scene = new Scene();
        var links = new FxLinks<Node>(scene);
        var (_, _, _, bone, weapon) = Rig(new Node());
        Frames(scene, links, 200, () => links.Global(weapon));

        float swing = 0f;
        Frames(scene, links, 50, () =>
        {
            swing += 0.1f;
            bone.Local = Turned(swing, new Vector3(0.3f, 0.4f, 0f));
            AssertNear(weapon.TrueWorld, links.Global(weapon));
        });
    }

    [Fact]
    public void AStaticNodeThatStartsMovingIsFollowedAfterItsNextCheck()
    {
        var scene = new Scene();
        var links = new FxLinks<Node>(scene);
        var (_, visual, _, _, weapon) = Rig(new Node());
        Frames(scene, links, 200, () => links.Global(weapon));

        int checkFrames = (int)(Refresh / Frame) + 2;
        float lean = 0f;
        Frames(scene, links, checkFrames, () =>
        {
            lean += 0.05f;
            visual.Local = Turned(lean, Vector3.Zero);
            links.Global(weapon);
        });

        Frames(scene, links, 50, () =>
        {
            lean += 0.05f;
            visual.Local = Turned(lean, Vector3.Zero);
            AssertNear(weapon.TrueWorld, links.Global(weapon));
        });
    }

    [Fact]
    public void ForgettingAMovedRigFollowsItsNewBodyAtOnce()
    {
        var scene = new Scene();
        var links = new FxLinks<Node>(scene);
        var world = new Node();
        var (_, visual, _, _, weapon) = Rig(world);
        var (_, otherVisual, _, _, otherWeapon) = Rig(world);
        var shelf = new Node { Parent = world, Local = At(-50f) };
        var next = new Node { Parent = world, Local = At(40f, 0f, -7f), Anchored = true };
        Frames(scene, links, 200, () =>
        {
            links.Global(weapon);
            links.Global(otherWeapon);
        });

        visual.Parent = shelf;
        links.Forget(visual);
        visual.Parent = next;
        visual.Local = Transform3D.Identity;
        links.Forget(visual);
        otherVisual.Reads = 0;

        Frames(scene, links, 5, () =>
        {
            AssertNear(weapon.TrueWorld, links.Global(weapon));
            AssertNear(otherWeapon.TrueWorld, links.Global(otherWeapon));
        });
        Assert.Equal(0, otherVisual.Reads);
    }

    [Fact]
    public void AnEffectAnchorIsResolvedOncePerFrame()
    {
        var scene = new Scene();
        var links = new FxLinks<Node>(scene);
        var (_, _, _, bone, weapon) = Rig(new Node());
        Frames(scene, links, 200, () => links.Global(weapon));
        bone.Reads = 0;

        Frames(scene, links, 10, () =>
        {
            links.Global(weapon);
            links.Global(weapon);
            links.Global(bone);
        });

        Assert.InRange(bone.Reads, 10, 11);
    }

    [Fact]
    public void OutsideTheFrameEveryQueryReadsTheScene()
    {
        var scene = new Scene();
        var links = new FxLinks<Node>(scene);
        var (_, _, _, bone, weapon) = Rig(new Node());
        Frames(scene, links, 200, () => links.Global(weapon));

        bone.Local = At(2f);
        AssertNear(weapon.TrueWorld, links.Global(weapon));
        bone.Local = At(-2f);
        AssertNear(weapon.TrueWorld, links.Global(weapon));
    }

    [Fact]
    public void ANodeWhoseParentWasFreedFallsBackToItsSceneTransform()
    {
        var scene = new Scene();
        var links = new FxLinks<Node>(scene);
        var (_, _, skeleton, _, weapon) = Rig(new Node());
        var holder = new Node { Parent = weapon, Local = At(0f, 1f) };
        Frames(scene, links, 200, () => links.Global(holder));

        weapon.Alive = false;
        holder.Parent = skeleton;

        Frames(scene, links, 3, () => AssertNear(holder.TrueWorld, links.Global(holder)));
    }

    [Fact]
    public void PruningDropsFreedNodesAndKeepsFollowingTheRest()
    {
        var scene = new Scene();
        var links = new FxLinks<Node>(scene);
        var world = new Node();
        var (_, _, _, _, weapon) = Rig(world);
        var (_, gone, _, _, goneWeapon) = Rig(world);
        Frames(scene, links, 200, () =>
        {
            links.Global(weapon);
            links.Global(goneWeapon);
        });
        int before = links.Count;

        gone.Alive = false;
        links.Prune();

        Assert.Equal(before - 1, links.Count);
        Frames(scene, links, 5, () => AssertNear(weapon.TrueWorld, links.Global(weapon)));
    }
}
