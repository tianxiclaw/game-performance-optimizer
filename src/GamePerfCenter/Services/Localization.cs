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
public static partial class Localization
{
    public static string Language { get; private set; } = "zh";

    public static bool IsEnglish => Language == "en";

    /// <summary>列表连接符：中文用顿号，英文用逗号加空格。</summary>
    public static string ListSeparator => IsEnglish ? ", " : "、";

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

    /// <summary>英文词表由各分区文件贡献，运行时只组装一次。</summary>
    private static Dictionary<string, string> BuildEnglish()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        AddEnglishShell(map);
        AddEnglishOverview(map);
        AddEnglishItems(map);
        AddEnglishGames(map);
        AddEnglishDrivers(map);
        AddEnglishBackup(map);
        AddEnglishDiagnostics(map);
        AddEnglishLog(map);
        AddEnglishSettings(map);
        return map;
    }

    private static readonly Dictionary<string, string> English = BuildEnglish();

    // 必须在英文表之后初始化：静态字段按声明顺序执行。
    private static readonly Dictionary<string, string> Chinese = BuildChinese();
    private static readonly List<System.Text.RegularExpressions.Regex> Templates = BuildTemplates();
    private static readonly List<System.Text.RegularExpressions.Regex> ChineseTemplates = BuildChineseTemplates();
}
