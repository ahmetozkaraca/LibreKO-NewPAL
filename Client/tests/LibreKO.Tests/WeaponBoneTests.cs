using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using LibreKO.Crowd;
using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class WeaponBoneTests
{
    [Fact]
    public void TheRightHandWeaponRidesTheFirstBoneUnderTheRightWrist()
    {
        string[] names = { "Hips", "Right Wrist", "LeftWrist", "End_Site", "End_Site_2" };
        int[] parents = { -1, 0, 0, 2, 1 };

        Assert.Equal(4, WeaponBones.For(names, parents, WeaponHand.Right));
    }

    [Fact]
    public void AWristWithoutChildrenHoldsTheWeaponItself()
    {
        string[] names = { "Hips", "RightWrist" };
        int[] parents = { -1, 0 };

        Assert.Equal(1, WeaponBones.For(names, parents, WeaponHand.Right));
    }

    [Fact]
    public void AShieldRidesTheLeftForearm()
    {
        string[] names = { "Hips", "Left Elbow", "LeftWrist" };
        int[] parents = { -1, 0, 1 };

        Assert.Equal(1, WeaponBones.For(names, parents, WeaponHand.Shield));
        Assert.Equal(new[] { -1, 2, 1 }, WeaponBones.Table(names, parents));
    }

    [Theory]
    [InlineData("Right Wrist", "rightwrist", true)]
    [InlineData("RIGHTWRIST", "rightwrist", true)]
    [InlineData("RightWristTwist", "rightwrist", false)]
    [InlineData("Right", "rightwrist", false)]
    public void BoneNamesMatchIgnoringSpacesAndCase(string name, string key, bool same)
    {
        Assert.Equal(same, WeaponBones.SameBone(name, key));
    }

    [Fact]
    public void BoneNamesMatchTheSameWayInATurkishCulture()
    {
        var saved = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
            Assert.True(WeaponBones.SameBone("LEFTWRIST", "leftwrist"));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = saved;
        }
    }
}
