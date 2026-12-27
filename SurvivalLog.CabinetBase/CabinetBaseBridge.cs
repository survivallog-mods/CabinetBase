using System;
using System.Collections.Generic;
using HarmonyLib;

namespace SurvivalLog.CabinetBase;

/// <summary>独立消息通道前缀（__CABBASE__:）：仅消费自身前缀，非己方消息一律放行，支持 Root 重载自愈。</summary>
internal static class CabinetBaseBridge
{
    private const string PrefixTag = "__CABBASE__:";
    private static bool _attempted;
    private static readonly HashSet<string> Warned = new();

    internal static bool Installed { get; private set; }

    internal static void Install()
    {
        if (_attempted) return;
        _attempted = true;
        try
        {
            var target = AccessTools.Method(
                typeof(Vuplex.WebView.Internal.BaseWebView),
                "HandleMessageEmitted",
                new[] { typeof(string) });
            if (target == null)
            {
                CabinetBasePlugin.Log?.LogWarning("[CabinetBase] HandleMessageEmitted 未找到，消息回退轮询");
                return;
            }
            var h = new Harmony("com.local.survivallog.cabinetbase.bridge");
            h.Patch(target, prefix: new HarmonyMethod(typeof(CabinetBaseBridge), nameof(HandleMessagePrefix)));
            Installed = true;
        }
        catch (Exception e)
        {
            CabinetBasePlugin.Log?.LogWarning("[CabinetBase] 消息桥安装失败: " + e.Message);
        }
    }

    private static bool HandleMessagePrefix(string __0)
    {
        if (string.IsNullOrEmpty(__0)) return true;
        bool own = __0.StartsWith(PrefixTag, StringComparison.Ordinal);
        try
        {
            if (!own)
            {
                if (__0.Length >= 2 && __0[0] == '1' && __0[1] == '\x1E')
                    CabinetBaseUi.OnRootReloaded();
                return true;
            }

            var body = __0.Substring(PrefixTag.Length);
            if (body.StartsWith("cmd:", StringComparison.Ordinal))
                CabinetBaseUi.EnqueueCommand(body.Substring(4));
            else if (body == "ready")
                CabinetBaseUi.OnBootstrapReady();
            return false;
        }
        catch (Exception e)
        {
            if (Warned.Add("prefix")) CabinetBasePlugin.Log?.LogWarning("[CabinetBase] 消息桥处理异常: " + e.Message);
            return !own;
        }
    }
}
