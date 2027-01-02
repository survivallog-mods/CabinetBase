using System;
using System.Collections.Generic;
using GameCore.HotUpdate.ReduxUI;
using Il2CppInterop.Runtime;

namespace SurvivalLog.CabinetBase;

/// <summary>
/// 页签注入器：
/// - 烹饪 / 饲养 / 老鼠笼 / 酿酒桶 / 颜料桶（bag 族 5 页）+ 口粮压制机（cart 族）：
///   - 场景标签留空（IsOfficialDefault）= 恢复官方默认，不注入额外柜子，不删除官方原生页签；
///   - 场景标签非空 = 仅保留包含所选标签的柜子；
///   - 老鼠笼 / 酿酒桶 / 颜料桶若已被其他 mod（如 GlobalItemList）经 CabinetApi.ClaimPage 接管则自动退让。
/// </summary>
internal static class TabInjector
{
    internal sealed class UiSession
    {
        public readonly HashSet<long> Injected = new();
        public bool WasActive;
        public bool Pending;
    }

    private static readonly Dictionary<string, UiSession> Sessions = new();
    private static readonly HashSet<string> WarnedOnce = new();
    private static bool _openHooksInstalled;

    private static readonly Il2CppSystem.Type CookingType = Il2CppType.From(typeof(WebUI_Cooking));
    private static readonly Il2CppSystem.Type HusbandryType = Il2CppType.From(typeof(WebUI_Husbandry));
    private static readonly Il2CppSystem.Type RatCageType = Il2CppType.From(typeof(WebUI_RatCage));
    private static readonly Il2CppSystem.Type BrewType = Il2CppType.From(typeof(WebUI_Brew));
    private static readonly Il2CppSystem.Type DyeType = Il2CppType.From(typeof(WebUI_Dye));
    private static readonly Il2CppSystem.Type CompressorType = Il2CppType.From(typeof(WebUI_Compressor));

    internal static UiSession Session(string key) =>
        Sessions.TryGetValue(key, out var s) ? s : Sessions[key] = new UiSession();

    internal static IEnumerable<CabinetCatalog.ContainerInst> Injectable(SceneTagMatcher.SceneRule rule, TabGate.TagCtx ctx)
    {
        if (rule == null || rule.IsOfficialDefault) yield break;
        foreach (var c in CabinetCatalog.HomeInstances)
            if (TabGate.JudgeInst(c, rule, null, ctx)) yield return c;
        foreach (var c in CabinetCatalog.AllContainers)
            if (c.Kind == 'f' && TabGate.JudgeInst(c, rule, null, ctx)) yield return c;
    }

    internal static void InstallOpenHooks()
    {
        if (_openHooksInstalled) return;
        try
        {
            var h = new HarmonyLib.Harmony("com.local.survivallog.cabinetbase.tabopen");
            int patched = 0;
            patched += PatchOpen(h, typeof(Reducer_Web_Cooking), nameof(OnCookingOpenPostfix));
            patched += PatchOpen(h, typeof(Reducer_Web_Husbandry), nameof(OnHusbandryOpenPostfix));
            patched += PatchOpen(h, typeof(Reducer_Web_RatCage), nameof(OnRatCageOpenPostfix));
            patched += PatchOpen(h, typeof(Reducer_Web_Brew), nameof(OnBrewOpenPostfix));
            patched += PatchOpen(h, typeof(Reducer_Web_Dye), nameof(OnDyeOpenPostfix));
            _openHooksInstalled = patched > 0;
            CabinetBasePlugin.Log?.LogInfo($"[CabinetBase] 开页预注入钩已挂 {patched}/5（Cooking/Husbandry/RatCage/Brew/Dye）");
        }
        catch (Exception e) { WarnOnce("openhook", "开页预注入钩安装失败: " + e.Message); }
    }

