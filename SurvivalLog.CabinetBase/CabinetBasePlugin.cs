using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using SurvivalLog.CabinetShared;
using SurvivalLog.ModShared;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SurvivalLog.CabinetBase;

[BepInPlugin(Guid, Name, Version)]
public sealed class CabinetBasePlugin : BasePlugin
{
    public const string Guid = "com.local.survivallog.cabinetbase";
    public const string Name = "CabinetBase";
    public const string Version = "1.0.0";

    private const string LegacyGuid = LegacyCfgReader.LegacyGuid;
    private const string ExpandScrollGuid = "com.local.survivallog.storageexpandscroll";
    private const string ExpandFreeGuid = "com.local.survivallog.storageexpandfree";

    internal static new ManualLogSource Log;

    internal static ConfigEntry<bool> Enabled;
    internal static ConfigEntry<string> IncludeFurnitureIds;
    internal static ConfigEntry<string> ExcludeFurnitureIds;
    internal static ConfigEntry<string> ExcludeBagIds;
    internal static ConfigEntry<bool> EnableMoveCoalescer;
    internal static ConfigEntry<bool> MigratedFromLegacy;

    internal static readonly Dictionary<string, ConfigEntry<string>> SceneRules = new(StringComparer.OrdinalIgnoreCase);

    internal static volatile bool Rerun = true;
    internal static volatile bool LegacyConflict;
    internal static volatile bool LegacyHeightNeedsExpand;

    internal static bool IsActive => Enabled != null && Enabled.Value && !LegacyConflict;

    private static readonly string[] CraftSourceScenes =
        { "ToolTable", "Shredder", "GreenhouseBuild", "HusbandryUpgrade", "Trade", "DroneHub" };

    private static readonly (string Key, string Label, string DefaultRule, string LegacyKey, string LegacyFood, string LegacyMat)[] SceneDefs =
    {
        ("Cooking",          "烹饪",       "1003,1013",                     "Scenario:View_Cooking",          "1003,1013",      "1012,1011"),
        ("Husbandry",        "饲养（禽舍/兽笼/鼠箱/鱼池）", "1001,1034",                     null,                             "1001,1034",      "1012,1011"),
        ("RatCage",          "老鼠笼",     "1001",                          "Scenario:View_RatCage",          "1001",           "1012,1011"),
        ("BrewPanel",        "酿酒桶",     "1001",                          "Scenario:View_BrewPanel",        "1001",           "1012,1011"),
        ("DyePanel",         "颜料桶",     "1001",                          "Scenario:View_DyePanel",         "1001",           "1012,1011"),
        ("Compressor",       "口粮压制机", "1001",                          "Scenario:View_Compressor",       "1001",           "1012,1011"),
        ("ToolTable",        "工作台",     "1012,1011,1013",                "Scenario:View_ToolTable",        "1001",           "1012,1011,1013"),
        ("Shredder",         "粉碎机",     "1012,1011",                     "Scenario:View_Shredder",         "1001",           "1012,1011"),
        ("GreenhouseBuild",  "温室工程台", "1012,1011",                     "Scenario:View_GreenhouseBuild",  "1001",           "1012,1011"),
        ("HusbandryUpgrade", "饲养升级",   "1012,1011",                     "Scenario:View_HusbandryUpgrade", "1001",           "1012,1011"),
        ("Trade",            "无人机交易", SceneTagMatcher.AllOfficialTags, "Scenario:View_Trade",            "1001",           "1012,1011"),
        ("DroneHub",         "调度机队",   SceneTagMatcher.AllOfficialTags, "Scenario:View_DroneHub",         "1001",           "1012,1011"),
    };

