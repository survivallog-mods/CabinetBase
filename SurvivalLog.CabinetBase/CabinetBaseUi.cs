using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using GameCore.HotUpdate.ReduxUI;
using SurvivalLog.CabinetShared;

namespace SurvivalLog.CabinetBase;

/// <summary>
/// 轻量 UI 注入与数据通道（零容器壳、零官方 DOM 搬移）：
/// - 注入 cabinetbase.page.js + cabinetbase.css；
/// - 推送标签库 / 筛选状态；
/// - 推送 DroneHub 权威页签数组（__CABBASE_TABS__）；
/// - 接收并主线程执行 setFilter 命令。
/// </summary>
internal static class CabinetBaseUi
{
    private static string _bootstrap;
    private static volatile bool _ready;
    private static bool _injected;
    private static IntPtr _lastWebPtr;
    private static string _lastMetaJson = "";
    private static string _lastDroneTabs = "";
    private static int _droneTabsRev;
    private static long _lastInjMs;
    private static readonly ConcurrentQueue<string> CmdQueue = new();
    private static readonly HashSet<string> Warned = new();

    internal static void OnRootReloaded()
    {
        _ready = false;
        _injected = false;
        _lastMetaJson = "";
        _lastDroneTabs = "";
    }

    internal static void OnBootstrapReady()
    {
        _ready = true;
        _lastMetaJson = "";
    }

    internal static void ResetDroneTabsCache() => _lastDroneTabs = "";

    internal static void EnqueueCommand(string json)
    {
        if (!string.IsNullOrEmpty(json) && CmdQueue.Count < 32)
            CmdQueue.Enqueue(json);
    }

    internal static void Tick()
    {
        if (!CabinetBasePlugin.IsActive)
        {
            DeactivateIfInjected();
            return;
        }

        PumpCommands();
        var web = GetWebView();
        if (web == null) return;

        IntPtr ptr = web.Pointer;
        if (ptr != _lastWebPtr)
        {
            _lastWebPtr = ptr;
            _ready = false;
            _injected = false;
            _lastMetaJson = "";
            _lastDroneTabs = "";
        }

        EnsureBootstrap(web);
        if (_ready) PushMetaIfChanged(web);
    }

    internal static void DeactivateIfInjected()
    {
        if (!_injected) return;
        var web = GetWebView();
        if (web == null) return;

        IntPtr ptr = web.Pointer;
        if (ptr != _lastWebPtr)
        {
            _lastWebPtr = ptr;
            _ready = false;
            _injected = false;
            _lastMetaJson = "";
            _lastDroneTabs = "";
            return;
        }

        PushMetaIfChanged(web);
    }

    internal static void PushDroneTabs(ObservableCollections.ObservableList<Data_Web_DroneHub_BagTab> tabs)
    {
        try
        {
            var sb = new StringBuilder(256);
            sb.Append("{\"rev\":").Append(_droneTabsRev + 1).Append(",\"tabs\":[");
            for (int i = 0; i < tabs.Count; i++)
            {
                var t = tabs[i];
                if (t == null) continue;
                long o = 0; string n = null; bool l = false;
                try { o = t.OwnerId?.Value ?? 0; n = t.Name?.Value; l = t.Locked?.Value ?? false; } catch { }
                if (i > 0) sb.Append(',');
                sb.Append("{\"o\":").Append(o)
                  .Append(",\"n\":\"").Append(RailJson.Escape(n))
                  .Append("\",\"l\":").Append(l ? 1 : 0).Append('}');
            }
            sb.Append("]}");
            var payload = sb.ToString();
            if (payload == _lastDroneTabs) return;
            _lastDroneTabs = payload;
            _droneTabsRev++;
            GetWebView()?.ExecuteJavaScript("window.__CABBASE_TABS__=" + payload + ";window.__CABBASE__&&window.__CABBASE__.sync()", null);
        }
        catch (Exception e) { WarnOnce("dronetabs", "DroneHub 页签桥推送失败: " + e.Message); }
    }

    internal static void PumpFast()
    {
        if (CmdQueue.IsEmpty) return;
        PumpCommands();
    }

    private static void PumpCommands()
    {
        int n = 0;
        bool pushed = false;
        while (n < 8 && CmdQueue.TryDequeue(out var raw))
        {
            n++;
            try
            {
                if (RailJson.Parse(raw) is not Dictionary<string, object> obj) continue;
                var op = obj.TryGetValue("op", out var ov) ? ov as string : null;
                if (op == "setFilter")
                {
                    var key = (obj.TryGetValue("key", out var kv) ? kv as string : null)?.ToLowerInvariant();
                    var sel = obj.TryGetValue("sel", out var sv) ? Convert.ToString(sv) : null;
                    if ((key == "trade" || key == "dronehub") && TabGate.SelValid(sel, out var norm))
                    {
                        TabGate.SaveFilter(key, norm);
                        _lastMetaJson = "";
                        if (key == "trade") TradeTabs.PollImmediate();
                        TabGate.PollImmediate(key);
                        DrawerTabs.PollImmediate(key);
                        pushed = true;
                    }
                }
            }
            catch (Exception e) { WarnOnce("cmd", "命令解析失败: " + e.Message); }
        }
        if (pushed && _ready)
        {
            var web = GetWebView();
            if (web != null) PushMetaIfChanged(web);
        }
    }

