﻿using LibreKO.Domain;

namespace LibreKO;

public partial class World
{
    private readonly PendingReply _shieldReply = new();

    private void ShieldStanceInit() => Net.I.ShieldStanceEvent += OnShieldStance;

    private void ShieldStanceDispose() => Net.I.ShieldStanceEvent -= OnShieldStance;

    private void ToggleShield()
    {
        if (_shieldReply.Waiting || _moveReply.Waiting || _moveQueue.Count > 0 || _selfDead) return;
        AwaitReply(_shieldReply, () => CombatNotice(NoReplyText));
        Net.I.SendToggleShield();
    }

    private void OnShieldStance(ItemMove.ShieldStanceResult result)
    {
        if (result != ItemMove.ShieldStanceResult.State) _shieldReply.Settle();
        if (ItemMove.ShieldStanceRefusal(result) is { } refusal)
        {
            CombatNotice(refusal);
            return;
        }

        RefreshInventoryUI();
        RerenderSelfEquipment();
    }
}
