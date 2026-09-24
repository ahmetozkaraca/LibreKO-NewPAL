namespace LibreKO.Game.Tests;

internal static class PacketBytes
{
    public static bool ContainsInt(byte[] data, int value)
    {
        var needle = BitConverter.GetBytes(value);
        for (var index = 0; index + needle.Length <= data.Length; index++)
        {
            if (data.AsSpan(index, needle.Length).SequenceEqual(needle))
                return true;
        }

        return false;
    }
}
