using System;
using System.Collections.Generic;
using HarmonyLib;

namespace SurvivalLog.CabinetBase;

/// <summary>
/// 事件驱动物品变化信号：Harmony void prefix（Priority.First）挂 LogicAdapter 3002/3005/3031/3027/21015，
/// 维护单调递增版本号与环形变更账本，供多消费包经 CabinetApi 按各自 sinceSeq 独立查询，互不清空。
/// </summary>
internal static class ItemChangeSignal
{
    private const int RingSize = 512;

    private static bool _installed;
    private static long _version;
    private static long _globalDirtySeq;
    private static readonly (long Seq, long OwnerId)[] Ring = new (long, long)[RingSize];
    private static readonly Dictionary<long, long> MoveCache = new();

    internal static long Version => _version;

    internal static void Install()
    {
        if (_installed) return;
        try
        {
            var h = new Harmony("com.local.survivallog.cabinetbase.itemsignal");
            var la = typeof(GameCore.HotUpdate.ReduxUI.LogicAdapter);
            int patched = 0;
            patched += Patch(h, la, "AddOrNotifyItem", nameof(PreAdd));
            patched += Patch(h, la, "DelItem", nameof(PreDel));
            patched += Patch(h, la, "OnSyncBagItems", nameof(PreSync));
            patched += Patch(h, la, "OnRefreshAllBagViews", nameof(PreRefresh));
            patched += Patch(h, la, "OnGroundDockSync", nameof(PreDock));
            _installed = patched > 0;
            CabinetBasePlugin.Log?.LogInfo($"[CabinetBase.变化信号] 已挂 {patched}/5");
        }
        catch (Exception e)
        {
            CabinetBasePlugin.Log?.LogWarning("[CabinetBase.变化信号] 安装失败: " + e.Message);
        }
    }

    internal static void ResetWorldCache()
    {
        MoveCache.Clear();
        MarkGlobalDirty();
    }

    internal static void MarkGlobalDirty()
    {
        _version++;
        _globalDirtySeq = _version;
    }

    internal static void MarkOwnerDirty(long ownerId)
    {
        if (ownerId <= 0) { MarkGlobalDirty(); return; }
        _version++;
        Ring[_version % RingSize] = (_version, ownerId);
    }

    internal static long[] GetDirtyOwners(long sinceSeq, out bool globalDirty)
    {
        long cur = _version;
        if (sinceSeq >= cur) { globalDirty = false; return Array.Empty<long>(); }
        if (_globalDirtySeq > sinceSeq || cur - sinceSeq >= RingSize)
        {
            globalDirty = true;
            return Array.Empty<long>();
        }
        globalDirty = false;
        var set = new HashSet<long>();
        for (long s = sinceSeq + 1; s <= cur; s++)
        {
            var entry = Ring[s % RingSize];
            if (entry.Seq == s && entry.OwnerId > 0) set.Add(entry.OwnerId);
        }
        var arr = new long[set.Count];
        set.CopyTo(arr);
        return arr;
    }

    private static int Patch(Harmony h, Type type, string method, string prefixName)
    {
        try
        {
            var m = AccessTools.Method(type, method);
            if (m == null) return 0;
            h.Patch(m, prefix: new HarmonyMethod(typeof(ItemChangeSignal), prefixName) { priority = Priority.First });
            return 1;
        }
        catch (Exception e)
        {
            CabinetBasePlugin.Log?.LogWarning("[CabinetBase.变化信号] " + method + " 未挂上: " + e.Message);
            return 0;
        }
    }

    private static long PackMove(long owner, int cfg, int count) =>
        ((owner & 0xFFFF_FFFF) << 32) | ((long)(uint)(cfg & 0xFFFF) << 16) | (uint)(count & 0xFFFF);

    private static void PreAdd(GameCore.HotUpdate.ItemDataDto data)
    {
        try
        {
            if (data == null) { MarkGlobalDirty(); return; }
            long id = 0, owner = 0; int cfg = 0, count = 0;
            try { id = data.InstanceId; owner = data.OwnerId; cfg = data.ItemConfigId; count = data.ItemCount; } catch { }
            if (id > 0)
            {
                long packed = PackMove(owner, cfg, count);
                if (MoveCache.TryGetValue(id, out var old) && old == packed) return;
                MoveCache[id] = packed;
            }
            MarkOwnerDirty(owner);
        }
        catch { MarkGlobalDirty(); }
    }

    private static void PreDel(long id)
    {
        long owner = 0;
        try { owner = CabinetCatalog.ItemMgr()?.GetItemData(id)?.OwnerId ?? 0; } catch { }
        MoveCache.Remove(id);
        if (owner > 0) MarkOwnerDirty(owner);
        else MarkGlobalDirty();
    }

    private static void PreSync(long fromOwnerId, long toOwnerId)
    {
        MarkOwnerDirty(fromOwnerId);
        MarkOwnerDirty(toOwnerId);
    }

    private static void PreRefresh() => MarkGlobalDirty();
    private static void PreDock() => MarkGlobalDirty();
}
