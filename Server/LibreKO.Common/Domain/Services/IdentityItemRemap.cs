namespace LibreKO.Common.Domain.Services;

public sealed class IdentityItemRemap : IItemRemap
{
    public static readonly IdentityItemRemap Instance = new();

    private IdentityItemRemap()
    {
    }

    public int Resolve(int itemId) => itemId;

    public bool IsRetired(int itemId) => false;
}
