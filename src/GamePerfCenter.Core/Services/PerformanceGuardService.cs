using System.Diagnostics;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace GamePerfCenter.Core.Services;

public enum PerformanceGuardState
{
    NotInstalled,
    Enabled,
    Disabled
}

/// <summary>性能模式守护的一次状态快照：开机启动项、守护进程与最近心跳。</summary>
public sealed class PerformanceGuardStatus
{
    public PerformanceGuardState State { get; init; }
    public bool Running { get; init; }
    public bool ScriptPresent { get; init; }
    /// <summary>正在使用的提供方：lenovo-its、power-plan；无法判断时为空。</summary>
    public string Provider { get; init; } = "";
    public string ShortcutPath { get; init; } = "";
    public string ScriptPath { get; init; } = "";
    public string LogPath { get; init; } = "";
    public DateTime? LastHeartbeat { get; init; }
    public string? LastLine { get; init; }

    /// <summary>已启用开机启动，但当前登录会话里没有守护进程。</summary>
    public bool IsStale => State == PerformanceGuardState.Enabled && !Running;
}

/// <summary>
/// 管理“性能模式守护”：检测状态、启停与移除。
/// 守护脚本内置在应用中并写入 Tools 目录，自动在联想 ITS 极客模式与
/// Windows 高性能电源计划之间选择；本类负责脚本、启动项与进程，
/// 不在未确认的情况下结束进程。
/// </summary>
public sealed class PerformanceGuardService
{
    public const string ShortcutName = "GamePerfCenter 性能模式.lnk";
    public const string ScriptName = "pcm-mode-lock.ps1";
    public const string LogName = "pcm-mode-lock.log";
    public const string DefaultMutexName = @"Local\GamePerfCenterPcmModeLock";
    public const string ProviderLenovo = "lenovo-its";
    public const string ProviderPowerPlan = "power-plan";

    /// <summary>联想 ITS 的 MCP 服务端；存在时守护优先使用极客模式。</summary>
    public const string LenovoPcmServerPath =
        @"C:\ProgramData\Lenovo\LeMcpManager\servers\tai-pcm-mcp-server\pcm_mcp_server.exe";

    private const int FoDelete = 3;
    private const ushort FofSilent = 0x0004;
    private const ushort FofNoConfirmation = 0x0010;
    private const ushort FofAllowUndo = 0x0040;
    private const ushort FofNoErrorUi = 0x0400;

    private readonly string _mutexName;

    public PerformanceGuardService(string? startupDir = null, string? toolsDir = null, string? mutexName = null)
    {
        StartupDir = startupDir ?? Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        ToolsDir = toolsDir ?? DefaultToolsDir();
        _mutexName = string.IsNullOrWhiteSpace(mutexName) ? DefaultMutexName : mutexName;
    }

    public string StartupDir { get; }
    public string ToolsDir { get; }

    public string ShortcutPath => Path.Combine(StartupDir, ShortcutName);
    public string DisabledShortcutPath => ShortcutPath + ".disabled";
    public string ScriptPath => Path.Combine(ToolsDir, ScriptName);
    public string LogPath => Path.Combine(ToolsDir, LogName);

