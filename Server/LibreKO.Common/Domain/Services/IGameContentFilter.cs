using LibreKO.Common.Domain.Entities.GameData;

namespace LibreKO.Common.Domain.Services;

public interface IGameContentFilter
{
    IReadOnlyDictionary<int, ItemData> FilterItems(IReadOnlyDictionary<int, ItemData> items);
}
