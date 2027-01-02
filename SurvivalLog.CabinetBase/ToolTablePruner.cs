using System;
using System.Collections.Generic;
using GameCore.HotUpdate.ReduxUI;
using Il2CppInterop.Runtime;

namespace SurvivalLog.CabinetBase;

/// <summary>
/// 工作台 CabinetTabs 修剪与恢复：让原生制作扫描集合与场景标签配置（Scene.ToolTable）严格一致。
/// </summary>
internal static class ToolTablePruner
{
    private sealed class RegEntry
    {
        public long OwnerId;
        public int ConfigId;
        public string Name;
        public bool IsRack;
    }

    private static readonly Il2CppSystem.Type TtType = Il2CppType.From(typeof(WebUI_ToolTable));
    private static readonly Dictionary<long, RegEntry> _registry = new();
    private static bool _wasActive;
    private static string _lastSig = "";
    private static readonly HashSet<string> Warned = new();

    internal static void Poll()
    {
        if (!CabinetBasePlugin.IsActive) return;
        try
        {
            var rus = CabinetCatalog.ReduxUi();
            if (rus == null) return;
            bool active;
            try { active = rus.IsUIActive(TtType); } catch { return; }
            if (!active)
            {
                if (_wasActive) { _wasActive = false; _registry.Clear(); _lastSig = ""; }
                return;
            }

            var st = rus.GetStateByUI(TtType)?.TryCast<State_Web_ToolTable>();
            var tabs = st?.CabinetTabs;
            if (tabs == null || (_registry.Count == 0 && tabs.Count == 0)) return;
            if (!_wasActive) { _wasActive = true; _lastSig = ""; }

            foreach (var e in Snapshot(tabs))
                if (!_registry.ContainsKey(e.OwnerId))
                    _registry[e.OwnerId] = e;

            Reconcile(rus, st, tabs);
        }
        catch (Exception e) { WarnOnce("poll", "工作台修剪轮询异常: " + e.Message); }
    }

    private static IEnumerable<RegEntry> Snapshot(
        ObservableCollections.ObservableList<Data_Web_ToolTable_CabinetTab> tabs)
    {
        for (int i = 0; i < tabs.Count; i++)
        {
            var t = tabs[i];
            if (t == null) continue;
            long owner = 0; string name = null; bool rack = false; int cfg = 0;
            try
            {
                owner = t.OwnerId?.Value ?? 0;
                name = t.Name?.Value;
                rack = t.IsRack?.Value ?? false;
                cfg = t.FurnitureConfigId;
            }
            catch { }
            if (owner != 0)
                yield return new RegEntry { OwnerId = owner, ConfigId = cfg, Name = name ?? ("#" + owner), IsRack = rack };
        }
    }

    private static void Reconcile(ReduxUISystem rus, State_Web_ToolTable st,
        ObservableCollections.ObservableList<Data_Web_ToolTable_CabinetTab> tabs)
    {
        var rule = TabGate.SceneRuleOf("ToolTable");
        var ctx = rule.IsOfficialDefault ? null : TabGate.TagCtx.Build();
        var desired = new HashSet<long>();
        foreach (var kv in _registry)
            if (TabGate.KeepByRule(kv.Key, kv.Value.ConfigId, rule, null, ctx))
                desired.Add(kv.Key);

        var sig = CabinetBasePlugin.SceneRuleRaw("ToolTable") + "|" + string.Join(",", desired);
        if (sig == _lastSig && ListMatches(tabs, desired)) return;

        int active = 0; try { active = st.ActiveLeftTab?.Value ?? 0; } catch { }
        long activeOwner = 0;
        if (active >= 2 && active - 2 < tabs.Count)
            try { activeOwner = tabs[active - 2]?.OwnerId?.Value ?? 0; } catch { }

        int removed = 0;
        for (int i = tabs.Count - 1; i >= 0; i--)
        {
            long owner = 0; try { owner = tabs[i]?.OwnerId?.Value ?? 0; } catch { }
            if (owner == 0 || desired.Contains(owner) || owner == activeOwner) continue;
            tabs.RemoveAt(i);
            removed++;
        }

        var have = new HashSet<long>();
        for (int i = 0; i < tabs.Count; i++)
            try { long o = tabs[i]?.OwnerId?.Value ?? 0; if (o != 0) have.Add(o); } catch { }

        int added = 0;
        foreach (var kv in _registry)
        {
            if (!desired.Contains(kv.Key) || have.Contains(kv.Key)) continue;
            try
            {
                tabs.Add(new Data_Web_ToolTable_CabinetTab
                {
                    Index = tabs.Count,
                    OwnerId = new R3.ReactiveProperty<long>(kv.Key),
                    Name = new R3.ReactiveProperty<string>(kv.Value.Name),
                    IsNew = new R3.ReactiveProperty<bool>(false),
                    ShortCount = new R3.ReactiveProperty<int>(0),
                    IsRack = new R3.ReactiveProperty<bool>(kv.Value.IsRack),
                    FurnitureConfigId = kv.Value.ConfigId,
                });
                added++;
            }
            catch (Exception e) { WarnOnce("add_" + kv.Key, $"工作台页签加回失败 {kv.Key}: {e.Message}"); }
        }

        for (int i = 0; i < tabs.Count; i++) { try { tabs[i].Index = i; } catch { } }
        if (activeOwner != 0)
        {
            for (int i = 0; i < tabs.Count; i++)
            {
                long owner = 0; try { owner = tabs[i]?.OwnerId?.Value ?? 0; } catch { }
                if (owner == activeOwner)
                {
                    if (active != i + 2) try { st.ActiveLeftTab.Value = i + 2; } catch { }
                    break;
                }
            }
        }

        _lastSig = sig;
        if (removed > 0 || added > 0)
        {
            TabSizeSync.SyncTabs(st.BagMaxCols, st.BagMaxRows,
                st.BagCols?.Value ?? 0, st.BagRows?.Value ?? 0,
                TabSizeSync.IsRackOwner(st.BagOwnerId?.Value ?? 0),
                tabs, t => t?.OwnerId?.Value ?? 0, t => t?.IsRack?.Value ?? false,
                st.PlayerBagOwnerId, st.DrawerOwnerId?.Value ?? 0);
            try { Ac_ToolTable_RefreshBag.SendAction(); } catch { }
            TabInjector.Repush(rus, TtType);
        }
    }

    private static bool ListMatches(ObservableCollections.ObservableList<Data_Web_ToolTable_CabinetTab> tabs, HashSet<long> desired)
    {
        var cur = new HashSet<long>();
        for (int i = 0; i < tabs.Count; i++)
            try { long o = tabs[i]?.OwnerId?.Value ?? 0; if (o != 0) cur.Add(o); } catch { }
        if (cur.Count != desired.Count) return false;
        foreach (var o in cur) if (!desired.Contains(o)) return false;
        return true;
    }

    private static void WarnOnce(string key, string msg)
    {
        if (Warned.Add(key)) CabinetBasePlugin.Log?.LogWarning("[CabinetBase.工作台] " + msg);
    }
}
