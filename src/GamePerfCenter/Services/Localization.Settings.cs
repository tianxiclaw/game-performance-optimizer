namespace GamePerfCenter.Services;

/// <summary>界面词表：设置页与导出状态。中文为键，英文为值。</summary>
public static partial class Localization
{
    private static void AddEnglishSettings(Dictionary<string, string> map)
    {
        // 设置
        map["外观"] = "Appearance";
        map["主题会同时应用到主窗口与弹窗"] = "The theme applies to the main window and dialogs";
        map["界面主题"] = "Theme";
        map["深色适合游戏场景，浅色适合办公环境"] = "Dark suits gaming; light suits office work";
        map["窗口材质"] = "Window material";
        map["云母、云母 Alt 与液态玻璃直接透出 Windows 11 系统合成层，卡片与导航保持可读；系统不支持或开启高对比度时自动回退深空。"] = "Mica, Mica Alt and Liquid Glass reveal the Windows 11 composition layer while cards and navigation stay readable; unsupported systems or high contrast fall back to Deep Space.";
        map["深空"] = "Deep Space";
        map["纯本地渐变"] = "Local gradient";
        map["云母"] = "Mica";
        map["静态磨砂"] = "Static frost";
        map["云母 Alt"] = "Mica Alt";
        map["加深底色"] = "Deeper base";
        map["液态玻璃"] = "Liquid Glass";
        map["实时透光"] = "Live translucency";
        map["卡片同步降为半透明，让桌面与窗口背后真正透上来。"] = "Cards turn translucent too, letting the desktop and what's behind the window show through.";
        map["卡片保持实色，材质只作用于窗口背景与留白。"] = "Cards stay solid; the material only affects the window background and margins.";
        map["行为"] = "Behavior";
        map["控制窗口生命周期与提醒"] = "Window lifecycle and notifications";
        map["关闭时最小化到托盘"] = "Minimize to tray when closed";
        map["保留后台监控，可从托盘图标重新打开"] = "Keeps monitoring in the background; reopen from the tray icon";
        map["驱动变化提醒"] = "Driver change alerts";
        map["检测到驱动版本变化时给出提示"] = "Notify when a driver version changes";
        map["无障碍"] = "Accessibility";
        map["减弱动效"] = "Reduce motion";
        map["跟随系统设置，修改后立即生效"] = "Follows system settings; applies immediately";
        map["关闭数值滚动与入场淡入，界面直接呈现最终状态"] = "Disable number rolling and fades; show the final state directly";
        map["高对比度"] = "High contrast";
        map["跟随 Windows 高对比度设置；开启时使用系统色并停用窗口材质。"] = "Follows Windows high contrast; uses system colors and disables window materials.";
        map["存储与配置"] = "Storage & config";
        map["程序目录"] = "Program folder";
        map["配置文件"] = "Settings file";
        map["分享与便携包"] = "Share & portable package";
        map["一键导出当前程序为便携 ZIP，自动排除本机设置、备份、诊断与日志。"] = "Export the program as a portable ZIP, excluding local settings, backups, diagnostics and logs.";
        map["尚未导出便携包"] = "No portable package exported yet";
        map["上次导出位置"] = "Last export location";
        map["安装包：{0}"] = "Installer: {0}";
        map["未找到安装包（随发布目录提供）"] = "Installer not found (shipped with the release folder)";
        map["打开安装包位置"] = "Open installer location";
        map["版本与更新"] = "Version & updates";
        map["WinUI 3 便携版 · 自包含运行，无需安装 .NET"] = "WinUI 3 portable · self-contained, no .NET install needed";
        map["权限：管理员"] = "Privileges: Administrator";
        map["权限：标准用户（只读模式，应用优化需要管理员权限）"] = "Privileges: Standard user (read-only; applying optimizations requires administrator)";
        map["当前以标准用户运行，应用优化需要管理员权限。请关闭应用后右键选择“以管理员身份运行”。"] = "Running as a standard user; applying optimizations requires administrator rights. Close the app and choose \"Run as administrator\".";
        map["当前以标准用户运行：优化项只能查看和预览，应用优化需要管理员权限。"] = "Running as a standard user: you can browse and preview optimizations, but applying them requires administrator rights.";
        map["以管理员身份重启"] = "Restart as administrator";
        map["无法获取管理员权限"] = "Could not get administrator rights";
        map["已取消提权或系统拒绝请求，界面仍以只读模式运行。"] = "Elevation was cancelled or denied; the app keeps running in read-only mode.";
        map["启动时请求管理员权限"] = "Request administrator rights at startup";
        map["启动时弹出 UAC 提权；关闭后固定以标准用户进入只读模式"] = "Shows a UAC prompt at startup; when off, the app always runs read-only as a standard user";
        map["已保存提权设置"] = "Elevation setting saved";
        map["下次启动会弹出 UAC 请求管理员权限。"] = "The next launch will prompt for administrator rights via UAC.";
        map["下次启动将以标准用户进入只读模式，不再弹出 UAC。"] = "The next launch will run read-only as a standard user without a UAC prompt.";
        map["界面框架 WinUI 3（Windows App SDK）"] = "UI WinUI 3 (Windows App SDK)";
        map["界面框架 WinUI 3（Windows App SDK） · 引擎 PowerShell 7"] = "UI WinUI 3 (Windows App SDK) · Engine PowerShell 7";
        map["界面框架 WinUI 3（Windows App SDK） · 引擎 Windows PowerShell 5.1（已弃用）"] = "UI WinUI 3 (Windows App SDK) · Engine Windows PowerShell 5.1 (deprecated)";
        map["界面框架 WinUI 3（Windows App SDK） · 未找到 PowerShell 引擎"] = "UI WinUI 3 (Windows App SDK) · PowerShell engine not found";
        map["更新通过 GitHub Releases 发布。便携版直接解压覆盖即可，配置与备份会保留在程序目录。"] = "Updates ship via GitHub Releases. Unzip over the portable copy; config and backups stay in the program folder.";
        map["重置"] = "Reset";
        map["仅重置外观与行为设置，不会删除备份、日志或游戏库。"] = "Resets appearance and behavior only; backups, logs and the game library are kept.";
        map["深色"] = "Dark";
        map["浅色"] = "Light";
        map["系统设置"] = "System";
        map["导出便携包"] = "Export portable package";
        map["打开导出位置"] = "Open export location";
        map["检查更新"] = "Check for updates";
        map["正在检查更新"] = "Checking for updates";
        map["正在查询 GitHub Releases..."] = "Querying GitHub Releases...";
        map["已是最新版本"] = "Up to date";
        map["当前 v{0} 已经是最新发布版本。"] = "v{0} is the latest release.";
        map["检查更新失败"] = "Update check failed";
        map["GitHub Releases 没有返回发布信息。"] = "GitHub Releases did not return release information.";
        map["GitHub Releases 没有返回发布信息。请稍后重试，或打开项目主页手动查看。"] = "GitHub Releases did not return release information. Try again later, or check Releases on the project page.";
        map["无法访问 GitHub Releases：{0}"] = "Could not reach GitHub Releases: {0}";
        map["请求超时：当前网络访问 GitHub 过慢，请稍后再试。"] = "The request timed out: GitHub is slow on this network. Try again later.";
        map["网络不可达或被代理拦截。请确认浏览器能打开 github.com；公司或校园网络可能需要代理。"] = "Network unreachable or blocked by a proxy. Check that a browser can open github.com; corporate or campus networks may need a proxy.";
        map["请稍后重试；如果持续失败，可以打开项目主页手动查看 Releases。"] = "Try again later; if it keeps failing, check Releases on the project page manually.";
        map["上次成功检查：{0}。"] = "Last successful check: {0}.";
        map["发现新版本 {0}"] = "New version {0}";
        map["当前版本 v{0}，最新版本 v{1}。"] = "Current v{0}, latest v{1}.";
        map["发布于 {0}"] = "Published {0}";
        map["更新说明"] = "Release notes";
        map["无更新说明。"] = "No release notes.";
        map["打开下载页"] = "Open download page";
        map["稍后"] = "Later";
        map["无法打开下载页"] = "Could not open the download page";
        map["恢复默认设置"] = "Restore defaults";
        map["恢复默认"] = "Restore defaults";
        map["将外观与行为设置恢复为默认值（深色主题、深空材质、关闭托盘、开启驱动提醒、启动时请求管理员权限、关闭减弱动效）。\n\n备份、日志与游戏库不会受影响。"] = "Reset appearance and behavior to defaults (dark theme, Deep Space material, tray off, driver alerts on, request administrator rights at startup, reduce motion off).\n\nBackups, logs and the game library are not affected.";
        map["已恢复默认设置"] = "Defaults restored";
        map["外观与行为设置已重置。"] = "Appearance and behavior settings were reset.";
        map["纯本地渐变背景，不依赖系统合成层"] = "Local gradient background; no system composition";
        map["使用 Windows 11 云母背景"] = "Windows 11 Mica background";
        map["Mica Alt：比云母更深的底色，文字与卡片对比更稳"] = "Mica Alt: deeper base with steadier text and card contrast";
        map["使用系统亚克力与高光层模拟液态玻璃"] = "System acrylic plus highlight layers simulate liquid glass";
        map["高对比度开启时停用窗口材质"] = "Window materials are off while high contrast is on";
        map["当前系统不支持云母材质"] = "Mica is not supported on this system";
        map["当前系统不支持液态玻璃"] = "Liquid glass is not supported on this system";
        map["已开启：界面改用 Windows 系统色，窗口材质停用。"] = "On: the UI uses Windows system colors and window materials are off.";
        map["Windows PowerShell 5.1（已弃用）"] = "Windows PowerShell 5.1 (deprecated)";
        map["界面框架 WinUI 3（Windows App SDK） · 引擎 {0}"] = "UI WinUI 3 (Windows App SDK) · Engine {0}";
        map["已关闭：数值与列表直接呈现最终状态。"] = "Off: numbers and lists jump straight to their final state.";
        map["已启用：Dock 图标悬浮放大、按钮按下回弹。"] = "On: dock icons scale on hover and buttons spring back on press.";
        map["已启用：Windows 的“动画效果”处于关闭状态，本应用的控件反馈仍然生效。"] = "On: Windows animations are off, but this app's control feedback still applies.";
        map["已关闭界面动效，数值与列表直接跳到最终状态。"] = "UI motion is off; numbers and lists jump straight to their final state.";
        map["已启用界面动效：Dock 图标悬浮放大、按下回弹与数值滚动。"] = "UI motion is on: dock icons scale on hover, buttons spring back and numbers roll.";
        map["游戏性能优化中心_v{0}_便携版"] = "GamePerfCenter_v{0}_portable";
        map["ZIP 压缩包"] = "ZIP archive";
        map["打开 Windows 辅助功能中的对比度设置"] = "Open Windows contrast settings";
        // 更新检查
        map["有新版本 v{0}"] = "v{0} available";
        map["发现新版本 v{0}，点击查看"] = "v{0} is available — click to view";
        map["启动时检查更新"] = "Check for updates at startup";
        map["启动后静默检查新版本，只有发现新版本时才会提示。"] =
            "Checks quietly after launch and only speaks up when a newer version exists.";
        map["有新版本"] = "Update available";
        map["忽略此版本"] = "Skip this version";
        map["稍后提醒"] = "Remind me later";
        map["打开发布页"] = "Open release page";
        map["便携版解压覆盖即可，配置与备份会保留在程序目录。"] =
            "Unzip the portable build over the old folder — settings and backups stay in place.";

        // 设置页导出状态
        map["游戏性能优化中心 v{0}"] = "Game Performance Center v{0}";
        map["正在导出，请稍候…"] = "Exporting, please wait…";
        map["已导出 {0} 个文件（{1} MB）：{2}"] = "Exported {0} files ({1} MB): {2}";
        map["导出失败：{0}"] = "Export failed: {0}";
    }
}
