using System;
using System.Collections.Generic;
using System.Globalization;

namespace SurvivalLog.CabinetBase;

/// <summary>
/// 场景标签规则解析与匹配（纯托管零游戏依赖，100% 对齐官方 Config_FurnitureTag ID）：
/// - 空串 = 恢复官方默认（不注入额外柜子，不改变原生页签）。
/// - 非空 = 逗号分隔官方标签 ID（如 1001 全部食物、1002 菜品、1012 材料、1013 燃料、1034 饲料…）：
///   只显示包含所选标签的柜子：
///   - 1001（全部食物）命中任一食物域标签（Dim 1-4）以及未打标签的冰箱（kind=='f' 且无标签）；
///   - 1012（材料）同时命中材料架（无法手动打标签的官方材料容器）与工作台抽屉；
///   - 其余标签 ID 精确匹配柜子标签。
/// - 交易/调度机队运行时筛选下拉（sel）与场景规则取交集收窄。
/// </summary>
internal static class SceneTagMatcher
{
    internal const int TagAllFood = 1001;
    internal const int TagMaterial = 1012;

    /// <summary>全部官方标签规范集（1001 食物 + 19 项物资，等价 treeSelect 点「全选」）。</summary>
    internal const string AllOfficialTags =
        "1001,1012,1011,1013,1009,1010,1007,1019,1034,1033,1014,1015,1016,1031,1017,1028,1032,1029,1030,1018";

    internal sealed class SceneRule
    {
        public readonly HashSet<int> TagIds = new();
        public bool IsOfficialDefault => TagIds.Count == 0;
        public bool HasAllFood => TagIds.Contains(TagAllFood);
    }

    internal static SceneRule Parse(string raw)
    {
        var rule = new SceneRule();
        if (string.IsNullOrWhiteSpace(raw)) return rule;
        foreach (var part in raw.Split(',', ';'))
        {
            var tok = part.Trim();
            if (tok.Length == 0) continue;
            if (int.TryParse(tok, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && id > 0)
                rule.TagIds.Add(id);
        }
        return rule;
    }

    internal static bool IsRuntimeSelActive(string sel) => !string.IsNullOrEmpty(sel) && sel != "0";

    internal static bool MatchesScene(SceneRule rule, char kind, bool isRack, int[] tagIds,
        Func<int, bool> isFoodTag, int matTagId)
    {
        if (rule == null || rule.IsOfficialDefault) return false;
        var tags = tagIds ?? Array.Empty<int>();
        if (rule.HasAllFood)
        {
            if (kind == 'f' && tags.Length == 0) return true;
            if (isFoodTag != null)
            {
                for (int i = 0; i < tags.Length; i++)
                    if (isFoodTag(tags[i])) return true;
            }
        }
        if (isRack && matTagId != 0 && rule.TagIds.Contains(matTagId)) return true;
        for (int i = 0; i < tags.Length; i++)
            if (rule.TagIds.Contains(tags[i])) return true;
        return false;
    }

    internal static bool MatchesRuntimeSel(string sel, bool isRack, int[] tagIds,
        Func<int, bool> isFoodTag, Func<int, bool> isCatTag, int matTagId)
    {
        if (!IsRuntimeSelActive(sel)) return true;
        var tags = tagIds ?? Array.Empty<int>();
        if (sel == "food")
        {
            if (isFoodTag == null) return false;
            for (int i = 0; i < tags.Length; i++)
                if (isFoodTag(tags[i])) return true;
            return false;
        }
        if (sel == "other")
        {
            if (isRack && matTagId != 0) return false;
            for (int i = 0; i < tags.Length; i++)
                if ((isFoodTag != null && isFoodTag(tags[i])) || (isCatTag != null && isCatTag(tags[i])))
                    return false;
            return true;
        }
        if (int.TryParse(sel, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tagId))
        {
            if (isRack && tagId == matTagId) return true;
            return Array.IndexOf(tags, tagId) >= 0;
        }
        return true;
    }

    internal static bool Matches(SceneRule rule, string runtimeSel, char kind, bool isRack, int[] tagIds,
        Func<int, bool> isFoodTag, Func<int, bool> isCatTag, int matTagId)
    {
        if (!MatchesScene(rule, kind, isRack, tagIds, isFoodTag, matTagId)) return false;
        return MatchesRuntimeSel(runtimeSel, isRack, tagIds, isFoodTag, isCatTag, matTagId);
    }

    internal static bool DrawerVisible(SceneRule rule, string runtimeSel, int matTagId)
    {
        if (rule == null || rule.IsOfficialDefault) return false;
        if (matTagId == 0 || !rule.TagIds.Contains(matTagId)) return false;
        if (!IsRuntimeSelActive(runtimeSel)) return true;
        return int.TryParse(runtimeSel, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tid)
               && tid == matTagId;
    }

    internal static string ConvertLegacyView(string legacyView, string foodDefault, string materialDefault)
    {
        if (string.IsNullOrWhiteSpace(legacyView)) return null;
        return legacyView.Trim().ToLowerInvariant() switch
        {
            "food" => foodDefault,
            "material" => materialDefault,
            "browser" => AllOfficialTags,
            "fuel" => "1013",
            _ => null,
        };
    }
}
