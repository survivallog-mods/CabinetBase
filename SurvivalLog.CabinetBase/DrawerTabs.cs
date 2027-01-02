using System;
using System.Collections.Generic;
using GameCore.HotUpdate;
using GameCore.HotUpdate.ReduxUI;
using Il2CppInterop.Runtime;

namespace SurvivalLog.CabinetBase;

/// <summary>工作台抽屉页签注入（无人机交易 / 粉碎机 / 调度机队三页统一走 TabGate.DrawerVisibleFor）。</summary>
internal static class DrawerTabs
{
    private const string DrawerName = "工作台抽屉";
    private static readonly Il2CppSystem.Type TradeType = Il2CppType.From(typeof(WebUI_TradeUI));
    private static readonly Il2CppSystem.Type ShredderType = Il2CppType.From(typeof(WebUI_Shredder));
    private static readonly Il2CppSystem.Type DroneHubType = Il2CppType.From(typeof(WebUI_DroneHub));

    private sealed class FlipWin { public bool WasActive; public int Frames; }
    private static readonly Dictionary<string, FlipWin> FlipWins = new();
    private static readonly HashSet<string> Warned = new();
    private static int _tier;
    private static int _coldSyncAttempts;

    internal static void ResetWorldCache()
    {
        _tier = 0;
        _coldSyncAttempts = 0;
    }

    internal static void FastPoll()
    {
        if (!CabinetBasePlugin.IsActive) return;
        try
        {
            var rus = CabinetCatalog.ReduxUi();
            if (rus == null) return;
            FastOne(rus, TradeType, "trade", r => TryInject(r, "trade", EnsureTrade));
            FastOne(rus, ShredderType, "shredder", r => TryInject(r, "shredder", EnsureShredder));
            FastOne(rus, DroneHubType, "dronehub", r => TryInject(r, "dronehub", EnsureDroneHub));
        }
        catch (Exception e) { WarnOnce("fastpoll", "抽屉页签瞬帧注入异常: " + e.Message); }
    }

    internal static void PollImmediate(string pageKey)
    {
        if (!CabinetBasePlugin.IsActive) return;
        try
        {
            var rus = CabinetCatalog.ReduxUi();
            if (rus == null) return;
            if (string.Equals(pageKey, "trade", StringComparison.OrdinalIgnoreCase) && SafeActive(rus, TradeType))
                TryInject(rus, "trade", EnsureTrade);
            else if (string.Equals(pageKey, "dronehub", StringComparison.OrdinalIgnoreCase) && SafeActive(rus, DroneHubType))
                TryInject(rus, "dronehub", EnsureDroneHub);
        }
        catch { }
    }

    internal static void PollAll()
    {
        if (!CabinetBasePlugin.IsActive) return;
        try
        {
            var rus = CabinetCatalog.ReduxUi();
            if (rus == null) return;
            bool tr = SafeActive(rus, TradeType), sh = SafeActive(rus, ShredderType), dh = SafeActive(rus, DroneHubType);
            if (!tr && !sh && !dh) return;
            long owner = FindDrawerOwner();
            if (owner == 0) return;
            if (tr && TabGate.DrawerVisibleFor("trade")) EnsureTrade(rus, owner);
            if (sh && TabGate.DrawerVisibleFor("shredder")) EnsureShredder(rus, owner);
            if (dh && TabGate.DrawerVisibleFor("dronehub")) EnsureDroneHub(rus, owner);
        }
        catch (Exception e) { WarnOnce("poll", "抽屉页签轮询异常: " + e.Message); }
    }

    private static void FastOne(ReduxUISystem rus, Il2CppSystem.Type t, string key, Action<ReduxUISystem> act)
    {
        if (!FlipWins.TryGetValue(key, out var f)) FlipWins[key] = f = new FlipWin();
        if (!SafeActive(rus, t)) { f.WasActive = false; f.Frames = 0; return; }
        if (!f.WasActive) { f.WasActive = true; f.Frames = 20; }
        if (f.Frames > 0) { f.Frames--; act(rus); }
    }

    private static void TryInject(ReduxUISystem rus, string pageKey, Action<ReduxUISystem, long> inject)
    {
        if (!TabGate.DrawerVisibleFor(pageKey)) return;
        long owner = FindDrawerOwner();
        if (owner != 0) inject(rus, owner);
    }

    private static long FindDrawerOwner()
    {
        try
        {
            long owner = 0;
            try { owner = WorkbenchDrawerConfig.DrawerOwnerId; } catch { }
            if (owner == 0) return 0;

            var bagCache = CabinetCatalog.ItemState()?.BagCache;
            if (bagCache == null) return 0;
            int v = 0;
            bool has = false;
            try { has = bagCache.TryGetValue(owner, out v); } catch { }
            if (!has && _coldSyncAttempts < 3)
            {
                _coldSyncAttempts++;
                try { CabinetCatalog.ItemMgr()?.SyncWorkbenchDrawerToRedux(); } catch { }
                try { has = bagCache.TryGetValue(owner, out v); } catch { }
            }
            if (!has || Array.IndexOf(CabinetCatalog.DrawerBagIds, v) < 0) return 0;
            _tier = v;
            return owner;
        }
        catch { return 0; }
    }

