using System.Collections.Concurrent;
using LibreKO.Common.Infrastructure.Network;
using LibreKO.Game.Configuration;
using LibreKO.Game.World;
using Microsoft.Extensions.Options;

namespace LibreKO.Game.Protocol;

public sealed class FeatureGatedInGameOpcodeRouter(
    GuardedInGameOpcodeRouter inner,
    IPacketGuard guard,
    SessionManager sessionManager,
    IOptions<GameServerSettings> settings) : IInGameOpcodeRouter
{
    private readonly ConcurrentDictionary<GameOpcodes, Func<IClient, Packet, Task>?> _gated = new();

    public Func<IClient, Packet, Task>? Resolve(GameOpcodes opcode)
        => _gated.GetOrAdd(opcode, Wrap);

    private Func<IClient, Packet, Task>? Wrap(GameOpcodes opcode)
    {
        var handler = inner.Resolve(opcode);
        if (handler == null || !FeatureGate.Covers(opcode))
            return handler;

        return (client, packet) => settings.Value.Features.IsEnabled(FeatureGate.FeatureOf(opcode, packet))
            ? handler(client, packet)
            : RefuseAsync(client, packet, opcode);
    }

    private async Task RefuseAsync(IClient client, Packet packet, GameOpcodes opcode)
    {
        if (!guard.Admit(client, opcode))
            return;

        var session = sessionManager.GetByClientId(client.Id);
        if (session == null)
            return;

        var refusal = FeatureGate.Refusal(opcode, packet, session);
        if (refusal != null)
            await client.SendPacket(refusal);
    }
}
