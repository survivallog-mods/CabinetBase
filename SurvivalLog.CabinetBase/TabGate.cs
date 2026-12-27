using System;
using System.Collections.Generic;
using GameCore.HotUpdate;
using GameCore.HotUpdate.ReduxUI;
using Il2CppInterop.Runtime;

namespace SurvivalLog.CabinetBase;

/// <summary>
/// 场景标签状态层过滤（DroneHub / Shredder / Compressor / GreenhouseBuild / HusbandryUpgrade / Trade）：
/// - 场景留空（IsOfficialDefault）= 恢复官方默认：仅剔除由本 mod 白名单注入的额外家具与抽屉，保留全部原生页签；
/// - 场景非空 = 仅保留包含所选标签的柜子（Trade / DroneHub 运行时筛选下拉再取交集收窄）。
/// </summary>
internal static class TabGate
{
    internal sealed class TagCtx
    {
        public int MatTagId;
        private HashSet<int> _food;
        private HashSet<int> _catTags;

        private static readonly string[] CatIconKeys =
            { "material", "med", "daily", "fuel", "book", "fertilizer", "seed", "repair", "defense", "tool", "misc" };

        private static TagCtx _cached;

        public static void ResetCache() => _cached = null;

        public static TagCtx Build()
        {
            if (_cached != null && _cached.MatTagId != 0) return _cached;
            var ctx = new TagCtx();
            try
            {
                var dict = SurvivalLog.ModShared.BagTable.Cm()?._Config_FurnitureTag_Dict;
                if (dict != null)
                {
                    var food = new HashSet<int>();
                    var cats = new HashSet<int>();
                    foreach (var pair in dict)
                    {
                        var t = pair.Value;
                        if (t == null) continue;
                        try
                        {
                            if (t.IconKey == "material") ctx.MatTagId = t.ID;
                            if (t.Dim >= 1 && t.Dim <= 4) food.Add(t.ID);
                            if (Array.IndexOf(CatIconKeys, t.IconKey) >= 0) cats.Add(t.ID);
                        }
                        catch { }
                    }
                    ctx._food = food;
                    ctx._catTags = cats;
                    if (ctx.MatTagId != 0) _cached = ctx;
                }
            }
            catch { }
            return ctx;
        }

        public bool IsFood(int tagId) => _food != null && _food.Contains(tagId);
        public bool IsCat(int tagId) => _catTags != null && _catTags.Contains(tagId);
    }

    internal static SceneTagMatcher.SceneRule SceneRuleOf(string sceneKey) =>
        SceneTagMatcher.Parse(CabinetBasePlugin.SceneRuleRaw(sceneKey));

    internal static bool JudgeInst(CabinetCatalog.ContainerInst inst, SceneTagMatcher.SceneRule rule,
        string runtimeSel, TagCtx ctx)
    {
        if (inst == null) return true;
        return SceneTagMatcher.Matches(rule, runtimeSel, inst.Kind, inst.IsMaterialRack, inst.TagIds,
            ctx != null ? ctx.IsFood : null, ctx != null ? ctx.IsCat : null, ctx?.MatTagId ?? 0);
    }

    internal static bool Judge(long ownerId, SceneTagMatcher.SceneRule rule, string runtimeSel, TagCtx ctx)
    {
        var inst = CabinetCatalog.FindContainer(ownerId);
        return inst == null || JudgeInst(inst, rule, runtimeSel, ctx);
    }

    /// <summary>官方默认模式（场景标签留空）：保留全部原生容器，仅剔除由本 mod 白名单注入的额外家具。</summary>
    internal static bool KeepOfficialOnly(long ownerId, int fallbackCfgId = 0)
    {
        int cfgId = CabinetCatalog.FindContainer(ownerId)?.ConfigId ?? fallbackCfgId;
        return cfgId == 0 || !CraftSourceInjector.WasAdded(cfgId);
    }

