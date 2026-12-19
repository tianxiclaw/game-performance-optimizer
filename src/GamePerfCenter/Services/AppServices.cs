using GamePerfCenter.Core.Services;

namespace GamePerfCenter.Services;

public sealed class AppServices
{
    public SettingsService Settings { get; } = new();
    public EngineBridge Engine { get; } = new();
    // 仅用于更新检查等少量网络请求；超时短，失败由调用方提示。
    public HttpClient Http { get; } = new() { Timeout = TimeSpan.FromSeconds(15) };
    public AppState State { get; }
    /// <summary>引擎命令面：请求名与超时集中在 EngineCommands。</summary>
    public EngineCommands Commands { get; }
    /// <summary>快照的唯一 owner：缓存、失效与版本校验。</summary>
    public SnapshotStore Snapshots { get; }
    public DriverService Drivers { get; } = new();
    public DriverInventoryService DriverInventory { get; } = new();
    public DriverOperationService DriverOperations { get; } = new();
    public OptimizationCatalogService OptimizationCatalog { get; }
    public OptimizationExecutionService OptimizationExecution { get; }
    public LiveMetricsService Metrics { get; } = new();

    /// <summary>启动时的静默更新检查；只在发现新版本时才留下可点提示。</summary>
    public UpdateWatcher Updates { get; }

    public AppServices()
    {
        // Core 的静默失败统一落到 data\winui.log，便于从用户日志定位真实原因。
        CoreDiagnostics.SetSink(AppLog.Write);
        OptimizationCatalog = new OptimizationCatalogService(AppPaths.BaseDir, AppPaths.EnginePath);
        OptimizationExecution = new OptimizationExecutionService(AppPaths.BaseDir, AppPaths.BackupDir,
            AppPaths.UserSid);
        Commands = new EngineCommands(Engine);
        Snapshots = new SnapshotStore(
            (payload, ct) => Engine.RequestAsync("snapshot", payload, TimeSpan.FromMinutes(6), ct),
            Path.Combine(AppPaths.DataDir, "last-snapshot.json"),
            AppPaths.Version,
            AppPaths.EngineFingerprint);
        State = new AppState(Engine, OptimizationCatalog, OptimizationExecution, Snapshots);
        Updates = new UpdateWatcher(this);
    }
}
