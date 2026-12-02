using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GamePerfCenter.Core.Infrastructure;
using GamePerfCenter.Core.Models;
using GamePerfCenter.Core.Services;
using Microsoft.Win32;

// 无外部依赖的功能测试：覆盖驱动版本比较、硬件 ID 归一化与注册表路径解析。
// 运行：dotnet run --project src/GamePerfCenter.Tests -c Release
// 约定：退出码 0 表示全部通过，1 表示存在失败。

var failures = new List<string>();
var passed = 0;

void Check(string name, bool ok, string? detail = null)
{
    if (ok)
    {
        passed++;
        return;
    }
    failures.Add(detail is null ? name : $"{name} -> {detail}");
}

void Equal<T>(string name, T expected, T actual)
{
    Check(name, EqualityComparer<T>.Default.Equals(expected, actual), $"expected={expected}, actual={actual}");
}

// DriverUtils: 硬件 ID 归一化
Equal("HardwareBase 去除 REV 并大写",
    @"PCI\VEN_10DE&DEV_2684",
    DriverUtils.HardwareBase(@"pci\ven_10de&dev_2684&rev_a1"));
Equal("HardwareBase 空值", "", DriverUtils.HardwareBase("  "));

// DriverUtils: 版本解析与比较
Equal("VersionParts 常规", "31,0,101,5333", string.Join(",", DriverUtils.VersionParts("31.0.101.5333")));
Equal("VersionParts 无效", 0, DriverUtils.VersionParts("abc").Length);
Check("CompareVersion 1.2 < 1.10", DriverUtils.CompareVersion("1.2", "1.10") < 0);
Check("CompareVersion 1.2.0 == 1.2", DriverUtils.CompareVersion("1.2.0", "1.2") == 0);
Check("CompareVersion 空值按 0 处理", DriverUtils.CompareVersion(null, "0.0.1") < 0);

// UpdateService: 版本更新判定与 Releases 解析
Check("IsNewer 26.5 < 26.6", UpdateService.IsNewer("26.5", "v26.6"));
Check("IsNewer 26.5 == v26.5", !UpdateService.IsNewer("26.5", "v26.5"));
Check("IsNewer 26.5.2 > 26.5", !UpdateService.IsNewer("26.5.2", "26.5"));
Check("IsNewer 26.5 < 26.5.1", UpdateService.IsNewer("26.5", "26.5.1"));
Check("IsNewer 空最新版本不误报", !UpdateService.IsNewer("26.5", ""));
var release = UpdateService.ParseRelease("""
{"tag_name":"v26.6","name":"26.6","html_url":"https://example.test/r","body":"notes","published_at":"2026-12-01T08:00:00Z"}
""");
Check("ParseRelease 读取标签与地址",
    release is { Tag: "v26.6", Url: "https://example.test/r", Notes: "notes" });
Check("ParseRelease 解析发布时间", release?.PublishedAt?.Year == 2026);
Check("ParseRelease 错误响应返回空", UpdateService.ParseRelease("""{"message":"Not Found"}""") is null);
Check("ParseRelease 非法 JSON 返回空", UpdateService.ParseRelease("{not json") is null);

// BackupPolicy: 保留份数只接受预设值
Equal("BackupPolicy 默认保留 10 份", 10, BackupPolicy.DefaultKeep);
Equal("BackupPolicy 接受 20", 20, BackupPolicy.NormalizeKeep(20));
Equal("BackupPolicy 非法值回退默认", 10, BackupPolicy.NormalizeKeep(12));
Equal("BackupPolicy 负数回退默认", 10, BackupPolicy.NormalizeKeep(-5));

