using System;
using System.Collections.Generic;
using System.Linq;
using LibreKO.Plugins;

namespace LibreKO;

public partial class World
{
    private sealed class PluginServices
    {
        private readonly PluginStatusBridge _status;
        private readonly PluginPartyBridge _party;
        private readonly PluginTradeBridge _trade;
        private readonly PluginShopBridge _shop;
        private readonly PluginWarehouseBridge _warehouse;
        private readonly PluginUpgradeBridge _upgrade;
        private readonly PluginNpcBridge _npc;
        private readonly PluginClansBridge _clans;

        public PluginServices(World w)
        {
            _status = new PluginStatusBridge(w);
            _party = new PluginPartyBridge(w);
            _trade = new PluginTradeBridge(w);
            _shop = new PluginShopBridge(w);
            _warehouse = new PluginWarehouseBridge(w);
            _upgrade = new PluginUpgradeBridge(w);
            _npc = new PluginNpcBridge(w);
            _clans = new PluginClansBridge(w);
        }

        public void Attach() =>
            PluginHost.Game.AttachServices(_status, _party, _trade, _shop, _warehouse, _upgrade, _npc, _clans);

        public void Unsubscribe()
        {
            _party.Hooks.Clear();
            _trade.Hooks.Clear();
            _shop.Hooks.Clear();
            _warehouse.Hooks.Clear();
            _upgrade.Hooks.Clear();
            _npc.Hooks.Clear();
            _clans.Hooks.Clear();
        }
    }

    private sealed class PluginStatusBridge : IGameStatus
    {
        private readonly World _w;

        public PluginStatusBridge(World w) => _w = w;

        event Action? IGameStatus.ClockChanged { add { } remove { } }
        event Action? IGameStatus.Changed { add { } remove { } }

        public int MinuteOfDay => DayClock.MinuteOfDay(_w._dayFrac);
        public string ClockText => DayClock.TimeText(MinuteOfDay);
        public string WeatherText => DayClock.WeatherText(_w._weather);
        public bool IsDay => DayClock.IsDay(_w._dayFrac);
        public bool PremiumActive => World.PremiumActive(Net.I.PremiumAccountStatus, Net.I.PremiumHours);
        public bool PcRoom => PremiumActive && Net.I.PremiumAccountStatus == PremiumPcRoomStatus;
        public int PremiumType => Net.I.PremiumType;
        public int PremiumHours => Net.I.PremiumHours;
        public bool ClanPremiumActive => _w._clanPremiumInClan && Net.I.ClanPremiumActive;
        public int UnreadMail => Net.I.MailUnread;
        public int AttendanceClaimable => _w.ClaimableAttendanceCount();
        public int AchievementsClaimable => _w._achEntries.Count(e => e.Claimable);
        public bool LotteryActive => _w._lotteryState?.Active == true;

        public void ToggleMail() => _w.ToggleMail();
        public void OpenAttendance() => _w.OpenAttendance();
        public void ToggleAchievements() => _w.ToggleAchievements();
        public void OpenPowerUpStore() => _w.OpenPowerUpStore();
        public void ToggleLottery() => _w.ToggleLottery();
    }

    private sealed class PluginPartyBridge : IGameParty
    {
        private readonly World _w;
        public readonly PluginHooks Hooks;

        public PluginPartyBridge(World w)
        {
            _w = w;
            Hooks = new PluginHooks(w, GameFeed.Party);
            var net = Net.I;
            Hooks.On<PartyMember>(h => net.PartyMemberEvent += h, h => net.PartyMemberEvent -= h);
            Hooks.On<int, string>(h => net.PartyInviteEvent += h, h => net.PartyInviteEvent -= h);
            Hooks.On<int, string>(h => net.PartyRemovedEvent += h, h => net.PartyRemovedEvent -= h);
            Hooks.On(h => net.PartyDisbandEvent += h, h => net.PartyDisbandEvent -= h);
            Hooks.On<int, int, int, int, int>(h => net.PartyMemberStatsEvent += h, h => net.PartyMemberStatsEvent -= h);
            Hooks.On<int, int>(h => net.PartyMemberLevelEvent += h, h => net.PartyMemberLevelEvent -= h);
            Hooks.On<int, int>(h => net.PartyMemberClassEvent += h, h => net.PartyMemberClassEvent -= h);
            Hooks.On<int, byte, bool>(h => net.PartyMemberStatusEvent += h, h => net.PartyMemberStatusEvent -= h);
            Hooks.On<int, int, int>(h => net.SelfHpEvent += h, h => net.SelfHpEvent -= h);
            Hooks.On<int, int>(h => net.SelfMpEvent += h, h => net.SelfMpEvent -= h);
            var ask = w._inviteAskDialog;
            Hooks.On(h => ask.Changed += h, h => ask.Changed -= h);
        }

        event Action? IGameParty.Changed { add { } remove { } }

        public bool InParty => _w.InParty;
        public bool IsLeader => _w.AmLeader;
        public int MaxMembers => PartyMaxMembers;
        public string PendingInviter => _w._invitePending ? _w._geniePendingInviterName : "";

