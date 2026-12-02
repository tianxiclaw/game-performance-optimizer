using System.Globalization;
using System.Security.Principal;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using GamePerfCenter.Core.Infrastructure;
using GamePerfCenter.Core.Models;
using Microsoft.Win32;

namespace GamePerfCenter.Core.Services;

/// <summary>
/// 优化项执行内核：应用、预览、备份、还原统一在这里完成。
/// 项目录（哪些项适用于本机）仍由 PowerShell 引擎生成，保证硬件分支只有一份实现。
/// 备份 JSON 的字段与引擎完全兼容，旧版引擎创建的备份也能在这里还原。
/// </summary>
public sealed partial class OptimizationExecutionService
{
    private const string GraphicsDrivers = @"HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
    private const string PnpCleanPath = @"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches\Device Driver Packages";
    private const string NicClassPath = @"HKLM:\SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}";
    private const string DwmExe = @"C:\Windows\System32\dwm.exe";
    private const uint PnpPowerBits = 24;
    private const uint DpstBit = 16;
    private const uint PsrBit = 0x80000000;

    private static readonly Regex NicSubKeyPattern = new(@"^\d{4}$", RegexOptions.Compiled);

    private readonly string _baseDirectory;
    private readonly string _backupDirectory;
    private readonly string _userSid;
    private readonly string _gpuPreferencesPath;
    private readonly Dictionary<string, KindHandler> _handlers;

    private static readonly JsonSerializerOptions BackupJson = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>读取备份文件专用。只读、不可变，避免每次反序列化都新建选项对象。</summary>
    private static readonly JsonSerializerOptions BackupReadJson = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public OptimizationExecutionService(string? baseDirectory = null, string? backupDirectory = null,
        string? userSid = null)
    {
        _baseDirectory = baseDirectory ?? AppContext.BaseDirectory;
        _backupDirectory = backupDirectory ?? Path.Combine(_baseDirectory, "backups");
        _userSid = userSid ?? GetCurrentSid();
        _gpuPreferencesPath = $@"Registry::HKEY_USERS\{_userSid}\SOFTWARE\Microsoft\DirectX\UserGpuPreferences";
        _handlers = BuildHandlers();
    }

    public string BackupDirectory => _backupDirectory;