// OptimizationStatus: 状态与风险的唯一解码口
Equal("Status 归一 ok", "ok", OptimizationStatus.Normalize(" OK "));
Equal("Status 归一 med 风险", "mid", OptimizationStatus.NormalizeRisk("med"));
Equal("Status 待优化文案", "待优化", OptimizationStatus.TextKey("no"));
Check("Status checking 需要关注", OptimizationStatus.IsActionable("checking"));
Check("Status low + checking 算推荐", OptimizationStatus.IsRecommended("low", "checking"));
Check("Status 高风险不推荐", !OptimizationStatus.IsRecommended("high", "no"));
var statusCounts = OptimizationStatus.Count(new[] { "ok", "no", "checking", "na", "weird" });
Equal("Counts total", 5, statusCounts.Total);
Equal("Counts applied", 1, statusCounts.Applied);
Equal("Counts pending", 1, statusCounts.Pending);
Equal("Counts checking", 1, statusCounts.Checking);
Equal("Counts not applicable", 1, statusCounts.NotApplicable);
Equal("Counts actionable", 2, statusCounts.Actionable);
Equal("Diag Yellow 归一 warn", "warn", DiagnosticLevel.Normalize("Yellow"));
Check("Diag Gray 不算异常", !DiagnosticLevel.IsBad("Gray") && !DiagnosticLevel.IsWarn("Gray"));

// PerformanceGuardService: 启动项状态、启停与日志心跳
var guardRoot = Path.Combine(Path.GetTempPath(), "gpc-guard-" + Guid.NewGuid().ToString("N"));
var guardStartup = Path.Combine(guardRoot, "Startup");
var guardTools = Path.Combine(guardRoot, "Tools");
Directory.CreateDirectory(guardStartup);
Directory.CreateDirectory(guardTools);
var guard = new PerformanceGuardService(guardStartup, guardTools,
    @"Local\GamePerfCenterPcmModeLockTest_" + Guid.NewGuid().ToString("N"));

var guardInitial = guard.Detect();
Equal("Guard 初始未安装", PerformanceGuardState.NotInstalled, guardInitial.State);
Check("Guard 未运行", !guardInitial.Running);
Check("Guard 无心跳", guardInitial.LastHeartbeat is null);
Check("Guard 初始无脚本", !File.Exists(guard.ScriptPath));

Check("Guard 写入内置脚本", guard.EnsureScript(out _) && File.Exists(guard.ScriptPath));
var guardScript = File.ReadAllText(guard.ScriptPath);
Check("Guard 脚本包含联想 ITS 提供方", guardScript.Contains("lenovo-its", StringComparison.OrdinalIgnoreCase));
Check("Guard 脚本包含电源计划提供方", guardScript.Contains("power-plan", StringComparison.OrdinalIgnoreCase));
Check("Guard 脚本优先使用电源模式 overlay",
    guardScript.Contains("PowerSetActiveOverlayScheme", StringComparison.Ordinal));
Check("Guard 脚本使用最佳性能模式 GUID",
    guardScript.Contains("ded574b5-45a0-4f42-8737-46345c09c238", StringComparison.OrdinalIgnoreCase));
Check("Guard 脚本记录应用方式", guardScript.Contains("mode=$mode", StringComparison.Ordinal));
var guardBytes = File.ReadAllBytes(guard.ScriptPath);
Check("Guard 脚本带 UTF-8 BOM",
    guardBytes.Length > 3 && guardBytes[0] == 0xEF && guardBytes[1] == 0xBB && guardBytes[2] == 0xBF);

Check("Guard 启用创建启动项", guard.Enable(out _) && File.Exists(guard.ShortcutPath));
Equal("Guard 启用后状态", PerformanceGuardState.Enabled, guard.Detect().State);

File.WriteAllText(guard.LogPath,
    "2026-11-23 22:36:47  applied provider=power-plan reason=heartbeat\r\n");
var guardEnabled = guard.Detect();
Check("Guard 读取最近心跳", guardEnabled.LastHeartbeat is not null);
Check("Guard 读取日志末行", guardEnabled.LastLine?.Contains("heartbeat") == true);
Check("Guard 解析提供方", guardEnabled.Provider == "power-plan");
Check("Guard 标记脚本存在", guardEnabled.ScriptPresent);

