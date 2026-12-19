using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GamePerfCenter.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions SaveJson = new() { WriteIndented = true };

    private JsonObject _root = new();

    public string Theme { get; set; } = "dark";
    public string Material { get; set; } = "deep";
    /// <summary>界面语言：zh 为中文，en 为英文。只影响界面文案，不改引擎输出。</summary>
    public string Language { get; set; } = DefaultLanguage();
    public bool MinimizeToTray { get; set; }
    public bool NotifyDriver { get; set; } = true;
    /// <summary>启动时是否弹出 UAC 请求管理员权限；关闭后固定以标准用户进入只读模式。</summary>
    public bool RequestElevation { get; set; } = true;
    /// <summary>关闭界面动效：数值滚动与入场淡入直接跳到终态。</summary>
    public bool ReduceMotion { get; set; }
    /// <summary>上一次便携包的导出目录；为空时“打开导出位置”回退到桌面。</summary>
    public string LastExportDir { get; set; } = "";
    /// <summary>最近一次成功检查更新的 UTC 时间（ISO 8601），失败提示里用作参照。</summary>
    public string LastUpdateCheckUtc { get; set; } = "";
    /// <summary>启动时是否静默检查更新。关闭后只在设置页手动检查。</summary>
    public bool AutoCheckUpdate { get; set; } = true;
    /// <summary>用户点过“忽略此版本”的版本号；同一个版本不再提示，出现更高版本时重新提示。</summary>
    public string DismissedUpdateTag { get; set; } = "";
    /// <summary>清理旧备份时保留的份数（5/10/20/30）。</summary>
    public int BackupKeep { get; set; } = GamePerfCenter.Core.Services.BackupPolicy.DefaultKeep;

    /// <summary>命令面板的最近使用记录，最多 8 条，只存命令 Id。</summary>
    public List<string> CommandRecents { get; private set; } = new();

    public void RecordCommand(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        CommandRecents.Remove(id);
        CommandRecents.Insert(0, id);
        if (CommandRecents.Count > 8) CommandRecents.RemoveRange(8, CommandRecents.Count - 8);
    }

    public SettingsService()
    {
        Load();
    }

    public void Load()
    {
        try
        {
            if (!File.Exists(AppPaths.SettingsPath)) return;
            var text = File.ReadAllText(AppPaths.SettingsPath, Encoding.UTF8).TrimStart('\uFEFF');
            if (string.IsNullOrWhiteSpace(text)) return;
            _root = JsonNode.Parse(text) as JsonObject ?? new JsonObject();
            var theme = GetString(nameof(Theme), "dark").ToLowerInvariant();
            Theme = theme is "light" or "system" ? theme : "dark";
            var material = GetString(nameof(Material), "deep").ToLowerInvariant();
            Material = material is "mica" or "mica-alt" or "glass" ? material : "deep";
            Language = GetString(nameof(Language), DefaultLanguage()).ToLowerInvariant() == "en" ? "en" : "zh";
            MinimizeToTray = GetBool(nameof(MinimizeToTray), false);
            NotifyDriver = GetBool(nameof(NotifyDriver), true);
            RequestElevation = GetBool(nameof(RequestElevation), true);
            ReduceMotion = GetBool(nameof(ReduceMotion), false);
            LastExportDir = GetString(nameof(LastExportDir), "");
            LastUpdateCheckUtc = GetString(nameof(LastUpdateCheckUtc), "");
            AutoCheckUpdate = GetBool(nameof(AutoCheckUpdate), true);
            DismissedUpdateTag = GetString(nameof(DismissedUpdateTag), "");
            BackupKeep = GamePerfCenter.Core.Services.BackupPolicy.NormalizeKeep(
                GetInt(nameof(BackupKeep), GamePerfCenter.Core.Services.BackupPolicy.DefaultKeep));

            CommandRecents = new List<string>();
            if (_root[nameof(CommandRecents)] is JsonArray array)
            {
                foreach (var node in array)
                {
                    var id = node?.GetValue<string>();
                    if (!string.IsNullOrWhiteSpace(id) && !CommandRecents.Contains(id)) CommandRecents.Add(id);
                    if (CommandRecents.Count >= 8) break;
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("读取设置失败: " + ex.Message);
        }
    }

    public bool Save()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.BaseDir);
            _root["Version"] = 3;
            _root.Remove("ExperimentalDpi");
            _root.Remove("ShowRenderInfo");
            _root[nameof(Theme)] = Theme;
            _root[nameof(Material)] = Material;
            _root[nameof(Language)] = Language;
            _root[nameof(MinimizeToTray)] = MinimizeToTray;
            _root[nameof(NotifyDriver)] = NotifyDriver;
            _root[nameof(RequestElevation)] = RequestElevation;
            _root[nameof(ReduceMotion)] = ReduceMotion;
            _root[nameof(LastExportDir)] = LastExportDir;
            _root[nameof(LastUpdateCheckUtc)] = LastUpdateCheckUtc;
            _root[nameof(AutoCheckUpdate)] = AutoCheckUpdate;
            _root[nameof(DismissedUpdateTag)] = DismissedUpdateTag;
            _root[nameof(BackupKeep)] = GamePerfCenter.Core.Services.BackupPolicy.NormalizeKeep(BackupKeep);
            var recents = new JsonArray();
            foreach (var id in CommandRecents) recents.Add(id);
            _root[nameof(CommandRecents)] = recents;
            _root["Updated"] = DateTime.Now.ToString("s");
            _root["Ui"] = "winui3";
            var json = _root.ToJsonString(SaveJson);
            File.WriteAllText(AppPaths.SettingsPath, json, new UTF8Encoding(true));
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Write("保存设置失败: " + ex.Message);
            return false;
        }
    }

    /// <summary>
    /// 在 AppServices 构造之前读取“启动时请求管理员权限”。
    /// 文件缺失、损坏或字段未写入时按开启处理，保证默认行为与旧版本一致。
    /// </summary>
    public static bool PeekRequestElevation()
    {
        try
        {
            if (!File.Exists(AppPaths.SettingsPath)) return true;
            var text = File.ReadAllText(AppPaths.SettingsPath, Encoding.UTF8).TrimStart('\uFEFF');
            if (string.IsNullOrWhiteSpace(text)) return true;
            if (JsonNode.Parse(text) is not JsonObject root) return true;
            return root[nameof(RequestElevation)]?.GetValue<bool>() ?? true;
        }
        catch (Exception ex)
        {
            AppLog.Write("读取提权设置失败，按默认开启处理: " + ex.Message);
            return true;
        }
    }

    private int GetInt(string key, int fallback)
    {
        try { return _root[key]?.GetValue<int>() ?? fallback; } catch { return fallback; }
    }

    private string GetString(string key, string fallback)
    {
        try { return _root[key]?.GetValue<string>() ?? fallback; } catch { return fallback; }
    }

    /// <summary>首次启动没有 Language 字段时跟随系统：中文系统用中文，其余语言回退英文。</summary>
    private static string DefaultLanguage()
        => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? "zh" : "en";

    private bool GetBool(string key, bool fallback)
    {
        try { return _root[key]?.GetValue<bool>() ?? fallback; } catch { return fallback; }
    }
}