    private static int PatchOpen(HarmonyLib.Harmony h, Type reducerType, string postfixName)
    {
        try
        {
            var m = HarmonyLib.AccessTools.Method(reducerType, "RA_Open");
            if (m == null) return 0;
            h.Patch(m, postfix: new HarmonyLib.HarmonyMethod(typeof(TabInjector), postfixName));
            return 1;
        }
        catch (Exception e)
        {
            WarnOnce("openhook:" + reducerType.Name, reducerType.Name + ".RA_Open 挂载失败: " + e.Message);
            return 0;
        }
    }

    private static void OnCookingOpenPostfix(State_Web_Cooking __result)
    {
        try
        {
            if (!CabinetBasePlugin.IsActive || __result == null) return;
            if (TabGate.SceneRuleOf("Cooking").IsOfficialDefault) return;
            EnsureFreshCatalog();
            InjectCookingState(__result, null, allowRepush: false);
        }
        catch (Exception e) { WarnOnce("openhook:cook", "烹饪开页预注入异常: " + e.Message); }
    }

    private static void OnHusbandryOpenPostfix(State_Web_Husbandry __result)
    {
        try
        {
            if (!CabinetBasePlugin.IsActive || __result == null) return;
            if (TabGate.SceneRuleOf("Husbandry").IsOfficialDefault) return;
            EnsureFreshCatalog();
            InjectHusbandryState(__result, null, allowRepush: false);
        }
        catch (Exception e) { WarnOnce("openhook:husb", "饲养开页预注入异常: " + e.Message); }
    }

    private static void OnRatCageOpenPostfix(State_Web_RatCage __result)
    {
        try
        {
            if (!CabinetBasePlugin.IsActive || __result == null || IsPageClaimed("RatCage")) return;
            if (TabGate.SceneRuleOf("RatCage").IsOfficialDefault) return;
            EnsureFreshCatalog();
            InjectRatCageState(__result, null, allowRepush: false);
        }
        catch (Exception e) { WarnOnce("openhook:rat", "老鼠笼开页预注入异常: " + e.Message); }
    }

    private static void OnBrewOpenPostfix(State_Web_Brew __result)
    {
        try
        {
            if (!CabinetBasePlugin.IsActive || __result == null || IsPageClaimed("BrewPanel")) return;
            if (TabGate.SceneRuleOf("BrewPanel").IsOfficialDefault) return;
            EnsureFreshCatalog();
            InjectBrewState(__result, null, allowRepush: false);
        }
        catch (Exception e) { WarnOnce("openhook:brew", "酿酒桶开页预注入异常: " + e.Message); }
    }

    private static void OnDyeOpenPostfix(State_Web_Dye __result)
    {
        try
        {
            if (!CabinetBasePlugin.IsActive || __result == null || IsPageClaimed("DyePanel")) return;
            if (TabGate.SceneRuleOf("DyePanel").IsOfficialDefault) return;
            EnsureFreshCatalog();
            InjectDyeState(__result, null, allowRepush: false);
        }
        catch (Exception e) { WarnOnce("openhook:dye", "颜料桶开页预注入异常: " + e.Message); }
    }

    internal static void FastPoll()
    {
        if (!CabinetBasePlugin.IsActive) return;
        try
        {
            var rus = CabinetCatalog.ReduxUi();
            if (rus == null) return;
            if (JustOpened(rus, CookingType, "cooking")) PollCooking(rus);
            if (JustOpened(rus, HusbandryType, "husbandry")) PollHusbandry(rus);
            if (!IsPageClaimed("RatCage") && JustOpened(rus, RatCageType, "ratcage")) PollRatCage(rus);
            if (!IsPageClaimed("BrewPanel") && JustOpened(rus, BrewType, "brew")) PollBrew(rus);
            if (!IsPageClaimed("DyePanel") && JustOpened(rus, DyeType, "dye")) PollDye(rus);
            if (JustOpened(rus, CompressorType, "compressor")) PollCompressorInject(rus);
        }
        catch (Exception e) { WarnOnce("fastpoll", "页签瞬帧注入异常: " + e.Message); }
    }

