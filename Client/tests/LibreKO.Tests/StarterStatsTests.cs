using LibreKO.Domain;
using Xunit;

namespace LibreKO.Tests;

public class StarterStatsTests
{
    private const int KurianClassCode = 13;

    [Theory]
    [InlineData(Nations.Karus)]
    [InlineData(Nations.ElMorad)]
    public void CharacterCreationOffersNoKurian(int nation)
    {
        foreach (int race in StarterStats.RacesFor(nation))
        {
            int[] classes = StarterStats.ClassesFor(race);
            Assert.NotEmpty(classes);
            Assert.DoesNotContain(classes, cls => cls % 100 == KurianClassCode);
        }
    }

    [Theory]
    [InlineData(Nations.Karus)]
    [InlineData(Nations.ElMorad)]
    public void EveryOfferedRaceAndClassHasAStarterRoll(int nation)
    {
        foreach (int race in StarterStats.RacesFor(nation))
            foreach (int cls in StarterStats.ClassesFor(race))
                Assert.NotNull(StarterStats.For(race, cls));
    }
}
