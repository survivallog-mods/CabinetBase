using System;
using System.Collections.Generic;
using HarmonyLib;

namespace SurvivalLog.CabinetBase;

/// <summary>
/// 批量搬运通知合并：搬运/丢弃/批量拾取期间静默 LogicAdapter 逐件通知（3002/3005/3031/3027/21015），
/// 批末一次性走官方 SyncBothBags + PushGroundDock 整包同步。
/// </summary>
internal static class MoveNotifyCoalescer
{
    private static bool _installed;
    private static int _depth;
    private static bool Active => _depth > 0 && CabinetBasePlugin.IsActive;
    private static readonly Dictionary<long, HashSet<long>> _pairs = new();
    private static long _pickToOwner;
    private static long _swallowAdd, _swallowDel, _swallowSync, _swallowRefresh, _swallowDock;
    private static System.Diagnostics.Stopwatch _windowSw;
    private static long _windows, _lastLogMs;

    internal static void Install()
    {
        if (_installed) return;
        try
        {
            if (CabinetBasePlugin.EnableMoveCoalescer != null && !CabinetBasePlugin.EnableMoveCoalescer.Value)
            {
                CabinetBasePlugin.Log?.LogInfo("[CabinetBase.搬运合并] cfg 关闭，未装");
                return;
            }

            var h = new Harmony("com.local.survivallog.cabinetbase.movecoalesce");
            var la = typeof(GameCore.HotUpdate.ReduxUI.LogicAdapter);
            var im = typeof(GameCore.HotUpdate.Battle.Logic.ItemManager);
            var dim = typeof(GameCore.HotUpdate.Battle.Logic.DropItemManager);
            int patched = 0;

            patched += Patch0(h, la, "AddOrNotifyItem", nameof(SwallowAdd));
            patched += Patch0(h, la, "DelItem", nameof(SwallowDel));
            patched += Patch0(h, la, "OnSyncBagItems", nameof(SwallowSync));
            patched += Patch0(h, la, "OnRefreshAllBagViews", nameof(SwallowRefresh));
            patched += Patch0(h, la, "OnGroundDockSync", nameof(SwallowDock));

            foreach (var name in new[]
                     {
                         "TryQuickMoveItems", "TryMoveBagAll", "OnMoveBag",
                         "OnMoveBagByCategory", "OnMoveBagByTag", "OnQuickMoveItems", "OnQuickMoveItemsWithFallback",
                     })
                patched += PatchWindow(h, im, name, nameof(EnterPrefix));

            foreach (var name in new[] { "OnRequestPickAll", "OnGroundDockPick" })
                patched += PatchWindow(h, dim, name, nameof(EnterPrefixNp));

            patched += PatchWindow(h, dim, "OnGroundDockPickTo", nameof(EnterPrefixPickTo));
            patched += PatchWindow(h, dim, "DropAllFromBag", nameof(EnterPrefixOwner));

            foreach (var m in AccessTools.GetDeclaredMethods(dim))
                if (m != null && m.Name == "DropItemFromBag" && !m.IsGenericMethod)
                    patched += PatchWindowMethod(h, m, nameof(EnterPrefixItem));

            if (patched < 4)
            {
                CabinetBasePlugin.Log?.LogWarning("[CabinetBase.搬运合并] 关键方法缺失过多，未装: patched=" + patched);
                return;
            }
            _installed = true;
            CabinetBasePlugin.Log?.LogInfo("[CabinetBase.搬运合并] 已挂（patched=" + patched + "）");
        }
        catch (Exception e)
        {
            CabinetBasePlugin.Log?.LogWarning("[CabinetBase.搬运合并] 安装失败: " + e.Message);
        }
    }

    private static int Patch0(Harmony h, Type type, string method, string prefixName)
    {
        try
        {
            var m = AccessTools.Method(type, method);
            if (m == null) return 0;
            h.Patch(m, prefix: new HarmonyMethod(typeof(MoveNotifyCoalescer), prefixName));
            return 1;
        }
        catch (Exception e)
        {
            CabinetBasePlugin.Log?.LogWarning("[CabinetBase.搬运合并] " + method + " 未挂上: " + e.Message);
            return 0;
        }
    }

    private static int PatchWindow(Harmony h, Type type, string method, string prefixName)
    {
        try
        {
            var m = AccessTools.Method(type, method);
            return m == null ? 0 : PatchWindowMethod(h, m, prefixName);
        }
        catch (Exception e)
        {
            CabinetBasePlugin.Log?.LogWarning("[CabinetBase.搬运合并] " + method + " 未挂上: " + e.Message);
            return 0;
        }
    }

    private static int PatchWindowMethod(Harmony h, System.Reflection.MethodBase m, string prefixName)
    {
        try
        {
            h.Patch(m,
                prefix: new HarmonyMethod(typeof(MoveNotifyCoalescer), prefixName),
                finalizer: new HarmonyMethod(typeof(MoveNotifyCoalescer), nameof(ExitFinalizer)));
            return 1;
        }
        catch (Exception e)
        {
            CabinetBasePlugin.Log?.LogWarning("[CabinetBase.搬运合并] " + m.Name + " 未挂上: " + e.Message);
            return 0;
        }
    }