Check("Guard 停用启动项",
    guard.Disable(out _) && File.Exists(guard.DisabledShortcutPath) && !File.Exists(guard.ShortcutPath));
Equal("Guard 停用后状态", PerformanceGuardState.Disabled, guard.Detect().State);
Check("Guard 启用恢复启动项",
    guard.Enable(out _) && File.Exists(guard.ShortcutPath) && !File.Exists(guard.DisabledShortcutPath));
Check("Guard 移除启动项",
    guard.Remove(out _) && !File.Exists(guard.ShortcutPath) && !File.Exists(guard.DisabledShortcutPath));
Equal("Guard 移除后状态", PerformanceGuardState.NotInstalled, guard.Detect().State);
try { Directory.Delete(guardRoot, true); } catch { }

// DriverUtils: pnputil 版本串拆分
var split = DriverUtils.SplitDriverVersion("03/14/2024 31.0.101.5333");
Equal("SplitDriverVersion 日期", "2024/3/14", split.Date);
Equal("SplitDriverVersion 版本", "31.0.101.5333", split.Version);
var rawOnly = DriverUtils.SplitDriverVersion("only-version-text");
Equal("SplitDriverVersion 无法拆分时保留原文", "only-version-text", rawOnly.Version);
Equal("NormalizeDate 兼容短横线", "2024/3/14", DriverUtils.NormalizeDate("2024-03-14"));

// DriverUtils: 硬件 ID 匹配
Check("HardwareMatches 前缀兼容", DriverUtils.HardwareMatches(
    @"PCI\VEN_10DE&DEV_2684&SUBSYS_12345678", @"PCI\VEN_10DE&DEV_2684"));
Check("HardwareMatches 空值不匹配", !DriverUtils.HardwareMatches("", @"PCI\VEN_10DE"));

// RegistryLocation: 路径解析
Check("RegistryLocation 解析 HKLM", RegistryLocation.TryParse(@"HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip", out var hklm)
    && hklm.Hive == RegistryHive.LocalMachine
    && hklm.SubKey == @"SYSTEM\CurrentControlSet\Services\Tcpip");
Check("RegistryLocation 解析 Registry::HKEY_USERS", RegistryLocation.TryParse(@"Registry::HKEY_USERS\S-1-5-21\Software", out var hku)
    && hku.Hive == RegistryHive.Users
    && hku.SubKey == @"S-1-5-21\Software");
Check("RegistryLocation 解析 HKCU 冒号", RegistryLocation.TryParse(@"HKCU:Software\Microsoft", out var hkcu)
    && hkcu.Hive == RegistryHive.CurrentUser
    && hkcu.SubKey == @"Software\Microsoft");
Check("RegistryLocation 拒绝普通路径", !RegistryLocation.TryParse(@"C:\Temp", out _));

var regPath = new RegistryLocation(RegistryHive.LocalMachine, @"SYSTEM\Test");
Equal("ToRegExePath", @"HKEY_LOCAL_MACHINE\SYSTEM\Test", regPath.ToRegExePath());
Equal("ToPowerShellPath", @"HKLM:\SYSTEM\Test", regPath.ToPowerShellPath());

// RegistryValueSnapshot: 值转换
Equal("AsUInt32 整数", 42u, new RegistryValueSnapshot(true, 42, RegistryValueKind.DWord).AsUInt32());
Equal("AsUInt32 字符串", 7u, new RegistryValueSnapshot(true, "7", RegistryValueKind.String).AsUInt32());
Equal("AsUInt32 缺失", 0u, new RegistryValueSnapshot(false, null, RegistryValueKind.Unknown).AsUInt32());
Equal("AsText 字符串数组", "a;b", new RegistryValueSnapshot(true, new[] { "a", "b" }, RegistryValueKind.MultiString).AsText());

