using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using GamePerfCenter.Controls;
using GamePerfCenter.Helpers;
using GamePerfCenter.Models;

namespace GamePerfCenter.Services;

/// <summary>
/// 界面语言：中文为源语言，英文按词表替换。
/// 只翻译界面文案；优化项、游戏、日志等运行数据保持引擎返回的原文。
/// </summary>
public static class Localization
{
    public static string Language { get; private set; } = "zh";

    public static bool IsEnglish => Language == "en";

    public static void Configure(string? language)
        => Language = string.Equals(language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "zh";

    /// <summary>把中文界面文案换成当前语言；没有词条时原样返回。</summary>
    public static string T(string zh)
    {
        if (!IsEnglish || string.IsNullOrEmpty(zh)) return zh;
        if (English.TryGetValue(zh, out var en)) return en;
        return English.TryGetValue(zh.Trim(), out en) ? en : zh;
    }

    /// <summary>带占位符的文案：中文模板作为词条键，英文模板用 string.Format 填充。</summary>
    public static string F(string zhFormat, params object?[] args)
    {
        var format = zhFormat;
        if (IsEnglish && English.TryGetValue(zhFormat, out var en)) format = en;
        try { return string.Format(format, args); }
        catch (FormatException) { return zhFormat; }
    }

    /// <summary>递归翻译已构建的界面树；原始中文会缓存，切换语言时可再次还原或替换。</summary>
    public static void Apply(DependencyObject? root)
    {
        if (root is null) return;
        // 运行期会被代码反复改写的元素由各自赋值处翻译，避免缓存住上一次的文案。
        if (root is FrameworkElement named && DynamicSources.Contains(named.Name)) return;
        TranslateElement(root);

        // 不直接改写 Run.Text：文本块里的 Run 常由 x:Bind 绑定，赋值会破坏绑定。
        // 需要翻译的片段改为绑定到模型上的本地化属性。
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++) Apply(VisualTreeHelper.GetChild(root, i));
    }

    private static void TranslateElement(DependencyObject element)
    {
        switch (element)
        {
            case TextBlock text:
                Set(element, "Text", text.Text, v => text.Text = v);
                break;
            case PageHeader header:
                Set(element, "Title", header.Title, v => header.Title = v);
                Set(element, "Subtitle", header.Subtitle, v => header.Subtitle = v);
                break;
            case InfoBar bar:
                Set(element, "Title", bar.Title, v => bar.Title = v);
                Set(element, "Message", bar.Message, v => bar.Message = v);
                // 动态拼出来的英文提示无法反查回中文源；切回中文时直接收起，
                // 避免一条英文通知一直留在界面上。下一次同义操作会重新给出中文提示。
                if (!IsEnglish && (LooksEnglish(bar.Title) || LooksEnglish(bar.Message)))
                    InfoBarPresenter.SetOpen(bar, false);
                break;
            case ToggleSwitch toggle:
                if (toggle.Header is string headerText)
                    Set(element, "Header", headerText, v => toggle.Header = v);
                if (toggle.OnContent is string on)
                    Set(element, "OnContent", on, v => toggle.OnContent = v);
                if (toggle.OffContent is string off)
                    Set(element, "OffContent", off, v => toggle.OffContent = v);
                break;
            case ContentControl content when content.Content is string value:
                Set(element, "Content", value, v => content.Content = v);
                break;
        }

        if (element is TextBox textBox)
            Set(element, "Placeholder", textBox.PlaceholderText, v => textBox.PlaceholderText = v);
        if (element is PasswordBox passwordBox)
            Set(element, "Placeholder", passwordBox.PlaceholderText, v => passwordBox.PlaceholderText = v);
        if (element is MenuFlyoutItem menuItem)
            Set(element, "Text", menuItem.Text, v => menuItem.Text = v);

        if (ToolTipService.GetToolTip(element) is string tip)
            Set(element, "ToolTip", tip, v => ToolTipService.SetToolTip(element, v));

        var name = AutomationProperties.GetName(element);
        if (!string.IsNullOrEmpty(name))
            Set(element, "AutomationName", name, v => AutomationProperties.SetName(element, v));
    }

    private static bool LooksEnglish(string? text)
        => !string.IsNullOrWhiteSpace(text)
           && text.Any(char.IsAsciiLetter)
           && !text.Any(c => c >= 0x4E00 && c <= 0x9FFF);

    private static string Lookup(string zh)
        => English.TryGetValue(zh, out var en) ? en
            : English.TryGetValue(zh.Trim(), out en) ? en : zh;

    /// <summary>
    /// 尝试把界面上的文案还原成中文源。中文源直接返回；英文译文通过反向表还原；
    /// 引擎数据或带参数的动态文案返回 false，避免误改用户内容。
    /// </summary>
    public static bool TryToSource(string? text, out string source)
    {
        source = "";
        if (string.IsNullOrEmpty(text)) return false;
        if (English.ContainsKey(text)) { source = text; return true; }
        if (Chinese.TryGetValue(text, out var zh)) { source = zh; return true; }

        var trimmed = text.Trim();
        if (trimmed.Length == 0) return false;
        if (English.ContainsKey(trimmed)) { source = trimmed; return true; }
        if (Chinese.TryGetValue(trimmed, out zh)) { source = zh; return true; }
        return false;
    }

    private static void Set(DependencyObject element, string key, string? current, Action<string> assign)
    {
        if (string.IsNullOrEmpty(current)) return;

        var originals = Cache.GetOrCreateValue(element).Values;
        // 列表容器会被回收并重新绑定；当前值既不是缓存原文也不是它的译文时，旧缓存作废。
        if (originals.TryGetValue(key, out var cached) &&
            !string.Equals(current, cached, StringComparison.Ordinal) &&
            !string.Equals(current, Lookup(cached), StringComparison.Ordinal))
        {
            originals.Remove(key);
        }

        if (!originals.TryGetValue(key, out var source))
        {
            // 元素可能是在英文模式下首次创建（转换器、x:Bind、代码赋值），
            // 此时当前值是英文译文，需要先反查回中文源，否则切回中文时无法还原。
            if (!TryToSource(current, out source)) return;
            originals[key] = source;
        }

        var target = IsEnglish ? Lookup(source) : source;
        if (!string.Equals(current, target, StringComparison.Ordinal)) assign(target);
    }