    private static bool SwallowAdd() { if (!Active) return true; _swallowAdd++; return false; }
    private static bool SwallowDel() { if (!Active) return true; _swallowDel++; return false; }
    private static bool SwallowSync(long fromOwnerId, long toOwnerId)
    {
        if (!Active) return true;
        _swallowSync++;
        NotePair(fromOwnerId, toOwnerId);
        return false;
    }
    private static bool SwallowRefresh() { if (!Active) return true; _swallowRefresh++; return false; }
    private static bool SwallowDock() { if (!Active) return true; _swallowDock++; return false; }

    private static void NotePair(long from, long to)
    {
        if (from <= 0 || to <= 0) return;
        if (!_pairs.TryGetValue(from, out var set)) _pairs[from] = set = new HashSet<long>();
        set.Add(to);
    }

    private static void EnterPrefix(long fromOwnerId, long toOwnerId) { EnterWindow(); NotePair(fromOwnerId, toOwnerId); }
    private static void EnterPrefixNp() => EnterWindow();
    private static void EnterPrefixPickTo(long toOwnerId) { EnterWindow(); if (toOwnerId > 0) _pickToOwner = toOwnerId; }
    private static void EnterPrefixOwner(long ownerId) { EnterWindow(); NotePair(ownerId, ownerId); }
    private static void EnterPrefixItem(long itemId)
    {
        EnterWindow();
        try
        {
            var d = CabinetCatalog.ItemMgr()?.GetItemData(itemId);
            if (d != null && d.OwnerId > 0) NotePair(d.OwnerId, d.OwnerId);
        }
        catch { }
    }

    internal static void ManualEnter(long bagOwner)
    {
        if (!_installed || !CabinetBasePlugin.IsActive) return;
        EnterWindow();
        NotePair(bagOwner, bagOwner);
    }

    internal static void ManualExit()
    {
        if (!_installed) return;
        Exit();
    }

    private static void EnterWindow()
    {
        if (_depth == 0)
        {
            _swallowAdd = _swallowDel = _swallowSync = _swallowRefresh = _swallowDock = 0;
            _pickToOwner = 0;
            _windowSw = System.Diagnostics.Stopwatch.StartNew();
        }
        _depth++;
    }

    private static void ExitFinalizer(Exception __exception)
    {
        try { Exit(); }
        catch (Exception e) { CabinetBasePlugin.Log?.LogWarning("[CabinetBase.搬运合并] 出窗异常: " + e.Message); }
    }

    private static void Exit()
    {
        if (_depth <= 0) return;
        if (--_depth > 0) return;

        var im = CabinetCatalog.ItemMgr();
        int flushed = 0;
        bool swallowedAny = _swallowAdd > 0 || _swallowDel > 0 || _swallowSync > 0 || _swallowRefresh > 0;
        if (im != null && _pairs.Count > 0)
        {
            foreach (var kv in _pairs)
                foreach (var to in kv.Value)
                {
                    try { im.SyncBothBags(kv.Key, to); flushed++; }
                    catch (Exception e) { CabinetBasePlugin.Log?.LogWarning($"[CabinetBase.搬运合并] 补发失败 {kv.Key}->{to}: {e.Message}"); }
                }
        }
        if (flushed == 0 && swallowedAny)
        {
            try
            {
                long bag = _pickToOwner > 0 ? _pickToOwner : CabinetCatalog.ResolveBagOwner();
                if (bag > 0 && im != null) { im.SyncBothBags(bag, bag); flushed = -1; }
            }
            catch (Exception e) { CabinetBasePlugin.Log?.LogWarning("[CabinetBase.搬运合并] 空对兜底失败: " + e.Message); }
        }
        if (_swallowDock > 0)
        {
            try { CabinetCatalog.World()?._DropItemManager?.PushGroundDock(); }
            catch (Exception e) { CabinetBasePlugin.Log?.LogWarning("[CabinetBase.搬运合并] 脚边同步补发失败: " + e.Message); }
        }
        _pairs.Clear();
        _windows++;
        _windowSw?.Stop();

        long nowMs = Environment.TickCount64;
        if (_windows == 1 || nowMs - _lastLogMs > 60000)
        {
            _lastLogMs = nowMs;
            CabinetBasePlugin.Log?.LogInfo(
                $"[CabinetBase.搬运合并] 窗 {_windowSw?.ElapsedMilliseconds ?? 0}ms：拦 3002×{_swallowAdd} 3005×{_swallowDel} 3031×{_swallowSync} 3027×{_swallowRefresh} 21015×{_swallowDock}，同步 {(flushed < 0 ? "整刷兜底" : flushed + " 对")}");
        }
    }
}
