using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace SurvivalLog.CabinetShared;

/// <summary>只读解析旧版 CabinetEverywhere cfg（零写入、纯托管），供首次配置迁移与扩容高度告警使用。</summary>
internal static class LegacyCfgReader
{
    public const string LegacyGuid = "com.local.survivallog.cabineteverywhere";

    public static Dictionary<string, string> ReadFile(string path)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return map;
        try
        {
            return ParseLines(File.ReadAllLines(path));
        }
        catch { return map; }
    }

    public static Dictionary<string, string> ParseLines(IEnumerable<string> lines)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (lines == null) return map;
        string sec = "";
        foreach (var raw in lines)
        {
            if (raw == null) continue;
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
            if (line[0] == '[' && line[line.Length - 1] == ']')
            {
                sec = line.Substring(1, line.Length - 2).Trim();
                continue;
            }
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line.Substring(0, eq).Trim();
            var val = line.Substring(eq + 1).Trim();
            if (key.Length > 0) map[sec + ":" + key] = val;
        }
        return map;
    }

    public static bool TryGetBool(Dictionary<string, string> map, string key, out bool value)
    {
        value = false;
        if (map == null || !map.TryGetValue(key, out var raw)) return false;
        return bool.TryParse(raw, out value);
    }

    public static bool TryGetString(Dictionary<string, string> map, string key, out string value)
    {
        value = null;
        return map != null && map.TryGetValue(key, out value);
    }

    /// <summary>旧 cfg 是否配置了任意非零高度扩容项（未装新扩容包前读档会触发越界掉落）。</summary>
    public static bool HasLegacyHeights(Dictionary<string, string> map)
    {
        if (map == null || map.Count == 0) return false;
        foreach (var kv in map)
        {
            if (!kv.Key.StartsWith("Rail:", StringComparison.OrdinalIgnoreCase)) continue;
            var sub = kv.Key.Substring(5);
            if (sub.Equals("BackpackHeight", StringComparison.OrdinalIgnoreCase)
                || sub.Equals("DrawerHeight", StringComparison.OrdinalIgnoreCase)
                || sub.StartsWith("Height_", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(kv.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 0)
                    return true;
            }
            else if (sub.Equals("UncommonHeights", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(kv.Value))
            {
                foreach (var part in kv.Value.Split(','))
                {
                    int ix = part.IndexOf(':');
                    if (ix > 0 && int.TryParse(part.Substring(ix + 1).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var h) && h > 0)
                        return true;
                }
            }
        }
        return false;
    }
}