    internal static bool KeepByRule(long ownerId, int fallbackCfgId, SceneTagMatcher.SceneRule rule,
        string runtimeSel, TagCtx ctx) =>
        rule == null || rule.IsOfficialDefault
            ? KeepOfficialOnly(ownerId, fallbackCfgId)
            : Judge(ownerId, rule, runtimeSel, ctx);

    internal static int RemoveUndesired<T>(ObservableCollections.ObservableList<T> tabs,
        Func<T, long> ownerOf, long activeOwner, SceneTagMatcher.SceneRule rule,
        string runtimeSel, TagCtx ctx, HashSet<long> removedOwners = null)
    {
        if (rule == null || rule.IsOfficialDefault) return 0;
        int removed = 0;
        for (int i = tabs.Count - 1; i >= 0; i--)
        {
            long o = 0;
            try { o = ownerOf(tabs[i]); } catch { }
            if (o == 0 || o == activeOwner) continue;
            if (!Judge(o, rule, runtimeSel, ctx))
            {
                try { tabs.RemoveAt(i); removed++; removedOwners?.Add(o); } catch { }
            }
        }
        return removed;
    }

    internal static string GetFilter(string pageKey) => FilterStore.Get(pageKey);
    internal static void SaveFilter(string pageKey, string sel) => FilterStore.Save(pageKey, sel);
    internal static bool SelValid(string sel, out string normalized) => FilterStore.SelValid(sel, out normalized);

    internal static bool DrawerVisibleFor(string pageKey)
    {
        try
        {
            string sceneKey = pageKey switch
            {
                "trade" => "Trade",
                "dronehub" => "DroneHub",
                "shredder" => "Shredder",
                _ => null,
            };
            if (sceneKey == null) return false;
            var rule = SceneRuleOf(sceneKey);
            if (rule.IsOfficialDefault) return false;
            string sel = (pageKey == "trade" || pageKey == "dronehub") ? FilterStore.Get(pageKey) : null;
            return SceneTagMatcher.DrawerVisible(rule, sel, TagCtx.Build().MatTagId);
        }
        catch { return false; }
    }

    private static readonly Il2CppSystem.Type DroneHubType = Il2CppType.From(typeof(WebUI_DroneHub));
    private static readonly Il2CppSystem.Type ShredderType = Il2CppType.From(typeof(WebUI_Shredder));
    private static readonly Il2CppSystem.Type CompressorType = Il2CppType.From(typeof(WebUI_Compressor));
    private static readonly Il2CppSystem.Type GreenhouseType = Il2CppType.From(typeof(WebUI_GreenhouseBuild));
    private static readonly Il2CppSystem.Type HusbandryUpgradeType = Il2CppType.From(typeof(WebUI_HusbandryUpgrade));
    private static readonly Il2CppSystem.Type TradeType = Il2CppType.From(typeof(WebUI_TradeUI));

    private static bool _openHooksInstalled;
    private static readonly HashSet<string> Warned = new();

    private sealed class FlipWin { public bool WasActive; public int Frames; }
    private static readonly Dictionary<string, FlipWin> FlipWins = new();

    private static readonly Dictionary<long, Data_Web_DroneHub_BagTab> DroneSeen = new();
    private static bool _droneWasActive;

    internal static void InstallOpenHooks()
    {
        if (_openHooksInstalled) return;
        try
        {
            var h = new HarmonyLib.Harmony("com.local.survivallog.cabinetbase.tabgateopen");
            var m = HarmonyLib.AccessTools.Method(typeof(Reducer_Web_HusbandryUpgrade), "RA_Open");
            if (m != null)
            {
                h.Patch(m, prefix: new HarmonyLib.HarmonyMethod(typeof(TabGate), nameof(OnHusbandryUpgradeOpenPrefix)));
                _openHooksInstalled = true;
                CabinetBasePlugin.Log?.LogInfo("[CabinetBase.TabGate] 饲养升级开页预筛钩已挂");
            }
        }
        catch (Exception e) { WarnOnce("openhook:hu", "饲养升级开页预筛钩安装失败: " + e.Message); }
    }

