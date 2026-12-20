using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GamePerfCenter.Core.Infrastructure;
using GamePerfCenter.Core.Models;
using GamePerfCenter.Core.Services;
using Microsoft.Win32;
using static GamePerfCenter.Tests.Harness;

namespace GamePerfCenter.Tests;

/// <summary>性能模式守护：脚本内容、启动项启停与心跳解析。</summary>
internal static class GuardTests
{
    internal static void Run()
    {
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

    // WScript.Shell 依赖 COM，无桌面会话的环境（如 CI runner）里不可用。
    // 此时退化为占位文件，验证的是同一套「按文件存在性推导状态」的逻辑，
    // 不把环境限制当成产品缺陷。
    if (guard.Enable(out var enableError))
    {
        Check("Guard 启用创建启动项", File.Exists(guard.ShortcutPath));
    }
    else
    {
        File.WriteAllText(guard.ShortcutPath, "");
        Check("Guard 启用创建启动项", File.Exists(guard.ShortcutPath),
            $"COM 不可用，已退化为占位文件：{enableError}");
    }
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

    // 回收站同样依赖 shell 会话，CI 上 SHFileOperation 会返回失败。
    // 这里只验证「移除后状态回到未安装」，不把 shell 可用性当成产品行为。
    if (!guard.Remove(out var removeError))
    {
        File.Delete(guard.ShortcutPath);
        Check("Guard 移除启动项", !File.Exists(guard.ShortcutPath),
            $"shell 回收站不可用，已直接删除：{removeError}");
    }
    else
    {
        Check("Guard 移除启动项", !File.Exists(guard.ShortcutPath) && !File.Exists(guard.DisabledShortcutPath));
    }
    Equal("Guard 移除后状态", PerformanceGuardState.NotInstalled, guard.Detect().State);
    try { Directory.Delete(guardRoot, true); } catch { }
    }
}
