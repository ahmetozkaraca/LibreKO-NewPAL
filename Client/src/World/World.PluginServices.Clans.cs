using System;
using System.Collections.Generic;
using Godot;
using LibreKO.Network;
using LibreKO.Plugins;

namespace LibreKO;

public partial class World
{
    private sealed class PluginClansBridge : IGameClans
    {
        private const float DyeChannelMax = 255f;

        private readonly World _w;
        private readonly ClanCapeBook _capes = new();
        public readonly PluginHooks Hooks;

        public PluginClansBridge(World w)
        {
            _w = w;
            Hooks = new PluginHooks(w, GameFeed.Clans);
            var net = Net.I;
            Action<int, int, int, int, int> capeUpdate = (clanId, capeId, r, g, b) =>
            {
                _capes.Record(clanId, new ClanCape(capeId, r, g, b));
                w.PluginNotify(GameFeed.Clans);
            };
            Hooks.Track(() => net.ClanCapeUpdateEvent += capeUpdate, () => net.ClanCapeUpdateEvent -= capeUpdate);
            Action<int, int, string, byte, byte, byte, int, int> entityClan =
                (_, _, _, _, _, _, _, _) => w.PluginNotify(GameFeed.Clans);
            Hooks.Track(() => net.EntityClanEvent += entityClan, () => net.EntityClanEvent -= entityClan);
            Hooks.On<int>(h => net.EntityClanClearedEvent += h, h => net.EntityClanClearedEvent -= h);
            Hooks.On<List<ClanStanding>>(h => net.ClanStandingEvent += h, h => net.ClanStandingEvent -= h);
            Hooks.On<MyClanInfo>(h => net.MyClanChangedEvent += h, h => net.MyClanChangedEvent -= h);
        }

        event Action? IGameClans.Changed { add { } remove { } }

        public int MyClanId => _w.MyClan.InClan ? _w.MyClan.ClanId : 0;

        public GameClanEmblem Emblem(int clanId)
        {
            if (clanId <= 0) return GameClanEmblem.None(clanId);
            ClanCape? cape = null;
            int grade = 0, ranking = 0;
            foreach (var e in _w._ents.Values)
            {
                if (e.IsNpc || e.KnightsId != clanId) continue;
                cape = new ClanCape(e.CapeId, e.CapeR, e.CapeG, e.CapeB);
                grade = e.ClanGrade;
                ranking = e.ClanRanking;
                break;
            }
            if (clanId == MyClanId)
            {
                var me = Net.I.LastEnter;
                cape ??= new ClanCape(me.CapeId, me.CapeR, me.CapeG, me.CapeB);
                grade = _w.MyClan.Grade;
                ranking = _w.MyClan.Ranking;
            }
            if (_capes.Find(clanId) is { } recorded) cape = recorded;
            if (cape is not { } worn || !Cape.TryGet(worn.CapeId, out var def))
                return GameClanEmblem.None(clanId) with { Grade = grade, Ranking = ranking };
            return new GameClanEmblem(clanId, worn.CapeId, Cape.ClothTexture(def.C), Cape.MarkTexture(def.M),
                new Color(worn.R / DyeChannelMax, worn.G / DyeChannelMax, worn.B / DyeChannelMax), grade, ranking);
        }
    }
}