    internal static void PollAll()
    {
        if (!CabinetBasePlugin.IsActive) return;
        try
        {
            var rus = CabinetCatalog.ReduxUi();
            if (rus == null) return;
            PollCooking(rus);
            PollHusbandry(rus);
            if (!IsPageClaimed("RatCage")) PollRatCage(rus);
            if (!IsPageClaimed("BrewPanel")) PollBrew(rus);
            if (!IsPageClaimed("DyePanel")) PollDye(rus);
            PollCompressorInject(rus);
        }
        catch (Exception e) { WarnOnce("poll", "页签轮询异常: " + e.Message); }
    }

    private static bool IsPageClaimed(string pageKey) => CabinetApi.GetPageOwner(pageKey) != null;

    private static bool JustOpened(ReduxUISystem rus, Il2CppSystem.Type t, string key)
    {
        var s = Session(key);
        if (s.WasActive && !s.Pending) return false;
        return SafeActive(rus, t);
    }

    private static void PollCooking(ReduxUISystem rus)
    {
        var s = Session("cooking");
        if (!SafeActive(rus, CookingType)) { s.WasActive = false; s.Pending = false; return; }
        InjectCookingState(rus.GetStateByUI(CookingType)?.TryCast<State_Web_Cooking>(), rus, allowRepush: true);
    }

    private static void InjectCookingState(State_Web_Cooking st, ReduxUISystem rus, bool allowRepush)
    {
        var tabs = st?.BagTabs;
        long active = 0; try { active = st?.BagOwnerId?.Value ?? 0; } catch { }
        InjectBagTabs("烹饪", "cooking", "Cooking", CookingType, tabs, t => t?.OwnerId?.Value ?? 0, active,
            st?.BagMaxCols, st?.BagMaxRows, st?.BagCols?.Value ?? 0, st?.BagRows?.Value ?? 0, rus, allowRepush,
            (ownerId, name, index) =>
            {
                tabs.Add(new Data_Web_Cooking_BagTab
                {
                    Index = index,
                    OwnerId = new R3.ReactiveProperty<long>(ownerId),
                    Name = new R3.ReactiveProperty<string>(name),
                    Locked = new R3.ReactiveProperty<bool>(false),
                    LockText = new R3.ReactiveProperty<string>(""),
                    IsNew = new R3.ReactiveProperty<bool>(false),
                });
            });
    }

    private static void PollHusbandry(ReduxUISystem rus)
    {
        var s = Session("husbandry");
        if (!SafeActive(rus, HusbandryType)) { s.WasActive = false; s.Pending = false; return; }
        InjectHusbandryState(rus.GetStateByUI(HusbandryType)?.TryCast<State_Web_Husbandry>(), rus, allowRepush: true);
    }

    private static void InjectHusbandryState(State_Web_Husbandry st, ReduxUISystem rus, bool allowRepush)
    {
        var tabs = st?.BagTabs;
        long active = 0; try { active = st?.BagOwnerId?.Value ?? 0; } catch { }
        InjectBagTabs("饲养", "husbandry", "Husbandry", HusbandryType, tabs, t => t?.OwnerId?.Value ?? 0, active,
            st?.BagMaxCols, st?.BagMaxRows, st?.BagCols?.Value ?? 0, st?.BagRows?.Value ?? 0, rus, allowRepush,
            (ownerId, name, index) =>
            {
                tabs.Add(new Data_Web_Husbandry_BagTab
                {
                    Index = index,
                    OwnerId = new R3.ReactiveProperty<long>(ownerId),
                    Name = new R3.ReactiveProperty<string>(name),
                    Locked = new R3.ReactiveProperty<bool>(false),
                });
            });
    }

    private static void PollRatCage(ReduxUISystem rus)
    {
        var s = Session("ratcage");
        if (!SafeActive(rus, RatCageType)) { s.WasActive = false; s.Pending = false; return; }
        InjectRatCageState(rus.GetStateByUI(RatCageType)?.TryCast<State_Web_RatCage>(), rus, allowRepush: true);
    }

