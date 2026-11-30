using System.Security.Cryptography;
using System.Security.Principal;

namespace GamePerfCenter.Services;

public static class AppPaths
{
    public static string BaseDir { get; } = AppContext.BaseDirectory;
    public static string EnginePath => Path.Combine(BaseDir, "engine.ps1");
    public static string BridgePath => Path.Combine(BaseDir, "engine-bridge.ps1");
    public static string SupportImagePath => Path.Combine(BaseDir, "support-qr.png");
    public static string ReadmePath => Path.Combine(BaseDir, "USAGE.txt");
    public static string DataDir => Path.Combine(BaseDir, "data");
    public static string BackupDir => Path.Combine(BaseDir, "backups");
    public static string DiagnosticsDir => Path.Combine(BaseDir, "diagnostics");
    public static string SettingsPath => Path.Combine(BaseDir, "gui-settings.json");
    public static string AppLogPath => Path.Combine(DataDir, "winui.log");

    /// <summary>
    /// engine.ps1 的内容指纹。引擎脚本换了但版本号没变时，靠它让旧快照缓存失效。
    /// 读不到文件时返回空串，调用方按“未知”处理，不阻断启动。
    /// </summary>
    public static string EngineFingerprint { get; } = ComputeEngineFingerprint();

    private static string ComputeEngineFingerprint()
    {
        try
        {
            if (!File.Exists(EnginePath)) return "";
            using var stream = File.OpenRead(EnginePath);
            return Convert.ToHexString(SHA256.HashData(stream));
        }
        catch (Exception ex)
        {
            AppLog.Write("计算引擎指纹失败: " + ex.Message);
            return "";
        }
    }

    /// <summary>版本号来自程序集，避免界面与安装包各写一份。</summary>
    public static string Version { get; } = ReadVersion();

    private static string ReadVersion()
    {
        try
        {
            var v = typeof(AppPaths).Assembly.GetName().Version;
            if (v is not null) return $"{v.Major}.{v.Minor}";
        }
        catch { }
        return "0.0";
    }

    public static string UserSid
    {
        get
        {
            try { return WindowsIdentity.GetCurrent().User?.Value ?? ""; }
            catch { return ""; }
        }
    }

    public static void EnsureDirectories()
    {
        foreach (var dir in new[] { DataDir, BackupDir, DiagnosticsDir })
        {
            try { Directory.CreateDirectory(dir); }
            catch (Exception ex) { AppLog.Write($"创建目录失败 {dir}: {ex.Message}"); }
        }
    }
}
