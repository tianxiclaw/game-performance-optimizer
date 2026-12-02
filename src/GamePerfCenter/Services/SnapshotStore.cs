using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GamePerfCenter.Models;

namespace GamePerfCenter.Services;

/// <summary>
/// 快照的唯一 owner：拉取、磁盘缓存、失效与版本校验都在这里。
/// 调用方只需要 Ensure 的逻辑留在 AppState，读写结论统一走本 module。
/// </summary>
public sealed class SnapshotStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private readonly Func<object?, CancellationToken, Task<JsonElement>> _fetch;
    private readonly string _cachePath;
    private readonly string _appVersion;
    private readonly string? _engineFingerprint;

    public SnapshotStore(Func<object?, CancellationToken, Task<JsonElement>> fetch,
        string cachePath, string appVersion, string? engineFingerprint)
    {
        _fetch = fetch;
        _cachePath = cachePath;
        _appVersion = appVersion;
        _engineFingerprint = engineFingerprint;
    }

    public SnapshotInfo? Current { get; private set; }
    /// <summary>当前快照来自磁盘缓存，尚未向引擎确认。</summary>
    public bool IsFromCache { get; private set; }
    public DateTime LastRefresh { get; private set; }

    /// <summary>
    /// 启动时先把上次快照读进来，让界面在引擎就绪前就有内容可渲染。
    /// 版本不一致或缓存太旧时直接丢弃，等待引擎给出实时数据。
    /// </summary>
    public bool TryLoadCache()
    {
        try
        {
            if (!File.Exists(_cachePath)) return false;
            var info = new FileInfo(_cachePath);
            if (DateTime.UtcNow - info.LastWriteTimeUtc > TimeSpan.FromDays(7)) return false;

            var json = File.ReadAllText(_cachePath, Encoding.UTF8);
            var snap = JsonSerializer.Deserialize<SnapshotInfo>(json, JsonOptions);
            if (snap is null || snap.Items.Count == 0) return false;
            if (!string.IsNullOrEmpty(snap.Version) && snap.Version != _appVersion) return false;
            // 版本号没变但引擎脚本换过时，旧快照里的项目与状态可能已经对不上。
            if (!string.IsNullOrEmpty(snap.EngineHash) &&
                !string.IsNullOrEmpty(_engineFingerprint) &&
                !string.Equals(snap.EngineHash, _engineFingerprint, StringComparison.OrdinalIgnoreCase))
            {
                AppLog.Write("引擎脚本已变化，丢弃旧快照缓存");
                return false;
            }

            Current = snap;
            IsFromCache = true;
            LastRefresh = info.LastWriteTime;
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Write("读取上次快照失败: " + ex.Message);
            return false;
        }
    }

    public async Task<SnapshotInfo> FetchAsync(CancellationToken ct)
    {
        var data = await _fetch(new { provisional = false }, ct);
        var snap = data.Deserialize<SnapshotInfo>(JsonOptions)
                   ?? throw new EngineException("状态数据为空");
        if (!string.IsNullOrWhiteSpace(snap.Version) && snap.Version != _appVersion)
            AppLog.Write($"引擎版本与界面版本不一致: engine={snap.Version}, app={_appVersion}");

        Current = snap;
        IsFromCache = false;
        LastRefresh = DateTime.Now;
        // 落盘只影响下次启动的首屏，失败不影响本次流程。
        _ = Task.Run(SaveCache);
        return snap;
    }

    /// <summary>应用或还原后调用：结论即将变化，旧缓存不能再作为下次启动的首屏。</summary>
    public void Invalidate()
    {
        Current = null;
        IsFromCache = false;
        try
        {
            if (File.Exists(_cachePath)) File.Delete(_cachePath);
        }
        catch (Exception ex)
        {
            AppLog.Write("清理快照缓存失败: " + ex.Message);
        }
    }

    private void SaveCache()
    {
        try
        {
            var snap = Current;
            if (snap is null) return;
            Directory.CreateDirectory(Path.GetDirectoryName(_cachePath)!);
            snap.EngineHash = _engineFingerprint;
            var json = JsonSerializer.Serialize(snap, JsonOptions);
            var temp = _cachePath + ".tmp";
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            File.Move(temp, _cachePath, true);
        }
        catch (Exception ex)
        {
            AppLog.Write("保存快照缓存失败: " + ex.Message);
        }
    }
}
