using System;
using System.Collections.Generic;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using GameCore.HotUpdate.ReduxUI;
using Il2CppInterop.Runtime;
using SurvivalLog.ModShared;

namespace SurvivalLog.CabinetBase;

/// <summary>
/// 柜子目录发现（配置层）+ 家中容器统一扫描（运行时）+ 游戏状态访问辅助。
/// 产出 AllContainers（全部家中储物容器：柜子 c / 冰箱 f / 材料架 r + 门口塑料袋）
/// 与 HomeInstances（柜子子集，用于直达注入）。
/// </summary>
internal static class CabinetCatalog
{
    internal const int RackBagId = 110009;
    internal static readonly int[] DrawerBagIds = { 5010, 5012, 5013 };

    internal sealed class ContainerInst
    {
        public long OwnerId;
        public int ConfigId;
        public string Name;
        public char Kind;
        public int[] TagIds = Array.Empty<int>();
        public bool IsMaterialRack;
    }

    internal static HashSet<int> ConfigIds = new();
    internal static bool Stale;

    private static List<ContainerInst> _homeInstances = new();
    private static List<ContainerInst> _allContainers = new();
    private static int _lastAgentCount = -1;
    private static bool _instanceLogged;
    private static long _cachedBagOwner;
    private static int _sceneFrame = -1;
    private static string _activePageCached;
    private static readonly HashSet<string> WarnedOnce = new();

    internal static IReadOnlyList<ContainerInst> AllContainers => _allContainers;
    internal static IReadOnlyList<ContainerInst> HomeInstances => _homeInstances;

    private static readonly HashSet<int> NonStorageBagIds = new()
    {
        5001, 5002, 5003, 5004, 5005, 5006, 5011,
        5007, 5008, 5009, 5014, 5015, 5016, 5017, 5018, 5019, 5020, 5021, 5022, 115002, 115004,
        3001, 1050, 1008, 1009, 1060, 1062, 1014, 10001, 10004, 110010,
        5023, 5024, 5026,
        5025, 5031, 5032, 5029, 5100, 5103, 5127,
        5028, 5030, 5101, 5102, 115006,
    };

    private static readonly HashSet<int> NonStorageFurnitureIds = new()
    {
        66196,
        330, 384, 389, 9126,
        313, 80033, 80164, 80158, 322,
        1026, 42033,
        922, 923, 43001, 43003,
    };

    private static readonly (string Page, Il2CppSystem.Type UiType)[] TrackedPages =
    {
        ("BackpackUI", Il2CppType.From(typeof(WebUI_BackpackUI))),
        ("MaterialRack", Il2CppType.From(typeof(WebUI_MaterialRack))),
        ("Cooking", Il2CppType.From(typeof(WebUI_Cooking))),
        ("Husbandry", Il2CppType.From(typeof(WebUI_Husbandry))),
        ("RatCage", Il2CppType.From(typeof(WebUI_RatCage))),
        ("BrewPanel", Il2CppType.From(typeof(WebUI_Brew))),
        ("DyePanel", Il2CppType.From(typeof(WebUI_Dye))),
        ("Compressor", Il2CppType.From(typeof(WebUI_Compressor))),
        ("Shredder", Il2CppType.From(typeof(WebUI_Shredder))),
        ("GreenhouseBuild", Il2CppType.From(typeof(WebUI_GreenhouseBuild))),
        ("HusbandryUpgrade", Il2CppType.From(typeof(WebUI_HusbandryUpgrade))),
        ("ToolTable", Il2CppType.From(typeof(WebUI_ToolTable))),
        ("Trade", Il2CppType.From(typeof(WebUI_TradeUI))),
        ("DroneHub", Il2CppType.From(typeof(WebUI_DroneHub))),
    };

    internal static void MarkStale() => Stale = true;

    internal static void ResetWorldCache()
    {
        _cachedBagOwner = 0;
        _lastAgentCount = -1;
        Stale = true;
    }

    internal static int[] GetEffectiveExcludeBagIds()
    {
        var set = new HashSet<int>(NonStorageBagIds);
        foreach (var id in BagTable.ParseIds(CabinetBasePlugin.ExcludeBagIds?.Value)) set.Add(id);
        var arr = new int[set.Count];
        set.CopyTo(arr);
        Array.Sort(arr);
        return arr;
    }

    internal static int[] GetEffectiveExcludeFurnitureIds()
    {
        var set = new HashSet<int>(NonStorageFurnitureIds);
        foreach (var id in BagTable.ParseIds(CabinetBasePlugin.ExcludeFurnitureIds?.Value)) set.Add(id);
        var arr = new int[set.Count];
        set.CopyTo(arr);
        Array.Sort(arr);
        return arr;
    }

