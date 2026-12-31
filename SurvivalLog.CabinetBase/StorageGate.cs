using System.Collections.Generic;

namespace SurvivalLog.CabinetBase;

/// <summary>
/// 柜子判定两道门（纯托管零游戏依赖）：
/// ① 官方储物包标记 Config_Bag.UseOwnerName（!=0 为储物包，材料架包显式放行）；
/// ② 官方功能组件名单（排除调酒台/酿酒桶/垃圾桶等功能家具，未登记组件按按钮集裁决）。
/// </summary>
internal static class StorageGate
{
    internal static bool IsStorageBag(int? useOwnerName, bool rackExempt) => rackExempt || useOwnerName != 0;

    private static readonly HashSet<string> StorageCompNames = new()
    {
        "BagComponent", "TransformComponent", "FsmComponent", "BagStateComponent", "RatVisitComponent",
        "SlotComponent", "BuffComponent", "FurnitureFuncCDComponent", "FurnitureDurabilityComponent", "FurnitureTagComponent",
    };

    private static readonly HashSet<string> FunctionalCompNames = new()
    {
        "AquariumComponent", "BartendComponent", "BrewComponent", "BuildShopComponent", "CompressorComponent", "CookingComponent",
        "DroneHubComponent", "DroneTripComponent", "DyeComponent", "FeedMillComponent", "GeneratorFuelComponent",
        "HusbandryComponent", "MusicPlayerComponent", "PlantComponent", "RatCageComponent", "RobotDockComponent",
        "ShopComponent", "ShredderComponent", "SignalStationComponent", "TowerDeviceComponent", "TrashCanComponent", "VaseComponent",
    };

    internal const string RackCompName = "MaterialRackComponent";

    private static readonly HashSet<int> StorageFuncIds = new()
    {
        1, 5, 215, 1101, 1721, 1726, 2006, 2133, 6, 213, 1722, 1723, 307, 318, 319, 404, 80052, 1650,
        1501, 1502, 1505, 1601, 1602, 1605, 248,
    };

    internal static bool HasFunctionalComp(IEnumerable<string> compNames, IEnumerable<int> funcs, out string unknown)
    {
        unknown = null;
        if (compNames != null)
            foreach (var n in compNames)
            {
                if (string.IsNullOrEmpty(n) || StorageCompNames.Contains(n) || n == RackCompName) continue;
                if (FunctionalCompNames.Contains(n)) return true;
                unknown ??= n;
            }
        return unknown != null && !IsStorageOnlyFuncs(funcs);
    }

    private static bool IsStorageOnlyFuncs(IEnumerable<int> funcs)
    {
        if (funcs == null) return true;
        foreach (var id in funcs)
            if (!StorageFuncIds.Contains(id)) return false;
        return true;
    }
}