    private static void InjectRatCageState(State_Web_RatCage st, ReduxUISystem rus, bool allowRepush)
    {
        var tabs = st?.BagTabs;
        long active = 0; try { active = st?.BagOwnerId?.Value ?? 0; } catch { }
        InjectBagTabs("老鼠笼", "ratcage", "RatCage", RatCageType, tabs, t => t?.OwnerId?.Value ?? 0, active,
            st?.BagMaxCols, st?.BagMaxRows, st?.BagCols?.Value ?? 0, st?.BagRows?.Value ?? 0, rus, allowRepush,
            (ownerId, name, index) =>
            {
                tabs.Add(new Data_Web_RatCage_BagTab
                {
                    Index = index,
                    OwnerId = new R3.ReactiveProperty<long>(ownerId),
                    Name = new R3.ReactiveProperty<string>(name),
                    Locked = new R3.ReactiveProperty<bool>(false),
                });
            });
    }

    private static void PollBrew(ReduxUISystem rus)
    {
        var s = Session("brew");
        if (!SafeActive(rus, BrewType)) { s.WasActive = false; s.Pending = false; return; }
        InjectBrewState(rus.GetStateByUI(BrewType)?.TryCast<State_Web_Brew>(), rus, allowRepush: true);
    }

    private static void InjectBrewState(State_Web_Brew st, ReduxUISystem rus, bool allowRepush)
    {
        var tabs = st?.BagTabs;
        long active = 0; try { active = st?.BagOwnerId?.Value ?? 0; } catch { }
        InjectBagTabs("酿酒桶", "brew", "BrewPanel", BrewType, tabs, t => t?.OwnerId?.Value ?? 0, active,
            st?.BagMaxCols, st?.BagMaxRows, st?.BagCols?.Value ?? 0, st?.BagRows?.Value ?? 0, rus, allowRepush,
            (ownerId, name, index) =>
            {
                tabs.Add(new Data_Web_Brew_BagTab
                {
                    Index = index,
                    OwnerId = new R3.ReactiveProperty<long>(ownerId),
                    Name = new R3.ReactiveProperty<string>(name),
                    Locked = new R3.ReactiveProperty<bool>(false),
                });
            });
    }

    private static void PollDye(ReduxUISystem rus)
    {
        var s = Session("dye");
        if (!SafeActive(rus, DyeType)) { s.WasActive = false; s.Pending = false; return; }
        InjectDyeState(rus.GetStateByUI(DyeType)?.TryCast<State_Web_Dye>(), rus, allowRepush: true);
    }

    private static void InjectDyeState(State_Web_Dye st, ReduxUISystem rus, bool allowRepush)
    {
        var tabs = st?.BagTabs;
        long active = 0; try { active = st?.BagOwnerId?.Value ?? 0; } catch { }
        InjectBagTabs("颜料桶", "dye", "DyePanel", DyeType, tabs, t => t?.OwnerId?.Value ?? 0, active,
            null, null, 0, 0, rus, allowRepush,
            (ownerId, name, index) =>
            {
                tabs.Add(new Data_Web_Dye_BagTab
                {
                    Index = index,
                    OwnerId = new R3.ReactiveProperty<long>(ownerId),
                    Name = new R3.ReactiveProperty<string>(name),
                    Locked = new R3.ReactiveProperty<bool>(false),
                });
            });
    }