// OptimizationCatalogService: 项目录解析
const string catalogJson = """
    {
      "version": "v5.0",
      "context": { "machine": "TEST-PC", "osBuild": 22631 },
      "items": [
        { "Id": "t_reg", "Cat": "测试", "Name": "示例", "Kind": "reg",
          "T": 1, "TL": "开启(1)", "R": "low", "E": true }
      ]
    }
    """;
var catalog = OptimizationCatalogService.Parse(catalogJson);
Equal("Catalog 解析项数", 1, catalog.Items.Count);
Equal("Catalog 解析 Kind", "reg", catalog.Items[0].Kind);
Equal("Catalog 解析 TargetUInt32", 1u, catalog.Items[0].TargetUInt32);
Equal("Catalog 解析上下文", "TEST-PC", catalog.Context.Machine);

// OptimizationCatalogService: 磁盘缓存优先，引擎未更新时不应重新生成
var cacheRoot = Path.Combine(Path.GetTempPath(), "gpc_catalog_cache_" + Guid.NewGuid().ToString("N"));
try
{
    Directory.CreateDirectory(Path.Combine(cacheRoot, "data"));
    var fakeEngine = Path.Combine(cacheRoot, "optimize.ps1");
    File.WriteAllText(fakeEngine, "# 不生成目录的假引擎", new UTF8Encoding(false));
    var cacheFile = Path.Combine(cacheRoot, "data", "catalog.json");
    File.WriteAllText(cacheFile, catalogJson, new UTF8Encoding(false));

    var catalogService = new OptimizationCatalogService(cacheRoot, fakeEngine);
    var cachedCatalog = catalogService.Load();
    Equal("Catalog 命中磁盘缓存", 1, cachedCatalog.Items.Count);
    Equal("Catalog 缓存上下文", "TEST-PC", cachedCatalog.Context.Machine);

    // 引擎比缓存新时必须失效，落到真实生成流程（假引擎没有产物，应当失败）。
    File.SetLastWriteTimeUtc(fakeEngine, DateTime.UtcNow.AddMinutes(1));
    var invalidated = false;
    try { catalogService.Load(); }
    catch { invalidated = true; }
    Check("Catalog 引擎更新后缓存失效", invalidated);
}
finally
{
    try { Directory.Delete(cacheRoot, true); } catch { }
}

