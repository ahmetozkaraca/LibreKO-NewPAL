using System;
using System.Collections.Generic;
using System.Linq;
using LibreKO.Plugins;

namespace LibreKO;

public partial class World
{
    private sealed class PluginShopBridge : IGameShop
    {
        private readonly World _w;
        public readonly PluginHooks Hooks;

        public PluginShopBridge(World w)
        {
            _w = w;
            Hooks = new PluginHooks(w, GameFeed.Shop);
            var net = Net.I;
            Hooks.On<int>(h => net.TradeNpcEvent += h, h => net.TradeNpcEvent -= h);
            Hooks.On<bool, int, int, int>(h => net.ItemTradeResultEvent += h, h => net.ItemTradeResultEvent -= h);
            Hooks.On(h => net.ItemTradeMovedEvent += h, h => net.ItemTradeMovedEvent -= h);
            Hooks.On<int>(h => net.GoldChangeEvent += h, h => net.GoldChangeEvent -= h);
            Hooks.On<int, int>(h => net.LoyaltyChangeEvent += h, h => net.LoyaltyChangeEvent -= h);
            Hooks.On<bool, int>(h => net.ItemRepairResultEvent += h, h => net.ItemRepairResultEvent -= h);
            Hooks.On<int, ItemSlot>(h => net.InventorySlotEvent += h, h => net.InventorySlotEvent -= h);
            Hooks.On<ItemSlot[]>(h => net.InventoryGridRefreshEvent += h, h => net.InventoryGridRefreshEvent -= h);
            Hooks.Visibility(w._vendorPanel);
            Hooks.Visibility(w._repairPanel);
            Action<string, bool> status = (text, bad) => PluginHost.Game.RaiseStatus(GameFeed.Shop, text, bad);
            Hooks.Track(() => w._vendorFooter.StatusShown += status, () => w._vendorFooter.StatusShown -= status);
            Hooks.Track(() => w._repairFooter.StatusShown += status, () => w._repairFooter.StatusShown -= status);
        }

        event Action? IGameShop.Changed { add { } remove { } }
        event Action<string, bool>? IGameShop.Status { add { } remove { } }

        public bool Open => _w._vendorShown;
        public int SellingGroup => _w._vendorGroup;
        public string MerchantName => _w._vendorNpcName;
        public GameShopCurrency Currency => _w.LoyaltyShop ? GameShopCurrency.NationalPoints : GameShopCurrency.Gold;
        public long Wallet => _w.VendorWallet;
        public bool BuysBack => !_w.LoyaltyShop;
        public int PageSize => ShopCatalogue.PageSize;
        public int PageCount => _w._vendorCatalogue.Pages.Count;
        public bool Busy => _w._tradeInFlight;

        public IReadOnlyList<GameShopItem> Page(int page)
        {
            var pages = _w._vendorCatalogue.Pages;
            if (page < 0 || page >= pages.Count) return Array.Empty<GameShopItem>();
            return _w._vendorCatalogue.Page(pages[page]).Select(ShopItem).ToArray();
        }

        public IReadOnlyList<GameShopItem> Search(string query) =>
            _w._vendorCatalogue.Search(query).Select(ShopItem).ToArray();

        private static GameShopItem ShopItem(int itemId, int cell) =>
            ItemData.Get(itemId) is { } def
                ? new GameShopItem(cell, itemId, ItemData.DisplayName(itemId), ItemData.Icon(itemId),
                    ItemData.BuyPrice(itemId), def.Weight, def.Countable != 0)
                : new GameShopItem(cell, 0, "", null, 0, 0, false);

        public int SellPrice(int slot) =>
            BuysBack && _w.InMainBag(slot) && !_w.Inv[slot].IsEmpty ? VendorSellUnit(_w.Inv[slot].ItemId) : 0;

        public void Buy(int itemId, int count)
        {
            if (_w._vendorShown && _w._vendorEntries.TryGetValue(itemId, out var entry))
                _w.BuyAmount(entry, count, GameItem.NoSlot);
            _w.PluginNotify(GameFeed.Shop);
        }

        public void Sell(int slot, int count)
        {
            if (_w._vendorShown && _w.SellAllowed(slot)) _w.SellSlot(slot, count);
            _w.PluginNotify(GameFeed.Shop);
        }

        public void Close() => _w.CloseVendor();

        public bool RepairOpen => _w._repairShown;
        public bool RepairBusy => _w._repairInFlight;

        public IReadOnlyList<GameRepairItem> Repairable =>
            _w.RepairableSlots()
                .Select(abs => new GameRepairItem(abs, _w.PluginBagItem(abs), _w.RepairMax(abs), _w.RepairCostAt(abs)))
                .ToArray();

        public void Repair(int slot)
        {
            if (_w._repairShown) _w.RepairOne(slot);
            _w.PluginNotify(GameFeed.Shop);
        }

        public void RepairAll()
        {
            if (_w._repairShown) _w.RepairAll();
            _w.PluginNotify(GameFeed.Shop);
        }

        public void CloseRepair() => _w.CloseRepair();
    }

    private sealed class PluginWarehouseBridge : IGameWarehouse
    {
        private readonly World _w;
        public readonly PluginHooks Hooks;