    internal static ReduxUISystem ReduxUi()
    {
        try { return BaseSingleton<ReduxUISystem>.IsInstanceCreated ? BaseSingleton<ReduxUISystem>.Instance : null; }
        catch { return null; }
    }

    internal static BattleLogicWorld World()
    {
        try { return BaseSingleton<BattleLogicWorld>.IsInstanceCreated ? BaseSingleton<BattleLogicWorld>.Instance : null; }
        catch { return null; }
    }

    internal static ItemManager ItemMgr()
    {
        try { return World()?._ItemManager; }
        catch { return null; }
    }

    internal static State_Data_Item ItemState()
    {
        try
        {
            var dataTree = ReduxUi()?.reduxStoreLayer?.dataTree;
            BaseReduxState raw = null;
            dataTree?.TryGetValue(Il2CppType.From(typeof(State_Data_Item)), out raw);
            return raw?.TryCast<State_Data_Item>();
        }
        catch { return null; }
    }

    internal static string ActivePageCached()
    {
        int f = UnityEngine.Time.frameCount;
        if (f == _sceneFrame) return _activePageCached;
        _sceneFrame = f;
        _activePageCached = null;
        var rus = ReduxUi();
        if (rus == null) return null;
        for (int i = 0; i < TrackedPages.Length; i++)
        {
            try
            {
                if (rus.IsUIActive(TrackedPages[i].UiType))
                {
                    _activePageCached = TrackedPages[i].Page;
                    return _activePageCached;
                }
            }
            catch { }
        }
        return null;
    }

    internal static long ResolveBagOwner()
    {
        try
        {
            var rus = ReduxUi();
            var dataTree = rus?.reduxStoreLayer?.dataTree;
            if (dataTree != null)
            {
                BaseReduxState raw = null;
                dataTree.TryGetValue(Il2CppType.From(typeof(State_Data_Player)), out raw);
                var ps = raw?.TryCast<State_Data_Player>();
                long pid = 0;
                try { pid = ps?.PlayerId ?? 0; } catch { }
                if (pid > 0) { _cachedBagOwner = pid; return pid; }
            }
            var lead = World()?._AgentManager?.GetLeadingRole();
            if (lead != null && lead.InstanceId > 0)
            {
                _cachedBagOwner = lead.InstanceId;
                return _cachedBagOwner;
            }
        }
        catch { }
        return _cachedBagOwner;
    }

    internal static ContainerInst FindContainer(long ownerId)
    {
        var list = _allContainers;
        for (int i = 0; i < list.Count; i++)
        {
            var c = list[i];
            if (c != null && c.OwnerId == ownerId) return c;
        }
        return null;
    }

    internal static bool NeedsRefresh()
    {
        if (Stale || _allContainers.Count == 0) return true;
        try
        {
            var list = World()?._AgentManager?.agentList;
            if (list == null) return false;
            return list.Count != _lastAgentCount;
        }
        catch { return true; }
    }

    internal static HashSet<int> RebuildConfigIds()
    {
        var cm = BagTable.Cm();
        var dict = BagTable.FurnDict(cm);
        if (dict == null || dict.Count == 0) return null;

        var result = new HashSet<int>();
        var excludeCfg = BagTable.ParseIds(CabinetBasePlugin.ExcludeFurnitureIds.Value);
        var includeCfg = BagTable.ParseIds(CabinetBasePlugin.IncludeFurnitureIds.Value);
        var excludeBag = BagTable.ParseIds(CabinetBasePlugin.ExcludeBagIds.Value);
        var bags = BagTable.BagDict(cm);

        foreach (var pair in dict)
        {
            var f = pair.Value;
            if (f == null) continue;
            int bagId;
            try { bagId = f.BagId; } catch { continue; }
            bool coldChain = IsFridge(f);
            bool want;
            if (includeCfg.Contains(pair.Key)) want = true;
            else if (excludeCfg.Contains(pair.Key) || NonStorageFurnitureIds.Contains(pair.Key)) want = false;
            else want = bagId > 0 && IsStorageBag(bags, bagId) && !coldChain
                        && !excludeBag.Contains(bagId) && !NonStorageBagIds.Contains(bagId);
            if (want) result.Add(pair.Key);
        }

        ConfigIds = result;
        return result;
    }

