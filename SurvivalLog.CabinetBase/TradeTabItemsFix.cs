using System;
using System.Collections.Generic;
using GameCore.HotUpdate;
using GameCore.HotUpdate.ReduxUI;
using Il2CppInterop.Runtime;

namespace SurvivalLog.CabinetBase;

/// <summary>
/// 交易页过滤对账与货舱物品表护持：
/// - PollTrade：维护 TradeSeen 快照并同步收窄 Containers 源名单与 BagTabs，防官方重建回流；
/// - TradeTabItemsFix（RebuildBagTabs postfix）：筛选收窄页签后，把货舱已给出物品所在柜补回 TabItems。
/// </summary>
internal static class TradeTabItemsFix
{
    private static readonly Il2CppSystem.Type TradeType = Il2CppType.From(typeof(WebUI_TradeUI));
    private static readonly Dictionary<long, TradeContainerInfo> TradeSeen = new();
    private static readonly HashSet<string> Warned = new();
    private static bool _tradeWasActive;
    private static bool _installed;

    internal static void Install()
    {
        if (_installed) return;
        try
        {
            var original = HarmonyLib.AccessTools.Method(typeof(Reducer_Web_TradeUI), "RebuildBagTabs");
            if (original == null) return;
            var h = new HarmonyLib.Harmony("com.local.survivallog.cabinetbase.tradetabitems");
            h.Patch(original, postfix: new HarmonyLib.HarmonyMethod(typeof(TradeTabItemsFix), nameof(RebuildPostfix)));
            _installed = true;
            CabinetBasePlugin.Log?.LogInfo("[CabinetBase.TradeTabItems] 交易页货舱物品表护持已挂");
        }
        catch (Exception e) { CabinetBasePlugin.Log?.LogWarning("[CabinetBase.TradeTabItems] 安装失败: " + e.Message); }
    }

    internal static bool TradeGateActive()
    {
        var rule = TabGate.SceneRuleOf("Trade");
        return !rule.IsOfficialDefault || CraftSourceInjector.HasAdded;
    }

    internal static void PollTrade(ReduxUISystem rus)
    {
        try
        {
            bool active;
            try { active = rus.IsUIActive(TradeType); } catch { active = false; }
            if (!active)
            {
                if (_tradeWasActive) { _tradeWasActive = false; TradeSeen.Clear(); }
                return;
            }
            _tradeWasActive = true;
            var st = rus.GetStateByUI(TradeType)?.TryCast<State_Web_TradeUI>();
            var tabs = st?.BagTabs;
            if (tabs == null || tabs.Count == 0) return;

            long activeOwner = 0; try { activeOwner = st.OwnerId; } catch { }
            var rule = TabGate.SceneRuleOf("Trade");
            string sel = rule.IsOfficialDefault ? null : FilterStore.Get("trade");
            bool gate = !rule.IsOfficialDefault || CraftSourceInjector.HasAdded;
            var ctx = rule.IsOfficialDefault ? null : TabGate.TagCtx.Build();

            var containers = st.Containers;
            if (containers != null)
            {
                for (int i = 0; i < containers.Count; i++)
                {
                    var c = containers[i];
                    long o = 0; try { o = c.OwnerId; } catch { }
                    if (o != 0 && !TradeSeen.ContainsKey(o)) TradeSeen[o] = c;
                }
            }

            bool containersRewritten = false;
            if (containers != null)
            {
                bool needRewrite = false;
                var cur = new HashSet<long>();
                for (int i = 0; i < containers.Count; i++)
                {
                    long o = 0; try { o = containers[i].OwnerId; } catch { }
                    if (o != 0) cur.Add(o);
                }
                foreach (var kv in TradeSeen)
                {
                    bool want = !gate || kv.Value.Pinned || kv.Key == activeOwner
                        || TabGate.KeepByRule(kv.Key, kv.Value.FurnitureConfigId, rule, sel, ctx);
                    if (want != cur.Contains(kv.Key)) { needRewrite = true; break; }
                }
                if (needRewrite)
                {
                    containersRewritten = true;
                    containers.Clear();
                    foreach (var kv in TradeSeen)
                    {
                        bool want = !gate || kv.Value.Pinned || kv.Key == activeOwner
                            || TabGate.KeepByRule(kv.Key, kv.Value.FurnitureConfigId, rule, sel, ctx);
                        if (want) { try { containers.Add(kv.Value); } catch { } }
                    }
                }
            }

            int removed = 0;
            long drawerOwner = 0; try { drawerOwner = WorkbenchDrawerConfig.DrawerOwnerId; } catch { }
            if (gate)
            {
                for (int i = tabs.Count - 1; i >= 0; i--)
                {
                    var e = tabs[i];
                    if (e == null) continue;
                    long o = 0; bool keepMarked = false;
                    try { o = e.owner; keepMarked = e.player || e.pin; } catch { continue; }
                    if (keepMarked || o == 0 || o == activeOwner) continue;
                    int cfgId = TradeSeen.TryGetValue(o, out var tc) ? tc.FurnitureConfigId : 0;
                    bool keep = drawerOwner != 0 && o == drawerOwner
                        ? SceneTagMatcher.DrawerVisible(rule, sel, ctx?.MatTagId ?? 0)
                        : TabGate.KeepByRule(o, cfgId, rule, sel, ctx);
                    if (!keep) { try { tabs.RemoveAt(i); removed++; } catch { } }
                }
            }

            if (containersRewritten && containers != null)
            {
                try { Ac_TradeUI_SetContainerTabs.SendAction(containers); }
                catch (Exception ex) { WarnOnce("settabs", "交易页容器表重推失败: " + ex.Message); }
            }
            else if (removed > 0)
            {
                try { Ac_TradeUI_RefreshBag.SendAction(); }
                catch (Exception ex) { WarnOnce("refresh", "交易页刷新派发失败: " + ex.Message); }
            }
        }
        catch (Exception e) { WarnOnce("poll", "无人机交易视图对账异常: " + e.Message); }
    }