    // ───────────────────────────────────────────────────────
    // 应用 / 预览
    // ───────────────────────────────────────────────────────
    public OptimizationApplyResult Apply(OptimizationCatalog catalog, IEnumerable<string> ids,
        OptimizationApplyOptions options)
    {
        var wanted = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
        var selected = catalog.Items.Where(item => wanted.Contains(item.Id)).ToList();
        var missing = wanted.Where(id => selected.All(item => !string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        var result = Apply(catalog.Context, selected, options);
        foreach (var id in missing)
            result.Errors.Add(new OptimizationError { Id = id, Message = "目录中没有该优化项", Stage = "plan" });
        result.Fail += missing.Length;
        return result;
    }

    public OptimizationApplyResult Apply(OptimizationContext context, IReadOnlyList<OptimizationItem> items,
        OptimizationApplyOptions options)
    {
        var result = new OptimizationApplyResult { DryRun = options.DryRun };
        if (items.Count == 0)
        {
            result.Errors.Add(new OptimizationError { Message = "没有选中有效的优化项", Stage = "plan" });
            result.Fail = 1;
            return result;
        }

        var planRecords = new List<OptimizationBackupRecord>();
        var plannedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            try
            {
                var record = Execute(item, context, write: false);
                planRecords.Add(record);
                plannedIds.Add(item.Id);
                if (!IsSatisfied(item, record))
                    result.Preview.Add(BuildPreview(item, record));
            }
            catch (Exception ex)
            {
                result.Errors.Add(new OptimizationError
                {
                    Id = item.Id, Name = item.Name, Message = ex.Message, Stage = "plan"
                });
            }
        }

        var planErrors = result.Errors.Count;

        if (options.DryRun)
        {
            result.Ok = planRecords.Count;
            result.Fail = planErrors;
            result.Records = planRecords;
            return result;
        }

        result.Fail += planErrors;

        if (!options.NoRegSnapshot && planRecords.Count > 0)
        {
            try
            {
                var (dir, failures) = ExportRegSnapshot(planRecords);
                result.RegDir = dir;
                if (failures > 0)
                {
                    result.Errors.Add(new OptimizationError
                    {
                        Message = $"注册表快照有 {failures} 个键导出失败，JSON 备份仍可用",
                        Stage = "snapshot"
                    });
                }
            }
            catch (Exception ex)
            {
                result.Errors.Add(new OptimizationError
                {
                    Message = "注册表快照导出失败: " + ex.Message, Stage = "snapshot"
                });
            }
        }

        // 关键顺序：先把原值备份落盘，再改系统。
        // 计划阶段失败的项不会进入写入循环，因此 planRecords 覆盖了所有会被写入的项。
        if (!options.NoBackup && planRecords.Count > 0)
        {
            try
            {
                result.Backup = WriteBackup(planRecords);
            }
            catch (Exception ex)
            {
                result.Errors.Add(new OptimizationError
                {
                    Message = "备份写入失败，已中止应用: " + ex.Message, Stage = "backup"
                });
                result.Fail = items.Count;
                return result;
            }
        }

        if (options.RestorePoint)
        {
            var (ok, message) = CreateRestorePoint();
            result.RestorePointCreated = ok;
            result.RestorePointMessage = message;
        }

        var records = new List<OptimizationBackupRecord>();
        var appliedItems = new List<OptimizationItem>();
        foreach (var item in items)
        {
            // 计划阶段读不到状态的项不写入，避免出现“改了但没有原值记录”的残留。
            if (!plannedIds.Contains(item.Id)) continue;

            try
            {
                var record = Execute(item, context, write: true);
                // 先记录原值，再回读。即使回读不一致，备份也必须覆盖这次写入。
                records.Add(record);

                var verification = Verify(item, context);
                result.Verifications.Add(verification);
                if (!verification.Ok)
                {
                    CoreDiagnostics.Log(
                        $"回读校验不一致 {item.Id}: 期望 {verification.Expected}，实际 {verification.Actual}");
                    result.Errors.Add(new OptimizationError
                    {
                        Id = item.Id, Name = item.Name,
                        Message = $"回读校验不一致：期望 {verification.Expected}，实际 {verification.Actual}",
                        Stage = "verify"
                    });
                    result.Fail++;
                    continue;
                }

                appliedItems.Add(item);
                result.Ok++;
            }
            catch (Exception ex)
            {
                CoreDiagnostics.Log($"应用失败 {item.Id}: {ex.Message}");
                result.Errors.Add(new OptimizationError
                {
                    Id = item.Id, Name = item.Name, Message = ex.Message, Stage = "apply"
                });
                result.Fail++;
            }
        }

        result.Records = records;

        if (appliedItems.Count > 0 &&
            !WritePendingState(appliedItems, result.Errors
                    .Where(e => e.Stage is "apply" or "verify").ToList(),
                result.Backup))
        {
            result.Errors.Add(new OptimizationError
            {
                Message = "待重启状态写入失败，本次应用的完成情况可能无法在下次启动时复核",
                Stage = "state"
            });
        }

        return result;
    }

    /// <summary>只读探测单项状态，供 CLI / WinUI 展示。</summary>
    public (bool Supported, bool Satisfied, string Current) Probe(OptimizationItem item, OptimizationContext context)
    {
        try
        {
            var record = Execute(item, context, write: false);
            return (true, IsSatisfied(item, record), CurrentText(item, record));
        }
        catch (Exception ex)
        {
            return (false, false, "查询异常: " + ex.Message);
        }
    }

    // ───────────────────────────────────────────────────────
    // 还原
    // ───────────────────────────────────────────────────────
    public OptimizationRestoreResult Restore(string path, bool dryRun = false)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("备份不存在", path);

        OptimizationBackupFile? data;
        try
        {
            data = JsonSerializer.Deserialize<OptimizationBackupFile>(File.ReadAllText(path, Encoding.UTF8),
                BackupReadJson);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("备份解析失败: " + ex.Message, ex);
        }

        if (data?.Records is null || data.Records.Count == 0)
            throw new InvalidOperationException("备份中无记录");

        var records = data.Records.ToList();
        records.Reverse(); // 同一值被多项按位修改时，逆序才能正确回退

        var result = new OptimizationRestoreResult
        {
            File = path,
            Version = data.Version,
            Records = records.Count,
            DryRun = dryRun
        };

        foreach (var record in records)
        {
            try
            {
                if (!dryRun)
                {
                    RestoreRecord(record);
                    // 写入不抛异常不等于值真的回来了：回读一次，与备份原值对照。
                    var mismatch = InspectRestoreRecord(record);
                    if (mismatch is not null)
                        throw new InvalidOperationException("回读不一致：" + mismatch);
                }
                result.Ok++;
            }
            catch (Exception ex)
            {
                CoreDiagnostics.Log($"还原失败 {record.Id}: {ex.Message}");
                result.Fail++;
                result.Errors.Add(new OptimizationError
                {
                    Id = record.Id, Message = ex.Message, Stage = "restore"
                });
            }
        }

        return result;
    }

