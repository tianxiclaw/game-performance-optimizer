namespace GamePerfCenter.Core.Infrastructure;

/// <summary>
/// 选择 PowerShell 宿主。优先 PowerShell 7（随包运行时 → 系统安装 → PATH），
/// 最后回退到 Windows PowerShell 5.1。5.1 已于 2026 年被微软标记为弃用，
/// 仅作为尚未安装 PS7 的旧机器兜底。
/// </summary>
public static class PowerShellHost
{
    private static readonly Lazy<string?> LazyPath = new(() => Resolve(out _));

    /// <summary>进程内复用同一个解析结果；宿主文件被删除时由调用方按失败处理。</summary>
    public static string? Executable => LazyPath.Value;

    public static string? Resolve(out string? error)
    {
        foreach (var candidate in Candidates("pwsh.exe"))
        {
            if (Exists(candidate)) { error = null; return candidate; }
        }
        foreach (var candidate in LegacyCandidates("powershell.exe"))
        {
            if (Exists(candidate)) { error = null; return candidate; }
        }
        error = "未找到 PowerShell 7（pwsh.exe）或 Windows PowerShell 5.1（powershell.exe）。" +
                "便携包可能缺少 runtime\\pwsh，或系统组件被安全软件/组策略移除。";
        return null;
    }

    public static string ResolveOrThrow()
    {
        return Resolve(out var error) ?? throw new InvalidOperationException(error);
    }

    public static bool IsPowerShell7(string? path) =>
        !string.IsNullOrEmpty(path) &&
        System.IO.Path.GetFileName(path).Equals("pwsh.exe", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> Candidates(string exe)
    {
        // 1) 随程序分发的运行时，保证可复现（发布脚本放入 runtime\pwsh）。
        yield return System.IO.Path.Combine(AppContext.BaseDirectory, "runtime", "pwsh", exe);

        // 2) 系统安装位置（MSI / winget / Store）。
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrWhiteSpace(programFiles))
        {
            yield return System.IO.Path.Combine(programFiles, "PowerShell", "7", exe);
            yield return System.IO.Path.Combine(programFiles, "PowerShell", "7-preview", exe);
        }
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrWhiteSpace(programFilesX86))
            yield return System.IO.Path.Combine(programFilesX86, "PowerShell", "7", exe);

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localAppData))
            yield return System.IO.Path.Combine(localAppData, "Microsoft", "PowerShell", "7", exe);

        // 3) PATH。
        foreach (var dir in PathEntries())
            yield return System.IO.Path.Combine(dir, exe);
    }

    private static IEnumerable<string> LegacyCandidates(string exe)
    {
        var system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        if (!string.IsNullOrWhiteSpace(system))
            yield return System.IO.Path.Combine(system, "WindowsPowerShell", "v1.0", exe);
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!string.IsNullOrWhiteSpace(windows))
            yield return System.IO.Path.Combine(windows, "Sysnative", "WindowsPowerShell", "v1.0", exe);

        foreach (var dir in PathEntries())
            yield return System.IO.Path.Combine(dir, exe);
    }

    private static IEnumerable<string> PathEntries()
    {
        var value = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var raw in value.Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var dir = raw.Trim().Trim('"');
            if (dir.Length > 0) yield return dir;
        }
    }

    private static bool Exists(string path)
    {
        try { return File.Exists(path); }
        catch { return false; }
    }
}
