using System.Collections.ObjectModel;
using System.Text;
using System.Text.Json;
using GamePerfCenter.Core.Models;
using GamePerfCenter.Core.Services;
using GamePerfCenter.Models;

namespace GamePerfCenter.Services;

public sealed class AppState
{
    private static readonly string SnapshotCachePath = Path.Combine(AppPaths.DataDir, "last-snapshot.json");

    private readonly EngineBridge _engine;
    private readonly SettingsService _settings;
    private readonly OptimizationCatalogService _catalog;
    private readonly OptimizationExecutionService _execution;
    private readonly SemaphoreSlim _snapshotLock = new(1, 1);
    private Task? _snapshotTask;

    public ObservableCollection<ItemInfo> Items { get; } = new();
    public SnapshotInfo? Snapshot { get; private set; }
    /// <summary>当前 Snapshot 来自磁盘缓存，尚未向引擎确认。启动刷新应先走 force。</summary>
    public bool IsFromCache { get; private set; }
    /// <summary>按当前语言渲染最后一次状态；切换语言后重新读取即可得到新语言的文案。</summary>
    public string StatusText => _statusRender();
    public bool IsBusy { get; private set; }
    public string? LastError { get; private set; }
    public DateTime LastRefresh { get; private set; }
    public event Action? Changed;
    public event Action? StatusChanged;
    private Func<string> _statusRender = () => Localization.T("正在启动引擎...");

    public AppState(EngineBridge engine, SettingsService settings, OptimizationCatalogService catalog,
        OptimizationExecutionService execution)
    {
        _engine = engine;
        _settings = settings;
        _catalog = catalog;
        _execution = execution;
        _engine.LogReceived += line => AppLog.Write(line);
        _engine.Crashed += failure => SetStatusFormat("引擎连接中断: {0}", failure.Summary);
    }

    public void SetStatus(string text)
    {
        _statusRender = () => Localization.T(text);
        StatusChanged?.Invoke();
    }

    /// <summary>带参数的动态状态：缓存中文模板与参数，切换语言时重新格式化，避免缓存住英文结果。</summary>
    public void SetStatusFormat(string zhFormat, params object?[] args)
    {
        _statusRender = () => Localization.F(zhFormat, args);
        StatusChanged?.Invoke();
    }

    /// <summary>
    /// 启动时先把上次快照读进来，让界面在引擎就绪前就有内容可渲染。
    /// 版本不一致或缓存太旧时直接丢弃，等待引擎给出实时数据。
    /// </summary>
    public bool TryLoadCachedSnapshot()
    {
        try
        {
            if (!File.Exists(SnapshotCachePath)) return false;
            var info = new FileInfo(SnapshotCachePath);
            if (DateTime.UtcNow - info.LastWriteTimeUtc > TimeSpan.FromDays(7)) return false;

            var json = File.ReadAllText(SnapshotCachePath, Encoding.UTF8);
            var snap = JsonSerializer.Deserialize<SnapshotInfo>(json, JsonOptions);
            if (snap is null || snap.Items.Count == 0) return false;
            if (!string.IsNullOrEmpty(snap.Version) && snap.Version != AppPaths.Version) return false;
            // 版本号没变但引擎脚本换过时，旧快照里的项目与状态可能已经对不上。
            if (!string.IsNullOrEmpty(snap.EngineHash) &&
                !string.IsNullOrEmpty(AppPaths.EngineFingerprint) &&
                !string.Equals(snap.EngineHash, AppPaths.EngineFingerprint, StringComparison.OrdinalIgnoreCase))
            {
                AppLog.Write("引擎脚本已变化，丢弃旧快照缓存");
                return false;
            }

            Snapshot = snap;
            MergeItems(snap.Items);
            IsFromCache = true;
            LastError = null;
            LastRefresh = info.LastWriteTime;
            SetStatus("已显示上次状态，正在刷新...");
            Changed?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Write("读取上次快照失败: " + ex.Message);
            return false;
        }
    }

