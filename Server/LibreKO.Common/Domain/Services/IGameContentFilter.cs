using LibreKO.Common.Domain.Entities.GameData;

namespace LibreKO.Common.Domain.Services;

public interface IGameContentFilter
{
    IReadOnlyDictionary<int, ItemData> FilterItems(IReadOnlyDictionary<int, ItemData> items);

    IReadOnlyDictionary<int, MagicData> FilterMagic(IReadOnlyDictionary<int, MagicData> magic);

    IReadOnlyDictionary<int, MagicType4Data> FilterBuffs(IReadOnlyDictionary<int, MagicType4Data> buffs);

    IReadOnlyDictionary<int, MagicType1Data> FilterStrikes(IReadOnlyDictionary<int, MagicType1Data> strikes);
}
