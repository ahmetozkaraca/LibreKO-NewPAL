using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LibreKO.Crowd;
using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class CrowdMembersTests
{
    [Fact]
    public void MembersPackSlotAndParameterPairs()
    {
        var members = new CrowdMembers();
        members.Set(4, 40);
        members.Set(9, 90);

        Assert.Equal(new uint[] { 4, 40, 9, 90 }, members.Packed.ToArray());
        Assert.True(members.Dirty);
    }

    [Fact]
    public void AnUnchangedParameterDoesNotDirtyTheBucket()
    {
        var members = new CrowdMembers();
        members.Set(4, 40);
        members.Dirty = false;

        members.Set(4, 40);
        Assert.False(members.Dirty);
        members.Set(4, 41);
        Assert.True(members.Dirty);
    }

    [Fact]
    public void RemovingMovesTheLastMemberIntoTheGap()
    {
        var members = new CrowdMembers();
        members.Set(1, 10);
        members.Set(2, 20);
        members.Set(3, 30);

        Assert.True(members.Remove(1));
        Assert.False(members.Remove(1));

        Assert.Equal(new uint[] { 3, 30, 2, 20 }, members.Packed.ToArray());
        members.Remove(3);
        Assert.Equal(new uint[] { 2, 20 }, members.Packed.ToArray());
    }

    [Fact]
    public void TheBucketGrowsPastItsInitialCapacity()
    {
        var members = new CrowdMembers();
        for (int i = 0; i < CrowdMembers.MinCapacity * 3; i++) members.Set(i, (uint)i);

        Assert.Equal(CrowdMembers.MinCapacity * 3, members.Count);
        Assert.True(members.Capacity >= members.Count);
        Assert.Equal((uint)(CrowdMembers.MinCapacity * 3 - 1), members.Packed[^1]);
    }

    [Fact]
    public void SlotsAreReusedAfterRelease()
    {
        var pool = new SlotPool();
        int a = pool.Take();
        int b = pool.Take();
        pool.Release(a);

        Assert.Equal(a, pool.Take());
        Assert.Equal(2, pool.HighWater);
        Assert.NotEqual(a, b);
        Assert.Throws<ArgumentOutOfRangeException>(() => pool.Release(5));
    }

    [Fact]
    public void SlotAtReadsThePackedSlot()
    {
        var members = new CrowdMembers();
        members.Set(7, 70);
        members.Set(3, 30);
        members.Remove(7);

        Assert.Equal(3, members.SlotAt(0));
    }
}