    public OptimizationRestoreAllResult RestoreAll()
    {
        var result = new OptimizationRestoreAllResult();
        foreach (var file in EnumerateBackupFiles())
        {
            try
            {
                var one = Restore(file.FullName);
                result.Ok += one.Ok;
                result.Fail += one.Fail;
                result.Files++;
                result.Errors.AddRange(one.Errors);
                result.Report.Add(new OptimizationRestoreFileResult
                {
                    File = file.Name, Ok = one.Ok, Fail = one.Fail
                });
            }
            catch (Exception ex)
            {
                CoreDiagnostics.Log($"还原备份 {file.Name} 失败: {ex.Message}");
                result.Fail++;
                result.Errors.Add(new OptimizationError { Id = file.Name, Message = ex.Message, Stage = "restore" });
                result.Report.Add(new OptimizationRestoreFileResult { File = file.Name, Ok = 0, Fail = 1 });
            }
        }
        return result;
    }

    public List<OptimizationBackupInfo> GetBackups()
    {
        var list = new List<OptimizationBackupInfo>();
        foreach (var file in EnumerateBackupFiles())
        {
            var time = file.LastWriteTime.ToString("s");
            var count = 0;
            try
            {
                var data = JsonSerializer.Deserialize<OptimizationBackupFile>(
                    File.ReadAllText(file.FullName, Encoding.UTF8),
                    BackupReadJson);
                if (!string.IsNullOrWhiteSpace(data?.Time)) time = data!.Time!;
                count = data?.Records.Count ?? 0;
            }
            catch (Exception ex)
            {
                CoreDiagnostics.Log($"读取备份 {file.Name} 失败: {ex.Message}");
            }

            list.Add(new OptimizationBackupInfo
            {
                Name = file.Name,
                Path = file.FullName,
                Time = time,
                Size = file.Length,
                Records = count
            });
        }
        return list;
    }

    /// <summary>删除单份备份。只接受备份目录根层、文件名符合 backup_*.json 的文件。</summary>
    public bool DeleteBackup(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            var full = Path.GetFullPath(path);
            var root = Path.GetFullPath(_backupDirectory);
            var name = Path.GetFileName(full);
            var relative = Path.GetRelativePath(root, full);
            if (!string.Equals(relative, name, StringComparison.OrdinalIgnoreCase)) return false;
            if (!name.StartsWith("backup_", StringComparison.OrdinalIgnoreCase) ||
                !name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                return false;
            if (File.Exists(full)) File.Delete(full);
            return true;
        }
        catch (Exception ex)
        {
            CoreDiagnostics.Log($"删除备份失败 {path}: {ex.Message}");
            return false;
        }
    }