    /// <summary>诊断用：遍历界面，列出仍然是英文译文的文案。</summary>
    internal static List<string> AuditEnglish(DependencyObject? root, string scope)
    {
        var found = new List<string>();
        if (root is null) return found;

        void Check(DependencyObject element, string kind, string? text)
        {
            // 进程名是运行时数据，不参与中英文词表审计。
            if (element is FrameworkElement { DataContext: MemoryProcessInfo }) return;
            if (string.IsNullOrWhiteSpace(text)) return;
            var value = text.Trim();
            if (value.Length < 2) return;
            if (value.Any(c => c >= 0x4E00 && c <= 0x9FFF)) return;
            // 纯数字或符号（例如实时负载 “30”）不是英文译文；词表里恰好有 "30" 这类条目，
            // 不排除会随实时数据随机误报。
            if (!value.Any(char.IsAsciiLetter)) return;
            // 中英文都直接使用这些单位与缩写，不能算“残留英文”。
            if (LanguageNeutral.Contains(value)) return;

            var hit = Chinese.ContainsKey(text) || Chinese.ContainsKey(value) || MatchesTemplate(value);
            if (!hit) return;
            var name = (element as FrameworkElement)?.Name;
            found.Add($"{scope} {kind} {(string.IsNullOrEmpty(name) ? element.GetType().Name : name)}: {value}");
        }

        switch (root)
        {
            case TextBlock text: Check(root, "Text", text.Text); break;
            case InfoBar bar:
                Check(root, "InfoTitle", bar.Title);
                Check(root, "InfoMessage", bar.Message);
                break;
            case ContentControl content when content.Content is string s: Check(root, "Content", s); break;
            case MenuFlyoutItem menu: Check(root, "Menu", menu.Text); break;
        }
        if (ToolTipService.GetToolTip(root) is string tip) Check(root, "Tip", tip);
        var automation = AutomationProperties.GetName(root);
        if (!string.IsNullOrEmpty(automation) && !IsFrameworkButton(root)) Check(root, "Name", automation);

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++) found.AddRange(AuditEnglish(VisualTreeHelper.GetChild(root, i), scope));
        return found;
    }

    /// <summary>诊断用：英文模式下仍显示中文的界面文案。运行数据不会命中词表，避免误报。</summary>
    internal static List<string> AuditUntranslated(DependencyObject? root, string scope)
    {
        var found = new List<string>();
        if (root is null) return found;

        void Check(DependencyObject element, string kind, string? text)
        {
            // 进程名是运行时数据，不参与中英文词表审计。
            if (element is FrameworkElement { DataContext: MemoryProcessInfo }) return;
            if (string.IsNullOrWhiteSpace(text)) return;
            var value = text.Trim();
            if (value.Length < 2) return;
            if (!value.Any(c => c >= 0x4E00 && c <= 0x9FFF)) return;
            if (!English.ContainsKey(text) && !English.ContainsKey(value) && !MatchesChineseTemplate(value))
                return;
            var name = (element as FrameworkElement)?.Name;
            found.Add($"{scope} UNTRANSLATED {kind} " +
                      $"{(string.IsNullOrEmpty(name) ? element.GetType().Name : name)}: {value}");
        }

        switch (root)
        {
            case TextBlock text: Check(root, "Text", text.Text); break;
            case InfoBar bar:
                Check(root, "InfoTitle", bar.Title);
                Check(root, "InfoMessage", bar.Message);
                break;
            case ContentControl content when content.Content is string s: Check(root, "Content", s); break;
            case MenuFlyoutItem menu: Check(root, "Menu", menu.Text); break;
            case ToggleSwitch toggle:
                if (toggle.Header is string header) Check(root, "Header", header);
                if (toggle.OnContent is string on) Check(root, "OnContent", on);
                if (toggle.OffContent is string off) Check(root, "OffContent", off);
                break;
        }
        if (ToolTipService.GetToolTip(root) is string tip) Check(root, "Tip", tip);
        var automation = AutomationProperties.GetName(root);
        if (!string.IsNullOrEmpty(automation) && !IsFrameworkButton(root)) Check(root, "Name", automation);

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
            found.AddRange(AuditUntranslated(VisualTreeHelper.GetChild(root, i), scope));
        return found;
    }

    private static List<System.Text.RegularExpressions.Regex> BuildChineseTemplates()
    {
        var list = new List<System.Text.RegularExpressions.Regex>();
        foreach (var zh in English.Keys)
        {
            if (!zh.Contains('{')) continue;
            var pattern = "^" + System.Text.RegularExpressions.Regex.Escape(zh)
                .Replace("\\{0\\}", ".+?")
                .Replace("\\{1\\}", ".+?")
                .Replace("\\{2\\}", ".+?")
                .Replace("\\{3\\}", ".+?") + "$";
            list.Add(new System.Text.RegularExpressions.Regex(pattern,
                System.Text.RegularExpressions.RegexOptions.CultureInvariant));
        }
        return list;
    }

    private static bool MatchesChineseTemplate(string text) => ChineseTemplates.Any(r => r.IsMatch(text));

    private static List<System.Text.RegularExpressions.Regex> BuildTemplates()
    {
        var list = new List<System.Text.RegularExpressions.Regex>();
        foreach (var en in English.Values)
        {
            if (!en.Contains('{')) continue;
            var pattern = "^" + System.Text.RegularExpressions.Regex.Escape(en)
                .Replace("\\{0\\}", ".+?")
                .Replace("\\{1\\}", ".+?")
                .Replace("\\{2\\}", ".+?")
                .Replace("\\{3\\}", ".+?") + "$";
            list.Add(new System.Text.RegularExpressions.Regex(pattern,
                System.Text.RegularExpressions.RegexOptions.CultureInvariant));
        }
        return list;
    }

    private static bool MatchesTemplate(string text) => Templates.Any(r => r.IsMatch(text));

    private static Dictionary<string, string> BuildChinese()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in English)
        {
            if (string.IsNullOrEmpty(pair.Value)) continue;
            // 同一个英文可能对应多个中文键；保留第一个即可保证“切回中文再切回英文”结果稳定。
            if (!map.ContainsKey(pair.Value)) map[pair.Value] = pair.Key;
        }
        return map;
    }

    private sealed class Originals
    {
        public readonly Dictionary<string, string> Values = new();
    }

    private static readonly ConditionalWeakTable<DependencyObject, Originals> Cache = new();

    /// <summary>由代码维护、会随运行状态变化的元素名；它们不走遍历缓存。</summary>
    private static readonly HashSet<string> DynamicSources = new(StringComparer.Ordinal)
    {
        "StatusText", "EngineStateText", "TopBreadcrumb", "DrawerPageTitle", "DrawerPageDesc",
        "PendingTipTitle", "PendingTipHint", "DrawerPendingText", "PaneEngineText", "PaneDeviceName",
        "DockHintText", "CountText", "EngineInfoBar"
    };

    /// <summary>中英文通用、不需要翻译的单位与缩写，审计时跳过。</summary>
    private static readonly HashSet<string> LanguageNeutral = new(StringComparer.OrdinalIgnoreCase)
    {
        "CPU", "GPU", "FPS", "Hz", "ms", "MB", "GB", "TB", "SSD", "HDD", "VRAM",
        "IP", "DNS", "USB", "PCIe"
    };

    /// <summary>InfoBar 自带的关闭按钮，其可访问性名称跟随系统语言，不属于本项目的界面文案。</summary>
    private static bool IsFrameworkButton(DependencyObject element)
        => element is Button && (element as FrameworkElement)?.Name == "CloseButton";

    private static readonly Dictionary<string, string> English = new(StringComparer.Ordinal)
    {
        // 外壳 / 顶栏
        ["游戏性能优化中心"] = "Game Performance Center",
        ["本机调优工作台"] = "Local tuning workspace",
        ["工作台"] = "Workspace",
        ["概览"] = "Overview",
        ["仅本机运行"] = "Runs locally",
        ["待优化"] = "Pending",
        ["待优化项"] = "Pending optimizations",
        ["待优化项：{0}"] = "Pending optimizations: {0}",
        ["还有 {0} 项待优化"] = "{0} pending items",
        ["单击查看全部 {0} 项"] = "Click to view all {0}",
        ["以及另外 {0} 项"] = "and {0} more",
        ["查看待应用的低风险优化项"] = "View pending low-risk optimizations",
        ["浅色主题"] = "Light theme",
        ["深色主题"] = "Dark theme",
        ["跟随系统"] = "System",
        ["展开控制台"] = "Expand console",
        ["收起控制台"] = "Collapse console",
        ["展开右侧控制台：实时负载、待办与快捷操作"] = "Open the console: live load, pending items and shortcuts",
        ["打开项目主页"] = "Open project page",

        // 控制台
        ["控制台"] = "Console",
        ["实时状态与快捷入口"] = "Live status and shortcuts",
        ["本机"] = "This PC",
        ["正在识别本机"] = "Identifying this PC",
        ["正在连接优化引擎"] = "Connecting to engine",
        ["笔记本"] = "Laptop",
        ["台式机"] = "Desktop",
        ["实时负载"] = "Live load",
        ["每 2 秒"] = "Every 2 s",
        ["内存"] = "Memory",
        ["内存构成"] = "Memory breakdown",
        ["正在读取内存构成..."] = "Reading memory breakdown...",
        ["物理使用"] = "Physical used",
        ["可用"] = "Available",
        ["待机缓存"] = "Standby cache",
        ["已提交"] = "Committed",
        ["分页池"] = "Paged pool",
        ["非分页池"] = "Non-paged pool",
        ["空闲页"] = "Free pages",
        ["进程合计"] = "Process total",
        ["可用内存包含待机缓存；待机缓存是可回收的文件缓存，不属于内存压力。"] = "Available memory includes standby cache; standby is reclaimable file cache, not memory pressure.",
        ["内存占用较高的进程"] = "Top memory processes",
        ["按专用工作集排序，同名进程已合并。"] = "Sorted by private working set; same-name processes are merged.",
        ["暂无进程数据"] = "No process data",
        ["内存构成读取失败: {0}"] = "Failed to read memory breakdown: {0}",
        ["待应用"] = "To apply",
        ["查看"] = "View",
        ["快捷操作"] = "Quick actions",
        ["命令面板"] = "Command palette",
        ["刷新状态"] = "Refresh",
        ["数据目录"] = "Data folder",
        ["备份目录"] = "Backup folder",
        ["当前页面"] = "Current page",
        ["暂无待应用项"] = "Nothing to apply",

        // 底部状态 / 导航
        ["正在启动..."] = "Starting...",
        ["正在启动引擎..."] = "Starting engine...",
        ["正在生成变更预览..."] = "Generating change preview...",
        ["正在应用 {0} 项优化..."] = "Applying {0} optimization(s)...",
        ["预览完成: {0} 项将变更"] = "Preview complete: {0} item(s) to change",
        ["应用完成: 成功 {0} 项, 失败 {1} 项"] = "Apply complete: {0} succeeded, {1} failed",
        ["操作失败: {0}"] = "Operation failed: {0}",
        ["无法加载优化项目录，已中止应用: {0}"] = "Could not load the optimization catalog; apply was cancelled: {0}",
        ["引擎连接中断: {0}"] = "Engine disconnected: {0}",
        ["引擎异常，请查看故障报告"] = "Engine error; check the failure report",
        ["引擎连接中断，正在整理故障报告..."] = "Engine disconnected; preparing a failure report...",
        ["正在保存游戏方案..."] = "Saving game profile...",
        ["正在创建系统还原点..."] = "Creating a restore point...",
        ["正在启动游戏..."] = "Launching game...",
        ["正在恢复全部改动..."] = "Restoring all changes...",
        ["正在恢复备份..."] = "Restoring backup...",
        ["正在打包诊断信息..."] = "Packaging diagnostics...",
        ["正在执行系统诊断..."] = "Running system diagnostics...",
        ["正在生成诊断报告..."] = "Generating diagnostic report...",
        ["正在读取启动项与进程..."] = "Reading startup items and processes...",
        ["正在重新连接优化引擎..."] = "Reconnecting to the engine...",
        ["本地运行 · 不上传数据"] = "Local only · No uploads",
        ["引擎未连接"] = "Engine offline",
        ["引擎已连接"] = "Engine connected",
        ["引擎连接失败"] = "Engine connection failed",
        ["引擎已断开"] = "Engine disconnected",
        ["正在重连..."] = "Reconnecting...",
        ["正在连接优化引擎..."] = "Connecting to engine...",
        ["正在读取硬件信息..."] = "Reading hardware info...",
        ["已显示上次状态，正在刷新..."] = "Showing the last snapshot; refreshing...",
        ["正在刷新硬件与优化项..."] = "Refreshing hardware and optimizations...",
        ["就绪"] = "Ready",
        ["刷新完成"] = "Refresh complete",
        ["刷新失败"] = "Refresh failed",
        ["硬件与优化项状态已更新。"] = "Hardware and optimization status updated.",
        ["状态已刷新"] = "Status refreshed",
        ["优化项状态与硬件快照已更新。"] = "Optimization status and hardware snapshot updated.",
        ["打开目录失败"] = "Could not open folder",
        ["打开文件失败"] = "Could not open file",
        ["启动失败"] = "Launch failed",
        ["已启动"] = "Launched",
        ["命令执行失败"] = "Command failed",
        ["优化项"] = "Optimizations",
        ["诊断报告"] = "Diagnostics",
        ["启动项与后台"] = "Startup & background",
        ["游戏库"] = "Games library",
        ["驱动中心"] = "Drivers",
        ["备份还原"] = "Backups",
        ["运行日志"] = "Logs",
        ["设置"] = "Settings",
        ["关于与支持"] = "About & support",

        // 页面说明（命令面板 / 抽屉共用）
        ["实时负载、优化进度与硬件摘要。"] = "Live load, optimization progress and hardware summary.",
        ["按分类筛选并应用可还原的系统优化。"] = "Filter and apply reversible system optimizations.",
        ["只读检查 VBS、内存、PCIe、NVMe 与显示链路。"] = "Read-only checks for VBS, memory, PCIe, NVMe and the display path.",
        ["查看开机自启项与内存占用较高的后台进程。"] = "Review startup entries and background processes with high memory use.",
        ["识别本地游戏并保存独立运行配置。"] = "Detect local games and keep a separate launch profile for each.",
        ["显卡驱动版本、厂商工具与回退记录。"] = "GPU driver versions, vendor tools and rollback history.",
        ["原值备份、单项还原与全部回放。"] = "Original-value backups, single restore and full rollback.",
        ["本机操作与引擎输出，不上传。"] = "Local actions and engine output; nothing is uploaded.",
        ["外观、托盘与配置文件。"] = "Appearance, tray behavior and config files.",
        ["版本信息、赞赏码与项目链接。"] = "Version, support QR code and project links.",

        // 命令面板
        ["页面"] = "Pages",
        ["操作"] = "Actions",
        ["材质"] = "Materials",
        ["命令面板搜索框"] = "Command palette search",
        ["没有匹配的命令"] = "No matching commands",
        ["换个关键词，或直接输入页面名。"] = "Try another keyword, or type a page name.",
        ["↑↓ 选择"] = "↑↓ Select",
        ["↵ 执行"] = "↵ Run",
        ["ESC 关闭"] = "ESC Close",
        ["搜索页面、优化项、游戏或命令..."] = "Search pages, optimizations, games or commands...",
        ["刷新硬件与优化项"] = "Refresh hardware and optimizations",
        ["重新采样 CPU、GPU、内存与本机状态"] = "Re-sample CPU, GPU, memory and system state",
        ["打开程序目录"] = "Open program folder",
        ["打开备份目录"] = "Open backup folder",
        ["打开数据目录"] = "Open data folder",
        ["打开配置文件"] = "Open settings file",
        ["材质：深空"] = "Material: Deep Space",
        ["材质：云母"] = "Material: Mica",
        ["材质：云母 Alt"] = "Material: Mica Alt",
        ["材质：液态玻璃"] = "Material: Liquid Glass",
        ["自带渐变背景，不依赖系统合成层"] = "Built-in gradient background, no system composition",
        ["Windows 11 Mica，桌面颜色直接透出"] = "Windows 11 Mica; desktop colors show through",
        ["Mica Alt 底色更深，适合深色桌面与高对比内容"] = "Mica Alt has a deeper base for dark desktops and high-contrast content",
        ["Acrylic 半透明，适合浅色桌面"] = "Translucent acrylic for light desktops",
        ["主题：深色"] = "Theme: Dark",
        ["主题：浅色"] = "Theme: Light",
        ["主题：跟随系统"] = "Theme: System",
        ["当前主题"] = "Current theme",
        ["切换后立即生效"] = "Applies immediately",
        ["当前材质 · "] = "Current material · ",
        [" · 当前系统不支持，会回退深空"] = " · unsupported on this system; falls back to Deep Space",
        ["命令面板 · Ctrl K"] = "Command palette · Ctrl K",

        // 关于页
        ["面向 Windows 的游戏性能调优与系统状态核查工具。所有优化均记录原值，支持一键回滚；数据只在本机采集，不联网、不上传。"] =
            "A Windows tuning and system health tool for gaming. Every change keeps its original value and can be rolled back; data stays on this PC and is never uploaded.",
        ["改动可还原"] = "Reversible changes",
        ["无广告无捆绑"] = "No ads or bundles",
        ["点击赞赏码可放大"] = "Click the QR code to enlarge",
        ["支持作者"] = "Support the author",
        ["如果这个工具帮你省下了折腾的时间，欢迎请我喝杯咖啡。"] = "If this tool saved you some tinkering time, you can buy me a coffee.",
        ["你的支持会用于持续维护优化项、适配新硬件与修复兼容性问题。完全自愿，不影响任何功能。"] =
            "Your support funds ongoing maintenance, new hardware support and compatibility fixes. It is entirely optional and unlocks nothing.",
        ["能力范围"] = "Scope",
        ["优化效果因硬件、系统版本与游戏而异。涉及注册表与服务的改动均在应用前自动备份，可在“备份还原”中回滚。"] =
            "Results vary by hardware, Windows version and game. Registry and service changes are backed up before applying and can be rolled back in Backups.",
        ["© 2026 游戏性能优化中心 · 本工具与 NVIDIA、AMD、Intel、Microsoft 无隶属关系"] =
            "© 2026 Game Performance Center · Not affiliated with NVIDIA, AMD, Intel or Microsoft",
        ["GitHub 主页"] = "GitHub",
        ["最新版本"] = "Latest version",
        ["问题反馈"] = "Report an issue",
        ["使用说明"] = "User guide",
        ["放大查看"] = "Enlarge",
        ["打开原图"] = "Open original",
        ["点击放大"] = "Click to enlarge",

        // 备份页
        ["备份时间线"] = "Backup timeline",
        ["按时间倒序排列，选择任意一份恢复"] = "Newest first; pick one to restore",
        ["还没有备份记录"] = "No backups yet",
        ["应用任意优化项后会自动生成备份"] = "A backup is created after each optimization is applied",
        ["最近一次应用"] = "Last applied",
        ["暂无记录"] = "No records",
        ["应用优化后这里会显示本次改动数量与结果。"] = "After applying, the change count and result appear here.",
        ["备份文件：--"] = "Backup file: --",
        ["安全说明"] = "Safety notes",
        ["备份只包含本应用改动过的注册表值、服务启动类型与电源计划等原值，不复制个人文件。"] =
            "Backups contain only the original registry values, service start types and power plans that this app changed; personal files are never copied.",
        ["恢复前会再次校验项目归属，避免误写无关系统设置。"] =
            "Ownership is re-checked before restoring so unrelated system settings are never touched.",
        ["创建还原点"] = "Create restore point",
        ["恢复全部"] = "Restore all",
        ["定位"] = "Locate",
        ["恢复"] = "Restore",
        ["调用系统还原点功能，耗时较长"] = "Uses Windows System Restore; can take a while",
        ["把所有已记录项目恢复为原值"] = "Restore every recorded item to its original value",
        ["将把 {0} 的 {1} 条记录恢复为原值。\n\n部分项目可能需要重启后生效。"] =
            "Will restore the {1} record(s) from {0} to their original values.\n\nSome items may need a reboot.",
        ["在资源管理器中选中该备份文件夹"] = "Select this backup folder in Explorer",
        ["把该时间点记录的原值写回系统"] = "Write the original values from this backup back to the system",
        ["清理旧备份"] = "Clean up old backups",
        ["删除最早的备份，保留最近 10 份"] = "Delete the oldest backups, keeping the latest 10",
        ["删除最早的备份，保留最近 {0} 份"] = "Delete the oldest backups, keeping the latest {0}",
        ["备份保留数量"] = "Backups to keep",
        ["清理旧备份时保留最近几份；不会自动删除"] =
            "How many backups cleanup keeps; nothing is deleted automatically",
        ["5 份"] = "5",
        ["10 份"] = "10",
        ["20 份"] = "20",
        ["30 份"] = "30",
        ["已保存备份保留数量"] = "Backup retention saved",
        ["清理旧备份时将保留最近 {0} 份。"] = "Cleanup will keep the latest {0} backups.",
        ["删除"] = "Delete",
        ["删除这份备份，删除后无法恢复"] = "Delete this backup permanently",
        ["无需清理"] = "Nothing to clean up",
        ["已删除备份"] = "Backups deleted",
        ["部分备份未能删除"] = "Some backups could not be deleted",

        // 诊断页
        ["尚未导出"] = "Not exported yet",
        ["导出的报告会保存在 diagnostics 目录"] = "Reports are saved in the diagnostics folder",
        ["还没有诊断结果"] = "No diagnostics yet",
        ["运行一次诊断，确认当前系统的风险与可优化项。"] = "Run diagnostics to check risks and optimization opportunities.",
        ["打开诊断目录"] = "Open diagnostics folder",
        ["导出诊断包"] = "Export diagnostic bundle",
        ["导出报告"] = "Export report",
        ["重新诊断"] = "Run again",
        ["全部"] = "All",
        ["需关注"] = "Attention",
        ["正常"] = "Normal",
        ["注意"] = "Caution",
        ["警告"] = "Warning",
        ["信息"] = "Info",
        ["全部 {0}"] = "All {0}",
        ["需关注 {0}"] = "Attention {0}",
        ["正常 {0}"] = "Normal {0}",
        ["{0} 项警告 · {1} 项注意 · {2} 项正常"] = "{0} warnings · {1} cautions · {2} normal",
        ["{0} 项需关注"] = "{0} need attention",
        ["{0} 项提示"] = "{0} advisories",
        ["{0} 项正常"] = "{0} normal",
        ["没有匹配的诊断项"] = "No matching diagnostics",
        ["正在执行诊断"] = "Running diagnostics",
        ["换个关键词，或切换到“全部”查看完整结果。"] =
            "Try another keyword, or switch to All to see the full results.",
        ["正在读取硬件、电源与服务状态，通常需要几秒。"] =
            "Reading hardware, power and service status; this usually takes a few seconds.",
        ["打开文件"] = "Open file",
        ["开始诊断"] = "Run diagnostics",
        ["搜索项目、值或说明"] = "Search items, values or descriptions",
        ["打包日志、配置与诊断文本，便于反馈问题"] = "Bundle logs, config and diagnostics for reporting",

        // 驱动页
        ["设备"] = "Device",
        ["可更新"] = "Update available",
        ["需处理"] = "Needs attention",
        ["驱动包"] = "Driver package",
        ["尚未扫描"] = "Not scanned",
        ["设备驱动"] = "Device drivers",
        ["版本取自当前生效的 INF，并与本机驱动仓库逐项比对"] =
            "Versions come from the active INF and are compared against the local driver store",
        ["未检测到可管理的设备"] = "No manageable devices detected",
        ["最近驱动变更"] = "Recent driver changes",
        ["由本应用记录的驱动版本变化，用于排查意外回退"] =
            "Driver version changes recorded by this app, to trace unexpected rollbacks",
        ["暂无驱动变更记录"] = "No driver changes recorded",
        ["首次运行后会自动建立基线"] = "A baseline is created on first run",
        ["设备驱动档案"] = "Driver inventory",
        ["记录每台设备的 INF、版本与日期"] = "INF, version and date for each device",
        ["暂无驱动档案"] = "No driver inventory yet",
        ["页面只读取设备、INF 与驱动仓库，不会自动下载或替换驱动。确需更新时请使用 NVIDIA App、AMD Software 或 Intel 驱动支持助手；发现版本意外回退可查看左侧变更记录。"] =
            "This page only reads devices, INF files and the driver store; it never downloads or replaces drivers. Use NVIDIA App, AMD Software or Intel Driver & Support Assistant to update. Check the change history on the left for unexpected rollbacks.",
        ["刷新本地"] = "Refresh local",
        ["检测更新"] = "Check for updates",
        ["打开设备管理器"] = "Open Device Manager",
        ["管理"] = "Manage",
        ["厂商驱动"] = "Vendor driver",
        ["重新枚举设备与驱动仓库，不访问网络"] = "Re-enumerate devices and the driver store without network access",
        ["查询 Windows Update 中可用的驱动更新"] = "Check Windows Update for driver updates",
        ["重新绑定、切换或清理该设备的驱动包"] = "Rebind, switch or clean this device's driver package",
        ["打开厂商官方驱动页面"] = "Open the vendor's official driver page",

        // 游戏库
        ["本机游戏"] = "Local games",
        ["没有检测到游戏"] = "No games detected",
        ["支持 Steam / Epic / WeGame / Xbox；也可以手动选择任意 exe。"] =
            "Supports Steam / Epic / WeGame / Xbox; you can also add any exe manually.",
        ["本地"] = "Local",
        ["可启动"] = "Launchable",
        ["当前启动方案"] = "Current launch profile",
        ["尚未保存方案"] = "No profile saved",
        ["尚未保存专属方案，启动时使用系统默认策略。"] = "No per-game profile yet; launches use system defaults.",
        ["启动设置"] = "Launch settings",
        ["核心亲和"] = "Core affinity",
        ["CPU 优先级"] = "CPU priority",
        ["全屏独占"] = "Exclusive fullscreen",
        ["高性能 GPU"] = "High-performance GPU",
        ["管理员启动"] = "Run as administrator",
        ["启动参数：—"] = "Launch arguments: —",
        ["方案仅对该游戏生效。修改前会记录原值，可在「备份还原」中恢复系统设置。"] =
            "The profile applies only to this game. Original values are recorded before changes and can be restored in Backups.",
        ["选择左侧的游戏"] = "Select a game",
        ["选中后会显示它的启动方案、路径与快捷操作。双击列表项可直接编辑。"] =
            "The selection shows its launch profile, path and shortcuts. Double-click a row to edit.",
        ["单击固定到右侧详情"] = "Click to pin details on the right",
        ["重新扫描"] = "Rescan",
        ["返回游戏列表"] = "Back to list",
        ["启动游戏"] = "Launch game",
        ["编辑方案"] = "Edit profile",
        ["打开目录"] = "Open folder",
        ["从库移除"] = "Remove from library",
        ["手动添加游戏"] = "Add game manually",
        ["手动添加"] = "Add manually",
        ["搜索名称或路径..."] = "Search name or path...",
        ["选择任意 exe 加入游戏库"] = "Choose any exe to add",
        ["重新扫描 Steam / Epic / WeGame / Xbox 游戏"] = "Rescan Steam / Epic / WeGame / Xbox games",
        ["在资源管理器中定位该游戏的可执行文件"] = "Locate the game's executable in Explorer",
        ["按来源筛选游戏"] = "Filter by source",
        ["按方案状态筛选游戏"] = "Filter by profile status",
        ["游戏列表"] = "Game list",
        ["已生效 0"] = "Active 0",
        ["待优化 0"] = "Pending 0",
        ["不适用 0"] = "N/A 0",
        ["已选 0"] = "Selected 0",
        ["选择"] = "Select",
        ["状态"] = "Status",
        ["操作"] = "Action",
        ["编辑该游戏的启动方案"] = "Edit launch profile",
        ["按该游戏方案启动"] = "Launch with profile",

        // 优化项
        ["已选"] = "Selected",
        ["详情"] = "Details",
        ["收起"] = "Hide",
        ["已生效"] = "Active",
        ["检测中"] = "Checking",
        ["不适用"] = "N/A",
        ["需重启"] = "Restart needed",
        ["目标："] = "Target:",
        ["  目标："] = "  Target: ",
        ["目标值"] = "Target value",
        ["当前状态"] = "Current status",
        ["风险"] = "Risk",
        ["需要重启"] = "Restart required",
        ["需要重启后生效"] = "Takes effect after reboot",
        ["无需重启"] = "No restart needed",
        ["无依赖"] = "No dependencies",
        ["依赖项"] = "Dependencies",
        ["没有符合条件的优化项"] = "No matching optimizations",
        ["试试清空搜索词，或把分类、风险筛选恢复为全部。"] =
            "Clear the search, or reset category and risk filters to All.",
        ["未选择项目"] = "No item selected",
        ["应用前自动生成原值备份 · 预览不会写入系统"] = "Originals are backed up before applying · preview writes nothing",
        ["全选推荐"] = "Select recommended",
        ["清除选择"] = "Clear selection",
        ["载入"] = "Load",
        ["保存"] = "Save",
        ["复制 ID"] = "Copy ID",
        ["应用此项"] = "Apply this item",
        ["恢复最近备份"] = "Restore latest backup",
        ["预览所选"] = "Preview selected",
        ["应用所选"] = "Apply selected",
        ["搜索名称、分类或说明..."] = "Search name, category or description...",
        ["全部分类"] = "All categories",
        ["全部风险"] = "All risk levels",
        ["预设方案"] = "Presets",
        ["选中所有待优化的低风险项目"] = "Select all pending low-risk items",
        ["重新检测全部优化项"] = "Re-scan all optimizations",
        ["将方案中的项目设为选中"] = "Select items in the preset",
        ["把当前勾选项保存为自定义方案"] = "Save the current selection as a preset",
        ["勾选后预览或应用"] = "Check items to preview or apply",
        ["展开原值、目标值、依赖与上次应用时间"] = "Show originals, targets, dependencies and last applied time",
        ["撤销最近一次应用，会覆盖当前对应的系统设置"] = "Undo the last apply; overwrites the corresponding system settings",
        ["优化项列表"] = "Optimization list",
        ["展开或收起该项详情"] = "Expand or collapse details",
        ["查看详情"] = "View details",
        ["收起详情"] = "Hide details",
        ["上次应用"] = "Last applied",
        ["复制"] = "Copy",
        ["复制完整路径"] = "Copy full path",
        ["低风险"] = "Low risk",
        ["中风险"] = "Medium risk",
        ["高风险"] = "High risk",
        ["未知风险"] = "Unknown risk",
        ["尚未通过本工具应用"] = "Not applied by this tool yet",
        ["上次应用 {0}"] = "Last applied {0}",
        ["已生效 —"] = "Active —",
        ["待优化 —"] = "Pending —",
        ["不适用 —"] = "N/A —",
        ["已生效 {0}"] = "Active {0}",
        ["待优化 {0}"] = "Pending {0}",
        ["不适用 {0}"] = "N/A {0}",
        ["已选 {0}"] = "Selected {0}",
        ["显示 {0} / {1} 项"] = "Showing {0} / {1}",
        ["已选 {0} 项 · 低风险 {1} · 中风险 {2} · 高风险 {3}"] =
            "{0} selected · low {1} · medium {2} · high {3}",
        ["正在读取..."] = "Reading...",
        ["正在读取优化项"] = "Reading optimizations",
        ["正在读取当前系统状态，通常需要几秒。"] = "Reading the current system state; this takes a few seconds.",
        ["取消"] = "Cancel",
        ["关闭"] = "Close",
        ["确认应用"] = "Apply",
        ["变更预览"] = "Change preview",
        ["保存自定义方案"] = "Save custom preset",
        ["例如：我的竞技配置"] = "e.g. My competitive profile",
        ["状态读取失败"] = "Failed to read status",
        ["已选择推荐项"] = "Recommended selected",
        ["已勾选全部待优化的低风险项目。"] = "All pending low-risk items are checked.",
        ["请选择方案"] = "Select a preset",
        ["下拉框中没有可载入的预设方案。"] = "There is no preset to load in the list.",
        ["方案已载入"] = "Preset loaded",
        ["已载入「{0}」，共勾选 {1} 项。"] = "Loaded \"{0}\" with {1} item(s) checked.",
        ["没有选中项"] = "Nothing selected",
        ["请先勾选要保存的优化项。"] = "Check the items you want to save first.",
        ["名称不能为空"] = "Name required",
        ["请输入方案名称。"] = "Enter a preset name.",
        ["方案已保存"] = "Preset saved",
        ["「{0}」包含 {1} 项，已保存到本机 profiles.json。"] =
            "\"{0}\" contains {1} item(s) and is saved to profiles.json.",
        ["保存失败"] = "Save failed",
        ["正在刷新"] = "Refreshing",
        ["重新检测全部优化项状态..."] = "Re-checking all optimization states...",
        ["刷新完成"] = "Refresh complete",
        ["优化项状态已更新。"] = "Optimization states are updated.",
        ["刷新失败"] = "Refresh failed",
        ["应用「{0}」"] = "Apply \"{0}\"",
        ["目标：{0}\n风险：{1}\n\n应用前会自动生成原值备份与 .reg 快照，可在「备份还原」中撤销。"] =
            "Target: {0}\nRisk: {1}\n\nOriginal values and a .reg snapshot are backed up before applying; undo in Backups.",
        ["应用"] = "Apply",
        ["已复制 ID"] = "ID copied",
        ["{0} 已写入剪贴板。"] = "{0} copied to the clipboard.",
        ["复制失败"] = "Copy failed",
        ["时间未知"] = "Unknown time",
        ["请先勾选要预览的优化项。"] = "Check the items you want to preview first.",
        ["请先勾选要应用的优化项。"] = "Check the items you want to apply first.",
        ["应用所选优化"] = "Apply selected optimizations",
        ["将应用 {0} 项优化，其中 {1} 项为高风险。\n\n应用前会自动生成原值备份与 .reg 快照，可在「备份还原」中撤销。"] =
            "Will apply {0} optimization(s), including {1} high-risk item(s).\n\nOriginal values and a .reg snapshot are backed up before applying; undo in Backups.",
        ["将应用 {0} 项优化。\n\n应用前会自动生成原值备份与 .reg 快照，可在「备份还原」中撤销。"] =
            "Will apply {0} optimization(s).\n\nOriginal values and a .reg snapshot are backed up before applying; undo in Backups.",
        ["成功 {0} 项 · 失败 {1} 项"] = "{0} succeeded · {1} failed",
        ["回读校验：{0}/{1} 项一致"] = "Readback check: {0}/{1} match",
        ["回读不一致：{0}（期望 {1}，实际 {2}）"] = "Readback mismatch: {0} (expected {1}, actual {2})",
        ["已应用 {0} 项 · 失败 {1} 项"] = "{0} applied · {1} failed",
        ["优化已应用"] = "Optimizations applied",
        ["部分项目失败"] = "Some items failed",
        ["操作失败"] = "Operation failed",
        ["所选项目均已处于推荐值，无需变更。"] = "All selected items are already at the recommended values; nothing to change.",
        ["共 {0} 项将发生变更（预览不会写入系统）："] = "{0} item(s) will change (preview writes nothing):",
        ["当前：{0}  →  目标：{1}"] = "Current: {0}  →  Target: {1}",
        ["当前：{0}  →  目标：{1}  · 需重启"] = "Current: {0}  →  Target: {1}  · Restart needed",
        ["恢复最近备份"] = "Restore latest backup",
        ["将把最近一次应用的原值写回系统。此操作会修改注册表/服务/电源设置。\n\n确定继续吗？"] =
            "This writes the original values of the last apply back to the system and changes registry/service/power settings.\n\nContinue?",
        ["恢复完成"] = "Restore complete",
        ["打开主界面"] = "Open main window",
        ["退出"] = "Exit",
        ["刷新状态"] = "Refresh status",

        // 概览
        ["正在读取本机状态..."] = "Reading system status...",
        ["正在采集硬件与优化项状态。"] = "Collecting hardware and optimization status.",
        ["重启状态：读取中"] = "Restart: reading",
        ["安全与存储：读取中"] = "Security & storage: reading",
        ["应用推荐项"] = "Apply recommended",
        ["当前没有待优化项"] = "Nothing pending",
        ["还有可应用的优化项"] = "Optimizations available",
        ["推荐项均已生效。可以打开优化项手动复查，或预览当前配置。"] =
            "All recommendations are applied. Open Optimizations to review manually, or preview the current configuration.",
        ["{0} 项低风险推荐项可直接应用；应用前自动备份原值，可在「备份还原」中撤销。"] =
            "{0} low-risk recommendation(s) can be applied. Originals are backed up first and can be restored in Backups.",
        ["低风险推荐 {0} 项可应用"] = "{0} low-risk recommendation(s) ready",
        ["低风险推荐：暂无待应用项"] = "Low-risk recommendations: nothing pending",
        ["应用 {0} 项"] = "Apply {0}",
        ["暂无推荐项"] = "No recommendations",
        ["重启状态：等待重启后生效"] = "Restart: takes effect after reboot",
        ["重启状态：无需重启"] = "Restart: not required",
        ["安全与存储：未见异常"] = "Security & storage: no issues",
        ["安全与存储：{0} 项提示"] = "Security & storage: {0} notice(s)",
        ["显示设备 · "] = "Display · ",
        ["未识别到显示设备"] = "No display device detected",
        ["交流供电"] = "AC power",
        ["电池供电"] = "Battery",
        ["未知"] = "Unknown",
        ["可用 · 1 秒刷新"] = "Available · 1 s refresh",
        ["不可用"] = "Unavailable",
        ["暂无记录"] = "No record",
        ["{0} 项 · {1}"] = "{0} item(s) · {1}",
        ["检测到系统等待重启：{0}。部分优化需要重启后才会生效。"] =
            "The system has a pending restart: {0}. Some optimizations take effect after reboot.",
        ["记录"] = "Record",
        ["更新于 {0}"] = "Updated {0}",
        ["已生效 {0} / {1} 项可优化"] = "{0} / {1} optimizations applied",
        ["{0} 项不适用"] = "{0} not applicable",
        ["{0} 项检测中"] = "{0} checking",
        ["待优化占比 {0}"] = "Pending share {0}",
        ["待优化占比：正在读取本机状态"] = "Pending share: reading system status",
        ["待处理项"] = "Pending",
        ["重启"] = "Reboot",
        ["正在读取待处理项..."] = "Reading pending items...",
        ["没有待处理的优化项。"] = "No pending optimizations.",
        ["打开优化项列表查看这 {0} 项。"] = "Open the optimization list to review these {0} items.",
        ["还有 {0} 项"] = "{0} more",
        ["专用显卡 3D 引擎"] = "Discrete GPU 3D engine",
        ["GPU 数据不可用"] = "GPU data unavailable",
        ["{0} / {1} GB 已用"] = "{0} / {1} GB used",
        ["更新于 {0} · 0.25 秒采样"] = "Updated {0} · 0.25 s sampling",
        ["无需优化"] = "Nothing to apply",
        ["当前没有处于待优化状态的低风险项目。"] = "There are no pending low-risk items.",
        ["无需预览"] = "Nothing to preview",
        ["应用推荐优化"] = "Apply recommended optimizations",
        ["将应用 {0} 项低风险优化。\n\n应用前会自动生成 JSON 原值备份与 .reg 快照，可在「备份还原」中撤销。"] =
            "Will apply {0} low-risk optimization(s).\n\nOriginal values and a .reg snapshot are backed up first; undo in Backups.",
        ["备份：{0}"] = "Backup: {0}",
        ["{0} 条记录"] = "{0} records",
        [".reg 快照：{0}"] = ".reg snapshot: {0}",
        ["已创建系统还原点。"] = "System restore point created.",
        ["还原点未创建：{0}"] = "Restore point not created: {0}",
        ["GPU 采样"] = "GPU sampling",
        ["实时负载、优化进度与硬件状态。"] = "Live load, optimization progress and hardware status.",
        ["系统等待重启"] = "Restart pending",
        ["部分优化项需要重启后才能生效。"] = "Some optimizations take effect after a reboot.",
        ["引擎错误"] = "Engine error",
        ["游戏"] = "Games",
        ["选中一个游戏，查看它的启动方案；方案只对该游戏生效，可随时还原。"] =
            "Select a game to see its launch profile; the profile applies only to that game and can be restored anytime.",
        ["哪些项值得改：勾选后预览或应用，所有改动都记录原值、可还原。"] =
            "What is worth changing: check items to preview or apply; every change records originals and is reversible.",
        ["这是什么、是否可信：版本、能力范围与支持作者的方式。"] =
            "What this is and whether to trust it: version, capabilities and ways to support the author.",
        ["怎么安全回退：每次应用前都记录原值，可选择任意时间点恢复。"] =
            "How to roll back safely: originals are recorded before every apply, and any point can be restored.",
        ["硬件、电源、驱动、服务与安全状态的一次性核查。"] =
            "A one-shot check of hardware, power, drivers, services and security.",
        ["扫描本机设备与驱动仓库，核对版本与残留；更新判断只读取 Windows Update，不自动安装。"] =
            "Scans local devices and the driver store to check versions and leftovers; update checks only read Windows Update and never install automatically.",
        ["引擎输出与界面操作记录，只留在本机。"] = "Engine output and UI actions, kept on this machine only.",
        ["怎么改变程序行为：外观、托盘与配置文件，修改后立即保存。"] =
            "How to change behavior: appearance, tray and config files, saved immediately on change.",
        ["哪些程序会自启、后台在跑什么：只读展示，不在应用内结束进程。"] =
            "What starts automatically and what runs in the background: read-only, no process termination in the app.",
        ["所选项目均已处于推荐值，无需变更。"] = "All selected items are already at the recommended values; nothing to change.",

        // 日志
        ["等待日志..."] = "Waiting for log...",
        ["打开日志目录"] = "Open log folder",
        ["清理日志"] = "Clear logs",
        ["复制当前视图"] = "Copy current view",
        ["搜索日志内容"] = "Search logs",
        ["暂无日志。执行优化、恢复或诊断后会在此显示引擎输出。"] =
            "No logs yet. Engine output appears here after optimize, restore or diagnostics.",
        ["删除本机运行日志，不影响备份与优化记录"] = "Delete local logs; backups and optimization records are kept",
        ["仅看失败"] = "Failures only",
        ["自动刷新"] = "Auto refresh",

        // 概览
        ["等待首次采样"] = "Waiting for first sample",
        ["CPU 负载"] = "CPU load",
        ["最近 90 秒"] = "Last 90 seconds",
        ["读取中..."] = "Reading...",
        ["网络"] = "Network",
        ["上行 --"] = "Up --",
        ["供电"] = "Power",
        ["正在读取显示设备..."] = "Reading display devices...",
        ["优化进度"] = "Optimization progress",
        ["项待优化"] = "items pending",
        ["已加载 {0} 个优化项 · {1}"] = "Loaded {0} optimizations · {1}",
        ["正在读取硬件与优化项状态..."] = "Reading hardware and optimization status...",
        ["状态读取失败: {0}"] = "Failed to read status: {0}",
        ["已生效 -- 项"] = "-- active",
        ["正在读取本机状态..."] = "Reading system status...",
        ["正在采集硬件与优化项状态。"] = "Collecting hardware and optimization status.",
        ["低风险推荐 -- 项"] = "-- low-risk recommendations",
        ["重启状态：读取中"] = "Restart status: reading",
        ["安全与存储：读取中"] = "Security & storage: reading",
        ["硬件概览"] = "Hardware overview",
        ["正在读取设备信息..."] = "Reading device info...",
        ["安全与存储"] = "Security & storage",
        ["打开优化项"] = "Open optimizations",
        ["预览变更"] = "Preview changes",
        ["应用推荐项"] = "Apply recommended",
        ["完整诊断"] = "Full diagnostics",
        ["重新读取硬件与优化项状态"] = "Re-read hardware and optimization status",
        ["查看全部优化项并手动勾选"] = "View all optimizations and select manually",
        ["只读预演，不写入系统"] = "Read-only preview; writes nothing",
        ["应用全部低风险推荐项，应用前自动备份原值"] =
            "Apply all low-risk recommendations with automatic backup",

        // 概览补充（v26.5 补齐）
        ["一键优化推荐项"] = "Apply recommended optimizations",
        ["上次优化"] = "Last optimization",
        ["先看看会改什么"] = "Preview changes first",
        ["只读预演，不会写入系统"] = "Read-only preview; nothing is written to the system",
        ["处理器"] = "CPU",
        ["处理器占用"] = "CPU usage",
        ["实时资源"] = "Live resources",
        ["应用前自动备份原值，可随时在「备份还原」中恢复。"] =
            "Original values are backed up before every change and can be restored from Backups.",
        ["打开优化项列表，手动勾选要应用的项"] =
            "Open the optimization list and select items manually",
        ["打开备份还原"] = "Open backup & restore",
        ["打开完整诊断报告"] = "Open the full diagnostics report",
        ["显卡"] = "GPU",
        ["显卡 3D 负载"] = "GPU 3D load",
        ["显示器"] = "Display",
        ["显示输出"] = "Display output",
        ["查看全部优化项"] = "View all optimizations",
        ["查看备份并恢复到优化前的状态"] =
            "View backups and restore the pre-optimization state",
        ["查看诊断"] = "View diagnostics",
        ["正在检查..."] = "Checking...",
        ["正在读取设备..."] = "Reading devices...",
        ["正在采集硬件与优化项状态，通常需要几秒。"] =
            "Collecting hardware and optimization status; this usually takes a few seconds.",
        ["等待采样"] = "Waiting for sample",
        ["还没有优化记录"] = "No optimization history yet",
        ["还没有优化记录。"] = "No optimization history yet.",
        ["这台电脑"] = "This PC",
        ["这台电脑现在怎么样，需要做什么。"] =
            "Current status and what needs attention.",
        ["切换到英文界面"] = "Switch to English",
        ["界面语言：中文（点击切换到 English）"] =
            "Language: Chinese (click to switch to English)",
        [" · 最高 {0} Hz"] = " · up to {0} Hz",
        ["{0} GB 显存"] = "{0} GB VRAM",
        ["{0} 项优化 · {1}"] = "{0} optimizations · {1}",
        ["一键优化 {0} 项"] = "Optimize {0} items",
        ["全部已优化"] = "All optimized",
        ["共 {0} 项待处理，部分项目需要确认后再决定。"] =
            "{0} item(s) pending; some need review before applying.",
        ["共享内存"] = "Shared memory",
        ["其中 {0} 项低风险推荐，点一下就能应用，应用前自动备份。"] =
            "{0} low-risk recommendation(s) can be applied in one click; originals are backed up first.",
        ["刷新率未知"] = "Refresh rate unknown",
        ["已生效 {0} / {1} 项"] = "{0} / {1} optimizations active",
        ["打开优化项列表，逐项确认后再应用"] =
            "Open the optimization list and confirm items before applying",
        ["推荐项都已生效，可以放心开游戏。"] =
            "All recommendations are active; you're ready to play.",
        ["有 {0} 项提示，建议查看诊断报告。"] = "{0} warning(s); check the diagnostics report.",
        ["未发现需要处理的异常。"] = "No issues found.",
        ["未检测到"] = "Not detected",
        ["未检测到显示器"] = "No display detected",
        ["未识别到显卡"] = "No GPU detected",
        ["查看这 {0} 项"] = "View these {0} items",
        ["正在读取优化记录..."] = "Reading optimization history...",

        // 设置
        ["外观"] = "Appearance",
        ["主题会同时应用到主窗口与弹窗"] = "The theme applies to the main window and dialogs",
        ["界面主题"] = "Theme",
        ["深色适合游戏场景，浅色适合办公环境"] = "Dark suits gaming; light suits office work",
        ["窗口材质"] = "Window material",
        ["云母、云母 Alt 与液态玻璃直接透出 Windows 11 系统合成层，卡片与导航保持可读；系统不支持或开启高对比度时自动回退深空。"] =
            "Mica, Mica Alt and Liquid Glass reveal the Windows 11 composition layer while cards and navigation stay readable; unsupported systems or high contrast fall back to Deep Space.",
        ["深空"] = "Deep Space",
        ["纯本地渐变"] = "Local gradient",
        ["云母"] = "Mica",
        ["静态磨砂"] = "Static frost",
        ["云母 Alt"] = "Mica Alt",
        ["加深底色"] = "Deeper base",
        ["液态玻璃"] = "Liquid Glass",
        ["实时透光"] = "Live translucency",
        ["行为"] = "Behavior",
        ["控制窗口生命周期与提醒"] = "Window lifecycle and notifications",
        ["关闭时最小化到托盘"] = "Minimize to tray when closed",
        ["保留后台监控，可从托盘图标重新打开"] = "Keeps monitoring in the background; reopen from the tray icon",
        ["驱动变化提醒"] = "Driver change alerts",
        ["检测到驱动版本变化时给出提示"] = "Notify when a driver version changes",
        ["无障碍"] = "Accessibility",
        ["减弱动效"] = "Reduce motion",
        ["跟随系统设置，修改后立即生效"] = "Follows system settings; applies immediately",
        ["关闭数值滚动与入场淡入，界面直接呈现最终状态"] =
            "Disable number rolling and fades; show the final state directly",
        ["高对比度"] = "High contrast",
        ["跟随 Windows 高对比度设置；开启时使用系统色并停用窗口材质。"] =
            "Follows Windows high contrast; uses system colors and disables window materials.",
        ["存储与配置"] = "Storage & config",
        ["程序目录"] = "Program folder",
        ["配置文件"] = "Settings file",
        ["分享与便携包"] = "Share & portable package",
        ["一键导出当前程序为便携 ZIP，自动排除本机设置、备份、诊断与日志。"] =
            "Export the program as a portable ZIP, excluding local settings, backups, diagnostics and logs.",
        ["尚未导出便携包"] = "No portable package exported yet",
        ["上次导出位置"] = "Last export location",
        ["版本与更新"] = "Version & updates",
        ["WinUI 3 便携版 · 自包含运行，无需安装 .NET"] = "WinUI 3 portable · self-contained, no .NET install needed",
        ["权限：管理员"] = "Privileges: Administrator",
        ["权限：标准用户（只读模式，应用优化需要管理员权限）"] =
            "Privileges: Standard user (read-only; applying optimizations requires administrator)",
        ["当前以标准用户运行，应用优化需要管理员权限。请关闭应用后右键选择“以管理员身份运行”。"] =
            "Running as a standard user; applying optimizations requires administrator rights. Close the app and choose \"Run as administrator\".",
        ["当前以标准用户运行：优化项只能查看和预览，应用优化需要管理员权限。"] =
            "Running as a standard user: you can browse and preview optimizations, but applying them requires administrator rights.",
        ["以管理员身份重启"] = "Restart as administrator",
        ["无法获取管理员权限"] = "Could not get administrator rights",
        ["已取消提权或系统拒绝请求，界面仍以只读模式运行。"] =
            "Elevation was cancelled or denied; the app keeps running in read-only mode.",
        ["启动时请求管理员权限"] = "Request administrator rights at startup",
        ["启动时弹出 UAC 提权；关闭后固定以标准用户进入只读模式"] =
            "Shows a UAC prompt at startup; when off, the app always runs read-only as a standard user",
        ["已保存提权设置"] = "Elevation setting saved",
        ["下次启动会弹出 UAC 请求管理员权限。"] =
            "The next launch will prompt for administrator rights via UAC.",
        ["下次启动将以标准用户进入只读模式，不再弹出 UAC。"] =
            "The next launch will run read-only as a standard user without a UAC prompt.",
        ["界面框架 WinUI 3（Windows App SDK）"] =
            "UI WinUI 3 (Windows App SDK)",
        ["界面框架 WinUI 3（Windows App SDK） · 引擎 PowerShell 7"] =
            "UI WinUI 3 (Windows App SDK) · Engine PowerShell 7",
        ["界面框架 WinUI 3（Windows App SDK） · 引擎 Windows PowerShell 5.1（已弃用）"] =
            "UI WinUI 3 (Windows App SDK) · Engine Windows PowerShell 5.1 (deprecated)",
        ["界面框架 WinUI 3（Windows App SDK） · 未找到 PowerShell 引擎"] =
            "UI WinUI 3 (Windows App SDK) · PowerShell engine not found",
        ["更新通过 GitHub Releases 发布。便携版直接解压覆盖即可，配置与备份会保留在程序目录。"] =
            "Updates ship via GitHub Releases. Unzip over the portable copy; config and backups stay in the program folder.",
        ["重置"] = "Reset",
        ["仅重置外观与行为设置，不会删除备份、日志或游戏库。"] =
            "Resets appearance and behavior only; backups, logs and the game library are kept.",
        ["深色"] = "Dark",
        ["浅色"] = "Light",
        ["系统设置"] = "System",
        ["导出便携包"] = "Export portable package",
        ["打开导出位置"] = "Open export location",
        ["检查更新"] = "Check for updates",
        ["正在检查更新"] = "Checking for updates",
        ["正在查询 GitHub Releases..."] = "Querying GitHub Releases...",
        ["已是最新版本"] = "Up to date",
        ["当前 v{0} 已经是最新发布版本。"] = "v{0} is the latest release.",
        ["检查更新失败"] = "Update check failed",
        ["GitHub Releases 没有返回发布信息。"] = "GitHub Releases did not return release information.",
        ["GitHub Releases 没有返回发布信息。请稍后重试，或打开项目主页手动查看。"] =
            "GitHub Releases did not return release information. Try again later, or check Releases on the project page.",
        ["无法访问 GitHub Releases：{0}"] = "Could not reach GitHub Releases: {0}",
        ["请求超时：当前网络访问 GitHub 过慢，请稍后再试。"] =
            "The request timed out: GitHub is slow on this network. Try again later.",
        ["网络不可达或被代理拦截。请确认浏览器能打开 github.com；公司或校园网络可能需要代理。"] =
            "Network unreachable or blocked by a proxy. Check that a browser can open github.com; corporate or campus networks may need a proxy.",
        ["请稍后重试；如果持续失败，可以打开项目主页手动查看 Releases。"] =
            "Try again later; if it keeps failing, check Releases on the project page manually.",
        ["上次成功检查：{0}。"] = "Last successful check: {0}.",
        ["发现新版本 {0}"] = "New version {0}",
        ["当前版本 v{0}，最新版本 v{1}。"] = "Current v{0}, latest v{1}.",
        ["发布于 {0}"] = "Published {0}",
        ["更新说明"] = "Release notes",
        ["无更新说明。"] = "No release notes.",
        ["打开下载页"] = "Open download page",
        ["稍后"] = "Later",
        ["无法打开下载页"] = "Could not open the download page",
        ["恢复默认设置"] = "Restore defaults",
        ["恢复默认"] = "Restore defaults",
        ["将外观与行为设置恢复为默认值（深色主题、深空材质、关闭托盘、开启驱动提醒、启动时请求管理员权限、关闭减弱动效）。\n\n备份、日志与游戏库不会受影响。"] =
            "Reset appearance and behavior to defaults (dark theme, Deep Space material, tray off, driver alerts on, request administrator rights at startup, reduce motion off).\n\nBackups, logs and the game library are not affected.",
        ["已恢复默认设置"] = "Defaults restored",
        ["外观与行为设置已重置。"] = "Appearance and behavior settings were reset.",
        ["纯本地渐变背景，不依赖系统合成层"] = "Local gradient background; no system composition",
        ["使用 Windows 11 云母背景"] = "Windows 11 Mica background",
        ["Mica Alt：比云母更深的底色，文字与卡片对比更稳"] = "Mica Alt: deeper base with steadier text and card contrast",
        ["使用系统亚克力与高光层模拟液态玻璃"] = "System acrylic plus highlight layers simulate liquid glass",
        ["打开 Windows 辅助功能中的对比度设置"] = "Open Windows contrast settings",

        // 性能模式守护
        ["性能模式守护"] = "Performance mode guard",
        ["插电时自动把联想 ITS 切回极客模式；守护本身不需要管理员权限。"] =
            "Returns Lenovo ITS to Geek mode on AC power; the guard itself needs no administrator rights.",
        ["正在读取..."] = "Reading...",
        ["启用"] = "Enable",
        ["停用"] = "Disable",
        ["结束守护进程"] = "Stop guard process",
        ["移除启动项"] = "Remove startup item",
        ["恢复开机启动项"] = "Restore the startup shortcut",
        ["撤销开机启动项，不结束当前会话的守护进程"] =
            "Remove the startup shortcut without stopping the guard in this session",
        ["结束当前会话里运行守护脚本的 PowerShell 进程"] =
            "End the PowerShell process running the guard script in this session",
        ["把启动项移入回收站，脚本与日志保留"] =
            "Move the startup shortcut to the Recycle Bin; keep script and log",
        ["已启用 · 守护运行中"] = "Enabled · guard running",
        ["已启用 · 守护未运行"] = "Enabled · guard not running",
        ["已停用 · 不会随开机启动"] = "Disabled · will not start at sign-in",
        ["未安装"] = "Not installed",
        ["最近心跳：{0}"] = "Last heartbeat: {0}",
        ["暂无心跳记录"] = "No heartbeat yet",
        ["缺少守护脚本，启用后会在登录时报错。"] =
            "Guard script is missing; enabling it will fail at sign-in.",
        ["开机启动项仍在，但当前会话没有运行守护进程；注销或重新登录后会启动。"] =
            "The startup shortcut exists but the guard is not running; it starts after signing out or back in.",
        ["日志：{0}"] = "Log: {0}",
        ["启用守护失败"] = "Could not enable the guard",
        ["已启用性能模式守护"] = "Performance mode guard enabled",
        ["守护进程已在运行。"] = "The guard process is already running.",
        ["下次登录时自动运行；当前会话如需立即生效，请重新登录。"] =
            "It will start at next sign-in; sign in again if you need it immediately in this session.",
        ["停用守护失败"] = "Could not disable the guard",
        ["已停用性能模式守护"] = "Performance mode guard disabled",
        ["开机启动项已撤销；当前会话里已在运行的守护进程会在注销后结束。"] =
            "The startup shortcut was removed; a guard already running in this session ends when you sign out.",
        ["将结束当前登录会话里运行 pcm-mode-lock.ps1 的 PowerShell 进程。开机启动项不会被移除。"] =
            "This ends the PowerShell process running pcm-mode-lock.ps1. The startup shortcut stays.",
        ["结束进程"] = "End process",
        ["结束进程失败"] = "Could not end the process",
        ["没有找到运行中的守护进程"] = "No running guard process found",
        ["守护进程可能已经退出。"] = "The guard process may have already exited.",
        ["已结束守护进程"] = "Guard process ended",
        ["已结束 {0} 个守护进程。"] = "Ended {0} guard process(es).",
        ["移除性能模式守护"] = "Remove performance mode guard",
        ["启动项快捷方式会被放入回收站；脚本与日志保留，可随时重新启用。"] =
            "The startup shortcut goes to the Recycle Bin; script and log stay so you can re-enable it.",
        ["移入回收站"] = "Move to Recycle Bin",
        ["移除失败"] = "Removal failed",
        ["已移除启动项"] = "Startup item removed",
        ["快捷方式已移入回收站；脚本与日志保留，可随时重新启用。"] =
            "The shortcut is in the Recycle Bin; script and log stay so you can re-enable it.",

        // 首页守护卡片
        ["管理"] = "Manage",
        ["查看心跳与日志，结束进程或移除启动项"] =
            "View heartbeat and log; end the process or remove the startup item",
        ["守护运行中"] = "Guard running",
        ["已启用，等待启动"] = "Enabled, waiting to start",
        ["已停用 · 当前会话仍在运行"] = "Disabled · still running in this session",
        ["已停用"] = "Disabled",
        ["未启用"] = "Not enabled",
        ["插电时自动保持性能模式，无需管理员权限"] =
            "Keeps performance mode on AC power; no administrator rights needed",
        ["{0} · 心跳 {1}"] = "{0} · heartbeat {1}",
        ["{0} · 等待首次心跳"] = "{0} · waiting for first heartbeat",
        ["联想 ITS 极客模式"] = "Lenovo ITS Geek mode",
        ["Windows 最佳性能模式"] = "Windows Best performance mode",
        ["当前提供方：{0}"] = "Current provider: {0}",
        ["自动选择：检测到联想 ITS 时使用极客模式；其他品牌（惠普、戴尔、华硕等）使用 Windows 最佳性能模式。不需要管理员权限。"] =
            "Automatic: Geek mode when Lenovo ITS is present; other brands (HP, Dell, ASUS, etc.) use the Windows Best performance mode. No administrator rights needed.",
        ["启动守护失败"] = "Could not start the guard",
        ["守护进程已启动，插电时会自动切换并保持性能模式。"] =
            "The guard is running and keeps performance mode on AC power.",
        ["开机启动项已写入，但守护进程尚未运行；请重新登录或查看日志。"] =
            "The startup item is in place but the guard is not running yet; sign in again or check the log.",
        ["开机启动项已撤销；当前会话仍在运行的守护进程会在注销后结束。"] =
            "The startup item was removed; a guard still running in this session ends when you sign out.",

        // 启动项
        ["个自启项"] = "startup items",
        ["个后台进程"] = "background processes",
        ["Top 进程合计"] = "Top processes total",
        ["数据来自注册表 Run、启动文件夹与进程工作集"] =
            "Data from registry Run keys, Startup folders and process working sets",
        ["开机启动项"] = "Startup items",
        ["来自注册表 Run 与启动文件夹"] = "From registry Run keys and Startup folders",
        ["没有发现自启项"] = "No startup items found",
        ["注册表 Run 与启动文件夹都是空的，通常意味着系统很干净。"] =
            "Registry Run keys and Startup folders are empty, which usually means a clean system.",
        ["内存占用"] = "Memory usage",
        ["按工作集排序 · 条长表示相对最高占用"] = "Sorted by working set · bar length is relative to the largest",
        ["没有读到后台进程"] = "No background processes read",
        ["可能被系统权限拦截。点“刷新”重试，或到任务管理器查看。"] =
            "May be blocked by permissions. Click Refresh to retry, or check Task Manager.",
        ["启动文件夹"] = "Startup folder",
        ["任务管理器"] = "Task Manager",
        // 引擎输出的来源标签与进程状态
        ["注册表 · 本机"] = "Registry · This PC",
        ["注册表 · 本机(32位)"] = "Registry · This PC (32-bit)",
        ["注册表 · 当前用户"] = "Registry · Current user",
        ["注册表 · 仅一次"] = "Registry · Once",
        ["有窗口"] = "Windowed",
        ["后台"] = "Background",
        ["无窗口标题"] = "No window title",
        ["{0} 项"] = "{0} item(s)",
        ["共 {0} 个"] = "{0} total",

        // 顶栏筛选 / 通用
        ["刷新"] = "Refresh",
        ["全部风险"] = "All risk levels",
    };

    // 必须在英文表之后初始化：静态字段按声明顺序执行。
    private static readonly Dictionary<string, string> Chinese = BuildChinese();
    private static readonly List<System.Text.RegularExpressions.Regex> Templates = BuildTemplates();
    private static readonly List<System.Text.RegularExpressions.Regex> ChineseTemplates = BuildChineseTemplates();
}