    private static void OnHusbandryUpgradeOpenPrefix(Ac_HusbandryUpgrade_Open __0)
    {
        try
        {
            if (!CabinetBasePlugin.IsActive) return;
            var rule = SceneRuleOf("HusbandryUpgrade");
            if (rule.IsOfficialDefault && !CraftSourceInjector.HasAdded) return;
            var bags = __0?.CabinetBags;
            if (bags == null || bags.Count == 0) return;
            var cfgIds = __0.CabinetConfigIds;
            if (CabinetCatalog.NeedsRefresh()) CabinetCatalog.RefreshHomeInstances();
            var ctx = rule.IsOfficialDefault ? null : TagCtx.Build();
            for (int i = bags.Count - 1; i >= 0; i--)
            {
                long ownerId = 0; try { ownerId = bags[i]?.OwnerId ?? 0; } catch { }
                int cfgId = 0;
                if (cfgIds != null && i < cfgIds.Count) try { cfgId = cfgIds[i]; } catch { }
                if (ownerId == 0 || KeepByRule(ownerId, cfgId, rule, null, ctx)) continue;
                try
                {
                    bags.RemoveAt(i);
                    if (cfgIds != null && i < cfgIds.Count) cfgIds.RemoveAt(i);
                }
                catch { }
            }
        }
        catch (Exception e) { WarnOnce("openhook:hu:run", "饲养升级开页预筛异常: " + e.Message); }
    }

    internal static void FastPoll()
    {
        if (!CabinetBasePlugin.IsActive) return;
        try
        {
            var rus = CabinetCatalog.ReduxUi();
            if (rus == null) return;
            FastOne(rus, DroneHubType, "dronehub", PollDroneHub);
            FastOne(rus, ShredderType, "shredder", PollShredder);
            FastOne(rus, CompressorType, "compressor", PollCompressor);
            FastOne(rus, GreenhouseType, "greenhouse", PollGreenhouse);
            FastOne(rus, HusbandryUpgradeType, "husbandryupgrade", PollHusbandryUpgrade);
            FastOne(rus, TradeType, "trade", TradeTabItemsFix.PollTrade);
        }
        catch (Exception e) { WarnOnce("fastpoll", "视图瞬帧对账异常: " + e.Message); }
    }

    internal static void PollImmediate(string pageKey)
    {
        if (!CabinetBasePlugin.IsActive) return;
        try
        {
            var rus = CabinetCatalog.ReduxUi();
            if (rus == null) return;
            if (string.Equals(pageKey, "dronehub", StringComparison.OrdinalIgnoreCase)) PollDroneHub(rus);
            else if (string.Equals(pageKey, "trade", StringComparison.OrdinalIgnoreCase)) TradeTabItemsFix.PollTrade(rus);
            else PollAll();
        }
        catch (Exception e) { WarnOnce("imm:" + pageKey, "即时对账异常: " + e.Message); }
    }

    internal static void PollAll()
    {
        if (!CabinetBasePlugin.IsActive) return;
        try
        {
            var rus = CabinetCatalog.ReduxUi();
            if (rus == null) return;
            PollDroneHub(rus);
            PollShredder(rus);
            PollCompressor(rus);
            PollGreenhouse(rus);
            PollHusbandryUpgrade(rus);
            TradeTabItemsFix.PollTrade(rus);
        }
        catch (Exception e) { WarnOnce("poll", "视图对账轮询异常: " + e.Message); }
    }

    private static void FastOne(ReduxUISystem rus, Il2CppSystem.Type t, string key, Action<ReduxUISystem> poll)
    {
        if (!FlipWins.TryGetValue(key, out var f)) FlipWins[key] = f = new FlipWin();
        if (!SafeActive(rus, t)) { f.WasActive = false; f.Frames = 0; return; }
        if (!f.WasActive) { f.WasActive = true; f.Frames = 20; }
        if (f.Frames > 0) { f.Frames--; poll(rus); }
    }

