using System.Diagnostics;
using Microsoft.Win32;

namespace GamePerfCenter.Services;

/// <summary>
/// 统一的本机文件管理器入口：优先使用 Lumen，找不到时回退系统资源管理器。
/// 应用内所有“打开目录 / 定位文件”都走这里，避免各页面各写一份 explorer.exe。
/// </summary>
public static class FileExplorerService
{
    private static readonly Lazy<string?> LazyLumen = new(ResolveLumen, true);

    public static string? LumenPath => LazyLumen.Value;

    public static bool HasLumen => !string.IsNullOrEmpty(LazyLumen.Value);

    /// <summary>打开目录。Lumen 支持命令行路径时直接用 Lumen 打开该目录。</summary>
    public static void OpenFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        Directory.CreateDirectory(path);

        var lumen = LazyLumen.Value;
        if (!string.IsNullOrEmpty(lumen))
        {
            var psi = new ProcessStartInfo
            {
                FileName = lumen,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = path
            };
            psi.ArgumentList.Add(path);
            try
            {
                Process.Start(psi);
                return;
            }
            catch (Exception ex)
            {
                AppLog.Write($"Lumen 打开目录失败，回退资源管理器: {ex.Message}");
            }
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"\"{path}\"",
            UseShellExecute = true
        });
    }

    /// <summary>在文件管理器中定位文件；目标不存在时退回到所在目录。</summary>
    public static void Reveal(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return;
        var full = Path.GetFullPath(filePath);
        if (!File.Exists(full))
        {
            var parent = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(parent)) OpenFolder(parent);
            return;
        }

        var lumen = LazyLumen.Value;
        if (!string.IsNullOrEmpty(lumen))
        {
            var psi = new ProcessStartInfo
            {
                FileName = lumen,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(full) ?? AppPaths.BaseDir
            };
            psi.ArgumentList.Add("--select");
            psi.ArgumentList.Add(full);
            try
            {
                Process.Start(psi);
                return;
            }
            catch (Exception ex)
            {
                AppLog.Write($"Lumen 定位文件失败，回退资源管理器: {ex.Message}");
            }
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"/select,\"{full}\"",
            UseShellExecute = true
        });
    }

    private static string? ResolveLumen()
    {
        foreach (var candidate in LumenCandidates())
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate)) return candidate;
            }
            catch { }
        }
        return null;
    }

    private static IEnumerable<string> LumenCandidates()
    {
        var fromEnv = Environment.GetEnvironmentVariable("GPC_FILE_EXPLORER");
        if (!string.IsNullOrWhiteSpace(fromEnv)) yield return fromEnv;

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

        yield return Path.Combine(local, "Programs", "Lumen", "lumen.exe");
        yield return Path.Combine(programFiles, "Lumen", "lumen.exe");
        yield return Path.Combine(programFilesX86, "Lumen", "lumen.exe");
        yield return Path.Combine(profile, "Tianxi", "lumen-files", "target", "release", "lumen.exe");
        yield return Path.Combine(roaming, "Lumen", "lumen.exe");

        foreach (var key in new[]
                 {
                     @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\App Paths\lumen.exe",
                     @"HKEY_LOCAL_MACHINE\Software\Microsoft\Windows\CurrentVersion\App Paths\lumen.exe"
                 })
        {
            var value = ReadRegistryDefault(key);
            if (!string.IsNullOrWhiteSpace(value)) yield return value;
        }

        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate;
            try { candidate = Path.Combine(dir.Trim('"'), "lumen.exe"); }
            catch { continue; }
            yield return candidate;
        }
    }

    private static string? ReadRegistryDefault(string key)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var value = Registry.GetValue(key, "", null) as string;
                if (!string.IsNullOrWhiteSpace(value)) return value.Trim('"');
            }
        }
        catch { }
        return null;
    }
}
