namespace GamePerfCenter.Services;

/// <summary>界面词表：驱动中心。中文为键，英文为值。</summary>
public static partial class Localization
{
    private static void AddEnglishDrivers(Dictionary<string, string> map)
    {
        // 驱动页
        map["设备"] = "Device";
        map["可更新"] = "Update available";
        map["需处理"] = "Needs attention";
        map["驱动包"] = "Driver package";
        map["尚未扫描"] = "Not scanned";
        map["设备驱动"] = "Device drivers";
        map["版本取自当前生效的 INF，并与本机驱动仓库逐项比对"] = "Versions come from the active INF and are compared against the local driver store";
        map["未检测到可管理的设备"] = "No manageable devices detected";
        map["最近驱动变更"] = "Recent driver changes";
        map["由本应用记录的驱动版本变化，用于排查意外回退"] = "Driver version changes recorded by this app, to trace unexpected rollbacks";
        map["暂无驱动变更记录"] = "No driver changes recorded";
        map["首次运行后会自动建立基线"] = "A baseline is created on first run";
        map["设备驱动档案"] = "Driver inventory";
        map["记录每台设备的 INF、版本与日期"] = "INF, version and date for each device";
        map["暂无驱动档案"] = "No driver inventory yet";
        map["页面只读取设备、INF 与驱动仓库，不会自动下载或替换驱动。确需更新时请使用 NVIDIA App、AMD Software 或 Intel 驱动支持助手；发现版本意外回退可查看左侧变更记录。"] = "This page only reads devices, INF files and the driver store; it never downloads or replaces drivers. Use NVIDIA App, AMD Software or Intel Driver & Support Assistant to update. Check the change history on the left for unexpected rollbacks.";
        map["刷新本地"] = "Refresh local";
        map["检测更新"] = "Check for updates";
        map["打开设备管理器"] = "Open Device Manager";
        map["管理"] = "Manage";
        map["厂商驱动"] = "Vendor driver";
        map["重新枚举设备与驱动仓库，不访问网络"] = "Re-enumerate devices and the driver store without network access";
        map["查询 Windows Update 中可用的驱动更新"] = "Check Windows Update for driver updates";
        map["重新绑定、切换或清理该设备的驱动包"] = "Rebind, switch or clean this device's driver package";
        map["打开厂商官方驱动页面"] = "Open the vendor's official driver page";
        // 驱动管理
        map["共 {0} 个设备 · 驱动包 {1} 个"] = "{0} devices · {1} driver packages";
        map["扫描于 {0} · {1}"] = "Scanned {0} · {1}";
        map["Windows Update 检测失败"] = "Windows Update check failed";
        map["已检测 Windows Update"] = "Windows Update checked";
        map["未检测 Windows Update"] = "Windows Update not checked";
        map["选择操作"] = "Choose an action";
        map["重新绑定当前驱动"] = "Rebind the current driver";
        map["切换到仓库中的其它驱动包"] = "Switch to another package in the repository";
        map["清理仓库中的旧驱动包"] = "Clean up old packages in the repository";
        map["仓库中没有其它可用驱动包"] = "No other packages in the repository";
        map["选择一个驱动包"] = "Select a driver package";
        map["{0}\n当前 {1} · {2}"] = "{0}\nCurrent {1} · {2}";
        map["仓库匹配 {0} 个驱动包，可切换或清理 {1} 个"] = "{0} packages match in the repository; {1} can be switched to or cleaned up";
        map["切换或清理会让设备短暂重新枚举，屏幕可能闪一下。操作前后会自动恢复被改动的音频静音状态。"] = "Switching or cleaning briefly re-enumerates the device, so the screen may flash. Any changed audio mute state is restored before and after.";
        map["管理驱动"] = "Manage drivers";
        map["继续"] = "Continue";
        map["音频端点 {0} 个，已恢复静音状态 {1} 个。"] = "{0} audio endpoints; mute state restored on {1}.";
        map["部分设备需要重启后才会完全生效。"] = "Some devices take full effect only after a restart.";
        map["{0}完成"] = "{0} completed";
        map["{0}失败"] = "{0} failed";
        map["正在查询 Windows Update…"] = "Checking Windows Update…";
        map["正在扫描本机驱动…"] = "Scanning local drivers…";
        map["正在执行驱动操作..."] = "Running driver operation...";
        map["有旧驱动包"] = "Old package present";
        map["切换驱动包？"] = "Switch driver package?";
        map["清理旧驱动包？"] = "Clean up old driver packages?";
        map["重新绑定当前驱动？"] = "Rebind the current driver?";
        map["切换"] = "Switch";
        map["清理"] = "Clean up";
        map["重新绑定"] = "Rebind";
        map["将把“{0}”切换到 {1}\n\n设备会短暂重新枚举，部分驱动需要重启后生效。"] = "Switch “{0}” to {1}\n\nThe device briefly re-enumerates; some drivers take full effect after a restart.";
        map["将从驱动仓库删除 {0}\n\n此操作不可撤销，但不会删除当前正在使用的驱动包。"] = "Delete {0} from the driver repository.\n\nThis cannot be undone, but the package in use is not removed.";
        map["将使用当前 INF（{0}）重新绑定“{1}”。\n\n设备会短暂重新枚举，部分驱动需要重启后生效。"] = "Rebind “{1}” using the current INF ({0}).\n\nThe device briefly re-enumerates; some drivers take full effect after a restart.";
    }
}