// OptimizationExecutionService: 备份写入与还原解析
var tempRoot = Path.Combine(Path.GetTempPath(), "gpc_tests_" + Guid.NewGuid().ToString("N"));
var backupDir = Path.Combine(tempRoot, "backups");
var service = new OptimizationExecutionService(tempRoot, backupDir, "S-1-5-21-TEST");
try
{
    var record = new OptimizationBackupRecord
    {
        Id = "t_reg", Kind = "reg", P = @"HKCU:\Software\GamePerfCenter.Tests",
        V = "Example", VT = "DWord", OV = JsonSerializer.SerializeToElement(7), OE = true
    };
    var backupPath = service.WriteBackup(new[] { record });
    Check("WriteBackup 生成文件", File.Exists(backupPath));

    var backup = JsonSerializer.Deserialize<OptimizationBackupFile>(
        File.ReadAllText(backupPath, Encoding.UTF8),
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
    Equal("备份格式版本", "v5.0", backup?.Version);
    Equal("备份记录数", 1, backup?.Records.Count ?? 0);
    Equal("备份原始值", 7, JsonValue.ToInt32(backup!.Records[0].OV) ?? -1);

    var restore = service.Restore(backupPath, dryRun: true);
    Equal("dry-run 还原成功数", 1, restore.Ok);
    Equal("dry-run 还原失败数", 0, restore.Fail);
    Equal("dry-run 还原记录数", 1, restore.Records);

    var second = service.WriteBackup(new[] { record });
    Check("同一秒内备份文件名不冲突",
        !string.Equals(backupPath, second, StringComparison.OrdinalIgnoreCase));

    Check("DeleteBackup 拒绝目录外文件",
        !service.DeleteBackup(Path.Combine(tempRoot, "backup_outside.json")));
    var nonBackup = Path.Combine(backupDir, "state_last_apply.json");
    File.WriteAllText(nonBackup, "{}");
    Check("DeleteBackup 拒绝非备份文件", !service.DeleteBackup(nonBackup));
    Check("DeleteBackup 拒绝上跳路径",
        !service.DeleteBackup(Path.Combine(backupDir, "..", "backup_evil.json")));
    Check("DeleteBackup 删除备份", service.DeleteBackup(second) && !File.Exists(second));
    Check("DeleteBackup 后列表不再包含该备份",
        service.GetBackups().All(b => !string.Equals(b.Path, second, StringComparison.OrdinalIgnoreCase)));

    var emptyPath = Path.Combine(tempRoot, "empty.json");
    File.WriteAllText(emptyPath, "{\"version\":\"v5.0\",\"records\":[]}");
    var emptyThrew = false;
    try { service.Restore(emptyPath, dryRun: true); }
    catch (InvalidOperationException) { emptyThrew = true; }
    Check("空备份被拒绝", emptyThrew);

    var badPath = Path.Combine(tempRoot, "bad.json");
    File.WriteAllText(badPath, "not json");
    var badThrew = false;
    try { service.Restore(badPath, dryRun: true); }
    catch (InvalidOperationException) { badThrew = true; }
    Check("损坏备份被拒绝", badThrew);

    // 旧版引擎备份使用 Path/Name 等字段名，Core 必须能直接读取，
    // 这样收掉 PowerShell 还原回退后，历史备份仍然可用。
    var legacyPath = Path.Combine(tempRoot, "legacy.json");
    File.WriteAllText(legacyPath, """
        {"Time":"2026-01-01T00:00:00","Version":"v5.0","Records":[
          {"Id":"old_reg","Kind":"reg","Path":"HKCU:\\Software\\GamePerfCenter.Tests","Name":"Example","VT":"DWord","OV":9,"OE":true}
        ]}
        """);
    var legacy = service.Restore(legacyPath, dryRun: true);
    Equal("旧备份可还原记录数", 1, legacy.Records);
    var legacyData = JsonSerializer.Deserialize<OptimizationBackupFile>(
        File.ReadAllText(legacyPath, Encoding.UTF8),
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
    Equal("旧备份 Path 字段", @"HKCU:\Software\GamePerfCenter.Tests",
        legacyData!.Records[0].GetString("Path"));
    Equal("旧备份 Name 字段", "Example", legacyData.Records[0].GetString("Name"));
}
finally
{
    try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
}

// OptimizationExecutionService: 备份失败时必须中止写入
var blockedRoot = Path.Combine(Path.GetTempPath(), "gpc_block_" + Guid.NewGuid().ToString("N"));
var blockedFile = Path.Combine(blockedRoot, "blocked");
Directory.CreateDirectory(blockedRoot);
File.WriteAllText(blockedFile, "x");
try
{
    var failing = new OptimizationExecutionService(blockedRoot, blockedFile, "S-1-5-21-TEST");
    var item = new OptimizationItem
    {
        Id = "t_regdel", Kind = "regdel", Name = "test",
        P = @"HKCU:\Software\GamePerfCenter.Tests\NoSuch", V = "NoSuchValue"
    };
    var result = failing.Apply(new OptimizationContext(), new[] { item },
        new OptimizationApplyOptions { NoRegSnapshot = true });
    Equal("备份失败时中止应用", 0, result.Ok);
    Check("备份失败写入错误", result.Errors.Any(e => e.Stage == "backup"));
    Check("备份失败时失败计数", result.Fail > 0);
}
finally
{
    try { Directory.Delete(blockedRoot, true); } catch { }
}

// OptimizationExecutionService: 写入后回读校验带证据
var verifyRoot = Path.Combine(Path.GetTempPath(), "gpc_verify_" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(verifyRoot);
try
{
    const string verifyKey = @"Software\GamePerfCenter.Tests\Verify";
    using (var key = Registry.CurrentUser.CreateSubKey(verifyKey))
        key?.SetValue("Flag", 0, RegistryValueKind.DWord);

    var verifyService = new OptimizationExecutionService(verifyRoot,
        Path.Combine(verifyRoot, "backups"), "S-1-5-21-TEST");
    var verifyItem = new OptimizationItem
    {
        Id = "t_verify", Kind = "reg", Name = "回读校验",
        P = @"HKCU:\" + verifyKey, V = "Flag", VT = "DWord",
        TargetValue = JsonSerializer.SerializeToElement(1)
    };
    var applied = verifyService.Apply(new OptimizationContext(), new[] { verifyItem },
        new OptimizationApplyOptions { NoBackup = true, NoRegSnapshot = true });
    Equal("回读校验成功计数", 1, applied.Ok);
    Equal("回读校验证据数量", 1, applied.Verifications.Count);
    Check("回读校验证据一致",
        applied.Verifications.Count == 1 && applied.Verifications[0].Ok
        && applied.Verifications[0].Actual == "1",
        applied.Verifications.FirstOrDefault()?.Actual);
    using (var key = Registry.CurrentUser.OpenSubKey(verifyKey))
        Equal("回读校验写入生效", 1, key?.GetValue("Flag"));
}
finally
{
    try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\GamePerfCenter.Tests\Verify", false); } catch { }
    try { Directory.Delete(verifyRoot, true); } catch { }
}
// TextMatch: 优化项与游戏库共用的筛选规则
Check("TagMatches 空筛选视为全部", TextMatch.TagMatches("", "GPU") && TextMatch.TagMatches(null, "GPU"));
Check("TagMatches 不区分大小写", TextMatch.TagMatches("gpu", "GPU"));
Check("TagMatches 不同值不命中", !TextMatch.TagMatches("内存", "GPU"));
Check("FieldsContain 空关键词命中", TextMatch.FieldsContain("  ", null, ""));
Check("FieldsContain 命中任一字段", TextMatch.FieldsContain("hags", "示例", "HAGS 硬件加速"));
Check("FieldsContain 不跨字段拼接", !TextMatch.FieldsContain("示例 HAGS", "示例", "HAGS"));

// 仓库级一致性检查：引擎 Kind、界面文案
// RestoreVerification: 还原回读比对（纯比较，不触碰注册表）
Check("回读 DWord 一致",
    RestoreVerification.CompareRegistry("Start",
        new RegistryValueSnapshot(true, 2, RegistryValueKind.DWord),
        "DWord", JsonSerializer.SerializeToElement(2u), true) is null);
Check("回读 DWord 不一致会报差异",
    RestoreVerification.CompareRegistry("Start",
        new RegistryValueSnapshot(true, 3, RegistryValueKind.DWord),
        "DWord", JsonSerializer.SerializeToElement(2u), true)?.Contains("期望 2") == true);
Check("回读 期望缺失且确实缺失",
    RestoreVerification.CompareRegistry("Autorun",
        new RegistryValueSnapshot(false, null, RegistryValueKind.Unknown),
        "DWord", JsonSerializer.SerializeToElement(1u), false) is null);
Check("回读 期望缺失但仍存在",
    RestoreVerification.CompareRegistry("Autorun",
        new RegistryValueSnapshot(true, 1, RegistryValueKind.DWord),
        "DWord", null, false)?.Contains("仍存在") == true);
Check("回读 字符串忽略大小写",
    RestoreVerification.CompareRegistry("GpuPreference",
        new RegistryValueSnapshot(true, "GpuPreference=2;", RegistryValueKind.String),
        "String", JsonSerializer.SerializeToElement("gpupreference=2;"), true) is null);
Check("回读 字符串不一致会报差异",
    RestoreVerification.CompareRegistry("GpuPreference",
        new RegistryValueSnapshot(true, "GpuPreference=2;", RegistryValueKind.String),
        "String", JsonSerializer.SerializeToElement("GpuPreference=0;"), true)?.Contains("期望") == true);
Check("回读 数值期望但实际缺失",
    RestoreVerification.CompareRegistry("Start",
        new RegistryValueSnapshot(false, null, RegistryValueKind.Unknown),
        "DWord", JsonSerializer.SerializeToElement(4u), true)?.Contains("缺失") == true);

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

    var localizationPath = Path.Combine(repoRoot,
        "src", "GamePerfCenter", "Services", "Localization.cs");
    var localizationText = File.ReadAllText(localizationPath);
    var dictStart = localizationText.IndexOf(
        "private static readonly Dictionary<string, string> English", StringComparison.Ordinal);
    var dictText = dictStart >= 0 ? localizationText[dictStart..] : "";
    var keys = Regex.Matches(dictText, @"\[@?""((?:[^""\\]|\\.)*)""\]\s*=\s*@?""")
        .Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);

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
        if (IsBuildPath(file) || Path.GetFileName(file) == "Localization.cs") continue;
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
        if (IsBuildPath(file) || Path.GetFileName(file) == "Localization.cs") continue;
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
        if (IsBuildPath(file) || Path.GetFileName(file) == "Localization.cs") continue;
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

static string? FindRepoRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    for (var i = 0; i < 10 && dir is not null; i++, dir = dir.Parent)
    {
        if (File.Exists(Path.Combine(dir.FullName, "engine.ps1")) &&
            Directory.Exists(Path.Combine(dir.FullName, "src")))
            return dir.FullName;
    }
    return null;
}

static bool IsBuildPath(string path) =>
    path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
    path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}");

