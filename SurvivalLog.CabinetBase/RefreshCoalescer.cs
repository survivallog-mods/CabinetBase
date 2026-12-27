using System;
using System.Reflection;
using HarmonyLib;

namespace SurvivalLog.CabinetBase;

/// <summary>工作台袋刷新帧尾合并：同帧多次 Ac_ToolTable_RefreshBag.SendAction 合并为下一帧一次补派。</summary>
internal static class RefreshCoalescer
{
    private static bool _installed;
    private static volatile bool _pending;
    private static bool _flushing;
    private static MethodBase _send;

    internal static void Install()
    {
        if (_installed) return;
        try
        {
            _send = AccessTools.Method(typeof(GameCore.HotUpdate.ReduxUI.Ac_ToolTable_RefreshBag),
                "SendAction", Type.EmptyTypes);
            if (_send == null)
            {
                CabinetBasePlugin.Log?.LogWarning("[CabinetBase.合并] Ac_ToolTable_RefreshBag.SendAction 未找到");
                return;
            }
            var h = new Harmony("com.local.survivallog.cabinetbase.coalesce");
            h.Patch(_send, prefix: new HarmonyMethod(typeof(RefreshCoalescer), nameof(SendPrefix)));
            _installed = true;
            CabinetBasePlugin.Log?.LogInfo("[CabinetBase.合并] 工作台袋刷新帧尾合并已挂");
        }
        catch (Exception e)
        {
            CabinetBasePlugin.Log?.LogWarning("[CabinetBase.合并] 安装失败: " + e.Message);
        }
    }

    private static bool SendPrefix()
    {
        if (!CabinetBasePlugin.IsActive) return true;
        if (_flushing) return true;
        _pending = true;
        return false;
    }

    internal static void Flush()
    {
        if (!_installed || !_pending) return;
        _pending = false;
        _flushing = true;
        try { _send.Invoke(null, null); }
        catch (Exception e) { CabinetBasePlugin.Log?.LogWarning("[CabinetBase.合并] 补派失败: " + e.Message); }
        finally { _flushing = false; }
    }
}
