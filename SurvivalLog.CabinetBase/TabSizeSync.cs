using System;
using System.Collections.Generic;
using GameCore.HotUpdate;
using GameCore.HotUpdate.ReduxUI;
using SurvivalLog.ModShared;

namespace SurvivalLog.CabinetBase;

/// <summary>
/// 页签过滤/注入后同步各面板最大格尺寸（CartMaxCols/CartMaxRows、BagMaxCols/BagMaxRows），
/// 避免被过滤掉的大柜子把 createGridSizeLock 留白永久撑大，或新增大柜子后未更新上限。
/// 与官方 BuildCartTabs / ApplyBagsOnOpen 一致：材料架页签（IsRack / BagId 110009）不计入网格上限。
/// </summary>
internal static class TabSizeSync
{
    internal static (int MaxCols, int MaxRows) ComputeMax(
        int curCols, int curRows, bool curIsRack,
        IEnumerable<(long OwnerId, bool IsRack)> tabs,
        Func<long, (int Cols, int Rows)> sizeOf)
    {
        int maxC = !curIsRack && curCols > 0 ? curCols : 0;
        int maxR = !curIsRack && curRows > 0 ? curRows : 0;
        if (tabs != null && sizeOf != null)
        {
            foreach (var t in tabs)
            {
                if (t.OwnerId == 0 || t.IsRack) continue;
                var (c, r) = sizeOf(t.OwnerId);
                if (c > maxC) maxC = c;
                if (r > maxR) maxR = r;
            }
        }
        return (maxC, maxR);
    }

    internal static bool IsRackOwner(long ownerId)
    {
        if (ownerId == 0) return false;
        if (CabinetCatalog.FindContainer(ownerId)?.IsMaterialRack == true) return true;
        try
        {
            var bagCache = CabinetCatalog.ItemState()?.BagCache;
            if (bagCache != null && bagCache.TryGetValue(ownerId, out int bagId))
                return bagId == CabinetCatalog.RackBagId;
        }
        catch { }
        return false;
    }

    internal static bool SyncTabs<T>(
        R3.ReactiveProperty<int> maxColsProp, R3.ReactiveProperty<int> maxRowsProp,
        int curCols, int curRows, bool curIsRack,
        ObservableCollections.ObservableList<T> tabs,
        Func<T, long> ownerOf, Func<T, bool> isRackOf = null,
        params long[] extraOwners)
    {
        if (maxColsProp == null || maxRowsProp == null) return false;
        try
        {
            var bagCache = CabinetCatalog.ItemState()?.BagCache;
            var bags = BagTable.BagDict(BagTable.Cm());
            var list = new List<(long OwnerId, bool IsRack)>();
            if (extraOwners != null)
            {
                for (int i = 0; i < extraOwners.Length; i++)
                    if (extraOwners[i] != 0) list.Add((extraOwners[i], false));
            }
            if (tabs != null && ownerOf != null)
            {
                for (int i = 0; i < tabs.Count; i++)
                {
                    long owner = 0; bool rack = false;
                    try
                    {
                        var item = tabs[i];
                        if (item == null) continue;
                        owner = ownerOf(item);
                        rack = isRackOf != null && isRackOf(item);
                    }
                    catch { continue; }
                    if (owner != 0) list.Add((owner, rack));
                }
            }
            var (maxC, maxR) = ComputeMax(curCols, curRows, curIsRack, list,
                id => TryGetGridSize(id, bagCache, bags));
            return WriteMax(maxColsProp, maxRowsProp, maxC, maxR);
        }
        catch { return false; }
    }

    internal static bool SyncTrade(State_Web_TradeUI st)
    {
        if (st == null || st.BagMaxCols == null || st.BagMaxRows == null) return false;
        try
        {
            bool curRack = false; try { curRack = st.BagIsRack?.Value ?? false; } catch { }
            int curC = 0, curR = 0;
            try { curC = st.BagCols?.Value ?? 0; curR = st.BagRows?.Value ?? 0; } catch { }
            int maxC = !curRack && curC > 0 ? curC : 0;
            int maxR = !curRack && curR > 0 ? curR : 0;
            var tabs = st.BagTabs;
            if (tabs != null)
            {
                var bagCache = CabinetCatalog.ItemState()?.BagCache;
                var bags = BagTable.BagDict(BagTable.Cm());
                for (int i = 0; i < tabs.Count; i++)
                {
                    var e = tabs[i];
                    if (e == null) continue;
                    bool rack = false; long owner = 0; int c = 0, r = 0;
                    try { rack = e.rack; owner = e.owner; c = e.cols; r = e.rows; } catch { continue; }
                    if (rack) continue;
                    if ((c <= 0 || r <= 0) && owner != 0) (c, r) = TryGetGridSize(owner, bagCache, bags);
                    if (c > maxC) maxC = c;
                    if (r > maxR) maxR = r;
                }
            }
            return WriteMax(st.BagMaxCols, st.BagMaxRows, maxC, maxR);
        }
        catch { return false; }
    }

    private static (int Cols, int Rows) TryGetGridSize(
        long ownerId,
        Il2CppSystem.Collections.Generic.Dictionary<long, int> bagCache,
        Il2CppSystem.Collections.Generic.Dictionary<int, Config_Bag> bags)
    {
        if (ownerId == 0 || bagCache == null || bags == null) return (0, 0);
        if (CabinetCatalog.FindContainer(ownerId)?.IsMaterialRack == true) return (0, 0);
        try
        {
            if (!bagCache.TryGetValue(ownerId, out int bagId) || bagId <= 0 || bagId == CabinetCatalog.RackBagId)
                return (0, 0);
            if (!bags.TryGetValue(bagId, out var bag) || bag?.Size == null || bag.Size.Count < 2)
                return (0, 0);
            return (bag.Size[0], bag.Size[1]);
        }
        catch { return (0, 0); }
    }

    private static bool WriteMax(R3.ReactiveProperty<int> maxColsProp, R3.ReactiveProperty<int> maxRowsProp, int maxC, int maxR)
    {
        if (maxC <= 0 || maxR <= 0) return false;
        bool changed = false;
        try
        {
            if (maxColsProp.Value != maxC) { maxColsProp.Value = maxC; changed = true; }
            if (maxRowsProp.Value != maxR) { maxRowsProp.Value = maxR; changed = true; }
        }
        catch { }
        return changed;
    }
}
