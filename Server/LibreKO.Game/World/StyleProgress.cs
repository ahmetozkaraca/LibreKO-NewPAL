namespace LibreKO.Game.World;

public sealed class StyleProgress
{
    public const byte StartingLevel = 1;

    private const int BytesPerStyle = sizeof(byte) + sizeof(long);
    private const int SerializedLength = WeaponStyles.PerClass * BytesPerStyle;

    private readonly byte[] _levels = new byte[WeaponStyles.PerClass];
    private readonly long[] _experience = new long[WeaponStyles.PerClass];

    public StyleProgress() => Reset();

    public bool IsSeeded { get; private set; }

    public byte LevelAt(int slot) => _levels[slot];

    public long ExperienceAt(int slot) => _experience[slot];

    public void Set(int slot, byte level, long experience)
    {
        _levels[slot] = Math.Max(StartingLevel, level);
        _experience[slot] = Math.Max(0, experience);
        IsSeeded = true;
    }

    public void Load(byte[]? data)
    {
        Reset();
        if (data is not { Length: SerializedLength })
            return;

        for (var slot = 0; slot < WeaponStyles.PerClass; slot++)
        {
            var offset = slot * BytesPerStyle;
            Set(slot, data[offset], BitConverter.ToInt64(data, offset + sizeof(byte)));
        }
    }

    public byte[] Serialize()
    {
        if (!IsSeeded)
            return [];

        var data = new byte[SerializedLength];
        for (var slot = 0; slot < WeaponStyles.PerClass; slot++)
        {
            var offset = slot * BytesPerStyle;
            data[offset] = _levels[slot];
            BitConverter.TryWriteBytes(data.AsSpan(offset + sizeof(byte)), _experience[slot]);
        }

        return data;
    }

    private void Reset()
    {
        Array.Fill(_levels, StartingLevel);
        Array.Clear(_experience);
        IsSeeded = false;
    }
}