        public PluginWarehouseBridge(World w)
        {
            _w = w;
            Hooks = new PluginHooks(w, GameFeed.Warehouse);
            var net = Net.I;
            Hooks.On<int, ItemSlot[]>(h => net.WarehouseContentsEvent += h, h => net.WarehouseContentsEvent -= h);
            Hooks.On<byte, bool>(h => net.WarehouseResultEvent += h, h => net.WarehouseResultEvent -= h);
            Hooks.On<int>(h => net.GoldChangeEvent += h, h => net.GoldChangeEvent -= h);
            Hooks.Visibility(w._whPanel);
            Action<string, bool> status = (text, bad) => PluginHost.Game.RaiseStatus(GameFeed.Warehouse, text, bad);
            Hooks.Track(() => w._whStatus.Shown += status, () => w._whStatus.Shown -= status);
        }

        event Action? IGameWarehouse.Changed { add { } remove { } }
        event Action<string, bool>? IGameWarehouse.Status { add { } remove { } }

        public bool Open => _w._whShown;
        public int Slots => WhSlots;
        public int PageSize => WhPageSize;
        public int Pages => WarehouseView.UiPages;
        public int Gold => _w._whMoney;
        public bool Busy => _w._whInFlight;

        public GameItem At(int index) =>
            index < 0 || index >= WhSlots ? GameItem.Empty(index) : PluginItem(index, _w._warehouse[index]);

        public bool Storable(int slot) =>
            _w.InMainBag(slot) && !_w.Inv[slot].IsEmpty && WarehouseStorable(_w.Inv[slot].ItemId);

        public void Deposit(int slot, int count, int target)
        {
            bool targetOk = target == IGameWarehouse.AnySlot || (target >= 0 && target < WhSlots);
            if (_w._whShown && targetOk && _w.CanDeposit(slot)) _w.DepositCount(slot, count, target);
            _w.PluginNotify(GameFeed.Warehouse);
        }

        public void Withdraw(int index, int count, int target)
        {
            bool targetOk = target == IGameWarehouse.AnySlot || _w.InMainBag(target);
            if (_w._whShown && targetOk) _w.WithdrawCount(index, count, target);
            _w.PluginNotify(GameFeed.Warehouse);
        }

        public void Move(int from, int to)
        {
            if (_w._whShown) _w.MoveInsideWarehouse(from, to);
            _w.PluginNotify(GameFeed.Warehouse);
        }

        public void DepositGold(int amount)
        {
            if (_w._whShown) _w.GoldTransfer(deposit: true, amount);
            _w.PluginNotify(GameFeed.Warehouse);
        }

        public void WithdrawGold(int amount)
        {
            if (_w._whShown) _w.GoldTransfer(deposit: false, amount);
            _w.PluginNotify(GameFeed.Warehouse);
        }

        public void Close() => _w.CloseWarehouse();
    }

    private sealed class PluginUpgradeBridge : IGameUpgrade
    {
        private readonly World _w;
        public readonly PluginHooks Hooks;

        public PluginUpgradeBridge(World w)
        {
            _w = w;
            Hooks = new PluginHooks(w, GameFeed.Upgrade);
            Hooks.Visibility(w._upgradePanel);
            Action<string, bool> status = (text, bad) => PluginHost.Game.RaiseStatus(GameFeed.Upgrade, text, bad);
            Hooks.Track(() => w._anvilFooter.StatusShown += status, () => w._anvilFooter.StatusShown -= status);
        }

        event Action? IGameUpgrade.Changed { add { } remove { } }
        event Action<string, bool>? IGameUpgrade.Status { add { } remove { } }

        public bool Open => _w._upgradeShown;
        public GameAnvilBench Bench => _w._anvilBench == AnvilBench.Item ? GameAnvilBench.Item : GameAnvilBench.Accessory;

        public IReadOnlyList<GameUpgradeSocket> Sockets
        {
            get
            {
                var list = new List<GameUpgradeSocket>(_w.MaterialEnd);
                for (int i = 0; i < _w.MaterialEnd; i++)
                {
                    int slot = _w.UpgradeSocketSlot(i);
                    var item = slot >= 0 ? _w.PluginBagItem(slot) : GameItem.Empty(GameItem.NoSlot);
                    list.Add(new GameUpgradeSocket(i, slot, item, i >= _w.MaterialFirst));
                }
                return list;
            }
        }

        public GameItem Result => PluginItem(GameItem.NoSlot, _w._upgradeResultSocket.Item);
        public bool ResultIsPreview => _w._upgradeResultSocket.Look == SlotLook.Ghost;
        public bool CanStart => _w.CanSendUpgrade();
        public bool Busy => _w._upgradeSession.Awaiting;
        public string Headline => _w._anvilStrip.Title.Text;
        public string Detail => _w._anvilStrip.Sub.Text;

        public void SetBench(GameAnvilBench bench)
        {
            if (!_w._upgradeShown) return;
            _w.OnAnvilTab(bench == GameAnvilBench.Item ? (int)AnvilBench.Item : (int)AnvilBench.Accessory);
            _w._anvilTabs.Select((int)_w._anvilBench, notify: false);
        }

        public void Place(int slot)
        {
            if (_w._upgradeShown) _w.PlaceUpgradeItem(slot);
        }

        public void ClearSocket(int index)
        {
            if (_w._upgradeShown) _w.ClearUpgradeSocket(index);
        }

        public void Start()
        {
            if (_w._upgradeShown) _w.ConfirmUpgrade();
        }

        public void Close() => _w.CloseUpgrade();

        public bool OpenNearestAnvil() => _w.OpenNearestAnvil();
    }
}
