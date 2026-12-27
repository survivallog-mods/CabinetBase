using System;
using System.Collections.Generic;
using GameCore.HotUpdate;
using GameCore.HotUpdate.ReduxUI;
using Il2CppInterop.Runtime;

namespace SurvivalLog.CabinetBase;

/// <summary>交易页容器名单补挂（修复电台回应求助路收集竞态导致缺失柜子页签）。</summary>
internal static class TradeTabs
{
    private static readonly Il2CppSystem.Type TradeType = Il2CppType.From(typeof(WebUI_TradeUI));
    private static readonly HashSet<string> Warned = new();
    private static bool _wasActive;
    private static int _frames;
    private static DateTime _lastDispatch = DateTime.MinValue;

    internal static void FastPoll()
    {
        if (!CabinetBasePlugin.IsActive) return;
        try
        {
            var rus = CabinetCatalog.ReduxUi();
            if (rus == null) return;
            if (!SafeActive(rus, TradeType)) { _wasActive = false; _frames = 0; return; }
            if (!_wasActive) { _wasActive = true; _frames = 20; }
            if (_frames > 0) { _frames--; Ensure(rus); }
        }
        catch (Exception e) { WarnOnce("fastpoll", "交易页柜子页签瞬帧补挂异常: " + e.Message); }
    }

    internal static void PollImmediate()
    {
        if (!CabinetBasePlugin.IsActive) return;
        try
        {
            var rus = CabinetCatalog.ReduxUi();
            if (rus == null || !SafeActive(rus, TradeType)) return;
            Ensure(rus, force: true);
        }
        catch (Exception e) { WarnOnce("imm", "交易页即时补挂异常: " + e.Message); }
    }

    internal static void PollAll()
    {
        if (!CabinetBasePlugin.IsActive) return;
        try
        {
            var rus = CabinetCatalog.ReduxUi();
            if (rus == null || !SafeActive(rus, TradeType)) return;
            Ensure(rus);
        }
        catch (Exception e) { WarnOnce("poll", "交易页柜子页签轮询异常: " + e.Message); }
    }

    private static void Ensure(ReduxUISystem rus, bool force = false)
    {
        var st = rus.GetStateByUI(TradeType)?.TryCast<State_Web_TradeUI>();
        if (st == null) return;

        var rule = TabGate.SceneRuleOf("Trade");
        if (rule.IsOfficialDefault) return;
        var ctx = TabGate.TagCtx.Build();
        string sel = TabGate.GetFilter("trade");

        var containers = st.Containers;
        var have = new HashSet<long>();
        if (containers != null)
        {
            for (int i = 0; i < containers.Count; i++)
                try { var t = containers[i]; if (t != null && t.OwnerId != 0) have.Add(t.OwnerId); } catch { }
        }

        int added = 0;
        foreach (var c in CabinetCatalog.HomeInstances)
        {
            if (have.Contains(c.OwnerId)) continue;
            if (!TabGate.Judge(c.OwnerId, rule, sel, ctx)) continue;
            try
            {
                containers ??= new Il2CppSystem.Collections.Generic.List<TradeContainerInfo>();
                containers.Add(new TradeContainerInfo
                {
                    OwnerId = c.OwnerId, FurnitureConfigId = c.ConfigId, IsFridge = false, Pinned = false,
                });
                added++;
            }
            catch (Exception e) { WarnOnce("add_" + c.OwnerId, $"交易页容器补挂失败 {c.OwnerId}: {e.Message}"); }
        }
        if (added == 0 || (!force && (DateTime.UtcNow - _lastDispatch).TotalSeconds < 0.5)) return;

        try
        {
            _lastDispatch = DateTime.UtcNow;
            Ac_TradeUI_SetContainerTabs.SendAction(containers);
            CabinetBasePlugin.Log?.LogInfo($"[CabinetBase.TradeTabs] 交易页补挂 {added} 个柜子容器");
        }
        catch (Exception e) { WarnOnce("send", "Ac_TradeUI_SetContainerTabs.SendAction 异常: " + e.Message); }
    }

    private static bool SafeActive(ReduxUISystem rus, Il2CppSystem.Type t)
    {
        try { return rus.IsUIActive(t); } catch { return false; }
    }

    private static void WarnOnce(string key, string msg)
    {
        if (Warned.Add(key)) CabinetBasePlugin.Log?.LogWarning("[CabinetBase.TradeTabs] " + msg);
    }
}
