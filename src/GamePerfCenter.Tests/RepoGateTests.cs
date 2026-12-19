using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using static GamePerfCenter.Tests.RepoScan;
using GamePerfCenter.Core.Infrastructure;
using GamePerfCenter.Core.Models;
using GamePerfCenter.Core.Services;
using Microsoft.Win32;
using static GamePerfCenter.Tests.Harness;

namespace GamePerfCenter.Tests;

/// <summary>仓库级门禁：Kind 一致性、中英文词表覆盖、InfoBar 收口、可访问性与版本一致。</summary>
internal static class RepoGateTests
{
    internal static void Run()
    {
    // 仓库级一致性检查：引擎 Kind、界面文案
    var repoRoot = FindRepoRoot();
    Check("定位仓库根目录", repoRoot is not null);
    if (repoRoot is not null)
    {
        var engineText = File.ReadAllText(Path.Combine(repoRoot, "engine.ps1"));
        var coreText = File.ReadAllText(Path.Combine(repoRoot,
            "src", "GamePerfCenter.Core", "Services", "OptimizationExecutionService.cs"))
            + File.ReadAllText(Path.Combine(repoRoot,
                "src", "GamePerfCenter.Core", "Services", "OptimizationExecutionService.Kinds.cs"));
        var engineKinds = Regex.Matches(engineText, @"Kind\s*=\s*['""]([a-z0-9]+)['""]")
            .Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        var coreKinds = Regex.Matches(coreText,
                @"case ""([a-z0-9]+)"":|\[""([a-z0-9]+)""\]\s*=\s*new KindHandler")
            .Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)
            .ToHashSet(StringComparer.Ordinal);
        var missingKinds = engineKinds.Except(coreKinds).OrderBy(k => k).ToArray();
        Check("引擎 Kind 均有 Core 处理器", missingKinds.Length == 0,
            string.Join(",", missingKinds));
        Check("引擎 Kind 数量", engineKinds.Count >= 15, $"count={engineKinds.Count}");
        Check("诊断包包含界面日志与最近应用结果",
            engineText.Contains("winui.log") && engineText.Contains("crash.log")
            && engineText.Contains("state_last_apply.json"));

        // 引擎元数据英文覆盖：AO 定义与网卡规格表里的中文都必须有英文映射，
        // 否则英文界面会出现半中半英。新增引擎条目没写翻译会在这里失败。
        var termField = new Regex(@"\b(Cat|Name|TL|D)\s*=\s*(?:'([^']*)'|""((?:[^""\\]|\\.)*)"")");
        var missingTerms = new List<string>();
        foreach (var line in engineText.Split('\n'))
        {
            var isItem = line.Contains("AO @{") || (line.Contains("Id=") && line.Contains("Name="));
            if (!isItem) continue;
            foreach (Match m in termField.Matches(line))
            {
                var field = m.Groups[1].Value;
                var value = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value;
                if (!ContainsChinese(value)) continue;
                var translated = field switch
                {
                    "Cat" => EngineTerms.Category(value, true),
                    "Name" => EngineTerms.Name(value, true),
                    "TL" => EngineTerms.Target(value, true),
                    _ => EngineTerms.Description(value, true)
                };
                if (translated is null || ContainsChinese(translated))
                    missingTerms.Add($"{field}={value}");
            }
        }
        Check("引擎元数据均有英文映射", missingTerms.Count == 0,
            string.Join(" | ", missingTerms.Distinct().Take(6)));

        // 主链路（预演/应用/备份列表/还原）只允许走 Core。
        // 这里做源码级守卫，防止以后又把 PowerShell 回退加回来。
        var appStateText = File.ReadAllText(Path.Combine(repoRoot,
            "src", "GamePerfCenter", "Services", "AppState.cs"));
        var engineFallbacks = new[] { "\"apply\"", "\"restore\"", "\"restore_all\"", "\"backups\"" }
            .Where(appStateText.Contains).ToArray();
        Check("主链路不再回退 PowerShell 引擎", engineFallbacks.Length == 0,
            string.Join(",", engineFallbacks));

        // 词表按页面拆成多个 Localization.*.cs 分部文件，门禁必须合并全部文件后再比对。
        var localizationDir = Path.Combine(repoRoot, "src", "GamePerfCenter", "Services");
        var localizationFiles = Directory.EnumerateFiles(localizationDir, "Localization*.cs").ToArray();
        Check("词表分部文件齐备", localizationFiles.Length >= 9,
            string.Join(",", localizationFiles.Select(Path.GetFileName)));
        var dictText = string.Concat(localizationFiles.Select(File.ReadAllText));
        var keys = Regex.Matches(dictText, @"map\[@?""((?:[^""\\]|\\.)*)""\]\s*=\s*@?""")
            .Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        Check("词表条目可被门禁解析", keys.Count > 900, $"parsed={keys.Count}");

        var missingXaml = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(repoRoot, "src", "GamePerfCenter"),
                     "*.xaml", SearchOption.AllDirectories))
        {
            if (IsBuildPath(file)) continue;
            foreach (Match m in Regex.Matches(File.ReadAllText(file),
                         @"\b(?:Text|Header|Content|Title|Subtitle|Description|ToolTipService\.ToolTip|PlaceholderText|OnContent|OffContent|AutomationProperties\.Name)=""([^""]*)"""))
            {
                var value = m.Groups[1].Value.Trim();
                if (!ContainsChinese(value) || value.StartsWith('{')) continue;
                if (!keys.Contains(value)) missingXaml.Add($"{Path.GetFileName(file)}: {value}");
            }
        }
        Check("XAML 中文文案均有英文词条", missingXaml.Count == 0,
            string.Join(" | ", missingXaml.Distinct().Take(5)));

        var missingCode = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(repoRoot, "src", "GamePerfCenter"),
                     "*.cs", SearchOption.AllDirectories))
        {
            if (IsBuildPath(file)) continue;
            var text = File.ReadAllText(file);
            foreach (Match call in Regex.Matches(text, @"Localization\.(?:T|F)\s*\("))
            {
                // 实参可能是跨行条件表达式或 switch；按括号配对取整段再找中文字面量，
                // 避免 “Localization.T(条件 ? "中文" : "中文")” 这类写法漏检。
                var callArgs = string.Join("\n", ReadCallArguments(text, call.Index + call.Length - 1));
                foreach (Match lit in Regex.Matches(callArgs, @"""((?:[^""\\]|\\.)*)"""))
                {
                    var value = lit.Groups[1].Value;
                    if (!ContainsChinese(value) || keys.Contains(value)) continue;
                    var line = text[..call.Index].Count(c => c == '\n') + 1;
                    missingCode.Add($"{Path.GetFileName(file)}:{line}: {value}");
                }
            }
        }
        Check("代码中文文案均有英文词条", missingCode.Count == 0,
            string.Join(" | ", missingCode.Distinct().Take(6)));

        // 门禁：模型展示文本必须经过词表，不允许裸中文字面量。
        // 测试项目只引用 Core，无法运行时实例化 App 模型，这里用源码扫描守住同一条约束。
        var modelsPath = Path.Combine(repoRoot,
            "src", "GamePerfCenter", "Models", "Models.cs");
        var rawModelText = new List<string>();
        var modelLines = File.ReadAllLines(modelsPath);
        for (var i = 0; i < modelLines.Length; i++)
        {
            var code = StripLineComment(modelLines[i]);
            if (!HasChineseLiteral(code)) continue;
            if (code.Contains("Localization.T(") || code.Contains("Localization.F(") ||
                code.Contains("EngineTerms.")) continue;
            rawModelText.Add($"{i + 1}: {modelLines[i].Trim()}");
        }
        Check("模型展示文本均走词表", rawModelText.Count == 0,
            string.Join(" | ", rawModelText.Take(4)));

        // 门禁：不允许再手写 IsEnglish 文本分支；语言差异应下沉到 Localization 或 EngineTerms。
        var langBranches = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(repoRoot, "src", "GamePerfCenter"),
                     "*.cs", SearchOption.AllDirectories))
        {
            if (IsBuildPath(file) || Path.GetFileName(file).StartsWith("Localization", StringComparison.Ordinal)) continue;
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (!lines[i].Contains("Localization.IsEnglish")) continue;
                var window = string.Join("\n", lines.Skip(i).Take(3));
                if (HasChineseLiteral(window))
                    langBranches.Add($"{Path.GetFileName(file)}:{i + 1}");
            }
        }
        Check("语言切换不再手写文本分支", langBranches.Count == 0,
            string.Join(",", langBranches.Take(4)));

        // 门禁：提示条与状态栏文案必须命中词表；中文插值无法被 T 命中，直接判失败。
        var missingHelperText = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(repoRoot, "src", "GamePerfCenter"),
                     "*.cs", SearchOption.AllDirectories))
        {
            if (IsBuildPath(file) || Path.GetFileName(file).StartsWith("Localization", StringComparison.Ordinal)) continue;
            var text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text,
                         @"\b(?:ShowInfo|ShowError|ShowAction|SetStatus|SetStatusFormat)\s*\("))
            {
                foreach (var raw in ReadCallArguments(text, m.Index + m.Length - 1))
                {
                    var arg = raw.Trim();
                    var interpolated = arg.StartsWith("$\"");
                    if (!interpolated && !arg.StartsWith('"')) continue;
                    var value = UnwrapLiteral(arg, interpolated);
                    if (value is null || !ContainsChinese(value)) continue;
                    if (interpolated)
                        missingHelperText.Add($"{Path.GetFileName(file)}: 插值 {value}");
                    else if (!keys.Contains(value))
                        missingHelperText.Add($"{Path.GetFileName(file)}: {value}");
                }
            }
        }
        Check("提示条文案均走词表", missingHelperText.Count == 0,
            string.Join(" | ", missingHelperText.Distinct().Take(4)));

        // 门禁：UI 属性赋值的文案必须经过词表，覆盖代码创建的对话框与动态文本。
        // 只扫描赋值语句（排除 == 比较），数据比对（如诊断项名称）不受影响。
        var rawUiText = new List<string>();
        var uiPropPattern = new Regex(
            @"(?:\.(?:Text|Content|Title|PlaceholderText|Header|PrimaryButtonText|SecondaryButtonText|CloseButtonText|CommitButtonText)" +
            @"|(?:^|[{,])\s*(?:Text|Content|Title|PlaceholderText|Header|PrimaryButtonText|SecondaryButtonText|CloseButtonText|CommitButtonText|Name|Desc)" +
            @")\s*=(?!=)");
        foreach (var file in Directory.EnumerateFiles(Path.Combine(repoRoot, "src", "GamePerfCenter"),
                     "*.cs", SearchOption.AllDirectories))
        {
            if (IsBuildPath(file) || Path.GetFileName(file).StartsWith("Localization", StringComparison.Ordinal)) continue;
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                var code = StripLineComment(lines[i]);
                if (!uiPropPattern.IsMatch(code) || !HasChineseLiteral(code)) continue;
                if (code.Contains("Localization.T(") || code.Contains("Localization.F(") ||
                    code.Contains("EngineTerms.")) continue;
                rawUiText.Add($"{Path.GetFileName(file)}:{i + 1}");
            }
        }
        Check("UI 属性文案均走词表", rawUiText.Count == 0, string.Join(",", rawUiText.Take(4)));

        // 架构守卫：InfoBar 的 IsOpen 只能经由 InfoBarPresenter 修改。
        // 直接赋值会绕过“先收起再展开”的布局重建，导致提示条再次压住标题。
        var directInfoWrites = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(repoRoot, "src", "GamePerfCenter"),
                     "*.cs", SearchOption.AllDirectories))
        {
            if (IsBuildPath(file)) continue;
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (!Regex.IsMatch(lines[i], @"\.IsOpen\s*=")) continue;
                if (Path.GetFileName(file) == "InfoBarPresenter.cs") continue;
                if (lines[i].Contains("QaBypassCloseInfo")) continue;
                directInfoWrites.Add($"{Path.GetFileName(file)}:{i + 1}");
            }
        }
        Check("InfoBar IsOpen 只由 InfoBarPresenter 修改", directInfoWrites.Count == 0,
            string.Join(",", directInfoWrites.Take(5)));

        // 门禁：外观通知已合并为 IAppearanceAware，别再长出单方法的主题 / 语言接口。
        var legacyHooks = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(repoRoot, "src", "GamePerfCenter"),
                     "*.cs", SearchOption.AllDirectories))
        {
            if (IsBuildPath(file)) continue;
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (lines[i].Contains("IThemeAware") || lines[i].Contains("ILanguageAware"))
                    legacyHooks.Add($"{Path.GetFileName(file)}:{i + 1}");
            }
        }
        Check("外观通知统一走 IAppearanceAware", legacyHooks.Count == 0,
            string.Join(",", legacyHooks.Take(5)));

        // 门禁：引擎回执不得以裸 JsonElement 交给页面。
        var rawJsonReplies = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(repoRoot, "src", "GamePerfCenter"),
                     "Services", SearchOption.TopDirectoryOnly))
        {
            var text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, @"public\s+Task<JsonElement>\s+(\w+)"))
                rawJsonReplies.Add($"{Path.GetFileName(file)}:{m.Groups[1].Value}");
        }
        Check("服务层不再暴露裸 JsonElement 回执", rawJsonReplies.Count == 0,
            string.Join(",", rawJsonReplies.Take(5)));

        // 门禁：页面只依赖 IAppShell，不认识 MainWindow 本身，避免外壳与页面互相依赖。
        var shellLeaks = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(repoRoot, "src", "GamePerfCenter", "Pages"),
                     "*.cs", SearchOption.TopDirectoryOnly))
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (lines[i].Contains("MainWindow")) shellLeaks.Add($"{Path.GetFileName(file)}:{i + 1}");
            }
        }
        Check("页面不直接依赖 MainWindow", shellLeaks.Count == 0,
            string.Join(",", shellLeaks.Take(5)));

        var defaultOpen = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(repoRoot, "src", "GamePerfCenter"),
                     "*.xaml", SearchOption.AllDirectories))
        {
            if (IsBuildPath(file)) continue;
            if (Regex.IsMatch(File.ReadAllText(file), @"IsOpen=""True""")) defaultOpen.Add(Path.GetFileName(file));
        }
        Check("InfoBar 不在 XAML 中默认展开", defaultOpen.Count == 0, string.Join(",", defaultOpen));

        // 可访问性守卫：只有图标、没有文字的按钮必须补 AutomationProperties.Name，
        // 否则读屏软件只能读出“按钮”。
        var iconButtons = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(repoRoot, "src", "GamePerfCenter"),
                     "*.xaml", SearchOption.AllDirectories))
        {
            if (IsBuildPath(file)) continue;
            var text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, @"(?s)<Button\b(?<attrs>[^>]*)>(?<inner>.*?)</Button>"))
            {
                var inner = m.Groups["inner"].Value;
                if (!Regex.IsMatch(inner, @"<(?:FontIcon|SymbolIcon|PathIcon)\b")) continue;
                if (inner.Contains("Text=\"")) continue;
                var attrs = m.Groups["attrs"].Value;
                if (Regex.IsMatch(attrs, @"AutomationProperties\.Name=""[^""]+""")) continue;
                var name = Regex.Match(attrs, @"x:Name=""([^""]+)""");
                iconButtons.Add($"{Path.GetFileName(file)}:{(name.Success ? name.Groups[1].Value : "button")}");
            }
        }
        Check("图标按钮都有可访问性名称", iconButtons.Count == 0,
            string.Join(" | ", iconButtons.Take(8)));

        var propsText = File.ReadAllText(Path.Combine(repoRoot, "Directory.Build.props"));
        var appVersion = Regex.Match(propsText, @"<AppVersion>\s*([^<]+?)\s*</AppVersion>")
            .Groups[1].Value;
        var issText = File.ReadAllText(Path.Combine(repoRoot, "installer", "GamePerfCenter.iss"));
        var issVersion = Regex.Match(issText, @"#define\s+MyAppVersion\s+""([^""]+)""")
            .Groups[1].Value;
        Check("安装包版本与 Directory.Build.props 一致",
            !string.IsNullOrEmpty(appVersion) && appVersion == issVersion,
            $"props={appVersion}, iss={issVersion}");
    }
    }
}