    internal static void RefreshHomeInstances()
    {
        try
        {
            var am = World()?._AgentManager;
            if (am == null) return;

            int mapId = am.GetHomeMapId();
            var agentList = am.agentList;
            if (agentList == null || agentList.Count == 0)
            {
                _allContainers = new List<ContainerInst>();
                _homeInstances = new List<ContainerInst>();
                _lastAgentCount = 0;
                Stale = false;
                return;
            }

            var cm = BagTable.Cm();
            var dict = BagTable.FurnDict(cm);
            var bags = BagTable.BagDict(cm);
            var excludeBagCfg = BagTable.ParseIds(CabinetBasePlugin.ExcludeBagIds.Value);
            var includeCfg = BagTable.ParseIds(CabinetBasePlugin.IncludeFurnitureIds.Value);
            var excludeFurnCfg = BagTable.ParseIds(CabinetBasePlugin.ExcludeFurnitureIds.Value);
            var all = new List<ContainerInst>();
            var fresh = new List<ContainerInst>();

            for (int i = 0; i < agentList.Count; i++)
            {
                Furniture furn = null;
                try { furn = agentList[i]?.TryCast<Furniture>(); } catch { }
                if (furn == null) continue;

                long ownerId; int cfgId;
                try { ownerId = furn.InstanceId; cfgId = furn.AgentConfigId; } catch { continue; }
                if (ownerId == 0) continue;

                Config_Furniture cfg = null;
                try { dict?.TryGetValue(cfgId, out cfg); } catch { }
                int bagId = 0;
                try { if (cfg != null) bagId = cfg.BagId; } catch { }
                bool forced = includeCfg.Contains(cfgId);
                if (bagId <= 0 || (!forced && (excludeBagCfg.Contains(bagId) || NonStorageBagIds.Contains(bagId)
                    || excludeFurnCfg.Contains(cfgId) || NonStorageFurnitureIds.Contains(cfgId)
                    || !IsStorageBag(bags, bagId))))
                    continue;

                int furnMap = 0;
                try { furnMap = furn.MapConfigId; } catch { }
                if (furnMap != mapId)
                {
                    bool isHome = false;
                    try { isHome = am.IsHomeMap(furnMap); } catch { }
                    if (!isHome) continue;
                }

                bool coldChain = IsFridge(cfg);
                bool rack = HasComponent(furn, typeof(MaterialRackComponent));
                if (!rack && !forced && HasFunctionalComp(furn, cfg, cfgId)) continue;
                char kind = rack ? 'r' : (coldChain ? 'f' : 'c');

                var inst = new ContainerInst
                {
                    OwnerId = ownerId,
                    ConfigId = cfgId,
                    Name = FurnNameSafe(dict, cfgId),
                    Kind = kind,
                    IsMaterialRack = rack,
                    TagIds = ReadTagIds(furn),
                };
                all.Add(inst);
                if (kind == 'c' && ConfigIds.Contains(cfgId)) fresh.Add(inst);
            }

            AppendDoorBoxes(all);

            int prevN = _homeInstances.Count;
            _homeInstances = fresh;
            _allContainers = all;
            if (prevN != fresh.Count || !_instanceLogged)
            {
                _instanceLogged = true;
                CabinetBasePlugin.Log?.LogInfo($"[CabinetBase] 家中容器 {all.Count} 个（柜子直达 {fresh.Count} 个）");
            }

            RepairBagCacheMirror(fresh, dict);
            _lastAgentCount = agentList.Count;
            Stale = false;
        }
        catch (Exception e) { WarnOnce("refresh", "家中容器枚举失败: " + e.Message); }
    }

    private static void AppendDoorBoxes(List<ContainerInst> all)
    {
        try
        {
            var boxCache = ItemState()?.BagCache;
            if (boxCache == null) return;
            int boxMax;
            try { boxMax = VehicleConfig.DoorBoxMaxCount; } catch { boxMax = 2; }
            for (int b = 0; b < boxMax; b++)
            {
                long boxOwner = 0;
                try { boxOwner = VehicleConfig.GetBoxOwnerId(b); } catch { }
                if (boxOwner <= 0) continue;
                int cur = 0;
                try { if (!boxCache.TryGetValue(boxOwner, out cur) || cur != VehicleConfig.DoorBoxBagId) continue; }
                catch { continue; }
                all.Add(new ContainerInst
                {
                    OwnerId = boxOwner,
                    ConfigId = 0,
                    Name = "购物塑料袋" + (b == 0 ? "①" : "②"),
                    Kind = 'c',
                });
            }
        }
        catch (Exception e) { WarnOnce("doorbox", "门口购物袋收录失败: " + e.Message); }
    }

