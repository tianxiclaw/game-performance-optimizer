namespace GamePerfCenter.Services;

/// <summary>界面词表：游戏库。中文为键，英文为值。</summary>
public static partial class Localization
{
    private static void AddEnglishGames(Dictionary<string, string> map)
    {
        // 游戏库
        map["本机游戏"] = "Local games";
        map["没有检测到游戏"] = "No games detected";
        map["支持 Steam / Epic / WeGame / Xbox；也可以手动选择任意 exe。"] = "Supports Steam / Epic / WeGame / Xbox; you can also add any exe manually.";
        map["本地"] = "Local";
        map["可启动"] = "Launchable";
        map["当前启动方案"] = "Current launch profile";
        map["尚未保存方案"] = "No profile saved";
        map["尚未保存专属方案，启动时使用系统默认策略。"] = "No per-game profile yet; launches use system defaults.";
        map["启动设置"] = "Launch settings";
        map["核心亲和"] = "Core affinity";
        map["CPU 优先级"] = "CPU priority";
        map["全屏独占"] = "Exclusive fullscreen";
        map["高性能 GPU"] = "High-performance GPU";
        map["管理员启动"] = "Run as administrator";
        map["启动参数：—"] = "Launch arguments: —";
        map["方案仅对该游戏生效。修改前会记录原值，可在「备份还原」中恢复系统设置。"] = "The profile applies only to this game. Original values are recorded before changes and can be restored in Backups.";
        map["选择左侧的游戏"] = "Select a game";
        map["选中后会显示它的启动方案、路径与快捷操作。双击列表项可直接编辑。"] = "The selection shows its launch profile, path and shortcuts. Double-click a row to edit.";
        map["单击固定到右侧详情"] = "Click to pin details on the right";
        map["重新扫描"] = "Rescan";
        map["返回游戏列表"] = "Back to list";
        map["启动游戏"] = "Launch game";
        map["编辑方案"] = "Edit profile";
        map["打开目录"] = "Open folder";
        map["从库移除"] = "Remove from library";
        map["手动添加游戏"] = "Add game manually";
        map["手动添加"] = "Add manually";
        map["搜索名称或路径..."] = "Search name or path...";
        map["选择任意 exe 加入游戏库"] = "Choose any exe to add";
        map["重新扫描 Steam / Epic / WeGame / Xbox 游戏"] = "Rescan Steam / Epic / WeGame / Xbox games";
        map["在资源管理器中定位该游戏的可执行文件"] = "Locate the game's executable in Explorer";
        map["按来源筛选游戏"] = "Filter by source";
        map["按方案状态筛选游戏"] = "Filter by profile status";
        map["游戏列表"] = "Game list";
        map["已生效 0"] = "Active 0";
        map["待优化 0"] = "Pending 0";
        map["不适用 0"] = "N/A 0";
        map["已选 0"] = "Selected 0";
        map["选择"] = "Select";
        map["状态"] = "Status";
        map["操作"] = "Action";
        map["编辑该游戏的启动方案"] = "Edit launch profile";
        map["按该游戏方案启动"] = "Launch with profile";
        // 游戏库
        map["全部来源"] = "All sources";
        map["全部游戏"] = "All games";
        map["已有方案"] = "With profile";
        map["未配置方案"] = "No profile";
        map["请求全屏独占（禁用全屏优化）"] = "Request exclusive fullscreen (disable fullscreen optimizations)";
        map["为该游戏指定高性能 GPU"] = "Use the high-performance GPU for this game";
        map["以管理员身份启动"] = "Run as administrator";
        map["额外启动参数（可选）"] = "Extra launch arguments (optional)";
        map["CPU 优先级"] = "CPU priority";
        map["CPU 亲和性"] = "CPU affinity";
        map["启动参数"] = "Launch arguments";
        map["方案仅对该游戏生效，可随时在“应用/还原”中恢复系统原值。"] = "The profile only applies to this game; original system values can be restored anytime in Apply / Restore.";
        map["启动方案 · {0}"] = "Launch profile · {0}";
        map["保存方案"] = "Save profile";
        map["保存并应用"] = "Save and apply";
        map["从游戏库移除"] = "Remove from game library";
        map["游戏名称（可留空，自动使用文件名）"] = "Game name (optional; defaults to the file name)";
        map["浏览 exe..."] = "Browse exe...";
        map["名称"] = "Name";
        map["可执行文件"] = "Executable";
        map["Steam / Epic / WeGame 游戏会自动扫描，无需手动添加。"] = "Steam, Epic and WeGame games are scanned automatically; no manual adding needed.";
        map["添加"] = "Add";
        map["仅移除“{0}”的库条目与启动方案，不会删除游戏文件。\n\n确定继续吗？"] = "Only the library entry and launch profile for “{0}” will be removed; game files are untouched.\n\nContinue?";
        map["移除"] = "Remove";
        map["未命名游戏"] = "Unnamed game";
        map["未记录可执行文件路径"] = "No executable path recorded";
        map["{0} / {1} 个游戏"] = "{0} / {1} games";
        map["正在读取游戏库"] = "Reading the game library";
        map["没有匹配的游戏"] = "No matching games";
        map["正在扫描 Steam / Epic / WeGame / Xbox 安装目录，通常需要几秒。"] = "Scanning Steam, Epic, WeGame and Xbox install folders; this usually takes a few seconds.";
        map["换个关键词或筛选条件，或点“重新扫描”。"] = "Try another keyword or filter, or click Rescan.";
        map["正在读取游戏库..."] = "Reading game library...";
        map["正在扫描游戏库..."] = "Scanning game library...";
        map["点击「编辑方案」调整 CPU 优先级、亲和性、全屏与启动参数。"] = "Click Edit profile to adjust CPU priority, affinity, fullscreen and launch arguments.";
        map["点击「编辑方案」为该游戏单独设置亲和性、优先级与启动参数。"] = "Click Edit profile to set affinity, priority and launch arguments for this game.";
        map["高"] = "High";
        map["全部核心"] = "All cores";
        map["开启"] = "On";
        map["默认"] = "Default";
        map["启动参数：无"] = "Launch arguments: none";
        map["启动参数：{0}"] = "Launch arguments: {0}";
        map["当前方案：{0}"] = "Current profile: {0}";
        map["尚未保存方案，当前使用默认启动策略。"] = "No profile saved; the default launch policy is in use.";
        map["默认（不调整）"] = "Default (no change)";
        map["仅物理核心（每核保留 1 线程）"] = "Physical cores only (one thread per core)";
        map["本机 {0} 核 {1} 线程：每个物理核心只保留一个线程。可能改善调度，也可能降低多线程性能。"] = "This PC has {0} cores and {1} threads: keep one thread per physical core. May improve scheduling or hurt multi-threaded performance.";
        map["本机 {0} 核 {1} 线程，没有超线程；此选项不会改变核心数量，建议保持“全部核心”。"] = "This PC has {0} cores and {1} threads without SMT; this option does not change the core count, so keep All cores.";
        map["{0} 的方案已保存并应用到系统。"] = "The profile for {0} was saved and applied.";
        map["{0} 的方案已保存，点击“启动”时自动生效。"] = "{0} profile saved; it takes effect when you click Launch.";
        map[@"例如 D:\Games\MyGame\MyGame.exe"] = @"e.g. D:\Games\MyGame\MyGame.exe";
        map["无法打开文件对话框：{0}\n可以手动粘贴完整路径。"] = "Could not open the file dialog: {0}\nYou can paste the full path manually.";
        map["请填写或选择游戏 exe 路径。"] = "Enter or select the game's exe path.";
        map["找不到文件：{0}\n如果游戏位于映射网络驱动器，请改用完整的 UNC 路径。"] = "File not found: {0}\nIf the game is on a mapped network drive, use the full UNC path instead.";
        map["添加失败：{0}"] = "Add failed: {0}";
        map["{0} 已从游戏库移除。"] = "{0} was removed from the game library.";
    }
}