static bool ContainsChinese(string value) =>
    value.Any(c => c >= 0x4E00 && c <= 0x9FFF);

// 去掉行尾注释，避免把中文注释误判成界面文案。
static string StripLineComment(string line)
{
    var inString = false;
    var escaped = false;
    for (var i = 0; i < line.Length; i++)
    {
        var c = line[i];
        if (inString)
        {
            if (escaped) { escaped = false; continue; }
            if (c == '\\') { escaped = true; continue; }
            if (c == '"') inString = false;
            continue;
        }
        if (c == '"') { inString = true; continue; }
        if (c == '/' && i + 1 < line.Length && line[i + 1] == '/') return line[..i];
    }
    return line;
}

static bool HasChineseLiteral(string code)
{
    foreach (Match m in Regex.Matches(code, "\"((?:[^\"\\\\]|\\\\.)*)\""))
        if (ContainsChinese(m.Groups[1].Value)) return true;
    return false;
}

// 从开括号起按嵌套层级切分实参，逗号只在最外层生效。
static List<string> ReadCallArguments(string text, int openParen)
{
    var args = new List<string>();
    var depth = 0;
    var start = openParen + 1;
    var inString = false;
    var escaped = false;
    for (var i = openParen; i < text.Length; i++)
    {
        var c = text[i];
        if (inString)
        {
            if (escaped) { escaped = false; continue; }
            if (c == '\\') { escaped = true; continue; }
            if (c == '"') inString = false;
            continue;
        }
        switch (c)
        {
            case '"':
                inString = true;
                break;
            case '(' or '[' or '{':
                depth++;
                break;
            case ')' or ']' or '}':
                depth--;
                if (depth == 0)
                {
                    args.Add(text[start..i]);
                    return args;
                }
                break;
            case ',' when depth == 1:
                args.Add(text[start..i]);
                start = i + 1;
                break;
        }
    }
    return args;
}

static string? UnwrapLiteral(string arg, bool interpolated)
{
    var quote = interpolated ? 1 : 0;
    if (arg.Length <= quote + 1 || arg[quote] != '"') return null;
    var end = arg.LastIndexOf('"');
    if (end <= quote) return null;
    return arg[(quote + 1)..end];
}

Console.WriteLine($"通过 {passed} 项，失败 {failures.Count} 项。");
if (failures.Count == 0) return 0;

foreach (var failure in failures) Console.WriteLine("FAIL " + failure);
return 1;
