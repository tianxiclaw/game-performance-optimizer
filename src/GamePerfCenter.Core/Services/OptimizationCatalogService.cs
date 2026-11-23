using System.Text;
using System.Text.Json;
using GamePerfCenter.Core.Infrastructure;
using GamePerfCenter.Core.Models;

namespace GamePerfCenter.Core.Services;

/// <summary>
/// 从 PowerShell 引擎读取优化项目录。硬件检测与项目录仍由引擎维护，
/// Core 只负责解析与缓存，避免 CLI / GUI 各写一套检测逻辑。
/// </summary>
public sealed class OptimizationCatalogService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString
    };

    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(30);

    private readonly string _enginePath;
    private readonly string _cachePath;
    private readonly object _lock = new();
    private OptimizationCatalog? _cache;
    private DateTime _cacheAt = DateTime.MinValue;
    private DateTime _engineWriteAt = DateTime.MinValue;

    public OptimizationCatalogService(string? baseDirectory = null, string? enginePath = null)
    {
        var dir = baseDirectory ?? AppContext.BaseDirectory;
        _enginePath = enginePath ?? LocateEngine(dir);
        // 引擎桥启动时已构建完整目录并写到这里；Core 直接复用，
        // 避免每次应用优化项都再起一个 PowerShell 进程重新探测硬件。
        _cachePath = Path.Combine(dir, "data", "catalog.json");
    }

    private static string LocateEngine(string startDirectory)
    {
        var candidates = new List<string> { Path.Combine(startDirectory, "engine.ps1") };
        var current = new DirectoryInfo(startDirectory);
        for (var i = 0; i < 6 && current.Parent is not null; i++)
        {
            current = current.Parent;
            candidates.Add(Path.Combine(current.FullName, "engine.ps1"));
        }
        candidates.Add(Path.Combine(Environment.CurrentDirectory, "engine.ps1"));

        foreach (var candidate in candidates)
            if (File.Exists(candidate)) return candidate;
        return candidates[0];
    }

    public string EnginePath => _enginePath;

    public OptimizationCatalog Load(bool force = false)
    {
        if (!File.Exists(_enginePath))
            throw new FileNotFoundException("优化引擎脚本缺失", _enginePath);

        lock (_lock)
        {
            var writeAt = File.GetLastWriteTimeUtc(_enginePath);
            if (!force && _cache is not null && writeAt == _engineWriteAt &&
                DateTime.UtcNow - _cacheAt < TimeSpan.FromMinutes(5))
                return _cache;

            if (!force && TryLoadCache(writeAt, out var cached))
            {
                _cache = cached;
                _cacheAt = DateTime.UtcNow;
                _engineWriteAt = writeAt;
                return cached;
            }

            var temp = Path.Combine(Path.GetTempPath(), $"gpc_catalog_{Guid.NewGuid():N}.json");
            try
            {
                PowerShellRunner.RunFile(_enginePath, new[]
                {
                    "-EngineOnly", "-NoElevate", "-Catalog", "-CatalogOut", temp
                }, TimeSpan.FromMinutes(5));

                if (!File.Exists(temp))
                    throw new InvalidOperationException("引擎未生成优化项目录");

                var json = File.ReadAllText(temp, Encoding.UTF8);
                var catalog = JsonSerializer.Deserialize<OptimizationCatalog>(json, JsonOptions)
                              ?? throw new InvalidOperationException("优化项目录为空");
                TryWriteCache(json);
                _cache = catalog;
                _cacheAt = DateTime.UtcNow;
                _engineWriteAt = writeAt;
                return catalog;
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            }
        }
    }

    private bool TryLoadCache(DateTime engineWriteAt, out OptimizationCatalog catalog)
    {
        catalog = null!;
        try
        {
            if (!File.Exists(_cachePath)) return false;
            var info = new FileInfo(_cachePath);
            if (info.LastWriteTimeUtc < engineWriteAt) return false;
            if (DateTime.UtcNow - info.LastWriteTimeUtc > CacheTtl) return false;

            var json = File.ReadAllText(_cachePath, Encoding.UTF8);
            var parsed = JsonSerializer.Deserialize<OptimizationCatalog>(json, JsonOptions);
            if (parsed is null || parsed.Items.Count == 0) return false;
            catalog = parsed;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void TryWriteCache(string json)
    {
        try
        {
            var dir = Path.GetDirectoryName(_cachePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var temp = _cachePath + ".tmp";
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            File.Move(temp, _cachePath, true);
        }
        catch
        {
            // 缓存只是加速手段，写不进去就退回每次现算。
        }
    }

    public static OptimizationCatalog Parse(string json)
    {
        return JsonSerializer.Deserialize<OptimizationCatalog>(json, JsonOptions)
               ?? throw new InvalidOperationException("优化项目录为空");
    }
}