    /// <summary>口粮压制机柜子页签注入（留空恢复官方默认）。</summary>
    private static void PollCompressorInject(ReduxUISystem rus)
    {
        var s = Session("compressor");
        if (!SafeActive(rus, CompressorType)) { s.WasActive = false; s.Pending = false; return; }
        if (!s.WasActive) { s.WasActive = true; s.Injected.Clear(); EnsureFreshCatalog(); }
        var st = rus.GetStateByUI(CompressorType)?.TryCast<State_Web_Compressor>();
        var tabs = st?.CartTabs;
        if (tabs == null || tabs.Count == 0) { s.Pending = true; return; }
        s.Pending = false;

        var rule = TabGate.SceneRuleOf("Compressor");
        if (rule.IsOfficialDefault)
        {
            if (s.Injected.Count == 0) return;
            int activeIdx = 0; try { activeIdx = st.ActiveTab?.Value ?? 0; } catch { }
            long activeOwner = (activeIdx >= 0 && activeIdx < tabs.Count) ? SafeOwner(tabs[activeIdx], t => t?.OwnerId?.Value ?? 0) : 0;
            int removed = RemoveSessionInjected(tabs, t => t?.OwnerId?.Value ?? 0, activeOwner, s);
            if (removed > 0)
            {
                for (int i = 0; i < tabs.Count; i++) { try { tabs[i].Index = i; } catch { } }
                TabSizeSync.SyncTabs(st.CartMaxCols, st.CartMaxRows,
                    st.CartCols?.Value ?? 0, st.CartRows?.Value ?? 0, false, tabs, t => t?.OwnerId?.Value ?? 0);
                Repush(rus, CompressorType);
            }
            return;
        }

        var ctx = TabGate.TagCtx.Build();
        var have = CollectOwners(tabs, t => t?.OwnerId?.Value ?? 0);
        int added = AddMissing("口粮压制机", s, have, tabs.Count, Injectable(rule, ctx),
            (ownerId, name, index) =>
            {
                tabs.Add(new Data_Web_Compressor_Tab
                {
                    Index = index,
                    OwnerId = new R3.ReactiveProperty<long>(ownerId),
                    Name = new R3.ReactiveProperty<string>(name),
                    IsNew = new R3.ReactiveProperty<bool>(false),
                    Locked = new R3.ReactiveProperty<bool>(false),
                });
            });
        if (added > 0)
        {
            for (int i = 0; i < tabs.Count; i++) { try { tabs[i].Index = i; } catch { } }
            TabSizeSync.SyncTabs(st.CartMaxCols, st.CartMaxRows,
                st.CartCols?.Value ?? 0, st.CartRows?.Value ?? 0, false, tabs, t => t?.OwnerId?.Value ?? 0);
            Repush(rus, CompressorType);
        }
    }

    private static void InjectBagTabs<T>(string uiName, string sessionKey, string sceneKey,
        Il2CppSystem.Type uiType, ObservableCollections.ObservableList<T> tabs,
        Func<T, long> ownerOf, long activeOwner,
        R3.ReactiveProperty<int> maxCols, R3.ReactiveProperty<int> maxRows, int curCols, int curRows,
        ReduxUISystem rus, bool allowRepush, Action<long, string, int> create)
    {
        var s = Session(sessionKey);
        if (!s.WasActive)
        {
            s.WasActive = true;
            s.Injected.Clear();
            EnsureFreshCatalog();
        }
        if (tabs == null || tabs.Count == 0) { s.Pending = true; return; }
        s.Pending = false;

        var rule = TabGate.SceneRuleOf(sceneKey);
        if (rule.IsOfficialDefault)
        {
            if (s.Injected.Count == 0) return;
            int removedDef = RemoveSessionInjected(tabs, ownerOf, activeOwner, s);
            if (removedDef > 0)
            {
                TabSizeSync.SyncTabs(maxCols, maxRows, curCols, curRows, false, tabs, ownerOf);
                if (allowRepush && rus != null) Repush(rus, uiType);
            }
            return;
        }

        var ctx = TabGate.TagCtx.Build();
        var have = CollectOwners(tabs, ownerOf);
        int added = AddMissing(uiName, s, have, tabs.Count, Injectable(rule, ctx), create);
        var removedOwners = new HashSet<long>();
        int removed = TabGate.RemoveUndesired(tabs, ownerOf, activeOwner, rule, null, ctx, removedOwners);
        foreach (var o in removedOwners) s.Injected.Remove(o);
        if (added > 0 || removed > 0)
        {
            TabSizeSync.SyncTabs(maxCols, maxRows, curCols, curRows, false, tabs, ownerOf);
            if (allowRepush && rus != null) Repush(rus, uiType);
        }
    }