    public override void Load()
    {
        Log = base.Log;

        Enabled = Config.Bind("General", "Enabled", true, "总开关：关闭后对称撤销白名单注入并停止全部行为。");
        IncludeFurnitureIds = Config.Bind("Access", "IncludeFurnitureIds", "", "强制收录的家具 ConfigId（逗号分隔）。");
        ExcludeFurnitureIds = Config.Bind("Access", "ExcludeFurnitureIds",
            "313,80033,80164,80158,322,1026,42033,66196,330,384,389,9126,922,923,43001,43003",
            "排除的家具 ConfigId（逗号分隔，优先级最高）。");
        ExcludeBagIds = Config.Bind("Access", "ExcludeBagIds",
            "1008,1009,1014,1050,1060,1062,10001,10004,3001,110010,115002,115004,115006,5001,5002,5003,5004,5005,5006,5007,5008,5009,5011,5014,5015,5016,5017,5018,5019,5020,5021,5022,5023,5024,5026,5028,5030,5101,5102",
            "排除的 BagId（逗号分隔）。");
        EnableMoveCoalescer = Config.Bind("Perf", "EnableMoveCoalescer", true, "内部优化：批量搬运通知合并（重启生效）。");
        MigratedFromLegacy = Config.Bind("Internal", "MigratedFromLegacy", false, "内部标记：是否已完成旧版配置一次性迁移。");

        SceneRules.Clear();
        EventHandler reload = (object s, EventArgs e) => Rerun = true;
        foreach (var d in SceneDefs)
        {
            var entry = Config.Bind("Scene", d.Key, d.DefaultRule,
                $"{d.Label}可见柜子标签 ID（逗号分隔官方标签 ID；清空=恢复官方默认，选中后只显示含所选标签的柜子）。");
            entry.SettingChanged += reload;
            SceneRules[d.Key] = entry;
        }

        Enabled.SettingChanged += reload;
        IncludeFurnitureIds.SettingChanged += reload;
        ExcludeFurnitureIds.SettingChanged += reload;
        ExcludeBagIds.SettingChanged += reload;

        var legacyMap = ReadLegacyConfig();
        TryMigrateFromLegacy(legacyMap);
        RefreshEnvironmentStatus(legacyMap);

        CabinetBaseBridge.Install();
        if (!ClassInjector.IsTypeRegisteredInIl2Cpp<CabinetBaseTicker>())
            ClassInjector.RegisterTypeInIl2Cpp<CabinetBaseTicker>();
        var go = new GameObject("CabinetBase.Ticker");
        Object.DontDestroyOnLoad(go);
        go.AddComponent<CabinetBaseTicker>();

        WelcomeTip.Install(Log);

        if (!Enabled.Value || LegacyConflict)
        {
            Log.LogWarning($"[CabinetBase] 已待机（Enabled={Enabled.Value}, LegacyConflict={LegacyConflict}）");
            return;
        }

        InstallRuntimeHooks();
        Log.LogInfo("[CabinetBase] loaded v" + Version);
    }

    private static bool _hooksInstalled;
    internal static void InstallRuntimeHooks()
    {
        if (_hooksInstalled || !IsActive) return;
        _hooksInstalled = true;
        RefreshCoalescer.Install();
        TradeTabItemsFix.Install();
        TabInjector.InstallOpenHooks();
        TabGate.InstallOpenHooks();
        MoveNotifyCoalescer.Install();
        ItemChangeSignal.Install();
    }

    internal static string SceneRuleRaw(string sceneKey) =>
        SceneRules.TryGetValue(sceneKey, out var entry) ? entry.Value : "";

    internal static bool AnyCraftSourceSceneActive()
    {
        for (int i = 0; i < CraftSourceScenes.Length; i++)
            if (!SceneTagMatcher.Parse(SceneRuleRaw(CraftSourceScenes[i])).IsOfficialDefault)
                return true;
        return false;
    }

    internal static (string Id, string Level, string Title, string Body)? GetMainMenuNotice()
    {
        if (LegacyConflict)
            return ("legacy-conflict", "red",
                "检测到旧版「更好的储物系统」仍在运行",
                "基础·储物柜直达（CabinetBase）已自动待机以避免冲突。正确切换顺序：① 装好所需新包（暂不进档）→ ② 在 Mod 管理中心停用或卸载旧版「更好的储物系统」→ ③ 重启游戏后再读档。");
        if (LegacyHeightNeedsExpand)
            return ("legacy-height", "orange",
                "读档前提醒：原存档曾调整过柜子/背包高度",
                "检测到旧版配置开启过扩容高度，但当前未安装新的扩容包（扩容 A·固定列宽 或 扩容 B·自由尺寸）。直接读档可能导致超格物品掉在地上，建议先在 Mod 管理中心安装扩容包并重启后再读档。");
        return null;
    }

    private static Dictionary<string, string> ReadLegacyConfig()
    {
        var path = Path.Combine(Paths.ConfigPath, LegacyGuid + ".cfg");
        return LegacyCfgReader.ReadFile(path);
    }

    private void TryMigrateFromLegacy(Dictionary<string, string> legacy)
    {
        if (MigratedFromLegacy.Value || legacy == null || legacy.Count == 0) return;
        try
        {
            if (LegacyCfgReader.TryGetBool(legacy, "Perf:EnableMoveCoalescer", out var b4)) EnableMoveCoalescer.Value = b4;
            if (LegacyCfgReader.TryGetString(legacy, "Access:IncludeFurnitureIds", out var s1)) IncludeFurnitureIds.Value = s1;
            if (LegacyCfgReader.TryGetString(legacy, "Access:ExcludeFurnitureIds", out var s2)) ExcludeFurnitureIds.Value = s2;
            if (LegacyCfgReader.TryGetString(legacy, "Access:ExcludeBagIds", out var s3)) ExcludeBagIds.Value = s3;

            foreach (var d in SceneDefs)
            {
                if (d.LegacyKey == null) continue;
                if (LegacyCfgReader.TryGetString(legacy, d.LegacyKey, out var oldView))
                {
                    var converted = SceneTagMatcher.ConvertLegacyView(oldView, d.LegacyFood, d.LegacyMat);
                    if (converted != null) SceneRules[d.Key].Value = converted;
                }
            }
            MigratedFromLegacy.Value = true;
            Config.Save();
            Log.LogInfo("[CabinetBase] 已从旧版 CabinetEverywhere cfg 完成一次性只读迁移");
        }
        catch (Exception e) { Log.LogWarning("[CabinetBase] 旧版配置迁移异常: " + e.Message); }
    }

