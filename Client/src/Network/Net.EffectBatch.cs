namespace LibreKO.Network;

public partial class Net : IEffectSink
{
    public const byte AttackTypeMelee = 1;

    private readonly short[] _magicData = new short[EffectBatchReader.PayloadSlots];

    private void HandleEffectBatch(Packet p) => EffectBatchReader.Read(p, _magicData, this);

    void IEffectSink.Magic(int sub, int skillId, int casterId, int targetId, short[] data) =>
        RaiseMagic(sub, skillId, casterId, targetId, data);

    void IEffectSink.Attack(int result, int attackerId, int targetId) =>
        RaiseAttack(AttackTypeMelee, result, attackerId, targetId);
}
