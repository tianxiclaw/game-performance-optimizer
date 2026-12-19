namespace GamePerfCenter.Services;

/// <summary>界面词表：运行日志。中文为键，英文为值。</summary>
public static partial class Localization
{
    private static void AddEnglishLog(Dictionary<string, string> map)
    {
        // 日志
        map["等待日志..."] = "Waiting for log...";
        map["打开日志目录"] = "Open log folder";
        map["清理日志"] = "Clear logs";
        map["复制当前视图"] = "Copy current view";
        map["搜索日志内容"] = "Search logs";
        map["暂无日志。执行优化、恢复或诊断后会在此显示引擎输出。"] = "No logs yet. Engine output appears here after optimize, restore or diagnostics.";
        map["删除本机运行日志，不影响备份与优化记录"] = "Delete local logs; backups and optimization records are kept";
        map["仅看失败"] = "Failures only";
        map["自动刷新"] = "Auto refresh";
        // 运行日志
        map["{0} KB · 更新于 {1}"] = "{0} KB · updated {1}";
        map["每 3 秒刷新"] = "Refreshes every 3 seconds";
        map["已暂停自动刷新"] = "Auto-refresh paused";
        map["读取日志失败：{0}"] = "Could not read the log: {0}";
        map["清理运行日志？"] = "Clear the runtime log?";
        map["将删除 data 目录下的 winui.log 与 winui.log.1，清理后无法恢复。备份、游戏库与优化记录不受影响。"] = "This deletes winui.log and winui.log.1 in the data folder and cannot be undone. Backups, the game library and optimization records are unaffected.";
        map["清理失败：日志文件可能被占用，请稍后重试"] = "Cleanup failed: the log file may be in use. Try again later.";
        map["日志已清理 · 新的记录会自动写入"] = "Log cleared · new entries will be written automatically";
        map["当前视图没有内容可复制"] = "Nothing to copy in the current view";
        map["已复制当前筛选视图"] = "Copied the filtered view";
        map["日志已复制到剪贴板"] = "Log copied to clipboard";
        map["复制失败：{0}"] = "Copy failed: {0}";
        map["暂无日志。执行优化、恢复或诊断后会在此显示引擎输出。"] = "No log yet. Engine output appears here after optimizations, restores or diagnostics.";
        map["没有匹配当前筛选的日志行。换个关键词或关闭“仅看失败”。"] = "No log lines match the current filter. Try another keyword or turn off Failures only.";
        map["日志文件尚未生成"] = "The log file has not been created yet";
        map["显示 {0} / {1} 行"] = "Showing {0} / {1} lines";
        map["共 {0} 行"] = "{0} lines";
    }
}
