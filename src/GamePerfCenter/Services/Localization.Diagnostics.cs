namespace GamePerfCenter.Services;

/// <summary>界面词表：只读诊断。中文为键，英文为值。</summary>
public static partial class Localization
{
    private static void AddEnglishDiagnostics(Dictionary<string, string> map)
    {
        // 诊断页
        map["尚未导出"] = "Not exported yet";
        map["导出的报告会保存在 diagnostics 目录"] = "Reports are saved in the diagnostics folder";
        map["还没有诊断结果"] = "No diagnostics yet";
        map["运行一次诊断，确认当前系统的风险与可优化项。"] = "Run diagnostics to check risks and optimization opportunities.";
        map["打开诊断目录"] = "Open diagnostics folder";
        map["导出诊断包"] = "Export diagnostic bundle";
        map["导出报告"] = "Export report";
        map["重新诊断"] = "Run again";
        map["全部"] = "All";
        map["需关注"] = "Attention";
        map["正常"] = "Normal";
        map["注意"] = "Caution";
        map["警告"] = "Warning";
        map["信息"] = "Info";
        map["全部 {0}"] = "All {0}";
        map["需关注 {0}"] = "Attention {0}";
        map["正常 {0}"] = "Normal {0}";
        map["{0} 项警告 · {1} 项注意 · {2} 项正常"] = "{0} warnings · {1} cautions · {2} normal";
        map["{0} · {1}"] = "{0} · {1}";
        map["{0} 项需关注"] = "{0} need attention";
        map["{0} 项提示"] = "{0} advisories";
        map["{0} 项正常"] = "{0} normal";
        map["没有匹配的诊断项"] = "No matching diagnostics";
        map["正在执行诊断"] = "Running diagnostics";
        map["换个关键词，或切换到“全部”查看完整结果。"] = "Try another keyword, or switch to All to see the full results.";
        map["正在读取硬件、电源与服务状态，通常需要几秒。"] = "Reading hardware, power and service status; this usually takes a few seconds.";
        map["打开文件"] = "Open file";
        map["开始诊断"] = "Run diagnostics";
        map["搜索项目、值或说明"] = "Search items, values or descriptions";
        map["打包日志、配置与诊断文本，便于反馈问题"] = "Bundle logs, config and diagnostics for reporting";
    }
}