    private static (int cols, int rows) DrawerSize()
    {
        try
        {
            var bags = SurvivalLog.ModShared.BagTable.BagDict(SurvivalLog.ModShared.BagTable.Cm());
            if (bags != null && bags.TryGetValue(_tier, out var b) && b?.Size != null && b.Size.Count >= 2)
                return (b.Size[0], b.Size[1]);
        }
        catch { }
        return (8, 7);
    }

    private static void EnsureTrade(ReduxUISystem rus, long owner)
    {
        try
        {
            var st = rus.GetStateByUI(TradeType)?.TryCast<State_Web_TradeUI>();
            var tabs = st?.BagTabs;
            if (tabs == null || tabs.Count == 0) return;
            for (int i = 0; i < tabs.Count; i++)
                try { if (tabs[i] != null && tabs[i].owner == owner) return; } catch { }
            var (cols, rows) = DrawerSize();
            tabs.Add(new State_Web_TradeUI.BagTabEntry
            {
                owner = owner, name = DrawerName, fridge = false, player = false,
                cols = cols, rows = rows, rack = false, rackCfg = 0, pin = false,
            });
            TabSizeSync.SyncTrade(st);
            TabInjector.Repush(rus, TradeType);
        }
        catch (Exception e) { WarnOnce("trade", "交易页抽屉注入异常: " + e.Message); }
    }

    private static void EnsureShredder(ReduxUISystem rus, long owner)
    {
        try
        {
            var st = rus.GetStateByUI(ShredderType)?.TryCast<State_Web_Shredder>();
            var tabs = st?.CartTabs;
            if (tabs == null || tabs.Count == 0) return;
            for (int i = 0; i < tabs.Count; i++)
                try { if (tabs[i] != null && (tabs[i].OwnerId?.Value ?? 0) == owner) return; } catch { }
            tabs.Add(new Data_Web_Shredder_Tab
            {
                Index = tabs.Count,
                OwnerId = new R3.ReactiveProperty<long>(owner),
                Name = new R3.ReactiveProperty<string>(DrawerName),
                IsNew = new R3.ReactiveProperty<bool>(false),
                IsRack = new R3.ReactiveProperty<bool>(false),
                FurnitureConfigId = 0,
            });
            TabSizeSync.SyncTabs(st.CartMaxCols, st.CartMaxRows,
                st.CartCols?.Value ?? 0, st.CartRows?.Value ?? 0, st.CartIsRack?.Value ?? false,
                tabs, t => t?.OwnerId?.Value ?? 0, t => t?.IsRack?.Value ?? false);
            TabInjector.Repush(rus, ShredderType);
        }
        catch (Exception e) { WarnOnce("shredder", "粉碎机抽屉注入异常: " + e.Message); }
    }

    private static void EnsureDroneHub(ReduxUISystem rus, long owner)
    {
        try
        {
            var st = rus.GetStateByUI(DroneHubType)?.TryCast<State_Web_DroneHub>();
            var tabs = st?.BagTabs;
            if (tabs == null || tabs.Count == 0) return;
            for (int i = 0; i < tabs.Count; i++)
                try { if (tabs[i] != null && (tabs[i].OwnerId?.Value ?? 0) == owner) return; } catch { }
            tabs.Add(new Data_Web_DroneHub_BagTab
            {
                Index = tabs.Count,
                OwnerId = new R3.ReactiveProperty<long>(owner),
                Name = new R3.ReactiveProperty<string>(DrawerName),
                Locked = new R3.ReactiveProperty<bool>(false),
            });
            TabSizeSync.SyncTabs(st.BagMaxCols, st.BagMaxRows,
                st.BagCols?.Value ?? 0, st.BagRows?.Value ?? 0, st.BagIsRack?.Value ?? false,
                tabs, t => t?.OwnerId?.Value ?? 0);
            TabInjector.Repush(rus, DroneHubType);
        }
        catch (Exception e) { WarnOnce("dronehub", "调度机队抽屉注入异常: " + e.Message); }
    }

    private static bool SafeActive(ReduxUISystem rus, Il2CppSystem.Type t)
    {
        try { return rus.IsUIActive(t); } catch { return false; }
    }

    private static void WarnOnce(string key, string msg)
    {
        if (Warned.Add(key)) CabinetBasePlugin.Log?.LogWarning("[CabinetBase.DrawerTabs] " + msg);
    }
}