    private static void RepairBagCacheMirror(List<ContainerInst> fresh,
        Il2CppSystem.Collections.Generic.Dictionary<int, Config_Furniture> dict)
    {
        try
        {
            var itemState = ItemState();
            var bagCache = itemState?.BagCache;
            var ownerCache = itemState?.OwnerCache;
            if (bagCache == null) return;
            int repaired = 0;
            foreach (var c in fresh)
            {
                bool inCache = false;
                try { inCache = bagCache.ContainsKey(c.OwnerId); } catch { }
                if (inCache) continue;
                int bagCfgId = 0;
                Config_Furniture fcfg = null;
                try { dict?.TryGetValue(c.ConfigId, out fcfg); } catch { }
                if (fcfg != null) try { bagCfgId = fcfg.BagId; } catch { }
                if (bagCfgId <= 0) continue;
                bagCache[c.OwnerId] = bagCfgId;
                if (ownerCache != null)
                {
                    bool hasOwner = false;
                    try { hasOwner = ownerCache.ContainsKey(c.OwnerId); } catch { }
                    if (!hasOwner)
                        ownerCache[c.OwnerId] = new Il2CppSystem.Collections.Generic.Dictionary<long, Data_Item>();
                }
                repaired++;
            }
            if (repaired > 0)
                CabinetBasePlugin.Log?.LogInfo($"[CabinetBase] 补全 {repaired} 个新柜子的 BagCache/OwnerCache 镜像");
        }
        catch (Exception e) { WarnOnce("mirror", "包镜像补全失败: " + e.Message); }
    }

    private static bool IsFridge(Config_Furniture cfg)
    {
        if (cfg == null) return false;
        try { return ItemManager.IsFridgeConfig(cfg); }
        catch
        {
            try { return cfg.IsElectrical && cfg.ElectricalType == 1 && cfg.ColdRate > 0f; }
            catch { return false; }
        }
    }

    private static bool IsStorageBag(Il2CppSystem.Collections.Generic.Dictionary<int, Config_Bag> bags, int bagId)
    {
        try
        {
            int? useOwnerName = null;
            if (bags != null && bags.TryGetValue(bagId, out var bag) && bag != null) useOwnerName = bag.UseOwnerName;
            return StorageGate.IsStorageBag(useOwnerName, bagId == RackBagId);
        }
        catch { return true; }
    }

    private static bool HasFunctionalComp(Furniture furn, Config_Furniture cfg, int cfgId)
    {
        try
        {
            var dict = furn.agentComponentDictionary;
            if (dict == null) return false;
            var names = new List<string>();
            foreach (var kv in dict)
            {
                string n = null;
                try { n = kv.Key?.Name; } catch { }
                names.Add(n);
            }
            var funcs = new List<int>();
            try { var fl = cfg?.FurnitureFunc; if (fl != null) for (int i = 0; i < fl.Count; i++) funcs.Add(fl[i]); } catch { }
            if (StorageGate.HasFunctionalComp(names, funcs, out var unknown)) return true;
            if (unknown != null)
                WarnOnce("comp:" + unknown, $"带包家具 {cfgId} 带未登记组件 {unknown}（按钮全为储物类，按柜子处理）");
            return false;
        }
        catch { return false; }
    }

    private static string FurnNameSafe(Il2CppSystem.Collections.Generic.Dictionary<int, Config_Furniture> dict, int cfgId)
    {
        try
        {
            Config_Furniture cfg = null;
            dict?.TryGetValue(cfgId, out cfg);
            return cfg != null ? BagTable.FurnName(cfg) : "?";
        }
        catch { return "?"; }
    }

    private static int[] ReadTagIds(Furniture furn)
    {
        try
        {
            var dict = furn.agentComponentDictionary;
            if (dict == null) return Array.Empty<int>();
            var raw = dict[Il2CppType.From(typeof(FurnitureTagComponent))];
            var comp = raw?.TryCast<FurnitureTagComponent>();
            var ids = comp?.TagIds;
            if (ids != null && ids.Count > 0)
            {
                var arr = new int[ids.Count];
                for (int i = 0; i < ids.Count; i++) arr[i] = ids[i];
                return arr;
            }
        }
        catch { }
        return Array.Empty<int>();
    }

    private static bool HasComponent(Furniture furn, Type type)
    {
        try
        {
            var dict = furn.agentComponentDictionary;
            return dict != null && dict[Il2CppType.From(type)] != null;
        }
        catch { return false; }
    }

    private static void WarnOnce(string key, string msg)
    {
        if (WarnedOnce.Add(key))
            CabinetBasePlugin.Log?.LogWarning("[CabinetBase] " + msg);
    }
}