    private static void PollDroneHub(ReduxUISystem rus)
    {
        try
        {
            if (!SafeActive(rus, DroneHubType))
            {
                if (_droneWasActive) { _droneWasActive = false; DroneSeen.Clear(); CabinetBaseUi.ResetDroneTabsCache(); }
                return;
            }
            _droneWasActive = true;
            var st = rus.GetStateByUI(DroneHubType)?.TryCast<State_Web_DroneHub>();
            var tabs = st?.BagTabs;
            if (tabs == null || (tabs.Count == 0 && DroneSeen.Count == 0)) return;

            long active = 0; try { active = st.BagOwnerId?.Value ?? 0; } catch { }
            var rule = SceneRuleOf("DroneHub");
            string sel = rule.IsOfficialDefault ? null : FilterStore.Get("dronehub");
            var ctx = rule.IsOfficialDefault ? null : TagCtx.Build();
            long drawerOwner = 0; try { drawerOwner = WorkbenchDrawerConfig.DrawerOwnerId; } catch { }

            for (int i = 0; i < tabs.Count; i++)
            {
                long o = 0; try { o = tabs[i]?.OwnerId?.Value ?? 0; } catch { }
                if (o != 0 && !DroneSeen.ContainsKey(o)) DroneSeen[o] = tabs[i];
            }

            var want = new HashSet<long>();
            foreach (var kv in DroneSeen)
            {
                long o = kv.Key;
                bool keep = o == active
                    || (drawerOwner != 0 && o == drawerOwner
                        ? SceneTagMatcher.DrawerVisible(rule, sel, ctx?.MatTagId ?? 0)
                        : KeepByRule(o, 0, rule, sel, ctx));
                if (keep) want.Add(o);
            }

            int removed = 0;
            for (int i = tabs.Count - 1; i >= 0; i--)
            {
                long o = 0; try { o = tabs[i]?.OwnerId?.Value ?? 0; } catch { }
                if (o != 0 && !want.Contains(o)) { try { tabs.RemoveAt(i); removed++; } catch { } }
            }
            int added = 0;
            foreach (var kv in DroneSeen)
            {
                if (!want.Contains(kv.Key)) continue;
                bool has = false;
                for (int i = 0; i < tabs.Count; i++) { try { if ((tabs[i]?.OwnerId?.Value ?? 0) == kv.Key) { has = true; break; } } catch { } }
                if (!has) { try { tabs.Add(kv.Value); added++; } catch { } }
            }
            for (int i = 0; i < tabs.Count; i++) { try { tabs[i].Index = i; } catch { } }

            if (removed > 0 || added > 0)
            {
                CabinetBaseUi.PushDroneTabs(tabs);
                try { Ac_DroneHub_RefreshBag.SendAction(); } catch { }
            }
        }
        catch (Exception e) { WarnOnce("dronehub", "调度机队视图对账异常: " + e.Message); }
    }

    private static void ReconcileCart<T>(ReduxUISystem rus, Il2CppSystem.Type uiType,
        ObservableCollections.ObservableList<T> tabs, string sceneKey,
        Func<T, long> ownerOf, Func<T, int> cfgIdOf, Action<T, int> setIndex, Func<int> getActive, Action<int> setActive,
        bool checkDrawer = false)
    {
        var rule = SceneRuleOf(sceneKey);
        if (rule.IsOfficialDefault && !CraftSourceInjector.HasAdded && !checkDrawer) return;
        int active = 0; try { active = getActive(); } catch { }
        long activeOwner = (active >= 0 && active < tabs.Count) ? SafeOwner(tabs[active], ownerOf) : 0;
        var ctx = rule.IsOfficialDefault ? null : TagCtx.Build();
        long drawerOwner = 0;
        if (checkDrawer) try { drawerOwner = WorkbenchDrawerConfig.DrawerOwnerId; } catch { }

        int removed = 0;
        for (int i = tabs.Count - 1; i >= 0; i--)
        {
            long o = SafeOwner(tabs[i], ownerOf);
            if (o == 0 || o == activeOwner) continue;
            int cfgId = 0;
            if (cfgIdOf != null) try { cfgId = cfgIdOf(tabs[i]); } catch { }
            bool keep = checkDrawer && drawerOwner != 0 && o == drawerOwner
                ? SceneTagMatcher.DrawerVisible(rule, null, ctx?.MatTagId ?? 0)
                : KeepByRule(o, cfgId, rule, null, ctx);
            if (!keep) { try { tabs.RemoveAt(i); removed++; } catch { } }
        }
        if (removed == 0) return;

        for (int i = 0; i < tabs.Count; i++) { try { setIndex(tabs[i], i); } catch { } }
        if (activeOwner != 0)
        {
            for (int i = 0; i < tabs.Count; i++)
            {
                if (SafeOwner(tabs[i], ownerOf) == activeOwner)
                {
                    if (active != i) { try { setActive(i); } catch { } }
                    break;
                }
            }
        }
        TabInjector.Repush(rus, uiType);
    }