    private static HashSet<long> GiveItemOwners(State_Web_TradeUI st)
    {
        var owners = new HashSet<long>();
        try
        {
            var containersNow = st.Containers;
            if (containersNow != null)
            {
                for (int i = 0; i < containersNow.Count; i++)
                {
                    var c = containersNow[i];
                    long o = 0; try { o = c.OwnerId; } catch { }
                    if (o != 0 && !TradeSeen.ContainsKey(o)) TradeSeen[o] = c;
                }
            }
            var give = Reducer_Web_TradeUI.ParseGive(st.GiveJson);
            if (give == null || give.Count == 0) return owners;
            var ids = new HashSet<long>();
            for (int i = 0; i < give.Count; i++)
                try { if (give[i] != null && give[i].id != 0) ids.Add(give[i].id); } catch { }
            if (ids.Count == 0) return owners;
            var itemState = CabinetCatalog.ItemState();
            if (itemState == null) return owners;
            foreach (var kv in TradeSeen)
            {
                var list = State_Extensions_Item.GetItemDataList(itemState, kv.Key);
                if (list == null) continue;
                for (int j = 0; j < list.Count; j++)
                {
                    long lid = 0; try { if (list[j] != null) lid = list[j].LogicId; } catch { }
                    if (lid != 0 && ids.Contains(lid)) { owners.Add(kv.Key); break; }
                }
            }
        }
        catch (Exception e) { WarnOnce("give", "交易页货舱物品表护持失败: " + e.Message); }
        return owners;
    }

    private static void RebuildPostfix(State_Web_TradeUI state, State_Data_Item itemState)
    {
        try
        {
            if (!CabinetBasePlugin.IsActive || state == null || itemState == null) return;
            if (!TradeGateActive()) return;
            var giveOwners = GiveItemOwners(state);
            if (giveOwners.Count == 0) return;
            var ti = state.TabItems;
            if (ti == null) return;
            foreach (var o in giveOwners)
            {
                try
                {
                    if (ti.ContainsKey(o)) continue;
                    var list = State_Extensions_Item.GetItemDataList(itemState, o);
                    if (list != null) ti[o] = list;
                }
                catch { }
            }
        }
        catch { }
    }

    private static void WarnOnce(string key, string msg)
    {
        if (Warned.Add(key)) CabinetBasePlugin.Log?.LogWarning("[CabinetBase.TradeTabItems] " + msg);
    }
}
