using LibreKO.Common.Domain.Entities.GameData;

namespace LibreKO.Common.Domain.Services;

public interface IGameContentFilter
{
    IReadOnlyDictionary<short, CoefficientData> FilterCoefficients(IReadOnlyDictionary<short, CoefficientData> coefficients);

    IReadOnlyDictionary<int, ItemData> FilterItems(IReadOnlyDictionary<int, ItemData> items);

    IReadOnlyDictionary<int, MagicData> FilterMagic(IReadOnlyDictionary<int, MagicData> magic);

    IReadOnlyDictionary<int, MagicType4Data> FilterBuffs(IReadOnlyDictionary<int, MagicType4Data> buffs);

    IReadOnlyDictionary<int, MagicType1Data> FilterStrikes(IReadOnlyDictionary<int, MagicType1Data> strikes);

    IReadOnlyDictionary<int, MagicType2Data> FilterVolleys(IReadOnlyDictionary<int, MagicType2Data> volleys);

    IReadOnlyDictionary<int, MagicType3Data> FilterOverTime(IReadOnlyDictionary<int, MagicType3Data> overTime);

    IReadOnlyDictionary<int, MagicType9Data> FilterStealth(IReadOnlyDictionary<int, MagicType9Data> stealth);
}
