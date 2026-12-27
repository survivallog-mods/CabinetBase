using System;
using System.Collections.Generic;

namespace SurvivalLog.CabinetBase;

/// <summary>
/// 制作材料源白名单注入（ToolCabinetConfig.CraftSourceFurnitureIds）：
/// 驱动工作台/无人机交易/无人机站/粉碎机/温室/饲养升级的柜子页签与自动取料；
/// 关闭时按 _added 对称移除，永不误删官方原有成员（70006 工具柜）。
/// </summary>
internal static class CraftSourceInjector
{
    private static bool _announced;
    private static readonly HashSet<int> _added = new();

    internal static bool HasAdded => _added.Count > 0;
    internal static bool WasAdded(int furnitureConfigId) => furnitureConfigId != 0 && _added.Contains(furnitureConfigId);

    internal static void Ensure(HashSet<int> cfgIds)
    {
        try
        {
            var set = GameCore.HotUpdate.ToolCabinetConfig.CraftSourceFurnitureIds;
            if (set == null)
            {
                if (_announced) return;
                _announced = true;
                CabinetBasePlugin.Log?.LogWarning("[CabinetBase] CraftSourceFurnitureIds 不可访问，白名单注入未生效");
                return;
            }

            int added = 0;
            foreach (var id in cfgIds)
            {
                if (_added.Contains(id)) continue;
                try
                {
                    if (set.Add(id))
                    {
                        _added.Add(id);
                        added++;
                    }
                }
                catch (Exception e)
                {
                    CabinetBasePlugin.Log?.LogWarning($"[CabinetBase] 白名单 Add({id}) 失败: {e.Message}");
                }
            }

            if (added > 0 || !_announced)
            {
                _announced = true;
                CabinetBasePlugin.Log?.LogInfo(
                    $"[CabinetBase] 白名单注入完成：本次新增 {added} 条（累计 {_added.Count}）");
            }
        }
        catch (Exception e)
        {
            if (_announced) return;
            _announced = true;
            CabinetBasePlugin.Log?.LogWarning("[CabinetBase] 白名单注入异常: " + e.Message);
        }
    }

    internal static void RemoveAll()
    {
        try
        {
            if (_added.Count == 0) return;
            var set = GameCore.HotUpdate.ToolCabinetConfig.CraftSourceFurnitureIds;
            int removed = 0;
            var stuck = new List<int>();
            if (set != null)
            {
                foreach (var id in _added)
                {
                    try
                    {
                        if (set.Remove(id)) removed++;
                        else stuck.Add(id);
                    }
                    catch { stuck.Add(id); }
                }
            }
            _added.Clear();
            foreach (var id in stuck) _added.Add(id);
            CabinetBasePlugin.Log?.LogInfo($"[CabinetBase] 白名单对称移除：移除 {removed} 条");
        }
        catch (Exception e)
        {
            CabinetBasePlugin.Log?.LogWarning("[CabinetBase] 白名单对称移除异常: " + e.Message);
        }
    }
}
