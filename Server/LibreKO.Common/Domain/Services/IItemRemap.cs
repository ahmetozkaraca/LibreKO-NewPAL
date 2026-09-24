namespace LibreKO.Common.Domain.Services;

public interface IItemRemap
{
    int Resolve(int itemId);

    bool IsRetired(int itemId);
}