    public OptimizationPendingState? GetPendingState()
    {
        var path = Path.Combine(_backupDirectory, "state_last_apply.json");
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<OptimizationPendingState>(File.ReadAllText(path, Encoding.UTF8),
                BackupReadJson);
        }
        catch (Exception ex)
        {
            CoreDiagnostics.Log($"读取待重启状态失败: {ex.Message}");
            return null;
        }
    }

    public OptimizationPendingReboot GetPendingReboot()
    {
        var reasons = new List<string>();
        var ignored = 0;

        if (KeyExists(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending"))
            reasons.Add("CBS");
        if (KeyExists(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired"))
            reasons.Add("WindowsUpdate");

        try
        {
            var pending = ReadValue(@"HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager", "PendingFileRenameOperations");
            if (pending.Exists && pending.Value is string[] operations)
            {
                for (var i = 0; i + 1 < operations.Length; i += 2)
                {
                    var source = operations[i];
                    if (string.IsNullOrWhiteSpace(source)) continue;
                    string? file = null;
                    if (source.StartsWith(@"\??\", StringComparison.Ordinal)) file = source[4..];
                    else if (source.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase))
                        file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), source[12..]);
                    else if (source.StartsWith(@"\DosDevices\", StringComparison.OrdinalIgnoreCase)) file = source[12..];

                    if (file is null) { ignored++; continue; }
                    if (File.Exists(file)) reasons.Add("PendingFileRename");
                }
            }
        }
        catch (Exception ex)
        {
            CoreDiagnostics.Log($"读取待重启文件列表失败: {ex.Message}");
        }

        if (KeyExists(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\PackagesPending"))
            reasons.Add("PackagesPending");

        return new OptimizationPendingReboot
        {
            Pending = reasons.Count > 0,
            Reasons = reasons.Distinct().ToList(),
            Ignored = ignored
        };
    }

    public (bool Ok, string Message) CreateRestorePoint()
    {
        try
        {
            PowerShellRunner.RunScript(
                "Checkpoint-Computer -Description '游戏性能优化 - 应用前' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop | Out-Null",
                TimeSpan.FromMinutes(5));
            return (true, "已创建系统还原点");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    // ───────────────────────────────────────────────────────
    // 执行单个 Kind（write=false 时只读预演）
    // ───────────────────────────────────────────────────────
    private OptimizationBackupRecord Execute(OptimizationItem item, OptimizationContext context, bool write)
    {
        var kind = item.Kind ?? "";
        var handler = FindHandler(kind);
        if (handler?.Execute is null)
            throw new InvalidOperationException($"未注册 Kind: {kind}");
        return handler.Execute(item, context, write);
    }

    private OptimizationBackupRecord ApplyBitMask(OptimizationItem item, string kind, string path,
        string valueName, uint mask, bool write)
    {
        var original = ReadValue(path, valueName);
        var current = original.AsUInt32();
        var updated = current | mask;
        var added = mask & ~current;
        if (write) WriteUInt32(path, valueName, updated);
        return Record(item, kind, r =>
        {
            r.SK = path; r.BM = mask; r.AB = added;
            r.OV = ToElement(current); r.OE = original.Exists;
        });
    }

    private static OptimizationBackupRecord Record(OptimizationItem item, string kind,
        Action<OptimizationBackupRecord> fill)
    {
        var record = new OptimizationBackupRecord { Id = item.Id, Kind = kind };
        fill(record);
        return record;
    }

    // ───────────────────────────────────────────────────────
    // Kind 还原
    // ───────────────────────────────────────────────────────
    private void RestoreRecord(OptimizationBackupRecord r)
    {
        var kind = r.Kind ?? "";
        var handler = FindHandler(kind);
        if (handler?.Restore is null)
            throw new InvalidOperationException($"未注册 Kind: {kind}");
        handler.Restore(r);
    }

    private void RestoreBitMask(OptimizationBackupRecord r, string valueName)
    {
        var path = r.GetString("SK", "SubKey", "Path");
        if (string.IsNullOrWhiteSpace(path)) throw new InvalidOperationException("备份缺少子键路径");

        var bits = r.AB ?? r.BM;
        if (bits is not null)
        {
            var current = ReadValue(path, valueName).AsUInt32();
            var updated = current & ~bits.Value;
            WriteUInt32(path, valueName, updated);
        }
        else if ((r.OE ?? false) && r.OV is not null)
        {
            WriteValue(path, valueName, r.GetElement("OV"), "DWord");
        }
        else
        {
            DeleteValue(path, valueName);
        }
    }

    private void ClearBit(OptimizationBackupRecord r, string valueName, uint bit)
    {
        var path = r.GetString("SK", "SubKey");
        if (string.IsNullOrWhiteSpace(path)) throw new InvalidOperationException("备份缺少子键路径");
        var current = ReadValue(path, valueName).AsUInt32();
        WriteUInt32(path, valueName, current & ~bit);
    }

    private static void RestoreRegistryValue(string path, string name, string type, JsonElement? value, bool existed)
    {
        if (existed && value is not null) WriteValue(path, name, value, type);
        else DeleteValue(path, name);
    }

    // ───────────────────────────────────────────────────────
    // 还原回读：确认目标值真的回到了备份里的原样
    // ───────────────────────────────────────────────────────
    private string? InspectRestoreRecord(OptimizationBackupRecord r)
        => FindHandler(r.Kind)?.Inspect?.Invoke(r);

    private static string? CheckRegistry(string path, string name, string? type, JsonElement? expected, bool existed) =>
        RestoreVerification.CompareRegistry(name, ReadValue(path, name), type, expected, existed);

    private string? CheckBitMask(OptimizationBackupRecord r, string valueName)
    {
        var path = r.GetString("SK", "SubKey", "Path");
        if (string.IsNullOrWhiteSpace(path)) return null;

        var actual = ReadValue(path!, valueName);
        var bits = r.AB ?? r.BM;
        if (bits is null)
            return RestoreVerification.CompareRegistry(valueName, actual, "DWord", r.GetElement("OV"), r.OE ?? false);

        var want = (JsonValue.ToUInt32(r.GetElement("OV")) ?? 0) & bits.Value;
        var got = actual.AsUInt32() & bits.Value;
        return want == got ? null : $"{valueName} 期望位 0x{want:X}，实际 0x{got:X}";
    }

    private string? CheckClearBit(OptimizationBackupRecord r, string valueName, uint bit)
    {
        var path = r.GetString("SK", "SubKey");
        if (string.IsNullOrWhiteSpace(path)) return null;
        var got = ReadValue(path!, valueName).AsUInt32();
        return (got & bit) == 0 ? null : $"{valueName} 的 0x{bit:X} 位仍置位";
    }

    // ───────────────────────────────────────────────────────
    // 状态判定 / 预览文本
    // ───────────────────────────────────────────────────────
    /// <summary>
    /// 写入后重新执行一次只读探测，用同一套状态判定核对实际值。
    /// 覆盖所有 Kind，避免为注册表/服务/电源各写一份回读逻辑而漏项。
    /// </summary>
    private OptimizationVerification Verify(OptimizationItem item, OptimizationContext context)
    {
        var verification = new OptimizationVerification
        {
            Id = item.Id, Name = item.Name, Kind = item.Kind, Expected = ExpectedText(item)
        };
        try
        {
            var actual = Execute(item, context, write: false);
            verification.Ok = IsSatisfied(item, actual);
            verification.Actual = CurrentText(item, actual);
        }
        catch (Exception ex)
        {
            verification.Ok = false;
            verification.Actual = "回读失败: " + ex.Message;
        }
        return verification;
    }

    private static string ExpectedText(OptimizationItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.TargetLabel)) return item.TargetLabel!;
        if (!string.IsNullOrWhiteSpace(item.TargetText)) return item.TargetText!;
        if (item.TargetUInt32 is { } number) return number.ToString(CultureInfo.InvariantCulture);
        if (item.MR is { } refresh) return $"{refresh}Hz";
        return item.Kind ?? "";
    }

    private bool IsSatisfied(OptimizationItem item, OptimizationBackupRecord record) =>
        FindHandler(item.Kind)?.Satisfied(item, record) ?? false;

    private static bool ValueMatches(JsonElement? value, JsonElement? target, string? type)
    {
        if (target is null) return value is null;
        if (string.Equals(type, "DWord", StringComparison.OrdinalIgnoreCase) ||
            target.Value.ValueKind == JsonValueKind.Number)
            return (JsonValue.ToUInt32(value) ?? 0) == (JsonValue.ToUInt32(target) ?? 0);
        return string.Equals(JsonValue.ToString(value), JsonValue.ToString(target),
            StringComparison.OrdinalIgnoreCase);
    }

    private OptimizationPreview BuildPreview(OptimizationItem item, OptimizationBackupRecord record) =>
        new()
        {
            Id = item.Id,
            Name = item.Name,
            Cat = item.Cat,
            Kind = item.Kind,
            Current = CurrentText(item, record),
            Target = item.TargetLabel,
            Risk = item.Risk,
            NeedsReboot = NeedsReboot(item)
        };

    private string CurrentText(OptimizationItem item, OptimizationBackupRecord record) =>
        FindHandler(item.Kind)?.Current(item, record) ?? FormatValue(record.OV, record.OE ?? false);

    private static string FormatValue(JsonElement? value, bool exists) =>
        !exists || value is null ? "(未设置)" : JsonValue.ToString(value) ?? "";

    private bool NeedsReboot(OptimizationItem item)
    {
        if (FindHandler(item.Kind)?.Reboot == true) return true;
        return item.Id is "hags" or "tcpoffload" or "idpst" or "ipsr" or "nvpstate" or "amdulps";
    }

    // ───────────────────────────────────────────────────────
    // 备份 / 快照 / 待重启状态
    // ───────────────────────────────────────────────────────
    internal string WriteBackup(IReadOnlyList<OptimizationBackupRecord> records)
    {
        Directory.CreateDirectory(_backupDirectory);
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var path = Path.Combine(_backupDirectory, $"backup_{stamp}.json");
        if (File.Exists(path))
            path = Path.Combine(_backupDirectory, $"backup_{stamp}_{DateTime.Now:fff}.json");

        var data = new OptimizationBackupFile
        {
            Time = DateTime.Now.ToString("s"),
            Version = "v5.0",
            Records = records.ToList()
        };
        File.WriteAllText(path, JsonSerializer.Serialize(data, BackupJson), new UTF8Encoding(false));
        return path;
    }

    private bool WritePendingState(IReadOnlyList<OptimizationItem> items,
        IReadOnlyList<OptimizationError> errors, string? backup)
    {
        try
        {
            Directory.CreateDirectory(_backupDirectory);
            var state = new OptimizationPendingState
            {
                Time = DateTime.Now.ToString("s"),
                Items = items.Select(i => new OptimizationPendingItem { Id = i.Id, Name = i.Name }).ToList(),
                Errors = errors.ToList(),
                Backup = backup,
                Checked = false
            };
            File.WriteAllText(Path.Combine(_backupDirectory, "state_last_apply.json"),
                JsonSerializer.Serialize(state, BackupJson), new UTF8Encoding(false));
            return true;
        }
        catch (Exception ex)
        {
            CoreDiagnostics.Log($"写入待重启状态失败: {ex.Message}");
            return false;
        }
    }

    private (string? Dir, int Failures) ExportRegSnapshot(IReadOnlyList<OptimizationBackupRecord> records)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var record in records)
        {
            foreach (var name in new[] { "P", "SK", "R", "SubKey", "Path" })
            {
                var raw = record.GetString(name);
                if (string.IsNullOrWhiteSpace(raw)) continue;
                if (RegistryPath.TryParse(raw, out var location)) keys.Add(location.ToRegExePath());
            }
        }
        if (keys.Count == 0) return (null, 0);

        var dir = Path.Combine(_backupDirectory, $"reg_{DateTime.Now:yyyyMMdd_HHmmss}");
        Directory.CreateDirectory(dir);
        var index = 0;
        var failures = 0;
        foreach (var key in keys)
        {
            index++;
            var safe = Regex.Replace(key, @"[^A-Za-z0-9_\-]", "_");
            if (safe.Length > 70) safe = safe[^70..];
            var file = Path.Combine(dir, $"{index:D2}_{safe}.reg");
            try
            {
                PowerShellRunner.Execute("reg.exe", new[] { "export", key, file, "/y" },
                    TimeSpan.FromSeconds(30));
            }
            catch (Exception ex)
            {
                failures++;
                CoreDiagnostics.Log($"导出注册表快照失败 {key}: {ex.Message}");
            }
        }
        return (dir, failures);
    }

    private IEnumerable<FileInfo> EnumerateBackupFiles()
    {
        if (!Directory.Exists(_backupDirectory)) yield break;
        foreach (var file in new DirectoryInfo(_backupDirectory)
                     .GetFiles("backup_*.json")
                     .OrderByDescending(f => f.LastWriteTime))
            yield return file;
    }

    // ───────────────────────────────────────────────────────
    // 注册表 / 网卡 / 电源辅助
    // ───────────────────────────────────────────────────────
    private static RegistryValueSnapshot ReadValue(string path, string name)
    {
        if (!RegistryPath.TryParse(path, out var location)) return default;
        try
        {
            using var key = location.Open(writable: false);
            if (key is null) return default;
            var names = key.GetValueNames();
            if (!names.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase))) return default;
            var value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            var kind = key.GetValueKind(name);
            return new RegistryValueSnapshot(true, value, kind);
        }
        catch (Exception ex)
        {
            CoreDiagnostics.Log($"读取注册表值失败 {path}\\{name}: {ex.Message}");
            return default;
        }
    }

    private static void WriteValue(string path, string name, JsonElement? value, string type)
    {
        if (!RegistryPath.TryParse(path, out var location))
            throw new InvalidOperationException($"无法解析注册表路径: {path}");
        using var key = location.Open(writable: true)
                        ?? throw new InvalidOperationException($"无法打开注册表路径: {path}");

        var kind = ParseKind(type);
        object data = kind switch
        {
            RegistryValueKind.DWord => unchecked((int)(JsonValue.ToUInt32(value) ?? 0)),
            RegistryValueKind.QWord => (long)(JsonValue.ToUInt32(value) ?? 0),
            RegistryValueKind.MultiString => (JsonValue.ToString(value) ?? "").Split('\0',
                StringSplitOptions.RemoveEmptyEntries),
            RegistryValueKind.Binary => ParseBinary(JsonValue.ToString(value)),
            _ => JsonValue.ToString(value) ?? ""
        };
        key.SetValue(name, data, kind);
    }

    private static void WriteUInt32(string path, string name, uint value) =>
        WriteValue(path, name, ToElement(value), "DWord");

    private static void DeleteValue(string path, string name)
    {
        if (!RegistryPath.TryParse(path, out var location)) return;
        try
        {
            using var key = location.Open(writable: true);
            if (key is null) return;
            var names = key.GetValueNames();
            if (names.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
                key.DeleteValue(name, throwOnMissingValue: false);
        }
        catch (Exception ex)
        {
            CoreDiagnostics.Log($"删除注册表值失败 {path}\\{name}: {ex.Message}");
        }
    }

    private static bool KeyExists(string path)
    {
        if (!RegistryPath.TryParse(path, out var location)) return false;
        try
        {
            using var key = location.Open(writable: false);
            return key is not null;
        }
        catch (Exception ex)
        {
            CoreDiagnostics.Log($"探测注册表路径失败 {path}: {ex.Message}");
            return false;
        }
    }

    private static RegistryValueKind ParseKind(string type) => type.ToLowerInvariant() switch
    {
        "dword" => RegistryValueKind.DWord,
        "qword" => RegistryValueKind.QWord,
        "expandstring" => RegistryValueKind.ExpandString,
        "multistring" => RegistryValueKind.MultiString,
        "binary" => RegistryValueKind.Binary,
        _ => RegistryValueKind.String
    };

    private static byte[] ParseBinary(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<byte>();
        try { return Convert.FromHexString(text.Replace(" ", "").Replace("-", "")); }
        catch { return Array.Empty<byte>(); }
    }

    private static uint StartValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return 3;
        return value.Trim().ToLowerInvariant() switch
        {
            "boot" => 0,
            "system" => 1,
            "automatic" => 2,
            "manual" => 3,
            "disabled" => 4,
            _ => uint.TryParse(value, out var parsed) ? parsed : 3
        };
    }

    private static Dictionary<string, string> ReadServiceMap(JsonElement? element)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (element is null || element.Value.ValueKind != JsonValueKind.Object) return map;
        foreach (var property in element.Value.EnumerateObject())
            map[property.Name] = JsonValue.ToString(property.Value) ?? "";
        return map;
    }

    private static JsonElement? ReadNicValue(string adapter, string keyword)
    {
        var script = $@"
$ErrorActionPreference = 'Stop'
$p = Get-NetAdapterAdvancedProperty -Name {PsQuote(adapter)} -RegistryKeyword {PsQuote(keyword)} -ErrorAction Stop | Select-Object -First 1
if (-not $p) {{ throw '未找到该网卡属性' }}
@{{ RegistryValue = $p.RegistryValue }} | ConvertTo-Json -Compress
";
        var output = PowerShellRunner.RunScript(script, TimeSpan.FromSeconds(60)).Trim();
        if (string.IsNullOrWhiteSpace(output)) return null;
        using var doc = JsonDocument.Parse(output);
        if (!doc.RootElement.TryGetProperty("RegistryValue", out var value)) return null;
        return value.Clone();
    }

    private static void WriteNicValue(string adapter, string keyword, JsonElement? value)
    {
        var literal = PsLiteral(value);
        var script = $@"
$ErrorActionPreference = 'Stop'
Set-NetAdapterAdvancedProperty -Name {PsQuote(adapter)} -RegistryKeyword {PsQuote(keyword)} -RegistryValue {literal} -ErrorAction Stop
";
        PowerShellRunner.RunScript(script, TimeSpan.FromSeconds(60));
    }

    private (bool Supported, string? Path, uint Value, bool Exists) ResolveNicPower(string adapter)
    {
        try
        {
            var script = $@"
$ErrorActionPreference = 'Stop'
$n = Get-NetAdapter -Name {PsQuote(adapter)} -ErrorAction Stop | Select-Object -First 1
@{{ InterfaceGuid = [string]$n.InterfaceGuid; InterfaceDescription = [string]$n.InterfaceDescription;
    PnPDeviceID = [string]$n.PnPDeviceID }} | ConvertTo-Json -Compress
";
            var output = PowerShellRunner.RunScript(script, TimeSpan.FromSeconds(30)).Trim();
            if (string.IsNullOrWhiteSpace(output)) return (false, null, 0, false);
            using var doc = JsonDocument.Parse(output);
            var root = doc.RootElement;
            var guid = NormalizeGuid(root.TryGetProperty("InterfaceGuid", out var g) ? g.GetString() : null);
            var pnp = NormalizeGuid(root.TryGetProperty("PnPDeviceID", out var p) ? p.GetString() : null);
            var description = root.TryGetProperty("InterfaceDescription", out var d) ? d.GetString() : null;

            if (RegistryPath.TryParse(NicClassPath, out var classLocation))
            {
                using var classKey = classLocation.Open(writable: false);
                if (classKey is not null)
                {
                    foreach (var subName in classKey.GetSubKeyNames())
                    {
                        if (!NicSubKeyPattern.IsMatch(subName)) continue;
                        using var sub = classKey.OpenSubKey(subName, writable: false);
                        if (sub is null) continue;
                        var netCfg = NormalizeGuid(sub.GetValue("NetCfgInstanceId") as string);
                        var deviceId = NormalizeGuid(sub.GetValue("DeviceInstanceID") as string);
                        var driverDesc = sub.GetValue("DriverDesc") as string;

                        var hit = (!string.IsNullOrEmpty(guid) && guid == netCfg) ||
                                  (!string.IsNullOrEmpty(pnp) && pnp == deviceId) ||
                                  (!string.IsNullOrEmpty(description) &&
                                   string.Equals(description, driverDesc, StringComparison.OrdinalIgnoreCase)) ||
                                  (!string.IsNullOrEmpty(description) && !string.IsNullOrEmpty(driverDesc) &&
                                   description.StartsWith(driverDesc!, StringComparison.OrdinalIgnoreCase));
                        if (!hit) continue;

                        var path = $@"HKLM:\SYSTEM\CurrentControlSet\Control\Class\{{4d36e972-e325-11ce-bfc1-08002be10318}}\{subName}";
                        var value = ReadValue(path, "PnPCapabilities");
                        return (true, path, value.AsUInt32(), value.Exists);
                    }
                }
            }
        }
        catch { }

        try
        {
            var script = $@"
$ErrorActionPreference = 'Stop'
$pm = Get-NetAdapterPowerManagement -Name {PsQuote(adapter)} -ErrorAction Stop
if (-not $pm -or 'AllowComputerToTurnOffDevice' -notin $pm.PSObject.Properties.Name) {{ throw '不支持' }}
[string]$pm.AllowComputerToTurnOffDevice
";
            var state = PowerShellRunner.RunScript(script, TimeSpan.FromSeconds(30)).Trim();
            if (state.Length == 0) return (false, null, 0, false);
            return (true, null, string.Equals(state, "Disabled", StringComparison.OrdinalIgnoreCase) ? 24u : 0u, false);
        }
        catch
        {
            return (false, null, 0, false);
        }
    }

    private static void WriteNicPower(string adapter, (bool Supported, string? Path, uint Value, bool Exists) resolved,
        uint target)
    {
        if (!string.IsNullOrWhiteSpace(resolved.Path))
        {
            if (target == 0) DeleteValue(resolved.Path!, "PnPCapabilities");
            else WriteUInt32(resolved.Path!, "PnPCapabilities", target);
            return;
        }

        var script = target != 0
            ? $"$ErrorActionPreference = 'Stop'; Disable-NetAdapterPowerManagement -Name {PsQuote(adapter)} -ErrorAction Stop | Out-Null"
            : $"$ErrorActionPreference = 'Stop'; Enable-NetAdapterPowerManagement -Name {PsQuote(adapter)} -ErrorAction Stop | Out-Null";
        try
        {
            PowerShellRunner.RunScript(script, TimeSpan.FromSeconds(60));
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("网卡电源管理命令失败: " + ex.Message, ex);
        }
    }

    // ───────────────────────────────────────────────────────
    // 杂项
    // ───────────────────────────────────────────────────────
    private static string Require(string? value, string what) =>
        string.IsNullOrWhiteSpace(value) ? throw new InvalidOperationException("缺少" + what) : value.Trim();

    private static JsonElement? ToElement(object? value)
    {
        if (value is null) return null;
        if (value is JsonElement element) return element.Clone();
        return JsonSerializer.SerializeToElement(value);
    }

    private static string PsQuote(string value) => "'" + value.Replace("'", "''") + "'";

    private static string PsLiteral(JsonElement? value)
    {
        if (value is null) return "$null";
        var element = value.Value;
        return element.ValueKind switch
        {
            JsonValueKind.Number => element.GetRawText(),
            JsonValueKind.True => "$true",
            JsonValueKind.False => "$false",
            JsonValueKind.String => PsQuote(element.GetString() ?? ""),
            _ => PsQuote(element.GetRawText())
        };
    }

    private static string NormalizeGuid(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "" : value.Trim().Trim('{', '}').ToLowerInvariant();

    private static string GetCurrentSid()
    {
        try { return WindowsIdentity.GetCurrent().User?.Value ?? ""; }
        catch (Exception ex)
        {
            CoreDiagnostics.Log($"读取当前用户 SID 失败: {ex.Message}");
            return "";
        }
    }
}