    internal static void RefreshEnvironmentStatus(Dictionary<string, string> legacy = null)
    {
        LegacyConflict = DetectLegacyPluginRunning();
        if (LegacyConflict)
        {
            LegacyHeightNeedsExpand = false;
            return;
        }
        legacy ??= ReadLegacyConfig();
        bool hasLegacyHeight = LegacyCfgReader.HasLegacyHeights(legacy);
        LegacyHeightNeedsExpand = hasLegacyHeight && !HasExpansionPluginLoaded();
    }

    private static bool DetectLegacyPluginRunning()
    {
        try
        {
            var plugins = IL2CPPChainloader.Instance?.Plugins;
            if (plugins == null || !plugins.TryGetValue(LegacyGuid, out var pi) || pi?.Instance == null)
                return false;
            if (pi.Instance is BasePlugin bp && bp.Config != null)
            {
                var def = new ConfigDefinition("General", "Enabled");
                if (bp.Config.ContainsKey(def) && bp.Config[def]?.BoxedValue is bool en)
                    return en;
            }
            return true;
        }
        catch { return false; }
    }

    private static bool HasExpansionPluginLoaded()
    {
        try
        {
            var plugins = IL2CPPChainloader.Instance?.Plugins;
            if (plugins == null) return false;
            return plugins.ContainsKey(ExpandScrollGuid) || plugins.ContainsKey(ExpandFreeGuid);
        }
        catch { return false; }
    }
}

internal sealed class CabinetBaseTicker : MonoBehaviour
{
    public CabinetBaseTicker(IntPtr ptr) : base(ptr) { }
    public CabinetBaseTicker() { }

    private float _fastCheck;
    private float _envCheck;
    private string _lastOpenPage;
    private GameCore.HotUpdate.Battle.Logic.BattleLogicWorld _lastWorld;

    public void Update()
    {
        try
        {
            _envCheck += Time.unscaledDeltaTime;
            if (_envCheck >= 2f)
            {
                _envCheck = 0f;
                CabinetBasePlugin.RefreshEnvironmentStatus();
            }

            if (!CabinetBasePlugin.IsActive)
            {
                CraftSourceInjector.RemoveAll();
                _fastCheck += Time.unscaledDeltaTime;
                if (_fastCheck >= 0.5f) { _fastCheck = 0f; CabinetBaseUi.Tick(); }
                return;
            }

            CabinetBasePlugin.InstallRuntimeHooks();
            RefreshCoalescer.Flush();

            var world = CabinetCatalog.World();
            if (!ReferenceEquals(world, _lastWorld))
            {
                _lastWorld = world;
                CabinetCatalog.ResetWorldCache();
                DrawerTabs.ResetWorldCache();
                ItemChangeSignal.ResetWorldCache();
                TabGate.TagCtx.ResetCache();
                if (world != null) CabinetBasePlugin.Rerun = true;
            }

            CabinetBaseUi.PumpFast();

            string openPage = CabinetCatalog.ActivePageCached();
            if (!string.Equals(openPage, _lastOpenPage, StringComparison.Ordinal))
            {
                if (_lastOpenPage == "BackpackUI") CabinetCatalog.MarkStale();
                _lastOpenPage = openPage;
                if (openPage != null && !CabinetBasePlugin.Rerun) SlowPass(false);
            }

            TabInjector.FastPoll();
            TabGate.FastPoll();
            DrawerTabs.FastPoll();
            TradeTabs.FastPoll();

            if (CabinetBasePlugin.Rerun)
            {
                if (!SlowPass(true)) return;
                CabinetBasePlugin.Rerun = false;
                TabInjector.PollAll();
                DrawerTabs.PollAll();
                TradeTabs.PollImmediate();
                ToolTablePruner.Poll();
                TabGate.PollAll();
                CabinetBaseUi.Tick();
            }

            _fastCheck += Time.unscaledDeltaTime;
            if (_fastCheck < 0.5f) return;
            _fastCheck = 0f;

            CabinetBaseUi.Tick();
            TabInjector.PollAll();
            DrawerTabs.PollAll();
            TradeTabs.PollAll();
            ToolTablePruner.Poll();
            TabGate.PollAll();
        }
        catch { }
    }

    private static bool SlowPass(bool full)
    {
        if (full)
        {
            var cfgIds = CabinetCatalog.RebuildConfigIds();
            if (cfgIds == null) return false;
            if (CabinetBasePlugin.AnyCraftSourceSceneActive()) CraftSourceInjector.Ensure(cfgIds);
            else CraftSourceInjector.RemoveAll();
        }
        if (!full && !CabinetCatalog.NeedsRefresh()) return true;
        CabinetCatalog.RefreshHomeInstances();
        return true;
    }
}