        public IReadOnlyList<GamePartyMember> Members
        {
            get
            {
                var members = PartyMembers;
                var list = new List<GamePartyMember>(members.Count);
                for (int i = 0; i < members.Count; i++)
                {
                    var m = members[i];
                    var (hp, maxHp, mp, maxMp, level, cls) = _w.PartyMemberStats(m);
                    var statuses = Net.I.PartyStatusOf(m.CharId)?.Select(t => (GamePartyStatus)t).ToArray()
                                   ?? Array.Empty<GamePartyStatus>();
                    list.Add(new GamePartyMember(m.CharId, m.Name, level, cls, ClassName(cls), hp, maxHp, mp, maxMp,
                        i == 0, m.CharId == _w._myId, statuses));
                }
                return list;
            }
        }

        public void Invite(string name) => _w.InviteToParty(name.Trim());

        public void Kick(int charId) => _w.KickPartyMember(charId);

        public void Promote(int charId) => _w.PromotePartyMember(charId);

        public void Leave() => _w.LeaveParty();

        public void Disband() => _w.DisbandParty();

        public void AnswerInvite(bool accept)
        {
            if (!_w._invitePending) return;
            _w.AnswerInvite(accept);
            _w._inviteAskDialog.Hide();
        }
    }

    private sealed class PluginTradeBridge : IGameTrade
    {
        private readonly World _w;
        public readonly PluginHooks Hooks;

        public PluginTradeBridge(World w)
        {
            _w = w;
            Hooks = new PluginHooks(w, GameFeed.Trade);
            var net = Net.I;
            Hooks.On<int>(h => net.ExchangeRequestEvent += h, h => net.ExchangeRequestEvent -= h);
            Hooks.On<bool>(h => net.ExchangeAgreeEvent += h, h => net.ExchangeAgreeEvent -= h);
            Hooks.On<bool>(h => net.ExchangeAddResultEvent += h, h => net.ExchangeAddResultEvent -= h);
            Hooks.On<int, int, short>(h => net.ExchangeOtherAddEvent += h, h => net.ExchangeOtherAddEvent -= h);
            Hooks.On(h => net.ExchangeOtherDecideEvent += h, h => net.ExchangeOtherDecideEvent -= h);
            Hooks.On<bool, int, List<(byte DstPos, ItemSlot Slot)>>(
                h => net.ExchangeDoneEvent += h, h => net.ExchangeDoneEvent -= h);
            Hooks.On(h => net.ExchangeCancelEvent += h, h => net.ExchangeCancelEvent -= h);
            Hooks.Visibility(w._exPanel);
            Hooks.Visibility(w._exWaitLayer);
            var ask = w._exAskDialog;
            Hooks.On(h => ask.Changed += h, h => ask.Changed -= h);
            if (w._pluginTradeWait is { } wait) Hooks.On(h => wait.Changed += h, h => wait.Changed -= h);
        }

        event Action? IGameTrade.Changed { add { } remove { } }

        public GameTradeState State =>
            _w._exShown ? GameTradeState.Open
            : _w._exWaiting ? GameTradeState.Requesting
            : _w._exRequestPending ? GameTradeState.Incoming
            : GameTradeState.None;

        public int PartnerId => State == GameTradeState.None ? IGameTrade.NoPartner : _w._exPartnerId;
        public string PartnerName => State == GameTradeState.None ? "" : _w._exPartnerName;
        public IReadOnlyList<GameTradeItem> MyItems => Items(_w._exMyOffer);
        public IReadOnlyList<GameTradeItem> TheirItems => Items(_w._exTheirOffer);
        public int MyGold => _w._exMyGoldOffer;
        public int TheirGold => _w._exTheirGoldOffer;
        public int MaxItems => ExchangeOfferMax;
        public bool Confirmed => _w._exConfirmedByMe;
        public bool PartnerConfirmed => _w._exPartnerDecided;
        public bool Busy => _w._exAddInFlight;
        public string StatusText => _w._exStatus.Text;

        private static IReadOnlyList<GameTradeItem> Items(List<ExOfferItem> offer) =>
            offer.Select(o => new GameTradeItem(o.ItemId, ItemData.DisplayName(o.ItemId), o.Count, o.Dura,
                ItemData.Icon(o.ItemId))).ToArray();

        public void Request(int charId)
        {
            if (_w._selfDead || charId == _w._myId || !_w._ents.TryGetValue(charId, out var e) || e.IsNpc || e.Dead) return;
            _w.BeginTradeRequest(charId, e.Name);
            _w.PluginNotify(GameFeed.Trade);
        }

        public void Answer(bool accept)
        {
            if (!_w._exRequestPending) return;
            _w.AnswerExchangeRequest(accept);
            _w._exAskDialog.Hide();
            _w.PluginNotify(GameFeed.Trade);
        }

        public void OfferItem(int slot, int count)
        {
            if (_w._exShown && _w.ExchangeOfferAllowed(slot)) _w.OfferSlotAmount(slot, count);
            _w.PluginNotify(GameFeed.Trade);
        }

        public void OfferGold(int amount)
        {
            if (_w._exShown) _w.OfferGold(amount);
            _w.PluginNotify(GameFeed.Trade);
        }

        public void Confirm()
        {
            _w.OnExchangeConfirm();
            _w.PluginNotify(GameFeed.Trade);
        }

        public void Cancel()
        {
            if (_w._exShown) _w.AbortExchange(local: true);
            else if (_w._exWaiting) _w.CancelExchangeRequest();
            else if (_w._exRequestPending)
            {
                _w.AnswerExchangeRequest(false);
                _w._exAskDialog.Hide();
            }
            _w.PluginNotify(GameFeed.Trade);
        }
    }
}