    private static void EnsureBootstrap(Vuplex.WebView.IWebView web)
    {
        if (_ready) return;
        long now = Environment.TickCount64;
        if (now - _lastInjMs < 1500) return;
        _lastInjMs = now;
        try
        {
            _bootstrap ??= BuildBootstrap();
            if (string.IsNullOrEmpty(_bootstrap)) return;
            web.ExecuteJavaScript(_bootstrap, null);
            _injected = true;
        }
        catch (Exception e) { WarnOnce("inject", "脚本注入失败: " + e.Message); }
    }

    private static void PushMetaIfChanged(Vuplex.WebView.IWebView web)
    {
        try
        {
            var json = BuildMetaJson();
            if (json == _lastMetaJson) return;
            _lastMetaJson = json;
            web.ExecuteJavaScript("window.__CABBASE__&&window.__CABBASE__.setMeta(" + json + ")", null);
        }
        catch (Exception e) { WarnOnce("meta", "元数据推送失败: " + e.Message); }
    }

    private static bool _libLogged;

    private static string BuildMetaJson()
    {
        var sb = new StringBuilder(1024);
        bool active = CabinetBasePlugin.IsActive;
        bool tradeOn = active && !TabGate.SceneRuleOf("Trade").IsOfficialDefault;
        bool droneOn = active && !TabGate.SceneRuleOf("DroneHub").IsOfficialDefault;
        sb.Append("{\"active\":").Append(active ? "true" : "false")
          .Append(",\"filterOn\":").Append(tradeOn || droneOn ? "true" : "false")
          .Append(",\"filterScenes\":{\"Trade\":").Append(tradeOn ? "true" : "false")
          .Append(",\"DroneHub\":").Append(droneOn ? "true" : "false").Append('}')
          .Append(",\"filters\":{\"Trade\":\"").Append(RailJson.Escape(TabGate.GetFilter("trade")))
          .Append("\",\"DroneHub\":\"").Append(RailJson.Escape(TabGate.GetFilter("dronehub"))).Append('"')
          .Append("},\"lib\":[");

        var dict = SurvivalLog.ModShared.BagTable.Cm()?._Config_FurnitureTag_Dict;
        int libCount = 0;
        if (dict != null)
        {
            bool first = true;
            foreach (var pair in dict)
            {
                var t = pair.Value;
                if (t == null) continue;
                try
                {
                    if (!first) sb.Append(',');
                    first = false;
                    libCount++;
                    string name = !string.IsNullOrEmpty(t.TagName_Local) ? t.TagName_Local : t.TagName;
                    sb.Append("{\"id\":").Append(t.ID)
                      .Append(",\"n\":\"").Append(RailJson.Escape(name))
                      .Append("\",\"d\":").Append(t.Dim)
                      .Append(",\"ic\":\"").Append(RailJson.Escape(t.IconKey))
                      .Append("\",\"c\":\"").Append(RailJson.Escape(t.Color)).Append("\"}");
                }
                catch { }
            }
        }
        if (libCount > 0 && !_libLogged)
        {
            _libLogged = true;
            CabinetBasePlugin.Log?.LogInfo($"[CabinetBase.UI] 标签库已就绪（{libCount} 项）");
        }
        sb.Append("]}");
        return sb.ToString();
    }

    private static string BuildBootstrap()
    {
        var flt = ReadResource("cabinetbase.filter.js");
        var js = ReadResource("cabinetbase.page.js");
        var css = ReadResource("cabinetbase.css");
        if (string.IsNullOrEmpty(js)) return "";
        return "if(!window.__CABBASE__){window.__CABBASE_CSS__=\"" + RailJson.Escape(css) + "\";\n" + flt + "\n" + js + "\n}else{try{window.vuplex&&window.vuplex.postMessage('__CABBASE__:ready')}catch(e){}}";
    }

    private static string ReadResource(string suffix)
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            foreach (var name in asm.GetManifestResourceNames())
            {
                if (!name.EndsWith("." + suffix, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(name, suffix, StringComparison.OrdinalIgnoreCase)) continue;
                using var s = asm.GetManifestResourceStream(name);
                if (s == null) return "";
                using var r = new StreamReader(s, Encoding.UTF8);
                return r.ReadToEnd();
            }
        }
        catch (Exception e) { WarnOnce("res:" + suffix, $"读取资源 {suffix} 失败: {e.Message}"); }
        return "";
    }

    internal static Vuplex.WebView.IWebView GetWebView()
    {
        try { return CabinetCatalog.ReduxUi()?.GetWebUILayer()?.canvasWebViewPrefab?.WebView; }
        catch { return null; }
    }

    private static void WarnOnce(string key, string msg)
    {
        if (Warned.Add(key)) CabinetBasePlugin.Log?.LogWarning("[CabinetBase.UI] " + msg);
    }
}
