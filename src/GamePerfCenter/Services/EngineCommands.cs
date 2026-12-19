using System.Text.Json;
using GamePerfCenter.Core.Models;
using GamePerfCenter.Models;

namespace GamePerfCenter.Services;

/// <summary>
/// 引擎请求的唯一入口：请求名与超时集中在一张表里，页面只关心返回类型。
/// 新增命令时在 <see cref="Cmd"/> 补一行，超时不再散落在调用点。
/// </summary>
public sealed class EngineCommands
{
    private readonly record struct Command(string Name, TimeSpan Timeout);

    private static class Cmd
    {
        public static readonly Command Profiles = new("profiles", TimeSpan.FromMinutes(2));
        public static readonly Command SaveProfile = new("save_profile", TimeSpan.FromMinutes(2));
        public static readonly Command Games = new("games", TimeSpan.FromMinutes(5));
        public static readonly Command Diagnostics = new("diagnostics", TimeSpan.FromMinutes(8));
        public static readonly Command Startup = new("startup", TimeSpan.FromMinutes(3));
        public static readonly Command Background = new("background", TimeSpan.FromMinutes(3));
        public static readonly Command DriverHistory = new("driver_history", TimeSpan.FromMinutes(2));
        public static readonly Command Report = new("report", TimeSpan.FromMinutes(5));
        public static readonly Command Bundle = new("bundle", TimeSpan.FromMinutes(8));
        public static readonly Command GameSave = new("game_save", TimeSpan.FromMinutes(2));
        public static readonly Command GameApply = new("game_apply", TimeSpan.FromMinutes(2));
        public static readonly Command GameRemove = new("game_remove", TimeSpan.FromMinutes(2));
        public static readonly Command GameStart = new("game_start", TimeSpan.FromMinutes(2));
        public static readonly Command GameAdd = new("game_add", TimeSpan.FromMinutes(2));
        public static readonly Command GameDelete = new("game_delete", TimeSpan.FromMinutes(2));
    }

    private readonly EngineBridge _engine;

    public EngineCommands(EngineBridge engine) => _engine = engine;

    private Task<T> Request<T>(Command command, object? payload, CancellationToken ct)
        => _engine.RequestAsync<T>(command.Name, payload, command.Timeout, ct);

    /// <summary>回执类命令统一走这里：引擎的 JSON 形状在此收口，页面拿不到原始 JSON。</summary>
    private async Task<EngineReply> Reply(Command command, object? payload, CancellationToken ct)
        => EngineReply.Parse(await Request<JsonElement>(command, payload, ct));

    public Task<List<ProfileInfo>> GetProfilesAsync(CancellationToken ct = default)
        => Request<List<ProfileInfo>>(Cmd.Profiles, null, ct);

    public Task<string> SaveProfileAsync(string name, IEnumerable<string> ids, CancellationToken ct = default)
        => Request<string>(Cmd.SaveProfile, new { name, ids = ids.ToArray() }, ct);

    public Task<List<GameInfo>> GetGamesAsync(bool force, CancellationToken ct = default)
        => Request<List<GameInfo>>(Cmd.Games, new { force }, ct);

    public Task<List<DiagEntry>> GetDiagnosticsAsync(CancellationToken ct = default)
        => Request<List<DiagEntry>>(Cmd.Diagnostics, null, ct);

    public Task<List<StartupEntry>> GetStartupAsync(CancellationToken ct = default)
        => Request<List<StartupEntry>>(Cmd.Startup, null, ct);

    public Task<List<BackgroundProc>> GetBackgroundAsync(int top = 14, CancellationToken ct = default)
        => Request<List<BackgroundProc>>(Cmd.Background, new { top }, ct);

    public Task<DriverHistoryWrapper> GetDriverHistoryAsync(CancellationToken ct = default)
        => Request<DriverHistoryWrapper>(Cmd.DriverHistory, null, ct);

    public Task<string> ExportReportAsync(CancellationToken ct = default)
        => Request<string>(Cmd.Report, null, ct);

    public Task<string> ExportBundleAsync(CancellationToken ct = default)
        => Request<string>(Cmd.Bundle, null, ct);

    public Task<EngineReply> SaveGameProfileAsync(string exe, GameProfile profile, CancellationToken ct = default)
        => Reply(Cmd.GameSave, new { exe, profile }, ct);

    public Task<EngineReply> ApplyGameProfileAsync(string exe, GameProfile profile, CancellationToken ct = default)
        => Reply(Cmd.GameApply, new { exe, profile }, ct);

    public Task<EngineReply> RemoveGameProfileAsync(string exe, CancellationToken ct = default)
        => Reply(Cmd.GameRemove, new { exe }, ct);

    public Task<EngineReply> StartGameAsync(string exe, GameProfile profile, CancellationToken ct = default)
        => Reply(Cmd.GameStart, new { exe, profile }, ct);

    public Task<string> AddGameAsync(string name, string exe, CancellationToken ct = default)
        => Request<string>(Cmd.GameAdd, new { name, exe }, ct);

    public Task<EngineReply> RemoveManualGameAsync(string exe, CancellationToken ct = default)
        => Reply(Cmd.GameDelete, new { exe }, ct);
}
