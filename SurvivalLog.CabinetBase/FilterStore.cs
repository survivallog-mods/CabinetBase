using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using SurvivalLog.CabinetShared;

namespace SurvivalLog.CabinetBase;

/// <summary>运行时筛选下拉状态持久化（BepInEx/cabinetbase_filter.json，供 Trade / DroneHub 下拉使用）。</summary>
internal static class FilterStore
{
    private static string FilterPath => Path.Combine(Paths.BepInExRootPath, "cabinetbase_filter.json");
    private static Dictionary<string, string> _filters = new(StringComparer.OrdinalIgnoreCase);
    private static DateTime _mtime;
    private static bool _loaded;
    private static readonly HashSet<string> Warned = new();

    internal static Dictionary<string, string> Load()
    {
        try
        {
            DateTime mtime = File.Exists(FilterPath) ? File.GetLastWriteTimeUtc(FilterPath) : DateTime.MinValue;
            if (_loaded && mtime == _mtime) return _filters;
            _mtime = mtime;
            _loaded = true;
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(FilterPath))
            {
                try
                {
                    if (RailJson.Parse(File.ReadAllText(FilterPath)) is Dictionary<string, object> root)
                        foreach (var kv in root)
                            if (kv.Value is string s && !string.IsNullOrEmpty(s)) d[kv.Key] = s;
                }
                catch (Exception e) { WarnOnce("corrupt", "cabinetbase_filter.json 损坏: " + e.Message); }
            }
            _filters = d;
        }
        catch (Exception e) { WarnOnce("load", "cabinetbase_filter.json 读取失败: " + e.Message); }
        return _filters;
    }

    internal static string Get(string pageKey) =>
        Load().TryGetValue(pageKey, out var sel) ? sel : "0";

    internal static void Save(string pageKey, string sel)
    {
        if (string.IsNullOrEmpty(pageKey)) return;
        var all = Load();
        var want = string.IsNullOrEmpty(sel) || sel == "0" ? null : sel;
        var cur = all.TryGetValue(pageKey, out var v) ? v : null;
        if (want == cur) return;
        if (want == null) all.Remove(pageKey);
        else all[pageKey] = want;
        try
        {
            var sb = new StringBuilder(128);
            sb.Append('{');
            bool first = true;
            foreach (var kv in all)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append('"').Append(RailJson.Escape(kv.Key)).Append("\":\"").Append(RailJson.Escape(kv.Value)).Append('"');
            }
            sb.Append('}');
            string path = FilterPath, tmp = path + ".tmp";
            File.WriteAllText(tmp, sb.ToString());
            File.Move(tmp, path, true);
            _mtime = File.GetLastWriteTimeUtc(path);
            CabinetBasePlugin.Log?.LogInfo($"[CabinetBase.Filter] 运行时筛选 {pageKey} -> {sel}");
        }
        catch (Exception e) { WarnOnce("save", "cabinetbase_filter.json 写入失败: " + e.Message); }
    }

    internal static bool SelValid(string sel, out string normalized)
    {
        normalized = null;
        if (sel == null) return false;
        if (sel == "0" || sel == "food" || sel == "other") { normalized = sel; return true; }
        if (int.TryParse(sel, out var tagId) && tagId > 0)
        {
            try
            {
                var dict = SurvivalLog.ModShared.BagTable.Cm()?._Config_FurnitureTag_Dict;
                if (dict == null || dict.ContainsKey(tagId)) { normalized = tagId.ToString(); return true; }
            }
            catch { normalized = tagId.ToString(); return true; }
        }
        return false;
    }

    private static void WarnOnce(string key, string msg)
    {
        if (Warned.Add(key)) CabinetBasePlugin.Log?.LogWarning("[CabinetBase.Filter] " + msg);
    }
}
