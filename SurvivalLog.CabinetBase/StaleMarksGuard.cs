using System;
using HarmonyLib;

namespace SurvivalLog.CabinetBase;

/// <summary>关页动作标记跳过（仅实证安全的 BackpackUI）：背包界面未打开时跳过 RA_UpdateItemActionMarks 全包重建。</summary>
internal static class StaleMarksGuard
{
    private static bool _installed;
    private static readonly Il2CppSystem.Type BackpackType =
        Il2CppInterop.Runtime.Il2CppType.From(typeof(GameCore.HotUpdate.ReduxUI.WebUI_BackpackUI));

    internal static void Install()
    {
        if (_installed) return;
        try
        {
            var m = AccessTools.Method(typeof(GameCore.HotUpdate.ReduxUI.Reducer_Web_BackpackUI),
                "RA_UpdateItemActionMarks");
            if (m == null) return;
            var h = new Harmony("com.local.survivallog.cabinetbase.stalemarks");
            h.Patch(m, prefix: new HarmonyMethod(typeof(StaleMarksGuard), nameof(Skip)));
            _installed = true;
            CabinetBasePlugin.Log?.LogInfo("[CabinetBase.关页标记] BackpackUI 关页动作标记守卫已挂");
        }
        catch (Exception e)
        {
            CabinetBasePlugin.Log?.LogWarning("[CabinetBase.关页标记] 安装失败: " + e.Message);
        }
    }

    private static bool Skip()
    {
        if (!CabinetBasePlugin.IsActive) return true;
        try
        {
            var rus = CabinetCatalog.ReduxUi();
            return rus != null && rus.IsUIActive(BackpackType);
        }
        catch { return true; }
    }
}