    private static void PollShredder(ReduxUISystem rus)
    {
        if (!SafeActive(rus, ShredderType)) return;
        var st = rus.GetStateByUI(ShredderType)?.TryCast<State_Web_Shredder>();
        var tabs = st?.CartTabs;
        if (tabs == null || tabs.Count == 0) return;
        ReconcileCart(rus, ShredderType, tabs, "Shredder",
            t => t?.OwnerId?.Value ?? 0, t => t?.FurnitureConfigId ?? 0,
            (t, i) => { if (t != null) t.Index = i; },
            () => st.ActiveTab?.Value ?? 0, v => { st.ActiveTab.Value = v; }, checkDrawer: true);
    }

    private static void PollCompressor(ReduxUISystem rus)
    {
        if (!SafeActive(rus, CompressorType)) return;
        var st = rus.GetStateByUI(CompressorType)?.TryCast<State_Web_Compressor>();
        var tabs = st?.CartTabs;
        if (tabs == null || tabs.Count == 0) return;
        ReconcileCart(rus, CompressorType, tabs, "Compressor",
            t => t?.OwnerId?.Value ?? 0, null,
            (t, i) => { if (t != null) t.Index = i; },
            () => st.ActiveTab?.Value ?? 0, v => { st.ActiveTab.Value = v; });
    }

    private static void PollGreenhouse(ReduxUISystem rus)
    {
        if (!SafeActive(rus, GreenhouseType)) return;
        var st = rus.GetStateByUI(GreenhouseType)?.TryCast<State_Web_GreenhouseBuild>();
        var tabs = st?.CartTabs;
        if (tabs == null || tabs.Count == 0) return;
        ReconcileCart(rus, GreenhouseType, tabs, "GreenhouseBuild",
            t => t?.OwnerId?.Value ?? 0, null,
            (t, i) => { if (t != null) t.Index = i; },
            () => st.ActiveTab?.Value ?? 0, v => { st.ActiveTab.Value = v; });
    }

    private static void PollHusbandryUpgrade(ReduxUISystem rus)
    {
        if (!SafeActive(rus, HusbandryUpgradeType)) return;
        var st = rus.GetStateByUI(HusbandryUpgradeType)?.TryCast<State_Web_HusbandryUpgrade>();
        var tabs = st?.CartTabs;
        if (tabs == null || tabs.Count == 0) return;
        ReconcileCart(rus, HusbandryUpgradeType, tabs, "HusbandryUpgrade",
            t => t?.OwnerId?.Value ?? 0, null,
            (t, i) => { if (t != null) t.Index = i; },
            () => st.ActiveTab?.Value ?? 0, v => { st.ActiveTab.Value = v; });
    }

    private static long SafeOwner<T>(T item, Func<T, long> ownerOf)
    {
        try { return ownerOf(item); } catch { return 0; }
    }

    private static bool SafeActive(ReduxUISystem rus, Il2CppSystem.Type t)
    {
        try { return rus.IsUIActive(t); } catch { return false; }
    }

    private static void WarnOnce(string key, string msg)
    {
        if (Warned.Add(key)) CabinetBasePlugin.Log?.LogWarning("[CabinetBase.TabGate] " + msg);
    }
}