    private static string DefaultToolsDir()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(root, "GamePerfCenter", "Tools");
    }

    public PerformanceGuardStatus Detect()
    {
        var active = File.Exists(ShortcutPath);
        var disabled = File.Exists(DisabledShortcutPath);
        var (heartbeat, lastLine) = ReadLog();

        return new PerformanceGuardStatus
        {
            State = active ? PerformanceGuardState.Enabled
                : disabled ? PerformanceGuardState.Disabled
                : PerformanceGuardState.NotInstalled,
            Running = IsRunning(),
            ScriptPresent = File.Exists(ScriptPath),
            Provider = ResolveActiveProvider(lastLine),
            ShortcutPath = ShortcutPath,
            ScriptPath = ScriptPath,
            LogPath = LogPath,
            LastHeartbeat = heartbeat,
            LastLine = lastLine
        };
    }

    public bool LenovoAvailable => File.Exists(LenovoPcmServerPath);

    /// <summary>按本机条件推断提供方；日志里未记录时用于界面说明。</summary>
    public string ResolveProvider()
        => LenovoAvailable ? ProviderLenovo : ProviderPowerPlan;

    private static string ResolveActiveProvider(string? lastLine)
    {
        if (!string.IsNullOrWhiteSpace(lastLine))
        {
            var match = Regex.Match(lastLine, @"provider=([a-z-]+)", RegexOptions.IgnoreCase);
            if (match.Success) return match.Groups[1].Value.ToLowerInvariant();
        }
        return File.Exists(LenovoPcmServerPath) ? ProviderLenovo : ProviderPowerPlan;
    }

    /// <summary>写入/更新内置守护脚本；内容相同不重复写盘，写入时带 UTF-8 BOM 兼容 5.1。</summary>
    public bool EnsureScript(out string error)
    {
        error = "";
        try
        {
            Directory.CreateDirectory(ToolsDir);
            if (File.Exists(ScriptPath))
            {
                var existing = File.ReadAllText(ScriptPath);
                if (string.Equals(existing, PerformanceGuardScript.Source, StringComparison.Ordinal))
                    return true;
            }

            var temp = ScriptPath + ".tmp";
            File.WriteAllText(temp, PerformanceGuardScript.Source, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            File.Move(temp, ScriptPath, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>守护进程是否在运行：脚本用同名互斥体保证单实例，进程退出后互斥体随之消失。</summary>
    public bool IsRunning()
    {
        try
        {
            using var mutex = Mutex.OpenExisting(_mutexName);
            return true;
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            return false;
        }
        catch (Exception ex)
        {
            CoreDiagnostics.Log("探测性能模式守护互斥体失败: " + ex.Message);
            return false;
        }
    }

    /// <summary>启用开机启动：优先恢复被停用的快捷方式，没有快捷方式时按现有脚本重建。</summary>
    public bool Enable(out string error)
    {
        error = "";
        try
        {
            Directory.CreateDirectory(StartupDir);
            if (!EnsureScript(out error)) return false;
            if (File.Exists(ShortcutPath)) return true;

            if (File.Exists(DisabledShortcutPath))
            {
                File.Move(DisabledShortcutPath, ShortcutPath);
                return true;
            }

            return CreateShortcut(out error);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>停用开机启动：只改启动项，不结束当前会话已在运行的守护进程。</summary>
    public bool Disable(out string error)
    {
        error = "";
        try
        {
            if (!File.Exists(ShortcutPath)) return true;
            File.Move(ShortcutPath, DisabledShortcutPath, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>移除守护启动项，文件放入回收站；脚本与日志保留，便于重新启用。</summary>
    public bool Remove(out string error)
    {
        error = "";
        try
        {
            var targets = new List<string>(2);
            if (File.Exists(ShortcutPath)) targets.Add(ShortcutPath);
            if (File.Exists(DisabledShortcutPath)) targets.Add(DisabledShortcutPath);
            if (targets.Count == 0) return true;
            return Recycle(targets, out error);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>立即在当前会话启动守护进程；开机启动项由 Enable 单独管理。</summary>
    public bool Start(out string error)
    {
        error = "";
        try
        {
            if (!File.Exists(ScriptPath))
            {
                error = "守护脚本不存在：" + ScriptPath;
                return false;
            }

            var psi = new ProcessStartInfo
            {
                FileName = PowershellHostPath,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = ToolsDir
            };
            psi.ArgumentList.Add("-NoLogo");
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-NonInteractive");
            psi.ArgumentList.Add("-ExecutionPolicy");
            psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-STA");
            psi.ArgumentList.Add("-WindowStyle");
            psi.ArgumentList.Add("Hidden");
            psi.ArgumentList.Add("-File");
            psi.ArgumentList.Add(ScriptPath);
            psi.ArgumentList.Add("-Provider");
            psi.ArgumentList.Add("auto");

            using var process = Process.Start(psi);
            if (process is null)
            {
                error = "无法启动守护进程。";
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>结束当前会话里运行守护脚本的进程。调用方必须先取得用户确认。</summary>
    public int StopRunning(out string error)
    {
        error = "";
        var stopped = 0;
        try
        {
            var query = "SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name = 'powershell.exe'";
            using var searcher = new ManagementObjectSearcher("root\\CIMV2", query);
            var ids = new List<int>();
            foreach (var raw in searcher.Get())
            {
                using var obj = (ManagementObject)raw;
                if (obj["CommandLine"] is not string commandLine) continue;
                if (!commandLine.Contains(ScriptName, StringComparison.OrdinalIgnoreCase)) continue;
                if (obj["ProcessId"] is not uint pid) continue;
                ids.Add((int)pid);
            }

            foreach (var pid in ids)
            {
                try
                {
                    using var process = Process.GetProcessById(pid);
                    process.Kill();
                    try { process.WaitForExit(3000); } catch { }
                    stopped++;
                }
                catch (Exception ex)
                {
                    CoreDiagnostics.Log($"结束性能模式守护进程失败 {pid}: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            error = ex.Message;
        }
        return stopped;
    }

    private (DateTime? Heartbeat, string? LastLine) ReadLog()
    {
        try
        {
            if (!File.Exists(LogPath)) return (null, null);
            var heartbeat = File.GetLastWriteTime(LogPath);
            string? lastLine = null;
            // 守护进程可能正在追加写入，共享读写避免误报占用。
            using var stream = new FileStream(LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
            while (reader.ReadLine() is { } line)
            {
                if (!string.IsNullOrWhiteSpace(line)) lastLine = line.Trim();
            }
            return (heartbeat, lastLine);
        }
        catch (Exception ex)
        {
            CoreDiagnostics.Log("读取性能模式守护日志失败: " + ex.Message);
            return (null, null);
        }
    }

    private bool CreateShortcut(out string error)
    {
        error = "";
        object? shell = null;
        object? link = null;
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null)
            {
                error = "当前系统缺少 WScript.Shell，无法创建启动快捷方式。";
                return false;
            }

            shell = Activator.CreateInstance(shellType);
            if (shell is null)
            {
                error = "无法创建 WScript.Shell 实例。";
                return false;
            }

            link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell,
                new object[] { ShortcutPath });
            if (link is null)
            {
                error = "无法创建启动快捷方式。";
                return false;
            }

            var linkType = link.GetType();
            void Set(string name, object value)
                => linkType.InvokeMember(name, BindingFlags.SetProperty, null, link, new[] { value });

            Set("TargetPath", PowershellHostPath);
            Set("Arguments", $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{ScriptPath}\" -Provider auto");
            Set("WorkingDirectory", ToolsDir);
            Set("Description", "保持联想极客模式（插电时自动恢复）");
            Set("WindowStyle", 7);
            linkType.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
        finally
        {
            if (link is not null && Marshal.IsComObject(link)) Marshal.ReleaseComObject(link);
            if (shell is not null && Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell);
        }
    }

    private static string PowershellHostPath
    {
        get
        {
            var system = Environment.GetFolderPath(Environment.SpecialFolder.System);
            var path = Path.Combine(system, "WindowsPowerShell", "v1.0", "powershell.exe");
            return File.Exists(path) ? path : "powershell.exe";
        }
    }

    private static bool Recycle(IReadOnlyList<string> paths, out string error)
    {
        error = "";
        var operation = new SHFILEOPSTRUCT
        {
            wFunc = FoDelete,
            pFrom = string.Join('\0', paths) + "\0\0",
            fFlags = (ushort)(FofAllowUndo | FofNoConfirmation | FofSilent | FofNoErrorUi)
        };
        var code = SHFileOperation(ref operation);
        if (code != 0)
        {
            error = "移入回收站失败，错误码 " + code;
            return false;
        }
        if (operation.fAnyOperationsAborted)
        {
            error = "操作已取消。";
            return false;
        }
        return true;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        [MarshalAs(UnmanagedType.LPWStr)] public string? pFrom;
        [MarshalAs(UnmanagedType.LPWStr)] public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT lpFileOp);
}