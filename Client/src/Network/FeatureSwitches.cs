namespace LibreKO.Network;

public static class FeatureSwitches
{
    public static FeatureSet Read(Packet packet) =>
        packet.RemainingBytes >= sizeof(uint)
            ? new FeatureSet((GameFeature)packet.ReadUInt())
            : FeatureSet.AllEnabled;
}
