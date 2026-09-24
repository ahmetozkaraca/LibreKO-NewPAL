using LibreKO.Domain;

namespace LibreKO;

public partial class World
{
    private readonly PendingReply _weaponSetReply = new();

    private void WeaponSetInit() => Net.I.WeaponSetResultEvent += OnWeaponSetResult;

    private void WeaponSetDispose() => Net.I.WeaponSetResultEvent -= OnWeaponSetResult;

    private void SwapWeaponSet()
    {
        if (_weaponSetReply.Waiting || _moveReply.Waiting || _moveQueue.Count > 0 || _selfDead) return;
        AwaitReply(_weaponSetReply, () => CombatNotice(NoReplyText));
        Net.I.SendSwapWeaponSet();
    }

    private void OnWeaponSetResult(ItemMove.WeaponSetResult result)
    {
        if (result == ItemMove.WeaponSetResult.State) return;
        _weaponSetReply.Settle();
        if (ItemMove.WeaponSetRefusal(result) is { } refusal)
            CombatNotice(refusal);
    }
}