    private static int RemoveSessionInjected<T>(ObservableCollections.ObservableList<T> tabs,
        Func<T, long> ownerOf, long activeOwner, UiSession s)
    {
        int removed = 0;
        for (int i = tabs.Count - 1; i >= 0; i--)
        {
            long o = SafeOwner(tabs[i], ownerOf);
            if (o == 0 || o == activeOwner || !s.Injected.Contains(o)) continue;
            try { tabs.RemoveAt(i); s.Injected.Remove(o); removed++; } catch { }
        }
        return removed;
    }

    internal static HashSet<long> CollectOwners<T>(ObservableCollections.ObservableList<T> tabs, Func<T, long> getOwner)
    {
        var set = new HashSet<long>();
        for (int i = 0; i < tabs.Count; i++)
        {
            long id = SafeOwner(tabs[i], getOwner);
            if (id != 0) set.Add(id);
        }
        return set;
    }

    internal static int AddMissing(string uiName, UiSession s, HashSet<long> have, int currentCount,
        IEnumerable<CabinetCatalog.ContainerInst> cabinets, Action<long, string, int> create)
    {
        int added = 0, index = currentCount;
        foreach (var c in cabinets)
        {
            if (have.Contains(c.OwnerId)) continue;
            try
            {
                create(c.OwnerId, c.Name, index++);
                s.Injected.Add(c.OwnerId);
                added++;
            }
            catch (Exception e)
            {
                WarnOnce("add_" + uiName + "_" + c.OwnerId, $"{uiName} 页签注入失败 ownerId={c.OwnerId}: {e.Message}");
            }
        }
        if (added > 0)
            CabinetBasePlugin.Log?.LogInfo($"[CabinetBase] {uiName} 注入 {added} 个柜子页签");
        return added;
    }

    internal static void Repush(ReduxUISystem rus, Il2CppSystem.Type uiType)
    {
        try
        {
            var layer = rus?.GetWebUILayer();
            WebUIVm vm = null;
            if (layer == null || !layer.GetWebUI(uiType, out vm) || vm == null) return;

            var cvm = vm.TryCast<WebUI_Cooking>();
            if (cvm?._BagMsg != null) { cvm._BagMsg.WaitForSend = true; vm.OnMsgChange(); return; }
            var hvm = vm.TryCast<WebUI_Husbandry>();
            if (hvm?._BagMsg != null) { hvm._BagMsg.WaitForSend = true; vm.OnMsgChange(); return; }
            var rvm = vm.TryCast<WebUI_RatCage>();
            if (rvm?._BagMsg != null) { rvm._BagMsg.WaitForSend = true; vm.OnMsgChange(); return; }
            var bvm = vm.TryCast<WebUI_Brew>();
            if (bvm?._BagMsg != null) { bvm._BagMsg.WaitForSend = true; vm.OnMsgChange(); return; }
            var dvm = vm.TryCast<WebUI_Dye>();
            if (dvm?._BagMsg != null) { dvm._BagMsg.WaitForSend = true; vm.OnMsgChange(); return; }
            var huvm = vm.TryCast<WebUI_HusbandryUpgrade>();
            if (huvm?._BagMsg != null) { huvm._BagMsg.WaitForSend = true; vm.OnMsgChange(); return; }

            vm.MarkAllMsgDirty();
            vm.OnMsgChange();
        }
        catch (Exception e) { WarnOnce("repush", "UI 重推失败: " + e.Message); }
    }

    private static long SafeOwner<T>(T item, Func<T, long> ownerOf)
    {
        try { return ownerOf(item); } catch { return 0; }
    }

    private static void EnsureFreshCatalog()
    {
        if (CabinetCatalog.NeedsRefresh()) CabinetCatalog.RefreshHomeInstances();
    }

    private static bool SafeActive(ReduxUISystem rus, Il2CppSystem.Type t)
    {
        try { return rus.IsUIActive(t); } catch { return false; }
    }

    private static void WarnOnce(string key, string msg)
    {
        if (WarnedOnce.Add(key)) CabinetBasePlugin.Log?.LogWarning("[CabinetBase.TabInjector] " + msg);
    }
}
