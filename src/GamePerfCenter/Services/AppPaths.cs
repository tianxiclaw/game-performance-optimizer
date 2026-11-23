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
