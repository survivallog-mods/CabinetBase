using System;
using System.Collections.Generic;

namespace SurvivalLog.CabinetBase;

/// <summary>
/// 对外公共静态反射服务面（零游戏类型暴露，供扩容/一键入库/排序/全局物品栏等套件包通过反射调用）。
/// 所有参数与返回值均使用 BCL 基础类型与 ValueTuple，调用方零程序集硬引用。
/// </summary>
public static class CabinetApi
{
    public const int ApiVersion = 1;

    private static readonly Dictionary<string, string> PageOwners = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, (string OwnerGuid, int Priority)> RoleOwners = new(StringComparer.OrdinalIgnoreCase);

    public static bool IsEnabled => CabinetBasePlugin.IsActive;
    public static bool IsLegacyConflict => CabinetBasePlugin.LegacyConflict;

    public static (long OwnerId, int ConfigId, string Name, char Kind, int[] TagIds, bool IsMaterialRack)[] GetContainers()
    {
        var list = CabinetCatalog.AllContainers;
        var res = new (long, int, string, char, int[], bool)[list.Count];
        for (int i = 0; i < list.Count; i++)
        {
            var c = list[i];
            res[i] = (c.OwnerId, c.ConfigId, c.Name, c.Kind, c.TagIds ?? Array.Empty<int>(), c.IsMaterialRack);
        }
        return res;
    }

    public static (long OwnerId, int ConfigId, string Name, char Kind, int[] TagIds, bool IsMaterialRack)[] GetHomeCabinets()
    {
        var list = CabinetCatalog.HomeInstances;
        var res = new (long, int, string, char, int[], bool)[list.Count];
        for (int i = 0; i < list.Count; i++)
        {
            var c = list[i];
            res[i] = (c.OwnerId, c.ConfigId, c.Name, c.Kind, c.TagIds ?? Array.Empty<int>(), c.IsMaterialRack);
        }
        return res;
    }

    public static void RefreshCatalog(bool rebuildConfig = false)
    {
        if (!CabinetBasePlugin.IsActive) return;
        if (rebuildConfig) CabinetCatalog.RebuildConfigIds();
        CabinetCatalog.MarkStale();
        CabinetCatalog.RefreshHomeInstances();
    }

    public static int[] GetExcludeBagIds() => CabinetCatalog.GetEffectiveExcludeBagIds();

    public static int[] GetExcludeFurnitureIds() => CabinetCatalog.GetEffectiveExcludeFurnitureIds();

    public static void EnterMoveSilentWindow(long ownerId) => MoveNotifyCoalescer.ManualEnter(ownerId);

    public static void ExitMoveSilentWindow() => MoveNotifyCoalescer.ManualExit();

    public static long GetItemChangeVersion() => ItemChangeSignal.Version;

    public static long[] GetDirtyOwners(long sinceSeq, out bool globalDirty) =>
        ItemChangeSignal.GetDirtyOwners(sinceSeq, out globalDirty);

    public static void MarkGlobalDirty() => ItemChangeSignal.MarkGlobalDirty();

    public static void MarkOwnerDirty(long ownerId) => ItemChangeSignal.MarkOwnerDirty(ownerId);

    /// <summary>动态接管页面（如 GlobalItemList 接管 RatCage/BrewPanel/DyePanel 时声明，CabinetBase 自动退让）。</summary>
    public static bool ClaimPage(string pageKey, string ownerGuid)
    {
        if (string.IsNullOrEmpty(pageKey) || string.IsNullOrEmpty(ownerGuid)) return false;
        if (PageOwners.TryGetValue(pageKey, out var cur) && !string.Equals(cur, ownerGuid, StringComparison.OrdinalIgnoreCase))
            return false;
        PageOwners[pageKey] = ownerGuid;
        CabinetBasePlugin.Log?.LogInfo($"[CabinetApi] 页面 {pageKey} 已被 {ownerGuid} 接管");
        return true;
    }

    public static void ReleasePage(string pageKey, string ownerGuid)
    {
        if (string.IsNullOrEmpty(pageKey) || string.IsNullOrEmpty(ownerGuid)) return;
        if (PageOwners.TryGetValue(pageKey, out var cur) && string.Equals(cur, ownerGuid, StringComparison.OrdinalIgnoreCase))
        {
            PageOwners.Remove(pageKey);
            CabinetBasePlugin.Log?.LogInfo($"[CabinetApi] 页面 {pageKey} 已由 {ownerGuid} 释放");
        }
    }

    public static string GetPageOwner(string pageKey) =>
        !string.IsNullOrEmpty(pageKey) && PageOwners.TryGetValue(pageKey, out var cur) ? cur : null;

    /// <summary>角色互斥仲裁（如扩容 A 与扩容 B 竞争 "StorageExpand" 角色，高优先级胜出）。</summary>
    public static bool ClaimRole(string role, string ownerGuid, int priority)
    {
        if (string.IsNullOrEmpty(role) || string.IsNullOrEmpty(ownerGuid)) return false;
        if (RoleOwners.TryGetValue(role, out var cur)
            && !string.Equals(cur.OwnerGuid, ownerGuid, StringComparison.OrdinalIgnoreCase)
            && cur.Priority >= priority)
            return false;
        RoleOwners[role] = (ownerGuid, priority);
        CabinetBasePlugin.Log?.LogInfo($"[CabinetApi] 角色 {role} 归属 {ownerGuid}（priority={priority}）");
        return true;
    }

    public static void ReleaseRole(string role, string ownerGuid)
    {
        if (string.IsNullOrEmpty(role) || string.IsNullOrEmpty(ownerGuid)) return;
        if (RoleOwners.TryGetValue(role, out var cur) && string.Equals(cur.OwnerGuid, ownerGuid, StringComparison.OrdinalIgnoreCase))
            RoleOwners.Remove(role);
    }

    public static string GetRoleOwner(string role) =>
        !string.IsNullOrEmpty(role) && RoleOwners.TryGetValue(role, out var cur) ? cur.OwnerGuid : null;
}