    private static void SaveSnapshotCache(SnapshotInfo snap)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            snap.EngineHash = AppPaths.EngineFingerprint;
            var json = JsonSerializer.Serialize(snap, JsonOptions);
            var temp = SnapshotCachePath + ".tmp";
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            File.Move(temp, SnapshotCachePath, true);
        }
        catch (Exception ex)
        {
            AppLog.Write("保存快照缓存失败: " + ex.Message);
        }
    }

    private static void ClearSnapshotCache()
    {
        try { if (File.Exists(SnapshotCachePath)) File.Delete(SnapshotCachePath); }
        catch (Exception ex) { AppLog.Write("清理快照缓存失败: " + ex.Message); }
    }

    public async Task EnsureSnapshotAsync(bool force = false, CancellationToken ct = default)
    {
        if (Snapshot is not null && !force) return;
        await _snapshotLock.WaitAsync(ct);
        try
        {
            if (Snapshot is not null && !force) return;
            if (_snapshotTask is not null)
            {
                await _snapshotTask;
                return;
            }
            _snapshotTask = LoadSnapshotCoreAsync(ct);
            try { await _snapshotTask; }
            finally { _snapshotTask = null; }
        }
        finally { _snapshotLock.Release(); }
    }

    private async Task LoadSnapshotCoreAsync(CancellationToken ct)
    {
        SetBusy(true, "正在读取硬件与优化项状态...");
        try
        {
            var data = await _engine.RequestAsync("snapshot", new { provisional = false },
                TimeSpan.FromMinutes(6), ct);
            var snap = data.Deserialize<SnapshotInfo>(JsonOptions);
            if (snap is null) throw new EngineException("状态数据为空");
            if (!string.IsNullOrWhiteSpace(snap.Version) && snap.Version != AppPaths.Version)
                AppLog.Write($"引擎版本与界面版本不一致: engine={snap.Version}, app={AppPaths.Version}");
            Snapshot = snap;
            MergeItems(snap.Items);
            IsFromCache = false;
            LastRefresh = DateTime.Now;
            LastError = null;
            SetStatusFormat("已加载 {0} 个优化项 · {1}", snap.Items.Count, snap.Machine);
            AppLog.Write($"快照完成: {snap.Items.Count} 项, {snap.Machine}");
            // 落盘只影响下次启动的首屏，失败不影响本次流程。
            _ = Task.Run(() => SaveSnapshotCache(snap));
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            SetStatusFormat("状态读取失败: {0}", ex.Message);
            AppLog.Write("快照失败: " + ex);
            throw;
        }
        finally
        {
            SetBusy(false, null);
            Changed?.Invoke();
        }
    }

    private void MergeItems(List<ItemInfo> incoming)
    {
        // 计数由同一套状态词汇推导，避免引擎 summary、页面重算与待处理列表各说各话。
        if (Snapshot is not null)
        {
            var counts = OptimizationStatus.Count(incoming.Select(i => i.Status));
            Snapshot.Summary = new SummaryInfo
            {
                Total = counts.Total,
                Applied = counts.Applied,
                Pending = counts.Pending,
                NotApplicable = counts.NotApplicable,
                Checking = counts.Checking
            };
        }

        // 按 Id 复用已有实例：只有字段变化时才发通知，列表容器、勾选与展开状态都不丢。
        var existing = new Dictionary<string, ItemInfo>(StringComparer.Ordinal);
        foreach (var item in Items)
        {
            if (!string.IsNullOrEmpty(item.Id)) existing[item.Id!] = item;
        }

        var merged = new List<ItemInfo>(incoming.Count);
        foreach (var next in incoming)
        {
            if (!string.IsNullOrEmpty(next.Id) && existing.TryGetValue(next.Id!, out var current))
            {
                current.UpdateFrom(next);
                merged.Add(current);
            }
            else
            {
                // 新项先复制一份再翻译，原始快照保持引擎给的中文，切语言时可以重新合并。
                var display = new ItemInfo();
                display.UpdateFrom(next);
                merged.Add(display);
            }
        }

        var unchanged = merged.Count == Items.Count;
        for (var i = 0; unchanged && i < merged.Count; i++)
            unchanged = ReferenceEquals(merged[i], Items[i]);
        if (unchanged) return;

        Items.Clear();
        foreach (var item in merged) Items.Add(item);
    }

    /// <summary>语言切换后按新语言重算展示文案；原始快照与备份记录都不受影响。</summary>
    public void Relocalize()
    {
        if (Snapshot is null) return;
        MergeItems(Snapshot.Items);
    }

    public async Task<ApplyResult> ApplyAsync(IEnumerable<string> ids, bool dryRun, bool restorePoint = false,
        CancellationToken ct = default)
    {
        var list = ids.Distinct().ToArray();
        // 标准用户模式只允许预览；写入注册表/服务前给出明确原因，而不是让底层命令零散报错。
        if (!dryRun && !App.RuntimeElevated)
        {
            throw new InvalidOperationException(Localization.T(
                "当前以标准用户运行，应用优化需要管理员权限。请关闭应用后右键选择“以管理员身份运行”。"));
        }
        SetBusy(true, dryRun ? "正在生成变更预览..." : null);
        if (!dryRun) SetStatusFormat("正在应用 {0} 项优化...", list.Length);
        try
        {
            // 预演与应用统一走 Core。PowerShell 引擎只负责生成项目录，
            // 不再保留第二条写入路径，避免两套实现产生行为差异。
            OptimizationCatalog catalog;
            try
            {
                catalog = await Task.Run(() => _catalog.Load(), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                AppLog.Write("加载优化项目录失败: " + ex);
                throw new InvalidOperationException(
                    Localization.F("无法加载优化项目录，已中止应用: {0}", ex.Message), ex);
            }

            var options = new OptimizationApplyOptions { DryRun = dryRun, RestorePoint = restorePoint };
            var core = await Task.Run(() => _execution.Apply(catalog, list, options), ct);
            var result = MapApply(core);
            AppLog.Write($"Core 应用完成: 成功 {result.Ok} 项, 失败 {result.Fail} 项");

            LastError = null;
            if (dryRun) SetStatusFormat("预览完成: {0} 项将变更", result.Preview.Count);
            else SetStatusFormat("应用完成: 成功 {0} 项, 失败 {1} 项", result.Ok, result.Fail);
            if (!dryRun)
            {
                // 状态即将变化，先丢掉旧缓存，避免应用后异常退出、下次启动显示过期结论。
                Snapshot = null;
                IsFromCache = false;
                ClearSnapshotCache();
                _ = EnsureSnapshotAsync(true);
            }
            return result;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            SetStatusFormat("操作失败: {0}", ex.Message);
            throw;
        }
        finally { SetBusy(false, null); Changed?.Invoke(); }
    }

    private static ApplyResult MapApply(OptimizationApplyResult source) => new()
    {
        Ok = source.Ok,
        Fail = source.Fail,
        DryRun = source.DryRun,
        Backup = source.Backup,
        RegDir = source.RegDir,
        Preview = source.Preview.Select(p => new PreviewItem
        {
            Id = p.Id,
            Name = p.Name,
            Cat = p.Cat,
            Current = p.Current,
            Target = p.Target,
            Risk = p.Risk,
            NeedsReboot = p.NeedsReboot
        }).ToList(),
        Errors = source.Errors.Select(e => new ApplyError
        {
            Id = e.Id,
            Name = e.Name,
            Message = e.Message,
            Stage = e.Stage
        }).ToList(),
        Verifications = source.Verifications.Select(v => new VerificationItem
        {
            Id = v.Id,
            Name = v.Name,
            Kind = v.Kind,
            Ok = v.Ok,
            Expected = v.Expected,
            Actual = v.Actual
        }).ToList()
    };

    public async Task<List<BackupInfo>> GetBackupsAsync(CancellationToken ct = default)
    {
        var list = await Task.Run(() => _execution.GetBackups(), ct);
        return list.Select(b => new BackupInfo
        {
            Name = b.Name, Path = b.Path, Time = b.Time, Size = b.Size, Records = b.Records
        }).ToList();
    }

    /// <summary>删除一份备份文件；返回 false 表示路径不在备份目录或文件无法删除。</summary>
    public Task<bool> DeleteBackupAsync(string path, CancellationToken ct = default)
        => Task.Run(() => _execution.DeleteBackup(path), ct);

    public Task<List<ProfileInfo>> GetProfilesAsync(CancellationToken ct = default)
        => _engine.RequestAsync<List<ProfileInfo>>("profiles", null, TimeSpan.FromMinutes(2), ct);

    public Task<string> SaveProfileAsync(string name, IEnumerable<string> ids, CancellationToken ct = default)
        => _engine.RequestAsync<string>("save_profile", new { name, ids = ids.ToArray() }, TimeSpan.FromMinutes(2), ct);

    public Task<List<GameInfo>> GetGamesAsync(bool force, CancellationToken ct = default)
        => _engine.RequestAsync<List<GameInfo>>("games", new { force }, TimeSpan.FromMinutes(5), ct);

    public Task<List<DiagEntry>> GetDiagnosticsAsync(CancellationToken ct = default)
        => _engine.RequestAsync<List<DiagEntry>>("diagnostics", null, TimeSpan.FromMinutes(8), ct);

    public Task<List<StartupEntry>> GetStartupAsync(CancellationToken ct = default)
        => _engine.RequestAsync<List<StartupEntry>>("startup", null, TimeSpan.FromMinutes(3), ct);

    public Task<List<BackgroundProc>> GetBackgroundAsync(int top = 14, CancellationToken ct = default)
        => _engine.RequestAsync<List<BackgroundProc>>("background", new { top }, TimeSpan.FromMinutes(3), ct);

    public Task<DriverHistoryWrapper> GetDriverHistoryAsync(CancellationToken ct = default)
        => _engine.RequestAsync<DriverHistoryWrapper>("driver_history", null, TimeSpan.FromMinutes(2), ct);

    public Task<string> ExportReportAsync(CancellationToken ct = default)
        => _engine.RequestAsync<string>("report", null, TimeSpan.FromMinutes(5), ct);

    public Task<string> ExportBundleAsync(CancellationToken ct = default)
        => _engine.RequestAsync<string>("bundle", null, TimeSpan.FromMinutes(8), ct);

    public async Task<JsonElement> RestoreAsync(string? path, CancellationToken ct = default)
    {
        try
        {
            var target = path;
            if (string.IsNullOrWhiteSpace(target))
                target = (await GetBackupsAsync(ct)).FirstOrDefault()?.Path;
            if (string.IsNullOrWhiteSpace(target)) throw new InvalidOperationException("没有可用备份");

            var core = await Task.Run(() => _execution.Restore(target), ct);
            AppLog.Write($"Core 还原完成: 成功 {core.Ok} 项, 失败 {core.Fail} 项");
            return JsonSerializer.SerializeToElement(new
            {
                core.Ok, core.Fail, core.File, core.Version, core.Records,
                Errors = core.Errors.Select(e => new { e.Id, e.Name, e.Message, e.Stage })
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            AppLog.Write("Core 还原失败: " + ex);
            throw;
        }
    }

    public async Task<JsonElement> RestoreAllAsync(CancellationToken ct = default)
    {
        try
        {
            var core = await Task.Run(() => _execution.RestoreAll(), ct);
            AppLog.Write($"Core 全量还原: {core.Files} 份备份, 成功 {core.Ok} 项, 失败 {core.Fail} 项");
            return JsonSerializer.SerializeToElement(new
            {
                core.Ok, core.Fail, core.Files,
                Report = core.Report.Select(r => new { r.File, r.Ok, r.Fail }),
                Errors = core.Errors.Select(e => new { e.Id, e.Name, e.Message, e.Stage })
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            AppLog.Write("Core 全量还原失败: " + ex);
            throw;
        }
    }

    public async Task<JsonElement> CreateRestorePointAsync(CancellationToken ct = default)
    {
        var (ok, message) = await Task.Run(_execution.CreateRestorePoint, ct);
        return JsonSerializer.SerializeToElement(new { Ok = ok, Message = message });
    }

    public Task<JsonElement> SaveGameProfileAsync(string exe, GameProfile profile, CancellationToken ct = default)
        => _engine.RequestAsync<JsonElement>("game_save", new { exe, profile }, TimeSpan.FromMinutes(2), ct);

    public Task<JsonElement> ApplyGameProfileAsync(string exe, GameProfile profile, CancellationToken ct = default)
        => _engine.RequestAsync<JsonElement>("game_apply", new { exe, profile }, TimeSpan.FromMinutes(2), ct);

    public Task<JsonElement> RemoveGameProfileAsync(string exe, CancellationToken ct = default)
        => _engine.RequestAsync<JsonElement>("game_remove", new { exe }, TimeSpan.FromMinutes(2), ct);

    public Task<JsonElement> StartGameAsync(string exe, GameProfile profile, CancellationToken ct = default)
        => _engine.RequestAsync<JsonElement>("game_start", new { exe, profile }, TimeSpan.FromMinutes(2), ct);

    public Task<string> AddGameAsync(string name, string exe, CancellationToken ct = default)
        => _engine.RequestAsync<string>("game_add", new { name, exe }, TimeSpan.FromMinutes(2), ct);

    public Task<JsonElement> RemoveManualGameAsync(string exe, CancellationToken ct = default)
        => _engine.RequestAsync<JsonElement>("game_delete", new { exe }, TimeSpan.FromMinutes(2), ct);

    private void SetBusy(bool busy, string? status)
    {
        IsBusy = busy;
        if (!string.IsNullOrEmpty(status)) SetStatus(status);
        Changed?.Invoke();
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString
    };
}

public static class AppLog
{
    private static readonly object Gate = new();

    public static void Write(string message)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}";
            lock (Gate)
            {
                var file = AppPaths.AppLogPath;
                if (File.Exists(file) && new FileInfo(file).Length > 2 * 1024 * 1024)
                    File.Move(file, file + ".1", true);
                File.AppendAllText(file, line, System.Text.Encoding.UTF8);
            }
        }
        catch { }
    }

    /// <summary>删除当前日志与轮转备份，返回是否成功。日志只用于排查问题。</summary>
    public static bool Clear()
    {
        try
        {
            lock (Gate)
            {
                foreach (var file in new[] { AppPaths.AppLogPath, AppPaths.AppLogPath + ".1" })
                {
                    if (File.Exists(file)) File.Delete(file);
                }
            }
            return true;
        }
        catch { return false; }
    }
}
